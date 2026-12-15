using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 交互：确认/复活/购买/替换/升星按钮，弹窗开关与模式退出，招募模式的入口与按钮。
/// 【2026-10-23 主人拍板】原 MercObtainPopupUI.cs 已 929 行（项目约定 >600 行必须拆），
/// 按职责切成 4 个 partial，本文件是其中之一。代码为原样搬运，逻辑未改。
/// </summary>
public partial class MercObtainPopupUI : MonoBehaviour
{
    void OnKeepClicked()
    {
        if (_recruitMode) { OnBuyClicked(); return; }
        if (_fallenMode) { OnReviveClicked(); return; }
        Close();
    }

    /// <summary>阵亡复活模式点「复活」：回调扣护符 + 原地复活；成功才关弹窗，失败留在弹窗（Toast 已提示）。</summary>
    void OnReviveClicked()
    {
        var revive = _tryRevive;
        if (revive == null) { Close(); return; }
        if (revive())
        {
            _tryRevive = null;
            Close();
        }
    }

    /// <summary>招募模式点「购买」：回调招募界面扣款入队；成功才关弹窗，失败留在弹窗（Toast 已提示）。</summary>
    void OnBuyClicked()
    {
        var buy = _tryBuy;
        if (buy == null) { Close(); return; }
        if (buy())
        {
            _tryBuy = null;
            Close();
        }
    }

    // ============================================================
    // 右下「替换」按钮（2026-10-18 主人拍板）
    // ============================================================

    /// <summary>点「替换」：招募/阵亡复活模式下该钮是「取消」= 直接关；其余模式先关弹窗再回调
    /// （回调里 MercDrawPoolUI 会入队/进点选态并刷新列表）。</summary>
    void OnReplaceClicked()
    {
        if (_recruitMode || _fallenMode) { Close(); return; }
        var cb = _onReplace;
        _onReplace = null;
        Close();
        cb?.Invoke();
    }

    /// <summary>
    /// 显隐「替换」按钮（抽中路径/战斗头像入口/未获得详情一律隐藏）。
    /// 【2026-10-18 主人拍板】只留确认按钮时把它居中（预制体现摆 x=-122 是并排态、给右侧替换钮让位），
    /// 显示替换钮时还原原位；只调 x，y 不动。每次开关弹窗都经这里重设，不累积偏移。
    /// </summary>
    void ApplyReplaceButton(bool on)
    {
        if (_replaceBtn != null) _replaceBtn.gameObject.SetActive(on);
        if (_keepRt != null)
        {
            var pos = _keepBasePos;
            pos.x = on ? _keepBasePos.x : 0f;
            _keepRt.anchoredPosition = pos;
        }
    }

    /// <summary>
    /// 【2026-11-24 主人拍板】「替换」钮文案：传 null/空 = 还原预制体原文案。
    /// 战斗头像详情复用这枚按钮显示「离开」，不新增节点、不动排版。
    /// </summary>
    void SetReplaceLabel(string text)
    {
        if (_replaceLabel == null) return;
        _replaceLabel.text = string.IsNullOrEmpty(text) ? _replaceLabelText0 : text;
    }

    /// <summary>
    /// 【2026-10-22 主人拍板】点「进阶」：开 MercAscendUI.Show(当前佣兵 hireId)。
    /// 只在已拥有时可见（Fill 里刷），理论点不到空 hireId，兜底 LogError 防静默。
    /// </summary>
    void OnAscendClicked()
    {
        if (string.IsNullOrEmpty(_curHireId))
        {
            Debug.LogError("[MercObtainPopup] 进阶钮点击但当前佣兵 hireId 为空（Fill 未正常填充？）");
            return;
        }
        // 【2026-10-31】功能未开放（钮本该已隐藏）—— 再拦一道，不静默
        if (!FeatureUnlock.MercAscendOpen(SaveSystem.Instance?.Data))
        {
            UIManager.Instance?.ShowToast(FeatureUnlock.MercAscendLockHint());
            return;
        }
        MercAscendUI.Show(_curHireId);
    }

    /// <summary>
    /// 【2026-10-22 主人拍板】「进阶」钮显隐：仅该佣兵已拥有（SaveData.IsMercUnlocked）才显示；
    /// 未拥有的预览态（酒馆招募候选卡）隐藏 —— 与主人「未拥有的佣兵不显示」口径一致。
    /// Fill 每次填充佣兵数据时调用（四个入口都经 Fill）。
    /// <para>【2026-10-24 主人拍板】可升星 = 能真正升（未满星且碎片/徽记/资金够，唯一出口
    /// MercStarSystem.CanStarUp，内部自含已拥有校验）：进阶节点挂发光材质球 + 缓慢缩放呼吸动效；
    /// 不可升星两者全无（材质摘掉、动效停、缩放还原 authored）。</para>
    /// </summary>
    void ApplyAscendButton()
    {
        if (_ascendBtn == null) return;
        var data = SaveSystem.Instance?.Data;
        bool owned = data != null && data.IsMercUnlocked(_curHireId);
        // 【2026-10-31 主人拍板】佣兵功能分先后开：进阶/升星门槛 = 通第 2 章
        // （FeatureUnlock.MercAscendOpen 唯一出口，与列表卡「升阶」钮同源）。
        bool ascendOpen = FeatureUnlock.MercAscendOpen(data);
        _ascendBtn.gameObject.SetActive(owned && ascendOpen);
        bool canStar = owned && ascendOpen && MercStarSystem.CanStarUp(_curHireId, out _);
        ApplyAscendGlow(canStar);
        ApplyGuideNode(canStar);   // 【2026-10-25 主人需求】可升星时显示进阶指引并上下浮动
    }

    /// <summary>
    /// 【2026-10-25 主人需求】进阶「指引」节点显隐 + 缓慢上下浮动：
    /// 可升星（同 ApplyAscendGlow 的 canStar 条件）打开弹窗时显示并浮动；不可升星 / 关窗时
    /// 隐藏、停浮动、位置还原 authored。浮动只加 localPosition.y 偏移（unscaled 时间，
    /// 与缩放脉冲同口径），不碰锚点/尺寸（铁律 20 口径同 TownEntranceMotion：动效临时偏移+还原）。
    /// </summary>
    void ApplyGuideNode(bool on)
    {
        if (_guideNode == null || _guideRt == null) return;
        if (on)
        {
            _guideNode.SetActive(true);
            if (_guideBobCo == null) _guideBobCo = StartCoroutine(CoGuideBob());
        }
        else
        {
            if (_guideBobCo != null) { StopCoroutine(_guideBobCo); _guideBobCo = null; }
            _guideRt.localPosition = _guideBasePos;
            _guideNode.SetActive(false);
        }
    }

    /// <summary>缓慢上下浮动：authored 位置 + y 正弦（0 → +9 → 0）往复，unscaled 时间。</summary>
    IEnumerator CoGuideBob()
    {
        while (true)
        {
            float t = (Time.unscaledTime % GuideBobPeriod) / GuideBobPeriod;
            float k = GuideBobAmplitude * (0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 2f));
            _guideRt.localPosition = _guideBasePos + new Vector3(0f, k, 0f);
            yield return null;
        }
    }

    /// <summary>
    /// 进阶节点材质球 + 呼吸动效开关（2026-10-24 主人拍板）。
    /// 材质球 = Resources/Materials/btn18进阶（与底牌 btn09/btn10 同族、同加载方式；
    /// 预制体 authored 的材质引用已断链，靠不住）；动效只动进阶节点自身 localScale
    /// （在 authored 值基础上呼吸，不碰 sizeDelta/anchoredPosition，铁律 32），
    /// unscaled 时间防 timescale=0 卡死（弹窗动画既有口径）。
    /// </summary>
    void ApplyAscendGlow(bool on)
    {
        if (_ascendImg == null || _ascendBtn == null) return;
        if (!(_ascendBtn.transform is RectTransform rt)) return;
        if (on)
        {
            if (_ascendGlowMat == null)
            {
                _ascendGlowMat = Resources.Load<Material>(AscendGlowMatPath);
                if (_ascendGlowMat == null)
                    Debug.LogError("[MercObtainPopup] 进阶流光材质缺失：Resources/" + AscendGlowMatPath + "（不兜底）");
            }
            if (_ascendGlowMat != null) _ascendImg.material = _ascendGlowMat;
            if (_ascendPulseCo == null) _ascendPulseCo = StartCoroutine(CoAscendPulse(rt));
        }
        else
        {
            _ascendImg.material = null;
            if (_ascendPulseCo != null) { StopCoroutine(_ascendPulseCo); _ascendPulseCo = null; }
            rt.localScale = _ascendBaseScale;
        }
    }

    /// <summary>缓慢呼吸：authored 缩放 ×（1.0 → 1.06 → 1.0）正弦往复，unscaled 时间。</summary>
    IEnumerator CoAscendPulse(RectTransform rt)
    {
        while (true)
        {
            float t = (Time.unscaledTime % AscendPulsePeriod) / AscendPulsePeriod;
            float k = 1f + AscendPulseAmplitude * (0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 2f));
            rt.localScale = _ascendBaseScale * k;
            yield return null;
        }
    }

    /// <summary>
    /// 【2026-10-18 主人拍板】获得类弹窗互斥：本弹窗开着时若技能弹窗要开，先把它关掉，别叠在一起。
    /// 两个获得弹窗同层 925、互不感知，玩家点佣兵头像看着详情时又抽中技能就会叠 —— 统一「后来的关先前的」。
    /// Close() 只发一次 onClosed（本入口 _onClosed 本就为 null）；本弹窗已无自动关协程，无残留。
    /// </summary>
    public static void CloseIfOpen()
    {
        if (_instance != null && _instance._root != null && _instance._root.activeSelf)
            _instance.Close();
    }

    /// <summary>【2026-11-10】升阶弹窗关窗后重评「可进阶」：按 MercStarSystem.CanStarUp 唯一真源
    /// 刷新进阶钮 / 发光材质 / 指引气泡。弹窗没开着就直接返回（不改存档、不兜底建节点）。</summary>
    public static void RefreshAscendIfOpen()
    {
        if (_instance == null || _instance._root == null || !_instance._root.activeSelf) return;
        _instance.ApplyAscendButton();
    }

    // ============================================================
    // 开关 / 关闭出口
    // ============================================================

    void OpenRoot()
    {
        if (_root == null) return;
        _root.SetActive(true);
        transform.SetAsLastSibling();
        GameFonts.ApplyToHierarchy(transform);
        var c = GetComponent<Canvas>();
        if (c != null) UICanvasSetup.RefreshPopup(c, SortOrder);
    }


    /// <summary>唯一关闭出口：点确认/购买/取消 / 点暗带 / 流程 CloseIfOpen 都走这；回调只发一次。</summary>
    void Close()
    {
        if (_recruitMode) ExitRecruitMode();   // 还原按钮/标题文案（确认/替换/获得佣兵），下次普通入口不串味
        if (_fallenMode) ExitFallenMode();     // 同上：还原「复活/取消」双钮，下次普通入口不串味
        ApplyAscendGlow(false);                // 【2026-10-24】关窗摘发光材质、停呼吸动效、缩放还原（下次 Fill 重评）
        ApplyGuideNode(false);                 // 【2026-10-25】关窗藏指引、停浮动、位置还原（下次 Fill 重评）
        SetReplaceLabel(null);                 // 【2026-11-24】「离开」文案还原，下次开窗不串味
        if (_root != null) _root.SetActive(false);
        MercSwapHint.DismissReplaceIfVisible();   // 【2026-11-16】关窗即收第④条气泡，别让它浮在队列界面上
        var cb = _onClosed;
        _onClosed = null;
        cb?.Invoke();
    }

    /// <summary>退出招募购买模式：清回调 + 还原预制体原文案与按钮布局。</summary>
    void ExitRecruitMode()
    {
        _recruitMode = false;
        _tryBuy = null;
        ApplyRecruitButtons(false, null);
        _buyIcon?.gameObject.SetActive(false);   // 【2026-11-08】购买钮图标只在招募购买模式显示，退出即隐藏
        // 【2026-10-31】招募模式可能把购买钮标红（买不起），还原快照原色防串味（与 ExitFallenMode 同口径）
        if (_keepLabel != null) _keepLabel.color = _keepLabelColor0;
    }

    /// <summary>退出阵亡复活模式：清回调 + 还原预制体原文案与按钮布局（与招募模式同一套还原）。</summary>
    void ExitFallenMode()
    {
        _fallenMode = false;
        _tryRevive = null;
        ApplyRecruitButtons(false, null);
        _buyIcon?.gameObject.SetActive(false);   // 【2026-11-08】同上：复活/普通详情入口也先隐藏，防串味
        // 提示行收掉 + 复活钮颜色还原，普通详情/招募入口不残留
        if (_reviveCharmHint != null) _reviveCharmHint.SetActive(false);
        if (_keepLabel != null) _keepLabel.color = _keepLabelColor0;
    }

    // ============================================================
    // 阵亡复活模式 · 提示行（2026-10-21 上线；【2026-11-13 主人拍板「没有重生护符这个道具了」】整体下线）
    // 节点名常量保留只为兼容旧预制体查找（EnsureReviveCharmHint 已空实现，不再建节点/读图标）。
    // ============================================================
    const string ReviveCharmHintNode = "ReviveCharmHint";


    /// <summary>
    /// 【2026-12-15】free=true = 第 8 关赠送的免费三选一：确认钮写「免费」、不挂货币图标、不标买不起红。
    /// 默认 false，普通酒馆招募零变化。
    /// </summary>
    public static void ShowForRecruit(MercenaryData offer, System.Func<bool> tryBuy, bool free = false)
    {
        var ui = Ensure();
        if (ui == null || offer == null) return;
        ui.ExitFallenMode();            // 防串味：先退阵亡复活模式（「复活/取消」双钮别串进招募购买）
        var card = new DraftCard
        {
            Kind = DraftCardKind.MercRecruit,
            Id = offer.mercId,
            HireId = offer.hireId,
            MercLevel = Mathf.Max(1, offer.level),
            // 【2026-10-24 主人拍板】星级显示统一由 Fill 按 MercStarSystem.OutStarOf 取（0 星默认），
            // 这里的 Star 不再参与显示；沿用 offer.star 只是把卡数据填完整。
            Star = Mathf.Clamp(offer.star < 1 ? 1 : offer.star, 1, MaxStarNodes)
        };
        if (!ui.Fill(card)) { ui.Close(); return; }
        ui._recruitMode = true;
        ui._tryBuy = tryBuy;
        ui._onReplace = null;
        ui.ApplyRecruitFill(offer, free);
        // 【2026-10-18 主人拍板】获得类弹窗互斥：本弹窗要开了，先关掉开着的技能弹窗
        SkillObtainPopupUI.CloseIfOpen();
        ui.OpenRoot();
    }

    /// <summary>招募模式内容覆盖：标题/名字用招募卡口径（displayName），技能用 offer 的（主动优先、无主动上被动）。</summary>
    void ApplyRecruitFill(MercenaryData offer, bool free = false)
    {
        // 名字兜底链与 Fill 同口径：HireId 查不到走 AssetId（Fill 已保证两者必有一个能查到）
        if (!MercRosterDefs.TryGetByHireId(offer.hireId, out var def))
            MercRosterDefs.TryGetByAssetId(offer.mercId, out def);
        string shown = !string.IsNullOrEmpty(offer.displayName) ? offer.displayName
            : (!string.IsNullOrEmpty(def.Name) ? def.Name : offer.mercId);
        SetText(_nameText, "Panel/zuo/namebg/Name", shown);
        // 【2026-10-19 主人拍板】招募模式名字颜色同 Fill：随 def.Rarity（与名字底牌/卡框同源）
        // Def 是结构体不做 null 比较（上面 def.Name 已直接解引用，口径一致）
        if (_nameText != null) _nameText.color = RarityPalette.Get(def.Rarity);

        string skillId = !string.IsNullOrEmpty(offer.skillId) ? offer.skillId : offer.passiveSkillId;
        FillSkill(skillId);

        ApplyRecruitButtons(true, free ? "免费" : BuildBuyLabel(offer));
        if (free)
        {
            if (_buyIcon != null) _buyIcon.gameObject.SetActive(false);
            if (_keepLabel != null) _keepLabel.color = _keepLabelColor0;
        }
        else
        {
            ApplyBuyIcon(offer);   // 【2026-11-08】购买钮货币图标：只在招募购买模式显示（ApplyRecruitButtons 不管显隐）
            // 【2026-10-31 主人需求】买不起 → 购买钮文字变红（判定与招募卡同一出口
            // MercHireSession.CanAffordOffer，红色同一常量 MercHireSession.InsufficientPriceColor）
            if (_keepLabel != null)
                _keepLabel.color = MercHireSession.CanAffordOffer(offer)
                    ? _keepLabelColor0
                    : MercHireSession.InsufficientPriceColor;
        }
        if (_keepLabel != null)
            PurchasePriceStyle.Apply(_keepLabel);   // 2026-11-08：购买数字统一描边（颜色仍走预制体原色 / 不足红）
    }

    /// <summary>购买钮文案（【2026-10-19 主人拍板】货币跟稀有度走）：
    /// 普通佣兵=「600」（前面已有金币图标）；稀有佣兵=「普通卷x1」；传奇佣兵=「稀有卷x1」。
    /// 【2026-10-25 主人拍板】已拥有的候选也可购买（重复转本命碎片），同样显示真实价格。</summary>
    string BuildBuyLabel(MercenaryData offer)
    {
        var rarity = MercHireSession.OfferRarity(offer);
        if (rarity == MercRosterDefs.MercRarity.Common)
            return MercHireSession.GoldCost(offer).ToString();
        return rarity == MercRosterDefs.MercRarity.Legendary ? "稀有卷x1" : "普通卷x1";
    }

    /// <summary>
    /// 招募购买模式：给购买钮挂货币图标（2026-11-08 主人需求「购买按钮上放上卷轴的图标」）。
    /// 稀有度唯一出口 MercHireSession.OfferRarity；三档图源全走 Resources / CommonIconSprites，
    /// 取不到只 LogError + 隐藏，不兜底换别的图。不碰按钮 Label 文案、不碰颜色。
    /// </summary>
    void ApplyBuyIcon(MercenaryData offer)
    {
        if (offer == null || _buyIcon == null)
        {
            Debug.LogError("[MercObtainPopup] 购买钮图标不显示：offer=" + (offer == null ? "null" : "ok") +
                           "、icon 节点=" + (_buyIcon == null ? "缺失（EnsureBuyIcon 未补建/绑定）" : "ok"));
            _buyIcon?.gameObject.SetActive(false);
            return;
        }

        Sprite sp;
        var rarity = MercHireSession.OfferRarity(offer);
        if (rarity == MercRosterDefs.MercRarity.Common)
            sp = CommonIconSprites.Load("icon_gold");
        else if (rarity == MercRosterDefs.MercRarity.Legendary)
            sp = Resources.Load<Sprite>(LegendaryScrollIconPath);
        else
            sp = Resources.Load<Sprite>(CommonScrollIconPath);

        if (sp == null)
        {
            Debug.LogError("[MercObtainPopup] 购买钮图标取图失败（rarity=" + rarity + "），按约定隐藏不兜底");
            _buyIcon.gameObject.SetActive(false);
            return;
        }

        _buyIcon.sprite = sp;
        _buyIcon.enabled = true;
        _buyIcon.gameObject.SetActive(true);
    }

    /// <summary>招募模式按钮/标题文案切换：on=true 双钮并排（购买/取消）+ 标题「佣兵信息」；
    /// on=false 还原预制体原文案（确认/替换/获得佣兵），布局复用 ApplyReplaceButton。</summary>
    void ApplyRecruitButtons(bool on, string buyLabel)
    {
        if (_keepLabel != null) _keepLabel.text = on ? (buyLabel ?? "购买") : _keepLabelText0;
        if (_replaceLabel != null) _replaceLabel.text = on ? "取消" : _replaceLabelText0;
        if (_titleText != null) _titleText.text = on ? "佣兵信息" : _titleText0;
        ApplyReplaceButton(on);
    }

    // ============================================================
    // 小工具：字段为 null 说明 Bind 没绑到，补一条 LogError 指明缺哪个节点
    // ============================================================

}
