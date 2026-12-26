using System;
using System.IO;
using System.Linq;
using DeepSpaceTransit;

// Exercise a detached company export only. Never save the altered simulation.
internal static class TurnReplay
{
    internal static void Run(string path, int day)
    {
        string raw = File.ReadAllText(path);
        var original = Ledger.Decode(day, raw);
        string canonical = original.Encode();
        var plain = new Traffic(original, day);
        var forecast = new Forecast(original, day).Today;
        if (plain.Trips != forecast.Trips || plain.Net != forecast.Net || plain.Transfers != forecast.Transfers ||
            forecast.CommuteFlows.Sum(flow => flow.Riders) != forecast.Served[0] || canonical != original.Encode())
            throw new Exception("Diagnostics changed the simulation or company.");
        Console.WriteLine($"day {day}: ships={original.Fleet.Ships.Count} routes={original.Fleet.Routes.Count} trips={forecast.Trips} transfers={forecast.Transfers} commutes={forecast.CommuteFlows.Count}");
        int tested = 0;
        foreach (var line in original.Fleet.Routes)
        {
            var stats = new LineOperations(line, forecast);
            if (stats.Peak < 0 || line.Path.Length < 3) continue;
            var span = stats.BusySpan(line, stats.Peak);
            var advice = new TurnaroundAdvice();
            int count = advice.Evaluate(original, day, forecast, line.Id, span).Count();
            string Verify(TurnaroundAdvice.Option pick, Investment quote)
            {
                if (pick == null && quote == null) return "keep";
                var trial = Ledger.Decode(day, raw);
                quote.Apply(trial, false);
                var actual = new Traffic(Ledger.Decode(day, trial.Encode()), day);
                if (original.Encode() != canonical || pick.LostService != 0 || !actual.Dispatch ||
                    actual.Trips != pick.Trips || actual.Payout != pick.Payout ||
                    pick.OuterChanges.Any(c => actual.Lines[c.Edge].Capacity != c.After))
                    throw new Exception("Recommendation did not match reload.");
                return $"{pick.Name} ({pick.Payout - forecast.Payout}, {pick.Trips - forecast.Trips}, {pick.SeatChange})";
            }
            Console.WriteLine($"route={line.Id} candidates={count} payout={Verify(advice.Recommended, advice.RecommendedOrder)} riders={Verify(advice.MostTrips, advice.MostTripsOrder)}");
            var draft = new Turnaround(original.Fleet, line.Id, span);
            for (int k = 0; k < 3; k++) draft.Move(k, 1);
            if (!draft.Changed) continue;
            var order = Investment.Roster(original, day, draft);
            var copy = Ledger.Decode(day, raw);
            order.Apply(copy, false);
            string changed = copy.Encode();
            copy = Ledger.Decode(day, changed);
            var after = new Forecast(copy, day).Today;
            var next = new LineOperations(copy.Fleet.Route(line.Id), after);
            if (copy.Encode() != changed || after.Net != order.Result.Net || after.Trips != order.Result.Trips ||
                next.Boardings != next.Activity.Boarded.Sum() || next.Boardings != next.Activity.Alighted.Sum() ||
                copy.Fleet.Routes.Count != original.Fleet.Routes.Count || copy.Fleet.Ships.Count != original.Fleet.Ships.Count)
                throw new Exception("Incorrect short turn projection or migration.");
            var reverse = new Turnaround(copy.Fleet, line.Id, span);
            for (int k = 0; k < 3; k++) reverse.Move(k, -reverse.Short[k]);
            Investment.Roster(copy, day, reverse).Apply(copy, false);
            if (copy.Encode() != canonical) throw new Exception("Undo did not restore the original company.");
            copy = Ledger.Decode(day, changed);
            var settled = DailySimulation.Advance(copy, day);
            if (settled == null || settled.Paid != after.Payout) throw new Exception("Incorrect payout.");
            string record = copy.Encode();
            var reload = Ledger.Decode(day, record);
            if (DailySimulation.Advance(reload, day) != null || record != reload.Encode())
                throw new Exception("Duplicate settlement or changed reload.");
            Console.WriteLine($"PASS route={line.Id} mean={stats.OverallLoad}% peak={stats.Segments[stats.Peak].Percent}% short={span.Title(line)} deltaTrips={after.Trips - forecast.Trips} deltaPayout={after.Payout - forecast.Payout}");
            tested++;
        }
        if (tested == 0 || File.ReadAllText(path) != raw) throw new Exception("No applicable routes or source changed.");
    }
}
