using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckSpecialties(Action sleep, Action save, Action restore)
    {
        const int day = 2;
        Reset(day, 5000);
        static bool InvalidRecord(string record)
        {
            try { Ledger.Decode(day, record); return false; }
            catch (InvalidOperationException) { return true; }
        }
        int[] sites = Enumerable.Range(0, Network.Stations.Length).Where(i => Specialty.At(i) != null).ToArray();
        Check(sites.Length == 22 && sites.GroupBy(i => Specialty.At(i).Index).OrderBy(g => g.Key)
              .Select(g => g.Count()).SequenceEqual(new[] { 6, 5, 6, 5 }) &&
              Enumerable.Range(0, Network.Stations.Length).All(i => Enum.GetValues<Use>()
                  .Count(u => Specialty.Available(i, u)) == (Specialty.At(i) == null ? 5 : 6)),
              "22 specialized stations each offer exactly one additional project; the other 50 retain five");
        foreach (int station in sites)
        {
            var (x, y) = MapLayout.Landmarks[station];
            if (x < 40 || y < 40 || x + 40 > MapLayout.Width || y + 40 > MapLayout.Height ||
                MapLayout.Stations.Any(p => Math.Abs(x - p.x) < MapLayout.HalfTarget + 40 &&
                    y + 40 > p.y - 92 && y - 40 < p.y + MapLayout.BelowTrack))
                throw new Exception("landmark overlaps a station at " + station);
            var specialty = Specialty.At(station);
            var state = Ledger.Decode(day, null);
            int track = Array.FindIndex(Network.Routes, r => r.Other(station) >= 0);
            state.OpenLegacyLine(track, day);
            int id = Estate.PlotId(station, 0);
            var flow = new Traffic(state, day);
            var options = Investment.StationOptions(state, day, station);
            var bus = options.Single(o => o.Name == Infrastructure.Facilities.Single(f => f.Kind == Facility.Bus).Name);
            var item = options.Single(o => o.Name == specialty.Upgrade.Name);
            if (bus.Result.Demand <= flow.Demand || bus.Result.Lines[track].Capacity != flow.Lines[track].Capacity ||
                bus.Result.Maintenance != flow.Maintenance + 2 || bus.Cost != 120 || bus.Result.Runs.Count != flow.Runs.Count)
                throw new Exception("feeder bus at " + station);
            if (item.Result.Maintenance != flow.Maintenance + 3 || item.Cost != specialty.Upgrade.Price ||
                item.Result.Requested[specialty.Purpose] <= flow.Requested[specialty.Purpose] ||
                Enumerable.Range(0, 3).Any(i => i != specialty.Purpose && item.Result.Requested[i] != flow.Requested[i]))
                throw new Exception("industry trips at " + station);
            item.Apply(state, false);
            if (state.Equipment[station] != Facility.Special || Infrastructure.Used(state.Equipment[station]) != 1 ||
                Investment.StationOptions(state, day, station).Any(o => o.Name == bus.Name))
                throw new Exception("slot at " + station);
            var plot = state.Land.Plots[id];
            plot.Owned = true;
            plot.Use = specialty.Project;
            plot.Remaining = plot.Project.Nights;
            string record = state.Encode();
            var wrong = specialty.Project == Use.Refinery ? Use.Lab : Use.Refinery;
            string marker = $"|P{id},1,{(int)specialty.Project},";
            if (!record.StartsWith("14|") || !record.Contains(marker) ||
                !InvalidRecord(record.Replace(marker, $"|P{id},1,{(int)wrong},")) ||
                InvalidRecord(record))
                throw new Exception("station restrictions at " + station);
            for (int d = day; d < day + 5; d++)
            {
                state = Ledger.Decode(d, record);
                var plan = new Traffic(state, d);
                var report = DailySimulation.Advance(state, d);
                record = state.Encode();
                if (report.Paid != plan.Payout || Ledger.Decode(d, record).Encode() != record ||
                    DailySimulation.Advance(state, d) != null || state.Encode() != record)
                    throw new Exception("overnight at " + station + " on " + d);
            }
            var ready = state.Land.Plots[id];
            if (!ready.Complete || ready.Occupancy <= 0 || state.Land.Rent <= 0 || ready.Use != specialty.Project)
                throw new Exception("rent at " + station);
        }
        Check(true, "22 sites · feeder demand without free seats, purpose-specific traffic, capacity, construction and five reloads each");

        var legacy = Ledger.Decode(day, null);
        legacy.OpenLegacyLine(0, day);
        string feederName = Infrastructure.Facilities.Single(f => f.Kind == Facility.Bus).Name;
        var busOnly = Investment.StationOptions(legacy, day, 0).Single(x => x.Name == feederName);
        busOnly.Apply(legacy, false);
        string feeder = legacy.Encode();
        Check(feeder.Contains("|F20") && Ledger.Decode(day, feeder).Equipment[0] == Facility.Bus &&
              InvalidRecord(feeder.Replace("|F20", "|F40")) && InvalidRecord(feeder.Replace("|F20", "|F80")) &&
              InvalidRecord(feeder.Replace("|F20", "|F21")) && InvalidRecord(feeder.Replace("|F20", "|Fzz")),
              "ordinary stops reject specialty-only, unknown, over-capacity and malformed facilities");
        var remove = Investment.StationOptions(legacy, day, 0).Single(x => x.Cost == 0);
        remove.Apply(legacy, false);
        Check(legacy.Equipment[0] == 0 && legacy.Encode().StartsWith("13|"),
            "removing the last extended facility restores v13 serialization when no other extensions remain");

        foreach (int station in new[] { 7, 3, 6, 5 })
        {
            Reset(day, 5000);
            var state = Ledger.Decode(day, null);
            int edge = Array.FindIndex(Network.Routes, r => r.Other(station) >= 0);
            state.OpenLegacyLine(edge, day);
            ModHelper.SetModData(Ledger.ModId, Ledger.Key, state.Encode());
            var specialty = Specialty.At(station);
            int id = Estate.PlotId(station, 0);
            int price = state.Land.Value(id);
            Ledger.Buy(id, price);
            string before = Ledger.Load(day).Encode();
            bool rejected = false;
            try { Ledger.Develop(id, specialty.Project == Use.Refinery ? Use.Resort : Use.Refinery); }
            catch (InvalidOperationException) { rejected = true; }
            if (!rejected || PlayerStore.Instance.GetCash() != 5000 - price || Ledger.Load(day).Encode() != before)
                throw new Exception("cross-industry purchase " + station);
            Ledger.Develop(id, specialty.Project);
            var building = Ledger.Load(day);
            var expansion = Investment.StationOptions(building, day, station).Single(x => x.Name == specialty.Upgrade.Name);
            Ledger.Invest(expansion);
            int cash = PlayerStore.Instance.GetCash();
            save();
            restore();
            var after = Ledger.Load(day);
            if (cash != 5000 - price - Estate.Catalog[(int)specialty.Project].Cost - expansion.Cost ||
                after.Land.Plots[id].Use != specialty.Project || after.Equipment[station] != Facility.Special)
                throw new Exception("price or persistence at " + station);
            sleep();
            save();
            restore();
            string result = Ledger.Load(day).Encode();
            sleep();
            Check(Ledger.Load(day).Encode() == result && PlayerStore.Instance.GetCash() == cash + expansion.Result.Payout,
                specialty.Project + " · isolated ES3 land, construction, station facility and one-time payment");
        }
    }
}
