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

    internal List<(int origin, int riders)> Sources(int destination, int[] loads, int select = -1)
    {
        System.Array.Clear(loads, 0, loads.Length);
        var result = new List<(int origin, int riders)>();
        for (int id = 0; id < Network.Stations.Length; id++)
        {
            if (!journeys.TryGetValue((id, destination), out var paths)) continue;
            int total = 0;
            foreach (var path in paths)
            {
                total += path.Riders;
                if (select < 0 || id == select)
                    foreach (int edge in path.Edges) loads[edge] += path.Riders;
            }
            result.Add((id, total));
        }
        result.Sort((a, b) => a.riders == b.riders ? a.origin.CompareTo(b.origin) : b.riders.CompareTo(a.riders));
        return result;
    }
}
