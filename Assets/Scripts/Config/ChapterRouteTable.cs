using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 章节路线表（2026-09-14 新增 / 2026-10-23 合并方案改线性主线）
/// ------------------------------------------------------------------
/// 【2026-10-23 合并方案】主线改为**线性 1→2→3→4→5→6→7→8**（原「1 →(2/3/4 三选一)→ 5…8」分叉退役）：
///     支线内容整体迁到「支线岛」—— 通关第 1 章后随机派定 2 个支线岛（岛壳依次解锁，岛内容
///     = SideIslandDefs 的单 Boss 特殊关，见 EnsureForkRoll），与主线完全旁挂。
/// · 旧支线章 2/3/4 并入主线按序解锁；chosenBranch/分支选择 UI 随之退役（字段保留不动）。
/// · 通关第 8 章后 branchRoll1/branchRoll2 归零；下一周目重新派岛。
///
/// 注意：内部 chapterId 语义完全不变——怪物素材 / 战斗背景 / 数值 / 成就
/// 仍按 chapterId 取值。本表只决定「下一章是谁」和「哪些章能进」。
/// 表缺失时走 HardcodedFallback，行为与表一致。
/// </summary>
public static class ChapterRouteTable
{
    public struct Row
    {
        public int chapter;
        public int[] next;
        public int[] reqCleared;
        public bool needCh8Clear;
    }

    static readonly List<Row> _rows = new List<Row>();
    static bool _loaded;

    public static bool HasData => _loaded && _rows.Count > 0;

    public static void Reload()
    {
        _loaded = false;
        _rows.Clear();
        EnsureLoaded();
    }

    public static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        string raw = GameTableStore.LoadText(ContentPaths.Data.ChapterRoute);
        if (string.IsNullOrEmpty(raw)) return;

        var lines = GameTableCsv.ParseRows(raw);
        for (int i = 1; i < lines.Count; i++)
        {
            var c = lines[i];
            if (c == null || c.Length < 1) continue;
            if (!GameTableCsv.TryInt(c[0], out int chapter)) continue;

            _rows.Add(new Row
            {
                chapter = chapter,
                next = ParseIntList(c.Length > 1 ? c[1] : ""),
                reqCleared = ParseIntList(c.Length > 2 ? c[2] : ""),
                needCh8Clear = c.Length > 3 && GameTableCsv.TryInt(c[3], out int n) && n != 0
            });
        }
        Debug.Log($"[ChapterRoute] 已加载 {_rows.Count} 条");
    }

    static int[] ParseIntList(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return new int[0];
        var parts = raw.Split(';');
        var list = new List<int>(parts.Length);
        for (int i = 0; i < parts.Length; i++)
        {
            if (GameTableCsv.TryInt(parts[i].Trim(), out int v) && v > 0)
                list.Add(v);
        }
        return list.ToArray();
    }

    static bool TryGet(int chapter, out Row row)
    {
        EnsureLoaded();
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].chapter == chapter)
            {
                row = _rows[i];
                return true;
            }
        }
        row = default;
        return false;
    }

    // ============================================================
    // 硬编码兜底（表缺失时）
    // ============================================================

    /// <summary>主线默认序列（2026-10-23 合并方案：线性 1→8）</summary>
    static readonly int[] FallbackMain = { 1, 2, 3, 4, 5, 6, 7, 8 };
    /// <summary>【2026-10-23 退役】旧支线章（3/4 章）序列——分叉退役后无引用，保留不删（下线≠删除）。</summary>
    static readonly int[] FallbackBranch = { 3, 4 };

    // ============================================================
    // 支线岛随机派定（2026-10-23 合并方案：岛壳用「2 岛依次解锁」+ 岛内容用 SideIslandDefs 单 Boss 关）
    // ============================================================

    /// <summary>
    /// 【2026-10-26 曾拍板「第一章可以出现支线」】当时口径：引导完成（StoryProgress.TutorialDone）即随机派定
    /// **支线岛**（洗牌袋，只掷没通关过的岛；岛定义见 SideIslandDefs，branchRoll1/branchRoll2 记岛 id 1..8）。
    /// 【2026-10-29 主人拍板改回】派岛门槛改回「通关第 1 章（第一大关）后才派」——覆盖 2026-10-26「引导即派」，
    ///   原 2026-10-23「作废」口径一并撤销；引导完成只代表可玩，不代表支线开放（见下方 EnsureForkRoll 内判据）。
    /// 通关该岛后**再次调用本方法自动派第二个岛**（岛通关结算处触发，见 BattleManager 岛结算）。
    /// 本周目最多 2 个岛（两条制）；8 岛全通后洗牌袋重置（清岛通关记录，开启新一轮）。
    /// 幂等：当前派定岛没打完、或两条已派满时直接返回，绝不重复掷。
    /// 调用点：通关第 1 章关卡（ChapterManager.OnStageComplete，外层有 currentChapter==1 护栏）
    /// 与补掷入口（AdventureUI.RefreshAvailableChapters / WorldMapPopup.RefreshAvailability）。
    /// 🔴 掷点逻辑严禁出现在 CanEnter / NextChapter / AvailableChapters 等查询函数里
    /// （它们被循环调用，会重复掷）。
    /// </summary>
    public static void EnsureForkRoll(SaveData data)
    {
        if (data == null) return;
        // 【2026-10-31 修】原第 122 行 `if (!data.HasClearedChapter(1)) return;` 会把下面的大关判定
        // 变成死代码（永远走不到），B2 后「通第 1 章」= 50 小关 → 支线岛被拖到第 2 天。
        // 现统一走 FeatureUnlock.SideIslandOpen（2026-11-27 起 = 通关第 6 关）。
        if (!FeatureUnlock.SideIslandOpen(data)) return;
        if (data.branchRoll2 != 0) return;                       // 两条已派满（两条制）
        // 当前派定的岛还没打完 → 保留不动（正在打/没打完）
        if (data.branchRoll1 != 0 && !data.HasClearedSideIsland(data.branchRoll1)) return;

        var cands = new List<int>();
        var cleared = data.clearedSideIslandIds; // 跨周目持久（一次性打完锁）；可能为 null，按空集合处理
        for (int id = 1; id <= SideIslandDefs.Count; id++)
            if (cleared == null || !cleared.Contains(id)) cands.Add(id);
        if (cands.Count == 0)
        {
            // 8 岛全通 → 洗牌袋重置：清岛通关记录，开启新一轮（所有岛重新可掷可打）
            data.ResetSideIslandClears();
            for (int id = 1; id <= SideIslandDefs.Count; id++) cands.Add(id);
            Debug.Log("[ChapterRoute] 支线岛 8 岛全通，洗牌袋重置，开启新一轮");
        }

        int pick = cands[UnityEngine.Random.Range(0, cands.Count)];
        if (data.branchRoll1 == 0) data.branchRoll1 = pick;
        else data.branchRoll2 = pick;
        SaveSystem.Instance.Save();
        Debug.Log($"[ChapterRoute] 随机派定支线岛（第 {(data.branchRoll2 != 0 ? 2 : 1)} 个）：{SideIslandDefs.Get(pick)?.name ?? "?"}（岛{pick}）");
    }

    // ============================================================
    // 查询
    // ============================================================

    /// <summary>该章的下一章候选（1 → {2,3,4}；2/3/4 → {5}；8 → 空）。</summary>
    public static List<int> NextChapters(int chapter)
    {
        EnsureLoaded();
        var result = new List<int>();
        if (TryGet(chapter, out var row))
        {
            if (row.next != null)
                for (int i = 0; i < row.next.Length; i++)
                    result.Add(row.next[i]);
            return result;
        }

        // 兜底（2026-10-23 合并方案：线性 1→8，与表口径一致）
        if (chapter >= 1 && chapter <= 7)
        {
            result.Add(chapter + 1);
            return result;
        }
        return result;
    }

    /// <summary>主线默认下一章（不看存档）；已是最后一章返回 -1（终局）。</summary>
    public static int DefaultNext(int chapter)
    {
        EnsureLoaded();
        if (TryGet(chapter, out var row) && row.next != null && row.next.Length > 0)
            return row.next[0];

        if (chapter == 1) return 2;
        for (int i = 0; i < FallbackMain.Length - 1; i++)
            if (FallbackMain[i] == chapter) return FallbackMain[i + 1];
        return -1;
    }

    /// <summary>考虑了玩家进度的下一章（2026-10-23 合并方案：主线线性，等价 DefaultNext；保留 data 参数兼容旧调用）。</summary>
    public static int NextChapter(int chapter, SaveData data)
    {
        return DefaultNext(chapter);
    }

    /// <summary>章节锁住的原因文案（等级不足优先；否则给难度锁提示）。
    /// 【2027-01-01 v2】点击章节条 / 翻章被拦时的 toast 统一走这里。</summary>
    public static string LockHint(int chapter, int diff, SaveData data)
    {
        if (data != null)
        {
            string lvHint = ActProgressionDefs.ActLevelLockHint(chapter, data.playerLevel);
            if (!string.IsNullOrEmpty(lvHint)) return lvHint;
        }
        return diff > 0 ? DiffChapterLockHint : "未开放：先通关上一章";
    }

    /// <summary>该章现在能不能进。【2027-01-01 v2】新增玩家等级门槛（ActProgressionDefs.UnlockLevelOfAct，
    /// 普通与难度共用一张表；第 1 章门槛 1 级恒过）。准入唯一出口：灰锁展示 / 点击 / 翻章 / 开始冒险都走这里。</summary>
    public static bool CanEnter(int chapter, SaveData data)
    {
        if (chapter < 1 || chapter > 8) return false;

        // 第 1 章永远开放（门槛 1 级恒过）
        if (chapter == 1) return true;

        // 【2027-01-01 v2 章节等级门槛】等级硬卡；战力只做入口软提示（不在这里拦）
        if (data != null && data.playerLevel < ActProgressionDefs.UnlockLevelOfAct(chapter)) return false;

        bool cleared(int ch) => data != null && data.HasClearedChapter(ch);

        if (TryGet(chapter, out var row))
        {
            if (row.reqCleared != null && row.reqCleared.Length > 0)
            {
                bool any = false;
                for (int i = 0; i < row.reqCleared.Length; i++)
                    if (cleared(row.reqCleared[i])) { any = true; break; }
                if (!any) return false;
            }
            // 【2026-10-23 合并方案】2/3/4 章并入主线按序解锁（reqCleared 由表给：2→1、3→2、4→3），
            // 原「chosenBranch 派定门 + needCh8Clear 门 + 支线互斥」全部退役；支线内容迁支线岛（SideIslandDefs）。
            return true;
        }

        // 兜底（与表路径同口径）
        // 【2026-10-23 合并方案】线性 1→8：每章解锁 = 通关前一章。
        if (chapter >= 2 && chapter <= 8) return cleared(chapter - 1);
        return false;
    }

    /// <summary>当前所有可进章节（升序）——冒险页箭头在这个集合内循环。</summary>
    public static List<int> AvailableChapters(SaveData data)
    {
        EnsureLoaded();
        var list = new List<int>();
        for (int ch = 1; ch <= 8; ch++)
            if (CanEnter(ch, data)) list.Add(ch);
        list.Sort();
        return list;
    }

    /// <summary>
    /// 【2026-11-05 难度落位】指定难度下所有可进章节（升序）——与 <see cref="CanEnterAtDiff"/> 同口径。
    /// 难度模式的冒险页滑动 / 箭头 / 落位都用它，避免拿普通集合把难度选中篇挤回普通篇。
    /// 纯查询，不写存档。
    /// </summary>
    public static List<int> AvailableChaptersAtDiff(int diff, SaveData data)
    {
        var list = new List<int>();
        for (int ch = 1; ch <= 8; ch++)
            if (CanEnterAtDiff(ch, diff, data)) list.Add(ch);
        list.Sort();
        return list;
    }

    /// <summary>【2026-10-23 退役】分叉点可选支线（原 2/3/4 三选一）——主线线性后最多返回 1 条，
    /// 分叉提示 UI（BuildBranchHint 的 choices.Count &lt; 2 判断）自然不再显示。保留不删（下线≠删除）。</summary>
    public static List<int> BranchChoices(SaveData data)
    {
        var list = new List<int>();
        foreach (int ch in NextChapters(1))
            if (CanEnter(ch, data)) list.Add(ch);
        list.Sort();
        return list;
    }

    // ============================================================
    // 继续 / 当前应推进的章节（2026-10-21 续）
    // ============================================================

    /// <summary>
    /// 【2026-11-05 主人拍板彻底改造】玩家当前应推进的章节——**唯一真源算法**：
    /// ① 先按 clearedStages 求真源「已开打过的最高篇」（<see cref="SaveData.FurthestProgressChapter"/>）；
    /// ② 该篇**真通关**（整篇小关全清，<see cref="SaveData.HasTrulyClearedChapter"/>）且下一篇已解锁 → 落到下一篇；
    /// ③ 否则留在本篇。
    /// 🔴 不再看「已解锁集合里第一个未通关」——历史误标（第 1 篇只通 4 座大关却标已通关）会把玩家摆回前面的篇，
    ///    正是「打完 11-1 回城变 5-4」的成因。真源 + 真通关口径对误标免疫，且永不回退。
    /// · 纯查询，严禁触发掷点 / 写存档（不要在这里调 EnsureForkRoll / SaveSystem.Save）。
    /// · 只从 ChapterRouteTable 自身与 SaveData 读，不依赖 UI 状态。
    /// </summary>
    public static int CurrentChapterToAdvance(SaveData data)
    {
        if (data == null) return 1;
        int ch = data.FurthestProgressChapter();
        if (ch < 1) ch = 1;
        if (ch > 8) ch = 8;
        if (data.HasTrulyClearedChapter(ch))
        {
            int next = DefaultNext(ch);
            if (next > 0 && CanEnter(next, data)) ch = next;
        }
        return ch;
    }

    // ============================================================
    // 难度逐章解锁（2026-10-24 主人拍板「上一章该难度没通，下一章该难度灰锁」）
    // ============================================================

    /// <summary>
    /// 难度锁定提示统一文案（主人原话口径）。冒险页 / 世界地图两处共用这一个出口，不许各写一份。
    /// </summary>
    public const string DiffChapterLockHint = "请把前面的关卡通关后开启";

    /// <summary>
    /// 该章在指定难度下能否进入：
    /// · 普通(0)：沿用路线表 CanEnter（线性 1→8，与旧口径完全一致）。
    /// · 困难/噩梦：先过全局难度门槛（**真通关**章数，GameConfig.DIFF_*_NEED_CLEARS），
    ///   再逐章把关——上一章在该难度下通关过才开下一章；第 1 章只要全局门槛过了就开。
    /// 🔴 2026-11-05：全局门槛的真源是 <see cref="SaveData.TrulyClearedChapterCount"/>（整篇小关全清），
    ///    **不是** <see cref="SaveData.ClearedChapterCount"/>（已解锁镜像，只增不减，老档误标会让难度提前开门）。
    /// 纯查询，不写存档。
    /// </summary>
    public static bool CanEnterAtDiff(int chapter, int diff, SaveData data)
    {
        if (chapter < 1 || chapter > 8) return false;
        if (diff <= 0) return CanEnter(chapter, data);

        // 【2027-01-01 v2】难度章共用同一张等级门槛表（等级不够 → 普通/困难/噩梦都进不了该章）
        if (data != null && data.playerLevel < ActProgressionDefs.UnlockLevelOfAct(chapter)) return false;

        int clearedCount = data != null ? data.TrulyClearedChapterCount() : 0;
        if (diff == 1 && clearedCount < GameConfig.DIFF_HARD_NEED_CLEARS) return false;
        if (diff == 2 && clearedCount < GameConfig.DIFF_NIGHTMARE_NEED_CLEARS) return false;
        if (chapter == 1) return true;
        // 逐章把关：上一章在该难度下通关过才开这一章。路线表的 reqCleared（线性=前一章）
        // 天然被它覆盖，不再重复查 CanEnter，避免两套口径。
        return data != null && data.HasClearedChapterAtDiff(chapter - 1, diff);
    }

    /// <summary>
    /// 指定难度下当前应推进的章——**【2026-11-05 难度隔离】与普通同一套真源算法**：
    /// ① 起点 = 该难度真源（clearedStageDiffKeys）里「已开打过的最高篇」；
    /// ② 该篇在该难度**真通关**（该难度小关全清，或该难度通关记录）且下一篇该难度可进 → 逐篇前进；
    /// ③ 否则留在本篇。
    /// 🔴 绝不读普通 clearedStages / clearedChapterIds 来推该难度的进度——
    ///    困难通关不会让普通往前走，普通进度也不能替困难落位。纯查询，不写存档。
    /// </summary>
    public static int CurrentChapterToAdvanceAtDiff(int diff, SaveData data)
    {
        if (data == null) return 1;
        if (diff <= 0) return CurrentChapterToAdvance(data);

        int ch = data.FurthestProgressChapterAtDiff(diff);
        if (ch < 1) ch = 1;
        if (ch > 8) ch = 8;
        // 只有该难度「通关记录」没有小节记录时（正常新档不会出现，写入端两者同步）：
        // 逐篇推行，直到遇到未真通关或下一章不可进。
        for (int guard = 0; guard < 8; guard++)
        {
            if (!data.HasTrulyClearedChapterAtDiff(ch, diff)) break;
            int next = ch + 1;
            if (next > 8 || !CanEnterAtDiff(next, diff, data)) break;
            ch = next;
        }
        return ch;
    }
}
