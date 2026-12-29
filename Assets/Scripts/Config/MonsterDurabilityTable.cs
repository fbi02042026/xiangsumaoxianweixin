using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 普通小怪血量档表：Assets/Data/Source/Tables/mob_durability.csv
/// → Resources/Data/Tables/mob_durability.bytes（改表后跑 Tools/sync_table_bytes.py mob_durability）。
/// 缺表 / 缺行一律回退 1.0（= 原行为，零影响）；只给主线正式关的无词缀普通怪读，
/// 词缀怪 / 精英 / Boss / 引导关 / 裂隙等其它玩法不读。
/// 消费点：Monster.Init（与 plainMobHpMul 同位置）+ EnemyPowerCalc.ComputeNormalUnit（同式同步，保证战力/门禁一致）。
/// </summary>
public static class MobDurabilityTable
{
    static readonly Dictionary<int, float> _ratioBySprite = new Dictionary<int, float>();
    static bool _loaded;

    public static bool HasData => _loaded && _ratioBySprite.Count > 0;

    public static void Reload()
    {
        _ratioBySprite.Clear();
        _loaded = false;
        EnsureLoaded();
    }

    static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        string raw = GameTableStore.LoadText(ContentPaths.Data.MobDurability);
        if (string.IsNullOrEmpty(raw)) return;
        var rows = GameTableCsv.ParseRows(raw);
        for (int i = 1; i < rows.Count; i++)
        {
            var c = rows[i];
            if (c.Length < 3) continue;
            if (!GameTableCsv.TryInt(c[0], out int sprite)) continue;
            if (!GameTableCsv.TryFloat(c[2], out float ratio) || ratio <= 0f) continue;
            _ratioBySprite[sprite] = ratio;
        }
    }

    /// <summary>该精灵的耐久倍率（相对本章 1 号标准怪 baseHp）；未配置返回 1（= 标准，原行为）。</summary>
    public static float GetRatio(int spriteIndex)
    {
        EnsureLoaded();
        return _ratioBySprite.TryGetValue(spriteIndex, out float r) ? r : 1f;
    }

    public static bool TryGetRatio(int spriteIndex, out float ratio)
    {
        EnsureLoaded();
        return _ratioBySprite.TryGetValue(spriteIndex, out ratio);
    }
}
