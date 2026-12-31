using System;
using System.Collections.Generic;

/// <summary>
/// SaveData 掉盘镜像同步（2026-12-29 从 SaveData.cs 纯位移拆出，内容原样未改）。
/// SyncRuntimeFromLists（List→运行时集合）/ SyncListsFromRuntime（运行时集合→List）与转换小工具。
/// </summary>
public partial class SaveData
{
    /// <summary>JsonUtility 反序列化后调用：List → 运行时 Dictionary/HashSet。</summary>
    public void SyncRuntimeFromLists()
    {
        talentEntries ??= new List<StringIntEntry>();
        unlockedLegendaryWeaponEntries ??= new List<StringIdEntry>();
        unlockedSkillEntries ??= new List<StringIdEntry>();
        shopPurchaseEntries ??= new List<StringIntEntry>();
        skillFragmentEntries ??= new List<StringIntEntry>();
        loginFlagEntries ??= new List<StringIntEntry>();
        taskRewardClaimEntries ??= new List<StringIntEntry>();
        achievementProgressEntries ??= new List<StringIntEntry>();
        completedAchievementEntries ??= new List<StringIdEntry>();
        claimedMilestoneEntries ??= new List<IntIdEntry>();
        mailInbox ??= new List<MailEntry>();
        legacyEquipPool ??= new List<EquipmentData>();
        pendingTutorialEquip ??= new List<EquipmentData>();
        permanentMercs ??= new List<MercenaryData>();
        hiredMercs ??= new List<MercenaryData>();
        lastRunMercHireIds ??= new List<string>();
        npcBonds ??= new List<NpcBondEntry>();
        storyChoices ??= new List<StoryChoiceEntry>();
        chapterClearCounts ??= new List<ChapterClearCountEntry>();
        clearedChapterEntries ??= new List<IntIdEntry>();
        trulyClearedChapterEntries ??= new List<IntIdEntry>();   // 【2026-11-05】两套集合拆分：字段缺失 → 空集合，不补写
        clearedSideIslandEntries ??= new List<IntIdEntry>();   // 【2026-10-23 合并方案】旧存档没有 → 空，全岛未通关，兼容
        // 老语义迁移：branchRoll1/2 曾记支线章号(2/3/4)，现改记支线岛 id(1..8)。
        // 2/3/4 与岛 id 域重叠、语义无法区分 → 一律归零，让补掷入口（冒险页/世界地图）重新掷岛（幂等）。
        if (branchRoll1 >= 2 && branchRoll1 <= 4) branchRoll1 = 0;
        if (branchRoll2 >= 2 && branchRoll2 <= 4) branchRoll2 = 0;
        seenMonsterEntries ??= new List<StringIdEntry>();
        viewedMonsterEntries ??= new List<StringIdEntry>();
        seenMercEntries ??= new List<StringIdEntry>();
        viewedMercEntries ??= new List<StringIdEntry>();
        unlockedMercEntries ??= new List<StringIdEntry>();
        claimedCodexRewardEntries ??= new List<StringIdEntry>();
        defeatedMonsterEntries ??= new List<StringIdEntry>();
        claimedLogMileageLevelEntries ??= new List<IntIdEntry>();
        logMileageGrantEntries ??= new List<StringIdEntry>();
        // 老存档迁移：累计获得点数至少不低于当前钱包（历史玩家不因新字段掉级）
        if (logMileageTotalEarned < logMileagePoints)
            logMileageTotalEarned = logMileagePoints;
        unlockedWorldEntries ??= new List<StringIdEntry>();
        completedMainEntries ??= new List<StringIdEntry>();
        completedSideEntries ??= new List<StringIdEntry>();
        logFragmentEntries ??= new List<StringIntEntry>();
        completedLogAchEntries ??= new List<StringIdEntry>();
        claimedLogAchEntries ??= new List<StringIdEntry>();
        logAchProgressEntries ??= new List<StringIntEntry>();
        unlockedTitleEntries ??= new List<StringIdEntry>();
        unlockedFrameEntries ??= new List<StringIdEntry>();
        unlockedSkinEntries ??= new List<StringIdEntry>();
        craftedFragmentRecipeEntries ??= new List<StringIdEntry>();
        mileageShopBuyEntries ??= new List<StringIntEntry>();
        mercGrowItemEntries ??= new List<StringIntEntry>();
        mercOutStarEntries ??= new List<StringIntEntry>();
        mercTrustEntries ??= new List<StringIntEntry>();   // 【2026-10-26 信任交流】旧存档无列表 → 空，全员 0 信任，兼容
        mercRecruitCountEntries ??= new List<StringIntEntry>();   // 【2026-10-31】旧档无列表 → 空，全员 0 次招募（价格 1000 起）
        mercGrowEntries ??= new List<MercGrowEntry>();   // 【2026-10-23 施工单 T3】旧存档没有该列表 → 空，全员 Lv1 无加成
        clearedStageEntries ??= new List<StringIdEntry>();
        clearedStageDiffEntries ??= new List<StringIdEntry>();   // 【2026-11-05 难度隔离】旧档无此列表 → 空
        mainQuestDoneEntries ??= new List<StringIdEntry>();
        mainQuestCntEntries ??= new List<StringIntEntry>();
        mainQuestBaseEntries ??= new List<StringIntEntry>();
        townLevel ??= new TownLevel();
        if (hiddenLevel <= 0) hiddenLevel = 1;
        if (hiddenExp < 0) hiddenExp = 0;
        if (backpackRows < 1) backpackRows = 3;

        talents = new Dictionary<string, int>();
        for (int i = 0; i < talentEntries.Count; i++)
        {
            var e = talentEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            talents[e.id] = e.value;
        }

        unlockedLegendaryWeapons = new HashSet<string>();
        for (int i = 0; i < unlockedLegendaryWeaponEntries.Count; i++)
        {
            var e = unlockedLegendaryWeaponEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            unlockedLegendaryWeapons.Add(e.id);
        }

        unlockedSkills = new HashSet<string>();
        for (int i = 0; i < unlockedSkillEntries.Count; i++)
        {
            var e = unlockedSkillEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            unlockedSkills.Add(e.id);
        }

        // 【2026-12-13】上阵技能：保序去重、跳过空 id、超出上限截断（旧档无列表 → 空 + inited=false，读时默认加血）
        carriedSkillEntries ??= new List<StringIdEntry>();
        carriedSkills = new List<string>(CarriedSkills.MaxCarried);
        for (int i = 0; i < carriedSkillEntries.Count && carriedSkills.Count < CarriedSkills.MaxCarried; i++)
        {
            var e = carriedSkillEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            if (carriedSkills.Contains(e.id)) continue;
            carriedSkills.Add(e.id);
        }

        shopPurchases = new Dictionary<string, int>();
        string today = DayKeyUtil.TodayKey();
        if (!string.IsNullOrEmpty(shopPurchaseDay) && shopPurchaseDay != today)
        {
            // 跨天：限购清零（不写回 List，下次 SyncListsFromRuntime 会同步）
            shopPurchaseDay = today;
        }
        else
        {
            for (int i = 0; i < shopPurchaseEntries.Count; i++)
            {
                var e = shopPurchaseEntries[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                shopPurchases[e.id] = e.value;
            }
        }
        if (string.IsNullOrEmpty(shopPurchaseDay)) shopPurchaseDay = today;

        skillFragments = new Dictionary<string, int>();
        for (int i = 0; i < skillFragmentEntries.Count; i++)
        {
            var e = skillFragmentEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            skillFragments[e.id] = e.value;
        }

        loginFlags = new Dictionary<string, int>();
        for (int i = 0; i < loginFlagEntries.Count; i++)
        {
            var e = loginFlagEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            loginFlags[e.id] = e.value;
        }

        taskRewardClaimDay = new Dictionary<string, int>();
        for (int i = 0; i < taskRewardClaimEntries.Count; i++)
        {
            var e = taskRewardClaimEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            taskRewardClaimDay[e.id] = e.value;
        }

        achievementProgress = new Dictionary<string, int>();
        for (int i = 0; i < achievementProgressEntries.Count; i++)
        {
            var e = achievementProgressEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            achievementProgress[e.id] = e.value;
        }

        completedAchievements = new HashSet<string>();
        for (int i = 0; i < completedAchievementEntries.Count; i++)
        {
            var e = completedAchievementEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            completedAchievements.Add(e.id);
        }

        claimedMilestoneIds = new HashSet<int>();
        for (int i = 0; i < claimedMilestoneEntries.Count; i++)
        {
            var e = claimedMilestoneEntries[i];
            if (e == null) continue;
            claimedMilestoneIds.Add(e.id);
        }

        seenMonsterIds = ToIdSet(seenMonsterEntries);
        viewedMonsterIds = ToIdSet(viewedMonsterEntries);
        seenMercIds = ToIdSet(seenMercEntries);
        viewedMercIds = ToIdSet(viewedMercEntries);
        unlockedMercIds = ToIdSet(unlockedMercEntries);
        mercDrawPool = ToIdList(mercDrawPoolEntries);
        claimedCodexRewardIds = ToIdSet(claimedCodexRewardEntries);
        defeatedMonsterIds = ToIdSet(defeatedMonsterEntries);
        unlockedWorldIds = ToIdSet(unlockedWorldEntries);
        completedMainIds = ToIdSet(completedMainEntries);
        completedSideIds = ToIdSet(completedSideEntries);
        seenClueIds = ToIdSet(seenClueEntries);
        seenEndingIds = ToIdSet(seenEndingEntries);
        intruderStorySeenKeys = ToIdSet(intruderStorySeenEntries);   // 【批次4 T8】乱入/救场剧情已看集合重建（ToIdSet 自带 null 兼容，旧档 Entries=null -> 空集）

        claimedLogMileageLevels = new HashSet<int>();
        for (int i = 0; i < claimedLogMileageLevelEntries.Count; i++)
        {
            var e = claimedLogMileageLevelEntries[i];
            if (e == null) continue;
            claimedLogMileageLevels.Add(e.id);
        }
        logMileageGrantedKeys = ToIdSet(logMileageGrantEntries);
        // 【2026-11-29 暮火之杖升阶】老档迁移：旧版「已领稀有杖」= GrantKey 在集合里，
        // 映射到蓝档(3)，既不倒退成白、也保留继续升橙的空间。新档(字段=0 且无 key)保持未购买。
        if (staffUpgradeTier <= 0 && logMileageGrantedKeys.Contains(SpecialWeapons.GrantKey))
            staffUpgradeTier = 3;
        // 【2026-11-29 盾/弓也逐档进化】旧「已领稀有盾 / 稀有弓」同样折成蓝档(3)，
        // 保留继续升橙空间；字段非 0 时以字段为真源，不倒退。
        if (shieldUpgradeTier <= 0 && logMileageGrantedKeys.Contains(AdventureLogMileage.ShieldGrantKey))
            shieldUpgradeTier = 3;
        if (bowUpgradeTier <= 0 && logMileageGrantedKeys.Contains(AdventureLogMileage.BowGrantKey))
            bowUpgradeTier = 3;

        logFragments = new Dictionary<string, int>();
        for (int i = 0; i < logFragmentEntries.Count; i++)
        {
            var e = logFragmentEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            logFragments[e.id] = e.value;
        }
        clearedStages = ToIdSet(clearedStageEntries);
        chestClaimedStages = ToIdSet(chestClaimedStageEntries);
        seenAffixMonsterIds = ToIdSet(seenAffixMonsterEntries);
        seenAffixKinds = ToIdSet(seenAffixKindEntries);   // 【2026-11-12】词条种类已读：反序列化后重建（ToIdSet 自带 null 兼容，旧档 Entries=null -> 空集）
        clearedChapterDiffKeys = ToIdSet(clearedChapterDiffEntries);
        clearedStageDiffKeys = ToIdSet(clearedStageDiffEntries);   // 【2026-11-05 难度隔离】困难/噩梦关卡真源

        mainQuestDone = ToIdSet(mainQuestDoneEntries);

        mainQuestCnt = new Dictionary<string, int>();
        for (int i = 0; i < mainQuestCntEntries.Count; i++)
        {
            var e = mainQuestCntEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            mainQuestCnt[e.id] = e.value;
        }

        mainQuestBase = new Dictionary<string, int>();
        for (int i = 0; i < mainQuestBaseEntries.Count; i++)
        {
            var e = mainQuestBaseEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            mainQuestBase[e.id] = e.value;
        }

        completedLogAchIds = ToIdSet(completedLogAchEntries);
        claimedLogAchIds = ToIdSet(claimedLogAchEntries);
        claimedMainQuestIds = ToIdSet(claimedMainQuestEntries);
        claimedSideIslandIds = new HashSet<int>();
        if (claimedSideIslandEntries != null)
        {
            for (int i = 0; i < claimedSideIslandEntries.Count; i++)
            {
                var e = claimedSideIslandEntries[i];
                if (e != null && e.id > 0) claimedSideIslandIds.Add(e.id);
            }
        }
        unlockedTitleIds = ToIdSet(unlockedTitleEntries);
        unlockedFrameIds = ToIdSet(unlockedFrameEntries);
        unlockedSkinIds = ToIdSet(unlockedSkinEntries);
        craftedFragmentRecipes = ToIdSet(craftedFragmentRecipeEntries);
        mileageShopBought = new Dictionary<string, int>();
        for (int i = 0; i < mileageShopBuyEntries.Count; i++)
        {
            var e = mileageShopBuyEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            mileageShopBought[e.id] = e.value;
        }
        mercGrowItems = new Dictionary<string, int>();
        if (mercGrowItemEntries != null)
        {
            for (int i = 0; i < mercGrowItemEntries.Count; i++)
            {
                var e = mercGrowItemEntries[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                mercGrowItems[e.id] = e.value;
            }
        }

        // 【2026-11-22 城镇入口 V1】大地图冷却重建：旧存档没有这两个列表 → 空字典 = 全部可派，兼容
        slgPointCd = new Dictionary<string, int>();
        if (slgPointCdEntries != null)
            for (int i = 0; i < slgPointCdEntries.Count; i++)
            {
                var e = slgPointCdEntries[i];
                if (e != null && !string.IsNullOrEmpty(e.id)) slgPointCd[e.id] = e.value;
            }

        // 【2026-10-22 施工单 T7】局外星重建：旧存档没有 mercOutStarEntries → 空字典（下面统一给 1 星初始档）
        mercOutStars = new Dictionary<string, int>();
        if (mercOutStarEntries != null)
        {
            for (int i = 0; i < mercOutStarEntries.Count; i++)
            {
                var e = mercOutStarEntries[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                mercOutStars[e.id] = Math.Max(0, e.value);
            }
        }
        // 【2026-11-30 主人拍板】老档 0~3 星整体 +1 平移到 1~4 星（升星次数不变，战力相应 +15% 一档）。
        // 一次性：标记随存档落盘，新档空表也置位，绝不二次 +1。
        if (!mercOutStarV2Migrated)
        {
            var starKeys = new List<string>(mercOutStars.Keys);
            for (int i = 0; i < starKeys.Count; i++)
                mercOutStars[starKeys[i]] = Math.Max(1, mercOutStars[starKeys[i]] + 1);
            mercOutStarV2Migrated = true;
        }

        // 【2026-11-26】佣兵等级重建：旧存档没有这个列表 → 空字典 = 等回落历史等级，兼容
        mercLevels = new Dictionary<string, int>();
        if (mercLevelEntries != null)
        {
            for (int i = 0; i < mercLevelEntries.Count; i++)
            {
                var e = mercLevelEntries[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                mercLevels[e.id] = Math.Max(1, e.value);
            }
        }
        // 【2026-11-28】佣兵战斗经验重建：旧存档没有这个列表 → 空字典 = 全员 0 经验，兼容
        mercExp = new Dictionary<string, int>();
        if (mercExpEntries != null)
        {
            for (int i = 0; i < mercExpEntries.Count; i++)
            {
                var e = mercExpEntries[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                mercExp[e.id] = Math.Max(0, e.value);
            }
        }
        // 【2026-10-26 信任交流】信任重建：从 entries 灌回字典（旧存档无列表 → 空字典 = 全员 0，兼容）
        mercTrust = new Dictionary<string, int>();
        if (mercTrustEntries != null)
        {
            for (int i = 0; i < mercTrustEntries.Count; i++)
            {
                var e = mercTrustEntries[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                mercTrust[e.id] = Math.Max(0, e.value);
            }
        }

        // 【2026-10-26 佣兵好感】旧存档无列表 → 空集合/空字典 = 没聊过/没礼物/没通关，兼容
        favorTalkedEntries ??= new List<StringIdEntry>();
        favorGiftEntries ??= new List<StringIntEntry>();
        favorBondClearedEntries ??= new List<StringIdEntry>();
        favorTalkedToday = ToIdSet(favorTalkedEntries);
        if (favorTalkDayKey != TrustTodayKey().ToString()) favorTalkedToday.Clear();   // 跨天：已聊槽位清零（日键为 yyyyMMdd 字符串）
        favorGifts = new Dictionary<string, int>();
        for (int i = 0; i < favorGiftEntries.Count; i++)
        {
            var e = favorGiftEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            favorGifts[e.id] = Math.Max(0, e.value);
        }
        favorBondClearedIds = ToIdSet(favorBondClearedEntries);

        // 【2026-10-23 施工单 T3】局外养成等级重建：从 entries 灌回字典（旧存档无列表 → 空字典 = 全员 Lv1，兼容）
        mercGrow = new Dictionary<string, MercGrowEntry>();
        if (mercGrowEntries != null)
        {
            for (int i = 0; i < mercGrowEntries.Count; i++)
            {
                var e = mercGrowEntries[i];
                if (e == null || string.IsNullOrEmpty(e.hireId)) continue;
                if (e.level < 1) e.level = 1;               // 脏数据兜底：等级至少 1
                if (e.lastRolled < -1 || e.lastRolled > 2) e.lastRolled = -1;
                mercGrow[e.hireId] = e;
            }
        }

        // 【2026-10-23 合并方案】支线岛通关集合重建：从 entries 灌回 HashSet（旧存档无列表 → 空集合，兼容）
        clearedSideIslandIds = new HashSet<int>();
        if (clearedSideIslandEntries != null)
        {
            for (int i = 0; i < clearedSideIslandEntries.Count; i++)
            {
                var e = clearedSideIslandEntries[i];
                if (e != null && e.id > 0) clearedSideIslandIds.Add(e.id);
            }
        }
        // 【2026-10-23 主人拍板「8岛全通」】旧存档在 hasClearedAllSideIslands 字段出现前就已 8 岛全通 → 灌回时补判
        if (!hasClearedAllSideIslands && clearedSideIslandIds.Count >= SideIslandDefs.Count)
            hasClearedAllSideIslands = true;

        // 【2026-10-26】支线岛指引已播集合重建：从 entries 灌回 HashSet（旧存档无列表 → 空集合，兼容）
        sideIslandGuideIds = new HashSet<int>();
        if (sideIslandGuideEntries != null)
        {
            for (int i = 0; i < sideIslandGuideEntries.Count; i++)
            {
                var ge = sideIslandGuideEntries[i];
                if (ge != null && ge.id > 0) sideIslandGuideIds.Add(ge.id);
            }
        }

        // 【2026-10-23 终章追查线】追查关通关集合重建（旧存档无列表 → 空集合，兼容）
        finaleClearedIds = new HashSet<int>();
        if (finaleClearedEntries != null)
        {
            for (int i = 0; i < finaleClearedEntries.Count; i++)
            {
                var e = finaleClearedEntries[i];
                if (e != null && e.id > 0) finaleClearedIds.Add(e.id);
            }
        }

        townBagItems = new Dictionary<string, int>();
        if (townBagItemEntries != null)
        {
            for (int i = 0; i < townBagItemEntries.Count; i++)
            {
                var e = townBagItemEntries[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                townBagItems[e.id] = e.value;
            }
        }

        logAchProgress = new Dictionary<string, int>();
        for (int i = 0; i < logAchProgressEntries.Count; i++)
        {
            var e = logAchProgressEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            logAchProgress[e.id] = e.value;
        }

        MigrateChapterSets();   // 【2026-11-05】集合启动初始化 = 只按落盘镜像重建，不重算、不补写、无老档兼容
        // 【2026-10-29 主人拍板】支线岛改为「通关门槛到了才开放」：若门槛未到却已派定支线岛
        // （旧档 / 2026-10-26「引导完成即派」口径遗留），清掉重派——避免一进游戏就显示支线；
        // 等门槛到了由 EnsureForkRoll 重新随机派定。（2026-11-27 起门槛 = 通关第 6 关）
        // 【2026-11-17 主人拍板「支线后挪」；2026-11-27 门槛重排】对齐 FeatureUnlock.SideIslandOpen（现= 通关第 6 关）。
        // 🔴 原写法 `DerivedGrandProgressFromClearedStages(1) < 10` 恒为真（该函数返回篇内「大关数」，路线 B 每章仅 1 座大关，
        //    最大值 1），会把 branchRoll 每次读档都清零、支线岛永远派不出来 —— 2026-11-27 一并修正为走唯一真源。
        if (!FeatureUnlock.SideIslandOpen(this)) { branchRoll1 = 0; branchRoll2 = 0; }
        MigrateMercScrolls();
        if (unlockedMercIds.Count == 0)
            SeedDefaultUnlockedMercs();
        // 【2026-10-13 主人拍板】塔克补发 + 抽奖池播种：老档第一次进新版也走（幂等，配过池子的不打扰）
        SeedDrawPoolIfEmpty();
    }

    static List<IntIdEntry> FromIntIdSet(HashSet<int> set)
    {
        var list = new List<IntIdEntry>(set != null ? set.Count : 0);
        if (set == null) return list;
        foreach (int id in set)
            list.Add(new IntIdEntry { id = id });
        return list;
    }

    static HashSet<string> ToIdSet(List<StringIdEntry> list)
    {
        var set = new HashSet<string>();
        if (list == null) return set;
        for (int i = 0; i < list.Count; i++)
        {
            var e = list[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            set.Add(e.id);
        }
        return set;
    }

    /// <summary>带序版 ToIdSet：雇佣队列专用（2026-10-20 主人拍板），按落盘顺序还原，去空去重。</summary>
    static List<string> ToIdList(List<StringIdEntry> list)
    {
        var l = new List<string>();
        if (list == null) return l;
        for (int i = 0; i < list.Count; i++)
        {
            var e = list[i];
            if (e == null || string.IsNullOrEmpty(e.id) || l.Contains(e.id)) continue;
            l.Add(e.id);
        }
        return l;
    }

    /// <summary>
    /// 【2026-12-31 进度被清事故】域重载丢状态检测：Play 中改脚本触发重编译 → Unity 域重载 +
    /// 序列化备份恢复，SaveData 的 [NonSerialized] 运行时集合（talents / clearedStages / unlockedSkills …）
    /// 只会得到字段初始化的空集合，而落盘镜像清单（talentEntries / clearedStageEntries / …）仍是重载前的数据。
    /// 此时若直接 Save()，SyncListsFromRuntime() 会用空集合把所有镜像清单写空 → 天赋、通关、解锁全部清盘。
    /// 判定：任一核心运行时集合为 null，或「镜像清单有数据但全部核心运行时集合为空」即为状态已丢。
    /// 正常流程（Load 后 SyncRuntimeFromLists）两边必然一致；游戏内改数据只动运行时集合、镜像等 Save 刷新，
    /// 不会出现镜像非空而运行时集合齐空。
    /// </summary>
    public bool RuntimeCollectionsLost()
    {
        if (talents == null || clearedStages == null || unlockedSkills == null
            || unlockedLegendaryWeapons == null || shopPurchases == null)
            return true;
        if (talents.Count > 0 || clearedStages.Count > 0 || unlockedSkills.Count > 0
            || unlockedLegendaryWeapons.Count > 0 || shopPurchases.Count > 0)
            return false;
        return (talentEntries != null && talentEntries.Count > 0)
            || (clearedStageEntries != null && clearedStageEntries.Count > 0)
            || (unlockedSkillEntries != null && unlockedSkillEntries.Count > 0)
            || (unlockedLegendaryWeaponEntries != null && unlockedLegendaryWeaponEntries.Count > 0)
            || (shopPurchaseEntries != null && shopPurchaseEntries.Count > 0);
    }

    /// <summary>写入 JSON 前调用：运行时 Dictionary/HashSet → List。</summary>
    public void SyncListsFromRuntime()
    {
        talents ??= new Dictionary<string, int>();
        unlockedLegendaryWeapons ??= new HashSet<string>();
        unlockedSkills ??= new HashSet<string>();
        shopPurchases ??= new Dictionary<string, int>();
        achievementProgress ??= new Dictionary<string, int>();
        completedAchievements ??= new HashSet<string>();
        claimedMilestoneIds ??= new HashSet<int>();
        seenMonsterIds ??= new HashSet<string>();
        viewedMonsterIds ??= new HashSet<string>();
        seenMercIds ??= new HashSet<string>();
        viewedMercIds ??= new HashSet<string>();
        unlockedMercIds ??= new HashSet<string>();
        mercDrawPool ??= new List<string>();
        clearedChapterIds ??= new HashSet<int>();
        seenAffixMonsterIds ??= new HashSet<string>();
        seenAffixKinds ??= new HashSet<string>();
        claimedCodexRewardIds ??= new HashSet<string>();
        defeatedMonsterIds ??= new HashSet<string>();
        claimedLogMileageLevels ??= new HashSet<int>();
        logMileageGrantedKeys ??= new HashSet<string>();
        unlockedWorldIds ??= new HashSet<string>();
        completedMainIds ??= new HashSet<string>();
        completedSideIds ??= new HashSet<string>();
        logFragments ??= new Dictionary<string, int>();
        completedLogAchIds ??= new HashSet<string>();
        claimedLogAchIds ??= new HashSet<string>();
        logAchProgress ??= new Dictionary<string, int>();
        unlockedTitleIds ??= new HashSet<string>();
        unlockedFrameIds ??= new HashSet<string>();
        unlockedSkinIds ??= new HashSet<string>();
        craftedFragmentRecipes ??= new HashSet<string>();
        mileageShopBought ??= new Dictionary<string, int>();
        mainQuestDone ??= new HashSet<string>();
        mainQuestCnt ??= new Dictionary<string, int>();
        mainQuestBase ??= new Dictionary<string, int>();

        talentEntries = new List<StringIntEntry>(talents.Count);
        foreach (var kv in talents)
            talentEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        unlockedLegendaryWeaponEntries = new List<StringIdEntry>(unlockedLegendaryWeapons.Count);
        foreach (string id in unlockedLegendaryWeapons)
            unlockedLegendaryWeaponEntries.Add(new StringIdEntry { id = id });

        unlockedSkillEntries = new List<StringIdEntry>(unlockedSkills.Count);
        foreach (string id in unlockedSkills)
            unlockedSkillEntries.Add(new StringIdEntry { id = id });

        // 【2026-12-13】上阵技能镜像（保序 → 直接照运行时列表顺序写）
        carriedSkillEntries = new List<StringIdEntry>(carriedSkills != null ? carriedSkills.Count : 0);
        if (carriedSkills != null)
        {
            for (int i = 0; i < carriedSkills.Count; i++)
                if (!string.IsNullOrEmpty(carriedSkills[i]))
                    carriedSkillEntries.Add(new StringIdEntry { id = carriedSkills[i] });
        }

        shopPurchaseEntries = new List<StringIntEntry>(shopPurchases.Count);
        foreach (var kv in shopPurchases)
            shopPurchaseEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        skillFragmentEntries = new List<StringIntEntry>(skillFragments.Count);
        foreach (var kv in skillFragments)
            skillFragmentEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        loginFlagEntries = new List<StringIntEntry>(loginFlags.Count);
        foreach (var kv in loginFlags)
            loginFlagEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        taskRewardClaimEntries = new List<StringIntEntry>(taskRewardClaimDay != null ? taskRewardClaimDay.Count : 0);
        if (taskRewardClaimDay != null)
            foreach (var kv in taskRewardClaimDay)
                taskRewardClaimEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        achievementProgressEntries = new List<StringIntEntry>(achievementProgress.Count);
        foreach (var kv in achievementProgress)
            achievementProgressEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        completedAchievementEntries = new List<StringIdEntry>(completedAchievements.Count);
        foreach (string id in completedAchievements)
            completedAchievementEntries.Add(new StringIdEntry { id = id });

        claimedMilestoneEntries = new List<IntIdEntry>(claimedMilestoneIds.Count);
        foreach (int id in claimedMilestoneIds)
            claimedMilestoneEntries.Add(new IntIdEntry { id = id });

        seenMonsterEntries = FromIdSet(seenMonsterIds);
        viewedMonsterEntries = FromIdSet(viewedMonsterIds);
        seenAffixMonsterEntries = FromIdSet(seenAffixMonsterIds);   // 【2026-11-03】词条怪提示已读镜像
        seenAffixKindEntries = FromIdSet(seenAffixKinds);   // 【2026-11-12】词条种类提示已读镜像
        seenMercEntries = FromIdSet(seenMercIds);
        viewedMercEntries = FromIdSet(viewedMercIds);
        unlockedMercEntries = FromIdSet(unlockedMercIds);
        mercDrawPoolEntries = FromIdList(mercDrawPool);
        clearedChapterEntries = FromIntIdSet(clearedChapterIds);            // ① 已解锁镜像
        trulyClearedChapterEntries = FromIntIdSet(trulyClearedChapterIds);  // ② 真通关镜像（2026-11-05 两套集合）
        clearedSideIslandEntries = FromIntIdSet(clearedSideIslandIds);   // 【2026-10-23 合并方案】岛存档双写
        sideIslandGuideEntries = FromIntIdSet(sideIslandGuideIds);       // 【2026-10-26】支线岛指引已播双写
        finaleClearedEntries = FromIntIdSet(finaleClearedIds);           // 【2026-10-23 终章追查线】双写
        claimedCodexRewardEntries = FromIdSet(claimedCodexRewardIds);
        defeatedMonsterEntries = FromIdSet(defeatedMonsterIds);
        unlockedWorldEntries = FromIdSet(unlockedWorldIds);
        completedMainEntries = FromIdSet(completedMainIds);
        completedSideEntries = FromIdSet(completedSideIds);
        seenClueEntries = FromIdSet(seenClueIds);
        seenEndingEntries = FromIdSet(seenEndingIds);
        intruderStorySeenEntries = FromIdSet(intruderStorySeenKeys);   // 【批次4 T8】乱入/救场剧情已读镜像（双写口径，同 seenClue/seenEnding）
        logMileageGrantEntries = FromIdSet(logMileageGrantedKeys);

        claimedLogMileageLevelEntries = new List<IntIdEntry>(claimedLogMileageLevels.Count);
        foreach (int id in claimedLogMileageLevels)
            claimedLogMileageLevelEntries.Add(new IntIdEntry { id = id });

        logFragmentEntries = new List<StringIntEntry>(logFragments.Count);
        foreach (var kv in logFragments)
            logFragmentEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        clearedStageEntries = FromIdSet(clearedStages);
        chestClaimedStageEntries = FromIdSet(chestClaimedStages);
        clearedChapterDiffEntries = FromIdSet(clearedChapterDiffKeys);
        // 【2026-11-05 难度进度落盘（评审必修）】难度关卡真源也必须镜像回序列化字段，否则
        // 难度通关只存在运行时 HashSet，存档 → 重启后难度进度会丢。
        clearedStageDiffEntries = FromIdSet(clearedStageDiffKeys);

        mainQuestDoneEntries = FromIdSet(mainQuestDone);

        mainQuestCntEntries = new List<StringIntEntry>(mainQuestCnt.Count);
        foreach (var kv in mainQuestCnt)
            mainQuestCntEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        mainQuestBaseEntries = new List<StringIntEntry>(mainQuestBase.Count);
        foreach (var kv in mainQuestBase)
            mainQuestBaseEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        completedLogAchEntries = FromIdSet(completedLogAchIds);
        claimedLogAchEntries = FromIdSet(claimedLogAchIds);
        claimedMainQuestEntries = FromIdSet(claimedMainQuestIds);
        claimedSideIslandEntries = FromIntIdSet(claimedSideIslandIds);
        unlockedTitleEntries = FromIdSet(unlockedTitleIds);
        unlockedFrameEntries = FromIdSet(unlockedFrameIds);
        unlockedSkinEntries = FromIdSet(unlockedSkinIds);
        craftedFragmentRecipeEntries = FromIdSet(craftedFragmentRecipes);
        mileageShopBuyEntries = new List<StringIntEntry>(mileageShopBought.Count);
        foreach (var kv in mileageShopBought)
            mileageShopBuyEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
        logAchProgressEntries = new List<StringIntEntry>(logAchProgress.Count);
        foreach (var kv in logAchProgress)
            logAchProgressEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        mercGrowItemEntries = new List<StringIntEntry>(mercGrowItems.Count);
        foreach (var kv in mercGrowItems)
            mercGrowItemEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        // 【2026-11-22 城镇入口 V1】大地图冷却镜像落盘（字典 → entries）
        slgPointCd ??= new Dictionary<string, int>();
        slgPointCdEntries = new List<StringIntEntry>(slgPointCd.Count);
        foreach (var kv in slgPointCd)
            slgPointCdEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        // 【2026-10-22 施工单 T7】局外星镜像落盘
        mercOutStars ??= new Dictionary<string, int>();
        mercOutStarEntries = new List<StringIntEntry>(mercOutStars.Count);
        foreach (var kv in mercOutStars)
            mercOutStarEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        // 【2026-11-26】佣兵等级镜像落盘（字典 → entries）
        mercLevels ??= new Dictionary<string, int>();
        mercLevelEntries = new List<StringIntEntry>(mercLevels.Count);
        foreach (var kv in mercLevels)
            mercLevelEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
        // 【2026-11-28】佣兵战斗经验镜像落盘（字典 → entries）
        mercExp ??= new Dictionary<string, int>();
        mercExpEntries = new List<StringIntEntry>(mercExp.Count);
        foreach (var kv in mercExp)
            mercExpEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
        // 【2026-10-26 信任交流】信任镜像落盘（字典 → entries）
        mercTrust ??= new Dictionary<string, int>();
        mercTrustEntries = new List<StringIntEntry>(mercTrust.Count);
        foreach (var kv in mercTrust)
            mercTrustEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });

        // 【2026-10-26 佣兵好感】镜像落盘（HashSet/字典 → entries）
        favorTalkedToday ??= new HashSet<string>();
        favorTalkedEntries = FromIdSet(favorTalkedToday);
        favorGifts ??= new Dictionary<string, int>();
        favorGiftEntries = new List<StringIntEntry>(favorGifts.Count);
        foreach (var kv in favorGifts)
            favorGiftEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
        favorBondClearedIds ??= new HashSet<string>();
        favorBondClearedEntries = FromIdSet(favorBondClearedIds);

        // 【2026-10-23 施工单 T3】局外养成等级镜像落盘（字典 → entries）
        mercGrow ??= new Dictionary<string, MercGrowEntry>();
        mercGrowEntries = new List<MercGrowEntry>(mercGrow.Count);
        foreach (var kv in mercGrow)
        {
            if (kv.Value == null) continue;
            mercGrowEntries.Add(kv.Value);
        }

        townBagItemEntries = new List<StringIntEntry>(townBagItems.Count);
        foreach (var kv in townBagItems)
            townBagItemEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
    }

    static List<StringIdEntry> FromIdSet(HashSet<string> set)
    {
        var list = new List<StringIdEntry>(set != null ? set.Count : 0);
        if (set == null) return list;
        foreach (string id in set)
            list.Add(new StringIdEntry { id = id });
        return list;
    }

    /// <summary>带序版 FromIdSet：雇佣队列专用（2026-10-20 主人拍板），直接按列表顺序落盘，玩家上架顺序不丢。</summary>
    static List<StringIdEntry> FromIdList(List<string> ids)
    {
        var list = new List<StringIdEntry>(ids != null ? ids.Count : 0);
        if (ids == null) return list;
        for (int i = 0; i < ids.Count; i++)
            list.Add(new StringIdEntry { id = ids[i] });
        return list;
    }
}
