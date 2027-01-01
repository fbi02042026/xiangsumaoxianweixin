using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 首次启动「强制软引导」（2026-09-19）。
///
/// 数据目标：新手流失 ↓（首日 / 次日留存 ↑）。新玩家最容易在「不知道点哪」的前 3 分钟掉线，
/// 这里把「看目标 → 去冒险 → 打第一关 → 点天赋 → 认识老板娘」五条关键路径手把手走一遍，
/// 走完就自动消失，之后永不再出现。
///
/// 软：表现形式是「半透明遮罩（alpha=0.45）+ 高亮圈 + 文字气泡」，**绝不把 UI 完全盖死**
///     （项目铁律：任何全屏遮罩最多半透）。点高亮区＝直接作用到目标控件；
///     点遮罩区＝不响应，照着气泡上的说明做即可。
/// 强制：步骤必须**逐个**完成才写入下一步，没有「跳过全部」入口。
/// 可中断：完成一步立刻落盘，中途退出游戏，下次进来从当前步继续（走到哪算哪步）。
///
/// 与既有引导的关系：TutorialDirector 仍负责叙事节拍（会长/命名/咨询台/教学战/战后对白）与
/// 战斗内引导；本类只负责**城镇侧那几个关键入口**的分步指路，两边不会同时抢同一件事
/// （详见 TutorialDirector 里 IsStepDone 的让位判断）。
///
/// 进度持久化（2026-09-21 已迁入存档）：真值在 SaveData.guideStep / guideDone，随云存档走，
/// 清缓存 / 换机不再重播引导。PlayerPrefs 只作老存档迁移来源与写失败时的兜底，两处同时写。
/// </summary>
public partial class FirstRunGuide : MonoBehaviour
{
    /// <summary>引导步骤。顺序即流程顺序（由枚举整数值决定，序号进存档），中间不允许插队。</summary>
    public enum GuideStep
    {
        /// <summary>欢迎 + 两句世界观。</summary>
        Welcome = 0,
        /// <summary>顶部「当前目标」条：纯文字提示，告诉玩家顶部那条就是任务条、点它能直达。</summary>
        /// 方案 B：降级为纯文字、不指向实物——任务条（QuestHudBar）显示条件是 TutorialDone，第 2 步时它还没挂出，
        /// 硬高亮会空引用/死锁。所以提前到第 2 位只做文字告知，不依赖实物、不查它的 Rect。
        QuestBar = 1,
        /// <summary>底栏「冒险」：切到冒险页。</summary>
        Adventure = 2,
        /// <summary>冒险页「开始冒险」：进战斗即算完成。</summary>
        FirstBattle = 3,
        /// <summary>角色页 → 天赋 → 点一个节点。</summary>
        Talent = 4,
        /// <summary>酒馆 → 认识老板娘。</summary>
        Tavern = 5,
        /// <summary>【2026-11-22 主人追加】引导去冒险日志领里程奖励、去里程商店看看。</summary>
        LogReward = 6,
        /// <summary>游标抵达这里＝全部完成。</summary>
        Done = 7,
    }

    // ============================================================
    // 持久化（SaveData 为真值；PlayerPrefs 只作迁移来源与兜底）
    // ============================================================
    const string PrefStep = "PA.FirstGuide.Step";
    const string PrefDone = "PA.FirstGuide.Done";

    // ============================================================
    // 视觉参数
    // ============================================================
    const string RootName = "FirstRunGuideRoot";
    /// <summary>盖住 TutorialHintUI(600)，低于 TownPopup(900)。</summary>
    const int SortOrder = GameConfig.UiSort.TutorialHint + 20;
    /// <summary>遮罩必须是半透明（项目铁律：最多半透，不许完全盖住 UI）。</summary>
    const float MaskAlpha = 0.45f;
    const float TargetPad = 10f;
    const float RingWidth = 5f;
    /// <summary>气泡框高。2026-10-10 主人拍板：正文 26→32 后欢迎那段要占 5 行，140 装不下（会溢出底框），故 140→240。</summary>
    const float BubbleHeight = 240f;
    /// <summary>引导气泡正文字号。2026-10-10 主人拍板：字太小看费劲，26→32，要再调改这一个常量。</summary>
    const int BubbleFontSize = 32;
    const float BubbleSideInset = 20f;
    const float RingPulseHz = 1.6f;
    /// <summary>气泡打字机速度（字/秒）。2026-10-20 主人拍板：打字期间点一下＝全文立刻出完（不推进），
    /// 再点一下才推进——与剧情对话框（DialogueUI）同款手感。</summary>
    const float TypeCharsPerSecond = 28f;

    // ============================================================
    // 流程参数（【2026-11-04 主人拍板「引导不自动走」】所有等待步骤 timeout=0 一直等玩家，
    //  绑定失败仍跳过防死锁；下列超时常量全部停用保留备查；看门狗由 CoPoint 每帧喂狗，
    //  协程异常死亡时 90s 强收兜底不变）
    // ============================================================
    const float BindTimeout = 8f;
    const float BindTimeoutBattle = 25f;
    const float TapStepTimeout = 60f;
    const float NavTimeout = 45f;
    const float NodeTimeout = 45f;
    const float TavernTimeout = 45f;

    static readonly Color RingColor = new Color(1f, 0.84f, 0.42f, 1f);
    static readonly Color MaskColor = new Color(0.02f, 0.02f, 0.05f, MaskAlpha);
    static readonly Color BubbleColor = new Color(0.08f, 0.09f, 0.14f, 0.92f);
    static readonly Color TextColor = new Color(0.99f, 0.95f, 0.85f, 1f);
    static readonly Color OkColor = new Color(1f, 0.84f, 0.42f, 1f);

    public static FirstRunGuide Instance { get; private set; }

    Canvas _canvas;
    CanvasGroup _group;
    readonly RectTransform[] _maskRt = new RectTransform[4];
    readonly Image[] _ring = new Image[4];
    readonly RectTransform[] _ringRt = new RectTransform[4];
    RectTransform _holeRt;
    Image _holeImg;
    Button _holeBtn;
    RectTransform _bubbleRt;
    Text _bubbleText;
    Button _okBtn;
    // 2026-10-16 主人拍板：正文超出引导框不再撑大/改边距——跟剧情对话框同款：
    // TextClip(RectMask2D) 裁剪隐藏 + 打字贴底滚动 + 播完放开上下拖回看
    RectTransform _bubbleTextClip;
    ScrollRect _bubbleScrollRect;
    bool _bubbleTypeDone;
    /// <summary>【2026-11-24】本次气泡优先摆在目标上方（天赋节点步）；Show 从参数取，Hide 复位。</summary>
    bool _bubbleAboveOnce;
    /// <summary>
    /// 【2026-11-26 主人拍板】天赋步点中节点后遮罩必须一直留着，直到真正点亮天赋才收；
    /// 期间只关射线（让气泡卡按钮点得到）、藏气泡框（别挡卡），遮罩视觉保留。
    /// </summary>
    bool _holdOverlay;

    /// <summary>游标：下一个要跑的步骤下标（= 已完成步骤数）。</summary>
    int _stepIndex;
    /// <summary>已上报过 analytics 的步骤下标，避免 Drive 每帧重复上报。</summary>
    int _lastAnalyticsStep = -1;
    Coroutine _drive;

    RectTransform _target;
    bool _visible;
    bool _tapDone;
    bool _hasLastRect;
    Vector4 _lastRect;
    /// <summary>最近一次 CoPoint 的结果：true=达成（不论是玩家做成的还是已经满足）。</summary>
    bool _pointOk;

    // —— 2026-09-22 主人要求：气泡用以前的引导底框、去掉「继续」按钮改点任意处、打字机逐字显示 ——
    /// <summary>当前气泡是否「点任意处推进」（tapToAdvance 步骤）；等玩家实操的步骤不响应点击。</summary>
    bool _tapAdv;
    /// <summary>打字机是否正在逐字显示（没播完时点击无效）。</summary>
    bool _typing;
    Coroutine _typeCo;

    // —— 2026-10-14 修复：塔克收尾剧情开播时遮罩必须让位 ——
    /// <summary>CoPoint 等待期间因剧情/对话开播而隐藏过遮罩；剧情播完后要重新弹回。</summary>
    bool _hiddenByStory;
    // 【2026-12-17 主人拍板「引导完回到主界面不要先显示主界面再出现引导」】
    // ReshowNow 要在剧情收幕、DialogueUI.Hide() 的**同一帧**同步弹回当前步气泡，
    // Show 的文案/开关得留一份在实例上（协程局部变量外部拿不到）。Show 每次调用顺带刷新。
    string _lastText;
    bool _lastTapAdv, _lastBubbleAbove, _lastInstantClose;

    // —— 2026-10-20 修复：点中目标后气泡立刻收场，不等防抖确认 ——
    /// <summary>玩家已通过引导洞成功触发了目标按钮：本步骤立刻收起遮罩气泡、只等完成条件确认，
    /// 确认前不重弹。起因：角色页 CharacterPageOpen 有 0.5s 防抖，玩家点完「角色」后
    /// 旧气泡/遮罩会多挂半秒才收（主人报「点了角色界面后还在显示了一下」）。</summary>
    bool _holeTriggered;
    /// <summary>触发洞点击时指向的那个目标（2026-11-23 加）：用来判断「点的是不是当前这一步的目标」。
    /// 本步目标会随状态换（例：冒险页预热时先指底栏「冒险」，页面就绪后改指页内「开始冒险」），
    /// 换了目标就说明上一次点击是对旧目标的，不能继续压住新目标的气泡。</summary>
    RectTransform _holeHitTarget;

    /// <summary>
    /// 【2027-01-01 修问题④（回滚态引导点击层错位→全界面软锁）】点击被吞自愈：
    /// 遮罩在屏、高亮洞目标有效、玩家却连点都不触发洞点击时（点击被别的隐形层/错位洞吃掉），
    /// 累计到上限就强制收掉遮罩放开全界面，并停一小会儿再重弹（否则下一帧立刻弹回又锁死）。
    /// </summary>
    int _swallowTaps;
    float _suppressReshowUntil;
    const int SwallowTapLimit = 3;
    const float SwallowReshowDelay = 5f;

    /// <summary>剧情/对话此刻是否占着屏幕（遮罩必须让位，否则会吞掉对话的推进点击）。</summary>
    static bool StoryBusy() =>
        (StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying)
        || (DialogueUI.Instance != null && DialogueUI.Instance.IsVisible);

    // ============================================================
    // 生命周期 / 对外入口
    // ============================================================

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        LoadProgress();
        Build();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>
    /// 【2026-10-19 诊断】主人报「切出再切回点高亮位没反应」：切回前台时打一条状态快照，
    /// 配合 OnHoleClicked 的日志即可定位断点（点击没进洞 / 洞进了但目标失效 / 下游没切页）。
    /// </summary>
    void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus) return;
        Debug.Log($"[Guide] 回前台快照：step={_stepIndex} visible={_visible} "
                  + $"target={(_target != null ? _target.name : "null")} "
                  + $"blocksRaycasts={(_group != null && _group.blocksRaycasts)} "
                  + $"hiddenByStory={_hiddenByStory} tapAdv={_tapAdv} typing={_typing}");
    }

    public static FirstRunGuide Ensure()
    {
        if (Instance != null) return Instance;
        var go = new GameObject(RootName, typeof(RectTransform));
        DontDestroyOnLoad(go);
        var ui = go.AddComponent<FirstRunGuide>();
        return ui;
    }

    void LoadProgress()
    {
        // 旧来源（老存档 / 存档尚未就绪时用）
        int step = PlayerPrefs.GetInt(PrefStep, 0);
        bool done = PlayerPrefs.GetInt(PrefDone, 0) == 1;

        var data = SaveSystem.Instance?.Data;
        if (data != null)
        {
            // 一次性迁移：云存档还是空但本地 PlayerPrefs 有进度 → 搬进存档
            if (data.guideStep <= 0 && step > 0)
            {
                data.guideStep = step;
                if (done) data.guideDone = true;
                SaveSystem.Instance.Save();
            }
            step = data.guideStep;
            done = data.guideDone;
        }

        // 【2026-10-16 修·主人报「引导到点天赋那块出现每日登录」】引导档与新手教程必须同生共死：
        // 删档重打教程时，本地 PlayerPrefs 残留（PA.FirstGuide.Done=1）会被上面的迁移搬进新存档，
        // 变成 guideDone=true 但教程还没出师 → 引导全程静默（「出师啦」收尾气泡不出），
        // 教程一点完天赋每日登录立刻补弹（串行等待秒过）。真值判别：教程未出师 **且**
        // 开场剧情都还没标记完成（= 教程正从头重打，此时引导必在 Awake 这里先于开场剧情创建）
        // → 引导档清零，跟着教程一起重跑。正常老玩家（教程已出师）与教程中途退出的续跑
        // （intro 已标记）都不命中，不受影响。
        if (!StoryProgress.TutorialDone && !StoryProgress.TutorialIntroDone && (done || step > 0))
        {
            step = 0;
            done = false;
            PlayerPrefs.DeleteKey(PrefStep);
            PlayerPrefs.DeleteKey(PrefDone);
            PlayerPrefs.Save();
            if (data != null)
            {
                data.guideStep = 0;
                data.guideDone = false;
                SaveSystem.Instance.Save();
            }
            Debug.Log("[Guide] 教程重打（未出师但引导档已完成）→ 引导档清零，跟教程一起重跑");
        }

        _stepIndex = step;
        if (_stepIndex < 0) _stepIndex = 0;
        if (_stepIndex > (int)GuideStep.Done) _stepIndex = (int)GuideStep.Done;
        // 老版本只写了 Done 标记：补齐游标，避免重复播放
        if (_stepIndex < (int)GuideStep.Done && done)
            _stepIndex = (int)GuideStep.Done;
    }

    void Persist()
    {
        var data = SaveSystem.Instance?.Data;
        if (data != null)
        {
            data.guideStep = _stepIndex;
            SaveSystem.Instance.Save();
        }
        // 兜底：存档不可用时仍写一份本地，避免进度直接丢
        PlayerPrefs.SetInt(PrefStep, _stepIndex);
        PlayerPrefs.Save();
    }

    /// <summary>全部走完的标记：存档 + 本地各写一份（存档为准）。</summary>
    void MarkDone()
    {
        Analytics.TutorialDone();   // 场景分析漏斗终点：引导曝光(dim=1) → 完成点击(dim=1)，branchId=BCBgAAoXHx5d1g2oaP3wEP
        var data = SaveSystem.Instance?.Data;
        if (data != null)
        {
            data.guideStep = (int)GuideStep.Done;
            data.guideDone = true;
            SaveSystem.Instance.Save();
        }
        PlayerPrefs.SetInt(PrefStep, (int)GuideStep.Done);
        PlayerPrefs.SetInt(PrefDone, 1);
        PlayerPrefs.Save();
    }

    /// <summary>
    /// 【2026-11-02 · 清档统一复位】把首次引导复位成「从没做过」。只清状态，不销毁 DDOL 单例。
    /// 为什么必须有：引导完成标记有三份——存档 guideStep、PlayerPrefs PrefStep/PrefDone、
    /// 本类单例的 _stepIndex。清档只清存档，另两份不动（清档走 GoLogin 不重启进程 →
    /// 单例不重建、Awake/LoadProgress 不再跑），于是 IsFinished 恒真：
    /// NotifyTownReady 早退、教程收尾链里等引导的所有等待全部秒过。
    /// 2026-11-02 主人报「删数据重跑教程」三连问题的根因就在这。
    /// </summary>
    public static void ResetForNewGame()
    {
        PlayerPrefs.DeleteKey(PrefStep);
        PlayerPrefs.DeleteKey(PrefDone);
        PlayerPrefs.Save();
        FinishedThisSession = false;

        var ui = Instance;
        if (ui == null) return;          // 还没建过实例：下次 Awake 按空档重新 LoadProgress
        if (ui._drive != null)
        {
            ui.StopCoroutine(ui._drive);
            ui._drive = null;
        }
        ui._stepIndex = 0;
        ui._outroPlayed = false;
        ui.Hide();
    }

    /// <summary>城镇就绪 / 每次回城调用：启动或继续引导流程（重复调用安全）。</summary>
    public static void NotifyTownReady()
    {
        if (Instance != null && Instance.IsFinished) return;
        var ui = Ensure();
        if (ui == null) return;
        ui.ReconcileStep();
        ui.StartDrive();
    }

    /// <summary>【2026-11-22 主人报「引导点冒险进战斗后退出了，再进没强制从上步继续，能点别的界面」】
    /// 根因：点「开始冒险」进战斗的瞬间 CoPoint 走「场景切走」分支即判完成，FirstBattle 游标
    /// 已被推进到 Talent 并落盘；玩家中途退出教学战（杀进程 / 退出游戏）时 TutorialBattleCleared
    /// 不会置位，下次回城游标停在 Talent，而 CanRun(Talent) 要求 TutorialBattleCleared → 恒 false，
    /// Drive 每帧 Hide，主界面没人管 → 玩家能随便点别的界面。
    /// 这里在回城时校正：教学战没通关却已越过首战 → 退回 FirstBattle，强制接着引导「点开始冒险」。
    /// 正常通关路径（TutorialBattleCleared=true）与已出师档一律早退，不受影响。</summary>
    void ReconcileStep()
    {
        if (StoryProgress.TutorialDone || StoryProgress.TutorialBattleCleared) return;
        if (_stepIndex <= (int)GuideStep.FirstBattle) return;
        _stepIndex = (int)GuideStep.FirstBattle;
        Persist();
        Debug.Log("[Guide] 教学战未通关但游标已越过首战 → 退回 FirstBattle 强制续引导");
    }

    void StartDrive()
    {
        if (IsFinished) return;
        if (_drive != null) return;
        if (!gameObject.activeInHierarchy) return;
        _drive = StartCoroutine(Drive());
    }

    public bool IsFinished => _stepIndex >= (int)GuideStep.Done;

    /// <summary>
    /// 本会话内首次引导是否「从运行中」走到了 Done（2026-10-20 加）。
    /// 老玩家重启时 guideStep 已是 Done、Drive 不再跑，不会置位——
    /// DailyLoginUI 弹窗内的新手指路气泡以此判定，只对真正刚出师的新玩家出现。
    /// </summary>
    public static bool FinishedThisSession { get; private set; }

    /// <summary>该步骤是否已经走完（已完成或已跳过都算「不用再管」）。</summary>
    public bool IsStepDone(GuideStep step) => _stepIndex > (int)step;

    /// <summary>遮罩/气泡此刻是否占着屏幕（别的提示层可以据此让位）。</summary>
    public bool IsOverlayVisible => _visible;

    /// <summary>
    /// 【2026-11-26】天赋步强制中（已点中节点、等玩家在气泡卡里解锁）：
    /// 期间点气泡卡外空白不许关卡，只有引导强制收场（点亮天赋）才让卡消失。
    /// </summary>
    public static bool IsTalentOverlayHolding => Instance != null && Instance._holdOverlay;

    // ============================================================
    // 步骤驱动
    // ============================================================

    IEnumerator Drive()
    {
        yield return null;

        while (!IsFinished)
        {
            var step = (GuideStep)_stepIndex;
            if (_stepIndex != _lastAnalyticsStep && step != GuideStep.Done)
            {
                _lastAnalyticsStep = _stepIndex;
                Analytics.TutorialStep(step.ToString(), (int)step); // 埋点：新手引导每步进入
            }
            if (!CanRun(step))
            {
                if (_visible) Hide();
                yield return null;
                continue;
            }

            switch (step)
            {
                case GuideStep.Welcome: yield return CoRunUntilAdvanced(GuideStep.Welcome, CoWelcome); break;
                case GuideStep.QuestBar:
                    // 【2026-10-17 主人拍板】任务条说明步骤取消：到这一槽位直接跳过推进游标。
                    // 同酒馆步骤口径——覆盖存量档（guideStep 停在 QuestBar 的玩家重进游戏不死循环）。
                    // CoQuestBar 原样保留不删，以后想恢复再说。
                    SkipStep(GuideStep.QuestBar, "任务条说明已取消（2026-10-17 主人拍板）");
                    break;
                // 【2026-12-12 顺序改版】新档首屏直接进引导战，这两步会指向「再打一次」＝倒序，跳过。
                // 枚举值不动（guideStep 进存档），存量档停在这两步也会放行，不死循环。
                case GuideStep.Adventure:
                    SkipStep(GuideStep.Adventure, "首战已前置到登录之后（2026-12-12 主人拍板）");
                    break;
                case GuideStep.FirstBattle:
                    SkipStep(GuideStep.FirstBattle, "首战已前置到登录之后（2026-12-12 主人拍板）");
                    break;
                case GuideStep.Talent: yield return CoTalent(); break;
                case GuideStep.Tavern:
                    // 【2026-10-16 主人拍板】酒馆步骤取消：到这一槽位直接跳过推进游标。
                    // 覆盖两条路径——新玩家（天赋收尾后游标走到这）和存量档（guideStep 停在
                    // Tavern 的玩家重进游戏），后者若只是 CanRun 拦住会死循环卡游标。
                    // CoTavern/CoPlayLandlady 原样保留不删，以后想恢复酒馆步骤再说。
                    SkipStep(GuideStep.Tavern, "酒馆步骤已取消（2026-10-16 主人拍板）");
                    break;
                case GuideStep.LogReward: yield return CoRunUntilAdvanced(GuideStep.LogReward, CoLogReward); break;   // 【2026-11-22 主人追加】【2026-12-27】未完成不推进
                default: yield break;
            }

            yield return null;
        }

        Hide();
        MarkDone();
        FinishedThisSession = true;   // 2026-10-20：弹窗内新手指路（DailyLoginUI）以此判定只对新玩家出现
        Debug.Log("[Guide] 首次引导全部完成，之后不再出现");
        _drive = null;
    }

    /// <summary>环境是否适合跑这一步：不加载、在城镇、大厅可见、没有剧情在播。</summary>
    static bool CanRun(GuideStep step)
    {
        if (SceneLoadingCoordinator.IsActive) return false;
        if (!GameSceneGate.IsTown) return false;
        if (GuildHallUI.Instance == null || !GuildHallUI.IsChromeVisible) return false;
        if (StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying) return false;
        if (DialogueUI.Instance != null && DialogueUI.Instance.IsVisible) return false;

        switch (step)
        {
            case GuideStep.Welcome:
            case GuideStep.Adventure:
            case GuideStep.FirstBattle:
                return StoryProgress.TutorialIntroDone;
            case GuideStep.Talent:
            case GuideStep.Tavern:
            case GuideStep.LogReward:
                return StoryProgress.TutorialBattleCleared;
            case GuideStep.QuestBar:
                // 方案 B：纯文字第 2 步，不需要任务条实物存在，故不依赖 TutorialBattleCleared。
                return true;
            default:
                return false;
        }
    }



}
