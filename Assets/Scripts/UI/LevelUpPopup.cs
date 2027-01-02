using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 恭喜升级弹窗（2026-10-25 主人拍板「接玩家升级 · 玩家升级按完成的一次关卡给一次经验」）。
///
/// 预制体 = Resources/Prefabs/Town/恭喜升级（主人摆好：根自带 Canvas，Dim 黑幕带 Button，
/// 升级特效粒子 quan/MagicDust 挂在 effect 节点下、playOnAwake）。代码只写文本
/// （第一行 等级前后；第二行 只写属性名 + 实际收益，如「生命 +10」；2026-11-25 主人拍板「不加职业名/称呼前缀」）
/// + 播弹出动效，其余全用预制体本身——不改预制体、不造节点、不动布局尺寸（铁律 20）。
/// 【2026-11-25 主人拍板「升级给的属性提升排除职业名字，只写生命+10这种」】
/// 第二行只显「属性名 + 实际收益」（剑盾 +10 / 法师 +2 / 游侠 +1%），取当前职业的真实成长；
/// 职业名与「冒险者/玩家」等称呼前缀一律不写，「职业」文本节点清空（预制体一字不动）。
/// 法师/游侠每级额外加的血是等级成长里的隐性项，不写进弹窗；全是短文案 → 字号一律沿用预制体
/// 那一档（36 号，与剑盾一致）、不折行不溢出，不需要任何字号/换行适配。
///
/// 弹出动效（2026-10-25 主人口述时序，各段时长为动效常量可调）：
///   ① 「升级」标题从 pos.y=0 猛弹出（scale 0→预制体基准，OutBack 回弹）；
///   ② 紧接着 effect 节点出现（粒子 playOnAwake，靠激活播放）；
///   ③ 「升级」标题 pos.y 从 0 上移到预制体基准位（主人定的 ≈300，真值取预制体）；
///   ④ 「底」节点 CanvasGroup alpha 0→1；
///   ⑤ 「第一行」下子节点按 x 从左到右（等级提升→升级前→箭头→升级后）依次弹出。
/// 几何真值全部取自预制体节点本身（捕获基准→播完精确写回，零布局残留，先例 TownEntranceMotion）。
///
/// 触发 = LevelSystem 通关结算升级（经验唯一入口 = 完成关卡，主线/支线才给），见 LevelSystem.AddStageClearExp。
/// 【2026-10-25 主人拍板「战斗结束回到冒险界面才触发」】结算时刻只挂起（QueueForTown），
/// Town 场景就绪后由 TownSceneBootstrap 调 FlushPending 弹出；中途退游戏挂起即丢（等级已落盘，只丢演出）。
/// 【2026-11-22 主人拍板「对 合并」】连升合并成一窗（1→3 一次弹完），推翻 11-12 的「一级一窗不合并」口径。
/// 队列仍逐条弹（多次不同来源的升级不叠窗），但每次升级区间整段入队一条，成长按 delta 显示。
/// 【2026-11-12 主人拍板「一登录就升级」】日常任务 / 回城补发的升级走 DeferUntilBattle 延后账：
/// 登录瞬间 DailyTaskSystem.Settle 会发每日登录等经验，直接入队就会被进镇那次 FlushPending 弹出来；
/// 改成先攒着，等 AddStageClearExp 打完一关才搬进待弹队列 —— 经验照发、等级照涨，只把演出推迟。
/// 点 Dim（黑幕）随时关闭；一次性演出用完即毁（先例 BattleResultScreen）。
/// 预制体 / 关键节点缺失 LogError 不兜底（AGENTS.md §4）。
/// </summary>
public static class LevelUpPopup
{
    const string PrefabPath = "Prefabs/Town/恭喜升级";

    static GameObject _host;

    /// <summary>当前是否有升级弹窗在显示（战斗结果界面用它挡住「点任意处跳过」，防点黑幕误触回城）。
    /// 只读状态查询，不改弹出/关闭逻辑；Close() 里 _host 置 null 即刻返回 false。</summary>
    public static bool IsShowing => _host != null;

    // —— 挂起账（2026-10-25 主人拍板「战斗结束回到冒险界面才触发」）——
    // 结算时刻战斗里不弹，只记账；Town 就绪（TownSceneBootstrap 收尾）统一吐出。
    // 【2026-11-22 主人拍板「对 合并」】连升整段入一条挂起（before→after 一窗弹完，如 1→3），
    // 推翻 11-12 「绝不合并成 4→7」；不同来源的多次升级仍按入队顺序逐条弹，不叠窗。
    static readonly Queue<KeyValuePair<int, int>> _pending = new Queue<KeyValuePair<int, int>>();

    // —— 延后账（【2026-11-12 主人拍板】「一登录就升级」的修法）——
    // 日常任务 / 回城补发的升级**不进 _pending**：那些经验是登录瞬间结算的，
    // 直接入队会被 TownSceneBootstrap 进镇那次 FlushPending 当场弹出来。
    // 这里先单独攒着，等玩家真打完一关（AddStageClearExp）才搬进 _pending，
    // 跟着那一关的结算一起弹 —— 经验照发、等级照涨，只是演出等到打完关。
    static readonly Queue<KeyValuePair<int, int>> _deferred = new Queue<KeyValuePair<int, int>>();

    /// <summary>
    /// 【2026-11-22 主人拍板「对 合并」】整段升级入一条挂起（before→after 一窗弹完，如 1→3）；
    /// Town 就绪后弹出，玩家点黑幕关闭才弹下一条（不同来源的多次升级仍逐条）；
    /// 中途退游戏挂起即丢（等级已落盘，只丢演出）。Show 内第二行已按 delta 显示成长。
    /// </summary>
    public static void QueueForTown(int beforeLevel, int afterLevel)
    {
        if (afterLevel <= beforeLevel) return;
        _pending.Enqueue(new KeyValuePair<int, int>(beforeLevel, afterLevel));
    }

    /// <summary>
    /// 【2026-11-12 主人拍板】日常任务 / 回城补发的升级：只记账，**不**进待弹队列。
    /// 这些经验的结算发生在登录瞬间（QuestBarBinder 轮询 → DailyTaskSystem.Settle），
    /// 入 _pending 就会被进镇那次 FlushPending 当场弹成「一登录就升级」。
    /// 攒在这里，等 AddStageClearExp 调用 <see cref="FlushDeferredIntoQueue"/> 搬进正式队列。
    /// </summary>
    public static void DeferUntilBattle(int beforeLevel, int afterLevel)
    {
        if (afterLevel <= beforeLevel) return;
        // 与 QueueForTown 同口径（2026-11-22 合并）：一整段入一条，演出时一窗显示。
        _deferred.Enqueue(new KeyValuePair<int, int>(beforeLevel, afterLevel));
    }

    /// <summary>
    /// 打完一关（LevelSystem.AddStageClearExp）时调用：把攒着的日常升级搬进待弹队列，
    /// 顺序 = 先攒的先弹，再弹本关新升的那几级。无攒项 no-op。
    /// </summary>
    public static void FlushDeferredIntoQueue()
    {
        while (_deferred.Count > 0)
            _pending.Enqueue(_deferred.Dequeue());
    }

    /// <summary>
    /// Town 就绪 / 城镇结算时调用；
    /// 有窗在显示则不动，队列剩余由关闭回调逐个续弹
    /// </summary>
    public static void FlushPending()
    {
        if (IsHoldActive()) return;   // 【2027-01-02 B6】首次定职期间按住不弹，队列原样保留（带 200s 自解锁兜底）
        if (_host != null) return;   // 已有窗在显示：等玩家点黑幕，由 OnDimClicked 续弹，绝不覆盖
        // 【2026-11-23】获得奖励窗在屏时让位：不清队列、只不弹，由它的关窗回调再拉一次
        // （QuestRewardClaim.ClaimMain 传 LevelUpPopup.FlushPending）。防升级窗 996 压到奖励窗 905 上。
        if (RewardPopupUI.IsShowing) return;
        if (_heldCurrent.HasValue)
        {
            var hc = _heldCurrent.Value;
            _heldCurrent = null;
            Show(hc.Key, hc.Value);
            return;
        }
        if (_pending.Count == 0) return;
        var e = _pending.Dequeue();
        Show(e.Key, e.Value);
    }

    /// <summary>弹恭喜升级（升级前 beforeLevel → 升级后 afterLevel）。连升整段一窗（2026-11-22 合并）；不同来源的多次升级由队列逐条弹。</summary>
    public static void Show(int beforeLevel, int afterLevel)
    {
        if (IsHoldActive())   // 自检补齐：直接调 Show 的外部入口也走同一条 hold 约束，不绕过
        {
            QueueForTown(beforeLevel, afterLevel);
            return;
        }
        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError("[LevelUpPopup] 找不到预制体 Resources/" + PrefabPath + "，升级弹窗不弹（不兜底）");
            _pending.Clear();
            return;
        }

        Close();   // 重入保护：旧窗先收（连过关/连升级重弹时保证只有一个）
        _currentBefore = beforeLevel;
        _currentAfter = afterLevel;
        _host = Object.Instantiate(prefab);
        _host.name = "LevelUpPopup";
        Object.DontDestroyOnLoad(_host);   // 弹窗开着时结算链可能切场景，防误杀（先例 StaminaConfirmPopup）

        var canvas = _host.GetComponent<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("[LevelUpPopup] 恭喜升级预制体根上没有 Canvas，弹窗不弹（不兜底）");
            Close();
            _pending.Clear();
            return;
        }
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.LevelUpPopup, UICanvasSetup.ResolveUiCamera());

        // 文本绑定（按行作用域取，两行各有一个「升级后」，不能全局按名找）：
        // 第一行 = 等级 1 → 2；第二行 = 属性名 + 每级实际收益（2026-11-25：不显职业名/称呼前缀）
        var row1 = FindDeep(_host.transform, "第一行");
        if (row1 == null)
            Debug.LogError("[LevelUpPopup] 恭喜升级预制体缺「第一行」节点，等级数字不显示（不兜底）");
        else
        {
            SetText(row1, "升级前", beforeLevel.ToString());
            SetText(row1, "升级后", afterLevel.ToString());
            BumpFontSize(row1, 2);   // 2026-11-01 主人要求：标题下面的字字号大两号
            // 【2026-11-25 主人「排版优化」】「等级提升」标签节点宽只有 160，跟着 +2 到 42 号后
            // 4 个字放不下被裁成「等级提」（截图实锤缺字）；标签单独回到预制体 40 号，数字仍是大两号。
            SetNodeFontSize(row1, "等级提升", 40);
        }
        var row2 = FindDeep(_host.transform, "第二行");
        if (row2 == null)
            Debug.LogError("[LevelUpPopup] 恭喜升级预制体缺「第二行」节点，属性成长不显示（不兜底）");
        else
        {
            // 【2026-11-25 主人拍板「属性提升排除职业名字，只写生命+10这种」】
            // 不再轮换职业、不写职业名/称呼前缀：「职业」节点清空，只留属性名 + 实际收益。
            // 属性取当前所选职业的真实成长（剑盾/重装 +10 血、法师/牧师 +2 魔攻、游侠 +1% 攻速、狂战 +1 力量）。
            SetText(row2, "职业", "");
            var job = PlayerJobDefs.GetSelected();
            SetText(row2, "属性", LevelSystem.JobTendencyLabel(job));   // 生命/攻速/魔攻/力量（10-25 玩家口径）
            // 2026-11-11 主人「文案对齐」：这里原来显倾向点数（+1），改显每级实际收益（剑盾 +10 血、法师 +2 魔攻、游侠 +1% 攻速）
            // 2026-11-13 主人拍板：每级/每窗只显示一个属性；法师/游侠每级额外加的血是隐性项，不并进这一行。
            // 【2027-01-01 v2】传实际倾向点增量（51 级起平滑衰减 +3/+2 交替），文案按点数换算真实收益。
            SetText(row2, "升级后", LevelSystem.JobTendencyGainText(job,
                LevelSystem.TendencyTotalAt(afterLevel) - LevelSystem.TendencyTotalAt(beforeLevel)));
        }

        var dim = FindDeep(_host.transform, "Dim");
        var dimBtn = dim != null ? dim.GetComponent<Button>() : null;
        if (dimBtn == null)
        {
            Debug.LogError("[LevelUpPopup] 恭喜升级预制体缺 Dim 节点或 Dim 上没有 Button，弹窗关不掉（不兜底）");
            _pending.Clear();   // no Dim -> no continuation; avoid deadlocking later upgrade popups
            return;
        }
        dimBtn.onClick.RemoveAllListeners();
        dimBtn.onClick.AddListener(OnDimClicked);

        // 弹出动效（2026-10-25 主人口述时序，见类注释）
        var motion = _host.GetComponent<LevelUpPopupMotion>();
        if (motion == null) motion = _host.AddComponent<LevelUpPopupMotion>();
        motion.Play();
    }

    /// <summary>关闭并销毁弹窗（Dim 点击 / 重弹前置收窗共用）。</summary>
    public static void Close()
    {
        if (_host == null) return;
        Object.Destroy(_host);
        _host = null;
    }

    /// <summary>玩家点黑幕：关掉当前这一窗，队列还有下一段升级就弹下一条（连升已合并为一窗，不同来源不叠窗）。</summary>
    static void OnDimClicked()
    {
        Close();
        FlushPending();
    }

    static bool _holdForFirstJobPick;
    static float _holdStartedRealtime = -1f;
    static KeyValuePair<int, int>? _heldCurrent;
    static int _currentBefore, _currentAfter;

    /// <summary>
    /// 【2027-01-02 B6 自检加固】查询是否仍处于按住状态；带 200s 实时自解锁兜底——
    /// 防选职协程被外部 StopCoroutine(_flow)（如重进引导战 ResetBattleTutorialRuntime）强杀后，
    /// 后面的 SetHoldForFirstJobPick(false) 跑不到，导致升级窗被永久锁死。
    /// </summary>
    static bool IsHoldActive()
    {
        if (!_holdForFirstJobPick) return false;
        if (Time.realtimeSinceStartup - _holdStartedRealtime <= 200f) return true;
        Debug.LogWarning("[LevelUpPopup] 首次定职 hold 超过 200s 未解除，触发自解锁兜底（疑协程被外部强停）");
        SetHoldForFirstJobPick(false);
        return false;
    }

    /// <summary>【2027-01-02 B6 主人批准 + 自检加固】首次免费定职期间按住升级窗不弹：
    /// 已在屏的升级窗不 SetActive(false)（那会杀掉 LevelUpPopupMotion 协程导致恢复后卡在半路透明态），
    /// 而是记下等级区间后 Close() 销毁，解除时重新 Show 完整播一遍动效；队列与当前窗都不丢。</summary>
    public static void SetHoldForFirstJobPick(bool hold)
    {
        if (hold)
        {
            if (_holdForFirstJobPick) return;
            _holdForFirstJobPick = true;
            _holdStartedRealtime = Time.realtimeSinceStartup;
            if (_host != null)
            {
                _heldCurrent = new KeyValuePair<int, int>(_currentBefore, _currentAfter);
                Close();
            }
        }
        else
        {
            _holdForFirstJobPick = false;
            _holdStartedRealtime = -1f;
            FlushPending();
        }
    }

    /// <summary>【2026-11-02 清档硬规则】进程级 static 状态复位：清挂起队列 + 收窗。由 NewGameReset.ApplyAll 调用。</summary>
    public static void ResetForNewGame()
    {
        _holdForFirstJobPick = false;
        _holdStartedRealtime = -1f;
        _heldCurrent = null;
        _pending.Clear();
        _deferred.Clear();
        Close();
    }

    static void SetText(Transform scope, string nodeName, string value)
    {
        var node = scope != null ? FindDeep(scope, nodeName) : null;
        var text = node != null ? node.GetComponent<Text>() : null;
        if (text == null)
        {
            Debug.LogError("[LevelUpPopup] 恭喜升级预制体 " + scope.name + " 下缺 " + nodeName + " 文本节点，文案不显示（不兜底）");
            return;
        }
        text.text = value;
    }

    /// <summary>整行字号统一加大 delta（2026-11-01 主人要求「标题下面的字大两号」；字号属字体项，代码可改，不动预制体）。</summary>
    static void BumpFontSize(Transform scope, int delta)
    {
        if (scope == null) return;
        var texts = scope.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < texts.Length; i++) texts[i].fontSize += delta;
    }

    /// <summary>按行作用域把单个节点的字号设为绝对值（2026-11-25「等级提升」防裁字）。
    /// 用预制体基准 40，避免跟随 BumpFontSize 撑到 42 后 4 字超出 160 宽被截。缺节点 LogError 不兜底。</summary>
    static void SetNodeFontSize(Transform scope, string nodeName, int size)
    {
        var node = scope != null ? FindDeep(scope, nodeName) : null;
        var text = node != null ? node.GetComponent<Text>() : null;
        if (text == null)
        {
            Debug.LogError("[LevelUpPopup] 恭喜升级预制体 " + scope.name + " 下缺 " + nodeName + " 文本节点，字号不设（不兜底）");
            return;
        }
        text.fontSize = size;
    }

    internal static Transform FindDeep(Transform root, string name)
    {
        // 2026-10-28 收敛：实现已统一到 UiFind/UiFactory 唯一真源，此处保留私有签名以免动调用点
        return UiFind.Deep(root, name);
    }
}

/// <summary>
/// 恭喜升级弹出动效驱动（挂在弹窗实例上，随弹窗销毁）。
/// 先例 = TownEntranceMotion：手写协程、unscaledDeltaTime + 钳帧、捕获预制体基准、播完精确写回。
/// </summary>
class LevelUpPopupMotion : MonoBehaviour
{
    // ===== 时序常量（秒，动效参数非布局尺寸；主人想调节奏只动这里）=====
    const float TitlePopDur = 0.22f;     // ① 升级标题猛弹出
    const float EffectAt = 0.20f;        // ② effect 出现（紧跟弹出）
    const float MoveDelay = 0.45f;       // ③ 升级标题上移开始
    const float MoveDur = 0.30f;         //    上移时长（OutBack 收尾轻弹）
    const float BottomFadeDelay = 0.75f; // ④ 底 CanvasGroup 0→1（上移落位后）
    const float BottomFadeDur = 0.25f;
    const float RowStartDelay = 1.00f;   // ⑤ 第一行子节点依次弹出
    const float RowPopDur = 0.18f;
    const float RowStagger = 0.12f;
    /// <summary>单帧时长上限：结算帧可能卡顿，钳住防整段动画一帧跳完（先例 TownEntranceMotion）。</summary>
    const float MaxFrameDt = 0.05f;
    /// <summary>OutBack 回弹强度（轻量档，与 TownEntranceMotion 同值）。</summary>
    const float BackOvershoot = 1.0f;

    RectTransform _title;          // 「升级」标题
    GameObject _effect;            // effect（粒子容器，激活即播）
    CanvasGroup _bottomGroup;      // 「底」
    readonly List<RectTransform> _row1 = new List<RectTransform>();  // 「第一行」子节点，x 从左到右
    readonly List<RectTransform> _row2 = new List<RectTransform>();  // 「第二行」子节点，x 从左到右

    Vector2 _titleBasePos;
    Vector3 _titleBaseScale;
    readonly List<Vector3> _row1BaseScale = new List<Vector3>();
    readonly List<Vector3> _row2BaseScale = new List<Vector3>();

    public void Play()
    {
        CaptureNodes();
        SetStartState();
        StartCoroutine(CoPlay());
    }

    /// <summary>捕获预制体基准（真源），缺关键节点 LogError 并跳过对应段落（fail closed，不造替身）。</summary>
    void CaptureNodes()
    {
        var root = transform;
        var titleT = LevelUpPopup.FindDeep(root, "升级");
        if (titleT == null)
            Debug.LogError("[LevelUpPopup] 恭喜升级预制体缺「升级」标题节点，弹出/上移段跳过（不兜底）");
        else
        {
            _title = titleT as RectTransform;
            _titleBasePos = _title.anchoredPosition;
            _titleBaseScale = _title.localScale;
        }

        var effectT = LevelUpPopup.FindDeep(root, "effect");
        if (effectT == null)
            Debug.LogError("[LevelUpPopup] 恭喜升级预制体缺 effect 节点，特效段跳过（不兜底）");
        else
            _effect = effectT.gameObject;

        var bottomT = LevelUpPopup.FindDeep(root, "底");
        if (bottomT == null)
            Debug.LogError("[LevelUpPopup] 恭喜升级预制体缺「底」节点，底淡入段跳过（不兜底）");
        else
        {
            _bottomGroup = bottomT.GetComponent<CanvasGroup>();
            if (_bottomGroup == null)
                Debug.LogError("[LevelUpPopup] 「底」节点上没有 CanvasGroup，底淡入段跳过（不兜底）");
        }

        var row1T = LevelUpPopup.FindDeep(root, "第一行");
        if (row1T == null)
        {
            Debug.LogError("[LevelUpPopup] 恭喜升级预制体缺「第一行」节点，依次弹出段跳过（不兜底）");
            return;
        }
        CaptureRow(row1T, _row1, _row1BaseScale);

        // 第二行（2026-10-25 主人加）：在第一行播完后接着依次弹出；缺失只跳过本段（老预制体兼容）
        var row2T = LevelUpPopup.FindDeep(root, "第二行");
        if (row2T == null)
            Debug.LogError("[LevelUpPopup] 恭喜升级预制体缺「第二行」节点，第二行弹出段跳过（不兜底）");
        else
            CaptureRow(row2T, _row2, _row2BaseScale);
    }

    /// <summary>收一行子节点：按 x 从左到右（视觉顺序），捕获各自基准 scale（箭头 0.4 这类非 1 基准也正确）。</summary>
    void CaptureRow(Transform rowT, List<RectTransform> list, List<Vector3> scales)
    {
        var kids = new List<RectTransform>();
        for (int i = 0; i < rowT.childCount; i++)
            if (rowT.GetChild(i) is RectTransform rt) kids.Add(rt);
        kids.Sort((a, b) => a.anchoredPosition.x.CompareTo(b.anchoredPosition.x));
        list.AddRange(kids);
        scales.Clear();
        for (int i = 0; i < list.Count; i++) scales.Add(list[i].localScale);
    }

    /// <summary>摆动效起始位（同帧生效，首帧就是出场态，不会闪终态）。</summary>
    void SetStartState()
    {
        if (_title != null)
        {
            _title.anchoredPosition = new Vector2(_titleBasePos.x, 0f);   // 主人口径：pos.y=0 起跳
            _title.localScale = Vector3.zero;
        }
        if (_effect != null) _effect.SetActive(false);   // 粒子 playOnAwake：到拍再激活播放
        if (_bottomGroup != null) _bottomGroup.alpha = 0f;
        for (int i = 0; i < _row1.Count; i++) _row1[i].localScale = Vector3.zero;
        for (int i = 0; i < _row2.Count; i++) _row2[i].localScale = Vector3.zero;
    }

    /// <summary>第二行起始时刻 = 第一行最后一个弹完的瞬间（主人口径「第一行出现后接着出现」）。</summary>
    float Row2StartDelay
        => RowStartDelay + Mathf.Max(0, _row1.Count - 1) * RowStagger + RowPopDur;

    IEnumerator CoPlay()
    {
        bool effectShown = _effect == null;      // 缺节点视为该段已完成，不阻塞收尾
        bool bottomFaded = _bottomGroup == null;
        float endTime = Mathf.Max(
            MoveDelay + MoveDur,
            Mathf.Max(BottomFadeDelay + BottomFadeDur,
                      Row2StartDelay + Mathf.Max(0, _row2.Count - 1) * RowStagger + RowPopDur));

        float t = 0f;
        while (t < endTime)
        {
            t += Mathf.Min(Time.unscaledDeltaTime, MaxFrameDt);

            // ① 升级标题猛弹出（scale 0→基准，OutBack）
            if (_title != null)
            {
                float k = Mathf.Clamp01(t / TitlePopDur);
                _title.localScale = _titleBaseScale * EaseOutBack(k);
            }

            // ② effect 出现（激活即播粒子）
            if (!effectShown && t >= EffectAt)
            {
                _effect.SetActive(true);
                effectShown = true;
            }

            // ③ 升级标题上移（y 0→预制体基准位）
            if (_title != null)
            {
                if (t >= MoveDelay)
                {
                    float k = Mathf.Clamp01((t - MoveDelay) / MoveDur);
                    _title.anchoredPosition = new Vector2(_titleBasePos.x, _titleBasePos.y * EaseOutBack(k));
                }
                else
                {
                    _title.anchoredPosition = new Vector2(_titleBasePos.x, 0f);
                }
            }

            // ④ 底 CanvasGroup 0→1
            if (_bottomGroup != null)
            {
                _bottomGroup.alpha = t >= BottomFadeDelay
                    ? Mathf.Clamp01((t - BottomFadeDelay) / BottomFadeDur)
                    : 0f;
            }

            // ⑤ 第一行子节点依次弹出（x 从左到右，各自 OutBack）
            for (int i = 0; i < _row1.Count; i++)
            {
                float start = RowStartDelay + i * RowStagger;
                float k = Mathf.Clamp01((t - start) / RowPopDur);
                _row1[i].localScale = _row1BaseScale[i] * EaseOutBack(k);
            }

            // ⑥ 第二行子节点接着依次弹出（同款 OutBack，起始 = 第一行播完）
            for (int i = 0; i < _row2.Count; i++)
            {
                float start = Row2StartDelay + i * RowStagger;
                float k = Mathf.Clamp01((t - start) / RowPopDur);
                _row2[i].localScale = _row2BaseScale[i] * EaseOutBack(k);
            }

            yield return null;
        }

        // 终态兜底：精确写回捕获基准（与 TownEntranceMotion 同口径，零残留）
        Finish();
    }

    void Finish()
    {
        if (_title != null)
        {
            _title.anchoredPosition = _titleBasePos;
            _title.localScale = _titleBaseScale;
        }
        if (_bottomGroup != null) _bottomGroup.alpha = 1f;
        for (int i = 0; i < _row1.Count; i++)
            if (_row1[i] != null) _row1[i].localScale = _row1BaseScale[i];
        for (int i = 0; i < _row2.Count; i++)
            if (_row2[i] != null) _row2[i].localScale = _row2BaseScale[i];
    }

    /// <summary>OutBack：1 + (c1+1)·(k-1)^3 + c1·(k-1)^2，k=1 时精确回到 1（回弹不残留）。</summary>
    static float EaseOutBack(float k)
    {
        k = Mathf.Clamp01(k);
        float p = k - 1f;
        return 1f + (BackOvershoot + 1f) * p * p * p + BackOvershoot * p * p;
    }
}
