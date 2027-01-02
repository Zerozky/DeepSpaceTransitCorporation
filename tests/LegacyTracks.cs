using System;

namespace DeepSpaceTransit;

// Only historical saves can provide local services without ships. Build such
// fixtures here so the game has no code path to order a new one.
internal static class LegacyTracks
{
    // Empty historical company. Keep v13-v15 migration, legacy shuttles and
    // high-load routing fixtures on the market that produced their receipts.
    internal const string Empty = "4|0000000000|0,0,0|100,100,100,100,100,100,100,100,100,100";

    internal static void OpenLegacyLine(this Ledger state, int id, int day)
    {
        state.OpenLine(id, day);
        state.Lines[id].Frequency = 1;
    }

    internal static void Build(int id)
    {
        int day = GameAccount.Day;
        var current = Ledger.Load(day);
        if (current.Lines[id].Built) return;
        Ledger.Invest(Investment.Construct(current, day, id));
        SetFrequency(id, 1);
    }

    // Older fixtures also repriced a physical segment, before tickets
    // belonged to individual services.
    internal static System.Collections.Generic.List<Investment> Options(Ledger source, int day, int id)
    {
        var options = Investment.RouteOptions(source, day, id);
        if (!source.Lines[id].Built) return options;
        for (int i = 0; i < Infrastructure.Fares.Length; i++)
        {
            int fare = i;
            if (fare != source.Lines[id].Fare)
                options.Add(new Investment(source, day, Infrastructure.Fares[fare], "", 0, l => l.Lines[id].Fare = fare));
        }
        return options;
    }

    internal static void SetFrequency(int id, int frequency)
    {
        var current = Ledger.Load(GameAccount.Day);
        var line = current.Lines[id];
        if (!line.Built || line.Frequency == frequency) return;
        if ((uint)frequency > 2) throw new InvalidOperationException("Invalid legacy frequency");
        line.Frequency = frequency;
        GameAccount.Current.Commit(current.Encode(), 0);
    }
}
