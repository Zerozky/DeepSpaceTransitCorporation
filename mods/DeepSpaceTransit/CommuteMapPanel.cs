using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    internal const int Inbound = 0xFFCF46, Outbound = 0xFF67AE;
    private readonly List<(int edge, Image incoming, Image outgoing)> arrivalRails = new();
    private readonly int[] arrivalLoads = new int[Network.Routes.Length], departureLoads = new int[Network.Routes.Length];
    private readonly bool[] onArrivalPath = new bool[Network.Stations.Length];
    private List<(int peer, int arrivals, int departures)> connections;
    private int arrivalPeer = -1, arrivalPage, arrivalStation = -1, peakFlow;

    private void RefreshArrivals()
    {
        if (arrivalStation != station)
        {
            arrivalStation = station;
            arrivalPeer = -1;
            arrivalPage = 0;
        }
        if (traffic.Dispatch)
        {
            var map = traffic.Operations.Arrivals;
            connections = map.Connections(station, arrivalLoads, departureLoads, arrivalPeer);
            if (arrivalPeer >= 0 && !connections.Exists(s => s.peer == arrivalPeer))
            {
                arrivalPeer = -1;
                connections = map.Connections(station, arrivalLoads, departureLoads);
            }
        }
        else
        {
            arrivalPeer = -1;
            connections = new();
            System.Array.Clear(arrivalLoads, 0, arrivalLoads.Length);
            System.Array.Clear(departureLoads, 0, departureLoads.Length);
        }
        System.Array.Clear(onArrivalPath, 0, onArrivalPath.Length);
        peakFlow = 1;
        foreach (var (id, incoming, outgoing) in arrivalRails)
        {
            incoming.enabled = arrivalLoads[id] > 0;
            outgoing.enabled = departureLoads[id] > 0;
            if (!incoming.enabled && !outgoing.enabled) continue;
            var edge = Network.Routes[id];
            onArrivalPath[edge.A] = onArrivalPath[edge.B] = true;
            peakFlow = Mathf.Max(peakFlow, Mathf.Max(arrivalLoads[id], departureLoads[id]));
        }
        PositionFlows();
        if (arrivalPeer >= 0) LightStation(arrivalPeer, true, true);
        LabelArrivalPath();
    }

    // Width and the gap between ribbons are measured in screen space. Both
    // directions remain separate even when the entire network is zoomed out.
    internal static (float width, float offset) FlowStripe(int riders, int peak, float zoom, bool outbound)
    {
        float width = (1.3f + (1.6f + 2.5f * System.Math.Min(1, zoom)) *
            (float)System.Math.Sqrt((double)riders / peak)) / zoom;
        return (width, (outbound ? 1 : -1) * (width * .5f + .75f / zoom));
    }

    private void PositionFlows()
    {
        void PlaceFlow(Image rail, int id, int riders, bool outbound)
        {
            if (!rail.enabled) return;
            var (width, offset) = FlowStripe(riders, peakFlow, mapZoom, outbound);
            rail.rectTransform.sizeDelta = new Vector2(1, width);
            AlignTrack(rail, Network.Routes[id], offset);
        }
        foreach (var (id, incoming, outgoing) in arrivalRails)
        {
            PlaceFlow(incoming, id, arrivalLoads[id], false);
            PlaceFlow(outgoing, id, departureLoads[id], true);
        }
    }

    private void LabelArrivalPath()
    {
        for (int i = 0; i < stations.Count; i++)
        {
            bool end = i == station || i == arrivalPeer;
            bool via = arrivalPeer >= 0 && onArrivalPath[i];
            var name = stations[i].name;
            name.enabled = end || (via ? mapZoom >= .28f : mapZoom >= CaptionZoom);
            if (!name.enabled) continue;
            name.color = Tint(i == station ? Teal : i == arrivalPeer ? Gold : via || arrivalPeer < 0 ? White : Dim);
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
            if (arrivalLoads[i] != 0 || departureLoads[i] != 0)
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
        void Select(int peer)
        {
            arrivalPeer = peer;
            if (peer < 0) arrivalPage = 0;
            refreshSelection();
            FrameArrival();
        }
        int arrivals = traffic.Dispatch ? traffic.Stops[station].Exits : 0;
        int departures = traffic.Dispatch ? traffic.Stops[station].Entries : 0;
        Label(652, 55, 174, 32, AnalysisStation(station) + Tr(" · 来往客流"), White, 18);
        Button(834, 55, 102, 32, Tr("全部站点"), () => Select(-1), arrivalPeer < 0 ? Teal : Tile, arrivalPeer < 0 ? Ink : Blue, 14);
        Label(655, 93, 101, 34, Tr("来往车站"), Dim, 14);
        void Heading(int x, string label, int count, int color)
        {
            Box(x, 93, 4, 36, color);
            Label(x + 9, 89, 78, 22, label, color, 13);
            Label(x + 9, 109, 78, 23, count.ToString("N0"), color, 15);
        }
        Heading(755, Tr("到达本站"), arrivals, Inbound);
        Heading(848, Tr("本站出发"), departures, Outbound);
        if (connections.Count == 0)
        {
            StationScene(TransitArt.Station(station, traffic.Areas[station].Level), 793, 295, 254, 138);
            Label(654, 320, 279, 54, traffic.Dispatch ? Tr("本站暂无客流，点其他站查看") : Tr("今日尚无航班"), Dim, 15, TextAlignmentOptions.Midline);
            return;
        }
        int pages = (connections.Count + rows - 1) / rows;
        arrivalPage = Mathf.Clamp(arrivalPage, 0, pages - 1);
        for (int i = 0; i < rows && i + arrivalPage * rows < connections.Count; i++)
        {
            var (id, from, to) = connections[i + arrivalPage * rows];
            int y = 138 + i * 37;
            bool active = id == arrivalPeer;
            Button(652, y, 284, 34, "", () => Select(active ? -1 : id), active ? 0x295775 : Grid);
            if (active) Box(652, y, 4, 34, White);
            Label(661, y, 98, 34, AnalysisStation(id), active ? Gold : White, 15);
            Label(760, y, 77, 34, from == 0 ? "—" : $"{from:N0}", from > 0 ? Inbound : Dim, 15);
            Label(853, y, 77, 34, to == 0 ? "—" : $"{to:N0}", to > 0 ? Outbound : Dim, 15);
        }
        Label(653, 402, 157, 28, arrivalPeer < 0 ? Tr("点站名看往返路径") : Tr("再点一次取消选择"), Dim, 14);
        Pager(811, 403, arrivalPage, pages, p => { arrivalPage = p; refreshSelection(); });
    }
}
