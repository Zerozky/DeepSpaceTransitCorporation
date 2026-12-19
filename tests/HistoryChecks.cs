using System;
using System.Text;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckHistory()
    {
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
            if (live.Capacity != HistoricalRules.Seats(frequency, grade) ||
                stored.Cost != (manual ? Traffic.ManualCost(edge, grade) : live.Cost) ||
                stored.Rate != live.Rate || stored.Revenue != live.Revenue)
                throw new Exception($"v8 requires pricing migration: route {i}, grade {grade}, frequency {frequency}, fare {f}, manual {manual}");
        }
        Check(true, "all current corridor tariff combinations remain representable in v8");

        var ledger = Ledger.Decode(1, null);
        ledger.Land.Plots[0].Owned = true;
        foreach (int day in new[] { 1, 3 })
        {
            var traffic = new Traffic(ledger, day);
            ledger.History.Append(DailyReport.Capture(day, traffic));
            ledger.Land.Advance(traffic, day);
        }
        var data = new StringBuilder("8|0000000000");
        ledger.Land.Write(data);
        data.Append("|FAAAAAAAAAA|V1,1");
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
    }
}
