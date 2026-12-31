using System;

namespace DeepSpaceTransit;

[Flags]
internal enum Facility { Gates = 1, Transfer = 2, Shops = 4, Feeder = 8, Lounge = 16, Bus = 32, Special = 64 }

internal sealed class Improvement
{
    internal readonly Facility Kind;
    private readonly string name, effect;
    internal string Name => Tr(name);
    internal string Effect => Tr(effect);
    internal readonly int Price, Maintenance;

    internal Improvement(Facility kind, string name, string effect, int price, int maintenance)
    {
        Kind = kind;
        this.name = name;
        this.effect = effect;
        Price = price;
        Maintenance = maintenance;
    }
}

internal static class Infrastructure
{
    internal static readonly Words.Names Tracks = new(new[] { "", "单轨", "双轨", "四轨", "高速跃迁" });
    internal static readonly Words.Names Terminals = new(new[] { "", "简易停靠站", "标准航站楼", "综合交通站", "星际交通枢纽", "巨型中央航站" });
    internal static readonly Words.Names Fares = new(new[] { "惠民", "优惠", "标准", "高价", "溢价" });
    internal static readonly int[] Percent = { 70, 85, 100, 120, 150 };
    internal static readonly Improvement[] Facilities =
    {
        new(Facility.Gates, "自动检票系统", "吞吐 +30%", 90, 1),
        new(Facility.Transfer, "快速换乘通道", "换乘 9→3，接续 2→0", 140, 2),
        new(Facility.Shops, "站内商业街", "按客流计，日收上限 20", 210, 3),
        new(Facility.Feeder, "交通接驳中心", "住宅办公招租 +15", 110, 1),
        new(Facility.Lounge, "观景大厅", "旅游吸引力 +1", 160, 2),
        new(Facility.Bus, "站前接驳巴士", "本站出发需求 +15%，不占航道班次", 120, 1)
    };

    // The concourse has finite frontage even when the gates can serve thousands.
    internal static int ShopRevenue(int riders) => Math.Min(20, Math.Min(250, riders) / 25 + Math.Max(0, riders - 250) / 75);

    internal static int Slots(int level) => (level + 1) / 2;
    internal static int Used(Facility mask)
    {
        int count = (mask & Facility.Special) != 0 ? 1 : 0;
        foreach (var item in Facilities)
            if ((mask & item.Kind) != 0) count++;
        return count;
    }

    internal static int Price(Route edge, int grade) => grade switch
    {
        1 => edge.Cost * 3 / 2, 2 => edge.Cost * 12, 3 => edge.Cost * 90, _ => throw Ledger.Invalid()
    };
    internal static int Nights(int grade) => grade switch { 1 => 1, 2 => 2, 3 => 4, _ => 0 };
    internal static int Capacity(int level, Facility mask) =>
        Traffic.Throughput(level) * ((mask & Facility.Gates) != 0 ? 130 : 100) / 100;
    internal static int Rate(Route edge, int fare) => (edge.Rate * Percent[fare] + 50) / 100;
    internal static int Minutes(Route edge, int grade) =>
        (edge.Minutes * (grade switch { 2 => 90, 3 => 80, 4 => 50, _ => 100 }) + 50) / 100;

    // Infrastructure at replacement cost including works paid for but still in progress.
    internal static int Value(Ledger ledger)
    {
        int value = 0;
        for (int i = 0; i < ledger.Lines.Length; i++)
        {
            var line = ledger.Lines[i];
            if (!line.Built) continue;
            var edge = Network.Routes[i];
            value += edge.Cost;
            for (int g = 1; g < line.Grade; g++) value += Price(edge, g);
            if (line.Remaining > 0) value += Price(edge, line.Grade);
        }
        for (int i = 0; i < ledger.Levels.Length; i++)
        {
            for (int level = 1; level < ledger.Levels[i]; level++) value += Network.UpgradeCost(level);
            if ((ledger.Equipment[i] & Facility.Special) != 0) value += Specialty.At(i).Upgrade.Price;
            foreach (var item in Facilities)
                if ((ledger.Equipment[i] & item.Kind) != 0) value += item.Price;
        }
        for (int i = 0; i < ledger.Land.Plots.Length; i++)
        {
            var plot = ledger.Land.Plots[i];
            if (plot.Owned) value += ledger.Land.Value(i) + (plot.Remaining > 0 ? plot.Project.Cost : 0);
        }
        foreach (var ship in ledger.Fleet.Ships) value += ship.Spec.Price;
        return value;
    }
}
