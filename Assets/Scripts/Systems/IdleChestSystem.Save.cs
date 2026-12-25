using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 挂机宝箱系统 partial —— 存档读写（SavePending / LoadFromSave）。
/// </summary>
public static partial class IdleChestSystem
{
    /// <summary>待领概率项 + 进度写回存档（挂机保存/领取清空后调用，内部自带 Save）。</summary>
    public static void SavePending()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.idleChestProgress = Progress;
        data.idleChestExp = PendingExp;
        data.idleChestPendingDiamond = PendingDiamond;
        data.idleChestPendingEquips = PendingEquips;
        data.idleChestLastEquipTick = LastEquipTick;
        data.idleChestLastTickUtc = LastTickUtc;
        data.idleChestClaimCount = ClaimCount;
        data.idleChestLastClaimUtc = LastClaimTimeUtc;
        data.idleChestAccumSeconds = AccumulatedSeconds;
        RefreshSweepDay();
        data.idleChestSweepUsed = SweepUsedToday;
        var entries = new List<StringIntEntry>(PendingBadges.Count);
        foreach (var kv in PendingBadges)
            entries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
        data.idleChestPendingBadges = entries;
        SaveSystem.Instance.Save();
    }

    /// <summary>存档读出（旧档缺字段默认 0，不崩）。</summary>
    public static void LoadFromSave()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Progress = 0f;
            PendingExp = 0;
            PendingDiamond = 0;
            LastTickUtc = 0;
            LastEquipTick = 0;
            ClaimCount = 0;
            LastClaimTimeUtc = 0;
            AccumulatedSeconds = 0;
            SweepUsedToday = 0;
            return;
        }
        Progress = data.idleChestProgress;
        PendingExp = data.idleChestExp;
        PendingDiamond = data.idleChestPendingDiamond;
        LastTickUtc = data.idleChestLastTickUtc;
        LastEquipTick = data.idleChestLastEquipTick;
        ClaimCount = data.idleChestClaimCount;
        LastClaimTimeUtc = data.idleChestLastClaimUtc;
        AccumulatedSeconds = System.Math.Min(IdleConfig.OfflineCapSeconds, System.Math.Max(0L, data.idleChestAccumSeconds));
        // 旧档兼容：无累计秒字段但经验池非空时按当前每秒经验折算已挂时长，避免时间显示从 0 起跳
        if (AccumulatedSeconds <= 0 && PendingExp > 0)
            AccumulatedSeconds = System.Math.Min(IdleConfig.OfflineCapSeconds, PendingExp / (long)System.Math.Max(1, ExpPerSecond));
        SweepUsedToday = Mathf.Max(0, data.idleChestSweepUsed);
        RefreshSweepDay();

        PendingEquips.Clear();
        if (data.idleChestPendingEquips != null)
            for (int i = 0; i < data.idleChestPendingEquips.Count; i++)
                if (data.idleChestPendingEquips[i] != null)
                    PendingEquips.Add(data.idleChestPendingEquips[i]);

        PendingBadges.Clear();
        if (data.idleChestPendingBadges != null)
            for (int i = 0; i < data.idleChestPendingBadges.Count; i++)
            {
                var e = data.idleChestPendingBadges[i];
                if (e == null || string.IsNullOrEmpty(e.id) || e.value <= 0) continue;
                PendingBadges[e.id] = e.value;
            }
    }
}
