using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 装备替换确认弹窗（2026-10-05 主人拍板；2026-10-06 改走<b>预制体</b>）。
///
/// 主人原话：「只会抽中高级的直接替换低级的，然后低级的变成材料，不过需要弹出个弹窗告诉玩家是否替换」
/// → 拿到新装备、且同部位已经有旧件时，**先把新旧摆在一起给玩家看**，由玩家决定：
///   · 换上新的 → 新件入包，旧件走 <see cref="BattleBagSystem.ScrapEquip"/> 折成强化石（低级的变成材料）
///   · 留着旧的 → 新件同样折成强化石（不占背包，也不白白吞掉这次奖励）
///
/// <para><b>2026-10-06 主人二次拍板</b>：「用项目里的资源把替换装备的那个弹窗拼出来然后生成个预制体，
/// 把'换上新装备吗'那个字放到弹窗的上方 不要挡住弹窗」。
/// → 外观<b>不再运行时用纯色块拼</b>，改为加载预制体
/// <c>Resources/Prefabs/Battle/EquipReplaceConfirmPopup</c>
/// （由 <c>Assets/Editor/EquipReplaceConfirmPrefabBuilder.cs</c> 单点生成，
/// 资源全部取自项目现有美术：撤离弹窗同款 Panel 底图 + 确定/取消按钮）；
/// 标题「换上新装备吗？」在预制体里就挂在 <b>Panel 顶边之外</b>，不占面板内部空间、不挡内容。
/// 本类只负责<b>填数据</b>与按钮回调，一行排版都不写。</para>
///
/// <para>🔴 <b>2026-10-12 立：排版真值在预制体里，且禁止重跑生成器菜单。</b>
/// 该预制体已被手工调整（实际 600×680，还多了 biaoti / Tile / Icon (1) ×2 四个手工节点），
/// <c>EquipReplaceConfirmPrefabBuilder</c> 的常量<b>早已过时</b>。重跑菜单会把手工节点抹掉、
/// 排版打回旧版 —— 要调排版就<b>直接改预制体 YAML</b>（脚本与备份见
/// <c>.workbuddy/backup/20261012-equipreplace-prefab/</c>）。
/// 属性采用「一条一行」竖排：文本由 <c>DraftPool.FormatEquipDescLines</c> 逐条给出，这里用 <c>\n</c> 拼接。</para>
///
/// <para>【2026-10-25 主人拍板「战力只要有提升就是新的装备好」】强弱判据 = 战力净差
/// <see cref="PowerCalc.EquipSwapPowerDelta"/> 一处（判定行文案 / 着色 / 战力行 / 超时自动选全同源）；
/// 旧判据 <see cref="EquipCompare"/>（品质&gt;星级&gt;强化）不再服务本弹窗。</para>
/// <para>【2026-10-16 主人原话「如果玩家没点按钮 自动替换成战力高的」】玩家一直不点（超时）时
/// 改按战力自动选强的一件（<see cref="AutoPickByPower"/>）。
/// 【2026-10-20 主人原话「不要给玩家关闭」】点空白处不再关闭弹窗，玩家必须二选一。</para>
/// </summary>
public class EquipReplaceConfirmUI : MonoBehaviour
{
    /// <summary>玩家多久不点就按「留着旧的」处理（防协程永远挂着）。</summary>
    const float TimeoutSec = 60f;
    /// <summary>【2027-01-02 B4 主人批准】引导局缩短到 8s 自动按战力选（防云测干等 60s）；正常刷图仍 60s 不变。</summary>
    const float TutorialTimeoutSec = 8f;

    /// <summary>
    /// 多行文本的上下行距（2026-10-10 主人：「多行字的时候字的上下间距拉开一点」）。
    /// Unity 默认 1.0，1.3 是明显松一档又不至于散；要再松/再紧改这一个常量。
    /// 只作用在会折行的文本（Desc / Verdict），单行文本设了也看不出差别。
    /// </summary>
    const float MultiLineLineSpacing = 1.3f;

    /// <summary>
    /// 预制体路径 —— 与 <c>EquipReplaceConfirmPrefabBuilder.PrefabPath</c> <b>必须同值</b>。
    /// 改一边忘了另一边 = 运行时加载不到。
    /// </summary>
    public const string PrefabPath = "Prefabs/Battle/EquipReplaceConfirmPopup";

    /// <summary>【2026-12-29】单装备弹窗预制体（空槽时装上确认用，ColumnOld 禁用、按钮文案「装备/取消」）。</summary>
    public const string SlotNewPrefabPath = "Prefabs/Battle/EquipSlotNewConfirmPopup";

    static EquipReplaceConfirmUI _inst;

    /// <summary>
    /// 【2026-11-30】借壳抑制：换人弹窗（MercReplaceConfirmUI）复用本弹窗预制体作底，
    /// 实例化瞬间本组件会随 prefab 一起 Awake；若 _inst 非空，原 Awake 会 Destroy(gameObject)，
    /// 把刚挂好控制器的整窗一并毁掉（手机上先抽过装备时必现：只见 Toast 不见换人窗）。
    /// 只在 MercReplaceConfirmUI.Ensure 的 Instantiate 前后成对置位，其它流程恒 false。
    /// </summary>
    public static bool BorrowShellInstantiating;
    GameObject _root;
    Text _title;
    Text _verdict;
    Button _replaceBtn;
    Button _keepBtn;
    Button _dimBtn;
    // 【2026-12-27】城镇「装上/替换」复用本弹窗：标题/提示/按钮文案按场景覆盖，战斗口径默认值启动时缓存一次，每次 Fill 先还原
    Text _biaoti;
    Text _hint;
    Text _replaceLabel;
    Text _keepLabel;
    string _defaultBiaoti, _defaultHint, _defaultReplaceLabel, _defaultKeepLabel;
    bool _defaultsCached;
    bool _townMode;
    System.Action _townOnReplace;
    System.Action _townOnCancel;

    /// <summary>
    /// 弹窗当前是否在屏。【2026-11-11 主人报「佣兵说的话挡住替换装备弹窗了」】
    /// 佣兵头顶气泡（BattleHeadTalkUI）置顶在 Effects 层 13001，恒在本弹窗(925)之上；
    /// 弹窗开着时气泡要让位（HideNow + 不再接新台词），判据就这一个出口。
    /// </summary>
    public static bool IsOpen => _inst != null && _inst._root != null && _inst._root.activeSelf;

    /// <summary>换装弹窗的三种收场（<see cref="CoShow"/> 的回调真值）。</summary>
    public enum Outcome
    {
        /// <summary>玩家点了「留着旧的」/ 超时按战力选了旧的。</summary>
        KeepOld,
        /// <summary>玩家点了「换上新的」/ 超时按战力选了新的。</summary>
        Replace,
        /// <summary>局已收尾（换关 / 回城 / 死亡 / 撤离）：本次抽奖作废，不落装备、不折币。</summary>
        Discarded,
    }

    /// <summary>
    /// 【2026-11-21 主人报「战斗结束后这个界面还带出到冒险界面」】战斗收尾时关掉本弹窗：
    /// 本弹窗是 DDOL 独立 Canvas，CoShow 只等点击或超时，切场景不自关。
    /// 口径与 MercObtainPopupUI.CloseIfOpen 一致 —— 没开着就空操作，不新建实例。
    ///
    /// 【2026-11-23 主人报「上个战斗抽奖完了后出现替换界面，点下一关的时候能带到下一关替换上装备」】
    /// 纯 Hide 不够：协程仍挂到 60s 超时，超时会 AutoPickByPower → TryEquipDirect/ScrapEquip，
    /// 人已经在新一关 ⇒ 旧局抽到的装备落进新局。故本出口改为<b>作废</b>：置 <see cref="_discarded"/>
    /// 放行 CoShow，CoShow 回调 <see cref="Outcome.Discarded"/>，调用方不落装备、不折币、不回调。
    /// </summary>
    public static void CloseIfOpen()
    {
        var ui = _inst;
        if (ui == null || ui._root == null || !ui._root.activeSelf) return;
        ui._discarded = true;
        ui._answer = false;
        ui._answered = true;   // 放行 CoShow（别挂满 60s），配合 _discarded 表示「不是玩家选的」
        ui._townMode = false;
        ui._townOnReplace = null;
        ui._townOnCancel = null;
        ui.Hide();
    }

    System.Action<Outcome> _onDone;
    bool _answered;
    bool _answer;
    /// <summary>【2026-11-23】局已收尾导致的作废（见 <see cref="CloseIfOpen"/>）。</summary>
    bool _discarded;
    // 【2026-11-22 主人报「宠物剧情被这个弹窗挡住没看到」】剧情开播要立刻收本弹窗并放行抽奖协程，
    // 不能只 SetActive(false)（那会让 CoShow 挂满 60s 才回调）。存下本次的 newEq/oldEq，
    // 供 CloseForStory 走与超时同一条 AutoPickByPower 结算。
    EquipInstance _pendingNew;
    EquipInstance _pendingOld;

    /// <summary>
    /// 【2026-11-22】剧情开播时收起本弹窗并立即结算：按战力自动选一件，CoShow 下一帧自然结束并回调 onDone。
    /// 没开着就空操作（无实例/未激活），不新建、不影响其它流程。口径与 CloseIfOpen 一致。
    /// </summary>
    public static void CloseForStory()
    {
        var ui = _inst;
        if (ui == null || ui._root == null || !ui._root.activeSelf || ui._pendingNew == null) return;
        if (ui._townMode)
        {
            // 城镇确认框：剧情开播只静默收窗，不触发「替换/卖出」回调（2026-12-31：取消键已改为卖出，不能借这条路径卖装备）
            ui.CloseTownSilently();
            return;
        }
        ui._discarded = false;   // 剧情是「立即结算」，不是作废（与 CloseIfOpen 的分界）
        ui._answer = AutoPickByPower(ui._pendingNew, ui._pendingOld);
        ui._answered = true;
        ui.Hide();
    }

    /// <summary>
    /// 弹窗并等玩家选择。超时按战力自动选；局已收尾（换关/回城/死亡/撤离）则回调
    /// <see cref="Outcome.Discarded"/>，由调用方把本次抽奖整笔作废。
    /// 调用方用 <c>yield return CoShow(...)</c> 接住。
    /// </summary>
    public static IEnumerator CoShow(EquipInstance newEq, EquipInstance oldEq, System.Action<Outcome> onDone)
    {
        // 【2026-11-24 主人拍板】替换装备弹窗开播时自动收起「佣兵信息 / 技能信息」弹窗：
        // 同 BattleEntryDraftPanel.Show 先例走各自 CloseIfOpen 正常出口，不新建实例、不卡回调。
        MercObtainPopupUI.CloseIfOpen();
        SkillObtainPopupUI.CloseIfOpen();
        var ui = Ensure();
        if (ui == null)
        {
            // UI 建不起来就按「留着旧的」放行 —— 绝不能卡住抽奖协程
            Debug.LogError("[EquipReplaceConfirm] 弹窗建不起来，按「留着旧的」处理");
            onDone?.Invoke(Outcome.KeepOld);
            yield break;
        }

        ui._answered = false;
        ui._answer = false;
        ui._discarded = false;
        ui._townMode = false;   // 战斗口径：清掉可能残留的城镇回调
        ui._townOnReplace = null;
        ui._townOnCancel = null;
        ui._pendingNew = newEq;   // 【2026-11-22】供 CloseForStory 剧情强制收窗时按战力自动结算
        ui._pendingOld = oldEq;
        var canvas = ui.GetComponent<Canvas>();
        if (canvas != null) UICanvasSetup.RefreshPopup(canvas, GameConfig.UiSort.EquipReplaceConfirm);
        // 【2026-11-11 主人报「佣兵说的话挡住替换装备弹窗了」】气泡在 Effects 层 13001 盖着本弹窗，
        // 弹窗打开瞬间先收掉正在播的头顶气泡；在屏期间新台词由 BattleHeadTalkUI.CoPlayLine 入口闸拦掉。
        if (BattleHeadTalkUI.Instance != null && BattleHeadTalkUI.Instance.IsShowing)
            BattleHeadTalkUI.Instance.HideNow();
        ui.Fill(newEq, oldEq);

        // 【2026-10-20 主人拍板】引导局抽到装备：替换确认弹窗也带引导 —— 圈住「换上新的」按钮，
        // 教玩家把新武器装上，点了才继续。非引导局不受影响（不弹提示）。
        TutorialHintUI guideHint = null;
        if (BattleManager.Instance != null && BattleManager.Instance.IsTutorialRun
            && ui._replaceBtn != null)
        {
            guideHint = TutorialHintUI.Ensure();
            guideHint.ShowHard("点「选取」，把这件新武器装上！", ui._replaceBtn.GetComponent<RectTransform>());
        }

        // 【2027-01-01 修问题①】弹窗期间暂停战斗演算（主人报「战斗继续跑，玩家站桩被怪围殴打输了 1-2」）：
        // 与死亡结算 / 剧情冻结同一机制 UnitsCanAct=false（双方停手、掉落拾取窗口停表），
        // 弹窗结束（玩家选择 / 超时自动选 / 剧情收窗 / 局收尾）后原值还原。
        // 只在「本来就能行动」时挂冻结：失败结算等冻结态本来就 false，不碰也不抢还原权。
        bool frozeUnits = false;
        var freezeBm = BattleManager.Instance;
        if (freezeBm != null && freezeBm.UnitsCanAct)
        {
            freezeBm.UnitsCanAct = false;
            frozeUnits = true;
        }

        float timeoutSec = (freezeBm != null && freezeBm.IsTutorialRun) ? TutorialTimeoutSec : TimeoutSec;
        float t = 0f;
        // 【2026-11-23】局已收尾（换关/回城/死亡/撤离）时当场退场 —— 同 WaitForContinue / CoStageShop
        // 的既有口径（`!_runClosed`），别让等待拖过换关，超时后 AutoPick 会把旧局的装备落进新局。
        // 【2027-01-01 D1 修】阵亡待复活（复活选择窗开着，_runClosed 仍 false）也算「不能再换装」：
        // 立刻当本窗退场，出循环后按作废处理（问题②：失败结算界面点「换上新」→ 冻结）。
        while (!ui._answered && t < timeoutSec && !IsRunClosed && !IsReviveChoiceOpen)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        // 只在「本就该能行动」时还原冻场：局已收尾 / 已在复活选择窗（死亡冻结）时不抢还原权，
        // 否则弹窗期间死了会把死亡冻场误解除（2027-01-01 D1 补）。
        if (frozeUnits && BattleManager.Instance != null && !IsRunClosed && !IsReviveChoiceOpen)
            BattleManager.Instance.UnitsCanAct = true;
        if (guideHint != null) guideHint.Hide();
        // 【2026-11-23 主人报「点下一关的时候能带到下一关替换上装备」】作废判定：
        // ① CloseIfOpen 已标记作废；② 局已收尾 / 主角阵亡待复活时，不管玩家是否点过按钮，一律作废不落装备。
        // 【2027-01-01 D1】补上 IsRunClosed / IsReviveChoiceOpen 两个无条件作废（原写法 _answered=true 时
        // 即使局已收尾仍照常穿装 → 在阵亡/收尾态走 EquipItem 全链）。
        bool discarded = ui._discarded || IsRunClosed || IsReviveChoiceOpen;
        bool result = discarded ? false : (ui._answered ? ui._answer : AutoPickByPower(newEq, oldEq));
        ui._discarded = false;
        // 【2026-10-12 主人报「点了换上新的，装备却没换上」】→ 三处诊断日志，下次一测就现形：
        // 看这里是「玩家选择=…」还是「超时」—— 若主人点了按钮但这里打的是超时，说明 Answer 没被触发（点击被吃/绑定丢失）。
        // ⚠️ 别把它写回跨行插值字符串：C# 9 报 CS8967（非逐字插值串里不能有换行）—— 拆成两个串再拼。
        string how = discarded
            ? (IsReviveChoiceOpen ? "主角阵亡待复活，本次抽奖作废" : "局已收尾，本次抽奖作废")
            : ui._answered
                ? "玩家选择=" + (result ? "换上新的" : "留着旧的")
                : "超时 " + timeoutSec + "s 未选择，按战力自动选=" + (result ? "换上新的" : "留着旧的");
        Debug.Log($"[EquipReplaceConfirm] 弹窗结束：{how}｜新={newEq?.equipName} 旧={oldEq?.equipName}");
        ui.Hide();
        onDone?.Invoke(discarded ? Outcome.Discarded : result ? Outcome.Replace : Outcome.KeepOld);
    }

    /// <summary>
    /// 【2026-12-27】城镇「装上 / 替换」确认：直接复用本替换弹窗（同一预制体、同一 Fill：新旧两栏 +
    /// 品质框 + 属性对比），不走战斗协程那套（无 60s 自动选、不接局末作废）。
    /// 点「替换/装上」回调 <paramref name="onReplace"/>，点「取消」回调 <paramref name="onCancel"/>；每次只回调一次。
    /// 弹窗建不起来返回 false（缺预制体已在 Ensure 里 LogError）。
    /// </summary>
    public static bool ShowTown(EquipInstance newEq, EquipInstance oldEq, string title, string okLabel, string hint,
        System.Action onReplace, System.Action onCancel = null, string keepLabel = null)
    {
        var ui = Ensure();
        if (ui == null)
        {
            Debug.LogError("[EquipReplaceConfirm] 城镇替换弹窗建不起来");
            return false;
        }
        ui.BeginTown(newEq, oldEq, title, okLabel, hint, onReplace, onCancel, keepLabel);
        return true;
    }

    /// <summary>
    /// 【2026-12-29】城镇「空槽装上」确认：用单装备弹窗预制体（EquipSlotNewConfirmPopup），
    /// ColumnOld 禁用自然不显示、按钮文案「装备 / 取消」。玩家可点取消不强制装备。
    /// 点「装备」回调 <paramref name="onEquip"/>，点「取消」回调 <paramref name="onCancel"/>。
    /// </summary>
    public static bool ShowTownSlotNew(EquipInstance newEq, string title, string okLabel, string hint,
        System.Action onEquip, System.Action onCancel = null)
    {
        var ui = Ensure(SlotNewPrefabPath);
        if (ui == null)
        {
            Debug.LogError("[EquipReplaceConfirm] 城镇单装备弹窗建不起来");
            return false;
        }
        ui.BeginTown(newEq, null, title, okLabel, hint, onEquip, onCancel);
        return true;
    }

    void BeginTown(EquipInstance newEq, EquipInstance oldEq, string title, string okLabel, string hint,
        System.Action onReplace, System.Action onCancel, string keepLabel = null)
    {
        _townMode = true;
        _townOnReplace = onReplace;
        _townOnCancel = onCancel;
        _answered = false;
        _answer = false;
        _discarded = false;
        _pendingNew = newEq;
        _pendingOld = oldEq;

        // 城镇层级：必须高于城镇弹窗段（TownPopup 900 / TownConfirm 910），否则被角色页等界面压住
        var canvas = GetComponent<Canvas>();
        if (canvas != null) UICanvasSetup.RefreshPopup(canvas, GameConfig.UiSort.TownConfirm);
        // Fill 先还原战斗默认文案，再覆盖成城镇场景文案；城镇不走战斗换装真值（那是 BattleBagSystem 的背包），
        // 用两张装备卡面预估之差当战力差（只有一个出口 EquipPowerDelta）。
        int townDelta = PowerCalc.EquipPowerDelta(newEq) - (oldEq != null ? PowerCalc.EquipPowerDelta(oldEq) : 0);
        Fill(newEq, oldEq, townDelta);
        if (_biaoti != null) _biaoti.text = string.IsNullOrEmpty(title) ? _defaultBiaoti : title;
        if (_replaceLabel != null) _replaceLabel.text = string.IsNullOrEmpty(okLabel) ? _defaultReplaceLabel : okLabel;
        if (_keepLabel != null) _keepLabel.text = string.IsNullOrEmpty(keepLabel) ? "取消" : keepLabel;
        if (_hint != null) _hint.text = hint ?? "";
    }

    /// <summary>局是否已收尾（唯一判据 = <see cref="BattleManager._runClosed"/>，每局开始自动复位）。</summary>
    static bool IsRunClosed => BattleManager.Instance != null && BattleManager.Instance._runClosed;

    /// <summary>主角阵亡待复活（复活选择窗开着）：战斗没正式收尾，但已不能再弹换装 / 穿装。【2027-01-01 D1】</summary>
    static bool IsReviveChoiceOpen => BattleManager.Instance != null && BattleManager.Instance.IsReviveChoiceOpen;

    /// <summary>
    /// 【2026-10-16 主人原话「如果玩家没点按钮 自动替换成战力高的」】超时/未选择时的兜底方向：
    /// 不再一刀切「留着旧的」，改按战力自动选强的一件。
    /// 【2026-10-20 方案 B】判据与弹窗「战力 ±N」、头顶飘字同一真值 <see cref="PowerCalc.EquipSwapPowerDelta"/>
    /// （换装净差，含顶掉旧件）；旧件为空 → 新件直接穿。
    /// 【2026-10-26 主人拍板「加了属性肯定得加战力」配套】d=0 打平时不再保守留旧，
    /// 退回 <see cref="EquipCompare"/> 品质&gt;星级&gt;强化&gt;词条数分高下（同分才留旧）——
    /// 否则「旧件 0 战力垃圾 vs 新件高品质减伤/吸血装」永远换不上，卡死装备成长。
    /// </summary>
    static bool AutoPickByPower(EquipInstance newEq, EquipInstance oldEq)
    {
        if (oldEq == null) return true;
        int d = PowerCalc.EquipSwapPowerDelta(newEq);
        if (d > 0) return true;
        if (d < 0) return false;
        // 【2026-10-26 主人拍板「加了属性肯定得加战力」配套】战力打平时（两件都没进口径的词条，
        // 或增量互相抵消）不再一刀切留旧的 —— 旧件可能是同品质垃圾、新件是高品质减伤/吸血装，
        // 永远换不上会卡装备成长。退回 EquipCompare 的品质>星级>强化>词条数口径分高下（同分留旧）。
        return EquipCompare.Compare(newEq, oldEq) > 0;
    }

    static EquipReplaceConfirmUI Ensure() => Ensure(PrefabPath);

    /// <summary>【2026-12-29】按预制体路径实例化弹窗（默认走替换弹窗，单装备模式走 SlotNewPrefabPath）。</summary>
    static EquipReplaceConfirmUI Ensure(string prefabPath)
    {
        if (_inst != null)
        {
            // 已有实例且路径一致 → 复用；路径不同（替换弹窗 ↔ 单装备弹窗）→ 先销毁旧实例再建新的
            if (_inst._loadedPrefabPath == prefabPath) return _inst;
            // 【2026-12-29 P4】Destroy 延迟到帧末，先隐藏旧实例，避免同帧新旧两个弹窗叠影
            _inst.gameObject.SetActive(false);
            Destroy(_inst.gameObject);
            _inst = null;
        }

        var prefab = Resources.Load<GameObject>(prefabPath);
        if (prefab == null)
        {
            // 不静默跳过（铁律 14）：没预制体就没得谈，交给上层按「留着旧的」放行
            Debug.LogError($"[EquipReplaceConfirm] 找不到预制体 Resources/{prefabPath}，" +
                           "请先在团结菜单跑 Tools → 装备 → 生成替换装备确认弹窗预制体");
            return null;
        }

        var go = Instantiate(prefab);
        go.name = "EquipReplaceConfirmPopup";
        // 【2026-10-14 主人拍板「以后的界面都要走摄像机模式」】prefab 自带的 Overlay Canvas
        // 实例化后套全项目统一规范（Screen Space - Camera + 925 层 + 根铺满），
        // 与 EvacuateConfirmPopupUI 同口径——不再裸 Overlay。DDOL 相机重绑已有场景钩子兜住。
        var canvas = go.GetComponent<Canvas>() ?? go.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.EquipReplaceConfirm);
        // 与 EvacuateConfirmPopup 同一套口径：不挂在 BattleUI 下、不随场景销毁
        DontDestroyOnLoad(go);
        var ui = go.GetComponent<EquipReplaceConfirmUI>() ?? go.AddComponent<EquipReplaceConfirmUI>();
        ui._loadedPrefabPath = prefabPath;
        return ui;
    }

    /// <summary>本实例加载时用的预制体路径（用于 Ensure 判断复用 vs 重建）。</summary>
    string _loadedPrefabPath;

    void Awake()
    {
        // 借壳实例化：本组件随后由 Destroy(stale) 单独清掉，别抢单例、更别毁掉整窗。
        if (BorrowShellInstantiating) return;
        if (_inst != null && _inst != this)
        {
            Destroy(gameObject);
            return;
        }
        _inst = this;
        BindRefs();
        Wire();
        if (_root != null) _root.SetActive(false);
    }

    // 【2026-11-22 解耦】订阅剧情开播：剧情只广播事件，本弹窗自己决定收起并结算，
    // 剧情系统不再直接点名 EquipReplaceConfirmUI（防将来换弹窗/改剧情时漏改这里）。
    void OnEnable()
    {
        // 只让真实例订阅：Awake 里被判定重复而 Destroy 的实例，_inst 不指向它，
        // 它这一帧仍会走 OnEnable —— 挡掉，防止同事件触发两次 CloseForStory。
        if (_inst == this) StoryDirector.StoryStarted += CloseForStory;
    }

    void OnDisable()
    {
        StoryDirector.StoryStarted -= CloseForStory;
    }

    void OnDestroy()
    {
        if (_inst == this) _inst = null;
    }

    void BindRefs()
    {
        if (_root == null) _root = transform.Find("Root")?.gameObject ?? gameObject;
        _title = Text_(FindDeep(_root.transform, "Title"));
        _verdict = Text_(FindDeep(_root.transform, "Verdict"));
        _replaceBtn = FindDeep(_root.transform, "ReplaceButton")?.GetComponent<Button>();
        _keepBtn = FindDeep(_root.transform, "KeepButton")?.GetComponent<Button>();
        _dimBtn = FindDeep(_root.transform, "Dim")?.GetComponent<Button>();
        // 【2026-12-27】城镇复用需要覆盖的文案节点（预制体真值启动时缓存一次，之后谁改都能还原）
        _biaoti = Text_(FindDeep(_root.transform, "biaoti"));
        _hint = Text_(FindDeep(_root.transform, "Hint"));
        _replaceLabel = Text_(FindDeep(FindDeep(_root.transform, "ReplaceButton"), "Label"));
        _keepLabel = Text_(FindDeep(FindDeep(_root.transform, "KeepButton"), "Label"));
        if (!_defaultsCached)
        {
            _defaultBiaoti = _biaoti != null ? _biaoti.text : null;
            _defaultHint = _hint != null ? _hint.text : null;
            _defaultReplaceLabel = _replaceLabel != null ? _replaceLabel.text : null;
            _defaultKeepLabel = _keepLabel != null ? _keepLabel.text : null;
            _defaultsCached = true;
        }
    }

    void Wire()
    {
        if (_replaceBtn != null)
        {
            _replaceBtn.onClick.RemoveAllListeners();
            _replaceBtn.onClick.AddListener(() => Answer(true));
        }
        if (_keepBtn != null)
        {
            _keepBtn.onClick.RemoveAllListeners();
            _keepBtn.onClick.AddListener(() => Answer(false));
        }
        // 【2026-12-31 主人拍板「点空白处关闭」】城镇弹窗点 Dim（空白遮罩）直接收窗：不替换也不卖出，新装备留在背包。
        // 战斗弹窗仍按 2026-10-20 口径：不响应空白点击，玩家必须二选一（超时按战力自动选）。
        if (_dimBtn != null)
        {
            _dimBtn.onClick.RemoveAllListeners();
            _dimBtn.onClick.AddListener(OnBlankClick);
        }
    }

    void OnBlankClick()
    {
        if (!_townMode) return;
        CloseTownSilently();
    }

    /// <summary>城镇弹窗静默收窗：清掉城镇回调再隐藏，不触发「替换/卖出」（空白点击、剧情开播共用）。</summary>
    void CloseTownSilently()
    {
        _townMode = false;
        _townOnReplace = null;
        _townOnCancel = null;
        Hide();
    }

    /// <summary>
    /// 只<b>填数据</b>，不碰排版：所有位置 / 字体 / 图片都是预制体里主人调好的。
    /// </summary>
    /// <param name="deltaOverride">非空时战力净差用它（城镇穿戴走卡面预估差），空走战斗换装真值。</param>
    void Fill(EquipInstance newEq, EquipInstance oldEq, int? deltaOverride = null)
    {
        BindRefs();
        Wire();
        // 每次填充先还原预制体默认文案（城镇复用会覆盖标题/提示/按钮文案，切回战斗不能带过去）
        if (_defaultsCached)
        {
            if (_biaoti != null) _biaoti.text = _defaultBiaoti;
            if (_hint != null) _hint.text = _defaultHint;
            if (_replaceLabel != null) _replaceLabel.text = _defaultReplaceLabel;
            if (_keepLabel != null) _keepLabel.text = _defaultKeepLabel;
        }

        if (_title != null) _title.text = "换上新装备吗？";
        Debug.Log($"[EquipReplaceConfirm] 弹窗打开：新={newEq?.equipName}({newEq?.templateId})｜旧={oldEq?.equipName}({oldEq?.templateId})");

        // 【2026-10-25 主人拍板「战力只要有提升就是新的装备好」】判定行文案 / 着色 / 战力行
        // 三者同源：唯一判据 = EquipSwapPowerDelta 换装净差（>0 新强 / <0 旧强 / =0 差不多），
        // 与超时自动选 AutoPickByPower、头顶飘字 / TotalPower 同一真值。
        // 旧判据 EquipCompare（品质>星级>强化）不看属性数值，曾出现「战力 -6 却说新的更强」的
        // 自相矛盾（2026-10-25 主人截图报障），弹窗不再用它；背包排序等场景仍可调用 EquipCompare。
        // 2026-10-11 的「着色与文案同一出口」拍板不变，只是出口从 EquipCompare 换成战力净差。
        int d = deltaOverride ?? PowerCalc.EquipSwapPowerDelta(newEq);
        bool newBetter = d > 0;
        if (_verdict != null)
        {
            // 【2026-10-13 改版】底部判定行不再塞「战力 ±N」（主人原话「不要在下面」「有点挤」）。
            // 战力差放进「新装备」栏内（见 FillColumn 的 ColumnNew 分支）。这里只留强弱结论 + 颜色。
            _verdict.text = d > 0 ? "新的更强" : d < 0 ? "现在这件更好" : "两件差不多";
            _verdict.color = newBetter ? new Color(0.55f, 0.95f, 0.60f) : new Color(0.95f, 0.72f, 0.45f);
        }

        // 战力 ±N，准备塞进「新装备」栏（主人拍板：不要在底部判定行）
        // 【2026-10-16 主人拍板】涨改成亮黄（RarityPalette.Gold #FFD959，原绿 PowerGain）；减仍红。
        // 【2026-10-20 方案 B】换成换装真值 EquipSwapPowerDelta（含顶掉旧件的净差），与头顶飘字/TotalPower 同源。
        // 2026-10-25 起 d 在上方已算好（判定行同源），这里直接复用，不重复模拟。
        string powerLine = d >= 0
            ? "<color=#" + ColorUtility.ToHtmlStringRGB(RarityPalette.Gold) + ">战力 +" + d + "</color>"
            : "<color=#" + ColorUtility.ToHtmlStringRGB(RarityPalette.PowerLoss) + ">战力 -" + (-d) + "</color>";

        FillColumn(_root.transform, "ColumnNew", newEq, oldEq, powerLine);
        FillColumn(_root.transform, "ColumnOld", oldEq, null, null);

        GameFonts.ApplyToHierarchy(_root.transform);
        if (_root != null)
        {
            _root.SetActive(true);
            transform.SetAsLastSibling();
        }
    }

    void FillColumn(Transform scope, string columnName, EquipInstance eq, EquipInstance compareTo, string powerLine)
    {
        var col = FindDeep(scope, columnName);
        if (col == null)
        {
            Debug.LogError($"[EquipReplaceConfirm] 预制体里缺少节点 {columnName}");
            return;
        }
        // 【2026-12-29 修正口径】旧装备栏显隐只按有无旧件运行时强制 SetActive（预制体默认激活值不参与判断）：
        // 有旧件显示左右对比（新 vs 旧）；没旧件（空槽单装备弹窗）保持禁用。
        if (columnName == "ColumnOld") col.gameObject.SetActive(eq != null);

        // 【2026-10-14 主人拍板】该部位没有旧装备时，右侧栏（ColumnOld）写「无」
        //（原「（空）」），不静默空白也不开天窗。
        string name = eq != null && !string.IsNullOrEmpty(eq.equipName) ? eq.equipName : "无";
        SetText(col, "Name", name);
        // 2026-10-11 主人拍板：稀有度文案走装备自己的真实档位（EquipUiText.RarityName），
        // 旧写法走 SkillRarityUtil(DraftPool.MapRarity) 会把「史诗(紫)」说成「传说」——
        // 名字按稀有度上色后就会变成「紫色的传说」，自相矛盾。
        // 2026-10-11 主人拍板：强化等级为 0 时**不显示「+0」**（主人原话「如果没有加就不要显示+0」）
        // 2026-11-23 主人拍板「武器装备不要出现星级」：删 ★N，只留稀有度（强化 >0 仍显示 +N）。
        SetText(col, "Info", eq == null ? ""
            : eq.enhanceLevel > 0
                ? $"{EquipUiText.RarityName(eq.rarity)}　+{eq.enhanceLevel}"
                : EquipUiText.RarityName(eq.rarity));
        // 2026-10-12 主人拍板：属性「一条一行、竖着往下排」，不再挤成一长串靠自动折行。
        // 条目内容与抽卡卡面同一处真源（DraftPool.FormatEquipDescLines），这里只换分隔符。
        // 【2026-10-13 改版】ColumnNew 传 compareTo=旧装备 → 同属性自动加 ▲/▼ 对比箭头。
        var descLines = eq != null
            ? DraftPool.FormatEquipDescLines(eq, columnName == "ColumnNew" ? compareTo : null)
            : new List<string>();
        SetText(col, "Desc", descLines.Count > 0 ? string.Join("\n", descLines.ToArray()) : "");

        var infoText = Text_(FindDeep(col, "Info"));
        if (infoText != null && eq != null) EquipUiText.ApplyRarityColor(infoText, eq.rarity);

        // 【2026-10-12 主人拍板】「不要代码动态修改，直接去改预制体」
        // → Name / Info / Desc 的**字号、对齐、行距、高度全部写在 EquipReplaceConfirmPrefabBuilder 里**，
        //   那个生成器是排版的唯一真源，本方法一行排版都不碰。要调排版：改 Builder → 重跑生成菜单。
        // 运行时只做两件事：填文本（Desc 用 \n 一条一行）+ 按稀有度上色（颜色是数据，不是排版）。
        var nameT = Text_(FindDeep(col, "Name"));
        if (nameT != null)
        {
            // 2026-10-11 主人拍板：装备名字的字色跟稀有度一致（与 Info 行同一个色表）
            if (eq != null) EquipUiText.ApplyRarityColor(nameT, eq.rarity);
        }

        // 图标走项目唯一出口，不自己拼路径
        var icon = FindDeep(col, "Icon")?.GetComponent<Image>();
        if (icon != null)
        {
            Sprite sp = eq != null ? EquipIcons.Resolve(eq) : null;
            icon.sprite = sp;
            icon.enabled = sp != null;
            // 2026-11-05 主人指令：传奇（金色）装备图标挂 SSU Shine 流光（空栏/普通件回默认材质）。
            // 弹窗是 DDOL 复用的，每次 Fill 都会走到这里，材质随品质正确复位。
            EquipRarityMaterials.Apply(icon, eq?.rarity);
        }

        // 2026-10-14 主人拍板：Iconbg（装备格子框）按装备稀有度换图，三色三档。
        // 白=普通 / 蓝=稀有（绿蓝紫都归它）/ 橙金=只有传奇。
        ApplyIconBg(col, eq);

        // 【2026-10-14 主人拍板】战力 ±N 移到 Iconbg 框里最下方的新节点 zhanli，
        // 只有「新获得装备」那栏有（旧装备栏不给）。不再塞进 Desc 文本末尾。
        ApplyPowerLine(col, columnName == "ColumnNew" ? powerLine : null);

        // 2026-10-10 主人：新获得的装备图标右上角要有个「新」字 —— 只有 ColumnNew 有，ColumnOld 明确关掉
        if (columnName == "ColumnNew")
            EnsureNewBadge(col, icon);
        else
            HideNewBadge(col);
    }

    /// <summary>
    /// 装备格子框（Iconbg）按稀有度换图 —— 三色三档，2026-10-14 主人拍板。
    ///
    /// <para>素材位置：<c>Assets/Resources/UI/Battle/zhaungbeitihuan/</c>（主人已放好，textureType=8 Sprite）。
    /// 白=普通 / 蓝=稀有 / 橙金=传奇。<b>只有传奇是橙金</b>（主人原话）；五档枚举里
    /// 绿/蓝/紫都归蓝框 —— 与战斗 HUD 头像框（<c>MercHireSession.LoadPortraitFrame</c>）
    /// 同一套三档思路，两套框图别混用。</para>
    ///
    /// <para>取不到资源只报 LogError 不兜底（铁律 12/14：不让缺资源的弹窗开天窗）。</para>
    /// </summary>
    const string IconBgDir = "UI/Battle/zhaungbeitihuan/";

    static void ApplyIconBg(Transform col, EquipInstance eq)
    {
        var bg = FindDeep(col, "Iconbg")?.GetComponent<Image>();
        if (bg == null) return;

        if (eq == null)
        {
            // 没有装备时不上框，避免留一张白底空框
            bg.sprite = null;
            bg.enabled = false;
            return;
        }

        bg.enabled = true;
        bg.sprite = LoadIconBg(eq.rarity);
    }

    /// <summary>
    /// 战力 ±N 写进 Iconbg 框里最下方的 <c>zhanli</c> 节点（2026-10-14 主人拍板：
    /// 「放到 Iconbg 框里最下方，我已经放好位置了，只有新获得装备有」）。
    /// <para><paramref name="powerLine"/> 为 null/空（旧装备栏、或没得算）→ 隐藏该节点，不留空行。
    /// 【2026-10-16 主人拍板】涨 = 亮黄（<see cref="RarityPalette.Gold"/>），跌仍红（PowerLoss）。
    /// 排版（字号/对齐/位置）在预制体里，代码一行不碰。</para>
    /// </summary>
    static void ApplyPowerLine(Transform col, string powerLine)
    {
        var tf = FindDeep(col, "zhanli");

        bool has = !string.IsNullOrEmpty(powerLine);
        if (tf == null)
        {
            // 【2026-10-16 主人拍板「找得到就不要报错」】zhanli 只挂在 ColumnNew 下（旧装备栏
            // 本来就没有这个节点），旧栏走过来 powerLine=null，找不到属正常，静默 return；
            // 只有「真要显示战力行却找不到节点」才是预制体真缺件，保留 LogError 不兜底。
            if (has)
                Debug.LogError("[EquipReplaceConfirm] 预制体里缺少节点 zhanli（战力行），请确认已放进 Iconbg 框内");
            return;
        }

        tf.gameObject.SetActive(has);
        if (!has) return;

        var text = Text_(tf);
        if (text != null) text.text = powerLine;
    }

    static Sprite LoadIconBg(Rarity r)
    {
        // 【2026-11-11 主人拍板「以后装备必走稀有度框体 统一下」】三档映射/路径收敛到
        // EquipRarityFrame.SpriteOf 唯一出口（本类不再私有一份映射；取不到资源出口内 LogError 不兜底）。
        // 历史口径照旧：白=普通 / 蓝=稀有紫绿 / 橙金=只有传奇；IconBgDir 常量保留作路径参照。
        return EquipRarityFrame.SpriteOf(r);
    }

    /// <summary>
    /// 「新」角标：挂在 ColumnNew 的 Icon 下、骑在图标右上角。
    /// 【2026-10-11 主人拍板】**不要红底**（主人原话「那个新字不要带红底了 只有一个新字」）→
    /// 预制体已有 NewMark（红底 Image）就禁掉它的 Image 只留文字；运行时补建也不再建 Image，只建白字黑描边。
    /// </summary>
    void EnsureNewBadge(Transform col, Image icon)
    {
        if (col == null) return;
        var exist = FindDeep(col, "NewMark");
        GameObject mark;
        if (exist != null)
        {
            mark = exist.gameObject;
            // 预制体自带的红底：整张禁用，只留「新」字
            var existImg = mark.GetComponent<Image>();
            if (existImg != null) existImg.enabled = false;
        }
        else
        {
            if (icon == null) return;
            var go = new GameObject("NewMark", typeof(RectTransform));
            go.transform.SetParent(icon.transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);   // 图标右上角
            rt.pivot = new Vector2(1f, 0.5f);
            // 【2026-10-12 主人拍板】y 8 → 5：新字再往下挪 3 个像素
            rt.anchoredPosition = new Vector2(10f, 5f);
            rt.sizeDelta = new Vector2(51f, 45f);

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text), typeof(Outline));
            labelGo.transform.SetParent(go.transform, false);
            var label = labelGo.GetComponent<Text>();
            label.text = "新";
            label.fontSize = 26;
            label.alignment = TextAnchor.MiddleCenter;
            // 【2026-10-12 主人拍板】新字要用红色（此前 10-11 拍板是白字黑描边，主人现在点名要红）
            label.color = new Color(0.92f, 0.15f, 0.15f);
            label.raycastTarget = false;
            // 红字压在图标上也要看得清，黑描边保留
            labelGo.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
            label.font = GameFonts.GetChinese();
            if (label.font == null) label.font = GameFonts.GetDefault();
            var lrt = labelGo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            mark = go;
        }
        mark.SetActive(true);
        mark.transform.SetAsLastSibling();
    }

    static void HideNewBadge(Transform col)
    {
        var old = FindDeep(col, "NewMark");
        if (old != null) old.gameObject.SetActive(false);
    }

    void Answer(bool replace)
    {
        Debug.Log($"[EquipReplaceConfirm] 玩家点击：{(replace ? "换上新的" : "留着旧的")}");
        _answer = replace;
        _answered = true;
        if (!_townMode) return;
        // 【2026-12-27】城镇模式：点一次即关窗并回调调用方（不再等 CoShow 轮询/超时）
        _townMode = false;
        var onReplace = _townOnReplace;
        var onCancel = _townOnCancel;
        _townOnReplace = null;
        _townOnCancel = null;
        Hide();
        if (replace) onReplace?.Invoke();
        else onCancel?.Invoke();
    }

    void Hide()
    {
        if (_root != null) _root.SetActive(false);
    }

    // ——— 小工具 ———

    static void SetText(Transform scope, string nodeName, string text)
    {
        var t = Text_(FindDeep(scope, nodeName));
        if (t != null) t.text = text;
    }

    static Text Text_(Transform t) => t != null ? t.GetComponent<Text>() : null;

    // 2026-10-11 删除本地 RarityName / RarityColor：
    // 两者都走 SkillRarityUtil(DraftPool.MapRarity)，把「史诗(紫)」归并显示成「传说」，
    // 且自己抄了一份色值（与 RarityPalette 对不上）。现在稀有度文案 = EquipUiText.RarityName、
    // 颜色 = EquipUiText.ApplyRarityColor，全项目一处改。旧实现不留（主人口径：不留开关）。

    static Transform FindDeep(Transform root, string name)
    {
        // 2026-10-28 收敛：实现已统一到 UiFind/UiFactory 唯一真源，此处保留私有签名以免动调用点
        return UiFind.Deep(root, name);
    }
}
