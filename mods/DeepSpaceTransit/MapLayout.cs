using System;

namespace DeepSpaceTransit;

// Atlas order, with the nebula drawn from the original specialty sheet.
internal enum Celestial
{
    BlackHole, Pulsar, Remnant, Binary, Dyson, Ring, Shipyard, Telescope,
    Ocean, RingedPlanet, Ice, CityWorld, MoltenOre, Crystal, Glacier, Moon, Nebula
}

internal readonly struct Landmark
{
    internal readonly Celestial Symbol;
    internal readonly int X, Y, Size;
    internal Landmark(Celestial symbol, int x, int y, int size)
    {
        Symbol = symbol;
        X = x;
        Y = y;
        Size = size;
    }

    internal string Name => Tr(Symbol switch
    {
        Celestial.BlackHole => "黑洞",
        Celestial.Pulsar => "中子星",
        Celestial.Remnant => "超新星遗迹",
        Celestial.Binary => "引力双星",
        Celestial.Dyson => "戴森环",
        Celestial.Ring => "古环遗迹",
        Celestial.Shipyard => "轨道船坞",
        Celestial.Telescope => "轨道望远镜",
        Celestial.Ocean => "海洋行星",
        Celestial.RingedPlanet => "金环行星",
        Celestial.Ice => "冰裂行星",
        Celestial.CityWorld => "夜城行星",
        Celestial.MoltenOre => "熔金矿带",
        Celestial.Crystal => "赤晶矿带",
        Celestial.Glacier => "冰晶矿带",
        Celestial.Moon => "碎岩卫星",
        Celestial.Nebula => "流光星云",
        _ => throw new ArgumentOutOfRangeException()
    });
}

internal static class MapLayout
{
    private const int UnitsPerMinute = 26;
    private const int PaddingX = 120, PaddingY = 90;
    internal static readonly (int x, int y)[] Stations;
    internal static readonly int Width, Height;
    internal static readonly Landmark[] Landmarks = new Landmark[Network.Stations.Length];

    static MapLayout()
    {
        Stations = new (int x, int y)[Network.Stations.Length];

        // Fit the closed inner ring and its links to the standard voyage times
        // while keeping their geographic directions and room for the markers.
        // Coordinates stay even so every midpoint lands exactly on a UI pixel.
        (int x, int y)[] core =
        {
            (-424, -18), (-206, 168), (-140, 10), (196, -18), (-208, -136),
            (78, -220), (424, -282), (62, 254), (384, 248), (502, 4)
        };
        core.CopyTo(Stations, 0);

        // Each outer corridor adds a new station. Keep its original bearing
        // and use the standard voyage time to determine its length.
        foreach (var route in Network.Routes)
        {
            if (route.B < core.Length) continue;
            var a = Network.Stations[route.A];
            var b = Network.Stations[route.B];
            int dx = b.X - a.X, dy = b.Y - a.Y;
            double scale = UnitsPerMinute * route.Minutes / Math.Sqrt(dx * dx + dy * dy);
            var start = Stations[route.A];
            Stations[route.B] = (start.x + RoundEven(dx * scale), start.y + RoundEven(dy * scale));
        }

        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        foreach (var (x, y) in Stations)
        {
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x);
            bottom = Math.Max(bottom, y);
        }
        Width = right - left + 2 * PaddingX;
        Height = bottom - top + 2 * PaddingY;
        for (int i = 0; i < Stations.Length; i++)
            Stations[i] = (Stations[i].x - left + PaddingX, Stations[i].y - top + PaddingY);

        // Offsets are relative to the owning platform. The same scene identifies
        // a location in the world and in its station card, in every language.
        void Place(int stop, Celestial symbol, int dx, int dy, int size)
        {
            var p = Stations[stop];
            Landmarks[stop] = new Landmark(symbol, p.x + dx, p.y + dy, size);
        }
        Place(0, Celestial.CityWorld, -188, 38, 232);  // 新希望
        Place(3, Celestial.RingedPlanet, -37, 115, 114);  // 银河港
        Place(5, Celestial.Binary, -178, -126, 182);  // 镜湖
        Place(6, Celestial.Nebula, 169, -65, 200);  // 极光
        Place(7, Celestial.Crystal, 36, 119, 96);  // 赤岩
        Place(8, Celestial.Shipyard, 140, -42, 105);  // 远帆
        Place(12, Celestial.Moon, -97, 137, 128);  // 云岬
        Place(14, Celestial.Ring, -70, 139, 154);  // 白榆
        Place(19, Celestial.Ocean, -21, 141, 158);  // 天池
        Place(21, Celestial.Pulsar, 211, 32, 270);  // 望塔
        Place(22, Celestial.Ice, -180, -42, 216);  // 冰河
        Place(24, Celestial.BlackHole, 237, 3, 316);  // 苍穹
        Place(27, Celestial.Telescope, -182, 9, 184);  // 霜原
        Place(29, Celestial.Dyson, 230, 110, 308);  // 极点
        Place(31, Celestial.Ice, -133, -152, 127);  // 星砂
        Place(34, Celestial.CityWorld, -142, -154, 140);  // 海门
        Place(35, Celestial.Shipyard, -79, 140, 157);  // 晴川
        Place(39, Celestial.RingedPlanet, -170, -130, 181);  // 日出
        Place(41, Celestial.Ring, 156, -61, 166);  // 云港
        Place(45, Celestial.Ocean, -173, 78, 202);  // 珊瑚
        Place(46, Celestial.Remnant, 213, -82, 270);  // 灯塔
        Place(49, Celestial.Nebula, 165, -96, 188);  // 海角
        Place(51, Celestial.MoltenOre, 142, 59, 107);  // 铸星
        Place(52, Celestial.Crystal, -156, -49, 126);  // 铜川
        Place(54, Celestial.MoltenOre, 154, 62, 138);  // 熔谷
        Place(57, Celestial.Crystal, 164, 53, 120);  // 灰山
        Place(63, Celestial.Ring, -192, -100, 220);  // 月台
        Place(68, Celestial.Nebula, -172, 75, 186);  // 落霞
        Place(69, Celestial.Glacier, 29, -165, 119);  // 新矿
    }

    // Track through the platform at 80% of the sprite. Only the visible
    // roof and the caption below the platform participate in hit testing.
    internal const int HalfTarget = 60, BelowTrack = 46;
    // The tallest tower must also clear the two northern route markers.
    internal static int SceneSize(int slot) => slot >= Specialty.FirstSprite ? 96 : slot == 8 ? 120 : 144;
    private static readonly int[] Roof = { 36, 42, 67, 39, 42, 56, 41, 74, 92 };
    internal static int AboveTrack(int slot) => slot < Specialty.FirstSprite ? Roof[slot] :
        ((slot - Specialty.FirstSprite) % 3) switch { 0 => 40, 1 => 54, _ => 74 };

    private static int RoundEven(double value) => 2 * (int)Math.Round(value / 2);

    internal static (int x, int y) Midpoint(Route route)
    {
        var a = Stations[route.A];
        var b = Stations[route.B];
        return ((a.x + b.x) / 2, (a.y + b.y) / 2);
    }
}
