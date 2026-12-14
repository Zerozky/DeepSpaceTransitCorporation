using System;
using System.Collections.Generic;
using System.Text;

namespace DeepSpaceTransit;

// Store only settled departures. Frequency and riders reconstruct fares at
// the v0.5 tariff, independent of tomorrow's timetable or district growth.
internal sealed class DailyReport
{
    internal readonly int Day, Rent, Trips, Missed, Shortfall;
    internal readonly LineFlow[] Lines = new LineFlow[Network.Routes.Length];
    internal int Revenue, Expenses, Transfers;
    internal int Net => Revenue - Expenses;
    internal int Paid => Net + Rent;

    private DailyReport(int day, int rent, int trips, int missed, int shortfall)
    {
        Day = day;
        Rent = rent;
        Trips = trips;
        Missed = missed;
        Shortfall = shortfall;
        Transfers = -trips;
    }

    private void Add(int id, int frequency, int riders)
    {
        if ((uint)id >= Lines.Length || Lines[id] != null || (uint)frequency > 2 ||
            (uint)riders > Traffic.Seats(frequency)) throw Ledger.Invalid();
        Route route = Network.Routes[id];
        var flow = Lines[id] = new LineFlow { Frequency = frequency, Riders = riders, Rate = route.Rate,
            Cost = Traffic.OperatingCost(route, frequency), Capacity = Traffic.Seats(frequency) };
        Revenue += flow.Revenue;
        Expenses += flow.Cost;
        Transfers += riders;
    }

    internal static DailyReport Capture(int day, Ledger ledger, Traffic plan)
    {
        var report = new DailyReport(day, plan.Rent, plan.Dispatch ? plan.Trips : 0,
            plan.Dispatch ? plan.Missed : plan.Demand, Math.Max(0, -plan.Net - plan.Rent));
        if (plan.Dispatch)
            for (int i = 0; i < plan.Lines.Length; i++)
                if (ledger.Lines[i].Running) report.Add(i, ledger.Lines[i].Frequency, plan.Lines[i].Riders);
        if (report.Paid != plan.Payout) throw Ledger.Invalid();
        return report;
    }

    internal void Write(StringBuilder data)
    {
        data.Append(FormattableString.Invariant($"|D{Day},{Rent},{Trips},{Missed},{Shortfall}"));
        for (int i = 0; i < Lines.Length; i++)
        {
            var flow = Lines[i];
            if (flow == null) continue;
            data.Append(FormattableString.Invariant($",{i}:{flow.Frequency}:{flow.Riders}"));
        }
    }

    internal static DailyReport Read(string record, Ledger ledger, int previous)
    {
        if (!record.StartsWith("D", StringComparison.Ordinal)) throw Ledger.Invalid();
        var fields = record.Substring(1).Split(',');
        if (fields.Length < 5 || fields.Length > 5 + ledger.Lines.Length) throw Ledger.Invalid();
        int Field(int i) => Ledger.Number(fields[i]);
        var report = new DailyReport(Field(0), Field(1), Field(2), Field(3), Field(4));
        int maxCost = 0;
        foreach (var route in Network.Routes) maxCost += Traffic.OperatingCost(route, 2);
        if (report.Day <= previous || report.Day > ledger.Land.LastDay ||
            report.Rent > ledger.Land.Plots.Length * 14 || report.Trips > ledger.Lines.Length * Traffic.Seats(2) ||
            report.Missed > 100000 || report.Shortfall > maxCost) throw Ledger.Invalid();
        for (int i = 5; i < fields.Length; i++)
        {
            string[] parts = fields[i].Split(':');
            if (parts.Length != 3) throw Ledger.Invalid();
            int id = Ledger.Number(parts[0]);
            report.Add(id, Ledger.Number(parts[1]), Ledger.Number(parts[2]));
            var line = ledger.Lines[id];
            var flow = report.Lines[id];
            if (!line.Built || line.Opened > report.Day || line.Last < report.Day ||
                flow.Riders > report.Trips || (line.Last == report.Day &&
                (line.LastRiders != flow.Riders || line.LastNet != flow.Net))) throw Ledger.Invalid();
        }
        if (report.Transfers < 0 || report.Paid < 0 || (report.Shortfall > 0 && report.Expenses > 0) ||
            (report.Shortfall == 0 && report.Expenses == 0 && report.Missed > 0)) throw Ledger.Invalid();
        return report;
    }
}

internal enum Ranking { Forecast, Week, Lifetime }

internal sealed class Reports
{
    internal const int Limit = 28;
    internal readonly List<DailyReport> Days = new();
    internal DailyReport Latest => Days.Count == 0 ? null : Days[Days.Count - 1];

    internal void Append(DailyReport report)
    {
        if (Days.Count == Limit) Days.RemoveAt(0);
        Days.Add(report);
    }

    internal void Write(StringBuilder data)
    {
        data.Append("|H").Append(Days.Count);
        foreach (var report in Days) report.Write(data);
    }

    internal void Read(string[] parts, int start, Ledger ledger)
    {
        int count = parts.Length - start - 1;
        if (count < 0 || count > Limit || parts[start] != $"H{count}") throw Ledger.Invalid();
        for (int i = start + 1; i < parts.Length; i++)
            Append(DailyReport.Read(parts[i], ledger, Latest?.Day ?? 0));
        if (Latest == null) return;
        if (Latest.Day != ledger.Land.LastDay || Latest.Rent != ledger.Land.LastRent) throw Ledger.Invalid();
        int rent = 0;
        foreach (var day in Days) rent += day.Rent;
        if (rent > ledger.Land.TotalRent) throw Ledger.Invalid();
        for (int i = 0; i < ledger.Lines.Length; i++)
        {
            var line = ledger.Lines[i];
            int runs = 0, net = 0;
            bool foundLast = false;
            foreach (var day in Days)
            {
                if (day.Lines[i] == null) continue;
                runs++;
                net += day.Lines[i].Net;
                foundLast |= day.Day == line.Last;
            }
            if (runs > line.Count || (line.Last >= Days[0].Day && !foundLast) ||
                (runs == line.Count && net != line.Earnings)) throw Ledger.Invalid();
        }
    }

    internal List<(int id, long net, bool included)> Rank(Ledger ledger, Traffic traffic, Ranking mode)
    {
        var result = new List<(int id, long net, bool included)>();
        for (int i = 0; i < ledger.Lines.Length; i++)
        {
            var line = ledger.Lines[i];
            if (!line.Built) continue;
            long net = 0;
            bool included = false;
            if (mode == Ranking.Forecast)
            {
                net = traffic.Lines[i].Net;
                included = line.Running;
            }
            else if (mode == Ranking.Lifetime)
            {
                net = line.Earnings;
                included = line.Count > 0;
            }
            else
            {
                foreach (var report in Days)
                    if (report.Day > Latest.Day - 7 && report.Lines[i] != null)
                    {
                        net += report.Lines[i].Net;
                        included = true;
                    }
            }
            result.Add((i, net, included));
        }
        result.Sort((a, b) => a.included != b.included ? b.included.CompareTo(a.included) :
            a.net != b.net ? b.net.CompareTo(a.net) : a.id.CompareTo(b.id));
        return result;
    }
}
