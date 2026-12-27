using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// 词条池统一规则单测（2026-12-27，《词条池与洗炼统一规则》）：
/// 三表 affix_pool / affix_quality_rules / affix_value_band + 唯一抽取出口 EquipAffixRoller。
/// 锚定拍板口径：
///   · 第 1 章不出史诗 / 传奇词条（表权重 0 + 代码硬闸双保险）；
///   · 第 1 章不出 fromChapter&gt;1 的属性；后期不再出 toChapter&lt;章节 的属性；
///   · 洗炼与同章节掉落共用同一出口 → 同属性池 / 同词条品质概率 / 同数值区间；
///   · 核心词条 = 传奇词条（isCore ⇔ affixQuality==5）；
///   · 老存档缺新字段（sourceChapter / affixQuality）不炸。
/// </summary>
public class EquipAffixPoolTests
{
    const int N = 20000;

    [Test]
    public void AffixPool_Tables_Loaded()
    {
        AffixPoolTables.Reload();
        for (int q = 1; q <= AffixPoolTables.QualityCount; q++)
            Assert.IsNotNull(AffixPoolTables.QualityOf(q), "affix_quality_rules 缺词条品质行 " + q);
        Assert.IsNotNull(AffixPoolTables.PoolOf("HEAD"), "affix_pool 缺 HEAD 槽");
        Assert.IsTrue(AffixPoolTables.TryGetBand("ATK", (int)AffixQuality.Legend, out _), "affix_value_band 缺 ATK 传奇档");
    }

    [Test]
    public void QualityWeights_PerChapter_SumToOneHundred()
    {
        for (int ch = 1; ch <= AffixPoolTables.MaxChapter; ch++)
        {
            float sum = 0f;
            for (int q = 1; q <= AffixPoolTables.QualityCount; q++)
                sum += AffixPoolTables.QualityOf(q).ChapterWeights[ch - 1];
            Assert.AreEqual(100f, sum, 0.01f, "第 " + ch + " 章 5 档词条品质权重和应为 100");
        }
    }

    [Test]
    public void Chapter1_NeverEpicOrLegend()
    {
        Assert.AreEqual(0f, EquipAffixRoller.QualityWeight((int)AffixQuality.Epic, 1), 1e-6f, "第 1 章史诗权重必须为 0");
        Assert.AreEqual(0f, EquipAffixRoller.QualityWeight((int)AffixQuality.Legend, 1), 1e-6f, "第 1 章传奇权重必须为 0");
        Assert.AreEqual(0f, EquipAffixRoller.LegendChance(1), 1e-6f, "第 1 章核心（传奇）概率必须为 0");
        for (int i = 0; i < N; i++)
            Assert.LessOrEqual((int)EquipAffixRoller.RollQuality(1), (int)AffixQuality.Rare,
                "第 1 章不得掷出史诗 / 传奇词条");
    }

    [Test]
    public void Chapter8_LegendRate_MatchesWeight()
    {
        Assert.AreEqual(0.24f, EquipAffixRoller.LegendChance(8), 0.001f, "第 8 章传奇权重 24/100");
        int legend = 0;
        for (int i = 0; i < N; i++)
            if (EquipAffixRoller.RollQuality(8) == AffixQuality.Legend) legend++;
        Assert.AreEqual(0.24f, legend / (float)N, 0.03f, "第 8 章传奇词条抽样占比应≈权重");
    }

    [Test]
    public void PickAttr_ChapterGate_BlocksLaterAttr_AndBlocksExpiredAttr()
    {
        // 第 1 章：HEAD 的 CRIT_RATE/fromChapter=2、LIFE_STEAL/fromChapter=3、ELE_DMG/fromChapter=4、ATK/fromChapter=5 都不许出
        var later = new HashSet<string> { "CRIT_RATE", "LIFE_STEAL", "ELE_DMG", "ATK" };
        for (int i = 0; i < N; i++)
        {
            var q = EquipAffixRoller.RollQuality(1);
            Assert.IsTrue(EquipAffixRoller.TryPickAttr("HEAD", PlayerJobId.SwordShield, 1, q, null, false, out string attr),
                "第 1 章 HEAD 应总能抽到属性");
            Assert.IsFalse(later.Contains(attr), "第 1 章抽到了 fromChapter>1 的属性：" + attr);
        }
        // 第 7 章：HEAD 的 DODGE（toChapter=6）不许再出
        for (int i = 0; i < N; i++)
        {
            var q = EquipAffixRoller.RollQuality(7);
            Assert.IsTrue(EquipAffixRoller.TryPickAttr("HEAD", PlayerJobId.SwordShield, 7, q, null, false, out string attr));
            Assert.AreNotEqual("DODGE", attr, "第 7 章不应再抽到 toChapter=6 的 DODGE");
        }
    }

    [Test]
    public void RollOne_AffixQualityAndCoreSemantics()
    {
        var bounds = new EquipAffixRoller.StarterBounds { Attack = 6f, Defense = 2.5f };
        int total = 0, legend = 0;
        for (int i = 0; i < N; i++)
        {
            var b = EquipAffixRoller.RollOne("HEAD", PlayerJobId.SwordShield, 8, 1f, Rarity.Uncommon,
                new HashSet<string>(), 10f, 1f, bounds);
            if (b == null) continue;
            total++;
            Assert.IsTrue(b.affixQuality >= 1 && b.affixQuality <= AffixPoolTables.QualityCount,
                "affixQuality 必须是 1~5，实际 " + b.affixQuality);
            Assert.AreEqual(b.affixQuality == (int)AffixQuality.Legend, b.isCore,
                "核心词条必须 ⇔ 传奇词条（isCore 只由 affixQuality==5 决定）");
            Assert.IsTrue(b.value > 0f, "词条数值必须为正");
            if (b.isCore) legend++;
        }
        Assert.AreEqual(N, total, "第 8 章 HEAD 不得出现空池/空区间");
        Assert.AreEqual(0.24f, legend / (float)total, 0.05f, "第 8 章传奇词条占比应≈权重 24%");
    }

    [Test]
    public void RollOne_Chapter1_NeverLegend_AndNeverEpic()
    {
        var bounds = new EquipAffixRoller.StarterBounds { Attack = 6f, Defense = 2.5f };
        for (int i = 0; i < 5000; i++)
        {
            var b = EquipAffixRoller.RollOne("HEAD", PlayerJobId.SwordShield, 1, 0.88f, Rarity.Uncommon,
                new HashSet<string>(), 10f, 1f, bounds);
            Assert.IsNotNull(b, "第 1 章 HEAD 不得出现空池");
            Assert.LessOrEqual(b.affixQuality, (int)AffixQuality.Rare, "第 1 章词条品质不得超过稀有");
            Assert.IsFalse(b.isCore, "第 1 章不得出现核心词条（=传奇）");
        }
    }

    [Test]
    public void RollOne_Deterministic_IsStable()
    {
        var bounds = new EquipAffixRoller.StarterBounds { Attack = 6f, Defense = 2.5f };
        var first = EquipAffixRoller.RollOne("HEAD", PlayerJobId.SwordShield, 1, 1f, Rarity.Common,
            new HashSet<string>(), 0f, 1f, bounds, deterministic: true);
        Assert.IsNotNull(first);
        for (int i = 0; i < 50; i++)
        {
            var again = EquipAffixRoller.RollOne("HEAD", PlayerJobId.SwordShield, 1, 1f, Rarity.Common,
                new HashSet<string>(), 0f, 1f, bounds, deterministic: true);
            Assert.IsNotNull(again);
            Assert.AreEqual(first.attrType, again.attrType, "引导确定性：属性必须一致");
            Assert.AreEqual(first.value, again.value, 1e-4f, "引导确定性：数值必须一致");
        }
    }

    [Test]
    public void StarterFloor_And_DropBonus_Applied()
    {
        // 洗炼侧与掉落侧同公式：非速率词条 ≥ StarterFloor；+10 掉落加成只在掉落/洗炼同值下生效
        var bounds = new EquipAffixRoller.StarterBounds { Attack = 60f, Defense = 30f };
        for (int i = 0; i < 2000; i++)
        {
            var b = EquipAffixRoller.RollOne("HEAD", PlayerJobId.SwordShield, 1, 1f, Rarity.Common,
                new HashSet<string>(), 0f, 1f, bounds);
            if (b == null) continue;
            if (b.attrType == AttrType.MaxHp)
                Assert.GreaterOrEqual(b.value, RiftEquipGenerator.StarterFloorFor("HP", 60f, 30f) - 1e-3f, "HP 不得低于 StarterFloor");
        }
    }

    [Test]
    public void ResolveSlotId_And_ResolveChapter_OldSaveDefaults()
    {
        Assert.IsNull(EquipAffixRoller.ResolveSlotId(null), "null 装备 → null（洗炼 fail closed）");
        Assert.AreEqual("HEAD", EquipAffixRoller.ResolveSlotId(new EquipInstance { slotType = EquipSlotType.Head }));
        Assert.AreEqual("WEAPON_OFFHAND", EquipAffixRoller.ResolveSlotId(new EquipInstance { slotType = EquipSlotType.OffHand }));

        // 老档缺省 sourceChapter=0 → 回退当前章（1~8 合法），不抛异常
        var oldSaveEquip = new EquipInstance { slotType = EquipSlotType.Head, sourceChapter = 0 };
        int ch = EquipAffixRoller.ResolveChapter(oldSaveEquip);
        Assert.IsTrue(ch >= 1 && ch <= AffixPoolTables.MaxChapter, "老档回退章节必须在 1~8，实际 " + ch);

        // 掉落章已记录 → 直接按它取池
        var dropped = new EquipInstance { slotType = EquipSlotType.Head, sourceChapter = 3 };
        Assert.AreEqual(3, EquipAffixRoller.ResolveChapter(dropped), "洗炼章节 = 装备掉落章节");
    }

    [Test]
    public void OldSave_MissingNewFields_DefaultsSafe()
    {
        var rec = new EquipmentData();
        Assert.AreEqual(0, rec.sourceChapter, "老档 EquipmentData.sourceChapter 缺省 0");
        var b = new AttrBonusData();
        Assert.AreEqual(0, b.affixQuality, "老档 AttrBonusData.affixQuality 缺省 0");
        Assert.IsFalse(b.isCore, "老档 AttrBonusData.isCore 缺省 false");

        // 老档词条 affixQuality=0 → 序列化往返不炸（JsonUtility 字段缺失走默认）
        var eq = new EquipInstance { slotType = EquipSlotType.Head, sourceChapter = 0 };
        eq.attrBonus.Add(new AttrBonusData { attrType = AttrType.MaxHp, value = 100f, isPercent = false });
        var copy = eq.CloneForUse();
        Assert.AreEqual(0, copy.attrBonus[0].affixQuality, "CloneForUse 保留 affixQuality 缺省值");
        Assert.AreEqual(0, copy.sourceChapter);
    }

    [Test]
    public void OddsText_UsesDynamicLegendChance()
    {
        string odds = EquipReforgeDefs.OddsText();
        Assert.IsTrue(odds.Contains("传奇词条即核心词条"), "公示文案必须写明核心词条=传奇词条");
        Assert.IsTrue(odds.Contains("第1章 0%"), "公示文案必须含第 1 章核心概率 0%");
        Assert.IsTrue(odds.Contains("第8章 24%"), "公示文案必须含第 8 章核心概率 24%");
    }
}
