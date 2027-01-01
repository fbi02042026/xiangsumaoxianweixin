using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 冒险日志成就（A001–A017 + 第 2–8 章章节线 + 常驻线，共 101 条）：条件达成 → 可领奖（与战斗 AchievementSystem 分离）。
/// 达成时发日志里程；资源奖在日志成就页领取。
/// </summary>
public static class AdventureLogAchievements
{
    public const string ProgressForestKills = "forest_kills";
    public const string ProgressRiftEntries = "rift_entries";
    public const string ProgressLaodunBattles = "laodun_battles";
    public const string ProgressEquipPick = "equip_pick";
    public const string ProgressEnhanced = "enhanced_once";

    public struct AchReward
    {
        public int Gold;
        public int Mats;
        public int Talent;
        public int Diamond;   // 【2026-12-29 主人拍板「不要全是金币 可以有钻石或道具」】部分成就改发钻石
        public int BackpackSlots;
        /// <summary>体力上限加成。【2026-10-31 主人拍板「不要体力上限+1」后已无成就使用此字段】
        /// 发放分支保留（走 SaveData.staminaBonusMax），将来若真要开，记得 StaminaSystem.Max 会认这个加成。</summary>
        public int StaminaMax;
        public string TitleId;
        public string FrameId;
        public string SkinId;
        public string Label;
    }

    /// <summary>
    /// 【2026-10-31 主人拍板「先改文案不承诺」】成就页对玩家的奖励文案：系统没做出来的奖励一律显示这个，
    /// 不再承诺「背包扩容+1 / 限定头像框 / 皮肤」。发放分支保留（写存档字段），
    /// 等真做出系统再把对应 Label 换回真奖励名即可。
    /// <para>称号（A012）已在 2026-10-31 做完并恢复真文案，见 <see cref="TitleSystem"/>。</para>
    /// </summary>
    public const string NoRewardLabel = "（暂无奖励）";

    /// <summary>背包扩容奖励开关：系统还没做（backpackExtraSlots 只写不读）→ false，汇总 Toast 不提它。
    /// 系统做出来后置 true，并把 A007 的 Label 从 NoRewardLabel 换回「背包扩容+1」。</summary>
    const bool BackpackSlotRewardLive = false;

    public static AchReward GetReward(string id)
    {
        switch (id)
        {
            // 【2026-12-29 主人拍板】奖励档位收口：50~500 之间、取整（50/100/150/200/300），
            // 不发 25/75 这种零头；不全是金币，穿插钻石与天赋石（道具），后期可按需要调高。
            case "A001": return new AchReward { Gold = 50, Label = "金币×50" };
            case "A002": return new AchReward { Diamond = 50, Label = "钻石×50" };
            // 【2026-10-17 主人拍板】强化石暂无用途：A003/A008 原本实际发的是分解材料、文案却写强化石，
            // 现统一改成天赋石（发与文案一致，走下方 r.Talent 发放分支）。
            case "A003": return new AchReward { Talent = 5, Label = "天赋石×5" };
            case "A004": return new AchReward { Gold = 300, Label = "金币×300" };
            case "A005": return new AchReward { Gold = 200, Label = "金币×200" };
            case "A006": return new AchReward { Talent = 5, Label = "天赋石×5" };
            // 【2026-10-31 主人拍板「先改文案不承诺」】A007 背包扩容+1 / A014 限定头像框 / A015 老盾皮肤：
            // 这三套系统都还没做 —— 存档字段 backpackExtraSlots / unlockedFrameIds / unlockedSkinIds
            // 全工程**只写不读**（背包真实容量走 GameConfig.GetUnlockedBackpackRows + HeroVaultSystem；
            // 玩家头像框走 MercHireSession.PlayerFrameRarity），发出去玩家什么也看不到。
            // 文案先不承诺，发放分支原样保留。（A012 称号已做完，文案已恢复真奖励名。）
            case "A007": return new AchReward { BackpackSlots = 1, Label = NoRewardLabel };
            case "A008": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "A009": return new AchReward { Gold = 100, Label = "金币×100" };
            // 【2026-10-31 主人拍板「不要体力上限+1」】A010（进裂隙 10 次）原发体力上限 +1，
            // 现改发天赋石 ×5（与 A008/A013 同档；若后续要换别的奖励，只改这一行 + Label）。
            case "A010": return new AchReward { Diamond = 100, Label = "钻石×100" };
            case "A011": return new AchReward { Gold = 150, Label = "金币×150" };
            case "A012": return new AchReward { TitleId = "forest_untouched", Label = "称号「森林无伤者」" };
            case "A013": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "A014": return new AchReward { FrameId = "frame_nightmare", Label = NoRewardLabel };
            case "A015": return new AchReward { SkinId = "skin_laodun_rust", Label = NoRewardLabel };
            // 【2026-12-30 成就系统扩展】新增 86 条：A016/A017 + 第 2–8 章章节线 56 + 常驻线 28。
            case "A016": return new AchReward { Diamond = 10, Label = "钻石×10" };
            case "A017": return new AchReward { Diamond = 20, Label = "钻石×20" };
            // 第 2 章 · 幽冥墓园
            case "C2-01": return new AchReward { Diamond = 10, Label = "钻石×10" };
            case "C2-02": return new AchReward { Diamond = 20, Label = "钻石×20" };
            case "C2-03": return new AchReward { Talent = 5, Label = "天赋石×5" };
            case "C2-04": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "C2-05": return new AchReward { Gold = 150, Label = "金币×150" };
            case "C2-06": return new AchReward { Gold = 300, Label = "金币×300" };
            case "C2-07": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "C2-08": return new AchReward { Diamond = 50, Label = "钻石×50" };
            // 第 3 章 · 翡翠秘境
            case "C3-01": return new AchReward { Diamond = 10, Label = "钻石×10" };
            case "C3-02": return new AchReward { Diamond = 20, Label = "钻石×20" };
            case "C3-03": return new AchReward { Talent = 5, Label = "天赋石×5" };
            case "C3-04": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "C3-05": return new AchReward { Gold = 150, Label = "金币×150" };
            case "C3-06": return new AchReward { Gold = 300, Label = "金币×300" };
            case "C3-07": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "C3-08": return new AchReward { Diamond = 50, Label = "钻石×50" };
            // 第 4 章 · 晨曦草原
            case "C4-01": return new AchReward { Diamond = 10, Label = "钻石×10" };
            case "C4-02": return new AchReward { Diamond = 20, Label = "钻石×20" };
            case "C4-03": return new AchReward { Talent = 5, Label = "天赋石×5" };
            case "C4-04": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "C4-05": return new AchReward { Gold = 150, Label = "金币×150" };
            case "C4-06": return new AchReward { Gold = 300, Label = "金币×300" };
            case "C4-07": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "C4-08": return new AchReward { Diamond = 50, Label = "钻石×50" };
            // 第 5 章 · 海岛遗迹
            case "C5-01": return new AchReward { Diamond = 10, Label = "钻石×10" };
            case "C5-02": return new AchReward { Diamond = 20, Label = "钻石×20" };
            case "C5-03": return new AchReward { Talent = 5, Label = "天赋石×5" };
            case "C5-04": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "C5-05": return new AchReward { Gold = 150, Label = "金币×150" };
            case "C5-06": return new AchReward { Gold = 300, Label = "金币×300" };
            case "C5-07": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "C5-08": return new AchReward { Diamond = 50, Label = "钻石×50" };
            // 第 6 章 · 巨岩深窟
            case "C6-01": return new AchReward { Diamond = 10, Label = "钻石×10" };
            case "C6-02": return new AchReward { Diamond = 20, Label = "钻石×20" };
            case "C6-03": return new AchReward { Talent = 5, Label = "天赋石×5" };
            case "C6-04": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "C6-05": return new AchReward { Gold = 150, Label = "金币×150" };
            case "C6-06": return new AchReward { Gold = 300, Label = "金币×300" };
            case "C6-07": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "C6-08": return new AchReward { Diamond = 50, Label = "钻石×50" };
            // 第 7 章 · 赤焰炼狱
            case "C7-01": return new AchReward { Diamond = 10, Label = "钻石×10" };
            case "C7-02": return new AchReward { Diamond = 20, Label = "钻石×20" };
            case "C7-03": return new AchReward { Talent = 5, Label = "天赋石×5" };
            case "C7-04": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "C7-05": return new AchReward { Gold = 150, Label = "金币×150" };
            case "C7-06": return new AchReward { Gold = 300, Label = "金币×300" };
            case "C7-07": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "C7-08": return new AchReward { Diamond = 50, Label = "钻石×50" };
            // 第 8 章 · 永霜雪境
            case "C8-01": return new AchReward { Diamond = 10, Label = "钻石×10" };
            case "C8-02": return new AchReward { Diamond = 20, Label = "钻石×20" };
            case "C8-03": return new AchReward { Talent = 5, Label = "天赋石×5" };
            case "C8-04": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "C8-05": return new AchReward { Gold = 150, Label = "金币×150" };
            case "C8-06": return new AchReward { Gold = 300, Label = "金币×300" };
            case "C8-07": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "C8-08": return new AchReward { Diamond = 50, Label = "钻石×50" };
            // 常驻线 · 生涯
            case "career_01": return new AchReward { Gold = 100, Label = "金币×100" };
            case "career_02": return new AchReward { Gold = 200, Label = "金币×200" };
            case "career_03": return new AchReward { Diamond = 50, Label = "钻石×50" };
            case "career_04": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "career_05": return new AchReward { Gold = 150, Label = "金币×150" };
            case "career_06": return new AchReward { Diamond = 100, Label = "钻石×100" };
            // 常驻线 · 玩法
            case "play_01": return new AchReward { Gold = 150, Label = "金币×150" };
            case "play_02": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "play_03": return new AchReward { Diamond = 100, Label = "钻石×100" };
            case "play_04": return new AchReward { Gold = 100, Label = "金币×100" };
            case "play_05": return new AchReward { Diamond = 50, Label = "钻石×50" };
            case "play_06": return new AchReward { Diamond = 100, Label = "钻石×100" };
            case "play_07": return new AchReward { Gold = 200, Label = "金币×200" };
            case "play_08": return new AchReward { Diamond = 50, Label = "钻石×50" };
            // 常驻线 · 收集 / 剧情
            case "collect_01": return new AchReward { Gold = 200, Label = "金币×200" };
            case "collect_02": return new AchReward { Diamond = 100, Label = "钻石×100" };
            case "collect_03": return new AchReward { Gold = 150, Label = "金币×150" };
            case "collect_04": return new AchReward { Diamond = 100, Label = "钻石×100" };
            case "collect_05": return new AchReward { Gold = 150, Label = "金币×150" };
            case "collect_06": return new AchReward { Gold = 300, Label = "金币×300" };
            case "collect_07": return new AchReward { Diamond = 50, Label = "钻石×50" };
            case "collect_08": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "story_01": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "story_02": return new AchReward { Gold = 200, Label = "金币×200" };
            case "story_03": return new AchReward { Diamond = 100, Label = "钻石×100" };
            case "story_04": return new AchReward { Gold = 100, Label = "金币×100" };
            case "story_05": return new AchReward { Talent = 10, Label = "天赋石×10" };
            case "story_06": return new AchReward { Diamond = 50, Label = "钻石×50" };
            default: return new AchReward { Label = "" };
        }
    }

    public static int GetProgress(string key)
    {
        var dict = SaveSystem.Instance?.Data?.logAchProgress;
        if (dict == null || string.IsNullOrEmpty(key)) return 0;
        return dict.TryGetValue(key, out int n) ? n : 0;
    }

    public static void AddProgress(string key, int add = 1, bool evaluate = true)
    {
        if (string.IsNullOrEmpty(key) || add == 0) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.logAchProgress ??= new Dictionary<string, int>();
        data.logAchProgress.TryGetValue(key, out int cur);
        data.logAchProgress[key] = cur + add;
        if (evaluate) EvaluateAll();
        else SaveSystem.Instance.Save();
    }

    public static void SetProgressAtLeast(string key, int value, bool evaluate = true)
    {
        if (string.IsNullOrEmpty(key)) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.logAchProgress ??= new Dictionary<string, int>();
        data.logAchProgress.TryGetValue(key, out int cur);
        if (value <= cur) return;
        data.logAchProgress[key] = value;
        if (evaluate) EvaluateAll();
        else SaveSystem.Instance.Save();
    }

    public static bool IsCompleted(string id)
    {
        var set = SaveSystem.Instance?.Data?.completedLogAchIds;
        return set != null && !string.IsNullOrEmpty(id) && set.Contains(id);
    }

    public static bool IsClaimed(string id)
    {
        var set = SaveSystem.Instance?.Data?.claimedLogAchIds;
        return set != null && !string.IsNullOrEmpty(id) && set.Contains(id);
    }

    public static bool CanClaim(string id) => IsCompleted(id) && !IsClaimed(id);

    public static bool HasUnclaimed()
    {
        var list = AdventureLogCatalog.Achievements;
        for (int i = 0; i < list.Length; i++)
        {
            if (CanClaim(list[i].Id)) return true;
        }
        return false;
    }

    public static bool CheckCondition(string id)
    {
        var data = SaveSystem.Instance?.Data;
        switch (id)
        {
            case "A001": return StoryProgress.TutorialDone;
            case "A002": return GetProgress("evacuated") > 0;
            case "A003": return GetProgress("died") > 0;
            case "A004": return GetProgress(ProgressForestKills) >= 100;
            case "A005": return GetProgress("elite_kill") > 0;
            case "A006": return GetProgress("boss_ch1") > 0 || AdventureLogCatalog.ChapterCleared(1);
            case "A007": return GetProgress(ProgressEquipPick) >= 50
                               || AdventureLogCatalog.AchProgress("equip_collect_50") >= 50
                               || AdventureLogCatalog.AchDone("equip_collect_50");
            case "A008": return GetProgress(ProgressEnhanced) > 0;
            case "A009": return GetProgress("merc_recruited") > 0
                               || AdventureLogCatalog.HasMerc("dunbing101")
                               || AdventureLogCatalog.HasMerc("dunbing102")
                               || AdventureLogCatalog.HasMerc("gongshou101")
                               || AdventureLogCatalog.HasMerc("kuangzhan101")
                               || AdventureLogCatalog.HasMerc("naima101");
            case "A010": return GetProgress(ProgressRiftEntries) >= 10;
            case "A011": return GetProgress("gold_run_10k") > 0;
            case "A012": return GetProgress("perfect_ch1") > 0;
            case "A013": return (data?.ch1BestClearDifficulty ?? -1) >= 1;
            case "A014": return (data?.ch1BestClearDifficulty ?? -1) >= 2;
            case "A015": return GetProgress(ProgressLaodunBattles) >= 20;
            // 【2026-12-30 成就系统扩展】新增 86 条（全部走现有存档字段，零新字段/零新钩子）
            case "A016": return data != null && data.HasStageCleared(1, 2);
            case "A017": return data != null && data.HasStageCleared(1, 7);
            // 第 2 章 · 幽冥墓园（M201–M212，小 Boss M210 / 大 Boss M212）
            case "C2-01": return data != null && data.HasStageCleared(2, 2);
            case "C2-02": return data != null && data.HasStageCleared(2, 7);
            case "C2-03": return data?.defeatedMonsterIds?.Contains("M210") == true;
            case "C2-04": return data?.defeatedMonsterIds?.Contains("M212") == true;
            case "C2-05": return CountChapterMonsterDefeated(2) >= 3;
            case "C2-06": return data != null && data.HasTrulyClearedChapter(2);
            case "C2-07": return data != null && data.HasTrulyClearedChapterAtDiff(2, 1);
            case "C2-08": return data != null && data.HasTrulyClearedChapterAtDiff(2, 2);
            // 第 3 章 · 翡翠秘境（M101–M112，小 Boss M110 / 大 Boss M112）
            case "C3-01": return data != null && data.HasStageCleared(3, 2);
            case "C3-02": return data != null && data.HasStageCleared(3, 7);
            case "C3-03": return data?.defeatedMonsterIds?.Contains("M110") == true;
            case "C3-04": return data?.defeatedMonsterIds?.Contains("M112") == true;
            case "C3-05": return CountChapterMonsterDefeated(3) >= 3;
            case "C3-06": return data != null && data.HasTrulyClearedChapter(3);
            case "C3-07": return data != null && data.HasTrulyClearedChapterAtDiff(3, 1);
            case "C3-08": return data != null && data.HasTrulyClearedChapterAtDiff(3, 2);
            // 第 4 章 · 晨曦草原（M401–M412，小 Boss M410 / 大 Boss M412）
            case "C4-01": return data != null && data.HasStageCleared(4, 2);
            case "C4-02": return data != null && data.HasStageCleared(4, 7);
            case "C4-03": return data?.defeatedMonsterIds?.Contains("M410") == true;
            case "C4-04": return data?.defeatedMonsterIds?.Contains("M412") == true;
            case "C4-05": return CountChapterMonsterDefeated(4) >= 3;
            case "C4-06": return data != null && data.HasTrulyClearedChapter(4);
            case "C4-07": return data != null && data.HasTrulyClearedChapterAtDiff(4, 1);
            case "C4-08": return data != null && data.HasTrulyClearedChapterAtDiff(4, 2);
            // 第 5 章 · 海岛遗迹（M301–M312，小 Boss M310 / 大 Boss M312）
            case "C5-01": return data != null && data.HasStageCleared(5, 2);
            case "C5-02": return data != null && data.HasStageCleared(5, 7);
            case "C5-03": return data?.defeatedMonsterIds?.Contains("M310") == true;
            case "C5-04": return data?.defeatedMonsterIds?.Contains("M312") == true;
            case "C5-05": return CountChapterMonsterDefeated(5) >= 3;
            case "C5-06": return data != null && data.HasTrulyClearedChapter(5);
            case "C5-07": return data != null && data.HasTrulyClearedChapterAtDiff(5, 1);
            case "C5-08": return data != null && data.HasTrulyClearedChapterAtDiff(5, 2);
            // 第 6 章 · 巨岩深窟（M501–M512，小 Boss M510 / 大 Boss M512）
            case "C6-01": return data != null && data.HasStageCleared(6, 2);
            case "C6-02": return data != null && data.HasStageCleared(6, 7);
            case "C6-03": return data?.defeatedMonsterIds?.Contains("M510") == true;
            case "C6-04": return data?.defeatedMonsterIds?.Contains("M512") == true;
            case "C6-05": return CountChapterMonsterDefeated(6) >= 3;
            case "C6-06": return data != null && data.HasTrulyClearedChapter(6);
            case "C6-07": return data != null && data.HasTrulyClearedChapterAtDiff(6, 1);
            case "C6-08": return data != null && data.HasTrulyClearedChapterAtDiff(6, 2);
            // 第 7 章 · 赤焰炼狱（M601–M612，小 Boss M610 / 大 Boss M612）
            case "C7-01": return data != null && data.HasStageCleared(7, 2);
            case "C7-02": return data != null && data.HasStageCleared(7, 7);
            case "C7-03": return data?.defeatedMonsterIds?.Contains("M610") == true;
            case "C7-04": return data?.defeatedMonsterIds?.Contains("M612") == true;
            case "C7-05": return CountChapterMonsterDefeated(7) >= 3;
            case "C7-06": return data != null && data.HasTrulyClearedChapter(7);
            case "C7-07": return data != null && data.HasTrulyClearedChapterAtDiff(7, 1);
            case "C7-08": return data != null && data.HasTrulyClearedChapterAtDiff(7, 2);
            // 第 8 章 · 永霜雪境（M701–M712，小 Boss M710 / 大 Boss M712）
            case "C8-01": return data != null && data.HasStageCleared(8, 2);
            case "C8-02": return data != null && data.HasStageCleared(8, 7);
            case "C8-03": return data?.defeatedMonsterIds?.Contains("M710") == true;
            case "C8-04": return data?.defeatedMonsterIds?.Contains("M712") == true;
            case "C8-05": return CountChapterMonsterDefeated(8) >= 3;
            case "C8-06": return data != null && data.HasTrulyClearedChapter(8);
            case "C8-07": return data != null && data.HasTrulyClearedChapterAtDiff(8, 1);
            case "C8-08": return data != null && data.HasTrulyClearedChapterAtDiff(8, 2);
            // 常驻线 · 生涯
            case "career_01": return data != null && data.playerLevel >= 5;
            case "career_02": return data != null && data.playerLevel >= 15;
            case "career_03": return data != null && data.playerLevel >= 30;
            case "career_04": return data != null && data.playerLevel >= 50;
            case "career_05": return data != null && data.talentClickTotal >= 10;
            case "career_06": return data != null && data.talentClickTotal >= 30;
            // 常驻线 · 玩法
            case "play_01": return data != null && data.endlessRiftBestStage >= 10;
            case "play_02": return data != null && data.endlessRiftBestStage >= 20;
            case "play_03": return data != null && data.endlessRiftBestStage >= 30;
            case "play_04": return data != null && data.arenaBattlesTotal >= 10;
            case "play_05": return data != null && data.arenaBattlesTotal >= 50;
            case "play_06": return data != null && data.arenaPlayerPos >= 0 && data.arenaPlayerPos < 10;
            case "play_07": return (data?.clearedSideIslandIds?.Count ?? 0) >= 3;
            case "play_08": return data != null && data.HasClearedAllSideIslands();
            // 常驻线 · 收集 / 剧情
            case "collect_01": return (data?.defeatedMonsterIds?.Count ?? 0) >= 30;
            case "collect_02": return (data?.defeatedMonsterIds?.Count ?? 0) >= 60;
            case "collect_03": return (data?.seenMercIds?.Count ?? 0) >= 12;
            case "collect_04": return (data?.seenMercIds?.Count ?? 0) >= 20;
            case "collect_05": return (data?.petUnlocked?.Count ?? 0) >= 3;
            case "collect_06": return GetProgress(ProgressEquipPick) >= 100;
            case "collect_07": return GetProgress(AdventureLogCatalog.ProgressShopSpend) >= 1000;
            case "collect_08": return GetProgress(AdventureLogCatalog.ProgressShopSpend) >= 3000;
            case "story_01": return CountMainUnlocked() >= 9;
            case "story_02": return CountSideUnlocked() >= 5;
            case "story_03": return (data?.seenEndingIds?.Count ?? 0) >= 2;
            case "story_04": return data != null && data.tavernGossipCount >= 20;
            case "story_05": return (data?.favorBondClearedIds?.Count ?? 0) >= 1;
            case "story_06": return (data?.favorBondClearedIds?.Count ?? 0) >= 3;
            default: return false;
        }
    }

    /// <summary>【2026-12-30 成就系统扩展】见闻判定：按 §3.2 显式 M 区间统计命中种数（禁止拼 M+章号前缀）。</summary>
    static int CountChapterMonsterDefeated(int chapter)
    {
        int lo, hi;
        switch (chapter)
        {
            case 2: lo = 201; hi = 212; break;
            case 3: lo = 101; hi = 112; break;
            case 4: lo = 401; hi = 412; break;
            case 5: lo = 301; hi = 312; break;
            case 6: lo = 501; hi = 512; break;
            case 7: lo = 601; hi = 612; break;
            case 8: lo = 701; hi = 712; break;
            default: return 0;
        }
        var set = SaveSystem.Instance?.Data?.defeatedMonsterIds;
        if (set == null) return 0;
        int n = 0;
        foreach (var id in set)
        {
            if (string.IsNullOrEmpty(id) || id[0] != 'M') continue;
            if (!int.TryParse(id.Substring(1), out int num)) continue;
            if (num >= lo && num <= hi) n++;
        }
        return n;
    }

    /// <summary>【2026-12-30 成就系统扩展】主线图鉴已解锁条数（必须走派生判定 MainUnlocked，禁止读 completedMainEntries）。</summary>
    static int CountMainUnlocked()
    {
        var list = AdventureLogCatalog.Main;
        if (list == null) return 0;
        int n = 0;
        for (int i = 0; i < list.Length; i++)
        {
            if (AdventureLogCatalog.MainUnlocked(list[i])) n++;
        }
        return n;
    }

    /// <summary>【2026-12-30 成就系统扩展】支线图鉴已解锁条数（派生判定 SideUnlocked）。</summary>
    static int CountSideUnlocked()
    {
        var list = AdventureLogCatalog.Side;
        if (list == null) return 0;
        int n = 0;
        for (int i = 0; i < list.Length; i++)
        {
            if (AdventureLogCatalog.SideUnlocked(list[i])) n++;
        }
        return n;
    }

    public static string FormatProgress(string id)
    {
        switch (id)
        {
            case "A004": return $"{Mathf.Min(100, GetProgress(ProgressForestKills))}/100";
            case "A007": return $"{Mathf.Min(50, GetProgress(ProgressEquipPick))}/50";
            case "A010": return $"{Mathf.Min(10, GetProgress(ProgressRiftEntries))}/10";
            case "A015": return $"{Mathf.Min(20, GetProgress(ProgressLaodunBattles))}/20";
            // 【2026-12-30 成就系统扩展】常驻线数值进度（x/目标）；一次阈值类（play_06/play_08/story_05 及章节线）走默认分支
            case "career_01": return $"{Mathf.Min(5, SaveSystem.Instance?.Data?.playerLevel ?? 0)}/5";
            case "career_02": return $"{Mathf.Min(15, SaveSystem.Instance?.Data?.playerLevel ?? 0)}/15";
            case "career_03": return $"{Mathf.Min(30, SaveSystem.Instance?.Data?.playerLevel ?? 0)}/30";
            case "career_04": return $"{Mathf.Min(50, SaveSystem.Instance?.Data?.playerLevel ?? 0)}/50";
            case "career_05": return $"{System.Math.Min(10L, SaveSystem.Instance?.Data?.talentClickTotal ?? 0L)}/10";
            case "career_06": return $"{System.Math.Min(30L, SaveSystem.Instance?.Data?.talentClickTotal ?? 0L)}/30";
            case "play_01": return $"{Mathf.Min(10, SaveSystem.Instance?.Data?.endlessRiftBestStage ?? 0)}/10";
            case "play_02": return $"{Mathf.Min(20, SaveSystem.Instance?.Data?.endlessRiftBestStage ?? 0)}/20";
            case "play_03": return $"{Mathf.Min(30, SaveSystem.Instance?.Data?.endlessRiftBestStage ?? 0)}/30";
            case "play_04": return $"{Mathf.Min(10, SaveSystem.Instance?.Data?.arenaBattlesTotal ?? 0)}/10";
            case "play_05": return $"{Mathf.Min(50, SaveSystem.Instance?.Data?.arenaBattlesTotal ?? 0)}/50";
            case "play_07": return $"{Mathf.Min(3, SaveSystem.Instance?.Data?.clearedSideIslandIds?.Count ?? 0)}/3";
            case "collect_01": return $"{Mathf.Min(30, SaveSystem.Instance?.Data?.defeatedMonsterIds?.Count ?? 0)}/30";
            case "collect_02": return $"{Mathf.Min(60, SaveSystem.Instance?.Data?.defeatedMonsterIds?.Count ?? 0)}/60";
            case "collect_03": return $"{Mathf.Min(12, SaveSystem.Instance?.Data?.seenMercIds?.Count ?? 0)}/12";
            case "collect_04": return $"{Mathf.Min(20, SaveSystem.Instance?.Data?.seenMercIds?.Count ?? 0)}/20";
            case "collect_05": return $"{Mathf.Min(3, SaveSystem.Instance?.Data?.petUnlocked?.Count ?? 0)}/3";
            case "collect_06": return $"{Mathf.Min(100, GetProgress(ProgressEquipPick))}/100";
            case "collect_07": return $"{Mathf.Min(1000, GetProgress(AdventureLogCatalog.ProgressShopSpend))}/1000";
            case "collect_08": return $"{Mathf.Min(3000, GetProgress(AdventureLogCatalog.ProgressShopSpend))}/3000";
            case "story_01": return $"{Mathf.Min(9, CountMainUnlocked())}/9";
            case "story_02": return $"{Mathf.Min(5, CountSideUnlocked())}/5";
            case "story_03": return $"{Mathf.Min(2, SaveSystem.Instance?.Data?.seenEndingIds?.Count ?? 0)}/2";
            case "story_04": return $"{Mathf.Min(20, SaveSystem.Instance?.Data?.tavernGossipCount ?? 0)}/20";
            case "story_06": return $"{Mathf.Min(3, SaveSystem.Instance?.Data?.favorBondClearedIds?.Count ?? 0)}/3";
            default:
                if (IsCompleted(id)) return "已完成";
                if (IsClaimed(id)) return "已领取";
                return "0/1";
        }
    }

    /// <summary>扫描全部成就，新达成则记完成并发里程、Toast。</summary>
    public static void EvaluateAll()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.completedLogAchIds ??= new HashSet<string>();
        var list = AdventureLogCatalog.Achievements;
        bool any = false;
        bool notify = false;
        for (int i = 0; i < list.Length; i++)
        {
            string id = list[i].Id;
            if (data.completedLogAchIds.Contains(id)) continue;
            if (!CheckCondition(id)) continue;
            data.completedLogAchIds.Add(id);
            // 【2026-12-29 主人拍板「改成按成就」】里程点数改到领取成就时发放（见 Claim）：
            // 达成时不再静默入账，否则战斗里达成（提示被屏蔽）玩家会以为成就根本没有里程点数。
            any = true;
            // 【2026-10-27 主人拍板】「见习冒险者」（完成新手引导）不再弹达成提示：
            // 它必然在引导收尾瞬间自动达成，提示会跟「教完了」气泡/每日登录弹窗抢屏（主人截图实锤）。
            // 只静默入账，冒险日志成就页照常可领。
            if (ShouldToastOnComplete(id))
                notify = true;
        }
        if (any)
        {
            SaveSystem.Instance.Save();
            RefreshRedDots();
            // 【2027-01-01 主人需求「改成左侧滑出来的 只写有新的成就」】达成提示改左侧滑入横幅，
            // 文案固定「有新的成就」，不写成就名；一次扫出多个也只弹一条。
            // 有对话/头顶气泡时沿用旧 toast 的压制口径，直接跳过（成就照常入账 + 红点）。
            if (notify && !GlobalToastUI.AnyBubbleShowing)
                AchievementDoneToast.Show();
        }
        else
            SaveSystem.Instance.Save();
        TryAutoCompleteSides();
    }

    /// <summary>【2026-12-30 成就系统扩展】达成 Toast 白名单：
    /// 现有 A001 保持静默、A002–A015 保持弹；新增条目只弹 A016/A017 与章节线的大 Boss(-04)/全通(-06)/困难(-07)/噩梦(-08)，
    /// 见闻与常驻线（career/play/collect/story）只静默置完成 + 亮红点。</summary>
    static bool ShouldToastOnComplete(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        if (id == "A001") return false;
        if (id.StartsWith("A")) return true;          // A002–A015 原行为 + A016/A017
        if (id.StartsWith("C") && (id.EndsWith("-04") || id.EndsWith("-06")
                                || id.EndsWith("-07") || id.EndsWith("-08")))
            return true;
        return false;
    }

    static void TryAutoCompleteSides()
    {
        var list = AdventureLogCatalog.Side;
        for (int i = 0; i < list.Length; i++)
        {
            var e = list[i];
            if (!AdventureLogCatalog.SideUnlocked(e)) continue;
            AdventureCodex.CompleteSide(e.Id);
        }
    }

    /// <summary>该成就领取时可获得的里程点数（成就卡片奖励文案与领取发放共用同一口径）。
    /// 【2026-12-29 修】必须走与 AdventureLogMileage.GrantAchievement 内同一换算 PointsForAchievementPoints：
    /// 原先直接返回 MileageTier 原值，A006/A007/A010/A011（档位 20）卡片写 +20、实发只有 +10（主人拍板：统一按 10 发）。</summary>
    public static int GetMileagePoints(string id) => AdventureLogMileage.PointsForAchievementPoints(MileageTier(id));

    static int MileageTier(string id)
    {
        // 挑战/社交偏稀有
        if (id == "A012" || id == "A013" || id == "A014" || id == "A015") return 50;
        if (id == "A006" || id == "A007" || id == "A010" || id == "A011") return 20;
        return 10;
    }

    public static bool Claim(string id) => Claim(id, notify: true);

    /// <summary>
    /// 单个领取。<paramref name="notify"/> = false 时不弹单条 Toast —— 批量领取用，
    /// 避免 N 条 Toast 被最后一条汇总覆盖（2026-10-31 主人报「只说了领取了4个成就奖励，没说是什么」）。
    /// </summary>
    public static bool Claim(string id, bool notify) => ClaimInternal(id, notify, out _);

    static bool ClaimInternal(string id, bool notify, out int mileageGranted)
    {
        mileageGranted = 0;
        if (!CanClaim(id)) return false;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        data.claimedLogAchIds ??= new HashSet<string>();
        if (!data.claimedLogAchIds.Add(id)) return false;

        var r = GetReward(id);
        // 【2026-12-29 主人拍板「改成按成就」】里程点数改为领取成就时发放（达成时不再静默发），
        // 静默入账：里程点数统一写进领取 toast（单条 / 一键汇总都带上），不另弹「里程点数 +N」跟它打架。
        // 防重沿用 "ach:"+id 键：老存档已在达成时发过的成就领取时返回 0，不重复发。
        mileageGranted = AdventureLogMileage.GrantAchievement(id, GetMileagePoints(id), silent: true, save: false);
        // 【2026-12-29 主人拍板】冒险日志内领取一律只弹 toast：资源入账静默，
        // 单条 / 汇总都由 RewardPopupUI.ShowClaimRewards 合并成一条「获得 …」toast，不再弹「获得奖励」窗；
        // 此处 notify 必须为 false，否则 toast 重叠。
        if (r.Gold > 0)
            ResourceWallet.Add(ResourceWallet.ResourceType.Gold, r.Gold, save: false, notify: false);
        if (r.Diamond > 0)
            ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, r.Diamond, save: false, notify: false);
        if (r.Mats > 0)
            ResourceWallet.Add(ResourceWallet.ResourceType.DecomposeMat, r.Mats, save: false, notify: false);
        if (r.Talent > 0)
            ResourceWallet.Add(ResourceWallet.ResourceType.TalentPoint, r.Talent, save: false, notify: false);
        if (r.BackpackSlots > 0)
            data.backpackExtraSlots += r.BackpackSlots;
        if (r.StaminaMax > 0)
            data.staminaBonusMax += r.StaminaMax;
        // 称号：走 TitleSystem 唯一出口（解锁 + 按稀有度自动切换头顶展示，规则在那边）。
        // 这里 notify:false —— 单条 / 汇总 Toast 由本类统一弹，别重复刷屏。
        if (!string.IsNullOrEmpty(r.TitleId))
            TitleSystem.Unlock(r.TitleId, notify: false);
        if (!string.IsNullOrEmpty(r.FrameId))
        {
            data.unlockedFrameIds ??= new HashSet<string>();
            data.unlockedFrameIds.Add(r.FrameId);
        }
        if (!string.IsNullOrEmpty(r.SkinId))
        {
            data.unlockedSkinIds ??= new HashSet<string>();
            data.unlockedSkinIds.Add(r.SkinId);
        }

        SaveSystem.Instance.Save();
        RefreshRedDots();
        if (notify)
        {
            // 【2026-12-29 主人拍板】冒险日志内领取只弹 toast（不再弹「获得奖励」窗）；
            // 资源按数值、称号这类非资源奖励按名字并入同一条「获得 …」。
            bool hasResource = r.Gold > 0 || r.Diamond > 0 || r.Mats > 0 || r.Talent > 0;
            string extra = hasResource || r.Label == NoRewardLabel ? null : r.Label;
            var extras = new List<string>();
            if (mileageGranted > 0) extras.Add("里程点数 +" + mileageGranted);
            if (!string.IsNullOrEmpty(extra)) extras.Add(extra);
            RewardPopupUI.ShowClaimRewards(r.Gold, r.Mats, r.Talent, r.Diamond,
                extras.Count > 0 ? extras.ToArray() : null);
        }
        return true;
    }

    /// <summary>
    /// 一键领取。2026-10-31 主人报「只说了领取 4 个成就奖励，没说是什么」：
    /// 旧版逐条 Claim 各弹一条（瞬时被下一条顶掉），最后只剩个数量。现在改成
    /// 逐条静默入账 → 汇总成一条「领到了什么」，同类数量合并（金币/天赋石…），
    /// 称号/头像框/皮肤这类唯一奖励按名字列出。
    /// </summary>
    public static int ClaimAll(out string summary)
    {
        summary = "";
        int n = 0;
        int gold = 0, mats = 0, talent = 0, diamond = 0, slots = 0, stamina = 0, mileage = 0;
        int none = 0;                 // 领了但系统没做、实际发不出东西的条数（Label = NoRewardLabel）
        var special = new List<string>();

        var list = AdventureLogCatalog.Achievements;
        for (int i = 0; i < list.Length; i++)
        {
            string id = list[i].Id;
            if (!ClaimInternal(id, notify: false, out int m)) continue;
            n++;
            mileage += m;
            var r = GetReward(id);
            gold += r.Gold;
            mats += r.Mats;
            talent += r.Talent;
            diamond += r.Diamond;
            slots += r.BackpackSlots;
            stamina += r.StaminaMax;
            if (r.Label == NoRewardLabel) { if (m <= 0) none++; continue; }
            if (!string.IsNullOrEmpty(r.TitleId) || !string.IsNullOrEmpty(r.FrameId)
                || !string.IsNullOrEmpty(r.SkinId))
            {
                string label = string.IsNullOrEmpty(r.Label) ? "限定奖励" : r.Label;
                if (!special.Contains(label)) special.Add(label);
            }
        }
        if (n <= 0) return 0;

        var sb = new StringBuilder();
        sb.Append("领取 ").Append(n).Append(" 个成就奖励：");
        bool first = true;
        void Append(string part)
        {
            if (!first) sb.Append('、');
            sb.Append(part);
            first = false;
        }
        if (gold > 0) Append("金币×" + gold);
        if (diamond > 0) Append("钻石×" + diamond);
        if (mats > 0) Append("分解材料×" + mats);
        if (talent > 0) Append("天赋石×" + talent);
        if (mileage > 0) Append("里程点数×" + mileage);
        // 2026-10-31：背包扩容系统未做（backpackExtraSlots 只写不读），先不写进汇总免得骗人；
        // 系统真做出来后把 BackpackSlotRewardLive 置 true，同时把 A007 的 Label 改回真奖励名。
        if (BackpackSlotRewardLive && slots > 0) Append("背包扩容+" + slots);
        if (stamina > 0) Append("体力上限+" + stamina);
        for (int i = 0; i < special.Count; i++) Append(special[i]);
        if (first)
            sb.Append(NoRewardLabel);                       // 一条真东西都没有
        else if (none > 0)
            sb.Append("、另 ").Append(none).Append(" 项暂无奖励");
        summary = sb.ToString();
        // 【2026-12-29 主人拍板】冒险日志内领取只弹 toast：一键全领也只弹这一条汇总，不再弹「获得奖励」窗
        UIManager.Instance?.ShowToast(summary, true);
        return n;
    }

    public static int ClaimAll() => ClaimAll(out _);

    public static void RefreshRedDots()
    {
        // 单一出口：成就页红点只看「成就可领」，里程等级走世界页红点
        // （2026-11-13 碎片合成整体下线，不再有碎片可合成红点）。
        // 2026-10-31 主人报「领取后标签上的提示还在」—— 旧版这里用宽口径
        // （成就可领 || 里程可领），成就是领完了但里程等级还能领，标签红点就一直不灭。
        AdventureCodex.RefreshRedDots();
    }

    // ---- 事件钩子 ----

    public static void OnTutorialDone()
    {
        EvaluateAll();
    }

    public static void OnEvacuated(bool tutorial)
    {
        AddProgress("evacuated", 1);
    }

    public static void OnDied()
    {
        AddProgress("died", 1);
    }

    public static void OnRiftEntered()
    {
        AddProgress(ProgressRiftEntries, 1);
    }

    public static void OnMonsterKilled(Monster m, int chapter)
    {
        if (m == null) return;
        if (chapter <= 1)
            AddProgress(ProgressForestKills, 1, evaluate: false);
        if (m.IsEliteWave)
            AddProgress("elite_kill", 1, evaluate: false);
        if (m.IsBossUnit && chapter <= 1)
            AddProgress("boss_ch1", 1, evaluate: false);
        EvaluateAll();
    }

    public static void OnEquipPicked()
    {
        AddProgress(ProgressEquipPick, 1);
    }

    public static void OnEnhanced()
    {
        SetProgressAtLeast(ProgressEnhanced, 1);
    }

    public static void OnMercRecruited()
    {
        SetProgressAtLeast("merc_recruited", 1);
    }

    /// <summary>
    /// 【2026-10-24 建立；2026-10-31 商店整体删除后更新】金币消费累计唯一出口（S005 ≥1000 / S010 ≥3000 喂食口）。
    /// 口径：**金币消费**——商店（ShopUI / ShopSystem）已于 2026-10-31 整体删除，
    /// 当前唯一活跃的金币出口是酒馆招募（招募普通佣兵扣费）。
    /// 唯一喂食点：UI/MercenaryRecruitPopupUI.Actions.TryHireOffer（招募金币扣费）。
    /// 局内抽奖币池（战斗内金币镜像，出局清零）不算——那是另一套账（铁律 33）。
    /// </summary>
    public static void OnShopGoldSpent(long amount)
    {
        if (amount <= 0) return;
        AddProgress(AdventureLogCatalog.ProgressShopSpend,
            (int)System.Math.Min(amount, int.MaxValue), evaluate: false);
    }

    /// <summary>
    /// 【2026-10-24 主人拍板「钩子肯定需要」】佣兵参战计数喂食口（V2.0 落地清单 N-1 欠账）：
    /// S006 米娅(H005) / S007 布罗克(H007) / S008 路加(H011) 的「累计参战 10 次」条件。
    /// 唯一出口：两条入场路径（常规肉鸽局 Systems/RunDraftDirector.RecruitMerc 入队、
    /// 城镇酒馆旧路径 Managers/BattleManager.SpawnMercenaries）都调这里，别处不许直接写进度键。
    /// </summary>
    public static void OnMercBattled(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return;
        string resolved = MercRosterDefs.ResolveHireId(hireId) ?? hireId;
        AddProgress(AdventureLogCatalog.MercBattleKey(resolved), 1, evaluate: false);
    }

    public static void OnLaodunBattled()
    {
        AddProgress(ProgressLaodunBattles, 1);
        // 【2026-10-24 主人拍板「钩子肯定需要」】S015「老盾的盾纹（好感度达到 20）」喂食口：
        // NpcLaoDun 羁绊此前 0 来源、S015 永锁。口径：与老盾并肩每打一场好感 +1（与参战计数同源同拍，
        // 20 场解锁），语义 = 「一起打出来的交情」。若主人要改来源（如酒馆互动）只改这里。
        StoryProgress.AddBond(StoryProgress.NpcLaoDun, 1);
    }

    public static void OnRunGoldPeak(long gold)
    {
        // 2026-09-15 产出去零：10000 → 1000。
        // 去零后单局峰值：第1章满关 ≈690 金，第8章满关 ≈1070 金，困难/噩梦 ×1.35/1.8 才更容易破千。
        // 阈值定 1000 = 「第 5 章困难或第 8 章普通打满一局」，是个需要真打的中期成就，不是白送。
        if (gold >= 1000)
            SetProgressAtLeast("gold_run_10k", 1);
    }

    public static void OnChapterCleared(int chapter, int difficulty, bool perfectNoDamage)
    {
        if (chapter != 1) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        if (difficulty > data.ch1BestClearDifficulty)
            data.ch1BestClearDifficulty = difficulty;
        if (perfectNoDamage && difficulty == 0)
            SetProgressAtLeast("perfect_ch1", 1, evaluate: false);
        AdventureCodex.CompleteMain("C1Z");
        AdventureCodex.CompleteMain("C1G");
        EvaluateAll();
    }
}
