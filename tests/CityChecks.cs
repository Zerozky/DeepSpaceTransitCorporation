using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckCities(Action sleep, Action save, Action restore)
    {
        Ledger Read() => Ledger.Load(StoreStation.GetDayCounter());
        string State() => ModHelper.GetModData(Ledger.ModId, Ledger.Key, null);
        void Put(string raw) => ModHelper.SetModData(Ledger.ModId, Ledger.Key, raw);
        int Cash() => PlayerStore.Instance.GetCash();
        int Pop(int station) => Read().Land.Snapshot()[station].Population;

        var district = Ledger.Decode(1, LegacyTracks.Empty);
        var empty = new Traffic(district, 1);
        Check(empty.Demand == 0 && empty.Trips == 0 && empty.ServiceAreas().Distinct().Count() == empty.Stops.Length,
            "new districts have no roads or intercity travel before construction");
        district.OpenLegacyLine(0, 1);
        district.OpenLegacyLine(2, 1);
        var separate = new Traffic(district, 1);
        var islands = separate.ServiceAreas();
        Check(separate.Dispatch && islands[0] == islands[1] && islands[2] == islands[3] && islands[0] != islands[2] &&
            separate.Stops.Skip(4).All(s => !s.Active && s.Requests == 0 && s.Used == 0 && s.ReachableJobs == 0),
            "only company services connect districts");
        district.Levels[0] = district.Levels[2] = 2;
        district.OpenLegacyLine(1, 1);
        var joined = new Traffic(district, 1).ServiceAreas();
        Check(joined[0] == joined[3], "the first connecting service joins both markets");
        // Give one mature district spare housing, offices and workers. Vary
        // unmet requests alone so new residents/jobs measure congestion.
        (int people, int jobs) Growth(int demandFactor)
        {
            var trial = district.CopyForPlan();
            var town = trial.Land.Region.Towns[0];
            town.Jobs = 13000;
            town.Offices = 3;
            town.Strength = 90;
            town.ServiceDays = 30;
            var traffic = new Traffic(trial, 31);
            var stop = traffic.Stops[0];
            stop.Requests = demandFactor * (stop.Entries + stop.Exits);
            trial.Land.Advance(traffic, 31);
            return (town.Residents - traffic.Areas[0].Population, town.Jobs - traffic.Areas[0].Jobs);
        }
        var slow = Growth(2);
        var fast = Growth(1);
        Check(Growth(5) == (0, 0) && slow.people > 0 && slow.people < fast.people && slow.jobs == 103 && fast.jobs == 206,
            "poor service slows new residents and jobs, recovery restores growth");

        var market = new Cities(classic: true);
        for (int i = 0; i < 3; i++)
        {
            market.Towns[i].Residents = market.Towns[i].Site.Population;
            market.Towns[i].Strength = i == 2 ? 65 : 50;
            market.Towns[i].ServiceDays = 7;
        }
        int[] vacancies = { 40, 40, 1, 0, 0, 0, 0, 0, 0, 0 };
        Array.Resize(ref vacancies, joined.Length);
        var moved = new int[vacancies.Length];
        int left = market.MatchMoves(vacancies, moved, joined);
        Check(moved.Sum() == 0 && moved[2] == 1 && moved[0] <= 0 && moved[1] <= 0 && left == 40,
            "one qualified vacancy cannot redirect voluntary migration to a peer");

        int[] pressure = { -10, 0, 40, 0, 0, 0, 0, 0, 0, 0 };
        moved = new int[pressure.Length];
        Array.Resize(ref pressure, joined.Length);
        Check(market.MatchMoves(pressure, moved, islands) == 40 && moved.All(x => x == 0),
            "neither forced nor voluntary migrants can cross an unbuilt connection");
        market.MatchMoves(pressure, moved, joined);
        Check(moved[0] == -10 && moved[1] < 0 && moved.Sum() == 0,
            "both forced and voluntary moves use the new connection");

        var rng = new Random(915);
        for (int sample = 0; sample < 1000; sample++)
        {
            int gap = rng.Next(10, 21), available = rng.Next(40);
            var receiver = market.Towns[2];
            receiver.Strength = 50 + gap;
            receiver.ServiceDays = rng.Next(6, 9);
            receiver.Disconnected = rng.Next(2);
            vacancies = new int[market.Towns.Length];
            vacancies[2] = available;
            moved = new int[vacancies.Length];
            left = market.MatchMoves(vacancies, moved, joined);
            int expected = gap >= 15 && receiver.ServiceDays >= 7 && receiver.Disconnected == 0
                ? Math.Min(available, market.Towns[0].Residents / 800 + market.Towns[1].Residents / 800) : 0;
            if (moved.Sum() != 0 || moved[2] != expected || left != available - expected)
                throw new Exception("voluntary migration seed 915 sample " + sample);
        }
        Check(true, "1000 voluntary migration cases respect maturity, service, strength and vacancies");

        void Simulate(int nights, string label)
        {
            long payments = 0;
            int transfers = 0, peak = 0, peakDemand = 0, firstMonth = 0, lastMonth = 0;
            int start = StoreStation.GetDayCounter();
            var initial = Read().Land.Snapshot();
            var initialPeople = initial.Sum(a => a.Population);
            var before = Cash();
            for (int n = 1; n <= nights; n++)
            {
                int day = StoreStation.Instance.dayCounter = start + n;
                var morning = Read();
                var t = new Traffic(morning, day);
                int cash = Cash();
                int paid = Ledger.Settle();
                var after = Read();
                var towns = after.Land.Region;
                var next = after.Land.Snapshot();
                var d = towns.Week.Last();
                // Both scenarios run only local shuttles. Bound payouts by the
                // scheduled seats at today's fares, retail frontage and rent.
                int fullHouse = t.Lines.Sum(x => (x.Capacity * x.Rate + 50) / 100)
                    + t.Stops.Count(x => (x.Facilities & Facility.Shops) != 0) * 20 + t.Rent;
                if (t.FleetCost != 0 || paid != t.Payout || paid != Cash() - cash || paid < 0 || paid > fullHouse ||
                    after.History.Latest.Paid != paid || d.Day != day || towns.Week.Count > 7 ||
                    d.Internal.Sum() != 0 || next.Sum(a => a.Population) > Cities.SystemLimit ||
                    t.Stops.Sum(s => s.Requests) != 2 * t.Demand || t.Stops.Sum(s => s.Tourists) != t.Served[2] ||
                    t.Stops.Sum(s => s.Commuters) != t.Served[0] || t.Stops.Sum(s => s.Shoppers) != t.Served[1] || t.Demand > 100000 ||
                    after.Land.Index.Any(x => x < 75 || x > 190) || after.Land.Rent > 40 * 71)
                    throw new Exception($"City accounting mismatch at {label} day {day}");
                for (int i = 0; i < towns.Towns.Length; i++)
                {
                    var a = next[i];
                    if (a.Population - t.Areas[i].Population != d.Population[i] ||
                        a.Jobs - t.Areas[i].Jobs != d.Jobs[i] || a.Prosperity - t.Areas[i].Prosperity != d.Prosperity[i] ||
                        a.Population > a.Housing || a.Population < a.Site.Population * 3 / 4 ||
                        towns.Towns[i].Buildings > Cities.MaxBuildings || a.Level < 1 || a.Level > 6 ||
                        after.Land.LandPrice(i) < 1 || after.Land.LandPrice(i) > 1040)
                        throw new Exception($"City bounds at {label} day {day} station {i}");
                }
                payments += paid;
                peak = Math.Max(peak, paid);
                peakDemand = Math.Max(peakDemand, t.Demand);
                transfers += d.Internal.Sum(x => Math.Max(0, x));
                if (n <= 28) firstMonth += paid;
                if (n > nights - 28) lastMonth += paid;
                if (n % 100 == 0 || n == nights)
                {
                    string record = State();
                    save();
                    restore();
                    sleep();
                    if (State() != record || Cash() != cash + paid) throw new Exception("City duplicate sleep or ES3 error");
                }
            }
            var end = Read().Land;
            var result = end.Snapshot();
            Check(Cash() == before + payments && end.Region.Week.Count == 7 && end.Region.Towns.Any(c => c.Buildings > 0),
                label + " bounded population, capacity, land, income, construction and ES3");
            Console.WriteLine($"City {label}: residents={initialPeople}->{result.Sum(a => a.Population)}, jobs={result.Sum(a => a.Jobs)}, " +
                $"internal moves={transfers}, private buildings={end.Region.Towns.Sum(c => c.Buildings)}, peak demand={peakDemand}, peak payout={peak}, " +
                $"first/last 28 payouts={firstMonth}/{lastMonth}, record length={State().Length}");
            Console.WriteLine("City populations: " + string.Join(", ", result.Select(a => a.Population)));
            Check(result.Sum(a => a.Jobs) < 1.35 * result.Sum(a => a.Population), label + " jobs remain within workforce budget");
            if (nights >= 365) Check(transfers > 0, label + " actual migration between cities balances every day");
        }

        // Continue the fully developed day-83 company from the baseline tests.
        // Start with an uneven market so voluntary moves have a real destination.
        var uneven = Read();
        uneven.Land.Region.Towns[0].Strength = 35;
        Put(uneven.Encode());
        Simulate(1000, "1000 nights, 15 routes and 40 holdings");
        var developed = Read();
        var unchanged = State();
        var initial = developed.Land.Region.Towns[0].Residents;
        var preview = Investment.StationOptions(developed, StoreStation.GetDayCounter(), 0).First();
        Check(preview.Result.Demand > 0 && unchanged == State() && developed.Land.Region.Towns[0].Residents == initial,
            "investment copy has no effect on city or treasury");
        Check(developed.Land.Region.Towns.Any(t => t.Offices > 0) && developed.Land.Region.Towns.Any(t => t.Homes > 0) &&
              developed.Land.Region.Towns.Any(t => t.Shops > 0) && developed.Land.Region.Towns.Any(t => t.Hotels > 0),
              "commercial demand supports all four types of private development");

        ResetClassic(1, 2000);
        LegacyTracks.Build(2);
        Ledger.Upgrade(3, 1);
        LegacyTracks.Build(3);
        Ledger.Upgrade(2, 1);
        Ledger.Upgrade(9, 1);
        Ledger.Settle();
        int frontier = Pop(9);
        Simulate(365, "365 nights, Central to Frontier via Port");
        var region = Read().Land.Region;
        Check(Pop(9) > frontier && region.Towns[9].Buildings > 0 && Read().Land.Rent == 0 &&
            Read().Land.Plots.All(p => !p.Owned && p.Use == Use.Land), "frontier grows without private rent or taking player lots");
        Check(Pop(0) == Network.ClassicStations[0].Population && region.Towns[0].ServiceDays == 0 &&
            region.Towns[0].Jobs == Network.ClassicStations[0].Jobs && region.Towns[0].Prosperity == Network.ClassicStations[0].Prosperity &&
            region.Towns[0].Buildings == 0 && region.Towns[0].Remaining == 0,
            "never connected district remains intact");
        int high = Pop(9);
        int beforeJobs = region.Towns[9].Jobs;
        Ledger.SetRunning(3, false);
        void Next(int nights)
        {
            for (int n = 0; n < nights; n++)
            {
                StoreStation.Instance.dayCounter++;
                Ledger.Settle();
            }
        }
        Next(3);
        Check(Pop(9) == high && Read().Land.Region.Towns[9].Jobs == beforeJobs, "three-night interruption grace period");
        Next(45);
        int low = Pop(9);
        Check(low < high && Read().Land.Region.Towns[9].Jobs < beforeJobs && Read().Land.Region.Trend(9).population < 0,
            "long suspension reduces jobs and residents");
        Ledger.SetRunning(3, true);
        Next(60);
        Console.WriteLine($"City frontier: {frontier} -> {high} -> {low} -> {Pop(9)}");
        Check(Pop(9) > low && Read().Land.Region.Towns[9].Disconnected == 0, "regular service revives declining city");
        StoreStation.Instance.dayCounter += 10;
        Ledger.Settle();
        Check(Read().Land.Region.Week.Count == 1, "calendar gaps are not filled with imagined development");
        string good = State();
        var city = good.Split('|').Single(s => s.StartsWith("C"));
        var rows = city.Split(';');
        var head = rows[1].Split(',');
        var daily = rows.Last().Split(',');
        foreach (var (field, value) in new[] { (0, "120001"), (1, "-1"), (2, "500"), (3, "101"),
                     (6, "31"), (10, "5"), (11, "7") })
        {
            var fields = (string[])head.Clone();
            fields[field] = value;
            Corrupt(city.Replace(rows[1], string.Join(",", fields)));
        }
        daily[2] = "1000";
        Corrupt(city.Replace(rows.Last(), string.Join(",", daily)));
        Corrupt(city.Replace("C1;", "C2;"));
        void Corrupt(string bad)
        {
            string raw = good.Replace(city, bad);
            Put(raw);
            int before = Cash();
            try { Ledger.Settle(); }
            catch (InvalidOperationException)
            {
                Check(raw == State() && before == Cash(), "corrupt city rejected without rewriting save");
                return;
            }
            throw new Exception("accepted invalid city record");
        }

        ResetClassic(1, 9000);
        LegacyTracks.Build(0);
        Ledger.Upgrade(0, 1);
        LegacyTracks.Build(1);
        Ledger.Invest(Investment.Configure(Read(), 1, new Itinerary
            { Name = "跨站", Path = new[] { 1, 0, 2 } }));
        Ledger.Invest(Investment.Purchase(Read(), 1, 0, 1, 0));
        Next(15);
        var served = Read().Land.Region.Towns[0];
        int oldDays = served.ServiceDays;
        Ledger.Invest(Investment.Assign(Read(), StoreStation.GetDayCounter(), 1, 1, 2));
        var skipped = new Traffic(Read(), StoreStation.GetDayCounter());
        var calls = skipped.ServiceAreas();
        Check(skipped.Dispatch && skipped.Through > 0 && calls[0] != calls[1] && calls[1] == calls[2] && skipped.Stops[0].Requests == 0 &&
            skipped.Stops[0].Commuters == 0, "limited express bypass produces no local arrivals");
        Next(10);
        var isolated = Read().Land.Region.Towns[0];
        Check(isolated.Disconnected == 10 && isolated.ServiceDays == oldDays && isolated.Residents < served.Residents,
            "bypassed city loses residents even while through ships continue");
        Ledger.Invest(Investment.Assign(Read(), StoreStation.GetDayCounter(), 1, 1, 0));
        Next(14);
        Check(Read().Land.Region.Towns[0].Disconnected == 0, "restoring local calls ends skipped station decline");

        Reset(3, 173);
        const string old = "7|2110000000|0,1,1,2,2,24,1,112,12,1,2,0|1,1,1,2,2,34,1,112,17,1,2,0|2,5,5|112,112,112,100,100,100,100,100,100,100|P0,1,1,0,100|FAAAAAAAAAA|V2,2;L1,1,2,0,0,0,干线,102;S1,0,0,0,0,0,0|H2|D1,0,197,78,0,0,0,0,0,0:1:112:1:2:0:0:0,1:1:112:1:2:0:0:0|D2,5,200,106,0,0,0,0,0,0:1:112:1:2:0:0:0,1:1:112:1:2:0:0:0";
        Put(old);
        var legacy = Read();
        Check(Pop(0) == 21700 && legacy.Land.Region.Week.Count == 0 && legacy.Fleet.Ships.Count == 1 &&
              legacy.History.Days.Sum(d => d.Paid) == 63 && State() == old && Cash() == 173,
              "v0.7 occupied residences, fleet and historical reports load read-only");
        Ledger.Invest(Investment.Assign(legacy, 3, 1, 1, 0));
        Check(Pop(0) == 21700 && State().Contains("|C0|"), "upgrade transaction before settlement preserves legacy residents");
        sleep();
        var first = Read();
        Check(first.Land.Region.Week.Count == 1 && first.Land.Region.Trend(0).population == Pop(0) - 21700 &&
              first.History.Days.Count == 3 && first.Fleet.Ship(1).Days == 1,
              "first v0.8 night counts legacy tenants once and retains fleet records");
        string migrated = State();
        save();
        Reset(1, 500);
        sleep();
        Check(State() == null && Read().Land.Region.Week.Count == 0, "fresh slot has no synthetic city history");
        restore();
        sleep();
        Check(State() == migrated, "migration survives slot round trip and duplicate night");
        for (int level = 1; level <= 6; level++)
            Check(Cities.Level(Cities.People[level], Cities.Employment[level], Cities.Wealth[level]) == level,
                "city level threshold " + level);
        Check(Cities.Level(100000, 500, 140) == 1 && Cities.Level(100000, 60000, 20) == 1,
              "population alone cannot grant metropolis status");
        CheckRedevelopment(sleep, save, restore, old);
    }

    private static void CheckRedevelopment(Action sleep, Action save, Action restore, string legacy)
    {
        Ledger Read() => Ledger.Load(StoreStation.GetDayCounter());
        string Record() => ModHelper.GetModData(Ledger.ModId, Ledger.Key, null);
        int Cash() => PlayerStore.Instance.GetCash();
        void Blocked(Action attempt, string label)
        {
            string before = Record();
            int cash = Cash();
            try { attempt(); }
            catch (InvalidOperationException)
            {
                Check(Record() == before && cash == Cash(), label);
                return;
            }
            throw new Exception("not rejected: " + label);
        }

        Reset(3, 1000);
        ModHelper.SetModData(Ledger.ModId, Ledger.Key, legacy);
        Blocked(() => new Demolition(Read(), 3, 0), "unregistered legacy residents survive attempted demolition");
        sleep();
        int residents = Read().Land.Snapshot()[0].Population;
        int capacity = Read().Land.Region.Towns[0].HousingCapacity(0, 0);
        var quote = new Demolition(Read(), 3, 0);
        int cash = Cash();
        Check(quote.Cost == 5 && quote.CapacityLoss == 3200 && residents > capacity && quote.Displaced == residents - capacity,
            "after first settlement a legacy home can be cleared, with only the housing shortfall displaced");
        PlayerStore.Instance.playerCash = 0;
        Blocked(() => Ledger.Demolish(quote), "insufficient demolition funds preserve title, tenants and cash");
        PlayerStore.Instance.playerCash = cash;
        int rent = Read().History.Latest.Rent;
        Ledger.Demolish(quote);
        string clear = Record();
        Blocked(() => Ledger.Demolish(quote), "cannot charge a demolition twice");
        Blocked(() => new Demolition(Read(), 3, 0), "cannot demolish vacant land");
        save();
        restore();
        sleep();
        var vacant = Read();
        Check(Record() == clear && Cash() == cash - quote.Cost && vacant.Land.Plots[0].Owned &&
            vacant.Land.Plots[0].Use == Use.Land && vacant.Land.Plots[0].Occupancy == 0 &&
            vacant.Land.Snapshot()[0].Population == capacity && vacant.History.Latest.Rent == rent &&
            vacant.Land.Rent == 0, "teardown keeps title and past income across ES3 reload and duplicate sleep");
        Ledger.Develop(0, Use.Office);
        Blocked(() => new Demolition(Read(), 3, 0), "construction cannot be demolished for a refund");
        for (int day = 4; day <= 5; day++)
        {
            StoreStation.Instance.dayCounter = day;
            sleep();
        }
        var building = Read();
        var stale = new Demolition(building, 5, 0);
        int before = Cash();
        Ledger.Sell(0, building.Land.Sale(0));
        Blocked(() => Ledger.Demolish(stale), "changing ownership invalidates demolition quote");
        Blocked(() => new Demolition(Read(), 5, 0), "a sold office is no longer ours to clear");
        Ledger.Buy(0, Read().Land.Value(0));
        Check(Cash() < before && Read().Land.Plots[0].Complete, "resale and repurchase lose the spread and preserve the office");
        StoreStation.Instance.dayCounter++;
        Blocked(() => Ledger.Demolish(stale), "old demolition quote expires on a new day");
        int jobs = Read().Land.Snapshot()[0].Jobs;
        Ledger.Demolish(new Demolition(Read(), 6, 0));
        Check(Read().Land.Snapshot()[0].Jobs < jobs && Read().Land.Plots[0].Owned && Cash() < before,
            "rebuilt office can be cleared without generating cash or leaving phantom jobs");

        ResetClassic(1, 1000);
        int mine = Estate.PlotId(7, 0);
        Ledger.Buy(mine, Read().Land.Value(mine));
        Ledger.Develop(mine, Use.Refinery);
        for (int day = 1; day <= 3; day++)
        {
            StoreStation.Instance.dayCounter = day;
            sleep();
        }
        var refinery = new Demolition(Read(), 3, mine);
        int beforeClear = Cash();
        Check(Record().StartsWith("14|"), "specialty building starts in v14");
        Ledger.Demolish(refinery);
        Check(Record().StartsWith("13|") && Read().Land.Plots[mine].Use == Use.Land &&
            Read().Land.Plots[mine].Owned && Cash() == beforeClear - 13,
            "clearing the final specialty building preserves a readable v13 lot and rounds the fee up");
    }
}
