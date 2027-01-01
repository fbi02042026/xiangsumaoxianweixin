using UnityEngine;

/// <summary>
/// 等级系统（2026-10-25 复活，主人拍板「升级提示 + 每个职业提升不同的一个属性」）：
/// · 经验来源 = 【2026-10-25 主人拍板「玩家升级按完成的一次关卡给一次经验，目前只有主线和支线给」】
///   完成一次关卡给一次（90 + 章递增 12；2026-11-05 主人拍板「关卡经验给太少」与隐藏等级经验解耦、单独调参）；
///   击杀不喂经验（旧 AddKillExp 已删，
///   HiddenLevelSystem 隐藏账照旧只管裂缝掉落稀有度）；白名单 = 主线 Normal / 终章追查 Finale / 支线岛 SideIsland，
///   活动副本（金币/徽记/卷轴）、无限裂隙、引导局一律不给（单一出口见 StageFeedsExp）；
/// · 账本 = 【2026-10-25 矫正】真源在存档（SaveData.playerLevel/playerExp），跨关卡/跨章累计。
///   原挂在 RunLoadout（局内）上，但 10-24 拍板「只要打完就清」后每关都是新局 → 等级每关归 1、永远升不了级；
/// · 升级收益 = 每级「本职业倾向」+<see cref="TendencyPointsPerLevel"/> 点（映射见 <see cref="JobTendencyAttr"/>），
///   进战斗按「基底 + (level-1)」一次性重放（见 <see cref="RestoreHeroLevel"/>），不在局内逐级结算；
///   【2026-11-13 追加】法师/游侠每级额外 +1 体质 = +10 血 +1 防（见 <see cref="ExtraVitalityPerLevel"/>），
///   倾向收益（法师魔攻 / 游侠攻速）不变；两条成长统一走 <see cref="ApplyLevelGrowthToAttr"/>；
/// · 升级反馈 = Level Up 特效（结算时刻英雄在场）+ 恭喜升级弹窗（LevelUpPopup，升级前→升级后，
///   点黑幕关闭；【2026-10-25 主人拍板】弹窗不在战斗里弹，挂起到打完回冒险界面（Town 就绪）才触发）；
/// </summary>
public static class LevelSystem
{
    /// <summary>升到 level 级所需经验【2026-12-31 主人「打两关才能升一级有点慢，前期一关升一次」】30+10*lv+lv*lv/2：
    /// 1→2 由 181 降到 40，普通关卡经验 75 → 前期每关稳升 1 级（AddStageClearExp 每关封顶 1 级）；
    /// 二次项不变（49→50 仍 2,820），累计到 50 级 33,932，主线全通即可满级。</summary>
    public static int GetExpForLevel(int level) => 30 + level * 10 + level * level / 2;

    /// <summary>【2027-01-01 v3 主人拍板「等级适量缩短」】上限 150 → 120：
    /// 执照 2027-01-02 五档（D15/C35/B60/A85/S110）全部可达；16 级起需求改陡增段（见 GetPlayerExpForLevel），
    /// 满级累计约 51.4 万 → 全勤约 26 天 / 中度 38 天 / 休闲约 56 天满级（Docs/《留存钩子体系》设计稿 §15.12）。
    /// 天赋左列 150 节点 = 50 行按 [1,120] 线性铺开；佣兵等级上限同批改 120（MercLevelSystem）。</summary>
    public const int MaxLevel = 120;
    // 【2027-01-01 主人「其他的都修改了」】原 ExpOverflowGoldPerExp=5「满级溢出转金币」已撤：
    // 第 8 章满级后 2,678 经验/h × 8h × 5 金 = 10.7 万金/8h（是挂机金币本身的 7 倍、当初被否决那版的 3.3 倍），
    // 满级溢出改走经验书（与到上限同一出口），不再开金币口子。

    // ============================================================
    // 【2027-01-01 留存钩子】前期门槛 + 等级上限闸门
    // 依据：Docs/《留存钩子体系》设计稿_2027-01-01.md（§4 D1→D2 节奏、§7 上限/挂机经验）
    // 口径：D1 打完前 4 关每关升 1 级、第 5 关后停在 5 级约 90.8%（差约 10 点），
    //       次日领挂机经验补满 → 冲 15 级上限 → 解锁 D 级执照（五档首档）。
    // ============================================================

    /// <summary>前期（1~5 级）玩家升级门槛系数 +18%（仅玩家冒险等级账用，战斗内 Hero 曲线不动）。</summary>
    public const float EarlyLevelNeedMul = 1.18f;
    /// <summary>前期系数只作用于 1~5 级（6 级起沿用原曲线，不动后段节奏）。</summary>
    public const int EarlyLevelNeedMax = 5;

    /// <summary>关卡进度等级上限：初始 15 级；每累计通关 5 个普通小关 +10 级；封顶 <see cref="MaxLevel"/>。
    /// 【2027-01-01 v3 参数】旧 10/+5 是 50 级语境；120 级语境下改 15/+10（通 53 关即满上限），
    /// 制造「上午打通本章 → 下午挂机升级 → 明天进下一章」的日循环；与章节等级门槛一纵一横无死锁。</summary>
    public const int LevelCapBase = 15;
    public const int LevelCapStageStep = 5;
    public const int LevelCapLevelStep = 10;

    /// <summary>【2027-01-01 v3 陡增段】16 级起等差步长（need = SteepBase + (lv−16)×SteepStep）：
    /// L30 1,920 / L50 3,520 / L80 5,920 / L100 7,520 / L119 9,040；满级累计 51.4 万。
    /// 想整体调快调慢只动这一个数（80 → 全勤 26 天/休闲 56 天；60/100 各偏慢/偏快一档）。</summary>
    public const int SteepLevelBase = 800;
    public const int SteepLevelStep = 80;

    /// <summary>玩家冒险等级（存档账）升到 level 级所需经验 = 三段曲线：
    /// 1~5 级原曲线 ×1.18（D1 钩子：五关停 5 级 99/109 = 90.8%）；6~15 级原曲线（D2 领挂机冲 16~17 级、F 档达成）；
    /// 16~120 级陡增段 800+(lv−16)×80。战斗内 Hero 曲线 <see cref="GetExpForLevel"/> 不动。</summary>
    public static int GetPlayerExpForLevel(int level)
    {
        if (level > EarlyLevelNeedMax)
        {
            if (level <= 15) return GetExpForLevel(level);
            return SteepLevelBase + (level - 16) * SteepLevelStep;
        }
        int need = GetExpForLevel(level);
        return Mathf.RoundToInt(need * EarlyLevelNeedMul);
    }

    /// <summary>等级上限纯函数：已累计通关普通小关数 → 上限（初始 15；每 5 关 +10；封顶 150）。</summary>
    public static int LevelCapAt(int clearedStageCount)
    {
        int n = Mathf.Max(0, clearedStageCount);
        return Mathf.Min(MaxLevel, LevelCapBase + LevelCapLevelStep * (n / LevelCapStageStep));
    }

    /// <summary>已累计通关普通关卡数（真源 = SaveData.clearedStages，只算普通难度）。</summary>
    public static int ClearedStageCount
    {
        get
        {
            var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
            return data != null && data.clearedStages != null ? data.clearedStages.Count : 0;
        }
    }

    /// <summary>当前等级上限（关卡进度闸门）。</summary>
    public static int LevelCap => LevelCapAt(ClearedStageCount);

    /// <summary>解锁下一档上限所需的累计通关关数（已封顶返回 0）。</summary>
    public static int NextCapStageCount
    {
        get
        {
            int cleared = ClearedStageCount;
            if (LevelCapAt(cleared) >= MaxLevel) return 0;
            return (cleared / LevelCapStageStep + 1) * LevelCapStageStep;
        }
    }

    /// <summary>到上限后的提示（卡在哪、怎么解）；未到上限返回空串。</summary>
    public static string LevelCapHint()
    {
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null) return "";
        int cap = LevelCap;
        if (data.playerLevel < cap) return "";
        if (cap >= MaxLevel) return "已满级 " + MaxLevel + " 级";
        int next = NextCapStageCount;
        return "已到 " + cap + " 级上限 · 通关第 " + next + " 关解锁 " + LevelCapAt(next) + " 级上限";
    }

    /// <summary>「差一点升级」提示（结算/进页钩子用）：当前级经验进度 ≥ percent% 且未满级/未到上限时返回非空文案。</summary>
    public static string NearLevelUpHint(int percent = 85)
    {
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null) return "";
        int lv = Mathf.Max(1, data.playerLevel);
        if (lv >= MaxLevel || lv >= LevelCap) return "";
        int need = GetPlayerExpForLevel(lv);
        if (need <= 0 || data.playerExp <= 0 || data.playerExp * 100 < need * percent) return "";
        int gap = need - data.playerExp;
        if (gap <= 0) return "";
        // 【2027-01-01】挂机宝箱随史莱姆农场（通关第 5 关）开放：未解锁前不能叫玩家「领挂机宝箱补满」
        string how = IdleChestSystem.Unlocked ? "领挂机宝箱即可补满" : "再通关一关即可升级";
        return "还差 " + gap + " 经验升 " + (lv + 1) + " 级 · " + how;
    }

    /// <summary>到等级上限后经验不越线：停在「本级需求 - 1」（界面条满 99%，保持"差一点"）。
    /// 【2027-01-01 v2 主人拍板「挂机溢出的变经验书道具放背包，背包满放邮件」】超出部分不再丢弃：
    /// 攒入 SaveData.expBookFrac，每满 <see cref="ExpBookExpPerUnit"/> 发一本经验书
    ///（背包有位走 <see cref="ItemGrantSystem.GrantItem"/>，没位自动转邮件）；
    /// 满级（MaxLevel）溢出走 <see cref="OverflowAtMaxLevel"/> → 同样转经验书（2027-01-01 撤金币出口）。</summary>
    public const string ExpBookItemId = "item_exp_book";
    public const int ExpBookExpPerUnit = 100;

    static void ClampExpAtLevelCap(SaveData data)
    {
        if (data == null) return;
        if (data.playerLevel >= MaxLevel) return;   // 满级走 OverflowAtMaxLevel（经验书，不转金币）
        if (data.playerLevel < LevelCap) return;
        int need = GetPlayerExpForLevel(data.playerLevel);
        if (need <= 1) return;
        int overflow = data.playerExp - (need - 1);
        if (overflow <= 0) return;
        data.playerExp = need - 1;
        GrantExpBooksFromOverflow(data, overflow);
    }

    /// <summary>溢出经验 → 经验书：零头攒 expBookFrac，满一本发一本（1 本 = ExpBookExpPerUnit 经验）。
    /// 玩家解锁上限后可以用书补一波，也可以攒着等新章 —— 挂机经验永不白挂。</summary>
    static void GrantExpBooksFromOverflow(SaveData data, int overflowExp)
    {
        data.expBookFrac += overflowExp;
        int books = data.expBookFrac / ExpBookExpPerUnit;
        if (books <= 0) return;
        data.expBookFrac -= books * ExpBookExpPerUnit;
        bool ok = ItemGrantSystem.GrantItemOrMail(
            ExpBookItemId, books,
            "经验书到账",
            $"挂机攒下的经验已转成经验书 ×{books}（每本 +{ExpBookExpPerUnit} 经验），在角色页背包点开使用。");
        if (!ok) Debug.LogError("[LevelSystem] 经验书发放失败（既没入包也没发邮件）：" + books);
        else UIManager.Instance?.ShowToast($"溢出经验转成经验书 ×{books}（角色页背包查看）");
        Analytics.LevelCapOverflow(data.playerLevel, LevelCap, books);   // 留存钩子观测：卡等级上限
    }

    /// <summary>满级后溢出经验 → 经验书（2027-01-01 撤掉「溢出转金币」出口：满级后经验 ×5 金会通胀）。
    /// 与到等级上限同一出口 <see cref="GrantExpBooksFromOverflow"/>，书没有上限（主人 01-01「经验书没有上限」）。</summary>
    static void OverflowAtMaxLevel(SaveData data)
    {
        if (data == null || data.playerLevel < MaxLevel || data.playerExp <= 0) return;
        int overflow = data.playerExp;
        data.playerExp = 0;
        GrantExpBooksFromOverflow(data, overflow);
        SaveSystem.Instance?.Save();
    }

    /// <summary>D1「差一点」钩子（2027-01-01 主人「其他的都修改了」）：通关第 1 章第 5 关（普通主线）后，
    /// 若玩家还没靠别的经验冲到 6 级，把经验补到「本级需求 − 10」（5 级 = 99/109 ≈ 90.8%），
    /// 保证「明天领挂机补满升 6 级」不因当关经验/额外来源而落空；已 6 级以上不动、不降级。
    /// 原 90.8% 靠加法凑（375 = 5×75），任何一点额外经验（挂机宝箱/日常/支线）就破，改橡皮筋。</summary>
    static void ApplyD1Stage5Hook(SaveData data)
    {
        if (data == null || data.playerLevel != 5) return;
        int target = GetPlayerExpForLevel(5) - 10;
        if (target > 0 && data.playerExp < target) data.playerExp = target;
    }

    /// <summary>本次通关是不是「第 1 章第 5 关 · 普通主线」（D1 钩子落点）。</summary>
    static bool IsD1HookStage(int chapter, int diff)
    {
        if (chapter != 1 || diff > 0) return false;
        var bm = BattleManager.Instance;
        if (bm == null || bm.Mode == null || bm.Mode.Id != BattleModeId.Normal) return false;
        return bm.currentStage != null && bm.currentStage.stageIndex == 4;
    }

    /// <summary>角色页背包点经验书「使用」：扣 1 本 → 直接给玩家冒险经验（走 AddDirectExp，
    /// 若还在等级上限附近会再次走溢出转书，闭环）。返回是否成功。</summary>
    public static bool UseExpBook()
    {
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null) return false;
        if (!data.TownBagTryConsume(ExpBookItemId, 1)) return false;
        AddDirectExp(ExpBookExpPerUnit, 0, showLevelUpNow: true);
        return true;
    }

    /// <summary>
    /// 【2026-12-31 主人「每次玩家升级加的属性多点」】每级倾向属性点数 1 → 3（满级 +147）：
    /// 狂战 +3 力量、法师/牧师 +6 魔攻、游侠 +3% 攻速 +1.5% 暴击；
    /// 剑盾/重装与法师/游侠的「血 + 防」已按主人「血和防拆开给」独立成 <see cref="HpPerLevel"/> / <see cref="DefensePerLevel"/>，
    /// 不再挂在体质派生上（体质保持基底 5）。
    /// 唯一出口 = <see cref="ApplyLevelGrowthToAttr"/> 与 <see cref="JobTendencyGainText"/>，
    /// 实战回填 / PowerCalc 换装模拟 / 升级弹窗文案三处自动同源，改这里即可。
    /// </summary>
    public const int TendencyPointsPerLevel = 3;
    /// <summary>【2026-12-31 主人「血和防拆开给」】每级独立生命 = 10 × <see cref="TendencyPointsPerLevel"/>，
    /// 写进 <see cref="AttrSystem.LevelBonusHp"/>，与体质派生脱钩。</summary>
    public const int HpPerLevel = 10 * TendencyPointsPerLevel;
    /// <summary>同上，每级独立防御（含魔防）= 1 × <see cref="TendencyPointsPerLevel"/>，写进 <see cref="AttrSystem.LevelBonusDefense"/>。</summary>
    public const int DefensePerLevel = TendencyPointsPerLevel;

    /// <summary>玩家当前等级（存档真源；无存档回落 1）。名牌/抽卡/蓝量等只读消费统一走这里。</summary>
    public static int CurrentLevel
    {
        get
        {
            var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
            return data != null ? Mathf.Max(1, data.playerLevel) : 1;
        }
    }

    /// <summary>
    /// 职业 → 倾向属性（唯一出口）：狂战=力量、法师/牧师=智力、弓手=敏捷、剑盾/重装=体质。
    /// 四属性对六职业，魔法系共智力、坦克系共体质；主人想改职业映射只动这张表（一行一职业）。
    /// </summary>
    public static AttrType JobTendencyAttr(PlayerJobId job)
    {
        switch (job)
        {
            case PlayerJobId.Berserker:   return AttrType.Strength;
            case PlayerJobId.Mage:        return AttrType.Intelligence;
            case PlayerJobId.Priest:      return AttrType.Intelligence;
            case PlayerJobId.Ranger:      return AttrType.Agility;
            case PlayerJobId.SwordShield: return AttrType.Vitality;
            case PlayerJobId.Heavy:       return AttrType.Vitality;
            default:                      return AttrType.Vitality;
        }
    }

    /// <summary>
    /// 职业倾向的**玩家口径展示名**（2026-10-25 主人拍板「剑盾加血 游侠加攻速 法师加魔攻」）。
    /// 弹窗/文案按效果说人话，不报四维源属性名（体质/敏捷/智力）；机制仍走四维源→派生：
    /// 剑盾=体质→每级+10血(+1防)、游侠=敏捷→每级+1%攻速(+0.5%暴击)、法师=智力→每级+2魔攻(+乘区)。
    /// 想改叫法只动这张表（一行一职业）。唯一出口。
    /// </summary>
    public static string JobTendencyLabel(PlayerJobId job)
    {
        switch (job)
        {
            case PlayerJobId.SwordShield: return "生命";
            case PlayerJobId.Ranger:      return "攻速";
            case PlayerJobId.Mage:
            case PlayerJobId.Priest:      return "魔攻";
            case PlayerJobId.Heavy:       return "生命";
            case PlayerJobId.Berserker:   return "力量";
            default:                      return "生命";
        }
    }

    /// <summary>
    /// 倾向属性每升 1 级的**实际收益**文案（升级弹窗「升级后」格用，delta = 本次升级级数）。
    /// 与 AttrSystem.ApplyDerivedAttributes 派生系数同源，改派生系数时同步这里：
    /// 剑盾/重装=体质→每级+10血、游侠=敏捷→每级+1%攻速、法师/牧师=智力→每级+2魔攻、狂战=力量点本身+1。
    /// 2026-11-11 主人「把文案对齐一下」：弹窗原来显示的是倾向点数（+1），被误读成只加 1 点血，改显真实收益。
    /// 【2026-11-13 主人拍板「每级只涨一个职业一个属性 / 就跟以前一样，只不过加了法师和弓手的血量」】
    /// 这里保持**每级一个职业一个属性**的老口径（剑盾 +10 / 法师 +2 / 游侠 +1% × <see cref="TendencyPointsPerLevel"/>），不把加血并进这一行；
    /// 法师/游侠每级额外 +10 血 +1 防走 ExtraVitalityPerLevel 的体质派生，是等级成长里的隐性项，
    /// 不进弹窗文案。文案改回短格式后，36 号字在 100px 格子里也不折行、不溢出，不需要任何字号适配。
    /// </summary>
    /// <summary>升级弹窗文案：传入**本次升级实际获得的倾向点增量**（= TendencyTotalAt(after) − TotalAt(before)，
    /// 2027-01-01 v2 改语义：旧参是级差×3，31 级起按平滑衰减可能 +2/+1，弹窗要显真实收益）。</summary>
    public static string JobTendencyGainText(PlayerJobId job, int tendencyPoints)
    {
        int d = Mathf.Max(1, tendencyPoints);
        switch (job)
        {
            case PlayerJobId.SwordShield:
            case PlayerJobId.Heavy:       return "+" + 10 * d;   // 血
            case PlayerJobId.Ranger:      return "+" + d + "%";  // 攻速
            case PlayerJobId.Mage:
            case PlayerJobId.Priest:      return "+" + 2 * d;    // 魔攻
            case PlayerJobId.Berserker:   return "+" + d;        // 力量点
            default:                      return "+" + 10 * d;
        }
    }

    /// <summary>倾向属性设为绝对值（进战斗回填用：基底 + level-1）。</summary>
    static void SetTendencyPoint(AttrSystem attr, AttrType tendency, int value)
    {
        switch (tendency)
        {
            case AttrType.Strength:     attr.Strength = value; break;
            case AttrType.Intelligence: attr.Intelligence = value; break;
            case AttrType.Agility:      attr.Agility = value; break;
            default:                    attr.Vitality = value; break;
        }
    }

    /// <summary>
    /// 【2026-11-13 加 / 2026-12-31「血和防拆开给」改】脆皮远程职业是否吃等级独立血/防的开关：
    /// 返回 1 = 每级另给 <see cref="HpPerLevel"/> 血 + <see cref="DefensePerLevel"/> 防（写 AttrSystem.LevelBonusHp/Defense，
    /// 不再堆体质）；剑盾/重装倾向即体质、已在 ApplyLevelGrowthToAttr 同样吃这份独立血/防，这里返回 0 防重复；
    /// 狂战/牧师保持原样。想调只改这张表（一行一职业）。
    /// </summary>
    public static int ExtraVitalityPerLevel(PlayerJobId job)
    {
        switch (job)
        {
            case PlayerJobId.Mage:
            case PlayerJobId.Ranger: return 1;
            default: return 0;
        }
    }

    /// <summary>【2027-01-01 v2 属性平滑过渡】等级增益系数：1~50 级恒 1.0；
    /// 31~120 级从 1.0 线性降到 0.5（每级只降约 0.006，相邻级增量差 ≤1 点，玩家看不出断崖）。
    /// 【2027-01-01 v3 主人拍板「从30级开始过渡」】：1~30 级全额（+3 点/+30 血/+3 防），
    /// 31 级起缓坡滑向一半，120 级到 0.5 —— 等级缩短后过渡段同步提前，满级属性不失控。
    /// 主人 2027-01-01 口径「每级属性不要一下减半，有个缓冲，从前面几级慢慢过渡」。
    /// 唯一消费出口 = 下面三个 Total 累计函数（差分即每级实际增量），改衰减速度只动这里。</summary>
    public const float GrowthFadeStartLevel = 30f;
    public const float GrowthFadeEndLevel = 120f;
    public const float GrowthFadeEndMul = 0.5f;

    public static float GrowthMulAt(int level)
    {
        if (level <= GrowthFadeStartLevel) return 1f;
        float t = Mathf.Clamp01((level - GrowthFadeStartLevel) / (GrowthFadeEndLevel - GrowthFadeStartLevel));
        return Mathf.Lerp(1f, GrowthFadeEndMul, t);
    }

    /// <summary>累计到 level 级的倾向点总数（1 级 = 0；31 级起按 GrowthMulAt 衰减累计）。
    /// 每级实际增量 = TotalAt(lv) − TotalAt(lv−1)：前 30 级恒 +3，之后 +3/+2 交替逐步滑向 +1/+2，平滑无断崖。</summary>
    public static int TendencyTotalAt(int level)
    {
        int full = Mathf.Min(Mathf.Max(0, level), (int)GrowthFadeStartLevel) * TendencyPointsPerLevel;
        float sum = 0f;
        for (int lv = (int)GrowthFadeStartLevel + 1; lv <= level; lv++)
            sum += TendencyPointsPerLevel * GrowthMulAt(lv);
        return full + (int)sum;
    }

    /// <summary>累计到 level 级的独立生命（口径同 TendencyTotalAt：前 30 级全额、之后线性衰减到一半）。</summary>
    public static int LevelHpTotalAt(int level)
    {
        int full = Mathf.Min(Mathf.Max(0, level), (int)GrowthFadeStartLevel) * HpPerLevel;
        float sum = 0f;
        for (int lv = (int)GrowthFadeStartLevel + 1; lv <= level; lv++)
            sum += HpPerLevel * GrowthMulAt(lv);
        return full + (int)sum;
    }

    /// <summary>累计到 level 级的独立防御（口径同上）。</summary>
    public static int LevelDefenseTotalAt(int level)
    {
        int full = Mathf.Min(Mathf.Max(0, level), (int)GrowthFadeStartLevel) * DefensePerLevel;
        float sum = 0f;
        for (int lv = (int)GrowthFadeStartLevel + 1; lv <= level; lv++)
            sum += DefensePerLevel * GrowthMulAt(lv);
        return full + (int)sum;
    }

    /// <summary>
    /// 等级成长整体写入 AttrSystem：倾向属性 = 基底 + 累计倾向点，并按职业补额外体质。
    /// 战斗内回填（RestoreHeroLevel）与换装模拟副本（ApplyTendencyToAttr）共用本出口，
    /// 不许在两个调用点各写一份，否则模拟侧血量会跟实战对不上。
    /// level=1 时为 no-op。写完由调用方自行 RecalcAllAttr / RecalcAttr。
    /// 【2027-01-01 v2】血/防/倾向全部改走累计总额（见 TendencyTotalAt 等），31 级起平滑衰减；
    /// 1~50 级与旧公式完全一致，老档数值无损。</summary>
    public static void ApplyLevelGrowthToAttr(AttrSystem attr, int level)
    {
        if (attr == null) return;
        attr.LevelBonusHp = 0;
        attr.LevelBonusDefense = 0;
        if (level <= 1) return;
        var job = PlayerJobDefs.GetSelected();
        int gain = TendencyTotalAt(level);          // 累计倾向点（差分即每级增量，平滑过渡）
        AttrType tendency = JobTendencyAttr(job);
        // 【2026-12-31「血和防拆开给」】体质倾向（剑盾/重装）与法师/游侠额外体质
        // 一律走独立血/防两项，不再堆体质让一份属性同时派生血+防（体质恒基底 5）。
        if (tendency == AttrType.Vitality || ExtraVitalityPerLevel(job) > 0)
        {
            attr.LevelBonusHp = LevelHpTotalAt(level);
            attr.LevelBonusDefense = LevelDefenseTotalAt(level);
        }
        if (tendency != AttrType.Vitality)
            SetTendencyPoint(attr, tendency, BaseOf(tendency) + gain);
    }

    /// <summary>
    /// 把等级成长写到任意 AttrSystem 上（2026-10-26 新增公开出口，11-13 改走统一出口）。
    /// 给 <see cref="PowerCalc.SimPlayerSegment"/> 的换装模拟副本用 —— 之前副本只写 BASE_* 基底，
    /// 高等级玩家的倾向属性（狂战力量/法师智力/游侠敏捷/剑盾体质）与脆皮职业的额外体质模拟侧吃不到，
    /// 暴击/攻速/血量这类随属性放大的词条净差会偏低。level=1 时为 no-op（与 RestoreHeroLevel 同口径）。
    /// 写完由调用方自行 RecalcAllAttr。
    /// </summary>
    public static void ApplyTendencyToAttr(AttrSystem attr, int level)
    {
        ApplyLevelGrowthToAttr(attr, level);
    }

    static int BaseOf(AttrType tendency)
    {
        switch (tendency)
        {
            case AttrType.Strength:     return GameConfig.BASE_STRENGTH;
            case AttrType.Intelligence: return GameConfig.BASE_INTELLIGENCE;
            case AttrType.Agility:      return GameConfig.BASE_AGILITY;
            default:                    return GameConfig.BASE_VITALITY;
        }
    }

    // ============================================================
    // 经验入口（AddStageClearExp=关卡经验，白名单见 StageFeedsExp；AddDirectExp=任务奖励经验，2026-10-29）
    // ============================================================

    /// <summary>
    /// 当前模式是否喂玩家经验（白名单单一出口）：
    /// 主线 Normal / 终章追查 Finale / 支线岛 SideIsland 给，其余（金币/徽记/卷轴副本、无限裂隙、引导局）不给。
    /// 【2026-10-25 主人拍板「玩家升级按完成的一次关卡给一次经验，目前只有主线和支线给」】
    /// </summary>
    static bool StageFeedsExp
    {
        get
        {
            var bm = BattleManager.Instance;
            var mode = bm != null ? bm.Mode : null;
            if (mode == null) return false;
            var id = mode.Id;
            return id == BattleModeId.Normal
                || id == BattleModeId.SideIsland
                || id == BattleModeId.Finale;
        }
    }

    /// <summary>通关经验：每打完**一个小关**（1-1 这种）调一次（BeginRewardSequence 每小关走一遍）。
    /// 【2026-11-23 主人拍板「经验减少」+ 满级 50】普通 57+2×(章-1)，困难 71+3×(章-1)，噩梦 85+4×(章-1)
    /// （每档都高于前一难度同章；旧「1-1 升 1 级」的 110+32×(章-1) 档随满级 80 一起作废）；
    /// 返回本次实际发放经验量，供结算展示；调用方可忽略返回值
    /// 曲线 cum(50)=64,300（2026-11-25 抬高前期门槛）→ 主线 47,170+日常 13,400 只到 48 级，需噩梦满级。</summary>
    public static int AddStageClearExp(int chapter)
    {
        if (!StageFeedsExp) return 0;

        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null)
        {
            Debug.LogError("[LevelSystem] AddStageClearExp 失败：SaveData 为空，本关经验不发（不兜底）");
            return 0;
        }

        int before = Mathf.Max(1, data.playerLevel);
        data.stageLevelUpCapLevel = before + 1;   // 本次通关的等级额度：回城补发每日经验也要受它约束
        // 本局难度：0 普通 / 1 困难 / 2 噩梦（与 ChapterManager 难度隔离同一真源）
        int diff = BattleManager.Instance != null ? BattleManager.Instance.BattleDifficulty : 0;
        int baseExp, perChapter;
        if (diff <= 0)
        {
            baseExp = GameConfig.PLAYER_EXP_STAGE_CLEAR;
            perChapter = GameConfig.PLAYER_EXP_STAGE_CLEAR_PER_CHAPTER;
        }
        else if (diff == 1)
        {
            baseExp = GameConfig.PLAYER_EXP_HARD_STAGE_CLEAR;
            perChapter = GameConfig.PLAYER_EXP_HARD_STAGE_CLEAR_PER_CHAPTER;
        }
        else
        {
            baseExp = GameConfig.PLAYER_EXP_NIGHTMARE_STAGE_CLEAR;
            perChapter = GameConfig.PLAYER_EXP_NIGHTMARE_STAGE_CLEAR_PER_CHAPTER;
        }
        int exp = baseExp + Mathf.Max(0, chapter - 1) * perChapter;

        // 【2026-11-21】右列 R_EXP「经验加成」：通关经验 ×(1 + 加成%)，三职业通用。
        // kind=Custom 不走属性系统，按 id 直读等级；数值真源 = talent_right.csv 的 R_EXP optValues（10/20/30 百分点）。
        // 加成作用于本关经验、返回值含加成 → 结算「获得经验 +N」显示的就是实际发放量（唯一出口，不另算）。
        {
            var expNode = TalentDefs.GetRightNodeById("R_EXP");
            if (expNode != null && data.talents != null
                && data.talents.TryGetValue("R_EXP", out int expTalentLv) && expTalentLv > 0)
                exp = Mathf.RoundToInt(exp * (1f + Mathf.Clamp01(expNode.EffectValue(expTalentLv, 0) / 100f)));
        }

        // 【2026-11-12 主人拍板】真打完一关 = 攒着的日常升级可以展示了：
        // 把 LevelUpPopup 的延后账搬进待弹队列，回城（Town 就绪 / 结算奖励播完）一起弹。
        LevelUpPopup.FlushDeferredIntoQueue();

        data.playerExp += exp;
        bool leveled = false;
        int guard = 0;
        // 【2026-11-12 主人拍板】前期每关最多升 1 级；超出门槛的经验留 playerExp 结转下一关，不吞不折金币；
        // 后期升级门槛仍高于单笔关卡经验（压缩后最高 113，噩梦第 8 章），此封顶自然不触发。
        // 【2027-01-01 钩子】再加两道闸：前期门槛走 GetPlayerExpForLevel（1~5 级 +18%）、等级上限走关卡进度闸门 LevelCap。
        while (data.playerLevel < MaxLevel && data.playerLevel < LevelCap && data.playerLevel < before + 1 && data.playerExp >= GetPlayerExpForLevel(data.playerLevel) && guard++ < 64)
        {
            data.playerExp -= GetPlayerExpForLevel(data.playerLevel);   // 本级门槛扣掉，余量结转下一级
            data.playerLevel++;
            leveled = true;
        }

        // 满级后溢出经验 → 经验书（2027-01-01 撤金币出口，见 OverflowAtMaxLevel）
        OverflowAtMaxLevel(data);
        ClampExpAtLevelCap(data);   // 【2027-01-01 钩子】到上限后经验停在「本级需求-1」，条满 99%
        if (IsD1HookStage(chapter, diff)) ApplyD1Stage5Hook(data);   // D1 第 5 关「差一点」橡皮筋

        if (!leveled) return exp;

        // 立刻落盘：升级是关键进度，不靠下一笔存档兜
        SaveSystem.Instance?.Save();
        Analytics.LevelUp(before, data.playerLevel);   // 留存钩子观测：升级

        // 【2026-11-05 主人拍板】升级联动天赋：右列门槛（=人物等级）刚跨过 → toast + 红点 + 天赋页开通演出
        TalentSystem.NotifyLevelUp(before, Mathf.Max(1, data.playerLevel));

        // 【2027-01-01 修 N2】升级后同步主界面名牌等级（领委托/日常等城镇内升级不再要等重开主界面才刷新）
        GuildHallUI.RefreshAllHudStatic();

        // 反馈：英雄脚下 Level Up 特效（结算时刻英雄还在场）。恭喜升级弹窗不在这里弹——
        // 【2026-10-25 主人拍板「战斗结束回到冒险界面才触发」】只挂起，Town 就绪后由
        // TownSceneBootstrap 调 LevelUpPopup.FlushPending 弹出（见 LevelUpPopup.QueueForTown）。
        // 【2026-11-12】关卡升级直接进待弹队列；日常任务那些走 DeferUntilBattle 攒着，
        // 靠本函数开头 FlushDeferredIntoQueue 一起搬进来 —— 打完一关是唯一放出攒项的时机。
        var hero = Hero.Instance;
        if (hero != null) BattleVFXSystem.Instance?.PlayLevelUp(hero.transform.position);
        LevelUpPopup.QueueForTown(before, Mathf.Max(1, data.playerLevel));
        return exp;
    }

    /// <summary>
    /// 直接加经验（2026-10-29 新增：每日任务奖励经验出口，主人拍板「有些奖励可以给些经验」）。
    /// 与 AddStageClearExp 同一本账（存档 playerExp/playerLevel），但不走关卡白名单、不放英雄 VFX；
    /// 调用时机都在城镇内（DailyTaskSystem.Settle 由任务栏轮询驱动）。
    /// 【2026-11-12 主人拍板】日常任务 / 回城补发的升级**不弹窗**：登录瞬间结算会白给经验，
    /// 一进游戏就弹「恭喜升级」很突兀；改走 LevelUpPopup.DeferUntilBattle 先攒着，
    /// 等玩家真打完一关（AddStageClearExp → FlushDeferredIntoQueue）再跟着结算一起弹。
    /// 经验照发、等级照涨，只把演出推迟。
    /// 可选参数 capLevel = 升级到的绝对等级上限：回城补发每日通关任务传本次通关额度，其它日常任务传 playerLevel + 1（单个最多升 1 级）；0 = 不限制。
    /// 可选参数 showLevelUpNow【2026-11-15 主人拍板「点一次如果升级就立即弹升级然后再接着点下一个」】：
    /// true = 升级演出当场弹（仍按 QueueForTown 拆成一级一窗，连升逐条弹、不合并），只给玩家主动领取的主线任务奖励用；
    /// false（默认）= 日常 / 回城补发原行为一字不变，继续攒在延后账等打完一关才弹。
    /// </summary>
    public static void AddDirectExp(int exp, int capLevel = 0, bool showLevelUpNow = false)
    {
        if (exp <= 0) return;

        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null)
        {
            Debug.LogError("[LevelSystem] AddDirectExp 失败：SaveData 为空，经验不发（不兜底）");
            return;
        }

        int before = Mathf.Max(1, data.playerLevel);
        data.playerExp += exp;
        bool leveled = false;
        int guard = 0;
        while (data.playerLevel < MaxLevel && data.playerLevel < LevelCap && (capLevel <= 0 || data.playerLevel < capLevel) && data.playerExp >= GetPlayerExpForLevel(data.playerLevel) && guard++ < 64)
        {
            data.playerExp -= GetPlayerExpForLevel(data.playerLevel);   // 本级门槛扣掉，余量结转下一级
            data.playerLevel++;
            leveled = true;
        }

        // 满级后溢出经验 → 经验书（2027-01-01 撤金币出口，见 OverflowAtMaxLevel）
        OverflowAtMaxLevel(data);
        ClampExpAtLevelCap(data);   // 【2027-01-01 钩子】到上限后经验停在「本级需求-1」，条满 99%

        if (!leveled)
        {
            if (capLevel > 0) SaveSystem.Instance?.Save();   // 被每关升级额度截留的经验也要落盘，别只留内存
            return;
        }

        // 立刻落盘：升级是关键进度，不靠下一笔存档兜
        SaveSystem.Instance?.Save();
        Analytics.LevelUp(before, data.playerLevel);   // 留存钩子观测：升级

        // 【2026-11-05 主人拍板】升级联动天赋：右列门槛（=人物等级）刚跨过 → toast + 红点 + 天赋页开通演出
        TalentSystem.NotifyLevelUp(before, Mathf.Max(1, data.playerLevel));
        // 【2027-01-01 修 N2】领委托/任务奖励升级后立刻刷主界面名牌等级（原只等下次打开主界面才变）
        GuildHallUI.RefreshAllHudStatic();
        // 【2026-11-12 主人拍板】只记账不弹：日常任务经验是登录/城镇瞬间结算的，
        // 入待弹队列会被进镇那次 FlushPending 弹成「一登录就升级」；
        // 攒到打完一关（AddStageClearExp → FlushDeferredIntoQueue）再弹。
        // 【2026-11-15 主人拍板】主线任务领奖是玩家主动点的，升级要当场看见：走正式待弹队列并立即弹，
        // 仍由 QueueForTown 拆成一级一窗（连升逐条弹，绝不合并成「4→7」一段）；已有窗在显示时由点黑幕续弹。
        if (showLevelUpNow)
        {
            LevelUpPopup.QueueForTown(before, Mathf.Max(1, data.playerLevel));
            LevelUpPopup.FlushPending();
        }
        else
        {
            LevelUpPopup.DeferUntilBattle(before, Mathf.Max(1, data.playerLevel));
        }
        return;
    }

    /// <summary>
    /// 在战斗/结算上下文加经验（2026-10-30 新增）：不立即弹升级窗，挂起到回城由 Town 触发，
    /// 避免结算期误弹。满级溢出同样转金币。供 ChapterManager 发「每日通关任务」经验等结算期调用。
    /// 2026-11-12 起无调用方（每日通关任务经验改走 DailyTaskSystem.Settle → AddDirectExp），保留备用。
    /// </summary>
    public static void AddExpForTown(int exp)
    {
        if (exp <= 0) return;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null)
        {
            Debug.LogError("[LevelSystem] AddExpForTown 失败：SaveData 为空，经验不发（不兜底）");
            return;
        }
        int before = Mathf.Max(1, data.playerLevel);
        data.playerExp += exp;
        bool leveled = false;
        int guard = 0;
        while (data.playerLevel < MaxLevel && data.playerLevel < LevelCap && data.playerExp >= GetPlayerExpForLevel(data.playerLevel) && guard++ < 64)
        {
            data.playerExp -= GetPlayerExpForLevel(data.playerLevel);
            data.playerLevel++;
            leveled = true;
        }
        OverflowAtMaxLevel(data);   // 满级后溢出经验 → 经验书（2027-01-01 撤金币出口）
        ClampExpAtLevelCap(data);   // 【2027-01-01 钩子】到上限后经验停在「本级需求-1」
        SaveSystem.Instance?.Save();
        if (leveled)
        {
            Analytics.LevelUp(before, data.playerLevel);   // 留存钩子观测：升级
            // 【2026-11-12 主人拍板】同样只记账不弹（见 AddDirectExp 注释）
            LevelUpPopup.DeferUntilBattle(before, Mathf.Max(1, data.playerLevel));
            // 【2026-11-05 主人拍板】升级联动天赋：右列门槛（=人物等级）刚跨过 → toast + 红点 + 天赋页开通演出
            TalentSystem.NotifyLevelUp(before, Mathf.Max(1, data.playerLevel));
            // 【2027-01-01 修 N2】同上：升级即刷名牌等级
            GuildHallUI.RefreshAllHudStatic();
        }
        return;
    }

    // ============================================================
    // 进战斗回填（RunDraftDirector.RestoreHeroProgress 调用）
    // ============================================================

    /// <summary>
    /// 把存档里的等级/经验回填到英雄，并把等级成长（倾向属性 = 基底 + (level-1)、脆皮职业额外体质）
    /// 重放到 attr（Hero.InitNewRun 已 ResetToBase 归 1，不重放则吃不到等级成长）。
    /// level=1 时为 no-op。等级是玩家永久属性，全模式同一本账（引导局新档自然 =1）。
    /// </summary>
    public static void RestoreHeroLevel(Hero hero)
    {
        if (hero == null) return;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        int level = data != null ? Mathf.Max(1, data.playerLevel) : 1;
        int exp = data != null ? Mathf.Max(0, data.playerExp) : 0;

        hero.level = level;
        hero.currentExp = exp;
        hero.expToNextLevel = GetPlayerExpForLevel(level);
        if (level <= 1) return;

        // 11-13：倾向属性 + 脆皮职业额外体质统一走 ApplyLevelGrowthToAttr（与换装模拟同口径）
        ApplyLevelGrowthToAttr(hero.attr, level);
        hero.RecalcAttr();
        hero.currentHp = hero.attr.GetAttr(AttrType.MaxHp);
    }
}
