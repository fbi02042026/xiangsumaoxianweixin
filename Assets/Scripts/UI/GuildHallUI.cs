using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 冒险者公会大厅（主界面内容）：看板娘眨眼、金币/体力、场景热点。
/// 底部 5 入口由 <see cref="MainBottomNav"/> 统一处理，可供其他界面复用。
/// 流程：Boot → Town(本界面) → 点「冒险」进 Battle。
/// </summary>
public partial class GuildHallUI : MonoBehaviour
{
    public static GuildHallUI Instance { get; private set; }

    [Header("顶部")]
    public Text goldText;
    public Button goldPlusButton;
    public Text staminaText;
    public Button staminaPlusButton;
    // 2026-10-22 主人拍板（T14）：顶条钻石余额只绑显示，加号不绑任何点击、不写扣钻石逻辑
    public Text diamondText;
    [Tooltip("体力未满时显示回满倒计时，可空（自动在体力Panel下创建）")]
    public Text staminaRegenText;

    [Header("玩家名牌（topleft 下，2026-10-25 主人加的）")]
    public Text playerNameText;   // 玩家名牌/Name：玩家起的名字
    public Text playerLevelText;  // 玩家名牌/Level：玩家等级
    public Image playerAvatarIcon; // 玩家名牌/Icon：当前头像（点击打开头像选择框，确认后这里同步换图）
    Transform _avatarRoot;         // 【2026-11-03 修】名牌「头像1」根节点（该节点没有 Image，只能存 Transform 去绑 mask/icon/kuang）
    // 【2026-10-28 更正】10-27 的需求是「角色页」头像去掉，本文件（主界面名牌）头像被那次提交误伤隐藏，当日恢复——主界面头像保留。
    // 【2026-10-25 主人反馈「左上角的头像有点小」】名牌 Icon 本体放大倍率：
    // 只乘在 Icon 的 localScale 上（预制体作者刻度 0.9 之上 ×1.3），名牌底板/文字一律不动；
    // 绑定时做一次，幂等；要再调大小只改这一个常量。

    [Header("左侧")]
    public Button mailButton;
    public Button dailyLoginButton;   // 主界面右列的 DailyLoginButton 节点（预制体引用），点击打开每日登录面板
    public Button noticeButton;
    public Button activityButton;

    [Header("看板人物（后期替换人物用，大小不动）")]
    [Tooltip("看板节点下 show 子节点的 Image，预留替换接口。后期只换 sprite，不动尺寸/位置。")]
    public Image boardCharacterImage;
    [Range(0f, 0.08f)] public float boardBreathAmount = 0.01f;   // 呼吸幅度（复用剧情立绘同款 PortraitIdleMotion），0=不呼吸
    // 2026-10-16 主人拍板：看板立绘去掉上下浮动(boardBobPixels)/微倾(boardTiltDegrees)，只留底部为轴的呼吸

    [Header("看板切换动画（Turn 按钮，旧退新进的过场）")]
    [Range(0.05f, 0.5f)] public float turnSwapOutSeconds = 0.16f; // 旧立绘缩小淡出时长
    [Range(0.05f, 0.8f)] public float turnSwapInSeconds = 0.24f;  // 新立绘放大淡入时长
    [Range(0.1f, 0.9f)] public float turnSwapShrink = 0.7f;       // 退出缩到基准的倍数（0.7 = 向后变小 0.3 倍）

    [Header("右侧")]
    public Button rankButton;
    public Button shopButton;
    public Button settingsButton;

    [Header("场景热点")]
    public Button noticeBoardButton;
    public Button licenseHallButton;
    public Button armoryButton;
    public Button receptionistButton;

    [Header("底部导航（可选，优先用 MainBottomNav 组件）")]
    public MainBottomNav bottomNav;
    public Button navGuildButton;
    public Button navCharacterButton;
    public Button navAdventureButton;
    public Button navTavernButton;
    public Button navLogButton;

    [Header("看板娘")]
    public RectTransform mascotEyes;

    [Header("眨眼")]
    public float blinkMinInterval = 2.2f;
    public float blinkMaxInterval = 5.5f;
    public float blinkCloseDuration = 0.05f;
    public float blinkOpenDuration = 0.08f;
    [Range(0.01f, 0.3f)] public float blinkClosedScaleY = 0.08f;

    Coroutine _blinkCo;
    Vector3 _eyesBaseScale = Vector3.one;
    CanvasGroup _introCover;
    Button _turnButton;
    string _turnBoardId;   // 主界面看板当前显示的人物 id（佣兵 HireId；空串/null = 预制体默认图 = 前台小姐）
    Sprite _defaultBoardSprite;   // 捕获的预制体默认看板图（=前台小姐），轮换"回到前台"时复用，避免依赖运行时资源路径
    /// <summary>【2026-10-26 主人拍板】看板当前人物 id（含进主界面恢复的上次选择）。
    /// 气泡台词池 / 专属台词 / 点击说话都按它取，SpeechBubbleTalker 只读。</summary>
    public string CurrentBoardId => _turnBoardId;

    /// <summary>看板当前是否默认图（=前台小姐）。false = 玩家点 Turn 换成了佣兵立绘，前台表情彩蛋此时不生效。</summary>
    public bool BoardIsDefaultReceptionist => string.IsNullOrEmpty(_turnBoardId);
    Coroutine _turnSwapCo; // 看板切换过场动画协程（播完置 null；未播完时忽略连点）

    /// <summary>首次引导未完成前隐藏大厅，避免片头/剧情前闪一下主界面。</summary>
    public static bool ShouldHideTownForIntro => !StoryProgress.TutorialIntroDone;

    /// <summary>
    /// 热点（咨询台 / 对话气泡）跟随背景底图等比放大的总开关。
    /// 主人反馈「主界面背景上的咨询台底框不对、跟美术对不上」：Background 被 Envelope 整体等比放大后，
    /// 预制体里「锚点居中 + 固定绝对偏移」的热点不会跟着放大，于是热区框还留在原地、美术却往外移了。
    /// 置 false 即完整还原到改动前的行为（标准屏与瘦屏都不做任何缩放）。
    /// </summary>
    public static bool EnableHotspotFollowBg = true;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        EnsureTopBarFromPrefab();
        // 【2026-11-01 主人拍板】顶条（TopBar）走 SafeAreaFitter.EnsureTopOffset 整体下移避刘海后，
        // 大厅根下这几个独立节点不跟着走，下移后的顶条底图会盖住它们（主人实测「资源条把邮件和
        // 设置挡住了，下面还有右侧那几个按钮」）—— 这里让 topright（邮件/设置）、RightBar（排行/
        // 广告佣兵/每日登录/对战/商城右侧一列）、topleft（头像名牌）与顶条同量下移，整体一起动。
        // Offset 模式只挪 anchoredPosition，幂等；与 TownEntranceMotion 入场动效不冲突
        // （动效只动 x 且基准在挂载之后捕获）。
        SafeAreaFitter.EnsureTopOffset(transform.Find("topright") as RectTransform);
        SafeAreaFitter.EnsureTopOffset(transform.Find("RightBar") as RectTransform);
        SafeAreaFitter.EnsureTopOffset(transform.Find("topleft") as RectTransform);
        // 【2026-12-20 主人报「主界面左右两侧图标还是没有对齐」】右列 RightBar 上面挂了顶部安全区下移，
        // 左列 LeftBar 漏挂 → 真机（微信胶囊预留 + 刘海）右列被下移、左列不动，两列顶边就错开一截。
        // 与右列同样挂 Offset，让两列同步下移；标准屏下位移为 0，外观零变化。
        SafeAreaFitter.EnsureTopOffset(transform.Find("LeftBar") as RectTransform);
        UICanvasSetup.ApplyOn(gameObject, UICanvasSetup.ResolveUiCamera());
        // 城镇大厅底图（Background）运行时 envelope 铺满：覆盖更瘦屏（match width）
        // canvas 逻辑高变高后的上下空区。原 UiPrefabRectGuard 会把底图还原为 prefab
        // 固定尺寸导致长屏露空，故移除守卫、改为 envelope 拉伸。
        ApplyBackgroundEnvelope();
        GameFonts.ApplyToHierarchy(transform);
        AutoBindMissingRefs();
        ApplyGuildNameTexts();
        EnsureBottomNav();
        TownHubController.EnsureOn(gameObject);
        WireHallClicks();
        // 【2026-10-26 主人拍板「记忆上次替换的人物」】先恢复上次看板人物，再建气泡 ——
        // SpeechBubbleTalker.Awake 建台词池时按恢复后的 CurrentBoardId 取池，顺序不能反。
        RestoreBoardCharacter();
        EnsureSpeechBubbleTalker();
        BindRedDots();
        RedDot.RefreshCommon();
        RefreshAllHud();
        // 2026-12-11 主人需求：执照升档瞬间主界面徽章即时换图（升级特效由 LicencePromotionUI 自己播）
        LicenceSystem.Passed += OnLicencePassed;
        EnsureIntroCover();
        if (ShouldHideTownForIntro)
        {
            TownIntroVeil.EnsureShown();
            SetTownChromeVisible(false);
        }
        StartBlink();
        StartCoroutine(StaminaHudLoop());
        // 【2026-10-25 主人需求】主界面各布局入场动效（左侧从左/右上从右/底部从下滑入）；
        // 片头期间自动转 pending，等 SetTownChromeVisible(true) 揭开大厅时才播。
        TownEntranceMotion.Schedule(this);
    }

    void Start()
    {
        // 首次进城镇要接片头：不要在 Loading 尚未关掉时就把黑幕拆掉、把大厅亮出来。
        if (ShouldHideTownForIntro) return;
        TutorialDirector.ClearTownBlockers();
    }

    void EnsureIntroCover()
    {
        if (_introCover != null) return;
        _introCover = GetComponent<CanvasGroup>();
        if (_introCover == null)
            _introCover = gameObject.AddComponent<CanvasGroup>();
    }

    public static bool IsChromeVisible =>
        Instance != null
        && (Instance._introCover == null || Instance._introCover.alpha > 0.5f);

    /// <summary>片头与开场剧情期间隐藏/恢复公会大厅 UI。</summary>
    public static void SetTownChromeVisible(bool visible)
    {
        if (Instance == null) return;
        Instance.EnsureIntroCover();
        Instance._introCover.alpha = visible ? 1f : 0f;
        Instance._introCover.interactable = visible;
        Instance._introCover.blocksRaycasts = visible;
        // 【2026-10-25 主人需求】片头揭开大厅时补播入场动效（Schedule 在片头期间转了 pending）
        if (visible) TownEntranceMotion.PlayPending();
    }

    /// <summary>看板娘 SpeechBubble：打字机 + 多台词 + 闲时隐藏</summary>
    void EnsureSpeechBubbleTalker()
    {
        if (GetComponent<SpeechBubbleTalker>() == null)
            gameObject.AddComponent<SpeechBubbleTalker>();
        // 【2026-12-19 主人报「气泡框被邮件按钮挡住了」】主界面气泡只长高不长宽（右上角有邮件/设置按钮）
        GetComponent<SpeechBubbleTalker>().growHeightOnly = true;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (_blinkCo != null) StopCoroutine(_blinkCo);
        LicenceSystem.Passed -= OnLicencePassed;   // 2026-12-11：执照徽章即时换图订阅反订阅
    }


    /// <summary>确保底部导航组件存在并初始化为公会选中。</summary>
    void EnsureBottomNav()
    {
        var all = GetComponentsInChildren<MainBottomNav>(true);
        if (all != null && all.Length > 1)
        {
            // 只留一个，避免重复监听导致越点越卡
            for (int i = 1; i < all.Length; i++)
            {
                if (all[i] != null) Destroy(all[i]);
            }
        }

        if (bottomNav == null)
            bottomNav = GetComponentInChildren<MainBottomNav>(true);

        if (bottomNav == null)
        {
            Transform host = null;
            Transform bg = FindDeepChild(transform, "BottomNavBG");
            if (bg != null) host = bg.parent;
            if (host == null) host = FindDeepChild(transform, "BottomNav");
            if (host != null)
                bottomNav = host.gameObject.AddComponent<MainBottomNav>();
        }

        if (bottomNav != null)
            bottomNav.Initialize(MainNavTab.Guild);
    }

    /// <summary>
    /// 红点：不手摆每个图标图，运行时 Bind 到右上角。
    /// 有新消息时 RedDot.Set(key, true) 即可。
    /// </summary>
    void BindRedDots()
    {
        if (mailButton != null) RedDot.Bind(mailButton.transform, RedDot.Mail);
        if (dailyLoginButton != null) RedDot.Bind(dailyLoginButton.transform, RedDot.DailyLogin);
        if (noticeButton != null) RedDot.Bind(noticeButton.transform, RedDot.Notice);
        if (activityButton != null) RedDot.Bind(activityButton.transform, RedDot.Activity);
        if (shopButton != null) RedDot.Bind(shopButton.transform, RedDot.Shop);
        if (rankButton != null) RedDot.Bind(rankButton.transform, RedDot.Rank);

        if (bottomNav != null)
        {
            if (bottomNav.characterButton != null)
                RedDot.Bind(bottomNav.characterButton.transform, RedDot.Character);
            if (bottomNav.tavernButton != null)
                RedDot.Bind(bottomNav.tavernButton.transform, RedDot.Tavern);
            if (bottomNav.logButton != null)
                RedDot.Bind(bottomNav.logButton.transform, RedDot.Log);
        }
    }

    /// <summary>
    /// 【2026-10-25 主人拍板「顶条拆出来变成预制体，我去调位置」】
    /// 顶条真源 = <c>Resources/Prefabs/Town/TopBar.prefab</c>（体力/金币/钻石三列、标题徽章、
    /// 邮件/设置按钮、顶条底图都在里面）；GuildHallUI.prefab 已不再内嵌 TopBar —— 主人在
    /// TopBar.prefab 里调位置，所有共用顶条的界面（大厅/冒险/角色/酒馆…）同步生效。
    /// Awake 最先按路径实例化挂回大厅根下原位（原内嵌 TopBar 是根下第 3 个子节点，序号保留），
    /// 之后的按名绑定链路（AutoBindMissingRefs / WireHallClicks→ResolveHallButtonRefs /
    /// ResourceStrip.RegisterHall / TownSharedChrome）全部照常工作。
    /// 缺预制体 LogError 不兜底（AGENTS.md §4）。
    /// </summary>
    void EnsureTopBarFromPrefab()
    {
        if (transform.Find("TopBar") != null) return;   // 幂等：重入不重复建
        var prefab = Resources.Load<GameObject>("Prefabs/Town/TopBar");
        if (prefab == null)
        {
            Debug.LogError("[GuildHall] 顶条预制体取不到：Resources/Prefabs/Town/TopBar —— 顶条不显示（不兜底）");
            return;
        }
        var go = Instantiate(prefab, transform, false);
        go.name = "TopBar";
        go.transform.SetSiblingIndex(2);   // 原内嵌 TopBar 在大厅根下的兄弟序号（渲染顺序保持）
    }

    void AutoBindMissingRefs()
    {
        if (mascotEyes == null)
        {
            Transform eyes = FindDeepChild(transform, "eyes");
            if (eyes != null) mascotEyes = eyes as RectTransform;
        }
        if (mascotEyes != null)
            _eyesBaseScale = mascotEyes.localScale;

        if (staminaText == null)
        {
            Transform staminaPanel = FindDeepChild(transform, "体力Panel");
            if (staminaPanel != null)
            {
                // 【2026-10-25 修复「体力一直显示 999」】顶条拆成独立预制体后主人把数字节点
                // 改名为「体力Text」（TopBar.prefab 真源），还按老内嵌顶条的「GoldText」找
                // 永远绑不上 → staminaText 恒 null → 预制体默认值 99999 一直挂在屏上。
                Transform t = FindDeepChild(staminaPanel, "体力Text");
                if (t != null) staminaText = t.GetComponent<Text>();
                Transform plus = FindDeepChild(staminaPanel, "PlusButton");
                if (plus != null) staminaPlusButton = plus.GetComponent<Button>();
                EnsureStaminaRegenLabel(staminaPanel);
            }
        }
        else if (staminaRegenText == null)
        {
            Transform staminaPanel = FindDeepChild(transform, "体力Panel");
            if (staminaPanel != null) EnsureStaminaRegenLabel(staminaPanel);
        }

        if (goldText == null)
        {
            Transform goldPanel = FindDeepChild(transform, "GoldPanel");
            if (goldPanel != null)
            {
                Transform t = FindDeepChild(goldPanel, "GoldText");
                if (t != null) goldText = t.GetComponent<Text>();
                Transform plus = FindDeepChild(goldPanel, "PlusButton");
                if (plus != null) goldPlusButton = plus.GetComponent<Button>();
            }
        }

        // 2026-10-22 主人拍板（T14）：顶条钻石余额按名绑定钻石Panel/钻石Text；只绑显示，加号不接任何点击
        if (diamondText == null)
        {
            Transform diamondPanel = FindDeepChild(transform, "钻石Panel");
            if (diamondPanel != null)
            {
                Transform t = FindDeepChild(diamondPanel, "钻石Text");
                if (t != null) diamondText = t.GetComponent<Text>();
            }
            if (diamondText == null)
                Debug.LogError("[GuildHall] 未找到顶条钻石余额节点 钻石Panel/钻石Text（应在主界面预制体顶条），钻石余额将无法显示");
        }

        // 【2026-10-25 主人加的 topleft 玩家名牌】名字 = StoryProgress.GetPlayerName()，等级 = LevelSystem.CurrentLevel；
        // 节点缺失 LogError 不兜底（AGENTS.md §4）。
        if (playerNameText == null || playerLevelText == null)
        {
            Transform plate = FindDeepChild(transform, "玩家名牌");
            if (plate == null)
            {
                Debug.LogError("[GuildHall] 未找到玩家名牌节点 玩家名牌（应在主界面预制体 topleft 下），玩家名字/等级不显示");
            }
            else
            {
                if (playerNameText == null)
                {
                    Transform t = FindDeepChild(plate, "Name");
                    if (t != null) playerNameText = t.GetComponent<Text>();
                }
                if (playerLevelText == null)
                {
                    Transform t = FindDeepChild(plate, "Level");
                    if (t != null) playerLevelText = t.GetComponent<Text>();
                }
                if (playerNameText == null || playerLevelText == null)
                    Debug.LogError("[GuildHall] 玩家名牌下缺 Name/Level 文本节点，玩家名字/等级显示不完整");
            }
        }

        // 【2026-10-25 主人加的 玩家名牌/Icon】当前头像：sprite 按存档槽位主动设图
        // （名牌 Icon 的 prefab sprite 引用是悬空旧 hex32，走路径加载，AGENTS.md §2.3）；
        // 运行时补 Button 接线（预制体只有 Image），点击打开头像选择框。缺节点 LogError 不兜底。
        // 【2026-10-28 恢复】10-27 需求是「角色页」头像去掉，主界面名牌头像被 8c43649c 误伤隐藏，
        // 当日按 8c43649c^ 原样还原（Icon 放大 1.3 + Button 接线）；名字/等级不受影响。
        if (_avatarRoot == null && playerAvatarIcon == null)
        {
            Transform plateForIcon = FindDeepChild(transform, "玩家名牌");
            // 【2026-11-03 主人把名牌 Icon 重做成「头像1」节点】优先找头像1，兼容旧命名 Icon
            Transform iconT = plateForIcon != null ? FindDeepChild(plateForIcon, "头像1") : null;
            bool isHeadNode = iconT != null;   // true = 三件套容器（无 Image）；false = 旧叶子 Icon
            if (iconT == null) iconT = plateForIcon != null ? FindDeepChild(plateForIcon, "Icon") : null;
            if (iconT != null)
            {
                if (isHeadNode) _avatarRoot = iconT;   // 根节点无 Image：存 Transform 才绑得上三件套
                playerAvatarIcon = iconT.GetComponent<Image>();   // 头像1 场景下为 null，属正常
                // 【2026-11-03 主人拍板「用预制体里的」】Icon 尺寸完全以 prefab 为准，代码不碰大小（历史 1.3 倍放大已作废）
                var openBtn = iconT.GetComponent<Button>();
                if (openBtn == null) openBtn = iconT.gameObject.AddComponent<Button>();
                openBtn.transition = Selectable.Transition.None;
                openBtn.onClick.RemoveAllListeners();
                openBtn.onClick.AddListener(OpenAvatarSelect);
                Debug.Log("[GuildHall] 名牌头像 Button 已接线（点击开头像选择弹窗），节点=" + iconT.name
                    + " 三件套模式=" + isHeadNode);
            }
            else
                Debug.LogError("[GuildHall] 玩家名牌下缺 头像1/Icon 节点，头像不显示也无法点开头像选择框");
        }

        // 【2026-10-24 主人拍板「提取顶条资源条」】金/钻引用绑完后再提取（迁移保留引用，主界面刷新照常生效）；
        // 幂等：场景重载后旧列随场景销毁，这里自动从新 TopBar 重新提取。见 ResourceStrip.cs。
        ResourceStrip.RegisterHall(transform);
    }

    void EnsureStaminaRegenLabel(Transform staminaPanel)
    {
        if (staminaPanel == null) return;
        Transform exist = FindDeepChild(staminaPanel, "RegenTimer");
        if (exist != null)
        {
            staminaRegenText = exist.GetComponent<Text>();
            return;
        }

        var go = new GameObject("RegenTimer", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(staminaPanel, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -2f);
        rt.sizeDelta = new Vector2(0f, 28f);
        var text = go.GetComponent<Text>();
        text.font = GameFonts.GetChinese();
        text.fontSize = 20;
        text.alignment = TextAnchor.UpperCenter;
        text.color = new Color(0.95f, 0.9f, 0.55f, 1f);
        text.raycastTarget = false;
        text.text = "";
        staminaRegenText = text;
    }

    /// <summary>预制体上的「冒险者公会」统一改成皇家冒险者公会，不写回 prefab。</summary>
    void ApplyGuildNameTexts()
    {
        var texts = GetComponentsInChildren<Text>(true);
        if (texts == null) return;
        string full = GameConfig.GUILD_NAME;
        for (int i = 0; i < texts.Length; i++)
        {
            var t = texts[i];
            if (t == null || string.IsNullOrEmpty(t.text)) continue;
            if (t.text.Contains(full)) continue;
            if (t.text.Contains("冒险者公会"))
                t.text = t.text.Replace("冒险者公会", full);
        }
    }

    /// <summary>未接通入口运行时隐藏（可重复调用；切回公会页时会再刷一遍）。</summary>
    public void HideUnfinishedHallButtons()
    {
        ResolveHallButtonRefs();
        // 未接通或半成品：运行时隐藏，不改预制体；清单见 Docs/软著后开发备忘.md「主界面暂隐入口」
        SetBtnHidden(noticeButton);
        SetBtnHidden(rankButton);
        // 2026-10-16 主人拍板：信件按钮放出来（OnMailClicked 一键领完所有未领邮件）
        SetBtnHidden(activityButton);    // 名义活动，实际开里程页，易误导
        SetBtnHidden(noticeBoardButton); // 公告栏
        SetBtnHidden(armoryButton);      // 武器库（遗产浏览）
        SetBtnHidden(licenseHallButton); // 执照厅
        // 2026-10-15 主人拍板：商城按钮隐藏。
        // 2026-10-31 主人拍板「商店功能删掉」→ ShopUI/ShopSystem 已删，这里只留藏按钮（预制体节点仍在，不手改预制体）
        SetBtnHidden(shopButton);
        // 按节点名再兜底（引用丢失时仍能藏）
        HideNamed("NoticeButton", "RankButton", "ActivityButton",
            "NoticeBoard", "Armory", "LicenseHall", "ShopButton", "Turn");
        // 保留：底栏五入口、设置、咨询台、金币/体力加号
    }

    void ResolveHallButtonRefs()
    {
        // 【2026-10-26 修「主界面邮件/设置打不开」】主人把按钮重新摆在 topright 下，节点名是中文
        // 「邮件」「设置」（GuildHallUI.prefab），且序列化引用为空——只按旧英文名找会全落空、
        // 点击事件接不上。英文名找不到时按中文名兜底（找得到就不动，最小增量）。
        if (mailButton == null) mailButton = FindBtn("MailButton");
        if (mailButton == null) mailButton = FindBtn("邮件");
        if (dailyLoginButton == null) dailyLoginButton = FindBtn("DailyLoginButton");
        // 看板人物：预留替换接口——绑「看板/show」的 Image（无则按节点名兜底；大小不动）
        if (boardCharacterImage == null)
        {
            var boardNode = FindDeepChild(transform, "看板");
            var showT = boardNode != null ? boardNode.Find("show") : null;
            if (showT != null) boardCharacterImage = showT.GetComponent<Image>();
        }
        // 看板人物：复用剧情立绘同款待机——只保留以底部为轴的呼吸缩放
        // （主人 2026-10-16：不要上下浮动/微倾，脚来回飘看着怪，tavernSway 关掉）
        if (boardCharacterImage != null)
            PortraitIdleMotion.EnsureOn(boardCharacterImage.rectTransform, 0.3f, tavernSway: false, breathAmount: boardBreathAmount);
        if (noticeButton == null) noticeButton = FindBtn("NoticeButton");
        if (activityButton == null) activityButton = FindBtn("ActivityButton");
        if (rankButton == null) rankButton = FindBtn("RankButton");
        if (shopButton == null) shopButton = FindBtn("ShopButton");
        if (settingsButton == null) settingsButton = FindBtn("SettingsButton");
        if (settingsButton == null) settingsButton = FindBtn("设置");
        if (noticeBoardButton == null) noticeBoardButton = FindBtn("NoticeBoard");
        if (licenseHallButton == null) licenseHallButton = FindBtn("LicenseHall");
        if (armoryButton == null) armoryButton = FindBtn("Armory");
        if (receptionistButton == null) receptionistButton = FindBtn("Receptionist");
    }

    Button FindBtn(string name)
    {
        var t = FindDeepChild(transform, name);
        return t != null ? t.GetComponent<Button>() : null;
    }

    void HideNamed(params string[] names)
    {
        for (int i = 0; i < names.Length; i++)
        {
            var t = FindDeepChild(transform, names[i]);
            if (t != null) t.gameObject.SetActive(false);
        }
    }

    void WireHallClicks()
    {
        // 导航改由 MainBottomNav 负责，这里只接大厅自身控件
        HideUnfinishedHallButtons();

        if (settingsButton != null)
            settingsButton.onClick.AddListener(() => BattleSettingsPanel.Ensure().Open(SettingsHost.Town));
        // 2026-10-16 主人拍板：信件按钮放出来——点击一键领完所有未领邮件
        if (mailButton != null)
        {
            mailButton.onClick.RemoveAllListeners();
            mailButton.onClick.AddListener(OnMailClicked);
        }
        // 每日登录按钮：使用主界面预制体右列的 DailyLoginButton 节点（主人 2026-10-16 加的），点击打开每日登录面板
        EnsureDailyLoginButton();
        // 竹篓纳福入口（2026-10-28 主人拍板）：每日登录下方一格，运行时克隆生成（不动预制体）；
        // 玩法未上线前点击弹占位告知，接线只在 MiniGameEntryUI.OnClicked 一处。
        // 2026-10-30 主人拍板：入口先隐藏（MiniGameEntryUI.EntryEnabled = false），玩法本体保留，置 true 即恢复。
        MiniGameEntryUI.EnsureInGuildHall(dailyLoginButton);
        // 竞技场入口（2026-10-29）：纳福入口隐藏后落在每日登录下方一格，运行时克隆生成（不动预制体），接线只在 ArenaEntryUI.OnClicked 一处。
        ArenaEntryUI.EnsureInGuildHall(dailyLoginButton);
        // 右列黑底还原（2026-10-30 主人指令，图 meta 56 字符断链走路径加载）；
        // 【2026-12-20 主人「宽122 高130 z旋转90」】写死固定规格，不再按按钮数拉长
        RestoreRightBarBg();
        // 看广告送佣兵入口（2026-10-31 主人拍板 + 主人手摆）：预制体 RightBar 下主人手摆的
        // 「广告佣兵」节点（位置/图标/文案/黑底主人已手调），运行时只接线 + 挂红点，不克隆不动排版。
        AdMercEventEntryUI.EnsureInGuildHall(dailyLoginButton);
        // 看视频领钻入口（2026-11-02 主人拍板：分享功能下线，主界面加领钻按钮 → 看激励视频给钻）：
        // 运行时克隆每日登录按钮落到右列列尾，发奖走 ResourceAdRewards.TryClaimDiamond 唯一出口。
        // 必须放在 AdMercEventEntryUI 之后 —— 列尾位置按「折叠后」的可见按钮最低点算。
        DiamondAdEntryUI.EnsureInGuildHall(dailyLoginButton);
        // 跑酷入口（T7）已下线（2026-11-11 主人拍板：小游戏合集入口里已有跑酷，主界面不再单挂）。
        // RunEntryUI.EnsureInGuildHall(dailyLoginButton);
        // 小游戏合集入口：运行时克隆每日登录按钮落到右列列尾，点击打开合集弹窗。
        MiniGameHubEntryUI.EnsureInGuildHall(dailyLoginButton);
        // 城镇入口·大地图（2026-11-22 主人拍板：入口从关卡界面搬到主界面）：运行时克隆每日登录按钮
        // 落到右列列尾，点击打开天空王国城堡地图界面（点城门进大地图）；未通关第 1 章第 10 关整颗隐藏。
        SlgTownEntryUI.EnsureInGuildHall(dailyLoginButton);
        // 里程商店入口（2026-11-29 主人拍板：主界面左侧多加一个入口方便查看）：运行时克隆每日登录按钮
        // 落到左列 LeftBar，点击打开冒险日志并弹里程商店面板（复用侧栏 Emblem 同一路径）。
        MileageShopEntryUI.EnsureInGuildHall(dailyLoginButton);
        // 执照考核入口（2026-12-11 主人拍板）：运行时克隆到 LeftBar，排在里程商店下方一格，点击开执照弹窗。
        LicenceEntryUI.EnsureInGuildHall(dailyLoginButton);
        // 史莱姆农场抽奖入口（2026-12-16 主人拍板「主界面常驻按钮」）：同样式克隆到 LeftBar 列尾，点击开农场抽奖。
        // 【2026-12-20 16:2x 报「左侧图标叠在一起」】摆位挪到 AlignLeftColumnToRightColumn 之后：
        // 农场必须落在里程商店【对齐后】的最终位置下方一格；放在对齐前会用商店旧位置算，
        // 对齐把商店拽走后两者就撞在一起。真正摆位在下面 Align 之后那次调用。
        // 切换人物按钮：主界面预制体 HallScene 下的 Turn 节点（主人 2026-10-16 加的），点击随机换看板人物
        EnsureTurnButton();
        // 商店入口：2026-10-31 主人拍板「商店功能删掉」→ ShopUI / ShopSystem 已整体删除，
        // 这里不再接点击（按钮本身由 HideUnfinishedHallButtons 藏掉）。要复活商店需重建这两个类。
        // 2026-09-19：这两个加号原是「看广告」入口，现已改成钻石开启，不属于广告内容，
        // 所以聚光灯版本也要显示（原先 SpotlightBuild.Enabled 时会整个隐藏）。
        if (goldPlusButton != null)
        {
            goldPlusButton.gameObject.SetActive(true);
            goldPlusButton.onClick.RemoveAllListeners();
            goldPlusButton.onClick.AddListener(ResourceAdRewards.TryClaimGold);
        }
        if (staminaPlusButton != null)
        {
            staminaPlusButton.gameObject.SetActive(true);
            staminaPlusButton.onClick.RemoveAllListeners();
            staminaPlusButton.onClick.AddListener(ResourceAdRewards.TryClaimStamina);
        }

        // 【2026-11-03 主人报「竞技场隐藏后黑底仍拉长」】所有入口接完/藏完后统一再算一次黑底：
        // 【2026-12-20 起停用】黑底固定 122×130 + z 旋转 90（RestoreRightBarBg 写死），
        // 拉长逻辑由 EnableRightBarBgStretch=false 关掉；此调用保留在原位，开关改 true 即恢复。
        FitRightBarBgToButtons();
        // 【2027-01-01 主人「没有开通每日登录就先隐藏 功能开放前两关可以有预告」】
        // 未开通（未通关第 3 关）时隐藏每日登录入口，右列其余入口随后由 ArrangeColumnsAsList 自动上移补位；
        // 开放前两关的解锁预告仍走结算界面 FeatureUnlock.NextUnlockedPreviewText，不受影响。
        // （2026-12-28 曾为常显 + 点击拦截提示，现由 EnableDailyLoginHideWhenLocked 开关切回隐藏。）
        ApplyDailyLoginVisibility();
        // 【2026-12-28 主人「左右两侧入口位置提前布好在预制体里，功能开放只显示图标」】
        // 左列入口槽位已写进 GuildHallUI.prefab（MileageShopButton / SlimeFarmButton 固定位置），
        // 运行时不再按右列可见按钮对齐覆盖预制体槽位；置开关 true 即恢复 12-20 对齐行为。
        AlignLeftColumnToRightColumn();
        // 【2026-12-20 报「左侧图标叠在一起」】对齐后再生成/重排农场：
        // 此时里程商店已在配对后的最终位置，农场 PlaceAtColumnBottom 取到的就是正确基准，
        // 落在商店下方一格，不再与商店重叠。对齐逻辑本身仍把农场排除，不参与配对。
        SlimeFarmEntryUI.EnsureInGuildHall(dailyLoginButton);

        // 【2026-12-29 主人「隐藏补位，位置就按现在的这个高度，像列表一样打开自动排版」】
        // 所有入口显隐定完后统一自动竖排：隐藏不占位、下方补位、格距取预制体当前列间距。
        ArrangeColumnsAsList();

        // 【2026-12-20 主人「把主界面上的图标的字加上描边」】所有入口生成完后统一补描边（幂等）
        EnsureEntryNameOutlines();
        // 【2026-12-27 主人「给主界面的左右两侧的图标加个白色描边」】只给左右列入口图标挂白色外描边材质（幂等）
        EnsureEntryIconOutlines();
    }




}
