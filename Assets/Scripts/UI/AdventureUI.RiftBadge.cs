using UnityEngine;
using UnityEngine.UI;

// 冒险界面 partial —— 无限裂隙层数牌「精英 / Boss 怪物头像角标」（2026-12-04 主人拍板）
//
// 主人需求：精英层（5/15/25…）与 Boss 层（10/20/30…）的层数牌上挂一只该章怪物头像，
// 一眼看清这层是硬仗；普通层不挂。Boss 取该章正式 Boss（sprite 12），精英取该章精英段
// 最后一只（sprite 9，表定 affix 空、精英段）。每层牌按自己的层号算章（每 20 层换章），
// 图源走 AdventureUI.LoadMonsterSprite 唯一出口（与冒险日志图鉴、词条怪提示同款）。
//
// 挂载口径（不动 prefab，运行时代码建）：
//   · 角标挂在槽位的「岛」节点下，岛锚中心 (0.5,0.5)、151×155；
//   · 位置 = 岛的左上角内侧。避让：宝箱在岛上方中央 (0,56)、Boss 钻石角标在宝箱右上角、
//     编号 bg 在 (0,-18) —— 左上角这三者都不占，互不重叠；
//   · 幂等建一次，之后只改显隐 / 换图（层数牌会随直达预览翻滚反复刷新）。
//
// 不碰：钻石角标、编号、出生点头像箭头、5 张牌布局、主线槽位、任何 prefab / .meta。

public partial class AdventureUI
{
    /// <summary>精英/Boss 头像角标节点名（幂等键）。</summary>
    const string RiftStageBadgeName = "层类型头像角标";
    /// <summary>头像边长（岛宽 151 的约 0.4，一眼可见又不压住编号）。</summary>
    const float RiftStageBadgeSize = 60f;
    /// <summary>头像中心距岛左上角的内缩（x 向右、y 向下，均为正）。</summary>
    const float RiftStageBadgeInset = 36f;

    /// <summary>
    /// 给一张裂隙层数牌刷「层类型头像角标」（ApplyRiftPlateNumbers 每张牌调一次）。
    /// <paramref name="slot"/> = 层数牌槽位（1-1 等，含「岛」子节点）；<paramref name="stage"/> = 该牌层号。
    /// </summary>
    void ApplyRiftStageBadge(RectTransform slot, int stage)
    {
        if (slot == null) return;

        bool isBoss = GameConfig.IsEndlessBossStage(stage);
        bool isElite = GameConfig.IsEndlessEliteStage(stage);
        bool show = isBoss || isElite;

        var island = slot.Find("岛") as RectTransform;
        if (island == null)
        {
            if (show)
                Debug.LogError("[AdventureUI] 裂隙层数牌缺「岛」节点，层类型头像角标无从挂载（缺真值不兜底）");
            return;
        }

        var badge = EnsureRiftStageBadge(island);
        if (badge == null) return;

        // 普通层：收起角标（5 张牌是复用槽位，翻滚/换窗时同一张牌会变成普通层）
        if (!show)
        {
            if (badge.gameObject.activeSelf) badge.gameObject.SetActive(false);
            return;
        }
        if (!badge.gameObject.activeSelf) badge.gameObject.SetActive(true);

        // 按该层章号取代表怪：Boss = sprite 12 正式 Boss；精英 = 精英段最后一只（sprite 9）
        int chapter = GameConfig.EndlessChapterForStage(stage);
        MonsterConfig cfg = PickRiftBadgeMonster(chapter, isBoss);
        if (cfg == null)
        {
            // 缺表：收起角标并报错，不摆一个空框（缺真值不兜底）
            Debug.LogError($"[AdventureUI] 裂隙第 {stage} 层（章 {chapter}）取不到{(isBoss ? "Boss" : "精英")}怪配置，头像角标不显示");
            badge.gameObject.SetActive(false);
            return;
        }

        Sprite sp = LoadMonsterSprite(cfg);   // 唯一出口，缺图由它负责报错
        if (sp != null)
        {
            badge.sprite = sp;
            badge.color = Color.white;
        }
        else
        {
            Debug.LogError($"[AdventureUI] 裂隙第 {stage} 层头像缺图：{cfg.id}（LoadMonsterSprite 返回空）");
            badge.gameObject.SetActive(false);
        }
    }

    /// <summary>幂等建/取「岛」左上角的头像角标（只建一次，几何按岛的 rect 现算）。</summary>
    static Image EnsureRiftStageBadge(RectTransform island)
    {
        var found = island.Find(RiftStageBadgeName) as RectTransform;
        Image badge = found != null ? found.GetComponent<Image>() : null;
        if (badge == null)
        {
            var go = new GameObject(RiftStageBadgeName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(island, false);
            found = go.GetComponent<RectTransform>();
            badge = go.GetComponent<Image>();
            found.anchorMin = new Vector2(0.5f, 0.5f);
            found.anchorMax = new Vector2(0.5f, 0.5f);
            found.pivot = new Vector2(0.5f, 0.5f);
            badge.raycastTarget = false;
            badge.preserveAspect = true;
            found.SetAsLastSibling();   // 压在岛面之上
        }

        // 位置按岛的实际尺寸现算（岛 151×155，锚中心）：左上角内侧
        float w = island.rect.width;
        float h = island.rect.height;
        if (w <= 1f || h <= 1f)
        {
            Debug.LogError("[AdventureUI] 裂隙层数牌「岛」尺寸异常，头像角标不排版（缺真值不兜底）");
            return badge;
        }
        found.sizeDelta = new Vector2(RiftStageBadgeSize, RiftStageBadgeSize);
        found.anchoredPosition = new Vector2(
            -w * 0.5f + RiftStageBadgeInset,
            h * 0.5f - RiftStageBadgeInset);
        return badge;
    }

    /// <summary>
    /// 按游戏章取头像代表怪：Boss = 该章 isBoss 且 spriteIndex=MONSTERS_PER_CHAPTER(12) 的正式 Boss；
    /// 精英 = 该章 spriteIndex=9（精英段最后一只，affix 空）。取不到时各回退到同档最接近的一只。
    /// </summary>
    static MonsterConfig PickRiftBadgeMonster(int gameChapter, bool boss)
    {
        var cm = ConfigManager.Instance;
        if (cm == null) return null;
        var list = cm.GetChapterPreviewMonsters(gameChapter);   // 小怪在前、Boss 在后，按 spriteIndex 排
        if (list == null || list.Count == 0) return null;

        if (boss)
        {
            var formal = list.Find(m => m.isBoss && m.spriteIndex == GameConfig.MONSTERS_PER_CHAPTER);
            if (formal != null) return formal;
            // 退而求其次：该章编号最大的 Boss（10/11）
            MonsterConfig best = null;
            for (int i = 0; i < list.Count; i++)
                if (list[i].isBoss && (best == null || list[i].spriteIndex > best.spriteIndex)) best = list[i];
            return best;
        }

        var elite = list.Find(m => !m.isBoss && m.spriteIndex == 9);
        if (elite != null) return elite;
        // 退而求其次：该章非 Boss 里编号最大的（精英段末位）
        MonsterConfig fallback = null;
        for (int i = 0; i < list.Count; i++)
            if (!list[i].isBoss && (fallback == null || list[i].spriteIndex > fallback.spriteIndex)) fallback = list[i];
        return fallback;
    }
}
