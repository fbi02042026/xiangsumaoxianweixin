using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 词条池三表加载器（2026-12-27 新增，《词条池与洗炼统一规则》）：
/// <para>· affix_pool.csv        —— 属性池（slotId × attr × 章节闸 × 词条品质闸 × 权重）；</para>
/// <para>· affix_quality_rules.csv —— 词条品质 × 章节权重（普通/优秀/稀有/史诗/传奇）；</para>
/// <para>· affix_value_band.csv    —— 属性 × 词条品质数值区间（掉落与洗炼同一区间）。</para>
/// <para>数据源 Assets/Data/Source/Tables/*.csv → Resources/Data/Tables/*.bytes（CookAll → CookAffixPool/CookAffixQualityRules/CookAffixValueBand）；
/// 缺表 / 缺列一律 Debug.LogError fail closed（不静默兜底造数）。</para>
/// <para>⚠ 所有读表后的规则判断都在 <see cref="EquipAffixRoller"/>，本类只做解析与索引。</para>
/// </summary>
public static class AffixPoolTables
{
    public const int QualityCount = 5;   // 1 普通 ~ 5 传奇（与 Rarity 枚举同号）
    public const int MaxChapter = 8;

    public struct PoolRow
    {
        public string SlotId;
        public string AttrId;
        public string Jobs;          // 额外职业白名单（空 = 沿用 equip_attr_ranges 适用职业）
        public int Weight;
        public int MinQuality;       // 1..5
        public int MaxQuality;       // 1..5
        public int FromChapter;      // 1..8（含）
        public int ToChapter;        // 1..8（含）
    }

    public class QualityRule
    {
        public int Quality;          // 1..5
        public string Id;            // NORMAL / UNCOMMON / RARE / EPIC / LEGEND
        public string Name;          // 普通 / 优秀 / 稀有 / 史诗 / 传奇
        public float ValueMul = 1f;  // 额外数值系数（区间已按词条品质分档，默认 1.00）
        public readonly float[] ChapterWeights = new float[MaxChapter];
    }

    public struct Band
    {
        public float Min;
        public float Max;
    }

    /// <summary>主属性池行（2026-12-28，equip_main_pool.csv）：部位 × 属性 × 装备品质闸 × 章节闸。</summary>
    public struct MainPoolRow
    {
        public string SlotId;
        public string AttrId;
        public int Weight;
        public int MinRarity;       // 1..5（普通~传奇，与 Rarity 枚举同号）
        public int MaxRarity;       // 1..5
        public int FromChapter;     // 1..8（含）
        public int ToChapter;       // 1..8（含）
    }

    static readonly Dictionary<string, List<PoolRow>> _pool = new Dictionary<string, List<PoolRow>>();
    static readonly Dictionary<string, List<MainPoolRow>> _mainPool = new Dictionary<string, List<MainPoolRow>>();
    static readonly QualityRule[] _quality = new QualityRule[QualityCount + 1];
    static readonly Dictionary<string, Band[]> _bands = new Dictionary<string, Band[]>();
    static readonly Dictionary<AttrType, string> _attrIdByType = new Dictionary<AttrType, string>();
    static bool _loaded;

    public static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        LoadBands();
        LoadQualities();
        LoadPool();
        LoadMainPool();
    }

    public static void Reload()
    {
        _loaded = false;
        _pool.Clear();
        _mainPool.Clear();
        _bands.Clear();
        _attrIdByType.Clear();
        for (int i = 0; i < _quality.Length; i++) _quality[i] = null;
        EnsureLoaded();
    }

    /// <summary>该槽位的全部池行（无此槽位返回 null）。</summary>
    public static List<PoolRow> PoolOf(string slotId)
    {
        EnsureLoaded();
        if (string.IsNullOrEmpty(slotId)) return null;
        return _pool.TryGetValue(slotId, out var rows) ? rows : null;
    }

    /// <summary>该槽位的全部主属性池行（2026-12-28；无此槽位/缺表返回 null → 调用方回退旧 equip_slot_pools 主属性池）。</summary>
    public static List<MainPoolRow> MainPoolOf(string slotId)
    {
        EnsureLoaded();
        if (string.IsNullOrEmpty(slotId)) return null;
        return _mainPool.TryGetValue(slotId, out var rows) ? rows : null;
    }

    /// <summary>词条品质规则（1..5；缺表返回 null）。</summary>
    public static QualityRule QualityOf(int quality)
    {
        EnsureLoaded();
        if (quality < 1 || quality > QualityCount) return null;
        return _quality[quality];
    }

    public static float ValueMulOf(int quality)
    {
        var rule = QualityOf(quality);
        return rule != null ? rule.ValueMul : 1f;
    }

    public static bool TryGetBand(string attrId, int quality, out Band band)
    {
        EnsureLoaded();
        band = default;
        if (string.IsNullOrEmpty(attrId)) return false;
        if (quality < 1 || quality > QualityCount) return false;
        if (!_bands.TryGetValue(attrId, out var arr) || arr == null) return false;
        band = arr[quality];
        return true;
    }

    /// <summary>AttrType → 表内属性 ID（洗炼排除已占用属性用）；表里没有（如旧词缀 PhyPower）返回 ""。</summary>
    public static string AttrIdOf(AttrType type)
    {
        EnsureLoaded();
        return _attrIdByType.TryGetValue(type, out var id) ? id : "";
    }

    /// <summary>词条品质写法 → 1..5：支持中文「普通/优秀/稀有/史诗/传奇」、枚举名（NORMAL…）与数字 1~5；不认识的返回 0。</summary>
    public static int ParseQuality(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        s = s.Trim();
        switch (s)
        {
            case "普通":
            case "NORMAL":
            case "Common":
            case "1": return 1;
            case "优秀":
            case "UNCOMMON":
            case "Uncommon":
            case "2": return 2;
            case "稀有":
            case "RARE":
            case "Rare":
            case "3": return 3;
            case "史诗":
            case "EPIC":
            case "Epic":
            case "4": return 4;
            case "传奇":
            case "LEGEND":
            case "Legendary":
            case "5": return 5;
            default: return 0;
        }
    }

    static void LoadBands()
    {
        string raw = GameTableStore.LoadText(ContentPaths.Data.AffixValueBand);
        if (string.IsNullOrEmpty(raw))
        {
            Debug.LogError("[AffixPoolTables] 缺表 affix_value_band（Resources/Data/Tables/affix_value_band.bytes）→ 词条数值无法生成（fail closed）");
            return;
        }
        var rows = GameTableCsv.ParseRows(raw);
        for (int i = 1; i < rows.Count; i++)
        {
            var c = rows[i];
            if (c.Length < 1 + QualityCount * 2)
            {
                Debug.LogError("[AffixPoolTables] affix_value_band 第 " + (i + 1) + " 行列数不足（需 " + (1 + QualityCount * 2) + " 列）");
                continue;
            }
            string attrId = c[0].Trim();
            if (string.IsNullOrEmpty(attrId)) continue;
            var arr = new Band[QualityCount + 1];
            bool ok = true;
            for (int q = 1; q <= QualityCount; q++)
            {
                int ix = 1 + (q - 1) * 2;
                if (!GameTableCsv.TryFloat(c[ix], out float mn) || !GameTableCsv.TryFloat(c[ix + 1], out float mx))
                {
                    Debug.LogError("[AffixPoolTables] affix_value_band " + attrId + " 词条品质 " + q + " 区间缺列/非数字");
                    ok = false;
                    break;
                }
                if (mx < mn) mx = mn;
                arr[q] = new Band { Min = mn, Max = mx };
            }
            if (!ok) continue;
            _bands[attrId] = arr;
            if (RiftEquipTables.TryResolveCombatAttr(attrId, out AttrType type, out _) && !_attrIdByType.ContainsKey(type))
                _attrIdByType[type] = attrId;
        }
    }

    static void LoadQualities()
    {
        string raw = GameTableStore.LoadText(ContentPaths.Data.AffixQualityRules);
        if (string.IsNullOrEmpty(raw))
        {
            Debug.LogError("[AffixPoolTables] 缺表 affix_quality_rules（Resources/Data/Tables/affix_quality_rules.bytes）→ 词条品质无法抽取（fail closed）");
            return;
        }
        var rows = GameTableCsv.ParseRows(raw);
        for (int i = 1; i < rows.Count; i++)
        {
            var c = rows[i];
            if (c.Length < 3 + MaxChapter)
            {
                Debug.LogError("[AffixPoolTables] affix_quality_rules 第 " + (i + 1) + " 行列数不足（需 " + (3 + MaxChapter) + " 列）");
                continue;
            }
            int q = ParseQuality(c[0]);
            if (q < 1)
            {
                Debug.LogError("[AffixPoolTables] affix_quality_rules 未知词条品质 ID：" + c[0]);
                continue;
            }
            var rule = new QualityRule
            {
                Quality = q,
                Id = c[0].Trim(),
                Name = c[1].Trim(),
                ValueMul = GameTableCsv.TryFloat(c[2], out float vm) ? Mathf.Max(0f, vm) : 1f
            };
            for (int ch = 0; ch < MaxChapter; ch++)
                rule.ChapterWeights[ch] = GameTableCsv.TryFloat(c[3 + ch], out float w) ? Mathf.Max(0f, w) : 0f;
            _quality[q] = rule;
        }
        for (int q = 1; q <= QualityCount; q++)
        {
            if (_quality[q] == null)
                Debug.LogError("[AffixPoolTables] affix_quality_rules 缺词条品质行：" + q + "（普通/优秀/稀有/史诗/传奇 五档必须齐全）");
        }
    }

    static void LoadPool()
    {
        string raw = GameTableStore.LoadText(ContentPaths.Data.AffixPool);
        if (string.IsNullOrEmpty(raw))
        {
            Debug.LogError("[AffixPoolTables] 缺表 affix_pool（Resources/Data/Tables/affix_pool.bytes）→ 词条属性无法抽取（fail closed）");
            return;
        }
        var rows = GameTableCsv.ParseRows(raw);
        for (int i = 1; i < rows.Count; i++)
        {
            var c = rows[i];
            if (c.Length < 7)
            {
                Debug.LogError("[AffixPoolTables] affix_pool 第 " + (i + 1) + " 行列数不足（需 7 列以上）");
                continue;
            }
            string slotId = c[0].Trim();
            string attrId = c[1].Trim();
            if (string.IsNullOrEmpty(slotId) || string.IsNullOrEmpty(attrId)) continue;
            if (!GameTableCsv.TryInt(c[2], out int weight) || weight <= 0)
            {
                Debug.LogError("[AffixPoolTables] affix_pool " + slotId + "/" + attrId + " 权重非法：" + c[2]);
                continue;
            }
            int minQ = ParseQuality(c[3]);
            int maxQ = ParseQuality(c[4]);
            if (minQ < 1 || maxQ < 1 || minQ > maxQ)
            {
                Debug.LogError("[AffixPoolTables] affix_pool " + slotId + "/" + attrId + " 品质范围非法：" + c[3] + "~" + c[4]);
                continue;
            }
            if (!GameTableCsv.TryInt(c[5], out int fromCh) || !GameTableCsv.TryInt(c[6], out int toCh))
            {
                Debug.LogError("[AffixPoolTables] affix_pool " + slotId + "/" + attrId + " 章节列非法：" + c[5] + "~" + c[6]);
                continue;
            }
            fromCh = Mathf.Clamp(fromCh, 1, MaxChapter);
            toCh = Mathf.Clamp(toCh, 1, MaxChapter);
            if (fromCh > toCh) continue;
            if (!_bands.ContainsKey(attrId))
            {
                Debug.LogError("[AffixPoolTables] affix_pool 属性 " + attrId + "（" + slotId + "）在 affix_value_band 里没有数值区间 → 本行跳过");
                continue;
            }
            var row = new PoolRow
            {
                SlotId = slotId,
                AttrId = attrId,
                Jobs = c.Length > 7 ? (c[7] ?? "").Trim() : "",
                Weight = weight,
                MinQuality = minQ,
                MaxQuality = maxQ,
                FromChapter = fromCh,
                ToChapter = toCh
            };
            if (!_pool.TryGetValue(slotId, out var list))
            {
                list = new List<PoolRow>();
                _pool[slotId] = list;
            }
            list.Add(row);
        }
    }

    /// <summary>
    /// 主属性池（2026-12-28）：equip_main_pool.csv，按「部位 × 装备品质闸 × 章节闸」分池。
    /// 缺表只告警不报错（旧 equip_slot_pools.csv 主属性池仍可回退），不让整套掉落挂掉。
    /// </summary>
    static void LoadMainPool()
    {
        string raw = GameTableStore.LoadText(ContentPaths.Data.EquipMainPool);
        if (string.IsNullOrEmpty(raw))
        {
            Debug.LogWarning("[AffixPoolTables] 缺表 equip_main_pool（Resources/Data/Tables/equip_main_pool.bytes）→ 主属性回退 equip_slot_pools.csv 旧主属性池");
            return;
        }
        var rows = GameTableCsv.ParseRows(raw);
        for (int i = 1; i < rows.Count; i++)
        {
            var c = rows[i];
            if (c.Length < 7)
            {
                Debug.LogError("[AffixPoolTables] equip_main_pool 第 " + (i + 1) + " 行列数不足（需 7 列以上）");
                continue;
            }
            string slotId = c[0].Trim();
            string attrId = c[1].Trim();
            if (string.IsNullOrEmpty(slotId) || string.IsNullOrEmpty(attrId)) continue;
            if (!GameTableCsv.TryInt(c[2], out int weight) || weight <= 0)
            {
                Debug.LogError("[AffixPoolTables] equip_main_pool " + slotId + "/" + attrId + " 权重非法：" + c[2]);
                continue;
            }
            int minR = ParseQuality(c[3]);
            int maxR = ParseQuality(c[4]);
            if (minR < 1 || maxR < 1 || minR > maxR)
            {
                Debug.LogError("[AffixPoolTables] equip_main_pool " + slotId + "/" + attrId + " 品质范围非法：" + c[3] + "~" + c[4]);
                continue;
            }
            if (!GameTableCsv.TryInt(c[5], out int fromCh) || !GameTableCsv.TryInt(c[6], out int toCh))
            {
                Debug.LogError("[AffixPoolTables] equip_main_pool " + slotId + "/" + attrId + " 章节列非法：" + c[5] + "~" + c[6]);
                continue;
            }
            fromCh = Mathf.Clamp(fromCh, 1, MaxChapter);
            toCh = Mathf.Clamp(toCh, 1, MaxChapter);
            if (fromCh > toCh) continue;
            var row = new MainPoolRow
            {
                SlotId = slotId,
                AttrId = attrId,
                Weight = weight,
                MinRarity = minR,
                MaxRarity = maxR,
                FromChapter = fromCh,
                ToChapter = toCh
            };
            if (!_mainPool.TryGetValue(slotId, out var list))
            {
                list = new List<MainPoolRow>();
                _mainPool[slotId] = list;
            }
            list.Add(row);
        }
    }
}
