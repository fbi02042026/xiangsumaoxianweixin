using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 背包格品质框（拆分自 BackpackGridVisual，主文件 > 800 行后的新增分片）。
///
/// 【2026-12-27 主人口径】随身仓库/背包装备格按品质替换框：
/// 有装备的格用 <see cref="EquipRarityFrame.SpriteOf"/> 五档品质框（白/绿/蓝/紫/金）铺满格子、
/// 垫在图标与锁标之下；道具/展示位/空格收起品质框，露出格子默认道具图标框。
/// 旧 3px 稀有度描边 <see cref="EquipRarityRim"/> 在装备格退役（由本品质框取代）。
/// </summary>
public static partial class BackpackGridVisual
{
    /// <summary>
    /// 每个格子只保留一个品质框节点（Cell 根下，垫在图标/锁标之下），刷新开始时统一收起；
    /// 有装备的格再按稀有度换成五档框。
    /// </summary>
    static void ResetCellRarityFrames(RectTransform gridContainer)
    {
        if (gridContainer == null) return;
        for (int i = 0; i < gridContainer.childCount; i++)
        {
            var frame = FindDirectChild(gridContainer.GetChild(i), RarityFrameNode);
            if (frame != null) frame.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// <paramref name="rarity"/> 非空 → 五档框铺满宿主格并显示；空（道具/展示位/空格）→ 收起。
    /// 框中心实心，必须垫在图标之下（新节点插到宿主首个子节点）。
    /// </summary>
    static void ApplyCellRarityFrame(Transform host, Rarity? rarity)
    {
        if (host == null) return;
        var frame = FindDirectChild(host, RarityFrameNode);
        if (!rarity.HasValue)
        {
            if (frame != null) frame.gameObject.SetActive(false);
            return;
        }
        Sprite sp = EquipRarityFrame.SpriteOf(rarity.Value);
        if (sp == null)
        {
            if (frame != null) frame.gameObject.SetActive(false);
            return;   // 缺图已在 EquipRarityFrame 内 LogError
        }
        if (frame == null)
        {
            var go = new GameObject(RarityFrameNode, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(host, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            go.transform.SetAsFirstSibling();   // 压在格子底图上、图标/锁标之下
            frame = go.transform;
        }
        frame.gameObject.SetActive(true);
        var img = frame.GetComponent<Image>();
        img.sprite = sp;
        img.type = Image.Type.Simple;
        img.preserveAspect = true;
        img.color = Color.white;
        img.raycastTarget = false;
    }
}
