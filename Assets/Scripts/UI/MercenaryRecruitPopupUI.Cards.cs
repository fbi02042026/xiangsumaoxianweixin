using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 卡片渲染：单卡刷新、技能槽文案、稀有度标签、已拥有灰显与养成徽记。
/// 【2026-10-23 主人拍板】原 MercenaryRecruitPopupUI.cs 已 1461 行（项目约定 >600 行必须拆），
/// 按职责切成 5 个 partial，本文件是其中之一。代码为原样搬运，逻辑未改。
/// </summary>
public partial class MercenaryRecruitPopupUI : MonoBehaviour
{
    void RefreshCard(int i)
    {
        var c = cards[i];
        if (c == null || c.root == null) return;
        var offer = i < _offers.Count ? _offers[i] : null;
        bool on = offer != null;
        c.root.SetActive(on);
        if (!on)
        {
            ApplyHiredVisual(c, false);
            return;
        }

        var rarity = MercHireSession.OfferRarity(offer);
        string job = MercenaryManager.Instance != null
            ? MercenaryManager.Instance.GetJobName(offer.mercId)
            : "";

        if (c.nicknameText != null)
            c.nicknameText.text = string.IsNullOrEmpty(offer.nickname) ? "—" : offer.nickname;
        if (c.nameText != null)
            c.nameText.text = string.IsNullOrEmpty(offer.displayName) ? offer.mercId : offer.displayName;
        if (c.rarityText != null)
        {
            c.rarityText.text = RarityLabel(rarity);
            c.rarityText.color = RarityPalette.Get(rarity);   // 稀有度标签字色跟稀有度走（色值唯一出口 RarityPalette）
        }

        if (c.roleIcon != null)
        {
            // 招募卡的 Role 角标 = 佣兵职业四分类徽标（Icons/职业icon），唯一入口 JobIconResolver.CombatBadge
            var sp = JobIconResolver.CombatBadge(job);
            c.roleIcon.sprite = sp;
            c.roleIcon.enabled = sp != null;
            c.roleIcon.color = Color.white;
            // 【2026-10-19 主人拍板】职业徽章素材原生 42×50，显示不许改变图片大小：
            // 节点尺寸跟随精灵原生宽高，且不开 preserveAspect（那会按节点框改显示尺寸）
            if (sp != null)
            {
                c.roleIcon.rectTransform.sizeDelta = new Vector2(sp.rect.width, sp.rect.height);
                c.roleIcon.preserveAspect = false;
            }
        }

        if (c.portrait != null)
        {
            string portraitKey = !string.IsNullOrEmpty(offer.hireId) ? offer.hireId : offer.mercId;
            var sp = MercPortraitSprites.GetStand(portraitKey)
                ?? (MercenaryManager.Instance != null ? MercenaryManager.Instance.GetIcon(offer.mercId) : null);
            c.portrait.sprite = sp;
            c.portrait.enabled = true;
            MercRarityFx.ApplyPortraitShine(c.portrait, portraitKey);   // 【2026-11-05】传奇佣兵立绘金色流光
            c.portrait.color = sp != null ? Color.white : new Color(0.35f, 0.32f, 0.38f, 1f);
            c.portrait.preserveAspect = true;
            if (sp != null)
                PortraitIdleMotion.EnsureOn(c.portrait.rectTransform, i * 0.31f);
            else
            {
                var idle = c.portrait.GetComponent<PortraitIdleMotion>();
                if (idle != null) idle.enabled = false;
            }
        }

        if (c.background != null)
        {
            // 【2026-11-11 主人拍板「请用路径加载」】Card0/1/2 卡面随佣兵稀有度切三档，
            // 一律走路径加载：MercHireSession.LoadRarityFrame → Resources/UI/Art/招募/
            // 酒馆_0000s_0006_传奇（金框）/ 酒馆_0000s_0010_稀有（蓝框）/ 酒馆_0000s_0009_普通（银框），
            // 带缓存。这三张 png 的 meta guid 是团结 56 字符长串，prefab 引用必断链
            // （拍板口径：56 字符不修，见 AGENTS.md §2.3），不许再走预制体底图引用。
            Sprite frame = MercHireSession.LoadRarityFrame(rarity);
            if (frame != null)
            {
                c.background.sprite = frame;
                c.background.color = Color.white;
            }
        }

        BindSkillTexts(c, offer);

        // 【2026-11-08 主人拍板】已拥有的候选可重复购买 = 转本命碎片（获取碎片的途径，
        // 与名册解锁 TavernUnlockUI.TryUnlock 的重复口径同源）：卡面不灰显、货币钮照常显示价格；
        // 已拥有卡用预制体黑罩 + 主人摆好的两行文案提示重复购买（代码不写 text），下方重复购买转碎片的业务不变。
        bool owned = MercHireSession.IsMercOwned(offer);
        ApplyHiredVisual(c, owned);

        RefreshGrowBadge(c, offer, rarity);

        int gold = MercHireSession.GoldCost(offer);
        bool isCommon = rarity == MercRosterDefs.MercRarity.Common;
        bool isLegendary = rarity == MercRosterDefs.MercRarity.Legendary;
        // 【2026-10-31 主人需求】买不起 → 货币钮文字变红（判定走单一出口 MercHireSession.CanAffordOffer）
        bool affordable = MercHireSession.CanAffordOffer(offer);

        // 【2026-10-19 主人拍板】一卡一钮，货币跟稀有度走：普通=金币；稀有=普通卷；传奇=稀有卷（高级卷）。
        // 两钮显隐每次显式设置（旧版漏关卷钮 → 同一张卡同时出现金币+卷轴两种购买方式，主人报过）。
        // 卡上没摆卷钮节点的（Card0）由金币钮节点顶位显示卷轴。
        bool useScrollNode = !isCommon && c.scrollButton != null;
        if (c.goldButton != null)
            c.goldButton.gameObject.SetActive(!useScrollNode);
        if (c.scrollButton != null)
            c.scrollButton.gameObject.SetActive(useScrollNode);
        if (useScrollNode)
        {
            FillCurrencyButton(c.scrollButtonImage, c.scrollIcon, c.scrollLabel1,
                c.scrollIconDefault, isCommon, isLegendary, gold, affordable);
        }
        else if (c.goldButton != null)
        {
            FillCurrencyButton(c.goldButton.GetComponent<Image>(), c.goldIcon, c.goldLabel,
                c.goldIconDefault, isCommon, isLegendary, gold, affordable);
        }
        // 【2026-12-15】第 8 关免费强抽：卡上不显示价格/卷轴数，统一写「免费」，
        // 免得玩家以为要花钱（实际 TryHireOffer 在 _freeDraw 下完全不扣费）。
        if (_freeDraw)
        {
            var freeLabel = useScrollNode ? c.scrollLabel1 : c.goldLabel;
            if (freeLabel != null)
            {
                freeLabel.text = "免费";
                freeLabel.color = Color.white;
            }
        }
    }

    /// <summary>余额不足时货币钮文字红色（2026-10-31 主人需求「不足变红，统一其他界面」；色值唯一出口 MercHireSession.InsufficientPriceColor）。</summary>
    static readonly Color InsufficientLabelColor = MercHireSession.InsufficientPriceColor;

    /// <summary>
    /// 货币钮统一填充：普通=金币钮「600」（金币图，不再写「金币」二字）；稀有=「普通卷x1」；传奇=「稀有卷x1」（卷图）。
    /// 外观按快照统一（金币一种样子、卷轴一种样子）：底图/颜色/尺寸/Label颜色都从快照套用，
    /// 字号统一 13（预制体金币钮 Label 16 / 卷钮 Label 11 不一致，主人报「按钮的字大小不一致」）。
    /// 【2026-10-31 主人需求】买不起（affordable=false）→ Label 变红；买得起用快照原色。
    /// </summary>
    void FillCurrencyButton(Image btnImg, Image icon, Text label, Sprite iconDefault,
        bool isCommon, bool isLegendary, int gold, bool affordable)
    {
        if (btnImg != null)
        {
            var matRarity = isLegendary ? MercRosterDefs.MercRarity.Legendary : MercRosterDefs.MercRarity.Rare;
            btnImg.material = !isCommon ? MercHireSession.LoadScrollButtonMaterial(matRarity) : null;

            // 外观快照套用： whichever 节点顶位，都长成对应货币的标准样子
            var lookSp = isCommon ? _goldBtnSprite : _scrollBtnSprite;
            if (lookSp != null) btnImg.sprite = lookSp;
            var lookSize = isCommon ? _goldBtnSize : _scrollBtnSize;
            var rt = btnImg.transform as RectTransform;
            if (rt != null && lookSize.x > 0f) rt.sizeDelta = lookSize;
            if (isCommon)
            {
                if (_goldBtnSprite != null) btnImg.color = _goldBtnColor;
            }
            else if (_scrollBtnSprite != null) btnImg.color = _scrollBtnColor;
        }

        if (icon != null)
        {
            Sprite sp;
            if (isCommon)
                sp = iconDefault;   // 金币图（预制体摆的）
            else
            {
                var scrollSp = isLegendary ? _legendaryScrollIcon : _commonScrollIcon;
                sp = scrollSp != null ? scrollSp : iconDefault;
            }
            icon.sprite = sp;
            icon.enabled = sp != null;
        }
        if (label != null)
        {
            label.fontSize = 13;
            if (isCommon)
            {
                if (_goldBtnSprite != null) label.color = affordable ? _goldLabelColor : InsufficientLabelColor;
                label.text = gold.ToString();
            }
            else
            {
                if (_scrollBtnSprite != null) label.color = affordable ? _scrollLabelColor : InsufficientLabelColor;
                label.text = isLegendary ? "稀有卷x1" : "普通卷x1";
            }
            PurchasePriceStyle.Apply(label);   // 2026-11-08：招募价格统一描边（颜色仍走快照原色 / 不足红）
        }
    }

    static void BindSkillTexts(CardView c, MercenaryData offer)
    {
        // 【2026-10-19 主人拍板】卡上按实有技能数展示：有两个显示两个、只有一个显示一个、
        // 全没有显示「无技能」。取代 2026-10-18「主动槽只显示主动」的固定槽位口径（B9 修的
        // 「两槽显示同一技能」由槽2留白天然规避，不会复发）。
        string active = offer.skillId;
        string passive = offer.passiveSkillId;
        bool hasActive = !string.IsNullOrEmpty(active);
        bool hasPassive = !string.IsNullOrEmpty(passive);

        // 槽1 = 第一个实有技能（主动优先）；一个都没有 → 「无技能」
        FillSkillSlot(c.skill1Name, c.skill1Desc, c.skill1Icon,
            hasActive ? active : hasPassive ? passive : null, "无技能");
        // 槽2 = 第二个实有技能；只有一个技能时槽2整槽留白
        FillSkillSlot(c.skill2Name, c.skill2Desc, c.skill2Icon,
            hasActive && hasPassive ? passive : null, "");
    }

    /// <summary>单个技能槽填充：skillId 为空显示 emptyLabel、描述与图标清空（留白，不占位报错）。</summary>
    static void FillSkillSlot(Text name, Text desc, Image icon, string skillId, string emptyLabel)
    {
        bool has = !string.IsNullOrEmpty(skillId);
        if (name != null)
            name.text = has ? MercenaryOfferGenerator.SkillDisplayName(skillId) : emptyLabel;
        if (desc != null)
            desc.text = has && MercSkillTable.TryGet(skillId, out var row) ? row.RecruitDesc : "";
        if (icon != null)
        {
            var sp = has ? MercSkillTable.LoadIcon(skillId) : null;
            icon.sprite = sp;
            icon.enabled = sp != null;
            icon.preserveAspect = true;
        }
    }

    static string RarityLabel(MercRosterDefs.MercRarity r)
    {
        if (r == MercRosterDefs.MercRarity.Legendary) return "传奇";
        if (r == MercRosterDefs.MercRarity.Rare) return "稀有";
        return "普通";
    }

    static void SetButtonGray(Button btn, bool gray)
    {
        if (btn == null) return;
        var img = btn.targetGraphic as Image;
        if (img != null)
            img.color = gray ? new Color(0.4f, 0.4f, 0.4f, 1f) : Color.white;
    }


    static void ApplyHiredVisual(CardView c, bool hired)
    {
        if (c == null || c.root == null) return;
        var cg = c.root.GetComponent<CanvasGroup>();
        if (cg == null) cg = c.root.AddComponent<CanvasGroup>();
        // 【2026-10-25 主人拍板】已拥有卡可重复购买（转碎片），不再压暗灰显，只留角标提示
        cg.alpha = 1f;
        cg.blocksRaycasts = true;
        cg.interactable = true;

        // 【2026-11-08 主人拍板】已拥有卡直接启用预制体摆好的整卡黑罩，不新建节点、不写布局尺寸；
        // 遮罩下的字整个按预制体来（两行「已拥有 / 购买将转化为碎片」），代码不写 text、不碰位置/字号/颜色。
        // 按 Text (Legacy) 反查父节点取黑罩：Card0 黑罩叫 mask、Card1/Card2 叫 mask (1)，
        // 且每张卡还有一个同名的白色立绘区 mask，按节点名猜会绑错，故从黑罩下唯一的文字子节点反查父级。
        // 黑罩在最上层、Image 默认 raycastTarget=1 会吞掉卡片点击，关掉 raycastTarget，
        // 保证已拥有的卡仍能点购买按钮转碎片；取不到节点只 LogError、不兜底、不自建。
        var noteTf = FindDeep(c.root.transform, "Text (Legacy)");
        var note = noteTf != null ? noteTf.GetComponent<Text>() : null;
        if (note == null)
        {
            Debug.LogError("[MercenaryRecruitPopup] 已拥有遮罩的文字节点 Text (Legacy) 缺失（不兜底）");
            return;
        }
        var maskTf = note.transform.parent;
        var maskImg = maskTf.GetComponent<Image>();
        if (maskImg == null)
        {
            Debug.LogError("[MercenaryRecruitPopup] 已拥有遮罩 Image 缺失（不兜底）");
            return;
        }
        maskImg.raycastTarget = false;
        maskTf.gameObject.SetActive(hired);
    }

    /// <summary>补挂「佣兵养成构件」：职业徽记角标 + 本命碎片数量（懒创建，reroll 时只刷新不重建）。</summary>
    static void RefreshGrowBadge(CardView c, MercenaryData offer, MercRosterDefs.MercRarity rarity)
    {
        if (c == null || c.root == null || offer == null) return;
        var cardRoot = c.root.transform;

        // —— 职业徽记角标（右上角）——
        Image badge = cardRoot.Find("MG_Badge")?.GetComponent<Image>();
        string key = !string.IsNullOrEmpty(offer.hireId) ? offer.hireId : offer.mercId;
        if (badge == null)
        {
            // 2026-09-27：末位那个 40f 只是新建节点的初始占位，真实尺寸由
            // CreateBadgeForMerc 按**图片自身尺寸**（职业图 44×50）还原，代码不再压成正方形。
            badge = MercGrowUI.CreateBadgeForMerc(cardRoot, "MG_Badge", key, rarity, 40f);
            if (badge != null)   // 兜空：构件返回 null 或素材缺失都不加空节点、不改排版
            {
                var rt = badge.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 1f);
                rt.anchoredPosition = new Vector2(-6f, -6f);
            }
        }
        else
        {
            MercGrowUI.RefreshBadge(badge, MercRosterDefs.GetJobName(key), rarity);
        }

        // —— 本命碎片数量（角标下方，0 时不显示）——
        Text frag = cardRoot.Find("MG_Fragment")?.GetComponent<Text>();
        if (frag == null)
        {
            frag = CreateTxt(cardRoot, "MG_Fragment", "", 16, TextAnchor.MiddleRight);
            var rt = frag.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-6f, -50f);
            rt.sizeDelta = new Vector2(160f, 24f);
            frag.color = new Color(1f, 0.86f, 0.42f, 1f);
        }
        if (frag != null)
        {
            int fragCount = MercGrowInventory.FragmentCount(offer.hireId);
            if (fragCount <= 0)
                frag.gameObject.SetActive(false);
            else
            {
                frag.gameObject.SetActive(true);
                frag.text = "碎片 x" + fragCount;
            }
        }
    }
}
