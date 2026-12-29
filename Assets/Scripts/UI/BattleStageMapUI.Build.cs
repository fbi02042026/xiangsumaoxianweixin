using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 战斗内关卡图 partial —— 运行时绑定与层级构建（纯位移拆出，无逻辑改动）
public partial class BattleStageMapUI
{
    // ===== 绑定 =====

    void BindRefs()
    {
        if (root == null)
        {
            var t = transform.Find("Root");
            root = t != null ? t.gameObject : gameObject;
        }
        if (backdrop == null)
        {
            var t = root.transform.Find("Backdrop");
            if (t != null) backdrop = t.GetComponent<Image>();
        }
        if (backdrop != null && backdrop.sprite != null)
            UiLayoutStretch.ApplyEnvelopeImage(backdrop.rectTransform, backdrop);
        if (titleText == null)
        {
            var t = FindDeep(root.transform, "Title");
            if (t != null) titleText = t.GetComponent<Text>();
        }
        // 【2026-10-18 主人报「关卡标题上没有字」】
        // 根因：黄卷轴横幅 bg 在预制体里是**中心锚点**（0.5,0.5）+ y=562，按 720×1280 设计屏摆的
        //（1280 高时横幅中心距顶 78，恰与 Title 对齐）。高瘦屏走 MatchWidth（DesignAspectLetterbox.
        // ResolveUiMatch 返回 0）后画布逻辑高度 > 1280，中心锚点整体下坠 → 横幅掉到 Tip 下方，
        // 而 Title（顶锚点）留在最顶上的刘海/胶囊暗区（近黑字配黑底）→ 横幅空着、标题看不见。
        // 修法：运行时把 bg 重锚到顶部，横幅中心对齐 Title 中心（Title y=-43、高 50、pivot 顶 → 中心 -68）。
        // 不动预制体（铁律 3），幂等，每次 BindRefs 都校正。
        var bannerBg = root.transform.Find("bg");
        if (bannerBg != null)
        {
            var bgRt = bannerBg.GetComponent<RectTransform>();
            if (bgRt != null)
            {
                bgRt.anchorMin = new Vector2(0.5f, 1f);
                bgRt.anchorMax = new Vector2(0.5f, 1f);
                bgRt.pivot = new Vector2(0.5f, 0.5f);
                bgRt.anchoredPosition = new Vector2(0f, -68f);
            }
        }
        if (pedestalRoot == null)
        {
            var t = root.transform.Find("Pedestals");
            if (t != null) pedestalRoot = t;
        }

        if (pedestals == null) pedestals = new List<PedestalRefs>();
        // 【2026-10-11 主人报「关卡界面石墩全锁、点不动」】
        // 根因：BattleStageMap.prefab 里 pedestals 列表被手工填了 10 项，其中 9 项是 {fileID: 0} 空引用，
        // 于是 pedestals.Count 已经 == PedestalCount(10)，旧判定「Count < 10」永远不成立 →
        // 不再按 Pedestal_0~9 节点名重绑 → 10 个石墩一个都不认（全当锁死、不可点）。
        // 修法：只要列表里有空项 / root 丢了，就按节点名重绑一次，别再只看数量。
        bool needRebind = pedestals.Count < PedestalCount;
        if (!needRebind)
        {
            for (int i = 0; i < pedestals.Count; i++)
            {
                if (pedestals[i] == null || pedestals[i].root == null)
                {
                    needRebind = true;
                    break;
                }
            }
        }
        if (needRebind && pedestalRoot != null)
        {
            pedestals.Clear();
            for (int i = 0; i < PedestalCount; i++)
            {
                Transform p = pedestalRoot.Find($"Pedestal_{i}")
                    ?? pedestalRoot.Find($"Stage_{i}")
                    ?? pedestalRoot.Find($"Node_{i}");
                if (p == null) continue;
                pedestals.Add(BindOne(p.gameObject));
            }
        }
        else
        {
            for (int i = 0; i < pedestals.Count; i++)
            {
                if (pedestals[i] != null && pedestals[i].root != null
                    && pedestals[i].lockIcon == null)
                {
                    // 补绑 Lock
                    var L = pedestals[i].root.transform.Find("Lock")
                        ?? pedestals[i].root.transform.Find("LockIcon");
                    if (L != null) pedestals[i].lockIcon = L.gameObject;
                }
            }
        }
    }

    static PedestalRefs BindOne(GameObject go)
    {
        var r = new PedestalRefs { root = go };
        r.button = go.GetComponent<Button>() ?? go.GetComponentInChildren<Button>(true);
        r.stone = go.transform.Find("Stone")?.GetComponent<Image>()
            ?? go.GetComponent<Image>();
        r.banner = go.transform.Find("Banner")?.GetComponent<Image>();
        r.icon = go.transform.Find("Icon")?.GetComponent<Image>()
            ?? go.transform.Find("Banner/Icon")?.GetComponent<Image>();
        var cleared = go.transform.Find("ClearedMark");
        if (cleared != null) r.clearedMark = cleared.gameObject;
        var lockT = go.transform.Find("Lock") ?? go.transform.Find("LockIcon");
        if (lockT != null) r.lockIcon = lockT.gameObject;
        r.outlineTarget = r.banner != null ? r.banner : r.stone;
        // Highlight 不再使用
        var hi = go.transform.Find("Highlight");
        if (hi != null) hi.gameObject.SetActive(false);
        return r;
    }

    void EnsureCanvas()
    {
        var canvas = GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.BattleStageMap);
        if (GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();
        EnsureEventSystem();
    }

    static void EnsureEventSystem()
    {
        if (UnityEngine.EventSystems.EventSystem.current != null) return;
        var go = new GameObject("EventSystem",
            typeof(UnityEngine.EventSystems.EventSystem),
            typeof(UnityEngine.EventSystems.StandaloneInputModule));
        go.hideFlags = HideFlags.DontSave;
    }

    static Sprite LoadStageIcon(StageType type)
    {
        // 【2026-10-11 主人「老虎机的配图早就有了，在关卡文件夹里」】
        // 关卡类型图标真源 = Resources/Art/UI/关卡/stage_*.png（stage_normal / elite / rest / boss / forge / enchant）。
        // 旧的两条 StageIcons 路径全库根本没有对应资源，只会取到 null → 界面上一片空，删掉不留第二入口。
        string n = StageRoller.IconName(type);
        return Resources.Load<Sprite>($"UI/Art/关卡/{n}");
    }

    // ===== 预制体结构（从下往上：0 在最底）=====

    public static void BuildHierarchy(GameObject host)
    {
        if (host == null) return;
        if (host.GetComponent<RectTransform>() == null)
            host.AddComponent<RectTransform>();

        for (int i = host.transform.childCount - 1; i >= 0; i--)
            UnityEngine.Object.DestroyImmediate(host.transform.GetChild(i).gameObject);

        var rootGo = new GameObject("Root", typeof(RectTransform));
        rootGo.transform.SetParent(host.transform, false);
        Stretch(rootGo.GetComponent<RectTransform>());

        var bg = NewImage(rootGo.transform, "Backdrop", new Color(0.12f, 0.08f, 0.16f, 1f));
        Stretch(bg.rectTransform);
        // 【2026-10-11 主人「老虎机没有背景，背景应该是关卡界面」】
        // 关卡界面背景真源 = Resources/Art/UI/关卡/层级调整组件_0007_背景.png（主人美术目录里的那张）。
        var mapSp = Resources.Load<Sprite>("UI/Art/关卡/层级调整组件_0007_背景");
        if (mapSp != null)
        {
            bg.sprite = mapSp;
            bg.color = Color.white;
        }

        var title = NewText(rootGo.transform, "Title", "第X章", 36, TextAnchor.MiddleCenter);
        title.color = new Color(0.85f, 0.75f, 1f, 1f);
        var trt = title.rectTransform;
        trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 1f);
        trt.pivot = new Vector2(0.5f, 1f);
        trt.anchoredPosition = new Vector2(0f, -80f);
        trt.sizeDelta = new Vector2(560f, 50f);

        var tip = NewText(rootGo.transform, "Tip", "点击石墩上的关卡继续冒险", 22, TextAnchor.MiddleCenter);
        tip.color = new Color(0.8f, 0.75f, 0.65f, 1f);
        var tipRt = tip.rectTransform;
        tipRt.anchorMin = tipRt.anchorMax = new Vector2(0.5f, 1f);
        tipRt.pivot = new Vector2(0.5f, 1f);
        tipRt.anchoredPosition = new Vector2(0f, -130f);
        tipRt.sizeDelta = new Vector2(560f, 36f);

        var pedRoot = new GameObject("Pedestals", typeof(RectTransform));
        pedRoot.transform.SetParent(rootGo.transform, false);
        Stretch(pedRoot.GetComponent<RectTransform>());

        // Pedestal_0 在最下面，往上到 Pedestal_9
        Vector2[] pos =
        {
            new Vector2( 20f, -440f), // 0 最底
            new Vector2(-80f, -350f),
            new Vector2( 60f, -260f),
            new Vector2(-40f, -170f),
            new Vector2( 80f,  -80f),
            new Vector2(-70f,   10f),
            new Vector2( 50f,  100f),
            new Vector2(-90f,  190f),
            new Vector2( 70f,  280f),
            new Vector2(-30f,  380f), // 9 最上
        };

        var ui = host.GetComponent<BattleStageMapUI>() ?? host.AddComponent<BattleStageMapUI>();
        ui.root = rootGo;
        ui.backdrop = bg;
        ui.titleText = title;
        ui.pedestalRoot = pedRoot.transform;
        ui.pedestals = new List<PedestalRefs>();
        ui.currentOutlineMaterial = Resources.Load<Material>("Materials/btn06");

        for (int i = 0; i < PedestalCount; i++)
            ui.pedestals.Add(BuildPedestal(pedRoot.transform, i, pos[i]));

        GameFonts.ApplyToHierarchy(host.transform);
    }

    static PedestalRefs BuildPedestal(Transform parent, int index, Vector2 anchored)
    {
        var go = new GameObject($"Pedestal_{index}", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(120f, 100f);
        rt.anchoredPosition = anchored;

        var stone = go.GetComponent<Image>();
        stone.color = new Color(0.45f, 0.4f, 0.38f, 1f);
        var btn = go.GetComponent<Button>();
        btn.targetGraphic = stone;

        var banner = NewImage(rt, "Banner", Color.white);
        var brt = banner.rectTransform;
        brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 1f);
        brt.pivot = new Vector2(0.5f, 0f);
        brt.sizeDelta = new Vector2(72f, 88f);
        brt.anchoredPosition = new Vector2(0f, 8f);
        banner.gameObject.SetActive(false);

        var icon = NewImage(brt, "Icon", Color.white);
        var irt = icon.rectTransform;
        irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
        irt.sizeDelta = new Vector2(48f, 48f);
        irt.anchoredPosition = new Vector2(0f, 6f);
        icon.preserveAspect = true;

        // ClearedMark = 灰旗（换灰旗图）
        var cleared = NewImage(rt, "ClearedMark", new Color(0.4f, 0.4f, 0.4f, 1f));
        var crt = cleared.rectTransform;
        crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 1f);
        crt.pivot = new Vector2(0.5f, 0f);
        crt.sizeDelta = new Vector2(72f, 88f);
        crt.anchoredPosition = new Vector2(0f, 8f);
        cleared.gameObject.SetActive(false);

        // Lock
        var lockImg = NewImage(rt, "Lock", new Color(0.9f, 0.75f, 0.2f, 1f));
        var lrt = lockImg.rectTransform;
        lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
        lrt.sizeDelta = new Vector2(48f, 48f);
        lrt.anchoredPosition = new Vector2(0f, 28f);
        lockImg.gameObject.SetActive(false);

        // 不生成 Highlight

        return new PedestalRefs
        {
            root = go,
            button = btn,
            stone = stone,
            banner = banner,
            icon = icon,
            clearedMark = cleared.gameObject,
            lockIcon = lockImg.gameObject,
            outlineTarget = banner
        };
    }

    static Transform FindDeep(Transform root, string name)
    {
        // 2026-10-28 收敛：实现已统一到 UiFind/UiFactory 唯一真源，此处保留私有签名以免动调用点
        return UiFind.Deep(root, name);
    }

    static void Stretch(RectTransform rt)
    {
        UiFactory.Stretch(rt);
    }

    static Image NewImage(Transform parent, string name, Color color)
    {
        // 2026-10-28 收敛：实现已统一到 UiFind/UiFactory 唯一真源，此处保留私有签名以免动调用点
        return UiFactory.NewImage(parent, name, color);
    }

    static Text NewText(Transform parent, string name, string content, int size, TextAnchor align)
    {
        // 2026-10-28 收敛：实现已统一到 UiFind/UiFactory 唯一真源，此处保留私有签名以免动调用点
        return UiFactory.NewText(parent, name, content, size, align);
    }
}
