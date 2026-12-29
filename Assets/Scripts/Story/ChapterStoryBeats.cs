using System;
using System.Collections.Generic;

/// <summary>
/// 叙事 V2.0：第 2–8 章的关键对话节点 N2–N8。
/// 数据来源：Docs/像素冒险：裂隙之刃_叙事重制策划案_V2.0.md §5。
/// 承载原则：只放「情绪峰值」和「不可逆决定」，背景与考据一律走冒险日志线索页。
/// 每个节点 ≤ 12 句、≤ 30 秒、可跳过。
/// </summary>
public static partial class ChapterStoryBeats
{
    /// <summary>
    /// 【2026-11-05 难度隔离·硬锁】难度局（困难/噩梦）不得写剧情结果。
    /// 🔴 唯一难度判定出口：复用 <see cref="BattleManager.NormalOnlyContentAllowed"/>，禁止此处自写 &gt;0 判断。
    /// 本守卫是写入点自保；上游 ShouldPlayChapterStory / ShouldPlayChapter1Ending 仍保留（双保险）。
    /// </summary>
    static bool DifficultyRunBlocksStory()
        => !BattleManager.NormalOnlyContentAllowed(BattleManager.Instance != null ? BattleManager.Instance.BattleDifficulty : 0);

    /// <summary>
    /// 章节 Boss 后尝试播放节点脚本。
    /// 返回 true 表示有脚本在播（调用方应等回调）；false 表示无脚本，直接走奖励流程。
    /// 【2026-10-23 主人二次拍板「8岛全通」】N3/N4 恢复周目分流，判据改 8 岛全通
    /// （SaveData.HasClearedAllSideIslands，跨洗牌轮持久）：未全通播平替版 Alt，全通后（NG+ 重打）播完整版。
    /// </summary>
    public static bool TryPlayPostBoss(int chapter, Action onDone)
    {
        switch (chapter)
        {
            case 1: PlayN1(onDone); return true;
            case 2: PlayN2(onDone); return true;
            case 3: if (SaveSystem.Instance?.Data?.HasClearedAllSideIslands() == true) PlayN3(onDone); else PlayN3Alt(onDone); return true;
            case 4: if (SaveSystem.Instance?.Data?.HasClearedAllSideIslands() == true) PlayN4(onDone); else PlayN4Alt(onDone); return true;
            case 5: PlayN5(onDone); return true;
            case 6: PlayN6(onDone); return true;
            case 7: PlayN7(onDone); return true;
            case 8: PlayN8(onDone); return true;
            default: return false;
        }
    }

    /// <summary>
    /// 章节进关后、首波怪物出现前尝试播放战前剧情（与战后 TryPlayPostBoss 对称的两段式）。
    /// 返回 true 表示有脚本在播（调用方应等回调）；false 表示无脚本，直接刷首波。
    /// 文案方向（2026-09-19 定调）：世界观 + 「玩家 × 艾丽娅」的过往
    /// （三枚铜板买面包 / 转正仪式 / 她介绍你进公会 / 第八支小队），
    /// 并讲清「这是什么地方 / 为什么出现怪 / 跟主线什么关系」。
    /// 配置方式与战后一致：静态数组 + StoryDirector；后续若出剧情配置表可一并迁表。
    /// 【2026-12-17 主人拍板·合黑幕】各章 PlayPreN 首拍一律 .SkipReveal()：进本前章节卡（ChapterSplashOverlay）
    /// 已经出过黑幕，首拍再换背景/无背景都不许再叠第二道黑幕（地点揭示 / PlayIntroVeil）。
    /// </summary>
    public static bool TryPlayPreBattle(int chapter, Action onDone)
    {
        switch (chapter)
        {
            case 1: PlayPre1(onDone); return true;
            case 2: PlayPre2(onDone); return true;
            case 3: PlayPre3(onDone); return true;
            case 4: PlayPre4(onDone); return true;
            case 5: PlayPre5(onDone); return true;
            case 6: PlayPre6(onDone); return true;
            case 7: PlayPre7(onDone); return true;
            case 8: PlayPre8(onDone); return true;
            default: return false;
        }
    }

    // ---------- 战前剧情｜第 1–8 章：每章 2–4 句，首波前弹出 ----------

    /// <summary>
    /// 【2026-10-19 防卡死】进关时把本章战前/战后剧情会用到的立绘与背景提前读进缓存
    /// （StoryAssetLoader 有缓存，重复调无害；同步加载几张图，毫秒级）。
    /// 缺图不中断：StoryPortraits / StoryBackgrounds 自带占位图降级 + LogWarning。
    /// </summary>
    public static void WarmupChapterAssets(int chapter)
    {
        // 立绘：全章固定阵容（player/xiaomei 全章，melissa 第 3/8 章，guildmaster 第 8 章结局）
        StoryPortraits.Warmup(
            StoryPortraits.Player, StoryPortraits.Xiaomei,
            StoryPortraits.Melissa, StoryPortraits.GuildMaster);
        string[] bgs;
        switch (chapter)
        {
            // 【2026-11-15】ch1 战后剑痕三选一挂 Chapter1Stele(森林.jpg)：原先走 default 不预热，
            // 图只能等「打完 Boss→黑幕出现」那一帧首次同步解码，表现为卡一下。补进本章预热表。
            case 1: bgs = new[] { StoryBackgrounds.Chapter1Stele }; break;
            case 2: bgs = new[] { StoryBackgrounds.GraveSeven }; break;
            case 3: bgs = new[] { StoryBackgrounds.MelissaCamp }; break;
            case 4: bgs = new[] { StoryBackgrounds.Windmill }; break;
            case 5: bgs = new[] { StoryBackgrounds.WreckShip }; break;
            case 6: bgs = new[] { StoryBackgrounds.ThroneSeat }; break;
            case 7: bgs = new[] { StoryBackgrounds.AbyssChoice }; break;
            case 8: bgs = new[] { StoryBackgrounds.EndHappy, StoryBackgrounds.EndBadHome, StoryBackgrounds.EndBadGate, StoryBackgrounds.EndTrue }; break;
            default: bgs = null; break;
        }
        if (bgs == null) return;
        for (int i = 0; i < bgs.Length; i++)
            StoryBackgrounds.Get(bgs[i]);
    }

    static void PlayPre1(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            // 【2026-11-29 主人「第七支/第八支没有前言很难懂，说清楚点」】仍是 3 拍，不回退铺垫：
            // ①先讲清「支」=公会给下裂隙队伍的编号，再点名艾丽娅=第七支、三个月未归 + 欠铜板的人；
            // ②第八支交到玩家手上 + 地点 + 任务来路（「学者托你收样本」接第2关引言与图鉴 S011）；
            // ③玩家收尾（铜板钩子留着第7章重逢/Happy 回收）。
            StoryDirector.Narration("公会给下裂隙的队伍按支编号。第七支是艾丽娅带的，三个月前进去就没回来——她还欠你三枚铜板。").SkipReveal(),
            StoryDirector.Narration("现在第八支交到你手上。裂隙第一层，暮影森林，公会学者托你顺路收点植物样本，怪是从缝里渗出来的。"),
            StoryDirector.Solo("你", "三枚铜板，回来再算。走吧。", StoryPortraits.Player),
        };
        StoryDirector.Ensure().Play(beats, onDone);
    }

    static void PlayPre2(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            // 【2026-11-11 背景校对】战前剧情补挂本章背景（图早已在 WarmupChapterAssets 预热，此前只给战后用）：
            // 挂图后自带地点揭示黑场（大字取 StoryBackgrounds.DisplayName）；战后 N 同 ID → 同景续话不重复黑场。
            StoryDirector.Narration("幽冥墓园：城外的旧墓园，三年前起埋着的东西开始往外爬。").Bg(StoryBackgrounds.GraveSeven).SkipReveal(),
            StoryDirector.Narration("你想起艾丽娅曾说过——『这片园里埋着以前的冒险者。公会对外说是地脉波动——你信吗？』"),
            StoryDirector.Solo("你", "第八支小队之前的七支，全都进过裂缝。一个都没回来。", StoryPortraits.Player),
            StoryDirector.Narration("她那时还说——『所以我们才要走到最里面，看看他们到底碰上了什么。』"),
        };
        StoryDirector.Ensure().Play(beats, onDone);
    }

    static void PlayPre3(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("你想起艾丽娅说过——『岔路这边是翡翠秘境。十一年前，有一整支小队消失在这一层。』").SkipReveal(),
            StoryDirector.Narration("她还说——『你转正那天，会长亲自给你别上徽章——他看我们的眼神，像在数还剩几个人。』"),
            // 【2026-11-01 主人拍板「不要回顾剧情这个模式，改成关卡里的」】c3_jungle 两句并入战前
            StoryDirector.Narration("藤蔓后头有一座塌了的石门，门上刻着不属于这个时代的字。"),
            StoryDirector.Narration("守在这里的东西没有名字——它只是记得，有人曾经从这儿走进去，再没出来。"),
            StoryDirector.Solo("你", "路标是新的。有人一直走在我们前面。", StoryPortraits.Player),
        };
        StoryDirector.Ensure().Play(beats, onDone);
    }

    static void PlayPre4(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            // 【2026-11-11 背景校对】同 Pre2：补挂本章背景（预热过但没用上）。
            StoryDirector.Narration("晨曦草原：裂隙第二层的风车草原。叶片一圈三年，替谁数着日子。").Bg(StoryBackgrounds.Windmill).SkipReveal(),
            // 【2026-11-01 主人拍板「不要回顾剧情这个模式，改成关卡里的」】c4_field 两句并入战前
            StoryDirector.Narration("草原的风里混着铁锈味，那是更远处的战火被吹了过来。"),
            StoryDirector.Narration("你在草根下捡到一块木牌，背面刻着一个名字，笔画很新。"),
            StoryDirector.Solo("你", "当年她介绍我进公会的时候，是不是早就知道会有今天？", StoryPortraits.Player),
            StoryDirector.Narration("你想起她的回答——『我只知道我这支小队不能白组。走吧——今天风停了，这不正常。』"),
        };
        StoryDirector.Ensure().Play(beats, onDone);
    }

    static void PlayPre5(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            // 【2026-11-11 背景校对】同 Pre2：补挂本章背景（黑场大字「搁浅的补给船」，与首句文案正好衔接）。
            StoryDirector.Narration("你想起艾丽娅说过——『三条岔路在海岛遗迹汇合。那艘补给船的残骸是新的，最多三个月。』").Bg(StoryBackgrounds.WreckShip).SkipReveal(),
            StoryDirector.Solo("你", "三个月前……正好是我们转正的月份。", StoryPortraits.Player),
            StoryDirector.Narration("她那时还说——『怪物越来越像被赶过来的。有什么东西在深处催它们。』"),
        };
        StoryDirector.Ensure().Play(beats, onDone);
    }

    static void PlayPre6(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("巨岩深窟：再往下，诸神留下的东西就压在这一层底下。").SkipReveal(),
            // 【2026-11-01 主人拍板「不要回顾剧情这个模式，改成关卡里的」】c6_cave 两句并入战前
            StoryDirector.Narration("深窟的石壁上有人用刀刻过字，一层压着一层，像很多人写过同一句话。"),
            StoryDirector.Narration("最上面那行还没写完：『如果你读到这——』"),
            StoryDirector.Narration("你想起艾丽娅出发前那晚的笑脸——『等回来，三枚铜板连本带利还你。』"),
            StoryDirector.Solo("你", "她自己说的，要当面还清。那我就等她回来还。", StoryPortraits.Player),
        };
        StoryDirector.Ensure().Play(beats, onDone);
    }

    static void PlayPre7(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("赤焰炼狱：通往最深处前的最后一层。这里的热不是火——是裂缝本身在烧。").SkipReveal(),
            StoryDirector.Solo("你", "三个月前，她走进这层就再没出来。炼狱烧不穿她留下的脚印。", StoryPortraits.Player),
            StoryDirector.Solo("你", "第八支小队走到这儿的，只剩我一个。那句话的答案要找出来，三枚铜板的账要结清。", StoryPortraits.Player),
        };
        StoryDirector.Ensure().Play(beats, onDone);
    }

    static void PlayPre8(Action onDone)
    {
        var beats = new List<StoryBeat>
        {
            StoryDirector.Narration("永霜雪境：裂隙最深处，雪一直下。这一趟的终点就在前面。").SkipReveal(),
            // 【2026-11-01 主人拍板「不要回顾剧情这个模式，改成关卡里的」】c8_ice 两句并入战前
            StoryDirector.Narration("雪落到剑刃上也不化，就堆在缺口旁边，像它认得这把剑。"),
            StoryDirector.Narration("裂隙在前面收成一条白线。你想起老板娘那本抄满名字的册子，忽然明白她为什么只抄不说。"),
        };
        // 【2026-10-29 叙事体检】第 7 章选 A（先带她回去）后艾丽娅已送回城，不再对她说话；
        // B（一起砸了）/ C（让她坐上去）她仍同行，原台词保留。战前剧情每周目每章只播一次（看过即不重播）。
        var data = SaveSystem.Instance?.Data;
        if (data != null && data.endingChoice == 1)
            beats.Add(StoryDirector.Solo("你", "从三枚铜板到今天。剩下的路，我一个人把它走完。", StoryPortraits.Player));
        else
            beats.Add(StoryDirector.Solo("你", "从三枚铜板到今天。艾丽娅，这笔账，马上就能结清了。", StoryPortraits.Player));
        StoryDirector.Ensure().Play(beats, onDone);
    }



}
