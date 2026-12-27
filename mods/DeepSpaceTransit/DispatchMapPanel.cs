using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepSpaceTransit;

public sealed class RouteWheel : MonoBehaviour, IScrollHandler
{
    internal Action<float> Move;
    public void OnScroll(PointerEventData e)
    {
        float delta = e.scrollDelta.y != 0 ? -e.scrollDelta.y : e.scrollDelta.x;
        if (delta == 0) return;
        Move(delta);
        e.Use();
    }
}

public sealed partial class TransitPanel
{
    private const int StripLegs = 3;
    private int stripStart, selectedLeg = -1, dispatchFocus = -1, firstStop = -1;
    private readonly List<(RectTransform icon, DispatchMotion motion)> dispatchIcons = new();
    private RectTransform dispatchContent, stripThumb;
    private float stripLeft, stripStep, visibleStart;
    private int stripLength;

    internal static int StripWindow(int segments, int leg) =>
        Math.Clamp(leg - 1, 0, Math.Max(0, segments - StripLegs));

    internal static int Roll(int segments, int start, float delta) =>
        Math.Clamp(start + Math.Sign(delta) * Math.Max(1, (int)Math.Round(Math.Abs(delta))), 0, Math.Max(0, segments - StripLegs));

    private void AnimateDispatch()
    {
        if (dispatchContent == null) return;
        if (visibleStart != stripStart)
        {
            visibleStart = Mathf.MoveTowards(visibleStart, stripStart, Time.unscaledDeltaTime * 9);
            PositionStrip();
        }
        float now = Time.unscaledTime;
        foreach (var item in dispatchIcons)
        {
            var (step, forward) = item.motion.At(now);
            item.icon.anchoredPosition = new Vector2(stripLeft + step * stripStep, forward ? -17 : -40);
            item.icon.localScale = new Vector3(forward ? 1 : -1, 1, 1);
        }
    }

    private void PositionStrip()
    {
        dispatchContent.anchoredPosition = new Vector2(dispatchContent.sizeDelta.x / 2 - visibleStart * stripStep, -94);
        stripThumb.anchoredPosition = new Vector2(26 + 586f * visibleStart / stripLength + stripThumb.sizeDelta.x / 2, -350);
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
        int legs = stripLength = line.Path.Length - 1;
        int shown = Math.Min(StripLegs, legs);
        visibleStart = stripStart = Math.Clamp(stripStart, 0, legs - shown);
        stripLeft = shown == 1 ? 133 : 67;
        stripStep = (614 - stripLeft * 2) / shown;
        int X(int i) => (int)Math.Round(stripLeft + i * stripStep);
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
        var parent = board;
        var skyBox = Box(12, 94, 614, 264, Blue);
        skyBox.sprite = Sky();
        skyBox.raycastTarget = true;
        skyBox.gameObject.AddComponent<RouteWheel>().Move = delta => stripStart = Roll(legs, stripStart, delta);
        board = skyBox.rectTransform;
        var viewport = Box(0, 30, 614, 188, Ink);
        viewport.color = Color.clear;
        viewport.gameObject.AddComponent<RectMask2D>();
        board = viewport.rectTransform;
        dispatchContent = Place("航线", 0, 0, 614 + (legs - shown) * stripStep, 188);
        board = dispatchContent;
        void Target(int x, int y, int w, int h, Action action)
        {
            var hit = Box(x, y, w, h, Ink);
            hit.color = Color.clear;
            Link(hit, action);
        }
        bool choosing = interactive && desk == Desk.Interval;
        for (int i = 0; i < legs; i++)
        {
            int index = i, edge = line.Edge(i), x = X(i), width = X(i + 1) - x, center = x + width / 2;
            var f = plan.Lines[edge];
            int color = StripTint(plan, edge);
            bool selected = !span.Full && i >= span.First && i < span.Last;
            if (i == selectedLeg) Glow(center, 104, width + 28, 92, 0x345976);
            Box(x, 89, width, 32, color).sprite = RailArt.Get(RailStyle.Double);
            if (selected || shortLeg[i])
                Box(x, 111, width, 12, selected ? Gold : Teal).sprite = RailArt.Get(RailStyle.Service);
            if (f.Blocked > 0 && plan.Dispatch)
            {
                int waiting = f.Blocked < 100 ? 1 : f.Blocked < 500 ? 2 : 3;
                for (int j = 0; j < waiting; j++)
                    Glyph(TransitGlyph.Population, center - waiting * 7 + 14 * j, 73, 15, Coral);
            }
            string load = plan.Dispatch && f.Capacity > 0 ? $"{LineOperations.Load(f.Riders, f.Capacity)}%" : "—";
            bool focus = i == selectedLeg || selected;
            if (focus) Skin(Box(x + 2, 151, width - 4, 34, White), Finish.Key);
            Skin(Box(x + 5, 154, width - 10, 28, color), Finish.Key);
            Label(x + 5, 153, width - 10, 30, load, Ink, 16, TextAlignmentOptions.Midline);
            if (interactive && !choosing)
            {
                Target(x, 151, width, 37, () => SelectLeg(line, index));
                Target(x + 49, 55, width - 98, 96, () => SelectLeg(line, index));
            }
        }
        for (int i = 0; i <= legs; i++)
        {
            int visit = i, id = line.Path[i], x = X(i);
            bool pin = firstStop == i || !span.Full && (i == span.First || i == span.Last);
            if (pin) Glow(x, 94, 138, 112, 0x9E7234);
            StationScene(TransitArt.Station(id, plan.Areas[id].Level), x, 120, 131, 70);
            string name = Network.Stations[id].Short;
            Label(x - 67, 120, 134, 28, name, pin ? Gold : White, 16, TextAlignmentOptions.Midline);
            if (plan.Dispatch && plan.Stops[id].Blocked > 0)
                Glyph(TransitGlyph.Population, x + name.Length * 8 + 3, 127, 14, Coral);
            if (interactive)
                Target(x - 49, 50, 98, 100, () =>
                {
                    if (choosing) SelectStop(line, visit);
                    else SelectLeg(line, Math.Min(visit, legs - 1));
                });
        }
        if (plan.Dispatch)
            foreach (var motion in DispatchMotion.Build(plan.Runs, line.Id))
            {
                var ship = motion.Ship;
                var icon = Vessel(ship.Model, 62, ship.Span.Full ? Blue : Gold, ship.Class);
                dispatchIcons.Add((icon, motion));
            }
        board = skyBox.rectTransform;
        Label(14, 2, 320, 27, line.Paused ? "已暂停" : $"全程 {full} 艘     区间 {partial} 艘", White, 16);
        string tip = choosing ? firstStop < 0 ? "点两站划区间" : "再点一站" :
            legs > shown ? interactive ? "滚轮横移   ·   点色条定位" : "滚轮横移" : interactive ? "点色条选择航段" : "";
        Label(311, 2, 289, 27, tip, Blue, 14, TextAlignmentOptions.MidlineRight);
        for (int i = 0; i < legs; i++)
        {
            int index = i, x = 14 + 586 * i / legs, width = 14 + 586 * (i + 1) / legs - x;
            Box(x, 229, width - 2, 19, StripTint(plan, line.Edge(i)));
            if (i == selectedLeg) Box(x + width / 2 - 2, 227, 4, 23, White);
            if (!span.Full && i >= span.First && i < span.Last) Box(x, 223, width, 3, Gold);
            Target(x, 219, width, 44, () =>
            {
                stripStart = StripWindow(legs, index);
                if (interactive && !choosing) SelectLeg(line, index);
            });
        }
        board = parent;
        stripThumb = Box(0, 0, 586f * shown / legs, 4, Blue).rectTransform;
        PositionStrip();
        AnimateDispatch();
    }
}
