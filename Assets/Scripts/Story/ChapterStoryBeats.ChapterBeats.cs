using System;
using System.Collections.Generic;

// 章节关键剧情节点 partial —— N1~N8 与终章选项/结局（纯位移拆出，无逻辑改动）
public static partial class ChapterStoryBeats
{
    // ---------- N1｜第 1 章：箱子里的第一张纸条（2026-10-29 主人拍板「剧情是钩子」补最早上钩） ----------
    // 钩子 = 「公会发的箱子，谁会提前写好这种话？」——装箱人（M）悬念的最早一针，
    // 往后接 ch3 路标纸条（C07）、N3「箱子里的纸条，是你塞的」、N5 署名 M 的箱底纸条。
    // 结尾带一个趣味选项（不写存档、不影响走向，只换一句回响）——选项机制的轻量首秀。

    static void PlayN1(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("森林层的雾散了。你翻开那只补给箱，像想起她曾做过的那样，把样本码进去——忽然停了手。"),
            StoryDirector.Narration("箱底压着张纸条，字很新，只有三个字：「别停下。」"),
            StoryDirector.Narration("你想起她曾说过——『公会发的箱子，谁会提前写好这种话？』"),
            new StoryBeat
            {
                leftName = "你",
                leftPortraitId = StoryPortraits.Player,
                text = "这张纸条，怎么处理？",
                speaker = -1,
                choices = new[]
                {
                    "先收好。回去路上慢慢想。",
                    "万一是催债的呢？那可不能丢。"
                }
            }
        };
        StoryDirector.Ensure().Play(beats, null, idx => ApplyN1Choice(idx, onDone));
    }

    static void ApplyN1Choice(int idx, Action onDone)
    {
        StoryBeat echo = idx == 0
            ? StoryDirector.Narration("你想起她说过——『收好了就走吧。「别停下」——哼，说得倒轻巧。』")
            : StoryDirector.Solo("你", "开玩笑的。……不过这张纸，我先收在剑鞘边上。", StoryPortraits.Player);
        // 【2026-12-17 主人拍板·合黑幕】选项回响是同景续话（选完选项 ui.Hide() 清过背景），
        // 首拍 SkipReveal 跳过 PlayIntroVeil，不再弹一道地点名黑幕。
        echo.skipLocationReveal = true;
        StoryDirector.Ensure().Play(new List<StoryBeat> { echo }, () => onDone?.Invoke());
    }

    // ---------- N2｜第 2 章（分支 A · 亡者之径）：这不是第一次 ----------

    static void PlayN2(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("墓园最里侧有一排没有名字的公会墓碑。你数了数，一共七块。").Bg(StoryBackgrounds.GraveSeven),
            StoryDirector.Narration("碑上的日期一块挨一块往下排，间隔都是三年：十七年前、十四年前、十一年前……只有最后一块是三个月前。"),
            StoryDirector.Solo("你", "……七块。", StoryPortraits.Player),
            StoryDirector.Narration("十一年前那块刻了名字：「M. 灰鸦小队 记录员」。再往旁边挪一步，还有第八块——空的。"),
            StoryDirector.Narration("名字的位置留着。石头却是新的。有人提前把碑做好了。"),
            StoryDirector.Solo("你", "他们连名字都不打算写。", StoryPortraits.Player),
            // 【2026-10-29 主人拍板「有些剧情可以加些选项，不主导剧情走向，只增加趣味」】
            new StoryBeat
            {
                leftName = "你",
                leftPortraitId = StoryPortraits.Player,
                text = "这几块碑，怎么办？",
                speaker = -1,
                choices = new[]
                {
                    "记下来，回去写进小队日志。",
                    "别碰。让它这么立着。"
                }
            }
        };
        StoryDirector.Ensure().Play(beats, null, idx => ApplyN2Choice(idx, onDone));
    }

    /// <summary>N2 趣味回响：不写存档、不影响任何走向，只换一句收尾。</summary>
    static void ApplyN2Choice(int idx, Action onDone)
    {
        StoryBeat echo = idx == 0
            ? StoryDirector.Narration("回去你真的写了。第八支小队的日志第一页：碑比人多一。")
            : StoryDirector.Narration("你退开半步。立着的碑，比倒着的诚实。");
        // 【2026-12-17 主人拍板·合黑幕】选项回响是同景续话（选完选项 ui.Hide() 清过背景），
        // 首拍 SkipReveal 跳过 PlayIntroVeil，不再弹一道地点名黑幕。
        echo.skipLocationReveal = true;
        StoryDirector.Ensure().Play(new List<StoryBeat> { echo }, () => onDone?.Invoke());
    }

    // ---------- N3｜第 3 章：遇到梅莉莎（2026-10-23 二次拍板「8岛全通」：恢复周目分流，全通播完整版/未全通播平替版） ----------

    static void PlayN3(Action onDone)
    {
        // 【2026-11-05 难度隔离·硬锁】梅莉莎好感是主线剧情状态，难度局不写。
        if (DifficultyRunBlocksStory()) { onDone?.Invoke(); return; }

        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("遗迹深处的藤蔓后面，居然有一处收拾干净的营地。篝火还热着。").Bg(StoryBackgrounds.MelissaCamp),
            StoryDirector.Solo("?", "别动。你踩到我第二道线了。", StoryPortraits.Melissa).Shake(),
            StoryDirector.Narration("一个头发花白的女人从阴影里出来，手里攥着一支笔，不是刀。"),
            StoryDirector.Solo("?", "我等了三天才等到下一个活人走进来。坐下，先别问，我写字慢。", StoryPortraits.Melissa),
            StoryDirector.Solo("你", "……箱子里的纸条，是你塞的。", StoryPortraits.Player),
            StoryDirector.Solo("梅莉莎", "每一支被挑中的小队，箱子都是我装的。我往每个里面塞一张。", StoryPortraits.Melissa),
            StoryDirector.Solo("梅莉莎", "他们以为那个 M 是领队的名字。", StoryPortraits.Melissa),
            StoryDirector.Solo("梅莉莎", "其实那只是……装箱的人。", StoryPortraits.Melissa),
            StoryDirector.Narration("她把笔按在纸上，很久没有落下去。"),
            StoryDirector.Solo("梅莉莎", "十一年了。我装箱的时候就预感到的那些事，一件都没错过。", StoryPortraits.Melissa),
        };
        StoryDirector.Ensure().Play(beats, () =>
        {
            StoryProgress.AddBond(StoryProgress.NpcMelissa, 20);
            onDone?.Invoke();
        });
    }

    /// <summary>
    /// N3 首周平替版（旁白版）：未 8 岛全通时播（【2026-10-23 二次拍板】恢复分流，本函数回现役）。
    /// 口径：翡翠秘境的战后只留氛围与悬念，不出现梅莉莎、不用 MelissaCamp 背景 / Melissa 立绘、
    /// 不加 StoryProgress.AddBond、不挂 .Bg()；完整版等 8 岛全通后（NG+ 重打第 3 章）才放。
    /// </summary>
    static void PlayN3Alt(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("遗迹深处的藤蔓后面，居然有一处收拾干净的营地。篝火还热着。"),
            StoryDirector.Narration("地上是按年份摞的纸条，最新的一张墨都没干：「别停下。往前走，别回头。」"),
            StoryDirector.Narration("你数了数脚印。至少五个人的，全部朝向更深处。没有一个往回走。"),
            StoryDirector.Solo("你", "往回走的脚印呢？……连一条都没有。", StoryPortraits.Player),
        };
        StoryDirector.Ensure().Play(beats, onDone);
    }

    // ---------- N4｜第 4 章：你的名字也在表上（2026-10-23 二次拍板「8岛全通」：恢复周目分流，全通播完整版/未全通播平替版） ----------

    static void PlayN4(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("风车停住了。不是坏了——它的叶片正对着某个位置，像是被谁按下暂停键。").Bg(StoryBackgrounds.Windmill),
            StoryDirector.Narration("齿轮上刻的不是图腾，是刻度。一圈三年。"),
            StoryDirector.Solo("你", "这不是用来稳定裂缝的设备。", StoryPortraits.Player),
            StoryDirector.Narration("轴上还有一列没刻完的名字。最后两个是空的。再往下，有一道新的划痕——"),
            StoryDirector.Solo("你", "……这是三个月前刻的。", StoryPortraits.Player),
            StoryDirector.Narration("你沿着刻度往上数。第八格的位置上，有一个名字你认得：你自己。"),
        };
        StoryDirector.Ensure().Play(beats, onDone);
    }

    /// <summary>
    /// N4 首周平替版：未 8 岛全通时播（【2026-10-23 二次拍板】恢复分流，本函数回现役）。
    /// 口径：晨曦草原的战后不揭「你认得：你自己」，只留风车停住 / 刻度一圈三年 / 名字刻到一半的悬念，
    /// 不挂 .Bg()；完整版等 8 岛全通后（NG+ 重打第 4 章）才放。
    /// </summary>
    static void PlayN4Alt(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("风车停住了。不是坏了——它的叶片正对着某个位置，像是被谁按下暂停键。"),
            StoryDirector.Narration("齿轮上刻的不是图腾，是刻度。一圈三年。"),
            StoryDirector.Solo("你", "这不是用来稳定裂缝的设备。", StoryPortraits.Player),
            StoryDirector.Narration("轴上的名字刻到一半就停了，最后一道划痕很新。你没敢去数那是第几格。"),
        };
        StoryDirector.Ensure().Play(beats, onDone);
    }

    // ---------- N5｜第 5 章（三路汇合）：任务简报 ★第一次真正的冲击 ----------

    static void PlayN5(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("搁浅的补给船歪在礁石里。舱门是被人从里面撬开的。").Bg(StoryBackgrounds.WreckShip),
            StoryDirector.Narration("补给箱码得整整齐齐，箱面编号你能背出来——那是她的队号。"),
            StoryDirector.Solo("你", "她不是去执行普通委托吗。", StoryPortraits.Player),
            StoryDirector.Narration("箱底压着一张纸条，纸是新的。上面只有一个名字：——M"),
            StoryDirector.Narration("你把它抖开，底下是一份泡得发白的简报。字迹能认出来："),
            StoryDirector.Narration("「任务目标：将目标小队引导至最深处，确保其与『沉座』接触。」"),
            StoryDirector.Solo("你", "……这不是调查任务。", StoryPortraits.Player),
            // 【2026-11-11 主人拍板「剧情不要光叙事，震惊时可以颤一下镜头」】手抖拆成震屏 + 玩家台词 + 收尾动作。
            StoryDirector.Narration("你的手抖了一下。").Shake(),
            StoryDirector.Solo("你", "把一整支小队往最深处引……这也能写成任务？", StoryPortraits.Player),
            StoryDirector.Narration("你把手按在膝盖上，按了很久才松开。"),
            // 【2026-10-29 主人拍板「选项只加趣味不主导」】会长扣好感照旧无条件结，回响二选一
            new StoryBeat
            {
                leftName = "你",
                leftPortraitId = StoryPortraits.Player,
                text = "这份简报，怎么处理？",
                speaker = -1,
                choices = new[]
                {
                    "收好。这是证据。",
                    "现在就烧了它。"
                }
            }
        };
        StoryDirector.Ensure().Play(beats, null, idx => ApplyN5Choice(idx, onDone));
    }

    /// <summary>N5 趣味回响：会长好感 -10 与选项无关照旧结；回响不影响走向。</summary>
    static void ApplyN5Choice(int idx, Action onDone)
    {
        // 【2026-11-05 难度隔离·硬锁】会长好感是主线剧情状态，难度局不写。
        if (DifficultyRunBlocksStory()) { onDone?.Invoke(); return; }

        StoryProgress.AddBond(StoryProgress.NpcMaster, -10);
        StoryBeat echo = idx == 0
            ? StoryDirector.Solo("你", "纸会烂，账不会。这张我贴身收着。", StoryPortraits.Player)
            : StoryDirector.Narration("火苗舔到「沉座」两个字的时候，你又把它按灭了。烧不掉的。");
        // 【2026-12-17 主人拍板·合黑幕】选项回响是同景续话（选完选项 ui.Hide() 清过背景），
        // 首拍 SkipReveal 跳过 PlayIntroVeil，不再弹一道地点名黑幕。
        echo.skipLocationReveal = true;
        StoryDirector.Ensure().Play(new List<StoryBeat> { echo }, () => onDone?.Invoke());
    }

    // ---------- N6｜第 6 章：沉座 + 不再救援 ----------

    static void PlayN6(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            // 【2026-11-11 主人拍板「不要出现简化不明白的词」】「黑曜结构/搏动」改直白；首次见沉座本体加震屏。
            StoryDirector.Narration("洞穴正中悬着一块漆黑的石头，一鼓一缩，像在替什么人喘气。").Bg(StoryBackgrounds.ThroneSeat).Shake(),
            StoryDirector.Narration("周围散落着更旧的战斗痕迹。十四年前的盾。十一年前那批的箭。"),
            StoryDirector.Solo("你", "简报里写的『沉座』，就是这东西。它是把椅子——等着人坐上去。", StoryPortraits.Player),
            StoryDirector.Narration("你在十一年前的那堆残骸里翻到半张烧过的纸。只剩两行字："),
            StoryDirector.Narration("「若目标小队成功削弱核心，派遣第二梯队收尾。若失败，则封锁入口，不再派遣救援。」"),
            StoryDirector.Solo("你", "他们不是没派人救。他们压根就没打算派。", StoryPortraits.Player),
            // 【2026-10-29 主人拍板「选项只加趣味不主导」】
            new StoryBeat
            {
                leftName = "你",
                leftPortraitId = StoryPortraits.Player,
                text = "看完这半张纸，你——",
                speaker = -1,
                choices = new[]
                {
                    "冷笑一声。",
                    "把纸叠好，收进胸口。"
                }
            }
        };
        StoryDirector.Ensure().Play(beats, null, idx => ApplyN6Choice(idx, onDone));
    }

    /// <summary>N6 趣味回响：不写存档、不影响走向。</summary>
    static void ApplyN6Choice(int idx, Action onDone)
    {
        StoryBeat echo = idx == 0
            ? StoryDirector.Narration("你笑了半声，剩下半声咽了回去——洞里回音太大，笑给谁听。")
            : StoryDirector.Narration("纸条贴着心口。往下的每一步，它都比剑沉。");
        // 【2026-12-17 主人拍板·合黑幕】选项回响是同景续话（选完选项 ui.Hide() 清过背景），
        // 首拍 SkipReveal 跳过 PlayIntroVeil，不再弹一道地点名黑幕。
        echo.skipLocationReveal = true;
        StoryDirector.Ensure().Play(new List<StoryBeat> { echo }, () => onDone?.Invoke());
    }

    // ---------- N7｜第 7 章：关键转折点 · 三选一（唯一改变结局的选择） ----------

    /// <summary>是否已经做过第 7 章的结局选择（同一周目不可更改）。</summary>
    public static bool EndingChoiceDone
    {
        get { return (SaveSystem.Instance?.Data?.endingChoice ?? 0) > 0; }
    }

    static void PlayN7(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("黑雾从她身上崩散。她软下去，你把她接住。").Bg(StoryBackgrounds.AbyssChoice).Shake(),
            StoryDirector.Solo("艾丽娅", "……你追到这儿来了。真笨。", StoryPortraits.Xiaomei),
            StoryDirector.Solo("艾丽娅", "听我说，别浪费时间。它不是想杀我们——", StoryPortraits.Xiaomei),
            StoryDirector.Solo("艾丽娅", "它是想让我坐上去。坐进那个沉座。", StoryPortraits.Xiaomei),
            StoryDirector.Solo("你", "坐在上面会怎么样。", StoryPortraits.Player),
            StoryDirector.Solo("艾丽娅", "不清楚。也许谁坐上去，就不是谁了。", StoryPortraits.Xiaomei),
            StoryDirector.Narration("她抬起手，抓住你的袖口，力气小得可怜。"),
            StoryDirector.Solo("艾丽娅", "我欠你三枚铜板，买面包那次。我一直记着。", StoryPortraits.Xiaomei),
            StoryDirector.Solo("艾丽娅", "现在这笔账，你可以自己挑怎么还。", StoryPortraits.Xiaomei),
            new StoryBeat
            {
                leftName = "你",
                leftPortraitId = StoryPortraits.Player,
                text = "现在这笔账，你想怎么算？",
                speaker = -1,
                choices = new[]
                {
                    "先带你回去。剩下的我以后再说。",        // A → BadHome
                    "一起去最深处。赌一把，把那东西砸了。",   // B → Happy / True
                    "……如果坐上去能封住它，那就坐。"          // C → BadGate
                }
            }
        };

        StoryDirector.Ensure().Play(beats, null, choice => ApplyEndingChoice(choice, onDone));
    }

    /// <summary>选择后的即时回响——必须有，否则选择感会消失。</summary>
    static void ApplyEndingChoice(int index, Action onDone)
    {
        // 【2026-11-05 难度隔离·硬锁】endingChoice / SetChoice / 线索 / 好感全部不可逆，难度局一律不写。
        if (DifficultyRunBlocksStory()) { onDone?.Invoke(); return; }

        var data = SaveSystem.Instance?.Data;
        if (data != null) data.endingChoice = index + 1;

        string id = index == 0 ? "A" : index == 1 ? "B" : "C";
        StoryProgress.SetChoice(7, id);
        StoryClue.OnEndingChoice(index + 1);

        StoryBeat echo;
        if (index == 0)
        {
            echo = StoryDirector.Solo("艾丽娅", "……你这个人，怎么老选这种答案。\n但谢谢你。真的。", StoryPortraits.Xiaomei);
            StoryProgress.AddBond(StoryProgress.NpcXiaomei, 10);
        }
        else if (index == 1)
        {
            echo = StoryDirector.Solo("艾丽娅", "好啊。那这次换我跟在你后面。", StoryPortraits.Xiaomei);
            StoryProgress.AddBond(StoryProgress.NpcXiaomei, 15);
        }
        else
        {
            echo = StoryDirector.Solo("艾丽娅", "……我以为你会骂我傻。", StoryPortraits.Xiaomei);
            StoryProgress.AddBond(StoryProgress.NpcXiaomei, 5);
        }

        // 【2026-12-17 主人拍板·合黑幕】选项回响同景续话，首拍 SkipReveal 不再弹一道地点名黑幕。
        echo.skipLocationReveal = true;
        StoryDirector.Ensure().Play(new List<StoryBeat> { echo }, () =>
        {
            SaveSystem.Instance?.Save();
            onDone?.Invoke();
        });
    }

    // ---------- N8｜第 8 章：结局演出 ----------

    static void PlayN8(Action onDone)
    {
        // 【2026-11-05 难度隔离·硬锁】结局达成 / 周目派定清零不可逆，难度局一律不写。
        if (DifficultyRunBlocksStory()) { onDone?.Invoke(); return; }

        var data = SaveSystem.Instance?.Data;
        var id = StoryEnding.Resolve(data);

        if (id == StoryEnding.EndingId.None)
        {
            // 理论上不会发生（第 8 章必然已选过）。兜底：不留黑屏，直接放行。
            onDone?.Invoke();
            return;
        }

        StoryEnding.MarkAchieved(id);

        var beats = new List<StoryBeat>();
        switch (id)
        {
            case StoryEnding.EndingId.Happy: BuildHappy(beats); break;
            case StoryEnding.EndingId.BadHome: BuildBadHome(beats); break;
            case StoryEnding.EndingId.BadGate: BuildBadGate(beats); break;
            case StoryEnding.EndingId.True: BuildTrue(beats); break;
        }

        StoryDirector.Ensure().Play(beats, () =>
        {
            // 通关第 8 章：本周目支线派定归零；下一周目重通第 1 章后由 EnsureForkRoll 重新随机派定（2026-10-21 拍板）
            // 【2026-10-23 两条制】两次派定记录一并清（与 SaveData.MarkChapterCleared 同口径）
            if (data != null)
            {
                data.chosenBranch = 0;
                data.branchRoll1 = 0;
                data.branchRoll2 = 0;
            }
            SaveSystem.Instance?.Save();
            // 【2026-10-23 主人拍板「最后一关后剧情二选一」】结局演出之后接终章余音：
            // 第一次打完主线 → 出「回家 / 追查真相」二选一（选过就不再播，幂等）
            TryPlayFinaleChoice(onDone);
        });
    }

    // ---------- 终章追查线（2026-10-23 主人拍板「最后一关后剧情二选一，选完再出几关进完整剧情」） ----------
    // 流程：N8 结局演完 → PlayFinaleChoice（二选一，只播一次）→ 选「追查」→ 冒险页出现 2 个追查关
    //       （FinaleBattleMode）→ 第 1 关打完播 PlayFinaleMid（揭底中段）→ 第 2 关打完播 PlayFinaleFinale（完整揭底）。
    // 文案为草拟稿（调性：有趣 / 结果先于隐喻），主人可全改；名字 ≤7 汉字。

    /// <summary>终章余音二选一：只在第一次打完主线时播（postFinalChoice==0），选过永不重播。</summary>
    static void TryPlayFinaleChoice(Action onDone)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null || data.postFinalChoice != 0)
        {
            onDone?.Invoke();
            return;
        }

        var beats = new List<StoryBeat>
        {
            // 【2026-10-31 修】原来固定用 EndHappy 背景 +「庆功宴摆了三天」，但选 C 的《留下的是她》
            // 里艾丽娅已经坐进沉座，不可能有庆功宴。改成中性场景（公会大厅、长桌没撤），任何结局都接得住。
            StoryDirector.Narration("回城后的第三个夜里，公会大厅的长桌还没撤。你弯腰捡东西时，在桌底摸到一张没写完的领用单。").Bg(StoryBackgrounds.GuildHall),
            StoryDirector.Narration("装填人一栏，签着一个花体的 M。日期从十一年前排到三个月前——中间没断过。"),
            StoryDirector.Solo("你", "……十一年。每一支进裂隙的队伍，箱子都是同一个人装的？", StoryPortraits.Player),
            StoryDirector.Solo("你", "这账要是真的，公会大门上那块『英魂长存』的匾，怕是要换个挂法。", StoryPortraits.Player),
            new StoryBeat
            {
                leftName = "你",
                leftPortraitId = StoryPortraits.Player,
                text = "这张单子，怎么处理？",
                speaker = -1,
                choices = new[]
                {
                    "算了，先回家补觉。明天的事交给明天的我。",   // 回家：本周目到此收束
                    "不行。这事我现在就去装备科问个明白。"         // 追查：解锁 2 个追查关
                }
            }
        };

        StoryDirector.Ensure().Play(beats, null, choice => ApplyFinaleChoice(choice, onDone));
    }

    /// <summary>分支选择落账 + 即时回响（必须有回响，否则选择感会消失——照第 7 章口径）。</summary>
    static void ApplyFinaleChoice(int index, Action onDone)
    {
        // 【2026-11-05 难度隔离·硬锁】postFinalChoice / 追查关解锁不可逆，难度局一律不写。
        if (DifficultyRunBlocksStory()) { onDone?.Invoke(); return; }

        var data = SaveSystem.Instance?.Data;
        if (data != null) data.MarkFinaleChoice(index + 1);   // 1=回家 2=追查

        StoryBeat echo;
        if (index == 0)
        {
            echo = StoryDirector.Narration("你把领用单原样压回桌底。有些账，还是别算得太清楚。");
        }
        else
        {
            echo = StoryDirector.Narration("装备科的门没锁，里面亮着一盏灯。冒险页上，那盏灯也为你亮了起来。");
        }

        // 【2026-12-17 主人拍板·合黑幕】选项回响同景续话，首拍 SkipReveal 不再弹一道地点名黑幕。
        echo.skipLocationReveal = true;
        StoryDirector.Ensure().Play(new List<StoryBeat> { echo }, () =>
        {
            SaveSystem.Instance?.Save();
            onDone?.Invoke();
        });
    }

    /// <summary>追查第 1 关打完：揭底中段（FinaleBattleMode 结算链调，战斗场景内播）。</summary>
    public static void PlayFinaleMid(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("装备科的库房比想象里深。最里面的柜子上了三把锁，锁上贴着同一张封条：内部流转，勿问。"),
            StoryDirector.Narration("柜子里没有钱，也没有装备——只有一摞码得整整齐齐的空纸箱。每个箱面写着一支队伍的编号。"),
            // 【2026-11-29 修编号】领用单日期从十一年前排到三个月前，最后一行＝三个月前＝第七支
            //（N2 七块碑最后一块＝三个月前＝艾丽娅那支）；全文无「第九支」设定，改回真源编号。
            StoryDirector.Solo("你", "第七支……领用单最后一行的编号，就是这些箱子。进裂隙前一天，这批箱子被人单独领走了。", StoryPortraits.Player),
            StoryDirector.Narration("箱底压着一张字条，墨迹很新：「想知道答案，就去它们最后停下的地方。」"),
        };
        // 【2026-10-24 主人拍板「黑幕可以加地点或需要玩家知道的字幕」】本段没有背景图，黑幕字幕直接点名地点
        StoryDirector.Ensure().Play(beats, onDone, null, false, "装备科·库房");
    }

    /// <summary>
    /// 追查第 2 关打完：完整揭底演出（本设计线的终点）。播完置 finaleStoryPlayed 防重播（幂等：已播过直接放行）。
    /// </summary>
    public static void PlayFinaleFinale(Action onDone)
    {
        var data = SaveSystem.Instance?.Data;
        if (data != null && data.finaleStoryPlayed)
        {
            onDone?.Invoke();
            return;
        }

        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("箱子堆的最深处，一个头发花白的女人正就着灯装箱。手法快得完全不像这个年纪。"),
            StoryDirector.Solo("梅莉莎", "手别伸过来。箱子很沉，你抱不动。", StoryPortraits.Melissa),
            // 【2026-10-31 修】原「两百多支队伍」与碑上七支、每三年一次的量级差两个数量级，改成不报数
            StoryDirector.Solo("你", "M。装备科记录员。十一年，每一支进裂隙的队伍的箱子，全是你装的。", StoryPortraits.Player),
            StoryDirector.Solo("梅莉莎", "装了十一年，就赌一件事——总有一支队伍，会把我预感的那些事，一件不差全碰上。", StoryPortraits.Melissa),
            StoryDirector.Solo("梅莉莎", "今天，应验了。", StoryPortraits.Melissa),
            StoryDirector.Narration("她把最后一个箱子推到你面前。箱面写着：给追到这儿的人。"),
            StoryDirector.Solo("梅莉莎", "回去吧。以后进裂隙的箱子，换你来装。", StoryPortraits.Melissa),
            StoryDirector.Narration("——《像素冒险：裂隙之刃》 装了十一年箱子的人，今天把钥匙交了出来。"),
        };

        // 【2026-10-24 主人拍板】同 PlayFinaleMid：无背景图，黑幕字幕点名地点
        StoryDirector.Ensure().Play(beats, () =>
        {
            if (data != null)
            {
                data.finaleStoryPlayed = true;
                SaveSystem.Instance?.Save();
            }
            onDone?.Invoke();
        }, null, false, "装备科·库房");
    }

    static void BuildHappy(List<StoryBeat> b)
    {
        b.Add(StoryDirector.Narration("沉座在你面前碎成八瓣。第八块空碑，终于不用刻名字了。").Bg(StoryBackgrounds.EndHappy).Shake());
        b.Add(StoryDirector.Solo("艾丽娅", "结束了。对我们来说，结束了。", StoryPortraits.Xiaomei));
        b.Add(StoryDirector.Narration("你们拼命往回跑。跑出口的时候天亮得刺眼。"));
        b.Add(StoryDirector.Solo("艾丽娅", "……三枚铜板。我还没还。", StoryPortraits.Xiaomei));
        b.Add(StoryDirector.Solo("你", "不急。你欠账的时间比我长多了。", StoryPortraits.Player));
        b.Add(StoryDirector.Solo("艾丽娅", "那我用以后还。够不够长？", StoryPortraits.Xiaomei));
        b.Add(StoryDirector.Narration("——《像素冒险：裂隙之刃》 追上她的人，终于赶上了。"));
        // 收尾钩子：裂缝意志不出立绘，改成纯黑屏 + 一句话（定案 2026-09-21）
        b.Add(StoryDirector.BlackLine("……你们以为砸了它，就结束了？"));
    }

    static void BuildBadHome(List<StoryBeat> b)
    {
        b.Add(StoryDirector.Narration("你先把她背了回去。剩下的那段路，你一个人又走了一遍。").Bg(StoryBackgrounds.EndBadHome));
        b.Add(StoryDirector.Narration("她确实活下来了。医官说恢复得不错。"));
        b.Add(StoryDirector.Narration("只是从那以后，她每隔几天就会忘记一件事。先是裂隙里的名字，再是阿尔托的全名。"));
        b.Add(StoryDirector.Solo("艾丽娅", "……今天我是不是又问过你一遍，我欠你多少钱？", StoryPortraits.Xiaomei));
        b.Add(StoryDirector.Solo("你", "三枚铜板。你每天都问，我每天都答。", StoryPortraits.Player));
        b.Add(StoryDirector.Solo("艾丽娅", "那你别嫌烦。", StoryPortraits.Xiaomei));
        b.Add(StoryDirector.Narration("她回来了一半。剩下那一半，留在了最深处的雪里。"));
        b.Add(StoryDirector.Narration("——《像素冒险：裂隙之刃》 你救回来了她，但没救回来全部。"));
    }

    static void BuildBadGate(List<StoryBeat> b)
    {
        b.Add(StoryDirector.Narration("折返到巨岩深窟的洞窟时，她坐了上去。黑石合拢成椅背的那一刻，她回头看了你最后一眼。").Bg(StoryBackgrounds.EndBadGate).Shake());
        b.Add(StoryDirector.Narration("裂隙真的止住了。王国今年没有新的裂缝记录。公会照常发任务、照常清点人数、照常涨价。"));
        b.Add(StoryDirector.Solo("会长", "牺牲少数保全多数——这就是结算方式。", StoryPortraits.GuildMaster));
        b.Add(StoryDirector.Solo("你", "她的名字，写进去吗。", StoryPortraits.Player));
        b.Add(StoryDirector.Narration("会长没有回答。你也知道答案。"));
        b.Add(StoryDirector.Narration("每年这个时候，你都会去那道裂缝口站着，等一件不会发生的事。"));
        b.Add(StoryDirector.Narration("——《像素冒险：裂隙之刃》 世界保住了。这笔账，只有你一个人记得。"));
    }

    static void BuildTrue(List<StoryBeat> b)
    {
        b.Add(StoryDirector.Narration("沉座崩解的最后，你看到一个不属于这里的东西卡在碎裂的晶体里——一张叠了十一年的纸条。").Bg(StoryBackgrounds.EndTrue).Shake());
        // 【2026-11-29 修编号】上一拍是「叠了十一年的纸条」＝十一年前那支＝灰鸦小队
        //（N2 第三块碑「M. 灰鸦小队 记录员」、C04 灰鸦墓志）；全文无「第九支」设定，按真源改。
        b.Add(StoryDirector.Solo("梅莉莎", "那是我塞的。灰鸦小队的箱子。", StoryPortraits.Melissa));
        b.Add(StoryDirector.Narration("她从崩落的那头走过来，径直走到裂隙的中心，走得比你还稳。"));
        b.Add(StoryDirector.Solo("梅莉莎", "我装箱装了十一年。今天开始，我不用装了。", StoryPortraits.Melissa));
        b.Add(StoryDirector.Narration("——《像素冒险：裂隙之刃》 装了十一年箱子的人，今天空着手回家。"));
    }
}
