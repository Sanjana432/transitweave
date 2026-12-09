# Engineering walkthrough

## Reproduce the comparison

Use the [README setup](README.md) to start the bundled demo and run the checks.

Plan a sample trip, apply a service disruption, then inspect the earliest feasible connection and its transfer buffer.

## Verify the result

A missed transfer should change the returned itinerary or become an explicit infeasible case. Inspect published times and disruption-adjusted times separately.

## Explain the tradeoff

The planner uses the provided GTFS fixture and disruption model. Real deployments additionally depend on reliable live feeds, service calendars, and accessibility routing metadata.
