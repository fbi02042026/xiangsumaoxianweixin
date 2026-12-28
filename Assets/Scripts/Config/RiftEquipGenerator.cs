using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 裂缝局内程序化装备生成：部位 → 主属性 → 范围随机 → 品质修正 → 副属性。
/// </summary>
public static class RiftEquipGenerator
{
    // 2026-10-09 主人拍板：「抽奖每次都出鞋」不是强制逻辑，是随机连着出同一槽。这里防连续同槽。
    // 记住上一次抽到的防具槽位，本次候选里排除它（候选只剩 1 个时不排除），让随机看起来更大。
    // 只在防具分支读写（武器分支不碰），所以抽到武器不会清掉它。状态放静态字段，跨抽奖调用保留。
    static string _lastArmorSlotId;

    // 【2026-11-25 主人拍板】「抽中一个部位，下回这个部位就降低抽中概率，不要连着抽同一个部位」。
    // 防具沿用上面的硬排除（_lastArmorSlotId，原有逻辑一字未动）；武器只有主手/副手两个部位，
    // 且非剑盾职业武器池只有主手一行 —— 排除法无从下手，改为在类别掷骰上降权：
    //   上一次是主手 → 本次「出武器」概率 45% → RepeatWeaponChance；
    //   上一次是副手 → 本次「副手命中」概率 30% → RepeatOffHandChance。
    // 引导局（fixedForTutorial）在 PickSlot 里提前返回，不读也不写这份记忆，确定性不受影响。
    static EquipSlotType _lastSlotType;
    static bool _hasLastSlot;          // enum 默认值是 Head，需要标志位区分「从没抽过」

    /// <summary>武器类别基础概率（历史口径 45%，改这里等于改全局武器掉率）。</summary>
    const float BaseWeaponChance = 0.45f;
    /// <summary>上一次抽到主手后，本次「出武器」的降权概率（2026-11-25 主人拍板）。</summary>
    const float RepeatWeaponChance = 0.15f;
    /// <summary>上一次抽到副手后，本次「副手命中」的降权概率。</summary>
    const float RepeatOffHandChance = 0.05f;

    /// <param name="fixedForTutorial">
    /// 2026-10-12 主人拍板「每次引导战力一样」：引导局（宝箱 / 第一拍抽卡）传 true，
    /// 把所有随机点钉死 —— 稀有度恒普通、必为主手武器、部位/主属性/模板取序一定、
    /// 属性值取区间中值。正式关不传（默认 false），概率曲线零影响。
    /// </param>
    /// <param name="forceAtLeastRare">
    /// 【2026-10-24 主人拍板】保底稀有：true 时 roll 出「普通（白）」升档为「稀有（RARE）」，
    /// 引导局（fixedForTutorial）不生效。签名末尾默认参数，既有调用点零改动。
    /// 【2026-11-23 主人拍板】升档后属性取「稀有档最低值」（非随机区间），避免保底件意外超模。
    /// </param>
    /// <param name="forcedRarityId">
    /// 【2026-12-16 主人拍板「杀怪掉落按档位定品质」】指定品质 ID（NORMAL/UNCOMMON/RARE/LEGEND），
    /// null = 走原概率曲线（既有调用点零改动）。杀怪掉落由 <see cref="EquipDropDefs.RollRarityId"/> 掷好后传入；
    /// 引导局 fixedForTutorial 的确定性口径不受影响（只在传了 forcedRarityId 时优先于它）。
    /// </param>
    public static List<EquipInstance> Generate(int count, StageType stageType, int blacksmithLevel = 1, float attrBonus = 0f, bool forceWeapon = false, int chapter = 1, bool fixedForTutorial = false, bool forceAtLeastRare = false, int difficulty = 0, bool capToMilestone = false, string forcedRarityId = null)
    {
        RiftEquipTables.EnsureLoaded();
        var list = new List<EquipInstance>();
        PlayerJobId job = PlayerJobDefs.GetSelected();
        for (int i = 0; i < count; i++)
        {
            var inst = GenerateOne(stageType, job, blacksmithLevel, attrBonus, forceWeapon, chapter, fixedForTutorial, forceAtLeastRare, difficulty, capToMilestone, forcedRarityId);
            if (inst != null) list.Add(inst);
        }
        return list;
    }

    /// <param name="capToMilestone">
    /// 【2026-11-22 主人拍板「降数值 / 第一章不要有高过里程武器的」】true 时第一章武器主属性 / 火伤按
    /// combat_tuning 上限钳位。只有关卡结算掉落调用点传 true；抽奖 / 裂隙 / 商店 / 引导一律默认 false，曲线零影响。
    /// </param>
    public static EquipInstance GenerateOne(StageType stageType, PlayerJobId job, int blacksmithLevel = 1, float attrBonus = 0f, bool forceWeapon = false, int chapter = 1, bool fixedForTutorial = false, bool forceAtLeastRare = false, int difficulty = 0, bool capToMilestone = false, string forcedRarityId = null)
    {
        RiftEquipTables.EnsureLoaded();
        // 【2026-11-19 R2】难度装备系数：困难+15%/噩梦+35%温和档；只算一次，引导恒 1.0（确定性不破）。
        // 乘点严格放在 LiftToStarterFloor 保底平移之后，低半段才不会被 floor 吃掉（假增强）。
        float difficultyMul = fixedForTutorial ? 1.0f : GameConfig.GetDifficultyEquipMul(difficulty);
        // 【2026-11-13 主人拍板】初级装备下限：采集一次本局开局发的初始武器 / 盾，
        // 生成主属性与词条时逐条钳制（详见下方 StarterFloor 注释）。
        var starter = CaptureStarterBaseline(job, fixedForTutorial);
        // 引导确定性化：稀有度恒普通（章内蓝装爬坡只影响正式关/非引导抽卡）。
        // 【2026-11-24 主人拍板】全章蓝率每章+5%、章内线性爬坡：Ch1 0%→5%、Ch2 5%→10%……Ch8 35%→40%。
        // 仅主线正式关取章内关号；副本/裂隙/竞技场/支线岛无章内关号，传 -1 取该章章末上限。
        int chapterStage0 = -1;
        if (ChapterManager.Instance != null
            && BattleManager.InstanceQuiet != null && BattleManager.InstanceQuiet.IsFormalMainRun)
            chapterStage0 = Mathf.Clamp(ChapterManager.Instance.currentStageIndex, 0,
                Mathf.Max(0, GameConfig.StagesPerGrandOf(chapter) - 1));
        // 【2026-11-24】关型倾斜透传：精英/Boss 关品质上浮、普通关回落（只作用主线正式关）。
        // 【2026-12-16】杀怪掉落指定品质：传了 forcedRarityId 就跳过概率曲线直接用该档规则
        // （取不到规则 fail closed：LogError 并回落原概率曲线，不静默升/降档）。
        var rarity = fixedForTutorial ? FindRarityRule("NORMAL") : RollRarity(chapter, stageType, chapterStage0, difficulty);
        if (!string.IsNullOrEmpty(forcedRarityId))
        {
            var forced = FindRarityRule(forcedRarityId);
            if (forced != null && forced.Id == forcedRarityId) rarity = forced;
            else Debug.LogError($"[RiftEquipGenerator] 指定品质 {forcedRarityId} 在 rarity 表里取不到，回落概率曲线（实得 {rarity?.Id}）");
        }
        // 【2026-11-23 主人拍板】只有真的从白升到稀有才取该档最低属性；表缺行 LogError 时不置位。
        bool pityUpgraded = false;
        // 【2026-10-24 主人拍板】保底稀有：保底抽出的装备不许再是普通（白）。
        // FindRarityRule 失败时返回 FallbackRarity()（Id=NORMAL）而非 null，必须用 Id 判失败 —— fail closed：LogError + 保持原品质，不静默升档。
        // !fixedForTutorial 双保险：引导局恒普通（10-12 拍板「每次引导战力一样」），绝不被保底污染。
        // 【2026-11-23】绿档也是低档：白 / 绿都触发保底升稀有，否则绿占 3 成会把保底稀释掉。
        // 【2026-11-24】第 1 章第 1 关绝对不蓝：保底也不许把白/绿升成稀有（硬闸，双保险）；其余章不受限。
        if (forceAtLeastRare && !fixedForTutorial && !(chapter == 1 && chapterStage0 == 0) && rarity != null
            && (rarity.Id == "NORMAL" || rarity.Id == "UNCOMMON"))
        {
            var rareRule = FindRarityRule("RARE");
            if (rareRule == null || rareRule.Id != "RARE")
                Debug.LogError("[RiftEquipGenerator] 保底稀有取不到 RARE 品质规则（rarity 表缺行？），本次保持 roll 出的品质，不静默升档");
            else
            {
                rarity = rareRule;
                pityUpgraded = true;
            }
        }
        // forceWeapon 由引导宝箱传入：宝箱只掉武器，避免误给防具；否则保留默认 45% 武器概率。
        // 引导确定性化：必为主手武器（引导第一拍定稿就是「一抽(武器)」）。
        bool wantWeapon = forceWeapon || (fixedForTutorial ? true : Random.value < WeaponChance());
        var slot = PickSlot(wantWeapon, job, fixedForTutorial);
        if (slot == null) return null;

        // 【2026-12-28 主属性池按章节分池】主属性「抽什么」的唯一真源 = equip_main_pool.csv（AffixPoolTables.MainPoolOf）：
        // 部位 × 装备品质闸 × 章节闸 × 已落地/职业白名单 → 加权抽 1 条。前期只出基础属性，好属性按章节解锁
        // （HEAD 攻击只在第 5 章后的传奇装备、HAND 元素伤害第 3 章起）；缺表/无行时回退旧 equip_slot_pools 主属性池。
        var main = PickMainAttr(slot.SlotId, slot, job, chapter, rarity != null ? rarity.Id : "NORMAL", fixedForTutorial);
        if (string.IsNullOrEmpty(main))
            main = slot.IsWeapon ? "ATK" : "HP";

        EquipSlotType slotType = MapSlotType(slot.SlotId, job);
        // 【2026-10-12 主人拍板】外观模板按稀有度取同档（传奇只挑传奇模板，稀有 / 普通不挑传奇模板）
        // 【2026-10-18 方案A 主人拍板】武器数值锚定模板 → 模板挑选前置（主属性 roll 要用模板攻击值）
        EquipTemplate visual = PickVisualTemplate(slotType, job, fixedForTutorial, rarity.Id == "LEGEND", rarity.Id);
        // 本职业没有可用武器模板 → 这件直接不掉，不拿别职业武器凑数
        if (visual == null && slot.IsWeapon) return null;

        // 2026-10-12 主人拍板：掉落数值随章节成长（复用怪物同款 ChapterStatScaleTable，
        // Ch1 森林 0.88 → Ch8 冰川 2.12）——后期掉的传奇 > 前期掉的，
        // 解决「前期掉落的装备到后期还是一样的数值」。词条 +10（RIFT_DROP_ATTR_BONUS）不变。
        // 【2026-10-18 主人拍板】武器数值要有区间、随关卡慢慢涨：
        //   ① 再乘章内关卡爬坡（stage_stat_scale 1.00→1.50），同一章里后打的关掉的装备更好；
        //   ② 主属性**不再吃** RIFT_DROP_ATTR_BONUS(+10)——那是随机词条的加成，
        //      误加到主属性上导致普通武器凭空多 10 点攻击（实锤：旧短刃 普通=区间4.5~6×0.9×0.88≈4，却显示+15）。
        // 【2026-10-18 方案A 主人拍板「怎么一上来抽的武器还不如初始的」根因修复】
        //   旧链：武器主属性 = ATK 区间 roll（普通 4.5~6 × BaseMul0.9 × growth0.88 ≈ 3.6~4.8，
        //   抽奖再 ×1.18 ≈ 4.2~5.6）< 初始武器模板值 6.6 → 怎么抽都不如初始；
        //   且模板自带 ATK（6.6~55，含主人调的 18/19/20=42/45/48）完全不参与数值，只当外观 —— 55 攻外观出 4 点面板。
        //   新链：武器主属性 = 模板攻击值 × roll(1.0~1.1) × chapterGrowth（抽奖路径再 ×DraftWeaponAttackMul 1.18）。
        //   模板分档与品质对齐见 PickVisualTemplate（普通≤15 / 稀有≤25 / 传奇不限）；roll 下限 1.0 = 不低于模板标注。
        //   防具路径不变；引导也走模板锚定，但 roll 钉死 1.0（确定性），保证首抽 ≥ 初始武器（主人拍板）。
        int stageIdx0 = ChapterManager.Instance != null ? ChapterManager.Instance.currentStageIndex : 0;
        // 【2026-11-13 根因修复·主人报「2-1 出 40 攻稀有弓」】
        // 旧写法走 GetStageStatScale(stageIdx0) 单参版 = 批 B1 时代「固定 5 节」的行映射 {0,2,4,7,9}，
        // 对 5/8/10 节混排的现网是错的：
        //   第 1 章（5 节）第 3/4/5 节拿到 1.18/1.33/1.50，而 2026-11-11 主人拍板的章内缓坡是 1.06/1.11/1.18；
        //   第 2 章（8 节）第 5~8 节全部被钳到尾档 1.50（GetStageStatScale 单参版对 idx≥5 直接返回行9）。
        // 后果：稀有弓在 1-5 能到 8.09×3.6×0.88×1.50≈38.4（今天 Editor.log 实测 ch=1 档=RARE 最终=36.73），
        // 玩家打完 1-5 带着这件进 2-1，看到的就是「2-1 的 40 攻稀有弓」。
        // 正确出口 = 带章上下文的双参版（2026-11-03 方案A：8/10 节章按节数摊满 10 档，不再吃尾档），
        // 【2026-11-24 主人拍板「修章内不同步」】主线正式关的章内成长改走真源节数
        // StagesPerGrandOf（现网每章 10 节），与怪物侧 getStatScale 用的同一个 subs 对齐。
        // 旧写法恒传 STAGES_PER_GRAND=5，命中 GetStageStatScale 的 subs==5 缓坡分支：
        // 第 6~10 关被钳在 1.18，怪物同期涨到 1.23~1.50 → 章末装备滞后 21.3%(Ch1)/28.5%(Ch2-8)。
        // 裂隙/副本/竞技场/支线岛仍走固定 5（独立玩法，不随主线节数漂移；进本 stageIdx 恒 0，两者同为 1.00）。
        int subsPerGrand = chapterStage0 >= 0
            ? GameConfig.StagesPerGrandOf(chapter)
            : GameConfig.STAGES_PER_GRAND;
        // 【2026-11-24 主人拍板「曲线要起伏」】章内倍率改走<b>单调版</b>（取本章历史最高）：
        // 波浪表在谷关（关4/6/9）会比前一个峰低 9~12%，装备若跟着回落，
        // 玩家刚打完精英、正觉得变强，转头看到三选一全是垃圾 —— 与奖励兑现直接打架。
        float chapterGrowth = ChapterStatScaleTable.Get(Mathf.Max(1, chapter))
                              * GameConfig.GetStageStatScaleMonotonic(stageIdx0, subsPerGrand);
        float tplAtk = 0f;   // 先赋值：&& 短路时 TryGetTemplateAttack 可能不执行，out 变量需明确赋值
        // 【2026-10-19 主人拍板·方案A】模板锚定只适用于攻击类主属性（ATK / MAGIC_ATK）。
        // 根因：WEAPON_OFFHAND 主属性池 = 攻击:70|攻速:30，卷出「攻速」时旧代码照样把模板攻击值
        // （如丝纹袖 ATK=7）×roll×chapterGrowth 塞给攻速 → 7×1.04×1.04≈7.59 存成百分比 →
        // 「攻速 +759%」、实战攻速 ×8.6、战力虚胖 +1863（锚定分支绕过了 RollAttrValue 里的 ×0.01 保护）。
        // 同类隐患：WEAPON_MACE 卷出「生命」主属性也会被塞攻击值。现在非攻击类主属性一律走
        // RollAttrValue 正常通道（攻速 → 5~12 点 ×0.01 = +5%~12%，生命 → HP 区间），锚定行为不变。
        bool mainIsAttack = main == "ATK" || main == "MAGIC_ATK";
        bool anchorToTemplate = slot.IsWeapon && mainIsAttack && visual != null
                                && TryGetTemplateAttack(visual, main == "MAGIC_ATK", out tplAtk);
        // 【2026-11-13 主人拍板「按章节的平均值加系数、必须比初始武器好、别写死」】
        // 正式局武器攻击主属性 = 本章普通怪平均 baseAttack × 档位系数 × chapterGrowth；
        // 三档系数真源 = combat_tuning 表 EQUIP_ATK_TIER_*（GameConfig.EquipAtkTierLo/Hi 读表）。
        // 模板退回纯外观/命名/伤害类型职责（10-18 方案A 的模板数值锚定正式局退役）；
        // 引导局（确定性）与敌人表缺失（LogError 可见）仍走模板锚定，行为不变。
        float enemyAvg = slot.IsWeapon && mainIsAttack && !fixedForTutorial ? EnemyAvgBaseAtk(chapter) : 0f;
        bool enemyAnchored = enemyAvg > 0f;
        float tierLo = GameConfig.EquipAtkTierLo(rarity.Id);
        float tierHi = GameConfig.EquipAtkTierHi(rarity.Id);
        // 配表 LO>HI 属配置错误：报出来（不静默），本次按 LO 单值生成，避免 Random.Range 反区间。
        if (tierHi < tierLo)
        {
            Debug.LogError($"[RiftEquipGenerator] combat_tuning 档位系数区间反了：{rarity.Id} LO={tierLo:F2} > HI={tierHi:F2}");
            tierHi = tierLo;
        }
        // 2026-11-23：保底升档件取档位下限 tierLo（区间随机留给自然掉落的稀有）。
        float anchorRoll = fixedForTutorial ? 1.0f : Random.Range(1.0f, 1.1f);
        // 【2026-11-25 修复「一件装备 +40% 暴击、两件 100% 暴击」】
        // 百分比类词条（暴击率 / 暴击伤害 / 攻速 / 减伤 / 移速 / 吸血 …）不随章节放大：
        // 表里传奇暴击 12%，ch7 的 chapterGrowth ≈ 3.124×1.46 ≈ 4.56，会被放大成 55% ——
        // 百分比本身是「绝对比例」，乘章节成长没有物理意义。平属性（攻/防/血）继续乘。
        // 判定真源仍是 IsRateAttr 一处，别在调用点各写一份名单。
        // 【2026-12-28 调装备成长】防具类平属性（HP/DEF/MAGIC_DEF/力量/智力）不再吃满章节成长：
        // 走 GrowthOfAttr（1 + (chapterGrowth-1) × EQUIP_ARMOR_GROWTH_FACTOR，缺省 0.5），
        // 避免单件传奇头盔防御被放大到角色基础 8~10 倍、折战力 +500；攻/魔攻与速率类口径不变。
        float GrowthOf(string attrId) => GrowthOfAttr(attrId, chapterGrowth);
        float mainVal = enemyAnchored
            ? enemyAvg * (pityUpgraded ? tierLo : Random.Range(tierLo, tierHi)) * chapterGrowth
            : anchorToTemplate
                ? tplAtk * anchorRoll * chapterGrowth
                : RollAttrValue(main, rarity.Id, rarity.BaseMul, false, fixedForTutorial, pityUpgraded) * GrowthOf(main);
        // 【2026-11-13】主属性下限：整条随机分布平移到「不低于初级装备」，不做硬钳。
        // 硬钳会让 Ch1 普通装低半段全部落在同一个数（卡面 RoundToInt 后一模一样，
        // 2026-10-20 主人报过「两次抽出同一个武器 数值都一样」），平移保住随机区间宽度。
        float mainFloor = fixedForTutorial ? 0f : StarterFloor(main, starter);
        float mainRolledMin = enemyAnchored
            ? enemyAvg * tierLo * chapterGrowth
            : anchorToTemplate
            ? tplAtk * chapterGrowth                                      // anchorRoll 下限恒 1.0
            : RolledMin(main, rarity.Id, rarity.BaseMul, GrowthOf(main));
        mainVal = LiftToStarterFloor(mainVal, mainRolledMin, mainFloor);
        mainVal *= difficultyMul;   // 【2026-11-19 R2】难度系数乘在保底平移之后（先 floor 再乘）
        if (enemyAnchored)
            Debug.Log($"[EQUIP-FLOOR] ch={chapter} 敌人均值={enemyAvg:F2} 档={rarity.Id} " +
                      $"区间=[{tierLo:F2},{tierHi:F2}]×A 最终={mainVal:F2} 初始基准={starter.Attack:F2}" +
                      (pityUpgraded ? " 保底最低档" : ""));
        var attrs = new List<AttrBonusData>();
        if (TryMapAttr(main, mainVal, job, out var mainBonus))
            attrs.Add(mainBonus);

        int affixCount = rarity.AffixMin >= rarity.AffixMax
            ? rarity.AffixMin
            : Random.Range(rarity.AffixMin, rarity.AffixMax + 1);
        // 引导确定性化：NORMAL 本就 0 词条；即便将来配表改了词条数，也按确定性走，不引入随机。
        if (fixedForTutorial) affixCount = Mathf.Max(0, rarity.AffixMin);
        // 2026-11-23：保底升档件取该档最少词条（与「最低属性」同口径）。
        if (pityUpgraded) affixCount = Mathf.Max(0, rarity.AffixMin);
        // 【2026-12-27 词条池统一】随机词条段改走 EquipAffixRoller（与洗炼共用同一套池/品质概率/数值区间）：
        // 词条品质按章节抽（第 1 章无史诗/传奇），属性按 affix_pool 的章节闸/品质闸/职业白名单过滤后加权抽，
        // 数值按 affix_value_band 对应词条品质区间。主属性段（上方）口径完全不动。
        var used = new HashSet<string> { main };
        var starterBounds = new EquipAffixRoller.StarterBounds { Attack = starter.Attack, Defense = starter.Defense };
        Rarity equipRarity = MapToEngineRarity(rarity.Id);
        for (int a = 0; a < affixCount; a++)
        {
            var bonus = EquipAffixRoller.RollOne(
                slot.SlotId, job, chapter, chapterGrowth, equipRarity, used,
                attrBonus, difficultyMul, starterBounds, fixedForTutorial, pityUpgraded);
            if (bonus == null) break;   // 池/区间无候选（表缺失已 LogError）→ 与原逻辑一致提前结束该件词条段
            attrs.Add(bonus);
        }

        // 【2026-11-22 主人拍板「降数值 / 第一章不要有高过里程武器的」】
        // 只钳第一章**关卡结算掉落**的武器（capToMilestone 由 Settlement 调用点传 true）——
        // 抽奖 / 裂隙 / 局内商店 / 引导宝箱都传默认 false，产出曲线一字不动。
        // 钳点放在 attrs 成型后（保底平移 + 难度系数都已落定），上限真源 = combat_tuning（缺表回退默认）。
        // 只碰主属性（攻/魔攻）与火伤；主属性封顶后不再触发保底平移（此处在平移之后，顺序无冲突）。
        if (capToMilestone && chapter == 1 && slot.IsWeapon && !fixedForTutorial)
        {
            float mainCap = GameConfig.Chapter1DropWeaponMainCap;
            float fireCap = GameConfig.Chapter1DropWeaponFireCap;
            for (int i = 0; i < attrs.Count; i++)
            {
                var a = attrs[i];
                if (a == null) continue;
                if (a.attrType == AttrType.Attack || a.attrType == AttrType.MagicAttack)
                    a.value = Mathf.Min(a.value, mainCap);
                else if (a.attrType == AttrType.FireDamage)
                    a.value = Mathf.Min(a.value, fireCap);
            }
        }

        // （slotType / visual 已上移到主属性 roll 之前 —— 方案A 武器锚模板需要先拿到模板）
        // 2026-09-27 主人要求「副本掉的装备名字和图片也要对齐」——根因在这里：
        // 旧写法先按职业/魔法分池挑出正确的模板 visual（名字、图标、spum 三者一致），
        // 紧接着又用「按部位纯随机」的外观表 id 盖掉 spumName —— 于是名字来自模板、
        // 手上拿的却是随机抽到的另一类武器（法师掉「法杖」却举着斧/剑），
        // 而且 ResolveKind 也拿错 spum，攻击距离和特效一并判错。
        // 真源唯一：有模板就用模板自己的 spumName；外观表只在没有模板（防具临时件）时兜底。
        string appearanceId = null;
        string spum = visual != null ? visual.spumName : null;
        if (string.IsNullOrEmpty(spum))
        {
            appearanceId = EquipAppearanceTables.PickAppearanceId(slotType, slot.IsWeapon);
            spum = EquipAppearanceTables.ResolveSpumName(appearanceId, null);
        }

        var inst = new EquipInstance();
        inst.template = visual;
        inst.templateId = visual != null ? visual.templateId : ("rift_" + slot.SlotId.ToLowerInvariant());
        inst.appearanceId = appearanceId;
        inst.spumNameOverride = spum;
        inst.icon = visual != null ? visual.icon : null;
        if (inst.icon == null && visual != null)
        {
            visual.ResolveIcon();
            inst.icon = visual.icon;
        }
        // 【2026-12-24 主人拍板】装备统一 1×1，不再按模板占多格
        inst.gridWidth = 1;
        inst.gridHeight = 1;
        inst.slotType = slotType;
        inst.weaponType = visual != null ? visual.weaponType : (slot.IsWeapon ? WeaponType.OneHand : WeaponType.None);
        inst.weaponHand = visual != null ? visual.weaponHand : WeaponHandSlot.MainHand;
        // 2026-10-09 主人拍板：掉落/抽奖实例必须带上武器伤害类型。
        // 旧写法 inst.weaponAttackType 走枚举默认值（Physical），而 PickVisualTemplate 已按
        // PlayerJobBaseStats.IsMagicJob 挑魔法武器模板 → 法师/牧师掉出来的武器 weaponAttackType 可能是物理。
        inst.weaponAttackType = visual != null
            ? visual.weaponAttackType
            : (PlayerJobBaseStats.IsMagicJob(job) ? WeaponAttackType.Magic : WeaponAttackType.Physical);
        if (slot.IsWeapon && WeaponLoadoutRules.IsLoadoutItem(inst))
            inst.slotType = WeaponLoadoutRules.ResolveLogicalSlot(inst);
        inst.rarity = MapToEngineRarity(rarity.Id);
        inst.star = Mathf.Clamp((int)inst.rarity - 1, 0, (int)inst.rarity);
        inst.requireLevel = 1;
        // 【2026-12-27 词条池统一】记下掉落来源章：洗炼按「装备掉落章节」取词条池/数值区间（老档缺省 0 → 回退玩家当前章）
        inst.sourceChapter = Mathf.Clamp(chapter, 1, 8);
        inst.attrBonus = attrs;
        inst.baseAttrCount = attrs.Count > 0 ? 1 : 0;

        // 2026-10-09 主人拍板：模板 globalBonus / 被动在掉落与抽奖路径也生效。
        // 路径A（GenerateOne）原本只读模板外观、属性全来自 csv，于是 16 件传奇武器模板里
        // 写好的 globalBonus / skillPassives 在副本掉落和抽奖里全部拿不到。
        // 回灌进实例的两个字段（仅视觉模板存在时）：
        //   - globalBonus：直接引用模板（与路径B GenerateFromTemplate 第66行一致）。
        //     注意：globalBonus 由 EquipStatRollup.AppendEquipBonuses 并入局内属性汇总
        //     （2026-10-09 主人拍板：装备上就在局内生效，出战斗清零），本处只需把模板值带进实例即可。
        //   - skillPassives：必须显式深拷贝进 inst.skillPassives，不能只靠 inst.template = visual。
        //     因为 EquipStatRollup.AppendSkillPassives 读的是 equip.skillPassives（实例字段，
        //     见 Systems/EquipStatRollup.cs:83），并非 inst.template.skillPassives。
        // ⚠ 绝不要把 globalBonus / skillPassives 塞进 inst.attrBonus：会破坏 baseAttrCount 与
        //   词条数语义（WeaponAffixSystem 依赖它算词条数）。
        // 【2026-10-12 主人拍板】引导确定性化武器 = 白板：模板被动/property 不灌进实例
        // （主人报「为什么一个白色武器还有技能还有两个属性」—— 引导武器只留 主ATK + 名字/图标/SPUM）。
        // 正式关掉落/抽奖不受影响（10-09 拍板原样生效）。
        // 【2026-10-18 主人拍板】模板 globalBonus / skillPassives 是**传奇专属待遇**（见 equip_rarity_rules：
        // 「传奇再挂一条被动」）。稀有/普通品质兜底套了传奇外观模板时不得全额白送
        // —— 否则前期抽到「稀有·王庭礼剑」= 攻击+64、吸血7% 一步登天（一箭一个的元凶）。
        if (visual != null && !fixedForTutorial && rarity.Id == "LEGEND")
        {
            inst.globalBonus = visual.globalBonus;
            inst.skillPassives = new List<AttrBonusData>();
            if (visual.skillPassives != null)
            {
                for (int i = 0; i < visual.skillPassives.Count; i++)
                {
                    var p = visual.skillPassives[i];
                    if (p == null) continue;
                    inst.skillPassives.Add(new AttrBonusData
                    {
                        attrType = p.attrType,
                        value = p.value,
                        isPercent = p.isPercent
                    });
                }
            }
        }

        inst.equipName = BuildName(rarity, slot, visual);
        return inst;
    }

    /// <summary>
    /// 2026-10-12 主人拍板：掉落 / 抽奖稀有度权重按**章节**走，与隐藏等级彻底脱钩
    /// （主人原话「我说的是整个章节的抽奖几率，跟等级无关」）。
    /// 旧真源 HiddenLevelSystem.GetRarityWeights（hidden_level_rules.csv 等级轴）已废于此用途。
    /// 【2026-10-12 稀有度梯度】主人原话「1，20% 2,25% 3,30% 4,35% 按这个概率走」，
    ///   且「可以多一点少一点，不用非得是整 5 的倍数，35.5 / 46.3 这都可以」：
    ///   Ch1 稀有 20% / Ch2 25% / Ch3 30% / Ch4 35%；Ch5 起沿曲线继续上浮（小数允许）。
    ///   **传奇列**（当时 0/1/2/3/3/6/8/10，Ch1 恒 0；2026-10-24 见下行上调）。
    /// 想调几率只改这一处（权重值，同章内三档自动归一）。
    /// 【2026-10-24 主人拍板】传奇列上调（0/3/5/7/7.5/10.5/12.5/14.5），RARE 列不动（10-12 拍板梯度 20/25/30/35 保持），Ch1 恒 0 不动。
    /// 【2026-10-24 晚 主人拍板·方案A】三选一界面「一打开就见传奇」—— 根因是界面一次展示 3 件
    ///   独立掷品质的装备，开界面见传奇概率 = 1-(1-p)³，比单件率高近 3 倍。主人选方案A：
    ///   传奇列在当日上调基础上**砍半**（1.5/2.5/3.5/3.75/5.25/6.25/7.25），
    ///   NORMAL / RARE 两列零变动。单开界面见传奇概率：Ch2 ≈4.4% / Ch4 ≈10.2% / Ch8 ≈20%。
    /// 【2026-11-23 主人拍板】第 1 章白多蓝少：稀有 20% → 10%（普通 80% → 90%），传奇仍恒 0；Ch2-8 零变动。
    /// 同日另定：保底升档时取「高一档里最低属性」（见 GenerateOne 的 pityUpgraded 分支）。
    /// 【2026-11-24 主人拍板】第 1 章章内爬坡：主线关1 蓝0% → 关10 蓝5%（线性），关1 保底也不升蓝。
    /// 【2026-11-24 主人再拍板】全章统一：每章蓝率 +5%、章内仍 0→5% 线性 —— Ch1 0→5%、Ch2 5→10%……
    /// Ch8 35→40%；传奇 Ch1 恒0、Ch2 起固定2%；白绿按各章原有权重比等比让位。
    /// 【2026-11-24 主人再拍板·关型倾斜】主线正式关：Boss 蓝/橙 ×1.60（蓝封顶随关号 50%→55%、橙封顶 4%）、
    /// 精英 ×1.35、普通 ×0.82；关5/10(Boss)、关3/8(精英)正是波浪曲线四个峰，
    /// 六关普通回落抵消后全局期望仅 +8% 左右（「还是按原先几率，可适当提高」）。
    /// chapterStage0=-1 表示非主线（副本/裂隙/竞技场/支线岛），取该章章末上限，零影响。
    /// 【2026-11-24 主人再拍板】困难 / 噩梦档的精英 / Boss 关再叠难度品质补偿（困难 ×1.10 / 噩梦 ×1.20），
    /// 普通关三档完全一致 —— 高难度怪更肉，品质也要更值；封顶随难度微升，不整体放水。
    /// </summary>
    static void ChapterRarityWeights(int chapter, StageType stageType, int chapterStage0, int difficulty,
                                     out float wNormal, out float wUncommon, out float wRare, out float wLegend)
    {
        int ch = Mathf.Clamp(chapter, 1, 8);
        // 各章原有白:绿权重比（只保留比例，绝对值按剩余份额等比让位）。
        float baseN, baseU;
        switch (ch)
        {
            case 2: baseN = 42f;  baseU = 33f;   break;
            case 3: baseN = 31f;  baseU = 33.5f; break;
            case 4: baseN = 22f;  baseU = 30f;   break;
            case 5: baseN = 15f;  baseU = 25f;   break;
            case 6: baseN = 10f;  baseU = 19f;   break;
            case 7: baseN = 6f;   baseU = 14f;   break;
            case 8: baseN = 3f;   baseU = 9f;    break;
            default: baseN = 62f; baseU = 31f;   break;
        }
        // 蓝：每章 +5%，章内 0→5% 线性。主线取章内关号；非主线取该章章末上限。
        // 章末关号取真源 StagesPerGrandOf（现网每章 10 节 → 9）；将来改节数自动跟随，不写死魔法数。
        float lastStage = Mathf.Max(1f, GameConfig.StagesPerGrandOf(ch) - 1);
        float stage = chapterStage0 < 0 ? lastStage : Mathf.Clamp(chapterStage0, 0, (int)lastStage);
        float pRare = 0.05f * (ch - 1) + 0.05f * stage / lastStage;
        // 传奇：第 1 章恒 0，第 2 章起固定 2%（RollRarity 内 Ch1 另有一道强制 0 双保险）。
        // 【2026-11-25 回滚】上一轮我把「橙装属性有问题」误读成「橙装太多」，擅自把 2% 砍到 0.6% ——
        // 主人没有要求改产率，已原样恢复（0.02 / 封顶 0.04）。
        float pLegend = ch <= 1 ? 0f : 0.02f;
        // 【2026-11-24 主人拍板·关型倾斜】峰关提高品质、谷关回落，整体仍按原几率略提。
        // chapterStage0>=0 = 主线正式关（局内抽奖与战后结算均满足）；副本/裂隙/竞技场/支线岛不进。
        // 加密点：Boss 关5/10、精英关3/8 与其血量峰同位置，抽到的装备也形成四个小高潮。
        if (chapterStage0 >= 0)
        {
            float rareMul = 0.82f, legendMul = 1f;
            if (stageType == StageType.Boss) { rareMul = 1.60f; legendMul = 1.60f; }
            else if (stageType == StageType.Elite) { rareMul = 1.35f; legendMul = 1.35f; }
            // 【2026-11-24 主人拍板】困难 / 噩梦的精英 / Boss 关再叠品质补偿：
            // 高难度怪更肉，只加属性不加品质会「更难却不更值」；普通关三档一律 ×1，不整体放水。
            int diffTier = Mathf.Clamp(difficulty, 0, 2);
            if (stageType == StageType.Boss || stageType == StageType.Elite)
            {
                float diffRareMul = diffTier == 2 ? 1.20f : (diffTier == 1 ? 1.10f : 1f);
                rareMul *= diffRareMul;
                legendMul *= diffRareMul;
            }
            // 蓝封顶随章内关号微升（关5≈52% → 关10 55%）：既压住后期泛滥，
            // 又保证大 Boss 仍是全章最高峰（固定 55% 会把关5/关10 压成同一高度）。
            // 传奇封顶 4%，防止第 8 章 Boss 一抽橙装泛滥。
            // 封顶同步随难度微升（困难 +2% / 噩梦 +4%），保证后期 Boss 也体现档位差异。
            float rareCap = 0.50f + 0.05f * stage / lastStage + 0.02f * diffTier;
            pRare = Mathf.Clamp(pRare * rareMul, 0f, rareCap);
            pLegend = Mathf.Clamp(pLegend * legendMul, 0f, 0.04f + 0.005f * diffTier);
        }
        // 直接以「目标概率」当权重：RollRarity 归一化后四档概率即此值（和为 1）。
        wRare = pRare;
        wLegend = pLegend;
        float rest = 1f - pRare - pLegend;
        float nuSum = baseN + baseU;
        wNormal = rest * baseN / nuSum;
        wUncommon = rest * baseU / nuSum;
    }

    static RiftEquipTables.RarityRule RollRarity(int chapter, StageType stageType, int chapterStage0 = -1, int difficulty = 0)
    {
        var rules = RiftEquipTables.Rarities;
        if (rules == null || rules.Count == 0)
            return FallbackRarity();

        // 稀有度唯一真源：章节曲线（ChapterRarityWeights）。勿改回隐藏等级或关卡段权重。
        ChapterRarityWeights(chapter, stageType, chapterStage0, difficulty, out float wN, out float wU, out float wR, out float wL);
        float total = 0f;
        var weights = new float[rules.Count];
        for (int i = 0; i < rules.Count; i++)
        {
            float w = WeightForRarity(rules[i].Id, wN, wU, wR, wL);
            // 第 1 章绝不掉传奇（双保险：Ch1 曲线权重本就为 0，防将来调曲线误给）。
            if (rules[i].Id == "LEGEND" && Mathf.Max(1, chapter) <= 1)
                w = 0f;
            weights[i] = w;
            total += w;
        }
        if (total <= 0f) return rules[0];

        float roll = Random.Range(0f, total);
        float acc = 0f;
        for (int i = 0; i < rules.Count; i++)
        {
            acc += weights[i];
            if (roll < acc) return rules[i];
        }
        return rules[rules.Count - 1];
    }

    /// <summary>品质ID → 章节权重映射（2026-10-12 前叫 WeightForHidden，彼时真源是隐藏等级）。</summary>
    static float WeightForRarity(string rarityId, float wNormal, float wUncommon, float wRare, float wLegend)
    {
        switch (rarityId)
        {
            case "UNCOMMON": return wUncommon;   // 2026-11-23 绿档，缺这行会并进白
            case "RARE": return wRare;
            case "LEGEND": return wLegend;
            default: return wNormal;
        }
    }

    [System.Obsolete("稀有度真源是 ChapterRarityWeights 章节曲线，不要接关卡段权重。")]
    static int WeightForStage(RiftEquipTables.RarityRule r, StageType stageType)
    {
        switch (stageType)
        {
            case StageType.Boss: return r.W21to30;
            case StageType.Elite: return r.W11to20;
            default: return r.W1to5;
        }
    }

    static RiftEquipTables.RarityRule FallbackRarity()
    {
        return new RiftEquipTables.RarityRule
        {
            Id = "NORMAL",
            Name = "普通",
            BaseMul = 0.9f,
            AffixMin = 0,
            AffixMax = 0,
            AffixMul = 1f,
            Prefixes = new[] { "普通的" },
            W1to5 = 100
        };
    }

    /// <summary>副手掉落池的部位 id（equip_slot_pools.csv 的 WEAPON_OFFHAND 行）。</summary>
    const string OffHandSlotId = "WEAPON_OFFHAND";

    /// <summary>
    /// 【2026-10-11 主人拍板】副手武器占武器掉落的比重。
    /// 主人原话「抽奖的也可以抽到副手的武器」—— 副手是独立的一件，但主手仍是主流，
    /// 所以给 30%：抽到副手是「赚到一件」，不至于抢掉主手的位置。
    /// </summary>
    const float OffHandWeaponChance = 0.30f;

    static RiftEquipTables.SlotPool PickSlot(bool wantWeapon, PlayerJobId job, bool fixedForTutorial = false)
    {
        var slots = RiftEquipTables.Slots;
        if (slots == null || slots.Count == 0) return null;

        var pool = new List<RiftEquipTables.SlotPool>();
        string jobName = PlayerJobDefs.Get(job).DisplayName;
        for (int i = 0; i < slots.Count; i++)
        {
            var s = slots[i];
            if (wantWeapon)
            {
                if (!s.IsWeapon) continue;
                // 【2026-10-11】副手池单列，不跟职业武器池混在一起掷（见下面那段副手分支）。
                if (s.SlotId == OffHandSlotId) continue;
                if (s.JobFilter == jobName || s.JobFilter.Contains(jobName))
                    pool.Add(s);
            }
            else
            {
                if (s.IsWeapon) continue;
                // 仅头胸手脚
                if (s.SlotId == "HEAD" || s.SlotId == "CHEST" || s.SlotId == "HAND" || s.SlotId == "FOOT")
                    pool.Add(s);
            }
        }

        // 【2026-10-11 主人拍板】副手武器也能抽到：命中就把候选整池换成副手池，
        // 抽不中就还是走本职业武器池。副手只占 30%，主手仍是主流。
        // 引导确定性化：跳过这 30% 随机（固定走本职业主手武器池）。
        // 【2026-10-19 主人拍板】副手池 10-18 起只出盾，盾仅剑盾卫士能装（TemplateMatchesJob）——
        //   非剑盾职业命中这 30% 只会抽空少一件（修复前更是抽出一堆防具外观占盾位）。
        //   现在非剑盾职业直接不进副手池，这 30% 落回本职业主手武器池，武器掉率结构不变。
        if (wantWeapon && !fixedForTutorial && job == PlayerJobId.SwordShield
            && Random.value < OffHandChance())
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].SlotId != OffHandSlotId) continue;
                pool.Clear();
                pool.Add(slots[i]);
                break;
            }
        }

        if (pool.Count == 0)
        {
            // 武器池空则回退防具
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                if (!s.IsWeapon && (s.SlotId == "HEAD" || s.SlotId == "CHEST" || s.SlotId == "HAND" || s.SlotId == "FOOT"))
                    pool.Add(s);
            }
        }
        if (pool.Count == 0) return null;

        // 2026-10-09 主人拍板：防连续同槽。pool 全为防具部位时，排除上一次抽到的槽位，
        // 让「每次都是鞋」不再连着出现；候选只剩 1 个时保持原样（不排除）。
        // 【2026-11-25】武器分支不走排除（池里常只剩主手一个），改在 WeaponChance / OffHandChance 降权。
        if (!pool[0].IsWeapon && pool.Count > 1 && !string.IsNullOrEmpty(_lastArmorSlotId))
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i].SlotId == _lastArmorSlotId) { pool.RemoveAt(i); break; }
            }
        }

        // 引导确定性化：固定取候选第一个（表顺序稳定，跨次运行一致），不掷随机。
        if (fixedForTutorial) return pool[0];

        var picked = pool[Random.Range(0, pool.Count)];
        if (!picked.IsWeapon) _lastArmorSlotId = picked.SlotId;
        // 【2026-11-25】武器/防具统一记一笔，下次抽到同部位时降权（见 WeaponChance / OffHandChance）。
        _lastSlotType = MapSlotType(picked.SlotId, job);
        _hasLastSlot = true;
        return picked;
    }

    /// <summary>抽奖「出武器」的概率：上一次抽到主手时降权，避免连着出同一个部位。
    /// 非剑盾职业武器池只有主手一行，只能降类别概率；剑盾另有副手可出，同样按此降。</summary>
    static float WeaponChance()
    {
        return _hasLastSlot && _lastSlotType == EquipSlotType.MainHand
            ? RepeatWeaponChance : BaseWeaponChance;
    }

    /// <summary>副手命中率：上一次抽到副手时降权（主手不受影响）。</summary>
    static float OffHandChance()
    {
        return _hasLastSlot && _lastSlotType == EquipSlotType.OffHand
            ? RepeatOffHandChance : OffHandWeaponChance;
    }

    /// <summary>每局开始清掉「上一次部位」记忆（唯一调用点 = RunDraftDirector.OnRunStart 新局分支）。
    /// 防具排除与武器降权共用这份记忆，必须一起清，否则新局首抽会继承上一局最后一件的部位。</summary>
    public static void ResetLastSlotMemory()
    {
        _lastArmorSlotId = null;
        _lastSlotType = EquipSlotType.Head;
        _hasLastSlot = false;
    }

    /// <summary>只从已落地词条里抽，未映射 ID 不占词条位、不进实例。
    /// 2026-09-26 主人拍板：毒伤只给游侠，职业白名单走表，不写死——非本职业白名单的词缀（如毒）直接不 roll。</summary>
    static string PickWeightedLanded(List<RiftEquipTables.WeightedAttr> pool, PlayerJobId job, HashSet<string> exclude = null, bool fixedForTutorial = false)
    {
        if (pool == null || pool.Count == 0) return null;
        int total = 0;
        for (int i = 0; i < pool.Count; i++)
        {
            string id = pool[i].AttrId;
            if (exclude != null && exclude.Contains(id)) continue;
            if (!RiftEquipTables.IsCombatLanded(id)) continue;
            if (!RiftEquipTables.IsAttrAllowedForJob(id, job)) continue;
            total += Mathf.Max(0, pool[i].Weight);
        }
        if (total <= 0) return null;

        // 引导确定性化：取权重最大的落地词条（并列取表序第一）—— 武器主池即 ATK，跨次运行一致。
        if (fixedForTutorial)
        {
            int bestW = -1;
            string bestId = null;
            for (int i = 0; i < pool.Count; i++)
            {
                string id = pool[i].AttrId;
                if (exclude != null && exclude.Contains(id)) continue;
                if (!RiftEquipTables.IsCombatLanded(id)) continue;
                if (!RiftEquipTables.IsAttrAllowedForJob(id, job)) continue;
                int w = Mathf.Max(0, pool[i].Weight);
                if (w > bestW) { bestW = w; bestId = id; }
            }
            return bestId;
        }

        int roll = Random.Range(0, total);
        int acc = 0;
        for (int i = 0; i < pool.Count; i++)
        {
            string id = pool[i].AttrId;
            if (exclude != null && exclude.Contains(id)) continue;
            if (!RiftEquipTables.IsCombatLanded(id)) continue;
            if (!RiftEquipTables.IsAttrAllowedForJob(id, job)) continue;
            acc += Mathf.Max(0, pool[i].Weight);
            if (roll < acc) return id;
        }
        return null;
    }

    // ============================================================================
    // 【2026-12-28 主属性池按章节分池】唯一真源 = equip_main_pool.csv（AffixPoolTables.MainPoolOf）。
    //   过滤顺序：部位 → 章节闸(fromChapter ≤ 章节 ≤ toChapter) → 装备品质闸(minRarity ≤ 品质 ≤ maxRarity)
    //             → 已落地(IsCombatLanded) + 职业白名单(IsAttrAllowedForJob) → 按 weight 加权抽 1 条。
    //   引导局 fixedForTutorial：取权重最大（并列取表序第一）→ 跨次运行结果确定。
    //   表缺口（缺表 / 槽位无行 / 某章某品质过滤后空池）：Debug.LogError 报位置（同一键只报一次），
    //   按 ① 严格 → ② 忽略品质闸 → ③ 忽略章节闸 → ④ 都不闸 → ⑤ 旧 equip_slot_pools 主属性池 逐级回退，
    //   保证不会因为配表缺口让整件装备掉空；正常配满时永远不会走到回退分支。
    // ============================================================================

    static readonly HashSet<string> _mainPoolWarned = new HashSet<string>();

    /// <summary>装备品质 ID → 主属性池品质档 1..5（普通/优秀/稀有/史诗/传奇，与 Rarity 同号）。</summary>
    static int MainRarityTier(string rarityId)
    {
        switch (rarityId)
        {
            case "UNCOMMON": return 2;
            case "RARE": return 3;
            case "EPIC": return 4;
            case "LEGEND": return 5;
            default: return 1;   // NORMAL / 缺省
        }
    }

    /// <summary>
    /// 主属性池抽取公开出口（2026-12-28）：按 槽位 × 职业 × 章节 × 装备品质 抽 1 条主属性。
    /// 返回 false = equip_main_pool 无此槽位行（缺表/漏配），调用方走旧池回退。
    /// 某章某品质过滤后空池时按 ① 严格 → ② 忽略品质闸 → ③ 忽略章节闸 → ④ 双闸放开 逐级回退并 LogError 报位置
    /// （同一键只报一次），保证不会因为配表缺口让整件装备掉空；正常配满时永远走严格分支。
    /// </summary>
    public static bool TryPickMainAttr(string slotId, PlayerJobId job, int chapter, Rarity equipRarity, bool deterministic, out string attrId)
    {
        attrId = null;
        int ch = Mathf.Clamp(chapter, 1, AffixPoolTables.MaxChapter);
        int tier = Mathf.Clamp((int)equipRarity, 1, AffixPoolTables.QualityCount);
        var rows = AffixPoolTables.MainPoolOf(slotId);
        if (rows == null || rows.Count == 0)
        {
            // 槽位在 equip_main_pool 里没配行（新加部位忘了补表 / 表未 Cook）→ 报位置，让调用方回退旧池
            WarnMainPoolOnce("missing|" + slotId,
                "[RiftEquipGenerator] equip_main_pool 缺槽位 " + slotId + " 的主属性行 → 回退 equip_slot_pools.csv 旧主属性池");
            return false;
        }
        string picked = PickMainFromRows(rows, job, ch, tier, true, true, deterministic);
        if (!string.IsNullOrEmpty(picked)) { attrId = picked; return true; }

        // ① 忽略品质闸（保留章节闸）：该品质没配行时也不出章节外属性
        picked = PickMainFromRows(rows, job, ch, tier, true, false, deterministic);
        if (!string.IsNullOrEmpty(picked))
        {
            WarnMainPoolOnce("gate|" + slotId + "|" + ch + "|" + tier,
                "[RiftEquipGenerator] equip_main_pool 槽位 " + slotId + " 第" + ch + "章 品质档" + tier +
                " 无候选（品质闸），已忽略品质闸回退：" + picked);
            attrId = picked;
            return true;
        }
        // ② 忽略章节闸（保留品质闸）：该章没配行时也不越品质出超前属性
        picked = PickMainFromRows(rows, job, ch, tier, false, true, deterministic);
        if (!string.IsNullOrEmpty(picked))
        {
            WarnMainPoolOnce("gate|" + slotId + "|" + ch + "|" + tier,
                "[RiftEquipGenerator] equip_main_pool 槽位 " + slotId + " 第" + ch + "章 品质档" + tier +
                " 无候选（章节闸），已忽略章节闸回退：" + picked);
            attrId = picked;
            return true;
        }
        // ③ 两闸都放开（仍保留已落地 + 职业白名单）
        picked = PickMainFromRows(rows, job, ch, tier, false, false, deterministic);
        if (!string.IsNullOrEmpty(picked))
        {
            WarnMainPoolOnce("gate|" + slotId + "|" + ch + "|" + tier,
                "[RiftEquipGenerator] equip_main_pool 槽位 " + slotId + " 第" + ch + "章 品质档" + tier +
                " 无候选（章节闸+品质闸），已忽略双闸回退：" + picked);
            attrId = picked;
            return true;
        }
        return false;
    }

    /// <summary>主属性抽取（生产入口）：先走 equip_main_pool 新池，槽位无行时回退旧 equip_slot_pools 主属性池；
    /// 返回 null = 表与旧池都无候选（调用方兜底 ATK/HP）。</summary>
    static string PickMainAttr(string slotId, RiftEquipTables.SlotPool slot, PlayerJobId job, int chapter, string rarityId, bool fixedForTutorial = false)
    {
        int tier = MainRarityTier(rarityId);
        var rarity = (Rarity)Mathf.Clamp(tier, 1, AffixPoolTables.QualityCount);
        if (TryPickMainAttr(slotId, job, chapter, rarity, fixedForTutorial, out string picked))
            return picked;
        // 旧池回退（equip_slot_pools.csv 主属性池，与改造前行为一致）
        return PickWeightedLanded(slot != null ? slot.MainPool : null, job, null, fixedForTutorial);
    }

    static string PickMainFromRows(List<AffixPoolTables.MainPoolRow> rows, PlayerJobId job, int chapter, int rarityTier,
        bool gateChapter, bool gateRarity, bool fixedForTutorial)
    {
        int total = 0;
        string bestId = null;
        int bestW = -1;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (!MainRowEligible(r, job, chapter, rarityTier, gateChapter, gateRarity)) continue;
            if (fixedForTutorial)
            {
                // 引导确定性：权重最大（并列取表序第一）
                if (r.Weight > bestW) { bestW = r.Weight; bestId = r.AttrId; }
            }
            else
            {
                total += Mathf.Max(0, r.Weight);
            }
        }
        if (fixedForTutorial) return bestId;
        if (total <= 0) return null;

        int roll = Random.Range(0, total);
        int acc = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (!MainRowEligible(r, job, chapter, rarityTier, gateChapter, gateRarity)) continue;
            acc += Mathf.Max(0, r.Weight);
            if (roll < acc) return r.AttrId;
        }
        return null;
    }

    static bool MainRowEligible(AffixPoolTables.MainPoolRow r, PlayerJobId job, int chapter, int rarityTier,
        bool gateChapter, bool gateRarity)
    {
        if (r.Weight <= 0) return false;
        if (gateChapter && (chapter < r.FromChapter || chapter > r.ToChapter)) return false;
        if (gateRarity && (rarityTier < r.MinRarity || rarityTier > r.MaxRarity)) return false;
        if (!RiftEquipTables.IsCombatLanded(r.AttrId)) return false;
        if (!RiftEquipTables.IsAttrAllowedForJob(r.AttrId, job)) return false;
        return true;
    }

    static void WarnMainPoolOnce(string key, string msg)
    {
        if (!_mainPoolWarned.Add(key)) return;
        Debug.LogError(msg);
    }

    /// <param name="lowestOfTier">2026-11-23 保底稀有用：取该品质区间下限，不掷随机。</param>
    static float RollAttrValue(string attrId, string rarityId, float mul, bool isAffix, bool fixedForTutorial = false, bool lowestOfTier = false)
    {
        if (!RiftEquipTables.TryGetRange(attrId, out var range))
            // 无表兜底区间同样确定性化：中值 20（原 10~30 随机）；保底取下限 10。
            return (fixedForTutorial ? 20f : lowestOfTier ? 10f : 10f + Random.Range(0f, 20f)) * mul;

        float min, max;
        switch (rarityId)
        {
            // 【2026-11-23】绿档独立区间（表第 13/14 列），与白/蓝严格不重叠
            case "UNCOMMON":
                min = range.UncommonMin;
                max = range.UncommonMax;
                break;
            case "RARE":
                min = range.RareMin;
                max = range.RareMax;
                break;
            case "LEGEND":
                min = range.LegendMin;
                max = range.LegendMax;
                break;
            default:
                min = range.CommonMin;
                max = range.CommonMax;
                break;
        }
        if (max < min) max = min;
        // 引导确定性化：区间中值（跨次运行一致）；2026-11-23 保底升档：区间下限。
        float v = fixedForTutorial ? (min + max) * 0.5f : lowestOfTier ? min : min + (max - min) * Random.value;
        v *= mul;
        // 百分比表内已是百分点数字（如 5 = 5%），运行时 CritRate 用 0~1
        if (IsRateAttr(attrId))
            v *= 0.01f;
        return v;
    }

    /// <summary>是否为「百分比/速率」类词条（表里存百分点，运行时 ×0.01 且不乘章节成长）。真源唯一，EquipAffixRoller 复用。</summary>
    public static bool IsRateAttr(string id)
    {
        // 【2026-10-12 主人拍板】MS（移速）必须按百分比折算：装备移速基准是 0.96 世界单位/秒
        // （GameConfig.BASE_MOVE_SPEED），表里 MS 区间 1.5~12.5 若按「点」直加到速度上
        // 就是十几倍速（主人报「移速加12的鞋 走的跟飞一样快」）。×0.01 后 = 1.5%~12.5%，
        // 与天赋移速（AttrSystem:494 同口径）一致。
        // 【2026-10-19 主人拍板】POISON 进名单：游侠弓随机池「中毒:10」此前卷出 5~10 未除 100，
        // 且 isPercent=true 进 AttrSystem 走乘算（基础毒 0 ×(1+7)=0）→ 词条实战零效果、面板虚标 +700%。
        // ÷100 后 0.05~0.10（0.10 = 10%，AttrType.Poison 注释口径），TryMapAttr 同时强制改加算。
        // 【2026-10-19 主人拍板】ELE_DMG 出名单：火/冰结算一直按「点」×0.01（UnitBase.Combat
        // FIRE/ICE_BONUS_PER_POINT，09-26 拍板「词缀值 5 = +5%」），÷100 会让掉落火伤存 0.08 再进
        // 乘算 → 0×1.08=0 完全无效。现在掉落存点值 3~30（CSV 百分比 = 点值）→ TryMapAttr 强制加算
        // → 实战 +3%~30%，与抽奖词缀（3~9 点）、林语法杖模板（8.4 点）三处口径统一。
        return id == "CRIT_RATE" || id == "CRIT_DMG" || id == "ATK_SPD" || id == "DMG_RED"
            || id == "DODGE" || id == "LIFE_STEAL" || id == "POISON" || id == "HEAL"
            || id == "HP_REGEN" || id == "CONTROL_RES" || id == "ANTI_CRIT" || id == "MS";
    }

    /// <summary>
    /// 【2026-12-28 调装备成长】是否走「防具成长压缩」的平属性：HP / DEF / MAGIC_DEF / 力量 / 智力。
    /// 这五类是按章节线性膨胀最厉害、且（防御）受 def/(def+100) 封顶 75% 限制的生存/基础属性；
    /// ATK / MAGIC_ATK（武器锚定敌人均值）与速率类（IsRateAttr 恒 1）不在名单内。
    /// </summary>
    public static bool IsArmorGrowthAttr(string attrId)
        => attrId == "HP" || attrId == "DEF" || attrId == "MAGIC_DEF" || attrId == "STRENGTH" || attrId == "INTELLIGENCE";

    /// <summary>
    /// 装备平属性的章节成长倍率（2026-12-28 调装备成长；主属性、随机词条、洗炼三处共用本出口）：
    /// <para>· 速率类（IsRateAttr）→ 1（百分比不随章节放大，原口径）；</para>
    /// <para>· 防具类平属性（IsArmorGrowthAttr）→ 1 + (chapterGrowth − 1) × EQUIP_ARMOR_GROWTH_FACTOR（combat_tuning，缺省 0.5）；</para>
    /// <para>· 其余（ATK / MAGIC_ATK / 射程等）→ chapterGrowth 原口径。</para>
    /// </summary>
    public static float GrowthOfAttr(string attrId, float chapterGrowth)
    {
        if (IsRateAttr(attrId)) return 1f;
        if (IsArmorGrowthAttr(attrId))
            return 1f + (chapterGrowth - 1f) * GameConfig.EquipArmorGrowthFactor;
        return chapterGrowth;
    }

    // ============================================================================
    // 【2026-11-13 主人拍板】「所有战斗中掉落的装备不能比玩家自带的初级装备属性更低」
    // 根因（三处折扣叠加，只发生在掉落路径 RiftEquipGenerator）：
    //   ① equip_rarity_rules.csv 普通品质 BaseMul = 0.9；② 第一章 chapterGrowth = 0.88；
    //   ③ 方案A 武器锚定取模板攻击值，普通档模板不少只有 6.6（甚至更低）。
    //   → Ch1 普通武器攻击常掉到 3.5~5.8、防具 DEF 掉到 2 点上下。
    //   而初始武器走 GenerateFromTemplate → ApplyTableDrivenWeaponAttack，取 Common 区间
    //   4.5~6、不吃 0.9 / 0.88，所以「抽到很多都比初始还低」。两条生成路径数值口径分叉。
    // 口径（只抬下限，不改概率曲线 / 品质 / 词条条数 / 上限封顶 / 引导确定性）：
    //   实现方式 =「整条随机分布平移」，不是把低值硬钳到下限；这样下限达标且随机区间宽度不变，
    //   不会重演 2026-10-20「两次抽出同一个武器 数值都一样」。
    //   · 攻击 / 魔攻：下限 = 本局开局发的初级主手武器实际攻击值，钳在普通档上限
    //     （CommonMax = 6）以内 —— 玩家换上更强装备后，下限不会跟着水涨船高；
    //     引导局 / 取不到实例时用 CommonMax（确定性，且保证首抽也 ≥ 任意初始武器）。
    //   · 防御 / 魔防：下限 = 初始副手盾实际防御（同样钳在普通档内），没盾就取普通档下限。
    //   · 其它数值属性：下限 = 该属性普通档区间下限（equip_attr_ranges.csv），
    //     把 0.9 × 0.88 压到「初级档」以下的那部分补回来；稀有 / 传奇区间远高于此，不受影响。
    //   · 百分比 / 速率类：RollAttrValue 里已 ×0.01，下限同步 ×0.01；射程等小数类按表内原值。
    // 唯一生效点：本文件 GenerateOne（关卡结算掉落 / 无限裂隙宝箱 / 抽奖池 / 引导宝箱 / 局内商店
    // 全部走它），故所有战斗内产出的装备一次性覆盖，不用逐个调用点补。
    // ============================================================================
    struct StarterBaseline
    {
        public float Attack;
        public float Defense;
    }

    /// <summary>采集「初级装备」基准：每生成一件读一次当前穿戴，不缓存、不跨局、不写存档。</summary>
    static StarterBaseline CaptureStarterBaseline(PlayerJobId job, bool fixedForTutorial)
    {
        bool magic = PlayerJobBaseStats.IsMagicJob(job);
        string atkId = magic ? "MAGIC_ATK" : "ATK";
        // 【2026-11-13 主人拍板「抽到的必须比初始武器好」】攻击基准上界 = 普通档上限 ×1.05
        //（真源 equip_attr_ranges 表 CommonMax，不再写死 6）：初始武器走 Common 区间 4.5~6，
        // 任何初始值 ≤ CommonMax，×1.05 即严格好于初始；换上更强装备也不会水涨船高。
        float atkCap = CommonBound(atkId, false, 6f) * 1.05f;
        float defCap = CommonBound("DEF", false, 6f);
        float defMin = CommonBound("DEF", true, 2.5f);

        // 引导局必须确定性（2026-10-12「每次引导战力一样」）：不读随机生成的初始武器数值。
        var baseline = new StarterBaseline { Attack = atkCap, Defense = defMin };
        if (fixedForTutorial) return baseline;

        // InstanceQuiet：战斗外 / 系统未装配时返回 null，不建空物体、不刷 Error。
        var bag = BattleBagSystem.InstanceQuiet;
        if (bag == null) return baseline;

        var main = bag.GetEquippedInLogicalSlot(EquipSlotType.MainHand);
        float starterAtk = MaxFlatAttr(main, magic ? AttrType.MagicAttack : AttrType.Attack);
        if (starterAtk > 0f)
            baseline.Attack = Mathf.Min(starterAtk, atkCap);

        var off = bag.GetEquippedInSlot(EquipSlotType.OffHand);
        float starterDef = MaxFlatAttr(off, AttrType.Defense);
        if (starterDef > 0f)
            baseline.Defense = Mathf.Clamp(starterDef, defMin, defCap);
        return baseline;
    }

    /// <summary>
    /// 【2026-11-13 主人拍板「按章节的平均值加系数」】本章普通怪（排除 Boss）baseAttack 平均值。
    /// 真源 monster_stats 表；失败 LogError 不静默兜底（返回 0 → 调用方退回模板锚定口径，错误可见）。
    /// </summary>
    static float EnemyAvgBaseAtk(int chapter)
    {
        if (!MonsterStatsTable.TryGetChapterAverage(chapter, out _, out float avgAtk) || avgAtk <= 0f)
        {
            Debug.LogError($"[RiftEquipGenerator] 第 {chapter} 章取不到普通怪平均攻击（monster_stats 缺数据？），本次攻击退回模板锚定口径");
            return 0f;
        }
        return avgAtk;
    }

    public static float CommonBound(string attrId, bool min, float fallback)
    {
        return RiftEquipTables.TryGetRange(attrId, out var r) ? (min ? r.CommonMin : r.CommonMax) : fallback;
    }

    static float MaxFlatAttr(EquipInstance eq, AttrType type)
    {
        if (eq == null || eq.attrBonus == null) return 0f;
        float best = 0f;
        for (int i = 0; i < eq.attrBonus.Count; i++)
        {
            var b = eq.attrBonus[i];
            if (b == null || b.isPercent || b.attrType != type) continue;
            if (b.value > best) best = b.value;
        }
        return best;
    }

    /// <summary>该属性 id 的「不低于初级装备」下限（StarterFloor 的同源可复用版，供 EquipAffixRoller 洗炼侧使用）；返回 0 = 不钳。</summary>
    public static float StarterFloorFor(string attrId, float attack, float defense)
    {
        if (string.IsNullOrEmpty(attrId)) return 0f;
        if (!RiftEquipTables.TryGetRange(attrId, out var r)) return 0f;
        float scale = IsRateAttr(attrId) ? 0.01f : 1f;   // 速率类在 RollAttrValue 里已折算成小数
        float floor = r.CommonMin * scale;
        switch (attrId)
        {
            case "ATK":
            case "MAGIC_ATK": floor = Mathf.Max(floor, attack); break;
            case "DEF":
            case "MAGIC_DEF": floor = Mathf.Max(floor, defense); break;
        }
        return floor;
    }

    /// <summary>该属性 id 的「不低于初级装备」下限；返回 0 = 不钳（无表 / 未落地词条）。</summary>
    static float StarterFloor(string attrId, StarterBaseline baseline)
        => StarterFloorFor(attrId, baseline.Attack, baseline.Defense);

    /// <summary>本次 roll 的理论最小值（与 RollAttrValue 同口径：品质档 + 品质修正 + 速率折算 + 章节成长）。</summary>
    static float RolledMin(string attrId, string rarityId, float mul, float growth)
    {
        if (!RiftEquipTables.TryGetRange(attrId, out var r)) return 0f;
        float lo = rarityId == "UNCOMMON" ? r.UncommonMin
                 : rarityId == "RARE" ? r.RareMin
                 : rarityId == "LEGEND" ? r.LegendMin
                 : r.CommonMin;
        return lo * mul * growth * (IsRateAttr(attrId) ? 0.01f : 1f);
    }

    /// <summary>
    /// 把低于下限的整条随机分布平移上来，而不是把每个低值硬钳到下限。
    /// 因为 value 恒 ≥ rolledMin，平移后恒 ≥ floor；rolledMin 本就达标时原样返回
    ///（稀有 / 传奇、后期章节、模板高攻武器一律不受影响）。
    /// </summary>
    public static float LiftToStarterFloor(float value, float rolledMin, float floor)
    {
        if (floor <= 0f || rolledMin >= floor) return value;
        return value + (floor - rolledMin);
    }

    /// <summary>
    /// 掉落装备属性整体加成：非百分比、非射程词条数值 +bonus。
    /// 速率/百分比类（暴击、攻速、吸血、射程…）不参与，避免 +10 变成 +1000%。
    /// </summary>
    public static float ApplyDropBonus(string attrId, float value, float bonus)
    {
        if (bonus == 0f) return value;
        if (string.IsNullOrEmpty(attrId)) return value;
        if (IsRateAttr(attrId)) return value;
        if (attrId == "RANGE") return value; // 【2026-10-20】射程已是身位小数（0.15~0.8），掉落加成（+10 级别）不能往上叠
        return value + bonus;
    }

    /// <summary>
    /// 2026-09-26 主人拍板：毒伤只给游侠，职业白名单走表，不写死。
    /// 用带职业参数的 TryResolveCombatAttr：不在本职业白名单内的词缀（如毒）映射直接失败，不进 EquipInstance。
    /// </summary>
    public static bool TryMapAttr(string attrId, float value, PlayerJobId job, out AttrBonusData bonus)
    {
        bonus = null;
        if (!RiftEquipTables.TryResolveCombatAttr(attrId, job, out AttrType type, out bool isPercent))
            return false;
        // 【2026-10-20 主人拍板】RANGE 改「身位」口径：equip_attr_ranges.csv 的区间
        // 现在直接存世界单位（普通 0.15~0.3 / 传奇 0.5~0.8），不再 ÷100 像素换算
        //（旧写法把表值当像素 ÷100，5 点 → 0.05 世界单位，穿上无感、面板显示「射程+0」）。
        // 【2026-10-19 主人拍板】Poison / FireDamage 与暴击系同口径强制改加算：
        // 两者基础值都是 0（加成量属性），isPercent=true 会走 AttrSystem 乘算 0×(1+v)=0 —— 词条直接失效
        //（WeaponAffixSystem.cs 10-10 注释里 PhyPower / MagicPower 踩过同一个坑）。
        // Poison 存小数（0.10 = 10%）、FireDamage 存点值（5 = +5%），加算后各自与结算口径一致。
        if (type == AttrType.CritRate || type == AttrType.CritDamage || type == AttrType.Dodge || type == AttrType.LifeSteal
            || type == AttrType.Poison || type == AttrType.FireDamage)
            isPercent = false;
        if (type == AttrType.AttackSpeed)
            isPercent = true;
        bonus = new AttrBonusData { attrType = type, value = value, isPercent = isPercent };
        return true;
    }

    static EquipSlotType MapSlotType(string slotId, PlayerJobId job)
    {
        switch (slotId)
        {
            case "HEAD": return EquipSlotType.Head;
            case "CHEST": return EquipSlotType.Chest;
            case "HAND": return EquipSlotType.Hands;
            case "FOOT": return EquipSlotType.Feet;
            case "WEAPON_SWORD":
                return EquipSlotType.MainHand;
            // 【2026-10-11 主人拍板】副手武器独立成槽：抽到 / 掉到就是一件副手武器，不再挤进主手。
            case "WEAPON_OFFHAND":
                return EquipSlotType.OffHand;
            default:
                return EquipSlotType.MainHand;
        }
    }

    static Rarity MapToEngineRarity(string id)
    {
        switch (id)
        {
            case "UNCOMMON": return Rarity.Uncommon;   // 2026-11-23：缺这行绿会显示成白
            case "RARE": return Rarity.Rare;
            case "LEGEND": return Rarity.Legendary;
            default: return Rarity.Common;
        }
    }

    /// <summary>
    /// 2026-10-11 主人拍板「以后都统一这种命名规则，不管是什么」：
    /// 裂隙装备不再用自己那套前缀词库（equip_rarity_rules.csv 的「传说的|远古的|神圣的|毁灭的」），
    /// 一律改走全项目唯一出口 <see cref="WeaponAffixSystem.RarityPrefix"/>，
    /// 与掉落 / 初始装 / 剧情武器同一个写法（普通无前缀、稀有「稀有·」、传奇「传奇·」）。
    /// 旧词库列在 csv 里留着不动（数据列，不影响运行），但代码不再读它。
    /// </summary>
    static string BuildName(RiftEquipTables.RarityRule rarity, RiftEquipTables.SlotPool slot, EquipTemplate visual)
    {
        string body = slot != null ? slot.SlotName : "装备";
        if (visual != null && !string.IsNullOrEmpty(visual.equipName))
            body = visual.equipName;
        return WeaponAffixSystem.RarityPrefix(MapToEngineRarity(rarity != null ? rarity.Id : null)) + body;
    }

    /// <summary>
    /// 这件模板算不算「传奇档」—— 决定它能不能被传奇/非传奇品质抽到。
    ///
    /// <para>判据顺序：<c>isLegendary</c> 字段 → <c>globalBonus</c> 有真实数值 → <c>skillPassives</c> 非空。
    /// ⚠ 现网 16 件传奇武器模板的 <c>isLegendary</c> 实测仍是 0（历史遗留死字段，只报告未动），
    /// 所以真正起作用的是后两条 —— 也正是「白送吸血被动」的那两条。
    /// 将来若把 <c>isLegendary</c> 补成 1，这里自然以它为准，无需改调用方。</para>
    /// <para>【2026-10-18 主人拍板】globalBonus 判定必须带 value != 0：
    /// Unity 会把 YAML 里的占位零值（attrType:0 value:0，见见习短剑等普通模板）反序列化成非空对象，
    /// 旧写法 t.globalBonus != null 因此把**全部 61 个模板**都判成传奇档 → 同档池永远为空 →
    /// 「稀有/普通不套传奇模板」的 10-12 拍板完全失效，第一章就抽到「稀有·王庭礼剑」白送攻击+64 和吸血7%。
    /// 吸血被动是极稀有词条，只允许传奇品质掉落。</para>
    /// </summary>
    static bool IsLegendaryTemplate(EquipTemplate t)
    {
        if (t == null) return false;
        if (t.isLegendary) return true;
        if (t.globalBonus != null && t.globalBonus.value != 0) return true;
        return t.skillPassives != null && t.skillPassives.Count > 0;
    }

    /// <summary>
    /// 模板自带的攻击类数值（baseAttr 里 Attack / MagicAttack 的非百分比项）。
    /// 【2026-10-18 方案A】武器主属性数值锚 —— 旧路径模板数值完全不参与实例，55 攻外观出 4 点面板。
    /// preferMagic：魔法职业武器优先取 MagicAttack，物理取 Attack；模板没配该类时回退另一种攻击值，
    /// 都没有（旧模板/盾/防具）返回 false → 调用方走旧区间 roll 兜底。
    /// </summary>
    static bool TryGetTemplateAttack(EquipTemplate t, bool preferMagic, out float atk)
    {
        atk = 0f;
        if (t == null || t.baseAttr == null) return false;
        var primary = preferMagic ? AttrType.MagicAttack : AttrType.Attack;
        var fallback = preferMagic ? AttrType.Attack : AttrType.MagicAttack;
        float fb = -1f;
        for (int i = 0; i < t.baseAttr.Count; i++)
        {
            var b = t.baseAttr[i];
            if (b == null || b.isPercent) continue;
            if (b.attrType == primary)
            {
                if (b.value > 0f) { atk = b.value; return true; }
                return false;
            }
            if (b.attrType == fallback && b.value > 0f && fb < 0f) fb = b.value;
        }
        if (fb > 0f) { atk = fb; return true; }
        return false;
    }

    /// <summary>武器模板品质分档阈值（方案A）：普通档只出 ATK≤此值的模板。</summary>
    const float TemplateTierNormalMax = 15f;
    /// <summary>武器模板品质分档阈值（方案A）：稀有档只出 ATK≤此值的模板，更高档留给传奇。</summary>
    const float TemplateTierRareMax = 25f;

    static EquipTemplate PickVisualTemplate(EquipSlotType slot, PlayerJobId job, bool fixedForTutorial = false, bool wantLegendary = false, string rarityId = null)
    {
        var templates = Resources.LoadAll<EquipTemplate>(ContentPaths.Config.Equips);
        if (templates == null || templates.Length == 0) return null;

        // 【2026-10-12 主人拍板】外观模板必须与稀有度**同档**：稀有 / 普通品质不得套传奇武器模板。
        // 起因：主人抽到「稀有·誓约法杖」却带【被动】吸血 —— 根因就是这里不按稀有度筛模板，
        // 稀有品质抽中了传奇武器模板，把它的 skillPassives / globalBonus 一起白送了
        // （主人原话「怎么前期就能抽中这么好的　两个属性还有被动技能」）。
        // tierMismatch = 档位不符的模板，**只在同档池为空时**兜底 —— 否则某些职业
        // （典型是"武器模板全是传奇"）会挑不到任何外观 → 武器直接不掉、抽奖出不了卡。
        var pool = new List<EquipTemplate>();
        var tierMismatch = new List<EquipTemplate>();
        for (int i = 0; i < templates.Length; i++)
        {
            var t = templates[i];
            // 【2026-10-11 主人拍板】副手武器模板（equip_offhand_*）全是锚点装备（isAnchor=1），
            // 旧口径一律跳过锚点 → 副手池永远是空的 → 「抽奖能抽到副手」根本落不了地。
            // 只给副手槽放行锚点；主手 / 防具的锚点过滤一字未改。
            if (t == null) continue;
            if (t.isAnchor && slot != EquipSlotType.OffHand) continue;
            var bucket = IsLegendaryTemplate(t) == wantLegendary ? pool : tierMismatch;
            if (slot == EquipSlotType.MainHand)
            {
                if (t.weaponType == WeaponType.None) continue;
                if (!PlayerJobDefs.TemplateMatchesJob(t, job)) continue;
                // 【2026-10-18 方案A 主人拍板】武器模板按 ATK 分档与品质对齐：
                // 普通 ≤15（sword_1/06/12/01/02/axe/bow 等低档）、稀有 15~25（03/04/05/07/08/sword_3~5 等）、
                // 传奇不限（30~55 高档 + 带被动模板）。档不符进 tierMismatch（同档空时兜底，宁越档不可没外观）。
                // 起因：旧逻辑普通品质能抽到 42~55 攻的高档外观模板，面板却是 4~5 点 roll —— 「抽的还不如初始的」。
                // 盾/防具不走此分支；引导确定性化不分档（固定模板序列不能变）。
                if (!fixedForTutorial && !string.IsNullOrEmpty(rarityId)
                    && TryGetTemplateAttack(t, PlayerJobBaseStats.IsMagicJob(job), out float tAtk))
                {
                    // 【2026-11-23】绿档与普通同档（低攻外观），只有稀有起才要求 15~25 档。
                    bool tierMismatchByAtk =
                        ((rarityId == "NORMAL" || rarityId == "UNCOMMON") && tAtk > TemplateTierNormalMax)
                        || (rarityId == "RARE" && (tAtk > TemplateTierRareMax || tAtk <= TemplateTierNormalMax));
                    if (tierMismatchByAtk)
                    {
                        // t 可能已因 IsLegendaryTemplate 分进 tierMismatch —— 防重复 Add（重复会让选中概率翻倍）
                        if (!tierMismatch.Contains(t)) tierMismatch.Add(t);
                        pool.Remove(t);
                        continue;
                    }
                }
                bucket.Add(t);
            }
            else if (slot == EquipSlotType.OffHand)
            {
                // 【2026-10-18 主人拍板】副手槽只给盾牌：offhand 剑/匕/斧这类「副手武器」不再进抽奖池，
                // 选剑盾只能获得剑与盾，副手替换弹窗只会盾对盾。盾是否匹配职业走 TemplateMatchesJob（盾仅剑盾）。
                // 2026-10-11「放行锚点让副手武器能抽到」随狂战下架作废；以后双持职业回归再在此放开。
                // 【2026-10-19 主人报「抽到旅人外套却跟盾牌替换」根因修复】只挡武器挡不住防具：
                //   防具模板（外套/帽子/手套…）weaponType 也是 None，而 TemplateMatchesJob 对防具
                //   一律「通用可掉」放行 → 全套防具漏进副手池，抽到的槽位是副手、名字图标却是外套。
                //   副手只认真盾牌模板（判定与职业过滤同源 PlayerJobDefs.IsShieldTemplate，不另抄一份）。
                if (t.weaponType != WeaponType.None) continue;           // 副手武器（非盾）一律排除
                if (!PlayerJobDefs.IsShieldTemplate(t)) continue;        // 防具一律排除，只留盾
                if (!PlayerJobDefs.TemplateMatchesJob(t, job)) continue; // 盾仅剑盾（原有判定不变）
                // 【2026-11-12 主人拍板「每个稀有度的盾都补几个」】盾按模板 baseRarity 与掉落品质对齐。
                // 起因：盾没有攻击值，套不了 652 行那套 ATK 分档（TryGetTemplateAttack 对盾恒 false）→
                //   旧行为下普通 / 稀有 / 传奇三档共用同一批盾外观；且盾模板 baseRarity 只配到 Epic(4)、
                //   传奇档 0 件 → 传奇品质掉盾时静默走 693 行兜底，拿一件普通盾当传奇外观。
                // 现口径（模板 baseRarity 是真源，Rarity 枚举：Common=1 / Uncommon=2 / Rare=3 / Epic=4 / Legendary=5）：
                //   普通 → 只出 Common；稀有 → 只出 Uncommon~Epic；传奇 → 上方 642 行已按 isLegendary 分进传奇桶。
                // 越档模板进 tierMismatch，复用 693 行兜底（本档真的一件都没有时仍能出外观，但绝不跨到传奇模板）。
                // 引导确定性化不分档（fixedForTutorial），固定序列不能变。
                if (!fixedForTutorial && !wantLegendary && !string.IsNullOrEmpty(rarityId))
                {
                    int tplRar = (int)t.baseRarity;
                    bool tierMismatchByRarity =
                        (rarityId == "NORMAL" || rarityId == "UNCOMMON") ? (tplRar != (int)Rarity.Common)
                        : rarityId == "RARE" ? (tplRar < (int)Rarity.Uncommon || tplRar > (int)Rarity.Epic)
                        : false;
                    if (tierMismatchByRarity)
                    {
                        // t 此时必在 pool（非传奇模板 + 非传奇品质），防重复 Add 与 MainHand 分支同款
                        if (!tierMismatch.Contains(t)) tierMismatch.Add(t);
                        pool.Remove(t);
                        continue;
                    }
                }
                bucket.Add(t);
            }
            else
            {
                if (t.slotType != slot) continue;
                // 【2026-10-20 主人拍板「其他部位也不要混」】头/胸/手/脚池双保险：
                // 武器（wt≠None）与盾（OffHand）即使将来模板 slotType 配错也绝不混进防具池。
                // 当前 120+ 模板扫描零交叉（武器全 slot=5、盾全 slot=6、防具 0~3），此行只防新增配错。
                if (t.weaponType != WeaponType.None) continue;
                if (t.slotType == EquipSlotType.OffHand) continue;
                bucket.Add(t);
            }
        }
        if (pool.Count == 0 && tierMismatch.Count > 0)
        {
            // 【2026-11-12 主人拍板】非传奇品质绝不套传奇模板：
            // 兜底池先把传奇档模板（IsLegendaryTemplate）整批剔掉，再退到不限档。
            // 根因：弓（1-2 面板攻击+54）/ 枪 没有稀有档模板 → 同档池恒空 → 旧的
            // 「pool = tierMismatch」把 42 攻的风暴长弓当稀有发出去
            //（54 = 模板42 × roll1.1 × 章0.88 × 关1.03 × 抽奖1.3）。
            // 现在宁可退到低档外观，也不给非传奇品质塞传奇模板；真的一件都没有就报错不掉，
            // 不静默造外观（不兜底，出错要看得见）。
            pool = new List<EquipTemplate>();
            bool magicJobForBand = PlayerJobBaseStats.IsMagicJob(job);
            // 品质档攻击上限：普通 15 / 稀有 25 / 传奇不限（与上方 652 行的分档阈值同源）。
            float bandMax = wantLegendary
                ? float.MaxValue
                : (rarityId == "RARE" ? TemplateTierRareMax : TemplateTierNormalMax);
            for (int i = 0; i < tierMismatch.Count; i++)
            {
                var t = tierMismatch[i];
                if (t == null) continue;
                if (!wantLegendary && IsLegendaryTemplate(t)) continue;
                // 双保险：即便将来出现「高攻但没写 globalBonus/被动」的模板，也不许越过本档上限。
                if (!wantLegendary && TryGetTemplateAttack(t, magicJobForBand, out float tAtk) && tAtk > bandMax)
                    continue;
                pool.Add(t);
            }
            if (pool.Count == 0)
            {
                Debug.LogError($"[RiftEquipGenerator] 槽位 {slot} / 职业 {job} 无可用{(wantLegendary ? "传奇" : "非传奇")}武器模板，本次不掉落 —— 请补 equip 模板");
                return null;
            }
        }
        // 2026-09-26 主人拍板：武器按职业伤害类型分池——魔法职业(法师/牧师)只掉魔法武器，物理职业只掉物理武器。
        // 判定走表（player_job_base_stats.伤害类型），不写死职业。
        // 【2026-10-20 主人拍板「物理不掉法术、法术不掉物理」】优先改**强制**：伤害类型不符的武器
        // 绝不进池（旧「优先池空回退职业池」分支删除 —— 9-26 注释预留的开关正式启用）。
        // 池空时宁可这件不掉（走下方 return null 兜底），实测当前各职业同型池均非空：
        // 魔法 Staff 8 件（magic_weapon×7 + 符文法杖 + 暮火之杖），物理 Sword/Bow/Greatsword 足量。
        // ⚠ 青锋法杖(equip_new_weapon_03) 名为杖但 weaponAttackType=Physical，强制化后法系再也抽不到它。
        if (slot == EquipSlotType.MainHand || slot == EquipSlotType.OffHand)
        {
            bool wantMagic = PlayerJobBaseStats.IsMagicJob(job);
            var forced = new List<EquipTemplate>();
            for (int i = 0; i < pool.Count; i++)
            {
                var t = pool[i];
                if (t == null) continue;
                bool isMagicWeapon = t.weaponAttackType == WeaponAttackType.Magic;
                if (isMagicWeapon == wantMagic) forced.Add(t);
            }
            pool = forced;
        }

        if (pool.Count == 0)
        {
            // 2026-09-26：武器池按职业过滤后为空 → 宁可这件不掉，也绝不退回「不过滤」的随机武器
            // （旧兜底正是重武者/法师开到别职业武器的原因）。防具部位无职业限制，保持原兜底。
            if (slot == EquipSlotType.MainHand || slot == EquipSlotType.OffHand) return null;
            for (int i = 0; i < templates.Length; i++)
            {
                var t = templates[i];
                if (t == null || t.isAnchor) continue;
                if (t.slotType == slot)
                    pool.Add(t);
            }
        }
        if (pool.Count == 0) return null;
        // 引导确定性化：按 templateId 字典序取第一（Resources.LoadAll 顺序不稳，排序后才跨次运行一致）。
        if (fixedForTutorial)
        {
            pool.Sort((a, b) => string.CompareOrdinal(a.templateId, b.templateId));
            var fixedPick = pool[0];
            fixedPick.ResolveIcon();
            return fixedPick;
        }
        var pick = pool[Random.Range(0, pool.Count)];
        pick.ResolveIcon();
        return pick;
    }

    /// <summary>按品质 ID 找稀有度规则（引导确定性化用，找不到回落 NORMAL 兜底规则）。</summary>
    static RiftEquipTables.RarityRule FindRarityRule(string id)
    {
        var rules = RiftEquipTables.Rarities;
        if (rules != null)
        {
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i] != null && rules[i].Id == id) return rules[i];
            }
        }
        return FallbackRarity();
    }
}
