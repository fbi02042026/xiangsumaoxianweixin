using System;
using UnityEngine;

// 活动副本规则（纯位移自 BattleModes.cs 拆出，无逻辑改动）
/// <summary>
/// 活动副本规则（2026-10-23 主人拍板「活动副本一拆二」+ 2026-10-24 主人拍板
/// 「金币是1 3 6 徽记是2 4 7 都是2次 每次10体力」+「卷轴：第三章通关开启 · 每周五 · 每次15体力 · 2次」）：
/// 开放日 = 金币副本 每周一/三/六；徽记副本 每周二/四/日；卷轴副本 每周五
/// （开放日口径 = 主人预制体横条 Info 文案，三本周一至周日每天恰有一本开放）。
/// 开放日按<b>本地时间</b>判定（玩家感知的「今天」）；
/// 次数日键仍走 UTC（照 <see cref="EndlessRiftRules.EnsureDay"/> 口径）。
/// 三本每日各 2 次（各自独立计数），进本 = 次数 + 体力一起扣（TryConsumeEnter 内含提示）。
/// </summary>
public static class ActivityDungeonRules
{
    /// <summary>
    /// 活动副本测试总闸（2026-10-31 主人拍板：活动副本先全部开放测试）。
    /// true = 三本不区分开放日、进本不看章节通关门槛、三难度全开，方便随时进任意副本/难度测试；
    /// 显示层不受此闸旁路（主人「没达到开放条件的不要显示」），每日次数与体力消耗照常计。
    /// 【2026-11-07 主人拍板】正式包改回 false：按开放日（金=一三六 / 徽=二四日 / 卷=五 / 礼=六）
    /// + 章节门槛 + 难度逐级解锁。要回测试期把这一个值改回 true 即可，别在别处另开旁路。
    /// </summary>
    public const bool TEST_OPEN_ALL = false;

    /// <summary>每日进入次数（2026-10-24 主人拍板「都是2次」，三本各自独立计数）。</summary>
    public const int DAILY_TRIES = 2;

    /// <summary>金币/徽记进本体力（2026-10-24 主人拍板「每次10体力」，两本同价）。</summary>
    public const int ENTRY_STAMINA_COST = 10;

    /// <summary>卷轴副本进本体力（2026-10-24 主人拍板「15体力」）。</summary>
    public const int SCROLL_ENTRY_STAMINA_COST = 15;

    /// <summary>
    /// 进本体力和开放日按种类分流（体力单一出口，Interaction/Detail/StaminaSystem 都问这里）。
    /// 礼物副本照金币/徽记同价 10 体力（2026-10-26 拍板未单独给价，先按同价口径，要改改这里）。
    /// </summary>
    public static int EntryStaminaCost(ActivityDungeonKind kind)
        => kind == ActivityDungeonKind.Scroll ? SCROLL_ENTRY_STAMINA_COST : ENTRY_STAMINA_COST;

    /// <summary>该种类副本今天是否开放（本地时间判定；测试总闸打开时恒开放）。</summary>
    public static bool IsOpenToday(ActivityDungeonKind kind)
    {
        if (TEST_OPEN_ALL) return true;   // 测试期总闸：随时可进
        var d = DateTime.Now.DayOfWeek;
        switch (kind)
        {
            case ActivityDungeonKind.Gold:
                return d == DayOfWeek.Monday || d == DayOfWeek.Wednesday || d == DayOfWeek.Saturday;
            case ActivityDungeonKind.Badge:
                return d == DayOfWeek.Tuesday || d == DayOfWeek.Thursday || d == DayOfWeek.Sunday;
            case ActivityDungeonKind.Scroll:
                return d == DayOfWeek.Friday;
            case ActivityDungeonKind.Gift:
                return d == DayOfWeek.Saturday;   // 2026-10-26 主人拍板：礼物副本周六开启
            default:
                return false;
        }
    }

    /// <summary>开放日不对的提示文案（Interaction 预检单一出口，不许各写一份）。</summary>
    public static string OpenDayHint(ActivityDungeonKind kind)
    {
        switch (kind)
        {
            case ActivityDungeonKind.Gold:  return "金币副本只在每周一、三、六开放";
            case ActivityDungeonKind.Badge: return "徽记副本只在每周二、四、日开放";
            case ActivityDungeonKind.Scroll: return "卷轴副本只在每周五开放";
            case ActivityDungeonKind.Gift:   return "礼物副本只在每周六开放";
            default: return "该副本暂未开放";
        }
    }

    /// <summary>
    /// 活动副本入口的章节解锁门槛。
    /// 【2026-10-31】改为委托 <see cref="FeatureUnlock.DungeonGateChapter"/>（功能开启顺序唯一出口）：
    /// 金币=第 1 章(D2)、徽记=第 2 章(D3，与金币错开)、卷轴=第 3 章(D4~5)、礼物=第 1 章。
    /// </summary>
    public static int GateChapter(ActivityDungeonKind kind) => FeatureUnlock.DungeonGateChapter(kind);

    /// <summary>活动副本展示名（toast/详情单一出口，不许各写一份）。</summary>
    public static string DungeonName(ActivityDungeonKind kind)
    {
        switch (kind)
        {
            case ActivityDungeonKind.Gold:   return "金币副本";
            case ActivityDungeonKind.Badge:  return "徽记副本";
            case ActivityDungeonKind.Scroll: return "卷轴副本";
            case ActivityDungeonKind.Gift:   return "礼物副本";
            default: return "活动副本";
        }
    }

    /// <summary>
    /// 战斗场景章（2026-10-24 主人拍板「金币用第一章森林的战斗场景 徽记用亡灵的 卷轴用洞穴的」）：
    /// 建关 currentChapter 与详情怪预览都取这里，对应 chapter_theme_map 题材（1 暮影森林 / 2 幽冥墓园 / 6 巨岩深窟）。
    /// </summary>
    public static int SceneChapter(ActivityDungeonKind kind)
    {
        switch (kind)
        {
            case ActivityDungeonKind.Gold:   return 1;
            case ActivityDungeonKind.Badge:  return 2;
            case ActivityDungeonKind.Scroll: return 6;
            // 礼物本暂用洞穴同卷轴（无专属怪图回落题材章口径，2026-10-24 卷轴先例）；主人要换场景改这一行
            case ActivityDungeonKind.Gift:   return 6;
            default: return 1;
        }
    }

    // —— 难度逐级解锁（2026-10-23 主人拍板「打通前一难度才开下一难度」）——
    // 进度真源 = SaveData.activityDungeonClearedDiff（-1=未通任何难度）；金币/徽记/卷轴三本共用同一活动标签进度。

    /// <summary>活动副本难度是否已解锁：初级恒开放，中级需通初级，高级需通中级。</summary>
    public static bool IsDiffUnlocked(SaveData data, int diff)
    {
        if (TEST_OPEN_ALL) return true;   // 测试期总闸：三难度全开
        if (diff <= 0) return true;
        int cleared = data?.activityDungeonClearedDiff ?? -1;
        return cleared >= diff - 1;
    }

    /// <summary>通关时记录最高已通难度（只进不退）并落盘。死亡/撤离不通关，不会走到这里。</summary>
    public static void MarkCleared(int difficulty)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        // 【2026-11-25】日常「资源副本」计数：四本（金币/徽记/卷轴/礼物）通关的共同出口，每次通关 +1；
        // 死亡/撤离不进本方法（见上面注释），所以不会误计。
        data.CountActivityClear();
        if (difficulty > data.activityDungeonClearedDiff)
        {
            data.activityDungeonClearedDiff = difficulty;
            SaveSystem.Instance?.Save();
            Debug.Log($"[ActivityDungeon] 通关记录：活动副本最高难度 → {difficulty}");
        }
    }

    // —— 每日次数（2026-10-24 主人拍板「都是2次」：三本各自独立计数，同一套出口）——

    /// <summary>跨天清零每日次数（照 EndlessRiftRules.EnsureDay 的 dayKey 模式）。
    /// 【2026-10-28 改】UTC→本地日（0 点刷新，与每日登录/商店同口径）；
    /// 升级兼容：旧 UTC 键在本地 0~8 点 == 本地今天 → 平移保留次数，不清零加次数（主人拍板）。
    /// 平移立即落盘（Load 正常路径不写盘，防平移丢失后清零多领，理由同 ResourceAdRewards.EnsureDay）。</summary>
    static void EnsureDay(SaveData data, ref string dayKey, ref int tries)
    {
        if (data == null) return;
        string today = DayKeyUtil.TodayKey();
        if (dayKey == today) return;
        if (DayKeyUtil.LegacyUtcDayKeyStillToday(dayKey))
        {
            dayKey = today;
            SaveSystem.Instance?.Save();
            return;
        }
        dayKey = today;
        tries = 0;
    }

    /// <summary>今日剩余进入次数（三本各自独立计数）</summary>
    public static int TriesLeft(SaveData data, ActivityDungeonKind kind)
    {
        if (data == null) return DAILY_TRIES;
        switch (kind)
        {
            case ActivityDungeonKind.Gold:
                EnsureDay(data, ref data.goldDungeonDayKey, ref data.goldDungeonTriesToday);
                return Mathf.Max(0, DAILY_TRIES - data.goldDungeonTriesToday);
            case ActivityDungeonKind.Badge:
                EnsureDay(data, ref data.badgeDungeonDayKey, ref data.badgeDungeonTriesToday);
                return Mathf.Max(0, DAILY_TRIES - data.badgeDungeonTriesToday);
            case ActivityDungeonKind.Scroll:
                EnsureDay(data, ref data.scrollDungeonDayKey, ref data.scrollDungeonTriesToday);
                return Mathf.Max(0, DAILY_TRIES - data.scrollDungeonTriesToday);
            case ActivityDungeonKind.Gift:
                EnsureDay(data, ref data.giftDungeonDayKey, ref data.giftDungeonTriesToday);
                return Mathf.Max(0, DAILY_TRIES - data.giftDungeonTriesToday);
            default:
                return 0;
        }
    }

    /// <summary>
    /// 进本：次数 + 体力一起扣（体力 = <see cref="EntryStaminaCost"/>），成功计数落盘。
    /// 任何一步不满足都返回 false 并弹对应提示。
    /// </summary>
    public static bool TryConsumeEnter(ActivityDungeonKind kind)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        if (TriesLeft(data, kind) <= 0)
        {
            GlobalToastUI.Show($"今天的{DungeonName(kind)}次数已用完（{DAILY_TRIES}/{DAILY_TRIES}）", true);
            return false;
        }
        if (!StaminaSystem.TrySpendForActivityDungeon(kind))
            return false;   // 体力不足：ResourceWallet.TrySpend 内已弹「体力不足」
        switch (kind)
        {
            case ActivityDungeonKind.Gold:   data.goldDungeonTriesToday++;  break;
            case ActivityDungeonKind.Badge:  data.badgeDungeonTriesToday++; break;
            case ActivityDungeonKind.Scroll: data.scrollDungeonTriesToday++; break;
            case ActivityDungeonKind.Gift:   data.giftDungeonTriesToday++;  break;
        }
        SaveSystem.Instance?.Save();
        return true;
    }
}
