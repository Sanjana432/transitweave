using System.Globalization;
using TransitWeave;

if (args.Length == 1 && args[0] == "--self-test")
{
    SelfTest.Run();
    return;
}

var feedOption = Array.IndexOf(args, "--feed");
if (feedOption >= 0 && feedOption + 1 == args.Length)
    throw new ArgumentException("Provide the path to a GTFS ZIP after --feed.");
var network = feedOption < 0 ? Demo.Create() : Gtfs.Read(args[feedOption + 1]);
var webArgs = args.Where((_, index) => feedOption < 0 || (index != feedOption && index != feedOption + 1)).ToArray();
var builder = WebApplication.CreateBuilder(webArgs);
if (builder.Configuration["urls"] is null)
    builder.WebHost.UseUrls("http://127.0.0.1:8181");

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/network", () => Results.Ok(new
{
    network.Synthetic,
    Stops = network.Stops.Values.OrderBy(stop => stop.Name),
    Routes = network.Routes.Values.OrderBy(route => route.Name),
    Trips = network.Trips.Select(trip => new { trip.Id, trip.RouteId }),
    Date = network.Synthetic ? Demo.Date : network.Calendars.Values.Select(calendar => calendar.Start)
        .Concat(network.Exceptions.Where(entry => entry.Value).Select(entry => entry.Key.Day)).DefaultIfEmpty(Demo.Date).Min(),
    Connections = network.Trips.SelectMany(trip => trip.Calls.SkipLast(1)
        .Zip(trip.Calls.Skip(1), (from, to) => new { From = from.StopId, To = to.StopId, trip.RouteId })).Distinct()
}));

app.MapGet("/api/plan", (HttpRequest request) =>
{
    try
    {
        string Choice(string key, string fallback) => request.Query.TryGetValue(key, out var value) ? value.ToString() : fallback;
        string? Optional(string key) => Choice(key, "") is { Length: > 0 } value ? value : null;
        int Minutes(string key, int limit)
        {
            if (int.TryParse(Choice(key, key == "buffer" ? "2" : "0"), NumberStyles.None,
                CultureInfo.InvariantCulture, out var value) && value <= limit)
                return value * 60;
            throw new ArgumentException($"Choose {key} from 0 to {limit} minutes.");
        }

        var settings = new Settings(Choice("from", "UNI"), Choice("to", "RAIL"),
            FeedTime.Date(Choice("date", Demo.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))),
            FeedTime.Parse(Choice("depart", "08:00"), 23), Minutes("buffer", 30),
            Optional("delayTrip"), Minutes("delay", 120), Optional("closed"));
        return Results.Ok(Planner.Compare(network, settings));
    }
    catch (ArgumentException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }
});

app.Run();
