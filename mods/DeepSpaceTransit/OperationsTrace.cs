using System.Collections.Generic;

namespace DeepSpaceTransit;

internal sealed class RouteActivity
{
    internal readonly int[] Boarded = new int[Network.Stations.Length];
    internal readonly int[] Alighted = new int[Network.Stations.Length];
    internal readonly int[] Transfers = new int[Network.Stations.Length];
    internal readonly int[] StationDenied = new int[Network.Stations.Length];
    internal readonly int[] SeatDenied = new int[Network.Routes.Length];
    internal readonly long[] CorridorCost = new long[Fleet.Classes.Length];
}

// Window forecasts keep these counters. Investment quotes and daily settlement
// do not need them, and turning them on cannot affect routing or reservations.
internal sealed class OperationsTrace
{
    internal readonly ArrivalMap Arrivals = new();
    private readonly Dictionary<int, RouteActivity> activity = new();

    internal OperationsTrace(List<Sailing> runs, LineFlow[] flows)
    {
        var departures = new int[flows.Length];
        foreach (var run in runs)
        {
            int route = run.Route.Id;
            if (!activity.TryGetValue(route, out var result))
                activity.Add(route, result = new RouteActivity());
            foreach (int edge in run.Edges)
            {
                var flow = flows[edge];
                // Legacy shuttles with their own slots keep their existing
                // operating cost. Split only fleet-only track costs.
                if (!flow.Manual || flow.Departures == 0) continue;
                long cost = flow.Cost * 100L;
                long before = cost * departures[edge] / flow.Departures;
                departures[edge] += run.Departures;
                long after = cost * departures[edge] / flow.Departures;
                // The difference of rounded cumulative shares adds up to the
                // whole cost, including when multiple routes share the track.
                result.CorridorCost[run.Ship.Class] += after - before;
            }
        }
    }

    internal RouteActivity Get(Sailing run) => run?.Route == null ? null : Get(run.Route.Id);

    internal RouteActivity Get(int route) => activity.TryGetValue(route, out var result) ? result : null;
}
