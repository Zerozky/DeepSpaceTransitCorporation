using System;
using System.Collections.Generic;

namespace DeepSpaceTransit;

// One operating day's bidirectional pool. Each stretch has its own quota so
// a seat freed at an intermediate stop can be resold further down the line.
internal sealed class Sailing
{
    internal readonly Vessel Ship;
    internal readonly Itinerary Route;
    internal readonly int[] Edges, Quota, Used, Fares, BaseRates, Minutes;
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
        BaseRates = new int[n];
        Minutes = new int[n];
        if (ship == null)
        {
            var leg = lines[local];
            Edges[0] = local;
            Quota[0] = leg.Capacity;
            Minutes[0] = leg.Minutes;
            BaseRates[0] = Fares[0] = leg.Rate;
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
            BaseRates[i] = leg.Rate;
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
                    if (Route.Path[i] != Route.Path[j] && Route.Calls(j, Ship.Class)) rides.Add(new Ride(this, i, j, Route.Path[i], Route.Path[j]));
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
        // Keep player-set prices fully effective. Value the service premium
        // once per journey, separately from the base fare on each leg.
        bool express = false;
        for (int i = start + 1; i < end; i++)
            if (!run.Route.Calls(i, run.Ship.Class)) { express = true; break; }
        int premium = 0;
        for (int i = start; i < end; i++)
        {
            bool pass = i > start && !run.Route.Calls(i, run.Ship.Class);
            int minutes = run.Minutes[i] + (i > start && !pass ? 2 : 0);
            int rate = express ? run.BaseRates[i] : run.Fares[i];
            premium += run.Fares[i] - rate;
            for (int p = 0; p < 3; p++)
                Cost[p] += minutes + Traffic.PricePenalty(Network.Routes[run.Edges[i]], rate, p);
        }
        // Riders planning a non-stop stretch time their arrival to the timetable.
        int wait = express ? Math.Min(run.Wait, 5) : run.Wait;
        for (int p = 0; p < 3; p++)
        {
            int weight = p switch { 0 => 8, 1 => 35, _ => 3 };
            Cost[p] += wait + (premium * weight + 50) / 100;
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
        // An explicit request to retain local service also works on newly
        // laid track. A competing active takeover still wins below.
        foreach (var line in fleet.Routes)
            if (!line.Replace && !line.Paused)
                for (int i = 0; i + 1 < line.Path.Length; i++) Lines[line.Edge(i)].Manual = false;
        foreach (var ship in fleet.Ships)
        {
            if (ship.Line == 0) continue;
            var route = ship.Span.Service(fleet.Route(ship.Line));
            if (route.Paused) continue;
            bool open = true;
            for (int k = 0; k < route.Path.Length - 1; k++) open &= Lines[route.Edge(k)].Capacity > 0;
            if (!open) continue;
            active.Add((ship, route));
            if (route.Replace)
                for (int k = 0; k < route.Path.Length - 1; k++) Lines[route.Edge(k)].Manual = true;
            for (int i = 0; i < route.Path.Length; i++)
                if (route.Calls(i, ship.Class))
                {
                    var stop = Stops[route.Path[i]];
                    stop.Active = true;
                    stop.Fast |= ship.Class > 0;
                    stop.Local |= ship.Class == 0;
                }
        }

        foreach (var item in active)
        {
            var run = new Sailing(item.ship, item.route, Lines);
            Runs.Add(run);
            FleetCost += run.Maintenance;
        }

        // Every service using the same physical corridor shares both limits.
        // Local shuttles retain their reserved capacity outside the fleet pool.
        var quota = new (long Planned, long Carry)[Lines.Length];
        foreach (var run in Runs)
            for (int k = 0; k < run.Edges.Length; k++)
            {
                int id = run.Edges[k];
                Lines[id].Departures += run.Departures;
                quota[id].Planned += run.Quota[k];
            }
        for (int id = 0; id < Lines.Length; id++)
        {
            var flow = Lines[id];
            if (flow.Capacity == 0) continue;
            var edge = Network.Routes[id];
            if (flow.Manual)
            {
                flow.Capacity = 0;
                flow.Cost = flow.Departures == 0 ? 0 : ManualCost(edge, flow.Grade);
            }
            else
            {
                Stops[edge.A].Active = Stops[edge.B].Active = true;
                Stops[edge.A].Local = Stops[edge.B].Local = true;
                new Sailing(null, null, Lines, id).AddRides(rides);
            }
            Expenses += flow.Cost;
        }
        // Apply the tighter ratio once. Carry fractions between ships so
        // total seats = min(fleet limit, floor(planned * allowed / requested)).
        foreach (var run in Runs)
            for (int k = 0; k < run.Edges.Length; k++)
            {
                int edge = run.Edges[k];
                var flow = Lines[edge];
                int allowed = Math.Min(flow.Departures, Slots(flow.Grade));
                int seats = FleetSeats(flow.Grade);
                ref var pool = ref quota[edge];
                if (flow.Departures > allowed || pool.Planned > seats)
                {
                    bool seatLimit = pool.Planned * allowed > (long)seats * flow.Departures;
                    long denominator = seatLimit ? pool.Planned : flow.Departures;
                    long scaled = (long)run.Quota[k] * (seatLimit ? seats : allowed) + pool.Carry;
                    pool.Carry = scaled % denominator;
                    run.Quota[k] = (int)(scaled / denominator);
                }
                flow.Capacity += run.Quota[k];
            }
        // Passengers can board the next ship of the same stopping pattern.
        var serviceCounts = new Dictionary<(int line, int kind, ServiceSpan span), int>();
        foreach (var run in Runs)
        {
            var key = (run.Route.Id, run.Ship.Class, run.Ship.Span);
            serviceCounts.TryGetValue(key, out int count);
            serviceCounts[key] = count + run.Departures;
        }
        foreach (var run in Runs)
        {
            int departures = serviceCounts[(run.Route.Id, run.Ship.Class, run.Ship.Span)];
            run.Wait = Math.Max(2, (12 + departures - 1) / departures);
            run.AddRides(rides);
        }
    }
}
