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
        // 【2026-12-27】必须拷一份：若直接存 PendingEquips 引用，下次 LoadFromSave 先 Clear() 会把存档里那份一起清空（待领装备丢光）
        data.idleChestPendingEquips = new List<EquipInstance>(PendingEquips);
        data.idleChestLastEquipTick = LastEquipTick;
        data.idleChestLastTickUtc = LastTickUtc;
        data.idleChestClaimCount = ClaimCount;
        data.idleChestLastClaimUtc = LastClaimTimeUtc;
        data.idleChestAccumSeconds = AccumulatedSeconds;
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
            return;
        }
        // 【2027-01-01 主人「史莱姆农场往后开启」】未通关第 5 关（挂机宝箱未解锁）：不读旧档挂机进度，状态清零，
        // 解锁瞬间从 0 起攒（防「解锁就领一大箱」把第 5 关后的节奏冲掉）。
        if (!Unlocked)
        {
            Progress = 0f;
            PendingExp = 0;
            PendingDiamond = 0;
            PendingEquips.Clear();
            PendingBadges.Clear();
            LastTickUtc = NowUtc;
            LastEquipTick = 0;
            ClaimCount = 0;
            LastClaimTimeUtc = 0;
            AccumulatedSeconds = 0;
            _expCarry = 0f;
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
            AccumulatedSeconds = System.Math.Min(IdleConfig.OfflineCapSeconds, PendingExp / (long)Mathf.Max(1f, ExpPerSecond));

        // 【2026-12-27】读入前先拷出本地列表，避免旧会话残留引用与 PendingEquips 同一 List 时被 Clear() 一起清空
        var savedEquips = data.idleChestPendingEquips != null
            ? new List<EquipInstance>(data.idleChestPendingEquips) : null;
        PendingEquips.Clear();
        if (savedEquips != null)
            for (int i = 0; i < savedEquips.Count; i++)
                if (savedEquips[i] != null)
                    PendingEquips.Add(savedEquips[i]);

        var savedBadges = data.idleChestPendingBadges != null
            ? new List<StringIntEntry>(data.idleChestPendingBadges) : null;
        PendingBadges.Clear();
        if (savedBadges != null)
            for (int i = 0; i < savedBadges.Count; i++)
            {
                var e = savedBadges[i];
                if (e == null || string.IsNullOrEmpty(e.id) || e.value <= 0) continue;
                PendingBadges[e.id] = e.value;
            }
    }
}
