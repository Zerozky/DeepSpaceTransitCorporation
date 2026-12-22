using System;
using System.Text;

namespace DeepSpaceTransit;

internal enum Use { Land, Housing, Office, Mall, Hotel, Shop }

internal sealed class Project
{
    internal readonly string Name;
    internal readonly int Cost, Nights, Rent, Upkeep;
    internal Project(string name, int cost, int nights, int rent, int upkeep)
    {
        Name = name;
        Cost = cost;
        Nights = nights;
        Rent = rent;
        Upkeep = upkeep;
    }
}

internal sealed class Plot
{
    internal bool Owned;
    internal Use Use;
    internal int Remaining, Occupancy;
    internal Project Project => Estate.Catalog[(int)Use];
    internal bool Complete => Use != Use.Land && Remaining == 0;
    internal int Gross => Complete ? (Project.Rent * Occupancy + 50) / 100 : 0;
    internal int Rent => Math.Max(0, Gross - Project.Upkeep);
}

// Daily station inputs are derived from occupied buildings, including those
// sold to other owners. Nothing mutates the shared map or another save slot.
internal sealed class District
{
    internal int Population, Jobs, Prosperity, Visitors, Developed, Level, Housing;
    internal Use Focus;
    internal readonly int[] Supply = new int[Estate.Catalog.Length];

    internal District(Station station)
    {
        Population = station.Population;
        Jobs = station.Jobs;
        Prosperity = station.Prosperity;
    }

    internal void Include(Plot plot)
    {
        if (!plot.Complete) return;
        int occ = plot.Occupancy;
        Developed++;
        Supply[(int)plot.Use]++;
        switch (plot.Use)
        {
            case Use.Housing: Population += 32 * occ; break;
            case Use.Office: Jobs += 42 * occ; break;
            case Use.Shop: Jobs += 6 * occ; Prosperity += occ / 7; break;
            case Use.Mall: Jobs += 32 * occ; Prosperity += occ / 3; break;
            case Use.Hotel: Jobs += 8 * occ; Visitors += occ; break;
        }
    }
}

internal sealed class Estate
{
    internal const int PerStation = 8;
    internal static readonly Project[] Catalog =
    {
        new("空地", 0, 0, 0, 0),
        new("住宅", 48, 1, 7, 2),
        new("办公楼", 80, 2, 12, 3),
        new("商业综合体", 96, 2, 18, 4),
        new("酒店", 120, 3, 19, 5),
        new("社区商铺", 38, 1, 7, 1)
    };
    internal readonly Plot[] Plots = new Plot[Network.Stations.Length * PerStation];
    internal readonly int[] Index = new int[Network.Stations.Length];
    internal Cities Region = new();
    internal int LastDay, LastRent;
    internal long TotalRent;

    internal Estate()
    {
        for (int i = 0; i < Plots.Length; i++) Plots[i] = new Plot();
        for (int i = 0; i < Index.Length; i++) Index[i] = 100;
    }

    internal Estate Copy()
    {
        var copy = new Estate { Region = Region.Copy(), LastDay = LastDay, LastRent = LastRent, TotalRent = TotalRent };
        Index.CopyTo(copy.Index, 0);
        for (int i = 0; i < Plots.Length; i++)
        {
            var p = Plots[i];
            copy.Plots[i] = new Plot { Owned = p.Owned, Use = p.Use, Remaining = p.Remaining, Occupancy = p.Occupancy };
        }
        return copy;
    }

    internal District[] Snapshot()
    {
        var areas = new District[Index.Length];
        for (int i = 0; i < areas.Length; i++) areas[i] = new District(Network.Stations[i]);
        for (int i = 0; i < Plots.Length; i++) areas[i / PerStation].Include(Plots[i]);
        for (int i = 0; i < areas.Length; i++) Region.Towns[i].Apply(areas[i], i);
        return areas;
    }

    internal int LandPrice(int station) => (Network.Stations[station].LandPrice * Index[station] * Region.Towns[station].Premium(station) + 5000) / 10000;

    internal int Value(int id)
    {
        var p = Plots[id];
        int land = LandPrice(id / PerStation);
        return land + (p.Complete ? p.Project.Cost * (55 + p.Occupancy / 2) / 100 : 0);
    }

    internal int Sale(int id) => Value(id) * 85 / 100;

    internal int Rent
    {
        get
        {
            int value = 0;
            foreach (var plot in Plots)
                if (plot.Owned) value += plot.Rent;
            return value;
        }
    }

    internal bool HasActivity
    {
        get
        {
            foreach (var plot in Plots)
                if (plot.Owned || plot.Complete) return true;
            foreach (int index in Index)
                if (index != 100) return true;
            return false;
        }
    }

    // Keep the market fixed during the day. Apply only actual, dispatched
    // passenger flows to tomorrow's occupancy and valuation.
    internal void Advance(Traffic traffic, int day)
    {
        AdvanceProperties(traffic, day);
        Region.Advance(this, traffic, day);
    }

    internal void AdvanceProperties(Traffic traffic, int day)
    {
        LastDay = day;
        LastRent = Rent;
        TotalRent = checked(TotalRent + LastRent);
        for (int i = 0; i < Index.Length; i++)
        {
            var area = traffic.Areas[i];
            var stop = traffic.Stops[i];
            int riders = traffic.Dispatch ? stop.Used : 0;
            int access = traffic.Dispatch ? stop.Access : 0;
            int occupied = 0;
            int completed = 0;
            var supply = (int[])area.Supply.Clone();
            for (int k = 0; k < PerStation; k++)
            {
                var plot = Plots[i * PerStation + k];
                if (plot.Remaining == 1) supply[(int)plot.Use]++;
            }
            for (int k = 0; k < PerStation; k++)
            {
                Plot plot = Plots[i * PerStation + k];
                if (plot.Use == Use.Land) continue;
                if (plot.Remaining > 0 && --plot.Remaining > 0) continue;
                int draw = plot.Use switch
                {
                    Use.Housing => area.Jobs / 800 + (traffic.Dispatch ? stop.ReachableJobs / 700 : 0),
                    Use.Office => area.Population / 800 + (traffic.Dispatch ? stop.ReachableResidents / 700 : 0),
                    Use.Shop => area.Population / 500 + riders / 6,
                    Use.Mall => area.Population / 1200 + riders / 5,
                    _ => area.Prosperity / 5 + (traffic.Dispatch ? stop.Exits / 3 : 0) + (i == 6 ? 18 : 0)
                };
                if (traffic.Dispatch && stop.Active && (stop.Facilities & Facility.Feeder) != 0 &&
                    (plot.Use == Use.Housing || plot.Use == Use.Office)) draw += 15;
                int competition = 14 * (supply[(int)plot.Use] - 1) +
                    Math.Min(20, 2 * Region.Towns[i].Supply(plot.Use));
                bool hub = Network.Stations[i].Hub;
                bool local = plot.Use == Use.Housing || plot.Use == Use.Shop;
                bool suited = hub != local;
                if (suited) competition /= 8;
                // Location sets a ceiling even when the entire network is reachable.
                int ceiling = suited ? 100 : local ? 69 : 42;
                if (suited) draw += local ? 54 : 18;
                if (traffic.Dispatch && stop.Fast) draw += 12;
                int demand = Math.Min(ceiling, 12 + draw + access + riders / 7);
                int target = Math.Max(5, demand - competition);
                plot.Occupancy = plot.Occupancy == 0 ? target : Approach(plot.Occupancy, target, 12);
                occupied += plot.Occupancy;
                completed++;
            }
            int vacant = Math.Max(0, completed * 100 - occupied);
            int market = 100 + access + riders / 6 + occupied / 10 - vacant / 8;
            Index[i] = Approach(Index[i], Math.Clamp(market, 75, 190), 6);
        }
    }

    private static int Approach(int value, int target, int step) =>
        value + Math.Clamp(target - value, -step, step);

    internal void Write(StringBuilder data)
    {
        data.Append(FormattableString.Invariant($"|{LastDay},{LastRent},{TotalRent}|"));
        for (int i = 0; i < Index.Length; i++)
        {
            if (i > 0) data.Append(',');
            data.Append(Index[i].ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        for (int i = 0; i < Plots.Length; i++)
        {
            var p = Plots[i];
            if (p.Owned || p.Complete)
                data.Append(FormattableString.Invariant($"|P{i},{(p.Owned ? 1 : 0)},{(int)p.Use},{p.Remaining},{p.Occupancy}"));
        }
    }

    internal void Read(string totals, string prices, int day, int count)
    {
        var head = totals.Split(',');
        var indices = prices.Split(',');
        if (head.Length != 3 || indices.Length != count) throw Ledger.Invalid();
        LastDay = Ledger.Number(head[0]);
        LastRent = Ledger.Number(head[1]);
        int maxRent = count * (count == 10 ? 4 : PerStation) * 14;
        if (LastDay > day || LastRent > maxRent ||
            !long.TryParse(head[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out TotalRent) ||
            TotalRent < LastRent || TotalRent > (long)LastDay * maxRent)
            throw Ledger.Invalid();
        for (int i = 0; i < indices.Length; i++)
        {
            Index[i] = Ledger.Number(indices[i]);
            if (Index[i] < 75 || Index[i] > 190) throw Ledger.Invalid();
        }
    }

    internal void ReadPlot(string[] fields, int version)
    {
        if (fields.Length != 5) throw Ledger.Invalid();
        int id = Ledger.Number(fields[0].Substring(1));
        int use = Ledger.Number(fields[2]);
        if (version < 10)
        {
            if (id >= 40 || use > 4) throw Ledger.Invalid();
            id = id / 4 * PerStation + id % 4;
        }
        if ((uint)id >= Plots.Length || use >= Catalog.Length || Plots[id].Owned || Plots[id].Complete)
            throw Ledger.Invalid();
        var p = Plots[id];
        p.Owned = fields[1] switch { "1" => true, "0" => false, _ => throw Ledger.Invalid() };
        p.Use = (Use)use;
        p.Remaining = Ledger.Number(fields[3]);
        p.Occupancy = Ledger.Number(fields[4]);
        if (p.Remaining > p.Project.Nights || (!p.Owned && !p.Complete) ||
            (p.Complete ? p.Occupancy < 5 || p.Occupancy > 100 : p.Occupancy != 0))
            throw Ledger.Invalid();
    }
}
