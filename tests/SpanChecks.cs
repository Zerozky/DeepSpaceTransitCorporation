using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckSpans()
    {
        CheckTrackUpgrades();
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

    private static void CheckTrackUpgrades()
    {
        var sunday = Ledger.Decode(7, null);
        var opening = Investment.FirstService(sunday, 7);
        opening.Apply(sunday, false);
        var quote = Investment.UpgradeLine(sunday, 7, 1, 2);
        quote.Apply(sunday, false);
        var night = DailySimulation.Advance(sunday, 7);
        var monday = new Traffic(Ledger.Decode(8, sunday.Encode()), 8);
        Check(quote.Result.Weekend && quote.Result.Lines[0].Grade == 2 && night.Lines[0].Grade == 1 &&
            night.Paid == opening.Result.Payout && !monday.Weekend && monday.Lines[0].Grade == 2 &&
            monday.Trips != quote.Result.Trips, "weekend upgrade quote holds the day fixed, settles the old track and reforecasts on Monday");

        var company = Ledger.Decode(1, null);
        Investment.OpenItinerary(company, 1, new Itinerary { Name = "干线", Path = new[] { 4, 10, 11, 12, 13, 14 } }).Apply(company, false);
        Investment.OpenItinerary(company, 1, new Itinerary { Name = "支线", Path = new[] { 10, 4, 0 } }).Apply(company, false);
        var route = company.Fleet.Route(1);
        int first = route.Edge(0), second = route.Edge(1), busy = route.Edge(2), high = route.Edge(3), last = route.Edge(4);
        int other = company.Fleet.Route(2).Edge(1);
        company.Lines[busy].Remaining = 1;
        company.Lines[high].Grade = 4;
        company.Lines[last].Grade = 2;
        string original = company.Encode();
        int price = Infrastructure.Price(Network.Routes[first], 1) + Infrastructure.Price(Network.Routes[second], 1);
        var order = Investment.UpgradeLine(company, 1, 1, 2);
        Check(Investment.NextLineGrade(company, 1) == 2 && order.TrackCount == 2 && order.Cost == price &&
            order.Nights == 1 && order.Result.Lines[first].Grade == 2 && order.Result.Lines[second].Grade == 2 &&
            order.Result.Lines[busy].Grade == 1 && order.Result.Lines[high].Grade == 4 && company.Encode() == original,
            "line upgrade prices only eligible physical segments and previews parallel completion without changing the source");
        var work = Ledger.Decode(1, original);
        order.Apply(work, false);
        work = Ledger.Decode(1, work.Encode());
        var shared = Investment.UpgradeLine(work, 1, 2, 2);
        Check(work.Lines[first].Grade == 1 && work.Lines[first].Remaining == 1 && work.Lines[second].Remaining == 1 &&
            work.Lines[busy].Remaining == 1 && work.Lines[high].Remaining == 0 && work.Lines[last].Remaining == 0 &&
            work.Lines[other].Remaining == 0 && Investment.UpgradeLine(work, 1, 1, 2) == null &&
            shared.TrackCount == 1 && shared.Cost == Infrastructure.Price(Network.Routes[other], 1),
            "saved construction skips existing projects, upgraded segments and shared track paid by another service");
        DailySimulation.Advance(work, 1);
        var reload = Ledger.Decode(1, work.Encode());
        Check(DailySimulation.Advance(reload, 1) == null && reload.Lines[first].Grade == 2 && reload.Lines[second].Grade == 2 &&
            reload.Lines[high].Grade == 4 && reload.Lines[other].Grade == 1 && Investment.NextLineGrade(reload, 1) == 3,
            "one overnight settlement commissions each corridor exactly once and leaves unrelated tracks alone");
        var mixed = Investment.UpgradeLine(company, 1, 1, 4);
        Check(mixed.TrackCount == 3 && mixed.Nights == 2 && mixed.Result.Lines[first].Grade == 2 &&
            mixed.Result.Lines[last].Grade == 3, "a higher requested ceiling never skips a construction stage");
        mixed.Apply(company, false);
        Check(Investment.NextLineGrade(company, 1) == 0 && company.Lines[first].Remaining == 1 &&
            company.Lines[last].Remaining == 2, "mixed projects keep individual durations and hide unavailable upgrades");

        int[] departures = { 0, 10, 40, 64, 96 }, limits = { 0, 4800, 10560, 20160, 34560 };
        var fleet = Ledger.Decode(1, original);
        Investment.Purchase(fleet, 1, 1, 1, 0, 30).Apply(fleet, false);
        Investment.Purchase(fleet, 1, 1, 2, 0, 2).Apply(fleet, false);
        for (int grade = 1; grade <= 4; grade++)
        foreach (int model in new[] { 1, 5 })
        {
            fleet.Lines[first].Grade = grade;
            foreach (var ship in fleet.Fleet.Ships) ship.Model = ship.Line == 1 ? model : 1;
            var traffic = new Traffic(fleet, 1);
            var flow = traffic.Lines[first];
            int scheduled = traffic.Runs.Sum(run => run.Ship.Spec.Seats * run.Departures);
            int expected = Math.Min(limits[grade], scheduled * Math.Min(flow.Departures, departures[grade]) / flow.Departures);
            int assigned = traffic.Runs.Sum(run => run.Quota[Array.IndexOf(run.Edges, first)]);
            double fraction = Math.Min((double)limits[grade] / scheduled, Math.Min(1, (double)departures[grade] / flow.Departures));
            bool proportional = traffic.Runs.All(run => Math.Abs(run.Quota[Array.IndexOf(run.Edges, first)] -
                run.Ship.Spec.Seats * run.Departures * fraction) < 1);
            if (Traffic.Slots(grade) != departures[grade] || assigned != expected || !proportional ||
                flow.Capacity != assigned + Traffic.Seats(flow.Frequency, grade) ||
                Traffic.MaxCapacity(grade) != limits[grade] + Traffic.Seats(2, grade) ||
                (grade == 2 && model == 1 && (flow.Departures <= 22 || assigned != scheduled)))
                throw new Exception($"incorrect mixed-service track quota grade={grade}, model={model}");
        }
        Check(true, "shared fleet quotas admit extra commuter departures, reserve shuttles and respect v13 seat ceilings");
    }
}
