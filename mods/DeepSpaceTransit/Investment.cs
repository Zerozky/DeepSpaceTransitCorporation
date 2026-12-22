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
    private readonly Action<Ledger> change;
    private readonly int construction;

    private Investment(Ledger source, int day, string name, string detail, int cost,
                       Action<Ledger> action, int track = -1)
    {
        Source = source;
        Day = day;
        Name = name;
        Detail = detail;
        Cost = cost;
        change = action;
        construction = track;
        Nights = track < 0 ? 0 : Infrastructure.Nights(source.Lines[track].Grade);
        var copy = source.CopyForPlan();
        Apply(copy, true);
        Result = new Traffic(copy, day);
        if (track >= 0)
        {
            var flow = Result.Lines[track];
            Detail = flow.Capacity == 0 ? detail + " · 停运" :
                $"{detail} · 排班 {flow.Capacity} 座 · 航段 {flow.Cost}/日";
        }
        copy.Land.AdvanceProperties(Result, day);
        TomorrowRent = copy.Land.Rent;
    }

    internal void Apply(Ledger ledger, bool completed)
    {
        change(ledger);
        if (construction >= 0 && completed)
        {
            var line = ledger.Lines[construction];
            line.Grade++;
            line.Remaining = 0;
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
            if (option.Cost > cash || option.Result.Payout <= baseline.Payout || !option.Result.Dispatch) continue;
            if (best == null || option.Result.Payout > best.Result.Payout ||
                (option.Result.Payout == best.Result.Payout && option.Cost < best.Cost)) best = option;
        }
        return best;
    }

    internal static Investment Construct(Ledger source, int day, int id)
    {
        if (source.Lines[id].Built) throw Ledger.Invalid();
        return new Investment(source, day, "建设航线", "含缺少的简易站，常规班次", Network.Routes[id].Cost,
            l => l.OpenLine(id, day));
    }

    internal static Investment Expand(Ledger source, int day, int id)
    {
        if (!source.CanUpgrade(id)) throw Ledger.Invalid();
        int level = source.Levels[id];
        var mask = source.Equipment[id];
        string detail = $"{Network.Capacity(level + 1)} 席 · 吞吐 {Infrastructure.Capacity(level + 1, mask)} · 设施 {Infrastructure.Slots(level + 1)} 槽";
        return new Investment(source, day, Infrastructure.Terminals[level + 1], detail,
            Network.UpgradeCost(level), l => l.Levels[id]++);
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
        if (line.Remaining == 0 && line.Grade < 4)
        {
            int target = line.Grade + 1;
            options.Add(new Investment(source, day, Infrastructure.Tracks[target],
                $"{Infrastructure.Minutes(edge, target)} 分 · 自营 {Traffic.Slots(target)} 班",
                Infrastructure.Price(edge, line.Grade), l => l.Lines[id].Remaining = Infrastructure.Nights(line.Grade), id));
        }
        for (int i = 0; i < Infrastructure.Fares.Length; i++)
        {
            int fare = i;
            if (fare == line.Fare) continue;
            options.Add(new Investment(source, day, $"{Infrastructure.Fares[fare]}票  {Infrastructure.Percent[fare]}%",
                $"每百人 {Infrastructure.Rate(edge, fare)} 点 · 只调整本线", 0, l => l.Lines[id].Fare = fare));
        }
        return options;
    }

    internal static List<Investment> StationOptions(Ledger source, int day, int id)
    {
        var options = new List<Investment>();
        int level = source.Levels[id];
        if (level == 0) return options;
        var mask = source.Equipment[id];
        if (source.CanUpgrade(id))
        {
            var expansion = Expand(source, day, id);
            options.Add(expansion);
            for (int i = 0; i < source.Lines.Length; i++)
            {
                int route = i;
                var line = source.Lines[i];
                if (!line.Running || line.Frequency == 2 || Network.Routes[i].Other(id) < 0) continue;
                options.Add(new Investment(source, day, $"扩站 + {i + 1:00} 加班", expansion.Detail, expansion.Cost,
                    l => { l.Levels[id]++; l.Lines[route].Frequency = 2; }));
            }
        }
        foreach (var item in Infrastructure.Facilities)
        {
            bool remove = (mask & item.Kind) != 0;
            if (!remove && Infrastructure.Used(mask) >= Infrastructure.Slots(level)) continue;
            options.Add(new Investment(source, day, (remove ? "拆除" : "") + item.Name,
                remove ? "释放一槽，拆除不退款" : $"{item.Effect} · 维护 {item.Maintenance}/日",
                remove ? 0 : item.Price, l => l.Equipment[id] ^= item.Kind));
        }
        return options;
    }
}
