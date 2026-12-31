using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 史莱姆农场「跳过抽奖视频」勾选框（2026-12-24 主人拍板）：
/// 抽奖 / 十连按钮下方中间一行「勾选框 + 说明」，历史累计抽满
/// <see cref="TownDrawDefs.SkipVideoUnlockPulls"/> 抽后才出现；勾选后抽奖直接出结果、不再弹全屏视频。
/// <para>累计抽数落 <c>SaveData.townDrawTotalPulls</c>（单抽 +1 / 十连 +10，永不清零），
/// 勾选态落 <c>SaveData.townDrawSkipVideo</c>；两者随存档持久化。</para>
/// </summary>
public partial class SlimeFarmDrawUI
{
    GameObject _skipVideoRow;
    Image _skipVideoBox;
    GameObject _skipVideoCheck;

    /// <summary>在抽奖 / 十连按钮下方中间建「勾选框 + 一行字」（位置避开 FarmCount 与面板底边）。</summary>
    void BuildSkipVideoRow()
    {
        const float rowY = -514f;   // 【2026-12-31】十连钻石价/保底/王提示下移后顺次下移，保持不重叠
        const float rowW = 440f, rowH = 46f;
        const float boxSize = 34f;
        const float boxX = -rowW * 0.5f + 24f + boxSize * 0.5f;   // 行内靠左

        var rowGo = new GameObject("SkipVideoRow", typeof(RectTransform), typeof(Image), typeof(Button));
        rowGo.transform.SetParent(_panel, false);
        _skipVideoRow = rowGo;
        var rrt = (RectTransform)rowGo.transform;
        rrt.anchorMin = rrt.anchorMax = new Vector2(0.5f, 0.5f);
        rrt.pivot = new Vector2(0.5f, 0.5f);
        rrt.sizeDelta = new Vector2(rowW, rowH);
        rrt.anchoredPosition = new Vector2(0f, rowY);
        // 透明命中区：点整行都能切换勾选
        var bg = rowGo.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0f);
        bg.raycastTarget = true;
        var btn = rowGo.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.targetGraphic = bg;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(OnSkipVideoToggled);

        // 勾选框底
        var boxGo = new GameObject("Box", typeof(RectTransform), typeof(Image));
        boxGo.transform.SetParent(rowGo.transform, false);
        var brt = (RectTransform)boxGo.transform;
        brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0.5f);
        brt.pivot = new Vector2(0.5f, 0.5f);
        brt.sizeDelta = new Vector2(boxSize, boxSize);
        brt.anchoredPosition = new Vector2(boxX, 0f);
        _skipVideoBox = boxGo.GetComponent<Image>();
        _skipVideoBox.color = SkipBoxOff;
        _skipVideoBox.raycastTarget = false;

        // 对勾（勾选态显示）
        var check = MakeText(boxGo.transform, "Check", "✓", 24, TextAnchor.MiddleCenter,
            Vector2.zero, new Vector2(boxSize, boxSize));
        check.color = new Color(0.85f, 1f, 0.85f, 1f);
        _skipVideoCheck = check.gameObject;

        // 说明文字（勾选框右侧，左对齐）
        float labelLeft = boxX + boxSize * 0.5f + 10f;
        float labelW = rowW * 0.5f - labelLeft - 6f;
        var label = MakeText(rowGo.transform, "Label", "跳过抽奖视频，直接出结果", 20, TextAnchor.MiddleLeft,
            new Vector2(labelLeft + labelW * 0.5f, 0f), new Vector2(labelW, rowH));
        label.color = new Color(1f, 0.94f, 0.72f, 1f);
        label.raycastTarget = false;

        _skipVideoRow.SetActive(false);   // 未解锁前隐藏，Open / 各流程收尾由 RefreshSkipVideo 刷新
    }

    static readonly Color SkipBoxOff = new Color(0.16f, 0.13f, 0.20f, 0.95f);
    static readonly Color SkipBoxOn = new Color(0.26f, 0.56f, 0.28f, 0.95f);

    /// <summary>按累计抽数与存档勾选态刷新显隐 / 对勾（幂等，各流程收尾统一调）。</summary>
    void RefreshSkipVideo()
    {
        var data = SaveSystem.Instance?.Data;
        bool unlocked = data != null && data.townDrawTotalPulls >= TownDrawDefs.SkipVideoUnlockPulls;
        if (_skipVideoRow != null) _skipVideoRow.SetActive(unlocked);
        bool on = unlocked && data != null && data.townDrawSkipVideo;
        if (_skipVideoCheck != null) _skipVideoCheck.SetActive(on);
        if (_skipVideoBox != null) _skipVideoBox.color = on ? SkipBoxOn : SkipBoxOff;
    }

    void OnSkipVideoToggled()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null || data.townDrawTotalPulls < TownDrawDefs.SkipVideoUnlockPulls) return;
        data.townDrawSkipVideo = !data.townDrawSkipVideo;
        SaveSystem.Instance?.Save();
        RefreshSkipVideo();
    }

    /// <summary>是否已解锁且勾选「跳过视频、直接出结果」。</summary>
    bool ShouldSkipDrawVideo()
    {
        var data = SaveSystem.Instance?.Data;
        return data != null
            && data.townDrawTotalPulls >= TownDrawDefs.SkipVideoUnlockPulls
            && data.townDrawSkipVideo;
    }
}
