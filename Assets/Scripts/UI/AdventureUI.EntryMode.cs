using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 【2026-12-09 冒险界面就地起局】老冒险页的「按入口进入」薄入口。
/// 单一职责：让新页的「无限裂隙/每日副本」按钮能直接打开老冒险页的对应模式，
/// 并按主人要求隐藏左侧模式标签（新页不切模式）、在左上角建一个返回按钮回新页。
///
/// 不侵入 AdventureUI 主文件：本 partial 只新增公开方法与一个按需创建的返回按钮，
/// 不改动 Build/Refresh/ShowPage 的任何既有逻辑。
/// </summary>
public partial class AdventureUI
{
    const string EntryBackBtnName = "__EntryBackBtn";

    bool _entryModeActive;
    Action _entryBackAction;

    // 入口态右列居中的「正常布局」快照（由 AdventureUI.Fit.cs 首次居中前记录，退出时原样写回）。
    RectTransform _entryRightRt;
    Vector2 _entryRightAnchorMin;
    Vector2 _entryRightAnchorMax;
    Vector2 _entryRightOffsetMin;
    Vector2 _entryRightOffsetMax;
    bool _entryRightCentered;

    /// <summary>
    /// 以「指定模式」打开老冒险页：隐藏左标签、按入口定位模式、左上角放返回按钮。
    /// mode：1=每日副本，2=无限裂隙（与 ModeNames 同索引）。
    /// 调用方（TownHubController）负责先 ShowPage，再调本方法。
    /// </summary>
    public void ShowForEntry(int mode, Action onBack)
    {
        if (!_preloaded) PreloadOnce();
        gameObject.SetActive(true);

        _entryModeActive = true;
        _entryBackAction = onBack;

        // 按入口定位模式：复用既有 OnSelectMode（含解锁/弹层/RightContent 刷新），
        // 它内部会 RefreshAll + PlayRightModePopIn，是本页唯一的模式切换真源。
        OnSelectMode(Mathf.Clamp(mode, 0, modeButtons.Length - 1));

        // 隐藏左侧模式标签：新页入口已分好模式，老页不再需要切模式。
        // 放在 OnSelectMode 之后，避免动画/刷新把标签重新点亮。
        var sidebar = transform.Find("LeftSidebar");
        if (sidebar != null) sidebar.gameObject.SetActive(false);

        // 左标签收掉后右列不再需要给它留空：重跑一次适配（Fit 的 finally 会按入口态把右列水平居中）。
        // 让 Fit 先算正常布局再居中，居中值不进 base，退出时能原样退回。
        ApplyAdventureFit();

        EnsureEntryBackButton();
    }

    /// <summary>退出「按入口进入」态：恢复左标签、隐藏返回按钮。供 HidePage 前的 hub 调用。</summary>
    public void ExitEntryMode()
    {
        if (!_entryModeActive) return;
        _entryModeActive = false;
        _entryBackAction = null;

        // 右列退回入口前的正常布局（Fit 每次重算后的快照，不碰 base/不污染标准屏还原）。
        if (_entryRightCentered && _entryRightRt != null)
        {
            _entryRightRt.anchorMin = _entryRightAnchorMin;
            _entryRightRt.anchorMax = _entryRightAnchorMax;
            _entryRightRt.offsetMin = _entryRightOffsetMin;
            _entryRightRt.offsetMax = _entryRightOffsetMax;
            _entryRightCentered = false;
            _entryRightRt = null;
        }

        var sidebar = transform.Find("LeftSidebar");
        if (sidebar != null) sidebar.gameObject.SetActive(true);

        var back = transform.Find(EntryBackBtnName);
        if (back != null) back.gameObject.SetActive(false);
    }

    void EnsureEntryBackButton()
    {
        var back = transform.Find(EntryBackBtnName);
        if (back == null)
            back = BuildEntryBackButton();

        back.gameObject.SetActive(true);
        back.SetAsLastSibling();

        var btn = back.GetComponent<Button>();
        if (btn != null)
        {
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(OnEntryBackClicked);
        }
    }

    Transform BuildEntryBackButton()
    {
        var go = new GameObject(EntryBackBtnName, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(transform, false);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.sizeDelta = new Vector2(120f, 64f);
        rt.anchoredPosition = new Vector2(16f, -16f);
        rt.SetAsLastSibling();

        var bg = go.GetComponent<Image>();
        bg.color = new Color(0.10f, 0.07f, 0.03f, 0.85f);

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
        textGo.transform.SetParent(go.transform, false);
        var trt = textGo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        var txt = textGo.GetComponent<Text>();
        txt.text = "‹ 返回";
        txt.font = GameFonts.GetChinese();
        txt.fontSize = 30;
        txt.color = Color.white;
        txt.alignment = TextAnchor.MiddleCenter;

        return go.transform;
    }

    void OnEntryBackClicked()
    {
        var action = _entryBackAction;
        ExitEntryMode();
        action?.Invoke();
    }
}
