using System.IO.Compression;

namespace TransitWeave;

static class SelfTest
{
    public static void Run()
    {
        var network = Demo.Create();
        var morning = new Settings("UNI", "RAIL", Demo.Date, FeedTime.Parse("08:00"), 120, "BLUE1", 480, null);
        var compared = Planner.Compare(network, morning);
        Check(compared.Baseline is { Arrival: 29940, Transfers: 1 } baseline &&
            baseline.Legs[0].Stops.SequenceEqual(new[] { "UNI", "LIB", "XCH" }),
            "exact two-minute transfer and same-vehicle continuation");
        Check(compared.Changed is { Arrival: 30600, Transfers: 0 } disrupted &&
            disrupted.Legs[0].Trip == "LOOP1", "fallback after delayed connection");
        Check(Planner.Compare(network, morning with { Buffer = 180 }).Baseline?.Arrival == 30600,
            "transfer slack excludes infeasible boarding");
        Check(Planner.Compare(network, morning with { Closed = "LOOP" }).Changed?.Arrival == 31380,
            "combines trip delay and route suspension");
        Check(Planner.Compare(network, morning with { Date = Demo.Date.AddDays(5) }).Baseline?.Arrival == 29700,
            "calendar dates enables event-only trip");
        Check(Planner.Compare(network, morning with { Departure = 240 }).Baseline?.Arrival == 1380,
            "previous service day trip remains available after midnight");
        Check(Planner.Compare(network, morning with { To = "UNI" }).Baseline?.Duration == 0, "same stop");
        Check(Planner.Compare(network, morning with { From = "RAIL", To = "UNI" }).Baseline is null, "unreachable trip");

        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string file, string data)
            {
                using var writer = new StreamWriter(zip.CreateEntry(file + ".txt").Open());
                writer.Write(data);
            }
            Add("stops", "stop_id,stop_name,stop_lat,stop_lon\nA,\"Start, East\",12.9,79.1\nB,End,13,79.2\n");
            Add("routes", "route_id,route_short_name\nR,Line\n");
            Add("trips", "route_id,service_id,trip_id\nR,S,T\n");
            Add("calendar_dates", "service_id,date,exception_type\nS,20261207,1\n");
            Add("stop_times", "trip_id,arrival_time,departure_time,stop_id,stop_sequence,pickup_type\nT,08:12:00,08:12:00,B,2,1\nT,08:10:00,08:10:00,A,1,0\n");
        }
        var imported = Gtfs.Read(memory);
        Check(imported.Stops["A"].Name == "Start, East" && Planner.Compare(imported,
            morning with { From = "A", To = "B", DelayTrip = null }).Baseline?.Duration == 720,
            "quoted CSV, stop sequence ordering, exceptions-only calendar, and routing");
        Console.WriteLine("9 TransitWeave checks passed.");
    }

    private static void Check(bool success, string test)
    {
        if (!success) throw new InvalidOperationException($"Failed: {test}");
        Console.WriteLine($"PASS {test}");
    }
}
