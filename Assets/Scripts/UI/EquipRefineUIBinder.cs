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
/// <para>🔴 不给节点赋图：prefab 里美术已摆好且 guid 可用；56 字符 guid 的图走路径加载是图片的事，这里不碰。</para>
/// </summary>
public class EquipRefineUIBinder : MonoBehaviour
{
    public const int MAX_ROWS = 3;

    /// <summary>一行的数据快照：属性名 + 当前值文本（洗练即整条重洗，无前后对比列）+ 是否锁定 + 是否核心词条。</summary>
    [Serializable]
    public class RowData
    {
        public string attrName;
        public string valueText;
        public bool locked;
        public bool isCore;
        public RowData(string name, string value, bool isLocked, bool core)
        {
            attrName = name; valueText = value; locked = isLocked; isCore = core;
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
    public Button lockButton;
}

    readonly RowView[] _rows = new RowView[MAX_ROWS];
    Text _costNum;
    Text _goldNum;
    Button _btnRefine;
    Button _btnClose;
    Button _btnCancel;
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
        }
        else Debug.LogError("[EquipRefineUIBinder] 找不到 EquipSlot（不兜底）");
        _btnRefine = ButtonOf(box, "BtnRefine");
        _btnClose = ButtonOf(box, "BtnClose");
        _btnCancel = ButtonOf(box, "BtnCancel");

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
            Color c = d.isCore ? RarityPalette.Legendary : RarityPalette.Get(rarity);
            if (rv.nameText != null) rv.nameText.color = c;
            if (rv.valueText != null) rv.valueText.color = c;
            ApplyLock(rv, d.locked);
        }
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

    /// <summary>刷新消耗数字（递增石消耗由外部 EquipReforgeSystem.NextStoneCost 提供）。</summary>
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
