using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 点装备槽弹出的「单件属性详情框」（T4）。
///
/// <para>视觉对齐 <see cref="EquipReplaceConfirmUI"/> 的 Column 卡片口径（图标 + 名称 + 稀有度框 + 属性一条一行），
/// 同源复用 <see cref="EquipIcons"/> / <see cref="EquipUiText"/> / <see cref="EquipRarityFrame"/> /
/// <see cref="DraftPool.FormatEquipDescLines"/>，不另起一套。</para>
///
/// <para>🔴 与替换弹窗不同：本框<b>带全屏 Dim（raycastTarget=1）</b>，点击 Dim 任意处关闭（满足「点任意地方关闭」）；
/// 不含换/不换按钮、不含战力行、不含「新」角标（单件纯展示）。</para>
///
/// <para>【2026-12-27 主人拍板】装备栏点装备弹出的信息框就是洗炼入口：底部加「洗炼」「取消」两个按钮；
/// 点「洗炼」先校验 <see cref="FeatureUnlock.RefineOpen"/>（通关第 10 关前只提示、不弹洗炼窗），
/// 通过后按装备在 legacyEquipPool 的下标打开 <see cref="EquipRefinePopup"/>（点哪件洗哪件）。</para>
///
/// <para>Canvas 走 <see cref="UICanvasSetup.ApplyPopup"/>（摄像机模式 + 模态），层级高于角色页装备栏
/// （<see cref="GameConfig.UiSort.TownConfirm"/>）。运行时建树，不碰预制体。</para>
/// </summary>
public class EquipDetailPopupUI : MonoBehaviour
{
    static EquipDetailPopupUI _inst;

    GameObject _root;
    Button _dimBtn;
    Image _iconbg;
    Image _icon;
    Text _name;
    Text _info;
    Text _desc;
    Button _btnRefine;
    Button _btnCancel;
    EquipInstance _currentEq;

    public static void Show(EquipInstance eq)
    {
        var ui = Ensure();
        if (ui == null || eq == null) return;
        ui.Fill(eq);
    }

    static EquipDetailPopupUI Ensure()
    {
        if (_inst != null) return _inst;

        var go = new GameObject("EquipDetailPopupUI", typeof(RectTransform));
        DontDestroyOnLoad(go);
        var canvas = go.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.TownConfirm);
        var ui = go.AddComponent<EquipDetailPopupUI>();
        ui.Build();
        _inst = ui;
        return ui;
    }

    void Build()
    {
        _root = new GameObject("Root", typeof(RectTransform));
        _root.transform.SetParent(transform, false);
        Stretch(_root.GetComponent<RectTransform>());

        // 全屏遮罩（点任意处关闭）
        var dim = UiFactory.NewImage(_root.transform, "Dim", new Color(0f, 0f, 0f, 0.7f));
        Stretch(dim.rectTransform);
        dim.raycastTarget = true;
        _dimBtn = dim.gameObject.AddComponent<Button>();
        _dimBtn.targetGraphic = dim;
        _dimBtn.onClick.AddListener(Hide);

        // 金色外框（垫在卡片后）——【2026-12-27 加高】底部给「洗炼/取消」按钮留位
        var frame = UiFactory.NewImage(_root.transform, "Frame", new Color(0.90f, 0.74f, 0.32f, 1f));
        var frt = frame.rectTransform;
        frt.anchorMin = frt.anchorMax = new Vector2(0.5f, 0.5f);
        frt.sizeDelta = new Vector2(368f, 568f);
        frame.raycastTarget = false;

        // 深色卡片（不挡射线 → 点卡片也透到 Dim 关闭）
        var card = UiFactory.NewImage(_root.transform, "Card", new Color(0.14f, 0.14f, 0.17f, 0.98f));
        var crt = card.rectTransform;
        crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
        crt.sizeDelta = new Vector2(360f, 560f);
        card.raycastTarget = false;

        // 稀有度框（图标底）
        _iconbg = UiFactory.NewImage(crt, "Iconbg", Color.white);
        var ibRt = _iconbg.rectTransform;
        ibRt.anchorMin = ibRt.anchorMax = new Vector2(0.5f, 1f);
        ibRt.pivot = new Vector2(0.5f, 1f);
        ibRt.sizeDelta = new Vector2(150f, 150f);
        ibRt.anchoredPosition = new Vector2(0f, -50f);
        _iconbg.preserveAspect = true;
        _iconbg.raycastTarget = false;

        // 图标
        _icon = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
        _icon.transform.SetParent(_iconbg.transform, false);
        var iRt = _icon.rectTransform;
        iRt.anchorMin = iRt.anchorMax = iRt.pivot = new Vector2(0.5f, 0.5f);
        iRt.sizeDelta = new Vector2(120f, 120f);
        _icon.preserveAspect = true;
        _icon.raycastTarget = false;

        // 名称（稀有度上色）
        _name = UiFactory.NewText(crt, "Name", "", 26, TextAnchor.MiddleCenter);
        var nRt = _name.rectTransform;
        nRt.anchorMin = nRt.anchorMax = new Vector2(0.5f, 1f);
        nRt.pivot = new Vector2(0.5f, 1f);
        nRt.sizeDelta = new Vector2(330f, 40f);
        nRt.anchoredPosition = new Vector2(0f, -215f);
        _name.raycastTarget = false;

        // 稀有度 / 星级
        _info = UiFactory.NewText(crt, "Info", "", 22, TextAnchor.MiddleCenter);
        var i2Rt = _info.rectTransform;
        i2Rt.anchorMin = i2Rt.anchorMax = new Vector2(0.5f, 1f);
        i2Rt.pivot = new Vector2(0.5f, 1f);
        i2Rt.sizeDelta = new Vector2(330f, 30f);
        i2Rt.anchoredPosition = new Vector2(0f, -255f);
        _info.raycastTarget = false;

        // 属性（一条一行）——锚顶部，底部给「洗炼/取消」按钮留位（不再与稀有度行重叠）
        _desc = UiFactory.NewText(crt, "Desc", "", 24, TextAnchor.UpperLeft);
        var dRt = _desc.rectTransform;
        dRt.anchorMin = dRt.anchorMax = new Vector2(0.5f, 1f);
        dRt.pivot = new Vector2(0.5f, 1f);
        dRt.sizeDelta = new Vector2(320f, 180f);
        dRt.anchoredPosition = new Vector2(0f, -288f);
        _desc.raycastTarget = false;

        // 【2026-12-27 主人拍板】底部两个按钮：洗炼（左，金）/ 取消（右，灰蓝）；洗炼 = 洗炼功能入口
        _btnRefine = MakeButton(crt, "BtnRefine", "洗炼", new Vector2(-82f, 16f),
            new Color(0.90f, 0.74f, 0.32f, 1f), OnRefineClicked);
        _btnCancel = MakeButton(crt, "BtnCancel", "取消", new Vector2(82f, 16f),
            new Color(0.42f, 0.44f, 0.50f, 1f), Hide);

        gameObject.SetActive(false);
    }

    /// <summary>运行时建一个纯色按钮（Image 挡射线 + Button + 居中文字 Label），返回 Button。</summary>
    static Button MakeButton(Transform parent, string name, string label, Vector2 anchoredPos, Color color,
        UnityEngine.Events.UnityAction onClick)
    {
        var img = UiFactory.NewImage(parent, name, color);
        img.raycastTarget = true;
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(150f, 62f);
        rt.anchoredPosition = anchoredPos;
        var btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        if (onClick != null) btn.onClick.AddListener(onClick);
        var txt = UiFactory.NewText(rt, "Label", label, 26, TextAnchor.MiddleCenter);
        var trt = txt.rectTransform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        return btn;
    }

    /// <summary>点「洗炼」：未解锁（通关第 10 关前）只提示不打开；否则关信息框 → 按该装备在仓库的下标打开洗炼弹窗。</summary>
    void OnRefineClicked()
    {
        if (_currentEq == null) return;
        if (!FeatureUnlock.RefineOpen(SaveSystem.Instance != null ? SaveSystem.Instance.Data : null))
        {
            GlobalToastUI.Show(FeatureUnlock.RefineLockHint());
            return;
        }
        int poolIndex = EquipRefinePopup.FindPoolIndex(_currentEq);
        if (poolIndex < 0)
        {
            // 起步套等未入库存档的装备洗了也无法写回（WriteBackToPool 无记录），直接提示不打开
            GlobalToastUI.Show("该装备未存入仓库，无法洗炼");
            return;
        }
        Hide();
        EquipRefinePopup.Create(null, poolIndex);
    }

    void Fill(EquipInstance eq)
    {
        _currentEq = eq;
        // 图标 / 框体
        var sp = EquipIcons.Resolve(eq);
        _icon.sprite = sp;
        _icon.enabled = sp != null;
        _iconbg.sprite = EquipRarityFrame.SpriteOf(eq.rarity);
        _iconbg.enabled = true;

        // 名称 + 稀有度上色
        _name.text = EquipUiText.EquipTitle(eq);
        EquipUiText.ApplyRarityColor(_name, eq.rarity);

        // 稀有度（2026-11-23 主人拍板「武器装备不要出现星级」：删 ★N，只留稀有度；强化 >0 才显示 +N）
        _info.text = eq.enhanceLevel > 0
            ? $"{EquipUiText.RarityName(eq.rarity)}　+{eq.enhanceLevel}"
            : EquipUiText.RarityName(eq.rarity);
        EquipUiText.ApplyRarityColor(_info, eq.rarity);

        // 属性一条一行（与替换弹窗同源）
        var lines = DraftPool.FormatEquipDescLines(eq);
        _desc.text = lines.Count > 0 ? string.Join("\n", lines.ToArray()) : "（无附加属性）";

        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        GameFonts.ApplyToHierarchy(transform);
    }

    void Hide()
    {
        if (this == null) return;
        if (_root != null) _root.SetActive(false);
        gameObject.SetActive(false);
    }

    static void Stretch(RectTransform rt)
    {
        if (rt == null) return;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
