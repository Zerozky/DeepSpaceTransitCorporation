using System;
using TMPro;
using UnityEngine;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    private int pathPage;
    private const int CallRows = 10;

    private void DrawEditor()
    {
        var editing = draft;
        bool showCalls = false, showPalette = false;
        string hint = "";
        int focusCall = -1;
        Action refresh = null, updateMap = null;
        updateMap = DrawPlanningMap(editing, Select);
        void Changed(string message)
        {
            hint = message;
            showCalls = showPalette = false;
            updateMap();
            refresh();
        }
        void Select(int id)
        {
            if (showPalette) return;
            if (!showCalls) { Changed(LinePlanning.Extend(editing, id)); return; }
            focusCall = Array.IndexOf(editing.Path, id);
            if (focusCall < 0) return;
            pathPage = focusCall / CallRows;
            refresh();
        }
        void Recolor(int color)
        {
            editing.Color = color;
            Changed("");
        }
        void Back() { showCalls = showPalette = false; refresh(); }

        refresh = CaptureRegion(() =>
        {
            if (showPalette) { DrawLinePalette(editing.Color, Recolor, Back); return; }
            if (showCalls) { DrawCalls(editing, focusCall, refresh, Back); return; }
            int length = editing.Path.Length;
            var works = new LineWorks(ledger, editing);
            LineField(652, 60, 188, editing.Name, 10, name => editing.Name = name);
            Button(847, 60, 88, 32, "放弃编辑", () => { draft = null; Draw(); }, Tile, Dim, 14);
            string title = length == 0 ? "在星图上点选起点" : length == 1 ?
                $"从{Network.Stations[editing.Path[0]].Short}出发 · 请选择下一站" :
                $"{Network.Stations[editing.Path[0]].Short} — {Network.Stations[editing.Path[length - 1]].Short}   /   {length} 站次" +
                (editing.Closed ? " · 环线" : "");
            Label(652, 96, 282, 28, title, White, 16);
            string recent = length < 2 ? "可跨站点选，自动补齐沿途站点" : "";
            for (int i = Math.Max(0, length - 4); length >= 2 && i < length; i++)
                recent += (recent.Length > 0 ? " → " : i > 0 ? "… " : "") + Network.Stations[editing.Path[i]].Short;
            Label(652, 124, 286, 27, hint.Length > 0 ? hint : recent, hint.Length > 0 ? Gold : Dim, 13);
            Button(652, 156, 95, 30, "撤回末站", () => { LinePlanning.Undo(editing); Changed(""); }, Tile, Gold, 14);
            Button(753, 156, 70, 30, "清空", () =>
            {
                editing.Path = Array.Empty<int>();
                editing.Limited = editing.Express = 0;
                Changed("");
            }, Tile, Dim, 14);
            Button(829, 156, 106, 30, "快慢停站", () =>
            {
                if (length < 2) { Changed("请先选好起点和终点"); return; }
                showCalls = true;
                focusCall = -1;
                pathPage = 0;
                refresh();
            }, Tile, Blue, 15);
            for (int i = 0; i < Fleet.Colors.Length; i++)
            {
                int choice = i;
                int x = 653 + i % 8 * 36, y = 198 + i / 8 * 31;
                if (editing.Color == choice) Box(x - 2, y - 2, 33, 28, White);
                Button(x, y, 29, 24, "", () => Recolor(choice), Fleet.Colors[i]);
            }
            if (editing.Color >= Fleet.Colors.Length) Box(903, 227, 33, 28, White);
            Button(905, 229, 29, 24, "", () => { showPalette = true; refresh(); }, Tile);
            for (int i = 0; i < 7; i++) Box(906 + 4 * i, 230, 4, 22, Hue(i, 7, .8f, 1));
            Button(652, 264, 138, 29, "船队接管", () => { editing.Replace = true; refresh(); },
                editing.Replace ? Teal : Tile, editing.Replace ? Ink : Dim, 14);
            Button(797, 264, 138, 29, "保留接驳", () => { editing.Replace = false; refresh(); },
                editing.Replace ? Tile : Teal, editing.Replace ? Dim : Ink, 14);
            Label(652, 301, 283, 23, $"新建 {works.NewTracks} 段   {works.TrackCost:N0} 点      扩站 {works.Expansions} 次   {works.StationCost:N0} 点", Dim, 14);
            Label(652, 326, 283, 23, works.Resumed > 0 ? $"将复开沿途已暂停的 {works.Resumed} 段航道" :
                editing.Id == 0 ? "开线后请采购或调配飞船" : "调整路径不会拆除原有航道", works.Resumed > 0 ? Gold : Blue, 14);
            string total = $"建设预算   {works.Cost:N0} 点";
            if (balance < works.Cost) total += $"    还差 {works.Cost - balance:N0}";
            Label(652, 353, 283, 30, total, balance < works.Cost ? Coral : Gold, 16);
            if (length < 2) Label(652, 390, 283, 35, "至少连接两个站点", Dim);
            else Button(652, 390, 283, 36, "检查线路与建设预算", () =>
            {
                editing.Name = editing.Name.Trim();
                if (editing.Name.Length == 0 || Array.Exists(editing.Name.ToCharArray(),
                    c => !char.IsLetterOrDigit(c) && c != ' ' && c != '-' && c != '·'))
                { Draw(notice: "请输入 1–10 字的线路名称，可用汉字、字母、数字、空格、短横线和间隔号。"); return; }
                PreviewFleet(() => Investment.OpenItinerary(ledger, day, editing));
            }, Teal, Ink);
        });
        refreshBudget = refresh;
    }

    private TMP_InputField LineField(int x, int y, int width, string value, int limit, Action<string> change)
    {
        var field = Box(x, y, width, 32, Tile);
        field.raycastTarget = true;
        var caption = (TextMeshProUGUI)Label(x + 8, y, width - 16, 32, "", White, 16);
        caption.rectTransform.SetParent(field.rectTransform, false);
        caption.rectTransform.anchoredPosition = new Vector2(width / 2f, -16);
        var input = field.gameObject.AddComponent<TMP_InputField>();
        input.targetGraphic = field;
        input.textViewport = field.rectTransform;
        input.textComponent = caption;
        input.characterLimit = limit;
        input.text = value;
        input.onValueChanged.AddListener(text => change(text));
        return input;
    }

    private static int Hue(int index, int count, float saturation, float brightness)
    {
        Color32 color = Color.HSVToRGB((float)index / count, saturation, brightness);
        return color.r << 16 | color.g << 8 | color.b;
    }

    private void DrawLinePalette(int color, Action<int> choose, Action back)
    {
        Label(652, 60, 200, 30, "自定义线路颜色", White, 18);
        Button(860, 60, 74, 30, "返回", back, Tile, Blue);
        Label(652, 98, 280, 24, "选取色块或输入六位十六进制色值", Dim, 14);
        int rgb = Fleet.Color(color);
        var swatch = Box(652, 318, 60, 32, rgb);
        Label(718, 318, 20, 32, "#", Dim);
        var hex = LineField(740, 318, 194, rgb.ToString("X6"), 6, value =>
        {
            rgb = value.Length == 6 && int.TryParse(value, System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture, out int parsed) ? parsed : -1;
            swatch.color = Tint(rgb < 0 ? Tile : rgb);
        });
        for (int row = 0; row < 7; row++)
            for (int column = 0; column < 12; column++)
            {
                int sample = row == 6 ? column * 255 / 11 * 0x010101 :
                    Hue(column, 12, Mathf.Min(1, .25f + .25f * row), Mathf.Min(1, 1.6f - .2f * row));
                Button(652 + column * 24, 133 + row * 25, 20, 21, "", () => hex.text = sample.ToString("X6"), sample);
            }
        var message = Label(652, 352, 280, 26, "", Coral, 14);
        Button(652, 388, 282, 36, "应用颜色", () =>
        {
            if (rgb < 0) { message.text = "请输入 6 位色值，如 57C8EF"; return; }
            choose(0x1000000 | rgb);
        }, Teal, Ink);
    }

    private void DrawCalls(Itinerary editing, int focus, Action refresh, Action back)
    {
        int n = editing.Path.Length;
        Label(652, 61, 188, 27, "快慢停站", White, 18);
        Button(860, 60, 74, 30, "返回", back, Tile, Blue);
        Label(652, 96, 280, 24, "点图选站 · 普通站站停，首末站必停", Dim, 14);
        Label(652, 122, 110, 26, "沿线站点", Dim, 14);
        Label(780, 122, 70, 26, "急行", Blue, 14, TextAlignmentOptions.Midline);
        Label(862, 122, 70, 26, "特急", Gold, 14, TextAlignmentOptions.Midline);
        for (int i = pathPage * CallRows; i < n && i < (pathPage + 1) * CallRows; i++)
        {
            int bit = 1 << i, y = 150 + i % CallRows * 24;
            Label(652, y, 126, 22, $"{i + 1:00}   {Network.Stations[editing.Path[i]].Short}", i == focus ? Gold : White, 14);
            for (int k = 1; k <= 2; k++)
            {
                int kind = k, x = k == 1 ? 780 : 862;
                bool calls = editing.Calls(i, k);
                if (i == 0 || i == n - 1) Label(x, y, 70, 22, "停", Dim, 14, TextAlignmentOptions.Midline);
                else
                {
                    Button(x, y, 70, 22, calls ? "停" : "过", () =>
                    {
                        if (kind == 1) editing.Express ^= bit;
                        else editing.Limited ^= bit;
                        refresh();
                    }, calls ? Teal : Tile, calls ? Ink : Dim, 14);
                }
                Glyph(calls ? TransitGlyph.Call : TransitGlyph.Pass, x + 7, y + 4, 14,
                    i == 0 || i == n - 1 ? Dim : calls ? Ink : Blue);
            }
        }
        Pager(734, 397, pathPage, (n + CallRows - 1) / CallRows, p => { pathPage = p; refresh(); });
    }

    private static int SegmentSeats(Traffic result)
    {
        if (!result.Dispatch) return 0;
        int seats = 0;
        foreach (var line in result.Lines) seats += line.Capacity;
        return seats;
    }

    private void DrawForecastTable(Investment plan, bool showShip = false)
    {
        var next = plan.Result;
        Label(16, 52, showShip ? 438 : 595, 38, plan.Name + "   /   全公司试算", White, 21);
        Label(16, 94, showShip ? 438 : 606, 30, plan.Detail, Blue, 14);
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
    }

    private void DrawFleetQuote(Investment plan)
    {
        DrawForecastTable(plan);
        var next = plan.Result;
        Label(654, 63, 278, 32, plan.Cost < 0 ? $"出售回收   +{-plan.Cost}" : $"本次投资   {plan.Cost}", Gold, 20);
        Label(654, 108, 278, 28, $"交易后余额  {(long)balance - plan.Cost:N0}");
        Label(654, 151, 278, 28, $"排班 {next.Runs.Count} 艘    日入账 {Signed(next.Payout)}", Teal);
        int days = plan.Payback(traffic);
        string outcome = plan.Cost <= 0 ? "一次性交易不计入每日盈亏" :
            days < 0 ? "以当前收益无法回本" : $"预计 {days} 天回本";
        Label(654, 190, 278, 30, outcome, White);
        bool reserve = draft != null && ledger.Fleet.Ships.Count == 0 && balance >= plan.Cost &&
            balance - plan.Cost < Fleet.Models[0].Price;
        Label(654, 235, 278, 64, reserve ? $"建成后不足 {Fleet.Models[0].Price} 点，暂时买不起首艘船。" : !next.Dispatch && next.Expenses > 0 ? $"停班保护，尚差 {-next.Net - next.Rent} 点。\n计划船队维护 {next.FleetCost} 点，未扣款。" :
            "", reserve || !next.Dispatch && next.Expenses > 0 ? Gold : Dim, 15);
        if (plan.Cost <= balance)
            Button(654, turns == null ? 316 : 367, 278, 42, "确认" + plan.Name, () => Act(() =>
            {
                Ledger.Invest(plan);
                AfterFleetOrder(plan);
            }), plan.Cost == 0 ? Teal : Gold, Ink);
        else Label(654, 316, 278, 42, $"还差 {plan.Cost - balance} 信用点", Coral);
        Button(654, turns == null ? 374 : 316, 278, 40, "返回修改", () => Draw());
        Label(16, 450, 920, 28, "座位按航段累加，送达按完整行程计。运输净额已扣维护，次日净租不计入静态回本期。", Dim, 15);
    }
}
