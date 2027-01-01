using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// 把源表写入 Resources。开发期明文；ContentProtection.Enabled 时才加密。
/// 出包前仍可跑，但关闭保护时不会写 PAT1、也不强制指纹校验。
/// </summary>
public class GameDataCooker : IPreprocessBuildWithReport
{
    public int callbackOrder => 10;

    const string SourceMonsterCsv = ContentPaths.Source.Tables + "/monster_attack_style.csv";
    const string SourceMercSkillsCsv = ContentPaths.Source.Tables + "/merc_skills.csv";
    const string SourceMercSkillMapCsv = ContentPaths.Source.Tables + "/merc_skill_map.csv";
    const string SourceMercLinesCsv = ContentPaths.Source.Tables + "/merc_lines.csv";
    const string OutDir = "Assets/Resources/Data/Tables";

    [MenuItem("Tools/Data/Cook Tables (Plain while protection off)")]
    public static void CookMenu()
    {
        CookAll();
        string mode = ContentProtection.Enabled ? "加密" : "明文";
        EditorUtility.DisplayDialog("Data", "已写入表与指纹（当前模式：" + mode + "）。", "OK");
    }

    public void OnPreprocessBuild(BuildReport report)
    {
        // 开发期也保证 Resources 表存在；不因保护关闭而跳过
        CookAll();
    }

    public static void CookAll()
    {
        Directory.CreateDirectory(OutDir);
        Directory.CreateDirectory(ContentPaths.Source.Tables);
        CookMonsterAttackStyle();
        CookMercSkills();
        CookPlayerSkills();
        CookMercSkillMap();
        CookMercLines();
        CookIntelQuiz();
        CookIntelDaily();
        CookMonsterSpriteOpaque();
        CookEquipAnchors();
        CookMonsterStats();
        CookChapterThemeMap();
        CookChapterRoute();
        CookChapterStatScale();
        CookCombatTuning();
        CookEndlessReward();
        CookMonsterUnlockTier();
        CookStageSpawn();
        CookStageDrop();
        CookStageDropRule();
        CookActivityDrop();
        CookLootDrop();
        CookTutorialBattle();
        CookBattleQuest();
        CookStageRollerWeights();
        CookSpritePickWeight();
        // 【2026-12-29】怪物层级视觉规格表 / 普通小怪耐久档表：登记进 CookAll，出包预处理时与其它表同源重导
        CookMonsterTierVisual();
        CookMobDurability();
        CookWaveSlot();
        CookWaveArchetype();
        CookStageMode();
        CookChapterBranch();
        CookChapterBranchRules();
        CookEquipSlotPools();
        CookEquipRarityRules();
        CookEquipAttrRanges();
        CookAffixPool();
        CookAffixQualityRules();
        CookAffixValueBand();
        CookEquipMainPool();
        // rift_equip_gen_steps：未启用，运行时无读取，不再 Cook
        CookPlayerJobBaseStats();
        CookAttackRange();
        CookJobWeapons();
        CookPlayerPassives();
        CookHiddenLevelRules();
        CookEquipAppearanceMap();
        CookTalentRight();
        CookMercRoster();
        CookBossStageVariant();
        CookQuest();
        CookRunTrack();
        CookSlgDrop();
        CookLoginEquip();
        if (ContentProtection.Enabled)
            CookFingerprint();
        else
        {
            // 去掉旧加密指纹，避免误报
            string fp = OutDir + "/config_fingerprint.bytes";
            if (File.Exists(fp))
                File.Delete(fp);
            string fpMeta = fp + ".meta";
            if (File.Exists(fpMeta))
                File.Delete(fpMeta);
        }
        AssetDatabase.Refresh();
        Debug.Log("[Data] Cook Tables 完成（ContentProtection=" + ContentProtection.Enabled + ")");
    }

    static void CookMonsterAttackStyle()
    {
        CookTableFromSource(SourceMonsterCsv, "Config/MonsterAttackStyle", "monster_attack_style");
    }

    static void CookMercSkills()
    {
        CookTableFromSource(SourceMercSkillsCsv, null, "merc_skills");
    }

    static void CookPlayerSkills()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/player_skills.csv", null, "player_skills");
    }

    static void CookMercSkillMap()
    {
        CookTableFromSource(SourceMercSkillMapCsv, null, "merc_skill_map");
    }

    static void CookMercLines()
    {
        CookTableFromSource(SourceMercLinesCsv, null, "merc_lines");
    }

    static void CookIntelQuiz()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/intel_quiz.csv", null, "intel_quiz");
    }

    static void CookIntelDaily()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/intel_daily.csv", null, "intel_daily");
    }

    static void CookEquipAnchors()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/equip_anchors.csv", null, "equip_anchors");
    }

    static void CookMonsterSpriteOpaque()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/monster_sprite_opaque.csv", null, "monster_sprite_opaque");
    }

    static void CookMonsterStats()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/monster_stats.csv", null, "monster_stats");
    }

    static void CookChapterThemeMap()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/chapter_theme_map.csv", null, "chapter_theme_map");
    }

    static void CookChapterRoute()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/chapter_route.csv", null, "chapter_route");
    }

    static void CookChapterStatScale()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/chapter_stat_scale.csv", null, "chapter_stat_scale");
    }

    /// <summary>战斗调参表（combat_tuning）。把 GameConfig 11 个战斗常量收编进表，缺表回退硬编码。</summary>
    static void CookCombatTuning()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/combat_tuning.csv", null, "combat_tuning");
    }

    /// <summary>无限裂隙奖励分配表（endless_reward）。2026-11-14 主人拍板：改表即改数值，缺表回退公式行。</summary>
    static void CookEndlessReward()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/endless_reward.csv", null, "endless_reward");
    }

    static void CookMonsterUnlockTier()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/monster_unlock_tier.csv", null, "monster_unlock_tier");
    }

    static void CookStageSpawn()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/stage_spawn.csv", null, "stage_spawn");
    }

    /// <summary>关卡掉落（徽记掉落率 / 本命碎片来源），2026-09-18 新增。</summary>
    static void CookStageDrop()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/stage_drop.csv", null, "stage_drop");
    }

    /// <summary>主线关卡掉落规则表（2026-12-27 新增）：stage_drop_rule.csv → .bytes，加载器 StageDropRuleTable.cs。</summary>
    static void CookStageDropRule()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/stage_drop_rule.csv", null, "stage_drop_rule");
    }

    /// <summary>活动/支线/竞技场掉落规则表（2026-12-27 新增）：activity_drop.csv → .bytes，加载器 ActivityDropTable.cs。</summary>
    static void CookActivityDrop()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/activity_drop.csv", null, "activity_drop");
    }

    /// <summary>主线击杀掉落表（2027-01-01 新增）：loot_drop.csv → .bytes，加载器 LootDropTable.cs。</summary>
    static void CookLootDrop()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/loot_drop.csv", null, "loot_drop");
    }

    static void CookTutorialBattle()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/tutorial_battle.csv", null, "tutorial_battle");
    }

    static void CookBattleQuest()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/battle_quest.csv", null, "battle_quest");
    }

    static void CookStageRollerWeights()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/stage_roller_weights.csv", null, "stage_roller_weights");
    }

    static void CookSpritePickWeight()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/sprite_pick_weight.csv", null, "sprite_pick_weight");
    }

    /// <summary>怪物层级视觉/反馈规格表（2026-12-29 新增，读方 MonsterTierVisualTable）。</summary>
    static void CookMonsterTierVisual()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/monster_tier_visual.csv", null, "monster_tier_visual");
    }

    /// <summary>普通小怪血量档表（2026-12-29 新增，读方 MobDurabilityTable）。</summary>
    static void CookMobDurability()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/mob_durability.csv", null, "mob_durability");
    }

    /// <summary>奇偶近战/远程槽位表（spriteIndex=0 不锁精灵）。</summary>
    static void CookWaveSlot()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/wave_slot.csv", null, "wave_slot");
    }

    static void CookWaveArchetype()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/wave_archetype.csv", null, "wave_archetype");
    }

    static void CookStageMode()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/stage_mode.csv", null, "stage_mode");
    }

    static void CookChapterBranch()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/chapter_branch.csv", null, "chapter_branch");
    }

    static void CookChapterBranchRules()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/chapter_branch_rules.csv", null, "chapter_branch_rules");
    }

    static void CookEquipSlotPools()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/equip_slot_pools.csv", null, "equip_slot_pools");
    }

    static void CookEquipRarityRules()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/equip_rarity_rules.csv", null, "equip_rarity_rules");
    }

    static void CookEquipAttrRanges()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/equip_attr_ranges.csv", null, "equip_attr_ranges");
    }

    /// <summary>词条池三表（2026-12-27 新增）：affix_pool / affix_quality_rules / affix_value_band，加载器 AffixPoolTables.cs。</summary>
    static void CookAffixPool()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/affix_pool.csv", null, "affix_pool");
    }

    static void CookAffixQualityRules()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/affix_quality_rules.csv", null, "affix_quality_rules");
    }

    static void CookAffixValueBand()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/affix_value_band.csv", null, "affix_value_band");
    }

    /// <summary>主属性池（2026-12-28 新增）：equip_main_pool，按章节/品质分池的主属性真源，加载器 AffixPoolTables.cs。</summary>
    static void CookEquipMainPool()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/equip_main_pool.csv", null, "equip_main_pool");
    }

    /// <summary>未启用：无运行时读取。保留方法以免旧菜单引用，CookAll 不再调用。</summary>
    static void CookRiftEquipGenSteps()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/rift_equip_gen_steps.csv", null, "rift_equip_gen_steps");
    }

    static void CookPlayerJobBaseStats()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/player_job_base_stats.csv", null, "player_job_base_stats");
    }

    static void CookAttackRange()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/attack_range.csv", null, "attack_range");
    }

    static void CookJobWeapons()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/job_weapons.csv", null, "job_weapons");
    }

    static void CookPlayerPassives()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/player_passives.csv", null, "player_passives");
    }

    static void CookHiddenLevelRules()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/hidden_level_rules.csv", null, "hidden_level_rules");
    }

    static void CookEquipAppearanceMap()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/equip_appearance_map.csv", null, "equip_appearance_map");
    }


    /// <summary>佣兵花名册（2026-09-19 新增）：Assets/Data/Source/Tables/merc_roster.csv
    /// → Resources/Data/Tables/merc_roster.bytes（明文，与 .csv 逐字一致）。</summary>
    static void CookMercRoster()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/merc_roster.csv", null, "merc_roster");
    }
    static void CookTalentRight()
    {
        // 右列天赋重制表：Assets/Data/Source/Tables/talent_right.csv
        // → Resources/Data/Tables/talent_right.bytes（明文，与 .csv 逐字一致）。
        CookTableFromSource(ContentPaths.Source.Tables + "/talent_right.csv", null, "talent_right");
    }
    /// <summary>Boss 关变体表（亲卫 / 软性限时涌怪）：boss_stage_variant.csv → .bytes。缺表时回退「只有 Boss 本体」。</summary>
    static void CookBossStageVariant()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/boss_stage_variant.csv", null, "boss_stage_variant");
    }
    /// <summary>任务表（主线 + 日常，支线走支线岛运行时不进表）：quest.csv → .bytes。
    /// 加载器 Scripts/Config/QuestTable.cs；缺表 LogError 不兜底（2026-10-26 任务体系单独成模块）。</summary>
    static void CookQuest()
    {
        CookTableFromSource(ContentPaths.Source.Tables + "/quest.csv", null, "quest");
    }
    /// <summary>跑酷配表（地形 / 数值 / 7 种波次模板）：run_track.csv → .bytes，加载器 RunTrackTable.cs。</summary>
    static void CookRunTrack() { CookTableFromSource(ContentPaths.Source.Tables + "/run_track.csv", null, "run_track"); }
    /// <summary>城镇入口大地图派遣掉落表（近/远 × 点位类型 × 章节）：slg_drop.csv → .bytes，加载器 SlgDropTable.cs。</summary>
    static void CookSlgDrop() { CookTableFromSource(ContentPaths.Source.Tables + "/slg_drop.csv", null, "slg_drop"); }
    /// <summary>登录发装备配置表（哪天发哪把武器、锚定章节属性）：login_equip.csv → .bytes，加载器 LoginEquipTable.cs。</summary>
    static void CookLoginEquip() { CookTableFromSource(ContentPaths.Source.Tables + "/login_equip.csv", null, "login_equip"); }
    static void CookTableFromSource(string sourceCsv, string legacyResourcesPath, string outName)
    {
        string csv = null;
        if (File.Exists(sourceCsv))
            csv = File.ReadAllText(sourceCsv, Encoding.UTF8);
        else if (!string.IsNullOrEmpty(legacyResourcesPath))
        {
            var ta = Resources.Load<TextAsset>(legacyResourcesPath);
            if (ta != null) csv = ta.text;
        }
        if (string.IsNullOrEmpty(csv))
        {
            Debug.LogWarning("[Data] 没有 " + outName + " 源表");
            return;
        }
        if (!File.Exists(sourceCsv))
            File.WriteAllText(sourceCsv, csv, new UTF8Encoding(false));

        WriteTable(OutDir + "/" + outName + ".bytes", csv);
    }

    static void CookFingerprint()
    {
        var sb = new StringBuilder();
        var equips = Resources.LoadAll<EquipTemplate>(ContentPaths.Config.Equips);
        for (int i = 0; i < equips.Length; i++)
        {
            var t = equips[i];
            if (t == null || string.IsNullOrEmpty(t.templateId)) continue;
            sb.AppendLine(ConfigFingerprint.Line("E", t.templateId, ConfigFingerprint.HashEquip(t)));
        }
        var monsters = Resources.LoadAll<MonsterConfig>(ContentPaths.Config.Monsters);
        for (int i = 0; i < monsters.Length; i++)
        {
            var m = monsters[i];
            if (m == null || string.IsNullOrEmpty(m.id)) continue;
            sb.AppendLine(ConfigFingerprint.Line("M", m.id, ConfigFingerprint.HashMonster(m)));
        }
        var talents = Resources.LoadAll<TalentConfig>(ContentPaths.Config.Talents);
        for (int i = 0; i < talents.Length; i++)
        {
            var t = talents[i];
            if (t == null || string.IsNullOrEmpty(t.id)) continue;
            sb.AppendLine(ConfigFingerprint.Line("T", t.id, ConfigFingerprint.HashTalent(t)));
        }
        string[] skillFolders =
        {
            ContentPaths.Config.SkillsAlly,
            ContentPaths.Config.SkillsMonster,
            ContentPaths.Config.SkillsPlayerLegacy,
            ContentPaths.Config.SkillsMercLegacy
        };
        for (int f = 0; f < skillFolders.Length; f++)
        {
            var skills = Resources.LoadAll<SkillConfig>(skillFolders[f]);
            for (int i = 0; i < skills.Length; i++)
            {
                var s = skills[i];
                if (s == null || string.IsNullOrEmpty(s.id)) continue;
                sb.AppendLine(ConfigFingerprint.Line("S", s.id, ConfigFingerprint.HashSkill(s)));
            }
        }
        WriteTable(OutDir + "/config_fingerprint.bytes", sb.ToString());
    }

    static void WriteTable(string assetPath, string utf8)
    {
        if (ContentProtection.Enabled)
            File.WriteAllBytes(assetPath, SecureCodec.EncryptUtf8(utf8));
        else
            File.WriteAllText(assetPath, utf8 ?? "", new UTF8Encoding(false));
    }
}
