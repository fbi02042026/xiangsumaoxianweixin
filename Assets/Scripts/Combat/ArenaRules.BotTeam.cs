using System;
using System.Collections.Generic;
using UnityEngine;

// 竞技场规则 partial —— 机器人队伍模板 / 阵容与装备生成（纯位移拆出，无逻辑改动）
public static partial class ArenaRules
{
    // ───────────────────────── 玩家队伍模板（2026-10-31 主人拍板） ─────────────────────────
    // 「竞技场机器人一定要有玩家的形象 不能只有佣兵；玩家形象+技能/装备/佣兵 任意根据战力的组合；
    //   设计几种玩家的队伍模板，根据玩家的抽奖战力抽取可赢或可输的模板。」
    // 模板 = 1 个「玩家形象」单位（视觉 = Units/wanjia，属性按职业 101 佣兵表）+ 模板池里的佣兵组合；
    // 阵容由 seed 确定性选模板，强度由战斗战力（GetBotBattlePower，可赢=锚玩家战力放水 / 可输=加压）反推。

    /// <summary>一个「玩家队伍模板」：玩家形象的职业属性来源（三职业之一）。</summary>
    public struct BotTeamTemplate
    {
        public string name;          // 模板名（日志/可读性）
        public string heroAssetId;   // 玩家形象单位的属性真源 mercId（职业 101 佣兵，与玩家同职业属性口径）
        /// <summary>【2026-10-31 停用】原「模板佣兵池按序取」—— 现由
        /// <see cref="PickMercAssetIds"/> 按战力稀有度档从花名册挑（前期普通 / 中期稀有+普通 / 后期传奇+稀有）。
        /// 字段保留不删（下线≠删除），无消费点。</summary>
        public string[] mercAssetIds;
    }

    /// <summary>玩家形象单位的视觉预制体（与玩家本体同一份 SPUM 资源；属性走 mercId 查表，形象与数值解耦）。</summary>
    public const string HeroFigurePrefab = "Units/wanjia";

    /// <summary>
    /// 6 种玩家队伍模板（2026-10-31 主人拍板「不要出现没有的职业 按目前的三个职业来」）：
    /// 玩家形象职业只出当前开放的三个职业（<see cref="PlayerJobDefs.Playable"/> = 剑盾 dunbing101 /
    /// 法师 fashi101 / 游侠 gongshou101），狂战/重武/牧师形象全部下架；佣兵池只用花名册可招的同三系
    /// 佣兵 + 牧师佣兵（naima 系玩家可招募，保留）。佣兵 AssetId 全部经 MercRosterDefs 花名册核验。
    /// </summary>
    public static readonly BotTeamTemplate[] BotTeamTemplates =
    {
        new BotTeamTemplate { name = "剑盾守心", heroAssetId = "dunbing101",  mercAssetIds = new[] { "dunbing201",  "naima101" } },
        new BotTeamTemplate { name = "法师轰击", heroAssetId = "fashi101",    mercAssetIds = new[] { "fashi202",    "dunbing202" } },
        new BotTeamTemplate { name = "游侠风筝", heroAssetId = "gongshou101", mercAssetIds = new[] { "gongshou201", "dunbing101" } },
        new BotTeamTemplate { name = "剑盾护卫", heroAssetId = "dunbing101",  mercAssetIds = new[] { "dunbing102",  "gongshou201" } },
        new BotTeamTemplate { name = "法师续航", heroAssetId = "fashi101",    mercAssetIds = new[] { "naima102",    "dunbing201" } },
        new BotTeamTemplate { name = "游侠游击", heroAssetId = "gongshou101", mercAssetIds = new[] { "dunbing202",  "naima101" } },
    };

    // ───────────────────────── 敌方佣兵稀有度档（2026-10-31 主人拍板） ─────────────────────────

    /// <summary>
    /// 战力档 → 第 index 个条目（佣兵/技能/装备通用）的稀有度层级：0 = 普通，1 = 稀有，2 = 传奇。
    /// 2026-10-31 主人拍板「前期就用普通佣兵中挑选 1-2 个然后加上三个职业中的一个，中期佣兵选稀有和普通的，
    /// 后期选传奇的和稀有的」+「装备和技能也按稀有度来」：
    ///   前期（&lt;3000）  → 全部普通
    ///   中期（&lt;12000） → 偶数位稀有、奇数位普通
    ///   后期（≥12000）  → 偶数位传奇、奇数位稀有
    /// 用<b>展示战力</b>分档（详情弹窗与实战同一口径，保证「详情看到的=打起来遇到的」）。
    /// </summary>
    static int TierIndexFor(int power, int index)
    {
        if (power < 3000) return 0;
        int high = power < 12000 ? 1 : 2;
        return (index % 2 == 0) ? high : high - 1;
    }

    /// <summary>技能稀有度按档（不产 Epic，2026-10-05 主人拍板）。</summary>
    static SkillRarity SkillRarityFor(int power, int index)
    {
        int tier = TierIndexFor(power, index);
        return tier >= 2 ? SkillRarity.Legendary : tier == 1 ? SkillRarity.Rare : SkillRarity.Common;
    }

    /// <summary>装备品质按档：普通 / 稀有 / 传奇三档（与佣兵、技能同一套档位）。</summary>
    static Rarity EquipRarityFor(int power, int index)
    {
        int tier = TierIndexFor(power, index);
        return tier >= 2 ? Rarity.Legendary : tier == 1 ? Rarity.Rare : Rarity.Common;
    }

    /// <summary>
    /// 敌方佣兵稀有度档（主人原话「前期就用普通佣兵中挑选 1-2 个然后加上三个职业中的一个，
    /// 中期佣兵选稀有和普通的，后期选传奇的和稀有的」）：
    ///   前期（&lt;800）  → 1 个普通（形象 + 1 佣兵，垫底对手不再光杆）
    ///   其余          → 2 个，稀有度走 <see cref="TierIndexFor"/>（中期 稀有+普通 / 后期 传奇+稀有）
    /// 档位按<b>展示战力</b>。count = 佣兵人数（不含玩家形象）。
    /// </summary>
    static MercRosterDefs.MercRarity[] RosterTiersFor(int power, out int count)
    {
        count = power < 800 ? 1 : 2;
        var tiers = new MercRosterDefs.MercRarity[count];
        for (int i = 0; i < count; i++)
            tiers[i] = (MercRosterDefs.MercRarity)TierIndexFor(power, i);   // MercRarity 0/1/2 与档位数值一致
        return tiers;
    }

    /// <summary>
    /// 按稀有度档从花名册挑佣兵 AssetId（seed 确定性：同一机器人每次阵容一致）。
    /// 🔴 固定消耗 <c>count</c> 次 rng.Next：<see cref="BuildBotLoadout"/> 与 <see cref="BuildBotBattleSquad"/>
    /// 必须同序同耗，否则后面的技能/装备掷点整体错位，详情与实战分叉。
    /// 排除形象位同款形象、队内重复；某档池空 → LogError 并退到全部佣兵池（不静默、不造数据）。
    /// </summary>
    static List<string> PickMercAssetIds(System.Random rng, int power, string heroAssetId)
    {
        var tiers = RosterTiersFor(power, out int count);
        var picked = new List<string>(count);
        for (int i = 0; i < count; i++)
        {
            var pool = MercPoolFor(tiers[i], heroAssetId, picked);
            if (pool.Count == 0)
            {
                Debug.LogError($"[Arena] 佣兵池为空（稀有度 {tiers[i]}、形象 {heroAssetId}），退到全部佣兵池");
                pool = MercPoolFor(null, heroAssetId, picked);
            }
            if (pool.Count == 0)
            {
                Debug.LogError("[Arena] 花名册里没有可用佣兵（MercRosterDefs 空？），该位空缺");
                rng.Next(1);   // 固定消耗，保证两边掷点不错位
                continue;
            }
            picked.Add(pool[rng.Next(pool.Count)]);
        }
        return picked;
    }

    /// <summary>稀有度池（null = 不限稀有度）；同 AssetId 多 hire 去重，排除形象位与已选。</summary>
    static List<string> MercPoolFor(MercRosterDefs.MercRarity? rarity, string heroAssetId, List<string> taken)
    {
        var pool = new List<string>();
        var all = MercRosterDefs.All;
        for (int i = 0; i < all.Count; i++)
        {
            var def = all[i];
            if (string.IsNullOrEmpty(def.AssetId)) continue;
            if (rarity.HasValue && def.Rarity != rarity.Value) continue;
            if (def.AssetId == heroAssetId) continue;                        // 别跟玩家形象撞形象
            if (taken != null && taken.Contains(def.AssetId)) continue;      // 队内不重复
            if (!pool.Contains(def.AssetId)) pool.Add(def.AssetId);
        }
        return pool;
    }

    // ───────────────────────── 战力 → 佣兵/技能/装备 档案换算（详情弹窗展示用） ─────────────────────────

    /// <summary>
    /// 战力 → 单位等级/星级（2026-10-31 主人报「怎么算的战力」修正，<see cref="BuildBotLoadout"/> /
    /// <see cref="BuildBotBattleSquad"/> 共用唯一出口）：按每单位预算直接解 lv×70 + ★×110 ≈ 预算。
    /// 旧公式（预算×0.45 → 再 ×0.65/70、×0.35/110 两段打折）把 710 战力反推成 Lv2★1=250，
    /// 实际强度只有标称 3 折，「必赢阀门」因此保不住。现等级吃预算 55%，星级吃剩余，误差 ≤ 半星。
    /// </summary>
    static void DeriveUnitLevelStar(float perUnit, out int level, out int star)
    {
        float budget = Mathf.Max(perUnit, 70f);   // 下限 = 保底 1 级
        level = Mathf.Clamp(Mathf.FloorToInt(budget * 0.55f / 70f), 1, 60);
        star = Mathf.Clamp(Mathf.RoundToInt((budget - level * 70f) / 110f), 1, 5);
    }

    /// <summary>档案条目：文案 + 稀有度色（颜色一律取 RarityPalette，不私抄色值）。</summary>
    public struct LoadoutEntry
    {
        public int section;    // 0=佣兵阵容 1=技能 2=装备（详情弹窗分组渲染用）
        public string label;   // 主文案（佣兵=Lv/星；技能/装备=品质名）
        public string sub;     // 副文案（预留）
        public Color color;    // 稀有度色
        public int iconId;     // 佣兵头像编号（1~22）；技能/装备无图标填 0
    }

    /// <summary>
    /// 用战力反推机器人阵容档案（玩家形象+佣兵/技能/装备），seed 确定性生成——同一机器人每次打开看到的阵容一致。
    /// 【2026-10-31 主人拍板「机器人一定要有玩家的形象」】阵容 = 玩家形象（第 0 条，sub=玩家形象）+ 模板佣兵，
    /// 模板从 <see cref="BotTeamTemplates"/> 按 seed 掷一个；人数档随战力（&lt;3000=2（含原 &lt;800 档，2026-10-31
    /// 主人报「敌方怎么就一个人」抬到 2 人）/ 其余=3，封顶镜像玩家队形）。
    /// 权重口径对齐 PowerCalc（佣兵 lv×70+★×110、技能 rar×90+★×140），纯展示不求总和精确等于战力。
    /// 品质概率随战力上移：垫底机器人多普通/优秀，前排满屏传说（「战力换算成佣兵技能和装备」）。
    /// ⚠ 与 <see cref="BuildBotBattleSquad"/> 逐行同源（同 seed、模板掷点各消耗一次 rng.Next，其余掷点顺序一致），
    /// 改动必须两边同步，否则详情与实战阵容分叉。
    /// </summary>
    public static List<LoadoutEntry> BuildBotLoadout(ArenaBotEntry bot)
    {
        var list = new List<LoadoutEntry>();
        if (bot == null) return list;
        int power = bot.power > 0 ? bot.power : (int)PowerBottom;
        var rng = new System.Random(bot.seed);

        // 模板掷点（与 BuildBotBattleSquad 同序同耗）
        int tplIdx = rng.Next(BotTeamTemplates.Length);
        var tpl = BotTeamTemplates[tplIdx];

        // ── 玩家形象（三职业之一）+ 佣兵：佣兵按展示战力选稀有度档
        //    （2026-10-31 主人拍板「前期普通佣兵 1-2 个 + 三职业之一 / 中期稀有+普通 / 后期传奇+稀有」）；
        //    等级/星级走 DeriveUnitLevelStar（lv×70 + ★×110 ≈ 预算，PowerCalc 口径）──
        var mercIds = PickMercAssetIds(rng, power, tpl.heroAssetId);
        int unitCount = 1 + mercIds.Count;
        for (int i = 0; i < unitCount; i++)
        {
            DeriveUnitLevelStar(power / (float)unitCount, out int level, out int star);
            // 颜色取花名册真实稀有度（与实战挑选口径一致：形象位看模板职业佣兵，佣兵位看被挑中的那位）
            string assetId = i == 0 ? tpl.heroAssetId : mercIds[i - 1];
            var rar = MercRosterDefs.TryGetByAssetId(assetId, out var def) ? def.Rarity : MercRosterDefs.MercRarity.Common;
            int iconId = 0;
            string hireId = MercRosterDefs.ResolveHireId(assetId);
            if (!string.IsNullOrEmpty(hireId) && hireId.Length >= 4 && hireId[0] == 'H')
                iconId = int.TryParse(hireId.Substring(1), out var n) ? n : 0;
            list.Add(new LoadoutEntry
            {
                section = 0,
                // 玩家形象位在详情里点名（sub 预留字段同标，弹窗目前只渲染 label）
                label = i == 0 ? $"玩家形象 Lv.{level} ★{star}" : $"Lv.{level} ★{star}",
                sub = i == 0 ? "玩家形象" : "佣兵",
                color = RarityPalette.Get(rar),
                iconId = iconId,
            });
        }

        // ── 技能：数量随战力，稀有度按档（前期普通 / 中期 稀有+普通 / 后期 传奇+稀有）──
        int skillCount = power < 1500 ? rng.Next(0, 2) : power < 6000 ? rng.Next(1, 3) : rng.Next(2, 4);
        for (int i = 0; i < skillCount; i++)
        {
            int star = rng.Next(1, 4);
            var rar = SkillRarityFor(power, i);
            list.Add(new LoadoutEntry
            {
                section = 1,
                label = $"{RarityName(rar)}技能 · {star}星",
                sub = "",
                color = RarityPalette.Get(rar),
                iconId = 0,
            });
        }

        // ── 装备：1~6 件，部位不重复，品质按档（前期普通 / 中期 稀有+普通 / 后期 传奇+稀有）──
        int equipCount = power < 800 ? rng.Next(1, 3) : power < 3000 ? rng.Next(2, 4)
                       : power < 12000 ? rng.Next(3, 6) : rng.Next(4, 7);
        var slots = new List<string> { "武器", "副手", "头盔", "铠甲", "护腕", "靴子" };
        for (int i = slots.Count - 1; i > 0; i--)   // 洗牌取前 N → 部位不重复
        {
            int j = rng.Next(i + 1);
            var t = slots[i]; slots[i] = slots[j]; slots[j] = t;
        }
        for (int i = 0; i < equipCount && i < slots.Count; i++)
        {
            var rar = EquipRarityFor(power, i);
            list.Add(new LoadoutEntry
            {
                section = 2,
                label = $"{RarityName(rar)}{slots[i]}",
                sub = "",
                color = RarityPalette.Get(rar),
                iconId = 0,
            });
        }
        return list;
    }

    /// <summary>稀有度中文名（装备五档 / 技能三档共用叫法，RarityPalette 注释同口径）。</summary>
    static string RarityName(SkillRarity r)
        => r == SkillRarity.Legendary ? "传说" : r == SkillRarity.Rare ? "稀有" : "普通";

    // 【2026-11-23 统一】绿档叫法跟 EquipUiText.RarityName / 概率公示一致，一律「优秀」（原「精良」）
    static string RarityName(Rarity r)
        => r == Rarity.Legendary ? "传说" : r == Rarity.Epic ? "史诗" : r == Rarity.Rare ? "稀有"
         : r == Rarity.Uncommon ? "优秀" : "普通";

    // ───────────────────────── 战力倒推 · 可生成实体版（2026-10-30「竞技场真战斗」） ─────────────────────────

    /// <summary>机器人战斗阵容条目：字段可直接生成敌方实体（ArenaEnemySpawner 消费）。</summary>
    public struct BotSquadEntry
    {
        public string mercId;    // 真实 mercId = 花名册 AssetId（如 dunbing101，预制体加载/属性查表用）
        public string hireId;    // H 编号（H001~H022，头像/日志用；仅记录，敌方实体不 SetHireId 防吃到玩家养成加成）
        public int level;        // 等级（Init 直接吃）
        public int star;         // 星级 1~5（Init 重载吃，★ 进属性按 PowerCalc lv×70+★×110 口径折算）
        public string skillTier; // 技能档文案（如「传说技能 · 3星」，与详情弹窗同真源；战斗实体当前用花名册默认技能）
        public string equipQuality; // 装备品质档文案（如「史诗武器」，与详情弹窗同真源；展示对齐字段）
        /// <summary>【2026-10-31 主人拍板】true = 玩家形象单位（视觉 = Units/wanjia，属性按 mercId 查表；
        /// ArenaEnemySpawner 走 SpawnEnemyHeroFigure 生成），false = 普通敌方佣兵。</summary>
        public bool isHeroFigure;
    }

    /// <summary>
    /// 战力倒推出可生成实体的战斗阵容（玩家形象+佣兵+技能档+装备品质），seed 确定性——
    /// 同一机器人每次打阵容一致，与详情弹窗 <see cref="BuildBotLoadout"/> 同真源（主人拍板「详情看到的=打起来遇到的」）。
    /// 【2026-10-31 主人拍板】阵容 = 玩家形象（第 0 位，视觉 = <see cref="HeroFigurePrefab"/>，
    /// 属性/技能按模板职业佣兵查表）+ 模板佣兵（<see cref="BotTeamTemplates"/> 按 seed 掷一个）；
    /// 人数档按<b>展示战力</b>（bot.power，与详情弹窗同口径 → 阀门只动数值不动阵容），
    /// 等级/星级按<b>战斗战力</b>反推。
    /// <paramref name="battlePower"/> = 战斗战力（唯一传入方 ArenaEnemySpawner，取 <see cref="GetBotBattlePower"/>；
    /// ≤0 = 不缩放，直接用 bot.power）。放水/加压锚玩家抽奖战力 → 敌方数值低于/高于玩家当前构筑。
    /// ⚠ 与 BuildBotLoadout 逐行同源（同 seed、模板掷点各消耗一次 rng.Next，其余掷点顺序一致），改动必须两边同步。
    /// 映射不到的 AssetId 跳过并 LogError 不静默（铁律 14）。
    /// <paramref name="figureOutfit"/> 非空 = 顺带回填「玩家形象」的护甲外观清单（每部位一件、品质随战斗战力），
    /// 供 <see cref="EnemyFigureOutfit"/> 给 wanjia 白模穿装备（2026-10-31 主人报「敌人一个什么都没穿」）。
    /// <paramref name="easeValve"/> = 本场走「必赢门」（新手必赢/连输保底/低分保底，见
    /// <see cref="GetValvePowerMultiplier"/>）：等级/星级再压一道上限（Lv2 / ★1）——
    /// 2026-10-31 主人报「测试的时候总是输」，实测放水档仍是 Lv1★2 打不过，必赢门得真的能赢。
    /// </summary>
    public static List<BotSquadEntry> BuildBotBattleSquad(ArenaBotEntry bot, int battlePower = 0,
        List<EnemyFigureOutfit.Piece> figureOutfit = null, bool easeValve = false)
    {
        var squad = new List<BotSquadEntry>();
        if (bot == null) return squad;
        int displayPower = bot.power > 0 ? bot.power : (int)PowerBottom;
        if (battlePower <= 0) battlePower = displayPower;   // 不传 = 无阀门，按榜位战力原样
        var rng = new System.Random(bot.seed);

        // 模板掷点（与 BuildBotLoadout 同序同耗）
        int tplIdx = rng.Next(BotTeamTemplates.Length);
        var tpl = BotTeamTemplates[tplIdx];

        // ── 玩家形象（三职业之一）+ 佣兵：佣兵按<b>展示战力</b>选稀有度档（2026-10-31 主人拍板
        //    「前期普通佣兵挑 1~2 个 + 三职业之一；中期稀有和普通；后期传奇和稀有」），
        //    强度按战斗战力反推（DeriveUnitLevelStar，lv×70+★×110 ≈ 预算）──
        var mercIds = PickMercAssetIds(rng, displayPower, tpl.heroAssetId);
        int unitCount = 1 + mercIds.Count;
        for (int i = 0; i < unitCount; i++)
        {
            DeriveUnitLevelStar(battlePower / (float)unitCount, out int level, out int star);
            // 必赢门再压一道：等级 ≤2、星级 ★1（放水档原样会算出 Lv1★2，实测仍打不过，见方法注释）
            if (easeValve)
            {
                level = Mathf.Min(level, 2);
                star = 1;
            }
            string assetId = i == 0 ? tpl.heroAssetId : mercIds[i - 1];
            if (!MercRosterDefs.TryGetByAssetId(assetId, out var def) || string.IsNullOrEmpty(def.AssetId))
            {
                // 模板表配错（AssetId 不在花名册）：报出来不静默（铁律 14）；英雄位缺失直接断言级别报错
                Debug.LogError($"[Arena] 机器人阵容模板「{tpl.name}」第 {i} 位 AssetId={assetId} 在 MercRosterDefs 查不到，该单位跳过");
                continue;
            }
            squad.Add(new BotSquadEntry
            {
                mercId = def.AssetId,
                hireId = def.HireId,
                level = level,
                star = star,
                isHeroFigure = i == 0,
                // 技能档/装备品质与 BuildBotLoadout 的展示文案同源（下面技能/装备段的掷点也保持同序）
                skillTier = null,
                equipQuality = null,
            });
        }

        // ── 技能：数量随展示战力，稀有度按档（2026-10-31 主人拍板「技能也按稀有度来」：
        //    前期普通 / 中期 稀有+普通 / 后期 传奇+稀有）。掷点顺序与 BuildBotLoadout 完全一致 ──
        int skillCount = displayPower < 1500 ? rng.Next(0, 2) : displayPower < 6000 ? rng.Next(1, 3) : rng.Next(2, 4);
        var skillTiers = new List<string>();
        for (int i = 0; i < skillCount; i++)
        {
            int star = rng.Next(1, 4);   // 星级仍掷（展示用，两边同耗）
            var rar = SkillRarityFor(displayPower, i);
            skillTiers.Add($"{RarityName(rar)}技能 · {star}星");
        }

        // ── 装备：1~6 件，部位不重复，品质按档（同上：前期普通 / 中期 稀有+普通 / 后期 传奇+稀有）──
        int equipCount = displayPower < 800 ? rng.Next(1, 3) : displayPower < 3000 ? rng.Next(2, 4)
                       : displayPower < 12000 ? rng.Next(3, 6) : rng.Next(4, 7);
        var slots = new List<KeyValuePair<EquipSlotType, string>>
        {
            new KeyValuePair<EquipSlotType, string>(EquipSlotType.MainHand, "武器"),
            new KeyValuePair<EquipSlotType, string>(EquipSlotType.OffHand,  "副手"),
            new KeyValuePair<EquipSlotType, string>(EquipSlotType.Head,     "头盔"),
            new KeyValuePair<EquipSlotType, string>(EquipSlotType.Chest,    "铠甲"),
            new KeyValuePair<EquipSlotType, string>(EquipSlotType.Hands,    "护腕"),
            new KeyValuePair<EquipSlotType, string>(EquipSlotType.Feet,     "靴子"),
        };
        for (int i = slots.Count - 1; i > 0; i--)   // 洗牌取前 N → 部位不重复
        {
            int j = rng.Next(i + 1);
            var t = slots[i]; slots[i] = slots[j]; slots[j] = t;
        }
        var equipTiers = new List<string>();
        var rolledEquips = new List<EnemyFigureOutfit.Piece>();   // 部位+品质（外观装配用，与展示文案同源）
        for (int i = 0; i < equipCount && i < slots.Count; i++)
        {
            var rar = EquipRarityFor(displayPower, i);
            equipTiers.Add($"{RarityName(rar)}{slots[i].Value}");
            rolledEquips.Add(new EnemyFigureOutfit.Piece { slot = slots[i].Key, rarity = rar });
        }

        // 玩家形象护甲外观（2026-10-31 主人拍板「基础装备 + 再配上其他装备」）：
        // 头/身/手/脚/披风五件保底各穿一件（品质同样按战力档），掷点里该部位品质更高就用掷点品质。
        if (figureOutfit != null) BuildFigureOutfit(displayPower, rolledEquips, figureOutfit);

        // 技能档/装备品质按顺序回填（展示对齐字段：详情弹窗第 N 条技能/装备 = 这里第 N 条）
        for (int i = 0; i < squad.Count; i++)
        {
            var e = squad[i];
            if (i < skillTiers.Count) e.skillTier = skillTiers[i];
            if (i < equipTiers.Count) e.equipQuality = equipTiers[i];
            squad[i] = e;
        }
        return squad;
    }

    /// <summary>玩家形象护甲部位（顺序固定：头 → 身 → 手 → 脚 → 披风）。</summary>
    static readonly EquipSlotType[] FigureArmorSlots =
    {
        EquipSlotType.Head, EquipSlotType.Chest, EquipSlotType.Hands,
        EquipSlotType.Feet, EquipSlotType.Cape,
    };

    /// <summary>
    /// 「玩家形象」护甲外观清单（2026-10-31 主人拍板「三个职业随机一个基础装备，再配上其他的装备、
    /// 技能和佣兵，然后计算战力」）：五个部位保底各一件（基础套，品质按<b>展示战力</b>档位，
    /// 与佣兵/技能/装备同一套档位），掷点里该部位品质更高就用掷点品质（其他装备叠加）。
    /// 只产外观清单，不参与属性计算（属性真源仍是战力 → 等级/星级，见 DeriveUnitLevelStar）。
    /// </summary>
    static void BuildFigureOutfit(int power, List<EnemyFigureOutfit.Piece> rolled,
        List<EnemyFigureOutfit.Piece> dst)
    {
        dst.Clear();
        for (int i = 0; i < FigureArmorSlots.Length; i++)
        {
            var slot = FigureArmorSlots[i];
            var rarity = EquipRarityFor(power, i);
            if (rolled != null)
            {
                for (int r = 0; r < rolled.Count; r++)
                    if (rolled[r].slot == slot && rolled[r].rarity > rarity) rarity = rolled[r].rarity;
            }
            dst.Add(new EnemyFigureOutfit.Piece { slot = slot, rarity = rarity });
        }
    }
}
