using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 外观属性表：Assets/Data/Source/Tables/appearance_stats.csv → Resources/Data/Tables/appearance_stats.bytes
/// <para>2027-01-01 新增（掉落数值一律走表铁律的延伸）：执照外观件（翅膀 / 光环 / 战马）的属性加成
/// 全部收敛到这张表 —— 改表即生效，跑 Tools/sync_table_bytes.py appearance_stats 同步字节。</para>
/// <para>列语义（与 csv 表头一致）：item / attr / value / isPercent（1=百分比乘算 1+v，0=绝对值加算 +v）/ note。</para>
/// <para>注意口径：CritRate / GoldBonus 消费端是加算，必须 isPercent=0（与 WeaponAffixSystem 修复 A 同因）。</para>
/// </summary>
public static class LicenceAppearanceTable
{
    public class Row
    {
        public string item;          // 外观件 ID：wing_0~2 / halo_0~1 / horse
        public AttrType attr;
        public float value;
        public bool isPercent;
    }

    static readonly List<Row> _rows = new List<Row>();
    static bool _loaded;
    static bool _tableExists;
    static bool _missingLogged;

    public static void Reload()
    {
        _loaded = false;
        _rows.Clear();
        EnsureLoaded();
    }

    /// <summary>加载表；返回 false 表示表文件缺失（此时所有查询返回空，调用方按无加成处理并 LogError）。</summary>
    public static bool EnsureLoaded()
    {
        if (_loaded) return _tableExists;
        _loaded = true;
        _rows.Clear();
        string raw = GameTableStore.LoadText(ContentPaths.Data.LicenceAppearance);
        if (string.IsNullOrEmpty(raw))
        {
            if (!_missingLogged)
            {
                _missingLogged = true;
                Debug.LogError("[LicenceAppearance] 外观属性表缺失：Resources/" + ContentPaths.Data.LicenceAppearance
                               + "（外观属性全为 0。跑 Tools/sync_table_bytes.py appearance_stats）");
            }
            return false;
        }
        _tableExists = true;

        var csv = GameTableCsv.ParseRows(raw);
        if (csv.Count < 2) return true;   // 只有表头（或全注释）：合法，等于无加成

        for (int i = 1; i < csv.Count; i++)
        {
            var c = csv[i];
            if (c.Length < 4)
            {
                Debug.LogWarning("[LicenceAppearance] appearance_stats.csv 第 " + (i + 1) + " 条数据列数不足（需 4 列），已忽略");
                continue;
            }
            string item = (c[0] ?? "").Trim();
            if (item.Length == 0 || item.StartsWith("#")) continue;   // 注释行由 ParseRows 兜，这里双保险
            AttrType attr;
            if (!Enum.TryParse((c[1] ?? "").Trim(), out attr))
            {
                Debug.LogWarning("[LicenceAppearance] 未知 AttrType「" + c[1] + "」（已忽略该行，检查 appearance_stats.csv）");
                continue;
            }
            if (!GameTableCsv.TryFloat(c[2], out float value))
            {
                Debug.LogWarning("[LicenceAppearance] value 列非法「" + c[2] + "」（已忽略该行）");
                continue;
            }
            _rows.Add(new Row
            {
                item = item,
                attr = attr,
                value = value,
                isPercent = GameTableCsv.TryInt(c[3], out int ip) && ip == 1,
            });
        }
        return true;
    }

    /// <summary>取某外观件的全部属性行（表内行顺序）；表缺失 / 无行返回空表。</summary>
    public static List<Row> FindAll(string item)
    {
        EnsureLoaded();
        var res = new List<Row>();
        for (int i = 0; i < _rows.Count; i++)
            if (string.Equals(_rows[i].item, item, StringComparison.OrdinalIgnoreCase))
                res.Add(_rows[i]);
        return res;
    }

    /// <summary>把某外观件的属性行转成 AttrBonusData 列表（直接喂 AttrSystem.RecalcAllAttr）。</summary>
    public static List<AttrBonusData> BuildBonus(string item)
    {
        var rows = FindAll(item);
        var res = new List<AttrBonusData>(rows.Count);
        for (int i = 0; i < rows.Count; i++)
            res.Add(new AttrBonusData
            {
                attrType = rows[i].attr,
                value = rows[i].value,
                isPercent = rows[i].isPercent,
                isCore = false,
                affixQuality = 0,
            });
        return res;
    }

    /// <summary>属性行的人类可读文案（弹窗展示用），如「血量 +6%」「暴击 +5%」。未知属性回 AttrType 名。</summary>
    public static string Describe(Row r)
    {
        string name;
        switch (r.attr)
        {
            case AttrType.MaxHp: name = "血量"; break;
            case AttrType.Attack: name = "攻击"; break;
            case AttrType.AttackSpeed: name = "攻速"; break;
            case AttrType.CritRate: name = "暴击"; break;
            case AttrType.MoveSpeed: name = "移速"; break;
            case AttrType.GoldBonus: name = "金币获取"; break;
            case AttrType.ExpBonus: name = "经验获取"; break;
            default: name = r.attr.ToString(); break;
        }
        // isPercent 与绝对值行（CritRate/GoldBonus，表里填 0.05 表示 +5%）统一按百分点展示，口径一致
        return $"{name} +{Mathf.RoundToInt(r.value * 100f)}%";
    }
}
