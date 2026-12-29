using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckEstateRent()
    {
        const int central = 2, outer = 13;
        var hotel = Estate.Catalog[(int)Use.Hotel];
        var land = new Estate();
        foreach (int id in new[] { central, outer })
        {
            var plot = land.Plots[Estate.PlotId(id, 0)];
            plot.Use = Use.Hotel;
            plot.Owned = true;
            plot.Occupancy = 100;
            var city = land.Region.Towns[id];
            city.ServiceDays = 7;
            city.Strength = 100;
            city.Prosperity += 50;
        }
        Check(land.Rent == 2 * hotel.NetAt(100, 100), "first seven served days retain base rent");

        land.Region.Towns[central].ServiceDays = 57;
        land.Region.Towns[outer].ServiceDays = 57;
        Check(land.DistrictRent(central) == 71 && land.DistrictRent(outer) < land.DistrictRent(central) &&
            land.DistrictRent(outer) > hotel.NetAt(100, 100), "mature markets reward expensive central locations");
        var centralPlot = land.Plots[Estate.PlotId(central, 0)];
        centralPlot.Owned = false;
        Check(land.DistrictRent(central) == 0 && land.Snapshot()[central].Visitors == 100,
            "selling a mature property transfers the rent and preserves its local impact");

        string legacy = "11|" + new string('0', Network.Stations.Length) + "|1,14,14|" +
            string.Join(",", Enumerable.Repeat("100", Network.Stations.Length)) +
            "|P16,1,4,0,100|F" + new string('A', Network.Stations.Length) +
            "|V1,1|C0|H1|D1,14,0,0,0,0,0,0,0";
        var state = Ledger.Decode(2, legacy);
        var unserved = state.CopyForPlan();
        DailySimulation.Advance(unserved, 119);
        Check(unserved.Land.RentRate(central) == Estate.BaseRentRate && unserved.Land.Region.Towns[central].ServiceDays == 0,
            "skipping to day 119 without served trips earns no location premium");

        state.OpenLegacyLine(1, 2);
        state.Levels[central] = 3;
        state.OpenLegacyLine(2, 2);
        for (int day = 2; day <= 26; day++) DailySimulation.Advance(state, day);
        int matureRate = state.Land.RentRate(central);
        Check(matureRate > 100 && state.Land.Rent > hotel.NetAt(100, 100) && state.History.Days[0].Rent == 14,
            "actual traffic grows rent and preserves a legacy daily receipt");

        string before = state.Encode();
        const int dayBeforeDisconnection = 27;
        var preview = new Forecast(state, dayBeforeDisconnection);
        var plan = Investment.Expand(state, dayBeforeDisconnection, central);
        var expanded = state.CopyForPlan();
        plan.Apply(expanded, true);
        DailySimulation.Advance(expanded, dayBeforeDisconnection);
        Check(plan.TomorrowRent == expanded.Land.Rent && before == state.Encode(),
            "investment forecast includes local market growth and leaves its source untouched");
        int tonight = preview.Today.Rent, tomorrow = preview.TomorrowRent;
        DailySimulation.Advance(state, dayBeforeDisconnection);
        var reloaded = Ledger.Decode(dayBeforeDisconnection, state.Encode());
        Check(tonight == reloaded.History.Latest.Rent && tomorrow == reloaded.Land.Rent &&
            DailySimulation.Advance(reloaded, dayBeforeDisconnection) == null,
            "mature rent matches both forecasts, survives reload and settles once");

        foreach (var line in reloaded.Lines) line.Running = false;
        for (int day = 28; day <= 54; day++) DailySimulation.Advance(reloaded, day);
        Check(reloaded.Land.RentRate(central) == Estate.BaseRentRate && reloaded.Land.Rent < tomorrow,
            "sustained disconnection erodes the location premium");

        Check(Estate.MaxDailyRent(11) == Estate.PlotCount(11) * 14 &&
            Estate.MaxDailyRent(13) == Estate.PlotCount(13) * 71, "rent validation preserves the historical and current ceilings");
    }
}
