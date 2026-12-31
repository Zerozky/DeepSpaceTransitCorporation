using System;
using System.Collections.Generic;

namespace DeepSpaceTransit;

internal sealed partial class Investment
{
    internal static Investment Configure(Ledger source, int day, Itinerary draft) =>
        QuoteItinerary(source, day, draft, false);

    internal static Investment Withdraw(Ledger source, int day, int id) =>
        new(source, day, Tr("撤销线路"), source.Fleet.Route(id).Name + Tr(" · 配船归港"), 0, ledger =>
        {
            var fleet = ledger.Fleet;
            fleet.Routes.Remove(fleet.Route(id));
            foreach (var ship in fleet.Ships)
                if (ship.Line == id)
                {
                    ship.Line = ship.Class = 0;
                    ship.Span = default;
                }
        });

    // Bound a single interactive forecast, never the size of the saved roster.
    // A 31-stop route can generate 465 separate rides per new vessel.
    internal const int PurchaseBatch = 512;

    internal static Investment Purchase(Ledger source, int day, int model, int line, int kind, int count = 1, ServiceSpan span = default)
    {
        if ((uint)model >= Fleet.Models.Length || count < 1) throw Ledger.Invalid();
        var spec = Fleet.Models[model];
        if (count > PurchaseBatch)
            throw new InvalidOperationException(Fmt($"每次最多购买 {PurchaseBatch} 艘，请分批采购。船队总量不限。"));
        if (count > int.MaxValue - source.Fleet.NextShip)
            throw new InvalidOperationException(Tr("船号超出范围。"));
        string target = Target(source, line, kind);
        if (!span.Full) target += " · " + span.Title(source.Fleet.Route(line));
        return new Investment(source, day, Phrase(Tr("购入"), spec.Name), Fmt($"{count} 艘 · 每艘 {spec.Seats} 座   /   {target}"),
            count * spec.Price, ledger => AddShips(ledger, day, model, line, kind, count, span));
    }

    private static void AddShips(Ledger ledger, int day, int model, int line, int kind, int count, ServiceSpan span)
    {
        var fleet = ledger.Fleet;
        for (int i = 0; i < count; i++)
            fleet.Ships.Add(new Vessel { Id = checked(fleet.NextShip++), Model = model, Line = line, Class = kind, Span = span });
        fleet.Validate(ledger, day);
    }

    internal static Investment SellShip(Ledger source, int day, int id)
    {
        var ship = source.Fleet.Ship(id);
        return new Investment(source, day, Phrase(Tr("出售"), ship.Spec.Name), Fmt($"#{id:00} · 原价七折回收"), -ship.Sale,
            l => l.Fleet.Ships.Remove(l.Fleet.Ship(id)));
    }

    internal int AssignedShipId { get; private set; }
    internal static Investment Assign(Ledger source, int day, int id, int line, int kind) =>
        AssignMany(source, day, new[] { id }, line, kind);

    // Snapshot IDs at quote time. A subsequent edit to the UI selection must not alter an order.
    private static HashSet<int> Selection(Fleet fleet, IEnumerable<int> ids)
    {
        var selected = new HashSet<int>();
        foreach (int id in ids)
            if (!selected.Add(id)) throw Ledger.Invalid();
        int found = 0;
        foreach (var ship in fleet.Ships) if (selected.Contains(ship.Id)) found++;
        if (selected.Count == 0 || found != selected.Count)
            throw new InvalidOperationException(Tr("请重新选择飞船。"));
        return selected;
    }

    // -1 keeps the individual value, 0 is an explicit return to port (line) or local (kind).
    internal static Investment AssignMany(Ledger source, int day, IEnumerable<int> ids, int line, int kind, ServiceSpan? span = null)
    {
        var selected = Selection(source.Fleet, ids);
        var first = source.Fleet.Ships.Find(v => selected.Contains(v.Id));
        if (line < -1 || kind < -1 || kind > 2 || (line == 0 && kind > 0)) throw Ledger.Invalid();
        if (line == -1 && source.Fleet.Ships.Exists(v => selected.Contains(v.Id) && v.Line == 0))
            throw new InvalidOperationException(Tr("已选闲置船，请先指定目标线路。"));
        string target = line == 0 ? Tr("归港闲置") :
            (line == -1 ? Tr("保留各自线路") : source.Fleet.Route(line).Name) + " · " +
            (kind == -1 ? Tr("保持原班次") : Fleet.Classes[kind]);
        if (span.HasValue)
        {
            if (line <= 0) throw Ledger.Invalid();
            target += " · " + span.Value.Title(source.Fleet.Route(line));
        }
        string who = selected.Count == 1 ? $"#{first.Id:00}  {first.Spec.Name}" : Fmt($"已选 {selected.Count} 艘");
        return new Investment(source, day, line == 0 ? Tr("归港闲置") : Tr("调配飞船"), who + "   /   " + target, 0, ledger =>
        {
            foreach (var v in ledger.Fleet.Ships)
            {
                if (!selected.Contains(v.Id)) continue;
                if (line != -1)
                {
                    // An explicit range wins. Changing only the class preserves each short turn.
                    v.Span = span ?? (v.Line == line ? v.Span : default);
                    v.Line = line;
                }
                if (v.Line == 0) v.Class = 0;
                else if (kind != -1) v.Class = kind;
            }
            ledger.Fleet.Validate(ledger, day);
        }) { AssignedShipId = selected.Count == 1 ? first.Id : 0 };
    }

    internal static Investment TradeIn(Ledger source, int day, IEnumerable<int> ids, int model)
    {
        if ((uint)model >= Fleet.Models.Length) throw Ledger.Invalid();
        var selected = Selection(source.Fleet, ids);
        var spec = Fleet.Models[model];
        var orders = source.Fleet.Ships.FindAll(v => selected.Contains(v.Id) && v.Model != model);
        if (orders.Count == 0) throw new InvalidOperationException(Tr("已选飞船均为该型号。"));
        int recovery = 0;
        foreach (var ship in orders) recovery = checked(recovery + ship.Sale);
        int total = checked(orders.Count * spec.Price);
        string detail = Fmt($"{orders.Count} 艘换为{spec.Name} · 新船 {total} · 旧船抵 {recovery} · 保留配属");
        return new Investment(source, day, Tr("换购飞船"), detail, total - recovery, ledger =>
        {
            var fleet = ledger.Fleet;
            // A new hull gets a new ID and counters. Existing hulls retain their lifetime statistics.
            var replacements = new List<Vessel>();
            foreach (var ship in fleet.Ships)
                if (selected.Contains(ship.Id) && ship.Model != model)
                    replacements.Add(new Vessel { Id = checked(fleet.NextShip++), Model = model, Line = ship.Line, Class = ship.Class, Span = ship.Span });
            fleet.Ships.RemoveAll(v => selected.Contains(v.Id) && v.Model != model);
            fleet.Ships.AddRange(replacements);
            fleet.Validate(ledger, day);
        }) { AssignedShipId = source.Fleet.NextShip };
    }

    private static string Target(Ledger source, int line, int kind)
    {
        if ((uint)kind > 2 || (line == 0 && kind != 0)) throw Ledger.Invalid();
        return line == 0 ? Tr("归港闲置") : source.Fleet.Route(line).Name + " · " + Fleet.Classes[kind];
    }

    // Try only idle ships. Never move an earning ship or purchase one implicitly.
    internal static Investment AutoAssign(Ledger source, int day, int line, int kind)
    {
        Investment best = null;
        // Ride choice breaks equal travel costs in fleet order. Compare actual receipts.
        foreach (var v in source.Fleet.Ships)
        {
            if (v.Line != 0) continue;
            var option = Assign(source, day, v.Id, line, kind);
            if (best == null || option.Result.Payout > best.Result.Payout) best = option;
        }
        return best ?? throw new InvalidOperationException(Tr("暂无闲置船，请先采购或调船归港。"));
    }
}
