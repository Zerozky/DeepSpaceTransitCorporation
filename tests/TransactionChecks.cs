using System;
using DeepSpaceTransit;

internal static partial class Program
{
    private sealed class FaultAccount : CompanyTransaction
    {
        internal int Balance = 100;
        internal string Raw = "old";
        internal string Fault;
        protected override string Record
        {
            get => Raw;
            set
            {
                if (Fault == "restore" && value == "old") throw new InvalidOperationException();
                Raw = value;
                if (Fault == "record" && value != "old") throw new InvalidOperationException();
            }
        }
        protected override int Cash => Balance;
        protected override bool CanPay(int amount) => amount <= Balance;
        protected override void Transfer(int delta)
        {
            if (Fault == "before") throw new InvalidOperationException();
            Balance += Fault == "partial" ? delta / 2 : delta;
            if (Fault == "nested") Commit("nested", 0);
            if (Fault != null) throw new InvalidOperationException();
        }
        protected override void Reverse(int delta)
        {
            if (Fault == "reverse") throw new InvalidOperationException();
            Balance += delta;
        }
    }

    private static void CheckTransactions()
    {
        var removal = new FaultAccount { Fault = "record" };
        try { removal.Commit(null, 0); throw new Exception("unexpected deletion"); }
        catch (InvalidOperationException) { }
        Check(!removal.Blocked && removal.Raw == "old" && removal.Balance == 100,
            "a failed removal restores the original record without moving cash");
        removal.Fault = "before";
        removal.Commit(null, 0);
        Check(removal.Raw == null && removal.Balance == 100, "a successful reset never calls the cash transfer");

        foreach (string fault in new[] { "record", "before", "after", "nested", "partial", "restore", "reverse" })
        foreach (int delta in new[] { -60, 60 })
        {
            var a = new FaultAccount { Fault = fault };
            try { a.Commit("new", delta); throw new Exception("unexpected success"); }
            catch (InvalidOperationException) { }
            bool unsafeState = fault is "partial" or "restore" or "reverse";
            int balance = 100 + (fault == "partial" ? delta / 2 : fault == "reverse" ? delta : 0);
            Check(a.Blocked == unsafeState && a.Balance == balance && a.Raw == (fault == "restore" ? "new" : "old"),
                $"transaction failure {fault} delta={delta}");
            a.Fault = null;
            if (unsafeState)
            {
                try { a.Commit("retry", 1); throw new Exception("accepted unsafe retry"); }
                catch (InvalidOperationException) { if (a.Balance != balance || a.Raw == "retry") throw; }
            }
            else
            {
                a.Commit("retry", delta);
                if (a.Raw != "retry" || a.Balance != 100 + delta) throw new Exception("safe retry failed");
            }
        }
    }
}
