using System.Collections.Generic;
using UnityEngine;

namespace DeepSpaceTransit;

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
            item.ship.localScale = new Vector3(phase <= 1 ? 1 : -1, 1, 1);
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
                item.icon.localScale = new Vector3(reverse ? -1 : 1, 1, 1);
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
        int color = Fleet.Colors[run.Route.Color];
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
        for (int k = 0; k < Estate.PerStation; k++)
        {
            var p = ledger.Land.Plots[id * Estate.PerStation + k];
            if (p.Use == Use.Land) continue;
            int h = p.Complete ? 6 + p.Occupancy / 10 : 4;
            var tower = Box(s.X - 18 + k * 10, MapTop + s.Y - 18 - h, 8, h,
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

    private void DrawMap(System.Action redraw)
    {
        Box(10, MapTop, 620, 390, 0x0B202F);
        for (int x = 32; x < 630; x += 40) Box(x, MapTop, 1, 340, Grid);
        for (int y = 28; y < 340; y += 40) Box(10, MapTop + y, 620, 1, Grid);
        for (int j = 0; j < 42; j++)
            Box(20 + j * 89 % 600, MapTop + 12 + j * j * 11 % 328, 2, 2, j % 5 == 0 ? Dim : Planned);

        drawTime = Time.unscaledTime;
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
                if (route == i) Rail(0, 2, Blue);
            }
            else if (layer == Layer.Services)
            {
                var colors = new List<int>();
                foreach (var l in ledger.Fleet.Routes)
                    if (traffic.Runs.Exists(r => r.Route.Id == l.Id && System.Array.IndexOf(r.Edges, i) >= 0))
                        colors.Add(Fleet.Colors[l.Color]);
                tint = colors.Count == 0 ? Planned : colors[0];
                if (colors.Count == 0) Rail(0, 2, Planned);
                else
                {
                    int width = colors.Count <= 2 ? 6 : colors.Count <= 5 ? 4 : 2;
                    for (int j = 0; j < colors.Count; j++)
                        Rail((j - (colors.Count - 1) / 2f) * (width + 1), width, colors[j]);
                }
            }
            else if (line.Grade == 1) Rail(0, route == i ? 8 : 5, tint);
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
            if (route == id) Box(x - 19, y - 14, 38, 28, Blue);
            Button(x - 17, y - 12, 34, 24, label, () => SelectRoute(id),
                   tint, tint == Planned || tint == Grid ? White : Ink, label.Length > 3 ? 12 : 14);
        }
        if (traffic.Dispatch && (layer == Layer.Network || layer == Layer.Services))
            foreach (var run in traffic.Runs) FleetIcon(run);
        for (int i = 0; i < Network.Stations.Length; i++)
        {
            int id = i;
            var s = Network.Stations[i];
            bool selected = route < 0 ? station == i : Network.Routes[route].Other(i) >= 0;
            int color = LayerColor(i, true);
            CitySkyline(i);
            SkylineAtStation(i);
            Box(s.X - 47, MapTop + s.Y - 18, 94, 36, color);
            string metric = layer switch
            {
                Layer.Cities => " L" + traffic.Areas[i].Level,
                Layer.Price => " " + ledger.Land.LandPrice(i),
                Layer.Riders => " " + traffic.Stops[i].Used,
                Layer.Congestion => " " + traffic.Stops[i].Blocked,
                _ => ""
            };
            Button(s.X - 45, MapTop + s.Y - 16, 90, 32, s.Short + metric, () => SelectStation(id),
                   selected ? Blue : Panel, selected ? Ink : White, layer == Layer.Network ? 16 : metric.Length > 4 ? 12 : 14);
            for (int k = 0; k < ledger.Levels[i]; k++)
                Box(s.X - 39 + k * 10, MapTop + s.Y + 14, 7, 4, Teal);
        }
        AnimateMap();
        string legend = layer switch
        {
            Layer.Cities => "L 城市等级   /   近七日人口   绿 增长    红 流失    蓝 持平或暂无记录",
            Layer.Services => "彩线表示已排班的运营线路    /    船窗 1 普通    2 急行    3 特急    ·    仅显示自购船",
            Layer.Price => "每块地价    /    绿 80 以下    黄 80–149    红 150 起    ·    线中为编号",
            Layer.Riders => "预计站点吞吐与航线载客    /    按使用率着色    黄 ≥70%    红 ≥95%",
            Layer.Congestion => "预计各处流失人数    /    绿 无流失    黄 1–29    红 30 起",
            _ => "绿 运营    黄 停运    红 拥堵    蓝 选中    + 规划航道    /    金色细线施工，白芯跃迁"
        };
        Label(22, 52, 598, 28, !traffic.Dispatch && traffic.Expenses > 0 ? "停班前计划 · " + legend : legend, Dim, 14);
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
