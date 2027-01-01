using System;
using System.Collections.Generic;
using System.Text;

namespace DeepSpaceTransit;

// Snapshot the operated grade and fare as well as frequency. A new price or
// a completed project must never revalue past trips.
internal sealed class DailyReport
{
    internal readonly int Day, Rent, Trips, Missed, Shortfall;
    internal readonly HistoricalRules.ReportLine[] Lines = new HistoricalRules.ReportLine[Network.Routes.Length];
    internal int Revenue, Expenses, Transfers, Retail, Maintenance;
    internal int Through, FleetCost;
    internal bool MixedFares { get; private set; }
    internal int Net => Revenue + Retail - Expenses - Maintenance - FleetCost;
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

    private void Add(int version, int id, int frequency, int riders, int grade, int fare, int express, int limited, bool manual, FareMix mix = null)
    {
        if (mix != null)
        {
            if (version < 14 || !manual || FleetCost == 0) throw Ledger.Invalid();
            MixedFares = true;
        }
        if ((uint)id >= Lines.Length || Lines[id] != null || (uint)frequency > 2 ||
            grade < 1 || grade > 4 || (uint)fare >= HistoricalRules.FareCount ||
            (uint)riders > HistoricalRules.Capacity(version, grade, frequency, FleetCost > 0) || express > riders || limited > riders - express ||
            (FleetCost == 0 && (manual || express + limited != 0))) throw Ledger.Invalid();
        var flow = Lines[id] = new HistoricalRules.ReportLine(id, frequency, riders, grade, fare, express, limited, manual, mix);
        Revenue += flow.Revenue;
        Expenses += flow.Cost;
        Transfers += riders;
    }

    internal static DailyReport Capture(int day, Traffic plan)
    {
        var report = new DailyReport(day, plan.Rent, plan.Dispatch ? plan.Trips : 0,
            plan.Dispatch ? plan.Missed : plan.Demand, Math.Max(0, -plan.Net - plan.Rent));
        report.FleetCost = plan.ChargedFleetCost;
        if (plan.Dispatch)
        {
            report.Retail = plan.Retail;
            report.Through = plan.Through;
            report.Transfers -= plan.Through;
            report.Maintenance = plan.Maintenance;
            for (int i = 0; i < plan.Lines.Length; i++)
                if (plan.Lines[i].Cost > 0)
                {
                    var flow = plan.Lines[i];
                    report.Add(Ledger.CurrentVersion, i, flow.Frequency, flow.Riders, flow.Grade, flow.Fare, flow.Express, flow.Limited, flow.Manual, flow.Mix);
                    var stored = report.Lines[i];
                    if (stored.Rate != flow.Rate || stored.Cost != flow.Cost || stored.Revenue != flow.Revenue)
                        throw Ledger.Invalid();
                }
        }
        if (report.Paid != plan.Payout || report.Transfers != (plan.Dispatch ? plan.Transfers : 0)) throw Ledger.Invalid();
        return report;
    }

    internal void Write(StringBuilder data)
    {
        data.Append(FormattableString.Invariant($"|D{Day},{Rent},{Trips},{Missed},{Shortfall},{Retail},{Maintenance},{Through},{FleetCost}"));
        for (int i = 0; i < Lines.Length; i++)
        {
            var flow = Lines[i];
            if (flow == null) continue;
            data.Append(FormattableString.Invariant($",{i}:{flow.Frequency}:{flow.Riders}:{flow.Grade}:{flow.Fare}:{flow.Express}:{flow.Limited}:{(flow.Manual ? 1 : 0)}"));
            flow.Mix?.Write(data);
        }
    }

    // Reports retain actual charges even after the underlying ships are sold.
    internal bool FitsCosts(int version, int nextShip)
    {
        int stations = version < 10 ? 10 : Network.Stations.Length;
        int facilities = version < 6 ? 0 : stations * (version < 15 ? 7 : 11);
        long ships = version < 7 ? 0 : HistoricalRules.FleetLimit(version, nextShip);
        return Maintenance <= facilities && FleetCost <= ships &&
            (Shortfall == 0 || Shortfall <= facilities + ships + HistoricalRules.MaxOperatingCost(version >= 6 ? 4 : 1));
    }

    internal static DailyReport Read(string record, Ledger ledger, int previous, int version)
    {
        if (!record.StartsWith("D", StringComparison.Ordinal)) throw Ledger.Invalid();
        var fields = record.Substring(1).Split(',');
        int start = version >= 7 ? 9 : version >= 6 ? 7 : 5;
        if (fields.Length < start || fields.Length > start + ledger.Lines.Length) throw Ledger.Invalid();
        int Field(int i) => Ledger.Number(fields[i]);
        var report = new DailyReport(Field(0), Field(1), Field(2), Field(3), Field(4));
        int grade = version >= 6 ? 4 : 1;
        int stations = version < 10 ? 10 : ledger.Levels.Length;
        int maxLegs = (version < 10 ? 15 : ledger.Lines.Length) * HistoricalRules.Capacity(version, grade);
        if (version >= 6)
        {
            report.Retail = Field(5);
            report.Maintenance = Field(6);
            if (report.Retail > stations * 20 ||
                (report.Retail > 0 && report.Maintenance < 3)) throw Ledger.Invalid();
        }
        if (version >= 7)
        {
            report.Through = Field(7);
            report.FleetCost = Field(8);
            if (report.Through > maxLegs ||
                report.FleetCost == 1 || (report.Through > 0 && report.FleetCost == 0)) throw Ledger.Invalid();
        }
        if (report.Day <= previous || report.Day > ledger.Land.LastDay ||
            report.Rent > Estate.MaxDailyRent(version) || report.Trips > maxLegs ||
            report.Missed > (version < 10 ? 100000 : 50000000) || !report.FitsCosts(version, ledger.Fleet.NextShip)) throw Ledger.Invalid();
        report.Transfers -= report.Through;
        for (int i = start; i < fields.Length; i++)
        {
            string[] parts = fields[i].Split(':');
            if (parts.Length != (version >= 7 ? 8 : version >= 6 ? 5 : 3) && !(version >= 14 && parts.Length == 9)) throw Ledger.Invalid();
            int id = Ledger.Number(parts[0]);
            report.Add(version, id, Ledger.Number(parts[1]), Ledger.Number(parts[2]),
                version >= 6 ? Ledger.Number(parts[3]) : 1, version >= 6 ? Ledger.Number(parts[4]) : 2,
                version >= 7 ? Ledger.Number(parts[5]) : 0, version >= 7 ? Ledger.Number(parts[6]) : 0,
                version >= 7 && (parts[7] switch { "0" => false, "1" => true, _ => throw Ledger.Invalid() }),
                parts.Length == 9 ? FareMix.Read(parts[8]) : null);
            var line = ledger.Lines[id];
            var flow = report.Lines[id];
            if (!line.Built || flow.Grade > line.Grade || line.Opened > report.Day || line.Last < report.Day ||
                (report.FleetCost == 0 && flow.Riders > report.Trips) || (line.Last == report.Day &&
                (line.LastRiders != flow.Riders || line.LastNet != flow.Net))) throw Ledger.Invalid();
        }
        if (report.Through > (version < 10 ? 8L : Itinerary.MaxStops - 2L) * (report.Trips + (long)report.Transfers) || report.Retail > (2 * report.Trips + report.Transfers) / 25 ||
            (report.Expenses == 0 && (report.Maintenance != 0 || report.FleetCost != 0)) || report.Transfers < 0 || report.Paid < 0 || (report.Shortfall > 0 && report.Expenses > 0) ||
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

    internal void Read(string[] parts, int start, Ledger ledger, int version)
    {
        int count = parts.Length - start - 1;
        if (count < 0 || count > Limit || parts[start] != $"H{count}") throw Ledger.Invalid();
        for (int i = start + 1; i < parts.Length; i++)
            Append(DailyReport.Read(parts[i], ledger, Latest?.Day ?? 0, version));
        // C0 can accompany imported reports. Once city updates exist, they
        // must match a suffix of actual settlement dates, including date jumps.
        var week = ledger.Land.Region.Week;
        if (week.Count > Days.Count) throw Ledger.Invalid();
        for (int i = 0; i < week.Count; i++)
            if (week[i].Day != Days[Days.Count - week.Count + i].Day) throw Ledger.Invalid();
        if (week.Count > 0)
            foreach (var area in ledger.Land.Snapshot())
                if (area.Population > area.Housing) throw Ledger.Invalid();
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
