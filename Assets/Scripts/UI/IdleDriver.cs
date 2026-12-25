using UnityEngine;

/// <summary>
/// 挂机驱动器（2026-12-19 建，小游戏端）。
/// <para>单一职责：按 IdleConfig.TickInterval 驱动 IdleChestSystem 的在线累积（唯一 tick 入口）。</para>
/// <para>挂在冒险页（AdventureUI）根节点下，由 AdventureUI.ShowPage 幂等启动、HidePage 停止存档。
/// 不碰 BattleManager，不进战斗场景。</para>
/// <para>微信小游戏切后台/杀进程：不依赖常驻 tick，重进冒险页时靠 idleChestLastTickUtc 离线补算兜底。</para>
/// </summary>
public class IdleDriver : MonoBehaviour
{
    const string DriverName = "IdleDriver";

    /// <summary>当前驱动实例（同屏仅一个；页面重建时旧实例 OnDestroy 自清）。</summary>
    static IdleDriver _active;

    /// <summary>
    /// 幂等启动：已在跑则直接返回；否则在 pageRoot 下建驱动器，
    /// 读档 + 离线补算 + 按 TickInterval 开 InvokeRepeating。
    /// </summary>
    public static void EnsureStarted(Transform pageRoot)
    {
        if (_active != null) return;
        var existing = FindObjectOfType<IdleDriver>();
        if (existing != null) { _active = existing; return; }

        var go = new GameObject(DriverName, typeof(RectTransform));
        go.transform.SetParent(pageRoot, false);
        _active = go.AddComponent<IdleDriver>();
        _active.StartDriver();
    }

    /// <summary>停止并存档（页面隐藏/销毁、进程退出时调用）。销毁 GameObject，下次 EnsureStarted 才新建并走离线补算。</summary>
    public static void Shutdown()
    {
        if (_active == null) return;
        var driver = _active;
        _active = null;
        driver.SaveAndStop();
        if (driver != null) Object.Destroy(driver.gameObject);
    }

    void StartDriver()
    {
        // 读档（旧档缺字段默认 0）+ 离线补算（封顶 8h）
        IdleChestSystem.LoadFromSave();
        long last = IdleChestSystem.LastTickUtc;
        long offline = last > 0 ? IdleChestSystem.NowUtc - last : 0;
        if (offline > 0)
            Debug.Log("[IdleDriver] 离线补算 " + offline + "s（封顶 " + IdleConfig.OfflineCapSeconds + "s）");
        IdleChestSystem.CatchUpOffline(offline);

        // InvokeRepeating 按 IdleConfig.TickInterval 驱动（唯一 tick 入口）
        InvokeRepeating(nameof(OnTick), IdleConfig.TickInterval, IdleConfig.TickInterval);
    }

    void OnTick()
    {
        IdleChestSystem.TickOnline();
        // 最大挂机 8 小时封顶后装备也不再累积（2026-12-25）
        if (!IdleChestSystem.IsMaxIdleReached)
            IdleChestSystem.AccumulateEquip();
    }

    void SaveAndStop()
    {
        CancelInvoke();
        IdleChestSystem.SavePending();
        Debug.Log("[IdleDriver] 挂机状态已存档");
    }

    void OnDestroy()
    {
        if (_active == this) _active = null;
        SaveAndStop();
    }

    void OnApplicationPause(bool pause)
    {
        if (pause) Shutdown();
    }

    void OnApplicationQuit()
    {
        SaveAndStop();
    }
}
