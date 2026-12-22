using System;
using System.Diagnostics;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
#if !BASELINE
    private static void CheckForecast()
    {
        Reset(5, 10000);
        var empty = Forecast.Read(null, 5);
        Ledger.Build(0);
        var built = Forecast.Read(empty, 5);
        Check(empty != built && built.Today.Trips > 0 && empty.Today.Trips == 0, "build invalidates empty forecast");
        var offers = built.Options(false, 0);
        string State() => ModHelper.GetModData(Ledger.ModId, Ledger.Key, null);
        string raw = State();
        PlayerStore.Instance.playerCash = 0;
        Check(Forecast.Read(built, 5) == built && Investment.Recommend(offers, built.Today, 0)?.Cost is null or 0,
            "cash changes reuse traffic but recalculate affordability");
        var work = offers.Single(o => o.Nights > 0);
        try { Ledger.Invest(work); throw new Exception("accepted unaffordable work"); }
        catch (InvalidOperationException) { Check(State() == raw, "cash rechecked before accepting cached quote"); }
        PlayerStore.Instance.playerCash = 10000;
        Ledger.SetFrequency(0, 2);
        var changed = Forecast.Read(built, 5);
        Check(changed != built && changed.Today.Lines[0].Frequency == 2, "frequency change invalidates forecast");
        string after = State();
        try { Ledger.Invest(work); throw new Exception("accepted stale work"); }
        catch (InvalidOperationException) { Check(State() == after && PlayerStore.Instance.GetCash() == 10000, "cached stale quote rejected"); }
        StoreStation.Instance.dayCounter = 6;
        var weekend = Forecast.Read(changed, 6);
        Check(weekend != changed && weekend.Today.Weekend, "day change invalidates forecast");
        var next = weekend.TomorrowLand();
        Check(next == weekend.TomorrowLand() && next.Region.Week.Count == 1 && State() == after,
            "multiple city previews advance once on a copy");
        Ledger.Settle();
        var settled = Forecast.Read(weekend, 6);
        Check(settled != weekend && settled.State.Settled(6) &&
            settled.State.Land.Region.Trend(0) == next.Region.Trend(0), "forecast agrees with sleep and expires");
        Reset(6, 20);
        Check(Forecast.Read(settled, 6).Today.Trips == 0, "fresh slot cannot reuse prior traffic");
        ModHelper.SetModData(Ledger.ModId, Ledger.Key, "bad");
        try { Forecast.Read(settled, 6); throw new Exception("invalid save masked"); }
        catch (InvalidOperationException) { Check(State() == "bad", "corrupt save not masked by cache"); }
    }

#endif

    private static void RoutingFingerprint()
    {
        // v0.11.1 reference from exhaustive ride scans with DirectIndex disabled. Review any intentional model changes before updating.
        var rng = new Random(902);
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        void Add(int value) => hash.AppendData(BitConverter.GetBytes(value));
        for (int sample = 0; sample < 180; sample++)
        {
            Reset(501, 10000);
            var state = Ledger.Load(501);
            for (int i = 0; i < state.Levels.Length; i++) state.Levels[i] = rng.Next(3, 6);
            for (int i = 0; i < state.Lines.Length; i++)
            {
                state.OpenLine(i, 1);
                state.Lines[i].Grade = rng.Next(1, 5);
                state.Lines[i].Fare = rng.Next(5);
                state.Lines[i].Frequency = rng.Next(3);
            }
            foreach (var path in new[] { "1045236987", "4569387102", "9871045236" })
                state.Fleet.Routes.Add(new Itinerary { Id = state.Fleet.NextLine++, Name = path,
                    Path = path.Select(c => c - '0').ToArray(), Express = rng.Next(256)*2,
                    Limited = rng.Next(256)*2, Replace = rng.Next(2) == 0 });
            int n = rng.Next(6, 33);
            for (int j = 0; j < n; j++)
                state.Fleet.Ships.Add(new Vessel { Id = state.Fleet.NextShip++, Model = rng.Next(6), Line = rng.Next(1,4), Class = rng.Next(3) });
            state.Fleet.Validate(state, 501);
            var t = new Traffic(state, sample+1);
            Add(t.Demand); Add(t.Trips); Add(t.Transfers); Add(t.Through); Add(t.Diverted); Add(t.Payout);
            foreach (var s in t.Stops)
            {
                Add(s.Entries); Add(s.Exits); Add(s.Transfers); Add(s.Blocked);
                Add(s.Commuters); Add(s.Shoppers); Add(s.Tourists);
            }
            foreach (var f in t.Lines) { Add(f.Riders); Add(f.Revenue); Add(f.Blocked); }
            foreach (var r in t.Runs) { Add(r.Boardings); Add(r.Receipts); foreach (int u in r.Used) Add(u); }
        }
        Check(Convert.ToHexString(hash.GetHashAndReset()) == "40161186E50813455505DD116F45A3C5C5CE9E01CE54EDA4C1D3B4E03C5242C5",
            "180 mixed schedules match v0.11.1 exhaustive routing, fares, passengers and blocked resources (seed 902)");
    }

    private static void Benchmark()
    {
#if !BASELINE
        CheckForecast();
#endif
        RoutingFingerprint();
        foreach (bool busy in new[] { false, true })
        {
            Reset(501, 100000);
            var state = Ledger.Load(501);
            Array.Fill(state.Levels, busy ? 5 : 3);
            for (int i = 0; i < state.Lines.Length; i++)
            {
                state.OpenLine(i, 1);
                if (!busy) continue;
                state.Lines[i].Grade = 4;
                state.Lines[i].Fare = 0;
                state.Lines[i].Frequency = 2;
            }
            if (busy)
            {
                foreach (var c in state.Land.Region.Towns)
                {
                    c.Residents = 44000;
                    c.Jobs = 42000;
                    c.ServiceDays = 450;
                    c.Homes = 8;
                    c.Offices = 9;
                    c.Strength = 80;
                }
                state.Fleet.Routes.Add(new Itinerary { Id = 1, Name = "Bench", Path = new[] {1,0,4,5,2,3,6,9,8,7} });
                state.Fleet.NextLine++;
                for (int j = 0; j < 32; j++)
                    state.Fleet.Ships.Add(new Vessel { Id = state.Fleet.NextShip++, Model = 1, Line = 1 });
                state.Fleet.Validate(state, 501);
            }
            var first = new Traffic(state, 501);
            var expected = Investment.StationOptions(state, 501, 2);
            Console.WriteLine($"BENCH busy={busy} demand={first.Demand} trips={first.Trips} payout={first.Payout} options={string.Join(",",expected.Select(o => o.Result.Payout))}");
            int index = 0;
#if !BASELINE
            var view = new Forecast(state, 501);
            var cached = view.Options(true, 2);
            Check(ReferenceEquals(cached, view.Options(true, 2)) &&
                cached.Select(o => (o.Result.Payout, o.TomorrowRent)).SequenceEqual(expected.Select(o => (o.Result.Payout, o.TomorrowRent))) &&
                ReferenceEquals(view.Preview(0, 0), view.Preview(0, 0)), "repeat browsing reuses forecasts and preserves results");
            foreach (var option in cached)
            {
                var copy = state.CopyForPlan();
                option.Apply(copy, true);
                copy.Land.Advance(option.Result, 501);
                if (copy.Land.Rent != option.TomorrowRent) throw new Exception("rent preview mismatch");
            }
#endif
            int ReadRow(bool fresh)
            {
                int row = index++ % expected.Count;
#if BASELINE
                var baseline = new Traffic(state, 501);
                var options = Investment.StationOptions(state, 501, 2);
                var land = state.Land.Copy();
                land.Advance(baseline, 501);
                return options[row].Result.Payout - baseline.Payout + land.Rent;
#else
                var current = fresh ? new Forecast(state, 501) : view;
                return current.Options(true, 2)[row].Result.Payout - current.Today.Payout + current.TomorrowRent;
#endif
            }
            Measure("traffic", () => new Traffic(state, 501).Payout);
            Measure("open", () => ReadRow(true));
#if BASELINE
            Measure("browse", () => ReadRow(false));
#else
            Measure("browse", () => ReadRow(false), 10000);
#endif
        }
    }

    private static void Measure(string name, Func<int> run, int batch = 1)
    {
        int sum = 0;
        var samples = new double[50];
        for (int i = 0; i < 12; i++) run();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < samples.Length; i++)
        {
            long start = Stopwatch.GetTimestamp();
            for (int j = 0; j < batch; j++) sum += run();
            samples[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds / batch;
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Array.Sort(samples);
        Console.WriteLine($"BENCH {name} p50={samples[25]:F6}ms p95={samples[47]:F6}ms bytes={bytes/50/batch} sum={sum/batch}");
    }
}
