using UnityEngine;

/// <summary>
/// Monster partial —— 主线「悬赏狂潮」客串悬赏怪的运行时标记、金币皮与专属缩放。
/// 【2026-12-18】这些字段不序列化、不进 prefab/存档；对象池复用由 <see cref="ResetForReuse"/>
/// 调 <see cref="ClearBountyRuntimeFields"/> 清干净，严禁把「悬赏客串」身份 / 金币皮 / 赏金
/// 带到下一只从池里取出的普通怪身上。
/// </summary>
public partial class Monster
{
    /// <summary>true=本只是悬赏系统额外刷出的客串目标：不占波次清场计数、死亡走悬赏独立分流。</summary>
    [System.NonSerialized] public bool IsBountyExtra;

    /// <summary>击杀本只客串怪发放的悬赏金币（0=非悬赏 / 无赏金）。</summary>
    [System.NonSerialized] public int BountyGold;

    /// <summary>悬赏金币皮肤名（金币小怪 / 金币精英 / 金币boss）；非空时 LoadSprite 走金币目录。</summary>
    [System.NonSerialized] public string BountySkinOverride;

    /// <summary>回池 / 复用时清掉全部悬赏运行时痕迹（由 Monster.ResetForReuse 统一调用）。</summary>
    public void ClearBountyRuntimeFields()
    {
        IsBountyExtra = false;
        BountyGold = 0;
        BountySkinOverride = null;
    }

    /// <summary>
    /// Init 全部乘区算完后对客串怪做悬赏强度缩放：血 / 攻按倍率二次修正
    /// （口径与 <see cref="ApplyWaveAttackBoost"/> 相同），血量上限改完把当前血拉满（客串怪出生即满血）。
    /// 倍率为 1 时不动，保证普通模板零副作用。
    /// </summary>
    public void ApplyBountyStatScale(float hpMul, float atkMul)
    {
        if (attr == null) return;

        if (hpMul > 0.0001f && Mathf.Abs(hpMul - 1f) > 0.0001f)
        {
            float hp = Mathf.Max(1f, attr.GetAttr(AttrType.MaxHp) * hpMul);
            attr.SetAttr(AttrType.MaxHp, hp);
            currentHp = hp;
        }

        if (atkMul > 0.0001f && Mathf.Abs(atkMul - 1f) > 0.0001f)
        {
            float atk = attr.GetAttr(AttrType.Attack);
            if (atk > 0f) attr.SetAttr(AttrType.Attack, atk * atkMul);
            float magic = attr.GetAttr(AttrType.MagicAttack);
            if (magic > 0f) attr.SetAttr(AttrType.MagicAttack, magic * atkMul);
        }
    }

    /// <summary>
    /// 客串怪体型缩放：乘在 Init 已算好的 MoveRoot 基准缩放之上
    /// （与狂暴放大 <c>_enrageBaseScale</c> 同一节点口径，不直接改 transform.localScale）。
    /// </summary>
    public void ApplyBountyBodyScale(float mul)
    {
        if (MoveRoot == null) return;
        if (mul <= 0.0001f || Mathf.Abs(mul - 1f) <= 0.0001f) return;
        MoveRoot.localScale *= mul;
    }
}
