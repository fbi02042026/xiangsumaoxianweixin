using UnityEngine;

/// <summary>
/// 【2026-12-22 主人拍板·毒雾词条】攻击附带中毒：每秒跳目标 MaxHp × PoisonRatio，持续 4 秒。
/// 轻量口径：直接写 currentHp（不走 TakeDamage，避免毒伤反弹/吸血连环），
/// 钳到最低 1 血不判死——毒单独不杀怪，正常攻击收割（防「毒死判定绕过死亡链」的口径事故）。
/// 协程挂在受害者自身（MonoBehaviour），受害者死亡/回池时自然终止（isDead 早退）。
/// </summary>
public static class PoisonMistRunner
{
    public const float Duration = 4f;

    /// <param name="ratio">每秒跳最大生命的比例（0.03 = 3%/秒）</param>
    public static void Apply(UnitBase victim, float ratio)
    {
        if (victim == null || victim.isDead || ratio <= 0f) return;
        if (victim.attr == null) return;
        victim.StartCoroutine(PoisonCo(victim, ratio));
    }

    static System.Collections.IEnumerator PoisonCo(UnitBase v, float ratio)
    {
        float t = 0f;
        while (t < Duration)
        {
            yield return new WaitForSeconds(1f);
            if (v == null || v.isDead || v.attr == null) yield break;
            t += 1f;
            float maxHp = Mathf.Max(1f, v.attr.GetAttr(AttrType.MaxHp));
            float dmg = maxHp * ratio;
            v.currentHp = Mathf.Max(1f, v.currentHp - dmg);   // 钳 1 血：毒不判死
            DamageTextSystem.Instance?.SpawnDamageText(v.GetHitPosition(), Mathf.RoundToInt(dmg), false, v.isAlly);
        }
    }
}
