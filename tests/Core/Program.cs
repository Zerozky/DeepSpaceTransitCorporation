using System;
using DeepSpaceTransit;

namespace DeepSpaceTransit
{
    internal sealed class GameAccount : CompanyTransaction
    {
        internal static readonly GameAccount Current = new();
        internal static int Day = 1;
        internal static bool Ready => true;
        internal string Read() => Record;
        protected override string Record { get; set; }
        internal int Balance = 1000;
        protected override int Cash => Balance;
        protected override bool CanPay(int amount) => amount <= Cash;
        protected override void Transfer(int delta) => Balance += delta;
        protected override void Reverse(int delta) => Balance += delta;
    }
}

internal static partial class Program
{
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }

    public static void Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--growth") { GrowthReplay.Run(); return; }
        if (args.Length == 1 && args[0] == "--six-stops") { GrowthReplay.Sweep(); return; }
        if (args.Length == 1 && args[0] == "--economy") { EconomyReplay.Run(); return; }
        if (args.Length == 3 && args[0] == "--balance") { BalanceReplay.Run(args[1], int.Parse(args[2])); return; }
        if (args.Length == 3 && args[0] == "--turns") { TurnReplay.Run(args[1], int.Parse(args[2])); return; }
        if (args.Length == 3) { CapacityReplay.Run(args[0], int.Parse(args[1]), int.Parse(args[2])); return; }
        CheckSpans();
        CheckHistory();
        CheckTransactions();
        GrowthReplay.Run();
        Check(true, "six-stop routes, housing, overinvestment and 90 daily reloads on both maps");
        LegacyTracks.Build(0);
        Ledger.Upgrade(0, 1);
        LegacyTracks.Build(1);
        var account = GameAccount.Current;
        Check(account.Balance == 680, "construction and expansion use the quoted price");
        var state = Ledger.Load(1);
        for (int day = 1; day <= 365; day++)
        {
            GameAccount.Day = day;
            int before = account.Balance;
            var preview = new Forecast(state, day);
            var next = preview.TomorrowLand();
            var report = DailySimulation.Advance(state, day);
            int paid = Ledger.Settle();
            if (paid != report.Paid || paid != preview.Today.Payout || next.Rent != state.Land.Rent ||
                account.Balance != before + paid || state.Encode() != account.Read() || Ledger.Settle() != 0 ||
                Ledger.Load(day).Encode() != state.Encode())
                throw new Exception($"Day {day} settlement or round trip");
        }
        Check(true, "365 days of forecasts, detached and persisted states, reload and duplicate settlement");
    }
}
