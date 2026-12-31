using System;

namespace DeepSpaceTransit;

internal static class MapLayout
{
    private const int UnitsPerMinute = 26;
    private const int PaddingX = 120, PaddingY = 90;
    internal static readonly (int x, int y)[] Stations;
    internal static readonly int Width, Height;
    internal static readonly (int x, int y)[] Landmarks = new (int, int)[Network.Stations.Length];

    static MapLayout()
    {
        Stations = new (int x, int y)[Network.Stations.Length];

        // Fit the closed inner ring and its links to the standard voyage times
        // while keeping their geographic directions and room for the markers.
        // Coordinates stay even so every midpoint lands exactly on a UI pixel.
        (int x, int y)[] core =
        {
            (-424, -18), (-206, 168), (-140, 10), (196, -18), (-208, -136),
            (78, -220), (424, -282), (62, 254), (384, 248), (502, 4)
        };
        core.CopyTo(Stations, 0);

        // Each outer corridor adds a new station. Keep its original bearing
        // and use the standard voyage time to determine its length.
        foreach (var route in Network.Routes)
        {
            if (route.B < core.Length) continue;
            var a = Network.Stations[route.A];
            var b = Network.Stations[route.B];
            int dx = b.X - a.X, dy = b.Y - a.Y;
            double scale = UnitsPerMinute * route.Minutes / Math.Sqrt(dx * dx + dy * dy);
            var start = Stations[route.A];
            Stations[route.B] = (start.x + RoundEven(dx * scale), start.y + RoundEven(dy * scale));
        }

        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        foreach (var (x, y) in Stations)
        {
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x);
            bottom = Math.Max(bottom, y);
        }
        Width = right - left + 2 * PaddingX;
        Height = bottom - top + 2 * PaddingY;
        for (int i = 0; i < Stations.Length; i++)
            Stations[i] = (Stations[i].x - left + PaddingX, Stations[i].y - top + PaddingY);
        // Reserve the tallest roof and name even before the town grows.
        // Maximize clearance from rails, labels and previous landmarks.
        int roof = 0;
        foreach (int height in Roof) roof = Math.Max(roof, height);
        for (int i = 0; i < Stations.Length; i++)
        {
            if (Specialty.At(i) == null) continue;
            var (x, y) = Stations[i];
            double best = -1;
            for (int k = 0; k < 24; k++)
            {
                double angle = Math.PI * k / 12;
                int cx = x + (int)(120 * Math.Cos(angle)), cy = y + (int)(120 * Math.Sin(angle));
                if (cx < 44 || cy < 44 || cx + 44 > Width || cy + 44 > Height) continue;
                double clearance = double.MaxValue;
                foreach (var route in Network.Routes)
                {
                    var a = Stations[route.A];
                    var b = Stations[route.B];
                    double dx = b.x - a.x, dy = b.y - a.y;
                    double t = Math.Clamp(((cx - a.x) * dx + (cy - a.y) * dy) / (dx * dx + dy * dy), 0, 1);
                    double u = cx - a.x - t * dx, v = cy - a.y - t * dy;
                    clearance = Math.Min(clearance, u * u + v * v);
                }
                foreach (var station in Stations)
                {
                    int dx = Math.Max(0, Math.Abs(cx - station.x) - HalfTarget);
                    int dy = cy - Math.Clamp(cy, station.y - roof, station.y + BelowTrack);
                    clearance = Math.Min(clearance, dx * dx + dy * dy);
                }
                for (int j = 0; j < i; j++)
                {
                    var q = Landmarks[j];
                    if (q == (0, 0)) continue;
                    clearance = Math.Min(clearance, (cx - q.x) * (cx - q.x) + (cy - q.y) * (cy - q.y));
                }
                if (clearance <= best) continue;
                best = clearance;
                Landmarks[i] = (cx, cy);
            }
        }
    }

    // Track through the platform at 80% of the sprite. Only the visible
    // roof and the caption below the platform participate in hit testing.
    internal const int HalfTarget = 60, BelowTrack = 46;
    // The tallest tower must also clear the two northern route markers.
    internal static int SceneSize(int slot) => slot >= Specialty.FirstSprite ? 96 : slot == 8 ? 120 : 144;
    private static readonly int[] Roof = { 36, 42, 67, 39, 42, 56, 41, 74, 92 };
    internal static int AboveTrack(int slot) => slot < Specialty.FirstSprite ? Roof[slot] :
        ((slot - Specialty.FirstSprite) % 3) switch { 0 => 40, 1 => 54, _ => 74 };

    private static int RoundEven(double value) => 2 * (int)Math.Round(value / 2);

    internal static (int x, int y) Midpoint(Route route)
    {
        var a = Stations[route.A];
        var b = Stations[route.B];
        return ((a.x + b.x) / 2, (a.y + b.y) / 2);
    }
}
