namespace DeepSpaceTransit;

// Applies one day to a detached ledger. The caller decides whether to persist it.
internal static class DailySimulation
{
    internal static DailyReport Advance(Ledger current, int day)
    {
        if (day < 1 || day < current.Land.LastDay) throw Ledger.Invalid();
        if (current.Settled(day) || (!current.Land.HasActivity && !current.HasTracks)) return null;
        var traffic = new Traffic(current, day);
        var report = DailyReport.Capture(day, traffic);
        current.History.Append(report);
        for (int i = 0; i < current.Lines.Length; i++)
        {
            Service line = current.Lines[i];
            if (report.Lines[i] == null) continue;
            var flow = traffic.Lines[i];
            line.Last = day;
            line.Count++;
            line.LastRiders = flow.Riders;
            line.LastNet = flow.Net;
            line.Earnings = checked(line.Earnings + flow.Net);
        }
        current.Fleet.Settle(traffic);
        AdvanceDevelopment(current, traffic, day);
        return report;
    }

    // Only these changes affect tomorrow's demand and schedule. A property
    // preview must not settle the ships referenced by a shared traffic plan.
    internal static void AdvanceDevelopment(Ledger current, Traffic traffic, int day)
    {
        foreach (var line in current.Lines)
            if (line.Remaining > 0 && --line.Remaining == 0) line.Grade++;
        current.Land.Advance(traffic, day);
    }
}
