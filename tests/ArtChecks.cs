using System;
using System.Buffers.Binary;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckArt()
    {
        var data = TransitArt.ReadAtlas();
        Check(data != null && data.Length > 32 &&
            data.Take(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
            BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16)) == TransitArt.Width &&
            BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20)) == TransitArt.Height &&
            data[25] == 6 && Fleet.Models.Length == TransitArt.PreviewStart - TransitArt.ShipStart,
            "embedded RGBA atlas, 16 thumbnails, six ships and nine large stations");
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
            int start = Network.Stations[i].Zone switch { "内环" => 6, "副中心" => 3, _ => 0 };
            return Enumerable.Range(1, 6).Select(l => TransitArt.Station(i, l) - start)
                .SequenceEqual(new[] { 0, 0, 0, 1, 2, 2 });
        }), "all stations use the correct family through six city levels");
        Check(Enum.GetValues<Use>().All(use =>
            TransitArt.Property(new Plot { Use = use }) == 9 + (int)use &&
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
        state.OpenLine(0, 1);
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
        estate.OpenLine(0, 2);
        estate.Lines[0].Count = 1;
        DailySimulation.Advance(estate, 2);
        Check(TransitPanel.ReportHighlight(estate, 1).title.Contains("近 2 期新高"),
            "passenger record limited to available daily reports");
    }
}
