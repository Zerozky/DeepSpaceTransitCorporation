using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Xml.Linq;
using DeepSpaceTransit;

internal static partial class Program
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

    private static void ResetClassic(int day, int cash)
    {
        Reset(day, cash);
        ModHelper.SetModData(Ledger.ModId, Ledger.Key, LegacyTracks.Empty);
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
        Check(parsed != null && parsed.ID == id && parsed.GameVersions.SequenceEqual(new[] { "1.0.*" }),
              "native manifest parser accepts the 1.0.* version family " + reason);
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

        Check(Network.Stations.Length == 72 && Network.Routes.Length == 77 &&
              Network.Routes.All(r => r.A != r.B && r.A >= 0 && r.B >= 0 &&
                  r.A < 72 && r.B < 72 && r.Rate > 0 && r.Cost > 0) &&
              Network.Routes.Select(r => (Math.Min(r.A, r.B), Math.Max(r.A, r.B))).Distinct().Count() == 77,
              "72 stations, 77 unique valid routes");
        CheckRadial();
        CheckGrowth();
        CheckArt();
        CheckEstateRent();
        CheckStationProjects();
        CheckLinePlanning();
        Reset(4, 99);
        Sleep();
        Check(Cash() == 99 && State() == null, "opt-in only");
        ExpectBlocked(() => LegacyTracks.Build(0), "insufficient funds");
        ModHelper.SetModData(id, Ledger.Key, LegacyTracks.Empty);
        ModHelper.AddCredit(1, false);
        LegacyTracks.Build(0);
        LegacyTracks.Build(0);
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
            t.Net == t.Lines.Sum(f => f.Net) + t.Retail - t.Maintenance;
        static void Report(string name, Traffic t) =>
            Console.WriteLine($"{name}: demand={t.Demand}, served={t.Trips}, transfers={t.Transfers}, rerouted={t.Diverted}, missed={t.Missed}, revenue={t.Revenue}, cost={t.Expenses}, net={t.Net}");

        var single = Today();
        Report("01 weekday", single);
        Check(Cash() == 0 && State().StartsWith(Ledger.BaseVersion + "|11" + new string('0', 70) + "|0,4,1,0,0,0,1,-1,0,1,2,0|"), "exact funds and duplicate construction");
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
        var firstReport = Read().History.Latest;
        Check(Read().History.Days.Count == 1 && firstReport.Day == 4 && firstReport.Paid == Cash() &&
              firstReport.Revenue == single.Revenue && firstReport.Expenses == single.Expenses &&
              firstReport.Trips == single.Trips && firstReport.Missed == single.Missed, "one actual report after duplicate sleep");
        Save();
        Reset(1, 200);
        Sleep();
        Check(Cash() == 200 && State() == null && Today().Demand == 0 && Read().History.Latest == null, "fresh slot B isolated");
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
        StoreStation.Instance.dayCounter = 11;
        Ledger.SetRunning(0, true);
        Sleep();
        Check(Cash() == 3 * single.Net && Read().Lines[0].Earnings == Cash(), "resume without fee or backfill");
        Check(Read().History.Days.Select(d => d.Day).SequenceEqual(new[] { 4, 5, 6, 11 }) &&
              Read().History.Days[2].Paid == 0 && Read().History.Days[2].Expenses == 0, "idle day recorded without inventing missing days");
        Check(Read().History.Rank(Read(), Today(), Ranking.Week).Single().net == 2 * single.Net,
              "seven calendar days exclude day four across a gap");

        Reset(2, 455);
        ModHelper.SetModData(id, "company", "1|1|1|1|1");
        LegacyTracks.Build(0);
        Check(Read().Lines[0].Earnings == 10 && State() == "1|1|1|1|1" && Cash() == 455,
              "v0.1 test slot read and duplicate build do not rewrite or charge");
        ExpectBlocked(() => LegacyTracks.Build(1), "full terminal blocks construction before charging");
        Ledger.Upgrade(0, 1);
        Ledger.Upgrade(0, 1);
        Check(Cash() == 395 && State().StartsWith(Ledger.BaseVersion + "|21" + new string('0', 70) + "|0,1,1,1,1,10,1,-1,0,1,2,0|"), "migration and stale upgrade confirmation");
        var quote = new Traffic(Read(), 2, 1, 1);
        Check(!Read().Lines[1].Built && Read().Levels[2] == 0 && Cash() == 395, "preview cannot change ledger");
        LegacyTracks.Build(1);
        var pair = Today();
        Report("01+02 weekday", pair);
        Check(Balanced(pair) && pair.Transfers > 0 && pair.Stops[0].Transfers == pair.Transfers &&
              pair.Trips == quote.Trips && pair.Net == quote.Net, "shared interchange and build quote");
        Check(pair.Missed > 0 && pair.Lines[1].Blocked > 0, "crowding attributed to saturated leg");
        var pairState = State();
        var options = Enumerable.Range(0, 3).Select(f => new Traffic(Read(), 2, 1, f)).ToArray();
        Check(State() == pairState && options[1].Payout == pair.Payout && options[2].Payout > pair.Payout &&
              options[0].Lines[1].Cost == 6, "three frequency quotes show company payout without changing service");
        Console.WriteLine("Frequency comparison: " + string.Join(", ", options.Select(t => t.Payout)));
        Sleep();
        Sleep();
        Check(Cash() == 235 + pair.Net && Read().Lines.Sum(l => l.Earnings) == 10 + pair.Net,
              "two routes settle once, history preserved");
        Ledger.SetRunning(0, false);
        LegacyTracks.Build(4);
        ExpectBlocked(() => Ledger.SetRunning(0, true), "occupied slot blocks resume");
        Sleep();
        Check(Cash() == 155 + pair.Net && Read().Lines[4].Count == 0, "network cannot resell the same passengers after changes");
        var ranked = Read().History.Rank(Read(), Today(), Ranking.Week);
        Check(ranked[0].id == 1 && ranked[1].id == 0 && !ranked[2].included &&
              ranked.Sum(r => r.net) == pair.Net && Read().History.Latest.Transfers == pair.Transfers,
              "weekly ranking keeps paused earnings and separates unserved new line");
        Check(Read().History.Rank(Read(), Today(), Ranking.Lifetime).Sum(r => r.net) == 10 + pair.Net &&
              !Read().History.Rank(Read(), Today(), Ranking.Forecast).Last().included,
              "lifetime includes legacy earnings, forecast puts suspended lines last");
        Ledger.SetRunning(4, false);
        Ledger.SetRunning(0, true);
        LegacyTracks.SetFrequency(1, 2);
        ExpectBlocked(() => LegacyTracks.SetFrequency(1, -1), "invalid frequency blocked");
        string mixed = State();
        Save();
        Restore();
        Sleep();
        Check(Cash() == 155 + pair.Net && State() == mixed && Read().Levels[0] == 2 && !Read().Lines[4].Running &&
              Read().Lines[1].Frequency == 2, "ES3 preserves frequency, levels, mixed operations and settlement");
        Ledger.Upgrade(0, 2);
        ExpectBlocked(() => Ledger.Upgrade(0, 3), "insufficient funds for hub");
        Check(Cash() == 15 + pair.Net && Read().Levels[0] == 3, "four slots and cost");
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
        Check(State().StartsWith(Ledger.BaseVersion + "|11" + new string('0', 70) + "|0,1,1,7,3,30,1,-1,0,1,2,0|") && Cash() == 100, "legacy resume preserves paid day and earnings");

        Reset(4, 259);
        const string old = "2|2110000000|0,1,1,3,3,30|1,3,1,3,1,14";
        ModHelper.SetModData(id, "company", old);
        Check(Today().Net == pair.Net && State() == old && Cash() == 259, "v0.2 test slot previews without rewrite");
        LegacyTracks.SetFrequency(1, 0);
        var low = Today();
        LegacyTracks.SetFrequency(1, 2);
        var high = Today();
        Report("01+02 extra departures", high);
        Check(high.Lines[1].Cost > low.Lines[1].Cost && high.Lines[1].Riders > low.Lines[1].Riders &&
              high.Lines[1].Minutes < low.Lines[1].Minutes && high.Demand > low.Demand, "headway affects demand, seats and cost");
        Check(Balanced(high) && high.Stops.All(h => h.Blocked == 0), "starter terminals handle both local services");
        Ledger.Upgrade(2, 1);
        var expanded = Today();
        Report("01+02 expanded terminal", expanded);
        Check(expanded.Trips == high.Trips && Balanced(expanded) && expanded.Stops[2].Capacity > high.Stops[2].Capacity, "expansion without a queue adds spare capacity, not passengers");
        Sleep();
        Save();
        Restore();
        Sleep();
        Check(Cash() == 199 + expanded.Net && Read().Lines.Sum(l => l.Earnings) == 44 + expanded.Net &&
              Read().Lines[1].LastNet == expanded.Lines[1].Net, "v0.2 migration, variable settlement, reload and replay");
        Ledger.SetRunning(1, false);
        Check(Today().Transfers == 0 && Today().Trips == single.Trips && Today().Lines[1].Riders == 0, "no phantom transfers after suspension");

        // Recreate the sparse frontier for historical loss and subsidy scenarios.
        var shipyard = Network.ClassicStations[8];
        var frontier = Network.ClassicStations[9];
        Network.ClassicStations[8] = new DeepSpaceTransit.Station(shipyard, 7300, 9900, 56, 78);
        Network.ClassicStations[9] = new DeepSpaceTransit.Station(frontier, 2100, 1800, 22, 24);
        ResetClassic(5, 500);
        LegacyTracks.Build(14);
        var loss = Today();
        Report("15 alone", loss);
        Sleep();
        Check(loss.Net < 0 && Cash() == 410 && Read().Lines[14].Count == 0, "loss-making network cancels without debiting shop");
        LegacyTracks.Build(2);
        Sleep();
        var cancelled = Read().History.Latest;
        Check(cancelled.Day == 5 && cancelled.Shortfall == -loss.Net && cancelled.Trips == 0 &&
              cancelled.Missed == loss.Demand && cancelled.Expenses == 0 && cancelled.Revenue == 0 &&
              Cash() == 170, "cancelled report excludes phantom trips and prevents same-day replay");
        StoreStation.Instance.dayCounter = 8;
        var offset = Today();
        Sleep();
        Check(offset.Net > 0 && Read().Lines[14].Earnings < 0 && Cash() == 170 + offset.Net,
              "other lines can subsidize a loss and persist negative earnings");
        Check(Read().History.Rank(Read(), Today(), Ranking.Week).Last().net == offset.Lines[14].Net,
              "negative line profit survives ranking and persistence");

        var hope = Network.ClassicStations[0];
        Network.ClassicStations[0] = new DeepSpaceTransit.Station(hope, 18500, 3200, 48, 62);
        var green = Network.ClassicStations[4];
        Network.ClassicStations[4] = new DeepSpaceTransit.Station(green, 6200, 4800, 34, 35);
        ResetClassic(1, 200);
        LegacyTracks.Build(4);
        var even = Today();
        Report("05 weekday", even);
        Sleep();
        Sleep();
        Check(even.Net == 0 && Cash() == 120 && Read().Lines[4].Count == 1, "break-even line still records passengers and paid day");

        Network.ClassicStations[4] = green;
        Network.ClassicStations[0] = hope;
        ResetClassic(12, 5000);
        for (int i = 0; i < 15; i++)
        {
            var edge = Network.Routes[i];
            foreach (int end in new[] { edge.A, edge.B })
                while (Read().CanUpgrade(end) && Network.Capacity(Read().Levels[end]) < Network.Degree(end)) Ledger.Upgrade(end, Read().Levels[end]);
            LegacyTracks.Build(i);
        }
        int before = Cash();
        var all = Today();
        Report("Full network", all);
        Sleep();
        Sleep();
        Check(Balanced(all) && Cash() == before + all.Net && Read().Lines.Take(15).All(l => l.Count == 1),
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
        PlayerStore.Instance.playerCash = 30000;
        for (int i = 0; i < 40; i++)
        {
            Ledger.Buy(i, Read().Land.Value(i));
            Ledger.Develop(i, i / 8 == 2 ? Use.Mall : (Use)(i % 4 + 1));
        }
        for (int d = 13; d <= 48; d++)
        {
            StoreStation.Instance.dayCounter = d;
            LegacyTracks.SetFrequency(d % 15, d % 3);
            var predicted = Today();
            before = Cash();
            Sleep();
            Sleep();
            var actual = Read().History.Latest;
            if (actual.Day != d || actual.Paid != Cash() - before || actual.Paid != predicted.Payout ||
                actual.Transfers != predicted.Transfers || actual.Trips != predicted.Trips ||
                actual.Missed != predicted.Missed || actual.Lines.Take(15).Sum(f => f.Net) != actual.Net)
                throw new Exception("report mismatch on day " + d);
        }
        var metropolis = State();
        Save();
        Restore();
        Sleep();
        var month = Read().History;
        Check(State() == metropolis && month.Days.Count == 28 && month.Days[0].Day == 21 &&
              month.Latest.Day == 48 && month.Latest.Lines.Take(15).All(l => l != null), "15 routes, 40 plots and 28 reports round trip without replay");
        Check(month.Rank(Read(), Today(), Ranking.Week).Sum(r => r.net) == month.Days.TakeLast(7).Sum(d => d.Net),
              "weekly profit reconciles with full-network daily reports");
        Check(Read().Land.Plots.Skip(16).Take(8).All(p => p.Occupancy == 100 - (98 + Math.Min(20, 2 * Read().Land.Region.Towns[2].Shops)) / 8),
              "eight complexes at a saturated hub compete for tenants");
        Console.WriteLine($"Full company: record length={metropolis.Length}, last 28 payouts={month.Days.Sum(d => d.Paid)}");
        Console.WriteLine($"Diverted journeys across samples: {diverted}");
        // The production save slot is never opened. Recreate its v0.3 format
        // in the isolated game singletons, then migrate it by purchasing land.
        Reset(5, 232);
        const string previous = "3|2120000000|0,1,1,4,4,42,1,110,12|1,3,1,4,2,40,2,175,26";
        ModHelper.SetModData(id, "company", previous);
        int oldPayout = Today().Payout;
        Check(oldPayout > 0 && Read().Land.Rent == 0 && State() == previous, "v0.3 read-only preview and no invented holdings");
        Ledger.Buy(0, 62);
        Check(State().StartsWith(Ledger.BaseVersion + "|") && Cash() == 170 && Read().Levels[2] == 2 &&
              Read().Lines[1].Frequency == 2 && Read().Lines.Sum(l => l.Earnings) == 82, "v0.3 migration preserves assets and earnings");
        Ledger.Buy(0, 62);
        Check(Cash() == 170 && Read().Land.Plots.Count(p => p.Owned) == 1, "duplicate buy cannot double charge");
        ExpectBlocked(() => Ledger.Buy(1, 1), "stale buy price");
        ExpectBlocked(() => Ledger.Sell(0, 999), "stale sale price");
        ExpectBlocked(() => Ledger.Develop(1, Use.Office), "cannot develop unowned lot");
        var baseline = Read();
        baseline.Land.Advance(new Traffic(baseline, 5), 5);
        Ledger.Develop(0, Use.Housing);
        ExpectBlocked(() => Ledger.Develop(0, Use.Office), "no duplicate construction");
        ExpectBlocked(() => Ledger.Sell(0, Read().Land.Sale(0)), "no sale during construction");
        Check(Cash() == 122 && Today().Payout == oldPayout && Today().Areas[0].Population == 18500, "construction costs once and has no early effect");
        Sleep();
        var built = Read().Land;
        Check(Cash() == 122 + oldPayout && built.Plots[0].Complete && built.LastRent == 0 && built.Rent > 0 &&
              built.Index[0] == 106, "one-night completion, capped appreciation and no early rent");
        string firstNight = State();
        Sleep();
        Check(State() == firstNight && Cash() == 122 + oldPayout, "duplicate sleep cannot move the market");
        StoreStation.Instance.dayCounter = 6;
        var withHousing = Today();
        Check(withHousing.Areas[0].Population > new Traffic(baseline, 6).Areas[0].Population, "new housing attracts residents from a common baseline");
        Check(withHousing.Areas[0].Population > 18500 && Network.ClassicStations[0].Population == 18500 &&
              withHousing.Demand >= new Traffic(baseline, 6).Demand && Balanced(withHousing), "occupied homes grow local demand without mutating the map");
        Save();
        Reset(1, 1000);
        Check(Today().Areas[0].Population == 9000 && Read().Land.LandPrice(0) == 34 && !Read().Land.HasActivity, "new market, property and prices isolated by save slot");
        Restore();
        Check(State() == firstNight && Today().Payout == withHousing.Payout, "ES3 property and rent forecast round trip");
        Sleep();
        Sleep();
        Check(Cash() == 122 + oldPayout + withHousing.Payout && Read().Land.TotalRent == withHousing.Rent &&
              withHousing.Payout == withHousing.Net + withHousing.Rent, "combined fares and net rent credited exactly once");
        Console.WriteLine($"Housing: population={withHousing.Areas[0].Population}, demand={withHousing.Demand}, rent={withHousing.Rent}, payout={withHousing.Payout}");
        int resale = Read().Land.Sale(0), was = Cash(), pop = Today().Areas[0].Population;
        Ledger.Sell(0, resale);
        Ledger.Sell(0, resale);
        Check(Cash() == was + resale && Today().Rent == 0 && Today().Areas[0].Population == pop,
              "sale credits once, removes landlord income and keeps local development");
        int rebuy = Read().Land.Value(0);
        Ledger.Buy(0, rebuy);
        Check(rebuy > resale && Cash() < was && Read().Land.Plots[0].Complete && Today().Rent > 0, "repurchase intact property with spread");
        PlayerStore.Instance.playerCash = int.MaxValue;
        ExpectBlocked(() => Ledger.Sell(0, resale), "sale overflow preserves title");
        StoreStation.Instance.dayCounter++;
        ExpectBlocked(() => Ledger.Settle(), "combined payout overflow preserves cash, property and market");

        ResetClassic(1, 61);
        ExpectBlocked(() => Ledger.Buy(0, 62), "insufficient cash for land");
        ModHelper.AddCredit(1, false);
        Ledger.Buy(0, 62);
        ExpectBlocked(() => Ledger.Develop(0, Use.Housing), "insufficient construction funds");
        Check(Cash() == 0 && !Read().Lines.Any(l => l.Built), "buy before opening a line");
        ModHelper.AddCredit(48, false);
        Ledger.Develop(0, Use.Housing);
        Sleep();
        Check(Read().Land.Plots[0].Complete && Read().Land.Plots[0].Occupancy < built.Plots[0].Occupancy &&
              Read().Land.Index[0] < 100 && Cash() == 0, "isolated construction, vacancy and land depreciation");
        int vacant = Read().Land.Plots[0].Occupancy;
        StoreStation.Instance.dayCounter++;
        ModHelper.AddCredit(100, false);
        LegacyTracks.Build(0);
        int frozen = Read().Land.Value(0);
        Ledger.SetRunning(0, false);
        Ledger.SetRunning(0, true);
        Check(Read().Land.Value(0) == frozen, "no intraday price manipulation");
        Sleep();
        Check(Read().Land.Plots[0].Occupancy > vacant && Read().Land.Value(0) > frozen, "service attracts tenants and raises land price");

        ResetClassic(1, 3000);
        LegacyTracks.Build(0);
        for (int i = 0; i < 4; i++)
        {
            Ledger.Buy(i, 62);
            Ledger.Develop(i, (Use)(i + 1));
        }
        Sleep();
        Save();
        Restore();
        Sleep();
        Check(Read().Land.Plots[3].Remaining == 2 && Read().Land.Plots[1].Remaining == 1 &&
              Today().Areas[0].Jobs == 13200, "different construction times survive save and duplicate sleep");
        StoreStation.Instance.dayCounter++;
        Sleep();
        var retail = Today();
        Check(retail.Areas[0].Jobs > 13200 && retail.Areas[0].Prosperity > 48 && retail.Areas[0].Visitors == 0 &&
              retail.Requested[1] > single.Requested[1], "office and mall add jobs and shopping before hotel opens");
        StoreStation.Instance.dayCounter++;
        Sleep();
        var hotel = Today();
        int mixedOccupancy = Read().Land.Plots[0].Occupancy;
        Check(hotel.Areas[0].Developed == 4 && hotel.Areas[0].Visitors > 0 && hotel.Requested[2] > retail.Requested[2] &&
              hotel.Rent > retail.Rent && Balanced(hotel), "hotel increases tourism and mixed rental income");
        Ledger.SetRunning(0, false);
        LegacyTracks.Build(14);
        StoreStation.Instance.dayCounter++;
        var supported = Today();
        int prior = Cash();
        Sleep();
        Check(supported.Net < 0 && supported.Dispatch && Cash() == prior + supported.Rent + supported.Net &&
              Read().Lines[14].Count == 1, "rent can subsidize a loss-making line");
        Ledger.SetRunning(14, false);
        StoreStation.Instance.dayCounter++;
        prior = Cash();
        int onlyRent = Today().Rent;
        Sleep();
        Check(onlyRent > 0 && Cash() == prior + onlyRent && Read().Land.LastRent == onlyRent, "rent pays when routes are paused");
        var subsidy = Read().History.Days[^2];
        Check(subsidy.Net < 0 && subsidy.Paid == supported.Payout && subsidy.Shortfall == 0 &&
              Read().History.Latest.Paid == onlyRent && Read().History.Latest.Trips == 0, "subsidy and rent-only reports reflect actual payments");

        ResetClassic(1, 2000);
        LegacyTracks.Build(0);
        for (int i = 0; i < 4; i++)
        {
            Ledger.Buy(i, 62);
            Ledger.Develop(i, Use.Housing);
        }
        Sleep();
        var crowded = Read().Land;
        Check(crowded.Plots.Take(4).Select(p => p.Occupancy).Distinct().Count() == 1 &&
              crowded.Plots[0].Occupancy < mixedOccupancy, "same-use competition and simultaneous completion");
        for (int i = 2; i <= 60; i++)
        {
            StoreStation.Instance.dayCounter = i;
            if (i % 10 == 0) Ledger.SetRunning(0, !Read().Lines[0].Running);
            var forecast = Today();
            int start = Cash();
            Sleep();
            Sleep();
            if (Cash() != start + forecast.Payout || !Balanced(forecast) ||
                Read().Land.Index.Any(value => value < 75 || value > 190)) throw new Exception("market day " + i);
        }
        Check(Read().Land.LastDay == 60, "60-day simulation with interruptions, bounded prices and deterministic settlement");

        ResetClassic(1, 25000);
        for (int i = 0; i < 40; i++)
        {
            Ledger.Buy(i, Read().Land.Value(i));
            Ledger.Develop(i, (Use)(i % 4 + 1));
        }
        for (int i = 1; i <= 4; i++)
        {
            StoreStation.Instance.dayCounter = i;
            Sleep();
        }
        string city = State();
        Save();
        Restore();
        Check(State() == city && Read().Land.Plots.Take(40).All(p => p.Complete && p.Owned) &&
              Today().Areas.Take(5).All(a => a.Developed == 8), "40 developed plots round trip without routes");
        Console.WriteLine($"40 lots without routes: record length={city.Length}, daily rent={Today().Rent}");

        Reset(3, 200);
        const string legacy4 = "4|1100000000|0,1,1,2,2,12,0,50,4|2,2,2|106,106,100,100,100,100,100,100,100,100|P0,1,1,0,60";
        ModHelper.SetModData(id, "company", legacy4);
        Check(Read().History.Latest == null && Read().Land.TotalRent == 2 && Read().Lines[0].LastNet == 4 &&
              State() == legacy4, "v0.4 reduced timetable and property load without synthetic history");
        LegacyTracks.SetFrequency(0, 1);
        Check(Read().Lines[0].LastNet == 4 && Read().History.Latest == null && State().StartsWith(Ledger.BaseVersion + "|"),
              "v0.6 still accepts prior reduced cost on an unsettled migrated line");
        var migrated = Today();
        Sleep();
        Check(Read().History.Days.Count == 1 && Read().History.Latest.Day == 3 &&
              Read().History.Latest.Paid == migrated.Payout && Read().Lines[0].Earnings == 12 + migrated.Net &&
              Read().Land.TotalRent == 2 + migrated.Rent, "v0.4 migration adds only the new payment to history");
        var valid = State();
        string tail = valid.Substring(valid.IndexOf("|D", StringComparison.Ordinal));
        foreach (var bad in new[] { valid.Replace("|H1", "|H2"), valid.Replace("|D3", "|D4"),
            valid.Replace("|H1", "|H2") + tail, valid + ",0:1:10", valid + ",15:0:1",
            valid.Replace(":1:", ":3:"), valid.Replace(tail, "|D3,2,1,0,0"), valid.Replace(tail, "|D3,2,0,1,1,0:0:0") })
        {
            ModHelper.SetModData(id, "company", bad);
            ExpectBlocked(() => Ledger.Settle(), "malformed report cannot overwrite cash or history");
        }
        // A settled v0.5 company with a standard-fare report, then a price change.
        Reset(2, 10000);
        const string legacy5 = "5|1100000000|0,1,1,1,1,8,1,87,8|1,0,0|106,106,100,100,100,100,100,100,100,100|H1|D1,0,87,0,0,0:1:87";
        ModHelper.SetModData(id, "company", legacy5);
        Investment RouteOrder(int i, string prefix) => LegacyTracks.Options(Read(), StoreStation.GetDayCounter(), i)
            .Single(o => o.Name.StartsWith(prefix, StringComparison.Ordinal));
        Investment StationOrder(int i, string prefix) => Investment.StationOptions(Read(), StoreStation.GetDayCounter(), i)
            .Single(o => o.Name.StartsWith(prefix, StringComparison.Ordinal));
        var cheap = RouteOrder(0, "惠民");
        var premium = RouteOrder(0, "溢价");
        Check(State() == legacy5 && Read().History.Latest.Paid == 8 && Read().Lines[0].Grade == 1 &&
              Read().Equipment.All(m => m == 0) && Today().Trips == 112, "v0.5 history and default service load without rewrite");
        Check(cheap.Result.Demand > Today().Demand && premium.Result.Demand < Today().Demand &&
              cheap.Result.Lines[0].Rate == 11 && premium.Result.Lines[0].Rate == 24 &&
              Traffic.PricePenalty(Network.Routes[0], 24, 1) > Traffic.PricePenalty(Network.Routes[0], 24, 0) &&
              Traffic.PricePenalty(Network.Routes[0], 24, 0) > Traffic.PricePenalty(Network.Routes[0], 24, 2),
              "three passenger price sensitivities and independent demand");
        Ledger.Invest(premium);
        ExpectBlocked(() => Ledger.Invest(cheap), "stale fare order");
        Check(State().StartsWith(Ledger.BaseVersion + "|") && Today().Payout == premium.Result.Payout &&
              Read().History.Latest.Lines[0].Rate == 16 && Cash() == 10000, "v0.5 fare history survives repricing");
        Sleep();
        Ledger.Invest(RouteOrder(0, "标准"));
        Save();
        Restore();
        Check(Read().History.Latest.Lines[0].Rate == 24 && Read().History.Latest.Paid == premium.Result.Payout &&
              Read().History.Days[0].Paid == 8, "historical ticket receipts survive price reset and ES3");
        foreach (var name in new[] { "优惠", "高价", "惠民", "溢价", "标准" })
        {
            var fare = RouteOrder(0, name);
            Ledger.Invest(fare);
            Check(Today().Lines[0].Rate == fare.Result.Lines[0].Rate, "fare quote matches applied tariff " + fare.Result.Lines[0].Rate);
        }

        ResetClassic(1, 10000);
        var singleTrack = Investment.Construct(Read(), 1, 0);
        Ledger.Invest(singleTrack);
        Check(singleTrack.Result.Trips == 0 && singleTrack.Result.Expenses == 0 &&
              Read().Lines[0].Frequency == Service.FleetOnly && Today().Lines[0].Capacity == 0,
              "building a single track never adds a scheduled service");
        LegacyTracks.SetFrequency(0, 1);
        Ledger.Upgrade(0, 1);
        Ledger.Invest(Investment.Construct(Read(), 1, 1));
        LegacyTracks.SetFrequency(1, 2);
        var startPair = Today();
        var plans = Investment.StationOptions(Read(), 1, 2);
        var combo = plans.Single(o => o.Name == Infrastructure.Terminals[2]);
        Check(plans.All(o => !o.Name.Contains("加班")) && combo.Result.Trips == startPair.Trips && combo.Result.Payout == startPair.Payout &&
              combo.Payback(startPair) == -1 && Investment.Recommend(plans, startPair, 60) == null &&
              Investment.Recommend(plans, startPair, 59) == null, "station expansion preserves existing schedule and respects budget");
        var mature = Read();
        mature.Lines[1].Grade = 4;
        mature.Land.Region.Towns[2].Residents = 80000;
        mature.Land.Region.Towns[2].Jobs = 90000;
        var queue = new Traffic(mature, 1);
        var expansion = Investment.Expand(mature, 1, 2);
        var upgrades = new System.Collections.Generic.List<Investment> { expansion };
        Check(queue.Stops[2].Blocked > 0 && queue.Stops[2].Used == 360 && expansion.Result.Trips > queue.Trips &&
              expansion.Payback(queue) > 0 && Investment.Recommend(upgrades, queue, 60) == expansion &&
              Investment.Recommend(upgrades, queue, 59) == null, "a mature bottleneck justifies expansion within budget");
        PlayerStore.Instance.playerCash = 59;
        ExpectBlocked(() => Ledger.Invest(combo), "insufficient funds cannot partially apply combined order");
        PlayerStore.Instance.playerCash = 350000;
        Ledger.Invest(combo);
        ExpectBlocked(() => Ledger.Invest(combo), "no duplicate investment");
        Check(Cash() == 349940 && Today().Payout == combo.Result.Payout && Today().Trips == combo.Result.Trips &&
              Read().Levels[2] == 2 && Read().Lines[1].Frequency == 2, "combined order and simulation agree");
        var basis = Today();
        Check(StationOrder(0, "快速").Result.Demand > basis.Demand &&
              StationOrder(0, "观景").Result.Requested[2] > basis.Requested[2], "transfer and destination facilities induce different trips");
        Ledger.Invest(StationOrder(0, "自动"));
        Check(Today().Stops[0].Capacity == 1170 && Today().Maintenance == 2 &&
              Investment.StationOptions(Read(), 1, 0).All(o => !o.Name.Contains("商业")), "gates and single occupied facility slot");
        before = Cash();
        Ledger.Invest(StationOrder(0, "拆除"));
        Check(Cash() == before && Today().Maintenance == 0 && Today().Stops[0].Capacity == 900, "demolition frees slot without refund");
        Ledger.Invest(StationOrder(0, "站内"));
        Check(Infrastructure.ShopRevenue(0) == 0 && Infrastructure.ShopRevenue(250) == 10 &&
              Infrastructure.ShopRevenue(325) == 11 && Infrastructure.ShopRevenue(2340) == 20,
              "shop income tapers and caps at high throughput");
        var shop = Today();
        Sleep();
        Sleep();
        Check(shop.Retail == Infrastructure.ShopRevenue(shop.Stops[0].Used) && shop.Retail > 5 && shop.Maintenance == 5 &&
              Read().History.Latest.Retail == shop.Retail && Read().History.Latest.Paid == shop.Payout &&
              Cash() == before - 210 + shop.Payout, "retail and upkeep reconcile once with real station use");
        for (int level = 1; level <= 5; level++) Ledger.Upgrade(1, level);
        Check(Read().Levels[1] == 5 && !Read().CanUpgrade(1) && Today().Stops[1].Capacity == 24000 &&
              Infrastructure.Slots(5) == 3, "low-degree terminal can grow to level five");
        Ledger.Invest(StationOrder(1, "快速"));
        Ledger.Invest(StationOrder(1, "自动"));
        Ledger.Invest(StationOrder(1, "观景"));
        Check(Today().Stops[1].Capacity == 31200 && Today().Maintenance == 13, "three distinct slots at central terminal");
        Ledger.SetRunning(0, false);
        Ledger.SetRunning(1, false);
        Check(Today().Retail == 0 && Today().Maintenance == 0, "idle terminals cannot earn or incur operating costs");
        Ledger.SetRunning(0, true);
        Ledger.SetRunning(1, true);
        for (int g = 1; g < 4; g++)
        {
            var upgrade = RouteOrder(1, Infrastructure.Tracks[g + 1]);
            int value = Infrastructure.Value(Read());
            before = Cash();
            Ledger.Invest(upgrade);
            Check(Cash() == before - upgrade.Cost && Read().Lines[1].Grade == g &&
                  Infrastructure.Value(Read()) == value + upgrade.Cost &&
                  Investment.RouteOptions(Read(), StoreStation.GetDayCounter(), 1).All(o => o.Nights == 0),
                  "prepaid construction without stacking grade " + g);
            for (int n = upgrade.Nights; n > 0; n--)
            {
                StoreStation.Instance.dayCounter++;
                var priorDay = Today();
                Sleep();
                Save();
                Restore();
                Sleep();
                var state = Read();
                if (state.Lines[1].Remaining != n - 1 || state.Lines[1].Grade != (n == 1 ? g + 1 : g) ||
                    state.History.Latest.Lines[1].Grade != g || state.History.Latest.Paid != priorDay.Payout)
                    throw new Exception("construction progress or attribution");
            }
            Check(Today().Lines[1].Capacity == upgrade.Result.Lines[1].Capacity &&
                  Today().Lines[1].Minutes == upgrade.Result.Lines[1].Minutes && Infrastructure.Value(Read()) == value + upgrade.Cost,
                  "commissioned after exactly " + upgrade.Nights + " nights including ES3 replay");
        }
        Check(Today().Lines[1].Capacity == 7040 && Today().Lines[1].Minutes == 9 &&
              Today().Lines[1].Cost > 16 && Balanced(Today()), "jump corridor still constrained by terminals");
        var intact = State();
        foreach (string bad in new[] { intact.Replace("|FE", "|F!"), intact.Replace("|FE", "|F7"),
            intact.Replace(",4,2,0|", ",4,2,1|"), intact.Replace(",4,2,0|", ",4,5,0|"), intact.Replace("|D1,0,", "|D1,9999,") })
        {
            if (bad == intact) throw new Exception("missing corruption fixture");
            ModHelper.SetModData(id, "company", bad);
            ExpectBlocked(() => Ledger.Settle(), "malformed v0.6 facility, project, fare or report");
        }

        ResetClassic(1, 1200);
        LegacyTracks.Build(0);
        Ledger.Buy(0, 62);
        LegacyTracks.SetFrequency(0, 0);
        Ledger.Develop(0, Use.Office);
        Sleep();
        StoreStation.Instance.dayCounter++;
        var feeder = StationOrder(0, "交通");
        var control = Read();
        control.Land.Advance(Today(), 2);
        Ledger.Invest(feeder);
        Sleep();
        Check(Read().Land.Plots[0].Occupancy > control.Land.Plots[0].Occupancy &&
              Read().Land.Rent == feeder.TomorrowRent, "feeder improves office occupancy and matches next-day rent quote");

        ResetClassic(1, 1500);
        LegacyTracks.Build(14);
        Ledger.Invest(StationOrder(9, "站内"));
        Ledger.Invest(RouteOrder(14, Infrastructure.Tracks[2]));
        var weak = Today();
        before = Cash();
        Sleep();
        Check(!weak.Dispatch && Cash() == before && Read().History.Latest.Retail == 0 &&
              Read().History.Latest.Maintenance == 0 && Read().Lines[14].Grade == 2 &&
              Today().Net < weak.Net, "overbuilding a weak route raises losses without debiting the shop");

        Reset(48, 5000000);
        ModHelper.SetModData(id, "company", metropolis);
        for (int i = 0; i < 10; i++)
        {
            while (Read().CanUpgrade(i)) Ledger.Upgrade(i, Read().Levels[i]);
            Ledger.Invest(StationOrder(i, "站内"));
            Ledger.Invest(StationOrder(i, "快速"));
            Ledger.Invest(StationOrder(i, "观景"));
        }
        int invested = 0;
        for (int d = 49; d <= 83; d++)
        {
            StoreStation.Instance.dayCounter = d;
            if (d == 49 || d == 50 || d == 52)
                for (int i = 0; i < 15; i++)
                {
                    var work = Investment.RouteOptions(Read(), d, i).Single(o => o.Nights > 0);
                    Ledger.Invest(work);
                    invested += work.Cost;
                }
            int changed = d % 15;
            var change = LegacyTracks.Options(Read(), d, changed).Where(o => o.Nights == 0).ToArray();
            Ledger.Invest(change[d % change.Length]);
            var schedule = Today();
            before = Cash();
            Sleep();
            Sleep();
            var actual = Read().History.Latest;
            if (!Balanced(schedule) || actual.Paid != schedule.Payout || Cash() != before + schedule.Payout ||
                actual.Net != actual.Lines.Take(15).Sum(f => f.Net) + actual.Retail - actual.Maintenance)
                throw new Exception("v0.6 full development day " + d);
        }
        Save();
        Restore();
        var final = Read();
        Check(final.History.Days.Count == 28 && final.Lines.Take(15).All(l => l.Grade == 4) &&
              final.History.Days.All(d => d.Lines.Take(15).All(f => f.Grade == 4)) &&
              final.History.Rank(final, Today(), Ranking.Week).Sum(r => r.net) ==
              final.History.Days.TakeLast(7).Sum(d => d.Net - d.Retail + d.Maintenance),
              "15 jump corridors, 30 facilities, 40 properties and rolling tariff history");
        Console.WriteLine($"Expanded company: track capex={invested}, value={Infrastructure.Value(final)}, " +
            $"28 payouts={final.History.Days.Sum(d => d.Paid)}, record length={State().Length}");
        Report("Expanded weekday", new Traffic(final, 1));
        for (int i = 0; i < 1000; i++)
        {
            foreach (var line in final.Lines)
            {
                line.Running = random.Next(4) != 0;
                line.Grade = random.Next(1, 5);
                line.Fare = random.Next(5);
                line.Frequency = random.Next(3);
            }
            var flow = new Traffic(final, i + 1);
            if (!Balanced(flow)) throw new Exception("mixed price sample " + i);
        }
        Check(State() != null && Read().Lines.Take(15).All(l => l.Grade == 4), "1000 variable fare and track samples conserve flow without changing saved grades");
        CheckCities(Sleep, Save, Restore);
        CheckCommuteMap();
        CheckLineOperations();
        CheckFleet(Sleep, Save, Restore);
        CheckClassRoster(Sleep, Save, Restore);
        CheckFares(Sleep, Save, Restore);
        CheckLocales();
        CheckSpecialties(Sleep, Save, Restore);
        Network.ClassicStations[8] = shipyard;
        Network.ClassicStations[9] = frontier;
        CheckFirstService(Sleep, Save, Restore);
        CheckTutorial(Sleep, Save, Restore);
        CheckCompanyReset(Sleep, Save, Restore, ExpectBlocked);
        Benchmark();
        CheckScenarios();
        CheckHistory();
        CheckTransactions();
        Reset(1, 600);
        var opening = Investment.FirstService(Read(), 1);
        Ledger.Invest(opening);
        string active = State();
        entry.OnEnable();
        entry.OnDisable();
        Sleep();
        StoreStation.Instance.dayCounter = 3;
        Save();
        Restore();
        Sleep();
        Check(Cash() == 420 && State() == active, "one disable detaches all hooks after repeated enable, including across ES3 reload");
        entry.OnEnable();
        StoreStation.Instance.dayCounter++;
        int expected = Today().Payout;
        Sleep();
        Save();
        Restore();
        Sleep();
        Check(Cash() == 420 + expected && Read().History.Days.Count == 1 && Read().History.Latest.Day == 4 &&
            Read().Fleet.Ships[0].Days == 1, "re-enable resumes without back pay or duplicate settlement");
        entry.OnDisable();
        StoreStation.Instance.dayCounter++;
        before = Cash();
        Sleep();
        Check(Cash() == before, "unsubscribed sleep hook");
        Reset(13, 400);
        const string header = "4|0000000000|0,0,0|100,100,100,100,100,100,100,100,100,100";
        foreach (string record in new[] { "garbage", "5|0000000000|0,0,0", header + "|P40,1,0,0,0",
            header + "|P0,1,0,0,0|P0,1,0,0,0", header + "|P0,1,9,0,0", header + "|P0,1,1,2,0",
            header + "|P0,1,1,0,101", header + "|P0,0,1,1,0", header + "|P0,1,1,1,50",
            header.Replace("100,100", "191,100"), header.Replace("0,0,0|", "14,0,0|"), "4|1|1|4|4", "3|1100000000|0,1,1,1,1,10,3,-1,0",
            "3|1100000000|0,1,1,1,1,10,1,177,10", "3|1100000000|0,1,1,1,1,10,1,0,10", "3|1100000000|0,1,1,1,1,-99,1,0,-6", "1|1|1|9|10", "1|1|1|14|1",
            "2|1100000000|0,1,1,1,1,10|0,1,1,1,1,10", "2|1100000000|15,1,1,0,0,0",
            "2|1000000000|0,1,1,0,0,0", "2|1100000000|0,1,1,1,1,11",
            "2|1110000000|0,1,1,0,0,0|1,1,1,0,0,0" })
        {
            ModHelper.SetModData(id, "company", record);
            ExpectBlocked(() => LegacyTracks.Build(0), "reject build on invalid record " + record);
            ExpectBlocked(() => Ledger.Settle(), "preserve invalid record on sleep");
        }
    }
}
