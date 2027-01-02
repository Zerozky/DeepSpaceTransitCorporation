using System;
using System.Collections.Generic;
using System.Linq;
using DeepSpaceTransit;

// Fixed investments from day one. Use the same orders on the original map
// and the new map. Every observation includes a reload and a duplicate night.
internal static class GrowthReplay
{
    private static readonly int[] West = { 2, 0, 1, 50, 51, 52 };
    private static readonly int[] Ring = { 1, 0, 2, 3, 6, 5 };
    private static readonly int[] Rural = { 10, 11, 12, 13, 14, 15 };

    internal static Ledger Open(int[] path, int ships, int model, string record, out int capital)
    {
        var state = Ledger.Decode(1, record);
        var line = Itinerary.NewLine(state.Fleet);
        line.Path = path;
        var build = Investment.OpenItinerary(state, 1, line);
        build.Apply(state, false);
        var buy = Investment.Purchase(state, 1, model, 1, 0, ships);
        buy.Apply(state, false);
        capital = build.Cost + buy.Cost;
        return state;
    }

    internal static int BuildHome(Ledger state, int station, int slot = 0)
    {
        int id = Estate.PlotId(station, slot), cost = state.Land.Value(id);
        if (!state.Acquire(id, cost)) throw new Exception("Duplicate lot");
        return cost + state.StartProject(id, Use.Housing);
    }

    private sealed class Result
    {
        internal int Day22, Trips22, Rent22, Month, Peak, Back, Halted;
        internal int WeekPopulation, MonthPopulation, EndPopulation, WeekRent;
    }

    private static Result Observe(string name, int[] path, int ships, int model, string record, params int[] homes)
    {
        var s = Open(path, ships, model, record, out int capital);
        foreach (int station in homes) capital += BuildHome(s, station);
        var result = new Result();
        int total = 0, focus = path[3];
        for (int day = 1; day <= 90; day++)
        {
            var plan = new Traffic(s, day);
            var report = DailySimulation.Advance(s, day);
            string saved = s.Encode();
            s = Ledger.Decode(day, saved);
            var after = s.Land.Snapshot();
            var change = s.Land.Region.Week.Last();
            if (plan.Payout != report.Paid || DailySimulation.Advance(s, day) != null || s.Encode() != saved ||
                change.Internal.Sum() != 0 || after.Sum(a => a.Population) > Cities.SystemLimit ||
                plan.Demand != plan.Requested.Sum() || plan.Stops.Sum(stop => stop.Requests) != 2 * plan.Demand ||
                plan.Trips != plan.Served.Sum() || plan.Missed < 0 ||
                after.Where((a, i) => a.Population > a.Housing ||
                    a.Population != plan.Areas[i].Population + change.Population[i]).Any())
                throw new Exception($"{name} day {day} forecast, migration or reload");
            total += report.Paid;
            if (result.Back == 0 && total >= capital) result.Back = day;
            if (report.Shortfall > 0) result.Halted++;
            int population = after[focus].Population;
            if (day <= 7) result.WeekRent += report.Rent;
            if (day == 7) result.WeekPopulation = population;
            if (day == 22)
            {
                result.Day22 = report.Paid;
                result.Trips22 = report.Trips;
                result.Rent22 = report.Rent;
            }
            if (day <= 30) result.Peak = Math.Max(result.Peak, report.Paid);
            if (day == 30) { result.Month = total; result.MonthPopulation = population; }
            result.EndPopulation = population;
        }
        Console.WriteLine($"{name} cost={capital} day22={result.Day22} trips22={result.Trips22} rent22={result.Rent22} " +
            $"paid30={result.Month} peak30={result.Peak} " +
            $"back={result.Back} halted90={result.Halted} station={focus} residents7/30/90=" +
            $"{result.WeekPopulation}/{result.MonthPopulation}/{result.EndPopulation} rent7={result.WeekRent}");
        return result;
    }

    internal static void Run()
    {
        var old = Observe("west-old", West, 2, 1, LegacyTracks.Empty);
        var line = Observe("west", West, 2, 1, null);
        var town = Observe("west-homes", West, 2, 1, null, 50, 51, 52);
        var ringOld = Observe("ring-old", Ring, 2, 1, LegacyTracks.Empty);
        var ring = Observe("ring", Ring, 2, 1, null);
        var rural = Observe("rural", Rural, 1, 0, null);
        var excess = Observe("west-excess", West, 6, 1, null);
        if (line.Month >= old.Month / 3 || line.Halted > 0 || line.Back <= 30 ||
            town.Month <= line.Month * 2 || town.Back == 0 || town.Back >= line.Back ||
            town.Trips22 <= line.Trips22 || town.Day22 - town.Rent22 <= line.Day22 ||
            town.WeekPopulation < line.WeekPopulation + 1000 || town.MonthPopulation < 3500 ||
            town.EndPopulation > 4690 || line.EndPopulation > 1490 || town.WeekRent == 0 ||
            ring.Month >= ringOld.Month / 2 || ring.Month <= line.Month || ring.Peak >= 200 ||
            rural.Halted != 90 || rural.Month != 0 || excess.Halted != 90)
            throw new Exception("Six-stop opening balance outside expected range");
    }

    // Enumerate each simple path once, starting at the lower-numbered end.
    // Hold the route, stopping pattern and investment fixed for a full month.
    internal static void Sweep()
    {
        var paths = new List<int[]>();
        void Visit(int[] path)
        {
            if (path.Length == 6)
            {
                if (path[0] < path[5]) paths.Add(path);
                return;
            }
            foreach (var route in Network.Routes)
            {
                int to = route.Other(path.Last());
                if (to >= 0 && !path.Contains(to)) Visit(path.Append(to).ToArray());
            }
        }
        for (int i = 0; i < Network.Stations.Length; i++) Visit(new[] { i });
        foreach (string record in new[] { LegacyTracks.Empty, null })
        foreach (int ships in new[] { 1, 2, 4 })
        {
            int peak = 0, month = 0, served = 0;
            int[] best = Array.Empty<int>();
            foreach (var path in paths)
            {
                var s = Open(path, ships, 1, record, out _);
                int sum = 0;
                bool continuous = true;
                for (int day = 1; day <= 30; day++)
                {
                    var report = DailySimulation.Advance(s, day);
                    continuous &= report.Shortfall == 0;
                    sum += report.Paid;
                    peak = Math.Max(peak, report.Paid);
                }
                if (continuous) served++;
                if (sum > month) { month = sum; best = path; }
            }
            Console.WriteLine($"classic={record != null} ships={ships} uninterrupted={served}/{paths.Count} " +
                $"peak={peak} best30={month} route={string.Join("-", best)}");
        }
    }
}
