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
    private bool choosingPattern;

    private void StartTurns() => StartTurns(null);

    private void StartTurns(ServiceSpan? suggested)
    {
        adviceView = null;
        var span = targetSpan ?? default;
        if (fleetPage == FleetPage.Routes)
        {
            var active = ledger.Fleet.Ships.Find(s => s.Line == fleetLine && !s.Span.Full);
            span = active?.Span ?? default;
        }
        turns = new Turnaround(ledger.Fleet, fleetLine, suggested ?? span);
        anchor = -1;
        patternPage = 0;
        previewKind = fleetKind;
        choosingPattern = false;
        Draw();
    }

    private void DrawTurnaround(string notice)
    {
        var line = ledger.Fleet.Route(turns.Line);
        if (adviceView?.Entry == turns) { DrawAdvice(line, notice); return; }
        var spans = new List<ServiceSpan>();
        foreach (var ship in ledger.Fleet.Ships)
            if (ship.Line == line.Id && !ship.Span.Full && !spans.Contains(ship.Span)) spans.Add(ship.Span);
        void ClosePicker() { turns = null; Draw(); }
        bool adjust = fleetPage == FleetPage.Routes;
        Label(16, 53, 294, 33, line.Name + " · 大小交路", Fleet.Color(line.Color), 18);
        if (adjust)
            Button(312, 55, 127, 30, "智能交路推荐", () => StartAdvice(turns.Span), Tile, Gold, 14);
        IconButton(TransitGlyph.Back, 854, 55, 78, 30, "返回", ClosePicker);
        Label(16, 448, 926, 30, notice.Length > 0 ? notice :
            "双向运营，区间两端必停，中途沿用本线停站表。按编号选择同一段，环线以起点为折返点。", notice.Length > 0 ? Gold : Dim, 14);

        CaptureRegion(refresh =>
        {
            void Pick(ServiceSpan span)
            {
                anchor = -1;
                choosingPattern = false;
                turns = new Turnaround(ledger.Fleet, line.Id, span);
                refresh();
            }
            void Choose(int index)
            {
                if (anchor < 0 || index == anchor)
                {
                    anchor = anchor < 0 ? index : -1;
                    refresh();
                }
                else Pick(ServiceSpan.Between(line, anchor, index));
            }

            var span = turns.Span;
            bool ready = anchor < 0 && !choosingPattern;
            void ToggleList() { choosingPattern = !choosingPattern; refresh(); }
            if (choosingPattern)
                IconButton(TransitGlyph.Back, 447, 55, 110, 30, "返回选站", ToggleList, Tile, Blue);
            else if (spans.Count > 0)
                PickerButton(447, 55, 110, 30, $"小交路 {spans.Count}", ToggleList);
            Button(565, 55, 82, 30, "大交路", () => Pick(default), Tile, Blue, 14);
            if (choosingPattern)
            {
                Label(16, 94, 455, 26, "点击已有区间，查看或修改配船", Dim, 14);
                Pager(499, 94, patternPage, (spans.Count + 15) / 16, p => { patternPage = p; refresh(); });
                for (int i = patternPage * 16; i < spans.Count && i < (patternPage + 1) * 16; i++)
                {
                    var choice = spans[i];
                    int n = ledger.Fleet.Ships.FindAll(s => s.Line == line.Id && s.Span.Equals(choice)).Count;
                    Button(12 + i % 2 * 310, 132 + i % 16 / 2 * 38, 304, 33, $"{choice.Title(line)}    {n} 艘",
                        () => Pick(choice), choice.Equals(span) ? Blue : Tile, choice.Equals(span) ? Ink : White, 15);
                }
            }
            else
            {
                string hint = anchor < 0 ? "依次点击两个站名选区间" : $"起点  {Network.Stations[line.Path[anchor]].Short}    再选终点";
                Label(16, 92, 314, 32, hint, anchor < 0 ? White : Gold, 15);
                for (int k = 0; k < 3; k++)
                {
                    int kind = k;
                    bool selected = kind == previewKind;
                    Button(355 + k * 91, 94, 86, 27, Fleet.Classes[k], () =>
                    {
                        previewKind = kind;
                        refresh();
                    }, selected ? Teal : Tile, selected ? Ink : White, 14);
                }
                DrawSpanStops(line, span, Choose);
            }
            string title = choosingPattern ? "选择小交路" : anchor >= 0 ?
                $"{Network.Stations[line.Path[anchor]].Short} — 请选择终点" : span.Full ?
                $"{AnalysisStation(line.Path[0])} — {AnalysisStation(line.Path[line.Path.Length - 1])} · 全程" : span.Title(line);
            Label(654, 54, 194, 32, title, span.Full ? Blue : Teal, 15);
            if (adjust)
                DrawMoves(line, ready && !span.Full, refresh);
            else
            {
                bool shop = fleetPage == FleetPage.Shop;
                Label(654, 103, 278, 56, shop ? "新购船将直接按此交路排班" : $"应用至已选 {fleetSelection.Count} 艘船", Teal, 16);
                Label(654, 172, 278, 78, !shop && keepKinds ?
                    "保留各船种别。左侧按钮仅切换停站预览。" : $"种别    {Fleet.Classes[previewKind]}\n确认交路后可继续修改种别。", Dim, 15);
                if (ready)
                    Button(654, 283, 278, 35, "使用此交路", () => { targetSpan = span; fleetKind = previewKind; ClosePicker(); }, Teal, Ink);
                if (!shop)
                    Button(654, 329, 278, 35, "同线保留原交路 · 跨线跑全程", () => { targetSpan = null; ClosePicker(); }, Tile, Blue, 14);
            }
        });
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
            string state = endpoint ? (i == (anchor >= 0 ? anchor : span.First) ? "起" : "终") :
                !inside ? "—" : calls ? "停" : "过";
            Label(x + width - 40, y, 24, 33, state, endpoint ? Ink : inside && calls ? Teal : Dim, 14, TextAlignmentOptions.Midline);
        }
    }

    private void DrawMoves(Itinerary line, bool ready, Action refresh)
    {
        Label(654, 97, 48, 25, "种别", Dim, 14);
        Label(702, 97, 46, 25, "大交路", Blue, 13);
        Label(748, 97, 42, 25, "小交路", Teal, 13);
        Label(791, 97, 141, 25, "调整艘数", Dim, 14, TextAlignmentOptions.Midline);
        for (int k = 0; k < 3; k++)
        {
            int kind = k, y = 128 + k * 40;
            Label(654, y, 50, 32, Fleet.Classes[k], k == previewKind ? Teal : White, 15);
            Label(702, y, 45, 32, (turns.Full[k] - (ready ? turns.Change(k) : 0)).ToString(), Blue, 15);
            Label(748, y, 42, 32, ready ? (turns.Short[k] + turns.Change(k)).ToString() : "—", Teal, 15);
            void Move(int amount) { turns.Move(kind, amount); refresh(); }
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
            "＋ 大交路调入本区间，− 恢复全程。优先调新船。" :
            "大交路跑全程。选两个折返点设置小交路。", Dim, 14);
        if (!ready) return;
        if (turns.Changed)
        {
            if (turns.Full[0] + turns.Full[1] + turns.Full[2] == turns.Change(0) + turns.Change(1) + turns.Change(2))
                Label(654, 294, 278, 22, "调整后没有全程船，请核对两端服务。", Coral, 13);
            Button(654, 318, 278, 37, "试算本次调度", () => PreviewFleet(() => Investment.Roster(ledger, day, turns)), Teal, Ink);
            Button(654, 370, 278, 33, "撤回数量调整", () => { turns = new Turnaround(ledger.Fleet, line.Id, turns.Span); refresh(); }, Tile, White, 14);
            return;
        }
        if (Array.Exists(turns.Short, count => count > 0))
            Button(654, 316, 278, 32, "本区间全部调回大交路", () =>
            {
                for (int k = 0; k < 3; k++) turns.Move(k, -turns.Short[k]);
                refresh();
            }, Tile, Blue, 14);
        Button(654, 356, 278, 34, "按此区间采购 · " + Fleet.Classes[previewKind], () =>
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
        Label(654, 395, 278, 32, "指定船号可在「我的船队」多选。", Dim, 14);
    }
}
