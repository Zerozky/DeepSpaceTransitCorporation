using System;
using System.Collections.Generic;

namespace DeepSpaceTransit;

// Municipal stock excludes player-developable parcels. Only the
// resident count includes tenants of those parcels, including migrated saves.
internal sealed class City
{
    internal const int HomeSize = 3200, ResidentsPerBuilding = 4000, CommuterMarket = 1000;
    internal readonly Station Site;
    internal int Residents, Jobs, Prosperity, ServiceDays, Disconnected, Strength;
    internal int Homes, Offices, Shops, Hotels, Remaining;
    internal Use Construction;
    internal int Buildings => Homes + Offices + Shops + Hotels;
    internal int BuildingLimit => Site.Classic ? Cities.MaxBuildings :
        Math.Max(Buildings, Math.Min(Cities.MaxBuildings, (Residents == 0 ? Site.Population : Residents) / ResidentsPerBuilding));
    internal int Supply(Use use) => use switch
    {
        Use.Housing => Homes, Use.Office => Offices, Use.Mall or Use.Shop => Shops, Use.Hotel => Hotels, _ => 0
    };

    internal City(Station station)
    {
        Site = station;
        Jobs = station.Jobs;
        Prosperity = station.Prosperity;
    }

    internal City Copy() => (City)MemberwiseClone();

    internal int HousingCapacity(int id, int residences)
    {
        int baseline = Site.Population;
        if (Site.Classic && id < Network.LegacyPopulation.Length)
            baseline = Math.Max(baseline, Network.LegacyPopulation[id]);
        return Math.Min(Cities.MaxResidents, baseline * 11 / 10 + 500 + Homes * 6000 + residences * HomeSize);
    }

    internal void Apply(District area, int id)
    {
        if (Residents != 0) area.Population = Residents;
        area.Jobs += Jobs - Site.Jobs;
        area.Prosperity += Prosperity - Site.Prosperity;
        area.Visitors += Hotels * Strength / 2;
        area.Housing = HousingCapacity(id, area.Supply[(int)Use.Housing]);
        // Original character remains until a new industry has a substantial presence.
        int best = 2;
        for (int k = 1; k <= 4; k++)
        {
            int size = Supply((Use)k) + area.Supply[k];
            if (size <= best) continue;
            best = size;
            area.Focus = (Use)k;
        }
        area.Level = Cities.Level(area.Population, area.Jobs, area.Prosperity);
    }

    internal int Premium()
    {
        if (Residents == 0) return 100;
        int growth = (Residents - Site.Population) * 35 / Site.Population;
        return Math.Clamp(100 + growth + (Prosperity - Site.Prosperity) / 2, 80, 260);
    }

    internal void Build(Use project)
    {
        Construction = project;
        Remaining = project == Use.Housing ? 4 : project == Use.Hotel ? 7 : 5;
    }

    // Actual workers arriving here can support additional local jobs. Never
    // count every remote resident as available to every connected district.
    internal int Workforce(StationFlow stop) => Residents * 4 / 5 + Math.Min(14000, stop.Commuters * 16);

    internal void Develop(District area, StationFlow stop, bool active)
    {
        if (Remaining > 0)
        {
            if (--Remaining != 0) return;
            switch (Construction)
            {
                case Use.Housing: Homes++; break;
                case Use.Office: Offices++; break;
                case Use.Mall: Shops++; break;
                case Use.Hotel: Hotels++; break;
            }
            Construction = Use.Land;
            return;
        }
        if (!active || Strength < 38 || ServiceDays % 7 != 0 || Buildings >= BuildingLimit) return;
        // Review unmet demand once per service week. Player and commercial
        // holdings already supplying the market reduce the case for new supply.
        int demand = 0;
        Use choice = Use.Land;
        void Consider(Use use, int score)
        {
            if (score > demand) { demand = score; choice = use; }
        }
        // A six-thousand-person municipal estate needs a substantial town.
        if (Site.Classic || Homes < Residents / (4 * ResidentsPerBuilding))
            Consider(Use.Housing, 100 * Residents / area.Housing - 75);
        Consider(Use.Office, Math.Min(45, (Workforce(stop) - area.Jobs) / 260) - Offices);
        Consider(Use.Mall, Math.Min(45, stop.Shoppers / 2 + Residents / 2000) - 12 * (Shops + area.Supply[3]));
        Consider(Use.Hotel, Math.Min(45, stop.Tourists * 2) - 12 * (Hotels + area.Supply[4]));
        if (choice != Use.Land) Build(choice);
    }
}

internal sealed class CityChange
{
    internal readonly int Day;
    internal readonly int[] Population, Internal, Jobs, Prosperity;

    internal CityChange(int day)
    {
        Day = day;
        int count = Network.Stations.Length;
        Population = new int[count];
        Internal = new int[count];
        Jobs = new int[count];
        Prosperity = new int[count];
    }
}

// Signals use endpoints only. Through riders and people changing ships
// are neither visitors nor residents looking for work at this station.
internal readonly struct Outlook
{
    internal readonly bool Active;
    internal readonly int Potential, Completion, Access, Price, Score, JobsLimit, TransportLimit, Target;
    // Congestion limits new opportunities, without evicting existing residents
    // or eliminating existing jobs solely because a service was oversubscribed.
    internal int GrowthPercent => Math.Clamp((Completion - 20) * 100 / 60, 0, 100);
    internal Outlook(Traffic plan, int id, int price, District area)
    {
        var stop = plan.Stops[id];
        var station = area.Site;
        Active = plan.Dispatch && stop.Active && stop.Entries + stop.Exits > 0;
        Completion = Active ? (stop.Entries + stop.Exits) * 100 / Math.Max(1, stop.Requests) : 0;
        Access = Active ? Math.Min(35, stop.ReachableJobs / 8000 + stop.Access / 3) : 0;
        Price = Math.Clamp((price - 95) / 12, -6, 16);
        int appeal = area.Prosperity / 8 + Math.Min(12, area.Jobs * 12 / area.Population);
        Potential = Active ? (station.Hub ? 22 : 0) + (stop.Fast ? 18 : 0) : 0;
        Score = Active ? Math.Clamp(Completion * 2 / 5 + Access + appeal - Price + Potential / 2, 0, 100) : 0;
        JobsLimit = Math.Max(station.Population * 3 / 4, area.Jobs * 3 / 2 + (Active ? stop.ReachableJobs / 2 : 0));
        TransportLimit = station.Population + (Active ? (stop.Entries + stop.Exits) * (56 + Potential) : 0);
        // A tiny station cannot generate big passenger counts before people
        // move in. Give served residences credit for actual commuting access.
        if (Active && !station.Classic)
            TransportLimit += Math.Min(stop.ReachableJobs / 4, area.Supply[(int)Use.Housing] * City.HomeSize);
        Target = Math.Min(area.Housing, Math.Min(JobsLimit, TransportLimit));
    }
}

internal sealed partial class Traffic
{
    // Use scheduled calls, not physical tracks or the residual network after
    // allocation. A full ship connects its stops, but not the cities it skips.
    internal int[] ServiceAreas()
    {
        var group = new int[Stops.Length];
        for (int i = 0; i < group.Length; i++) group[i] = i;
        if (!Dispatch) return group;
        foreach (var ride in rides)
        {
            int a = group[ride.A], b = group[ride.B];
            if (a == b) continue;
            for (int i = 0; i < group.Length; i++)
                if (group[i] == b) group[i] = a;
        }
        return group;
    }
}

internal sealed partial class Cities
{
    internal const int MaxResidents = 120000, MaxBuildings = 30, SystemLimit = 3200000;

    // Already settled legacy towns can start below the new baseline.
    private int PopulationFloor(int id, bool legacy)
    {
        int current = Towns[id].Site.Population;
        if (!Classic || id >= Network.LegacyPopulation.Length) return current * 3 / 4;
        int old = Network.LegacyPopulation[id];
        return (legacy ? old : Math.Min(old, current)) * 3 / 4;
    }

    private int JobsFloor(int id, bool legacy)
    {
        int current = Towns[id].Site.Jobs;
        if (!Classic || id >= Network.LegacyJobs.Length) return current * 3 / 4;
        int old = Network.LegacyJobs[id];
        return (legacy ? old : Math.Min(old, current)) * 3 / 4;
    }
    internal static readonly Words.Names Titles = new(new[] { "", "边境聚落", "小型空间站", "区域城镇", "星际都市", "核心都市", "超级都会" });
    internal static readonly int[] People = { 0, 0, 3000, 8000, 20000, 50000, 100000 };
    internal static readonly int[] Employment = { 0, 0, 1000, 3000, 8000, 20000, 40000 };
    internal static readonly int[] Wealth = { 0, 0, 25, 40, 60, 85, 110 };
    internal readonly City[] Towns = new City[Network.Stations.Length];
    internal readonly List<CityChange> Week = new();

    internal readonly bool Classic;

    internal Cities(bool classic = false)
    {
        Classic = classic;
        var sites = classic ? Network.ClassicStations : Network.Stations;
        for (int i = 0; i < Towns.Length; i++) Towns[i] = new City(sites[i]);
    }

    internal Cities Copy()
    {
        var copy = new Cities(Classic);
        for (int i = 0; i < Towns.Length; i++) copy.Towns[i] = Towns[i].Copy();
        copy.Week.AddRange(Week); // Published changes are immutable.
        return copy;
    }

    internal static int Level(int residents, int jobs, int prosperity)
    {
        int level = 1;
        for (int i = 2; i < Titles.Length; i++)
            if (residents >= People[i] && jobs >= Employment[i] && prosperity >= Wealth[i]) level = i;
        return level;
    }

    internal (int population, int moves, int jobs, int prosperity) Trend(int id)
    {
        int population = 0, moves = 0, jobs = 0, prosperity = 0;
        foreach (var change in Week)
        {
            population += change.Population[id];
            moves += change.Internal[id];
            jobs += change.Jobs[id];
            prosperity += change.Prosperity[id];
        }
        return (population, moves, jobs, prosperity);
    }

    internal void Advance(Estate land, Traffic plan, int day)
    {
        // Finish player projects first. Compute every city's bid against the
        // same morning traffic before matching any moves between stations.
        var supply = land.Snapshot();
        var change = new CityChange(day);
        var bids = new int[Towns.Length];
        int total = 0, openings = 0;
        for (int i = 0; i < Towns.Length; i++)
        {
            var town = Towns[i];
            var area = supply[i];
            var station = town.Site;
            var stop = plan.Stops[i];
            int population = town.Residents = plan.Areas[i].Population;
            area.Population = population;
            total += population;
            var signal = new Outlook(plan, i, land.LandPrice(i), area);
            if (signal.Active)
            {
                town.Disconnected = 0;
                town.ServiceDays = Math.Min(1000000, town.ServiceDays + 1);
                town.Strength = (town.Strength * 4 + signal.Score + 2) / 5;
            }
            else
            {
                if (town.ServiceDays == 0) continue;
                town.Disconnected = Math.Min(365, town.Disconnected + 1);
                town.Develop(area, stop, false);
                if (town.Disconnected <= 3) continue;
                town.Strength = Math.Max(0, town.Strength - 8);
            }

            int floor = Math.Min(population, station.Population * 3 / 4);
            int goal = signal.Active ? signal.Target : floor;
            if (signal.Active && town.ServiceDays <= 3)
            {
                // Early move-ins are possible when a residence opens.
                if (area.Supply[1] == 0) continue;
            }
            else
            {
                int potential = station.Jobs + signal.Potential * 250 + town.Offices * 4800 + town.Shops * 1100 + town.Hotels * 800;
                int workers = town.Workforce(stop) - (area.Jobs - town.Jobs);
                int jobs = signal.Active ? Math.Min(potential, Math.Max(station.Jobs, workers)) : station.Jobs * 3 / 4;
                int commerce = signal.Active ? Math.Min(58, stop.Exits / 12 + town.Shops * 3) : -20;
                int vitality = Math.Clamp(station.Prosperity + signal.Potential / 2 + commerce - (signal.Active ? (100 - signal.Completion) / 5 : 0), 10, 160);
                town.Jobs += Math.Clamp(Math.Min(120000, jobs) - town.Jobs, -100, (140 + signal.Potential * 3) * signal.GrowthPercent / 100);
                town.Prosperity += Math.Sign(vitality - town.Prosperity);
            }
            if (signal.Active) town.Develop(area, stop, true);
            int homes = area.Supply[(int)Use.Housing];
            int score = town.ServiceDays <= 3 || (!Classic && homes > 0) ? signal.Score : town.Strength;
            int pace = 8 + population / 220;
            if (!signal.Active || score < 34 || goal < population)
                bids[i] = -Math.Min(population - floor, pace);
            else if (score >= 48 && signal.GrowthPercent > 0)
            {
                // Keep attracting tenants after opening night. Only unfilled
                // residential capacity with reachable jobs earns faster growth.
                int vacancies = Math.Max(0, Math.Min(goal, station.Population + homes * City.HomeSize) - population);
                int opening = Classic ? Math.Max(0, homes - plan.Areas[i].Supply[(int)Use.Housing]) * 180 :
                    Math.Min(Math.Min(480, homes * 260), vacancies / 6);
                openings += opening * signal.GrowthPercent / 100;
                int growth = (pace + signal.Potential * 2 + score / 3 + opening) * (MaxResidents - population) / MaxResidents;
                bids[i] = Math.Min(goal - population, Math.Max(1, growth * signal.GrowthPercent / 100));
            }
        }

        int unmet = MatchMoves(bids, change.Internal, plan.ServiceAreas());
        int outside = Math.Min(unmet, Math.Min(Math.Max(0, SystemLimit - total), plan.Dispatch ? 35 + plan.Trips / 7 + openings : 0));
        for (int i = 0; i < Towns.Length; i++)
        {
            int moved = change.Internal[i];
            int external = bids[i] < 0 ? -((-bids[i] + moved + 1) / 2) :
                Share(bids[i], ref unmet, ref outside);
            change.Population[i] = moved + external;
            Towns[i].Residents += change.Population[i];
        }
        var final = land.Snapshot();
        for (int i = 0; i < Towns.Length; i++)
        {
            change.Jobs[i] = final[i].Jobs - plan.Areas[i].Jobs;
            change.Prosperity[i] = final[i].Prosperity - plan.Areas[i].Prosperity;
        }
        Week.RemoveAll(d => d.Day <= day - 7);
        Week.Add(change);
    }

    internal int MatchMoves(int[] bids, int[] moves, int[] group)
    {
        // Match forced departures inside each connected network first.
        for (int root = 0; root < group.Length; root++)
        {
            if (group[root] != root) continue;
            int arrivals = 0, departures = 0;
            for (int i = 0; i < group.Length; i++)
                if (group[i] == root)
                {
                    if (bids[i] > 0) arrivals += bids[i];
                    else departures -= bids[i];
                }
            int from = Math.Min(arrivals, departures), to = from;
            if (from == 0) continue;
            for (int i = 0; i < group.Length; i++)
            {
                if (group[i] != root) continue;
                if (bids[i] < 0) moves[i] = -Share(-bids[i], ref departures, ref from);
                if (bids[i] > 0)
                {
                    moves[i] = Share(bids[i], ref arrivals, ref to);
                    bids[i] -= moves[i];
                }
            }
        }
        // Only unfilled vacancies can attract voluntary movers. Rank both
        // ends by strength, using station ID only to break ties.
        var order = new int[Towns.Length];
        int count = 0;
        for (int i = 0; i < Towns.Length; i++)
            if (Towns[i].ServiceDays >= 7 && Towns[i].Disconnected == 0 && bids[i] >= 0)
                order[count++] = i;
        Array.Sort(order, 0, count, Comparer<int>.Create((a, b) =>
            Towns[a].Strength == Towns[b].Strength ? a.CompareTo(b) : Towns[a].Strength.CompareTo(Towns[b].Strength)));
        for (int k = 0; k < count; k++)
        {
            int i = order[k];
            // Do not cancel an entire town's move-in bid for one voluntary departure.
            if (moves[i] != 0 || (!Classic && bids[i] > 0)) continue;
            var c = Towns[i];
            int budget = Math.Min(c.Residents / 800, Math.Max(0, c.Residents - c.Site.Population * 3 / 4));
            for (int j = count - 1; j > k && budget > 0; j--)
            {
                int dest = order[j];
                if (Towns[dest].Strength - c.Strength < 15) break;
                if (group[i] != group[dest]) continue;
                int n = Math.Min(budget, bids[dest]);
                if (n == 0) continue;
                bids[i] = 0;
                bids[dest] -= n;
                moves[i] -= n;
                moves[dest] += n;
                budget -= n;
            }
        }
        int remaining = 0;
        foreach (int bid in bids) remaining += Math.Max(0, bid);
        return remaining;
    }

    private static int Share(int weight, ref int total, ref int budget)
    {
        if (total == 0) return 0;
        int amount = (weight * budget + total / 2) / total;
        total -= weight;
        budget -= amount;
        return amount;
    }
}
