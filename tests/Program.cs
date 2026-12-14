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
                  r.A < 10 && r.B < 10 && r.Net > 0 && r.Cost > 0) &&
              Network.Routes.Select(r => (Math.Min(r.A, r.B), Math.Max(r.A, r.B))).Distinct().Count() == 15,
              "ten stations, fifteen unique valid routes");
        Reset(4, 99);
        Sleep();
        Check(Cash() == 99 && State() == null, "opt-in only");
        ExpectBlocked(() => Ledger.Build(0), "insufficient funds");
        ModHelper.AddCredit(1, false);
        Ledger.Build(0);
        Ledger.Build(0);
        Check(Cash() == 0 && State() == "2|1100000000|0,4,1,0,0,0", "exact funds and duplicate construction");
        Sleep();
        Sleep();
        Check(Cash() == 10 && State() == "2|1100000000|0,4,1,4,1,10", "day 4 pays once");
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
        Save();
        Reset(1, 200);
        Sleep();
        Check(Cash() == 200 && State() == null, "fresh slot B isolated");
        Restore();
        Sleep();
        Check(Cash() == 10 && State() == "2|1100000000|0,4,1,4,1,10" && StoreStation.GetDayCounter() == 4,
              "slot A ES3 cash, day and mod data round trip, no replay");
        StoreStation.Instance.dayCounter = 5;
        Sleep();
        Check(Cash() == 20 && Read().Lines[0].Count == 2, "next operating day");
        StoreStation.Instance.dayCounter = 6;
        Ledger.SetRunning(0, false);
        Sleep();
        Save();
        Restore();
        Check(Cash() == 20 && !Read().Lines[0].Running && StoreStation.GetDayCounter() == 6, "ES3 paused state");
        StoreStation.Instance.dayCounter = 10;
        Ledger.SetRunning(0, true);
        Sleep();
        Check(Cash() == 30 && Read().Lines[0].Earnings == 30, "resume without fee or backfill");

        Reset(2, 455);
        ModHelper.SetModData(id, "company", "1|1|1|1|1");
        Ledger.Build(0);
        Check(Read().Lines[0].Earnings == 10 && State() == "1|1|1|1|1" && Cash() == 455,
              "v0.1 test slot read and duplicate build do not rewrite or charge");
        ExpectBlocked(() => Ledger.Build(1), "full terminal blocks construction before charging");
        Ledger.Upgrade(0, 1);
        Ledger.Upgrade(0, 1);
        Check(Cash() == 395 && State() == "2|2100000000|0,1,1,1,1,10", "migration and stale upgrade confirmation");
        Ledger.Build(1);
        Sleep();
        Sleep();
        Check(Cash() == 259 && State() == "2|2110000000|0,1,1,2,2,20|1,2,1,2,1,14", "two routes settle together once");
        Ledger.SetRunning(0, false);
        Ledger.Build(4);
        ExpectBlocked(() => Ledger.SetRunning(0, true), "occupied slot blocks resume");
        Sleep();
        Check(Cash() == 186 && Read().Lines[4].Earnings == 7 && Read().Lines[1].Earnings == 14,
              "new route pays without replaying already settled routes");
        Ledger.SetRunning(4, false);
        Ledger.SetRunning(0, true);
        string mixed = State();
        Save();
        Restore();
        Sleep();
        Check(Cash() == 186 && State() == mixed && Read().Levels[0] == 2 && !Read().Lines[4].Running,
              "ES3 preserves levels, mixed operations and per-route settlement");
        Ledger.Upgrade(0, 2);
        Ledger.Upgrade(0, 3);
        Check(Cash() == 46 && Read().Levels[0] == 3, "maximum level and cost");
        ExpectBlocked(() => Ledger.Upgrade(1, 1), "insufficient upgrade funds");
        StoreStation.Instance.dayCounter++;
        PlayerStore.Instance.playerCash = int.MaxValue - 15;
        ExpectBlocked(() => Ledger.Settle(), "aggregate overflow has no partial payment");

        Reset(7, 100);
        ModHelper.SetModData(id, "company", "1|1|0|7|3");
        Sleep();
        Check(State() == "1|1|0|7|3" && Cash() == 100, "paused legacy slot remains untouched");
        Ledger.SetRunning(0, true);
        Sleep();
        Check(State() == "2|1100000000|0,1,1,7,3,30" && Cash() == 100, "legacy resume preserves paid day and historical earnings");
        Reset(12, 5000);
        for (int i = 0; i < Network.Routes.Length; i++)
        {
            var edge = Network.Routes[i];
            foreach (int end in new[] { edge.A, edge.B })
                while (Read().CanUpgrade(end)) Ledger.Upgrade(end, Read().Levels[end]);
            Ledger.Build(i);
        }
        int before = Cash();
        Sleep();
        Sleep();
        Check(Cash() == before + Network.Routes.Sum(r => r.Net) && Read().Lines.All(l => l.Count == 1),
              "all fifteen routes can operate together");
        entry.OnDisable();
        StoreStation.Instance.dayCounter++;
        before = Cash();
        Sleep();
        Check(Cash() == before, "unsubscribed sleep hook");
        foreach (string record in new[] { "garbage", "3|1|1|4|4", "1|1|1|9|10", "1|1|1|14|1",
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
