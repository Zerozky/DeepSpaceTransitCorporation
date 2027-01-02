using System;
using System.Collections.Generic;

namespace DeepSpaceTransit;

internal sealed class LineFlow
{
    internal int Grade, Fare, Frequency, Capacity, Riders, Blocked, Cost, Rate, Minutes;
    internal bool Manual;
    internal int Departures;
    internal int Express, Limited, FareAdjustment;
    internal FareMix Mix;
    internal int Revenue => ((Riders - Express - Limited) * Rate + Express * Traffic.ServiceRate(Rate, 1) +
        Limited * Traffic.ServiceRate(Rate, 2) + FareAdjustment + 50) / 100;
    internal int Net => Revenue - Cost;
}

internal sealed class StationFlow
{
    internal Facility Facilities;
    internal bool Active, Fast, Local;
    internal bool Connection => Fast && Local;
    internal int TransferCost => (Facilities & Facility.Transfer) != 0
        ? (Connection ? 0 : 3) : (Connection ? 2 : 9);
    internal int Requests, Commuters, Shoppers, Tourists;
    internal int Access, ReachableJobs, ReachableResidents;
    internal int Capacity, Entries, Exits, Transfers, Blocked;
    internal int Used => Entries + Exits + Transfers;
}

// One deterministic day. The preview, construction quote and sleep hook all use
// the same model. Each completed trip reserves every leg and station together.
internal sealed partial class Traffic
{
    internal readonly LineFlow[] Lines = new LineFlow[Network.Routes.Length];
    internal readonly StationFlow[] Stops = new StationFlow[Network.Stations.Length];
    internal readonly int[] Requested = new int[3], Served = new int[3];
    internal readonly bool Weekend;
    internal int Demand, Trips, Transfers, LocalToFast, Diverted, Revenue, Expenses;
    internal int Missed => Demand - Trips;
    internal int Retail, Maintenance;
    internal int Net => Revenue + Retail - Expenses - Maintenance - FleetCost;
    internal readonly District[] Areas;
    internal readonly List<(int Origin, int Destination, int Riders)> CommuteFlows = new();
    internal readonly OperationsTrace Operations;
    internal readonly int Rent;
    internal bool Dispatch => Expenses > 0 && Net + Rent >= 0;
    internal int ChargedFleetCost => Dispatch ? FleetCost : 0;
    internal int Payout => Rent + (Dispatch ? Net : 0);

    private const int DetourLimit = 16, Infinity = 100000;
    private readonly int n = Network.Stations.Length;
    private readonly int[][,] cost = new int[3][,], first = new int[3][,];
    private readonly bool variableFares;
    private bool dirty;

    internal static int Throughput(int level) => level switch { 1 => 360, 2 => 900, 3 => 2300, 4 => 6800, 5 => 24000, _ => 0 };
    internal static int Seats(int frequency, int grade = 1) =>
        ((frequency switch { 0 => 64, 1 => 112, _ => 176 }) *
        (grade switch { 2 => 180, 3 => 600, 4 => 4000, _ => 100 }) + 50) / 100;

    // Local shuttles have a reserved timetable. Additional slots serve private ships.
    internal static int Slots(int grade) => grade switch { 1 => 10, 2 => 40, 3 => 64, 4 => 96, _ => 0 };
    // Extra departures for smaller ships must stay inside the v13 passenger limits.
    internal static int FleetSeats(int grade) => grade switch { 1 => 4800, 2 => 10560, 3 => 20160, 4 => 34560, _ => 0 };
    internal static int MaxCapacity(int grade) => Seats(2, grade) + FleetSeats(grade);

    internal static int OperatingCost(Route route, int frequency, int grade = 1) =>
        (route.Expenses * (frequency switch { 0 => 55, 1 => 100, _ => 155 }) + 50) / 100 +
        (route.Expenses * (grade switch { 2 => 35, 3 => 85, 4 => 175, _ => 0 }) + 50) / 100;

    internal static LineFlow ServiceFlow(Route edge, int frequency, int grade, int fare) => new()
    {
        Grade = grade, Fare = fare, Frequency = frequency, Capacity = Seats(frequency, grade),
        Rate = Infrastructure.Rate(edge, fare), Cost = OperatingCost(edge, frequency, grade),
        Minutes = Infrastructure.Minutes(edge, grade) + (frequency switch { 0 => 12, 1 => 6, _ => 3 })
    };

    internal Traffic(Ledger ledger, int day, int preview = -1, int frequency = -1, bool analyze = false)
    {
        Areas = ledger.Land.Snapshot();
        Rent = ledger.Land.Rent;
        Weekend = (day - 1) % 7 >= 5;
        for (int i = 0; i < n; i++)
            Stops[i] = new StationFlow { Capacity = Infrastructure.Capacity(ledger.Levels[i], ledger.Equipment[i]),
                Facilities = ledger.Equipment[i] };
        for (int i = 0; i < Lines.Length; i++)
        {
            var route = Network.Routes[i];
            var service = ledger.Lines[i];
            if (!service.Running && i != preview) { Lines[i] = new LineFlow(); continue; }
            int f = i == preview && frequency >= 0 ? frequency : service.Frequency;
            bool fleetOnly = f == Service.FleetOnly || (!service.Built && i == preview && frequency < 0);
            var flow = Lines[i] = ServiceFlow(route, fleetOnly ? 1 : f, service.Grade, service.Fare);
            flow.Manual = fleetOnly;
            variableFares |= service.Fare != 2;
            if (Stops[route.A].Capacity == 0) Stops[route.A].Capacity = Throughput(1);
            if (Stops[route.B].Capacity == 0) Stops[route.B].Capacity = Throughput(1);
        }
        Schedule(ledger.Fleet);
        if (analyze) Operations = new OperationsTrace(Runs, Lines);
        variableFares |= Runs.Count > 0;
        if (Expenses == 0) return;
        for (int p = 0; p < 3; p++)
        {
            cost[p] = p == 0 || variableFares ? new int[n, n] : cost[0];
            first[p] = p == 0 || variableFares ? new int[n, n] : first[0];
        }
        if (rides.Count > 128) pairs = new DirectIndex(rides, n);
        FindPaths();
        Allocate();
        for (int i = 0; i < Stops.Length; i++)
        {
            var stop = Stops[i];
            if (!stop.Active) continue;
            if ((stop.Facilities & Facility.Shops) != 0) Retail += Infrastructure.ShopRevenue(stop.Used);
            if ((stop.Facilities & Facility.Special) != 0) Maintenance += Specialty.At(i).Upgrade.Maintenance;
            foreach (var item in Infrastructure.Facilities)
                if ((stop.Facilities & item.Kind) != 0) Maintenance += item.Maintenance;
        }
        foreach (var flow in Lines) Revenue += flow.Revenue;
    }

    // First-edge matrix on the residual network. All edge weights are positive.
    // Charge the transfer penalty only when joining two nonempty paths.
    private void FindPaths()
    {
        dirty = false;
        for (int p = 0; p < (variableFares ? 3 : 1); p++) FindPaths(p, cost[p], first[p]);
    }

    // Preserve the standard fare baseline. Price changes affect both the
    // initial destination demand and residual routing after a bottleneck.
    internal static int PricePenalty(Route route, int rate, int purpose)
    {
        int delta = rate - route.Rate;
        int weight = purpose switch { 0 => 65, 1 => 85, _ => 25 };
        return route.Rate / 4 + Math.Sign(delta) * ((Math.Abs(delta) * weight + 50) / 100);
    }

    // Direct rides have fixed costs and only lose seats during allocation.
    // A still-available winner cannot be displaced. Each pair's chain keeps
    // the original tie order. -1 means unexamined and -2 means exhausted.
    private sealed class DirectIndex
    {
        private readonly int[] heads, next, winners;
        private readonly int count;

        internal DirectIndex(List<Ride> rides, int n)
        {
            heads = new int[n * (n - 1) / 2];
            next = new int[rides.Count];
            var pairs = new int[n * n];
            for (int i = rides.Count - 1; i >= 0; i--)
            {
                var r = rides[i];
                int key = r.A * n + r.B;
                if (pairs[key] == 0)
                {
                    heads[count] = -1;
                    pairs[key] = pairs[r.B * n + r.A] = ++count;
                }
                int pair = pairs[key] - 1;
                next[i] = heads[pair];
                heads[pair] = i;
            }
            winners = new int[count * 3];
            Array.Fill(winners, -1);
        }

        internal void Fill(Traffic traffic, int purpose, int[,] cost, int[,] first)
        {
            var rides = traffic.rides;
            for (int p = 0; p < count; p++)
            {
                int head = heads[p], key = purpose * count + p;
                int a = rides[head].A, b = rides[head].B;
                int best = winners[key];
                if (best == -2 || traffic.Full(a) || traffic.Full(b)) continue;
                if (best < 0 || rides[best].Bottleneck(a) >= 0)
                {
                    int price = Infinity;
                    best = -2;
                    for (int id = head; id >= 0; id = next[id])
                    {
                        var ride = rides[id];
                        if (ride.Cost[purpose] >= price || ride.Bottleneck(a) >= 0) continue;
                        best = id;
                        price = ride.Cost[purpose];
                    }
                    winners[key] = best;
                    if (best < 0) continue;
                }
                cost[a, b] = cost[b, a] = rides[best].Cost[purpose];
                first[a, b] = first[b, a] = best;
            }
        }
    }

    private readonly DirectIndex pairs;

    private readonly int[] neighbors = new int[Network.Stations.Length];
    private void FindPaths(int purpose, int[,] cost, int[,] first)
    {
        for (int a = 0; a < n; a++)
            for (int b = 0; b < n; b++)
                cost[a, b] = a == b ? 0 : Infinity;
        if (pairs != null) pairs.Fill(this, purpose, cost, first);
        else for (int i = 0; i < rides.Count; i++)
        {
            var ride = rides[i];
            int a = ride.A, b = ride.B;
            if (ride.Cost[purpose] >= cost[a, b] || Full(a) || Full(b) || ride.Bottleneck(a) >= 0) continue;
            cost[a, b] = cost[b, a] = ride.Cost[purpose];
            first[a, b] = first[b, a] = i;
        }
        // A ride has the same cost in both directions. Only pairs reachable
        // from k can improve. Paths leaving k on the same ride would backtrack.
        for (int k = 0; k < n; k++)
        {
            int size = 0;
            int penalty = Stops[k].TransferCost;
            for (int a = 0; a < n; a++)
            {
                if (a == k || cost[k, a] == Infinity) continue;
                int prefix = cost[k, a] + penalty;
                int next = first[k, a];
                for (int j = 0; j < size; j++)
                {
                    int b = neighbors[j];
                    if (first[k, b] == next) continue;
                    int via = prefix + cost[k, b];
                    if (via >= cost[a, b]) continue;
                    cost[a, b] = cost[b, a] = via;
                    first[a, b] = first[a, k];
                    first[b, a] = first[b, k];
                }
                neighbors[size++] = a;
            }
        }
    }

    private bool Full(int station) => Stops[station].Used == Stops[station].Capacity;

    private sealed class Group
    {
        internal int Origin, Destination, Purpose, Count, Budget, Served;
    }

    // Large cities have local trips too. Damp the intercity component above 36,000.
    private static int Intercity(int count) => count <= 36000 ? count : 36000 + (count - 36000) / 5;

    private void Allocate()
    {
        var groups = new List<Group>();
        int rounds = 0;
        for (int a = 0; a < n; a++)
        {
            var from = Areas[a];
            var origin = Stops[a];
            int firstGroup = groups.Count, requested = 0;
            int bestJobs = 0, workplace = -1;
            for (int b = 0; b < n; b++)
            {
                if (a == b || cost[0][a, b] == Infinity) continue;
                var to = Areas[b];
                // Calibrated game-scale gravity model. A remote destination loses
                // demand as the square of the generalized cost of getting there.
                double access = 32.0 / (12 + cost[0][a, b]);
                int jobs = (int)(to.Jobs * access * access);
                origin.ReachableJobs += jobs;
                if (jobs > bestJobs) { bestJobs = jobs; workplace = b; }
                origin.ReachableResidents += (int)(to.Population * access * access);
                origin.Access = Math.Min(38, origin.Access + (int)(10 * access));
                void Add(int purpose, double attraction)
                {
                    int price = cost[purpose][a, b];
                    double reach = 32.0 / (12 + price);
                    double scale = Intercity(from.Population) / 1000.0 * reach * reach;
                    // Ground feeders grow demand, never free capacity or free flights.
                    if ((origin.Facilities & Facility.Bus) != 0) scale *= 1.15;
                    if ((Stops[b].Facilities & Facility.Special) != 0 &&
                        Specialty.At(b) is Specialty specialty && specialty.Purpose == purpose)
                        scale *= 1 + specialty.Bonus / 100.0;
                    if (purpose == 0 && from.Focus == Use.Housing) scale *= 1.08;
                    if (purpose + 2 == (int)to.Focus) scale *= 1.12;
                    int count = (int)(scale * attraction + 0.5);
                    if (count == 0) return;
                    groups.Add(new Group { Origin = a, Destination = b, Purpose = purpose,
                        Count = count, Budget = price + DetourLimit });
                    requested += count;
                }
                Add(0, Intercity(to.Jobs) / 5000.0 * (Weekend ? 0.42 : 1));
                Add(1, to.Prosperity / 70.0 * (b == 3 ? 1.8 : 1) * (Weekend ? 1.45 : 1));
                Add(2, ((b == 6 ? 2.6 : to.Prosperity / 380.0) + to.Visitors / 80.0 +
                    ((Stops[b].Facilities & Facility.Lounge) != 0 ? 1 : 0)) * (Weekend ? 2.5 : 1));
            }

            // In a small settlement, every individual destination can round
            // to zero. A finished residence with access to a job market can
            // request one real commute, subject to the same seats and fares.
            if (!from.Site.Classic && requested == 0 && from.Supply[(int)Use.Housing] > 0 &&
                origin.ReachableJobs >= City.CommuterMarket)
            {
                requested = 1;
                groups.Add(new Group { Origin = a, Destination = workplace, Purpose = 0,
                    Count = 1, Budget = cost[0][a, workplace] + DetourLimit });
            }

            // More destinations compete for the same residents. Above six
            // daily trips per thousand, retain a quarter of additional demand.
            // Split the resulting integer total without losing small flows
            // repeatedly to rounding at every destination.
            int threshold = Math.Max(1, from.Population * 6 / 1000);
            if ((origin.Facilities & Facility.Bus) != 0) threshold = threshold * 115 / 100;
            int remaining = from.Site.Classic || requested <= threshold ? requested :
                threshold + (requested - threshold) / 4;
            for (int i = firstGroup; i < groups.Count; i++)
            {
                var group = groups[i];
                int count = (int)(((long)group.Count * remaining + requested / 2) / requested);
                requested -= group.Count;
                remaining -= count;
                group.Count = count;
                rounds = Math.Max(rounds, count);
                Requested[group.Purpose] += count;
                origin.Requests += count;
                Stops[group.Destination].Requests += count;
                Demand += count;
            }
        }

        // Spread each OD group proportionally across the day, including small
        // groups. Rotate the tie-break to avoid filling a hub in station-ID order.
        var preferred = new int[3][,];
        for (int p = 0; p < 3; p++) preferred[p] = (int[,])first[p].Clone();
        for (int t = 0; t < rounds; t++)
            for (int j = 0; j < groups.Count; j++)
            {
                int idx = (j + t) % groups.Count;
                var group = groups[idx];
                if (group.Count == 0) continue;
                int phase = idx * 37 % rounds;
                if ((t * group.Count + phase) % rounds >= group.Count) continue;
                if (dirty) FindPaths();
                if (cost[group.Purpose][group.Origin, group.Destination] > group.Budget)
                    RecordBlock(group.Origin, group.Destination, preferred[group.Purpose]);
                else
                    Board(group, preferred[group.Purpose]);
            }
        if (Operations != null)
            foreach (var group in groups)
                if (group.Purpose == 0 && group.Served > 0)
                    CommuteFlows.Add((group.Origin, group.Destination, group.Served));
    }

    private void Board(Group group, int[,] preferred)
    {
        int a = group.Origin, b = group.Destination;
        Stops[a].Entries++;
        dirty |= Full(a);
        bool diverted = false;
        bool fromLocal = false;
        RouteActivity previous = null;
        while (a != b)
        {
            int id = first[group.Purpose][a, b];
            diverted |= id != preferred[a, b];
            var ride = rides[id];
            var run = ride.Run;
            int next = ride.Other(a);
            if (Operations != null)
            {
                Operations.Arrivals.Append(ride, a);
                var activity = Operations.Get(run);
                if (activity != null)
                {
                    activity.Boarded[a]++;
                    activity.Alighted[next]++;
                    if (a != group.Origin) activity.Transfers[a]++;
                }
                // When both rides are on this line, count one interchange.
                if (previous != null && previous != activity) previous.Transfers[a]++;
                previous = activity;
            }
            bool local = run.Ship == null || run.Ship.Class == 0;
            if (fromLocal && !local) LocalToFast++;
            fromLocal = local;
            run.Boardings++;
            Through += ride.End - ride.Start - 1;
            for (int i = ride.Start; i < ride.End; i++)
            {
                var flow = Lines[run.Edges[i]];
                flow.Riders++;
                if (run.Ship?.Class == 1) flow.Express++;
                if (run.Ship?.Class == 2) flow.Limited++;
                if (run.Tier >= 0 && run.Tier != flow.Fare)
                {
                    (flow.Mix ??= new FareMix()).Add(run.Ship.Class, run.Tier);
                    flow.FareAdjustment += run.Fares[i] - ServiceRate(flow.Rate, run.Ship.Class);
                }
                run.Receipts += run.Fares[i];
                dirty |= ++run.Used[i] == run.Quota[i];
            }
            a = next;
            if (a == b) Stops[a].Exits++;
            else
            {
                Stops[a].Transfers++;
                Transfers++;
            }
            dirty |= Full(a);
        }
        Operations?.Arrivals.Finish(group.Origin, b);
        if (diverted) Diverted++;
        if (group.Purpose == 0)
        {
            Stops[b].Commuters++;
            if (Operations != null) group.Served++;
        }
        if (group.Purpose == 1) Stops[b].Shoppers++;
        if (group.Purpose == 2) Stops[b].Tourists++;
        Served[group.Purpose]++;
        Trips++;
    }

    // Attribute each missed passenger once, to the first saturated resource on
    // their original itinerary. No partial boarding or revenue from a failed trip.
    private void RecordBlock(int a, int b, int[,] preferred)
    {
        Sailing incoming = null;
        while (a != b && !Full(a))
        {
            var ride = rides[preferred[a, b]];
            int id = ride.Bottleneck(a);
            if (id >= 0)
            {
                Lines[id].Blocked++;
                var activity = Operations?.Get(ride.Run);
                if (activity != null) activity.SeatDenied[id]++;
                return;
            }
            incoming = ride.Run;
            a = ride.Other(a);
        }
        Stops[a].Blocked++;
        if (Operations != null)
        {
            // Assign a full transfer/origin station to the service waiting to
            // board there, and a full final station to the incoming service.
            var activity = Operations.Get(a == b ? incoming : rides[preferred[a, b]].Run);
            if (activity != null) activity.StationDenied[a]++;
        }
    }
}
