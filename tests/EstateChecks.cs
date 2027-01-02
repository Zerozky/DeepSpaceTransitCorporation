using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckEstateRent()
    {
        const int central = 2, outer = 13;
        var hotel = Estate.Catalog[(int)Use.Hotel];
        var land = new Estate();
        foreach (int id in new[] { central, outer })
        {
            var plot = land.Plots[Estate.PlotId(id, 0)];
            plot.Use = Use.Hotel;
            plot.Owned = true;
            plot.Occupancy = 100;
            var city = land.Region.Towns[id];
            city.ServiceDays = 7;
            city.Strength = 100;
            city.Prosperity += 50;
        }
        Check(land.Rent == 2 * hotel.NetAt(100, 100), "first seven served days retain base rent");

        land.Region.Towns[central].ServiceDays = 57;
        land.Region.Towns[outer].ServiceDays = 57;
        Check(land.DistrictRent(central) == 60 && hotel.MaintenanceAt(76) == 16 && land.DistrictRent(outer) < land.DistrictRent(central) &&
            land.DistrictRent(outer) > hotel.NetAt(100, 100), "mature markets reward expensive central locations");
        var centralPlot = land.Plots[Estate.PlotId(central, 0)];
        centralPlot.Owned = false;
        Check(land.DistrictRent(central) == 0 && land.Snapshot()[central].Visitors == 100,
            "selling a mature property transfers the rent and preserves its local impact");

        string legacy = "11|" + new string('0', Network.Stations.Length) + "|1,14,14|" +
            string.Join(",", Enumerable.Repeat("100", Network.Stations.Length)) +
            "|P16,1,4,0,100|F" + new string('A', Network.Stations.Length) +
            "|V1,1|C0|H1|D1,14,0,0,0,0,0,0,0";
        var state = Ledger.Decode(2, legacy);
        var unserved = state.CopyForPlan();
        DailySimulation.Advance(unserved, 119);
        Check(unserved.Land.RentRate(central) == Estate.BaseRentRate && unserved.Land.Region.Towns[central].ServiceDays == 0,
            "skipping to day 119 without served trips earns no location premium");

        state.OpenLegacyLine(1, 2);
        state.Levels[central] = 3;
        state.OpenLegacyLine(2, 2);
        for (int day = 2; day <= 26; day++) DailySimulation.Advance(state, day);
        int matureRate = state.Land.RentRate(central);
        Check(matureRate > 100 && state.Land.Rent > hotel.NetAt(100, 100) && state.History.Days[0].Rent == 14,
            "actual traffic grows rent and preserves a legacy daily receipt");

        string before = state.Encode();
        const int dayBeforeDisconnection = 27;
        var preview = new Forecast(state, dayBeforeDisconnection);
        var plan = Investment.Expand(state, dayBeforeDisconnection, central);
        var expanded = state.CopyForPlan();
        plan.Apply(expanded, true);
        DailySimulation.Advance(expanded, dayBeforeDisconnection);
        Check(plan.TomorrowRent == expanded.Land.Rent && before == state.Encode(),
            "investment forecast includes local market growth and leaves its source untouched");
        int tonight = preview.Today.Rent, tomorrow = preview.TomorrowRent;
        DailySimulation.Advance(state, dayBeforeDisconnection);
        var reloaded = Ledger.Decode(dayBeforeDisconnection, state.Encode());
        Check(tonight == reloaded.History.Latest.Rent && tomorrow == reloaded.Land.Rent &&
            DailySimulation.Advance(reloaded, dayBeforeDisconnection) == null,
            "mature rent matches both forecasts, survives reload and settles once");

        foreach (var line in reloaded.Lines) line.Running = false;
        for (int day = 28; day <= 54; day++) DailySimulation.Advance(reloaded, day);
        Check(reloaded.Land.RentRate(central) == Estate.BaseRentRate && reloaded.Land.Rent < tomorrow,
            "sustained disconnection erodes the location premium");

        Check(Estate.MaxDailyRent(11) == Estate.PlotCount(11) * 14 &&
            Estate.MaxDailyRent(13) == Estate.PlotCount(13) * 71, "rent validation preserves the historical and current ceilings");
        CheckEstateMarkets();
        CheckProjectOpenings();
    }

    private static void CheckEstateMarkets()
    {
        foreach (int station in Enumerable.Range(0, Network.Stations.Length))
        {
            var projects = Enum.GetValues<Use>().Where(u => Estate.Recommended(station, u)).ToArray();
            var spec = Specialty.At(station);
            if (projects.Length != (spec == null ? 2 : 3) || projects.Any(u => !Specialty.Available(station, u)) ||
                (spec != null && !projects.Contains(spec.Project)) || string.IsNullOrWhiteSpace(Estate.Guidance(station)))
                throw new Exception("invalid market guidance at " + station);
        }
        Check(Estate.Recommended(0, Use.Housing) && Estate.Recommended(10, Use.Housing) &&
            new[] { 2, 3, 14, 35, 54 }.All(i => Estate.Recommended(i, Use.Mall) && Estate.Recommended(i, Use.Office)),
            "72 market profiles include exclusive projects, homes in New Hope and offices and malls in commercial centers");

        int Occupancy(Use use, int count, int homes = 0, bool served = true)
        {
            var state = Ledger.Decode(1, null);
            if (served) Investment.FirstService(state, 1).Apply(state, false);
            state.Land.Region.Towns[0].Homes = homes;
            for (int i = 0; i < count; i++)
            {
                int id = Estate.PlotId(0, i);
                state.Land.Plots[id].Owned = true;
                state.StartProject(id, use);
            }
            for (int day = 1; day <= Estate.Catalog[(int)use].Nights; day++) DailySimulation.Advance(state, day);
            return state.Land.Plots.Where(p => p.Complete).Select(p => p.Occupancy).Distinct().Single();
        }
        int home = Occupancy(Use.Housing, 1), four = Occupancy(Use.Housing, 4), full = Occupancy(Use.Housing, Estate.Count(0));
        int shop = Occupancy(Use.Shop, 1), mall = Occupancy(Use.Mall, 1), isolated = Occupancy(Use.Housing, 1, served: false);
        Check(home > shop && shop > mall && home > four && four > full && full < 30 &&
            Occupancy(Use.Housing, 4, 4) < four && isolated < home,
            "New Hope homes benefit from service, compete with private and simultaneous projects and outperform retail");
        Console.WriteLine($"New Hope opening occupancy: 1/4/all homes={home}/{four}/{full}, shop={shop}, mall={mall}, isolated home={isolated}");

        var legacy = Ledger.Decode(1, null);
        Investment.FirstService(legacy, 1).Apply(legacy, false);
        legacy.Land.Plots[0] = new Plot { Owned = true, Use = Use.Housing, Occupancy = 27 };
        legacy.Land.Plots[1] = new Plot { Owned = true, Use = Use.Mall, Occupancy = 100 };
        DailySimulation.Advance(legacy, 1);
        var loaded = Ledger.Decode(2, legacy.Encode());
        var plots = loaded.Land.Plots;
        DailySimulation.Advance(loaded, 2);
        Check(plots[0].Occupancy == 51 && plots[1].Occupancy == 76,
            "existing leases approach the new market at twelve points a night across reload");

        for (int day = 3; day <= 140; day++) DailySimulation.Advance(loaded, day);
        var saturated = loaded.Land.Region.Towns[0];
        saturated.Offices = saturated.Shops = saturated.Hotels = saturated.Remaining = 0;
        saturated.Construction = Use.Land;
        saturated.Homes = 20;
        saturated.Residents = Cities.MaxResidents;
        loaded = Ledger.Decode(141, loaded.Encode());
        var quote = new Demolition(loaded, 141, 0);
        quote.Apply(loaded, 141);
        var rebuild = new Forecast(loaded, 141);
        Check(quote.CapacityLoss == 0 && quote.Displaced == 0 && loaded.Land.Snapshot()[0].Population == Cities.MaxResidents &&
            !rebuild.TryOpening(0, Use.Housing, out _) && rebuild.TryOpening(0, Use.Housing, out var capped) &&
            capped.Housing == 0 && capped.Residents == 0,
            "surplus private homes preserve the population cap and rebuilding quotes no extra capacity");
    }

    private static void CheckProjectOpenings()
    {
        foreach (var (station, use) in new[] { (0, Use.Housing), (2, Use.Mall), (7, Use.Refinery), (6, Use.Resort) })
        foreach (bool settled in new[] { false, true })
        {
            const int day = 5;
            var source = Ledger.Decode(day, null);
            if (station == 0) Investment.FirstService(source, day).Apply(source, false);
            else source.OpenLegacyLine(Array.FindIndex(Network.Routes, r => r.Other(station) >= 0), day);
            int id = Estate.PlotId(station, 0);
            source.Land.Plots[id].Owned = true;
            if (settled) DailySimulation.Advance(source, day);
            string record = source.Encode();
            var forecast = new Forecast(source, day);
            int waits = 0;
            OpeningForecast preview;
            while (!forecast.TryOpening(id, use, out preview))
                if (++waits > 4) throw new Exception("opening preview stalled");
            if (!forecast.TryOpening(id, use, out var repeat) || !repeat.Equals(preview))
                throw new Exception("opening preview not reused");
            if (record != source.Encode()) throw new Exception("opening preview mutated source");
            var control = Ledger.Decode(day, record);
            var trial = Ledger.Decode(day, record);
            trial.StartProject(id, use);
            int d = day;
            while (!trial.Land.Plots[id].Complete)
            {
                DailySimulation.Advance(control, d);
                DailySimulation.Advance(trial, d);
                trial = Ledger.Decode(d, trial.Encode());
                if (++d > day + 4) throw new Exception("construction stalled");
            }
            var before = new Traffic(control, d);
            var after = new Traffic(trial, d);
            if (preview.Occupancy != trial.Land.Plots[id].Occupancy || preview.NetRent != after.Rent ||
                preview.Housing != after.Areas[station].Housing - before.Areas[station].Housing ||
                preview.Residents != after.Areas[station].Population - before.Areas[station].Population ||
                preview.Trips != (after.Dispatch ? after.Trips : 0) - (before.Dispatch ? before.Trips : 0) ||
                preview.Payout != after.Payout - before.Payout) throw new Exception("opening mismatch " + use);
        }
        var starter = Ledger.Decode(1, null);
        Investment.FirstService(starter, 1).Apply(starter, false);
        starter.Land.Plots[0].Owned = true;
        var first = new Forecast(starter, 1);
        if (first.TryOpening(0, Use.Housing, out _) || !first.TryOpening(0, Use.Housing, out var home) ||
            !first.TryOpening(0, Use.Shop, out _)) throw new Exception("shared first rent morning");
        Check(home.Housing == 3200 && home.Residents > 0 && home.Residents < home.Housing && home.Trips > 0 && home.Payout > 0,
            "first rent morning vs vacant lot across 1–3 nights, weekends, settled days and reloads");
        Console.WriteLine($"New Hope home vs vacant: residents={home.Residents}, trips={home.Trips}, rent={home.NetRent}, payout={home.Payout}");
    }
}
