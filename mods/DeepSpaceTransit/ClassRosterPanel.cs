using System;
using TMPro;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private const int ServiceRows = 8;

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
        Label(16, 93, 267, 32, "停站表", White, 19);
        Label(222, 93, 402, 32, "点急行、特急下的按钮切换停靠或通过", Dim, 15, TextAlignmentOptions.MidlineRight);
        Label(28, 128, 177, 25, "沿线车站", Dim, 14);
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
                if (fixedStop) Label(x, y, 130, 29, end ? "必停" : "停靠", color, 14, TextAlignmentOptions.Midline);
                else Button(x, y + 1, 130, 27, calls ? "停靠" : "通过", () =>
                {
                    if (!stops.ToggleCall(index, kind)) { Draw(notice: "环线的急行和特急各需保留一个中途停靠站。"); return; }
                    RefreshServices();
                }, calls ? Teal : Tile, color, 15);
                Glyph(calls ? TransitGlyph.Call : TransitGlyph.Pass, x + 15, y + 7, 15, color);
            }
        }
        Label(16, 408, 468, 30, "普通班次每站停靠，区间船在自己的起终点必停。", Dim, 14);
        Pager(499, 410, servicePage, (length + ServiceRows - 1) / ServiceRows, p => { servicePage = p; Draw(); });

        Label(654, 56, 280, 32, "安排快慢车", White, 20);
        Label(654, 94, 54, 26, "船数", Dim, 14);
        for (int group = 0; group < 2; group++)
        {
            int x = 707 + group * 116, column = group;
            Label(x, 94, 110, 26, group == 0 ? "全程" : "区间", group == 0 ? Blue : Teal, 15, TextAlignmentOptions.Midline);
            for (int k = 0; k < 3; k++)
            {
                int y = 126 + k * 40, kind = k;
                if (group == 0) Label(654, y, 53, 32, Fleet.Classes[k], White, 16);
                Label(x + 28, y, 54, 32, services.Count(group, k).ToString(), White, 16, TextAlignmentOptions.Midline);
                if (k == 0) continue;
                void Step(int left, int delta, string title)
                {
                    if (services.CanMove(column, kind, delta))
                        Button(left, y, 30, 32, title, () => { services.Move(column, kind, delta); RefreshServices(); },
                            delta > 0 ? 0x27645F : Tile, delta > 0 ? Teal : White, 17);
                    else Label(left, y, 30, 32, title, Planned, 17, TextAlignmentOptions.Midline);
                }
                Step(x, -1, "−");
                Step(x + 80, 1, "+");
            }
        }
        Label(654, 244, 282, 46, "＋ 从普通班次调入，− 调回普通。\n优先调整新船，往返区间不变。", Dim, 14);
        void Metric(int y, string title, int before, int after)
        {
            Label(654, y, 95, 32, title, Dim, 14);
            Label(745, y, 189, 32, lineOrder == null ? $"{before:N0}" : $"{before:N0} → {after:N0}",
                after < before ? Coral : Teal, 16, TextAlignmentOptions.MidlineRight);
        }
        Metric(305, "全网送达", traffic.Dispatch ? traffic.Trips : 0, plan.Dispatch ? plan.Trips : 0);
        Metric(340, "今晚入账", traffic.Payout, plan.Payout);
        DispatchConfirm(lineOrder);
        string warning = notice.Length > 0 ? notice : DispatchWarning(line, plan);
        Label(16, 447, 925, 32, warning.Length > 0 ? warning :
            line.Paused ? "线路已暂停，恢复运营后按新班次发船。" :
            !ledger.Fleet.Ships.Exists(v => v.Line == line.Id) ? "本线尚未配船。可先设置停站，再到「配备飞船」派船。" :
            "如需指定某艘飞船，请到「本线飞船」选择船号。", warning.Length > 0 ? Gold : Dim, 15);
    }
}
