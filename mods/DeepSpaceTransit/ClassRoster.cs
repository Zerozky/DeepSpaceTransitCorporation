using System;

namespace DeepSpaceTransit;

// Full-length and short-turn services have independent reserves. A change
// of class never changes a ship's route, endpoints, hull or service record.
internal sealed class ClassRoster
{
    private readonly Ledger source;
    private readonly int day;
    private readonly int[,] initial = new int[2, 3], change = new int[2, 3];
    internal readonly Itinerary Route;

    internal ClassRoster(Ledger source, int day, int id)
    {
        this.source = source;
        this.day = day;
        Route = source.Fleet.Route(id).Copy();
        foreach (var v in source.Fleet.Ships)
            if (v.Line == id) initial[v.Span.Full ? 0 : 1, v.Class]++;
    }

    internal int Count(int group, int kind) => initial[group, kind] + change[group, kind];

    internal bool CanMove(int group, int kind, int amount) =>
        (uint)group < 2 && kind is 1 or 2 && amount is 1 or -1 && Count(group, amount > 0 ? 0 : kind) > 0;

    internal void Move(int group, int kind, int amount)
    {
        if (!CanMove(group, kind, amount)) throw new InvalidOperationException(Tr("没有可调整的飞船。"));
        change[group, 0] -= amount;
        change[group, kind] += amount;
    }

    private int OriginalTier(int kind)
    {
        int tier = source.Fleet.Route(Route.Id).Prices.Index(kind);
        if (tier >= 0) return tier;
        int first = source.Lines[Route.Edge(0)].Fare;
        for (int i = 1; i < Route.Path.Length - 1; i++)
            if (source.Lines[Route.Edge(i)].Fare != first) return -1;
        return first;
    }

    internal int Tier(int kind)
    {
        int index = Route.Prices.Index(kind);
        return index >= 0 ? index : OriginalTier(kind);
    }

    internal void SetPrice(int kind, int tier)
    {
        int original = OriginalTier(kind);
        var previous = source.Fleet.Route(Route.Id).Prices;
        Route.Prices = Route.Prices.Set(kind, tier == original || tier == -1 ? previous.Index(kind) : tier);
    }

    internal Investment Quote()
    {
        var line = source.Fleet.Route(Route.Id);
        if (line.Express == Route.Express && line.Limited == Route.Limited && line.Prices.Equals(Route.Prices) &&
            change[0, 1] == 0 && change[0, 2] == 0 && change[1, 1] == 0 && change[1, 2] == 0) return null;

        // Always rebuild from the original timetable. Cancelling out a pair
        // of edits must restore the very same ship, even with mixed hulls.
        var plan = source.Fleet.Copy();
        var target = plan.Route(line.Id);
        target.Express = Route.Express;
        target.Limited = Route.Limited;
        target.Prices = Route.Prices;
        var pending = (int[,])change.Clone();
        int moved = 0;
        for (int i = plan.Ships.Count - 1; i >= 0; i--)
        {
            var ship = plan.Ships[i];
            if (ship.Line != line.Id) continue;
            int group = ship.Span.Full ? 0 : 1;
            if (pending[group, ship.Class] >= 0) continue;
            int next = pending[group, 0] > 0 ? 0 : pending[group, 1] > 0 ? 1 : 2;
            pending[group, ship.Class]++;
            pending[group, next]--;
            ship.Class = next;
            moved++;
        }
        return Investment.QuickDispatch(source, day, plan, 0, Fmt($"{line.Name} · 调动 {moved} 艘 · 票价与停站"), Tr("安排快慢车"));
    }
}
