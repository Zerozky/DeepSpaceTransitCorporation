using System;
using System.Collections.Generic;

namespace DeepSpaceTransit;

internal sealed class TurnaroundAdvice
{
    internal sealed class Option
    {
        internal readonly string Name, Detail;
        internal readonly ServiceSpan Span;
        internal readonly int Ships, Payout, Trips, SeatChange, LostService;
        internal readonly bool Dispatch;
        internal readonly List<(int Edge, int Before, int After)> OuterChanges = new();

        internal Option(ServiceSpan span, int ships, string detail, Traffic baseline, Traffic result, Itinerary line, Predicate<int> outside)
        {
            Span = span;
            Ships = ships;
            Name = span.Full ? Tr("全部恢复全程") : span.Title(line);
            Detail = detail;
            Payout = result.Payout;
            Trips = result.Dispatch ? result.Trips : 0;
            Dispatch = result.Dispatch;
            for (int i = 0; i < line.Path.Length - 1; i++)
            {
                if (!outside(i)) continue;
                int edge = line.Edge(i);
                int before = baseline.Dispatch ? baseline.Lines[edge].Capacity : 0;
                int after = result.Dispatch ? result.Lines[edge].Capacity : 0;
                if (before == after) continue;
                OuterChanges.Add((edge, before, after));
                SeatChange += after - before;
                if (before > 0 && after == 0) LostService++;
            }
            OuterChanges.Sort((a, b) => (a.After - a.Before).CompareTo(b.After - b.Before));
        }
    }

    internal readonly List<Option> Options = new();
    internal Option Balanced, Recommended, MostTrips, Full;
    internal Investment BalancedOrder, RecommendedOrder, MostTripsOrder, FullOrder;

    internal IEnumerable<int> Evaluate(Ledger source, int day, Traffic baseline, int id, ServiceSpan focus)
    {
        var line = source.Fleet.Route(id);
        var fleet = source.Fleet;
        var full = new Turnaround(fleet, id, default).Full;
        int baselineTrips = baseline.Dispatch ? baseline.Trips : 0;
        long bestScore = 0;
        void Add(ServiceSpan span, int ships, string detail, Investment quote, Predicate<int> outside)
        {
            var option = new Option(span, ships, detail, baseline, quote.Result, line, outside);
            Options.Add(option);
            if (span.Full) { Full = option; FullOrder = quote; }
            if (!option.Dispatch || option.LostService != 0) return;
            if (option.Trips > baselineTrips && (MostTrips == null ||
                option.Trips > MostTrips.Trips ||
                (option.Trips == MostTrips.Trips && option.Payout > MostTrips.Payout)))
            {
                MostTrips = option;
                MostTripsOrder = quote;
            }
            if (option.Payout > baseline.Payout && (Recommended == null ||
                option.Payout > Recommended.Payout ||
                (option.Payout == Recommended.Payout && option.Trips > Recommended.Trips)))
            {
                Recommended = option;
                RecommendedOrder = quote;
            }
            // Equal weight for relative gains, using a common denominator
            // and a one-unit base for zero income or zero delivered riders.
            if (option.Payout < baseline.Payout || option.Trips < baselineTrips) return;
            long score = (long)(option.Payout - baseline.Payout) * Math.Max(1, baselineTrips)
                       + (long)(option.Trips - baselineTrips) * Math.Max(1, baseline.Payout);
            if (score > bestScore || (score == bestScore && Balanced != null && option.Ships < Balanced.Ships))
            {
                bestScore = score;
                Balanced = option;
                BalancedOrder = quote;
            }
        }
        void Try(Turnaround draft)
        {
            int ships = 0;
            string detail = Tr("改跑这段");
            for (int kind = 0; kind < full.Length; kind++)
            {
                int count = draft.Change(kind);
                if (count <= 0) continue;
                ships += count;
                detail += Fmt($"  {Fleet.Classes[kind]} {count} 艘");
            }
            Add(draft.Span, ships, detail, Investment.Roster(source, day, draft),
                i => i < draft.Span.First || i >= draft.Span.Last);
        }

        int primary = 0;
        for (int kind = 1; kind < full.Length; kind++)
            if (full[kind] > full[primary]) primary = kind;
        if (!line.Paused && full[primary] > 0 && line.Path.Length > 2)
        {
            foreach (var span in Spans(source, line, new LineOperations(line, baseline), focus))
            {
                var first = new Turnaround(fleet, id, span);
                first.Move(primary, 1);
                Try(first);
                yield return Options.Count;

                var larger = new Turnaround(fleet, id, span);
                int total = 0;
                for (int kind = 0; kind < full.Length; kind++)
                {
                    int count = full[kind] / 2;
                    total += count;
                    larger.Move(kind, count);
                }
                if (total >= 2)
                {
                    Try(larger);
                    yield return Options.Count;
                }
                else
                {
                    for (int kind = 0; kind < full.Length; kind++)
                    {
                        if (kind == primary || full[kind] == 0) continue;
                        var alternate = new Turnaround(fleet, id, span);
                        alternate.Move(kind, 1);
                        Try(alternate);
                        yield return Options.Count;
                        break;
                    }
                }
            }
        }

        // For restoration, the perimeter is every edge omitted by at least
        // one of the short runs being restored. It may include the full line.
        int shortCount = 0, latestStart = 0, earliestEnd = line.Path.Length - 1;
        foreach (var ship in fleet.Ships)
        {
            if (ship.Line != id || ship.Span.Full) continue;
            shortCount++;
            latestStart = Math.Max(latestStart, ship.Span.First);
            earliestEnd = Math.Min(earliestEnd, ship.Span.Last);
        }
        if (shortCount > 0)
        {
            Add(default, shortCount, Fmt($"{shortCount} 艘船改跑全程"), Investment.RestoreFullRoster(source, day, line),
                i => i < latestStart || i >= earliestEnd);
            yield return Options.Count;
        }
    }

    private static List<ServiceSpan> Spans(Ledger source, Itinerary line, LineOperations report, ServiceSpan focus)
    {
        const int Limit = 3;
        var spans = new List<ServiceSpan>(Limit);
        var segments = new List<int>(report.Segments.Length);
        for (int i = 0; i < report.Segments.Length; i++) segments.Add(i);
        segments.Sort((a, b) =>
        {
            var first = report.Segments[a];
            var second = report.Segments[b];
            int byDenied = second.Denied.CompareTo(first.Denied);
            if (byDenied != 0) return byDenied;
            int byLoad = second.Percent.CompareTo(first.Percent);
            if (byLoad != 0) return byLoad;
            int byRiders = second.Riders.CompareTo(first.Riders);
            return byRiders != 0 ? byRiders : a.CompareTo(b);
        });
        void Add(ServiceSpan span)
        {
            if (span.Full || spans.Contains(span) || spans.Count == Limit) return;
            for (int i = span.First; i < span.Last; i++)
                if (!source.Lines[line.Edge(i)].Running) return;
            spans.Add(span);
        }
        Add(focus);
        Add(report.BusySpan(line, segments[0]));
        foreach (int segment in segments)
            if (!spans.Exists(s => segment >= s.First && segment < s.Last)) Add(report.BusySpan(line, segment));
        foreach (int segment in segments)
            Add(ServiceSpan.Between(line, segment, segment + 1));
        return spans;
    }
}
