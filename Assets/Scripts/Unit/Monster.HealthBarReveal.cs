using UnityEngine;

/// <summary>
/// 【2026-11-30 主人拍板】怪物头顶血条：只有挨过打的怪才显示。
/// 复用既有世界空间 MonsterHealthBar.Create；未受击不创建，回池收起。
/// 唯一触发点 = Monster.TakeDamage 实际掉血之后。
/// </summary>
public partial class Monster
{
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
