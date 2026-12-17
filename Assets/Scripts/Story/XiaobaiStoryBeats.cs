using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 小白入队剧情（2026-12-15 主人拍板「第 5 关加个小白的剧情，然后小白进队变成已获得」）。
/// 触发：正式主线第 1 章第 5 关（sub0=4）**战前**、普通难度、剧情未看过。
/// 小白 = 牧师 H011（MercRosterDefs.AliasToHireId 里 "xiaobai" → H011），
/// 原先是「默认两白」之一，本口径下改为剧情发放：播完当场写永久解锁 + 进抽奖池 + 进本局队伍。
/// 与宠物营救（第 3 关）、每日登录塔克（第 4 关）、酒馆免费三选一（第 8 关）串成前期佣兵链。
/// 🔴 只此一处写 SeenKey；跳过也算看过（StoryDirector.Finish 会调 onDone），不会卡关。
/// </summary>
public static class XiaobaiStoryBeats
{
    /// <summary>入队剧情已播标记 key：走现成 MarkIntruderStorySeen 出口，不新增存档字段。</summary>
    public const string SeenKey = "xiaobaiJoin_1_5";

    /// <summary>小白本体 hireId：别名 xiaobai 也解析到这条，别在别处再写一遍字面量。</summary>
    public const string HireId = "H011";

    /// <summary>关位 = 第 1 章第 5 关（1 基第 5 关 = 0 基 sub0 4）。不含「未看过」：关位是结构属性。</summary>
    public static bool IsStage5Slot()
    {
        var cm = ChapterManager.Instance;
        if (cm == null || cm.currentChapter != 1 || cm.currentGrand != 1) return false;
        return cm.CurrentSubIndex0 == 4;
    }

    /// <summary>是否满足播放前提：关位 + 正式主线 + 普通难度 + 引导已完成 + 剧情未看过。</summary>
    public static bool ShouldPlay()
    {
        if (!IsStage5Slot()) return false;
        var bm = BattleManager.Instance;
        if (bm == null || !bm.IsFormalMainRun) return false;
        if (!BattleManager.NormalOnlyContentAllowed(bm.BattleDifficulty)) return false;
        if (!StoryProgress.TutorialDone) return false;
        var data = SaveSystem.Instance?.Data;
        return data != null && !data.HasIntruderStorySeen(SeenKey);
    }

    /// <summary>
    /// 尝试播放小白入队剧情。返回 true = 已开播（调用方须等 onDone 再刷首波）；
    /// false = 不该播，调用方照旧走后续剧情/直进战斗。
    /// </summary>
    public static bool TryPlayPreBattle(Action onDone)
    {
        if (!ShouldPlay()) return false;

        // 【2026-12-17 主人拍板·合黑幕】首拍 SkipReveal：进本已由章节卡（ChapterSplashOverlay）出过黑幕，
        // 战前剧情首拍不再叠第二道黑幕（否则会走 PlayIntroVeil 空黑幕）。
        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("断木旁蹲着个白袍小子，锡杖横在膝上。见你走近，他先往林子深处瞟了一眼。").SkipReveal(),
            StoryDirector.Solo("小白", "别急着往前——里头那批东西不对劲。我叫小白，路加，公会里都这么喊。", StoryPortraits.Xiaobai),
            StoryDirector.Solo("你", "你一个人在这儿？", StoryPortraits.Player),
            StoryDirector.Solo("小白", "原本不是。队伍散了，我落了单。既然都得往里走，算我一个，好歹我会点治疗。", StoryPortraits.Xiaobai),
            StoryDirector.Solo("你", "行，跟着我。", StoryPortraits.Player),
        };
        StoryDirector.Ensure().Play(beats, () =>
        {
            GrantJoin();
            onDone?.Invoke();
        });
        return true;
    }

    /// <summary>
    /// 剧情播完发放：永久解锁（= 已获得）+ 进酒馆队列（= 进队）+ 本局立刻上阵 + 图鉴/报喜。
    /// 幂等：重复触发只补队列，不重复弹「获得」演出。
    /// </summary>
    public static void GrantJoin()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;

        bool newlyOwned = data.UnlockMerc(HireId);
        if (newlyOwned)
        {
            AdventureCodex.MarkMercSeen(HireId);
            data.EnsurePoolFilled();
        }
        // 【2026-12-15】「进队」= 进 mercDrawPool（下一局开局自动带）；池满时不挤掉别人，仍算已获得。
        data.AddToDrawPool(HireId);
        SaveSystem.Instance?.Save();

        // 首次获得走全屏「获得佣兵」演出（不再叠入队横幅）；老档已拥有时只补入队横幅。
        RunDraftDirector.Instance?.EnlistStoryMerc(HireId, showJoinBanner: !newlyOwned);
        if (newlyOwned)
        {
            MercGainCinematicUI.Show(HireId, null);
            UIManager.Instance?.ShowToast("恭喜获得小白，实力大增", force: true);
        }
        data.MarkIntruderStorySeen(SeenKey);
        SaveSystem.Instance?.Save();
        Debug.Log("[XiaobaiStory] 第 5 关小白剧情完成：已解锁=" + newlyOwned + " hireId=" + HireId);
    }
}
