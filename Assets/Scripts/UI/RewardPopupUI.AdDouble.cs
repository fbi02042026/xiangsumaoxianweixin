using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// RewardPopupUI 结算双倍广告按钮（2026-12-29 从 RewardPopupUI.cs 纯位移拆出，内容原样未改）。
/// 运行时克隆「确定」按钮摆在正上方，点击走 onAdDouble 回调。
/// </summary>
public partial class RewardPopupUI
{
    // ============================================================
    // 【2026-10-31 结算双倍】广告按钮（运行时克隆「确定」，不改预制体）
    // ============================================================

    RectTransform _adBtnRt;
    Button _adBtn;
    Text _adBtnText;
    Action<Action<bool>> _onAdDouble;
    /// <summary>【2026-11-02】关窗回调（弹完本窗要接着弹下一个窗时用；Hide 里只触发一次）。</summary>
    Action _onClosed;
    bool _adPending;
    /// <summary>本次是否要广告加倍按钮（Layout 先读它决定让位高度）。</summary>
    bool _adButtonWanted;
    /// <summary>广告按钮与「确定」的间距（像素）。</summary>
    const float AdButtonGap = 12f;

    /// <summary>按需显示/隐藏广告加倍按钮。onAdDouble 为空 → 按钮隐藏（其他调用方零影响）。</summary>
    void SetupAdDoubleButton(Action<Action<bool>> onAdDouble)
    {
        _onAdDouble = onAdDouble;
        _adPending = false;

        if (onAdDouble == null)
        {
            if (_adBtnRt != null) _adBtnRt.gameObject.SetActive(false);
            return;
        }

        if (_adBtnRt == null) BuildAdDoubleButton();
        if (_adBtnRt == null) return;   // 确定钮缺失（兜底面板异常）→ 不显示，绝不空引用

        _adBtnRt.gameObject.SetActive(true);
        _adBtnRt.SetAsLastSibling();
        RepositionAdDoubleButton();
        if (_adBtnText != null) _adBtnText.text = "看广告 · 金币×2";
        if (_adBtn != null)
        {
            _adBtn.interactable = true;
            _adBtn.onClick.RemoveAllListeners();
            _adBtn.onClick.AddListener(OnAdDoubleClicked);
        }
    }

    /// <summary>广告加倍按钮跟着「确定」走：每次 Show / 每次逐个出现重排几何后都调一次。</summary>
    void RepositionAdDoubleButton()
    {
        if (_adBtnRt == null || !_adBtnRt.gameObject.activeSelf || _confirmRt == null) return;
        float h = _confirmRt.rect.height > 0f ? _confirmRt.rect.height : 60f;
        _adBtnRt.anchoredPosition = _confirmRt.anchoredPosition + new Vector2(0f, h + AdButtonGap);
    }

    /// <summary>克隆预制体里的「确定」按钮，摆在它正上方一格（间距 = 按钮高 + 10）。</summary>
    void BuildAdDoubleButton()
    {
        if (_confirmRt == null) return;
        var parent = _confirmRt.parent;
        if (parent == null) return;

        var go = Instantiate(_confirmRt.gameObject, parent);
        go.name = "AdDoubleBtn";
        _adBtnRt = go.GetComponent<RectTransform>();
        // 落位：Layout 已把「确定」下移了 (按钮高+间距)，广告钮补回原位 → 正好在确定正上方一格
        float h = _confirmRt.rect.height > 0f ? _confirmRt.rect.height : 60f;
        _adBtnRt.anchoredPosition = _confirmRt.anchoredPosition + new Vector2(0f, h + AdButtonGap);

        _adBtn = go.GetComponent<Button>();
        if (_adBtn == null) _adBtn = go.AddComponent<Button>();
        _adBtn.transition = Selectable.Transition.None;
        var own = go.GetComponent<Graphic>();
        if (own != null) own.raycastTarget = true;
        SetRaycastOff(go.transform, false);

        _adBtnText = null;
        var texts = go.GetComponentsInChildren<Text>(true);
        if (texts != null && texts.Length > 0) _adBtnText = texts[0];
        if (_adBtnText != null)
        {
            _adBtnText.text = "看广告 · 金币×2";
            _adBtnText.raycastTarget = false;
        }
        else
        {
            // 不兜底：克隆源没有文字层说明预制体被改过，报出来让人看见
            Debug.LogError("[RewardPopup] 克隆的确定按钮没有 Text 子节点，广告加倍按钮无文字");
        }
    }

    void OnAdDoubleClicked()
    {
        if (_adPending || _onAdDouble == null) return;
        _adPending = true;
        if (_adBtn != null) _adBtn.interactable = false;
        if (_adBtnText != null) _adBtnText.text = "广告加载中…";

        var req = _onAdDouble;
        req(success =>
        {
            _adPending = false;
            if (success)
            {
                // 已发奖 → 按钮收起（同一笔奖励不给看第二次）
                if (_adBtnRt != null) _adBtnRt.gameObject.SetActive(false);
                return;
            }
            // 失败 / 放弃观看 → 恢复可点，让玩家重试
            if (_adBtnText != null) _adBtnText.text = "看广告 · 金币×2";
            if (_adBtn != null) _adBtn.interactable = true;
        });
    }
}
