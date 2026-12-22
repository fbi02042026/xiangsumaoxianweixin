using UnityEngine;

/// <summary>
/// 【2026-12-22 主人拍板「嘲讽改成重型版，强制打它」】全局嘲讽登记表。
/// 嘲讽怪出手命中我方时登记，存续期内我方所有单位（英雄/佣兵/宠物）的索敌被<b>强制指向嘲讽怪</b>，
/// 坦克职业（剑盾/重装）免疫嘲讽（沿用 2026-12-22 拍板「嘲讽对高防坦克无效」口径）。
/// 嘲讽怪死亡 / 回池（ResetState 调 Clear）/ 存续期到 → 自动失效；每次命中刷新存续期。
/// 消费点 = UnitBase 两个索敌口（FindNearestEnemyInDetectRange / FindNearestEnemyOnField）。
/// </summary>
public static class TauntForcer
{
    static UnitBase _taunter;
    static float _expiresAt;

    /// <summary>存续中的嘲讽怪（死亡 / 过期 / 未登记返回 null）。</summary>
    public static UnitBase Taunter
    {
        get
        {
            if (_taunter == null || _taunter.isDead || Time.time > _expiresAt) return null;
            return _taunter;
        }
    }

    /// <summary>
    /// 登记嘲讽：从现在起 duration 秒内强制我方打它（每次命中刷新存续期）。
    /// 首次激活（换嘲讽怪）时飘橙色「嘲讽！」警示字（Warn 样式，比普伤红更大更醒目），
    /// 刷新不重复飘。返回是否首次激活（调用方据此播放嘲讽怪闪烁反馈）。
    /// </summary>
    public static bool Register(UnitBase taunter, float duration)
    {
        if (taunter == null || taunter.isDead) return false;
        bool newly = (_taunter != taunter);
        _taunter = taunter;
        _expiresAt = Time.time + Mathf.Max(0.5f, duration);
        if (newly)
            DamageTextSystem.Instance?.SpawnCustomText(taunter.GetHitPosition(), "嘲讽！", victimIsAlly: false, forceUp: true, DamageTextSystem.TextKind.Warn);
        return newly;
    }

    /// <summary>注销（嘲讽怪回池 ResetState 调用，防止池化串味把旧嘲讽带给新怪）。</summary>
    public static void Clear(UnitBase taunter)
    {
        if (_taunter == taunter)
        {
            _taunter = null;
            _expiresAt = 0f;
        }
    }

    /// <summary>坦克免疫判定：剑盾/重装（高防扛线）免疫嘲讽（强制索敌与眩晕同口径）。</summary>
    public static bool IsImmune(UnitBase unit)
    {
        if (unit is Hero)
        {
            var job = PlayerJobDefs.GetSelected();
            return job == PlayerJobId.SwordShield || job == PlayerJobId.Heavy;
        }
        return false;
    }
}
