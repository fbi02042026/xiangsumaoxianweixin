using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 战斗适配：框体整页 Canvas 等比；map 在顶栏与背包间纵向自适应铺满。
/// 与 BattleUI 共用 Camera.main，不裁 camera.rect（双相机会导致黑屏）。
/// </summary>
public static class BattleViewportFit
{
    public static float DesignAspect => GameConfig.DESIGN_WIDTH / GameConfig.DESIGN_HEIGHT;

    public static float CurrentScreenAspect =>
        Screen.width / (float)Mathf.Max(1, Screen.height);

    /// <summary>
    /// 锁定横向视野：横向半宽恒等于设计比例下的值，更瘦的屏幕纵向自然铺开，
    /// 避免战斗队伍被挤出画面。不比设计更瘦的机型保持用户设定的正交尺寸。
    /// </summary>
    public static float ResolveOrthoSize()
    {
        float design = DesignAspect;
        float screen = CurrentScreenAspect;
        if (screen <= 0f || design <= 0f) return GameConfig.CAMERA_ORTHO_SIZE;
        if (screen >= design) return GameConfig.CAMERA_ORTHO_SIZE;
        return GameConfig.CAMERA_ORTHO_SIZE * design / screen;
    }

    public static void Apply(Camera cam, Canvas rootCanvas = null)
    {
        if (cam == null)
            cam = Camera.main != null ? Camera.main : UICanvasSetup.ResolveUiCamera();

        float orthoSize = GameConfig.CAMERA_ORTHO_SIZE;
        if (cam != null && cam.orthographic)
        {
            cam.orthographicSize = ResolveOrthoSize();
            orthoSize = cam.orthographicSize;
        }

        // 【2026-10-27 主人拍板：map 按预制体大小显示，不改缩放】视口缩放已停用（ParallaxBackground 内 no-op），
        // 调用保留只为不破坏接口；屏幕更瘦时不再放大视差层。
        var parallax = Object.FindObjectOfType<ParallaxBackground>(true);
        if (parallax != null)
            parallax.ApplyViewportZoom(orthoSize / GameConfig.CAMERA_ORTHO_SIZE);

        // 确保世界/UI 共用主相机全屏，清掉上次错误裁切
        if (cam != null)
            cam.rect = new Rect(0f, 0f, 1f, 1f);

        // 极端比例纯黑 letterbox 兜底（必须在 rect 复位之后，避免被覆盖）
        DesignAspectLetterbox.ApplyFallbackIfNeeded(cam);

        if (rootCanvas == null)
        {
            var ui = Object.FindObjectOfType<BattleUI>();
            if (ui != null)
                rootCanvas = ui.GetComponentInParent<Canvas>() ?? ui.GetComponent<Canvas>();
        }
        if (rootCanvas == null) return;

        rootCanvas.renderMode = RenderMode.ScreenSpaceCamera;
        rootCanvas.worldCamera = cam;
        rootCanvas.planeDistance = GameConfig.UI_PLANE_DISTANCE;

        var rootRt = rootCanvas.transform as RectTransform;
        if (rootRt != null)
        {
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;
            if (rootRt.localScale == Vector3.zero)
                rootRt.localScale = Vector3.one;
        }

        CanvasScaler scaler = rootCanvas.GetComponent<CanvasScaler>();
        if (scaler == null)
            scaler = rootCanvas.gameObject.AddComponent<CanvasScaler>();

        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.referenceResolution = new Vector2(GameConfig.DESIGN_WIDTH, GameConfig.DESIGN_HEIGHT);
        scaler.matchWidthOrHeight = DesignAspectLetterbox.ResolveUiMatch();

        if (rootCanvas.GetComponent<GraphicRaycaster>() == null)
            rootCanvas.gameObject.AddComponent<GraphicRaycaster>();

        // 条带外若仍露出，用暗色清屏（非天蓝）避免「丢背景」感
        if (cam != null)
        {
            if (cam.clearFlags == CameraClearFlags.Skybox)
                cam.clearFlags = CameraClearFlags.SolidColor;
            if (cam.clearFlags == CameraClearFlags.SolidColor)
            {
                var c = cam.backgroundColor;
                if (c.r > 0.4f && c.b > 0.4f)
                    cam.backgroundColor = new Color(0.08f, 0.08f, 0.1f, 1f);
            }
        }

        DisableLegacySplitCameras();

        Canvas.ForceUpdateCanvases();
        // 【2026-12-13 主人拍板】底部面板（BackpackPanel）以底边中心为轴、整体等比缩放到手机宽度。
        // 必须排在 FitBattleMapWidth 之前：map 底边以面板顶边为界，先缩放才能量到真实顶边。
        FitBattleBottomPanel(rootCanvas.transform);
        FitBattleMapWidth(rootCanvas.transform);
        FitBattleBackground(rootCanvas.transform);
        // 以「地图 map」为界：地图上方的直接子节点贴顶、下方的贴底（仅运行时改锚点，不动 .prefab）。
        // 必须在 FitBattleMapWidth 之后调用，才能拿到 map 撑满后的最终中心 y。
        UiLayoutStretch.ApplyVerticalSplitByMap(rootCanvas.transform);
        // 【2026-10-27 主人拍板：map 按预制体大小，不改缩放】长屏 Y 补缝已停用（no-op），调用保留只为不破坏接口。
        FitParallaxVerticalCover(rootCanvas.transform);
    }

    /// <summary>
    /// 长屏补缝（已停用，2026-10-27 主人拍板 map 按预制体大小显示不改缩放）：
    /// 量「条带高」交给视差层的逻辑不再生效，ParallaxBackground.ApplyVerticalCoverToBand 为 no-op。
    /// </summary>
    static void FitParallaxVerticalCover(Transform battleUIRoot)
    {
        if (battleUIRoot == null) return;
        var parallax = Object.FindObjectOfType<ParallaxBackground>(true);
        if (parallax == null) return;

        RectTransform mapRt = null;
        for (int i = 0; i < battleUIRoot.childCount; i++)
        {
            var c = battleUIRoot.GetChild(i);
            if (!UiLayoutStretch.IsStretchHorizontalName(c.name)) continue;
            mapRt = c as RectTransform;
            break;
        }
        if (mapRt == null) return;

        float bandH = mapRt.rect.height;   // stretch 锚点下 rect 即条带真实高（自身缩放不影响）
        if (bandH <= 1f) return;
        parallax.ApplyVerticalCoverToBand(bandH);
    }

    /// <summary>
    /// 底部面板（BackpackPanel）整体等比缩放到「屏幕宽度」（2026-12-13 主人拍板）：
    /// 基准 = 面板预制体自身宽（当前 805.9，运行时按 <c>rect.width</c> 现量，不写死）；倍率 = 父级 rect 宽 ÷ 基准宽。
    /// 高度不单独适配，跟着等比缩（面板 pivot 在预制体里已是 (0.5,0)，缩放原点天然是底边中心）。
    /// 幂等：每次 Apply 重算，倍率没变就不写 transform；父级 rect 还没量好时用「UI 逻辑宽」补算，不等下一帧。
    /// </summary>
    public static void FitBattleBottomPanel(Transform battleUIRoot)
    {
        if (battleUIRoot == null) return;
        var rt = FindChild(battleUIRoot, "BackpackPanel") as RectTransform;
        if (rt == null) return;                         // 节点名不对就不猜、不建
        var parent = rt.parent as RectTransform;
        float targetW = parent != null ? parent.rect.width : 0f;
        // OnEnable 首帧可能还没布局完（rect 宽为 0）：按同一个「UI 逻辑宽」出口补算，
        // 不用写死 720，也不用等分辨率变化再重来。
        if (targetW <= 1f) targetW = UiLayoutStretch.ResolveUiLogicalWidth();
        if (targetW <= 1f) return;
        float baseW = rt.rect.width;                    // rect 是自身空间，不受 localScale 影响
        if (baseW <= 1f) return;
        float s = targetW / baseW;
        if (Mathf.Abs(rt.localScale.x - s) > 0.0005f)
            rt.localScale = new Vector3(s, s, 1f);
    }

    /// <summary>map 战斗条带：顶栏与背包之间自适应</summary>
    public static void FitBattleMapWidth(Transform battleUIRoot) =>
        UiLayoutStretch.ApplyBattleMapWidth(battleUIRoot);

    /// <summary>战斗 UI 全屏底图（Background）envelope 铺满，不受 map 顶栏/背包限制。</summary>
    public static void FitBattleBackground(Transform battleUIRoot)
    {
        if (battleUIRoot == null) return;
        Transform bg = battleUIRoot.Find("Background") ?? FindChild(battleUIRoot, "Background");
        if (bg == null) return;
        var rt = bg as RectTransform;
        if (rt == null) return;
        UiLayoutStretch.ApplyEnvelopeImage(rt);
    }

    static Transform FindChild(Transform root, string name)
    {
        if (root == null || string.IsNullOrEmpty(name)) return null;
        if (root.name == name) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            var f = FindChild(root.GetChild(i), name);
            if (f != null) return f;
        }
        return null;
    }

    /// <summary>离开战斗或切场景时恢复世界相机全屏，并关掉错误拆分相机。</summary>
    public static void RestoreWorldCameraFull(Camera worldCam = null)
    {
        if (worldCam == null) worldCam = Camera.main;
        if (worldCam != null)
            worldCam.rect = new Rect(0f, 0f, 1f, 1f);
        DisableLegacySplitCameras();
    }

    /// <summary>关掉此前双相机方案残留的 DDOL 相机，避免继续盖黑屏。</summary>
    static void DisableLegacySplitCameras()
    {
        var ui = GameObject.Find("BattleUiCamera");
        if (ui != null)
        {
            var c = ui.GetComponent<Camera>();
            if (c != null) c.enabled = false;
            Object.Destroy(ui);
        }
        var band = GameObject.Find("BattleMapBandClearCam");
        if (band != null)
        {
            var c = band.GetComponent<Camera>();
            if (c != null) c.enabled = false;
            Object.Destroy(band);
        }
    }
}
