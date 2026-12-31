namespace DeepSpaceTransit;

internal sealed class Station
{
    private readonly string name, label;
    internal readonly string IndustryKey;
    internal string Short => Tr(label);
    internal string Name => !Words.Chinese && name == label + "站" ? StopName : Tr(name);
    internal string StopName => Words.UsesStationSuffix ? Short + Tr("站") : Short;
    internal string Industry => Tr(IndustryKey);
    internal bool Hub => Zone == "内环" || Zone == "副中心";
    internal readonly string Zone;
    internal readonly int X, Y, Population, Jobs, Prosperity, LandPrice;

    internal Station(string name, string label, string industry, int x, int y,
                     int population, int jobs, int prosperity, int landPrice, string zone = "内环")
    {
        Zone = zone;
        this.name = name;
        this.label = label;
        IndustryKey = industry;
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
    internal static readonly Station[] Stations;
    internal static readonly Route[] Routes;
    internal static readonly int[] LegacyPopulation = { 18500, 8100, 32000, 15800, 6200, 5400, 3600, 4700, 7300, 2100 };
    internal static readonly int[] LegacyJobs = { 3200, 14800, 28700, 24500, 4800, 7900, 6200, 8300, 9900, 1800 };

    static Network()
    {
        var stations = new System.Collections.Generic.List<Station>
        {
            new("新希望居住站", "新希望", "住宅社区", 1530, 1300, 18500, 13200, 55, 62),
            new("天狼星工业站", "天狼星", "精密制造", 1530, 1430, 16700, 14800, 60, 85),
            new("中央空间站", "中央", "交通枢纽", 1700, 1300, 18500, 15500, 66, 210),
            new("银河商业港", "银河港", "贸易金融", 1870, 1300, 17600, 15200, 65, 185),
            new("绿穗农业站", "绿穗", "水培农业", 1530, 1170, 16600, 13200, 54, 35),
            new("镜湖科研站", "镜湖", "材料研究", 1700, 1170, 17100, 14100, 59, 105),
            new("极光度假站", "极光", "观光酒店", 1870, 1170, 17000, 13400, 61, 128),
            new("赤岩采矿站", "赤岩", "矿产开采", 1700, 1430, 16800, 14200, 56, 44),
            new("远帆造船港", "远帆", "船舶维修", 1870, 1430, 17400, 14500, 58, 78),
            new("晨星边境站", "晨星", "边境补给", 2040, 1300, 16500, 13100, 55, 24)
        };
        var routes = new System.Collections.Generic.List<Route>(Core);
        // Each point is relative to its predecessor. Branch roots are persistent IDs.
        void Extend(int root, int dx, int dy, string names, int junction = -1, bool branch = false)
        {
            int start = stations.Count;
            foreach (string name in names.Split(' '))
            {
                int id = stations.Count, step = id - start + 1;
                var prev = stations[root];
                bool hub = step == junction;
                bool near = !branch && step <= 3;
                string zone = hub ? "副中心" : near ? "近郊" : "远郊";
                stations.Add(new Station(name + "站", name, hub ? "换乘商圈" : "住宅社区",
                    prev.X + dx + (id % 3 - 1) * 8,
                    prev.Y + dy + (id % 3 - 1) * 18,
                    16600 + id % 7 * 260, 13000 + id % 5 * 300, hub ? 60 : 54,
                    hub ? 86 : near ? 55 : 34, zone));
                routes.Add(new Route(root, id, 110, 18, 7));
                root = id;
            }
        }
        Extend(4, -140, -68, "青田 星垄 云岬 芦原 白榆 风谷 穗丘 高原 雾岭 天池", 5);
        Extend(5, 34, -100, "北桥 望塔 冰河 寒枫 苍穹 雪松 北冕 霜原 深蓝 极点");
        Extend(9, 145, -16, "朝日 星砂 东浦 流光 海门 晴川 远洲 蓝湾 月屿 日出", 6);
        Extend(8, 104, 98, "船坞 云港 南帆 银滩 潮汐 珊瑚 灯塔 深湾 长岛 海角");
        Extend(1, -92, 97, "西炉 铸星 铜川 桥南 熔谷 星野 石林 灰山 岩泉 暮光", 5);
        Extend(14, -12, -110, "松风 竹溪 云海 月台", branch: true);
        Extend(35, 75, 103, "白沙 椰林 星湾 南礁 落霞", branch: true);
        Extend(54, -156, -6, "新矿 红杉 西陲", branch: true);
        Stations = stations.ToArray();
        Routes = routes.ToArray();
    }

    private static readonly Route[] Core =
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
        1 => 60, 2 => 140, 3 => 1600, 4 => 18000, _ => throw Ledger.Invalid()
    };

    internal static int Degree(int station)
    {
        int count = 0;
        foreach (Route route in Routes)
            if (route.Other(station) >= 0) count++;
        return count;
    }
}
