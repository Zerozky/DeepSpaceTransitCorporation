using System;
using TMPro;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private enum Desk { Home, Lines, Advanced, Ships, Classes, Upgrade }
    private Desk desk;
    private bool previewFirstShip;
    private QuickRoster quick;
    private ClassRoster services;
    private int servicePage;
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
        turnOrder = null;
        services = null;
        lineOrder = null;
        desk = Desk.Home;
    }

    private void SelectLeg(Itinerary line, int index)
    {
        if (EditingFleet) return;
        selectedLeg = index;
        CloseAdjustment();
        Draw();
    }

    private void DrawDispatch(string notice)
    {
        var fleet = ledger.Fleet;
        if (fleet.Routes.Count == 0)
        {
            Box(12, 95, 613, 339, Blue).sprite = Sky();
            RouteScene(0, 1, 16, 155, 603, 138, Teal, 0);
            Label(653, 86, 280, 36, Tr("从第一条线出发"), White, 22);
            Label(653, 149, 280, 78, Tr("先连起两座车站，再派船接客。"), Blue);
            TeachTarget(Lesson.NewLine, Button(654, 292, 278, 42, Tr("新建线路"), () => { BeginItinerary(); Draw(); }, Teal, Ink).background);
            Button(654, 349, 278, 39, Tr("指南与教程"), () => Navigate(Page.Guide));
            if (notice.Length > 0) Label(16, 446, 925, 34, notice, Gold);
            return;
        }
        if (fleetLine == 0) fleetLine = fleet.Routes[0].Id;
        var line = fleet.Route(fleetLine);
        if (dispatchSource != ledger || displayedLine != fleetLine)
        {
            if (EditingFleet) notice = Tr("经营状况已变化，请重新调整。");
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
        if (EditingFleet) Label(266, 54, 340, 32, line.Name + Tr("   ·   预览中"), Gold, 17);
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
                IconButton(TransitGlyph.Build, 500, 54, 125, 32, Tr("新建线路"), () => { BeginItinerary(); Draw(); }, Tile, Teal);
        }
        Box(254, 56, 5, 28, color);
        if (desk == Desk.Lines) { DrawLineChoices(); return; }

        var order = quick?.Order ?? lineOrder;
        var plan = order?.Result ?? traffic;
        if (desk == Desk.Classes) { DrawServices(line, plan, notice); return; }
        DrawStrip(line, plan, default, !EditingFleet && desk == Desk.Home);
        DrawImpact(plan, order != null);
        switch (desk)
        {
            case Desk.Ships: DrawHullPicker(); break;
            case Desk.Upgrade: DrawUpgrade(line); break;
            case Desk.Advanced: DrawAdvanced(line); break;
            default: DrawDispatchHome(line); break;
        }
        string warning = DispatchWarning(line, plan);
        if (notice.Length > 0 || warning.Length > 0)
            Label(17, 447, 924, 32, notice.Length == 0 ? warning : notice, Gold, 15);
        else if (desk == Desk.Upgrade)
            Label(17, 447, 924, 32, Tr("预计收益按今天的客流计算，次日可能变化。施工期间仍按原等级运营，已达标和在建航段跳过。"), Dim, 15);
        else if (quick != null)
            Label(17, 447, 924, 32, quick.Changed ? Fmt($"调入闲置 {quick.Reused} 艘     新购 {quick.Purchased} 艘     归港 {quick.Returned} 艘") :
                Tr("默认增派普通全程船，优先用闲置船，缺船再买。确认后可在「更多设置」安排急行和特急。"), Blue, 15);
        else if (order != null) Label(17, 447, 924, 32, Tr("调整预览 · 确认后生效"), Dim, 15);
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
            string status = line.Paused ? Tr("暂停") : assigned == 0 ? Tr("待配船") :
                !traffic.Dispatch || activity == null ? Tr("停航") : denied > 0 ? Fmt($"缺 {denied} 座") : Fmt($"{assigned} 艘");
            Button(x, y, 302, 50, "", () => { ResetFleetSelection(); fleetLine = line.Id; Draw(); },
                line.Id == fleetLine ? 0x245462 : Panel);
            Box(x, y, 5, 50, Fleet.Color(line.Color));
            Label(x + 14, y, 180, 26, line.Name, White);
            Label(x + 14, y + 24, 282, 23, line.Closed ? Tr("环线 · ") + AnalysisStation(line.Path[0]) :
                AnalysisStation(line.Path[0]) + " — " + AnalysisStation(line.Path[line.Path.Length - 1]), Dim, 14);
            Label(x + 197, y, 94, 45, status, denied > 0 ? Coral : Teal, 14, TextAlignmentOptions.MidlineRight);
            i++;
        }
        Label(658, 76, 274, 34, Tr("选择线路"), White, 21);
        Picture(TransitArt.ShipStart + 1, 631, 132, 162);
        Button(654, 377, 280, 38, Tr("返回"), () => { CloseAdjustment(); Draw(); });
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
        string status = line.Paused ? Tr("这条线路已暂停") : idle ? Tr("派出第一艘飞船") :
            !traffic.Dispatch ? Tr("今日未发船") : f.Capacity == 0 ? Tr("这段暂无服务") :
            f.Blocked > 0 ? Fmt($"这段有 {f.Blocked:N0} 人未登船") : Fmt($"这段预计载客 {f.Riders:N0} 人");
        Label(654, 198, 279, 35, status, f.Blocked > 0 || idle ? Gold : Teal, 19, TextAlignmentOptions.Midline);
        if (line.Paused)
        {
            Button(654, 255, 280, 39, Tr("恢复线路"), () =>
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
                IconButton(TransitGlyph.Spark, 654, 296, 280, 42, Tr("智能调度"), () => StartAdvice(span), Tile, Blue, 17);
            }
            var shipsButton = Button(654, canTurn ? 246 : 265, 280, 42, idle ? Tr("配备飞船") : Tr("调整配船"), () =>
            {
                desk = Desk.Ships;
                quick = new QuickRoster(ledger, day, line.Id);
                Draw();
            }, Teal, Ink, 18);
            TeachTarget(Lesson.Ships, shipsButton.background);
        }
        int grade = Investment.NextLineGrade(ledger, line.Id);
        var editStops = IconButton(TransitGlyph.Fast, 654, 347, grade > 0 ? 135 : 280, 36, Tr("调整停站"), () =>
        {
            draft = line.Copy();
            Draw();
        }, Tile, Blue);
        TeachTarget(Lesson.EditStops, editStops);
        if (grade > 0)
            TeachTarget(Lesson.WholeLine, Button(798, 347, 136, 36, Tr("整线升级"), () =>
            {
                try { lineOrder = Investment.UpgradeLine(ledger, day, line.Id, grade); }
                catch (Exception ex) { Draw(notice: ex.Message); return; }
                if (lineOrder != null) desk = Desk.Upgrade;
                Draw();
            }, Tile, Blue).background);
        TeachTarget(Lesson.Advanced, Button(654, 393, 280, 31, Tr("更多设置"), () => { desk = Desk.Advanced; Draw(); }, Grid, Dim, 15).background);
    }

    private void DrawUpgrade(Itinerary line)
    {
        int grade = Investment.NextLineGrade(ledger, line.Id);
        Label(654, 55, 280, 34, Fmt($"整线升级  ·  {lineOrder.TrackCount} 段"), White, 19);
        RouteScene(line.Path[0], line.Path[1], 652, 98, 282, 84, Gold, grade: grade);
        Label(654, 190, 280, 33, Infrastructure.Tracks[grade], Gold, 21);
        var limit = Label(654, 228, 280, 29, Fmt($"每段自营班次   {Traffic.Slots(grade - 1)} → {Traffic.Slots(grade)}"), Blue, 16);
        Label(654, 259, 280, 28, Fmt($"每段自营上限   {Traffic.FleetSeats(grade):N0} 座"), Dim, 15);
        Label(654, 296, 280, 29, Fmt($"预计 {lineOrder.Nights} 晚完工"), Teal, 16);
        var price = Label(654, 333, 280, 34, Fmt($"总价   {lineOrder.Cost:N0} 点"), Gold, 19);
        TeachNote(Lesson.CancelUpgrade, limit, price);
        DispatchConfirm(lineOrder);
    }

    private void ChooseInterval(Itinerary line)
    {
        var existing = ledger.Fleet.Ships.Find(v => v.Line == line.Id && !v.Span.Full &&
            v.Span.First <= selectedLeg && v.Span.Last > selectedLeg);
        StartTurns(existing?.Span ?? new LineOperations(line, traffic).BusySpan(line, selectedLeg));
    }

    private void DrawImpact(Traffic plan, bool preview)
    {
        UnityEngine.UI.Image Stat(int x, string title, int before, int after)
        {
            var card = Surface(x, 366, 301, 73);
            Label(x + 13, 369, 275, 24, title, Dim, 14);
            Label(x + 13, 394, 270, 36, preview ? $"{before:N0} → {after:N0}" : $"{after:N0}", White, 20);
            if (preview) Label(x + 194, 396, 95, 32, Signed(after - before), after < before ? Coral : Teal, 15, TextAlignmentOptions.MidlineRight);
            return card;
        }
        var trips = Stat(12, desk == Desk.Upgrade ? Tr("竣工后预计送达 · 人") : Tr("全网预计送达 · 人"), traffic.Dispatch ? traffic.Trips : 0, plan.Dispatch ? plan.Trips : 0);
        var income = Stat(325, desk == Desk.Upgrade ? Tr("竣工后预计日入账 · 点") : Tr("今晚预计入账 · 点"), traffic.Payout, plan.Payout);
        if (desk == Desk.Ships) TeachNote(Lesson.PayShips, trips, income);
    }

    private string DispatchWarning(Itinerary line, Traffic plan)
    {
        if (!plan.Dispatch && plan.Expenses > 0) return Tr("运输亏损超过净租，今日停班。");
        int lost = 0;
        for (int i = 0; i + 1 < line.Path.Length; i++)
        {
            int edge = line.Edge(i);
            if (traffic.Dispatch && traffic.Lines[edge].Capacity > 0 && (!plan.Dispatch || plan.Lines[edge].Capacity == 0)) lost++;
        }
        if (lost > 0) return Fmt($"调整后有 {lost} 段失去服务，请检查沿途车站。");
        if (quick?.ReturnedShort > 0) return Fmt($"本次有 {quick.ReturnedShort} 艘区间船归港，其他区间可能受影响。");
        if (quick?.Purchased > 0 && plan.Runs.FindAll(r => r.Route.Id == line.Id).Count == 0)
            return Tr("沿线有停运航段，新购船暂时不能发船。");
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
        var change = Button(x, y, size, size, label, () =>
        {
            try { quick.Move(model, delta); }
            catch (Exception ex) { Draw(notice: ex.Message); return; }
            Draw();
        }, delta > 0 ? 0x27645F : Tile, delta > 0 ? Teal : White, 19);
        if (model == 0 && delta > 0)
            TeachTarget(quick.Purchased == 0 ? Lesson.AddShip : Lesson.ReserveLocal, change.background);
    }

    private void DrawHullPicker()
    {
        Label(652, 55, 185, 32, Tr("调整配船"), White, 19);
        if (!quick.Changed && ledger.Fleet.Ships.Exists(v => v.Line == fleetLine))
            Button(804, 55, 130, 31, Tr("安排快慢车"), () => StartServices(ledger.Fleet.Route(fleetLine)), Tile, Blue, 15);
        else Label(792, 55, 142, 32, Tr("增派普通全程船"), Blue, 14, TextAlignmentOptions.MidlineRight);
        for (int i = 0; i < Fleet.Models.Length; i++)
        {
            int y = 94 + i * 44, idle = 0;
            var h = Fleet.Models[i];
            foreach (var v in quick.Ships) if (v.Line == 0 && v.Model == i) idle++;
            Surface(648, y, 291, 42, 0x102942);
            Picture(TransitArt.ShipStart + i, 643, y - 1, 43);
            Label(728, y, 100, 23, h.Name, White, 14);
            Label(728, y + 20, 102, 20, idle > 0 ? Fmt($"闲置 {idle} 艘") : Fmt($"{h.Seats} 座 · {h.Price} 点"), idle > 0 ? Teal : Gold, 12);
            StepButton(828, y + 5, i, -1);
            Label(859, y, 43, 42, quick.Count(i).ToString(), White, 16, TextAlignmentOptions.Midline);
            StepButton(902, y + 5, i, 1);
        }
        Label(654, 357, 284, 30, quick.Purchased > 0 ? Fmt($"新购 {quick.Purchased} 艘    共 {quick.Order.Cost:N0} 点") :
            quick.Changed ? Fmt($"调入 {quick.Reused} 艘    归港 {quick.Returned} 艘") : Tr("按 + 增派，按 − 归港"), quick.Purchased > 0 ? Gold : Dim, 15);
        DispatchConfirm(quick.Order);
    }

    private void DispatchConfirm(Investment order)
    {
        var back = Button(654, 390, order == null ? 280 : 85, 36, order == null ? Tr("返回线路") : Tr("取消"), () =>
        {
            CloseAdjustment();
            Draw();
        }, Tile, Blue);
        if (desk == Desk.Upgrade) TeachTarget(Lesson.CancelUpgrade, back.background);
        if (order == null) return;
        if (balance < order.Cost)
            Label(748, 389, 187, 38, Fmt($"还差 {order.Cost - balance:N0} 点"), Coral, 16, TextAlignmentOptions.Midline);
        else TeachTarget(desk == Desk.Classes ? Lesson.ConfirmClasses : Lesson.PayShips,
            Button(748, 389, 187, 38, order.Cost > 0 ? Fmt($"确认支付 {order.Cost:N0} 点") : Tr("确认调整"), () =>
        {
            try { ApplyOrder(order); }
            catch (Exception ex) { Draw(notice: ex.Message); return; }
            CloseAdjustment();
            Draw(notice: order.TrackCount > 0 ? Fmt($"已开工 {order.TrackCount} 段，预计 {order.Nights} 晚完工") : Tr("排班已更新"));
        }, order.Cost > 0 ? Gold : Teal, Ink).background);
    }
}
