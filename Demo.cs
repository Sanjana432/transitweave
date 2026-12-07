namespace TransitWeave;

static class Demo
{
    public static readonly DateOnly Date = new(2026, 12, 7);

    public static Network Create()
    {
        var stops = new[] {
            new Stop("UNI", "University Gate", 12.969, 79.145),
            new Stop("LIB", "Library", 12.976, 79.157),
            new Stop("XCH", "Market Junction", 12.971, 79.170),
            new Stop("PARK", "Lake Park", 12.960, 79.161),
            new Stop("RAIL", "Railway Terminal", 12.962, 79.187)
        }.ToDictionary(stop => stop.Id, StringComparer.Ordinal);
        var routes = new[] {
            new Route("BLUE", "Blue Shuttle"), new Route("LINK", "Station Link"), new Route("LOOP", "Lake Loop")
        }.ToDictionary(route => route.Id, StringComparer.Ordinal);
        Trip Ride(string id, string route, string service, params (string Stop, string Time)[] calls) =>
            new(id, route, service, calls.Select((row, i) =>
                new Call(row.Stop, FeedTime.Parse(row.Time), FeedTime.Parse(row.Time), i)).ToArray());
        Trip[] trips = [
            Ride("BLUE1", "BLUE", "DAILY", ("UNI", "08:02"), ("LIB", "08:06"), ("XCH", "08:10")),
            Ride("BLUE2", "BLUE", "DAILY", ("UNI", "08:26"), ("LIB", "08:30"), ("XCH", "08:34")),
            Ride("LINK1", "LINK", "DAILY", ("XCH", "08:12"), ("RAIL", "08:19")),
            Ride("LINK2", "LINK", "DAILY", ("XCH", "08:36"), ("RAIL", "08:43")),
            Ride("LOOP1", "LOOP", "DAILY", ("UNI", "08:06"), ("PARK", "08:23"), ("RAIL", "08:30")),
            Ride("LOOP2", "LOOP", "DAILY", ("UNI", "08:40"), ("PARK", "08:57"), ("RAIL", "09:04")),
            Ride("NIGHT1", "BLUE", "DAILY", ("UNI", "23:51"), ("LIB", "23:58"), ("XCH", "24:03")),
            Ride("NIGHT2", "LINK", "DAILY", ("XCH", "24:06"), ("RAIL", "24:16")),
            Ride("OVERNIGHT", "LINK", "DAILY", ("UNI", "24:09"), ("RAIL", "24:23")),
            Ride("SPECIAL", "LOOP", "EXTRA", ("UNI", "08:01"), ("RAIL", "08:15"))
        ];
        return new Network(stops, routes, trips,
            new Dictionary<string, Calendar> {
                ["DAILY"] = new(new DateOnly(2026, 1, 1), new DateOnly(2027, 12, 31), Enumerable.Repeat(true, 7).ToArray())
            },
            new Dictionary<(string, DateOnly), bool> { [("EXTRA", Date.AddDays(5))] = true },
            true);
    }
}
