using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>局内技能（本局有效，撤离/死亡后丢弃）。</summary>
[Serializable]
public class RunSkillEntry
{
    public string id;
    public int star = 1;
}

/// <summary>局内佣兵（本局有效，撤离/死亡后丢弃；不写城镇存档）。</summary>
[Serializable]
public class RunMercEntry
{
    public string hireId;
    public string mercId;
    public string displayName;
    public string nickname;
    public int level = 1;
    public int star = 1;
    /// <summary>
    /// 【2026-11-03】局外养成等级（仅承载展示/追溯，0 = 未携带）。
    /// 🔴 禁止喂给 <see cref="level"/>：养成收益唯一生效口 = Mercenary.ApplyGrowBonus（按 hireId 读存档累计资质），
    /// 再进 level 会造成「等级基底 + 资质乘区」双吃（施工单 T7 红线：不复用 level）。
    /// </summary>
    public int trainLevel;
    public string skillId;
    public string passiveSkillId;
    /// <summary>
    /// 本局是否已阵亡（2026-10-06 主人拍板）：阵亡不再「下一关满血白嫖复活」，
    /// 而是带惩罚复活 —— 血 20% 起步，之后每通过一关 +30%，回到 100% 才算彻底养回来。
    /// </summary>
    public bool fallen;
    /// <summary>阵亡后已经通过的关数（0 = 刚死，下一关就是 20% 血进场）。</summary>
    public int fallenStages;

    public MercenaryData ToMercenaryData()
    {
        return new MercenaryData
        {
            mercId = mercId,
            hireId = hireId,
            displayName = string.IsNullOrEmpty(displayName) ? (hireId ?? mercId) : displayName,
            nickname = nickname,
            level = Mathf.Max(1, level),
            star = Mathf.Clamp(star < 1 ? 1 : star, 1, 5),
            favorLevel = 1,
            skillId = skillId,
            passiveSkillId = passiveSkillId,
            uid = "run_" + (hireId ?? mercId) + "_" + level
        };
    }
}

/// <summary>可 JsonUtility 序列化的整局构筑快照（用于「继续上一局」）。</summary>
[Serializable]
public class RunLoadoutData
{
    public int version = 1;
    /// <summary>false = 本局已结束（撤离/死亡/通关），不应续关。</summary>
    public bool active;
    public int jobId;
    public int chapter = 1;
    public int stageIndex;
    /// <summary>
    /// 【2026-11-05 建议修】本局难度（0=普通 / 1=困难 / 2=噩梦）。
    /// 老档 JSON 缺这个字段时 JsonUtility 读出 0 → 按普通处理，因此**普通局完全兼容**；
    /// 跨难度作废判定见 BattleManager.OnRunStart（续关必须同难度）。
    /// </summary>
    public int difficulty;
    // heroLevel/heroExp 已删（2026-10-25 矫正）：等级账本迁存档永久账（SaveData.playerLevel/playerExp），
    // 10-24 拍板「只要打完就清」后每关都是新局，局内账本会导致等级每关归 1 永远升不了级。
    public string savedUtc = "";
    public List<RunSkillEntry> skills = new List<RunSkillEntry>();
    public List<RunMercEntry> mercs = new List<RunMercEntry>();
    // 【2026-11-26 已删】mercLevelMemory（2026-11-25 的「本局佣兵级数记忆」）：
    // 等级真源唯一 = 存档 MercLevelSystem（局内抽到同一个佣兵才 +1），换人/离队不再需要记级数，
    // 同时消除「本局还有一份等级」这个陷阱。别再恢复。
    /// <summary>流派势能（Phase 2）：累积点，不换不退。</summary>
    public List<StringIntEntry> themeEntries = new List<StringIntEntry>();
    /// <summary>
    /// 本局已抽奖次数（2026-10-05 新增）：引导局「装备→佣兵→技能」定序的序号就靠它推进，
    /// 随构筑一起落 PlayerPrefs、局末一起清空 —— 所以「本局第几次抽」跨关累计。
    /// </summary>
    public int drawCount;
    /// <summary>
    /// 局内金币池（BattleManager.currentGold）。【2026-10-24 主人拍板「只要打完就清」】：
    /// 普通关打完整局清档，不再有「打一关回一次」的跨关携带；这个字段现在唯一的写入点
    /// 是中断局弹窗「确定」（ConfirmResumeInterruptedRun 从中断快照接回池子），
    /// 供续局进本时 RestoreRunGoldPool 还原 —— 续局不重发启动金，全靠它把本钱带回来。
    /// </summary>
    public long runGold;
    /// <summary>
    /// 中断标记。【2026-10-22 主人原话「上次战斗中途意外退出没有结束 可以让玩家选择是否继续上一局重新开始」】：
    /// 进战斗置 true（RunLoadout.MarkBattleBegun）；【2026-10-24 主人拍板「只要打完就清」】
    /// 打完的局整档作废（RunLoadout.Clear），标记随档消失 —— 所以盘上还能看到 true 的
    /// 必然是「没打完就被杀进程」的中断局 → 冒险页弹「继续上一局 / 重新开始」双选。
    /// </summary>
    public bool midBattle;
}

/// <summary>
/// 本局构筑（技能 + 佣兵 + 势能）。与城镇存档完全隔离：
/// 只落 PlayerPrefs（离线可用），撤离/死亡即作废；金币与天赋石照常走 SaveSystem。
/// </summary>
public static class RunLoadout
{
    const string PrefsKey = "RiftRunLoadout_v1";

    /// <summary>本局最多携带的主动技能数（含职业初始技）。V6：3 → 4。</summary>
    public const int MaxSkillSlots = 4;
    /// <summary>
    /// 【2026-12-24 主人拍板「4 个技能第一个为玩家职业技能，剩下三个改成玩家携带的技能」】
    /// 底部 4 槽构成 = 槽 0 职业技能（<see cref="PlayerJobDefs.Def.CareerSkillId"/>，不占构筑）
    /// + 槽 1~3 玩家手动选择上阵的 3 个技能（<see cref="CarriedSkills.Ids"/>，见 <see cref="SkillBarIds"/>）。
    /// <see cref="MaxSkillSlots"/> 仍是底部总槽数（玩家技能能量数组长度按它建），
    /// 构筑「技能满没满」一律按本常量判。
    /// </summary>
    public const int MaxCarriedSkillSlots = MaxSkillSlots - 1;
    /// <summary>本局最多同时出战的佣兵数（不受酒馆等级限制）。战斗 UI 现有 3 张佣兵卡（MercSlot1~3），故上限 3。</summary>
    public const int MaxRunMercs = 3;

    static RunLoadoutData _data;
    static readonly Dictionary<string, int> _themeCache = new Dictionary<string, int>();

    public static RunLoadoutData Data => _data;
    public static bool IsActive => _data != null && _data.active;

    /// <summary>
    /// 内存模式（新手引导专用）：构筑只在内存里存在，不读也不写 PlayerPrefs。
    /// 引导局要用同一套技能/抽卡链路教学，但不能污染玩家真正的「继续上一局」存档。
    /// </summary>
    public static bool MemoryMode { get; private set; }

    /// <summary>开一局临时构筑（引导局）。会丢弃当前内存里的构筑。</summary>
    public static void BeginMemoryMode(PlayerJobId job)
    {
        MemoryMode = true;
        _data = null;
        _themeCache.Clear();
        _starRecord.Clear();
        BeginNew(job);
        Debug.Log("[RunLoadout] 进入内存模式（引导局/竞技场构筑只留内存，不与存档互通）");
    }

    /// <summary>结束内存模式：整包丢掉，不落盘。</summary>
    public static void EndMemoryMode()
    {
        if (!MemoryMode) return;
        MemoryMode = false;
        _data = null;
        _themeCache.Clear();
        _starRecord.Clear();
        Debug.Log("[RunLoadout] 退出内存模式，本局构筑已丢弃（不落盘）");
    }

    // ============================================================
    // 开新局 / 续关 / 落档
    // ============================================================

    /// <summary>本局归属章节：优先冒险页实际选中的章，其次读**进度真源**（不再读 maxUnlockedChapter 兼容缓存）。</summary>
    static int ResolveRunChapter()
    {
        int pending = AdventureUI.PendingBattleChapter;
        if (pending >= 1) return pending;
        var data = SaveSystem.Instance?.Data;
        int diff = Mathf.Clamp(AdventureUI.PendingBattleDifficulty, 0, 2);
        return diff > 0
            ? ChapterRouteTable.CurrentChapterToAdvanceAtDiff(diff, data)
            : ChapterRouteTable.CurrentChapterToAdvance(data);
    }

    /// <summary>开新局：职业初始技能进构筑，清空佣兵与势能。</summary>
    public static RunLoadoutData BeginNew(PlayerJobId job)
    {
        _data = new RunLoadoutData
        {
            active = true,
            jobId = (int)job,
            // 章节分叉后 maxUnlockedChapter 是「最远可达章」，玩家实际打的不一定是它；
            // 优先用冒险页真正选中的章（PendingBattleChapter）
            chapter = ResolveRunChapter(),
            stageIndex = 0,
            difficulty = Mathf.Clamp(AdventureUI.PendingBattleDifficulty, 0, 2)
        };
        // 2026-09-30 主人拍板：**开局不带初始技能** —— 技能全部靠局内构筑拿（进关抽奖 / 升级三选一）。
        // 旧逻辑会把「角色界面选的技能 / 职业默认技能」直接塞进开局构筑，
        // 第一个技能槽开局就满，玩家少了第一次「我这局要什么流派」的决策。
        // ⚠ 连带影响：新局 skills 为空，所以下方 ResumeOrBegin / HasResumable 的续局判定
        //   已改为只看 active，不能再拿 skills.Count > 0 当依据（否则每次进战斗都重置到第 1 关）。
        SyncThemeCache();
        return _data;
    }

    /// <summary>
    /// 进战入口：有可续的本局则续，否则按当前职业开新局。
    /// 返回 true 表示这是「继续上一局」。
    /// </summary>
    public static bool ResumeOrBegin(PlayerJobId job)
    {
        var saved = LoadFromPrefs();
        // 2026-09-30：开局不再带初始技能，新局 skills 可以是空的 —— 续局判定只看 active
        if (saved != null && saved.active)
        {
            _data = saved;
            Normalize(_data);
            SyncThemeCache();
            Debug.Log($"[RunLoadout] 继续上一局：chapter={_data.chapter} stage={_data.stageIndex} " +
                      $"skills={_data.skills.Count} mercs={_data.mercs.Count}");
            return true;
        }
        BeginNew(job);
        Debug.Log($"[RunLoadout] 开新局：job={(int)job}");
        return false;
    }

    /// <summary>本局已抽奖次数（引导定序用；正式关只作统计）。没开局时返回 0。</summary>
    public static int DrawCount => _data != null ? _data.drawCount : 0;

    /// <summary>
    /// 记一次抽奖：把保底定序的序号往前推一格，并立刻落盘（中途退游戏也不会重抽）。
    /// </summary>
    public static void NoteDraw()
    {
        if (_data == null) return;
        _data.drawCount++;
        Save();
    }

    public static bool HasResumable()
    {
        // 同 ResumeOrBegin：2026-09-30 起不再要求 skills 非空
        var saved = LoadFromPrefs();
        return saved != null && saved.active;
    }

    /// <summary>
    /// 读 PlayerPrefs 里的可续局快照（不动内存、不恢复）。【2026-10-22「打一关回一次」新增】：
    /// BattleManager.StartNewRunInternal 开局前用它判定「续局跳关 / 换章弃局」，
    /// 此时 RunDraftDirector 还没跑 ResumeOrBegin，内存 _data 不可靠（进程重启后为 null）。
    /// </summary>
    public static RunLoadoutData PeekResumable()
    {
        var saved = LoadFromPrefs();
        return saved != null && saved.active ? saved : null;
    }

    // —— 中断局标记（2026-10-22 建立；2026-11-12 主人拍板「不要续局这个功能」后仅存兼容）——
    // 状态只有一个出口：进战斗置位；打完收局整档作废（Clear），标记随档消失。
    // ⛔ 原「确认继续走 ConfirmResumeInterruptedRun 接回关号/金币池」「HasInterruptedRun 给弹窗让路」
    //    两条路径已整体下线：中断档由 BattleStateSaver.SettleInterruptedRun 静默按撤离失败结算并 Clear，
    //    BattleManager.StartNewRun 开战前再兜底清一次。下面 MarkBattleBegun / HasInterruptedRun /
    //    ConfirmResumeInterruptedRun 三个成员保留不删（便于回退），但运行时已无「续局」调用点。

    /// <summary>进战斗时打标记：从这一刻起到收局前，中途退出都算「意外中断」。</summary>
    public static void MarkBattleBegun()
    {
        if (_data == null || MemoryMode) return;
        _data.midBattle = true;
        Save();
    }

    /// <summary>
    /// 【2026-10-24 主人拍板「只要打完就清」】冒险页中断局弹窗点「确定 = 继续上一局」的唯一出口。
    /// 走到这里的盘上档必然是没打完就被杀进程的中断局（打完的局在结算时已整体 Clear）。
    /// </summary>
    public static void ConfirmResumeInterruptedRun(BattleStateSaver.BattleStateData snapshot)
    {
        if (MemoryMode) return;
        var saved = _data != null ? _data : LoadFromPrefs();
        if (saved == null || !saved.active) return;
        saved.midBattle = false;
        // 打断关号与局内金币池的真源在中断快照里（BattleManager.Waves 进关时 + 每 10s 心跳落盘）：
        // · stageIndex 落成「打断关的前一关」—— 续局跳关 = stageIndex+1，正好落在被打断那关重打；
        //   打断在第 1 关时落 -1，跳关 Clamp(…, 0, …) 兜住，同样从第 1 关重打；
        // · runGold 接回快照的局内金币池（续局不重发启动金防杀进程刷钱，全靠这里把本钱带回来）。
        if (snapshot != null)
        {
            saved.stageIndex = snapshot.stageId > 0 ? snapshot.stageId - 1 : -1;
            if (snapshot.chapterId >= 1) saved.chapter = snapshot.chapterId;
            if (snapshot.currentGold > 0) saved.runGold = snapshot.currentGold;
        }
        if (saved == _data)
        {
            Save();
            return;
        }
        // 内存还没加载（典型：进程刚重启，玩家在冒险页答弹窗，尚未进过战斗）→ 直改盘上快照。
        // 清中断标记仍然只有这一个出口，不开第二入口。
        try
        {
            saved.savedUtc = DateTimeOffset.UtcNow.ToString("o");
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(saved));
            PlayerPrefs.Save();
            Debug.Log("[RunLoadout] 确认继续中断局（内存未加载，盘上直改）："
                      + $"chapter={saved.chapter} stageIndex={saved.stageIndex} runGold={saved.runGold}");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RunLoadout] 确认继续中断局（盘上）失败: " + e.Message);
        }
    }

    /// <summary>上一场战斗是否中途断掉（有可续局 && 中断标记还在）。只读盘，不动内存。</summary>
    public static bool HasInterruptedRun()
    {
        var saved = PeekResumable();
        return saved != null && saved.midBattle;
    }

    /// <summary>写 PlayerPrefs（离线，不联网）。</summary>
    public static void Save()
    {
        // 内存模式（引导局）：只留在内存，绝不写 PlayerPrefs
        if (_data == null || MemoryMode) return;
        _data.savedUtc = DateTimeOffset.UtcNow.ToString("o");
        FlushThemeCache();
        try
        {
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(_data));
            PlayerPrefs.Save();
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RunLoadout] 落档失败: " + e.Message);
        }
    }

    /// <summary>
    /// 【2026-11-02 主人拍板·裂隙记录点快照】把一个外部快照**直接写进盘上的可续局档**，
    /// 供紧接着的 <see cref="ResumeOrBegin"/> 当成"续局"读回来。
    /// <para>调用契约：只能在 <see cref="Clear"/> 之后、<c>RunDraftDirector.OnRunStart</c> 之前调
    ///（裂隙进本时 parked 局已被作废，这里把记录点快照顶上去）。</para>
    /// <para>⚠ 不改内存 <c>_data</c> —— 只写盘，由 ResumeOrBegin 统一读，避免出现"内存一套、盘上一套"。</para>
    /// </summary>
    public static void WriteSnapshotToPrefs(RunLoadoutData data)
    {
        if (data == null || MemoryMode) return;
        try
        {
            data.active = true;
            data.midBattle = false;
            data.savedUtc = DateTimeOffset.UtcNow.ToString("o");
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
            Debug.Log($"[RunLoadout] 记录点快照已顶到可续局档：skills={data.skills?.Count ?? 0} " +
                      $"mercs={data.mercs?.Count ?? 0} drawCount={data.drawCount}");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RunLoadout] 记录点快照写盘失败: " + e.Message);
        }
    }

    /// <summary>本局结束（死亡/撤离/通关）：作废构筑。</summary>
    public static void Clear()
    {
        if (MemoryMode)
        {
            EndMemoryMode();
            return;
        }
        _data = null;
        _themeCache.Clear();
        _starRecord.Clear();
        try
        {
            PlayerPrefs.DeleteKey(PrefsKey);
            PlayerPrefs.Save();
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RunLoadout] 清档失败: " + e.Message);
        }
        Debug.Log("[RunLoadout] 本局构筑已作废");
    }

    static RunLoadoutData LoadFromPrefs()
    {
        try
        {
            if (MemoryMode) return null;
            if (!PlayerPrefs.HasKey(PrefsKey)) return null;
            string json = PlayerPrefs.GetString(PrefsKey);
            if (string.IsNullOrEmpty(json)) return null;
            return JsonUtility.FromJson<RunLoadoutData>(json);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RunLoadout] 读档失败，忽略: " + e.Message);
            return null;
        }
    }

    static void Normalize(RunLoadoutData d)
    {
        d.skills ??= new List<RunSkillEntry>();
        d.mercs ??= new List<RunMercEntry>();
        d.themeEntries ??= new List<StringIntEntry>();
        if (d.chapter < 1) d.chapter = 1;
        d.difficulty = Mathf.Clamp(d.difficulty, 0, 2);   // 老档缺字段 → 0（普通），见 RunLoadoutData.difficulty 注释
        if (d.jobId < 0 || d.jobId >= PlayerJobDefs.All.Length) d.jobId = (int)PlayerJobId.SwordShield;
        for (int i = d.skills.Count - 1; i >= 0; i--)
        {
            var s = d.skills[i];
            if (s == null || string.IsNullOrEmpty(s.id))
            {
                d.skills.RemoveAt(i);
                continue;
            }
            if (s.star < 1) s.star = 1;
        }
        for (int i = d.mercs.Count - 1; i >= 0; i--)
        {
            var m = d.mercs[i];
            if (m == null || string.IsNullOrEmpty(m.mercId))
            {
                d.mercs.RemoveAt(i);
                continue;
            }
            if (m.level < 1) m.level = 1;
            if (m.star < 1) m.star = 1;
        }
    }

    // ============================================================
    // 技能
    // ============================================================

    public static List<string> SkillIds()
    {
        var list = new List<string>();
        if (_data?.skills == null) return list;
        for (int i = 0; i < _data.skills.Count; i++)
            if (_data.skills[i] != null && !string.IsNullOrEmpty(_data.skills[i].id))
                list.Add(_data.skills[i].id);
        return list;
    }

    /// <summary>
    /// 【2026-12-24 主人拍板「技能第一个显示职业的技能剩下三个是玩家手动选择上阵的3个」】
    /// 底部 4 槽的技能 id 顺序（唯一出口）：
    /// 槽 0 = 当前职业技能（PlayerJobDefs.GetSelected().CareerSkillId），
    /// 槽 1~3 = 玩家在局外手动选择上阵的 3 个技能（<see cref="CarriedSkills.Ids"/>，保序），
    /// 不再取本局构筑 <see cref="SkillIds"/>（那会混入局内抽卡追加/续局快照里的非上阵技能）。
    /// 过滤口径与 <see cref="CarriedSkills.SeedIntoRun"/> 完全一致（别名归一真 id、跳过职业技能 /
    /// 无战斗数值 / 未解锁 / 重复，上限 3 个），因此槽 1~3 的星级仍由 <see cref="StarOf"/> 从本局构筑读取。
    /// <para>🔴 下标与 SkillSystem._playerSkills / BattleUI.runSkillSlots 一一对应；
    /// 战斗 HUD 图标、点击释放、冷却遮罩、引导目标解析全部走这里，
    /// 不要再直接拿 <see cref="SkillIds"/> 当槽位表（那里面不含职业技能，也不是上阵顺序）。
    /// 【2026-12-24 主人拍板「不要可调整顺序的设定了」】槽序固定（职业技能 + 上阵顺序），不支持拖拽调序。</para>
    /// </summary>
    public static List<string> SkillBarIds()
    {
        var list = new List<string>(MaxSkillSlots);
        string career = PlayerJobDefs.Get(PlayerJobDefs.GetSelected()).CareerSkillId;
        if (!string.IsNullOrEmpty(career)) list.Add(career);

        var d = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        var carried = CarriedSkills.Ids();
        int carriedAdded = 0;
        for (int i = 0; i < carried.Count && carriedAdded < MaxCarriedSkillSlots; i++)
        {
            string id = PlayerSkillDefs.ResolveRealSkillId(carried[i]);
            if (string.IsNullOrEmpty(id) || IsCareerSkillId(id)) continue;
            if (list.Contains(id)) continue;
            var def = PlayerSkillDefs.GetById(id);
            if (def == null || !def.hasCombat) continue;
            if (d != null && !PlayerSkillDefs.IsUnlocked(def, d)) continue;
            list.Add(id);
            carriedAdded++;
        }
        return list;
    }

    /// <summary>是否是职业技能 id（三职业任一 <see cref="PlayerJobDefs.Def.CareerSkillId"/>）。</summary>
    public static bool IsCareerSkillId(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        var all = PlayerJobDefs.All;
        for (int i = 0; i < all.Length; i++)
            if (all[i].CareerSkillId == id) return true;
        return false;
    }

    public static bool HasSkill(string id)
    {
        if (string.IsNullOrEmpty(id) || _data?.skills == null) return false;
        for (int i = 0; i < _data.skills.Count; i++)
            if (_data.skills[i] != null && _data.skills[i].id == id) return true;
        return false;
    }

    public static int StarOf(string id)
    {
        if (string.IsNullOrEmpty(id) || _data?.skills == null) return 0;
        for (int i = 0; i < _data.skills.Count; i++)
            if (_data.skills[i] != null && _data.skills[i].id == id) return _data.skills[i].star;
        return 0;
    }

    /// <summary>历史最高星级记录表：技能被遗忘/丢弃时存一下，日后重抽到可回到最高星（不重新从 1 星起）。</summary>
    static readonly Dictionary<string, int> _starRecord = new Dictionary<string, int>();

    /// <summary>记录某技能的历史最高星级（只升不降）。内存模式随 Loadout 一起清空。</summary>
    static void RecordSkillStar(string id, int star)
    {
        if (string.IsNullOrEmpty(id) || star < 1) return;
        int prev;
        if (!_starRecord.TryGetValue(id, out prev) || star > prev)
            _starRecord[id] = star;
    }

    /// <summary>
    /// 本局身上**有没有**技能（一个都算没有）。
    /// 真源 = 这一份；「本局身上有没有技能」的判定只认它。
    /// 【2026-10-11 主人拍板】原来挂在它上面的「第一次拿到技能 = 白送职业初始技能」保底已删除
    ///（原 SlotMachineSystem.BuildGuaranteedSkillCard），现在它只用来判空 / 判满。
    /// </summary>
    public static bool HasAnySkill => _data?.skills != null && _data.skills.Count > 0;

    public static bool IsSkillFull => _data?.skills != null && _data.skills.Count >= MaxCarriedSkillSlots;

    /// <summary>获得新技能；槽位满或已拥有则失败。</summary>
    public static bool TryAddSkill(string id)
    {
        if (_data == null || string.IsNullOrEmpty(id)) return false;
        if (HasSkill(id) || IsSkillFull) return false;
        AddSkillEntry(_data, id, 1);
        AddThemePoint(SkillDraftMeta.Tag(id), 1);
        return true;
    }

    /// <summary>
    /// 遗忘（丢弃）一个技能，腾出空槽。返回被移除的条目，失败返回 null。
    /// 只删本局条目，不动技能星级记录表 —— 日后重新抽到会回到历史最高星级。
    /// </summary>
    public static RunSkillEntry DismissSkillAt(int index)
    {
        if (_data?.skills == null) return null;
        if (index < 0 || index >= _data.skills.Count) return null;

        var old = _data.skills[index];
        if (old != null && !string.IsNullOrEmpty(old.id))
            RecordSkillStar(old.id, Mathf.Max(1, old.star));
        _data.skills.RemoveAt(index);
        return old;
    }

    /// <summary>
    /// 调整技能槽顺序，成功返回 true。槽序即自动释放优先级：越靠前（①）越优先释放。
    /// 【2026-12-24 主人拍板「不要可调整顺序的设定了 技能满足条件就可以释放」】已停用：不再有任何调用点，
    /// 保留方法仅为兼容历史引用；技能释放只按自身条件（冷却/触发/蓝）判定，不再看槽序优先级。
    /// </summary>
    public static bool MoveSkill(int from, int to)
    {
        if (_data?.skills == null) return false;
        var list = _data.skills;
        if (from < 0 || from >= list.Count) return false;
        if (to < 0) to = 0;
        if (to >= list.Count) to = list.Count - 1;
        if (from == to) return false;

        var item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
        return true;
    }

    /// <summary>技能升星；未拥有或已满星则失败。</summary>
    public static bool TryUpgradeSkill(string id)
    {
        if (_data?.skills == null || string.IsNullOrEmpty(id)) return false;
        int cap = SkillRarityUtil.StarCap(SkillDraftMeta.Rarity(id));
        for (int i = 0; i < _data.skills.Count; i++)
        {
            var s = _data.skills[i];
            if (s == null || s.id != id) continue;
            if (s.star >= cap) return false;
            s.star++;
            AddThemePoint(SkillDraftMeta.Tag(id), 1);
            return true;
        }
        return false;
    }

    /// <summary>本局已有的全部技能中，是否还有可升星的。</summary>
    public static bool HasUpgradableSkill()
    {
        if (_data?.skills == null) return false;
        for (int i = 0; i < _data.skills.Count; i++)
        {
            var s = _data.skills[i];
            if (s == null) continue;
            if (s.star < SkillRarityUtil.StarCap(SkillDraftMeta.Rarity(s.id))) return true;
        }
        return false;
    }

    static void AddSkillEntry(RunLoadoutData d, string id, int star)
    {
        d.skills ??= new List<RunSkillEntry>();
        d.skills.Add(new RunSkillEntry { id = id, star = Mathf.Max(1, star) });
    }

    // ============================================================
    // 佣兵
    // ============================================================

    public static List<RunMercEntry> Mercs() => _data?.mercs ?? new List<RunMercEntry>();

    public static bool HasMerc(string hireIdOrMercId)
    {
        if (string.IsNullOrEmpty(hireIdOrMercId) || _data?.mercs == null) return false;
        for (int i = 0; i < _data.mercs.Count; i++)
        {
            var m = _data.mercs[i];
            if (m == null) continue;
            if (m.hireId == hireIdOrMercId || m.mercId == hireIdOrMercId) return true;
        }
        return false;
    }

    public static bool IsMercFull => _data?.mercs != null && _data.mercs.Count >= MaxRunMercs;

    /// <summary>把指定下标的佣兵替换为新条目（羁绊副本满员时保证该佣兵进队用；下标越界 = 无操作）。</summary>
    public static void ReplaceMercAt(int index, RunMercEntry entry)
    {
        if (_data?.mercs == null || entry == null) return;
        if (index < 0 || index >= _data.mercs.Count) return;
        // 2026-11-26：不再记级数（等级在存档，见 MercLevelSystem）
        _data.mercs[index] = entry;
    }

    /// <summary>
    /// 【2026-11-24 主人拍板】把某位佣兵移出本局队伍（战斗头像详情的「离开」按钮 / 满员替换时顶掉旧人）。
    /// 只动局内账本，<b>不碰存档</b>（unlockedMercIds 不动 → 之后还能再抽到）；调用方负责场上单位撤离与 HUD 刷新。
    /// 返回被移除的条目；未开局 / 下标越界返回 null。
    /// </summary>
    public static RunMercEntry RemoveMercAt(int index)
    {
        if (_data?.mercs == null) return null;
        if (index < 0 || index >= _data.mercs.Count) return null;
        var removed = _data.mercs[index];
        // 2026-11-26：不再记级数（等级在存档，见 MercLevelSystem）
        _data.mercs.RemoveAt(index);
        Save();
        return removed;
    }

    public static bool TryAddMerc(RunMercEntry entry)
    {
        if (_data == null || entry == null || string.IsNullOrEmpty(entry.mercId)) return false;
        if (HasMerc(entry.hireId ?? entry.mercId)) return false;
        _data.mercs ??= new List<RunMercEntry>();

        if (!IsMercFull)
        {
            _data.mercs.Add(entry);
            return true;
        }
        // 【2026-10-20 主人拍板：顶人替换功能注销】位满即拒绝，阵亡佣兵继续占坑养伤复活。
        // 旧替换逻辑（2026-10-06 拍板：满员有人阵亡 → 新人顶掉阵亡那个）保留备查，需要时再恢复：
        // int fallenAt = IndexOfFallenMerc();
        // if (fallenAt < 0) return false;
        // _data.mercs[fallenAt] = entry;
        // _data.mercs[fallenAt].fallen = false;
        // _data.mercs[fallenAt].fallenStages = 0;
        // return true;
        return false;
    }

    /// <summary>第一个「已阵亡」佣兵的下标；没有返回 -1。</summary>
    public static int IndexOfFallenMerc()
    {
        if (_data?.mercs == null) return -1;
        for (int i = 0; i < _data.mercs.Count; i++)
        {
            var m = _data.mercs[i];
            if (m != null && m.fallen) return i;
        }
        return -1;
    }

    /// <summary>
    /// 标记某佣兵阵亡（2026-10-06）。阵亡计数清零 → 下一关按最低档 20% 血复活。
    /// 由 BattleManager.OnMercenaryDead 调用，是「阵亡」这件事的唯一入口。
    /// </summary>
    public static void MarkMercFallen(string hireIdOrMercId)
    {
        var m = FindMerc(hireIdOrMercId);
        if (m == null) return;
        m.fallen = true;
        m.fallenStages = 0;
    }

    /// <summary>
    /// 每通过一关调用一次：阵亡过的佣兵养回 30% 血（封顶 100%）。
    /// 2026-10-06 主人拍板：要有回血路径，否则 20% 血进场必然连死成死亡螺旋。
    /// </summary>
    public static void TickFallenMercsStagePassed()
    {
        if (_data?.mercs == null) return;
        for (int i = 0; i < _data.mercs.Count; i++)
        {
            var m = _data.mercs[i];
            if (m == null || !m.fallen) continue;
            if (m.fallenStages >= GameConfig.MERC_REVIVE_STAGES_TO_FULL) continue;
            m.fallenStages++;
        }
    }

    /// <summary>
    /// 阵亡佣兵的复活血比例（唯一出口）：20% 起步，每通过一关 +30%，封顶 100%。
    /// 没阵亡过的佣兵返回 1（满血进场，与旧行为一致）。
    /// </summary>
    public static float MercReviveHpRatio(RunMercEntry entry)
    {
        if (entry == null || !entry.fallen) return 1f;
        float r = GameConfig.MERC_REVIVE_HP_BASE
                  + GameConfig.MERC_REVIVE_HP_PER_STAGE * Mathf.Max(0, entry.fallenStages);
        return Mathf.Clamp01(r);
    }

    public static RunMercEntry FindMerc(string hireIdOrMercId)
    {
        if (string.IsNullOrEmpty(hireIdOrMercId) || _data?.mercs == null) return null;
        for (int i = 0; i < _data.mercs.Count; i++)
        {
            var m = _data.mercs[i];
            if (m == null) continue;
            if (m.hireId == hireIdOrMercId || m.mercId == hireIdOrMercId) return m;
        }
        return null;
    }

    /// <summary>
    /// 佣兵升级入口（<b>唯一真源转发</b>）：等级/经验写在存档 <see cref="MercLevelSystem"/>，
    /// 这里只把它同步回本局账本 <c>RunMercEntry.level</c> 供属性计算读。
    /// <para>【2026-11-28 主人拍板】涨级改为打怪得经验（抽卡升级卡也给经验），
    /// 禁止在这里自己 +1，否则本局账本与存档会分裂成两个等级。</para>
    /// 返回升级后的等级，佣兵不在本局返回 0。
    /// </summary>
    public static int TryLevelUpMerc(string hireIdOrMercId)
    {
        var m = FindMerc(hireIdOrMercId);
        if (m == null) return 0;
        string key = !string.IsNullOrEmpty(m.hireId) ? m.hireId : m.mercId;
        int need = MercLevelSystem.ExpForLevel(MercLevelSystem.LevelOf(key));
        int lv = MercLevelSystem.AddExp(key, Mathf.Max(1, need / 2));
        m.level = Mathf.Max(1, lv);
        return m.level;
    }

    /// <summary>佣兵升星：★+1（不再附带等级 +1，等级见 MercLevelSystem）。已满星返回 false。</summary>
    public static bool TryUpgradeMercStar(string hireIdOrMercId)
    {
        var m = FindMerc(hireIdOrMercId);
        if (m == null) return false;
        if (m.star >= MaxMercStar) return false;
        m.star++;
        // 【2026-11-26 主人拍板】升星不再附带等级 +1：等级只在战斗内（MercLevelSystem，战斗外不受影响），
        // 升星只管星级乘区，否则一次升星会在局内造出第二个等级数。
        return true;
    }

    /// <summary>本局佣兵星级上限。</summary>
    public const int MaxMercStar = 5;

    // SyncHeroLevel / HeroLevel 已删（2026-10-25 矫正）：等级真源迁存档（LevelSystem.CurrentLevel），
    // 消费点（抽卡池 DraftPool / 蓝量池 MpProfile / 主界面名牌）已全部改读 LevelSystem.CurrentLevel。

    // ============================================================
    // 流派势能（Phase 2）：只累积，不换不退
    // ============================================================

    public static void AddThemePoint(SynergyTag tag, int amount)
    {
        if (tag == SynergyTag.None || amount <= 0) return;
        string key = tag.ToString();
        _themeCache[key] = ThemePoints(tag) + amount;
    }

    public static int ThemePoints(SynergyTag tag)
    {
        if (tag == SynergyTag.None) return 0;
        return _themeCache.TryGetValue(tag.ToString(), out int v) ? v : 0;
    }

    /// <summary>势能等级：2/5/9 点分别到 1/2/3 级。</summary>
    public static int ThemeLevel(SynergyTag tag)
    {
        int p = ThemePoints(tag);
        if (p >= 9) return 3;
        if (p >= 5) return 2;
        if (p >= 2) return 1;
        return 0;
    }

    /// <summary>势能加成倍率（作用于该流派全部技能伤害）。</summary>
    public static float ThemeDamageMul(SynergyTag tag)
    {
        switch (ThemeLevel(tag))
        {
            case 1: return 1.08f;
            case 2: return 1.18f;
            case 3: return 1.32f;
            default: return 1f;
        }
    }

    static void SyncThemeCache()
    {
        _themeCache.Clear();
        if (_data?.themeEntries == null) return;
        for (int i = 0; i < _data.themeEntries.Count; i++)
        {
            var e = _data.themeEntries[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            _themeCache[e.id] = e.value;
        }
    }

    static void FlushThemeCache()
    {
        if (_data == null) return;
        _data.themeEntries = new List<StringIntEntry>(_themeCache.Count);
        foreach (var kv in _themeCache)
            _data.themeEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
    }

    // ============================================================
    // 本局战力（给玩家看的「数字在长大」）
    // ============================================================

    /// <summary>
    /// 本局战力：玩家自身属性（输出段 + 血量/防御生存段） + 技能星级/稀有度 + 佣兵战力 + 主题协同。
    /// <para>佣兵段自 2026-11-18 起按<b>属性公式</b>累加（<see cref="PowerCalc.MercPowerOf"/>），
    /// 与佣兵信息面板显示的是同一个数字；旧权重 <see cref="PowerCalc.MercPowerDelta"/> 已不参与。</para>
    /// </summary>
    public static int TotalPower()
    {
        if (_data == null) return 0;
        int power = 0;

        // 口径（2026-10-26 主人拍板「加了属性肯定得加战力」起升级为全乘区版）：
        //   DPS   = 攻击 × (1 + 暴击率×(暴伤-1)) × 攻速 × (1 + max(火,冰)×0.01)
        //   Power = POWER_BASE + POWER_PER_DPS × DPS + POWER_PER_HP × (血量+吸血等效血) + POWER_PER_DEF × (双防+减伤/闪避等效防)
        // 🔴 公式真源 = PowerCalc.PlayerPowerSegment（暴伤/元素/减伤/闪避/吸血的折算全在里面，含向后兼容说明）。
        // 这里只保留「取不到 Hero 按 0 + LogError」的纪律分支，公式一行不再本地抄 —— 之前两处各写，
        // 这次升级乘区时正是靠收敛到一处才没漏（2026-10-12 立的「不许两处各写」规矩兑现）。
        var hero = Hero.Instance;
        if (hero == null)
        {
            Debug.LogError("[RunLoadout] TotalPower 失败：找不到 Hero，玩家属性段按 0 处理");
        }
        else if (hero.attr == null)
        {
            Debug.LogError("[RunLoadout] TotalPower 失败：Hero.attr 为空，玩家属性段按 0 处理");
        }
        else
        {
            // 四舍五入在 PlayerPowerSegment 内（RoundToInt）：底盘 130.50 这类 .5 结尾浮点，
            // (int) 截断会因浮点误差把 299.99996… 截成 299（重武实测踩到），不能改回截断。
            power += PowerCalc.PlayerPowerSegment(hero.attr);
        }

        if (_data.skills != null)
        {
            for (int i = 0; i < _data.skills.Count; i++)
            {
                var s = _data.skills[i];
                if (s == null) continue;
                power += PowerCalc.SkillPowerDelta(SkillDraftMeta.Rarity(s.id), s.star);
            }
        }
        if (_data.mercs != null)
        {
            for (int i = 0; i < _data.mercs.Count; i++)
            {
                var m = _data.mercs[i];
                if (m == null) continue;
                // 佣兵段 = 他自身的战力，与佣兵信息面板显示的是同一个数字（PowerCalc.MercPowerOf 唯一真源）。
                // 2026-11-18 主人拍板「佣兵的战力要加到玩家战力里，否则玩家不知道哪个佣兵强」：
                // 旧权重 MercPowerDelta（等级×70 + 星级×110）不含稀有度，普通与传说 Lv1 同分，比不出高低。
                // ⚠ 局内星级 m.star 不进公式：它的初值就是局外星（MercStarSystem.InRunStarOf），
                //   星级增益已经在属性乘区里体现；局内升星只加 MP 池/回复，不加血攻防，不重复计。
                power += PowerCalc.MercPowerOf(m.hireId, m.mercId, m.level);
            }
        }
        foreach (var kv in _themeCache)
            power += kv.Value * 30;

        return power;
    }

    /// <summary>本局战力相对上一档的提升（UI 弹跳用），无则返回 0。</summary>
    public static int ConsumeLastDelta()
    {
        int now = TotalPower();
        int delta = now - _lastPower;
        _lastPower = now;
        return delta;
    }

    static int _lastPower;
}
