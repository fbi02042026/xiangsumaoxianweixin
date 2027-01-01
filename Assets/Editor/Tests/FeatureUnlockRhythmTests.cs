using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// 功能解锁节奏 + 「一次体验」试用包单测（EditMode）。
/// 【2027-01-01 22:35 主人「不要每关或者每级都开新的功能，中间要隔一关给玩家试新的功能的时间」；
///   22:40 主人「怎么第一关就开招募了」】定稿节奏：
///   全部玩法功能用关卡门槛（全局关号 1~80），隔一关解锁一次，**第 1 关不开任何功能**：
///   3 每日登录·宠物 / 5 史莱姆农场·自动战斗 / 7 佣兵招募·佣兵羁绊 / 9 装备洗炼 / 11 试炼场 /
///   13 进阶升星·徽记副本 / 15 无限裂隙 / 17 金币副本 / 19 卷轴副本 / 21 礼物副本 / 23 佣兵情报 / 25 换职业；
///   单关最多 2 个功能（第 3/5/7/13 关各 2 个）；
///   执照等级（LicenceDefs，2027-01-02 五档 D/C/B/A/S）：D15 / C35 / B60 / A85 / S110
///   （D 落 D2 升 15 级上限，其余与章节门槛错峰，均 ≥ 难度锚章节门槛）。
/// 试用包：只给有消耗口的功能（农场钻石 / 招募金币 / 洗炼石+金币），量 = 一次，幂等（位），老档补发。
/// </summary>
public class FeatureUnlockRhythmTests
{
    /// <summary>造一个「已通到全局第 stageNo 关（1 基）」的存档。</summary>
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
        Assert.AreEqual(3, GlobalOf(FeatureUnlock.DAILY_LOGIN_CHAPTER, FeatureUnlock.DAILY_LOGIN_SUB0), "每日登录 = 第 3 关");
        Assert.AreEqual(5, GlobalOf(FeatureUnlock.SLIME_FARM_CHAPTER, FeatureUnlock.SLIME_FARM_SUB0), "史莱姆农场 = 第 5 关");
        Assert.AreEqual(5, GlobalOf(FeatureUnlock.AUTO_BATTLE_CHAPTER, FeatureUnlock.AUTO_BATTLE_SUB0), "自动战斗 = 第 5 关");
        Assert.AreEqual(7, GlobalOf(FeatureUnlock.MERC_RECRUIT_CHAPTER, FeatureUnlock.MERC_RECRUIT_SUB0), "佣兵招募 = 第 7 关（第 1 关不开）");
        Assert.AreEqual(7, GlobalOf(FeatureUnlock.MERC_BOND_CHAPTER, FeatureUnlock.MERC_BOND_SUB0), "佣兵羁绊 = 第 7 关（同批）");
        Assert.AreEqual(9, GlobalOf(FeatureUnlock.REFINE_CHAPTER, FeatureUnlock.REFINE_SUB0), "装备洗炼 = 第 9 关");
        Assert.AreEqual(11, GlobalOf(FeatureUnlock.ARENA_UNLOCK_CHAPTER, FeatureUnlock.ARENA_UNLOCK_SUB0), "试炼场 = 第 11 关");
        Assert.AreEqual(13, GlobalOf(FeatureUnlock.MID_GATE_CHAPTER, FeatureUnlock.MID_GATE_SUB0), "进阶升星+徽记副本 = 第 13 关");
        Assert.AreEqual(15, GlobalOf(FeatureUnlock.MAIN_GATE_CHAPTER, FeatureUnlock.MAIN_GATE_SUB0), "无限裂隙 = 第 15 关");
        Assert.AreEqual(17, GlobalOf(FeatureUnlock.DUNGEON_CHAPTER, FeatureUnlock.DUNGEON_SUB0), "金币副本 = 第 17 关");
        Assert.AreEqual(19, GlobalOf(FeatureUnlock.DUNGEON_LATE_CHAPTER, FeatureUnlock.DUNGEON_LATE_SUB0), "卷轴副本 = 第 19 关");
        Assert.AreEqual(21, GlobalOf(FeatureUnlock.GIFT_GATE_CHAPTER, FeatureUnlock.GIFT_GATE_SUB0), "礼物副本 = 第 21 关");
        Assert.AreEqual(23, GlobalOf(FeatureUnlock.MERC_SOCIAL_CHAPTER, FeatureUnlock.MERC_SOCIAL_SUB0), "佣兵情报 = 第 23 关");
        Assert.AreEqual(25, GlobalOf(FeatureUnlock.DEEP_CHAPTER, FeatureUnlock.DEEP_SUB0), "换职业 = 第 25 关");
        Assert.AreEqual(25, TalentSystem.CHANGE_JOB_UNLOCK_GLOBAL_STAGE, "换职业判定真源与 FeatureUnlock 同关号");
        Assert.AreEqual(6, GlobalOf(1, FeatureUnlock.EARLY_GATE_SUB0), "支线岛 = 第 6 关（剧情，不算解锁事件）");
    }

    [Test]
    public void Rhythm_SpacingAndCap()
    {
        // 收集 1~80 关所有非空解锁，校验：第 1 关无解锁、相邻两次解锁之间至少隔 1 关（关号差 ≥ 2）、单关 ≤ 2 个功能。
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
        CollectionAssert.AreEqual(new[] { 3, 5, 7, 9, 11, 13, 15, 17, 19, 21, 23, 25 }, stages, "解锁关号：第 1 关不开，之后隔一关一次");
        for (int i = 1; i < stages.Count; i++)
            Assert.GreaterOrEqual(stages[i] - stages[i - 1], 2, $"解锁太密：第 {stages[i - 1]} 关 → 第 {stages[i]} 关");
        Assert.AreEqual(2, maxCount, "单关最多 2 个功能（第 3/5/7/13 关各 2 个）");
        Assert.IsNull(FeatureUnlock.NewlyUnlockedText(1, 0, 0), "第 1 关不开任何功能（22:40 主人）");
        Assert.IsNull(FeatureUnlock.NewlyUnlockedText(1, 1, 0), "第 2 关留白");
        Assert.IsNull(FeatureUnlock.NewlyUnlockedText(1, 3, 0), "第 4 关留白");
    }

    [Test]
    public void Rhythm_UnlockTexts_Pinned()
    {
        Assert.AreEqual("每日登录 · 宠物", FeatureUnlock.NewlyUnlockedText(1, 2, 0), "第 3 关");
        Assert.AreEqual("史莱姆农场 · 自动战斗", FeatureUnlock.NewlyUnlockedText(1, 4, 0), "第 5 关");
        Assert.AreEqual("佣兵招募 · 佣兵羁绊", FeatureUnlock.NewlyUnlockedText(1, 6, 0), "第 7 关");
        Assert.AreEqual("装备洗炼", FeatureUnlock.NewlyUnlockedText(1, 8, 0), "第 9 关");
        Assert.AreEqual("试炼场", FeatureUnlock.NewlyUnlockedText(2, 0, 0), "第 11 关");
        Assert.AreEqual("进阶升星 · 徽记副本", FeatureUnlock.NewlyUnlockedText(2, 2, 0), "第 13 关");
        Assert.AreEqual("无限裂隙", FeatureUnlock.NewlyUnlockedText(2, 4, 0), "第 15 关");
        Assert.AreEqual("金币副本", FeatureUnlock.NewlyUnlockedText(2, 6, 0), "第 17 关");
        Assert.AreEqual("卷轴副本", FeatureUnlock.NewlyUnlockedText(2, 8, 0), "第 19 关");
        Assert.AreEqual("礼物副本", FeatureUnlock.NewlyUnlockedText(3, 0, 0), "第 21 关");
        Assert.AreEqual("佣兵情报", FeatureUnlock.NewlyUnlockedText(3, 2, 0), "第 23 关");
        Assert.AreEqual("换职业", FeatureUnlock.NewlyUnlockedText(3, 4, 0), "第 25 关");
        Assert.IsNull(FeatureUnlock.NewlyUnlockedText(1, 6, 1), "难度局不解锁任何功能");
        Assert.IsNull(FeatureUnlock.NewlyUnlockedText(4, 0, 0), "第 4 章起无按关解锁");
    }

    [Test]
    public void Rhythm_NextPreview_FollowsNewTexts()
    {
        Assert.AreEqual("第 3 关解锁：每日登录 · 宠物", FeatureUnlock.NextUnlockedPreviewText(1, 0), "第 1 关打完 → 预告第 3 关（第 2 关留白）");
        Assert.AreEqual("第 5 关解锁：史莱姆农场 · 自动战斗", FeatureUnlock.NextUnlockedPreviewText(1, 2), "第 3 关打完 → 预告第 5 关");
        Assert.AreEqual("第 7 关解锁：佣兵招募 · 佣兵羁绊", FeatureUnlock.NextUnlockedPreviewText(1, 4), "第 5 关打完（D1 末）→ 预告第 7 关招募");
        Assert.AreEqual("下一关解锁：佣兵招募 · 佣兵羁绊", FeatureUnlock.NextUnlockedPreviewText(1, 5), "第 6 关打完 → 下一关（第 7 关）解锁招募");
        Assert.AreEqual("第 9 关解锁：装备洗炼", FeatureUnlock.NextUnlockedPreviewText(1, 6), "第 7 关打完 → 预告第 9 关洗炼");
        Assert.IsNull(FeatureUnlock.NextUnlockedPreviewText(3, 4), "第 25 关之后没有解锁 → 不预告");
        Assert.IsNull(FeatureUnlock.NextUnlockedPreviewText(1, 4, 1), "难度局不预告");
    }

    // ---------- 门槛判定（按关卡） ----------

    [Test]
    public void Gates_FollowNewRhythm()
    {
        Assert.IsFalse(FeatureUnlock.MercRecruitOpen(null), "null 存档 fail-closed");
        Assert.IsFalse(FeatureUnlock.MercRecruitOpen(new SaveData()), "一关没通 → 招募关");
        Assert.IsFalse(FeatureUnlock.MercRecruitOpen(ClearedUpTo(1)), "通第 1 关 → 招募仍关（22:40 回退）");
        Assert.IsFalse(FeatureUnlock.MercRecruitOpen(ClearedUpTo(6)), "通第 6 关 → 招募仍关（差第 7 关）");
        Assert.IsTrue(FeatureUnlock.MercRecruitOpen(ClearedUpTo(7)), "通第 7 关 → 招募开");
        Assert.IsTrue(FeatureUnlock.MercBondOpen(ClearedUpTo(7)), "通第 7 关 → 羁绊开（同批）");
        Assert.IsFalse(FeatureUnlock.DailyLoginOpen(ClearedUpTo(2)), "只通 2 关 → 每日登录关");
        Assert.IsTrue(FeatureUnlock.DailyLoginOpen(ClearedUpTo(3)), "通第 3 关 → 每日登录开");
        Assert.IsFalse(FeatureUnlock.SlimeFarmOpen(ClearedUpTo(4)), "只通 4 关 → 农场关");
        Assert.IsTrue(FeatureUnlock.SlimeFarmOpen(ClearedUpTo(5)), "通第 5 关 → 农场开");
        Assert.IsTrue(FeatureUnlock.AutoBattleOpen(ClearedUpTo(5)), "通第 5 关 → 自动战斗开");
        Assert.IsFalse(FeatureUnlock.RefineOpen(ClearedUpTo(8)), "通第 8 关 → 洗炼关（差第 9 关）");
        Assert.IsTrue(FeatureUnlock.RefineOpen(ClearedUpTo(9)), "通第 9 关 → 洗炼开");
        Assert.IsFalse(FeatureUnlock.ArenaOpen(ClearedUpTo(10)), "通第 10 关 → 试炼场关");
        Assert.IsTrue(FeatureUnlock.ArenaOpen(ClearedUpTo(11)), "通第 11 关 → 试炼场开");
        Assert.IsFalse(FeatureUnlock.MercAscendOpen(ClearedUpTo(12)), "通第 12 关 → 升星关");
        Assert.IsTrue(FeatureUnlock.MercAscendOpen(ClearedUpTo(13)), "通第 13 关 → 升星开");
        Assert.IsTrue(FeatureUnlock.DungeonOpen(ClearedUpTo(13), ActivityDungeonKind.Badge), "通第 13 关 → 徽记本开");
        Assert.IsFalse(FeatureUnlock.RiftOpen(ClearedUpTo(14)), "通第 14 关 → 裂隙关");
        Assert.IsTrue(FeatureUnlock.RiftOpen(ClearedUpTo(15)), "通第 15 关 → 裂隙开");
        Assert.IsTrue(FeatureUnlock.DungeonOpen(ClearedUpTo(17), ActivityDungeonKind.Gold), "通第 17 关 → 金币本开");
        Assert.IsFalse(FeatureUnlock.DungeonOpen(ClearedUpTo(18), ActivityDungeonKind.Scroll), "通第 18 关 → 卷轴本关");
        Assert.IsTrue(FeatureUnlock.DungeonOpen(ClearedUpTo(19), ActivityDungeonKind.Scroll), "通第 19 关 → 卷轴本开");
        Assert.IsFalse(FeatureUnlock.DungeonOpen(ClearedUpTo(20), ActivityDungeonKind.Gift), "通第 20 关 → 礼物本关");
        Assert.IsTrue(FeatureUnlock.DungeonOpen(ClearedUpTo(21), ActivityDungeonKind.Gift), "通第 21 关 → 礼物本开");
        Assert.IsFalse(FeatureUnlock.MercIntelOpen(ClearedUpTo(22)), "通第 22 关 → 情报关");
        Assert.IsTrue(FeatureUnlock.MercIntelOpen(ClearedUpTo(23)), "通第 23 关 → 情报开");
        Assert.IsFalse(FeatureUnlock.DungeonOpen(null, ActivityDungeonKind.Gold), "null 存档不炸且判未解锁");
        Assert.IsFalse(FeatureUnlock.AnyDungeonOpen(null));
    }

    [Test]
    public void LicenceLevels_PinnedAndAboveAnchorChapter()
    {
        // 【2027-01-01 23:45 五档化；2027-01-02 最优口径】D 落 D2 升 15 级上限；每档解锁等级必须 ≥ 其难度锚章节的等级门槛
        int[] expect = { 15, 35, 60, 85, 110 };
        Assert.AreEqual(expect.Length, LicenceDefs.Count, "执照 5 档（D C B A S）");
        Assert.AreEqual("D", LicenceDefs.Of(0).Id, "最低档 = D");
        Assert.AreEqual("S", LicenceDefs.Of(LicenceDefs.Count - 1).Id, "最高档 = S");
        // 首档必须是人形考官（按主角当前等级缩放）：15 级打章 Boss（不随等级缩放）会卡死首档钩子
        Assert.AreEqual(LicenceDefs.KindMerc, LicenceDefs.Of(0).Kind, "D 档考官必须是人形（按主角等级缩放）");
        for (int i = 0; i < expect.Length; i++)
            Assert.AreEqual(expect[i], LicenceDefs.UnlockLevelOf(i), "第 " + i + " 档执照解锁等级");
        for (int i = 0; i < LicenceDefs.Count; i++)
        {
            int anchorGate = ActProgressionDefs.UnlockLevelOfAct(LicenceDefs.Of(i).Chapter);
            Assert.GreaterOrEqual(LicenceDefs.UnlockLevelOf(i), anchorGate,
                $"执照 {LicenceDefs.NameOf(i)} 解锁等级必须 ≥ 难度锚第 {LicenceDefs.Of(i).Chapter} 章的等级门槛 {anchorGate}");
        }
    }

    [Test]
    public void LockHints_UseGlobalStageNumbers()
    {
        Assert.AreEqual("通关第 9 关后开启装备洗炼", FeatureUnlock.RefineLockHint());
        Assert.AreEqual("通关第 11 关后开启试炼场", FeatureUnlock.ArenaLockHint());
        Assert.AreEqual("通关第 15 关后开启无限裂隙", FeatureUnlock.RiftLockHint());
        Assert.AreEqual("通关第 23 关后开启佣兵情报", FeatureUnlock.MercIntelLockHint());
        Assert.AreEqual("通关第 13 关后开启佣兵进阶", FeatureUnlock.MercAscendLockHint());
        Assert.AreEqual("通关第 7 关后开启佣兵招募（免费三选一）", FeatureUnlock.MercRecruitLockHint());
        StringAssert.Contains("第 13 关", FeatureUnlock.ActivityTabLockHint());
        StringAssert.Contains("第 13 关", FeatureUnlock.DungeonLockHint(ActivityDungeonKind.Badge));
        StringAssert.Contains("第 17 关", FeatureUnlock.DungeonLockHint(ActivityDungeonKind.Gold));
        StringAssert.Contains("第 19 关", FeatureUnlock.DungeonLockHint(ActivityDungeonKind.Scroll));
        StringAssert.Contains("第 21 关", FeatureUnlock.DungeonLockHint(ActivityDungeonKind.Gift));
        StringAssert.Contains("第 3 关", FeatureUnlock.DailyLoginLockHint());
        StringAssert.Contains("第 5 关", FeatureUnlock.AutoBattleLockHint());
    }

    // ---------- 试用包 ----------

    [Test]
    public void Trial_PendingBits_FollowUnlockAndMask()
    {
        Assert.AreEqual(0, FeatureTrialDefs.PendingBits(new SaveData()).Count, "新档 0 关 → 无试用包可发");

        var s1 = ClearedUpTo(1);
        Assert.AreEqual(0, FeatureTrialDefs.PendingBits(s1).Count, "第 1 关 → 无试用包（招募第 7 关才开）");

        var s5 = ClearedUpTo(5);
        var p5 = FeatureTrialDefs.PendingBits(s5);
        Assert.AreEqual(1, p5.Count, "第 5 关 → 只有农场试用包");
        CollectionAssert.Contains(p5, FeatureTrialDefs.BitSlimeFarm, "第 5 关 → 农场试用包");
        CollectionAssert.DoesNotContain(p5, FeatureTrialDefs.BitMercRecruit, "第 5 关 → 招募试用包还没到（第 7 关）");

        var s7 = ClearedUpTo(7);
        var p7 = FeatureTrialDefs.PendingBits(s7);
        Assert.AreEqual(2, p7.Count, "第 7 关 → 农场/招募 2 个包（洗炼第 9 关才到）");
        CollectionAssert.Contains(p7, FeatureTrialDefs.BitMercRecruit, "第 7 关 → 招募试用包");

        var s9 = ClearedUpTo(9);
        var p9 = FeatureTrialDefs.PendingBits(s9);
        Assert.AreEqual(3, p9.Count, "第 9 关 → 农场/招募/洗炼 3 个包");
        CollectionAssert.Contains(p9, FeatureTrialDefs.BitRefine, "第 9 关 → 洗炼试用包");

        // 已发过的位不再出现（幂等）
        s9.featureTrialMask |= FeatureTrialDefs.BitRefine;
        CollectionAssert.DoesNotContain(FeatureTrialDefs.PendingBits(s9), FeatureTrialDefs.BitRefine, "已领的位不再发");
        Assert.AreEqual(2, FeatureTrialDefs.PendingBits(s9).Count, "领过洗炼后剩 2 个");
        Assert.IsTrue(FeatureTrialDefs.IsGranted(s9, FeatureTrialDefs.BitRefine));
        Assert.IsFalse(FeatureTrialDefs.IsGranted(s9, FeatureTrialDefs.BitMercRecruit));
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
