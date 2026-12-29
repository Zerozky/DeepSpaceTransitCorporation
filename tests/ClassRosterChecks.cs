using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckClassRoster(Action sleep, Action save, Action restore)
    {
        const int day = 2;
        Reset(day, 5000);
        var state = Ledger.Decode(day, null);
        Investment.OpenItinerary(state, day, new Itinerary { Name = "干线", Path = new[] { 1, 0, 2, 3, 9 } }).Apply(state, false);
        Investment.Configure(state, day, new Itinerary { Name = "支线", Path = new[] { 1, 0 } }).Apply(state, false);
        var line = state.Fleet.Route(1);
        var shortRun = ServiceSpan.Between(line, 1, 3);
        var otherRun = ServiceSpan.Between(line, 0, 2);
        void Add(int model, int route, int kind, ServiceSpan span = default) =>
            Investment.Purchase(state, day, model, route, kind, span: span).Apply(state, false);
        Add(0, 1, 0);
        Add(1, 1, 1);
        Add(2, 1, 0);
        Add(3, 1, 2, shortRun);
        Add(4, 1, 0, otherRun);
        Add(5, 2, 0);
        Add(3, 0, 0);
        state.Fleet.Ship(3).Days = 1;
        state.Fleet.Ship(3).Earnings = 33;
        string original = state.Encode();
        var rows = new ClassRoster(state, day, 1);
        Check(rows.Quote() == null && rows.Count(0, 0) == 2 && rows.Count(1, 0) == 1 &&
              rows.Count(0, 1) == 1 && rows.Count(1, 2) == 1 && !rows.CanMove(0, 2, -1) &&
              !rows.CanMove(2, 2, 1) && !rows.CanMove(0, 0, 1) && !rows.CanMove(0, 1, -2),
              "the class editor counts only this line and refuses invalid or unavailable transfers");
        Check(!rows.Route.ToggleCall(0, 1) && !rows.Route.ToggleCall(4, 2) &&
              !rows.Route.ToggleCall(1, 0) && !rows.Route.ToggleCall(1, 3) &&
              rows.Route.ToggleCall(2, 1) && rows.Route.ToggleCall(3, 2) &&
              rows.Route.Calls(2, 1) && !rows.Route.Calls(2, 2) && !rows.Route.Calls(3, 1) && rows.Route.Calls(3, 2),
              "local and terminal calls stay fixed, express and limited stops change independently");
        rows.Move(0, 2, 1);
        rows.Move(1, 1, 1);
        Check(!rows.CanMove(1, 1, 1) && rows.CanMove(0, 2, 1), "short turns cannot consume a full-length reserve");
        var frozen = rows.Quote();
        rows.Move(1, 1, -1);
        rows.Move(0, 2, -1);
        rows.Route.ToggleCall(2, 1);
        rows.Route.ToggleCall(3, 2);
        Check(rows.Quote() == null && original == state.Encode(), "reversing every service edit restores the exact original roster");
        var next = state.CopyForPlan();
        frozen.Apply(next, false);
        var assigned = next.Fleet;
        Check(frozen.Cost == 0 && assigned.Ships.Select(s => s.Class).SequenceEqual(new[] { 0, 1, 2, 2, 1, 0, 0 }) &&
              assigned.Ship(3).Earnings == 33 && assigned.Ship(3).Days == 1 &&
              assigned.Ships.Zip(state.Fleet.Ships).All(p => p.First.Id == p.Second.Id &&
                  p.First.Model == p.Second.Model && p.First.Span.Equals(p.Second.Span) && p.First.Line == p.Second.Line),
              "a combined order changes only the newest matching ships, preserving hulls, intervals and history");
        var actual = assigned.Route(1);
        var limited = shortRun.Service(actual);
        Check(actual.Express == 4 && actual.Limited == 8 && limited.Calls(0, 2) && limited.Calls(2, 2) &&
              !limited.Calls(1, 2) && new Traffic(next, day).Payout == frozen.Result.Payout,
              "the quote freezes stops and ships together, with mandatory short-turn endpoints");
        ModHelper.SetModData(Ledger.ModId, Ledger.Key, original);
        Ledger.Invest(frozen);
        bool rejected = false;
        try { Ledger.Invest(frozen); } catch (InvalidOperationException) { rejected = true; }
        save();
        restore();
        Check(rejected && PlayerStore.Instance.GetCash() == 5000 && Ledger.Load(day).Encode() == next.Encode(),
            "saved schedule matches preview, rejects a stale second confirmation and never charges the pawnshop");
        sleep();
        save();
        restore();
        sleep();
        Check(PlayerStore.Instance.GetCash() == 5000 + frozen.Result.Payout && Ledger.Load(day).History.Latest.Paid == frozen.Result.Payout,
            "changed stop patterns settle once through ES3 and duplicate sleep");

        var ring = new Itinerary { Path = new[] { 0, 1, 7, 2, 0 }, Express = 2, Limited = 4 };
        Check(!ring.ToggleCall(1, 1) && !ring.ToggleCall(2, 2) && ring.ToggleCall(3, 1) && ring.ToggleCall(1, 1) &&
            ring.Express == 8 && ring.Limited == 4, "on a ring each fast class keeps at least one intermediate stop");
        var longLine = new Itinerary { Path = Enumerable.Range(0, Itinerary.MaxStops).ToArray() };
        Check(longLine.ToggleCall(29, 2) && longLine.Calls(29, 2) && !longLine.Calls(28, 2) && !longLine.ToggleCall(30, 2),
            "the last editable stop on page four is independent of the locked terminal");

        var random = new Random(2201);
        for (int sample = 0; sample < 80; sample++)
        {
            var plan = new ClassRoster(state, day, 1);
            for (int i = 0; i < 35; i++)
            {
                int group = random.Next(2), kind = random.Next(1, 3), delta = random.Next(2) * 2 - 1;
                if (plan.CanMove(group, kind, delta)) plan.Move(group, kind, delta);
                if (random.Next(3) == 0) plan.Route.ToggleCall(random.Next(1, 4), kind);
            }
            var confirmed = state.CopyForPlan();
            var quote = plan.Quote();
            quote?.Apply(confirmed, false);
            var loaded = Ledger.Decode(day, confirmed.Encode());
            for (int group = 0; group <= 1; group++)
            for (int kind = 0; kind <= 2; kind++)
                if (loaded.Fleet.Ships.Count(s => s.Line == 1 && (s.Span.Full ? 0 : 1) == group && s.Class == kind) != plan.Count(group, kind))
                    throw new Exception($"Class counts differ at sample {sample}");
            if (loaded.Fleet.Route(1).Express != plan.Route.Express || loaded.Fleet.Route(1).Limited != plan.Route.Limited ||
                loaded.Fleet.Ships.Where(s => s.Line == 1).Any(v => !v.Span.Equals(state.Fleet.Ship(v.Id).Span)) ||
                quote != null && new Traffic(loaded, day).Payout != quote.Result.Payout || state.Encode() != original)
                throw new Exception($"Class preview differs at sample {sample}");
        }
        Check(true, "80 mixed sequences of class and call changes preserve every span and match the reloaded forecast (seed 2201)");
    }
}
