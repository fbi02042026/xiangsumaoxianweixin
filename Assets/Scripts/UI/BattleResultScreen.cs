using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 战斗结果界面（预制体版，2026-10-24 主人拍板「接下代码还有自适应」）：
/// 战斗结束弹出「胜利 / 失败」大画面 + 特效，淡入弹出 → 停留 → 淡出 → 回调后续流程；
/// 期间<b>点击任意处可跳过</b>（主人拍板：「弹出界面后点击任意地方关闭界面并返回到冒险界面」——
/// 跳过的是演出，后续流程照旧：普通关胜利→回冒险页；阵亡→遗产结算）。
///
/// <para>预制体：<c>Resources/Prefabs/Battle/战斗结果</c>（主人手工搭：根节点自带
/// ScreenSpaceCamera Canvas + GraphicRaycaster（铁律 10）+ CanvasScaler 720×1280；
/// Root → Panel(620×560) → 胜利/失败(各 600×462，图 + Button + 世界空间粒子子树)；
/// Root → Dim 全屏遮罩。两个胜负节点由本类按胜负切显隐）。</para>
///
/// <para>【2026-10-25 主人拍板 · 胜利流程改版】主人在胜利节点里手摆了奖励区：
/// 胜利 → Panel(带 CanvasGroup，内含 装饰 / ConfirmBtn / CellTemplate[Icon+Label])。
/// 新时间轴：先弹出胜利节点（中部）→ 上移到预制体拍板位（≈250，读预制体值不写死）
/// → 奖励 Panel 的 CanvasGroup 从 0 淡到 1（拍板：默认是 0，prefab 里是 1 由运行时压 0）
/// → 等玩家点【确定】或点任意处跳过 → onDone（既有链：结算 → 回冒险界面）。
/// 宝箱奖励已在结算链自动入账，界面只负责展示（「打完自动领取宝箱后的奖励」，无宝箱点击步）。</para>
///
/// <para>【2026-10-26 主人拍板 · 分享钮改版】奖励区分享钮整体居中收紧在面板内（旧版 x=-373
/// 在面板外整只出屏）；钮图换主人给的 <c>Art/UI/分享/分享按钮</c>（路径加载）；钮下加一行
/// 「分享获得100钻 每日一次」（钻数直引 SHARE_REWARD_DIAMOND）；奖励面板加宽 500→620。
/// 动效检查：unscaled 帧步长封顶（切后台/分享面板返回首帧跳变）。</para>
///
/// <para>【2026-10-29 主人拍板 · 分享钮 v4（预制体手摆版）】主人在预制体里手摆好分享区：
/// 奖励 Panel 下「分享按钮」（Image+Button+子Text「分享」，图主人已拖好）与确定钮并排
///（确定左 x=-118 / 分享右 x=129），胜利节点下另摆「分享」说明文字（「分享获得100钻石，每日一次」）。
/// 代码改绑预制体节点，不再运行时克隆/建提示行（v3 克隆方案整段废弃）。
/// 排版口径：可分享（非引导局 且 今日未领）＝主人摆的排版原样；分享过后（今日已领，含本次点分享
/// 领奖回来，由 ShareService.ShareRewardGranted 事件驱动）＝隐藏分享按钮与说明、确定钮 x 归中。
/// 引导局沿用「没有分享按钮」口径（2026-10-27 拍板）。</para>
///
/// <para>【2026-10-29 主人拍板 · 分享钮 v3 + 动效节奏】分享钮换主人指定的
/// <c>Art/UI/分享/分享按钮1</c>（普通蓝底金边按钮图 247×68，无自带文字 → 克隆来的 Text 保留写
/// 「分享」），尺寸照抄确定钮（同 sizeDelta × 0.6 缩放 = 差不多大）；与【确定】并排成居中双钮行
/// （分享左、确定右，各移 SharePairOffsetX，y 不动）——不再占奖励行下方居中位，10-26 的奖励行
/// +46 上抬随之作废、回模板基线。提示行改摆按钮行上方（装饰条与按钮行之间）。
/// 胜利时间轴加停顿：弹出胜利图 → 停 0.7s → 上移 → 奖励 Panel 淡入（主人原话「先出来胜利图片
/// 有个停顿在上移出现物品框」）。奖励为空的根因在 BattleManager：GoldGained 只在局末快照才填，
/// 普通关通关链路在 Show 前提前拷一次（见 FinishStageAfterPortalReached）。</para>
///
/// <para>接入（统一门，2026-10-24 主人拍板「正式关卡/支线/活动副本都走」；引导撤离
/// 2026-10-28 主人拍板也走）：<br/>
/// · 胜利：<see cref="BattleManager.FinishStageAfterPortalReached"/> 里 <c>Mode.UsesBattleResultScreen</c> 门；<br/>
/// · 失败：<see cref="BattleManager.OnHeroDead"/> 同一道门。<br/>
/// · 引导撤离/引导通关收尾：<see cref="BattleManager.TriggerTutorialEvacuateWithSettlement"/>
///   直呼 Show(victory)（引导局分享钮不建，见 SetupRewardPanel 分流）。<br/>
/// 无限裂隙（每层通关即有累计奖励）直接走自己的结算续层链；引导局阵亡重进战斗不播；
/// 终章追查关不播（通关接揭底剧情，保持节奏）。</para>
///
/// <para>铁律合规：29/30 + AGENTS §2.3 —— 预制体与图都走路径加载，零 guid 依赖
/// （预制体 meta 与图的 meta 都是团结 56 字符标识，不扫不修）；大图按路径<b>主动设图</b>
/// （预制体 m_Sprite 引用断，这是需求不是兜底）；32 —— 不写任何 sizeDelta /
/// anchoredPosition.x / Image.type，动效只动 localScale / CanvasGroup.alpha / 纵向 y（上移拍板位），
/// 用完即毁。</para>
/// </summary>
public static class BattleResultScreen
{
    /// <summary>预制体路径 —— 与预制体实际位置必须同值，改一边忘另一边 = 运行时加载不到。</summary>
    public const string PrefabPath = "Prefabs/Battle/战斗结果";

    /// <summary>当前活动的失败选择窗（2026-10-25 广告版新增）：广告异步回调成功后
    /// ForceCloseChoice 凭它收窗；窗销毁时由 UI 侧清空。非选择模式（胜利/失败直出）不占位。</summary>
    internal static BattleResultScreenUI _activeChoice;

    /// <summary>
    /// 弹出战斗结果界面。onDone 在界面销毁后回调（后续流程如回城/结算放这里）。
    /// 【2026-10-25 主人拍板】胜利新流程见类头注释：奖励格数据源 = stats（本局 BattleRunStats），
    /// 调用方（FinishStageAfterPortalReached）传 RunStats；失败路（Death 遗产结算）传 null 不上格。
    /// 非战斗场景 / 预制体缺失 → 不弹，直接走 onDone（缺真值不卡流程，铁律 14）。
    /// 【2026-10-29 竞技场】battleSceneOnly=false 允许城镇场景调用（竞技场结算没有战斗场景）；
    /// 默认 true，原战斗流程调用方零改动。
    /// 【2026-10-30 竞技场真战斗】extraCells = 调用方组装好的追加奖励格（默认 null = 原行为零改动）：
    /// 竞技场胜利传 [积分格]（图标 +「+N」），拼在 stats 格之后展示；失败路不传，界面零改动（失败只有图）。
    /// 【2026-10-31 主人报「失败我没点自己就消失回城了」】holdUntilTap = 失败界面不自动收，
    /// 停 1.2s 后改为等玩家点击任意处（点一下才淡出走 onDone）——竞技场失败专用
    /// （普通关失败停留自动收的老口径不变，调用方不传 = 零改动）。
    /// 【2026-11-12 主人拍板「战斗结果界面加下一关」】onNextStage = 界面销毁后直进下一关回调；
    /// onNextStageGuard = 点【下一关】时的守卫（false = 拦下不收窗，守卫侧弹体力不足购买弹窗）；
    /// onRewardsShown = 奖励 Panel 淡入完成后回调（主人拍板「奖励展示完再弹升级窗」）。
    /// 三参全默认 null，原调用方零改动；只有主线 Normal 同章有下一关才传（章末/其它模式不传）。
    /// 【2026-12-22 主人拍板】nextUnlockText = 胜利界面「下一关/第几关解锁什么」预告（null = 不显示）；
    /// 真源 = FeatureUnlock.NextUnlockedPreviewText，本类只负责画。
    /// </summary>
    public static void Show(bool victory, BattleRunStats stats, Action onDone, bool battleSceneOnly = true,
        List<SettlementRewardCell> extraCells = null, bool holdUntilTap = false,
        Action onNextStage = null, Func<bool> onNextStageGuard = null, Action onRewardsShown = null,
        string unlockText = null, string nextUnlockText = null)
    {
        if (!Application.isPlaying || (battleSceneOnly && !GameSceneGate.IsBattle))
        {
            onDone?.Invoke();
            return;
        }

        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[BattleResultScreen] 找不到预制体 Resources/{PrefabPath}，本局不播结果界面");
            onDone?.Invoke();
            return;
        }

        // 【2026-10-24 编译修复】Object 因 using System + using UnityEngine 双引用产生歧义（CS0104），
        // 显式限定 UnityEngine.Object；本类非 MonoBehaviour，不能裸调 Instantiate。
        var go = UnityEngine.Object.Instantiate(prefab);
        var ui = go.GetComponent<BattleResultScreenUI>() ?? go.AddComponent<BattleResultScreenUI>();
        ui.Play(victory, stats, onDone, extraCells, holdUntilTap, onNextStage, onNextStageGuard, onRewardsShown,
            unlockText, nextUnlockText);
    }

    /// <summary>
    /// 失败选择界面（2026-10-24 主人拍板「失败界面加复活和返回，复活先扣钻石」）：
    /// 弹出「失败」画面后<b>不自动收</b>，等玩家二选一 ——
    /// 【复活（X钻）】→ onRevive() 扣钻复活；返回 false（钻石不足，toast 已提示）则界面停留可再点；
    /// 【返回】→ onGiveUp()（死亡收尾 → 遗产结算）。
    /// 选择模式下 Dim 与失败大图不接「点击任意处跳过」（防误触放弃）；胜利界面照旧走 <see cref="Show"/>。
    /// </summary>
    /// <param name="useAdIcon">
    /// true = 确认钮贴广告图（广告档）。【2026-11-02】原来靠 <paramref name="reviveLabel"/> 非空来判定，
    /// 只要有自定义文案就贴广告图 —— 改成显式传参，避免以后加文案档位时误贴。
    /// </param>
    public static void ShowFailureChoice(int revivePrice, Func<bool> onRevive, Action onGiveUp,
        string reviveLabel = null, bool useAdIcon = false)
    {
        if (!Application.isPlaying || !GameSceneGate.IsBattle)
        {
            onGiveUp?.Invoke();
            return;
        }
        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[BattleResultScreen] 找不到预制体 Resources/{PrefabPath}，跳过复活选择直接死亡收尾");
            onGiveUp?.Invoke();
            return;
        }
        var go = UnityEngine.Object.Instantiate(prefab);
        var ui = go.GetComponent<BattleResultScreenUI>() ?? go.AddComponent<BattleResultScreenUI>();
        ui.PlayChoice(revivePrice, onRevive, onGiveUp, reviveLabel, useAdIcon);
    }

    /// <summary>
    /// 竞技场失败界面（2026-10-31 主人拍板「竞技场没有复活 胜利有返回和分享 失败只有返回」）：
    /// 失败图 + 主人手摆的【取消】钮（文本「返回」）一个出口；【确定】（复活钮）整颗隐藏，
    /// 不接 Dim / 败图「点击任意处跳过」（旧 holdUntilTap 点任意处回城口径作废，只有点返回才走）。
    /// onReturn 在界面销毁后回调（toast 扣分 + 回城链放这里）。
    /// </summary>
    public static void ShowArenaFailure(Action onReturn)
    {
        if (!Application.isPlaying || !GameSceneGate.IsBattle)
        {
            onReturn?.Invoke();
            return;
        }
        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[BattleResultScreen] 找不到预制体 Resources/{PrefabPath}，竞技场失败界面不播直接收尾");
            onReturn?.Invoke();
            return;
        }
        var go = UnityEngine.Object.Instantiate(prefab);
        var ui = go.GetComponent<BattleResultScreenUI>() ?? go.AddComponent<BattleResultScreenUI>();
        ui.PlayArenaFailure(onReturn);
    }

    /// <summary>
    /// 外部强制收窗（复活成功分支）：广告是异步回调，RewardedAdBridge 核验通过后由
    /// BattleManager 调用 —— 等效「玩家点了复活钮成功」的收尾（淡出、不触发 onGiveUp）。
    /// 当前无活动选择窗时静默跳过（不给战斗流程兜底，只是没有窗可收）。
    /// </summary>
    public static void ForceCloseChoice()
    {
        if (_activeChoice != null)
            _activeChoice.ForceCloseReviveChosen();
    }
}

/// <summary>结果界面驱动（协程宿主：摆节点 + 接线 + 时间轴；结束自毁）。</summary>
public partial class BattleResultScreenUI : MonoBehaviour
{
    // 【2026-10-24 编译修复】以下常量原写在 BattleResultScreen（私有），唯一使用方是本类
    // → CS0103（InDur/HoldDur/OutDur/SkipOutDur/ArtDir 找不到）。按「同一语义只留一个出口」
    // 搬到唯一消费方，不改任何数值。    /// <summary>胜利/失败大图资源目录（按路径设图）。</summary>
    const string ArtDir = "UI/Art/battle/战斗结果/";
    /// <summary>淡入/弹出时长（秒）。</summary>
    const float InDur = 0.28f;
    /// <summary>停留时长（秒）。</summary>
    const float HoldDur = 1.2f;
    /// <summary>正常淡出时长（秒）。</summary>
    const float OutDur = 0.3f;
    /// <summary>点击跳过的淡出时长（秒）——跳过要利落，比正常淡出短。</summary>
    const float SkipOutDur = 0.12f;
    /// <summary>【2026-10-25 主人拍板】胜利节点从弹出到上移到位的时长（秒）。</summary>
    const float MoveUpDur = 0.35f;
    /// <summary>【2026-10-29 主人拍板「先出来胜利图片有个停顿再上移」】胜利图弹出后的停顿（秒）。
    /// 【2026-10-31 主人拍板「1秒后再出现奖励框」】0.7 → 1.0。</summary>
    const float VictoryHoldDur = 1.0f;
    /// <summary>【2026-10-31 主人拍板「从小放大再回原来大小的动效 可以快点」】段一弹出曲线参数：
    /// 缩放 0.5 → 峰值 → 回 1，两段线性各占一段时长，全程仍在 InDur(0.28s) 内跑完 —— 节奏快、过冲明显。</summary>
    const float VictoryPopPeak = 1.15f;
    /// <summary>放大段占整段的比例（前 60% 从 0.5 冲到峰值，后 40% 缩回 1）。</summary>
    const float VictoryPopUpFrac = 0.6f;
    /// <summary>【2026-10-25 主人拍板】奖励 Panel 淡入时长（秒）。</summary>
    const float RewardInDur = 0.3f;
    /// <summary>奖励格横向间距（运行时克隆格用）。【2026-12-18 主人拍板「奖励图标下的字重叠了」】10 → 40：
    /// 标签框 130 宽（比格子 109 宽）＋字号 ×1.3 后「强化材料×2」约 145px，中心距 149px 才不叠字。</summary>
    const float RewardCellGap = 40f;

    // —— 2026-10-26 加宽常量保留；v3 分享钮布局常量（SharePairOffsetX / ShareTipLocalY /
    //    ShareTipSize / ShareBtnArt）随 2026-10-29 v4「预制体手摆版」整段废弃删除 ——
    //    分享区摆位全以预制体为准（铁律 9），代码只切显隐与确定钮 x（拍板内容）。
    /// <summary>奖励面板加宽后的宽（预制体 500 → 620，与外层 Panel 同宽；只放宽高度不动）。
    /// 面板子节点全是中心锚，加宽以中心对称、不改主人摆的双钮相对位（10-29 v4 分享钮版仍保留）。</summary>
    const float RewardPanelWidth = 620f;

    /// <summary>【2026-10-31 主人拍板「返回/确定/分享按钮再放大30%」】结果界面四颗按钮（确定/分享/失败确定/失败返回）
    /// 统一 localScale ×1.3（只动缩放不碰 sizeDelta/摆位，铁律 32；与进阶钮呼吸动效同通道）。</summary>
    const float ResultBtnScaleMul = 1.3f;

    /// <summary>【2026-10-31 主人拍板「战斗结果界面的确定和分享按钮缩小30%，战斗失败的按钮先不动」】
    /// 胜利区两颗（ConfirmBtn 确定 / 分享按钮）在 ×1.3 基础上再 ×0.7 = 0.91；失败区（确定/取消）仍按
    /// <see cref="ResultBtnScaleMul"/> 不动。注：胜利钮基数 363×123@0.6=217.8 宽，失败钮 100×33@1.4=140 宽，
    /// 两组来源图不同、本就不等大（预制体口径），这里只按拍板量缩，不擅自统一尺寸。</summary>
    const float VictoryBtnScaleMul = ResultBtnScaleMul * 0.7f;

    /// <summary>把一颗结果按钮按倍率缩放（在 authored localScale 基础上乘，不写死 1）。
    /// 默认倍率 = 失败区口径 <see cref="ResultBtnScaleMul"/>；胜利区两颗传 <see cref="VictoryBtnScaleMul"/>。</summary>
    static void EnlargeResultButton(Transform btnT, float mul = ResultBtnScaleMul)
    {
        if (btnT == null) return;
        btnT.localScale = btnT.localScale * mul;
    }

    // —— 分享奖励行（2026-10-31 主人拍板「在分享按钮下面加上一行字 +100钻石的图标」）——
    // 尺寸是行内排版口径（不是预制体摆位）：行宽/行高/与按钮的纵向间隙/图标边长。
    // 【2026-10-31 晚 主人拍板「不要字 钻石要图标 字号和图标放大20%」】文字只留「+100」，
    // 钻石含义由图标表达；行宽/行高/图标/字号整体 ×1.2。
    const float ShareRewardRowW = 204f;
    const float ShareRewardRowH = 41f;
    const float ShareRewardRowGap = 6f;      // 行顶边离分享按钮底边的空隙
    const float ShareRewardIconSize = 31f;
    const float ShareRewardIconGap = 4f;     // 图标与文字的横向间隙
    const int ShareRewardFontSize = 26;      // 原 22 × 1.2
    /// <summary>钻石图标走 CommonIconSprites 统一出口（与每日登录/资源条同一张图）。</summary>
    const string ShareRewardIconName = "icon_diamond_blue";

    RectTransform _panel;
    CanvasGroup _cg;
    Action _onDone;
    bool _skipped;
    bool _finished;

    // —— 胜利新流程（2026-10-25 主人拍板）专用状态 ——
    Transform _victoryNode;
    RectTransform _victoryRt;
    CanvasGroup _rewardCg;
    bool _confirmed;

    // —— 【下一关】（2026-11-12 主人拍板「战斗结果界面加下一关」）专用状态 ——
    /// <summary>true = 玩家点了【下一关】（守卫放行 → 段四放行 → 段五淡出 → _onNextStage 直进下一关）。</summary>
    bool _nextStageChosen;
    /// <summary>本次胜利界面是否显示【下一关】钮（onNextStage 非 null 才 true；复用「分享按钮」节点）。</summary>
    bool _nextStageActive;
    /// <summary>点击守卫（体力够=扣体力 true；不足=弹 StaminaConfirmPopup false 拦下留在本界面）。null = 不设守卫。</summary>
    Func<bool> _onNextStageGuard;
    /// <summary>界面销毁后的直进回调（BattleManager.ContinueToNextStageInPlace：黑底字幕直进下一关，不回城）。</summary>
    Action _onNextStage;
    /// <summary>奖励 Panel 淡入完成回调（LevelUpPopup.FlushPending，主人拍板「奖励展示完再弹升级窗」）。</summary>
    Action _onRewardsShown;

    // —— 分享钮 v4（2026-10-29 主人拍板，预制体手摆版）专用状态 ——
    /// <summary>
    /// 【2026-11-02 主人拍板「去掉分享的按钮和功能」】分享入口总开关。
    /// false = 胜利界面不显示「分享按钮」/「分享」说明/「+100钻石」行，确定钮<b>恒居中</b>，
    /// 且不接点击（功能整体下线）；<see cref="ShareService"/> / <see cref="SharePanelUI"/> 文件保留不删，
    /// 改 true 即恢复（恢复时同步看 GameConfig.SHARE_REWARD_DIAMOND 的文案口径）。
    /// 下线原因：微信小游戏运营规范 2.5.1 禁止利益诱导分享（详见 Docs/《分享功能可发性体检》_2026-11-02.md）。
    /// </summary>
    const bool ShareFeatureEnabled = false;

    Transform _shareBtnT;      // 奖励 Panel 下「分享按钮」（主人手摆：Image+Button+子Text，图已拖好）
    Transform _shareTipT;      // 胜利节点下「分享」说明文字（主人手摆，跟随分享钮显隐）
    Transform _shareRewardRow; // 奖励 Panel 下动态建的「钻石图标 +100钻石」行（分享钮正下方，跟随显隐）
    RectTransform _confirmRt;  // 确定钮（分享下线后恒居中；y/scale/尺寸一律不动）
    float _confirmBaseX;       // 确定钮预制体原 x（= 主人摆的可分享位；打开时读值，不写死）
    bool _shareEntryReported;  // 分享入口曝光埋点只报一次（可分享态才算曝光）
    /// <summary>奖励 Panel 引用（2026-12-29）：BuildUnlockSubtitle 画「新功能开启」字时挂到同一坐标系下，
    /// 位置与 BuildNextUnlockPreview 一致；取不到时不建。</summary>
    Transform _rewardPanel;

    /// <summary>【2026-11-27 主人拍板】本关新开启的功能清单（多行；null = 不建框）。</summary>
    string _unlockText;
    /// <summary>【2026-12-22 主人拍板】胜利界面「下一关解锁 / 第 N 关解锁什么功能」预告（null = 不显示）。</summary>
    string _nextUnlockText;

    // —— 失败选择模式（复活/返回）专用状态 ——
    bool _choiceMode;
    bool _chosen;
    bool _choseGiveUp;
    Func<bool> _onRevive;
    Action _onGiveUp;
    /// <summary>复活钮下方「共 N 钻」余额提示的字号/间距/宽度。
    /// 【2026-11-28 主人「我说的一共有多少钻石要放到按钮上面的text 不要放到按钮里面」】
    /// 提示是**按钮外**独立的一条 Text（父级 = 复活钮，所以跟着它 1.3 倍缩放）。
    /// 【2026-12-29 主人「钻石复活按钮 共多少钻放到按钮下面 加粗放大一点」】从按钮上方移到正下方，
    /// 字号 17→24、Normal→Bold。</summary>
    const int ReviveHaveFontSize = 24;
    const float ReviveHaveGapY = 10f;       // 文字顶边离按钮底边的距离（本地单位，父级缩放后约 18px）
    const float ReviveHaveLabelW = 240f;    // 够放「共 9999999 钻」，横排不换行
    /// <summary>余额提示色：浅蓝，与钻石 icon 同色系；描边走 PurchasePriceStyle 统一口径。</summary>
    static readonly Color ReviveHaveColor = new Color(0.75f, 0.88f, 1f, 1f);

    // —— 失败停留等点击（2026-10-31 主人报「失败我没点自己就消失回城了」，竞技场失败专用）——
    bool _holdUntilTap;

    // —— 竞技场失败·仅返回（2026-10-31 主人拍板「失败只有返回」）——
    Action _arenaReturn;
    bool _arenaReturned;

    /// <summary>按胜负摆节点 + 自适应 + 接线 + 开播。
    /// 【2026-10-30 竞技场】extraCells = 调用方组装好的追加奖励格（默认 null，原调用方零改动），透传给奖励区。
    /// 【2026-10-31】holdUntilTap = 失败界面停留后不自动收，等点击（见 <see cref="BattleResultScreen.Show"/>）。</summary>
    public void Play(bool victory, BattleRunStats stats, Action onDone, List<SettlementRewardCell> extraCells = null,
        bool holdUntilTap = false, Action onNextStage = null, Func<bool> onNextStageGuard = null,
        Action onRewardsShown = null, string unlockText = null, string nextUnlockText = null)
    {
        _onDone = onDone;
        _holdUntilTap = holdUntilTap;
        // 【2026-11-27 主人拍板】本关新开启功能清单（多行文本，null = 不显示）；
        // 真源在 FeatureUnlock.NewlyUnlockedText，调用方算好传进来，本类只管画。
        _unlockText = unlockText;
        // 【2026-12-22 主人拍板】胜利界面「下一关 / 第几关解锁什么功能」预告（null = 不显示）；
        // 真源在 FeatureUnlock.NextUnlockedPreviewText，调用方算好传进来，本类只管画。
        _nextUnlockText = nextUnlockText;
        // 【2026-11-14 修误点】只有胜利演出需要「早期误点作废」；失败/复活选择/竞技场失败
        // 走 CoPlay/PlayChoice/PlayArenaFailure，_victoryFlow=false 让 Skip 保持原行为零改动。
        _victoryFlow = victory;
        _blockEarlySkip = victory;
        // 【2026-11-12 主人拍板「下一关」】guard 在点击瞬间（本界面存活期）先跑；onNextStage 在淡出销毁后
        // 跑（ContinueToNextStageInPlace）；onRewardsShown 在奖励淡入完成点跑（见 CoPlayVictory 段三末尾）。
        _onNextStage = onNextStage;
        _onNextStageGuard = onNextStageGuard;
        _onRewardsShown = onRewardsShown;
        _nextStageActive = onNextStage != null;

        // 统一适配入口（2026-10-24 主人拍板「接下自适应」）：一次修预制体三处硬伤 ——
        // ① worldCamera 为空（不绑相机整块不显示）；② 根节点 localScale=(0,0,0)（EnsureRootStretch 归一）；
        // ③ CanvasScaler 写死高对齐 720×1280（瘦长屏 1080×2400 逻辑宽只剩 576 < Panel 620 会切面板），
        //    按 DesignAspectLetterbox.ResolveUiMatch() 换宽对齐；④ override 层级 985（盖 HUD/技槽/抽奖面板）。
        UICanvasSetup.ApplyPopup(GetComponent<Canvas>(), GameConfig.UiSort.BattleResult);

        var rootT = transform.Find("Root");
        var panelT = rootT != null ? rootT.Find("Panel") : null;
        _panel = panelT as RectTransform;
        if (rootT == null || _panel == null)
        {
            Debug.LogError("[BattleResultScreen] 预制体缺 Root/Panel 节点（结构被改过？），本局不播结果界面");
            Destroy(gameObject);
            onDone?.Invoke();
            return;
        }

        // 胜利/失败是 Panel 的直属子节点；特效子树里还有一个叫「胜利」的粒子节点，深度查找会撞名
        var showNode = panelT.Find(victory ? "胜利" : "失败");
        var hideNode = panelT.Find(victory ? "失败" : "胜利");
        if (showNode == null || hideNode == null)
        {
            Debug.LogError("[BattleResultScreen] 预制体 Panel 下缺 胜利/失败 节点，本局不播结果界面");
            Destroy(gameObject);
            onDone?.Invoke();
            return;
        }
        ShiftPanelUp(_panel);   // 【2026-11-01 主人拍板】整体上移 40
        BindSprite(showNode, victory);
        showNode.gameObject.SetActive(true);
        hideNode.gameObject.SetActive(false);   // 另一个节点的粒子随失活停止（预制体两节点默认全 active）

        // 【2026-10-31 主人拍板】胜负曲接入：结果界面弹出即播对应 jingle（胜利/失败统一门，含竞技场）
        GameSting.PlayBattleResult(victory, this);

        // 点击任意处跳过：Dim 全屏钮 + 胜负图上的钮，同一个出口（2026-10-24 主人拍板）
        WireSkip(rootT.Find("Dim"));
        WireSkip(showNode);

        _cg = gameObject.AddComponent<CanvasGroup>();
        _cg.alpha = 0f;
        if (victory)
        {
            // 【2026-10-25 主人拍板】胜利新流程：弹出 → 上移 → 奖励 Panel 淡入 → 确认/点任意处 → 回冒险界面
            _victoryNode = showNode;
            _victoryRt = showNode as RectTransform;
            SetupRewardPanel(showNode, stats, extraCells);
            // 【2026-12-12 主人拍板「提升战力的框胜利的时候不要出现」】胜利界面不再挂「提升战力」框。
            // 原 2026-11-29「赢了也可以显示」口径作废：BuildPowerUpBanner 在胜利态一律不建，
            // 只在失败复活选择窗（PlayChoice，见本文件末尾调用点）显示，给胜利结算让出干净画面。
            // 本框的按钮胜利分流（OnPowerUpClicked 里 !_victoryFlow 分支）随之下线，但保留不动，
            // 避免改动死亡链；复活窗走 _choiceMode 分支，行为不受影响。
            // 【2026-10-29 v4】订阅分享发奖事件：本次点分享领完回来 → 切「分享过后」排版（OnDestroy 退订）
            ShareService.ShareRewardGranted += OnShareRewardGranted;
            StartCoroutine(CoPlayVictory());
        }
        else
        {
            ShiftFailNodeUp(showNode as RectTransform);   // 【2026-10-31 主人拍板「战斗失败节点往上挪100」】
            // 【2026-10-31 主人拍板】失败界面的 确定/返回 钮放大 30%
            EnlargeResultButton(showNode.Find("确定"));
            EnlargeResultButton(showNode.Find("取消"));
            StartCoroutine(CoPlay());   // 失败非选择模式照旧：停留后自动收
        }
    }

    /// <summary>【2026-11-01 主人拍板「这种小的弹窗都整体往上移40」】结果界面 Panel 整体上移量（只动 y，
    /// x/尺寸不碰）。Panel 是 胜利/失败 两节点的父级，挪一处四种形态（胜利/失败直出/复活选择/竞技场失败）全生效；
    /// 失败节点此前单独拍板的 +100（<see cref="ShiftFailNodeUp"/>）照旧叠加，互不影响。</summary>
    const float PanelShiftUpY = 40f;

    /// <summary>失败节点整体上移 100（2026-10-31 主人拍板「战斗失败节点往上挪100 胜利节点不动」；
    /// 纵向 y 属必要介入口径，x/尺寸一律不碰）。三种失败显示（直出 / 复活选择 / 竞技场仅返回）共用。</summary>
    static void ShiftFailNodeUp(RectTransform failRt)
    {
        if (failRt == null) return;
        failRt.anchoredPosition = new Vector2(failRt.anchoredPosition.x, failRt.anchoredPosition.y + 100f);
    }

    /// <summary>【2026-11-01 主人拍板】结果界面 Panel 整体上移 <see cref="PanelShiftUpY"/>（只动 y）。
    /// 三个入口（Play / PlayChoice / PlayArenaFailure）各调一次，Panel 是实例化出来的、每次新建不存在叠加。</summary>
    static void ShiftPanelUp(RectTransform panelRt)
    {
        if (panelRt == null) return;
        panelRt.anchoredPosition = new Vector2(panelRt.anchoredPosition.x, panelRt.anchoredPosition.y + PanelShiftUpY);
    }

    /// <summary>
    /// 摆主人手摆的奖励区（胜利 → Panel[CanvasGroup] → 装饰 / ConfirmBtn / CellTemplate）：
    /// CG 默认压 0（拍板「默认是 0」，prefab 里是 1 由运行时压，prefab 零改动）；
    /// 克隆 CellTemplate 填本局奖励（奖励已在结算链自动入账，界面只展示 —— 「打完自动领取宝箱后的奖励」）；
    /// ConfirmBtn 接【确定】= 确认收下 → 走 onDone 回冒险界面。缺节点/缺图 LogError 不静默（铁律 14）。
    /// </summary>
    void SetupRewardPanel(Transform victoryNode, BattleRunStats stats, List<SettlementRewardCell> extraCells = null)
    {
        var rewardPanel = victoryNode.Find("Panel");
        if (rewardPanel == null)
        {
            Debug.LogError("[BattleResultScreen] 胜利节点下缺奖励 Panel（预制体结构被改过？），奖励区不显示");
            return;
        }
        _rewardPanel = rewardPanel;   // 【2026-12-29】存引用：BuildUnlockSubtitle 画字挂同一坐标系
        _rewardCg = rewardPanel.GetComponent<CanvasGroup>();
        if (_rewardCg == null)
            _rewardCg = rewardPanel.gameObject.AddComponent<CanvasGroup>();
        _rewardCg.alpha = 0f;   // 【2026-10-25 主人拍板】默认 0，上移到位后淡到 1

        // 【2026-10-26 主人拍板「界面做下适配可以再宽点」】奖励面板加宽 500→620（与外层 Panel 同宽，
        // 只放宽高度不动）：装得下 5 格奖励行（5×109+4×10=585），也给居中分享钮 + 提示行留内宽
        var rewardRt = (RectTransform)rewardPanel;
        rewardRt.sizeDelta = new Vector2(RewardPanelWidth, rewardRt.sizeDelta.y);

        BuildRewardCells(rewardPanel, stats, extraCells);

        var confirmT = rewardPanel.Find("ConfirmBtn");
        var confirmBtn = confirmT != null ? confirmT.GetComponent<Button>() : null;
        if (confirmBtn == null)
        {
            Debug.LogError("[BattleResultScreen] 奖励 Panel 下缺 ConfirmBtn（预制体结构被改过？），只能点任意处跳过");
            return;
        }
        confirmBtn.onClick.RemoveAllListeners();
        confirmBtn.onClick.AddListener(OnConfirmClicked);
        var lbl = confirmBtn.GetComponentInChildren<Text>(true);
        // 【2026-10-31 主人拍板「胜利有返回和分享」】竞技场胜利的确认钮文案 = 返回（行为不变 = 收下结算回城）；
        // 普通关照旧「确定」。
        if (lbl != null)
            lbl.text = BattleManager.Instance != null && BattleManager.Instance.IsArena ? "返回" : "确定";

        // 【2026-10-29 主人拍板 v4（预制体手摆版）】分享钮/说明改绑主人手摆节点，不再运行时克隆：
        // 「分享按钮」（奖励 Panel 下）接线 OnShareClicked；「分享」说明（胜利节点下）跟随显隐。
        // 排版 = 可分享用主人摆的原样；分享过后（今日已领）隐藏分享钮+说明、确定钮 x 归中。
        // 【2026-10-27 主人口径「引导没有分享按钮」】引导局两节点隐藏、确定钮居中。
        _confirmRt = confirmT as RectTransform;
        _confirmBaseX = _confirmRt != null ? _confirmRt.anchoredPosition.x : 0f;   // 读预制体值不写死
        BindShareNodes(victoryNode, rewardPanel);
        // 【2026-11-12 主人拍板「新增下一关按钮 复用项目里的按钮 大小和其他按钮一致」】主线 Normal
        // 同章有下一关时，把主人手摆的「分享按钮」节点复用为【下一关】钮（分享 2026-11-02 已下线，
        // 节点闲置且本就与确定钮并排同尺寸 —— 零预制体改动、大小天然一致；图/摆位一律按预制体，铁律 9/32）：
        // 子 Text 改「下一关」、Button 接 OnNextStageClicked；确定钮回 _confirmBaseX 双钮并排基线
        //（RefreshShareLayout 的 _nextStageActive 前置分支负责显隐）。分享功能回归时删掉本段即可。
        if (_nextStageActive && _shareBtnT != null)
        {
            var nextBtn = _shareBtnT.GetComponent<Button>();
            if (nextBtn == null)
                Debug.LogError("[BattleResultScreen] 复用「分享按钮」作下一关钮：节点上没有 Button（预制体结构被改过？），下一关钮不可点");
            else
            {
                nextBtn.onClick.RemoveAllListeners();
                nextBtn.onClick.AddListener(OnNextStageClicked);
            }
            var nextLbl = _shareBtnT.GetComponentInChildren<Text>(true);
            if (nextLbl == null)
                Debug.LogError("[BattleResultScreen] 复用「分享按钮」作下一关钮：节点下缺 Text（预制体结构被改过？），文案不显示");
            else
                nextLbl.text = "下一关";
        }
        // 【2026-10-31 主人拍板】确定/分享钮放大 30%（BindShareNodes 之后才拿得到分享钮节点）
        // 【2026-10-31 二次拍板】胜利这两颗再缩小 30%（×1.3×0.7=0.91）；失败钮先不动
        EnlargeResultButton(confirmT, VictoryBtnScaleMul);
        EnlargeResultButton(_shareBtnT, VictoryBtnScaleMul);
        // 【2026-10-31 主人拍板「在分享按钮下面加上一行字 +100钻石的图标」】
        // 必须在 EnlargeResultButton 之后建：行 y 按按钮缩放后的实际底边算
        BuildShareRewardRow(rewardPanel);
        bool isTutorial = BattleManager.Instance != null && BattleManager.Instance.IsTutorialRun;
        RefreshShareLayout(isTutorial);
        // 【2026-12-22 主人拍板】胜利界面下方预告「下一关 / 第 N 关解锁什么功能」（放最后：要读按钮缩放后的实际底边）
        BuildNextUnlockPreview(rewardPanel);
    }



    /// <summary>【确定】= 确认收下奖励 → 段四放行 → 淡出 → onDone（回冒险界面链照旧）。</summary>
    void OnConfirmClicked()
    {
        if (_finished) return;
        _confirmed = true;
    }

    /// <summary>【2026-11-12 主人拍板「下一关」】点击守卫先行：onNextStageGuard 返回 false = 拦下（界面不收，
    /// 守卫侧已弹「体力不足 / 购买体力」弹窗，玩家处理后可再点本钮）。守卫必须在本界面存活期执行 ——
    /// 不能等到淡出销毁后的 onNextStage（那时本界面已毁，弹窗没挂靠、玩家会卡在空场景）。
    /// 放行 → _nextStageChosen + 复用段四放行 → 段五淡出 → _onNextStage（直进下一关）。</summary>
    void OnNextStageClicked()
    {
        if (_finished) return;
        if (_onNextStageGuard != null && !_onNextStageGuard()) return;
        _nextStageChosen = true;
        _confirmed = true;
    }


    /// <summary>结果界面创建即收掉还开着的战斗内怪物信息弹窗：它挂在 sort 1000 的 Canvas 上，
    /// 压过本界面 985，且全屏透明点击拦截层会吞掉「确定/下一关」的点击。三个 Show 都经过本组件。</summary>
    void Awake()
    {
        MonsterTipPanel.Hide();   // 幂等；不触发 onClose，未看过的怪下次进战斗照常提示
    }

    void OnDestroy()
    {
        // 【2026-12-31 起】结算页不再即时弹功能窗，文案改挂在 TownFeatureUnlockDriver 队列里等回城后统一弹，
        // 故这里不再按 owner 强制 Hide——否则刚挂进队列的文案会被结算界面销毁顺手清掉，功能窗永远弹不出来。
        ShareService.ShareRewardGranted -= OnShareRewardGranted;   // 实例销毁必退订（防悬空事件）
        // 【2026-10-31 主人报修「失败音乐 2 秒后就没了」】失败曲循环开着，界面一关就停
        //（胜利曲一次性，StopDefeat 不动它；场景切换的既有 Stop 依旧兜底）
        GameSting.StopDefeat(this);
        if (BattleResultScreen._activeChoice == this)
            BattleResultScreen._activeChoice = null;
        // 【2026-10-31 主人拍板】复活成功回战斗：失败曲停掉 + 恢复战斗曲
        //（仅选择模式且选定复活时触发；返回/胜利/失败直出走场景切换自动停，不在这恢复）
        if (_choiceMode && _chosen && !_choseGiveUp)
            GameSting.StopAndResumeBattleBgm();
    }

    IEnumerator CoPlayChoice()
    {
        Vector3 baseScale = _panel.localScale;   // 读预制体基准值只做倍乘（铁律 2/32，不写死 1）

        // 段一：淡入 + 弹出（与正常演出同手感）
        float t = 0f;
        while (t < InDur)
        {
            t += Dt();
            float k = Mathf.Clamp01(t / InDur);
            _cg.alpha = k;
            _panel.localScale = baseScale * Mathf.Lerp(0.5f, 1f, BackOut(k));
            yield return null;
        }
        _cg.alpha = 1f;
        _panel.localScale = baseScale;

        // 段二：原地等玩家二选一（不自动收 —— 收了就没有复活机会了）
        while (!_chosen)
            yield return null;

        // 段三：淡出后按选择分流 —— 返回 → 死亡收尾；复活 → 战斗已在 DoReviveHero 恢复，无回调
        t = 0f;
        while (t < OutDur)
        {
            t += Dt();
            _cg.alpha = 1f - Mathf.Clamp01(t / OutDur);
            yield return null;
        }
        _cg.alpha = 0f;
        _finished = true;
        Destroy(gameObject);
        if (_choseGiveUp)
            _onGiveUp?.Invoke();
    }

    /// <summary>
    /// 按路径设大图（预制体 m_Sprite 引用断 + 图 meta 是团结 56 字符 guid → 铁律 29/30 走路径）。
    /// 取不到 → LogError 不静默（铁律 14）；界面照播（缺图看得见，不卡流程）。
    /// </summary>
    static void BindSprite(Transform node, bool victory)
    {
        var img = node.GetComponent<Image>();
        if (img == null)
        {
            Debug.LogError($"[BattleResultScreen] 节点 {node.name} 上没有 Image，设不了大图");
            return;
        }
        string art = ArtDir + (victory ? "胜利" : "失败");
        var sp = Resources.Load<Sprite>(art);
        if (sp == null)
        {
            Debug.LogError($"[BattleResultScreen] 找不到图 Resources/{art}，结果界面将缺图（不静默）");
            return;
        }
        img.sprite = sp;
    }

    void WireSkip(Transform node)
    {
        if (node == null) return;
        var btn = node.GetComponent<Button>();
        if (btn == null) return;
        btn.onClick.RemoveAllListeners();   // 预制体里本无持久回调，只清运行时残留
        btn.onClick.AddListener(Skip);
    }

    // —— 【2026-11-14 修「战斗结果刚弹出点抽奖 → 直接回冒险界面 + 升级窗跑到冒险界面」】——
    // 根因：结果界面第一帧就把全屏 Dim / 胜负大图接了 Skip，演出刚开始的任意一次点击都会置
    // _skipped → CoPlayVictory 各等待段立即结束 → onDone 直接回城；且段三末尾 onRewardsShown
    // 因 _skipped 不触发 → 升级窗留到 TownSceneBootstrap 回城才弹。
    // 修法（主人 2026-11-14 拍板「这一下误点作废」）：胜利界面奖励演完前不接收 Skip；
    // 升级窗显示期间也不接收（防点黑幕误触）。失败/复活选择/竞技场失败三条路径零改动。
    /// <summary>本次是否为胜利演出（只有胜利时间轴做上面两层加固）。</summary>
    bool _victoryFlow;
    /// <summary>胜利界面奖励 Panel 淡入完成前为 true：这期间点任意处不跳过。</summary>
    bool _blockEarlySkip;

    /// <summary>点击跳过：只打断「未结束」的等待段，随后走缩短淡出。已结束后点击无效。</summary>
    public void Skip()
    {
        if (_finished) return;
        if (_victoryFlow)
        {
            if (_blockEarlySkip) return;         // 结果刚弹出的误点：作废
            if (LevelUpPopup.IsShowing) return;  // 升级窗显示期间：不跳过
        }
        _skipped = true;
    }

    IEnumerator CoPlay()
    {
        Vector3 baseScale = _panel.localScale;   // 读预制体基准值只做倍乘（铁律 2/32，不写死 1）

        // 段一：淡入 + 面板缩放弹出（EaseOutBack 过冲）；全程 unscaled —— 战斗结束可能处于定格/慢动作
        float t = 0f;
        while (t < InDur && !_skipped)
        {
            t += Dt();
            float k = Mathf.Clamp01(t / InDur);
            _cg.alpha = k;
            _panel.localScale = baseScale * Mathf.Lerp(0.5f, 1f, BackOut(k));
            yield return null;
        }

        // 段二：停留（点击可跳过）。
        // 【2026-10-31 主人报「失败我没点自己就消失回城了」】holdUntilTap = 停留段过后不自动收，
        // 一直等到玩家点击任意处才走淡出（选择模式的「不自动收」口径；普通关失败老口径不变）。
        if (_holdUntilTap)
        {
            while (!_skipped)
                yield return null;
        }
        else
        {
            t = 0f;
            while (t < HoldDur && !_skipped)
            {
                t += Dt();
                yield return null;
            }
        }

        // 段三：淡出（跳过走缩短版；先从弹出中途归位再淡，避免跳过瞬间画面跳变）
        _cg.alpha = 1f;
        _panel.localScale = baseScale;
        float outDur = _skipped ? SkipOutDur : OutDur;
        t = 0f;
        while (t < outDur)
        {
            t += Dt();
            _cg.alpha = 1f - Mathf.Clamp01(t / outDur);
            yield return null;
        }
        _cg.alpha = 0f;

        _finished = true;
        Destroy(gameObject);   // 粒子随对象销毁消失（CanvasGroup 淡出管不了世界空间粒子，见任务文档验收 7）
        _onDone?.Invoke();
    }

    /// <summary>
    /// unscaled 帧步长封顶（动效检查发现项，2026-10-26）：本界面全程用 unscaled 时间，
    /// 而分享钮会拉起 Android 系统分享面板/玩家可能切后台——切回时的首帧 unscaledDeltaTime
    /// 可能是数秒级，不封顶会把正在播的淡入/弹出/淡出一步打到终点（动效跳变）。
    /// 0.05s = 正常帧步长上限，正常帧无感；等待段（段四等确认）不累计 t，不受影响。
    /// </summary>
    static float Dt() => Mathf.Min(Time.unscaledDeltaTime, 0.05f);

    /// <summary>回弹缓动（ease-out-back）：中段越过 1 再回来，「砸出来」的手感。</summary>
    static float BackOut(float u)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float p = u - 1f;
        return 1f + c3 * p * p * p + c1 * p * p;
    }
}
