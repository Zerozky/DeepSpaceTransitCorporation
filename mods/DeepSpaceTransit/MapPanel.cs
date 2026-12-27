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
    private enum Layer { Network, Price, Riders, Congestion, Services, Cities, Commute }
    private Layer layer;
    private const int MapTop = 50;
    private readonly List<(RectTransform ship, int route, float period)> ships = new();
    private readonly List<(RectTransform icon, Sailing run, float duration)> fleetIcons = new();

    private void ClearMotion()
    {
        mapScroll = null;
        hintBox = null;
        hintLabel = null;
        stations.Clear();
        stationDetails.Clear();
        selectedRail = null;
        tracks.Clear();
        routeMarkers.Clear();
        ships.Clear();
        fleetIcons.Clear();
        dispatchIcons.Clear();
        ClearCommuteOverlay();
    }

    // Each half of a track has room for a single illustrated ship. This
    // affects rendering only. The timetable still includes every departure.
    private readonly bool[] occupiedTrack = new bool[Network.Routes.Length * 2];

    private void AnimateMap()
    {
        if (ships.Count == 0 && fleetIcons.Count == 0) return;
        System.Array.Clear(occupiedTrack, 0, occupiedTrack.Length);
        float now = Time.unscaledTime;
        float scale = mapZoom < .32f ? 0 : Mathf.Min(1.25f, MarkerScale(.38f));
        foreach (var item in ships)
        {
            var edge = Network.Routes[item.route];
            var a = MapLayout.Stations[edge.A];
            var b = MapLayout.Stations[edge.B];
            float phase = Mathf.Repeat(now / item.period + item.route * 0.37f, 2);
            float t = phase <= 1 ? phase : 2 - phase;
            item.ship.anchoredPosition = new Vector2(Mathf.Lerp(a.x, b.x, t), -Mathf.Lerp(a.y, b.y, t));
            item.ship.localScale = new Vector3(phase <= 1 ? 1 : -1, 1, 1) * scale;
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
                var a = MapLayout.Stations[run.Route.Path[i]];
                var b = MapLayout.Stations[run.Route.Path[i + 1]];
                float t = Mathf.Clamp01(elapsed / run.Minutes[i]);
                int edge = run.Edges[i];
                int lane = edge * 2 + ((t < .5f) == (run.Route.Path[i] == Network.Routes[edge].A) ? 0 : 1);
                if (scale == 0 || occupiedTrack[lane])
                {
                    item.icon.localScale = Vector3.zero;
                    break;
                }
                occupiedTrack[lane] = true;
                item.icon.anchoredPosition = new Vector2(Mathf.Lerp(a.x, b.x, t), -Mathf.Lerp(a.y, b.y, t));
                item.icon.localRotation = Quaternion.Euler(0, 0, -Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg);
                item.icon.localScale = new Vector3(reverse ? -1 : 1, b.x < a.x ? -1 : 1, 1) * scale;
                break;
            }
        }
    }

    private RectTransform Vessel(int model, int width, int color, int service)
    {
        int height = width / 2;
        var ship = Place("Vessel", 0, 0, width, height);
        var parent = board;
        board = ship;
        try
        {
            Box(0, height / 2 - 2, 12, 4, color);
            if (!Picture(TransitArt.ShipStart + model, 0, 0, height))
                Glyph(TransitGlyph.Services, width / 2 - 8, height / 2 - 8, 16, White);
            for (int k = 0; k <= service; k++)
                Box(1 + 4 * k, height / 2 - 1, 2, 2, White);
        }
        finally { board = parent; }
        return ship;
    }

    private void Ship(int id, Quaternion heading)
    {
        var ship = Vessel(0, 62, Blue, -1);
        ship.localRotation = heading;
        ships.Add((ship, id, (3.8f - ledger.Lines[id].Frequency * 0.85f) * Infrastructure.Minutes(Network.Routes[id], ledger.Lines[id].Grade) / Network.Routes[id].Minutes));
    }

    private void FleetIcon(Sailing run)
    {
        int model = run.Ship.Model;
        var icon = Vessel(model, 66 + model * 4, Fleet.Color(run.Route.Color), run.Ship.Class);
        float duration = 0;
        for (int i = 0; i < run.Minutes.Length; i++)
            duration += run.Minutes[i] + (i > 0 && run.Route.Calls(i, run.Ship.Class) ? 2 : 0);
        fleetIcons.Add((icon, run, duration));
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
            return Heat(traffic.Areas[id].Population, 20000, 50000);
        }
        if (layer == Layer.Commute) return stop ? Heat(traffic.Stops[id].Commuters, 15, 50) : Planned;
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

    private const float LocalZoom = .74f, ViewWidth = 620, ViewHeight = 308;
    private static readonly float Overview = Mathf.Min(ViewWidth / MapLayout.Width, ViewHeight / MapLayout.Height);
    private readonly List<(Image frame, Image marker, TMPro.TMP_Text number)> routeMarkers = new();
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
            hintBox.enabled = hintLabel.enabled = visible;
            if (!visible) return;
            hintLabel.text = caption;
            // Opposite side of the viewport. Neither graphic accepts clicks.
            float x = target.rectTransform.position.x > scroll.viewport.position.x ? 141 : 499;
            hintBox.rectTransform.anchoredPosition = hintLabel.rectTransform.anchoredPosition = new Vector2(x, -104);
        };
    }
    private float mapZoom = LocalZoom;
    private Vector2 mapOffset;

    // Keep thin tracks visible in the overview, where a map unit is
    // less than a tenth of a pixel. Text returns at readable scales.
    private Image selectedRail;
    private readonly List<(Image image, RailStyle style)> tracks = new();

    private static void AlignTrack(Image image, Route edge, float offset = 0)
    {
        var a = MapLayout.Stations[edge.A];
        var b = MapLayout.Stations[edge.B];
        int dx = b.x - a.x, dy = b.y - a.y;
        float length = Mathf.Sqrt(dx * dx + dy * dy);
        var (x, y) = MapLayout.Midpoint(edge);
        var rect = image.rectTransform;
        rect.sizeDelta = new Vector2(length, rect.sizeDelta.y);
        rect.anchoredPosition = new Vector2(x - dy * offset / length, -y - dx * offset / length);
        rect.localRotation = Quaternion.Euler(0, 0, -Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
    }

    private Image Track(Route edge, RailStyle style, int color, float height = 24, float offset = 0)
    {
        var image = Box(0, 0, 1, height, color);
        AlignTrack(image, edge, offset);
        tracks.Add((image, style));
        ScaleTrack((image, style));
        return image;
    }

    private void ScaleTrack((Image image, RailStyle style) track)
    {
        bool overview = mapZoom < .36f;
        var rect = track.image.rectTransform;
        bool core = track.style == RailStyle.Service && rect.sizeDelta.y == 7;
        track.image.sprite = RailArt.Get(overview && !core ? RailStyle.Overview : track.style);
        // The overview stripe uses ten of the 24 units of the strip.
        float height = overview && !core ? 3.6f / mapZoom : rect.sizeDelta.y;
        rect.localScale = new Vector3(1, height / rect.sizeDelta.y, 1);
    }

    private void ScaleMarker(int i)
    {
        var marker = routeMarkers[i];
        var scale = Vector3.one * MarkerScale(.2f);
        marker.frame.rectTransform.localScale = marker.marker.rectTransform.localScale =
            marker.number.rectTransform.localScale = scale;
        marker.number.enabled = mapZoom >= .42f;
        Skin(marker.marker, marker.number.enabled ? Finish.Badge : Finish.Key);
    }

    private float MarkerScale(float extra)
    {
        float overviewBoost = 1 + .4f * Mathf.InverseLerp(LocalZoom, Overview, mapZoom);
        return overviewBoost * (1 + extra * Mathf.Clamp01((1 - mapZoom) * 1.7f));
    }

    private Vector2 FocusMap(int id)
    {
        var s = MapLayout.Stations[id];
        return new Vector2(MapLayout.Width / 2f - s.x, s.y - MapLayout.Height / 2f) * mapZoom;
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
            foreach (var track in tracks) ScaleTrack(track);
            for (int i = 0; i < routeMarkers.Count; i++) ScaleMarker(i);
            foreach (var detail in stationDetails) detail.enabled = mapZoom >= CaptionZoom;
        }
        mapOffset = new Vector2(
            MapPosition(offset.x, cursor.x, ratio, MapLayout.Width * zoom, ViewWidth),
            MapPosition(offset.y, cursor.y, ratio, MapLayout.Height * zoom, ViewHeight));
        mapScroll.content.localScale = new Vector3(zoom, zoom, 1);
        mapScroll.content.anchoredPosition = mapOffset;
    }

    private void FocusStation(int id)
    {
        PositionMap(Mathf.Max(LocalZoom, mapZoom), FocusMap(id));
    }

    private void HighlightSelection()
    {
        for (int i = 0; i < stations.Count; i++)
        {
            bool selected = route < 0 ? station == i : Network.Routes[route].Other(i) >= 0;
            LightStation(i, selected);
        }
        for (int i = 0; i < routeMarkers.Count; i++) routeMarkers[i].frame.enabled = route == i;
        if (selectedRail != null)
        {
            selectedRail.enabled = route >= 0;
            if (route >= 0) AlignTrack(selectedRail, Network.Routes[route]);
        }
        RefreshCommuteOverlay();
    }

    // Static sky behind the scrollable map. Use a local seed so drawing
    // the panel cannot change the game's random sequence.
    private static Sprite sky;
    private static Sprite Sky()
    {
        const int w = (int)ViewWidth, h = (int)ViewHeight;
        if (sky == null)
        {
            var rng = new System.Random(72);
            var pixels = new Color32[w * h];
            for (int i = 0; i < 215; i++)
            {
                int p = rng.Next(1, h - 1) * w + rng.Next(1, w - 1);
                pixels[p] = new Color32(184, 219, 255, (byte)rng.Next(52, 194));
                if (i % 14 != 0) continue;
                pixels[p - w] = pixels[p + w] = pixels[p - 1] = pixels[p + 1] = new Color32(136, 198, 255, 62);
            }
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            sky = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
            sky.hideFlags = HideFlags.HideAndDontSave;
        }
        return sky;
    }

    private void DrawSky()
    {
        Glow(108, 74, 530, 370, 0x113553);
        Glow(552, 285, 570, 390, 0x182E4F);
        Box(0, 0, ViewWidth, ViewHeight, 0xFFFFFF).sprite = Sky();
    }

    private void DrawViewport(System.Action draw)
    {
        Surface(10, MapTop, 620, 395, 0x112840);
        var parent = board;
        var viewport = Box(10, 82, ViewWidth, ViewHeight, 0x081725);
        viewport.raycastTarget = true;
        viewport.gameObject.AddComponent<RectMask2D>();
        var scroll = mapScroll = viewport.gameObject.AddComponent<RailwayScroll>();
        scroll.viewport = viewport.rectTransform;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        board = viewport.rectTransform;
        DrawSky();
        var content = Place("Railway", 0, 0, MapLayout.Width, MapLayout.Height);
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
        hintBox = Surface(0, 0, 250, 42, 0x163450);
        hintLabel = Label(0, 0, 244, 40, "", White, 13, TMPro.TextAlignmentOptions.Midline);
        hintBox.enabled = hintLabel.enabled = false;
        Button(526, 52, 96, 26, "回到中央", () => PositionMap(LocalZoom, FocusMap(2)), Tile, Blue, 14);
    }

    private void DrawMap(System.Action redraw)
    {
        DrawViewport(DrawRailway);
        DrawLegend(redraw);
    }

    private void DrawRailway()
    {
        selectedRail = Box(0, 0, 1, 48, Blue);
        selectedRail.sprite = RailArt.Get(RailStyle.Halo);
        var colorsByEdge = new int[Network.Routes.Length];
        for (int i = 0; i < Network.Routes.Length; i++)
        {
            var edge = Network.Routes[i];
            int tint = LayerColor(i, false);
            var line = ledger.Lines[i];
            if (!line.Built)
            {
                tint = Planned;
                Track(edge, RailStyle.Planned, i is 0 or 4 or 5 or 6 or 8 or 10 or 11 or 13 ? Teal : Planned);
            }
            else if (layer == Layer.Services)
            {
                var colors = new List<int>();
                foreach (var l in ledger.Fleet.Routes)
                    if (traffic.Runs.Exists(r => r.Route.Id == l.Id && System.Array.IndexOf(r.Edges, i) >= 0))
                        colors.Add(Fleet.Color(l.Color));
                tint = colors.Count == 0 ? Planned : colors[0];
                if (colors.Count == 0) Track(edge, RailStyle.Service, Planned, 8);
                else
                {
                    int width = colors.Count <= 2 ? 6 : colors.Count <= 5 ? 4 : 2;
                    for (int j = 0; j < colors.Count; j++)
                        Track(edge, RailStyle.Service, colors[j], width * 3.5f, (j - (colors.Count - 1) / 2f) * (width + 1));
                }
            }
            else if (layer == Layer.Commute) Track(edge, RailStyle.Service, tint, 8);
            else
            {
                var style = line.Grade switch
                {
                    2 => RailStyle.Double, 3 => RailStyle.Quad, 4 => RailStyle.Express, _ => RailStyle.Single
                };
                var track = Track(edge, style, tint);
                if (style == RailStyle.Express) Track(edge, RailStyle.Service, White, 7);
                if (traffic.Dispatch && line.Running && !traffic.Lines[i].Manual && layer == Layer.Network)
                    Ship(i, track.rectTransform.localRotation);
            }
            if (line.Remaining > 0) Track(edge, RailStyle.Work, Gold);
            colorsByEdge[i] = tint;
        }
        if (layer == Layer.Commute) BeginCommuteOverlay();
        if (traffic.Dispatch && (layer == Layer.Network || layer == Layer.Services))
        {
            // A convoy shares the same path and stopping pattern. Bound the
            // animation work without affecting any vessel's simulated seats.
            var shown = new HashSet<(int line, int kind, ServiceSpan span)>();
            foreach (var run in traffic.Runs)
            {
                var key = (run.Route.Id, run.Ship.Class, run.Ship.Span);
                if (shown.Add(key)) FleetIcon(run);
            }
        }
        for (int i = 0; i < Network.Stations.Length; i++) DrawMapStation(i, SelectStation);
        // Track markers render after moving ships and commute arrows, so the
        // marker remains readable and clickable as a ship crosses the midpoint.
        for (int i = 0; i < Network.Routes.Length; i++)
        {
            var edge = Network.Routes[i];
            var (x, y) = MapLayout.Midpoint(edge);
            int tint = colorsByEdge[i];
            var line = ledger.Lines[i];
            int id = i;
            string label = !line.Built ? $"+{id + 1}" : layer == Layer.Riders ? traffic.Lines[i].Riders.ToString() :
                layer == Layer.Congestion ? traffic.Lines[i].Blocked.ToString() : $"{id + 1:00}";
            var frame = Skin(Box(x - 20, y - 15, 40, 30, White), Finish.Key);
            int rim = tint == Planned || tint == Grid ? 0x93B0CA : tint;
            var marker = Button(x - 17, y - 12, 34, 24, label, () => SelectRoute(id),
                rim, White, label.Length > 3 ? 12 : 14);
            routeMarkers.Add((frame, marker.background, marker.text));
            ScaleMarker(id);
            Hint(marker.background, $"{id + 1:00}  {edge.Name}  ·  {line.Status}");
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
            for (int i = 0; i < stations.Count; i++)
            {
                int index = System.Array.IndexOf(editing.Path, i);
                LightStation(i, index >= 0, index == 0);
                stations[i].name.text = (index < 0 ? "" : $"{index + 1} ") + Network.Stations[i].Short;
            }
        }
        DrawViewport(() =>
        {
            for (int i = 0; i < rails.Length; i++)
            {
                var edge = Network.Routes[i];
                bool built = ledger.Lines[i].Built;
                Track(edge, built ? RailStyle.Double : RailStyle.Planned, built ? Teal : Planned);
                rails[i] = Track(edge, RailStyle.Single, Blue);
            }
            for (int i = 0; i < Network.Stations.Length; i++) DrawMapStation(i, select, true);
            UpdatePath();
        });
        DrawJumps();
        Box(21, 403, 34, 24, Teal).sprite = RailArt.Get(RailStyle.Double);
        Label(61, 400, 90, 29, "已建设", White, 15);
        Box(155, 403, 34, 24, Planned).sprite = RailArt.Get(RailStyle.Planned);
        Label(194, 400, 90, 29, "待建设", White, 15);
        Label(294, 400, 318, 29, "黄色为起点  ·  编号为经停顺序", Gold, 15);
        return UpdatePath;
    }

    private void DrawLegend(System.Action redraw)
    {
        string legend = layer switch
        {
            Layer.Cities => "常住人口   绿 <2 万   黄 2–5 万   红 ≥5 万     楼群随城市升级，灰色表示人口回落",
            Layer.Services => "运营线路按颜色区分    /    尾灯 1 普通    2 急行    3 特急",
            Layer.Price => "每块地价   绿 <80   黄 80–149   红 ≥150     站顶黄柱施工中，竣工后柱高表示出租率",
            Layer.Riders => "预计站点吞吐与航线载客    /    按使用率着色    黄 ≥70%    红 ≥95%",
            Layer.Congestion => "预计各处流失人数    /    绿 无流失    黄 1–29    红 30 起",
            _ => ""
        };
        DrawJumps();
        if (layer == Layer.Network)
        {
            Glyph(TransitGlyph.Hub, 20, 433, 13, Blue);
            Glyph(TransitGlyph.Subcenter, 119, 433, 13, Gold);
            Glyph(TransitGlyph.Fast, 221, 433, 13, Gold);
            Label(37, 433, 80, 14, "核心站", Dim, 12);
            Label(136, 433, 80, 14, "副中心", Dim, 12);
            Label(238, 433, 380, 14, "快车停靠        灰色待建", Dim, 12);
        }
        else if (layer == Layer.Commute) DrawCommuteLegend();
        else
        {
            bool suspended = !traffic.Dispatch && traffic.Expenses > 0 &&
                layer is Layer.Riders or Layer.Congestion or Layer.Services;
            Label(18, 433, 604, 14, suspended ? "停班前计划 · " + legend : legend, Dim, 12);
        }
        void Toggle(int index, TransitGlyph glyph, string title, Layer target) =>
            IconButton(glyph, 15 + index * 87, 398, 83, 34, title, () =>
            {
                if (layer != target) { layer = target; redraw(); }
            }, layer == target ? Teal : Tile, layer == target ? Ink : White, 13);
        Toggle(0, TransitGlyph.Network, "路网", Layer.Network);
        Toggle(1, TransitGlyph.Population, "人口", Layer.Cities);
        Toggle(2, TransitGlyph.Price, "地价", Layer.Price);
        Toggle(3, TransitGlyph.Riders, "客流", Layer.Riders);
        Toggle(4, TransitGlyph.Congestion, "拥堵", Layer.Congestion);
        Toggle(5, TransitGlyph.Services, "运营线路", Layer.Services);
        Toggle(6, TransitGlyph.Commute, "通勤", Layer.Commute);
    }
}
