using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 天赋 V4 静态表（右列重制）。
/// 【2026-11-23 主人拍板】左右列解锁门槛统改**人物等级**（LevelSystem，满级 50），左右列互相解耦：
/// 左列三列网格 150 节点 = 50 行，按 [1, MaxLevel] 线性均匀开行（约每 2~3 级一行，见 LeftNodeUnlockLevel）；
/// 右列门槛 = 配表 unlockLeftIndex（【2027-01-01 v3 上限 120 重铺】10/20/25/30/45/55/65/75/90/100/110 级逐格开启，最后一级 110 开、120 满；语义 = 人物等级）。
/// 左列 L1-L150（金币：L1~20 的 1.5 倍价档不动；L21~150 改线性低价档，主人 11-23「金币可以减少」）；右列每职业 10 个可见「天赋石」节点（花石、可升级，**按职业定位删减**）+ 若干界面隐藏节点。
/// 右列数据来源：Assets/Data/Source/Tables/talent_right.csv → Resources/Data/Tables/talent_right.bytes。
/// 缺表/解析失败时回退到下方 HardcodedRightNodes()，保证天赋界面一定开得起来。
/// </summary>
public static class TalentDefs
{
    public enum AttrKind
    {
        Attack,          // 力量：物理攻击（固定值，只加 AttrType.Attack）
        Intelligence,    // 2026-10-10：左列第 4 槽已改走 AttrKind.Attack，本枚举项暂无节点使用，保留以防配表/后续复用
        Hp,
        Defense,
        CritRate,
        AtkSpeed,
        CritDamage,
        GoldDrop,
        BagSlots,
        MatDrop,
        TalentStoneDrop,
        StaminaRegen,
        ShopDiscount,
        EnhanceMatCap,
        KeepGoldOnExtract,
        LeftGoldDiscount,
        SkillCooldown,
        SkillDamage,
        WeaponSwordShield,
        WeaponHeavy,
        WeaponRangedMagic,
        PhysDamage,
        MagicDamage,
        PhysPen,
        MoveSpeed,
        Custom,
        EliteDamage,     // 对精英 / Boss 的伤害加成（百分点，8 = +8%）
        AttackPercent,   // 【2026-10-18 主人拍板】利刃改百分比：最终攻击（含装备）+5/10/15%，结算在装备之后
        AoeRadius        // 【2026-11-20 三职业天赋分表】法师「溅射」：AOE 半径加成百分点（10 = +10%）。写入 AttrType.AoeRadius，由 CareerSkillExecutor.DealArea 乘 skill.aoeRadius
    }

    public enum Side
    {
        Left,
        Right
    }

    /// <summary>右列节点类型：属性（单效果可升级）/ 互斥（同组只点一个）/ 6选1+可升级 / 一次性。</summary>
    public enum RightNodeType
    {
        Attr,
        Mutex,
        JobChoice,
        OneTime
    }

    [Serializable]
    public class Effect
    {
        public AttrKind kind;
        public float value;
        public string display;
    }

    [Serializable]
    public class LeftNode
    {
        public int index;
        public string id;
        public string name;
        public int goldCost;
        /// <summary>
        /// 【已退役 2026-11-05】原 10-21 章节门槛（L21~40 需通 ch2 / L41~60 ch3 / L61~80 ch4）
        /// 被「按人物等级解锁」（<see cref="LeftNodeUnlockLevel"/>）取代。
        /// 死字段报备：BuildLeft 仍写值、全库无读者（CanUnlockLeft / IsLeftUpgradeable 已改读等级）；
        /// 字段保留，防后续要叠加章节门槛时再改语义。
        /// </summary>
        public int unlockChapter;
        public Effect effect;
    }

    /// <summary>右列节点的一个选项（JobChoice 有 6 个；其余节点只有 1 个）。</summary>
    [Serializable]
    public class TalentRightOption
    {
        public string key;
        public string name;
        public AttrKind kind;
        /// <summary>第 L 级（索引 L-1）的绝对值，例如 R_F1 = [5,10,15,20,25] 表示 Lv1..Lv5 分别为 +5%..+25%。</summary>
        public float[] valueByLevel;
    }

    /// <summary>
    /// 右列天赋节点（重制后的唯一模型，取代旧 ChoiceNode）。
    /// 字段：unlockLeftIndex 门槛 / costByLevel[] 各级花费 / maxLevel 上限 / mutexGroup 互斥组。
    /// </summary>
    [Serializable]
    public class TalentRightNode
    {
        public int index;
        public string id;
        public string name;
        public RightNodeType type;
        /// <summary>
        /// 职业归属（2026-11-20 三职业分表）：all = 三职业通用 / sword|mage|ranger = 对应职业专属。
        /// 换职业时清右列（复用洗点退费）后，同一 id 在新职业表里取到的是新职业的名字/效果，存档不串。
        /// </summary>
        public string job = "all";
        /// <summary>解锁需要的**人物等级**门槛（2026-11-05 拍板：语义由「左列已点数」改为此，配表列名 unlockLeftIndex 不变）。</summary>
        public int unlockLeftIndex;
        public int maxLevel;
        /// <summary>costByLevel[L-1] = 从第 L-1 级升到第 L 级的花费（L=1 即解锁费）。</summary>
        public int[] costByLevel;
        /// <summary>任务4：互斥组名；"" 表示无互斥。</summary>
        public string mutexGroup = "";
        /// <summary>选项：非 JobChoice 长度 1；JobChoice 长度 6（对应 6 职业）。</summary>
        public TalentRightOption[] options;

        public bool IsJobChoice => type == RightNodeType.JobChoice;
        public bool IsOneTime => type == RightNodeType.OneTime;

        public TalentRightOption ChosenOption(int chosenJob1Based)
        {
            if (options == null || options.Length == 0) return null;
            int i = chosenJob1Based - 1;
            return (i >= 0 && i < options.Length) ? options[i] : options[0];
        }

        /// <summary>节点在指定等级、指定（已选）选项下的效果绝对值。</summary>
        public float EffectValue(int level, int chosenJob1Based)
        {
            var opt = IsJobChoice ? ChosenOption(chosenJob1Based)
                                  : (options != null && options.Length > 0 ? options[0] : null);
            if (opt == null || opt.valueByLevel == null) return 0f;
            int i = level - 1;
            if (i < 0 || i >= opt.valueByLevel.Length) return 0f;
            return opt.valueByLevel[i];
        }

        /// <summary>当前等级的增益文案，如「物理伤害 +10%」「攻击 +6」。一次性节点返回节点名。</summary>
        public string EffectSummary(int level, int chosenJob1Based)
        {
            if (IsOneTime || level <= 0) return name;
            var opt = IsJobChoice ? ChosenOption(chosenJob1Based)
                                  : (options != null && options.Length > 0 ? options[0] : null);
            if (opt == null) return name;
            float v = EffectValue(level, chosenJob1Based);
            if (v == 0f) return name;
            string unit = (opt.kind == AttrKind.Attack || opt.kind == AttrKind.Hp) ? "" : "%";
            return KindLabel(opt.kind) + " +" + FormatNum(v) + unit;
        }
    }

    /// <summary>天赋石产出常量（任务6）。掉落/每日由另一子代理接，这里只产出数值。</summary>
    public static class TalentStoneRewards
    {
        /// <summary>每关首次通关（按章 1..8）：2/3/4/5/6/7/8/10 石。</summary>
        static readonly int[] FirstClear = { 2, 3, 4, 5, 6, 7, 8, 10 };
        /// <summary>整章通关额外：3/5/7/9/11/14/17/20 石。</summary>
        static readonly int[] ChapterClear = { 3, 5, 7, 9, 11, 14, 17, 20 };
        /// <summary>每日保底：登录 3 + 每日任务 5 = 8 石/天。</summary>
        public const int DailyStones = 8;

        public static int FirstClearStone(int chapter1Based)
        {
            int i = chapter1Based - 1;
            return (i >= 0 && i < FirstClear.Length) ? FirstClear[i] : 0;
        }

        public static int ChapterClearStone(int chapter1Based)
        {
            int i = chapter1Based - 1;
            return (i >= 0 && i < ChapterClear.Length) ? ChapterClear[i] : 0;
        }
    }

    public static readonly LeftNode[] Left;
    /// <summary>
    /// 右列全量表（三职业所有节点，来自 talent_right.csv，缺表回退硬编码）。仅供内部过滤，外部禁止直接遍历。
    /// </summary>
    static readonly TalentRightNode[] AllRightNodes;
    /// <summary>
    /// 当前职业可见的右列节点视图（2026-11-20 三职业分表）。
    /// 全项目遍历右列一律走这里：只含 job=all 的通用节点 + 当前所选职业的专属节点。
    /// 换职业后 SetSelected 改了存档职业，本视图自动切到新职业那套，无需任何调用点感知。
    /// 当前无存档时回退剑盾（与 PlayerJobDefs.GetSelected 一致）。
    /// </summary>
    public static TalentRightNode[] RightNodes => RightNodesFor(PlayerJobDefs.GetSelected());

    static TalentDefs()
    {
        Left = BuildLeft();
        AllRightNodes = BuildRightNodes();
    }

    /// <summary>按职业取右列节点视图（唯一取表口）。job=all 通用节点 + 该职业专属节点，按原表顺序。</summary>
    public static TalentRightNode[] RightNodesFor(PlayerJobId job)
    {
        if (AllRightNodes == null) return EmptyRightNodes;
        if (_jobViewCache.TryGetValue(job, out var cached)) return cached;
        string token = JobToken(job);
        var list = new List<TalentRightNode>(AllRightNodes.Length);
        for (int i = 0; i < AllRightNodes.Length; i++)
        {
            var n = AllRightNodes[i];
            if (n == null) continue;
            if (string.IsNullOrEmpty(n.job) || n.job == "all" || n.job == token) list.Add(n);
        }
        // 【2026-11-20 三职业分表】index 必须按「视图内行号」重排：
        // TalentUI 用 node.index-1 定位当前职业视图的行（_pendingRowIndex / onRightChoiceRequested），
        // 而全量表 index 是三职业混排的物理行号（加职业专属节点后会 > 视图行数）。
        // 这里手工浅拷贝只覆盖 index，其余字段/引用共享，绝不改全量表本体。
        //（不用 MemberwiseClone：它是 object 的 protected 成员，静态类 TalentDefs 无权调用，会 CS1540。）
        var view = new TalentRightNode[list.Count];
        for (int i = 0; i < list.Count; i++)
        {
            var src = list[i];
            view[i] = new TalentRightNode
            {
                index = i + 1,        // 视图内 1-based 行号
                id = src.id,
                name = src.name,
                type = src.type,
                job = src.job,
                unlockLeftIndex = src.unlockLeftIndex,
                maxLevel = src.maxLevel,
                mutexGroup = src.mutexGroup,
                costByLevel = src.costByLevel,   // 引用共享，运行期不变
                options = src.options,           // 引用共享，运行期不变
            };
        }
        _jobViewCache[job] = view;   // 表运行期不变，缓存视图避免 UI 循环里反复分配
        return view;
    }

    static readonly TalentRightNode[] EmptyRightNodes = new TalentRightNode[0];
    static readonly System.Collections.Generic.Dictionary<PlayerJobId, TalentRightNode[]> _jobViewCache =
        new System.Collections.Generic.Dictionary<PlayerJobId, TalentRightNode[]>();

    /// <summary>PlayerJobId → CSV job 列字面量。只映射 3 个开放职业；其余职业不取专属节点（只见 all）。</summary>
    static string JobToken(PlayerJobId job)
    {
        switch (job)
        {
            case PlayerJobId.SwordShield: return "sword";
            case PlayerJobId.Mage: return "mage";
            case PlayerJobId.Ranger: return "ranger";
            default: return "__none__";
        }
    }

    /// <summary>
    /// 【2026-11-19 主人拍板「三列网格，一行是一级」】【2027-01-01 v2 改每 3 级开一行】左列第 N 个节点的解锁人物等级。
    /// 左列排成三列网格：每 3 个节点一行 —— v2 人物上限抬 150 后，改成**每 3 级开一行**
    /// （解锁等级 = 1 + (行号−1)×3 → 1/4/7/…/148），150 节点 = 50 行、150 级正好点满；
    /// 存档/金币/顺序点规则都不变，只改等级门槛公式。
    /// </summary>
    public static int LeftNodeUnlockLevel(int index1Based)
    {
        if (index1Based < 1) return 1;
        int row = (index1Based + LeftPerRow - 1) / LeftPerRow;   // ceil(N / 每行列数)
        // 【2027-01-01 v3】上限缩 120：50 行按 [1, MaxLevel] 线性均匀铺开（约每 2~3 级一行，120 级正好点满），
        // 替代 v2 的固定步长 3（150 级语境；缩 120 后会挤在末级一次开 10 行）。
        int lv = 1 + Mathf.RoundToInt((row - 1) * (LevelSystem.MaxLevel - 1) / 49f);
        return lv <= LevelSystem.MaxLevel ? lv : LevelSystem.MaxLevel;
    }
    /// <summary>左列网格每行的节点数（三列）。</summary>
    public const int LeftPerRow = 3;

    // ===== 左列查询（保持不变） =====
    public static LeftNode GetLeft(int index1Based)
    {
        if (index1Based < 1 || index1Based > Left.Length) return null;
        return Left[index1Based - 1];
    }

    public static int LeftUnlockedCount(IDictionary<string, int> talents)
    {
        if (talents == null) return 0;
        int n = 0;
        for (int i = 0; i < Left.Length; i++)
        {
            if (talents.TryGetValue(Left[i].id, out int lv) && lv > 0) n++;
            else break;
        }
        return n;
    }

    // ===== 右列查询 =====
    public static int RightNodeCount => RightNodes.Length;

    public static TalentRightNode GetRightNode(int index1Based)
    {
        if (index1Based < 1 || index1Based > RightNodes.Length) return null;
        return RightNodes[index1Based - 1];
    }

    public static TalentRightNode GetRightNodeById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        for (int i = 0; i < RightNodes.Length; i++)
            if (RightNodes[i].id == id) return RightNodes[i];
        return null;
    }

    public static int GetRightNodeLevel(IDictionary<string, int> talents, string id)
    {
        if (talents == null || string.IsNullOrEmpty(id)) return 0;
        int lv = 0;
        talents.TryGetValue(id, out lv);
        return lv < 0 ? 0 : lv;
    }

    /// <summary>JobChoice 节点已选职业（1-based 选项下标），未选返回 0。</summary>
    public static int GetRightNodeChosenJob(IDictionary<string, int> talents, string id)
    {
        if (talents == null || string.IsNullOrEmpty(id)) return 0;
        int j = 0;
        talents.TryGetValue(id + "_job", out j);
        return j < 0 ? 0 : j;
    }

    public static int RightUnlockedCount(IDictionary<string, int> talents)
    {
        if (talents == null) return 0;
        int n = 0;
        for (int i = 0; i < RightNodes.Length; i++)
        {
            int lv = 0;
            if (talents.TryGetValue(RightNodes[i].id, out lv) && lv > 0) n++;
        }
        return n;
    }

    // ===== 右列等级上限公式 =====
    /// <summary>右列升级步长（级）：【2027-01-01 v2 主人拍板「天赋改成每 5 级可以升一次」】
    /// 每 5 个人物等级可升 1 级上限；【2027-01-01 v3 上限 120 重铺门槛】右列门槛铺到 110（末格 110 开、120 满），
    /// 全程 10~120 级每 5 级都有右列成长，不再 55 级后右列断更。</summary>
    public const int RightCapStepLevels = 5;
    /// <summary>旧铺满窗口（2026-11-05 口径，v2 起不再参与上限公式；保留常量防外部引用断链）。</summary>
    public const int RightCapWindow = 50;

    /// <summary>
    /// 【2027-01-01 v2 主人拍板「每 5 级可以升一次」】可升上限 = 1 + floor((人物等级 − 门槛) / 5)，夹 [0, maxLevel]；
    /// 未达门槛返回 0。门槛真源 = 配表 unlockLeftIndex（v3 按 120 重铺：10/20/25/30/45/55/65/75/90/100/110）。
    /// <para>例：门槛 10 / 满级 3 → 10级 上限1、15级 上限2、20级 满3；
    /// 门槛 45 / 满级 5（流派）→ 45级 1、50级 2、…、65级 满5；门槛 110 / 满级 3 → 110 级 1、120 级 满3。</para>
    /// <para>2026-09-29 主人玩法口径：右列**不是必须点**，玩家可以「点新节点」也可以「把已开的旧节点升满」，
    /// 由玩家取舍（都花天赋石）。</para>
    /// </summary>
    public static int RightNodeLevelCap(TalentRightNode node, int playerLevel)
    {
        if (node == null) return 0;
        if (playerLevel < node.unlockLeftIndex) return 0;
        int cap = 1 + (playerLevel - node.unlockLeftIndex) / RightCapStepLevels;
        return cap < node.maxLevel ? cap : node.maxLevel;
    }

    /// <summary>
    /// 把节点从 level 升到 level+1 需要的**人物等级**（RightNodeLevelCap 的反解：从门槛向上找第一个
    /// cap &gt; level 的等级；已满级返回 0）。消费点：CanUpgradeRightNode 拦截话术 + 右列行内「升到 N 级可升级」。
    /// </summary>
    public static int LevelNeededForNextLevel(TalentRightNode node, int level)
    {
        if (node == null || level >= node.maxLevel) return 0;
        for (int lv = node.unlockLeftIndex; lv <= LevelSystem.MaxLevel; lv++)
        {
            if (RightNodeLevelCap(node, lv) > level) return lv;
        }
        return LevelSystem.MaxLevel;   // v2：每 5 级必可升一级，正常不可能走到这；兜底返回满级
    }

    // ===== 任务4：互斥组（实现位置，加注释）=====
    /// <summary>
    /// 任务4：同一 mutexGroup 内只要有一个「其它」节点已点（level>0），本节点即被锁（置灰、不可点，用锁图标）。
    /// </summary>
    public static bool IsRightNodeMutexLocked(TalentRightNode node, IDictionary<string, int> talents)
    {
        if (node == null || string.IsNullOrEmpty(node.mutexGroup) || talents == null) return false;
        for (int i = 0; i < RightNodes.Length; i++)
        {
            var o = RightNodes[i];
            if (o == node || string.IsNullOrEmpty(o.mutexGroup)) continue;
            if (!string.Equals(o.mutexGroup, node.mutexGroup)) continue;
            int lv = 0;
            if (talents.TryGetValue(o.id, out lv) && lv > 0) return true;
        }
        return false;
    }

    // ===== 「新开通」判定：右列「新」字与入口红点的唯一口径 =====
    /// <summary>
    /// 该节点是否还顶着「新」：跨过门槛 + 没被互斥锁 + 前置满足 + level = 0，
    /// **并且同一批（同一 unlockLeftIndex 门槛）里没有任何一个已被点过**。
    /// <para>2026-09-29 主人口径：**同一批开通的新天赋是一体的** —— 玩家只要点了其中任意一个，
    /// 这批剩下的全部去掉「新」字，入口红点也一起灭。所以判定必须看整批，不能只看单个节点。</para>
    /// 右列行的红色「新」字与天赋入口红点**共用这一个判定**，不要各写一套。
    /// </summary>
    /// <summary>
    /// 【2026-11-23 主人拍板「三个职业都要改，按职业定位稍稍不同地删减，各 10 格」】
    /// 界面隐藏的右列节点，按**当前职业**判定（每职业恰好 10 格可见）：
    /// · 三职业共同隐藏：流派二选一 R_F1/R_F2（2026-11-19）+ 经济弱线 R_LUCK 幸运 / R_FUND 初始资金 / R_GOLD 敛财 / R_STGOLD 结算金币（2026-11-23 下线）；
    /// · 剑士隐 R_C5 疾行（前排贴脸，不需要风筝走位）→ 手感格 = 迅捷(攻速) + 凝神(冷却)；
    /// · 游侠隐 R_C4 迅捷（专属「疾风」本身就是攻速，再给一格＝同一效果占两格）→ 手感格 = 疾行(移速) + 凝神(冷却)；
    /// · 法师隐 R_C4 迅捷（法系不吃攻速）→ 手感格 = 疾行(移速) + 凝神(冷却)。
    /// 只做界面隐藏：表 / 存档 / 属性结算全部保留，老玩家已点的效果继续生效。
    /// 判定集中在这一处，Lists 构建、红点、升级提示统一调用，别在各处散写 id。
    /// </summary>
    public static bool IsHiddenRightNode(string id) => IsHiddenRightNode(id, PlayerJobDefs.GetSelected());

    /// <summary>按指定职业判定隐藏（唯一实现）。门槛 / 存档与职业无关，只有「显示哪 10 格」按职业分档。</summary>
    public static bool IsHiddenRightNode(string id, PlayerJobId job)
    {
        if (string.IsNullOrEmpty(id)) return false;
        switch (id)
        {
            case "R_F1":
            case "R_F2":              // 流派二选一
            case "R_LUCK":            // 幸运提升
            case "R_FUND":            // 初始资金
            case "R_GOLD":            // 敛财
            case "R_STGOLD":          // 结算金币
                return true;
            case "R_C5": return job == PlayerJobId.SwordShield;                          // 疾行：只给远程 / 法系
            case "R_C4": return job == PlayerJobId.Ranger || job == PlayerJobId.Mage;    // 迅捷：只给剑士
            default: return false;
        }
    }

    public static bool IsNewlyOpen(TalentRightNode node, IDictionary<string, int> talents, int playerLevel)
    {
        if (node == null || talents == null) return false;
        if (IsHiddenRightNode(node.id)) return false;                        // 【2026-11-19】隐藏节点不算新开通
        if (playerLevel < node.unlockLeftIndex) return false;               // 还没到门槛（人物等级）
        if (GetRightNodeLevel(talents, node.id) > 0) return false;           // 自己已经点了
        if (IsRightNodeMutexLocked(node, talents)) return false;             // 互斥组已选其它
        // 【2026-11-19 主人拍板】R_F1/R_F2 界面隐藏 → R_DUAL 原「主流派满5级」前置改挂等级门槛
        // （与 R_DUAL 自身 unlockLeftIndex=9（2026-11-19 起） 一致，见上方判断），不再依赖流派节点。

        // 同批（同门槛）里只要有一个已经被点 → 整批都不再算「新」
        for (int i = 0; i < RightNodes.Length; i++)
        {
            var o = RightNodes[i];
            if (o == null || o.unlockLeftIndex != node.unlockLeftIndex) continue;
            // 【2026-11-23】隐藏节点不参与「同批已点」抑制：R_C4 迅捷 / R_C5 疾行同为 25 级，
            // 剑士看不见疾行，老档点过疾行不该把迅捷的「新」字/红点一起压掉。
            if (IsHiddenRightNode(o.id)) continue;
            if (GetRightNodeLevel(talents, o.id) > 0) return false;
        }
        return true;
    }

    /// <summary>是否还有任意一个「新开通未点」的右列节点（天赋入口红点的开关）。</summary>
    public static bool AnyNewlyOpen(IDictionary<string, int> talents)
    {
        if (talents == null) return false;
        int playerLv = LevelSystem.CurrentLevel;   // 【2026-11-05 拍板】门槛 = 人物等级
        for (int i = 0; i < RightNodes.Length; i++)
            if (IsNewlyOpen(RightNodes[i], talents, playerLv)) return true;
        return false;
    }

    /// <summary>
    /// 天赋入口红点的唯一判定口径：
    /// 还有「新开通未点」的右列节点，**且其门槛等级高于 <paramref name="seenLevel"/>**（上次打开天赋页时记下的人物等级）。
    /// 【2026-11-11 主人拍板「打开界面后红点就可以消失了」】打开天赋页 = 本批已看过，红点灭；
    /// 人物等级再跨过新门槛才重新亮。右列行的红色「新」字仍走 <see cref="IsNewlyOpen"/>，不受此影响。
    /// </summary>
    public static bool EntryDotShouldLight(IDictionary<string, int> talents, int seenLevel)
    {
        if (talents == null) return false;
        int playerLv = LevelSystem.CurrentLevel;
        for (int i = 0; i < RightNodes.Length; i++)
        {
            var n = RightNodes[i];
            if (n == null || n.unlockLeftIndex <= seenLevel) continue;
            if (IsNewlyOpen(n, talents, playerLv)) return true;
        }
        return false;
    }

    // ===== 任务7：背包 / 技能槽 / 双修 查询 =====
    /// <summary>是否已解锁背包第 4 行（R_BAG 点了即 true）。实际网格改造由另一子代理做。</summary>
    public static bool IsBagRow4Unlocked(IDictionary<string, int> talents) =>
        talents != null && GetRightNodeLevel(talents, "R_BAG") > 0;

    /// <summary>主动技能槽上限：基础 3，R_SLOT 点了变 4。佣兵位固定 2，不在此处。</summary>
    public static int ActiveSkillSlotCap(IDictionary<string, int> talents)
    {
        int cap = 3;
        if (talents != null && GetRightNodeLevel(talents, "R_SLOT") > 0) cap = 4;
        return cap;
    }

    /// <summary>是否解锁技能精通（R_DUAL 点了即 true；2026-11-19 起解锁只挂人物等级门槛，见 TalentSystem）。</summary>
    public static bool IsDualPathUnlocked(IDictionary<string, int> talents) =>
        talents != null && GetRightNodeLevel(talents, "R_DUAL") > 0;

    /// <summary>
    /// 额外解锁的背包行数 = R_BAG 的等级（2026-09-29：改 3 级，**每级 +1 行**）。
    /// 只作用于角色界面的背包（装备不带出副本，里面放的是道具 / 碎片）。
    /// 上限由 <c>GameConfig.BACKPACK_HEIGHT_MAX</c> 钳住。
    /// </summary>
    public static int CountBagRowUnlocks(IDictionary<string, int> talents)
    {
        if (talents == null) return 0;
        int lv = GetRightNodeLevel(talents, "R_BAG");
        return lv > 0 ? lv : 0;
    }

    /// <summary>洗点时退石计算用：节点从 0 升到 level 累计花费的石。</summary>
    public static int RightNodeTotalSpent(TalentRightNode node, int level)
    {
        if (node == null || level <= 0 || node.costByLevel == null) return 0;
        int sum = 0;
        int n = level < node.costByLevel.Length ? level : node.costByLevel.Length;
        for (int i = 0; i < n; i++) sum += node.costByLevel[i];
        return sum;
    }

    // ===== 构建：优先读表，缺表回退硬编码 =====
    static TalentRightNode[] BuildRightNodes()
    {
        try
        {
            string raw = GameTableStore.LoadText(ContentPaths.Data.TalentRight);
            if (!string.IsNullOrEmpty(raw))
            {
                var parsed = ParseRightNodesFromCsv(raw);
                if (parsed != null && parsed.Length > 0) return parsed;
            }
#if UNITY_EDITOR
            Debug.LogWarning("[TalentDefs] 缺 talent_right 表，回退硬编码右列。");
#endif
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[TalentDefs] 右列表解析失败，回退硬编码：" + e.Message);
        }
        return HardcodedRightNodes();
    }

    static TalentRightNode[] ParseRightNodesFromCsv(string raw)
    {
        var rows = GameTableCsv.ParseRows(raw);
        if (rows.Count < 2) return null;
        var list = new List<TalentRightNode>();
        for (int i = 1; i < rows.Count; i++)
        {
            var c = rows[i];
            if (c == null || c.Length < 11) continue;   // 前 11 列必需；job 为第 12 列，缺列按 all 兼容老表
            string id = c[0].Trim();
            if (string.IsNullOrEmpty(id)) continue;

            var node = new TalentRightNode
            {
                index = list.Count + 1,
                id = id,
                name = c[1].Trim(),
                type = ParseType(c[2]),
                unlockLeftIndex = GameTableCsv.TryInt(c, 3, 0),
                maxLevel = GameTableCsv.TryInt(c, 4, 1),
                mutexGroup = GameTableCsv.IsWildcard(c[5]) ? "" : c[5].Trim(),
                costByLevel = SplitInts(c[6]),
                // 第 12 列 job：all/sword/mage/ranger；通配或缺列按 all（老表兼容）
                job = c.Length > 11 && !GameTableCsv.IsWildcard(c[11]) ? c[11].Trim().ToLowerInvariant() : "all",
            };
            if (node.maxLevel < 1) node.maxLevel = 1;
            node.costByLevel = PadCost(node.costByLevel, node.maxLevel);

            string[] keys = SplitSlash(c[7]);
            string[] names = SplitSlash(c[8]);
            string[] kinds = SplitSlash(c[9]);
            float[] vals = SplitFloats(c[10]);

            if (node.type == RightNodeType.JobChoice)
            {
                int n = keys.Length >= names.Length ? keys.Length : names.Length;
                if (n < 1) n = 1;
                node.options = new TalentRightOption[n];
                for (int o = 0; o < n; o++)
                {
                    node.options[o] = new TalentRightOption
                    {
                        // JOB 统一落到「当前职业主伤害」（见 AttrSystem.PrimaryPowerAttr）
                        key = GetOr(keys, o, "job" + o),
                        name = GetOr(names, o, "职业" + (o + 1)),
                        kind = AttrKind.WeaponSwordShield,
                        valueByLevel = (float[])vals.Clone()
                    };
                }
            }
            else
            {
                node.options = new TalentRightOption[1];
                node.options[0] = new TalentRightOption
                {
                    key = GetOr(keys, 0, "main"),
                    name = GetOr(names, 0, node.name),
                    kind = ParseKind(GetOr(kinds, 0, "Custom")),
                    valueByLevel = (float[])vals.Clone()
                };
            }
            list.Add(node);
        }
        return list.Count > 0 ? list.ToArray() : null;
    }

    static int[] PadCost(int[] src, int maxLevel)
    {
        var fill = new int[maxLevel];
        for (int k = 0; k < maxLevel; k++)
            fill[k] = (src != null && k < src.Length) ? src[k] : 0;
        return fill;
    }

    // ===== 硬编码回退（与 talent_right.csv 逐字对应）=====
    static TalentRightNode[] HardcodedRightNodes()
    {
        var list = new List<TalentRightNode>();
        list.Add(HNode(1, "R_F1", "流派·物理专精", RightNodeType.Mutex, 45, 5, "path",
            new[] { 5, 12, 22, 38, 60 }, AttrKind.PhysDamage, new[] { 5f, 10f, 15f, 20f, 25f }, "phys", "物理专精"));
        list.Add(HNode(2, "R_F2", "流派·魔法专精", RightNodeType.Mutex, 45, 5, "path",
            new[] { 5, 12, 22, 38, 60 }, AttrKind.MagicDamage, new[] { 5f, 10f, 15f, 20f, 25f }, "magic", "魔法专精"));
        list.Add(HNode(3, "R_C1", "利刃", RightNodeType.Attr, 10, 3, "",
            new[] { 6, 14, 26 }, AttrKind.AttackPercent, new[] { 5f, 10f, 15f }, "AttackPercent", "利刃"));
        list.Add(HNode(4, "R_C2", "体魄", RightNodeType.Attr, 20, 3, "",
            new[] { 6, 14, 26 }, AttrKind.Hp, new[] { 40f, 80f, 140f }, "hp", "体魄"));
        list.Add(HNode(5, "R_C3", "精准", RightNodeType.Attr, 45, 3, "",
            new[] { 14, 30, 52 }, AttrKind.CritRate, new[] { 1f, 2f, 3f }, "crit", "精准"));
        list.Add(HNode(6, "R_C4", "迅捷", RightNodeType.Attr, 55, 3, "",
            new[] { 14, 30, 52 }, AttrKind.AtkSpeed, new[] { 3f, 6f, 10f }, "spd", "迅捷"));
        list.Add(HNode(7, "R_C5", "疾行", RightNodeType.Attr, 55, 3, "",
            new[] { 25, 50, 85 }, AttrKind.MoveSpeed, new[] { 3f, 6f, 10f }, "move", "疾行"));
        list.Add(HNode(8, "R_C6", "凝神", RightNodeType.Attr, 65, 3, "",
            new[] { 25, 50, 85 }, AttrKind.SkillCooldown, new[] { 4f, 8f, 13f }, "cd", "凝神"));
        // R_JOB（职业专精 6选1）已按主人 2026-10-20 拍板移除：CSV 与硬编码兜底同步删行，
        // 右列不再出现职业专精；JobChoice 相关代码为数据驱动，无此节点即不会触发，保留不动。
        // R_BAG 2026-09-29 主人拍板：改 **3 级、每级 +1 行背包**（只针对角色界面的背包 ——
        // 装备不带出副本，里头放的是道具 / 碎片这类）。kind=Custom 无数值效果，靠等级查行数。
        list.Add(HNode(10, "R_BAG", "背包扩容", RightNodeType.Attr, 75, 3, "",
            new[] { 60, 140, 260 }, AttrKind.Custom, new[] { 0f, 0f, 0f }, "bag", "背包扩容"));
        // 2026-09-29 主人拍板：R_SLOT / R_DUAL 原「技能槽 IV」「双修解锁」**没有消费点**（点了没效果），
        // 换成两条**现有属性系统已经消费**的后期战力节点：暴击伤害 / 技能伤害。
        list.Add(HNode(11, "R_SLOT", "致命一击", RightNodeType.Attr, 90, 3, "",
            new[] { 25, 55, 95 }, AttrKind.CritDamage, new[] { 15f, 30f, 50f }, "critdmg", "致命一击"));
        list.Add(HNode(12, "R_DUAL", "技能精通", RightNodeType.Attr, 100, 3, "",
            new[] { 40, 90, 160 }, AttrKind.SkillDamage, new[] { 10f, 20f, 35f }, "skill", "技能精通"));
        // R_HUNT：后期战力节点 —— 对精英 / Boss 的伤害加成（窄覆盖 → 单位数值给得比通用增伤高）
        list.Add(HNode(13, "R_HUNT", "精英猎手", RightNodeType.Attr, 110, 3, "",
            new[] { 30, 65, 110 }, AttrKind.EliteDamage, new[] { 15f, 30f, 50f }, "hunt", "精英猎手"));
        // 2026-09-29 新增：R_LUCK 幸运提升 —— 提高进关抽奖「再来一次」的概率。
        // kind=Custom 不走属性系统（属性系统没有「概率」这一项），数值由
        // SlotMachineSystem.RerollChance 按等级直读本值。【2026-11-09 主人拍板】阶梯：第 1 级 +1%、第 2 级再 +2%、第 3 级再 +3%（累计 1%/3%/6%），加满 = 基础 1% + 6% = 7%。
        // optValues 是概率加成唯一真源；改表后跑 Tools/sync_table_bytes.py talent_right 同步 bytes。
        list.Add(HNode(14, "R_LUCK", "幸运提升", RightNodeType.Attr, 25, 3, "",
            new[] { 20, 45, 80 }, AttrKind.Custom, new[] { 1f, 3f, 6f }, "luck", "幸运提升"));
        // 2026-09-29 新增：R_FUND 初始资金 —— 每局开局的启动金 +80/级。
        // 同 R_LUCK，kind=Custom 不走属性系统，由 SlotMachineSystem.RunStarterGold 按等级读
        // （【2026-10-10】发进局内钱包 currentGold，不再发抽奖币）。
        list.Add(HNode(15, "R_FUND", "初始资金", RightNodeType.Attr, 25, 3, "",
            new[] { 20, 45, 80 }, AttrKind.Custom, new[] { 80f, 160f, 240f }, "fund", "初始资金"));
        // 【2026-11-14 主人拍板】R_GOLD「敛财」—— 击杀掉币 +10%/级，满 5 级 +50%。
        // 与「初始资金」同档（左列 40 级解锁），两者一起构成抽奖币的经济线：
        // 初始资金 = 每局开局的启动币，敛财 = 打怪过程中的进账。
        // kind=Custom 不走属性系统，由 SlotMachineSystem.KillGoldBonus 按等级读；
        // 消费点唯一 = BattleManager.OnMonsterDead 的 killGold（普通/精英/Boss 三档一起放大）。
        list.Add(HNode(16, "R_GOLD", "敛财", RightNodeType.Attr, 30, 5, "",
            new[] { 10, 25, 45, 75, 120 }, AttrKind.Custom, new[] { 10f, 20f, 30f, 40f, 50f }, "gold", "敛财"));
        // 【2026-11-21】R_EXP「经验加成」/ R_STGOLD「结算金币」：三职业通用，门槛 10/15 级。
        // kind=Custom 不走属性系统，按 id 直读等级：经验在 LevelSystem.AddStageClearExp 乘算，
        // 结算金币在 BattleManager 结算 stageGold 处乘算（与 R_GOLD 局内掉币错开维度）。
        list.Add(HNode(17, "R_EXP", "经验加成", RightNodeType.Attr, 30, 3, "",
            new[] { 14, 30, 52 }, AttrKind.Custom, new[] { 10f, 20f, 30f }, "exp", "经验加成"));
        list.Add(HNode(18, "R_STGOLD", "结算金币", RightNodeType.Attr, 30, 3, "",
            new[] { 14, 30, 52 }, AttrKind.Custom, new[] { 10f, 20f, 30f }, "stgold", "结算金币"));
        return list.ToArray();
    }

    static TalentRightNode HNode(int index, string id, string name, RightNodeType type,
        int unlock, int max, string mutex, int[] cost, AttrKind kind, float[] vals,
        string optKey, string optName)
    {
        return new TalentRightNode
        {
            index = index,
            id = id,
            name = name,
            type = type,
            job = "all",   // 硬编码回退表：与当前 talent_right.csv 的通用节点保持一致
            unlockLeftIndex = unlock,
            maxLevel = max,
            mutexGroup = mutex,
            costByLevel = cost,
            options = new[]
            {
                new TalentRightOption { key = optKey, name = optName, kind = kind, valueByLevel = vals }
            }
        };
    }

    // ===== 左列（保持不变）=====
    /// <summary>
    /// 2026-09-29 主人重排：左列改 **4 类 × 10 组 = 40 个节点**。
    /// 去掉「精准(暴击) / 敏捷(攻速)」（这两个右列已有 R_C3 精准 / R_C4 迅捷，左列重复），
    /// 2026-10-10 主人拍板：四个槽 = 生命 / 攻击 / 双防 / 攻击。
    /// <para>🔴 设计意图（主人原话）：**左列是跨局账号成长，玩家点满之后可以随时换职业** ——
    /// 两个攻击槽都同时增加 Attack 和 MagicAttack，不区分物理法系，
    /// 换职业立刻就能用，不会出现废节点。</para>
    /// 对照：等级 +3 和装备 ATK 是**局内**成长（hero.level 不进存档、装备单局有效），
    /// 那两条仍按当前职业分流，只有天赋这条跨局的给全。
    /// </summary>
    static LeftNode[] BuildLeft()
    {
        // 2026-09-29 主人定序；2026-10-10 改序：**体质 → 攻击 → 防御 → 攻击**
        // （第 4 槽原「智力 = 魔攻」，主人拍板「所有职业统一加攻击」，改成第二个攻击槽）
        // 【2026-10-21 拍板《天赋左列2小时加满》§2】左列 40 → 80：L1~40 的 id/顺序/效果逐项不变，
        // 只在数组尾部追加第二个十年（L41~80）；解锁门槛 2026-11-05 起改按人物等级（见 LeftNodeUnlockLevel）。
        string[] names = { "体质", "力量", "防御", "攻击" };
        string[] romans =
        {
            "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X",
            "XI", "XII", "XIII", "XIV", "XV", "XVI", "XVII", "XVIII", "XIX", "XX",
            "XXI", "XXII", "XXIII",  // 【2026-11-19 三列网格补 10 节点】group 20~22
            "XXIV", "XXV", "XXVI", "XXVII", "XXVIII", "XXIX", "XXX", "XXXI", "XXXII", "XXXIII",
            "XXXIV", "XXXV", "XXXVI", "XXXVII", "XXXVIII"   // 【2026-11-23 满级50/50行】group 23~37
        };
        // 【2026-10-18 主人拍板】左列攻击槽**前固定后百分比交叉**：
        // 旧每节点 +3~16 固定、点满 +85 —— 新武器数值（普通 3.6~4.8）下等于白送 20 把武器。
        // 纯百分比前期又没感（基础攻击 6 × 5% ≈ 0.3）。定案：前 5 节点固定 +3（前期立竿见影），
        // 后 5 节点最终攻击 +4~8%（后期跟装备一起放大）。
        // 【2026-10-21 §2.3】第二个十年（XI~XX，组 10~19）攻击每档 +4%（标准档）。
        const float AtkFlat = 3f;                       // 前 5 组（I~V）：固定攻击 +3
        float[] atkPct =
        {
            4f, 5f, 6f, 7f, 8f,                         // VI~X（组 5~9，老档不变）
            4f, 4f, 4f, 4f, 4f, 4f, 4f, 4f, 4f, 4f,      // XI~XX（组 10~19，每档 +4%）
            4f, 4f, 4f,                                  // 组 20~22（2026-11-19 补节点，延续 +4%）
            4f, 4f, 4f, 4f, 4f, 4f, 4f, 4f, 4f, 4f, 4f, 4f, 4f, 4f, 4f   // 组 23~37（2026-11-23 50 行，延续 +4%）
        };
        float[] hp =                                    // 体质：生命（前 10 个老档不变，后 10 个 §2.3 标准档）
        {
            15, 20, 25, 32, 40, 50, 60, 72, 85, 100,
            105, 115, 125, 140, 155, 175, 195, 220, 245, 275,
            305, 340, 380,                               // 组 20~22（2026-11-19 补节点，延续递增）
            420, 460, 500, 540, 580, 620, 660, 700, 740, 780, 820, 860, 900, 940, 980   // 组 23~37（每组 +40）
        };
        float[] def =                                   // 防御：物防+魔防各加（前 10 老档，后 10 §2.3）
        {
            2, 3, 4, 5, 6, 7, 8, 9, 10, 11,
            12, 13, 14, 15, 16, 17, 18, 19, 20, 21,
            22, 23, 24,                                  // 组 20~22（2026-11-19 补节点，延续 +1）
            25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39   // 组 23~37（每组 +1）
        };
        // 【2026-10-31 主人拍板·轮流版】里程碑加码：每跨 10 个天赋的十年区间里，按 生命→攻击→双防
        // 轮流挑「该区间内最后一个该类型节点」翻倍（整十节点按四槽循环恰好全落攻击槽，主人拍板改三类轮流），
        // 其余节点数值不动。milestoneNode[k] = 第 k 个十年里被翻倍的节点序号（1-based）。
        int[] milestoneNode = new int[16];   // 2026-11-23 扩到 15 个十年（150 节点）
        for (int k = 1; k <= 15; k++)
        {
            int s = k % 3 == 1 ? 0 : k % 3 == 2 ? 3 : 2;   // 槽位：0体质 3攻击 2防御 → 生命/攻击/双防轮流
            milestoneNode[k] = 10 * k - ((10 * k - 1 - s) % 4);
        }
        var list = new LeftNode[150];  // 【2026-11-23 主人拍板】三列网格 50 行 × 3 = 150（原 90），一行一级、满级 50 全开
        for (int i = 0; i < 150; i++)
        {
            int group = i / 4;
            int slot = i % 4;
            string nm = names[slot] + " " + romans[group];
            Effect fx;
            switch (slot)
            {
                case 0: fx = Fx(AttrKind.Hp, hp[group], $"生命 +{hp[group]:0}"); break;
                // 2026-10-10：攻击天赋与防御同口径 —— Attack + MagicAttack **两侧都加**，
                // 见 AttrSystem.ApplyTalentEffect（左右列走同一条路径，不再按列切分口径）。
                // 右列的物攻 / 魔攻区分度在 PhysDamage / MagicDamage 专精节点上，与 AttrKind.Attack 无关。
                // 文案写「攻击」才对得上实际效果 —— 写「物攻」会让法系玩家以为这条白点了。
                // 【2026-10-18】前 5 节点固定、后 5 节点百分比：攻击百分比在装备结算后乘（含装备总值）。
                case 1:
                    fx = group < 5
                        ? Fx(AttrKind.Attack, AtkFlat, $"攻击 +{AtkFlat:0}")
                        : Fx(AttrKind.AttackPercent, atkPct[group - 5], $"攻击 +{atkPct[group - 5]:0}%");
                    break;
                // 防御天赋是**物防 + 魔防两侧都加**，文案写「双防」才对得上实际效果
                case 2: fx = Fx(AttrKind.Defense, def[group], $"双防 +{def[group]:0}"); break;
                default:
                    fx = group < 5
                        ? Fx(AttrKind.Attack, AtkFlat, $"攻击 +{AtkFlat:0}")
                        : Fx(AttrKind.AttackPercent, atkPct[group - 5], $"攻击 +{atkPct[group - 5]:0}%");
                    break;
            }
            // 【2026-10-31 主人拍板·轮流版】里程碑节点属性翻倍：落在 milestoneNode 表指的节点上
            // （生命→攻击→双防 轮流，见上方表构建注释），让玩家每跨 10 个天赋拿到一次明显的实力跳变。
            // display 在这里同步重写，保证节点描述与实际加的值一致（老档已点节点按新值生效）。
            if (milestoneNode[i / 10 + 1] == i + 1)
            {
                float boosted = fx.value * 2f;
                string unit = (slot == 1 || slot == 3) && group >= 5 ? "%" : "";
                string label = slot == 0 ? "生命" : slot == 2 ? "双防" : "攻击";
                fx = Fx(fx.kind, boosted, $"{label} +{boosted:0}{unit}");
            }
            // 【2026-11-05 主人拍板·1.5 倍档】L1~20 原曲线一字不动（L1=150、L20=863；老档已买节点不回价）；
            // 【2026-11-23 主人拍板「金币可以减少」】L21~150 从指数档改线性低价档：900 + 2×(i-20)
            // （L21=900 与原曲线平滑衔接、L150=1,158；150 节点总价 143,895 ≈ 原 90 节点 145,104，
            //  同一笔金币能点满 50 行，不因扩列变成点不满的陈列品）。
            int cost = i < 20
                ? 150 + (i * 75 + 1) / 2
                : 900 + 2 * (i - 20);
            list[i] = new LeftNode
            {
                index = i + 1,
                id = "L" + (i + 1),
                name = nm,
                goldCost = cost,
                // 【已退役 2026-11-05】章节门槛改按人物等级（LeftNodeUnlockLevel），本字段只写不读（死字段报备见字段注释）。
                unlockChapter = i < 20 ? 0 : 1 + i / 20,
                effect = fx
            };
        }

#if UNITY_EDITOR
        // 【§8 红线断言】150 个 id 逐项连续无漂移；价格锁当前曲线：
        // L1~20 = 150+(75i+1)/2（老档不回价）、L21~150 = 900+2×(i-20)，后续改档时两处同步改。
        for (int i = 0; i < 150; i++)
            if (list[i].id != "L" + (i + 1))
                Debug.LogError($"[TalentDefs] 老档左列 id 漂移 L{i + 1}");
        for (int i = 0; i < 20; i++)
            if (list[i].goldCost != 150 + (i * 75 + 1) / 2)
                Debug.LogError($"[TalentDefs] 左列价格漂移 L{i + 1}: {list[i].goldCost} ≠ {150 + (i * 75 + 1) / 2}");
        if (list[149].goldCost != 900 + 2 * 129)
            Debug.LogError($"[TalentDefs] 左列价格漂移 L150: {list[149].goldCost} ≠ 1158");
#endif
        return list;
    }

    // ===== 解析辅助 =====
    static RightNodeType ParseType(string s)
    {
        if (string.IsNullOrEmpty(s)) return RightNodeType.Attr;
        switch (s.Trim().ToLowerInvariant())
        {
            case "mutex": return RightNodeType.Mutex;
            case "jobchoice":
            case "job": return RightNodeType.JobChoice;
            case "onetime":
            case "once": return RightNodeType.OneTime;
            default: return RightNodeType.Attr;
        }
    }

    static AttrKind ParseKind(string s)
    {
        if (string.IsNullOrEmpty(s)) return AttrKind.Custom;
        if (s.Trim().Equals("JOB", StringComparison.OrdinalIgnoreCase)) return AttrKind.WeaponSwordShield;
        if (Enum.TryParse<AttrKind>(s.Trim(), true, out AttrKind k)) return k;
        return AttrKind.Custom;
    }

    static string[] SplitSlash(string s)
    {
        if (string.IsNullOrEmpty(s)) return new string[0];
        var parts = s.Split('/');
        for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim();
        return parts;
    }

    static int[] SplitInts(string s)
    {
        var parts = SplitSlash(s);
        var outp = new List<int>();
        for (int i = 0; i < parts.Length; i++)
        {
            int v;
            if (int.TryParse(parts[i], out v)) outp.Add(v);
        }
        return outp.ToArray();
    }

    static float[] SplitFloats(string s)
    {
        var parts = SplitSlash(s);
        var outp = new List<float>();
        for (int i = 0; i < parts.Length; i++)
        {
            float v;
            if (float.TryParse(parts[i], out v)) outp.Add(v);
        }
        return outp.ToArray();
    }

    static string GetOr(string[] arr, int i, string def)
    {
        if (arr != null && i >= 0 && i < arr.Length && !string.IsNullOrEmpty(arr[i])) return arr[i];
        return def;
    }

    static string KindLabel(AttrKind k)
    {
        switch (k)
        {
            case AttrKind.PhysDamage: return "物理伤害";
            case AttrKind.MagicDamage: return "魔法伤害";
            case AttrKind.WeaponSwordShield: return "职业伤害";
            // 2026-10-10：Attack 与 Defense 同口径 —— 物攻 / 魔攻**两侧都加**（见 AttrSystem.ApplyTalentEffect），
            // 所以标签用中性的「攻击」而不是「物攻」；写「物攻」会让法系玩家以为这条白点了。
            // （同理 Defense 写「防御」不写「物防」，因为它同时加 Defense 和 MagicDefense。）
            // 调用链：EffectSummary → TalentSystem.AnnounceRightGain（Toast）+ TalentUI 选项弹层描述。
            case AttrKind.Attack: return "攻击";
            case AttrKind.AttackPercent: return "攻击";
            case AttrKind.Intelligence: return "智力";
            case AttrKind.Hp: return "生命";
            case AttrKind.Defense: return "防御";
            case AttrKind.CritRate: return "暴击率";
            // 2026-09-29：R_SLOT 改「致命一击」/ R_DUAL 改「技能精通」后补的两个文案标签，
            // 缺了它们 EffectSummary 会返回空串，升级提示变成「 +15%」。
            case AttrKind.CritDamage: return "暴击伤害";
            case AttrKind.SkillDamage: return "技能伤害";
            case AttrKind.AtkSpeed: return "攻速";
            case AttrKind.MoveSpeed: return "移速";
            case AttrKind.SkillCooldown: return "技能冷却";
            case AttrKind.EliteDamage: return "精英伤害";
            case AttrKind.AoeRadius: return "溅射范围";
            default: return "";
        }
    }

    static string FormatNum(float v)
    {
        return v == (int)v ? ((int)v).ToString() : v.ToString("0.##");
    }

    static Effect Fx(AttrKind kind, float value, string display)
    {
        return new Effect { kind = kind, value = value, display = display };
    }
}
