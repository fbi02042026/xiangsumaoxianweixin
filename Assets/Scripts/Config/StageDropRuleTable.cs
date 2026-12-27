using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 主线关卡掉落规则表：Assets/Data/Source/Tables/stage_drop_rule.csv → Resources/Data/Tables/stage_drop_rule.bytes
///
/// 2026-12-27 新增（单一真源）：「哪一章掉什么」不再写死在代码里的 CurrentChapter 判断，
/// 实际发放（BattleManager.Settlement / MonsterDeath / StagePortal）与冒险页「可能掉落」预览
/// 全部读这一张表 —— 改表即生效，两边不会再各说各话。
///   · 本表覆盖：钻石 / 天赋石 / 普通招募卷 / 高级招募卷 / 农场诱饵 / 敌对乱入卷轴 / 洗练石。
///   · 佣兵徽记（职业 × 档位池）仍归 stage_drop.csv；金币、经验为全章全关固定项，不进本表。
///   · 第 1 章只有 EnchantStone 一行（其余仍只掉金币、经验）；要新增某章掉落，直接在 csv 里加行。
/// </summary>
public static class StageDropRuleTable
{
    public enum DropKind { Diamond, TalentStone, ScrollCommon, ScrollLegendary, FarmBait, IntruderScroll, EnchantStone }

    public class Rule
    {
        public int chapter;         // 0 = 通配（任意章）
        public string stageType;    // "" = 通配（任意关型）
        public DropKind kind;
        public float rate;
        public int countMin = 1;
        public int countMax = 1;
        public bool showInPreview;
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

    /// <summary>加载表；返回 false 表示表文件缺失（此时所有查询都取不到规则 → 除金币/经验外一律不掉）。</summary>
    public static bool EnsureLoaded()
    {
        if (_loaded) return _tableExists;
        _loaded = true;
        _rules.Clear();
        string raw = GameTableStore.LoadText(ContentPaths.Data.StageDropRule);
        if (string.IsNullOrEmpty(raw))
        {
            if (!_missingLogged)
            {
                _missingLogged = true;
                Debug.LogError("[StageDropRule] 规则表缺失：Resources/" + ContentPaths.Data.StageDropRule
                               + "（主线除金币/经验外全部不掉、预览只列金币经验。跑 Tools/sync_table_bytes.py stage_drop_rule 或编辑器 Tools/Data/Cook Tables）");
            }
            return false;
        }
        _tableExists = true;

        var rows = GameTableCsv.ParseRows(raw);
        if (rows.Count < 2) return true;   // 只有表头：合法（等于全章只掉金币/经验）

        for (int i = 1; i < rows.Count; i++)
        {
            var c = rows[i];
            if (c.Length < 7) continue;
            DropKind kind;
            if (!TryParseKind(c[2], out kind))
            {
                Debug.LogWarning("[StageDropRule] 未知 dropType「" + c[2] + "」（已忽略该行，检查 stage_drop_rule.csv 第 " + (i + 1) + " 条数据）");
                continue;
            }
            var r = new Rule
            {
                chapter = c[0].Trim() == "*" ? 0 : (GameTableCsv.TryInt(c[0], out int ch) ? ch : 0),
                stageType = c[1].Trim() == "*" ? "" : c[1].Trim(),
                kind = kind,
                rate = GameTableCsv.TryFloat(c[3], out float rate) ? rate : 0f,
                countMin = GameTableCsv.TryInt(c[4], out int mn) ? mn : 1,
                countMax = GameTableCsv.TryInt(c[5], out int mx) ? mx : 1,
                showInPreview = GameTableCsv.TryInt(c[6], out int sp) && sp != 0,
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
            case "Diamond": kind = DropKind.Diamond; return true;
            case "TalentStone": kind = DropKind.TalentStone; return true;
            case "ScrollCommon": kind = DropKind.ScrollCommon; return true;
            case "ScrollLegendary": kind = DropKind.ScrollLegendary; return true;
            case "FarmBait": kind = DropKind.FarmBait; return true;
            case "IntruderScroll": kind = DropKind.IntruderScroll; return true;
            case "EnchantStone": kind = DropKind.EnchantStone; return true;
            default: kind = DropKind.Diamond; return false;
        }
    }

    static bool StageMatches(Rule r, string stageType)
    {
        // 查询侧传空 / "*" = 任意关型（命中本章第一条该 kind 的行）
        if (string.IsNullOrEmpty(stageType) || stageType == "*") return true;
        // 行侧 stageType 为空 = 通配行，任何关型都命中
        if (string.IsNullOrEmpty(r.stageType)) return true;
        return r.stageType.Equals(stageType, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>取本章该关型的第一条规则（表内行顺序优先）；没有行返回 null。</summary>
    public static Rule Find(int chapter, string stageType, DropKind kind)
    {
        EnsureLoaded();
        for (int i = 0; i < _rules.Count; i++)
        {
            var r = _rules[i];
            if (r.kind != kind) continue;
            if (r.chapter != 0 && r.chapter != chapter) continue;
            if (!StageMatches(r, stageType)) continue;
            return r;
        }
        return null;
    }

    /// <summary>本章该关型是否启用某种掉落（表里有行且 rate &gt; 0）。</summary>
    public static bool Has(int chapter, string stageType, DropKind kind)
    {
        var r = Find(chapter, stageType, kind);
        return r != null && r.rate > 0f;
    }

    /// <summary>按规则掷数量（countMin..countMax 均匀随机）。</summary>
    public static int RollCount(Rule r)
    {
        if (r == null) return 0;
        return r.countMax > r.countMin ? UnityEngine.Random.Range(r.countMin, r.countMax + 1) : r.countMin;
    }

    /// <summary>
    /// 冒险页「可能掉落」预览：按表内行顺序返回本章该关型 showInPreview=1 且 rate&gt;0 的规则（按 kind 去重）。
    /// 与发放读同一张表 → 表里有的才会显示，表里没有的不会显示。
    /// </summary>
    public static List<Rule> GetPreviewRules(int chapter, string stageType)
    {
        EnsureLoaded();
        var res = new List<Rule>();
        for (int i = 0; i < _rules.Count; i++)
        {
            var r = _rules[i];
            if (!r.showInPreview || r.rate <= 0f) continue;
            if (r.chapter != 0 && r.chapter != chapter) continue;
            if (!StageMatches(r, stageType)) continue;
            bool dup = false;
            for (int k = 0; k < res.Count; k++)
                if (res[k].kind == r.kind) { dup = true; break; }
            if (!dup) res.Add(r);
        }
        return res;
    }
}
