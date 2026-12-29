using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// 英雄换装管理器：监听装备变化→自动更新玩家SPUM形象
///
/// 核心对应关系（装备槽 → SPUM SpriteList属性 → SPUM资源文件夹）：
///   头(Head)   → _hairList  → 4_Helmet / 0_Hair / 2_Hair
///   胸(Chest)  → _armorList → 5_Armor
///   手(Hands)  → _clothList → 2_Cloth
///   脚(Feet)   → _pantList  → 3_Pant
///   披风(Cape) → _backList  → 7_Back / 10_Back
///   武器(Weapons) → _weaponList → 6_Weapons/{子文件夹}
///   wanjia：ArmR=主手/攻击(R_Weapon)，ArmL=副手(L_Weapon)，盾仅 L_Shield
///
/// 效率优化：启动时扫描一次全部SPUM资源，建立 spumName→路径 缓存字典
/// 之后换装直接查字典，避免每次 Resources.LoadAll 遍历
/// </summary>
public partial class HeroCostumeManager : MonoBehaviour
{
    public static HeroCostumeManager Instance;

    [Header("SPUM组件引用")]
    public SPUM_Prefabs spumPrefabs;
    public SPUM_SpriteList spriteList;

    // SPUM Resources 基础路径（相对于 Assets/SPUM/Resources/）
    private const string SPUM_SPRITE_BASE = "Addons/{0}/0_Unit/0_Sprite";

    /// <summary>
    /// 三个Addon版本（按优先级搜索：Legacy资源最多，优先）
    /// </summary>
    private static readonly string[] AddonVersions = { "Legacy", "Ver121", "Ver300" };

    /// <summary>
    /// 槽位 → SPUM SpriteList属性名（用于GetPartList获取SpriteRenderer列表）
    /// 注意：Head用"Hair"因为SPUM没有_helmetList，头盔通过hairList显示
    /// </summary>
    private static readonly Dictionary<EquipSlotType, string> SlotToPartType = new Dictionary<EquipSlotType, string>
    {
        { EquipSlotType.Head, "Hair" },
        { EquipSlotType.Chest, "Armor" },
        { EquipSlotType.Hands, "Cloth" },
        { EquipSlotType.Feet, "Pant" },
        { EquipSlotType.Cape, "Back" },
        { EquipSlotType.MainHand, "Weapons" },
        { EquipSlotType.OffHand, "Weapons" }
    };

    /// <summary>
    /// 槽位 → 所有可能的SPUM资源文件夹名称（不同版本文件夹名可能不同）
    /// Head: Legacy/Ver121用4_Helmet和0_Hair，Ver300用2_Hair
    /// Cape: Legacy用7_Back，Ver300用10_Back
    /// </summary>
    private static readonly Dictionary<EquipSlotType, string[]> SlotToAllFolders = new Dictionary<EquipSlotType, string[]>
    {
        { EquipSlotType.Head,      new[] { "4_Helmet", "0_Hair", "2_Hair" } },
        { EquipSlotType.Chest,     new[] { "5_Armor" } },
        { EquipSlotType.Hands,     new[] { "2_Cloth" } },
        { EquipSlotType.Feet,      new[] { "3_Pant" } },
        { EquipSlotType.Cape,      new[] { "7_Back", "10_Back" } },
        { EquipSlotType.MainHand,  new[] { "6_Weapons", "8_Weapons" } },
        { EquipSlotType.OffHand,   new[] { "6_Weapons", "8_Weapons" } }
    };

    /// <summary>
    /// 所有可能的武器子文件夹（Legacy / Ver121 / Ver300 子目录不同）
    /// Legacy: 0_Sword, 1_Axe, 2_Bow, 3_Shield, 4_Spear, 5_Wand, 6_Hammer
    /// Ver121: 2_Axe, 7_Shield
    /// Ver300(8_Weapons): 0_Sword, 1_Spear, 2_Axe, 3_Bow, 5_Wand, 6_Dagger, 7_Shield, 8_Mace
    /// </summary>
    private static readonly string[] AllWeaponSubFolders =
    {
        "0_Sword", "1_Axe", "2_Bow", "3_Shield", "4_Spear", "5_Wand", "6_Hammer",
        "2_Axe", "7_Shield",
        "1_Spear", "3_Bow", "6_Dagger", "8_Mace"
    };

    /// <summary>
    /// 多切片sprite的子精灵名称（Cloth/Armor可能包含Body/Left/Right三个切片）
    /// </summary>
    private static readonly string[] MultiSliceNames = { "Body", "Left", "Right" };

    /// <summary>
    /// 缓存字典：spumName → 完整Resources路径
    /// 启动时扫描一次，之后换装直接查字典，O(1)复杂度
    /// </summary>
    private Dictionary<string, string> _spumPathCache = new Dictionary<string, string>();

    /// <summary>
    /// 缓存字典：路径 → 已加载的Sprite数组（避免重复Resources.LoadAll）
    /// </summary>
    private Dictionary<string, Sprite[]> _spriteCache = new Dictionary<string, Sprite[]>();

    /// <summary>
    /// 缓存是否已初始化
    /// </summary>
    private bool _cacheInitialized = false;
    private bool _rigReady;
    private SPUM_Prefabs _spum;
    private SPUM_MatchingList[] _matchingLists;
    private HeroWeaponRig.HandRig _handRig;
    SpriteRenderer _attackWeaponSr;
    SpriteRenderer _secondaryWeaponSr;
    string _equippedAttackSpum;
    string _equippedSecondarySpum;
    readonly List<SpriteRenderer> _embeddedWeaponSrs = new List<SpriteRenderer>(4);

    struct WeaponSpriteBinding
    {
        public SpriteRenderer Renderer;
        public Sprite Expected;
        public string Dir;
    }

    readonly List<WeaponSpriteBinding> _weaponSpriteBindings = new List<WeaponSpriteBinding>(12);

    /// <summary>普攻武器应装备的槽位（由 SPUM 预制体攻击手检测）。</summary>
    public EquipSlotType AttackWeaponSlot
    {
        get
        {
            EnsureRig();
            return _handRig.AttackSlot;
        }
    }

    public HeroWeaponRig.HandRig HandRig
    {
        get
        {
            EnsureRig();
            return _handRig;
        }
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;

        if (spumPrefabs == null)
            spumPrefabs = GetComponent<SPUM_Prefabs>();

        if (spriteList == null)
            spriteList = GetComponent<SPUM_SpriteList>();

        if (spriteList == null)
            spriteList = GetComponentInChildren<SPUM_SpriteList>();
    }

    void OnEnable()
    {
        EnsureSubscribed();
        if (_rigReady)
        {
            StripPrefabDefaultWeaponVisuals();
            RefreshWeaponLoadout(_matchingLists != null && _matchingLists.Length > 0);
        }
    }

    void Start()
    {
        BuildPathCache();
        EnsureSubscribed();
        EnsureRig();
        StripPrefabDefaultWeaponVisuals();
        ClearAllWeaponVisuals();
        RefreshCostume();
    }

    void OnDisable()
    {
        Unsubscribe();
    }

    void OnDestroy()
    {
        Unsubscribe();
        if (Instance == this) Instance = null;
    }

    bool _subscribed;

    /// <summary>供 GridBackpack 等在穿戴前调用，避免 HandRig 未就绪时主手武器错挂到副手 SPUM 方向。</summary>
    public void EnsureRigReady()
    {
        EnsureRig();
    }

    void EnsureRig()
    {
        if (_rigReady) return;
        if (spumPrefabs == null)
            spumPrefabs = GetComponent<SPUM_Prefabs>();
        if (spumPrefabs == null)
            spumPrefabs = GetComponentInChildren<SPUM_Prefabs>(true);
        _spum = spumPrefabs;

        if (spriteList == null)
            spriteList = GetComponent<SPUM_SpriteList>();
        if (spriteList == null)
            spriteList = GetComponentInChildren<SPUM_SpriteList>(true);

        _matchingLists = GetComponentsInChildren<SPUM_MatchingList>(true);
        _handRig = HeroWeaponRig.Build(_spum, _matchingLists);
        CacheWeaponRenderers();
        CacheEmbeddedWeaponRenderers();
        StripPrefabDefaultWeaponVisuals();
        _rigReady = true;
        BattleBagSystem.Instance?.RemapWeaponWearSlots(_handRig);
        Debug.Log($"[HeroCostumeManager] Rig就绪 attack={_handRig.AttackDir}/{_handRig.AttackSlot} secondary={_handRig.SecondaryDir}/{_handRig.SecondarySlot} matchingLists={_matchingLists?.Length ?? 0}");
    }

    void EnsureSubscribed()
    {
        if (_subscribed) return;
        if (BattleBagSystem.Instance == null) return;
        BattleBagSystem.Instance.OnCostumeChanged += RefreshCostume;
        _subscribed = true;
    }

    /// <summary>把 spumName 解析成 Resources 相对路径（无扩展名）。</summary>
    public bool TryResolveSpumPath(string spumName, out string resourcePath)
    {
        resourcePath = null;
        if (string.IsNullOrEmpty(spumName)) return false;
        if (!_cacheInitialized) BuildPathCache();
        if (_spumPathCache.TryGetValue(spumName, out resourcePath))
            return true;
        return false;
    }

    void Unsubscribe()
    {
        if (!_subscribed) return;
        if (BattleBagSystem.Instance != null)
            BattleBagSystem.Instance.OnCostumeChanged -= RefreshCostume;
        _subscribed = false;
    }

    /// <summary>
    /// 启动时扫描全部SPUM资源，建立 spumName→路径 缓存字典
    /// 只执行一次，之后所有换装都查字典
    /// </summary>
    private void BuildPathCache()
    {
        if (_cacheInitialized) return;
        _cacheInitialized = true;

        Debug.Log("[HeroCostumeManager] 开始扫描SPUM资源，建立路径缓存...");

        int count = 0;

        foreach (string version in AddonVersions)
        {
            string basePath = string.Format(SPUM_SPRITE_BASE, version);

            foreach (var kvp in SlotToAllFolders)
            {
                EquipSlotType slot = kvp.Key;
                string[] folders = kvp.Value;
                bool isWeapon = (slot == EquipSlotType.MainHand || slot == EquipSlotType.OffHand);

                foreach (string folder in folders)
                {
                    if (isWeapon)
                    {
                        // 武器：遍历所有子文件夹
                        foreach (string subFolder in AllWeaponSubFolders)
                        {
                            string path = $"{basePath}/{folder}/{subFolder}";
                            count += ScanAndCacheDirectory(path, subFolder);
                        }
                    }
                    else
                    {
                        // 非武器：直接扫描文件夹
                        count += ScanAndCacheDirectory($"{basePath}/{folder}", null);
                    }
                }
            }
        }

        Debug.Log($"[HeroCostumeManager] 路径缓存建立完成，共缓存 {count} 个SPUM精灵图");
    }

    /// <summary>
    /// 扫描单个Resources目录，将文件名→路径存入缓存
    /// 使用 Resources.LoadAll 加载目录下所有Sprite
    /// </summary>
    private int ScanAndCacheDirectory(string resourcePath, string context)
    {
        // 加载该目录下所有Sprite
        Sprite[] sprites = Resources.LoadAll<Sprite>(resourcePath);
        if (sprites == null || sprites.Length == 0) return 0;

        int count = 0;
        // 收集该目录下所有不重复的文件名（去掉切片后缀）
        HashSet<string> fileNames = new HashSet<string>();

        foreach (Sprite sp in sprites)
        {
            // sprite.name 可能是 "Helmet_1" 或 "Body"/"Left"/"Right"（多切片）
            // 多切片的父文件名需要从sprite名推导
            string fileName = sp.name;

            // 多切片的子精灵（Body/Left/Right）跳过，它们属于父文件
            if (System.Array.IndexOf(MultiSliceNames, fileName) >= 0) continue;

            if (!fileNames.Contains(fileName))
            {
                fileNames.Add(fileName);
                // 文件名 → 完整Resources路径（不含扩展名）
                string fullPath = $"{resourcePath}/{fileName}";
                if (!_spumPathCache.ContainsKey(fileName))
                {
                    _spumPathCache[fileName] = fullPath;
                    count++;
                }
            }
        }

        // 缓存该目录的Sprite数组（供后续直接使用）
        if (!_spriteCache.ContainsKey(resourcePath))
        {
            _spriteCache[resourcePath] = sprites;
        }

        return count;
    }

    public void RefreshCostume()
    {
        EnsureRig();
        if (BattleBagSystem.Instance == null) return;
        if (!_cacheInitialized) BuildPathCache();

        bool useMatching = _matchingLists != null && _matchingLists.Length > 0;
        if (!useMatching && spriteList == null)
        {
            Debug.LogWarning("[HeroCostumeManager] 无 SPUM_MatchingList / SpriteList，跳过换装");
            return;
        }

        BattleBagSystem.Instance.RemapWeaponWearSlots(_handRig);

        EquipSlotType[] order =
        {
            EquipSlotType.Head, EquipSlotType.Chest, EquipSlotType.Hands,
            EquipSlotType.Feet, EquipSlotType.Cape
        };

        for (int i = 0; i < order.Length; i++)
        {
            EquipSlotType slot = order[i];
            EquipInstance equip = BattleBagSystem.Instance.GetEquippedInSlot(slot);
            string spumName = equip != null ? equip.ResolveSpumName() : null;

            if (string.IsNullOrEmpty(spumName))
            {
                if (useMatching) ClearEmptyArmorSlot(slot);
                continue;
            }

            // 2026-10-06 主人拍板「装备不要带描边」：装备一律默认精灵材质，
            // 稀有度不再参与换装 —— 原来那条 rarity 参数链已整条删除。
            if (useMatching)
                ApplyArmorViaMatching(slot, spumName);
            else if (SlotToPartType.TryGetValue(slot, out string partType))
                ApplySpriteToPart(partType, slot, spumName);
        }

        RefreshWeaponLoadout(useMatching);

        var ua = GetComponent<UnitAnimation>() ?? GetComponentInParent<UnitAnimation>();
        ua?.RecacheSpumFlashBaseline();

        Debug.Log("[HeroCostumeManager] 换装刷新完成");
    }

    /// <summary>攻击动画期间 SPUM 可能改 ItemPath/贴图：只比对缓存挂点，不做全量换装。</summary>
    public void ReapplyWeaponVisuals()
    {
        if (!_rigReady) return;
        if (string.IsNullOrEmpty(_equippedSecondarySpum))
            ClearMatchingWeaponDir(_handRig.SecondaryDir);
        RestoreEquippedWeaponItemPaths();
        for (int i = 0; i < _weaponSpriteBindings.Count; i++)
        {
            var b = _weaponSpriteBindings[i];
            FixWeaponRendererIfStale(b.Renderer, b.Expected, b.Dir);
        }
    }


}
