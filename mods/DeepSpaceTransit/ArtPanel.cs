using UnityEngine;

namespace DeepSpaceTransit;

// scripts/Pack-Art.ps1 reserves the upper left 6x6 cells for large previews.
// Smaller map sprites use a separately downsampled copy to avoid aliasing.
internal static class TransitArt
{
    internal const int Pitch = 160, Width = Pitch * 8, Height = Pitch * 8;
    internal const int ShipStart = 16, PreviewStart = 22, Count = PreviewStart + 9;
    private static Sprite[] sprites;
    private static bool unavailable;

    internal static int Stage(int level) => level >= 5 ? 2 : level >= 4 ? 1 : 0;
    internal static int Station(int id, int level)
    {
        var site = Network.Stations[id];
        int family = site.Zone == "副中心" ? 1 : site.Hub ? 2 : 0;
        return family * 3 + Stage(level);
    }

    internal static int Property(Plot plot) => plot.Remaining > 0 ? 15 : Building(plot.Use);
    internal static int Building(Use use) => 9 + (int)use;

    internal static byte[] ReadAtlas()
    {
        using var stream = typeof(TransitArt).Assembly.GetManifestResourceStream("Transit.png");
        if (stream == null) return null;
        var bytes = new byte[stream.Length];
        for (int p = 0; p < bytes.Length;)
        {
            int count = stream.Read(bytes, p, bytes.Length - p);
            if (count == 0) return null;
            p += count;
        }
        return bytes;
    }

    internal static Sprite Get(int index)
    {
        if (unavailable) return null;
        if (sprites != null && sprites[index] != null) return sprites[index];
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        var entries = new Sprite[Count];
        try
        {
            var bytes = ReadAtlas();
            if (bytes == null || !ImageConversion.LoadImage(texture, bytes, true) ||
                texture.width != Width || texture.height != Height) return null;
            texture.name = "Deep Space Transit";
            texture.hideFlags = HideFlags.HideAndDontSave;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            for (int i = 0; i < entries.Length; i++)
            {
                var (x, y, w, h) = Cell(i);
                var rect = new Rect(x * Pitch + w * 2, Height - (y + h) * Pitch + h * 2, w * 156, h * 156);
                entries[i] = Sprite.Create(texture, rect, new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
                entries[i].hideFlags = HideFlags.HideAndDontSave;
            }
            sprites = entries;
            return entries[index];
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("Deep Space Transit artwork: " + ex.Message);
            return null;
        }
        finally
        {
            if (sprites != entries)
            {
                unavailable = true;
                foreach (var sprite in entries) if (sprite != null) Object.Destroy(sprite);
                Object.Destroy(texture);
            }
        }
    }

    internal static (int x, int y, int w, int h) Cell(int i)
    {
        if (i < 12) return (6 + i % 2, i / 2, 1, 1);
        if (i < ShipStart) return (i - 12, 6, 1, 1);
        if (i < PreviewStart)
        {
            int cell = 52 + (i - ShipStart) * 2;
            return (cell % 8, cell / 8, 2, 1);
        }
        int station = i - PreviewStart;
        return (station % 3 * 2, station / 3 * 2, 2, 2);
    }
}

public sealed partial class TransitPanel
{
    private static readonly string[] Stages = { "初期", "发展", "繁盛" };
    private int previewStage;

    // One shared, smoothly filtered falloff. Keep the pixel glyphs point-filtered.
    private static Sprite glow;
    private UnityEngine.UI.Image Glow(float cx, float cy, float width, float height, int color)
    {
        if (glow == null)
        {
            const int n = 64;
            var pixels = new Color32[n * n];
            for (int i = 0; i < pixels.Length; i++)
            {
                float x = (i % n - 31.5f) / 31.5f, y = (i / n - 31.5f) / 31.5f;
                float t = Mathf.Clamp01(1 - x * x - y * y);
                pixels[i] = new Color32(255, 255, 255, (byte)(255 * t * t));
            }
            var texture = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            glow = Sprite.Create(texture, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
            glow.hideFlags = HideFlags.HideAndDontSave;
        }
        var light = Box(cx - width / 2, cy - height / 2, width, height, color);
        light.sprite = glow;
        return light;
    }

    private void StationScene(int slot, int cx, int bottom, int width, int height)
    {
        float occupied = .16f + MapLayout.AboveTrack(slot) / (float)MapLayout.SceneSize(slot);
        int size = Mathf.Min(width, (int)(height / occupied));
        StationPicture(slot, cx - size / 2, bottom - (int)(size * .96f), size);
    }

    private void StationPicture(int slot, int x, int y, int size)
    {
        int index = size > 156 ? TransitArt.PreviewStart + slot : slot;
        if (!Picture(index, x, y, size)) Glyph(TransitGlyph.Wind + slot, x, y, size, Blue);
    }

    private void RouteScene(int a, int b, int x, int y, int width, int height, int color, int model = -1)
    {
        int span = Mathf.Min(width / 2, height * 2);
        int left = x + span / 2, right = x + width - span / 2;
        Box(left, y + height * .72f - 10, right - left, 20, color).sprite = RailArt.Get(RailStyle.Double);
        foreach (int id in new[] { a, b })
            StationScene(TransitArt.Station(id, traffic.Areas[id].Level), id == a ? left : right, y + height, span, height);
        if (model >= 0)
        {
            int size = Mathf.Min((width - 2 * span) / 2, height);
            Picture(TransitArt.ShipStart + model, x + width / 2 - size, y + (height - size) / 2, size);
        }
    }

    private void DrawGrowth()
    {
        var site = Network.Stations[station];
        int level = traffic.Areas[station].Level;
        int current = TransitArt.Stage(level);
        int family = TransitArt.Station(station, level) - current;
        Label(652, 58, 200, 28, $"{site.Short}  ·  城市成长", White, 18);
        IconButton(TransitGlyph.Back, 856, 55, 82, 28, "返回车站", BackToStation, Tile, Blue, 13);
        Box(650, 92, 288, 216, Ink);
        Glow(794, 222, 306, 206, 0x195377);
        StationScene(family + previewStage, 794, 300, 310, 200);
        Label(660, 96, 200, 23, previewStage == current ? "当前面貌" : "阶段预览", previewStage == current ? Teal : Gold, 14);
        for (int i = 0; i < 3; i++)
        {
            int stage = i;
            Button(650 + 98 * i, 316, 92, 32, Stages[i] + (i == current ? " · 当前" : ""),
                () => { previewStage = stage; RefreshStationDetail(); },
                i == previewStage ? Blue : Tile, i == previewStage ? Ink : White, 14);
        }
        Label(654, 354, 280, 28, $"城市 Lv.{level}   {Cities.Titles[level]}    /    {Stages[current]}", Teal);
        int goal = previewStage == 2 ? 5 : 4;
        Label(654, 383, 280, 50, $"{Stages[TransitArt.Stage(goal)]}阶段需达到城市 {goal} 级\n人口 {Cities.People[goal]:N0}   岗位 {Cities.Employment[goal]:N0}   繁荣 {Cities.Wealth[goal]}", Dim, 14);
    }

    private bool Picture(int index, float x, float y, float size)
    {
        var sprite = TransitArt.Get(index);
        if (sprite == null) return false;
        Box(x, y, size * sprite.rect.width / sprite.rect.height, size, 0xFFFFFF).sprite = sprite;
        return true;
    }
}
