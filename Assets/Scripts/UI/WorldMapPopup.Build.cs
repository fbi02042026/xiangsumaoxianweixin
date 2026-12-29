using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// 世界地图弹窗 —— 预制体/运行时层级构建与地块绑定（纯位移拆出，无逻辑改动）
public partial class WorldMapPopup
{
    // ============================================================
    // 预制体构建（运行时/编辑器生成均可）
    // ============================================================

    public void BuildHierarchyForPrefab()
    {
        // 注意：UnityEngine.Object 不能配合 ?? / ?. 使用（自定义 == 会让"假空"绕过判空），
        // 这里一律用显式 == null 检查，否则会抛 MissingComponentException。
        var rt = GetComponent<RectTransform>();
        if (rt == null) rt = gameObject.AddComponent<RectTransform>();
        UICanvasSetup.EnsureRootStretch(rt);

        var canvas = gameObject.GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.TownPopup);

        var cg = gameObject.GetComponent<CanvasGroup>();
        if (cg == null) cg = gameObject.AddComponent<CanvasGroup>();
        cg.blocksRaycasts = true;
        cg.interactable = true;

        EnsureDefaults();

        // 地图背景
        if (mapBackground == null)
        {
            var bgGo = new GameObject("MapBackground", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            mapBackground = bgGo.GetComponent<Image>();
            mapBackground.color = new Color(0.10f, 0.08f, 0.05f, 1f);
            var fitter = bgGo.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = GameConfig.DESIGN_WIDTH / GameConfig.DESIGN_HEIGHT;
        }

        if (defaultMapSprite != null && mapBackground != null)
        {
            mapBackground.sprite = defaultMapSprite;
            mapBackground.color = Color.white;
        }

        // 标题栏
        if (titleText == null)
        {
            var tGo = new GameObject("Title", typeof(RectTransform), typeof(Text));
            tGo.transform.SetParent(transform, false);
            var trt = tGo.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0.05f, 0.88f);
            trt.anchorMax = new Vector2(0.95f, 0.96f);
            trt.offsetMin = trt.offsetMax = Vector2.zero;
            titleText = tGo.GetComponent<Text>();
            titleText.alignment = TextAnchor.MiddleCenter;
            titleText.fontSize = 38;
            titleText.fontStyle = FontStyle.Bold;
            titleText.color = new Color(1f, 0.95f, 0.75f, 1f);
        }

        // 描述
        if (descText == null)
        {
            var dGo = new GameObject("Desc", typeof(RectTransform), typeof(Text));
            dGo.transform.SetParent(transform, false);
            var drt = dGo.GetComponent<RectTransform>();
            drt.anchorMin = new Vector2(0.08f, 0.06f);
            drt.anchorMax = new Vector2(0.92f, 0.16f);
            drt.offsetMin = drt.offsetMax = Vector2.zero;
            descText = dGo.GetComponent<Text>();
            descText.alignment = TextAnchor.MiddleCenter;
            descText.fontSize = 24;
            descText.color = new Color(0.95f, 0.90f, 0.80f, 0.95f);
            descText.horizontalOverflow = HorizontalWrapMode.Wrap;
            descText.verticalOverflow = VerticalWrapMode.Overflow;
        }

        // 地块根
        if (regionRoot == null)
        {
            var rGo = new GameObject("Regions", typeof(RectTransform));
            rGo.transform.SetParent(transform, false);
            regionRoot = rGo.transform;
            var rrt = rGo.GetComponent<RectTransform>();
            rrt.anchorMin = Vector2.zero;
            rrt.anchorMax = Vector2.one;
            rrt.offsetMin = rrt.offsetMax = Vector2.zero;
        }

        BuildRegionSlots();

        // 进入按钮（默认隐藏，选中地块后挂载到该地块下）
        EnsureSharedEnterButton();

        GameFonts.ApplyToHierarchy(transform);
    }

    /// <summary>
    /// 共享「进入」按钮的唯一出口：根节点下没有 EnterButton 就按现有样式建一颗。
    /// 2026-10-20：预制体只在 Region_2~8 下各放了一颗，Region_1（第一章）没有，
    /// 不补这颗的话选中第一章点不出「进入」按钮。
    /// </summary>
    void EnsureSharedEnterButton()
    {
        if (enterButton == null)
        {
            var found = transform.Find("EnterButton");
            if (found != null) enterButton = found.GetComponent<Button>();
        }

        if (enterButton == null)
        {
            var eGo = new GameObject("EnterButton", typeof(RectTransform), typeof(Image), typeof(Button));
            eGo.transform.SetParent(transform, false);
            var ert = eGo.GetComponent<RectTransform>();
            ert.anchorMin = new Vector2(0.5f, 0.5f);
            ert.anchorMax = new Vector2(0.5f, 0.5f);
            ert.pivot = new Vector2(0.5f, 0.5f);
            ert.sizeDelta = new Vector2(120f, 52f);
            enterButton = eGo.GetComponent<Button>();
            var eImg = eGo.GetComponent<Image>();
            eImg.color = new Color(0.22f, 0.55f, 0.22f, 1f);

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            lblGo.transform.SetParent(eGo.transform, false);
            var lrt = lblGo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = lrt.offsetMax = Vector2.zero;
            var lbl = lblGo.GetComponent<Text>();
            lbl.text = "进入";
            lbl.alignment = TextAnchor.MiddleCenter;
            lbl.fontSize = 24;
            lbl.color = Color.white;
        }

        if (enterButton == null) return;
        enterButtonText = enterButton.GetComponentInChildren<Text>();
        enterButton.gameObject.SetActive(false);
        enterButton.onClick.RemoveAllListeners();
        enterButton.onClick.AddListener(OnEnterClicked);
    }

    void BuildRegionSlots()
    {
        if (regionRoot == null)
        {
            Debug.LogError("[WorldMapPopup] regionRoot 为空，无法生成地块：请给预制体根节点补挂 WorldMapPopup 组件，"
                + "并把 Region Root 拖到 Regions 节点上。", this);
            return;
        }
        // 保险：共享「进入」按钮可能正挂在某个地块下，重建地块前先收回弹窗根节点，免得被一起 Destroy
        if (enterButton != null && enterButton.transform.IsChildOf(regionRoot))
            enterButton.transform.SetParent(transform, false);

        for (int i = regionRoot.childCount - 1; i >= 0; i--)
            DestroyImmediate(regionRoot.GetChild(i).gameObject);

        _slots = new RegionSlot[regions.Length];
        for (int i = 0; i < regions.Length; i++)
        {
            var def = regions[i];
            var go = new GameObject($"Region_{def.chapterId}", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(regionRoot, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = def.normalizedPosition;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(96f, 96f);

            var img = go.GetComponent<Image>();
            img.sprite = def.icon;
            img.color = def.normalColor;
            img.type = Image.Type.Simple;
            img.raycastTarget = true;

            // 高亮框
            var hiGo = new GameObject("Highlight", typeof(RectTransform), typeof(Image));
            hiGo.transform.SetParent(go.transform, false);
            var hiRt = hiGo.GetComponent<RectTransform>();
            hiRt.anchorMin = Vector2.zero;
            hiRt.anchorMax = Vector2.one;
            hiRt.offsetMin = new Vector2(-8, -8);
            hiRt.offsetMax = new Vector2(8, 8);
            var hiImg = hiGo.GetComponent<Image>();
            hiImg.color = new Color(1f, 0.92f, 0.45f, 0.45f);
            if (highlightMaterial != null) hiImg.material = highlightMaterial;
            hiGo.SetActive(false);

            // 锁定图标
            var lockGo = new GameObject("Lock", typeof(RectTransform), typeof(Text));
            lockGo.transform.SetParent(go.transform, false);
            var lrt = lockGo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = lrt.offsetMax = Vector2.zero;
            var lockTxt = lockGo.GetComponent<Text>();
            lockTxt.text = "🔒";
            lockTxt.alignment = TextAnchor.MiddleCenter;
            lockTxt.fontSize = 32;
            lockTxt.color = new Color(0.6f, 0.6f, 0.6f, 0.8f);
            lockGo.SetActive(false);

            // 章节号 / 名称
            var nameGo = new GameObject("Name", typeof(RectTransform), typeof(Text));
            nameGo.transform.SetParent(go.transform, false);
            var nrt = nameGo.GetComponent<RectTransform>();
            nrt.anchorMin = Vector2.zero;
            nrt.anchorMax = Vector2.one;
            nrt.offsetMin = new Vector2(0, -24);
            nrt.offsetMax = new Vector2(0, 0);
            var nameTxt = nameGo.GetComponent<Text>();
            nameTxt.text = string.IsNullOrEmpty(def.displayName)
                ? GameConfig.GetChapterMapName(def.chapterId)
                : def.displayName;
            nameTxt.alignment = TextAnchor.MiddleCenter;
            nameTxt.fontSize = 18;
            nameTxt.color = Color.white;

            var btn = go.GetComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.9f, 1f, 0.9f, 1f);
            colors.pressedColor = new Color(0.75f, 0.85f, 0.75f, 1f);
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            btn.colors = colors;

            int idx = i;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => OnRegionClicked(idx));

            _slots[i] = new RegionSlot
            {
                def = def,
                chapterId = def.chapterId,
                root = go,
                highlight = hiGo,
                lockRoot = lockGo
            };
        }
    }

    void BindOrBuildSlots()
    {
        if (regionRoot != null && regionRoot.childCount >= regions.Length)
        {
            var list = new System.Collections.Generic.List<RegionSlot>();
            for (int i = 0; i < regionRoot.childCount; i++)
            {
                var t = regionRoot.GetChild(i);
                if (!t.name.StartsWith("Region_")) continue;
                int ch = ParseChapterFromName(t.name);
                if (ch < 1) continue;
                var hiT = t.Find("Highlight");
                var lockT = t.Find("Lock");

                // 外层 Region_X 可能只是空容器，真正的 Image/Button 在同名的内层子节点上。
                // 地块本体（Image + Button）预制体里统一放在内层同名节点上；外层只是容器。
                // 实测 Region_1 内层 m_IsActive=1（已解锁态），Region_2~8 内层 m_IsActive=0（美术存的是
                // 未解锁态：只留 Lock 锁图标）。所以这里按「谁带 Image」挑本体层，不管它当前开没开，
                // 显隐交给 RefreshRegions 按解锁状态切 —— 否则解锁了的章节也看不见、点不到。
                var visualT = t;
                var inner = t.Find(t.name);
                if (t.GetComponent<Image>() == null && inner != null && inner.GetComponent<Image>() != null)
                    visualT = inner;

                var slot = new RegionSlot
                {
                    chapterId = ch,
                    root = t.gameObject,
                    visual = visualT.gameObject,
                    highlight = hiT != null ? hiT.gameObject : null,
                    lockRoot = lockT != null ? lockT.gameObject : null,
                    nameRoot = FindChildByName(t, "bg"),
                    def = FindDef(ch)
                };

                // 地块自带的「进入」按钮（第一章没有）
                var ebT = t.Find("EnterButton");
                if (ebT != null)
                {
                    var eb = ebT.GetComponent<Button>();
                    if (eb != null)
                    {
                        eb.onClick.RemoveAllListeners();
                        eb.onClick.AddListener(OnEnterClicked);
                        eb.gameObject.SetActive(false);
                        slot.enterButton = eb;
                    }
                }

                // 点击：优先挂在内层（有 Image 才有射线命中）；内层没有就退回外层
                var btn = visualT.GetComponent<Button>();
                if (btn == null) btn = t.GetComponent<Button>();
                if (btn != null)
                {
                    int idx = list.Count;
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(() => OnRegionClicked(idx));
                }
                list.Add(slot);
            }
            if (list.Count >= regions.Length)
            {
                _slots = list.ToArray();
            }
            else
            {
                BuildRegionSlots();
            }
        }
        else
        {
            BuildRegionSlots();
        }

        EnsureSharedEnterButton();
    }

    RegionDef FindDef(int chapterId)
    {
        for (int i = 0; i < regions.Length; i++)
            if (regions[i].chapterId == chapterId) return regions[i];
        return null;
    }

    static GameObject FindChildByName(Transform t, string name)
    {
        var f = t.Find(name);
        return f != null ? f.gameObject : null;
    }

    static int ParseChapterFromName(string name)
    {
        if (string.IsNullOrEmpty(name)) return 0;
        var s = name.Replace("Region_", "");
        if (int.TryParse(s, out int n)) return n;
        return 0;
    }
}
