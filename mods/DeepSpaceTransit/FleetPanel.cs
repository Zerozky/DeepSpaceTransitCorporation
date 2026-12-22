using System;
using TMPro;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private enum FleetPage { Routes, Ships, Shop }
    private FleetPage fleetPage;
    private int fleetLine, fleetShip, fleetKind;
    private bool compareModels;
    private Itinerary draft;

    private void PreviewFleet(Func<Investment> quote)
    {
        try { Draw(proposal: quote()); }
        catch (Exception ex) { Draw(notice: ex.Message); }
    }

    private void DrawFleet(Investment proposal, string notice)
    {
        var fleet = ledger.Fleet;
        bool cancelled = !traffic.Dispatch && traffic.Runs.Count > 0;
        if (fleetLine != 0 && !fleet.Routes.Exists(l => l.Id == fleetLine)) fleetLine = 0;
        if (fleetLine == 0) fleetKind = 0;
        if (fleetShip != 0 && !fleet.Ships.Exists(s => s.Id == fleetShip)) fleetShip = 0;
        if (proposal != null) { DrawFleetQuote(proposal); return; }
        if (draft != null) DrawEditor();
        else
        {
            void Mode(int x, string text, FleetPage mode) =>
                Button(x, 54, 116, 32, text, () => { fleetPage = mode; Draw(); },
                    fleetPage == mode ? Teal : Tile, fleetPage == mode ? Ink : White);
            Mode(12, "运营线路", FleetPage.Routes);
            Mode(134, "我的船队", FleetPage.Ships);
            Mode(256, "采购中心", FleetPage.Shop);
            int idle = fleet.Ships.FindAll(s => s.Line == 0).Count;
            string status = cancelled ? "停班" : "排班";
            Label(380, 54, 254, 32, $"自有 {fleet.Ships.Count}  闲置 {idle}  {status} {traffic.Runs.Count}  维护 {traffic.ChargedFleetCost}", Gold, 14);
            if (fleetPage == FleetPage.Routes) DrawRoutes();
            else DrawShips(fleetPage == FleetPage.Shop);
        }
        Box(10, 447, 940, 1, Tile);
        Label(16, 450, 928, 30, notice.Length > 0 ? notice : draft != null ?
            "按顺序点站名铺设线路，点击中间站切换停靠。首末站必停，直通客只在换船时占用换乘吞吐。" :
            cancelled ? $"亏损停班保护，今日不发船。计划船队维护 {traffic.FleetCost} 点，实际扣费 0 点。" :
            "每条运营航道自带自动接驳。先新建线路，再采购或调配飞船。航段停运时整条直通线暂停，恢复后自动开行。",
            notice.Length > 0 || (draft == null && cancelled) ? Gold : Dim, 15);
    }

    private static string PathText(Itinerary l)
    {
        if (l.Path.Length > 10)
            return $"{Network.Stations[l.Path[0]].Short} — {Network.Stations[l.Path[l.Path.Length - 1]].Short}    共 {l.Path.Length} 站次   /   编辑查看全部停靠";
        string text = "";
        foreach (var id in l.Path) text += (text.Length == 0 ? "" : " — ") + Network.Stations[id].Short;
        return text;
    }

    private void DrawRoutes()
    {
        var fleet = ledger.Fleet;
        if (fleetLine == 0 && fleet.Routes.Count > 0) fleetLine = fleet.Routes[0].Id;
        for (int i = 0; i < fleet.Routes.Count; i++)
        {
            var l = fleet.Routes[i];
            int x = 12 + i % 2 * 310, y = 100 + i / 2 * 39;
            bool chosen = l.Id == fleetLine;
            Button(x, y, 302, 34, "", () => { fleetLine = l.Id; Draw(); }, chosen ? Blue : Tile);
            Box(x, y, 6, 34, Fleet.Colors[l.Color]);
            Label(x + 14, y, 179, 34, l.Name, chosen ? Ink : White);
            int assigned = fleet.Ships.FindAll(v => v.Line == l.Id).Count;
            bool running = traffic.Runs.Exists(r => r.Route.Id == l.Id);
            string status = l.Paused ? "暂停" : assigned == 0 ? "待配船" : !running ? "航段停运" : $"{assigned} 艘";
            Label(x + 191, y, 100, 34, status, chosen ? Ink : running ? Teal : Gold, 15, TextAlignmentOptions.MidlineRight);
        }
        if (fleet.Routes.Count < Fleet.MaxLines)
            Button(12, 342, 150, 36, "新建运营线路", () =>
            {
                draft = new Itinerary { Name = $"星际 {fleet.NextLine:00} 线", Color = fleet.Routes.Count % Fleet.Colors.Length };
                Draw();
            }, Teal, Ink);
        if (fleetLine == 0)
        {
            Label(26, 144, 575, 55, "开设第一条运营线路", White, 23);
            Label(26, 209, 580, 90, "先在星图建设相邻航道，再把各站连成一条线路。\n普通船沿途站站停，急行和特急可分别指定停站。\n同一条线路可同时配备三种服务。", Dim);
            Label(654, 72, 274, 32, "自动接驳中", Teal, 20);
            Label(654, 126, 270, 118, "已建航道自带基础运输服务。\n无需购买飞船即可继续经营。\n\n额外购入的船只可调配或出售。", Dim);
            return;
        }
        var line = fleet.Route(fleetLine);
        Label(16, 386, 606, 52, PathText(line), Fleet.Colors[line.Color], 15);
        Label(654, 57, 278, 31, line.Name, Fleet.Colors[line.Color], 19);
        Label(654, 90, 278, 26, line.Replace ? "接管区间 · 停开沿线自动接驳" : "增开服务 · 保留沿线自动接驳", Dim, 15);
        Label(654, 126, 66, 24, "服务", Dim, 15);
        Label(720, 126, 45, 24, "艘数", Dim, 15);
        Label(778, 126, 66, 24, "日班次", Dim, 15);
        Label(865, 126, 68, 24, "上座率", Dim, 15);
        for (int k = 0; k < 3; k++)
        {
            int count = 0, trips = 0, used = 0, seats = 0;
            foreach (var run in traffic.Runs)
            {
                if (run.Route.Id != line.Id || run.Ship.Class != k) continue;
                count++;
                trips += run.Departures;
                foreach (int n in run.Quota) seats += n;
                foreach (int n in run.Used) used += n;
            }
            int y = 154 + k * 30;
            Label(654, y, 72, 26, Fleet.Classes[k], White);
            Label(731, y, 45, 26, count.ToString(), Blue);
            Label(796, y, 52, 26, trips.ToString());
            Label(867, y, 66, 26, seats == 0 ? "—" : $"{100 * used / seats}%", Teal);
        }
        Button(654, 258, 135, 35, "调整停站", () => { draft = line.Copy(); Draw(); });
        Button(798, 258, 135, 35, line.Paused ? "恢复运营" : "暂停线路", () =>
        {
            var edit = line.Copy();
            edit.Paused = !edit.Paused;
            PreviewFleet(() => Investment.Configure(ledger, day, edit));
        });
        Button(654, 303, 135, 35, "调配飞船", () => { fleetPage = FleetPage.Ships; Draw(); }, Blue, Ink);
        Button(798, 303, 135, 35, "采购配船", () => { fleetPage = FleetPage.Shop; Draw(); }, Teal, Ink);
        Button(654, 352, 279, 32, "撤销线路并让配船归港", () => PreviewFleet(() => Investment.Withdraw(ledger, day, line.Id)), Tile, Coral, 15);
        Label(654, 394, 278, 28, traffic.Dispatch ? "上座率按分配到的航段座位计算" : "当前未发车，以上为计划", Dim, 14);
    }

    private void DrawModelComparison()
    {
        var table = view.PurchaseOptions(fleetLine, fleetKind);
        int baseline = SegmentSeats(traffic);
        Label(24, 94, 126, 28, "型号", Dim, 15);
        void Cell(int column, int y, string text, int color) =>
            Label(150 + column * 92, y, 84, 28, text, color, 15, TextAlignmentOptions.MidlineRight);
        Cell(0, 94, "采购价", Dim);
        Cell(1, 94, "航段座位", Dim);
        Cell(2, 94, "送达人数", Dim);
        Cell(3, 94, "船队维护", Dim);
        Cell(4, 94, "运输净额", Dim);
        for (int i = 0; i < table.Length; i++)
        {
            var plan = table[i];
            var next = plan.Result;
            int y = 128 + i * 49;
            Button(12, y, 612, 43, "", () => PreviewFleet(() => plan));
            Label(24, y, 126, 43, Fleet.Models[i].Name);
            Cell(0, y + 7, plan.Cost.ToString(), balance < plan.Cost ? Coral : Gold);
            Cell(1, y + 7, Signed(SegmentSeats(next) - baseline), Blue);
            Cell(2, y + 7, Signed((next.Dispatch ? next.Trips : 0) - (traffic.Dispatch ? traffic.Trips : 0)), White);
            Cell(3, y + 7, Signed(next.ChargedFleetCost - traffic.ChargedFleetCost), White);
            int gain = (next.Dispatch ? next.Net : 0) - (traffic.Dispatch ? traffic.Net : 0);
            Cell(4, y + 7, Signed(gain), gain < 0 ? Coral : Teal);
        }
    }

    private void DrawShips(bool shop)
    {
        var fleet = ledger.Fleet;
        if (fleetShip == 0 && fleet.Ships.Count > 0) fleetShip = fleet.Ships[0].Id;
        bool canCompare = fleetLine != 0 && fleet.Ships.Count < Fleet.MaxShips;
        if (shop && compareModels && canCompare) DrawModelComparison();
        else if (shop)
        {
            Label(28, 94, 170, 28, "型号", Dim, 15);
            Label(204, 94, 68, 28, "座位", Dim, 15);
            Label(286, 94, 70, 28, "航速", Dim, 15);
            Label(374, 94, 78, 28, "维护/日", Dim, 15);
            Label(464, 94, 84, 28, "采购价", Dim, 15);
            for (int i = 0; i < Fleet.Models.Length; i++)
            {
                int model = i, y = 128 + i * 49;
                var h = Fleet.Models[i];
                Button(12, y, 612, 43, "", () => PreviewFleet(() => Investment.Purchase(ledger, day, model, fleetLine, fleetKind)));
                Label(28, y, 170, 43, h.Name);
                Label(204, y, 68, 43, h.Seats.ToString());
                Label(286, y, 70, 43, h.Speed + "%", Blue);
                Label(374, y, 68, 43, h.Upkeep.ToString());
                Label(464, y, 84, 43, h.Price.ToString(), balance < h.Price ? Coral : Gold);
                Label(555, y, 64, 43, "试算", Teal);
            }
        }
        else
        {
            for (int i = 0; i < fleet.Ships.Count; i++)
            {
                var v = fleet.Ships[i];
                int x = 12 + i / 8 * 154, y = 99 + i % 8 * 42;
                bool selected = v.Id == fleetShip;
                Button(x, y, 148, 37, $"#{v.Id:00} {v.Spec.Name}", () => { fleetShip = v.Id; Draw(); },
                       selected ? Blue : Tile, selected ? Ink : White, 14);
                if (v.Line > 0) Box(x, y, 4, 37, Fleet.Colors[fleet.Route(v.Line).Color]);
            }
            if (fleet.Ships.Count == 0) Label(18, 140, 602, 40, "尚无自购船。点「采购中心」选择第一艘飞船。", Dim);
        }
        var ship = fleetShip == 0 ? null : fleet.Ship(fleetShip);
        if (!shop && ship != null)
        {
            var run = traffic.Runs.Find(r => r.Ship.Id == ship.Id);
            Label(654, 55, 276, 30, $"#{ship.Id:00}   {ship.Spec.Name}", White, 19);
            Label(654, 87, 276, 25, ship.Line == 0 ? "在港闲置" : fleet.Route(ship.Line).Name + " · " +
                Fleet.Classes[ship.Class] + (run == null || !traffic.Dispatch ? " 停航" : ""), Blue, 15);
            Label(654, 114, 276, 26, $"运营 {ship.Days} 天   载客 {ship.Riders}   净额 {Signed(ship.Earnings)}", Dim, 14);
            Label(654, 140, 276, 25, run == null ? "今日无排班" :
                !traffic.Dispatch ? $"停班保护，免收维护费 {run.Maintenance} 点" :
                $"计划登船 {run.Boardings}    票款减维护 {Signed(run.Net)}", Teal, 15);
        }
        else
        {
            Label(654, 58, 278, 32, shop ? "购入后分配" : "船队调配", White, 19);
            Label(654, 96, 278, 65, shop ? "先在下方选择线路和服务，\n再选船型查看全网变化。" : "采购后可在此调整配属、\n查看单船收益或出售飞船。", Dim);
        }
        Label(654, 175, 278, 26, "目标线路", Gold, 15);
        void Cycle(int delta)
        {
            int pos = fleet.Routes.FindIndex(l => l.Id == fleetLine) + 1;
            pos = (pos + delta + fleet.Routes.Count + 1) % (fleet.Routes.Count + 1);
            fleetLine = pos == 0 ? 0 : fleet.Routes[pos - 1].Id;
            if (pos == 0) fleetKind = 0;
            Draw();
        }
        Button(654, 206, 40, 34, "<", () => Cycle(-1));
        Button(892, 206, 40, 34, ">", () => Cycle(1));
        Label(697, 206, 192, 34, fleetLine == 0 ? "归港闲置" : fleet.Route(fleetLine).Name, White, 16, TextAlignmentOptions.Midline);
        if (fleetLine > 0)
        {
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                Button(654 + 94 * i, 249, 89, 33, Fleet.Classes[i] + " " + Fleet.Multipliers[i] + "%",
                    () => { fleetKind = k; Draw(); }, fleetKind == k ? Blue : Tile, fleetKind == k ? Ink : White, 14);
            }
        }
        if (shop)
        {
            if (canCompare)
                Button(654, 296, 278, 35, compareModels ? "查看船型参数" : "比较各船型的全网增量",
                    () => { compareModels = !compareModels; Draw(); }, Teal, Ink);
            else Label(654, 296, 278, 35, fleet.Ships.Count >= Fleet.MaxShips ?
                "船队已满，出售后可采购。" : "选定线路后可比较全网增量。", Gold, 15);
            Label(654, 340, 277, 88, compareModels && canCompare ?
                "除采购价外，各列为今日全网变化。\n座位按航段累加，净额已扣维护。\n点船型查看详情，再确认采购。" :
                "闲置或停航不收维护费。\n出售按采购价的七折回收。\n基础接驳随航道附送，不能出售。", Dim, 15);
        }
        else if (ship != null)
        {
            Button(654, 295, 278, 35, fleetLine == 0 ? "归港试算" : "调配试算",
                () => PreviewFleet(() => Investment.Assign(ledger, day, ship.Id, fleetLine, fleetKind)), Teal, Ink);
            if (fleetLine > 0) Button(654, 338, 278, 35, "自动选船  /  从闲置船中试算",
                () => PreviewFleet(() => Investment.AutoAssign(ledger, day, fleetLine, fleetKind)), Tile, Blue, 15);
            Button(654, 389, 278, 33, $"出售试算    +{ship.Sale}", () => PreviewFleet(() => Investment.SellShip(ledger, day, ship.Id)), Tile, Coral);
        }
    }
}
