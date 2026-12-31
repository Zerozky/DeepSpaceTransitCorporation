using System;
using UnityEngine;

namespace DeepSpaceTransit;

public sealed class ModEntry : IMod
{
    private ModLog log;
    private TransitPanel panel;
    private bool subscribed;

    public void Init(ModManifest manifest) => log = new ModLog(manifest);

    public void OnEnable()
    {
        if (subscribed) return;
        ModHook.OnGameLoadedLate += Attach;
        ModHook.OnNewGameStarted += StartRun;
        ModHook.OnGoingSleepEarly += EndDay;
        subscribed = true;
    }

    public void OnDisable()
    {
        ModHook.OnGameLoadedLate -= Attach;
        ModHook.OnNewGameStarted -= StartRun;
        ModHook.OnGoingSleepEarly -= EndDay;
        subscribed = false;
        if (panel != null)
        {
            panel.Close();
            UnityEngine.Object.Destroy(panel.gameObject);
            panel = null;
        }
    }

    private void StartRun(string scenario) => Attach();

    private void Attach()
    {
        GameAccount.OnLoaded();
        if (panel == null)
            panel = new GameObject(Ledger.ModId).AddComponent<TransitPanel>();
        panel.Bind(log);
    }

    private void EndDay()
    {
        try
        {
            int paid = Ledger.Settle();
            if (panel != null)
            {
                panel.Close();
                if (paid > 0) log.Log(Fmt($"第 {StoreStation.GetDayCounter()} 天已结算 +{paid}，余额 {PlayerStore.Instance.GetCash()}"));
            }
        }
        catch (Exception ex) { log.Error(ex); }
    }
}
