using UnityEngine;

/// <summary>
/// 史莱姆农场「诱饵经营」静态配置（2026-12-20 主人拍板口径）。
/// <para>诱饵 10 种（3 档 × 章段）：放诱饵 → 10 秒出怪窗口（史莱姆按概率出土）→ 冷却 → 再放；
/// 点史莱姆 = 免费抽奖（走 TownDrawSystem 精简池）。</para>
/// <para>静态常量类，改数值只改这里；诱饵本体走 item_defs.csv（背包占格只读）。</para>
/// </summary>
public static class FarmBaitDefs
{
    public enum BaitTier { Common = 0, Fragrant = 1,Garlick = 2 }

    /// <summary>诱饵定义（数值真源；id 对应 item_defs.csv 行）。</summary>
    public struct BaitDef
    {
        public string id;
        public string name;
        public BaitTier tier;
        /// <summary>该诱饵掉落的章节（1~8；金档 2~4 / 5~8 跨章）。</summary>
        public int chapter;
        /// <summary>一次放诱饵引来史莱姆数量下限 / 上限。</summary>
        public int minSlimes, maxSlimes;
        /// <summary>出怪窗口秒数（固定，不可升级）。</summary>
        public float windowSec;
        /// <summary>每只出土史莱姆的品质概率：普通 / 紫（稀有+） / 金（史诗+）。</summary>
        public float normalRate, rareRate, legendRate;
    }

    /// <summary>10 种诱饵（名字定稿 2026-12-20 主人确认）。</summary>
    public static readonly BaitDef[] Baits =
    {
        new BaitDef { id = "bait_c1_t0", name = "酸溜溜的浆果", tier = BaitTier.Common,  chapter = 1, minSlimes = 1, maxSlimes = 2, windowSec = 10f, normalRate = 0.98f, rareRate = 0.02f, legendRate = 0f },
        new BaitDef { id = "bait_c2_t0", name = "耐嚼的骷髅棒", tier = BaitTier.Common,  chapter = 2, minSlimes = 1, maxSlimes = 2, windowSec = 10f, normalRate = 0.98f, rareRate = 0.02f, legendRate = 0f },
        new BaitDef { id = "bait_c3_t0", name = "带泥的蟹钳", tier = BaitTier.Common,  chapter = 3, minSlimes = 2, maxSlimes = 3, windowSec = 10f, normalRate = 0.96f, rareRate = 0.04f, legendRate = 0f },
        new BaitDef { id = "bait_c4_t0", name = "沾土的麦穗", tier = BaitTier.Common,  chapter = 4, minSlimes = 2, maxSlimes = 3, windowSec = 10f, normalRate = 0.96f, rareRate = 0.04f, legendRate = 0f },
        new BaitDef { id = "bait_c5_t1", name = "咸腥的鱼干", tier = BaitTier.Fragrant, chapter = 5, minSlimes = 3, maxSlimes = 4, windowSec = 15f, normalRate = 0.93f, rareRate = 0.06f, legendRate = 0f },
        new BaitDef { id = "bait_c6_t1", name = "烤焦的岩菇", tier = BaitTier.Fragrant, chapter = 6, minSlimes = 3, maxSlimes = 4, windowSec = 15f, normalRate = 0.93f, rareRate = 0.06f, legendRate = 0f },
        new BaitDef { id = "bait_c7_t1", name = "硫磺味的烤串", tier = BaitTier.Fragrant, chapter = 7, minSlimes = 4, maxSlimes = 5, windowSec = 16f, normalRate = 0.90f, rareRate = 0.08f, legendRate = 0.02f },
        new BaitDef { id = "bait_c8_t1", name = "冻邦邦的猛犸肉", tier = BaitTier.Fragrant, chapter = 8, minSlimes = 4, maxSlimes = 5, windowSec = 16f, normalRate = 0.90f, rareRate = 0.08f, legendRate = 0.02f },
        new BaitDef { id = "bait_c2_t2", name = "蒜味的僵尸宴", tier = BaitTier.Garlick,  chapter = 2, minSlimes = 5, maxSlimes = 7, windowSec = 20f, normalRate = 0.87f, rareRate = 0.09f, legendRate = 0.03f },
        new BaitDef { id = "bait_c5_t2", name = "熔岩冰淇淋", tier = BaitTier.Garlick,  chapter = 5, minSlimes = 6, maxSlimes = 7, windowSec = 22f, normalRate = 0.84f, rareRate = 0.10f, legendRate = 0.06f },
    };

    /// <summary>按 id 查诱饵定义；查不到返回 null（不静默兜底）。</summary>
    public static BaitDef? Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        for (int i = 0; i < Baits.Length; i++) if (Baits[i].id == id) return Baits[i];
        return null;
    }

    /// <summary>当前章节可掉的诱饵池（按 chapter 归属；金档 Ch2 起进池）。</summary>
    public static BaitDef[] PoolForChapter(int chapter)
    {
        var list = new System.Collections.Generic.List<BaitDef>();
        for (int i = 0; i < Baits.Length; i++)
        {
            var b = Baits[i];
            if (b.tier == BaitTier.Garlick && chapter < 2) continue;   // 金档第二章起才进池
            if (b.chapter == chapter) list.Add(b);
        }
        return list.ToArray();
    }

    /// <summary>结算后掉落掷点：该章诱饵池内按档位权重抽一支（小怪 60 / 精英 30 / Boss 10）。</summary>
    public static BaitDef RollForChapter(int chapter)
    {
        var pool = PoolForChapter(chapter);
        if (pool.Length == 0) return Baits[0];
        int r = Random.Range(0, 100);
        BaitTier want = r < 60 ? BaitTier.Common : r < 90 ? BaitTier.Fragrant : BaitTier.Garlick;
        for (int i = 0; i < pool.Length; i++) if (pool[i].tier == want) return pool[i];
        return pool[0];
    }

    // ============================================================
    // 农场升级（3 轨；金币消耗，真源 SaveData.farmUp*）
    // ⚠ *Levels 是「可购买级数」（等级 0→Levels）：效果函数 Clamp 上界必须用 Levels，
    //   成本数组长度 = Levels、只在购买前调用（level < Levels），Clamp 用 Levels-1 正确。
    // ============================================================

    /// <summary>鸡腿冷却：初始 2h，每级 −10min，最快 1h（6 级）。</summary>
    public static int CooldownLevels => 6;
    public static int CooldownCost(int level) => new[] { 500, 1500, 4000, 10000, 20000, 40000 }[Mathf.Clamp(level, 0, CooldownLevels - 1)];
    public static float CooldownMin(int level) => 120f - 10f * Mathf.Clamp(level, 0, CooldownLevels);

    /// <summary>出现概率：初始 50%，每级 +5%，上限 90%（8 级）。</summary>
    public static int ChanceLevels => 8;
    public static int ChanceCost(int level) => new[] { 800, 2500, 6000, 15000, 30000, 60000, 120000, 240000 }[Mathf.Clamp(level, 0, ChanceLevels - 1)];
    public static float SpawnChance(int level) => Mathf.Min(0.90f, 0.50f + 0.05f * Mathf.Clamp(level, 0, ChanceLevels));

    /// <summary>农场扩容：初始 10 只，每级 +2，上限 30（10 级）。</summary>
    public static int CapLevels => 10;
    public static int CapCost(int level) => new[] { 3000, 8000, 18000, 40000, 80000, 160000, 320000, 640000, 1280000, 2560000 }[Mathf.Clamp(level, 0, CapLevels - 1)];
    public static int FarmCap(int level) => Mathf.Min(30, 10 + 2 * Mathf.Clamp(level, 0, CapLevels));
}
