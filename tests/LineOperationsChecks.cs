using System;
using System.Linq;
using DeepSpaceTransit;

internal static partial class Program
{
    private static void CheckLineOperations()
    {
        var state = Ledger.Decode(1, null);
        var empty = new Traffic(state, 1, analyze: true);
        var path = new[] { 2, 5, 6, 3, 8, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49 };
        var longLine = new LineOperations(new Itinerary { Path = path }, empty);
        Check(TransitPanel.AnalysisStations(longLine, 0).SequenceEqual(path.Take(10)) &&
            TransitPanel.AnalysisStations(longLine, 1).SequenceEqual(path.Skip(9)),
            "two pages share both sides of the segment 9 to 10 boundary");
        var ring = new LineOperations(new Itinerary { Path = new[] { 2, 0, 4, 5, 2 } }, empty);
        Check(TransitPanel.AnalysisStations(ring, 0).SequenceEqual(new[] { 2, 0, 4, 5 }),
            "one-page ring lists its terminus once");
        for (int i = 0; i < 3; i++) state.Levels[i] = 3;
        for (int i = 0; i < 2; i++) state.OpenLine(i, 1);
        Itinerary Route(string name, int kind, int hull, params int[] path)
        {
            var line = new Itinerary { Id = state.Fleet.NextLine++, Name = name, Path = path };
            state.Fleet.Routes.Add(line);
            state.Fleet.Ships.Add(new Vessel { Id = state.Fleet.NextShip++, Line = line.Id, Class = kind, Model = hull });
            return line;
        }
        var first = Route("接驳", 0, 2, 1, 0);
        var second = Route("快线", 1, 2, 0, 2);
        var trace = new Forecast(state, 1).Today;
        var plain = new Traffic(state, 1);
        var firstReport = new LineOperations(first, trace);
        var secondReport = new LineOperations(second, trace);
        Check(trace.Demand == plain.Demand && trace.Trips == plain.Trips && trace.Transfers == plain.Transfers &&
            trace.Payout == plain.Payout && trace.Runs.Select(v => v.Receipts).SequenceEqual(plain.Runs.Select(v => v.Receipts)),
            "line and commute metrics preserve reservations, revenues and payouts");
        Check(trace.CommuteFlows.Sum(od => od.Riders) == trace.Served[0] &&
            trace.CommuteFlows.GroupBy(od => (od.Origin, od.Destination)).All(group => group.Count() == 1 && group.First().Riders > 0) &&
            trace.CommuteFlows.All(od => od.Origin != od.Destination) && plain.CommuteFlows.Count == 0,
            "directed commute totals contain each successful commute once");
        Check(trace.Transfers > 0 && firstReport.Activity.Transfers[0] == trace.Stops[0].Transfers &&
            secondReport.Activity.Transfers[0] == trace.Stops[0].Transfers &&
            firstReport.Boardings + secondReport.Boardings == trace.Trips + trace.Transfers &&
            firstReport.Activity.Boarded.Sum() == firstReport.Boardings && firstReport.Activity.Alighted.Sum() == firstReport.Boardings,
            "line boards and alights balance and each line records a shared transfer once");
        Check(firstReport.Segments[0].Riders == trace.Lines[0].Riders && firstReport.Segments[0].Seats == trace.Lines[0].Capacity &&
            firstReport.Peak == 0 && firstReport.OverallLoad == firstReport.Segments[0].Percent &&
            secondReport.Classes[1].Fare == trace.Runs[1].Receipts &&
            secondReport.Classes[1].Net == trace.Runs[1].Receipts - 100L * (trace.Runs[1].Maintenance + trace.Lines[1].Cost),
            "line occupancy and class net reflect actual seat segments, fares and costs");

        var third = Route("共线特急", 2, 0, 0, 1);
        state.Fleet.Ships[0].Model = 0;
        state.Fleet.Ships[1].Model = 0;
        for (int i = 0; i < 3; i++)
        {
            var city = state.Land.Region.Towns[i];
            city.Residents = 80000;
            city.Jobs = 50000;
            city.Prosperity = 100;
        }
        trace = new Traffic(state, 1, analyze: true);
        var reports = state.Fleet.Routes.Select(l => new LineOperations(l, trace)).ToArray();
        var onSharedEdge = new[] { reports[0], reports[2] };
        Check(onSharedEdge.Sum(r => r.Segments[0].Seats) == trace.Lines[0].Capacity &&
            onSharedEdge.Sum(r => r.Segments[0].Riders) == trace.Lines[0].Riders &&
            onSharedEdge.Sum(r => r.Classes.Sum(k => k.CorridorCost)) == 100L * trace.Lines[0].Cost &&
            reports[2].Classes[2].CorridorCost > 0, "shared corridor seats and costs are attributed once");
        Check(reports.Sum(r => r.SeatDenied) > 0 &&
            reports.Sum(r => r.SeatDenied) == trace.Lines.Sum(edge => edge.Blocked) &&
            reports.Sum(r => r.StationDenied) == trace.Stops.Sum(stop => stop.Blocked) &&
            reports.Sum(r => r.StationDenied + r.SeatDenied) == trace.Missed,
            "missed fleet journeys are reported at the first full resource only");

        var ranked = Congestion.Ranked(trace);
        Check(ranked.Count > 0 && ranked.Sum(b => b.lost) == trace.Missed &&
            ranked.SequenceEqual(ranked.OrderByDescending(b => b.lost)) &&
            ranked.All(b => b.lost == (b.stop ? trace.Stops[b.id].Blocked : trace.Lines[b.id].Blocked)),
            "guide and traffic list rank actual bottlenecks without duplicating lost riders");
        int target = Congestion.Service(trace, 0);
        Check((target == first.Id || target == third.Id) &&
            trace.Operations.Get(target).SeatDenied[0] == onSharedEdge.Max(r => r.Activity.SeatDenied[0]) &&
            Congestion.Service(trace, 1) == second.Id && Congestion.Service(trace, 2) == 0,
            "shared track opens the service with most denials, never a similarly numbered route");
        trace.Expenses = int.MaxValue / 2;
        Check(!trace.Dispatch && Congestion.Ranked(trace).Count == 0,
            "suspended forecasts never recommend adding capacity for planned traffic");

        foreach (var ship in state.Fleet.Ships) ship.Model = 5;
        state.Levels[0] = 1;
        trace = new Traffic(state, 1, analyze: true);
        reports = state.Fleet.Routes.Select(l => new LineOperations(l, trace)).ToArray();
        Check(reports.Sum(r => r.StationDenied) > 0 &&
            reports.Sum(r => r.Activity.StationDenied[0]) == trace.Stops[0].Blocked,
            "full stations attribute lost journeys without summing shared station totals repeatedly");

        third.Paused = true;
        trace = new Traffic(state, 1, analyze: true);
        var paused = new LineOperations(third, trace);
        Check(paused.Peak < 0 && paused.Boardings == 0 && paused.SeatDenied == 0 && paused.StationDenied == 0 &&
            paused.Classes.All(k => k.CorridorCost == 0 && k.Departures == 0),
            "paused companies do not inherit traffic or expenses from an active line on the same track");

        Check(Congestion.Service(trace, 0) == first.Id, "paused service cannot hijack dispatch shortcut");
        CheckTurnaroundAdvice();
    }

    private static void CheckTurnaroundAdvice()
    {
        const int day = 1;
        // This comparison needs the original crowded corridor, where moving
        // one full-line ship to a short turn improves both passengers and net.
        var state = Ledger.Decode(day, LegacyTracks.Empty);
        Investment.OpenItinerary(state, day, new Itinerary { Name = "北段",
            Path = new[] { 4, 10, 11, 12, 13 } }).Apply(state, false);
        var line = state.Fleet.Route(1);
        var focus = ServiceSpan.Between(line, 1, 3);
        for (int k = 0; k < 4; k++) Investment.Purchase(state, day, 0, line.Id, 0).Apply(state, false);
        Investment.Purchase(state, day, 1, line.Id, 1, span: ServiceSpan.Between(line, 0, 2)).Apply(state, false);
        Investment.Purchase(state, day, 1, line.Id, 2, span: ServiceSpan.Between(line, 2, 4)).Apply(state, false);
        string before = state.Encode();
        var baseline = new Traffic(state, day, analyze: true);
        var advice = new TurnaroundAdvice();
        var steps = advice.Evaluate(state, day, baseline, line.Id, focus).ToArray();
        Check(steps.SequenceEqual(Enumerable.Range(1, advice.Options.Count)) && advice.Options.Count == 7 && state.Encode() == before,
            "turnaround comparison yields each quote individually and preserves the company baseline");

        var manual = new Turnaround(state.Fleet, line.Id, focus);
        manual.Move(0, 1);
        var result = Investment.Roster(state, day, manual).Result;
        int[] outside = { line.Edge(0), line.Edge(3) };
        int Seats(Traffic quote, int edge) => quote.Dispatch ? quote.Lines[edge].Capacity : 0;
        var first = advice.Options[0];
        Check(first.Span.Equals(focus) && first.Ships == 1 && advice.Options[1].Ships == 2 &&
            advice.Full.Span.Full && advice.Full.Ships == 2 && advice.Full.Name == "全部恢复全程" &&
            advice.Options.All(o => o.Detail.Contains("艘") && !o.Detail.Contains("交路")),
            "dispatch previews identify the affected stations, ships and full-line restoration");
        Check(first.Name == focus.Title(line) && first.Payout == result.Payout && first.Trips == (result.Dispatch ? result.Trips : 0) &&
            first.SeatChange == outside.Sum(edge => Seats(result, edge) - Seats(baseline, edge)) &&
            first.OuterChanges.All(change => outside.Contains(change.Edge)),
            "turnaround rows report real company trips, income and corridor seats outside the selected run");
        var best = advice.Options.Where(option => option.Dispatch && option.Payout > baseline.Payout && option.LostService == 0)
            .OrderByDescending(option => option.Payout).ThenByDescending(option => option.Trips).FirstOrDefault();
        Check(advice.Recommended == best && (best == null || advice.RecommendedOrder.Result.Payout == best.Payout),
            "turnaround recommendation requires a positive daily gain and no loss of outer service, with trips breaking ties");
        var busiest = advice.Options.Where(o => o.Dispatch && o.Trips > (baseline.Dispatch ? baseline.Trips : 0) && o.LostService == 0)
            .OrderByDescending(o => o.Trips).ThenByDescending(o => o.Payout).FirstOrDefault();
        Check(advice.MostTrips == busiest && (busiest == null || advice.MostTripsOrder.Result.Trips == busiest.Trips),
            "rider priority requires more delivered passengers while preserving outer service");
        var balanced = Ledger.Decode(day, before);
        advice.BalancedOrder.Apply(balanced, false);
        var reloaded = Ledger.Decode(day, balanced.Encode());
        var actual = new Traffic(reloaded, day);
        Check(advice.Balanced == first && first.Payout > baseline.Payout && first.Trips > baseline.Trips &&
            reloaded.Fleet.Ships.Count(ship => ship.Span.Equals(first.Span)) == first.Ships &&
            actual.Payout == first.Payout && actual.Trips == first.Trips && state.Encode() == before,
            "balanced dispatch improves both measures and reproduces its forecast after applying and reloading the quote");

        TurnaroundAdvice Compare(Ledger company, out Traffic current)
        {
            current = new Traffic(company, day, analyze: true);
            var options = new TurnaroundAdvice();
            foreach (int _ in options.Evaluate(company, day, current, line.Id, focus)) { }
            return options;
        }
        var tradeoff = Ledger.Decode(day, before);
        tradeoff.Fleet.Ships.RemoveAll(ship => ship.Span.Full && ship.Id != 1);
        tradeoff.Fleet.Ships[0].Model = 2;
        var keep = Compare(tradeoff, out var current);
        Check(keep.Recommended != null && keep.Recommended.Trips < current.Trips &&
            keep.Balanced == null && keep.BalancedOrder == null,
            "balanced dispatch keeps the schedule when higher income would mean fewer deliveries");

        var returnToFull = Ledger.Decode(day, before);
        returnToFull.Fleet.Ships.RemoveAll(ship => ship.Id == 4 || ship.Class == 1);
        foreach (var ship in returnToFull.Fleet.Ships) ship.Model = 1;
        var restore = Compare(returnToFull, out var previous);
        Check(restore.Full.Payout > previous.Payout && restore.Full.Trips == previous.Trips &&
            restore.Balanced == restore.Full && restore.BalancedOrder == restore.FullOrder,
            "balanced dispatch can restore all ships when income improves and deliveries stay level");

        var competing = Ledger.Decode(day, before);
        competing.Fleet.Ships.RemoveAll(ship => ship.Class == 2);
        foreach (var ship in competing.Fleet.Ships.Where(ship => ship.Span.Full)) ship.Class = 2;
        // The alternatives differ by one credit or four riders on a base of
        // 88. Rent outside the line changes the weighting, not its demand.
        var hotel = competing.Land.Plots[Estate.PlotId(20, 0)];
        var office = competing.Land.Plots[Estate.PlotId(20, 1)];
        hotel.Owned = office.Owned = true;
        hotel.Use = Use.Hotel;
        office.Use = Use.Office;
        hotel.Occupancy = office.Occupancy = 100;
        var relative = Compare(competing, out _);
        Check(relative.Recommended.Payout > relative.MostTrips.Payout && relative.Recommended.Trips < relative.MostTrips.Trips &&
            relative.Balanced == relative.MostTrips,
            "balanced dispatch can favor a larger relative increase in deliveries over maximum income");
        office.Occupancy = 83; // 14 + 7 rent, plus 1 from transport = 22.
        var tie = Compare(competing, out var basis);
        Check(basis.Payout == 22 && basis.Trips == 88 && (tie.Recommended.Payout - tie.MostTrips.Payout) * basis.Trips ==
            (tie.MostTrips.Trips - tie.Recommended.Trips) * basis.Payout &&
            tie.Recommended.Ships < tie.MostTrips.Ships && tie.Balanced == tie.Recommended,
            "equal relative gains favor moving fewer ships");
        var restored = Ledger.Decode(day, before);
        advice.FullOrder.Apply(restored, false);
        var onReload = new Traffic(Ledger.Decode(day, restored.Encode()), day);
        Check(restored.Fleet.Ships.All(ship => ship.Span.Full) && state.Encode() == before &&
            onReload.Payout == advice.Full.Payout && (onReload.Dispatch ? onReload.Trips : 0) == advice.Full.Trips,
            "restoring different short runs reproduces the evaluated full schedule after reload");

        var sparse = Ledger.Decode(day, before);
        sparse.Fleet.Ships.RemoveAll(ship => ship.Id != 1);
        for (int i = 0; i < line.Path.Length; i++)
        {
            int stop = line.Path[i];
            var city = sparse.Land.Region.Towns[stop];
            bool outer = i == 0 || i == line.Path.Length - 1;
            city.Residents = outer ? 500 : 120000;
            city.Jobs = outer ? 500 : 60000;
            sparse.Levels[stop] = 3;
        }
        var sparseAdvice = Compare(sparse, out var sparseBaseline);
        Check(sparseAdvice.Options.Any(option => option.Dispatch && option.Payout > sparseBaseline.Payout && option.LostService > 0) &&
            sparseAdvice.Recommended == null && sparseAdvice.Balanced == null && sparseAdvice.BalancedOrder == null,
            "a profitable short turn that zeros an outer corridor stays visible but is never recommended");

        line.Paused = true;
        var paused = Compare(state, out _);
        Check(paused.Options.Count == 1 && paused.Recommended == null && paused.Balanced == null &&
            paused.BalancedOrder == null && paused.FullOrder != null,
            "a paused line offers full restoration without recommending a zero-gain schedule");
    }
}
