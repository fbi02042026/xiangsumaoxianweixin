using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 一次史莱姆农场抽奖的现场（付款成功 → 压扁期间的有效数据）。
/// 十连：12 只普通 + 1~2 只特殊（稀有 / 史诗）；带宝箱的史莱姆恰好 10 只（特殊必有，普通随机），
/// 压扁时飘「宝箱 +1」，最终奖励恒 10 件。
/// </summary>
public class TownDrawSession
{
    public bool IsTen;
    public bool IsFree;
    public int Cost;
    /// <summary>本次是否命中 100 抽史诗保底（单抽时据此处走史诗奖池）。</summary>
    public bool PityLegend;
    /// <summary>【2026-12-31 主人拍板】本场是否处于「史诗史莱姆王在场」的好货预告状态（王出现后 10 抽内高概率出史诗，
    /// 抽到史诗后王消失；不再要求抽中王）。</summary>
    public bool KingBonus;
    public readonly List<TownDrawDefs.SlimeColor> Slimes = new List<TownDrawDefs.SlimeColor>();
    /// <summary>每只史莱姆是否已被压扁（自动压扁 / 玩家手动点扁都记这里，不重复计）。</summary>
    public readonly List<bool> Squashed = new List<bool>();
    /// <summary>每只史莱姆被压扁时是否飘「宝箱 +1」（十连：特殊必有、普通随机，总数恒 TenRewardCount；单抽恒 false）。</summary>
    public readonly List<bool> HasChest = new List<bool>();
    /// <summary>【2026-12-23 全屏视频】预掷缓存：视频要先按「普通 / 史诗」选片，故开抽后立即 Resolve 一次并缓存，
    /// 之后视频播完发奖 / 中途关窗结算都复用同一份，避免二次掷奖导致选片与实际奖励不一致。</summary>
    public List<TownDrawPrize> PreRolledPrizes;

    public int Total => Slimes.Count;

    public int ChestCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < HasChest.Count; i++) if (HasChest[i]) n++;
            return n;
        }
    }

    public int SpecialCount => CountColor(TownDrawDefs.SlimeColor.Rare) + CountColor(TownDrawDefs.SlimeColor.Legend);

    public int SquashedCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Squashed.Count; i++) if (Squashed[i]) n++;
            return n;
        }
    }

    public bool AllSquashed => Total > 0 && SquashedCount >= Total;

    public int CountColor(TownDrawDefs.SlimeColor c)
    {
        int n = 0;
        for (int i = 0; i < Slimes.Count; i++) if (Slimes[i] == c) n++;
        return n;
    }

    public bool HasRareOrBetter
    {
        get
        {
            for (int i = 0; i < Slimes.Count; i++)
                if (Slimes[i] != TownDrawDefs.SlimeColor.Normal) return true;
            return false;
        }
    }

    /// <summary>标记第 index 只被压扁；重复压返回 false。</summary>
    public bool MarkSquashed(int index)
    {
        if (index < 0 || index >= Squashed.Count || Squashed[index]) return false;
        Squashed[index] = true;
        return true;
    }
}

/// <summary>一份已掷出但尚未发放的奖品。</summary>
public class TownDrawPrize
{
    public TownDrawDefs.PrizeKind Kind;
    public EquipInstance Equip;
    public string SkillId;
    public string SkillName;
    public string ItemId;
    public string ItemName;
    public int Amount;
    /// <summary>品质档（0 普通 / 1 稀有 / 2 史诗 / 3 传说）。</summary>
    public int Tier;
    public string RarityLabel;
    public string Detail;
    public string Note;

    public string Title
    {
        get
        {
            if (Kind == TownDrawDefs.PrizeKind.Equip) return Equip != null ? Equip.equipName : "装备";
            if (Kind == TownDrawDefs.PrizeKind.Skill) return string.IsNullOrEmpty(SkillName) ? "技能" : SkillName;
            if (Kind == TownDrawDefs.PrizeKind.Item) return string.IsNullOrEmpty(ItemName) ? "道具" : ItemName;
            if (Kind == TownDrawDefs.PrizeKind.Gold) return "金币";
            if (Kind == TownDrawDefs.PrizeKind.EnchantStone) return "洗练石";
            return "钻石";
        }
    }

    public string KindLabel
    {
        get
        {
            if (Kind == TownDrawDefs.PrizeKind.Equip) return "装备 · 已放入随身仓库";
            if (Kind == TownDrawDefs.PrizeKind.Skill) return "技能 · 已解锁";
            if (Kind == TownDrawDefs.PrizeKind.Item) return "道具 · 已放入随身仓库";
            if (Kind == TownDrawDefs.PrizeKind.Gold) return "金币";
            if (Kind == TownDrawDefs.PrizeKind.EnchantStone) return "洗练石 · 已存入钱包";
            return "钻石";
        }
    }
}

/// <summary>
/// 局外史莱姆农场抽奖的付款 / 掷奖 / 发放唯一出口。
/// <para>铁律：钻石扣费走 <see cref="ResourceWallet.TrySpendDiamond"/>（2026-12-31 起抽奖按钻石 + 广告）；装备发放走
/// <see cref="ItemGrantSystem.GrantEquipInstance"/>（永久仓库，2026-12-24 起进随身仓库不自动穿戴，玩家点它决定装上/替换）；技能走
/// <see cref="PlayerSkillDefs.Unlock"/>；道具走 <see cref="ItemGrantSystem.GrantItem"/>；
/// 金币钻石走 <see cref="ResourceWallet.Add"/>。不碰 SlotCoin。</para>
/// </summary>
public static class TownDrawSystem
{
    // ============================================================
    // 开场（扣钱 + 生成史莱姆 + 推进十连保底计数）
    // ============================================================

    /// <summary>
    /// 开一场抽奖。扣款成功才生成史莱姆；余额不足返回 false 且不生成。
    /// 【2026-12-31】扣款改钻石（单抽 50 / 十连 450）；freeSingle=true（每日首抽免费 / 看广告抽）不扣费、仍走普通单抽奖池并计保底。
    /// 单抽：1 只普通史莱姆（命中 100 抽保底时为史诗）。
    /// 十连：12 只普通 + 保底 1 只特殊（命中 100 抽史诗保底为史诗，否则稀有）+ 概率额外 1 只特殊，
    /// 带宝箱的恰好 10 只（特殊必有、普通随机）→ 最终奖励恒 10 件。
    /// <para>【2026-12-27】preview 非空时（十连预检已掷好整场）直接复用，不再二次掷奖——预检 / 选片 / 发奖同一份。</para>
    /// <para>【2026-12-31 主人拍板】史莱姆王改为「好货预告」：王在场即 KingBonus=true（不再需要抽中王），
    /// 本场抽完按抽数扣减预告窗口 townDrawKingPullsLeft；抽到史诗及以上或窗口用完时王消失（见 ApplyKingResult）。</para>
    /// </summary>
    public static bool TryBegin(bool ten, out TownDrawSession session, TownDrawSession preview = null, bool freeSingle = false)
    {
        session = null;
        int cost = ten ? TownDrawDefs.TenCostDiamond : TownDrawDefs.SingleCostDiamond;
        // 【2026-12-31 主人拍板】抽奖改按钻石 + 广告：每日首抽免费 / 看广告抽传 freeSingle=true 不扣费；
        // 钻石扣费走唯一出口 TrySpendDiamond（UI 层先经 DiamondSpendGate 二次确认）。
        if (freeSingle) cost = 0;
        if (cost > 0 && !ResourceWallet.TrySpendDiamond(cost, ten ? "史莱姆农场十连" : "史莱姆农场单抽", true, true))
            return false;

        var data = SaveSystem.Instance?.Data;
        int pulls = ten ? TownDrawDefs.TenRewardCount : 1;   // 单抽 +1 / 十连 +10 都计数
        int pity = data != null ? data.townDrawPityPulls : 0;
        bool pityLegend = pity + pulls >= TownDrawDefs.PityLegendPulls;

        if (preview != null && preview.IsTen == ten)
        {
            // 预检结果直接转正（PreRolledPrizes 已带好）；选片 / 发奖与预检同一份奖励
            session = preview;
            session.Cost = cost;
            session.PityLegend = pityLegend;
        }
        else
        {
            bool kingBonus = data != null && data.townDrawKingActive;
            session = new TownDrawSession { IsTen = ten, Cost = cost, PityLegend = pityLegend, KingBonus = kingBonus };
            if (ten)
            {
                RollTenSlimes(session, pityLegend, kingBonus);
            }
            else
            {
                // 单抽命中保底抽数时，也让这只史莱姆按史诗档结算（否则普通档）
                session.Slimes.Add(pityLegend ? TownDrawDefs.SlimeColor.Legend : TownDrawDefs.SlimeColor.Normal);
                session.Squashed.Add(false);
                session.HasChest.Add(false);
            }
        }

        // 推进计数（单抽 +1 / 十连 +10）：历史累计永不清零；保底计数出史诗清零。
        // 【2026-12-31】王在场时扣减「好货预告」窗口抽数（王是否消失由 Resolve → ApplyKingResult 按实际奖品判定）。
        if (data != null)
        {
            data.townDrawTotalPulls += pulls;
            bool hasLegend = session.CountColor(TownDrawDefs.SlimeColor.Legend) > 0;
            data.townDrawPityPulls = hasLegend ? 0 : Mathf.Min(pity + pulls, TownDrawDefs.PityLegendPulls - 1);
            if (data.townDrawKingActive && data.townDrawKingPullsLeft > 0)
                data.townDrawKingPullsLeft = Mathf.Max(0, data.townDrawKingPullsLeft - pulls);
            SaveSystem.Instance?.Save();
        }

        Debug.Log("[TownDraw] 开场 " + (ten ? "十连" : "单抽") + (session.KingBonus ? "（史莱姆王预告中）" : "") + "，扣钻石 " + cost
                  + (freeSingle ? "（免费/广告抽）" : "")
                  + "，史莱姆 " + session.Total + " 只（稀有" + session.CountColor(TownDrawDefs.SlimeColor.Rare)
                  + " 史诗" + session.CountColor(TownDrawDefs.SlimeColor.Legend) + "，宝箱 " + session.ChestCount + " 个），"
                  + "保底计数 " + (data != null ? data.townDrawPityPulls : 0) + "/" + TownDrawDefs.PityLegendPulls
                  + "，累计 " + (data != null ? data.townDrawTotalPulls : 0) + "，余额 "
                  + ResourceWallet.Get(SaveSystem.Instance?.Data, ResourceWallet.ResourceType.Diamond));
        return true;
    }

    /// <summary>
    /// 【2026-12-24 主人拍板「背包空间不足 10 连要提示」】十连容量预检（扣钱前调用，不扣钱、不推进计数、不落盘）。
    /// 按同一套掷奖分布预掷一次，算出装备占格 + 道具种类占格与随身仓库剩余格比较；
    /// 不足时由调用方提示并阻止开抽（装备永不丢：放不下的仍留在池里，可在装备栏/下局注入使用）。
    /// <para>【2026-12-27】previewSession 输出整场预掷结果（含 PreRolledPrizes / KingBonus），TryBegin 直接复用，杜绝二次掷奖。</para>
    /// <para>【2026-12-31】王在场即按好货预告加成预掷（不要求抽中王）；预检阶段不改王状态（Resolve 传 applyKing=false）。</para>
    /// </summary>
    public static bool PreviewTen(out List<TownDrawPrize> prizes, out int needCells, out int freeCells, out TownDrawSession previewSession)
    {
        var data = SaveSystem.Instance?.Data;
        int pity = data != null ? data.townDrawPityPulls : 0;
        bool pityLegend = pity + TownDrawDefs.TenRewardCount >= TownDrawDefs.PityLegendPulls;
        bool kingBonus = data != null && data.townDrawKingActive;
        var tmp = new TownDrawSession { IsTen = true, PityLegend = pityLegend, KingBonus = kingBonus };
        RollTenSlimes(tmp, pityLegend, kingBonus);
        prizes = Resolve(tmp, false);
        tmp.PreRolledPrizes = prizes;
        previewSession = tmp;

        needCells = 0;
        var itemKinds = new HashSet<string>();
        for (int i = 0; i < prizes.Count; i++)
        {
            var p = prizes[i];
            if (p == null) continue;
            if (p.Kind == TownDrawDefs.PrizeKind.Equip && p.Equip != null)
            {
                // 【2026-12-24 主人拍板】装备统一 1×1，十连容量预检按每件 1 格
                needCells += 1;
            }
            else if (p.Kind == TownDrawDefs.PrizeKind.Item && !string.IsNullOrEmpty(p.ItemId))
            {
                itemKinds.Add(p.ItemId);   // 同类道具展示位叠加（每格99），按种类估算
            }
        }
        needCells += itemKinds.Count;
        freeCells = HeroVaultSystem.FreeCells();
        return needCells <= freeCells;
    }

    /// <summary>
    /// 【2026-12-20 史莱姆农场诱饵经营】农场免费单抽：不扣金币，
    /// 走精简池（装备 / 道具，**无金币钻石档**——防免费抽通胀）。
    /// <para>【2026-12-24 主人拍板「每天1次免费抽也计数保底」】免费抽 +1 推进保底 / 历史累计，
    /// 与单抽同口径：命中 <see cref="TownDrawDefs.PityLegendPulls"/> 抽时这只按史诗档结算、出史诗清零保底计数。</para>
    /// <para>baitId 非空时按该诱饵的品质概率掷出这只史莱姆的颜色（紫 / 金概率见 FarmBaitDefs）；null = 纯普通。</para>
    /// </summary>
    public static bool TryBeginFree(string baitId, out TownDrawSession session)
    {
        var data = SaveSystem.Instance?.Data;
        int pity = data != null ? data.townDrawPityPulls : 0;
        bool pityLegend = pity + 1 >= TownDrawDefs.PityLegendPulls;

        session = new TownDrawSession { IsTen = false, IsFree = true, Cost = 0, PityLegend = pityLegend };
        session.Slimes.Add(pityLegend ? TownDrawDefs.SlimeColor.Legend : RollFreeSlimeColor(baitId));
        session.Squashed.Add(false);
        session.HasChest.Add(false);

        // 免费抽 +1 计入保底与历史累计（单抽 +1 / 十连 +10 / 免费抽 +1 统一口径，出史诗清零）
        if (data != null)
        {
            data.townDrawTotalPulls += 1;
            data.townDrawPityPulls = pityLegend ? 0 : Mathf.Min(pity + 1, TownDrawDefs.PityLegendPulls - 1);
            SaveSystem.Instance?.Save();
        }
        Debug.Log("[TownDraw] 农场免费单抽（精简池，不扣金币）" + (pityLegend ? "（史诗保底）" : "")
                  + "，保底计数 " + (data != null ? data.townDrawPityPulls : 0) + "/" + TownDrawDefs.PityLegendPulls);
        return true;
    }

    /// <summary>按诱饵品质概率掷免费单抽的史莱姆颜色（普通 / 紫 / 金）。</summary>
    static TownDrawDefs.SlimeColor RollFreeSlimeColor(string baitId)
    {
        var bait = string.IsNullOrEmpty(baitId) ? null : FarmBaitDefs.Find(baitId);
        if (bait == null) return TownDrawDefs.SlimeColor.Normal;
        float r = Random.value;
        if (r < bait.Value.legendRate) return TownDrawDefs.SlimeColor.Legend;
        if (r < bait.Value.legendRate + bait.Value.rareRate) return TownDrawDefs.SlimeColor.Rare;
        return TownDrawDefs.SlimeColor.Normal;
    }

    /// <summary>
    /// 十连生成史莱姆：
    /// ① 固定 12 只普通（>10，保证普通足够凑满 10 个宝箱）；
    /// ② 保底 1 只特殊：命中 100 抽史诗保底（pityLegend）必为史诗；抽中史莱姆王（kingBonus）时 80% 变史诗（否则稀有）；
    /// ③ 概率额外再多 1 只特殊（普通 35% / 王加成 60%；其中史诗 普通 30% / 王加成 50%，否则稀有）；
    /// ④ 普通里随机挑 (10 - 特殊数) 只带宝箱 → 宝箱总数恒 10；
    /// ⑤ 计数推进在 TryBegin 统一处理；最后打乱排列，特殊史莱姆不固定站最后。
    /// </summary>
    static void RollTenSlimes(TownDrawSession s, bool pityLegend, bool kingBonus = false)
    {
        int normal = TownDrawDefs.TenNormalCount;

        for (int i = 0; i < normal; i++)
        {
            s.Slimes.Add(TownDrawDefs.SlimeColor.Normal);
            s.Squashed.Add(false);
            s.HasChest.Add(false);
        }

        // ② 保底 1 只特殊（100 抽保底必史诗；王在场预告时高概率史诗，非必出）
        bool guaranteeLegend = pityLegend || (kingBonus && Random.value < TownDrawDefs.KingGuaranteeLegendChance);
        s.Slimes.Add(guaranteeLegend ? TownDrawDefs.SlimeColor.Legend : TownDrawDefs.SlimeColor.Rare);
        s.Squashed.Add(false);
        s.HasChest.Add(true);
        if (pityLegend)
            Debug.Log("[TownDraw] 史诗保底触发（累计抽数达 " + TownDrawDefs.PityLegendPulls + "）");

        // ③ 额外特殊（0 / 1 只）：王在场预告时概率与史诗率提升
        float extraChance = kingBonus ? TownDrawDefs.KingExtraSpecialChance : TownDrawDefs.TenExtraSpecialChance;
        float extraLegendChance = kingBonus ? TownDrawDefs.KingExtraLegendChance : TownDrawDefs.TenExtraLegendChance;
        if (Random.value < extraChance)
        {
            bool extraLegend = Random.value < extraLegendChance;
            s.Slimes.Add(extraLegend ? TownDrawDefs.SlimeColor.Legend : TownDrawDefs.SlimeColor.Rare);
            s.Squashed.Add(false);
            s.HasChest.Add(true);
        }

        // ④ 普通史莱姆里随机挑 (10 - 特殊数) 只带宝箱 → 宝箱总数恒为 10
        int special = s.SpecialCount;
        int needChests = Mathf.Max(0, TownDrawDefs.TenRewardCount - special);
        var normalIdx = new List<int>();
        for (int i = 0; i < normal; i++) normalIdx.Add(i);
        for (int i = normalIdx.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            int tmp = normalIdx[i]; normalIdx[i] = normalIdx[j]; normalIdx[j] = tmp;
        }
        for (int i = 0; i < needChests && i < normalIdx.Count; i++)
            s.HasChest[normalIdx[i]] = true;

        // ⑤ 保底 / 累计计数已在 TryBegin 统一推进（单抽 +1 / 十连 +10）

        // 打乱排列（颜色 / 压扁 / 宝箱 三个列表同步交换）
        for (int i = s.Slimes.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            if (j == i) continue;
            var c = s.Slimes[i]; s.Slimes[i] = s.Slimes[j]; s.Slimes[j] = c;
            bool q = s.Squashed[i]; s.Squashed[i] = s.Squashed[j]; s.Squashed[j] = q;
            bool ch = s.HasChest[i]; s.HasChest[i] = s.HasChest[j]; s.HasChest[j] = ch;
        }
    }

    // ============================================================
    // 结算（十连：特殊按品质给 + 普通池补足到 10 件；单抽：1 件普通）
    // ============================================================

    /// <summary>
    /// 全部压扁后结算。
    /// 单抽：1 份普通奖（不涉及宝箱 / 凑数）。
    /// 十连：每只特殊史莱姆按品质给 1 份（稀有→稀有+；史诗→传说），其余用普通池补足到
    /// <see cref="TownDrawDefs.TenRewardCount"/> 件（= 宝箱 +1 总数），最后打乱展示顺序。
    /// </summary>
    public static List<TownDrawPrize> Resolve(TownDrawSession s, bool applyKing = true)
    {
        var prizes = new List<TownDrawPrize>();
        if (s == null) return prizes;
        // 全屏视频模式下开抽时已预掷并缓存，直接复用，保证选片与实际发放同一份奖励。
        if (s.PreRolledPrizes != null)
        {
            if (applyKing) ApplyKingResult(s.PreRolledPrizes);
            return s.PreRolledPrizes;
        }

        if (!s.IsTen)
        {
            TownDrawPrize single;
            if (s.PityLegend) single = RollHigh(true);
            else if (s.IsFree) single = RollFreePrize();
            else if (s.KingBonus)
            {
                // 【2026-12-31】史莱姆王在场（好货预告）：单抽每抽有 KingSingleGoodChance 概率走史诗档奖池（Tier≥2），否则正常池
                single = Random.value < TownDrawDefs.KingSingleGoodChance ? RollHigh(true) : RollNormal();
            }
            else single = s.Slimes.Count > 0 && s.Slimes[0] == TownDrawDefs.SlimeColor.Legend ? RollHigh(true) : RollNormal();
            prizes.Add(single);
            Debug.Log("[TownDraw] 结算：" + (s.IsFree ? "农场免费单抽" : "单抽") + (s.PityLegend ? "（史诗保底）" : "")
                      + (s.KingBonus ? "（史莱姆王预告中）" : "") + " → " + prizes.Count + " 件奖励");
            if (applyKing) ApplyKingResult(prizes);
            return prizes;
        }

        for (int i = 0; i < s.Slimes.Count; i++)
        {
            if (s.Slimes[i] == TownDrawDefs.SlimeColor.Legend) prizes.Add(RollHigh(true));
            else if (s.Slimes[i] == TownDrawDefs.SlimeColor.Rare) prizes.Add(RollHigh(false));
        }
        int normalRewards = Mathf.Max(0, TownDrawDefs.TenRewardCount - prizes.Count);
        for (int i = 0; i < normalRewards; i++) prizes.Add(RollNormal());

        for (int i = prizes.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            if (j == i) continue;
            var tmp = prizes[i]; prizes[i] = prizes[j]; prizes[j] = tmp;
        }

        Debug.Log("[TownDraw] 结算：十连 " + s.Total + " 只史莱姆（稀有 "
                  + s.CountColor(TownDrawDefs.SlimeColor.Rare) + " / 史诗 "
                  + s.CountColor(TownDrawDefs.SlimeColor.Legend) + "，宝箱 " + s.ChestCount
                  + " 个）→ " + prizes.Count + " 件奖励");
        if (applyKing) ApplyKingResult(prizes);
        return prizes;
    }

    /// <summary>【2026-12-31 主人拍板】史莱姆王好货预告收尾：本场抽到史诗及以上（Tier≥2）→ 王消失；
    /// 预告窗口抽数用完仍未出史诗 → 王也消失（平时不消耗王）。</summary>
    static void ApplyKingResult(List<TownDrawPrize> prizes)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null || !data.townDrawKingActive) return;
        bool gotGood = false;
        if (prizes != null)
        {
            for (int i = 0; i < prizes.Count; i++)
            {
                if (prizes[i] != null && prizes[i].Tier >= 2) { gotGood = true; break; }
            }
        }
        if (!gotGood && data.townDrawKingPullsLeft > 0) return;
        data.townDrawKingActive = false;
        data.townDrawKingPullsLeft = 0;
        SaveSystem.Instance?.Save();
        Debug.Log("[TownDraw] 史莱姆王消失：" + (gotGood ? "本场抽到史诗及以上" : "好货预告窗口抽数用完"));
    }

    /// <summary>把一批奖品全部发放（单一出口）。装备永久进随身仓库、不自动穿戴，由玩家点它决定装上/替换。</summary>
    public static void GrantAll(List<TownDrawPrize> prizes)
    {
        if (prizes == null) return;
        for (int i = 0; i < prizes.Count; i++) Grant(prizes[i]);
    }

    static void Grant(TownDrawPrize p)
    {
        if (p == null) return;
        switch (p.Kind)
        {
            case TownDrawDefs.PrizeKind.Equip:
                if (p.Equip == null) { Debug.LogError("[TownDraw] 装备奖为空，未发放"); return; }
                // 唯一发放入口：写 legacyEquipPool（角色页 / 下局注入同源），永久保留。
                if (ItemGrantSystem.GrantEquipInstance(p.Equip))
                {
                    // 【2026-12-24 显式穿戴体系】新装备进随身仓库、不自动穿戴；刷新角色页装备栏 + 随身仓库格。
                    CharacterEquipBar.RefreshIfBound();
                    CharacterUI.RefreshBagIfOpen();
                    GuildHallUI.RefreshAllHudStatic();
                }
                break;
            case TownDrawDefs.PrizeKind.Skill:
                if (string.IsNullOrEmpty(p.SkillId)) { Debug.LogError("[TownDraw] 技能奖 id 为空，未发放"); return; }
                if (PlayerSkillDefs.Unlock(p.SkillId, SaveSystem.Instance?.Data))
                    SaveSystem.Instance?.Save();
                break;
            case TownDrawDefs.PrizeKind.Item:
                if (string.IsNullOrEmpty(p.ItemId)) { Debug.LogError("[TownDraw] 道具奖 id 为空，未发放"); return; }
                ItemGrantSystem.GrantItem(p.ItemId, p.Amount);
                CharacterUI.RefreshBagIfOpen();
                break;
            case TownDrawDefs.PrizeKind.Gold:
                // 2026-12-31 用户要求「获得钻石不用单独弹toast」：抽奖结果弹窗已逐格展示奖励，
                // 入账不再另弹「获得 XX +N」toast（金币/洗练石同属已展示项，一并静默，口径同 MailSystem.ClaimOne）。
                ResourceWallet.Add(ResourceWallet.ResourceType.Gold, p.Amount, notify: false);
                break;
            case TownDrawDefs.PrizeKind.Diamond:
                ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, p.Amount, notify: false);
                break;
            case TownDrawDefs.PrizeKind.EnchantStone:
                // 【2026-12-27 主人拍板「史莱姆农场抽奖有几率掉」】洗练石是钱包资源，不进随身仓库
                ResourceWallet.Add(ResourceWallet.ResourceType.EnchantStone, p.Amount, notify: false);
                break;
        }
    }

    // ============================================================
    // 掷奖内部
    // ============================================================

    /// <summary>
    /// 【2026-12-20 农场免费单抽；2026-12-23 移除技能】精简池：装备 75 / 消耗道具 25。
    /// **无金币钻石档、无技能档**（防免费抽通胀——金币钻石只走付费抽与局内产出）。
    /// </summary>
    static TownDrawPrize RollFreePrize()
    {
        int r = Random.Range(0, 100);
        if (r < TownDrawDefs.FreeEquipWeight) return MakeEquipPrize(TownDrawDefs.RollEquipRarity(false, false));
        return RollFreeItemPrize();
    }

    /// <summary>
    /// 消耗道具池（普通池 / 免费池共用）：分解材料 3~6（55）/ 遗忘药水 1（20）/ 洗练石 1~2（25）。
    /// 【2026-12-27 主人拍板「史莱姆农场抽奖有几率掉」】洗练石走 PrizeKind.EnchantStone（钱包资源，不进随身仓库）；
    /// 权重常量在 TownDrawDefs，改权重两边同步。
    /// </summary>
    static TownDrawPrize RollFreeItemPrize()
    {
        // 【2026-12-29 主人拍板「按功能开放才会掉落」】洗炼未开放（通关第 10 关前）时道具池不出洗练石，权重并入其余道具
        var saveSys = SaveSystem.Instance;
        int enchantWeight = saveSys != null && FeatureUnlock.RefineOpen(saveSys.Data)
            ? TownDrawDefs.FreeItemEnchantStoneWeight : 0;
        int total = TownDrawDefs.FreeItemDecomposeWeight + TownDrawDefs.FreeItemForgetWeight + enchantWeight;
        int r = Random.Range(0, total);
        if (r < enchantWeight)
        {
            int amount = Random.Range(TownDrawDefs.FreeItemEnchantStoneMin, TownDrawDefs.FreeItemEnchantStoneMax + 1);
            return new TownDrawPrize
            {
                Kind = TownDrawDefs.PrizeKind.EnchantStone,
                Amount = amount,
                Tier = 1,
                RarityLabel = "稀有",
                Detail = "用于装备洗练。",
                Note = "已存入钱包",
            };
        }
        r -= enchantWeight;
        string id = r < TownDrawDefs.FreeItemDecomposeWeight ? "item_mat_decompose" : "item_forget_potion";
        int minAmount = id == "item_mat_decompose" ? 3 : 1;
        int maxAmount = id == "item_mat_decompose" ? 6 : 1;
        var def = ItemDefs.Get(id);
        if (def == null)
        {
            Debug.LogError("[TownDraw] 免费池道具表缺行：" + id + "（转装备兜底）");
            return MakeEquipPrize(TownDrawDefs.RollEquipRarity(false, false));
        }
        return new TownDrawPrize
        {
            Kind = TownDrawDefs.PrizeKind.Item,
            ItemId = id,
            ItemName = def.name,
            Amount = Random.Range(minAmount, maxAmount + 1),
            Tier = 0,
            RarityLabel = "普通",
            Detail = def.desc,
            Note = "已放入随身仓库",
        };
    }

    /// <summary>普通史莱姆（蓝）：装备 / 道具 / 金币 / 钻石（2026-12-24 四类合计 100，无技能）。</summary>
    static TownDrawPrize RollNormal()
    {
        var kind = TownDrawDefs.RollCategory();
        if (kind == TownDrawDefs.PrizeKind.Equip)
            return MakeEquipPrize(TownDrawDefs.RollEquipRarity(false, false));
        if (kind == TownDrawDefs.PrizeKind.Item)
            return RollFreeItemPrize();
        if (kind == TownDrawDefs.PrizeKind.Gold)
            return new TownDrawPrize
            {
                Kind = TownDrawDefs.PrizeKind.Gold,
                Amount = TownDrawDefs.RollGoldAmount(),
                Tier = 0,
            };
        return new TownDrawPrize
        {
            Kind = TownDrawDefs.PrizeKind.Diamond,
            Amount = TownDrawDefs.RollDiamondAmount(),
            Tier = 0,
        };
    }

    /// <summary>稀有 / 史诗史莱姆：装备 / 道具二选一（保底可以是装备也可以是道具，无技能）。</summary>
    static TownDrawPrize RollHigh(bool legend)
    {
        var kind = TownDrawDefs.RollHighDropKind(legend);
        if (kind == TownDrawDefs.HighDropKind.Item)
            return MakeItemPrize(legend);
        return MakeEquipPrize(TownDrawDefs.RollEquipRarity(true, legend));
    }

    static TownDrawPrize MakeEquipPrize(Rarity rarity)
    {
        var eq = GenerateEquip(rarity);
        if (eq == null)
        {
            // ConfigManager 没加载出来时不能静默吞掉这次奖励，报出来让测试看见。
            Debug.LogError("[TownDraw] 装备生成失败（ConfigManager 为空 / 模板池空）");
            return new TownDrawPrize { Kind = TownDrawDefs.PrizeKind.Gold, Amount = TownDrawDefs.SkillFallbackGold, Tier = 0 };
        }
        return new TownDrawPrize
        {
            Kind = TownDrawDefs.PrizeKind.Equip,
            Equip = eq,
            Tier = TierOfEquip(rarity),
            RarityLabel = EquipUiText.RarityName(rarity),
            Detail = DraftPool.FormatEquipDesc(eq),
            Note = "已放入随身仓库，可点击装上",
        };
    }

    static EquipInstance GenerateEquip(Rarity rarity)
    {
        if (ConfigManager.Instance == null) return null;
        int chapter = 1;
        if (ChapterManager.Instance != null) chapter = Mathf.Max(1, ChapterManager.Instance.currentChapter);
        int heroLv = Hero.Instance != null ? Mathf.Max(1, Hero.Instance.level) : 1;

        // 走项目唯一的随机装备生成口，再把品质强制到目标档（保底 / 紫金史莱姆用）。
        var list = ConfigManager.Instance.GetRandomEquipInstances(
            1, 1, 0, StageType.Normal, 0f, false, chapter,
            false, rarity >= Rarity.Rare, 0, false);
        if (list == null || list.Count == 0 || list[0] == null) return null;
        var eq = list[0];
        if (eq.template != null && eq.rarity != rarity)
            eq = EquipInstance.GenerateFromTemplate(eq.template, eq.enhanceLevel, heroLv, true, rarity);
        return eq;
    }

    static TownDrawPrize MakeItemPrize(bool legend)
    {
        var drop = TownDrawDefs.RollItemDrop(legend);
        var def = ItemDefs.Get(drop.defId);
        if (def == null)
        {
            // 道具表缺行不能静默吞掉：报错并折成金币（不让这次奖励凭空消失）。
            Debug.LogError("[TownDraw] 道具表缺行：" + drop.defId + "（转为金币）");
            return new TownDrawPrize
            {
                Kind = TownDrawDefs.PrizeKind.Gold,
                Amount = TownDrawDefs.SkillFallbackGold,
                Tier = 0,
                Note = "道具表缺行，转为金币",
            };
        }
        int amount = Random.Range(drop.minAmount, drop.maxAmount + 1);
        return new TownDrawPrize
        {
            Kind = TownDrawDefs.PrizeKind.Item,
            ItemId = drop.defId,
            ItemName = def.name,
            Amount = amount,
            Tier = legend ? 2 : 1,
            RarityLabel = legend ? "史诗" : "稀有",
            Detail = def.desc,
            Note = "已放入随身仓库",
        };
    }

    static TownDrawPrize MakeSkillPrize(SkillRarity rarity)
    {
        var data = SaveSystem.Instance?.Data;
        var all = PlayerSkillDefs.All;
        string picked = null;
        SkillRarity pickedRarity = rarity;

        // 只抽未解锁技能（重复技能不进池）；池空走金币 ×150（14:46 口径，不转材料）。
        var candidates = new List<string>();
        if (all != null)
        {
            for (int i = 0; i < all.Length; i++)
            {
                var def = all[i];
                if (def == null || string.IsNullOrEmpty(def.id)) continue;
                if (!SkillDraftMeta.InDraftPool(def.id)) continue;   // 职业专属技能不进奖池
                if (PlayerSkillDefs.IsUnlocked(def, data)) continue;
                candidates.Add(def.id);
            }
        }
        if (candidates.Count > 0)
        {
            // 先按目标品质筛，筛不到就在全部未解锁里退一档（保证不空手）。
            var sameTier = new List<string>();
            for (int i = 0; i < candidates.Count; i++)
                if (SkillDraftMeta.Rarity(candidates[i]) == rarity) sameTier.Add(candidates[i]);
            var pool = sameTier.Count > 0 ? sameTier : candidates;
            picked = pool[Random.Range(0, pool.Count)];
            pickedRarity = SkillDraftMeta.Rarity(picked);
        }

        if (string.IsNullOrEmpty(picked))
            return new TownDrawPrize
            {
                Kind = TownDrawDefs.PrizeKind.Gold,
                Amount = TownDrawDefs.SkillFallbackGold,
                Tier = 0,
                Note = "技能已全解锁，转为金币",
            };

        int idx = -1;
        if (all != null)
            for (int i = 0; i < all.Length; i++) if (all[i] != null && all[i].id == picked) { idx = i; break; }
        return new TownDrawPrize
        {
            Kind = TownDrawDefs.PrizeKind.Skill,
            SkillId = picked,
            SkillName = idx >= 0 ? all[idx].displayName : picked,
            Tier = TierOfSkill(pickedRarity),
            RarityLabel = SkillRarityUtil.DisplayName(pickedRarity),
            Detail = idx >= 0 ? all[idx].desc : null,
            Note = null,
        };
    }

    public static int TierOfEquip(Rarity r)
    {
        if (r == Rarity.Legendary) return 3;
        if (r == Rarity.Epic) return 2;
        if (r == Rarity.Rare) return 1;
        return 0;
    }

    public static int TierOfSkill(SkillRarity r)
    {
        if (r == SkillRarity.Legendary) return 3;
        if (r == SkillRarity.Epic) return 2;
        if (r == SkillRarity.Rare) return 1;
        return 0;
    }
}
