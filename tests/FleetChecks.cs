using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckFleetPages()
    {
        Check(TransitPanel.ShipRange(59, 0) == (0, 3, 0, 24) &&
            TransitPanel.ShipRange(59, 1) == (1, 3, 24, 48) &&
            TransitPanel.ShipRange(59, 2) == (2, 3, 48, 59), "59 ships fill two pages and 11 final slots");
        Check(TransitPanel.ShipRange(0, 2) == (0, 0, 0, 0) &&
            TransitPanel.ShipRange(24, 2) == (0, 1, 0, 24) &&
            TransitPanel.ShipRange(48, -1) == (0, 2, 0, 24), "ship pages clamp after filters and removals");
        bool contiguous = true;
        for (int count = 1; count <= 517; count++)
        {
            int next = 0;
            for (int page = 0; page < (count + 23) / 24; page++)
            {
                var range = TransitPanel.ShipRange(count, page);
                contiguous &= range.page == page && range.start == next && range.end > next && range.end <= next + 24;
                next = range.end;
            }
            contiguous &= next == count;
        }
        Check(contiguous, "fleet pagination covers 1 to 517 ships once each");
        var fleet = new Fleet();
        for (int id = 1; id <= 59; id++)
            fleet.Ships.Add(new Vessel { Id = id, Line = id % 7, Model = id % 6, Class = id % 7 == 0 ? 0 : id % 3 });
        var sorted = TransitPanel.OrderedShips(fleet);
        Check(Enumerable.Range(0, 8).All(line => TransitPanel.OrderedShips(fleet, line)
                .SequenceEqual(sorted.Where(ship => ship.Line == line))) &&
            fleet.Ships.Select(ship => ship.Id).SequenceEqual(Enumerable.Range(1, 59)),
            "idle, assigned and empty filters preserve roster sorting and simulation order");
    }

    private static void CheckFleet(Action sleep, Action save, Action restore)
    {
        CheckSpans();
        CheckFleetPages();
        CheckDispatchMotion();
        CheckFleetDecisions();
        Reset(2, 350000);
        Ledger Read() => Ledger.Load(StoreStation.GetDayCounter());
        string State() => ModHelper.GetModData(Ledger.ModId, Ledger.Key, null);
        int Cash() => PlayerStore.Instance.GetCash();
        Traffic Today() => new(Read(), StoreStation.GetDayCounter());
        void Rejected(Action change, string label)
        {
            var raw = State();
            int before = Cash();
            try { change(); }
            catch (InvalidOperationException)
            {
                Check(before == Cash() && raw == State(), label);
                return;
            }
            throw new Exception("accepted invalid fleet order: " + label);
        }

        const string legacy = "6|1100000000|0,1,1,1,1,8,1,87,8,1,2,0|1,0,0|106,106,100,100,100,100,100,100,100,100|FAAAAAAAAAA|H1|D1,0,87,0,0,0,0,0:1:87:1:2";
        ModHelper.SetModData(Ledger.ModId, Ledger.Key, legacy);
        Check(Today().Trips == 112 && Today().Payout == 12 && Read().History.Latest.Paid == 8 &&
            Read().Fleet.Ships.Count == 0 && State() == legacy, "v0.6 automatic service, history and cash unchanged on view");
        Ledger.Upgrade(0, 1);
        LegacyTracks.Build(1);
        var auto = Today();
        var draft = new Itinerary { Name = "通勤快线", Path = new[] { 1, 0, 2 }, Color = 2, Express = 2 };
        var plan = Investment.Configure(Read(), 2, draft);
        draft.Path[2] = 9;
        Ledger.Invest(plan);
        Check(Read().Fleet.Route(1).Path[2] == 2 && Today().Trips == auto.Trips && State().StartsWith(Ledger.BaseVersion + "|"),
            "creating a route snapshots its path and keeps the bundled service");
        Rejected(() => Ledger.Invest(plan), "stale route order rejected");
        Rejected(() => Investment.Configure(Read(), 2, draft), "disconnected segments rejected");
        draft.Path = new[] { 1, 0, 1 };
        Rejected(() => Investment.Configure(Read(), 2, draft), "route loop rejected");
        var forecast = new Forecast(Read(), 2);
        var options = forecast.PurchaseOptions(1, 0);
        Check(options.Length == Fleet.Models.Length && ReferenceEquals(options, forecast.PurchaseOptions(1, 0)) &&
              !ReferenceEquals(options, forecast.PurchaseOptions(1, 1)), "purchase comparison cache scoped to service");
        var buy = Investment.Purchase(Read(), 2, 1, 1, 0);
        Check(buy.Result.Lines[0].Capacity == buy.Result.Runs[0].Departures * Fleet.Models[1].Seats &&
              options[5].Result.Lines[0].Capacity > buy.Result.Lines[0].Capacity,
              "private departures replace legacy service and larger hulls carry more");
        int cash = Cash();
        Ledger.Invest(buy);
        var service = Today();
        Check(service.Runs.Count == 1 && cash - Cash() == 180 && service.Payout == buy.Result.Payout &&
              service.Through > 0 && service.Transfers < auto.Transfers && service.FleetCost == 16,
              "true through boarding removes transfer and charges ship upkeep once");
        Console.WriteLine($"Three stations: automatic {auto.Trips}/{auto.Transfers}/{auto.Payout}, direct {service.Trips}/{service.Transfers}/{service.Payout}, through {service.Through}");
        cash = Cash();
        sleep();
        save();
        restore();
        sleep();
        var actual = Read();
        Check(actual.History.Latest.Transfers == service.Transfers && actual.History.Latest.Through == service.Through &&
              actual.Fleet.Ship(1).Days == 1 && actual.Fleet.Ship(1).Riders == service.Runs[0].Boardings &&
              actual.Fleet.Ship(1).Earnings == service.Runs[0].Net && Cash() == cash + service.Payout,
              "v0.7 ES3 replay, per-vessel statistics and settlement");

        var work = Read().Fleet.Route(1).Copy();
        Ledger.Invest(Investment.Assign(Read(), 2, 1, 1, 2));
        var nonstop = Today();
        Check(nonstop.Stops[0].Used == 0 && !nonstop.Stops[0].Active && nonstop.Through == nonstop.Trips &&
              nonstop.Lines[0].Limited == nonstop.Trips && nonstop.Lines[1].Limited == nonstop.Trips &&
              nonstop.Lines[0].Manual && nonstop.Runs[0].Fares[0] == 26 && nonstop.Trips > 0,
              "limited skips intermediate terminal without skipping physical fares or capacity");
        Ledger.Invest(Investment.Assign(Read(), 2, 1, 1, 1));
        Check(Today().Stops[0].Used > 0 && Today().Runs[0].Fares[0] == 19, "express calls at selected stop with 120 percent tariff");
        Ledger.SetRunning(1, false);
        Check(Today().Runs.Count == 0 && Today().FleetCost == 0 && !Today().Lines[0].Manual && Today().Trips == 112,
              "break in route restores automatic local on remaining corridor");
        Ledger.SetRunning(1, true);
        Check(Today().Runs.Count == 1, "broken route automatically resumes");
        work.Paused = true;
        Ledger.Invest(Investment.Configure(Read(), 2, work));
        Check(Today().Payout == auto.Payout && Today().FleetCost == 0, "paused service restores base timetable");
        work.Paused = false;
        Ledger.Invest(Investment.Configure(Read(), 2, work));
        Ledger.Invest(Investment.Assign(Read(), 2, 1, 0, 0));
        Check(Today().FleetCost == 0 && Today().Payout == auto.Payout, "berthing the last ship restores bundled shuttle");
        Rejected(() => Investment.Purchase(Read(), 2, 2, 1, 3), "invalid class rejected");
        Rejected(() => Investment.Assign(Read(), 2, 1, 100, 0), "unknown service rejected");
        cash = Cash();
        PlayerStore.Instance.playerCash = 79;
        Rejected(() => Ledger.Invest(Investment.Purchase(Read(), 2, 0, 1, 0)), "insufficient ship purchase atomic");
        PlayerStore.Instance.playerCash = cash;
        Ledger.Invest(Investment.Purchase(Read(), 2, 0, 0, 0));
        var pick = Investment.AutoAssign(Read(), 2, 1, 0);
        Check(pick.Result.Payout == Math.Max(Investment.Assign(Read(), 2, 1, 1, 0).Result.Payout,
              Investment.Assign(Read(), 2, 2, 1, 0).Result.Payout) && Today().Runs.Count == 0,
              "automatic choice maximizes payout from idle ships without mutation");
        Ledger.Invest(pick);
        var sale = Investment.SellShip(Read(), 2, 2);
        Ledger.Invest(sale);
        Check(Cash() == cash - 24 && Read().Fleet.Ships.Count == 1 && Today().Payout == sale.Result.Payout,
              "discounted resale removes ship, no arbitrage");
        Rejected(() => Ledger.Invest(sale), "no duplicate sale");
        Ledger.Invest(Investment.Withdraw(Read(), 2, 1));
        Check(Read().Fleet.Ship(1).Line == 0 && Read().Fleet.Routes.Count == 0 && Today().Payout == auto.Payout,
              "withdrawing a line returns vessels and keeps physical network");
        Ledger.Invest(Investment.Configure(Read(), 2, new Itinerary { Name = "东西干线", Path = new[] { 1, 0, 2 }, Color = 4 }));
        Ledger.Invest(Investment.Assign(Read(), 2, 1, 2, 0));
        var pristine = State();
        var reportTail = pristine.Substring(pristine.LastIndexOf("|D", StringComparison.Ordinal));
        var fields = reportTail.Split(',');
        fields[7] = "999999";
        ModHelper.SetModData(Ledger.ModId, "company", pristine.Replace(reportTail, string.Join(",", fields)));
        Rejected(() => Ledger.Settle(), "corrupt through history cannot overwrite company");
        fields = reportTail.Split(',');
        fields[8] = "0";
        ModHelper.SetModData(Ledger.ModId, "company", pristine.Replace(reportTail, string.Join(",", fields)));
        Rejected(() => Ledger.Settle(), "impossible fleet charges cannot overwrite history");
        ModHelper.SetModData(Ledger.ModId, "company", pristine);
        foreach (string bad in new[] { pristine.Replace("东西干线", "坏|名"), pristine.Replace("东西干线,1.0.2", "东西干线,1.1.2"),
            pristine.Replace(";S1,1,2,0", ";S1,6,2,0"), pristine.Replace(";S1,1,2,0", ";S1,1,9,0"),
            pristine.Replace(";L2,4", ";L2,2147483647"), pristine.Replace("|V3,3", "|V1,3"), pristine.Replace(";S1,", ";S0,") })
        {
            if (bad == pristine) throw new Exception("missing broken fleet fixture");
            ModHelper.SetModData(Ledger.ModId, "company", bad);
            Rejected(() => Ledger.Settle(), "malformed v0.7 fleet leaves cash and save intact");
        }
        ModHelper.SetModData(Ledger.ModId, "company", pristine);
        Ledger.Upgrade(2, 1);
        LegacyTracks.Build(2);
        Ledger.Upgrade(3, 1);
        LegacyTracks.Build(3);
        Ledger.Upgrade(0, 2);
        LegacyTracks.Build(4);
        Ledger.Invest(Investment.Configure(Read(), 2, new Itinerary { Name = "跨区", Path = new[] { 4, 0, 2, 3, 9 },
            Color = 1, Express = 6, Limited = 4 }));
        for (int m = 0; m < 6; m++) Ledger.Invest(Investment.Purchase(Read(), 2, m, 3, m % 3));
        var busy = Today();
        Check(busy.Runs.Count == 7 && busy.Lines[1].Departures > 0 && busy.Lines[1].Capacity <= Traffic.MaxCapacity(1) &&
              busy.Runs.Sum(r => r.Quota[Array.IndexOf(r.Edges, 1)]) == busy.Lines[1].Capacity - (busy.Lines[1].Manual ? 0 : Traffic.Seats(busy.Lines[1].Frequency)) &&
              busy.Runs.All(r => r.Departures > 0) && busy.FleetCost == busy.Runs.Sum(r => r.Ship.Spec.BaseUpkeep + (r.Ship.Spec.Seats * r.Edges.Length * r.Departures + 24) / 48),
              "two lines and six hulls share one physical ceiling");
        Check(busy.Runs[1].Minutes[0] > busy.Runs[5].Minutes[0], "hull speed changes travel time");
        int reserve = Read().Fleet.NextShip;
        const int excess = 48;
        Ledger.Invest(Investment.Purchase(Read(), 2, 5, 3, 0, excess));
        var packed = Today();
        Check(packed.Lines[1].Departures > Traffic.Slots(1) && packed.Lines[1].Capacity <= Traffic.MaxCapacity(1),
              "oversubscribed mixed fleet respects the increased single-track ceiling");
        for (int d = 3; d <= 37; d++)
        {
            StoreStation.Instance.dayCounter = d;
            Ledger.Invest(Investment.Assign(Read(), d, 1, d % 2 + 2, d % 3));
            if (d == 5 || d == 6 || d == 8) Ledger.Invest(Investment.RouteOptions(Read(), d, 1).Single(o => o.Nights > 0));
            if (d == 11)
            {
                Check(Read().History.Days.Any(d => d.Shortfall > 0), "too many ships on limited capacity trigger loss protection");
                for (int n = 0; n < excess; n++) Ledger.Invest(Investment.SellShip(Read(), d, reserve + n));
                foreach (int shipId in new[] { 6, 7, 8 }) Ledger.Invest(Investment.Assign(Read(), d, shipId, 0, 0));
            }
            if (d == 12) Ledger.Invest(Investment.SellShip(Read(), d, 4));
            if (d == 16) Ledger.Invest(LegacyTracks.Options(Read(), d, 2).First(o => o.Name.StartsWith("惠民")));
            var t = Today();
            cash = Cash();
            sleep();
            sleep();
            var report = Read().History.Latest;
            if (Cash() - cash != t.Payout || report.Day != d || report.Paid != t.Payout ||
                report.Transfers != (t.Dispatch ? t.Transfers : 0) || report.FleetCost != (t.Dispatch ? t.FleetCost : 0) ||
                report.Net != report.Lines.Where(l => l != null).Sum(l => l.Net) + report.Retail - report.Maintenance - report.FleetCost)
                throw new Exception("fleet daily mismatch " + d);
        }
        Console.WriteLine($"Fleet before reload: {Read().Lines[1].Grade}, {Read().History.Days.Count} reports, served days={Read().History.Days.Count(d => d.FleetCost > 0)}, net={Today().Net}, through={Today().Through}, trips={Today().Trips}");
        var longRun = State();
        save();
        restore();
        sleep();
        Console.WriteLine($"Fleet restored: {State() == longRun}, {Read().Fleet.Route(2).Name}");
        Check(State() == longRun && Read().History.Days.Count == 28 && Read().Lines[1].Grade == 4 &&
              Read().History.Days.Any(d => d.Through > 0 && d.FleetCost > 0) && Read().Fleet.Route(2).Name == "东西干线",
              "28 reports survive repricing, upgrades, sale, reassignment and ES3 restore");
        Console.WriteLine($"Fleet history: length={longRun.Length}, 28 payouts={Read().History.Days.Sum(d => d.Paid)}");
        var sample = Read();
        Check(sample.History.Days.Count(d => d.FleetCost > 0) >= 14, "berthing overcapacity restores regular departures");
        var rng = new Random(202607);
        int journeys = 0;
        for (int i = 0; i < 1000; i++)
        {
            foreach (var v in sample.Fleet.Ships) { v.Class = rng.Next(3); v.Line = rng.Next(2, 4); }
            foreach (var l in sample.Lines)
            {
                l.Grade = rng.Next(1, 5);
                l.Fare = rng.Next(5);
                l.Frequency = rng.Next(3);
            }
            var t = new Traffic(sample, i + 1);
            if (t.Lines.Sum(l => l.Riders) != t.Trips + t.Transfers + t.Through ||
                t.Runs.Any(r => r.Used.Zip(r.Quota).Any(pair => pair.First > pair.Second)) ||
                t.Stops.Any(stop => stop.Used > stop.Capacity) || t.Lines.Any(l => l.Riders > l.Capacity || l.Capacity > Traffic.MaxCapacity(l.Grade)) ||
                t.Stops.Sum(stop => stop.Entries) != t.Trips || t.Stops.Sum(stop => stop.Exits) != t.Trips ||
                t.Stops.Sum(stop => stop.Transfers) != t.Transfers ||
                t.Missed != t.Lines.Sum(l => l.Blocked) + t.Stops.Sum(stop => stop.Blocked))
                throw new Exception("fleet flow mismatch " + i);
            journeys += t.Through;
        }
        Check(journeys > 0, "1000 mixed fleet schedules conserve seats, through journeys, transfers and bottlenecks");
        var extra = Investment.Purchase(Read(), 37, 1, 2, 0);
        Ledger.Invest(extra);
        Ledger.Invest(Investment.Assign(Read(), 37, 1, 2, 0));
        var shared = Today().Runs.Where(r => r.Route.Id == 2 && r.Ship.Class == 0).ToArray();
        Check(shared.Length >= 2 && shared.All(r => r.Wait == Math.Max(2, (11 + shared.Sum(x => x.Departures)) / shared.Sum(x => x.Departures))),
              "multiple ships on a stopping pattern pool departures and reduce waiting");
        while (Read().Fleet.Routes.Count < Fleet.MaxLines)
            Ledger.Invest(Investment.Configure(Read(), 37, new Itinerary { Name = "联运", Path = new[] { 4, 0, 2, 3, 9 } }));
        int batchSize = 40 - Read().Fleet.Ships.Count;
        var batch = Investment.Purchase(Read(), 37, 0, 3, 1, batchSize);
        cash = Cash();
        PlayerStore.Instance.playerCash = batch.Cost - 1;
        Rejected(() => Ledger.Invest(batch), "unaffordable bulk order adds no ships");
        PlayerStore.Instance.playerCash = cash;
        Ledger.Invest(batch);
        Check(Cash() == cash - batchSize * 80 && Today().Payout == batch.Result.Payout &&
            Read().Fleet.Ships.Count == 40, "one bulk purchase crosses 32 and matches its quote");
        Rejected(() => Ledger.Invest(batch), "replaying a bulk purchase is rejected");
        Rejected(() => Investment.Purchase(Read(), 37, 0, 3, 1, 0), "empty order rejected");
        Rejected(() => Investment.Purchase(Read(), 37, 0, 3, 1, int.MaxValue), "oversized order rejected before allocation");
        Rejected(() => Investment.Configure(Read(), 37, new Itinerary { Name = "超限", Path = new[] { 0, 1 } }), "route roster capacity enforced");
        StoreStation.Instance.dayCounter++;
        var saturated = Today();
        cash = Cash();
        sleep();
        save();
        restore();
        Check(Cash() == cash + saturated.Payout && Read().Fleet.Ships.Count == 40 && Read().Fleet.Routes.Count == 12 &&
            saturated.Runs.All(r => r.Quota.All(n => n > 0)) && Read().History.Latest.Paid == saturated.Payout,
            "40 ships on overlapping routes save, reload and stay capacity bounded");

        ResetClassic(1, 20000);
        LegacyTracks.Build(0);
        LegacyTracks.Build(2);
        Ledger.Invest(Investment.Configure(Read(), 1, new Itinerary { Name = "甲", Path = new[] { 0, 1 } }));
        Ledger.Invest(Investment.Configure(Read(), 1, new Itinerary { Name = "乙", Path = new[] { 2, 3 } }));
        Ledger.Invest(Investment.Purchase(Read(), 1, 1, 2, 2, 2));
        Ledger.Invest(Investment.Purchase(Read(), 1, 0, 1, 1, 2));
        Ledger.Invest(Investment.Purchase(Read(), 1, 5, 0, 0));
        var ids = new[] { 1, 3 };
        var dispatch = Investment.AssignMany(Read(), 1, ids, -1, 0);
        ids[0] = 2;
        Ledger.Invest(dispatch);
        var fleet = Read().Fleet;
        Check(fleet.Ship(1).Line == 2 && fleet.Ship(3).Line == 1 &&
              fleet.Ship(1).Class == 0 && fleet.Ship(3).Class == 0 && fleet.Ship(2).Class == 2,
              "bulk class change snapshots selection and preserves individual routes");
        Ledger.Invest(Investment.AssignMany(Read(), 1, ids, 1, -1));
        fleet = Read().Fleet;
        Check(fleet.Ship(2).Line == 1 && fleet.Ship(2).Class == 2 && fleet.Ship(3).Class == 0,
              "bulk route change preserves individual classes");
        Rejected(() => Investment.AssignMany(Read(), 1, new[] { 2, 6 }, 1, 1), "missing ship rejects whole group");
        Rejected(() => Investment.TradeIn(Read(), 1, new[] { 2, 2 }, 4), "duplicate trade-in cannot yield extra credit");
        var trade = Investment.TradeIn(Read(), 1, new[] { 2, 3, 5 }, 5);
        cash = Cash();
        PlayerStore.Instance.playerCash = trade.Cost - 1;
        Rejected(() => Ledger.Invest(trade), "unaffordable exchange retains the old ships");
        PlayerStore.Instance.playerCash = cash;
        Ledger.Invest(trade);
        fleet = Read().Fleet;
        Check(Cash() == cash - (3000 - 126 - 56) && fleet.Ships.Count == 5 && fleet.NextShip == 8 &&
              fleet.Ship(5).Line == 0 && fleet.Ship(6).Class == 2 && fleet.Ship(7).Class == 0 &&
              fleet.Ship(6).Line == 1 && fleet.Ship(7).Line == 1 && Today().Payout == trade.Result.Payout,
              "trade-in skips matching models, credits resale once and preserves service");
        Rejected(() => Ledger.Invest(trade), "trade-in cannot be replayed");
        Check(TransitPanel.OrderedShips(fleet).Select(v => v.Id).SequenceEqual(new[] { 7, 4, 6, 1, 5 }) &&
              fleet.Ships.Select(v => v.Id).SequenceEqual(new[] { 1, 4, 5, 6, 7 }),
              "fleet view groups by route, class and model without mutating dispatch order");
        PlayerStore.Instance.playerCash = 100000;
        Ledger.Invest(Investment.Purchase(Read(), 1, 0, 0, 0, Investment.PurchaseBatch));
        save();
        restore();
        Check(Read().Fleet.Ships.Count == Investment.PurchaseBatch + 5,
              "single-order forecast guard is not a fleet size cap after reload");

        ResetClassic(1, 5000);
        LegacyTracks.Build(14);
        Ledger.Invest(Investment.Configure(Read(), 1, new Itinerary { Name = "边境", Path = new[] { 8, 9 } }));
        Ledger.Invest(Investment.Purchase(Read(), 1, 5, 1, 1));
        cash = Cash();
        sleep();
        var cancelled = DailyReport.Capture(1, Today());
        Check(Today().FleetCost == 67 && Today().ChargedFleetCost == 0,
            "loss protection retains planned upkeep but charges nothing");
        Check(Today().Trips == 13 && cancelled.Trips == 0 && cancelled.Missed == 13 &&
            cancelled.Revenue == 0 && cancelled.FleetCost == 0 && cancelled.Shortfall > 0,
            "cancelled service separates planned passengers from actual outcomes");
        Check(!Today().Dispatch && Read().Fleet.Ship(1).Days == 0 && Read().History.Latest.FleetCost == 0 &&
              Cash() == cash, "loss protection cancels fleet charges, history and vessel days together");
        CheckQuickRoster(Rejected);
    }

    private static void CheckDispatchMotion()
    {
        var source = Ledger.Decode(1, null);
        Investment.OpenItinerary(source, 1, new Itinerary { Name = "北段", Path = new[] { 4, 10, 11, 12, 13, 14, 15 },
            Express = 1 << 2, Limited = 1 << 4 }).Apply(source, false);
        var shortTurn = ServiceSpan.Between(source.Fleet.Route(1), 1, 5);
        foreach (var span in new[] { default, shortTurn })
        for (int kind = 0; kind < 3; kind++)
        {
            var sample = source.CopyForPlan();
            Investment.Purchase(sample, 1, 1, 1, kind, span: span).Apply(sample, false);
            var runs = new Traffic(sample, 1).Runs;
            var motion = DispatchMotion.Build(runs, 1).Single();
            int start = span.First, end = span.Full ? 6 : span.Last;
            var dwell = new int[2, end + 1];
            var previous = motion.At(0);
            int frame = 0;
            for (; frame < 3200; frame++)
            {
                var now = motion.At(frame / 32d);
                if (now.outward && !previous.outward) break;
                if (now.position < start || now.position > end ||
                    (previous.outward ? now.position < previous.position : now.position > previous.position))
                    throw new Exception("non-monotone dispatch motion");
                if (now.position == (int)now.position) dwell[now.outward ? 0 : 1, (int)now.position]++;
                previous = now;
            }
            double cycle = frame / 32d;
            bool valid = frame < 3200 && motion.At(cycle / 2) == (end, false) && motion.At(cycle) == (start, true);
            for (int i = start; i <= end; i++)
            {
                bool call = kind == 0 || i == start || i == end || i == (kind == 1 ? 2 : 4);
                // A two-second call includes both endpoints. A fly-through hits only one sample.
                valid &= dwell[0, i] == (i == end ? 0 : call ? 65 : 1) &&
                         dwell[1, i] == (i == start ? 0 : call ? 65 : 1);
            }
            valid &= motion.At(3.125 + cycle * 1000000) == motion.At(3.125) &&
                     motion.At(-.125) == motion.At(cycle - .125);
            Check(valid, $"full/short dispatch dwell, skips, reversals and frame jumps: {start}-{end} class {kind}");
        }
        Investment.Purchase(source, 1, 0, 1, 0, 64).Apply(source, false);
        Investment.Purchase(source, 1, 1, 1, 1, 8, shortTurn).Apply(source, false);
        var plan = new Traffic(source, 1);
        var fleet = DispatchMotion.Build(plan.Runs, 1);
        Check(fleet.Count == 72 && fleet.Select(m => m.Ship).SequenceEqual(plan.Runs.Select(r => r.Ship)) &&
              fleet.Select(m => (m.At(0), m.At(1), m.At(2))).Distinct().Count() == 72 &&
              DispatchMotion.Build(plan.Runs, 2).Count == 0,
            "dispatch retains every ship, staggers both spans and filters by line");
    }

    private static void CheckQuickRoster(Action<Action, string> reject)
    {
        Reset(1, 5000);
        var source = Ledger.Decode(1, null);
        Investment.OpenItinerary(source, 1, new Itinerary { Name = "甲", Path = new[] { 1, 0, 2, 3 } }).Apply(source, false);
        Investment.Configure(source, 1, new Itinerary { Name = "乙", Path = new[] { 1, 0 } }).Apply(source, false);
        var line = source.Fleet.Route(1);
        var span = ServiceSpan.Between(line, 0, 2);
        var other = ServiceSpan.Between(line, 1, 3);
        void Add(int model, int route, int kind, ServiceSpan run = default) =>
            Investment.Purchase(source, 1, model, route, kind, span: run).Apply(source, false);
        Add(1, 1, 1);
        Add(1, 1, 2, span);
        Add(2, 1, 2);
        Add(2, 1, 1, other);
        Add(0, 0, 0);
        Add(0, 2, 2);
        source.Fleet.Ship(1).Days = 1;
        source.Fleet.Ship(1).Earnings = 27;
        var original = source.Encode();
        ModHelper.SetModData(Ledger.ModId, Ledger.Key, original);
        var draft = new QuickRoster(source, 1, 1);
        Check(!draft.CanMove(0, -1), "quick return cannot take another line's ship or a berthed ship");
        draft.Move(0, 1);
        Check(draft.Order.Cost == 0 && draft.Reused == 1 && draft.Purchased == 0 && draft.Ships[4].Line == 1,
            "quick add prefers a matching idle hull");
        draft.Move(0, 1);
        draft.Move(3, 1);
        draft.Move(1, -1);
        Check(draft.ReturnedShort == 0 && draft.Ships[0].Line == 0 && draft.Ships[1].Span.Equals(span),
            "quick return prefers a full run over a newer short turn");
        draft.Move(1, -1);
        var mixed = draft.Order;
        Check(draft.Purchased == 2 && draft.Reused == 1 && draft.Returned == 2 && draft.ReturnedShort == 1 &&
              mixed.Cost == 600 && draft.Count(0) == 2 && draft.Count(1) == 0 && draft.Count(2) == 2,
            "mixed draft charges list price for new ships only");
        reject(() => draft.Move(1, -1), "quick roster cannot exceed the model count");
        Check(draft.Order == mixed && !draft.CanMove(-1, 1) && !draft.CanMove(0, 2), "invalid move retains last quote");
        draft.Move(1, 1);
        draft.Move(0, -1);
        draft.Move(3, -1);
        draft.Move(0, -1);
        draft.Move(1, 1);
        Check(!draft.Changed && draft.Ships.Count == 6 && draft.Ships[1].Class == 2 && draft.Ships[1].Span.Equals(span) &&
              source.Encode() == original && Ledger.Load(1).Encode() == original, "interleaved undo restores exact assignments");

        var turn = new Turnaround(source.Fleet, 1, span);
        turn.Move(1, 1);
        turn.Move(2, 1);
        var shift = Investment.Roster(source, 1, turn);
        Check(turn.Full.Sum() == 2 && turn.Short.Sum() == 1 && turn.Change(1) + turn.Change(2) == 2 &&
              shift.Cost == 0 && !turn.Orders(source.Fleet).ContainsKey(4),
            "combined short turns preserve classes, overlapping runs and other lines");
        turn.Move(1, -1);
        turn.Move(2, -1);
        Check(!turn.Changed && turn.Full.Sum() == 2 && turn.Short.Sum() == 1, "short turn fully reversible");
        turn.Move(2, -5);
        Check(turn.Change(2) == -1 && turn.Orders(source.Fleet).Single().Key == 2 && turn.Orders(source.Fleet)[2].Full,
            "short turn can restore an existing limited ship and cannot overdraw that class");
        var preview = source.CopyForPlan();
        shift.Apply(preview, false);
        var shifted = Ledger.Decode(1, preview.Encode());
        Check(shifted.Fleet.Ships.Take(3).All(v => v.Span.Equals(span)) && shifted.Fleet.Ship(4).Span.Equals(other) &&
              shifted.Fleet.Ships.Select(v => v.Class).SequenceEqual(source.Fleet.Ships.Select(v => v.Class)) &&
              new Traffic(shifted, 1).Payout == shift.Result.Payout, "short-turn quote survives later edits and reload");
        var exhausted = source.CopyForPlan();
        exhausted.Fleet.NextShip = int.MaxValue;
        var reuseOnly = new QuickRoster(exhausted, 1, 1);
        reuseOnly.Move(0, 1);
        Check(!reuseOnly.CanMove(0, 1) && reuseOnly.Reused == 1, "exhausted ship IDs still permit reuse but block purchases");

        PlayerStore.Instance.playerCash = mixed.Cost - 1;
        reject(() => Ledger.Invest(mixed), "insufficient cash rejects purchases and free roster changes together");
        PlayerStore.Instance.playerCash = 5000;
        Ledger.Invest(mixed);
        var actual = Ledger.Load(1);
        var fleet = actual.Fleet;
        Check(PlayerStore.Instance.GetCash() == 4400 && fleet.NextShip == 9 && fleet.Ships.Count == 8 &&
              fleet.Ship(1).Earnings == 27 && fleet.Ships.Take(2).All(v => v.Line == 0 && v.Class == 0 && v.Span.Full) &&
              fleet.Ship(5).Line == 1 && fleet.Ship(6).Line == 2 && fleet.Ship(6).Class == 2 &&
              fleet.Ship(7).Model == 0 && fleet.Ship(8).Model == 3 && new Traffic(actual, 1).Payout == mixed.Result.Payout,
            "saved mixed quote survives later edits, preserves other lines and matches payout");
        reject(() => Ledger.Invest(shift), "stale short turn cannot overwrite a newer mixed roster");
        reject(() => Ledger.Invest(mixed), "mixed roster cannot charge twice");
    }

    private static void CheckFleetDecisions()
    {
        Ledger Read() => Ledger.Load(1);
        Reset(1, 10000);
        LegacyTracks.Build(0);
        Ledger.Invest(Investment.Configure(Read(), 1, new Itinerary { Name = "接管", Path = new[] { 0, 1 } }));
        Ledger.Invest(Investment.Purchase(Read(), 1, 0, 1, 0));
        Investment Upgrade() => Investment.RouteOptions(Read(), 1, 0).Single(o => o.Nights > 0);
        var quote = Upgrade();
        var leg = quote.Result.Lines[0];
        Check(leg.Capacity == 256 && leg.Cost == 4 && quote.Result.FleetCost == 8 &&
              quote.Detail.Contains("排班 256 座") && quote.Detail.Contains("航段 4/日"),
              "upgrade quote uses scheduled seats and corridor cost excluding vessel upkeep");
        Ledger.SetRunning(0, false);
        Check(Upgrade().Detail.Contains("停运"), "paused upgrade does not promise active service");

        Reset(1, 10000);
        LegacyTracks.Build(2);
        Ledger.Upgrade(2, 1);
        Ledger.Upgrade(3, 1);
        LegacyTracks.SetFrequency(2, 0);
        Ledger.Invest(LegacyTracks.Options(Read(), 1, 2).Single(o => o.Name.StartsWith("优惠")));
        Ledger.Invest(Investment.Configure(Read(), 1, new Itinerary { Name = "分配", Path = new[] { 2, 3 } }));
        Ledger.Invest(Investment.Purchase(Read(), 1, 1, 0, 0));
        Ledger.Invest(Investment.Purchase(Read(), 1, 1, 1, 2));
        Ledger.Invest(Investment.Purchase(Read(), 1, 1, 0, 0));
        var sample = Read();

        var early = Investment.Assign(sample, 1, 1, 1, 1).Result;
        var late = Investment.Assign(sample, 1, 3, 1, 1).Result;
        Check(early.Lines[2].Capacity == late.Lines[2].Capacity &&
              early.Runs.Single(r => r.Ship.Id == 1).Quota[0] == late.Runs.Single(r => r.Ship.Id == 3).Quota[0] &&
              Investment.AutoAssign(sample, 1, 1, 1).Result.Payout == Math.Max(early.Payout, late.Payout),
              "congested quota is independent of purchase order and auto-assignment maximizes payout");

        for (int i = 0; i < 90; i++)
        {
            sample.Lines[2].Fare = i % 5;
            sample.Lines[2].Frequency = i / 5 % 3;
            sample.Lines[2].Grade = i < 45 ? 1 : 2;
            int kind = i / 15 % 3;
            var expected = sample.Fleet.Ships.Where(v => v.Line == 0)
                .Select(v => (v.Id, Value: Investment.Assign(sample, 1, v.Id, 1, kind).Result.Payout))
                .OrderByDescending(v => v.Value).ThenBy(v => v.Id).First();
            var best = Investment.AutoAssign(sample, 1, 1, kind);
            if (best.AssignedShipId != expected.Id || best.Result.Payout != expected.Value ||
                !best.Result.Runs.Any(r => r.Ship.Id == expected.Id) ||
                sample.Fleet.Ship(1).Line != 0 || sample.Fleet.Ship(3).Line != 0)
                throw new Exception("auto-assign mismatch in case " + i);
        }
        Check(true, "90 fare, legacy frequency, class and track grade combinations maximize payout with stable ties");
    }
}
