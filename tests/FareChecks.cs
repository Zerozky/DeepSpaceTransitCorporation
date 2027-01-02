using System;
using System.Linq;
using System.Text.RegularExpressions;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckFares(Action sleep, Action save, Action restore)
    {
        const int day = 2;
        Reset(day, 5000);
        var state = Ledger.Decode(day, LegacyTracks.Empty);
        Investment.OpenItinerary(state, day, new Itinerary { Name = "A", Path = new[] { 1, 0, 2, 3 } }).Apply(state, false);
        Investment.Purchase(state, day, 2, 1, 0).Apply(state, false);
        var roster = new ClassRoster(state, day, 1);
        var baseline = new Traffic(state, day);
        roster.SetPrice(0, 0);
        var discount = roster.Quote().Result;
        roster.SetPrice(0, 4);
        var premium = roster.Quote().Result;
        Console.WriteLine($"PRICE demand {discount.Demand}/{baseline.Demand}/{premium.Demand} riders {discount.Trips}/{baseline.Trips}/{premium.Trips}");
        Check(discount.Demand > baseline.Demand && baseline.Demand > premium.Demand &&
              discount.Trips >= baseline.Trips && baseline.Trips >= premium.Trips &&
              discount.Runs[0].Fares[0] < premium.Runs[0].Fares[0],
              "70%, 100% and 150% change demand and paid fares with fixed ships and track");
        roster.SetPrice(0, -1);
        Check(roster.Quote() == null && state.Encode().StartsWith("13|") &&
              Investment.RouteOptions(state, day, roster.Route.Edge(0)).Count <= 1,
              "no price controls in track upgrades; undo preserves vanilla v13 bytes");

        var older = Ledger.Decode(day, state.Encode());
        older.Lines[roster.Route.Edge(0)].Fare = 4;
        var inherited = new ClassRoster(older, day, 1);
        var oldRun = new Traffic(older, day).Runs.Single();
        inherited.SetPrice(1, 3);
        bool preserved = inherited.Tier(0) == -1 && inherited.Tier(1) == 3 && inherited.Tier(2) == -1 &&
                         inherited.Quote().Result.Runs.Single().Fares.SequenceEqual(oldRun.Fares);
        inherited.SetPrice(1, -1);
        Check(preserved && inherited.Quote() == null && oldRun.Fares[0] == HistoricalRules.TicketPrice(oldRun.Edges[0], 4, 0) &&
              oldRun.Fares[1] == HistoricalRules.TicketPrice(oldRun.Edges[1], 2, 0),
              "a v13 line can retain different prices per leg while another class is repriced");

        Investment.Configure(state, day, new Itinerary { Name = "B", Path = new[] { 1, 0 } }).Apply(state, false);
        Investment.Purchase(state, day, 1, 2, 0).Apply(state, false);
        Investment.Purchase(state, day, 0, 1, 1,
            span: ServiceSpan.Between(state.Fleet.Route(1), 0, 2)).Apply(state, false);
        Investment.Purchase(state, day, 0, 1, 2).Apply(state, false);
        string original = state.Encode();
        roster = new ClassRoster(state, day, 1);
        roster.SetPrice(0, 0);
        roster.SetPrice(1, 1);
        roster.SetPrice(2, 4);
        roster.Route.ToggleCall(1, 2);
        var order = roster.Quote();
        var plan = order.Result;
        var expected = state.CopyForPlan();
        order.Apply(expected, false);
        roster.SetPrice(0, 4);
        int[] levels = { 0, 1, 4 };
        Check(plan.Runs.Count == 4 && plan.Runs.All(run =>
            run.Tier == (run.Ship.Line == 1 ? levels[run.Ship.Class] : -1) &&
            run.Edges.Select((edge, i) => run.Fares[i] ==
                HistoricalRules.TicketPrice(edge, run.Tier < 0 ? 2 : run.Tier, run.Ship.Class)).All(ok => ok)) &&
            expected.Fleet.Route(1).Limited == 2 && !expected.Fleet.Route(2).Prices.Changed &&
            expected.Lines.All(line => !line.Built || line.Fare == 2) && expected.Encode().StartsWith("14|") &&
            state.Encode() == original && plan.Dispatch && plan.Lines.Any(leg => leg?.Mix != null),
            "class pricing follows short turns, stays local on shared track and freezes with stop edits");
        ModHelper.SetModData(Ledger.ModId, Ledger.Key, original);
        Ledger.Invest(order);
        save();
        restore();
        Check(Ledger.Load(day).Encode() == expected.Encode() && PlayerStore.Instance.GetCash() == 5000,
            "changing fares costs nothing and round-trips all three rates through ES3");
        sleep();
        save();
        restore();
        string settled = Ledger.Load(day).Encode();
        sleep();
        var loaded = Ledger.Load(day);
        Check(loaded.Encode() == settled && loaded.History.Latest.Paid == plan.Payout &&
              PlayerStore.Instance.GetCash() == 5000 + plan.Payout,
            "mixed fare history survives ES3 and duplicate sleep pays the approved forecast once");
        bool Rejects(string data)
        {
            try { Ledger.Decode(day, data); return false; }
            catch (InvalidOperationException) { return true; }
        }
        var mix = Regex.Match(settled, @":(?:[a-o][0-9]+)+");
        Check(mix.Success && new[] { ":a0", ":a1a1", ":b1a1", ":p1", ":a999999999", ":c1", ":k01" }
              .All(bad => Rejects(settled.Remove(mix.Index, mix.Length).Insert(mix.Index, bad))) &&
              settled.Contains(",125;") && Rejects(settled.Replace(",125;", ",165;")) &&
              Rejects(settled.Replace(",125;", ",000;")),
              "mixed fare counts reject bad classes, duplicate or unordered tiers, overcounts and invalid encodings");

        Check(settled.StartsWith("15|") && Rejects("14|" + settled.Substring(3)) &&
            loaded.Fleet.Ships.Any(v => !HistoricalRules.ValidShipLoss(14, v)),
            "high running losses require v15 without relaxing earlier ship records");
        // Remove the only other reason for a higher format before testing expiry.
        foreach (var ship in loaded.Fleet.Ships.ToArray())
            Investment.SellShip(loaded, day, ship.Id).Apply(loaded, false);
        loaded.Fleet.Route(1).Prices = default;
        for (int offset = 0; offset <= Reports.Limit; offset++)
        {
            if (offset > 0) DailySimulation.Advance(loaded, day + offset);
            string text = loaded.Encode();
            loaded = Ledger.Decode(day + offset, text);
            if (text != loaded.Encode() || text.StartsWith("14|") != (offset < Reports.Limit) ||
                (offset < Reports.Limit && loaded.History.Days.First().Paid != plan.Payout))
                throw new Exception("historical fare window offset " + offset);
        }
        Check(true, "only expire v14 mixed fares after the last affected report leaves the 28-day window");
    }
}
