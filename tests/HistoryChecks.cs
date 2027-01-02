using System;
using System.Text;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckHistory()
    {
        CheckRunningCosts();
        const string v5 = "5|1100000000|0,1,1,1,1,8,1,87,8|1,0,0|106,106,100,100,100,100,100,100,100,100|H1|D1,0,87,0,0,0:1:87";
        var route = Network.Routes[0];
        int fare = Infrastructure.Percent[2], premium = Fleet.Multipliers[2];
        try
        {
            Network.Routes[0] = new Route(route.A, route.B, route.Cost, 28, 13);
            Infrastructure.Percent[2] = 135;
            Fleet.Multipliers[2] = 250;
            var report = Ledger.Decode(2, v5).History.Latest;
            Check(report.Paid == 8 && report.Revenue == 14 && report.Expenses == 6 && report.Lines[0].Rate == 16,
                "v5 historical receipts and last run survive a live tariff and operating cost change");
            var limited = new HistoricalRules.ReportLine(0, 1, 100, 1, 2, 0, 100, true);
            Check(limited.Revenue == 26 && limited.Cost == 2, "v8 limited premium and manual cost are historical");
        }
        finally
        {
            Network.Routes[0] = route;
            Infrastructure.Percent[2] = fare;
            Fleet.Multipliers[2] = premium;
        }

        for (int i = 0; i < Network.Routes.Length; i++)
        for (int grade = 1; grade <= 4; grade++)
        for (int frequency = 0; frequency <= 2; frequency++)
        for (int f = 0; f < Infrastructure.Fares.Length; f++)
        foreach (bool manual in new[] { false, true })
        {
            var edge = Network.Routes[i];
            var live = Traffic.ServiceFlow(edge, frequency, grade, f);
            live.Riders = live.Capacity;
            live.Express = live.Riders / 4;
            live.Limited = live.Riders / 3;
            var stored = new HistoricalRules.ReportLine(i, frequency, live.Riders, grade, f, live.Express, live.Limited, manual);
            if (live.Capacity > HistoricalRules.Capacity(9, grade, frequency, false) ||
                live.Capacity > HistoricalRules.Capacity(9, grade) ||
                stored.Cost != (manual ? Traffic.ManualCost(edge, grade) : live.Cost) ||
                stored.Rate != live.Rate || stored.Revenue != live.Revenue)
                throw new Exception($"v9 requires pricing migration: route {i}, grade {grade}, frequency {frequency}, fare {f}, manual {manual}");
        }
        Check(true, "all current corridor tariff combinations remain representable in v10");

        var ledger = Ledger.Decode(1, LegacyTracks.Empty);
        ledger.Land.Plots[0].Owned = true;
        foreach (int day in new[] { 1, 3 })
        {
            var traffic = new Traffic(ledger, day);
            ledger.History.Append(DailyReport.Capture(day, traffic));
            ledger.Land.Advance(traffic, day);
        }
        var data = new StringBuilder("10|").Append('0', ledger.Levels.Length);
        ledger.Land.Write(data);
        data.Append("|F").Append('A', ledger.Levels.Length).Append("|V1,1");
        ledger.Land.Region.Write(data);
        string prefix = data.ToString();
        ledger.History.Write(data);
        string valid = data.ToString();
        Check(Ledger.Decode(3, valid).History.Days.Count == 2, "city and report dates can skip an unsettled day");
        void Reject(string raw, string label)
        {
            try { Ledger.Decode(3, raw); }
            catch (InvalidOperationException) { Check(true, label); return; }
            throw new Exception("invalid ledger accepted: " + label);
        }
        Reject(prefix + "|H0", "city updates require corresponding daily reports");
        Reject(valid.Replace("|D1,", "|D2,"), "city dates must match the suffix of daily reports");
        Reject(valid.Replace(";18500,", ";20851,"), "city population above actual housing rejected");

        // Both snapshots are from the same upgraded corridor. Its lifetime
        // earnings also have to survive the new per-day upper bound.
        string Corridor(int version, int riders, bool fleet)
        {
            int net = new HistoricalRules.ReportLine(0, 2, riders, 4, 2, 0, 0, false).Net;
            string Day(int day) => $"|D{day},0,{riders},0,0,0,0,0,{(fleet ? 2 : 0)},0:2:{riders}:4:2:0:0:0";
            return $"{version}|5500000000|0,1,1,2,2,{net * 2},2,{riders},{net},4,2,0" +
                "|2,0,0|106,106,100,100,100,100,100,100,100,100|FAAAAAAAAAA|V1,1|C0|H2" + Day(1) + Day(2);
        }
        var previous = Ledger.Decode(3, Corridor(8, 792, false));
        string migrated = previous.Encode();
        var reloaded = Ledger.Decode(3, migrated);
        Check(migrated == Ledger.Decode(3, Corridor(9, 792, false)).Encode() && reloaded.Encode() == migrated &&
              reloaded.History.Latest.Paid == 107, "v8 migration preserves maximum-load history and earnings");
        Reject(Corridor(8, 793, true), "v8 retains its original corridor limit");
        const int shuttle = 7040, capacity = shuttle + 64 * 320; // Fixed v9 limits, independent of current hulls.
        foreach (bool fleet in new[] { false, true })
        {
            int riders = fleet ? capacity : shuttle;
            string raw = Corridor(9, riders, fleet);
            Check(riders > 792 && Ledger.Decode(3, Ledger.Decode(3, raw).Encode()).Lines[0].LastRiders == riders, $"v9 capacity boundary round trip, fleet={fleet}");
            Reject(Corridor(9, riders + 1, fleet), $"v9 rejects excess riders, fleet={fleet}");
        }
        Check(HistoricalRules.Capacity(12, 4) == capacity && HistoricalRules.Capacity(13, 4) == shuttle + 72 * 480,
            "v12 keeps historical track slots and v13 accepts the larger fleet");
        string Vessel(int version, long riders) => Corridor(version, 792, false)
            .Replace("|V1,1", $"|V2,1;S1,5,0,0,1,{riders},0");
        Reject(Vessel(8, 9 * 792 + 1), "v8 retains its original lifetime vessel limit");
        Check(Ledger.Decode(3, Vessel(9, 9 * 792 + 1)).Fleet.Ship(1).Riders == 9 * 792 + 1,
            "v9 retains vessel totals above the v8 bound");
        Reject(Vessel(9, 9L * capacity + 1), "v9 rejects impossible lifetime vessel totals");
    }

    private static void CheckRunningCosts()
    {
        // Each departure is the entire run. Even the fastest possible leg
        // takes >= 2 minutes, so departures * legs never exceeds 30.
        foreach (var edge in Network.Routes)
        for (int grade = 1; grade <= 4; grade++)
        foreach (var model in Fleet.Models)
            if ((Infrastructure.Minutes(edge, grade) * 100 + model.Speed / 2) / model.Speed < 2)
                throw new Exception("v15 running cost bound needs review");
        int[] flat = { 2, 4, 7, 10, 16, 22 };
        for (int i = 0; i < Fleet.Models.Length; i++)
        {
            var ship = new Vessel { Model = i, Days = 3, Earnings = -3 * flat[i] };
            if (!HistoricalRules.ValidShipLoss(14, ship)) throw new Exception("lost old record");
            ship.Earnings--;
            if (HistoricalRules.ValidShipLoss(14, ship)) throw new Exception("weakened old record");
            ship.Earnings = -3 * ship.Spec.DailyCost(Itinerary.MaxStops - 1, 1);
            if (!HistoricalRules.ValidShipLoss(15, ship)) throw new Exception("long run rejected");
            ship.Earnings--;
            if (HistoricalRules.ValidShipLoss(15, ship)) throw new Exception("unexpected v15 cost");
        }
        Check(true, "all six ship models keep legacy bounds and allow up to 30 scheduled legs per day");

        var ledger = Ledger.Decode(1, LegacyTracks.Empty);
        Investment.FirstService(ledger, 1).Apply(ledger, false);
        var first = DailySimulation.Advance(ledger, 1);
        Check(first.FleetCost == 8 && first.Paid == first.Revenue - 10 && first.Shortfall == 0 &&
            ledger.Encode().StartsWith("13|"), "first trip pays for four 64-seat flights and keeps the v13 representation");
        var previous = ledger.Encode();
        var old = Ledger.Decode(2, previous);
        // A retained v13 receipt from the old flat tariff must never be repriced.
        old.History.Latest.FleetCost = 2;
        old.Fleet.Ship(1).Earnings += 6;
        string original = old.Encode();
        var update = Ledger.Decode(2, original);
        var forecast = new Traffic(update, 2);
        var next = DailySimulation.Advance(update, 2);
        string saved = update.Encode();
        var restored = Ledger.Decode(2, saved);
        Check(restored.History.Days[0].Paid == first.Paid + 6 && next.Paid == forecast.Payout &&
            next.FleetCost == 8 && DailySimulation.Advance(restored, 2) == null &&
            restored.Encode() == saved && old.Encode() == original && ledger.Encode() == previous,
            "old flat fee receipt, new settlement, reload and duplicate notification stay separate");

        static bool Rejected(string text)
        {
            try { Ledger.Decode(2, text); return false; }
            catch (InvalidOperationException) { return true; }
        }
        // Excess ships trigger protection. The uncharged shortfall alone may
        // require v15 even though no vessel has yet recorded a loss.
        var overloaded = Ledger.Decode(2, previous);
        for (int i = 0; i < 100; i++)
            overloaded.Fleet.Ships.Add(new Vessel { Id = overloaded.Fleet.NextShip++, Model = 5, Line = 1 });
        var halted = DailySimulation.Advance(overloaded, 2);
        string data = overloaded.Encode();
        Check(halted.Shortfall > 0 && halted.FleetCost == 0 && data.StartsWith("15|") &&
            Rejected("14|" + data.Substring(3)) && Ledger.Decode(2, data).Encode() == data,
            "a large shortfall survives reload as v15 and cannot be mislabeled as v14");

        foreach (var p in Estate.Catalog)
        for (int occ = 0; occ <= 100; occ++)
        for (int rate = 100; rate <= 400; rate++)
        {
            int gross = p.GrossAt(occ, rate), net = p.NetAt(occ, rate);
            if (net != gross - p.MaintenanceAt(gross) || net < 0 || net > 71 ||
                (gross <= p.Rent && net != Math.Max(0, gross - p.Upkeep)) ||
                (occ > 0 && net < p.NetAt(occ - 1, rate)))
                throw new Exception($"lease {p.Name} at {occ}% / {rate}%");
        }
        Check(true, "all projects at 0-100% occupancy and 100-400% rates reconcile rent, fees and increasing occupancy");
    }
}
