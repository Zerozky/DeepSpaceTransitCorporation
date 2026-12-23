using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private Action refreshCommuteArrows;
    private List<(int Origin, int Destination, int Riders)> rankedCommutes;
    private TMP_Text commuteLegend;
    private int displayedCommuteStation = int.MinValue;
    private string commuteSummary;

    private void ClearCommuteOverlay()
    {
        refreshCommuteArrows = null;
        rankedCommutes = null;
        commuteLegend = null;
        commuteSummary = "";
        displayedCommuteStation = int.MinValue;
    }

    private void BeginCommuteOverlay()
    {
        rankedCommutes = CommuteMap.Rank(traffic.CommuteFlows);
        refreshCommuteArrows = CaptureRegion(DrawCommuteArrows);
    }

    private void RefreshCommuteOverlay()
    {
        if (refreshCommuteArrows != null && displayedCommuteStation != (route < 0 ? station : -1))
            refreshCommuteArrows();
    }

    private void DrawCommuteArrows()
    {
        displayedCommuteStation = route < 0 ? station : -1;
        var links = CommuteMap.Select(rankedCommutes, displayedCommuteStation);
        if (links.Count == 0)
        {
            commuteSummary = "当前方案暂无站间通勤";
        }
        else
        {
            int peak = rankedCommutes[0].Riders;
            for (int i = links.Count - 1; i >= 0; i--)
            {
                var link = links[i];
                var from = Network.Stations[link.Origin];
                var to = Network.Stations[link.Destination];
                var a = new Vector2(from.X, MapTop + from.Y);
                var b = new Vector2(to.X, MapTop + to.Y);
                var direction = (b - a).normalized;
                // Reverse pairs use opposite sides of the axis. End arrows stop
                // outside the station buttons even when the line is nearly horizontal.
                var offset = new Vector2(-direction.y, direction.x) * 15;
                float trim = Mathf.Min(48 / Mathf.Max(.01f, Mathf.Abs(direction.x)), 21 / Mathf.Max(.01f, Mathf.Abs(direction.y)));
                a += direction * trim + offset;
                b -= direction * (trim + 3) - offset;
                float length = (b - a).magnitude;
                if (Vector2.Dot(b - a, direction) < 12) continue;
                var center = (a + b) / 2;
                float width = 3 + 11 * Mathf.Sqrt((float)link.Riders / peak);
                bool related = link.Origin == displayedCommuteStation || link.Destination == displayedCommuteStation;
                int color = related ? Gold : 0x6A9ABF;
                var rotation = Quaternion.Euler(0, 0, -Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
                Box(center.x - length / 2, center.y - width / 2, length, width, color)
                    .rectTransform.localRotation = rotation;
                float size = 18 + width * 1.5f;
                Glyph(TransitGlyph.Arrow, b.x - size / 2, b.y - size / 2, size, color)
                    .rectTransform.localRotation = rotation;
            }
            var strongest = links[0];
            bool local = strongest.Origin == displayedCommuteStation || strongest.Destination == displayedCommuteStation;
            commuteSummary = $"{(local ? "本站" : "全网")}最大方向  {Network.Stations[strongest.Origin].Short} → " +
                $"{Network.Stations[strongest.Destination].Short}  {strongest.Riders:N0} 人";
        }
        if (commuteLegend != null) commuteLegend.text = CommuteLegendText;
    }

    private string CommuteLegendText => (!traffic.Dispatch && traffic.Expenses > 0 ? "停班前计划 · " : "") +
        commuteSummary + "   ·   箭头指向就业站，线宽表示人数";

    private void DrawCommuteLegend()
    {
        commuteLegend = Label(18, 433, 604, 14, CommuteLegendText, Dim, 12);
    }
}
