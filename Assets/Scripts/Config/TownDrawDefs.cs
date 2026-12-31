using UnityEngine;

/// <summary>
/// 局外「史莱姆农场」抽奖配置真源（2026-12-16 主人拍板：形式 E 点击史莱姆）。
/// <para>【2026-12-16 17:26 三次改版 · 主人最新口径】界面打开时场上有几只普通史莱姆在走动；
/// 单抽 = 随机压扁一只 → 「抽奖完成」横幅 → 获得弹窗（1 件，不涉及宝箱 / 凑数）；
/// 十连 = 场上固定 12 只普通史莱姆（>10）+ 保底 1 只特殊（稀有；第 10 次十连为史诗）+ 概率额外 1 只特殊；
/// 随机先后被压扁（玩家也可手动点扁）→ 每压扁一只若带宝箱则从头顶飘「宝箱 +1」（特殊必有、普通有几率，
/// 总数恒为 10 个）→ 全部压扁后弹「抽奖完成」横幅 → 再出获得弹窗（10 件）。</para>
/// <para>奖励口径：每只带宝箱的史莱姆对应 1 份奖励（共 10 份）；特殊（稀有 / 史诗）按品质给：
/// 稀有（紫）= 稀有+（装备 / 道具 / 技能）；史诗（金）= 史诗 / 传说（装备 / 道具 / 技能）；
/// 其余用普通池补足（装备 55% / 技能 25% / 金币 12% / 钻石 8%）。</para>
/// <para>保底（2026-12-24 改按抽数）：1 次十连保底稀有（保底 1 只稀有+史莱姆）；
/// 累计 <see cref="PityLegendPulls"/> 抽必出史诗（单抽 +1 / 十连 +10 / 免费抽 +1 都计数，落 SaveData.townDrawPityPulls，出史诗清零）。
/// 历史累计 <see cref="SkipVideoUnlockPulls"/> 抽解锁「跳过抽奖视频」勾选框（落 SaveData.townDrawTotalPulls，永不清零）。
/// 保底奖励可以是装备也可以是道具。</para>
/// </summary>
public static class TownDrawDefs
{
    // ── 价格（2026-12-31 主人拍板：抽奖改按钻石 + 广告；每日首抽免费 → 看广告一次 → 之后钻石）──
    /// <summary>单抽价格（钻石；每日首次免费、第二次看广告，之后花钻抽）。</summary>
    public const int SingleCostDiamond = 50;
    /// <summary>十连价格（钻石，9 折）。</summary>
    public const int TenCostDiamond = 450;

    // ── 场上史莱姆 ──
    /// <summary>界面打开时场上走动的普通史莱姆数量（初始氛围）。</summary>
    public const int AmbientSlimeCount = 4;
    /// <summary>十连固定生成的普通史莱姆数量（>10：普通有几率掉宝箱，数量要够凑满 10 个宝箱）。</summary>
    public const int TenNormalCount = 12;
    /// <summary>十连最终奖励件数（= 压扁时「宝箱 +1」总个数 = 获得弹窗条目数）。</summary>
    public const int TenRewardCount = 10;
    /// <summary>十连除保底 1 只特殊史莱姆外，额外再多 1 只稀有 / 史诗的概率。</summary>
    public const float TenExtraSpecialChance = 0.35f;
    /// <summary>额外那只特殊史莱姆出史诗（否则稀有）的概率。</summary>
    public const float TenExtraLegendChance = 0.30f;

    // ── 保底 / 跳过视频解锁（2026-12-24 主人拍板：保底改按抽数，单抽 +1、十连 +10 都计数）──
    /// <summary>【2026-12-24 停用】旧「连续 10 次十连保底史诗」，口径改为按抽数（见 PityLegendPulls），常量保留防外部引用断链。</summary>
    public const int TenPityLegendCount = 10;
    /// <summary>累计抽满多少抽必出史诗（单抽 +1 / 十连 +10 / 免费抽 +1，计数落 SaveData.townDrawPityPulls，出史诗清零）。</summary>
    public const int PityLegendPulls = 100;
    /// <summary>历史累计抽满多少抽后出现「跳过抽奖视频」勾选框（落 SaveData.townDrawTotalPulls，永不清零）。</summary>
    public const int SkipVideoUnlockPulls = 100;
    /// <summary>技能已全解锁时，技能档转金币。</summary>
    public const int SkillFallbackGold = 150;

    // ── 场上史莱姆 / 抽取 / 史诗史莱姆王（2026-12-27 主人拍板：不按压扁、抽一只少一只；去诱饵与升级，只有单抽 / 10连）──
    /// <summary>【2026-12-27】诱饵经营 + 农田升级开关：停用后界面只有单抽 / 10连，战斗结算不再掉诱饵。</summary>
    public const bool BaitEnabled = false;
    /// <summary>【2026-12-31 主人拍板】单抽 / 十连演出用的最低普通史莱姆数量（场上不足时临时补齐，不占存档数量）。</summary>
    public const int FieldSlimeCount = 4;
    /// <summary>【2026-12-31 主人拍板】农场普通史莱姆上限（定时刷新最多攒到 20 只）。</summary>
    public const int FieldSlimeMax = 20;
    /// <summary>【2026-12-31】首次开农场时初始普通史莱姆数量。</summary>
    public const int FieldInitSlimeCount = 4;
    /// <summary>【2026-12-31 主人拍板】每隔 10 分钟判定一次，有概率出现 1 只（诱饵加速时判定间隔减半）。</summary>
    public const int FieldSpawnIntervalSec = 600;
    /// <summary>【2026-12-31】每次到点判定出现 1 只史莱姆的概率（主人口径「10 分钟有概率出现 1 只」）。</summary>
    public const float FieldSpawnChance = 0.5f;

    // ── 诱饵加速（2026-12-31 主人拍板：每日阶梯付费，持续 30 分钟出现间隔缩短一半）──
    /// <summary>诱饵加速持续秒数（30 分钟）。</summary>
    public const int BaitBuffDurationSec = 1800;
    /// <summary>诱饵加速时刷新判定间隔倍率（0.5 = 10 分钟缩短为 5 分钟）。</summary>
    public const float BaitBuffIntervalScale = 0.5f;
    /// <summary>诱饵每日第 2 次费用（金币）；第 1 次看广告，第 3 次 500 金币，第 4 次起 50 钻石，每日重置。</summary>
    public const int BaitGoldCost2 = 300;
    public const int BaitGoldCost3 = 500;
    public const int BaitDiamondCost4 = 50;
    /// <summary>广告不可用时第 1 次诱饵的兜底金币价（按主人给的基准价 500 金币）。</summary>
    public const int BaitFallbackGold = 500;

    // ── 点击普通史莱姆压扁的小奖励（2026-12-31 主人拍板：大部分是 10 金币，带小概率暴击/道具/钻石）──
    // 权重合计 1000：金币10 750 / 金币20 120 / 金币50 70 / 暴击金币188 35 / 强化材料 20 / 钻石5 5
    public const int SquashGold10Weight = 750;
    public const int SquashGold20Weight = 120;
    public const int SquashGold50Weight = 70;
    public const int SquashCritGoldWeight = 35;
    public const int SquashItemWeight = 20;
    public const int SquashDiamondWeight = 5;
    public const int SquashGoldAmount = 10;
    public const int SquashBigGoldAmount = 20;
    public const int SquashGold50Amount = 50;
    public const int SquashCritGoldAmount = 188;
    public const int SquashDiamondAmount = 5;
    public const string SquashItemId = "item_mat_decompose";
    public const int SquashItemMin = 1;
    public const int SquashItemMax = 2;

    // ── 压扁上瘾向玩法（2026-12-31 主人拍板：幸运保底 / 闪光史莱姆 / 积分换免费抽，纯单机；连击倍率已删）──
    /// <summary>幸运值上限：连续压扁未出大奖累积幸运值，每点额外 +1% 暴击率，满值下一只必出暴击。</summary>
    public const int SquashLuckyMax = 10;
    /// <summary>每点幸运值给暴击档额外加的权重（总权重 1000，10 权重 = 1%）。</summary>
    public const int SquashLuckyCritBonusWeight = 10;
    /// <summary>刷出闪光史莱姆的概率（普通史莱姆生成时判定一次并持久化，压扁必出大奖）。</summary>
    public const float ShinySlimeChance = 0.08f;
    public const int ShinyGoldWeight = 85;
    public const int ShinyDiamondWeight = 15;
    /// <summary>【2026-12-31 主人拍板】史莱姆王 = 好货预告（不再抽中王吃加成、不再按抽中王消失）：
    /// 出现后 KingGoodWindowPulls 抽之内大概率出史诗，抽到史诗（Tier≥2）后王消失；窗口抽数用完仍未出史诗王也消失。</summary>
    public const int KingGoodWindowPulls = 10;
    /// <summary>【2026-12-31】随机好货预告出现概率：每次抽奖收尾小概率出现王（已在场不重复掷）；另保底将触发时必出现。</summary>
    public const float KingSpawnChance = 0.05f;
    /// <summary>王在场时：单抽每抽走「史诗档奖池」（Tier≥2 传说装备 / 史诗道具）的概率（25% → 10 抽内约 94% 出史诗）。</summary>
    public const float KingSingleGoodChance = 0.25f;
    /// <summary>王在场时：十连保底那只特殊史莱姆变史诗的概率（否则稀有）。</summary>
    public const float KingGuaranteeLegendChance = 0.80f;
    /// <summary>王在场时：十连额外特殊史莱姆概率提升（本常量）、其中史诗概率提升（KingExtraLegendChance）。</summary>
    public const float KingExtraSpecialChance = 0.60f;
    public const float KingExtraLegendChance = 0.50f;
    /// <summary>【2026-12-31】点击史莱姆王有几率才开口（不是每次都说）；气泡还在时不重复触发。</summary>
    public const float KingSpeakChance = 0.35f;
    /// <summary>点击史莱姆王两次判定之间的最短间隔（秒），防连点刷屏。</summary>
    public const float KingSpeakCooldown = 1.2f;
    /// <summary>王开口时额外触发「王之赐福」（30 分钟诱饵加速）的概率。</summary>
    public const float KingBlessChance = 0.08f;

    // ── 普通史莱姆主奖池大类权重（装备 / 道具 / 金币 / 钻石，合计 100）──
    // 【2026-12-23 主人拍板「抽奖不该抽出技能」】技能档整体移出史莱姆农场奖池。
    // 【2026-12-24 17:08 主人拍板】装备 55 / 道具 25 / 金币 15 / 钻石 5（合计 100）；
    // 公示与掷奖同源：以下常量公开，概率公示弹窗直引，杜绝「看到的不是真概率」。
    public const int WeightEquip = 55;
    public const int WeightItem = 25;
    public const int WeightGold = 15;
    public const int WeightDiamond = 5;

    // ── 装备档内品质权重（合计 100；RollEquipRarity 与概率公示同源）──
    public const int EquipCommonWeight = 45;
    public const int EquipUncommonWeight = 30;
    public const int EquipRareWeight = 20;
    public const int EquipLegendWeight = 5;

    // ── 农场免费单抽（精简池）权重（合计 100；RollFreePrize 与概率公示同源）──
    public const int FreeEquipWeight = 75;
    public const int FreeItemWeight = 25;

    // ── 道具池内权重（合计 100；普通池 / 免费池共用 RollFreeItemPrize，与公示同源）──
    // 【2026-12-27 主人拍板「史莱姆农场抽奖有几率掉」】道具池新增洗练石（钱包资源，1~2 颗）。
    public const int FreeItemDecomposeWeight = 55;   // 分解材料 3~6
    public const int FreeItemForgetWeight = 20;      // 遗忘药水 1
    public const int FreeItemEnchantStoneWeight = 25; // 洗练石 1~2
    public const int FreeItemEnchantStoneMin = 1;
    public const int FreeItemEnchantStoneMax = 2;

    // ── 稀有 / 史诗史莱姆「品质奖」权重（装备 / 道具；技能档已移出）──
    // 【2026-12-24】公示与掷奖同源：公开供概率公示直引，不写死第二份。
    public const int RareWeightEquip = 70;
    public const int RareWeightItem = 30;
    public const int LegendWeightEquip = 75;
    public const int LegendWeightItem = 25;

    public enum PrizeKind { Equip, Skill, Item, Gold, Diamond, EnchantStone }

    /// <summary>史莱姆品质：普通（蓝）/ 稀有（紫）/ 史诗（金），与主人给的三套序列帧一一对应。</summary>
    public enum SlimeColor { Normal, Rare, Legend }

    /// <summary>序列帧状态：idle / spawn / walk / squash（目录名同小写）。</summary>
    public enum FrameState { Idle, Spawn, Walk, Squash }

    /// <summary>稀有 / 史诗史莱姆的奖励类型（保底可以是装备也可以是道具）。</summary>
    public enum HighDropKind { Equip, Item, Skill }

    /// <summary>道具奖励条目：道具 id + 数量区间（数量由 Random.Range 取闭区间）。</summary>
    public struct ItemDrop
    {
        public string defId;
        public int minAmount;
        public int maxAmount;

        public ItemDrop(string defId, int minAmount, int maxAmount)
        {
            this.defId = defId;
            this.minAmount = minAmount;
            this.maxAmount = maxAmount;
        }
    }

    /// <summary>稀有史莱姆（紫）道具池：天赋石 / 遗忘药水（普通史莱姆不出道具）。</summary>
    public static readonly ItemDrop[] RareItemDrops =
    {
        new ItemDrop("item_talent_stone", 3, 6),
        new ItemDrop("item_forget_potion", 1, 1),
    };

    /// <summary>史诗史莱姆（金）道具池：高级招募卷 / 天赋石 / 遗忘药水。</summary>
    public static readonly ItemDrop[] LegendItemDrops =
    {
        new ItemDrop("item_scroll_merc_legendary", 1, 1),
        new ItemDrop("item_talent_stone", 12, 20),
        new ItemDrop("item_forget_potion", 3, 3),
    };

    // ── 序列帧播放帧率（序列帧张数不写死：按目录内连续编号探测）──
    // 2026-12-16 17:01 主人提供完整序列帧（idle/walk 20 帧、spawn/squash 24 帧，设计稿 12fps）：
    // 走动 12fps 贴设计稿；idle 略慢显悠闲；spawn / squash 略快于设计稿，避免单抽等太久。
    public const float FpsIdle = 10f;
    public const float FpsSpawn = 16f;
    public const float FpsWalk = 12f;
    public const float FpsSquash = 18f;

    public static float FpsOf(FrameState s)
    {
        if (s == FrameState.Spawn) return FpsSpawn;
        if (s == FrameState.Walk) return FpsWalk;
        if (s == FrameState.Squash) return FpsSquash;
        return FpsIdle;
    }

    /// <summary>掷普通史莱姆的奖池大类（装备 / 道具 / 金币 / 钻石，合计 100，无技能）。</summary>
    public static PrizeKind RollCategory()
    {
        int total = WeightEquip + WeightItem + WeightGold + WeightDiamond;
        int r = Random.Range(0, total);
        if (r < WeightEquip) return PrizeKind.Equip;
        if (r < WeightEquip + WeightItem) return PrizeKind.Item;
        if (r < WeightEquip + WeightItem + WeightGold) return PrizeKind.Gold;
        return PrizeKind.Diamond;
    }

    /// <summary>掷稀有 / 史诗史莱姆的奖励类型：装备 / 道具（保底可以是装备也可以是道具，无技能）。</summary>
    public static HighDropKind RollHighDropKind(bool legend)
    {
        int we = legend ? LegendWeightEquip : RareWeightEquip;
        int wi = legend ? LegendWeightItem : RareWeightItem;
        int r = Random.Range(0, we + wi);
        if (r < we) return HighDropKind.Equip;
        return HighDropKind.Item;
    }

    /// <summary>
    /// 掷装备品质。装备档内部分配：普通 45 / 优秀 30 / 稀有 20 / 传说 5。
    /// <paramref name="atLeastRare"/> = 紫史莱姆 / 十连保底；<paramref name="forceLegend"/> = 金史莱姆。
    /// </summary>
    public static Rarity RollEquipRarity(bool atLeastRare = false, bool forceLegend = false)
    {
        if (forceLegend) return Rarity.Legendary;
        int r = Random.Range(0, 100);
        Rarity rolled = r < EquipCommonWeight ? Rarity.Common
            : r < EquipCommonWeight + EquipUncommonWeight ? Rarity.Uncommon
            : r < EquipCommonWeight + EquipUncommonWeight + EquipRareWeight ? Rarity.Rare
            : Rarity.Legendary;
        return atLeastRare && rolled < Rarity.Rare ? Rarity.Rare : rolled;
    }

    /// <summary>掷技能品质：普通 60 / 稀有 33 / 传说 7（三档，Epic 已废弃不产出）。</summary>
    public static SkillRarity RollSkillRarity(bool atLeastRare = false, bool forceLegend = false)
    {
        if (forceLegend) return SkillRarity.Legendary;
        int r = Random.Range(0, 100);
        SkillRarity rolled = r < 60 ? SkillRarity.Common : r < 93 ? SkillRarity.Rare : SkillRarity.Legendary;
        return atLeastRare && rolled == SkillRarity.Common ? SkillRarity.Rare : rolled;
    }

    /// <summary>掷一份道具奖励（稀有池 / 史诗池），数量在区间内均匀取。</summary>
    public static ItemDrop RollItemDrop(bool legend)
    {
        var pool = legend ? LegendItemDrops : RareItemDrops;
        return pool[Random.Range(0, pool.Length)];
    }

    /// <summary>金币档返还 80~150（低于单抽价，抽不完）。</summary>
    public static int RollGoldAmount() => Random.Range(80, 151);
    /// <summary>钻石档返还 10~30。</summary>
    public static int RollDiamondAmount() => Random.Range(10, 31);

    // ── 美术路径（2026-12-20 主人把文件夹挪出抽奖，统一放 Resources/UI/史莱姆农场/）──
    // 序列帧在 动画序列/{普通,史诗}/{idle,spawn,walk,squash}/0001..NNNN（稀有序列帧已删，稀有史莱姆复用普通序列）。
    // 静态图（史莱姆_普通/稀有/史诗）只在序列帧缺失时由 SlimeFrameAnimator 兜底并报错。
    // 缺图只 LogError 不造图（AGENTS.md §4 施工红线）。
    const string ArtRoot = "UI/史莱姆农场/";
    public const string ArtSlimeNormal = ArtRoot + "史莱姆_普通";
    public const string ArtSlimeRare = ArtRoot + "史莱姆_稀有";
    public const string ArtSlimeLegend = ArtRoot + "史莱姆_史诗";
    /// <summary>主界面入口图标（像素风魔法宝箱）。</summary>
    public const string ArtEntryIcon = ArtRoot + "抽奖入口图标";
    /// <summary>单抽按钮图（2026-12-31 换去掉「抽奖」字样的无字底图，运行时叠「免费 / 看广告 / 50钻抽奖」）。</summary>
    public const string ArtSingleButton = ArtRoot + "抽奖按钮_无字";
    public const string ArtTenButton = ArtRoot + "十连抽按钮";
    /// <summary>农场主界面底图（2026-12-31 主人换「纯农场背景_无UI」版，500×596；按钮/标题栏另叠）。</summary>
    public const string ArtFarmMain = ArtRoot + "农场奖励背景";
    /// <summary>农场界面顶部标题栏木牌（2026-12-31 主人提供，400×72）。</summary>
    public const string ArtTitleBanner = ArtRoot + "标题栏";
    /// <summary>奖励界面底图（与主界面同图；保留旧名兼容）。</summary>
    public const string ArtFarmBackground = ArtRoot + "农场奖励背景";
    /// <summary>全部压扁后弹出的「抽奖完成」金色庆典横幅（2026-12-16 主人提供）。</summary>
    public const string ArtCompleteBanner = ArtRoot + "抽奖完成横幅";

    const string AnimRoot = ArtRoot + "动画序列/";
    /// <summary>单条序列最多探测多少帧（防死循环；现有序列 20 / 24 帧）。</summary>
    public const int MaxProbeFrames = 64;

    /// <summary>史莱姆静态图唯一出口（序列帧缺失时的兜底；正常走序列帧）。</summary>
    public static Sprite SlimeSprite(SlimeColor c)
    {
        string path = c == SlimeColor.Legend ? ArtSlimeLegend
            : c == SlimeColor.Rare ? ArtSlimeRare : ArtSlimeNormal;
        var sp = Resources.Load<Sprite>(path);
        if (sp == null)
            Debug.LogError("[TownDraw] 史莱姆静态图缺失：Resources/" + path + "（不造图）");
        return sp;
    }

    /// <summary>序列帧目录名（中文，与主人放的目录一致）。稀有序列帧已删（2026-12-30 主人拍板只留普通/史莱姆王），稀有复用普通序列。</summary>
    public static string AnimFolder(SlimeColor c)
    {
        if (c == SlimeColor.Legend) return "史诗";
        return "普通";
    }

    /// <summary>序列帧状态目录名（小写英文）。</summary>
    public static string StateFolder(FrameState s)
    {
        if (s == FrameState.Spawn) return "spawn";
        if (s == FrameState.Walk) return "walk";
        if (s == FrameState.Squash) return "squash";
        return "idle";
    }

    /// <summary>第 index（1 起）帧的 Resources 路径（不带扩展名）。</summary>
    public static string FramePath(SlimeColor c, FrameState s, int index1)
        => AnimRoot + AnimFolder(c) + "/" + StateFolder(s) + "/" + index1.ToString("0000");

    /// <summary>概率自检：打印奖池 / 保底 / 史莱姆王口径，供配平核对（全部直引常量，不写死第二份数字）。</summary>
    public static void LogDiagnostics()
    {
        float goldEV = WeightGold / 100f * 115f;
        Debug.Log("[TownDraw] 单抽 " + SingleCostDiamond + " 钻 / 十连 " + TenCostDiamond + " 钻（每日首抽免费→看广告一次→之后钻石）；"
            + "农场普通史莱姆每" + FieldSpawnIntervalSec + "秒判定一次、" + (FieldSpawnChance * 100f).ToString("F0")
            + "% 概率 +1，上限 " + FieldSlimeMax + " 只；点击压扁给少量金币/道具（大部分是 "
            + SquashGoldAmount + " 金币，小概率 " + SquashBigGoldAmount + " 金币或强化材料）；"
            + "诱饵加速 " + BaitBuffDurationSec + " 秒、判定间隔×" + BaitBuffIntervalScale
            + "（每日阶梯：广告→" + BaitGoldCost2 + "金→" + BaitGoldCost3 + "金→" + BaitDiamondCost4 + "钻）；"
            + "十连 = 普通 " + TenNormalCount + " 只 + 保底 1 只特殊"
            + " + " + (TenExtraSpecialChance * 100f).ToString("F0") + "% 额外 1 只特殊（其中 "
            + (TenExtraLegendChance * 100f).ToString("F0") + "% 史诗），最终奖励恒 " + TenRewardCount + " 件；"
            + "普通池 装备" + WeightEquip + "/道具" + WeightItem + "/金币" + WeightGold + "/钻石" + WeightDiamond
            + "（合计" + (WeightEquip + WeightItem + WeightGold + WeightDiamond) + "，无技能），"
            + "道具池 分解材料" + FreeItemDecomposeWeight + "/遗忘药水" + FreeItemForgetWeight + "/洗练石" + FreeItemEnchantStoneWeight + "，"
            + "装备档 普通" + EquipCommonWeight + "/优秀" + EquipUncommonWeight + "/稀有" + EquipRareWeight + "/传说" + EquipLegendWeight + "；"
            + "金币回血期望≈" + goldEV.ToString("F1") + "/件；"
            + "保底 每" + PityLegendPulls + "抽必出史诗（单抽+1/十连+10/免费抽+1，出史诗清零）；"
            + "史诗史莱姆王（好货预告）保底将触发（保底计数≥" + (PityLegendPulls - KingGoodWindowPulls) + "）必出现、"
            + "或每次抽奖收尾 " + (KingSpawnChance * 100f).ToString("F0") + "% 随机出现；"
            + "王在场时单抽每抽 " + (KingSingleGoodChance * 100f).ToString("F0") + "% 走史诗档（" + KingGoodWindowPulls + " 抽内约 "
            + ((1f - Mathf.Pow(1f - KingSingleGoodChance, KingGoodWindowPulls)) * 100f).ToString("F0") + "% 出史诗），"
            + "十连保底位 " + (KingGuaranteeLegendChance * 100f).ToString("F0") + "% 变史诗、额外特殊 "
            + (KingExtraSpecialChance * 100f).ToString("F0") + "% 其中史诗 " + (KingExtraLegendChance * 100f).ToString("F0") + "%；"
            + "抽到史诗及以上或 " + KingGoodWindowPulls + " 抽窗口用完王消失；"
            + "历史累计" + SkipVideoUnlockPulls + "抽解锁跳过抽奖视频；"
            + "诱饵经营/农田升级 " + (BaitEnabled ? "开启" : "停用"));
    }
}
