using System;
using UnityEngine;

namespace DeepSpaceTransit;

public sealed class ModEntry : IMod
{
    private ModLog log;
    private TransitPanel panel;

    public void Init(ModManifest manifest) => log = new ModLog(manifest);

    public void OnEnable()
    {
        ModHook.OnGameLoadedLate += Attach;
        ModHook.OnNewGameStarted += StartRun;
        ModHook.OnGoingSleepEarly += EndDay;
    }

    public void OnDisable()
    {
        ModHook.OnGameLoadedLate -= Attach;
        ModHook.OnNewGameStarted -= StartRun;
        ModHook.OnGoingSleepEarly -= EndDay;
        if (panel != null)
        {
            panel.Close();
            UnityEngine.Object.Destroy(panel.gameObject);
        }
    }

    private void StartRun(string scenario) => Attach();

    private void Attach()
    {
        if (panel == null)
            panel = new GameObject(Ledger.ModId).AddComponent<TransitPanel>();
        panel.Bind(log);
    }

    private void EndDay()
    {
        try
        {
            bool paid = Ledger.Settle();
            if (panel != null)
            {
                panel.Close();
                if (paid) log.Log($"第 {StoreStation.GetDayCounter()} 天已结算 +{Ledger.Net}，余额 {PlayerStore.Instance.GetCash()}");
            }
        }
        catch (Exception ex) { log.Error(ex); }
    }
}

// Scene lifetime keeps the hotkey out of the main menu.
public sealed class TransitPanel : MonoBehaviour
{
    private const string Id = Ledger.ModId + ".office";
    private CustomUIWindow window;
    private ModLog log;
    private int balance;

    internal void Bind(ModLog logger)
    {
        log = logger;
        Close();
    }

    internal void Close()
    {
        if (window != null) window.Close();
        window = null;
    }

    private void Update()
    {
        if (!PlayerStore.HasInstance) return;
        if (Input.GetKeyDown(KeyCode.Home))
        {
            if (window != null) Close();
            else Show();
        }
        if (window != null && balance != PlayerStore.Instance.GetCash())
        {
            balance = PlayerStore.Instance.GetCash();
            window.Get("cash").SetText(BalanceText());
        }
    }

    private string BalanceText() => $"第 {StoreStation.GetDayCounter()} 天     可用资金  {balance:N0} 信用点";

    private void Act(Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            log.Warning(ex.Message);
            Show(false, ex.Message);
            return;
        }
        Show();
    }

    private void Show(bool confirm = false, string notice = "")
    {
        Close();
        int day = StoreStation.GetDayCounter();
        balance = PlayerStore.Instance.GetCash();
        var ui = CustomUIManager.Window(Id, "深空运输公司    /    试运营", CustomUIManager.LAYER_PAPER)
            .SetSize(456, 336).Center().SetDraggable(true).SetCloseOnEscape(true)
            .OnClose(() => { window = null; })
            .AddLabel(BalanceText(), "cash")
            .AddSeparator()
            .AddHeader("01    新希望居住站  —  天狼星工业站");
        try
        {
            Ledger state = Ledger.Load(day);
            string status = !state.Built ? "待开通" : state.Running ? "运营中" : "已停运";
            ui.AddLabel($"{status}     已运营 {state.Count} 天     累计净收入 {state.Count * (long)Ledger.Net:N0}")
              .AddLabel($"每日票款 {Ledger.Fares}     运营成本 {Ledger.Expenses}     净入账 +{Ledger.Net}")
              .AddLabel(state.Last == 0 ? "尚无结算记录" : $"最近入账    第 {state.Last} 天    +{Ledger.Net}")
              .AddSeparator();
            if (notice.Length > 0) ui.AddWarning(notice);
            if (!state.Built)
            {
                ui.AddLabel(confirm ? $"确认从当铺扣除 {Ledger.Cost} 信用点？" : $"一次性建设费 {Ledger.Cost} 信用点，开通当天即可获益。");
                if (confirm)
                    ui.BeginRow().AddButton("确认开通", () => Act(Ledger.Build))
                      .AddButton("取消", () => Show()).End();
                else ui.AddButton("开通试验线", () => Show(true));
            }
            else
            {
                ui.AddLabel(state.Running ? "今晚入账，停运后保留线路，无额外费用。" : "停运期间无收支，恢复运营无需再次付费。")
                  .AddButton(state.Running ? "暂停运营" : "恢复运营", () => Act(() => Ledger.SetRunning(!state.Running)));
            }
        }
        catch (Exception ex) { ui.AddWarning(ex.Message); }
        window = ui.AddSpace(4).AddLabel("入睡时结算并随游戏保存。Home 或 Esc 关闭。")
                   .AddButton("关闭", Close).Show();
    }
}
