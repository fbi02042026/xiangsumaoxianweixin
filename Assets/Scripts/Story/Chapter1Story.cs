using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>正式第一章：大厅开场 + Boss 后石碑选择。</summary>
public static class Chapter1Story
{
    public static void PlayHallIntro(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            StoryDirector.Solo("赛琳",
                "森林层是新人练手的好地方。最近有一支正式小队路过这里，你应该不会遇到太强的敌人。",
                StoryPortraits.Receptionist)
                .Bg(StoryBackgrounds.GuildHall),
            StoryDirector.Narration("她说得轻松，但你注意到她低头整理文件时，手指停了一下。")
        };
        StoryDirector.Ensure().Play(beats, () =>
        {
            StoryProgress.MarkChapter1IntroDone();
            onDone?.Invoke();
        });
    }

    public static void PlayEnding(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            // 【2026-10-18 主人报「剧情没有背景」】这段原先整段没挂 .Bg，露出底下战斗场景；
            // 当时复用第 7 章 abyss_choice（裂隙深渊悬空石台）顶上，与第 1 章暮影森林石碑剑痕对不上。
            // 【2026-11-13 修】改挂 Chapter1Stele（Assets/Resources/Story/Backgrounds/森林.jpg，
            // 与 N2~N7 / 四结局背景同目录、走标准加载），后续台词与选完选项后的剧情自动沿用同一张。
            // 断行交给 DialogueUI.WrapTextToWidth 按框宽自动排，文案不再写死换行
            StoryDirector.Narration("击败 Boss 后，你在地上发现一道新鲜的剑痕。").Bg(StoryBackgrounds.Chapter1Stele),
            StoryDirector.Solo("你",
                "有人比我早到一步。这剑痕……有点眼熟。",
                StoryPortraits.Player),
            StoryDirector.Narration("剑痕指向一块被藤蔓覆盖的石碑。你蹲下身，看着那道痕迹，心里突然闪过一个名字。"),
            new StoryBeat
            {
                leftName = "你",
                leftPortraitId = StoryPortraits.Player,
                text = "这剑痕……",
                speaker = -1,
                choices = new[]
                {
                    "她还活着，一定来过这里。",
                    "这剑痕……不能确定是谁。",
                    "不管是谁，先活下去再说。"
                }
            }
        };

        StoryDirector.Ensure().Play(beats, null, choice =>
        {
            ApplyChoice(choice);
            PlayAfterChoice(onDone);
        });
    }

    static void ApplyChoice(int index)
    {
        string id = index == 0 ? "A" : index == 1 ? "B" : "C";
        StoryProgress.MarkChapter1Choice(id);

        // 【2026-11-11 主人拍板】选项后果只留玩家可感知的战斗加成：
        // 剧情 NPC 好感（NpcXiaomei/NpcMaster）是隐藏数值，好感界面看不到、图鉴判定也用不上（教程完成即达标），全部删；
        // C 原「当场回 5% 血」打完 Boss 才结算属无感 → 改「我方受到伤害 ×0.95」持久生效（BattleManager.Query 同 A/B 一套模式）。
        if (index == 0)
        {
            BattleManager.Instance?.ApplyChapter1ChoiceModifiers("A");
        }
        else if (index == 1)
        {
            BattleManager.Instance?.ApplyChapter1ChoiceModifiers("B");
            var bm = BattleManager.Instance;
            if (bm != null)
                bm.currentGold = (long)(bm.currentGold * 1.1f);
        }
        else
        {
            BattleManager.Instance?.ApplyChapter1ChoiceModifiers("C");
        }
    }

    static void PlayAfterChoice(Action onDone)
    {
        // 【2026-11-05 主人拍板「删」】原两句旁白「石碑上的防御架势 / 获得技能：圣盾壁垒。」
        // 与 toast 里的技能名一并删除：holy_barrier 开局自带（player_skills.csv unlockChapter=0、
        // PlayerSkillDefs.Fallback unlockSource=None、剑盾初始技能），剧情里本就没有真实解锁动作，
        // 三选一播完又宣告一次会误导玩家。金币奖励 / 回城队列 / 对外回调全部照旧。
        // 选完选项时 StoryDirector 的 choice 分支已 ui.Hide() + ResumeGame()（StoryDirector.cs:345-352），
        // 这里直接发奖励即可，不必再开一次 Play（空 beats 会打 LogError、还会二次暂停游戏）。
        // 【2026-10-18 主人拍板：材料产出全部改发抽奖币】原「分解材料×3」按锚价（1材料=30金）折成金币×90
        // 【2026-11-11 主人拍板：剧情金币奖励全删】+20、+90 两笔都删，本段剧情不再发任何钱
        StoryProgress.QueueChapter1TownReturn();

        // 【2026-11-23】三选一之后、回城之前接塔克线收尾：没带塔克时该方法直接回调，行为与改动前一致。
        PlayTuckerClosure(onDone);
    }

    // ============================================================
    // 塔克线收尾（2026-11-23 主人定稿：第一章最后 Boss 后填坑）
    // 起点 = 引导局精英那句「老大特意交代过：当心那个使盾的」——有人知道塔克下裂隙在查什么。
    // 这里只摊开一半：他受托找一支三个月前没回来的队，跟主角同一个目标；
    // 队长「见过一面」是真话但不是全部，后续章还能继续（第 2 章空碑、第 3 章梅莉莎都可再对一次脸）。
    // 判据用 RunLoadout（本局真源）+ 引导佣兵 hireId 常量，不写死字符串；没带塔克整段跳过，主线不受影响。
    // ============================================================
    static bool TuckerInParty()
        => RunLoadout.IsActive && RunLoadout.HasMerc(StoryProgress.TutorialMercHireId);

    static void PlayTuckerClosure(Action onDone)
    {
        if (!TuckerInParty())
        {
            onDone?.Invoke();
            return;
        }

        string tuckName = StoryProgress.TutorialMercDisplayName;
        string tuckId = StoryProgress.TutorialMercHireId;

        var beats = new List<StoryBeat>
        {
            StoryDirector.Solo(tuckName, "那道剑痕……是他们的。", tuckId)
                .Bg(StoryBackgrounds.Chapter1Stele)
                // 【2026-12-17 主人拍板·合黑幕】紧接结局三选一之后同景续话，首拍 SkipReveal 不再弹一道地点黑幕。
                .SkipReveal(),
            StoryDirector.Solo("你", "你认得？", StoryPortraits.Player),
            StoryDirector.Solo(tuckName, "三个月前，有人托我下裂隙，找一支没回来的队。", tuckId),
            StoryDirector.Solo("你", "……三个月前那队？", StoryPortraits.Player),
            StoryDirector.Solo(tuckName, "名字对得上。他们的队长，我见过一面。", tuckId),
            StoryDirector.Solo(tuckName, "往下我还得走。你要跟，就跟紧点。", tuckId),
            StoryDirector.Solo("你", "那就一起。", StoryPortraits.Player),
        };
        StoryDirector.Ensure().Play(beats, onDone);
    }

    /// <summary>
    /// 【2026-11-15】回城这段原本是写死的两句，每次打完都读到同一段。
    /// 改成台词池：同一条「别深究」的信息换几种说法，外加几句闲聊，随机取且避开上一句
    /// （口径同 LoadingFlavorText.Next / SpeechBubbleTalker.PickPokeLine）。
    /// 下标 0 = 原文，逐字保留；只存内存、重启清零，人设仍是前台小姐的御姐傲娇口吻。
    /// </summary>
    static readonly string[][] ReturnTownLines =
    {
        new[] { "裂隙内偶尔会出现其他小队的痕迹，不要过度调查。那是其他部门的工作。", "你没有接话。那个名字在喉咙里滚了一圈，又被你咽了回去。" },
        new[] { "这类痕迹每个月都有几桩，归档的事不用你操心。", "她把文件翻过一页，话题也就跟着翻过去了。" },
        new[] { "别人的行程，本小姐不方便多说。你也别打听。", "你点了下头，把那道剑痕记在心里，没记在本子上。" },
        new[] { "又是剑痕？……森林里砍枝子的人多了去了。", "她说得轻巧，可擦桌子的手停了半秒。" },
        new[] { "别把每一道痕都当成线索，累的可是你自己。", "大厅的钟响了一下，谁也没再提那个名字。" },
        new[] { "那类卷宗归别的部门，本小姐这里只管登记。", "你把话咽回去，转身看了看门口的光。" },
        new[] { "问那么多做什么，今天的委托还没交呢。", "她推过来一张新的委托单，正好盖住了桌角那道拓印。" },
        new[] { "有些事知道了也没用，哼，本小姐是替你省事。", "你没接话，只把剑鞘往身后正了正。" },
    };
    static int _lastReturnTownIdx = -1;

    static string[] PickReturnTownLines()
    {
        int idx = UnityEngine.Random.Range(0, ReturnTownLines.Length);
        if (idx == _lastReturnTownIdx) idx = (idx + 1) % ReturnTownLines.Length;
        _lastReturnTownIdx = idx;
        return ReturnTownLines[idx];
    }

    public static void PlayReturnTown(Action onDone)
    {
        if (StoryProgress.GetChoice(1) == null)
        {
            onDone?.Invoke();
            return;
        }
        var lines = PickReturnTownLines();
        var beats = new List<StoryBeat>
        {
            StoryDirector.Solo("赛琳",
                lines[0],
                StoryPortraits.Receptionist)
                .Bg(StoryBackgrounds.GuildHall),
            StoryDirector.Narration(lines[1])
        };
        StoryDirector.Ensure().Play(beats, onDone);
    }
}
