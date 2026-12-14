using System;
using System.Globalization;

namespace DeepSpaceTransit;

// A missing record means the player has never bought the route.
// v1 | opened on | running (0/1) | last paid day | total paid days
internal sealed class Ledger
{
    internal const int Cost = 100, Fares = 16, Expenses = 6, Net = Fares - Expenses;
    internal const string ModId = "zeroz_deep_space_transit";
    internal const string Key = "company";
    internal readonly int Opened, Last, Count;
    internal readonly bool Running;
    internal bool Built => Opened > 0;

    private Ledger(int opened, bool running, int last, int count)
    {
        Opened = opened;
        Running = running;
        Last = last;
        Count = count;
    }

    private string Encode() => FormattableString.Invariant($"1|{Opened}|{(Running ? 1 : 0)}|{Last}|{Count}");

    internal static Ledger Load(int day)
    {
        if (day < 1 || !PlayerStore.HasInstance)
            throw new InvalidOperationException("请等待读档完成。");

        string raw = ModHelper.GetModData(ModId, Key, null);
        if (raw == null) return new Ledger(0, false, 0, 0);
        string[] fields = raw.Split('|');
        bool Number(int i, out int value) =>
            int.TryParse(fields[i], NumberStyles.None, CultureInfo.InvariantCulture, out value);
        if (fields.Length != 5 || fields[0] != "1" ||
            !Number(1, out int opened) || opened < 1 || opened > day ||
            (fields[2] != "0" && fields[2] != "1") ||
            !Number(3, out int last) || last > day || !Number(4, out int count) ||
            (count == 0 ? last != 0 : last < opened || count > last - opened + 1))
            throw new InvalidOperationException("公司记录异常或版本较新，已停止操作并保留原数据。");
        return new Ledger(opened, fields[2] == "1", last, count);
    }

    // Called synchronously on the game thread. Both values belong to the same save slot.
    private static void Commit(Ledger next, int delta)
    {
        PlayerStore store = PlayerStore.Instance;
        int before = store.GetCash();
        if (delta < 0 && !store.CanPay(-delta))
            throw new InvalidOperationException("信用点不足，尚未扣款。");
        int expected = checked(before + delta);
        string old = ModHelper.GetModData(ModId, Key, null);
        string record = next.Encode();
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

    internal static void Build()
    {
        int day = StoreStation.GetDayCounter();
        if (Load(day).Built) return;
        Commit(new Ledger(day, true, 0, 0), -Cost);
    }

    internal static void SetRunning(bool running)
    {
        Ledger current = Load(StoreStation.GetDayCounter());
        if (!current.Built || current.Running == running) return;
        Commit(new Ledger(current.Opened, running, current.Last, current.Count), 0);
    }

    internal static bool Settle()
    {
        if (!PlayerStore.HasInstance) return false;
        int day = StoreStation.GetDayCounter();
        Ledger current = Load(day);
        if (!current.Running || current.Last >= day) return false;
        Commit(new Ledger(current.Opened, true, day, checked(current.Count + 1)), Net);
        return true;
    }
}
