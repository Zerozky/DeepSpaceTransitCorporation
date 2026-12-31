using System;
using System.Collections.Generic;
using TMPro;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    // Null keeps a vessel's current span on its own line. A deliberate "全程"
    // is distinct, and can reset a whole selection of different short turns.
    private ServiceSpan? targetSpan;
    private Turnaround turns;
    private int anchor = -1, patternPage, previewKind;
    private bool choosingPattern, stopList;
    private Investment turnOrder;

    private void StartTurns() => StartTurns(null);

    private void StartTurns(ServiceSpan? suggested)
    {
        adviceView = null;
        var span = suggested ?? targetSpan ?? default;
        turns = new Turnaround(ledger.Fleet, fleetLine, span);
        turnOrder = null;
        stopList = fleetPage != FleetPage.Routes;
        if (!stopList && !span.Full) CenterInterval(span);
        anchor = -1;
        patternPage = 0;
        previewKind = fleetKind;
        choosingPattern = false;
        Draw();
    }

    private void CenterInterval(ServiceSpan span)
    {
        selectedLeg = span.First;
        stripStart = StripWindow(ledger.Fleet.Route(fleetLine).Path.Length - 1, selectedLeg);
    }

    private void DrawTurnaround(string notice)
    {
        var line = ledger.Fleet.Route(turns.Line);
        if (adviceView?.Entry == turns) { DrawAdvice(line, notice); return; }
        var spans = new List<ServiceSpan>();
        foreach (var ship in ledger.Fleet.Ships)
            if (ship.Line == line.Id && !ship.Span.Full && !spans.Contains(ship.Span)) spans.Add(ship.Span);
        void ClosePicker() { turns = null; turnOrder = null; Draw(); }
        bool adjust = fleetPage == FleetPage.Routes;
        bool pending = turns.Changed;
        Label(16, 53, 263, 33, line.Name + Tr(" · 区间往返"), Fleet.Color(line.Color), 17);
        if (adjust && !pending)
        {
            Button(283, 55, 108, 30, Tr("智能调度"), () => StartAdvice(turns.Span), Tile, Gold, 14);
            Button(398, 55, 100, 30, stopList ? Tr("线路图") : Tr("站点表"), () =>
            {
                choosingPattern = false;
                stopList = !stopList;
                Draw();
            }, Tile, Blue, 14);
        }
        if (!pending) IconButton(TransitGlyph.Back, 854, 55, 78, 30, Tr("返回"), ClosePicker);
        string warning = notice.Length > 0 ? notice : turnOrder == null ? "" : DispatchWarning(line, turnOrder.Result);
        Label(16, 448, 926, 30, warning.Length > 0 ? warning :
            Tr("各班次在区间两端必停，中途按本线停站表运行。环线请按站序选择起终点。"), warning.Length > 0 ? Gold : Dim, 14);

        void Pick(ServiceSpan selection)
        {
            anchor = -1;
            choosingPattern = false;
            turns = new Turnaround(ledger.Fleet, line.Id, selection);
            if (adjust && !selection.Full) CenterInterval(selection);
            Draw();
        }
        void Choose(int index)
        {
            if (anchor < 0 || index == anchor)
            {
                anchor = anchor < 0 ? index : -1;
                Draw();
            }
            else Pick(ServiceSpan.Between(line, anchor, index));
        }

        var span = turns.Span;
        bool ready = anchor < 0 && !choosingPattern;
        void ToggleList() { choosingPattern = !choosingPattern; Draw(); }
        if (spans.Count > 0 && !pending)
            PickerButton(505, 55, 120, 30, choosingPattern ? Tr("返回选站") : Fmt($"已有区间 {spans.Count}"), ToggleList);
        if (!adjust) Button(401, 55, 96, 30, Tr("全程"), () => Pick(default), Tile, Blue, 14);
        if (choosingPattern)
        {
            Label(16, 94, 455, 26, Tr("点击已有区间，查看或修改配船"), Dim, 14);
            Pager(499, 94, patternPage, (spans.Count + 15) / 16, p => { patternPage = p; Draw(); });
            for (int i = patternPage * 16; i < spans.Count && i < (patternPage + 1) * 16; i++)
            {
                var choice = spans[i];
                int n = ledger.Fleet.Ships.FindAll(s => s.Line == line.Id && s.Span.Equals(choice)).Count;
                Button(12 + i % 2 * 310, 132 + i % 16 / 2 * 38, 304, 33, Fmt($"{choice.Title(line)}    {n} 艘"),
                    () => Pick(choice), choice.Equals(span) ? Blue : Tile, choice.Equals(span) ? Ink : White, 15);
            }
        }
        else if (adjust && (!stopList || pending))
        {
            var plan = turnOrder?.Result ?? traffic;
            DrawStrip(line, plan, anchor < 0 ? span : default, !pending, pending ? null : Choose);
            DrawImpact(plan, turnOrder != null);
        }
        else
        {
            string hint = anchor < 0 ? Tr("依次点击两个站名选区间") : Fmt($"起点  {Network.Stations[line.Path[anchor]].Short}    再选终点");
            Label(16, 92, 314, 32, hint, anchor < 0 ? White : Gold, 15);
            for (int k = 0; k < 3; k++)
            {
                int kind = k;
                bool selected = kind == previewKind;
                Button(355 + k * 91, 94, 86, 27, Fleet.Classes[k], () =>
                {
                    previewKind = kind;
                    Draw();
                }, selected ? Teal : Tile, selected ? Ink : White, 14);
            }
            DrawSpanStops(line, span, Choose);
        }
        string title = choosingPattern ? Tr("选择区间") : anchor >= 0 ?
            Fmt($"{Network.Stations[line.Path[anchor]].Short} — 请选择终点") : span.Full ?
            Fmt($"{AnalysisStation(line.Path[0])} — {AnalysisStation(line.Path[line.Path.Length - 1])} · 全程") : span.Title(line);
        Label(654, 54, pending ? 279 : 194, 32, title, span.Full ? Blue : Teal, 15);
        if (adjust)
            DrawMoves(line, ready && !span.Full, spans.Count > 0);
        else
        {
            bool shop = fleetPage == FleetPage.Shop;
            Label(654, 103, 278, 56, shop ? Tr("新购船将直接按此区间排班") : Fmt($"应用至已选 {fleetSelection.Count} 艘船"), Teal, 16);
            Label(654, 172, 278, 78, !shop && keepKinds ?
                Tr("保留各船班次。左侧按钮仅切换停站预览。") : Fmt($"班次    {Fleet.Classes[previewKind]}\n确认区间后可继续更改班次。"), Dim, 15);
            if (ready)
                Button(654, 283, 278, 35, Tr("使用此区间"), () => { targetSpan = span; fleetKind = previewKind; ClosePicker(); }, Teal, Ink);
            if (!shop)
                Button(654, 329, 278, 35, Tr("同线保留原区间 · 跨线跑全程"), () => { targetSpan = null; ClosePicker(); }, Tile, Blue, 14);
        }
    }

    private void DrawSpanStops(Itinerary line, ServiceSpan span, Action<int> choose)
    {
        int n = line.Path.Length;
        int rows = n <= 8 ? n : n <= 16 ? (n + 1) / 2 : 8;
        int width = 616 / ((n + rows - 1) / rows);
        for (int i = 0; i < n; i++)
        {
            int index = i, x = 12 + i / rows * width, y = 133 + i % rows * 38;
            bool endpoint = anchor >= 0 ? i == anchor : i == span.First || i == (span.Full ? n - 1 : span.Last);
            bool inside = anchor >= 0 || span.Full || (i >= span.First && i <= span.Last);
            bool calls = endpoint || line.Calls(i, previewKind);
            int color = endpoint ? Ink : inside && calls ? White : Dim;
            Button(x, y, width - 5, 33, "", () => choose(index), endpoint ? Gold : inside ? Tile : Panel);
            Box(x + 4, y + 4, 3, 25, inside ? Fleet.Color(line.Color) : Planned);
            if (inside)
                Glyph(calls ? TransitGlyph.Call : TransitGlyph.Pass, x + width - 55, y + 9, 15, color);
            Label(x + 13, y, width - 52, 33, $"{i + 1:00}   {Network.Stations[line.Path[i]].Short}", color, 14);
            string state = endpoint ? (i == (anchor >= 0 ? anchor : span.First) ? Tr("起") : Tr("终")) :
                !inside ? "—" : calls ? Tr("停") : Tr("过");
            Label(x + width - 40, y, 24, 33, state, endpoint ? Ink : inside && calls ? Teal : Dim, 14, TextAlignmentOptions.Midline);
        }
    }

    private void PreviewMoves(Itinerary line)
    {
        turnOrder = null;
        try { if (turns.Changed) turnOrder = Investment.Roster(ledger, day, turns); }
        catch (Exception ex) { turns = new Turnaround(ledger.Fleet, line.Id, turns.Span); Draw(notice: ex.Message); return; }
        Draw();
    }

    private void DrawMoves(Itinerary line, bool ready, bool hasShort)
    {
        Label(654, 97, 48, 25, Tr("班次"), Dim, 14);
        Label(702, 97, 46, 25, Tr("全程"), Blue, 13);
        Label(748, 97, 42, 25, Tr("区间"), Teal, 13);
        Label(791, 97, 141, 25, Tr("调整艘数"), Dim, 14, TextAlignmentOptions.Midline);
        for (int k = 0; k < 3; k++)
        {
            int kind = k, y = 128 + k * 40;
            Label(654, y, 50, 32, Fleet.Classes[k], k == previewKind ? Teal : White, 15);
            Label(702, y, 45, 32, (turns.Full[k] - (ready ? turns.Change(k) : 0)).ToString(), Blue, 15);
            Label(748, y, 42, 32, ready ? (turns.Short[k] + turns.Change(k)).ToString() : "—", Teal, 15);
            void Move(int amount) { turns.Move(kind, amount); PreviewMoves(line); }
            if (!ready) continue;
            if (turns.Short[k] + turns.Change(k) > 0)
            {
                Button(827, y, 32, 31, "−", () => Move(-1), Tile, White, 17);
                if (turns.Short[k] + turns.Change(k) >= 5)
                    Button(791, y, 32, 31, "−5", () => Move(-5), Tile, White, 13);
            }
            if (turns.Full[k] - turns.Change(k) > 0)
            {
                Button(864, y, 32, 31, "+", () => Move(1), Tile, Teal, 17);
                if (turns.Full[k] - turns.Change(k) >= 5)
                    Button(900, y, 32, 31, "+5", () => Move(5), Tile, Teal, 13);
            }
        }
        Label(654, 246, 278, 47, ready ?
            Tr("＋ 全程调入本区间，− 恢复全程。优先调新船。") :
            Tr("点两座车站，设定往返区间。"), Dim, 14);
        if (!ready) return;
        if (turns.Changed)
        {
            if (turns.Full[0] + turns.Full[1] + turns.Full[2] == turns.Change(0) + turns.Change(1) + turns.Change(2))
                Label(654, 294, 278, 22, Tr("调整后没有全程船，请核对两端服务。"), Coral, 13);
            Button(654, 330, 278, 40, Tr("确认调整"), () => Act(() =>
            {
                Ledger.Invest(turnOrder);
                AfterFleetOrder(turnOrder);
                turnOrder = null;
            }), Teal, Ink);
            Button(654, 379, 278, 34, Tr("撤回数量调整"), () =>
            {
                turns = new Turnaround(ledger.Fleet, line.Id, turns.Span);
                turnOrder = null;
                Draw();
            }, Tile, White, 14);
            return;
        }
        if (Array.Exists(turns.Short, count => count > 0))
            Button(654, 298, 278, 32, Tr("本区间全部改回全程"), () =>
            {
                for (int k = 0; k < 3; k++) turns.Move(k, -turns.Short[k]);
                PreviewMoves(line);
            }, Tile, Blue, 14);
        if (hasShort)
            Button(654, 339, 278, 32, Tr("本线所有区间改回全程"),
                () => PreviewFleet(() => Investment.RestoreFullRoster(ledger, day, line)), Tile, Blue, 14);
        Button(654, 382, 278, 37, Tr("按此区间采购 · ") + Fleet.Classes[previewKind], () =>
        {
            var selected = turns.Span;
            turns = null;
            targetSpan = selected;
            fleetKind = previewKind;
            analysisOpen = false;
            fleetPage = FleetPage.Shop;
            compareModels = false;
            Draw();
        }, Teal, Ink, 15);
    }
}
