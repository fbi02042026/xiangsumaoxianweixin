using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 登录发装备配置表（login_equip.csv → .bytes，2026-11-29 主人拍板「属性写死在配表」）。
/// <para>职责：① 解析「第几天发哪把武器 / 品质 / 写死的主副属性 / 显示名」配置；
/// ② <see cref="BuildInstance"/> 按配置造出完整 EquipInstance（生成传奇实例 → 覆盖主属性 → 追加副属性 → 命名），
/// 属性数值全在表里、<b>本类不出现任何写死的 ATK/副属性数字</b>；改表即改属性。</para>
/// <para>范式照 ChapterStatScaleTable：缺表 / 空表 / 构造期读表被拒 → TryGet 返回 false，调用方回退；
/// 编辑器下 GameTableStore.LoadText 回退读源 CSV，免 Cook。</para>
/// <para>⚠ 本类只读表 + 造实例，不写存档 —— 发奖链把实例交给 ItemGrantSystem 唯一出口入池。</para>
/// </summary>
public static class LoginEquipTable
{
    /// <summary>一行副属性：AttrType:Value:IsPercent。</summary>
    public struct SubAttr
    {
        public AttrType attr;
        public float value;
        public bool isPercent;
    }

    /// <summary>一行发装备配置。字段与 login_equip.csv 列 1:1。</summary>
    public class Row
    {
        public string id = "";
        public int day;                 // 对应新手第几天（starter 格）
        public string templateId = "";  // 装备模板 id（ConfigManager 可查）
        public string rarity = "";      // Common/Uncommon/Rare/Epic/Legendary（文本，映射见 ParseRarity）
        public string slot = "";        // MainHand / OffHand（仅描述，实际槽位取模板）
        public string displayName = ""; // 显示名，留空则走稀有度前缀 + 模板名
        public string mainAttr = "";    // 主属性（Attack/MagicAttack/Defense）
        public float mainValue;         // 写死的主属性值；<=0 不覆盖（用模板值）
        public List<SubAttr> subAttrs = new List<SubAttr>();
    }

    static readonly List<Row> _rows = new List<Row>();
    static readonly Dictionary<int, Row> _byDay = new Dictionary<int, Row>();
    static bool _loaded;

    public static bool HasData
    {
        get { EnsureLoaded(); return _rows.Count > 0; }
    }

    public static void Reload()
    {
        _loaded = false;
        _rows.Clear();
        _byDay.Clear();
        EnsureLoaded();
    }

    public static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        string raw;
        try
        {
            // 构造 / 反序列化期调 Resources.Load 会抛 UnityException，宁可回退也不能抛。
            raw = GameTableStore.LoadText(ContentPaths.Data.LoginEquip);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[LoginEquip] 表加载被拒（构造/反序列化期调用）: "
                + ContentPaths.Data.LoginEquip + " -> " + e.Message);
            return;
        }
        if (string.IsNullOrEmpty(raw))
        {
            Debug.LogWarning("[LoginEquip] 表缺失或为空: Resources/" + ContentPaths.Data.LoginEquip);
            return;
        }

        var rows = GameTableCsv.ParseRows(raw);
        int ok = 0;
        for (int i = 1; i < rows.Count; i++)   // 第 0 行是表头
        {
            var c = rows[i];
            if (c == null || c.Length < 6) continue;
            string rowId = c[0].Trim();
            if (string.IsNullOrEmpty(rowId) || rowId.StartsWith("#")) continue;

            var r = new Row
            {
                id = rowId,
                day = GameTableCsv.TryInt(c, 1, 0),
                templateId = c.Length > 2 ? c[2].Trim() : "",
                rarity = c.Length > 3 ? c[3].Trim() : "",
                slot = c.Length > 4 ? c[4].Trim() : "",
                displayName = c.Length > 5 ? c[5].Trim() : "",
                mainAttr = c.Length > 6 ? c[6].Trim() : "",
                mainValue = c.Length > 7 ? GameTableCsv.TryFloat(c, 7, 0f) : 0f,
            };
            // 列 8 起全是副属性 "AttrType:Value:IsPercent"
            for (int col = 8; col < c.Length; col++)
            {
                if (TryParseSubAttr(c[col], out var sub)) r.subAttrs.Add(sub);
            }
            if (r.day <= 0 || string.IsNullOrEmpty(r.templateId)) continue;
            _rows.Add(r);
            _byDay[r.day] = r;   // 同一天重复配置以后者覆盖（配表错误可发现：见日志）
            ok++;
        }
        Debug.Log("[LoginEquip] 已加载 " + ok + " 行");
    }

    /// <summary>按新手天数取配置（starter 格 day 从 1 起）。</summary>
    public static bool TryGetByDay(int day, out Row row)
    {
        EnsureLoaded();
        return _byDay.TryGetValue(day, out row);
    }

    /// <summary>按配置 id 取配置（发奖链 Reward.hireId 承载 login_equip 的 id）。</summary>
    public static bool TryGetById(string id, out Row row)
    {
        EnsureLoaded();
        row = null;
        if (string.IsNullOrEmpty(id)) return false;
        for (int i = 0; i < _rows.Count; i++)
            if (_rows[i].id == id) { row = _rows[i]; return true; }
        return false;
    }

    /// <summary>全部配置行（只读）。</summary>
    public static IReadOnlyList<Row> AllRows
    {
        get { EnsureLoaded(); return _rows; }
    }

    /// <summary>
    /// 按配置造出完整装备实例（属性全来自表，代码无写死数值）。
    /// <para>流程：取模板 → GenerateFromTemplate(overrideRarity) → 覆盖主属性 → 追加副属性 → 命名/等级钳制。</para>
    /// <para>返回 null 表示任一环节失败（缺表 / 模板缺失 / 属性文本非法），调用方 fail closed、不发放。</para>
    /// </summary>
    public static EquipInstance BuildInstance(Row row, int heroLevel)
    {
        if (row == null || string.IsNullOrEmpty(row.templateId)) return null;

        var tpl = ConfigManager.Instance != null
            ? ConfigManager.Instance.GetEquipTemplate(row.templateId) : null;
        if (tpl == null)
        {
            Debug.LogError("[LoginEquip] 装备模板不存在，无法发放：" + row.templateId);
            return null;
        }

        Rarity rarity = ParseRarity(row.rarity);
        var inst = EquipInstance.GenerateFromTemplate(tpl, 0, Mathf.Max(1, heroLevel),
            overrideRarity: true, forcedRarity: rarity);
        inst.rarity = rarity;
        inst.templateId = row.templateId;

        // 主属性覆盖（写死值在表里）：找不到同类型条目就插到最前，不新增第二条。
        AttrType? main = ParseAttr(row.mainAttr);
        if (main.HasValue && row.mainValue > 0f)
            SpecialWeapons.OverrideMainAttr(inst, main.Value, row.mainValue);

        // 副属性：从表里逐条追加到基础段（baseAttrCount 之内），不被稀有度/星级随机系数再次放大。
        for (int i = 0; i < row.subAttrs.Count; i++)
        {
            var s = row.subAttrs[i];
            inst.attrBonus.Add(new AttrBonusData { attrType = s.attr, value = s.value, isPercent = s.isPercent });
            inst.baseAttrCount = inst.attrBonus.Count;
        }

        inst.equipName = string.IsNullOrEmpty(row.displayName)
            ? WeaponAffixSystem.RarityPrefix(rarity) + EquipNameGen.DisplayName(tpl)
            : row.displayName;
        // 必穿：requireLevel 钳到生成等级，避免抽到 +1 被等级校验挡下（同暮火之杖口径）。
        inst.requireLevel = Mathf.Min(inst.requireLevel, Mathf.Max(1, heroLevel));
        return inst;
    }

    /// <summary>"AttrType:Value:IsPercent" → SubAttr。任一段非法返回 false。</summary>
    static bool TryParseSubAttr(string s, out SubAttr sub)
    {
        sub = default;
        if (string.IsNullOrEmpty(s)) return false;
        var parts = s.Split(':');
        if (parts.Length < 3) return false;
        AttrType? attr = ParseAttr(parts[0]);
        if (!attr.HasValue) return false;
        if (!GameTableCsv.TryFloat(parts[1], out float value)) return false;
        if (!GameTableCsv.TryBool(parts[2], out bool isPercent)) return false;
        sub = new SubAttr { attr = attr.Value, value = value, isPercent = isPercent };
        return true;
    }

    /// <summary>表内稀有度文本 → Rarity 枚举；未知回退 Legendary（本表目前只有传奇，fail 也偏强不偏弱）。</summary>
    public static Rarity ParseRarity(string s)
    {
        switch ((s ?? "").Trim().ToLowerInvariant())
        {
            case "common": return Rarity.Common;
            case "uncommon": return Rarity.Uncommon;
            case "rare": return Rarity.Rare;
            case "epic": return Rarity.Epic;
            case "legend":
            case "legendary": return Rarity.Legendary;
            default:
                Debug.LogWarning("[LoginEquip] 未知稀有度 '" + s + "'，按 Legendary 处理");
                return Rarity.Legendary;
        }
    }

    /// <summary>表内属性文本 → AttrType。未知返回 null（调用方据此跳过、不覆盖）。</summary>
    public static AttrType? ParseAttr(string s)
    {
        switch ((s ?? "").Trim().ToLowerInvariant())
        {
            case "attack": return AttrType.Attack;
            case "magicattack": return AttrType.MagicAttack;
            case "defense": return AttrType.Defense;
            case "maxhp": return AttrType.MaxHp;
            case "attackspeed": return AttrType.AttackSpeed;
            case "critrate": return AttrType.CritRate;
            case "critdamage": return AttrType.CritDamage;
            case "lifesteal": return AttrType.LifeSteal;
            case "dodge": return AttrType.Dodge;
            case "movespeed": return AttrType.MoveSpeed;
            case "phy_power":
            case "phypower": return AttrType.PhyPower;
            case "magicpower": return AttrType.MagicPower;
            case "cooldownreduce": return AttrType.CooldownReduce;
            case "damagereduce": return AttrType.DamageReduce;
            case "firedamage": return AttrType.FireDamage;
            case "icedamage": return AttrType.IceDamage;
            default: return null;
        }
    }
}
