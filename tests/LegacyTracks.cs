using System;

namespace DeepSpaceTransit;

// Only historical saves can provide local services without ships. Build such
// fixtures here so the game has no code path to order a new one.
internal static class LegacyTracks
{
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
