using System;
using System.Buffers.Binary;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckArt()
    {
        Check(Enumerable.Range(1, Itinerary.MaxStops - 1).All(n =>
            Enumerable.Range(0, n).All(i =>
            {
                int start = TransitPanel.StripWindow(n, i);
                return start >= 0 && start <= i && i < start + 3 && start + Math.Min(n, 3) <= n;
            })), "fleet diagram can reach every segment up to a 31-stop loop");
        Check(Enumerable.Range(1, Itinerary.MaxStops - 1).All(n =>
        {
            int end = Math.Max(0, n - 3);
            return TransitPanel.Roll(n, 0, 1) == Math.Min(1, end) &&
                   TransitPanel.Roll(n, end, 3) == end && TransitPanel.Roll(n, 0, -1) == 0 &&
                   TransitPanel.Roll(n, end, -0.1f) == Math.Max(0, end - 1);
        }), "wheel movement steps through the route, works on a touchpad and clamps at each end");
        Check(TransitPanel.Pressure(320, 30, 1000) == 35 && TransitPanel.Pressure(1000, 30, 1000) == 103 &&
            TransitPanel.Pressure(1000, 200, 1000) == 120 && TransitPanel.Pressure(0, 0, 0) < 0,
            "congestion reports demand relative to shared capacity, with no divide by zero");
        Check(Enumerable.Range(1, 4).Select(RailArt.Style).SequenceEqual(new[] { RailStyle.Single,
            RailStyle.Double, RailStyle.Quad, RailStyle.Express }), "station map and dispatch share the actual four track grades");
        bool separated = TransitPanel.Inbound != TransitPanel.Outbound;
        foreach (float zoom in new[] { .05f, .1f, .3f, .36f, .52f, 1f, 2f })
        foreach (int count in new[] { 1, 500, 10000 })
        {
            var a = TransitPanel.FlowStripe(count, 10000, zoom, false);
            var b = TransitPanel.FlowStripe(10000, 10000, zoom, true);
            separated &= a.offset < 0 && b.offset > 0 && a.width <= b.width && a.width * zoom >= 1.3f &&
                (b.offset - a.offset - .5f * (a.width + b.width)) * zoom >= 1.49f;
        }
        Check(separated, "opposite flows stay visible and separate at every map scale");
        var styles = Enum.GetValues<RailStyle>();
        int BrightRails(RailStyle style)
        {
            bool last = false;
            int count = 0;
            for (int y = 0; y < RailArt.Height; y++)
            {
                bool bright = RailArt.Alpha(style, 9, y) >= 140;
                if (bright && !last) count++;
                last = bright;
            }
            return count;
        }
        Check(BrightRails(RailStyle.Single) == 1 && BrightRails(RailStyle.Double) == 2 &&
            BrightRails(RailStyle.Quad) == 4 && RailArt.Alpha(RailStyle.Express, 9, 24) > 170,
            "track cross sections distinguish single, double, quad and express service");
        Check(styles.All(style => Enumerable.Range(0, RailArt.Width).All(x =>
            RailArt.Alpha(style, x, 0) == 0 && Enumerable.Range(0, RailArt.Height / 2).All(y =>
                RailArt.Alpha(style, x, y) == RailArt.Alpha(style, RailArt.Width - x - 1, RailArt.Height - y - 1)))) &&
            RailArt.Alpha(RailStyle.Planned, 0, 24) == 0 && RailArt.Alpha(RailStyle.Planned, 16, 24) > 180 &&
            RailArt.Alpha(RailStyle.Work, 0, 24) == 0 && RailArt.Alpha(RailStyle.Work, 16, 24) > 180,
            "feathered rail edges, symmetric in both directions, visibly dashed planning and construction");
        Check(ConsoleArt.Pixel(Finish.Key, 0, 0).a == 0 && ConsoleArt.Pixel(Finish.Key, 20, 20).a == 255 &&
            ConsoleArt.Pixel(Finish.Badge, 0, 20).r > 200 && ConsoleArt.Pixel(Finish.Badge, 20, 20).r < 40,
            "console controls have cut corners and a contrasting rim around route numbers");
        var data = TransitArt.ReadAtlas();
        Check(data != null && data.Length > 32 &&
            data.Take(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
            BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16)) == TransitArt.Width &&
            BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20)) == TransitArt.Height &&
            data[25] == 6 && Fleet.Models.Length == TransitArt.PreviewStart - TransitArt.ShipStart,
            "embedded RGBA atlas, 16 thumbnails, six ships and nine large stations");
        var extra = TransitArt.ReadAtlas("Specialties.png");
        Check(extra?.Length > 32 && extra.Take(8).SequenceEqual(data.Take(8)) &&
            BinaryPrimitives.ReadInt32BigEndian(extra.AsSpan(16)) == 1024 &&
            BinaryPrimitives.ReadInt32BigEndian(extra.AsSpan(20)) == 1280 && extra[25] == 6 &&
            TransitArt.Count == Specialty.FirstSprite && TransitArt.Wonders + 4 == TransitArt.Count + 20,
            "embedded RGBA atlas contains twelve specialized stations, four properties and four landmarks");
        bool Chart(string file, int width, int height)
        {
            var png = TransitArt.ReadAtlas(file);
            return png?.Length > 32 && png.Take(8).SequenceEqual(data.Take(8)) && png[25] == 6 &&
                BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)) == width &&
                BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)) == height;
        }
        Check(Chart("Celestial.png", TransitArt.SymbolPitch * 4, TransitArt.SymbolPitch * 4) &&
            Chart("Starmap.png", TransitArt.SkyWidth, TransitArt.SkyHeight) &&
            Math.Abs(TransitArt.SkyHeight - TransitArt.SkyWidth * (double)MapLayout.Height / MapLayout.Width) < 1,
            "embedded celestial atlas and full-world starfield match their sampling grid and map aspect");
        var occupied = new int[8, 8];
        for (int i = 0; i < TransitArt.Count; i++)
        {
            var (left, top, width, height) = TransitArt.Cell(i);
            for (int x = left; x < left + width; x++)
                for (int y = top; y < top + height; y++) occupied[x, y]++;
        }
        Check(occupied.Cast<int>().All(n => n == 1), "atlas slots tile the texture without overlap");
        Check(Enumerable.Range(0, 72).All(i =>
        {
            int start = Specialty.At(i) is Specialty site ? Specialty.FirstSprite + 3 * site.Index : Network.Stations[i].Zone switch { "内环" => 6, "副中心" => 3, _ => 0 };
            return Enumerable.Range(1, 6).Select(l => TransitArt.Station(i, l) - start)
                .SequenceEqual(new[] { 0, 0, 0, 1, 2, 2 });
        }), "all stations use the correct family through six city levels");
        Check(Enum.GetValues<Use>().All(use =>
            TransitArt.Property(new Plot { Use = use }) == (use > Use.Shop ? TransitArt.Buildings + (int)use - 6 : 9 + (int)use) &&
            TransitArt.Property(new Plot { Use = use, Remaining = 1 }) == 15),
            "empty, complete and construction artwork independent of ownership");

        byte[] Mask(TransitGlyph glyph)
        {
            var pixels = new byte[256];
            TransitIcons.Paint(glyph, (x, y, a) => pixels[16 * y + x] = a);
            return pixels;
        }
        var masks = Enum.GetValues<TransitGlyph>().Where(g => g >= TransitGlyph.Wind).Select(Mask).ToArray();
        Check(masks.All(m => m.Count(a => a > 0) >= 16) &&
            masks.Select(m => Convert.ToHexString(m)).Distinct().Count() == masks.Length &&
            Mask(TransitGlyph.Call)[119] > 0 && Mask(TransitGlyph.Pass)[119] == 0 &&
            Mask(TransitGlyph.Transfer)[119] == 0 && Mask(TransitGlyph.Short)[128] < Mask(TransitGlyph.Full)[128],
            "16px station silhouettes, service endpoints and stop rings remain distinct without color");

        var state = Ledger.Decode(1, null);
        state.OpenLegacyLine(0, 1);
        DailySimulation.Advance(state, 1);
        Check(TransitPanel.ReportHighlight(state, 0).title.StartsWith("首航"), "first sailing from actual dispatch");
        for (int day = 2; day <= Reports.Limit + 1; day++) DailySimulation.Advance(state, day);
        Check(TransitPanel.ReportHighlight(state, 0).title == null,
            "oldest retained sailing is not the maiden voyage");
        var estate = Ledger.Decode(1, null);
        var plot = estate.Land.Plots[0];
        plot.Owned = true;
        plot.Use = Use.Housing;
        plot.Occupancy = 100;
        DailySimulation.Advance(estate, 1);
        Check(TransitPanel.ReportHighlight(estate, 0).title.StartsWith("首笔净租"),
            "actual first rent highlighted on a property-only day");
        estate.Land.TotalRent++;
        Check(TransitPanel.ReportHighlight(estate, 0).title == null, "earlier rent before report window respected");
        estate.OpenLegacyLine(0, 2);
        estate.Lines[0].Count = 1;
        DailySimulation.Advance(estate, 2);
        Check(TransitPanel.ReportHighlight(estate, 1).title.Contains("近 2 期新高"),
            "passenger record limited to available daily reports");
    }
}
