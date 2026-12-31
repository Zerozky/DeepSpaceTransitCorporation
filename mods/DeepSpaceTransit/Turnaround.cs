using System;
using System.Collections.Generic;

namespace DeepSpaceTransit;

// One draft moves ships between the full run and one short turn.
// Other intervals, including overlapping ones, are never used as a reserve.
internal sealed class Turnaround
{
    internal readonly int Line;
    internal readonly ServiceSpan Span;
    internal readonly int[] Full = new int[3], Short = new int[3];
    private readonly int[] delta = new int[3];

    internal Turnaround(Fleet fleet, int line, ServiceSpan span)
    {
        Line = line;
        Span = span;
        foreach (var ship in fleet.Ships)
        {
            if (ship.Line != line) continue;
            if (ship.Span.Full) Full[ship.Class]++;
            else if (ship.Span.Equals(span)) Short[ship.Class]++;
        }
    }

    internal bool Changed => delta[0] != 0 || delta[1] != 0 || delta[2] != 0;
    internal int Change(int kind) => delta[kind];
    internal void Move(int kind, int count)
    {
        if (Span.Full) throw Ledger.Invalid();
        delta[kind] = Math.Clamp(delta[kind] + count, -Short[kind], Full[kind]);
    }

    internal Dictionary<int, ServiceSpan> Orders(Fleet fleet)
    {
        var result = new Dictionary<int, ServiceSpan>();
        var pending = (int[])delta.Clone();
        // Prefer the most recently bought matching ships. No change to fleet order.
        for (int i = fleet.Ships.Count - 1; i >= 0; i--)
        {
            var ship = fleet.Ships[i];
            if (ship.Line != Line) continue;
            int k = ship.Class;
            if (pending[k] > 0 && ship.Span.Full)
            {
                result.Add(ship.Id, Span);
                pending[k]--;
            }
            else if (pending[k] < 0 && ship.Span.Equals(Span))
            {
                result.Add(ship.Id, default);
                pending[k]++;
            }
        }
        if (result.Count == 0 || Array.Exists(pending, n => n != 0))
            throw new InvalidOperationException(Tr("请重新选择调度数量。"));
        return result;
    }
}

internal sealed partial class Investment
{
    internal static Investment Roster(Ledger source, int day, Turnaround draft)
    {
        var line = source.Fleet.Route(draft.Line);
        var orders = draft.Orders(source.Fleet);
        string detail = $"{line.Name} · {draft.Span.Title(line)}   ";
        for (int k = 0; k < 3; k++)
            if (draft.Change(k) != 0) detail += $" {Fleet.Classes[k]} {draft.Change(k):+0;-0}";
        return Roster(source, day, detail, orders);
    }

    internal static Investment RestoreFullRoster(Ledger source, int day, Itinerary line)
    {
        var orders = new Dictionary<int, ServiceSpan>();
        foreach (var ship in source.Fleet.Ships)
            if (ship.Line == line.Id && !ship.Span.Full) orders.Add(ship.Id, default);
        if (orders.Count == 0) throw Ledger.Invalid();
        return Roster(source, day, Fmt($"{line.Name} · {orders.Count} 艘短程船恢复全程"), orders);
    }

    private static Investment Roster(Ledger source, int day, string detail, Dictionary<int, ServiceSpan> orders) =>
        new Investment(source, day, Tr("调整区间"), detail, 0, ledger =>
        {
            foreach (var ship in ledger.Fleet.Ships)
                if (orders.TryGetValue(ship.Id, out var span)) ship.Span = span;
            ledger.Fleet.Validate(ledger, day);
        });
}
