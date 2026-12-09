# TransitWeave

TransitWeave answers a passenger’s question after a disruption. Will their original transfers still work, and when can they arrive if they take a different service? It scans a GTFS timetable in C#, serves a local ASP.NET Core API, and renders both routes in a browser without paid map services.

## Run it

Install the .NET 10 SDK and run these commands in this directory.

```text
dotnet run
dotnet run -- --self-test
dotnet run -- --feed path/to/gtfs.zip
```

Open [the local planner](http://127.0.0.1:8181). For the synthetic example, start at University Gate at 08:00 with a two-minute transfer buffer. The scheduled trip arrives at **08:19**. When BLUE1 runs eight minutes late, the suggested journey switches to the Lake Loop and arrives at **08:30**. Suspend Lake Loop and compare again. The best remaining trip arrives at **08:43**. Use **Swap stops** to check the return direction.

To inspect service-day handling, leave University Gate at 00:04. The overnight trip at 00:09 comes from the previous service day's 24:09 row. For the one-day special, change the date to December 12, 2026.

## How routing works

The planner expands trips that run within its search horizon, sorts adjacent stop connections by departure, and scans each eligible connection. Each stop keeps the earliest achievable arrival and a pointer to its path. A separate label for each vehicle lets passengers stay onboard without paying transfer time between that vehicle’s stops. After a delay it sorts again, so the original departure order can change. Runtime is O(C log C) for sorting and scanning C connections, with O(C) space for the timetable and path links. It returns an earliest-arrival itinerary, with a deterministic scan order for ties.

## Import contract

Point the app at a local, explicitly selected GTFS ZIP for a single agency time zone. Root `stops.txt`, `routes.txt`, `trips.txt`, and `stop_times.txt` are required, plus a service definition through `calendar.txt` or `calendar_dates.txt`. It accepts explicit times from 00:00 to 47:59:59, calendars and dated exceptions, and regular or unavailable pickup and drop-off. Requested travel times are on the local calendar date. The scan considers adjacent service days and searches up to 24 hours after departure.

This bounded subset targets small, explicit schedules. It does not interpret frequencies, walking links, station hierarchy, route-specific transfer rules, agency time zones, DST shifts, or blank interpolated stop times. It assumes positive travel times between scheduled calls. The example is fictional, and the results are schedule estimates.

The self-tests cover exact minimum transfers, staying onboard, delayed and suspended trips, a calendar exception, after-midnight boarding, unreachable stops, and an imported ZIP with quoted names and unordered stop sequences.

- [GTFS Schedule reference](https://gtfs.org/documentation/schedule/reference/)

[Engineering walkthrough](ENGINEERING.md) covers a reproducible comparison, the expected evidence, and the model boundary.
