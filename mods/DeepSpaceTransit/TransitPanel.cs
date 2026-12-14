using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceTransit;

// The game owns window focus, dragging, Escape and lifetime. The schematic uses
// local coordinates so the edges, buttons and captions scale as one unit.
public sealed partial class TransitPanel : MonoBehaviour
{
    private const string Id = Ledger.ModId + ".office";
    private const int Width = 960, Height = 484;
    private const int Ink = 0x0C1926, Panel = 0x132839, Tile = 0x213E50, Grid = 0x183140;
    private const int White = 0xECF6F1, Dim = 0xADC6CE, Teal = 0x54E0BD, Gold = 0xFFD078;
    private const int Planned = 0x547182, Blue = 0x7ED0FF;
    private CustomUIWindow window;
    private RectTransform board;
    private TMP_FontAsset font;
    private TMP_Text cash;
    private ModLog log;
    private Ledger ledger;
    private int station, route = -1, balance, day;
    private enum Page { Map, Flow, Land, Assets }
    private Page page;
    private Traffic traffic;

    internal void Bind(ModLog logger)
    {
        log = logger;
        Close();
        station = parcel = 0;
        route = -1;
        page = Page.Map;
    }

    internal void Close()
    {
        if (window != null) window.Close();
        window = null;
    }

    private void Update()
    {
        if (!PlayerStore.HasInstance) return;
        if (Input.GetKeyDown(KeyCode.Home))
        {
            if (window != null) Close();
            else
            {
                try { Open(); }
                catch (Exception ex) { Close(); log.Error(ex); }
            }
        }
        if (window != null && cash != null && balance != PlayerStore.Instance.GetCash())
        {
            balance = PlayerStore.Instance.GetCash();
            cash.text = BalanceText();
        }
    }

    private string BalanceText() => $"当铺余额   {balance:N0}  信用点";

    private void Open()
    {
        var ui = CustomUIManager.Window(Id, "深空运输公司    /    航务中心", CustomUIManager.LAYER_PAPER)
            .SetSize(Width + 24, Height + 54).Center().SetDraggable(true).SetCloseOnEscape(true)
            .OnClose(() => window = null)
            .AddLabel("星图");
        window = ui.Handle;
        font = ui.Last.Rect.GetComponentInChildren<TMP_Text>(true).font;
        ui.Last.SetVisible(false);
        var area = ((RectTransform)window.Rect.parent).rect;
        float scale = Mathf.Min(1.25f, Mathf.Min((area.width - 16) / (Width + 24), (area.height - 16) / (Height + 54)));
        if (scale > 0) window.Rect.localScale = Vector3.one * scale;
        ui.Show();
        Draw();
    }

    private static Color Tint(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

    private RectTransform Place(string name, float x, float y, float w, float h)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(board, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x + w / 2, -y - h / 2);
        return rect;
    }

    private Image Box(float x, float y, float w, float h, int color)
    {
        Image image = Place("Block", x, y, w, h).gameObject.AddComponent<Image>();
        image.color = Tint(color);
        image.raycastTarget = false;
        return image;
    }

    private TMP_Text Label(int x, int y, int w, int h, string text, int color = White, int size = 16,
                           TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
    {
        var label = Place("Caption", x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
        label.raycastTarget = false;
        label.font = font;
        label.fontSize = size;
        label.alignment = align;
        label.color = Tint(color);
        label.richText = false;
        label.text = text;
        return label;
    }

    private void Button(int x, int y, int w, int h, string title, Action click, int bg = Tile, int fg = White, int size = 16)
    {
        var image = Box(x, y, w, h, bg);
        image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.highlightedColor = new Color(1.35f, 1.35f, 1.35f);
        colors.pressedColor = Color.gray;
        button.colors = colors;
        button.onClick.AddListener(() => click());
        Label(x, y, w, h, title, fg, size, TextAlignmentOptions.Midline);
    }

    private void SelectStation(int id)
    {
        station = id;
        route = -1;
        page = Page.Map;
        Draw();
    }

    private void SelectRoute(int id)
    {
        route = id;
        Draw();
    }

    private void Act(Action action)
    {
        try { action(); }
        catch (Exception ex) { log.Warning(ex.Message); Draw(false, ex.Message); return; }
        Draw();
    }

    private void Draw(bool confirm = false, string notice = "", string order = "", Action accept = null)
    {
        if (board != null)
        {
            board.gameObject.SetActive(false);
            Destroy(board.gameObject);
        }
        board = new GameObject("Transit", typeof(RectTransform)).GetComponent<RectTransform>();
        board.SetParent(window.ContentRoot, false);
        board.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        board.sizeDelta = new Vector2(Width, Height);
        board.anchoredPosition = Vector2.zero;
        board.gameObject.AddComponent<Image>().color = Tint(Ink);
        day = StoreStation.GetDayCounter();
        balance = PlayerStore.Instance.GetCash();
        Box(0, 0, Width, 3, Teal);
        Label(16, 8, 146, 34, $"第 {day} 天   {((day - 1) % 7 >= 5 ? "周末" : "平日")}", Blue, 18);
        cash = Label(156, 8, 208, 34, BalanceText(), White, 18);
        Button(908, 10, 42, 30, "关闭", Close, Tile, White, 14);
        try { ledger = Ledger.Load(day); }
        catch (Exception ex) { Label(24, 96, 900, 48, ex.Message, Gold); return; }

        traffic = new Traffic(ledger, day);
        int count = 0, active = 0;
        long earnings = 0;
        foreach (var line in ledger.Lines)
        {
            if (line.Built) count++;
            if (line.Running) active++;
            earnings += line.Earnings;
        }
        string forecast = ledger.Settled(day) ? "今日已结算" : $"今晚预计  +{traffic.Payout:N0}";
        Label(368, 8, 176, 34, forecast, traffic.Net < 0 ? Gold : Teal, 18);
        void Tab(int x, string title, Page target) =>
            Button(x, 10, 90, 30, title, () => { page = target; Draw(); },
                page == target ? Teal : Tile, page == target ? Ink : White);
        Tab(524, "航线星图", Page.Map);
        Tab(619, "客流预测", Page.Flow);
        Tab(714, "区域地产", Page.Land);
        Tab(809, "公司资产", Page.Assets);
        Box(638, 50, 312, 390, Panel);
        if (page == Page.Land)
        {
            DrawEstate(order, accept);
            Box(10, 448, 940, 1, Tile);
            string service = traffic.Dispatch ? Signed(traffic.Net) : traffic.Expenses > 0 ? "停班" : "0";
            Label(16, 450, 928, 30, notice.Length > 0 ? notice :
                $"今晚   运输 {service}    地产净租 +{traffic.Rent}    合计 +{traffic.Payout}      |      入睡结算，次日更新地价与出租率",
                notice.Length > 0 ? Gold : Dim, 15);
            return;
        }
        if (page == Page.Assets) DrawAssets(count, active, earnings);
        else if (page == Page.Flow) DrawTraffic();
        else DrawMap();
        if (route < 0) DrawStation(confirm);
        else DrawRoute(confirm);
        Box(10, 448, 940, 1, Tile);
        Label(16, 450, 928, 30, notice.Length > 0 ? notice :
            !traffic.Dispatch && traffic.Expenses > 0 ? $"运输亏损超出租金，今日停班。地产净租 +{traffic.Rent}。请尝试减班或暂停亏损航线。" :
            $"持有 {count} / {Network.Routes.Length}    运营 {active}    运输累计 {Signed(earnings)}   今晚净租 +{traffic.Rent}     |     送达 {traffic.Trips} 人    换乘 {traffic.Transfers} 次    未运 {traffic.Missed} 人     |     入睡结算",
            notice.Length > 0 || traffic.Net < 0 ? Gold : Dim, 15);
    }

    private int ColorOf(int id) => traffic.Lines[id].Blocked > 0 ? Coral : ledger.Lines[id].Running ? Teal : ledger.Lines[id].Built ? Gold : Planned;

    private void DrawMap()
    {
        const int top = 50;
        Box(10, top, 620, 390, 0x0B202F);
        for (int x = 32; x < 630; x += 40) Box(x, top, 1, 354, Grid);
        for (int y = 28; y < 354; y += 40) Box(10, top + y, 620, 1, Grid);
        for (int j = 0; j < 42; j++)
            Box(20 + j * 89 % 600, top + 12 + j * j * 11 % 328, 2, 2, j % 5 == 0 ? Dim : Planned);

        for (int i = 0; i < Network.Routes.Length; i++)
        {
            var edge = Network.Routes[i];
            var a = Network.Stations[edge.A];
            var b = Network.Stations[edge.B];
            int dx = b.X - a.X, dy = b.Y - a.Y;
            int x = (a.X + b.X) / 2, y = top + (a.Y + b.Y) / 2;
            float length = Mathf.Sqrt(dx * dx + dy * dy);
            int thickness = route == i ? 8 : ledger.Lines[i].Built ? 5 : 3;
            var track = Box(x - length / 2, y - thickness / 2f, length, thickness, route == i ? Blue : ColorOf(i));
            track.rectTransform.localRotation = Quaternion.Euler(0, 0, -Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
            int id = i;
            Button(x - 16, y - 12, 32, 24, $"{id + 1:00}", () => SelectRoute(id),
                   route == id ? Blue : ColorOf(id), route == id || ledger.Lines[id].Built ? Ink : White, 14);
        }
        for (int i = 0; i < Network.Stations.Length; i++)
        {
            int id = i;
            var s = Network.Stations[i];
            bool selected = route < 0 ? station == i : Network.Routes[route].Other(i) >= 0;
            int color = selected ? Blue : traffic.Stops[i].Blocked > 0 ? Coral : ledger.Levels[i] > 0 ? Teal : Planned;
            Box(s.X - 47, top + s.Y - 18, 94, 36, color);
            Button(s.X - 45, top + s.Y - 16, 90, 32, s.Short, () => SelectStation(id),
                   selected ? Blue : Panel, selected ? Ink : White);
            for (int k = 0; k < ledger.Levels[i]; k++)
                Box(s.X - 39 + k * 10, top + s.Y + 14, 7, 4, Teal);
        }
        Label(24, 406, 308, 28, "点站名或编号查看详情", Dim, 15);
        Label(266, 406, 70, 28, "拥堵", Coral);
        Label(342, 406, 70, 28, "待建", Dim);
        Label(412, 406, 70, 28, "运营", Teal);
        Label(482, 406, 70, 28, "停运", Gold);
        Label(552, 406, 70, 28, "选中", Blue);
    }

    private const int Coral = 0xFF907A;
    private static string Signed(long value) => value.ToString("+0;-0;0");

    private void DrawTraffic()
    {
        int[] values = { traffic.Demand, traffic.Trips, traffic.Transfers, traffic.Missed };
        string[] titles = { "可达需求", "送达人数", "换乘次数", "未能登乘" };
        for (int i = 0; i < 4; i++)
        {
            int x = 10 + i * 156;
            Box(x, 50, 150, 74, Panel);
            Label(x + 12, 56, 126, 24, titles[i], Dim, 15);
            Label(x + 12, 80, 126, 38, $"{values[i]:N0}", i == 3 && values[i] > 0 ? Coral : Teal, 24);
        }
        Box(10, 130, 618, 104, Panel);
        string[] purposes = { "通勤", "购物", "旅游" };
        for (int i = 0; i < purposes.Length; i++)
        {
            int y = 140 + i * 28, demand = traffic.Requested[i], served = traffic.Served[i];
            Label(24, y, 60, 24, purposes[i]);
            Box(88, y + 7, 200, 10, Tile);
            if (demand > 0) Box(88, y + 7, 200f * served / demand, 10, i == 0 ? Blue : i == 1 ? Teal : Gold);
            Label(302, y, 116, 24, $"{served} / {demand}", White, 15);
        }
        Label(432, 140, 180, 24, $"绕行送达   {traffic.Diverted} 人", Blue);
        Label(432, 168, 180, 24, $"票款 {traffic.Revenue}    成本 {traffic.Expenses}");
        Label(432, 196, 180, 24, $"运输净额   {Signed(traffic.Net)}", traffic.Net < 0 ? Coral : Teal);
        Label(16, 240, 600, 30, "拥堵位置     /     流失人数前四位，点击处理", Gold);
        int rank = 0;
        var blocks = new System.Collections.Generic.List<(int lost, int id, bool stop)>();
        for (int i = 0; i < traffic.Lines.Length; i++)
            if (traffic.Lines[i].Blocked > 0) blocks.Add((traffic.Lines[i].Blocked, i, false));
        for (int i = 0; i < traffic.Stops.Length; i++)
            if (traffic.Stops[i].Blocked > 0) blocks.Add((traffic.Stops[i].Blocked, i, true));
        blocks.Sort((a, b) => b.lost.CompareTo(a.lost));
        foreach (var block in blocks)
        {
            if (rank == 4) break;
            int id = block.id;
            string target = block.stop ? Network.Stations[id].Name : $"{id + 1:00}    {Network.Routes[id].Name}";
            string hint = block.stop ? "航站已满" : "航线满载";
            Button(12, 274 + rank++ * 36, 614, 32, $"{target}      {hint}      流失 {block.lost} 人",
                () => { if (block.stop) SelectStation(id); else SelectRoute(id); }, Tile, White);
        }
        if (rank == 0)
            Label(18, 286, 590, 42, traffic.Demand == 0 ? "开通航线后，这里会显示沿线需求。" : "当前班次能满足全部可达需求。", Dim);
        Label(16, 416, 610, 24, "仅统计已连通站点。每次出行计一人，换乘分段购票。", Dim, 14);
    }

    private void DrawAssets(int count, int active, long earnings)
    {
        Label(20, 53, 602, 32, $"线路资产     运营 {active}     停运 {count - active}     累计净额 {Signed(earnings)}", Teal, 18);
        if (count == 0) Label(20, 170, 600, 60, "尚未持有航线。返回星图，点编号查看建设报价。", Dim);
        int index = 0;
        for (int i = 0; i < ledger.Lines.Length; i++)
        {
            var line = ledger.Lines[i];
            if (!line.Built) continue;
            int id = i;
            var edge = Network.Routes[i];
            string amount = line.Running ? $"{traffic.Lines[i].Riders}人  {Signed(traffic.Lines[i].Net)}" : "停运";
            Button(16 + index / 8 * 308, 92 + index % 8 * 43, 300, 36,
                   $"{id + 1:00}    {edge.Name}    {amount}", () => SelectRoute(id),
                   id == route ? Blue : Tile, id == route ? Ink : ColorOf(id));
            index++;
        }
    }

    private void DrawStation(bool confirm)
    {
        int id = station, level = ledger.Levels[id];
        var s = Network.Stations[id];
        var area = traffic.Areas[id];
        Label(654, 60, 194, 32, s.Name, White, 21);
        Button(850, 60, 84, 30, "地产", () => SelectDistrict(id), Tile, Teal);
        Label(654, 94, 280, 26, $"{s.Industry}     繁荣 {area.Prosperity}     地价 {ledger.Land.LandPrice(id)}", Gold);
        Label(654, 122, 280, 26, $"人口 {area.Population:N0}     岗位 {area.Jobs:N0}", Dim);
        Box(654, 158, 280, 1, Planned);
        Label(654, 166, 280, 26, level == 0 ? "首条航线含简易站 · 125 人/日" :
              $"航站 Lv.{level}      运营席位 {ledger.At(id, true)} / {Network.Capacity(level)}", Teal);
        if (ledger.CanUpgrade(id))
            Purchase(200, $"升 {Network.Capacity(level + 1)} 席 · {Traffic.Throughput(level + 1)} 人", Network.UpgradeCost(level),
                     confirm, () => Ledger.Upgrade(id, level));
        else Label(654, 200, 280, 32, level == 0 ? "选择下方目的地查看报价" : "已能覆盖所有相邻航线", Dim, 15);
        var stop = traffic.Stops[id];
        Label(654, 240, 280, 24, level == 0 ? "相邻航线    /    目的地" :
              $"吞吐 {stop.Used}/{stop.Capacity}   换乘 {stop.Transfers}   流失 {stop.Blocked}", stop.Blocked > 0 ? Coral : Blue, 15);
        int y = 268;
        for (int i = 0; i < Network.Routes.Length; i++)
        {
            int lineId = i;
            var link = Network.Routes[i];
            int other = link.Other(id);
            if (other < 0) continue;
            string info = ledger.Lines[i].Built ? ledger.Lines[i].Status : $"建设 {link.Cost}";
            Button(654, y, 280, 34, $"{i + 1:00}     {Network.Stations[other].Short}     {info}",
                   () => SelectRoute(lineId), Tile, ledger.Lines[i].Built ? ColorOf(i) : White);
            y += 40;
        }
    }

    private void DrawRoute(bool confirm)
    {
        int id = route;
        var edge = Network.Routes[id];
        var line = ledger.Lines[id];
        int full = line.Running ? -1 : ledger.FullStation(edge);
        var plan = line.Running || full >= 0 ? traffic : new Traffic(ledger, day, id);
        var flow = plan.Lines[id];
        Label(654, 56, 280, 32, $"{id + 1:00}    {edge.Name}", White, 20);
        Label(654, 88, 280, 24, $"{line.Status}    每百人 {edge.Rate} 点    航程 {edge.Minutes} 分", Dim, 15);
        if (full >= 0)
        {
            Label(654, 118, 280, 26, $"建设 {edge.Cost}    预计成本 {Traffic.OperatingCost(edge, line.Frequency)}/日");
            Label(654, 150, 280, 26, "腾出席位后可试算客流", Gold);
        }
        else
        {
            string prefix = line.Running ? "今日" : "开行后";
            Label(654, 116, 280, 26, $"{prefix} {flow.Riders} / {flow.Capacity} 人    流失 {flow.Blocked}", flow.Blocked > 0 ? Coral : Blue);
            Label(654, 144, 280, 26, $"票款 {flow.Revenue}    成本 {flow.Cost}    净额 {Signed(flow.Net)}", flow.Net < 0 ? Coral : Teal);
        }
        if (line.Built)
        {
            string last = line.LastRiders < 0 ? "暂无客流" : $"{line.LastRiders} 人  {Signed(line.LastNet)}";
            Label(654, 174, 280, 24, $"已运营 {line.Count} 天    累计净额 {Signed(line.Earnings)}", White, 15);
            Label(654, 198, 280, 24, line.Last == 0 ? "尚无结算记录" : $"上次  第 {line.Last} 天   {last}", Dim, 15);
            string[] modes = { "减班", "常规", "加班" };
            for (int i = 0; i < modes.Length; i++)
            {
                int mode = i;
                bool selected = mode == line.Frequency;
                Button(654 + i * 95, 234, 90, 32, modes[i], () => Act(() => Ledger.SetFrequency(id, mode)),
                       selected ? Blue : Tile, selected ? Ink : White);
            }
        }
        else
        {
            Label(654, 182, 280, 26, $"建设 {edge.Cost}    含两端简易站");
            if (full < 0)
                Label(654, 214, 280, 28, $"建成后运输净额 {Signed(plan.Net)}", plan.Net < 0 ? Coral : Teal);
        }
        if (full >= 0)
        {
            Label(654, 273, 280, 30, "席位已满，升级或暂停其他航线", Gold);
            Button(654, 310, 280, 36, "查看" + Network.Stations[full].Name, () => SelectStation(full), Gold, Ink);
        }
        else
        {
            string hint = !plan.Dispatch ? "租金不足抵亏，当天停班" : plan.Net < 0 ? "由地产净租补贴运输亏损" :
                line.Built ? "调班改变座位、候车时间和成本" : "开通后按实际载客量结算";
            Label(654, 273, 280, 30, hint, plan.Net < 0 ? Coral : Dim);
            if (!line.Built) Purchase(310, "建设航线", edge.Cost, confirm, () => Ledger.Build(id));
            else Button(654, 310, 280, 36, line.Running ? "暂停运营" : "恢复运营",
                        () => Act(() => Ledger.SetRunning(id, !line.Running)), line.Running ? Gold : Teal, Ink);
        }
        Label(654, 358, 280, 26, "前往航站", Blue, 15);
        Button(654, 388, 136, 36, Network.Stations[edge.A].Short, () => SelectStation(edge.A));
        Button(798, 388, 136, 36, Network.Stations[edge.B].Short, () => SelectStation(edge.B));
    }

    private void Purchase(int y, string title, int cost, bool confirm, Action purchase)
    {
        if (!confirm)
            Button(654, y, 280, 34, $"{title}  /  {cost} 信用点", () => Draw(true), Teal, Ink);
        else
        {
            Button(654, y, 186, 34, $"确认扣除 {cost}", () => Act(purchase), Gold, Ink);
            Button(848, y, 86, 34, "取消", () => Draw());
        }
    }
}
