using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 玩家进战职业：玩家算队伍一员；决定默认技能与武器掉落池。
/// 展示字段以本类为准。player_jobs.csv 未启用（未 Cook），仅策划对照。
/// </summary>
public enum PlayerJobId
{
    SwordShield = 0,
    Berserker = 1,
    Ranger = 2,
    Mage = 3,
    Priest = 4,
    Heavy = 5
}

/// <summary>
/// 职业自带技能的演出类型。真源在 <see cref="PlayerJobDefs.Def.CareerSkillKind"/>，
/// 由 CareerSkillExecutor 按它分派演出，战斗层不再按职业枚举硬编码。
/// </summary>
public enum CareerSkillKind
{
    None = 0,
    Charge = 1,
    Scatter = 2,
    Orb = 3
}

public static class PlayerJobDefs
{
    public struct Def
    {
        public PlayerJobId Id;
        /// <summary>配置表职业ID，如 P001。</summary>
        public string ConfigId;
        public string DisplayName;
        public string DefaultSkillId;
        /// <summary>职业自带技能 id：普攻攒满自动释放，不占 4 槽、不进技能栏、不进抽卡池。空=该职业无自带技能。</summary>
        public string CareerSkillId;
        /// <summary>攒满所需普攻命中数；数值真源仍是 GameConfig.CAREER_*_HITS，这里只做职业登记不写第二份数值。</summary>
        public int CareerSkillHits;
        /// <summary>自带技能演出类型（决定 CareerSkillExecutor 走哪套演出）。</summary>
        public CareerSkillKind CareerSkillKind;
        public WeaponCombatTable.WeaponKind PrimaryWeapon;
        /// <summary>对应职业 101 佣兵 AssetId（武器外观/种类以此为准）。</summary>
        public string MercAssetId;
        public string Blurb;
        public string LongDesc;
        public string HpLabel;
        public string AtkLabel;
        /// <summary>操作难度档（高/中/低），UI 显示为「操控」。</summary>
        public string DiffLabel;
        /// <summary>推荐星数 1~3。</summary>
        public int RecommendStars;
        /// <summary>攻击距离标签：近/中/远（展示用；实战射程仍由武器决定）。</summary>
        public string RangeLabel;
        /// <summary>攻击方式文案（展示用）。</summary>
        public string AttackStyleLabel;
        /// <summary>解锁条件文案。</summary>
        public string UnlockLabel;
        /// <summary>Resources 下图标路径，缺资源时保留 prefab 图。</summary>
        public string IconResourcePath;
    }

    public static readonly Def[] All =
    {
        new Def
        {
            Id = PlayerJobId.SwordShield,
            ConfigId = "P001",
            DisplayName = "剑盾卫士",
            DefaultSkillId = "holy_barrier",
            CareerSkillId = "career_charge",
            CareerSkillHits = GameConfig.CAREER_CHARGE_HITS,
            CareerSkillKind = CareerSkillKind.Charge,
            PrimaryWeapon = WeaponCombatTable.WeaponKind.Sword,
            MercAssetId = "dunbing101",
            Blurb = "近战防御，保护队友",
            LongDesc = "近战防御型，能吸引敌人注意并保护队友，适合新手稳扎稳打。",
            HpLabel = "高",
            AtkLabel = "中",
            DiffLabel = "低",
            RecommendStars = 3,
            RangeLabel = "近",
            AttackStyleLabel = "近战普攻+格挡光环",
            UnlockLabel = "初始解锁",
            IconResourcePath = "UI/JobSelect/剑盾"
        },
        new Def
        {
            Id = PlayerJobId.Berserker,
            ConfigId = "P003",
            DisplayName = "狂战士",
            DefaultSkillId = "battle_surge",
            PrimaryWeapon = WeaponCombatTable.WeaponKind.Greatsword,
            MercAssetId = "kuangzhan101",
            Blurb = "近战爆发，贴身输出",
            LongDesc = "近战爆发型，攻击距离短但伤害极高，需要贴身输出。",
            HpLabel = "中",
            AtkLabel = "高",
            DiffLabel = "中",
            RecommendStars = 2,
            RangeLabel = "近",
            AttackStyleLabel = "近战普攻+嗜血被动",
            UnlockLabel = "初始解锁",
            IconResourcePath = "UI/JobSelect/狂战"
        },
        new Def
        {
            Id = PlayerJobId.Ranger,
            ConfigId = "P004",
            DisplayName = "游侠",
            DefaultSkillId = "deadly_focus",
            CareerSkillId = "career_scatter",
            CareerSkillHits = GameConfig.CAREER_SCATTER_HITS,
            CareerSkillKind = CareerSkillKind.Scatter,
            PrimaryWeapon = WeaponCombatTable.WeaponKind.Bow,
            MercAssetId = "gongshou101",
            Blurb = "远程物理，机动输出",
            LongDesc = "远程物理型，灵活机动，能在战斗中保持安全距离持续输出。",
            HpLabel = "中",
            AtkLabel = "中高",
            DiffLabel = "中",
            RecommendStars = 2,
            RangeLabel = "远",
            AttackStyleLabel = "远程普攻+穿透箭",
            UnlockLabel = "初始解锁",
            IconResourcePath = "UI/JobSelect/游侠"
        },
        new Def
        {
            Id = PlayerJobId.Mage,
            ConfigId = "P005",
            DisplayName = "法师",
            // 【2026-10-11 主人拍板】职业**不再白送初始技能**：
            // 原来本字段同时喂两条路 —— ① 本局首张技能卡保底（SlotMachineSystem.BuildGuaranteedSkillCard，已删）；
            // ② SetSelected 写进存档 selectedPlayerSkillId。
            // 现在 ① 没了，本字段只剩 ② —— 即局外技能选择界面（SkillSelectUI）的**预选项**，
            // 不再进战斗、不再参与局内抽卡。战斗侧技能只认 RunLoadout 的本局构筑。
            DefaultSkillId = "thunder_verdict",
            CareerSkillId = "career_orb",
            CareerSkillHits = GameConfig.CAREER_ORB_HITS,
            CareerSkillKind = CareerSkillKind.Orb,
            PrimaryWeapon = WeaponCombatTable.WeaponKind.Staff,
            MercAssetId = "fashi101",
            Blurb = "远程魔法，高伤脆弱",
            LongDesc = "远程魔法型，伤害高但身板脆，对走位和站位要求最高。",
            HpLabel = "低",
            AtkLabel = "高",
            DiffLabel = "高",
            RecommendStars = 1,
            RangeLabel = "远",
            AttackStyleLabel = "远程普攻+元素弹射",
            UnlockLabel = "初始解锁",
            IconResourcePath = "UI/JobSelect/法师"
        },
        new Def
        {
            Id = PlayerJobId.Priest,
            ConfigId = "P006",
            DisplayName = "牧师",
            DefaultSkillId = "heal_spring",
            PrimaryWeapon = WeaponCombatTable.WeaponKind.Staff,
            MercAssetId = "naima101",
            Blurb = "远程支援，治疗保障",
            LongDesc = "远程支援型，拥有强大的治疗能力，是团队中不可或缺的生存保障。",
            HpLabel = "高",
            AtkLabel = "低",
            DiffLabel = "低",
            RecommendStars = 3,
            RangeLabel = "中",
            AttackStyleLabel = "远程普攻+治疗光环",
            UnlockLabel = "初始解锁",
            IconResourcePath = "UI/JobSelect/牧师"
        },
        new Def
        {
            Id = PlayerJobId.Heavy,
            ConfigId = "P002",
            DisplayName = "重武者",
            DefaultSkillId = "gale_stance",
            // 【2026-10-11 主人拍板】重武者射程跟狂战一致，两档都压到 120px（1.20 单位）。
            // 原话先是「重武者的攻击范围有点远 要跟狂战和剑盾一致」，随后拍板「狂战和重武改成120」。
            // 旧值 Polearm=180px(1.80 单位) 是长柄档：比狂战远 25%、比剑盾 Sword=96px 远 87%，
            // 而近战怪只有 82px(0.82 单位)，玩家会觉得「站老远就开始打」。
            // 改 Greatsword 档后与狂战完全同档；攻速仍走大剑档 0.65（比长柄 0.75 更慢），保住「重武」手感。
            // 具体数值真源在 attack_range 表 weapon_greatsword（已改 144 → 120），本字段只决定**用哪一档**。
            // ⚠ 本字段同时是 ApplyForBattle 的 forceKind 与 CanDropForJob 的掉落过滤，
            // 改动后重武者掉落/起步判定由「长柄」变「大剑・双手斧・双手锤」，两处同值不许再分家。
            PrimaryWeapon = WeaponCombatTable.WeaponKind.Greatsword,
            MercAssetId = "zhongzhan101",
            Blurb = "近战控制，撞击眩晕",
            LongDesc = "近战控制型，移动撞击可眩晕敌人，擅长封锁路线和打断。",
            HpLabel = "高",
            AtkLabel = "中高",
            DiffLabel = "中",
            RecommendStars = 2,
            RangeLabel = "近",
            AttackStyleLabel = "近战普攻+撞击眩晕",
            UnlockLabel = "初始解锁",
            IconResourcePath = "UI/JobSelect/重武"
        }
    };

    /// <summary>
    /// 职业标美术源目录：编辑器直读此目录改图即时生效；真机走 Resources（见 Def.IconResourcePath）。
    /// ⚠ 这是**玩家职业立绘头像**（Assets/Art/UI/Icons/职业头像icon/），不是四分类徽标、
    /// 也不是 Assets/Art/UI/Icons/玩家职业icon/。左下角战斗 HUD 的职业分类 icon 请走
    /// <see cref="TryLoadCombatBadgeIcon"/>。
    /// </summary>
    public const string IconArtFolder = "Assets/Art/UI/Icons/职业头像icon/";

    /// <summary>
    /// 战斗头像框左下角的职业分类图（2026-09-17 用户指定）：Icons/职业icon 下的
    /// 防御 / 恢复 / 法术 / 物攻 四张（**佣兵四分类**那一套，玩家职业换算到四分类后取图）。
    /// 只给战斗 HUD 的职业 icon 位用；三选一卡面仍走 TryLoadJobIcon（玩家职业立绘头像），别混。
    ///
    /// 2026-09-26：路径口径统一收敛到 <see cref="JobIconResolver.CombatBadge"/>（职业图标的唯一入口，
    /// 先试 Icons/职业icon、再回退现有副本 Icons/Job），这里不再自己拼路径 —— 原来只认
    /// Icons/职业icon，而该目录没有 Resources 副本，导致取不到图、被回退成职业立绘头像，
    /// 正是主人说的「总和玩家职业icon搞混」。
    /// </summary>
    public static Sprite TryLoadCombatBadgeIcon(PlayerJobId id)
    {
        var def = Get(id);
        return JobIconResolver.CombatBadge(def.DisplayName);
    }

    /// <summary>
    /// 【2026-11-21 主人拍板】战斗 HUD <b>玩家槽</b>职业角标：显示玩家所选职业的专属 icon
    /// （UI/Icons/玩家职业icon/{剑盾,游侠,法师,...}，每职业各一张，能区分具体职业）。
    /// 与四分类徽标 <see cref="TryLoadCombatBadgeIcon"/> 分工：四分类只给佣兵槽用；玩家槽用本出口，
    /// 别再让游侠/狂战/重武都显示成同一把「物攻」剑（主人说的「职业角标没同步」就是这个）。
    /// 职业名取 <c>IconResourcePath</c> 末段，不写死；缺图 ReportMissing 露白框、不静默兜底。
    /// </summary>
    public static Sprite TryLoadPlayerJobIcon(PlayerJobId id)
    {
        string file = IconFileName(Get(id));
        if (string.IsNullOrEmpty(file)) return null;
        string path = "UI/Icons/玩家职业icon/" + file;
        var sp = Resources.Load<Sprite>(path);
        if (sp != null) return sp;
        DeviceParity.ReportMissing(path, "玩家职业角标");
        return null;
    }

    /// <summary>
    /// 职业标取图：编辑器优先读美术源目录 <see cref="IconArtFolder"/>，真机回退 Resources/UI/JobSelect/{名}。
    /// 只返回 Sprite，不改 UI 的尺寸与位置（Image 的 RectTransform / preserveAspect 由 prefab 决定）。
    /// </summary>
    public static Sprite TryLoadJobIcon(PlayerJobId id)
    {
        var def = Get(id);

        // 1) 美术源目录（Assets/Art/UI/Icons/职业头像icon/{名}.png）
        // 2026-09-28 主人拍板：编辑器不再兜底读美术源目录，一律走 Resources，缺图直接露白框。
#if UNITY_EDITOR
        if (DeviceParity.EditorFallbackEnabled)
        {
            string artFile = IconFileName(def);
            if (!string.IsNullOrEmpty(artFile))
            {
                var art = LoadArtIcon(artFile);
                if (art != null) return art;
            }
        }
#endif

        // 2) Resources 拷贝（真机 / 打包）
        if (string.IsNullOrEmpty(def.IconResourcePath)) return null;
        var sp = Resources.Load<Sprite>(def.IconResourcePath);
        if (sp != null) return sp;
        DeviceParity.ReportMissing(def.IconResourcePath, "职业头像图标");
        // 整图未切 Sprite 时尝试 Texture → 临时 Sprite（仅兜底）
        var tex = Resources.Load<Texture2D>(def.IconResourcePath);
        if (tex == null) return null;
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
    }

    /// <summary>职业标文件名：取 IconResourcePath 末段（如 "UI/JobSelect/剑盾" → "剑盾"）。</summary>
    static string IconFileName(Def def)
    {
        if (string.IsNullOrEmpty(def.IconResourcePath)) return null;
        int slash = def.IconResourcePath.LastIndexOf('/');
        return slash >= 0 ? def.IconResourcePath.Substring(slash + 1) : def.IconResourcePath;
    }

#if UNITY_EDITOR
    static Sprite LoadArtIcon(string file)
    {
        string path = IconArtFolder + file + ".png";
        var sp = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sp != null) return sp;
        // 图集 / 多子图：取其中第一个 Sprite
        var all = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path);
        if (all != null)
        {
            for (int i = 0; i < all.Length; i++)
                if (all[i] is Sprite s) return s;
        }
        // 仅 Texture2D（未切成 Sprite）时临时补一个
        var tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (tex != null)
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        return null;
    }
#endif

    /// <summary>
    /// 【2026-10-11 主人拍板】**当前开放给玩家选的职业**：剑盾卫士 / 法师 / 游侠。
    ///
    /// <para>⚠ 为什么不是从 <see cref="All"/> 里删掉另外三个：<c>Get(PlayerJobId)</c> 用
    /// <c>(int)id</c> 直接当下标取 <c>All[i]</c>，删数组项会让**枚举值与下标错位**，
    /// 存档里的 selectedPlayerJobId 也就全乱了。所以 All 原样保留 6 个（只是不进选择池），
    /// 开 / 关职业只改这一处数组。</para>
    /// </summary>
    public static readonly PlayerJobId[] Playable =
    {
        PlayerJobId.SwordShield,
        PlayerJobId.Mage,
        PlayerJobId.Ranger
    };

    /// <summary>这个职业现在开不开放（选择池 / 存档回退的唯一判据）。</summary>
    public static bool IsPlayable(PlayerJobId id)
    {
        for (int i = 0; i < Playable.Length; i++)
            if (Playable[i] == id) return true;
        return false;
    }

    public static Def Get(PlayerJobId id)
    {
        int i = (int)id;
        if (i < 0 || i >= All.Length) return All[0];
        return All[i];
    }

    /// <summary>存档里选了已下架的职业只报一次，别每次读档刷屏。</summary>
    static bool _unplayableWarned;

    public static PlayerJobId GetSelected()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return PlayerJobId.SwordShield;
        int v = data.selectedPlayerJobId;
        if (v < 0 || v >= All.Length) return PlayerJobId.SwordShield;
        var id = (PlayerJobId)v;
        // 存档里选了已下架的职业（如狂战 / 牧师 / 重武）→ 回退剑盾，并报出来让主人看见
        if (!IsPlayable(id))
        {
            if (!_unplayableWarned)
            {
                _unplayableWarned = true;
                Debug.LogWarning($"[PlayerJobDefs] 存档选的职业 {id} 已下架（当前只开放 剑盾/法师/游侠），已回退剑盾卫士");
            }
            return PlayerJobId.SwordShield;
        }
        return id;
    }

    /// <summary>
    /// 是否近战职业（2026-09-15）。近战 = 剑盾卫士 / 狂战士 / 重武者，
    /// 远程 = 游侠 / 法师 / 牧师。用于过滤 meleeOnly 的技能（避免脆皮远程拿到冲锋类技能），
    /// 也决定 AOE 能不能隔着距离砸。
    /// </summary>
    public static bool IsMelee(PlayerJobId job)
    {
        return job == PlayerJobId.SwordShield
            || job == PlayerJobId.Berserker
            || job == PlayerJobId.Heavy;
    }

    /// <summary>当前所选职业是否近战。</summary>
    public static bool IsSelectedMelee() => IsMelee(GetSelected());

    public static void SetSelected(PlayerJobId id)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.selectedPlayerJobId = (int)id;
        var def = Get(id);
        if (!string.IsNullOrEmpty(def.DefaultSkillId))
            data.selectedPlayerSkillId = def.DefaultSkillId;
        SaveSystem.Instance?.Save();
    }

    public static bool TemplateMatchesJob(EquipTemplate tpl, PlayerJobId job)
    {
        if (tpl == null) return false;
        // 非武器：通用可掉
        if (tpl.slotType != EquipSlotType.MainHand && tpl.slotType != EquipSlotType.OffHand)
            return true;
        if (tpl.weaponType == WeaponType.None && IsShieldTemplate(tpl))
            return job == PlayerJobId.SwordShield;
        if (tpl.weaponType == WeaponType.None)
            return true;
        var kind = WeaponCombatTable.ResolveKind(tpl);
        var want = Get(job).PrimaryWeapon;
        if (kind == want) return true;
        // 剑盾也可掉盾；狂战也可掉双手斧类（已归 Greatsword）
        if (job == PlayerJobId.SwordShield && kind == WeaponCombatTable.WeaponKind.Shield)
            return true;
        return false;
    }

    /// <summary>是否真盾牌模板。【2026-10-19 改 public】副手抽奖池要靠它挡防具
    /// （防具 weaponType 也是 None，只挡武器挡不住），RiftEquipGenerator 副手分支复用本判定。</summary>
    public static bool IsShieldTemplate(EquipTemplate t)
    {
        if (t == null) return false;
        if (t.slotType == EquipSlotType.OffHand && t.weaponType == WeaponType.None) return true;
        string n = (t.spumName ?? t.iconFileName ?? t.templateId ?? "").ToLowerInvariant();
        return n.Contains("shield") || n.Contains("盾");
    }

    struct JobWeaponKit
    {
        public string MainTemplateId;
        public string OffTemplateId;
        /// <summary>无模板时强制的 SPUM 名（法师 Ward_1）。</summary>
        public string MainSpumOverride;
        public bool ForceMainOneHand;
        /// <summary>游侠弓等双手武器。</summary>
        public bool ForceMainTwoHand;
        public bool ForceOffHand;
    }

    /// <summary>
    /// 各职业对应 *101 佣兵预制体上的武器套。
    /// 2026-09-26：主/副手模板 id 改读 player_job_base_stats 表的「主手模板ID / 副手模板ID」
    /// 两列（<see cref="PlayerJobBaseStats.Row.StarterMainTemplateId"/>），表里没配才用下面的写死值兜底。
    /// 以后调起步装备只改表，不再动这里。
    /// </summary>
    static JobWeaponKit GetJobWeaponKit(PlayerJobId job)
    {
        PlayerJobBaseStats.TryGet(job, out PlayerJobBaseStats.Row row);
        switch (job)
        {
            case PlayerJobId.SwordShield:
                return new JobWeaponKit
                {
                    // 2026-09-27 主人拍板（口述规则）：「把每个职业佣兵编号 101 的武器当做该玩家职业的初始装备」。
                    // 剑盾对应 dunbing101（老盾）。2026-09-27 主人再拍板：老盾的主手换成 Sword_1（Legacy/6_Weapons/0_Sword，
                    // 真正的剑形图），玩家剑盾同步用 equip_sword_1（spumName=Sword_1，ATK 5 / 攻距 96 / 1x2，与旧的 04 数值相同）。
                    // 旧值 equip_new_weapon_04 的图 New_Weapon_04 在 8_Weapons/2_Axe，画的是斧子形 —— 名字叫「守夜钢剑」但外观是斧，
                    // 这套名字错配的根因在 EquipNameGen.TempName（按 id 猜名字），已一并修掉。
                    // 表（player_job_base_stats 主手模板ID）与这里必须同值：两处不一致 = 表一丢/没 Cook 就换外观。
                    MainTemplateId = KitTemplate(row.StarterMainTemplateId, "equip_sword_1"),
                    // 2026-10-05 主人拍板：剑盾起步的盾是「木制圆盾」equip_shield_1（spumName/icon = Shield_1）。
                    // 旧值 equip_steelshield1 是钢盾，档位太高，不该出现在起步套里。
                    // 表（player_job_base_stats 副手模板ID）与这里必须同值，两处都改。
                    OffTemplateId = KitTemplate(row.StarterOffTemplateId, "equip_shield_1"),
                    ForceMainOneHand = true
                };
            case PlayerJobId.Berserker:
                return new JobWeaponKit
                {
                    // 双持：主副手同款「裂空细剑」（New_Weapon_06 → Sword 档）。
                    // 原副手 equip_new_weapon_09 的 spum 是 New_Weapon_09，被判成 Polearm（长柄），不是剑。
                    MainTemplateId = KitTemplate(row.StarterMainTemplateId, "equip_new_weapon_06"),
                    OffTemplateId = KitTemplate(row.StarterOffTemplateId, "equip_new_weapon_06"),
                    ForceMainOneHand = true,
                    ForceOffHand = true
                };
            case PlayerJobId.Ranger:
                return new JobWeaponKit
                {
                    MainTemplateId = KitTemplate(row.StarterMainTemplateId, "equip_new_weapon_12"),
                    ForceMainTwoHand = true
                };
            case PlayerJobId.Mage:
                return new JobWeaponKit
                {
                    // 2026-09-27 主人拍板「摘掉补丁」：暮火之杖的 spum 已真源对齐为 New_Weapon_03（5_Wand 法杖图），
                    // 不再需要 MainSpumOverride="Ward_1" 盖一层 —— 否则图标是 New_Weapon_03、手上却是 Ward_1，
                    // 又变回「两个入口各说一套」。外观唯一真源 = weapon_twilight_staff.asset 的 spumName。
                    MainTemplateId = KitTemplate(row.StarterMainTemplateId, "weapon_twilight_staff"),
                    ForceMainOneHand = true
                };
            case PlayerJobId.Priest:
                return new JobWeaponKit
                {
                    // 2026-09-27 主人拍板：牧师也按「101 佣兵的武器」来 —— naima101（H011 路加）手上的是 New_Weapon_07（8_Mace 钉锤），
                    // 所以主手用 equip_magic_weapon_07（New_Weapon_07 的魔法版，weaponAttackType=1，名字「灰烬钉锤·魔」）。
                    // 两处必须同值，别再退回 equip_magic_weapon_03 / 物理那把 equip_new_weapon_03。
                    MainTemplateId = KitTemplate(row.StarterMainTemplateId, "equip_magic_weapon_07"),
                    ForceMainOneHand = true
                };
            case PlayerJobId.Heavy:
                // 起步主手改为 WP102 碎岩战锤（equip_f_sr_hammer）；表丢了也兜底发锤，不退回斧子
                return new JobWeaponKit { MainTemplateId = KitTemplate(row.StarterMainTemplateId, "equip_f_sr_hammer") };
            default:
                // 与 SwordShield 同值（equip_sword_1）：语义是「同职业 101 佣兵的武器」，别再单方面写成别的
                return new JobWeaponKit { MainTemplateId = KitTemplate(row.StarterMainTemplateId, "equip_sword_1") };
        }
    }

    /// <summary>
    /// 【角色界面职业装备栏】起步套主/副手模板 id 的唯一出口：复用内部 <see cref="GetJobWeaponKit"/>，
    /// 绝不另写一份写死值（红线：三职业各自一套，切换严格按 job 取，不能串）。
    /// 表优先、写死值兜底的口径与开战发装完全一致。
    /// </summary>
    public static void GetJobStarterTemplateIds(PlayerJobId job, out string mainId, out string offId)
    {
        var kit = GetJobWeaponKit(job);
        mainId = kit.MainTemplateId;
        offId = kit.OffTemplateId;
    }

    /// <summary>
    /// 由起步模板 id 生成白装 0 星实例（复用全项目唯一口径 GenerateFromTemplate）。
    /// 【2026-12-26】从 CharacterEquipBar.MakeStarterInstance 上移：角色页装备栏显示与城镇战力
    /// （<see cref="PowerCalc.TownPlayerPower"/>）共用同一个起步套实例出口，禁止各写一份。
    /// 仅校准主攻击属性键到该职业（生成器用全局当前职业攻击键，切职业预览/城镇口径会错位）。
    /// </summary>
    public static EquipInstance CreateStarterInstance(PlayerJobId job, string templateId)
    {
        if (string.IsNullOrEmpty(templateId)) return null;
        try
        {
            var cfg = ConfigManager.Instance;
            var tpl = cfg != null ? cfg.GetEquipTemplate(templateId) : null;
            if (tpl == null)
            {
                Debug.LogError($"[PlayerJobDefs] 找不到起步装备模板 {templateId}");
                return null;
            }
            int lv = LevelSystem.CurrentLevel;
            var inst = EquipInstance.GenerateFromTemplate(tpl, 0, lv, true, Rarity.Common);
            if (inst == null) return null;
            var want = PlayerJobBaseStats.AttackAttrOf(job);
            for (int i = 0; i < inst.attrBonus.Count; i++)
            {
                var b = inst.attrBonus[i];
                if (b == null) continue;
                if (b.attrType == AttrType.Attack && want == AttrType.MagicAttack)
                    b.attrType = AttrType.MagicAttack;
                else if (b.attrType == AttrType.MagicAttack && want == AttrType.Attack)
                    b.attrType = AttrType.Attack;
            }
            return inst;
        }
        catch (System.Exception e)
        {
            // 不兜底：出错要让主人看得见；但别让整条栏崩
            Debug.LogError($"[PlayerJobDefs] 生成起步装备实例失败 {templateId}: {e.Message}");
            return null;
        }
    }

    /// <summary>表里的起步武器模板 id 优先；表没配（缺列/空）才用写死值。</summary>
    static string KitTemplate(string tableId, string fallback)
    {
        return !string.IsNullOrEmpty(tableId) ? tableId : fallback;
    }

    /// <summary>
    /// 【2026-11-14 主人需求「购买了商店的装备后应该直接替换到角色界面的装备栏」】
    /// 该职业开战<b>实际会穿的专属武器</b>（商店购买 / 里程领取 / 赛季冠军那几类），没有则返回 null。
    ///
    /// <para>🔴 优先级必须与 <see cref="ApplyForBattle"/> 的主/副手分支逐条对齐，改任何一边都要同步另一边：<br/>
    /// 主手：竞技场冠军武器 → 稀有·暮火之杖（法师）→ 逐风长弓（游侠）→ 起步套；<br/>
    /// 副手：竞技场冠军盾（剑盾）→ 稀有·钢骨盾（剑盾）→ 起步套。</para>
    /// <para>本方法只做<b>查询与实例生成</b>，不写存档、不碰 BattleBagSystem（战斗发装仍走 ApplyForBattle 唯一出口），
    /// 供角色页装备栏显示用，保证「买完/领完 → 装备栏立刻换掉起步白装」。</para>
    /// <para>【2026-12-27】实现统一转发 <see cref="GetCanonicalStartupOverrideWeapon"/>（标准实例缓存 + 深拷贝），
    /// 与城镇战力 / 开战发装同一份掷点，避免旧入口再生成一份随机实例导致数值分叉。</para>
    /// </summary>
    public static EquipInstance CreateStartupOverrideWeapon(PlayerJobId job, bool offHand)
        => GetCanonicalStartupOverrideWeapon(job, offHand);

    // ============================================================
    // 【2026-12-27 战力口径统一】城镇战力与开战发装共用的「标准装备实例」母本缓存
    //   背景：冒险页「我方战力」（PowerCalc.TownTeamPower）与进战斗后的战力 HUD
    //   （RunLoadout.TotalPower）必须同一个数字，但起步套 / 专属武器（冠军、暮火、逐风、钢骨盾）
    //   原来是 GenerateFromTemplate 每次调用重掷星级/词条/特性，城镇读一份、开战又生成一份 → 必然对不上。
    //   现在统一从这里取：母本按「类型|职业|模板|档位|等级」缓存掷点结果，取出返回深拷贝
    //   （战斗会改 requireLevel/slotType/weaponHand，不能污染母本）。等级真源一律 LevelSystem.CurrentLevel
    //   （开战 ApplyForBattle 跑在 RestoreHeroProgress 之前，Hero.level 此时还是 1，不能用它）。
    // ============================================================
    static readonly Dictionary<string, EquipInstance> _canonicalGearCache = new Dictionary<string, EquipInstance>();

    static EquipInstance GetOrCreateCanonical(string key, System.Func<EquipInstance> build)
    {
        if (!_canonicalGearCache.TryGetValue(key, out var src) || src == null)
        {
            src = build();
            if (src == null) return null;
            _canonicalGearCache[key] = src;
        }
        return src.CloneForUse();
    }

    /// <summary>起步白装标准实例（按已解析模板；深拷贝）。城镇 BuildTownEquipSet 与开战 GrantAndEquipWeapon 共用。</summary>
    public static EquipInstance GetCanonicalStarterInstance(PlayerJobId job, EquipTemplate tpl)
    {
        if (tpl == null) return null;
        int lv = LevelSystem.CurrentLevel;
        string key = "K|" + (int)job + "|" + tpl.templateId + "|" + lv;
        return GetOrCreateCanonical(key, () => CreateStarterInstance(job, tpl.templateId));
    }

    /// <summary>起步白装标准实例（按槽位解析模板，解析链与开战 ResolveKitTemplate 完全一致；深拷贝）。</summary>
    public static EquipInstance GetCanonicalStarterInstance(PlayerJobId job, bool offHand)
    {
        var kit = GetJobWeaponKit(job);
        if (offHand)
        {
            if (string.IsNullOrEmpty(kit.OffTemplateId)) return null;
            return GetCanonicalStarterInstance(job, ResolveKitTemplate(kit.OffTemplateId, null));
        }
        if (string.IsNullOrEmpty(kit.MainTemplateId) && string.IsNullOrEmpty(kit.MainSpumOverride)) return null;
        return GetCanonicalStarterInstance(job, ResolveKitTemplate(kit.MainTemplateId, kit.MainSpumOverride));
    }

    /// <summary>竞技场冠军武器/冠军盾标准实例（深拷贝）。</summary>
    public static EquipInstance GetCanonicalArenaWeapon(PlayerJobId job, EquipTemplate arenaTpl, bool offHand)
    {
        if (arenaTpl == null) return null;
        int lv = LevelSystem.CurrentLevel;
        var jobKind = Get(job).PrimaryWeapon;
        string key = "A|" + (int)job + "|" + (offHand ? 1 : 0) + "|" + arenaTpl.templateId + "|" + lv;
        return GetOrCreateCanonical(key, () => ArenaSeasonWeapons.CreateBattleInstance(arenaTpl, jobKind, lv));
    }

    /// <summary>里程奖励·稀有钢骨盾标准实例（深拷贝，键含档位）。</summary>
    public static EquipInstance GetCanonicalMilestoneShield()
    {
        int lv = LevelSystem.CurrentLevel;
        int tier = AdventureLogMileage.GetMilestoneTier(AdventureLogMileage.ShieldGrantKey);
        string key = "MS|" + tier + "|" + lv;
        return GetOrCreateCanonical(key, () => AdventureLogMileage.CreateShieldBattleInstance(lv));
    }

    /// <summary>稀有·暮火之杖标准实例（深拷贝，键含档位）。</summary>
    public static EquipInstance GetCanonicalTwilightStaff()
    {
        int lv = LevelSystem.CurrentLevel;
        int tier = SpecialWeapons.GetStaffTier();
        string key = "TS|" + tier + "|" + lv;
        return GetOrCreateCanonical(key, () => SpecialWeapons.CreateTwilightStaff(lv));
    }

    /// <summary>竞技场商店·逐风长弓标准实例（深拷贝）。</summary>
    public static EquipInstance GetCanonicalArenaBow(PlayerJobId job, EquipTemplate bowTpl)
    {
        if (bowTpl == null) return null;
        int lv = LevelSystem.CurrentLevel;
        var jobKind = Get(job).PrimaryWeapon;
        string key = "AB|" + (int)job + "|" + bowTpl.templateId + "|" + lv;
        return GetOrCreateCanonical(key, () => ArenaShopGoods.CreateBowBattleInstance(bowTpl, jobKind, lv));
    }

    /// <summary>
    /// 城镇口径「开战实际会穿的专属武器」：优先级与 <see cref="ApplyForBattle"/> 逐条对齐
    /// （冠军 → 副手钢骨盾 / 法师暮火之杖 / 游侠逐风长弓），返回标准实例深拷贝；没有则 null。
    /// </summary>
    public static EquipInstance GetCanonicalStartupOverrideWeapon(PlayerJobId job, bool offHand)
    {
        var data = SaveSystem.Instance?.Data;
        var arenaTpl = ArenaSeasonWeapons.OwnedTemplateForJob(data, job, offHand);
        if (arenaTpl != null) return GetCanonicalArenaWeapon(job, arenaTpl, offHand);
        if (offHand)
        {
            if (job == PlayerJobId.SwordShield && AdventureLogMileage.HasShieldMilestoneOwned())
                return GetCanonicalMilestoneShield();
            return null;
        }
        if (job == PlayerJobId.Mage && SpecialWeapons.HasTwilightStaffOwned())
            return GetCanonicalTwilightStaff();
        if (job == PlayerJobId.Ranger && ArenaShopGoods.HasBowOwned(data))
            return GetCanonicalArenaBow(job, ArenaShopGoods.BowTemplate());
        return null;
    }

    /// <summary>
    /// 【2026-12-27 修「法师进战拿剑」】开战发装专用：标准实例按 LevelSystem.CurrentLevel 生成（12-27 战力口径统一），
    /// 但 ApplyForBattle 跑在 RestoreHeroProgress 之前、Hero.level 此时恒为 1 —— requireLevel 只要 &gt;1，
    /// 就会被 BattleBagSystem.EquipItem 的等级校验挡下 → 主手槽空 → 进战走破损木剑兜底（全职业都会中招，非剑盾最明显）。
    /// 开战发放的起步/专属武器不做等级门槛，统一置 1 再交给 TryEquipDirect。
    /// </summary>
    static EquipInstance ForBattleGrant(EquipInstance inst)
    {
        if (inst != null) inst.requireLevel = 1;
        return inst;
    }

    /// <summary>
    /// 开战：按所选职业对应 101 佣兵武器套写死发装（不含护甲），装备后 RefreshCostume。
    /// </summary>
    public static void ApplyForBattle()
    {
        PlayerJobBaseStats.EnsureLoaded();
        var job = GetSelected();
        var def = Get(job);
        var data = SaveSystem.Instance?.Data;
        if (data != null && !string.IsNullOrEmpty(def.DefaultSkillId))
        {
            data.selectedPlayerSkillId = def.DefaultSkillId;
            SaveSystem.Instance?.Save();
        }

        var bag = BattleBagSystem.Instance;
        if (bag == null)
        {
            Debug.LogWarning("[PlayerJobDefs] ApplyForBattle: BattleBagSystem 为空");
            return;
        }

        var kit = GetJobWeaponKit(job);
        bool granted = false;   // 暂时只记不发（不再用于提示），留着备用
        var jobKind = def.PrimaryWeapon;

        // 【2026-10-29 晚主人拍板】竞技场赛季冠军限定武器：仓库里拥有与本职业匹配的 →
        // 开局直接发传奇品质实例替换初始主手（只有竞技场冠军拿得到）。
        // 【2026-11-11 主人拍板「剑盾可以有剑和盾」】冠军之盾（副手）替换初始副手，主手照常发初始武器；
        //   同职业同槽拥有多把取最新一把；冠军盾优先于里程钢骨盾（传奇 > 稀有）。
        // 装备失败只报错不回退旧初始武器（照暮火之杖口径：不兜底，出错要看得见）。
        bool arenaStartReplaced = false;   // 主手被冠军武器占用
        bool arenaOffReplaced = false;     // 副手被冠军之盾占用
        var arenaMainTpl = ArenaSeasonWeapons.OwnedTemplateForJob(data, job, offHand: false);
        if (arenaMainTpl != null)
        {
            // 【2026-12-27】改走标准实例缓存：与城镇战力读的是同一份掷点（深拷贝，等级=LevelSystem.CurrentLevel）
            var arenaInst = ForBattleGrant(GetCanonicalArenaWeapon(job, arenaMainTpl, offHand: false));
            if (arenaInst != null && bag.TryEquipDirect(arenaInst, countsAsObtain: false))
                arenaStartReplaced = true;
            else
                Debug.LogError("[PlayerJobDefs] 竞技场冠军武器开局装备失败，本局主手为空（不回退初始武器）");
        }
        var arenaOffTpl = job == PlayerJobId.SwordShield
            ? ArenaSeasonWeapons.OwnedTemplateForJob(data, job, offHand: true)
            : null;
        if (arenaOffTpl != null)
        {
            var arenaOffInst = ForBattleGrant(GetCanonicalArenaWeapon(job, arenaOffTpl, offHand: true));
            if (arenaOffInst != null && bag.TryEquipDirect(arenaOffInst, countsAsObtain: false))
                arenaOffReplaced = true;
            else
                Debug.LogError("[PlayerJobDefs] 竞技场冠军之盾开局装备失败，本局副手为空（不回退初始副手）");
        }

        // 先发主手（会清对应槽）；再发副手。
        // 【2026-10-20 主人拍板】已获得稀有·暮火之杖 → 法师初始武器永久替换为稀有版：
        // 每局开局直接发「稀有·暮火之杖」（随机特性随局重掷），旧初始白杖不再出现；
        // 装备失败只报错不回退旧杖（不兜底，出错要看得见）。
        bool twilightStartReplaced = !arenaStartReplaced && job == PlayerJobId.Mage && SpecialWeapons.HasTwilightStaffOwned();
        if (twilightStartReplaced)
        {
            var twilightInst = ForBattleGrant(GetCanonicalTwilightStaff());
            if (twilightInst != null && bag.TryEquipDirect(twilightInst, countsAsObtain: false))
                granted = true;
            else
                Debug.LogError("[PlayerJobDefs] 稀有·暮火之杖开局装备失败，本局主手为空（不回退旧初始武器）");
        }
        // 【2026-10-30 竞技场商店】限定稀有弓「逐风长弓」：购买记录在档（arenaShopBowId）→
        // 游侠开局发稀有品质实例替换初始主手（随机词条随局重掷，照暮火之杖口径）；
        // 冠军武器优先（传奇档优先于商店稀有档）。装备失败只报错不回退初始武器（不兜底，出错要看得见）。
        else if (!arenaStartReplaced && job == PlayerJobId.Ranger && ArenaShopGoods.HasBowOwned(data))
        {
            var bowTpl = ArenaShopGoods.BowTemplate();
            var bowInst = ForBattleGrant(GetCanonicalArenaBow(job, bowTpl));
            if (bowInst != null && bag.TryEquipDirect(bowInst, countsAsObtain: false))
                granted = true;
            else
                Debug.LogError("[PlayerJobDefs] 逐风长弓开局装备失败，本局主手为空（不回退初始武器）");
        }
        else if (!arenaStartReplaced && !twilightStartReplaced && !(job == PlayerJobId.Ranger && ArenaShopGoods.HasBowOwned(data)) && (!string.IsNullOrEmpty(kit.MainTemplateId) || !string.IsNullOrEmpty(kit.MainSpumOverride)))
        {
            var mainTpl = ResolveKitTemplate(kit.MainTemplateId, kit.MainSpumOverride);
            if (mainTpl != null)
                granted |= GrantAndEquipWeapon(bag, mainTpl, kit.ForceMainOneHand, kit.ForceMainTwoHand, forceOffHand: false, kit.MainSpumOverride, forceKind: jobKind);
            else
                Debug.LogWarning($"[PlayerJobDefs] 主手模板缺失: id={kit.MainTemplateId} spum={kit.MainSpumOverride}");
        }

        // 【2026-11-02 主人拍板】里程奖励·稀有钢骨盾：已领取（logMileageGrantedKeys 含 special:rare_shield）
        // 且当前职业=剑盾 → 开局直接发稀有盾替换初始副手（照暮火之杖口径：随机词条随局重掷，
        // 生成与领取共用 AdventureLogMileage.CreateMilestoneInstance 同一出口，属性不分叉；
        // 装备失败只报错不回退初始副手。盾只在剑盾职业生效，其他职业不发）。
        bool mileageShieldReplaced = false;
        if (job == PlayerJobId.SwordShield && !arenaOffReplaced && AdventureLogMileage.HasShieldMilestoneOwned())   // 冠军盾优先
        {
            var shieldInst = ForBattleGrant(GetCanonicalMilestoneShield());
            if (shieldInst != null && bag.TryEquipDirect(shieldInst, countsAsObtain: false))
                mileageShieldReplaced = true;
            else
                Debug.LogError("[PlayerJobDefs] 稀有·钢骨盾开局装备失败，本局副手为空（不回退初始副手）");
        }

        if (!mileageShieldReplaced && !arenaOffReplaced && !string.IsNullOrEmpty(kit.OffTemplateId))
        {
            var offTpl = ResolveKitTemplate(kit.OffTemplateId, null);
            if (offTpl != null)
                granted |= GrantAndEquipWeapon(bag, offTpl, forceOneHand: true, forceTwoHand: false, forceOffHand: kit.ForceOffHand || IsShieldTemplate(offTpl), spumOverride: null);
            else
                Debug.LogWarning($"[PlayerJobDefs] 副手模板缺失: id={kit.OffTemplateId}");
        }

        // 【T3 2026-11-19《装备持久化与抽奖递进》】持久装备进战注入（独立段，非主手 if/else 链）：
        // 设计意图——起步/奖励发装链（冠军武器/暮火之杖/商店弓/起步主手；冠军盾/里程盾/起步副手）完全保持原样；
        // 本段放在副手盾 if 之后、RecalcAttr 之前无条件执行（守卫仅「池中有无当前职业件」），
        // 逐件按槽位覆盖对应起步/奖励件——这些都是每局重新生成的实例，被顶掉分解是安全的。
        // TryEquipDirect 内部已解析槽位（双手武器清主副手、防具按自身 slotType），外层不再重复判槽。
        // job=-1 的奖励装备不走本路（有专属 branch）；还原失败 LogError 暴露，不静默兜底、不回退旧武器；
        // countsAsObtain:false 不触发获得 Toast / 二次计账。
        if (data?.legacyEquipPool != null
            && data.legacyEquipPool.Exists(d => d != null && d.job == (int)job && d.job >= 0))
        {
            int persistentLv = Hero.Instance != null ? Hero.Instance.level : 1;
            int injectedCount = 0;
            var persistentPool = data.legacyEquipPool;
            for (int pi = 0; pi < persistentPool.Count; pi++)
            {
                var rec = persistentPool[pi];
                if (rec == null || rec.job != (int)job || rec.job < 0) continue;
                // 【2026-12-24 显式穿戴体系】只注入穿戴件（tags:worn）；抽到但还在随身仓库的未穿戴件不带进战斗。
                if (!TownEquipWearSystem.ShouldInjectToBattle(rec)) continue;
                var inst = PersistentEquipConverter.FromPersistent(rec);
                if (inst == null)
                {
                    Debug.LogError($"[PlayerJobDefs] 持久装备还原失败（模板缺失/异常）: equipId={rec.equipId}, job={rec.job}，本件跳过（不回退旧武器）");
                    continue;
                }
                // 照职业起步武器口径钳等级：requireLevel 高于英雄等级会被 EquipItem 挡下导致空槽
                inst.requireLevel = Mathf.Min(inst.requireLevel, Mathf.Max(1, persistentLv));
                if (bag.TryEquipDirect(inst, countsAsObtain: false))
                    injectedCount++;
                else
                    Debug.LogError($"[PlayerJobDefs] 持久装备开局装备失败: equipId={rec.equipId}, job={rec.job}");
            }
            if (injectedCount > 0)
                Debug.Log($"[PlayerJobDefs] 持久装备进战注入完成: job={job}, 件数={injectedCount}");
        }

        Hero.Instance?.RecalcAttr();
        var costume = Hero.Instance?.costumeManager;
        if (costume != null)
        {
            costume.EnsureRigReady();
            costume.RefreshCostume();
        }
        if (Hero.Instance != null && Hero.Instance.attr != null)
            Hero.Instance.currentHp = Hero.Instance.attr.GetAttr(AttrType.MaxHp);
        PlayerPassiveCombat.EnsureOn(Hero.Instance);
        // 【2026-10-09 主人拍板】职业起步武器每局开场自动重发一套，这是默认的、每局都会做的事；
        // 主人确认「每局重置」就是预期行为，不需要再提示玩家，故取消这条 Toast。
        // （先注释不删，发武器的逻辑一个字不动）
        // if (granted)
        //     UIManager.Instance?.ShowToast($"已获得{def.DisplayName}武器");
    }

    static EquipTemplate ResolveKitTemplate(string templateId, string spumFallback)
    {
        if (!string.IsNullOrEmpty(templateId))
        {
            var t = LoadEquipTemplate(templateId);
            if (t != null) return t;
        }
        // 法师 Ward_1 无独立模板：用任意 Staff 壳
        if (!string.IsNullOrEmpty(spumFallback))
        {
            var cfg = ConfigManager.Instance;
            if (cfg != null)
            {
                var staff = cfg.FindWeaponTemplateByKind(WeaponCombatTable.WeaponKind.Staff);
                if (staff != null) return staff;
            }
            return LoadEquipTemplate("equip_new_weapon_03");
        }
        return null;
    }

    static EquipTemplate LoadEquipTemplate(string templateId)
    {
        if (string.IsNullOrEmpty(templateId)) return null;
        var cfg = ConfigManager.Instance;
        if (cfg != null)
        {
            var t = cfg.GetEquipTemplate(templateId);
            if (t != null) return t;
        }
        var loaded = Resources.Load<EquipTemplate>(ContentPaths.Config.Equips + "/" + templateId);
        if (loaded != null)
        {
            loaded.ResolveIcon();
            cfg?.RegisterRuntimeEquip(loaded);
        }
        return loaded;
    }

    static bool GrantAndEquipWeapon(
        BattleBagSystem bag,
        EquipTemplate tpl,
        bool forceOneHand,
        bool forceTwoHand,
        bool forceOffHand,
        string spumOverride,
        WeaponCombatTable.WeaponKind? forceKind = null)
    {
        if (tpl == null || bag == null) return false;
        // 【2026-12-27】改走标准实例缓存：与城镇 BuildTownEquipSet 同一份掷点（深拷贝），
        // 避免每局重掷星级/词条导致进本战力与冒险页「我方战力」对不上。
        var inst = GetCanonicalStarterInstance(GetSelected(), tpl);
        if (inst == null)
        {
            Debug.LogWarning($"[PlayerJobDefs] GenerateFromTemplate 失败: {tpl.templateId}");
            return false;
        }

        // 2026-09-29：职业起步武器白送，EquipInstance 的 requireLevel 是随机的（heroLevel-3 ~ heroLevel+1），
        // 1 级开局可能抽到 2，被 BattleBagSystem.EquipItem 的等级校验挡下 → 主手槽空、武器模型不显示。
        // 【2026-12-27】标准实例改为按 LevelSystem.CurrentLevel 生成后，这里再按 lv 钳已不够：
        // 开战时 Hero.level 还是 1（RestoreHeroProgress 在后），钳到当前等级仍 >1 照样被挡 → 直接清零门槛。
        inst.requireLevel = 1;

        if (forceTwoHand)
            inst.weaponType = WeaponType.TwoHand;
        else if (forceOneHand && inst.weaponType == WeaponType.TwoHand)
            inst.weaponType = WeaponType.OneHand;
        // 资源里部分武器 weaponType 未标；非盾则按单手武器处理，保证入包即生效
        if (!forceTwoHand && inst.weaponType == WeaponType.None && !IsShieldTemplate(tpl) && !WeaponLoadoutRules.IsShield(inst))
            inst.weaponType = WeaponType.OneHand;
        if (forceOneHand && !forceTwoHand && inst.weaponType != WeaponType.TwoHand)
            inst.weaponType = WeaponType.OneHand;

        if (forceOffHand)
        {
            inst.weaponHand = WeaponHandSlot.OffHand;
            inst.slotType = EquipSlotType.OffHand;
        }
        else
        {
            if (inst.weaponHand == WeaponHandSlot.None)
                inst.weaponHand = WeaponHandSlot.MainHand;
            inst.slotType = EquipSlotType.MainHand;
        }
        if (!string.IsNullOrEmpty(spumOverride))
            inst.spumNameOverride = spumOverride;

        // 职业起步武器：模板显示名/射程常标错（如游侠弓叫「短刃」），写死逻辑类型到实例
        if (forceKind.HasValue)
        {
            inst.weaponKindOverride = (int)forceKind.Value;
            if (forceKind.Value == WeaponCombatTable.WeaponKind.Staff)
                inst.weaponAttackType = WeaponAttackType.Magic;
        }

        // 格子过高塞不进默认行：压矮到可放入
        int unlocked = GameConfig.GetUnlockedBackpackRows(SaveSystem.Instance?.Data);
        if (inst.gridHeight > unlocked)
            inst.gridHeight = Mathf.Max(1, unlocked);
        if (inst.gridWidth > GameConfig.BACKPACK_WIDTH)
            inst.gridWidth = GameConfig.BACKPACK_WIDTH;

        // 2026-09-15：职业起步装备直接穿上，不占背包格子（背包只留给道具）
        // 【2026-11-12 修「开局自动 +20 金币」】起步武器每局重发，属于重置不是「获得」→ 不计装备收集统计；
        // 计入会让 equip_collect_10（金币 ×20）被开局刷满，一进战斗就弹「获得 金币 +20」。
        if (!bag.TryEquipDirect(inst, countsAsObtain: false))
        {
            Debug.LogWarning($"[PlayerJobDefs] 装备失败: {inst.equipName} ({tpl.templateId})");
            UIManager.Instance?.ShowToast("无法装备职业武器");
            return false;
        }
        return true;
    }
}
