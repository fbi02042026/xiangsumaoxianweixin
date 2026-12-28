using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 体力通用确认弹窗（2026-10-18 主人拍板）：邮件领取体力 / 背包使用体力药水 共用。
/// 场景：体力将超出上限时，提示「多余的会浪费」，玩家确认后才执行。
///
/// 【2026-10-18 主人拍板「EvacuateConfirmPopup 设置成默认的弹窗形式，类似窗体都用它」】
/// → 本弹窗弃用旧的纯色块运行时建树，改挂全项目默认弹窗预制体
/// <see cref="EvacuateConfirmPopupUI.PrefabPath"/>（Root/Dim/Panel/Title/Body/双按钮 同一套美术）。
/// 与战斗撤离弹窗的两点差别：① 不动 Time.timeScale（体力确认在城镇流程里，撤离才定格战斗）；
/// ② 层级走 TownConfirm(910)——严格高于 TownPopup(900)/RewardPopup(905)，否则从设置弹窗（900）里打开时
/// 排序不定、点击被设置弹窗全屏 Dim 吃掉（2026-10-19 清除数据确认框点不动事故）。标题钉死「体力提示」，正文/确认键文案由调用方传。
/// </summary>
public static class StaminaConfirmPopup
{
    static GameObject _host;
    static GameObject _rootPanel;
    static Text _title;
    static Text _body;
    static Text _okLabel;
    static Text _cancelLabel;
    static Button _okBtn;
    static Button _cancelBtn;
    static Button _dimBtn;
    static Action _onOk;
    /// <summary>
    /// 【2026-11-02】副按钮（取消位）的回调。null = 老语义（点副按钮/点暗底只关窗，什么都不做）。
    /// 只有 <see cref="ShowChoice"/> 会填它 —— 那种场景下两个按钮都是「前进选项」，
    /// 比如裂隙进本时的「继续第 N 层 / 从头开始」。
    /// </summary>
    static Action _onCancel;
    /// <summary>【2026-11-15】点暗底放弃时的可选回调（仅裂隙进本确认用，默认 null = 老语义只关窗）。</summary>
    static Action _onDimDismiss;
    /// <summary>
    /// 【2026-11-29 里程商店装备进化】确认后是否保持弹窗打开（默认 false = 老语义先关再回调）。
    /// 进化场景需要连点：成功后回调内原地刷新标题/正文/按钮为下一档，玩家不用反复开关窗。
    /// </summary>
    static bool _keepOpenOnOk;
    /// <summary>【2026-11-29】弹窗底框换图（里程商店用宠物头像框）：只改运行时实例，关窗/下次开窗还原预制体图。</summary>
    static Image _panelImg;
    static Sprite _panelPrefabSprite;
    static float _panelPrefabPpu;

    // 双按钮临时几何（里程商店「上移 + 收拢」）：真值在 Bind 时从预制体捕获，关窗/下次开窗还原
    static RectTransform _cancelRt;
    static float _okPrefabAnchorX, _cancelPrefabAnchorX, _okPrefabY, _cancelPrefabY;

    // 标题临时下移（里程商店专用）：真值在 Bind 时从预制体捕获，关窗/下次开窗还原
    static RectTransform _titleRt;
    static float _titlePrefabY;

    // 进化弹窗价格行（里程商店专用）：文本+图标挂 Panel、按钮上方（2026-11-29 主人截图反馈「50点数放到购买按钮上面」）。
    // 运行时建，关窗/下次开窗收起；其它弹窗不传 priceText，行为不变。
    // 【2026-12-22】带价格行的弹窗底框自适应多算这一行占位（44 行高 + 4 呼吸），防两行正文时压字。
    const float PriceRowBlock = 48f;
    static Text _priceRowText;
    static Image _priceIcon;

    // 单按钮告知模式的几何快照（第一次切单按钮前从预制体捕获，切回双按钮时原样还原）
    static RectTransform _okRt;
    static bool _okGeoSaved;
    static Vector2 _okAnchorMin;
    static Vector2 _okAnchorMax;
    static Vector2 _okPos;
    static bool _singleButton;
    static float _singleButtonDrop;

    // 【2026-12-27 主人拍板】背包道具图标告知窗专用排版（浅米九宫格底框 spriteBorder 88/80/88/80）：
    // 标题/正文/按钮全部落在米色内框里，不压金边；标题加粗深棕+浅奶油描边，正文深棕、数量行深琥珀。
    // 只作用于道具图标点开的告知窗（城镇仓库/战斗背包统一走 BackpackGridVisual → ShowItemNotice），
    // 体力/清除数据/撤离/里程商店等其它弹窗零改动。
    const float ItemBorderTop = 80f;        // 底框上金边（九宫格顶边）
    const float ItemBorderSide = 88f;       // 底框左右金边（九宫格左右边）
    const float ItemTitleY = -94f;          // 内框顶(80) + 14 呼吸
    const float ItemBodyY = -150f;          // 标题底(138) + 12 呼吸
    const float ItemBodyWidth = 316f;       // 内框宽 520-88*2=344，左右各留 14 呼吸
    const float ItemButtonY = 96f;          // 内框底(80) + 16 呼吸
    const float ItemBottomBreathing = 24f;  // 正文末行 → 按钮顶缘呼吸（含按钮 1.7 缩放留量）
    const int ItemTitleFontSize = 34;
    const int ItemBodyFontSize = 26;
    /// <summary>【2026-12-27 主人指定】道具告知窗底框（512×768，spriteBorder 88/80/88/80，微信端 ASTC 6x6 / 512）。</summary>
    const string ItemPanelBgRes = "UI/Art/Common/道具信息框";
    static Sprite _itemPanelBgSprite;

    static Sprite ItemPanelBgSprite()
    {
        if (_itemPanelBgSprite == null)
        {
            _itemPanelBgSprite = Resources.Load<Sprite>(ItemPanelBgRes);
            if (_itemPanelBgSprite == null)
                Debug.LogError("[StaminaConfirmPopup] 道具告知窗底框缺图 Resources/" + ItemPanelBgRes);
        }
        return _itemPanelBgSprite;
    }

    // 底框自适应：面板 → 首次收紧前捕获的预制体原始尺寸（2026-10-24 主人拍板）。
    // 换实例/重建后是新引用自动重捕；旧实例的残留条目随域重载清掉，量级个位数无害。
    // 【2026-10-24】原 2026-10-21 的告知模式排版快照（_bodyAlignPrefab 等四件套）已随
    // 「全弹窗统一排版」拍板删除：两套排版合成一套，无需再快照还原。
    static readonly Dictionary<Transform, Vector2> _panelPrefabSizes = new Dictionary<Transform, Vector2>();

    /// <summary>弹确认框：body 提示文案（含会浪费多少点），okLabel 确认键文字，onConfirm 点确认后回调。
    /// 标题沿用「体力提示」。</summary>
    public static void Show(string body, string okLabel, Action onConfirm)
        => Show("体力提示", body, okLabel, onConfirm);

    /// <summary>带标题版本（2026-10-19）：设置弹窗「清除数据」等通用确认复用同一套默认弹窗预制体，
    /// 体力线三个调用点走上面的旧签名不受影响。</summary>
    public static void Show(string title, string body, string okLabel, Action onConfirm,
        int sortingOrder = GameConfig.UiSort.TownConfirm)
    {
        Ensure();
        if (_rootPanel == null) return;
        ApplySingleButton(false);   // 双按钮确认框（体力/清除数据）：取消键必须在
        ApplyNoticeIcon(null);      // 上一次图标/道具告知若未收窗，这里还原正文位 + 收图标
        ApplyPanelSprite(null);     // 还原预制体底框（防上次里程商店换图残留）
        ApplyButtonLayout(0f, 0f);  // 还原预制体按钮位
        ApplySingleButtonDrop(0f);  // 还原单按钮下压量
        ApplyTitleDrop(0f);         // 还原预制体标题位
        ApplyPriceRow(null, null, 0f, 0f);   // 收起里程价格行（防上次进化窗残留）
        if (_title != null) _title.text = title ?? "体力提示";
        if (_body != null) _body.text = body ?? "";
        if (_okLabel != null) _okLabel.text = okLabel ?? "确认";
        if (_cancelLabel != null) _cancelLabel.text = "取消";
        ApplyUnifiedTextStyle(_title, _body);   // 2026-10-24 统一排版（先设行距再算底框自适应）
        _onOk = onConfirm;
        _onCancel = null;           // 普通确认框：副按钮仍是「取消」语义（只关窗）
        _onDimDismiss = null;
        _keepOpenOnOk = false;      // 普通确认框保持老语义；只有 ShowChoice 显式传 true 才连点
        _okGray = false;            // 每次开窗还原置灰钩子（竞技场商店按当次余额重新决定）
        ApplyOkGray();
        _rootPanel.SetActive(true);
        ApplyPanelFit();
        _host.transform.SetAsLastSibling();
        var canvas = _host.GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.RefreshPopup(canvas, sortingOrder);
    }

    /// <summary>
    /// 【2026-11-02 主人拍板】通用**双选**框：主/副两个按钮各带一个回调，副按钮语义由调用方定。
    /// <para>主人原话「下次进的时候可以选择是否从头开始还是继续上回的第 X 层开始」——
    /// 这种场景下副按钮写「取消」会让人以为点了就不进本，所以文案必须由调用方给全。</para>
    /// <para>【2026-11-02 晚改版】无限裂隙进本确认改成「是否返回上回保存点继续」，
    /// 副按钮就是真「暂不进入」（onCancel 传 null 即可，只关窗）。</para>
    /// <para>点暗底 = 视同放弃（只关窗，不触发 onCancel）：进本这类流程玩家点外面就是想退出，
    /// 别替他做选择。</para>
    /// </summary>
    /// <param name="okLabel">主按钮（右侧）文案，如「继续第 11 层」。</param>
    /// <param name="cancelLabel">副按钮（左侧）文案，如「暂不进入」。</param>
    /// <param name="keepOpenOnOk">true = 确认后不关窗，由 onOk 原地刷新内容（里程装备连续进化用）；默认 false 行为不变。</param>
    /// <param name="icon">非空时在正文上方显示装备图标（里程商店进化预览用）；默认 null 行为不变。</param>
    /// <param name="panelSprite">非空时替换底框图（里程商店用宠物头像框）；默认 null 用预制体原图。</param>
    /// <param name="minPanelHeight">0 = 沿用底框自适应；&gt;0 = 该窗至少这么高（里程商店头像框比例用）。</param>
    /// <param name="panelPpu">0 = 预制体原值；里程商店按主人截图设为 0.41。</param>
    /// <param name="bodyExtraShift">图标模式下正文再下移量（给图标框留位）。</param>
    /// <param name="bodyShift">正文单独再下移量（图标/框不动）；0 = 其它弹窗行为不变。</param>
    /// <param name="iconFrame">非空时垫在图标下方当稀有度图标框。</param>
    /// <param name="buttonLift">双按钮整体上移量；0 = 预制体位。</param>
    /// <param name="buttonCenter">双按钮锚点收拢到的 x（如 0.30）；0 = 预制体位。</param>
    /// <param name="titleDrop">标题下移量；0 = 预制体位（其它弹窗默认不受影响）。</param>
    /// <param name="priceLabel">按钮上方的价格行文本（富文本，如「需 50」）；null = 不显示（其它弹窗默认不受影响）。</param>
    /// <param name="priceIcon">价格行文本后的里程点数图标；null = 不显示。</param>
    public static void ShowChoice(string title, string body, string okLabel, string cancelLabel,
        Action onOk, Action onCancel, Action onDimDismiss = null, bool keepOpenOnOk = false,
        Sprite icon = null, Sprite panelSprite = null, float minPanelHeight = 0f, float panelPpu = 0f,
        float bodyExtraShift = 0f, Sprite iconFrame = null, float buttonLift = 0f, float buttonCenter = 0f,
        float titleDrop = 0f, Sprite priceIcon = null, float bodyShift = 0f, string priceLabel = null,
        Color? titleColor = null)
    {
        Ensure();
        if (_rootPanel == null)
        {
            // 弹窗不可用（预制体缺失，Ensure 里已 LogError）：**不能静默什么都不做** ——
            // 进本流程靠这个回调往下走，吞掉就变成「点开始没反应」。退化成默认选项。
            onOk?.Invoke();
            return;
        }
        ApplySingleButtonDrop(0f);  // 还原单按钮下压量
        ApplySingleButton(false);   // 双钮
        ApplyNoticeIcon(icon, bodyExtraShift, iconFrame, bodyShift);
        ApplyPanelSprite(panelSprite, panelPpu);
        ApplyButtonLayout(buttonLift, buttonCenter);
        ApplyTitleDrop(titleDrop);
        if (_title != null) _title.text = title ?? "";
        if (_body != null) _body.text = body ?? "";
        if (_okLabel != null) _okLabel.text = okLabel ?? "确定";
        if (_cancelLabel != null) _cancelLabel.text = cancelLabel ?? "取消";
        ApplyUnifiedTextStyle(_title, _body);
        // 【2026-11-29 主人「品阶是白的话为什么标题是绿的」】颜色跟着本次目标品阶走：
        // 不传 = 沿用统一报喜金（其它弹窗零改动）；里程兑换弹窗传品阶色，白阶就是白。
        if (titleColor.HasValue && _title != null) _title.color = titleColor.Value;
        ApplyPriceRow(priceLabel, priceIcon, buttonLift, buttonCenter);   // 价格行挂按钮上方（与正文互不挤占）
        // 【2026-12-22 排版收口】底框自适应把价格行算进占位：两行正文时价格行原来会压上正文底边
        // 约 16px。只有「传了 priceLabel」的弹窗（技能购买 / 里程商店）多长 48px，其余弹窗零改动。
        float priceBlock = !string.IsNullOrEmpty(priceLabel) ? PriceRowBlock : 0f;
        _onOk = onOk;
        _onCancel = onCancel;
        _onDimDismiss = onDimDismiss;
        _keepOpenOnOk = keepOpenOnOk;
        _okGray = false;
        ApplyOkGray();
        _rootPanel.SetActive(true);
        // extraMaxHeight 只抬高「允许涨高的上限」（图标模式），bottomBlock 才是真正把占位算进 fit 的（价格行）。
        ApplyPanelFit(icon != null ? NoticeIconBlock : 0f, priceBlock);
        ApplyPanelMinHeight(minPanelHeight);
        _host.transform.SetAsLastSibling();
        var canvas = _host.GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.RefreshPopup(canvas, GameConfig.UiSort.TownConfirm);
    }

    /// <summary>
    /// 【2026-10-20 主人拍板「这个界面用通用弹窗」】纯告知型**单按钮**模式：
    /// 底框 / 标题 / 正文 / 层级全部沿用默认弹窗预制体（EvacuateConfirmPopup），
    /// 只把「继续（取消）」那个副按钮收起来、确认键从预制体的 0.28 位置挪到中轴 ——
    /// 告知型没有「取消」这个语义，留两个按钮会让人以为要选什么。
    /// 几何只在运行时挪，关闭时原样还原，绝不改预制体（铁律 3）。
    ///
    /// 【2026-10-21 主人拍板】告知型排版也走同一套快照：正文改居中 + 行距 1.2、标题改报喜金。
    /// 原因：长文案左对齐 + 行距 1.0 在 460 宽里挤成六行、正文底几乎贴确认键；
    /// 报喜型弹窗的武器名也要单独拎出来（品质色 + 放大），所以正文本身改成居中排。
    /// 【2026-10-24 主人拍板】这套排版已升级为全弹窗统一排版（见 <see cref="ApplyUnifiedTextStyle"/>），
    /// 双按钮/告知不再两套来回切，快照还原机制删除。
    /// </summary>
    public static void ShowNotice(string title, string body, string okLabel, Action onClose)
    {
        ShowNotice(title, body, okLabel, onClose, null, false);
    }

    /// <summary>
    /// 【2026-12-27 主人拍板】背包道具图标告知窗专用出口：标题上提、按钮下压，
    /// 城镇仓库与战斗背包全部复用同一套（BackpackGridVisual 单点接入）；其它通用告知窗零改动。
    /// </summary>
    public static void ShowItemNotice(string title, string body, string okLabel, Action onClose)
    {
        ShowNotice(title, body, okLabel, onClose, null, true);
    }

    // ── 告知窗图标扩展（2026-10-29 晚主人拍板：排行榜奖励弹窗放当月限定武器图标）──
    // 图标运行时建树挂 Panel（不改预制体，铁律 3）；正文整体下移让出图标区，
    // 关窗/下次开窗按预制体真值还原（快照只捕一次）。底盘自适应允许按图标占位涨高。
    const float NoticeIconSize = 72f;
    const float NoticeIconBlock = 88f;   // 图标区占位（图 72 + 呼吸）
    const float NoticeFrameSize = 88f;   // 稀有度图标框（图 72 + 8 呼吸，下缘正好接正文）
    static RectTransform _noticeIcon;
    static RectTransform _noticeIconFrame;
    static float _bodyPrefabY = float.NaN;   // 预制体正文起点 y（首次捕获）
    static Vector2 _bodyPrefabSize;          // 预制体正文宽高（道具告知窗收窄到内框后还原）
    static FontStyle _titlePrefabStyle;
    static int _titlePrefabFontSize;
    static int _bodyPrefabFontSize;

    /// <summary>
    /// 带图标告知（可选重载）：icon 传 null 时与四参版完全一致。
    /// 图标挂在正文上方居中；正文下移 <see cref="NoticeIconBlock"/>，底框按占位允许涨高。
    /// </summary>
    public static void ShowNotice(string title, string body, string okLabel, Action onClose, Sprite icon, Color? titleColor = null)
    {
        ShowNotice(title, body, okLabel, onClose, icon, false, titleColor);
    }

    static void ShowNotice(string title, string body, string okLabel, Action onClose, Sprite icon, bool itemNotice, Color? titleColor = null)
    {
        Ensure();
        if (_rootPanel == null)
        {
            // 【2026-11-02】与 ShowChoice 同款兜底：告知窗也常被当成「流程中间的一站」
            //（如「获得 → 出生点已保存 → 继续下一层」），吞掉回调就会卡住整条链。
            Debug.LogError("[StaminaConfirmPopup] 告知窗建不出来，直接放行后续流程");
            onClose?.Invoke();
            return;
        }
        ApplyButtonLayout(0f, 0f);  // 先还原双钮几何，再让 ApplySingleButton 居中确认键
        ApplySingleButtonDrop(0f);  // 还原单按钮下压量
        ApplyTitleDrop(0f);         // 还原预制体标题位
        ApplyPriceRow(null, null, 0f, 0f);   // 收起里程价格行
        ApplySingleButton(true);
        if (itemNotice)
        {
            // 道具信息框九宫格上/下金边 80px：标题/正文/按钮全部收进米色内框，不压金边
            ApplySingleButtonDrop(_okPos.y - ItemButtonY);
            ApplyTitleOffset(ItemTitleY - _titlePrefabY);
        }
        ApplyPanelSprite(itemNotice ? ItemPanelBgSprite() : null);   // 道具告知窗换主人指定底框，其它告知窗用预制体原图
        if (_title != null) _title.text = title ?? "";
        if (_body != null) _body.text = body ?? "";
        if (_okLabel != null) _okLabel.text = okLabel ?? "确认";
        ApplyNoticeIcon(icon);      // 先按预制体真值还原正文位（含图标模式让位）
        if (itemNotice && _body != null)
        {
            var bodyRt = _body.rectTransform;
            bodyRt.anchoredPosition = new Vector2(bodyRt.anchoredPosition.x, ItemBodyY);
            bodyRt.sizeDelta = new Vector2(ItemBodyWidth, _bodyPrefabSize.y);
        }
        ApplyUnifiedTextStyle(_title, _body);   // 2026-10-24 统一排版（先设行距再算底框自适应）
        if (titleColor.HasValue && _title != null) _title.color = titleColor.Value;   // 2026-12-28：技能未解锁信息框按品阶上色
        if (itemNotice) ApplyItemNoticeTextStyle(_title, _body);   // 浅米底框专用深棕字/加粗/描边
        _onOk = onClose;
        _onCancel = null;           // 告知窗没有副按钮语义
        _onDimDismiss = null;
        _okGray = false;            // 告知窗无置灰语义，开窗强制还原（防上次商店置灰残留）
        ApplyOkGray();
        _rootPanel.SetActive(true);
        // 道具信息框上下金边各 80，需要比通用弹窗更高的上限，避免按钮压到正文或金边
        ApplyPanelFit(itemNotice ? 60f : (icon != null ? NoticeIconBlock : 0f),
            itemNotice ? ItemBottomBreathing : 0f);
        _host.transform.SetAsLastSibling();
        var canvas = _host.GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.RefreshPopup(canvas, GameConfig.UiSort.TownConfirm);
    }

    /// <summary>告知窗图标显隐 + 正文让位（唯一出口；icon=null 时还原预制体正文位）。</summary>
    static void ApplyNoticeIcon(Sprite icon, float extraShift = 0f, Sprite iconFrame = null, float bodyShift = 0f)
    {
        bool iconMode = icon != null;
        if (_body != null)
        {
            if (float.IsNaN(_bodyPrefabY))
                _bodyPrefabY = _body.rectTransform.anchoredPosition.y;   // 首次捕获预制体真值
            var bodyRt = _body.rectTransform;
            // bodyShift 只动正文：主人要「正文往下、图标不动」，图标坐标仍只吃 extraShift。
            bodyRt.anchoredPosition = new Vector2(bodyRt.anchoredPosition.x,
                iconMode ? _bodyPrefabY - NoticeIconBlock - extraShift - Mathf.Max(0f, bodyShift) : _bodyPrefabY);
        }
        if (!iconMode)
        {
            if (_noticeIcon != null) _noticeIcon.gameObject.SetActive(false);
            if (_noticeIconFrame != null) _noticeIconFrame.gameObject.SetActive(false);
            return;
        }
        if (_noticeIcon == null)
        {
            var go = new GameObject("NoticeIcon", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_body != null ? _body.transform.parent : _rootPanel.transform, false);
            _noticeIcon = go.GetComponent<RectTransform>();
            // 与 Body 同框（顶锚）——FitPanelToBody 的 topOffset 口径即「面板顶沿 → 正文起点」，
            // 图标也按面板顶沿定位，避免 Body 是顶锚、图标居中锚导致的坐标系错位。
            _noticeIcon.anchorMin = _noticeIcon.anchorMax = new Vector2(0.5f, 1f);
            _noticeIcon.pivot = new Vector2(0.5f, 1f);
        }
        _noticeIcon.gameObject.SetActive(true);
        // pivot 在顶边：anchoredPosition.y 就是图标顶边，不能再减一个图标高度（那样图标会整块压在正文上）。
        _noticeIcon.anchoredPosition = new Vector2(0f, _bodyPrefabY - 8f - extraShift);
        _noticeIcon.sizeDelta = new Vector2(NoticeIconSize, NoticeIconSize);
        var img = _noticeIcon.GetComponent<Image>();
        img.sprite = icon;
        img.preserveAspect = true;
        img.raycastTarget = false;

        // 稀有度图标框垫在图标下面：框 88、图 72，同轴居中。
        // 【2026-11-29 修正「为什么不显示图标」】框中心是实心深底（EquipRarityFrame 注释），
        // 必须作为图标的**兄弟节点且排在图标之前**（先绘制）。原来 SetParent(_noticeIcon)
        // 把框做成图标子节点 → 子节点永远画在父 Image 之上，实心框把武器图整个盖住，
        // 截图里只剩灰方块。绝不改回子节点。
        if (_noticeIconFrame == null)
        {
            var frameGo = new GameObject("NoticeIconFrame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(_noticeIcon.parent, false);
            frameGo.transform.SetAsFirstSibling();
            _noticeIconFrame = frameGo.GetComponent<RectTransform>();
            _noticeIconFrame.anchorMin = _noticeIconFrame.anchorMax = new Vector2(0.5f, 1f);
            _noticeIconFrame.pivot = new Vector2(0.5f, 1f);
            _noticeIconFrame.sizeDelta = new Vector2(NoticeFrameSize, NoticeFrameSize);
            var frameImg = frameGo.GetComponent<Image>();
            frameImg.preserveAspect = true;
            frameImg.raycastTarget = false;
        }
        _noticeIconFrame.gameObject.SetActive(iconFrame != null);
        if (iconFrame != null)
        {
            var frameImg = _noticeIconFrame.GetComponent<Image>();
            frameImg.sprite = iconFrame;
            // 顶锚：框顶 = 图顶 + (88-72)/2，框与图的中心才重合
            _noticeIconFrame.anchoredPosition = new Vector2(0f,
                _noticeIcon.anchoredPosition.y + (NoticeFrameSize - NoticeIconSize) * 0.5f);
        }
    }

    /// <summary>底框换图 / PPU 唯一出口：null 与 0 = 还原预制体原值与原图，不改 Image.type（贴图自带九宫格边）。</summary>
    static void ApplyPanelSprite(Sprite sprite, float ppu = 0f)
    {
        if (_panelImg == null) return;
        _panelImg.sprite = sprite != null ? sprite : _panelPrefabSprite;
        _panelImg.pixelsPerUnitMultiplier = ppu > 0f ? ppu : _panelPrefabPpu;
    }

    /// <summary>双按钮几何唯一出口：lift=0 且 center=0 时按预制体真值还原（锚点 x 对称收拢、y 整体上移）。</summary>
    static void ApplyButtonLayout(float lift, float center)
    {
        if (_okRt == null || _cancelRt == null) return;
        float okX = center > 0f ? center : _okPrefabAnchorX;
        float cancelX = center > 0f ? 1f - center : _cancelPrefabAnchorX;
        _okRt.anchorMin = _okRt.anchorMax = new Vector2(okX, 0f);
        _okRt.anchoredPosition = new Vector2(0f, _okPrefabY + lift);
        _cancelRt.anchorMin = _cancelRt.anchorMax = new Vector2(cancelX, 0f);
        _cancelRt.anchoredPosition = new Vector2(0f, _cancelPrefabY + lift);
    }

    /// <summary>标题下移唯一出口：drop=0 还原预制体真值（其它弹窗不传，行为不变）。</summary>
    static void ApplyTitleDrop(float drop)
    {
        ApplyTitleOffset(-Mathf.Max(0f, drop));
    }

    /// <summary>标题偏移唯一出口：offset &gt; 0 上提、0 还原预制体真值（道具告知窗上提用）。</summary>
    static void ApplyTitleOffset(float offset)
    {
        if (_titleRt == null) return;
        _titleRt.anchoredPosition = new Vector2(_titleRt.anchoredPosition.x,
            _titlePrefabY + offset);
    }

    /// <summary>单按钮竖直偏移唯一出口：drop&gt;0 下压、drop&lt;0 上抬、0 还原预制体位（道具告知窗用）。</summary>
    static void ApplySingleButtonDrop(float drop)
    {
        _singleButtonDrop = drop;
        if (_singleButton && _okRt != null && _okGeoSaved)
            _okRt.anchoredPosition = new Vector2(0f, _okPos.y - drop);
    }

    /// <summary>
    /// 【2026-11-29 主人反馈「把 50 点数放到购买按钮上面 / 图标大点」】价格行唯一出口：
    /// 整行（文本 + 里程图标）挂 Panel 底锚、按钮正上方居中；label=null 收起。不改 prefab。
    /// 价格行与正文分离，正文行数变化不再挤占按钮区。
    /// </summary>
    static void ApplyPriceRow(string label, Sprite icon, float buttonLift, float buttonCenter)
    {
        bool show = !string.IsNullOrEmpty(label) && _rootPanel != null;
        var panel = _rootPanel != null ? _rootPanel.transform.Find("Panel") : null;
        if (show && panel != null && _priceRowText == null)
        {
            _priceRowText = UiFactory.NewText(panel, "MileagePriceRow", "", 25, TextAnchor.MiddleCenter);
            var rt = _priceRowText.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);   // Panel 底锚，与按钮同坐标系
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(300f, 44f);
        }
        if (show && panel != null && _priceIcon == null)
        {
            _priceIcon = UiFactory.NewImage(panel, "MileagePriceIcon", Color.white);
            var rt = _priceIcon.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(40f, 40f);   // 主人：图标大点（原 26）
            _priceIcon.preserveAspect = true;
        }
        if (_priceRowText == null && _priceIcon == null) return;
        if (_priceRowText != null) _priceRowText.gameObject.SetActive(show);
        if (_priceIcon != null) _priceIcon.gameObject.SetActive(show && icon != null);
        if (!show) return;

        _priceRowText.text = label;
        _priceRowText.color = RarityPalette.Gold;
        // 2026-11-29「50和图标离很远」：MiddleLeft + 固定宽300 + pivot0.5 → 文字实际左移 (300-textW)/2，
        // 图标却按 textW 定位，两者拉开上百像素；MiddleCenter 才与下方 rowLeft+textW 的图标定位对齐。
        _priceRowText.alignment = TextAnchor.MiddleCenter;
        _priceRowText.supportRichText = true;
        // 按钮锚 y = 预制体 28 + lift；按钮顶缘 = 锚 y + 实高（33×1.7）；价格行中心再抬 8px 呼吸。
        float btnH = _okRt != null ? _okRt.rect.height * _okRt.localScale.y : 56.1f;   // rect.height=33，×1.7 才是实高
        float btnTop = _okPrefabY + buttonLift + btnH;
        float rowY = btnTop + 8f + 22f;
        // 整行居中：文本 preferredWidth + 图标宽 40 + 间距 6，文本从整行左缘起。
        Canvas.ForceUpdateCanvases();
        float textW = _priceRowText.preferredWidth;
        float iconW = icon != null ? 40f : 0f;
        float gap = icon != null ? 6f : 0f;
        float totalW = textW + gap + iconW;
        // 【2026-11-29 主人「需50放到购买按钮上面」】整行中心跟「购买」按钮同一锚点，
        // 不再写死面板中轴（双按钮收拢到 0.30 后，中轴正好落在两钮之间）。
        float rowCenterX = 0f;
        if (_okRt != null)
        {
            var panelRt = _okRt.parent as RectTransform;
            float panelW = panelRt != null ? panelRt.rect.width : 520f;
            rowCenterX = (_okRt.anchorMin.x - 0.5f) * panelW;
        }
        float rowLeft = rowCenterX - totalW * 0.5f;
        var trt = _priceRowText.rectTransform;
        trt.anchoredPosition = new Vector2(rowLeft + textW * 0.5f, rowY);
        if (icon != null)
        {
            _priceIcon.sprite = icon;
            _priceIcon.rectTransform.anchoredPosition =
                new Vector2(rowLeft + textW + gap + iconW * 0.5f, rowY);
        }
    }

    /// <summary>
    /// 单/双按钮切换的唯一出口。切单按钮：隐藏 ContinueButton、确认键居中（y 保持预制体值）；
    /// 切回双按钮：按首次捕获的预制体几何原样还原。重复调用同一状态直接返回（幂等）。
    /// </summary>
    static void ApplySingleButton(bool on)
    {
        if (_singleButton == on) return;
        _singleButton = on;

        if (_okRt != null && !_okGeoSaved)
        {
            _okAnchorMin = _okRt.anchorMin;
            _okAnchorMax = _okRt.anchorMax;
            _okPos = _okRt.anchoredPosition;
            _okGeoSaved = true;
        }
        if (_cancelBtn != null)
            _cancelBtn.gameObject.SetActive(!on);
        if (_okRt == null || !_okGeoSaved) return;

        if (on)
        {
            _okRt.anchorMin = _okRt.anchorMax = new Vector2(0.5f, 0f);
            _okRt.anchoredPosition = new Vector2(0f, _okPos.y);
        }
        else
        {
            _okRt.anchorMin = _okAnchorMin;
            _okRt.anchorMax = _okAnchorMax;
            _okRt.anchoredPosition = _okPos;
        }
    }

    /// <summary>
    /// 默认弹窗文字排版的唯一出口（2026-10-24 主人拍板「调用默认弹窗的里面文字都要用
    /// 统一的优化后的排版」）：标题报喜金 <see cref="RarityPalette.Gold"/>、正文居中 + 行距 1.2
    /// —— 即 2026-10-21 暮火之杖告知窗那套优化排版，如今全弹窗统一。
    /// 原双按钮/告知两套排版与配套快照还原机制（ApplyNoticeStyle）随之删除，不再来回切。
    /// 排版每次开窗直接设，无需关窗还原；体力/清除数据/解锁格子/告知窗/撤离弹窗共用。
    /// </summary>
    public static void ApplyUnifiedTextStyle(Text title, Text body)
    {
        if (title != null)
        {
            title.color = RarityPalette.Gold;
            // 道具告知窗留下的加粗/字号/描边，必须在本实例上还原（其它弹窗零影响）
            if (title == _title)
            {
                title.fontStyle = _titlePrefabStyle;
                title.fontSize = _titlePrefabFontSize;
                var ol = title.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
            }
        }
        if (body != null)
        {
            body.alignment = TextAnchor.UpperCenter;
            body.lineSpacing = 1.2f;
            // 道具告知窗留下的深棕字 / 收窄正文宽，必须在本实例上还原（其它弹窗零影响）
            if (body == _body)
            {
                body.fontSize = _bodyPrefabFontSize;
                body.color = Color.white;
                body.rectTransform.sizeDelta = _bodyPrefabSize;
            }
        }
    }

    /// <summary>
    /// 【2026-12-27 浅米道具信息框专用文字样式】深棕加粗标题 + 奶油 1px 描边、深棕正文，
    /// 对比度 8~10:1，替代深底弹窗的浅金/白字。只在 ShowItemNotice 路径调用。
    /// </summary>
    static void ApplyItemNoticeTextStyle(Text title, Text body)
    {
        if (title != null)
        {
            title.color = RarityPalette.ParchmentTitle;
            title.fontStyle = FontStyle.Bold;
            title.fontSize = ItemTitleFontSize;
            var ol = title.GetComponent<Outline>() ?? title.gameObject.AddComponent<Outline>();
            ol.effectColor = RarityPalette.ParchmentOutline;
            ol.effectDistance = new Vector2(1f, -1f);
            ol.enabled = true;
        }
        if (body != null)
        {
            body.color = RarityPalette.ParchmentBody;
            body.fontSize = ItemBodyFontSize;
            body.lineSpacing = 1.3f;
        }
    }

    /// <summary>
    /// 【2026-10-24 主人拍板「默认弹窗排版空隙太多，底框可以缩放拉伸」】
    /// 预制体 Panel 高 440 是按告知窗长文案留的，一行确认语底下空一大块（截图实例：解锁背包格子）。
    /// 底框九宫格切片本就可拉伸 → 按正文实际高度收紧中间空档：标题/正文锚顶不动、按钮锚底随底边上移。
    /// 几何真值全部取自预制体节点本身（正文起点 y、按钮底缘 y + 实高），不写死尺寸；
    /// 只缩不涨 —— 长文案算出来比预制体高时钳回预制体值，告知窗六行排版不受影响。
    /// 默认弹窗底框自适应的唯一出口：本类全家（体力/清除数据/解锁格子/告知窗）与
    /// EvacuateConfirmPopupUI（撤离弹窗共用同一预制体）都走这里。
    /// 节点缺了就不动（保持预制体原样 440，弹窗功能不受影响）。
    /// </summary>
    public static void FitPanelToBody(RectTransform panel, Text body, RectTransform bottomButton, float extraMaxHeight = 0f, float bottomBlock = 0f)
    {
        if (panel == null || body == null || bottomButton == null) return;
        float topOffset = -body.rectTransform.anchoredPosition.y;      // 面板顶沿 → 正文起点（预制体 -100）
        float buttonZone = bottomButton.anchoredPosition.y
                         + bottomButton.rect.height;                   // 面板底沿 → 按钮顶缘（预制体 28 + 33×1.7 ≈ 84，rect 已含缩放）
        if (!_panelPrefabSizes.TryGetValue(panel, out var prefabSize))
        {
            prefabSize = panel.sizeDelta;                              // 首次见到这块面板 → 记预制体原始尺寸
            _panelPrefabSizes[panel] = prefabSize;
        }
        // bottomBlock：按钮区上方另挂的整行占位（价格行 44 + 呼吸），默认 0 = 老行为一字不变。
        float fit = topOffset + body.preferredHeight + 36f + buttonZone + bottomBlock;   // 正文与按钮顶缘之间留 36 设计像素呼吸
        panel.sizeDelta = new Vector2(prefabSize.x, Mathf.Min(prefabSize.y + extraMaxHeight, fit));
    }

    /// <summary>本类入口的薄适配：用已绑定的 Panel/Body/确认键做底框自适应（extraMaxHeight：图标模式允许的额外高度；bottomBlock：按钮上方整行占位如价格行）。</summary>
    static void ApplyPanelFit(float extraMaxHeight = 0f, float bottomBlock = 0f)
    {
        var panel = _rootPanel != null ? _rootPanel.transform.Find("Panel") as RectTransform : null;
        FitPanelToBody(panel, _body, _okRt, extraMaxHeight, bottomBlock);
    }

    /// <summary>【2026-11-29】里程商店头像框专用加高：底图 150×175 在 520 宽下被压扁，抬到 560 恢复比例。
    /// 只在此窗调用，其它弹窗仍走 FitPanelToBody 的预制体尺寸。</summary>
    static void ApplyPanelMinHeight(float minHeight)
    {
        if (minHeight <= 0f) return;
        var panel = _rootPanel != null ? _rootPanel.transform.Find("Panel") as RectTransform : null;
        if (panel == null || panel.sizeDelta.y >= minHeight) return;
        var size = panel.sizeDelta;
        size.y = minHeight;
        panel.sizeDelta = size;
    }

    public static void Close()
    {
        if (_rootPanel != null) _rootPanel.SetActive(false);
        ApplyNoticeIcon(null);      // 收窗还原正文位 + 收图标（下次体力/清除数据等无图标告知不受污染）
        ApplyPanelSprite(null);     // 底框还原预制体图 + PPU
        ApplyButtonLayout(0f, 0f);  // 按钮还原预制体位
        ApplySingleButtonDrop(0f);  // 单按钮下压量还原
        ApplyTitleDrop(0f);         // 标题还原预制体位
        ApplyPriceRow(null, null, 0f, 0f);   // 里程价格行收起
        ApplySingleButton(false);   // 收窗即还原，下次撤离/体力确认仍是双按钮
        _onOk = null;
        _onCancel = null;
        _onDimDismiss = null;
        _keepOpenOnOk = false;
    }

    /// <summary>
    /// 弹窗当前是否开着。点暗底默认只关窗；【2026-11-15】ShowChoice 可另给 onDimDismiss，
    /// 让裂隙进本这类「点外面就是放弃」的流程在暗底路径上也能收尾（不带时行为与原来完全一致）。
    /// 「直达预览」的弹窗已关对账仍走这里。
    /// </summary>
    public static bool IsOpen => _rootPanel != null && _rootPanel.activeSelf;

    /// <summary>【2026-11-29】当前弹窗图标节点（里程商店进化特效挂这里才有弹窗层级）；无图标时为 null。</summary>
    public static Transform NoticeIconRoot =>
        _noticeIcon != null && _noticeIcon.gameObject.activeSelf ? _noticeIcon : null;

    static void Ensure()
    {
        // Unity 假 null：场景切换/域重载后 _host 被销毁会走重建
        if (_host != null) return;

        var prefab = Resources.Load<GameObject>(EvacuateConfirmPopupUI.PrefabPath);
        if (prefab == null)
        {
            // 不静默跳过（铁律 14）：缺默认弹窗预制体必须喊出来
            Debug.LogError("[StaminaConfirm] 找不到默认弹窗预制体 Resources/" +
                           EvacuateConfirmPopupUI.PrefabPath + "，体力确认弹窗不可用");
            return;
        }

        _host = UnityEngine.Object.Instantiate(prefab);
        _host.name = "StaminaConfirmPopup";
        UnityEngine.Object.DontDestroyOnLoad(_host);
        var canvas = _host.GetComponent<Canvas>();
        if (canvas == null) canvas = _host.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.TownConfirm, UICanvasSetup.ResolveUiCamera());

        Bind();
        Wire();
        if (_rootPanel != null) _rootPanel.SetActive(false);
    }

    static void Bind()
    {
        var rootT = _host.transform.Find("Root")?.gameObject;
        _rootPanel = rootT != null ? rootT : _host;
        var panelRt = FindDeep(_rootPanel.transform, "Panel");
        _panelImg = panelRt != null ? panelRt.GetComponent<Image>() : null;
        _panelPrefabSprite = _panelImg != null ? _panelImg.sprite : null;
        _panelPrefabPpu = _panelImg != null ? _panelImg.pixelsPerUnitMultiplier : 1f;
        _noticeIconFrame = null;
        _title = FindDeep(_rootPanel.transform, "Title")?.GetComponent<Text>();
        _titleRt = _title != null ? _title.rectTransform : null;
        _titlePrefabY = _titleRt != null ? _titleRt.anchoredPosition.y : 0f;
        _titlePrefabStyle = _title != null ? _title.fontStyle : FontStyle.Normal;
        _titlePrefabFontSize = _title != null ? _title.fontSize : 30;
        _body = FindDeep(_rootPanel.transform, "Body")?.GetComponent<Text>();
        _bodyPrefabSize = _body != null ? _body.rectTransform.sizeDelta : new Vector2(460f, 240f);
        _bodyPrefabFontSize = _body != null ? _body.fontSize : 25;
        _bodyPrefabY = float.NaN;   // 重建后从头捕获预制体正文真值
        _okBtn = FindDeep(_rootPanel.transform, "EvacuateButton")?.GetComponent<Button>();
        _cancelBtn = FindDeep(_rootPanel.transform, "ContinueButton")?.GetComponent<Button>();
        _okRt = _okBtn != null ? _okBtn.transform as RectTransform : null;
        _cancelRt = _cancelBtn != null ? _cancelBtn.transform as RectTransform : null;
        _okPrefabAnchorX = _okRt != null ? _okRt.anchorMin.x : 0.28f;
        _cancelPrefabAnchorX = _cancelRt != null ? _cancelRt.anchorMin.x : 0.72f;
        _okPrefabY = _okRt != null ? _okRt.anchoredPosition.y : 28f;
        _cancelPrefabY = _cancelRt != null ? _cancelRt.anchoredPosition.y : 28f;
        _dimBtn = FindDeep(_rootPanel.transform, "Dim")?.GetComponent<Button>();
        _okLabel = FindDeep(_rootPanel.transform, "EvacuateButton")?.Find("Label")?.GetComponent<Text>();
        _cancelLabel = FindDeep(_rootPanel.transform, "ContinueButton")?.Find("Label")?.GetComponent<Text>();
        _okGeoSaved = false;   // 重建后几何要重新捕获（预制体永远是真值）
        _singleButton = false;
        _singleButtonDrop = 0f;
        _okGray = false;       // 重建后置灰钩子一并复位（颜色快照随新实例重新捕获）
        _okColorsSaved = false;
    }

    static void Wire()
    {
        // 每次重建/重开都重绑一次，防止监听丢失（与 EvacuateConfirmPopupUI.Wire 同口径）
        if (_okBtn != null)
        {
            _okBtn.onClick.RemoveAllListeners();
            _okBtn.onClick.AddListener(OnOkClicked);
        }
        if (_cancelBtn != null)
        {
            _cancelBtn.onClick.RemoveAllListeners();
            _cancelBtn.onClick.AddListener(OnCancelClicked);
        }
        if (_dimBtn != null)
        {
            _dimBtn.onClick.RemoveAllListeners();
            _dimBtn.onClick.AddListener(OnDimClicked);   // 暗底 = 放弃（不触发 onCancel）
        }
    }

    /// <summary>【2026-11-15】点暗底 = 放弃：先取出回调（Close 会清掉它），关窗，再单次通知外部收尾。</summary>
    static void OnDimClicked()
    {
        var act = _onDimDismiss;
        Close();
        act?.Invoke();
    }

    static void OnOkClicked()
    {
        var act = _onOk;
        // 【2026-11-29】保持打开时不清回调、不关窗：回调内用 ShowChoice 原地刷新下一档内容。
        // 关窗路径仍先 Close 再回调（老语义一行未变）。
        if (!_keepOpenOnOk) Close();
        act?.Invoke();
    }

    /// <summary>
    /// 副按钮点击：先关窗再回调（与 <see cref="OnOkClicked"/> 同序）。
    /// <see cref="_onCancel"/> 为 null（普通确认框/告知窗）时退化成原来的「只关窗」。
    /// </summary>
    static void OnCancelClicked()
    {
        var act = _onCancel;
        Close();
        act?.Invoke();
    }

    // ── 确认键置灰小钩子（2026-10-30 竞技场商店）：按钮变灰但保持可点，
    // 点击行为仍走 onOk（调用方自查条件，如积分不足 toast「积分不足」不入账）。
    // 每次开窗自动还原（Show 里复位），预制体颜色首次使用时捕获、关窗还原，绝不改预制体（铁律 3）。
    static bool _okGray;
    static bool _okColorsSaved;
    static Color _okImgColor = Color.white;
    static Color _okLabelColor = Color.white;

    /// <summary>确认键置灰（视觉变灰、不禁用）。开窗后调用；下次 Show 自动还原。</summary>
    public static void SetOkGray(bool gray)
    {
        if (_okGray == gray) return;
        _okGray = gray;
        ApplyOkGray();
    }

    static void ApplyOkGray()
    {
        var img = _okBtn != null ? _okBtn.image : (_okBtn != null ? _okBtn.targetGraphic as Image : null);
        if (img != null)
        {
            if (!_okColorsSaved)
            {
                _okImgColor = img.color;
                _okLabelColor = _okLabel != null ? _okLabel.color : Color.white;
                _okColorsSaved = true;
            }
            img.color = _okGray
                ? new Color(0.55f, 0.55f, 0.55f, _okImgColor.a)
                : _okImgColor;
        }
        if (_okLabel != null)
            _okLabel.color = _okGray
                ? new Color(0.78f, 0.78f, 0.78f, _okLabelColor.a)
                : _okLabelColor;
    }

    static Transform FindDeep(Transform root, string name)
    {
        // 2026-10-28 收敛：实现已统一到 UiFind/UiFactory 唯一真源，此处保留私有签名以免动调用点
        return UiFind.Deep(root, name);
    }
}
