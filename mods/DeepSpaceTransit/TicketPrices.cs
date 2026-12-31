using System;
using System.Text;

namespace DeepSpaceTransit;

// Each service can keep the original (possibly different) fares on its
// individual legs until the owner explicitly prices that class on this line.
internal readonly struct TicketPrices
{
    private readonly int local, express, limited;
    internal bool Changed => local != 0 || express != 0 || limited != 0;
    private TicketPrices(int a, int b, int c) { local = a; express = b; limited = c; }

    internal int Index(int kind) => (kind switch { 0 => local, 1 => express, 2 => limited, _ => throw Ledger.Invalid() }) - 1;

    internal TicketPrices Set(int kind, int tier)
    {
        if (tier < -1 || tier >= Infrastructure.Percent.Length) throw Ledger.Invalid();
        int value = tier + 1;
        return kind switch
        {
            0 => new TicketPrices(value, express, limited),
            1 => new TicketPrices(local, value, limited),
            2 => new TicketPrices(local, express, value),
            _ => throw Ledger.Invalid()
        };
    }

    internal void Write(StringBuilder data)
    {
        if (Changed) data.Append(',').Append(local).Append(express).Append(limited);
    }

    internal static TicketPrices Read(string value)
    {
        if (value.Length != 3 || value == "000") throw Ledger.Invalid();
        foreach (char c in value) if (c < '0' || c > '5') throw Ledger.Invalid();
        return new TicketPrices(value[0] - '0', value[1] - '0', value[2] - '0');
    }
}

// A shared track can sell tickets at different prices on the same day.
// Only record riders who paid a non-default fare. All other riders can still
// be priced by the historical per-segment rule from the v13 report.
internal sealed class FareMix
{
    private readonly int[] counts = new int[15];

    internal void Add(int kind, int tier) => counts[kind * 5 + tier]++;

    internal int Adjustment(int id, int fare, int riders, int express, int limited)
    {
        int change = 0;
        int Price(int tier, int kind) => HistoricalRules.TicketPrice(id, tier, kind);
        for (int k = 0; k < 3; k++)
        {
            int remaining = k == 0 ? riders - express - limited : k == 1 ? express : limited;
            int original = Price(fare, k);
            for (int i = 0; i < 5; i++)
            {
                int count = counts[k * 5 + i];
                if (count == 0) continue;
                if (i == fare || count > remaining) throw Ledger.Invalid();
                remaining -= count;
                change += count * (Price(i, k) - original);
            }
        }
        return change;
    }

    internal void Write(StringBuilder data)
    {
        data.Append(':');
        for (int i = 0; i < counts.Length; i++)
            if (counts[i] > 0) data.Append((char)('a' + i)).Append(counts[i]);
    }

    internal static FareMix Read(string text)
    {
        if (text.Length < 2 || text.Length > 90) throw Ledger.Invalid();
        var result = new FareMix();
        int previous = -1;
        for (int p = 0; p < text.Length;)
        {
            int key = text[p++] - 'a';
            if (key <= previous || key >= result.counts.Length || p == text.Length || text[p] == '0')
                throw Ledger.Invalid();
            int start = p;
            while (p < text.Length && text[p] >= '0' && text[p] <= '9') p++;
            result.counts[key] = Ledger.Number(text.Substring(start, p - start));
            previous = key;
        }
        return result;
    }
}
