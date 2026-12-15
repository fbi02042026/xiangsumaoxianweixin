using System.Collections.Generic;
using UnityEngine;
using MercJobKind = MercRosterDefs.MercJobKind;

/// <summary>
/// 酒馆招募：从佣兵形象池抽 3 个候选项；技能按 H 表与稀有度绑定。
/// </summary>
public static class MercenaryOfferGenerator
{
    public const int OfferCount = 3;

    static readonly string[] NamePool =
    {
        "阿雷", "薇拉", "石盾", "迅羽", "灰烬", "露娜", "铁腕", "影刺",
        "凯恩", "茉拉", "雷恩", "希雅", "布鲁", "诺拉", "达克", "艾琳",
        "霍克", "莉娜", "加仑", "苏尔", "米娅", "托尔", "茜茜", "沃克"
    };

    public static string SkillDisplayName(string skillId)
    {
        if (string.IsNullOrEmpty(skillId)) return "—";
        if (MercSkillTable.TryGet(skillId, out var row))
            return row.DisplayName;
        var cfg = SkillRegistry.Instance != null ? SkillRegistry.Instance.Get(skillId) : null;
        if (cfg != null && !string.IsNullOrEmpty(cfg.skillName)) return cfg.skillName;
        return skillId;
    }

    public static List<MercenaryData> GenerateOffers()
    {
        // 【2026-10-19 主人拍板】三名候选全部随机（战斗内三选一同款稀有度权重），
        // 卡面稀有度由招募界面按佣兵稀有度实时换卡，与卡位顺序无关。
        //
        // 【2026-10-23 主人拍板】去重口径修正（玩家反馈「三选一出现一样的佣兵」）：
        // 旧签名 = mercId(其实存的是 AssetId)+随机名+等级，**不含 hireId** ——
        //   ① 同一个人只要随机等级不同就能出现两次；
        //   ② 共用立绘的两人（如 H009/H016 同 kuangzhan201）名字还被换成随机假名 → 签名必不相同 → 必定同时刷出。
        // 现改两道闸：同一 hireId 只出一次 + 同一张立绘(AssetId)只出一次。
        var offers = new List<MercenaryData>(OfferCount);
        var usedIdentities = new HashSet<string>();
        var usedAssets = new HashSet<string>();

        for (int i = 0; i < OfferCount; i++)
        {
            MercenaryData offer = null;
            for (int attempt = 0; attempt < 24; attempt++)
            {
                var cand = RollOne();
                string id = IdentityOf(cand);
                string asset = cand != null ? cand.mercId : "";
                if (!usedIdentities.Contains(id) && !usedAssets.Contains(asset))
                {
                    usedIdentities.Add(id);
                    usedAssets.Add(asset);
                    offer = cand;
                    break;
                }
            }
            // 撞满 24 次（池子太小）才放行，此时照旧登记，避免后续再撞同一个
            if (offer == null)
            {
                offer = RollOne();
                usedIdentities.Add(IdentityOf(offer));
                usedAssets.Add(offer != null ? offer.mercId : "");
            }
            EnsureUniqueName(offer, offers);
            offers.Add(offer);
        }
        return offers;
    }

    /// <summary>
    /// 【2026-12-15 主人拍板】第 8 关「免费三选一」专用批次：
    /// 首屏三张<b>不含</b>能与当前队列凑成羁绊的人（逼玩家用掉那一次免费刷新），
    /// 免费刷新后三张<b>必含</b>一位成羁绊佣兵；普通酒馆抽卡完全不受影响。
    /// 队列不足 2 人时无法成配方（SquadBondDefs.Resolve 要 3 个职位），此时退回普通批次。
    /// </summary>
    public static List<MercenaryData> GenerateFreeDrawOffers(IList<string> queueHireIds,
        ICollection<string> ownedHireIds, bool bondGuaranteed)
    {
        if (queueHireIds == null || queueHireIds.Count < 2) return GenerateOffers();

        var jobs = new List<MercJobKind>(SquadBondDefs.RecipeSize);
        for (int i = 0; i < queueHireIds.Count && jobs.Count < SquadBondDefs.RecipeSize; i++)
            jobs.Add(MercRosterDefs.JobKindOf(queueHireIds[i]));

        List<MercenaryData> offers;
        if (bondGuaranteed)
        {
            string pick = PickCandidate(jobs, ownedHireIds, true);
            if (string.IsNullOrEmpty(pick)) return GenerateOffers();
            offers = GenerateOffers();
            var forced = BuildOfferForHireId(pick);
            if (forced == null)
            {
                Debug.LogError("[MercOffer] 免费三选一强制羁绊候选构造失败：" + pick);
                return offers;
            }
            // 同一 hireId / 立绘只留一份，避免两张同人卡
            for (int i = offers.Count - 1; i >= 0; i--)
                if (IdentityOf(offers[i]) == pick || offers[i] != null && offers[i].mercId == forced.mercId)
                    offers.RemoveAt(i);
            offers.Insert(0, forced);
            var filler = GenerateOffers();
            int fi = 0, guard = 0;
            while (offers.Count < OfferCount && filler.Count > 0 && guard++ < 24)
            {
                var extra = filler[fi++ % filler.Count];
                if (IdentityOf(extra) == pick) continue;
                offers.Add(extra);
            }
            if (offers.Count > OfferCount) offers.RemoveRange(OfferCount, offers.Count - OfferCount);
            return offers;
        }

        // 首屏：重掷到三张都不是羁绊候选（最多 12 次；池子太小就照常出，不卡死）
        for (int attempt = 0; attempt < 12; attempt++)
        {
            offers = GenerateOffers();
            bool clean = true;
            for (int i = 0; i < offers.Count; i++)
                if (FormsBond(offers[i] != null ? offers[i].hireId : null, jobs)) { clean = false; break; }
            if (clean) return offers;
        }
        return GenerateOffers();
    }

    static bool FormsBond(string hireId, IList<MercJobKind> jobs)
    {
        if (string.IsNullOrEmpty(hireId) || jobs == null) return false;
        var withCandidate = new List<MercJobKind>(jobs);
        withCandidate.Add(MercRosterDefs.JobKindOf(hireId));
        return SquadBondDefs.Resolve(withCandidate) != SquadBondId.None;
    }

    static string PickCandidate(IList<MercJobKind> jobs, ICollection<string> ownedHireIds, bool wantBond)
    {
        var all = MercRosterDefs.All;
        var picked = new List<string>();
        for (int i = 0; i < all.Count; i++)
        {
            var d = all[i];
            if (string.IsNullOrEmpty(d.HireId)) continue;   // Def 是 struct，不做 null 比较
            if (MercSkillMapping.TavernExcludedHireIds.Contains(d.HireId)) continue;
            if (ownedHireIds != null && ownedHireIds.Contains(d.HireId)) continue;
            if (!MercSkillMapping.TryGetByHireId(d.HireId, out _)) continue;
            if (FormsBond(d.HireId, jobs) != wantBond) continue;
            picked.Add(d.HireId);
        }
        if (picked.Count == 0) return null;
        return picked[Random.Range(0, picked.Count)];
    }

    /// <summary>按指定 hireId 造一张与普通招募同构的候选卡（等级随机 1~10、零星、技能走映射表）。</summary>
    static MercenaryData BuildOfferForHireId(string hireId)
    {
        if (!MercSkillMapping.TryGetByHireId(hireId, out var row)) return null;
        if (!MercRosterDefs.TryGetByHireId(hireId, out var def)) return null;
        string name = CountAssetUsers(def.AssetId) > 1
            ? NamePool[Random.Range(0, NamePool.Length)] : def.Name;
        return new MercenaryData
        {
            mercId = def.AssetId,
            displayName = name,
            nickname = def.Nickname,
            hireId = hireId,
            uid = System.Guid.NewGuid().ToString("N"),
            favorLevel = 1,
            level = Random.Range(1, 11),
            star = 0,
            skillId = row.ActiveSkillId,
            passiveSkillId = row.PassiveSkillId
        };
    }

    /// <summary>候选的唯一身份：优先 hireId（H 编号），兜底路径没有 hireId 时退回 mercId。</summary>
    static string IdentityOf(MercenaryData m)
    {
        if (m == null) return "";
        if (!string.IsNullOrEmpty(m.hireId)) return m.hireId;
        return m.mercId ?? "";
    }

    static void EnsureUniqueName(MercenaryData offer, List<MercenaryData> existing)
    {
        if (offer == null) return;
        bool clash;
        int guard = 0;
        do
        {
            clash = false;
            for (int i = 0; i < existing.Count; i++)
            {
                if (existing[i] != null && existing[i] != offer && existing[i].displayName == offer.displayName)
                {
                    clash = true;
                    offer.displayName = NamePool[Random.Range(0, NamePool.Length)] + Random.Range(1, 99);
                    break;
                }
            }
            guard++;
        } while (clash && guard < 20);
    }

    static MercenaryData RollOne()
    {
        // 【2026-10-17 主人拍板】酒馆三选一改用稀有度概率掷点（初版沿用战斗内权重，现独立调参），不再按星级 1-5 均匀掷。
        // 【2026-10-19 主人拍板】传奇压到 0.5%，省下的加回普通：普通 66.5% / 稀有 33% / 传奇 0.5%。
        // 【2026-10-22 主人拍板 T13】招募零星：删 RarityToStar 掷点与 star>=4 的 level 补偿——
        // 佣兵获得时零星（MercStarDefs.MaxOutStar 体系管升星），招募实例 star 一律 0；
        // 稀有度概率口径（66.5/33/0.5）不动，卡面稀有度由 def.Rarity / MercHireSession.OfferRarity 解析。
        var rarity = RollRarityByBattleWeight();
        if (!MercSkillMapping.TryPickHireId(rarity, out var mapRow))
            return RollFallback();

        if (!MercRosterDefs.TryGetByHireId(mapRow.HireId, out var def))
            return RollFallback();

        // 【2026-11-26 主人拍板·彻底隔离】酒馆招募属战斗外：等级仍按原来的随机 1~10 摇，
        // 与战斗内等级（MercLevelSystem）完全无关，互不写入、互不读取。
        int level = Random.Range(1, 11);

        string name = def.Name;
        if (CountAssetUsers(def.AssetId) > 1)
            name = NamePool[Random.Range(0, NamePool.Length)];

        return new MercenaryData
        {
            mercId = def.AssetId,
            displayName = name,
            nickname = def.Nickname,
            hireId = mapRow.HireId,
            uid = System.Guid.NewGuid().ToString("N"),
            favorLevel = 1,
            level = level,
            star = 0,   // 【2026-10-22 主人拍板 T13】获得时零星
            skillId = mapRow.ActiveSkillId,
            passiveSkillId = mapRow.PassiveSkillId
        };
    }

    /// <summary>酒馆三选一稀有度权重：普通 133 / 稀有 66 / 传奇 1（总和 200 = 66.5% / 33% / 0.5%）。</summary>
    // —— 稀有度掷点权重（2026-10-19 主人拍板：传奇 5% → 0.5%，省下的加回普通；总和提 200 才能表示 0.5%）——
    // 公示弹窗（MercenaryRecruitPopupUI.ShowRecruitOdds）引用这组常量，改这里公示数字自动跟
    public const int RollTotal = 200;
    public const int CommonWeight = 133;
    public const int RareWeight = 66;
    public const int LegendaryWeight = 1;

    static MercRosterDefs.MercRarity RollRarityByBattleWeight()
    {
        int roll = Random.Range(0, RollTotal);
        if (roll < CommonWeight) return MercRosterDefs.MercRarity.Common;
        if (roll < CommonWeight + RareWeight) return MercRosterDefs.MercRarity.Rare;
        return MercRosterDefs.MercRarity.Legendary;
    }

    static int CountAssetUsers(string assetId)
    {
        int hits = 0;
        var all = MercRosterDefs.All;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].AssetId == assetId) hits++;
        }
        return hits;
    }

    static MercenaryData RollFallback()
    {
        var pool = GetVisualPool();
        string mercId = pool[Random.Range(0, pool.Count)];
        MercSkillMapping.GetDefaultSkills(mercId, out string active, out string passive);
        string hireId = MercRosterDefs.ResolveHireId(mercId);
        return new MercenaryData
        {
            mercId = mercId,
            hireId = hireId,
            displayName = NamePool[Random.Range(0, NamePool.Length)],
            uid = System.Guid.NewGuid().ToString("N"),
            favorLevel = 1,
            level = Random.Range(1, 11),
            star = 0,   // 【2026-10-22 主人拍板 T13】获得时零星
            skillId = active,
            passiveSkillId = passive
        };
    }

    static List<string> GetVisualPool()
    {
        var result = new List<string>();
        var mm = MercenaryManager.Instance;
        if (mm != null)
        {
            var hireable = mm.GetHireableMercIds();
            if (hireable != null)
            {
                for (int i = 0; i < hireable.Count; i++)
                {
                    if (!string.IsNullOrEmpty(hireable[i]))
                        result.Add(hireable[i]);
                }
            }
        }
        if (result.Count == 0)
        {
            result.AddRange(new[]
            {
                "dunbing101", "gongshou101", "kuangzhan101", "naima101", "fashi101",
                "dunbing102", "kuangzhan102", "naima102", "zhongzhan101", "zhongzhan201"
            });
        }
        return result;
    }

    public static string FormatCard(MercenaryData m)
    {
        if (m == null) return "空";
        string job = MercenaryManager.Instance != null
            ? MercenaryManager.Instance.GetJobName(m.mercId)
            : m.mercId;
        string stars = new string('★', Mathf.Clamp(m.star, 1, 5));
        string active = SkillDisplayName(m.skillId);
        string passive = SkillDisplayName(m.passiveSkillId);
        return $"{m.displayName}\n{job}\nLv{Mathf.Max(1, m.level)}  {stars}\n主动：{active}\n被动：{passive}";
    }

    public static string FormatRosterLine(MercenaryData m, bool deploy)
    {
        if (m == null) return "";
        string name = string.IsNullOrEmpty(m.displayName) ? m.mercId : m.displayName;
        string job = MercenaryManager.Instance != null
            ? MercenaryManager.Instance.GetJobName(m.mercId)
            : m.mercId;
        string stars = new string('★', Mathf.Clamp(m.star < 1 ? 1 : m.star, 1, 5));
        string active = SkillDisplayName(m.skillId);
        string passive = SkillDisplayName(m.passiveSkillId);
        return $"  {(deploy ? "★出战" : "·待命")} {name}（{job}） Lv{Mathf.Max(1, m.level)} {stars} [主:{active} 被:{passive}]";
    }
}
