using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckGrowth()
    {
        var map = Network.Stations;
        var outer = map.Skip(10).ToArray();
        Check(map[0].Population == 9000 && map[0].Population < map[2].Population * 3 / 5 &&
              map[1].Jobs > map[1].Population && map[3].Population > map[0].Population &&
              outer.Count(s => s.Hub) == 3 && outer.Where(s => s.Hub).All(s => s.Population is >= 3800 and <= 4500) &&
              outer.Where(s => !s.Hub).All(s => s.Jobs < 600 && s.Prosperity < 25 && (s.Zone == "近郊"
                  ? s.Population is >= 800 and <= 1400 && s.LandPrice == 12
                  : s.Population is >= 220 and <= 580 && s.LandPrice == 6)),
            "new companies have employment hubs, three suburban junctions and inexpensive small stops");

        var original = Ledger.Decode(1, LegacyTracks.Empty);
        var fresh = Ledger.Decode(1, null);
        foreach (var source in new[] { original, fresh })
        {
            int price = source.Land.Value(0);
            source.Acquire(0, price);
            string raw = source.Encode();
            var plan = Ledger.Decode(1, raw).CopyForPlan();
            bool classic = source == original;
            Check(raw.StartsWith(classic ? "13|" : "16|") && raw.Contains("|C0|") && plan.Encode() == raw &&
                plan.Land.LandPrice(0) == (classic ? 62 : 34) && plan.Land.Snapshot()[0].Housing == (classic ? 20850 : 10400),
                $"purchase before settlement preserves geography, price and housing in forecasts, classic={classic}");
        }

        static void House(Ledger state, int station)
        {
            int lot = Estate.PlotId(station, 0);
            state.Acquire(lot, state.Land.Value(lot));
            state.StartProject(lot, Use.Housing);
        }

        const int far = 24;
        var north = Ledger.Decode(1, null);
        var route = Itinerary.NewLine(north.Fleet);
        route.Path = new[] { 1, 0, 2, 5, 20, 21, 22, 23, far, 25 };
        Investment.OpenItinerary(north, 1, route).Apply(north, false);
        Investment.Purchase(north, 1, 0, 1, 0).Apply(north, false);
        var before = new Traffic(north, 1);
        var bypass = north.CopyForPlan();
        bypass.Fleet.Ship(1).Class = 1;
        bypass.Fleet.Route(1).Express = 0b11111110;
        var isolated = Ledger.Decode(1, null);
        foreach (var state in new[] { north, bypass, isolated }) House(state, far);
        Check(before.Dispatch && before.Stops[far].Requests == 0 && before.Stops[far].ReachableJobs >= City.CommuterMarket &&
            new Traffic(north, 1).Demand == before.Demand, "sparse stop has reachable jobs but no riders before completion");
        for (int day = 1; day <= 30; day++)
        {
            DailySimulation.Advance(north, day);
            DailySimulation.Advance(bypass, day);
            DailySimulation.Advance(isolated, day);
            north = Ledger.Decode(day, north.Encode());
            if (day != 1) continue;
            var t = new Traffic(north, 2, analyze: true);
            Check(t.Dispatch && t.Stops[far].Entries == 1 && t.CommuteFlows.Any(f => f.Origin == far && f.Riders == 1) &&
                  t.Demand == t.Requested.Sum() && t.Stops.Sum(stop => stop.Requests) == 2 * t.Demand,
                "a home can start a real commute even when each individual destination rounded to zero");
        }
        var district = north.Land.Snapshot()[far];
        var skipped = new Traffic(bypass, 30);
        Check(district.Population > 1000 && district.Population < district.Housing &&
              skipped.Dispatch && !skipped.Stops[far].Active && skipped.Stops[far].Requests == 0 &&
              new[] { isolated, bypass }.All(s => s.Land.Region.Towns[far].Residents == map[far].Population &&
                  s.Land.Region.Towns[far].ServiceDays == 0 && s.Land.Rent == 0),
            "a served far suburb grows while unserved and bypassed homes earn no rent and attract no residents");
        var clear = new Demolition(north, 31, Estate.PlotId(far, 0));
        clear.Apply(north, 31);
        var after = Ledger.Decode(31, north.Encode()).Land.Snapshot()[far];
        Check(clear.CapacityLoss == 3200 && clear.Displaced > 0 && after.Population == after.Housing &&
            district.Population - after.Population == clear.Displaced, "new suburban housing floor survives demolition and reload");

        string encoded = north.Encode();
        var section = encoded.Split('|').Single(v => v.StartsWith("C"));
        foreach (int invalid in new[] { map[far].Population * 3 / 4 - 1, after.Housing + 1 })
        {
            var rows = section.Split(';');
            var fields = rows[far + 1].Split(',');
            fields[0] = invalid.ToString();
            rows[far + 1] = string.Join(",", fields);
            try
            {
                Ledger.Decode(31, encoded.Replace(section, string.Join(";", rows)));
                throw new Exception("accepted impossible population " + invalid);
            }
            catch (InvalidOperationException) { }
        }
        Check(north.Encode() == encoded, "v16 rejects residents below the new floor or above available housing");

        var town = new City(map[50]);
        foreach (var (population, limit) in new[] { (3999, 0), (4000, 1), (15999, 3), (16000, 4), (120000, 30) })
        {
            town.Residents = population;
            if (town.BuildingLimit != limit) throw new Exception("private supply at " + population);
        }
        town.Offices = 2;
        town.Residents = 1000;
        Check(town.BuildingLimit == 2, "municipal capacity scales with population and never erases completed projects");
    }
}
