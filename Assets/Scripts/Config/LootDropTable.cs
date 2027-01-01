using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 击杀掉落表（金币 / 洗练石 / 强化材料 / 钻石 / 招募卷）：
/// Assets/Data/Source/Tables/loot_drop.csv → Resources/Data/Tables/loot_drop.bytes
///
/// 2027-01-01 主人拍板「金币也可以掉落 其他道具也可以掉落 只要是最后战斗胜利界面出现的都可以掉落 看的丰富点」。
///   · 只作用于正式主线的击杀（门 = <c>EquipDropDefs.IsKillDropAllowed</c>）；引导 / 竞技场 / 裂隙 / 资源副本 / 支线岛不走本表。
///   · 天赋石（精英 / Boss 击杀）归 stage_drop_rule.csv 的既有行，不在此表重复；装备归 EquipDropDefs。
/// 列：chapterMin,chapterMax,monsterTier,dropType,rate,countMin,countMax,note
///   chapterMin/chapterMax = 生效章节闭区间（1~8）
///   monsterTier = Normal（普通怪）/ Elite（精英）/ Boss（大小 Boss；判定优先级与 EquipDropDefs.TierOf 同口径）
///   dropType    = Gold / EnchantStone / DecomposeMat / Diamond / ScrollCommon / ScrollLegendary
///                 （TalentStone 仅作地面演出枚举，不进本表：天赋石发奖仍归 stage_drop_rule.csv 既有行）
///   rate        = 每次击杀独立掷一次的概率（0~1，1 = 必掉）
///   countMin/countMax = 触发时的数量区间（整数均匀随机）
/// </summary>
public static class LootDropTable
{
    public enum DropKind { Gold, EnchantStone, DecomposeMat, Diamond, ScrollCommon, ScrollLegendary, TalentStone }

    public class Rule
    {
        public int chapterMin = 1;
        public int chapterMax = 8;
        public string tier = "*";   // "*" = 任意怪档
        public DropKind kind;
        public float rate;
        public int countMin = 1;
        public int countMax = 1;
    }

    static readonly List<Rule> _rules = new List<Rule>();
    static bool _loaded;
    static bool _tableExists;
    static bool _missingLogged;

    public static void Reload()
    {
        _loaded = false;
        _rules.Clear();
        EnsureLoaded();
    }

    /// <summary>加载表；返回 false 表示表文件缺失（此时主线击杀只掉装备，不再额外掉道具）。</summary>
    public static bool EnsureLoaded()
    {
        if (_loaded) return _tableExists;
        _loaded = true;
        _rules.Clear();
        string raw = GameTableStore.LoadText(ContentPaths.Data.LootDrop);
        if (string.IsNullOrEmpty(raw))
        {
            if (!_missingLogged)
            {
                _missingLogged = true;
                Debug.LogError("[LootDrop] 掉落表缺失：Resources/" + ContentPaths.Data.LootDrop
                               + "（主线击杀只掉装备、不再掉金币与道具。跑 Tools/sync_table_bytes.py loot_drop 或编辑器 Tools/Data/Cook Tables）");
            }
            return false;
        }
        _tableExists = true;

        var rows = GameTableCsv.ParseRows(raw);
        if (rows.Count < 2) return true;

        for (int i = 1; i < rows.Count; i++)
        {
            var c = rows[i];
            if (c.Length < 7)
            {
                Debug.LogWarning("[LootDrop] loot_drop.csv 第 " + (i + 1) + " 条数据列数不足（需 7 列），已忽略");
                continue;
            }
            DropKind kind;
            if (!TryParseKind(c[3], out kind))
            {
                Debug.LogWarning("[LootDrop] 未知 dropType「" + c[3] + "」（已忽略该行，检查 loot_drop.csv 第 " + (i + 1) + " 条数据）");
                continue;
            }
            var r = new Rule
            {
                chapterMin = GameTableCsv.TryInt(c[0], out int mn) ? mn : 1,
                chapterMax = GameTableCsv.TryInt(c[1], out int mx) ? mx : 8,
                tier = string.IsNullOrEmpty(c[2]) || c[2].Trim() == "*" ? "*" : c[2].Trim(),
                kind = kind,
                rate = GameTableCsv.TryFloat(c[4], out float rate) ? rate : 0f,
                countMin = GameTableCsv.TryInt(c[5], out int cn) ? cn : 1,
                countMax = GameTableCsv.TryInt(c[6], out int cx) ? cx : 1,
            };
            if (r.countMax < r.countMin) r.countMax = r.countMin;
            if (r.chapterMax < r.chapterMin) r.chapterMax = r.chapterMin;
            _rules.Add(r);
        }
        return true;
    }

    static bool TryParseKind(string s, out DropKind kind)
    {
        switch ((s ?? "").Trim())
        {
            case "Gold": kind = DropKind.Gold; return true;
            case "EnchantStone": kind = DropKind.EnchantStone; return true;
            case "DecomposeMat": kind = DropKind.DecomposeMat; return true;
            case "Diamond": kind = DropKind.Diamond; return true;
            case "ScrollCommon": kind = DropKind.ScrollCommon; return true;
            case "ScrollLegendary": kind = DropKind.ScrollLegendary; return true;
            case "TalentStone": kind = DropKind.TalentStone; return true;
            default: kind = DropKind.Gold; return false;
        }
    }

    /// <summary>取该章该怪档的全部命中行（表内行顺序）；每行独立掷 <c>rate</c>。</summary>
    public static List<Rule> GetRules(int chapter, string tier)
    {
        EnsureLoaded();
        var res = new List<Rule>();
        for (int i = 0; i < _rules.Count; i++)
        {
            var r = _rules[i];
            if (chapter < r.chapterMin || chapter > r.chapterMax) continue;
            if (r.tier != "*" && !string.Equals(r.tier, tier, StringComparison.OrdinalIgnoreCase)) continue;
            if (r.rate <= 0f) continue;
            res.Add(r);
        }
        return res;
    }

    /// <summary>按规则掷数量（countMin..countMax 含端点均匀随机）。</summary>
    public static int RollCount(Rule r)
    {
        if (r == null) return 0;
        return r.countMax > r.countMin ? UnityEngine.Random.Range(r.countMin, r.countMax + 1) : r.countMin;
    }

    // ============================================================
    // 展示元数据（掉落物名字 / 图标 / 品质色档；数值不在这里）
    // ============================================================

    public static string DisplayName(DropKind kind)
    {
        switch (kind)
        {
            case DropKind.Gold: return "金币";
            case DropKind.EnchantStone: return "洗练石";
            case DropKind.DecomposeMat: return "强化材料";
            case DropKind.Diamond: return "钻石";
            case DropKind.ScrollCommon: return "普通招募卷轴";
            case DropKind.ScrollLegendary: return "高级招募卷轴";
            case DropKind.TalentStone: return "天赋石";
            default: return "道具";
        }
    }

    /// <summary>图标名（CommonIconSprites.Load 的文件名，不含扩展名）。</summary>
    public static string IconKey(DropKind kind)
    {
        switch (kind)
        {
            case DropKind.Gold: return "icon_gold";
            case DropKind.TalentStone: return "icon_talent_stone";
            case DropKind.EnchantStone: return "icon_weapon_enhance";
            case DropKind.DecomposeMat: return "icon_decompose_mat";
            case DropKind.Diamond: return "icon_diamond_blue";
            case DropKind.ScrollCommon: return "icon_hire_scroll";
            case DropKind.ScrollLegendary: return "高级招募卷轴";
            default: return null;
        }
    }

    /// <summary>
    /// 掉落物的品质色档：决定地面品质光 / 名字颜色（白、绿无地面光）。
    /// 【2027-01-02 主人拍板「金币不用那个竖的光 … 金币的稀有度应该算普通吧」】
    /// 金币按<b>普通（Common）</b>算：不出竖光 / 地面光环（<see cref="EquipGroundDropFx"/> 的 HasQualityGlow 只认稀有及以上），
    /// 只留普通档那圈很淡的白光外发光 + 贴地阴影，名字用普通档灰白。
    /// </summary>
    public static Rarity RarityOf(DropKind kind)
    {
        switch (kind)
        {
            case DropKind.Gold: return Rarity.Common;
            case DropKind.TalentStone: return Rarity.Epic;
            case DropKind.EnchantStone: return Rarity.Rare;
            case DropKind.DecomposeMat: return Rarity.Common;
            case DropKind.Diamond: return Rarity.Epic;
            case DropKind.ScrollCommon: return Rarity.Rare;
            case DropKind.ScrollLegendary: return Rarity.Legendary;
            default: return Rarity.Common;
        }
    }
}
