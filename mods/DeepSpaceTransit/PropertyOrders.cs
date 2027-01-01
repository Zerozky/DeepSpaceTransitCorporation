using System;
using System.Collections.Generic;

namespace DeepSpaceTransit;

// Compare the first rent-paying morning with the very same day if the
// site stays vacant. Incomplete buildings have no effect before opening.
internal readonly struct OpeningForecast
{
    internal readonly int Occupancy, NetRent, Housing, Residents, Trips, Payout;

    internal OpeningForecast(Ledger built, int id, Traffic before, Traffic after)
    {
        int station = Estate.StationOf(id);
        var plot = built.Land.Plots[id];
        Occupancy = plot.Occupancy;
        NetRent = plot.Project.NetAt(Occupancy, built.Land.RentRate(station));
        Housing = after.Areas[station].Housing - before.Areas[station].Housing;
        Residents = after.Areas[station].Population - before.Areas[station].Population;
        Trips = (after.Dispatch ? after.Trips : 0) - (before.Dispatch ? before.Trips : 0);
        Payout = after.Payout - before.Payout;
    }
}

internal sealed partial class Forecast
{
    // All choices share today's passenger plan and the next 1–3 mornings
    // without the building. Each call runs at most one new traffic simulation.
    private readonly List<(Ledger state, Traffic plan)> vacantDays = new();
    private readonly Dictionary<(int id, Use use), OpeningForecast> openings = new();

    internal bool TryOpening(int id, Use use, out OpeningForecast result)
    {
        if (openings.TryGetValue((id, use), out result)) return true;
        int first = State.Settled(day) ? day + 1 : day;
        if (vacantDays.Count == 0)
        {
            vacantDays.Add((State, first == day ? Today : new Traffic(State, first)));
            if (first != day) return false;
        }
        int nights = Estate.Catalog[(int)use].Nights;
        if (vacantDays.Count <= nights)
        {
            var (state, plan) = vacantDays[vacantDays.Count - 1];
            var next = state.CopyForPlan();
            int date = first + vacantDays.Count;
            DailySimulation.AdvanceDevelopment(next, plan, date - 1);
            vacantDays.Add((next, new Traffic(next, date)));
            return false;
        }
        // Until the last night an unfinished project and a vacant lot have
        // identical occupancy, rent and traffic, even during other construction.
        var (previous, traffic) = vacantDays[nights - 1];
        var built = previous.CopyForPlan();
        built.StartProject(id, use);
        built.Land.Plots[id].Remaining = 1;
        DailySimulation.AdvanceDevelopment(built, traffic, first + nights - 1);
        result = new OpeningForecast(built, id, vacantDays[nights].plan, new Traffic(built, first + nights));
        openings.Add((id, use), result);
        return true;
    }
}

internal sealed class Demolition
{
    private readonly string source;
    private readonly int day, id;
    internal readonly int Cost, CapacityLoss, Displaced;

    internal Demolition(Ledger ledger, int day, int id)
    {
        var land = ledger.Land;
        var plot = land.Plots[id];
        if (!plot.Owned || !plot.Complete)
            throw new InvalidOperationException(Tr("只能拆除自有的已竣工建筑。"));
        this.id = id;
        this.day = day;
        source = ledger.Encode();
        Cost = (plot.Project.Cost + 9) / 10;
        if (plot.Use != Use.Housing) return;
        int station = Estate.StationOf(id);
        var town = land.Region.Towns[station];
        // C0 derives population from occupied plots. Until its first night
        // there is no persisted resident count to preserve across a teardown.
        if (town.Residents == 0)
            throw new InvalidOperationException(Tr("请先结算一晚，登记旧档住户后再拆住宅。"));
        int homes = land.Snapshot()[station].Supply[(int)Use.Housing];
        int remaining = town.HousingCapacity(station, homes - 1);
        CapacityLoss = town.HousingCapacity(station, homes) - remaining;
        Displaced = Math.Max(0, town.Residents - remaining);
    }

    internal void Apply(Ledger ledger, int today)
    {
        if (today != day || ledger.Encode() != source)
            throw new InvalidOperationException(Tr("公司情况已变化，请重新查看方案。"));
        var land = ledger.Land;
        land.Plots[id] = new Plot { Owned = true };
        // Past settlements and migration history are immutable. Only the
        // residents who can no longer be housed must leave immediately.
        land.Region.Towns[Estate.StationOf(id)].Residents -= Displaced;
    }
}
