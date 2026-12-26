using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckSpans()
    {
        var state = Ledger.Decode(1, null);
        var draft = new Itinerary { Name = "北段", Replace = true,
            Path = new[] { 4, 10, 11, 12, 13, 14, 15 }, Express = 4, Limited = 8 };
        Investment.OpenItinerary(state, 1, draft).Apply(state, false);
        var line = state.Fleet.Route(1);
        var shortTurn = ServiceSpan.Between(line, 4, 1);
        Check(ServiceSpan.Between(line, 6, 0).Full && shortTurn.First == 1 && shortTurn.Last == 4,
            "bidirectional endpoints normalize, full route follows both ends");
        for (int k = 0; k < 3; k++)
        {
            Investment.Purchase(state, 1, 1, 1, k).Apply(state, false);
            Investment.Purchase(state, 1, 1, 1, k, 1, shortTurn).Apply(state, false);
        }
        var service = new Traffic(state, 1);
        Check(service.Runs.Count == 6 && state.Fleet.Routes.Count == 1 &&
            service.Runs.All(r => r.Wait == Math.Max(2, (12 + r.Departures - 1) / r.Departures)) &&
            service.Runs.Where(r => !r.Ship.Span.Full).All(r =>
                r.Route.Path.SequenceEqual(new[] { 10, 11, 12, 13 }) &&
                r.Edges.SequenceEqual(new[] { line.Edge(1), line.Edge(2), line.Edge(3) }) &&
                r.Route.Calls(0, r.Ship.Class) && r.Route.Calls(3, r.Ship.Class) &&
                r.Route.Calls(1, r.Ship.Class) == (r.Ship.Class != 2) &&
                r.Route.Calls(2, r.Ship.Class) == (r.Ship.Class != 1)),
            "all three classes share a route but not outside departures, calls or waiting time");
        Check(service.Lines[line.Edge(0)].Departures == service.Runs.Where(r => r.Ship.Span.Full).Sum(r => r.Departures) &&
              service.Lines[line.Edge(1)].Departures == service.Runs.Sum(r => r.Departures),
              "only covered segments receive short-turn departures");
        var traced = new Traffic(state, 1, analyze: true);
        var analysis = new LineOperations(line, traced);
        Check(analysis.Segments.Select((segment, i) => segment.Riders == traced.Lines[line.Edge(i)].Riders &&
              segment.Seats == traced.Lines[line.Edge(i)].Capacity).All(match => match) &&
              analysis.Activity.Transfers.Sum() == traced.Transfers && analysis.Boardings == traced.Trips + traced.Transfers &&
              analysis.Activity.Boarded.Sum() == analysis.Activity.Alighted.Sum(),
              "mixed long and short services use original segment positions and deduplicate same-line transfers");
        for (int i = 0; i < analysis.Segments.Length; i++)
        {
            analysis.Segments[i].Seats = 100;
            analysis.Segments[i].Riders = i >= 1 && i <= 3 ? 70 : 69;
        }
        Check(analysis.BusySpan(line, 2).Equals(shortTurn) &&
              analysis.BusySpan(line, 4).Equals(ServiceSpan.Between(line, 4, 5)),
              "preselect only contiguous high-load stretches or a manually selected quiet segment");
        var ring = new Itinerary { Path = new[] { 1, 2, 3, 4, 1 } };
        Check(ServiceSpan.Between(ring, 0, 2).Service(ring).Path.SequenceEqual(new[] { 1, 2, 3 }) &&
              ServiceSpan.Between(ring, 2, 4).Service(ring).Path.SequenceEqual(new[] { 3, 4, 1 }),
              "turnarounds on a ring distinguish its two terminus visits");
        var encoded = state.Encode();
        Check(encoded.StartsWith("13|") && Ledger.Decode(1, "12" + encoded.Substring(2)).Encode() == encoded && Ledger.Decode(1, encoded).Encode() == encoded, "short turns round trip");
        bool Rejected(Action action)
        {
            try { action(); return false; }
            catch (InvalidOperationException) { return true; }
        }
        Check(Rejected(() => Ledger.Decode(1, "11" + encoded.Substring(2))) &&
              Rejected(() => Ledger.Decode(1, encoded.Replace(",1,4;", ",1,99;"))) &&
              Rejected(() => ServiceSpan.Between(line, 2, 2)), "reject invalid endpoints and disguised legacy spans");
        var truncate = line.Copy();
        truncate.Path = new[] { 4, 10, 11, 12 };
        truncate.Limited = 0;
        Check(Rejected(() => Investment.Configure(state, 1, truncate)) && encoded == state.Encode(),
            "removing a short turn terminus cannot silently reassign ships");
        var shifts = new Turnaround(state.Fleet, 1, shortTurn);
        shifts.Move(0, 5);
        shifts.Move(1, -5);
        var quote = Investment.Roster(state, 1, shifts);
        shifts.Move(0, -1);
        var changed = state.CopyForPlan();
        quote.Apply(changed, false);
        Check(changed.Fleet.Ship(1).Span.Equals(shortTurn) && changed.Fleet.Ship(4).Span.Full &&
              changed.Fleet.Ship(6).Span.Equals(shortTurn) && state.Encode() == encoded,
              "one quote snapshots clamped moves across multiple classes");
        var view = new Forecast(state, 1);
        var models = view.PurchaseOptions(1, 2, shortTurn);
        Check(models.All(m => m.Result.Runs.Last().Ship.Span.Equals(shortTurn)) &&
            view.PurchaseOptions(1, 2).All(m => m.Result.Runs.Last().Ship.Span.Full),
            "purchase comparison cache includes running interval");
        var broken = state.CopyForPlan();
        broken.Lines[line.Edge(0)].Running = false;
        var remaining = new Traffic(broken, 1);
        Check(remaining.Runs.Count == 3 && remaining.Runs.All(r => !r.Ship.Span.Full),
            "outer interruption only suspends the long services");
        Investment.AssignMany(state, 1, new[] { 2, 4 }, -1, 2).Apply(state, false);
        Investment.TradeIn(state, 1, new[] { 2 }, 0).Apply(state, false);
        Check(state.Fleet.Ship(7).Span.Equals(shortTurn) && state.Fleet.Ship(4).Span.Equals(shortTurn),
            "changing class and trading hulls retain turnarounds");
        var copy = Ledger.Decode(1, encoded);
        DailySimulation.Advance(copy, 1);
        string settled = copy.Encode();
        var reload = Ledger.Decode(1, settled);
        Check(DailySimulation.Advance(reload, 1) == null && reload.Encode() == settled, "short turns survive settlement and reload once");
        Investment.AssignMany(state, 1, new[] { 4, 6 }, 1, -1, default(ServiceSpan)).Apply(state, false);
        Investment.Assign(state, 1, 7, 0, 0).Apply(state, false);
        Check(state.Encode().StartsWith("13|") && state.Fleet.Ships.All(v => v.Span.Full), "clearing short turns retains the new receipt bounds");
    }
}
