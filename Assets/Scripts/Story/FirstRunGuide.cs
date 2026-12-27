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
public class FirstRunGuide : MonoBehaviour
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

    // ---- 0) 欢迎 + 世界观（无目标：居中气泡 + 半透明全屏遮罩，点任意处推进）----

    IEnumerator CoWelcome()
    {
        // 【2026-10-17 主人拍板】开头白砍到一句：欢迎 + 出师承诺，别繁琐
        // 【2026-10-18 主人拍板】引导全程换前台小姐口吻；【同日再拍板】人设定稿＝御姐傲娇（原可爱版口径作废）
        // 【2026-11-23 修「本末倒置」】此时玩家已经过完起名 + 赛琳报备职业（她本人早登场说过话），
        // 到主界面再喊「欢迎来到《像素冒险：裂隙之刃》…第一次来？」＝重复且顺序倒置。
        // 这一步的枚举序号进存档（GuideStep.Welcome=0），不能删/不能挪，改成承接职业报备的带路话。
        // 【2026-12-24 主人拍板】选完职业后不再重复寒暄（赛琳 todayWrap 已说过「先熟悉下公会大厅」），
        //   一句「接下来带你熟悉一下别的功能」直接引出后续引导。
        const string text = "接下来带你熟悉一下别的功能";

        yield return CoPoint(text, null, null, true, 0f);   // 【2026-11-04】不自动走，等玩家点
        FinishStep(GuideStep.Welcome, "欢迎页");
    }

    // ---- 1) 底栏「冒险」 ----

    IEnumerator CoAdventure()
    {
        TryFallbackNav(MainNavTab.Adventure);
        yield return CoPoint("点「冒险」去新人关～有我在，放心。",
            () => NavRect(MainNavTab.Adventure),
            AdventurePageOpen,
            false, 0f);   // 【2026-11-04】不自动走
        FinishStep(GuideStep.Adventure, "打开冒险页");
    }

    // ---- 2) 冒险页「开始冒险」：进战斗即算完成 ----

    IEnumerator CoFirstBattle()
    {
        // 【2026-11-21 主人拍板】11-20 起职业改起名后首次定、进本不再弹职业窗，
        // 原「选个顺眼的职业」是下线流程残留；这里只留「点开始冒险」引导，保留傲娇尾巴。
        // 【2026-11-24 主人拍板】页没开 / 已开两种状态各说各的话，别再一句文案盖两个画面。
        // 【2026-11-24 修回归】判定用 AdventurePageStable(0.5s 防抖)，不用单帧 AdventurePageOpen：
        // 进镇预热会把冒险页点亮一帧再藏回，单帧判定会误判「页已开」跳过本段 → 主界面没引导。
        // 【2026-11-25 修「点了冒险又弹一次」】上一拍点洞后本拍立刻进入，页开不足 0.5s 会被
        // AdventurePageStable 误判「没开」→ 又指一次底栏冒险；玩家亲手点中洞即认账，不等防抖。
        if (!(AdventurePageStable() || (_holeTriggered && AdventurePageOpen())))
        {
            // done 带 _holeTriggered：点中底栏「冒险」立刻判成，不等 0.5s 防抖
            yield return CoPoint("点底栏「冒险」开地图～",
                () => NavRect(MainNavTab.Adventure),
                () => _holeTriggered || AdventurePageStable(),
                false, 0f);   // 【2026-11-04】不自动走
        }
        yield return CoPoint("点「开始冒险」，出发吧～",
            () => ButtonRect(AdventureStartBtn()),
            InBattleOrLeaving,
            false, 0f,   // 【2026-11-04】不自动走
            bindTimeoutOverride: BindTimeoutBattle);
        FinishStep(GuideStep.FirstBattle, "进入首场战斗");
    }

    // ---- 3) 角色页 → 天赋 → 点一个节点 ----

    IEnumerator CoTalent()
    {
        int before = TalentUI.LeftUnlockedCount();
        float retryLogAt = -10f;

        // 【2026-12-27】必须真正点亮 1 个左列天赋才推进：任一拍目标绑定不到 / 天赋页没开都重弹，
        // 撤掉 cc184d5c 遗留的 SkipStep 静默放行（没点亮就跳过＝这段引导白做）。
        while (TalentUI.LeftUnlockedCount() <= before)
        {
            // 【2026-10-19 修复】门槛改用带防抖的 CharacterPageOpen：预热闪现一帧不再被误判
            // 「已在角色页」而跳过①步（玩家反馈：引导到点角色时没有抠图和手指）
            if (!CharacterPageOpen())
            {
                TryFallbackNav(MainNavTab.Character);
                // ① 底栏「角色」
                // 【2026-10-22 修复】点完引导洞立刻判成，不等 CharacterPageOpen 的 0.5s 防抖：
                // 防抖只防「进镇预热闪现一帧」的假阳性，玩家亲手点中洞时不存在该场景，
                // 原样等防抖会让「点天赋」的下一条引导框晚半秒才弹（主人报「有延迟」）。
                // 【2026-12-24 主人拍板】「回来了！」是旧流程（打完第一关回城再点天赋）残留，删；
                // 天赋段开场先点明「天赋界面＝提升自身属性的主要途径」，具体点角色/点天赋/点节点由下面几拍承接。
                yield return CoPoint("接下来看看天赋界面 这是提升自身属性的主要途径哦",
                    () => NavRect(MainNavTab.Character), () => _holeTriggered || CharacterPageOpen(), false, 0f);   // 【2026-11-04】不自动走
            }

            if (TalentUI.Instance == null || !TalentUI.Instance.IsOpen)
            {
                // ② 角色页里的「天赋」按钮
                // 【2026-12-24 主人反馈】此步只是打开天赋界面，属性生效是下一步点节点的事，别说「属性马上生效」。
                yield return CoPoint("点「天赋」，打开天赋界面～",
                    TalentButtonRect, TalentPageOpen, false, 0f);   // 【2026-11-04】不自动走
            }

            if (TalentUI.Instance != null && TalentUI.Instance.IsOpen)
            {
                // ③ 具体的天赋节点
                // 【2026-10-27 主人拍板】①话术改「激活这个天赋」口径；②本步不设超时（timeout=0=一直等玩家亲手点）：
                // 原先 45s 超时放行会让引导整体跳完，「教完了」气泡盖在还开着的天赋界面上（主人截图实锤）。
                yield return CoPoint("点节点，激活天赋～",
                    () => TalentNodeRect(before),
                    () => TalentUI.LeftUnlockedCount() > before,
                    false, 0f, bubbleAbove: true, hideOnHoleClick: false);   // 【2026-11-24 主人拍板】气泡在节点上方，别压住天赋面板
            }

            Hide();
            if (TalentUI.LeftUnlockedCount() > before) break;

            // 重弹等待期间喂挂屏看门狗，别把「等玩家点亮」误判成挂屏卡死
            _shownAt = Time.unscaledTime;
            if (Time.unscaledTime - retryLogAt > 5f)
            {
                retryLogAt = Time.unscaledTime;
                Debug.LogWarning("[Guide] 天赋尚未点亮，重弹引导等待玩家亲手点…");
            }
            yield return new WaitForSecondsRealtime(0.5f);
        }

        Advance(GuideStep.Talent, null);
        // 【2026-11-23 主人反馈】天赋点亮后直接进「点冒险日志领奖」引导：
        // 旧版这里还逼玩家点「公会」回主界面，把日志引导顶到回主界面之后（多余的闸门）。
        UIManager.Instance?.ShowToastPersona("不错嘛，一点就通——看来本小姐没看错人。");

        // 收掉还开着的天赋面板露出底栏，好让玩家点「日志」（收尾链也依赖面板已关）。
        var talentUi = TalentUI.Instance;
        if (talentUi != null && talentUi.IsOpen) talentUi.Hide();
    }

    // ---- 4) 顶部「当前目标」条（纯文字第 2 步：只告知，不指向实物）----

    IEnumerator CoQuestBar()
    {
        // 方案 B：此时任务条（QuestHudBar）因显示条件 TutorialDone 还未挂出，不做实物高亮，
        // 也不去查找它的 Rect（找不到会 null）。只弹一行纯文字气泡讲清「顶部任务条」的用途。
        // target 传 null → CoPoint 走「无目标」分支：全屏半透遮罩 + 居中气泡，代码可容忍 null，不会空引用崩。
        yield return CoPoint("顶部「任务条」点一下就能直接跳转～记住啦？",
            null, null, true, 0f);   // 【2026-11-04】不自动走
        FinishStep(GuideStep.QuestBar, "任务条说明");
    }

    // ---- 5) 酒馆 → 认识老板娘 ----

    IEnumerator CoTavern()
    {
        if (TavernUI.Instance == null || !IsVisibleHierarchy(TavernUI.Instance.gameObject))
        {
            yield return CoPoint("最后一站「酒馆」，去见老板娘招佣兵～",
                () => NavRect(MainNavTab.Tavern), TavernPageOpen, false, 0f);   // 【2026-11-04】不自动走
        }

        bool entered = TavernPageOpen();
        if (!entered)
        {
            // 底栏按不到（整条导航都不在）：交给 QuestJumpRouter 跳转，保证这一步还能走完
            entered = QuestJumpRouter.GuideOpenTavern();
            yield return null;
        }

        Hide();
        if (!entered)
        {
            SkipStep(GuideStep.Tavern, "酒馆入口不可用（可能被禁入或界面未就绪）");
            yield break;
        }

        yield return CoPlayLandlady();
        Advance(GuideStep.Tavern, null);
    }

    // ---- 6) 【2026-11-22 主人追加】冒险日志领「第一份委托」奖励 ----
    // 三拍：底栏「日志」进日志页（默认停主线页）→ 高亮 C1_Q0 行的可领取按钮 → 进里程商店再关掉。
    // 【2026-12-27】判据一律认真实结果（日志页真开 / C1_Q0 真领 / 进店且已关），不再认点中洞就算过；
    // 任一拍未完成或绑定失败就 yield break，由 Drive 的 CoRunUntilAdvanced 重跑整步，绝不静默跳过。

    IEnumerator CoLogReward()
    {
        // 【2026-11-23 主人反馈】天赋后直接指底栏「日志」；预热可能已建过日志页，
        // 仍让玩家亲手点一次底栏（CoPoint 开头已满足会直接过）。
        yield return CoPoint("点「日志」领本小姐留的委托～",
            () => NavRect(MainNavTab.Log),
            LogPageOpen,
            false, 0f);
        if (!_pointOk) yield break;

        // 任务达成后必须重建日志页行表：AdventureLogUI 不订阅 OnChanged，
        // 不刷新的话 _rowData 里 C1_Q0 还是未达成 → ClaimButtonRect 拿不到目标 → 引导秒结束。
        MainQuestSystem.RefreshGuideTask();
        AdventureLogUI.Instance?.RefreshMainForGuide();   // 轻量：只重建主线行表，不跑 ShowPage 整套
        yield return null;                      // 等一帧：行重建 + 领奖按钮激活

        // 【2026-12-24 主人反馈】去掉傲娇尾巴「哼，才不是特意留的」，只留操作提示。
        yield return CoPoint("点「可领取」拿第一份委托奖励～",
            ClaimButtonRect,
            () => QuestRewardClaim.IsClaimedMain("C1_Q0"),
            false, 0f);
        if (!_pointOk) yield break;

        // 【2026-11-25 主人追加】领完奖顺带看一眼里程商店：点侧栏 Emblem 进店，看完自己关掉回日志页。
        // 【2026-11-29 主人反馈「把这句话放到里程商店那里 不要出来后再说了」】
        // 原「关店后再弹收尾气泡」整段删除；收尾话并进本步引导气泡，点图标前说完。
        // 【2026-11-29 主人再反馈「引导最后那个还是用引导框，不要用 toast」】
        // 店铺 900 层盖住气泡 620 层，店内弹不出气泡 → 话放在进店前这一步的气泡里，
        // 不再走 ShowPersona toast。完成判据仍＝进过店且已关掉（_mileageShopVisited && !MileageShopOpen）。
        // 【2026-12-27】进店标记提为字段：整步重跑时已进过/已关掉直接过，不再要求重新进店。
        yield return CoPoint("点这个图标进里程商店，攒点数换好东西～\n"
            + "以后有事随时找我～",
            MileageShopEmblemRect,
            () =>
            {
                bool open = MileageShopOpen();
                if (open) _mileageShopVisited = true;
                return _mileageShopVisited && !open;
            },
            false, 0f, keepBubbleAfterHoleClick: true);

        Hide();
        FinishStep(GuideStep.LogReward, "第一份委托领奖引导");
    }

    /// <summary>【2026-12-27】CoLogReward 第三拍「进过里程商店」标记：跨整步重跑保留。</summary>
    bool _mileageShopVisited;

    /// <summary>认识老板娘：直接复用主线的老板娘文案（与任务面板里点出来的那一套同源）。</summary>
    static IEnumerator CoPlayLandlady()
    {
        var beats = MainQuestDialogues.NpcTalk(MainQuestDefs.NpcInnkeeper, 1);
        var dir = StoryDirector.Ensure();
        if (dir == null || beats == null || beats.Count == 0) yield break;

        bool done = false;
        dir.Play(beats, () => done = true);
        float t = 0f;
        while (!done && t < 30f)
        {
            // 【2026-10-19 修复】切后台回来一帧烧穿 30s 守卫 → 剧情没播完就放行推进
            t += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            yield return null;
        }
    }

    // ============================================================
    // 单步执行器
    // ============================================================

    /// <summary>
    /// 显示「遮罩 + 高亮圈 + 气泡」→ 等待完成条件（或点「继续」）→ 收起。
    /// 不碰步骤游标，结果写在 <see cref="_pointOk"/> 里，由外层决定推进（false 时交回重跑，不静默跳过）。
    /// 目标控件拿不到、或超时未达成，一律返回 false 并打日志；是否重弹由 CoRunUntilAdvanced 决定。
    /// 【2026-10-27 主人拍板】timeout &lt;= 0 = 不设超时，一直等完成条件/玩家亲手点（配合挂屏看门狗喂狗）。
    /// </summary>
    IEnumerator CoPoint(string text, Func<RectTransform> target, Func<bool> isDone,
        bool tapToAdvance, float timeout, float bindTimeoutOverride = BindTimeout, bool bubbleAbove = false,
        bool hideOnHoleClick = true, bool instantClose = false, bool keepBubbleAfterHoleClick = false)
    {
        _pointOk = false;
        _hiddenByStory = false;   // 上一步可能残留（完成/超时/切场景路径不会走到恢复分支）
        _holeTriggered = false;   // 2026-10-20：洞点击信号只对当前步骤有效，每步重置
        _holeHitTarget = null;    // 2026-11-23：点击目标同步作废，别拿上一步的点击压住这一步的气泡

        // 条件已经满足（比如目标页这会儿就是开着的）→ 不用再指一遍
        if (!tapToAdvance && Safe(isDone))
        {
            _pointOk = true;
            yield break;
        }

        float bindTimeout = bindTimeoutOverride > 0f ? bindTimeoutOverride : BindTimeout;
        RectTransform follow = null;
        float bind = 0f;
        bool needTarget = target != null;
        while (needTarget && follow == null && bind < bindTimeout)
        {
            follow = Safe(target);
            if (follow == null)
            {
                // 【2026-10-19 修复】切后台回来第一帧 unscaledDeltaTime＝整个后台时长，
                // 不加钳制会把 8s 绑定窗一帧烧穿 → 目标绑定静默跳过（玩家：切出再回来引导就乱）
                bind += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                yield return null;
                continue;
            }
            break;
        }

        if (needTarget && follow == null)
        {
            Debug.LogWarning("[Guide] 目标控件拿不到，跳过本次引导展示");
            Hide();
            yield break;
        }

        if (!tapToAdvance && Safe(isDone))
        {
            _pointOk = true;
            yield break;
        }

        _tapDone = false;
        Show(follow, text, tapToAdvance, bubbleAbove, instantClose);

        float t = 0f;
        float lostAccum = 0f;   // 目标连续丢失计时（自愈用，超过 2s 收遮罩放行点击）
        while (true)
        {
            // 【2026-10-14 修复】塔克收尾剧情开播时收遮罩让位：遮罩(620)会盖住 DialogueUI(500)
            // 的 AdvanceClick，剧情点不动、TownAfterBattleRoutine 的 while(!done) 死等 → 全屏卡死。
            // 让位期间本步骤不推进、不计时；剧情播完重新弹回继续等玩家。
            if (StoryBusy())
            {
                if (_visible) { Hide(); _hiddenByStory = true; }
                yield return null;
                continue;
            }
            if (_hiddenByStory)
            {
                // 剧情播完了：把遮罩弹回来（Show 内部会清 _tapDone / 重开打字机 / 重新定位）。
                // 【2026-10-19 修复】弹回前重新解析目标：旧 follow 可能已随切页/藏页失效，
                // 带失效目标 Show 会落进「无目标分支」（全屏遮罩无洞）→ 全屏锁点卡死。
                _hiddenByStory = false;
                if (needTarget)
                {
                    follow = Safe(target);
                    if (follow != null) Show(follow, text, tapToAdvance, bubbleAbove, instantClose);
                    // 目标暂不可用就先不弹，交给下方「目标丢失自愈」在恢复时重新弹出
                }
                else
                {
                    Show(follow, text, tapToAdvance, bubbleAbove, instantClose);
                }
            }

            // 【2026-10-20 修复】玩家已通过洞点中目标按钮：立刻收掉遮罩气泡让玩家看打开的界面，
            // 只等完成条件确认（如角色页 CharacterPageOpen 的 0.5s 防抖）；done/超时仍走下方统一判定。
            // 【2026-11-26 主人拍板】天赋步（hideOnHoleClick=false）点中节点后不许收遮罩：
            // 玩家点别处也不能让遮罩消失，必须真正点亮天赋才收。只关射线让卡按钮可点、藏气泡框别挡卡。
            if (_holeTriggered && _visible)
            {
                // 【2026-11-30 主人拍板「进店前留到关店」】里程商店收尾话：点图标后气泡不收，
                // 一直留到完成判据（进过店且已关店）成立，由下方 done 分支统一 Hide。
                if (keepBubbleAfterHoleClick) { }
                else if (hideOnHoleClick) Hide();
                else
                {
                    _holdOverlay = true;
                    // 【2026-11-26 更正】只关洞自身射线让点击穿到气泡卡；遮罩四条射线必须留着，
                    // 否则整页天赋节点都没遮拦、能随便点解锁（主人报「引导只能解锁第一个」）。
                    if (_holeImg != null) _holeImg.raycastTarget = false;
                    if (_bubbleRt != null) _bubbleRt.gameObject.SetActive(false);
                }
            }

            // 切页会把整页内容重建，旧引用会失效：每帧重新定位，丢的那几帧沿用上一次量到的矩形
            RectTransform liveTarget = needTarget ? Safe(target) : null;
            // 【2026-10-22 修】目标按钮中途置灰（interactable=false）时洞还盖在上面吞点击＝死区：
            // 按丢失处理 → 2s 后收遮罩放行点击，按钮恢复可点后走既有重弹逻辑自动回来。
            if (liveTarget != null)
            {
                var lb = liveTarget.GetComponent<Button>();
                if (lb == null) lb = liveTarget.GetComponentInParent<Button>();
                if (lb != null && !lb.interactable) liveTarget = null;
            }
            if (needTarget) SetTarget(liveTarget);

            // 【2026-11-23 修「点进冒险界面不引导了」】本步目标换了控件（底栏「冒险」→ 页内「开始冒险」），
            // 说明上一次洞点击打的是旧目标：_holeTriggered 若还留着，会一直压住新目标的气泡不再弹，
            // 玩家站在已经打开的页面上却没有任何指引（日志实测 step=FirstBattle、target=StartBtn、visible=False）。
            // 目标换人 = 本步还没被真正点中，清掉标记让重弹逻辑按新目标继续指。
            if (_holeTriggered && liveTarget != null && liveTarget != _holeHitTarget) _holeTriggered = false;

            // 【2026-10-19 修复】目标丢失自愈：目标连续 2s 拿不到（藏页/切页/重建失败），
            // 收掉遮罩放开点击——玩家可以自己把页面点回来，目标恢复后引导自动重新弹出。
            // 不再停在「全屏遮罩+无洞」的锁死态干等超时（玩家截图的卡死态）。
            if (needTarget && liveTarget == null)
            {
                lostAccum += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                if (lostAccum > 2f && _visible)
                {
                    Hide();
                    // 【2026-11-26】天赋步玩家中途关页 → 目标丢失收引导；清点击标记，
                    // 再打开天赋页时重弹引导重新指节点（否则标记压着重弹条件，步骤永久无指引）。
                    if (!hideOnHoleClick) _holeTriggered = false;
                }
            }
            else
            {
                // 【2026-10-19 修复】选职弹窗（TownPopup 900）开着时不复弹：气泡在 620 层被弹窗盖住，
                // 玩家看不见但 _visible 会翻回 true → 选完剑盾后 ShowTutorialEnterRift 的
                // IsOverlayVisible 让位检查误判，「再点进入裂隙」提示弹不出来，卡在已选中的卡上。
                // 【2026-10-20 修复】_holeTriggered（玩家已点中目标）期间也不重弹：
                // 否则遮罩刚收掉又被这行弹回来，防抖确认的半秒里气泡反复挂屏。
                if (needTarget && liveTarget != null && !_visible && !_hiddenByStory
                    && !PlayerJobSelectUI.IsOpen && !_holeTriggered)
                {
                    follow = liveTarget;
                    Show(follow, text, tapToAdvance, bubbleAbove, instantClose);
                }
                lostAccum = 0f;
            }

            bool done = tapToAdvance ? _tapDone : Safe(isDone);
            if (done)
            {
                Hide();
                _pointOk = true;
                yield break;
            }

            // 场景已经切走（比如点了开始冒险）→ 收起遮罩，别把 loading 盖住
            if (tapToAdvance == false && !GameSceneGate.IsTown)
            {
                Hide();
                _pointOk = Safe(isDone);
                yield break;
            }

            // 【2026-10-19 修复】同绑定窗：切后台一帧会烧穿 45s 超时 → 回前台步骤被瞬间跳过
            t += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            // 【2026-10-27 主人拍板】timeout<=0 = 本步不设超时，一直等玩家自己点（如「激活天赋」步）；
            // 顺带喂挂屏看门狗（_shownAt）：协程活着就不强制收场；协程若死了没人喂，看门狗照常兜底防锁屏。
            if (timeout <= 0f) _shownAt = Time.unscaledTime;
            if (timeout > 0f && t >= timeout)
            {
                Hide();
                Debug.LogWarning("[Guide] 引导步骤等待超时，放行不卡流程");
                yield break;
            }
            yield return null;
        }
    }

    void FinishStep(GuideStep step, string label)
    {
        Hide();
        if (_pointOk)
        {
            Advance(step, null);
            return;
        }
        // 【2026-12-27】未完成不再 SkipStep 放行：游标不动、打日志，由 CoRunUntilAdvanced 重跑本步，
        // 直到玩家真的做成（与天赋步同口径）。
        Debug.LogWarning("[Guide] " + label + " 未完成，重弹引导等待玩家完成…");
    }

    /// <summary>【2026-12-27】反复跑一步直到游标真的前进：没完成/绑定失败都重弹，绝不静默跳过。</summary>
    IEnumerator CoRunUntilAdvanced(GuideStep step, Func<IEnumerator> runner)
    {
        while (_stepIndex == (int)step)
        {
            if (!CanRun(step))   // 非城镇/剧情中/加载中：先等，别空转重弹
            {
                if (_visible) Hide();
                yield return null;
                continue;
            }
            yield return runner();
            if (_stepIndex == (int)step) yield return null;   // 隔一帧再重试，防同步空转
        }
    }

    void Advance(GuideStep step, string note)
    {
        if (_stepIndex != (int)step) return;      // 游标已经动过：别重复推进
        _stepIndex = (int)step + 1;
        Persist();
        Debug.Log("[Guide] 完成 " + step + " → " + (GuideStep)_stepIndex
                  + (string.IsNullOrEmpty(note) ? "" : " (" + note + ")"));
    }

    void SkipStep(GuideStep step, string reason)
    {
        if (_stepIndex != (int)step) return;
        _stepIndex = (int)step + 1;
        Persist();
        Debug.LogWarning("[Guide] 跳过 " + step + "：" + reason);
    }

    static bool Safe(Func<bool> f) => f != null && f();

    static RectTransform Safe(Func<RectTransform> f) => f != null ? f() : null;

    static bool IsVisibleHierarchy(GameObject go) => go != null && go.activeInHierarchy;

    // ============================================================
    // 条件 / 目标控件（一律运行时按名查找，拿不到返回 null）
    // ============================================================

    static bool InBattleOrLeaving() => GameSceneGate.IsBattle || !GameSceneGate.IsTown;

    // 单帧判定：2026-11-24 起「页是否已开」的正判定走下方 AdventurePageStable(防预热闪一帧)；
    // 2026-11-25 起 CoFirstBattle 入场另用它做「玩家点中洞即认账」的辅助条件。
    static bool AdventurePageOpen() => IsVisibleHierarchy(AdventureUI.Instance?.gameObject);

    // 【2026-11-24 修回归】进镇预热 CoWarmupPages 把冒险页点亮一帧再藏回，
    // 单帧 AdventurePageOpen 会骗过 FirstBattle 的「页没开→先指底栏冒险」判定。
    // 连续可见 0.5s 才算开页，与 CharacterPageOpen 同款口径；仅 FirstBattle 使用。
    static float _advOpenSince = -1f;
    static bool AdventurePageStable()
    {
        var go = AdventureUI.Instance?.gameObject;
        if (go == null || !IsVisibleHierarchy(go)) { _advOpenSince = -1f; return false; }
        if (_advOpenSince < 0f) { _advOpenSince = Time.unscaledTime; return false; }
        return Time.unscaledTime - _advOpenSince >= 0.5f;
    }

    // 【2026-11-22 主人追加·里程奖励引导】日志页与里程商店入口（节点路径与 AdventureLogUI 绑定处同源）。
    static bool LogPageOpen() => IsVisibleHierarchy(AdventureLogUI.Instance?.gameObject);

    static RectTransform MileageShopEmblemRect()
    {
        var log = AdventureLogUI.Instance;
        if (log == null || !IsVisibleHierarchy(log.gameObject)) return null;
        // 【2026-11-25 修「领完奖不引导点商店、等几秒引导自己结束」】原写法把整条路径交给
        // TownSharedChrome.FindDeep，而它落到 UiFind.Deep 是「按节点名递归匹配」——
        // 名字要正好等于 "Root/Frame/Sidebar/Emblem" 才命中，实际节点名只是 "Emblem"，
        // 所以恒返回 null：CoPoint 绑定 8s 超时 → 跳过本拍 → 游标直奔 Done。
        // 走和 AdventureLogUI 绑定商店入口（AdventureLogUI.cs:712）同一条路径查找。
        var t = log.transform.Find("Root/Frame/Sidebar/Emblem") as RectTransform;
        return IsVisibleHierarchy(t != null ? t.gameObject : null) ? t : null;
    }

    /// <summary>【2026-11-22 加固】按任务 id 精确取「第一份委托」的可领取按钮。
    /// 旧写法遍历所有行找第一个激活的 ClaimButton —— 多个任务同时可领时会指到别人身上。
    /// 现在只认 AdventureLogUI 按 questId 命中的那一行；不可见/不可领返回 null，按 CoPoint 既有口径跳过。</summary>
    static RectTransform ClaimButtonRect()
    {
        var btn = AdventureLogUI.QuestClaimButtonRect("C1_Q0");
        return IsVisibleHierarchy(btn != null ? btn.gameObject : null) ? btn : null;
    }

    /// <summary>里程商店面板是否可见：面板节点由 AdventureLogPhase3Panel 运行时 Ensure 创建。
    /// 查真正的开关节点 Phase3Panel（开关时 SetActive），不查恒 active 的 Phase3Root 容器根。</summary>
    static bool MileageShopOpen()
    {
        var log = AdventureLogUI.Instance;
        if (log == null) return false;
        var panel = TownSharedChrome.FindDeep(log.transform, "Phase3Panel");
        return IsVisibleHierarchy(panel != null ? panel.gameObject : null);
    }

    // 【2026-10-19 修复】单帧可见判定会被进镇预热「点亮一帧再藏」骗到（TownHubController.CoWarmupPages
    // 每次进镇都把角色页闪现一帧）：角色步骤被假完成/跳过 → 玩家看不到「角色」高亮（没有抠图和手指）。
    // 改为连续可见 0.5s 才算开页；切后台恢复/重启重进时的时序抖动也不再误判。
    static float _charOpenSince = -1f;
    static bool CharacterPageOpen()
    {
        var go = CharacterUI.Instance?.gameObject;
        if (go == null || !IsVisibleHierarchy(go)) { _charOpenSince = -1f; return false; }
        if (_charOpenSince < 0f) { _charOpenSince = Time.unscaledTime; return false; }
        return Time.unscaledTime - _charOpenSince >= 0.5f;
    }

    static bool TavernPageOpen() => IsVisibleHierarchy(TavernUI.Instance?.gameObject);

    static bool TalentPageOpen() => TalentUI.Instance != null && TalentUI.Instance.IsOpen;

    static Button AdventureStartBtn()
    {
        var adv = AdventureUI.Instance;
        return adv != null ? adv.startBtn : null;
    }

    /// <summary>顶部任务条本体（QuestHudBar 运行时建的「Bar」节点）。</summary>
    static RectTransform QuestBarRect()
    {
        var hud = QuestHudBar.Instance;
        if (hud == null) return null;
        var bar = TownSharedChrome.FindDeep(hud.transform, "Bar") as RectTransform;
        return IsVisibleHierarchy(bar != null ? bar.gameObject : null) ? bar : null;
    }

    static RectTransform NavRect(MainNavTab tab)
    {
        var nav = MainBottomNav.Instance;
        if (nav == null) return null;
        Button btn = null;
        if (tab == MainNavTab.Guild) btn = nav.guildButton;
        else if (tab == MainNavTab.Adventure) btn = nav.adventureButton;
        else if (tab == MainNavTab.Character) btn = nav.characterButton;
        else if (tab == MainNavTab.Tavern) btn = nav.tavernButton;
        else if (tab == MainNavTab.Log) btn = nav.logButton;   // 【2026-11-22 里程奖励引导】
        return ButtonRect(btn);
    }

    /// <summary>
    /// 兜底导航：按名字找不到底栏按钮时（整个底栏都不在），退回 QuestJumpRouter 的跳转能力，
    /// 保证这一步还能走完。**只做「切页」，不替玩家点最终按钮。**
    /// </summary>
    static bool TryFallbackNav(MainNavTab tab)
    {
        if (NavRect(tab) != null) return false;   // 能指到按钮就让玩家自己点
        if (tab == MainNavTab.Adventure) return QuestJumpRouter.GuideOpenAdventure(1);
        if (tab == MainNavTab.Tavern) return QuestJumpRouter.GuideOpenTavern();
        if (tab == MainNavTab.Character) return QuestJumpRouter.GuideOpenTalent();
        return false;
    }

    static RectTransform ButtonRect(Button btn)
    {
        if (btn == null) return null;
        if (!IsVisibleHierarchy(btn.gameObject)) return null;
        return btn.GetComponent<RectTransform>();
    }

    static RectTransform TalentButtonRect()
    {
        var ch = CharacterUI.Instance;
        return ButtonRect(ch != null ? ch.talentButton : null);
    }

    static RectTransform TalentNodeRect(int index0)
    {
        var ui = TalentUI.Instance;
        if (ui == null || !ui.IsOpen) return null;
        var rt = ui.GetLeftNode(index0);
        return IsVisibleHierarchy(rt != null ? rt.gameObject : null) ? rt : null;
    }

    // ============================================================
    // 遮罩 / 高亮圈 / 气泡
    // ============================================================

    void Build()
    {
        if (_canvas != null) return;

        // Screen Space Camera 的根必须是 RectTransform（Ensure() 建物体时已经带上，这里兜个底）
        if (GetComponent<RectTransform>() == null)
            gameObject.AddComponent<RectTransform>();
        _canvas = gameObject.GetComponent<Canvas>();
        if (_canvas == null) _canvas = gameObject.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(_canvas, SortOrder);
        if (gameObject.GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();

        _group = gameObject.GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        _group.alpha = 0f;
        _group.blocksRaycasts = false;
        _group.interactable = false;

        // ① 半透明遮罩四条：中间给目标留「洞」
        string[] maskNames = { "MaskTop", "MaskBottom", "MaskLeft", "MaskRight" };
        for (int i = 0; i < 4; i++)
        {
            var img = NewImage(transform, maskNames[i], MaskColor);
            img.raycastTarget = true;
            img.gameObject.SetActive(false);
            _maskRt[i] = img.rectTransform;
        }

        // ② 高亮圈：四条细边，呼吸
        string[] ringNames = { "RingTop", "RingBottom", "RingLeft", "RingRight" };
        for (int i = 0; i < 4; i++)
        {
            var img = NewImage(transform, ringNames[i], RingColor);
            img.raycastTarget = false;
            img.gameObject.SetActive(false);
            _ring[i] = img;
            _ringRt[i] = img.rectTransform;
        }

        // ③ 洞：透明 Button，点它等于点目标按钮
        var hole = NewImage(transform, "Hole", Color.clear);
        hole.raycastTarget = true;
        hole.gameObject.SetActive(false);
        _holeRt = hole.rectTransform;
        _holeImg = hole;
        _holeBtn = hole.gameObject.AddComponent<Button>();
        _holeBtn.transition = Selectable.Transition.None;
        _holeBtn.onClick.AddListener(OnHoleClicked);

        BuildBubble();
        _bubbleRt.SetAsLastSibling();

        GameFonts.ApplyToHierarchy(transform);
    }

    void BuildBubble()
    {
        var bg = NewImage(transform, "Bubble", BubbleColor);
        bg.raycastTarget = false;
        // 2026-09-22 主人要求：气泡背景用回以前的「引导底框」图（与 TutorialHintUI 顶部横幅同一张）。
        // 图本体在 Assets/Art/UI/引导/（不在 Resources 下），这里从 TutorialHintUI 的 prefab 上取
        // 它的 sprite 引用（prefab 在 Resources/Prefabs/UI/，打包后也能加载），不改任何美术文件。
        var plate = LoadGuidePlateSprite();
        if (plate != null)
        {
            bg.sprite = plate;
            bg.type = Image.Type.Simple;
            bg.color = Color.white;
        }
        _bubbleRt = bg.rectTransform;
        _bubbleRt.anchorMin = _bubbleRt.anchorMax = new Vector2(0.5f, 0.5f);
        _bubbleRt.pivot = new Vector2(0.5f, 0.5f);
        _bubbleRt.sizeDelta = new Vector2(0f, BubbleHeight);
        bg.gameObject.SetActive(false);

        _bubbleText = NewText(_bubbleRt, "Text", string.Empty, BubbleFontSize, TextAnchor.MiddleCenter);
        _bubbleText.color = TextColor;
        _bubbleText.horizontalOverflow = HorizontalWrapMode.Wrap;

        // 2026-09-22 主人要求：去掉「继续」按钮，点屏幕任意处进入下一步。
        // 节点保留但永不激活（最小增量，不删预制体结构），推进改为 Update 里全屏点击检测。
        var okImg = NewImage(_bubbleRt, "Ok", OkColor);
        okImg.raycastTarget = true;
        var okRt = okImg.rectTransform;
        okRt.anchorMin = okRt.anchorMax = new Vector2(1f, 0f);
        okRt.pivot = new Vector2(1f, 0f);
        okRt.anchoredPosition = new Vector2(-20f, 18f);
        okRt.sizeDelta = new Vector2(148f, 54f);
        _okBtn = okImg.gameObject.AddComponent<Button>();
        _okBtn.onClick.AddListener(OnOkClicked);
        var okLabel = NewText(okRt, "Label", "继续", 24, TextAnchor.MiddleCenter);
        Stretch(okLabel.rectTransform);
        okLabel.color = new Color(0.14f, 0.11f, 0.05f, 1f);
        okImg.gameObject.SetActive(false);
    }

    /// <summary>从 TutorialHintUI 的 prefab 上借「引导底框」sprite（只借引用，实例立刻销毁）。2026-10-20 起 DailyLoginUI 弹窗内指路气泡也借同一张。</summary>
    public static Sprite LoadGuidePlateSprite()
    {
        var prefab = Resources.Load<GameObject>("Prefabs/UI/TutorialHintUI");
        if (prefab == null) return null;
        var tmp = UnityEngine.Object.Instantiate(prefab);
        var banner = tmp.transform.Find("Banner");
        var img = banner != null ? banner.GetComponent<Image>() : null;
        var sp = img != null ? img.sprite : null;
        UnityEngine.Object.Destroy(tmp);
        return sp;
    }

    void SetTarget(RectTransform target)
    {
        _target = target;
    }

    void Show(RectTransform target, string text, bool tapToAdvance, bool bubbleAbove = false, bool instantClose = false)
    {
        Build();
        if (_canvas != null) UICanvasSetup.RefreshPopup(_canvas, SortOrder);

        SetTarget(target);
        _hasLastRect = false;
        _tapDone = false;
        _tapAdv = tapToAdvance;
        _bubbleAboveOnce = bubbleAbove;
        _lastText = text;
        _lastTapAdv = tapToAdvance;
        _lastBubbleAbove = bubbleAbove;
        _lastInstantClose = instantClose;
        _visible = true;
        _shownAt = Time.unscaledTime;   // 【2026-10-22 加】挂屏看门狗计时起点

        // 2026-09-22：文字改为打字机逐字显示；「继续」按钮去掉，推进走 Update 里的全屏点击
        // 【2026-11-28】收尾单发气泡跳过「第一击补全文、第二击才关」，点一次就消失。
        StartTyping(text);
        if (instantClose) CompleteGuideTyping();
        if (_okBtn != null) _okBtn.gameObject.SetActive(false);

        if (_bubbleText != null)
        {
            // 跟剧情对话框同款：Text 包进固定 580×150 @(0,-7) 的 RectMask2D 裁剪窗，
            // 字顶部对齐，装不下的隐藏，播完可上滑回看
            EnsureBubbleTextClip();
        }

        _holdOverlay = false;
        if (_group != null)
        {
            _group.alpha = 1f;
            _group.blocksRaycasts = true;
            _group.interactable = true;
        }
        // 【2026-11-25 修「气泡位置跳一下」】本步有目标时首帧往往量不到目标矩形，
        // 原样 Display 会先落进无目标分支居中显示、下一帧量到再跳到目标旁＝肉眼可见跳一下。
        // 这里先收起气泡，等 RefreshLayout 量到目标再显形（只改显示时机，不碰位置/尺寸算法）。
        if (_bubbleRt != null) _bubbleRt.gameObject.SetActive(target == null);

        RefreshLayout();
    }

    /// <summary>只收视觉不碰步骤状态：Drive 协程继续等完成条件，下一步 CoPoint 会重新弹气泡。</summary>
    public void Hide()
    {
        _visible = false;
        _target = null;
        _hasLastRect = false;
        _tapDone = false;
        _holdOverlay = false;
        StopTyping();

        if (_group != null)
        {
            _group.alpha = 0f;
            _group.blocksRaycasts = false;
            _group.interactable = false;
        }
        SetAllActive(_maskRt, false);
        SetAllActive(_ringRt, false);
        if (_holeRt != null) _holeRt.gameObject.SetActive(false);
        if (_bubbleRt != null) _bubbleRt.gameObject.SetActive(false);
        if (_canvas != null) _canvas.sortingOrder = SortOrder;
    }

    /// <summary>
    /// 下一帧把当前步骤气泡重新弹回（2026-10-17 加）。
    /// 用途：职业选择界面取消关闭时，把 Open() 暂收掉的「点开始冒险」气泡请回来——
    /// CoPoint 协程还在等完成条件，扳 _hiddenByStory 开关即可，文案/目标由协程局部参数恢复。
    /// </summary>
    public void NudgeReshow()
    {
        if (_drive == null || IsFinished) return;
        _hiddenByStory = true;
    }

    /// <summary>
    /// 【2026-12-17 主人拍板「引导完回到主界面不要先显示主界面再出现引导」】
    /// 剧情收幕、DialogueUI.Hide() 收掉对话窗露出主界面的**同一帧**调用：
    /// 把当前步骤气泡立刻弹回，让主界面与引导同帧出现，不再「主界面先露一帧、引导才叠上来」。
    /// 仅在 CoPoint 正因剧情让位（_hiddenByStory）时生效；目标缺失就交给 CoPoint 下帧自行重解。
    /// CoPoint 下帧醒来见 _visible 已 true，不会重复弹。
    /// </summary>
    public void ReshowNow()
    {
        if (_drive == null || IsFinished) return;
        if (!_hiddenByStory || _target == null || string.IsNullOrEmpty(_lastText)) return;
        _hiddenByStory = false;
        Show(_target, _lastText, _lastTapAdv, _lastBubbleAbove, _lastInstantClose);
    }

    bool _outroPlayed;
    // 【2026-10-22 加】收尾气泡防卡死：弹出时刻 + 剧情占屏闸取证的节流时间戳
    float _outroShownAt = -1f;
    float _gateLogAt;
    /// <summary>本次 Show 的时刻（挂屏看门狗用，2026-10-22 加）。</summary>
    float _shownAt;

    /// <summary>
    /// 收尾单发气泡（2026-10-20 主人拍板）：每日登录弹窗关掉之后才弹「教完了」夸奖，
    /// 点任意处关闭。只对**本会话刚出师**（FinishedThisSession，Drive 收场置位）的新玩家弹——
    /// 老玩家重启后 TownFlow 也会走到这里，不弹；一大会话最多弹一次（_outroPlayed）。
    /// 不走步骤驱动、不动存档游标，只借 Show/Hide 展示一层；
    /// 打字机/点两下收场复用 Update 既有逻辑（_drive==null 分支直接 Hide）。
    /// </summary>
    public void PlayOutro(string text)
    {
        if (_outroPlayed) return;
        if (_drive != null) return;        // 引导还没收完别抢屏（正常时序不会发生）
        if (!FinishedThisSession) return;  // 老玩家/异常态：收尾话跟着引导一起消失，不单独弹
        _outroPlayed = true;
        _outroShownAt = Time.unscaledTime; // 【2026-10-22 加】防卡死看门狗计时起点（Update 里 20s 强制收场）
        Debug.Log("[Guide] 收尾气泡弹出（点任意处关闭，20s 不点自动收场）");
        BeginClickPeek(300f); // 【2026-10-22 加】收尾后 5 分钟点击透视取证（见方法注释）；2026-10-24 起走统一入口
        Show(null, text, true);
    }

    /// <summary>
    /// 【2026-10-22 加】冻结取证器：收尾链跑完后的一段时间里，每次点屏都把
    /// 「这次点击的射线最顶层打到了哪个节点 / 哪层 Canvas / sort 多少」打进日志。
    /// 用途：真机「界面看着正常但点哪都没反应」时——
    ///   · 日志里 top=某个节点 → 隐形遮挡当场报名字，精准修它；
    ///   · 一条 [ClickPeek] 都没有 → Input/主线程层问题（ANR），换方向查；
    ///   · top=正常按钮但界面没反应 → EventSystem 派发层问题。
    /// 平时零开销零日志，只在取证窗口开着时工作。
    /// </summary>

    /// <summary>取证窗口截止时刻（unscaled；-1=未开）。BeginClickPeek 反复调用只顺延。</summary>
    float _peekUntil = -1f;
    bool _peekRunning;

    /// <summary>
    /// 【2026-10-24 加】点击透视取证统一入口：每日登录弹窗打开时也借用（主人报「弹窗点不动」，
    /// 此前取证只罩收尾气泡之后的时段，弹窗在屏时是盲区）。窗口内每次点屏打一条 [ClickPeek]，
    /// 隐形遮挡当场报名字。重复调用只顺延窗口，同一时刻最多一条协程在跑。
    /// </summary>
    public static void BeginClickPeek(float seconds)
    {
        var g = Ensure();
        if (g == null) return;
        g._peekUntil = Time.unscaledTime + seconds;
        if (g._peekRunning) return;
        g._peekRunning = true;
        g.StartCoroutine(g.CoClickPeek());
    }

    IEnumerator CoClickPeek()
    {
        while (Time.unscaledTime < _peekUntil)
        {
            if (ScreenTapped() && EventSystem.current != null)
            {
                var ped = new PointerEventData(EventSystem.current) { position = Input.mousePosition };
                var results = new List<RaycastResult>();
                EventSystem.current.RaycastAll(ped, results);
                if (results.Count == 0)
                {
                    var selected0 = EventSystem.current.currentSelectedGameObject;
                    Debug.Log("[ClickPeek] 本击无任何射线目标（点击没打中任何 UI）"
                              + $" selected={(selected0 != null ? selected0.name : "null")}"
                              + $" touchCount={Input.touchCount}");
                }
                else
                {
                    var r = results[0];
                    var canvas = r.gameObject.GetComponentInParent<Canvas>();
                    // currentSelected：辅助判断 EventSystem 状态是否异常（按压/选中卡在已消失节点上）
                    var selected = EventSystem.current.currentSelectedGameObject;
                    Debug.Log($"[ClickPeek] top={r.gameObject.name}"
                              + $" canvas={(canvas != null ? canvas.name : "null")}"
                              + $" sort={(canvas != null ? canvas.sortingOrder : -1)}"
                              + $" depth={r.depth}（后续命中 {results.Count - 1} 层）"
                              + $" selected={(selected != null ? selected.name : "null")}"
                              + $" touchCount={Input.touchCount}");
                }
            }
            yield return null;
        }
        _peekRunning = false;
    }

    void OnHoleClicked()
    {
        // 【2026-10-19 诊断】主人报「切出再切回点高亮位没反应」：先分清点击有没有到达洞
        Debug.Log($"[Guide] 洞点击：visible={_visible} target={(_target != null ? _target.name : "null")}");
        if (!_visible || _target == null) return;
        // 【2026-10-20 主人拍板】打字没播完时点高亮按钮＝先把全文出完，不触发目标——
        // 防止「点一下按钮就把引导对话整个跳过去」；再点一下才真正作用到目标按钮。
        if (_typing)
        {
            CompleteGuideTyping();
            return;
        }
        var btn = _target.GetComponent<Button>();
        if (btn == null) btn = _target.GetComponentInParent<Button>();
        if (btn != null && btn.interactable)
        {
            _holeTriggered = true;   // 2026-10-20：玩家已点中目标，遮罩立刻收场（见 CoPoint 循环）
            _holeHitTarget = _target;   // 2026-11-23：记下点的是哪个目标，目标换人时这个信号要作废
            btn.onClick.Invoke();
        }
    }

    void OnOkClicked()
    {
        _tapDone = true;
    }

    // ============================================================
    // 打字机 + 点任意处推进（2026-09-22）
    // ============================================================

    void StartTyping(string full)
    {
        if (_typeCo != null)
        {
            StopCoroutine(_typeCo);
            _typeCo = null;
        }
        _fullGuideText = full ?? string.Empty;
        _typing = true;
        _bubbleTypeDone = false;
        if (_bubbleScrollRect != null && _bubbleScrollRect.enabled)
        {
            _bubbleScrollRect.enabled = false; // 打字期间关掉回看，点击全部用于推进
            _bubbleText.raycastTarget = false;
        }
        if (_bubbleText != null) _bubbleText.text = string.Empty;
        _typeCo = StartCoroutine(CoType(_fullGuideText));
    }

    string _fullGuideText;

    IEnumerator CoType(string full)
    {
        if (_bubbleText == null)
        {
            _typing = false;
            yield break;
        }
        float delay = 1f / Mathf.Max(1f, TypeCharsPerSecond);
        for (int i = 1; i <= full.Length; i++)
        {
            _bubbleText.text = full.Substring(0, i);
            ScrollBubbleText();
            float t = 0f;
            while (t < delay)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
        }
        _bubbleText.text = full;
        _typing = false;
        _typeCo = null;
        _bubbleTypeDone = true;
        ScrollBubbleText();
        RefreshBubbleScrollable(); // 播完：正文溢出就放开上下滑动回看
    }

    void StopTyping()
    {
        if (_typeCo != null)
        {
            StopCoroutine(_typeCo);
            _typeCo = null;
        }
        _typing = false;
        if (_bubbleScrollRect != null && _bubbleScrollRect.enabled)
        {
            _bubbleScrollRect.enabled = false;
            if (_bubbleText != null) _bubbleText.raycastTarget = false;
        }
    }

    /// <summary>点击迅速说完：全文立刻出完但不推进（下一次点击才走推进），与剧情对话框 CompleteTyping 同款。</summary>
    void CompleteGuideTyping()
    {
        if (_typeCo != null)
        {
            StopCoroutine(_typeCo);
            _typeCo = null;
        }
        _typing = false;
        _bubbleTypeDone = true;
        if (_bubbleText != null) _bubbleText.text = _fullGuideText;
        ScrollBubbleText();
        RefreshBubbleScrollable(); // 出完：正文溢出才放开上下滑动回看
    }

    // ============================================================
    // 正文裁剪 + 上滑回看（2026-10-16 主人拍板：跟剧情对话框 DialogueUI 同款）
    // 气泡尺寸 / text 内边距都不动：Text 包进 RectMask2D 裁剪窗，
    // 字顶部对齐，装不下的隐藏；打字时贴底滚，播完溢出才放开上下拖回看。
    // ============================================================

    void EnsureBubbleTextClip()
    {
        if (_bubbleText == null || _bubbleTextClip != null) return;
        var src = _bubbleText.rectTransform;
        if (src.parent != null && src.parent.GetComponent<RectMask2D>() != null)
        {
            _bubbleTextClip = src.parent as RectTransform;
            PrepareBubbleTextForClip();
            return;
        }
        var go = new GameObject("TextClip", typeof(RectTransform), typeof(RectMask2D));
        go.transform.SetParent(src.parent, false);
        _bubbleTextClip = go.GetComponent<RectTransform>();
        // 【2026-10-16 主人给参】裁剪窗固定 580×150、中心 (0, -7)，不再拉伸继承气泡
        _bubbleTextClip.anchorMin = new Vector2(0.5f, 0.5f);
        _bubbleTextClip.anchorMax = new Vector2(0.5f, 0.5f);
        _bubbleTextClip.pivot = new Vector2(0.5f, 0.5f);
        _bubbleTextClip.anchoredPosition = new Vector2(0f, -7f);
        _bubbleTextClip.sizeDelta = new Vector2(580f, 150f);
        _bubbleTextClip.SetSiblingIndex(src.GetSiblingIndex());
        _bubbleText.transform.SetParent(_bubbleTextClip, false);
        PrepareBubbleTextForClip();
    }

    void PrepareBubbleTextForClip()
    {
        if (_bubbleText == null || _bubbleTextClip == null) return;
        _bubbleText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _bubbleText.verticalOverflow = VerticalWrapMode.Overflow;
        _bubbleText.resizeTextForBestFit = false;
        var rt = _bubbleText.rectTransform;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = Vector2.zero;
        float h = Mathf.Max(1f, _bubbleTextClip.rect.height);
        rt.sizeDelta = new Vector2(0f, h);
    }

    void ScrollBubbleText()
    {
        EnsureBubbleTextClip();
        if (_bubbleText == null || _bubbleTextClip == null) return;
        float viewH = Mathf.Max(1f, _bubbleTextClip.rect.height);
        float pref = Mathf.Max(viewH, _bubbleText.preferredHeight);
        var rt = _bubbleText.rectTransform;
        rt.sizeDelta = new Vector2(0f, pref);
        // 手动回看模式下位置交给 ScrollRect 拖拽，这里不再抢
        if (_bubbleScrollRect != null && _bubbleScrollRect.enabled) return;
        float overflow = pref - viewH;
        rt.anchoredPosition = overflow > 1f ? new Vector2(0f, overflow) : Vector2.zero;
    }

    void RefreshBubbleScrollable()
    {
        EnsureBubbleTextClip();
        if (_bubbleTextClip == null || _bubbleText == null) return;
        if (_bubbleScrollRect == null)
        {
            var sr = _bubbleTextClip.gameObject.AddComponent<ScrollRect>();
            sr.content = _bubbleText.rectTransform;
            sr.viewport = _bubbleTextClip;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.inertia = true;
            sr.scrollSensitivity = 24f;
            sr.enabled = false;
            _bubbleScrollRect = sr;
        }
        bool overflow = _bubbleText.preferredHeight > _bubbleTextClip.rect.height + 1f;
        bool on = _bubbleTypeDone && overflow;
        if (_bubbleScrollRect.enabled != on)
            _bubbleScrollRect.enabled = on;
        _bubbleText.raycastTarget = on; // 回看时正文接拖拽手势；平时不挡全屏点击推进
        if (on)
            _bubbleScrollRect.verticalNormalizedPosition = 0f; // 贴底停在最新内容
    }

    static bool ScreenTapped()
    {
        if (Input.GetMouseButtonDown(0)) return true;
        if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began) return true;
        return false;
    }

    /// <summary>
    /// 【2026-10-22 加】遮罩泄漏检测：引导已隐藏（_visible=false）时，遮罩条/选中圈/洞
    /// 任何一个还活着、或 CanvasGroup 还在挡射线，都算泄漏（吃点击但看不见）。
    /// </summary>
    bool IsAnyBlockerActive()
    {
        if (_group != null && _group.blocksRaycasts) return true;
        if (_holeRt != null && _holeRt.gameObject.activeSelf) return true;
        for (int i = 0; i < _maskRt.Length; i++)
            if (_maskRt[i] != null && _maskRt[i].gameObject.activeSelf) return true;
        for (int i = 0; i < _ringRt.Length; i++)
            if (_ringRt[i] != null && _ringRt[i].gameObject.activeSelf) return true;
        return false;
    }

    /// <summary>
    /// 【2026-10-22 加】遮罩泄漏强制收场：全部收掉 + 报错快照（泄漏路径实锤，回传 logcat 定位）。
    /// 收完本帧起 IsAnyBlockerActive 变 false，不会重复报。
    /// </summary>
    void ForceClearAllBlockers()
    {
        Debug.LogError(
            "[Guide] 遮罩泄漏：引导已隐藏但 MaskTop 等遮挡物还在吃点击（真机「界面正常点哪都没反应」的直接原因），已强制收场。快照："
            + $"stepIndex={_stepIndex} driveNull={_drive == null} tapAdv={_tapAdv}"
            + $" outShownAt={_outroShownAt:F1} now={Time.unscaledTime:F1}"
            + "（此日志＝泄漏路径实锤，请回传完整 logcat 定位是哪条路径漏收）");
        if (_group != null)
        {
            _group.alpha = 0f;
            _group.blocksRaycasts = false;
            _group.interactable = false;
        }
        SetAllActive(_maskRt, false);
        SetAllActive(_ringRt, false);
        if (_holeRt != null) _holeRt.gameObject.SetActive(false);
        if (_bubbleRt != null) _bubbleRt.gameObject.SetActive(false);
        StopTyping();
    }

    void Update()
    {
        if (!_visible)
        {
            // 【2026-10-22 加】遮罩泄漏自愈：Hide 之后任何遮罩条/洞/选中圈还活着＝有路径漏收。
            // 真机「界面正常点哪都没反应」实锤＝MaskTop（FirstRunGuideRoot 620）全屏吃射线
            // （2026-10-22 logcat 34 连击全部命中 MaskTop）。这里强制收干净并报错留证，
            // 玩家立刻解冻；泄漏路径凭这条 Error 的快照再做精准修。
            if (IsAnyBlockerActive()) ForceClearAllBlockers();
            return;
        }
        // 场景已经切走（点了开始冒险等）：立刻收掉遮罩，别把战斗 Loading 盖住
        if (!GameSceneGate.IsTown)
        {
            Hide();
            return;
        }

        // 【2026-10-22 加】挂屏看门狗：任何一次 Show 的合法最长寿命是 60s（CoPoint 超时上限），
        // 超过 90s 还挂着＝状态机已经卡死（真机复现：引导收尾后 MaskTop 挂屏、点哪都没反应）。
        // 强制收场放行 + 全量状态快照，绝不永久锁屏。
        if (Time.unscaledTime - _shownAt > 90f)
        {
            Debug.LogError(
                "[Guide] 气泡挂屏超过 90 秒未完成，强制收场。快照："
                + $"stepIndex={_stepIndex} driveNull={_drive == null} tapAdv={_tapAdv} typing={_typing}"
                + $" target={(_target != null ? _target.name : "null")}"
                + $" StoryDirector.IsPlaying={(StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying)}"
                + $" DialogueUI.IsVisible={(DialogueUI.Instance != null && DialogueUI.Instance.IsVisible)}"
                + "（此日志＝卡死根因实锤，请回传完整 logcat）");
            Hide();
            return;
        }

        // 2026-09-22：点任意处进入下一步（只对原本用「继续」按钮的步骤生效）。
        // 【2026-10-20 主人拍板】打字机没播完时点一下＝全文立刻出完（不推进），
        // 再点一下才推进/关闭——与剧情对话框同款手感，不再「点了没反应」。
        // 【2026-10-14】剧情/对话在播时不吃点击：玩家点的是剧情推进，不该顺带推掉引导步骤。
        if (_tapAdv && ScreenTapped())
        {
            if (StoryBusy())
            {
                // 【2026-10-22 加】手机端「收尾气泡点不掉、全屏卡死」实锤取证：
                // 气泡在屏、玩家点了、但被剧情占屏闸吞掉——是谁卡成 StoryBusy，一击即中。
                if (Time.unscaledTime - _gateLogAt > 1f)
                {
                    _gateLogAt = Time.unscaledTime;
                    Debug.LogError(
                        "[Guide] 气泡在屏但点击被剧情占屏闸吞掉："
                        + $"StoryDirector.IsPlaying={(StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying)} "
                        + $"DialogueUI.IsVisible={(DialogueUI.Instance != null && DialogueUI.Instance.IsVisible)} "
                        + $"driveNull={_drive == null}（此日志＝卡死根因实锤，请把整段 logcat 交回）");
                }
            }
            else if (DailyLoginUI.PopupVisible)
            {
                // 【2026-10-22 修】脏档边缘态：引导游标<Done 但 TutorialDone=true 的存量档，
                // 每日登录弹窗(900) 盖着引导(620)——这里的点击检测是裸输入，会把玩家点弹窗的
                // 手误判成「推进引导」。弹窗开着＝点击归弹窗，引导不推进不收场（超时/看门狗仍兜底）。
            }
            else if (_typing) CompleteGuideTyping();         // 第一击：全文出完，不推进
            else if (_drive != null) _tapDone = true;        // 第二击：才推进/关闭（步骤内由 CoPoint 消费）
            else { Hide(); return; }                         // 收尾单发气泡（PlayOutro）：点任意处直接关闭
            // 【2026-10-22 修·点快了卡引导根因】上面 Hide 后必须 return：
            // 原先 fall-through 到 RefreshLayout，无目标分支 :1413 会用残留的 _tapAdv=true
            // 把 blocksRaycasts 重新打开 → alpha=0 的隐形全屏吃点击＝「点哪都没反应」卡死态
            // （2026-10-22 10:06 logcat 泄漏 Error 实锤：outShownAt 后 0.9s 触发自愈）。
        }

        // 【2026-10-22 加】收尾气泡防卡死底线：它是纯展示层（点任意处关闭），正常一击即收；
        // 真机上出现过「气泡挂屏、点哪都不消」的冻结（2026-10-22 主人截图实锤）。
        // 挂超过 20s 就强制收场放行玩家，同时留下取证据日志定位根因——只对收尾单发气泡生效
        // （_drive==null），正常步骤气泡仍由 CoPoint 自己的超时与点击链路管理，行为不变。
        if (_tapAdv && _drive == null && _outroShownAt > 0f
            && Time.unscaledTime - _outroShownAt > 20f)
        {
            Debug.LogWarning(
                "[Guide] 收尾气泡 20 秒没被点掉，强制收场放行（防卡死底线）。"
                + $"快照：StoryDirector.IsPlaying={(StoryDirector.Instance != null && StoryDirector.Instance.IsPlaying)} "
                + $"DialogueUI.IsVisible={(DialogueUI.Instance != null && DialogueUI.Instance.IsVisible)}");
            Hide();
            // 【2026-10-22 补】必须 return：Hide 后 fall-through 到 RefreshLayout 会把 MaskTop
            // 重新激活（同「点快了卡引导根因」，:1366 那处已修），下一帧误触发泄漏自愈打 Error。
            return;
        }

        RefreshLayout();
        PulseRing();
    }

    void PulseRing()
    {
        float a = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6.283185f * RingPulseHz));
        for (int i = 0; i < _ring.Length; i++)
        {
            if (_ring[i] == null) continue;
            _ring[i].color = new Color(RingColor.r, RingColor.g, RingColor.b, a);
        }
    }

    void RefreshLayout()
    {
        var root = transform as RectTransform;
        if (root == null) return;
        if (root.rect.width <= 0f || root.rect.height <= 0f) return;

        float minX, maxX, minY, maxY;
        bool measured = TryMeasure(out minX, out maxX, out minY, out maxY);
        if (measured)
        {
            _lastRect = new Vector4(minX, maxX, minY, maxY);
            _hasLastRect = true;
        }
        else if (_hasLastRect)
        {
            minX = _lastRect.x;
            maxX = _lastRect.y;
            minY = _lastRect.z;
            maxY = _lastRect.w;
        }

        if (!measured && !_hasLastRect)
        {
            // 没有目标（欢迎步骤）：全屏半透明遮罩 + 居中气泡
            SetAllActive(_ringRt, false);
            if (_holeRt != null) _holeRt.gameObject.SetActive(false);
            SetAllActive(_maskRt, false);
            PlaceStrip(_maskRt[0], root.rect.xMin, root.rect.xMax, root.rect.yMin, root.rect.yMax);
            // 【2026-10-19 修复】需要点目标的步骤落到无目标分支时，遮罩不再挡点击：
            // 原先「全屏遮罩+无洞+blocksRaycasts」= 全屏锁点，玩家连底栏都点不了 → 卡死态。
            // tapToAdvance 步骤（欢迎/收尾）保持原样，靠全屏点击推进。
            // 【2026-10-22 修】隐藏态不允许借 RefreshLayout 复活吃点击（保险 1/2）
            // 【2026-11-26 更正】天赋步让位期间遮罩射线不再关（要挡整页节点），只压洞射线防复活。
            if (_group != null) _group.blocksRaycasts = _visible && _tapAdv;
            if (_holeImg != null) _holeImg.raycastTarget = !_holdOverlay;
            PlaceBubbleCenter(root);
            return;
        }
        // 有目标（或沿用上次量到的矩形）：恢复遮罩挡点击（Show 里设过 true，这里兜底还原）
        // 【2026-10-22 修】隐藏态不允许借 RefreshLayout 复活吃点击（保险 2/2）
        // 【2026-11-26 更正】天赋步让位期间遮罩四条射线保持 true（挡住洞外所有天赋节点）；
        // 只压洞射线（raycastTarget=false），点洞区域穿透到卡；Show/Hide 复位防泄漏。
        if (_group != null) _group.blocksRaycasts = _visible;
        if (_holeImg != null) _holeImg.raycastTarget = !_holdOverlay && _visible;

        float pad = TargetPad;
        float x0 = minX - pad;
        float x1 = maxX + pad;
        float y0 = minY - pad;
        float y1 = maxY + pad;
        // 【2026-11-26 主人拍板】天赋步点中节点后气泡卡弹在节点正上方。洞**只贴合卡本身**（不是节点+卡的竖长条）：
        // 洞外（含所有天赋节点）全被遮罩四条挡住 → 只能解锁第一个；洞内只有卡、洞射线关 → 点解锁按钮穿到卡。
        // 口径与 TalentUI.BubbleCard 同源：卡 340×400 ×0.75、卡底距节点顶 8px、卡心=节点顶+8+半高。
        if (_holdOverlay)
        {
            const float cardHalfW = 340f * 0.75f * 0.5f;   // ≈127.5
            const float cardHalfH = 400f * 0.75f * 0.5f;   // =150
            const float cardGap = 8f;
            float cx = (minX + maxX) * 0.5f;
            float cardCy = maxY + cardGap + cardHalfH;
            x0 = cx - cardHalfW - pad;
            x1 = cx + cardHalfW + pad;
            y0 = cardCy - cardHalfH - pad;
            y1 = cardCy + cardHalfH + pad;
        }
        float left = root.rect.xMin;
        float right = root.rect.xMax;
        float bot = root.rect.yMin;
        float top = root.rect.yMax;

        // 遮罩：四条留出中间的洞
        PlaceStrip(_maskRt[0], left, right, y1, top);
        PlaceStrip(_maskRt[1], left, right, bot, y0);
        PlaceStrip(_maskRt[2], left, x0, y0, y1);
        PlaceStrip(_maskRt[3], x1, right, y0, y1);

        // 高亮圈：抠在洞口边上
        PlaceStrip(_ringRt[0], x0 - RingWidth, x1 + RingWidth, y1, y1 + RingWidth);
        PlaceStrip(_ringRt[1], x0 - RingWidth, x1 + RingWidth, y0 - RingWidth, y0);
        PlaceStrip(_ringRt[2], x0 - RingWidth, x0, y0, y1);
        PlaceStrip(_ringRt[3], x1, x1 + RingWidth, y0, y1);

        // 洞：点它＝点目标控件
        PlaceStrip(_holeRt, x0, x1, y0, y1);
        if (_holeRt != null && !measured) _holeRt.gameObject.SetActive(false);

        if (!measured) SetAllActive(_ringRt, false);

        PlaceBubbleNearTarget(root, y0, y1);
        // 【2026-11-25】目标矩形已量到，补显形（与 Show 的首帧收起配对）。
        // 【2026-11-26】天赋步点中节点后 _holdOverlay 期间不再显形：气泡框会挡住弹出的气泡卡。
        if (_bubbleRt != null && !_bubbleRt.gameObject.activeSelf && !_holdOverlay)
            _bubbleRt.gameObject.SetActive(true);
    }

    bool TryMeasure(out float minX, out float maxX, out float minY, out float maxY)
    {
        if (Measure(out minX, out maxX, out minY, out maxY)) return true;
        if (_target != null)
        {
            // 目标节点常被整体重建，那一帧 LayoutGroup 还没回流，强刷一次再量
            LayoutRebuilder.ForceRebuildLayoutImmediate(_target);
            return Measure(out minX, out maxX, out minY, out maxY);
        }
        return false;
    }

    /// <summary>测量诊断只打一次（瘦屏引导圈偏位排查用：把真机上的画布/相机口径发回来定位）。</summary>
    static bool _measureDiagLogged;

    bool Measure(out float minX, out float maxX, out float minY, out float maxY)
    {
        minX = maxX = minY = maxY = 0f;
        var root = transform as RectTransform;
        if (root == null || _target == null) return false;
        if (!IsVisibleHierarchy(_target.gameObject)) return false;

        // 2026-10-23 主人报「引导让点击的位置也偏了」：
        // 反变换（屏幕→引导根本地）必须用「真正渲染引导根的那个画布」的相机 ——
        // 引导根自带画布用其 worldCamera；嵌在宿主页里没有自己的画布时用宿主画布的 worldCamera；
        // Overlay 画布传 null（API 走覆盖分支）。旧逻辑兜底 ResolveUiCamera()（=Camera.main），
        // 它和引导/目标画布实际渲染相机不同时，两次坐标换算走不同投影，瘦屏/异形屏上引导圈会错位。
        var followCanvas = _target.GetComponentInParent<Canvas>();
        Camera followCam = followCanvas != null
            ? (followCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : followCanvas.worldCamera)
            : null;
        Canvas hostCanvas = _canvas != null ? _canvas : GetComponentInParent<Canvas>();
        Camera hintCam;
        if (hostCanvas == null)
            hintCam = UICanvasSetup.ResolveUiCamera();
        else if (hostCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
            hintCam = null;   // 覆盖画布：null 才是它真实的屏幕映射
        else
            hintCam = hostCanvas.worldCamera != null && hostCanvas.worldCamera.isActiveAndEnabled
                ? hostCanvas.worldCamera
                : UICanvasSetup.ResolveUiCamera();
        if (followCam == null && followCanvas != null
            && followCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            followCam = hintCam;   // 目标画布是 SSC 但没绑相机：退回引导侧相机，总比 null 强
        if (followCam == null && hintCam == null && followCanvas != null
            && followCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            return false;

        var corners = new Vector3[4];
        _target.GetWorldCorners(corners);
        minX = minY = float.MaxValue;
        maxX = maxY = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(followCam, corners[i]);
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, hintCam, out local))
                return false;
            minX = Mathf.Min(minX, local.x);
            maxX = Mathf.Max(maxX, local.x);
            minY = Mathf.Min(minY, local.y);
            maxY = Mathf.Max(maxY, local.y);
        }
        if (!_measureDiagLogged)
        {
            _measureDiagLogged = true;
            Debug.Log($"[FirstRunGuide] 测量诊断 target={_target.name} " +
                      $"follow=({followCanvas?.name},{followCanvas?.renderMode},{(followCam != null ? followCam.name : "null")}) " +
                      $"host=({hostCanvas?.name},{hostCanvas?.renderMode},{(hintCam != null ? hintCam.name : "null")}) " +
                      $"rootRect={root.rect} hole=({minX:F0},{minY:F0})-({maxX:F0},{maxY:F0}) " +
                      $"screen={Screen.width}x{Screen.height}");
        }
        return maxX > minX && maxY > minY;
    }

    void PlaceBubbleCenter(RectTransform root)
    {
        if (_bubbleRt == null) return;
        SizeBubble(root);
        // 【2026-10-29 主人拍板】只调主界面（城镇大厅）的引导气泡：0.18→0.32。
        // 本气泡只在主界面出现（CanRun 要求 IsTown+大厅可见；PlayOutro 也在主界面收尾链弹）。
        // 0.32 = TutorialHintUI 无目标横幅的既有高度（对齐参照，TutorialHintUI 未改动）；
        // 战斗/结算界面的横幅、贴目标的气泡（PlaceBubbleNearTarget）均不在本次范围，原样不动。
        _bubbleRt.anchoredPosition = new Vector2(0f, root.rect.height * 0.32f);
    }

    /// <summary>气泡贴着目标放：优先下方，下方塞不下就翻到上方，最后夹在屏幕内。</summary>
    void PlaceBubbleNearTarget(RectTransform root, float holeMinY, float holeMaxY)
    {
        if (_bubbleRt == null) return;
        SizeBubble(root);

        const float gap = 20f;
        float half = BubbleHeight * 0.5f;
        float y;
        if (_bubbleAboveOnce)
            y = holeMaxY + gap + half;   // 【2026-11-24】天赋节点步：气泡摆到节点上方
        else
        {
            y = holeMinY - gap - half;
            if (y - half < root.rect.yMin + 8f)
                y = holeMaxY + gap + half;
        }
        y = Mathf.Clamp(y, root.rect.yMin + half + 8f, root.rect.yMax - half - 8f);
        _bubbleRt.anchoredPosition = new Vector2(0f, y);
    }

    void SizeBubble(RectTransform root)
    {
        if (_bubbleRt == null) return;
        _bubbleRt.sizeDelta = new Vector2(Mathf.Max(280f, root.rect.width - BubbleSideInset * 2f), BubbleHeight);
    }

    // ============================================================
    // UI 小工具
    // ============================================================

    static void SetAllActive(RectTransform[] arr, bool on)
    {
        if (arr == null) return;
        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] != null) arr[i].gameObject.SetActive(on);
        }
    }

    static void PlaceStrip(RectTransform rt, float xmin, float xmax, float ymin, float ymax)
    {
        if (rt == null) return;
        float w = Mathf.Max(0f, xmax - xmin);
        float h = Mathf.Max(0f, ymax - ymin);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2((xmin + xmax) * 0.5f, (ymin + ymax) * 0.5f);
        rt.sizeDelta = new Vector2(w, h);
        rt.gameObject.SetActive(w > 0.5f && h > 0.5f);
    }

    static void Stretch(RectTransform rt)
    {
        if (rt == null) return;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    static Image NewImage(Transform parent, string name, Color color)
    {
        // 2026-10-28 收敛：实现已统一到 UiFind/UiFactory 唯一真源，此处保留私有签名以免动调用点
        return UiFactory.NewImage(parent, name, color);
    }

    static Text NewText(Transform parent, string name, string content, int size, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.text = content;
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.font = GameFonts.GetChinese();
        if (t.font == null) t.font = GameFonts.GetDefault();
        return t;
    }
}
