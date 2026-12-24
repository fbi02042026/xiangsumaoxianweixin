using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 全项目 UI Canvas 统一规范：
/// Screen Space - Camera、720×1280 竖版、Match Height。
/// Town / Battle 及以后所有界面都走这里，避免各处手写不一致。
/// </summary>
public static class UICanvasSetup
{
    static bool _sceneHooked;

    /// <summary>
    /// 将 Canvas 套用统一规范并绑定摄像机。
    /// </summary>
    public static void Apply(Canvas canvas, Camera cam = null)
    {
        if (canvas == null) return;
        EnsureSceneHook();

        if (cam == null) cam = ResolveUiCamera();

        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = cam;
        canvas.planeDistance = GameConfig.UI_PLANE_DISTANCE;

        EnsureRootStretch(canvas.transform as RectTransform);

        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null)
            scaler = canvas.gameObject.AddComponent<CanvasScaler>();

        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.referenceResolution = new Vector2(GameConfig.DESIGN_WIDTH, GameConfig.DESIGN_HEIGHT);
        // 【2026-12-24 与 BattleViewportFit 口径统一】所有画布（含战斗）一律走 ResolveUiMatch：
        // 瘦屏按宽匹配（逻辑宽恒 720、逻辑高拉长），与 FitBattleBottomPanel 的 720 逻辑宽缩放一致。
        // 此前战斗画布曾钉成 match=1，导致下面板左右被裁、右侧超屏；若某路径在 BattleViewportFit.Apply
        // 之后再调本方法，会把 match 改回 1 重新引发裁切，故这里统一收口，不再对战斗特判。
        scaler.matchWidthOrHeight = DesignAspectLetterbox.ResolveUiMatch();

        if (canvas.GetComponent<GraphicRaycaster>() == null)
            canvas.gameObject.AddComponent<GraphicRaycaster>();

        UiButtonPressFeedback.AttachUnder(canvas.transform);
        DesignAspectLetterbox.ApplyFallbackIfNeeded(cam);

        // 竖屏适配统一收尾：非战斗界面以界面中心为界重锚定上下元素，并（无背景时）垫黑底。
        // 这套规则一次覆盖 AdventureUI / MainBottomNav / ResourceBar / LoginUI 及后续所有界面。
        UiLayoutStretch.ApplyVerticalSplit(canvas.transform);
        UiLayoutStretch.EnsureFitBackdrop(canvas.transform as RectTransform);

#if UNITY_EDITOR
        if (cam == null)
            Debug.LogError("[UICanvasSetup] worldCamera 为空，UI 可能缩到一角：" + canvas.name, canvas);
#endif
    }

    /// <summary>弹窗/浮层统一入口：Camera 模式 + sortOrder + 根铺满。</summary>
    public static void ApplyPopup(Canvas canvas, int sortOrder, Camera cam = null)
    {
        if (canvas == null) return;
        Apply(canvas, cam);
        canvas.overrideSorting = true;
        canvas.sortingOrder = sortOrder;
    }

    /// <summary>DDOL 弹窗每次 Show/Open 时调用：重绑相机 + 根铺满（无全场景扫描）。</summary>
    public static void RefreshPopup(Canvas canvas, int sortOrder)
    {
        ApplyPopup(canvas, sortOrder, ResolveUiCamera());
    }

    /// <summary>
    /// 城镇/战斗 UI 摄像机：优先场景 Main，其次大厅 Canvas，最后持久 UI 相机。
    /// </summary>
    public static Camera ResolveUiCamera()
    {
        var main = Camera.main;
        if (main != null && main.isActiveAndEnabled)
            return main;

        if (GuildHallUI.Instance != null)
        {
            var hallCanvas = GuildHallUI.Instance.GetComponentInParent<Canvas>();
            if (hallCanvas != null && hallCanvas.worldCamera != null
                && hallCanvas.worldCamera.isActiveAndEnabled)
                return hallCanvas.worldCamera;
        }

        return PersistentUiCamera.Camera;
    }

    /// <summary>Screen Space Camera 根节点必须铺满，否则 DDOL 弹窗会缩到左下角。</summary>
    public static void EnsureRootStretch(RectTransform rt)
    {
        if (rt == null) return;
        if (rt.localScale == Vector3.zero)
            rt.localScale = Vector3.one;
        rt.localPosition = Vector3.zero;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
    }

    /// <summary>场景切换后重绑 DDOL Canvas 的 worldCamera。</summary>
    public static void RefreshDdolCanvases()
    {
        var cam = ResolveUiCamera();
        if (cam == null) return;

        var canvases = Object.FindObjectsOfType<Canvas>(true);
        for (int i = 0; i < canvases.Length; i++)
        {
            var c = canvases[i];
            if (c == null || c.renderMode != RenderMode.ScreenSpaceCamera) continue;
            if (!IsDdol(c.gameObject)) continue;
            // GlobalToastUI 每次 Play 都会自行重绑 worldCamera，这里不重复处理
            if (c.GetComponent<GlobalToastUI>() != null) continue;
            c.worldCamera = cam;
            EnsureRootStretch(c.transform as RectTransform);
        }
    }

    static bool IsDdol(GameObject go)
    {
        if (go == null || go.scene.name == null) return false;
        return go.scene.name == "DontDestroyOnLoad";
    }

    static void EnsureSceneHook()
    {
        if (_sceneHooked) return;
        _sceneHooked = true;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    }

    /// <summary>该 Canvas 是否战斗 UI（含 map/MapRoot 节点）。战斗走 BattleViewportFit，通用适配应跳过。</summary>
    static bool HasBattleMap(Transform root)
    {
        if (root == null) return false;
        if (UiLayoutStretch.IsStretchHorizontalName(root.name)) return true;
        for (int i = 0; i < root.childCount; i++)
        {
            if (HasBattleMap(root.GetChild(i))) return true;
        }
        return false;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RefreshDdolCanvases();
        // 离开战斗后恢复世界相机全屏，避免大厅仍被裁成条带
        if (!GameSceneGate.IsBattle)
            BattleViewportFit.RestoreWorldCameraFull();
        DesignAspectLetterbox.ApplyFallbackIfNeeded();
        // 大厅等自带 Canvas、未走 Apply 的页：补一遍按压反馈
        var canvases = Object.FindObjectsOfType<Canvas>(true);
        for (int i = 0; i < canvases.Length; i++)
        {
            if (canvases[i] != null)
                UiButtonPressFeedback.AttachUnder(canvases[i].transform);
        }

        // 竖屏适配重试：首帧 Canvas 根 rect 可能还没量出尺寸，导致 Apply 里黑底/重锚定被跳过。
        // 场景加载完成、布局已算好后，对所有非战斗（含 map）Canvas 再补一次通用适配（幂等）。
        var fitCanvases = Object.FindObjectsOfType<Canvas>(true);
        for (int i = 0; i < fitCanvases.Length; i++)
        {
            var c = fitCanvases[i];
            if (c == null || c.renderMode != RenderMode.ScreenSpaceCamera) continue;
            if (HasBattleMap(c.transform)) continue;   // 战斗走 BattleViewportFit，避免中心分界误伤 map/血条
            UiLayoutStretch.ApplyVerticalSplit(c.transform);
            UiLayoutStretch.EnsureFitBackdrop(c.transform as RectTransform);
        }
    }

    /// <summary>
    /// 查找根上的 Canvas（自身或父级），套用规范。
    /// </summary>
    public static Canvas ApplyOn(GameObject root, Camera cam = null)
    {
        if (root == null) return null;
        Canvas canvas = root.GetComponent<Canvas>();
        if (canvas == null)
            canvas = root.GetComponentInParent<Canvas>();
        if (canvas == null)
            canvas = root.GetComponentInChildren<Canvas>(true);
        Apply(canvas, cam);
        return canvas;
    }
}
