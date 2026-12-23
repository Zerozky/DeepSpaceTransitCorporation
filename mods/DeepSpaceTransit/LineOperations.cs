using System;

namespace DeepSpaceTransit;

internal sealed class SegmentLoad
{
    internal readonly int From, To;
    internal int Riders, Seats, Denied;
    internal int Percent => LineOperations.Load(Riders, Seats);

    internal SegmentLoad(int from, int to, int denied)
    {
        From = from;
        To = to;
        Denied = denied;
    }
}

internal sealed class ServiceOperations
{
    internal int Ships, Departures, Boardings;
    internal long Fare, Upkeep, CorridorCost;
    internal long Net => Fare - Upkeep - CorridorCost;
}

internal sealed class LineOperations
{
    internal readonly SegmentLoad[] Segments;
    internal readonly int[] Stations;
    internal readonly RouteActivity Activity;
    internal readonly ServiceOperations[] Classes = new ServiceOperations[Fleet.Classes.Length];
    internal readonly int Boardings, SeatDenied, StationDenied, OverallLoad;
    internal readonly int Peak = -1;

    internal static int Load(long riders, long seats) => seats == 0 ? 0 : (int)(100 * riders / seats);

    // Start with the selected segment and include its contiguous high-load
    // neighbours. Never widen a manually chosen quiet segment.
    internal ServiceSpan BusySpan(Itinerary line, int segment)
    {
        int first = segment, last = segment;
        if (Segments[segment].Percent >= 70)
        {
            while (first > 0 && Segments[first - 1].Percent >= 70) first--;
            while (last + 1 < Segments.Length && Segments[last + 1].Percent >= 70) last++;
        }
        if (first == 0 && last == Segments.Length - 1) first = last = segment;
        return ServiceSpan.Between(line, first, last + 1);
    }

    internal LineOperations(Itinerary line, Traffic traffic)
    {
        Activity = traffic.Operations?.Get(line.Id) ?? new RouteActivity();
        Segments = new SegmentLoad[line.Path.Length - 1];
        Stations = new int[line.Path.Length - (line.Closed ? 1 : 0)];
        Array.Copy(line.Path, Stations, Stations.Length);
        var segmentByEdge = new int[traffic.Lines.Length];
        Array.Fill(segmentByEdge, -1);
        for (int i = 0; i < Segments.Length; i++)
        {
            int edge = line.Edge(i);
            segmentByEdge[edge] = i;
            Segments[i] = new SegmentLoad(line.Path[i], line.Path[i + 1], Activity.SeatDenied[edge]);
            SeatDenied += Segments[i].Denied;
        }
        foreach (int station in Stations) StationDenied += Activity.StationDenied[station];
        for (int kind = 0; kind < Classes.Length; kind++)
            Classes[kind] = new ServiceOperations { CorridorCost = Activity.CorridorCost[kind] };

        foreach (var run in traffic.Runs)
        {
            if (run.Route.Id != line.Id) continue;
            Boardings += run.Boardings;
            var service = Classes[run.Ship.Class];
            service.Ships++;
            service.Departures += run.Departures;
            service.Boardings += run.Boardings;
            service.Fare += run.Receipts;
            service.Upkeep += run.Maintenance * 100L;
            // The physical edge identifies a unique segment of the original
            // itinerary for a full run, a short turn, or a loop.
            for (int k = 0; k < run.Edges.Length; k++)
            {
                var segment = Segments[segmentByEdge[run.Edges[k]]];
                segment.Riders += run.Used[k];
                segment.Seats += run.Quota[k];
            }
        }

        long riders = 0, seats = 0;
        for (int i = 0; i < Segments.Length; i++)
        {
            var current = Segments[i];
            riders += current.Riders;
            seats += current.Seats;
            if (current.Seats == 0) continue;
            var previous = Peak < 0 ? null : Segments[Peak];
            if (previous == null || (long)current.Riders * previous.Seats > (long)previous.Riders * current.Seats)
                Peak = i;
        }
        OverallLoad = Load(riders, seats);
    }
}
