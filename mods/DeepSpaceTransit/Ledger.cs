using System;
using System.Globalization;
using System.Text;

namespace DeepSpaceTransit;

internal sealed class Service
{
    internal int Opened, Last, Count;
    internal long Earnings;
    internal bool Running;
    internal bool Built => Opened > 0;
    internal string Status => !Built ? "待建" : Running ? "运营" : "停运";
}

internal sealed class Ledger
{
    internal const string ModId = "zeroz_deep_space_transit";
    internal const string Key = "company";
    internal readonly Service[] Lines = new Service[Network.Routes.Length];
    internal readonly int[] Levels = new int[Network.Stations.Length];

    private Ledger()
    {
        for (int i = 0; i < Lines.Length; i++) Lines[i] = new Service();
    }

    private string Encode()
    {
        var data = new StringBuilder("2|");
        foreach (int level in Levels) data.Append((char)('0' + level));
        for (int i = 0; i < Lines.Length; i++)
        {
            Service line = Lines[i];
            if (line.Built)
                data.Append(FormattableString.Invariant($"|{i},{line.Opened},{(line.Running ? 1 : 0)},{line.Last},{line.Count},{line.Earnings}"));
        }
        return data.ToString();
    }

    private static InvalidOperationException Invalid() =>
        new("公司记录异常或版本较新，已停止操作并保留原数据。");

    private static int Number(string s) =>
        int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : throw Invalid();

    private void ReadLine(int id, string[] fields, int day, bool legacy)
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
        if (legacy) line.Earnings = 10L * line.Count;
        else if (!long.TryParse(fields[5], NumberStyles.None, CultureInfo.InvariantCulture, out line.Earnings) ||
                 line.Earnings != (long)Network.Routes[id].Net * line.Count)
            throw Invalid();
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
            ledger.ReadLine(0, parts, day, true);
            ledger.Levels[0] = ledger.Levels[1] = 1;
            return ledger;
        }
        if (parts[0] != "2" || parts.Length < 3 || parts.Length > ledger.Lines.Length + 2 ||
            parts[1].Length != ledger.Levels.Length) throw Invalid();
        for (int i = 2; i < parts.Length; i++)
        {
            string[] fields = parts[i].Split(',');
            if (fields.Length != 6) throw Invalid();
            ledger.ReadLine(Number(fields[0]), fields, day, false);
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

    internal static int Settle()
    {
        if (!PlayerStore.HasInstance) return 0;
        int day = StoreStation.GetDayCounter();
        Ledger current = Load(day);
        int total = 0;
        for (int i = 0; i < current.Lines.Length; i++)
        {
            Service line = current.Lines[i];
            if (!line.Running || line.Last >= day) continue;
            int net = Network.Routes[i].Net;
            line.Last = day;
            line.Count++;
            line.Earnings = checked(line.Earnings + net);
            total = checked(total + net);
        }
        if (total != 0) current.Commit(total);
        return total;
    }
}
