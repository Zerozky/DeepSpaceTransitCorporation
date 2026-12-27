using System;
using System.Collections.Generic;

namespace DeepSpaceTransit;

// One time line per sailing. Positions are visits on the parent line, so
// two visits to the same station on a ring remain distinct.
internal sealed class DispatchMotion
{
    internal readonly Vessel Ship;
    private const double Dwell = 2;
    private readonly (double arrive, double leave, double speed)[] visits;
    private readonly double half, offset;
    private readonly int first;

    internal static List<DispatchMotion> Build(IReadOnlyList<Sailing> runs, int line)
    {
        var groups = new Dictionary<ServiceSpan, (int count, double phase)>();
        foreach (var run in runs)
        {
            if (run.Route.Id != line) continue;
            var span = run.Ship.Span;
            // Offset overlapping spans; spread ships on the same span evenly.
            if (!groups.TryGetValue(span, out var group)) group = (0, groups.Count * .38196601125 % 1);
            groups[span] = (group.count + 1, group.phase);
        }
        var result = new List<DispatchMotion>();
        foreach (var run in runs)
        {
            if (run.Route.Id != line) continue;
            var span = run.Ship.Span;
            var group = groups[span];
            result.Add(new DispatchMotion(run, group.phase));
            groups[span] = (group.count, group.phase + 1d / group.count);
        }
        return result;
    }

    private DispatchMotion(Sailing run, double phase)
    {
        Ship = run.Ship;
        first = Ship.Span.First;
        visits = new (double, double, double)[run.Route.Path.Length];
        double Flight(int leg) => Math.Max(.75, run.Minutes[leg] * .1875);
        for (int i = 0; i < visits.Length; i++)
        {
            double arrive = i == 0 ? 0 : visits[i - 1].leave + Flight(i - 1);
            // Sailing.Route already contains the sliced timetable for a short turn.
            visits[i] = run.Route.Calls(i, Ship.Class)
                ? (arrive, arrive + Dwell, 0)
                : (arrive, arrive, 2 / (Flight(i - 1) + Flight(i)));
        }
        half = visits[visits.Length - 1].arrive;
        offset = phase * (2 * half);
    }

    internal (float position, bool outward) At(double seconds)
    {
        double t = (seconds + offset) % (2 * half);
        if (t < 0) t += 2 * half;
        bool outward = t < half;
        // Reflect the schedule, counting each terminal dwell exactly once.
        if (!outward) t = 2 * half - t + Dwell;
        for (int i = 0; i < visits.Length - 1; i++)
        {
            var a = visits[i];
            if (t <= a.leave) return (first + i, outward);
            var b = visits[i + 1];
            if (t >= b.arrive) continue;
            // Cubic Hermite interpolation brakes only at calls. The same
            // nonzero velocity on both sides of a skipped visit avoids a hitch.
            double duration = b.arrive - a.leave;
            double u = (t - a.leave) / duration;
            double step = u * u * (3 - 2 * u) + duration * u * (1 - u) * ((1 - u) * a.speed - u * b.speed);
            return ((float)(first + i + step), outward);
        }
        return (first + visits.Length - 1, outward);
    }
}
