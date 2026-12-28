using System;
using System.Collections.Generic;

namespace DeepSpaceTransit;

// Draft edits never touch the ledger. A distant click adds the fewest
// intervening stops; a player can force another alignment with waypoints.
internal static class LinePlanning
{
    internal static string Extend(Itinerary line, int destination)
    {
        int n = line.Path.Length;
        if (n == 0)
        {
            line.Path = new[] { destination };
            return "";
        }
        if (line.Closed) return "已闭环，请先撤回末站再延伸。";
        bool close = line.Path[0] == destination && n >= 3;
        if (!close && Array.IndexOf(line.Path, destination) >= 0) return "已选此站。仅可点首站闭环。";

        var previous = new int[Network.Stations.Length];
        Array.Fill(previous, -1);
        foreach (int id in line.Path) previous[id] = id;
        previous[destination] = -1;
        var queue = new Queue<int>();
        int tail = line.Path[n - 1];
        queue.Enqueue(tail);
        while (queue.Count > 0 && previous[destination] < 0)
        {
            int id = queue.Dequeue();
            foreach (var edge in Network.Routes)
            {
                int next = edge.Other(id);
                if (next < 0 || previous[next] >= 0) continue;
                previous[next] = id;
                queue.Enqueue(next);
            }
        }
        if (previous[destination] < 0) return "将重复经过已选站，请撤回或改道。";
        var extension = new Stack<int>();
        for (int id = destination; id != tail; id = previous[id]) extension.Push(id);
        if (n + extension.Count > Itinerary.MaxStops) return $"最多 {Itinerary.MaxStops} 站次，请分段开线。";
        Array.Resize(ref line.Path, n + extension.Count);
        while (extension.Count > 0)
        {
            if (n > 1 && n % 2 == 0) line.Express |= 1 << (n - 1);
            line.Path[n++] = extension.Pop();
        }
        if (close && line.Limited == 0) line.Limited = 1 << ((n - 1) / 2);
        if (close && line.Express == 0) line.Express = 1 << ((n - 1) / 2);
        return "";
    }

    internal static void Undo(Itinerary line)
    {
        int length = line.Path.Length - 1;
        if (length < 0) return;
        Array.Resize(ref line.Path, length);
        int interior = length > 2 ? (1 << (length - 1)) - 2 : 0;
        line.Express &= interior;
        line.Limited &= interior;
    }
}

// Quote and apply exactly the same list of changes. Existing operating tracks
// already occupy their slots. New endpoints include a level-one station.
internal sealed class LineWorks
{
    private readonly List<int> tracks = new();
    private readonly List<int> upgrades = new();
    internal readonly int TrackCost, StationCost, Resumed;
    internal int NewTracks => tracks.Count - Resumed;
    internal int Expansions => upgrades.Count;
    internal int Cost => TrackCost + StationCost;

    internal LineWorks(Ledger source, Itinerary draft)
    {
        var added = new int[source.Levels.Length];
        for (int i = 0; i + 1 < draft.Path.Length; i++)
        {
            int id = draft.Edge(i);
            if (source.Lines[id].Running) continue;
            tracks.Add(id);
            if (source.Lines[id].Built) Resumed++;
            else TrackCost += Network.Routes[id].Cost;
            added[draft.Path[i]]++;
            added[draft.Path[i + 1]]++;
        }
        for (int id = 0; id < added.Length; id++)
        {
            if (added[id] == 0) continue;
            int needed = source.At(id, true) + added[id];
            for (int level = Math.Max(1, source.Levels[id]); Network.Capacity(level) < needed; level++)
            {
                StationCost += Network.UpgradeCost(level);
                upgrades.Add(id);
            }
        }
    }

    internal void Apply(Ledger state, int day, bool replace)
    {
        foreach (int station in upgrades)
            state.Levels[station] = Math.Max(1, state.Levels[station]) + 1;
        foreach (int id in tracks)
        {
            if (state.Lines[id].Built) state.Lines[id].Running = true;
            else
            {
                state.OpenLine(id, day);
                if (replace) state.Lines[id].Frequency = Service.FleetOnly;
            }
        }
    }
}

internal sealed partial class Investment
{
    internal static Investment OpenItinerary(Ledger source, int day, Itinerary draft) =>
        QuoteItinerary(source, day, draft, true);

    // Quote the complete service once. The ordinary investment transaction then
    // commits the tracks, timetable, ship and cash together, or none of them.
    internal static Investment FirstService(Ledger source, int day)
    {
        if (!source.CanStartService) throw new InvalidOperationException("已有航线或飞船，请到船队调度安排运营。");
        var edge = Network.Routes[0];
        var line = Itinerary.NewLine(source.Fleet);
        line.Path = new[] { edge.A, edge.B };
        return QuoteItinerary(source, day, line, true, firstShip: true);
    }

    private static Investment QuoteItinerary(Ledger source, int day, Itinerary draft, bool build, bool firstShip = false)
    {
        var snapshot = draft.Copy();
        bool create = snapshot.Id == 0;
        if (create) snapshot.Id = source.Fleet.NextLine;
        var works = build ? new LineWorks(source, snapshot) : null;
        string detail = snapshot.Name + (snapshot.Paused ? " · 暂停" : snapshot.Replace ? " · 船队接管" : " · 保留接驳");
        if (create) detail += firstShip ? " · " + Fleet.Models[0].Name : " · 待配船";
        if (works != null) detail += $" · 新建 {works.NewTracks} 段 · 扩站 {works.Expansions} 次 · 复开 {works.Resumed} 段";
        int cost = (works?.Cost ?? 0) + (firstShip ? Fleet.Models[0].Price : 0);
        return new Investment(source, day, firstShip ? "开通首航" : create ? "开设线路" : "更新线路", detail, cost, state =>
        {
            works?.Apply(state, day, snapshot.Replace);
            snapshot.Validate(state);
            var fleet = state.Fleet;
            if (create)
            {
                if (fleet.Routes.Count >= Fleet.MaxLines) throw new InvalidOperationException("运营线路已满。");
                fleet.NextLine = checked(fleet.NextLine + 1);
                fleet.Routes.Add(snapshot.Copy());
                if (firstShip) AddShips(state, day, 0, snapshot.Id, 0, 1, default);
            }
            else
            {
                var previous = fleet.Route(snapshot.Id);
                foreach (var ship in fleet.Ships)
                    if (ship.Line == snapshot.Id) ship.Span = ship.Span.Remap(previous, snapshot);
                fleet.Routes[fleet.Routes.IndexOf(previous)] = snapshot.Copy();
            }
        });
    }
}
