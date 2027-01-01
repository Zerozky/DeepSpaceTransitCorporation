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
    private enum Layer { Network, Price, Riders, Congestion, Cities, Arrivals }
    private Layer layer;
    private const int MapTop = 50;
    private readonly List<(RectTransform ship, int route, float period)> ships = new();
    private readonly List<(RectTransform icon, Itinerary line, DispatchMotion motion)> fleetIcons = new();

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
        dispatchContent = null;
        arrivalRails.Clear();
    }

    private void AnimateMap()
    {
        if (ships.Count == 0 && fleetIcons.Count == 0) return;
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
            var (step, forward) = item.motion.At(now);
            var path = item.line.Path;
            int i = Mathf.Min((int)step, path.Length - 2);
            var a = MapLayout.Stations[path[i]];
            var b = MapLayout.Stations[path[i + 1]];
            float dx = b.x - a.x, dy = b.y - a.y;
            float lane = (forward ? 8 : -8) / Mathf.Sqrt(dx * dx + dy * dy);
            item.icon.anchoredPosition = new Vector2(a.x + dx * (step - i) - lane * dy, -a.y - dy * (step - i) - lane * dx);
            item.icon.localRotation = Quaternion.Euler(0, 0, -Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
            item.icon.localScale = new Vector3(forward ? 1 : -1, b.x < a.x ? -1 : 1, 1) * scale;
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

    internal static int Pressure(int used, int missed, int capacity) =>
        capacity <= 0 ? -1 : LineOperations.Load((long)used + missed, capacity);

    private int LoadPressure(int id, bool stop)
    {
        if (!traffic.Dispatch) return -1;
        var f = traffic.Lines;
        var s = traffic.Stops;
        return stop ? Pressure(s[id].Used, s[id].Blocked, s[id].Capacity) :
            Pressure(f[id].Riders, f[id].Blocked, f[id].Capacity);
    }

    private string CongestionText(int id, bool stop)
    {
        int percent = LoadPressure(id, stop);
        return percent < 0 ? "—" : $"{percent}%";
    }

    private static int Heat(int value, int medium, int high) =>
        value >= high ? Coral : value >= medium ? Gold : value > 0 ? Teal : Planned;

    private int LayerColor(int id, bool stop)
    {
        bool active = stop ? ledger.Levels[id] > 0 : ledger.Lines[id].Running;

        if (layer == Layer.Cities)
        {
            if (!stop) return active ? Planned : Grid;
            return Heat(traffic.Areas[id].Population, 20000, 50000);
        }
        if (layer == Layer.Arrivals) return Grid;
        if (layer == Layer.Price) return stop ? Heat(ledger.Land.LandPrice(id), 80, 150) : active ? Teal : Planned;
        if (layer == Layer.Riders)
        {
            int used = stop ? traffic.Stops[id].Used : traffic.Lines[id].Riders;
            int capacity = stop ? traffic.Stops[id].Capacity : traffic.Lines[id].Capacity;
            return capacity == 0 ? Planned : Heat(used * 100 / capacity, 70, 95);
        }
        if (layer == Layer.Congestion)
        {
            int load = LoadPressure(id, stop);
            return load < 0 ? Planned : load >= 120 ? Coral : load >= 90 ? Gold : Teal;
        }
        return active ? Teal : !stop && ledger.Lines[id].Built ? Gold : Planned;
    }

    private const float LocalZoom = .74f, ViewWidth = 620, ViewHeight = 346;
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
            if (arrivalRails.Count > 0) { PositionFlows(); LabelArrivalPath(); }
        }
        mapOffset = new Vector2(
            MapPosition(offset.x, cursor.x, ratio, MapLayout.Width * zoom, ViewWidth),
            MapPosition(offset.y, cursor.y, ratio, MapLayout.Height * zoom, ViewHeight));
        mapScroll.content.localScale = new Vector3(zoom, zoom, 1);
        mapScroll.content.anchoredPosition = mapOffset;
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
        if (layer == Layer.Arrivals) RefreshArrivals();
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

    private void DrawScenery(bool network)
    {
        // Same parent as the rails. Panning and zooming move the belts, scenery
        // and tracks together. Leave the statistical layers free of large forms.
        var skyChart = TransitArt.Starmap();
        if (skyChart != null)
        {
            var field = Box(0, 0, MapLayout.Width, MapLayout.Height, 0xFFFFFF);
            field.sprite = skyChart;
            field.color = new Color(1, 1, 1, network ? 1 : .34f);
        }
        if (!network) return;
        foreach (var body in MapLayout.Landmarks)
        {
            if (body.Size == 0) continue;
            var sprite = TransitArt.Scenery(body.Symbol);
            if (sprite == null) continue;
            float radius = body.Size * .5f;
            var picture = Box(body.X - radius, body.Y - radius, body.Size, body.Size, 0xFFFFFF);
            picture.sprite = sprite;
            if (body.Symbol != Celestial.BlackHole) picture.color = new Color(1, 1, 1, .78f);
        }
    }

    private void DrawViewport(System.Action draw, bool network = false)
    {
        Surface(10, MapTop, 620, 395, 0x112840);
        var parent = board;
        var viewport = Box(10, MapTop, ViewWidth, ViewHeight, 0x080E1B);
        viewport.raycastTarget = true;
        viewport.gameObject.AddComponent<RectMask2D>();
        var scroll = mapScroll = viewport.gameObject.AddComponent<RailwayScroll>();
        scroll.viewport = viewport.rectTransform;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        board = viewport.rectTransform;
        Box(0, 0, ViewWidth, ViewHeight, 0xFFFFFF).sprite = Sky();
        var content = Place("Railway", 0, 0, MapLayout.Width, MapLayout.Height);
        content.anchorMin = content.anchorMax = new Vector2(0.5f, 0.5f);
        scroll.content = content;
        PositionMap(mapZoom, mapOffset);
        scroll.Zoom = (cursor, delta) => PositionMap(
            Mathf.Clamp(mapZoom * Mathf.Pow(1.25f, Mathf.Clamp(delta, -3, 3)), Overview, 1.6f),
            content.anchoredPosition, cursor);
        scroll.onValueChanged.AddListener(_ => { if (scroll == mapScroll) mapOffset = content.anchoredPosition; });
        board = content;
        try
        {
            DrawScenery(network);
            draw();
        }
        finally { board = parent; }
        hintBox = Surface(0, 0, 250, 42, 0x163450);
        hintLabel = Label(0, 0, 244, 40, "", White, 13, TMPro.TextAlignmentOptions.Midline);
        hintBox.enabled = hintLabel.enabled = false;
        Button(534, 57, 87, 26, Tr("回到中央"), () => PositionMap(LocalZoom, FocusMap(2)), Tile, Blue, 14);
    }

    private void DrawMap()
    {
        if (layer == Layer.Arrivals) route = -1;
        DrawViewport(DrawRailway, layer == Layer.Network);
        DrawLayers();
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
            if (layer == Layer.Arrivals)
            {
                if (line.Built)
                {
                    Track(edge, RailStyle.Service, 0x293D54, 10);
                    arrivalRails.Add((i, Box(0, 0, 1, 1, Inbound), Box(0, 0, 1, 1, Outbound)));
                }
            }
            else if (!line.Built)
            {
                tint = Planned;
                Track(edge, RailStyle.Planned, layer == Layer.Network && (i is 0 or 4 or 5 or 6 or 8 or 10 or 11 or 13) ? Teal : Planned);
            }
            else
            {
                var colors = new List<int>();
                if (layer == Layer.Network)
                    foreach (var l in ledger.Fleet.Routes)
                        if (!l.Paused && traffic.Runs.Exists(r => r.Route.Id == l.Id && System.Array.IndexOf(r.Edges, i) >= 0))
                            colors.Add(Fleet.Color(l.Color));
                if (colors.Count > 0) tint = colors[0];
                var style = RailArt.Style(line.Grade);
                var track = Track(edge, style, tint);
                if (style == RailStyle.Express) Track(edge, RailStyle.Service, White, 7);
                for (int j = 1; j < colors.Count; j++)
                {
                    int offset = (j % 2 == 1 ? 1 : -1) * (9 + 4 * ((j - 1) / 2));
                    Track(edge, RailStyle.Service, colors[j], 12, offset);
                }
                if (traffic.Dispatch && line.Running && !traffic.Lines[i].Manual && layer == Layer.Network)
                    Ship(i, track.rectTransform.localRotation);
            }
            if (line.Remaining > 0 && layer != Layer.Arrivals) Track(edge, RailStyle.Work, Gold);
            colorsByEdge[i] = tint;
        }
        if (traffic.Dispatch && layer == Layer.Network)
        {
            foreach (var line in ledger.Fleet.Routes)
            {
                var shown = new HashSet<(int kind, ServiceSpan span)>();
                foreach (var motion in DispatchMotion.Build(traffic.Runs, line.Id))
                {
                    var ship = motion.Ship;
                    if (!shown.Add((ship.Class, ship.Span))) continue;
                    fleetIcons.Add((Vessel(ship.Model, 66 + ship.Model * 4, Fleet.Color(line.Color), ship.Class), line, motion));
                }
            }
        }
        for (int i = 0; i < Network.Stations.Length; i++) DrawMapStation(i, SelectStation);
        if (layer == Layer.Arrivals) { HighlightSelection(); return; }
        // Draw markers above ships so they remain clickable.
        for (int i = 0; i < Network.Routes.Length; i++)
        {
            var edge = Network.Routes[i];
            var (x, y) = MapLayout.Midpoint(edge);
            int tint = colorsByEdge[i];
            var line = ledger.Lines[i];
            int id = i;
            string label = !line.Built ? $"+{id + 1}" : layer == Layer.Riders ? traffic.Lines[i].Riders.ToString() :
                layer == Layer.Congestion ? CongestionText(i, false) : $"{id + 1:00}";
            int w = label.Length > 4 ? 52 : label.Length > 3 ? 44 : 34;
            var frame = Skin(Box(x - w / 2 - 3, y - 15, w + 6, 30, White), Finish.Key);
            int rim = tint == Planned || tint == Grid ? 0x93B0CA : tint;
            var marker = Button(x - w / 2, y - 12, w, 24, label, () => SelectRoute(id),
                rim, White, label.Length > 3 ? 12 : 14);
            routeMarkers.Add((frame, marker.background, marker.text));
            if (id == 0) TeachTarget(Lesson.Track, marker.background);
            ScaleMarker(id);
            Hint(marker.background, $"{id + 1:00}  {edge.Name}  ·  {line.Status}");
        }
        HighlightSelection();
        AnimateMap();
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
                Track(edge, built ? RailArt.Style(ledger.Lines[i].Grade) : RailStyle.Planned, built ? Teal : Planned);
                rails[i] = Track(edge, built ? RailArt.Style(ledger.Lines[i].Grade) : RailStyle.Single, Blue);
            }
            for (int i = 0; i < Network.Stations.Length; i++) DrawMapStation(i, select, true);
            UpdatePath();
        });
        Box(21, 403, 34, 24, Teal).sprite = RailArt.Get(RailStyle.Double);
        Label(61, 400, 90, 29, Tr("已建设"), White, 15);
        Box(155, 403, 34, 24, Planned).sprite = RailArt.Get(RailStyle.Planned);
        Label(194, 400, 90, 29, Tr("待建设"), White, 15);
        Label(294, 400, 318, 29, Tr("黄色为起点  ·  编号为经停顺序"), Gold, 15);
        return UpdatePath;
    }

    private void DrawLayers()
    {
        void Toggle(int index, TransitGlyph glyph, string title, Layer target) =>
            IconButton(glyph, 15 + index * 102, 403, 98, 36, title, () =>
            {
                if (layer == target) return;
                if (target == Layer.Arrivals)
                {
                    if (route >= 0) station = Network.Routes[route].A;
                    route = -1;
                    arrivalPeer = -1;
                    arrivalPage = 0;
                    ResetStationDetail();
                }
                layer = target;
                Draw();
            }, layer == target ? Teal : Tile, layer == target ? Ink : White, 15);
        Toggle(0, TransitGlyph.Network, Tr("路网"), Layer.Network);
        Toggle(1, TransitGlyph.Riders, Tr("客流"), Layer.Riders);
        Toggle(2, TransitGlyph.Congestion, Tr("拥堵"), Layer.Congestion);
        Toggle(3, TransitGlyph.Commute, Tr("来往"), Layer.Arrivals);
        Toggle(4, TransitGlyph.Population, Tr("人口"), Layer.Cities);
        Toggle(5, TransitGlyph.Price, Tr("地价"), Layer.Price);
    }
}
