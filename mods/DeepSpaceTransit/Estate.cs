using System;
using System.Text;

namespace DeepSpaceTransit;

internal enum Use { Land, Housing, Office, Mall, Hotel, Shop, Refinery, Arcade, Resort, Lab }

internal sealed class Project
{
    private readonly string name;
    internal string Name => Tr(name);
    internal readonly int Cost, Nights, Rent, Upkeep;
    internal Project(string name, int cost, int nights, int rent, int upkeep)
    {
        this.name = name;
        Cost = cost;
        Nights = nights;
        Rent = rent;
        Upkeep = upkeep;
    }

    internal int GrossAt(int occupancy, int rate) => (Rent * occupancy * rate + 5000) / 10000;
    // Charge a share of the premium only when actual receipts exceed base full rent.
    internal int MaintenanceAt(int gross) => Math.Min(gross, Upkeep + (Math.Max(0, gross - Rent) + 2) / 5);
    internal int NetAt(int occupancy, int rate)
    {
        int gross = GrossAt(occupancy, rate);
        return gross - MaintenanceAt(gross);
    }
}

internal sealed class Plot
{
    internal bool Owned;
    internal Use Use;
    internal int Remaining, Occupancy;
    internal Project Project => Estate.Catalog[(int)Use];
    internal bool Complete => Use != Use.Land && Remaining == 0;
}

// Daily station inputs are derived from occupied buildings, including those
// sold to other owners. Nothing mutates the shared map or another save slot.
internal sealed class District
{
    internal readonly Station Site;
    internal int Population, Jobs, Prosperity, Visitors, Developed, Level, Housing;
    internal Use Focus;
    internal readonly int[] Supply = new int[Estate.Catalog.Length];

    internal District(Station station)
    {
        Site = station;
        Population = station.Population;
        Jobs = station.Jobs;
        Prosperity = station.Prosperity;
    }

    internal static (int jobs, int prosperity, int visitors) Contribution(Use use, int occupancy) => use switch
    {
        Use.Office => (42 * occupancy, 0, 0),
        Use.Shop => (6 * occupancy, occupancy / 7, 0),
        Use.Mall => (32 * occupancy, occupancy / 3, 0),
        Use.Hotel => (8 * occupancy, 0, occupancy),
        Use.Refinery => (65 * occupancy, 0, 0),
        Use.Arcade => (36 * occupancy, occupancy / 2, 0),
        Use.Resort => (12 * occupancy, 0, 2 * occupancy),
        Use.Lab => (50 * occupancy, occupancy / 4, 0),
        _ => default
    };

    internal void Include(Plot plot)
    {
        if (!plot.Complete) return;
        int occ = plot.Occupancy;
        Developed++;
        Supply[(int)plot.Use]++;
        if (plot.Use == Use.Housing) Population += City.HomeSize * occ / 100;
        var effects = Contribution(plot.Use, occ);
        Jobs += effects.jobs;
        Prosperity += effects.prosperity;
        Visitors += effects.visitors;
    }
}

internal sealed class Estate
{
    // A–H retain their v10 IDs. I–L are appended only for free middle-row
    // cells, so track cells can never be bought or counted in the rent cap.
    // Reserve the planned junction before any track is built: changing service
    // or building another leg must never evict an existing property.
    private const int OriginalSlots = 8;
    private static readonly int[] ExtraStart = new int[Network.Stations.Length + 1];
    private static readonly bool[] LeftBranch = new bool[Network.Stations.Length];
    private static readonly int[] PlotStation;

    static Estate()
    {
        ExtraStart[0] = Network.Stations.Length * OriginalSlots;
        for (int i = 0; i < Network.Stations.Length; i++)
        {
            int branches = Math.Clamp(Network.Degree(i) - 2, 0, 2);
            ExtraStart[i + 1] = ExtraStart[i] + 4 - 2 * branches;
            if (branches != 1) continue;
            // The main pair occupies the center column. For a T junction
            // draw the third arm on the side of the most horizontal link.
            var origin = Network.Stations[i];
            int best = int.MinValue;
            foreach (var route in Network.Routes)
            {
                int other = route.Other(i);
                if (other < 0) continue;
                var end = Network.Stations[other];
                int score = Math.Abs(end.X - origin.X) - Math.Abs(end.Y - origin.Y);
                if (score <= best) continue;
                best = score;
                LeftBranch[i] = end.X < origin.X;
            }
        }
        PlotStation = new int[ExtraStart[Network.Stations.Length]];
        for (int i = 0; i < Network.Stations.Length; i++)
            for (int k = 0; k < Count(i); k++) PlotStation[PlotId(i, k)] = i;
    }

    internal static int PlotCount(int version) => version < 10 ? 40 : version == 10 ? ExtraStart[0] : PlotStation.Length;
    // In v13 a fully let hotel tops out at 19 × 400% - 5 = 71.
    internal static int MaxDailyRent(int version) => PlotCount(version) * (version < 13 ? 14 : 71);
    internal static int StationOf(int plot) => PlotStation[plot];
    internal static int Count(int station) => OriginalSlots + ExtraStart[station + 1] - ExtraStart[station];

    internal static int PlotId(int station, int slot)
    {
        if ((uint)slot >= Count(station)) throw Ledger.Invalid();
        return slot < OriginalSlots ? station * OriginalSlots + slot : ExtraStart[station] + slot - OriginalSlots;
    }

    // Row-major 5 × 3 grid. A–D are above, E–H below; I–L flank the station.
    internal static int Cell(int station, int slot)
    {
        int row = slot < 4 ? 0 : slot < OriginalSlots ? 2 : 1;
        int column = slot % 4;
        if (row == 1 && LeftBranch[station]) column += 2;
        return row * 5 + (column < 2 ? column : column + 1);
    }
    internal static readonly Project[] Catalog =
    {
        new("空地", 0, 0, 0, 0),
        new("住宅", 48, 1, 7, 2),
        new("办公楼", 80, 2, 12, 3),
        new("商业综合体", 96, 2, 18, 4),
        new("酒店", 120, 3, 19, 5),
        new("社区商铺", 38, 1, 7, 2),
        new("精炼厂", 126, 3, 18, 5),
        new("商贸双塔", 156, 3, 19, 5),
        new("星景酒店", 148, 3, 19, 5),
        new("实验室", 138, 2, 18, 4)
    };

    // Inner ring describes the transport network and rents, not a single
    // tenant market. Keep the original industries stable across city growth.
    private static (Use first, Use second) Market(int station) => station switch
    {
        0 or 4 or 9 => (Use.Housing, Use.Shop),
        1 or 5 or 7 or 8 => (Use.Office, Use.Housing),
        6 => (Use.Hotel, Use.Shop),
        _ => Network.Stations[station].Hub ? (Use.Office, Use.Mall) : (Use.Housing, Use.Shop)
    };

    internal static bool Recommended(int station, Use use)
    {
        var (first, second) = Market(station);
        return use == first || use == second || Specialty.At(station)?.Project == use;
    }

    internal static bool CommercialCenter(int station) => Market(station).second == Use.Mall;

    internal static string Guidance(int station)
    {
        var spec = Specialty.At(station);
        var (first, second) = Market(station);
        string Short(Use use) => use switch
        {
            Use.Office => Tr("办公"), Use.Mall => Tr("综合体"), Use.Shop => Tr("商铺"), _ => Catalog[(int)use].Name
        };
        string local = Short(first) + " / " + Short(second);
        string projects = spec == null ? local : Short(spec.Project) + " / " + local;
        return Fmt($"{spec?.Name ?? Network.Stations[station].Industry} · 宜建 {projects}");
    }
    internal readonly Plot[] Plots = new Plot[PlotStation.Length];
    internal readonly int[] Index = new int[Network.Stations.Length];
    internal readonly Cities Region;
    internal int LastDay, LastRent;
    internal long TotalRent;

    internal Estate(bool classic = false) : this(new Cities(classic)) { }

    private Estate(Cities region)
    {
        Region = region;
        for (int i = 0; i < Plots.Length; i++) Plots[i] = new Plot();
        for (int i = 0; i < Index.Length; i++) Index[i] = 100;
    }

    internal Estate Copy()
    {
        var copy = new Estate(Region.Copy()) { LastDay = LastDay, LastRent = LastRent, TotalRent = TotalRent };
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
        for (int i = 0; i < areas.Length; i++) areas[i] = new District(Region.Towns[i].Site);
        for (int i = 0; i < Plots.Length; i++) areas[PlotStation[i]].Include(Plots[i]);
        for (int i = 0; i < areas.Length; i++) Region.Towns[i].Apply(areas[i], i);
        return areas;
    }

    internal int LandPrice(int station)
    {
        var town = Region.Towns[station];
        return (town.Site.LandPrice * Index[station] * town.Premium() + 5000) / 10000;
    }

    internal int Value(int id)
    {
        var p = Plots[id];
        int land = LandPrice(PlotStation[id]);
        return land + (p.Complete ? p.Project.Cost * (55 + p.Occupancy / 2) / 100 : 0);
    }

    internal int Sale(int id) => Value(id) * 85 / 100;

    internal const int BaseRentRate = 100;

    internal int MaxRentRate(int station)
    {
        var location = Region.Towns[station].Site;
        return BaseRentRate + (location.Zone switch
        {
            "内环" => Math.Min(300, 90 + location.LandPrice),
            "副中心" => 140,
            "近郊" => 95,
            _ => 65
        });
    }

    // Only actual local arrivals and departures build service history and strength.
    // The city must also become more prosperous or attract more residents.
    internal int RentRate(int station)
    {
        var town = Region.Towns[station];
        var location = town.Site;
        int maturity = Math.Clamp((town.ServiceDays - 7) * 2, 0, 100);
        if (maturity == 0 || town.Strength == 0) return BaseRentRate;
        int populationGrowth = Math.Max(0, town.Residents - location.Population) * 50 / location.Population;
        int prosperityGrowth = Math.Max(0, town.Prosperity - location.Prosperity) * 2;
        int growth = Math.Min(100, populationGrowth + prosperityGrowth);
        return BaseRentRate + (MaxRentRate(station) - BaseRentRate) * maturity * growth * town.Strength / 1000000;
    }

    internal int DistrictRent(int station)
    {
        int value = 0;
        int rate = RentRate(station);
        for (int slot = 0; slot < Count(station); slot++)
        {
            var plot = Plots[PlotId(station, slot)];
            if (plot.Owned && plot.Complete) value += plot.Project.NetAt(plot.Occupancy, rate);
        }
        return value;
    }

    internal int Rent
    {
        get
        {
            int value = 0;
            for (int station = 0; station < Index.Length; station++) value += DistrictRent(station);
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
        LastRent = traffic.Rent;
        TotalRent = checked(TotalRent + LastRent);
        for (int i = 0; i < Index.Length; i++)
        {
            var area = traffic.Areas[i];
            var stop = traffic.Stops[i];
            int riders = traffic.Dispatch ? stop.Entries + stop.Exits : 0;
            int access = traffic.Dispatch ? stop.Access : 0;
            int occupied = 0;
            int completed = 0;
            var supply = (int[])area.Supply.Clone();
            for (int k = 0; k < Count(i); k++)
            {
                var plot = Plots[PlotId(i, k)];
                if (plot.Remaining == 1) supply[(int)plot.Use]++;
            }
            for (int k = 0; k < Count(i); k++)
            {
                Plot plot = Plots[PlotId(i, k)];
                if (plot.Use == Use.Land) continue;
                if (plot.Remaining > 0 && --plot.Remaining > 0) continue;
                bool specialized = plot.Use > Use.Shop;
                int draw = plot.Use switch
                {
                    Use.Refinery => area.Jobs / 640 + (traffic.Dispatch ? stop.Commuters / 4 : 0),
                    Use.Arcade => area.Population / 920 + (traffic.Dispatch ? stop.Shoppers / 3 : 0),
                    Use.Resort => area.Prosperity / 3 + (traffic.Dispatch ? stop.Tourists / 2 : 0),
                    Use.Lab => area.Population / 790 + (traffic.Dispatch ? stop.ReachableResidents / 800 : 0),
                    Use.Housing => area.Jobs / 800 + (traffic.Dispatch ? stop.ReachableJobs / 700 : 0),
                    Use.Office => area.Population / 800 + (traffic.Dispatch ? stop.ReachableResidents / 700 : 0),
                    Use.Shop => area.Population / 500 + riders / 6,
                    Use.Mall => area.Population / 1200 + riders / 5,
                    _ => area.Prosperity / 5 + (traffic.Dispatch ? stop.Exits / 3 : 0) + (i == 6 ? 18 : 0)
                };
                bool feeder = traffic.Dispatch && stop.Active && (stop.Facilities & Facility.Feeder) != 0 &&
                    (plot.Use == Use.Housing || plot.Use == Use.Office);
                if (specialized && traffic.Dispatch && stop.Active && (stop.Facilities & Facility.Special) != 0) draw += 15;
                int others = supply[(int)plot.Use] - 1;
                int municipal = Math.Min(20, 2 * Region.Towns[i].Supply(plot.Use));
                int competition = 14 * others + municipal;
                bool local = plot.Use == Use.Housing || plot.Use == Use.Shop;
                bool suited = Recommended(i, plot.Use);
                bool businessHotel = plot.Use == Use.Hotel && CommercialCenter(i);
                if (specialized) competition /= 2;
                else if (suited && local)
                    competition = (Network.Stations[i].Hub ? 4 * others : 14 * others / 8) + municipal;
                else if (suited || businessHotel) competition /= 8;
                // Location sets a ceiling even when the entire network is reachable.
                int ceiling = suited ? 100 : businessHotel ? 96 : local ? 69 : 42;
                // Neighborhood stores complement, but cannot replace, the
                // residential base at the more competitive inner-ring sites.
                if (plot.Use == Use.Shop && Network.Stations[i].Hub && Market(i).first == Use.Housing) ceiling = 78;
                if (suited || businessHotel) draw += local ? 54 : 18;
                if (riders == 0 && local) ceiling = Math.Min(ceiling, 50);
                if (traffic.Dispatch && stop.Fast) draw += 12;
                int demand = Math.Min(ceiling, 12 + draw + access + riders / 7);
                if (feeder) demand = Math.Min(100, demand + 15);
                // Split the available local market across all finished lots,
                // including sales and simultaneous openings. Empty homes can
                // attract residents before they can earn full rent.
                if (!Region.Classic && plot.Use == Use.Housing)
                    demand = Math.Min(demand, area.Population * 100 / (City.HomeSize * supply[(int)plot.Use]));
                if (!Region.Classic && plot.Use == Use.Shop)
                    demand = Math.Min(demand, area.Population / (15 * supply[(int)plot.Use]) + riders / 3);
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

    internal void Read(string totals, string prices, int day, int count, int version)
    {
        var head = totals.Split(',');
        var indices = prices.Split(',');
        if (head.Length != 3 || indices.Length != count) throw Ledger.Invalid();
        LastDay = Ledger.Number(head[0]);
        LastRent = Ledger.Number(head[1]);
        int maxRent = MaxDailyRent(version);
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
        if ((uint)id >= PlotCount(version)) throw Ledger.Invalid();
        if (version < 10)
        {
            if (use > 4) throw Ledger.Invalid();
            id = PlotId(id / 4, id % 4);
        }
        if (use >= Catalog.Length || (use > (int)Use.Shop && (version < 14 || !Specialty.Available(PlotStation[id], (Use)use))) ||
            Plots[id].Owned || Plots[id].Complete)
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
