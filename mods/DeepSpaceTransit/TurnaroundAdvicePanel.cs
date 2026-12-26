using System;
using System.Collections;
using TMPro;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private sealed class AdviceView
    {
        internal Ledger Source;
        internal Turnaround Entry;
        internal TurnaroundAdvice Advice;
        internal TurnaroundAdvice.Option Selected;
        internal bool RidersFirst;
        internal string Error;
    }

    private AdviceView adviceView;

    private void StartAdvice(ServiceSpan focus)
    {
        if (turns == null)
        {
            turns = new Turnaround(ledger.Fleet, fleetLine, focus);
            anchor = -1;
            patternPage = 0;
            previewKind = fleetKind;
            choosingPattern = false;
        }
        var request = new AdviceView { Source = ledger, Entry = turns };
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
        request.Selected = advice.Recommended;
        Draw();
    }

    private void DrawAdvice(Itinerary line, string notice)
    {
        var request = adviceView;
        void Back()
        {
            adviceView = null;
            if (request.Source != ledger) turns = new Turnaround(ledger.Fleet, line.Id, default);
            Draw();
        }
        void Apply(Investment order)
        {
            try { Ledger.Invest(order); }
            catch (Exception ex) { log.Warning(ex.Message); Draw(notice: ex.Message); return; }
            adviceView = null;
            AfterFleetOrder(order);
            analysisOpen = false;
            Draw(notice: "已应用交路，新的排班即时生效。");
        }
        Label(16, 53, 420, 33, line.Name + " · 智能交路推荐", Fleet.Color(line.Color), 19);
        IconButton(TransitGlyph.Back, 802, 55, 130, 30, "返回调度", Back, Tile, Blue);
        Label(16, 448, 926, 30, notice.Length > 0 ? notice :
            "模拟今日全网运营。外围为本线路小交路覆盖范围以外的航段，座位按航段累加。", notice.Length > 0 ? Gold : Dim, 14);
        if (request.Source != ledger || request.Error != null)
        {
            Label(16, 106, 886, 32, request.Source != ledger ? "经营状况已变化，请重新试算。" : request.Error, Gold);
            Button(16, 154, 160, 34, "重新试算", () =>
            {
                if (request.Source != ledger) turns = new Turnaround(ledger.Fleet, line.Id, default);
                StartAdvice(turns.Span);
            }, Teal, Ink);
            return;
        }
        var advice = request.Advice;
        if (advice == null)
        {
            Label(16, 106, 614, 32, "正在试算不同交路的全网客流、入账和外围座位…", Teal);
            return;
        }

        CaptureRegion(refresh =>
        {
            var choice = request.RidersFirst ? advice.MostTrips : advice.Recommended;
            var order = request.RidersFirst ? advice.MostTripsOrder : advice.RecommendedOrder;
            void Goal(int x, string label, bool riders)
            {
                bool on = request.RidersFirst == riders;
                Button(x, 55, 113, 30, label, () =>
                {
                    request.RidersFirst = riders;
                    request.Selected = riders ? advice.MostTrips : advice.Recommended;
                    refresh();
                }, on ? Teal : Tile, on ? Ink : White, 15);
            }
            Goal(454, "收益优先", false);
            Goal(575, "送达优先", true);
            var baseline = traffic;
            int baselineTrips = baseline.Dispatch ? baseline.Trips : 0;
            void Cell(int x, int y, int width, string text, int color = Dim, int size = 14) =>
                Label(x, y, width, 28, text, color, size, TextAlignmentOptions.MidlineRight);
            string Delta(int value) => value == 0 ? "0" : Signed(value);
            string Compare(int value, int original) => $"{value:N0} ({Delta(value - original)})";
            Label(24, 94, 214, 28, "交路与调船方案", Dim, 14);
            Cell(251, 94, 122, "日入账（变化）");
            Cell(377, 94, 123, "送达（变化）");
            Cell(505, 94, 117, "外围座位变化");
            void Row(int index, TurnaroundAdvice.Option option)
            {
                int y = 125 + index * 38;
                bool selected = request.Selected == option;
                bool recommended = option != null && option == choice;
                bool restore = option != null && option == advice.Full;
                int color = selected ? Ink : White;
                Button(12, y, 614, 36, "", () => { request.Selected = option; refresh(); }, selected ? Blue : Tile);
                Box(13, y + 4, 3, 28, recommended ? Gold : restore ? Blue : option == null ? Planned : Teal);
                Label(24, y + 1, 222, 19, option?.Name ?? "保留原排班", color, 15);
                string detail = option?.Detail ?? "当前基线";
                bool disconnected = option != null && option.LostService > 0;
                if (disconnected) detail += $" · 外围断班 {option.LostService} 段";
                Label(24, y + 18, 222, 17, detail, selected ? Ink : disconnected ? Coral : Dim, 12);
                Cell(251, y + 4, 122, option == null ? $"{baseline.Payout:N0}" : Compare(option.Payout, baseline.Payout), color);
                Cell(377, y + 4, 123, option == null ? $"{baselineTrips:N0}" : Compare(option.Trips, baselineTrips), color);
                int deltaColor = selected || option == null ? color : option.SeatChange < 0 ? Coral : option.SeatChange > 0 ? Teal : Dim;
                Cell(505, y + 4, 117, option == null ? "—" : Delta(option.SeatChange), deltaColor);
            }
            Row(0, null);
            for (int i = 0; i < advice.Options.Count; i++) Row(i + 1, advice.Options[i]);

            var pick = request.Selected;
            Label(654, 96, 278, 30, pick == null ? "保留原排班" : pick == choice ? "推荐 · " + pick.Name : pick.Name,
                pick == choice && pick != null ? Gold : White, 16);
            if (pick == null)
            {
                string hint = advice.Options.Count == 0 ? "暂无可调船只或可运行的小交路。" : choice == null ?
                    $"保持外围通航时，没有能增加{(request.RidersFirst ? "送达人数" : "入账")}的方案。可切换目标再看。" : "选择左侧方案查看外围航段。";
                Label(654, 137, 278, 57, hint, Dim, 15);
            }
            else
            {
                string status = !pick.Dispatch ? "停班 · 当日运输送达为 0" : pick.LostService > 0 ?
                    $"外围 {pick.LostService} 段座位降至 0" : pick == advice.Full ?
                    "统计原小交路未覆盖的航段" : "外围航段 · 座位调整前／后";
                Label(654, 132, 278, 26, status, pick.Dispatch && pick.LostService == 0 ? Dim : Coral, 14);
                int shown = Math.Min(4, pick.OuterChanges.Count);
                if (shown == 0) Label(654, 162, 278, 28, "外围座位无变化", Dim, 14);
                for (int i = 0; i < shown; i++)
                {
                    var change = pick.OuterChanges[i];
                    var edge = Network.Routes[change.Edge];
                    int y = 160 + i * 25;
                    Label(654, y, 153, 25, $"{AnalysisStation(edge.A)}–{AnalysisStation(edge.B)}", White, 13);
                    Cell(798, y - 2, 130, $"{change.Before:N0} → {change.After:N0}", change.After < change.Before ? Coral : Teal, 13);
                }
                if (pick.OuterChanges.Count > shown)
                    Label(654, 261, 278, 23, $"共 {pick.OuterChanges.Count} 段变化 · 优先显示下降航段", Dim, 13);
                int riders = pick.Trips - baselineTrips, income = pick.Payout - baseline.Payout;
                Label(654, 288, 278, 28, $"入账 {Delta(income)} 点   送达 {Delta(riders)} 人",
                    income < 0 || riders < 0 ? Gold : Teal, 15);
                if (pick == choice)
                    Button(654, 324, 278, 38, "一键应用推荐", () => Apply(order), Teal, Ink);
                else if (pick == advice.Full)
                    Button(654, 324, 278, 38, "确认全部恢复大交路", () => Apply(advice.FullOrder), Tile, Gold);
            }
            Button(654, 379, 278, 34, "保留原排班", Back, Tile, Blue, 14);
        });
    }
}
