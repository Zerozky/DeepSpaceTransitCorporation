using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private static TransitGlyph DistrictGlyph(int id, Use focus)
    {
        if (focus != Use.Land) return PropertyGlyph(focus);
        if (Specialty.At(id) is Specialty type)
            return type.Project switch { Use.Refinery => TransitGlyph.Industry, Use.Arcade => TransitGlyph.Mall,
                Use.Resort => TransitGlyph.Hotel, _ => TransitGlyph.Office };
        return Network.Stations[id].IndustryKey switch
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

    private readonly List<(Image light, TMPro.TMP_Text name, int tint)> stations = new();
    private readonly List<Graphic> stationDetails = new();

    private const float CaptionZoom = .52f;

    private void Detail(Graphic item)
    {
        stationDetails.Add(item);
        item.enabled = mapZoom >= CaptionZoom;
    }

    private void LightStation(int id, bool selected, bool origin = false)
    {
        var view = stations[id];
        view.light.color = Tint(selected ? origin ? Gold : Blue : Ink);
        view.name.color = Tint(selected && view.tint == White ? Gold : view.tint);
    }

    private void DrawMapStation(int id, System.Action<int> select, bool planning = false)
    {
        var location = Network.Stations[id];
        var area = traffic.Areas[id];
        var stop = traffic.Stops[id];
        var (x, y) = MapLayout.Stations[id];
        int slot = TransitArt.Station(id, area.Level);
        int top = MapLayout.AboveTrack(slot);
        int size = MapLayout.SceneSize(slot), half = MapLayout.HalfTarget;
        var light = Glow(x, y - top * .35f, 210, top + 110, Ink);
        var art = Box(x - size / 2, y - size * .8f, size, size, 0xFFFFFF);
        art.sprite = TransitArt.Get(slot);
        if (art.sprite == null)
        {
            art.sprite = TransitIcons.Get(TransitGlyph.Wind + slot % 9);
            art.rectTransform.sizeDelta = new Vector2(76, 76);
            art.rectTransform.anchoredPosition = new Vector2(x, -y + 16);
        }
        bool network = planning || layer == Layer.Network;
        if (network && ledger.Levels[id] == 0 || !planning && layer == Layer.Cities && ledger.Land.Region.Trend(id).population < 0)
            art.color = Tint(0xB6C5D6);
        var target = Box(x - half, y - top, half * 2, top + MapLayout.BelowTrack, Ink);
        target.color = Color.clear;
        Link(target, () => select(id), art);
        if (id == Tutorial.Home) TeachTarget(planning ? Lesson.Origin : Lesson.Home, target);
        if (id == 1 && planning) TeachTarget(Lesson.Destination, target);
        if (id == Tutorial.Mine) TeachTarget(planning ? Lesson.Extend : Lesson.Mine, target);

        int tint = network || layer == Layer.Arrivals ? White : LayerColor(id, true);
        if (tint == Planned) tint = Dim;
        string metric = planning ? "" : layer switch
        {
            Layer.Cities => area.Population.ToString("N0"),
            Layer.Price => ledger.Land.LandPrice(id).ToString("N0"),
            Layer.Riders => stop.Used.ToString("N0"),
            Layer.Congestion => CongestionText(id, true),
            _ => ""
        };
        Detail(Glow(x, y + 34, 188, 44, Ink));
        var name = Label(x - half, y + 22, half * 2, 24, location.Short + (metric == "" ? "" : "  " + metric),
            tint, metric == "" ? 17 : 15, TMPro.TextAlignmentOptions.Midline);
        Detail(name);
        stations.Add((light, name, tint));
        if (!planning && layer == Layer.Network)
        {
            bool sub = location.Zone == "副中心";
            if (sub || location.Hub)
                Detail(Glyph(sub ? TransitGlyph.Subcenter : TransitGlyph.Hub, x - 46, y + 27, 14, sub ? Gold : Blue));
            if (traffic.Dispatch && stop.Fast) Detail(Glyph(TransitGlyph.Fast, x + 33, y + 27, 14, Gold));
        }
        if (!planning && layer == Layer.Price)
        {
            int count = Estate.Count(id);
            for (int i = 0; i < count; i++)
            {
                var plot = ledger.Land.Plots[Estate.PlotId(id, i)];
                if (plot.Use == Use.Land) continue;
                int height = plot.Complete ? 6 + plot.Occupancy / 10 : 4;
                Detail(Box(x + (i - count / 2) * 6, y - top - height, 4, height,
                    !plot.Complete ? Gold : plot.Owned ? Teal : Planned));
            }
        }
        string info = (planning ? Layer.Network : layer) switch
        {
            Layer.Price => Fmt($"地价 {ledger.Land.LandPrice(id):N0} 点 / 宗"),
            Layer.Riders => Fmt($"预计到发与换乘 {stop.Used:N0} / {stop.Capacity:N0}"),
            Layer.Congestion => Fmt($"预计因航站满载流失 {stop.Blocked:N0} 人"),
            Layer.Arrivals => Tr("点击查看本站的到达和出发客流"),
            _ => Fmt($"{Speciality(id)}  ·  L{area.Level}  ·  人口 {area.Population:N0}")
        };
        Hint(target, $"{location.Name}  ·  {Tr(location.Zone)}\n{info}");
    }
}
