using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 考核执照弹窗 — 考核奖励格（LicenceUI 的 partial，单一职责：按 LicenceDefs 奖励表铺 3×2 奖励格）。
/// <para>【2027-01-02 主人「现在的奖励怎么全是钻石」】旧版卡片只有一格写死钻石图标+数量，
/// 现在把预制体原有 RewardFrame 扩成 6 格网格（3 列 × 2 行），逐项展示该档真实奖励：
/// 钻石 / 金币 / 普通或高级招募卷 / 里程武器 / 传奇佣兵；S 档把集齐大奖的 500 钻 + 5 高级卷合并计入总数。
/// 只改运行时实例，不动 prefab 文件；图标一律 preserveAspect=true（修「钻石拉伸不是原比例」）。</para>
/// <para>缺图标 / 越界一律 LogError，不静默兜底。</para>
/// </summary>
public partial class LicenceUI
{
    const int RewardCols = 3;
    const int RewardMaxSlots = 6;
    const float RewardSlotSize = 68f;
    const float RewardColStepX = 78f;

    sealed class RewardSlot
    {
        public RectTransform root;
        public Image icon;
        public Text qty;
    }

    RectTransform _rewardGrid;
    readonly List<RewardSlot> _rewardSlots = new List<RewardSlot>();

    /// <summary>把预制体唯一的 RewardFrame 扩成 3×2 奖励网格（右列、RewardTitle 下方）。</summary>
    void BindRewardGrid()
    {
        _rewardSlots.Clear();
        var card = Find<RectTransform>("Panel/Card");
        var template = Find<Image>("Panel/Card/RewardFrame");
        var tplIcon = Find<Image>("Panel/Card/RewardFrame/RewardIcon");
        var tplQty = Find<Text>("Panel/Card/RewardFrame/Qty");
        if (card == null || template == null || tplIcon == null || tplQty == null) return;

        var gridGo = new GameObject("RewardGrid", typeof(RectTransform));
        gridGo.layer = gameObject.layer;
        _rewardGrid = gridGo.GetComponent<RectTransform>();
        _rewardGrid.SetParent(card, false);
        _rewardGrid.anchorMin = _rewardGrid.anchorMax = new Vector2(0.5f, 0.5f);
        _rewardGrid.pivot = new Vector2(0.5f, 0.5f);
        _rewardGrid.anchoredPosition = new Vector2(196f, -96f);
        _rewardGrid.sizeDelta = new Vector2(240f, 200f);

        for (int i = 0; i < RewardMaxSlots; i++)
        {
            RectTransform slotRt;
            Image icon;
            Text qty;
            if (i == 0)
            {
                slotRt = template.rectTransform;
                slotRt.SetParent(_rewardGrid, false);
                icon = tplIcon;
                qty = tplQty;
            }
            else
            {
                var clone = Instantiate(template, _rewardGrid);
                clone.name = "RewardSlot" + i;
                slotRt = clone.rectTransform;
                icon = clone.transform.Find("RewardIcon").GetComponent<Image>();
                qty = clone.transform.Find("Qty").GetComponent<Text>();
            }

            slotRt.anchorMin = slotRt.anchorMax = new Vector2(0.5f, 0.5f);
            slotRt.pivot = new Vector2(0.5f, 0.5f);
            slotRt.localScale = Vector3.one;
            int col = i % RewardCols;
            int row = i / RewardCols;
            slotRt.anchoredPosition = new Vector2((col - 1) * RewardColStepX, row == 0 ? 40f : -56f);
            slotRt.sizeDelta = new Vector2(RewardSlotSize, RewardSlotSize);
            var frameImg = slotRt.GetComponent<Image>();
            if (frameImg != null) frameImg.raycastTarget = false;

            var iconRt = icon.rectTransform;
            iconRt.anchoredPosition = new Vector2(0f, 1f);
            iconRt.sizeDelta = new Vector2(60f, 60f);
            icon.preserveAspect = true;   // 保原比例，奖励图标不再拉伸
            icon.raycastTarget = false;

            var qtyRt = qty.rectTransform;
            qtyRt.anchoredPosition = new Vector2(0f, -48f);
            qtyRt.sizeDelta = new Vector2(80f, 26f);
            qty.fontSize = 26;
            qty.alignment = TextAnchor.MiddleCenter;
            qty.horizontalOverflow = HorizontalWrapMode.Overflow;
            qty.verticalOverflow = VerticalWrapMode.Overflow;
            qty.raycastTarget = false;
            if (qty.font == null) qty.font = GameFonts.GetChinese();

            _rewardSlots.Add(new RewardSlot { root = slotRt, icon = icon, qty = qty });
        }
    }

    /// <summary>按该档奖励表刷新奖励格；没人用的格子收起。</summary>
    void RefreshRewards(int idx)
    {
        if (_rewardSlots.Count == 0) return;
        var exam = LicenceDefs.Of(idx);
        bool last = idx == LicenceDefs.Count - 1;
        int used = 0;

        // S 档：集齐五档大奖 = 称号「五照通」+ 钻石 500 + 高级招募卷 5（与 GrantGrandPrize 同口径合并展示）
        int diamond = exam.Diamond + (last ? 500 : 0);
        int legendaryScroll = exam.ScrollLegendary + (last ? 5 : 0);
        if (diamond > 0) AddRewardSlot(ref used, CommonIconSprites.Load("icon_diamond_blue"), "×" + diamond, "钻石");
        if (exam.Gold > 0) AddRewardSlot(ref used, CommonIconSprites.Load("icon_gold"), "×" + exam.Gold, "金币");
        if (exam.ScrollCommon > 0) AddRewardSlot(ref used, CommonIconSprites.Load("icon_hire_scroll"), "×" + exam.ScrollCommon, "普通招募卷");
        if (legendaryScroll > 0) AddRewardSlot(ref used, CommonIconSprites.Load("高级招募卷轴"), "×" + legendaryScroll, "高级招募卷");
        if (exam.RewardKind == 1) AddRewardSlot(ref used, EquipIcons.Get("Sword_1"), "×1", "里程武器");
        else if (exam.RewardKind == 2) AddRewardSlot(ref used, MercPortraitSprites.GetHead("H024"), "×1", "传奇佣兵");

        for (int i = 0; i < _rewardSlots.Count; i++)
        {
            bool on = i < used;
            if (_rewardSlots[i].root.gameObject.activeSelf != on)
                _rewardSlots[i].root.gameObject.SetActive(on);
        }
    }

    void AddRewardSlot(ref int used, Sprite sprite, string qtyText, string what)
    {
        if (used >= _rewardSlots.Count)
        {
            Debug.LogError("[Licence] 奖励格不够：已有 " + _rewardSlots.Count + " 格，装不下「" + what + "」");
            return;
        }
        var slot = _rewardSlots[used++];
        if (sprite == null) Debug.LogError("[Licence] 奖励图标取不到：" + what);
        slot.icon.enabled = sprite != null;
        slot.icon.sprite = sprite;
        slot.qty.text = qtyText;
    }
}
