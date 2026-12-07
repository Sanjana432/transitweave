namespace TransitWeave;

record Settings(string From, string To, DateOnly Date, int Departure, int Buffer, string? DelayTrip, int Delay, string? Closed);
record Leg(string Route, string Trip, string From, string To, int Departure, int Arrival, IReadOnlyList<string> Stops);
record Journey(int Arrival, int Duration, int Transfers, IReadOnlyList<Leg> Legs, int Scanned);
record Comparison(Journey? Baseline, Journey? Changed);

static class Planner
{
    private const int DaySeconds = 86400;
    private sealed record Connection(string Route, string Trip, int Offset, int Index, string From, string To,
        int Departure, int Arrival, bool Board, bool Alight);
    private sealed record Path(Connection Edge, Path? Prior);
    private sealed record Label(int Arrival, Path? Path);

    public static Comparison Compare(Network network, Settings settings)
    {
        if (!network.Stops.ContainsKey(settings.From) || !network.Stops.ContainsKey(settings.To))
            throw new ArgumentException("Choose known start and destination stops.");
        if (settings.Departure is < 0 or >= DaySeconds || settings.Buffer is < 0 or > 1800 || settings.Delay is < 0 or > 7200)
            throw new ArgumentException("Use a valid departure and a transfer buffer from 0 to 30 minutes.");
        if (settings.Closed is not null && !network.Routes.ContainsKey(settings.Closed))
            throw new ArgumentException("Choose a known route to suspend.");
        if (settings.DelayTrip is not null && !network.Trips.Any(t => t.Id == settings.DelayTrip))
            throw new ArgumentException("Choose a known trip to delay.");
        return new Comparison(
            Find(network, settings, false),
            Find(network, settings, true));
    }

    private static Journey? Find(Network network, Settings input, bool changed)
    {
        if (input.From == input.To) return new Journey(input.Departure, 0, 0, [], 0);
        var horizon = input.Departure + DaySeconds;
        var connections = new List<Connection>();
        for (var offset = -1; offset <= 1; offset++)
        {
            foreach (var trip in network.Trips)
            {
                if (!network.Runs(trip.ServiceId, input.Date.AddDays(offset)) ||
                    changed && trip.RouteId == input.Closed) continue;
                var shift = offset * DaySeconds + (changed && trip.Id == input.DelayTrip ? input.Delay : 0);
                for (var i = 1; i < trip.Calls.Count; i++)
                {
                    var from = trip.Calls[i - 1];
                    var to = trip.Calls[i];
                    var departure = from.Departure + shift;
                    var arrival = to.Arrival + shift;
                    if (departure < input.Departure || arrival > horizon) continue;
                    connections.Add(new Connection(trip.RouteId, trip.Id, offset, i, from.StopId, to.StopId,
                        departure, arrival, from.Board, to.Alight));
                }
            }
        }

        // A strictly positive ride duration ensures any feasible next connection has a later departure.
        // The earliest alighting label suffices for transfers. A separate trip label permits staying onboard.
        var labels = new Dictionary<string, Label> { [input.From] = new Label(input.Departure, null) };
        var onboard = new Dictionary<(string Trip, int Offset), Path>();
        var scanned = 0;
        foreach (var edge in connections.OrderBy(c => c.Departure).ThenBy(c => c.Trip, StringComparer.Ordinal).ThenBy(c => c.Offset))
        {
            if (labels.TryGetValue(input.To, out var destination) && edge.Departure >= destination.Arrival) break;
            scanned++;
            var key = (edge.Trip, edge.Offset);
            onboard.TryGetValue(key, out var current);
            Path? prior;
            if (current is not null && current.Edge.Index + 1 == edge.Index) prior = current;
            else if (edge.Board && labels.TryGetValue(edge.From, out var stop) &&
                     edge.Departure >= stop.Arrival + (stop.Path is null ? 0 : input.Buffer))
                prior = stop.Path;
            else continue;

            var path = new Path(edge, prior);
            onboard[key] = path;
            if (edge.Alight && (!labels.TryGetValue(edge.To, out var known) || edge.Arrival < known.Arrival))
                labels[edge.To] = new Label(edge.Arrival, path);
        }

        if (!labels.TryGetValue(input.To, out var result)) return null;
        var route = new Stack<Connection>();
        for (var node = result.Path; node is not null; node = node.Prior) route.Push(node.Edge);
        var legs = new List<Leg>();
        while (route.TryPop(out var first))
        {
            var last = first;
            List<string> stops = [first.From, first.To];
            while (route.TryPeek(out var next) && next.Trip == first.Trip && next.Offset == first.Offset
                   && next.Index == last.Index + 1)
            {
                last = route.Pop();
                stops.Add(last.To);
            }
            legs.Add(new Leg(first.Route, first.Trip, first.From, last.To,
                first.Departure, last.Arrival, stops));
        }
        return new Journey(result.Arrival, result.Arrival - input.Departure, legs.Count - 1, legs, scanned);
    }
}
