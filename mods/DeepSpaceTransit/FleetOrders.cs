using System;

namespace DeepSpaceTransit;

internal sealed partial class Investment
{
    internal static Investment Configure(Ledger source, int day, Itinerary draft)
    {
        var snapshot = draft.Copy();
        bool create = snapshot.Id == 0;
        if (create) snapshot.Id = source.Fleet.NextLine;
        snapshot.Validate(source);
        string detail = snapshot.Name + (snapshot.Paused ? " · 暂停" : snapshot.Replace ? " · 船队接管" : " · 保留接驳");
        if (create) detail += " · 待配船";
        return new Investment(source, day, create ? "开设线路" : "更新线路", detail, 0, ledger =>
        {
            var fleet = ledger.Fleet;
            if (create)
            {
                if (fleet.Routes.Count >= Fleet.MaxLines) throw new InvalidOperationException("运营线路已满。");
                fleet.NextLine = checked(fleet.NextLine + 1);
                fleet.Routes.Add(snapshot.Copy());
            }
            else fleet.Routes[fleet.Routes.IndexOf(fleet.Route(snapshot.Id))] = snapshot.Copy();
        });
    }

    internal static Investment Withdraw(Ledger source, int day, int id) =>
        new(source, day, "撤销线路", source.Fleet.Route(id).Name + " · 配船归港", 0, ledger =>
        {
            var fleet = ledger.Fleet;
            fleet.Routes.Remove(fleet.Route(id));
            foreach (var ship in fleet.Ships)
                if (ship.Line == id) ship.Line = ship.Class = 0;
        });

    internal static Investment Purchase(Ledger source, int day, int model, int line, int kind)
    {
        if ((uint)model >= Fleet.Models.Length) throw Ledger.Invalid();
        var spec = Fleet.Models[model];
        return new Investment(source, day, "购入" + spec.Name, spec.Seats + " 座   /   " + Target(source, line, kind), spec.Price, ledger =>
        {
            var fleet = ledger.Fleet;
            if (fleet.Ships.Count >= Fleet.MaxShips) throw new InvalidOperationException("船队已满，请先出售闲置船。");
            fleet.Ships.Add(new Vessel { Id = fleet.NextShip, Model = model, Line = line, Class = kind });
            fleet.NextShip = checked(fleet.NextShip + 1);
            fleet.Validate(ledger, day);
        });
    }

    internal static Investment SellShip(Ledger source, int day, int id)
    {
        var ship = source.Fleet.Ship(id);
        return new Investment(source, day, "出售" + ship.Spec.Name, "原价七折回收", -ship.Sale,
            l => l.Fleet.Ships.Remove(l.Fleet.Ship(id)));
    }

    internal int AssignedShipId { get; private set; }

    internal static Investment Assign(Ledger source, int day, int id, int line, int kind) =>
        new(source, day, line == 0 ? "归港闲置" : "调配飞船", $"#{id:00}  {source.Fleet.Ship(id).Spec.Name}   /   " + Target(source, line, kind), 0, ledger =>
        {
            var v = ledger.Fleet.Ship(id);
            v.Line = line;
            v.Class = kind;
            ledger.Fleet.Validate(ledger, day);
        }) { AssignedShipId = id };

    private static string Target(Ledger source, int line, int kind)
    {
        if ((uint)kind > 2) throw Ledger.Invalid();
        return line == 0 ? "归港闲置" : source.Fleet.Route(line).Name + " · " + Fleet.Classes[kind];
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
        return best ?? throw new InvalidOperationException("暂无闲置船，请先采购或调船归港。");
    }
}
