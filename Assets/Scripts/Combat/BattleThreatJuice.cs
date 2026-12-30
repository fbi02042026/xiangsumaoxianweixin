using UnityEngine;

/// <summary>
/// 战斗「威胁时刻」氛围反馈门面（2026-12-18 主人拍板新增）。
/// 只管两个低频大事件的【纯视觉】冲击，不碰任何战斗数值与胜负：
///   1) Boss 狂暴瞬间：全屏红闪 + 强震屏 + 极短顿帧（Boss 本体变红/变大在 Monster.Boss 内；变大 2026-11-24 已有）；
///   2) Boss / 精英登场：Boss 震屏 + 轻顿帧；精英只轻震（精英每波可能多只，不顿帧，防频繁卡顿）。
/// 复用既有通道，不另造 UI / 特效系统：
///   · 震屏 = CombatJuice.Shake → CameraFollow.AddShake（与 Boss 技能释放同一通道）；
///   · 顿帧 = CombatJuice.RequestHitStop（自带剧情 timeScale=0 保护，冻场中自动放弃恢复权）；
///   · 红闪 = BattleScreenFlash（unscaledTime 驱动，0.01 顿帧期间照常走完）。
/// 所有幅度/时长走 combat_tuning 表 THREAT_* key（缺 key 回退下列默认值）；
/// THREAT_FX_ENABLED=0 一键全关。震屏/顿帧另分别受 GameConfig.COMBAT_JUICE_CAMERA_SHAKE / HIT_STOP 总开关约束。
/// 本类不接音效（2026-12-18 主人定本轮纯视觉；Resources/Audio/SFX 暂无咆哮/警报素材）。
/// </summary>
public class BattleThreatJuice : Singleton<BattleThreatJuice>
{
    static bool Enabled => CombatTuningTable.GetBool("THREAT_FX_ENABLED", true);

    // ===== Boss 狂暴瞬间 =====
    static float EnrageFlashAlpha => CombatTuningTable.Get("THREAT_ENRAGE_FLASH_ALPHA", 0.40f);
    static float EnrageFlashHold => CombatTuningTable.Get("THREAT_ENRAGE_FLASH_HOLD", 0.16f);
    static float EnrageFlashFade => CombatTuningTable.Get("THREAT_ENRAGE_FLASH_FADE", 0.42f);
    static float EnrageShakeAmp => CombatTuningTable.Get("THREAT_ENRAGE_SHAKE_AMP", 0.22f);
    static float EnrageShakeDur => CombatTuningTable.Get("THREAT_ENRAGE_SHAKE_DUR", 0.32f);
    static float EnrageHitStop => CombatTuningTable.Get("THREAT_ENRAGE_HIT_STOP", 0.06f);

    // ===== Boss / 精英登场 =====
    static float IntroBossShakeAmp => CombatTuningTable.Get("THREAT_INTRO_BOSS_SHAKE_AMP", 0.14f);
    static float IntroBossShakeDur => CombatTuningTable.Get("THREAT_INTRO_BOSS_SHAKE_DUR", 0.28f);
    static float IntroBossHitStop => CombatTuningTable.Get("THREAT_INTRO_BOSS_HIT_STOP", 0.05f);
    static float IntroEliteShakeAmp => CombatTuningTable.Get("THREAT_INTRO_ELITE_SHAKE_AMP", 0.07f);
    static float IntroEliteShakeDur => CombatTuningTable.Get("THREAT_INTRO_ELITE_SHAKE_DUR", 0.16f);

    // ===== 【2026-12-30】Boss 二阶段切换（75% 线，Monster.CoBossPhaseShift 开场） =====
    static float PhaseFlashAlpha => CombatTuningTable.Get("THREAT_PHASE_FLASH_ALPHA", 0.22f);
    static float PhaseFlashHold => CombatTuningTable.Get("THREAT_PHASE_FLASH_HOLD", 0.10f);
    static float PhaseFlashFade => CombatTuningTable.Get("THREAT_PHASE_FLASH_FADE", 0.28f);
    static float PhaseShakeAmp => CombatTuningTable.Get("THREAT_PHASE_SHAKE_AMP", 0.14f);
    static float PhaseShakeDur => CombatTuningTable.Get("THREAT_PHASE_SHAKE_DUR", 0.24f);
    static float PhaseHitStop => CombatTuningTable.Get("THREAT_PHASE_HIT_STOP", 0.04f);

    public static void OnBossPhaseShift()
    {
        if (!Enabled) return;

        BattleThreatJuice inst = Instance;
        if (inst != null && PhaseFlashAlpha > 0f)
        {
            inst.StartCoroutine(BattleScreenFlash.Play(
                new Color(1f, 0.42f, 0.12f, PhaseFlashAlpha),
                PhaseFlashHold, PhaseFlashFade));
        }

        if (GameConfig.COMBAT_JUICE_CAMERA_SHAKE)
            CombatJuice.Shake(PhaseShakeAmp, PhaseShakeDur);

        if (GameConfig.COMBAT_JUICE_HIT_STOP && PhaseHitStop > 0f)
            CombatJuice.Instance?.RequestHitStop(PhaseHitStop);
    }

    /// <summary>Boss 进入狂暴的瞬间调用（Monster.TryBeginEnrage，与喊话/变大/染红同一时刻）。</summary>
    public static void OnBossEnraged()
    {
        if (!Enabled) return;

        // 红闪协程挂在本持久单例上，不挂 Boss：Boss 同帧被秒/回池时协程若随 Monster 销毁，
        // BattleScreenFlash 的全屏盖板会停在半透明 alpha（该工具无 finally 自清理）。
        BattleThreatJuice inst = Instance;
        if (inst != null && EnrageFlashAlpha > 0f)
        {
            inst.StartCoroutine(BattleScreenFlash.Play(
                new Color(1f, 0.14f, 0.08f, EnrageFlashAlpha),
                EnrageFlashHold, EnrageFlashFade));
        }

        if (GameConfig.COMBAT_JUICE_CAMERA_SHAKE)
            CombatJuice.Shake(EnrageShakeAmp, EnrageShakeDur);

        if (GameConfig.COMBAT_JUICE_HIT_STOP)
            CombatJuice.Instance?.RequestHitStop(EnrageHitStop);
    }

    /// <summary>Boss 登场（Monster.BeginMapEnter 的 Boss 分支，与血条入场演出同时）。</summary>
    public static void OnBossIntro()
    {
        if (!Enabled) return;

        if (GameConfig.COMBAT_JUICE_CAMERA_SHAKE)
            CombatJuice.Shake(IntroBossShakeAmp, IntroBossShakeDur);

        if (GameConfig.COMBAT_JUICE_HIT_STOP)
            CombatJuice.Instance?.RequestHitStop(IntroBossHitStop);
    }

    /// <summary>精英登场（Monster.BeginMapEnter 的 _eliteWave 分支）：只轻震，不顿帧（精英每波可能多只）。</summary>
    public static void OnEliteIntro()
    {
        if (!Enabled) return;

        if (GameConfig.COMBAT_JUICE_CAMERA_SHAKE)
            CombatJuice.Shake(IntroEliteShakeAmp, IntroEliteShakeDur);
    }
}
