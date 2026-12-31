using System;
using TMPro;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private void DrawInvestment(int choice)
    {
        bool stop = route < 0;
        var options = view.Options(stop, stop ? station : route);
        Button(530, 54, 96, 30, Tr("返回"), () => Draw());
        if (options.Count == 0)
        {
            Label(18, 60, 490, 30, Tr("可用方案已变化，请返回查看。"), Gold);
            return;
        }
        var best = Investment.Recommend(options, traffic, balance);
        int index = choice < 0 ? Math.Max(0, options.IndexOf(best)) : Math.Min(choice, options.Count - 1);
        refreshBudget = () => Draw(index);
        string title = stop ? Network.Stations[station].Name : $"{route + 1:00}   {Network.Routes[route].Name}";
        Label(16, 52, 505, 32, title + Tr("    /    建设与收益预览"), White, 20);
        string subtitle;
        if (stop)
        {
            int level = ledger.Levels[station];
            subtitle = Fmt($"{Infrastructure.Terminals[level]}    设施 {Infrastructure.Used(ledger.Equipment[station])}/{Infrastructure.Slots(level)} 槽    站内吞吐 {traffic.Stops[station].Used}/{traffic.Stops[station].Capacity}");
        }
        else
        {
            var line = ledger.Lines[route];
            subtitle = !line.Built ? Tr("仅铺设航道，规划运营线路并配船后才有客流") :
                Fmt($"{Infrastructure.Tracks[line.Grade]}    自营 {traffic.Lines[route].Departures}/{Traffic.Slots(line.Grade)} 班") +
                (line.Remaining > 0 ? Fmt($"    扩建还需 {line.Remaining} 晚") : "") + (line.Running ? "" : Tr("    停运中，完工后仍需手动复航"));
        }
        Label(16, 84, 610, 25, subtitle, Dim, 15);

        void Cell(int x, int y, int width, string value, int color) =>
            Label(x, y, width, 27, value, color, 15, TextAlignmentOptions.MidlineRight);
        Label(24, 109, 175, 27, Tr("单选方案"), Dim, 15);
        Cell(197, 109, 68, Tr("投资"), Dim);
        Cell(270, 109, 80, Tr("送达"), Dim);
        Cell(355, 109, 80, Tr("日入账"), Dim);
        Cell(440, 109, 80, Tr("增收"), Dim);
        Cell(525, 109, 88, Tr("回本"), Dim);
        var rows = new Action[options.Count];
        Action details = null;
        void Select(int row)
        {
            if (index == row) return;
            int old = index;
            index = row;
            rows[old]();
            rows[index]();
            details();
        }
        for (int i = 0; i < options.Count; i++)
        {
            int row = i;
            rows[i] = CaptureRegion(() => DrawRow(row));
        }
        void DrawRow(int i)
        {
            int y = 137 + i * 30;
            var item = options[i];
            int gain = item.Result.Payout - traffic.Payout;
            int days = item.Payback(traffic);
            int color = i == index ? Ink : White;
            Button(12, y, 614, 27, "", () => Select(i), i == index ? Blue : Tile);
            if (item == best) Box(12, y, 5, 27, Gold);
            Label(24, y, 173, 27, item.Name, color, 15);
            Cell(197, y, 68, item.Cost.ToString(), i != index && item.Cost > balance ? Coral : color);
            Cell(270, y, 80, item.Result.Dispatch ? item.Result.Trips.ToString() : "0", color);
            Cell(355, y, 80, item.Result.Payout.ToString(), color);
            Cell(440, y, 80, Signed(gain), i == index || gain == 0 ? color : gain > 0 ? Teal : Coral);
            Cell(525, y, 88, days < 0 ? "—" : days == 0 ? Tr("即时") : days + Tr(" 天"), color);
        }

        details = CaptureRegion(() => DrawInvestmentDetails(options[index]));
        Box(10, 448, 940, 1, Tile);
        string advice = best == null ? Tr("预算内暂未找到提高当日入账的方案") :
            Fmt($"建议  {best.Name}    每日多收 {best.Result.Payout - traffic.Payout} 点");
        Label(16, 450, 928, 30, advice + Tr("     |     航段成本不含船队维护，回本不含后续租金变化。"), Gold, 15);
    }

    private void DrawInvestmentDetails(Investment pick)
    {
        void Cell(int x, int y, int width, string value, int color) =>
            Label(x, y, width, 27, value, color, 15, TextAlignmentOptions.MidlineRight);
        var plan = pick.Result;
        Label(654, 55, 278, 30, pick.Name, White, 19);
        Label(654, 83, 280, 34, pick.Detail, Gold, 13);
        Box(654, 118, 278, 1, Planned);
        void Compare(int y, string name, string before, string after, int color = White)
        {
            Label(654, y, 108, 27, name, color, 15);
            Cell(761, y, 78, before, Dim);
            Cell(845, y, 86, after, color);
        }
        Compare(122, Tr("全公司"), Tr("当前"), pick.Nights > 0 ? Tr("竣工后") : Tr("调整后"), Dim);
        Compare(151, Tr("每日送达"), traffic.Dispatch ? $"{traffic.Trips}" : "0", plan.Dispatch ? $"{plan.Trips}" : "0");
        Compare(180, Tr("运输净额"), Signed(traffic.Dispatch ? traffic.Net : 0), Signed(plan.Dispatch ? plan.Net : 0), Blue);
        Compare(209, Tr("含租入账"), Signed(traffic.Payout), Signed(plan.Payout), Teal);
        Compare(238, pick.Nights > 0 ? Tr("投用后次日租") : Tr("次日净租"), Signed(view.TomorrowRent), Signed(pick.TomorrowRent), Gold);
        Box(654, 270, 278, 1, Planned);
        string status = !plan.Dispatch && plan.Expenses > 0 ? Tr("亏损停班，仅收租金") :
            pick.Nights > 0 ? Fmt($"工期 {pick.Nights} 晚，期间按原航道运营") : Tr("即时生效");
        Label(654, 275, 282, 26, status, !plan.Dispatch ? Gold : Dim, 15);
        Label(654, 302, 282, 26, Fmt($"投资 {pick.Cost}    交易后余额 {balance - pick.Cost:N0}"), White, 15);
        int payback = pick.Payback(traffic);
        Label(654, 329, 282, 26, payback < 0 ? Tr("按当日收入差额无法回本") :
            payback == 0 ? Tr("无需投资，立即增收") : Fmt($"预计 {payback} 天回本（含工期）"), payback < 0 ? Gold : Teal, 15);
        if (pick.Cost > balance) Label(654, 375, 280, 40, Fmt($"还差 {pick.Cost - balance} 信用点"), Coral);
        else Button(654, 374, 278, 42, pick.Cost > 0 ? Fmt($"确认投资   {pick.Cost} 信用点") : Phrase(Tr("确认"), pick.Name),
            () => Act(() => Ledger.Invest(pick)), pick.Cost > 0 ? Gold : Teal, Ink);
    }
}
