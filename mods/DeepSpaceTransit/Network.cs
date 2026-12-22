namespace DeepSpaceTransit;

internal sealed class Station
{
    internal readonly string Name, Short, Industry;
    internal readonly int X, Y, Population, Jobs, Prosperity, LandPrice;

    internal Station(string name, string label, string industry, int x, int y,
                     int population, int jobs, int prosperity, int landPrice)
    {
        Name = name;
        Short = label;
        Industry = industry;
        X = x;
        Y = y;
        Population = population;
        Jobs = jobs;
        Prosperity = prosperity;
        LandPrice = landPrice;
    }
}

internal sealed class Route
{
    internal readonly int A, B, Cost, Rate, Expenses;
    internal int LegacyNet => Rate - Expenses;
    internal int Minutes => 7 + Expenses / 2;
    internal string Name => Network.Stations[A].Short + " — " + Network.Stations[B].Short;

    internal Route(int a, int b, int cost, int rate, int expenses)
    {
        A = a;
        B = b;
        Cost = cost;
        Rate = rate;
        Expenses = expenses;
    }

    internal int Other(int station) => station == A ? B : station == B ? A : -1;
}

internal static class Network
{
    // Array positions are persistent save IDs. Append only, never reorder.
    internal static readonly Station[] Stations =
    {
        new("新希望居住站", "新希望", "住宅社区", 72, 188, 18500, 3200, 48, 62),
        new("天狼星工业站", "天狼星", "精密制造", 72, 308, 8100, 14800, 64, 85),
        new("中央空间站", "中央", "交通枢纽", 252, 188, 32000, 28700, 92, 210),
        new("银河商业港", "银河港", "贸易金融", 432, 188, 15800, 24500, 88, 185),
        new("绿穗农业站", "绿穗", "水培农业", 72, 68, 6200, 4800, 34, 35),
        new("镜湖科研站", "镜湖", "材料研究", 252, 68, 5400, 7900, 68, 105),
        new("极光度假站", "极光", "观光酒店", 432, 68, 3600, 6200, 70, 128),
        new("赤岩采矿站", "赤岩", "矿产开采", 252, 308, 4700, 8300, 41, 44),
        new("远帆造船港", "远帆", "船舶维修", 432, 308, 7300, 9900, 56, 78),
        new("晨星边境站", "晨星", "边境补给", 572, 188, 2100, 1800, 22, 24)
    };

    internal static readonly Route[] Routes =
    {
        new(0, 1, 100, 16, 6), // v0.1 trial line
        new(0, 2, 160, 24, 10),
        new(2, 3, 240, 36, 15),
        new(3, 9, 150, 21, 10),
        new(4, 0, 80, 12, 5),
        new(4, 5, 120, 18, 9),
        new(5, 6, 170, 26, 13),
        new(5, 2, 190, 29, 12),
        new(6, 3, 210, 32, 14),
        new(6, 9, 130, 19, 9),
        new(1, 7, 110, 17, 7),
        new(7, 8, 140, 22, 10),
        new(7, 2, 180, 26, 11),
        new(8, 3, 200, 30, 13),
        new(8, 9, 90, 14, 7)
    };

    internal static int Capacity(int level) => level switch { 0 => 0, 1 => 1, 2 => 2, _ => 4 };
    internal static int UpgradeCost(int level) => level switch
    {
        1 => 60, 2 => 140, 3 => 2400, 4 => 96000, _ => throw Ledger.Invalid()
    };

    internal static int Degree(int station)
    {
        int count = 0;
        foreach (Route route in Routes)
            if (route.Other(station) >= 0) count++;
        return count;
    }
}
