using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// 配置管理器
/// </summary>
public class ConfigManager : Singleton<ConfigManager>
{
    private Dictionary<string, EquipTemplate> _equipTemplateDict = new Dictionary<string, EquipTemplate>();
    private Dictionary<string, MonsterConfig> _monsterDict = new Dictionary<string, MonsterConfig>();
    private Dictionary<string, TalentConfig> _talentDict = new Dictionary<string, TalentConfig>();

    private List<EquipTemplate> _allEquipTemplates = new List<EquipTemplate>();
    private List<MonsterConfig> _allMonsters = new List<MonsterConfig>();

    protected override void Awake()
    {
        base.Awake();
        LoadAllConfig();
    }

    private void LoadAllConfig()
    {
        _allEquipTemplates = Resources.LoadAll<EquipTemplate>(ContentPaths.Config.Equips).ToList();
        foreach (var t in _allEquipTemplates)
        {
            if (t == null) continue;
            t.ResolveIcon();
            _equipTemplateDict[t.templateId] = t;
        }

        _allMonsters = Resources.LoadAll<MonsterConfig>(ContentPaths.Config.Monsters).ToList();
        foreach (var m in _allMonsters)
        {
            _monsterDict[m.id] = m;
        }

        MergeMonsterStatsFromTable();

        try
        {
            var allTalents = Resources.LoadAll<TalentConfig>(ContentPaths.Config.Talents);
            if (allTalents != null)
            {
                for (int i = 0; i < allTalents.Length; i++)
                {
                    var t = allTalents[i];
                    if (t == null || string.IsNullOrEmpty(t.id)) continue;
                    _talentDict[t.id] = t;
                }
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[ConfigManager] 天赋配置加载失败（可忽略，不影响战斗）: " + e.Message);
        }

        ChapterThemeMapTable.EnsureLoaded();
        IntruderEventTable.EnsureLoaded();
        ChapterStatScaleTable.EnsureLoaded();
        MonsterUnlockTierTable.EnsureLoaded();
        AttackRangeTable.EnsureLoaded();
        PlayerJobBaseStats.EnsureLoaded();
        MercSkillTable.Reload();

        Debug.Log($"配置加载完成：{_allEquipTemplates.Count}个装备模板，{_allMonsters.Count}种怪物，{_talentDict.Count}个天赋");
        GameDataHub.ReportConfigs(_allEquipTemplates, _allMonsters, _talentDict);
        SpecialWeapons.EnsureTwilightTemplate();
    }

    /// <summary>运行时注册（如暮火之杖兜底实例）。</summary>
    public void RegisterRuntimeEquip(EquipTemplate tpl)
    {
        if (tpl == null || string.IsNullOrEmpty(tpl.templateId)) return;
        _equipTemplateDict[tpl.templateId] = tpl;
        if (!_allEquipTemplates.Contains(tpl))
            _allEquipTemplates.Add(tpl);
    }

    public EquipTemplate GetEquipTemplate(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (id == SpecialWeapons.TwilightStaffId)
            SpecialWeapons.EnsureTwilightTemplate();
        return _equipTemplateDict.ContainsKey(id) ? _equipTemplateDict[id] : null;
    }

    void MergeMonsterStatsFromTable()
    {
        MonsterStatsTable.EnsureLoaded();
        if (!MonsterStatsTable.HasData) return;

        int added = 0;
        var tableAll = MonsterStatsTable.GetAll();
        for (int i = 0; i < tableAll.Count; i++)
        {
            var e = tableAll[i];
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            var cfg = e.ToRuntimeConfig();
            bool existed = _monsterDict.ContainsKey(e.id);
            _monsterDict[e.id] = cfg;
            if (!existed)
            {
                _allMonsters.Add(cfg);
                added++;
            }
            else
            {
                for (int j = 0; j < _allMonsters.Count; j++)
                {
                    if (_allMonsters[j] != null && _allMonsters[j].id == e.id)
                    {
                        _allMonsters[j] = cfg;
                        break;
                    }
                }
            }
        }
        Debug.Log($"[ConfigManager] monster_stats 表合并：{tableAll.Count} 条，新增 {added}，表优先覆盖同 id SO");
    }

    public MonsterConfig GetMonster(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (_monsterDict.TryGetValue(id, out var cfg)) return cfg;
        var entry = MonsterStatsTable.GetById(id);
        if (entry == null) return null;
        cfg = entry.ToRuntimeConfig();
        _monsterDict[id] = cfg;
        _allMonsters.Add(cfg);
        return cfg;
    }

    public TalentConfig GetTalent(string id)
    {
        return _talentDict.ContainsKey(id) ? _talentDict[id] : null;
    }

    /// <summary>
    /// 获取随机装备实例
    /// </summary>
    public List<EquipInstance> GetRandomEquipInstances(int count, int blacksmithLevel, int bonusStar = 0, float attrBonus = 0f)
    {
        return GetRandomEquipInstances(count, blacksmithLevel, bonusStar, StageType.Normal, attrBonus);
    }

    public List<EquipInstance> GetRandomEquipInstances(int count, int blacksmithLevel, int bonusStar, StageType stageType, float attrBonus = 0f, bool forceWeapon = false, int chapter = 1, bool fixedForTutorial = false, bool forceAtLeastRare = false, int difficulty = 0, bool capToMilestone = false, string forcedRarityId = null)
    {
        // 裂缝程序化掉落。稀有度真源 HiddenLevelSystem；本回退才走 EquipDropRules。
        try
        {
            RiftEquipTables.EnsureLoaded();
            if (RiftEquipTables.Slots != null && RiftEquipTables.Slots.Count > 0)
                // 【2026-10-24 主人拍板】forceAtLeastRare 透传给生成器（保底稀有升档，见 RiftEquipGenerator.GenerateOne）。
                // 【2026-11-22】capToMilestone 透传：只有关卡结算掉落点传 true，其余调用点默认 false 不受钳。
                // 【2026-12-16】forcedRarityId 透传：杀怪掉落按档位指定品质（EquipDropDefs），默认 null 零影响。
                return RiftEquipGenerator.Generate(count, stageType, blacksmithLevel, attrBonus, forceWeapon, chapter, fixedForTutorial, forceAtLeastRare, difficulty, capToMilestone, forcedRarityId);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[ConfigManager] RiftEquipGenerator 失败，回退模板掉落: " + e.Message);
        }

        Rarity maxRarity = (Rarity)Mathf.Min(blacksmithLevel + 1, (int)Rarity.Legendary);
        PlayerJobId job = PlayerJobDefs.GetSelected();
        List<EquipTemplate> available = _allEquipTemplates.Where(t => t != null).ToList();
        List<EquipTemplate> mainHandWeapons = available
            .Where(t => IsMainHandWeaponTemplate(t) && PlayerJobDefs.TemplateMatchesJob(t, job))
            .ToList();
        List<EquipTemplate> offHandWeapons = available
            .Where(t => IsOffHandWeaponTemplate(t) && PlayerJobDefs.TemplateMatchesJob(t, job))
            .ToList();
        List<EquipTemplate> twoHandWeapons = available
            .Where(t => t.weaponType == WeaponType.TwoHand && PlayerJobDefs.TemplateMatchesJob(t, job))
            .ToList();
        List<EquipTemplate> shields = available
            .Where(t => IsShieldTemplate(t) && PlayerJobDefs.TemplateMatchesJob(t, job))
            .ToList();
        // 武器池空时回退未过滤
        if (mainHandWeapons.Count + offHandWeapons.Count + twoHandWeapons.Count + shields.Count == 0)
        {
            mainHandWeapons = available.Where(IsMainHandWeaponTemplate).ToList();
            offHandWeapons = available.Where(IsOffHandWeaponTemplate).ToList();
            twoHandWeapons = available.Where(t => t.weaponType == WeaponType.TwoHand).ToList();
            shields = available.Where(IsShieldTemplate).ToList();
        }
        List<EquipTemplate> nonWeapons = available
            .Where(t => t.slotType != EquipSlotType.MainHand && t.slotType != EquipSlotType.OffHand
                        && t.slotType != EquipSlotType.Cape)
            .ToList();
        List<EquipInstance> result = new List<EquipInstance>();
        if (available.Count == 0) return result;
        int lv = Hero.Instance != null ? Hero.Instance.level : 1;
        for (int i = 0; i < count; i++)
        {
            EquipTemplate template;
            if (Random.value < 0.45f)
            {
                template = PickRandomWeaponTemplate(mainHandWeapons, offHandWeapons, twoHandWeapons, shields);
                if (template == null)
                    template = available[Random.Range(0, available.Count)];
            }
            else if (nonWeapons.Count > 0)
                template = nonWeapons[Random.Range(0, nonWeapons.Count)];
            else
                template = available[Random.Range(0, available.Count)];

            Rarity rolled = EquipDropRules.RollRarity(stageType, maxRarity);
            result.Add(EquipInstance.GenerateFromTemplate(template, bonusStar, lv, true, rolled));
        }
        return result;
    }

    public EquipTemplate FindWeaponTemplateByKind(WeaponCombatTable.WeaponKind kind)
    {
        if (_allEquipTemplates == null) return null;
        EquipTemplate best = null;
        for (int i = 0; i < _allEquipTemplates.Count; i++)
        {
            var t = _allEquipTemplates[i];
            if (t == null) continue;
            // 部分杖/弓壳 weaponType 未标仍是武器（如 equip_new_weapon_03）
            if (t.weaponType == WeaponType.None)
            {
                string spum = (t.spumName ?? t.iconFileName ?? "").ToLowerInvariant();
                if (spum.Contains("shield") || spum.Contains("盾")) continue;
                if (string.IsNullOrEmpty(t.spumName) && string.IsNullOrEmpty(t.iconFileName))
                    continue;
            }
            if (WeaponCombatTable.ResolveKind(t) == kind)
            {
                best = t;
                break;
            }
        }
        return best;
    }

    /// <summary>基础盾模板（剑盾职业副手），不发护甲。</summary>
    public EquipTemplate FindBasicShieldTemplate()
    {
        if (_allEquipTemplates == null) return null;
        for (int i = 0; i < _allEquipTemplates.Count; i++)
        {
            var t = _allEquipTemplates[i];
            if (IsShieldTemplate(t))
                return t;
        }
        return null;
    }

    static bool IsMainHandWeaponTemplate(EquipTemplate t)
    {
        if (t == null || t.weaponType == WeaponType.None || t.weaponType == WeaponType.TwoHand) return false;
        return t.weaponHand == WeaponHandSlot.MainHand || t.weaponHand == WeaponHandSlot.None;
    }

    static bool IsOffHandWeaponTemplate(EquipTemplate t)
        => t != null && t.weaponType != WeaponType.None && t.weaponType != WeaponType.TwoHand
           && t.weaponHand == WeaponHandSlot.OffHand;

    static bool IsShieldTemplate(EquipTemplate t)
    {
        if (t == null) return false;
        if (t.slotType != EquipSlotType.OffHand) return false;
        if (t.weaponType != WeaponType.None) return false;
        string n = (t.spumName ?? t.iconFileName ?? "").ToLowerInvariant();
        return n.Contains("shield");
    }

    static EquipTemplate PickRandomWeaponTemplate(
        List<EquipTemplate> mainHand,
        List<EquipTemplate> offHand,
        List<EquipTemplate> twoHand,
        List<EquipTemplate> shields)
    {
        var pools = new List<(List<EquipTemplate> list, float weight)>();
        if (mainHand.Count > 0) pools.Add((mainHand, 0.45f));
        if (offHand.Count > 0) pools.Add((offHand, 0.2f));
        if (shields.Count > 0) pools.Add((shields, 0.2f));
        if (twoHand.Count > 0) pools.Add((twoHand, 0.15f));
        if (pools.Count == 0) return null;

        float total = 0f;
        for (int i = 0; i < pools.Count; i++) total += pools[i].weight;
        float roll = Random.value * total;
        for (int i = 0; i < pools.Count; i++)
        {
            roll -= pools[i].weight;
            if (roll <= 0f)
            {
                var list = pools[i].list;
                return list[Random.Range(0, list.Count)];
            }
        }
        var fallback = pools[pools.Count - 1].list;
        return fallback[Random.Range(0, fallback.Count)];
    }

    /// <summary>冒险界面预览：该章全部怪（小怪在前，Boss 在后），不按小波次过滤。</summary>
    public List<MonsterConfig> GetChapterPreviewMonsters(int gameChapter)
    {
        int monsterChapter = GameConfig.GetMonsterChapter(gameChapter);
        return _allMonsters
            .Where(m => ExtractChapterFromId(m.id) == monsterChapter)
            .OrderBy(m => m.isBoss ? 1 : 0)
            .ThenBy(m => m.spriteIndex)
            .ToList();
    }

    public List<MonsterConfig> GetWaveMonsterPool(int chapter, int stageInChapter)
    {
        // 获取当前章节对应的怪物章节号
        int monsterChapter = GameConfig.GetMonsterChapter(chapter);

        // 获取该章节的通关次数（用于渐进式解锁）
        int clearCount = ChapterManager.Instance != null
            ? ChapterManager.Instance.GetChapterClearCount(chapter)
            : 0;

        List<MonsterConfig> pool = _allMonsters
            .Where(m => {
                int ch = ExtractChapterFromId(m.id);
                // 同章怪物，且关卡已达到出场门槛，且通关次数满足解锁条件
                return ch == monsterChapter
                    && stageInChapter >= m.minWave
                    && clearCount >= m.unlockClearCount;
            })
            .OrderBy(m => m.minWave) // 按出场顺序排序（初级→高级）
            .ToList();

        // 只有 boss 关（关 5/10）才允许 BOSS 出现在池中（路线 B：stageInChapter 为 0-based 关号）
        bool isBossStage = ActProgressionDefs.BossKindOfStage(stageInChapter) != 0;
        if (!isBossStage)
        {
            pool = pool.Where(m => !m.isBoss).ToList();
        }

        Debug.Log($"[ConfigManager] 章节{chapter}(怪物章{monsterChapter}) 第{stageInChapter}关 通关{clearCount}次: 池子={pool.Count}只怪物");
        return pool;
    }

    /// <summary>
    /// 获取当前章节+关卡+通关次数下可用的怪物精灵编号列表
    ///
    /// 渐进式解锁规则：
    /// - 通关0次: 精灵1-5可用（前4-5种）
    /// - 通关2-3次: 精灵1-8可用（新增2-3种）
    /// - 通关4+次: 精灵1-10可用（新增2-3种）
    /// - 精灵10-12: 始终是BOSS（10=xiaoboss 小Boss，11/12=真Boss），不会出现在普通池中
    ///
    /// 关卡内渐进规则（2026-10-20 主人拍板「前两关就前两种 然后每两关加1种」）：
    /// - 第1~2关: 精灵1,2
    /// - 第3~4关: 精灵1,2,3
    /// - 之后每两关多1种，但不超过通关次数上限
    /// </summary>
    public List<int> GetAvailableSpriteIndices(int gameChapter, int stageIndex, bool isBossWave)
    {
        int clearCount = ChapterManager.Instance != null
            ? ChapterManager.Instance.GetChapterClearCount(gameChapter)
            : 0;

        // 1. 根据通关次数确定最大可用编号
        int tierMax = MonsterUnlockTierTable.GetSpriteIndexMax(clearCount);

        // 2. 根据关卡索引确定本关可用编号上限
        // 【2026-10-20 主人拍板·原话「前两关就前两种 然后每两关加1种」】
        // stageIndex(0起) 改按每两关 +1：第1~2关=stageBonus(2)种 → 第3~4关3种 → 第5~6关4种……
        // 仍封顶通关次数档 tierMax（0次→7 / 2次→8 / 4次→10）。
        int stageBonus = MonsterUnlockTierTable.GetStageIndexBonus();
        int stageMax = Mathf.Min(stageBonus + stageIndex / 2, tierMax);

        // 3. BOSS波次返回BOSS编号
        if (isBossWave)
        {
            var bossIndices = new List<int>();
            for (int i = GameConfig.BOSS_SPRITE_START; i <= GameConfig.MONSTERS_PER_CHAPTER; i++)
                bossIndices.Add(i);
            return bossIndices;
        }

        // 4. 普通波次：返回1到stageMax的编号列表
        var indices = new List<int>();
        for (int i = 1; i <= stageMax; i++)
            indices.Add(i);

        Debug.Log($"[ConfigManager] 章节{gameChapter} 第{stageIndex + 1}关 通关{clearCount}次: 可用精灵={string.Join(",", indices)} (tierMax={tierMax})");
        return indices;
    }

    /// <summary>
    /// 加权选精灵：始终从低编号起偏重（1 权重最高），关卡越后高编号才逐渐增加。
    /// </summary>
    public int PickWeightedSpriteIndex(List<int> availableIndices, int stageIndex)
    {
        if (availableIndices == null || availableIndices.Count == 0) return 1;

        var sorted = availableIndices.OrderBy(x => x).ToList();
        var weights = new List<float>();
        SpritePickWeightTable.EnsureLoaded();
        bool useTable = SpritePickWeightTable.HasData;

        for (int i = 0; i < sorted.Count; i++)
        {
            int idx = sorted[i];
            float w;
            if (useTable)
            {
                w = SpritePickWeightTable.GetWeight(stageIndex, idx);
                if (w < 0f) w = FallbackWeight(stageIndex, idx);
            }
            else
                w = FallbackWeight(stageIndex, idx);
            weights.Add(w);
        }

        float total = 0f;
        foreach (var w in weights) total += w;
        float roll = Random.Range(0f, total);
        float cum = 0f;
        for (int i = 0; i < sorted.Count; i++)
        {
            cum += weights[i];
            if (roll <= cum)
                return sorted[i];
        }
        return sorted[0];
    }

    static float FallbackWeight(int stageIndex, int idx)
    {
        if (stageIndex <= 0)
            return idx == 1 ? 5f : 1f;
        if (stageIndex <= 2)
            return idx == 1 ? 3f : (idx == 2 ? 2f : 1f);
        return Mathf.Max(1f, idx * 0.5f);
    }

    /// <summary>从怪物ID中提取章节号: "forest_101" → 1, "undead_201" → 2</summary>
    private static int ExtractChapterFromId(string id)
    {
        int underscoreIdx = id.IndexOf('_');
        if (underscoreIdx >= 0 && underscoreIdx + 2 < id.Length)
        {
            if (int.TryParse(id.Substring(underscoreIdx + 1, 1), out int ch))
                return ch;
        }
        return 0;
    }

    public List<TalentConfig> GetAllTalents()
    {
        return _talentDict.Values.ToList();
    }
}
