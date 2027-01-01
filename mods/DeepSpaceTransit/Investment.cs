using System;
using System.Collections.Generic;

namespace DeepSpaceTransit;

// Every row is an independent alternative against one unchanged company.
// Only a confirmed row is applied to a freshly loaded ledger.
internal sealed partial class Investment
{
    internal readonly Ledger Source;
    internal readonly int Day, Cost, Nights, TomorrowRent;
    internal readonly string Name, Detail;
    internal readonly Traffic Result;
    // Match facility rows by catalog entry, independent of language or row order.
    internal Improvement StationFacility { get; private set; }
    internal bool RemovingFacility => StationFacility != null && Cost == 0;
    private readonly Action<Ledger> change;
    private readonly int[] construction;
    internal int TrackCount => construction.Length;

    internal Investment(Ledger source, int day, string name, string detail, int cost,
                       Action<Ledger> action = null, int[] tracks = null)
    {
        Source = source;
        Day = day;
        Name = name;
        Detail = detail;
        Cost = cost;
        change = action;
        construction = tracks ?? Array.Empty<int>();
        foreach (int id in construction)
        {
            int grade = source.Lines[id].Grade;
            Cost += Infrastructure.Price(Network.Routes[id], grade);
            Nights = Math.Max(Nights, Infrastructure.Nights(grade));
        }
        var copy = source.CopyForPlan();
        Apply(copy, true);
        Result = new Traffic(copy, day);
        if (TrackCount == 1)
        {
            var flow = Result.Lines[construction[0]];
            Detail = flow.Capacity == 0 ? detail + Tr(" · 停运") :
                Fmt($"{detail} · 排班 {flow.Capacity} 座 · 航段 {flow.Cost}/日");
        }
        copy.Land.Advance(Result, day);
        TomorrowRent = copy.Land.Rent;
    }

    internal void Apply(Ledger ledger, bool completed)
    {
        change?.Invoke(ledger);
        foreach (int id in construction)
        {
            var line = ledger.Lines[id];
            if (!line.Built || line.Remaining != 0 || line.Grade != Source.Lines[id].Grade)
                throw new InvalidOperationException(Tr("航道状态已变化，请重新查看报价。"));
            if (completed) line.Grade++;
            else line.Remaining = Infrastructure.Nights(line.Grade);
        }
    }

    internal int Payback(Traffic baseline)
    {
        int gain = Result.Payout - baseline.Payout;
        return gain <= 0 ? -1 : Nights + (Cost + gain - 1) / gain;
    }

    internal static Investment Recommend(List<Investment> choices, Traffic baseline, int cash)
    {
        Investment best = null;
        foreach (var option in choices)
        {
            // One day's saved upkeep cannot value a permanent loss of facilities.
            if (option.RemovingFacility || option.Cost > cash || option.Result.Payout <= baseline.Payout || !option.Result.Dispatch) continue;
            if (best == null || option.Result.Payout > best.Result.Payout ||
                (option.Result.Payout == best.Result.Payout && option.Cost < best.Cost)) best = option;
        }
        return best;
    }

    internal static Investment Construct(Ledger source, int day, int id)
    {
        if (source.Lines[id].Built) throw Ledger.Invalid();
        return new Investment(source, day, Tr("建设航线"), Tr("含简易站，须另行配船"), Network.Routes[id].Cost,
            l => l.OpenLine(id, day));
    }

    internal static Investment Expand(Ledger source, int day, int id)
    {
        if (!source.CanUpgrade(id)) throw Ledger.Invalid();
        int level = source.Levels[id];
        var mask = source.Equipment[id];
        string Change(int before, int after) => before == after ? $"{after}" : $"{before}→{after}";
        string capacity = Change(Infrastructure.Capacity(level, mask), Infrastructure.Capacity(level + 1, mask));
        string berths = Change(Network.Capacity(level), Network.Capacity(level + 1));
        string slots = Change(Infrastructure.Slots(level), Infrastructure.Slots(level + 1));
        string detail = Fmt($"吞吐 {capacity}    席位 {berths}    设施 {slots} 槽");
        return new Investment(source, day, Infrastructure.Terminals[level + 1], detail,
            Network.UpgradeCost(level), l => l.Levels[id]++);
    }

    private static bool CanBuild(Service track) => track.Built && track.Remaining == 0 && track.Grade < 4;

    internal static int NextLineGrade(Ledger source, int lineId)
    {
        var line = source.Fleet.Route(lineId);
        int lowest = 4;
        for (int i = 0; i < line.Path.Length - 1; i++)
        {
            var track = source.Lines[line.Edge(i)];
            if (CanBuild(track)) lowest = Math.Min(lowest, track.Grade);
        }
        return lowest == 4 ? 0 : lowest + 1;
    }

    // Every physical corridor advances at most one grade per project.
    // Shared track belongs to the network, not to each service using it.
    internal static Investment UpgradeLine(Ledger source, int day, int lineId, int targetGrade)
    {
        if (targetGrade < 2 || targetGrade > 4) throw Ledger.Invalid();
        var line = source.Fleet.Route(lineId);
        var tracks = new List<int>();
        for (int i = 0; i < line.Path.Length - 1; i++)
        {
            int id = line.Edge(i);
            var track = source.Lines[id];
            if (CanBuild(track) && track.Grade < targetGrade && !tracks.Contains(id)) tracks.Add(id);
        }
        if (tracks.Count == 0) return null;
        return new Investment(source, day, Tr("整线升级"), Fmt($"{line.Name} · {tracks.Count} 段各升一级"), 0,
            tracks: tracks.ToArray());
    }

    internal static List<Investment> RouteOptions(Ledger source, int day, int id)
    {
        var options = new List<Investment>();
        var edge = Network.Routes[id];
        var line = source.Lines[id];
        if (!line.Built)
        {
            if (source.FullStation(edge) < 0)
                options.Add(Construct(source, day, id));
            return options;
        }
        if (CanBuild(line))
        {
            int target = line.Grade + 1;
            options.Add(new Investment(source, day, Infrastructure.Tracks[target],
                Fmt($"{Infrastructure.Minutes(edge, target)} 分 · 自营 {Traffic.Slots(target)} 班"), 0, tracks: new[] { id }));
        }
        return options;
    }

    internal static List<Investment> StationOptions(Ledger source, int day, int id)
    {
        var options = new List<Investment>();
        int level = source.Levels[id];
        if (level == 0) return options;
        var mask = source.Equipment[id];
        if (source.CanUpgrade(id)) options.Add(Expand(source, day, id));
        foreach (var item in Infrastructure.Facilities) Offer(item);
        if (Specialty.At(id) is Specialty industry) Offer(industry.Upgrade);
        return options;

        void Offer(Improvement item)
        {
            bool remove = (mask & item.Kind) != 0;
            if (!remove && Infrastructure.Used(mask) >= Infrastructure.Slots(level)) return;
            options.Add(new Investment(source, day, remove ? Phrase(Tr("拆除"), item.Name) : item.Name,
                remove ? Tr("释放一槽，拆除不退款") : Fmt($"{item.Effect} · 维护 {item.Maintenance}/日"),
                remove ? 0 : item.Price, l => l.Equipment[id] ^= item.Kind) { StationFacility = item });
        }
    }
}
