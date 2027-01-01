using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DeepSpaceTransit;

internal sealed class Hull
{
    private readonly string name;
    internal string Name => Tr(name);
    internal readonly int Seats, Speed, Price, BaseUpkeep;
    internal Hull(string name, int seats, int speed, int price, int upkeep)
    {
        this.name = name;
        Seats = seats;
        Speed = speed;
        Price = price;
        BaseUpkeep = upkeep;
    }

    // One seat on one scheduled leg is one unit, occupied or empty.
    internal int DailyCost(int legs, int departures) =>
        BaseUpkeep + (Seats * legs * departures + 24) / 48;
}

// A vehicle is either berthed (Line == 0) or assigned to exactly one service.
internal sealed class Vessel
{
    internal int Id, Model, Line, Class, Days;
    internal ServiceSpan Span;
    internal long Riders, Earnings;
    internal Hull Spec => Fleet.Models[Model];
    internal int Sale => Spec.Price * 7 / 10;
    internal Vessel Copy() => (Vessel)MemberwiseClone();
}

internal sealed class Itinerary
{
    internal int Id, Color, Express, Limited;
    internal TicketPrices Prices;
    internal bool Paused;
    internal string StoredName { get; private set; }
    internal string Name
    {
        get => Words.LineName(StoredName);
        set => StoredName = value;
    }
    internal int[] Path = Array.Empty<int>();

    internal const int MaxStops = 31;
    internal bool Closed => Path.Length >= 4 && Path[0] == Path[Path.Length - 1];

    internal static Itinerary NewLine(Fleet fleet) => new()
    {
        Name = $"星际 {fleet.NextLine:00} 线", Color = fleet.Routes.Count % Fleet.Colors.Length
    };

    internal Itinerary Copy()
    {
        var copy = (Itinerary)MemberwiseClone();
        copy.Path = (int[])Path.Clone();
        return copy;
    }

    internal bool Calls(int index, int kind) => index == 0 || index == Path.Length - 1 || kind == 0 ||
        ((kind == 1 ? Express : Limited) & (1 << index)) != 0;

    internal bool ToggleCall(int index, int kind)
    {
        if (index <= 0 || index >= Path.Length - 1 || kind is not (1 or 2)) return false;
        int next = (kind == 1 ? Express : Limited) ^ (1 << index);
        if (Closed && next == 0) return false;
        if (kind == 1) Express = next;
        else Limited = next;
        return true;
    }

    internal int Edge(int index)
    {
        for (int i = 0; i < Network.Routes.Length; i++)
            if (Network.Routes[i].Other(Path[index]) == Path[index + 1]) return i;
        throw Ledger.Invalid();
    }

    internal void Validate(Ledger ledger)
    {
        if (Id < 1 || !Fleet.ValidColor(Color) || Path.Length < 2 || Path.Length > MaxStops ||
            string.IsNullOrWhiteSpace(StoredName) || StoredName.Length > 10) throw Ledger.Invalid();
        foreach (char c in StoredName)
            if (!char.IsLetterOrDigit(c) && c != ' ' && c != '-' && c != '·') throw Ledger.Invalid();
        if (Closed && (Express == 0 || Limited == 0))
            throw new InvalidOperationException(Tr("环线急行、特急各需至少一个中途停靠站。"));
        int interior = (1 << (Path.Length - 1)) - 2;
        if (((Express | Limited) & ~interior) != 0) throw Ledger.Invalid();
        var seen = new bool[Network.Stations.Length];
        for (int i = 0; i < Path.Length; i++)
        {
            int station = Path[i];
            if ((uint)station >= Network.Stations.Length || (seen[station] && !(Closed && i == Path.Length - 1))) throw Ledger.Invalid();
            seen[station] = true;
            if (i > 0 && !ledger.Lines[Edge(i - 1)].Built) throw Ledger.Invalid();
        }
    }
}

internal sealed class Fleet
{
    internal const int LegacyMaxShips = 32, MaxLines = 12, LargestHull = 480;
    internal static readonly Words.Names Classes = new(new[] { "普通", "急行", "特急" });
    internal static readonly int[] Multipliers = { 100, 120, 160 };
    internal static readonly int[] Colors = { 0x5EE4C7, 0xFFC75E, 0xFF897C, 0x86C5FF, 0xD99EFF, 0xBADA65,
        0xFF688E, 0x65D8FF, 0xFA9452, 0x7D8FFF, 0xF76CE0, 0x72EE92, 0xE6F46A, 0xC49977, 0xFAFCFF };
    internal static bool ValidColor(int color) => (uint)color < Colors.Length || (color >> 24) == 1;
    internal static int Color(int color) => color < Colors.Length ? Colors[color] : color & 0xFFFFFF;
    internal static readonly Hull[] Models =
    {
        new("小型接驳船", 64, 90, 80, 3), new("标准通勤船", 120, 100, 180, 6),
        new("大型客运船", 240, 90, 360, 10), new("高速客运船", 160, 140, 520, 13),
        new("豪华特急船", 144, 180, 900, 19), new("巨型星际客轮", LargestHull, 110, 1500, 27)
    };
    internal readonly List<Itinerary> Routes = new();
    internal readonly List<Vessel> Ships = new();
    internal int NextShip = 1, NextLine = 1;

    internal Itinerary Route(int id) => Routes.Find(l => l.Id == id) ?? throw Ledger.Invalid();
    internal Vessel Ship(int id) => Ships.Find(v => v.Id == id) ?? throw Ledger.Invalid();

    internal Fleet Copy()
    {
        var result = new Fleet { NextShip = NextShip, NextLine = NextLine };
        foreach (var v in Ships) result.Ships.Add(v.Copy());
        foreach (var l in Routes) result.Routes.Add(l.Copy());
        return result;
    }

    internal void Validate(Ledger ledger, int day, int version = Ledger.CurrentVersion)
    {
        if (NextShip < 1 || NextLine < 1 || (version < 11 && Ships.Count > LegacyMaxShips) || Routes.Count > MaxLines) throw Ledger.Invalid();
        int last = 0;
        foreach (var route in Routes)
        {
            route.Validate(ledger);
            if ((version < 10 && route.Closed) || (version < 11 && route.Color >= 6)) throw Ledger.Invalid();
            if (route.Id <= last || route.Id >= NextLine) throw Ledger.Invalid();
            last = route.Id;
        }
        last = 0;
        long dailyLimit = (version < 10 ? 9L : Itinerary.MaxStops - 1L) * HistoricalRules.Capacity(version, 4);
        foreach (var v in Ships)
        {
            if (v.Id <= last || v.Id >= NextShip || (uint)v.Model >= Models.Length || (uint)v.Class > 2 ||
                (v.Line == 0 && v.Class != 0) || v.Days < 0 || v.Days > day || v.Riders < 0 ||
                v.Riders > dailyLimit * v.Days || !HistoricalRules.ValidShipLoss(version, v) ||
                v.Earnings > dailyLimit * v.Days) throw Ledger.Invalid();
            if (v.Line != 0)
            {
                var line = Route(v.Line);
                if (!v.Span.Full && (version < 12 || v.Span.Last >= line.Path.Length ||
                    (v.Span.First == 0 && v.Span.Last == line.Path.Length - 1))) throw Ledger.Invalid();
            }
            else if (!v.Span.Full) throw Ledger.Invalid();
            last = v.Id;
        }
    }

    internal void Write(StringBuilder buffer)
    {
        buffer.Append(FormattableString.Invariant($"|V{NextShip},{NextLine}"));
        foreach (var l in Routes)
        {
            buffer.Append(FormattableString.Invariant($";L{l.Id},{l.Color},{l.Express},{l.Limited},1,{(l.Paused ? 1 : 0)},{l.StoredName},"));
            buffer.Append(string.Join(".", l.Path));
            l.Prices.Write(buffer);
        }
        foreach (var v in Ships)
        {
            buffer.Append(FormattableString.Invariant($";S{v.Id},{v.Model},{v.Line},{v.Class},{v.Days},{v.Riders},{v.Earnings}"));
            if (!v.Span.Full) buffer.Append(FormattableString.Invariant($",{v.Span.First},{v.Span.Last}"));
        }
    }

    internal void Read(string data, Ledger ledger, int day, int version)
    {
        var rows = data.Split(';');
        if (version < 11 && rows.Length > 1 + MaxLines + LegacyMaxShips) throw Ledger.Invalid();
        for (int i = 0; i < rows.Length; i++)
        {
            if (rows[i].Length < 2) throw Ledger.Invalid();
            var f = rows[i].Substring(1).Split(',');
            int Num(int k) => Ledger.Number(f[k]);
            bool Flag(int k) => f[k] switch { "0" => false, "1" => true, _ => throw Ledger.Invalid() };
            char type = rows[i][0];
            if (i == 0 && type == 'V' && f.Length == 2) { NextShip = Num(0); NextLine = Num(1); }
            else if (i > 0 && type == 'L' && (f.Length == 8 || (version >= 14 && f.Length == 9)))
            {
                var path = version >= 10 ? Array.ConvertAll(f[7].Split('.'), Ledger.Number) : new int[f[7].Length];
                if (version < 10)
                    for (int k = 0; k < path.Length; k++) path[k] = f[7][k] - '0';
                // v7–v13 used field 4 to opt into extra shuttles. Read both valid
                // values but always write fleet operation for older readers.
                _ = Flag(4);
                Routes.Add(new Itinerary { Id = Num(0), Color = Num(1), Express = Num(2), Limited = Num(3),
                    Paused = Flag(5), Name = f[6], Path = path, Prices = f.Length == 9 ? TicketPrices.Read(f[8]) : default });
            }
            else if (i > 0 && type == 'S' && (f.Length == 7 || (version >= 12 && f.Length == 9)) &&
                long.TryParse(f[5], NumberStyles.None, CultureInfo.InvariantCulture, out long riders) &&
                long.TryParse(f[6], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long net))
                Ships.Add(new Vessel { Id = Num(0), Model = Num(1), Line = Num(2), Class = Num(3),
                    Days = Num(4), Riders = riders, Earnings = net,
                    Span = f.Length == 7 ? default : ServiceSpan.Read(Route(Num(2)), Num(7), Num(8)) });
            else throw Ledger.Invalid();
        }
        Validate(ledger, day, version);
    }

    internal void Settle(Traffic traffic)
    {
        if (!traffic.Dispatch) return;
        foreach (var run in traffic.Runs)
        {
            var ship = run.Ship;
            ship.Days++;
            ship.Riders += run.Boardings;
            ship.Earnings += run.Net;
        }
    }
}
