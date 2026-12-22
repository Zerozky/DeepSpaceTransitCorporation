using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckRadial()
    {
        float zoomed = TransitPanel.MapPosition(-400, 120, 1.25f, 4775, 620);
        Check(zoomed == -530 && TransitPanel.MapPosition(zoomed, 120, .8f, 3820, 620) == -400 &&
            TransitPanel.MapPosition(-400, 120, .11f, 420, 620) == 0 &&
            TransitPanel.MapPosition(1599, -200, 1, 3800, 620) == 1590,
            "wheel zoom anchors the cursor, reverses, centers the overview and clamps edges");
        var corridor = Ledger.Decode(1, null);
        Array.Fill(corridor.Levels, 4);
        for (int i = 15; i <= 21; i++) corridor.OpenLine(i, 1);
        var fastLine = new Itinerary { Id = 1, Name = "接续", Path = new[] { 10, 11, 12, 13, 14, 15, 16 }, Express = 8 };
        corridor.Fleet.Routes.Add(fastLine);
        corridor.Fleet.Ships.Add(new Vessel { Id = 1, Model = 3, Line = 1, Class = 1 });
        var mixed = new Traffic(corridor, 1);
        Check(mixed.Stops[13].Connection && !mixed.Stops[12].Connection &&
            mixed.Stops[13].TransferCost == 2 && mixed.LocalToFast > 0 && mixed.LocalToFast <= mixed.Transfers,
            "local feeders board express at served stops and count against transfers");
        corridor.Equipment[13] = Facility.Transfer;
        Check(new Traffic(corridor, 1).Stops[13].TransferCost == 0, "transfer facility stacks with timed connection");
        fastLine.Paused = true;
        var paused = new Traffic(corridor, 1);
        Check(!paused.Stops[13].Connection && paused.Stops[13].TransferCost == 3 && paused.LocalToFast == 0,
            "pausing express removes the connection but keeps transfer facilities");
        var all = Ledger.Decode(1, null);
        Array.Fill(all.Levels, 5);
        for (int i = 0; i < all.Lines.Length; i++)
        {
            all.OpenLine(i, 1);
            all.Lines[i].Grade = 3;
        }
        var stations = Network.Stations;
        Check(stations.Max(s => s.Population) <= 1.15 * stations.Min(s => s.Population) &&
            stations.Max(s => s.Jobs) <= 1.2 * stations.Min(s => s.Jobs) &&
            Enumerable.Range(10, 62).Where(i => Network.Degree(i) == 3).SequenceEqual(new[] {14, 35, 54}) &&
            stations.All(s => s.X >= 50 && s.X < 3770 && s.Y >= 40 && s.Y < 2720),
            "compact initial populations, three suburban junctions and reachable map bounds");
        int[] path = Enumerable.Range(10, 10).Reverse().Concat(new[] {4, 5, 6, 9}).Concat(Enumerable.Range(30, 10)).ToArray();
        all.Fleet.Routes.Add(new Itinerary { Name = "横贯", Id = 1, Path = path, Express = 1 << 19 });
        all.Fleet.Ships.Add(new Vessel { Id = 1, Model = 4, Line = 1, Class = 1 });
        all.Fleet.Routes.Add(new Itinerary { Name = "中央环线", Id = 2, Express = 84, Limited = 16, Path = new[] { 4, 5, 6, 3, 8, 7, 1, 0, 4 } });
        all.Fleet.Ships.Add(new Vessel { Id = 2, Model = 3, Line = 2 });
        all.Fleet.NextLine = all.Fleet.NextShip = 3;
        var t = new Traffic(all, 1);
        Check(t.Runs[1].Edges.Distinct().Count() == 8 && t.Runs[1].Boardings > 0, "closed ring serves all eight edges");
        Check(t.Dispatch && t.ServiceAreas().Distinct().Count() == 1 && t.Stops[35].Fast && !t.Stops[34].Fast,
            "24-stop express calls at the suburban junction and skips the previous station");
        foreach (var edge in Network.Routes)
        {
            var a = stations[edge.A];
            var b = stations[edge.B];
            int x = (a.X + b.X) / 2, y = (a.Y + b.Y) / 2;
            if (stations.Any(s => Math.Abs(x - s.X) < 66 && Math.Abs(y - s.Y) < 32))
                throw new Exception("station obscures corridor button " + edge.Name);
        }
        Check(true, "all corridor buttons clear station frames");
        var fast = new Outlook(t, 35, 86, t.Areas[35]);
        t.Stops[35].Fast = false;
        var slow = new Outlook(t, 35, 86, t.Areas[35]);
        Check(fast.Potential > slow.Potential && fast.TransportLimit > slow.TransportLimit,
            "express calls raise growth and carrying capacity at equal passenger flow");
        foreach (Use use in new[] { Use.Housing, Use.Office, Use.Mall, Use.Hotel, Use.Shop })
        {
            var land = new Estate();
            foreach (var plot in land.Plots) { plot.Use = use; plot.Remaining = 1; plot.Owned = true; }
            land.AdvanceProperties(t, 1);
            int Occupancy(int id) => land.Plots[id * Estate.PerStation].Occupancy;
            int local = Occupancy(34), core = Occupancy(2), hub = Occupancy(35);
            Console.WriteLine($"{use} eight lots: suburban={local} core={core} junction={hub}");
            Check(use == Use.Housing || use == Use.Shop ? local >= 80 && local > core + 40 :
                core >= 80 && hub >= 80 && hub > local + 40, $"location advantage for {use}");
        }
        foreach (var plot in all.Land.Plots) { plot.Owned = true; plot.Use = Use.Mall; plot.Remaining = 1; }
        for (int day = 1; day <= 8; day++)
        {
            DailySimulation.Advance(all, day);
            string record = all.Encode();
            all = Ledger.Decode(day, record);
            if (all.Encode() != record || DailySimulation.Advance(all, day) != null) throw new Exception("radial reload");
        }
        Check(all.Fleet.Route(2).Closed && all.Fleet.Route(1).Path.SequenceEqual(path) && all.Land.Plots.All(p => p.Complete) &&
            all.Lines.All(l => l.Count == 8), "77 corridors, 576 parcels and long fleet route survive daily reload");
        int Grow(bool calls)
        {
            var trial = Ledger.Decode(1, null);
            for (int i = 14; i <= 17; i++) trial.Levels[i] = 5;
            for (int i = 20; i <= 22; i++)
            {
                trial.OpenLine(i, 1);
                trial.Lines[i].Grade = 4;
            }
            trial.Fleet.Routes.Add(new Itinerary { Name = "区间", Id = 1, Path = new[] {14,15,16,17}, Express = calls ? 2 : 0 });
            trial.Fleet.Ships.Add(new Vessel { Id = 1, Model = 3, Line = 1, Class = 1 });
            trial.Fleet.NextLine = trial.Fleet.NextShip = 2;
            for (int day = 1; day <= 90; day++) DailySimulation.Advance(trial, day);
            return trial.Land.Region.Towns[15].Residents;
        }
        int bypass = Grow(false), served = Grow(true);
        Check(served > bypass, $"90 nights at Wind Valley with local service: express bypass {bypass}, call {served}");
        const string old = "4|0000000000|0,0,0|100,100,100,100,100,100,100,100,100,100|P39,1,3,1,0";
        var migrated = Ledger.Decode(1, Ledger.Decode(1, old).Encode());
        Check(migrated.Land.Plots[9 * 8 + 3].Remaining == 1 && !migrated.Land.Plots[39].Owned,
            "old parcel 39 remains at station 9, parcel D");
    }
}
