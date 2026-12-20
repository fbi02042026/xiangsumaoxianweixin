using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Town 共用壳：资源条、底部五入口一律从主界面（或共享预制体）复制/复用，禁止各页自建一套。
/// </summary>
public static class TownSharedChrome
{
    public const string ResourceBarPrefabPath = "Prefabs/Town/ResourceBar";
    public const string BottomNavPrefabPath = "Prefabs/Town/MainBottomNav";

    static Transform _cachedHallRoot;
    static Transform _cachedTop;
    static Transform _cachedBottom;
    static bool _topFontsDone;
    static bool _bottomFontsDone;

    /// <summary>
    /// 当前主界面顶条真源（<see cref="RaiseSharedChrome"/> / EnsureTopOffset 正在用的同一节点；
    /// 尚未初始化时为 null）。【2026-11-01】冒险页顶部让位改从这里取 TopBar ——
    /// 禁止再按名字深找（深搜会命中别页内层同名节点，10-27 +688 事故根因）。
    /// </summary>
    public static Transform CachedTopBar => _cachedTop;

    public static void InvalidateCache()
    {
        _cachedHallRoot = null;
        _cachedTop = null;
        _cachedBottom = null;
        _topFontsDone = false;
        _bottomFontsDone = false;
        TavernUI.ClearGuildHideCache();
    }

    static void EnsureChromeCache(Transform hallRoot)
    {
        if (hallRoot == _cachedHallRoot && _cachedTop != null) return;
        _cachedHallRoot = hallRoot;
        // 【2026-12-20 主人报「冒险界面顶部资源条还是没有」】深搜 FindDeep 会命中别页内层同名节点
        //（实测：AdventureUI/Newstage/FocusCard/TopBar —— FocusCard 常 inactive，raised 了也看不见，
        // 顶条整条消失）。大厅真顶条 = EnsureTopBarFromPrefab 实例化的**大厅根直系**子节点，
        // 直系优先、深搜只作回退（10-27 +688 / 11-01 铁律的落地）。
        _cachedTop = hallRoot.Find("TopBar");
        if (_cachedTop == null) _cachedTop = FindDeep(hallRoot, "TopBar");
        _cachedBottom = FindOuterBottomNav(hallRoot);
        _topFontsDone = false;
        _bottomFontsDone = false;
    }

    /// <summary>
    /// 把主界面 TopBar（金币/体力）与 BottomNav 提到最前，盖在当前功能页之上。
    /// 同源节点，不另造资源条。字体只 Apply 一次，切页不再扫整树。
    /// </summary>
    public static void RaiseSharedChrome(Transform hallRoot)
    {
        if (hallRoot == null) return;
        EnsureChromeCache(hallRoot);

        if (_cachedTop != null)
        {
            if (!_cachedTop.gameObject.activeSelf)
                _cachedTop.gameObject.SetActive(true);
            _cachedTop.SetAsLastSibling();
            // 【临时诊断 12-20 资源条排查】排查完删除：只在缓存顶条不在本 hallRoot 直接子级时打（正常页不打，防刷屏）
            if (_cachedTop.parent != hallRoot)
                Debug.Log("[StripDiag] Raise: hallRoot=" + hallRoot.name
                    + " cachedTop=" + _cachedTop.name
                    + " topParent=" + _cachedTop.parent.name
                    + " activeAfter=" + _cachedTop.gameObject.activeSelf);
            // 刘海 / 挖孔：顶栏整体下移 safeArea 顶部高度，别让金币/体力被摄像头压住。
            // 只挪 anchoredPosition，不动锚点与尺寸（SafeAreaFitter.Offset），幂等，可重复调。
            SafeAreaFitter.EnsureTopOffset(_cachedTop as RectTransform);
            if (!_topFontsDone)
            {
                GameFonts.ApplyToHierarchy(_cachedTop);
                _topFontsDone = true;
            }
        }

        if (_cachedBottom != null)
        {
            if (!_cachedBottom.gameObject.activeSelf)
                _cachedBottom.gameObject.SetActive(true);
            _cachedBottom.SetAsLastSibling();
            // 底部五入口避让安全区底（挖孔/手势条）：贴在 MainBottomNav 组件所在节点挂 Offset，
            // 与该组件 Awake 里挂的是同一节点 → GetComponent 复用已有 SafeAreaFitter，幂等不双倍。
            var navSafe = _cachedBottom.GetComponent<MainBottomNav>()
                      ?? _cachedBottom.GetComponentInChildren<MainBottomNav>(true);
            if (navSafe != null) SafeAreaFitter.EnsureBottomOffset(navSafe.transform as RectTransform);
            if (!_bottomFontsDone)
            {
                GameFonts.ApplyToHierarchy(_cachedBottom);
                _bottomFontsDone = true;
            }
            var nav = _cachedBottom.GetComponent<MainBottomNav>()
                      ?? _cachedBottom.GetComponentInChildren<MainBottomNav>(true);
            if (nav == null)
                nav = _cachedBottom.gameObject.AddComponent<MainBottomNav>();
        }
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】主界面顶栏（金币 / 体力 / 邮件 / 设置那一条）整条显示或隐藏。
    /// 用途：角色界面不该出现主界面那条顶栏（主人原话「主界面的顶条跑到角色界面了」）。
    /// <para>⚠ 只切 activeSelf、不销毁：别的页 ShowPage 里 <see cref="RaiseSharedChrome"/> 会重新点亮，
    /// 所以离页时不还原也不会漏（本方法仍成对调用，断其他路径）。</para>
    /// ⚠ 节点真源与 <see cref="RaiseSharedChrome"/> **同一份缓存**（_cachedTop），别在别处再 Find 一个 TopBar。
    /// </summary>
    public static void SetTopBarVisible(Transform hallRoot, bool visible)
    {
        if (hallRoot == null) return;
        EnsureChromeCache(hallRoot);
        if (_cachedTop == null) return;
        if (_cachedTop.gameObject.activeSelf != visible)
            _cachedTop.gameObject.SetActive(visible);
    }

    /// <summary>
    /// 在独立界面根下确保有资源条：优先实例化 ResourceBar 预制体，否则从 sourceRoot 克隆 TopBar。
    /// <para>【2026-10-24 主人拍板】forceCloneTopBar=true 时跳过 ResourceBar 预制体、强制克隆主界面 TopBar ——
    /// ResourceBar.prefab 里没有钻石Panel（钻石列只在主界面顶条），升阶弹窗要金币+钻石两列就得克隆主界面那条。
    /// 默认 false，既有调用方行为不变。</para>
    /// </summary>
    public static Transform EnsureResourceBar(Transform host, Transform sourceRoot, bool forceCloneTopBar = false)
    {
        if (host == null) return null;

        Transform existing = host.Find("TopBar") ?? FindDeep(host, "TopBar") ?? FindDeep(host, "SharedResourceBar");
        if (existing != null)
        {
            SafeAreaFitter.EnsureTopOffset(existing as RectTransform);   // 刘海避让
            GameFonts.ApplyToHierarchy(existing);
            return existing;
        }

        if (!forceCloneTopBar)
        {
            GameObject prefab = Resources.Load<GameObject>(ResourceBarPrefabPath);
            if (prefab != null)
            {
                GameObject go = Object.Instantiate(prefab, host, false);
                go.name = "TopBar";
                StretchTop(go.GetComponent<RectTransform>());
                SafeAreaFitter.EnsureTopOffset(go.GetComponent<RectTransform>());   // 刘海避让
                GameFonts.ApplyToHierarchy(go.transform);
                return go.transform;
            }
        }

        Transform src = sourceRoot != null ? (FindDeep(sourceRoot, "TopBar")) : null;
        if (src == null && GuildHallUI.Instance != null)
            src = FindDeep(GuildHallUI.Instance.transform, "TopBar");
        if (src == null) return null;

        GameObject clone = Object.Instantiate(src.gameObject, host, false);
        clone.name = "TopBar";
        clone.SetActive(true);
        SafeAreaFitter.EnsureTopOffset(clone.GetComponent<RectTransform>());    // 刘海避让
        GameFonts.ApplyToHierarchy(clone.transform);
        return clone.transform;
    }

    /// <summary>
    /// 在独立界面根下确保有底部五入口：优先 MainBottomNav 预制体，否则从主界面克隆。
    /// </summary>
    public static MainBottomNav EnsureBottomNav(Transform host, Transform sourceRoot, MainNavTab selected)
    {
        if (host == null) return null;

        var existing = host.GetComponentInChildren<MainBottomNav>(true);
        if (existing != null)
        {
            existing.Initialize(selected);
            GameFonts.ApplyToHierarchy(existing.transform);
            return existing;
        }

        GameObject prefab = Resources.Load<GameObject>(BottomNavPrefabPath);
        Transform src = null;
        if (prefab == null)
        {
            src = sourceRoot != null ? FindOuterBottomNav(sourceRoot) : null;
            if (src == null && GuildHallUI.Instance != null)
                src = FindOuterBottomNav(GuildHallUI.Instance.transform);
        }

        GameObject go;
        if (prefab != null)
            go = Object.Instantiate(prefab, host, false);
        else if (src != null)
            go = Object.Instantiate(src.gameObject, host, false);
        else
            return null;

        go.name = "BottomNav";
        go.SetActive(true);
        var nav = go.GetComponent<MainBottomNav>() ?? go.GetComponentInChildren<MainBottomNav>(true);
        if (nav == null) nav = go.AddComponent<MainBottomNav>();
        nav.Initialize(selected);
        GameFonts.ApplyToHierarchy(go.transform);
        return nav;
    }

    static void StretchTop(RectTransform rt)
    {
        if (rt == null) return;
        // 保持主界面 TopBar 的锚点习惯：贴顶
        if (rt.anchorMax.y < 0.9f)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, 0f);
            rt.sizeDelta = new Vector2(0f, 120f);
        }
    }

    public static Transform FindOuterBottomNav(Transform root)
    {
        if (root == null) return null;
        // 优先带 MainBottomNav 的节点
        var nav = root.GetComponentInChildren<MainBottomNav>(true);
        if (nav != null)
        {
            Transform t = nav.transform;
            // 若组件挂在内层 BottomNav，外层也可能叫 BottomNav
            if (t.parent != null && t.parent.name == "BottomNav")
                return t.parent;
            return t;
        }
        return FindDeep(root, "BottomNav");
    }

    public static Transform FindDeep(Transform parent, string name)
    {
        // 2026-10-28 收敛：实现已统一到 UiFind/UiFactory 唯一真源，此处保留私有签名以免动调用点
        return UiFind.Deep(parent, name);
    }
}
