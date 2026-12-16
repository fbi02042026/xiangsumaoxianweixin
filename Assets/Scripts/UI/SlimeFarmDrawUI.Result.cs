using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 史莱姆农场界面 · 「抽奖完成」金色庆典横幅层（partial，2026-12-16 17:26 三次改版 · 主人最新口径）。
/// <para>口径：单抽 / 十连全部史莱姆压扁后，**先弹这张金色庆典横幅**（<see cref="TownDrawDefs.ArtCompleteBanner"/>），
/// 约 0.9s 自动收起（玩家点任意处可立刻跳过），收起后**再弹获得弹窗**（RewardPopupUI 展示本场 1 / 10 份奖励）。
/// 文案不再写「抽奖完成」字样，改用主人提供的金色庆典图（图内自带文案），不造图、不额外写字。</para>
/// <para>层顺序：横幅层在 BuildTree 里最后创建 → 天然盖在农场 / 史莱姆之上；获得弹窗是 DDOL 顶层，天然在横幅之上。</para>
/// </summary>
public partial class SlimeFarmDrawUI
{
    GameObject _bannerPanel;
    RectTransform _bannerArtRt;
    CanvasGroup _bannerCg;
    Coroutine _bannerCo;
    bool _bannerSkipped;

    // 横幅布局（设计分辨率 720×1280，中心原点）：原图 768×512（3:2），等比缩到宽 620
    const float BannerW = 620f;
    const float BannerH = BannerW * 512f / 768f;
    /// <summary>横幅自动收起时间（秒，不受 timeScale 影响）；期间点击任意处可立刻跳过。</summary>
    const float BannerAutoClose = 0.9f;
    /// <summary>横幅出场动画时长（淡入 + 轻微放大）。</summary>
    const float BannerPopTime = 0.18f;

    void BuildCompleteBanner()
    {
        var panelGo = new GameObject("CompleteBanner", typeof(RectTransform), typeof(Image), typeof(Button), typeof(CanvasGroup));
        panelGo.transform.SetParent(_root.transform, false);
        Stretch(panelGo.GetComponent<RectTransform>());
        _bannerPanel = panelGo;

        // 全屏半透暗底：模态挡点击；点任意处 = 跳过横幅立刻出获得弹窗
        var mask = panelGo.GetComponent<Image>();
        mask.color = new Color(0f, 0f, 0f, 0.55f);
        mask.raycastTarget = true;
        var btn = panelGo.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.targetGraphic = mask;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(OnBannerClicked);

        _bannerCg = panelGo.GetComponent<CanvasGroup>();
        _bannerCg.alpha = 0f;
        _bannerCg.blocksRaycasts = true;

        // 金色庆典横幅图（缺图只报错不造图）
        var artGo = new GameObject("BannerArt", typeof(RectTransform), typeof(Image));
        artGo.transform.SetParent(panelGo.transform, false);
        _bannerArtRt = artGo.GetComponent<RectTransform>();
        _bannerArtRt.anchorMin = _bannerArtRt.anchorMax = new Vector2(0.5f, 0.5f);
        _bannerArtRt.pivot = new Vector2(0.5f, 0.5f);
        _bannerArtRt.sizeDelta = new Vector2(BannerW, BannerH);
        _bannerArtRt.anchoredPosition = Vector2.zero;
        var artImg = artGo.GetComponent<Image>();
        var sp = Resources.Load<Sprite>(TownDrawDefs.ArtCompleteBanner);
        if (sp == null)
            Debug.LogError("[SlimeFarmDrawUI] 抽奖完成横幅缺失：Resources/" + TownDrawDefs.ArtCompleteBanner + "（不造图）");
        else
            artImg.sprite = sp;
        artImg.preserveAspect = true;
        artImg.raycastTarget = false;

        panelGo.SetActive(false);
    }

    void ShowCompleteBanner()
    {
        if (_bannerPanel == null) return;
        _bannerSkipped = false;
        _bannerPanel.SetActive(true);
        _bannerPanel.transform.SetAsLastSibling();
        if (_bannerCo != null) StopCoroutine(_bannerCo);
        _bannerCo = StartCoroutine(CoBannerPop());
    }

    void HideCompleteBanner()
    {
        if (_bannerCo != null) { StopCoroutine(_bannerCo); _bannerCo = null; }
        if (_bannerPanel != null) _bannerPanel.SetActive(false);
        if (_bannerCg != null) _bannerCg.alpha = 0f;
        if (_bannerArtRt != null) _bannerArtRt.localScale = Vector3.one;
    }

    /// <summary>点横幅任意处：立刻跳过等待（CoResolveAndPopup 轮询到后收起横幅、出获得弹窗）。</summary>
    void OnBannerClicked()
    {
        if (_bannerPanel != null && _bannerPanel.activeSelf) _bannerSkipped = true;
    }

    /// <summary>横幅出场：0.18s 内淡入 + 从 0.84 弹性放大到 1（用 unscaledDeltaTime，不受暂停影响）。</summary>
    IEnumerator CoBannerPop()
    {
        float t = 0f;
        while (t < BannerPopTime)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / BannerPopTime);
            // ease-out cubic
            float e = 1f - (1f - k) * (1f - k) * (1f - k);
            if (_bannerCg != null) _bannerCg.alpha = Mathf.Clamp01(k * 1.6f);
            if (_bannerArtRt != null) _bannerArtRt.localScale = Vector3.one * Mathf.Lerp(0.84f, 1f, e);
            yield return null;
        }
        if (_bannerCg != null) _bannerCg.alpha = 1f;
        if (_bannerArtRt != null) _bannerArtRt.localScale = Vector3.one;
        _bannerCo = null;
    }
}
