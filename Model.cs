using System.Globalization;

namespace TransitWeave;

record Stop(string Id, string Name, double Latitude, double Longitude);
record Route(string Id, string Name);
record Call(string StopId, int Arrival, int Departure, int Sequence, bool Board = true, bool Alight = true);
record Trip(string Id, string RouteId, string ServiceId, IReadOnlyList<Call> Calls);
record Calendar(DateOnly Start, DateOnly End, bool[] Weekdays)
{
    public bool Runs(DateOnly day) => day >= Start && day <= End && Weekdays[(int)day.DayOfWeek];
}
record Network(
    IReadOnlyDictionary<string, Stop> Stops, IReadOnlyDictionary<string, Route> Routes,
    IReadOnlyList<Trip> Trips, IReadOnlyDictionary<string, Calendar> Calendars,
    IReadOnlyDictionary<(string Service, DateOnly Day), bool> Exceptions, bool Synthetic)
{
    public bool Runs(string service, DateOnly day) =>
        Exceptions.TryGetValue((service, day), out var added) ? added :
        Calendars.TryGetValue(service, out var calendar) && calendar.Runs(day);
}

static class FeedTime
{
    public static int Parse(string value, int maxHour = 47)
    {
        var parts = value.Split(':');
        if (parts.Length is not (2 or 3)
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var hours)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
            || hours > maxHour || minutes > 59)
            throw new ArgumentException($"Invalid service time: {value}.");
        var seconds = 0;
        if (parts.Length == 3 &&
            (!int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out seconds) || seconds > 59))
            throw new ArgumentException($"Invalid service time: {value}.");
        return hours * 3600 + minutes * 60 + seconds;
    }

    public static DateOnly Date(string value, string format = "yyyy-MM-dd")
    {
        if (!DateOnly.TryParseExact(value, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            || day.Year is < 1901 or > 2098)
            throw new ArgumentException($"Invalid date: {value}.");
        return day;
    }
}
