using System;
using System.Collections.Generic;

namespace DeepSpaceTransit;

// Rebuild from net changes so reversing a click restores the exact ship,
// including its class and span, even after edits to other models.
internal sealed class QuickRoster
{
    private readonly Ledger source;
    private readonly int day;
    private readonly int[] changes = new int[Fleet.Models.Length];
    internal readonly int Line;
    internal IReadOnlyList<Vessel> Ships { get; private set; }
    internal Investment Order { get; private set; }
    internal bool Changed => Order != null;
    internal int Purchased => Ships.Count - source.Fleet.Ships.Count;
    internal int Reused { get; private set; }
    internal int Returned { get; private set; }
    internal int ReturnedShort { get; private set; }

    internal QuickRoster(Ledger source, int day, int line)
    {
        source.Fleet.Route(line);
        this.source = source;
        this.day = day;
        Line = line;
        Show(source.Fleet);
    }

    private void Show(Fleet fleet)
    {
        // Keep mutable display vessels separate from both the source and the quote.
        Ships = fleet.Ships.ConvertAll(v => v.Copy()).AsReadOnly();
    }

    internal int Count(int model)
    {
        int count = 0;
        foreach (var v in Ships)
            if (v.Line == Line && v.Model == model) count++;
        return count;
    }

    internal bool CanMove(int model, int delta)
    {
        if (delta != 1 && delta != -1) return false;
        if ((uint)model >= Fleet.Models.Length) return false;
        if (delta < 0) return Count(model) > 0;
        if (Purchased < Investment.PurchaseBatch && Purchased < int.MaxValue - source.Fleet.NextShip) return true;
        foreach (var v in Ships)
            if (v.Line == 0 && v.Model == model) return true;
        return false;
    }

    internal void Move(int model, int delta)
    {
        if (!CanMove(model, delta)) throw new InvalidOperationException(Tr("无法继续调整配船数量。"));
        var pending = (int[])changes.Clone();
        pending[model] += delta;
        var fleet = source.Fleet.Copy();
        int reused = 0, returned = 0, returnedShort = 0, cost = 0;
        Investment order = null;
        if (Array.Exists(pending, n => n != 0))
        {
            foreach (var v in fleet.Ships)
                if (v.Line == 0 && pending[v.Model] > 0)
                {
                    v.Line = Line;
                    pending[v.Model]--;
                    reused++;
                }
            // Release newest full runs first, then short turns only if necessary.
            for (int pass = 0; pass < 2; pass++)
                for (int i = fleet.Ships.Count - 1; i >= 0; i--)
                {
                    var v = fleet.Ships[i];
                    if (v.Line != Line || pending[v.Model] >= 0 || v.Span.Full != (pass == 0)) continue;
                    if (!v.Span.Full) returnedShort++;
                    v.Line = v.Class = 0;
                    v.Span = default;
                    pending[v.Model]++;
                    returned++;
                }
            for (int m = 0; m < pending.Length; m++)
                for (int n = 0; n < pending[m]; n++)
                {
                    fleet.Ships.Add(new Vessel { Id = fleet.NextShip++, Model = m, Line = Line });
                    cost += Fleet.Models[m].Price;
                }
            int bought = fleet.NextShip - source.Fleet.NextShip;
            order = Investment.QuickDispatch(source, day, fleet, cost,
                Fmt($"{fleet.Route(Line).Name} · 调入 {reused} · 新购 {bought} · 归港 {returned}"));
        }
        Show(fleet);
        changes[model] += delta;
        Reused = reused;
        Returned = returned;
        ReturnedShort = returnedShort;
        Order = order;
    }
}

internal sealed partial class Investment
{
    internal static Investment QuickDispatch(Ledger source, int day, Fleet plan, int cost, string detail, string name = null) =>
        new(source, day, name ?? Tr("调整配船"), detail, cost, ledger =>
        {
            ledger.Fleet = plan.Copy();
            ledger.Fleet.Validate(ledger, day);
        });
}
