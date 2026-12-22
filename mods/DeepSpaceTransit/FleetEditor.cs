using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private int pathPage, startPage;
    private void DrawEditor()
    {
        var editing = draft;
        int length = editing.Path.Length;
        Label(16, 54, 220, 34, editing.Id == 0 ? "新建运营线路" : "编辑运营线路", White, 21);
        Button(512, 55, 112, 32, "放弃编辑", () => { draft = null; Draw(); });
        Label(16, 100, 604, 30, "沿途站点     /     点击下方相邻站延伸线路", Dim);
        if (length == 0) Label(18, 154, 604, 45, "请选择起点", Gold, 19);
        pathPage = Math.Min(pathPage, Math.Max(0, length - 1) / 10);
        Pager(500, 100, pathPage, (length + 9) / 10, p => { pathPage = p; Draw(); });
        for (int i = pathPage * 10; i < length && i < pathPage * 10 + 10; i++)
        {
            int index = i, x = 70 + i % 10 * 56;
            bool interior = i > 0 && i < length - 1;
            int color = Fleet.Colors[editing.Color];
            if (i % 10 > 0) Box(x - 31, 143, 56, 4, color);
            Box(x + 19, 139, 12, 12, color);
            Label(x, 154, 54, 28, Network.Stations[editing.Path[i]].Short, White, 14, TextAlignmentOptions.Midline);
            for (int k = 0; k < 3; k++)
            {
                int kind = k, y = 185 + 33 * k;
                bool calls = editing.Calls(i, k);
                if (!interior || k == 0)
                    Label(x, y, 52, 28, "停", Dim, 14, TextAlignmentOptions.Midline);
                else Button(x, y, 52, 28, calls ? "停" : "过", () =>
                {
                    if (kind == 1) editing.Express ^= 1 << index;
                    else editing.Limited ^= 1 << index;
                    Draw();
                }, calls ? color : Tile, calls ? Ink : Dim, 14);
            }
        }
        for (int i = 0; length > 0 && i < 3; i++) Label(18, 185 + 33 * i, 48, 28, Fleet.Classes[i], Blue, 15);
        int count = 0;
        int pages = (Array.FindAll(ledger.Levels, l => l > 0).Length + 9) / 10;
        startPage = Math.Min(startPage, Math.Max(0, pages - 1));
        if (length == 0) Pager(500, 397, startPage, pages, p => { startPage = p; Draw(); });
        for (int i = 0; !editing.Closed && length < Itinerary.MaxStops && i < Network.Stations.Length; i++)
        {
            int id = i;
            bool close = length >= 3 && editing.Path[0] == i;
            if (ledger.Levels[i] == 0 || (!close && Array.IndexOf(editing.Path, i) >= 0)) continue;
            if (length > 0)
            {
                bool adjacent = false;
                for (int j = 0; j < ledger.Lines.Length; j++)
                    if (ledger.Lines[j].Built && Network.Routes[j].Other(editing.Path[length - 1]) == id) adjacent = true;
                if (!adjacent) continue;
            }
            if (length == 0 && count / 10 != startPage) { count++; continue; }
            Button(14 + count % 5 * 122, 307 + count % 10 / 5 * 40, 115, 34, (close ? "闭环 · " : "") + Network.Stations[id].Short, () =>
            {
                Array.Resize(ref editing.Path, length + 1);
                editing.Path[length] = id;
                if (close)
                {
                    if (editing.Express == 0) editing.Express = 1 << (length / 2);
                    if (editing.Limited == 0) editing.Limited = 1 << (length / 2);
                }
                pathPage = length / 10;
                if (length > 1 && length % 2 == 0) editing.Express |= 1 << (length - 1);
                Draw();
            });
            count++;
        }
        if (editing.Closed) Label(18, 308, 602, 34, "已闭环。急行、特急各需至少一处中停，未设置时默认停对侧站。", Teal, 15);
        else if (count == 0) Label(18, 308, 602, 34, length == 0 ? "尚无航道，请先到星图建设。" : "此处暂无可继续连接的已建航道。", Dim, 15);
        if (length > 0) Button(14, 397, 138, 32, "撤回末站", () =>
        {
            Array.Resize(ref editing.Path, length - 1);
            pathPage = Math.Max(0, length - 2) / 10;
            int keep = length < 4 ? 0 : (1 << (length - 2)) - 2;
            editing.Express &= keep;
            editing.Limited &= keep;
            Draw();
        }, Tile, Gold);

        Label(654, 60, 278, 26, "线路名称    /    最多 10 字", Dim, 15);
        var fieldBox = Box(654, 94, 278, 37, Tile);
        fieldBox.raycastTarget = true;
        var caption = (TextMeshProUGUI)Label(664, 94, 258, 37, "", White, 17);
        caption.rectTransform.SetParent(fieldBox.rectTransform, false);
        caption.rectTransform.anchoredPosition = new Vector2(139, -18.5f);
        var input = fieldBox.gameObject.AddComponent<TMP_InputField>();
        input.targetGraphic = fieldBox;
        input.textViewport = fieldBox.rectTransform;
        input.textComponent = caption;
        input.characterLimit = 10;
        input.text = editing.Name;
        input.onValueChanged.AddListener(value => editing.Name = value);
        Label(654, 148, 278, 24, "线路颜色", Dim, 15);
        for (int i = 0; i < Fleet.Colors.Length; i++)
        {
            int color = i;
            Button(654 + i * 47, 178, 40, 30, i == editing.Color ? "选" : "",
                () => { editing.Color = color; Draw(); }, Fleet.Colors[i], Ink, 14);
        }
        Label(654, 226, 278, 25, "沿线自动接驳", Dim, 15);
        Button(654, 258, 135, 32, "保留接驳", () => { editing.Replace = false; Draw(); },
            editing.Replace ? Tile : Teal, editing.Replace ? White : Ink);
        Button(798, 258, 135, 32, "船队接管", () => { editing.Replace = true; Draw(); },
            editing.Replace ? Gold : Tile, editing.Replace ? Ink : White);
        Label(654, 300, 278, 63, editing.Replace ? "有配船时停开沿线接驳。\n跳站可能让小站失去服务。" : "自营班次独立于基础接驳。\n超出航道班次时按比例减载。", Dim, 15);
        if (length >= 2) Button(654, 381, 278, 38, "试算并检查线路", () =>
        {
            editing.Name = editing.Name.Trim();
            if (editing.Name.Length == 0 || Array.Exists(editing.Name.ToCharArray(),
                c => !char.IsLetterOrDigit(c) && c != ' ' && c != '-' && c != '·'))
            { Draw(notice: "请输入 1–10 字的线路名称，可用汉字、字母、数字、空格、短横线和间隔号。"); return; }
            PreviewFleet(() => Investment.Configure(ledger, day, editing));
        }, Teal, Ink);
        else Label(654, 381, 278, 38, "至少连接两个站点", Gold);
    }

    private static int SegmentSeats(Traffic result)
    {
        if (!result.Dispatch) return 0;
        int seats = 0;
        foreach (var line in result.Lines) seats += line.Capacity;
        return seats;
    }

    private void DrawFleetQuote(Investment plan)
    {
        var next = plan.Result;
        Label(16, 52, 595, 38, plan.Name + "   /   全公司试算", White, 21);
        Label(16, 94, 606, 30, plan.Detail, Blue);
        void Compare(int y, string label, int a, int b, int color = White)
        {
            Box(12, y, 614, 28, Panel);
            Label(26, y, 200, 28, label, color);
            Label(228, y, 110, 28, a.ToString(), Dim, 16, TextAlignmentOptions.MidlineRight);
            Label(352, y, 112, 28, b.ToString(), color, 16, TextAlignmentOptions.MidlineRight);
            Label(482, y, 120, 28, Signed(b - a), color, 16, TextAlignmentOptions.MidlineRight);
        }
        Label(26, 132, 188, 26, "每日指标", Dim);
        Label(228, 132, 110, 26, "当前", Dim, 16, TextAlignmentOptions.MidlineRight);
        Label(352, 132, 112, 26, "调整后", Dim, 16, TextAlignmentOptions.MidlineRight);
        Label(482, 132, 120, 26, "变化", Dim, 16, TextAlignmentOptions.MidlineRight);
        Compare(162, "全网航段座位", SegmentSeats(traffic), SegmentSeats(next), Blue);
        Compare(193, "送达人数", traffic.Dispatch ? traffic.Trips : 0, next.Dispatch ? next.Trips : 0);
        Compare(224, "换乘次数", traffic.Dispatch ? traffic.Transfers : 0, next.Dispatch ? next.Transfers : 0);
        Compare(255, "同船直通段数", traffic.Dispatch ? traffic.Through : 0, next.Dispatch ? next.Through : 0);
        Compare(286, "票款", traffic.Dispatch ? traffic.Revenue : 0, next.Dispatch ? next.Revenue : 0);
        Compare(317, "船队维护", traffic.ChargedFleetCost, next.ChargedFleetCost);
        Compare(348, "运输净额", traffic.Dispatch ? traffic.Net : 0, next.Dispatch ? next.Net : 0, Blue);
        Compare(379, "含租入账", traffic.Payout, next.Payout, Teal);
        Compare(410, "次日净租", view.TomorrowRent, plan.TomorrowRent, Gold);
        Label(654, 63, 278, 32, plan.Cost < 0 ? $"出售回收   +{-plan.Cost}" : $"本次投资   {plan.Cost}", Gold, 20);
        Label(654, 108, 278, 28, $"交易后余额  {(long)balance - plan.Cost:N0}");
        Label(654, 151, 278, 28, $"排班 {next.Runs.Count} 艘    日入账 {Signed(next.Payout)}", Teal);
        int days = plan.Payback(traffic);
        string outcome = plan.Cost <= 0 ? "一次性交易不计入每日盈亏" :
            days < 0 ? "以当前收益无法回本" : $"预计 {days} 天回本";
        Label(654, 190, 278, 30, outcome, White);
        Label(654, 235, 278, 64, !next.Dispatch && next.Expenses > 0 ? $"停班保护，尚差 {-next.Net - next.Rent} 点。\n计划船队维护 {next.FleetCost} 点，未扣款。" :
            "按今日条件估算，实际客流随\n票价、班次和周末变化。", Dim, 15);
        if (plan.Cost <= balance)
            Button(654, 316, 278, 42, "确认" + plan.Name, () => Act(() =>
            {
                Ledger.Invest(plan);
                if (plan.AssignedShipId != 0) fleetShip = plan.AssignedShipId;
                if (draft != null) fleetLine = draft.Id == 0 ? ledger.Fleet.NextLine : draft.Id;
                draft = null;
                if (fleetPage == FleetPage.Shop)
                {
                    fleetShip = ledger.Fleet.NextShip;
                    fleetPage = FleetPage.Ships;
                }
            }), plan.Cost == 0 ? Teal : Gold, Ink);
        else Label(654, 316, 278, 42, $"还差 {plan.Cost - balance} 信用点", Coral);
        Button(654, 374, 278, 40, "返回修改", () => Draw());
        Label(16, 450, 920, 28, "座位按航段累加，送达按完整行程计。运输净额已扣维护，次日净租不计入静态回本期。", Dim, 15);
    }
}
