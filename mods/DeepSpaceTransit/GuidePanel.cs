using System;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private Page? returnPage;
    private (int station, int route, int parcel) returnSelection;

    private void RememberData()
    {
        if (!InData) return;
        returnPage = page;
        returnSelection = (station, route, parcel);
    }

    private void ReturnToData()
    {
        page = returnPage.Value;
        (station, route, parcel) = returnSelection;
        ResetFleetSelection();
        draft = null;
        stationDetail = StationDetail.Overview;
        Draw();
    }

    private void Navigate(Page target)
    {
        if (target is Page.Guide or Page.Map or Page.Fleet) RememberData();
        ResetDispatch();
        ResetStationDetail();
        draft = null;
        turns = null;
        adviceView = null;
        analysisOpen = false;
        if (target == Page.Assets && page == Page.Guide) { ranking = Ranking.Forecast; assetPage = 0; route = -1; }
        if (target == Page.Land) { SelectDistrict(station); return; }
        if (target == Page.Flow)
        {
            congestionPage = 0;
            var blocks = Congestion.Ranked(traffic);
            if (blocks.Count > 0)
            {
                var first = blocks[0];
                if (first.stop) station = first.id;
                route = first.stop ? -1 : first.id;
            }
            else route = -1;
        }
        page = target;
        Draw();
    }

    private void QuoteFirstShip(int id)
    {
        ResetFleetSelection();
        page = Page.Fleet;
        fleetPage = FleetPage.Routes;
        fleetLine = id;
        previewFirstShip = true;
        Draw();
    }

    private int BusiestStop(Itinerary line)
    {
        int best = line.Path[0];
        foreach (int id in line.Path)
            if (traffic.Stops[id].Used > traffic.Stops[best].Used) best = id;
        return best;
    }

    private void Locate(int id, int edge = -1, bool estate = false)
    {
        RememberData();
        ResetStationDetail();
        page = Page.Map;
        station = id;
        route = edge;
        if (layer == Layer.Arrivals) layer = Layer.Network;
        if (estate) { layer = Layer.Price; stationDetail = StationDetail.Estate; }
        mapZoom = LocalZoom;
        mapOffset = edge < 0 ? FocusMap(id) : (FocusMap(id) + FocusMap(Network.Routes[edge].Other(id))) * .5f;
        Draw();
    }

    private void ManageLine(int id, bool analysis = false, int edge = -1)
    {
        RememberData();
        ResetFleetSelection();
        fleetLine = id;
        fleetPage = FleetPage.Routes;
        page = Page.Fleet;
        analysisOpen = analysis;
        dispatchFocus = edge;
        Draw();
    }

    private void GuideTile(int index, int art, string title, string caption, Action action, int tone = Blue)
    {
        int y = 108 + index * 107;
        var tile = Surface(650, y, 288, 96, action == null ? Panel : 0x1E4057);
        if (action != null)
        {
            Link(tile, action);
            Label(913, y, 23, 96, ">", Teal, 18);
        }
        if (art < 9) StationScene(art, 697, y + 79, 90, 70);
        else if (art >= TransitArt.ShipStart) Picture(art, 648, y + 23, 50);
        else Picture(art, 654, y + 7, 82);
        Label(749, y + 11, 168, 32, title, action == null ? Dim : White, 17);
        Label(749, y + 42, 165, 42, caption, action == null ? Dim : tone, 14);
    }

    private void DrawFirstService(Investment order)
    {
        // A quote belongs to this screen only. Closing the window or changing tabs discards it.
        refreshBudget = () => Draw(proposal: order);
        var edge = Network.Routes[0];
        var ship = Fleet.Models[0];
        var next = order.Result;
        Surface(10, 50, 618, 390, Grid);
        Box(12, 52, 614, 229, Blue).sprite = Sky();
        Glow(327, 192, 480, 154, 0x246484);
        Label(36, 68, 550, 40, edge.Name, White, 25);
        RouteScene(edge.A, edge.B, 42, 119, 552, 110, Teal, 0);
        Label(36, 246, 550, 29, Fmt($"普通往返    /    {ship.Name}    ·    每班 {ship.Seats} 座"), Blue);
        Reading(24, 290, 190, Tr("预计送达"), Riders, Served(next));
        Reading(222, 290, 190, Tr("运营支出"), Cost, Operating(next));
        Reading(420, 290, 192, Tr("今晚入账"), Income, next.Payout);
        Label(36, 380, 550, 36, !next.Dispatch ? Tr("目前预计停班，建议先检查运营成本。") : Tr("明天按 Home，在「数据中心 → 收支」查看日报。"), Dim);

        Label(656, 65, 268, 36, Tr("首航方案"), White, 21);
        Label(656, 113, 273, 28, Fmt($"铺线及两座简易站    {edge.Cost} 点"), Blue);
        Label(656, 148, 273, 28, Fmt($"{ship.Name} 1 艘    {ship.Price} 点"), Blue);
        Box(656, 192, 274, 1, Planned);
        Label(656, 202, 275, 36, Fmt($"合计支出  {order.Cost:N0} 点"), Gold, 20);
        long left = (long)balance - order.Cost;
        Label(656, 245, 275, 35, left < 0 ? Fmt($"还差 {-left:N0} 点") : Fmt($"当铺将剩余 {left:N0} 点"), left < 0 ? Coral : Gold, 17);
        Label(656, 281, 278, 31, left < 0 ? Tr("攒够信用点再来，尚未扣款。") : Tr("与当铺共用余额，请留好进货款。"), Dim, 15);
        if (left >= 0)
            Button(654, 324, 280, 42, Fmt($"确认支付 {order.Cost:N0} 点并开通"), () => Act(() => Ledger.Invest(order)), Gold, Ink, 17);
        Button(654, 380, 280, 40, Tr("返回指南"), () => Draw());
    }

    private void DrawCompanyReset()
    {
        var account = GameAccount.Current;
        var preview = view;
        var confirmation = board;
        void Confirm()
        {
            if (window == null || board != confirmation || InLesson) return;
            Act(() =>
            {
                account.ResetCompany(preview);
                ResetCompanyView();
            }, Tr("运输公司已重置。请照常保存游戏以保留更改。"));
        }

        int owned = 0;
        foreach (var plot in ledger.Land.Plots)
            if (plot.Owned) owned++;
        Surface(10, 50, 618, 390);
        Label(36, 72, 568, 42, Tr("重置运输公司"), Coral, 25);
        Label(36, 122, 568, 54, Tr("将清除全部航道、车站、线路、飞船、地产和经营记录。"), White, 18);
        Reading(24, 190, 190, Tr("航线"), Coral, ledger.Fleet.Routes.Count);
        Reading(222, 190, 190, Tr("船数"), Coral, ledger.Fleet.Ships.Count);
        Reading(420, 190, 192, Tr("自有地块"), Coral, owned);
        Label(36, 278, 568, 54, Tr("各站人口和地价将恢复为本版的开局值。"), Blue, 17);
        Label(36, 337, 568, 76, Tr("当铺余额、日期和游戏进度不变，已投入的信用点不退还。"), Teal, 17);

        StationScene(TransitArt.Station(0, 0), 794, 175, 160, 108);
        Label(660, 184, 268, 86, Tr("仅影响当前存档，无法撤销。请先备份存档。"), Gold, 17);
        Button(654, 294, 280, 46, Tr("取消"), () => Draw(), Teal, Ink, 18);
        Button(654, 365, 280, 40, Tr("确认重置"), Confirm, 0x593141, Coral, 17);
    }

    private void DrawGuide(Investment proposal, string notice)
    {
        if (proposal != null)
        {
            if (proposal.Source == ledger && proposal.Day == day) { DrawFirstService(proposal); return; }
            notice = Tr("公司情况已变化，请重新查看首航方案。");
        }
        if (notice.Length > 0) Label(16, 447, 925, 32, notice, Gold);
        else if (!InLesson && view.HasRecord)
            Button(730, 447, 208, 30, Tr("重置运输公司"), () => Draw(confirmReset: true), Panel, Coral, 14);
        var fleet = ledger.Fleet;
        var starter = Network.Routes[0];
        bool offer = ledger.CanStartService;
        bool fresh = offer || !ledger.HasTracks && fleet.Routes.Count == 0;
        var waiting = fleet.Routes.Find(l => !l.Paused && !fleet.Ships.Exists(s => s.Line == l.Id));
        var active = fleet.Routes.Find(l => traffic.Runs.Exists(r => r.Route.Id == l.Id));
        int district = active == null ? starter.A : BusiestStop(active);
        int price = Fleet.Models[0].Price;
        bool launching = active != null && fleet.Routes.Count == 1 &&
            ledger.Lines[active.Edge(0)] is { Count: 0 } first && first.Opened == day && !ledger.Settled(day);
        bool starting = fresh || active == null && (waiting != null || fleet.Routes.Count == 0);
        bool suspended = !traffic.Dispatch && traffic.Expenses > 0;
        var blocks = Congestion.Ranked(traffic);

        void Report()
        {
            reportOffset = 0;
            Navigate(Page.Report);
        }

        void Start()
        {
            ResetFleetSelection();
            BeginItinerary();
            if (fresh)
            {
                LinePlanning.Extend(draft, starter.A);
                LinePlanning.Extend(draft, starter.B);
                mapZoom = LocalZoom;
                mapOffset = FocusMap(starter.A);
            }
            Draw();
        }

        Surface(10, 50, 618, 390, Grid);
        Box(12, 52, 614, 235, Blue).sprite = Sky();
        Glow(466, 187, 330, 212, 0x246484);
        Glow(174, 203, 318, 128, 0x154669);
        StationScene(TransitArt.Station(district, traffic.Areas[district].Level), 466, 269, 274, 194);
        Picture(TransitArt.ShipStart + (starting || launching ? 0 : 1), -6, 116, 170);
        Glyph(TransitGlyph.Spark, 36, 72, 18, Gold);
        Label(64, 65, 246, 32, starting ? Tr("新手起步") : Tr("今日建议"), Teal, 16);
        void Suggest(string title, string reason, string action, Action open)
        {
            Label(36, 287, 570, 42, title, White, 26);
            Label(36, 334, 570, 29, reason, Blue, 16);
            Button(36, 376, 245, 43, action, open, Teal, Ink, 18);
        }
        if (offer)
            Suggest(Tr("开通第一条航线"), Fmt($"{starter.Name}    铺线 {starter.Cost} 点   ·   首船 {price} 点"), Tr("查看首航方案"),
                () => PreviewFleet(() => Investment.FirstService(ledger, day)));
        else if (fresh)
            Suggest(Tr("为闲置船开线"), Fmt($"{starter.Name}    铺线 {starter.Cost} 点，开通后可调配已有飞船。"), Tr("查看铺线费用"), Start);
        else if (suspended)
            Suggest(Tr("今日预计停班"), Fmt($"净租抵扣后还差 {-traffic.Net - traffic.Rent:N0} 点，今日只收租金"), Tr("检查运输收支"), () => Navigate(Page.Flow));
        else if (waiting != null)
            Suggest(Tr("为线路配船"), waiting.Name + (fleet.Ships.Exists(s => s.Model == 0 && s.Line == 0)
                ? Tr("    优先调入闲置小型接驳船，无需购船") : Fmt($"    小型接驳船 {price} 点")), Tr("安排第一艘船"), () => QuoteFirstShip(waiting.Id));
        else if (launching)
            Suggest(Tr("已开通，今晚自动运营"), Fmt($"预计送达 {traffic.Trips:N0} 人，入睡结算后到「数据中心 → 收支」查账。"),
                Tr("查看线路调度"), () => ManageLine(active.Id));
        else if (blocks.Count > 0)
        {
            var block = blocks[0];
            int id = block.id;
            if (block.stop)
                Suggest(Phrase(Network.Stations[id].Short, Tr("站吞吐已满")), Fmt($"预计流失 {block.lost:N0} 人"), Tr("查看车站设施"), () => Locate(id));
            else
            {
                var edge = Network.Routes[id];
                int line = Congestion.Service(traffic, id);
                Suggest(Fmt($"该航段预计有 {block.lost:N0} 人未登船"), edge.Name + Tr("    航段运力不足"),
                    line > 0 ? Tr("调配运力") : Tr("查看航段"), () => { if (line > 0) ManageLine(line, edge: id); else Locate(edge.A, id); });
            }
        }
        else if (fleet.Routes.Count == 0)
            Suggest(Tr("规划运营线路"), Tr("可沿已建航道选站配船"), Tr("规划线路"), Start);
        else if (active == null)
            Suggest(Tr("当前没有排班"), Tr("检查暂停的线路与沿线航段"), Tr("检查线路"), () => ManageLine(fleet.Routes[0].Id));
        else
            Suggest(Tr("当前运力充足"), Fmt($"预计送达 {traffic.Trips:N0} 人    入账 +{traffic.Payout:N0} 点"), Tr("查看经营数据"), () => Navigate(Page.Data));

        IconButton(TransitGlyph.Spark, 296, 376, 303, 43, Tr("新手教程 · 免费演练"), StartTutorial, Tile, Gold, 17);
        Label(656, 60, 168, 38, offer ? Tr("其他起步方式") : starting ? Tr("起步清单") : Tr("经营速览"), White, 19);
        Label(851, 62, 88, 34, Tr("入睡结算"), Dim, 14);
        if (offer)
        {
            GuideTile(0, 4, Tr("单独铺线"), Tr("手动选站，另配船"), Start);
            GuideTile(1, 8, Tr("浏览星图"), Tr("从新希望出发"), () => Locate(starter.A));
            GuideTile(2, TransitArt.Building(Use.Housing), Tr("先买地"), Tr("查看沿线地块"), () => Locate(district, estate: true));
        }
        else if (starting)
        {
            GuideTile(0, 4, Tr("01   铺设航线"), fresh ? starter.Name : Tr("规划运营线路"), fresh || waiting == null ? Start : () => ManageLine(waiting.Id));
            GuideTile(1, TransitArt.ShipStart, Tr("02   配备飞船"), waiting == null ? Tr("开线后可用") : waiting.Name,
                waiting == null ? null : () => QuoteFirstShip(waiting.Id));
            GuideTile(2, TransitArt.Building(Use.Housing), Tr("选做   开发地产"), Tr("查看沿线地块"), () => Locate(district, estate: true));
        }
        else
        {
            GuideTile(0, 8, Tr("客流缺口"), suspended ? Tr("停班保护") : Fmt($"未登船 {traffic.Missed:N0} 人"), () => Navigate(Page.Flow), Riders);
            if (ledger.History.Days.Count == 1)
                GuideTile(1, TransitArt.ShipStart, Tr("首份日报"), Fmt($"已入账 {ledger.History.Latest.Paid:N0} 点"), Report, Income);
            else if (launching)
                GuideTile(1, TransitArt.ShipStart, Tr("今晚收支"), Fmt($"预计入账 {traffic.Payout:N0} 点"), Report, Income);
            else
                GuideTile(1, TransitArt.ShipStart + 1, Tr("航线收益"), Fmt($"运输净额 {Signed(traffic.Payout - traffic.Rent)} 点"), () => Navigate(Page.Assets));
            GuideTile(2, TransitArt.Building(Use.Housing), Tr("沿线地产"), Fmt($"日净租 +{traffic.Rent:N0} 点"), () => Locate(district, estate: true), Rent);
        }
    }
}
