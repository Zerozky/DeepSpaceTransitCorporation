using System;

namespace DeepSpaceTransit;

internal static class MapLayout
{
    private const int UnitsPerMinute = 26;
    private const int PaddingX = 120, PaddingY = 90;
    internal static readonly (int x, int y)[] Stations;
    internal static readonly int Width, Height;

    static MapLayout()
    {
        Stations = new (int x, int y)[Network.Stations.Length];

        // Fit the closed inner ring and its links to the standard voyage times
        // while keeping their geographic directions and room for the markers.
        // Coordinates stay even so every midpoint lands exactly on a UI pixel.
        (int x, int y)[] core =
        {
            (-424, -18), (-192, 136), (-144, 34), (196, -18), (-208, -136),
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
    }

    private static int RoundEven(double value) => 2 * (int)Math.Round(value / 2);

    internal static (int x, int y) Midpoint(Route route)
    {
        var a = Stations[route.A];
        var b = Stations[route.B];
        return ((a.x + b.x) / 2, (a.y + b.y) / 2);
    }
}
