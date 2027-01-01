using System;
using System.Linq;
using DeepSpaceTransit;

// Same starting assets in every run. No game account or external save required.
internal static class EconomyReplay
{
    internal static void Run()
    {
        foreach (var scenario in new[] { "starter", "extra", "housing", "hub", "branch", "excess" })
        {
            var s = Ledger.Decode(1, null);
            int capital = 0;
            void Invest(Investment order)
            {
                capital += order.Cost;
                order.Apply(s, false);
            }
            if (scenario is "hub" or "branch")
            {
                var route = Itinerary.NewLine(s.Fleet);
                route.Path = scenario == "hub" ? new[] { 1, 0, 2, 3 } : new[] { 0, 4, 10, 11, 12, 13, 14 };
                Invest(Investment.OpenItinerary(s, 1, route));
                Invest(Investment.Purchase(s, 1, 1, 1, 0, 2));
                s.Equipment[0] = Facility.Gates;
                capital += Infrastructure.Facilities.Single(i => i.Kind == Facility.Gates).Price;
            }
            else
            {
                Invest(Investment.FirstService(s, 1));
                if (scenario == "extra") Invest(Investment.Purchase(s, 1, 0, 1, 0));
                if (scenario == "excess") Invest(Investment.Purchase(s, 1, 5, 1, 0, 2));
            }
            if (scenario == "housing")
            {
                var p = s.Land.Plots[0];
                capital += s.Land.Value(0);
                p.Owned = true;
                p.Use = Use.Housing;
                p.Remaining = p.Project.Nights;
                capital += p.Project.Cost;
            }
            int paid = 0, back = 0, stopped = 0, tickets = 0, rent = 0, fleet = 0, fixedCosts = 0;
            for (int day = 1; day <= 90; day++)
            {
                var before = new Traffic(s, day);
                var d = DailySimulation.Advance(s, day);
                if (d.Paid != before.Payout || d.Paid < 0 || d.Retail != 0) throw new Exception(scenario);
                string record = s.Encode();
                s = Ledger.Decode(day, record);
                if (DailySimulation.Advance(s, day) != null || s.Encode() != record) throw new Exception("Settlement " + scenario);
                paid += d.Paid;
                tickets += d.Revenue;
                fleet += d.FleetCost;
                fixedCosts += d.Expenses + d.Maintenance;
                rent += d.Rent;
                if (d.Shortfall > 0) stopped++;
                if (back == 0 && paid >= capital) back = day;
                if (day is 30 or 90)
                    Console.WriteLine($"{scenario} day={day} capital={capital} tickets={tickets} fleet={fleet} network={fixedCosts} rent={rent} net={paid} payback={back} halted={stopped}");
            }
        }
    }
}
