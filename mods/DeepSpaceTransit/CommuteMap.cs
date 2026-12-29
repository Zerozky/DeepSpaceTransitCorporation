using System.Collections.Generic;

namespace DeepSpaceTransit;

// Record the edges actually reserved, including non-stop stretches and rerouting
// after a vehicle fills up. Store each distinct path only once per OD pair.
internal sealed class ArrivalMap
{
    internal sealed class Path
    {
        internal readonly int[] Edges;
        internal int Riders;
        internal Path(List<int> edges) { Edges = edges.ToArray(); }
    }

    private readonly Dictionary<(int from, int to), List<Path>> journeys = new();
    private readonly List<int> legs = new();

    internal void Append(Ride ride, int from)
    {
        for (int i = ride.Start; i < ride.End; i++)
            legs.Add(ride.Run.Edges[from == ride.A ? i : ride.End - 1 - (i - ride.Start)]);
    }

    internal void Finish(int from, int to)
    {
        if (!journeys.TryGetValue((from, to), out var paths))
            journeys[(from, to)] = paths = new List<Path>();
        foreach (var path in paths)
        {
            if (path.Edges.Length != legs.Count) continue;
            int i = 0;
            while (i < legs.Count && legs[i] == path.Edges[i]) i++;
            if (i != legs.Count) continue;
            path.Riders++;
            legs.Clear();
            return;
        }
        paths.Add(new Path(legs) { Riders = 1 });
        legs.Clear();
    }

    // The return journey may be unserved or take an entirely different path.
    // Keep the ranked list complete while filtering only the highlighted tracks.
    internal List<(int peer, int arrivals, int departures)> Connections(int station, int[] incoming, int[] outgoing, int select = -1)
    {
        System.Array.Clear(incoming, 0, incoming.Length);
        System.Array.Clear(outgoing, 0, outgoing.Length);
        var result = new List<(int peer, int arrivals, int departures)>();
        int Count(int from, int to, int[] loads, bool include)
        {
            if (!journeys.TryGetValue((from, to), out var paths)) return 0;
            int total = 0;
            foreach (var path in paths)
            {
                total += path.Riders;
                if (include)
                    foreach (int edge in path.Edges) loads[edge] += path.Riders;
            }
            return total;
        }
        for (int id = 0; id < Network.Stations.Length; id++)
        {
            if (id == station) continue;
            bool include = select < 0 || id == select;
            int arrivals = Count(id, station, incoming, include);
            int departures = Count(station, id, outgoing, include);
            if (arrivals + departures > 0) result.Add((id, arrivals, departures));
        }
        result.Sort((a, b) =>
        {
            int order = (b.arrivals + b.departures).CompareTo(a.arrivals + a.departures);
            return order == 0 ? a.peer.CompareTo(b.peer) : order;
        });
        return result;
    }
}
