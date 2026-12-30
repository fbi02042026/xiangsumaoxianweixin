using System.Globalization;
using UnityEngine;

/// <summary>
/// 怪物层级视觉 / 反馈规格表：Assets/Data/Source/Tables/monster_tier_visual.csv
/// → Resources/Data/Tables/monster_tier_visual.bytes（改表后跑 Tools/sync_table_bytes.py monster_tier_visual）。
/// 缺表 / 缺行 / 解析失败一律回退 Fallback（与原硬编码行为一致），运行时行为不受表在不在影响。
/// 只给视觉与反馈链路读，不参与任何战斗数值。
/// </summary>
public static class MonsterTierVisualTable
{
    public struct Row
    {
        public bool revealOnHit;      // true = 受击才显血条（普通小怪）；false = 常显
        public float barWidthMul;     // 世界血条宽度倍率（乘在 GetHpBarWorldWidth 上）
        public float barHeight;       // 世界血条高度（世界单位）
        public Color fill;            // 血条填充色
        public Color bg;              // 血条底槽色
        public int ringMode;          // 0 不显示 JY 光环 / 1 沿用现有 JY 光环（不换贴图）
        public float victimVfxScale;  // 受击特效缩放
        public float killShakeAmp;    // 击杀追加震屏幅度（0 = 不震）
        public float killShakeDur;    // 击杀震屏时长（秒）
        public Color border;          // 血条描边色（borderWidth=0 时不使用）
        public float borderWidth;     // 血条描边单边宽度（世界单位，0 = 无描边）
    }

    static readonly Color DefaultFill = new Color(0.9f, 0.15f, 0.15f, 1f);
    static readonly Color DefaultBg = new Color(0.15f, 0f, 0f, 0.8f);

    static Row[] _rows;
    static bool _loaded;

    /// <summary>按层级取规格；未配 / 表缺失回退 Fallback。</summary>
    public static Row Get(MonsterTier tier) => Get((int)tier);

    public static Row Get(int tier)
    {
        EnsureLoaded();
        if (_rows != null && tier >= 0 && tier < _rows.Length && _rows[tier].barHeight > 0f)
            return _rows[tier];
        return Fallback(tier);
    }

    /// <summary>回退值 = 原硬编码行为：同款红条、仅精英/Boss 亮 JY 光环、受击缩放 1、不额外震屏。</summary>
    static Row Fallback(int tier)
    {
        return new Row
        {
            revealOnHit = tier <= 0,
            barWidthMul = 1f,
            barHeight = GameConfig.MONSTER_HP_BAR_HEIGHT,
            fill = DefaultFill,
            bg = DefaultBg,
            ringMode = tier >= 2 ? 1 : 0,
            victimVfxScale = 1f,
            killShakeAmp = 0f,
            killShakeDur = 0.2f,
            border = DefaultFill,
            borderWidth = 0f,
        };
    }

    static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            string raw = GameTableStore.LoadText(ContentPaths.Data.MonsterTierVisual);
            if (string.IsNullOrEmpty(raw))
            {
                Debug.LogWarning("[MonsterTierVisualTable] 表缺失: " + ContentPaths.Data.MonsterTierVisual + "（回退默认规格）");
                return;
            }
            var rows = GameTableCsv.ParseRows(raw);
            if (rows == null || rows.Count < 2) return;

            var arr = new Row[8];
            for (int i = 1; i < rows.Count; i++)
            {
                var c = rows[i];
                if (c == null || c.Length < 10) continue;
                string first = c[0].Trim();
                if (first.StartsWith("#")) continue;
                if (!int.TryParse(first, out int tier) || tier < 0 || tier >= arr.Length) continue;
                if (!GameTableCsv.TryFloat(c[3], out float height) || height <= 0f) continue;

                arr[tier] = new Row
                {
                    revealOnHit = c[1].Trim() != "0",
                    barWidthMul = GameTableCsv.TryFloat(c[2], out float w) ? w : 1f,
                    barHeight = height,
                    fill = ParseHex(c[4], DefaultFill),
                    bg = ParseHex(c[5], DefaultBg),
                    ringMode = int.TryParse(c[6].Trim(), out int rm) ? rm : 0,
                    victimVfxScale = GameTableCsv.TryFloat(c[7], out float vs) ? vs : 1f,
                    killShakeAmp = GameTableCsv.TryFloat(c[8], out float ka) ? ka : 0f,
                    killShakeDur = GameTableCsv.TryFloat(c[9], out float kd) ? kd : 0.2f,
                    // 【2026-12-30】描边两列追加在末尾，旧表缺列时回退无描边
                    border = c.Length > 10 ? ParseHex(c[10], DefaultFill) : DefaultFill,
                    borderWidth = c.Length > 11 && GameTableCsv.TryFloat(c[11], out float bw) ? Mathf.Max(0f, bw) : 0f,
                };
            }
            _rows = arr;
        }
        catch (System.Exception e)
        {
            // 构造 / 反序列化期调用 Resources.Load 会抛 Load is not allowed；宁可回退默认规格也不外抛
            Debug.LogWarning("[MonsterTierVisualTable] 表加载异常（回退默认规格）: " + e.Message);
        }
    }

    static Color ParseHex(string s, Color fallback)
    {
        if (string.IsNullOrEmpty(s)) return fallback;
        s = s.Trim();
        if (s.StartsWith("#")) s = s.Substring(1);
        if (s.Length != 6 && s.Length != 8) return fallback;
        if (!uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)) return fallback;
        if (s.Length == 6)
            return new Color(((v >> 16) & 0xFF) / 255f, ((v >> 8) & 0xFF) / 255f, (v & 0xFF) / 255f, 1f);
        return new Color(((v >> 24) & 0xFF) / 255f, ((v >> 16) & 0xFF) / 255f, ((v >> 8) & 0xFF) / 255f, (v & 0xFF) / 255f);
    }
}
