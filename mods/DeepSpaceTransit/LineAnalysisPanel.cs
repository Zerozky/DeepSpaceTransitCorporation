using System;
using TMPro;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private bool analysisOpen;
    private const int AnalysisRows = 9;
    private int analyzedLine, analysisSegmentPage, analysisSegment;

    private static string AnalysisStation(int id) => Network.Stations[id].Short;
    private static int AnalysisHeat(SegmentLoad segment) => segment.Seats == 0 ? Planned :
        segment.Percent >= 95 ? Coral : segment.Percent >= 70 ? Gold : segment.Percent >= 40 ? Teal : Blue;
    private static string AnalysisMoney(long amount) => (amount / 100m).ToString("#,0.##");

    private void DrawLineAnalysis(Itinerary line, Action back)
    {
        var report = new LineOperations(line, traffic);
        if (analyzedLine != line.Id)
        {
            analyzedLine = line.Id;
            analysisSegmentPage = 0;
            analysisSegment = -1;
        }
        analysisSegmentPage = Math.Clamp(analysisSegmentPage, 0, (report.Segments.Length - 1) / AnalysisRows);
        if (analysisSegment >= report.Segments.Length) analysisSegment = -1;

        Label(16, 50, 338, 32, line.Name + Tr("  ·  运营分析"), Fleet.Color(line.Color), 19);
        string status = line.Paused ? Tr("线路已暂停") : report.Peak < 0 ? Tr("暂无有效排班") :
            traffic.Dispatch ? Tr("今日预测 · 双向合计") : Tr("停班保护 · 以下为计划值");
        Label(602, 50, 216, 32, status, traffic.Dispatch ? Dim : Gold, 14, TextAlignmentOptions.MidlineRight);
        IconButton(TransitGlyph.Back, 830, 52, 112, 28, Tr("返回线路"), back, Tile, Blue);

        void Metric(int x, string title, string value, int color)
        {
            Box(x, 87, 225, 41, Panel);
            Box(x, 87, 3, 41, color);
            Label(x + 11, 87, 94, 41, title, Dim, 14);
            Label(x + 102, 87, 113, 41, value, color, 17, TextAlignmentOptions.MidlineRight);
        }
        Metric(12, Tr("登船人次"), $"{report.Boardings:N0}", Teal);
        Metric(247, Tr("航段平均占用"), report.Peak < 0 ? "—" : $"{report.OverallLoad}%", Blue);
        Metric(482, Tr("舱位流失"), $"{report.SeatDenied:N0}", report.SeatDenied > 0 ? Coral : White);
        Metric(717, Tr("航站流失"), $"{report.StationDenied:N0}", report.StationDenied > 0 ? Coral : White);

        CaptureRegion(refresh =>
        {
            void SelectSegment(int index)
            {
                analysisSegment = index;
                analysisSegmentPage = index / AnalysisRows;
                refresh();
            }
            if (line.Path.Length > 2)
            {
                int segment = analysisSegment >= 0 ? analysisSegment : report.Peak;
                var focus = segment >= 0 ? report.BusySpan(line, segment) : default;
                Button(360, 52, 125, 28, Tr("智能调度"), () => StartAdvice(analysisSegment >= 0 ? focus : default), Gold, Ink, 14);
                Button(491, 52, 107, 28, segment < 0 ? Tr("调整区间") : Tr("调度区间"), () => StartTurns(focus), Tile, Blue, 14);
            }
            Label(14, 132, 570, 22, Tr("区间热力图  ·  灰色无班次，青色至红色表示占用率升高"), Dim, 13);
            if (report.Peak >= 0)
            {
                var peak = report.Segments[report.Peak];
                Button(704, 131, 238, 24, Fmt($"最拥挤  {AnalysisStation(peak.From)}–{AnalysisStation(peak.To)}  {peak.Percent}%"),
                    () => SelectSegment(report.Peak), Tile, AnalysisHeat(peak), 13);
            }
            for (int i = 0; i < report.Segments.Length; i++)
            {
                int index = i;
                var segment = report.Segments[index];
                int x = 12 + 930 * index / report.Segments.Length;
                int right = 12 + 930 * (index + 1) / report.Segments.Length;
                Button(x, 158, right - x - 2, 13, "", () => SelectSegment(index), AnalysisHeat(segment));
                if (index == analysisSegment) Box(x, 173, right - x - 2, 2, White);
            }
            DrawSegments(report, SelectSegment, refresh);
            DrawLineStations(report);
            DrawServiceOperations(report);
            int full = 0, shortRuns = 0;
            foreach (var ship in ledger.Fleet.Ships)
            {
                if (ship.Line != line.Id) continue;
                if (ship.Span.Full) full++; else shortRuns++;
            }
            Glyph(TransitGlyph.Full, 427, 410, 24, Blue);
            Label(456, 410, 109, 25, Fmt($"全程 {full} 艘"), Blue, 14);
            Glyph(TransitGlyph.Short, 568, 410, 24, Teal);
            Label(597, 410, 110, 25, Fmt($"区间 {shortRuns} 艘"), Teal, 14);
        });
    }

    private void DrawSegments(LineOperations report, Action<int> select, Action refresh)
    {
        Label(16, 181, 394, 26, Tr("区间占用"), White, 17);
        Label(31, 207, 143, 22, Tr("航段"), Dim, 13);
        Label(173, 207, 104, 22, Tr("乘客 / 舱位"), Dim, 13, TextAlignmentOptions.MidlineRight);
        Label(291, 207, 63, 22, Tr("占用率"), Dim, 13, TextAlignmentOptions.MidlineRight);
        Label(363, 207, 48, 22, Tr("流失"), Dim, 13, TextAlignmentOptions.MidlineRight);
        int start = analysisSegmentPage * AnalysisRows;
        for (int i = start; i < report.Segments.Length && i < start + AnalysisRows; i++)
        {
            int index = i, y = 229 + (i - start) * 19;
            var segment = report.Segments[index];
            int heat = AnalysisHeat(segment), selected = index == analysisSegment ? Blue : Tile;
            Button(12, y, 404, 18, "", () => select(index), selected);
            int ink = index == analysisSegment ? Ink : White;
            Box(15, y + 3, 3, 12, heat);
            Label(22, y, 152, 18, $"{i + 1:00}  {AnalysisStation(segment.From)}–{AnalysisStation(segment.To)}", ink, 13);
            Label(171, y, 106, 18, segment.Seats == 0 ? "—" : $"{segment.Riders:N0} / {segment.Seats:N0}",
                ink, 13, TextAlignmentOptions.MidlineRight);
            Label(287, y, 67, 18, segment.Seats == 0 ? "—" : $"{segment.Percent}%",
                index == analysisSegment ? Ink : heat, 13, TextAlignmentOptions.MidlineRight);
            Label(356, y, 55, 18, segment.Denied == 0 ? "—" : $"{segment.Denied:N0}",
                index == analysisSegment ? Ink : segment.Denied == 0 ? Dim : Coral, 13, TextAlignmentOptions.MidlineRight);
        }
        Pager(291, 410, analysisSegmentPage, (report.Segments.Length + AnalysisRows - 1) / AnalysisRows, p =>
        {
            analysisSegmentPage = p;
            analysisSegment = -1;
            refresh();
        });
    }

    // Include the far endpoint of the last visible segment. On a ring the
    // terminus is listed once per page, even when its two visits are visible.
    internal static int[] AnalysisStations(LineOperations report, int page)
    {
        int first = page * AnalysisRows;
        int count = Math.Min(AnalysisRows, report.Segments.Length - first);
        bool wraps = report.Segments[first].From == report.Segments[first + count - 1].To;
        var stations = new int[count + (wraps ? 0 : 1)];
        for (int i = 0; i < count; i++) stations[i] = report.Segments[first + i].From;
        if (!wraps) stations[count] = report.Segments[first + count - 1].To;
        return stations;
    }

    private void DrawLineStations(LineOperations report)
    {
        Label(429, 181, 281, 26, Tr("沿线航站"), White, 17);
        void Count(int x, int y, string value, int color = Dim) =>
            Label(x, y, 51, 18, value, color, 13, TextAlignmentOptions.MidlineRight);
        Count(490, 209, Tr("上船"));
        Count(544, 209, Tr("下船"));
        Count(598, 209, Tr("换乘"));
        Count(652, 209, Tr("流失"));
        var displayed = AnalysisStations(report, analysisSegmentPage);
        var activity = report.Activity;
        for (int i = 0; i < displayed.Length; i++)
        {
            int id = displayed[i], y = 229 + i * 18;
            bool selected = analysisSegment >= 0 &&
                (id == report.Segments[analysisSegment].From || id == report.Segments[analysisSegment].To);
            Box(425, y, 283, 18, selected ? Grid : Panel);
            bool transfer = activity.Transfers[id] > 0;
            Glyph(transfer ? TransitGlyph.Transfer : TransitGlyph.Call, 427, y + 2, 14, transfer ? Teal : Dim);
            Label(444, y, 46, 18, AnalysisStation(id), selected ? Blue : White, 13);
            Count(490, y, $"{activity.Boarded[id]:N0}", White);
            Count(544, y, $"{activity.Alighted[id]:N0}", White);
            Count(598, y, $"{activity.Transfers[id]:N0}", Teal);
            Count(652, y, activity.StationDenied[id] == 0 ? "—" : $"{activity.StationDenied[id]:N0}",
                activity.StationDenied[id] == 0 ? Dim : Coral);
        }
    }

    private void DrawServiceOperations(LineOperations report)
    {
        Label(721, 181, 220, 26, Tr("按停站方式计收支"), White, 17);
        for (int k = 0; k < report.Classes.Length; k++)
        {
            var service = report.Classes[k];
            int y = 209 + k * 66, color = k == 2 ? Gold : k == 1 ? Blue : Teal;
            Box(717, y, 225, 61, Panel);
            Box(717, y, 3, 61, color);
            Label(728, y + 4, 55, 19, Fleet.Classes[k], color, 14);
            Label(781, y + 4, 151, 19, Fmt($"{service.Ships} 艘 · {service.Departures} 班 · {service.Boardings:N0} 人次"),
                Dim, 12, TextAlignmentOptions.MidlineRight);
            Label(728, y + 25, 98, 15, Tr("票款"), Dim, 12);
            Label(831, y + 25, 99, 15, Tr("运营净额"), Dim, 12, TextAlignmentOptions.MidlineRight);
            Label(728, y + 40, 98, 18, AnalysisMoney(service.Fare), White, 14);
            Label(831, y + 40, 99, 18, AnalysisMoney(service.Net), service.Net < 0 ? Coral : Teal, 14,
                TextAlignmentOptions.MidlineRight);
        }
        Label(724, 409, 211, 29, Tr("扣船舶维护及自营航段分摊"), Dim, 12);
    }
}
