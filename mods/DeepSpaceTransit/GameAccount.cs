namespace DeepSpaceTransit;

internal sealed class GameAccount : CompanyTransaction
{
    internal static GameAccount Current { get; private set; } = new();
    internal static void OnLoaded() => Current = new GameAccount();

    internal static int Day => StoreStation.GetDayCounter();
    internal static bool Ready => PlayerStore.HasInstance;

    // A per-save preference, independent of the versioned company record.
    private const string TutorialKey = "tutorial";
    internal static bool OfferTutorial() => Ready && Day > 0 && !Current.Blocked &&
        string.IsNullOrEmpty(ModHelper.GetModData(Ledger.ModId, TutorialKey, null));
    internal static void DismissTutorial() => ModHelper.SetModData(Ledger.ModId, TutorialKey, "1");

    internal void ResetCompany(Forecast preview)
    {
        // A reload can have the same day and identical company bytes in another slot.
        if (this != Current || !Ready || PlayerStore.Instance.IsLoadingSave ||
            !preview.HasRecord || !preview.Matches(Day, Read()))
            throw new System.InvalidOperationException(Tr("公司或存档已变化，重置已取消。"));

        // Remove just the company key. The next visit uses the current starting
        // market, even when testing another version before placing a new order.
        Commit(null, 0);
    }

    internal string Read()
    {
        if (Blocked) throw new System.InvalidOperationException(Tr("交易恢复未确认，已暂停写入。请勿保存，退出后重新读档。"));
        return Record;
    }
    protected override int Cash => PlayerStore.Instance.GetCash();
    protected override bool CanPay(int amount) => PlayerStore.Instance.CanPay(amount);
    protected override string Record
    {
        get => ModHelper.GetModData(Ledger.ModId, Ledger.Key, null);
        set
        {
            if (value == null) ModHelper.RemoveModData(Ledger.ModId, Ledger.Key);
            else ModHelper.SetModData(Ledger.ModId, Ledger.Key, value);
        }
    }

    protected override void Transfer(int delta)
    {
        if (delta < 0) PlayerStore.Instance.PayMoney(-delta, false);
        else ModHelper.AddCredit(delta, false);
    }
    protected override void Reverse(int delta) => PlayerStore.Instance.ModCash(delta, false);
}
