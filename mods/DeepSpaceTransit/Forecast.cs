using System.Collections.Generic;

namespace DeepSpaceTransit;

// Scoped to one window and one immutable source record. Never used to commit an order.
internal sealed class Forecast
{
    internal readonly Ledger State;
    internal readonly Traffic Today;
    private readonly int day;
    private readonly string source;
    private readonly Dictionary<(int route, int frequency), Traffic> previews = new();
    private (bool station, int id) selection;
    private List<Investment> options;
    private Estate tomorrow;
    private bool advanced;

    internal Forecast(Ledger state, int day, string source = null)
    {
        State = state;
        this.day = day;
        this.source = source;
        Today = new Traffic(state, day);
    }

    internal static Forecast Read(Forecast previous, int day)
    {
        string raw = Ledger.ReadRecord(day);
        if (previous != null && previous.day == day && previous.source == raw) return previous;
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

    private Estate Properties()
    {
        if (tomorrow == null)
        {
            tomorrow = State.Land.Copy();
            tomorrow.AdvanceProperties(Today, day);
        }
        return tomorrow;
    }

    internal int TomorrowRent => Properties().Rent;

    internal Estate TomorrowLand()
    {
        var land = Properties();
        if (!advanced)
        {
            land.Region.Advance(land, Today, day);
            advanced = true;
        }
        return land;
    }
}
