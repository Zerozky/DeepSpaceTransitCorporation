using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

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
        if (fleetLine == 0 && !(fleetPage == FleetPage.Ships && keepLines)) fleetKind = 0;
        if (fleetShip != 0 && !fleet.Ships.Exists(s => s.Id == fleetShip)) fleetShip = 0;
        if (proposal == null && turns != null)
        {
            DrawTurnaround(notice);
            return;
        }
        if (analysisOpen && fleetLine > 0 && proposal == null)
        {
            DrawLineAnalysis(fleet.Route(fleetLine), () => { analysisOpen = false; Draw(); });
            Label(16, 450, 928, 30, "点选热力条后可直接调度。相邻占用率达到 70% 的航段一起预选，确认前可更换端点。", Dim, 14);
            return;
        }
        if (proposal == null && draft == null && fleetPage == FleetPage.Shop && purchaseModel >= 0)
        {
            DrawPurchase(notice);
            return;
        }
        if (proposal != null) { DrawFleetQuote(proposal); return; }
        if (draft != null) DrawEditor();
        else
        {
            void Mode(int x, string text, FleetPage mode) =>
                Button(x, 54, 116, 32, text, () => { ShowFleetPage(mode); },
                    fleetPage == mode ? Teal : Tile, fleetPage == mode ? Ink : White);
            Mode(12, "运营线路", FleetPage.Routes);
            Mode(134, "我的船队", FleetPage.Ships);
            Mode(256, "采购中心", FleetPage.Shop);
            int idle = fleet.Ships.FindAll(s => s.Line == 0).Count;
            string status = cancelled ? "停班" : "排班";
            Label(380, 54, 254, 32, $"自有 {fleet.Ships.Count}  闲置 {idle}  {status} {traffic.Runs.Count}  维护 {traffic.ChargedFleetCost}", Gold, 14);
            if (fleetPage == FleetPage.Routes) DrawRoutes();
            else if (fleetPage == FleetPage.Shop) DrawShop();
            else DrawShips();
        }
        Box(10, 447, 940, 1, Tile);
        Label(16, 450, 928, 30, notice.Length > 0 ? notice : draft != null ?
            "点击星图选站，自动补齐最短路径。再次点首站闭环。点快慢停站调整急行和特急。确认前不扣款。" :
            cancelled ? $"亏损停班保护，今日不发船。计划船队维护 {traffic.FleetCost} 点，实际扣费 0 点。" :
            fleetPage == FleetPage.Ships ? "大 = 全程，小 = 区间往返。点船名查看交路端点，勾选左侧方块可跨页多选。" :
            "线路开通后请采购或调配飞船。停运只影响经过该航段的交路。",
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

    private void BeginItinerary()
    {
        ResetStationDetail();
        turns = null;
        targetSpan = null;
        page = Page.Fleet;
        fleetPage = FleetPage.Routes;
        var fleet = ledger.Fleet;
        draft = new Itinerary { Replace = true, Name = $"星际 {fleet.NextLine:00} 线", Color = fleet.Routes.Count % Fleet.Colors.Length };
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
            Box(x, y, 6, 34, Fleet.Color(l.Color));
            int assigned = 0, shortRuns = 0;
            foreach (var ship in fleet.Ships)
                if (ship.Line == l.Id) { assigned++; if (!ship.Span.Full) shortRuns++; }
            Label(x + 14, y, shortRuns > 0 ? 111 : 166, 34, l.Name, chosen ? Ink : White, 15)
                .overflowMode = TextOverflowModes.Ellipsis;
            if (shortRuns > 0)
            {
                Box(x + 128, y + 6, 52, 22, Teal);
                Label(x + 128, y + 6, 52, 22, $"小 {shortRuns}", Ink, 13, TextAlignmentOptions.Midline);
            }
            bool running = traffic.Runs.Exists(r => r.Route.Id == l.Id);
            string status = l.Paused ? "暂停" : assigned == 0 ? "待配船" : !running ? "航段停运" : $"{assigned} 艘";
            if (running)
            {
                int used = 0, seats = 0;
                foreach (var run in traffic.Runs)
                {
                    if (run.Route.Id != l.Id) continue;
                    foreach (int n in run.Used) used += n;
                    foreach (int n in run.Quota) seats += n;
                }
                if (seats > 0) status += $"  {100 * used / seats}%";
            }
            Label(x + 182, y, 112, 34, status, chosen ? Ink : running ? Teal : Gold, 14, TextAlignmentOptions.MidlineRight);
        }
        if (fleet.Routes.Count < Fleet.MaxLines)
            IconButton(TransitGlyph.Build, 12, 342, 150, 36, "新建运营线路", () =>
            {
                BeginItinerary();
                Draw();
            }, Teal, Ink);
        if (fleetLine != 0)
        {
            var active = fleet.Route(fleetLine);
            IconButton(TransitGlyph.Services, 171, 342, 132, 36, "查看配船", () =>
            {
                if (shipFilter != fleetLine) fleetSelection.Clear();
                shipFilter = fleetLine;
                revealSelected = false;
                shipPage = 0;
                ShowFleetPage(FleetPage.Ships);
            }, Tile, Blue, 15);
            IconButton(TransitGlyph.Riders, 312, 342, 151, 36, "运营分析", () => { analysisOpen = true; Draw(); }, Blue, Ink, 15);
            if (active.Path.Length > 2)
                IconButton(TransitGlyph.Services, 473, 342, 151, 36, "大小交路", StartTurns, Gold, Ink, 15);
        }
        if (fleetLine == 0)
        {
            RouteScene(Network.Routes[0].A, Network.Routes[0].B, 18, 100, 600, 104, Planned, 0);
            Label(26, 207, 575, 32, "开设第一条运营线路", White, 23);
            Label(26, 240, 580, 90, "点击新建运营线路，在星图上选择站点并自动补齐路径。\n普通船沿途站站停，急行和特急可分别指定停站。\n同一条线路可同时配备三种服务。", Dim);
            Label(654, 72, 274, 32, "等待开线", Teal, 20);
            Label(654, 126, 270, 118, "在地图上设计路径，同时查看铺设预算。\n确认后前往采购中心，为线路配船。", Dim);
            return;
        }
        var line = fleet.Route(fleetLine);
        int space = 230 - (fleet.Routes.Count + 1) / 2 * 39;
        if (space >= 60)
        {
            var ship = fleet.Ships.Find(v => v.Line == line.Id);
            int height = Math.Min(space, 104);
            RouteScene(line.Path[0], line.Path[line.Path.Length - 1], 16, 330 - (space + height) / 2,
                606, height, Fleet.Color(line.Color), ship?.Model ?? -1);
        }
        Label(16, 386, 606, 52, PathText(line), Fleet.Color(line.Color), 15);
        Label(654, 57, 278, 31, line.Name, Fleet.Color(line.Color), 19);
        Label(654, 90, 278, 26, line.Replace ? "接管区间 · 停开沿线自动接驳" : "增开服务 · 保留沿线自动接驳", Dim, 15);
        Label(654, 126, 48, 24, "服务", Dim, 14);
        Glyph(TransitGlyph.Full, 702, 127, 22, Blue);
        Glyph(TransitGlyph.Short, 755, 127, 22, Teal);
        Label(727, 126, 24, 24, "大", Blue, 14);
        Label(780, 126, 24, 24, "小", Teal, 14);
        Label(812, 126, 56, 24, "日班次", Dim, 14);
        Label(874, 126, 60, 24, "上座率", Dim, 14);
        for (int k = 0; k < 3; k++)
        {
            int full = 0, partial = 0, trips = 0, used = 0, seats = 0;
            foreach (var ship in fleet.Ships)
            {
                if (ship.Line != line.Id || ship.Class != k) continue;
                if (ship.Span.Full) full++; else partial++;
            }
            foreach (var run in traffic.Runs)
            {
                if (run.Route.Id != line.Id || run.Ship.Class != k) continue;
                trips += run.Departures;
                foreach (int n in run.Quota) seats += n;
                foreach (int n in run.Used) used += n;
            }
            int y = 154 + k * 30;
            Label(654, y, 48, 26, Fleet.Classes[k], White);
            Label(704, y, 52, 26, full.ToString(), full > 0 ? Blue : Dim);
            Label(757, y, 52, 26, partial.ToString(), partial > 0 ? Teal : Dim);
            Label(812, y, 56, 26, trips.ToString());
            Label(874, y, 60, 26, seats == 0 ? "—" : $"{100 * used / seats}%", Teal);
        }
        IconButton(TransitGlyph.Fast, 654, 258, 135, 35, "调整停站", () => { draft = line.Copy(); Draw(); });
        Button(798, 258, 135, 35, line.Paused ? "恢复运营" : "暂停线路", () =>
        {
            var edit = line.Copy();
            edit.Paused = !edit.Paused;
            PreviewFleet(() => Investment.Configure(ledger, day, edit));
        });
        Button(654, 303, 135, 35, "调配飞船", () => { ShowFleetPage(FleetPage.Ships); }, Blue, Ink);
        IconButton(TransitGlyph.Purchase, 798, 303, 135, 35, "采购配船", () => { ShowFleetPage(FleetPage.Shop); }, Teal, Ink);
        Button(654, 352, 279, 32, "撤销线路并让配船归港", () => PreviewFleet(() => Investment.Withdraw(ledger, day, line.Id)), Tile, Coral, 15);
        if (!line.Paused && !fleet.Ships.Exists(s => s.Line == line.Id))
            Button(654, 394, 279, 32, "下一步 · 试算首艘小船", () => QuoteFirstShip(line.Id), Teal, Ink, 15);
        else
            Label(654, 394, 278, 28, "大交路跑全程，小交路只跑选定区间", Dim, 14);
    }

    private void DrawModelComparison()
    {
        var table = view.PurchaseOptions(fleetLine, fleetKind, targetSpan ?? default);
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
            int model = i;
            var plan = table[i];
            var next = plan.Result;
            int y = 128 + i * 49;
            Button(12, y, 612, 43, "", () => BeginPurchase(model));
            Label(24, y, 126, 43, Fleet.Models[i].Name);
            Cell(0, y + 7, plan.Cost.ToString(), balance < plan.Cost ? Coral : Gold);
            Cell(1, y + 7, Signed(SegmentSeats(next) - baseline), Blue);
            Cell(2, y + 7, Signed((next.Dispatch ? next.Trips : 0) - (traffic.Dispatch ? traffic.Trips : 0)), White);
            Cell(3, y + 7, Signed(next.ChargedFleetCost - traffic.ChargedFleetCost), White);
            int gain = (next.Dispatch ? next.Net : 0) - (traffic.Dispatch ? traffic.Net : 0);
            Cell(4, y + 7, Signed(gain), gain < 0 ? Coral : Teal);
        }
    }

    private readonly HashSet<int> fleetSelection = new();
    private int shipPage, purchaseModel = -1, purchaseQuantity = 1;
    private bool chooseLine, chooseModel, keepLines, keepKinds;

    private void ResetFleetSelection()
    {
        adviceView = null;
        turns = null;
        analysisOpen = false;
        targetSpan = null;
        fleetSelection.Clear();
        shipPage = 0;
        shipFilter = -1;
        showFilters = false;
        purchaseModel = -1;
        purchaseQuantity = 1;
        chooseLine = chooseModel = keepLines = keepKinds = revealSelected = false;
    }

    private void ShowFleetPage(FleetPage mode)
    {
        chooseLine = chooseModel = keepLines = keepKinds = false;
        showFilters = false;
        if (mode != fleetPage) targetSpan = null;
        fleetPage = mode;
        Draw();
    }

    private void AfterFleetOrder(Investment plan)
    {
        turns = null;
        targetSpan = null;
        if (draft != null) fleetLine = draft.Id == 0 ? ledger.Fleet.NextLine : draft.Id;
        draft = null;
        if (fleetPage == FleetPage.Ships)
        {
            ResetFleetSelection();
            fleetShip = plan.AssignedShipId;
            if (fleetShip != 0) fleetSelection.Add(fleetShip);
            revealSelected = true;
        }
    }

    // The longest menu has twelve lines, one port option and a keep-existing option.
    private bool DrawLineMenu(bool shop)
    {
        if (!chooseLine) return false;
        Label(654, 55, 180, 28, "选择目标线路", Gold);
        Button(862, 55, 70, 27, "收起", () => { chooseLine = false; Draw(); }, Tile, White, 14);
        int i = 0;
        void Option(int id, string caption)
        {
            int y = 88 + i++ * 25;
            bool chosen = !shop && keepLines ? id == -1 : fleetLine == id;
            Button(654, y, 278, 23, caption, () =>
            {
                chooseLine = false;
                if (id != fleetLine || keepLines) targetSpan = null;
                keepLines = id == -1;
                if (id >= 0) fleetLine = id;
                if (id == 0) fleetKind = 0;
                Draw();
            }, chosen ? Blue : Tile, chosen ? Ink : White, 14);
        }
        if (!shop) Option(-1, "保留各自线路");
        Option(0, "归港闲置");
        foreach (var line in ledger.Fleet.Routes)
            Option(line.Id, line.Name + (line.Paused ? " · 暂停" : ""));
        return true;
    }

    private void DrawTarget(int y, bool shop)
    {
        bool stay = !shop && keepLines;
        string name = stay ? "保留各自线路" : fleetLine == 0 ? "归港闲置" : ledger.Fleet.Route(fleetLine).Name;
        PickerButton(654, y, 278, 33, name, () => { chooseLine = true; Draw(); }, 16);
        if (!stay && fleetLine == 0) return;
        int width = shop ? 94 : 71;
        for (int i = 0; i < (shop ? 3 : 4); i++)
        {
            int k = i;
            bool on = !shop && keepKinds ? k == 3 : k == fleetKind;
            string title = k == 3 ? "不变" : Fleet.Classes[k] + (shop ? $" {Fleet.Multipliers[k]}%" : "");
            Button(654 + width * k, y + 39, width - 5, 31, title, () =>
            {
                keepKinds = k == 3;
                if (!keepKinds) fleetKind = k;
                Draw();
            }, on ? Blue : Tile, on ? Ink : White, 14);
        }
    }

    private void BeginPurchase(int model)
    {
        purchaseModel = model;
        purchaseQuantity = 1;
        chooseLine = false;
        Draw();
    }

    private void DrawShop()
    {
        if (compareModels && fleetLine != 0) DrawModelComparison();
        else
        {
            for (int i = 0; i < Fleet.Models.Length; i++)
            {
                int model = i, x = 12 + i % 2 * 310, y = 94 + i / 2 * 116;
                var h = Fleet.Models[i];
                var tile = Box(x, y, 302, 110, Panel);
                Link(tile, () => BeginPurchase(model));
                Glow(x + 151, y + 55, 304, 110, 0x214665);
                int size = model switch { 0 => 125, 2 => 98, 4 => 108, 5 => 118, _ => 142 };
                if (!Picture(TransitArt.ShipStart + model, x + 151 - size, y + 55 - size * .5f, size))
                    Glyph(TransitGlyph.Services, x + 129, y + 33, 44, Blue);
                Label(x + 12, y + 1, 140, 22, h.Name, White, 16);
                Label(x + 153, y + 1, 137, 22, $"采购  {h.Price:N0} 点", balance < h.Price ? Coral : Gold, 15, TextAlignmentOptions.MidlineRight);
                Label(x, y + 87, 302, 21, $"{h.Seats} 座     航速 {h.Speed}%     日维护 {h.Upkeep}", Blue, 14, TextAlignmentOptions.Midline);
            }
        }
        if (DrawLineMenu(true)) return;
        Label(654, 60, 278, 36, "目标线路", White, 19);
        DrawTarget(104, true);
        if (fleetLine != 0 && ledger.Fleet.Route(fleetLine).Path.Length > 2)
            PickerButton(654, 183, 278, 29, (targetSpan ?? default).Description(ledger.Fleet.Route(fleetLine)), StartTurns);
        Label(654, 215, 278, 69, "点选船型后填写采购数量，\n确认前可更改配属并查看试算。\n归港或停航不收维护费。", Dim, 15);
        if (fleetLine != 0)
            Button(654, 287, 278, 35, compareModels ? "查看船型参数" : "比较各船型的全网增量",
                () => { compareModels = !compareModels; Draw(); }, Teal, Ink);
        if (compareModels && fleetLine != 0)
            Label(654, 340, 278, 80, "比较每款增购一艘的效果。\n座位按航段累加，净额已扣维护。", Dim, 14);
        else if (fleetLine > 0 && ledger.Fleet.Ships.Exists(s => s.Line == fleetLine))
            IconButton(TransitGlyph.Develop, 654, 380, 278, 36, "查看沿线繁忙站的地块",
                () => SelectDistrict(BusiestStop(ledger.Fleet.Route(fleetLine))), Tile, Teal);
    }

    private void DrawPurchase(string notice)
    {
        int model = purchaseModel;
        var hull = Fleet.Models[model];
        Picture(TransitArt.ShipStart + model, 437, 39, 96);
        if (chooseLine)
        {
            DrawLineMenu(true);
            Label(24, 75, 560, 60, $"{hull.Name}   ×   {purchaseQuantity} 艘", White, 22);
            Label(24, 150, 560, 44, "选定目标线路后重新试算。", Dim);
            return;
        }
        Label(654, 56, 278, 26, fleetLine == 0 ? "归港闲置" : (targetSpan ?? default).Description(ledger.Fleet.Route(fleetLine)), Dim, 15);
        DrawTarget(87, true);
        Label(654, 165, 278, 27, $"采购数量    每艘 {hull.Price:N0} 点", Gold, 15);
        var field = Box(707, 199, 172, 34, Tile);
        field.raycastTarget = true;
        var label = (TextMeshProUGUI)Label(0, 0, 154, 34, "", White, 18, TextAlignmentOptions.Midline);
        label.rectTransform.SetParent(field.rectTransform, false);
        label.rectTransform.anchoredPosition = new Vector2(86, -17);
        var input = field.gameObject.AddComponent<TMP_InputField>();
        input.targetGraphic = field;
        input.textViewport = field.rectTransform;
        input.textComponent = label;
        input.characterValidation = TMP_InputField.CharacterValidation.Digit;
        input.characterLimit = 8;
        input.text = purchaseQuantity.ToString();
        Button(654, 199, 46, 34, "−", () => input.text = Math.Max(1, purchaseQuantity - 1).ToString());
        Button(886, 199, 46, 34, "+", () => input.text = (purchaseQuantity + 1).ToString());
        Button(654, 389, 278, 34, "返回选择船型", () => { purchaseModel = -1; Draw(); });
        Label(16, 450, 920, 28, notice.Length > 0 ? notice : "按整批配船后的全网客流预测。确认只扣一次总价，完成后留在采购中心。", notice.Length > 0 ? Gold : Dim, 15);

        // Keep the input field and keyboard focus alive while replacing the forecast and confirm button together.
        var refresh = CaptureRegion(() =>
        {
            int count = purchaseQuantity;
            long total = (long)hull.Price * count;
            Label(654, 241, 278, 30, $"总价    {total:N0}", Gold, 18);
            Label(654, 272, 278, 28, $"交易后余额    {balance - total:N0}", balance < total ? Coral : White);
            if (count < 1 || count > Investment.PurchaseBatch || (count > 1 && total > balance))
            {
                string hint = count < 1 ? "请输入正整数数量。" : count > Investment.PurchaseBatch ?
                    $"单次试算最多 {Investment.PurchaseBatch} 艘，请分批采购。船队总量不限。" :
                    $"余额不足，当前最多可购买 {Math.Max(0, balance / hull.Price)} 艘。";
                Label(20, 95, 596, 64, hint, Gold, 18);
                return;
            }
            try
            {
                var plan = Investment.Purchase(ledger, day, model, fleetLine, fleetKind, count, targetSpan ?? default);
                DrawForecastTable(plan, true);
                Label(654, 302, 278, 26, !plan.Result.Dispatch && plan.Result.Expenses > 0 ? "调整后将触发停班保护" :
                    $"日入账变化   {Signed(plan.Result.Payout - traffic.Payout)}", plan.Result.Dispatch ? Teal : Gold, 15);
                if (balance >= total)
                    Button(654, 337, 278, 39, $"确认购买 {count} 艘", () =>
                    {
                        if (purchaseQuantity != count) return;
                        Act(() =>
                        {
                            Ledger.Invest(plan);
                            purchaseModel = -1;
                            fleetShip = ledger.Fleet.NextShip;
                            fleetSelection.Clear();
                            fleetSelection.Add(fleetShip);
                            revealSelected = true;
                        });
                    }, Gold, Ink);
                else Label(654, 337, 278, 39, $"还差 {total - balance} 信用点", Coral);
            }
            catch (Exception ex) { Label(20, 95, 596, 64, ex.Message, Coral); }
        });
        input.onValueChanged.AddListener(value =>
        {
            int.TryParse(value, out int count);
            if (count == purchaseQuantity) return;
            purchaseQuantity = count;
            refresh();
        });
    }
    private bool revealSelected;
    private const int ShipRows = 12;
    internal const int ShipsPerPage = ShipRows * 2;
    private int shipFilter = -1;
    private bool showFilters;

    internal static (int page, int pages, int start, int end) ShipRange(int count, int requested)
    {
        int pages = (count + ShipsPerPage - 1) / ShipsPerPage;
        int page = Math.Clamp(requested, 0, Math.Max(0, pages - 1));
        int start = page * ShipsPerPage;
        return (page, pages, start, Math.Min(start + ShipsPerPage, count));
    }

    // Fleet.Ships remains in save order. The simulator uses this order to break exact fare/time ties.
    internal static List<Vessel> OrderedShips(Fleet fleet, int filter = -1)
    {
        var sorted = filter < 0 ? new List<Vessel>(fleet.Ships) : fleet.Ships.FindAll(v => v.Line == filter);
        sorted.Sort((a, b) =>
        {
            int c = (a.Line == 0 ? int.MaxValue : a.Line).CompareTo(b.Line == 0 ? int.MaxValue : b.Line);
            if (c == 0) c = a.Class.CompareTo(b.Class);
            if (c == 0) c = a.Model.CompareTo(b.Model);
            return c == 0 ? a.Id.CompareTo(b.Id) : c;
        });
        return sorted;
    }

    // The roster filter is independent of the destination of a dispatch order.
    private void DrawShipFilters(Fleet fleet)
    {
        Label(16, 96, 484, 28, "按当前配属筛选    /    更换筛选将清空勾选", Dim, 14);
        Button(536, 96, 88, 28, "取消", () => { showFilters = false; Draw(); }, Tile, White, 14);
        int index = 0;
        void Option(int id, string name, int count, int color)
        {
            int x = 12 + index % 2 * 310, y = 135 + index / 2 * 43;
            index++;
            bool selected = shipFilter == id;
            Button(x, y, 304, 36, "", () =>
            {
                if (shipFilter != id)
                {
                    fleetSelection.Clear();
                    shipFilter = id;
                    shipPage = 0;
                }
                showFilters = false;
                Draw();
            }, selected ? Blue : Tile);
            Box(x, y, 5, 36, color);
            Label(x + 14, y, 203, 36, name, selected ? Ink : White, 15);
            Label(x + 210, y, 84, 36, $"{count} 艘", selected ? Ink : Teal, 14, TextAlignmentOptions.MidlineRight);
        }
        Option(-1, "全部船只", fleet.Ships.Count, Blue);
        Option(0, "归港闲置", fleet.Ships.FindAll(v => v.Line == 0).Count, Planned);
        foreach (var line in fleet.Routes)
            Option(line.Id, line.Name, fleet.Ships.FindAll(v => v.Line == line.Id).Count, Fleet.Color(line.Color));
    }

    private void DrawShips()
    {
        var fleet = ledger.Fleet;
        if (showFilters)
        {
            DrawShipFilters(fleet);
            Label(654, 76, 278, 92, "按飞船现在运行的线路查找。\n不会改变调配目标或已有排班。", Dim, 15);
            return;
        }
        if (revealSelected || (shipFilter > 0 && !fleet.Routes.Exists(l => l.Id == shipFilter)))
            shipFilter = -1;
        var sorted = OrderedShips(fleet, shipFilter);
        if (revealSelected)
        {
            shipPage = Math.Max(0, sorted.FindIndex(v => v.Id == fleetShip)) / ShipsPerPage;
            revealSelected = false;
        }
        var range = ShipRange(sorted.Count, shipPage);
        shipPage = range.page;
        string filter = shipFilter < 0 ? "全部船只" : shipFilter == 0 ? "归港闲置" : fleet.Route(shipFilter).Name;
        PickerButton(12, 405, 161, 30, filter, () =>
        {
            showFilters = true;
            chooseLine = chooseModel = false;
            Draw();
        }, 13);
        var countLabel = Label(356, 405, 136, 30, "", Teal, 13, TextAlignmentOptions.Midline);
        Pager(499, 407, shipPage, range.pages, page => { shipPage = page; Draw(); });

        // Updating a checkbox never recreates the other rows or re-reads the save.
        var paint = new List<Action>();
        Action refreshDetails = null;
        void SelectionChanged()
        {
            if (fleetSelection.Count == 0) chooseModel = false;
            foreach (var update in paint) update();
            countLabel.text = $"已选 {fleetSelection.Count} / {sorted.Count} 艘";
            refreshDetails?.Invoke();
        }
        if (sorted.Count == 0)
            Label(18, 140, 602, 40, shipFilter < 0 ? "尚无自购船。点「采购中心」选择第一艘飞船。" : "此配属下没有飞船，可在左下角切换筛选。", Dim);
        else
        {
            for (int column = 0; column < 2; column++)
            {
                int x = 12 + column * 310;
                Label(x + 27, 88, 44, 22, "船号", Dim, 13);
                Label(x + 78, 88, 86, 22, "当前线路", Dim, 13);
                Label(x + 159, 88, 34, 22, "种别", Dim, 13);
                Label(x + 191, 88, 70, 22, "船型", Dim, 13);
                Label(x + 270, 88, 30, 22, "维护", Dim, 13);
            }
            for (int i = range.start; i < range.end; i++)
            {
                int slot = i - range.start;
                int x = 12 + slot / ShipRows * 310, y = 111 + slot % ShipRows * 24;
                var v = sorted[i];
                var line = v.Line == 0 ? null : fleet.Route(v.Line);
                var check = Button(x, y, 23, 22, "", () =>
                {
                    if (!fleetSelection.Add(v.Id)) fleetSelection.Remove(v.Id);
                    SelectionChanged();
                }, Planned, Ink, 14);
                var row = Button(x + 25, y, 279, 22, "", () =>
                {
                    fleetSelection.Clear();
                    fleetSelection.Add(v.Id);
                    SelectionChanged();
                });
                if (line != null) Box(x + 61, y + 3, 3, 16, Fleet.Color(line.Color));
                var number = Label(x + 27, y, 34, 22, $"#{v.Id:00}", White, v.Id >= 100 ? 11 : 13);
                if (line != null)
                {
                    Box(x + 66, y + 2, 29, 18, v.Span.Full ? Blue : Teal);
                    Glyph(v.Span.Full ? TransitGlyph.Full : TransitGlyph.Short, x + 67, y + 4, 14, Ink);
                    Label(x + 81, y + 2, 14, 18, v.Span.Full ? "大" : "小", Ink, 12, TextAlignmentOptions.Midline);
                }
                var name = Label(x + 97, y, 61, 22, line?.Name ?? "归港闲置", White, 12);
                name.overflowMode = number.overflowMode = TextOverflowModes.Ellipsis;
                var kind = Label(x + 159, y, 33, 22, line == null ? "—" : Fleet.Classes[v.Class], White, 13);
                bool pictured = Picture(TransitArt.ShipStart + v.Model, x + 191, y - 2, 26);
                var model = pictured ? Label(x + 242, y, 29, 22, v.Spec.Name.Substring(0, 2), White, 12)
                    : Label(x + 191, y, 80, 22, v.Spec.Name, White, 13);
                var cost = Label(x + 272, y, 26, 22, v.Spec.Upkeep.ToString(), White, 13, TextAlignmentOptions.MidlineRight);
                paint.Add(() =>
                {
                    bool on = fleetSelection.Contains(v.Id);
                    check.background.color = Tint(on ? Teal : Planned);
                    check.text.text = on ? "√" : "";
                    row.background.color = Tint(on ? Blue : slot % 2 == 0 ? Tile : Grid);
                    number.color = name.color = model.color = cost.color = Tint(on ? Ink : White);
                    kind.color = Tint(on ? Ink : v.Class == 2 ? Gold : v.Class == 1 ? Teal : Dim);
                });
            }
            Button(178, 405, 84, 30, "勾选本页", () =>
            {
                for (int i = range.start; i < range.end; i++) fleetSelection.Add(sorted[i].Id);
                SelectionChanged();
            }, Tile, Blue, 13);
            Button(267, 405, 84, 30, "清空选择", () => { fleetSelection.Clear(); SelectionChanged(); }, Tile, White, 13);
        }
        SelectionChanged();
        refreshDetails = CaptureRegion(() => DrawShipDetails(fleet));
    }

    private void DrawShipDetails(Fleet fleet)
    {
        if (DrawLineMenu(false)) return;
        if (chooseModel)
        {
            Label(654, 58, 278, 30, $"换购新船型 · 已选 {fleetSelection.Count} 艘", White, 18);
            Label(654, 90, 278, 58, "旧船按七折回收，保留线路和种别。\n同型船跳过，新船重新累计业绩。", Dim, 14);
            for (int i = 0; i < Fleet.Models.Length; i++)
            {
                int model = i;
                var hull = Fleet.Models[i];
                int y = 157 + 38 * i;
                Link(Box(654, y, 278, 33, Tile), () =>
                    PreviewFleet(() => Investment.TradeIn(ledger, day, fleetSelection, model)));
                Picture(TransitArt.ShipStart + model, 659, y - 6, 45);
                Label(758, y, 172, 33, $"{hull.Name}   {hull.Price} / 艘", Blue, 14);
            }
            Button(654, 397, 278, 32, "返回调配", () => { chooseModel = false; Draw(); });
            return;
        }
        var ship = fleetSelection.Count == 1 ? fleet.Ships.Find(v => fleetSelection.Contains(v.Id)) : null;
        if (ship != null)
        {
            fleetShip = ship.Id;
            var run = traffic.Runs.Find(r => r.Ship.Id == ship.Id);
            Label(654, 55, 176, 30, $"#{ship.Id:00}   {ship.Spec.Name}", White, 16);
            Picture(TransitArt.ShipStart + ship.Model, 828, 43, 52);
            string title = ship.Line == 0 ? "在港闲置" : fleet.Route(ship.Line).Name + " · " + Fleet.Classes[ship.Class] +
                (run == null || !traffic.Dispatch ? " 停航" : "");
            Label(654, 83, 276, 30, ship.Line == 0 ? title : title + "\n" + ship.Span.Description(fleet.Route(ship.Line)),
                ship.Span.Full ? Blue : Teal, 12);
            Label(654, 114, 276, 26, $"运营 {ship.Days} 天   载客 {ship.Riders}   净额 {Signed(ship.Earnings)}", Dim, 14);
            Label(654, 140, 276, 25, run == null ? "今日无排班" :
                !traffic.Dispatch ? $"停班保护，免收维护费 {run.Maintenance} 点" :
                $"计划登船 {run.Boardings}    票款减维护 {Signed(run.Net)}", Teal, 15);
        }
        else
        {
            Label(654, 58, 278, 32, $"船队调配    已选 {fleetSelection.Count} 艘", White, 19);
            if (fleetSelection.Count == 0)
                Label(654, 96, 278, 65, "点船名可单选，勾选左侧方块可跨页多选。选择「不变」保留各自种别。", Dim, 15);
            else
            {
                int active = 0, boardings = 0, upkeep = 0;
                foreach (var run in traffic.Runs)
                {
                    if (!fleetSelection.Contains(run.Ship.Id)) continue;
                    active++;
                    boardings += run.Boardings;
                    upkeep += run.Maintenance;
                }
                Label(654, 94, 278, 27, $"排班 {active} 艘    计划登船 {boardings} 人次", Blue, 14);
                Label(654, 124, 278, 27, $"今日维护 {(traffic.Dispatch ? upkeep : 0)} 点", Dim, 14);
            }
        }
        Label(654, 171, 278, 25, "目标线路与种别", Gold, 15);
        DrawTarget(199, false);
        if (fleetSelection.Count > 0)
        {
            int line = keepLines ? -1 : fleetLine;
            int kind = line == 0 ? 0 : keepKinds ? -1 : fleetKind;
            Button(654, 282, 133, 35, line == 0 ? "归港试算" : "调配试算",
                () => PreviewFleet(() => Investment.AssignMany(ledger, day, fleetSelection, line, kind, targetSpan)), Teal, Ink);
            Button(796, 282, 136, 35, "换购船型", () => { chooseModel = true; Draw(); }, Gold, Ink);
        }
        if (fleetLine > 0 && !keepLines && fleetSelection.Count > 0 && fleet.Route(fleetLine).Path.Length > 2)
            PickerButton(654, 323, 278, 29, targetSpan.HasValue ? targetSpan.Value.Description(fleet.Route(fleetLine)) : "选择交路 · 同线默认保留", StartTurns);
        if (fleetLine > 0 && !keepLines && !keepKinds && !targetSpan.HasValue)
            Button(654, 357, 278, 28, "自动选船  /  从闲置船中试算",
                () => PreviewFleet(() => Investment.AutoAssign(ledger, day, fleetLine, fleetKind)), Tile, Blue, 15);
        if (ship != null)
            Button(654, 392, 278, 32, $"出售试算    +{ship.Sale}", () => PreviewFleet(() => Investment.SellShip(ledger, day, ship.Id)), Tile, Coral);
    }
}
