using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 冒险日志里程：收集解锁发点 → Lv1–6 一次性等级奖。
/// 与战斗 AchievementSystem 成就点数分离；成就完成时折算进本系统。
/// </summary>
public static class AdventureLogMileage
{
    public const int MaxLevel = 6;

    /// <summary>各等级所需累计点数（Lv1=0）。</summary>
    public static readonly int[] LevelThresholds = { 0, 100, 300, 600, 1000, 1500 };

    public struct LevelReward
    {
        public int Gold;
        public int Diamond;
        public int TalentPoint;
        public string TitleId;
        public string Label;
    }

    /// <summary>Lv2–6 可领；Lv1 为起点无奖。【2026-10-20 主人拍板】钻石停发：Diamond 字段保留但一律 0，预览/发放自动跳过。</summary>
    public static readonly LevelReward[] LevelRewards =
    {
        new LevelReward { Label = "见习记载", Gold = 0 },
        // 【2026-11-29 杖归商店购买升阶】原 Lv2 专属发杖已解绑（杖改由里程商店白→绿→蓝→橙逐档购买），
        // Lv2 改发金币×50；保留 Label 不变，等级行/称号语义不动。
        new LevelReward { Label = "森林行者", Gold = 50, Diamond = 0 },   // 原 Diamond = 1
        // 【2026-10-17 主人拍板】强化石暂无用途 → 原 Lv3 的附魔石×3 改成天赋石×3（1:1 换资源名，数量不动）
        new LevelReward { Label = "探索者", Gold = 100, TalentPoint = 3 },
        new LevelReward { Label = "裂隙行者", Gold = 200, Diamond = 0 },  // 原 Diamond = 3
        new LevelReward { Label = "日志学者", Gold = 300, TalentPoint = 2 },
        new LevelReward { Label = "传说记录者", Gold = 500, Diamond = 0, TalentPoint = 3, TitleId = "log_chronicler" }  // 原 Diamond = 5
    };

    public static int Points => SaveSystem.Instance?.Data?.logMileagePoints ?? 0;

    /// <summary>
    /// 【2026-10-20 主人拍板】累计获得点数 = 等级唯一依据。
    /// Points 是可消费钱包（商店花钱只扣它）；等级/进度一律看这里，消费不掉级、不锁已达标等级奖。
    /// </summary>
    public static int TotalEarned => SaveSystem.Instance?.Data?.logMileageTotalEarned ?? 0;

    public static int GetLevel()
    {
        int pts = TotalEarned;
        int lv = 1;
        for (int i = 1; i < LevelThresholds.Length; i++)
        {
            if (pts >= LevelThresholds[i])
                lv = i + 1;
            else
                break;
        }
        return Mathf.Clamp(lv, 1, MaxLevel);
    }

    public static int NextThreshold()
    {
        int lv = GetLevel();
        if (lv >= MaxLevel) return LevelThresholds[MaxLevel - 1];
        return LevelThresholds[lv];
    }

    public static int PointsIntoCurrentSpan(out int spanNeed)
    {
        int pts = TotalEarned;   // 等级进度按累计算，消费不影响（2026-10-20 主人拍板）
        int lv = GetLevel();
        if (lv >= MaxLevel)
        {
            spanNeed = 0;
            return 0;
        }
        int lo = LevelThresholds[lv - 1];
        int hi = LevelThresholds[lv];
        spanNeed = hi - lo;
        return Mathf.Clamp(pts - lo, 0, spanNeed);
    }

    public static bool IsLevelClaimed(int level)
    {
        var set = SaveSystem.Instance?.Data?.claimedLogMileageLevels;
        return set != null && set.Contains(level);
    }

    public static bool CanClaimLevel(int level)
    {
        if (level < 2 || level > MaxLevel) return false;
        // 【2026-11-29 杖归商店购买升阶】Lv2 已改为金币×50，不再有职业限制；
        // 暮火之杖的职业门禁移到 SpecialWeapons.CanUpgradeStaff（商店购买出口），
        // 避免「等级奖励」与「商店购买」两处发同一件武器互相打架。
        if (GetLevel() < level) return false;
        return !IsLevelClaimed(level);
    }

    public static bool HasUnclaimedLevel()
    {
        for (int lv = 2; lv <= MaxLevel; lv++)
        {
            if (CanClaimLevel(lv)) return true;
        }
        return false;
    }

    public static int FirstClaimableLevel()
    {
        for (int lv = 2; lv <= MaxLevel; lv++)
        {
            if (CanClaimLevel(lv)) return lv;
        }
        return 0;
    }

    // notify=false：批量领取时不弹 toast，由 ClaimAllAvailable 汇总弹一次（2026-12-29 主人拍板冒险日志内领取一律 toast）
    public static bool ClaimLevel(int level, bool notify = true)
    {
        if (!CanClaimLevel(level)) return false;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;

        // 【2026-11-29 杖归商店购买升阶】原 Lv2 专属发杖整段删除（含「先发货后记账」补偿逻辑），
        // 暮火之杖唯一出口改为 SpecialWeapons.TryUpgradeStaff；Lv2 现在只发金币，无装备发放失败路径。

        data.claimedLogMileageLevels ??= new HashSet<int>();
        if (!data.claimedLogMileageLevels.Add(level)) return false;

        var reward = LevelRewards[level - 1];
        // 【2026-12-29 主人拍板】冒险日志内领取一律只弹 toast：资源入账静默，
        // 反馈统一由 RewardPopupUI.ShowClaimRewards 合并成一条「获得 …」toast（不再弹「获得奖励」窗）。
        if (reward.Gold > 0)
            ResourceWallet.Add(ResourceWallet.ResourceType.Gold, reward.Gold, save: false, notify: false);
        if (reward.Diamond > 0)
            ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, reward.Diamond, save: false, notify: false);
        if (reward.TalentPoint > 0)
            ResourceWallet.Add(ResourceWallet.ResourceType.TalentPoint, reward.TalentPoint, save: false, notify: false);
        if (!string.IsNullOrEmpty(reward.TitleId))
        {
            data.logMileageTitleId = reward.TitleId;          // 老字段保留（旧档/文案引用）
            // 2026-10-31 称号系统：走唯一出口解锁 + 按稀有度自动切换战斗头顶展示（Lv6 是传说档，
            // 拿到就会顶掉之前的稀有称号）。
            // notify:false —— 称号已并入下方 ShowClaimRewards 的汇总 toast，别重复弹两条。
            TitleSystem.Unlock(reward.TitleId, notify: false);
        }

        // 【2026-11-29】杖不再走等级奖励，Lv2 专属告知窗整段删除（升阶购买弹窗在里程商店面板里）。
        if (notify)
        {
            // 直接弹 toast；称号这类非资源奖励并入同一条（带「称号「…」」前缀便于辨识）
            string[] extras = string.IsNullOrEmpty(reward.TitleId) ? null : new string[] { "称号「" + reward.Label + "」" };
            RewardPopupUI.ShowClaimRewards(reward.Gold, 0, reward.TalentPoint, reward.Diamond, extras);
        }

        SaveSystem.Instance.Save();
        RedDot.RefreshCommon();
        return true;
    }

    public static int ClaimAllAvailable()
    {
        int n = 0;
        long gold = 0, talent = 0, diamond = 0;
        var extras = new List<string>();
        for (int lv = 2; lv <= MaxLevel; lv++)
        {
            // 逐条静默入账，最后汇总弹一条 toast（不连弹 N 条，也不弹「获得奖励」窗）
            if (!ClaimLevel(lv, notify: false)) continue;
            n++;
            var r = LevelRewards[lv - 1];
            gold += r.Gold;
            talent += r.TalentPoint;
            diamond += r.Diamond;
            // 2026-11-29 杖已解绑等级奖励，Lv2 只发金币，不再往 extras 塞武器名
            if (!string.IsNullOrEmpty(r.TitleId)) extras.Add("称号「" + r.Label + "」");
        }
        if (n > 0) RewardPopupUI.ShowClaimRewards(gold, 0, talent, diamond, extras.ToArray());
        return n;
    }

    // =====================================================================
    // 武器里程奖励（2026-10-26 主人拍板：与法师暮火之杖同款「攒够累计点数领一次、
    // 直接穿上」；门槛微微不一样：盾 100 / 弓 120）。与等级奖励并行：不走 claimedLogMileageLevels，
    // 防重发走 logMileageGrantedKeys（同暮火之杖 GrantKey 口径）。
    // 【2026-11-29 主人拍板】弓（special:rare_bow / 猎手长弓）加回里程奖励；
    // 各职业只能买自己的武器（显示但置灰，判据见 CanUpgradeMilestone）；
    // 盾另在剑盾职业开局重发（PlayerJobDefs.ApplyForBattle）。
    // =====================================================================

    /// <summary>稀有·钢骨盾的防重发 key（领取写入 logMileageGrantedKeys；剑盾职业开局据此重发）。</summary>
    public const string ShieldGrantKey = "special:rare_shield";
    /// <summary>稀有·猎手长弓的防重发 key（2026-11-29 加回；游侠专属）。</summary>
    public const string BowGrantKey = "special:rare_bow";

    public struct WeaponMilestone
    {
        public string GrantKey;    // 防重发 key（logMileageGrantedKeys）
        public string TemplateId;  // Config/Equips 模板 id（复用现有掉落模板，发稀有版实例）
        public string Label;       // 列表显示名（不含稀有度前缀；前缀按稀有统一加）
        public int NeedPoints;     // 【2026-11-29 已停止消费】原首购门槛；现价格统一走 SpecialWeapons.CostForTier，此字段仅留档备查
        // 2026-10-26 主人拍板：占格子机制已移除，里程奖励属性再给高一点——
        // 在模板基础值之上固定叠一条加成（固定值不随星级/稀有度再乘，数值一眼可查；只影响里程发放，不掉落池）
        // 【2026-11-29 已停止消费】主属性改为「档位目标值直接覆盖」(SpecialWeapons.TierMainValue)，
        // 固定加成会与目标值双算，故发货处不再叠加；下方数据行保留原值仅作历史留档，不参与计算。
        public AttrType BonusAttr;
        public float BonusAttrValue;
    }

    public static readonly WeaponMilestone[] WeaponMilestones =
    {
        // 盾：模板防御+7（稀有版 ×1.15×星级 ≈ 8~9）+ 固定防御 5 → 总防御约 13~14
        //（2026-10-26 主人拍板：+10 太高压到 5，减 50%）
        new WeaponMilestone { GrantKey = ShieldGrantKey, TemplateId = "equip_new_shield_01", Label = "钢骨盾", NeedPoints = 100,
            BonusAttr = AttrType.Defense, BonusAttrValue = 5f },
        // 弓：模板攻击+12（稀有版 ≈ 14~15）+ 固定攻击 5 → 总攻击约 19~20
        //【2026-11-29 主人拍板加回】沿用 11-02 移除前的原值，只恢复商品行；不动开局重发链。
        new WeaponMilestone { GrantKey = BowGrantKey, TemplateId = "equip_bow_1", Label = "猎手长弓", NeedPoints = 120,
            BonusAttr = AttrType.Attack, BonusAttrValue = 5f },
    };

    public static bool IsWeaponMilestoneClaimed(string grantKey)
    {
        var keys = SaveSystem.Instance?.Data?.logMileageGrantedKeys;
        return keys != null && keys.Contains(grantKey);
    }

    /// <summary>是否已领钢骨盾（剑盾职业开局据此替换初始副手，同暮火之杖口径）。</summary>
    public static bool HasShieldMilestoneOwned()
    {
        return GetMilestoneTier(ShieldGrantKey) > 0 || IsWeaponMilestoneClaimed(ShieldGrantKey);
    }

    /// <summary>【2026-11-29 三把武器统一档位】按 GrantKey 读当前进化档位（0=未买）。</summary>
    public static int GetMilestoneTier(string grantKey)
    {
        var d = SaveSystem.Instance?.Data;
        if (d == null) return 0;
        int tier = grantKey == ShieldGrantKey ? d.shieldUpgradeTier
                 : grantKey == BowGrantKey ? d.bowUpgradeTier
                 : grantKey == SpecialWeapons.GrantKey ? d.staffUpgradeTier : 0;
        return Mathf.Clamp(tier, 0, SpecialWeapons.StaffTierMax);
    }

    /// <summary>按 GrantKey 写档位；真源只在 SaveData 对应字段，档位表三把武器共用。</summary>
    public static void SetMilestoneTier(string grantKey, int tier)
    {
        var d = SaveSystem.Instance?.Data;
        if (d == null) return;
        if (grantKey == ShieldGrantKey) d.shieldUpgradeTier = tier;
        else if (grantKey == BowGrantKey) d.bowUpgradeTier = tier;
        else if (grantKey == SpecialWeapons.GrantKey) d.staffUpgradeTier = tier;
        else Debug.LogError($"[Mileage] 未知里程装备 GrantKey：{grantKey}");
    }

    /// <summary>
    /// 【2026-12-19 主人拍板】该 GrantKey 的武器是否属于当前职业（杖=法师 / 盾=剑盾 / 弓=游侠）。
    /// 里程商店只上架当前职业的武器，切换职业后商店随之切换；非当前职业的武器行整行不上架
    /// （覆盖 2026-11-22「显示但置灰」口径）。购买门禁 CanUpgradeMilestone 的职业判断保留作双保险。
    /// </summary>
    public static bool IsCurrentJobWeapon(string grantKey)
    {
        switch (grantKey)
        {
            case ShieldGrantKey: return PlayerJobDefs.GetSelected() == PlayerJobId.SwordShield;
            case BowGrantKey: return PlayerJobDefs.GetSelected() == PlayerJobId.Ranger;
            case SpecialWeapons.GrantKey: return PlayerJobDefs.GetSelected() == PlayerJobId.Mage;
            default: return false;
        }
    }

    /// <summary>盾/弓能否再进化一档：职业门禁 + 点数 + 满阶；UI 置灰与发货出口共用。</summary>
    public static bool CanUpgradeMilestone(WeaponMilestone m, out string reason)
    {
        reason = null;
        if (SaveSystem.Instance?.Data == null) { reason = "存档未就绪"; return false; }
        // 【2026-11-22 主人拍板「不是该职业不能买其他职业的装备武器」「显示但置灰」】
        if (m.GrantKey == ShieldGrantKey && PlayerJobDefs.GetSelected() != PlayerJobId.SwordShield)
        { reason = "只有剑盾可以兑换钢骨盾"; return false; }
        // 【2026-11-29 弓加回】游侠专属，其余职业照旧显示置灰。
        if (m.GrantKey == BowGrantKey && PlayerJobDefs.GetSelected() != PlayerJobId.Ranger)
        { reason = "只有游侠可以兑换猎手长弓"; return false; }
        int cur = GetMilestoneTier(m.GrantKey);
        if (cur >= SpecialWeapons.StaffTierMax) { reason = "已达最高品阶"; return false; }
        int cost = SpecialWeapons.CostForTier(cur + 1);
        if (Points < cost) { reason = $"里程点数不足（需{cost}）"; return false; }
        return true;
    }

    /// <summary>原一次性领取判据保留为「还能进化」的别名，避免面板出现第二份口径。</summary>
    public static bool CanClaimWeaponMilestone(WeaponMilestone m) => CanUpgradeMilestone(m, out _);

    /// <summary>
    /// 里程奖励实例的<b>唯一生成出口</b>（进化发货 / 剑盾职业开局重发共用，属性口径不分叉）：
    /// tier=0 读当前档位，1~4 显式指定（发货走这条）。
    /// 【2026-11-29 三把武器统一进化】必须 forcedRarity 走 GenerateFromTemplate，
    /// 属性系数与词条随档位重算（只改 inst.rarity 会「名字变、属性不变」）；
    /// 再叠加奖励固定加成条，requireLevel 钳到生成等级必能穿上。模板缺失返回 null（LogError 不兜底）。
    /// </summary>
    public static EquipInstance CreateMilestoneInstance(WeaponMilestone m, int heroLevel, int tier = 0)
    {
        var tpl = ConfigManager.Instance != null ? ConfigManager.Instance.GetEquipTemplate(m.TemplateId) : null;
        if (tpl == null)
        {
            Debug.LogError($"[Mileage] 武器里程奖励模板缺失：{m.TemplateId}");
            return null;
        }
        int useTier = tier > 0 ? Mathf.Clamp(tier, SpecialWeapons.StaffTierWhite, SpecialWeapons.StaffTierMax)
                               : Mathf.Max(SpecialWeapons.StaffTierWhite, GetMilestoneTier(m.GrantKey));
        var rarity = SpecialWeapons.RarityForTier(useTier);
        // 主属性真源与杖同表（弓=攻击、盾=防御），覆盖生成结果而不是乘稀有度倍率：
        // 模板固定值（盾防 7 / 弓攻 12）追不上掉落的章节成长曲线，不覆盖做不到「每档当期最强」。
        var mainAttr = m.GrantKey == ShieldGrantKey ? AttrType.Defense : AttrType.Attack;
        var inst = EquipInstance.GenerateFromTemplate(tpl, 0, Mathf.Max(1, heroLevel), overrideRarity: true, forcedRarity: rarity);
        inst.equipName = WeaponAffixSystem.RarityPrefix(rarity) + tpl.equipName;
        inst.templateId = tpl.templateId;
        // 主属性 = 档位目标值（已含固定加成口径，见下方不再单独叠 BonusAttr，避免双算）
        SpecialWeapons.OverrideMainAttr(inst, mainAttr, SpecialWeapons.TierMainValue(useTier, mainAttr));
        // 【2026-11-29】副属性同口径确定性化，弹窗显示与穿上后一致（不含随机星级）
        SpecialWeapons.OverrideTierSubAttrs(inst, tpl, mainAttr, useTier);
        // requireLevel 钳到生成等级，确保领取 / 开局必能穿上（同暮火之杖口径，防随机到 +1 穿不上）
        inst.requireLevel = Mathf.Min(inst.requireLevel, Mathf.Max(1, heroLevel));
        return inst;
    }

    /// <summary>
    /// 生成出战用的稀有·钢骨盾（剑盾职业开局重发用，PlayerJobDefs.ApplyForBattle 调；
    /// 与领取同一生成出口，随机词条随局重掷，照 SpecialWeapons.CreateTwilightStaff 先例）。
    /// 未领取返回 null（不兜底）。
    /// </summary>
    public static EquipInstance CreateShieldBattleInstance(int heroLevel)
    {
        if (!HasShieldMilestoneOwned()) return null;
        for (int i = 0; i < WeaponMilestones.Length; i++)
        {
            if (WeaponMilestones[i].GrantKey != ShieldGrantKey) continue;
            return CreateMilestoneInstance(WeaponMilestones[i], heroLevel);
        }
        Debug.LogError($"[Mileage] ShieldGrantKey（{ShieldGrantKey}）在 WeaponMilestones 里找不到（表被改？）");
        return null;
    }

    /// <summary>
    /// 盾/弓进化购买唯一出口（2026-11-29 主人拍板：与暮火之杖同款逐档进化）。
    /// 顺序同杖：先生成+穿上 → 成功才扣里程钱包 → 最后写档位存档；失败不入账可重试。
    /// 职业门禁 / 满阶 / 余额与面板置灰共用 CanUpgradeMilestone；成功 toast 也在本出口统一出。
    /// </summary>
    public static bool TryUpgradeMilestone(int index, out string msg, out int newTier, out string grantedName)
    {
        msg = null; newTier = 0; grantedName = null;
        if (index < 0 || index >= WeaponMilestones.Length) { msg = "兑换项不存在"; return false; }
        var m = WeaponMilestones[index];
        if (!CanUpgradeMilestone(m, out string reason)) { msg = reason; return false; }
        var data = SaveSystem.Instance?.Data;
        if (data == null) { msg = "存档未就绪"; return false; }
        if (BattleBagSystem.Instance == null) { msg = "奖励发放失败，请稍后重试"; return false; }

        int cur = GetMilestoneTier(m.GrantKey);
        int next = cur + 1;
        int cost = SpecialWeapons.CostForTier(next);
        int lv = Hero.Instance != null ? Hero.Instance.level : 1;
        var inst = CreateMilestoneInstance(m, lv, next);
        if (inst == null) { msg = "奖励发放失败，请稍后重试"; return false; }
        if (!BattleBagSystem.Instance.TryEquipDirect(inst)) { msg = $"无法装备「{inst.equipName}」"; return false; }
        if (!TrySpendPoints(cost, save: false))
        {
            Debug.LogError($"[Mileage] {m.Label} 发货成功但扣点失败（需{cost}）");
            msg = "扣点失败，请稍后重试";
            return false;
        }

        SetMilestoneTier(m.GrantKey, next);
        data.logMileageGrantedKeys ??= new HashSet<string>();
        data.logMileageGrantedKeys.Add(m.GrantKey);
        SaveSystem.Instance.Save();
        RedDot.RefreshCommon();
        newTier = next;
        grantedName = inst.equipName;
        // 【修首购文案】cur=0 时 TierName 会把 0 钳成"普通"，旧写法会弹「钢骨盾从普通进化到普通」。
        // 首次购买只报「获得 XX」，第二档起才报「从X进化到Y」。
        msg = cur <= 0 ? $"获得{grantedName}"
                       : $"{m.Label}从{SpecialWeapons.TierName(cur)}进化到{SpecialWeapons.TierName(next)}";
        UIManager.Instance?.ShowToast(msg);
        return true;
    }

    /// <summary>防重复发点。返回实际增加点数（0=已发过）。silent=true 时只入账不弹 toast（主线任务领奖窗统一展示）。</summary>
    public static int TryGrantOnce(string sourceKey, int points, bool save = true, bool silent = false)
    {
        if (string.IsNullOrEmpty(sourceKey) || points <= 0) return 0;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return 0;
        data.logMileageGrantedKeys ??= new HashSet<string>();
        if (!data.logMileageGrantedKeys.Add(sourceKey)) return 0;
        data.logMileagePoints = Mathf.Max(0, data.logMileagePoints + points);
        // 累计获得同步上涨（等级依据），消费不扣这里（2026-10-20 主人拍板：消费不掉级）
        data.logMileageTotalEarned = Mathf.Max(0, data.logMileageTotalEarned + points);
        // 【2026-11-13 主人拍板】每次实际获得里程点数都弹 toast（Plain 原样文案）。
        // 唯一入账出口在此弹：图鉴遇怪/结识佣兵/成就/世界/主线/支线及未来新增来源全覆盖；
        // 防重复（sourceKey 已发过直接 return 0）天然保证不双弹。
        // 【2026-11-14 主人拍板「战斗里不要弹这个」】战斗场景内只入账、不弹 toast ——
        // 引导战怪物出场（Monster.Init → MarkMonsterSeen）等战斗中来源全被这一处挡住；
        // 点数照发，回城也不补弹（主人只要求别在战斗里冒出来）。
        if (!silent && !GameSceneGate.IsBattle)
            UIManager.Instance?.ShowToast($"里程点数 +{points}");
        if (save) SaveSystem.Instance.Save();
        RedDot.RefreshCommon();
        return points;
    }

    /// <summary>里程商店消费点数。</summary>
    public static bool TrySpendPoints(int points, bool save = false)
    {
        if (points <= 0) return true;
        var data = SaveSystem.Instance?.Data;
        if (data == null || data.logMileagePoints < points) return false;
        data.logMileagePoints -= points;
        if (save) SaveSystem.Instance.Save();
        return true;
    }

    /// <summary>
    /// 【2026-12-19 主人拍板下调】战斗相关产点：普通 5→2、精英 10→4、首领 20→8。
    /// 主人原话「大部分点数应该跟战斗相关，但是相关的点数不应该这么多」——
    /// 遇怪仍是主要产点来源（量大但单次变少），佣兵/成就/主线/世界等来源不动。
    /// </summary>
    public static int PointsForMonsterKind(string kind)
    {
        if (string.IsNullOrEmpty(kind)) return 2;
        if (kind.Contains("首领") || kind.Contains("Boss") || kind.Contains("boss"))
            return 8;
        if (kind.Contains("精英"))
            return 4;
        return 2;
    }

    public static int PointsForMercRarity(MercRosterDefs.MercRarity rarity)
    {
        switch (rarity)
        {
            case MercRosterDefs.MercRarity.Legendary: return 50;
            case MercRosterDefs.MercRarity.Rare: return 20;
            default: return 10;
        }
    }

    public static int PointsForAchievementPoints(int achievementPoints)
    {
        if (achievementPoints >= 50) return 50;
        if (achievementPoints >= 25) return 20;
        return 10;
    }

    public static int GrantMonsterSeen(string catalogId, string kind)
    {
        return TryGrantOnce("monster:" + catalogId, PointsForMonsterKind(kind));
    }

    public static int GrantMercSeen(string catalogId, MercRosterDefs.MercRarity rarity)
    {
        return TryGrantOnce("merc:" + catalogId, PointsForMercRarity(rarity));
    }

    /// <summary>
    /// 成就折算里程点（按成就档位）。
    /// 【2026-12-29 主人拍板「改成按成就」】日志成就改为<b>领取时</b>发放，由成就领取 toast 统一汇总，
    /// 故 silent=true 静默入账（不再单独弹「里程点数 +N」跟领取 toast 打架）。
    /// </summary>
    public static int GrantAchievement(string achievementId, int achievementPoints, bool silent = false, bool save = true)
    {
        return TryGrantOnce("ach:" + achievementId, PointsForAchievementPoints(achievementPoints), save: save, silent: silent);
    }

    public static int GrantWorld(string worldId)
    {
        return TryGrantOnce("world:" + worldId, 5);
    }

    public static int GrantMain(string mainId)
    {
        // 【2026-12-19 主人拍板】主线 15→5：里程点数只跟任务走、单次量下调。
        return TryGrantOnce("main:" + mainId, 5);
    }

    public static int GrantSide(string sideId)
    {
        // 【2026-12-19 主人拍板】支线 20→5：同上。
        return TryGrantOnce("side:" + sideId, 5);
    }

    /// <summary>【2026-12-19 主人拍板】日常任务完成发里程点数：每条 3 点（DailyTaskSystem.SettleRows 调用，防重键含日键）。</summary>
    public const int DailyMileagePerTask = 3;

    public static string FormatStatusLine()
    {
        int lv = GetLevel();
        int pts = TotalEarned;   // 等级行展示累计进度，不随商店消费回落（2026-10-20 主人拍板）
        string name = LevelRewards[lv - 1].Label;
        if (lv >= MaxLevel)
            return $"日志里程 Lv{lv} {name}  {pts}点（满级）";
        int need = NextThreshold();
        return $"日志里程 Lv{lv} {name}  {pts}/{need}";
    }

    public static string FormatRewardPreview(int level)
    {
        if (level < 1 || level > MaxLevel) return "";
        var r = LevelRewards[level - 1];
        var parts = new List<string>();
        if (r.Gold > 0) parts.Add($"金币×{r.Gold}");
        if (r.Diamond > 0) parts.Add($"钻石×{r.Diamond}");
        if (r.TalentPoint > 0) parts.Add($"天赋石×{r.TalentPoint}");
        if (!string.IsNullOrEmpty(r.TitleId)) parts.Add("称号·传说记录者");
        // 2026-11-29 杖已归商店购买，Lv2 只发金币，不再显示武器名
        if (parts.Count == 0) return r.Label;
        return r.Label + "：" + string.Join("，", parts);
    }
}
