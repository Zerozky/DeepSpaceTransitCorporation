using System;
using UnityEngine;

namespace DeepSpaceTransit;

internal enum RailStyle { Planned, Single, Double, Quad, Express, Service, Work, Halo, Overview }

// A track is one rotated strip. Atlas rows carry the cross-section, sleepers
// and lights, so adding detail doesn't add GameObjects along each route.
internal static class RailArt
{
    internal const int Width = 512, Height = 48;
    private static Sprite[] sprites;

    internal static RailStyle Style(int grade) => grade switch
    {
        1 => RailStyle.Single, 2 => RailStyle.Double, 3 => RailStyle.Quad, 4 => RailStyle.Express,
        _ => throw new ArgumentOutOfRangeException(nameof(grade))
    };

    internal static Sprite Get(RailStyle style)
    {
        if (sprites == null || sprites[0] == null)
        {
            const int count = (int)RailStyle.Overview + 1, pitch = Height + 4;
            var pixels = new Color32[Width * pitch * count];
            for (int i = 0; i < count; i++)
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                pixels[(i * pitch + y + 2) * Width + x] =
                    new Color32(255, 255, 255, Alpha((RailStyle)i, x, y));
            var atlas = new Texture2D(Width, pitch * count, TextureFormat.RGBA32, false)
            {
                name = "Transit rail profiles", wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave
            };
            atlas.SetPixels32(pixels);
            atlas.Apply(false, true);
            sprites = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                var rect = new Rect(0, i * pitch + 2, Width, Height);
                sprites[i] = Sprite.Create(atlas, rect, new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
                sprites[i].hideFlags = HideFlags.HideAndDontSave;
            }
        }
        return sprites[(int)style];
    }

    internal static byte Alpha(RailStyle style, int x, int y)
    {
        // Work in map units, two texture samples per unit.
        float d = Math.Abs(y + .5f - Height * .5f) * .5f;
        float pulse = Math.Abs(x % 32 - 15.5f);
        float Band(float center, float radius) =>
            Math.Max(0, Math.Min(1, radius + .65f - Math.Abs(d - center)));
        float glow = Math.Max(0, 1 - d / 11.5f);
        float alpha;
        switch (style)
        {
            case RailStyle.Halo: alpha = glow * glow * .8f; break;
            case RailStyle.Overview: alpha = Band(0, 5) * .94f; break;
            case RailStyle.Planned:
                alpha = pulse < 9 ? Band(0, 1.2f) * .87f + glow * .08f : 0;
                break;
            case RailStyle.Work: alpha = pulse < 11 ? Band(0, 1.25f) : 0; break;
            case RailStyle.Service: alpha = Band(0, 3.4f) * .95f + glow * .12f; break;
            case RailStyle.Double:
            case RailStyle.Quad:
                bool quad = style == RailStyle.Quad;
                float rail = quad ? Math.Max(Band(2.1f, 1), Band(6.3f, 1)) : Band(2.7f, 1.2f);
                float sleeper = pulse <= 2 ? Band(0, quad ? 8 : 4.5f) * .45f : 0;
                alpha = glow * .19f + rail * .81f + sleeper;
                break;
            case RailStyle.Express:
                alpha = glow * .35f + Band(0, 4.3f) * .50f + Band(4.4f, .8f) * .38f;
                break;
            default:
                alpha = glow * glow * .32f + Band(0, 1.75f) * .62f;
                if (pulse < 2) alpha += Band(0, 2.7f) * .32f;
                break;
        }
        return (byte)Math.Min(255, alpha * 255);
    }
}
