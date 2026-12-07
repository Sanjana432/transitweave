using System.Globalization;
using System.IO.Compression;
using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace TransitWeave;

static class Gtfs
{
    private const int FileLimit = 8 * 1024 * 1024;
    private const int RowLimit = 30_000;
    private sealed record Row(Dictionary<string, int> Columns, string[] Values)
    {
        public string Cell(string field) => Columns.TryGetValue(field, out var index) ? Values[index].Trim() : "";
        public string Required(string field) => Cell(field) is { Length: > 0 and <= 160 } value ? value :
            throw new ArgumentException($"Invalid or missing {field}.");
    }

    public static Network Read(string path)
    {
        using var stream = File.OpenRead(path);
        return Read(stream);
    }

    public static Network Read(Stream source)
    {
        if (source.Length > FileLimit)
            throw new ArgumentException("Use a GTFS ZIP no larger than 8 MiB.");
        using var zip = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > 100)
            throw new ArgumentException("Use a GTFS ZIP with at most 100 archive entries.");

        var stops = Table(zip, "stops", true, "stop_id", "stop_name", "stop_lat", "stop_lon")
            .Select(row => new Stop(row.Required("stop_id"), row.Required("stop_name"),
                Coordinate(row, "stop_lat", 90), Coordinate(row, "stop_lon", 180)))
            .ToDictionary(stop => stop.Id, StringComparer.Ordinal);
        var routes = Table(zip, "routes", true, "route_id").Select(row =>
        {
            var id = row.Required("route_id");
            var shortName = row.Cell("route_short_name");
            var longName = row.Cell("route_long_name");
            return new Route(id, shortName.Length > 0 ? shortName : longName.Length > 0 ? longName : id);
        }).ToDictionary(route => route.Id, StringComparer.Ordinal);
        var calendars = Table(zip, "calendar", false, "service_id", "start_date", "end_date",
            "sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday")
            .ToDictionary(row => row.Required("service_id"), row =>
            {
                var start = FeedTime.Date(row.Required("start_date"), "yyyyMMdd");
                var end = FeedTime.Date(row.Required("end_date"), "yyyyMMdd");
                if (end < start) throw new ArgumentException("A service calendar has reversed dates.");
                return new Calendar(start, end, Enum.GetValues<DayOfWeek>()
                    .Select(day => Code(row, day.ToString().ToLowerInvariant(), 0, 1) == 1).ToArray());
            }, StringComparer.Ordinal);
        var exceptions = Table(zip, "calendar_dates", false, "service_id", "date", "exception_type")
            .ToDictionary(row => (row.Required("service_id"), FeedTime.Date(row.Required("date"), "yyyyMMdd")),
                row => Code(row, "exception_type", 1, 2) == 1);
        var serviceIds = calendars.Keys.Concat(exceptions.Keys.Select(key => key.Item1)).ToHashSet(StringComparer.Ordinal);
        var definitions = Table(zip, "trips", true, "trip_id", "route_id", "service_id")
            .ToDictionary(row => row.Required("trip_id"),
                row => (Route: row.Required("route_id"), Service: row.Required("service_id")), StringComparer.Ordinal);
        var calls = Table(zip, "stop_times", true, "trip_id", "stop_id", "arrival_time", "departure_time", "stop_sequence")
            .Select(row =>
            {
                var trip = row.Required("trip_id");
                var stop = row.Required("stop_id");
                if (!definitions.ContainsKey(trip) || !stops.ContainsKey(stop))
                    throw new ArgumentException("A stop time references an unknown trip or stop.");
                var arrival = FeedTime.Parse(row.Required("arrival_time"));
                var departure = FeedTime.Parse(row.Required("departure_time"));
                if (departure < arrival) throw new ArgumentException("A stop time departs before it arrives.");
                return (Trip: trip, Call: new Call(stop, arrival, departure,
                    Code(row, "stop_sequence", 0, int.MaxValue), IsPublic(row, "pickup_type"), IsPublic(row, "drop_off_type")));
            }).ToLookup(item => item.Trip, item => item.Call, StringComparer.Ordinal);
        var trips = new List<Trip>(definitions.Count);
        foreach (var (id, def) in definitions)
        {
            if (!routes.ContainsKey(def.Route) || !serviceIds.Contains(def.Service))
                throw new ArgumentException("A trip references an unknown route or service.");
            var ordered = calls[id].OrderBy(call => call.Sequence).ToArray();
            if (ordered.Length < 2 || ordered.Skip(1).Zip(ordered).Any(pair =>
                pair.First.Sequence == pair.Second.Sequence || pair.First.Arrival <= pair.Second.Departure))
                throw new ArgumentException("Trips need at least two timed calls, unique stop sequences, and positive travel times.");
            trips.Add(new Trip(id, def.Route, def.Service, ordered));
        }
        if (stops.Count == 0 || trips.Count == 0)
            throw new ArgumentException("The feed contains no usable stops or trips.");
        return new Network(stops, routes, trips, calendars, exceptions, false);
    }

    private static IEnumerable<Row> Table(ZipArchive zip, string name, bool required, params string[] columns)
    {
        var matches = zip.Entries.Where(entry => entry.FullName == name + ".txt").ToArray();
        if (matches.Length == 0 && !required) yield break;
        if (matches.Length != 1 || matches[0].Length > FileLimit)
            throw new ArgumentException($"Provide one root {name}.txt file no larger than 8 MiB.");
        using var stream = matches[0].Open();
        using var reader = new TextFieldParser(stream, new UTF8Encoding(false, true));
        reader.SetDelimiters(",");
        reader.HasFieldsEnclosedInQuotes = true;
        var fields = reader.ReadFields() ?? [];
        var names = fields.Select((field, index) => (field, index)).ToDictionary(pair => pair.field, pair => pair.index);
        if (columns.Any(column => !names.ContainsKey(column)))
            throw new ArgumentException($"Missing required column in {name}.txt.");
        for (var count = 0; !reader.EndOfData; count++)
        {
            if (count >= RowLimit) throw new ArgumentException($"{name}.txt exceeds the 30,000-row limit.");
            var values = reader.ReadFields() ?? [];
            if (values.Length != fields.Length) throw new ArgumentException($"Column count differs in {name}.txt.");
            yield return new Row(names, values);
        }
    }

    private static bool IsPublic(Row row, string field) => row.Cell(field).Length == 0 || Code(row, field, 0, 3) == 0;

    private static int Code(Row row, string field, int minimum, int maximum) =>
        int.TryParse(row.Required(field), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
        && value >= minimum && value <= maximum ? value : throw new ArgumentException($"Invalid {field}.");

    private static double Coordinate(Row row, string field, int limit) =>
        double.TryParse(row.Required(field), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
        && double.IsFinite(value) && Math.Abs(value) <= limit ? value : throw new ArgumentException($"Invalid {field}.");
}
