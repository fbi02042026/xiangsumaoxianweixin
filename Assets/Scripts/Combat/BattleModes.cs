using System;
using UnityEngine;

/// <summary>
/// 战斗模式基类：给出「普通玩法」的默认答案，子类只覆写自己不一样的那一项。
/// 这样新增玩法时，差异面被强制收窄到几个覆写点，不会散到核心里去。
/// </summary>
public abstract class BattleMode : IBattleMode
{
    public abstract BattleModeId Id { get; }

    public virtual string DisplayName => "冒险";

    public virtual bool IsPlayable => true;

    /// <summary>默认走正式关规则包；引导覆写为 <see cref="TutorialRules.Tutorial"/>。</summary>
    public virtual TutorialRules Rules => TutorialRules.Formal;

    public virtual bool DropsEquipment => true;

    /// <summary>默认不送免费抽 —— 主线靠「每关产出」走正常取舍，不该有无偿次数。</summary>
    public virtual int FreeEntryDraws => 0;

    /// <summary>
    /// 本模式通关/阵亡是否先播「战斗结果」界面（2026-10-24 主人拍板，口径详见
    /// <see cref="IBattleMode.UsesBattleResultScreen"/>）。默认播；不需要的模式在自己的类里覆写 false。
    /// </summary>
    public virtual bool UsesBattleResultScreen => true;

    /// <summary>
    /// 阵亡要不要弹「复活/返回」选择窗（含看广告复活档）。
    /// 【2026-10-29 主人拍板】与 UsesBattleResultScreen 解耦，默认跟随它（正式关/副本行为不变）；
    /// 无限裂隙覆写 true —— 通关不播结果屏，但死亡要有复活机会。
    /// </summary>
    public virtual bool OffersRevive => UsesBattleResultScreen;

    /// <summary>默认通关发局内抽奖币（主线：每关 +<c>COIN_PER_*</c>）。</summary>
    public virtual bool GrantsRunCoins => true;

    public virtual void BuildChapter(ChapterManager cm, int chapter)
    {
        if (cm == null)
        {
            Debug.LogError("[BattleMode] BuildChapter 失败：ChapterManager 为空");
            return;
        }
        cm.StartChapter(chapter);
    }

    /// <summary>
    /// 默认走主线结算（boss 弹通关选择 / 普通进下一关）。
    /// 需要别的结算的模式覆写本方法即可，核心不用改。
    /// </summary>
    public virtual void SettleStageClear(BattleManager bm)
    {
        if (bm == null)
        {
            Debug.LogError("[BattleMode] SettleStageClear 失败：BattleManager 为空");
            return;
        }
        bm.SettleNormalStageClear();
    }
}

/// <summary>主线冒险：正常章节推进，通关只发奖励道具（不掉装备）。</summary>
public sealed class NormalBattleMode : BattleMode
{
    public override BattleModeId Id => BattleModeId.Normal;
    public override string DisplayName => "主线冒险";

    /// <summary>
    /// 2026-10-09 主人拍板：关卡不再掉装备，通关只发奖励道具（金币 / 材料 / 抽奖币之类）；
    /// 装备的唯一产出来源改为抽奖（<c>DraftPool</c>）。
    /// 以后要开「武器副本」这类活动，就在那个模式里覆写 <c>DropsEquipment => true</c>，核心逻辑不用动。
    /// </summary>
    public override bool DropsEquipment => false;
}

/// <summary>
/// 金币副本：单场战斗，只掉金币，不推进主线，通关后清装回城。
/// 对应原来的 <c>IsGoldDungeon = true</c> 那一整套分支。
/// </summary>
public sealed class GoldDungeonBattleMode : BattleMode
{
    public override BattleModeId Id => BattleModeId.GoldDungeon;
    public override string DisplayName => "金币副本";

    /// <summary>
    /// 当前已开放（2026-10-23 主人拍板「活动副本一拆二」：冒险界面「活动副本」标签放开，
    /// 右侧活动列表金币/徽记两横条可选）。要再锁回去把这里改 false 即可，其他代码不用动。
    /// </summary>
    public override bool IsPlayable => true;

    public override bool DropsEquipment => false;

    /// <summary>
    /// 金币本开局免费抽 <see cref="SlotMachineDefs.GOLD_DUNGEON_FREE_DRAWS"/> 次（主人暂定 5）。
    /// 想调次数只改那一个常量，这里不动。
    /// </summary>
    public override int FreeEntryDraws => SlotMachineDefs.GOLD_DUNGEON_FREE_DRAWS;

    /// <summary>金币本通关不发局内抽奖币 —— 打完就结算回城、币随局清零，发了等于白发。</summary>
    public override bool GrantsRunCoins => false;

    public override void BuildChapter(ChapterManager cm, int chapter)
    {
        if (cm == null)
        {
            Debug.LogError("[BattleMode] 金币本 BuildChapter 失败：ChapterManager 为空");
            return;
        }
        cm.StartGoldDungeon(chapter);
    }

    /// <summary>
    /// 金币本结算：弹胜利结算面板，确认后清空本局所得并回城（不推进主线）。
    /// 以后「佣兵副本 / 武器副本 / 技能副本」照这个样子各写一个类：
    /// 发什么 + 之后去哪，都写在自己类里，核心一行不动。
    /// </summary>
    public override void SettleStageClear(BattleManager bm)
    {
        if (bm == null)
        {
            Debug.LogError("[BattleMode] 金币本 SettleStageClear 失败：BattleManager 为空");
            return;
        }
        // 【2026-10-23 主人拍板「打通前一难度才开下一难度」】通关即记录最高难度（死亡不通关不标记）
        ActivityDungeonRules.MarkCleared(bm.BattleDifficulty);
        // 【2026-10-27 主人拍板】战斗结果已在统一门播过，不再二次弹「战斗结算」——直接回城
        bm.EndRunAndReturnToTown();
    }
}

/// <summary>
/// 徽记副本（2026-10-23 主人拍板「活动副本一拆二」）：单场战斗，通关只掉随机职业徽记
/// （发放走 <c>MercGrowInventory.GrantBadgeDungeonDrops</c>），不推进主线、不发金币/碎片/道具。
/// 结构照抄 <see cref="GoldDungeonBattleMode"/>；不占冒险界面按钮位（SlotTable 不加位），
/// 入口 = <c>AdventureUI.EnterBadgeDungeon()</c>（本期不接按钮，留给以后的 UI）。
/// </summary>
public sealed class BadgeDungeonBattleMode : BattleMode
{
    public override BattleModeId Id => BattleModeId.BadgeDungeon;
    public override string DisplayName => "徽记副本";

    /// <summary>
    /// 徽记本不经 SlotTable 按钮（SlotTable[4] = 金币本），进本由 AdventureUI 活动列表置
    /// PendingBadgeDungeon 决定，本属性无消费点；保持 false 不代表入口被锁。
    /// </summary>
    public override bool IsPlayable => false;

    public override bool DropsEquipment => false;

    /// <summary>开局免费抽 5 次（2026-10-23 主人拍板「活动副本和无限都是一开始抽五次」，与金币本同框架，进局清零）。</summary>
    public override int FreeEntryDraws => SlotMachineDefs.BADGE_DUNGEON_FREE_DRAWS;

    /// <summary>照抄金币本：打完就结算回城、币随局清零，不发局内抽奖币（🔴 徽记副本不给金币）。</summary>
    public override bool GrantsRunCoins => false;

    public override void BuildChapter(ChapterManager cm, int chapter)
    {
        if (cm == null)
        {
            Debug.LogError("[BattleMode] 徽记副本 BuildChapter 失败：ChapterManager 为空");
            return;
        }
        cm.StartBadgeDungeon(chapter);
    }

    /// <summary>照抄金币本结算：弹胜利结算面板，确认后回城（不推进主线）。</summary>
    public override void SettleStageClear(BattleManager bm)
    {
        if (bm == null)
        {
            Debug.LogError("[BattleMode] 徽记副本 SettleStageClear 失败：BattleManager 为空");
            return;
        }
        // 【2026-10-23 主人拍板】与金币本同款：通关记录最高难度（金币/徽记共用活动标签进度）
        ActivityDungeonRules.MarkCleared(bm.BattleDifficulty);
        // 【2026-10-27 主人拍板】战斗结果已在统一门播过，不再二次弹「战斗结算」——直接回城
        bm.EndRunAndReturnToTown();
    }
}

/// <summary>
/// 卷轴副本（2026-10-24 主人拍板「第三章通关开启 · 每周五 · 每次15体力 · 每日2次」）：
/// 单场战斗，通关只掉招募卷轴（发放走 <c>MercGrowInventory.GrantScrollDungeonDrops</c>），
/// 不推进主线、不发金币/碎片/道具/装备。
/// 结构照抄 <see cref="BadgeDungeonBattleMode"/>；不占 SlotTable 位，
/// 入口 = 冒险页活动列表「卷轴」横条（prefab 已摆，Info 文案「招募卷轴每周五开启」）。
/// </summary>
public sealed class ScrollDungeonBattleMode : BattleMode
{
    public override BattleModeId Id => BattleModeId.ScrollDungeon;
    public override string DisplayName => "卷轴副本";

    /// <summary>不经 SlotTable 按钮（无按钮位），进本由 AdventureUI 活动列表选中态置 PendingScrollDungeon 决定；本属性无消费点。</summary>
    public override bool IsPlayable => false;

    public override bool DropsEquipment => false;

    /// <summary>开局免费抽 5 次（与金币/徽记同框架「活动副本开局抽五次」，进局清零）。</summary>
    public override int FreeEntryDraws => SlotMachineDefs.SCROLL_DUNGEON_FREE_DRAWS;

    /// <summary>照抄金币/徽记本：打完就结算回城、币随局清零，不发局内抽奖币（🔴 卷轴副本不给金币）。</summary>
    public override bool GrantsRunCoins => false;

    public override void BuildChapter(ChapterManager cm, int chapter)
    {
        if (cm == null)
        {
            Debug.LogError("[BattleMode] 卷轴副本 BuildChapter 失败：ChapterManager 为空");
            return;
        }
        cm.StartScrollDungeon(chapter);
    }

    /// <summary>照抄金币/徽记本结算：弹胜利结算面板，确认后回城（不推进主线）。</summary>
    public override void SettleStageClear(BattleManager bm)
    {
        if (bm == null)
        {
            Debug.LogError("[BattleMode] 卷轴副本 SettleStageClear 失败：BattleManager 为空");
            return;
        }
        // 与金币/徽记本同款：通关记录最高难度（三本共用活动标签进度）
        ActivityDungeonRules.MarkCleared(bm.BattleDifficulty);
        // 【2026-10-27 主人拍板】战斗结果已在统一门播过，不再二次弹「战斗结算」——直接回城
        bm.EndRunAndReturnToTown();
    }
}

/// <summary>
/// 礼物副本（2026-10-26 主人拍板「新加一个掉落礼物的活动副本周六开启」）：
/// 单场战斗，通关只掉好感礼物（发放走 <c>MercGrowInventory.GrantGiftDungeonDrops</c>，难度越高掉越多），
/// 不推进主线、不发金币/碎片/道具/装备。
/// 结构照抄 <see cref="ScrollDungeonBattleMode"/>；不占 SlotTable 位，
/// 入口 = 冒险页活动列表「礼物」横条（代码克隆卷轴条生成，AdventureUI.EnsureGiftRow）。
/// </summary>
public sealed class GiftDungeonBattleMode : BattleMode
{
    public override BattleModeId Id => BattleModeId.GiftDungeon;
    public override string DisplayName => "礼物副本";

    /// <summary>不经 SlotTable 按钮（无按钮位），进本由 AdventureUI 活动列表选中态置 PendingGiftDungeon 决定；本属性无消费点。</summary>
    public override bool IsPlayable => false;

    public override bool DropsEquipment => false;

    /// <summary>开局免费抽 5 次（与金币/徽记/卷轴同框架「活动副本开局抽五次」，进局清零）。</summary>
    public override int FreeEntryDraws => SlotMachineDefs.GIFT_DUNGEON_FREE_DRAWS;

    /// <summary>照抄前三本：打完就结算回城、币随局清零，不发局内抽奖币（🔴 礼物副本不给金币）。</summary>
    public override bool GrantsRunCoins => false;

    public override void BuildChapter(ChapterManager cm, int chapter)
    {
        if (cm == null)
        {
            Debug.LogError("[BattleMode] 礼物副本 BuildChapter 失败：ChapterManager 为空");
            return;
        }
        cm.StartGiftDungeon(chapter);
    }

    /// <summary>照抄前三本结算：弹胜利结算面板，确认后回城（不推进主线）。</summary>
    public override void SettleStageClear(BattleManager bm)
    {
        if (bm == null)
        {
            Debug.LogError("[BattleMode] 礼物副本 SettleStageClear 失败：BattleManager 为空");
            return;
        }
        // 与前三本同款：通关记录最高难度（四本共用活动标签进度）
        ActivityDungeonRules.MarkCleared(bm.BattleDifficulty);
        // 【2026-10-27 主人拍板】战斗结果已在统一门播过，不再二次弹「战斗结算」——直接回城
        bm.EndRunAndReturnToTown();
    }
}

/// <summary>
/// 羁绊副本（2026-10-27 主人拍板「照礼物副本框架」）：好感满的佣兵专属单场 Elite 关。
/// 该佣兵强制进玩家队伍（RunDraftDirector.EnsureBondMercInLoadout），难度固定（不开放选择，≈5~7 章强度），
/// 一次性通关后该佣兵血/攻/防/魔攻/魔防永久 ×1.5（乘区在 MercRosterDefs 属性公式内按 hireId 判）+ 奖励钻石（见 SettleStageClear）。
/// 结构照抄 <see cref="GiftDungeonBattleMode"/>；不占 SlotTable 位，入口 = 好感界面「羁绊地图」按钮
/// （MercFavorUI.OnBondClicked 置 PendingBondDungeon / PendingBondHireId）。
/// </summary>
public sealed class BondDungeonBattleMode : BattleMode
{
    public override BattleModeId Id => BattleModeId.BondDungeon;
    public override string DisplayName => "羁绊副本";

    /// <summary>不经 SlotTable 按钮（无按钮位），进本由好感界面按钮置 PendingBondDungeon 决定；本属性无消费点。</summary>
    public override bool IsPlayable => false;

    public override bool DropsEquipment => false;

    /// <summary>羁绊副本是专属剧情关，不送局内抽奖币（照礼物本口径）。</summary>
    public override int FreeEntryDraws => 0;

    /// <summary>打完就结算回城、币随局清零，不发局内抽奖币。</summary>
    public override bool GrantsRunCoins => false;

    public override void BuildChapter(ChapterManager cm, int chapter)
    {
        if (cm == null)
        {
            Debug.LogError("[BattleMode] 羁绊副本 BuildChapter 失败：ChapterManager 为空");
            return;
        }
        cm.StartBondDungeon(chapter);
    }

    /// <summary>
    /// 通关结算：首次通关 → 标记羁绊已建立 + 发钻石；随后弹胜利结算回城。
    /// 属性 ×1.5 是永久存档乘区，由 MercRosterDefs 属性公式按 hireId 判定，这里只负责"一次性标记 + 钻石"。
    /// 二次进入（已通关）不应再发奖——但入口按钮已置灰，正常走不到这里。
    /// </summary>
    public override void SettleStageClear(BattleManager bm)
    {
        if (bm == null)
        {
            Debug.LogError("[BattleMode] 羁绊副本 SettleStageClear 失败：BattleManager 为空");
            return;
        }
        string hid = bm.BondMercHireId;
        var data = SaveSystem.Instance?.Data;
        if (!string.IsNullOrEmpty(hid) && data != null && !data.IsMercBondCleared(hid))
        {
            data.MarkMercBondCleared(hid);
            MercRosterDefs.MercRarity rarity = MercRosterDefs.MercRarity.Common;
            if (!MercRosterDefs.TryGetByHireId(hid, out var mdef))
                Debug.LogError($"[BondDungeon] 花名册查不到 {hid}，钻石按普通档发放");
            else
                rarity = mdef.Rarity;
            int diamond = MercFavorDefs.BondClearDiamondOf(rarity);
            ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, diamond, save: true, notify: true);
            Debug.Log($"[BondDungeon] 羁绊通关：{hid}（{rarity}）已标记 + 钻石{diamond}");
        }
        // 【T11】通关回城自动重开好感界面（不跳冒险页）；收尾剧情播完再回城。
        // 【T10】通关后剧情照 FinaleBattleMode 先例：Boss 死 → 剧情 → 回城。
        MercFavorUI.PendingOpenAfterBattleHireId = hid;
        BondDungeonStoryBeats.PlayClear(bm.EndRunAndReturnToTown);
    }
}

/// <summary>
/// 支线岛（2026-10-23 合并方案「岛壳用 2 岛依次解锁 + 岛内容用单 Boss 特殊关」）：
/// 单场 Boss 战，10 体力/次，产出 = 固定局外金币 + 天赋石（SideIslandDefs 按岛定）
/// 装备不掉（2026-10-30 主人拍板 DropsEquipment=false，原宝箱三选一链停用）。
/// 不推进主线、不发关卡任务金/关卡金（各自 gate 见 Settlement/Waves 的 IsSideIsland 分支）。
/// 通关 → MarkSideIslandCleared + EnsureForkRoll 派第二岛（洗牌袋）。
/// 结构照抄 <see cref="BadgeDungeonBattleMode"/>；不占 SlotTable 位，入口 = 冒险页支线岛点击。
/// </summary>
public sealed class SideIslandBattleMode : BattleMode
{
    public override BattleModeId Id => BattleModeId.SideIsland;
    public override string DisplayName => "支线岛";

    /// <summary>不经 SlotTable 按钮（无按钮位），进本由支线岛点击置 PendingSideIsland 决定；本属性无消费点。</summary>
    public override bool IsPlayable => false;

    /// <summary>岛不掉装备（2026-10-30 主人拍板：支线不给装备；金币/天赋石仍走 SettleIslandRewards）。</summary>
    public override bool DropsEquipment => false;  // 2026-10-30 主人拍板：支线不给装备

    /// <summary>单场结算回城、币随局清零 → 不发局内抽奖币（照金币/徽记本口径）；击杀掉币照常（局内构筑用）。</summary>
    public override bool GrantsRunCoins => false;

    public override void BuildChapter(ChapterManager cm, int chapter)
    {
        if (cm == null)
        {
            Debug.LogError("[BattleMode] 支线岛 BuildChapter 失败：ChapterManager 为空");
            return;
        }
        // 【2026-11-08 同类坑补齐（照 endlessRun 快照口径）】PendingSideIsland 在 StartNewRunInternal
        // 里已被读后即清（捕获进 SideIslandId，见 BattleManager「读完即清」段），而本方法在其之后才跑
        //（BattleManager.cs Mode.BuildChapter）→ 实时再读恒为 0，永远钳到岛1（派到岛2/3/4 进本也全是岛1）。
        // 改读进本捕获值 SideIslandId，与结算链同源。
        cm.StartSideIsland(BattleManager.Instance != null ? BattleManager.Instance.SideIslandId : 0);
    }

    /// <summary>岛结算：发岛奖励（金币/天赋石/标记通关/派第二岛）→ 胜利结算面板 → 回城。</summary>
    public override void SettleStageClear(BattleManager bm)
    {
        if (bm == null)
        {
            Debug.LogError("[BattleMode] 支线岛 SettleStageClear 失败：BattleManager 为空");
            return;
        }
        SettleIslandRewards(bm);
        // 本局战斗内金币统一落回城镇钱包（统一门 FinishStageAfterPortalReached 的 PersistBattleGold
        // 早于本方法，这里补一次写回，覆盖结算期间新增的部分）。
        // 岛通关奖励已改为冒险日志手动领取，不再进 GoldEarned / GrantRunGold。
        // resetPool 默认 true = 局末清账口径；增量由 _earnedPaidGold 水位防重，不会双发。
        bm.PersistBattleGold();
        // 【2026-10-27 主人拍板】战斗结果已在统一门播过，不再二次弹「战斗结算」——直接回城
        bm.EndRunAndReturnToTown();
    }

    /// <summary>
    /// 岛通关结算：只标记通关 + 派第二岛（洗牌袋；已派满时内部幂等直接返回）。
    /// 奖励改到冒险日志手动领取，此处不再发局外金币/天赋石。缺真值（岛定义/存档）→ LogError 后 early return（铁律 14）。
    /// </summary>
    static void SettleIslandRewards(BattleManager bm)
    {
        var isl = SideIslandDefs.Get(bm.SideIslandId);
        var data = SaveSystem.Instance?.Data;
        if (isl == null || data == null)
        {
            Debug.LogError($"[支线岛] 结算失败：岛定义或存档缺失（islandId={bm.SideIslandId}）——只回城不发奖（缺真值不兜底）");
            return;
        }

        // 标记通关（一次性打完锁，跨周目持久）+ 派第二岛（洗牌袋；已派满时内部幂等直接返回）
        data.MarkSideIslandCleared(isl.id);
        ChapterRouteTable.EnsureForkRoll(data);
        SaveSystem.Instance?.Save();
        Debug.Log($"[支线岛] 「{isl.name}」已标记通关，奖励待冒险日志领取");
    }
}

/// <summary>
/// 终章追查关（2026-10-23 主人拍板「最后一关后剧情二选一，选完再出几关进完整剧情」）：
/// 选「追查真相」后解锁的 2 个旁挂剧情关（FinaleDefs），打完接完整揭底演出。
/// 产出照主线普通关（材料/关卡金，act=8 曲线）；不掉装备（DropsEquipment=false）、
/// 不发局内抽奖币（单场结算回城）。不推进主线（ChapterManager.OnStageComplete 有 IsFinale 门）。
/// 结构照抄 <see cref="SideIslandBattleMode"/>；不占 SlotTable 位，
/// 入口 = 冒险页追查入口（AdventureUI 终章分支解锁后出现）。
/// </summary>
public sealed class FinaleBattleMode : BattleMode
{
    public override BattleModeId Id => BattleModeId.Finale;
    public override string DisplayName => "终章追查";

    /// <summary>不经 SlotTable 按钮（无按钮位），进本由追查入口置 PendingFinaleStage 决定；本属性无消费点。</summary>
    public override bool IsPlayable => false;

    /// <summary>剧情关不掉装备（2026-10-23 主人未定掉落 → 先关；要开改这一行）。</summary>
    public override bool DropsEquipment => false;

    /// <summary>单场结算回城、币随局清零 → 不发局内抽奖币（照金币/徽记/支线岛口径）。</summary>
    public override bool GrantsRunCoins => false;

    /// <summary>终章追查关不播战斗结果界面（2026-10-24 架构决策）：通关后紧接着播揭底剧情
    /// （<c>ChapterStoryBeats.PlayFinaleMid / PlayFinaleFinale</c>），插结果界面会打断剧情节奏；主人可点名开启。</summary>
    public override bool UsesBattleResultScreen => false;

    public override void BuildChapter(ChapterManager cm, int chapter)
    {
        if (cm == null)
        {
            Debug.LogError("[BattleMode] 追查关 BuildChapter 失败：ChapterManager 为空");
            return;
        }
        // 【2026-11-08 同类坑补齐（照支线岛同款）】PendingFinaleStage 已被 StartNewRunInternal 读后即清
        //（捕获进 FinaleStageId），此处实时再读恒为 0 → 永远钳到关1。改读进本捕获值，与结算链同源。
        cm.StartFinaleStage(BattleManager.Instance != null ? BattleManager.Instance.FinaleStageId : 0);
    }

    /// <summary>
    /// 追查关结算：标记通关 → 播关后剧情（第 1 关=揭底中段 / 第 2 关=完整揭底，战斗场景内播）
    /// → 胜利结算面板 → 回城。缺真值（关定义/存档）→ LogError 只回城（铁律 14）。
    /// </summary>
    public override void SettleStageClear(BattleManager bm)
    {
        if (bm == null)
        {
            Debug.LogError("[BattleMode] 追查关 SettleStageClear 失败：BattleManager 为空");
            return;
        }
        var st = FinaleDefs.Get(bm.FinaleStageId);
        var data = SaveSystem.Instance?.Data;
        if (st == null || data == null)
        {
            Debug.LogError($"[终章追查] 结算失败：关定义或存档缺失（stageId={bm.FinaleStageId}）——只回城不标记（缺真值不兜底）");
            bm.ShowVictorySettlementThen(bm.EndRunAndReturnToTown);
            return;
        }

        data.MarkFinaleStageCleared(st.id);
        SaveSystem.Instance?.Save();
        Debug.Log($"[终章追查] 「{st.name}」通关（{data.finaleClearedIds.Count}/{FinaleDefs.Count}）");

        // 关后剧情：战斗场景内播（照主线战后剧情的位置），播完走胜利结算 → 回城
        Action after = () => bm.ShowVictorySettlementThen(bm.EndRunAndReturnToTown);
        if (st.id == 1) ChapterStoryBeats.PlayFinaleMid(after);
        else ChapterStoryBeats.PlayFinaleFinale(after);
    }
}

/// <summary>活动副本种类（2026-10-23 拆二：金币/徽记 + 2026-10-24 加卷轴 + 2026-10-26 加礼物）。四本共用难度进度，各算各的开放日/每日次数。</summary>
public enum ActivityDungeonKind
{
    /// <summary>金币副本：周一/三/六，每次 10 体力，只掉金币。</summary>
    Gold,
    /// <summary>徽记副本：周二/四/日，每次 10 体力，只掉随机职业徽记。</summary>
    Badge,
    /// <summary>卷轴副本：周五，每次 15 体力，只掉招募卷轴（2026-10-24 主人拍板）。</summary>
    Scroll,
    /// <summary>礼物副本：周六，每次 10 体力，只掉好感礼物（2026-10-26 主人拍板）。</summary>
    Gift
}


/// <summary>
/// 新手引导：不走 UI 入口，由剧情触发（<c>StoryProgress.ShouldStartTutorialBattle()</c>）。
/// 它那二十多个特例旗标已集中在 <see cref="TutorialRules.Tutorial"/>，本类只负责把它们挂到模式上。
/// 建关仍走 <c>StartChapter</c>（与现状一致：引导局 IsGoldDungeon 恒为 false）。
/// </summary>
public sealed class TutorialBattleMode : BattleMode
{
    public override BattleModeId Id => BattleModeId.Tutorial;
    public override string DisplayName => "新手引导";
    public override TutorialRules Rules => TutorialRules.Tutorial;

    // 【2026-10-14 主人拍板】不覆写 FreeEntryDraws（保持基类 0）：引导三拍照常**扣钱**，
    // 钱由引导启动金兜住（旧价 80：80+88+97=265；2026-10-23 改价 40 起、每抽 +10 后三拍 40+50+60=150，
    // 引导启动金同日 270 → 200，200 ≥ 150 仍兜得住，见 SlotMachineDefs.TUTORIAL_STARTER_COINS）。
    // 10-13 那版「引导三拍免费抽」已删，不留开关。
}

/// <summary>
/// 竞技场挑战（2026-10-30 主人拍板「竞技场真战斗」）：单场 Elite 战斗，胜负=真实战斗；
/// 敌方 = 机器人佣兵镜像小队（ArenaEnemySpawner 生成，替代常规怪波）。
/// 打赢换位+积分+金币 WinGold 照发+200（2026-10-30 16:45 拍板恢复，
/// 结算见 BattleManager.FinishStageAfterPortalReached 统一门 → ArenaRules.ApplyBattleOutcome），
/// 打输 +10 安慰奖不掉名（无复活，死亡链对 OffersRevive=false 直接走死亡收尾）。
/// 进本照金币本构筑（开局免费抽 5 次）；掷骰制停用，保底/熔断/新手必赢改「对手战力压制/放水」
///（ArenaRules.GetValvePowerMultiplier，只在组队路径生效）。
/// 结构照抄 <see cref="GoldDungeonBattleMode"/>；不占 SlotTable 位，
/// 入口 = 竞技场弹窗「对战」（ArenaPopupUI.OnJobPicked 置 PendingArenaRowIdx）。
/// </summary>
public sealed class ArenaBattleMode : BattleMode
{
    public override BattleModeId Id => BattleModeId.Arena;
    public override string DisplayName => "竞技场挑战";

    /// <summary>不经 SlotTable 按钮（无按钮位），进本由竞技场弹窗置 PendingArenaRowIdx 决定；本属性无消费点。</summary>
    public override bool IsPlayable => false;

    public override bool DropsEquipment => false;

    /// <summary>开局免费抽 5 次（主人拍板「进本照金币本构筑」，引用现有常量不新造；进局清零）。</summary>
    public override int FreeEntryDraws => SlotMachineDefs.GOLD_DUNGEON_FREE_DRAWS;

    /// <summary>照金币本：打完就结算回城、币随局清零，不发局内抽奖币。</summary>
    public override bool GrantsRunCoins => false;

    /// <summary>UsesBattleResultScreen 用基类 true：胜负结果界面都播（胜利=原面板+积分格，失败=只有图零改动）。</summary>

    /// <summary>🔴 竞技场不给复活（2026-10-30 主人拍板「输了不给复活直接判负」）；
    /// 死亡链 <see cref="BattleManager.CanOfferRevive"/> 对 false 直接走死亡收尾。</summary>
    public override bool OffersRevive => false;

    public override void BuildChapter(ChapterManager cm, int chapter)
    {
        if (cm == null)
        {
            Debug.LogError("[BattleMode] 竞技场 BuildChapter 失败：ChapterManager 为空");
            return;
        }
        cm.StartArena(chapter);
    }

    /// <summary>
    /// 竞技场结算：胜负落账（ApplyBattleOutcome）与积分格组装已在统一门（胜利）/死亡链（失败）做完，
    /// 这里只负责回城（照金币本口径，不推进主线）。
    /// 【2026-10-31 主人拍板「从竞技场返回的时候回到竞技场界面」】回城后自动重开竞技场弹窗
    ///（消费点 = TownHubController.Start，先例 = TownHubController.PendingOpenAdventure）。
    /// </summary>
    public override void SettleStageClear(BattleManager bm)
    {
        if (bm == null)
        {
            Debug.LogError("[BattleMode] 竞技场 SettleStageClear 失败：BattleManager 为空");
            return;
        }
        ArenaPopupUI.PendingOpenAfterBattle = true;
        bm.EndRunAndReturnToTown();
    }
}

/// <summary>
/// 无限裂隙（UI「无限裂隙」，冒险界面下标 2，原占位名「迷宫探索」）。
/// 玩法（2026-11-14 口径）：每天 2 次机会 × 15 体力（见 StaminaSystem.ENDLESS_RIFT_COST）；
/// **进本时扣 1 次机会**（TryConsumeEnter），通关不扣、一直续层到死亡 / 撤离 ——
/// 「一次进本死亡再出来算一次」（ConsumeStageClear 保留恒 true，便于回退旧口径）；
/// 免费抽**每层固定 3 次**（2026-11-15 口径，额度每层清零，见 SlotMachineDefs.EndlessFreeDrawsForRun；
/// 通关补贴抽奖币已停发；定向抽不开启，抽奖价格按本局已抽数递增）；
/// 难度走 10 层一节的上升锯齿（每层 +8%、第 6 关过渡降、第 10 层高潮、换节回落，见 GameConfig.EndlessDifficultyMul）；
/// 层类型固定排布（2026-11-14 主人拍板）：5/15/25… = 精英、10/20/30… = BOSS（也是存档点）、其余全普通；
/// **宝箱结算完不开传送门直接进下层**（裂隙专属，主线/活动本传送门照旧，见 StageClearRewardDirector）；
/// 首通奖励（金币+天赋石）一次性、宝箱掉落每次都发；重置进度后重打旧层只发 30% 金币（天赋石不发）；
/// 死亡/撤离当层不发、已通层保留；下次从存档点 +1 层开打；每 5 层换一套场景背景（轮换现有 8 章资源）；
/// 层间黑屏过场字幕「第 N 层」。佣兵/技能跨层保留，直到死亡退出。
/// 施工文档：Docs/无限裂隙副本_待办任务清单.md
/// </summary>
public sealed class EndlessBattleMode : BattleMode
{
    public override BattleModeId Id => BattleModeId.Endless;
    public override string DisplayName => "无限裂隙";
    public override bool IsPlayable => true;

    /// <summary>
    /// 【2026-11-15 主人口径「每层抽3次」】每层固定 3 次免费抽，唯一出口
    /// <see cref="SlotMachineDefs.EndlessFreeDrawsForRun"/>；额度每层由 CoStageEntryDraft 清零。
    /// </summary>
    public override int FreeEntryDraws => SlotMachineDefs.EndlessFreeDrawsForRun(
        BattleManager.Instance != null
            ? BattleManager.Instance.EndlessRiftStage - BattleManager.Instance.EndlessRiftEntryStage
            : 0,
        BattleManager.Instance != null
            ? BattleManager.Instance.EndlessRiftEntryStage
            : 1);

    /// <summary>局内金币照发：免费抽完后玩家用局内金币继续抽构筑</summary>
    public override bool GrantsRunCoins => true;

    /// <summary>无限裂隙不播战斗结果界面（2026-10-24 主人拍板）：每层通关即有累计奖励，
    /// 过层直接走 <see cref="BattleManager.SettleEndlessStageClear"/> 的宝箱/首通/续层链；阵亡也直接进遗产结算。</summary>
    public override bool UsesBattleResultScreen => false;

    /// <summary>【2026-11-02 主人拍板「死亡只能返回」】裂隙**不给**复活窗 —— 死了直接收局回城，
    /// 下次进本由 <c>AdventureUI.AskEndlessStartChoice</c> 问「要不要从保存点继续」。
    /// （2026-10-29 曾开过这道门，含看广告档；现在整条撤掉，ReviveQuota 额度不消耗。）</summary>
    public override bool OffersRevive => false;

    public override void BuildChapter(ChapterManager cm, int chapter)
    {
        if (cm == null)
        {
            Debug.LogError("[BattleMode] 无限裂隙 BuildChapter 失败：ChapterManager 为空");
            return;
        }
        // chapter 参数对无限裂隙无意义：起始层由存档进度（记录点+1）决定
        cm.StartEndlessRift(EndlessRiftRules.StartStage());
    }

    /// <summary>每层通关 → 无限裂隙专属结算（首通/宝箱/续层/记录点双选），核心不动</summary>
    public override void SettleStageClear(BattleManager bm)
    {
        if (bm == null)
        {
            Debug.LogError("[BattleMode] 无限裂隙 SettleStageClear 失败：BattleManager 为空");
            return;
        }
        bm.SettleEndlessStageClear();
    }
}


/// <summary>
/// 世界 BOSS（UI「BOSS挑战」）。主人已定位这条路是世界 boss，玩法待实现。
/// 与无限关卡同理：先占位置、锁入口。
/// </summary>
public sealed class WorldBossBattleMode : BattleMode
{
    public override BattleModeId Id => BattleModeId.WorldBoss;
    public override string DisplayName => "BOSS挑战";
    public override bool IsPlayable => false;
}

/// <summary>
/// 占位模式：UI 上有按钮但还没定位成哪种玩法（目前是「每日副本」）。
/// 明确 <see cref="IsPlayable"/> = false，在入口处就拦下，不会漏进战斗核心。
/// </summary>
public sealed class PlaceholderBattleMode : BattleMode
{
    public override BattleModeId Id => BattleModeId.None;
    public override string DisplayName => "未开放";
    public override bool IsPlayable => false;
}

/// <summary>
/// 模式注册表。<b>加新玩法 = 这里加一行 + 新建一个 BattleMode 子类</b>，核心不动。
/// </summary>
public static class BattleModes
{
    public static readonly NormalBattleMode Normal = new NormalBattleMode();
    public static readonly GoldDungeonBattleMode GoldDungeon = new GoldDungeonBattleMode();
    public static readonly BadgeDungeonBattleMode BadgeDungeon = new BadgeDungeonBattleMode();   // 2026-10-23 徽记副本（不占 SlotTable 位）
    public static readonly ScrollDungeonBattleMode ScrollDungeon = new ScrollDungeonBattleMode(); // 2026-10-24 卷轴副本（不占 SlotTable 位）
    public static readonly GiftDungeonBattleMode GiftDungeon = new GiftDungeonBattleMode();       // 2026-10-26 礼物副本（不占 SlotTable 位）
    public static readonly BondDungeonBattleMode BondDungeon = new BondDungeonBattleMode();       // 2026-10-27 羁绊副本（好感满佣兵专属，不占 SlotTable 位）
    public static readonly ArenaBattleMode Arena = new ArenaBattleMode();                           // 2026-10-30 竞技场挑战（真战斗，不占 SlotTable 位）
    public static readonly LicenceExamBattleMode LicenceExam = new LicenceExamBattleMode();       // 2026-12-11 执照考核（角色页入口，单场考官战）
    public static readonly SideIslandBattleMode SideIsland = new SideIslandBattleMode();         // 2026-10-23 支线岛（不占 SlotTable 位）
    public static readonly FinaleBattleMode Finale = new FinaleBattleMode();                     // 2026-10-23 终章追查关（不占 SlotTable 位）
    public static readonly TutorialBattleMode Tutorial = new TutorialBattleMode();
    public static readonly EndlessBattleMode Endless = new EndlessBattleMode();
    public static readonly WorldBossBattleMode WorldBoss = new WorldBossBattleMode();
    public static readonly PlaceholderBattleMode Placeholder = new PlaceholderBattleMode();

    /// <summary>
    /// 冒险界面模式按钮下标 → 模式。<b>唯一真源</b>。
    /// 取代 AdventureUI 里「标签含'活动' → 金币本」的字符串解析和 <c>mode == 4</c> 魔数。
    /// 下标取自 <c>AdventureUI.ModeNames = { 主线冒险, 每日副本, 迷宫探索, BOSS挑战, 活动副本 }</c>。
    /// 下标 2/3 主人已定位为无限关卡 / 世界BOSS（玩法待实现，入口锁着）；下标 1「每日副本」还没定位，先占位。
    /// 注意：ModeNames 只管<b>按钮上显示什么字</b>，不再参与身份判断——改文案不会再改出 bug。
    /// </summary>
    static readonly BattleModeId[] SlotTable =
    {
        BattleModeId.Normal,       // 0 主线冒险
        BattleModeId.None,         // 1 每日副本 —— 还没定位成哪种玩法，先占位
        BattleModeId.Endless,      // 2 迷宫探索 = 无限关卡（玩法待实现）
        BattleModeId.WorldBoss,    // 3 BOSS挑战  = 世界 BOSS（玩法待实现）
        BattleModeId.GoldDungeon   // 4 活动副本 = 金币本
    };

    /// <summary>按模式标识取实例。认不出来时<b>报错并返回占位模式</b>（进不去战斗），
    /// 绝不悄悄当成主线跑——静默兜底正是 bug 复发的根源。</summary>
    public static IBattleMode Get(BattleModeId id)
    {
        switch (id)
        {
            case BattleModeId.Normal: return Normal;
            case BattleModeId.GoldDungeon: return GoldDungeon;
            case BattleModeId.BadgeDungeon: return BadgeDungeon;   // 2026-10-23 徽记副本
            case BattleModeId.Arena: return Arena;                 // 2026-10-30 竞技场挑战
            case BattleModeId.LicenceExam: return LicenceExam;     // 2026-12-11 执照考核
            case BattleModeId.SideIsland: return SideIsland;       // 2026-10-23 支线岛
            case BattleModeId.Finale: return Finale;               // 2026-10-23 终章追查关
            case BattleModeId.Tutorial: return Tutorial;
            case BattleModeId.Endless: return Endless;
            case BattleModeId.WorldBoss: return WorldBoss;
            case BattleModeId.None: return Placeholder;
            default:
                Debug.LogError($"[BattleModes] 未注册的模式 {id}，已回退为占位模式（不可进入）");
                return Placeholder;
        }
    }

    /// <summary>按冒险界面按钮下标取模式。越界同样回占位模式。</summary>
    public static IBattleMode FromSlot(int uiIndex)
    {
        if (uiIndex < 0 || uiIndex >= SlotTable.Length)
        {
            Debug.LogError($"[BattleModes] 模式下标越界 {uiIndex}，已回退为占位模式（不可进入）");
            return Placeholder;
        }
        return Get(SlotTable[uiIndex]);
    }
}
