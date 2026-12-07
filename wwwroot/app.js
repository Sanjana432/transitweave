const el = id => document.getElementById(id);
const status = el("status");
const keys = ["from", "to", "date", "depart", "buffer", "delayTrip", "delay", "closed"];
const form = el("query");
let network;
let report;
let active;
let stopById = new Map();
let routeById = new Map();

const text = (tag, value, style) => {
  const node = document.createElement(tag);
  node.textContent = value;
  if (style) node.className = style;
  return node;
};

function options(id, entries, none) {
  const select = el(id);
  if (none) select.append(new Option(none, ""));
  for (const [value, label] of entries) select.append(new Option(label, value));
}

function clock(value) {
  const day = Math.floor(value / 86400);
  const hh = String(Math.floor(value / 3600) % 24).padStart(2,"0");
  const mm = String(Math.floor(value / 60) % 60).padStart(2,"0");
  return hh + ":" + mm + (day ? " · next day" : "");
}

function renderResult(id, journey) {
  const root = el(id).querySelector(".journey");
  root.replaceChildren();
  if (!journey) {
    root.append(text("p", "No journey within 24 hours.", "arrival"));
    return;
  }
  root.append(text("p", clock(journey.arrival), "arrival"));
  const minutes = Math.round(journey.duration / 60);
  root.append(text("p", minutes + " min from departure · " + journey.transfers +
    (journey.transfers === 1 ? " transfer" : " transfers"), "duration"));
  if (!journey.legs.length) return;
  const legs = text("ol", "", "legs");
  for (const leg of journey.legs) {
    const item = text("li", "");
    item.append(text("strong", routeById.get(leg.route).name + " · " + leg.trip),
       text("span", stopById.get(leg.from).name + " " + clock(leg.departure) + " → " +
          stopById.get(leg.to).name + " " + clock(leg.arrival)));
    legs.append(item);
  }
  root.append(legs);
}

function draw() {
  if (!network) return;
  const canvas = el("map");
  const box = canvas.getBoundingClientRect();
  const width = box.width, height = box.height;
  if (!width || !height) return;
  const scale = window.devicePixelRatio || 1;
  const targetWidth = Math.round(width * scale), targetHeight = Math.round(height * scale);
  if (canvas.width !== targetWidth || canvas.height !== targetHeight) {
    canvas.width = targetWidth;
    canvas.height = targetHeight;
  }
  const ctx = canvas.getContext("2d");
  ctx.setTransform(scale,0,0,scale,0,0);
  ctx.clearRect(0,0,width,height);
  const lats = network.stops.map(stop => stop.latitude);
  const lons = network.stops.map(stop => stop.longitude);
  let minLat = Infinity, maxLat = -Infinity, minLon = Infinity, maxLon = -Infinity;
  for (const value of lats) { minLat = Math.min(minLat,value); maxLat = Math.max(maxLat,value); }
  for (const value of lons) { minLon = Math.min(minLon,value); maxLon = Math.max(maxLon,value); }
  const padX = Math.min(82, width * .22), padY = 37;
  const points = new Map(network.stops.map(stop => [stop.id, [
    minLon === maxLon ? width / 2 : padX + (width - 2*padX)*(stop.longitude-minLon)/(maxLon-minLon),
    minLat === maxLat ? height / 2 : height-padY - (height-2*padY)*(stop.latitude-minLat)/(maxLat-minLat)
  ]]));
  function line(from, to, color, thickness, offset) {
    const start=points.get(from), end=points.get(to);
    ctx.beginPath();
    ctx.lineWidth=thickness;
    ctx.strokeStyle=color;
    ctx.moveTo(start[0],start[1]+offset);ctx.lineTo(end[0],end[1]+offset);ctx.stroke();
  }
  ctx.lineCap="round";
  for (const link of network.connections) line(link.from,link.to,"#9db2a7",2,0);
  const highlights = new Set();
  for (const [journey, color, offset] of [[report?.baseline,"#157166",-3],[report?.changed,"#ab4930",3]]) {
    for (const leg of journey?.legs ?? []) {
      leg.stops.forEach(stop => highlights.add(stop));
      for (let i=1;i<leg.stops.length;i++) line(leg.stops[i-1],leg.stops[i],color,5,offset);
    }
  }
  ctx.fillStyle="#163937";
  ctx.textAlign="center";
  ctx.font="12px system-ui";
  for (const stop of network.stops) {
    const [x,y]=points.get(stop.id);
    ctx.beginPath();
    ctx.arc(x,y,highlights.has(stop.id)?5:3,0,Math.PI*2);
    ctx.fill();
    if (network.stops.length<=14 || stop.id===active?.from || stop.id===active?.to) {
      ctx.fillText(stop.name,x,y-12,Math.max(50,2*padX-8));
    }
  }
}

async function compare(event) {
  event?.preventDefault();
  const inputs=Object.fromEntries(keys.map(key => [key,el(key).value]));
  if (el("compare").disabled && event) return;
  el("compare").disabled=true;
  el("swap").disabled=true;
  el("results").setAttribute("aria-busy", "true");
  status.dataset.error="false";
  status.textContent="Scanning the timetable…";
  try {
    const response=await fetch("/api/plan?"+new URLSearchParams(inputs));
    const value=await response.json();
    if (!response.ok) throw new Error(value.error || "The timetable could not be searched.");
    report=value;
    active=inputs;
    renderResult("baseline",report.baseline);
    renderResult("changed",report.changed);
    const change = report.changed && report.baseline
      ? Math.round((report.changed.arrival - report.baseline.arrival) / 60) : null;
    const summary = el("arrival-change");
    summary.hidden = change === null;
    if (change !== null) summary.textContent = change === 0
      ? "Same arrival time"
      : Math.abs(change) + (Math.abs(change) === 1 ? " minute" : " minutes") + (change > 0 ? " later" : " earlier");
    el("results").hidden=false;
    draw();
    status.textContent="Comparison updated.";
  } catch (error) {
    status.dataset.error="true";
    status.textContent=error.message;
  } finally {
    el("compare").disabled=false;
    el("swap").disabled=false;
    el("results").setAttribute("aria-busy", "false");
  }
}

async function load() {
  try {
    const response=await fetch("/api/network");
    if(!response.ok) throw new Error("The timetable could not load.");
    network=await response.json();
    stopById=new Map(network.stops.map(stop=>[stop.id,stop]));
    routeById=new Map(network.routes.map(route=>[route.id,route]));
    el("feed-label").textContent=network.synthetic?"Synthetic timetable":"Imported timetable";
    const stops=network.stops.map(stop=>[stop.id,stop.name]);
    options("from",stops);
    options("to",stops);
    options("delayTrip",network.trips.map(trip=>[trip.id,trip.id+" · "+routeById.get(trip.routeId).name]),"None");
    options("closed",network.routes.map(route=>[route.id,route.name]),"None");
    if(network.synthetic) {
      el("from").value="UNI";el("to").value="RAIL";el("delayTrip").value="BLUE1";
    } else {
      el("to").selectedIndex=network.stops.length-1;
      el("delay").value="0";
    }
    el("date").value=network.date;
    compare();
  } catch(error) {
    status.dataset.error="true";
    status.textContent=error.message;
  }
}
new ResizeObserver(draw).observe(el("map"));
form.addEventListener("submit", compare);
el("swap").addEventListener("click", () => {
  const from = el("from"), to = el("to");
  [from.value, to.value] = [to.value, from.value];
  form.requestSubmit();
});
load();
