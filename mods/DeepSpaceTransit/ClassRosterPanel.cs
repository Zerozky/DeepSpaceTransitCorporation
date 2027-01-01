using System;
using TMPro;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private const int ServiceRows = 6;

    private void StartServices(Itinerary line)
    {
        CloseAdjustment();
        desk = Desk.Classes;
        services = new ClassRoster(ledger, day, line.Id);
        servicePage = selectedLeg / ServiceRows;
        Draw();
    }

    private void RefreshServices()
    {
        // A failed edit must never leave a confirmation for the previous draft.
        lineOrder = null;
        try { lineOrder = services.Quote(); }
        catch (Exception ex) { Draw(notice: ex.Message); return; }
        Draw();
    }

    private void DrawServices(Itinerary line, Traffic plan, string notice)
    {
        var stops = services.Route;
        int length = stops.Path.Length;
        Label(16, 93, 267, 32, Tr("停站表"), White, 19);
        Label(222, 93, 402, 32, Tr("点急行、特急下的按钮切换停靠或通过"), Dim, 15, TextAlignmentOptions.MidlineRight);
        Label(28, 128, 177, 25, Tr("沿线车站"), Dim, 14);
        for (int k = 0; k < 3; k++)
            Label(213 + 138 * k, 128, 130, 25, Fleet.Classes[k], k == 0 ? Dim : k == 1 ? Blue : Gold, 15, TextAlignmentOptions.Midline);
        int start = servicePage * ServiceRows;
        for (int i = start; i < Math.Min(start + ServiceRows, length); i++)
        {
            int index = i, y = 156 + (i - start) * 31;
            bool end = i == 0 || i == length - 1;
            Box(12, y, 614, 29, i % 2 == 0 ? Panel : Grid);
            Box(12, y, 4, 29, Fleet.Color(line.Color));
            Label(28, y, 177, 29, $"{i + 1:00}    {AnalysisStation(stops.Path[i])}", end ? Gold : White, 15);
            for (int k = 0; k < 3; k++)
            {
                int kind = k, x = 213 + 138 * k;
                bool calls = stops.Calls(i, k);
                bool fixedStop = end || k == 0;
                int color = fixedStop ? Dim : calls ? Ink : Blue;
                if (fixedStop) Label(x, y, 130, 29, end ? Tr("必停") : Tr("停靠"), color, 14, TextAlignmentOptions.Midline);
                else
                {
                    var call = Button(x, y + 1, 130, 27, calls ? Tr("停靠") : Tr("通过"), () =>
                    {
                        if (!stops.ToggleCall(index, kind)) { Draw(notice: Tr("环线的急行和特急各需保留一个中途停靠站。")); return; }
                        RefreshServices();
                    }, calls ? Teal : Tile, color, 15);
                    if (index == 1 && kind == 1) TeachTarget(Lesson.SkipStop, call.background);
                }
                Glyph(calls ? TransitGlyph.Call : TransitGlyph.Pass, x + 15, y + 7, 15, color);
            }
        }
        Label(16, 341, 465, 26, Tr("本线票价 · 相对各班次标准票价"), Gold, 15);
        Pager(499, 341, servicePage, (length + ServiceRows - 1) / ServiceRows, p => { servicePage = p; Draw(); });

        for (int k = 0; k < 3; k++)
        {
            int kind = k, x = 12 + k * 207;
            int tier = services.Tier(k);
            void Price(int value) { services.SetPrice(kind, value); RefreshServices(); }
            Surface(x, 370, 201, 39, Grid);
            Label(x + 4, 373, 55, 31, Fleet.Classes[k], White, 14, TextAlignmentOptions.Midline);
            if (tier != 0) Button(x + 60, 374, 32, 31, "−", () => Price(tier < 0 ? 1 : tier - 1), Tile, Blue);
            string value = tier < 0 ? Tr("分段") : Infrastructure.Percent[tier] + "%";
            Button(x + 94, 374, 68, 31, value, () => Price(-1), Panel, tier == 2 ? White : Gold, 15);
            if (tier < 4) Button(x + 165, 374, 32, 31, "+", () => Price(tier < 0 ? 3 : tier + 1), Tile, Teal);
        }
        Label(16, 411, 609, 28, Tr("点百分比撤回调价。普通每站停，区间船起终点必停。"), Dim, 14);
        Label(654, 56, 280, 32, Tr("安排快慢车"), White, 20);
        Label(654, 94, 54, 26, Tr("船数"), Dim, 14);
        for (int group = 0; group < 2; group++)
        {
            int x = 707 + group * 116, column = group;
            Label(x, 94, 110, 26, group == 0 ? Tr("全程") : Tr("区间"), group == 0 ? Blue : Teal, 15, TextAlignmentOptions.Midline);
            for (int k = 0; k < 3; k++)
            {
                int y = 126 + k * 40, kind = k;
                if (group == 0) Label(654, y, 53, 32, Fleet.Classes[k], White, 16);
                Label(x + 28, y, 54, 32, services.Count(group, k).ToString(), White, 16, TextAlignmentOptions.Midline);
                if (k == 0) continue;
                void Step(int left, int delta, string title)
                {
                    if (services.CanMove(column, kind, delta))
                    {
                        var button = Button(left, y, 30, 32, title, () => { services.Move(column, kind, delta); RefreshServices(); },
                            delta > 0 ? 0x27645F : Tile, delta > 0 ? Teal : White, 17);
                        if (column == 0 && kind == 1 && delta == 1) TeachTarget(Lesson.Express, button.background);
                    }
                    else Label(left, y, 30, 32, title, Planned, 17, TextAlignmentOptions.Midline);
                }
                Step(x, -1, "−");
                Step(x + 80, 1, "+");
            }
        }
        bool preview = lineOrder != null;
        if (preview)
        {
            Label(657, 239, 102, 26, Tr("每日指标"), Dim, 13);
            Label(760, 239, 91, 26, Tr("调整后"), Dim, 13, TextAlignmentOptions.MidlineRight);
            Label(853, 239, 80, 26, Tr("变化"), Dim, 13, TextAlignmentOptions.MidlineRight);
            Box(654, 264, 278, 1, Tile);
        }
        else Label(654, 243, 282, 43, Tr("＋ 从普通班次调入，− 调回普通。\n优先调整新船，往返区间不变。"), Dim, 14);
        ChangeRow(preview ? 267 : 286, Tr("出行需求"), traffic.Demand, plan.Demand, Riders, preview);
        var trips = ChangeRow(preview ? 293 : 314, Tr("全网送达"), Served(traffic), Served(plan), Riders, preview);
        if (preview) ChangeRow(319, Tr("运营支出"), Operating(traffic), Operating(plan), Cost);
        var income = ChangeRow(345, Tr("今晚入账"), traffic.Payout, plan.Payout, Income, preview);
        TeachNote(Lesson.ConfirmClasses, trips.title, income.end);
        DispatchConfirm(lineOrder);
        string warning = notice.Length > 0 ? notice : DispatchWarning(line, plan);
        Label(16, 447, 925, 32, warning.Length > 0 ? warning :
            line.Paused ? Tr("线路已暂停，恢复运营后按新班次发船。") :
            !ledger.Fleet.Ships.Exists(v => v.Line == line.Id) ? Tr("本线尚未配船。可先设置停站，再到「配备飞船」派船。") :
            Tr("调价只影响本线。通勤和购物客对票价更敏感，涨价可能让乘客改道或放弃出行。"), warning.Length > 0 ? Gold : Dim, 15);
    }
}
