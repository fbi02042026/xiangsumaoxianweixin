using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// 功能解锁节奏 + 「一次体验」试用包单测（EditMode，2026-12-27 主人拍板）。
/// 锚定拍板的节奏（全局关号 1~80，每章 10 关）：
///   第 8 关 佣兵招募 · 佣兵羁绊 / 第 10 关 装备洗炼 / 第 12 关 试炼场 / 第 14 关 进阶升星 · 徽记副本 /
///   第 16 关 无限裂隙 / 第 18 关 金币副本 / 20 关 卷轴副本 · 礼物副本 / 第 22 关 佣兵情报 / 第 24 关 换职业。
/// 约束：单关最多 2 个功能、隔一关解锁一次、每个功能都有前置关卡。
/// 试用包：只给有消耗口的功能（农场诱饵 / 招募金币 / 洗炼石+金币），量 = 一次，幂等（位），老档补发。
/// </summary>
public class FeatureUnlockRhythmTests
{
    /// <summary>造一个「已通到全局第 n 关（1 基）」的存档。</summary>
    static SaveData ClearedUpTo(int stageNo1Based)
    {
        var d = new SaveData();
        for (int i = 0; i < stageNo1Based; i++)
            d.clearedStages.Add((i / 10 + 1) + "_" + (i % 10));
        return d;
    }

    static int GlobalOf(int chapter, int sub0) => FeatureUnlock.GlobalStageOf(chapter, sub0);

    // ---------- 节奏常量 ----------

    [Test]
    public void Rhythm_GlobalStageNumbers_Pinned()
    {
        Assert.AreEqual(10, GlobalOf(FeatureUnlock.REFINE_CHAPTER, FeatureUnlock.REFINE_SUB0), "装备洗炼 = 第 10 关");
        Assert.AreEqual(12, GlobalOf(FeatureUnlock.ARENA_UNLOCK_CHAPTER, FeatureUnlock.ARENA_UNLOCK_SUB0), "试炼场 = 第 12 关");
        Assert.AreEqual(14, GlobalOf(FeatureUnlock.MID_GATE_CHAPTER, FeatureUnlock.MID_GATE_SUB0), "进阶升星+徽记副本 = 第 14 关");
        Assert.AreEqual(16, GlobalOf(FeatureUnlock.MAIN_GATE_CHAPTER, FeatureUnlock.MAIN_GATE_SUB0), "无限裂隙 = 第 16 关");
        Assert.AreEqual(18, GlobalOf(FeatureUnlock.DUNGEON_CHAPTER, FeatureUnlock.DUNGEON_SUB0), "金币副本 = 第 18 关");
        Assert.AreEqual(20, GlobalOf(FeatureUnlock.DUNGEON_LATE_CHAPTER, FeatureUnlock.DUNGEON_LATE_SUB0), "卷轴+礼物副本 = 第 20 关");
        Assert.AreEqual(22, GlobalOf(FeatureUnlock.MERC_SOCIAL_CHAPTER, FeatureUnlock.MERC_SOCIAL_SUB0), "佣兵情报 = 第 22 关");
        Assert.AreEqual(24, GlobalOf(FeatureUnlock.DEEP_CHAPTER, FeatureUnlock.DEEP_SUB0), "换职业 = 第 24 关");
        Assert.AreEqual(8, GlobalOf(FeatureUnlock.MERC_RECRUIT_CHAPTER, FeatureUnlock.MERC_RECRUIT_SUB0), "佣兵招募 = 第 8 关");
        Assert.AreEqual(8, GlobalOf(FeatureUnlock.MERC_BOND_CHAPTER, FeatureUnlock.MERC_BOND_SUB0), "佣兵羁绊 = 第 8 关（同批）");
        Assert.AreEqual(5, GlobalOf(FeatureUnlock.SLIME_FARM_CHAPTER, FeatureUnlock.SLIME_FARM_SUB0), "史莱姆农场 = 第 5 关");
    }

    [Test]
    public void Rhythm_UnlockList_SpacingAndCap()
    {
        // 收集 1~80 关所有非空解锁，校验：单关 ≤2 个功能、相邻两次解锁间隔 ≥2 关（隔一关解锁一次）。
        var stages = new List<int>();
        int maxCount = 0;
        for (int ch = 1; ch <= 8; ch++)
        {
            for (int s0 = 0; s0 < 10; s0++)
            {
                string t = FeatureUnlock.NewlyUnlockedText(ch, s0, 0);
                if (string.IsNullOrEmpty(t)) continue;
                stages.Add(GlobalOf(ch, s0));
                int items = t.Split(new[] { " · " }, System.StringSplitOptions.None).Length;
                maxCount = System.Math.Max(maxCount, items);
                Assert.LessOrEqual(items, 2, $"第 {GlobalOf(ch, s0)} 关解锁文案超过 2 个功能：{t}");
            }
        }
        Assert.GreaterOrEqual(stages.Count, 8, "节奏表至少 8 次解锁（8/10/12/14/16/18/20/22/24）");
        for (int i = 1; i < stages.Count; i++)
            Assert.GreaterOrEqual(stages[i] - stages[i - 1], 2, $"解锁太密：第 {stages[i - 1]} 关 → 第 {stages[i]} 关");
        Assert.AreEqual(2, maxCount, "单关最多 2 个功能（第 3/8/14/20 关各 2 个）");
    }

    [Test]
    public void Rhythm_UnlockTexts_Pinned()
    {
        Assert.AreEqual("每日登录 · 宠物", FeatureUnlock.NewlyUnlockedText(1, 2, 0), "第 3 关文案（每日登录同关开）");
        Assert.AreEqual("装备洗炼", FeatureUnlock.NewlyUnlockedText(1, 9, 0), "第 10 关 = 装备洗炼");
        Assert.AreEqual("佣兵招募 · 佣兵羁绊", FeatureUnlock.NewlyUnlockedText(1, 7, 0), "第 8 关文案（2026-12-27 拍板）");
        Assert.AreEqual("试炼场", FeatureUnlock.NewlyUnlockedText(2, 1, 0), "第 12 关 = 试炼场");
        Assert.AreEqual("进阶升星 · 徽记副本", FeatureUnlock.NewlyUnlockedText(2, 3, 0), "第 14 关");
        Assert.AreEqual("无限裂隙", FeatureUnlock.NewlyUnlockedText(2, 5, 0), "第 16 关");
        Assert.AreEqual("金币副本", FeatureUnlock.NewlyUnlockedText(2, 7, 0), "第 18 关");
        Assert.AreEqual("卷轴副本 · 礼物副本", FeatureUnlock.NewlyUnlockedText(2, 9, 0), "第 20 关");
        Assert.AreEqual("佣兵情报", FeatureUnlock.NewlyUnlockedText(3, 1, 0), "第 22 关");
        Assert.AreEqual("换职业", FeatureUnlock.NewlyUnlockedText(3, 3, 0), "第 24 关");
        // 难度局不解锁任何功能
        Assert.IsNull(FeatureUnlock.NewlyUnlockedText(1, 9, 1), "难度 >0 不解锁功能");
    }

    [Test]
    public void Rhythm_NextPreview_FollowsNewTexts()
    {
        Assert.AreEqual("第 12 关解锁：试炼场", FeatureUnlock.NextUnlockedPreviewText(1, 9), "第 10 关打完 → 预告第 12 关试炼场（第 11 关无解锁）");
        Assert.AreEqual("第 10 关解锁：装备洗炼", FeatureUnlock.NextUnlockedPreviewText(1, 7), "第 8 关打完 → 预告第 10 关洗炼");
    }

    // ---------- 门槛判定 ----------

    [Test]
    public void Gates_FollowNewRhythm()
    {
        var s9 = ClearedUpTo(9);
        Assert.IsFalse(FeatureUnlock.RefineOpen(s9), "第 9 关 → 洗炼关");
        var s10 = ClearedUpTo(10);
        Assert.IsTrue(FeatureUnlock.RefineOpen(s10), "通第 10 关 → 洗炼开");
        Assert.IsFalse(FeatureUnlock.ArenaOpen(s10), "通第 10 关 → 试炼场关（差第 12 关）");
        Assert.IsFalse(FeatureUnlock.MercAscendOpen(s10), "通第 10 关 → 升星关（差第 14 关）");
        Assert.IsFalse(FeatureUnlock.RiftOpen(s10), "通第 10 关 → 裂隙关（差第 16 关）");

        Assert.IsTrue(FeatureUnlock.ArenaOpen(ClearedUpTo(12)), "通第 12 关 → 试炼场开");
        Assert.IsTrue(FeatureUnlock.MercAscendOpen(ClearedUpTo(14)), "通第 14 关 → 升星开");
        Assert.IsTrue(FeatureUnlock.RiftOpen(ClearedUpTo(16)), "通第 16 关 → 裂隙开");
        Assert.IsTrue(FeatureUnlock.DungeonOpen(ClearedUpTo(18), ActivityDungeonKind.Gold), "通第 18 关 → 金币副本开");
        Assert.IsFalse(FeatureUnlock.DungeonOpen(ClearedUpTo(19), ActivityDungeonKind.Scroll), "第 19 关 → 卷轴副本关");
        Assert.IsTrue(FeatureUnlock.DungeonOpen(ClearedUpTo(20), ActivityDungeonKind.Scroll), "通第 20 关 → 卷轴副本开");
        Assert.IsTrue(FeatureUnlock.DungeonOpen(ClearedUpTo(20), ActivityDungeonKind.Gift), "通第 20 关 → 礼物副本开");
        Assert.IsFalse(FeatureUnlock.MercIntelOpen(ClearedUpTo(21)), "第 21 关 → 情报关");
        Assert.IsTrue(FeatureUnlock.MercIntelOpen(ClearedUpTo(22)), "通第 22 关 → 情报开");
        Assert.IsFalse(FeatureUnlock.RefineOpen(null), "null 存档 fail-closed");
    }

    [Test]
    public void LockHints_UseGlobalStageNumbers()
    {
        Assert.AreEqual("通关第 10 关后开启装备洗炼", FeatureUnlock.RefineLockHint());
        Assert.AreEqual("通关第 12 关后开启试炼场", FeatureUnlock.ArenaLockHint());
        Assert.AreEqual("通关第 16 关后开启无限裂隙", FeatureUnlock.RiftLockHint());
        Assert.AreEqual("通关第 22 关后开启佣兵情报", FeatureUnlock.MercIntelLockHint());
        Assert.AreEqual("通关第 14 关后开启佣兵进阶", FeatureUnlock.MercAscendLockHint());
        StringAssert.Contains("第 14 关", FeatureUnlock.ActivityTabLockHint());
        StringAssert.Contains("第 14 关", FeatureUnlock.DungeonLockHint(ActivityDungeonKind.Badge));
        StringAssert.Contains("第 18 关", FeatureUnlock.DungeonLockHint(ActivityDungeonKind.Gold));
        StringAssert.Contains("第 20 关", FeatureUnlock.DungeonLockHint(ActivityDungeonKind.Scroll));
        StringAssert.Contains("第 20 关", FeatureUnlock.DungeonLockHint(ActivityDungeonKind.Gift));
    }

    // ---------- 试用包 ----------

    [Test]
    public void Trial_PendingBits_FollowUnlockAndMask()
    {
        Assert.AreEqual(0, FeatureTrialDefs.PendingBits(new SaveData()).Count, "新档 0 关 → 无试用包可发");

        var s5 = ClearedUpTo(5);
        var p5 = FeatureTrialDefs.PendingBits(s5);
        CollectionAssert.Contains(p5, FeatureTrialDefs.BitSlimeFarm, "第 5 关 → 农场试用包");
        CollectionAssert.DoesNotContain(p5, FeatureTrialDefs.BitMercRecruit, "第 5 关 → 招募试用包还没到");
        CollectionAssert.DoesNotContain(p5, FeatureTrialDefs.BitRefine, "第 5 关 → 洗炼试用包还没到");

        var s10 = ClearedUpTo(10);
        var p10 = FeatureTrialDefs.PendingBits(s10);
        Assert.AreEqual(3, p10.Count, "第 10 关 → 农场/招募/洗炼 3 个包");
        CollectionAssert.Contains(p10, FeatureTrialDefs.BitRefine, "第 10 关 → 洗炼试用包");

        // 已发过的位不再出现（幂等）
        s10.featureTrialMask |= FeatureTrialDefs.BitRefine;
        CollectionAssert.DoesNotContain(FeatureTrialDefs.PendingBits(s10), FeatureTrialDefs.BitRefine, "已领的位不再发");
        Assert.AreEqual(2, FeatureTrialDefs.PendingBits(s10).Count, "领过洗炼后剩 2 个");
        Assert.IsTrue(FeatureTrialDefs.IsGranted(s10, FeatureTrialDefs.BitRefine));
        Assert.IsFalse(FeatureTrialDefs.IsGranted(s10, FeatureTrialDefs.BitMercRecruit));
        Assert.IsFalse(FeatureTrialDefs.IsGranted(null, FeatureTrialDefs.BitRefine), "null 不炸");
    }

    [Test]
    public void Trial_Amounts_AreOneExperienceOnly()
    {
        // 洗炼包 = 稀有品质单件第 1 次洗炼的量（不写死数字，跟消耗公式同源）
        Assert.AreEqual(EquipReforgeDefs.StoneCost(Rarity.Rare, 0, 0), FeatureTrialDefs.TrialRefineStone, "洗炼石 = 稀有首次洗炼量");
        Assert.AreEqual(3, FeatureTrialDefs.TrialRefineStone, "稀有首次洗炼 = 3 石（1 次，不是多次）");
        Assert.AreEqual(100, FeatureTrialDefs.TrialRefineGold, "金币 = 首次洗炼 100 金");
        Assert.AreEqual(MercHireSession.CommonRecruitBaseGold, FeatureTrialDefs.TrialRecruitGold, "招募金币 = 普通佣兵第 1 次招募价");
        Assert.AreEqual(1000, FeatureTrialDefs.TrialRecruitGold, "普通佣兵第 1 次招募 = 1000 金（1 次）");
        Assert.IsNotNull(FarmBaitDefs.Find(FeatureTrialDefs.TrialBaitId), "农场试用诱饵 id 必须在 FarmBaitDefs 里存在");
    }
}
