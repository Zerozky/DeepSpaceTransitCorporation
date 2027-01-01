using System;
using System.Collections.Generic;
using TMPro;

namespace DeepSpaceTransit;

internal static class Congestion
{
    internal static List<(int lost, int id, bool stop)> Ranked(Traffic traffic)
    {
        var blocks = new List<(int lost, int id, bool stop)>();
        if (!traffic.Dispatch) return blocks;
        for (int i = 0; i < traffic.Lines.Length; i++)
            if (traffic.Lines[i].Blocked > 0) blocks.Add((traffic.Lines[i].Blocked, i, false));
        for (int i = 0; i < traffic.Stops.Length; i++)
            if (traffic.Stops[i].Blocked > 0) blocks.Add((traffic.Stops[i].Blocked, i, true));
        blocks.Sort((a, b) => b.lost.CompareTo(a.lost));
        return blocks;
    }

    // Multiple services can share one track. Use denials recorded for each
    // service, never assume its ID is the same as the physical track number.
    internal static int Service(Traffic traffic, int edge)
    {
        int best = 0, most = -1;
        foreach (var run in traffic.Runs)
        {
            if (Array.IndexOf(run.Edges, edge) < 0) continue;
            int denied = traffic.Operations?.Get(run)?.SeatDenied[edge] ?? 0;
            if (denied > most) { best = run.Route.Id; most = denied; }
        }
        return best;
    }
}

public sealed partial class TransitPanel
{
    private static readonly (Page target, string title)[] DataTabs =
    {
        (Page.Data, "总览"), (Page.Report, "收支"), (Page.Flow, "客流"), (Page.Assets, "航线"),
        (Page.Vessels, "船队"), (Page.Land, "地产"), (Page.Cities, "城市")
    };
    private bool InData => page is not (Page.Guide or Page.Map or Page.Fleet);
    private static string DataTitle(Page target) => Tr(Array.Find(DataTabs, t => t.target == target).title);

    private void DrawDataTabs()
    {
        int x = 10;
        foreach (var tab in DataTabs)
        {
            bool selected = page == tab.target;
            Button(x, 51, 94, 29, Tr(tab.title), () => Navigate(tab.target), selected ? Teal : Tile, selected ? Ink : White);
            x += 100;
        }
        string period = page switch
        {
            Page.Report => ledger.History.Latest == null ? Tr("暂无结算") : Fmt($"已结算至第 {ledger.History.Latest.Day} 天"),
            Page.Land or Page.Cities => Tr("当前站区"),
            Page.Assets when ranking != Ranking.Forecast => Tr("已结算"),
            _ => !traffic.Dispatch && traffic.Expenses > 0 ? Tr("今日停班") : Tr("今日预测")
        };
        Label(722, 50, 222, 32, period, Gold, 15, TextAlignmentOptions.MidlineRight);
        // Reuse the former footer's 36 px for navigation above the reports.
        board = Place("Reports", 0, 36, Width, Height);
    }

    private void DrawOverview()
    {
        var fleet = ledger.Fleet;
        var actual = DailyReport.Capture(day, traffic);
        void Metric(int x, string title, string value, int color, Page target)
        {
            Link(Surface(x, 50, 198, 104), () => Navigate(target));
            Label(x + 16, 60, 166, 30, title + "   >", Dim, 16);
            Label(x + 16, 91, 170, 48, value, color, 26);
        }
        Metric(10, Tr("今晚入账"), $"+{actual.Paid:N0}", Income, Page.Report);
        Metric(220, Tr("预计送达"), Fmt($"{actual.Trips:N0} 人"), Riders, Page.Flow);
        Metric(430, Tr("出航飞船"), Fmt($"{(traffic.Dispatch ? traffic.Runs.Count : 0)} 艘"), Seats, Page.Vessels);
        Surface(10, 165, 618, 275);
        Label(26, 174, 260, 34, Tr("航段净额"), White, 19);
        Button(487, 176, 126, 30, Tr("全部航段"), () => Navigate(Page.Assets), Tile, Teal, 15);
        int row = 0;
        foreach (var item in ledger.History.Rank(ledger, traffic, Ranking.Forecast))
        {
            if (!item.included || !traffic.Dispatch) continue;
            int id = item.id, y = 218 + row * 42;
            Button(24, y, 590, 36, "", () => { route = id; ranking = Ranking.Forecast; assetPage = 0; Navigate(Page.Assets); }, Grid);
            Label(34, y, 340, 36, $"{id + 1:00}    {Network.Routes[id].Name}", White);
            Label(383, y, 150, 36, Signed(item.net) + Tr(" 点"), item.net < 0 ? Coral : Teal, 16, TextAlignmentOptions.MidlineRight);
            Label(560, y, 54, 36, Tr("详情"), Blue, 14);
            if (++row == 5) break;
        }
        if (row == 0)
        {
            Label(30, 229, 560, 36, actual.Shortfall > 0 ? Tr("停班期间仅入账地产净租") : Tr("暂无运营航段"), Dim);
            Button(30, 290, 180, 38, Tr("查看航线星图"), () => Locate(station), Tile, Blue);
        }
        Label(656, 61, 270, 34, Tr("经营速览"), White, 19);
        GuideTile(0, 8, actual.Shortfall > 0 ? Tr("停班保护") : Tr("客流缺口"), Fmt($"未登船 {actual.Missed:N0} 人"), () => Navigate(Page.Flow), Riders);
        GuideTile(1, TransitArt.ShipStart + 1, Fmt($"自有 {fleet.Ships.Count} 艘"), Fmt($"维护 {actual.FleetCost:N0} 点"), () => Navigate(Page.Vessels), Cost);
        GuideTile(2, TransitArt.Building(Use.Housing), Tr("沿线地产"), Fmt($"日净租 +{actual.Rent:N0} 点"), () => SelectDistrict(station), Rent);
    }

    private void DrawVessels()
    {
        var fleet = ledger.Fleet;
        Label(16, 54, 590, 36, Fmt($"运营线路   {fleet.Routes.Count}     /     自有 {fleet.Ships.Count} 艘     维护 {traffic.ChargedFleetCost:N0} 点"), White, 17);
        int i = 0;
        foreach (var line in fleet.Routes)
        {
            var report = new LineOperations(line, traffic);
            int x = 12 + i % 2 * 309, y = 98 + i / 2 * 57;
            Button(x, y, 302, 51, "", () => ManageLine(line.Id, true), Panel);
            Box(x, y, 4, 51, Fleet.Color(line.Color));
            Label(x + 12, y, 206, 26, line.Name, White);
            Label(x + 216, y, 78, 26, Tr("分析 >"), Blue, 14, TextAlignmentOptions.MidlineRight);
            string stats = line.Paused ? Tr("已暂停") : report.Peak < 0 ? Tr("暂无排班") :
                Fmt($"登船 {report.Boardings}    占用 {report.OverallLoad}%    缺座 {report.SeatDenied}");
            Label(x + 12, y + 24, 286, 24, stats, report.SeatDenied > 0 ? Gold : Dim, 14);
            i++;
        }
        if (i == 0) Label(18, 133, 600, 40, Tr("开通运营线路后显示每条线路的上座率与运力缺口。"), Dim);
        Label(654, 56, 168, 30, Tr("船型"), Teal);
        Label(822, 56, 111, 30, Tr("持有 / 闲置"), Teal, 15, TextAlignmentOptions.MidlineRight);
        for (int m = 0; m < Fleet.Models.Length; m++)
        {
            int y = 89 + m * 48, total = 0, idle = 0;
            foreach (var ship in fleet.Ships)
                if (ship.Model == m) { total++; if (ship.Line == 0) idle++; }
            Picture(TransitArt.ShipStart + m, 644, y + 2, 41);
            Label(733, y, 106, 44, Fleet.Models[m].Name, White, 15);
            Label(839, y, 94, 44, $"{total}  /  {idle}", idle > 0 ? Gold : Blue, 16, TextAlignmentOptions.MidlineRight);
        }
        Button(654, 390, 280, 36, Tr("管理船队"), () =>
        {
            ResetFleetSelection();
            fleetPage = FleetPage.Ships;
            Navigate(Page.Fleet);
        }, Teal, Ink);
    }

    private void DrawDataSelection()
    {
        if (page == Page.Assets && route < 0)
        {
            RouteScene(Network.Routes[0].A, Network.Routes[0].B, 650, 97, 288, 102, Planned);
            Button(654, 350, 280, 40, Tr("查看航线星图"), () => Locate(station), Teal, Ink);
            return;
        }
        if (route < 0)
        {
            var stop = traffic.Stops[station];
            Label(654, 58, 278, 32, Network.Stations[station].Name, White, 19);
            StationScene(TransitArt.Station(station, traffic.Areas[station].Level), 794, 236, 276, 139);
            Label(654, 251, 280, 30, Fmt($"进站 {stop.Entries}    出站 {stop.Exits}    换乘 {stop.Transfers}"), Blue, 15);
            Label(654, 284, 280, 30, Fmt($"吞吐 {stop.Used}/{stop.Capacity}    流失 {stop.Blocked}"), stop.Blocked > 0 ? Gold : Teal);
            if (stop.Connection) Label(654, 320, 278, 25, Tr("缓急接续"), Gold, 15);
            Button(654, 386, 280, 38, Tr("星图查看车站"), () => Locate(station), Teal, Ink);
            return;
        }
        int id = route;
        var edge = Network.Routes[id];
        var flow = traffic.Lines[id];
        var line = ledger.Lines[id];
        Label(654, 58, 280, 32, $"{id + 1:00}   {edge.Name}", White, 18);
        RouteScene(edge.A, edge.B, 650, 94, 288, 86, line.Running ? Teal : Planned, grade: line.Grade);
        Label(654, 189, 280, 26, Fmt($"计划 {flow.Riders}/{flow.Capacity} 人    流失 {flow.Blocked}"), Blue, 15);
        Label(654, 218, 280, 26, Fmt($"计划票款 {flow.Revenue}    成本 {flow.Cost}    净额 {Signed(flow.Net)}"), flow.Net < 0 ? Coral : Teal, 14);
        Label(654, 249, 280, 26, Fmt($"运营 {line.Count} 天    累计 {Signed(line.Earnings)}"), White, 15);
        Label(654, 278, 280, 26, line.Last == 0 ? Tr("暂无结算") : Fmt($"上次 第 {line.Last} 天    {(line.LastRiders < 0 ? Tr("暂无客流") : Fmt($"{line.LastRiders} 人   {Signed(line.LastNet)}"))}"), Dim, 15);
        int service = Congestion.Service(traffic, id);
        if (service > 0)
            Button(654, 340, 280, 36, Tr("调配 · ") + ledger.Fleet.Route(service).Name, () => ManageLine(service, edge: id), Teal, Ink, 15);
        Button(654, 386, 280, 38, Tr("星图查看航段"), () => Locate(edge.A, id), Tile, Blue);
    }
}
