using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>掉落装备弹窗的三种形态。</summary>
public enum EquipDropMode
{
    /// <summary>身上该部位没装备：装备 / 放入背包。</summary>
    EmptySlot = 0,
    /// <summary>身上该部位已有装备：显示对比，替换 / 丢弃。</summary>
    ReplaceWorn = 1,
    /// <summary>宝箱三选一。</summary>
    ChooseOne = 2,
}

/// <summary>
/// 战斗中掉落装备弹窗。预制体：Resources/Prefabs/Battle/EquipDropPopup。
/// 预制体缺失时用代码搭同样的结构，保证功能不断。
/// </summary>
public class EquipDropPopupUI : MonoBehaviour
{
    public const string PrefabPath = "Prefabs/Battle/EquipDropPopup";

    public static EquipDropPopupUI Instance { get; private set; }

    [Header("自动按名字绑定，可在 Inspector 覆盖")]
    public GameObject root;
    public Text titleText;
    public Button closeButton;
    public GameObject comparePanel;
    public Text compareTitle;
    public Text compareBody;
    /// <summary>手做 prefab 对比区：Name / Meta / Attrs（无 CompareBody 时用）</summary>
    public Text compareName;
    public Text compareMeta;
    public Text compareAttrs;
    public Button primaryButton;
    public Text primaryLabel;
    public Button secondaryButton;
    public Text secondaryLabel;
    public List<CardRefs> cards = new List<CardRefs>();

    [Serializable]
    public class CardRefs
    {
        public GameObject root;
        public Image background;
        public Image icon;
        public Text name;
        public Text meta;
        public Text attrs;
        public GameObject selectedMark;
        /// <summary>推荐角标：新装备优于已装备同部位时点亮（代码搭建/美术预制体都可用，缺失则跳过）。</summary>
        public GameObject recommendMark;
        /// <summary>「新」角标：新获得装备的图标右上角（2026-09-26 主人要求）。预制体没有就运行时补建。</summary>
        public GameObject newMark;
    }

    [Tooltip("代码搭建时才由脚本摆卡片位置；用美术预制体时保持关闭，避免覆盖手摆布局")]
    public bool autoLayoutCards;

    /// <summary>
    /// 「新」角标总开关（2026-09-26 主人要求：获得装备弹窗里装备卡的图标右上角标一个「新」）。
    /// 项目里没有现成的「新」角标图（Assets/Art/UI/battle/新 只是个空目录，Resources 下也没有 新/new/badge/角标 图），
    /// 所以按本文件 RecommendMark 的同款做法在运行时建：底框 Image + Text「新」，不动预制体。
    /// 美术补真图后放进 NewBadgeFrameRes 会自动优先命中。一键回退：置 false。
    /// </summary>
    public static bool EnableNewBadge = true;

    /// <summary>「新」角标底框图的美术补图入口；拿不到就退回纯色底框（同 RecommendMark）。</summary>
    const string NewBadgeFrameRes = "UI/Common/NewBadgeFrame";

    // ===== 「新」角标尺寸 / 位置旋钮（2026-09-26 主人要求：放大 50% 并往右移一点）=====
    const float NewBadgeBaseWidth = 34f;
    const float NewBadgeBaseHeight = 30f;
    /// <summary>尺寸放大系数：1.5 = 放大 50%。</summary>
    const float NewBadgeScale = 1.5f;
    /// <summary>在「图标右上角」基础上再往右挪的像素。</summary>
    const float NewBadgeShiftRight = 12f;

    EquipDropMode _mode;
    readonly List<EquipInstance> _drops = new List<EquipInstance>();
    int _selected;
    Action<EquipInstance, bool> _onDone;
    Vector2[] _cardHomePos;
    bool _fontSizeAdjusted;

    public bool IsOpen => root != null && root.activeSelf;
    public EquipDropMode Mode => _mode;

    // ===== 对外入口 =====

    /// <summary>战斗中掉落一件：自动判断「没装备」还是「要替换」。</summary>
    public static void ShowSingle(EquipInstance equip, Action<EquipInstance, bool> onDone = null)
    {
        if (equip == null)
        {
            onDone?.Invoke(null, false);
            return;
        }
        bool hasWorn = BattleBagSystem.Instance != null
            && BattleBagSystem.Instance.GetEquippedInLogicalSlot(
                WeaponLoadoutRules.IsLoadoutItem(equip)
                    ? WeaponLoadoutRules.ResolveLogicalSlot(equip)
                    : equip.slotType) != null;
        Ensure().Open(hasWorn ? EquipDropMode.ReplaceWorn : EquipDropMode.EmptySlot,
            new List<EquipInstance> { equip }, onDone);
    }

    /// <summary>宝箱三选一。</summary>
    public static void ShowChooseOne(List<EquipInstance> rewards, Action<EquipInstance, bool> onDone = null)
    {
        Ensure().Open(EquipDropMode.ChooseOne, rewards, onDone);
    }

    public static EquipDropPopupUI Ensure()
    {
        if (Instance != null) return Instance;

        var prefab = Resources.Load<GameObject>(PrefabPath);
        GameObject go;
        bool built = false;
        if (prefab != null)
        {
            go = Instantiate(prefab);
            go.name = "EquipDropPopup";
        }
        else
        {
            Debug.LogWarning($"[EquipDropPopup] 未找到预制体 {PrefabPath}，改用代码搭建");
            go = new GameObject("EquipDropPopup");
            BuildHierarchy(go);
            built = true;
        }
        DontDestroyOnLoad(go);

        var ui = go.GetComponent<EquipDropPopupUI>();
        if (ui == null) ui = go.AddComponent<EquipDropPopupUI>();
        if (built) ui.autoLayoutCards = true;
        return ui;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        Bind();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ===== 打开 / 刷新 =====

    void Open(EquipDropMode mode, List<EquipInstance> drops, Action<EquipInstance, bool> onDone)
    {
        Bind();
        _mode = mode;
        _onDone = onDone;
        _drops.Clear();
        if (drops != null)
        {
            for (int i = 0; i < drops.Count && _drops.Count < 3; i++)
                if (drops[i] != null) _drops.Add(drops[i]);
        }
        if (_drops.Count == 0)
        {
            Finish(null, false);
            return;
        }
        if (_mode != EquipDropMode.ChooseOne && _drops.Count > 1)
            _drops.RemoveRange(1, _drops.Count - 1);

        _selected = 0;
        EnsureEventSystem();
        EnsureCanvas();
        if (root != null)
        {
            root.SetActive(true);
            root.transform.SetAsLastSibling();
        }
        RefreshAll();
        if (!_fontSizeAdjusted)
        {
            BumpPopupFontSize(+2);
            _fontSizeAdjusted = true;
        }
        GameFonts.ApplyToHierarchy(transform);
    }

    void BumpPopupFontSize(int delta)
    {
        if (delta == 0) return;
        BumpTextFont(titleText, delta);
        BumpTextFont(compareTitle, delta);
        BumpTextFont(compareBody, delta);
        BumpTextFont(primaryLabel, delta);
        BumpTextFont(secondaryLabel, delta);
        if (cards == null) return;
        for (int i = 0; i < cards.Count; i++)
        {
            var c = cards[i];
            if (c == null) continue;
            BumpTextFont(c.name, delta);
            // 武器稀有度(meta)与属性(attrs)字号额外放大，更醒目
            BumpTextFont(c.meta, delta + 4);
            BumpTextFont(c.attrs, delta + 4);
        }
    }

    static void BumpTextFont(Text t, int delta)
    {
        if (t == null || delta == 0) return;
        t.fontSize = Mathf.Max(12, t.fontSize + delta);
    }

    void RefreshAll()
    {
        RefreshTitle();
        RefreshCards();
        RefreshCompare();
        RefreshButtons();
    }

    void RefreshTitle()
    {
        if (titleText == null) return;
        switch (_mode)
        {
            case EquipDropMode.ChooseOne:
                titleText.text = "选择一件装备";
                break;
            case EquipDropMode.ReplaceWorn:
                titleText.text = "捡到一件装备";
                break;
            default:
                titleText.text = "捡到一件装备";
                break;
        }
    }

    void RefreshCards()
    {
        CacheCardHomePositions();
        int count = _drops.Count;
        // 单件：关掉另外两张，把留下的那张摆到三卡布局的水平中心（不写回预制体）
        bool centerSingle = count == 1;
        bool layoutMulti = !centerSingle && ShouldLayoutCards();
        float step = CardLayoutStep();
        Vector2 singleCenter = ComputeCardsCenter();

        for (int i = 0; i < cards.Count; i++)
        {
            var c = cards[i];
            if (c == null || c.root == null) continue;
            bool active = i < count;
            c.root.SetActive(active);
            if (!active)
            {
                // 还原闲置卡的家位置，下次三选一不歪
                RestoreCardHome(i);
                if (c.newMark != null) c.newMark.SetActive(false);
                continue;
            }

            var rt = c.root.GetComponent<RectTransform>();
            if (rt != null)
            {
                if (centerSingle)
                    rt.anchoredPosition = new Vector2(singleCenter.x, HomeY(i));
                else if (layoutMulti)
                    rt.anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * step, HomeY(i));
                else
                    RestoreCardHome(i);
            }

            var eq = _drops[i];
            if (eq == null) continue;
            bool sel = i == _selected;
            var worn = GetWorn(eq);
            bool recommended = worn != null && AnalyzeUpgrade(eq, worn, out _, out _);
            EnsureEquipIcon(eq);
            if (c.icon == null && c.root != null)
                c.icon = FindDeep(c.root.transform, "Icon")?.GetComponent<Image>();
            if (c.background != null)
                c.background.color = sel ? RarityPalette.GetDeep(eq.rarity) : new Color(0.18f, 0.16f, 0.22f, 1f);
            if (c.selectedMark != null)
                c.selectedMark.SetActive(sel && count > 1);
            if (c.icon != null)
            {
                c.icon.gameObject.SetActive(true);
                c.icon.sprite = eq.icon;
                c.icon.color = Color.white;
                c.icon.preserveAspect = true;
                c.icon.enabled = eq.icon != null;
                if (eq.icon == null)
                    Debug.LogWarning($"[EquipDropPopup] 卡片{i}无图标 name={eq.equipName} file={eq.template?.iconFileName}");
            }
            // 2026-10-11 主人拍板：名字的字色跟稀有度走（唯一出口 EquipUiText.ApplyRarityColor）
            if (c.name != null)
            {
                c.name.text = EquipUiText.EquipTitleWithHand(eq);
                EquipUiText.ApplyRarityColor(c.name, eq.rarity);
            }
            if (c.meta != null)
            {
                c.meta.text = EquipUiText.RarityName(eq.rarity);
                EquipUiText.ApplyRarityColor(c.meta, eq.rarity);
            }
            if (c.attrs != null)
            {
                // 提升行用 <color> 标签上绿色，必须开富文本，否则会把标签当字面量打出来
                c.attrs.supportRichText = true;
                c.attrs.text = worn != null ? FormatAttrsWithDelta(eq, worn) : FormatAttrs(eq);
            }
            if (c.recommendMark != null) c.recommendMark.SetActive(recommended);
            ApplyNewMark(c);
        }
    }

    /// <summary>
    /// 「新」角标：只标「新获得」的装备。
    /// 判定依据：本弹窗的卡片列表只装新掉落 / 宝箱奖励（_drops），身上已装备的那件
    /// 走的是下部对比区（comparePanel，不是卡片），备件也不进本弹窗，所以这里不用再筛。
    /// </summary>
    void ApplyNewMark(CardRefs c)
    {
        var mark = EnsureNewMark(c);
        if (mark != null) mark.SetActive(EnableNewBadge);
    }

    /// <summary>懒建「新」角标：挂在图标的父节点上、贴着图标右上角。预制体已有同名节点就直接复用。</summary>
    static GameObject EnsureNewMark(CardRefs c)
    {
        if (c == null || c.root == null) return null;
        if (c.newMark != null) return c.newMark;
        var exist = FindDeep(c.root.transform, "NewMark");
        if (exist != null)
        {
            c.newMark = exist.gameObject;
            return c.newMark;
        }

        var holder = c.icon != null && c.icon.transform.parent != null
            ? c.icon.transform.parent
            : c.root.transform;
        var bg = CreateImage(holder, "NewMark", new Color(0.86f, 0.22f, 0.22f, 1f));
        var frame = Resources.Load<Sprite>(NewBadgeFrameRes);
        if (frame != null)
        {
            bg.sprite = frame;
            bg.type = Image.Type.Simple;
        }
        var rt = bg.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        // 贴着图标右上角：按图标 rect 现算（图标是 anchor(0.5,1)+pivot(0.5,1)，右上角 = (ix+iw/2, iy)），
        // 美术改图标尺寸不用回来改数字。往内收 4px，让角标骑在角上而不是飘在外面。
        float ix = 0f, iy = -14f, iw = 100f;
        if (c.icon != null)
        {
            var irt = c.icon.rectTransform;
            ix = irt.anchoredPosition.x;
            iy = irt.anchoredPosition.y;
            if (irt.rect.width > 1f) iw = irt.rect.width;
        }
        rt.anchoredPosition = new Vector2(ix + iw * 0.5f - 4f + NewBadgeShiftRight, iy - 4f);
        rt.sizeDelta = new Vector2(NewBadgeBaseWidth * NewBadgeScale, NewBadgeBaseHeight * NewBadgeScale);
        bg.raycastTarget = false;
        bg.transform.SetAsLastSibling();

        var label = CreateText(bg.transform, "Label", "新", 16, TextAnchor.MiddleCenter);
        Stretch(label.rectTransform);
        label.color = Color.white;
        label.raycastTarget = false;

        c.newMark = bg.gameObject;
        return c.newMark;
    }

    void CacheCardHomePositions()
    {
        if (cards == null || cards.Count == 0) return;
        if (_cardHomePos != null && _cardHomePos.Length == cards.Count) return;
        _cardHomePos = new Vector2[cards.Count];
        for (int i = 0; i < cards.Count; i++)
        {
            var rt = cards[i]?.root != null ? cards[i].root.GetComponent<RectTransform>() : null;
            _cardHomePos[i] = rt != null ? rt.anchoredPosition : Vector2.zero;
        }
    }

    Vector2 ComputeCardsCenter()
    {
        if (_cardHomePos == null || _cardHomePos.Length == 0) return Vector2.zero;
        Vector2 sum = Vector2.zero;
        int n = 0;
        for (int i = 0; i < _cardHomePos.Length; i++)
        {
            sum += _cardHomePos[i];
            n++;
        }
        return n > 0 ? sum / n : Vector2.zero;
    }

    float HomeY(int i)
    {
        if (_cardHomePos != null && i >= 0 && i < _cardHomePos.Length)
            return _cardHomePos[i].y;
        return 0f;
    }

    void RestoreCardHome(int i)
    {
        if (_cardHomePos == null || i < 0 || i >= _cardHomePos.Length) return;
        var rt = cards[i]?.root != null ? cards[i].root.GetComponent<RectTransform>() : null;
        if (rt != null) rt.anchoredPosition = _cardHomePos[i];
    }

    /// <summary>
    /// 预制体里 Canvas 是 Screen Space - Camera 但没存相机（DontDestroyOnLoad 后也拿不到），
    /// 每次打开重绑一次 Camera.main，避免缩放/层级错位。
    /// </summary>
    void EnsureCanvas()
    {
        var canvas = GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.BattlePopup);
    }

    /// <summary>
    /// 多件且允许自动摆位时才动坐标。单件由 RefreshCards 单独居中。
    /// 美术预制体三选一保持手摆位置（autoLayoutCards=false）。
    /// </summary>
    bool ShouldLayoutCards()
    {
        if (_drops.Count <= 1) return false;
        if (!autoLayoutCards) return false;
        var parent = cards.Count > 0 && cards[0]?.root != null
            ? cards[0].root.transform.parent
            : null;
        return parent == null || parent.GetComponent<LayoutGroup>() == null;
    }

    /// <summary>按卡片实际宽度算间距，别再写死 210 导致宽卡重叠。</summary>
    float CardLayoutStep()
    {
        float width = 196f;
        for (int i = 0; i < cards.Count; i++)
        {
            var rt = cards[i]?.root != null ? cards[i].root.GetComponent<RectTransform>() : null;
            if (rt != null && rt.rect.width > 1f)
            {
                width = rt.rect.width;
                break;
            }
        }
        float gap = 14f;
        float step = width + gap;

        // 三张卡不能超出面板可用宽度
        var panel = cards.Count > 0 && cards[0]?.root != null
            ? cards[0].root.transform.parent as RectTransform
            : null;
        if (panel != null && panel.rect.width > 1f && _drops.Count > 1)
        {
            float maxStep = (panel.rect.width - 24f - width) / (_drops.Count - 1);
            if (maxStep > 0f && maxStep < step) step = maxStep;
        }
        return step;
    }

    void RefreshCompare()
    {
        var sel = GetSelected();
        if (sel == null)
        {
            if (comparePanel != null) comparePanel.SetActive(false);
            return;
        }

        EquipInstance worn = null;
        if (BattleBagSystem.Instance != null)
            worn = BattleBagSystem.Instance.GetEquippedInLogicalSlot(ResolveWornSlot(sel));

        // 下部对比区始终显示：有则属性，无则「当前部位无装备」
        if (comparePanel != null) comparePanel.SetActive(true);
        string slotName = WeaponLoadoutRules.IsLoadoutItem(sel)
            ? EquipUiText.WeaponHand(sel.weaponHand, sel.weaponType)
            : EquipUiText.Slot(sel.slotType);
        if (worn != null)
        {
            if (compareTitle != null) compareTitle.text = $"当前已装备（{slotName}）";
            string wornName = !string.IsNullOrEmpty(worn.equipName)
                ? worn.equipName
                : "已装备";
            string attrs = FormatAttrs(worn);
            // 不再用 “攻击 +1” 占位（会误导对比，看起来像真的加 1 攻击）；
            // 无附加属性时 FormatAttrs 已返回「（无额外属性）」，如实显示即可。
            SetCompareContent(wornName, EquipUiText.RarityName(worn.rarity), attrs, worn.rarity);
            EnsureEquipIcon(worn);
            var compareIcon = FindCompareIcon(comparePanel);
            if (compareIcon != null)
            {
                compareIcon.sprite = worn.icon;
                compareIcon.enabled = worn.icon != null;
                compareIcon.preserveAspect = true;
            }
        }
        else
        {
            if (compareTitle != null) compareTitle.text = $"当前部位（{slotName}）";
            SetCompareContent("当前部位无装备", "", "");
            var compareIcon = FindCompareIcon(comparePanel);
            if (compareIcon != null)
            {
                compareIcon.sprite = null;
                compareIcon.enabled = false;
            }
        }
    }

    /// <summary>
    /// 对比区图标节点。手做 prefab 的 Icon 挂在 Panel 下、是 ComparePanel 的**兄弟**（不是子节点），
    /// 只在 ComparePanel 内部 FindDeep 会永远拿不到 → 图标一直停在预制体那张默认图（一把剑），
    /// 跟实际拿的武器对不上（2026-09-26 修）。先找内部，再退回同级同名节点；两级都没有才放弃。
    /// 只认 ComparePanel 父级的**直接**子节点，避免误抓三张卡的 Icon。
    /// </summary>
    static Image FindCompareIcon(GameObject comparePanel)
    {
        if (comparePanel == null) return null;
        var inside = FindDeep(comparePanel.transform, "Icon")?.GetComponent<Image>();
        if (inside != null) return inside;

        var parent = comparePanel.transform.parent;
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child == null) continue;
            if (!string.Equals(child.name, "Icon", StringComparison.OrdinalIgnoreCase)) continue;
            var img = child.GetComponent<Image>();
            if (img != null) return img;
        }
        return null;
    }

    /// <param name="rarity">非空时对比区名字 / 稀有度行的字色跟稀有度走（2026-10-11 主人拍板）。</param>
    void SetCompareContent(string nameOrBody, string meta, string attrs, Rarity? rarity = null)
    {
        if (compareName != null)
        {
            compareName.text = nameOrBody ?? "";
            if (rarity.HasValue) EquipUiText.ApplyRarityColor(compareName, rarity.Value);
        }
        if (compareMeta != null)
        {
            compareMeta.text = meta ?? "";
            if (rarity.HasValue) EquipUiText.ApplyRarityColor(compareMeta, rarity.Value);
        }
        if (compareAttrs != null)
            compareAttrs.text = attrs ?? "";
        // 仅当 CompareBody 是独立节点时写组合文案
        if (compareBody != null && compareBody != compareAttrs && compareBody != compareName)
        {
            if (string.IsNullOrEmpty(attrs))
                compareBody.text = nameOrBody ?? "";
            else if (compareName != null)
                compareBody.text = attrs;
            else
                compareBody.text = $"{nameOrBody}\n{attrs}";
        }
    }

    void RefreshButtons()
    {
        var sel = GetSelected();
        bool hasWorn = sel != null && BattleBagSystem.Instance != null
            && BattleBagSystem.Instance.GetEquippedInLogicalSlot(
                WeaponLoadoutRules.IsLoadoutItem(sel)
                    ? WeaponLoadoutRules.ResolveLogicalSlot(sel)
                    : sel.slotType) != null;

        if (primaryLabel != null)
            primaryLabel.text = hasWorn ? "替换" : "装备";

        if (secondaryButton != null) secondaryButton.gameObject.SetActive(true);
        if (secondaryLabel != null)
            secondaryLabel.text = _mode == EquipDropMode.ReplaceWorn ? "丢弃" : "放入背包";
    }

    static void EnsureEquipIcon(EquipInstance eq) => EquipIcons.Resolve(eq);

    /// <summary>获得装备时弹「恭喜获得XXX」庆祝提示（2026-09-17 用户要求）。</summary>
    static void ShowEquipGain(EquipInstance eq)
    {
        if (eq == null) return;
        // 记进本局战报：结算界面只列「本局获得的装备」，不再倒出整个背包
        BattleManager.Instance?.RunStats?.AddEquipGain(eq);
        int atk = 0;
        for (int i = 0; i < eq.attrBonus.Count; i++)
        {
            var b = eq.attrBonus[i];
            if (b.attrType == AttrType.Attack && !b.isPercent) atk += Mathf.RoundToInt(b.value);
        }
        if (eq.globalBonus.attrType == AttrType.Attack && !eq.globalBonus.isPercent)
            atk += Mathf.RoundToInt(eq.globalBonus.value);
        string msg = atk > 0
            ? $"恭喜获得【{eq.equipName}】，攻击+{atk}，实力大增！"
            : $"恭喜获得【{eq.equipName}】，实力大增！";
        GlobalToastUI.Show(msg, true);   // 2026-09-17 用户要求：获得装备弹庆祝提示（2026-10-06 force 弹出）
        // ⚠ 2026-10-07 曾据此句误判为「主人要求去掉播报」而删过一次，已回滚 —— 主人明确说没说过不播报。
    }

    EquipInstance GetSelected()
    {
        if (_selected < 0 || _selected >= _drops.Count) return null;
        return _drops[_selected];
    }

    /// <summary>
    /// 取与给定装备同一个「穿戴槽」上已装备的那件。
    /// 武器必须走 **HeroWeaponRig 的 Attack/Secondary 槽**（与真正穿上身的口径一致），
    /// 不能只按逻辑 MainHand/OffHand 取——攻击手可能是副手，
    /// 那样弹窗里显示的主手就不是玩家手里那把（2026-09-18 修）。
    /// </summary>
    static EquipSlotType ResolveWornSlot(EquipInstance eq)
    {
        if (!WeaponLoadoutRules.IsLoadoutItem(eq)) return eq.slotType;

        var rig = Hero.Instance?.costumeManager?.HandRig ?? default;
        return rig.IsValid
            ? WeaponLoadoutRules.ResolveWearSlot(eq, rig)
            : WeaponLoadoutRules.ResolveLogicalSlot(eq);
    }

    /// <summary>取与给定装备同穿戴槽位上「已装备」的那件，作为推荐对比基线。</summary>
    EquipInstance GetWorn(EquipInstance eq)
    {
        if (eq == null || BattleBagSystem.Instance == null) return null;
        return BattleBagSystem.Instance.GetEquippedInLogicalSlot(ResolveWornSlot(eq));
    }

    void SelectCard(int idx)
    {
        if (idx < 0 || idx >= _drops.Count) return;
        if (_mode != EquipDropMode.ChooseOne) return;
        _selected = idx;
        RefreshCards();
        RefreshCompare();
        RefreshButtons();
    }

    // ===== 按钮 =====

    void OnPrimary()
    {
        var sel = GetSelected();
        if (sel == null)
        {
            UIManager.Instance?.ShowToast("请先选一件装备");
            return;
        }
        var bag = BattleBagSystem.Instance;
        if (bag == null)
        {
            Finish(sel, true);
            return;
        }

        // 装备不进背包（2026-09-15）：直接穿上，被替换下来的旧件自动分解
        if (!bag.TryEquipDirect(sel))
        {
            UIManager.Instance?.ShowToast("这件装备穿不上");
            return;
        }
        ShowEquipGain(sel);
        BattleUI.Instance?.UpdateBackpackGrid();
        Finish(sel, true);
    }

    void OnSecondary()
    {
        var sel = GetSelected();
        var bag = BattleBagSystem.Instance;

        // 装备不进背包（2026-09-15）：不穿 = 直接分解折局内币（2026-10-18 拆分改币），不做二次确认
        if (sel != null && bag != null)
        {
            bag.ScrapEquip(sel);
            BattleUI.Instance?.UpdateBackpackGrid();
        }
        Finish(sel, false);
    }

    void OnClose()
    {
        // 关闭 = 不穿。装备不进背包，所以也直接分解（不再有「留在背包」这条路）
        var sel = GetSelected();
        if (sel != null)
        {
            BattleBagSystem.Instance?.ScrapEquip(sel);
            BattleUI.Instance?.UpdateBackpackGrid();
        }
        Finish(sel, false);
    }

    void Finish(EquipInstance selected, bool equipped)
    {
        if (root != null) root.SetActive(false);
        var cb = _onDone;
        _onDone = null;
        cb?.Invoke(selected, equipped);
        // 替换/装备成功后：Loot 模式直接继续，无需再点「确定」
        if (equipped && BattleLootMode.Active)
            BattleLootMode.Confirm();
    }

    static BattleBagSystem.BackpackItem FindBackpackItem(BattleBagSystem bag, EquipInstance equip)
    {
        var all = bag.GetAllBackpackItems();
        if (all == null) return null;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] != null && all[i].equip == equip) return all[i];
        }
        return null;
    }

    // ===== 绑定 =====

    void Bind()
    {
        if (root == null)
            root = FindDeep(transform, "Root")?.gameObject ?? gameObject;
        if (titleText == null) titleText = FindText("Title");
        if (compareTitle == null) compareTitle = FindText("CompareTitle");
        if (compareBody == null) compareBody = FindText("CompareBody");
        if (comparePanel == null) comparePanel = FindDeep(transform, "ComparePanel")?.gameObject;
        if (comparePanel != null)
        {
            if (compareName == null)
                compareName = FindDeep(comparePanel.transform, "Name")?.GetComponent<Text>();
            if (compareMeta == null)
                compareMeta = FindDeep(comparePanel.transform, "Meta")?.GetComponent<Text>();
            if (compareAttrs == null)
                compareAttrs = FindDeep(comparePanel.transform, "Attrs")?.GetComponent<Text>();
            // 手做 prefab 无 CompareBody 时，用 Attrs 当正文兜底
            if (compareBody == null && compareAttrs != null)
                compareBody = compareAttrs;
        }

        if (closeButton == null) closeButton = FindButton("CloseButton");
        if (primaryButton == null) primaryButton = FindButton("PrimaryButton");
        if (secondaryButton == null) secondaryButton = FindButton("SecondaryButton");
        if (primaryLabel == null && primaryButton != null)
            primaryLabel = primaryButton.GetComponentInChildren<Text>(true);
        if (secondaryLabel == null && secondaryButton != null)
            secondaryLabel = secondaryButton.GetComponentInChildren<Text>(true);

        WireOnce(closeButton, OnClose);
        WireOnce(primaryButton, OnPrimary);
        WireOnce(secondaryButton, OnSecondary);

        if (cards == null) cards = new List<CardRefs>();
        if (cards.Count == 0)
        {
            for (int i = 0; i < 3; i++)
            {
                Transform t = FindDeep(transform, "Card" + i);
                if (t == null) continue;
                cards.Add(new CardRefs
                {
                    root = t.gameObject,
                    background = t.GetComponent<Image>(),
                    icon = FindDeep(t, "Icon")?.GetComponent<Image>(),
                    name = FindDeep(t, "Name")?.GetComponent<Text>(),
                    meta = FindDeep(t, "Meta")?.GetComponent<Text>(),
                    attrs = FindDeep(t, "Attrs")?.GetComponent<Text>(),
                    selectedMark = FindDeep(t, "SelectedMark")?.gameObject,
                    recommendMark = FindDeep(t, "RecommendMark")?.gameObject,
                    newMark = FindDeep(t, "NewMark")?.gameObject
                });
            }
        }
        // Inspector 已填 cards 时也要补全缺失的 Icon 引用
        for (int i = 0; i < cards.Count; i++)
        {
            var c = cards[i];
            if (c == null || c.root == null) continue;
            if (c.icon == null)
                c.icon = FindDeep(c.root.transform, "Icon")?.GetComponent<Image>();
            if (c.name == null)
                c.name = FindDeep(c.root.transform, "Name")?.GetComponent<Text>();
            if (c.meta == null)
                c.meta = FindDeep(c.root.transform, "Meta")?.GetComponent<Text>();
            if (c.attrs == null)
                c.attrs = FindDeep(c.root.transform, "Attrs")?.GetComponent<Text>();
            if (c.recommendMark == null)
                c.recommendMark = FindDeep(c.root.transform, "RecommendMark")?.gameObject;
            if (c.newMark == null)
                c.newMark = FindDeep(c.root.transform, "NewMark")?.gameObject;
        }
        // 点击一律重绑：Inspector 里手填 cards 时也要能选卡
        for (int i = 0; i < cards.Count; i++)
        {
            var c = cards[i];
            if (c == null || c.root == null) continue;
            int idx = i;
            var btn = c.root.GetComponent<Button>();
            if (btn == null) btn = c.root.AddComponent<Button>();
            if (btn.targetGraphic == null) btn.targetGraphic = c.background;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => SelectCard(idx));
        }

        if (root != null && root != gameObject) root.SetActive(false);
    }

    static void WireOnce(Button btn, UnityEngine.Events.UnityAction action)
    {
        if (btn == null) return;
        btn.onClick.RemoveListener(action);
        btn.onClick.AddListener(action);
    }

    Text FindText(string name) => FindDeep(transform, name)?.GetComponent<Text>();
    Button FindButton(string name) => FindDeep(transform, name)?.GetComponent<Button>();

    static Transform FindDeep(Transform parent, string name)
    {
        if (parent == null) return null;
        if (string.Equals(parent.name, name, StringComparison.OrdinalIgnoreCase)) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            var r = FindDeep(parent.GetChild(i), name);
            if (r != null) return r;
        }
        return null;
    }

    static void EnsureEventSystem()
    {
        if (UnityEngine.EventSystems.EventSystem.current != null) return;
        var go = new GameObject("EventSystem");
        go.AddComponent<UnityEngine.EventSystems.EventSystem>();
        go.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
    }

    static string FormatAttrs(EquipInstance eq)
    {
        // 2026-10-09 主人拍板：传奇被动要在 UI 上看得见（skillPassives 数值早已生效，这里只补文字）。
        // 一件装备可能没有 attrBonus 却带着被动，所以「无额外属性」要连被动一起判。
        bool hasPassive = eq != null && eq.skillPassives != null && eq.skillPassives.Count > 0;
        if ((eq?.attrBonus == null || eq.attrBonus.Count == 0) && !hasPassive) return "（无额外属性）";
        var sb = new System.Text.StringBuilder();
        int n = eq.attrBonus != null ? Mathf.Min(6, eq.attrBonus.Count) : 0;
        for (int i = 0; i < n; i++)
        {
            var a = eq.attrBonus[i];
            if (a == null) continue;
            // 2026-10-09 主人拍板：比例属性（isPercent=false + 小数值）按百分比显示，统一走共享口径
            string v = EquipUiText.Value(a.attrType, a.value, a.isPercent);
            sb.Append(EquipUiText.Attr(a.attrType)).Append(" +").Append(v);
            if (i < n - 1) sb.Append('\n');
        }
        AppendPassiveLines(sb, eq);
        return sb.ToString();
    }

    /// <summary>
    /// 2026-10-09 主人拍板：传奇被动要在 UI 上看得见。
    /// 把 skillPassives 逐条追加成「【被动】吸血 6.5%」；没有被动就一行都不加（不显示「【被动】无」）。
    /// 数值渲染沿用本文件 attrBonus 的同一套口径 —— 2026-10-09 起统一走 EquipUiText.Value：
    /// isPercent 乘 100 带 %；比例属性即便 isPercent=false（小数值）也按百分比显示；其余 flat 直接 0.#。
    /// </summary>
    static void AppendPassiveLines(System.Text.StringBuilder sb, EquipInstance eq)
    {
        if (sb == null || eq == null || eq.skillPassives == null) return;
        for (int i = 0; i < eq.skillPassives.Count; i++)
        {
            var p = eq.skillPassives[i];
            if (p == null) continue;
            if (sb.Length > 0) sb.Append('\n');
            string pv = EquipUiText.Value(p.attrType, p.value, p.isPercent);
            sb.Append("【被动】").Append(EquipUiText.Attr(p.attrType)).Append(' ').Append(pv);
        }
    }

    /// <summary>按 attrType 聚合同一装备的属性值（flat / percent 分开两张表，避免混加）。</summary>
    static Dictionary<AttrType, float> AggregateAttrs(EquipInstance eq, bool percent)
    {
        var map = new Dictionary<AttrType, float>();
        if (eq?.attrBonus == null) return map;
        for (int i = 0; i < eq.attrBonus.Count; i++)
        {
            var b = eq.attrBonus[i];
            if (b == null || b.isPercent != percent) continue;
            float cur = 0f;
            map.TryGetValue(b.attrType, out cur);
            map[b.attrType] = cur + b.value;
        }
        return map;
    }

    static void DiffMaps(Dictionary<AttrType, float> nw, Dictionary<AttrType, float> old,
        HashSet<AttrType> improved, HashSet<AttrType> downgraded)
    {
        const float eps = 1e-4f;
        foreach (var kv in nw)
        {
            float o;
            if (old.TryGetValue(kv.Key, out o))
            {
                if (kv.Value > o + eps) improved.Add(kv.Key);
                else if (kv.Value < o - eps) downgraded.Add(kv.Key);
            }
            else
            {
                improved.Add(kv.Key); // 已装备件没有的新属性，算提升
            }
        }
    }

    /// <summary>
    /// 判定新装备相对已装备同部位是否「推荐」（纯提升：至少一项提升、且没有任何一项下降）。
    /// 同时回传提升/下降的属性集合，供高亮使用。
    /// </summary>
    static bool AnalyzeUpgrade(EquipInstance eq, EquipInstance worn,
        out HashSet<AttrType> improved, out HashSet<AttrType> downgraded)
    {
        improved = new HashSet<AttrType>();
        downgraded = new HashSet<AttrType>();
        if (eq == null || worn == null) return false;
        DiffMaps(AggregateAttrs(eq, false), AggregateAttrs(worn, false), improved, downgraded);
        DiffMaps(AggregateAttrs(eq, true), AggregateAttrs(worn, true), improved, downgraded);
        // 推荐：有提升、且没有任何属性变差
        return improved.Count > 0 && downgraded.Count == 0;
    }

    /// <summary>该条属性（同类型且同为 flat/percent）相对已装备件是否提升。</summary>
    static bool IsAttrImproved(AttrBonusData a, EquipInstance worn)
    {
        if (a == null || worn?.attrBonus == null) return false;
        float best = float.MinValue;
        bool found = false;
        for (int i = 0; i < worn.attrBonus.Count; i++)
        {
            var b = worn.attrBonus[i];
            if (b == null || b.attrType != a.attrType || b.isPercent != a.isPercent) continue;
            if (!found || b.value > best) { best = b.value; found = true; }
        }
        return found && a.value > best + 1e-4f;
    }

    /// <summary>带「提升」高亮的属性文本：提升的属性用绿色 ↑ 标出（依赖 Text.supportRichText）。</summary>
    static string FormatAttrsWithDelta(EquipInstance eq, EquipInstance worn)
    {
        // 2026-10-09 主人拍板：传奇被动要在 UI 上看得见（同 FormatAttrs，被动也进这张卡面）。
        bool hasPassive = eq != null && eq.skillPassives != null && eq.skillPassives.Count > 0;
        if ((eq?.attrBonus == null || eq.attrBonus.Count == 0) && !hasPassive) return "（无额外属性）";
        var sb = new System.Text.StringBuilder();
        int n = eq.attrBonus != null ? Mathf.Min(6, eq.attrBonus.Count) : 0;
        for (int i = 0; i < n; i++)
        {
            var a = eq.attrBonus[i];
            if (a == null) continue;
            // 2026-10-09 主人拍板：比例属性（isPercent=false + 小数值）按百分比显示，统一走共享口径
            string v = EquipUiText.Value(a.attrType, a.value, a.isPercent);
            string line = EquipUiText.Attr(a.attrType) + " +" + v;
            if (IsAttrImproved(a, worn))
                line = "<color=#66E06A>↑ " + line + "</color>";
            sb.Append(line);
            if (i < n - 1) sb.Append('\n');
        }
        AppendPassiveLines(sb, eq);
        return sb.ToString();
    }

    // 2026-09-17 删除本地 RarityColor：它的暗色调正好等于 RarityPalette 亮档 ×0.55，
    // 已抽成 RarityPalette.GetDeep 共用。同一份色值不再在两个弹窗里各写一遍。

    // ===== 结构搭建（运行时兜底 + 编辑器生成预制体共用）=====

    /// <summary>在 host 上搭出完整弹窗结构。编辑器生成预制体也走这里，保证两边一致。</summary>
    public static void BuildHierarchy(GameObject host)
    {
        if (host == null) return;

        var canvas = host.GetComponent<Canvas>();
        if (canvas == null) canvas = host.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.BattlePopup);

        if (host.GetComponent<GraphicRaycaster>() == null)
            host.AddComponent<GraphicRaycaster>();

        var rootGo = new GameObject("Root", typeof(RectTransform));
        rootGo.transform.SetParent(host.transform, false);
        Stretch(rootGo.GetComponent<RectTransform>());

        var dim = CreateImage(rootGo.transform, "Dim", new Color(0f, 0f, 0f, 0.72f));
        Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        var panel = CreateImage(rootGo.transform, "Panel", new Color(0.1f, 0.09f, 0.14f, 0.97f));
        var prt = panel.rectTransform;
        prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
        prt.pivot = new Vector2(0.5f, 0.5f);
        prt.anchoredPosition = Vector2.zero;
        prt.sizeDelta = new Vector2(680f, 800f);

        var title = CreateText(panel.transform, "Title", "捡到一件装备", 32, TextAnchor.MiddleCenter);
        var trt = title.rectTransform;
        trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 1f);
        trt.pivot = new Vector2(0.5f, 1f);
        trt.anchoredPosition = new Vector2(0f, -34f);
        trt.sizeDelta = new Vector2(600f, 44f);

        CreateButton(panel.transform, "CloseButton", "×", new Vector2(1f, 1f),
            new Vector2(-36f, -36f), new Vector2(56f, 56f), new Color(0.42f, 0.22f, 0.22f, 1f));

        for (int i = 0; i < 3; i++)
            BuildCard(panel.transform, i);

        var compare = CreateImage(panel.transform, "ComparePanel", new Color(0.14f, 0.18f, 0.22f, 1f));
        var crt = compare.rectTransform;
        crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0f);
        crt.pivot = new Vector2(0.5f, 0f);
        crt.anchoredPosition = new Vector2(0f, 168f);
        crt.sizeDelta = new Vector2(620f, 170f);

        var ct = CreateText(compare.transform, "CompareTitle", "当前已装备", 22, TextAnchor.UpperCenter);
        var ctrt = ct.rectTransform;
        ctrt.anchorMin = ctrt.anchorMax = new Vector2(0.5f, 1f);
        ctrt.pivot = new Vector2(0.5f, 1f);
        ctrt.anchoredPosition = new Vector2(0f, -12f);
        ctrt.sizeDelta = new Vector2(580f, 30f);

        var cb = CreateText(compare.transform, "CompareBody", "", 18, TextAnchor.UpperLeft);
        var cbrt = cb.rectTransform;
        cbrt.anchorMin = cbrt.anchorMax = new Vector2(0.5f, 1f);
        cbrt.pivot = new Vector2(0.5f, 1f);
        cbrt.anchoredPosition = new Vector2(0f, -46f);
        cbrt.sizeDelta = new Vector2(580f, 118f);

        CreateButton(panel.transform, "PrimaryButton", "装备", new Vector2(0.5f, 0f),
            new Vector2(-118f, 54f), new Vector2(220f, 62f), new Color(0.25f, 0.55f, 0.35f, 1f));
        CreateButton(panel.transform, "SecondaryButton", "放入背包", new Vector2(0.5f, 0f),
            new Vector2(118f, 54f), new Vector2(220f, 62f), new Color(0.4f, 0.36f, 0.3f, 1f));

        GameFonts.ApplyToHierarchy(host.transform);
    }

    static void BuildCard(Transform parent, int index)
    {
        var card = CreateImage(parent, "Card" + index, new Color(0.18f, 0.16f, 0.22f, 1f));
        var rt = card.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2((index - 1) * 210f, -14f);
        rt.sizeDelta = new Vector2(196f, 440f);
        card.gameObject.AddComponent<Button>().targetGraphic = card;

        // 选中高亮：子节点必然盖在卡片底图上，所以用半透明描边色，不要实心
        // 想要好看的选中框，把 9 宫格边框图拖到这个 Image 上即可
        var mark = CreateImage(card.transform, "SelectedMark", new Color(1f, 0.86f, 0.4f, 0.22f));
        var mrt = mark.rectTransform;
        mrt.anchorMin = Vector2.zero;
        mrt.anchorMax = Vector2.one;
        mrt.offsetMin = new Vector2(-4f, -4f);
        mrt.offsetMax = new Vector2(4f, 4f);
        mark.raycastTarget = false;
        mark.transform.SetAsFirstSibling();

        var icon = CreateImage(card.transform, "Icon", Color.white);
        var irt = icon.rectTransform;
        irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 1f);
        irt.pivot = new Vector2(0.5f, 1f);
        irt.anchoredPosition = new Vector2(0f, -14f);
        irt.sizeDelta = new Vector2(100f, 100f);
        icon.preserveAspect = true;
        icon.raycastTarget = false;

        AnchorTop(CreateText(card.transform, "Name", "—", 22, TextAnchor.UpperCenter).rectTransform, -122f, 176f, 30f);
        AnchorTop(CreateText(card.transform, "Meta", "", 18, TextAnchor.UpperCenter).rectTransform, -156f, 176f, 26f);
        AnchorTop(CreateText(card.transform, "Attrs", "", 18, TextAnchor.UpperLeft).rectTransform, -188f, 176f, 240f); // 几何与 Prefabs/Battle/EquipDropPopup.prefab 保持一致（卡 440 高、Attrs 框 240 高）

        // 推荐角标：右上角绿色「推荐」小牌，由 RefreshCards 按「提升的属性」控制显隐
        var rec = CreateImage(card.transform, "RecommendMark", new Color(0.12f, 0.62f, 0.22f, 1f));
        var rrt = rec.rectTransform;
        rrt.anchorMin = rrt.anchorMax = new Vector2(1f, 1f);
        rrt.pivot = new Vector2(1f, 1f);
        rrt.anchoredPosition = new Vector2(-8f, -8f);
        rrt.sizeDelta = new Vector2(60f, 28f);
        rec.raycastTarget = false;
        var recLabel = CreateText(rec.transform, "Label", "推荐", 18, TextAnchor.MiddleCenter);
        Stretch(recLabel.rectTransform);
        recLabel.color = Color.white;
        recLabel.raycastTarget = false;
    }

    static void AnchorTop(RectTransform rt, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, y);
        rt.sizeDelta = new Vector2(w, h);
    }

    static void Stretch(RectTransform rt)
    {
        UiFactory.Stretch(rt);
    }

    static Image CreateImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    static Text CreateText(Transform parent, string name, string content, int size, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.text = content;
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.font = GameFonts.GetChinese();
        if (t.font == null) t.font = GameFonts.GetDefault();
        return t;
    }

    static Button CreateButton(Transform parent, string name, string label, Vector2 anchor,
        Vector2 pos, Vector2 size, Color color)
    {
        var img = CreateImage(parent, name, color);
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        var text = CreateText(img.transform, "Label", label, 26, TextAnchor.MiddleCenter);
        Stretch(text.rectTransform);
        return btn;
    }
}
