using System;
using TMPro;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private enum Desk { Home, Lines, Advanced, Ships, Interval, Restore, Upgrade }
    private Desk desk;
    private bool previewFirstShip;
    private QuickRoster quick;
    private Investment lineOrder;
    private Ledger dispatchSource;
    private int displayedLine;
    private bool EditingFleet => quick?.Changed == true || lineOrder != null;

    private void ResetDispatch()
    {
        dispatchSource = null;
        displayedLine = 0;
        previewFirstShip = false;
        dispatchFocus = -1;
        CloseAdjustment();
    }

    private void CloseAdjustment()
    {
        quick = null;
        lineOrder = null;
        firstStop = -1;
        desk = Desk.Home;
    }

    private void SelectLeg(Itinerary line, int index)
    {
        if (EditingFleet) return;
        selectedLeg = index;
        firstStop = -1;
        CloseAdjustment();
        Draw();
    }

    private void SelectStop(Itinerary line, int index)
    {
        if (EditingFleet || desk != Desk.Interval) return;
        if (firstStop < 0)
        {
            quick = null;
            firstStop = index;
            Draw();
            return;
        }
        if (firstStop == index) { CloseAdjustment(); Draw(); return; }
        var span = ServiceSpan.Between(line, firstStop, index);
        if (span.Full)
        {
            Draw(notice: "这两站已覆盖全程，请选一个中途站作为折返点。");
            return;
        }
        StartInterval(line, span);
    }

    private void StartInterval(Itinerary line, ServiceSpan span)
    {
        desk = Desk.Interval;
        quick = new QuickRoster(ledger, day, line.Id, span);
        firstStop = -1;
        selectedLeg = span.First;
        stripStart = StripWindow(line.Path.Length - 1, selectedLeg);
        Draw();
    }

    private void DrawDispatch(string notice)
    {
        var fleet = ledger.Fleet;
        if (fleet.Routes.Count == 0)
        {
            Box(12, 95, 613, 339, Blue).sprite = Sky();
            RouteScene(0, 1, 16, 155, 603, 138, Teal, 0);
            Label(653, 86, 280, 36, "从第一条线出发", White, 22);
            Label(653, 149, 280, 78, "先连起两座车站，再派船接客。", Blue);
            Button(654, 292, 278, 42, "新建线路", () => { BeginItinerary(); Draw(); }, Teal, Ink);
            Button(654, 349, 278, 39, "经营指南", () => Navigate(Page.Guide));
            if (notice.Length > 0) Label(16, 446, 925, 34, notice, Gold);
            return;
        }
        if (fleetLine == 0) fleetLine = fleet.Routes[0].Id;
        var line = fleet.Route(fleetLine);
        if (dispatchSource != ledger || displayedLine != fleetLine)
        {
            if (EditingFleet) notice = "经营状况已变化，请重新调整。";
            CloseAdjustment();
            dispatchSource = ledger;
            displayedLine = fleetLine;
            int best = -1;
            for (int i = 0; i + 1 < line.Path.Length; i++)
            {
                int id = line.Edge(i);
                var flow = traffic.Lines[id];
                int score = flow.Blocked * 101 + LineOperations.Load(flow.Riders, flow.Capacity);
                if (id == dispatchFocus) { selectedLeg = i; break; }
                if (score > best) { best = score; selectedLeg = i; }
            }
            stripStart = StripWindow(line.Path.Length - 1, selectedLeg);
            dispatchFocus = -1;
        }
        if (previewFirstShip)
        {
            previewFirstShip = false;
            desk = Desk.Ships;
            quick = new QuickRoster(ledger, day, fleetLine);
            try { quick.Move(0, 1); }
            catch (Exception ex) { notice = ex.Message; }
        }
        int color = Fleet.Color(line.Color);
        if (EditingFleet) Label(266, 54, 340, 32, line.Name + "   ·   试排中", Gold, 17);
        else
        {
            PickerButton(254, 54, 236, 32, line.Name, () =>
            {
                bool open = desk != Desk.Lines;
                CloseAdjustment();
                desk = open ? Desk.Lines : Desk.Home;
                Draw();
            }, 16);
            if (fleet.Routes.Count < Fleet.MaxLines)
                IconButton(TransitGlyph.Build, 500, 54, 125, 32, "新建线路", () => { BeginItinerary(); Draw(); }, Tile, Teal);
        }
        Box(254, 56, 5, 28, color);
        if (desk == Desk.Lines) { DrawLineChoices(); return; }

        var order = quick?.Order ?? lineOrder;
        var plan = order?.Result ?? traffic;
        DrawStrip(line, plan, quick?.Span ?? default, !EditingFleet && desk is Desk.Home or Desk.Interval);
        DrawImpact(plan, order != null);
        switch (desk)
        {
            case Desk.Ships: DrawHullPicker(); break;
            case Desk.Interval: DrawInterval(line); break;
            case Desk.Restore: DrawRestore(line); break;
            case Desk.Upgrade: DrawUpgrade(line); break;
            case Desk.Advanced: DrawAdvanced(line); break;
            default: DrawDispatchHome(line); break;
        }
        string warning = DispatchWarning(line, plan);
        if (notice.Length > 0 || warning.Length > 0)
            Label(17, 447, 924, 32, notice.Length == 0 ? warning : notice, Gold, 15);
        else if (desk == Desk.Upgrade)
            Label(17, 447, 924, 32, "按今天的条件试算竣工效果，次日客流可能变化。施工期沿用原等级，已达标和在建航段跳过。", Dim, 15);
        else if (quick?.Span.Full == true)
            Label(17, 447, 924, 32, quick.Changed ? $"调入闲置 {quick.Reused} 艘     新购 {quick.Purchased} 艘     归港 {quick.Returned} 艘" :
                "优先调入闲置船，缺船再买。减船只归港。", Blue, 15);
        else if (order != null) Label(17, 447, 924, 32, "试排效果 · 确认后生效", Dim, 15);
    }

    private void DrawLineChoices()
    {
        int i = 0;
        foreach (var line in ledger.Fleet.Routes)
        {
            int x = 12 + i % 2 * 310, y = 97 + i / 2 * 56;
            int assigned = ledger.Fleet.Ships.FindAll(v => v.Line == line.Id).Count;
            int denied = 0;
            var activity = traffic.Operations?.Get(line.Id);
            if (activity != null && traffic.Dispatch)
                foreach (int n in activity.SeatDenied) denied += n;
            string status = line.Paused ? "暂停" : assigned == 0 ? "待配船" :
                !traffic.Dispatch || activity == null ? "停航" : denied > 0 ? $"缺 {denied} 座" : $"{assigned} 艘";
            Button(x, y, 302, 50, "", () => { ResetFleetSelection(); fleetLine = line.Id; Draw(); },
                line.Id == fleetLine ? 0x245462 : Panel);
            Box(x, y, 5, 50, Fleet.Color(line.Color));
            Label(x + 14, y, 180, 26, line.Name, White);
            Label(x + 14, y + 24, 282, 23, line.Closed ? "环线 · " + AnalysisStation(line.Path[0]) :
                AnalysisStation(line.Path[0]) + " — " + AnalysisStation(line.Path[line.Path.Length - 1]), Dim, 14);
            Label(x + 197, y, 94, 45, status, denied > 0 ? Coral : Teal, 14, TextAlignmentOptions.MidlineRight);
            i++;
        }
        Label(658, 76, 274, 34, "选择线路", White, 21);
        Picture(TransitArt.ShipStart + 1, 631, 132, 162);
        Button(654, 377, 280, 38, "返回", () => { CloseAdjustment(); Draw(); });
    }

    private void DrawDispatchHome(Itinerary line)
    {
        int edge = line.Edge(selectedLeg);
        var f = traffic.Lines[edge];
        var ship = ledger.Fleet.Ships.Find(v => v.Line == line.Id);
        bool idle = ship == null;
        Label(654, 59, 273, 32, $"{AnalysisStation(line.Path[selectedLeg])} — {AnalysisStation(line.Path[selectedLeg + 1])}", White, 19);
        Glow(790, 139, 312, 112, 0x265874);
        Picture(TransitArt.ShipStart + (ship?.Model ?? 0), 653, 67, 140);
        string status = line.Paused ? "这条线路已暂停" : idle ? "派出第一艘飞船" :
            !traffic.Dispatch ? "今日未发船" : f.Capacity == 0 ? "这段暂无服务" :
            f.Blocked > 0 ? $"这段有 {f.Blocked:N0} 人未登船" : $"这段预计载客 {f.Riders:N0} 人";
        Label(654, 198, 279, 35, status, f.Blocked > 0 || idle ? Gold : Teal, 19, TextAlignmentOptions.Midline);
        if (line.Paused)
        {
            Button(654, 255, 280, 39, "恢复线路", () =>
            {
                var edit = line.Copy();
                edit.Paused = false;
                PreviewFleet(() => Investment.Configure(ledger, day, edit));
            }, Teal, Ink);
        }
        else
        {
            bool canTurn = line.Path.Length > 2 && !idle;
            if (canTurn)
            {
                var span = new LineOperations(line, traffic).BusySpan(line, selectedLeg);
                IconButton(TransitGlyph.Spark, 654, 296, 280, 42, "智能调度", () => StartAdvice(span), Tile, Blue, 17);
            }
            Button(654, canTurn ? 246 : 265, 280, 42, idle ? "配备飞船" : "调整配船", () =>
            {
                desk = Desk.Ships;
                quick = new QuickRoster(ledger, day, line.Id);
                Draw();
            }, Teal, Ink, 18);
        }
        int grade = Investment.NextLineGrade(ledger, line.Id);
        if (grade > 0)
            Button(654, 347, 280, 36, "整线升级", () =>
            {
                try { lineOrder = Investment.UpgradeLine(ledger, day, line.Id, grade); }
                catch (Exception ex) { Draw(notice: ex.Message); return; }
                if (lineOrder != null) desk = Desk.Upgrade;
                Draw();
            }, Tile, Blue);
        Button(654, 393, 280, 31, "更多设置", () => { desk = Desk.Advanced; Draw(); }, Grid, Dim, 15);
    }

    private void DrawUpgrade(Itinerary line)
    {
        int grade = Investment.NextLineGrade(ledger, line.Id);
        Label(654, 55, 280, 34, $"整线升级  ·  {lineOrder.TrackCount} 段", White, 19);
        RouteScene(line.Path[0], line.Path[1], 652, 98, 282, 84, Gold);
        Label(654, 190, 280, 33, Infrastructure.Tracks[grade], Gold, 21);
        Label(654, 228, 280, 29, $"每段自营班次   {Traffic.Slots(grade - 1)} → {Traffic.Slots(grade)}", Blue, 16);
        Label(654, 259, 280, 28, $"每段自营上限   {Traffic.FleetSeats(grade):N0} 座", Dim, 15);
        Label(654, 296, 280, 29, $"预计 {lineOrder.Nights} 晚完工", Teal, 16);
        Label(654, 333, 280, 34, $"总价   {lineOrder.Cost:N0} 点", Gold, 19);
        DispatchConfirm(lineOrder);
    }

    private void ChooseInterval(Itinerary line)
    {
        var existing = ledger.Fleet.Ships.Find(v => v.Line == line.Id && !v.Span.Full &&
            v.Span.First <= selectedLeg && v.Span.Last > selectedLeg);
        StartInterval(line, existing?.Span ?? new LineOperations(line, traffic).BusySpan(line, selectedLeg));
    }

    private void DrawImpact(Traffic plan, bool preview)
    {
        void Stat(int x, string title, int before, int after)
        {
            Surface(x, 366, 301, 73);
            Label(x + 13, 369, 275, 24, title, Dim, 14);
            Label(x + 13, 394, 270, 36, preview ? $"{before:N0} → {after:N0}" : $"{after:N0}", White, 20);
            if (preview) Label(x + 194, 396, 95, 32, Signed(after - before), after < before ? Coral : Teal, 15, TextAlignmentOptions.MidlineRight);
        }
        Stat(12, desk == Desk.Upgrade ? "竣工后预计送达 · 人" : "全网预计送达 · 人", traffic.Dispatch ? traffic.Trips : 0, plan.Dispatch ? plan.Trips : 0);
        Stat(325, desk == Desk.Upgrade ? "竣工后预计日入账 · 点" : "今晚预计入账 · 点", traffic.Payout, plan.Payout);
    }

    private string DispatchWarning(Itinerary line, Traffic plan)
    {
        if (!plan.Dispatch && plan.Expenses > 0) return "运输亏损超过净租，今日停班。";
        int lost = 0;
        for (int i = 0; i + 1 < line.Path.Length; i++)
        {
            int edge = line.Edge(i);
            if (traffic.Dispatch && traffic.Lines[edge].Capacity > 0 && (!plan.Dispatch || plan.Lines[edge].Capacity == 0)) lost++;
        }
        if (lost > 0) return $"调整后有 {lost} 段失去服务，请检查沿途车站。";
        if (quick?.ReturnedShort > 0) return $"本次有 {quick.ReturnedShort} 艘区间船归港，其他区间可能受影响。";
        if (quick?.Purchased > 0 && plan.Runs.FindAll(r => r.Route.Id == line.Id).Count == 0)
            return "沿线有停运航段，新购船暂时不能发船。";
        return "";
    }

    private void StepButton(int x, int y, int model, int delta, int size = 32)
    {
        string label = delta > 0 ? "+" : "−";
        if (!quick.CanMove(model, delta))
        {
            Label(x, y, size, size, label, Planned, 19, TextAlignmentOptions.Midline);
            return;
        }
        Button(x, y, size, size, label, () =>
        {
            try { quick.Move(model, delta); }
            catch (Exception ex) { Draw(notice: ex.Message); return; }
            Draw();
        }, delta > 0 ? 0x27645F : Tile, delta > 0 ? Teal : White, 19);
    }

    private void DrawHullPicker()
    {
        Label(652, 55, 185, 32, "调整配船", White, 19);
        Label(795, 55, 139, 32, "增派普通全程船", Blue, 14, TextAlignmentOptions.MidlineRight);
        for (int i = 0; i < Fleet.Models.Length; i++)
        {
            int y = 94 + i * 44, idle = 0;
            var h = Fleet.Models[i];
            foreach (var v in quick.Ships) if (v.Line == 0 && v.Model == i) idle++;
            Surface(648, y, 291, 42, 0x102942);
            Picture(TransitArt.ShipStart + i, 643, y - 1, 43);
            Label(728, y, 100, 23, h.Name, White, 14);
            Label(728, y + 20, 102, 20, idle > 0 ? $"闲置 {idle} 艘" : $"{h.Seats} 座 · {h.Price} 点", idle > 0 ? Teal : Gold, 12);
            StepButton(828, y + 5, i, -1);
            Label(859, y, 43, 42, quick.Count(i).ToString(), White, 16, TextAlignmentOptions.Midline);
            StepButton(902, y + 5, i, 1);
        }
        Label(654, 357, 284, 30, quick.Purchased > 0 ? $"新购 {quick.Purchased} 艘    共 {quick.Order.Cost:N0} 点" :
            quick.Changed ? $"调入 {quick.Reused} 艘    归港 {quick.Returned} 艘" : "按 + 增派，按 − 归港", quick.Purchased > 0 ? Gold : Dim, 15);
        DispatchConfirm(quick.Order);
    }

    private void DrawInterval(Itinerary line)
    {
        Label(654, 58, 276, 31, "区间往返", White, 20);
        if (firstStop >= 0)
        {
            StationScene(TransitArt.Station(line.Path[firstStop], traffic.Areas[line.Path[firstStop]].Level), 793, 250, 260, 138);
            Label(654, 264, 280, 31, "起点   " + AnalysisStation(line.Path[firstStop]), Gold, 18);
            Label(654, 303, 280, 34, "在图上点另一站", Blue, 16);
            DispatchConfirm(null);
            return;
        }
        Label(654, 96, 280, 30, quick.Span.Title(line), Gold, 18);
        Vessel ship = null;
        for (int i = quick.Ships.Count - 1; i >= 0; i--)
        {
            var v = quick.Ships[i];
            if (v.Line != line.Id) continue;
            if (v.Span.Equals(quick.Span)) { ship = v; break; }
            if (v.Span.Full && ship == null) ship = v;
        }
        Picture(TransitArt.ShipStart + (ship?.Model ?? 0), 680, 101, 114);
        StepButton(656, 206, -1, -1, 43);
        Label(701, 206, 186, 43, $"区间 {quick.Short} 艘", Teal, 21, TextAlignmentOptions.Midline);
        StepButton(890, 206, -1, 1, 43);
        Label(656, 257, 279, 26, $"剩余全程船   {quick.Full} 艘", quick.Full > 0 ? Blue : Gold, 16);
        Label(656, 286, 278, 27, "＋ 从全程调入    − 调回全程", Dim, 15);
        if (!quick.Changed)
        {
            if (ledger.Fleet.Ships.Exists(v => v.Line == line.Id && !v.Span.Full))
                Button(654, 330, 280, 34, "全部改回全程", () =>
                {
                    lineOrder = Investment.RestoreFullRoster(ledger, day, line);
                    quick = null;
                    desk = Desk.Restore;
                    Draw();
                }, Tile, Blue);
            else if (ship == null)
                Button(654, 330, 280, 34, "先配备飞船", () =>
                {
                    desk = Desk.Ships;
                    quick = new QuickRoster(ledger, day, line.Id);
                    Draw();
                }, Tile, Blue);
            else Label(655, 331, 278, 34, "在图上点两站可换区间", Blue, 15);
        }
        DispatchConfirm(quick.Order);
    }

    private void DrawRestore(Itinerary line)
    {
        int count = ledger.Fleet.Ships.FindAll(v => v.Line == line.Id && !v.Span.Full).Count;
        Label(654, 69, 276, 32, "恢复全程", White, 21);
        Picture(TransitArt.ShipStart + 1, 644, 107, 147);
        Label(654, 270, 280, 55, $"本线所有区间船改跑全程\n共 {count} 艘，停站方式不变", Gold);
        DispatchConfirm(lineOrder);
    }

    private void DispatchConfirm(Investment order)
    {
        Button(654, 390, order == null ? 280 : 85, 36, order == null ? "返回线路" : "取消", () =>
        {
            CloseAdjustment();
            Draw();
        }, Tile, Blue);
        if (order == null) return;
        if (balance < order.Cost)
            Label(748, 389, 187, 38, $"还差 {order.Cost - balance:N0} 点", Coral, 16, TextAlignmentOptions.Midline);
        else Button(748, 389, 187, 38, order.Cost > 0 ? $"确认支付 {order.Cost:N0} 点" : "确认调整", () =>
        {
            try { Ledger.Invest(order); }
            catch (Exception ex) { Draw(notice: ex.Message); return; }
            CloseAdjustment();
            Draw(notice: order.TrackCount > 0 ? $"已开工 {order.TrackCount} 段，预计 {order.Nights} 晚完工" : "排班已更新");
        }, order.Cost > 0 ? Gold : Teal, Ink);
    }
}
