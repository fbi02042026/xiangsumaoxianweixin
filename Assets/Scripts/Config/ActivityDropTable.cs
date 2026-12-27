using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 活动 / 支线 / 竞技场掉落规则表：Assets/Data/Source/Tables/activity_drop.csv → Resources/Data/Tables/activity_drop.bytes
///
/// 2026-12-27 新增（单一真源）：活动副本（金币/徽记/卷轴/礼物）、羁绊副本、支线岛（通关奖励 + 击杀天赋石）、
/// 竞技场胜利金币的数值全部收敛到这张表 —— 改表即生效，不再去 MercGrowInventory / GameConfig /
/// ActivityDungeonDefs / MercFavorDefs / SideIslandDefs / ArenaRules / MonsterDeath 里各改一处。
///   · 主线掉落仍归 stage_drop_rule.csv（钻石/天赋石/卷轴/诱饵/乱入卷轴）+ stage_drop.csv（徽记池）。
///   · 无限裂隙本来就有 endless_reward.csv，不进本表。
///   · 执照考核奖励是 LicenceDefs 定稿表，不进本表。
/// 列语义（同时写在 csv 表头）：mode / key / dropType / param / rate / countMin / countMax / note。
/// </summary>
public static class ActivityDropTable
{
    // ── mode 口径（与 csv 的 mode 列逐字一致）──
    public const string ModeGoldDungeon = "GoldDungeon";
    public const string ModeBadgeDungeon = "BadgeDungeon";
    public const string ModeScrollDungeon = "ScrollDungeon";
    public const string ModeGiftDungeon = "GiftDungeon";
    public const string ModeBondDungeon = "BondDungeon";
    public const string ModeSideIsland = "SideIsland";
    public const string ModeArena = "Arena";

    public enum DropKind
    {
        Gold,             // 金币（金币本通关金 / 支线岛通关金 / 竞技场胜利金）
        TalentStone,      // 天赋石（支线岛通关奖励 + 击杀掉落）
        Badge,            // 徽记（徽记本；param = 档位）
        ScrollCommon,     // 普通招募卷
        ScrollLegendary,  // 高级招募卷
        Gift,             // 好感礼物（礼物本；种类由 MercFavorSystem 随机）
        Diamond,          // 钻石（羁绊本首通）
        KillWeight,       // 金币本逐怪分摊权重（param = Normal/Elite/Boss）
    }

    public class Rule
    {
        public string mode;
        public string key;         // "*" = 任意
        public DropKind kind;
        public string param;       // 徽记档位 / 怪档；其余 "*"
        public float rate;         // 概率（1=必掉）；Badge 行=档位权重
        public int countMin;
        public int countMax;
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

    /// <summary>加载表；返回 false 表示表文件缺失（此时所有查询返回 0，各调用方自行 LogError/不发放）。</summary>
    public static bool EnsureLoaded()
    {
        if (_loaded) return _tableExists;
        _loaded = true;
        _rules.Clear();
        string raw = GameTableStore.LoadText(ContentPaths.Data.ActivityDrop);
        if (string.IsNullOrEmpty(raw))
        {
            if (!_missingLogged)
            {
                _missingLogged = true;
                Debug.LogError("[ActivityDrop] 规则表缺失：Resources/" + ContentPaths.Data.ActivityDrop
                               + "（活动副本/羁绊/支线岛/竞技场掉落全为 0。跑 Tools/sync_table_bytes.py activity_drop 或编辑器 Tools/Data/Cook Tables）");
            }
            return false;
        }
        _tableExists = true;

        var rows = GameTableCsv.ParseRows(raw);
        if (rows.Count < 2) return true;   // 只有表头：合法（等于全不掉）

        for (int i = 1; i < rows.Count; i++)
        {
            var c = rows[i];
            if (c.Length < 7)
            {
                Debug.LogWarning("[ActivityDrop] activity_drop.csv 第 " + (i + 1) + " 条数据列数不足（需 7 列），已忽略");
                continue;
            }
            DropKind kind;
            if (!TryParseKind(c[2], out kind))
            {
                Debug.LogWarning("[ActivityDrop] 未知 dropType「" + c[2] + "」（已忽略该行，检查 activity_drop.csv 第 " + (i + 1) + " 条数据）");
                continue;
            }
            var r = new Rule
            {
                mode = (c[0] ?? "").Trim(),
                key = string.IsNullOrEmpty(c[1]) ? "*" : c[1].Trim(),
                kind = kind,
                param = c[3] == null ? "" : c[3].Trim(),
                rate = GameTableCsv.TryFloat(c[4], out float rate) ? rate : 1f,
                countMin = GameTableCsv.TryInt(c[5], out int mn) ? mn : 0,
                countMax = GameTableCsv.TryInt(c[6], out int mx) ? mx : 0,
            };
            if (r.countMax < r.countMin) r.countMax = r.countMin;
            _rules.Add(r);
        }
        return true;
    }

    static bool TryParseKind(string s, out DropKind kind)
    {
        switch ((s ?? "").Trim())
        {
            case "Gold": kind = DropKind.Gold; return true;
            case "TalentStone": kind = DropKind.TalentStone; return true;
            case "Badge": kind = DropKind.Badge; return true;
            case "ScrollCommon": kind = DropKind.ScrollCommon; return true;
            case "ScrollLegendary": kind = DropKind.ScrollLegendary; return true;
            case "Gift": kind = DropKind.Gift; return true;
            case "Diamond": kind = DropKind.Diamond; return true;
            case "KillWeight": kind = DropKind.KillWeight; return true;
            default: kind = DropKind.Gold; return false;
        }
    }

    static bool Matches(Rule r, string mode, string key, DropKind kind)
    {
        if (r.kind != kind) return false;
        if (r.mode != mode) return false;
        if (r.key == "*") return true;
        return string.Equals(r.key, key, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>取该模式 + 键 + 类型的全部行（表内行顺序）。</summary>
    public static List<Rule> FindAll(string mode, string key, DropKind kind)
    {
        EnsureLoaded();
        var res = new List<Rule>();
        for (int i = 0; i < _rules.Count; i++)
        {
            var r = _rules[i];
            if (Matches(r, mode, key, kind)) res.Add(r);
        }
        return res;
    }

    /// <summary>取第一条命中行；没有返回 null。</summary>
    public static Rule Find(string mode, string key, DropKind kind)
    {
        EnsureLoaded();
        for (int i = 0; i < _rules.Count; i++)
        {
            var r = _rules[i];
            if (Matches(r, mode, key, kind)) return r;
        }
        return null;
    }

    /// <summary>按行内 countMin..countMax 均匀掷数量（含端点）。</summary>
    public static int RollCount(Rule r)
    {
        if (r == null) return 0;
        return r.countMax > r.countMin ? UnityEngine.Random.Range(r.countMin, r.countMax + 1) : r.countMin;
    }

    /// <summary>
    /// 取规则并掷一次：行不存在 → 0；rate 是概率（&lt;1 时掷骰未中 → 0）；命中后按数量区间掷数量。
    /// 缺行不静默——由调用方按 null/0 走各自的 LogError（铁律 14）。
    /// </summary>
    public static int Roll(string mode, string key, DropKind kind)
    {
        var r = Find(mode, key, kind);
        if (r == null) return 0;
        if (r.rate <= 0f) return 0;
        if (r.rate < 1f && UnityEngine.Random.value >= r.rate) return 0;
        return RollCount(r);
    }

    /// <summary>取固定值（金币/天赋石等确定性奖励）：行不存在 → 0；不掷 rate，按 countMin 取。</summary>
    public static int GetFixed(string mode, string key, DropKind kind)
    {
        var r = Find(mode, key, kind);
        return r == null ? 0 : r.countMin;
    }

    /// <summary>按 rate 当权重，从多行里抽 1 行（徽记本档位抽取）；全 0 或空 → null。</summary>
    public static Rule PickWeighted(List<Rule> rows)
    {
        if (rows == null || rows.Count == 0) return null;
        float total = 0f;
        for (int i = 0; i < rows.Count; i++)
            total += Mathf.Max(0f, rows[i].rate);
        if (total <= 0f) return null;
        float roll = UnityEngine.Random.value * total;
        for (int i = 0; i < rows.Count; i++)
        {
            float w = Mathf.Max(0f, rows[i].rate);
            if (roll < w) return rows[i];
            roll -= w;
        }
        return rows[rows.Count - 1];
    }

    /// <summary>金币本逐怪分摊权重（param=Normal/Elite/Boss），缺行 → 0（调用方会因总权重 0 报错拒发）。</summary>
    public static int KillWeight(string unitTier)
    {
        var rows = FindAll(ModeGoldDungeon, "*", DropKind.KillWeight);
        for (int i = 0; i < rows.Count; i++)
            if (string.Equals(rows[i].param, unitTier, StringComparison.OrdinalIgnoreCase))
                return rows[i].countMin;
        return 0;
    }
}
