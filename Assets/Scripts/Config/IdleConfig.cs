using UnityEngine;

/// <summary>
/// 挂机系统参数表（2026-12-19 主人拍板定稿）。
/// <para>口径：按时间积累（每秒 tick），积累速率由当前主线章节进度决定。
/// 攒满 30 分钟（<see cref="ChestReadyMin"/>）即可领，领取后归零重计，发六类资源（金币/经验/装备/徽记/天赋石/钻石）。</para>
/// <para>来源：安卓端 IdleConfig.cs 基准值 + 本端对齐测算反推（α=0.3、N=100）。</para>
/// <para>静态常量类，改数值只改这里。</para>
/// </summary>
public static class IdleConfig
{
    // ============================================================
    // 一、章节进度系数 k（金币/经验随章节缩放）
    // ============================================================

    /// <summary>章节进度系数斜率 α（2026-12-19 对齐测算反推：挂机1h占同章一局收益 0.56~0.88，全落 0.5~1.0 区间）。</summary>
    public const float ChapterKAlpha = 0.3f;

    /// <summary>
    /// 当前章节的进度系数 k = 1 + α×(chapter−1)。
    /// 第1章=1.0，第8章=3.1（α=0.3）。金币/经验产出 = 基准 × k。
    /// </summary>
    public static float ChapterK(int chapter)
    {
        int ch = Mathf.Clamp(chapter, 1, 8);
        return 1f + ChapterKAlpha * (ch - 1);
    }

    /// <summary>
    /// 【2026-12-29 主人拍板「前期给的经验跟章节挂钩，不要让玩家升级太快」】挂机经验专属前期衰减系数：
    /// 只压经验，不动金币。第1章=0.3（前期慢），之后每章 +0.15，第6章起封顶 1.0（后期不再压，与原设计持平）。
    /// 最终挂机经验 = ChestExp × ChapterK(ch) × IdleExpEarlyDampen(ch)。
    /// 例：第1章 120×1.0×0.3 = 36/箱（≈432/小时，玩家全额），比原来 1440/小时 压到 3 成；第8章仍 120×3.1×1.0。
    /// </summary>
    public static float IdleExpEarlyDampen(int chapter)
    {
        int ch = Mathf.Clamp(chapter, 1, 8);
        return Mathf.Min(1.0f, 0.3f + 0.15f * (ch - 1));
    }

    // ============================================================
    // 二、金币 / 经验（随 k 缩放）
    // ============================================================

    /// <summary>挂机金币基准（每分钟，第1章）。实际 = GoldPerMin × k。</summary>
    public const int GoldPerMin = 10;

    /// <summary>每次领箱进宝箱的总经验基准（第1章）。实际 = ChestExp × k，领取时按人头平分。</summary>
    public const int ChestExp = 120;

    // ============================================================
    // 三、装备掉落（按几率掉 + 产能上限，封顶稀有）
    // ============================================================

    /// <summary>装备产能上限：1 小时最多 1~2 件（距上次掉落 < 窗口则不掉）。</summary>
    public const float EquipCapWindowSec = 3600f;
    /// <summary>装备产能上限件数（1 小时最多 2 件）。</summary>
    public const int EquipCapPerWindow = 2;
    /// <summary>装备掉落最小间隔（秒，1800=半小时，保证 1h ≤ 2 件）。</summary>
    public const float EquipSpacingSec = 1800f;

    /// <summary>装备掉率（每次领箱 roll，受产能窗口约束）。【待原型验证】</summary>
    public const float EquipDropChance = 0.30f;

    /// <summary>装备品质分布·前期（第1~2章）：普通/优秀/稀有。</summary>
    public const float EquipRareRateEarly = 0.10f;
    /// <summary>装备品质分布·中期（第3~5章）：普通/优秀/稀有。</summary>
    public const float EquipRareRateMid = 0.15f;
    /// <summary>装备品质分布·后期（第6~8章）：普通/优秀/稀有。稀有占比封顶 20%。</summary>
    public const float EquipRareRateLate = 0.20f;

    /// <summary>装备品质硬上限：封顶稀有，永不出传说（代码 if rolled==Legend → downgrade Rare）。</summary>
    public const bool EquipCapToRare = true;

    /// <summary>装备 bonusStar 恒定 0（不超精英+1 / boss+2）。</summary>
    public const int EquipBonusStar = 0;

    /// <summary>不要的装备折金币基数 N（2026-12-19 反推：普通×100 / 优秀×200 / 稀有×400）。</summary>
    public const int EquipCoinBaseN = 100;

    // ============================================================
    // 四、徽记 / 天赋石 / 钻石（不随 k 缩放）
    // ============================================================

    /// <summary>徽记掉落概率（补道具，养成材料）。</summary>
    public const float BadgeChance = 0.5f;

    /// <summary>天赋石每次固定发放（补道具，水槽）。</summary>
    public const int TalentStonePerClaim = 2;

    /// <summary>钻石掉落概率（硬通货，防后期通胀）。</summary>
    public const float DiamondChance = 0.4f;
    /// <summary>钻石掉落数量上限（1~Max）。</summary>
    public const int DiamondMax = 30;

    // ============================================================
    // 五、满箱 / 离线 / tick
    // ============================================================

    /// <summary>【2026-12-26 主人口径】每 5 分钟产出一份挂机奖励，攒出即可领（领取后归零重新攒 5 分钟）。</summary>
    public const float ChestReadyMin = 5f;
    /// <summary>宝箱进度标尺（0~100）。</summary>
    public const float ChestProgressMax = 100f;
    /// <summary>宝箱满进度所需秒数（唯一真源，供 tick 与离线补算共用）。</summary>
    public const float ChestReadySeconds = ChestReadyMin * 60f;

    /// <summary>离线累积上限（秒，8 小时）。</summary>
    public const long OfflineCapSeconds = 8 * 3600;

    /// <summary>挂机 tick 间隔（秒）。</summary>
    public const float TickInterval = 1f;

    /// <summary>面板道具列表刷新间隔（秒）；挂机时长/倒计时由 IdleRewardPopup 每秒实时刷新。</summary>
    public const float DisplayRefreshInterval = 10f;

    // ============================================================
    // 六、收取次数与冷却（2026-12-22 旧口径，2026-12-25 起保留常量但不再作为领取门槛）
    // ============================================================

    /// <summary>【历史保留，不再限制领取】旧总收取次数上限。</summary>
    public const int MaxClaimCount = 3;

    /// <summary>【历史保留，不再限制领取】旧第 1 次收取后冷却。</summary>
    public const long QuickCooldownSec = 4 * 3600;

    /// <summary>【历史保留，不再限制领取】旧第 2 次收取后冷却。</summary>
    public const long FullCooldownSec = 8 * 3600;

    /// <summary>【历史保留，不再收费】旧第 2 次收取钻石花费。</summary>
    public const int DiamondCost2nd = 100;

    /// <summary>【历史保留，不再收费】旧第 3 次收取钻石花费。</summary>
    public const int DiamondCost3rd = 200;

    // ============================================================
    // 七、双倍领取（2026-12-25 主人拍板：只有「领取」「双倍领取」两个按钮，
    // 取消加速领取/快速扫荡；双倍只翻道具与货币，装备不翻倍仍发 1 件。
    // 当前走钻石，以后接了广告由 AdGateway 双通道先广告后钻石）
    // ============================================================

    /// <summary>【2026-12-26 主人拍板】双倍领取钻石花费定 10（双倍按钮下方钻石图标数字同源本常量）。</summary>
    public const int DoubleClaimDiamondCost = 10;

    /// <summary>双倍领取倍率（只作用于金币/经验/钻石/天赋石/徽记，装备不翻倍）。</summary>
    public const int DoubleClaimMultiplier = 2;

    // ============================================================
    // 八、验收断言（Editor 自测用，改完数值跑一次）
    // ============================================================
    // [ ] ChapterK(1)=1.0、ChapterK(8)=3.1（α=0.3）
    // [ ] 挂机1h金币 = GoldPerMin×60×k，占同章一局收益 ∈ [0.5, 1.0]（α=0.3 全章达标）
    // [ ] 装备品质 ∈ {普通,优秀,稀有}，跑 1000 次断言永不传说
    // [ ] 装备 bonusStar 恒 0，不超精英(+1)/boss(+2)
    // [ ] 1 小时内装备 ≤ EquipCapPerWindow（2 件）
    // [ ] 不要的装备折金币：普通×100 / 优秀×200 / 稀有×400
    // [ ] 徽记/天赋石/钻石概率或固定发放，概率项公示
    // [ ] 每 5 分钟产出一份可领，领取后归零重攒 5 分钟，挂机时长/倒计时每秒实时刷新
    // [ ] 离线封顶 8 小时，超时不再累积
}
