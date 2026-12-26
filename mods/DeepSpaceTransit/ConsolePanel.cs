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

    private void DrawConsole(string forecast)
    {
        // Draw over the native window chrome. Keep its own title drag area,
        // close button and Escape handler as the only window controls.
        Box(-12, -44, Width + 24, 44, 0x10263F);
        Box(-12, 0, 12, Height + 10, Ink);
        Box(Width, 0, 12, Height + 10, Ink);
        Box(0, Height, Width, 10, Ink);
        Box(-11, -43, Width + 22, 1, 0x4D8AAA);
        Box(-11, -42, 1, Height + 51, 0x325371);
        Box(Width + 10, -42, 1, Height + 51, 0x325371);
        Box(-11, Height + 8, Width + 22, 1, 0x325371);
        Box(-10, -2, Width + 20, 2, 0x244767);
        Box(6, -42, 38, 38, 0xFFFFFF).sprite = ConsoleArt.Get(Finish.Crest);
        Label(53, -43, 155, 40, "深空运输公司", White, 22);
        Label(209, -42, 182, 39, "DEEP SPACE TRANSIT", Blue, 14);
        Box(395, -33, 1, 21, Planned);
        Label(413, -42, 133, 39, $"第 {day} 天   {((day - 1) % 7 >= 5 ? "周末" : "平日")}", White, 16);
        Box(538, -33, 1, 21, Planned);
        Glyph(TransitGlyph.Price, 553, -31, 17, Gold);
        cash = Label(578, -42, 186, 39, BalanceText(), Gold, 15);
        Box(767, -33, 1, 21, Planned);
        Label(782, -42, 146, 39, forecast, traffic.Net < 0 ? Gold : Teal, 15);
        var close = Skin(Box(933, -36, 28, 28, 0x593141), Finish.Key);
        foreach (int angle in new[] { 45, -45 })
            Box(939, -23, 16, 2, 0xFFB3A7).rectTransform.localRotation = Quaternion.Euler(0, 0, angle);
        if (window.frame.closeButton != null) window.frame.closeButton.targetGraphic = close;

        void Tab(int index, TransitGlyph glyph, string title, Page target)
        {
            int x = 10 + index * 118;
            bool selected = page == target;
            int accent = target == Page.Guide ? Gold : Teal;
            var tab = Skin(Box(x, 4, 114, 37, selected ? 0x21566D : 0x162E47), Finish.Tab);
            Link(tab, () => Navigate(target));
            Glyph(glyph, x + 12, 14, 17, selected || target == Page.Guide ? accent : Blue);
            Label(x + 37, 4, 76, 36, title, selected ? White : 0xC7DBF0, 16);
            Box(x + 2, 40, 110, selected ? 3 : 1, selected ? accent : 0x25405D);
        }
        Tab(0, TransitGlyph.Network, "航线星图", Page.Map);
        Tab(1, TransitGlyph.Riders, "客流预测", Page.Flow);
        Tab(2, TransitGlyph.Land, "区域地产", Page.Land);
        Tab(3, TransitGlyph.Price, "公司资产", Page.Assets);
        Tab(4, TransitGlyph.Population, "经营日报", Page.Report);
        Tab(5, TransitGlyph.Services, "船队调度", Page.Fleet);
        Tab(6, TransitGlyph.Hub, "星系发展", Page.Cities);
        Tab(7, TransitGlyph.Spark, "经营指南", Page.Guide);
        Surface(638, 50, 312, 390);
        Box(10, 448, 940, 1, 0x2D5271);
        Box(10, 449, 940, 33, 0x0D2035);
    }
}
