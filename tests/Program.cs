using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Xml.Linq;
using DeepSpaceTransit;

internal static class Program
{
    private const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;

    public static void Main(string[] args)
    {
        string managed = Path.GetFullPath(args[0]);
        AssemblyLoadContext.Default.Resolving += (ctx, name) =>
        {
            string path = Path.Combine(managed, name.Name + ".dll");
            return File.Exists(path) ? ctx.LoadFromAssemblyPath(path) : null;
        };
        Verify(Path.GetFullPath(args[1]));
    }

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL " + name);
        Console.WriteLine("PASS " + name);
    }

    // Only the separate test process has synthetic singletons. Never call game save APIs.
    private static T Empty<T>() where T : class
    {
        var value = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
        typeof(T).GetField("instance", Static).SetValue(null, value);
        return value;
    }

    private static void Reset(int day, int cash)
    {
        Empty<StoreStation>().dayCounter = day;
        var store = Empty<PlayerStore>();
        store.playerCash = cash;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Verify(string package)
    {
        var manifest = XDocument.Load(Path.Combine(package, "manifest.xml")).Root;
        var id = manifest.Element("ID").Value;
        var dll = Path.Combine(package, manifest.Element("Assemblies").Element("Assembly").Value);
        var mod = typeof(ModEntry).Assembly;
        Check(id == "zeroz_deep_space_transit" && File.ReadAllBytes(dll).SequenceEqual(File.ReadAllBytes(mod.Location)) &&
              mod.GetName().Version.ToString(3) == manifest.Element("ModVersion").Value, "manifest, version and packaged assembly");
        var parsed = ModLoader.ParseManifestForTools(package, out var reason);
        Check(parsed != null && parsed.ID == id, "native manifest parser " + reason);
        var scan = ModScanner.Scan(new[] { dll }, System.IO.Directory.EnumerateFiles(Path.GetDirectoryName(typeof(PlayerStore).Assembly.Location), "*.dll").Select(Path.GetFileNameWithoutExtension), package, true);
        Console.WriteLine($"Game scan: methods={scan.MethodsScanned}, flags={scan.HardFlags.Count}, capabilities={string.Join(",",scan.Capabilities)}, error={scan.Error}");
        foreach (var f in scan.HardFlags) Console.WriteLine(f);
        Check(scan.MethodsScanned > 0 && scan.HardFlags.Count == 0 &&
              string.IsNullOrEmpty(scan.Error) && scan.Capabilities.Count == 0, "native mod scan");
        var entry = new ModEntry();
        entry.Init(parsed);
        entry.OnEnable();
        var fireSleep = typeof(ModHook).GetMethod("FireOnGoingSleepEarly", Static);
        void Sleep() => fireSleep.Invoke(null, null);
        string State() => ModHelper.GetModData(id, "company", null);
        int Cash() => PlayerStore.Instance.GetCash();
        Ledger Read() => Ledger.Load(StoreStation.GetDayCounter());
        void ExpectBlocked(Action action, string name)
        {
            int cash = Cash();
            string state = State();
            try { action(); }
            catch (Exception e) when (e is InvalidOperationException or OverflowException)
            {
                Check(Cash() == cash && State() == state, name);
                return;
            }
            throw new Exception("Expected failure " + name);
        }

        Check(Network.Stations.Length == 10 && Network.Routes.Length == 15 &&
              Network.Routes.All(r => r.A != r.B && r.A >= 0 && r.B >= 0 &&
                  r.A < 10 && r.B < 10 && r.Rate > 0 && r.Cost > 0) &&
              Network.Routes.Select(r => (Math.Min(r.A, r.B), Math.Max(r.A, r.B))).Distinct().Count() == 15,
              "ten stations, fifteen unique valid routes");
        Reset(4, 99);
        Sleep();
        Check(Cash() == 99 && State() == null, "opt-in only");
        ExpectBlocked(() => Ledger.Build(0), "insufficient funds");
        ModHelper.AddCredit(1, false);
        Ledger.Build(0);
        Ledger.Build(0);
        Traffic Today() => new Traffic(Read(), StoreStation.GetDayCounter());
        static bool Balanced(Traffic t) =>
            t.Demand == t.Requested.Sum() && t.Trips == t.Served.Sum() &&
            t.Served.Zip(t.Requested).All(p => p.First >= 0 && p.First <= p.Second) &&
            t.Lines.All(f => f.Riders <= f.Capacity && (f.Blocked == 0 || f.Riders == f.Capacity)) &&
            t.Stops.All(h => h.Used <= h.Capacity && (h.Blocked == 0 || h.Used == h.Capacity)) &&
            t.Lines.Sum(f => f.Riders) == t.Trips + t.Transfers &&
            t.Stops.Sum(h => h.Entries) == t.Trips && t.Stops.Sum(h => h.Exits) == t.Trips &&
            t.Stops.Sum(h => h.Transfers) == t.Transfers &&
            t.Missed == t.Lines.Sum(f => f.Blocked) + t.Stops.Sum(h => h.Blocked) &&
            t.Net == t.Lines.Sum(f => f.Net);
        static void Report(string name, Traffic t) =>
            Console.WriteLine($"{name}: demand={t.Demand}, served={t.Trips}, transfers={t.Transfers}, rerouted={t.Diverted}, missed={t.Missed}, revenue={t.Revenue}, cost={t.Expenses}, net={t.Net}");

        var single = Today();
        Report("01 weekday", single);
        Check(Cash() == 0 && State() == "3|1100000000|0,4,1,0,0,0,1,-1,0", "exact funds and duplicate construction");
        Check(Balanced(single) && single.Net > 0 && single.Transfers == 0 && single.Trips == single.Lines[0].Riders &&
              single.Revenue == (single.Trips * 16 + 50) / 100 && single.Expenses == 6, "direct passengers and actual receipts");
        var weekend = new Traffic(Read(), 6);
        Check(weekend.Requested[0] < single.Requested[0] && weekend.Requested[1] > single.Requested[1] &&
              weekend.Requested[2] > single.Requested[2] && single.Net != weekend.Net, "weekend travel mix and variable revenue");
        Sleep();
        Sleep();
        Check(Cash() == single.Net && Read().Lines[0].Count == 1 && Read().Lines[0].LastRiders == single.Trips,
              "day 4 settles forecast once");
        foreach (var field in new[] { typeof(PlayerStore).GetField("playerCash"),
                                       typeof(PlayerStore).GetField("modData"),
                                       typeof(StoreStation).GetField("dayCounter") })
            Check(field.GetCustomAttributesData().Any(a => a.AttributeType.Name == "ES3Serializable"),
                  "game saves " + field.Name);
        // Unity scene serialization requires the running engine. Exercise the three real
        // ES3 fields individually, with standalone ES3 defaults and no Unity Resources.
        var opts = new ES3Settings(false);
        typeof(ES3Settings).GetField("_defaults", Static).SetValue(null,opts);
        string dataFile = Path.Combine(AppContext.BaseDirectory, "mock-mod-data.es3");
        string cashFile = Path.Combine(AppContext.BaseDirectory, "mock-cash.es3");
        string stationFile = Path.Combine(AppContext.BaseDirectory, "mock-station.es3");
        void Save()
        {
            File.WriteAllBytes(dataFile, ES3.Serialize(PlayerStore.Instance.ModData(), opts));
            File.WriteAllBytes(cashFile, ES3.Serialize(Cash(), opts));
            File.WriteAllBytes(stationFile, ES3.Serialize(StoreStation.GetDayCounter(), opts));
        }
        void Restore()
        {
            Reset(0,0);
            PlayerStore.Instance.modData = ES3.Deserialize<System.Collections.Generic.Dictionary<string,string>>(File.ReadAllBytes(dataFile),opts);
            PlayerStore.Instance.playerCash = ES3.Deserialize<int>(File.ReadAllBytes(cashFile),opts);
            StoreStation.Instance.dayCounter = ES3.Deserialize<int>(File.ReadAllBytes(stationFile),opts);
        }
        string day4 = State();
        Save();
        Reset(1, 200);
        Sleep();
        Check(Cash() == 200 && State() == null && Today().Demand == 0, "fresh slot B isolated");
        Restore();
        Sleep();
        Check(Cash() == single.Net && State() == day4 && StoreStation.GetDayCounter() == 4, "slot A ES3 round trip, no replay");
        StoreStation.Instance.dayCounter = 5;
        Sleep();
        Check(Cash() == 2 * single.Net && Read().Lines[0].Count == 2, "next operating day");
        StoreStation.Instance.dayCounter = 6;
        Ledger.SetRunning(0, false);
        Sleep();
        Save();
        Restore();
        Check(Cash() == 2 * single.Net && !Read().Lines[0].Running && Today().Expenses == 0, "ES3 paused, no costs or demand");
        StoreStation.Instance.dayCounter = 10;
        Ledger.SetRunning(0, true);
        Sleep();
        Check(Cash() == 3 * single.Net && Read().Lines[0].Earnings == Cash(), "resume without fee or backfill");

        Reset(2, 455);
        ModHelper.SetModData(id, "company", "1|1|1|1|1");
        Ledger.Build(0);
        Check(Read().Lines[0].Earnings == 10 && State() == "1|1|1|1|1" && Cash() == 455,
              "v0.1 test slot read and duplicate build do not rewrite or charge");
        ExpectBlocked(() => Ledger.Build(1), "full terminal blocks construction before charging");
        Ledger.Upgrade(0, 1);
        Ledger.Upgrade(0, 1);
        Check(Cash() == 395 && State() == "3|2100000000|0,1,1,1,1,10,1,-1,0", "migration and stale upgrade confirmation");
        var quote = new Traffic(Read(), 2, 1);
        Check(!Read().Lines[1].Built && Read().Levels[2] == 0 && Cash() == 395, "preview cannot change ledger");
        Ledger.Build(1);
        var pair = Today();
        Report("01+02 weekday", pair);
        Check(Balanced(pair) && pair.Transfers > 0 && pair.Stops[0].Transfers == pair.Transfers &&
              pair.Trips == quote.Trips && pair.Net == quote.Net, "shared interchange and build quote");
        Check(pair.Missed > 0 && pair.Lines[1].Blocked > 0, "crowding attributed to saturated leg");
        Sleep();
        Sleep();
        Check(Cash() == 235 + pair.Net && Read().Lines.Sum(l => l.Earnings) == 10 + pair.Net,
              "two routes settle once, history preserved");
        Ledger.SetRunning(0, false);
        Ledger.Build(4);
        ExpectBlocked(() => Ledger.SetRunning(0, true), "occupied slot blocks resume");
        Sleep();
        Check(Cash() == 155 + pair.Net && Read().Lines[4].Count == 0, "network cannot resell the same passengers after changes");
        Ledger.SetRunning(4, false);
        Ledger.SetRunning(0, true);
        Ledger.SetFrequency(1, 2);
        ExpectBlocked(() => Ledger.SetFrequency(1, -1), "invalid frequency blocked");
        string mixed = State();
        Save();
        Restore();
        Sleep();
        Check(Cash() == 155 + pair.Net && State() == mixed && Read().Levels[0] == 2 && !Read().Lines[4].Running &&
              Read().Lines[1].Frequency == 2, "ES3 preserves frequency, levels, mixed operations and settlement");
        Ledger.Upgrade(0, 2);
        Ledger.Upgrade(0, 3);
        Check(Cash() == 15 + pair.Net && Read().Levels[0] == 3, "maximum level and cost");
        ExpectBlocked(() => Ledger.Upgrade(1, 1), "insufficient upgrade funds");
        StoreStation.Instance.dayCounter++;
        PlayerStore.Instance.playerCash = int.MaxValue;
        ExpectBlocked(() => Ledger.Settle(), "aggregate overflow has no partial payment");

        Reset(7, 100);
        ModHelper.SetModData(id, "company", "1|1|0|7|3");
        Sleep();
        Check(State() == "1|1|0|7|3" && Cash() == 100, "paused legacy slot remains untouched");
        Ledger.SetRunning(0, true);
        Sleep();
        Check(State() == "3|1100000000|0,1,1,7,3,30,1,-1,0" && Cash() == 100, "legacy resume preserves paid day and earnings");

        Reset(4, 259);
        const string old = "2|2110000000|0,1,1,3,3,30|1,3,1,3,1,14";
        ModHelper.SetModData(id, "company", old);
        Check(Today().Net == pair.Net && State() == old && Cash() == 259, "v0.2 test slot previews without rewrite");
        Ledger.SetFrequency(1, 0);
        var low = Today();
        Ledger.SetFrequency(1, 2);
        var high = Today();
        Report("01+02 extra departures", high);
        Check(high.Lines[1].Cost > low.Lines[1].Cost && high.Lines[1].Riders > low.Lines[1].Riders &&
              high.Lines[1].Minutes < low.Lines[1].Minutes && high.Demand > low.Demand, "headway affects demand, seats and cost");
        Check(Balanced(high) && high.Stops.Any(h => h.Blocked > 0), "terminal throughput limits shared passenger flow");
        Ledger.Upgrade(2, 1);
        var expanded = Today();
        Report("01+02 expanded terminal", expanded);
        Check(expanded.Trips > high.Trips && Balanced(expanded), "terminal expansion releases passenger capacity");
        Sleep();
        Save();
        Restore();
        Sleep();
        Check(Cash() == 199 + expanded.Net && Read().Lines.Sum(l => l.Earnings) == 44 + expanded.Net &&
              Read().Lines[1].LastNet == expanded.Lines[1].Net, "v0.2 migration, variable settlement, reload and replay");
        Ledger.SetRunning(1, false);
        Check(Today().Transfers == 0 && Today().Trips == single.Trips && Today().Lines[1].Riders == 0, "no phantom transfers after suspension");

        Reset(5, 500);
        Ledger.Build(14);
        var loss = Today();
        Report("15 alone", loss);
        Sleep();
        Check(loss.Net < 0 && Cash() == 410 && Read().Lines[14].Count == 0, "loss-making network cancels without debiting shop");
        Ledger.Build(2);
        var offset = Today();
        Sleep();
        Check(offset.Net > 0 && Read().Lines[14].Earnings < 0 && Cash() == 170 + offset.Net,
              "other lines can subsidize a loss and persist negative earnings");

        Reset(1, 200);
        Ledger.Build(4);
        var even = Today();
        Report("05 weekday", even);
        Sleep();
        Sleep();
        Check(even.Net == 0 && Cash() == 120 && Read().Lines[4].Count == 1, "break-even line still records passengers and paid day");

        Reset(12, 5000);
        for (int i = 0; i < Network.Routes.Length; i++)
        {
            var edge = Network.Routes[i];
            foreach (int end in new[] { edge.A, edge.B })
                while (Read().CanUpgrade(end)) Ledger.Upgrade(end, Read().Levels[end]);
            Ledger.Build(i);
        }
        int before = Cash();
        var all = Today();
        Report("Full network", all);
        Sleep();
        Sleep();
        Check(Balanced(all) && Cash() == before + all.Net && Read().Lines.All(l => l.Count == 1),
              "all fifteen routes settle together once");
        var sample = Read();
        var random = new Random(20261214);
        int diverted = 0;
        for (int i = 0; i < 1000; i++)
        {
            foreach (var line in sample.Lines)
            {
                line.Running = random.Next(3) != 0;
                line.Frequency = random.Next(3);
            }
            var result = new Traffic(sample, i + 1);
            if (!Balanced(result)) throw new Exception("Broken passenger accounting at sample " + i);
            diverted += result.Diverted;
        }
        Check(diverted > 0, "1000 network samples conserve trips, transfers and bottlenecks with rerouting");
        Console.WriteLine($"Diverted journeys across samples: {diverted}");
        entry.OnDisable();
        StoreStation.Instance.dayCounter++;
        before = Cash();
        Sleep();
        Check(Cash() == before, "unsubscribed sleep hook");
        Reset(13, 400);
        foreach (string record in new[] { "garbage", "4|1|1|4|4", "3|1100000000|0,1,1,1,1,10,3,-1,0",
            "3|1100000000|0,1,1,1,1,10,1,177,10", "3|1100000000|0,1,1,1,1,10,1,0,10", "3|1100000000|0,1,1,1,1,-99,1,0,-6", "1|1|1|9|10", "1|1|1|14|1",
            "2|1100000000|0,1,1,1,1,10|0,1,1,1,1,10", "2|1100000000|15,1,1,0,0,0",
            "2|1000000000|0,1,1,0,0,0", "2|1100000000|0,1,1,1,1,11",
            "2|1110000000|0,1,1,0,0,0|1,1,1,0,0,0" })
        {
            ModHelper.SetModData(id, "company", record);
            ExpectBlocked(() => Ledger.Build(0), "reject build on invalid record " + record);
            ExpectBlocked(() => Ledger.Settle(), "preserve invalid record on sleep");
        }
    }
}
