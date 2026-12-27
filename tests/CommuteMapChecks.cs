using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckCommuteMap()
    {
        var state = Ledger.Decode(1, null);
        Investment.OpenItinerary(state, 1, new Itinerary { Name = "干线", Path = new[] { 1, 0, 2 } }).Apply(state, false);
        Investment.OpenItinerary(state, 1, new Itinerary { Name = "支线", Path = new[] { 0, 4, 10, 11 } }).Apply(state, false);
        foreach (var line in state.Fleet.Routes)
            state.Fleet.Ships.Add(new Vessel { Id = state.Fleet.NextShip++, Line = line.Id, Model = 2 });
        var t = new Traffic(state, 1, analyze: true);
        var map = t.Operations.Arrivals;
        var loads = new int[t.Lines.Length];
        var combined = new int[loads.Length];
        bool matches = true, split = true;
        for (int station = 0; station < t.Stops.Length; station++)
        {
            var rows = map.Sources(station, loads);
            matches &= rows.Sum(r => r.riders) == t.Stops[station].Exits &&
                rows.SequenceEqual(rows.OrderByDescending(r => r.riders).ThenBy(r => r.origin));
            var byOrigin = new int[loads.Length];
            foreach (var row in rows)
            {
                map.Sources(station, byOrigin, row.origin);
                for (int i = 0; i < loads.Length; i++) { combined[i] += byOrigin[i]; loads[i] -= byOrigin[i]; }
            }
            split &= loads.All(n => n == 0);
        }
        Check(t.Transfers > 0 && t.Through > 0 && t.Trips > t.Served[0] && matches && split &&
            combined.SequenceEqual(t.Lines.Select(l => l.Riders)),
            "all arrival sources and their real shared paths balance every destination and segment, across purposes and transfers");
        var run = t.Runs[0];
        var through = new Ride(run, 0, 2, 1, 2);
        var reverse = new ArrivalMap();
        reverse.Append(through, 2);
        reverse.Finish(2, 1);
        var origins = reverse.Sources(1, loads);
        Check(origins.Count == 1 && origins[0] == (2, 1) && loads.Sum() == 2 &&
            run.Edges.All(id => loads[id] == 1) && reverse.Sources(2, loads).Count == 0 && loads.Sum() == 0,
            "reverse through service highlights both physical tracks and an unrelated destination clears the overlay");
    }
}
