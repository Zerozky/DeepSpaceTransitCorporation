using System;
using System.Collections;
using TMPro;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private enum Goal { Balance, Profit, Riders }

    private sealed class AdviceView
    {
        internal Ledger Source;
        internal Turnaround Entry;
        internal TurnaroundAdvice Advice;
        internal TurnaroundAdvice.Option Selected;
        internal Goal Goal;
        internal bool Details, CreatedEntry;
        internal int PreviousLeg, PreviousStart;
        internal TurnaroundAdvice.Option Choice => Goal switch
        {
            Goal.Profit => Advice.Recommended, Goal.Riders => Advice.MostTrips, _ => Advice.Balanced
        };
        internal Investment Order => Goal switch
        {
            Goal.Profit => Advice.RecommendedOrder, Goal.Riders => Advice.MostTripsOrder, _ => Advice.BalancedOrder
        };
        internal string Error;
    }

    private AdviceView adviceView;

    private void StartAdvice(ServiceSpan focus)
    {
        bool createdEntry = turns == null || adviceView?.CreatedEntry == true;
        if (turns == null)
        {
            turns = new Turnaround(ledger.Fleet, fleetLine, focus);
            anchor = -1;
            patternPage = 0;
            previewKind = fleetKind;
            choosingPattern = false;
        }
        var request = new AdviceView
        {
            Source = ledger, Entry = turns, CreatedEntry = createdEntry,
            PreviousLeg = adviceView?.PreviousLeg ?? selectedLeg,
            PreviousStart = adviceView?.PreviousStart ?? stripStart
        };
        adviceView = request;
        StartCoroutine(ComputeAdvice(request, traffic, day, focus));
        Draw();
    }

    private IEnumerator ComputeAdvice(AdviceView request, Traffic baseline, int date, ServiceSpan focus)
    {
        var advice = new TurnaroundAdvice();
        using var candidates = advice.Evaluate(request.Source, date, baseline, request.Entry.Line, focus).GetEnumerator();
        bool Current() => window != null && adviceView == request && turns == request.Entry && ledger == request.Source;
        // Leave time for the loading view to render, then simulate at most
        // one candidate per frame. Dropping the view stops the iterator.
        yield return null;
        while (Current())
        {
            try { if (!candidates.MoveNext()) break; }
            catch (Exception ex) { request.Error = ex.Message; log.Warning(ex.Message); break; }
            yield return null;
        }
        if (!Current())
        {
            if (adviceView == request && (window == null || turns != request.Entry)) adviceView = null;
            yield break;
        }
        request.Advice = advice;
        request.Selected = request.Choice;
        CenterAdvice(request);
        Draw();
    }

    private void CenterAdvice(AdviceView request)
    {
        var span = request.Choice?.Span ?? request.Entry.Span;
        int legs = ledger.Fleet.Route(request.Entry.Line).Path.Length - 1;
        selectedLeg = span.Full ? Math.Clamp(selectedLeg, 0, legs - 1) : span.First;
        stripStart = StripWindow(legs, selectedLeg);
    }

    private void DrawAdvice(Itinerary line, string notice)
    {
        var request = adviceView;
        void Back()
        {
            adviceView = null;
            selectedLeg = request.PreviousLeg;
            stripStart = request.PreviousStart;
            if (request.CreatedEntry) turns = null;
            else if (request.Source != ledger) turns = new Turnaround(ledger.Fleet, line.Id, default);
            Draw();
        }
        void Apply(Investment order)
        {
            try { Ledger.Invest(order); }
            catch (Exception ex) { log.Warning(ex.Message); Draw(notice: ex.Message); return; }
            adviceView = null;
            AfterFleetOrder(order);
            analysisOpen = false;
            Draw(notice: Tr("已应用新排班。"));
        }
        Label(16, 52, 226, 34, line.Name, Fleet.Color(line.Color), 19);
        IconButton(TransitGlyph.Back, 838, 55, 100, 30, Tr("返回"), Back, Tile, Blue);
        if (notice.Length > 0) Label(16, 448, 926, 30, notice, Gold, 14);
        if (request.Source != ledger || request.Error != null)
        {
            Label(16, 106, 886, 32, request.Source != ledger ? Tr("公司情况已变化，请重新获取建议。") : request.Error, Gold);
            Button(16, 154, 160, 34, Tr("重新获取建议"), () =>
            {
                if (request.Source != ledger) turns = new Turnaround(ledger.Fleet, line.Id, default);
                StartAdvice(turns.Span);
            }, Teal, Ink);
            return;
        }
        var advice = request.Advice;
        if (advice == null)
        {
            Label(16, 106, 614, 32, Tr("正在比较不同跑法…"), Teal);
            return;
        }

        void PickGoal(int x, string label, Goal goal)
        {
            bool chosen = request.Goal == goal;
            Button(x, 55, 118, 31, label, () =>
            {
                request.Goal = goal;
                request.Selected = request.Choice;
                CenterAdvice(request);
                Draw();
            }, chosen ? Teal : Tile, chosen ? Ink : White, 15);
        }
        PickGoal(250, Tr("均衡运营"), Goal.Balance);
        PickGoal(378, Tr("收益优先"), Goal.Profit);
        PickGoal(506, Tr("客流优先"), Goal.Riders);
        Button(649, 55, 177, 30, request.Details ? Tr("返回推荐") : Tr("比较全部方案"), () =>
        {
            request.Details = !request.Details;
            Draw();
        }, Tile, Blue, 15);

        var choice = request.Choice;
        var order = request.Order;
        if (!request.Details)
        {
            var plan = order?.Result ?? traffic;
            DrawStrip(line, plan, choice?.Span ?? default, false);
            DrawImpact(plan, order != null);
            var ship = ledger.Fleet.Ships.Find(v => v.Line == line.Id);
            Glow(792, 170, 302, 138, 0x255677);
            Picture(TransitArt.ShipStart + (ship?.Model ?? 0), 653, 98, 141);
            if (choice == null)
            {
                Label(654, 236, 278, 34, Tr("建议保持现状"), White, 21);
                Label(654, 278, 278, 64, request.Goal == Goal.Balance ?
                    Tr("没有找到能兼顾收入和客流的更好排班。") : Tr("没有找到能改善当前目标的排班。"), Dim);
                Button(654, 376, 280, 42, Tr("保留原排班"), Back, Teal, Ink);
            }
            else
            {
                Label(654, 219, 278, 32, choice.Name, Gold, 20);
                Label(654, 256, 278, 30, choice.Span.Full ? Fmt($"调回 {choice.Ships} 艘区间船") :
                    Fmt($"调 {choice.Ships} 艘船在这段往返"), White, 17);
                int less = choice.OuterChanges.FindAll(c => c.After < c.Before).Count;
                Label(654, 293, 278, 33, less == 0 ? Tr("沿途运力未减少") : Fmt($"区间外有 {less} 段座位减少"), less > 0 ? Gold : Blue, 15);
                Label(654, 334, 278, 28, Tr("沿用现有飞船，无需购船"), Teal, 15);
                Button(654, 379, 98, 40, Tr("取消"), Back, Tile, Blue);
                Button(763, 379, 171, 40, Tr("采用方案"), () => Apply(order), Teal, Ink, 17);
            }
            if (notice.Length == 0)
                Label(16, 448, 926, 30, request.Goal == Goal.Balance ?
                    Tr("均衡运营   ·   不减少送达和入账，保留外围服务") : Tr("按今天的客流预计   ·   确认前不改动现有班次"), Dim, 15);
            return;
        }

        CaptureRegion(refresh =>
        {
            var baseline = traffic;
            int baselineTrips = baseline.Dispatch ? baseline.Trips : 0;
            void Cell(int x, int y, int width, string text, int color = Dim, int size = 14) =>
                Label(x, y, width, 28, text, color, size, TextAlignmentOptions.MidlineRight);
            string Delta(int value) => value == 0 ? "0" : Signed(value);
            string Compare(int value, int original) => $"{value:N0} ({Delta(value - original)})";
            Label(24, 94, 214, 28, Tr("运行区间与调船方案"), Dim, 14);
            Cell(251, 94, 122, Tr("日入账（变化）"));
            Cell(377, 94, 123, Tr("送达（变化）"));
            Cell(505, 94, 117, Tr("外围座位变化"));
            void Row(int index, TurnaroundAdvice.Option option)
            {
                int y = 125 + index * 38;
                bool selected = request.Selected == option;
                bool recommended = option != null && option == choice;
                bool restore = option != null && option == advice.Full;
                int color = selected ? Ink : White;
                Button(12, y, 614, 36, "", () => { request.Selected = option; refresh(); }, selected ? Blue : Tile);
                Box(13, y + 4, 3, 28, recommended ? Gold : restore ? Blue : option == null ? Planned : Teal);
                Label(24, y + 1, 222, 19, option?.Name ?? Tr("保留原排班"), color, 15);
                string detail = option?.Detail ?? Tr("当前基线");
                bool disconnected = option != null && option.LostService > 0;
                if (disconnected) detail += Fmt($" · 外围断班 {option.LostService} 段");
                Label(24, y + 18, 224, 17, detail, selected ? Ink : disconnected ? Coral : Dim, 12);
                Cell(251, y + 4, 122, option == null ? $"{baseline.Payout:N0}" : Compare(option.Payout, baseline.Payout), selected ? Ink : option?.Payout == baseline.Payout ? Dim : Income);
                Cell(377, y + 4, 123, option == null ? $"{baselineTrips:N0}" : Compare(option.Trips, baselineTrips), selected ? Ink : option?.Trips == baselineTrips ? Dim : Riders);
                int deltaColor = selected || option == null ? color : option.SeatChange != 0 ? Seats : Dim;
                Cell(505, y + 4, 117, option == null ? "—" : Delta(option.SeatChange), deltaColor);
            }
            Row(0, null);
            for (int i = 0; i < advice.Options.Count; i++) Row(i + 1, advice.Options[i]);

            var pick = request.Selected;
            Label(654, 96, 278, 30, pick == null ? Tr("保留原排班") : pick == choice ? Tr("推荐 · ") + pick.Name : pick.Name,
                pick == choice && pick != null ? Gold : White, 16);
            if (pick == null)
            {
                string hint = advice.Options.Count == 0 ? Tr("暂无可调船只或合适区间。") : choice == null ?
                    Fmt($"保持外围通航时，没有能增加{(request.Goal == Goal.Riders ? Tr("送达人数") : request.Goal == Goal.Profit ? Tr("入账") : Tr("综合表现"))}的方案。可切换目标再看。") : Tr("选择左侧方案查看外围航段。");
                Label(654, 137, 278, 57, hint, Dim, 15);
            }
            else
            {
                string status = !pick.Dispatch ? Tr("停班 · 当日运输送达为 0") : pick.LostService > 0 ?
                    Fmt($"外围 {pick.LostService} 段座位降至 0") : pick == advice.Full ?
                    Tr("原区间外的航段") : Tr("外围航段 · 座位调整前／后");
                Label(654, 132, 278, 26, status, pick.Dispatch && pick.LostService == 0 ? Dim : Coral, 14);
                int shown = Math.Min(4, pick.OuterChanges.Count);
                if (shown == 0) Label(654, 162, 278, 28, Tr("外围座位无变化"), Dim, 14);
                for (int i = 0; i < shown; i++)
                {
                    var change = pick.OuterChanges[i];
                    var edge = Network.Routes[change.Edge];
                    int y = 160 + i * 25;
                    Label(654, y, 153, 25, $"{AnalysisStation(edge.A)}–{AnalysisStation(edge.B)}", White, 13);
                    Cell(798, y - 2, 130, $"{change.Before:N0} → {change.After:N0}", change.After < change.Before ? Coral : Teal, 13);
                }
                if (pick.OuterChanges.Count > shown)
                    Label(654, 261, 278, 23, Fmt($"共 {pick.OuterChanges.Count} 段变化 · 优先显示下降航段"), Dim, 13);
                int riders = pick.Trips - baselineTrips, income = pick.Payout - baseline.Payout;
                Label(654, 288, 278, 28, Fmt($"入账 {Delta(income)} 点   送达 {Delta(riders)} 人"),
                    income < 0 || riders < 0 ? Gold : Teal, 15);
                if (pick == choice)
                    Button(654, 324, 278, 38, Tr("一键应用推荐"), () => Apply(order), Teal, Ink);
                else if (pick == advice.Full)
                    Button(654, 324, 278, 38, Tr("确认全部恢复全程"), () => Apply(advice.FullOrder), Tile, Gold);
            }
            Button(654, 379, 278, 34, Tr("保留原排班"), Back, Tile, Blue, 14);
        });
    }
}
