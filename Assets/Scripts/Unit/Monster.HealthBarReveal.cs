using UnityEngine;

/// <summary>
/// 怪物头顶世界血条（2026-12-29 改为按层级分档，规格读 monster_tier_visual / MonsterTierVisualTable）：
/// · 常显档（词缀 / 精英 / 首领，reveal_on_hit=0）：Init 末尾 EnsureWorldTierBar() 立即建条；
/// · 普通档（reveal_on_hit=1）：受击且实际掉血后由 RevealHealthBarOnHit() 首次创建（唯一触发点 = 实际扣血之后）。
/// 复用既有世界空间 MonsterHealthBar.Create；未受击不创建，回池收起。
/// </summary>
public partial class Monster
{
    /// <summary>Init 末尾调用：常显档把世界血条建出来；普通档什么都不做（受击才显）。</summary>
    internal void EnsureWorldTierBar()
    {
        if (isDead) return;
        if (MonsterTierVisualTable.Get(TierValue).revealOnHit) return;   // 普通档受击才显
        if (_worldHpBar == null)
        {
            _worldHpBar = MonsterHealthBar.Create(this);
            PlaceHealthBarAboveHead();
        }
        else if (!_worldHpBar.gameObject.activeSelf)
            _worldHpBar.gameObject.SetActive(true);
        if (_worldHpBar != null)
            _worldHpBar.SyncHpVisual(flash: false);
    }

    /// <summary>受击且实际掉血后调用：首次创建血条，后续只刷新数值与受击闪烁。</summary>
    internal void RevealHealthBarOnHit()
    {
        if (isDead) return;
        if (_worldHpBar == null)
        {
            _worldHpBar = MonsterHealthBar.Create(this);
            PlaceHealthBarAboveHead();
        }
        else if (!_worldHpBar.gameObject.activeSelf)
            _worldHpBar.gameObject.SetActive(true);
        if (_worldHpBar != null)
            _worldHpBar.SyncHpVisual(flash: true);
    }

    /// <summary>
    /// 把世界血条从默认脚底锚挪到精灵头顶：与头顶词条标签同一套 body 逆变换口径，
    /// 血条比标签（+0.12）再高 0.22，两者不重叠。
    /// </summary>
    internal void PlaceHealthBarAboveHead()
    {
        if (_worldHpBar == null) return;
        Transform body = GetBodyTransform();
        if (body == null) return;
        float y = 0.85f;
        if (sr != null && sr.sprite != null)
        {
            Vector3 topLocal = body.InverseTransformPoint(sr.bounds.max);
            y = Mathf.Max(y, topLocal.y + 0.34f);
        }
        float rootAbs = Mathf.Max(0.01f, Mathf.Abs(body.lossyScale.y));
        _worldHpBar.transform.localPosition = new Vector3(0f, y / rootAbs, 0f);
    }

    /// <summary>回池时收起血条：下次复用仍从隐藏态开始，挨打才出现。</summary>
    internal void HideHealthBarForReuse()
    {
        if (_worldHpBar != null)
            _worldHpBar.gameObject.SetActive(false);
    }
}
