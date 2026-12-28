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

    // ============================== 主属性池（2026-12-28 按章节分池） ==============================

    static readonly string[] MainPoolDropSlots =
    {
        "HEAD", "CHEST", "HAND", "FOOT",
        "WEAPON_SWORD", "WEAPON_HEAVY", "WEAPON_DUAL", "WEAPON_BOW", "WEAPON_STAFF", "WEAPON_MACE", "WEAPON_OFFHAND",
    };

    static PlayerJobId[] MainPoolJobsForSlot(string slotId)
    {
        switch (slotId)
        {
            case "WEAPON_SWORD": return new[] { PlayerJobId.SwordShield };
            case "WEAPON_HEAVY": return new[] { PlayerJobId.Heavy };
            case "WEAPON_DUAL": return new[] { PlayerJobId.Berserker };
            case "WEAPON_BOW": return new[] { PlayerJobId.Ranger };
            case "WEAPON_STAFF": return new[] { PlayerJobId.Mage };
            case "WEAPON_MACE": return new[] { PlayerJobId.Priest };
            default:
                return new[]
                {
                    PlayerJobId.SwordShield, PlayerJobId.Berserker, PlayerJobId.Ranger,
                    PlayerJobId.Mage, PlayerJobId.Priest, PlayerJobId.Heavy,
                };
        }
    }

    [Test]
    public void MainPool_Tables_Loaded_AllDropSlots()
    {
        AffixPoolTables.Reload();
        for (int i = 0; i < MainPoolDropSlots.Length; i++)
            Assert.IsNotNull(AffixPoolTables.MainPoolOf(MainPoolDropSlots[i]),
                "equip_main_pool 缺槽位 " + MainPoolDropSlots[i] + " 的主属性行");
    }

    [Test]
    public void MainPool_StrictCoverage_AllSlotsChaptersRaritiesJobs()
    {
        // 每个掉落槽位 × 第1~8章 × 5档装备品质 × 对应职业 都必须有严格候选：
        // 若有缺口 TryPickMainAttr 会走回退分支并 Debug.LogError，Unity 测试会直接判失败。
        for (int s = 0; s < MainPoolDropSlots.Length; s++)
        {
            string slotId = MainPoolDropSlots[s];
            var jobs = MainPoolJobsForSlot(slotId);
            for (int ch = 1; ch <= AffixPoolTables.MaxChapter; ch++)
                for (int tier = 1; tier <= AffixPoolTables.QualityCount; tier++)
                    for (int j = 0; j < jobs.Length; j++)
                    {
                        bool ok = RiftEquipGenerator.TryPickMainAttr(slotId, jobs[j], ch, (Rarity)tier, true, out string attr);
                        Assert.IsTrue(ok, "主属性池缺口：" + slotId + " 第" + ch + "章 品质档" + tier + " 职业" + jobs[j]);
                        Assert.IsFalse(string.IsNullOrEmpty(attr), "主属性池返回空属性：" + slotId);
                    }
        }
    }

    [Test]
    public void MainPool_Chapter1_Head_NeverAtk_EvenLegend()
    {
        // 头盔攻击只在第 5 章后的传奇装备出现：第 1 章任何品质（含传奇）都不得出 ATK
        for (int tier = 1; tier <= AffixPoolTables.QualityCount; tier++)
            for (int i = 0; i < 1500; i++)
            {
                Assert.IsTrue(RiftEquipGenerator.TryPickMainAttr("HEAD", PlayerJobId.SwordShield, 1, (Rarity)tier, false, out string attr));
                Assert.AreNotEqual("ATK", attr, "第 1 章头盔不得出攻击（品质档 " + tier + "）");
            }
    }

    [Test]
    public void MainPool_Head_Atk_OnlyLegendFromChapter5()
    {
        // 第 4 章传奇仍不出 ATK
        for (int i = 0; i < 3000; i++)
        {
            Assert.IsTrue(RiftEquipGenerator.TryPickMainAttr("HEAD", PlayerJobId.SwordShield, 4, Rarity.Legendary, false, out string attr));
            Assert.AreNotEqual("ATK", attr, "第 4 章传奇头盔不得出攻击");
        }
        // 第 5 章传奇：ATK 权重 10/(40+35+10) ≈ 11.8%
        int atk = 0, total = 6000;
        for (int i = 0; i < total; i++)
        {
            Assert.IsTrue(RiftEquipGenerator.TryPickMainAttr("HEAD", PlayerJobId.SwordShield, 5, Rarity.Legendary, false, out string attr));
            if (attr == "ATK") atk++;
        }
        Assert.Greater(atk, 0, "第 5 章传奇头盔应能抽到攻击");
        Assert.That(atk / (float)total, Is.InRange(0.07f, 0.17f), "第 5 章传奇头盔 ATK 占比应≈权重 10/85");
        // 法系职业职业白名单：第 5 章传奇头盔也不出 ATK
        for (int i = 0; i < 2000; i++)
        {
            Assert.IsTrue(RiftEquipGenerator.TryPickMainAttr("HEAD", PlayerJobId.Mage, 5, Rarity.Legendary, false, out string attr));
            Assert.AreNotEqual("ATK", attr, "法师头盔不得出物理攻击（职业白名单）");
        }
    }

    [Test]
    public void MainPool_Hand_EleDmg_GatedByChapter3AndRare()
    {
        // 第 1 章法师手套：任何品质都不出 ELE_DMG（fromChapter=3）
        for (int tier = 1; tier <= AffixPoolTables.QualityCount; tier++)
            for (int i = 0; i < 1200; i++)
            {
                Assert.IsTrue(RiftEquipGenerator.TryPickMainAttr("HAND", PlayerJobId.Mage, 1, (Rarity)tier, false, out string attr));
                Assert.AreNotEqual("ELE_DMG", attr, "第 1 章手套不得出元素伤害");
            }
        // 第 3 章稀有法师手套：ELE_DMG 应出现（权重 10/75 ≈ 13.3%）
        int ele = 0, total = 4000;
        for (int i = 0; i < total; i++)
        {
            Assert.IsTrue(RiftEquipGenerator.TryPickMainAttr("HAND", PlayerJobId.Mage, 3, Rarity.Rare, false, out string attr));
            if (attr == "ELE_DMG") ele++;
        }
        Assert.Greater(ele, 0, "第 3 章稀有法师手套应能抽到元素伤害");
        Assert.That(ele / (float)total, Is.InRange(0.07f, 0.20f), "第 3 章稀有法师手套 ELE_DMG 占比应≈权重 10/75");
        // 第 3 章普通法师手套：ELE_DMG 需稀有及以上（minRarity=稀有）→ 普通品质不得出
        for (int i = 0; i < 2000; i++)
        {
            Assert.IsTrue(RiftEquipGenerator.TryPickMainAttr("HAND", PlayerJobId.Mage, 3, Rarity.Common, false, out string attr));
            Assert.AreNotEqual("ELE_DMG", attr, "普通品质手套不得出元素伤害（minRarity=稀有）");
        }
    }

    [Test]
    public void MainPool_JobWhitelist_And_Deterministic()
    {
        // 物理职业手套普通档只出 ATK / STRENGTH，不出 INTELLIGENCE
        for (int i = 0; i < 1500; i++)
        {
            Assert.IsTrue(RiftEquipGenerator.TryPickMainAttr("HAND", PlayerJobId.SwordShield, 1, Rarity.Common, false, out string attr));
            Assert.IsTrue(attr == "ATK" || attr == "STRENGTH", "物理职业普通手套主属性只能是 ATK/STRENGTH，实际 " + attr);
        }
        // 法系职业手套普通档只出 INTELLIGENCE（ATK 白名单不含法系、暴击/攻速需优秀、元素需第3章稀有）
        for (int i = 0; i < 1500; i++)
        {
            Assert.IsTrue(RiftEquipGenerator.TryPickMainAttr("HAND", PlayerJobId.Mage, 1, Rarity.Common, false, out string attr));
            Assert.AreEqual("INTELLIGENCE", attr, "法系普通手套主属性应为 INTELLIGENCE");
        }
        // 引导确定性：同参数多次调用结果一致，且取权重最大的 HP（40 > DEF 35）
        Assert.IsTrue(RiftEquipGenerator.TryPickMainAttr("HEAD", PlayerJobId.SwordShield, 1, Rarity.Common, true, out string first));
        Assert.AreEqual("HP", first, "引导确定性应取权重最大的 HP");
        for (int i = 0; i < 50; i++)
        {
            Assert.IsTrue(RiftEquipGenerator.TryPickMainAttr("HEAD", PlayerJobId.SwordShield, 1, Rarity.Common, true, out string again));
            Assert.AreEqual(first, again, "引导确定性：主属性必须跨次一致");
        }
    }

    // ============================== 调装备成长（2026-12-28 防具成长压缩） ==============================

    [Test]
    public void ArmorGrowth_Dampened_AttackAndRateUnaffected()
    {
        // 防具类平属性（HP/DEF/MAGIC_DEF/力量/智力）：成长 = 1 + (chapterGrowth − 1) × EQUIP_ARMOR_GROWTH_FACTOR
        // 攻/魔攻/射程：保持原 chapterGrowth；速率类：恒 1。
        float g = 4.69f;   // 第 7 章章末 chapterGrowth
        float f = GameConfig.EquipArmorGrowthFactor;
        Assert.IsTrue(f > 0f && f < 1f, "EQUIP_ARMOR_GROWTH_FACTOR 应在 (0,1) 区间，实际 " + f);
        float expect = 1f + (g - 1f) * f;
        string[] armor = { "HP", "DEF", "MAGIC_DEF", "STRENGTH", "INTELLIGENCE" };
        for (int i = 0; i < armor.Length; i++)
        {
            Assert.AreEqual(expect, RiftEquipGenerator.GrowthOfAttr(armor[i], g), 1e-4f, armor[i] + " 应走压缩成长");
            Assert.Less(RiftEquipGenerator.GrowthOfAttr(armor[i], g), g, armor[i] + " 压缩后必须小于原 chapterGrowth");
        }
        Assert.AreEqual(g, RiftEquipGenerator.GrowthOfAttr("ATK", g), 1e-4f, "ATK 不吃压缩（武器锚定敌人均值）");
        Assert.AreEqual(g, RiftEquipGenerator.GrowthOfAttr("MAGIC_ATK", g), 1e-4f, "MAGIC_ATK 不吃压缩");
        Assert.AreEqual(1f, RiftEquipGenerator.GrowthOfAttr("CRIT_RATE", g), 1e-4f, "速率类恒 1");
        Assert.AreEqual(1f, RiftEquipGenerator.GrowthOfAttr("MS", g), 1e-4f, "移速恒 1");

        // 第 7 章传奇头盔主属性防御（区间中值 36 × 传奇 BaseMul 1.15）折战力应从 ~485 降到 ~295 量级
        float defNow = 36f * 1.15f * RiftEquipGenerator.GrowthOfAttr("DEF", g);
        Assert.Less(defNow * PowerCalc.POWER_PER_DEF, 320f, "第 7 章传奇头盔主属性防御战力应 < 320（原口径 ~485）");
    }

    [Test]
    public void AffixRoll_DefensiveAttr_UsesDampenedGrowth()
    {
        // 洗炼/掉落共用出口：第 7 章 HEAD 随机词条里的 HP 不得超过「传奇档上限 300 × 1.15 × 压缩成长」
        float g = 4.69f;
        float growth = RiftEquipGenerator.GrowthOfAttr("HP", g);
        float cap = 300f * 1.15f * growth + 0.01f;
        var bounds = new EquipAffixRoller.StarterBounds { Attack = 6f, Defense = 2.5f };
        int hpSeen = 0;
        for (int i = 0; i < 3000; i++)
        {
            var b = EquipAffixRoller.RollOne("HEAD", PlayerJobId.SwordShield, 7, g, Rarity.Legendary,
                new HashSet<string>(), 0f, 1f, bounds);
            if (b == null || b.attrType != AttrType.MaxHp) continue;
            hpSeen++;
            Assert.LessOrEqual(b.value, cap, "第 7 章 HEAD 的 HP 词条应按压缩成长计算（上限 " + cap.ToString("F1") + "）");
        }
        Assert.Greater(hpSeen, 0, "第 7 章 HEAD 应能抽到 HP 词条");
    }
}
