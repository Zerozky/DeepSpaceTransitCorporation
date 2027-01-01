using UnityEngine;

namespace DeepSpaceTransit;

// scripts/Pack-Art.ps1 reserves the upper left 6x6 cells for large previews.
// Smaller map sprites use a separately downsampled copy to avoid aliasing.
internal static class TransitArt
{
    internal const int Pitch = 160, Width = Pitch * 8, Height = Pitch * 8;
    internal const int ShipStart = 16, PreviewStart = 22, Count = PreviewStart + 9;
    internal const int Buildings = Specialty.FirstSprite + 12, Wonders = Buildings + 4;
    internal const int SkyWidth = 2048, SkyHeight = 1710, SymbolPitch = 224;
    private static readonly Atlas transit = new("Transit.png", Width, Height, Count, i =>
    {
        var (x, y, w, h) = Cell(i);
        return new Rect(x * Pitch + w * 2, Height - (y + h) * Pitch + h * 2, w * 156, h * 156);
    });
    private static readonly Atlas specialties = new("Specialties.png", 1024, Height, 20, i =>
    {
        int tile = i < 12 ? i % 3 * 4 + i / 3 : i;
        return new Rect(tile % 4 * 256 + 4, Height - (tile / 4 + 1) * 256 + 4, 248, 248);
    });
    private static readonly Atlas bodies = new("Celestial.png", SymbolPitch * 4, SymbolPitch * 4, 16,
        i => new Rect(i % 4 * SymbolPitch + 4, (3 - i / 4) * SymbolPitch + 4, SymbolPitch - 8, SymbolPitch - 8));
    private static readonly Atlas backdrop = new("Starmap.png", SkyWidth, SkyHeight, 1,
        _ => new Rect(0, 0, SkyWidth, SkyHeight));

    internal static int Stage(int level) => level >= 5 ? 2 : level >= 4 ? 1 : 0;
    internal static int Station(int id, int level)
    {
        if (Specialty.At(id) is Specialty spec) return Specialty.FirstSprite + 3 * spec.Index + Stage(level);
        var site = Network.Stations[id];
        int family = site.Zone == "副中心" ? 1 : site.Hub ? 2 : 0;
        return family * 3 + Stage(level);
    }

    internal static int Property(Plot plot) => plot.Remaining > 0 ? 15 : Building(plot.Use);
    internal static int Building(Use use) => use > Use.Shop ? Buildings + (int)use - (int)Use.Refinery : 9 + (int)use;

    internal static byte[] ReadAtlas(string file = "Transit.png")
    {
        using var stream = typeof(TransitArt).Assembly.GetManifestResourceStream(file);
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

    internal static Sprite Get(int index) => index < Count ? transit.Get(index) : specialties.Get(index - Specialty.FirstSprite);
    internal static Sprite Scenery(Celestial symbol) =>
        symbol == Celestial.Nebula ? Get(Wonders + 2) : bodies.Get((int)symbol);
    internal static Sprite Starmap() => backdrop.Get(0);

    // Decode each sheet only when first visible. Keep one texture per sheet,
    // with no readable CPU copy. A bad sheet must not hide the other artwork.
    private sealed class Atlas
    {
        private readonly string file;
        private readonly int width, height, count;
        private readonly System.Func<int, Rect> cell;
        private Sprite[] cache;
        private bool failed;

        internal Atlas(string file, int width, int height, int count, System.Func<int, Rect> cell)
        {
            this.file = file;
            this.width = width;
            this.height = height;
            this.count = count;
            this.cell = cell;
        }

        internal Sprite Get(int index)
        {
            if (failed) return null;
            if (cache != null && cache[index] != null) return cache[index];
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var entries = new Sprite[count];
            try
            {
                var bytes = ReadAtlas(file);
                if (bytes == null || !ImageConversion.LoadImage(texture, bytes, true) ||
                    texture.width != width || texture.height != height) return null;
                texture.name = "Deep Space Transit " + file;
                texture.hideFlags = HideFlags.HideAndDontSave;
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                for (int i = 0; i < count; i++)
                {
                    entries[i] = Sprite.Create(texture, cell(i), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
                    entries[i].hideFlags = HideFlags.HideAndDontSave;
                }
                cache = entries;
                return entries[index];
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Deep Space Transit artwork " + file + ": " + ex.Message);
                return null;
            }
            finally
            {
                if (cache != entries)
                {
                    failed = true;
                    foreach (var sprite in entries) if (sprite != null) Object.Destroy(sprite);
                    Object.Destroy(texture);
                }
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
        int index = slot < 9 && size > 156 ? TransitArt.PreviewStart + slot : slot;
        if (!Picture(index, x, y, size)) Glyph(TransitGlyph.Wind + slot % 9, x, y, size, Blue);
    }

    private void RouteScene(int a, int b, int x, int y, int width, int height, int color, int model = -1, int grade = 1)
    {
        int span = Mathf.Min(width / 2, height * 2);
        int left = x + span / 2, right = x + width - span / 2;
        Box(left, y + height * .72f - 10, right - left, 20, color).sprite = RailArt.Get(RailArt.Style(grade));
        foreach (int id in new[] { a, b })
            StationScene(TransitArt.Station(id, traffic.Areas[id].Level), id == a ? left : right, y + height, span, height);
        if (model >= 0)
        {
            int size = Mathf.Min((width - 2 * span) / 2, height);
            Picture(TransitArt.ShipStart + model, x + width / 2 - size, y + (height - size) / 2, size);
        }
    }

    private bool Picture(int index, float x, float y, float size)
    {
        var sprite = TransitArt.Get(index);
        if (sprite == null) return false;
        Box(x, y, size * sprite.rect.width / sprite.rect.height, size, 0xFFFFFF).sprite = sprite;
        return true;
    }
}
