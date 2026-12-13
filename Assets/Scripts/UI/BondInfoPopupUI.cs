using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 战斗 HUD · 羁绊说明弹窗（2026-12-02，B2e）。
/// <para>从 <see cref="BondSkillBarUI"/> 的两个羁绊槽点开，只展示<b>当前这一局</b>羁绊的配方与被动/主动数值。</para>
/// <para>🔴 口径（方案 §2.3.1）：配方表是明牌，但弹窗是<b>被动看到的</b>——只讲"你现在这套是什么、加多少"，
/// 不摆三套配方总表、不说"这关该上哪套"。想研究搭配的玩家自己去羁绊页查；本弹窗不给答案。</para>
/// <para>数值真源 = <see cref="SquadBondDef"/> 的 PassiveText / ActiveText；配方中文只是显示映射，
/// 不新建第二套数值表。换人 / 离队导致配方变化时，开着弹窗会即时刷新。</para>
/// <para>不加预制体、不造美术：运行时建节点（同 B2c 羁绊槽的范式）。Canvas 走
/// <see cref="UICanvasSetup.ApplyPopup"/> 统一适配，随战斗场景销毁，不跨关残留。</para>
/// </summary>
public class BondInfoPopupUI : MonoBehaviour
{
    public static BondInfoPopupUI Instance { get; private set; }

    const float PanelW = 620f;
    const float PanelH = 460f;

    static readonly Color Ink = new Color(0.94f, 0.92f, 0.84f, 1f);
    static readonly Color Gold = new Color(1f, 0.84f, 0.32f, 1f);
    static readonly Color Muted = new Color(0.72f, 0.70f, 0.66f, 1f);
    static readonly Color PanelBg = new Color(0.10f, 0.10f, 0.14f, 0.96f);

    GameObject _root;
    Text _title;
    Text _recipe;
    Text _passive;
    Text _active;
    Text _note;
    /// <summary>避免每帧重写 Text；用 -1 保证首次必定填充。</summary>
    SquadBondId _shown = (SquadBondId)(-1);

    public static bool IsOpen
    {
        get { return Instance != null && Instance._root != null && Instance._root.activeSelf; }
    }

    public static void Show()
    {
        var ui = Ensure();
        if (ui == null) return;
        ui.Refresh();
        ui._root.SetActive(true);
    }

    public static void Toggle()
    {
        if (IsOpen) Close();
        else Show();
    }

    public static void Close()
    {
        if (Instance != null && Instance._root != null) Instance._root.SetActive(false);
    }

    public static void CloseIfOpen()
    {
        if (IsOpen) Close();
    }

    static BondInfoPopupUI Ensure()
    {
        if (Instance != null) return Instance;

        var go = new GameObject("BondInfoPopup", typeof(RectTransform), typeof(Canvas));
        // 075 层：高于战斗 HUD(950) 与抽奖面板(965)，低于撤离确认(980)/结算(990)
        UICanvasSetup.ApplyPopup(go.GetComponent<Canvas>(), GameConfig.UiSort.BondInfoPopup);
        return go.AddComponent<BondInfoPopupUI>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        Build();
        _root.SetActive(false);
    }

    // 与 SkillObtainPopupUI 同口径：剧情开播自动收起，别让说明窗压在剧情上
    void OnEnable()
    {
        if (Instance == this) StoryDirector.StoryStarted += CloseIfOpen;
    }

    void OnDisable()
    {
        if (Instance == this) StoryDirector.StoryStarted -= CloseIfOpen;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (!IsOpen) return;
        // 换队 / 佣兵阵亡导致配方重算时，弹窗内容跟着变（SquadBondRuntime 自带缓存失效）
        if (SquadBondRuntime.Combo != _shown) Refresh();
    }

    // ============================================================
    // 建树（全运行时，不依赖预制体）
    // ============================================================

    void Build()
    {
        UICanvasSetup.EnsureRootStretch(transform as RectTransform);

        _root = new GameObject("Root", typeof(RectTransform));
        _root.transform.SetParent(transform, false);
        Stretch(_root.GetComponent<RectTransform>());

        // 遮罩：点一下关窗（非模态提示，不逼玩家做决定）
        var dim = Node("Dim", _root.transform);
        var dimRt = dim.GetComponent<RectTransform>();
        Stretch(dimRt);
        var dimImg = dim.AddComponent<Image>();
        dimImg.color = new Color(0f, 0f, 0f, 0.55f);
        WireClose(dim.AddComponent<Button>(), dimImg);

        // 面板：raycastTarget 打开，阻断点面板穿透到遮罩
        var panel = Node("Panel", _root.transform);
        var panelRt = panel.GetComponent<RectTransform>();
        panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
        panelRt.pivot = new Vector2(0.5f, 0.5f);
        panelRt.sizeDelta = new Vector2(PanelW, PanelH);
        panelRt.anchoredPosition = Vector2.zero;
        var panelImg = panel.AddComponent<Image>();
        panelImg.color = PanelBg;
        panelImg.raycastTarget = true;

        _title = AddText(panel.transform, "Title", "", 30, Gold, 26f, 22f, PanelW - 100f, 42f, TextAnchor.MiddleLeft);
        AddRule(panel.transform, 66f);

        Head(panel.transform, "配方", 92f);
        _recipe = AddText(panel.transform, "Recipe", "", 23, Ink, 158f, 88f, PanelW - 184f, 40f, TextAnchor.MiddleLeft);

        Head(panel.transform, "被动", 166f);
        _passive = AddText(panel.transform, "Passive", "", 21, Ink, 118f, 162f, PanelW - 144f, 42f, TextAnchor.MiddleLeft);

        Head(panel.transform, "主动", 234f);
        _active = AddText(panel.transform, "Active", "", 21, Ink, 118f, 226f, PanelW - 144f, 64f, TextAnchor.UpperLeft);

        AddRule(panel.transform, 308f);
        _note = AddText(panel.transform, "Note", "", 17, Muted, 26f, 322f, PanelW - 52f, 116f, TextAnchor.UpperLeft);

        // 右上角关闭
        var close = Node("BtnClose", panel.transform);
        var closeRt = close.GetComponent<RectTransform>();
        closeRt.anchorMin = closeRt.anchorMax = new Vector2(1f, 1f);
        closeRt.pivot = new Vector2(1f, 1f);
        closeRt.sizeDelta = new Vector2(46f, 46f);
        closeRt.anchoredPosition = new Vector2(-12f, -12f);
        var closeImg = close.AddComponent<Image>();
        closeImg.color = new Color(0.20f, 0.18f, 0.22f, 1f);
        AddText(close.transform, "X", "×", 26, Ink, 0f, 0f, 46f, 46f, TextAnchor.MiddleCenter);
        WireClose(close.AddComponent<Button>(), closeImg);
    }

    static GameObject Node(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    void AddRule(Transform parent, float yTop)
    {
        var go = Node("Rule", parent);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.sizeDelta = new Vector2(PanelW - 52f, 2f);
        rt.anchoredPosition = new Vector2(26f, -yTop);
        var img = go.AddComponent<Image>();
        img.color = new Color(1f, 0.84f, 0.32f, 0.28f);
        img.raycastTarget = false;
    }

    void Head(Transform parent, string caption, float yTop)
    {
        AddText(parent, "Head_" + caption, caption, 20, Gold, 26f, yTop, 84f, 36f, TextAnchor.MiddleLeft);
    }

    Text AddText(Transform parent, string name, string value, int size, Color color,
        float x, float yTop, float w, float h, TextAnchor align)
    {
        var go = Node(name, parent);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = new Vector2(x, -yTop);

        var t = go.AddComponent<Text>();
        t.text = value;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var font = GameFonts.GetChinese();
        if (font != null) t.font = font;
        return t;
    }

    void WireClose(Button btn, Graphic target)
    {
        btn.transition = Selectable.Transition.None;
        btn.targetGraphic = target;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(Close);
    }

    // ============================================================
    // 填充（只从真源读，不新建数值）
    // ============================================================

    void Refresh()
    {
        var def = SquadBondRuntime.Def;
        _shown = SquadBondRuntime.Combo;
        if (_title == null) return;

        if (def == null)
        {
            _title.text = "羁绊 · 野队";
            _recipe.text = "未凑成配方（3 人职位组合未命中）";
            _passive.text = "无羁绊被动";
            _active.text = "无羁绊主动";
            _note.text = "野队不是废队：属性和技能搭对了，一样能过。\n换人或离队会重新判定羁绊。";
            return;
        }

        _title.text = "羁绊 · " + def.Name;
        _recipe.text = RecipeZh(def.Id);
        _passive.text = def.PassiveText;
        _active.text = def.ActiveText;
        _note.text = "配方只看职位，不看稀有度；白卡填位与传奇填位加成相同。\n换人或离队会重新判定羁绊。";
    }

    /// <summary>职位中文显示映射。只管文字，不改 <see cref="SquadBondDefs"/> 的任何数值或配方判定。</summary>
    static string RecipeZh(SquadBondId id)
    {
        switch (id)
        {
            case SquadBondId.AllRounder: return "剑盾 + 弓手 + 法系";
            case SquadBondId.Blades: return "狂战 x2 + 重武";
            case SquadBondId.Bulwark: return "剑盾 x2 + 法系";
            // 【2026-12-06】五套新组合（与 SquadBondDefs.Recipe 文案一一对应）
            case SquadBondId.WildBrawl: return "剑盾 + 狂战 + 法系";
            case SquadBondId.LongRange: return "弓手 + 法系 x2";
            case SquadBondId.Breach: return "狂战 + 弓手 + 重武";
            case SquadBondId.HeavyCharge: return "剑盾 x2 + 狂战";
            case SquadBondId.TwinArts: return "剑盾 + 法系 x2";
            default: return "无";
        }
    }
}
