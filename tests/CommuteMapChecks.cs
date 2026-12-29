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
        int[] ArrayOfLoads() => new int[t.Lines.Length];
        var incoming = ArrayOfLoads();
        var outgoing = ArrayOfLoads();
        var allIn = ArrayOfLoads();
        var allOut = ArrayOfLoads();
        bool matches = true, split = true;
        for (int station = 0; station < t.Stops.Length; station++)
        {
            var rows = map.Connections(station, incoming, outgoing);
            matches &= rows.Sum(r => r.arrivals) == t.Stops[station].Exits &&
                rows.Sum(r => r.departures) == t.Stops[station].Entries &&
                rows.SequenceEqual(rows.OrderByDescending(r => r.arrivals + r.departures).ThenBy(r => r.peer));
            var byOrigin = ArrayOfLoads();
            var byDestination = ArrayOfLoads();
            foreach (var row in rows)
            {
                split &= map.Connections(station, byOrigin, byDestination, row.peer).SequenceEqual(rows);
                for (int i = 0; i < incoming.Length; i++)
                {
                    allIn[i] += byOrigin[i];
                    allOut[i] += byDestination[i];
                    incoming[i] -= byOrigin[i];
                    outgoing[i] -= byDestination[i];
                }
            }
            split &= incoming.All(n => n == 0) && outgoing.All(n => n == 0);
        }
        Check(t.Transfers > 0 && t.Through > 0 && t.Trips > t.Served[0] && matches && split &&
            allIn.SequenceEqual(t.Lines.Select(l => l.Riders)) && allOut.SequenceEqual(allIn),
            "real arrivals and departures separately conserve totals by station, segment and peer including transfers");
        var run = t.Runs[0];
        var through = new Ride(run, 0, 2, 1, 2);
        var reverse = new ArrivalMap();
        reverse.Append(through, 2);
        reverse.Finish(2, 1);
        var origins = reverse.Connections(1, incoming, outgoing);
        Check(origins.Count == 1 && origins[0] == (2, 1, 0) && incoming.Sum() == 2 &&
            run.Edges.All(id => incoming[id] == 1) && outgoing.Sum() == 0 &&
            reverse.Connections(2, incoming, outgoing).Single() == (1, 0, 1) && incoming.Sum() == 0 && outgoing.Sum() == 2 &&
            reverse.Connections(0, incoming, outgoing).Count == 0 && incoming.Sum() + outgoing.Sum() == 0,
            "a one-way through trip is never mirrored and contributes nothing at the passing station");
        var direct = Ledger.Decode(1, null);
        Investment.OpenItinerary(direct, 1, new Itinerary { Name = "经由赤岩", Path = new[] { 1, 7, 2 } }).Apply(direct, false);
        Investment.Purchase(direct, 1, 0, 1, 0).Apply(direct, false);
        var shortcut = new Traffic(direct, 1).Runs[0];
        for (int i = 0; i < 2; i++)
        {
            reverse.Append(new Ride(shortcut, 0, 2, 1, 2), 1);
            reverse.Finish(1, 2);
        }
        Check(reverse.Connections(1, incoming, outgoing, 2).Single() == (2, 1, 2) &&
            incoming.Sum() == 2 && shortcut.Edges.All(id => incoming[id] == 0 && outgoing[id] == 2) &&
            outgoing.Sum() == 4, "opposite journeys can use disjoint paths with unequal demand");
    }
}
