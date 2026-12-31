using System;

namespace DeepSpaceTransit;

// Single game-thread writer. Never guess at partial or unrelated cash changes.
internal abstract class CompanyTransaction
{
    protected abstract string Record { get; set; }
    protected abstract int Cash { get; }
    protected abstract bool CanPay(int amount);
    protected abstract void Transfer(int delta);
    protected abstract void Reverse(int delta);
    private bool busy;
    internal bool Blocked { get; private set; }

    internal void Commit(string next, int delta)
    {
        if (Blocked) throw new InvalidOperationException(Tr("资金或公司记录未能恢复，请勿保存，退出后重新读档。"));
        if (busy) throw new InvalidOperationException(Tr("正在处理另一笔交易。"));
        busy = true;
        try
        {
            int before = Cash;
            if (delta < 0 && !CanPay(checked(-delta)))
                throw new InvalidOperationException(Tr("信用点不足，尚未扣款。"));
            int expected = checked(before + delta);
            string original = Record;
            bool attempted = false;
            try
            {
                Record = next;
                if (Record != next || Cash != before)
                    throw new InvalidOperationException(Tr("公司数据写入失败。"));
                if (delta != 0)
                {
                    attempted = true;
                    Transfer(delta);
                }
                if (Cash != expected || Record != next)
                    throw new InvalidOperationException(Tr("交易结果异常。"));
            }
            catch (Exception error)
            {
                // A failure on one side must not prevent recovery of the other.
                try { if (Record == next) Record = original; }
                catch (Exception) { Blocked = true; }
                try { if (attempted && Cash == expected) Reverse(-delta); }
                catch (Exception) { Blocked = true; }
                try { if (Cash != before || Record != original) Blocked = true; }
                catch (Exception) { Blocked = true; }
                if (Blocked)
                    throw new InvalidOperationException(Tr("交易恢复未确认，已暂停写入。请勿保存，退出后重新读档。"), error);
                throw;
            }
        }
        finally { busy = false; }
    }
}
