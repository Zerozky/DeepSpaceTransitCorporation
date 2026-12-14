using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceTransit;

// The game owns window focus, dragging, Escape and lifetime. The schematic uses
// local coordinates so the edges, buttons and captions scale as one unit.
public sealed class TransitPanel : MonoBehaviour
{
    private const string Id = Ledger.ModId + ".office";
    private const int Width = 960, Height = 484;
    private const int Ink = 0x0C1926, Panel = 0x132839, Tile = 0x213E50, Grid = 0x183140;
    private const int White = 0xECF6F1, Dim = 0xADC6CE, Teal = 0x54E0BD, Gold = 0xFFD078;
    private const int Planned = 0x547182, Blue = 0x7ED0FF;
    private CustomUIWindow window;
    private RectTransform board;
    private TMP_FontAsset font;
    private TMP_Text cash;
    private ModLog log;
    private Ledger ledger;
    private int station, route = -1, balance, day;
    private bool assets;

    internal void Bind(ModLog logger)
    {
        log = logger;
        Close();
        station = 0;
        route = -1;
        assets = false;
    }

    internal void Close()
    {
        if (window != null) window.Close();
        window = null;
    }

    private void Update()
    {
        if (!PlayerStore.HasInstance) return;
        if (Input.GetKeyDown(KeyCode.Home))
        {
            if (window != null) Close();
            else
            {
                try { Open(); }
                catch (Exception ex) { Close(); log.Error(ex); }
            }
        }
        if (window != null && cash != null && balance != PlayerStore.Instance.GetCash())
        {
            balance = PlayerStore.Instance.GetCash();
            cash.text = BalanceText();
        }
    }

    private string BalanceText() => $"当铺余额   {balance:N0}  信用点";

    private void Open()
    {
        var ui = CustomUIManager.Window(Id, "深空运输公司    /    航务中心", CustomUIManager.LAYER_PAPER)
            .SetSize(Width + 24, Height + 54).Center().SetDraggable(true).SetCloseOnEscape(true)
            .OnClose(() => window = null)
            .AddLabel("星图");
        window = ui.Handle;
        font = ui.Last.Rect.GetComponentInChildren<TMP_Text>(true).font;
        ui.Last.SetVisible(false);
        var area = ((RectTransform)window.Rect.parent).rect;
        float scale = Mathf.Min(1f, Mathf.Min((area.width - 16) / (Width + 24), (area.height - 16) / (Height + 54)));
        if (scale > 0) window.Rect.localScale = Vector3.one * scale;
        ui.Show();
        Draw();
    }

    private static Color Tint(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

    private RectTransform Place(string name, float x, float y, float w, float h)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(board, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x + w / 2, -y - h / 2);
        return rect;
    }

    private Image Box(float x, float y, float w, float h, int color)
    {
        Image image = Place("Block", x, y, w, h).gameObject.AddComponent<Image>();
        image.color = Tint(color);
        image.raycastTarget = false;
        return image;
    }

    private TMP_Text Label(int x, int y, int w, int h, string text, int color = White, int size = 16,
                           TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
    {
        var label = Place("Caption", x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
        label.raycastTarget = false;
        label.font = font;
        label.fontSize = size;
        label.alignment = align;
        label.color = Tint(color);
        label.richText = false;
        label.text = text;
        return label;
    }

    private void Button(int x, int y, int w, int h, string title, Action click, int bg = Tile, int fg = White, int size = 16)
    {
        var image = Box(x, y, w, h, bg);
        image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.highlightedColor = new Color(1.35f, 1.35f, 1.35f);
        colors.pressedColor = Color.gray;
        button.colors = colors;
        button.onClick.AddListener(() => click());
        Label(x, y, w, h, title, fg, size, TextAlignmentOptions.Midline);
    }

    private void SelectStation(int id)
    {
        station = id;
        route = -1;
        assets = false;
        Draw();
    }

    private void SelectRoute(int id)
    {
        route = id;
        Draw();
    }

    private void Act(Action action)
    {
        try { action(); }
        catch (Exception ex) { log.Warning(ex.Message); Draw(false, ex.Message); return; }
        Draw();
    }

    private void Draw(bool confirm = false, string notice = "")
    {
        if (board != null)
        {
            board.gameObject.SetActive(false);
            Destroy(board.gameObject);
        }
        board = new GameObject("Transit", typeof(RectTransform)).GetComponent<RectTransform>();
        board.SetParent(window.ContentRoot, false);
        board.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        board.sizeDelta = new Vector2(Width, Height);
        board.anchoredPosition = Vector2.zero;
        board.gameObject.AddComponent<Image>().color = Tint(Ink);
        day = StoreStation.GetDayCounter();
        balance = PlayerStore.Instance.GetCash();
        Box(0, 0, Width, 3, Teal);
        Label(16, 8, 150, 34, $"第 {day} 天", Blue, 18);
        cash = Label(156, 8, 270, 34, BalanceText(), White, 18);
        Button(908, 10, 42, 30, "关闭", Close, Tile, White, 14);
        try { ledger = Ledger.Load(day); }
        catch (Exception ex) { Label(24, 96, 900, 48, ex.Message, Gold); return; }

        int count = 0, active = 0, net = 0;
        long earnings = 0;
        for (int i = 0; i < ledger.Lines.Length; i++)
        {
            Service line = ledger.Lines[i];
            if (line.Built) count++;
            if (line.Running)
            {
                active++;
                if (line.Last < day) net += Network.Routes[i].Net;
            }
            earnings += line.Earnings;
        }
        Label(428, 8, 190, 34, $"今晚预计  +{net:N0}", Teal, 18);
        Button(660, 10, 116, 30, "航线星图", () => { assets = false; Draw(); }, assets ? Tile : Teal, assets ? White : Ink);
        Button(782, 10, 116, 30, "公司资产", () => { assets = true; Draw(); }, assets ? Teal : Tile, assets ? Ink : White);
        if (assets) DrawAssets(count, active, earnings);
        else DrawMap();
        Box(638, 50, 312, 390, Panel);
        if (route < 0) DrawStation(confirm);
        else DrawRoute(confirm);
        Box(10, 448, 940, 1, Tile);
        Label(16, 450, 928, 30, notice.Length > 0 ? notice :
            $"持有 {count} / {Network.Routes.Length}    运营 {active}    累计运营净额 +{earnings:N0}     |     入睡结算，随游戏保存。Home / Esc 关闭",
            notice.Length > 0 ? Gold : Dim, 15);
    }

    private int ColorOf(int id) => ledger.Lines[id].Running ? Teal : ledger.Lines[id].Built ? Gold : Planned;

    private void DrawMap()
    {
        const int top = 50;
        Box(10, top, 620, 390, 0x0B202F);
        for (int x = 32; x < 630; x += 40) Box(x, top, 1, 354, Grid);
        for (int y = 28; y < 354; y += 40) Box(10, top + y, 620, 1, Grid);
        for (int j = 0; j < 42; j++)
            Box(20 + j * 89 % 600, top + 12 + j * j * 11 % 328, 2, 2, j % 5 == 0 ? Dim : Planned);

        for (int i = 0; i < Network.Routes.Length; i++)
        {
            var edge = Network.Routes[i];
            var a = Network.Stations[edge.A];
            var b = Network.Stations[edge.B];
            int dx = b.X - a.X, dy = b.Y - a.Y;
            int x = (a.X + b.X) / 2, y = top + (a.Y + b.Y) / 2;
            float length = Mathf.Sqrt(dx * dx + dy * dy);
            int thickness = route == i ? 8 : ledger.Lines[i].Built ? 5 : 3;
            var track = Box(x - length / 2, y - thickness / 2f, length, thickness, route == i ? Blue : ColorOf(i));
            track.rectTransform.localRotation = Quaternion.Euler(0, 0, -Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
            int id = i;
            Button(x - 16, y - 12, 32, 24, $"{id + 1:00}", () => SelectRoute(id),
                   route == id ? Blue : ColorOf(id), route == id || ledger.Lines[id].Built ? Ink : White, 14);
        }
        for (int i = 0; i < Network.Stations.Length; i++)
        {
            int id = i;
            var s = Network.Stations[i];
            bool selected = route < 0 ? station == i : Network.Routes[route].Other(i) >= 0;
            int color = selected ? Blue : ledger.Levels[i] > 0 ? Teal : Planned;
            Box(s.X - 47, top + s.Y - 18, 94, 36, color);
            Button(s.X - 45, top + s.Y - 16, 90, 32, s.Short, () => SelectStation(id),
                   selected ? Blue : Panel, selected ? Ink : White);
            for (int k = 0; k < ledger.Levels[i]; k++)
                Box(s.X - 39 + k * 10, top + s.Y + 14, 7, 4, Teal);
        }
        Label(24, 406, 308, 28, "点站名查看详情，点编号管理航线", Dim, 15);
        Label(342, 406, 70, 28, "待建", Dim);
        Label(412, 406, 70, 28, "运营", Teal);
        Label(482, 406, 70, 28, "停运", Gold);
        Label(552, 406, 70, 28, "选中", Blue);
    }

    private void DrawAssets(int count, int active, long earnings)
    {
        Label(20, 53, 602, 32, $"线路资产     运营 {active}     停运 {count - active}     累计净额 +{earnings:N0}", Teal, 18);
        if (count == 0) Label(20, 170, 600, 60, "尚未持有航线。返回星图，点编号查看建设报价。", Dim);
        int index = 0;
        for (int i = 0; i < ledger.Lines.Length; i++)
        {
            var line = ledger.Lines[i];
            if (!line.Built) continue;
            int id = i;
            var edge = Network.Routes[i];
            string amount = line.Running ? $"+{edge.Net}/日" : "停运";
            Button(16 + index / 8 * 308, 92 + index % 8 * 43, 300, 36,
                   $"{id + 1:00}    {edge.Name}    {amount}", () => SelectRoute(id),
                   id == route ? Blue : Tile, id == route ? Ink : ColorOf(id));
            index++;
        }
    }

    private void DrawStation(bool confirm)
    {
        int id = station, level = ledger.Levels[id];
        var s = Network.Stations[id];
        Label(654, 60, 280, 32, s.Name, White, 21);
        Label(654, 94, 280, 26, $"{s.Industry}     繁荣 {s.Prosperity}     地价 {s.LandPrice}", Gold);
        Label(654, 122, 280, 26, $"人口 {s.Population:N0}     岗位 {s.Jobs:N0}", Dim);
        Box(654, 158, 280, 1, Planned);
        Label(654, 166, 280, 26, level == 0 ? "首条航线含简易航站楼" :
              $"航站 Lv.{level}      运营席位 {ledger.At(id, true)} / {Network.Capacity(level)}", Teal);
        if (ledger.CanUpgrade(id))
            Purchase(200, $"升级至 {Network.Capacity(level + 1)} 席", Network.UpgradeCost(level),
                     confirm, () => Ledger.Upgrade(id, level));
        else Label(654, 200, 280, 32, level == 0 ? "选择下方目的地查看报价" : "已能覆盖所有相邻航线", Dim, 15);
        Label(654, 240, 280, 24, "相邻航线    /    目的地", Blue, 15);
        int y = 268;
        for (int i = 0; i < Network.Routes.Length; i++)
        {
            int lineId = i;
            var link = Network.Routes[i];
            int other = link.Other(id);
            if (other < 0) continue;
            string info = ledger.Lines[i].Built ? ledger.Lines[i].Status : $"建设 {link.Cost}";
            Button(654, y, 280, 34, $"{i + 1:00}     {Network.Stations[other].Short}     {info}",
                   () => SelectRoute(lineId), Tile, ledger.Lines[i].Built ? ColorOf(i) : White);
            y += 40;
        }
    }

    private void DrawRoute(bool confirm)
    {
        int id = route;
        var edge = Network.Routes[id];
        var line = ledger.Lines[id];
        Label(654, 60, 280, 32, $"{id + 1:00}    {edge.Name}", White, 20);
        Label(654, 100, 280, 26, $"{line.Status}     每日净额  +{edge.Net}", line.Built ? ColorOf(id) : Blue, 18);
        Label(654, 132, 280, 26, $"票款 {edge.Fares}     成本 {edge.Expenses}     建设 {edge.Cost}", Dim);
        Box(654, 166, 280, 1, Planned);
        Label(654, 176, 280, 26, line.Built ? $"第 {line.Opened} 天开通    运营 {line.Count} 天" : "建设费包含两端所需的简易站");
        Label(654, 206, 280, 26, line.Built ? $"累计运营净额  +{line.Earnings:N0}" : $"预计回本  {(edge.Cost + edge.Net - 1) / edge.Net} 个运营日");
        Label(654, 236, 280, 26, line.Last == 0 ? "尚无结算记录" : $"最近结算    第 {line.Last} 天", Dim);
        int full = line.Running ? -1 : ledger.FullStation(edge);
        if (full >= 0)
        {
            Label(654, 273, 280, 30, "席位已满，升级或暂停其他航线", Gold);
            Button(654, 310, 280, 36, "查看" + Network.Stations[full].Name, () => SelectStation(full), Gold, Ink);
        }
        else
        {
            Label(654, 273, 280, 30, !line.Built ? "开通后立即运营，入睡时结算" :
                  line.Running ? "暂停释放席位，恢复免费" : "停运不收费，恢复后不补发", Dim);
            if (!line.Built) Purchase(310, "建设航线", edge.Cost, confirm, () => Ledger.Build(id));
            else Button(654, 310, 280, 36, line.Running ? "暂停运营" : "恢复运营",
                        () => Act(() => Ledger.SetRunning(id, !line.Running)), line.Running ? Gold : Teal, Ink);
        }
        Label(654, 358, 280, 26, "前往航站", Blue, 15);
        Button(654, 388, 136, 36, Network.Stations[edge.A].Short, () => SelectStation(edge.A));
        Button(798, 388, 136, 36, Network.Stations[edge.B].Short, () => SelectStation(edge.B));
    }

    private void Purchase(int y, string title, int cost, bool confirm, Action purchase)
    {
        if (!confirm)
            Button(654, y, 280, 34, $"{title}  /  {cost} 信用点", () => Draw(true), Teal, Ink);
        else
        {
            Button(654, y, 186, 34, $"确认扣除 {cost}", () => Act(purchase), Gold, Ink);
            Button(848, y, 86, 34, "取消", () => Draw());
        }
    }
}
