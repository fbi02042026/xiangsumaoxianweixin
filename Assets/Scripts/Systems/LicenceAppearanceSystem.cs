using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 执照外观系统（2027-01-01 新增）：翅膀 / 光环 / 战马三类外观的解锁、穿戴、属性与图源。
/// <para>获取口径（主人拍板）：翅膀＝执照「领取奖励」时宝箱随机掉一件（三款集齐后再领只发执照常规奖励）；
/// 光环＝执照过 A 档解锁（halo_0 头后竖环）；战马＝执照过 S 档解锁（骑乘渲染见 HeroAppearanceFx.Mount.cs：
/// SPUM 马单位 HorseRoot 骨架 + SPUMHorseController + Horse1 分件，骑手挂 Acc/Root 挂点）。</para>
/// <para>属性数值一律走 appearance_stats.csv（LicenceAppearanceTable），不写死。
/// 存档字段 licenceWingMask / licenceWingEquipped（JsonUtility 老档缺字段取默认值，天然兼容）。</para>
/// </summary>
public static class LicenceAppearanceSystem
{
    // ── 翅膀定义（三款，图源 Assets/Resources/UI/LicenceAppearance/wing_N.png）──
    public struct WingDef
    {
        public int idx;
        public string item;      // 表键（appearance_stats.csv）
        public string name;      // 展示名
        public string spritePath;// Resources 路径（不含扩展名）
        public Color glowColor;  // 外发光染色（复用 EquipGroundDropFx「外形染色叠盘」结论：单层抬不动，多层叠加）
    }

    public static readonly WingDef[] Wings =
    {
        new WingDef { idx = 0, item = "wing_0", name = "白蓝金羽翼",   spritePath = "UI/LicenceAppearance/wing_0", glowColor = new Color(1f, 0.92f, 0.62f) },
        new WingDef { idx = 1, item = "wing_1", name = "纯白大天使之翼", spritePath = "UI/LicenceAppearance/wing_1", glowColor = new Color(0.92f, 0.96f, 1f) },
        new WingDef { idx = 2, item = "wing_2", name = "霜蓝凤凰之翼",  spritePath = "UI/LicenceAppearance/wing_2", glowColor = new Color(0.62f, 0.86f, 1f) },
    };

    // ── 光环定义（halo_0 = 预览页挑选页 A 款「头后竖环」）──
    public const string HaloItem = "halo_0";
    // 2027-01-01 主人拍板：光环改大、发光，做成如来脑后那种佛光轮 ——
    // 法轮用 halo_1（双圈符文 + 四菱形，原「预留 B 款」转正）+ halo_glow（辉光盘）+ halo_ray（单道光束，14 根追光慢转）
    public const string HaloSpritePath = "UI/LicenceAppearance/halo_1";
    public const string HaloGlowPath = "UI/LicenceAppearance/halo_glow";
    public const string HaloRayPath = "UI/LicenceAppearance/halo_ray";
    public static readonly Color HaloGlowColor = new Color(1f, 0.84f, 0.36f);

    /// <summary>光环解锁档：执照 ≥ A（2027-01-01 23:45 五档表下标 3：D0/C1/B2/A3/S4）。</summary>
    public const int HaloUnlockLicenceIdx = 3;
    /// <summary>战马解锁档：执照 ≥ S（五档表下标 4）。</summary>
    public const int HorseUnlockLicenceIdx = 4;

    // ── 存档读写 ──
    static SaveData Data => SaveSystem.Instance?.Data;

    /// <summary>翅膀拥有位掩码（bit N = 拥有第 N 款）。</summary>
    public static int WingMask
    {
        get
        {
            var d = Data;
            if (d == null) return 0;
            if (d.licenceWingMask < 0) d.licenceWingMask = 0;   // 防御：非法负值归零
            return d.licenceWingMask;
        }
    }

    /// <summary>当前穿戴的翅膀下标；-1 = 未穿（未拥有时恒 -1）。</summary>
    public static int EquippedWingIdx
    {
        get
        {
            var d = Data;
            if (d == null) return -1;
            int idx = d.licenceWingEquipped;
            if (idx < -1) idx = -1;
            if (idx >= 0 && (WingMask & (1 << idx)) == 0) return -1;   // 穿了没拥有的（清档/坏档）→ 视为未穿
            return idx;
        }
    }

    /// <summary>光环是否已解锁（执照过 A）。</summary>
    public static bool HaloUnlocked => LicenceSystem.Current >= HaloUnlockLicenceIdx;
    /// <summary>战马是否已解锁（执照过 S）。骑乘渲染见 HeroAppearanceFx.ShowMount。</summary>
    public static bool HorseUnlocked => LicenceSystem.Current >= HorseUnlockLicenceIdx;

    /// <summary>拥有但未穿戴的翅膀下标列表（图鉴/后续换装 UI 用）。</summary>
    public static List<int> OwnedWings()
    {
        var res = new List<int>();
        int mask = WingMask;
        for (int i = 0; i < Wings.Length; i++)
            if ((mask & (1 << i)) != 0) res.Add(i);
        return res;
    }

    /// <summary>
    /// 宝箱随机掉一件翅膀：从未拥有的款式里随机抽一款，拥有即落盘。
    /// 三款全有 → 返回 -1（调用方照常弹「外观已集齐」，执照常规奖励不受影响）。
    /// </summary>
    public static int RollGrantWing()
    {
        var d = Data;
        if (d == null)
        {
            Debug.LogError("[LicenceAppearance] 存档未就绪，翅膀无法发放（不兜底）");
            return -1;
        }
        var unowned = new List<int>();
        int mask = WingMask;
        for (int i = 0; i < Wings.Length; i++)
            if ((mask & (1 << i)) == 0) unowned.Add(i);
        if (unowned.Count == 0) return -1;

        int pick = unowned[Random.Range(0, unowned.Count)];
        d.licenceWingMask = mask | (1 << pick);
        d.licenceWingEquipped = -1;   // 掉落先不入装：点弹窗「确定」才穿上（EquipWing 内落盘）
        SaveSystem.Instance?.Save();
        Debug.Log($"[LicenceAppearance] 宝箱开出翅膀：{Wings[pick].name}");
        return pick;
    }

    /// <summary>穿上翅膀（落盘）。未拥有时拒绝并返回 false。</summary>
    public static bool EquipWing(int idx)
    {
        var d = Data;
        if (d == null || idx < 0 || idx >= Wings.Length) return false;
        if ((WingMask & (1 << idx)) == 0)
        {
            Debug.LogError($"[LicenceAppearance] 翅膀 {Wings[idx].name} 未拥有，禁止穿戴");
            return false;
        }
        if (d.licenceWingEquipped == idx) return true;
        d.licenceWingEquipped = idx;
        SaveSystem.Instance?.Save();
        Debug.Log($"[LicenceAppearance] 已穿戴翅膀：{Wings[idx].name}");
        HeroAppearanceFx.RefreshAll();   // 主角常驻时即时刷新外观（不常驻则战斗 Awake/OnEnable 自然重刷）
        return true;
    }

    /// <summary>
    /// 当前全部生效的外观属性加成（翅膀 + 光环 + 战马），喂给 AttrSystem.RecalcAllAttr。
    /// 各件未解锁 / 未穿戴时自然缺项；表缺失时返回空表（加载器已 LogError）。
    /// </summary>
    public static List<AttrBonusData> BuildBonusList()
    {
        var res = new List<AttrBonusData>();
        int wing = EquippedWingIdx;
        if (wing >= 0) res.AddRange(LicenceAppearanceTable.BuildBonus(Wings[wing].item));
        if (HaloUnlocked) res.AddRange(LicenceAppearanceTable.BuildBonus(HaloItem));
        if (HorseUnlocked) res.AddRange(LicenceAppearanceTable.BuildBonus("horse"));
        return res;
    }

    /// <summary>某件外观的属性行文案（弹窗展示用）；无行返回空数组。</summary>
    public static string[] DescribeStats(string item)
    {
        var rows = LicenceAppearanceTable.FindAll(item);
        var lines = new string[rows.Count];
        for (int i = 0; i < rows.Count; i++) lines[i] = LicenceAppearanceTable.Describe(rows[i]);
        return lines;
    }

    /// <summary>【清档硬规则】进程级 static 无状态可清；存档字段清档后取默认值（无翅未穿）。</summary>
    public static void ResetForNewGame() { }
}
