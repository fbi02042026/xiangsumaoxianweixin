using UnityEngine;

/// <summary>
/// 「新功能开启」弹窗的城镇端调度器（2026-12-31 主人拍板）。
///
/// 需求原话：「这个界面回城后再弹，先升级窗弹完关闭后再弹新功能。」
/// 旧问题：结算页（胜利/奖励）还开着就即时弹功能窗，但它排在升级窗(996)之下，
/// 1.08 秒的展开/弹出动效全在升级窗底下播完 → 玩家点掉升级窗露出时只剩静止终态，
/// 观感像「回城后才冒出来 + 没动效」。
///
/// 新时序：
///   ① 通关新解锁关 → 结算页只把功能名写进存档字段 SaveData.pendingUnlockText（不即时弹窗）；
///   ② 结算页照常演出（下方「新功能 / 功能名」两行字照旧画）；
///   ③ 点确定回城、Town 就绪 → <see cref="TownSceneBootstrap"/> 先 LevelUpPopup.FlushPending 弹升级窗，
///      再调 <see cref="TownReady"/> 启动本驱动；
///   ④ 本驱动在后台轮询：等升级窗(<see cref="LevelUpPopup.IsShowing"/>)和奖励窗(<see cref="RewardPopupUI.IsShowing"/>)
///      全部关闭、且当前没有功能窗在显示 → 再 FeatureUnlockPopupUI.Show 弹出，并清空 pendingUnlockText。
///
/// 为什么用存档字段而不是纯内存队列：结算 → 切场景 → Town 就绪是跨 Scene 链路，
/// 中途退游戏/切后台重进不能把文案丢了（等级已落盘，文案照弹一次），与升级窗 QueueForTown 同口径。
/// 文案只演一次：弹出即清 pendingUnlockText，防重复弹；重进游戏若还欠着会补弹（不会丢）。
/// </summary>
public static class TownFeatureUnlockDriver
{
    static bool _waiting;

    /// <summary>结算页调用：把本关刚解锁的功能名落盘为待弹文案（幂等覆盖，只留最新一条）。</summary>
    public static void QueuePending(string unlockText)
    {
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null || string.IsNullOrEmpty(unlockText)) return;
        data.pendingUnlockText = unlockText;
        SaveSystem.Instance.Save();
    }

    /// <summary>
    /// 城镇就绪后调用（TownSceneBootstrap 在 LevelUpPopup.FlushPending 之后）：
    /// 若有挂起文案 → 启动等待驱动；无挂起 → 直接 no-op。
    /// </summary>
    public static void TownReady()
    {
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null || string.IsNullOrEmpty(data.pendingUnlockText)) return;

        // 【2026-12-31 自检修正】不再因「已有功能窗在显示」直接 return（会把挂起文案漏到下次回城）；
        // 统一交给 Tick：当前有功能窗显示时算 blocker，等它关掉再弹。
        _waiting = true;
        HookPoller();
    }

    /// <summary>挂一个常驻轮询驱动到场景上（本类是 static，需要一个 MonoBehaviour 跑 Update）。</summary>
    static void HookPoller()
    {
        var existing = Object.FindObjectOfType<TownFeatureUnlockPoller>();
        if (existing != null) return;
        var go = new GameObject("TownFeatureUnlockPoller");
        Object.DontDestroyOnLoad(go);   // 等待期间若切页不毁，弹完由自毁逻辑收尾
        go.AddComponent<TownFeatureUnlockPoller>();
    }

    /// <summary>轮询一次：判断是否到了该弹的时机。返回 true = 已弹出/已消化，轮询可停。</summary>
    internal static bool Tick()
    {
        if (!_waiting) return true;

        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null || string.IsNullOrEmpty(data.pendingUnlockText))
        {
            _waiting = false;
            return true;   // 文案已被消费/存档丢失 → 收队
        }

        // 等升级窗 + 奖励窗 + 已有功能窗全部关闭（都在功能窗层级之上，必须先让玩家看完）。
        // 【2026-12-31 自检修正】去掉 12 秒超时强弹：玩家在升级窗停留超过 12 秒时强弹会让功能窗
        // 又排到升级窗底下（动效被压住播完，正是本次要修的旧问题）；一直等到 blocker 关掉再弹。
        bool blockersClosed = !LevelUpPopup.IsShowing && !RewardPopupUI.IsShowing
                              && !FeatureUnlockPopupUI.IsShowing;
        if (!blockersClosed) return false;   // 还在等玩家点升级窗，继续轮询

        // blocker 全关 → 弹出并清文案
        string text = data.pendingUnlockText;
        data.pendingUnlockText = "";
        SaveSystem.Instance.Save();
        FeatureUnlockPopupUI.Show(text, null);
        _waiting = false;
        return true;
    }
}

/// <summary>挂在场景上的轮询 MonoBehaviour（static 调度器需要一个 Update 驱动）。</summary>
public class TownFeatureUnlockPoller : MonoBehaviour
{
    const float PollInterval = 0.25f;   // 轮询间隔（秒）：升级窗由玩家点黑幕关闭，定期检查即可，不逐帧
    float _accum;

    void Update()
    {
        _accum += Time.unscaledDeltaTime;
        // 按固定间隔跑一次判断，不逐帧
        if (_accum < PollInterval) return;
        _accum = 0f;

        if (TownFeatureUnlockDriver.Tick())
            Destroy(gameObject);   // 已消化 → 自毁，不留常驻对象
    }
}
