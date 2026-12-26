using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private static TransitGlyph DistrictGlyph(int id, Use focus)
    {
        if (focus != Use.Land) return PropertyGlyph(focus);
        return Network.Stations[id].Industry switch
        {
            "住宅社区" => TransitGlyph.Home,
            "精密制造" or "矿产开采" or "船舶维修" or "物流仓储" or "水培农业" => TransitGlyph.Industry,
            "贸易金融" or "换乘商圈" => TransitGlyph.Mall,
            "观光酒店" => TransitGlyph.Hotel,
            _ => TransitGlyph.Office
        };
    }

    private static int DistrictTint(TransitGlyph glyph) => glyph switch
    {
        TransitGlyph.Home => Teal,
        TransitGlyph.Mall or TransitGlyph.Shop => 0xD9A9FF,
        TransitGlyph.Industry => Coral,
        TransitGlyph.Hotel => Gold,
        _ => Blue
    };

    // Leave the left half for the skyline on the network layer.
    private void DrawLotStrip(int id, int x, int y)
    {
        int count = Estate.Count(id);
        for (int i = 0; i < count; i++)
        {
            var plot = ledger.Land.Plots[Estate.PlotId(id, i)];
            if (plot.Use == Use.Land) continue;
            int height = plot.Complete ? 6 + plot.Occupancy / 10 : 4;
            int left = layer == Layer.Network ? x + 11 + i * 3 :
                i < count / 2 ? x - 12 - (count / 2 - i) * 5 : x + 12 + (i - count / 2) * 5;
            Box(left, y - 18 - height, layer == Layer.Network ? 2 : 4, height,
                !plot.Complete ? Gold : plot.Owned ? Teal : Planned);
        }
    }

    private readonly List<(Image image, int slot, int tint)> skylines = new();

    private void PaintSkyline(Image image, int slot, int tint)
    {
        var detail = mapZoom >= .65f ? TransitArt.Get(slot) : null;
        image.sprite = detail != null ? detail : TransitIcons.Get(TransitGlyph.Wind + slot);
        image.color = Tint(detail == null ? tint : tint == Planned ? 0x8697A6 : 0xFFFFFF);
    }

    // Render scenery before the clickable route labels, even at overview zoom.
    private void DrawStationArt(int id)
    {
        var (x, y) = MapLayout.Stations[id];
        if (layer == Layer.Network || layer == Layer.Price) DrawLotStrip(id, x, y);
        if (layer != Layer.Network && layer != Layer.Cities) return;
        var area = traffic.Areas[id];
        int slot = TransitArt.Station(id, area.Level);
        bool declining = layer == Layer.Cities && ledger.Land.Region.Trend(id).population < 0;
        int tint = declining || (layer == Layer.Network && ledger.Levels[id] == 0) ? Planned :
            slot < 3 ? Teal : slot < 6 ? Gold : Blue;
        var image = Box(x - 52, y - 63, 48, 48, tint);
        skylines.Add((image, slot, tint));
        PaintSkyline(image, slot, tint);
    }

    private void DrawMapStation(int id)
    {
        var location = Network.Stations[id];
        var area = traffic.Areas[id];
        var stop = traffic.Stops[id];
        var (x, y) = MapLayout.Stations[id];
        bool subcenter = location.Zone == "副中心", core = location.Hub && !subcenter;
        int color = LayerColor(id, true);
        if (layer == Layer.Network && (subcenter || core) && stop.Blocked == 0)
            color = subcenter ? Gold : Blue;
        var frame = Box(x - 47, y - 18, 94, 36, color);
        stationFrames.Add((frame, color));
        Mark(frame.rectTransform, .09f);
        var marker = Button(x - 45, y - 16, 90, 32, location.Short, () => SelectStation(id), Panel, White, 15);
        var glyph = DistrictGlyph(id, area.Focus);
        int iconSize = 16 + area.Level * 2;
        var icon = Glyph(glyph, x - 30 - iconSize / 2f, y - iconSize / 2f, iconSize, DistrictTint(glyph));
        Mark(icon.rectTransform, .42f);

        string metric = layer switch
        {
            Layer.Cities => area.Population.ToString("N0"),
            Layer.Price => ledger.Land.LandPrice(id).ToString("N0"),
            Layer.Riders => stop.Used.ToString("N0"),
            Layer.Congestion => stop.Blocked.ToString("N0"),
            Layer.Commute => stop.Commuters.ToString("N0"),
            _ => ""
        };
        int split = metric.Length == 0 ? 0 : 7;
        marker.text.rectTransform.anchoredPosition += new Vector2(10, split);
        marker.text.rectTransform.sizeDelta = new Vector2(56, split == 0 ? 30 : 16);
        Mark(marker.background.rectTransform, .09f);
        Mark(marker.text.rectTransform, .14f);
        if (metric.Length > 0)
            Mark(Label(x - 17, y - 1, 54, 15, metric, Blue, 12, TMPro.TextAlignmentOptions.Midline).rectTransform, .11f);

        if (subcenter || core)
        {
            int size = id == 2 ? 17 : 13;
            var hub = Glyph(subcenter ? TransitGlyph.Subcenter : TransitGlyph.Hub, x - size / 2f, y - 20 - size / 2f,
                size, subcenter ? Gold : Blue);
            Mark(hub.rectTransform, .28f);
        }
        if (layer == Layer.Network && traffic.Dispatch && stop.Fast)
            Mark(Glyph(TransitGlyph.Fast, x + 31, y - 18, 11, Gold).rectTransform, .2f);
        stationButtons.Add(marker);
        string info = layer switch
        {
            Layer.Price => $"地价 {ledger.Land.LandPrice(id):N0} 点 / 宗",
            Layer.Riders => $"预计到发与换乘 {stop.Used:N0} / {stop.Capacity:N0}",
            Layer.Congestion => $"预计因航站满载流失 {stop.Blocked:N0} 人",
            Layer.Commute => $"预计到站通勤 {stop.Commuters:N0} 人",
            _ => $"{Speciality(id)}  ·  L{area.Level}  ·  人口 {area.Population:N0}"
        };
        Hint(marker.background, $"{location.Name}  ·  {location.Zone}\n{info}");
    }
}
