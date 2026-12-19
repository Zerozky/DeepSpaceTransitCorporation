using System;

namespace DeepSpaceTransit;

// Applies one day to a detached ledger. The caller decides whether to persist it.
internal static class DailySimulation
{
    internal static DailyReport Advance(Ledger current, int day)
    {
        if (day < 1 || day < current.Land.LastDay) throw Ledger.Invalid();
        if (current.Settled(day) ||
            (!current.Land.HasActivity && !Array.Exists(current.Lines, line => line.Built))) return null;
        var traffic = new Traffic(current, day);
        var report = DailyReport.Capture(day, traffic);
        current.History.Append(report);
        for (int i = 0; i < current.Lines.Length; i++)
        {
            Service line = current.Lines[i];
            if (line.Remaining > 0 && --line.Remaining == 0) line.Grade++;
            if (!traffic.Dispatch || !line.Running) continue;
            var flow = traffic.Lines[i];
            line.Last = day;
            line.Count++;
            line.LastRiders = flow.Riders;
            line.LastNet = flow.Net;
            line.Earnings = checked(line.Earnings + flow.Net);
        }
        current.Fleet.Settle(traffic);
        current.Land.Advance(traffic, day);
        return report;
    }
}
