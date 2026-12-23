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
        for (int i = 0; i < 2; i++)
        {
            state.OpenLine(i, 1);
            state.Lines[i].Frequency = Service.FleetOnly;
        }
        Itinerary Route(string name, int kind, int hull, params int[] path)
        {
            var line = new Itinerary { Id = state.Fleet.NextLine++, Name = name, Path = path, Replace = true };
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
    }
}
