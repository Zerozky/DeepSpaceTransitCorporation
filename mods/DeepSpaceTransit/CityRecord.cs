using System;
using System.Globalization;
using System.Text;

namespace DeepSpaceTransit;

internal sealed partial class Cities
{
    // One section, independent of the revenue history. A migrated company
    // starts with C0 until its first v0.8 settlement.
    internal void Write(StringBuilder data)
    {
        data.Append("|C").Append(Week.Count);
        if (Week.Count == 0) return;
        foreach (var c in Towns)
        {
            data.Append(FormattableString.Invariant($";{c.Residents},{c.Jobs},{c.Prosperity},{c.Strength},{c.ServiceDays},{c.Disconnected},{c.Homes},{c.Offices},{c.Shops},{c.Hotels},{(int)c.Construction},{c.Remaining}"));
        }
        foreach (var d in Week)
        {
            data.Append(';').Append(d.Day);
            for (int i = 0; i < Towns.Length; i++)
                data.Append(FormattableString.Invariant($",{d.Population[i]},{d.Internal[i]},{d.Jobs[i]},{d.Prosperity[i]}"));
        }
    }

    internal void Read(string record, int lastDay, int count, int version)
    {
        if (record == "C0") return;
        var rows = record.Split(';');
        int days = rows.Length - 1 - count;
        if (days < 1 || days > 7 || rows[0] != $"C{days}") throw Ledger.Invalid();
        int residents = 0;
        for (int i = 0; i < count; i++)
        {
            var f = rows[i + 1].Split(',');
            if (f.Length != 12) throw Ledger.Invalid();
            var c = Towns[i];
            int Field(int k, int min, int max)
            {
                int value = Ledger.Number(f[k]);
                return value < min || value > max ? throw Ledger.Invalid() : value;
            }
            c.Residents = Field(0, PopulationFloor(i, count == 10), MaxResidents);
            residents += c.Residents;
            c.Jobs = Field(1, JobsFloor(i, count == 10), 120000);
            c.Prosperity = Field(2, 10, 160);
            c.Strength = Field(3, 0, 100);
            c.ServiceDays = Field(4, 0, Math.Min(lastDay, 1000000));
            c.Disconnected = Field(5, 0, c.ServiceDays == 0 ? 0 : Math.Min(365, lastDay - c.ServiceDays));
            c.Homes = Field(6, 0, MaxBuildings);
            c.Offices = Field(7, 0, MaxBuildings);
            c.Shops = Field(8, 0, MaxBuildings);
            c.Hotels = Field(9, 0, MaxBuildings);
            c.Construction = (Use)Field(10, 0, 4);
            int duration = c.Construction switch { Use.Land => 0, Use.Housing => 4, Use.Hotel => 7, _ => 5 };
            c.Remaining = Field(11, duration == 0 ? 0 : 1, duration);
            if (c.Buildings + (duration > 0 ? 1 : 0) > Math.Min(MaxBuildings, c.ServiceDays / 7)) throw Ledger.Invalid();
        }
        for (int i = count; i < Towns.Length; i++)
            Towns[i].Residents = Network.Stations[i].Population;
        if (residents > (count == 10 ? 440000 : SystemLimit)) throw Ledger.Invalid();
        int previous = Math.Max(0, lastDay - 7);
        for (int r = 1 + count; r < rows.Length; r++)
        {
            var f = rows[r].Split(',');
            if (f.Length != 1 + count * 4) throw Ledger.Invalid();
            int date = Ledger.Number(f[0]);
            if (date <= previous || date > lastDay) throw Ledger.Invalid();
            previous = date;
            var d = new CityChange(date);
            int Signed(int k, int limit)
            {
                if (!int.TryParse(f[k], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) ||
                    n < -limit || n > limit) throw Ledger.Invalid();
                return n;
            }
            int balance = 0;
            for (int i = 0; i < count; i++)
            {
                int k = 1 + i * 4;
                // Preserve old limits. Each extra parcel can open in the same
                // night, contributing up to 180 move-ins, 4200 jobs or 33 vitality.
                int extra = version < 11 ? 0 : Estate.Count(i) - 8;
                int moves = count == 10 ? 1400 : 2400 + extra * 180;
                d.Population[i] = Signed(k, moves);
                d.Internal[i] = Signed(k + 1, moves);
                d.Jobs[i] = Signed(k + 2, count == 10 ? 18000 : 36000 + extra * 4200);
                d.Prosperity[i] = Signed(k + 3, count == 10 ? 150 : 300 + extra * 33);
                if (d.Internal[i] < Math.Min(0, d.Population[i]) || d.Internal[i] > Math.Max(0, d.Population[i]))
                    throw Ledger.Invalid();
                balance += d.Internal[i];
            }
            if (balance != 0) throw Ledger.Invalid();
            Week.Add(d);
        }
        if (previous != lastDay) throw Ledger.Invalid();
    }
}
