using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private const int StripLegs = 4;
    private int stripStart, selectedLeg = -1, dispatchFocus = -1, firstStop = -1;
    private readonly List<(RectTransform icon, int from, int to, float offset, float speed, int lane)> dispatchIcons = new();
    private float stripLeft, stripStep;

    internal static int StripWindow(int segments, int leg) =>
        Math.Clamp(leg - 1, 0, Math.Max(0, segments - StripLegs));

    // Positions are visits, not station IDs. A loop has two distinct visits
    // to its terminus and a short service must reverse at its own endpoints.
    internal static float ShuttlePosition(int first, int last, float phase)
    {
        float span = last - first;
        float t = phase % (span * 2);
        return first + (t <= span ? t : span * 2 - t);
    }

    private void AnimateDispatch()
    {
        if (dispatchIcons.Count == 0) return;
        float now = Time.unscaledTime;
        ulong occupied = 0;
        foreach (var item in dispatchIcons)
        {
            float t = now * item.speed + item.offset;
            float step = ShuttlePosition(item.from, item.to, t);
            float x = stripLeft + (step - stripStart) * stripStep;
            if (x < 42 || x > 598) { item.icon.localScale = Vector3.zero; continue; }
            int slot = (int)((x - 42) / 26) + 2 + item.lane * 28;
            if ((occupied & (1UL << slot)) != 0) { item.icon.localScale = Vector3.zero; continue; }
            occupied |= 31UL << (slot - 2);
            bool outward = t % (2 * (item.to - item.from)) < item.to - item.from;
            item.icon.anchoredPosition = new Vector2(x, item.lane == 0 ? -144 : -298);
            item.icon.localScale = new Vector3(outward ? 1 : -1, 1, 1);
        }
    }

    private static int StripTint(Traffic plan, int edge)
    {
        var f = plan.Lines[edge];
        if (!plan.Dispatch || f.Capacity == 0) return Planned;
        int load = LineOperations.Load(f.Riders, f.Capacity);
        return load >= 95 ? Coral : load >= 70 ? Gold : Teal;
    }

    private void DrawStrip(Itinerary line, Traffic plan, ServiceSpan span, bool interactive)
    {
        int legs = line.Path.Length - 1;
        int shown = Math.Min(StripLegs, legs);
        stripStart = Math.Clamp(stripStart, 0, legs - shown);
        int end = stripStart + shown;
        int left = shown switch { 1 => 135, 2 => 99, _ => 76 };
        stripLeft = left;
        stripStep = (640 - left * 2f) / shown;
        int X(int i) => left + (int)Math.Round((i - stripStart) * stripStep);
        int Begin(ServiceSpan s) => s.Full ? 0 : s.First;
        int End(ServiceSpan s) => s.Full ? legs : s.Last;
        var shortLeg = new bool[legs];
        int full = 0, partial = 0;
        foreach (var run in plan.Runs)
        {
            if (run.Route.Id != line.Id) continue;
            var section = run.Ship.Span;
            if (section.Full) full++;
            else
            {
                partial++;
                for (int i = section.First; i < section.Last; i++) shortLeg[i] = true;
            }
        }
        Surface(12, 94, 614, 264, 0x0A223B);
        Box(14, 96, 610, 260, Blue).sprite = Sky();
        Label(26, 99, 330, 26, line.Paused ? "已暂停" : $"全程 {full} 艘     区间 {partial} 艘", White, 16);
        if (legs > shown)
        {
            void Pan(int direction)
            {
                stripStart = Math.Clamp(stripStart + direction * shown, 0, legs - shown);
                Draw();
            }
            if (stripStart > 0) Button(419, 99, 38, 27, "<", () => Pan(-1));
            Label(458, 99, 112, 27, $"站 {stripStart + 1}–{end + 1} / {legs + 1}", Blue, 14, TextAlignmentOptions.Midline);
            if (end < legs) Button(574, 99, 38, 27, ">", () => Pan(1));
        }

        for (int i = stripStart; i < end; i++)
        {
            int index = i, edge = line.Edge(i), x = X(i), width = X(i + 1) - x, center = x + width / 2;
            var f = plan.Lines[edge];
            int color = StripTint(plan, edge);
            if (i == selectedLeg) Glow(center, 215, width + 42, 71, 0x385676);
            Box(x, 201, width, 34, color).sprite = RailArt.Get(RailStyle.Double);
            if (interactive)
            {
                var hit = Box(center - 27, 188, 54, 80, Ink);
                hit.color = Color.clear;
                Link(hit, () => SelectLeg(line, index));
            }
            string load = plan.Dispatch && f.Capacity > 0 ? $"{LineOperations.Load(f.Riders, f.Capacity)}%" : "—";
            Label(center - 32, 240, 64, 24, load, color, 14, TextAlignmentOptions.Midline);
            if (i == selectedLeg) Box(center - 18, 263, 36, 2, color);
            if (f.Blocked > 0 && plan.Dispatch)
            {
                int waiting = f.Blocked < 100 ? 1 : f.Blocked < 500 ? 2 : 3;
                for (int j = 0; j < waiting; j++)
                    Glyph(TransitGlyph.Population, center - waiting * 6 + 12 * j, 188, 13, Coral);
            }
            bool selected = !span.Full && i >= span.First && i < span.Last;
            if (selected || shortLeg[i])
            {
                int ink = selected ? Gold : Teal;
                Box(x, 287, width, 22, ink).sprite = RailArt.Get(RailStyle.Service);
                if (i == stripStart || !shortLeg[i - 1] || selected && i == span.First) Box(x - 2, 292, 4, 12, ink);
                if (i + 1 == end || !shortLeg[i + 1] || selected && i + 1 == span.Last) Box(X(i + 1) - 2, 292, 4, 12, ink);
            }
        }

        for (int i = stripStart; i <= end; i++)
        {
            int visit = i, id = line.Path[i], x = X(i);
            bool pin = firstStop == i || !span.Full && (i == span.First || i == span.Last);
            if (pin) Glow(x, 211, 128, 119, 0x9E7234);
            int size = shown < 3 ? 166 : 110;
            StationScene(TransitArt.Station(id, plan.Areas[id].Level), x, 234, size, 76);
            if (interactive && legs > 1)
            {
                var hit = Box(x - 38, 157, 76, 110, Ink);
                hit.color = Color.clear;
                Link(hit, () => SelectStop(line, visit));
            }
            Label(x - 44, 237, 88, 27, Network.Stations[id].Short, pin ? Gold : White, 15, TextAlignmentOptions.Midline);
            if (plan.Dispatch && plan.Stops[id].Blocked > 0)
                Label(x - 43, 261, 86, 20, "站内拥堵", Coral, 12, TextAlignmentOptions.Midline);
        }
        if (span.Full && partial == 0)
            Label(22, 283, 594, 29, legs == 1 ? "两站直达" : firstStop >= 0 ? "再点一站，确定往返区间" :
                interactive ? "点航段看客流   ·   点两站设区间" : "全程运行", Dim, 14, TextAlignmentOptions.Midline);

        // The lower strip is also a direct jump to any part of a long route.
        for (int i = 0; i < legs; i++)
        {
            int index = i, x = 27 + 584 * i / legs, width = 27 + 584 * (i + 1) / legs - x;
            Box(x, 329, width - 2, 7, StripTint(plan, line.Edge(i)));
            if (i >= stripStart && i < end) Box(x, 341, width, 2, Blue);
            if (!span.Full && i >= span.First && i < span.Last) Box(x, 321, width, 3, Gold);
            if (i == selectedLeg) Box(x + width / 2 - 2, 326, 4, 13, White);
            var hit = Box(x, 318, width, 33, Ink);
            hit.color = Color.clear;
            Link(hit, () =>
            {
                stripStart = StripWindow(legs, index);
                if (interactive && firstStop < 0) SelectLeg(line, index);
                else Draw();
            });
        }
        if (!plan.Dispatch) return;
        int drawn = 0;
        foreach (var run in plan.Runs)
        {
            if (run.Route.Id != line.Id) continue;
            var s = run.Ship.Span;
            if (End(s) <= stripStart || Begin(s) >= end) continue;
            float offset = 2f * (End(s) - Begin(s)) * ((drawn * .618034f) % 1);
            var sprite = Vessel(run.Ship.Model, s.Full ? 72 : 63, s.Full ? Blue : Teal, -1);
            dispatchIcons.Add((sprite, Begin(s), End(s), offset, .46f * run.Ship.Spec.Speed / 100, s.Full ? 0 : 1));
            if (++drawn == 48) break;
        }
        AnimateDispatch();
    }
}
