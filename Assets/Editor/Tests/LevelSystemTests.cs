using NUnit.Framework;

/// <summary>
/// LevelSystem 纯逻辑单测（EditMode，只测无单例依赖的部分）。
/// 锚定拍板口径（【2026-11-23 满级 50】，曲线以实现为准；2026-12-31 前期提速改为 30+10×level+level²/2）：
///   - 经验曲线 GetExpForLevel = 30 + 10×level + level²/2（1 级门槛 40、10 级 180）；玩家冒险等级账走 GetPlayerExpForLevel 三段曲线
///   - 【2027-01-01 v3】上限 120（1~5 原曲线×1.18 / 6~15 原曲线 / 16~120 = 800+(lv−16)×80；升到 120 累计 514,005）
///   - 【2027-01-01 收口】满级溢出不再转金币（ExpOverflowGoldPerExp 已删），改转经验书（1 本 = 100 经验）
///   - 通关经验 = 普通 75 + 2×(章-1)，与隐藏等级经验已解耦（隐藏账另见 HiddenLevelSystem）
///   - 职业倾向映射（2026-10-25 拍板）：狂战=力量、法师/牧师=智力、游侠=敏捷、剑盾/重装=体质
///   - 倾向展示名唯一出口（弹窗第二行）：生命/攻速/魔攻/力量，不报四维源属性名
/// 升级落账（AddStageClearExp/AddDirectExp）依赖 SaveSystem/BattleManager 实例，归 PlayMode/人工验收（测试文档 §4.7 Q6/Q7）。
/// </summary>
public class LevelSystemTests
{
    [Test]
    public void ExpCurve_Formula()
    {
        Assert.AreEqual(40, LevelSystem.GetExpForLevel(1), "1 级门槛 = 30 + 10×1 + 1²/2 = 40");
        Assert.AreEqual(180, LevelSystem.GetExpForLevel(10), "10 级门槛 = 30 + 10×10 + 10²/2 = 180");
    }

    [Test]
    public void ExpCurve_StrictlyIncreasing_UpToMaxLevel()
    {
        for (int level = 1; level < LevelSystem.MaxLevel; level++)
            Assert.Greater(LevelSystem.GetExpForLevel(level + 1), LevelSystem.GetExpForLevel(level),
                $"经验曲线应在 {level}→{level + 1} 严格递增");
    }

    [Test]
    public void Caps_Pinned()
    {
        Assert.AreEqual(120, LevelSystem.MaxLevel, "满级 120（2027-01-01 v3）");
        Assert.AreEqual(100, LevelSystem.ExpBookExpPerUnit, "溢出经验 → 经验书：1 本 = 100 经验（不再转金币）");
        Assert.AreEqual(15, LevelSystem.LevelCapAt(0), "初始等级上限 15");
        Assert.AreEqual(25, LevelSystem.LevelCapAt(5), "通 5 关 → 上限 25");
        Assert.AreEqual(120, LevelSystem.LevelCapAt(55), "通 55 关 → 上限 120 封顶");
        Assert.AreEqual(120, LevelSystem.LevelCapAt(80), "全通 80 关仍是 120");
    }

    /// <summary>
    /// 数值锚点（2027-01-01 v3 口径，见 LevelSystem.cs）：三段曲线 + 满级 120 的累计与供给对账。
    /// 累计升到 120 级 = 514,005（1~5 级 ×1.18 共 385 / 6~15 级 1,940 / 16~119 级 511,680）；
    /// 普通全清 80 关（路线 B：8 章 × 10 关，75+2×(章-1)）供给 6,560 → 纯曲线推到 20 级余 555。
    /// </summary>
    [Test]
    public void ExpCurve_TotalAndSupply_Anchored()
    {
        Assert.AreEqual(47, LevelSystem.GetPlayerExpForLevel(1), "1 级门槛 = 40×1.18");
        Assert.AreEqual(109, LevelSystem.GetPlayerExpForLevel(5), "5 级门槛 = 92×1.18（D1 停在 99/109）");
        Assert.AreEqual(108, LevelSystem.GetPlayerExpForLevel(6), "6 级起回原曲线");
        Assert.AreEqual(800, LevelSystem.GetPlayerExpForLevel(16), "16 级起陡增段 800");
        Assert.AreEqual(1920, LevelSystem.GetPlayerExpForLevel(30), "30 级 = 800+(30−16)×80");
        Assert.AreEqual(9040, LevelSystem.GetPlayerExpForLevel(119), "119 级 = 800+(119−16)×80");

        int cumToMax = 0;
        for (int level = 1; level < LevelSystem.MaxLevel; level++)
            cumToMax += LevelSystem.GetPlayerExpForLevel(level);
        Assert.AreEqual(514005, cumToMax, "升到 120 级累计经验 = 514,005（2027-01-01 v3 口径）");

        int stages = 0;
        int supply = 0;
        for (int act = 1; act <= ActProgressionDefs.ActCount; act++)
        {
            int subStages = ActProgressionDefs.StageCountOf(act);
            int perStage = GameConfig.PLAYER_EXP_STAGE_CLEAR
                + (act - 1) * GameConfig.PLAYER_EXP_STAGE_CLEAR_PER_CHAPTER;
            stages += subStages;
            supply += subStages * perStage;
        }
        Assert.AreEqual(80, stages, "普通难度全清关数 = 80（路线 B：8 章 × 1 座大关 × 10 关）");
        Assert.AreEqual(6560, supply, "普通难度全清总经验供给 = 6,560（75+2×(章-1)）");

        // 纯曲线消化这笔供给（不含每关最多升 1 级 / 进度上限两道闸）：应停在 20 级
        int levelReached = 1;
        int expInLevel = supply;
        while (levelReached < LevelSystem.MaxLevel
               && expInLevel >= LevelSystem.GetPlayerExpForLevel(levelReached))
        {
            expInLevel -= LevelSystem.GetPlayerExpForLevel(levelReached);
            levelReached++;
        }
        Assert.AreEqual(20, levelReached, "普通全清供给 6,560 纯曲线到 20 级");
        Assert.AreEqual(555, expInLevel, "20 级余量 = 555");
    }

    [Test]
    public void JobTendencyAttr_SixJobs_Mapped()
    {
        Assert.AreEqual(AttrType.Strength, LevelSystem.JobTendencyAttr(PlayerJobId.Berserker), "狂战=力量");
        Assert.AreEqual(AttrType.Intelligence, LevelSystem.JobTendencyAttr(PlayerJobId.Mage), "法师=智力");
        Assert.AreEqual(AttrType.Intelligence, LevelSystem.JobTendencyAttr(PlayerJobId.Priest), "牧师共智力（魔法系共源）");
        Assert.AreEqual(AttrType.Agility, LevelSystem.JobTendencyAttr(PlayerJobId.Ranger), "游侠=敏捷");
        Assert.AreEqual(AttrType.Vitality, LevelSystem.JobTendencyAttr(PlayerJobId.SwordShield), "剑盾=体质");
        Assert.AreEqual(AttrType.Vitality, LevelSystem.JobTendencyAttr(PlayerJobId.Heavy), "重装共体质（坦克系共源）");
    }

    [Test]
    public void JobTendencyAttr_UnknownJob_FailsClosedToVitality()
    {
        // 非法值不崩，落体质（fail-closed 默认项）
        Assert.AreEqual(AttrType.Vitality, LevelSystem.JobTendencyAttr((PlayerJobId)999));
    }

    [Test]
    public void JobTendencyLabel_PlayerFacingNames()
    {
        // 2026-10-25 拍板：弹窗第二行按效果说人话（剑盾加血、游侠加攻速、法师加魔攻）
        Assert.AreEqual("生命", LevelSystem.JobTendencyLabel(PlayerJobId.SwordShield));
        Assert.AreEqual("生命", LevelSystem.JobTendencyLabel(PlayerJobId.Heavy));
        Assert.AreEqual("攻速", LevelSystem.JobTendencyLabel(PlayerJobId.Ranger));
        Assert.AreEqual("魔攻", LevelSystem.JobTendencyLabel(PlayerJobId.Mage));
        Assert.AreEqual("魔攻", LevelSystem.JobTendencyLabel(PlayerJobId.Priest));
        Assert.AreEqual("力量", LevelSystem.JobTendencyLabel(PlayerJobId.Berserker));
    }

    [Test]
    public void ExtraVitalityPerLevel_OnlyMageAndRanger()
    {
        // 2026-11-13 主人拍板「让法师和弓手每级也加血量」：每级 +1 体质 = +10 血 +1 防
        Assert.AreEqual(1, LevelSystem.ExtraVitalityPerLevel(PlayerJobId.Mage), "法师每级加血");
        Assert.AreEqual(1, LevelSystem.ExtraVitalityPerLevel(PlayerJobId.Ranger), "游侠每级加血");
        Assert.AreEqual(0, LevelSystem.ExtraVitalityPerLevel(PlayerJobId.SwordShield), "剑盾倾向已是体质，不重复加");
        Assert.AreEqual(0, LevelSystem.ExtraVitalityPerLevel(PlayerJobId.Heavy), "重武倾向已是体质，不重复加");
        Assert.AreEqual(0, LevelSystem.ExtraVitalityPerLevel(PlayerJobId.Berserker), "狂战本次没提");
        Assert.AreEqual(0, LevelSystem.ExtraVitalityPerLevel(PlayerJobId.Priest), "牧师本次没提");
    }

    [Test]
    public void JobTendencyGainText_OneAttrPerLevel()
    {
        // 2026-11-13 主人拍板「每级只涨一个职业一个属性 / 就跟以前一样，只不过加了法师和弓手的血量」：
        // 弹窗文案保持单属性短格式；2026-12-31 每级倾向点数 1→3（TendencyPointsPerLevel=3）后各职业文案同乘 3。
        // 【2027-01-01 v2】入参语义 = 本次升级实际获得的倾向点增量（LevelUpPopup 传 TendencyTotalAt 差值），
        // 故这里按每级点数传参（传 3 = 升 1 级、传 6 = 连升 2 级），不再传旧的「级差」1/2。
        int perLv = LevelSystem.TendencyPointsPerLevel;
        Assert.AreEqual("+" + 2 * perLv, LevelSystem.JobTendencyGainText(PlayerJobId.Mage, perLv));
        Assert.AreEqual("+" + perLv + "%", LevelSystem.JobTendencyGainText(PlayerJobId.Ranger, perLv));
        Assert.AreEqual("+" + 10 * perLv, LevelSystem.JobTendencyGainText(PlayerJobId.SwordShield, perLv));
        Assert.AreEqual("+" + 2 * perLv, LevelSystem.JobTendencyGainText(PlayerJobId.Priest, perLv));
        Assert.AreEqual("+" + perLv, LevelSystem.JobTendencyGainText(PlayerJobId.Berserker, perLv));
        Assert.AreEqual("+" + 2 * perLv * 2, LevelSystem.JobTendencyGainText(PlayerJobId.Mage, perLv * 2), "连升两级按 delta 缩放");
        Assert.IsFalse(LevelSystem.JobTendencyGainText(PlayerJobId.Mage, perLv).Contains("血"), "加血不并进弹窗这一行");
    }
}
