using UnityEngine;
using System.Collections.Generic;
using System.Collections;

// 战斗特效 partial —— 预制体自动加载（纯位移拆出，无逻辑改动）
public partial class BattleVFXSystem
{
    #region 自动加载

    bool _prefabsLoaded;

    public void AutoLoadPrefabs()
    {
        if (_prefabsLoaded) return;
        _prefabsLoaded = true;
        _sharedKitCache.Clear();

        // 优先 Resources/VFX/Shared（用户配置的套装），覆盖旧 Pixel Craft 引用
        GameObject allyMelee = LoadSharedKit(AttackVfxKit.MeleeSlash, VfxFaction.Ally, "hit");
        GameObject allyBowFly = LoadSharedKit(AttackVfxKit.Bow, VfxFaction.Ally, "fly");
        GameObject allyBowHit = LoadSharedKit(AttackVfxKit.Bow, VfxFaction.Ally, "hit");
        GameObject allyOrbFly = LoadSharedKit(AttackVfxKit.Orb, VfxFaction.Ally, "fly");
        GameObject allyOrbHit = LoadSharedKit(AttackVfxKit.Orb, VfxFaction.Ally, "hit");
        GameObject allyHeal = LoadSharedKit(AttackVfxKit.Heal, VfxFaction.Ally, "hit");
        // 敌方套装：开战前各加载一次进缓存，避免战斗中首次命中同步 Load
        LoadSharedKit(AttackVfxKit.MeleeSlash, VfxFaction.Enemy, "hit");
        GameObject enemyBowFly = LoadSharedKit(AttackVfxKit.Bow, VfxFaction.Enemy, "fly");
        GameObject enemyBowHit = LoadSharedKit(AttackVfxKit.Bow, VfxFaction.Enemy, "hit");
        LoadSharedKit(AttackVfxKit.Orb, VfxFaction.Enemy, "fly");
        LoadSharedKit(AttackVfxKit.Orb, VfxFaction.Enemy, "hit");
        // 2026-10-24 主人拍板：敌人远程高档飞行体开战前预载进缓存，避免精英/Boss 首次出手同步 Load
        LoadSharedKit(AttackVfxKit.Bow, VfxFaction.Enemy, "fly", 2);
        LoadSharedKit(AttackVfxKit.Orb, VfxFaction.Enemy, "fly", 2);

        // 刀光必须用 Ally Shared；禁止留下旧 Pixel Craft / 敌方资源
        if (allyMelee != null) vfxSlash = allyMelee;
        // 2026-10-24 主人拍板：Ally 近战刀光最低档文件名改为 刀光1
        else Debug.LogError("[BattleVFXSystem] Ally MeleeSlash 缺失: Resources/VFX/Shared/Ally/MeleeSlash/刀光1");
        if (allyOrbHit != null) vfxMagicImpact = allyOrbHit;
        if (allyHeal != null) vfxHeal = allyHeal;
        if (allyOrbFly != null) vfxFireball = allyOrbFly;

        // Shared 缺失时再读 Pixel Craft，并打 Error（避免静默用错刀光）
        if (vfxSlash == null)
        {
            vfxSlash = LoadVFX("Sword Slash");
            if (vfxSlash != null)
                // 2026-10-24 主人拍板：缺失提示指到档位文件名 刀光1
                Debug.LogError("[BattleVFXSystem] 刀光回退到 Pixel Craft「Sword Slash」——请补 Shared/Ally/MeleeSlash/刀光1");
        }
        if (vfxMagicImpact == null) vfxMagicImpact = LoadVFX("Magic Impact");
        if (vfxHeal == null) vfxHeal = LoadVFX("Heal");
        if (vfxFireball == null) vfxFireball = LoadVFX("Fireball");

        ValidateSharedKitPresence();

        // 低频特效按需加载，启动时不批量 Resources.Load
        vfxExplosionSmall = null;
        vfxExplosionBig = null;

        GamePerf.Log($"[BattleVFXSystem] VFX就绪 allyBow={allyBowFly != null}/{allyBowHit != null} enemyBow={enemyBowFly != null}/{enemyBowHit != null} orb={vfxFireball != null}");
    }

    /// <summary>开战自检：缺共用套立刻报错，避免战斗中才发现。</summary>
    void ValidateSharedKitPresence()
    {
        void Need(AttackVfxKit kit, VfxFaction faction, string stage)
        {
            if (LoadSharedKit(kit, faction, stage) != null) return;
            Debug.LogError($"[BattleVFXSystem] 缺共用特效: {SkillNaming.SharedKitResourceHint(kit, faction)} ({stage})");
        }
        Need(AttackVfxKit.MeleeSlash, VfxFaction.Ally, "hit");
        Need(AttackVfxKit.Bow, VfxFaction.Ally, "fly");
        Need(AttackVfxKit.Bow, VfxFaction.Ally, "hit");
        Need(AttackVfxKit.Orb, VfxFaction.Ally, "fly");
        Need(AttackVfxKit.Orb, VfxFaction.Ally, "hit");
        Need(AttackVfxKit.Heal, VfxFaction.Ally, "hit");
        Need(AttackVfxKit.Bow, VfxFaction.Enemy, "fly");
        Need(AttackVfxKit.Bow, VfxFaction.Enemy, "hit");
        Need(AttackVfxKit.Orb, VfxFaction.Enemy, "fly");
        Need(AttackVfxKit.Orb, VfxFaction.Enemy, "hit");
        Need(AttackVfxKit.MeleeSlash, VfxFaction.Enemy, "hit");
        // 2026-10-24 主人拍板：高档刀光启动自检，缺 刀光2/3 立刻报错，战斗中不闪回低档
        if (LoadSharedKit(AttackVfxKit.MeleeSlash, VfxFaction.Ally, "hit", 2) == null)
            Debug.LogError("[BattleVFXSystem] 缺共用特效: Resources/VFX/Shared/Ally/MeleeSlash/刀光2 (hit)");
        if (LoadSharedKit(AttackVfxKit.MeleeSlash, VfxFaction.Ally, "hit", 3) == null)
            Debug.LogError("[BattleVFXSystem] 缺共用特效: Resources/VFX/Shared/Ally/MeleeSlash/刀光3 (hit)");
        // 2026-10-24 主人拍板：敌人远程高档飞行体启动自检，缺 fly2 立刻报错，精英/Boss 不闪回 fly1
        if (LoadSharedKit(AttackVfxKit.Bow, VfxFaction.Enemy, "fly", 2) == null)
            Debug.LogError("[BattleVFXSystem] 缺共用特效: Resources/VFX/Shared/Enemy/Bow/vfx_enemy_bow_fly2 (fly)");
        if (LoadSharedKit(AttackVfxKit.Orb, VfxFaction.Enemy, "fly", 2) == null)
            Debug.LogError("[BattleVFXSystem] 缺共用特效: Resources/VFX/Shared/Enemy/Orb/vfx_enemy_orb_fly2 (fly)");
    }

    /// <summary>
    /// 加载共用普攻套：Resources/VFX/Shared/{Ally|Enemy}/{Kit}/vfx_*
    /// 2026-10-24 主人拍板：variant=档位，Ally 近战刀光按档位加载 刀光1/2/3；
    /// Enemy 远程物理（Bow）/魔法（Orb）飞行体按档位加载 fly1/2（普通怪=1，精英/Boss=2）。
    /// </summary>
    public GameObject LoadSharedKit(AttackVfxKit kit, VfxFaction faction, string stage, int variant = 1)
    {
        string kitFolder = GetKitFolderName(kit);
        if (string.IsNullOrEmpty(kitFolder)) return null;

        string factionFolder = faction == VfxFaction.Enemy ? "Enemy" : "Ally";
        string cacheKey = $"{factionFolder}/{kitFolder}/{stage}/v{variant}";
        if (_sharedKitCache.TryGetValue(cacheKey, out GameObject cached) && cached != null)
            return cached;

        string[] fileNames = GetSharedKitFileNames(kit, faction, stage, variant);
        GameObject prefab = null;
        for (int i = 0; i < fileNames.Length; i++)
        {
            // 敌方弓箭写死：VFX/Shared/Enemy/Bow/vfx_enemy_bow_fly{variant}|hit
            string path = $"VFX/Shared/{factionFolder}/{kitFolder}/{fileNames[i]}";
            prefab = Resources.Load<GameObject>(path);
            if (prefab != null)
            {
                _sharedKitCache[cacheKey] = prefab;
                return prefab;
            }
        }

        // 敌方缺失：不再静默回退我方；新名与旧名都失败时只打一条警告
        Debug.LogWarning($"[BattleVFXSystem] 共用套加载失败: Resources/VFX/Shared/{factionFolder}/{kitFolder}/ 试过 [{string.Join(", ", fileNames)}]（using defaults / 跳过该特效）");
        return null;
    }

    /// <summary>
    /// 我方法球专属套加载（2026-11-03 主人拍板，文件编号唯一出口 WeaponVfxVariant.ResolveAllyOrb）：
    /// fileNo 0=旧名 Base（vfx_ally_orb_fly / vfx_ally_orb_hit，未点名佣兵与主角）；
    /// 1=H014 伊芙（vfx_ally_orb_fly1 / vfx_ally_orb_hit1）；
    /// 2=H013 莫娜（vfx_ally_orb_fly2 / vfx_ally_orb_hit2）。
    /// 专属文件缺失 LogError 不闪回旧名（铁律 15：不兜底，出错要能看见）。
    /// </summary>
    public GameObject LoadAllyOrbKit(string stage, int fileNo)
    {
        if (fileNo <= 0)
            return LoadSharedKit(AttackVfxKit.Orb, VfxFaction.Ally, stage);

        string cacheKey = $"Ally/Orb/{stage}/m{fileNo}";
        if (_sharedKitCache.TryGetValue(cacheKey, out GameObject cached) && cached != null)
            return cached;

        string path = $"VFX/Shared/Ally/Orb/vfx_ally_orb_{stage}{fileNo}";
        GameObject prefab = Resources.Load<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogError($"[BattleVFXSystem] 缺我方法球专属特效: {path}");
            return null;
        }
        _sharedKitCache[cacheKey] = prefab;
        return prefab;
    }

    static string GetKitFolderName(AttackVfxKit kit)
    {
        switch (kit)
        {
            case AttackVfxKit.MeleeSlash: return "MeleeSlash";
            case AttackVfxKit.Bow: return "Bow";
            case AttackVfxKit.Orb: return "Orb";
            case AttackVfxKit.Heal: return "Heal";
            default: return null;
        }
    }

    /// <summary>
    /// 文件名按阵营区分：Ally=vfx_ally_*，Enemy=vfx_enemy_*。
    /// 旧名（无阵营前缀）作迁移兜底，两者皆失败再打一条警告。
    /// 2026-10-24 主人拍板：variant=档位，Ally 近战刀光按档位返回 刀光{variant}（远程预留接口，暂未启用分支）。
    /// </summary>
    static string[] GetSharedKitFileNames(AttackVfxKit kit, VfxFaction faction, string stage, int variant = 1)
    {
        bool enemy = faction == VfxFaction.Enemy;
        string prefix = enemy ? "vfx_enemy_" : "vfx_ally_";
        // 2026-10-24 主人拍板：Ally 近战刀光按档位加载 刀光1/2/3（路径加载；56 字符 meta guid 按铁律 29/30 不碰）
        if (stage == "hit" && kit == AttackVfxKit.MeleeSlash && !enemy)
            return new[] { $"刀光{variant}" };
        if (stage == "fly")
        {
            if (kit == AttackVfxKit.Bow)
            {
                // 2026-10-24 主人拍板：敌人远程物理飞行体按档位加载 vfx_enemy_bow_fly{variant}（旧名文件已删，不再候选）
                if (enemy)
                    return new[] { $"vfx_enemy_bow_fly{variant}" };
                return new[] { "vfx_ally_bow_fly", "vfx_bow_fly" };
            }
            if (kit == AttackVfxKit.Orb)
            {
                // 2026-10-24 主人拍板：敌人远程魔法飞行体按档位加载 vfx_enemy_orb_fly{variant}（旧名文件已删，不再候选）
                if (enemy)
                    return new[] { $"vfx_enemy_orb_fly{variant}" };
                return new[] { "vfx_ally_orb_fly", "vfx_orb_fly" };
            }
        }
        if (stage == "hit")
        {
            if (kit == AttackVfxKit.MeleeSlash)
                return new[] { prefix + "melee_hit", "vfx_melee_hit" };
            if (kit == AttackVfxKit.Bow)
                return new[] { prefix + "bow_hit", "vfx_bow_hit" };
            if (kit == AttackVfxKit.Orb)
                return new[] { prefix + "orb_hit", "vfx_orb_hit" };
            if (kit == AttackVfxKit.Heal)
                return new[] { prefix + "heal", "vfx_heal" };
        }
        return new string[0];
    }

    GameObject LoadVFX(string vfxFolderName)
    {
        string key = vfxFolderName.Replace(" ", "_");
        string[] patterns = {
            $"VFX/{vfxFolderName}/Particles/VFX_{key}_01_Color",
            $"VFX/{vfxFolderName}/Particles/VFX_{key}_01_Color.prefab",
        };
        foreach (string pattern in patterns)
        {
            GameObject prefab = Resources.Load<GameObject>(pattern);
            if (prefab != null) return prefab;
        }
#if UNITY_EDITOR
        // 2026-09-28 主人拍板：编辑器不再回退美术源目录/AssetDatabase，缺图直接露白框。
        if (DeviceParity.EditorFallbackEnabled)
        {
            string[] guids = UnityEditor.AssetDatabase.FindAssets(
                $"t:Prefab VFX_{key}_01_Color",
                new[] { "Assets/Art/Effects/Pixel Craft VFX URP/VFX" });
            if (guids.Length > 0)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]);
                return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
        }
#endif
        Debug.LogWarning($"[BattleVFXSystem] 未找到VFX: {vfxFolderName}");
        return null;
    }

    #endregion
}
