using System;
using System.Globalization;
using System.Text;

namespace DeepSpaceTransit;

internal sealed class Service
{
    internal int Opened, Last, Count;
    internal long Earnings;
    internal int Frequency = 1;
    internal int LastRiders = -1, LastNet;
    internal bool Running;
    internal bool Built => Opened > 0;
    internal string Status => !Built ? "待建" : Running ? "运营" : "停运";
}

internal sealed class Ledger
{
    internal const string ModId = "zeroz_deep_space_transit";
    internal const string Key = "company";
    internal readonly Estate Land = new Estate();
    internal readonly Reports History = new Reports();
    internal readonly Service[] Lines = new Service[Network.Routes.Length];
    internal readonly int[] Levels = new int[Network.Stations.Length];

    private Ledger()
    {
        for (int i = 0; i < Lines.Length; i++) Lines[i] = new Service();
    }

    private string Encode()
    {
        var data = new StringBuilder("5|");
        foreach (int level in Levels) data.Append((char)('0' + level));
        for (int i = 0; i < Lines.Length; i++)
        {
            Service line = Lines[i];
            if (line.Built)
                data.Append(FormattableString.Invariant($"|{i},{line.Opened},{(line.Running ? 1 : 0)},{line.Last},{line.Count},{line.Earnings},{line.Frequency},{line.LastRiders},{line.LastNet}"));
        }
        Land.Write(data);
        History.Write(data);
        return data.ToString();
    }

    internal static InvalidOperationException Invalid() =>
        new("公司记录异常或版本较新，已停止操作并保留原数据。");

    internal static int Number(string s) =>
        int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : throw Invalid();

    private void ReadLine(int id, string[] fields, int day, int version)
    {
        if ((uint)id >= Lines.Length || Lines[id].Built) throw Invalid();
        Service line = Lines[id];
        line.Opened = Number(fields[1]);
        line.Running = fields[2] switch { "1" => true, "0" => false, _ => throw Invalid() };
        line.Last = Number(fields[3]);
        line.Count = Number(fields[4]);
        if (line.Opened < 1 || line.Opened > day || line.Last > day ||
            (line.Count == 0 ? line.Last != 0 : line.Last < line.Opened || line.Count > line.Last - line.Opened + 1))
            throw Invalid();
        if (version == 1)
        {
            line.Earnings = 10L * line.Count;
            return;
        }
        var route = Network.Routes[id];
        if (!long.TryParse(fields[5], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out line.Earnings))
            throw Invalid();
        if (version == 2)
        {
            if (line.Earnings != (long)route.LegacyNet * line.Count) throw Invalid();
            return;
        }
        line.Frequency = Number(fields[6]);
        line.LastRiders = fields[7] == "-1" ? -1 : Number(fields[7]);
        if (line.Frequency > 2 || line.LastRiders > Traffic.Seats(2) ||
            !int.TryParse(fields[8], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out line.LastNet))
            throw Invalid();
        // A migrated line has no passenger count until the first v0.3 settlement.
        if (line.LastRiders < 0)
        {
            if (line.LastNet != 0 || line.Earnings != (long)route.LegacyNet * line.Count) throw Invalid();
            return;
        }
        int revenue = (line.LastRiders * route.Rate + 50) / 100;
        // The last trip may still be a v0.3/v0.4 reduced service after migration.
        bool possible = line.LastRiders <= Traffic.Seats(0) &&
                        line.LastNet == revenue - (route.Expenses * 70 + 50) / 100;
        for (int f = 0; f <= 2; f++)
            if (line.LastRiders <= Traffic.Seats(f) && line.LastNet == revenue - Traffic.OperatingCost(route, f))
                possible = true;
        long earlier = line.Count - 1L;
        if (!possible || earlier < 0 || line.Earnings < line.LastNet - earlier * Traffic.OperatingCost(route, 2) ||
            line.Earnings > line.LastNet + earlier * 2 * route.Rate) throw Invalid();
    }

    internal static Ledger Load(int day)
    {
        if (day < 1 || !PlayerStore.HasInstance)
            throw new InvalidOperationException("请等待读档完成。");

        var ledger = new Ledger();
        string raw = ModHelper.GetModData(ModId, Key, null);
        if (raw == null) return ledger;
        string[] parts = raw.Split('|');
        if (parts[0] == "1" && parts.Length == 5)
        {
            ledger.ReadLine(0, parts, day, 1);
            ledger.Levels[0] = ledger.Levels[1] = 1;
            return ledger;
        }
        int version = parts[0] switch { "2" => 2, "3" => 3, "4" => 4, "5" => 5, _ => throw Invalid() };
        if (parts.Length < (version >= 4 ? 4 : 3) ||
            parts.Length > ledger.Lines.Length + (version >= 4 ? ledger.Land.Plots.Length + 4 : 2) +
                (version == 5 ? Reports.Limit + 1 : 0) ||
            parts[1].Length != ledger.Levels.Length) throw Invalid();
        int iPart = 2;
        while (iPart < parts.Length)
        {
            string[] fields = parts[iPart].Split(',');
            if (version >= 4 && fields.Length == 3) break;
            if (fields.Length != (version == 2 ? 6 : 9)) throw Invalid();
            ledger.ReadLine(Number(fields[0]), fields, day, version);
            iPart++;
        }
        if (version >= 4)
        {
            if (iPart + 1 >= parts.Length) throw Invalid();
            ledger.Land.Read(parts[iPart], parts[iPart + 1], day);
            for (iPart += 2; iPart < parts.Length; iPart++)
            {
                if (!parts[iPart].StartsWith("P", StringComparison.Ordinal)) break;
                ledger.Land.ReadPlot(parts[iPart].Split(','));
            }
            if (version == 5) ledger.History.Read(parts, iPart, ledger);
            else if (iPart != parts.Length) throw Invalid();
        }
        for (int i = 0; i < ledger.Levels.Length; i++)
        {
            int level = parts[1][i] - '0';
            if (level < 0 || level > 3 || (level == 0) != (ledger.At(i, false) == 0) ||
                (level == 3 && Network.Degree(i) <= 2) || ledger.At(i, true) > Network.Capacity(level))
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

    internal bool CanUpgrade(int id) => Levels[id] > 0 && Network.Capacity(Levels[id]) < Network.Degree(id);

    // Called synchronously on the game thread. Both values belong to the same save slot.
    private void Commit(int delta)
    {
        PlayerStore store = PlayerStore.Instance;
        int before = store.GetCash();
        if (delta < 0 && !store.CanPay(-delta))
            throw new InvalidOperationException("信用点不足，尚未扣款。");
        int expected = checked(before + delta);
        string old = ModHelper.GetModData(ModId, Key, null);
        string record = Encode();
        try
        {
            ModHelper.SetModData(ModId, Key, record);
            if (ModHelper.GetModData(ModId, Key, null) != record)
                throw new InvalidOperationException("公司数据写入失败。");
            if (delta < 0) store.PayMoney(-delta, false);
            if (delta > 0) ModHelper.AddCredit(delta, false);
            if (store.GetCash() != expected)
                throw new InvalidOperationException("信用点变动异常。");
        }
        catch
        {
            if (old == null) ModHelper.RemoveModData(ModId, Key);
            else ModHelper.SetModData(ModId, Key, old);
            if (store.GetCash() == expected && delta != 0) store.ModCash(-delta, false);
            throw;
        }
    }

    internal static void Build(int id)
    {
        int day = StoreStation.GetDayCounter();
        Ledger current = Load(day);
        if (current.Lines[id].Built) return;
        Route route = Network.Routes[id];
        current.RequireSlot(route);
        current.Lines[id] = new Service { Opened = day, Running = true };
        if (current.Levels[route.A] == 0) current.Levels[route.A] = 1;
        if (current.Levels[route.B] == 0) current.Levels[route.B] = 1;
        current.Commit(-route.Cost);
    }

    private void RequireSlot(Route route)
    {
        int full = FullStation(route);
        if (full >= 0) throw new InvalidOperationException(Network.Stations[full].Short + "已满，请升级或暂停其他航线。");
    }

    internal static void Upgrade(int id, int expectedLevel)
    {
        Ledger current = Load(StoreStation.GetDayCounter());
        if (!current.CanUpgrade(id) || current.Levels[id] != expectedLevel) return;
        current.Levels[id]++;
        current.Commit(-Network.UpgradeCost(expectedLevel));
    }

    internal static void SetRunning(int id, bool running)
    {
        Ledger current = Load(StoreStation.GetDayCounter());
        Service line = current.Lines[id];
        if (!line.Built || line.Running == running) return;
        if (running) current.RequireSlot(Network.Routes[id]);
        line.Running = running;
        current.Commit(0);
    }

    internal static void SetFrequency(int id, int frequency)
    {
        Ledger current = Load(StoreStation.GetDayCounter());
        Service line = current.Lines[id];
        if (!line.Built || line.Frequency == frequency) return;
        if ((uint)frequency > 2) throw new InvalidOperationException("班次无效。");
        line.Frequency = frequency;
        current.Commit(0);
    }

    internal static void Buy(int id, int quote)
    {
        Ledger current = Load(StoreStation.GetDayCounter());
        var plot = current.Land.Plots[id];
        if (plot.Owned) return;
        if (current.Land.Value(id) != quote) throw new InvalidOperationException("报价已变化，请重新确认。");
        plot.Owned = true;
        current.Commit(-quote);
    }

    internal static void Develop(int id, Use use)
    {
        Ledger current = Load(StoreStation.GetDayCounter());
        var plot = current.Land.Plots[id];
        if (!plot.Owned || plot.Use != Use.Land || use == Use.Land || (uint)use >= Estate.Catalog.Length)
            throw new InvalidOperationException("只能在自有空地上建设。");
        plot.Use = use;
        plot.Remaining = plot.Project.Nights;
        current.Commit(-plot.Project.Cost);
    }

    internal static void Sell(int id, int quote)
    {
        Ledger current = Load(StoreStation.GetDayCounter());
        var plot = current.Land.Plots[id];
        if (!plot.Owned) return;
        if (plot.Remaining > 0) throw new InvalidOperationException("竣工后才可转售。");
        if (current.Land.Sale(id) != quote) throw new InvalidOperationException("报价已变化，请重新确认。");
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
        if (!PlayerStore.HasInstance) return 0;
        int day = StoreStation.GetDayCounter();
        Ledger current = Load(day);
        if (current.Settled(day)) return 0;
        var traffic = new Traffic(current, day);
        if (!current.Land.HasActivity && !Array.Exists(current.Lines, line => line.Built)) return 0;
        current.History.Append(DailyReport.Capture(day, current, traffic));
        for (int i = 0; i < current.Lines.Length; i++)
        {
            Service line = current.Lines[i];
            if (!traffic.Dispatch || !line.Running) continue;
            var flow = traffic.Lines[i];
            line.Last = day;
            line.Count++;
            line.LastRiders = flow.Riders;
            line.LastNet = flow.Net;
            line.Earnings = checked(line.Earnings + flow.Net);
        }
        current.Land.Advance(traffic, day);
        current.Commit(traffic.Payout);
        return traffic.Payout;
    }
}
