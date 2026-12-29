using System.Collections.Generic;
using System.Text;
using UnityEngine;

// 抽卡池 partial —— 装备卡生成/描述与对比文案（纯位移拆出，无逻辑改动）
public static partial class DraftPool
{
    static List<DraftCard> BuildEquipCards(bool consolation)
    {
        var cards = new List<DraftCard>(CardCount);
        if (!HasEquipContent()) return cards;

        FillFromWeighted(BuildWeightedPool(DraftCategory.Equip, consolation), cards);
        FillFallback(cards, DraftCategory.Equip);
        return cards;
    }

    /// <summary>
    /// 【2026-10-07 主人拍板】抽奖给的**武器**，攻击再高一档。
    /// 主人原话「抽奖给的武器的攻击要稍微高点，这才能体现出抽奖的重要性」——
    /// 开局那把初始武器打两波，抽出来的武器必须让人一眼看出「更强」，抽奖这件事才有分量。
    /// 【2026-11-11 主人拍板「攻击高点 属性好点 有可能多一个属性」——抽奖要全面超冠军武器】：
    /// ① 主攻倍率 ×1.18 → ×1.3（冠军武器已对齐战斗内掉落传奇，无主攻加成）；② 传奇/紫主手武器
    /// 50% 概率多 roll 1 条词缀（<see cref="WeaponAffixSystem.AppendOneAffix"/>，标准词缀口径）。
    /// 🔴 只作用在<b>抽奖池里的主手武器</b>：防具、副手盾牌不动；倍率只有这一个出口，
    /// 不进 <c>EquipInstance</c>（那是所有掉落共用的生成逻辑，抽奖的加成不该污染它）。
    /// </summary>
    const float DraftWeaponAttackMul = 1.3f;

    /// <summary>抽奖传奇/紫主手武器「多一个属性」的触发概率（2026-11-11 主人拍板，可调）。</summary>
    const float DraftExtraAffixChance = 0.5f;

    static void BoostDraftWeapon(EquipInstance eq)
    {
        // 只认主手武器槽：盾牌（副手）与防具都不算「武器」
        if (eq == null || eq.slotType != EquipSlotType.MainHand) return;
        var list = eq.attrBonus;
        if (list == null) return;
        AttrType atkAttr = PlayerJobBaseStats.CurrentAttackAttr();
        for (int i = 0; i < list.Count; i++)
        {
            var b = list[i];
            if (b == null || b.attrType != atkAttr || b.isPercent) continue;
            b.value *= DraftWeaponAttackMul;
            break;   // 只乘第一条攻击词条（原口径）；改 break 以便继续走多词条分支
        }
        // ② 传奇/紫主手武器 50% 概率多 1 条词缀（「有可能多一个属性」）
        if ((eq.rarity == Rarity.Legendary || eq.rarity == Rarity.Epic)
            && Random.value < DraftExtraAffixChance)
            WeaponAffixSystem.AppendOneAffix(eq);
    }

    // ============================================================
    // 【2026-10-20 主人拍板「抽奖两次抽出同一个武器 数值都一样」】本局已抽中装备指纹。
    // 抽奖给出的装备在生效时记一笔（NoteDrawnEquip，唯一生效出口 = RunDraftDirector.CoApplyEquipCard），
    // 后续抽奖生成候选时避开同模板重掷洗开 —— 根因是武器模板按职业+品质档+伤害类型过滤后
    // 低章节普通档池子只有一两把，且普通品质 0 词条、主属性取整后撞车，两次抽出完全一样的武器。
    // 每局开始清零（ResetDrawnEquipTemplates，唯一调用点 = RunDraftDirector.OnRunStart 新局分支）；
    // 续关不清 —— 续关还是同一局，避开延续。
    // ============================================================

    static readonly HashSet<string> _drawnEquipTemplateIds = new HashSet<string>();

    /// <summary>每局开始清零（续关不清，同一局延续避开）。</summary>
    public static void ResetDrawnEquipTemplates() => _drawnEquipTemplateIds.Clear();

    /// <summary>装备奖励生效时记一笔（唯一调用点 = RunDraftDirector.CoApplyEquipCard）。</summary>
    public static void NoteDrawnEquip(EquipInstance eq)
    {
        if (eq == null || string.IsNullOrEmpty(eq.templateId)) return;
        _drawnEquipTemplateIds.Add(eq.templateId);
    }

    /// <summary>装备类的加权候选。生成逻辑只此一处（BuildWeightedPool 与概率公示都走它）。
    /// <param name="forceAtLeastRare">【2026-10-24 主人拍板】保底稀有透传：true 时生成的装备 roll 出普通（白）强制升档稀有（引导局不受影响，互斥判定在 RiftEquipGenerator.GenerateOne 内）。</param>
    /// </summary>
    static List<WeightedCard> CollectEquipCards(bool forceAtLeastRare = false)
    {
        var pool = new List<WeightedCard>();
        int blacksmith = TownSystem.Instance != null
            ? TownSystem.Instance.GetBuildingLevel(BuildingType.Blacksmith)
            : 1;
        StageType st = ResolveDraftStageType();

        // 2026-10-05：装备也走**加权**了（跟技能 / 佣兵同一把尺子），
        // 之前是「生成几件就直接全塞进去」，橙色跟白色一样常见 —— 主人要的
        // 「好的佣兵技能装备什么的都是低概率的」在装备这边根本没生效。
        // 2026-10-12 主人拍板：删掉「引导首抽必出蓝色及以上」的保底 reroll（原 2026-10-07 钩子2）。
        // 引导武器太强会直接秒怪，违反「前期普通装备概率大、慢慢加稀有 / 传奇」的初衷。
        // 现首抽与所有抽奖共用 hidden_level_rules.csv 概率曲线（隐藏等级 1 = 100% 普通）。

        // 2026-10-12 主人拍板「每次引导战力一样」：引导局装备卡走确定性生成
        // （恒普通 / 必主手武器 / 部位·主属性·模板钉死 / 属性取区间中值），正式关不受影响。
        // 【2026-12-13 主人拍板方案 A·主人报「抽的装备都是一样的」】只钉死引导局**第一件**：
        // 本局已抽中过装备（_drawnEquipTemplateIds 非空）→ 后两拍放开随机，
        // 否则三拍全是同一把主手武器（12-13 抽奖只剩装备一类后尤其刺眼）。
        // ⚠ 判据真值：NoteDrawnEquip 在 RunDraftDirector.CoApplyEquipCard 开头就记（早于替换弹窗），
        //   所以「第一件」= 本局第一次装备抽，与玩家最后换没换无关。
        bool tutorialFixed = BattleManager.Instance != null && BattleManager.Instance.IsTutorialRun
                             && _drawnEquipTemplateIds.Count == 0;

        // 【2026-10-20 主人拍板】本批三张互不重名；同时避开本局已抽中的装备模板
        //（连续两次抽奖不再出「同一个武器数值都一样」，见 NoteDrawnEquip / ResetDrawnEquipTemplates）。
        var batchSeen = new HashSet<string>(_drawnEquipTemplateIds);
        // 【2026-11-22 主人报「抽到的和现在穿的一样、战力还-1」】当前穿戴装备的模板也进去重集合：
        // 初始武器不是抽奖发出的、从没进过 NoteDrawnEquip，导致首抽就可能抽到同模板同数值的武器。
        var wornNow = BattleBagSystem.InstanceQuiet != null
            ? BattleBagSystem.InstanceQuiet.GetEquippedItems() : null;
        if (wornNow != null)
            foreach (var w in wornNow)
                if (w != null && !string.IsNullOrEmpty(w.templateId)) batchSeen.Add(w.templateId);

        for (int i = 0; i < CardCount; i++)
        {
            EquipInstance eq = null;
            // 2026-10-12：传奇章节门槛 + 数值章节成长需要章节号；局内构筑时 ChapterManager 仍是当前章。
            int chapter = ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;
            try
            {
                // 撞同模板就重掷洗开；池子只剩同一把时最后一次强收 —— 宁可重复也不减卡、不卡流程。
                // 【2026-11-22 方案 b】初始/当前穿的那件已是玩家手上的基准，抽到的必须严格更好：
                // 除「模板没撞车」外，再加一条「换装净差 > 0」判据（与卡面战力/弹窗同一真值
                // EquipSwapPowerDelta），保证抽到的装备战力严格为正，不再出现「同名同数值、战力 -1」。
                // 引导局 tutorialFixed（现在只覆盖第一件）是确定性生成，原值即 > 初始，豁免这条判据；
                // 【2026-12-13 方案 A】第二/三件已放开随机 → 必须走「换装净差 > 0」，否则可能抽到比身上还差的。
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    var one = ConfigManager.Instance.GetRandomEquipInstances(
                        1, blacksmith, 0, st, GameConfig.RIFT_DROP_ATTR_BONUS, false, chapter, tutorialFixed, forceAtLeastRare,
                        BattleManager.InstanceQuiet != null ? BattleManager.InstanceQuiet.BattleDifficulty : 0);
                    if (one == null || one.Count == 0 || one[0] == null) { eq = null; break; }
                    var candidate = one[0];
                    // 加成要在算战力前打上（原来在循环外 Boost），否则判据看到的是未 ×1.3 的数值。
                    BoostDraftWeapon(candidate);
                    bool fresh = batchSeen.Add(candidate.templateId);
                    bool strictlyBetter = tutorialFixed || PowerCalc.EquipSwapPowerDelta(candidate) > 0;
                    if ((fresh && strictlyBetter) || attempt >= 4) { eq = candidate; break; }
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[DraftPool] 装备卡生成失败: " + e.Message);
            }
            if (eq == null) break;
            // 2026-11-22：BoostDraftWeapon 已移入上方重掷循环（必须在算 EquipSwapPowerDelta 前加成），
            // 此处不再重复调用，否则主手攻击 ×1.3 会被打两次。

            var rar = MapRarity(eq.rarity);
            pool.Add(new WeightedCard
            {
                Card = new DraftCard
                {
                    Kind = DraftCardKind.Equip,
                    Id = "equip_" + eq.templateId + "_" + i,
                    Title = string.IsNullOrEmpty(eq.equipName) ? eq.templateId : eq.equipName,
                    Desc = FormatEquipDesc(eq),
                    Rarity = rar,
                    Tag = SynergyTag.None,
                    Star = eq.star < 1 ? 1 : eq.star,
                    // 【2026-10-20 方案 B】卡面战力 = 换装真值（副本 AttrSystem 按 Hero.RecalcAttr 全链路模拟，
                    // 顶掉同槽旧件的净差）；城镇等非战斗环境内部自动回退卡面预估 EquipPowerDelta。
                    PowerDelta = PowerCalc.EquipSwapPowerDelta(eq),
                    Equip = eq
                },
                // 好装备低概率：橙 1 / 紫 3 / 蓝 6 / 白 10，与技能、佣兵同一套权重
                Weight = SkillRarityUtil.Weight(rar),
                Key = "equip_" + eq.templateId + "_" + i
            });
        }
        return pool;
    }

    /// <summary>抽卡用关卡类型：只保留精英/Boss 的品质倾斜，其余按普通关，避免休息/商人关出怪池。</summary>
    static StageType ResolveDraftStageType()
    {
        var bm = BattleManager.Instance;
        if (bm == null || bm.currentStage == null) return StageType.Normal;
        var t = bm.currentStage.type;
        if (t == StageType.Boss || t == StageType.Elite) return t;
        return StageType.Normal;
    }

    /// <summary>装备的一句话描述（部位 + 最多三条属性 + 强化等级）。替换确认弹窗复用，不另写一份。</summary>
    public static string FormatEquipDesc(EquipInstance eq)
    {
        return string.Join("　", FormatEquipDescLines(eq).ToArray());
    }

    /// <summary>
    /// 装备描述的<b>逐条</b>文本：部位 / 每条属性 / 每条传奇被动 / 强化等级，各占一个元素。
    ///
    /// 【2026-10-12 主人拍板】「装备的属性按一个属性一行，竖着往下排，不要混在一起看的不舒服」
    /// → <see cref="EquipReplaceConfirmUI"/> 用 <c>"\n"</c> 拼接、一条一行竖排；
    /// 抽卡卡面等「一句话」场景仍用全角空格拼接（<see cref="FormatEquipDesc"/>）。
    /// <b>条目内容只有这一处真源，两处只差分隔符，不许各写各的。</b>
    /// </summary>
    /// <summary>
    /// 装备描述的<b>逐条</b>文本：部位 / 每条属性 / 每条传奇被动 / 强化等级，各占一个元素。
    /// <paramref name="oldForCompare"/> 非空时（替换确认弹窗「新装备」栏）：同属性前加 ▲/▼ 对比箭头。
    /// 其它调用方（抽卡卡面、装备掉落弹窗）保持原样——不传即不加箭头。
    /// </summary>
    public static List<string> FormatEquipDescLines(EquipInstance eq, EquipInstance oldForCompare = null)
    {
        var lines = new List<string>();
        lines.Add(EquipUiText.Slot(eq.slotType));
        int shown = 0;

        // 旧件属性表（attrType → 数值），仅用于新装备同属性对比箭头
        var oldByType = new System.Collections.Generic.Dictionary<AttrType, AttrBonusData>();
        if (oldForCompare != null)
        {
            if (oldForCompare.attrBonus != null)
                foreach (var o in oldForCompare.attrBonus)
                    if (o != null && !oldByType.ContainsKey(o.attrType)) oldByType[o.attrType] = o;
            if (oldForCompare.globalBonus != null && !oldByType.ContainsKey(oldForCompare.globalBonus.attrType))
                oldByType[oldForCompare.globalBonus.attrType] = oldForCompare.globalBonus;
        }

        if (eq.attrBonus != null)
        {
            for (int i = 0; i < eq.attrBonus.Count && shown < 3; i++)
            {
                var a = eq.attrBonus[i];
                if (a == null) continue;
                lines.Add(CompareAttrLine(a, oldByType));
                shown++;
            }
        }
        if (shown == 0 && eq.globalBonus != null)
        {
            lines.Add(CompareAttrLine(eq.globalBonus, oldByType));
            shown = 1;
        }
        // 2026-10-09 主人拍板：传奇被动要在 UI 上看得见。
        // skillPassives 的数值早就由 EquipStatRollup.AppendSkillPassives 生效了，这里只补文字。
        // 没有被动就一个字都不加（不显示「【被动】无」）。
        // 数值渲染与 EquipStatTipUI / EquipDropPopupUI 同一套口径（2026-10-09 起统一走 EquipUiText.Value）。
        // 【2026-10-12】每条各占一个元素，由调用方决定分隔符：一句话场景全角空格、竖排场景换行。
        if (eq.skillPassives != null)
        {
            for (int i = 0; i < eq.skillPassives.Count; i++)
            {
                var p = eq.skillPassives[i];
                if (p == null) continue;
                string pv = EquipUiText.Value(p.attrType, p.value, p.isPercent);
                lines.Add("【被动】" + EquipUiText.Attr(p.attrType) + " " + pv);
                shown++;
            }
        }
        if (shown == 0) lines.Add("无附加属性");
        if (eq.enhanceLevel > 0) lines.Add("+" + eq.enhanceLevel);
        return lines;
    }

    /// <summary>
    /// 单条属性文案：若旧件有<b>同属性</b>且口径一致（是否百分比相同），按数值涨跌前缀
    /// ▲（增长，绿）/▼（降低，红）；持平或无法对比则不加箭头。颜色用固定绿/红，不依赖外部调色板。
    /// </summary>
    static string CompareAttrLine(AttrBonusData a, System.Collections.Generic.Dictionary<AttrType, AttrBonusData> oldByType)
    {
        string arrow = "";
        if (a != null && oldByType.TryGetValue(a.attrType, out var oa) && a.isPercent == oa.isPercent)
        {
            if (a.value > oa.value + 1e-4f)
                arrow = "<color=#3FD66B>▲</color> ";
            else if (a.value < oa.value - 1e-4f)
                arrow = "<color=#FF6B6B>▼</color> ";
        }
        return arrow + EquipUiText.Attr(a.attrType) + FormatAttrValue(a);
    }

    static string FormatAttrValue(AttrBonusData a)
    {
        if (a == null) return "";
        // 2026-10-09 主人拍板：比例属性（isPercent=false + 小数值）走百分比口径，
        // 否则吸血 0.05 会被 Mathf.RoundToInt 抹成「+0」。百分号/整数分支保持原有取整口径不动。
        if (!a.isPercent && EquipUiText.IsRateAttr(a.attrType))
            return "+" + EquipUiText.Value(a.attrType, a.value, false);
        if (a.isPercent) return "+" + Mathf.RoundToInt(a.value * 100f) + "%";
        // 【2026-10-19 主人拍板】整数/小数兜底改走 EquipUiText.Value 统一口径：
        // 输出与旧 RoundToInt 完全一致，但火/冰（点口径）在这里拿到专属显示「+8.4%」，
        // 不再被 RoundToInt 抹成「+8」丢掉百分号。
        return "+" + EquipUiText.Value(a.attrType, a.value, false);
    }
}
