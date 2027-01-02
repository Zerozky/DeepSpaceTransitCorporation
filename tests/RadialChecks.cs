using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckRadial()
    {
        var positions = MapLayout.Stations;
        var midpoints = Network.Routes.Select(MapLayout.Midpoint).ToArray();
        Check(positions.Length == Network.Stations.Length && Network.Routes.Select((edge, i) =>
        {
            var a = positions[edge.A];
            var b = positions[edge.B];
            var oldA = Network.Stations[edge.A];
            var oldB = Network.Stations[edge.B];
            double Length(int dx, int dy) => Math.Sqrt(dx * dx + dy * dy);
            double oldLength = Length(oldB.X - oldA.X, oldB.Y - oldA.Y);
            double length = Length(b.x - a.x, b.y - a.y);
            var midpoint = midpoints[i];
            return 2 * midpoint.x == a.x + b.x && 2 * midpoint.y == a.y + b.y &&
                length > 1.2 * oldLength && Math.Abs(length - 26 * edge.Minutes) < (edge.B < 10 ? 30 : 2);
        }).All(ok => ok), "all 77 labels lie on longer tracks scaled to the standard voyage times");
        // Include the enlarged route frames, station artwork and planning
        // targets in the minimum-zoom clearance and clipping checks.
        Check(midpoints.Select((p, i) =>
            positions.All(s => Math.Abs(s.x - p.x) >= 106 || Math.Abs(s.y - p.y) >= 72) &&
            midpoints.Take(i).All(q => Math.Abs(q.x - p.x) >= 68 || Math.Abs(q.y - p.y) >= 51)).All(ok => ok) &&
            positions.Select((p, i) => positions.Take(i).All(q =>
                Math.Abs(q.x - p.x) >= 164 || Math.Abs(q.y - p.y) >= 65)).All(ok => ok) &&
            positions.All(p => p.x >= 82 && p.x + 82 <= MapLayout.Width && p.y >= 46 && p.y + 46 <= MapLayout.Height),
            "route labels and station targets clear each other and fit in the overview");
        int Roof(int id) => MapLayout.AboveTrack(TransitArt.Station(id, 6));
        const int half = MapLayout.HalfTarget, below = MapLayout.BelowTrack;
        Check(positions.Select((p, i) =>
            p.y >= Roof(i) && p.y + below <= MapLayout.Height &&
            positions.Take(i).Select((q, j) => Math.Abs(q.x - p.x) >= 2 * half ||
                p.y - q.y >= Roof(i) + below || q.y - p.y >= Roof(j) + below).All(ok => ok) &&
            midpoints.All(q => Math.Abs(q.x - p.x) >= half + 29 ||
                p.y - q.y >= Roof(i) + 21 || q.y - p.y >= below + 21)).All(ok => ok),
            "frameless station hit areas clear each other and route buttons at minimum zoom even with mature skylines");
        var landmarks = MapLayout.Landmarks.Where(l => l.Size > 0).ToArray();
        Check(landmarks.Length == 29 && Enum.GetValues<Celestial>().All(type => landmarks.Any(l => l.Symbol == type)) &&
            Enumerable.Range(0, positions.Length).Where(i => Specialty.At(i)?.Project == Use.Lab)
                .Select(i => MapLayout.Landmarks[i].Symbol).Distinct().Count() == 5,
            "all 17 kinds of scenery are represented and each research base has its own landmark");
        Check(landmarks.All(l =>
        {
            // Check the complete image, not the old fixed 80-unit icon.
            double r = l.Size / 2.0;
            return l.X >= r && l.Y >= r && l.X + r <= MapLayout.Width && l.Y + r <= MapLayout.Height &&
                positions.Select((p, i) => Math.Abs(l.X - p.x) >= r + half ||
                    l.Y + r <= p.y - Roof(i) || l.Y - r >= p.y + below).All(clear => clear) &&
                midpoints.All(p => Math.Abs(l.X - p.x) >= r + 34 || Math.Abs(l.Y - p.y) >= r + 26);
        }), "landmark bounds clear every mature platform, caption and zoomed route button");
        Check(landmarks.All(l => Network.Routes.All(edge =>
        {
            var a = positions[edge.A];
            var b = positions[edge.B];
            double dx = b.x - a.x, dy = b.y - a.y;
            double t = Math.Clamp(((l.X - a.x) * dx + (l.Y - a.y) * dy) / (dx * dx + dy * dy), 0, 1);
            double x = l.X - a.x - t * dx, y = l.Y - a.y - t * dy;
            double radius = l.Size / 2.0 + 24;
            return x * x + y * y >= radius * radius;
        })), "the visible discs leave room for the full selection halo along all 77 tracks");
        float zoomed = TransitPanel.MapPosition(-400, 120, 1.25f, 4775, 620);
        Check(zoomed == -530 && TransitPanel.MapPosition(zoomed, 120, .8f, 3820, 620) == -400 &&
            TransitPanel.MapPosition(-400, 120, .11f, 420, 620) == 0 &&
            TransitPanel.MapPosition(1599, -200, 1, 3800, 620) == 1590,
            "wheel zoom anchors the cursor, reverses, centers the overview and clamps edges");
        var corridor = Ledger.Decode(1, LegacyTracks.Empty);
        Array.Fill(corridor.Levels, 4);
        for (int i = 15; i <= 21; i++) corridor.OpenLegacyLine(i, 1);
        var fastLine = new Itinerary { Id = 1, Name = "接续", Path = new[] { 10, 11, 12, 13, 14, 15, 16 }, Express = 8 };
        corridor.Fleet.Routes.Add(fastLine);
        corridor.Fleet.Ships.Add(new Vessel { Id = 1, Model = 3, Line = 1, Class = 1 });
        var expressOnly = new Traffic(corridor, 1);
        Check(!expressOnly.Stops[12].Active && !expressOnly.Stops[13].Connection &&
            expressOnly.Lines[fastLine.Edge(2)].Capacity == expressOnly.Runs[0].Quota[2],
            "no automatic local service doubles an express ship's capacity");
        corridor.Fleet.Ships.Add(new Vessel { Id = 2, Model = 0, Line = 1,
            Span = ServiceSpan.Between(fastLine, 0, 3) });
        var mixed = new Traffic(corridor, 1);
        Check(mixed.Stops[13].Connection && !mixed.Stops[12].Connection &&
            mixed.Stops[13].TransferCost == 2 && mixed.LocalToFast > 0 && mixed.LocalToFast <= mixed.Transfers,
            "ordinary short-turn ships feed express services at served stops and count against transfers");
        corridor.Equipment[13] = Facility.Transfer;
        Check(new Traffic(corridor, 1).Stops[13].TransferCost == 0, "transfer facility stacks with timed connection");
        fastLine.Paused = true;
        var paused = new Traffic(corridor, 1);
        Check(!paused.Stops[13].Connection && paused.Stops[13].TransferCost == 3 && paused.LocalToFast == 0,
            "pausing express removes the connection but keeps transfer facilities");
        var all = Ledger.Decode(1, LegacyTracks.Empty);
        Array.Fill(all.Levels, 5);
        for (int i = 0; i < all.Lines.Length; i++)
        {
            all.OpenLegacyLine(i, 1);
            all.Lines[i].Grade = 3;
        }
        var stations = Network.ClassicStations;
        CheckStationLand();
        Check(stations.Max(s => s.Population) <= 1.15 * stations.Min(s => s.Population) &&
            stations.Max(s => s.Jobs) <= 1.2 * stations.Min(s => s.Jobs) &&
            Enumerable.Range(10, 62).Where(i => Network.Degree(i) == 3).SequenceEqual(new[] {14, 35, 54}),
            "legacy population distribution and three suburban junctions");
        int[] path = Enumerable.Range(10, 10).Reverse().Concat(new[] {4, 5, 6, 9}).Concat(Enumerable.Range(30, 10)).ToArray();
        all.Fleet.Routes.Add(new Itinerary { Name = "横贯", Id = 1, Path = path, Express = 1 << 19 });
        all.Fleet.Ships.Add(new Vessel { Id = 1, Model = 4, Line = 1, Class = 1 });
        all.Fleet.Routes.Add(new Itinerary { Name = "中央环线", Id = 2, Express = 84, Limited = 16, Path = new[] { 4, 5, 6, 3, 8, 7, 1, 0, 4 } });
        all.Fleet.Ships.Add(new Vessel { Id = 2, Model = 3, Line = 2 });
        all.Fleet.Ships.Add(new Vessel { Id = 3, Model = 1, Line = 1 });
        all.Fleet.NextLine = 3;
        all.Fleet.NextShip = 4;
        var t = new Traffic(all, 1);
        Check(t.Runs[1].Edges.Distinct().Count() == 8 && t.Runs[1].Boardings > 0, "closed ring serves all eight edges");
        Check(t.Dispatch && t.ServiceAreas().Distinct().Count() == 1 && t.Stops[35].Fast && !t.Stops[34].Fast,
            "24-stop express calls at the suburban junction and skips the previous station");
        var fast = new Outlook(t, 35, 86, t.Areas[35]);
        t.Stops[35].Fast = false;
        var slow = new Outlook(t, 35, 86, t.Areas[35]);
        Check(fast.Potential > slow.Potential && fast.TransportLimit > slow.TransportLimit,
            "express calls raise growth and carrying capacity at equal passenger flow");
        foreach (Use use in new[] { Use.Housing, Use.Office, Use.Mall, Use.Hotel, Use.Shop })
        {
            var land = new Estate(classic: true);
            foreach (var plot in land.Plots) { plot.Use = use; plot.Remaining = 1; plot.Owned = true; }
            land.AdvanceProperties(t, 1);
            int Occupancy(int id) => land.Plots[Estate.PlotId(id, 0)].Occupancy;
            int local = Occupancy(34), core = Occupancy(2), hub = Occupancy(35);
            Console.WriteLine($"{use} full build: suburban={local} core={core} junction={hub}");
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
            all.Lines.All(l => l.Count == 8), "77 corridors, 828 parcels and long fleet route survive daily reload");
        int Grow(bool calls)
        {
            var trial = Ledger.Decode(1, LegacyTracks.Empty);
            for (int i = 14; i <= 17; i++) trial.Levels[i] = 5;
            for (int i = 20; i <= 22; i++)
            {
                trial.OpenLegacyLine(i, 1);
                trial.Lines[i].Grade = 4;
            }
            trial.Fleet.Routes.Add(new Itinerary { Name = "区间", Id = 1, Path = new[] {14,15,16,17}, Express = calls ? 2 : 0 });
            trial.Fleet.Ships.Add(new Vessel { Id = 1, Model = 3, Line = 1, Class = 1 });
            trial.Fleet.Ships.Add(new Vessel { Id = 2, Model = 1, Line = 1 });
            trial.Fleet.NextLine = 2;
            trial.Fleet.NextShip = 3;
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

    private static void CheckStationLand()
    {
        int[] Cells(int station) => Enumerable.Range(0, Estate.Count(station)).Select(k => Estate.Cell(station, k)).ToArray();
        Check(Cells(2).SequenceEqual(new[] { 0, 1, 3, 4, 10, 11, 13, 14 }) &&
            Cells(0).Skip(8).SequenceEqual(new[] { 5, 6 }) && Estate.Count(10) == 12,
            "Central reserves four arms, New Hope reserves the east arm, ordinary stations have twelve lots");
        var land = new Estate();
        var seen = new bool[land.Plots.Length];
        for (int station = 0; station < Network.Stations.Length; station++)
        {
            var cells = Cells(station);
            if (cells.Length != 12 - 2 * Math.Max(0, Network.Degree(station) - 2) ||
                cells.Distinct().Count() != cells.Length || cells.Any(cell => (uint)cell >= 15 || cell % 5 == 2))
                throw new Exception("invalid station footprint " + station);
            for (int k = 0; k < cells.Length; k++)
            {
                int id = Estate.PlotId(station, k);
                if (seen[id] || (k < 8 && id != station * 8 + k) || land.Value(id) != land.LandPrice(station))
                    throw new Exception("duplicate or misplaced property " + id);
                seen[id] = true;
            }
        }
        Check(seen.Length == 828 && seen.All(v => v), "all 828 plots are unique, tradable and keep the 576 original IDs");

        string v10 = "10|" + new string('0', 72) + "|0,0,0|" + string.Join(",", Enumerable.Repeat("100", 72)) +
            "|P7,0,1,0,70|P575,1,3,1,0|F" + new string('A', 72) + "|V1,1|C0|H0";
        var state = Ledger.Decode(1, Ledger.Decode(1, v10).Encode());
        int extra = Estate.PlotId(10, 11);
        Check(state.Land.Plots[Estate.PlotId(71, 7)].Remaining == 1 && state.Land.Plots[7].Occupancy == 70 &&
            state.Land.Plots.Skip(576).All(p => !p.Owned && p.Use == Use.Land),
            "v10 sale and construction survive migration without awarding new parcels");
        try
        {
            Ledger.Decode(1, v10.Replace("P575,", "P576,"));
            throw new Exception("v10 accepted an out-of-range parcel");
        }
        catch (InvalidOperationException) { Check(true, "v10 cannot reference future parcels"); }

        var p = state.Land.Plots[extra];
        p.Owned = true;
        p.Use = Use.Housing;
        p.Remaining = 1;
        DailySimulation.Advance(state, 1);
        var restored = Ledger.Decode(1, state.Encode());
        Check(restored.Land.Snapshot()[10].Supply[(int)Use.Housing] == 1 && restored.Land.Plots[extra].Complete &&
            restored.Land.Rent == state.Land.Rent && DailySimulation.Advance(restored, 1) == null,
            "a new side parcel contributes to the right district and survives settlement replay");
        var change = restored.Land.Region.Week.Single();
        change.Jobs[10] = 12 * 4200;
        change.Prosperity[11] = 12 * 33;
        var peak = Ledger.Decode(1, restored.Encode()).Land.Region;
        Check(peak.Trend(10).jobs == 50400 && peak.Trend(11).prosperity == 396,
            "city reports support a full twelve-lot office or retail opening");
    }
}
