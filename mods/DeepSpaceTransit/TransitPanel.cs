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
    private enum Page { Map, Flow, Land, Assets, Report, Fleet, Cities, Guide }
    private Page page;
    private Ranking ranking;
    private Forecast view;
    private Traffic traffic => view.Today;
    private Estate TomorrowLand() => view.TomorrowLand();
    private Action refreshBudget;

    // Keep the outer board and unrelated controls alive. The transparent
    // container uses the same coordinates as the board and has no raycast target.
    private Action CaptureRegion(Action render) => CaptureRegion(_ => render());

    // The first render runs before CaptureRegion returns. Supply the bound
    // refresh callback directly so child controls cannot capture a null action.
    private Action CaptureRegion(Action<Action> render)
    {
        var parent = board;
        var region = Place("Region", 0, 0, Width, Height);
        void Refresh()
        {
            if (region == null || parent == null) return;
            for (int i = region.childCount - 1; i >= 0; i--)
            {
                var child = region.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
            var previous = board;
            board = region;
            try { render(Refresh); }
            finally { board = previous; }
        }
        Refresh();
        return Refresh;
    }

    internal void Bind(ModLog logger)
    {
        log = logger;
        Close();
        fleetLine = fleetShip = fleetKind = 0;
        ResetFleetSelection();
        fleetPage = FleetPage.Routes;
        draft = null;
        station = parcel = reportOffset = cityPage = assetPage = landPage = pathPage = 0;
        mapZoom = LocalZoom;
        mapOffset = FocusMap(2);
        citySort = CitySort.People;
        cityDetail = CityDetail.Analysis;
        layer = Layer.Network;
        ranking = Ranking.Forecast;
        route = -1;
        page = Page.Map;
        firstVisit = true;
    }

    internal void Close()
    {
        if (window != null) window.Close();
        ResetWindow();
    }

    private void ResetWindow()
    {
        ResetStationDetail();
        ResetFleetSelection();
        refreshSelection = null;
        ClearMotion();
        draft = null;
        view = null;
        ledger = null;
        refreshBudget = null;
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
        if (window != null && day != StoreStation.GetDayCounter()) { Close(); return; }
        if (window != null && page == Page.Map) AnimateMap();
        if (window != null && cash != null && balance != PlayerStore.Instance.GetCash())
        {
            balance = PlayerStore.Instance.GetCash();
            cash.text = BalanceText();
            refreshBudget?.Invoke();
        }
    }

    private string BalanceText() => $"当铺余额   {balance:N0}  信用点";

    private void Open()
    {
        var ui = CustomUIManager.Window(Id, "深空运输公司    /    航务中心", CustomUIManager.LAYER_PAPER)
            .SetSize(Width + 24, Height + 54).Center().SetDraggable(true).SetCloseOnEscape(true)
            .OnClose(ResetWindow)
            .AddLabel("星图");
        window = ui.Handle;
        font = ui.Last.Rect.GetComponentInChildren<TMP_Text>(true).font;
        ui.Last.SetVisible(false);
        var area = ((RectTransform)window.Rect.parent).rect;
        float scale = 0.82f * Mathf.Min(area.width / (Width + 24), area.height / (Height + 54));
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

    private (Image background, TMP_Text text) Button(int x, int y, int w, int h, string title, Action click, int bg = Tile, int fg = White, int size = 16)
    {
        var image = Box(x, y, w, h, bg);
        Link(image, click);
        return (image, Label(x, y, w, h, title, fg, size, TextAlignmentOptions.Midline));
    }

    private static void Link(Image image, Action click, Image artwork = null)
    {
        image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = artwork ?? image;
        var colors = button.colors;
        colors.highlightedColor = new Color(1.35f, 1.35f, 1.35f);
        colors.pressedColor = Color.gray;
        button.colors = colors;
        button.onClick.AddListener(() => click());
    }

    private void SelectStation(int id)
    {
        ResetStationDetail();
        station = id;
        route = -1;
        if (refreshSelection != null) { refreshSelection(); return; }
        page = Page.Map;
        Draw();
    }

    private void SelectRoute(int id)
    {
        ResetStationDetail();
        route = id;
        if (refreshSelection != null) { refreshSelection(); return; }
        Draw();
    }

    private void Act(Action action)
    {
        try { action(); }
        catch (Exception ex) { log.Warning(ex.Message); Draw(notice: ex.Message); return; }
        Draw();
    }

    private void Draw(int? choice = null, string notice = "", string order = "", Action accept = null, Investment proposal = null)
    {
        refreshSelection = null;
        ClearMotion();
        refreshBudget = null;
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
        Label(14, 8, 120, 34, $"第 {day} 天   {((day - 1) % 7 >= 5 ? "周末" : "平日")}", Blue, 16);
        cash = Label(130, 8, 168, 34, BalanceText(), White, 14);
        Button(908, 10, 42, 30, "指南", () => Navigate(Page.Guide), page == Page.Guide ? Gold : Tile,
            page == Page.Guide ? Ink : Gold, 14);
        try
        {
            view = Forecast.Read(view, day);
            ledger = view.State;
        }
        catch (Exception ex) { Label(24, 96, 900, 48, ex.Message, Gold); return; }


        int count = 0, active = 0;
        long earnings = 0;
        foreach (var line in ledger.Lines)
        {
            if (line.Built) count++;
            if (line.Running) active++;
            earnings += line.Earnings;
        }
        if (firstVisit && count == 0 && !ledger.Land.HasActivity && ledger.Fleet.Ships.Count == 0) page = Page.Guide;
        firstVisit = false;
        string forecast = ledger.Settled(day) ? "今日已结算" : $"今晚预计  +{traffic.Payout:N0}";
        Label(299, 8, 125, 34, forecast, traffic.Net < 0 ? Gold : Teal, 14);
        void Tab(int x, string title, Page target) =>
            Button(x, 10, 64, 30, title, () => Navigate(target),
                page == target ? Teal : Tile, page == target ? Ink : White, 14);
        if (page == Page.Guide) { DrawGuide(); return; }
        Tab(429, "航线星图", Page.Map);
        Tab(497, "客流预测", Page.Flow);
        Tab(565, "区域地产", Page.Land);
        Tab(633, "公司资产", Page.Assets);
        Tab(701, "经营日报", Page.Report);
        Tab(769, "船队调度", Page.Fleet);
        Tab(837, "星系发展", Page.Cities);
        Box(638, 50, 312, 390, Panel);
        if (page == Page.Cities) { DrawCities(); return; }
        if (page == Page.Fleet)
        {
            if (draft == null || proposal != null) refreshBudget = () => Draw(proposal: proposal);
            DrawFleet(proposal, notice);
            return;
        }
        if (page == Page.Report) { DrawReports(); return; }
        if (page == Page.Land)
        {
            if (accept != null) refreshBudget = () => Draw(notice: "余额已变化，请重新确认交易。");
            DrawEstate(order, accept);
            Box(10, 448, 940, 1, Tile);
            string service = traffic.Dispatch ? Signed(traffic.Net) : traffic.Expenses > 0 ? "停班" : "0";
            Label(16, 450, 928, 30, notice.Length > 0 ? notice :
                $"今晚   运输 {service}    地产净租 +{traffic.Rent}    合计 +{traffic.Payout}      |      入睡结算，次日更新地价与出租率",
                notice.Length > 0 ? Gold : Dim, 15);
            return;
        }
        if (choice.HasValue) { DrawInvestment(choice.Value); return; }
        if (page == Page.Assets) DrawAssets(count, active, earnings);
        else if (page == Page.Flow) DrawTraffic();
        else
        {
            Action redraw = null;
            redraw = CaptureRegion(() => DrawMap(() => { ClearMotion(); redraw(); }));
        }
        void Details()
        {
            if (route < 0) DrawStation();
            else DrawRoute();
        }
        if (page == Page.Map)
        {
            var refresh = CaptureRegion(Details);
            refreshSelection = () =>
            {
                mapScroll.StopMovement();
                HighlightSelection();
                refresh();
            };
        }
        else Details();
        Box(10, 448, 940, 1, Tile);
        Label(16, 450, 928, 30, notice.Length > 0 ? notice :
            !traffic.Dispatch && traffic.Expenses > 0 ? $"运输亏损超出租金，今日停班。地产净租 +{traffic.Rent}。请调整配船或暂停亏损航线。" :
            $"持有 {count} / {Network.Routes.Length}    运营 {active}    航线累计 {Signed(earnings)}   今晚净租 +{traffic.Rent}     |     送达 {traffic.Trips} 人    换乘 {traffic.Transfers} 次    未运 {traffic.Missed} 人     |     入睡结算",
            notice.Length > 0 || traffic.Net < 0 ? Gold : Dim, 15);
    }

    private int ColorOf(int id) => traffic.Lines[id].Blocked > 0 ? Coral : ledger.Lines[id].Running ? Teal : ledger.Lines[id].Built ? Gold : Planned;


    private const int Coral = 0xFF907A;
    private static string Signed(long value) => value.ToString("+0;-0;0");

    private void DrawTraffic()
    {
        var actual = DailyReport.Capture(day, traffic);
        int[] values = { traffic.Demand, actual.Trips, actual.Transfers, actual.Missed };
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
            int y = 140 + i * 28, demand = traffic.Requested[i], served = traffic.Dispatch ? traffic.Served[i] : 0;
            Label(24, y, 60, 24, purposes[i]);
            Box(88, y + 7, 200, 10, Tile);
            if (demand > 0) Box(88, y + 7, 200f * served / demand, 10, i == 0 ? Blue : i == 1 ? Teal : Gold);
            Label(302, y, 116, 24, $"{served} / {demand}", White, 15);
        }
        if (actual.Shortfall > 0)
        {
            Label(428, 134, 192, 26, "停班保护 · 未发船", Gold);
            Label(428, 164, 192, 26, "实际票款与运输成本为 0", White, 14);
            Label(428, 194, 192, 26, $"预计入账 +{actual.Paid}（净租）", Teal, 14);
            Label(24, 260, 590, 30, $"停班前计划   送达 {traffic.Trips} 人   票款 {traffic.Revenue}   运输净额 {Signed(traffic.Net)}", Dim);
            Label(24, 300, 590, 30, $"净租抵扣后仍差 {actual.Shortfall} 点，试试减班或调整船队。", Gold);
            return;
        }
        Label(428, 134, 192, 23, $"绕行 {traffic.Diverted}   直通段 {traffic.Through}", Blue, 14);
        Label(432, 180, 190, 23, $"商业 {traffic.Retail}   维护 {traffic.Maintenance}", Gold, 15);
        Label(428, 157, 194, 23, $"票款 {traffic.Revenue}   航运 {traffic.Expenses + traffic.FleetCost}", White, 14);
        Label(432, 203, 190, 23, $"运输净额   {Signed(traffic.Net)}", traffic.Net < 0 ? Coral : Teal);
        Label(16, 240, 600, 30, "拥堵位置     /     按流失人数排列，点击查看详情", Gold);
        int rank = 0;
        var blocks = new System.Collections.Generic.List<(int lost, int id, bool stop)>();
        for (int i = 0; i < traffic.Lines.Length; i++)
            if (traffic.Lines[i].Blocked > 0) blocks.Add((traffic.Lines[i].Blocked, i, false));
        for (int i = 0; i < traffic.Stops.Length; i++)
            if (traffic.Stops[i].Blocked > 0) blocks.Add((traffic.Stops[i].Blocked, i, true));
        blocks.Sort((a, b) => b.lost.CompareTo(a.lost));
        foreach (var block in blocks)
        {
            if (rank == 10) break;
            int id = block.id;
            int x = 12 + rank / 5 * 310, y = 270 + rank % 5 * 29;
            string target = block.stop ? Network.Stations[id].Short + "站" : $"{id + 1:00}  {Network.Routes[id].Name}";
            Button(x, y, 304, 26, "", () => { if (block.stop) SelectStation(id); else SelectRoute(id); });
            Label(x + 8, y, 33, 26, $"#{++rank}", Gold, 13);
            Label(x + 42, y, 147, 26, target, White, 14);
            Label(x + 190, y, 104, 26, $"流失 {block.lost}", Coral, 14, TextAlignmentOptions.MidlineRight);
        }
        if (rank == 0)
            Label(18, 286, 590, 42, traffic.Demand == 0 ? "开通航线后，这里会显示沿线需求。" : "当前班次能满足全部可达需求。", Dim);
        Label(16, 416, 610, 24, $"普通转快车 {traffic.LocalToFast} 次    /    仅统计已连通站点，换乘分段购票。", Dim, 14);
    }

    private const int AssetRows = 12, AssetsPerPage = AssetRows * 2;
    private int assetPage, cityPage, landPage;

    private void Pager(int x, int y, int current, int pages, Action<int> select)
    {
        if (pages <= 1) return;
        Button(x, y, 32, 26, "<", () => select((current + pages - 1) % pages));
        Label(x + 34, y, 56, 26, $"{current + 1}/{pages}", Dim, 14, TextAlignmentOptions.Midline);
        Button(x + 92, y, 32, 26, ">", () => select((current + 1) % pages));
    }

    private void DrawAssets(int count, int active, long earnings)
    {
        Label(16, 50, 150, 34, $"盈利榜   {active}/{count} 运营", Teal);
        int value = Infrastructure.Value(ledger);
        Label(162, 50, 156, 34, $"估值 {value:N0}", Gold, 15);
        void Sort(int x, string label, Ranking mode) =>
            Button(x, 52, 96, 30, label, () => { ranking = mode; assetPage = 0; Draw(); },
                ranking == mode ? Teal : Tile, ranking == mode ? Ink : White, 15);
        Sort(320, "今日试算", Ranking.Forecast);
        Sort(424, "近七日", Ranking.Week);
        Sort(528, "历史累计", Ranking.Lifetime);
        string hint = ranking == Ranking.Forecast ? (traffic.Dispatch || active == 0 ? "按计划净额排序，点航段查看详情" : "计划亏损，今日停班。以下为试算净额") :
            ranking == Ranking.Week ? (ledger.History.Latest == null ? "首次结算后显示" : $"截至第 {ledger.History.Latest.Day} 天的七日实收净额") :
            $"全线累计净额 {Signed(earnings)}，含旧档";
        Pager(500, 85, assetPage, (count + AssetsPerPage - 1) / AssetsPerPage, p => { assetPage = p; Draw(); });
        Label(16, 86, 480, 24, hint + (value > 0 ? $"    /    预计日回报率 {100.0 * traffic.Payout / value:F2}%" : ""), Dim, 14);
        if (count == 0) Label(20, 170, 600, 60, "尚未持有航线。返回星图，点编号查看建设报价。", Dim);
        int index = 0;
        foreach (var item in ledger.History.Rank(ledger, traffic, ranking))
        {
            if (index / AssetsPerPage != assetPage) { index++; continue; }
            int id = item.id, x = 14 + index % AssetsPerPage / AssetRows * 309, y = 115 + index % AssetRows * 27;
            string amount = item.included ? Signed(item.net) : ranking == Ranking.Forecast ? "停运" : "暂无";
            int color = !item.included || item.net == 0 ? Dim : item.net < 0 ? Coral : Teal;
            Button(x, y, 302, 25, "", () => SelectRoute(id), id == route ? Blue : Tile);
            Label(x + 9, y, 32, 25, item.included ? $"#{index + 1}" : "—", id == route ? Ink : Gold, 14);
            Label(x + 46, y, 174, 25, $"{id + 1:00}   {Network.Routes[id].Name}", id == route ? Ink : White, 14);
            Label(x + 204, y, 90, 25, amount, id == route ? Ink : color, 14, TextAlignmentOptions.MidlineRight);
            index++;
        }
    }

    private void DrawStation()
    {
        if (DrawStationDetail()) return;
        int id = station, level = ledger.Levels[id];
        var s = Network.Stations[id];
        var area = traffic.Areas[id];
        int stage = TransitArt.Stage(area.Level);
        Label(650, 54, 120, 28, s.Name, White, 18);
        void Growth()
        {
            previewStage = stage;
            stationDetail = StationDetail.Growth;
            RefreshStationDetail();
        }
        Button(770, 55, 66, 25, "看成长", Growth, Tile, Gold, 14);
        Button(842, 55, 44, 25, "城市", () => OpenCityDetail(id), Tile, Blue, 14);
        Button(892, 55, 44, 25, "地产", () => OpenEstateDetail(id), Tile, Teal, 14);
        var scene = Box(648, 86, 291, 142, Ink);
        Link(scene, Growth);
        Glow(794, 165, 312, 184, 0x164964);
        StationScene(TransitArt.Station(id, area.Level), 794, 224, 310, 134);
        var stop = traffic.Stops[id];
        string zone = traffic.Dispatch && stop.Connection ? s.Zone + " · 缓急接续" : s.Zone + " · " + s.Industry;
        Label(654, 230, 280, 20, $"{Stages[stage]}    {zone}    繁荣 {area.Prosperity}", Gold, 14);
        Label(654, 250, 280, 20, $"人口 {area.Population:N0}    岗位 {area.Jobs:N0}    地价 {ledger.Land.LandPrice(id)}", White, 14);
        Label(654, 270, 280, 20, $"地块 {Estate.Count(id)} 宗   租金 {ledger.Land.RentRate(id)}%   日净租 +{ledger.Land.DistrictRent(id)}", Dim, 14);
        if (level > 0)
        {
            Label(654, 291, 280, 20, $"Lv.{level}   席位 {ledger.At(id, true)}/{Network.Capacity(level)}   进站 {stop.Entries}   出站 {stop.Exits}", Teal, 14);
            Label(654, 311, 280, 20, $"吞吐 {stop.Used}/{stop.Capacity}   换乘 {stop.Transfers}   流失 {stop.Blocked}", stop.Blocked > 0 ? Coral : Blue, 14);
            if (ledger.CanUpgrade(id))
                Label(654, 331, 280, 20, $"升级后吞吐 {Infrastructure.Capacity(level + 1, ledger.Equipment[id]):N0} 人   /   {Network.UpgradeCost(level):N0} 点", Gold, 14);
            Button(654, 355, 280, 31, $"扩站与设施   {Infrastructure.Used(ledger.Equipment[id])}/{Infrastructure.Slots(level)} 槽   ·   试算", () => Draw(-1), Teal, Ink);
        }
        else
        {
            Label(654, 310, 280, 26, $"首条航线含简易站 · {Traffic.Throughput(1)} 人/日", Teal);
            Label(654, 340, 280, 28, "规划线路时自动建设航站", Dim, 15);
        }
        StartRouteHere(id);
    }

    private void StartRouteHere(int first, int second = -1)
    {
        if (ledger.Fleet.Routes.Count >= Fleet.MaxLines) return;
        Button(654, 391, 280, 36, second < 0 ? "从本站规划线路" : "沿此航段规划线路", () =>
        {
            BeginItinerary();
            LinePlanning.Extend(draft, first);
            if (second >= 0) LinePlanning.Extend(draft, second);
            Draw();
        }, Tile, Teal);
    }

    private void DrawRoute()
    {
        int id = route;
        var edge = Network.Routes[id];
        var line = ledger.Lines[id];
        int full = line.Running ? -1 : ledger.FullStation(edge);
        var plan = line.Running || full >= 0 ? traffic : view.Preview(id);
        var flow = plan.Lines[id];
        Label(654, 56, 280, 32, $"{id + 1:00}    {edge.Name}", White, 20);
        RouteScene(edge.A, edge.B, 650, 87, 288, 68, line.Running ? Teal : Planned);
        Label(654, 156, 280, 20, $"{line.Status}    每百人 {Infrastructure.Rate(edge, line.Fare)} 点    航程 {Infrastructure.Minutes(edge, line.Grade)} 分", Dim, 15);
        if (full >= 0)
        {
            Label(654, 177, 280, 20, $"{(line.Built ? "停运" : $"建设 {edge.Cost}")}    需要航站席位");
            Label(654, 198, 280, 20, "腾出席位后可试算客流", Gold);
        }
        else
        {
            string prefix = line.Running ? (plan.Dispatch ? "今日" : "计划") : "开行后";
            Label(654, 177, 280, 20, $"{prefix} {flow.Riders} / {flow.Capacity} 人    流失 {flow.Blocked}", flow.Blocked > 0 ? Coral : Blue);
            Label(654, 198, 280, 20, $"票款 {flow.Revenue}    成本 {flow.Cost}    净额 {Signed(flow.Net)}", flow.Net < 0 ? Coral : Teal);
        }
        if (line.Built)
        {
            string last = line.LastRiders < 0 ? "暂无客流" : $"{line.LastRiders} 人  {Signed(line.LastNet)}";
            Label(654, 219, 280, 20, $"已运营 {line.Count} 天    累计净额 {Signed(line.Earnings)}", White, 15);
            Label(654, 240, 280, 20, line.Last == 0 ? "尚无结算记录" : $"上次  第 {line.Last} 天   {last}", Dim, 15);
            Label(654, 261, 280, 20, $"自营班次  {flow.Departures} / {Traffic.Slots(line.Grade)}", Blue, 15);
        }
        else
        {
            Label(654, 222, 280, 24, $"建设 {edge.Cost}    含两端简易站");
            if (full < 0)
                Label(654, 249, 280, 24, $"铺设后须开线配船", plan.Net < 0 ? Coral : Teal);
        }
        if (full >= 0)
        {
            Label(654, 282, 280, 24, "席位已满，升级或暂停其他航线", Gold);
            Button(654, 310, 280, 36, "查看" + Network.Stations[full].Name, () => SelectStation(full), Gold, Ink);
        }
        else
        {
            string hint = flow.Manual && flow.Departures == 0 ? "待配船 · 在船队调度中安排班次" :
                !plan.Dispatch ? "租金不足抵亏，当天停班" : plan.Net < 0 ? "由地产净租补贴运输亏损" :
                flow.Manual ? "由自有船队运营" : "保留沿线接驳";
            Label(654, 282, 280, 24, hint, plan.Net < 0 ? Coral : Dim);
            if (!line.Built) Button(654, 310, 280, 36, $"建设试算   /   {edge.Cost} 信用点", () => Draw(-1), Teal, Ink);
            else Button(654, 310, 280, 36, line.Running ? "暂停运营" : "恢复运营",
                        () => Act(() => Ledger.SetRunning(id, !line.Running)), line.Running ? Gold : Teal, Ink);
        }
        if (line.Built)
        {
            string status = line.Remaining > 0 ? $"施工余 {line.Remaining} 晚" : Infrastructure.Tracks[line.Grade];
            Button(654, 352, 280, 34, $"{status} · {Infrastructure.Fares[line.Fare]}票  /  调价扩建", () => Draw(-1), Blue, Ink, 15);
        }
        StartRouteHere(edge.A, edge.B);
    }
}
