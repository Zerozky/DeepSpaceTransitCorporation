using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckScenarios()
    {
        foreach (int seed in new[] { 903, 904, 905 }) ExerciseOrders(seed);
        foreach (string strategy in new[] { "starter", "standard", "discount", "premium", "fleet", "land", "mixed" })
            RunStrategy(strategy);
        CheckFareSensitivity();
    }

    // Each run starts on Monday. Hold the original portfolio for 1,000 nights
    // to isolate its cash flows from reinvestment and the pawnshop economy.
    private static void CheckFareSensitivity()
    {
        // Same opening cities and network, no growth or construction costs.
        // Sum a frozen week to include both weekday and weekend preferences.
        foreach (bool expanded in new[] { false, true })
        foreach (int fare in Enumerable.Range(0, Infrastructure.Fares.Length))
        {
            var state = Ledger.Decode(1, null);
            for (int i = 0; i < 4; i++) state.Levels[i] = expanded ? 5 : (i is 0 or 2 ? 2 : 1);
            for (int i = 0; i < 3; i++)
            {
                state.OpenLegacyLine(i, 1);
                state.Lines[i].Grade = expanded ? 4 : 1;
                state.Lines[i].Fare = fare;
            }
            int demand = 0, served = 0, net = 0, paid = 0;
            for (int day = 1; day <= 7; day++)
            {
                var t = new Traffic(state, day);
                demand += t.Demand;
                served += t.Dispatch ? t.Trips : 0;
                net += t.Net;
                paid += t.Payout;
                if (DailyReport.Capture(day, t).Paid != t.Payout) throw new Exception("fare experiment mismatch");
            }
            Console.WriteLine($"Fares expanded={expanded} percent={Infrastructure.Percent[fare]} demand={demand} served={served} plannedNet={net} paid={paid}");
        }
    }

    private static void RunStrategy(string strategy)
    {
        const int capital = 800;
        Reset(1, capital);
        if (strategy == "starter")
            Ledger.Invest(Investment.FirstService(Ledger.Load(1), 1));
        else if (strategy != "land")
        {
            LegacyTracks.Build(0);
            Ledger.Upgrade(0, 1);
            LegacyTracks.Build(1);
            Ledger.Upgrade(2, 1);
            LegacyTracks.Build(2);
        }
        if (strategy is "discount" or "premium")
        {
            int fare = strategy == "discount" ? 0 : 4;
            for (int id = 0; id < 3; id++)
            {
                var options = Investment.RouteOptions(Ledger.Load(1), 1, id);
                Ledger.Invest(options.Single(o => o.Result.Lines[id].Fare == fare));
            }
        }
        if (strategy == "fleet")
        {
            Ledger.Invest(Investment.Configure(Ledger.Load(1), 1,
                new Itinerary { Name = "Test", Path = new[] { 1, 0, 2, 3 } }));
            Ledger.Invest(Investment.Purchase(Ledger.Load(1), 1, 1, 1, 0));
        }
        if (strategy is "land" or "mixed")
        {
            foreach (int id in strategy == "land" ? new[] { 0, 1, 4, 5, 12 } : new[] { 0 })
            {
                Ledger.Buy(id, Ledger.Load(1).Land.Value(id));
                Ledger.Develop(id, id % 2 == 0 ? Use.Housing : Use.Office);
            }
        }
        int spent = capital - PlayerStore.Instance.GetCash();
        long rent = 0;
        int paid = 0, payback = 0, stopped = 0, trips = 0;
        for (int day = 1; day <= 1000; day++)
        {
            StoreStation.Instance.dayCounter = day;
            var projected = Ledger.Load(day);
            var forecast = DailySimulation.Advance(projected, day);
            int payout = Ledger.Settle();
            if (forecast?.Paid != payout || projected.Encode() != ModHelper.GetModData(Ledger.ModId, Ledger.Key, null) ||
                DailySimulation.Advance(projected, day) != null)
                throw new Exception($"Detached simulation mismatch {strategy} day {day}");
            var state = Ledger.Load(day);
            var report = state.History.Latest;
            paid += payout;
            rent += report.Rent;
            trips += report.Trips;
            if (report.Shortfall > 0) stopped++;
            if (paid >= spent && payback == 0) payback = day;
            int cash = PlayerStore.Instance.GetCash();
            if (payout < 0 || report.Day != day || report.Paid != payout || cash != capital - spent + paid ||
                state.Land.TotalRent != rent)
                throw new Exception($"Accounting failure {strategy} day {day}");
            if (day is 30 or 90 or 365 or 1000)
                Console.WriteLine($"Strategy {strategy} day={day} spent={spent} cash={cash} paid={paid} " +
                    $"rent={state.Land.TotalRent} trips={trips} protection={stopped} payback={(payback == 0 ? "-" : payback.ToString())}");
        }
        if (strategy == "starter")
            Check(spent == 180 && payback > 0 && stopped == 0, "first service supports itself without further investment");
        Check(spent > 0 && spent <= capital, $"{strategy} 1000 nights from {capital} without cash injection");
    }

    private static void ExerciseOrders(int seed)
    {
        var rng = new Random(seed);
        Reset(1, 5000);
        LegacyTracks.Build(0);
        int day = 1, op = 0, step = 0;
        int Cash() => PlayerStore.Instance.GetCash();
        string Raw() => ModHelper.GetModData(Ledger.ModId, Ledger.Key, null);
        try
        {
            for (step = 0; step < 240; step++)
            {
                var state = Ledger.Load(day);
                var raw = Raw();
                int cash = Cash(), cost = 0;
                int id = rng.Next(8);
                var plot = state.Land.Plots[id];
                op = rng.Next(7);
                switch (op)
                {
                    case 0:
                        LegacyTracks.SetFrequency(0, rng.Next(3));
                        break;
                    case 1:
                        Ledger.SetRunning(0, !state.Lines[0].Running);
                        break;
                    case 2:
                        var choices = Investment.RouteOptions(state, day, 0);
                        var order = choices[rng.Next(choices.Count)];
                        if (Raw() != raw || cash != Cash()) throw new Exception("preview changed slot");
                        if (order.Cost > cash) break;
                        cost = order.Cost;
                        Ledger.Invest(order);
                        if (order.Nights == 0 && new Traffic(Ledger.Load(day), day).Payout != order.Result.Payout)
                            throw new Exception("instant order disagrees with forecast");
                        break;
                    case 3 when !plot.Owned && state.Land.Value(id) <= cash:
                        cost = state.Land.Value(id);
                        Ledger.Buy(id, cost);
                        break;
                    case 3 when plot.Owned && plot.Use == Use.Land && cash >= 120:
                        var use = (Use)rng.Next(1, 5);
                        cost = Estate.Catalog[(int)use].Cost;
                        Ledger.Develop(id, use);
                        break;
                    case 3 when plot.Owned && plot.Complete:
                        cost = -state.Land.Sale(id);
                        Ledger.Sell(id, -cost);
                        break;
                    case 4:
                        try { LegacyTracks.SetFrequency(0, 3); throw new Exception("invalid frequency accepted"); }
                        catch (InvalidOperationException) { if (Raw() != raw) throw new Exception("failed order changed slot"); }
                        break;
                    default:
                        var t = new Traffic(state, day);
                        int payout = Ledger.Settle();
                        var saved = Raw();
                        if (payout != t.Payout || payout < 0 || Cash() != cash + payout ||
                            t.Missed != t.Lines.Sum(f => f.Blocked) + t.Stops.Sum(s => s.Blocked))
                            throw new Exception("daily totals");
                        Reset(day, cash + payout);
                        ModHelper.SetModData(Ledger.ModId, Ledger.Key, saved);
                        var after = Ledger.Load(day);
                        if (after.History.Latest.Paid != payout || after.Land.Region.Week.Last().Internal.Sum() != 0 ||
                            after.Land.Snapshot().Any(a => a.Population > a.Housing) ||
                            Ledger.Settle() != 0 || Raw() != saved || Cash() != cash + payout)
                            throw new Exception("reload or duplicate night");
                        day += rng.Next(1, 4);
                        StoreStation.Instance.dayCounter = day;
                        continue;
                }
                if (Cash() != cash - cost || Cash() < 0) throw new Exception("incorrect transaction amount");
            }
        }
        catch (Exception ex) { throw new Exception($"Replay seed={seed} step={step} day={day} op={op}", ex); }
        Check(day > 1, $"seed {seed} random orders, irregular days and same-day reloads");
    }
}
