using System;

namespace DeepSpaceTransit;

// Cache world coordinates, independent of the current zoom and fleet.
internal static class MapLayout
{
    internal static readonly (int x, int y)[] Badges = PlaceBadges();

    private static (int, int)[] PlaceBadges()
    {
        var result = new (int x, int y)[Network.Routes.Length];
        int[] along = { 0, 6, -6, 12, -12, 18, -18, 24, -24 };
        for (int i = 0; i < result.Length; i++)
        {
            var edge = Network.Routes[i];
            var a = Network.Stations[edge.A];
            var b = Network.Stations[edge.B];
            double mx = (a.X + b.X) * .5, my = (a.Y + b.Y) * .5;
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double length = Math.Sqrt(dx * dx + dy * dy);
            dx /= length;
            dy /= length;
            // Project the scaled label onto the track normal and allow for a moving ship.
            double distance = Math.Ceiling(22 * Math.Abs(dy) + 16 * Math.Abs(dx)) + 17;
            if (dy == 0 && my > Network.Stations[2].Y) distance = -distance;
            result[i] = ((int)mx, (int)my);
            foreach (int step in along)
                if (TrySide(distance, step) || TrySide(-distance, step)) break;

            bool TrySide(double offset, int step)
            {
                int x = (int)Math.Floor(mx - dy * offset + dx * step + .5);
                int y = (int)Math.Floor(my + dx * offset + dy * step + .5);
                foreach (var station in Network.Stations)
                    if (Math.Abs(x - station.X) < 72 && Math.Abs(y - station.Y) < 35) return false;
                for (int j = 0; j < i; j++)
                    if (Math.Abs(x - result[j].x) < 46 && Math.Abs(y - result[j].y) < 34) return false;
                foreach (var other in Network.Routes)
                {
                    var u = Network.Stations[other.A];
                    var v = Network.Stations[other.B];
                    double vx = v.X - u.X, vy = v.Y - u.Y;
                    double size = Math.Sqrt(vx * vx + vy * vy);
                    double px = x - u.X - vx / 2, py = y - u.Y - vy / 2;
                    if (px * px + py * py < (size / 2 + 10) * (size / 2 + 10) &&
                        Math.Abs(px * vy - py * vx) < Math.Abs(vx) * 14 + Math.Abs(vy) * 20 + 8 * size)
                        return false;
                }
                result[i] = (x, y);
                return true;
            }
        }
        return result;
    }
}
