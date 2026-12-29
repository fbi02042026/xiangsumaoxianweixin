using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 佣兵好感界面（2026-10-26 主人拍板「佣兵好感界面做好了，你看着进行数据化」；同日晚二次拍板修订）。
///
/// 预制体：<c>Resources/Prefabs/Town/佣兵好感</c>（主人手工搭 2026-10-26）：
/// 佣兵好感(Canvas+ScrollRect+Raycaster) → Panel
/// → Left/头像/Row_0..Row_0(5)：已拥有佣兵槽（prefab 摆 6 格作初始池，运行时套 ScrollRect 可滑动；
///   滚动视口挂 Panel/Left 整列裁剪，首行保持主人手摆位向下排，2026-10-31 校对；
///   已拥有超过 6 个时克隆 Row_0 补行；Image+Button+mask/Icon 已摆好；
///   Row 本体 = 头像框，随本格佣兵稀有度换三档：普通银/稀有蓝/传奇金，2026-10-26 晚拍板）
/// → Right/Top/mask/Icon：选中佣兵立绘（半身，GetStand）+【代码建】问题对话框（主人口吻提问，
///   2026-10-27 挪出 Mask：挂 Panel/Right/Top（scale=1），mask 只做裁剪不随稀有度换图）
///   （Top/mask 与 Top/bg = 半身像背景板，用 prefab 摆好的酒馆内景，代码不设图；2026-11-16 主人拍板定稿）
/// → Right/Top/好感进度/爱心1..6（各带「空心」子节点）：爱心本体即进度条（2026-10-31 主人拍板：
///   每颗心内部随好感一点点涨满——实心常驻铺底、空心 Filled 竖向裁剪随进度退去，
///   粉色从下往上一点点露出；不跳变、不建任何进度条图）
/// → Right/Top1/佣兵头像(Iconmask/Icon + namebg/Name)：头像 + 名字
/// → Right/Top1/选中对话/1|2|3（各带 Text (Legacy)）：答案槽（prefab 无 Button，代码补）；
///   一天一轮、一次选一个答案，选完佣兵回话并换次日新题；三档回报每天轮换、选完揭晓
/// → Right/Middle/panl(Iconbg/Icon + Iconbg/Name)：礼物槽模板（代码按持有礼物横排克隆；
///   文字行 = 品质(着色)+名字+好感值，数量在右下角爱心角标【代码建 CountBadge】，
///   空行时行框上显示提示【代码建 GiftEmptyTip】，2026-10-31 主人拍板照设计稿）
/// → Right/bottom/地名名字 + Info + 战斗按钮(Icon + 羁绊地图 + 地图名字)：羁绊地图入口
///
/// 铁律合规：UICanvasSetup.ApplyPopup 四件套；prefab 已摆节点布局一字不写（铁律 20），新建运行时图
/// （进度条/对话框）用锚点比例摆位属主人点名需求的必要介入；Canvas 补 GraphicRaycaster（铁律 8）；
/// 节点认不出 LogError 不静默（铁律 14）；文案/字体以预制体为准；不造图（立绘取不到保留 prefab 原图）。
///
/// 已知边界（见 Docs/《佣兵好感界面数据化》_待办任务清单.md）：
/// - 左列表可滑动（2026-10-27 主人拍板）：prefab 摆 6 格作初始池，已拥有超过 6 个时克隆 Row_0 补行并滚动；
/// - 礼物区无 ScrollRect，持有礼物过多会横向溢出；
/// - 羁绊地图本体 = 好感满佣兵专属单场关（强制进队 / 固定难度 / 一次性 / ×1.5+钻石，见 BondDungeonBattleMode）。
/// </summary>
public partial class MercFavorUI : MonoBehaviour
{
    /// <summary>预制体路径 —— 与实际位置必须同值，改一边忘另一边 = 运行时加载不到。</summary>
    public const string PrefabPath = "Prefabs/Town/佣兵好感";

    const string LogTag = "[MercFavorUI] ";

    // —— 节点引用 ——
    Text _nameText;            // Top1/佣兵头像/namebg/Name
    Image _headIcon;           // Top1/佣兵头像/Iconmask/Icon
    Image _standIcon;          // Top/mask/Icon（半身立绘）
    Text[] _talkTexts;         // 选中对话/1..3 的 Text (Legacy)
    Button[] _talkBtns;        // 同节点上的 Button（prefab 没有，代码补）
    Image[] _talkImgs;         // 槽底 Image（禁用压灰用）
    Color _talkImgOrigColor = Color.white;   // 槽底 prefab 原色（Bind 时缓存）
    Image[] _heartFills;       // 爱心1..6 本体（实心图铺底；2026-10-31 主人拍板：每颗心内部随进度涨满）
    Image[] _heartEmpties;     // 爱心N/空心（运行时改 Filled 竖向裁剪，fillAmount=1-进度，随进度退去露出实心）
    Text _questionText;        // 【代码建】立绘对话框文本（佣兵的问题）
    Text _mapNameText;         // bottom/地名名字
    Text _infoText;            // bottom/Info
    Button _bondBtn;           // bottom/战斗按钮
    Text _bondBtnLabel;        // 战斗按钮/地图名字
    Text _bondBtnTitle;        // 战斗按钮/羁绊地图
    Color _bondLabelOrigColor = Color.white;   // 战斗按钮/地图名字 的 prefab 原色（Bind 时缓存）

    // —— T4/T5 新增：顶部好感数值 + 换题动画（运行时补节点/组件，预制体一字不动）——
    Text _favorValueText;                  // 【2026-11-16 主人拍板】绑定 prefab 的 Panel/Right/Top/好感进度/haogan（主人手加的 0/60），代码只赋真实值，不再另建
    RectTransform[] _talkSlotRts;          // 三个答案槽（换题动画用）
    float[] _talkSlotBaseX;                // 槽 prefab 原 x（动画结束复位，不写死布局）
    CanvasGroup[] _talkSlotGroups;         // 动画淡入淡出（运行时挂）
    Coroutine _talkAnim;                   // 换题动画（同一时刻只跑一条）
    bool _talkAnimating;                   // 动画期间不刷对话区，避免覆盖气泡回话

    // —— 左列表（2026-10-27 主人拍板：可滑动；prefab 6 格作初始池，超出克隆 Row_0 补行）——
    RectTransform _rosterRoot;         // Left/头像（兼 viewport）
    ScrollRect _rosterScroll;          // 左列表滚动容器（运行时套）
    RectTransform _rosterContent;      // 滚动内容（运行时建，行挂靠这里）
    List<GameObject> _rowGos = new List<GameObject>();   // Row_x 本体 GO（含克隆行，下标 = 佣兵下标）
    List<Button> _rowBtns = new List<Button>();          // Row_x 上的 Button（点击选该佣兵）
    List<Image> _rowIcons = new List<Image>();           // Row_x/mask/Icon
    List<Image> _rowBgs = new List<Image>();             // Row_x 本体 Image（= 头像框，随稀有度换三档 + 选中高亮调色用）
    Color _rowOrigColor = Color.white; // Row 本体 prefab 原色（Bind 时缓存，选中/未选在此之上调明暗）

    // —— 右上选中佣兵区 ——
    Image _standFrame;                 // Top/mask 本体 Image（半身像框，随稀有度换三档）
    Image _standFrameBg;               // Top/bg（同款背框，随稀有度一起换）

    // —— 礼物区 ——
    RectTransform _giftTemplate;       // Middle/panl（模板；第三批起 prefab 内常态隐藏，克隆进 GiftScroll/Content）
    RectTransform _giftContent;        // Middle/GiftScroll/Viewport/Content（第三批礼物横排容器；未构建时为 null 走旧定位）
    GameObject _giftScrollGo;          // Middle/GiftScroll（空列表时整体隐藏用）
    Text _giftEmptyTip;                // 【代码建】空行提示（挂在 Middle，几何照抄 bg；2026-10-31 主人拍板）
    List<Text> _rowPcts = new List<Text>();   // Row_x/FavorPct（左列每格好感百分比，2026-10-27 主人拍板）
    Image _giftIcon;                   // panl/Iconbg/Icon
    Text _giftName;                    // panl/Iconbg/Name

    // —— 状态 ——
    string[] _mercIds;                 // 左列表 6 格对应的 hireId
    int _selected = -1;                // 当前选中下标
    string _currentHireId => _mercIds != null && _selected >= 0 && _selected < _mercIds.Length
        ? _mercIds[_selected] : null;

    static readonly Color DisabledLabelColor = new Color(0.55f, 0.55f, 0.55f, 1f);

    /// <summary>打开佣兵好感界面。hireId 传空 = 默认选第一个已拥有佣兵。
    /// （静态暂存传参：Instantiate/AddComponent 的 Awake 立即执行，事后赋字段会晚一步。）</summary>
    static string _pendingHireId;
    string _initialHireId;

    /// <summary>【2026-11-16 主人拍板】界面开着时压制酒馆老板娘的挂机台词（Toast force 会顶到弹窗上）。
    /// Awake 成功建树后置 true、OnDestroy 清 false；判据单一出口，与 MercDrawPoolUI.IsOpen 同款。</summary>
    public static bool IsOpen { get; private set; }

    /// <summary>【T11】羁绊本撤离 / 退出 / 通关回城后自动重开好感界面（带 hireId）。
    /// 置位点在战斗收尾链，消费点 = TownHubController.Start；清档复位在 NewGameReset.ApplyAll。</summary>
    public static string PendingOpenAfterBattleHireId;

    /// <summary>回城消费口：置位则按 hireId 重开好感界面（只消费一次）。</summary>
    public static void ConsumePendingOpen()
    {
        if (string.IsNullOrEmpty(PendingOpenAfterBattleHireId)) return;
        string hid = PendingOpenAfterBattleHireId;
        PendingOpenAfterBattleHireId = null;
        Open(hid);
    }

    public static void Open(string hireId = null)
    {
        if (!Application.isPlaying) return;
        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError(LogTag + "找不到预制体 Resources/" + PrefabPath + "，好感界面不弹");
            return;
        }
        _pendingHireId = hireId;
        var go = Object.Instantiate(prefab);
        go.AddComponent<MercFavorUI>();
    }

    void Awake()
    {
        var canvas = GetComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.TownPopup);
        // 铁律 8 保险：Canvas 必配 GraphicRaycaster（prefab 已有则不重复加）
        if (canvas != null && canvas.GetComponent<GraphicRaycaster>() == null)
            canvas.gameObject.AddComponent<GraphicRaycaster>();

        FitPanelUniformScale();   // T1：只改根 Panel 的 localScale，不动任何子节点坐标 / 锚点 / SizeDelta
        if (!BindNodes()) { Destroy(gameObject); return; }
        IsOpen = true;             // 老板娘挂机台词压制标记（关界面 OnDestroy 清掉）
        _initialHireId = _pendingHireId;
        _pendingHireId = null;
        RefreshAll();
    }

    void OnDestroy() { IsOpen = false; }

    /// <summary>绑定全部节点；认不出 = LogError + 关界面（不静默，铁律 14）。</summary>
    bool BindNodes()
    {
        bool ok = true;

        var closeBtn = FindButton("Panel/CloseX", "关闭按钮");
        if (closeBtn == null) ok = false;
        else closeBtn.onClick.AddListener(Close);

        // 左列表：prefab 摆好的 6 格 Row 作为初始池；运行时套 ScrollRect + Content，
        // 已拥有佣兵超过 6 个时克隆 Row_0 补行（2026-10-27 主人拍板「左列是滑动列表可以滑动」）
        _rosterRoot = transform.Find("Panel/Left/头像") as RectTransform;
        if (_rosterRoot == null) { Debug.LogError(LogTag + "缺 Panel/Left/头像 节点（结构被改过？）"); ok = false; }
        else
        {
            string[] rowNames = { "Row_0", "Row_0 (1)", "Row_0 (2)", "Row_0 (3)", "Row_0 (4)", "Row_0 (5)" };
            for (int i = 0; i < rowNames.Length; i++)
            {
                var rowT = _rosterRoot.Find(rowNames[i]);
                if (rowT == null) { Debug.LogError(LogTag + "左列表缺 " + rowNames[i] + "（结构被改过？）"); ok = false; continue; }
                RegisterRow(rowT.gameObject);
            }
            SetupRosterScroll();   // 套 ScrollRect + Content，把已注册的行 reparent 进 Content
        }

        // 右上：立绘 + 头像 + 名字
        var standT = FindT("Panel/Right/Top/mask/Icon", "立绘");
        _standIcon = standT != null ? standT.GetComponent<Image>() : null;
        if (_standIcon == null) ok = false;

        // 【2026-10-26 晚拍板】半身像框随稀有度换三档（主人点名）：mask 是遮罩底图、bg 是同款背框，两张一起换
        var standFrameT = transform.Find("Panel/Right/Top/mask");
        _standFrame = standFrameT != null ? standFrameT.GetComponent<Image>() : null;
        var standFrameBgT = transform.Find("Panel/Right/Top/bg");
        _standFrameBg = standFrameBgT != null ? standFrameBgT.GetComponent<Image>() : null;
        if (_standFrame == null || _standFrameBg == null)
            Debug.LogError(LogTag + "缺 Panel/Right/Top/mask 或 bg 的 Image（半身像框换稀有度图用，结构被改过？）");

        var headT = FindT("Panel/Right/Top1/佣兵头像/Iconmask/Icon", "佣兵头像");
        _headIcon = headT != null ? headT.GetComponent<Image>() : null;
        var nameT = FindT("Panel/Right/Top1/佣兵头像/namebg/Name", "佣兵名字");
        _nameText = nameT != null ? nameT.GetComponent<Text>() : null;
        if (_headIcon == null || _nameText == null) ok = false;

        // 好感进度：爱心1..6 + 空心
        var favorRoot = FindT("Panel/Right/Top/好感进度", "好感进度");
        if (favorRoot == null) { ok = false; }
        else
        {
            _heartFills = new Image[MercFavorDefs.HeartCount];
            _heartEmpties = new Image[MercFavorDefs.HeartCount];
            for (int i = 0; i < MercFavorDefs.HeartCount; i++)
            {
                var heartT = favorRoot.Find("爱心" + (i + 1));
                _heartFills[i] = heartT != null ? heartT.GetComponent<Image>() : null;
                var emptyT = heartT != null ? heartT.Find("空心") : null;
                _heartEmpties[i] = emptyT != null ? emptyT.GetComponent<Image>() : null;
                if (_heartFills[i] == null || _heartEmpties[i] == null)
                {
                    Debug.LogError(LogTag + "好感进度缺 爱心" + (i + 1) + " 或其「空心」子节点（结构被改过？）");
                    ok = false;
                }
            }

            // 【2026-10-31 主人拍板】爱心本体就是进度条：实心按好感百分比一颗一颗点亮，
            // 不再建任何进度条/填充图（旧粉填充已删，主人的 Top/Image 原样不动）
        }

        // 选中对话 1..3（prefab 无 Button，代码补；interaction 必需，不算改 prefab）
        var talkRoot = FindT("Panel/Right/Top1/选择对话", "选择对话");
        if (talkRoot == null) { ok = false; }
        else
        {
            _talkTexts = new Text[3];
            _talkBtns = new Button[3];
            _talkImgs = new Image[3];
            _talkSlotRts = new RectTransform[3];
            _talkSlotBaseX = new float[3];
            _talkSlotGroups = new CanvasGroup[3];
            for (int i = 0; i < 3; i++)
            {
                var slotT = talkRoot.Find((i + 1).ToString());
                var textT = slotT != null ? slotT.Find("Text (Legacy)") : null;
                _talkTexts[i] = textT != null ? textT.GetComponent<Text>() : null;
                _talkBtns[i] = slotT != null ? slotT.GetComponent<Button>() : null;
                if (_talkBtns[i] == null && slotT != null)
                    _talkBtns[i] = slotT.gameObject.AddComponent<Button>();   // prefab 只摆了 Image，补点击
                _talkImgs[i] = slotT != null ? slotT.GetComponent<Image>() : null;
                if (_talkImgs[i] != null) _talkImgOrigColor = _talkImgs[i].color;
                _talkSlotRts[i] = slotT as RectTransform;
                _talkSlotBaseX[i] = _talkSlotRts[i] != null ? _talkSlotRts[i].anchoredPosition.x : 0f;
                _talkSlotGroups[i] = slotT != null ? slotT.GetComponent<CanvasGroup>() : null;
                if (_talkSlotGroups[i] == null && slotT != null)
                    _talkSlotGroups[i] = slotT.gameObject.AddComponent<CanvasGroup>();
                if (_talkTexts[i] == null || _talkBtns[i] == null)
                {
                    Debug.LogError(LogTag + "选中对话缺槽 " + (i + 1) + " 或其 Text (Legacy)（结构被改过？）");
                    ok = false;
                }
                else
                {
                    int slot = i;
                    _talkBtns[i].onClick.AddListener(() => OnTalkClicked(slot));
                }
            }
            // 按压反馈（2026-10-27 二批）：UICanvasSetup.ApplyPopup 先于 BindNodes 执行，
            // prefab 无 Button、这里的按钮都是代码补的，没被自动挂；对话槽底图非全透明，AttachUnder 能挂上
            UiButtonPressFeedback.AttachUnder(talkRoot);
        }

        // 礼物模板（panl）
        var panlT = FindT("Panel/Right/Middle/panl", "礼物槽模板");
        if (panlT == null) { ok = false; }
        else
        {
            _giftTemplate = panlT as RectTransform;
            // 第三批礼物横排容器（Tools/好感界面/第三批构建 生成；没跑菜单时为 null，RefreshGifts 走旧步进定位）
            var scrollT = transform.Find("Panel/Right/Middle/GiftScroll");
            _giftScrollGo = scrollT != null ? scrollT.gameObject : null;
            _giftContent = scrollT != null ? scrollT.Find("Viewport/Content") as RectTransform : null;
            var iconT = panlT.Find("Iconbg/Icon");
            var nameT2 = panlT.Find("Iconbg/Name");
            _giftIcon = iconT != null ? iconT.GetComponent<Image>() : null;
            _giftName = nameT2 != null ? nameT2.GetComponent<Text>() : null;
            if (_giftIcon == null || _giftName == null)
            {
                Debug.LogError(LogTag + "礼物模板缺 Iconbg/Icon 或 Iconbg/Name（结构被改过？）");
                ok = false;
            }
        }

        // 底部：地名/Info/战斗按钮
        var mapNameT = FindT("Panel/Right/bottom/地图名字", "地图名字");
        _mapNameText = mapNameT != null ? mapNameT.GetComponent<Text>() : null;
        var infoT = FindT("Panel/Right/bottom/Info", "Info");
        _infoText = infoT != null ? infoT.GetComponent<Text>() : null;
        // 【2026-11-16 主人拍板】0/60 用 prefab 里主人手加的 haogan 节点，代码只赋真实好感值，不再另建动态文本。
        var favorValueT = FindT("Panel/Right/Top/好感进度/haogan", "0/60 数值 haogan");
        _favorValueText = favorValueT != null ? favorValueT.GetComponent<Text>() : null;
        if (_favorValueText == null)
            Debug.LogError(LogTag + "缺 Panel/Right/Top/好感进度/haogan（0/60 数值，主人手加节点；结构被改过？）");
        var bondBtnT = FindT("Panel/Right/bottom/战斗按钮", "战斗按钮");
        _bondBtn = bondBtnT != null ? bondBtnT.GetComponent<Button>() : null;
        var bondLabelT = bondBtnT != null ? bondBtnT.Find("地图名字") : null;
        _bondBtnLabel = bondLabelT != null ? bondLabelT.GetComponent<Text>() : null;
        var bondTitleT = bondBtnT != null ? bondBtnT.Find("羁绊地图") : null;
        _bondBtnTitle = bondTitleT != null ? bondTitleT.GetComponent<Text>() : null;
        if (_bondBtnLabel != null) _bondLabelOrigColor = _bondBtnLabel.color;
        if (_mapNameText == null || _infoText == null || _bondBtn == null)
        {
            Debug.LogError(LogTag + "bottom 区缺 地名名字/Info/战斗按钮（结构被改过？）");
            ok = false;
        }
        else
        {
            _bondBtn.onClick.AddListener(OnBondClicked);
            if (_bondBtnTitle != null) _bondBtnTitle.text = "羁绊地图";
        }

        // 【2026-10-26 晚拍板】立绘上的问题对话框（佣兵提问，答案在下方「选中对话」里选）。
        // 必须放在 _nameText 赋值之后：BuildQuestionBubble 首行判 _nameText == null 直接 return，
        // 之前调用点在赋值前导致气泡永远建不出来（2026-10-27 二批修复）。
        // 挂点用 standT.parent.parent（= Panel/Right/Top，scale=1）：挂在 standT.parent（Top/mask，
        // scale 0.45）下会被 Mask 裁剪、有效字号只剩 ~11（2026-10-27 挪出）。
        if (standT != null) BuildQuestionBubble(standT.parent.parent);

        return ok;
    }

    Transform FindT(string path, string label)
    {
        var t = transform.Find(path);
        if (t == null) Debug.LogError(LogTag + "缺节点 " + path + "（" + label + "，结构被改过？）");
        return t;
    }

    Button FindButton(string path, string label)
    {
        var t = FindT(path, label);
        var c = t != null ? t.GetComponent<Button>() : null;
        if (c == null) Debug.LogError(LogTag + path + " 上没有 Button");
        return c;
    }



    // —— 礼物行两件套（2026-10-31 主人拍板）：数量角标 + 空行提示（运行时建节点，预制体没摆）——

    /// <summary>角标爱心图路径：好感度图组的粉色实心爱心（22×19，按路径加载，铁律 16）。</summary>
    const string HeartBadgeSpritePath = "UI/Art/Tavern/好感度/_0002_图层-6";

    /// <summary>
    /// 数量角标：格子右下角粉爱心 + 数字（照设计稿；数量从文字行挪出）。
    /// 几何 = 爱心原图 22×19 不拉伸、贴格子右下角——主人点名要角标，属必要介入（铁律 20 例外，同礼物横排先例）。
    /// </summary>
    void EnsureCountBadge(RectTransform slot, int count)
    {
        var badgeT = slot.Find("CountBadge");
        GameObject badgeGo;
        if (badgeT != null)
        {
            badgeGo = badgeT.gameObject;   // 模板复用路径：角标已建过，只更新数字
        }
        else
        {
            var heartSp = Resources.Load<Sprite>(HeartBadgeSpritePath);
            if (heartSp == null)
            {
                Debug.LogError(LogTag + "数量角标爱心图加载失败：" + HeartBadgeSpritePath);
                return;
            }
            badgeGo = new GameObject("CountBadge", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)badgeGo.transform;
            rt.SetParent(slot, false);
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);   // 锚格子右下角
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-2f, 4f);
            rt.sizeDelta = new Vector2(22f, 19f);   // 爱心原图尺寸，整体不拉伸（铁律 5）
            var img = badgeGo.GetComponent<Image>();
            img.sprite = heartSp;
            img.raycastTarget = false;

            var numGo = new GameObject("Num", typeof(RectTransform), typeof(Text));
            var nrt = (RectTransform)numGo.transform;
            nrt.SetParent(badgeGo.transform, false);
            nrt.anchorMin = Vector2.zero;
            nrt.anchorMax = Vector2.one;
            nrt.offsetMin = Vector2.zero;
            nrt.offsetMax = Vector2.zero;
            var tx = numGo.GetComponent<Text>();
            tx.font = _nameText != null && _nameText.font != null ? _nameText.font : GameFonts.GetChinese();
            tx.fontSize = 12;
            tx.alignment = TextAnchor.MiddleCenter;
            tx.color = Color.white;
            tx.raycastTarget = false;
        }
        var numTx = badgeGo.transform.Find("Num");
        if (numTx != null) numTx.GetComponent<Text>().text = count.ToString();
    }

    /// <summary>空行提示 Text：挂在 Middle 下，几何照抄主人的 bg 行底框（不发明布局数值），文案居中。</summary>
    Text EnsureGiftEmptyTip()
    {
        if (_giftEmptyTip != null) return _giftEmptyTip;
        var parent = _giftTemplate != null ? _giftTemplate.parent : null;   // Middle
        if (parent == null) return null;
        var tipGo = new GameObject("GiftEmptyTip", typeof(RectTransform), typeof(Text));
        var rt = (RectTransform)tipGo.transform;
        rt.SetParent(parent, false);
        var bgT = parent.Find("bg");
        if (bgT != null)
        {
            var brt = (RectTransform)bgT;   // 几何 = 主人行底框原值
            rt.anchorMin = brt.anchorMin;
            rt.anchorMax = brt.anchorMax;
            rt.pivot = brt.pivot;
            rt.anchoredPosition = brt.anchoredPosition;
            rt.sizeDelta = brt.sizeDelta;
        }
        var tx = tipGo.GetComponent<Text>();
        tx.font = _nameText != null && _nameText.font != null ? _nameText.font : GameFonts.GetChinese();
        tx.fontSize = 22;
        tx.alignment = TextAnchor.MiddleCenter;
        tx.color = new Color(0.72f, 0.76f, 0.85f, 1f);
        tx.text = "还没有礼物，快去获取吧～";
        tx.raycastTarget = false;
        _giftEmptyTip = tx;
        return tx;
    }

    void ClearGiftClones()
    {
        if (_giftContent != null)
        {
            for (int i = _giftContent.childCount - 1; i >= 0; i--)
            {
                var child = _giftContent.GetChild(i);
                if (child.name.StartsWith("gift_")) Destroy(child.gameObject);
            }
            return;
        }
        var parent = _giftTemplate.parent;
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            var child = parent.GetChild(i);
            if (child.name.StartsWith("gift_")) Destroy(child.gameObject);
        }
        _giftTemplate.gameObject.SetActive(true);   // 旧结构复位（没礼物时下方再统一隐藏）
    }

    // ———————— T1 等比放大 / T4 换题动画 ————————

    /// <summary>
    /// T1 界面等比放大：照 BattleSettlementUI.FitPanelUniformScale，只给根 Panel 的 localScale 赋值。
    /// 幂等（每次 Show 都从 scale=1 的设计尺寸重算，不叠乘）；不改锚点 / SizeDelta / 任何子节点坐标。
    /// </summary>
    void FitPanelUniformScale()
    {
        var panel = transform.Find("Panel") as RectTransform;
        if (panel == null)
        {
            Debug.LogError(LogTag + "缺根 Panel，界面不缩放（fail closed）");
            return;
        }
        Vector2 design = panel.sizeDelta;
        if (design.x < 1f || design.y < 1f)
        {
            var r = panel.rect;
            design = new Vector2(Mathf.Abs(r.width), Mathf.Abs(r.height));
        }
        if (design.x < 1f || design.y < 1f) return;
        float w = Mathf.Max(1f, GameConfig.DESIGN_WIDTH);
        float h = Mathf.Max(1f, GameConfig.DESIGN_HEIGHT);
        float s = Mathf.Min(w / design.x, h / design.y);
        if (s < 0.05f) s = 0.05f;
        panel.localScale = new Vector3(s, s, 1f);
    }

    /// <summary>T6 好感刚满的恭喜 toast（对话 / 送礼共用一条口，文案只此一处）。</summary>
    static void ShowFavorFullToast(string mercName)
        => GlobalToastUI.Show("我勒个豆！和" + mercName + "的好感拉满，羁绊地图开了", true);

    /// <summary>
    /// T4 换题反馈：气泡先播佣兵回话 → 旧三答案依次右滑撤出 → 换成次日新题 + 新三答案依次滑入
    /// → 当天收口（三槽置灰禁点）。动画期间不刷对话区，数值 / 爱心 / Info 照常刷新。
    /// </summary>
    IEnumerator CoTalkFeedback(string mercName, string reply, bool justFull)
    {
        _talkAnimating = true;
        RefreshAll();   // 数值 / 爱心 / Info 即时刷新；对话区由 _talkAnimating 跳过

        if (_questionText != null) _questionText.text = mercName + "：「" + reply + "」";
        for (int i = 0; i < MercFavorDefs.DialogueOptionCount; i++)
            if (_talkBtns[i] != null) _talkBtns[i].interactable = false;
        yield return new WaitForSecondsRealtime(1.1f);

        yield return CoSlideSlots(outIn: false);

        int nextIdx = MercFavorDefs.TalkIndexOfDay(_currentHireId, MercFavorSystem.TomorrowKey());
        MercFavorDefs.GetTalk(_currentHireId, nextIdx, out var nextQuestion, out var nextOptions, out _);
        if (_questionText != null) _questionText.text = nextQuestion;
        for (int i = 0; i < MercFavorDefs.DialogueOptionCount; i++)
            if (_talkTexts[i] != null) _talkTexts[i].text = nextOptions[i];

        yield return CoSlideSlots(outIn: true);

        _talkAnimating = false;
        _talkAnim = null;
        RefreshAll();   // 收口：与重开界面（已聊态）显示同一套明日题 + 置灰槽
        if (justFull) ShowFavorFullToast(mercName);
    }

    /// <summary>
    /// 三个答案槽依次横向滑出 / 滑入。位移量取槽自身实测宽度，动画结束一律复位到 prefab 原 x
    /// （只临时改 x，不改 sizeDelta / 锚点 / Image.type；属主人点名的换题动画必要介入）。
    /// </summary>
    IEnumerator CoSlideSlots(bool outIn)
    {
        const float duration = 0.22f;
        for (int i = 0; i < MercFavorDefs.DialogueOptionCount; i++)
        {
            var rt = _talkSlotRts != null && i < _talkSlotRts.Length ? _talkSlotRts[i] : null;
            var cg = _talkSlotGroups != null && i < _talkSlotGroups.Length ? _talkSlotGroups[i] : null;
            if (rt == null) continue;
            float dist = rt.rect.width > 1f ? rt.rect.width : 200f;
            float baseX = _talkSlotBaseX != null && i < _talkSlotBaseX.Length ? _talkSlotBaseX[i] : rt.anchoredPosition.x;
            float from = outIn ? baseX + dist : baseX;
            float to = outIn ? baseX : baseX + dist;
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.Clamp01(t / duration);
                rt.anchoredPosition = new Vector2(Mathf.Lerp(from, to, k), rt.anchoredPosition.y);
                if (cg != null) cg.alpha = outIn ? k : 1f - k;
                yield return null;
            }
            rt.anchoredPosition = new Vector2(to, rt.anchoredPosition.y);
            if (cg != null) cg.alpha = outIn ? 1f : 0f;
        }
    }

    // ———————— 交互 ————————

    void OnTalkClicked(int slot)
    {
        var d = Data;
        if (d == null || string.IsNullOrEmpty(_currentHireId)) return;
        if (_talkAnimating) return;   // 换题动画期间不接受第二次点击（一天只有一轮）
        // 好感到顶后不再接受对话：明确提示，不静默
        if (MercFavorSystem.IsBondOpen(d, _currentHireId))
        {
            GlobalToastUI.Show("好感已满");
            return;
        }
        int before = MercFavorSystem.GetFavor(d, _currentHireId);
        int gain = MercFavorSystem.Talk(d, _currentHireId, slot, out var grantedGiftId);
        if (gain < 0) return;   // 今日已聊（按钮已禁点，这里再拦一道）

        // 【T6】刚好顶到满值弹一次恭喜：UI 层 before/after 判定，不写存档标记、不在系统层弹
        int after = MercFavorSystem.GetFavor(d, _currentHireId);
        bool justFull = before < MercFavorDefs.FavorMax && after >= MercFavorDefs.FavorMax;

        // 回话取「今天这道题」的第 slot 条（Talk 之后 canTalk 已 false，此处显式用今日日键）
        int todayIdx = MercFavorDefs.TalkIndexOfDay(_currentHireId, MercFavorSystem.TodayKey());
        MercFavorDefs.GetTalk(_currentHireId, todayIdx, out _, out _, out var replies);
        MercRosterDefs.TryGetByHireId(_currentHireId, out var def);
        string msg = def.Name + "：「" + replies[slot] + "」 好感+" + gain;   // 选完才揭晓加了多少
        if (grantedGiftId != null) msg += "，还收到了回礼！";   // 礼物 Toast 由 GrantRandomGift 自己弹
        GlobalToastUI.Show(msg);
        SaveSystem.Instance.Save();

        // T4：回话进气泡 → 旧三答案依次右滑撤出 → 明日新题 + 新三答案依次滑入（当天禁点）
        if (_talkAnim != null) StopCoroutine(_talkAnim);
        _talkAnim = StartCoroutine(CoTalkFeedback(def.Name, replies[slot], justFull));
    }

    void OnGiftClicked(string giftId)
    {
        var d = Data;
        if (d == null || string.IsNullOrEmpty(_currentHireId)) return;
        // 【2026-11-04 主人拍板】好感到顶后不再收礼：明确提示且不扣礼物（与系统层判满同源）
        if (MercFavorSystem.IsBondOpen(d, _currentHireId))
        {
            GlobalToastUI.Show("好感已满");
            return;
        }
        int before = MercFavorSystem.GetFavor(d, _currentHireId);
        int gain = MercFavorSystem.GiveGift(d, _currentHireId, giftId);
        if (gain < 0) { RefreshGifts(d); return; }   // 礼物没了等异常：静默刷一遍，下次必显示正确状态

        MercFavorDefs.TryGetGift(giftId, out var def);
        MercRosterDefs.TryGetByHireId(_currentHireId, out var m);
        string mercName = m.Name ?? _currentHireId;
        GlobalToastUI.Show("送出" + def.Name + "，" + mercName + " 好感+" + gain);
        SaveSystem.Instance.Save();
        RefreshAll();
        // 【T6】送礼刚好顶到满值同样弹一次恭喜（与对话共用一条出口）
        int after = MercFavorSystem.GetFavor(d, _currentHireId);
        if (before < MercFavorDefs.FavorMax && after >= MercFavorDefs.FavorMax)
            ShowFavorFullToast(mercName);
    }

    void OnBondClicked()
    {
        var d = Data;
        if (d == null || string.IsNullOrEmpty(_currentHireId)) return;
        // 一次性：未开放 / 已通关都不进本（按钮已置灰，这里双保险）
        if (!MercFavorSystem.IsBondOpen(d, _currentHireId) || MercFavorSystem.IsBondCleared(d, _currentHireId)) return;

        // 【2026-12-27 自检补齐】战力不足 / Boss 一击危险 → 先弹确认（与冒险页、支线岛同口径，复用体力确认框双按钮）；
        // 文案唯一出口 EnemyPowerCalc.InsufficientHint，取消留在原界面，确认才进本。
        var ctx = EnemyPowerCalc.EnemyPowerContext.BondDungeon();
        int myPower = PowerCalc.TownTeamPower();
        if (EnemyPowerCalc.IsPowerInsufficient(ctx, myPower, out _))
        {
            bool lowPower = myPower > 0 && myPower < EnemyPowerCalc.EnemyPower(ctx);
            string hint = EnemyPowerCalc.InsufficientHint(ctx, myPower);
            if (string.IsNullOrEmpty(hint))
                hint = $"当前战力 {myPower}，低于{ctx.DisplayName}推荐战力 {EnemyPowerCalc.RecommendedPower(ctx)}";
            StaminaConfirmPopup.Show(lowPower ? "战力不足" : "危险提示",
                $"{hint}\n是否继续挑战？", "继续挑战", EnterBondDungeon);
            return;
        }
        EnterBondDungeon();
    }

    /// <summary>羁绊副本实际进本（战力确认框的「继续挑战」与无风险直进共用同一出口）。</summary>
    void EnterBondDungeon()
    {
        // 【2026-11-20 主人拍板「进战斗不用再选职业」】不再弹 PlayerJobSelectUI。
        // 职业真源 = PlayerJobDefs.GetSelected()（起名后首次定 / 角色页换职业写），进战 ApplyForBattle 按它发装。
        // ResetPendingFlags 会清掉所有 Pending，标记在这里重立（照 AdventureUI.Interaction 口径）。
        AdventureUI.ResetPendingFlags();
        AdventureUI.PendingBondDungeon = true;
        AdventureUI.PendingBondHireId = _currentHireId;
        AdventureUI.PendingBattleDifficulty = MercFavorDefs.BondDungeonDifficulty;
        AdventureUI.PendingBattleChapter = MercFavorDefs.BondDungeonChapter;
        Destroy(gameObject);
        if (GameSceneManager.Instance != null) GameSceneManager.Instance.LoadBattleScene();
        else Debug.LogError(LogTag + "找不到 GameSceneManager，羁绊副本进本失败");
    }

    void Close()
    {
        Destroy(gameObject);
    }
}
