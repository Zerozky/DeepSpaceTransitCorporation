using System.Globalization;

namespace DeepSpaceTransit;

// Formats 1-13 do not store the paid rates. These parameters belong to the file
// format. New pricing requires a new format or explicit receipts in new reports.
internal static class HistoricalRules
{
    private static readonly (int Rate, int Expenses)[] Tariffs =
    {
        (16, 6), (24, 10), (36, 15), (21, 10), (12, 5),
        (18, 9), (26, 13), (29, 12), (32, 14), (19, 9),
        (17, 7), (22, 10), (26, 11), (30, 13), (14, 7)
    };
    private static (int Rate, int Expenses) Tariff(int id) => id < Tariffs.Length ? Tariffs[id] : (18, 7);
    private static readonly int[] Fares = { 70, 85, 100, 120, 150 };
    internal static int FareCount => Fares.Length;
    private static int Premium(int rate, int factor) => (rate * factor + 50) / 100;
    private static int Rate((int Rate, int Expenses) route, int fare) => Premium(route.Rate, Fares[fare]);
    internal static int TicketPrice(int id, int tier, int kind) =>
        Premium(Rate(Tariff(id), tier), kind switch { 0 => 100, 1 => 120, _ => 160 });
    internal static int Seats(int frequency, int grade = 1) =>
        Premium(frequency switch { 0 => 64, 1 => 112, _ => 176 },
            grade switch { 2 => 180, 3 => 300, 4 => 450, _ => 100 });

    // Migrating a company retains previous daily reports and lifetime counters.
    // Only v9 and later may include the expanded service capacities.
    internal static int Capacity(int version, int grade, int frequency = 2, bool fleet = true)
    {
        int legacy = Seats(fleet ? 2 : frequency, grade);
        if (version < 9) return legacy;
        if (version < 13)
        {
            int shuttle = Premium(fleet ? 176 : frequency switch { 0 => 64, 1 => 112, _ => 176 },
                grade switch { 2 => 180, 3 => 600, 4 => 4000, _ => 100 });
            int slots = grade switch { 1 => 4, 2 => 10, 3 => 24, 4 => 64, _ => 0 };
            return shuttle + (fleet ? slots * 320 : 0);
        }
        return fleet ? Traffic.MaxCapacity(grade) : Traffic.Seats(frequency, grade);
    }

    private static int Extra(int cost, int grade) =>
        Premium(cost, grade switch { 2 => 35, 3 => 85, 4 => 175, _ => 0 });
    private static int OperatingCost((int Rate, int Expenses) route, int frequency, int grade) =>
        Premium(route.Expenses, frequency switch { 0 => 55, 1 => 100, _ => 155 }) + Extra(route.Expenses, grade);
    private static int ManualCost((int Rate, int Expenses) route, int grade) =>
        (route.Expenses + 3) / 4 + Extra(route.Expenses, grade);

    internal static int MaxOperatingCost(int grade)
    {
        int total = 0;
        for (int i = 0; i < Network.Routes.Length; i++) total += OperatingCost(Tariff(i), 2, grade);
        return total;
    }

    // Up to v14 each vessel had a flat fee. The v15 bounds include flown seats.
    // Every leg takes at least two minutes, so in an hour there are at most
    // 30 legs, even with multiple departures. Longer trips run once.
    private static readonly int[] FlatFees = { 2, 4, 7, 10, 16, 22 };
    private static readonly int[] FlownFees = { 43, 81, 160, 113, 109, 327 };
    internal static bool ValidShipLoss(int version, Vessel ship) =>
        ship.Earnings >= -(long)(version < 15 ? FlatFees : FlownFees)[ship.Model] * ship.Days;

    internal static long FleetLimit(int version, int nextShip) =>
        (version < 15 ? 22L : 327L) * (version < 11 ? Fleet.LegacyMaxShips :
            System.Math.Max(Fleet.LegacyMaxShips, nextShip - 1));

    internal sealed class ReportLine
    {
        internal readonly int Frequency, Riders, Grade, Fare, Express, Limited, Rate, Cost, Revenue;
        internal readonly bool Manual;
        internal readonly FareMix Mix;
        internal int Net => Revenue - Cost;

        internal ReportLine(int id, int frequency, int riders, int grade, int fare, int express, int limited, bool manual, FareMix mix = null)
        {
            Mix = mix;
            Frequency = frequency;
            Riders = riders;
            Grade = grade;
            Fare = fare;
            Express = express;
            Limited = limited;
            Manual = manual;
            var route = Tariff(id);
            Rate = HistoricalRules.Rate(route, fare);
            Cost = manual ? ManualCost(route, grade) : OperatingCost(route, frequency, grade);
            Revenue = ((riders - express - limited) * Rate + express * Premium(Rate, 120) +
                limited * Premium(Rate, 160) + (mix?.Adjustment(id, fare, riders, express, limited) ?? 0) + 50) / 100;
        }
    }

    internal static void ReadLine(Service[] lines, int id, string[] fields, int day, int version)
    {
        if ((version < 10 && id >= Tariffs.Length) || (uint)id >= lines.Length || lines[id].Built) throw Ledger.Invalid();
        Service line = lines[id];
        line.Opened = Ledger.Number(fields[1]);
        line.Running = fields[2] switch { "1" => true, "0" => false, _ => throw Ledger.Invalid() };
        line.Last = Ledger.Number(fields[3]);
        line.Count = Ledger.Number(fields[4]);
        if (line.Opened < 1 || line.Opened > day || line.Last > day ||
            (line.Count == 0 ? line.Last != 0 : line.Last < line.Opened || line.Count > line.Last - line.Opened + 1))
            throw Ledger.Invalid();
        if (version == 1)
        {
            line.Earnings = 10L * line.Count;
            return;
        }
        var route = Tariff(id);
        if (!long.TryParse(fields[5], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out line.Earnings))
            throw Ledger.Invalid();
        if (version == 2)
        {
            if (line.Earnings != (long)(route.Rate - route.Expenses) * line.Count) throw Ledger.Invalid();
            return;
        }
        if (version >= 6)
        {
            line.Grade = Ledger.Number(fields[9]);
            line.Fare = Ledger.Number(fields[10]);
            line.Remaining = Ledger.Number(fields[11]);
            if (line.Grade < 1 || line.Grade > 4 || line.Fare >= FareCount ||
                line.Remaining > Infrastructure.Nights(line.Grade)) throw Ledger.Invalid();
        }
        line.Frequency = Ledger.Number(fields[6]);
        line.LastRiders = fields[7] == "-1" ? -1 : Ledger.Number(fields[7]);
        int capacity = Capacity(version, line.Grade);
        if (line.Frequency > (version >= 11 ? Service.FleetOnly : 2) || line.LastRiders > capacity ||
            !int.TryParse(fields[8], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out line.LastNet))
            throw Ledger.Invalid();
        // A migrated line has no passenger count until the first v0.3 settlement.
        if (line.LastRiders < 0)
        {
            if (line.LastNet != 0 || line.Earnings != (long)(route.Rate - route.Expenses) * line.Count) throw Ledger.Invalid();
            return;
        }
        int revenue = (line.LastRiders * route.Rate + 50) / 100;
        // The last trip may still be a v0.3/v0.4 reduced service after migration.
        bool possible = line.LastRiders <= Seats(0) &&
                        line.LastNet == revenue - (route.Expenses * 70 + 50) / 100;
        for (int g = 1; g <= line.Grade && !possible; g++)
            for (int fare = version >= 6 ? 0 : 2; fare <= (version >= 6 ? 4 : 2); fare++)
                for (int f = 0; f <= 2; f++)
                {
                    if (line.LastRiders > Capacity(version, g, f, false)) continue;
                    int receipts = (line.LastRiders * Rate(route, fare) + 50) / 100;
                    if (line.LastNet == receipts - OperatingCost(route, f, g)) possible = true;
                }
        if (version >= 7)
        {
            // The daily snapshots validate the exact service mix. For older
            // runs outside the window, bound the possible weighted receipt.
            int maxRate = Premium(Rate(route, 4), 160);
            int minRate = Rate(route, 0);
            possible |= line.LastNet >= (minRate * line.LastRiders + 50) / 100 - OperatingCost(route, 2, line.Grade) &&
                line.LastNet <= (maxRate * line.LastRiders + 50) / 100 - ManualCost(route, 1);
        }
        long earlier = line.Count - 1L;
        int maxRevenue = version >= 6 ? (capacity * Rate(route, 4) + 50) / 100 : 2 * route.Rate;
        if (version >= 7) maxRevenue = (capacity * Premium(Rate(route, 4), 160) + 50) / 100;
        if (!possible || earlier < 0 || line.Earnings < line.LastNet - earlier * OperatingCost(route, 2, line.Grade) ||
            line.Earnings > line.LastNet + earlier * maxRevenue) throw Ledger.Invalid();
    }
}
