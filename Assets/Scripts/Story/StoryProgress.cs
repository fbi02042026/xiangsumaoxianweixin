using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class NpcBondEntry
{
    public string npcId;
    public int value;
}

[Serializable]
public class StoryChoiceEntry
{
    public int chapter;
    public string choice;
}

/// <summary>
/// 剧情存档读写。羁绊/选择用 List，兼容 JsonUtility。
/// </summary>
public static class StoryProgress
{
    public const string NpcXiaomei = "xiaomei";
    public const string NpcAltor = "altor";
    public const string NpcGrey = "grey";
    public const string NpcEileen = "eileen";
    public const string NpcMaster = "master";
    /// <summary>梅莉莎（M）：叙事 V2.0 新增，第 3 章出场。</summary>
    public const string NpcMelissa = "melissa";
    /// <summary>老盾：支线 S001/S015 需要读他的羁绊值。</summary>
    public const string NpcLaoDun = "laodun";

    // 【2026-10-07 主人拍板】引导佣兵**换成每日登录送的那位**：塔克·重盾（H003，剑盾卫士 / dunbing201）。
    // 主人原话：「或者把那个佣兵改成每日登录那个佣兵也行，回城后剧情完了后出现每日登录弹窗，这样能连起来」。
    // 目的：引导里天降救场的那个人 = 玩家回城后第一天从「每日登录」领到的人 → 剧情与日常系统串成一条线，
    // 玩家对他的第一印象（一击清场）直接变成「每天回来领他碎片」的动力。
    // ⚠ 原来这里写的是 H011 路加（牧师 / naima101）—— 他是治疗，撑不起「天降一击清场」的演出，已换掉。
    //   2026-10-07 起引导局那位是 H003 塔克；H011 走酒馆招募，不再参与引导。
    // 【2026-10-07 主人澄清】塔克是**男的**：对白 / 注释一律用「他」，别再写成「她」。
    public const string TutorialMercId = "dunbing201";
    public const string TutorialMercHireId = "H003";
    /// <summary>引导佣兵的真名：塔克（花名册 H003）。对白 / 头像 / 日志都只写这一个名字。</summary>
    public const string TutorialMercDisplayName = "塔克";
    /// <summary>
    /// 兜底昵称（花名册取不到名字时用它）。主人 2026-10-07 口径：
    /// 名字要**好记、好认**，且与真名一致、不出现第二个叫法。
    /// </summary>
    public const string TutorialMercNickname = "塔克";

    static bool _pendingTutorialBattle;
    static bool _pendingChapter1TownReturn;

    public static bool TutorialDone => Save()?.tutorialDone ?? false;
    public static bool OpeningIntroPlayed => Save()?.openingIntroPlayed ?? false;
    public static bool TutorialIntroDone => Save()?.tutorialIntroDone ?? false;
    public static bool TutorialBattleCleared => Save()?.tutorialBattleCleared ?? false;
    public static bool TutorialOutroPending => Save()?.tutorialOutroPending ?? false;
    public static bool Chapter1IntroDone => Save()?.chapter1IntroDone ?? false;
    public static bool Chapter1ChoiceDone => Save()?.chapter1ChoiceDone ?? false;

    public static bool HasPlayerName()
    {
        var data = Save();
        return data != null && data.playerNameChosen && !string.IsNullOrEmpty(data.playerDisplayName);
    }

    public static string GetPlayerName()
    {
        var data = Save();
        if (data != null && !string.IsNullOrEmpty(data.playerDisplayName))
            return data.playerDisplayName;
        return PlayerIdentity.DefaultName;
    }

    public static void SetPlayerName(string name)
    {
        if (string.IsNullOrEmpty(name)) return;
        var data = Save();
        if (data == null) return;
        data.playerDisplayName = name;
        data.playerNameChosen = true;
        SaveSystem.Instance?.Save();
        Debug.Log($"[Story] \u73a9\u5bb6\u59d3\u540d\u5df2\u8bbe\u7f6e: {name}");
    }

    public static bool ShouldStartTutorialBattle()
    {
        // QueueTutorialBattle 显式排队优先（城镇引导入口）
        if (_pendingTutorialBattle)
            return true;
        return !TutorialDone && !TutorialBattleCleared;
    }

    static SaveData Save() => SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;

    public static void EnsureLists(SaveData data)
    {
        if (data == null) return;
        data.npcBonds ??= new List<NpcBondEntry>();
        data.storyChoices ??= new List<StoryChoiceEntry>();
    }

    public static void ResetRuntimeFlags()
    {
        _pendingTutorialBattle = false;
        _pendingChapter1TownReturn = false;
    }

    public static void QueueChapter1TownReturn() => _pendingChapter1TownReturn = true;

    public static void QueueTutorialBattle() => _pendingTutorialBattle = true;

    public static bool ConsumeChapter1TownReturn()
    {
        bool v = _pendingChapter1TownReturn;
        _pendingChapter1TownReturn = false;
        return v;
    }

    public static bool ConsumeTutorialBattleFlag()
    {
        bool v = _pendingTutorialBattle;
        _pendingTutorialBattle = false;
        return v;
    }

    /// <summary>引导未完成时清空战斗背包，避免中断后再进战斗带着上次掉落。</summary>
    public static void ResetTutorialRunInventoryIfNeeded()
    {
        if (TutorialDone || TutorialBattleCleared) return;
        if (BattleBagSystem.Instance != null)
            BattleBagSystem.Instance.InitNewRun();
    }

    public static void MarkTutorialIntroDone()
    {
        var data = Save();
        if (data == null) return;
        data.tutorialIntroDone = true;
        SaveSystem.Instance.Save();
    }

    public static void MarkOpeningIntroPlayed()
    {
        var data = Save();
        if (data == null) return;
        data.openingIntroPlayed = true;
        SaveSystem.Instance.Save();
    }

    public static void MarkTutorialBattleCleared()
    {
        var data = Save();
        if (data == null) return;
        data.tutorialBattleCleared = true;
        data.tutorialOutroPending = true;
        SaveSystem.Instance.Save();
    }

    public static void MarkTutorialDone()
    {
        var data = Save();
        if (data == null) return;
        data.tutorialDone = true;
        data.tutorialIntroDone = true;
        data.tutorialBattleCleared = true;
        data.tutorialOutroPending = false;
        // 【2026-12-16 主人拍板「引导走完剧情出师才算过」】把引导胜利时暂存的穿戴装备
        //（见 BattleBagSystem.SnapshotEquippedToPersistent 的 tutorialHold 分支）转入正池，出师这一刻才真正带出。
        // 只转一次（转完即清暂存）；没走到这里就强退 → 装备留在暂存池、不入随身仓库。
        data.legacyEquipPool ??= new List<EquipmentData>();
        data.pendingTutorialEquip ??= new List<EquipmentData>();
        if (data.pendingTutorialEquip.Count > 0)
        {
            int carried = 0;
            for (int i = 0; i < data.pendingTutorialEquip.Count; i++)
            {
                var rec = data.pendingTutorialEquip[i];
                if (rec == null) continue;
                data.legacyEquipPool.Add(rec);
                carried++;
            }
            data.pendingTutorialEquip.Clear();
            Debug.Log($"[StoryProgress] 引导出师：暂存装备转入随身仓库 {carried} 件");
        }
        SaveSystem.Instance.Save();
        AdventureCodex.CompleteMain("P0");
        AdventureCodex.UnlockWorld("W006");
        AdventureCodex.UnlockWorld("W007");
        AdventureCodex.UnlockWorld("W003");
        AdventureLogAchievements.OnTutorialDone();
        // 【2026-10-31 主人拍板】引导结束 = 佣兵队列开放（FeatureUnlock.MercQueueOpen 看 tutorialDone）。
        // 引导最后一站就是酒馆，玩家此刻可能正站在这页上 —— 立即刷一次功能卡锁态，
        // 否则要退出再进来才亮，看着像 bug。页面没建时全部 null-safe。
        if (TavernUI.Instance != null) TavernUI.Instance.RefreshFeatureLocksNow();
        // 【2026-10-18 主人拍板】引导完成后不再送「稀有·暮火之杖」——提示和发放整段删掉，
        // 玩家继续用职业初始武器；里程等级奖励里的领取口子（AdventureLogMileage）保留。
        // 【2026-10-16 主人拍板】欢迎信照发，但**不在这里弹**「您有新的邮件」——
        // 提示改挂在玩家关闭每日登录之后（DailyLoginUI.Hide → NewMailToast.FlushPending），
        // 引导收尾 / 登录弹窗 / 邮件提示三件事严格串行，不再交叉。
        MailSystem.EnsureWelcomeMail(notifyToast: false);
        // 【2026-12-29 修】出师瞬间按真值刷红点（天赋入口闸门刚放开），不依赖欢迎信/每日登录的副作用。
        RedDot.RefreshCommon();
    }

    public static void MarkChapter1IntroDone()
    {
        var data = Save();
        if (data == null) return;
        data.chapter1IntroDone = true;
        SaveSystem.Instance.Save();
    }

    public static void MarkChapter1Choice(string choice)
    {
        var data = Save();
        if (data == null) return;
        EnsureLists(data);
        data.chapter1ChoiceDone = true;
        SetChoice(1, choice);
        SaveSystem.Instance.Save();
    }

    // —— 战前剧情「看过即不重播」（2026-10-19 主人拍板）——
    // 位标记存 SaveData.preStorySeenMask：bit0=第1章 … bit7=第8章。
    // 开播即置位（不是播完）：中途退出也算看过，避免每次进关都被同一段开场拖住 —— 这正是主人主诉的痛点。

    /// <summary>本章战前剧情是否已经播过（播过就不再重播）。</summary>
    public static bool PreStorySeen(int chapter)
    {
        if (chapter < 1 || chapter > 8) return false;
        return ((Save()?.preStorySeenMask ?? 0) & (1 << (chapter - 1))) != 0;
    }

    /// <summary>标记本章战前剧情已播（开播时调用，落盘）。</summary>
    public static void MarkPreStorySeen(int chapter)
    {
        if (chapter < 1 || chapter > 8) return;
        var data = Save();
        if (data == null) return;
        data.preStorySeenMask |= 1 << (chapter - 1);
        SaveSystem.Instance.Save();
        Debug.Log($"[Story] 第 {chapter} 章战前剧情已标记看过，之后不再重播");
    }

    public static int GetBond(string npcId)
    {
        var data = Save();
        if (data?.npcBonds == null) return 0;
        for (int i = 0; i < data.npcBonds.Count; i++)
        {
            if (data.npcBonds[i] != null && data.npcBonds[i].npcId == npcId)
                return data.npcBonds[i].value;
        }
        return 0;
    }

    public static void AddBond(string npcId, int delta)
    {
        if (string.IsNullOrEmpty(npcId) || delta == 0) return;
        var data = Save();
        if (data == null) return;
        EnsureLists(data);
        NpcBondEntry entry = null;
        for (int i = 0; i < data.npcBonds.Count; i++)
        {
            if (data.npcBonds[i] != null && data.npcBonds[i].npcId == npcId)
            {
                entry = data.npcBonds[i];
                break;
            }
        }
        if (entry == null)
        {
            entry = new NpcBondEntry { npcId = npcId, value = 0 };
            data.npcBonds.Add(entry);
        }
        entry.value = Mathf.Clamp(entry.value + delta, -100, 100);
        SaveSystem.Instance.Save();
        Debug.Log($"[Story] 羁绊 {npcId} {delta:+#;-#;0} → {entry.value}");
    }

    public static void SetChoice(int chapter, string choice)
    {
        var data = Save();
        if (data == null) return;
        EnsureLists(data);
        for (int i = 0; i < data.storyChoices.Count; i++)
        {
            if (data.storyChoices[i] != null && data.storyChoices[i].chapter == chapter)
            {
                data.storyChoices[i].choice = choice;
                return;
            }
        }
        data.storyChoices.Add(new StoryChoiceEntry { chapter = chapter, choice = choice });
    }

    public static string GetChoice(int chapter)
    {
        var data = Save();
        if (data?.storyChoices == null) return null;
        for (int i = 0; i < data.storyChoices.Count; i++)
        {
            if (data.storyChoices[i] != null && data.storyChoices[i].chapter == chapter)
                return data.storyChoices[i].choice;
        }
        return null;
    }
}
