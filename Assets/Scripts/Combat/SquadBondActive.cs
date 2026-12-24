using UnityEngine;

/// <summary>
/// 小队羁绊的「主动技」（2026-12-13 定稿：蓄能制整体废弃，改纯 CD 制）。
/// <para>八队各配一招现有佣兵技能（<see cref="SquadBondDef.ActiveSkillId"/>），互不相同。
/// 【2026-12-24 主人拍板「把羁绊技能改成佣兵自己释放」】改为<b>佣兵自动释放</b>：
/// CD 好了由存活佣兵自己放（<see cref="TickAutoRelease"/>，由 BattleManager.Update 每帧驱动），不再要玩家手点。
/// CD 由本类独立计时（按羁绊配方认账，不与 SkillSystem 按 skillId 的裸 CD 串味）。</para>
/// <para>🔴 施法载体 = 任一存活佣兵（<see cref="PickLivingCaster"/>）：与个体存活解耦 —— 玩家死、单个佣兵死照常可放，
/// 只有佣兵小队全灭才不可放。技能走 <see cref="SkillCastService.TryCastMercActiveSkill"/> 的 bondCast 出口，
/// 绕过稀有度门槛（白卡队也能放 SK003/SK008/SK013）、数值锁定技能表原值、不写 SkillSystem 裸 CD。</para>
/// <para>总开关 <see cref="Enabled"/>：置 false 等于羁绊主动未上线（IsReady 恒 false）。</para>
/// </summary>
public static class SquadBondActive
{
    /// <summary>总开关（整体回退用）。</summary>
    public const bool Enabled = true;

    /// <summary>羁绊主动自动释放总开关（2026-12-24 主人拍板改佣兵自己放；置 false 回到手点口径）。</summary>
    public const bool AutoCastEnabled = true;

    static float _cdUntil = -1f;
    static float _cdTotal;
    static SquadBondId _cdBond = SquadBondId.None;

    /// <summary>剩余冷却秒数（HUD 数字倒计时）。</summary>
    public static float CooldownRemain => Mathf.Max(0f, _cdUntil - Time.time);
    /// <summary>本轮冷却总时长（HUD 遮罩分母）。</summary>
    public static float CooldownTotal => _cdTotal;
    /// <summary>冷却进度 0~1（1=冷却中，填充遮罩用）。</summary>
    public static float CooldownRatio => _cdTotal > 0.01f ? Mathf.Clamp01(CooldownRemain / _cdTotal) : 0f;

    /// <summary>当前配方；换配方自动清 CD（不带着上一套的 CD 打下一套）。</summary>
    static SquadBondDef CurrentDef()
    {
        var def = SquadBondRuntime.Def;
        var id = def != null ? def.Id : SquadBondId.None;
        if (_cdBond != id)
        {
            _cdBond = id;
            _cdUntil = -1f;
            _cdTotal = 0f;
        }
        return def;
    }

    /// <summary>开新局 / 换关清零（由 RunDraftDirector.OnRunStart 调一次）。</summary>
    public static void ResetForNewRun()
    {
        _cdUntil = -1f;
        _cdTotal = 0f;
        _cdBond = SquadBondRuntime.Def != null ? SquadBondRuntime.Def.Id : SquadBondId.None;
    }

    /// <summary>
    /// 是否可点：开关开、成型配方、CD 已好、有小队活着。
    /// <para>🔴 死亡规则：只看「佣兵小队是否全灭」，与玩家死活、单个佣兵死活解耦；CD 死亡不清零。</para>
    /// </summary>
    public static bool IsReady
    {
        get
        {
            if (!Enabled) return false;
            var def = CurrentDef();
            if (def == null) return false;              // 野队：无羁绊主动
            if (CooldownRemain > 0f) return false;      // CD 中
            return PickLivingCaster() != null;          // 小队全灭 → 不可点
        }
    }

    /// <summary>手动释放（兼容保留；2026-12-24 起 HUD 主动槽已隐藏，正常走 <see cref="TickAutoRelease"/>）。</summary>
    public static bool TryReleaseManually()
    {
        return TryReleaseCore(manual: true);
    }

    /// <summary>
    /// 【2026-12-24 主人拍板】羁绊主动改为佣兵自己释放：CD 好了自动由存活佣兵放一次。
    /// 由 BattleManager.Update 每帧调用（与 PlayerSkillPassive.TickAutoCast 相邻）。
    /// 闸门：开关开 / 战斗中 / UnitsCanAct / 非抽奖整理 / timeScale&gt;0（剧情暂停不抢跑）/ 玩家技全局闸已过。
    /// </summary>
    public static void TickAutoRelease()
    {
        if (!Enabled || !AutoCastEnabled) return;
        var bm = BattleManager.Instance;
        if (bm == null || !bm.isInBattle || !bm.UnitsCanAct) return;
        if (BattleLootMode.Active) return;
        if (Time.timeScale <= 0f) return;                 // 弹窗 / 剧情暂停 / 抽奖：不抢跑
        if (!bm.IsPlayerSkillGcdReady) return;            // 与玩家技共用 1 秒全局释放闸
        if (!IsReady) return;
        TryReleaseCore(manual: false);
    }

    static bool TryReleaseCore(bool manual)
    {
        if (!IsReady) return false;

        var def = CurrentDef();
        var caster = PickLivingCaster();
        var bm = BattleManager.Instance;
        if (caster == null || bm == null) return false;

        // 走现有技能管线（bondCast：绕过稀有度 / 锁定表值 / 不写 SkillSystem 裸 CD）
        bool fired = bm.SkillCast.TryCastMercActiveSkill(caster, def.ActiveSkillId, manual: manual, bondCast: true);
        if (!fired) return false;   // 空放（目标全灭等）不进 CD：与玩家攻击技同口径

        float cd = CooldownOf(def);
        _cdTotal = cd;
        _cdUntil = Time.time + cd;
        // 【2026-12-13 主人拍板】玩家技与羁绊技共用同一 1 秒全局释放闸（PLAYER_SKILL_GCD 2.4→1）
        bm.ArmPlayerSkillGcd();
        Debug.Log($"[SquadBond] 羁绊主动「{def.ActiveText}」{(manual ? "手动" : "佣兵自动")}释放（{def.ActiveSkillId}，CD {cd:0.#}s，载体 {caster.DisplayName}）");
        return true;
    }

    /// <summary>CD 时长 = 技能表 cooldown（文档 §2 数字）；无表回退 8s。</summary>
    static float CooldownOf(SquadBondDef def)
    {
        var cfg = SkillRegistry.Instance != null ? SkillRegistry.Instance.Get(def.ActiveSkillId) : null;
        return cfg != null && cfg.cooldown > 0f ? cfg.cooldown : 8f;
    }

    /// <summary>
    /// 施法载体：出战佣兵里第一个活着、没被控的。找不到 = 小队全灭 / 全被控 → 不可放。
    /// <para>死亡不清 CD 的来源就在这里：CD 存在本类字段，不挂在具体单位身上，换载体照常继承剩余 CD。</para>
    /// </summary>
    static Mercenary PickLivingCaster()
    {
        var mm = MercenaryManager.Instance;
        var mercs = mm != null ? mm.GetActiveMercs() : null;
        if (mercs == null) return null;
        for (int i = 0; i < mercs.Count; i++)
        {
            var m = mercs[i];
            if (m == null || m.isDead || m.IsStunned || m.TutorialStunned) continue;
            return m;
        }
        return null;
    }
}
