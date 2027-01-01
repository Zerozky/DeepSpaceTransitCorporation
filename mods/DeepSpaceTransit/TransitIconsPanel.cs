using UnityEngine;
using UnityEngine.UI;

namespace DeepSpaceTransit;

internal enum TransitGlyph
{
    Network, Population, Price, Riders, Congestion, Services, Commute,
    Home, Office, Mall, Hotel, Industry, Hub, Subcenter, Land, Shop, Fast, Arrow, Back,
    Wind, Village, Suburb, Pier, Market, Arcade, Terminal, Ring, Capital,
    Full, Short, Call, Pass, Transfer, Build, Purchase, Develop, Crane, Spark
}

// All symbols share one small atlas. Transparent windows and punched-out
// details keep the silhouettes legible over both light and dark tiles.
internal static class TransitIcons
{
    private const int Size = 16, Pitch = 18, Columns = 5;
    private static Sprite[] sprites;

    internal static Sprite Get(TransitGlyph glyph)
    {
        if (sprites == null || sprites[0] == null) CreateAtlas();
        return sprites[(int)glyph];
    }

    private static void CreateAtlas()
    {
        int count = (int)TransitGlyph.Spark + 1;
        int width = Pitch * Columns, height = Pitch * ((count + Columns - 1) / Columns);
        var pixels = new Color32[width * height];
        for (int i = 0; i < count; i++)
        {
            int x = i % Columns * Pitch + 1, y = i / Columns * Pitch + 1;
            Paint((TransitGlyph)i, (column, row, alpha) =>
                pixels[(y + Size - 1 - row) * width + x + column] = new Color32(255, 255, 255, alpha));
        }
        var image = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "Deep Space Transit icons",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
        image.SetPixels32(pixels);
        image.Apply(false, true);
        sprites = new Sprite[count];
        for (int i = 0; i < count; i++)
        {
            var rect = new Rect(i % Columns * Pitch + 1, i / Columns * Pitch + 1, Size, Size);
            var sprite = Sprite.Create(image, rect, new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
            sprite.name = ((TransitGlyph)i).ToString();
            sprite.hideFlags = HideFlags.HideAndDontSave;
            sprites[i] = sprite;
        }
    }

    internal static void Paint(TransitGlyph glyph, System.Action<int, int, byte> pixel)
    {
        void Box(int x, int y, int w, int h, byte alpha = 255)
        {
            for (int row = y; row < y + h; row++)
                for (int col = x; col < x + w; col++)
                    if ((uint)col < Size && (uint)row < Size) pixel(col, row, alpha);
        }
        void Line(int x, int y, int endX, int endY)
        {
            int steps = System.Math.Max(System.Math.Abs(endX - x), System.Math.Abs(endY - y));
            for (int i = 0; i <= steps; i++)
                Box(x + (endX - x) * i / steps, y + (endY - y) * i / steps, 2, 2);
        }
        void Diamond(int x, int y, int radius, byte alpha = 255)
        {
            for (int row = -radius; row <= radius; row++)
            {
                int span = radius - System.Math.Abs(row);
                Box(x - span, y + row, span * 2 + 1, 1, alpha);
            }
        }
        void RightArrow(int x, int y, int end)
        {
            Box(x, y, end - x, 2);
            Line(end - 4, y - 4, end, y);
            Line(end - 4, y + 4, end, y);
        }
        void Disc(int cx, int cy, int radius, byte alpha = 255)
        {
            for (int y = -radius; y <= radius; y++)
                for (int x = -radius; x <= radius; x++)
                    if (x * x + y * y <= radius * radius + 1)
                        Box(cx + x, cy + y, 1, 1, alpha);
        }
        if (glyph >= TransitGlyph.Wind && glyph <= TransitGlyph.Capital)
        {
            int slot = glyph - TransitGlyph.Wind, stage = slot % 3;
            Box(0, 13, 16, 1); Box(2, 14, 12, 1, 180);
            if (slot < 3)
            {
                void House(int x, int y)
                {
                    Box(x + 2, y, 1, 1); Box(x + 1, y + 1, 3, 1);
                    Box(x, y + 2, 5, 3); Box(x + 2, y + 3, 1, 2, 0);
                }
                if (stage == 2) { House(3, 2); House(8, 2); }
                if (stage > 0) { House(0, 7); House(11, 7); }
                House(5, 7);
            }
            else if (slot < 6)
            {
                Line(0, 6, 5, 11); Line(14, 6, 9, 11);
                Box(5, 8, 6, 4); Box(7, 10, 2, 2, 0);
                if (stage > 0)
                    for (int x = 2; x <= 10; x += 8)
                    { Box(x, 4, 4, 2); Box(x + 1, 6, 2, 2); }
                if (stage == 2) { Box(6, 1, 4, 6); Box(7, 3, 2, 2, 0); }
            }
            else
            {
                Box(3, 9, 10, 3); Box(5, 7, 6, 2); Box(7, 10, 2, 2, 0);
                if (stage == 2) { Box(3, 3, 2, 5); Box(11, 3, 2, 5); }
                if (stage > 0)
                {
                    int top = stage == 2 ? 0 : 3;
                    Box(7, top, 2, 7 - top); Box(6, top + 2, 4, 3);
                    Box(1, 6, 14, 1); Box(0, 7, 2, 2); Box(14, 7, 2, 2);
                    Box(1, 9, 14, 1);
                }
            }
            return;
        }
        switch (glyph)
        {
            case TransitGlyph.Full:
            case TransitGlyph.Short:
                bool full = glyph == TransitGlyph.Full;
                int end = full ? 2 : 5;
                Box(0, 8, 16, 1, 160); Box(end, 7, 16 - end * 2, 2);
                Disc(end, 8, 2); Disc(15 - end, 8, 2);
                if (!full) { Box(4, 4, 2, 4); Box(10, 9, 2, 4); }
                break;
            case TransitGlyph.Call:
            case TransitGlyph.Pass:
            case TransitGlyph.Transfer:
                if (glyph == TransitGlyph.Transfer) { Disc(7, 7, 7); Disc(7, 7, 5, 0); }
                Disc(7, 7, glyph == TransitGlyph.Transfer ? 3 : 5);
                if (glyph != TransitGlyph.Call) Disc(7, 7, glyph == TransitGlyph.Transfer ? 1 : 3, 0);
                break;
            case TransitGlyph.Build:
                Line(2, 12, 7, 7); Line(7, 7, 13, 7);
                Disc(2, 12, 2); Disc(13, 7, 2);
                Box(2, 1, 2, 6); Box(0, 3, 6, 2);
                break;
            case TransitGlyph.Purchase:
                Box(1, 6, 10, 6); Line(9, 6, 13, 10); Box(10, 10, 5, 2);
                Box(0, 13, 13, 1); Box(3, 8, 2, 2, 0); Box(7, 8, 2, 2, 0);
                Box(12, 0, 2, 6); Box(10, 2, 6, 2);
                break;
            case TransitGlyph.Develop:
                Box(1, 7, 5, 7); Box(7, 3, 5, 11); Box(0, 14, 15, 1);
                Box(3, 9, 1, 3, 0);
                for (int y = 5; y < 13; y += 3) Box(9, y, 2, 2, 0);
                Box(13, 0, 1, 5); Box(11, 2, 5, 1);
                break;
            case TransitGlyph.Crane:
                Box(3, 1, 2, 14); Box(0, 3, 15, 2); Box(12, 5, 1, 5);
                Box(9, 10, 6, 3); Box(1, 14, 6, 1);
                break;
            case TransitGlyph.Spark:
                Diamond(7, 8, 4); Box(7, 1, 1, 15); Box(0, 8, 15, 1);
                Diamond(13, 2, 1); Diamond(2, 13, 1);
                break;
            case TransitGlyph.Network:
                Line(3, 11, 7, 4); Line(7, 4, 12, 9); Line(3, 11, 12, 9);
                Box(1, 10, 4, 4); Box(6, 2, 4, 4); Box(11, 8, 4, 4);
                break;
            case TransitGlyph.Population:
                Box(1, 7, 4, 4, 170); Box(11, 7, 4, 4, 170);
                Box(1, 12, 4, 2, 170); Box(11, 12, 4, 2, 170);
                Box(6, 2, 4, 5); Box(5, 8, 6, 6);
                break;
            case TransitGlyph.Price:
                Box(4, 1, 8, 14); Box(2, 3, 12, 10);
                Box(6, 4, 4, 8, 0); Box(7, 3, 2, 10);
                break;
            case TransitGlyph.Riders:
                Box(1, 9, 3, 5, 170); Box(6, 5, 3, 9, 215); Box(11, 2, 3, 12);
                break;
            case TransitGlyph.Congestion:
                for (int y = 2; y < 15; y++) Box(7 - y / 2, y, y + 1, 1);
                Box(7, 6, 2, 4, 0); Box(7, 11, 2, 2, 0);
                break;
            case TransitGlyph.Services:
                Box(3, 2, 10, 11); Box(4, 1, 8, 2);
                Box(5, 4, 6, 4, 0); Box(5, 10, 2, 2, 0); Box(9, 10, 2, 2, 0);
                Box(4, 13, 2, 2); Box(10, 13, 2, 2);
                break;
            case TransitGlyph.Commute:
                RightArrow(2, 5, 12);
                Box(3, 11, 11, 2); Line(2, 11, 5, 8); Line(2, 11, 5, 14);
                break;
            case TransitGlyph.Home:
                Line(1, 7, 7, 2); Line(7, 2, 13, 7);
                Box(3, 7, 10, 7); Box(7, 9, 2, 5, 0);
                break;
            case TransitGlyph.Office:
                Box(4, 2, 8, 12); Box(6, 0, 4, 2);
                for (int y = 4; y < 13; y += 3)
                { Box(5, y, 2, 1, 0); Box(9, y, 2, 1, 0); }
                Box(2, 14, 12, 1, 170);
                break;
            case TransitGlyph.Mall:
            case TransitGlyph.Shop:
                Box(3, 6, 10, 8); Box(2, 3, 12, 3);
                if (glyph == TransitGlyph.Mall) Box(6, 1, 4, 3);
                Box(2, 7, 12, 1, 150); Box(5, 9, 2, 2, 0); Box(9, 9, 2, 5, 0);
                break;
            case TransitGlyph.Hotel:
                Box(2, 4, 3, 11); Box(2, 9, 12, 4); Box(12, 12, 2, 3);
                Box(5, 7, 3, 2, 170); Box(9, 6, 4, 3);
                break;
            case TransitGlyph.Industry:
                Box(2, 8, 12, 6); Box(12, 2, 2, 7);
                Line(2, 8, 5, 5); Line(6, 8, 9, 5);
                Box(4, 11, 2, 1, 0); Box(7, 11, 2, 1, 0); Box(10, 11, 2, 1, 0);
                break;
            case TransitGlyph.Hub:
            case TransitGlyph.Subcenter:
                Diamond(7, 7, 7);
                Diamond(7, 7, 5, 0);
                if (glyph == TransitGlyph.Hub)
                { Box(6, 4, 3, 7); Box(4, 6, 7, 3); }
                else Diamond(7, 7, 3);
                break;
            case TransitGlyph.Land:
                Line(1, 8, 7, 4); Line(7, 4, 13, 8);
                Line(1, 8, 7, 12); Line(7, 12, 13, 8);
                break;
            case TransitGlyph.Fast:
                Line(2, 3, 6, 7); Line(2, 11, 6, 7);
                Line(7, 3, 11, 7); Line(7, 11, 11, 7);
                break;
            case TransitGlyph.Arrow:
                for (int x = 0; x < Size; x++) Box(x, x / 2, 1, Size - x / 2 * 2);
                break;
            case TransitGlyph.Back:
                Box(3, 7, 11, 2); Line(2, 7, 6, 3); Line(2, 7, 6, 11);
                break;
        }
    }
}

public sealed partial class TransitPanel
{
    private Image Glyph(TransitGlyph glyph, float x, float y, float size, int color)
    {
        var image = Box(x, y, size, size, color);
        image.sprite = TransitIcons.Get(glyph);
        return image;
    }

    private Image IconButton(TransitGlyph glyph, int x, int y, int w, int h, string title,
                            System.Action click, int background = Tile, int foreground = White, int size = 14)
    {
        var button = Button(x, y, w, h, title, click, background, foreground, size);
        button.text.rectTransform.anchoredPosition += new Vector2(9, 0);
        button.text.rectTransform.sizeDelta -= new Vector2(18, 0);
        Glyph(glyph, x + 7, y + (h - 15) / 2f, 15, foreground);
        return button.background;
    }

    private void PickerButton(int x, int y, int w, int h, string title, System.Action open, int size = 14)
    {
        var button = Button(x, y, w, h, title, open, Tile, Blue, size);
        button.text.rectTransform.sizeDelta -= new Vector2(36, 0);
        // The game font lacks the small down triangle. Reuse the map arrow.
        var arrow = Glyph(TransitGlyph.Arrow, x + w - 16, y + (h - 10) / 2f, 10, Blue);
        arrow.rectTransform.localRotation = Quaternion.Euler(0, 0, -90);
    }

    private static TransitGlyph PropertyGlyph(Use use) => use switch
    {
        Use.Housing => TransitGlyph.Home,
        Use.Office => TransitGlyph.Office,
        Use.Mall => TransitGlyph.Mall,
        Use.Shop => TransitGlyph.Shop,
        Use.Hotel => TransitGlyph.Hotel,
        _ => TransitGlyph.Land
    };
}
