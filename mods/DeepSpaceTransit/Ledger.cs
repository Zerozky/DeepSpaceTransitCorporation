using System;
using System.Globalization;
using System.Text;

namespace DeepSpaceTransit;

internal sealed class Service
{
    // v11 reserves frequency 3 for physical track without automatic shuttles.
    internal const int FleetOnly = 3;
    internal int Opened, Last, Count;
    internal long Earnings;
    internal int Frequency = 1, Grade = 1, Fare = 2, Remaining;
    internal Service Copy() => (Service)MemberwiseClone();
    internal int LastRiders = -1, LastNet;
    internal bool Running;
    internal bool Built => Opened > 0;
    internal string Status => !Built ? Tr("待建") : Running ? Tr("运营") : Tr("停运");
}

internal sealed class Ledger
{
    internal const int BaseVersion = 13, GrowthVersion = 16, CurrentVersion = GrowthVersion;
    // Stay readable by the subscribed v0.22 package while the company uses
    // only its features. Never drop mixed-fare detail still needed by a report.
    internal bool NeedsExtensions =>
        Fleet.Routes.Exists(route => route.Prices.Changed) ||
        Array.Exists(Equipment, mask => (int)mask > 31) ||
        Array.Exists(Land.Plots, plot => plot.Use > Use.Shop) ||
        History.Days.Exists(day => day.MixedFares);
    internal const string ModId = "zeroz_deep_space_transit";
    internal const string Key = "company";
    internal readonly Estate Land;
    internal Fleet Fleet = new();
    internal readonly Reports History = new Reports();
    internal readonly Service[] Lines = new Service[Network.Routes.Length];
    internal readonly int[] Levels = new int[Network.Stations.Length];
    internal bool HasTracks => Array.Exists(Lines, line => line.Built);
    internal bool CanStartService => !HasTracks && Fleet.Routes.Count == 0 && Fleet.Ships.Count == 0;

    internal readonly Facility[] Equipment = new Facility[Network.Stations.Length];

    internal Ledger CopyForPlan()
    {
        var copy = new Ledger(Land.Copy()) { Fleet = Fleet.Copy() };
        Levels.CopyTo(copy.Levels, 0);
        Equipment.CopyTo(copy.Equipment, 0);
        for (int i = 0; i < Lines.Length; i++) copy.Lines[i] = Lines[i].Copy();
        return copy;
    }

    private Ledger(Estate land = null)
    {
        Land = land ?? new Estate();
        for (int i = 0; i < Lines.Length; i++) Lines[i] = new Service();
    }

    private const string FacilityCodes = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    internal string Encode()
    {
        // The starting market must survive even a purchase before the first
        // night (C0). Older readers would reject the new population floors.
        int version = !Land.Region.Classic ? GrowthVersion :
            Fleet.Ships.Exists(v => !HistoricalRules.ValidShipLoss(14, v)) ||
            History.Days.Exists(d => !d.FitsCosts(14, Fleet.NextShip))
            ? 15 : NeedsExtensions ? 14 : BaseVersion;
        var data = new StringBuilder().Append(version).Append('|');
        foreach (int level in Levels) data.Append((char)('0' + level));
        for (int i = 0; i < Lines.Length; i++)
        {
            Service line = Lines[i];
            if (line.Built)
                data.Append(FormattableString.Invariant($"|{i},{line.Opened},{(line.Running ? 1 : 0)},{line.Last},{line.Count},{line.Earnings},{line.Frequency},{line.LastRiders},{line.LastNet},{line.Grade},{line.Fare},{line.Remaining}"));
        }
        Land.Write(data);
        data.Append("|F");
        foreach (var mask in Equipment)
        {
            if (version >= 14) data.Append(((int)mask).ToString("X2", CultureInfo.InvariantCulture));
            else data.Append(FacilityCodes[(int)mask]);
        }
        Fleet.Write(data);
        Land.Region.Write(data);
        History.Write(data);
        return data.ToString();
    }

    internal static InvalidOperationException Invalid() =>
        new(Tr("公司记录异常或版本较新，已停止操作并保留原数据。"));

    internal static int Number(string s) =>
        int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : throw Invalid();

    private void ReadLine(int id, string[] fields, int day, int version) =>
        HistoricalRules.ReadLine(Lines, id, fields, day, version);

    internal static Ledger Load(int day) => Decode(day, ReadRecord(day));

    internal static string ReadRecord(int day)
    {
        if (day < 1 || !GameAccount.Ready)
            throw new InvalidOperationException(Tr("请等待读档完成。"));

        return GameAccount.Current.Read();
    }

    internal static Ledger Decode(int day, string raw)
    {
        if (day < 1) throw Invalid();
        if (raw == null) return new Ledger();
        string[] parts = raw.Split('|');
        int version = Number(parts[0]);
        var ledger = new Ledger(new Estate(version < GrowthVersion));
        if (parts[0] == "1" && parts.Length == 5)
        {
            ledger.ReadLine(0, parts, day, 1);
            ledger.Levels[0] = ledger.Levels[1] = 1;
            return ledger;
        }
        if (parts[0].Length != (version >= 10 ? 2 : 1)) throw Invalid();
        int stations = version < 10 ? 10 : ledger.Levels.Length;
        if (version < 2 || version > CurrentVersion) throw Invalid();
        if (parts.Length < (version >= 4 ? 4 : 3) ||
            parts.Length > ledger.Lines.Length + (version >= 4 ? ledger.Land.Plots.Length + 4 : 2) +
                (version >= 5 ? Reports.Limit + Math.Min(version, 8) - 4 : 0) ||
            parts[1].Length != stations) throw Invalid();
        int iPart = 2;
        while (iPart < parts.Length)
        {
            string[] fields = parts[iPart].Split(',');
            if (version >= 4 && fields.Length == 3) break;
            if (fields.Length != (version == 2 ? 6 : version >= 6 ? 12 : 9)) throw Invalid();
            ledger.ReadLine(Number(fields[0]), fields, day, version);
            iPart++;
        }
        if (version >= 4)
        {
            if (iPart + 1 >= parts.Length) throw Invalid();
            ledger.Land.Read(parts[iPart], parts[iPart + 1], day, stations, version);
            for (iPart += 2; iPart < parts.Length; iPart++)
            {
                if (!parts[iPart].StartsWith("P", StringComparison.Ordinal)) break;
                ledger.Land.ReadPlot(parts[iPart].Split(','), version);
            }
            if (version >= 6)
            {
                int width = version >= 14 ? 2 : 1;
                if (iPart >= parts.Length || parts[iPart].Length != stations * width + 1 || parts[iPart][0] != 'F')
                    throw Invalid();
                for (int i = 0; i < stations; i++)
                {
                    if (version < 14) ledger.Equipment[i] = (Facility)FacilityCodes.IndexOf(parts[iPart][i + 1]);
                    else
                    {
                        if (!int.TryParse(parts[iPart].Substring(i * 2 + 1, 2), NumberStyles.AllowHexSpecifier,
                            CultureInfo.InvariantCulture, out int bits)) throw Invalid();
                        ledger.Equipment[i] = (Facility)bits;
                    }
                }
                iPart++;
            }
            if (version >= 7)
            {
                if (iPart >= parts.Length) throw Invalid();
                ledger.Fleet.Read(parts[iPart++], ledger, day, version);
            }
            if (version >= 8)
            {
                if (iPart >= parts.Length) throw Invalid();
                ledger.Land.Region.Read(parts[iPart++], ledger.Land.LastDay, stations, version);
            }
            if (version >= 5) ledger.History.Read(parts, iPart, ledger, version);
            else if (iPart != parts.Length) throw Invalid();
        }
        for (int i = 0; i < stations; i++)
        {
            int level = parts[1][i] - '0';
            if (level < 0 || level > (version >= 6 ? 5 : 3) || (level == 0) != (ledger.At(i, false) == 0) ||
                (uint)ledger.Equipment[i] > (version >= 14 ? 127 : 31) ||
                ((ledger.Equipment[i] & Facility.Special) != 0 && Specialty.At(i) == null) ||
                Infrastructure.Used(ledger.Equipment[i]) > Infrastructure.Slots(level) ||
                (version < 6 && level == 3 && Network.Degree(i) <= 2) || ledger.At(i, true) > Network.Capacity(level))
                throw Invalid();
            ledger.Levels[i] = level;
        }
        return ledger;
    }

    internal int At(int station, bool runningOnly)
    {
        int n = 0;
        for (int i = 0; i < Lines.Length; i++)
            if (Network.Routes[i].Other(station) >= 0 && (runningOnly ? Lines[i].Running : Lines[i].Built)) n++;
        return n;
    }

    internal int FullStation(Route route)
    {
        bool Full(int id) => Levels[id] > 0 && At(id, true) >= Network.Capacity(Levels[id]);
        return Full(route.A) ? route.A : Full(route.B) ? route.B : -1;
    }

    internal bool CanUpgrade(int id) => Levels[id] > 0 && Levels[id] < 5;

    private void Commit(int delta) => GameAccount.Current.Commit(Encode(), delta);

    internal void OpenLine(int id, int day)
    {
        Route route = Network.Routes[id];
        RequireSlot(route);
        Lines[id] = new Service { Opened = day, Running = true, Frequency = Service.FleetOnly };
        if (Levels[route.A] == 0) Levels[route.A] = 1;
        if (Levels[route.B] == 0) Levels[route.B] = 1;
    }

    private void RequireSlot(Route route)
    {
        int full = FullStation(route);
        if (full >= 0) throw new InvalidOperationException(Phrase(Network.Stations[full].Short, Tr("已满，请升级或暂停其他航线。")));
    }

    internal static void Upgrade(int id, int expectedLevel)
    {
        int day = GameAccount.Day;
        Ledger current = Load(day);
        if (!current.CanUpgrade(id) || current.Levels[id] != expectedLevel) return;
        Invest(Investment.Expand(current, day, id));
    }

    internal static void Invest(Investment order)
    {
        int day = GameAccount.Day;
        var current = Load(day);
        if (day != order.Day || current.Encode() != order.Source.Encode())
            throw new InvalidOperationException(Tr("公司情况已变化，请重新查看方案。"));
        order.Apply(current, false);
        current.Commit(-order.Cost);
    }

    internal static void SetRunning(int id, bool running)
    {
        Ledger current = Load(GameAccount.Day);
        Service line = current.Lines[id];
        if (!line.Built || line.Running == running) return;
        if (running) current.RequireSlot(Network.Routes[id]);
        line.Running = running;
        current.Commit(0);
    }

    internal static void Buy(int id, int quote)
    {
        Ledger current = Load(GameAccount.Day);
        if (current.Acquire(id, quote)) current.Commit(-quote);
    }

    internal bool Acquire(int id, int quote)
    {
        var plot = Land.Plots[id];
        if (plot.Owned) return false;
        if (Land.Value(id) != quote) throw new InvalidOperationException(Tr("报价已变化，请重新确认。"));
        plot.Owned = true;
        return true;
    }

    internal static void Develop(int id, Use use)
    {
        Ledger current = Load(GameAccount.Day);
        int cost = current.StartProject(id, use);
        current.Commit(-cost);
    }

    internal int StartProject(int id, Use use)
    {
        var plot = Land.Plots[id];
        if (!plot.Owned || plot.Use != Use.Land || !Specialty.Available(Estate.StationOf(id), use))
            throw new InvalidOperationException(Tr("只能在自有空地上建设。"));
        plot.Use = use;
        plot.Remaining = plot.Project.Nights;
        return plot.Project.Cost;
    }

    internal static void Demolish(Demolition order)
    {
        int day = GameAccount.Day;
        var current = Load(day);
        order.Apply(current, day);
        current.Commit(-order.Cost);
    }

    internal static void Sell(int id, int quote)
    {
        Ledger current = Load(GameAccount.Day);
        var plot = current.Land.Plots[id];
        if (!plot.Owned) return;
        if (plot.Remaining > 0) throw new InvalidOperationException(Tr("竣工后才可转售。"));
        if (current.Land.Sale(id) != quote) throw new InvalidOperationException(Tr("报价已变化，请重新确认。"));
        plot.Owned = false;
        current.Commit(quote);
    }

    // Routes now share the same passengers. Once a network has settled, even
    // adding a route must not let the same passengers travel twice that day.
    internal bool Settled(int day)
    {
        if (Land.LastDay == day) return true;
        foreach (var line in Lines)
            if (line.Last == day) return true;
        return false;
    }

    internal static int Settle()
    {
        if (!GameAccount.Ready) return 0;
        int day = GameAccount.Day;
        Ledger current = Load(day);
        var report = DailySimulation.Advance(current, day);
        if (report == null) return 0;
        current.Commit(report.Paid);
        return report.Paid;
    }
}
