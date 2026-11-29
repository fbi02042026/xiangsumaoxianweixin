using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 特殊/剧情武器。暮火之杖：新手过渡，第一章植物系克制。
/// </summary>
public static class SpecialWeapons
{
    public const string TwilightStaffId = "weapon_twilight_staff";
    /// <summary>模板纯名（不带稀有度前缀）。只用于给模板 / 贴图对齐用，**不要拿它当装备显示名**。</summary>
    public const string DisplayName = "暮火之杖";
    public const string GrantKey = "special:twilight_staff";

    // ── 里程商店装备进化档位（2026-11-29 主人拍板：三把武器统一白→绿→蓝→橙）──────────
    // 0=未购买；1=白(普通) / 2=绿(优秀) / 3=蓝(稀有) / 4=橙(传奇)。
    // 各武器档位真源分别在 SaveData.staffUpgradeTier / shieldUpgradeTier / bowUpgradeTier；
    // 下方品质表 / 价格表是三把武器唯一共用的一份口径（StaffTier* 是历史名，盾/弓同样取用）。
    // GrantKey 仅留作老档兼容判定与「已拥有」旧判据。
    public const int StaffTierWhite = 1;
    public const int StaffTierGreen = 2;
    public const int StaffTierBlue = 3;
    public const int StaffTierOrange = 4;
    public const int StaffTierMax = StaffTierOrange;

    // 索引 = 档位；品质与价格都按档位取，删除档位只需改这两张表。
    static readonly Rarity[] StaffTierRarity = { Rarity.Common, Rarity.Common, Rarity.Uncommon, Rarity.Rare, Rarity.Legendary };

    // 【2026-11-29 主人拍板「尽量在第二章就能获得橙的武器，属性可以低点」】
    // 价格 50/70/80/100 = 累计 300 点到橙。第二章纯主线 20 关 ×15 = 300 点正好够，
    // 加上图鉴/佣兵/成就（约 +200）通常第二章前半段就能拿到；比原 900 点提前约 3 章。
    // 分摊到四档而不是一次买断：保住「跟不上再升」的阶梯手感。
    static readonly int[] StaffTierCost = { 0, 50, 70, 80, 100 };

    // ── 档位 → 目标主属性值（三把武器共用口径，2026-11-29 主人拍板「每档在当期最强」）──────
    // 数值来源 = 该档「对标章节的同期稀有掉落主属性上沿」，只压稀有、不碰传奇，留给战斗掉落。
    //   白=Ch1关3~5 / 绿=Ch1末~Ch2初 / 蓝=Ch2中 / 橙=Ch2末（橙属性故意给低，兑现「前期最快橙装」）。
    // 走这里是"覆盖生成结果"，不是乘稀有度倍率 —— 模板区间(5/9/20/61)追不上章节成长曲线。
    // 索引 = 档位；盾单独一行（防御量级与攻击不同），杖与弓共用攻击行。
    static readonly float[] TierAtkValue = { 0f, 36f, 46f, 56f, 68f };  // 魔攻(杖) / 物攻(弓)
    static readonly float[] TierDefValue = { 0f, 22f, 26f, 32f, 38f };  // 防御(盾)

    /// <summary>档位 → 该武器主属性目标值。<paramref name="main"/> 只认武器/盾的三种主属性。</summary>
    public static float TierMainValue(int tier, AttrType main)
    {
        int t = Mathf.Clamp(tier, StaffTierWhite, StaffTierMax);
        var table = main == AttrType.Defense ? TierDefValue : TierAtkValue;
        return table[t];
    }

    /// <summary>
    /// 把实例的<b>主属性</b>覆盖为档位目标值（找不到同类型条目就插到最前，不新增第二条）。
    /// 为什么覆盖而不是乘倍率：掉落武器走 enemyAvg×章倍率，商店杖走模板固定区间，两条曲线天差地别；
    /// 要让「每档在当期最强」只能直接给目标值。星级/稀有度随机不影响这条（确定性更好卖）。
    /// </summary>
    public static void OverrideMainAttr(EquipInstance inst, AttrType main, float value)
    {
        if (inst?.attrBonus == null || value <= 0f) return;
        for (int i = 0; i < inst.attrBonus.Count; i++)
        {
            var b = inst.attrBonus[i];
            if (b != null && b.attrType == main && !b.isPercent) { b.value = value; return; }
        }
        inst.attrBonus.Insert(0, new AttrBonusData { attrType = main, value = value, isPercent = false });
        inst.baseAttrCount = Mathf.Max(inst.baseAttrCount, 1);
    }

    // ── 副属性也按档位确定性化（2026-11-29 主人拍板「副属性改成按档位显示，跟弹窗一致」）──────────
    // 原问题：弹窗写模板原值（攻速 +5%），发货实例又乘了随机星级×稀有度系数，绿/蓝/橙档实际 5%~10%，
    // 玩家看到弹窗与穿上后对不上。这里与主属性同口径：只乘档位稀有度系数，不含随机星级，
    // 弹窗与发货实例共用本函数，显示值与实际值必然一致（显示取整由 EquipUiText.Value 统一）。

    /// <summary>档位 → 副属性系数（只乘稀有度基础系数，不含随机星级）。</summary>
    public static float TierSubAttrMul(int tier)
    {
        return EquipDropRules.RarityBaseMul(RarityForTier(tier));
    }

    /// <summary>
    /// 把模板固定副属性覆盖为「模板值 × 档位系数」（只处理基础段、跳过主属性）。
    /// 随机词条在 baseAttrCount 之后，不受影响；找不到同类型模板条目时原样保留（不猜、不兜底）。
    /// </summary>
    public static void OverrideTierSubAttrs(EquipInstance inst, EquipTemplate tpl, AttrType main, int tier)
    {
        if (inst?.attrBonus == null || tpl?.baseAttr == null) return;
        float mul = TierSubAttrMul(tier);
        int baseCount = Mathf.Clamp(inst.baseAttrCount, 0, inst.attrBonus.Count);
        for (int i = 0; i < baseCount; i++)
        {
            var dst = inst.attrBonus[i];
            if (dst == null || dst.attrType == main) continue;
            var src = FindBaseAttr(tpl, dst.attrType, dst.isPercent);
            if (src == null) continue;
            dst.value = src.value * mul;
        }
    }

    /// <summary>模板基础属性里按类型 + 百分比标记找原值（副属性覆盖用；找不到返回 null）。</summary>
    static AttrBonusData FindBaseAttr(EquipTemplate tpl, AttrType type, bool isPercent)
    {
        for (int i = 0; i < tpl.baseAttr.Count; i++)
        {
            var b = tpl.baseAttr[i];
            if (b != null && b.attrType == type && b.isPercent == isPercent) return b;
        }
        return null;
    }

    /// <summary>读取当前杖档位（0=未购买），异常值钳回 0..4。</summary>
    public static int GetStaffTier()
    {
        var data = SaveSystem.Instance?.Data;
        return data == null ? 0 : Mathf.Clamp(data.staffUpgradeTier, 0, StaffTierMax);
    }

    /// <summary>档位 → 装备品质；非法档位 LogError 后按白档处理（不静默）。</summary>
    public static Rarity RarityForTier(int tier)
    {
        if (tier < StaffTierWhite || tier > StaffTierMax)
        {
            Debug.LogError($"[SpecialWeapons] 暮火之杖档位越界：{tier}");
            return Rarity.Common;
        }
        return StaffTierRarity[tier];
    }

    /// <summary>升到 targetTier 所需里程点数；非法档位返回 0 并报错。</summary>
    public static int CostForTier(int targetTier)
    {
        if (targetTier < StaffTierWhite || targetTier > StaffTierMax)
        {
            Debug.LogError($"[SpecialWeapons] 暮火之杖升阶目标档位越界：{targetTier}");
            return 0;
        }
        return StaffTierCost[targetTier];
    }

    /// <summary>档位名（走 EquipUiText 唯一出口，不抄第二份中文）。</summary>
    public static string TierName(int tier)
    {
        int t = Mathf.Clamp(tier, StaffTierWhite, StaffTierMax);
        return EquipUiText.RarityName(RarityForTier(t));
    }

    /// <summary>指定档位的实例名（<see cref="WeaponAffixSystem.RarityPrefix"/> 唯一出口）。</summary>
    public static string InstanceNameForTier(int tier)
    {
        int t = Mathf.Clamp(tier, StaffTierWhite, StaffTierMax);
        return WeaponAffixSystem.RarityPrefix(RarityForTier(t)) + DisplayName;
    }

    /// <summary>
    /// 2026-10-11 主人拍板：「以后都统一这种命名规则，不管是什么」——
    /// 剧情 / 特殊武器也一律 = 稀有度前缀 + 名字，暮火之杖不再例外。
    /// 2026-11-29 改：前缀按<b>当前档位</b>取（白/绿无前缀、蓝「稀有·」、橙「传奇·」），
    /// 实例显示名走这里，别再直接拿 <see cref="DisplayName"/>，否则背包里只有它一件没前缀、看着像低一档。
    /// </summary>
    public static string InstanceName => InstanceNameForTier(Mathf.Max(StaffTierWhite, GetStaffTier()));

    /// <summary>第一章全体怪物伤害倍率。【2026-11-29 主人反馈】法师引导期一刀秒怪、缺成长感，
    /// 暮火杖额外增伤撤掉（1.4→1.0）；只改法师侧，不动怪物配置（避免波及剑盾/游侠）。</summary>
    public const float Chapter1DamageMul = 1.0f;
    /// <summary>第一章 Boss 额外倍率（叠乘）。</summary>
    public const float Chapter1BossExtraMul = 1.2f;
    /// <summary>命中额外火伤。【2026-11-29 同上反馈】撤掉（8→0）。</summary>
    public const float FlatFireOnHit = 0f;

    static EquipTemplate _twilightTpl;

    public static bool IsTwilightStaff(EquipInstance inst)
    {
        return inst != null && inst.templateId == TwilightStaffId;
    }

    public static bool IsTwilightStaffEquipped()
    {
        var bag = BattleBagSystem.Instance;
        if (bag == null) return false;
        foreach (var item in bag.GetEquippedItems())
        {
            if (item != null && item.slotType == EquipSlotType.MainHand && IsTwilightStaff(item))
                return true;
        }
        return false;
    }

    public static EquipTemplate EnsureTwilightTemplate()
    {
        if (_twilightTpl != null) return _twilightTpl;

        _twilightTpl = Resources.Load<EquipTemplate>(ContentPaths.Config.Equips + "/" + TwilightStaffId);
        if (_twilightTpl == null && ConfigManager.Instance != null)
            _twilightTpl = ConfigManager.Instance.GetEquipTemplate(TwilightStaffId);

        if (_twilightTpl == null)
        {
            // ⚠ 仅 asset 丢失时的最后防线，正常情况下不执行（asset 一直在）。
            // 这 4 条特性已改为「获得时随机附带 1 条」，真身见 CreateTwilightStaff 的 TwilightTraitPool。
            _twilightTpl = ScriptableObject.CreateInstance<EquipTemplate>();
            _twilightTpl.templateId = TwilightStaffId;
            _twilightTpl.equipName = DisplayName;
            // 2026-09-27 主人要求「真源对齐」：暮火之杖是**法杖**，图标/外观必须指 5_Wand 的法杖图。
            // 旧值 New_Weapon_06 是 0_Sword 的剑图 —— 名字叫杖、身上拿剑，只能靠 PlayerJobDefs 的
            // MainSpumOverride="Ward_1" 打补丁盖住。这里与 weapon_twilight_staff.asset 必须同值（单入口）。
            _twilightTpl.iconFileName = "New_Weapon_03";
            _twilightTpl.gridWidth = 1;
            _twilightTpl.gridHeight = 2;
            _twilightTpl.baseRarity = Rarity.Rare;
            _twilightTpl.minLevel = 1;
            _twilightTpl.slotType = EquipSlotType.MainHand;
            _twilightTpl.weaponType = WeaponType.OneHand;
            _twilightTpl.weaponAttackType = WeaponAttackType.Magic;
            _twilightTpl.attackRange = GameConfig.RANGE_PX_STAFF;
            _twilightTpl.weaponKindOverride = (int)WeaponCombatTable.WeaponKind.Staff;
            _twilightTpl.spumName = "New_Weapon_03";
            _twilightTpl.baseAttr = new List<AttrBonusData>
            {
                // 2026-09-29：暮火之杖是魔法武器（weaponAttackType=Magic），21 点基础攻击
                // 之前挂在 Attack(物攻) 上 → 法师拿法杖一点魔攻都不涨。改挂 MagicAttack。
                new AttrBonusData { attrType = AttrType.MagicAttack, value = 21f, isPercent = false },
                // 2026-10-10：isPercent true → false。MagicPower 是「加成量」（基础值恒为 0、乘算恒等于 0），
                // 暮火之杖这条 +12% 魔法强度原来完全无效。改加算后与派生口径一致。
                new AttrBonusData { attrType = AttrType.MagicPower, value = 0.12f, isPercent = false },
                new AttrBonusData { attrType = AttrType.FireDamage, value = 8f, isPercent = false },
                new AttrBonusData { attrType = AttrType.AttackSpeed, value = 0.2f, isPercent = true },
            };
            _twilightTpl.ResolveIcon();
            ConfigManager.Instance?.RegisterRuntimeEquip(_twilightTpl);
        }
        else
        {
            if (_twilightTpl.weaponKindOverride < 0)
                _twilightTpl.weaponKindOverride = (int)WeaponCombatTable.WeaponKind.Staff;
            _twilightTpl.ResolveIcon();
            ConfigManager.Instance?.RegisterRuntimeEquip(_twilightTpl);
        }

        return _twilightTpl;
    }

    /// <summary>
    /// 按档位生成暮火之杖实例。<paramref name="tier"/> 传 0 = 读存档当前档位（开局重发 / 角色页显示走这条），
    /// 传 1~4 = 显式指定（升阶发货走这条）。
    /// 【2026-11-29 改】必须用 overrideRarity 走 GenerateFromTemplate，属性系数（白1.0/绿1.08/蓝1.15/橙1.65）
    /// 才会真的随档位涨；旧版只改 inst.rarity 不重算基础属性，那样升阶只有名字变、属性不动。
    /// 【2026-11-29 二改】生成后再把主属性<b>覆盖</b>为档位目标值（TierMainValue）：
    /// 模板固定区间 5/9/20/61 追不上掉落武器的章节成长曲线，不覆盖就做不到「每档当期最强」。
    /// </summary>
    public static EquipInstance CreateTwilightStaff(int heroLevel = 1, int tier = 0)
    {
        int useTier = tier > 0 ? Mathf.Clamp(tier, StaffTierWhite, StaffTierMax)
                               : Mathf.Max(StaffTierWhite, GetStaffTier());
        var rarity = RarityForTier(useTier);
        var tpl = EnsureTwilightTemplate();
        var inst = EquipInstance.GenerateFromTemplate(tpl, 0, Mathf.Max(1, heroLevel),
            overrideRarity: true, forcedRarity: rarity);
        inst.rarity = rarity;
        inst.equipName = InstanceNameForTier(useTier);
        inst.templateId = TwilightStaffId;
        // 主属性按档位目标值覆盖（覆盖率口径见 TierMainValue 注释：压同期稀有、不碰传奇）
        OverrideMainAttr(inst, AttrType.MagicAttack, TierMainValue(useTier, AttrType.MagicAttack));
        // 【2026-11-29】副属性同口径确定性化，弹窗显示与穿上后一致（不含随机星级）
        OverrideTierSubAttrs(inst, tpl, AttrType.MagicAttack, useTier);
        // 【2026-10-20 主人拍板】获得时从特性池随机附带 1 条（不要 4 条全带）；
        // 数值口径与模板 baseAttr 一致：乘 星级系数×稀有度系数（GenerateFromTemplate 同款公式），
        // 因此升到更高档位时这条特性也会同步变强。
        var trait = CreateRandomTwilightTrait(inst);
        inst.attrBonus.Add(trait);
        LastGrantedTraitText = EquipUiText.Attr(trait.attrType) + " " + EquipUiText.Value(trait.attrType, trait.value, trait.isPercent);
        // requireLevel 随机区间是 英雄等级-3~+1，抽到 +1 会被装备等级校验挡下；
        // 本杖所有发放路径（购买 / 法师开局重发）都要求必穿，统一在此钳到生成等级。
        inst.requireLevel = Mathf.Min(inst.requireLevel, Mathf.Max(1, heroLevel));
        return inst;
    }

    /// <summary>最近一次生成稀有杖随机到的特性文案（弹窗展示用，形如「火焰伤害 9」）。</summary>
    public static string LastGrantedTraitText { get; private set; }

    /// <summary>
    /// 是否已拥有暮火之杖（法师开局据此替换初始武器）。
    /// 真源 = 档位 > 0；GrantKey 仅为旧档兼容（迁移在 SaveData.SyncRuntimeFromLists 里已把旧 Key 折成档位 3）。
    /// </summary>
    public static bool HasTwilightStaffOwned()
    {
        if (GetStaffTier() > 0) return true;
        var keys = SaveSystem.Instance?.Data?.logMileageGrantedKeys;
        return keys != null && keys.Contains(GrantKey);
    }

    /// <summary>暮火之杖特性池（各档位共用）：获得时随机附带其中 1 条（原兜底模板那 4 条移到这里随机发）。
    /// 【2026-10-20 主人拍板再平衡】魔攻 21→10（初始武器很快被掉落装替换，固定魔攻给高没意义）；
    /// 魔法强度 0.12→0.25（百分比乘区保值，魔攻越高越值钱）。</summary>
    static readonly AttrBonusData[] TwilightTraitPool =
    {
        new AttrBonusData { attrType = AttrType.MagicAttack, value = 10f, isPercent = false },
        // MagicPower 走加算口径（2026-10-10 主人拍板「+12% 魔法强度」改加算 0.12）
        new AttrBonusData { attrType = AttrType.MagicPower, value = 0.25f, isPercent = false },
        new AttrBonusData { attrType = AttrType.FireDamage, value = 8f, isPercent = false },
        new AttrBonusData { attrType = AttrType.AttackSpeed, value = 0.2f, isPercent = true },
    };

    static AttrBonusData CreateRandomTwilightTrait(EquipInstance inst)
    {
        var trait = TwilightTraitPool[UnityEngine.Random.Range(0, TwilightTraitPool.Length)];
        float mul = (1 + inst.star * 0.1f) * EquipDropRules.RarityBaseMul(inst.rarity);
        return new AttrBonusData
        {
            attrType = trait.attrType,
            value = trait.value * mul,
            isPercent = trait.isPercent
        };
    }

    /// <summary>
    /// 里程商店「暮火之杖」升阶唯一出口（2026-11-29 主人拍板：同一把武器重复购买逐档升阶）。
    /// 顺序：先发货（生成+穿上）→ 成功才扣点并写档位存档，失败不入账可重试。
    /// 职业门禁用法师唯一真源 PlayerJobDefs.GetSelected()，与面板置灰共用同一判据。
    /// </summary>
    public static bool TryUpgradeStaff(out string msg, out int newTier)
    {
        msg = null;
        newTier = 0;
        var data = SaveSystem.Instance?.Data;
        if (data == null) { msg = "存档未就绪"; return false; }
        if (PlayerJobDefs.GetSelected() != PlayerJobId.Mage) { msg = "只有法师可以兑换暮火之杖"; return false; }

        int cur = GetStaffTier();
        if (cur >= StaffTierMax) { msg = "暮火之杖已达最高品阶"; return false; }
        int next = cur + 1;
        int cost = CostForTier(next);
        if (AdventureLogMileage.Points < cost) { msg = $"里程点数不足（需{cost}）"; return false; }
        if (BattleBagSystem.Instance == null) { msg = "奖励发放失败，请稍后重试"; return false; }

        int lv = Hero.Instance != null ? Hero.Instance.level : 1;
        var inst = CreateTwilightStaff(lv, next);
        if (!BattleBagSystem.Instance.TryEquipDirect(inst))
        {
            msg = $"无法装备「{inst.equipName}」";
            return false;
        }

        // 发货成功才扣点 + 记账（与旧 Lv2 领奖同一口径：失败可重试）
        if (!AdventureLogMileage.TrySpendPoints(cost, save: false))
        {
            Debug.LogError($"[SpecialWeapons] 暮火之杖升阶发货成功但扣点失败（需{cost}）");
            msg = "扣点失败，请稍后重试";
            return false;
        }
        data.staffUpgradeTier = next;
        data.logMileageGrantedKeys ??= new HashSet<string>();
        data.logMileageGrantedKeys.Add(GrantKey);   // 兼容旧判定（开局重发等）
        SaveSystem.Instance.Save();
        RedDot.RefreshCommon();
        newTier = next;
        // 【修首购文案】cur=0 时 TierName 会把 0 钳成"普通"，旧写法会弹「暮火之杖从普通进化到普通」。
        // 首次购买只报「获得 白名」，第二档起才报「从X进化到Y」。
        msg = cur <= 0 ? $"获得{InstanceNameForTier(next)}"
                       : $"{DisplayName}从{TierName(cur)}进化到{TierName(next)}";
        UIManager.Instance?.ShowToast(msg);
        return true;
    }

    /// <summary>面板置灰 + 弹窗预览共用：当前能否再升一阶。</summary>
    public static bool CanUpgradeStaff(out string reason)
    {
        reason = null;
        var data = SaveSystem.Instance?.Data;
        if (data == null) { reason = "存档未就绪"; return false; }
        if (PlayerJobDefs.GetSelected() != PlayerJobId.Mage) { reason = "只有法师可以兑换暮火之杖"; return false; }
        int cur = GetStaffTier();
        if (cur >= StaffTierMax) { reason = "已达最高品阶"; return false; }
        int cost = CostForTier(cur + 1);
        if (AdventureLogMileage.Points < cost) { reason = $"里程点数不足（需{cost}）"; return false; }
        return true;
    }

    /// <summary>对目标的伤害倍率（仅主角装备暮火时）。</summary>
    public static float GetDamageMultiplier(UnitBase target)
    {
        if (!IsTwilightStaffEquipped()) return 1f;
        int ch = BattleManager.Instance != null ? BattleManager.Instance.CurrentChapter : 1;
        if (ch != 1) return 1f;

        float mul = Chapter1DamageMul;
        var mon = target as Monster;
        if (mon != null && mon.IsBossUnit)
            mul *= Chapter1BossExtraMul;
        return mul;
    }

    public static float GetFlatFireBonus()
    {
        return IsTwilightStaffEquipped() ? FlatFireOnHit : 0f;
    }

    // 2026-10-11 主人拍板：删除击杀 Toast「暮火正旺！」——玩家看不懂（「暮火」是暮光之杖的设定词，
    // 界面上没有任何地方告诉玩家这把杖叫暮火），击杀弹这句只会让人以为是 bug。
    // 原 TryFlavorToastOnKill() 与调用点（BattleManager.cs 击杀处理）已整段删除，不留开关。
}
