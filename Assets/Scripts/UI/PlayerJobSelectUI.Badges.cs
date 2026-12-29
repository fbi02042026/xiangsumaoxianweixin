using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 职业三选一 —— 卡片角标与选中表现（纯位移拆出，无逻辑改动）
public partial class PlayerJobSelectUI
{
    /// <summary>
    /// 「上次选择」角标（2026-10-18 主人拍板）：上次出战职业的卡片右上角挂「上次选择」四个字。
    /// 运行时创建、不动预制体；角标只标记「上次用的」，不随本次点选变化；引导局不显示。
    /// </summary>
    void UpdateLastPickBadges()
    {
        // 【2026-11-23】换职业模式不显示「上次选择」：那张卡语义是「当前职业」，
        // 走 CurrentJobBadge（同一位置），两个角标一起开会叠印。
        bool showBadge = !_opts.TutorialForceSwordFirst
                         && _opts.Mode != PickMode.ChangeJob
                         && _lastPick.HasValue;
        for (int i = 0; i < _cards.Count; i++)
        {
            if (i >= _offer.Count) continue;
            var cardTf = _cards[i].Button != null ? _cards[i].Button.transform : null;
            if (cardTf == null) continue;
            bool want = showBadge && _offer[i] == _lastPick.Value;
            var badge = FindDeep(cardTf, "LastPickBadge");
            if (badge == null && want)
                badge = CreateLastPickBadge(cardTf);
            if (badge != null)
                badge.gameObject.SetActive(want);
        }
    }

    /// <summary>建一颗右上角「上次选择」小角标：深色半透底 + 浅金字，锚死卡片右上角。</summary>
    static Transform CreateLastPickBadge(Transform card)
    {
        var go = new GameObject("LastPickBadge", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(card, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-2f, -2f);
        rt.sizeDelta = new Vector2(112f, 36f);
        var img = go.GetComponent<Image>();
        img.color = new Color(0.08f, 0.07f, 0.1f, 0.72f);
        img.raycastTarget = false;

        var t = CreateText(go.transform, "Label", "上次选择", 19, TextAnchor.MiddleCenter);
        Stretch(t.rectTransform);
        t.color = new Color(1f, 0.9f, 0.45f, 1f);
        return go.transform;
    }

    /// <summary>
    /// 【2026-11-20 主人拍板】「建议」角标（红底白字）：首次定职时给被建议职业（剑盾卫士）的卡片右上角挂「建议」二字，
    /// 和引导台词「头回下裂隙，我建议你报剑盾」呼应。只作用 FirstFree 模式；位置沿用「上次选择」角标的右上角锚点，
    /// 两种角标不会同时出现（首次定职是新号、无 lastPick）。运行时创建、不动预制体。
    /// </summary>
    void UpdateSuggestBadges()
    {
        bool show = _opts.Mode == PickMode.FirstFree;
        for (int i = 0; i < _cards.Count; i++)
        {
            if (i >= _offer.Count) continue;
            var cardTf = _cards[i].Button != null ? _cards[i].Button.transform : null;
            if (cardTf == null) continue;
            bool want = show && _offer[i] == PlayerJobId.SwordShield;
            var badge = FindDeep(cardTf, "SuggestBadge");
            if (badge == null && want)
                badge = CreateSuggestBadge(cardTf);
            if (badge != null)
                badge.gameObject.SetActive(want);
        }
    }

    /// <summary>建一颗右上角「建议」小角标：金边红底图 + 金字、短条，锚死卡片右上角（与 LastPickBadge 同位置，互斥出现）。
    /// 【2026-11-20 主人拍板】参考每日登录「限定」角标：底条缩短、字改金黄 20 号。
    /// 【2026-11-21 主人拍板】底图改用每日登录「限定字底」原图；底图为原图时 Image 必须 Color.white，不再叠红 tint。
    /// 【2026-12-25 主人拍板】整颗放大一倍（64×34 → 128×68，字 20 → 40 号）并往下挪一点（-2 → -12）。</summary>
    static Transform CreateSuggestBadge(Transform card)
    {
        var go = new GameObject("SuggestBadge", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(card, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-2f, -12f);
        rt.sizeDelta = new Vector2(128f, 68f);
        var img = go.GetComponent<Image>();
        img.sprite = Resources.Load<Sprite>("UI/Art/每日登录/每日登录_0003_限定字底");
        img.color = Color.white;   // 底图自带颜色，叠红 tint 会染脏金边
        img.raycastTarget = false;

        var t = CreateText(go.transform, "Label", "建议", 40, TextAnchor.MiddleCenter);
        Stretch(t.rectTransform);
        t.color = new Color(1f, 0.9f, 0.5f, 1f);   // 金黄字（同「限定」角标）
        return go.transform;
    }

    /// <summary>【2026-12-25】职业卡技能名独立节点：只建节点（带描边），文字 / 品质色 / 位置由 RefreshCardsVisual 每次刷新写入。
    /// 建在卡片最后（画在最上层），不挡射线；无自带技能的职业保持隐藏。</summary>
    static Text CreateSkillNameNode(Transform card)
    {
        if (card == null) return null;
        var t = CreateText(card, "SkillName", "", SkillNameFontSize, TextAnchor.MiddleCenter);
        t.supportRichText = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var rt = t.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(SkillBoxX, SkillNameY);
        rt.sizeDelta = new Vector2(SkillBoxWidth, SkillNameBoxHeight);
        var ol = t.gameObject.AddComponent<Outline>();
        ol.effectColor = RarityPalette.Outline;
        ol.effectDistance = new Vector2(SkillNameOutlineSize, -SkillNameOutlineSize);
        ol.useGraphicAlpha = true;
        t.gameObject.SetActive(false);
        return t;
    }

    /// <summary>
    /// 【2026-11-23】换职业模式的「当前」角标：标出玩家此刻的职业（那张卡不可选、已压暗）。
    /// 与「上次选择 / 建议」同位置、三种角标互斥出现；运行时建，不碰预制体。
    /// </summary>
    void UpdateCurrentJobBadges()
    {
        bool show = _opts.Mode == PickMode.ChangeJob;
        for (int i = 0; i < _cards.Count; i++)
        {
            if (i >= _offer.Count) continue;
            var cardTf = _cards[i].Button != null ? _cards[i].Button.transform : null;
            if (cardTf == null) continue;
            bool want = show && _offer[i] == PlayerJobDefs.GetSelected();
            var badge = FindDeep(cardTf, "CurrentJobBadge");
            if (badge == null && want)
                badge = CreateCurrentBadge(cardTf);
            if (badge != null)
                badge.gameObject.SetActive(want);
        }
    }

    /// <summary>建一颗右上角「当前」小角标：深底 + 浅蓝字，锚死卡片右上角（与「建议」角标同尺寸）。</summary>
    static Transform CreateCurrentBadge(Transform card)
    {
        var go = new GameObject("CurrentJobBadge", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(card, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-2f, -2f);
        rt.sizeDelta = new Vector2(64f, 34f);
        var img = go.GetComponent<Image>();
        img.color = new Color(0.08f, 0.07f, 0.1f, 0.78f);
        img.raycastTarget = false;

        var t = CreateText(go.transform, "Label", "当前", 20, TextAnchor.MiddleCenter);
        Stretch(t.rectTransform);
        t.color = new Color(0.75f, 0.92f, 1f, 1f);
        return go.transform;
    }

    static void EnsureCardSelectFx(ref CardBind bind, Transform cardTf)
    {
        if (cardTf == null) return;
        bind.DimGroup = cardTf.GetComponent<CanvasGroup>();
        if (bind.DimGroup == null)
            bind.DimGroup = cardTf.gameObject.AddComponent<CanvasGroup>();

        var outlineHost = bind.Frame != null ? bind.Frame.gameObject : cardTf.gameObject;
        bind.SelectOutline = outlineHost.GetComponent<Outline>();
        if (bind.SelectOutline == null)
            bind.SelectOutline = outlineHost.AddComponent<Outline>();
        bind.SelectOutline.effectColor = new Color(1f, 0.85f, 0.25f, 0.95f);
        bind.SelectOutline.effectDistance = new Vector2(4f, -4f);
        bind.SelectOutline.useGraphicAlpha = true;
        bind.SelectOutline.enabled = false;
    }

    static void ApplyCardSelectVisual(CardBind c, bool selected, bool anySelected, bool isCurrentJob = false)
    {
        if (c.DimGroup != null)
        {
            // 【2026-11-23】当前职业卡（换职业模式）恒暗，且不参与放大/缩小 —— 它不在本次候选里
            c.DimGroup.alpha = isCurrentJob ? 0.45f : (anySelected && !selected ? 0.4f : 1f);
            // 默认三卡 0.98；有选中时：选中 1.02，另外两张 0.95（均以预制体卡片原缩放为基准）
            var bs = (c.BaseScale.x <= 0.0001f || c.BaseScale.y <= 0.0001f || c.BaseScale.z <= 0.0001f)
                ? Vector3.one : c.BaseScale;
            if (isCurrentJob)
                c.DimGroup.transform.localScale = bs;
            else if (!anySelected)
                c.DimGroup.transform.localScale = bs * 0.98f;
            else
                c.DimGroup.transform.localScale = selected
                    ? bs * 1.02f
                    : bs * 0.95f;
        }

        if (c.SelectOutline != null)
            c.SelectOutline.enabled = selected;

        // 选中态只做「描边 + 缩放 + 透明度」，不改 Frame/Button 的颜色，
        // 保留预制体里美术配好的卡面配色。
    }

    static void ApplyRecommendStars(Transform ratingRoot, int stars)
    {
        if (ratingRoot == null) return;
        stars = Mathf.Clamp(stars, 0, 3);
        // 兼容旧 Text Rating
        var legacy = ratingRoot.GetComponent<Text>();
        if (legacy != null && ratingRoot.childCount == 0)
        {
            legacy.text = stars <= 0 ? "◇◇◇" : new string('◆', stars) + new string('◇', 3 - stars);
            return;
        }
        for (int s = 1; s <= 3; s++)
        {
            var full = FindDeep(ratingRoot, "满星" + s);
            if (full == null) continue;
            bool on = s <= stars;
            var fullImg = full.GetComponent<Image>();
            var empty = FindDeep(full, "空星");
            if (empty != null)
            {
                full.gameObject.SetActive(true);
                if (fullImg != null) fullImg.enabled = on;
                empty.gameObject.SetActive(!on);
            }
            else if (fullImg != null)
            {
                full.gameObject.SetActive(true);
                fullImg.enabled = on;
            }
            else
                full.gameObject.SetActive(on);
        }
    }

    static void CreateStatRow(Transform parent, string rowName, string text, float y)
    {
        var row = CreateUi(rowName, parent, typeof(RectTransform)).transform;
        var rrt = row.GetComponent<RectTransform>();
        rrt.anchorMin = rrt.anchorMax = new Vector2(0.5f, 1f);
        rrt.pivot = new Vector2(0.5f, 1f);
        rrt.sizeDelta = new Vector2(170f, 28f);
        rrt.anchoredPosition = new Vector2(0f, y);
        var t = CreateText(row, "Stats", text, 16, TextAnchor.MiddleLeft);
        Stretch(t.rectTransform);
        t.color = new Color(0.25f, 0.18f, 0.1f);
    }
}
