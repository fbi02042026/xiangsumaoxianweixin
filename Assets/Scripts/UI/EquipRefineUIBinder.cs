using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// 装备洗练弹窗 · 纯绑定层（2026-12-11 重写，对齐主人替换后的 EquipRefinePopup.prefab）。
/// <para>prefab 固定摆 3 行（属性1/2/3），每行：属性名 / 初始属性（当前值）/ 洗练后属性 / 箭头 / 未锁(含子级已锁)。
/// 有几条词条显示几行，多的隐藏。主人 12-11 澄清：洗练是整条属性重洗，没有「洗练后」对比列——
/// 「洗练后属性」「箭头」节点恒定隐藏，行里只显示当前值。</para>
/// <para>品质上色（主人 12-11）：装备框 / 装备名 / 属性名+数值 一律按装备品质走 RarityPalette；
/// 核心词条（isCore）固定橙金色。装备名节点 prefab 没摆，运行时补建。</para>
/// <para>职责只有两件：① 按真实节点填文本/切显隐；② 接锁点击和三个按钮。数值与洗练逻辑一律不在此类——
/// 由外部（EquipRefinePopup）注入数据快照和回调，本类不认识 EquipInstance / 存档 / 资源。</para>
/// <para>【2026-12-27 断链贴图修复】原 prefab 的 13 个 sprite guid 在本仓库 .meta 里全部 MISSING
/// （prefab 也写不了 56 字符 guid）→ Bind 时按 Resources 路径赋图（同 AvatarSelectPopup / GlobalToastUI 口径），
/// 只赋 sprite/type，不改节点位置、尺寸与颜色；属性图标由 RowData.icon 传入，缺图则该行图标隐藏。</para>
/// </summary>
public class EquipRefineUIBinder : MonoBehaviour
{
    public const int MAX_ROWS = 3;

    // ── 贴图按 Resources 路径运行时赋图（2026-12-27）──
    const string ArtCommon = "UI/Art/Common/";
    const string ArtIcons = "UI/Art/Icons/Common/";
    /// <summary>原 d09b0c4b = 天赋_0006_属性底（属性行底 / 消耗条底共用），九宫格边 43/28/47/49。</summary>
    const string ArtRowBg = "UI/Art/Talent/天赋_0006_属性底";

    /// <summary>一行的数据快照：属性名 + 当前值文本（洗练即整条重洗，无前后对比列）+ 是否锁定 + 是否核心词条。</summary>
    [Serializable]
    public class RowData
    {
        public string attrName;
        public string valueText;
        public bool locked;
        public bool isCore;
        /// <summary>该行属性图标（Resources/UI/Art/Icons/属性图标；没有对应图就传 null，行内图标隐藏）。</summary>
        public Sprite icon;
        /// <summary>【2026-12-27 词条池统一】词条品质 1~5（AffixQuality，与 Rarity 同号；0 = 老存档未标记 → 沿用装备品质色）。</summary>
        public int affixQuality;
        public RowData(string name, string value, bool isLocked, bool core, Sprite attrIcon = null, int quality = 0)
        {
            attrName = name; valueText = value; locked = isLocked; isCore = core; icon = attrIcon; affixQuality = quality;
        }
    }

    // 外部注入的回调（纯 UI 事件，参数 = 行下标）
    public UnityAction<int> OnLockToggled;
    public UnityAction OnRefine;
    public UnityAction OnClose;
    public UnityAction OnCancel;

struct RowView
{
    public GameObject root;
    public Text nameText;
    public Text valueText;      // 初始属性（洗练前后共用此列，洗练即整条重洗）
    public GameObject afterNode; // 洗练后属性节点——按主人 12-11 澄清：整条重洗、无对比列，恒定隐藏
    public GameObject arrow;     // 箭头同上，恒定隐藏
    public GameObject unlocked;
    public GameObject locked;
    public Image iconImage;      // 行首属性图标（prefab 里叫 CostIcon，原图 39466088 = 属性图标/攻击）
    public Button lockButton;
}

    readonly RowView[] _rows = new RowView[MAX_ROWS];
    Text _costNum;
    Text _goldNum;
    Button _btnRefine;
    Button _btnClose;
    Button _btnCancel;
    RectTransform _btnCancelRt;
    Vector2 _cancelHomePos;
    bool _cancelHomeCaptured;
    Image _equipIcon;       // EquipSlot/icon：装备本体图标（运行时由 EquipIcons.Resolve 传入）
    bool _bound;

    // 装备品质上色（主人 12-11 要求：装备框 / 装备名 / 属性字都按品质着色）
    Image _equipFrame;      // EquipSlot 上的框 Image（按品质染色）
    Text _equipName;        // 装备名（框下方，运行时补建节点）

    /// <summary>由 EquipRefinePopup.Create 调一次：绑定固定节点 + 接按钮。重复调用幂等。</summary>
    public void Bind()
    {
        if (_bound) return;
        _bound = true;

        var box = Deep(transform, "Box");
        if (box == null) { Debug.LogError("[EquipRefineUIBinder] 找不到 Box（不兜底）"); return; }

        // 断链贴图按 Resources 路径赋图（只赋 sprite/type，不动排版与颜色）
        ApplyArt(box);

        var attrList = Deep(box, "AttrList");
        // 三行是 Box 的直接子节点（属性1/2/3），AttrList 只是布局锚点，不是父节点。
        for (int i = 0; i < MAX_ROWS; i++)
        {
            var rowGo = Deep(box, "属性" + (i + 1));
            if (rowGo == null) { Debug.LogError("[EquipRefineUIBinder] 找不到行 属性" + (i + 1) + "（不兜底）"); continue; }
            var rv = new RowView
            {
                root = rowGo.gameObject,
                nameText = TextOf(rowGo, "属性"),
                valueText = TextOf(rowGo, "初始属性"),
                afterNode = ChildGo(rowGo, "洗练后属性"),
                arrow = ChildGo(rowGo, "箭头"),
                unlocked = ChildGo(rowGo, "未锁"),
                locked = ChildGo(rowGo, "未锁/已锁"),
                iconImage = IconImageOf(rowGo),
            };
            // 主人 12-11 澄清：洗练是整条属性重洗，没有「洗练后」对比列——这两个节点恒定隐藏。
            if (rv.afterNode != null) rv.afterNode.SetActive(false);
            if (rv.arrow != null) rv.arrow.SetActive(false);
            // 锁默认关：子级「已锁」初始强制隐藏（prefab 里可能是亮的）。
            if (rv.locked != null) rv.locked.SetActive(false);
            // 子级「已锁」盖在父按钮上，Image raycastTarget 默认 1 会吃掉点击——锁上后点不回来。
            // 运行时关掉，让点击穿透回「未锁」父按钮（不改 prefab）。
            var lockImg = rv.locked != null ? rv.locked.GetComponent<Image>() : null;
            if (lockImg != null) lockImg.raycastTarget = false;
            int index = i;
            var lockTf = Child(rowGo, "未锁");
            if (lockTf != null)
            {
                rv.lockButton = lockTf.GetComponent<Button>();
                if (rv.lockButton == null) rv.lockButton = lockTf.gameObject.AddComponent<Button>();
                rv.lockButton.targetGraphic = lockTf.GetComponent<Image>();
                rv.lockButton.onClick.AddListener(() => { if (OnLockToggled != null) OnLockToggled(index); });
            }
            _rows[i] = rv;
        }

        var cost = Deep(box, "Cost");
        _costNum = cost != null ? TextOf(cost, "CostNum") : null;
        _goldNum = cost != null ? TextOf(cost, "GoldNum") : null;

        // 装备框（EquipSlot 上的 Image）：按品质染色。找不到不兜底报错。
        var slot = Deep(box, "EquipSlot");
        if (slot != null)
        {
            _equipFrame = slot.GetComponent<Image>();
            if (_equipFrame == null) Debug.LogError("[EquipRefineUIBinder] EquipSlot 上没有 Image 组件（装备框染色不生效，不兜底）");
            _equipName = EnsureNameNode(slot);
            var iconTf = Child(slot, "icon");
            _equipIcon = iconTf != null ? iconTf.GetComponent<Image>() : null;
        }
        else Debug.LogError("[EquipRefineUIBinder] 找不到 EquipSlot（不兜底）");
        _btnRefine = ButtonOf(box, "BtnRefine");
        _btnClose = ButtonOf(box, "BtnClose");
        _btnCancel = ButtonOf(box, "BtnCancel");
        _btnCancelRt = _btnCancel != null ? _btnCancel.transform as RectTransform : null;

        if (_btnRefine != null) _btnRefine.onClick.AddListener(() => { if (OnRefine != null) OnRefine(); });
        if (_btnClose != null) _btnClose.onClick.AddListener(() => { if (OnClose != null) OnClose(); });
        if (_btnCancel != null) _btnCancel.onClick.AddListener(() => { if (OnCancel != null) OnCancel(); });

        if (_costNum == null || _goldNum == null)
            Debug.LogError("[EquipRefineUIBinder] 消耗数字节点缺失（不兜底）");
    }

    /// <summary>填一行数据（只显示当前值；rows.Count 超过 3 时只显示前 3 行，不多造）。</summary>
    public void SetRows(IList<RowData> rows, Rarity rarity)
    {
        if (!_bound) Bind();
        int n = rows != null ? Mathf.Min(rows.Count, MAX_ROWS) : 0;
        for (int i = 0; i < MAX_ROWS; i++)
        {
            var rv = _rows[i];
            if (rv.root == null) continue;
            bool visible = i < n;
            rv.root.SetActive(visible);
            if (!visible) continue;

            var d = rows[i];
            if (rv.nameText != null) rv.nameText.text = d.attrName ?? "";
            if (rv.valueText != null) rv.valueText.text = d.valueText ?? "";
            // 行首属性图标：有图才显示，没对应图（属性图标目录只有 7 张）隐藏，不拿「攻击」图冒充别的属性
            if (rv.iconImage != null)
            {
                rv.iconImage.sprite = d.icon;
                rv.iconImage.gameObject.SetActive(d.icon != null);
            }
            // 【2026-12-27 词条池统一】词条行按「词条品质」着色（1~5 与 Rarity 同号，可直接取 RarityPalette）；
            // 老存档词条 affixQuality=0 无记录 → 沿用装备品质色（与旧版显示一致）；核心词条（=传奇词条）固定橙金。
            Color c = d.isCore
                ? RarityPalette.Legendary
                : d.affixQuality >= (int)Rarity.Common && d.affixQuality <= (int)Rarity.Legendary
                    ? RarityPalette.Get((Rarity)d.affixQuality)
                    : RarityPalette.Get(rarity);
            if (rv.nameText != null) rv.nameText.color = c;
            if (rv.valueText != null) rv.valueText.color = c;
            ApplyLock(rv, d.locked);
        }
    }

    /// <summary>装备本体图标（EquipSlot/icon）：由外部用 EquipIcons.Resolve 取好传入；null 则隐藏占位。</summary>
    public void SetEquipIcon(Sprite icon)
    {
        if (!_bound) Bind();
        if (_equipIcon == null) return;
        _equipIcon.sprite = icon;
        _equipIcon.gameObject.SetActive(icon != null);
    }

    /// <summary>装备框 + 装备名按品质上色（主人 12-11：框、名字、属性字同色系）。</summary>
    public void SetEquipQuality(Rarity rarity, string equipName)
    {
        if (!_bound) Bind();
        Color c = RarityPalette.Get(rarity);
        if (_equipFrame != null) _equipFrame.color = c;
        if (_equipName != null)
        {
            _equipName.text = equipName ?? "";
            _equipName.color = c;
        }
    }

    /// <summary>装备名节点：prefab 里没摆，运行时补建一个（幂等：已有就复用）。挂在 EquipSlot 下方。</summary>
    Text EnsureNameNode(Transform slot)
    {
        if (slot == null) return null;
        var exist = slot.Find("EquipName");
        if (exist != null) return exist.GetComponent<Text>();
        var go = new GameObject("EquipName", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(slot, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -6f);
        rt.sizeDelta = new Vector2(240f, 34f);
        return go.GetComponent<Text>();
    }

    /// <summary>只改某行锁定态（点锁时局部刷新，不整表重建）。</summary>
    public void SetLock(int index, bool locked)
    {
        if (index < 0 || index >= MAX_ROWS) return;
        ApplyLock(_rows[index], locked);
    }

    /// <summary>
    /// 锁态刷新（主人 12-11 澄清）：「未锁」是按钮宿主，恒定显示；
    /// 只有它的子级「已锁」跟着点按亮灭，默认是关的（未锁定）。
    /// </summary>
    void ApplyLock(RowView rv, bool locked)
    {
        if (rv.locked != null) rv.locked.SetActive(locked);
    }

    /// <summary>刷新消耗数字（递增石消耗由外部 EquipReforgeSystem.NextStoneCostFor(品质) 提供）。</summary>
    public void SetCost(int stoneCount, long goldCount)
    {
        if (!_bound) Bind();
        if (_costNum != null) _costNum.text = "x" + stoneCount;
        if (_goldNum != null) _goldNum.text = "x" + goldCount;
    }

    /// <summary>次数用完时禁用洗练按钮，避免点了白扣。</summary>
    public void SetRefineEnabled(bool enabled)
    {
        if (_btnRefine != null) _btnRefine.interactable = enabled;
    }

    /// <summary>
    /// 【2026-12-27 主人拍板「点了五次后把洗炼按钮隐藏，把取消按钮居中」】达洗练次数上限时：
    /// 隐藏「洗练」按钮、「取消」按钮移到面板水平居中（BtnCancel 锚点 x=0.5 → anchoredPosition.x=0）；
    /// 未达上限还原显示与原位置。幂等，每次 Refresh 都按状态调。
    /// </summary>
    public void SetRefineMaxed(bool maxed)
    {
        if (!_bound) Bind();
        if (_btnRefine != null)
        {
            _btnRefine.gameObject.SetActive(!maxed);
            _btnRefine.interactable = !maxed;
        }
        if (_btnCancelRt != null)
        {
            if (!_cancelHomeCaptured)
            {
                _cancelHomePos = _btnCancelRt.anchoredPosition;
                _cancelHomeCaptured = true;
            }
            _btnCancelRt.anchoredPosition = maxed ? new Vector2(0f, _cancelHomePos.y) : _cancelHomePos;
        }
    }

    // ---- 断链贴图：按 Resources 路径赋图（2026-12-27，只赋 sprite/type，不动排版与颜色）----
    void ApplyArt(Transform box)
    {
        // 窗体底 / 标题横幅 / 关闭
        AssignSprite(box, ArtCommon + "通用窗体1", Image.Type.Sliced);
        AssignSprite(Deep(box, "Header"), ArtCommon + "洗练标题", Image.Type.Simple, keepAspect: true);
        AssignSprite(Deep(box, "BtnClose"), ArtCommon + "关闭", Image.Type.Simple);

        // 装备格 + 占位图标（真图标由 SetEquipIcon 传）
        AssignSprite(Deep(box, "EquipSlot"), ArtCommon + "图标框", Image.Type.Simple);

        // 三条属性行：行底 + 未锁/已锁（行首属性图标在 SetRows 里按属性赋）
        for (int i = 1; i <= MAX_ROWS; i++)
        {
            var row = Deep(box, "属性" + i);
            if (row == null) continue;
            AssignSprite(row, ArtRowBg, Image.Type.Sliced);
            AssignSprite(Child(row, "未锁"), ArtIcons + "银锁", Image.Type.Simple);
            AssignSprite(Child(row, "未锁/已锁"), ArtIcons + "金锁", Image.Type.Simple);
        }

        // 消耗条：底 + 底标 + 洗练石（蓝晶体带锤，主人指定）+ 金币
        var cost = Deep(box, "Cost");
        if (cost != null)
        {
            AssignSprite(cost, ArtRowBg, Image.Type.Sliced);
            AssignSprite(Child(cost, "bg"), ArtRowBg, Image.Type.Sliced);
            AssignSprite(Child(cost, "CostIcon"), ArtIcons + "icon_weapon_enhance", Image.Type.Simple);
            AssignSprite(Child(cost, "GoldIcon"), ArtIcons + "icon_gold", Image.Type.Simple);
        }

        // 底部按钮：取消 / 洗练（专用洗练按钮图，不带字，文字由 Label 子节点显示）
        AssignSprite(Deep(box, "BtnCancel"), ArtCommon + "取消按钮", Image.Type.Simple);
        AssignSprite(Deep(box, "BtnRefine"), ArtCommon + "洗练按钮", Image.Type.Simple);
    }

    static void AssignSprite(Transform node, string resPath, Image.Type type, bool keepAspect = false)
    {
        if (node == null) return;
        var img = node.GetComponent<Image>();
        if (img == null) return;
        var sp = Resources.Load<Sprite>(resPath);
        if (sp == null)
        {
            Debug.LogError("[EquipRefineUIBinder] 缺图：Resources/" + resPath + "（不兜底）");
            return;
        }
        img.sprite = sp;
        img.type = type;
        img.preserveAspect = keepAspect;
    }

    /// <summary>行首属性图标节点（prefab 里命名 CostIcon，在「属性N」直接子级）。</summary>
    static Image IconImageOf(Transform row)
    {
        var t = Child(row, "CostIcon");
        return t != null ? t.GetComponent<Image>() : null;
    }

    // ---- 只读节点工具（Transform.Find 返回 Transform，不能 as GameObject）----
    static Transform Deep(Transform root, string name)
    {
        if (root == null) return null;
        var direct = root.Find(name);
        if (direct != null) return direct;
        for (int i = 0; i < root.childCount; i++)
        {
            var hit = Deep(root.GetChild(i), name);
            if (hit != null) return hit;
        }
        return null;
    }

    static Transform Child(Transform root, string path)
    {
        if (root == null) return null;
        var t = root.Find(path);
        return t;
    }

    /// <summary>按名字取子节点 GameObject（Transform.Find 返回 Transform，不能直接赋给 GameObject 字段）。</summary>
    static GameObject ChildGo(Transform root, string path)
    {
        var t = Child(root, path);
        return t != null ? t.gameObject : null;
    }

    static Text TextOf(Transform root, string name)
    {
        var t = Child(root, name);
        if (t == null) return null;
        return t.GetComponent<Text>();
    }

    static Button ButtonOf(Transform root, string name)
    {
        var t = Child(root, name);
        if (t == null) return null;
        return t.GetComponent<Button>();
    }
}
