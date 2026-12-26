using System;
using System.IO;
using System.Linq;
using DeepSpaceTransit;

internal static class BalanceReplay
{
    internal static void Run(string path, int day)
    {
        string raw = File.ReadAllText(path);
        var state = Ledger.Decode(day, raw);
        void Show(string name, Traffic t) => Console.WriteLine(
            $"{name} demand={t.Demand} trips={t.Trips} missed={t.Missed} net={t.Net} rent={t.Rent} " +
            $"seats={t.Lines.Sum(l => l.Capacity)} fullStations={t.Stops.Count(s => s.Active && s.Used == s.Capacity)} " +
            $"limitedTracks={t.Lines.Count(l => l.Departures > Traffic.Slots(l.Grade))}");
        Show("loaded", new Traffic(state, day));
        var line = new Itinerary { Name = "起步线", Path = new[] { 0, 2, 3 }, Replace = true };
        var opening = Ledger.Decode(1, null);
        var build = Investment.OpenItinerary(opening, 1, line);
        build.Apply(opening, false);
        foreach (int model in new[] { 0, 1, 2 })
        {
            var ship = Investment.Purchase(opening, 1, model, 1, 0);
            Show($"starter-{model} cost={build.Cost + ship.Cost}", ship.Result);
        }
        for (int i = 0; i < 28; i++)
        {
            var forecast = new Forecast(state, day + i);
            int expected = forecast.TomorrowRent;
            var report = DailySimulation.Advance(state, day + i);
            string saved = state.Encode();
            state = Ledger.Decode(day + i, saved);
            if (report == null || report.Paid != forecast.Today.Payout || expected != state.Land.Rent ||
                DailySimulation.Advance(state, day + i) != null || state.Encode() != saved)
                throw new Exception($"Forecast/reload mismatch at day {day + i}");
        }
        Show("hold-28", new Traffic(state, day + 28));
        if (File.ReadAllText(path) != raw) throw new Exception("Source changed");
    }
}
