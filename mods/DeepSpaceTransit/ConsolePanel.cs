using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceTransit;

// Small nine-slice masks share one texture. Borders stay the same width on
// small controls, wide actions and the full-height information panel.
internal enum Finish { Key, Surface, Tab, Badge, Crest }

internal static class ConsoleArt
{
    private static Sprite[] sprites;

    internal static Sprite Get(Finish finish)
    {
        if (sprites == null || sprites[0] == null) Build();
        return sprites[(int)finish];
    }

    private static void Build()
    {
        const int size = 40, pitch = 44, count = (int)Finish.Crest + 1;
        var pixels = new Color32[pitch * count * pitch];
        for (int i = 0; i < count; i++)
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
            pixels[(y + 2) * pitch * count + pitch * i + 2 + x] = Pixel((Finish)i, x, y);
        var texture = new Texture2D(pitch * count, pitch, TextureFormat.RGBA32, false)
        {
            name = "Transit console", hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        sprites = new Sprite[count];
        for (int i = 0; i < count; i++)
        {
            var rect = new Rect(i * pitch + 2, 2, size, size);
            sprites[i] = Sprite.Create(texture, rect, new Vector2(.5f, .5f), 100, 0,
                SpriteMeshType.FullRect, new Vector4(9, 9, 9, 9));
            sprites[i].hideFlags = HideFlags.HideAndDontSave;
        }
    }

    internal static Color32 Pixel(Finish finish, int x, int y)
    {
        if (finish == Finish.Crest)
        {
            // A ringed planet with a pair of lights on its orbital path.
            float u = x - 19.5f, v = y - 19.5f;
            float radius = u * u + v * v, along = u * .92f + v * .4f, across = v * .92f - u * .4f;
            float orbit = along * along / 402 + across * across / 29;
            if (orbit < 1 && orbit > .54f && (across < 0 || radius >= 150))
                return new Color32(255, 210, 119, 255);
            if (radius < 149 && !(orbit < 1.5f && orbit > .29f && across < 0))
                return v - u > 3 ? new Color32(159, 250, 255, 255) : new Color32(55, 198, 226, 255);
            if ((x - 34) * (x - 34) + (y - 34) * (y - 34) < 6 || (x == 5 && y == 27))
                return new Color32(255, 243, 204, 255);
            return default;
        }
        int dx = System.Math.Min(x, 39 - x), dy = System.Math.Min(y, 39 - y);
        int edge = System.Math.Min(dx, dy);
        int cut = finish == Finish.Badge ? 8 : finish == Finish.Surface ? 6 : 4;
        if (dx + dy < cut) return default;
        bool rim = edge == 0 || dx + dy == cut;
        if (finish == Finish.Badge)
            return rim || edge == 1 || dx + dy <= cut + 2
                ? new Color32(255, 255, 255, 255) : new Color32(25, 35, 56, 255);
        if (finish == Finish.Tab)
            return new Color32(255, 255, 255, (byte)(65 + (39 - y) * 4));
        byte shade = (byte)(rim ? y > 18 ? 255 : 146 : 182 + y * 60 / 39);
        return new Color32(shade, shade, shade, 255);
    }
}

public sealed partial class TransitPanel
{
    private static Image Skin(Image image, Finish finish)
    {
        image.sprite = ConsoleArt.Get(finish);
        image.type = Image.Type.Sliced;
        return image;
    }

    private Image Surface(int x, int y, int w, int h, int color = Panel) =>
        Skin(Box(x, y, w, h, color), Finish.Surface);

    // Only two-column pages use a fixed inspector. Full-width views own their backgrounds.
    private void DrawSidebar() => Surface(638, 50, 312, 390);

    private void DrawConsole(string forecast)
    {
        // Draw over the native window chrome. Keep its own title drag area,
        // close button and Escape handler as the only window controls.
        Box(-12, -44, Width + 24, 44, 0x29283B);
        Box(-12, 0, 12, Height + 10, Ink);
        Box(Width, 0, 12, Height + 10, Ink);
        Box(0, Height, Width, 10, Ink);
        Box(-11, -43, Width + 22, 1, 0x8D735A);
        Box(-11, -42, 1, Height + 51, 0x544D5E);
        Box(Width + 10, -42, 1, Height + 51, 0x544D5E);
        Box(-11, Height + 8, Width + 22, 1, 0x544D5E);
        Box(-10, -2, Width + 20, 2, 0x504656);
        // Brass strip and punched notches on the shop terminal.
        Box(7, -2, 185, 2, Gold);
        for (int i = 0; i < 4; i++) Box(196 + i * 7, -2, 4, 2, Gold);
        Box(6, -42, 38, 38, 0xFFFFFF).sprite = ConsoleArt.Get(Finish.Crest);
        Label(53, -43, Words.Chinese ? 155 : 334, 40, Tr("深空运输公司"), White, 22);
        if (Words.Chinese) Label(209, -42, 182, 39, "DEEP SPACE TRANSIT", Gold, 14);
        Box(395, -33, 1, 21, Planned);
        Label(413, -42, 133, 39, Fmt($"第 {day} 天   {((day - 1) % 7 >= 5 ? Tr("周末") : Tr("平日"))}"), White, 16);
        Box(538, -33, 1, 21, Planned);
        Glyph(TransitGlyph.Price, 553, -31, 17, Gold);
        cash = Label(578, -42, 186, 39, BalanceText(), Gold, 15);
        Box(767, -33, 1, 21, Planned);
        Label(782, -42, 146, 39, forecast, Income, 15);
        var close = Skin(Box(933, -36, 28, 28, 0x593141), Finish.Key);
        foreach (int angle in new[] { 45, -45 })
            Box(939, -23, 16, 2, 0xFFB3A7).rectTransform.localRotation = Quaternion.Euler(0, 0, angle);
        if (window.frame.closeButton != null) window.frame.closeButton.targetGraphic = close;

        void Tab(int index, TransitGlyph glyph, string title, Page target)
        {
            int x = 10 + index * 225;
            bool selected = page == target || target == Page.Data && InData;
            var tab = Skin(Box(x, 4, 220, 37, selected ? 0x664833 : 0x302D45), Finish.Tab);
            Link(tab, target == Page.Data && returnPage.HasValue ? ReturnToData : () => Navigate(target));
            if (target == Page.Fleet) TeachTarget(Lesson.Fleet, tab);
            if (target == Page.Map) TeachTarget(Lesson.Map, tab);
            Glyph(glyph, x + 56, 13, 19, selected ? Gold : Dim);
            Label(x + 85, 4, 130, 36, title, selected ? Gold : White, 17);
            Box(x + 2, 40, 216, selected ? 3 : 1, selected ? Gold : Tile);
        }
        Tab(0, TransitGlyph.Spark, Tr("指南与教程"), Page.Guide);
        Tab(1, TransitGlyph.Network, Tr("航线星图"), Page.Map);
        Tab(2, TransitGlyph.Services, Tr("船队调度"), Page.Fleet);
        Tab(3, TransitGlyph.Riders, Tr("数据中心"), Page.Data);
        Button(913, 5, 37, 36, "?", ShowHelp, Tile, Blue, 21);
        if (InData) DrawDataTabs();
        if (InData || page is Page.Map or Page.Guide) DrawSidebar();
    }

    private void ShowHelp()
    {
        string tips = page switch
        {
            Page.Guide => Tr("「查看首航方案」列出铺线、建站和第一艘船的费用。确认后才扣款。\n也可单独铺线，再到船队调度配船。请给当铺留进货款。\n入睡时结算，次日到数据中心查看收支。"),
            Page.Map => Tr("拖动空白处移动星图，滚轮缩放。点车站看设施与地产。\n点编号查看航段。灰色虚线待建，金色短线施工中。\n「来往」中金色表示到达，粉色表示出发。点站名可看两站间的路线。"),
            Page.Fleet => Tr("滚轮横移线路，点「调整停站」改线路，点「整线升级」看报价。\n「调整配船」优先派闲置船，缺船再买。新派的船默认跑普通全程。\n到「更多设置」安排快慢车、调整票价与停站，或设置区间往返。"),
            Page.Report or Page.Assets => Tr("入账为运输净额加地产净租。收支记录按已结算期数统计。\n航段盈利不含船队维护、站内收支和资产交易。\n亏损超过净租时停班，当天只入账净租。"),
            Page.Cities or Page.Land => Tr("点站名查看站区。城市可按人口、岗位、增量和繁荣排序。\n近七日只计已结算的记录。星系内部迁移不会增加总人口。\n持续到发、人口和繁荣增长能提高区位租金。"),
            _ => Tr("今日预测随调度变化。收支页可切换近 7 期与 28 期记录。\n客流只统计连通站点，换乘分段购票。每位未登船乘客只计一次。\n点拥堵位置查看详情，再到星图或船队处理。")
        };
        var parent = board;
        // Keep unfinished orders and the current map intact under the overlay.
        var shade = Box(0, 0, Width, Height, Ink);
        shade.color = new UnityEngine.Color(0, .04f, .1f, .83f);
        shade.raycastTarget = true;
        board = shade.rectTransform;
        Surface(143, 106, 674, 258);
        Label(174, 124, 600, 38, InData ? Tr("数据中心  /  ") + DataTitle(page) : Tr("操作说明"), Teal, 21);
        Label(174, 166, 612, 118, tips, White, 16);
        Button(353, 301, 254, 39, Tr("返回"), () => Destroy(shade.gameObject), Teal, Ink);
        board = parent;
    }
}
