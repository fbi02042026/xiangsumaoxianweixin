using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 裂缝局内程序化装备生成：部位 → 主属性 → 范围随机 → 品质修正 → 副属性。
/// </summary>
public static partial class RiftEquipGenerator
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

    /// <summary>武器类别基础概率（历史口径 45% → 12-31 降 30% → 2027-01-01 再降 10%：武器是提升实力最明显的装备，应是最受限掉落的部位，单防具槽 22.5% 而武器仅 10%，玩家才会更需求它）。</summary>
    const float BaseWeaponChance = 0.10f;
    /// <summary>上一次抽到主手后，本次「出武器」的降权概率（2026-11-25 主人拍板；2027-01-01 随基础概率同步降到 5%）。</summary>
    const float RepeatWeaponChance = 0.05f;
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
        // forceWeapon 由引导宝箱传入：宝箱只掉武器，避免误给防具；否则走 WeaponChance()（基础 10%，上次主手后降为 5%）。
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


}
