using System.Collections.Generic;

namespace DeepSpaceTransit;

// Scoped to one window and one immutable source record. Never used to commit an order.
internal sealed partial class Forecast
{
    internal readonly Ledger State;
    internal readonly Traffic Today;
    private readonly int day;
    private readonly string source;
    internal bool HasRecord => source != null;
    internal bool Matches(int date, string raw) => day == date && source == raw;
    private readonly Dictionary<(int route, int frequency), Traffic> previews = new();
    private (bool station, int id) selection;
    private List<Investment> options;
    private (int line, int kind, ServiceSpan span) purchaseTarget;
    private Investment[] purchases;
    private Estate tomorrow;

    internal Forecast(Ledger state, int day, string source = null)
    {
        State = state;
        this.day = day;
        this.source = source;
        Today = new Traffic(state, day, analyze: true);
    }

    internal static Forecast Read(Forecast previous, int day)
    {
        string raw = Ledger.ReadRecord(day);
        if (previous != null && previous.Matches(day, raw)) return previous;
        return new Forecast(Ledger.Decode(day, raw), day, raw);
    }

    internal Traffic Preview(int route, int frequency = -1)
    {
        var key = (route, frequency);
        if (!previews.TryGetValue(key, out var result))
            previews[key] = result = new Traffic(State, day, route, frequency);
        return result;
    }

    // Retain just the current table. Ship schedules can be large.
    internal List<Investment> Options(bool station, int id)
    {
        if (options == null || selection != (station, id))
        {
            options = station ? Investment.StationOptions(State, day, id) : Investment.RouteOptions(State, day, id);
            selection = (station, id);
        }
        return options;
    }

    // Compare only on request. Changing lines never retains another six schedules.
    internal Investment[] PurchaseOptions(int line, int kind, ServiceSpan span = default)
    {
        if (purchases != null && purchaseTarget.Equals((line, kind, span))) return purchases;
        var table = new Investment[Fleet.Models.Length];
        for (int i = 0; i < table.Length; i++)
            table[i] = Investment.Purchase(State, day, i, line, kind, span: span);
        purchaseTarget = (line, kind, span);
        return purchases = table;
    }

    internal int TomorrowRent => TomorrowLand().Rent;

    internal Estate TomorrowLand()
    {
        if (tomorrow == null)
        {
            tomorrow = State.Land.Copy();
            tomorrow.Advance(Today, day);
        }
        return tomorrow;
    }
}
