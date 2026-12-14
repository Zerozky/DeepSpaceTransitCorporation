using System;
using System.Collections.Generic;

namespace DeepSpaceTransit;

// One operating day's bidirectional pool. Each stretch has its own quota so
// a seat freed at an intermediate stop can be resold further down the line.
internal sealed class Sailing
{
    internal readonly Vessel Ship;
    internal readonly Itinerary Route;
    internal readonly int[] Edges, Quota, Used, Fares, Minutes;
    internal readonly int Departures, Maintenance;
    internal int Wait;
    internal int Boardings, Receipts;
    internal int Net => (Receipts + 50) / 100 - Maintenance;

    internal Sailing(Vessel ship, Itinerary route, LineFlow[] lines, int local = -1)
    {
        Ship = ship;
        Route = route;
        int n = route == null ? 1 : route.Path.Length - 1;
        Edges = new int[n];
        Quota = new int[n];
        Used = new int[n];
        Fares = new int[n];
        Minutes = new int[n];
        if (ship == null)
        {
            var leg = lines[local];
            Edges[0] = local;
            Quota[0] = leg.Capacity;
            Minutes[0] = leg.Minutes;
            Fares[0] = leg.Rate;
            return;
        }
        int duration = 0;
        for (int i = 0; i < n; i++)
        {
            int id = Edges[i] = route.Edge(i);
            var leg = lines[id];
            // A fast ship can overtake the local shuttle on a four-track corridor.
            int cap = leg.Grade switch { 1 => 105, 2 => 125, 3 => 160, _ => 180 };
            if (leg.Grade < 3 && !leg.Manual && ship.Class > 0) cap -= 5;
            int speed = Math.Min(ship.Spec.Speed, cap);
            int flight = Infrastructure.Minutes(Network.Routes[id], leg.Grade);
            Minutes[i] = (flight * 100 + speed / 2) / speed;
            Fares[i] = Traffic.ServiceRate(leg.Rate, ship.Class);
            duration += Minutes[i] + (i > 0 && route.Calls(i, ship.Class) ? 2 : 0);
        }
        Departures = Math.Clamp(60 / duration, 1, 4);
        Maintenance = ship.Spec.Upkeep;
        for (int i = 0; i < n; i++) Quota[i] = ship.Spec.Seats * Departures;
    }

    internal void AddRides(List<Ride> rides)
    {
        if (Ship == null)
        {
            var route = Network.Routes[Edges[0]];
            rides.Add(new Ride(this, 0, 1, route.A, route.B));
            return;
        }
        for (int i = 0; i < Edges.Length; i++)
            if (Route.Calls(i, Ship.Class))
                for (int j = i + 1; j <= Edges.Length; j++)
                    if (Route.Calls(j, Ship.Class)) rides.Add(new Ride(this, i, j, Route.Path[i], Route.Path[j]));
    }
}

// A single boarding between any two served stops. Pass-through stations
// neither consume terminal capacity nor incur a second wait or transfer.
internal sealed class Ride
{
    internal readonly Sailing Run;
    internal readonly int Start, End, A, B;
    internal readonly int[] Cost = new int[3];

    internal Ride(Sailing run, int start, int end, int a, int b)
    {
        Run = run;
        Start = start;
        End = end;
        A = a;
        B = b;
        for (int p = 0; p < 3; p++)
        {
            Cost[p] = run.Wait;
            for (int i = start; i < end; i++)
            {
                int dwell = i > start && run.Route.Calls(i, run.Ship.Class) ? 2 : 0;
                Cost[p] += run.Minutes[i] + dwell + Traffic.PricePenalty(Network.Routes[run.Edges[i]], run.Fares[i], p);
            }
        }
    }

    internal int Other(int station) => station == A ? B : A;
    internal int Bottleneck(int origin)
    {
        for (int i = Start; i < End; i++)
        {
            int segment = origin == A ? i : End - 1 - (i - Start);
            if (Run.Used[segment] == Run.Quota[segment]) return Run.Edges[segment];
        }
        return -1;
    }
}

internal sealed partial class Traffic
{
    internal readonly List<Sailing> Runs = new();
    private readonly List<Ride> rides = new();
    internal int Through, FleetCost;
    internal static int ServiceRate(int rate, int kind) => (rate * Fleet.Multipliers[kind] + 50) / 100;
    internal static int ManualCost(Route edge, int grade) =>
        OperatingCost(edge, 1, grade) - edge.Expenses + (edge.Expenses + 3) / 4;

    private void Schedule(Fleet fleet)
    {
        var active = new List<(Vessel ship, Itinerary route)>();
        foreach (var ship in fleet.Ships)
        {
            if (ship.Line == 0) continue;
            var route = fleet.Route(ship.Line);
            if (route.Paused) continue;
            bool open = true;
            for (int k = 0; k < route.Path.Length - 1; k++) open &= Lines[route.Edge(k)].Capacity > 0;
            if (!open) continue;
            active.Add((ship, route));
            if (route.Replace)
                for (int k = 0; k < route.Path.Length - 1; k++) Lines[route.Edge(k)].Manual = true;
            for (int i = 0; i < route.Path.Length; i++)
                if (route.Calls(i, ship.Class)) Stops[route.Path[i]].Active = true;
        }

        foreach (var item in active)
        {
            var run = new Sailing(item.ship, item.route, Lines);
            Runs.Add(run);
            FleetCost += run.Maintenance;
        }

        // Divide each physical ceiling proportionally, including the bundled
        // local shuttle. Reserve at least one seat per active service.
        for (int id = 0; id < Lines.Length; id++)
        {
            var flow = Lines[id];
            if (flow.Capacity == 0) continue;
            var edge = Network.Routes[id];
            var users = new List<(Sailing run, int segment)>();
            if (!flow.Manual)
            {
                Stops[edge.A].Active = Stops[edge.B].Active = true;
                var local = new Sailing(null, null, Lines, id);
                users.Add((local, 0));
                local.AddRides(rides);
            }
            else flow.Cost = ManualCost(edge, flow.Grade);
            Expenses += flow.Cost;
            foreach (var run in Runs)
            {
                int k = Array.IndexOf(run.Edges, id);
                if (k >= 0) users.Add((run, k));
            }
            int requested = 0;
            foreach (var u in users) requested += u.run.Quota[u.segment];
            int capacity = flow.Capacity = Math.Min(requested, Seats(2, flow.Grade));
            int remaining = capacity - users.Count, demand = requested - users.Count;
            foreach (var u in users)
            {
                int weight = u.run.Quota[u.segment] - 1;
                int share = demand == 0 ? 0 : (remaining * weight + demand / 2) / demand;
                u.run.Quota[u.segment] = 1 + share;
                remaining -= share;
                demand -= weight;
            }
        }
        // Passengers can board the next ship of the same stopping pattern.
        foreach (var run in Runs)
        {
            int departures = 0;
            foreach (var other in Runs)
                if (run.Route.Id == other.Route.Id && run.Ship.Class == other.Ship.Class)
                    departures += other.Departures;
            run.Wait = Math.Max(2, (12 + departures - 1) / departures);
            run.AddRides(rides);
        }
    }
}
