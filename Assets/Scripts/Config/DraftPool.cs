using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>一张抽卡候选（技能 / 佣兵 / 装备 / 强化）。</summary>
public struct DraftCard
{
    public DraftCardKind Kind;
    /// <summary>技能 id、佣兵 AssetId、强化 id；装备卡用 <see cref="Equip"/>。</summary>
    public string Id;
    public string HireId;
    public string Title;
    public string Desc;
    public SkillRarity Rarity;
    public SynergyTag Tag;
    /// <summary>操作后的星级（新技能/新佣兵为初始星）。</summary>
    public int Star;
    /// <summary>操作后的佣兵等级。</summary>
    public int MercLevel;
    public bool IsAffinity;
    /// <summary>预估战力增量（UI 展示「+NNN」）。</summary>
    public int PowerDelta;
    /// <summary>装备卡专用：本局装备实例（撤离不带出）。</summary>
    public EquipInstance Equip;
    /// <summary>金币卡的数量（2026-10-05 安慰奖用；强化石那档已删）。</summary>
    public int Amount;

    public bool IsValid
    {
        get
        {
            if (Kind == DraftCardKind.Equip) return Equip != null;
            // 金币：Id 只是类型标记，真正的判据是数量 > 0（2026-10-05）
            if (Kind == DraftCardKind.Gold) return Amount > 0;
            return !string.IsNullOrEmpty(Id);
        }
    }
}

/// <summary>
/// 局内抽卡池（纯本地随机，不联网）。
/// 分两层：先出「方向标签」（技能 / 佣兵 / 装备），玩家点定方向后出该方向三选一。
/// 全方向都抽不出来时才回落到通用强化卡，保证永不满盘空手。
/// </summary>
public static partial class DraftPool
{
    public const int CardCount = 3;

    /// <summary>
    /// 【2026-11-26 主人拍板】满员时「已上阵」的佣兵比队列里还没上阵的略容易被抽中：
    /// 升级卡权重 3 / 换人卡权重 2 = <b>1.5 倍</b>（Weight 是 int，只能按整数比调）。
    /// 例：队列 6 人（队内 2 / 队外 4）→ 升级占 6/14 ≈ 43%；1:1 时是 33%。
    /// ⚠ 两个常量都必须 ≥ 1，写 0 = 该类卡永远抽不到。
    /// </summary>
    const int MercInSquadWeight = 3;    // 已在队里（抽到 = 等级 +1）
    const int MercOutSquadWeight = 2;   // 队列里还没入队（抽到 = 弹「换下谁」）

    // ============================================================
    // 第一层：方向标签
    // ============================================================

    public static List<DraftCategory> BuildCategories()
    {
        var list = new List<DraftCategory>(3);
        // 【2026-12-13 主人拍板「抽奖只抽装备，不要技能和佣兵了，按品阶的机率走」】技能类别移除：
        // 技能改为出战默认自带 + 每日登录解锁，不再走抽奖（与 12-12 移除佣兵同一口径）。
        // ⚠ HasSkillContent 保留：技能槽/升星等判定仍在用，只是不再进抽奖候选。
        if (HasEquipContent()) list.Add(DraftCategory.Equip);
        if (list.Count == 0) list.Add(DraftCategory.Equip);
        return list;
    }

    public static bool HasSkillContent()
    {
        bool full = RunLoadout.IsSkillFull;
        int slotCount = RunLoadout.SkillIds().Count;
        int maxSlot = RunLoadout.MaxCarriedSkillSlots;
        var newSkills = full ? new List<WeightedCard>() : CollectNewSkills();
        var upSkills = CollectUpgradableSkills();

        if (!full && newSkills.Count > 0)
        {
            Debug.Log($"[DraftPool诊断] HasSkillContent=true → 槽未满({slotCount}/{maxSlot}) + 新技能池有 {newSkills.Count} 张");
            return true;
        }
        if (upSkills.Count > 0)
        {
            Debug.Log($"[DraftPool诊断] HasSkillContent=true → 可升星池有 {upSkills.Count} 张{(full ? "（槽已满）" : "")}");
            return true;
        }

        // 落到这里就是 false，打印原因
        if (full)
        {
            Debug.LogWarning($"[DraftPool诊断] HasSkillContent=false → 槽已满({slotCount}/{maxSlot}) + 可升星池空（所有技能都满星了？）");
            // 列出所有已装技能的星级，帮主人看是不是真的全满
            var skills = RunLoadout.Data?.skills;
            if (skills != null)
            {
                for (int i = 0; i < skills.Count; i++)
                {
                    var s = skills[i];
                    if (s == null || string.IsNullOrEmpty(s.id)) continue;
                    int cap = SkillRarityUtil.StarCap(SkillDraftMeta.Rarity(s.id));
                    Debug.LogWarning($"[DraftPool诊断]   已装 #{i} {s.id} ★{s.star}/{cap} 满星={s.star >= cap}");
                }
            }
        }
        else
        {
            Debug.LogWarning($"[DraftPool诊断] HasSkillContent=false → 槽未满({slotCount}/{maxSlot}) + 新技能池空 + 可升星池空");
        }
        return false;
    }

    /// <param name="allowWhenFull">
    /// 【2026-11-24 主人拍板】true = 满员也给招募卡（抽到就弹「换下谁」）。
    /// 【2026-11-26 主人拍板】默认改为 true：「抽奖池 = 战斗队列里任意佣兵」，
    /// 满员时换人卡与升级卡同池共存，老虎机付费抽也一样。
    /// </param>
    public static bool HasMercContent(bool allowWhenFull = true)
    {
        if (CollectRecruitMercs(allowWhenFull).Count > 0) return true;
        // 【2026-10-23 主人拍板】战斗佣兵升级暂时注释：升级卡已不进池，这里也不能再把它算作有效内容，
        // 否则会出现「判定佣兵类有货、实际池子没有升级卡」的口径不一致（与 2026-10-20 升星下架同款）。
        // 【2026-11-25 主人拍板恢复】局内佣兵升级重新进池（10-23「改走局外养成线」作废）：
        // 后期怪物随章节涨到 12 倍而佣兵局内恒 Lv1，被秒；恢复升级线补上这条成长通道。
        // 【2026-11-26 主人拍板】升级卡恢复进池，但来源变了：不再按「玩家点升级」产出，
        // 而是「再抽到已在本局队伍的同一个佣兵」= 该佣兵等级 +1（见 CollectMercLevelCards）。
        // 升级卡（满员才产）与上面的换人卡同池，两者任一非空就算佣兵方向有货。
        if (CollectMercLevelCards().Count > 0) return true;
        // 【2026-10-20 主人拍板】战斗佣兵升星暂时注释：升星卡已不进池，这里也不能再把它算作有效内容，
        // 否则会出现「判定佣兵类有货、实际池子为空」的空转。恢复时把这行注释放开、删掉 return false。
        //return CollectMercStarCards().Count > 0;
        return false;
    }

    public static bool HasEquipContent() => ConfigManager.Instance != null;

    public static string CategoryHint(DraftCategory c)
    {
        switch (c)
        {
            case DraftCategory.Skill:
                return RunLoadout.IsSkillFull
                    ? $"技能 {RunLoadout.SkillIds().Count}/{RunLoadout.MaxCarriedSkillSlots} 已满 · 升星强化"
                    : $"技能 {RunLoadout.SkillIds().Count}/{RunLoadout.MaxCarriedSkillSlots} 槽";
            case DraftCategory.Merc:
                return $"佣兵 {RunLoadout.Mercs().Count}/{RunLoadout.MaxRunMercs} 位";
            default:
                return "本局装备 · 不带出";
        }
    }

    // ============================================================
    // 第二层：具体三选一
    // ============================================================

    /// <summary>
    /// 该类的三选一（含兜底）。
    /// </summary>
    public static List<DraftCard> BuildCards(DraftCategory c) => BuildCards(c, true);

    /// <param name="consolation">
    /// ⚠【2026-10-19 主人拍板后已失效】抽奖币改成**独立方向**（<see cref="DraftCategory.Gold"/>，
    /// 独立方向，权重 5 不随佣兵联动），不再混进任何类的池子 → 本参数不再往池里塞金币卡（见 <see cref="AddConsolation"/>）。
    /// 保留签名是为了不动六处调用点；<see cref="SlotMachineSystem.GoldAllowed"/> 才是「这一抽出不出金币方向」的唯一出口。
    /// </param>
    /// 【2026-11-26 主人拍板】抽奖池 = 战斗队列里任意佣兵：满员也照常出换人卡，
    /// 所以 allowMercWhenFull 的默认值改为 true（老虎机/免费三选一/通关奖励统一口径）。
    public static List<DraftCard> BuildCards(DraftCategory c, bool consolation, bool allowMercWhenFull = true)
    {
        switch (c)
        {
            case DraftCategory.Merc: return BuildMercCards(consolation, allowMercWhenFull);
            case DraftCategory.Equip: return BuildEquipCards(consolation);
            case DraftCategory.Gold: return new List<DraftCard>(1) { CollectGoldCard().Card };
            default: return BuildSkillCards(consolation);
        }
    }

    static List<DraftCard> BuildSkillCards(bool consolation)
    {
        var cards = new List<DraftCard>(CardCount);
        FillFromWeighted(BuildWeightedPool(DraftCategory.Skill, consolation), cards);
        FillFallback(cards, DraftCategory.Skill);
        return cards;
    }

    static List<DraftCard> BuildMercCards(bool consolation, bool allowWhenFull = false)
    {
        var cards = new List<DraftCard>(CardCount);
        FillFromWeighted(BuildWeightedPool(DraftCategory.Merc, consolation, false, allowWhenFull), cards);
        FillFallback(cards, DraftCategory.Merc);
        return cards;
    }

    /// <summary>
    /// 该类卡池的**完整加权候选**（三选一和「直接抽 1 张」共用同一份，概率公示也从这里算 ——
    /// 只此一处，弹窗上写的概率就永远是真数，不会跟实际抽取对不上）。
    /// ⚠【2026-10-19 主人拍板】金币不再混池 —— 三类池子里只有真货；
    /// 抽奖币是独立方向（<see cref="DraftCategory.Gold"/>），只在 <see cref="PickOne"/> 的 Gold 分支出卡。
    /// </summary>
    /// <param name="forceAtLeastRare">【2026-10-24 主人拍板】保底稀有：true 时装备生成 roll 出普通（白）强制升档稀有。默认 false，概率公示等既有调用点零改动。</param>
    static List<WeightedCard> BuildWeightedPool(DraftCategory c, bool consolation, bool forceAtLeastRare = false, bool allowMercWhenFull = true)
    {
        var pool = new List<WeightedCard>();
        switch (c)
        {
            case DraftCategory.Merc:
                pool.AddRange(CollectRecruitMercs(allowMercWhenFull));
                // 【2026-10-23 主人拍板】战斗佣兵升级暂时注释：升级卡不再进池（佣兵升级改走局外养成线）。
                // 【2026-11-25 主人拍板恢复】升级卡重新进池（10-23 口径作废）：佣兵局内等级 =
                // RunMercEntry.level，抽到 Lv+1 一直累积、跨关不重置、换下/离队再抽到也继承（RunLoadout 记忆）。
                // 【2026-11-26 主人拍板定稿】池子 = 「战斗队列里每一个佣兵各一张卡」：
                //   · 在队里的 → 升级卡（抽到 = 该佣兵等级 +1，见 CollectMercLevelCards）；
                //   · 不在队里的 → 换人卡（抽到 = 弹「换下谁」，见 CollectRecruitMercs）。
                // 两类都在池里（队内权重略高，3:2），不会因为满员就只剩「相同卡」。
                // 不走击杀经验（主人：「打怪升级玩家会刷」）；不走局内升星（会与局外升星撞车）。
                pool.AddRange(CollectMercLevelCards());
                // 【2026-10-20 主人拍板】战斗佣兵升星暂时注释：不会抽取一样的佣兵（已在本局的招募卡直接跳过），
                // 升星卡没有来源口径，先下架不再进池。恢复时把下面这行注释放开即可。
                //pool.AddRange(CollectMercStarCards());
                break;
            case DraftCategory.Equip:
                pool.AddRange(CollectEquipCards(forceAtLeastRare));
                break;
            case DraftCategory.Gold:
                pool.Add(CollectGoldCard());   // 防御：公示 / 三选一真问到 Gold 也不崩（正常抽取不走这）
                break;
            default:
                pool.AddRange(CollectNewSkills());
                pool.AddRange(CollectUpgradableSkills());
                break;
        }
        AddConsolation(pool, consolation);
        return pool;
    }

    /// <summary>
    /// 「点了抽奖按钮直接出结果」用：按权重从整池里抽 <b>1 张</b>。
    /// 概率就是「权重 ÷ 总权重」，跟概率公示弹窗上写的完全一致 ——
    /// 之前是「先造 3 张再等权选 1」，那 3 张是无放回抽的，实际概率跟权重并不相等，
    /// 公示出来就成了假数。
    /// 池子空时回落强化卡，保持「永不空手」。
    /// <para>【2026-10-19 主人拍板】Gold 方向直接出金币卡（不走加权池；
    /// 这一次抽要不要「可能」出金币方向由 <see cref="SlotMachineSystem.GoldAllowed"/> 在 RollCategory 里判）。</para>
    /// </summary>
    public static DraftCard PickOne(DraftCategory c, bool consolation)
    {
        if (c == DraftCategory.Gold) return CollectGoldCard().Card;
        // 【2026-10-24 主人拍板】保底稀有：装备方向且连续白卡到阈值 → 本次候选全部强制稀有及以上
        //（触发条件唯一出口 = SlotMachineSystem.EquipRareGuaranteeActive）。
        // BuildCards（三选一/免费路径）不走这里 —— 不保底、不计数（防白送路径刷爆 streak）。
        bool guarantee = c == DraftCategory.Equip && SlotMachineSystem.EquipRareGuaranteeActive();
        var pool = BuildWeightedPool(c, consolation, guarantee);
        var picked = new HashSet<string>();
        var one = new List<DraftCard>(1);
        if (pool.Count > 0 && TryPickWeighted(pool, 1, picked, one) && one.Count > 0)
        {
            var p = one[0];
            Debug.Log($"[DraftPool诊断] PickOne({c}) 池={pool.Count}张 → 抽到 Kind={p.Kind} Id={p.Id} HireId={p.HireId} Title={p.Title}");
            return p;
        }
        Debug.LogWarning($"[DraftPool诊断] PickOne({c}) 池空({pool.Count})，回落PowerUp");
        return BuildPowerUpCard(0);
    }

    /// <summary>概率公示的一行。<see cref="Section"/> 变化时弹窗分段；<see cref="SectionTitle"/> / <see cref="PercentText"/> 为可选覆盖项（空则走默认口径）。</summary>
    public struct OddsRow
    {
        public string Section;
        public string Label;
        public float Percent;
        public Color Color;
        /// <summary>可选：本段小标题文案（空则沿用「抽到什么 / 什么品质」，供多池公示自定义段名）。</summary>
        public string SectionTitle;
        /// <summary>可选：百分比显示文案（空则按 <see cref="Percent"/> 格式化；用于「25~30%」这类区间口径）。</summary>
        public string PercentText;
    }

    public const string SEC_TYPE = "类型";
    public const string SEC_QUALITY = "品质";

    // 品质段的固定行序：好东西排前面，玩家一眼看到「传说有多稀有」（2026-10-05 主人要的极简口径）
    // 【2026-10-18 叫法口径】末档是「抽奖币」（安慰奖进局内抽奖币池），不写「金币」。
    // 2026-11-23：加「优秀」（绿）一档，位置在稀有与普通之间（概率公示必须与实际一致）
    static readonly string[] QualityOrder = { "传说", "稀有", "优秀", "普通", "抽奖币" };

    /// <summary>
    /// 概率公示弹窗的表：按**当前真实卡池现算**，不是写死的文案。
    /// 玩家解锁的技能变多、佣兵池变了，这里会跟着变 —— 玩家看到的就是真概率。
    ///
    /// <para>只给两段，主人拍板「简单点方便玩家理解」：<br/>
    /// ① 类型段：抽到 技能 / 佣兵 / 装备 / 抽奖币 各占多少（权重真源 <c>SlotMachineDefs.CategoryWeight</c>，
    ///    与 <c>SlotMachineSystem.RollCategory</c> 同一份 —— 改权重两边一起变，不会各说一套）；<br/>
    /// ② 品质段：抽到 普通 / 稀有 / 传说 各占多少（先按类型权重分层，类内再按品质权重，两层相乘）。
    ///    【2026-10-19 主人拍板】抽奖币升格为独立方向后只在类型段出现，品质段不再有「抽奖币」行
    ///    （三类池子里已无金币卡）。</para>
    ///
    /// <para>「这一抽带不带金币方向」跟实际抽取<b>用同一个口径</b>
    ///（<see cref="SlotMachineSystem.GoldAllowed"/>，唯一出口）——
    /// 引导定序窗口、保底佣兵窗口、第 1 抽、次数超限都不带，公示里也就不出现金币行；
    /// 否则「公示的概率」跟「实际抽到的概率」对不上，就是假数。</para>
    /// </summary>
    public static List<OddsRow> BuildOddsRows()
    {
        var rows = new List<OddsRow>();
        // 这一次抽的随机候选里带不带「抽奖币」方向（第 1 抽 / 引导定序 / 保底佣兵窗口 / 次数超限都不带）
        bool goldDir = SlotMachineSystem.GoldAllowed();
        var cats = BuildCategories();
        if (cats.Count == 0) return rows;

        int catTotal = 0;
        for (int i = 0; i < cats.Count; i++)
            catTotal += Mathf.Max(1, SlotMachineDefs.CategoryWeight(cats[i]));
        // 【2026-10-19 主人拍板】抽奖币是第 4 个方向（与佣兵同权重），公示分母必须把它算进去
        int goldW = goldDir ? Mathf.Max(1, SlotMachineDefs.CategoryWeight(DraftCategory.Gold)) : 0;
        int grandTotal = catTotal + goldW;
        if (grandTotal <= 0) return rows;

        // —— 第一段：抽到哪一类 ——
        for (int i = 0; i < cats.Count; i++)
        {
            var c = cats[i];
            int w = Mathf.Max(1, SlotMachineDefs.CategoryWeight(c));
            rows.Add(new OddsRow
            {
                Section = SEC_TYPE,
                Label = CategoryName(c),
                Percent = w / (float)grandTotal * 100f,
                Color = CategoryColor(c)
            });
        }
        if (goldDir)
        {
            rows.Add(new OddsRow
            {
                Section = SEC_TYPE,
                Label = "抽奖币",
                Percent = goldW / (float)grandTotal * 100f,
                Color = CategoryColor(DraftCategory.Gold)
            });
        }

        // —— 第二段：抽到什么品质 ——
        var acc = new Dictionary<string, float>();
        var colors = new Dictionary<string, Color>();
        for (int i = 0; i < cats.Count; i++)
        {
            var c = cats[i];
            float catP = Mathf.Max(1, SlotMachineDefs.CategoryWeight(c)) / (float)grandTotal;
            var pool = BuildWeightedPool(c, goldDir);
            int total = 0;
            for (int j = 0; j < pool.Count; j++)
                if (pool[j].Card.IsValid) total += Mathf.Max(1, pool[j].Weight);
            if (total <= 0) continue;

            for (int j = 0; j < pool.Count; j++)
            {
                var w = pool[j];
                if (!w.Card.IsValid) continue;
                string label = QualityBucket(w.Card);
                float cur;
                acc.TryGetValue(label, out cur);
                acc[label] = cur + catP * (Mathf.Max(1, w.Weight) / (float)total);
                colors[label] = QualityColor(w.Card);
            }
        }
        for (int i = 0; i < QualityOrder.Length; i++)
        {
            float p;
            if (!acc.TryGetValue(QualityOrder[i], out p)) continue;
            rows.Add(new OddsRow
            {
                Section = SEC_QUALITY,
                Label = QualityOrder[i],
                Percent = p * 100f,
                Color = colors[QualityOrder[i]]
            });
        }
        return rows;
    }

    /// <summary>类型段的三个名字（只此一处，弹窗不许再写一份）。</summary>
    static string CategoryName(DraftCategory c)
    {
        switch (c)
        {
            case DraftCategory.Merc: return "佣兵";
            case DraftCategory.Equip: return "装备";
            default: return "技能";
        }
    }

    static Color CategoryColor(DraftCategory c)
    {
        switch (c)
        {
            case DraftCategory.Merc: return new Color(0.55f, 0.90f, 0.70f);
            case DraftCategory.Equip: return new Color(0.98f, 0.78f, 0.42f);
            case DraftCategory.Gold: return RarityPalette.Gold;
            default: return new Color(0.62f, 0.82f, 1f);
        }
    }

    /// <summary>品质段把卡片归到哪个桶（同一桶的概率会累加）—— 只有四档，没有「史诗」。
    /// 【2026-10-18 叫法口径】钱卡这档叫「抽奖币」（与 QualityOrder 末档同串，改一处必改另一处）。</summary>
    static string QualityBucket(DraftCard card)
    {
        if (card.Kind == DraftCardKind.Gold) return "抽奖币";
        // 【2026-11-23】装备绿档单列一行：装备稀有度唯一真源 = EquipInstance.rarity。
        if (card.Kind == DraftCardKind.Equip && card.Equip != null && card.Equip.rarity == Rarity.Uncommon)
            return "优秀";
        return RarityBucket(card.Rarity);
    }

    static string RarityBucket(SkillRarity r)
    {
        switch (r)
        {
            // 2026-10-05 主人拍板：没有「史诗」品质 —— 紫装 / 原史诗技能都已并进传说档，
            // 这一档不再出现在概率公示里（SkillRarity.Epic 只为旧存档留着，新代码不产出）。
            case SkillRarity.Legendary: return "传说";
            case SkillRarity.Epic: return "传说";
            case SkillRarity.Rare: return "稀有";
            case SkillRarity.Uncommon: return "优秀";   // 2026-11-25 技能加优秀（绿）档
            default: return "普通";
        }
    }

    static Color QualityColor(DraftCard card)
    {
        // 2026-10-13 #4：金币色转发 RarityPalette.Gold（与开奖卡金币分支同源，别再抄一份）
        // 2026-11-03 主人拍板全项目统一：品质色同样转发 RarityPalette，色值唯一来源，不在本文件抄第二份
        if (card.Kind == DraftCardKind.Gold) return RarityPalette.Gold;
        // 【2026-11-23】绿卡取绿，别跟着 SkillRarity.Common 一起显示成灰白
        if (card.Kind == DraftCardKind.Equip && card.Equip != null && card.Equip.rarity == Rarity.Uncommon)
            return RarityPalette.Uncommon;
        switch (card.Rarity)
        {
            case SkillRarity.Legendary: return RarityPalette.Legendary;   // 橙金 #FFB833
            case SkillRarity.Epic: return RarityPalette.Legendary;   // 2026-10-05 拍板史诗并入传说档：Epic 与 Legendary 同色（保持原口径）
            case SkillRarity.Rare: return RarityPalette.Rare;   // 蓝 #59ADFA
            case SkillRarity.Uncommon: return RarityPalette.Uncommon;   // 优秀（绿）
            default: return RarityPalette.Common;   // 灰白 #CCD1DB
        }
    }

    /// <summary>
    /// 【2026-10-19 主人拍板后已停用】往池子里塞安慰奖（只有金币一档）。
    /// 抽奖币已升格为**独立方向**（<see cref="DraftCategory.Gold"/>，权重 5 不随佣兵联动，
    /// 见 <see cref="SlotMachineDefs.CATEGORY_WEIGHT_GOLD"/>），不再混进任何类的池子 →
    /// 本函数不再做任何事（参数与调用点保留是为了不动六处签名）。
    /// 「这一抽出不出金币方向」唯一出口 = <see cref="SlotMachineSystem.GoldAllowed"/>。
    /// </summary>
    static void AddConsolation(List<WeightedCard> pool, bool consolation)
    {
        // 2026-10-19：金币不进池子。想恢复旧「安慰奖混池」口径在这里把 CollectGoldCard 加回 pool。
    }

    /// <summary>
    /// 安慰奖一：抽奖币（本局抽奖用的那套，进局内抽奖币池，带不出裂隙）。
    /// 【2026-10-13 #4】改「折扣」语义：Title「抽奖币 +N」/ Desc「回血 N」——
    /// 只留一个数字（「下一抽再补 N」交给面板小位，不重复出现两次）。
    /// Desc 同时是开奖卡第 3 行的文案（BattleManager.ShowDrawPrizeCard 金币分支直接取用，不另写一份）。
    /// 【2026-10-18 双钱包拆分 + 叫法口径】战斗内抽卡钱卡的玩家可见文案一律「抽奖币」，
    /// 禁止写「金币」（金币 = 城镇那笔；这笔进的是局内抽奖币池 currentGold，Title 旧写「金币」是漏改）。
    /// </summary>
    static WeightedCard CollectGoldCard()
    {
        int amount = SlotMachineSystem.GoldPrize();
        return new WeightedCard
        {
            Card = new DraftCard
            {
                Kind = DraftCardKind.Gold,
                Id = "gold",
                Title = $"抽奖币 +{amount}",
                Desc = $"回血 {amount}",
                Rarity = SkillRarity.Common,
                Tag = SynergyTag.None,
                Star = 1,
                Amount = amount,
                PowerDelta = 0
            },
            // 2026-10-19 起金币不参与池内加权（独立方向直接出卡），这权重只为满足 struct 字段，给 1 即可
            Weight = 1,
            Key = "gold"
        };
    }

    // ⚠【2026-10-05 已删除】CollectMaterialCard() —— 主人拍板「强化石不能抽奖得到」。
    // 强化石只剩铁匠铺 / 分解这两条路，抽奖池里彻底没有它。删了就删了，不留开关。



    // 2026-09-17 删除私有 MercRarityToSkillRarity(star)：它与 MercSkillMapping.StarToRarity 口径不一致
    // （把 ★4 判成 Epic、★2 判成 Rare），导致同一佣兵图鉴是「稀有」、抽卡卡面是「史诗」。
    // 现统一走 SkillRarityUtil.FromMercStar。

    /// <summary>装备品质 → 卡牌稀有度。对外公开：替换确认弹窗要显示品质名，不能自己再写一份映射。</summary>
    /// <para>2026-10-05 主人拍板「没有史诗品质」→ 卡面统一三档 普通 / 稀有 / 传说，
    /// 紫装（<c>Rarity.Epic</c>）并入传说档，跟技能那边 5 张原史诗技能并进传说是同一把尺子。
    /// 要改成并进「稀有」就改这一行，别处没有第二份映射。
    /// （抽奖池真源 RiftEquipGenerator 本来就只出 普通/稀有/传说 三档，Epic 只有表没加载的回退路径才会碰到。）</para>
    public static SkillRarity MapRarity(Rarity r)
    {
        switch (r)
        {
            case Rarity.Legendary:
            case Rarity.Epic: return SkillRarity.Legendary;
            case Rarity.Rare: return SkillRarity.Rare;
            // 【2026-11-23 主人拍板】绿档是低档，必须并进「普通」——旧写法和 Rare 一起归稀有，
            // 会让 3 成产出的绿装在三选一里显示成蓝卡，直接砸掉「蓝极少」的口径。
            case Rarity.Uncommon: return SkillRarity.Common;
            default: return SkillRarity.Common;
        }
    }

    // ============================================================
    // 通用强化卡（兜底，永不空手）
    // ============================================================

    /// <summary>兜底三选一（任何方向都抽不出来时用）。</summary>
    public static List<DraftCard> BuildFallbackCards()
    {
        var cards = new List<DraftCard>(CardCount);
        FillFallback(cards, DraftCategory.Skill);
        return cards;
    }

    /// <summary>兜底强化卡，按已被占用的数量错开，避免同一次三张全一样。</summary>
    static void FillFallback(List<DraftCard> cards, DraftCategory cat)
    {
        int guard = 0;
        while (cards.Count < CardCount && guard++ < 8)
            cards.Add(BuildPowerUpCard(cards.Count));
    }

    static DraftCard BuildPowerUpCard(int index)
    {
        switch (index % 3)
        {
            case 1:
                return PowerUp("pow_hp", "生命强化", "本局生命上限 +12%", SynergyTag.Guard, 120);
            case 2:
                return PowerUp("pow_spd", "疾行强化", "本局攻速 +10%", SynergyTag.Combo, 140);
            default:
                return PowerUp("pow_atk", "力量强化", "本局攻击 +14%", SynergyTag.Fire, 160);
        }
    }

    static DraftCard PowerUp(string id, string title, string desc, SynergyTag tag, int powerDelta)
    {
        return new DraftCard
        {
            Kind = DraftCardKind.PowerUp,
            Id = id,
            Title = title,
            Desc = desc,
            Rarity = SkillRarity.Common,
            Tag = tag,
            Star = 1,
            PowerDelta = powerDelta
        };
    }

    // ============================================================
    // 加权抽取
    // ============================================================

    static void FillFromWeighted(List<WeightedCard> pool, List<DraftCard> outCards)
    {
        var picked = new HashSet<string>();
        int guard = 0;
        while (outCards.Count < CardCount && pool.Count > 0 && guard++ < 12)
        {
            if (!TryPickWeighted(pool, 1, picked, outCards)) break;
        }
    }

    static bool TryPickWeighted(List<WeightedCard> pool, int weightMul, HashSet<string> picked, List<DraftCard> outCards)
    {
        if (pool == null || pool.Count == 0) return false;
        int mul = weightMul < 1 ? 1 : weightMul;

        int total = 0;
        for (int i = 0; i < pool.Count; i++)
        {
            if (!pool[i].Card.IsValid) continue;
            if (picked.Contains(pool[i].Key)) continue;
            total += Mathf.Max(1, pool[i].Weight * mul);
        }
        if (total <= 0) return false;

        int roll = Random.Range(0, total);
        var dbgItems = new System.Text.StringBuilder();
        for (int i = 0; i < pool.Count; i++)
        {
            if (!pool[i].Card.IsValid || picked.Contains(pool[i].Key)) continue;
            if (dbgItems.Length > 0) dbgItems.Append(',');
            dbgItems.Append($"{pool[i].Key}(w{Mathf.Max(1, pool[i].Weight * mul)})");
        }
        Debug.Log($"[DraftPool诊断] TryPickWeighted total={total} roll={roll} 候选=[{dbgItems}]");
        for (int i = 0; i < pool.Count; i++)
        {
            if (picked.Contains(pool[i].Key)) continue;
            if (!pool[i].Card.IsValid) continue;
            roll -= Mathf.Max(1, pool[i].Weight * mul);
            if (roll < 0)
            {
                Debug.Log($"[DraftPool诊断] 命中 #{i} {pool[i].Key}");
                picked.Add(pool[i].Key);
                outCards.Add(pool[i].Card);
                return true;
            }
        }
        // 浮点边界兜底：取第一个未抽中的
        for (int i = 0; i < pool.Count; i++)
        {
            if (picked.Contains(pool[i].Key)) continue;
            if (!pool[i].Card.IsValid) continue;
            Debug.LogWarning($"[DraftPool诊断] roll边界兜底，取第一个未抽中 #{i} {pool[i].Key}");
            picked.Add(pool[i].Key);
            outCards.Add(pool[i].Card);
            return true;
        }
        return false;
    }
}
