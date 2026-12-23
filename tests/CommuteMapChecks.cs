using System.Collections.Generic;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckCommuteMap()
    {
        var flows = new List<(int Origin, int Destination, int Riders)>
        {
            (2, 1, 8), (1, 2, 8), (3, 2, 12), (2, 4, 6), (5, 2, 7),
            (6, 7, 20), (8, 7, 20), (7, 6, 15), (8, 6, 11), (8, 5, 9)
        };
        var ranked = CommuteMap.Rank(flows);
        Check(ranked.Take(3).SequenceEqual(new[] { (6, 7, 20), (8, 7, 20), (7, 6, 15) }) &&
            flows[0] == (2, 1, 8), "commute map ranks directional flow by riders with stable station tie-breaks");
        var focus = CommuteMap.Select(ranked, 2);
        Check(focus.Take(4).SequenceEqual(new[] { (3, 2, 12), (1, 2, 8), (2, 1, 8), (5, 2, 7) }) &&
            focus.Distinct().Count() == 8 && focus.Count == 8 &&
            CommuteMap.Select(ranked, -1).SequenceEqual(CommuteMap.Select(ranked, 42)) &&
            CommuteMap.Select(CommuteMap.Rank(new (int, int, int)[0]), 2).Count == 0,
            "commute map shows at most eight unique arrows and favors flows in both directions at the selected station");
    }
}
