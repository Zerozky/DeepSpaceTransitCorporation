using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckStationProjects()
    {
        const int day = 2;
        Check(Enumerable.Range(1, 5).Select(TransitPanel.NextSlotLevel).SequenceEqual(new[] { 3, 3, 5, 5, 0 }),
            "slot hints skip upgrades that add no space and stop at the maximum level");
        foreach (int station in new[] { 0, 3, 5, 6, 7 })
        {
            var state = Ledger.Decode(day, null);
            var specialty = Specialty.At(station)?.Upgrade;
            var catalog = Infrastructure.Facilities.AsEnumerable();
            if (specialty != null) catalog = catalog.Append(specialty);
            int track = Array.FindIndex(Network.Routes, r => r.Other(station) >= 0);
            state.OpenLegacyLine(track, day);
            for (int level = 1; level <= 5; level++)
            for (int used = 0; used <= Infrastructure.Slots(level); used++)
            {
                state.Levels[station] = level;
                var installed = new[] { Facility.Gates, specialty?.Kind ?? Facility.Bus, Facility.Transfer };
                state.Equipment[station] = installed.Take(used).Aggregate((Facility)0, (mask, item) => mask | item);
                string before = state.Encode();
                var forecast = new Forecast(state, day);
                var options = forecast.Options(true, station);
                if (Investment.Recommend(options, forecast.Today, int.MaxValue)?.RemovingFacility == true)
                    throw new Exception("a day of maintenance savings recommended demolition");
                var expansion = options.SingleOrDefault(o => o.StationFacility == null);
                if ((expansion != null) != state.CanUpgrade(station) || expansion != null &&
                    (!expansion.Detail.Contains($"{Infrastructure.Capacity(level, state.Equipment[station])}→{expansion.Result.Stops[station].Capacity}") ||
                     expansion.RemovingFacility || expansion.Cost != Network.UpgradeCost(level)))
                    throw new Exception($"station expansion {station} level {level}, used {used}");
                foreach (var item in catalog)
                {
                    bool removal = (state.Equipment[station] & item.Kind) != 0;
                    var order = options.SingleOrDefault(o => o.StationFacility == item);
                    if (!removal && used == Infrastructure.Slots(level))
                    {
                        if (order != null) throw new Exception("blocked facility has a payable order");
                        continue;
                    }
                    if (order == null || order.RemovingFacility != removal || order.Cost != (removal ? 0 : item.Price))
                        throw new Exception($"wrong offer for {station} / {item.Kind}");
                    var copy = state.CopyForPlan();
                    order.Apply(copy, false);
                    if (copy.Equipment[station] != (state.Equipment[station] ^ item.Kind) ||
                        new Traffic(copy, day).Payout != order.Result.Payout)
                        throw new Exception($"wrong preview for {station} / {item.Kind}");
                }
                if (state.Encode() != before) throw new Exception("browsing station investments changed the company");
            }
        }
        Check(true, "station catalog and preview match upgrades, blocked slots and removals at all levels and specialties");
    }
}
