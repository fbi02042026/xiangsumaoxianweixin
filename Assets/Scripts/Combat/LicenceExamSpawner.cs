using UnityEngine;

/// <summary>
/// 执照考核人形考官生成器（2026-12-11 主人拍板「执照改为挑战考官考出来」）：
/// 考官 = 敌方佣兵实体（MercenaryManager.SpawnEnemyMercenary，isAlly=false，Add 进 bm.monsters，
/// 不进 allyUnits/_activeMercs —— 死亡清理走 monsters 遍历，与竞技场敌方小队同口径）。
/// 难度锚 = 主角当前等级（公平单挑口径；怪物考官走波表模板、不经本类）。
/// 生成时机：开战过场结束后的首波刷怪口（BattleManager.TrySpawnFirstWaveOnce 的 LicenceExam 分支），
/// 替代常规怪波，一次性幂等（_spawnedThisStage 挡重试重复）。
/// </summary>
public static class LicenceExamSpawner
{
    /// <summary>本场已生成过（首波口会被硬刷协程重试多次，幂等挡重复）。</summary>
    static bool _spawnedThisStage;

    /// <summary>新一关重置（LoadStage 考核分支调；考核单场，进本即一次）。</summary>
    public static void ResetForStage() => _spawnedThisStage = false;

    /// <summary>
    /// 生成该档<b>人形</b>考官（KindMerc）。返回 true = 已生成（调用方置 _firstWaveSpawned 并 return）；
    /// 怪物考官（KindBoss）返回 false —— 考官由波表模板出怪，调用方落回常规出怪路径。
    /// 缺真值（hireId 空 / 存档 / 生成失败）→ LogError 不生成（铁律：不静默兜底），返回 false 等重试。
    /// </summary>
    public static bool TrySpawnHumanExaminer(BattleManager bm)
    {
        if (bm == null || _spawnedThisStage) return false;

        var exam = LicenceDefs.Of(bm.LicenceExamIdx);
        // 怪物考官走波表模板（arena_elite_boss 表），首波口不生成
        if (exam.Kind == LicenceDefs.KindBoss) return false;

        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Debug.LogError("[Licence] 考官生成失败：存档为空（不静默）");
            return false;
        }
        if (string.IsNullOrEmpty(exam.AvatarHireId))
        {
            Debug.LogError($"[Licence] 人形考官 hireId 为空（档 {exam.Id} 数据错），本场不出考官");
            return false;
        }

        // 难度锚 = 主角当前等级（公平单挑）；星级固定 ★1（档位难度由考官种类/等级承担）
        int level = Hero.Instance != null ? Hero.Instance.level : 1;
        const int star = 1;

        float baseX = bm.hero != null ? UnitBase.GetCombatX(bm.hero) : 0f;
        float z = bm.unitRoot != null ? bm.unitRoot.position.z : 0f;

        // 交战位 = 英雄前方 engage 距离（与常规怪波同口径）；出生点放屏外，走入进场（照竞技场「不能突然出现」口径）
        float engageX = baseX + 6.5f;
        float startX = engageX;
        var cam = Camera.main;
        if (cam != null && cam.orthographic)
        {
            float halfW = cam.orthographicSize * cam.aspect;
            float limit = cam.transform.position.x + halfW + GameConfig.COMBAT_VIEWPORT_MARGIN - 0.8f;
            if (engageX > limit) engageX = limit;
            startX = limit + 1.2f;
        }

        var pos = new Vector3(startX, UnitBase.GROUND_Y, z);
        string prefabName = MercenaryManager.Instance != null
            ? MercenaryManager.Instance.GetPrefabName(exam.AvatarHireId) : exam.AvatarHireId;
        var merc = MercenaryManager.Instance == null ? null
            : MercenaryManager.Instance.SpawnEnemyMercenary(exam.AvatarHireId, pos, level, star);
        if (merc == null)
        {
            Debug.LogError($"[Licence] 考官生成失败：Units/{prefabName}（hireId={exam.AvatarHireId}），本场不出考官");
            return false;
        }

        merc.SetDisplayName(exam.Examiner);          // 考官全名挂名牌（照竞技场玩家形象口径）
        merc.projectileVfxAsAlly = true;             // 弹道/远程 VFX 走我方套装（照竞技场敌方小队口径）
        merc.Face(-1);                               // 面向玩家半场（左）
        merc.BeginMapEnter(engageX, -1);             // 屏外走入交战位，到位后交还普通 AI
        MercRosterDefs.GetSkillIds(exam.AvatarHireId, out string activeId, out string passiveId);
        if (!string.IsNullOrEmpty(activeId) || !string.IsNullOrEmpty(passiveId))
            merc.SetupBattleSkills(activeId, passiveId);
        bm.monsters.Add(merc);                       // 🔴 敌方阵营只进怪物列表
        bm._totalMonstersSpawnedThisStage++;
        bm.InvalidateAliveMonsterCache();
        _spawnedThisStage = true;
        Debug.Log($"[Licence] 考官入场：{exam.Examiner}（{exam.AvatarHireId}）Lv{level}★{star} x={startX:F1} → 交战位 {engageX:F1}");
        return true;
    }
}
