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
    private const int Ink = 0x081528, Panel = 0x192F4A, Tile = 0x284969, Grid = 0x112942;
    private const int White = 0xF0F7FF, Dim = 0xABC4DC, Teal = 0x5CE9CE, Gold = 0xFFD280;
    private const int Planned = 0x587B97, Blue = 0x83D4FF;
    private CustomUIWindow window;
    private RectTransform board;
    private TMP_FontAsset font;
    private TMP_Text cash;
    private ModLog log;
    private Ledger ledger;
    private int station, route = -1, balance, day;
    private enum Page { Guide, Map, Fleet, Data, Report, Flow, Assets, Vessels, Land, Cities }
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
        station = parcel = reportOffset = congestionPage = cityPage = assetPage = landPage = pathPage = 0;
        mapZoom = LocalZoom;
        mapOffset = FocusMap(2);
        citySort = CitySort.People;
        cityDetail = CityDetail.Analysis;
        layer = Layer.Network;
        ranking = Ranking.Forecast;
        route = -1;
        page = Page.Guide;
        returnPage = null;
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
        if (window != null && page == Page.Fleet) AnimateDispatch();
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
        if (h >= 24 && w >= 26) Skin(image, Finish.Key);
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
        colors.fadeDuration = .09f;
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
        try
        {
            view = Forecast.Read(view, day);
            ledger = view.State;
        }
        catch (Exception ex) { Label(24, 96, 900, 48, ex.Message, Gold); return; }

        string forecast = ledger.Settled(day) ? "今日已结算" : $"今晚预计  +{traffic.Payout:N0}";
        if (InData) returnPage = null;
        var root = board;
        try
        {
            DrawConsole(forecast);
            DrawContent(choice, notice, order, accept, proposal);
        }
        finally { board = root; }
    }

    private void DrawContent(int? choice, string notice, string order, Action accept, Investment proposal)
    {
        if (page == Page.Guide) { DrawGuide(); return; }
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
            DrawEstate(order, accept, notice);
            return;
        }
        if (InData)
        {
            if (page == Page.Data) DrawOverview();
            else if (page == Page.Vessels) DrawVessels();
            else
            {
                if (page == Page.Assets) DrawAssets();
                else DrawTraffic();
                DrawDataSelection();
            }
            return;
        }
        if (choice.HasValue) { DrawInvestment(choice.Value); return; }
        Action redraw = null;
        redraw = CaptureRegion(() => DrawMap(() => { ClearMotion(); redraw(); }));
        void Details()
        {
            if (route < 0) DrawStation();
            else DrawRoute();
        }
        var refresh = CaptureRegion(Details);
        refreshSelection = () =>
        {
            mapScroll.StopMovement();
            HighlightSelection();
            refresh();
        };
        if (notice.Length > 0 || !traffic.Dispatch && traffic.Expenses > 0)
            Label(16, 450, 928, 30, notice.Length > 0 ? notice : "运输亏损超过净租，今日停班。请检查班次与票价。", Gold, 15);
        else
        {
            Button(12, 452, 136, 28, "全域地产", () => SelectDistrict(station), Tile, Teal, 14);
            Button(156, 452, 136, 28, "城市图册", () => Navigate(Page.Cities), Tile, Blue, 14);
            if (traffic.Missed > 0)
                Button(732, 452, 214, 28, $"未登船 {traffic.Missed:N0} 人   查看拥堵", () => Navigate(Page.Flow), Tile, Gold, 14);
        }
    }

    private int ColorOf(int id) => traffic.Lines[id].Blocked > 0 ? Coral : ledger.Lines[id].Running ? Teal : ledger.Lines[id].Built ? Gold : Planned;


    private const int Coral = 0xFF9686;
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
        Label(16, 240, 600, 30, "拥堵位置    /    流失人数", Gold);
        var blocks = Congestion.Ranked(traffic);
        int pages = (blocks.Count + 9) / 10;
        congestionPage = Math.Min(congestionPage, Math.Max(0, pages - 1));
        void Inspect(int index)
        {
            var item = blocks[index];
            congestionPage = index / 10;
            if (item.stop) station = item.id;
            route = item.stop ? -1 : item.id;
            Draw();
        }
        Pager(500, 241, congestionPage, pages, p => Inspect(p * 10));
        for (int rank = 0; rank < 10 && congestionPage * 10 + rank < blocks.Count; rank++)
        {
            int index = congestionPage * 10 + rank;
            var block = blocks[index];
            int id = block.id;
            int x = 12 + rank / 5 * 310, y = 270 + rank % 5 * 29;
            string target = block.stop ? Network.Stations[id].Short + "站" : $"{id + 1:00}  {Network.Routes[id].Name}";
            Button(x, y, 304, 26, "", () => Inspect(index));
            if (block.stop ? route < 0 && station == id : route == id) Box(x, y, 4, 26, Teal);
            Label(x + 7, y, 36, 26, $"#{index + 1}", Gold, 13);
            Label(x + 42, y, 147, 26, target, White, 14);
            Label(x + 190, y, 104, 26, $"流失 {block.lost}", Coral, 14, TextAlignmentOptions.MidlineRight);
        }
        if (blocks.Count == 0)
            Label(18, 286, 590, 42, traffic.Demand == 0 ? "开通航线后，这里会显示沿线需求。" : "当前班次能满足全部可达需求。", Dim);
        Label(16, 416, 610, 24, $"普通转快车 {traffic.LocalToFast} 次", Dim, 14);
    }

    private const int AssetRows = 12, AssetsPerPage = AssetRows * 2;
    private int assetPage, cityPage, landPage, congestionPage;

    private void Pager(int x, int y, int current, int pages, Action<int> select)
    {
        if (pages <= 1) return;
        Button(x, y, 32, 26, "<", () => select((current + pages - 1) % pages));
        Label(x + 34, y, 56, 26, $"{current + 1}/{pages}", Dim, 14, TextAlignmentOptions.Midline);
        Button(x + 92, y, 32, 26, ">", () => select((current + 1) % pages));
    }

    private void DrawAssets()
    {
        int count = 0, active = 0;
        long earnings = 0;
        foreach (var line in ledger.Lines)
        {
            if (line.Built) count++;
            if (line.Running) active++;
            earnings += line.Earnings;
        }
        Label(16, 50, 150, 34, $"盈利榜   {active}/{count} 运营", Teal);
        int value = Infrastructure.Value(ledger);
        Label(162, 50, 156, 34, $"估值 {value:N0}", Gold, 15);
        void Sort(int x, string label, Ranking mode) =>
            Button(x, 52, 96, 30, label, () => { ranking = mode; assetPage = 0; Draw(); },
                ranking == mode ? Teal : Tile, ranking == mode ? Ink : White, 15);
        Sort(320, "今日试算", Ranking.Forecast);
        Sort(424, "近七日", Ranking.Week);
        Sort(528, "历史累计", Ranking.Lifetime);
        string hint = ranking == Ranking.Forecast ? (traffic.Dispatch || active == 0 ? "航段计划净额" : "计划亏损，今日停班。以下为试算净额") :
            ranking == Ranking.Week ? (ledger.History.Latest == null ? "首次结算后显示" : $"截至第 {ledger.History.Latest.Day} 天的七日实收净额") :
            $"全线累计净额 {Signed(earnings)}，含旧档";
        Pager(500, 85, assetPage, (count + AssetsPerPage - 1) / AssetsPerPage, p => { assetPage = p; Draw(); });
        Label(16, 86, 480, 24, hint + (value > 0 ? $"    /    预计日回报率 {100.0 * traffic.Payout / value:F2}%" : ""), Dim, 14);
        if (count == 0) Label(20, 170, 600, 60, "尚未持有航线。返回星图，点编号查看建设报价。", Dim);
        var ranked = ledger.History.Rank(ledger, traffic, ranking);
        int selected = ranked.FindIndex(item => item.id == route);
        if (selected < 0 || selected / AssetsPerPage != assetPage)
            route = count > 0 ? ranked[assetPage * AssetsPerPage].id : -1;
        int index = 0;
        foreach (var item in ranked)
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
        var scene = Surface(648, 86, 291, 142, 0x081C36);
        Link(scene, Growth);
        Box(650, 88, 287, 138, Blue).sprite = Sky();
        Glow(794, 174, 300, 158, 0x195476);
        Box(762, 227, 64, 2, Blue);
        StationScene(TransitArt.Station(id, area.Level), 794, 224, 310, 134);
        var stop = traffic.Stops[id];
        Button(654, 235, 280, 27, $"{Stages[stage]}    {s.Zone} · {s.Industry}    客流 >", () => { page = Page.Flow; Draw(); }, Grid, Gold, 14);
        if (level > 0)
        {
            Label(656, 267, 282, 25, $"Lv.{level}     吞吐 {stop.Used:N0} / {stop.Capacity:N0}", White, 17);
            Box(656, 296, 274, 5, Ink);
            if (stop.Used > 0 && stop.Capacity > 0)
                Box(656, 296, 274f * stop.Used / stop.Capacity, 5, stop.Blocked > 0 ? Coral : Teal);
            Label(656, 306, 280, 29, $"席位 {ledger.At(id, true)}/{Network.Capacity(level)}       流失 {stop.Blocked:N0} 人",
                stop.Blocked > 0 ? Coral : Blue, 16);
            Button(654, 345, 280, 37, $"扩站与设施    {Infrastructure.Used(ledger.Equipment[id])}/{Infrastructure.Slots(level)} 槽", () => Draw(-1), Teal, Ink);
        }
        else Label(654, 280, 280, 50, $"首条航线含简易站 · {Traffic.Throughput(1)} 人/日", Teal);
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
            int service = Congestion.Service(traffic, id);
            Button(654, 226, 110, 28, "航段数据", () =>
            {
                assetPage = ledger.History.Rank(ledger, traffic, ranking).FindIndex(item => item.id == id) / AssetsPerPage;
                Navigate(Page.Assets);
            }, Tile, Blue, 15);
            if (service > 0)
                Button(772, 226, 162, 28, "调配飞船", () => ManageLine(service, edge: id), Tile, Teal, 15);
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
