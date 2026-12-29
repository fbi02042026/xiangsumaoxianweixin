using System;
using System.Collections.Generic;

/// <summary>
/// SaveData 章节进度 / 剧情与词条已读（2026-12-29 从 SaveData.cs 纯位移拆出，内容原样未改）。
/// 大关进度、章节真假通关判定、难度进度、老档迁移。
/// </summary>
public partial class SaveData
{
    /// <summary>该乱入/救场剧情是否已看过（key=eventId；老档无记录 = 未看，兼容）。</summary>
    public bool HasIntruderStorySeen(string key)
        => !string.IsNullOrEmpty(key) && intruderStorySeenKeys != null && intruderStorySeenKeys.Contains(key);

    /// <summary>标记该乱入/救场剧情已看过（开播即记，跳过也算看过；防多周目重播同一段）。</summary>
    public void MarkIntruderStorySeen(string key)
    {
        if (string.IsNullOrEmpty(key)) return;
        intruderStorySeenKeys ??= new HashSet<string>();
        intruderStorySeenKeys.Add(key);
    }

    /// <summary>该篇已通关大关数（钳到 0..GrandCountOf）。</summary>
    public int GrandClearedCount(int chapter)
    {
        if (chapter <= 0) return 0;
        // 【2026-11-05 主人拍板】grandProgress 降级为**纯显示缓存**：每次读都从真源 clearedStages 重算，
        // 绝不把 grandProgress 里的旧值当行为判据（旧迁移/跳关/历史 bug 都可能把它写脏）。
        return DerivedGrandProgressFromClearedStages(chapter);
    }

    /// <summary>该篇当前应打第几座大关（1 起；整篇已通关 → 回 1，重打从第一座开始）。</summary>
    public int CurrentGrand(int chapter)
    {
        int total = ActProgressionDefs.GrandCountOf(chapter);
        int cleared = GrandClearedCount(chapter);
        if (total > 0 && cleared >= total) return 1;   // 整篇通关 → 重打从第 1 座（与旧「整章通关重打从 1-1」同口径）
        return ClampInt(cleared + 1, 1, total < 1 ? 1 : total);
    }

    /// <summary>标记该篇某座大关已通关（幂等，取最大值，不回退）。</summary>
    public void MarkGrandCleared(int chapter, int grand)
    {
        if (chapter <= 0 || grand <= 0) return;
        EnsureGrandProgress();
        int i = chapter - 1;
        if (i < 0 || i >= grandProgress.Count) return;
        int total = ActProgressionDefs.GrandCountOf(chapter);
        int v = ClampInt(grand, 0, total);
        if (v <= grandProgress[i]) return;
        grandProgress[i] = v;
    }

    /// <summary>该篇小关总数（= ActProgressionDefs.StageCountOf，进度/UI 共用）。</summary>
    public int ChapterSubTotal(int chapter) => ActProgressionDefs.StageCountOf(ClampInt(chapter, 1, ActProgressionDefs.ActCount));

    /// <summary>本文件不引 UnityEngine，整数钳制自带一个（避免为一个 Mathf 拉整包依赖）。</summary>
    static int ClampInt(int v, int min, int max)
    {
        if (v < min) return min;
        if (v > max) return max;
        return v;
    }

    /// <summary>补齐 grandProgress 到 8 项（老档/新档统一入口，幂等）。</summary>
    public void EnsureGrandProgress()
    {
        grandProgress ??= new List<int>();
        while (grandProgress.Count < ActProgressionDefs.ActCount) grandProgress.Add(0);
    }

    // === 词条怪首次登场提示已读（2026-11-03 主人拍板，读写只走这两个出口）===
    /// <summary>该表定词条怪的左缘提示弹窗是否已看过并确认（看过 → 永久不再提示）。</summary>
    public bool HasSeenAffixMonster(string monsterId)
    {
        if (string.IsNullOrEmpty(monsterId)) return false;
        seenAffixMonsterIds ??= new HashSet<string>();
        return seenAffixMonsterIds.Contains(monsterId);
    }

    /// <summary>标记该词条怪提示已读（幂等；落盘由调用方随后 SaveSystem.Instance.Save() 负责）。</summary>
    public void MarkAffixMonsterSeen(string monsterId)
    {
        if (string.IsNullOrEmpty(monsterId)) return;
        seenAffixMonsterIds ??= new HashSet<string>();
        if (!seenAffixMonsterIds.Add(monsterId)) return;
        seenAffixMonsterEntries ??= new List<StringIdEntry>();
        seenAffixMonsterEntries.Add(new StringIdEntry { id = monsterId });
    }

    // === 词条种类首次登场提示已读（2026-11-12 主人拍板：已读粒度从怪物 id 改为词条种类；旧字段保留不删、旧存档已读记录不迁移）===
    /// <summary>该词条种类的左缘提示弹窗是否已看过（看过 -> 所有带该词条的怪都不再提示）。</summary>
    public bool HasSeenAffixKind(MonsterAffixId id)
    {
        seenAffixKinds ??= new HashSet<string>();
        return seenAffixKinds.Contains(id.ToString());
    }

    /// <summary>标记该词条种类提示已读（幂等；落盘由调用方随后 SaveSystem.Instance.Save() 负责）。</summary>
    public void MarkAffixKindSeen(MonsterAffixId id)
    {
        string key = id.ToString();
        seenAffixKinds ??= new HashSet<string>();
        if (!seenAffixKinds.Add(key)) return;
        seenAffixKindEntries ??= new List<StringIdEntry>();
        seenAffixKindEntries.Add(new StringIdEntry { id = key });
    }

    /// <summary>
    /// 【2026-11-05 主人拍板「老档不再兼容」】章节集合启动初始化（幂等，无兼容分支）：
    /// 运行时集合（HashSet）是 [NonSerialized]，JsonUtility 载入后为空 —— 这里**只按落盘镜像重建**，
    /// 不重算、不补写、不告警。真通关的严格判定由 <see cref="HasTrulyClearedChapter"/> 实时从
    /// clearedStages 推导（<see cref="ChapterSubsAllCleared"/>），不依赖历史存档内容。
    /// </summary>
    public void MigrateChapterSets()
    {
        // 已解锁：只从落盘镜像重建（只增不减的语义由写入端 MarkChapterCleared 保证）
        clearedChapterIds ??= new HashSet<int>();
        clearedChapterIds.Clear();
        if (clearedChapterEntries != null)
            for (int i = 0; i < clearedChapterEntries.Count; i++)
            {
                var e = clearedChapterEntries[i];
                if (e != null && e.id > 0) clearedChapterIds.Add(e.id);
            }

        // 真通关：同样只从镜像重建（写入端只在整篇小关全清时写）
        trulyClearedChapterIds ??= new HashSet<int>();
        trulyClearedChapterIds.Clear();
        if (trulyClearedChapterEntries != null)
            for (int i = 0; i < trulyClearedChapterEntries.Count; i++)
            {
                var e = trulyClearedChapterEntries[i];
                if (e != null && e.id > 0) trulyClearedChapterIds.Add(e.id);
            }

        // 难度侧（单套通关记录）：只重建运行时集合
        MigrateChapterDiffSets();

        // 大关进度纯显示缓存：每次从真源重算（不参与任何行为判据，见 GrandClearedCount）
        MigrateGrandProgress();
    }

    /// <summary>
    /// 【2026-11-05 难度定位收窄为纯关卡玩法】难度侧只有**一套**集合：
    /// clearedChapterDiffKeys（键 "章_难度"）= 该难度已通关的章，由该难度真源
    /// clearedStageDiffKeys 严格推导后写入（整篇小关全清才算）。这里只重建运行时集合，不做兼容。
    /// </summary>
    public void MigrateChapterDiffSets()
    {
        clearedChapterDiffKeys ??= new HashSet<string>();
        clearedChapterDiffKeys.Clear();
        if (clearedChapterDiffEntries != null)
            for (int i = 0; i < clearedChapterDiffEntries.Count; i++)
            {
                var e = clearedChapterDiffEntries[i];
                if (e != null && !string.IsNullOrEmpty(e.id)) clearedChapterDiffKeys.Add(e.id);
            }

        clearedStageDiffKeys ??= new HashSet<string>();
        // 【2026-11-05 建议修】显式重建难度关真源，不再依赖 SyncRuntimeFromLists 的调用顺序：
        // 先清空再按落盘镜像重建，避免「先调本方法、后重建 keys」时拿到空集合/旧集合。
        clearedStageDiffKeys.Clear();
        if (clearedStageDiffEntries != null)
            for (int i = 0; i < clearedStageDiffEntries.Count; i++)
            {
                var e = clearedStageDiffEntries[i];
                if (e != null && !string.IsNullOrEmpty(e.id)) clearedStageDiffKeys.Add(e.id);
            }
    }

    /// <summary>
    /// 【2026-11-05】大关进度是**纯显示缓存**：启动时一律从真源 clearedStages 重算后落值，
    /// 运行时任何行为判据都不读它（见 GrandClearedCount 每次实时推导）。
    /// 老档不再做任何特殊处理（项目仍在测试期，存档可弃）。
    /// </summary>
    void MigrateGrandProgress()
    {
        EnsureGrandProgress();
        for (int ch = 1; ch <= ActProgressionDefs.ActCount; ch++)
        {
            int i = ch - 1;
            if (i < grandProgress.Count)
                grandProgress[i] = DerivedGrandProgressFromClearedStages(ch);
        }
    }

    /// <summary>
    /// 该章 clearedStages 是否覆盖全部小关 key（"章_0".."章_{StageCountOf-1}"）。
    /// 「整章真通关」的判据（2026-11-03 修坏标用）；空档/新档自然返回 false。
    /// </summary>
    public bool ChapterSubsAllCleared(int chapter)
    {
        if (chapter < 1 || chapter > ActProgressionDefs.ActCount) return false;
        if (clearedStages == null || clearedStages.Count == 0) return false;
        int total = ActProgressionDefs.StageCountOf(chapter);
        for (int s0 = 0; s0 < total; s0++)
            if (!clearedStages.Contains(chapter + "_" + s0)) return false;
        return true;
    }

    /// <summary>
    /// 按 clearedStages 推导该篇「已连续通关的大关数」（0 起）：从第 1 座大关起逐座检查小关 key 是否齐全，
    /// 遇到第一座不齐的即停（与 UI/进本「第一个未通关」同口径，跳关留下的洞天然截断）。
    /// 旧 10 关制老档（key 0~9）在第 1 篇推导出 2（前两座大关），主人 2026-11-03 确认按此续打。
    /// </summary>
    public int DerivedGrandProgressFromClearedStages(int chapter)
    {
        if (chapter < 1 || chapter > ActProgressionDefs.ActCount) return 0;
        if (clearedStages == null || clearedStages.Count == 0) return 0;
        int subs = ActProgressionDefs.SubsPerGrandOf(chapter);
        int grandTotal = ActProgressionDefs.GrandCountOf(chapter);
        int grans = 0;
        for (int g = 0; g < grandTotal; g++)
        {
            bool full = true;
            for (int s = 0; s < subs; s++)
            {
                if (!clearedStages.Contains(chapter + "_" + (g * subs + s))) { full = false; break; }
            }
            if (!full) break;
            grans++;
        }
        return grans;
    }

    // ──────────────────────────────────────────────────────────
    // 【2026-11-05 难度隔离】难度进度**唯一一组出口**（其他位置禁止直接读集合字段）
    //
    // 真源（可写，只增不减）：
    //   · clearedStageDiffKeys —— 键 "难度_篇_篇内小关0基"，由 GrantTalentForStageFirstClear(difficulty>0) 写
    //     （落盘镜像 clearedStageDiffEntries 由 SyncListsFromRuntime 镜像）。
    // 派生镜像（由真源推导，写入端可维护，**读取端一律走下面的出口，不得直查字段**）：
    //   · clearedChapterDiffKeys —— 键 "章_难度"，由 RefreshChapterTruthAtDiff 在整篇小关全清时补，只增不减。
    //
    // 四个出口（难度侧调用方只准用这四个）：
    //   ① 难度关       → HasStageClearedAtDiff(chapter, stage0, diff)
    //   ② 难度大关     → DerivedGrandProgressFromClearedStagesAtDiff(chapter, diff)
    //   ③ 难度真通关   → HasTrulyClearedChapterAtDiff(chapter, diff)
    //   ④ 难度可选篇   → ChapterRouteTable.AvailableChaptersAtDiff(diff, data)
    // 🔴 禁止在 UI / Manager 里写 clearedStageDiffKeys.Contains(...) 或 clearedChapterDiffKeys.Contains(...)；
    //    🔴 禁止读普通 clearedStages / clearedChapterIds / chapterClearCounts / maxUnlockedChapter 来推难度进度。
    // ──────────────────────────────────────────────────────────

    /// <summary>指定难度下该篇是否小关全清（difficulty ≤ 0 走普通真源）。</summary>
    public bool ChapterSubsAllClearedAtDiff(int chapter, int difficulty)
    {
        if (difficulty <= 0) return ChapterSubsAllCleared(chapter);
        if (chapter < 1 || chapter > ActProgressionDefs.ActCount) return false;
        if (clearedStageDiffKeys == null || clearedStageDiffKeys.Count == 0) return false;
        int total = ActProgressionDefs.StageCountOf(chapter);
        for (int s0 = 0; s0 < total; s0++)
            if (!HasStageClearedAtDiff(chapter, s0, difficulty)) return false;
        return true;
    }

    /// <summary>指定难度下该篇已连续通关的大关数（0 起；与普通口径同算法）。</summary>
    public int DerivedGrandProgressFromClearedStagesAtDiff(int chapter, int difficulty)
    {
        if (difficulty <= 0) return DerivedGrandProgressFromClearedStages(chapter);
        if (chapter < 1 || chapter > ActProgressionDefs.ActCount) return 0;
        if (clearedStageDiffKeys == null || clearedStageDiffKeys.Count == 0) return 0;
        int subs = ActProgressionDefs.SubsPerGrandOf(chapter);
        int grandTotal = ActProgressionDefs.GrandCountOf(chapter);
        int grans = 0;
        for (int g = 0; g < grandTotal; g++)
        {
            bool full = true;
            for (int s = 0; s < subs; s++)
            {
                if (!HasStageClearedAtDiff(chapter, g * subs + s, difficulty)) { full = false; break; }
            }
            if (!full) break;
            grans++;
        }
        return grans;
    }

    /// <summary>指定难度下该篇是否有任一通关记录（用于「已到达该篇」展示与提前保护）。</summary>
    public bool HasAnyStageInChapterAtDiff(int chapter, int difficulty)
    {
        if (difficulty <= 0) return HasAnyStageInChapter(chapter);
        if (clearedStageDiffKeys == null || clearedStageDiffKeys.Count == 0) return false;
        int total = ActProgressionDefs.StageCountOf(chapter);
        for (int s0 = 0; s0 < total; s0++)
            if (HasStageClearedAtDiff(chapter, s0, difficulty)) return true;
        return false;
    }

    /// <summary>指定难度下已开打过的最高篇（1..ActCount；无记录返回 1）。</summary>
    public int FurthestProgressChapterAtDiff(int difficulty)
    {
        if (difficulty <= 0) return FurthestProgressChapter();
        for (int ch = ActProgressionDefs.ActCount; ch >= 1; ch--)
            if (HasAnyStageInChapterAtDiff(ch, difficulty)) return ch;
        return 1;
    }

    /// <summary>
    /// 【2026-11-05 难度隔离】指定难度下的**真通关**（进度推进判据）：
    /// · 该难度通关记录（整篇小关全清时由 RefreshChapterTruthAtDiff 写入，只增不减）
    /// · 或该难度小关全清（每次实时从真源 clearedStageDiffKeys 推导，集合脏了也不会判错）
    /// 🔴 绝不读普通难度数据 —— 困难通关不会让普通进度前进，反之亦然。
    /// </summary>
    public bool HasTrulyClearedChapterAtDiff(int chapter, int difficulty)
    {
        if (difficulty <= 0) return HasTrulyClearedChapter(chapter);
        if (chapter <= 0 || chapter > ActProgressionDefs.ActCount) return false;
        if (clearedChapterDiffKeys != null && clearedChapterDiffKeys.Contains(chapter + "_" + difficulty))
            return true;
        return ChapterSubsAllClearedAtDiff(chapter, difficulty);
    }

    /// <summary>写入难度真源后重算该难度的已通关集合（幂等；只在真通关时补，绝不回退）。</summary>
    public void RefreshChapterTruthAtDiff(int chapter, int difficulty)
    {
        if (difficulty <= 0) { RefreshChapterTruth(chapter); return; }
        if (chapter <= 0 || chapter > ActProgressionDefs.ActCount) return;
        clearedChapterDiffKeys ??= new HashSet<string>();
        if (ChapterSubsAllClearedAtDiff(chapter, difficulty))
        {
            if (clearedChapterDiffKeys.Add(chapter + "_" + difficulty))
                clearedChapterDiffEntries = FromIdSet(clearedChapterDiffKeys);
        }
    }

    /// <summary>
    /// 【2026-11-05 两套集合拆分】仅普通难度调用：标记章节已解锁 + 若整篇真通关则记入「真通关」。
    /// 已解锁**只增不减、永久保留**；真通关严格按 clearedStages 判定（整篇小关全清）。
    /// 调用点必须已先把该关写进 clearedStages（本函数不负责写关卡记录）。
    /// 困难/噩梦走 <see cref="MarkChapterClearedAtDiff"/>（另一套真源，绝不写这里）。
    /// </summary>
    public void MarkChapterCleared(int chapter)
    {
        if (chapter <= 0) return;
        clearedChapterIds ??= new HashSet<int>();
        trulyClearedChapterIds ??= new HashSet<int>();
        bool changed = clearedChapterIds.Add(chapter);   // ① 准入：一旦解锁永不回退（clearedChapterIds = 已解锁集合）
        if (ChapterSubsAllCleared(chapter))
        {
            // ② 真通关：整篇小关全清才算（真源 clearedStages）
            if (trulyClearedChapterIds.Add(chapter)) changed = true;
        }
        if (changed)
        {
            clearedChapterEntries = FromIntIdSet(clearedChapterIds);
            trulyClearedChapterEntries = FromIntIdSet(trulyClearedChapterIds);
        }
        if (chapter >= 8)
        {
            chosenBranch = 0;
            // 【2026-10-23 主人拍板「支线 2 岛依次解锁」】NG+ 归零时两次派定记录一并清，重通第 1 章后重新派
            branchRoll1 = 0;
            branchRoll2 = 0;
        }
    }

    /// <summary>
    /// 【准入 / 展示唯一判据】该篇是否**已解锁**（一旦发生永久保留，绝不回退）。
    /// 章节能否进入、UI 是否显示已通关、天赋/裂隙/支线岛等门槛一律用本函数。
    /// 历史字段名 clearedChapterIds 沿用作已解锁集合（仅命名，不再做老档兼容）。
    /// </summary>
    public bool IsChapterUnlocked(int chapter)
        => clearedChapterIds != null && chapter > 0 && clearedChapterIds.Contains(chapter);

    /// <summary>
    /// 【兼容旧调用】== <see cref="IsChapterUnlocked"/>。全部现有调用点（准入 / 展示）语义保持不变，不会回退。
    /// 进度推进请用 <see cref="HasTrulyClearedChapter"/>。
    /// </summary>
    public bool HasClearedChapter(int chapter) => IsChapterUnlocked(chapter);

    /// <summary>
    /// 【进度推进唯一判据】该篇是否**真通关**：整篇小关全部通关（真源 clearedStages）。
    /// 不读任何缓存集合的旧值——集合里没有也会按真源实时判，脏数据不会让玩家前进/后退。
    /// </summary>
    public bool HasTrulyClearedChapter(int chapter)
    {
        if (chapter <= 0 || chapter > ActProgressionDefs.ActCount) return false;
        if (trulyClearedChapterIds != null && trulyClearedChapterIds.Contains(chapter)) return true;
        return ChapterSubsAllCleared(chapter);
    }

    /// <summary>已真通关的篇数（进度推进 / 统计用）。</summary>
    public int TrulyClearedChapterCount()
    {
        int n = 0;
        for (int ch = 1; ch <= ActProgressionDefs.ActCount; ch++)
            if (HasTrulyClearedChapter(ch)) n++;
        return n;
    }

    /// <summary>
    /// 【2026-11-05 真源】按 clearedStages 求玩家已开打过的最高篇（1..ActCount；一条记录都没有返回 1）。
    /// 冒险页 / 进本落位用它，彻底不依赖 UI 选中态与任何集合标签——误标也摆不回去。
    /// </summary>
    public int FurthestProgressChapter()
    {
        for (int ch = ActProgressionDefs.ActCount; ch >= 1; ch--)
            if (HasAnyStageInChapter(ch)) return ch;
        return 1;
    }

    /// <summary>clearedStages 里是否有该篇的任何通关记录（键格式 "篇_篇内小关下标"）。</summary>
    public bool HasAnyStageInChapter(int chapter)
    {
        if (clearedStages == null || clearedStages.Count == 0) return false;
        string prefix = chapter + "_";
        foreach (var key in clearedStages)
            if (key != null && key.StartsWith(prefix, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>从 clearedStages 重算某篇的「真通关 / 已解锁」并同步落盘镜像（幂等，只增不减）。</summary>
    public void RefreshChapterTruth(int chapter)
    {
        if (chapter <= 0 || chapter > ActProgressionDefs.ActCount) return;
        clearedChapterIds ??= new HashSet<int>();
        trulyClearedChapterIds ??= new HashSet<int>();
        bool changed = false;
        if (ChapterSubsAllCleared(chapter))
        {
            if (trulyClearedChapterIds.Add(chapter)) changed = true;
            if (clearedChapterIds.Add(chapter)) changed = true;   // 不变式：真通关 ⊂ 已解锁
        }
        if (changed)
        {
            clearedChapterEntries = FromIntIdSet(clearedChapterIds);
            trulyClearedChapterEntries = FromIntIdSet(trulyClearedChapterIds);
        }
    }

    /// <summary>
    /// 按难度记章节通关（2026-10-24 主人拍板「难度逐章解锁」）。difficulty 传 0（普通）直接忽略——
    /// 普通推进沿用 clearedChapterIds 旧口径，不双记账。
    /// </summary>
    public void MarkChapterClearedAtDiff(int chapter, int difficulty)
    {
        if (chapter <= 0 || difficulty <= 0) return;
        clearedChapterDiffKeys ??= new HashSet<string>();
        if (clearedChapterDiffKeys.Add(chapter + "_" + difficulty))
            clearedChapterDiffEntries = FromIdSet(clearedChapterDiffKeys);
        // 【2026-11-05 难度隔离】难度局不再走 MarkChapterCleared（那条会写普通集合），
        // 原先由它维护的 hardCleared 在这里保持同口径（语义：困难及以上通关第 8 章）。
        if (chapter >= 8 && difficulty >= 1) hardCleared = true;
    }

    /// <summary>该章是否在该难度下通关过（2026-10-24 难度逐章解锁用）。</summary>
    public bool HasClearedChapterAtDiff(int chapter, int difficulty)
    {
        if (chapter <= 0 || difficulty <= 0) return false;
        return clearedChapterDiffKeys != null && clearedChapterDiffKeys.Contains(chapter + "_" + difficulty);
    }

    // ── 支线岛存档（2026-10-23 合并方案，批 S1）──

    /// <summary>标记支线岛通关（岛 id 见 SideIslandDefs；幂等，重复标记无副作用）。双写 List + HashSet；
    /// 8 岛全通时置位 hasClearedAllSideIslands（跨洗牌轮持久，N3/N4 叙事分流判据）。</summary>
    public void MarkSideIslandCleared(int islandId)
    {
        if (islandId < 1 || islandId > SideIslandDefs.Count) return;
        if (clearedSideIslandIds == null) clearedSideIslandIds = new HashSet<int>();
        if (clearedSideIslandIds.Add(islandId))
        {
            clearedSideIslandEntries = FromIntIdSet(clearedSideIslandIds);
            if (clearedSideIslandIds.Count >= SideIslandDefs.Count)
                hasClearedAllSideIslands = true;
        }
    }

    /// <summary>该支线岛是否已通关（一次性打完锁；跨周目持久）。</summary>
    public bool HasClearedSideIsland(int islandId)
    {
        return clearedSideIslandIds != null && islandId > 0 && clearedSideIslandIds.Contains(islandId);
    }

    /// <summary>是否曾经 8 岛全通过（跨洗牌轮持久；N3/N4 叙事周目分流判据，2026-10-23 主人拍板「8岛全通」）。</summary>
    public bool HasClearedAllSideIslands()
    {
        return hasClearedAllSideIslands;
    }

    /// <summary>标记支线岛情报指引已播（2026-10-26；幂等，双写 List + HashSet）。</summary>
    public void MarkSideIslandGuideShown(int islandId)
    {
        if (islandId < 1 || islandId > SideIslandDefs.Count) return;
        if (sideIslandGuideIds == null) sideIslandGuideIds = new HashSet<int>();
        if (sideIslandGuideIds.Add(islandId))
            sideIslandGuideEntries = FromIntIdSet(sideIslandGuideIds);
    }

    /// <summary>该岛的情报指引是否已播过（每岛每次洗牌轮一次；ResetSideIslandClears 会清）。</summary>
    public bool HasShownSideIslandGuide(int islandId)
    {
        return sideIslandGuideIds != null && islandId > 0 && sideIslandGuideIds.Contains(islandId);
    }

    // ── 终章追查线（2026-10-23 主人拍板「最后一关后剧情二选一，选完再出几关进完整剧情」）──

    /// <summary>记录终关后分支选择（1=回家 2=追查真相）。幂等：只记第一次，之后不可改（同 endingChoice 口径）。</summary>
    public void MarkFinaleChoice(int choice)
    {
        if (choice < 1 || choice > 2) return;
        if (postFinalChoice == 0) postFinalChoice = choice;
    }

    /// <summary>标记追查关通关（关号 1..2 见 FinaleDefs；一次性打完锁，幂等双写）。</summary>
    public void MarkFinaleStageCleared(int stageId)
    {
        if (stageId < 1 || stageId > FinaleDefs.Count) return;
        if (finaleClearedIds == null) finaleClearedIds = new HashSet<int>();
        if (finaleClearedIds.Add(stageId))
            finaleClearedEntries = FromIntIdSet(finaleClearedIds);
    }

    /// <summary>该追查关是否已通关（一次性打完锁）。</summary>
    public bool HasClearedFinaleStage(int stageId)
    {
        return finaleClearedIds != null && stageId > 0 && finaleClearedIds.Contains(stageId);
    }

    /// <summary>追查关是否全部通关（2/2；完整揭底剧情的触发条件）。</summary>
    public bool HasClearedAllFinaleStages()
    {
        return finaleClearedIds != null && finaleClearedIds.Count >= FinaleDefs.Count;
    }

    /// <summary>
    /// 洗牌袋重置（8 岛全通后由 ChapterRouteTable.EnsureForkRoll 调用）：
    /// 清空岛通关记录，开启新一轮——所有岛回到「未通关」，可再次被派定挑战。
    /// 注意：hasClearedAllSideIslands **不清**（「曾经全通」是事实，N3/N4 叙事分流判据依赖它）。
    /// </summary>
    public void ResetSideIslandClears()
    {
        clearedSideIslandIds = new HashSet<int>();
        clearedSideIslandEntries = new List<IntIdEntry>();
        claimedMainQuestIds = new HashSet<string>();
        claimedSideIslandIds = new HashSet<int>();
        questClaimMigrated = false;
        // 【2026-10-26】指引已播记录一并清：新一轮的岛重新弹一次「佣兵信息」指引
        sideIslandGuideIds = new HashSet<int>();
        sideIslandGuideEntries = new List<IntIdEntry>();
    }

    /// <summary>已**解锁**章节数（只增不减的镜像；🔴 不是难度门槛判据，门槛用 <see cref="TrulyClearedChapterCount"/>）。
    /// 分叉后不能用 maxUnlockedChapter-1 推算。</summary>
    public int ClearedChapterCount()
    {
        return clearedChapterIds != null ? clearedChapterIds.Count : 0;
    }

    /// <summary>精确判单关是否已通关（键 "章_关0基"）。
    /// 【2026-10-29 修「1-1 未通 1-2 已标领取后」】不用最大通关号推断——中断续局跳关会留下
    /// 「后关已通、前关未通」的记录（clearedStages 只有 1_1 没有 1_0），max 口径会把没打的关误判已通。
    /// 凡「这一关打过没有」的判定一律走本方法。</summary>
    public bool HasStageCleared(int chapter, int stageIndex0)
        => clearedStages != null && clearedStages.Contains(chapter + "_" + stageIndex0);

    /// <summary>标记某关首次通关；返回本次应发的天赋石（按章首次通关石）。重复通关返回 0。
    /// 【2026-11-05 难度隔离】difficulty ≤ 0（普通）写普通真源 clearedStages；
    /// difficulty ≥ 1 写该难度的独立真源 clearedStageDiffKeys —— **绝不写普通集合**，杜绝跨难度污染。
    /// 天赋石按难度各自首通各发一次（重复通关返回 0）。</summary>
    public int GrantTalentForStageFirstClear(int chapter, int stageIndex, int difficulty = 0)
    {
        if (difficulty > 0)
        {
            clearedStageDiffKeys ??= new HashSet<string>();
            string dkey = DiffStageKey(difficulty, chapter, stageIndex);
            if (!clearedStageDiffKeys.Add(dkey)) return 0;     // 该难度重复通关不再发石
            clearedStageDiffEntries = FromIdSet(clearedStageDiffKeys);
            RefreshChapterTruthAtDiff(chapter, difficulty);
        }
        else
        {
            clearedStages ??= new HashSet<string>();
            string key = chapter + "_" + stageIndex;
            if (!clearedStages.Add(key)) return 0;     // 重复通关不再发石
            clearedStageEntries = FromIdSet(clearedStages);
            // 【2026-11-05 两套集合拆分】每次写入关卡真源后，立刻重算该篇的「真通关 / 已解锁」，
            // 保证 MarkChapterCleared / 章节解锁判定拿到的都是最新真值（不依赖缓存时点）。
            RefreshChapterTruth(chapter);
        }
        int ch = chapter < 1 ? 1 : (chapter > 8 ? 8 : chapter);
        return TalentDefs.TalentStoneRewards.FirstClearStone(ch);
    }

    /// <summary>难度关卡的键格式："难度_篇_篇内小关0基"。</summary>
    public static string DiffStageKey(int difficulty, int chapter, int stageIndex)
        => difficulty + "_" + chapter + "_" + stageIndex;

    /// <summary>该关在指定难度下是否已通关（difficulty ≤ 0 走普通真源）。</summary>
    public bool HasStageClearedAtDiff(int chapter, int stageIndex0, int difficulty)
    {
        if (difficulty <= 0) return HasStageCleared(chapter, stageIndex0);
        return clearedStageDiffKeys != null
            && clearedStageDiffKeys.Contains(DiffStageKey(difficulty, chapter, stageIndex0));
    }

    /// <summary>该关宝箱奖励是否已领取（主线宝箱点击领奖用，2026-10-23）。</summary>
    public bool IsChestClaimed(int chapter, int stageIndex)
        => chestClaimedStages != null && chestClaimedStages.Contains(chapter + "_" + stageIndex);

    /// <summary>标记该关宝箱奖励已领取。返回 false = 之前已领过（防重复发奖）。</summary>
    public bool MarkChestClaimed(int chapter, int stageIndex)
    {
        chestClaimedStages ??= new HashSet<string>();
        if (!chestClaimedStages.Add(chapter + "_" + stageIndex)) return false;
        chestClaimedStageEntries = FromIdSet(chestClaimedStages);
        return true;
    }

    /// <summary>某章已首次通关的关卡数（冒险日志里程碑进度用）。</summary>
    public int ClearedStageCountInChapter(int chapter)
    {
        if (clearedStages == null || clearedStages.Count == 0) return 0;
        string prefix = chapter + "_";
        int n = 0;
        foreach (var k in clearedStages)
            if (!string.IsNullOrEmpty(k) && k.StartsWith(prefix)) n++;
        return n;
    }
}
