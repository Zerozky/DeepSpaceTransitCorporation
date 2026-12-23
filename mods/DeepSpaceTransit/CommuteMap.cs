using System.Collections.Generic;

namespace DeepSpaceTransit;

internal static class CommuteMap
{
    internal static List<(int Origin, int Destination, int Riders)> Rank(
        IEnumerable<(int Origin, int Destination, int Riders)> flows)
    {
        var ranked = new List<(int Origin, int Destination, int Riders)>(flows);
        ranked.Sort((a, b) =>
        {
            int result = b.Riders.CompareTo(a.Riders);
            if (result == 0) result = a.Origin.CompareTo(b.Origin);
            if (result == 0) result = a.Destination.CompareTo(b.Destination);
            return result;
        });
        return ranked;
    }

    internal static List<(int Origin, int Destination, int Riders)> Select(
        List<(int Origin, int Destination, int Riders)> ranked, int station)
    {
        const int MaxArrows = 8, LocalArrows = 4;
        var selected = new List<(int Origin, int Destination, int Riders)>(MaxArrows);
        if (station >= 0)
            foreach (var link in ranked)
            {
                if (link.Origin != station && link.Destination != station) continue;
                selected.Add(link);
                if (selected.Count == LocalArrows) break;
            }
        foreach (var link in ranked)
        {
            if (selected.Count == MaxArrows) break;
            if (!selected.Contains(link)) selected.Add(link);
        }
        return selected;
    }
}
