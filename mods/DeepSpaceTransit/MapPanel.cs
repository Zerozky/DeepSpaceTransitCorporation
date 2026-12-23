using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace DeepSpaceTransit;

public sealed class RailwayHint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    internal System.Action<bool> Show;
    public void OnPointerEnter(PointerEventData e) => Show(true);
    public void OnPointerExit(PointerEventData e) => Show(false);
}

// ScrollRect still handles drag, inertia and clipping. Only the wheel changes scale.
public sealed class RailwayScroll : ScrollRect
{
    internal System.Action<Vector2, float> Zoom;

    public override void OnScroll(PointerEventData e)
    {
        if (e.scrollDelta.y != 0 && RectTransformUtility.ScreenPointToLocalPointInRectangle(
            viewport, e.position, e.enterEventCamera, out var cursor))
            Zoom?.Invoke(cursor, e.scrollDelta.y);
    }
}

public sealed partial class TransitPanel
{
    private enum Layer { Network, Price, Riders, Congestion, Services, Cities }
    private Layer layer;
    private const int MapTop = 50;
    private readonly List<(RectTransform ship, int route, float period)> ships = new();
    private readonly List<(RectTransform tower, float delay)> towers = new();
    private readonly List<(RectTransform icon, Sailing run, float duration)> fleetIcons = new();
    private float drawTime;

    private void ClearMotion()
    {
        mapScroll = null;
        hintBox = null;
        hintLabel = null;
        stationButtons.Clear();
        symbols.Clear();
        routeFrames.Clear();
        ships.Clear();
        fleetIcons.Clear();
        towers.Clear();
    }

    private void AnimateMap()
    {
        float now = Time.unscaledTime;
        foreach (var item in ships)
        {
            var edge = Network.Routes[item.route];
            var a = Network.Stations[edge.A];
            var b = Network.Stations[edge.B];
            float phase = Mathf.Repeat(now / item.period + item.route * 0.37f, 2);
            float t = phase <= 1 ? phase : 2 - phase;
            item.ship.anchoredPosition = new Vector2(Mathf.Lerp(a.X, b.X, t), -MapTop - Mathf.Lerp(a.Y, b.Y, t));
            item.ship.localScale = new Vector3(phase <= 1 ? 1 : -1, 1, 1) * MarkerScale(.38f);
        }
        foreach (var item in fleetIcons)
        {
            var run = item.run;
            float phase = Mathf.Repeat(now * 4 + run.Ship.Id * 7.3f, item.duration * 2);
            bool reverse = phase >= item.duration;
            float elapsed = reverse ? 2 * item.duration - phase : phase;
            for (int i = 0; i < run.Edges.Length; i++)
            {
                if (i > 0 && run.Route.Calls(i, run.Ship.Class)) elapsed -= 2;
                if (elapsed > run.Minutes[i] && i + 1 < run.Edges.Length) { elapsed -= run.Minutes[i]; continue; }
                var a = Network.Stations[run.Route.Path[i]];
                var b = Network.Stations[run.Route.Path[i + 1]];
                float t = elapsed / run.Minutes[i];
                item.icon.anchoredPosition = new Vector2(Mathf.Lerp(a.X, b.X, t), -MapTop - Mathf.Lerp(a.Y, b.Y, t));
                item.icon.localRotation = Quaternion.Euler(0, 0, -Mathf.Atan2(b.Y - a.Y, b.X - a.X) * Mathf.Rad2Deg);
                item.icon.localScale = new Vector3(reverse ? -1 : 1, 1, 1) * MarkerScale(.38f);
                break;
            }
        }
        foreach (var item in towers)
            item.tower.localScale = new Vector3(1, Mathf.SmoothStep(0, 1, (now - drawTime - item.delay) * 2), 1);
        if (now - drawTime > 1) towers.Clear();
    }

    private void Ship(int id, Quaternion heading)
    {
        var ship = Place("Shuttle", 0, 0, 16, 10);
        ship.localRotation = heading;
        void Pixel(int x, int y, int w, int h, int color)
        {
            var part = Box(x, y, w, h, color).rectTransform;
            part.SetParent(ship, false);
        }
        Pixel(0, 4, 6, 2, Gold);
        Pixel(4, 0, 4, 10, Blue);
        Pixel(5, 2, 8, 6, White);
        Pixel(13, 4, 3, 2, White);
        Pixel(9, 3, 3, 4, Ink);
        ships.Add((ship, id, (3.8f - ledger.Lines[id].Frequency * 0.85f) * Infrastructure.Minutes(Network.Routes[id], ledger.Lines[id].Grade) / Network.Routes[id].Minutes));
    }

    private void FleetIcon(Sailing run)
    {
        int model = run.Ship.Model;
        int width = model switch { 0 => 18, 1 => 20, 2 => 23, 3 => 22, 4 => 26, _ => 30 };
        int height = model == 5 ? 16 : model == 2 ? 14 : 10;
        int color = Fleet.Color(run.Route.Color);
        var icon = Place("Fleet", 0, 0, width, height);
        void Part(int x, int y, int w, int h, int rgb)
        {
            var part = Box(x, y, w, h, rgb).rectTransform;
            part.SetParent(icon, false);
        }
        Part(0, height / 2 - 2, 7, 4, Ink);
        Part(0, height / 2 - 1, 7, 2, Gold);
        Part(4, 0, model == 3 || model == 4 ? 9 : 5, height, color);
        Part(5, 2, width - 7, height - 4, Ink);
        Part(6, 3, width - 8, height - 6, color);
        Part(6, height / 2 - 2, 9, 4, Ink);
        Part(width - 5, height / 2 - 2, 5, 4, White);
        for (int k = 0; k <= run.Ship.Class; k++) Part(7 + 3 * k, height / 2 - 1, 2, 2, White);
        if (model == 4 || model == 5) Part(9, 1, width - 15, 2, Gold);
        float duration = 0;
        for (int i = 0; i < run.Minutes.Length; i++)
            duration += run.Minutes[i] + (i > 0 && run.Route.Calls(i, run.Ship.Class) ? 2 : 0);
        fleetIcons.Add((icon, run, duration));
    }

    private void SkylineAtStation(int id)
    {
        var s = Network.Stations[id];
        for (int k = 0; k < Estate.Count(id); k++)
        {
            var p = ledger.Land.Plots[Estate.PlotId(id, k)];
            if (p.Use == Use.Land) continue;
            int h = p.Complete ? 6 + p.Occupancy / 10 : 4;
            var tower = Box(s.X - Estate.Count(id) * 1.75f + k * 3.5f, MapTop + s.Y - 18 - h, 3, h,
                !p.Complete ? Gold : p.Owned ? Teal : Planned).rectTransform;
            tower.pivot = new Vector2(0.5f, 0);
            tower.anchoredPosition -= new Vector2(0, h / 2f);
            towers.Add((tower, k * 0.09f));
        }
    }

    private static int Heat(int value, int medium, int high) =>
        value >= high ? Coral : value >= medium ? Gold : value > 0 ? Teal : Planned;

    private int LayerColor(int id, bool stop)
    {
        bool active = stop ? ledger.Levels[id] > 0 : ledger.Lines[id].Running;
        int blocked = stop ? traffic.Stops[id].Blocked : traffic.Lines[id].Blocked;
        if (layer == Layer.Cities)
        {
            if (!stop) return active ? Planned : Grid;
            int delta = ledger.Land.Region.Trend(id).population;
            return delta < 0 ? Coral : delta > 0 ? Teal : Blue;
        }
        if (layer == Layer.Price) return stop ? Heat(ledger.Land.LandPrice(id), 80, 150) : active ? Teal : Planned;
        if (layer == Layer.Riders)
        {
            int used = stop ? traffic.Stops[id].Used : traffic.Lines[id].Riders;
            int capacity = stop ? traffic.Stops[id].Capacity : traffic.Lines[id].Capacity;
            return capacity == 0 ? Planned : Heat(used * 100 / capacity, 70, 95);
        }
        if (layer == Layer.Congestion) return blocked > 0 ? Heat(blocked, 1, 30) : active ? Teal : Planned;
        return stop ? blocked > 0 ? Coral : active ? Teal : Planned : ColorOf(id);
    }

    private const float MapWidth = 3820, MapHeight = 2800, ViewWidth = 620, ViewHeight = 308;
    private const float Overview = ViewHeight / MapHeight;
    private readonly List<(Image background, TMPro.TMP_Text text)> stationButtons = new();
    private readonly List<Image> routeFrames = new();
    private System.Action refreshSelection;
    private RailwayScroll mapScroll;
    private Image hintBox;
    private TMPro.TMP_Text hintLabel;
    private void Hint(Image target, string caption)
    {
        var scroll = mapScroll;
        target.gameObject.AddComponent<RailwayHint>().Show = visible =>
        {
            if (mapScroll != scroll || hintBox == null) return;
            bool show = visible && mapZoom < .8f;
            hintBox.enabled = hintLabel.enabled = show;
            if (!show) return;
            hintLabel.text = caption;
            // Opposite side of the viewport. Neither graphic accepts clicks.
            float x = target.rectTransform.position.x > scroll.viewport.position.x ? 141 : 499;
            hintBox.rectTransform.anchoredPosition = hintLabel.rectTransform.anchoredPosition = new Vector2(x, -104);
        };
    }
    private float mapZoom = 1;
    private Vector2 mapOffset;

    // Slightly counter-scale markers as the map shrinks. Keep route and
    // station targets separate even on the shortest stretches.
    private readonly List<(RectTransform rect, float extra)> symbols = new();

    private void Mark(RectTransform rect, float extra)
    {
        symbols.Add((rect, extra));
        rect.localScale = Vector3.one * MarkerScale(extra);
    }

    private float MarkerScale(float extra) => 1 + extra * Mathf.Clamp01((1 - mapZoom) * 1.7f);

    private Vector2 FocusMap(int id)
    {
        var s = Network.Stations[id];
        return new Vector2(MapWidth / 2 - s.X, MapTop + s.Y - MapHeight / 2) * mapZoom;
    }

    internal static float MapPosition(float offset, float cursor, float ratio, float scaledSize, float viewport)
    {
        float limit = Mathf.Max(0, (scaledSize - viewport) / 2);
        return Mathf.Clamp(cursor + (offset - cursor) * ratio, -limit, limit);
    }

    private void PositionMap(float zoom, Vector2 offset, Vector2 cursor = default)
    {
        mapScroll.StopMovement();
        float ratio = zoom / mapZoom;
        if (mapZoom != zoom)
        {
            if (hintBox != null) hintBox.enabled = hintLabel.enabled = false;
            mapZoom = zoom;
            foreach (var symbol in symbols)
                symbol.rect.localScale = Vector3.one * MarkerScale(symbol.extra);
        }
        mapOffset = new Vector2(
            MapPosition(offset.x, cursor.x, ratio, MapWidth * zoom, ViewWidth),
            MapPosition(offset.y, cursor.y, ratio, MapHeight * zoom, ViewHeight));
        mapScroll.content.localScale = new Vector3(zoom, zoom, 1);
        mapScroll.content.anchoredPosition = mapOffset;
    }

    private void FocusStation(int id)
    {
        PositionMap(mapZoom < 0.65f ? 1 : mapZoom, FocusMap(id));
    }

    private void HighlightSelection()
    {
        for (int i = 0; i < stationButtons.Count; i++)
        {
            bool selected = route < 0 ? station == i : Network.Routes[route].Other(i) >= 0;
            var button = stationButtons[i];
            button.background.color = Tint(selected ? Blue : Panel);
            button.text.color = Tint(selected ? Ink : White);
        }
        for (int i = 0; i < routeFrames.Count; i++) routeFrames[i].enabled = route == i;
    }

    private void DrawViewport(System.Action draw)
    {
        Box(10, MapTop, 620, 390, 0x0B202F);
        var parent = board;
        var viewport = Box(10, 82, ViewWidth, ViewHeight, 0x0B202F);
        viewport.raycastTarget = true;
        viewport.gameObject.AddComponent<RectMask2D>();
        var scroll = mapScroll = viewport.gameObject.AddComponent<RailwayScroll>();
        scroll.viewport = viewport.rectTransform;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        board = viewport.rectTransform;
        var content = Place("Railway", 0, 0, MapWidth, MapHeight);
        content.anchorMin = content.anchorMax = new Vector2(0.5f, 0.5f);
        scroll.content = content;
        PositionMap(mapZoom, mapOffset);
        scroll.Zoom = (cursor, delta) => PositionMap(
            Mathf.Clamp(mapZoom * Mathf.Pow(1.25f, Mathf.Clamp(delta, -3, 3)), Overview, 1.6f),
            content.anchoredPosition, cursor);
        scroll.onValueChanged.AddListener(_ => { if (scroll == mapScroll) mapOffset = content.anchoredPosition; });
        board = content;
        try { draw(); }
        finally { board = parent; }
        hintBox = Box(0, 0, 240, 32, Ink);
        hintLabel = Label(0, 0, 236, 32, "", White, 16, TMPro.TextAlignmentOptions.Midline);
        hintBox.enabled = hintLabel.enabled = false;
        Button(526, 52, 96, 26, "回到中央", () => PositionMap(1, FocusMap(2)), Tile, Blue, 14);
    }

    private void DrawMap(System.Action redraw)
    {
        DrawViewport(DrawRailway);
        DrawLegend(redraw);
    }

    private void DrawRailway()
    {
        drawTime = Time.unscaledTime;
        for (int i = 0; i < Network.Stations.Length; i++)
        {
            CitySkyline(i);
            SkylineAtStation(i);
        }
        for (int i = 0; i < Network.Routes.Length; i++)
        {
            var edge = Network.Routes[i];
            var a = Network.Stations[edge.A];
            var b = Network.Stations[edge.B];
            int dx = b.X - a.X, dy = b.Y - a.Y;
            int x = (a.X + b.X) / 2, y = MapTop + (a.Y + b.Y) / 2;
            float length = Mathf.Sqrt(dx * dx + dy * dy);
            int tint = LayerColor(i, false);
            var line = ledger.Lines[i];
            var heading = Quaternion.Euler(0, 0, -Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
            void Rail(float offset, int thickness, int color)
            {
                var track = Box(x - length / 2 - dy * offset / length, y - thickness / 2f + dx * offset / length,
                    length, thickness, color);
                track.rectTransform.localRotation = heading;
            }
            if (!line.Built)
            {
                tint = Planned;
                Rail(0, 2, i is 0 or 4 or 5 or 6 or 8 or 10 or 11 or 13 ? Teal : Planned);
            }
            else if (layer == Layer.Services)
            {
                var colors = new List<int>();
                foreach (var l in ledger.Fleet.Routes)
                    if (traffic.Runs.Exists(r => r.Route.Id == l.Id && System.Array.IndexOf(r.Edges, i) >= 0))
                        colors.Add(Fleet.Color(l.Color));
                tint = colors.Count == 0 ? Planned : colors[0];
                if (colors.Count == 0) Rail(0, 2, Planned);
                else
                {
                    int width = colors.Count <= 2 ? 6 : colors.Count <= 5 ? 4 : 2;
                    for (int j = 0; j < colors.Count; j++)
                        Rail((j - (colors.Count - 1) / 2f) * (width + 1), width, colors[j]);
                }
            }
            else if (line.Grade == 1) Rail(0, 5, tint);
            else if (line.Grade == 4) { Rail(0, 11, tint); Rail(0, 3, White); }
            else
            {
                Rail(-3, 3, tint);
                Rail(3, 3, tint);
                if (line.Grade == 3) { Rail(-8, 2, tint); Rail(8, 2, tint); }
            }
            if (line.Remaining > 0) Rail(0, 2, Gold);
            if (traffic.Dispatch && line.Running && !traffic.Lines[i].Manual && layer != Layer.Services) Ship(i, heading);
            int id = i;
            string label = !line.Built ? $"+{id + 1}" : layer == Layer.Riders ? traffic.Lines[i].Riders.ToString() :
                layer == Layer.Congestion ? traffic.Lines[i].Blocked.ToString() : $"{id + 1:00}";
            routeFrames.Add(Box(x - 20, y - 15, 40, 30, Blue));
            var marker = Button(x - 17, y - 12, 34, 24, label, () => SelectRoute(id),
                   tint, tint == Planned || tint == Grid ? White : Ink, label.Length > 3 ? 12 : 14);
            Mark(routeFrames[id].rectTransform, .2f);
            Mark(marker.background.rectTransform, .2f);
            Mark(marker.text.rectTransform, .2f);
            Hint(marker.background, $"{id + 1:00}  {edge.Name}  ·  {line.Status}");
        }
        if (traffic.Dispatch && (layer == Layer.Network || layer == Layer.Services))
        {
            // A convoy shares the same path and stopping pattern. Bound the
            // animation work without affecting any vessel's simulated seats.
            var shown = new Dictionary<(int, int), int>();
            foreach (var run in traffic.Runs)
            {
                var key = (run.Route.Id, run.Ship.Class);
                shown.TryGetValue(key, out int count);
                if (count >= 4) continue;
                shown[key] = count + 1;
                FleetIcon(run);
            }
        }
        for (int i = 0; i < Network.Stations.Length; i++)
        {
            int id = i;
            var s = Network.Stations[i];
            int color = LayerColor(i, true);
            if (layer == Layer.Network && s.Zone == "副中心" && ledger.Levels[i] == 0) color = Gold;
            Mark(Box(s.X - 47, MapTop + s.Y - 18, 94, 36, color).rectTransform, .09f);
            string metric = layer switch
            {
                Layer.Cities => " L" + traffic.Areas[i].Level,
                Layer.Price => " " + ledger.Land.LandPrice(i),
                Layer.Riders => " " + traffic.Stops[i].Used,
                Layer.Congestion => " " + traffic.Stops[i].Blocked,
                _ => traffic.Dispatch && traffic.Stops[i].Fast ? " 快" : ""
            };
            stationButtons.Add(Button(s.X - 45, MapTop + s.Y - 16, 90, 32, (s.Zone == "副中心" ? "◆" : "") + s.Short + metric, () => SelectStation(id),
                   Panel, White, layer == Layer.Network ? 16 : metric.Length > 4 ? 12 : 14));
            Mark(stationButtons[id].background.rectTransform, .09f);
            Mark(stationButtons[id].text.rectTransform, .19f);
            Hint(stationButtons[id].background, $"{s.Name}  ·  {s.Zone}");
            for (int k = 0; k < ledger.Levels[i]; k++)
                Box(s.X - 39 + k * 10, MapTop + s.Y + 14, 7, 4, Teal);
        }
        HighlightSelection();
        AnimateMap();
    }

    private void DrawJumps()
    {
        Button(18, 52, 92, 26, "全图 · 滚轮缩放", () => PositionMap(Overview, Vector2.zero), Tile, Blue, 12);
        void Jump(int x, string name, int id) =>
            Button(x, 52, 76, 26, name, () => FocusStation(id), Tile, Teal, 14);
        Jump(116, "西北", 14);
        Jump(198, "正北", 24);
        Jump(280, "东部", 35);
        Jump(362, "东南", 44);
        Jump(444, "西南", 54);
    }

    private System.Action DrawPlanningMap(Itinerary editing, System.Action<int> select)
    {
        var rails = new Image[Network.Routes.Length];
        var active = new bool[rails.Length];
        void UpdatePath()
        {
            System.Array.Clear(active, 0, active.Length);
            for (int i = 1; i < editing.Path.Length; i++) active[editing.Edge(i - 1)] = true;
            for (int i = 0; i < rails.Length; i++)
            {
                rails[i].enabled = active[i];
                rails[i].color = Tint(Fleet.Color(editing.Color));
            }
            for (int i = 0; i < stationButtons.Count; i++)
            {
                int index = System.Array.IndexOf(editing.Path, i);
                var button = stationButtons[i];
                button.background.color = Tint(index < 0 ? Panel : index == 0 ? Gold : Blue);
                button.text.color = Tint(index < 0 ? White : Ink);
                button.text.text = (index < 0 ? "" : $"{index + 1} ") + Network.Stations[i].Short;
            }
        }
        DrawViewport(() =>
        {
            for (int i = 0; i < rails.Length; i++)
            {
                var edge = Network.Routes[i];
                var a = Network.Stations[edge.A];
                var b = Network.Stations[edge.B];
                int dx = b.X - a.X, dy = b.Y - a.Y;
                float length = Mathf.Sqrt(dx * dx + dy * dy);
                Image Rail(int thickness, int color)
                {
                    var image = Box((a.X + b.X - length) / 2, MapTop + (a.Y + b.Y - thickness) / 2f, length, thickness, color);
                    image.rectTransform.localRotation = Quaternion.Euler(0, 0, -Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
                    return image;
                }
                Rail(12, ledger.Lines[i].Built ? Teal : Planned);
                rails[i] = Rail(6, Blue);
            }
            for (int i = 0; i < Network.Stations.Length; i++)
            {
                int id = i;
                var s = Network.Stations[id];
                Mark(Box(s.X - 48, MapTop + s.Y - 19, 96, 38, ledger.Levels[id] > 0 ? Teal : Planned).rectTransform, .22f);
                var marker = Button(s.X - 45, MapTop + s.Y - 16, 90, 32, s.Short, () => select(id), Panel, White, 15);
                Mark(marker.background.rectTransform, .22f);
                Mark(marker.text.rectTransform, .25f);
                Hint(marker.background, $"{s.Name}  ·  {s.Zone}");
                stationButtons.Add(marker);
            }
            UpdatePath();
        });
        DrawJumps();
        Box(26, 411, 27, 7, Teal);
        Label(61, 400, 90, 29, "已建设", White, 15);
        Box(159, 411, 27, 7, Planned);
        Label(194, 400, 90, 29, "待建设", White, 15);
        Label(294, 400, 318, 29, "黄色为起点  ·  编号为经停顺序", Gold, 15);
        return UpdatePath;
    }

    private void DrawLegend(System.Action redraw)
    {
        string legend = layer switch
        {
            Layer.Cities => "L 城市等级   /   近七日人口   绿 增长    红 流失    蓝 持平或暂无记录",
            Layer.Services => "运营线路按颜色区分    /    船窗 1 普通    2 急行    3 特急",
            Layer.Price => "每块地价    /    绿 80 以下    黄 80–149    红 150 起    ·    线中为编号",
            Layer.Riders => "预计站点吞吐与航线载客    /    按使用率着色    黄 ≥70%    红 ≥95%",
            Layer.Congestion => "预计各处流失人数    /    绿 无流失    黄 1–29    红 30 起",
            _ => ""
        };
        if (layer == Layer.Network) DrawJumps();
        else Label(18, 52, 504, 28, !traffic.Dispatch && traffic.Expenses > 0 ? "停班前计划 · " + legend : legend, Dim, 14);
        void Toggle(int x, string title, Layer target) =>
            Button(x, 398, 94, 34, title, () => { if (layer != target) { layer = target; redraw(); } },
                layer == target ? Teal : Tile, layer == target ? Ink : White);
        Toggle(20, "航线编号", Layer.Network);
        Toggle(121, "地价", Layer.Price);
        Toggle(222, "客流", Layer.Riders);
        Toggle(323, "拥堵", Layer.Congestion);
        Toggle(424, "运营线路", Layer.Services);
        Toggle(525, "城市", Layer.Cities);
    }
}
