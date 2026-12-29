using System.Collections.Generic;
using System.Text;
using UnityEngine;

// 抽卡池 partial —— 技能/佣兵候选收集与权重（纯位移拆出，无逻辑改动）
public static partial class DraftPool
{
    // ============================================================
    // 候选收集：技能
    // ============================================================

    // —— 前期生存向技能权重（2026-10-25 主人拍板：「前期天雷出现的几率再小点 前期恢复和护盾的几率最大 保证玩家存活几率」）——
    // 前期 = 未通关第 EarlySurvivalGateChapter 章（要调口径只改这一个常量）。
    // 新技能与升星卡同用一份权重（唯一出口 EarlySurvivalSkillWeight）：
    //   恢复 heal_spring / 护盾 holy_barrier ×4 拉到全池最大档（10→40 / 6→24），
    //   其余技能 ×2，天雷 thunder_verdict 保持基础权重 1 不放大 —— 池子整体变大后相对份额自然减半
    //   （新号池 1/39≈2.6% → ≈1/109≈0.9%），前期恢复+护盾合计 ≈59%。
    // 权重是 int 且消费端 Mathf.Max(1,·) 兜底，天雷无法直接低于 1，故用「放大别人」实现「压低它」。
    // 概率公示弹窗（BuildOddsRows）与抽取同源现算，自动同步。
    const int EarlySurvivalGateChapter = 3;
    const int EarlySurvivalBoostSurvival = 4; // heal_spring / holy_barrier
    const int EarlySurvivalBoostOther = 2;    // 其余技能

    // 【2026-11-25 主人拍板】第一章蓝技能抽得太多 → 第一章单独一档：白（普通）再放大、蓝（稀有）不放大。
    // 技能只有 普通(白)/稀有(蓝)/传说(橙) 三档，且前期传奇不进池 → 第一章实际只有白+蓝两档。
    // 白：heal_spring / holy_barrier 60、其余白 30（保持原 4:2 比例）→ 白合计 150；
    // 蓝：三张各 6（不再 ×2）→ 合计 18 → 蓝占比 ≈10.7%（改前 ≈26.5%，带升星卡的第二抽 ≈32%）。
    const int Chapter1BoostSurvival = 6;
    const int Chapter1BoostOther = 3;
    const int Chapter1BoostUncommon = 2;      // 优秀（绿）×2：2026-11-25 加绿档后，第一章排序仍要保持 白 > 绿 > 蓝

    static bool IsEarlySurvivalPhase()
    {
        var data = SaveSystem.Instance?.Data;
        return data == null || !data.HasClearedChapter(EarlySurvivalGateChapter);
    }

    /// <summary>
    /// 第一章档（2026-11-25）：当前就在第 1 章，且还没通关过第 1 章。
    /// 只影响技能权重；金币本等支线副本会临时把 currentChapter 设成 1，所以叠「未通关第 1 章」防误用。
    /// </summary>
    static bool IsChapter1Phase()
    {
        var cm = ChapterManager.Instance;
        if (cm == null || cm.currentChapter > 1) return false;
        var data = SaveSystem.Instance?.Data;
        return data == null || !data.HasClearedChapter(1);
    }

    /// <summary>前期生存向技能权重唯一出口：新技能（CollectNewSkills）与升星卡（CollectUpgradableSkills）同源。</summary>
    static int EarlySurvivalSkillWeight(string skillId, SkillRarity rarity, int baseWeight)
    {
        if (!IsEarlySurvivalPhase()) return baseWeight;

        // 第一章：白（普通）压倒性多、绿居中、蓝（稀有）不放大（2026-11-25 主人拍板，见 Chapter1Boost* 注释）
        if (IsChapter1Phase())
        {
            if (rarity == SkillRarity.Uncommon) return baseWeight * Chapter1BoostUncommon;
            if (rarity != SkillRarity.Common) return baseWeight;   // 蓝 / 橙：不放大
            return skillId == "heal_spring" || skillId == "holy_barrier"
                ? baseWeight * Chapter1BoostSurvival
                : baseWeight * Chapter1BoostOther;
        }

        if (skillId == "heal_spring" || skillId == "holy_barrier") return baseWeight * EarlySurvivalBoostSurvival;
        if (skillId == "thunder_verdict") return baseWeight; // 天雷不放大 = 前期相对份额减半
        return baseWeight * EarlySurvivalBoostOther;
    }

    struct WeightedCard
    {
        public DraftCard Card;
        public int Weight;
        public string Key;
    }

    static List<WeightedCard> CollectUpgradableSkills()
    {
        var list = new List<WeightedCard>();
        if (RunLoadout.Data?.skills == null)
        {
            Debug.Log("[DraftPool诊断] CollectUpgradableSkills → Data.skills == null，返回空");
            return list;
        }

        for (int i = 0; i < RunLoadout.Data.skills.Count; i++)
        {
            var s = RunLoadout.Data.skills[i];
            if (s == null || string.IsNullOrEmpty(s.id)) continue;
            var rar = SkillDraftMeta.Rarity(s.id);
            int cap = SkillRarityUtil.StarCap(rar);
            if (s.star >= cap)
            {
                Debug.Log($"[DraftPool诊断] CollectUpgradableSkills 跳过 {s.id}：★{s.star} 已达上限 {cap}（{rar}）");
                continue;
            }

            var def = PlayerSkillDefs.GetById(s.id);
            int nextStar = s.star + 1;
            string tagName = SynergyTagUtil.DisplayName(SkillDraftMeta.Tag(s.id));
            string prefix = string.IsNullOrEmpty(tagName) ? "" : $"[{tagName}] ";

            list.Add(new WeightedCard
            {
                Card = new DraftCard
                {
                    Kind = DraftCardKind.SkillUp,
                    Id = s.id,
                    Title = def != null ? def.displayName : s.id,
                    Desc = $"{prefix}★{s.star} → ★{nextStar}　伤害 +28%，冷却 -8%",
                    Rarity = rar,
                    Tag = SkillDraftMeta.Tag(s.id),
                    Star = nextStar,
                    IsAffinity = SkillDraftMeta.IsAffinity(s.id, PlayerJobDefs.GetSelected()),
                    PowerDelta = 140
                },
                // 【2026-10-25 主人拍板】前期生存向：恢复/护盾最大、天雷相对减半，见 EarlySurvivalSkillWeight。
                Weight = EarlySurvivalSkillWeight(s.id, rar, SkillRarityUtil.Weight(rar) * 2),
                Key = "skill_" + s.id
            });
        }
        return list;
    }

    static List<WeightedCard> CollectNewSkills()
    {
        var list = new List<WeightedCard>();
        if (RunLoadout.IsSkillFull)
        {
            Debug.Log("[DraftPool诊断] CollectNewSkills → 技能槽已满，直接返回空（满槽不出新技能）");
            return list;
        }

        // 2026-10-12 主人拍板「每次引导战力一样」：引导局第三拍固定发 SlotMachineDefs.TutorialFixedSkillId
        // （治愈之泉，Common 档）—— 否则随机技能的稀有度差会让引导战力每次不同。
        // 取不到定义 / 不在抽卡池 → LogError 并回落下面的随机池（绝不静默、不卡流程）。
        if (BattleManager.Instance != null && BattleManager.Instance.IsTutorialRun)
        {
            var fixedDef = PlayerSkillDefs.GetById(SlotMachineDefs.TutorialFixedSkillId);
            if (fixedDef != null && SkillDraftMeta.InDraftPool(fixedDef.id))
            {
                var fixedRar = SkillDraftMeta.Rarity(fixedDef.id);
                var fixedTag = SkillDraftMeta.Tag(fixedDef.id);
                string fixedTagName = SynergyTagUtil.DisplayName(fixedTag);
                string fixedPrefix = string.IsNullOrEmpty(fixedTagName) ? "" : $"[{fixedTagName}] ";
                string fixedBody = string.IsNullOrEmpty(fixedDef.numbers) ? fixedDef.desc : fixedDef.numbers;
                list.Add(new WeightedCard
                {
                    Card = new DraftCard
                    {
                        Kind = DraftCardKind.SkillNew,
                        Id = fixedDef.id,
                        Title = fixedDef.displayName,
                        Desc = fixedPrefix + fixedBody,
                        Rarity = fixedRar,
                        Tag = fixedTag,
                        Star = 1,
                        IsAffinity = SkillDraftMeta.IsAffinity(fixedDef.id, PlayerJobDefs.GetSelected()),
                        PowerDelta = PowerCalc.SkillPowerDelta(fixedRar, 1)
                    },
                    Weight = 1,
                    Key = "skill_" + fixedDef.id
                });
                return list;
            }
            Debug.LogError($"[DraftPool] 引导固定技能 {SlotMachineDefs.TutorialFixedSkillId} 取不到定义或不在抽卡池，回落随机技能池");
        }

        var all = PlayerSkillDefs.All;
        if (all == null)
        {
            Debug.Log("[DraftPool诊断] CollectNewSkills → PlayerSkillDefs.All == null，返回空");
            return list;
        }

        int totalSkills = 0, skippedHas = 0, skippedPool = 0, skippedUnlock = 0, skippedMelee = 0, skippedEarlyLeg = 0;
        for (int i = 0; i < all.Length; i++)
        {
            var def = all[i];
            if (def == null || string.IsNullOrEmpty(def.id)) continue;
            totalSkills++;
            if (RunLoadout.HasSkill(def.id)) { skippedHas++; continue; }
            if (!SkillDraftMeta.InDraftPool(def.id)) { skippedPool++; continue; }
            if (!PlayerSkillDefs.IsUnlocked(def, SaveSystem.Instance?.Data)) { skippedUnlock++; continue; }
            if (def.meleeOnly && !PlayerJobDefs.IsSelectedMelee()) { skippedMelee++; continue; }

            var rar = SkillDraftMeta.Rarity(def.id);
            if (IsEarlySurvivalPhase() && rar == SkillRarity.Legendary)
            {
                Debug.Log($"[DraftPool诊断] CollectNewSkills 跳过 {def.id}：前期不出传奇（通关第3章才进池）");
                skippedEarlyLeg++;
                continue;
            }
            var tag = SkillDraftMeta.Tag(def.id);
            string tagName = SynergyTagUtil.DisplayName(tag);
            string prefix = string.IsNullOrEmpty(tagName) ? "" : $"[{tagName}] ";
            string body = string.IsNullOrEmpty(def.numbers) ? def.desc : def.numbers;

            list.Add(new WeightedCard
            {
                Card = new DraftCard
                {
                    Kind = DraftCardKind.SkillNew,
                    Id = def.id,
                    Title = def.displayName,
                    Desc = prefix + body,
                    Rarity = rar,
                    Tag = tag,
                    Star = 1,
                    IsAffinity = SkillDraftMeta.IsAffinity(def.id, PlayerJobDefs.GetSelected()),
                    PowerDelta = PowerCalc.SkillPowerDelta(rar, 1)
                },
                // 【2026-10-25 主人拍板】前期生存向：恢复/护盾最大、天雷相对减半，见 EarlySurvivalSkillWeight。
                Weight = EarlySurvivalSkillWeight(def.id, rar, SkillRarityUtil.Weight(rar)),
                Key = "skill_" + def.id
            });
        }
        Debug.Log($"[DraftPool诊断] CollectNewSkills → 总 {totalSkills} / 已装跳过 {skippedHas} / 非池内跳过 {skippedPool} / 未解锁跳过 {skippedUnlock} / 近战专属跳过 {skippedMelee} / 前期传奇跳过 {skippedEarlyLeg} / 最终候选 {list.Count}");
        return list;
    }
    // ============================================================

    static List<WeightedCard> CollectRecruitMercs(bool allowWhenFull = false)
    {
        var list = new List<WeightedCard>();
        if (RunLoadout.IsMercFull && !allowWhenFull) return list;

        SaveData data = SaveSystem.Instance?.Data;

        // 【2026-10-19 主人拍板「战斗里招募的佣兵只能抽出酒馆上架队列里的」】
        // 队列空 = 没有招募卡（不回落全池，覆盖 2026-10-13「空池不筛选」口径）。
        // 空池实际只会发生在「还没解锁任何佣兵」（解锁即 EnsurePoolFilled 自动补满队列，
        // 见 SaveData.EnsurePoolFilled / MailSystem）→ 全池同样为空，行为等价，不会卡死新手。
        if (data == null || data.mercDrawPool == null || data.mercDrawPool.Count == 0)
            return list;

        int guild = data.guildLevel;
        int heroLv = LevelSystem.CurrentLevel;   // 2026-10-25 矫正：等级真源迁存档（原 RunLoadout.HeroLevel 每关清零）
        // 【2026-10-17 主人拍板 + 2026-10-19 只从队列出】队列内每个上架佣兵单独等概率（权重全 1），
        // 旧的「空池回落全池按稀有度加权」已随空池回落一起作废（见上方「队列空 = 没有招募卡」注释）。

        // 【2026-10-19 诊断】玩家报「战斗里只能抽出队列中第一个佣兵」，打出池子实际内容定位是「池里只剩一个」还是「随机没生效」
        var dbgQueue = new System.Text.StringBuilder();
        foreach (string q in data.mercDrawPool) { if (dbgQueue.Length > 0) dbgQueue.Append(','); dbgQueue.Append(q); }
        var dbgUnlocked = new System.Text.StringBuilder();
        foreach (string u in data.unlockedMercIds) { if (dbgUnlocked.Length > 0) dbgUnlocked.Append(','); dbgUnlocked.Append(u); }
        Debug.Log($"[DraftPool诊断] 队列={dbgQueue} 解锁={dbgUnlocked} 公会Lv={guild} 英雄Lv={heroLv} 队列槽={data.DrawPoolSlots}");

        foreach (string hireId in data.unlockedMercIds)
        {
            if (string.IsNullOrEmpty(hireId)) continue;
            // 【2026-10-13 主人拍板】佣兵抽奖池：在酒馆勾过池子就只从勾选的里面出（空池 = 不筛选，维持全池加权）
            if (!data.IsMercInDrawPool(hireId)) { Debug.Log($"[DraftPool诊断] {hireId} 不在队列，跳过"); continue; }
            if (!MercRosterDefs.TryGetByHireId(hireId, out var def)) { Debug.Log($"[DraftPool诊断] {hireId} 花名册查不到，跳过"); continue; }
            if (string.IsNullOrEmpty(def.AssetId)) { Debug.Log($"[DraftPool诊断] {hireId} 无AssetId，跳过"); continue; }
            if (RunLoadout.HasMerc(def.HireId) || RunLoadout.HasMerc(def.AssetId)) { Debug.Log($"[DraftPool诊断] {hireId} 已在本局，跳过"); continue; }

            MercTier tier = GameConfig.GetMercTier(def.AssetId);
            if (tier == MercTier.Npc) { Debug.Log($"[DraftPool诊断] {hireId} 是NPC，跳过"); continue; }
            // 【2026-10-20 主人拍板】只要在队列中的佣兵，无条件进战斗抽奖池，差别只有抽中概率 ——
            // 原「高级佣兵要公会Lv5」的门槛整行删除。它就是「战斗里只能抽出队列第一两个」的主因：
            // 塔克 H003 的 AssetId 是 dunbing201（尾号2开头=高级档），公会不满5级时被这道门
            // 永久拦在池外；再叠加「已在本局」过滤把已招募的逐个剔除，池子中期就只剩一两个，
            // 看起来就像「永远抽中队列第一个」。（城镇出战队伍的 IsMercAvailable 门槛不受影响，那是另一条规则。）

            // 【2026-10-22 主人拍板 T13，2026-11-30 口径后移】战斗内抽到已拥有佣兵 → 局内星级 = 该佣兵 outStar
            // （1~4 星；未拥有直接用 ★1 档，MpProfile/PowerCalc 均 max(1,star) 天然对齐）；旧「按稀有度定 3/2/1 星」作废。
            // 局内 star（1~5）与 RunLoadout.MaxMercStar 体系不动，只改入场初值；攻防加成由 T8 按 outStar 另乘。
            int star = MercStarSystem.InRunStarOf(def.HireId);
            // 【2026-11-05 主人拍板「战斗里的佣兵要跟战斗外的属性一致…现在还没开战斗内升级」】
            // 局内招募一律基础档 1 级：与战斗外已拥有佣兵同一套 SetupAttributes 基准（酒馆购买只
            // UnlockMerc、不落等级），星级仍按 InRunStarOf 映射 outStar，养成/羁绊加成由
            // Mercenary.SetHireId 幂等补挂 —— 两条链路属性完全同源。不再用 1+heroLv/2 自造局内等级
            //（10-25 换存档等级源后玩家 4/5 级恒出 Lv3）。卡面连等级数字也不显示（见下方 Desc）。
            int level = 1;
            // 【2026-10-19 主人拍板】只能从上架队列出 → 每名上架佣兵单独等概率，
            // 旧的「空池全池按稀有度加权（普通62/稀有33/传奇5）」随空池回落一起作废。
            // 【2026-11-26 主人拍板】队外的权重比队内低一点（见 MercOutSquadWeight / MercInSquadWeight）。
            int weight = MercOutSquadWeight;
            // 2026-09-17 稀有度映射统一走 SkillRarityUtil（三档对三档，佣兵不出「史诗」），
            // 卡面文字也随之统一，别再各写一份三目。
            SkillRarity rar = SkillRarityUtil.FromMerc(def.Rarity);
            string rarName = SkillRarityUtil.DisplayName(rar);

            list.Add(new WeightedCard
            {
                Card = new DraftCard
                {
                    Kind = DraftCardKind.MercRecruit,
                    Id = def.AssetId,
                    HireId = def.HireId,
                    // 【2026-10-10 主人拍板】卡面只写真名（塔克），不带花名（重盾）——
                    // 主人原话「佣兵的名字要用塔克不要用重盾」。
                    Title = def.Name,
                    // 【2026-10-11 主人拍板】同上（SlotMachineSystem.BuildGuaranteedMercCard 那一处）：
                    // 佣兵名字只取真名，描述行也不再写职业名（旧写法会出现「[普通] 游侠」这种
                    // 「名字栏写着职业」的错位，主人反馈「不要取职业名字 剑盾卫士什么的」）。
                    // 【2026-10-24 主人拍板】局内佣兵没有升星体系，不写 ★N 与局外升星混淆；star 仍按
                    // InRunStarOf 供战力计算（显示不露出）。
                    // 【2026-11-05 主人拍板「不要显示等级」】卡面连等级数字也不显示（局内没有升级体系），
                    // 只留稀有度 —— Desc 全库无解析依赖（只做展示）。
                    Desc = $"[{rarName}]",
                    Rarity = rar,
                    Tag = SynergyTag.Summon,
                    Star = star,
                    MercLevel = level,
                    IsAffinity = false,
                    // 【2026-11-26】卡面 +战力按存档永久等级算（等级唯一真源），不再按恒 1 的卡面值
                    PowerDelta = PowerCalc.MercPowerOf(def.HireId, def.AssetId,
                        Mathf.Max(1, MercLevelSystem.LevelOf(def.HireId)))
                },
                Weight = weight,
                Key = "merc_" + def.HireId
            });
            Debug.Log($"[DraftPool诊断] {hireId}({def.Name}) 入池，权重={weight}");
        }
        var dbgPool = new System.Text.StringBuilder();
        for (int i = 0; i < list.Count; i++) { if (dbgPool.Length > 0) dbgPool.Append(','); dbgPool.Append(list[i].Key); }
        Debug.Log($"[DraftPool诊断] 招募池最终={list.Count}个 [{dbgPool}]");
        return list;
    }

    /// <summary>
    /// 「抽到同样的佣兵 → 给一份经验」的卡。
    /// <para>【2026-11-28 主人拍板】不再抽一次直接 +1 级：卡面给当前级所需经验的一半，
    /// 经验攒满才升级；日常涨级主要靠打怪（见 BattleManager.GrantMercKillExp）。</para>
    /// <para>只在队伍满员（现 3/3，见 <see cref="RunLoadout.MaxRunMercs"/>）后产出：没满员时佣兵卡应该用来凑人，不该被经验卡挤占。</para>
    /// <para>与换人卡（CollectRecruitMercs）同池，权重略高（MercInSquadWeight : MercOutSquadWeight = 3:2）：抽到队内的 = 给经验，抽到队外的 = 换人。</para>
    /// <para>等级/经验真源唯一 = <see cref="MercLevelSystem"/>（存档）；这里只读它算卡面战力差。</para>
    /// <para>满级的佣兵不产卡（否则会抽到一张没反应的卡）。</para>
    /// </summary>
    static List<WeightedCard> CollectMercLevelCards()
    {
        var list = new List<WeightedCard>();
        if (!RunLoadout.IsMercFull) return list;
        var mercs = RunLoadout.Mercs();
        for (int i = 0; i < mercs.Count; i++)
        {
            var m = mercs[i];
            if (m == null || string.IsNullOrEmpty(m.mercId)) continue;
            string key = !string.IsNullOrEmpty(m.hireId) ? m.hireId : m.mercId;
            int cur = MercLevelSystem.LevelOf(key);
            if (cur >= MercLevelSystem.MaxLevel) continue;   // 满级不出卡
            // 【2026-11-28】卡面只表达「当前等级 + 一份经验」，不再许诺升到下一级
            // （经验攒满才升级，是否本次升级由 RunDraftDirector.TryApplyCard 结算时决定）。
            var rar = SkillRarityUtil.FromMercStar(m.star);

            list.Add(new WeightedCard
            {
                Card = new DraftCard
                {
                    Kind = DraftCardKind.MercLevelUp,
                    Id = key,
                    HireId = m.hireId,
                    Title = m.displayName,
                    Desc = $"[{SkillRarityUtil.DisplayName(rar)}]",
                    Rarity = rar,
                    Tag = SynergyTag.Summon,
                    Star = Mathf.Max(1, m.star),
                    MercLevel = cur,
                    // 经验卡不保证本次升级 → 不写「战力 +N」这种承诺性增量。
                    PowerDelta = 0
                },
                // 【2026-11-26 主人拍板】已上阵的比队外略容易被抽中：3 : 2（1.5 倍），
                // 比例只在 MercInSquadWeight / MercOutSquadWeight 两个常量里调，别在这里写裸数字。
                Weight = MercInSquadWeight,
                Key = "merc_lv_" + key
            });
        }
        return list;
    }

    static List<WeightedCard> CollectMercStarCards()
    {
        var list = new List<WeightedCard>();
        var mercs = RunLoadout.Mercs();
        for (int i = 0; i < mercs.Count; i++)
        {
            var m = mercs[i];
            if (m == null || string.IsNullOrEmpty(m.mercId)) continue;
            int star = Mathf.Max(1, m.star);
            if (star >= 5) continue;
            string key = m.hireId ?? m.mercId;

            list.Add(new WeightedCard
            {
                Card = new DraftCard
                {
                    Kind = DraftCardKind.MercStarUp,
                    Id = key,
                    HireId = m.hireId,
                    Title = m.displayName,
                    // 【2026-11-26 主人拍板】等级不再随升星 +1（等级真源 = 存档永久等级），只升星。
                    Desc = $"★{star} → ★{star + 1}",
                    Rarity = SkillRarityUtil.FromMercStar(star + 1),
                    Tag = SynergyTag.Summon,
                    Star = star + 1,
                    MercLevel = Mathf.Max(1, m.level),   // 【2026-11-26】等级不变，只升星
                    // 局内星级只加 MP 池，不加血攻防 → 战力增量为 0（与 RunLoadout 入账、佣兵面板一致）
                    PowerDelta = 0
                },
                Weight = 4,
                Key = "merc_star_" + key
            });
        }
        return list;
    }
}
