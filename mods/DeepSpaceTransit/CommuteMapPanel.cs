using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private readonly List<Image> arrivalRails = new();
    private readonly int[] arrivalLoads = new int[Network.Routes.Length];
    private readonly bool[] onArrivalPath = new bool[Network.Stations.Length];
    private List<(int origin, int riders)> sources;
    private int arrivalOrigin = -1, arrivalPage, arrivalStation = -1;

    private void RefreshArrivals()
    {
        if (arrivalStation != station)
        {
            arrivalStation = station;
            arrivalOrigin = -1;
            arrivalPage = 0;
        }
        sources = traffic.Dispatch ? traffic.Operations.Arrivals.Sources(station, arrivalLoads, arrivalOrigin) : new();
        if (arrivalOrigin >= 0 && !sources.Exists(s => s.origin == arrivalOrigin))
        {
            arrivalOrigin = -1;
            if (traffic.Dispatch) sources = traffic.Operations.Arrivals.Sources(station, arrivalLoads);
        }
        System.Array.Clear(onArrivalPath, 0, onArrivalPath.Length);
        int peak = 1;
        foreach (int n in arrivalLoads) peak = Mathf.Max(peak, n);
        for (int i = 0; i < arrivalRails.Count; i++)
        {
            var rail = arrivalRails[i];
            rail.enabled = traffic.Dispatch && arrivalLoads[i] > 0;
            if (!rail.enabled) continue;
            var edge = Network.Routes[i];
            onArrivalPath[edge.A] = onArrivalPath[edge.B] = true;
            float weight = Mathf.Sqrt(arrivalLoads[i] / (float)peak);
            rail.color = Color.Lerp(Tint(0x356D87), Tint(Teal), weight);
            var rect = rail.rectTransform;
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, 10 + 28 * weight);
            ScaleTrack((rail, RailStyle.Service));
        }
        if (arrivalOrigin >= 0) LightStation(arrivalOrigin, true, true);
        LabelArrivalPath();
    }

    private void LabelArrivalPath()
    {
        for (int i = 0; i < stations.Count; i++)
        {
            bool end = i == station || i == arrivalOrigin;
            bool via = arrivalOrigin >= 0 && onArrivalPath[i];
            var name = stations[i].name;
            name.enabled = end || (via ? mapZoom >= .28f : mapZoom >= CaptionZoom);
            if (!name.enabled) continue;
            name.color = Tint(i == station ? Teal : i == arrivalOrigin ? Gold : via || arrivalOrigin < 0 ? White : Dim);
            float scale = end || via ? Mathf.Max(1, (end ? .85f : .73f) / mapZoom) : 1;
            name.rectTransform.localScale = Vector3.one * scale;
            var p = MapLayout.Stations[i];
            name.rectTransform.anchoredPosition = new Vector2(p.x, -p.y - 22 - 12 * scale);
        }
    }

    private void FrameArrival()
    {
        var p = MapLayout.Stations[station];
        int left = p.x, right = p.x, top = p.y, bottom = p.y;
        void Include(int id)
        {
            var stop = MapLayout.Stations[id];
            left = Mathf.Min(left, stop.x);
            right = Mathf.Max(right, stop.x);
            top = Mathf.Min(top, stop.y);
            bottom = Mathf.Max(bottom, stop.y);
        }
        for (int i = 0; i < arrivalLoads.Length; i++)
            if (arrivalLoads[i] != 0)
            {
                Include(Network.Routes[i].A);
                Include(Network.Routes[i].B);
            }
        var center = new Vector2(MapLayout.Width - left - right, top + bottom - MapLayout.Height) * (.5f * mapZoom);
        float zoom = Mathf.Min(ViewWidth / (right - left + 220), ViewHeight / (bottom - top + 230));
        PositionMap(Mathf.Clamp(zoom, Overview, 1.05f), center);
    }

    private void DrawArrivals()
    {
        const int rows = 7;
        void Select(int origin)
        {
            arrivalOrigin = origin;
            if (origin < 0) arrivalPage = 0;
            refreshSelection();
            FrameArrival();
        }
        int arrivals = traffic.Dispatch ? traffic.Stops[station].Exits : 0;
        Label(652, 55, 282, 34, $"抵达{AnalysisStation(station)}   {arrivals:N0} 人", White, 20);
        Button(652, 96, 284, 34, "全部来源", () => Select(-1), arrivalOrigin < 0 ? Teal : Tile, arrivalOrigin < 0 ? Ink : Blue);
        if (sources.Count == 0)
        {
            StationScene(TransitArt.Station(station, traffic.Areas[station].Level), 793, 295, 254, 138);
            Label(654, 320, 279, 54, traffic.Dispatch ? "本站暂无到达乘客，点其他站查看" : "今日尚无航班", Dim, 15, TextAlignmentOptions.Midline);
            return;
        }
        int pages = (sources.Count + rows - 1) / rows;
        arrivalPage = Mathf.Clamp(arrivalPage, 0, pages - 1);
        for (int i = 0; i < rows && i + arrivalPage * rows < sources.Count; i++)
        {
            var (id, count) = sources[i + arrivalPage * rows];
            int y = 138 + i * 37;
            bool active = id == arrivalOrigin;
            Button(652, y, 284, 34, "", () => Select(active ? -1 : id), active ? 0x295775 : Grid);
            Box(656, y + 31, Mathf.Max(2, 276f * count / sources[0].riders), 2, active ? Gold : Teal);
            Label(663, y, 156, 30, "从 " + AnalysisStation(id), active ? Gold : White, 15);
            Label(817, y, 108, 30, $"{count:N0} 人", active ? Gold : Teal, 15, TextAlignmentOptions.MidlineRight);
        }
        Label(653, 402, 157, 28, arrivalOrigin < 0 ? "点来源看路径" : AnalysisStation(arrivalOrigin) + " → " + AnalysisStation(station), Dim, 14);
        Pager(811, 403, arrivalPage, pages, p => { arrivalPage = p; refreshSelection(); });
    }
}
