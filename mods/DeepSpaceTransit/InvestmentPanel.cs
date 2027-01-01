using System;
using System.Collections.Generic;
using TMPro;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private void DrawInvestment(int choice)
    {
        bool stop = route < 0;
        var options = view.Options(stop, stop ? station : route);
        var back = Button(530, 54, 96, 30, Tr("返回"), () => Draw());
        TeachTarget(stop ? Lesson.BackFromStation : Lesson.BackFromTrack, back.background);
        if (options.Count == 0)
        {
            Label(18, 60, 490, 30, Tr("可用方案已变化，请返回查看。"), Gold);
            return;
        }
        if (stop) DrawStationProjects(options, choice);
        else
        {
            // One track has exactly one possible next grade or construction order.
            refreshBudget = () => Draw(0);
            DrawTrackProject(options[0]);
            DrawInvestmentDetails(options[0]);
        }
    }

    private void DrawTrackProject(Investment pick)
    {
        var edge = Network.Routes[route];
        var line = ledger.Lines[route];
        int target = line.Built ? line.Grade + 1 : 1;
        Label(16, 52, 505, 32, $"{route + 1:00}    {edge.Name}" + Tr("    /    建设与收益预览"), White, 20);
        Surface(10, 94, 618, 346, Grid);
        Box(12, 96, 614, 176, Blue).sprite = Sky();
        Glow(318, 211, 516, 116, 0x246484);
        RouteScene(edge.A, edge.B, 45, 113, 548, 143, Teal, grade: target);
        string grade = (line.Built ? Infrastructure.Tracks[line.Grade] : line.Status) + "  →  " + Infrastructure.Tracks[target];
        Label(30, 280, 294, 32, grade, Teal, 19);
        Label(328, 280, 274, 32, Fmt($"每段自营上限   {Traffic.FleetSeats(target):N0} 座"), Seats, 16, TextAlignmentOptions.MidlineRight);
        if (line.Built)
        {
            Label(30, 315, 572, 28, Tr("当前") + "    " + Fmt($"自营 {traffic.Lines[route].Departures}/{Traffic.Slots(line.Grade)} 班   上限 {Traffic.FleetSeats(line.Grade):N0} 座"), Dim);
            var upgrade = Label(30, 347, 572, 38, Tr("竣工后") + "    " + pick.Detail, White, 16);
            var duration = Label(30, 392, 572, 32, line.Running ? Fmt($"工期 {pick.Nights} 晚，期间按原航道运营") :
                Fmt($"预计 {pick.Nights} 晚完工") + Tr("    停运中，完工后仍需手动复航"), Gold, 15);
            TeachNote(Lesson.BackFromTrack, upgrade, duration);
        }
        else
        {
            Label(30, 320, 572, 34, pick.Detail, White, 17);
            Label(30, 360, 572, 58, Tr("仅铺设航道，规划运营线路并配船后才有客流"), Gold, 17);
        }
        Label(16, 450, 928, 30, Tr("     |     航段成本不含船队维护，回本不含后续租金变化。").TrimStart(' ', '|'), Dim, 15);
    }

    internal static int NextSlotLevel(int level)
    {
        for (int next = level + 1; next < Infrastructure.Terminals.Length; next++)
            if (Infrastructure.Slots(next) > Infrastructure.Slots(level)) return next;
        return 0;
    }

    private void DrawStationProjects(List<Investment> options, int choice)
    {
        var best = Investment.Recommend(options, traffic, balance);
        int index = choice < 0 ? options.IndexOf(best) : Math.Min(choice, options.Count - 1);
        // Never preselect a demolition, even at a completely built-out terminal.
        if (index < 0) index = options.FindIndex(o => !o.RemovingFacility);
        refreshBudget = () => Draw(index);
        int level = ledger.Levels[station], slots = Infrastructure.Slots(level), used = Infrastructure.Used(ledger.Equipment[station]);
        var industry = Specialty.At(station);
        var flow = traffic.Stops[station];
        Label(16, 49, 263, 36, Network.Stations[station].Name, White, 20);
        Label(281, 49, 236, 36, Fmt($"Lv.{level}     吞吐 {flow.Used:N0} / {flow.Capacity:N0}"), flow.Blocked > 0 ? Gold : Blue, 16);

        var rows = new Action[options.Count];
        Action details = null;
        void Select(int row)
        {
            if (index == row) return;
            int old = index;
            index = row;
            if (old >= 0) rows[old]();
            rows[index]();
            details();
        }

        // Full slots do not hide the catalog. Only actual quotes get a click
        // handler, a selectable index and a corresponding payment preview.
        void Project(Improvement item, int y, int height)
        {
            int row = options.FindIndex(o => o.StationFacility == item);
            if (row < 0) Render();
            else rows[row] = CaptureRegion(Render);

            void Render()
            {
                bool expansion = item == null, special = item?.Kind == Facility.Special;
                bool selected = row >= 0 && row == index;
                bool installed = row >= 0 && options[row].RemovingFacility;
                int accent = expansion || item.Kind == Facility.Gates ? Seats :
                    item.Kind == Facility.Shops ? Revenue : item.Kind == Facility.Feeder ? Rent : Riders;
                var face = Surface(10, y, 618, height, selected ? 0x3C3652 : row < 0 ? Grid : Panel);
                if (row >= 0) Link(face, () => Select(row));
                if (selected) Box(11, y + 3, 4, height - 6, accent);
                int price = row >= 0 ? options[row].Cost : item?.Price ?? 0;
                int priceColor = installed ? Teal : row < 0 ? Dim : price > balance ? Coral : Gold;
                int primary = row < 0 ? Dim : White;
                int emphasis = row < 0 ? Dim : accent;
                if (expansion || special)
                {
                    if (special) Picture(TransitArt.Wonders + industry.Index, 20, y + 2, 50);
                    else Glyph(TransitGlyph.Terminal, 27, y + 10, 34, Blue);
                    Label(76, y + 2, 130, 24, special ? Tr("专精升级") : Tr("车站升级"), special ? Gold : Seats, 15);
                    string title = special ? item.Name : row < 0 ? Infrastructure.Terminals[level] : options[row].Name;
                    Label(213, y + 2, 230, 24, title, primary, 17);
                    string effect = special ? item.Effect : row < 0 ? Tr("车站已达最高等级") : options[row].Detail;
                    Label(76, y + 26, 533, 25, effect, emphasis, 17);
                    if (special) Label(445, y + 2, 95, 24, Tr("日维护") + " " + item.Maintenance, Cost, 14, TextAlignmentOptions.MidlineRight);
                    if (expansion && row < 0) return;
                    Label(542, y + 2, 70, 24, installed ? Tr("已建设") : price + Tr(" 点"), priceColor, 16, TextAlignmentOptions.MidlineRight);
                    return;
                }
                var name = Label(24, y, 136, height, item.Name, primary, 16);
                var effectText = Label(166, y, 308, height, item.Effect, emphasis, 17);
                if (item.Kind == Facility.Bus) TeachNote(Lesson.BackFromStation, name, effectText);
                Label(476, y, 62, height, item.Maintenance.ToString(), row < 0 ? Dim : Cost, 15, TextAlignmentOptions.MidlineRight);
                Label(541, y, 71, height, installed ? Tr("已建设") : price.ToString(), priceColor, 16, TextAlignmentOptions.MidlineRight);
            }
        }
        int top = 90;
        if (industry != null)
        {
            Project(industry.Upgrade, top, 54);
            top += 60;
        }
        Project(null, top, 54);
        top += 56;
        Label(24, top, 136, 28, Fmt($"站内设施 {used}/{slots}"), used == slots ? Gold : White, 16);
        Label(166, top, 308, 28, Tr("建设效果"), White, 15);
        Label(476, top, 62, 28, Tr("日维护"), Cost, 14, TextAlignmentOptions.MidlineRight);
        Label(541, top, 71, 28, Tr("造价"), Gold, 14, TextAlignmentOptions.MidlineRight);
        top += 28;
        int stride = (444 - top) / Infrastructure.Facilities.Length;
        foreach (var item in Infrastructure.Facilities)
        {
            Project(item, top, stride - 3);
            top += stride;
        }
        details = CaptureRegion(() =>
        {
            if (index >= 0) { DrawInvestmentDetails(options[index]); return; }
            Label(654, 58, 278, 32, Infrastructure.Terminals[level], White, 19);
            StationScene(TransitArt.Station(station, traffic.Areas[station].Level), 794, 236, 276, 139);
            Label(654, 251, 280, 30, Fmt($"进站 {flow.Entries}    出站 {flow.Exits}    换乘 {flow.Transfers}"), Blue, 15);
            Label(654, 284, 280, 30, Fmt($"席位 {ledger.At(station, true)}/{Network.Capacity(level)}       流失 {flow.Blocked:N0} 人"), White);
            Label(654, 367, 280, 38, Tr("释放一槽，拆除不退款"), Coral);
        });
        Box(10, 448, 940, 1, Tile);
        string advice = best == null ? Tr("预算内暂无能增加今日入账的建设项目") :
            Fmt($"建议  {best.Name}    每日多收 {best.Result.Payout - traffic.Payout} 点");
        int next = NextSlotLevel(level);
        string hint = used < slots ? "" :
            next > 0 ? Fmt($"设施槽已满。升至 Lv.{next} 可增加一槽，也可点选已建设施拆除。") :
            Tr("设施槽已满。点选已建设施可查看拆除方案。");
        Label(16, 450, 375, 30, advice, Gold, 15);
        if (hint.Length > 0) Label(398, 450, 546, 30, hint, Gold, 15, TextAlignmentOptions.MidlineRight);
    }

    private void DrawInvestmentDetails(Investment pick)
    {
        var plan = pick.Result;
        bool removal = pick.RemovingFacility;
        Label(654, 55, 278, 30, pick.Name, removal ? Coral : White, 19);
        Reading(652, 90, 282, Tr("含租入账"), Income, plan.Payout, traffic.Payout);
        Label(657, 170, 102, 24, Tr("每日指标"), Dim, 14);
        Label(760, 170, 91, 24, pick.Nights > 0 ? Tr("竣工后") : Tr("调整后"), Dim, 14, TextAlignmentOptions.MidlineRight);
        Label(853, 170, 80, 24, Tr("变化"), Dim, 14, TextAlignmentOptions.MidlineRight);
        ChangeRow(195, Tr("可达需求"), traffic.Demand, plan.Demand, Riders);
        ChangeRow(222, Tr("每日送达"), Served(traffic), Served(plan), Riders);
        ChangeRow(249, Tr("运营支出"), Operating(traffic), Operating(plan), Cost);
        ChangeRow(276, pick.Nights > 0 ? Tr("投用后次日租") : Tr("次日净租"), view.TomorrowRent, pick.TomorrowRent, Rent);
        Box(654, 307, 278, 1, Tile);
        bool suspended = !plan.Dispatch && plan.Expenses > 0;
        int payback = pick.Payback(traffic);
        Label(654, 313, 282, 28, suspended ? Tr("亏损停班，仅收租金") : removal ? pick.Detail : payback < 0 ? Tr("按当日收入差额无法回本") :
            pick.Nights > 0 ? Fmt($"预计 {payback} 天回本（含工期）") : Fmt($"预计 {payback} 天回本"),
            suspended || removal ? Coral : payback < 0 ? Dim : Income, 15);
        long remaining = (long)balance - pick.Cost;
        if (remaining < 0)
        {
            Label(654, 346, 282, 26, Fmt($"本次投资   {pick.Cost}"), Gold, 15);
            Label(654, 378, 280, 42, Fmt($"还差 {-remaining:N0} 点"), Coral, 18);
            return;
        }
        Label(654, 346, 282, 26, Fmt($"交易后余额  {remaining:N0}"), Gold, 15);
        Button(654, 380, 278, 42, removal ? Phrase(Tr("确认"), pick.Name) : Fmt($"确认投资   {pick.Cost} 信用点"),
            () => Act(() => ApplyOrder(pick)), removal ? Coral : Gold, Ink);
    }
}
