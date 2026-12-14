using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 【2026-11-02 主人拍板】toast 口吻分类：以前所有屏幕浮字都统一接一句傲娇尾巴，
/// 结果「奖励发放失败，请稍后重试」后面也挂「才、才不是关心你呢！」，功能提示全变了味。
/// 现在按类走：默认 <see cref="ToastTone.Plain"/>（原文照发），
/// 只有「看板娘主动说话」的引导 / 闲聊文案才显式标 <see cref="ToastTone.Persona"/>。
/// </summary>
public enum ToastTone
{
    /// <summary>系统 / 奖励 / 错误 / 操作指引：一个字都不加工（默认）。</summary>
    Plain = 0,
    /// <summary>看板娘口吻：句尾可以接一句傲娇短语（只给引导 / 闲聊）。</summary>
    Persona = 1,
}

/// <summary>
/// 全局提示 Toast（DontDestroyOnLoad）：深色半透明底板 + 文案。
/// 登录未勾协议、存档提示、商人关等屏幕浮字一律走这里 / UIManager.ShowToast。
/// </summary>
public class GlobalToastUI : MonoBehaviour
{
    static GlobalToastUI _instance;
    Text _label;
    CanvasGroup _cg;
    GameObject _root;
    RectTransform _rootRt;
    Vector2 _basePos;
    // 【2026-11-09】普通 toast（含任务奖励汇总队列）整体上移 30 设计像素；
    // 战斗飞字 ShowFlythrough 仍走 _basePos 原位。两个基准都在 Build 里一次算好，
    // CoPlay 用 _toastBasePos、CoFlythrough 用 _basePos，不再各写偏移。
    const float ToastLiftPx = 30f;
    Vector2 _toastBasePos;
    Coroutine _co;
    Canvas _canvas;

    // 【2026-12-14 主人拍板】奖励类 toast（获得/掉落/宝箱/已装备…）换像素描边底板；
    // 其它提示（错误/登录/功能）保持原深灰黑半透明底板，一个字不改。
    // sprite 走路径加载（项目铁律：56 字符 guid 一律路径加载，代码不依赖 prefab 的 sprite guid 引用）。
    const string RewardPlatePath = "Art/UI/RewardToastPlate";
    Sprite _rewardPlateSprite;
    Image.Type _defaultPlateType = Image.Type.Simple;

    /// <summary>
    /// 是否走奖励底板。只用正向奖励文案特征判定，不碰 force——
    /// force 还混着「积分不足 / 次数用完 / 判负」等大量错误提示，拿它当奖励会误伤。
    /// 保守策略：先排负面词，再匹配奖励词；拿不准的提示一律走原黑底。
    /// </summary>
    static readonly string[] RewardDenyWords =
    {
        "无法", "失败", "不足", "用完", "已满", "未达成", "未解锁", "未发放", "没说动",
        "判负", "暂未开放", "维护", "先去", "无需", "还未", "已看完", "冻结",
    };
    static readonly string[] RewardHitWords =
    {
        "获得", "奖励", "掉落", "宝箱", "已装备", "折合金币", "翻倍", "双倍",
        "抽奖币", "已领取", "恭喜", "免费抽",
    };
    static bool IsRewardMessage(string msg)
    {
        if (string.IsNullOrEmpty(msg)) return false;
        for (int i = 0; i < RewardDenyWords.Length; i++)
            if (msg.Contains(RewardDenyWords[i])) return false;
        for (int i = 0; i < RewardHitWords.Length; i++)
            if (msg.Contains(RewardHitWords[i])) return true;
        return false;
    }

    public static bool IsShowing =>
        _instance != null && _instance._root != null && _instance._root.activeSelf;

    public static string CurrentMessage =>
        _instance != null && _instance._label != null ? _instance._label.text : "";

    public static void Hide()
    {
        if (_instance == null) return;
        if (_instance._co != null)
        {
            _instance.StopCoroutine(_instance._co);
            _instance._co = null;
        }
        if (_instance._cg != null) _instance._cg.alpha = 0f;
        if (_instance._root != null) _instance._root.SetActive(false);
        if (_instance._rootRt != null) _instance._rootRt.anchoredPosition = _instance._toastBasePos;
    }

    public static void Show(string msg) => Show(msg, false, ToastTone.Plain);

    /// <summary>
    /// 【2026-10-06 主人拍板】物品变动（获得 / 分解 / 丢弃）必须让玩家看到 ——
    /// 哪怕屏幕上正有对话 / 引导遮罩 / 气泡在显示，也要弹出来，不能被 <see cref="AnyBubbleShowing"/> 吞掉。
    /// 走 <paramref name="force"/> = true 这一条；普通提示（「暂时无法前往」之类）仍走默认压制，避免盖住对话。
    /// 出口仍是这一个 <see cref="Show"/>，不另起一套。
    /// </summary>
    public static void Show(string msg, bool force) => Show(msg, force, ToastTone.Plain);

    /// <summary>看板娘口吻 toast（句尾可能接一句傲娇短语）：只给引导 / 闲聊文案用。</summary>
    public static void ShowPersona(string msg) => Show(msg, false, ToastTone.Persona);
    public static void ShowPersona(string msg, bool force) => Show(msg, force, ToastTone.Persona);

    /// <summary>唯一实现：按 <paramref name="tone"/> 决定要不要套人设，其余行为与以前一致。</summary>
    public static void Show(string msg, bool force, ToastTone tone)
    {
        if (string.IsNullOrEmpty(msg)) return;
        if (tone == ToastTone.Persona) msg = Persona(msg);
        // 直接调 GlobalToastUI 的路径也要挡气泡 —— 除非 force（物品变动）
        if (!force && AnyBubbleShowing) return;
        // 【2026-11-01 修「loading 界面弹任务完成」】Loading 遮罩显示期间先把 toast 攥住，
        // 遮罩收掉（BattleLoadingOverlay.Hide）时再放出来——日常任务结算（QuestBarBinder 轮询）
        // 一进城就跑，toast 会弹在还没退场的 Loading 上面。只挡显示时机，结算/发奖照旧。
        if (BattleLoadingOverlay.IsShowing)
        {
            _heldMsg = msg;      // 同 CoPlay「后一条顶掉前一条」的既有语义，只留最后一条
            _heldForce = force;
            return;
        }
        // 【2026-11-14 主人报「这个字怎么在这出来了」】进关氛围横幅（BattleAmbienceBanner）
        // 展示期间 toast 攥住，横幅淡出销毁时经 OnTextBannerFinished 放出 ——
        // toast 底板(anchor 0.55)与横幅文字(正中略偏上)同位，同时显示会两组字叠在一起。
        // 与主人 2026-11-13 拍板「一进战斗不要直接出现 toast，要前面有铺垫」同口径；
        // force（物品变动）也攥住，只延迟不吞，横幅收掉后照常看到。
        if (BattleAmbienceBanner.IsTextBannerShowing)
        {
            _heldMsg = msg;
            _heldForce = force;
            return;
        }
        Ensure().Play(msg);
    }

    // ============ 【2026-11-06 主人拍板】任务奖励汇总 toast 排队播报 ============
    // 连续多条任务同拍结算 → 排队逐条播：一条向上飘走淡出后，下一条从原位淡入；不许后顶前。
    // 普通 Show / ShowPersona / Hide 的「后顶前」语义一行未改，队列只服务于任务奖励汇总。
    static readonly Queue<string> _queued = new Queue<string>();
    const int QUEUE_MAX = 8;   // 防刷屏：等待队列封顶

    /// <summary>
    /// 排队播报一条汇总 toast（任务奖励明细专用）。固定走实例 Play：Plain 原文照发、
    /// 不套 Persona 尾巴、不被 AnyBubbleShowing 压制，重绑相机也不丢。
    /// 【2026-11-13 主人拍板】Loading 遮罩显示期间只入队、不起播（登录瞬间日常任务就结算，
    /// 原先的汇总 toast 会压在还没退场的 Loading 上）；遮罩收掉后由 FlushHeldToast 冲刷队列。
    /// 空闲（_co == null）时立即起播，否则只入队；CoPlay 收尾会自动接播下一条。
    /// 已知边界：普通 toast 打断队列播报时，被顶掉的只是「正在播的那条」（后顶前语义不变），
    /// 队列里剩余未播条目会在那条普通 toast 的 CoPlay 结束后接着播，信息不丢。
    /// </summary>
    public static void ShowQueued(string msg)
    {
        if (string.IsNullOrEmpty(msg)) return;
        if (_queued.Count >= QUEUE_MAX) return;   // 队列满：丢弃后来的，不顶掉正在播的
        _queued.Enqueue(msg);
        if (BattleLoadingOverlay.IsShowing) return;   // 等 Loading 收起再播，不盖遮罩
        if (_instance == null || _instance._co == null)
            PlayNextQueued();
    }

    /// <summary>出队一条走实例 Play；队列空 / Loading 未收则什么也不做（队列留着等冲刷）。
    /// ShowQueued 起播、CoPlay 收尾、FlushHeldToast 冲刷共用。</summary>
    static void PlayNextQueued()
    {
        if (BattleLoadingOverlay.IsShowing) return;   // 队列原样留着，遮罩收掉后再播
        // 【2026-11-14】进关氛围横幅展示期间不起播，队列留着（横幅销毁时 OnTextBannerFinished 接播）
        if (BattleAmbienceBanner.IsTextBannerShowing) return;
        if (_queued.Count == 0) return;
        Ensure().Play(_queued.Dequeue());
    }

    /// <summary>攥住的 toast（Loading 期间来的），等遮罩收掉后冲刷。</summary>
    static string _heldMsg;
    static bool _heldForce;
    /// <summary>【2026-11-13】延迟冲刷协程（等开场铺垫走完再放 toast），域重载清。</summary>
    static Coroutine _flushCo;

    /// <summary>【2026-11-01】域重载关闭时静态字段会跨 Play 残留（同 BattleLoadingOverlay.ResetStatics 口径），启动时清掉，防上一局的攥留 toast 开局冒出来。</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetHeldToast()
    {
        _heldMsg = null;
        _heldForce = false;
        _flushCo = null;
    }

    /// <summary>
    /// Loading 遮罩真正收掉时由 <see cref="BattleLoadingOverlay.Hide"/> 调：把攥住的 toast 放出来，
    /// 【2026-11-13】并冲刷 Loading 期间攒下的排队 toast（任务名 + 奖励汇总）。
    /// 【2026-11-13 主人拍板「一进战斗不要直接出现 toast，要前面有铺垫」】
    /// 「放出来」不再立即执行：等开场铺垫走完（主线进战斗的章节卡演完 + 收尾缓冲；
    /// 其它场景给 1.2s 基础缓冲，先让玩家看到新画面）再放。
    /// 若此刻又有新的一场 Loading 开着（连续切场景），沿原语义本次不放。
    /// </summary>
    /// <summary>【2026-11-06】进程级静态队列跨 Play 残留，与 _heldMsg 同口径：启动时清掉。</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetQueuedToast()
    {
        _queued.Clear();
    }

    public static void FlushHeldToast()
    {
        var msg = _heldMsg;
        var force = _heldForce;
        bool hasHeld = !string.IsNullOrEmpty(msg);
        _heldMsg = null;
        _heldForce = false;
        if (BattleLoadingOverlay.IsShowing) return;   // 连续切场景：沿原语义本次不放
        var inst = Ensure();
        // 新冲刷顶掉旧冲刷（旧协程还没放的 held 沿原「本次不放」语义丢弃；队列是静态的，不丢）
        if (_flushCo != null) inst.StopCoroutine(_flushCo);
        _flushCo = inst.StartCoroutine(CoFlushAfterIntro(msg, force, hasHeld));
    }

    /// <summary>
    /// 【2026-11-14】进关氛围横幅（BattleAmbienceBanner）淡出销毁时调：
    /// 放出横幅期间被攥住的 toast，并接播横幅期间入队的汇总 toast。
    /// 直接 Show，不走 CoFlushAfterIntro 的章节卡等待（横幅本身就是铺垫的最后一环）。
    /// </summary>
    public static void OnTextBannerFinished()
    {
        if (_heldMsg != null)
        {
            var msg = _heldMsg;
            var force = _heldForce;
            _heldMsg = null;
            _heldForce = false;
            Show(msg, force);
        }
        if (_queued.Count > 0 && (_instance == null || _instance._co == null))
            PlayNextQueued();
    }

    /// <summary>
    /// 延迟冲刷：① 1.2s 基础缓冲（Loading 刚收的画面先稳一稳，回城 / 无章节卡的关都吃这段）；
    /// ② 主线进战斗的章节卡（ChapterSplashOverlay，Loading 关掉后才开演）是「铺垫」本体，
    ///    等它演完（可点击跳过，15s 超时兜底防卡死）——toast 不得抢在它前面；
    /// ③ 章节卡淡出后再缓 0.8s。等待期间又开新 Loading 则放弃（原「本次不放」语义）。
    /// </summary>
    static IEnumerator CoFlushAfterIntro(string msg, bool force, bool hasHeld)
    {
        float t = 0f;
        while (t < 1.2f)
        {
            if (BattleLoadingOverlay.IsShowing) yield break;
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        float g = 0f;
        while (ChapterSplashOverlay.BattleSplashPending && g < 15f)
        {
            if (BattleLoadingOverlay.IsShowing) yield break;
            g += Time.unscaledDeltaTime;
            yield return null;
        }
        var splash = ChapterSplashOverlay.Current;
        g = 0f;
        while (splash != null && !splash.IsFinished && g < 15f)
        {
            if (BattleLoadingOverlay.IsShowing) yield break;
            g += Time.unscaledDeltaTime;
            yield return null;
        }
        t = 0f;
        while (t < 0.8f)
        {
            if (BattleLoadingOverlay.IsShowing) yield break;
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        if (hasHeld) Show(msg, force);
        // Loading 期间只入队的汇总 toast 在这里起播；若此刻有普通 toast 正在播，
        // 队列留给它 CoPlay 收尾时接播（后顶前语义不变），信息不丢。
        if (_queued.Count > 0 && (_instance == null || _instance._co == null))
            PlayNextQueued();
    }

    /// <summary>
    /// 【2026-10-31 主人拍板】看板娘人设＝前台小姐（口吻傲娇）。
    /// 【2026-11-02 主人拍板·分类】只在 <see cref="ToastTone.Persona"/> 的文案上生效 ——
    /// 系统 / 奖励 / 错误类提示一律走 Plain，原文照发，不再自动接尾巴。
    /// 文案里已带口吻字（啦/～/哦/嘛/哼/呢/呀）的视为已按人设写好，不再叠尾巴防重复。
    /// 战斗飞字（<see cref="ShowFlythrough"/>）不走本包装。
    /// </summary>
    static string Persona(string msg)
    {
        const string marks = "啦～哦嘛哼呢呀";
        for (int i = 0; i < marks.Length; i++)
            if (msg.IndexOf(marks[i]) >= 0) return msg;
        string[] tails =
        {
            "哼、才不是特意提醒你呢！",
            "记住了哦？",
            "别让人家说第二遍！",
            "……才、才不是关心你呢！",
            "有我在就放心吧～",
            "别大意哦～",
        };
        // Persona 文案若没以标点收尾（如「暂未开放」），直接怼尾巴会连成一串，补个停顿符
        if (msg.Length > 0 && "。！？～…".IndexOf(msg[msg.Length - 1]) < 0) msg += "。";
        return msg + tails[Random.Range(0, tails.Length)];
    }

    /// <summary>从左淡入到中央 → 慢右移 1.5s → 快速右出（精英击破等战斗播报）。</summary>
    public static void ShowFlythrough(string msg)
    {
        if (string.IsNullOrEmpty(msg)) return;
        if (AnyBubbleShowing) return;
        Ensure().PlayFlythrough(msg);
    }

    static int _bubbleHolders;

    /// <summary>非 Talker 类气泡（如酒馆图标气泡）显示期间登记，屏蔽屏幕浮字。</summary>
    public static void PushBubble() => _bubbleHolders++;

    public static void PopBubble() => _bubbleHolders = Mathf.Max(0, _bubbleHolders - 1);

    /// <summary>任意对话框 / 气泡正在显示时，不叠屏幕提示字。</summary>
    public static bool AnyBubbleShowing
    {
        get
        {
            if (_bubbleHolders > 0) return true;
            if (DialogueUI.Instance != null && DialogueUI.Instance.IsVisible) return true;
            if (BattleHeadTalkUI.Instance != null && BattleHeadTalkUI.Instance.IsShowing) return true;
            if (SpeechBubbleTalker.AnyBubbleShowing()) return true;
            return false;
        }
    }

    static GlobalToastUI Ensure()
    {
        if (_instance != null) return _instance;
        var go = new GameObject("GlobalToastUI");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<GlobalToastUI>();
        _instance.Build();
        return _instance;
    }

    void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
    }

    void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        _canvas = canvas;
        // 【2026-11-07 真机黑屏根因修复】不新建任何相机。
        // 原先那台独立 ToastCamera（depth=110 / cullingMask=UI / clearFlags=Nothing）
        // 在跨 Activity 返回后会把整屏抹成纯黑只剩粒子，切后台、改分辨率、进主城都不自愈，
        // 编辑器与模拟器不复现。删掉它、toast 走统一出口绑通用 UI 相机即可消除。
        // 当前 toast 绑的是会震的主相机，打击震屏时会跟着抖。
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.Toast);
        gameObject.AddComponent<GraphicRaycaster>().enabled = false;

        _root = new GameObject("Root", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
        _root.transform.SetParent(transform, false);
        _rootRt = _root.GetComponent<RectTransform>();
        _rootRt.anchorMin = new Vector2(0.5f, 0.55f);
        _rootRt.anchorMax = new Vector2(0.5f, 0.55f);
        _rootRt.pivot = new Vector2(0.5f, 0.5f);
        _rootRt.sizeDelta = new Vector2(560f, 72f);
        _basePos = new Vector2(0f, 20f);
        _toastBasePos = _basePos + new Vector2(0f, ToastLiftPx);
        _rootRt.anchoredPosition = _basePos;
        var plate = _root.GetComponent<Image>();
        _defaultPlateType = plate.type;
        plate.color = new Color(0.08f, 0.07f, 0.1f, 0.6f);
        plate.raycastTarget = false;
        // 【2026-12-14】奖励底板 sprite 走路径加载；缺失时保持 null，回落到原黑底，不影响其它提示。
        if (_rewardPlateSprite == null)
            _rewardPlateSprite = Resources.Load<Sprite>(RewardPlatePath);
        _cg = _root.GetComponent<CanvasGroup>();
        _cg.blocksRaycasts = false;
        _cg.interactable = false;

        var textGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
        textGo.transform.SetParent(_root.transform, false);
        var trt = textGo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(16f, 8f);
        trt.offsetMax = new Vector2(-16f, -8f);
        _label = textGo.GetComponent<Text>();
        _label.font = GameFonts.GetChinese();
        if (_label.font == null)
            _label.font = GameFonts.GetDefault();
        _label.fontSize = 28;
        _label.alignment = TextAnchor.MiddleCenter;
        _label.color = new Color(1f, 0.94f, 0.72f, 1f);
        _label.horizontalOverflow = HorizontalWrapMode.Wrap;
        _label.verticalOverflow = VerticalWrapMode.Overflow;
        _label.raycastTarget = false;

        _root.SetActive(false);
    }

    void Play(string msg)
    {
        if (_label == null || _root == null) Build();
        var canvas = GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.Toast);
        if (_co != null) StopCoroutine(_co);
        _co = StartCoroutine(CoPlay(msg));
    }

    void PlayFlythrough(string msg)
    {
        if (_label == null || _root == null) Build();
        var canvas = GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.Toast);
        if (_co != null) StopCoroutine(_co);
        _co = StartCoroutine(CoFlythrough(msg));
    }

    IEnumerator CoPlay(string msg)
    {
        _label.text = msg;
        // 【2026-11-13 主人拍板】任务名 / 奖励两行都要居中：每次起播把对齐锁回 MiddleCenter
        //（UGUI Text 多行时每行各自按自身宽度居中），字号仍是 Build 里的 28，一个字没改。
        _label.alignment = TextAnchor.MiddleCenter;
        // 【2026-10-18 修「登录欢迎语换行别扭」】底板原固定 72 高，两行文案会上下溢出底板。
        // 宽度不变，按文字实际高度自动加高底板；单行提示 preferredHeight+16 不足 72，维持原样。
        if (_rootRt != null)
        {
            var sd = _rootRt.sizeDelta;
            // 钳到 400 封顶：防首帧画布矩形未就绪时 preferredHeight 算出天量值
            sd.y = Mathf.Clamp(_label.preferredHeight + 16f, 72f, 400f);
            _rootRt.sizeDelta = sd;
        }
        var plate = _root.GetComponent<Image>();
        if (plate != null)
        {
            // 【2026-12-14 主人拍板】仅奖励类换像素描边底板；其它提示原黑底不变。
            // 文字 / 字号 / 颜色 / 位置一概不动，只换底板 Image 的 sprite 与染色。
            if (_rewardPlateSprite != null && IsRewardMessage(msg))
            {
                plate.sprite = _rewardPlateSprite;
                plate.type = Image.Type.Sliced;   // 九宫格：两行文案加高时描边不拉伸变形
                plate.color = Color.white;         // 白染＝透出原图色（描边/底色按图），不改文字
            }
            else
            {
                plate.sprite = null;               // 非奖励：还原原黑底，一个字不改
                plate.type = _defaultPlateType;
                plate.color = new Color(0.08f, 0.07f, 0.1f, 0.6f);
            }
        }
        _root.SetActive(true);
        _root.transform.SetAsLastSibling();
        if (_rootRt != null) _rootRt.anchoredPosition = _toastBasePos;

        _cg.alpha = 0f;
        float t = 0f;
        const float fadeIn = 0.15f;
        while (t < fadeIn)
        {
            t += Time.unscaledDeltaTime;
            _cg.alpha = Mathf.Clamp01(t / fadeIn);
            yield return null;
        }
        _cg.alpha = 1f;

        // 【2026-10-08 主人拍板】战斗内提示字（「获得 XXX」/「抽中 XXX」…）一闪而过看不清
        // → **停留时长 ×2**（1s → 2s）。淡入 / 淡出是过场动画，保持原速，只把「看得见的时间」翻倍。
        yield return new WaitForSecondsRealtime(2f);

        // 往上飘并淡出
        t = 0f;
        const float fadeOut = 0.45f;
        const float rise = 80f;
        while (t < fadeOut)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / fadeOut);
            float ease = 1f - (1f - u) * (1f - u);
            _cg.alpha = 1f - u;
            if (_rootRt != null)
                _rootRt.anchoredPosition = _toastBasePos + new Vector2(0f, rise * ease);
            yield return null;
        }

        _cg.alpha = 0f;
        if (_rootRt != null) _rootRt.anchoredPosition = _toastBasePos;
        _root.SetActive(false);
        _co = null;
        PlayNextQueued();   // 【2026-11-06】coroutine 收尾：队列非空就接播下一条（上飘淡出后从原位淡入）
    }

    IEnumerator CoFlythrough(string msg)
    {
        _label.text = msg;
        var plate = _root.GetComponent<Image>();
        const int normalFontSize = 28;
        var normalTextColor = new Color(1f, 0.94f, 0.72f, 1f);
        var normalPlateColor = new Color(0.08f, 0.07f, 0.1f, 0.6f);

        _label.fontSize = 34;
        _label.color = new Color(1f, 0.88f, 0.38f, 1f);
        if (plate != null)
        {
            // 【2026-12-14】飞字沿用原黑底、不走奖励底板：与 CoPlay 共用 plate，先清掉可能的奖励 sprite。
            plate.sprite = null;
            plate.type = _defaultPlateType;
            plate.color = new Color(0.06f, 0.05f, 0.08f, 0.42f);
        }

        _root.SetActive(true);
        _root.transform.SetAsLastSibling();

        const float inDur = 0.22f;
        // 【2026-10-08 主人拍板】飞字停留 ×2（1.5s → 3s）：「连杀 x5」「精英击破！」这类战斗播报。
        // 左右飞入 / 飞出的过场动画保持原速，只把中间「看得见的时间」翻倍。
        const float driftDur = 3f;
        const float outDur = 0.22f;
        const float startX = -520f;
        const float centerX = 0f;
        const float driftEndX = 180f;
        const float exitX = 620f;

        // 1) 左侧快速淡入到中央
        float t = 0f;
        while (t < inDur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / inDur);
            float ease = 1f - (1f - u) * (1f - u);
            if (_rootRt != null)
                _rootRt.anchoredPosition = _basePos + new Vector2(Mathf.Lerp(startX, centerX, ease), 0f);
            _cg.alpha = ease;
            yield return null;
        }
        if (_rootRt != null)
            _rootRt.anchoredPosition = _basePos + new Vector2(centerX, 0f);
        _cg.alpha = 1f;

        // 2) 中央慢向右漂
        t = 0f;
        while (t < driftDur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / driftDur);
            if (_rootRt != null)
                _rootRt.anchoredPosition = _basePos + new Vector2(Mathf.Lerp(centerX, driftEndX, u), 0f);
            yield return null;
        }

        // 3) 快速向右淡出
        t = 0f;
        float outStartX = driftEndX;
        while (t < outDur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / outDur);
            float ease = u * u;
            if (_rootRt != null)
                _rootRt.anchoredPosition = _basePos + new Vector2(Mathf.Lerp(outStartX, exitX, ease), 0f);
            _cg.alpha = 1f - u;
            yield return null;
        }

        _cg.alpha = 0f;
        if (_rootRt != null) _rootRt.anchoredPosition = _basePos;
        _label.fontSize = normalFontSize;
        _label.color = normalTextColor;
        if (plate != null) plate.color = normalPlateColor;
        _root.SetActive(false);
        _co = null;
        PlayNextQueued();   // 【2026-11-06】coroutine 收尾：队列非空就接播下一条（上飘淡出后从原位淡入）
    }
}
