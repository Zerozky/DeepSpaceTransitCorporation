using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckFirstService(Action sleep, Action save, Action restore)
    {
        int Cash() => PlayerStore.Instance.GetCash();
        string Raw() => ModHelper.GetModData(Ledger.ModId, Ledger.Key, null);
        void Refuse(Action submit, string message)
        {
            string before = Raw();
            int cash = Cash();
            try { submit(); }
            catch (InvalidOperationException)
            {
                Check(Raw() == before && Cash() == cash, message);
                return;
            }
            throw new Exception(message);
        }

        // Compare with the two real, separately confirmed editor orders on every weekday.
        for (int day = 1; day <= 7; day++)
        {
            Reset(day, 180);
            var start = Ledger.Load(day);
            var order = Investment.FirstService(start, day);
            Check(order.Cost == 180 && Raw() == null && start.CanStartService && Cash() == 180 &&
                order.Result.Trips > 0 && order.Result.Payout > 0, $"first service day {day} preview is free and profitable");
            var line = new Itinerary { Name = "星际 01 线", Path = new[] { 0, 1 } };
            Ledger.Invest(Investment.OpenItinerary(start, day, line));
            Refuse(() => Ledger.Invest(order), "manual opening invalidates the combined order");
            Ledger.Invest(Investment.Purchase(Ledger.Load(day), day, 0, 1, 0));
            string manual = Raw();
            int remaining = Cash();
            sleep();
            string settled = Raw();
            int paid = Cash();

            Reset(day, 179);
            Refuse(() => Ledger.Invest(order), "one credit short leaves both the track and ship unbuilt");
            PlayerStore.Instance.playerCash++;
            Ledger.Invest(order);
            save();
            restore();
            Check(Raw() == manual && Cash() == remaining && remaining == 0 && !Ledger.Load(day).CanStartService,
                $"first service day {day} exact funds matches separate orders after ES3 reload");
            Refuse(() => Ledger.Invest(order), "duplicate first service order cannot charge twice");
            sleep();
            save();
            restore();
            sleep();
            Check(Raw() == settled && Cash() == paid && paid == order.Result.Payout &&
                Ledger.Load(day).History.Latest.Trips == order.Result.Trips, $"first service day {day} single payout after repeated sleep and reload");
        }

        Reset(1, 600);
        var stale = Investment.FirstService(Ledger.Load(1), 1);
        StoreStation.Instance.dayCounter++;
        Refuse(() => Ledger.Invest(stale), "unconfirmed first service cannot carry over to another day");
        Ledger.Invest(Investment.Purchase(Ledger.Load(2), 2, 0, 0, 0));
        Refuse(() => Investment.FirstService(Ledger.Load(2), 2), "preserve an existing idle fleet");
        Reset(1, 600);
        Ledger.Buy(0, Ledger.Load(1).Land.Value(0));
        var estate = Ledger.Load(1);
        var together = Investment.FirstService(estate, 1);
        Ledger.Invest(together);
        sleep();
        Check(Ledger.Load(1).Land.Plots[0].Owned && Ledger.Load(1).History.Latest.Paid == together.Result.Payout,
            "estate-first company keeps its holding and receives the quoted combined payout");
    }

    private static void CheckLinePlanning()
    {
        const int day = 1, budget = 280;
        Reset(day, budget - 1);
        Ledger Read() => Ledger.Load(day);
        int Cash() => PlayerStore.Instance.GetCash();
        void Reject(Action action, string label)
        {
            string before = Read().Encode();
            int balance = Cash();
            try { action(); }
            catch (InvalidOperationException)
            {
                Check(before == Read().Encode() && balance == Cash(), label);
                return;
            }
            throw new Exception("expected rejection: " + label);
        }

        var intro = new Itinerary { Name = "星际 01 线" };
        var edge = Network.Routes[0];
        LinePlanning.Extend(intro, edge.A);
        LinePlanning.Extend(intro, edge.B);
        var trial = Read();
        var start = Investment.OpenItinerary(trial, day, intro);
        start.Apply(trial, false);
        var firstShip = Investment.Purchase(trial, day, 0, trial.Fleet.Routes[0].Id, 0);
        Check(start.Cost == edge.Cost && start.Cost + firstShip.Cost == 180 && firstShip.Result.Dispatch &&
            firstShip.Result.Trips > 0 && firstShip.Result.Net > 0 && Cash() == budget - 1 && Read().Fleet.Routes.Count == 0,
            "guide opens a profitable 180 credit starter route on a copy and previews do not spend cash");

        var draft = new Itinerary { Name = "田园", Color = 0x1000000 | 0x1234AB };
        LinePlanning.Extend(draft, 4);
        LinePlanning.Extend(draft, 11);
        Check(draft.Path.SequenceEqual(new[] { 4, 10, 11 }) && draft.Express == 2,
            "map click fills intervening stops and initializes express calls");
        var company = Read();
        string original = company.Encode();
        var works = new LineWorks(company, draft);
        var quote = Investment.OpenItinerary(company, day, draft);
        Check(company.Encode() == original && Read().Encode() == original && works.NewTracks == 2 &&
            works.StationCost == 60 && works.TrackCost == 220 && quote.Cost == budget,
            "route quote prices two missing tracks and one required upgrade without mutating state");
        Reject(() => Ledger.Invest(quote), "insufficient funds leave all tracks, levels and services unchanged");
        PlayerStore.Instance.playerCash = budget;
        LinePlanning.Undo(draft);
        draft.Color = 0;
        Ledger.Invest(quote);
        var built = Read();
        var line = built.Fleet.Route(1);
        var waiting = new Traffic(built, day);
        Check(!waiting.Dispatch && waiting.Expenses == 0 && waiting.Trips == 0 &&
            waiting.Lines[15].Manual && waiting.Lines[15].Capacity == 0,
            "new takeover track has no free shuttle or charges before assignment");
        var crowded = Investment.Purchase(built, day, 0, 1, 0, 200).Result;
        Check(crowded.Lines[15].Capacity == 640 && crowded.Lines[16].Capacity == 640 &&
            crowded.Runs.All(r => r.Used[0] <= r.Quota[0] && r.Used[1] <= r.Quota[1]),
            "200 small ships share all 640 seats even with fractional quotas above one");
        var builtRecord = built.Encode();
        var previous = builtRecord.Replace(",1,0,田园,", ",0,0,田园,");
        var migrated = Ledger.Decode(day, previous);
        var noShuttle = new Traffic(migrated, day);
        Check(previous != builtRecord && migrated.Encode() == builtRecord && noShuttle.Trips == 0 &&
            noShuttle.Lines[15].Manual && noShuttle.Lines[15].Capacity == 0,
            "old opt-in bit normalizes to fleet operation without creating a free shuttle");
        Reject(() => Ledger.Decode(day, previous.Replace(",0,0,田园,", ",2,0,田园,")),
            "retired shuttle flag still rejects malformed legacy records");
        Check(Cash() == 0 && built.Levels[4] == 1 && built.Levels[10] == 2 && built.Levels[11] == 1 &&
            built.Lines[15].Running && built.Lines[16].Running && line.Path.Length == 3 &&
            line.Color == 0x11234AB && Fleet.Color(line.Color) == 0x1234AB &&
            new Traffic(built, day).Payout == quote.Result.Payout,
            "one payment opens the route with stops and custom RGB retained across reload");
        Reject(() => Ledger.Invest(quote), "repeated construction confirmation cannot charge twice");
        Check(Investment.OpenItinerary(built, day, line).Cost == 0,
            "an unchanged route incurs no repeat infrastructure fees");

        PlayerStore.Instance.playerCash = 1000;
        Ledger.SetRunning(16, false);
        var extend = line.Copy();
        LinePlanning.Extend(extend, 12);
        var extra = new LineWorks(Read(), extend);
        var extended = Investment.OpenItinerary(Read(), day, extend);
        Check(extra.NewTracks == 1 && extra.Resumed == 1 && extra.Expansions == 1 && extended.Cost == 170,
            "an extension reuses existing tracks and budgets resumed slots before adding new ones");
        Ledger.SetRunning(16, true);
        Reject(() => Ledger.Invest(extended), "changing a quoted track invalidates the entire route order");
        Ledger.SetRunning(16, false);
        Ledger.Invest(Investment.OpenItinerary(Read(), day, extend));
        Check(Read().Fleet.Routes.Count == 1 && Read().Fleet.Route(1).Path.Length == 4 &&
            Read().Lines[16].Running && Read().Lines[17].Running && Cash() == 830,
            "confirming an extension updates the same route and resumes paused links");

        var loop = new Itinerary { Name = "小环" };
        foreach (int id in new[] { 0, 4, 5, 2, 0 }) LinePlanning.Extend(loop, id);
        var ring = Investment.OpenItinerary(Ledger.Decode(day, null), day, loop);
        Check(loop.Closed && loop.Express != 0 && loop.Limited != 0 && ring.Cost == 790 &&
            LinePlanning.Extend(loop, 3).Length > 0, "closing a ring counts the origin upgrade once and locks further edits");
        LinePlanning.Undo(loop);
        Check(!loop.Closed && loop.Path.Length == 4 && !loop.Calls(2, 1) && (loop.Express & 8) == 0 &&
            LinePlanning.Extend(loop, 4).Length > 0 && loop.Path.Length == 4,
            "undo trims the new endpoint mask and duplicate waypoints leave the path intact");
    }
}
