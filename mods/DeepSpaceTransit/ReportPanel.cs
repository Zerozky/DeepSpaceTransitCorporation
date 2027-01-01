using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private int reportOffset;
    private bool fullPeriod = true;

    private void DrawReports()
    {
        var days = ledger.History.Days;
        int first = Math.Max(0, days.Count - (fullPeriod ? Reports.Limit : 7));
        int count = days.Count - first;
        bool preview = count == 0;
        reportOffset = Math.Clamp(reportOffset, 0, Math.Max(0, count - 1));
        Action refreshSelection = null;
        void SelectOffset(int offset)
        {
            if (offset == reportOffset) return;
            reportOffset = offset;
            refreshSelection();
        }

        Label(16, 52, 340, 32, Tr("经营走势    /    信用点"), White, 19);
        void Period(int x, string name, bool full) =>
            Button(x, 52, 86, 30, name, () => { fullPeriod = full; reportOffset = 0; Draw(); },
                full == fullPeriod ? Teal : Tile, full == fullPeriod ? Ink : White, 15);
        Period(446, Tr("近 7 期"), false);
        Period(540, Tr("近 28 期"), true);
        int total = 0, fares = 0, rent = 0, trips = 0, low = 0, high = 1;
        for (int i = first; i < days.Count; i++)
        {
            var d = days[i];
            total += d.Paid;
            fares += d.Net;
            rent += d.Rent;
            trips += d.Trips;
            low = Math.Min(low, d.Net);
            high = Math.Max(high, Math.Max(d.Paid, d.Rent));
        }
        void Metric(int x, string title, int value, int color, TransitGlyph glyph)
        {
            Box(x, 92, 148, 64, Panel);
            Box(x, 92, 4, 64, color);
            Label(x + 14, 96, 130, 22, title, Dim, 14);
            Glyph(glyph, x + 119, 99, 16, color);
            Label(x + 14, 118, 130, 32, preview ? "—" : $"{value:N0}", color, 21);
        }
        Metric(12, Tr("合计入账"), total, Income, TransitGlyph.Price);
        Metric(167, Tr("运输净额"), fares, Blue, TransitGlyph.Build);
        Metric(322, Tr("地产净租"), rent, Rent, TransitGlyph.Develop);
        Metric(477, Tr("送达人数"), trips, Riders, TransitGlyph.Population);
        Box(12, 164, 614, 234, Panel);
        if (preview)
        {
            Label(34, 222, 570, 36, Tr("还没有日报，右侧是今晚的预计收支"), White, 20);
            Label(34, 264, 570, 64, Tr("持有航线或地产后，入睡时自动生成首份日报。\n旧档保留累计收益，从下次结算开始绘制曲线。"), Dim);
            DrawReportDetails(DailyReport.Capture(day, traffic), -1);
        }
        else
        {
            float X(int i) => count == 1 ? 334 : 72 + 526f * (i - first) / (count - 1);
            float Y(int v) => 346 - 154f * (v - low) / (high - low);
            void Axis(int v)
            {
                Box(62, Y(v), 552, 1, Planned);
                Label(16, (int)Y(v) - 12, 42, 24, v.ToString(), Dim, 14, TextAlignmentOptions.MidlineRight);
            }
            Axis(high);
            Axis(low);
            if (low < 0 && high > 0) Box(62, Y(0), 552, 1, Dim);
            void Curve(Func<DailyReport, int> metric, int color, int size)
            {
                for (int i = first; i < days.Count; i++)
                {
                    float x = X(i), y = Y(metric(days[i]));
                    if (i > first)
                    {
                        float dx = x - X(i - 1), dy = y - Y(metric(days[i - 1]));
                        float length = Mathf.Sqrt(dx * dx + dy * dy);
                        var segment = Box(x - (length + dx) / 2, y - (dy + size) / 2, length, size, color);
                        segment.rectTransform.localRotation = Quaternion.Euler(0, 0, -Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
                    }
                    int width = size + 2;
                    Box(x - width / 2f, y - width / 2f, width, width, color);
                }
            }
            Curve(d => d.Paid, Income, 5);
            Curve(d => d.Net, Blue, 3);
            Curve(d => d.Rent, Rent, 2);
            for (int i = first; i < days.Count; i++)
            {
                int offset = days.Count - 1 - i;
                float width = count <= 1 ? 40 : Math.Min(70, 526f / (count - 1));
                var hit = Box(X(i) - width / 2, 174, width, 182, Ink);
                hit.color = Color.clear;
                hit.raycastTarget = true;
                hit.gameObject.AddComponent<Button>().onClick.AddListener(() => SelectOffset(offset));
            }
            Label(28, 362, 574, 30, Fmt($"第 {days[first].Day} 天 至 第 {days[days.Count - 1].Day} 天     /     {count} 期     日均入账 {total / (float)count:F1}     点曲线查看当期"), Dim, 15);
            refreshSelection = CaptureRegion(() =>
            {
                int selected = days.Count - 1 - reportOffset;
                var d = days[selected];
                float x = X(selected);
                Box(x - 1, 177, 2, 181, Dim);
                Box(x - 6.5f, Y(d.Paid) - 6.5f, 13, 13, Income);
                Box(x - 5.5f, Y(d.Net) - 5.5f, 11, 11, Blue);
                Box(x - 5, Y(d.Rent) - 5, 10, 10, Rent);
                if (selected > first) Button(14, 406, 98, 32, Tr("上一期"), () => SelectOffset(reportOffset + 1));
                if (reportOffset > 0) Button(120, 406, 98, 32, Tr("下一期"), () => SelectOffset(reportOffset - 1));
                DrawReportDetails(d, selected);
                var milestone = ReportHighlight(ledger, selected);
                if (milestone.title != null)
                {
                    int width = milestone.art >= TransitArt.ShipStart ? 72 : 36;
                    if (!Picture(milestone.art, 225, 401, 36))
                        Glyph(TransitGlyph.Spark, 230, 408, 24, Gold);
                    Label(230 + width, 402, 235 - width, 36, milestone.title, Gold, 14);
                }
            });
        }
        Button(468, 406, 158, 32, Tr("查看航线盈利榜"), () =>
        {
            page = Page.Assets;
            assetPage = 0;
            route = -1;
            ranking = preview ? Ranking.Forecast : Ranking.Week;
            Draw();
        }, Tile, Teal);
    }

    // Recover lifetime milestones from the cumulative totals, including days
    // that have rolled out of the 28-report window. Passenger peaks are local.
    internal static (int art, string title) ReportHighlight(Ledger company, int selected)
    {
        var days = company.History.Days;
        var today = days[selected];
        long runs = 0, rent = company.Land.TotalRent;
        foreach (var line in company.Lines) runs += line.Count;
        for (int i = selected; i < days.Count; i++)
        {
            rent -= days[i].Rent;
            foreach (var flow in days[i].Lines) if (flow != null) runs--;
        }
        if (runs == 0 && today.Expenses > 0)
            return (TransitArt.ShipStart, Fmt($"首航送达 {today.Trips:N0} 人"));
        if (rent == 0 && today.Rent > 0)
            return (TransitArt.Building(Use.Housing), Fmt($"首笔净租  +{today.Rent:N0} 点"));
        if (selected > 0)
        {
            int peak = 0;
            for (int i = 0; i < selected; i++) peak = Math.Max(peak, days[i].Trips);
            if (today.Trips > peak)
                return (TransitArt.Station(2, 5), Fmt($"近 {selected + 1} 期新高  +{today.Trips - peak:N0} 人"));
        }
        return default;
    }

    private void DrawReportDetails(DailyReport report, int selected)
    {
        bool preview = selected < 0;
        Label(654, 60, 280, 30, Fmt($"第 {report.Day} 天    /    ") + (preview ? Tr("今晚预计收支") : Tr("经营日报")), White, 20);
        string state = report.Shortfall > 0 ? Fmt($"停班保护    尚差 {report.Shortfall} 点") :
            report.Expenses == 0 ? Tr("当日无班次") : report.Net < 0 ? Tr("地产补贴运输") : Tr("正常运营");
        Label(654, 92, 280, 26, state, report.Shortfall > 0 ? Coral : Dim);
        void Row(int y, string name, string amount, int color = White)
        {
            Label(654, y, 126, 28, name, y == 291 ? White : Dim, 15);
            Label(782, y, 150, 28, amount, color, 17, TextAlignmentOptions.MidlineRight);
        }
        Row(118, Tr("票款"), Signed(report.Revenue), Revenue);
        Row(142, Tr("航道与接驳"), Signed(-report.Expenses), Cost);
        Row(166, Tr("船队维护"), Signed(-report.FleetCost), Cost);
        Glyph(TransitGlyph.Purchase, 733, 172, 16, Dim);
        Row(190, Tr("站内商业"), Signed(report.Retail), Revenue);
        Row(214, Tr("设施维护"), Signed(-report.Maintenance), Cost);
        Row(238, Tr("运输净额"), Signed(report.Net), Blue);
        Row(262, Tr("地产净租"), Signed(report.Rent), Rent);
        Box(654, 290, 280, 1, Planned);
        Row(291, preview ? Tr("预计入账") : Tr("实际入账"), Signed(report.Paid), Income);
        Row(318, Tr("送达"), Fmt($"{report.Trips:N0} 人"), Riders);
        Row(344, Tr("换乘 / 直通段"), $"{report.Transfers:N0} / {report.Through:N0}");
        Row(370, Tr("未运"), Fmt($"{report.Missed:N0} 人"), report.Missed > 0 ? Coral : White);
        if (selected > 0) Row(402, Tr("较上期入账"), Signed(report.Paid - ledger.History.Days[selected - 1].Paid), Income);
    }
}
