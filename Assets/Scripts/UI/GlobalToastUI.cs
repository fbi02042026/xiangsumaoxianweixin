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
/// 全局提示 Toast（DontDestroyOnLoad）：金色九宫格提示框底板 + 一条或多条文案。
/// 登录未勾协议、存档提示、商人关等屏幕浮字一律走这里 / UIManager.ShowToast。
/// <para>【2026-12-15 主人拍板】底图统一换成 <c>UI/Art/Common/提示框</c>（已做九宫格），
/// 奖励/普通不再分底板；同一底图内可叠多条文案一起展示（见 <see cref="_lines"/>）。</para>
/// </summary>
public class GlobalToastUI : MonoBehaviour
{
    static GlobalToastUI _instance;
    Text _label;
    CanvasGroup _cg;
    GameObject _root;
    RectTransform _rootRt;
    Vector2 _basePos;
    // 普通 toast（含任务奖励汇总队列）相对 _basePos 的偏移（设计像素）。
    // 【2026-11-09】原 +30（上移）；【2026-12-15 主人「位置再偏下点」】改 -10（下移），
    // 净下移 40px。战斗飞字 ShowFlythrough 仍走 _basePos 原位，两者互不影响。
    const float ToastLiftPx = -10f;
    /// <summary>【2026-12-15】入场从中间向两边展开：横向 scale 起点 / 时长（配淡入）。</summary>
    const float ToastOpenScaleX = 0.12f;
    const float ToastOpenSec = 0.22f;
    Vector2 _toastBasePos;
    Coroutine _co;
    Canvas _canvas;

    // 【2026-12-15 主人拍板】所有普通 / 奖励 toast 统一用「提示框」九宫格图片当底图。
    // sprite 走路径加载（项目铁律：56 字符 guid 一律路径加载，代码不依赖 prefab 的 sprite guid 引用）。
    const string PlatePath = "UI/Art/Common/提示框";
    const string FlythroughPlatePath = "UI/Art/Common/战斗通知横幅";
    Sprite _plateSprite;
    Sprite _flythroughSprite;
    Image.Type _defaultPlateType = Image.Type.Simple;

    /// <summary>
    /// 【2026-12-15 主人「如果有多条toast 放到一个底图下 一起展示」】当前这块底图里的文案行。
    /// 同一批 / 短时间内连续到达的消息全部进这里，共用一个底板、一次淡入淡出，
    /// 不再「后顶前」、也不再逐条排队上飘。上限 <see cref="MAX_LINES"/> 防刷屏。
    /// </summary>
    readonly List<string> _lines = new List<string>();
    const int MAX_LINES = 5;

    // 【2026-12-29 主人拍板】多条 toast 依次往上叠：每条独立底板，后一条比前一条高一个单位
    // （底板高 88 + 8 间距 = 96），按固定间隔逐条展开出现，全部出完后一起停留、上飘淡出。
    const float ToastStackStep = 96f;
    const float ToastStackInterval = 0.12f;
    readonly List<GameObject> _stackRows = new List<GameObject>();
    Coroutine _stackCo;

    public static bool IsShowing =>
        _instance != null
        && ((_instance._root != null && _instance._root.activeSelf) || _instance._stackRows.Count > 0);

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
        if (_instance._rootRt != null)
        {
            _instance._rootRt.anchoredPosition = _instance._toastBasePos;
            _instance._rootRt.localScale = Vector3.one;   // 展开动画中途被 Hide 时复位，防下次残留窄底图
        }
        // 底图里的多行一起作废：下次 Show 从干净的一组开始，不残留上一批文案
        _instance._lines.Clear();
        _instance.CancelStack();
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
            Hold(msg, force);   // 【12-15】多条一起攥着，收起后并入同一底图（原先只留最后一条）
            return;
        }
        // 【2026-12-28 修「进镇预热 Loading 上弹宠物引导 toast」】进镇预热 Loading 是
        // TownHubController 自持的 LoadingUI 实例，不抢 BattleLoadingOverlay 单例，故上面那道闸门挡不住；
        // 预热未收起时同样攥住，CoWarmupPages 收起后由 FlushHeldToast 放出（只延迟不吞）。
        if (!TownHubController.WarmupDone)
        {
            Hold(msg, force);
            return;
        }
        // 【2026-11-14 主人报「这个字怎么在这出来了」】进关氛围横幅（BattleAmbienceBanner）
        // 展示期间 toast 攥住，横幅淡出销毁时经 OnTextBannerFinished 放出 ——
        // toast 底板(anchor 0.55)与横幅文字(正中略偏上)同位，同时显示会两组字叠在一起。
        // 与主人 2026-11-13 拍板「一进战斗不要直接出现 toast，要前面有铺垫」同口径；
        // force（物品变动）也攥住，只延迟不吞，横幅收掉后照常看到。
        if (BattleAmbienceBanner.IsTextBannerShowing)
        {
            Hold(msg, force);
            return;
        }
        Ensure().Play(msg);
    }

    /// <summary>
    /// 【2026-12-29 主人拍板】多条 toast 依次往上叠：一条一条出现，后一条比前一条高一个单位
    /// （底板高 88 + 8 间距），全部出完后一起停留、上飘淡出。单条退回普通 <see cref="Show(string, bool)"/>。
    /// 用于冒险日志领取奖励这类「多个奖励分条展示」的场景。
    /// </summary>
    public static void ShowStacked(string[] msgs, bool force = true)
    {
        if (msgs == null) return;
        var list = new List<string>();
        for (int i = 0; i < msgs.Length; i++)
            if (!string.IsNullOrEmpty(msgs[i])) list.Add(msgs[i]);
        if (list.Count == 0) return;
        if (!force && AnyBubbleShowing) return;
        if (BattleLoadingOverlay.IsShowing || !TownHubController.WarmupDone || BattleAmbienceBanner.IsTextBannerShowing)
        {
            // 时机不对先攥住，等遮罩/横幅收掉后由既有冲刷链放出（不吞）
            for (int i = 0; i < list.Count; i++) Hold(list[i], force);
            return;
        }
        // 【2026-12-30】单条也强制重播展开动效：连续点任务条领多条完成任务时，
        // 上一条 toast 可能还在停留期，不能直接就是展开好的（否则玩家以为没领到）。
        if (list.Count == 1) { Ensure().Play(list[0], replayOpen: true); return; }
        Ensure().PlayStack(list);
    }

    // ============ 【2026-11-06 建 / 2026-12-15 改】任务奖励汇总 toast 攒批一起展示 ============
    // 原为「排队逐条播：一条上飘淡出后下一条从原位淡入」；【12-15 主人拍板】改为多条进同一底图一起展示。
    // 队列现在只承担<b>时机控制</b>：Loading / 进关横幅期间只入队，收掉后一次性并入当前底图，
    // 不再一条一条播。普通 Show 在展示期间连续到达时也直接追加进同一底图。
    static readonly Queue<string> _queued = new Queue<string>();
    const int QUEUE_MAX = 8;   // 防刷屏：等待队列封顶

    /// <summary>
    /// 汇总 toast 入队 / 直接并入底图（任务奖励明细专用）。Plain 原文照发、
    /// 不套 Persona 尾巴、不被 AnyBubbleShowing 压制，重绑相机也不丢。
    /// 【2026-11-13】Loading 遮罩显示期间只入队、不起播，遮罩收掉后由 FlushHeldToast 冲刷；
    /// 【2026-11-14】进关氛围横幅期间同理，横幅销毁时由 OnTextBannerFinished 冲刷。
    /// </summary>
    public static void ShowQueued(string msg)
    {
        if (string.IsNullOrEmpty(msg)) return;
        if (BattleLoadingOverlay.IsShowing || BattleAmbienceBanner.IsTextBannerShowing)
        {
            if (_queued.Count >= QUEUE_MAX) return;   // 队列满：丢弃后来的
            _queued.Enqueue(msg);
            return;
        }
        Ensure().Play(msg);   // 单条替换展示（不在当前 toast 上追加行）
    }

    /// <summary>把攒下的队列接播为新的一批（共用一次淡入淡出）；时机不对或当前已有 toast 展示则原样留着。
    /// ShowQueued 之外的冲刷点、CoPlay/CoFlythrough 收尾共用。</summary>
    static void PlayNextQueued()
    {
        if (BattleLoadingOverlay.IsShowing) return;   // 队列原样留着，遮罩收掉后再播
        // 【2026-11-14】进关氛围横幅展示期间不起播，队列留着（横幅销毁时 OnTextBannerFinished 接播）
        if (BattleAmbienceBanner.IsTextBannerShowing) return;
        if (_queued.Count == 0) return;
        var inst = Ensure();
        // 【2026-12-16 主人拍板「toast 尽量一次出现，不要出现一次后还往上加一条字」】
        // 已有 toast 正在展示：不往当前底图追加行，留到它收尾（CoPlay/CoFlythrough）再接播
        if (inst._co != null && inst._root != null && inst._root.activeSelf) return;
        var msgs = _queued.ToArray();
        _queued.Clear();
        inst.PlayBatch(msgs);   // 整批一次出现（替换旧内容，不叠到已展示的底图上）
    }

    /// <summary>攥住的 toast（Loading / 横幅期间来的），等遮罩收掉后冲刷。
    /// 【2026-12-15】由单条改为攒批：期间来的多条一起并入同一底图。</summary>
    static readonly List<string> _heldMsgs = new List<string>();
    static bool _heldForce;

    static void Hold(string msg, bool force)
    {
        if (_heldMsgs.Count >= MAX_LINES) _heldMsgs.RemoveAt(0);
        _heldMsgs.Add(msg);
        _heldForce |= force;   // 任一条 force 就整批放行
    }

    // ===== 【2026-12-27 主人要求】获得奖励弹窗（RewardPopupUI）开着时不叠 toast =====
    // 例：挂机领奖 → 经验升级 → 「升级了！右侧有新的天赋可以解锁」原本会压在奖励窗上；
    // 改为先攥住，等奖励窗关掉（RewardPopupUI.Hide）再弹。
    static readonly List<string> _afterPopupMsgs = new List<string>();

    /// <summary>在获得奖励弹窗关闭后再弹的 toast：弹窗已开 → 直接攥住；
    /// 弹窗本帧稍后才打开（如领取经验时先结算升级、再 Show 弹窗）→ 等一帧再判。</summary>
    public static void ShowAfterRewardPopup(string msg)
    {
        if (string.IsNullOrEmpty(msg)) return;
        if (RewardPopupUI.IsShowing) { HoldAfterPopup(msg); return; }
        Ensure().StartCoroutine(CoShowAfterRewardPopup(msg));
    }

    static void HoldAfterPopup(string msg)
    {
        if (_afterPopupMsgs.Count >= MAX_LINES) _afterPopupMsgs.RemoveAt(0);
        _afterPopupMsgs.Add(msg);
    }

    static IEnumerator CoShowAfterRewardPopup(string msg)
    {
        yield return null;   // 等本帧末尾（领奖结算 → RewardPopupUI.Show）落定
        if (RewardPopupUI.IsShowing) { HoldAfterPopup(msg); yield break; }
        if (_afterPopupMsgs.Count > 0)
        {
            HoldAfterPopup(msg);
            FlushAfterRewardPopup();
            yield break;
        }
        Show(msg);
    }

    /// <summary>奖励弹窗关闭（RewardPopupUI.Hide）后冲刷攥住的 toast；若已连着开了下一个弹窗则继续攥着。</summary>
    public static void FlushAfterRewardPopup()
    {
        if (_afterPopupMsgs.Count == 0) return;
        if (RewardPopupUI.IsShowing) return;
        var msgs = _afterPopupMsgs.ToArray();
        _afterPopupMsgs.Clear();
        Ensure().PlayBatch(msgs);
    }

    /// <summary>【2026-11-13】延迟冲刷协程（等开场铺垫走完再放 toast），域重载清。</summary>
    static Coroutine _flushCo;

    /// <summary>【2026-11-01】域重载关闭时静态字段会跨 Play 残留（同 BattleLoadingOverlay.ResetStatics 口径），启动时清掉，防上一局的攥留 toast 开局冒出来。</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetHeldToast()
    {
        _heldMsgs.Clear();
        _heldForce = false;
        _afterPopupMsgs.Clear();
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
    /// <summary>【2026-11-06】进程级静态队列跨 Play 残留，与 _heldMsgs 同口径：启动时清掉。</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetQueuedToast()
    {
        _queued.Clear();
    }

    public static void FlushHeldToast()
    {
        var msgs = _heldMsgs.ToArray();
        var force = _heldForce;
        bool hasHeld = msgs.Length > 0;
        _heldMsgs.Clear();
        _heldForce = false;
        if (BattleLoadingOverlay.IsShowing) return;   // 连续切场景：沿原语义本次不放
        var inst = Ensure();
        // 新冲刷顶掉旧冲刷（旧协程还没放的 held 沿原「本次不放」语义丢弃；队列是静态的，不丢）
        if (_flushCo != null) inst.StopCoroutine(_flushCo);
        _flushCo = inst.StartCoroutine(CoFlushAfterIntro(msgs, force, hasHeld));
    }

    /// <summary>
    /// 【2026-11-14】进关氛围横幅（BattleAmbienceBanner）淡出销毁时调：
    /// 放出横幅期间被攥住的 toast，并接播横幅期间入队的汇总 toast。
    /// 直接 Show，不走 CoFlushAfterIntro 的章节卡等待（横幅本身就是铺垫的最后一环）。
    /// </summary>
    public static void OnTextBannerFinished()
    {
        if (_heldMsgs.Count > 0)
        {
            var msgs = _heldMsgs.ToArray();
            var force = _heldForce;
            _heldMsgs.Clear();
            _heldForce = false;
            Ensure().PlayBatch(msgs, force);   // 攥住的多条一次性并入同一底图
        }
        // 【2026-12-15】队列里的汇总 toast 也并入同一块底图；队列空则直接返回。
        PlayNextQueued();
    }

    /// <summary>
    /// 延迟冲刷：① 1.2s 基础缓冲（Loading 刚收的画面先稳一稳，回城 / 无章节卡的关都吃这段）；
    /// ② 主线进战斗的章节卡（ChapterSplashOverlay，Loading 关掉后才开演）是「铺垫」本体，
    ///    等它演完（可点击跳过，15s 超时兜底防卡死）——toast 不得抢在它前面；
    /// ③ 章节卡淡出后再缓 0.8s。等待期间又开新 Loading 则放弃（原「本次不放」语义）。
    /// </summary>
    static IEnumerator CoFlushAfterIntro(string[] msgs, bool force, bool hasHeld)
    {
        float t = 0f;
        while (t < 1.2f)
        {
            if (BattleLoadingOverlay.IsShowing) yield break;
            // 预热 Loading 还没收时先不计缓冲，防止 BattleLoadingOverlay.Hide 抢跑放出
            if (!TownHubController.WarmupDone) { yield return null; continue; }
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
        if (hasHeld) Ensure().PlayBatch(msgs, force);   // 攥住的多条一次性并入同一底图
        // 【2026-12-15】Loading 期间攒下的汇总 toast 也并入同一块底图（多条一起显示），
        // 不再「等当前播完再逐条接播」；队列空时 PlayNextQueued 直接返回。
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

    /// <summary>从左淡入到中央 → 慢右移 1.5s → 快速右出（精英击破等战斗播报）。
    /// tier（2026-12-29 按怪物层级分档）：0/1/2 = 现状样式；3 首领 = 字号放大 + 更亮橙金。</summary>
    public static void ShowFlythrough(string msg, int tier = 2)
    {
        if (string.IsNullOrEmpty(msg)) return;
        if (AnyBubbleShowing) return;
        Ensure().PlayFlythrough(msg, tier);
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
        // 【2026-12-15 主人「toast 的底图有点小」】560×72 → 640×88（宽 +14%、高 +22%）。
        // 奖励底板是 Sliced 九宫格，放大不拉伸描边；字号/颜色/位置一概不动。
        _rootRt.sizeDelta = new Vector2(640f, 88f);
        _basePos = new Vector2(0f, 20f);
        _toastBasePos = _basePos + new Vector2(0f, ToastLiftPx);
        _rootRt.anchoredPosition = _basePos;
        var plate = _root.GetComponent<Image>();
        _defaultPlateType = plate.type;
        plate.raycastTarget = false;
        // 【2026-12-15】统一「提示框」九宫格底图；路径加载，缺失时回落原黑底不影响功能。
        if (_plateSprite == null)
            _plateSprite = Resources.Load<Sprite>(PlatePath);
        plate.sprite = _plateSprite;
        plate.type = _plateSprite != null ? Image.Type.Sliced : _defaultPlateType;
        plate.color = _plateSprite != null ? Color.white : new Color(0.08f, 0.07f, 0.1f, 0.6f);
        _cg = _root.GetComponent<CanvasGroup>();
        _cg.blocksRaycasts = false;
        _cg.interactable = false;

        var textGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
        textGo.transform.SetParent(_root.transform, false);
        var trt = textGo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        // 底板放大后文字内边距同比加大，视觉上仍留同样的"呼吸空间"
        trt.offsetMin = new Vector2(20f, 12f);
        trt.offsetMax = new Vector2(-20f, -12f);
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

    /// <summary>【2026-12-16 主人拍板「toast 尽量一次出现」】单条新消息替换当前底图文案并重播一次，
    /// 不在已展示的 toast 上追加行。</summary>
    void Play(string msg, bool replayOpen = false)
    {
        if (_label == null || _root == null) Build();
        CancelStack();
        _lines.Clear();
        AppendLine(msg);
        RestartPlay(replayOpen);
    }

    /// <summary>把攒住的一批消息作为一次新 toast 展示（只起一次协程，不追加到旧内容上）。
    /// <paramref name="force"/> 沿用 Show 语义：非 force 且此刻有对话 / 气泡则整批跳过。</summary>
    void PlayBatch(string[] msgs, bool force = true)
    {
        if (msgs == null || msgs.Length == 0) return;
        if (!force && AnyBubbleShowing) return;
        if (_label == null || _root == null) Build();
        CancelStack();
        _lines.Clear();
        for (int i = 0; i < msgs.Length; i++) AppendLine(msgs[i]);
        RestartPlay();
    }

    // ============ 【2026-12-29】多条 toast 依次往上叠（冒险日志多奖励分条展示） ============

    Vector2 StackPos(int index) => _toastBasePos + new Vector2(0f, ToastStackStep * index);

    /// <summary>起播多条堆叠：每条独立底板，第 i 条位于基准位上方 i 个单位；逐条展开出现。</summary>
    void PlayStack(List<string> msgs)
    {
        if (_label == null || _root == null) Build();
        // 顶掉普通单条 toast，避免两套底板叠在一起
        if (_co != null) { StopCoroutine(_co); _co = null; }
        if (_root != null) _root.SetActive(false);
        _lines.Clear();
        CancelStack();

        var canvas = GetComponent<Canvas>();
        if (canvas != null) UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.Toast);

        for (int i = 0; i < msgs.Count; i++)
            _stackRows.Add(CreateStackRow(msgs[i], i));
        _stackCo = StartCoroutine(CoPlayStack());
    }

    GameObject CreateStackRow(string msg, int index)
    {
        var row = new GameObject("ToastStackRow" + index, typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
        row.transform.SetParent(transform, false);
        var rt = row.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.55f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(640f, 88f);
        rt.anchoredPosition = StackPos(index);

        var plate = row.GetComponent<Image>();
        plate.sprite = _plateSprite;
        plate.type = _plateSprite != null ? Image.Type.Sliced : _defaultPlateType;
        plate.color = _plateSprite != null ? Color.white : new Color(0.08f, 0.07f, 0.1f, 0.6f);
        plate.raycastTarget = false;

        var cg = row.GetComponent<CanvasGroup>();
        cg.alpha = 0f;
        cg.blocksRaycasts = false;
        cg.interactable = false;

        var textGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
        textGo.transform.SetParent(row.transform, false);
        var trt = textGo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(20f, 12f);
        trt.offsetMax = new Vector2(-20f, -12f);
        var txt = textGo.GetComponent<Text>();
        txt.font = GameFonts.GetChinese();
        if (txt.font == null) txt.font = GameFonts.GetDefault();
        txt.fontSize = 28;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = new Color(1f, 0.94f, 0.72f, 1f);
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.raycastTarget = false;
        txt.text = msg;
        return row;
    }

    IEnumerator CoPlayStack()
    {
        int count = _stackRows.Count;
        // 第 i 条延迟 i*ToastStackInterval 起播，各自 ToastOpenSec 内完成「中间向两边展开 + 淡入」
        float totalReveal = ToastOpenSec + Mathf.Max(0, count - 1) * ToastStackInterval;
        float t = 0f;
        while (t < totalReveal)
        {
            t += Time.unscaledDeltaTime;
            for (int i = 0; i < count; i++)
            {
                var row = _stackRows[i];
                if (row == null) continue;
                float u = Mathf.Clamp01((t - i * ToastStackInterval) / ToastOpenSec);
                row.GetComponent<CanvasGroup>().alpha = u;
                var rt = (RectTransform)row.transform;
                rt.localScale = new Vector3(Mathf.Lerp(ToastOpenScaleX, 1f, u), 1f, 1f);
                rt.anchoredPosition = StackPos(i);
            }
            yield return null;
        }
        for (int i = 0; i < count; i++)
        {
            var row = _stackRows[i];
            if (row == null) continue;
            row.GetComponent<CanvasGroup>().alpha = 1f;
            var rt = (RectTransform)row.transform;
            rt.localScale = Vector3.one;
            rt.anchoredPosition = StackPos(i);
        }

        // 全部出完后整批停留 2s（与单条同口径）
        yield return new WaitForSecondsRealtime(2f);

        // 整批一起上飘并淡出
        t = 0f;
        const float fadeOut = 0.45f;
        const float rise = 80f;
        while (t < fadeOut)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / fadeOut);
            float ease = 1f - (1f - u) * (1f - u);
            for (int i = 0; i < count; i++)
            {
                var row = _stackRows[i];
                if (row == null) continue;
                row.GetComponent<CanvasGroup>().alpha = 1f - u;
                ((RectTransform)row.transform).anchoredPosition = StackPos(i) + new Vector2(0f, rise * ease);
            }
            yield return null;
        }

        DestroyStackRows();
        _stackCo = null;
        PlayNextQueued();
    }

    void DestroyStackRows()
    {
        for (int i = 0; i < _stackRows.Count; i++)
            if (_stackRows[i] != null) Destroy(_stackRows[i]);
        _stackRows.Clear();
    }

    void CancelStack()
    {
        if (_stackCo != null) { StopCoroutine(_stackCo); _stackCo = null; }
        DestroyStackRows();
    }

    /// <summary>追加一行；超过 <see cref="MAX_LINES"/> 挤掉最早一行，防止刷屏把底板撑到封顶。</summary>
    void AppendLine(string msg)
    {
        if (string.IsNullOrEmpty(msg)) return;
        if (_lines.Count >= MAX_LINES) _lines.RemoveAt(0);
        _lines.Add(msg);
        RefreshLines();
    }

    /// <summary>按当前行集合重排文本与底图高度；顺带把可能被战斗飞字改过的字号/颜色锁回普通 toast。</summary>
    void RefreshLines()
    {
        _label.text = string.Join("\n", _lines);
        _label.alignment = TextAnchor.MiddleCenter;   // 多行各自按自身宽度居中（沿用 11-13 口径）
        _label.fontSize = 28;
        _label.color = new Color(1f, 0.94f, 0.72f, 1f);
        if (_rootRt != null)
        {
            var sd = _rootRt.sizeDelta;
            // 钳到 400 封顶：防首帧画布矩形未就绪时 preferredHeight 算出天量值
            sd.y = Mathf.Clamp(_label.preferredHeight + 20f, 88f, 400f);
            _rootRt.sizeDelta = sd;
        }
    }

    /// <summary>起播 / 追加消息后重启整批协程；不在这里改文案，避免和 AppendLine 两处写文本。</summary>
    void RestartPlay(bool replayOpen = false)
    {
        var canvas = GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.Toast);
        if (_co != null) StopCoroutine(_co);
        _co = StartCoroutine(CoPlay(replayOpen));
    }

    void PlayFlythrough(string msg, int tier = 2)
    {
        if (_label == null || _root == null) Build();
        CancelStack();
        var canvas = GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.Toast);
        if (_co != null) StopCoroutine(_co);
        _co = StartCoroutine(CoFlythrough(msg, tier));
    }

    /// <summary>
    /// 【2026-12-15】整批展示：文案由 <see cref="_lines"/> 提供（AppendLine 已排好版），
    /// 一块底图、一次淡入淡出。新消息在停留期到达时只重置计时、不重新淡入，避免整块闪烁。
    /// </summary>
    IEnumerator CoPlay(bool replayOpen = false)
    {
        // 已在稳定展示（含停留期）→ 追加消息不重播淡入；淡出中 / 未显示 → 正常淡入。
        // 【2026-12-30】领取奖励单条 toast（ShowStacked）传 replayOpen=true：上一条还在停留期也重播展开动效。
        bool wasVisible = !replayOpen && _root.activeSelf && _cg != null && _cg.alpha > 0.5f;

        var plate = _root.GetComponent<Image>();
        if (plate != null)
        {
            plate.sprite = _plateSprite;
            plate.type = _plateSprite != null ? Image.Type.Sliced : _defaultPlateType;
            plate.color = _plateSprite != null ? Color.white : new Color(0.08f, 0.07f, 0.1f, 0.6f);
        }
        _root.SetActive(true);
        _root.transform.SetAsLastSibling();
        if (_rootRt != null) _rootRt.anchoredPosition = _toastBasePos;

        float t = 0f;
        if (!wasVisible)
        {
            // 【2026-12-15 主人「弹出时从中间向两边展开」】pivot 居中，横向 scale 从 0.12 拉到 1；
            // 淡入与展开同步。追加消息（wasVisible）不重播，避免整块抖一下。
            _cg.alpha = 0f;
            if (_rootRt != null) _rootRt.localScale = new Vector3(ToastOpenScaleX, 1f, 1f);
            while (t < ToastOpenSec)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / ToastOpenSec);
                _cg.alpha = u;
                if (_rootRt != null) _rootRt.localScale = new Vector3(Mathf.Lerp(ToastOpenScaleX, 1f, u), 1f, 1f);
                yield return null;
            }
        }
        _cg.alpha = 1f;
        if (_rootRt != null) _rootRt.localScale = Vector3.one;   // 复位，防下次复用残留缩放

        // 【2026-10-08 主人拍板】战斗内提示字一闪而过看不清 → 停留时长 ×2（1s → 2s）。
        // 【2026-12-15】多条共用同一块底图，停留计时从最后一条到达时重算，到时整批一起淡出。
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
        _lines.Clear();
        _co = null;
        PlayNextQueued();   // 收尾时队列非空 → 整批一次性并入新底图（12-15 起不再逐条播）
    }

    IEnumerator CoFlythrough(string msg, int tier = 2)
    {
        _label.text = msg;
        var plate = _root.GetComponent<Image>();
        const int normalFontSize = 28;
        var normalTextColor = new Color(1f, 0.94f, 0.72f, 1f);
        var normalPlateColor = new Color(0.08f, 0.07f, 0.1f, 0.6f);

        // 【2026-12-29】层级分档：仅首领(tier3)加大加亮；其余与旧样式一致
        bool bossStyle = tier >= 3;
        _label.fontSize = bossStyle ? 42 : 34;
        _label.color = bossStyle ? new Color(1f, 0.74f, 0.20f, 1f) : new Color(1f, 0.88f, 0.38f, 1f);
        if (plate != null)
        {
            // 【2026-12-31 主人拍板】战斗飞字底图统一换成「战斗通知横幅」九宫格图（精英击破 / Boss 等）。
            // 图缺失时回落原半透明黑底，不影响飞字功能。
            if (_flythroughSprite == null)
                _flythroughSprite = Resources.Load<Sprite>(FlythroughPlatePath);
            if (_flythroughSprite != null)
            {
                plate.sprite = _flythroughSprite;
                plate.type = Image.Type.Sliced;
                plate.color = Color.white;
            }
            else
            {
                plate.sprite = null;
                plate.type = _defaultPlateType;
                plate.color = new Color(0.06f, 0.05f, 0.08f, 0.42f);
            }
        }
        // 横幅原图 500×55（宽:高 ≈ 9.09）：把 root 调成同比例，避免九宫格被横向拉伸变形。
        // 原 640×88 偏矮（7.27），换成 640×70 贴合横幅比例；文字仍居中，字号不动。
        if (_rootRt != null) _rootRt.sizeDelta = new Vector2(640f, 70f);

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
        PlayNextQueued();   // 【2026-12-15】收尾时队列非空 → 整批并入新底图（不再逐条上飘淡入）
    }
}
