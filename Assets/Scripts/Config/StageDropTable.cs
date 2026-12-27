using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 关卡掉落表：Assets/Data/Source/Tables/stage_drop.csv → Resources/Data/Tables/stage_drop.bytes
///
/// 2026-09-18 新增。掉落率口径出自 Docs/佣兵养成_随机化与抗性_2026-09-17.md §7：
///   徽记    只由 Elite / Boss 行发（Normal 行 rate=0，只作本章主产职业/档位池）；
///           **第 1 章整章只掉金币、经验**（表里没有第 1 章的 Elite/Boss 行），第 2 章起精英/Boss 关才掉徽记
///   本命碎片 **不走关卡掉落**（来源＝三选一佣兵 / 邮件 / 登录 / 商店复购等）
///   材料     **不走关卡掉落**（stage_drop.csv 中 Item 行已于 2026-12-27 全部停用）
///
/// 通配写法：gameChapter / stageType / jobKey / tier 写 `*` 表示通配。
/// jobKey / tier 为通配时，从该章 Normal 行的主产组合里随机抽一个。
///
/// 2026-09-26 主人拍板（掉落按怪物类型区分，V1 结构版）：
///   第 10 列 monsterType（可选，空=any）：physical / magic / any。
///   带类型的行只在「本关主导怪物类型」匹配时才参与掷骰；空/any 行对所有关都生效（旧行为不变）。
///   主导类型由 BattleManager 按本关击杀的物理/魔法怪数量推导，透传到 RollDrops(monsterTypeBias)。
///   注：装备(RiftEquipGenerator)本身无物理/魔法向字段，故本版只在掉落池（道具/徽记）层按类型分池，
///   具体 physical/magic 各掉什么由主人在 csv 里加带类型的行决定（本版不写死任何掉落物）。
/// </summary>
public static class StageDropTable
{
    public class DropResult
    {
        public DropType type;
        public string id;
        public int count;
    }

    public enum DropType { Badge, Fragment, Item }

    class Row
    {
        public int chapter;         // 0 = 通配
        public string stageType;    // "" = 通配
        public DropType type;
        public string jobKey;       // "" = 通配
        public string tier;         // "" = 通配
        public float rate;
        public int countMin = 1;
        public int countMax = 1;
        public int firstClearBonus;
        /// <summary>
        /// 2026-09-26 主人拍板：掉落按怪物主导类型分池。
        /// "" = 通配（任何类型都参与，旧行行为不变）；physical / magic = 仅该类型参与；any = 显式通配。
        /// </summary>
        public string monsterType = "";
    }

    static readonly List<Row> _rows = new List<Row>();
    static bool _loaded;

    public static void Reload()
    {
        _loaded = false;
        _rows.Clear();
        EnsureLoaded();
    }

    public static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        string raw = GameTableStore.LoadText(ContentPaths.Data.StageDrop);
        if (string.IsNullOrEmpty(raw))
        {
            Debug.LogWarning("[StageDrop] 掉落表缺失：Resources/" + ContentPaths.Data.StageDrop + "（不掉落徽记）");
            return;
        }

        var rows = GameTableCsv.ParseRows(raw);
        if (rows.Count < 2) return;

        for (int i = 1; i < rows.Count; i++)
        {
            var c = rows[i];
            if (c.Length < 9) continue;

            var r = new Row
            {
                chapter = c[0].Trim() == "*" ? 0 : (GameTableCsv.TryInt(c[0], out int ch) ? ch : 0),
                stageType = c[1].Trim() == "*" ? "" : c[1].Trim(),
                jobKey = c[3].Trim() == "*" ? "" : c[3].Trim(),
                tier = c[4].Trim() == "*" ? "" : c[4].Trim(),
                rate = GameTableCsv.TryFloat(c[5], out float rate) ? rate : 0f,
                countMin = GameTableCsv.TryInt(c[6], out int mn) ? mn : 1,
                countMax = GameTableCsv.TryInt(c[7], out int mx) ? mx : 1,
                firstClearBonus = GameTableCsv.TryInt(c[8], out int fb) ? fb : 0,
                monsterType = c.Length > 9 ? c[9].Trim() : ""
            };
            r.type = c[2].Trim().Equals("Fragment", StringComparison.OrdinalIgnoreCase)
                ? DropType.Fragment
                : c[2].Trim().Equals("Item", StringComparison.OrdinalIgnoreCase)
                ? DropType.Item
                : DropType.Badge;
            if (r.countMax < r.countMin) r.countMax = r.countMin;
            _rows.Add(r);
        }
    }

    /// <summary>该章的主产组合（Normal 行、jobKey 明确的行），供 Elite/Boss 通配行抽取。
    /// 2026-12-27：Normal 行 rate 已全设 0（普通关不掉徽记），但仍保留作「本章主产职业/档位池」，
    /// 所以这里不再按 rate 过滤，否则 *,Elite/Boss 通配行取不到职业而完全不掉徽记。</summary>
    static List<Row> MainPool(int chapter)
    {
        var pool = new List<Row>();
        for (int i = 0; i < _rows.Count; i++)
        {
            var r = _rows[i];
            if (r.type != DropType.Badge) continue;
            if (r.chapter != chapter && r.chapter != 0) continue;
            if (!string.IsNullOrEmpty(r.stageType) &&
                !r.stageType.Equals("Normal", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.IsNullOrEmpty(r.jobKey) || string.IsNullOrEmpty(r.tier)) continue;
            pool.Add(r);
        }
        return pool;
    }

    /// <summary>
    /// 掷一次关卡掉落（当前有效行仅 Badge 徽记）。firstClear 传 true 时徽记额外给保底。
    /// 返回的 DropResult.type 区分三类（Fragment / Item 分支保留兼容，表里已无 rate&gt;0 行）：
    ///   Badge  → badge:{职业}:{档位}（MercGrowInventory.Add）
    ///   Fragment → frag:{hireId}（已停用）
    ///   Item   → itemId（已停用）
    /// </summary>
    public static List<DropResult> RollDrops(int gameChapter, string stageType, bool firstClear)
    {
        return RollDrops(gameChapter, stageType, firstClear, null);
    }

    /// <summary>
    /// 掷一次关卡掉落。monsterTypeBias 为本关主导怪物类型（null/空=不限制，按旧行为全生效）；
    /// 带 monsterType 的行仅在该类型匹配时参与掷骰。其余逻辑同旧版。
    /// </summary>
    public static List<DropResult> RollDrops(int gameChapter, string stageType, bool firstClear, string monsterTypeBias)
    {
        var res = new List<DropResult>();
        EnsureLoaded();
        var pool = MainPool(gameChapter);
        var rng = new System.Random();
        int bonus = 0;

        for (int i = 0; i < _rows.Count; i++)
        {
            var r = _rows[i];
            if (r.chapter != 0 && r.chapter != gameChapter) continue;
            if (!string.IsNullOrEmpty(r.stageType) &&
                !r.stageType.Equals(stageType, StringComparison.OrdinalIgnoreCase)) continue;
            // 2026-09-26 主人拍板：按怪物类型分池——带类型的行只在主导类型匹配时生效
            if (!string.IsNullOrEmpty(r.monsterType) &&
                !r.monsterType.Equals("any", StringComparison.OrdinalIgnoreCase) &&
                (monsterTypeBias == null ||
                 !r.monsterType.Equals(monsterTypeBias, StringComparison.OrdinalIgnoreCase)))
                continue;

            // 保底只针对徽记（与旧逻辑一致）
            if (r.type == DropType.Badge && firstClear && r.firstClearBonus > bonus) bonus = r.firstClearBonus;

            if (r.rate <= 0f) continue;
            if (rng.NextDouble() >= r.rate) continue;

            AddRolled(res, r, pool, rng);
        }

        // 保底：本章首次通关额外给 N 个徽记（职业/档位按主产随机）
        for (int i = 0; i < bonus; i++)
        {
            if (pool.Count <= 0) break;
            var pick = pool[rng.Next(pool.Count)];
            Add(res, DropType.Badge, MercGrowInventory.BadgeId(pick.jobKey, pick.tier), 1);
        }

        return res;
    }

    /// <summary>徽记专用入口（兼容旧调用）；只返回 Badge 类结果。</summary>
    public static List<DropResult> RollBadges(int gameChapter, string stageType, bool firstClear)
    {
        var all = RollDrops(gameChapter, stageType, firstClear);
        var badges = new List<DropResult>();
        for (int i = 0; i < all.Count; i++)
            if (all[i].type == DropType.Badge) badges.Add(all[i]);
        return badges;
    }

    /// <summary>「可能掉落」预览项：只描述种类（不掷骰、不带数量），与 <see cref="RollDrops"/> 同源。</summary>
    public class PreviewRow
    {
        public DropType type;
        public string jobKey;   // Badge 职业短名 / Item 的 itemId；Fragment 不用
        public string tier;     // 普通 / 稀有 / 传奇；Item 为空
    }

    /// <summary>
    /// 给定章 + 关型「可能掉落」的去重种类（只读，不掷骰）——供冒险页详情「可能掉落」预览，
    /// 与 <see cref="RollDrops"/> 共用同一份 <c>_rows</c>：rate&gt;0 且 chapter/stageType 匹配（含 * 通配）。
    /// 徽记 jobKey/tier 通配时按本章主产池展开；碎片底版只按档位去重；道具按 itemId 去重。
    /// </summary>
    public static List<PreviewRow> GetPreviewDrops(int gameChapter, string stageType)
    {
        EnsureLoaded();
        var res = new List<PreviewRow>();
        var pool = MainPool(gameChapter);
        for (int i = 0; i < _rows.Count; i++)
        {
            var r = _rows[i];
            if (r.chapter != 0 && r.chapter != gameChapter) continue;
            if (!string.IsNullOrEmpty(r.stageType) &&
                !r.stageType.Equals(stageType, StringComparison.OrdinalIgnoreCase)) continue;
            if (r.rate <= 0f) continue;

            if (r.type == DropType.Item)
            {
                if (!string.IsNullOrEmpty(r.jobKey))
                    AddPreview(res, new PreviewRow { type = DropType.Item, jobKey = r.jobKey });
            }
            else if (r.type == DropType.Fragment)
            {
                // 携带 csv 的职业短名（如 剑盾/游侠），供「可能掉落」预览取该职业代表佣兵头像；
                // 通配行（*,Elite/Boss）jobKey 为空，预览侧回退到花名册首位。
                if (string.IsNullOrEmpty(r.tier))
                {
                    for (int p = 0; p < pool.Count; p++)
                        AddPreview(res, new PreviewRow { type = DropType.Fragment, jobKey = r.jobKey, tier = pool[p].tier });
                }
                else AddPreview(res, new PreviewRow { type = DropType.Fragment, jobKey = r.jobKey, tier = r.tier });
            }
            else // Badge
            {
                bool wildJob = string.IsNullOrEmpty(r.jobKey);
                bool wildTier = string.IsNullOrEmpty(r.tier);
                if (wildJob || wildTier)
                {
                    for (int p = 0; p < pool.Count; p++)
                    {
                        if (!wildJob && pool[p].jobKey != r.jobKey) continue;
                        if (!wildTier && pool[p].tier != r.tier) continue;
                        AddPreview(res, new PreviewRow { type = DropType.Badge, jobKey = pool[p].jobKey, tier = pool[p].tier });
                    }
                }
                else AddPreview(res, new PreviewRow { type = DropType.Badge, jobKey = r.jobKey, tier = r.tier });
            }
        }
        return res;
    }

    static void AddPreview(List<PreviewRow> list, PreviewRow row)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i].type == row.type && list[i].jobKey == row.jobKey && list[i].tier == row.tier) return;
        list.Add(row);
    }

    static void AddRolled(List<DropResult> res, Row r, List<Row> pool, System.Random rng)
    {
        int n = r.countMax > r.countMin ? rng.Next(r.countMin, r.countMax + 1) : r.countMin;
        if (n <= 0) return;

        if (r.type == DropType.Badge)
        {
            string job = r.jobKey;
            string tier = r.tier;
            if (string.IsNullOrEmpty(job) || string.IsNullOrEmpty(tier))
            {
                if (pool.Count <= 0) return;
                var pick = pool[rng.Next(pool.Count)];
                job = pick.jobKey;
                tier = pick.tier;
            }
            Add(res, DropType.Badge, MercGrowInventory.BadgeId(job, tier), n);
        }
        else if (r.type == DropType.Fragment)
        {
            string hireId = ResolveFragmentHireId(r.jobKey, pool, rng);
            if (string.IsNullOrEmpty(hireId)) return;
            Add(res, DropType.Fragment, MercGrowInventory.FragmentId(hireId), n);
        }
        else // Item：jobKey 列复用为 itemId
        {
            if (string.IsNullOrEmpty(r.jobKey)) return;
            Add(res, DropType.Item, r.jobKey, n);
        }
    }

    /// <summary>本命碎片按职业随机归属到某个佣兵（jobKey 为 csv 短职业名，如 剑盾/狂战）。</summary>
    static string ResolveFragmentHireId(string shortJob, List<Row> pool, System.Random rng)
    {
        string jobName = MapShortJob(shortJob);
        var hireIds = new List<string>();
        var all = MercRosterDefs.All;
        for (int i = 0; i < all.Count; i++)
            if (all[i].JobName == jobName) hireIds.Add(all[i].HireId);

        if (hireIds.Count == 0 && pool.Count > 0)
        {
            // 通配：从本章主产徽记池随机抽一个职业再取该职业佣兵
            var pick = pool[rng.Next(pool.Count)];
            jobName = MapShortJob(pick.jobKey);
            for (int i = 0; i < all.Count; i++)
                if (all[i].JobName == jobName) hireIds.Add(all[i].HireId);
        }
        if (hireIds.Count == 0) return null;
        return hireIds[rng.Next(hireIds.Count)];
    }

    /// <summary>csv 短职业名 → 花名册 JobName 口径（预览侧取代表头像也复用本映射）。</summary>
    public static string MapShortJob(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        switch (s.Trim())
        {
            case "剑盾": return "剑盾卫士";
            case "狂战": return "狂战士";
            case "游侠": return "游侠";
            case "法师": return "法师";
            case "牧师": return "牧师";
            case "重武": return "重武者";
            default: return s.Trim();
        }
    }

    static void Add(List<DropResult> list, DropType type, string id, int count)
    {
        if (string.IsNullOrEmpty(id) || count <= 0) return;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].type == type && list[i].id == id)
            {
                list[i].count += count;
                return;
            }
        }
        list.Add(new DropResult { type = type, id = id, count = count });
    }
}
