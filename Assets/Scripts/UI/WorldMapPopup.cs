using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/// <summary>
/// 世界地图弹窗：点击地块后在该地块上显示「进入」按钮；点击进入后淡出并通知外部开战。
/// 点击地图四周空白处（未命中地块/地图区域）直接关闭弹窗（2026-10-20 主人要求）。
/// </summary>
public partial class WorldMapPopup : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IPointerUpHandler
{
    [System.Serializable]
    public class RegionDef
    {
        [Tooltip("内部章节号 1-8")]
        public int chapterId = 1;
        [Tooltip("显示名，空则取 GameConfig 地图名")]
        public string displayName;
        [Tooltip("地块在地图上的归一化位置（0-1）。留 (0,0) 则用内置默认布局")]
        public Vector2 normalizedPosition;
        [Tooltip("地块图标，空则显示数字")]
        public Sprite icon;
        [Tooltip("地块常态颜色（已解锁、未通关）")]
        public Color normalColor = new Color(0.20f, 0.24f, 0.30f, 0.82f);
        [Tooltip("地块选中颜色")]
        public Color selectedColor = new Color(0.35f, 0.55f, 0.35f, 0.95f);
        [Tooltip("地块已通关颜色（暗掉）")]
        public Color clearedColor = new Color(0.13f, 0.14f, 0.17f, 0.72f);
        [Tooltip("地块未解锁颜色（灰显）")]
        public Color lockedColor = new Color(0.32f, 0.32f, 0.32f, 0.55f);
    }

    public static WorldMapPopup Current { get; private set; }

    [Header("地图与标题")]
    public Image mapBackground;
    public Text titleText;
    public Text descText;
    public Sprite defaultMapSprite;

    [Header("地块配置（按世界地图 8 块区域配置）")]
    public RegionDef[] regions = new RegionDef[8];

    [Header("进入按钮")]
    public Button enterButton;
    public Text enterButtonText;

    [Header("选中高亮（美术可换成材质球）")]
    public Material highlightMaterial;

    [Header("运行时生成用（预制体可为空，代码兜底创建）")]
    public Transform regionRoot;

    const string PrefabResourcePath = "Prefabs/UI/WorldMapPopup";
    /// <summary>默认坐标按「参考世界地图」的地块分布，下标 = 章节号 - 1。</summary>
    static readonly Vector2[] DefaultRegionPositions =
    {
        new Vector2(0.50f, 0.22f), // 1 森林（底部中央）
        new Vector2(0.72f, 0.42f), // 2 亡灵（中右）
        new Vector2(0.30f, 0.38f), // 3 雨林（中左）
        new Vector2(0.52f, 0.52f), // 4 田野（正中）
        new Vector2(0.18f, 0.48f), // 5 海岸（左）
        new Vector2(0.25f, 0.65f), // 6 洞穴（左上）
        new Vector2(0.55f, 0.74f), // 7 熔岩（上中）
        new Vector2(0.50f, 0.90f), // 8 冰川（顶部）
    };

    /// <summary>与 GameConfig.ChapterMapNames 同序，下标 = 章节号 - 1。</summary>
    static readonly string[] DefaultRegionNames =
    {
        "暮影森林", "幽冥墓园", "翡翠秘境", "晨曦草原",
        "海岛遗迹", "巨岩深窟", "赤焰炼狱", "永霜雪境"
    };

    Action<int> _onEnterChapter;
    List<int> _availableChapters = new List<int>();
    RegionSlot[] _slots;
    int _selectedChapter;
    bool _entering;
    /// <summary>打开地图时带进来的难度（2026-10-24 主人拍板「难度逐章解锁」：地块按该难度过滤灰锁）。</summary>
    int _difficulty;
    /// <summary>打开地图时带进来的「该难度下应推进的章」（挂头像+箭头标识；0 = 不显示）。</summary>
    int _currentChapter;

    // ============================================================
    // 地图拖拽 / 缩放（单指拖动、双指捏合、鼠标滚轮）
    // ============================================================

    [Header("地图缩放范围（1 = 原始大小，稍微放大即可）")]
    public float mapMinZoom = 1f;
    public float mapMaxZoom = 1.5f;

    /// <summary>运行时容器：包住地图背景 + 地块根，整体平移/缩放；预制体结构不动。</summary>
    RectTransform _mapContent;
    /// <summary>底部「点击四周空白处关闭」提示（运行时生成，不进预制体）。</summary>
    Text _closeHint;
    /// <summary>根节点按下位置（点空白关闭用）：按下/抬起没移动才算一次「点四周」。</summary>
    Vector2 _pressPos;
    bool _pressValid;
    float _mapZoom = 1f;
    Vector2 _panLast;
    bool _panLastValid;
    float _panMoved;
    bool _pinchActive;
    float _pinchPrevDist;
    Vector2 _pinchPrevMid;
    float _lastPanTime = -10f;
    /// <summary>拖动/捏合后的短时间内吞掉地块点击，避免拖完地图误选区域。</summary>
    const float PanClickSuppressSeconds = 0.2f;
    /// <summary>手指移动超过该像素才认定为拖动（过滤点击时的抖动）。</summary>
    const float PanStartPixels = 12f;

    // ============================================================
    // 公共 API
    // ============================================================

    /// <summary>
    /// 强制弹出世界地图。onEnterChapter(chapterId) 在玩家点击「进入」后调用。
    /// 【2026-10-24 主人拍板】difficulty = 冒险页当前选的难度（地块按它过滤灰锁）；
    /// currentChapter = 该难度下应推进的章（挂玩家头像+箭头标识，0 = 不挂）。
    /// </summary>
    public static WorldMapPopup Show(Action<int> onEnterChapter, int difficulty = 0, int currentChapter = 0)
    {
        if (Current != null)
        {
            Current.gameObject.SetActive(true);
            Current._onEnterChapter = onEnterChapter;
            Current._difficulty = Mathf.Clamp(difficulty, 0, 2);
            Current._currentChapter = currentChapter;
            Current.RefreshAvailability();
            Current.ShowInternal();
            return Current;
        }

        GameObject root = null;
        var prefab = Resources.Load<GameObject>(PrefabResourcePath);
        if (prefab != null)
        {
            root = Instantiate(prefab);
            root.name = "WorldMapPopup";
        }
        else
        {
            root = new GameObject("WorldMapPopup", typeof(RectTransform));
            var popup = root.AddComponent<WorldMapPopup>();
            popup.BuildHierarchyForPrefab();
        }

        var canvas = root.GetComponent<Canvas>() ?? root.GetComponentInChildren<Canvas>(true);
        if (canvas != null)
        {
            canvas.overrideSorting = true;
            canvas.sortingOrder = GameConfig.UiSort.TownPopup;
        }

        var instance = root.GetComponent<WorldMapPopup>();
        if (instance == null) instance = root.AddComponent<WorldMapPopup>();
        instance._onEnterChapter = onEnterChapter;
        instance._difficulty = Mathf.Clamp(difficulty, 0, 2);
        instance._currentChapter = currentChapter;
        Current = instance;
        instance.RefreshAvailability();
        instance.ShowInternal();
        return instance;
    }

    public static void EnsureDestroyed()
    {
        if (Current != null && Current.gameObject != null)
            Destroy(Current.gameObject);
        Current = null;
    }

    // ============================================================
    // 生命周期
    // ============================================================

    void Awake()
    {
        Current = this;
        EnsureDefaults();
    }

    void OnDestroy()
    {
        if (Current == this) Current = null;
    }

    void EnsureDefaults()
    {
        // 注意：字段初始化只建了 8 个空槽，必须逐格补齐，否则 BuildRegionSlots 会空引用
        if (regions == null || regions.Length != 8)
            regions = new RegionDef[8];

        for (int i = 0; i < 8; i++)
        {
            if (regions[i] == null) regions[i] = new RegionDef();
            var d = regions[i];
            if (d.chapterId != i + 1) d.chapterId = i + 1;
            if (string.IsNullOrEmpty(d.displayName)) d.displayName = DefaultRegionNames[i];
            if (d.normalizedPosition == Vector2.zero) d.normalizedPosition = DefaultRegionPositions[i];
        }
    }

    // ============================================================
    // 显示 / 隐藏
    // ============================================================

    void ShowInternal()
    {
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        ResolveRegionRoot();
        ResolveStaticRefs();
        EnsureMapViewContent();
        EnsureCloseHint();
        ResetMapView();
        _selectedChapter = 0;
        _entering = false;
        _pressValid = false;
        if (enterButton != null)
            enterButton.gameObject.SetActive(false);
        // 渐显协程可能被上次关闭杀在半程：重开先把地块透明度复原，新解锁的由动效协程重新接管
        if (_slots != null)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                var s = _slots[i];
                if (s == null || s.root == null) continue;
                var cg = s.root.GetComponent<CanvasGroup>();
                if (cg != null) cg.alpha = 1f;
            }
        }
        RefreshRegions();
        PlayNewUnlockFxIfNeeded();
        UiPopupIntro.Play(gameObject);
    }

    /// <summary>每次打开恢复原始缩放和位置，避免上次的拖动/缩放状态残留。</summary>
    void ResetMapView()
    {
        if (_mapContent == null) return;
        _mapZoom = 1f;
        _mapContent.localScale = Vector3.one;
        _mapContent.anchoredPosition = Vector2.zero;
        _pinchActive = false;
        _panLastValid = false;
        _panMoved = 0f;
    }

    /// <summary>
    /// 地块根（regionRoot）唯一出口。
    /// 2026-10-20：实测预制体根节点上的 WorldMapPopup 组件已被引擎清掉（历史 56 字符 guid 修复后
    /// 判为 Missing Script），运行时只能 AddComponent 补一个字段全空的组件 → regionRoot 为 null →
    /// BuildRegionSlots 直接 return、_slots 保持 null → RefreshRegions 抛 NRE。
    /// 这里按名字把预制体里现成的 Regions 节点找回来，找不到就 LogError（fail closed，不静默）。
    /// 必须在 EnsureMapViewContent 之前执行，否则地块不会被收进可拖动/缩放的 MapViewContent。
    /// </summary>
    void ResolveRegionRoot()
    {
        if (regionRoot != null) return;
        var found = FindChildRecursive(transform, "Regions");
        if (found == null)
        {
            Debug.LogError("[WorldMapPopup] 找不到地块根节点 Regions：请给预制体根节点补挂 WorldMapPopup 组件，"
                + "并把 Region Root 拖到 Regions 节点上。", this);
            return;
        }
        regionRoot = found;
    }

    /// <summary>
    /// 静态引用（地图背景/标题/描述）唯一出口：预制体没挂 WorldMapPopup 组件时按名字找回。
    /// 2026-10-20 主人截图实证：mapBackground 不绑的话，EnsureMapViewContent 会把 MapViewContent
    /// 插到 index 0，背景留在根节点压在它上面 → 8 个地块全被背景盖住（地图只见背景不见地块）。
    /// </summary>
    void ResolveStaticRefs()
    {
        if (mapBackground == null)
        {
            var bg = FindChildRecursive(transform, "MapBackground");
            if (bg != null) mapBackground = bg.GetComponent<Image>();
            else Debug.LogError("[WorldMapPopup] 找不到 MapBackground 节点，地块会被背景盖住。", this);
        }
        if (titleText == null)
        {
            var t = FindChildRecursive(transform, "Title");
            if (t != null) titleText = t.GetComponent<Text>();
        }
        if (descText == null)
        {
            var d = FindChildRecursive(transform, "Desc");
            if (d != null) descText = d.GetComponent<Text>();
        }
    }

    static Transform FindChildRecursive(Transform parent, string name)
    {
        var direct = parent.Find(name);
        if (direct != null) return direct;
        for (int i = 0; i < parent.childCount; i++)
        {
            var hit = FindChildRecursive(parent.GetChild(i), name);
            if (hit != null) return hit;
        }
        return null;
    }

    /// <summary>
    /// 建一个运行时容器，把地图背景和地块根包进去整体拖拽/缩放。
    /// 只动层级不动预制体资产，标题/描述仍留在弹窗根节点上不跟着动。
    /// </summary>
    void EnsureMapViewContent()
    {
        if (_mapContent != null) return;
        var rootRt = transform as RectTransform;
        var go = new GameObject("MapViewContent", typeof(RectTransform));
        var rt = go.transform as RectTransform;
        rt.SetParent(rootRt, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.localScale = Vector3.one;
        // 占住地图背景原来的层级位置，保证标题/描述仍压在地图上面
        int index = mapBackground != null ? mapBackground.transform.GetSiblingIndex() : 0;
        rt.SetSiblingIndex(index);
        if (mapBackground != null) mapBackground.transform.SetParent(rt, false);
        if (regionRoot != null) regionRoot.SetParent(rt, false);
        _mapContent = rt;
    }

    // ============================================================
    // 点四周空白关闭（2026-10-20 主人要求）
    // 原理：MapBackground 全屏铺满但本身没有任何事件处理器，射线命中后会
    // 一路冒泡到弹窗根节点；地块 / 进入按钮带 Button（自带处理器）会拦住事件，
    // 不会冒泡到根。所以根节点收到的点击 = 没点中任何地块 = 点四周 → 关闭。
    // ============================================================

    public void OnPointerDown(PointerEventData eventData)
    {
        _pressPos = eventData.position;
        _pressValid = true;
    }

    /// <summary>底部关闭提示（2026-10-20 主人要求）：运行时生成，挂弹窗根节点不跟地图拖动。</summary>
    void EnsureCloseHint()
    {
        if (_closeHint != null) return;
        var go = new GameObject("CloseHint", typeof(RectTransform), typeof(Text));
        var rt = go.transform as RectTransform;
        rt.SetParent(transform, false);
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 12f);
        rt.sizeDelta = new Vector2(420f, 34f);
        _closeHint = go.GetComponent<Text>();
        _closeHint.text = "点击四周空白处关闭";
        _closeHint.alignment = TextAnchor.MiddleCenter;
        _closeHint.fontSize = 22;
        _closeHint.color = new Color(1f, 0.95f, 0.85f, 0.6f);
        _closeHint.raycastTarget = false; // 不吃射线：点在提示文字上照样走「点四周关闭」
        GameFonts.ApplyToHierarchy(go.transform);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!_pressValid) return;
        _pressValid = false;
        if (_entering) return;
        // 按下和抬起位置差超过点击抖动阈值 → 是拖图/缩放松手，不关闭
        if (((Vector2)eventData.position - _pressPos).sqrMagnitude >
            PanStartPixels * PanStartPixels) return;
        if (IsRecentPan()) return; // 刚拖完地图松手，吞掉这次误触
        if (IsPressInsideAnyRegion(_pressPos)) return; // 点在地块 bounding box 内不关
        Hide();
    }

    /// <summary>按下点是否落在任一地块的矩形内（地块上的名字/锁图标没有 Button，
    /// 点击会冒泡到根节点，靠这里挡住，避免点地块文字误关地图）。</summary>
    bool IsPressInsideAnyRegion(Vector2 screenPos)
    {
        if (_slots == null) return false;
        var cam = GetPopupCamera();
        for (int i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i];
            if (slot == null || slot.root == null) continue;
            var rt = slot.root.transform as RectTransform;
            if (rt != null && RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, cam))
                return true;
        }
        return false;
    }

    public void Hide()
    {
        gameObject.SetActive(false);
    }

    // ============================================================
    // 可用章节
    // ============================================================

    void RefreshAvailability()
    {
        // 【2026-10-21 拍板】老存档补掷入口：开世界地图时若 chosenBranch==0 且已通关第 1 章，补掷一次
        // （EnsureForkRoll 内部幂等，绝不重复掷；取不到 data 传 null 由函数内部兜底）。
        ChapterRouteTable.EnsureForkRoll(SaveSystem.Instance?.Data);
        // 【2026-11-05 建议修】难度模式下 base 集合也走难度自己的可选篇（不再用普通 AvailableChapters 再叠加难度过滤）：
        // 普通难度两套口径本来就等价；困难/噩梦必须按该难度进度单独出集合。
        _availableChapters = _difficulty > 0
            ? ChapterRouteTable.AvailableChaptersAtDiff(_difficulty, SaveSystem.Instance?.Data)
            : ChapterRouteTable.AvailableChapters(SaveSystem.Instance?.Data);
        if (_availableChapters == null) _availableChapters = new List<int>();
        if (_availableChapters.Count == 0) _availableChapters.Add(1);
    }

    /// <summary>路线表口径可进（不看难度）。</summary>
    bool IsRouteUnlocked(int chapterId)
    {
        return _availableChapters.Contains(chapterId);
    }

    /// <summary>
    /// 该章在当前难度下可进（2026-10-24 主人拍板「难度逐章解锁」：上一章该难度没通 → 该章地块灰锁）。
    /// </summary>
    bool IsUnlocked(int chapterId)
    {
        return IsRouteUnlocked(chapterId)
            && ChapterRouteTable.CanEnterAtDiff(chapterId, _difficulty, SaveSystem.Instance?.Data);
    }

    /// <summary>该章是否已通关（通关的地块要暗掉）。普通难度沿用旧口径，困难/噩梦按难度记录查。</summary>
    bool IsClearedAtDiff(int chapterId)
    {
        if (_difficulty > 0)
        {
            var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
            return data != null && data.HasClearedChapterAtDiff(chapterId, _difficulty);
        }
        return IsCleared(chapterId);
    }

    /// <summary>该章是否已通关（任意难度口径，普通难度地块暗显用）。
    /// 【2026-11-05 主人拍板】只认「已解锁集合」——已解锁即视为通关展示，不回退。
    /// 🔴 已删除 chapterClearCounts(clearCount&gt;0) 兜底：B2 起它记的是「大关通关次数」，
    /// 只通 4 座大关的第 1 篇会被误判「整章已通关」（误标来源，彻底删除）。</summary>
    static bool IsCleared(int chapterId)
    {
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null) return false;
        return data.HasClearedChapter(chapterId);
    }

    // ============================================================
    // 新区域解锁动效（2026-10-19 主人要求）
    // ============================================================

    /// <summary>已播过解锁动效的最大章节号（PlayerPrefs 记档），避免每次打开地图都重复播。</summary>
    const string SeenUnlockKey = "worldmap.seen.maxchapter";

    /// <summary>
    /// 已在世界地图上看到过开启的最大章节号（开图时 PlayNewUnlockFxIfNeeded 记档，没开过图 = 只有第 1 章）。
    /// 【2026-10-24 主人拍板】冒险页手动翻章（滑屏/箭头）只能滑到看过的章，查询唯一出口用这个。
    /// </summary>
    public static int MaxSeenChapterId() => PlayerPrefs.GetInt(SeenUnlockKey, 1);

    /// <summary>
    /// 打开世界地图时，若有比"已播过"更新的解锁地块：渐显 + 脉冲放大一下 + 飘字提示，
    /// 然后记档，下次打开不再播。典型场景：通关第一章后第一次开图，幽冥墓园渐显亮起并浮现地名。
    /// </summary>
    void PlayNewUnlockFxIfNeeded()
    {
        int seen = PlayerPrefs.GetInt(SeenUnlockKey, 1);
        int maxSeen = seen;
        var newNames = new List<string>();
        for (int i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i];
            if (slot == null || slot.root == null) continue;
            if (!IsUnlocked(slot.chapterId)) continue;
            if (slot.chapterId <= seen) continue;
            if (slot.chapterId > maxSeen) maxSeen = slot.chapterId;
            var rt = slot.root.transform as RectTransform;
            if (rt != null) StartCoroutine(CoUnlockReveal(rt));
            newNames.Add(slot.def != null && !string.IsNullOrEmpty(slot.def.displayName)
                ? slot.def.displayName
                : GameConfig.GetChapterMapName(slot.chapterId));
        }
        if (newNames.Count > 0)
            UIManager.Instance?.ShowToast("解锁新区域：" + string.Join("、", newNames.ToArray()));
        if (maxSeen > seen)
        {
            PlayerPrefs.SetInt(SeenUnlockKey, maxSeen);
            PlayerPrefs.Save();
        }
    }

    /// <summary>
    /// 新解锁地块渐显（2026-10-24 主人要求「第二章渐变到开始并出现地名」）：
    /// 透明→实 0.6s，脉冲放大节奏并入其中；地名（地块名牌/标题）随地块一起浮现。
    /// </summary>
    IEnumerator CoUnlockReveal(Transform t)
    {
        if (t == null) yield break;
        var cg = t.GetComponent<CanvasGroup>();
        if (cg == null) cg = t.gameObject.AddComponent<CanvasGroup>();
        Vector3 baseScale = t.localScale;
        float dur = 0.6f;
        float elapsed = 0f;
        while (elapsed < dur)
        {
            elapsed += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(elapsed / dur);
            cg.alpha = k;
            t.localScale = baseScale * (1f + Mathf.Sin(k * Mathf.PI) * 0.25f);
            yield return null;
        }
        cg.alpha = 1f;
        t.localScale = baseScale;
    }

    // ============================================================
    // 当前章标识（2026-10-24 主人拍板）：玩家头像 + 箭头，钉在该难度下应推进章的地块上方；
    // 切难度后重开地图按新难度的当前章落点。
    // ============================================================

    RectTransform _curMarker;

    void EnsureCurrentChapterMarker()
    {
        Transform target = null;
        if (_currentChapter >= 1 && _slots != null)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i] != null && _slots[i].chapterId == _currentChapter)
                {
                    target = _slots[i].root.transform;
                    break;
                }
            }
        }
        if (target == null)
        {
            if (_curMarker != null && _curMarker.gameObject.activeSelf)
                _curMarker.gameObject.SetActive(false);
            return;
        }
        if (_curMarker == null)
        {
            var avatar = CharacterRegistry.LoadPlayerIcon();
            if (avatar == null) return;   // 缺真值不兜底，LogError 已在加载出口打过
            var go = new GameObject("当前章标识", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            // 头像
            var avatarGo = new GameObject("头像", typeof(RectTransform), typeof(Image));
            var art = (RectTransform)avatarGo.transform;
            art.SetParent(rt, false);
            art.anchorMin = art.anchorMax = new Vector2(0.5f, 1f);
            art.pivot = new Vector2(0.5f, 1f);
            art.anchoredPosition = Vector2.zero;
            art.sizeDelta = new Vector2(56f, 56f);
            var aImg = avatarGo.GetComponent<Image>();
            aImg.sprite = avatar;
            aImg.raycastTarget = false;
            aImg.preserveAspect = true;
            // 箭头（指向下方地块）
            var arrowGo = new GameObject("箭头", typeof(RectTransform), typeof(Text));
            var arrRt = (RectTransform)arrowGo.transform;
            arrRt.SetParent(rt, false);
            arrRt.anchorMin = arrRt.anchorMax = new Vector2(0.5f, 1f);
            arrRt.pivot = new Vector2(0.5f, 1f);
            arrRt.anchoredPosition = new Vector2(0f, -52f);
            arrRt.sizeDelta = new Vector2(40f, 30f);
            var aTxt = arrowGo.GetComponent<Text>();
            aTxt.text = "▼";
            aTxt.fontSize = 26;
            aTxt.alignment = TextAnchor.MiddleCenter;
            aTxt.color = new Color(1f, 0.92f, 0.5f, 1f);
            aTxt.raycastTarget = false;
            aTxt.font = GameFonts.GetChinese();
            _curMarker = rt;
            GameFonts.ApplyToHierarchy(rt);
        }
        if (_curMarker.parent != target)
            _curMarker.SetParent(target, false);
        _curMarker.anchorMin = _curMarker.anchorMax = new Vector2(0.5f, 1f);
        _curMarker.pivot = new Vector2(0.5f, 0f);
        _curMarker.anchoredPosition = new Vector2(0f, 4f);
        _curMarker.localScale = Vector3.one;
        if (!_curMarker.gameObject.activeSelf)
            _curMarker.gameObject.SetActive(true);
        _curMarker.SetAsLastSibling();
    }

    // ============================================================
    // 区域按钮刷新
    // ============================================================

    void RefreshRegions()
    {
        if (_slots == null || _slots.Length == 0) BindOrBuildSlots();
        if (_slots == null)
        {
            Debug.LogError("[WorldMapPopup] 地块槽位生成失败（regionRoot 为空？），地图本次不刷新。", this);
            return;
        }
        bool sharedEnterUsed = false;
        for (int i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i];
            if (slot == null || slot.root == null) continue;
            bool routeOk = IsRouteUnlocked(slot.chapterId);
            // 难度灰锁：路线通了但该难度上一章没通（2026-10-24 主人拍板）
            bool diffLocked = routeOk && !ChapterRouteTable.CanEnterAtDiff(slot.chapterId, _difficulty, SaveSystem.Instance?.Data);
            bool unlocked = routeOk && !diffLocked;
            bool selected = slot.chapterId == _selectedChapter;

            var visualT = slot.visual != null ? slot.visual : slot.root;
            var btn = visualT.GetComponent<Button>();
            // 【2026-10-24 主人拍板】已通关章仍可点（选章回冒险页重打该难度）；只有未解锁/难度灰锁不可进
            if (btn != null) btn.interactable = unlocked;

            // 难度灰锁地块压灰（路线锁的「未解锁暗显」仍归美术底图管，代码不染）
            var img = visualT.GetComponent<Image>();
            if (img != null)
            {
                if (!slot.baseColorCached) { slot.baseColor = img.color; slot.baseColorCached = true; }
                img.color = diffLocked && slot.def != null ? slot.def.lockedColor : slot.baseColor;
            }

            // 地块本体显隐必须由代码接管（2026-10-24 修复「岛屿只剩一个」）：预制体里 Region_2~8 的
            // 内层地块本体就是按「未解锁态」存的（inactive），代码不管的话永远只有第 1 章可见。
            // 口径：路线已开（含难度灰锁）→ 显示本体与名牌（灰锁压灰由上面 lockedColor 负责）；
            //       路线未开 → 隐藏（点不到，与美术存的未解锁态一致）。
            var visualGo = slot.visual != null ? slot.visual : (slot.root != null ? slot.root : null);
            if (visualGo != null && visualGo.activeSelf != routeOk)
                visualGo.SetActive(routeOk);
            if (slot.nameRoot != null)
                slot.nameRoot.SetActive(routeOk);
            if (slot.lockRoot != null)
                slot.lockRoot.SetActive(!unlocked);
            if (slot.highlight != null)
                slot.highlight.SetActive(selected);

            // 「进入」按钮：优先用地块自带的那颗，没有才把共享的那颗挪过来
            if (slot.enterButton != null)
            {
                slot.enterButton.gameObject.SetActive(selected && unlocked);
            }
            else if (selected && unlocked)
            {
                MoveEnterButtonTo(slot.root.transform as RectTransform);
                sharedEnterUsed = true;
            }
        }

        if (!sharedEnterUsed && enterButton != null)
            enterButton.gameObject.SetActive(false);

        if (titleText != null)
        {
            if (_selectedChapter > 0)
                titleText.text = GameConfig.GetChapterMapName(_selectedChapter);
            else
                titleText.text = "选择冒险区域";
        }

        if (descText != null)
        {
            // 复用叙事 V2.0 的章节开场文案，避免和战斗内 ChapterSplash 两套文案不同步
            string intro = _selectedChapter > 0 ? ChapterStoryBeats.OpeningLine(_selectedChapter) : null;
            descText.text = string.IsNullOrEmpty(intro)
                ? "点击地图上的区域，选择你要前往的地方。"
                : intro;
        }

        // 当前章标识（玩家头像+箭头，2026-10-24 主人拍板）
        EnsureCurrentChapterMarker();
    }

    // ============================================================
    // 地块点击
    // ============================================================

    void OnRegionClicked(int index)
    {
        if (_entering) return;
        if (IsRecentPan()) return; // 刚拖完地图，吞掉这次误触
        if (_slots == null || index < 0 || index >= _slots.Length) return;
        var slot = _slots[index];
        // 【2026-10-24 主人拍板】路线未开 → 原提示；难度灰锁 → 统一提示；已通关章不再拦（回冒险页重打）
        if (!IsRouteUnlocked(slot.chapterId))
        {
            UIManager.Instance?.ShowToast("通关当前区域后开启");
            return;
        }
        if (!ChapterRouteTable.CanEnterAtDiff(slot.chapterId, _difficulty, SaveSystem.Instance?.Data))
        {
            UIManager.Instance?.ShowToast(ChapterRouteTable.DiffChapterLockHint);
            return;
        }

        _selectedChapter = slot.chapterId;
        RefreshRegions();
        MoveEnterButtonTo(slot.root.transform as RectTransform);
    }

    void MoveEnterButtonTo(RectTransform target)
    {
        if (enterButton == null || target == null) return;
        var ert = enterButton.transform as RectTransform;
        ert.SetParent(target, false);
        ert.anchorMin = new Vector2(0.5f, 1f);
        ert.anchorMax = new Vector2(0.5f, 1f);
        ert.pivot = new Vector2(0.5f, 0f);
        ert.anchoredPosition = new Vector2(0, 12f);
        ert.sizeDelta = new Vector2(120f, 52f);
        ert.localScale = Vector3.one;
        enterButton.gameObject.SetActive(true);
        enterButton.transform.SetAsLastSibling();
    }

    void OnEnterClicked()
    {
        if (_entering) return;
        if (IsRecentPan()) return; // 刚拖完地图松手压在按钮上，不算点击
        if (_selectedChapter < 1) return;
        _entering = true;

        // 黑屏由外部切场景流程负责（GameSceneManager.LoadBattleScene -> LoadingOverlay）
        // 这里先隐藏弹窗并回调，保证玩家不会在选职业/Loading 时仍看到地图
        Hide();
        _onEnterChapter?.Invoke(_selectedChapter);
    }



    // ============================================================
    // 内部数据结构
    // ============================================================

    class RegionSlot
    {
        public RegionDef def;
        public int chapterId;
        public GameObject root;
        /// <summary>真正带 Image 的节点（外层 Region_X 常常只是空容器，图在同名的内层子节点上）。</summary>
        public GameObject visual;
        public GameObject highlight;
        public GameObject lockRoot;
        /// <summary>名字底框（预制体里叫 bg），解锁才显示。</summary>
        public GameObject nameRoot;
        /// <summary>该地块自己的「进入」按钮（美术在每个 Region_X 下各放了一个）。为空则回退到共享按钮。</summary>
        public Button enterButton;
        /// <summary>地块本体底色缓存（难度灰锁压灰用，恢复要回原色；2026-10-24）。</summary>
        public Color baseColor = Color.white;
        public bool baseColorCached;
    }
}
