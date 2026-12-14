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
        var logic = mod.GetType("DeepSpaceTransit.Ledger", true);
        void Call(string name, params object[] args) => logic.GetMethod(name, Static).Invoke(null,args);
        string State() => ModHelper.GetModData(id, "company", null);
        int Cash() => PlayerStore.Instance.GetCash();
        var entry = new ModEntry();
        entry.Init(parsed);
        entry.OnEnable();
        var fireSleep = typeof(ModHook).GetMethod("FireOnGoingSleepEarly", Static);
        void Sleep() => fireSleep.Invoke(null,null);
        void ExpectBlocked(string action)
        {
            try { Call(action); }
            catch (TargetInvocationException e) when (e.InnerException is InvalidOperationException or OverflowException) { return; }
            throw new Exception("Expected failure " + action);
        }

        Reset(4,99);
        Sleep();
        Check(Cash() == 99 && State() == null, "opt-in only");
        ExpectBlocked("Build");
        Check(Cash() == 99 && State() == null, "insufficient funds");
        ModHelper.AddCredit(1, false);
        Call("Build");
        Call("Build");
        Check(Cash() == 0 && State() == "1|4|1|0|0", "exact funds and duplicate construction");
        Sleep();
        Sleep();
        Check(Cash() == 10 && State() == "1|4|1|4|1", "day 4 pays once");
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
        Reset(1,200);
        Sleep();
        Check(Cash() == 200 && State() == null, "fresh slot B isolated");
        Restore();
        Check(Cash() == 10 && State() == "1|4|1|4|1" && StoreStation.GetDayCounter() == 4, "ES3 cash, day and mod data round trip");
        Sleep();
        Check(Cash() == 10 && State() == "1|4|1|4|1", "slot A round trip, no replay");
        StoreStation.Instance.dayCounter = 5;
        Sleep();
        Check(Cash() == 20 && State() == "1|4|1|5|2", "next operating day");
        StoreStation.Instance.dayCounter = 6;
        Call("SetRunning",false);
        Sleep();
        Check(Cash() == 20 && State() == "1|4|0|5|2", "paused, no payment");
        Save();
        Restore();
        Check(Cash() == 20 && State() == "1|4|0|5|2" && StoreStation.GetDayCounter() == 6, "ES3 paused state");
        StoreStation.Instance.dayCounter = 10;
        Call("SetRunning",true);
        Sleep();
        Check(Cash() == 30 && State() == "1|4|1|10|3", "resume without fee or backfill");
        entry.OnDisable();
        StoreStation.Instance.dayCounter++;
        Sleep();
        Check(Cash() == 30 && State() == "1|4|1|10|3", "unsubscribed sleep hook");
        PlayerStore.Instance.playerCash = int.MaxValue;
        StoreStation.Instance.dayCounter++;
        ExpectBlocked("Settle");
        Check(Cash() == int.MaxValue && State() == "1|4|1|10|3", "overflow guard");
        foreach(string record in new[] {"garbage","2|1|1|4|4","1|1|1|9|10","1|1|1|13|1"})
        {
            ModHelper.SetModData(id,"company",record);
            ExpectBlocked("Build");
            ExpectBlocked("Settle");
            Check(State() == record && Cash() == int.MaxValue,"invalid or newer record preserved: " + record);
        }
    }
}
