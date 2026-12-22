using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 技能选择弹层（参考 Art/UI/Character/skill_select_reference.png）。
/// 9 个技能格 + 说明；由角色页右侧「技能」或左侧独立按钮打开。
/// </summary>
public class SkillSelectUI : MonoBehaviour
{
    /// <summary>【2026-11-08 主人拍板】9 格 = 全部玩家技能，按稀有度从低到高排。</summary>
    public const int MaxSkills = PlayerSkillDefs.TownSelectCount;

    public static SkillSelectUI Instance { get; private set; }

    public Button closeButton;
    public Text titleText;
    public Text descText;
    public Button[] skillButtons = new Button[MaxSkills];
    public Image[] skillIcons = new Image[MaxSkills];
    public Text[] skillNames = new Text[MaxSkills];
    public GameObject[] selectedMarks = new GameObject[MaxSkills];

    public Action<int> onSkillSelected;
    public Action onClosed;

    int _selected = 0;
    bool _wired;

    /// <summary>
    /// 【2026-12-21 主人拍板改版】每格「下方」的独立上阵按钮（运行时建，不动预制体几何）。
    /// 未解锁 → 禁用态「未解锁」；未上阵 → 「上阵」白字；已上阵 → 「撤下」金字。
    /// 点按钮 = 点格子（同一 <see cref="OnSlotClicked"/> 出口）。
    /// </summary>
    Button[] _carryButtons;

    /// <summary>竖屏自适应总开关：关掉则完全不介入，几何保持预制体（主人手调）原样。</summary>
    public bool enableFit = true;

    bool _fitCaptured;

    /// <summary>防递归守卫：改 rect 会触发 OnRectTransformDimensionsChange，避免重入。</summary>
    bool _applying;

    /// <summary>预制体基准几何快照。主人的几何不许覆盖，这里只做兜底：一切适配都从 base 重算，非瘦屏必须完整还原。</summary>
    struct FitBase
    {
        public Vector2 anchorMin;
        public Vector2 anchorMax;
        public Vector2 pivot;
        public Vector2 sizeDelta;
        public Vector2 anchoredPosition;
    }

    FitBase _dimBase;
    FitBase _panelBase;
    FitBase _skillsBase;

    // Skills 上 GridLayoutGroup 的基准（cellSize 只允许缩小，绝不允许放大）
    Vector2 _gridCellSize;
    Vector2 _gridSpacing;
    RectOffset _gridPadding;
    GridLayoutGroup.Constraint _gridConstraint;
    int _gridConstraintCount;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        EnsureArrays();
        if (closeButton == null || skillButtons[0] == null) AutoBind();
        Wire();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void Show(int selectIndex = -1)
    {
        EnsureArrays();
        if (closeButton == null || skillButtons[0] == null) AutoBind();
        if (EnsureSlots()) _wired = false;   // 新补的格子必须再走一次 Wire() 这一处单一出口
        Wire();
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        EnsureVisible();
        ApplyFit();
        RebuildSlotOrder();
        RefreshSlots();
        if (selectIndex < 0)
        {
            // 【2026-12-13】预览默认落在「第一槽上阵技能」（CarriedSkills 唯一真源）；
            // 没有上阵技能时回退旧字段，再兜底第 0 格。
            var carried = CarriedSkills.Ids();
            string picked = carried.Count > 0 ? carried[0] : SaveSystem.Instance?.Data?.selectedPlayerSkillId;
            selectIndex = PlayerSkillDefs.IndexOf(PlayerSkillDefs.ResolveRealSkillId(picked));
        }
        // 2026-11-05 主人拍板：弹窗按稀有度从低到高排 —— 传入/存档里的 All 下标先换算成槽位再选中。
        int slot = selectIndex >= 0 ? SlotOfAllIndex(selectIndex) : 0;
        Select(Mathf.Clamp(slot, 0, MaxSkills - 1), persist: false);
    }

    public void Hide()
    {
        gameObject.SetActive(false);
        onClosed?.Invoke();
    }

    public void Select(int index)
    {
        Select(index, persist: false);
    }

    /// <summary>
    /// 只更新「详情预览」（把 _selected 指到该格）。持久化已改由 <see cref="OnSlotClicked"/> 走
    /// <see cref="CarriedSkills"/>（上阵/取消），本方法不再写存档 —— persist 参数保留只为不改调用点。
    /// 【2026-12-22】主人把 DescText 在预制体里停用（界面初始只露图标+名字）—— 本方法只在
    /// 节点已激活时填字，「点一下才显示技能信息」的激活由 <see cref="ShowDetail"/> 负责。
    /// </summary>
    public void Select(int index, bool persist)
    {
        index = Mathf.Clamp(index, 0, MaxSkills - 1);
        var def = DefOfSlot(index);
        if (def == null) return;

        _selected = index;
        if (descText != null && descText.gameObject.activeSelf)
            descText.text = BuildDetailText(def);
    }

    /// <summary>
    /// 【2026-12-22 主人口径】点击技能 → 激活并填充详情区（预制体里 DescText 是停用态，
    /// 初始界面只显示图标和名字；点了才出技能信息）。
    /// </summary>
    void ShowDetail(PlayerSkillDefs.Def def)
    {
        if (descText == null || def == null) return;
        descText.gameObject.SetActive(true);
        descText.text = BuildDetailText(def);
    }

    /// <summary>
    /// 技能详情 + 上阵状态。未解锁显示解锁提示（不带操作指引）。
    /// 2026-12-13 主人拍板：点格子 = 上阵/取消，最多 2 个。
    /// </summary>
    string BuildDetailText(PlayerSkillDefs.Def def)
    {
        if (def == null) return "";
        var data = SaveSystem.Instance?.Data;
        if (!PlayerSkillDefs.IsUnlocked(def, data))
            return PlayerSkillDefs.FormatUnlockHint(def);

        string state = CarriedSkills.IsCarried(def.id)
            ? "【已上阵】点一下撤下"
            : (CarriedSkills.IsFull ? $"【最多上阵 {CarriedSkills.MaxCarried} 个】先取消一个" : "【未上阵】点一下上阵");
        return PlayerSkillDefs.FormatDetail(def) + "\n" + state;
    }

    /// <summary>
    /// 【2026-12-22 主人口径改版】点格子 = <b>看技能信息</b>（含未解锁弹购买框），<b>不再切换上阵</b> ——
    /// 上阵 / 撤下走格子下方的独立按钮（<see cref="OnCarryClicked"/>）。
    /// 旧设计「点格子即切换」会让点开详情把已上阵技能的框点掉（主人报「加血技能没框了」）。
    /// </summary>
    void OnSlotClicked(int index)
    {
        index = Mathf.Clamp(index, 0, MaxSkills - 1);
        var def = DefOfSlot(index);
        if (def == null) return;

        _selected = index;
        var data = SaveSystem.Instance?.Data;

        // 未解锁：购买通道。弹通用确认框（复用默认弹窗皮），成功后重排 + 刷新，该格转「上阵」。
        if (!PlayerSkillDefs.IsUnlocked(def, data))
        {
            ShowDetail(def);   // 点锁格也出技能信息（解锁提示）+ 弹购买框
            // 【2026-12-21】点锁格不许「亮」：点击路径强制重断言锁定态视觉（压灰 + 锁图 + 禁用按钮）。
            RefreshSlotVisual(index, def, unlocked: false);
            SkillUnlockPopup.Show(def, () =>
            {
                RebuildSlotOrder();   // 解锁后要并入「已解锁段」并重排
                RefreshSlots();
                int slot = SlotOfAllIndex(PlayerSkillDefs.IndexOf(def.id));
                _selected = slot;
                Select(slot);
                onSkillSelected?.Invoke(slot);
            });
            return;
        }

        ShowDetail(def);
        RefreshSlotVisual(index, def, unlocked: true);
        onSkillSelected?.Invoke(index);
    }

    /// <summary>
    /// 格子下方「上阵 / 撤下」按钮的出口（2026-12-22 主人口径：切换只走按钮，不走点格子）。
    /// 切换 → toast → 存盘 → 详情刷新 → 回调。
    /// </summary>
    void OnCarryClicked(int index)
    {
        index = Mathf.Clamp(index, 0, MaxSkills - 1);
        var def = DefOfSlot(index);
        if (def == null) return;
        var data = SaveSystem.Instance?.Data;
        if (!PlayerSkillDefs.IsUnlocked(def, data)) return;   // 按钮禁用态，双保险

        bool changed = CarriedSkills.TryToggle(def.id, out _, out string hint);
        if (!string.IsNullOrEmpty(hint))
            UIManager.Instance?.ShowToast(hint);
        else if (changed)
            UIManager.Instance?.ShowToast(CarriedSkills.IsCarried(def.id) ? "已上阵" : "已撤下");

        if (changed) SaveSystem.Instance?.Save();

        ShowDetail(def);
        RefreshSlots();   // 全量重刷（描边 / 压暗 / 按钮态 / 详情一次到位）
        onSkillSelected?.Invoke(index);
    }

    /// <summary>
    /// 【2026-12-13 主人拍板】未解锁 = 图标压灰 + 格中心叠一张<b>独立锁图</b>（不替换图标、不叠黑遮罩）。
    /// <para>锁 sprite 走 <see cref="RuntimeLockSprite.Get"/> 唯一出口（UI/Common/锁，36×55，BossTargetMark / 天赋页 / 背包格同款），不新增美术。</para>
    /// <para>几何抄背包格：锚点 0.28~0.72（占格 44%）居中、pivot 中心、offset 全 0、preserveAspect。</para>
    /// <para>⚠️ 与背包锁格相反：<b>raycastTarget = false</b> —— 背包锁格不可点故遮罩吃点击；技能格必须能点出购买框，锁图不许拦射线。</para>
    /// </summary>
    void ApplyLockIcon(int i, bool locked)
    {
        if (i < 0 || i >= MaxSkills || skillButtons[i] == null) return;
        if (_lockIcons == null || _lockIcons.Length != MaxSkills)
            _lockIcons = new Image[MaxSkills];

        if (!locked)
        {
            if (_lockIcons[i] != null) _lockIcons[i].gameObject.SetActive(false);
            return;
        }

        if (_lockIcons[i] == null)
        {
            // EnsureSlots 用 Skill_0 当模板克隆，模板上若已挂过 LockIcon 会被一起拷进来 —— 先找现成的复用，绝不重复建。
            var exist = skillButtons[i].transform.Find("LockIcon") as RectTransform;
            if (exist != null) _lockIcons[i] = exist.GetComponent<Image>();
        }

        if (_lockIcons[i] == null)
        {
            var sp = RuntimeLockSprite.Get();
            if (sp == null)
            {
                // 不静默：缺锁图要看得见（RuntimeLockSprite 内部已报缺，这里只中止挂载）
                Debug.LogError("[SkillSelectUI] 锁图标缺失：RuntimeLockSprite.Get()，未解锁格将只有压灰");
                return;
            }
            var go = new GameObject("LockIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(skillButtons[i].transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.28f, 0.28f);
            rt.anchorMax = new Vector2(0.72f, 0.72f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.sprite = sp;
            img.color = Color.white;
            img.preserveAspect = true;
            img.raycastTarget = false;   // 点锁 = 点格 = 弹购买框
            _lockIcons[i] = img;
        }
        _lockIcons[i].gameObject.SetActive(true);
    }

    Image[] _lockIcons;

    static readonly Color LockedTint = new Color(0.42f, 0.42f, 0.42f, 1f);

    // 【2026-11-08 主人拍板】技能名颜色改按稀有度三档上色，字色跟图标稀有度档位对齐。
    // 色值唯一真源 = RarityPalette（经 SkillRarityUtil.Tint 转发），本文件不再抄第二份色表；
    // 稀有度唯一真源 = SkillDraftMeta.Rarity(技能 id)。旧的 6 技手涂色表 / 3 技白色占位整段删除。
    // 🔴 下标 = PlayerSkillDefs.All 的下标（**不是弹窗槽位**）。2026-11-08 扩到 9 格后槽序按稀有度
    // 重排为 [0,1,2,3,4,6,5,7,8]，与 All 顺序不再一致；ApplySlotTint 必须先把槽位换成 All 下标，
    // 否则同一个技能在角色面板和战斗技槽（BattleUI.Skills / SkillObtainPopupUI）会显示两种颜色。
    // 本函数是「技能名颜色」的单一出口，三处共用，改色只改这里。

    /// <summary>
    /// 技能名颜色。index = <b>PlayerSkillDefs.All 下标</b>（非弹窗槽位）；
    /// 颜色 = 该技能稀有度档（普通灰白 / 稀有蓝 / 传奇橙金，来自 RarityPalette），
    /// 角色界面弹窗 / 战斗技槽 / 技能获得弹窗共用；查不到技能回退普通档。
    /// </summary>
    public static Color NameColorOf(int index)
    {
        var def = PlayerSkillDefs.Get(index);
        if (def == null) return SkillRarityUtil.Tint(SkillRarity.Common);
        return SkillRarityUtil.Tint(SkillDraftMeta.Rarity(def.id));
    }

    static Sprite LoadSkillIcon(string skillId)
    {
        if (string.IsNullOrEmpty(skillId)) return null;
        var sp = Resources.Load<Sprite>("UI/Icons/SkillIcon/" + skillId);
        if (sp != null) return sp;
        var all = Resources.LoadAll<Sprite>("UI/Icons/SkillIcon/" + skillId);
        if (all != null && all.Length > 0) return all[0];
#if UNITY_EDITOR
        // 2026-09-28 主人拍板：编辑器不再回退美术源目录/AssetDatabase，缺图直接露白框。
        if (DeviceParity.EditorFallbackEnabled)
        {
            string artPath = "Assets/Art/UI/Icons/玩家SkillIcon/" + skillId + ".png";
            sp = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(artPath);
            if (sp != null) return sp;
        }
#endif
        return null;
    }

    // ===== 2026-11-05 主人拍板：技能弹窗格子按稀有度从低到高排 =====
    // 槽序 = 稀有度升序（普通 → 稀有 → 传奇），同稀有度保持 PlayerSkillDefs.All 原序（稳定排序）。
    // 稀有度唯一真源 = SkillDraftMeta；每次打开弹窗重建一次映射（表可被 Reload）。
    // 存档仍按技能 id 存（selectedPlayerSkillId），槽序变化不影响持久化。
    int[] _slotToAll;

    void RebuildSlotOrder()
    {
        var all = PlayerSkillDefs.All;
        int n = Mathf.Min(MaxSkills, all != null ? all.Length : 0);
        var idx = new List<int>(n);
        for (int i = 0; i < n; i++) idx.Add(i);
        var data = SaveSystem.Instance?.Data;
        idx.Sort((a, b) =>
        {
            // 【2026-12-13 主人拍板】已解锁在前 → 品质升序（白→绿→蓝→橙）→ 同品质按获得顺序。
            // 未解锁排在后面，同样按品质。购买技解锁后并入「已解锁段」重排（OnSlotClicked 回调里重建）。
            // 获得顺序不新增字段：SaveData.unlockedSkills 是 HashSet 无插入序 —— 同品质内用 All 原序兜底（稳定）。
            bool ua = PlayerSkillDefs.IsUnlocked(all[a], data);
            bool ub = PlayerSkillDefs.IsUnlocked(all[b], data);
            if (ua != ub) return ua ? -1 : 1;
            int ra = SkillRarityUtil.Rank(SkillDraftMeta.Rarity(all[a].id));
            int rb = SkillRarityUtil.Rank(SkillDraftMeta.Rarity(all[b].id));
            return ra != rb ? ra - rb : a - b;
        });
        _slotToAll = new int[MaxSkills];
        for (int slot = 0; slot < MaxSkills; slot++)
            _slotToAll[slot] = slot < idx.Count ? idx[slot] : -1;
    }

    /// <summary>槽位 → 技能定义（空槽 / 未映射返回 null）。</summary>
    PlayerSkillDefs.Def DefOfSlot(int slot)
    {
        if (_slotToAll == null) RebuildSlotOrder();
        int allIdx = AllIndexOfSlot(slot);
        return allIdx >= 0 ? PlayerSkillDefs.Get(allIdx) : null;
    }

    /// <summary>弹窗槽位 → PlayerSkillDefs.All 下标；未映射返回 -1（NameColorOf 回退白）。</summary>
    int AllIndexOfSlot(int slot)
    {
        if (_slotToAll == null) RebuildSlotOrder();
        return slot >= 0 && slot < _slotToAll.Length ? _slotToAll[slot] : -1;
    }

    /// <summary>PlayerSkillDefs.All 下标 → 槽位；查不到（抽卡池专属技等）回退 0。</summary>
    int SlotOfAllIndex(int allIdx)
    {
        if (_slotToAll == null) RebuildSlotOrder();
        for (int slot = 0; slot < _slotToAll.Length; slot++)
            if (_slotToAll[slot] == allIdx) return slot;
        return 0;
    }

    void RefreshSlots()
    {
        var data = SaveSystem.Instance?.Data;
        for (int i = 0; i < MaxSkills; i++)
        {
            var def = DefOfSlot(i);
            if (def == null) continue;
            bool unlocked = PlayerSkillDefs.IsUnlocked(def, data);
            if (skillNames[i] != null)
                skillNames[i].text = def.displayName;
            EnsureSkillIcon(i);
            var sp = LoadSkillIcon(def.id);
            if (sp == null)
                Debug.LogError($"[SkillSelectUI] 技能 {def.id}（{def.displayName}）缺图标 Icons/SkillIcon/{def.id}，该格将显示为空");
            if (skillIcons[i] != null)
            {
                // 图标位 = 按钮自身的整格底图（没有 Icon 子节点时）。不再禁用 Image：
                // 它同时是按钮的射线接收源，禁了格子就点不动。
                skillIcons[i].sprite = sp;
                skillIcons[i].preserveAspect = true;
                skillIcons[i].color = Color.white;
            }
            // 选中高亮节点（Selected，带发光材质的那张 106×106）也必须换成同一个图标：
            // 预制体里它自带一张（错位的）技能图标，不换的话选中时会看到两张不一样的图（2026-10-13 一起修）。
            // 节点显隐由 ApplyCarriedMarks 管（已上阵 = 亮）。
            var markImg = GetSelectedMarkImage(i);
            if (markImg != null)
                markImg.sprite = sp;
            if (skillButtons[i] != null)
                skillButtons[i].interactable = true;
            RefreshSlotVisual(i, def, unlocked);
        }
        ApplyCarriedMarks();
    }

    /// <summary>
    /// 第 i 格「锁定 / 解锁」视觉的唯一出口：压灰 tint + 锁图 + 下方按钮态。
    /// <para>【2026-12-21 修「点一下就亮」】开窗（RefreshSlots）与点击路径（OnSlotClicked 点锁格弹购买框）
    /// 都走这里重断言 —— 锁定态视觉永远按 IsUnlocked 重算，任何点击流程都不可能把锁格带亮。</para>
    /// </summary>
    void RefreshSlotVisual(int i, PlayerSkillDefs.Def def, bool unlocked)
    {
        bool carried = def != null && unlocked && CarriedSkills.IsCarried(def.id);
        ApplySlotTint(i, unlocked, carried);
        ApplyLockIcon(i, !unlocked);   // 未解锁格中心独立锁图（与压灰并列，单一显隐出口）
        EnsureCarryMark(i, carried);  // 已上阵：图标中心「上阵」二字
        RefreshCarryButtonVisual(i, def, unlocked);
    }

    /// <summary>
    /// 绑定第 i 格的图标 Image。优先用预制体里的 Icon 子节点；
    /// 没有 Icon 子节点时（当前预制体就是这样）**直接用按钮自身的 Image**（110×110 整格底图位）。
    /// <para>【2026-10-13 主人报「图标里面有图标」】以前这里会在 52×52 再补一个小图标，
    /// 叠在 Skill_N 自带的整格底图上 —— 看着就是大图标里套小图标。现在一格只显示一个图标：
    /// 底图位直接换成该技能自己的图标（106×106 方图，Simple 拉伸到 110 不变形）。</para>
    /// </summary>
    void EnsureSkillIcon(int i)
    {
        if (i < 0 || i >= MaxSkills || skillButtons[i] == null) return;
        if (skillIcons[i] != null) return;
        var t = skillButtons[i].transform;
        var iconTf = t.Find("Icon") ?? t.Find("icon") ?? t.Find("SkillIcon");
        if (iconTf != null)
        {
            skillIcons[i] = iconTf.GetComponent<Image>();
            if (skillIcons[i] != null) return;
        }
        // 没有 Icon 子节点 → 用按钮自身的 Image 当图标位，绝不再补建 52×52 小图标（会叠成图标套图标）
        skillIcons[i] = skillButtons[i].targetGraphic as Image
                        ?? skillButtons[i].GetComponent<Image>();
    }

    /// <summary>第 i 格「选中」高亮节点的 Image（预制体里没有就返回 null）。</summary>
    Image GetSelectedMarkImage(int i)
    {
        var mark = GetOrBindSelectedMark(i);
        return mark != null ? mark.GetComponent<Image>() : null;
    }

    /// <summary>
    /// 格子 tint 唯一出口。未解锁 = 压灰；已上阵 = 图标压暗（主人 2026-12-22：「上阵的图标是暗掉的」）；
    /// 已解锁未上阵 = 原色。
    /// </summary>
    void ApplySlotTint(int i, bool unlocked, bool carried)
    {
        Color tint = !unlocked ? LockedTint : (carried ? CarriedIconDim : Color.white);
        var btn = skillButtons[i];
        if (btn != null)
        {
            var img = btn.targetGraphic as Image ?? btn.GetComponent<Image>();
            if (img != null) img.color = tint;
        }
        if (skillIcons[i] != null)
            skillIcons[i].color = tint;
        if (skillNames[i] != null)
            skillNames[i].color = !unlocked ? LockedTint
                                : (carried ? CarriedIconDim : NameColorOf(AllIndexOfSlot(i)));
    }

    /// <summary>已上阵图标的压暗系数（0.55：暗得出来但图标仍可辨认）。</summary>
    static readonly Color CarriedIconDim = new Color(0.55f, 0.55f, 0.55f, 1f);

    /// <summary>
    /// 已上阵技能图标中心的「上阵」二字（2026-12-22 主人拍板）：运行时按需建、幂等复用，
    /// 锚在图标区中心（底部让开技能名带）、金字、fontSize 24、raycastTarget=false 不吃点击。
    /// carried=false 收起。节点挂在格子下、Selected 之后（层级无所谓，文字不吃射线）。
    /// </summary>
    void EnsureCarryMark(int i, bool carried)
    {
        if (i < 0 || i >= MaxSkills || skillButtons[i] == null) return;
        var host = skillButtons[i].transform;

        var tx = host.Find("CarryMark")?.GetComponent<Text>();
        if (tx == null)
        {
            var go = new GameObject("CarryMark", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.transform.SetParent(host, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.55f);
            rt.anchorMax = new Vector2(0.5f, 0.55f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(110f, 40f);
            tx = go.GetComponent<Text>();
            tx.font = GameFonts.GetChinese();
            tx.fontSize = 24;
            tx.alignment = TextAnchor.MiddleCenter;
            tx.color = CarriedColor;
            tx.horizontalOverflow = HorizontalWrapMode.Overflow;
            tx.verticalOverflow = VerticalWrapMode.Overflow;
            tx.raycastTarget = false;   // 点字 = 点格子（看详情）
            tx.text = "上阵";
            go.transform.SetAsLastSibling();   // 压图标之上
        }
        tx.gameObject.SetActive(carried);
    }

    /// <summary>
    /// 「已上阵」的唯一视觉出口 = 预制体现成的 <b>Selected 发光选中框</b>（2026-12-22 主人指正：
    /// 节点已按图标尺寸摆好 106×106、复用现成节点，不再运行时自建描边）。
    /// <para>RefreshSlots 已把它的 sprite 同步成当前技能图标；这里只管显隐：
    /// 已上阵 → 亮，未上阵 / 未解锁 → 收。</para>
    /// </summary>
    void ApplyCarriedMarks()
    {
        var data = SaveSystem.Instance?.Data;
        for (int i = 0; i < MaxSkills; i++)
        {
            var def = DefOfSlot(i);
            bool carried = def != null && PlayerSkillDefs.IsUnlocked(def, data)
                           && CarriedSkills.IsCarried(def.id);

            var mark = GetOrBindSelectedMark(i);
            if (mark != null) mark.SetActive(carried);
        }
    }

    /// <summary>第 i 格下方按钮的态（文字 / 颜色 / 禁用）。def 为空时隐藏按钮。
    /// 【2026-12-21 排版】按钮在格子「下方」独立成钮：未解锁禁用「未解锁」；未上阵「上阵」白字；已上阵「撤下」金字。</summary>
    void RefreshCarryButtonVisual(int i, PlayerSkillDefs.Def def, bool unlocked)
    {
        // 旧版「上沿 CarryChip 文字条」是运行时建的（不是预制体）—— 清掉，避免两层残留。
        if (skillButtons[i] != null)
        {
            var legacy = skillButtons[i].transform.Find("CarryChip");
            if (legacy != null) Destroy(legacy.gameObject);
        }

        var btn = EnsureCarryButton(i);
        if (btn == null) return;
        if (def == null) { btn.gameObject.SetActive(false); return; }
        btn.gameObject.SetActive(true);

        bool carried = unlocked && CarriedSkills.IsCarried(def.id);

        var label = btn.transform.Find("Label")?.GetComponent<Text>();
        if (label != null)
        {
            label.text = !unlocked ? "未解锁" : (carried ? "撤下" : "上阵");
            label.color = !unlocked ? LockedTint : (carried ? CarriedColor : NotCarriedColor);
        }
        btn.interactable = unlocked;   // 未解锁：按钮禁用（点格子本身仍弹购买框）
        var bg = btn.targetGraphic as Image;
        if (bg != null)
            bg.color = !unlocked ? new Color(0.18f, 0.16f, 0.14f, 0.85f)
                                 : new Color(0.10f, 0.07f, 0.05f, 0.92f);
    }

    static readonly Color CarriedColor = new Color(1f, 0.84f, 0.38f, 1f);      // 金：已上阵（撤下）
    static readonly Color NotCarriedColor = new Color(1f, 1f, 1f, 0.92f);      // 白：可上阵

    /// <summary>
    /// 第 i 格「下方」独立按钮（有就复用，没有就建）。
    /// 几何：挂格子底锚、向下探出行间空隙（GridLayoutGroup spacing y=15），高 20 ——
    /// 比行间空隙探出 5px，视觉上读作「卡片下挂的标签按钮」，不压上一格图标主体。
    /// 按钮自身吃点击（raycastTarget 默认 true），点按钮 = 点格子同一出口 OnSlotClicked。
    /// </summary>
    Button EnsureCarryButton(int i)
    {
        if (i < 0 || i >= MaxSkills) return null;
        if (_carryButtons == null || _carryButtons.Length != MaxSkills)
            _carryButtons = new Button[MaxSkills];
        if (_carryButtons[i] != null) return _carryButtons[i];
        var cell = skillButtons[i];
        if (cell == null) return null;

        var t = cell.transform.Find("CarryBtn");
        if (t != null)
        {
            _carryButtons[i] = t.GetComponent<Button>();
            return _carryButtons[i];
        }

        var go = new GameObject("CarryBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(cell.transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.offsetMin = new Vector2(0f, -20f);
        rt.offsetMax = new Vector2(0f, 0f);
        var img = go.GetComponent<Image>();
        img.color = new Color(0.10f, 0.07f, 0.05f, 0.92f);

        var labelGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        labelGo.transform.SetParent(go.transform, false);
        var lrt = labelGo.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;
        var tx = labelGo.GetComponent<Text>();
        tx.font = GameFonts.GetChinese();
        tx.fontSize = 16;
        tx.alignment = TextAnchor.MiddleCenter;
        tx.horizontalOverflow = HorizontalWrapMode.Overflow;
        tx.verticalOverflow = VerticalWrapMode.Overflow;
        tx.raycastTarget = false;

        var b = go.GetComponent<Button>();
        b.targetGraphic = img;
        b.transition = Selectable.Transition.None;
        int idx = i;
        b.onClick.AddListener(() => OnCarryClicked(idx));   // 切换只走按钮（点格子=看详情）

        _carryButtons[i] = b;
        return b;
    }

    void EnsureArrays()
    {
        if (skillButtons == null || skillButtons.Length != MaxSkills)
        {
            var old = skillButtons;
            skillButtons = new Button[MaxSkills];
            if (old != null)
                for (int i = 0; i < MaxSkills && i < old.Length; i++) skillButtons[i] = old[i];
        }
        if (skillIcons == null || skillIcons.Length != MaxSkills)
        {
            var old = skillIcons;
            skillIcons = new Image[MaxSkills];
            if (old != null)
                for (int i = 0; i < MaxSkills && i < old.Length; i++) skillIcons[i] = old[i];
        }
        if (skillNames == null || skillNames.Length != MaxSkills)
        {
            var old = skillNames;
            skillNames = new Text[MaxSkills];
            if (old != null)
                for (int i = 0; i < MaxSkills && i < old.Length; i++) skillNames[i] = old[i];
        }
        if (selectedMarks == null || selectedMarks.Length != MaxSkills)
        {
            var old = selectedMarks;
            selectedMarks = new GameObject[MaxSkills];
            if (old != null)
                for (int i = 0; i < MaxSkills && i < old.Length; i++) selectedMarks[i] = old[i];
        }
    }

    GameObject GetOrBindSelectedMark(int i)
    {
        if (i < 0 || i >= MaxSkills) return null;
        if (selectedMarks[i] != null) return selectedMarks[i];
        if (skillButtons[i] == null) return null;
        var t = skillButtons[i].transform.Find("选中")
                ?? skillButtons[i].transform.Find("Selected")
                ?? skillButtons[i].transform.Find("Select");
        if (t != null) selectedMarks[i] = t.gameObject;
        return selectedMarks[i];
    }

    void Wire()
    {
        if (_wired) return;
        _wired = true;
        if (closeButton != null)
        {
            closeButton.onClick.RemoveAllListeners();
            closeButton.onClick.AddListener(Hide);
        }
        for (int i = 0; i < MaxSkills; i++)
        {
            int idx = i;
            if (skillButtons[i] == null) continue;
            skillButtons[i].onClick.RemoveAllListeners();
            // 【2026-12-13 主人拍板】点格子 = 上阵 / 取消（不再是"选中即持久化"）。
            skillButtons[i].onClick.AddListener(() => OnSlotClicked(idx));
            skillButtons[i].transition = Selectable.Transition.None;
        }
    }

    public void AutoBind()
    {
        closeButton = transform.Find("Panel/CloseButton")?.GetComponent<Button>()
                      ?? transform.Find("CloseButton")?.GetComponent<Button>();
        titleText = FindTxt("Panel/Title") ?? FindTxt("Title");
        descText = FindTxt("Panel/DescText") ?? FindTxt("DescText");
        for (int i = 0; i < MaxSkills; i++)
        {
            var t = transform.Find($"Panel/Skills/Skill_{i}") ?? transform.Find($"Skills/Skill_{i}");
            if (t == null) continue;
            skillButtons[i] = t.GetComponent<Button>();
            skillIcons[i] = t.Find("Icon")?.GetComponent<Image>()
                            ?? t.Find("icon")?.GetComponent<Image>();
            skillNames[i] = t.Find("Label")?.GetComponent<Text>();
            var mark = t.Find("选中") ?? t.Find("Selected") ?? t.Find("Select");
            if (mark != null) selectedMarks[i] = mark.gameObject;
            if (skillIcons[i] == null)
                EnsureSkillIcon(i);
        }
    }

    /// <summary>
    /// 【2026-11-08 主人拍板】城镇技能页扩到 9 格。
    /// 预制体由主人手摆、AI 不改（铁律 3）：CharacterUI.prefab 的 Panel/Skills 下只有 Skill_0..Skill_5，
    /// 且 skillButtons[0] 已序列化导致 AutoBind 平时根本不会被调用。这里在运行时以 Skill_0 为模板补齐后 3 格，
    /// 几何 / localScale 0.8 / 子节点全部继承，GridLayoutGroup 自动排位 —— 不写任何 sizeDelta、anchoredPosition。
    /// 模板缺失时 LogError 退出（fail closed），不静默留空格。返回是否新建过格子（新建需让 Wire() 重绑）。
    /// </summary>
    bool EnsureSlots()
    {
        if (skillButtons == null || skillButtons.Length < MaxSkills) return false;
        bool created = false;
        for (int i = 0; i < MaxSkills; i++)
        {
            if (skillButtons[i] != null) continue;
            var template = skillButtons[0];
            if (template == null)
            {
                Debug.LogError("[SkillSelectUI] Skill_0 模板缺失，无法补齐 9 格");
                return created;
            }
            GameObject go = Instantiate(template.gameObject, template.transform.parent);
            go.name = "Skill_" + i;
            var t = go.transform;
            skillButtons[i] = t.GetComponent<Button>();
            skillIcons[i] = t.Find("Icon")?.GetComponent<Image>()
                            ?? t.Find("icon")?.GetComponent<Image>();
            skillNames[i] = t.Find("Label")?.GetComponent<Text>();
            var mark = t.Find("选中") ?? t.Find("Selected") ?? t.Find("Select");
            selectedMarks[i] = mark != null ? mark.gameObject : null;
            if (skillIcons[i] == null) EnsureSkillIcon(i);
            created = true;
        }
        return created;
    }

    Text FindTxt(string path)
    {
        var t = transform.Find(path);
        return t != null ? t.GetComponent<Text>() : null;
    }

    void EnsureVisible()
    {
        if (transform.localScale.sqrMagnitude < 0.0001f)
            transform.localScale = Vector3.one;
    }

    /// <summary>
    /// 瘦屏（逻辑高 > 1280）兜底适配。主人的几何不许覆盖，这里只做两件兜底：
    ///   ① Dim 遮罩按 SkillSelectUI 自身 rect 等比放大（只放大不缩小），保证遮罩盖满不露边；
    ///   ② Skills 网格按 Skills 当前宽高算每行列数，行高溢出时只缩小 cellSize（只缩小不放大）。
    /// Panel / biaotou / Title / CloseButton / DescText / Skill_N 都在 Panel 内用相对锚点，
    /// Panel 不动它们自动跟随 —— 一个都不碰（尤其 Skill_N 的 localScale 0.8 绝不改）。
    /// 判据用项目既有 public 判据 UiLayoutStretch.IsThinnerScreen()（见 UiLayoutStretch.cs）。
    /// </summary>
    void ApplyFit()
    {
        if (!enableFit) return;
        if (_applying) return;

        // 只查不建：找不到节点就原样放弃，绝不在运行时新建任何节点。
        var dim = transform.Find("Dim") as RectTransform;
        var panel = transform.Find("Panel") as RectTransform;
        if (dim == null || panel == null) return;
        var skills = panel.Find("Skills") as RectTransform;
        if (skills == null) return;

        var grid = skills.GetComponent<GridLayoutGroup>();

        // 所有写 rect 之前必须先捕基准（只捕一次）。
        CaptureBase(dim, panel, skills, grid);

        _applying = true;
        try
        {
            // 非瘦屏：完整还原 base（主人的几何一寸不改）。
            if (!UiLayoutStretch.IsThinnerScreen())
            {
                RestoreRect(dim, _dimBase);
                RestoreRect(panel, _panelBase);
                RestoreRect(skills, _skillsBase);
                // 下面几项本文件从不写，diff 判定后实际是 no-op，仅保证「完整还原 base」。
                if (grid != null)
                {
                    if (grid.cellSize != _gridCellSize) grid.cellSize = _gridCellSize;
                    if (grid.spacing != _gridSpacing) grid.spacing = _gridSpacing;
                    if (grid.padding != _gridPadding) grid.padding = _gridPadding;
                    if (grid.constraint != _gridConstraint) grid.constraint = _gridConstraint;
                    if (grid.constraintCount != _gridConstraintCount) grid.constraintCount = _gridConstraintCount;
                }
                return;
            }

            // ① Dim 遮罩覆盖保证：整体等比缩放，绝不拉伸（只写 sizeDelta，anchor/pivot/anchoredPosition 一律不动）。
            var self = transform as RectTransform;
            float rootW = self != null ? self.rect.width : 0f;
            float rootH = self != null ? self.rect.height : 0f;
            if (rootW > 1f && rootH > 1f)
            {
                float k = Mathf.Max(rootW / 800f, rootH / 1400f);
                if (k > 1.001f)
                    dim.sizeDelta = new Vector2(800f * k, 1400f * k);
                else
                    dim.sizeDelta = _dimBase.sizeDelta;   // 只放大不缩小
            }

            // ② Skills 网格防溢出：只缩小格子，绝不放大；Skills 自身 sizeDelta / anchor / pos 一律不许改。
            if (grid != null)
            {
                float w = skills.rect.width;
                float h = skills.rect.height;
                float c = _gridCellSize.x;
                Vector2 s = _gridSpacing;
                if (w > 1f && h > 1f && c + s.x > 0.001f)
                {
                    int perRow = Mathf.Max(1, Mathf.FloorToInt((w + s.x) / (c + s.x)));
                    int rows = Mathf.Max(1, Mathf.CeilToInt((float)MaxSkills / perRow));
                    float need = rows * c + (rows - 1) * s.y;
                    if (need > h)
                    {
                        float nc = (h + s.y) / rows - s.y;
                        if (nc > 0f && nc < c)
                            grid.cellSize = new Vector2(nc, nc);
                        else
                            grid.cellSize = _gridCellSize;
                    }
                    else
                    {
                        grid.cellSize = _gridCellSize;   // 放得下就回到基准尺寸
                    }
                }
            }
        }
        finally
        {
            _applying = false;
        }
    }

    /// <summary>尺寸变化时重算（带 _applying 守卫防递归）。</summary>
    void OnRectTransformDimensionsChange()
    {
        if (_applying) return;
        ApplyFit();
    }

    /// <summary>只捕一次：记下预制体原始几何，之后每次都从 base 重算，保证幂等且可完整还原。</summary>
    void CaptureBase(RectTransform dim, RectTransform panel, RectTransform skills, GridLayoutGroup grid)
    {
        if (_fitCaptured) return;
        _fitCaptured = true;
        _dimBase = Snapshot(dim);
        _panelBase = Snapshot(panel);
        _skillsBase = Snapshot(skills);
        if (grid != null)
        {
            _gridCellSize = grid.cellSize;
            _gridSpacing = grid.spacing;
            _gridPadding = grid.padding;
            _gridConstraint = grid.constraint;
            _gridConstraintCount = grid.constraintCount;
        }
    }

    static FitBase Snapshot(RectTransform rt)
    {
        return new FitBase
        {
            anchorMin = rt.anchorMin,
            anchorMax = rt.anchorMax,
            pivot = rt.pivot,
            sizeDelta = rt.sizeDelta,
            anchoredPosition = rt.anchoredPosition,
        };
    }

    /// <summary>还原 base：Panel / Skills 本文件从不写，故这里实际是 no-op，仅作兜底；只有 Dim 与 cellSize 会被真正改回。</summary>
    static void RestoreRect(RectTransform rt, FitBase b)
    {
        if (rt == null) return;
        if (rt.anchorMin != b.anchorMin) rt.anchorMin = b.anchorMin;
        if (rt.anchorMax != b.anchorMax) rt.anchorMax = b.anchorMax;
        if (rt.pivot != b.pivot) rt.pivot = b.pivot;
        if (rt.sizeDelta != b.sizeDelta) rt.sizeDelta = b.sizeDelta;
        if (rt.anchoredPosition != b.anchoredPosition) rt.anchoredPosition = b.anchoredPosition;
    }

    /// <summary>编辑器建树</summary>
    public void BuildHierarchyForPrefab()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
            DestroyImmediate(transform.GetChild(i).gameObject);

        var dim = CreateImg(transform, "Dim", new Color(0f, 0f, 0f, 0.55f));
        StretchFull(dim.rectTransform);

        var panel = CreateImg(transform, "Panel", new Color(0.32f, 0.2f, 0.12f, 1f));
        Set(panel.rectTransform, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0f, 40f, 620f, 360f);

        var titleBg = CreateImg(panel.transform, "TitleBg", new Color(0.25f, 0.45f, 0.75f, 1f));
        Set(titleBg.rectTransform, 0.5f, 1f, 0.5f, 1f, 0.5f, 1f, 0f, -16f, 220f, 40f);
        var title = CreateTxt(panel.transform, "Title", "技能", 28, Color.white);
        Set(title.rectTransform, 0.5f, 1f, 0.5f, 1f, 0.5f, 1f, 0f, -16f, 220f, 40f);

        var close = CreateImg(panel.transform, "CloseButton", new Color(0.75f, 0.2f, 0.18f, 1f));
        Set(close.rectTransform, 1f, 1f, 1f, 1f, 1f, 1f, -12f, -12f, 44f, 44f);
        close.gameObject.AddComponent<Button>().targetGraphic = close;
        var cx = CreateTxt(close.transform, "X", "X", 26, Color.white);
        StretchFull(cx.rectTransform);

        var skills = new GameObject("Skills", typeof(RectTransform));
        skills.transform.SetParent(panel.transform, false);
        var srt = skills.GetComponent<RectTransform>();
        Set(srt, 0.5f, 0.55f, 0.5f, 0.55f, 0.5f, 0.5f, 0f, 20f, 560f, 96f);

        for (int i = 0; i < MaxSkills; i++)
        {
            float x = -230f + i * 92f;
            var sk = CreateImg(skills.transform, "Skill_" + i, new Color(0.55f, 0.4f, 0.25f, 1f));
            Set(sk.rectTransform, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, x, 0f, 80f, 80f);
            sk.gameObject.AddComponent<Button>().targetGraphic = sk;
            var slot = PlayerSkillDefs.Get(i);
            var icon = CreateImg(sk.transform, "Icon", slot != null ? slot.tint : Color.white);
            Set(icon.rectTransform, 0.5f, 0.55f, 0.5f, 0.55f, 0.5f, 0.5f, 0f, 4f, 48f, 48f);
            var lab = CreateTxt(sk.transform, "Label", slot != null ? slot.displayName : "", 14, Color.white);
            Set(lab.rectTransform, 0f, 0f, 1f, 0.28f, 0.5f, 0f, 0f, 2f, 0f, 0f);
        }

        var desc = CreateTxt(panel.transform, "DescText", "恢复 30% 最大生命。冷却 12 秒。血量危险时手动点击。", 24, new Color(1f, 0.95f, 0.85f));
        desc.alignment = TextAnchor.UpperLeft;
        Set(desc.rectTransform, 0.5f, 0f, 0.5f, 0f, 0.5f, 0f, 0f, 28f, 540f, 100f);

        AutoBind();
        Wire();
        GameFonts.ApplyToHierarchy(transform);
        gameObject.SetActive(false);
    }

    static Image CreateImg(Transform p, string n, Color c)
    {
        var go = new GameObject(n, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(p, false);
        var img = go.GetComponent<Image>();
        img.color = c;
        return img;
    }

    static Text CreateTxt(Transform p, string n, string t, int size, Color c)
    {
        var go = new GameObject(n, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(p, false);
        var tx = go.GetComponent<Text>();
        tx.text = t;
        tx.fontSize = size;
        tx.color = c;
        tx.alignment = TextAnchor.MiddleCenter;
        tx.raycastTarget = false;
        tx.font = GameFonts.GetChinese();
        return tx;
    }

    static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    static void Set(RectTransform rt, float aminX, float aminY, float amaxX, float amaxY,
        float px, float py, float x, float y, float w, float h)
    {
        rt.anchorMin = new Vector2(aminX, aminY);
        rt.anchorMax = new Vector2(amaxX, amaxY);
        rt.pivot = new Vector2(px, py);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }
}
