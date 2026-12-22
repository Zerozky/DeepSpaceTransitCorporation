using System;
using System.IO;
using System.Linq;
using DeepSpaceTransit;

// Input is a copy of the company field only. Never access game save APIs.
internal static class CapacityReplay
{
    internal static void Run(string path, int start, int days)
    {
        string raw = File.ReadAllText(path);
        var initial = Ledger.Decode(start, raw);
        string migrated = initial.Encode();
        if ((raw.StartsWith("8|") && migrated.Substring(1) != raw.Substring(1)) ||
            Ledger.Decode(start, migrated).Encode() != migrated)
            throw new Exception("Company changed during migration");
        var today = new Traffic(initial, start);
        Console.WriteLine($"initial {today.Trips}/{today.Demand} capacity={today.Lines.Sum(a => a.Capacity)} net={today.Net}");
        if (initial.Fleet.Ships.Count < Fleet.MaxShips)
            foreach (var route in initial.Fleet.Routes)
            {
                var f = Investment.Purchase(initial, start, 5, route.Id, 0).Result;
                Console.WriteLine($"line {route.Id} addedSeats={f.Lines.Sum(a => a.Capacity) - today.Lines.Sum(a => a.Capacity)} addedTrips={f.Trips - today.Trips} addedNet={f.Net - today.Net}");
            }
        foreach (string strategy in new[] { "hold", "reinvest", "expanded", "fleet" })
        {
            var s = Ledger.Decode(start, raw);
            int cash = 0, spent = 0, demand = 0, trips = 0;
            for (int d = start; d < start + days; d++)
            {
                bool Pay(int cost)
                {
                    if (strategy == "hold" || (strategy != "expanded" && cash < cost)) return false;
                    spent += cost;
                    cash -= cost;
                    return true;
                }
                // Keep original routes. Only the expanded case can draw outside funds.
                if (strategy != "hold")
                {
                    foreach (var a in s.Lines) if (a.Running) a.Frequency = 2;
                    for (int i = 0; i < s.Levels.Length; i++)
                        if (s.CanUpgrade(i) && Pay(Network.UpgradeCost(s.Levels[i]))) s.Levels[i]++;
                    for (int i = 0; i < s.Lines.Length; i++)
                    {
                        var a = s.Lines[i];
                        if (a.Built && a.Remaining == 0 && a.Grade < 4 &&
                            Pay(Infrastructure.Price(Network.Routes[i], a.Grade)))
                            a.Remaining = Infrastructure.Nights(a.Grade);
                    }
                }
                // Once a week, try one additional giant liner on the existing routes.
                if (strategy == "fleet" && (d - start) % 7 == 0 && s.Fleet.Ships.Count < Fleet.MaxShips &&
                    cash >= Fleet.Models[5].Price)
                {
                    var todayPlan = new Traffic(s, d);
                    var best = s.Fleet.Routes.Where(r => !r.Paused)
                        .Select(r => Investment.Purchase(s, d, 5, r.Id, 0))
                        .Where(p => p.Result.Dispatch && p.Result.Trips > todayPlan.Trips && p.Result.Payout > todayPlan.Payout)
                        .OrderByDescending(p => p.Result.Trips).FirstOrDefault();
                    if (best != null && Pay(best.Cost)) best.Apply(s, false);
                }
                var report = DailySimulation.Advance(s, d) ?? throw new Exception("Already settled");
                cash += report.Paid;
                demand += report.Trips + report.Missed;
                trips += report.Trips;
                int elapsed = d + 1 - start;
                if (elapsed % 28 == 0 || elapsed == days)
                {
                    string encoded = s.Encode();
                    s = Ledger.Decode(d, encoded);
                    if (s.Encode() != encoded || DailySimulation.Advance(s, d) != null || s.Encode() != encoded)
                        throw new Exception($"Reload failed on day {d}");
                    var t = new Traffic(s, d + 1);
                    Console.WriteLine($"{strategy} {elapsed} population={t.Areas.Sum(a => a.Population)} served={trips}/{demand} ({100.0*trips/Math.Max(1,demand):F2}%) spent={spent} balance={cash} maxed={s.Lines.Count(a => a.Grade == 4)} ships={s.Fleet.Ships.Count}");
                    trips = demand = 0;
                }
            }
        }
    }
}
