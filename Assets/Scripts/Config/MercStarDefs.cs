/// <summary>
/// 佣兵局外升星纯数据表（2026-10-22 主人拍板，施工单《佣兵升星与本命碎片入包》T3）。
///
/// 口径（全部定稿，改动只动这里）：
///   · 【2026-11-30 主人拍板】首次获得 1 星，可升到 4 星（升星次数仍 3 次）；
///     覆盖原「获得时零星 / 上限 3 星」口径 —— 消耗表档位整体后移一档，金额不变。
///   · 升星消耗（本命碎片，按稀有度，按目标星 2/3/4）：
///       普通 10/30/50、稀有 10/20/40（2026-10-22 三次拍板，替代原 5/10/30）、传奇 2/3/5。
///   · 升星徽记消耗（该职业徽记，2026-10-23 主人拍板）：
///       普通 10/20/30（低级）、稀有 5/10/20（中级）、传奇 2/5/10（高级）——2026-11-10 拍板：所有品质每档都要徽记；2026-11-30 档位后移为 1→2 星起。
///   · 重复获得转化数：普通 ×10 / 稀有 ×5 / 传奇 ×1（替代 MercGrowInventory.DUP_FRAG_* 8/20/50）。
///   · 星级加成（外层乘区）：
///       每星 物攻(Attack)/物防(Defense)/魔攻(MagicAttack)/魔防(MagicDefense) +15%
///       【2026-11-11 主人拍板】物魔两组统一提到 +15%（覆盖 2026-10-22「攻8%/魔7%」旧口径）；
///       每星 生命(MaxHp) +15%（同日拍板新增，覆盖旧口径「血/移速不动」——移速依旧不动）。
///       攻/魔两个常量保留两份便于以后分开调。
///   · 满星总消耗（自洽校验）：普通 9 次重复 ×10 = 90、稀有 14 ×5 = 70、传奇 10 ×1 = 10。
///   · 无城镇等级限制（不挂任何解锁门）。
/// </summary>
public static class MercStarDefs
{
    /// <summary>局外升星上限。【2026-11-30 主人拍板】4 星满（获得时 1 星，升 3 次）。</summary>
    public const int MaxOutStar = 4;

    /// <summary>每星物攻/物防加成（+15%，外层乘区；2026-11-11 拍板从 8% 上调）。</summary>
    public const float AtkPctPerStar = 0.15f;

    /// <summary>每星魔攻/魔防加成（+15%，外层乘区；2026-11-11 拍板与物攻组统一，从 7% 上调）。</summary>
    public const float MagicPctPerStar = 0.15f;

    /// <summary>每星生命(MaxHp)加成（+15%，外层乘区；2026-11-11 拍板新增，旧口径血不动作废）。</summary>
    public const float HpPctPerStar = 0.15f;

    /// <summary>满星碎片攒够后的招募降权系数（权重 ×0.2，2026-10-22 主人拍板建议值，重掷照旧）。</summary>
    public const float FullStarRecruitDownWeight = 0.2f;

    /// <summary>
    /// 从当前星升到 targetStar（2~4；1 星为获得时初始档，无可升消耗）所需的该佣兵本命碎片数。
    /// targetStar 越界返回 0（调用方视为不可升）。
    /// 档位整体后移一档、金额不变：原 1/2/3 星消耗 → 现 2/3/4 星消耗（2026-11-30）。
    /// </summary>
    public static int StarUpCost(MercRosterDefs.MercRarity rarity, int targetStar)
    {
        switch (rarity)
        {
            case MercRosterDefs.MercRarity.Legendary:
                return targetStar == 2 ? 2 : targetStar == 3 ? 3 : targetStar == 4 ? 5 : 0;
            case MercRosterDefs.MercRarity.Rare:
                return targetStar == 2 ? 10 : targetStar == 3 ? 20 : targetStar == 4 ? 40 : 0;
            default:
                return targetStar == 2 ? 10 : targetStar == 3 ? 30 : targetStar == 4 ? 50 : 0;
        }
    }

    /// <summary>升星徽记档位：普通佣兵=低级("普通")、稀有=中级("稀有")、传奇=高级("传奇")。</summary>
    public static string BadgeTierOf(MercRosterDefs.MercRarity rarity)
    {
        switch (rarity)
        {
            case MercRosterDefs.MercRarity.Legendary: return "传奇";
            case MercRosterDefs.MercRarity.Rare: return "稀有";
            default: return "普通";
        }
    }

    /// <summary>
    /// 升到 targetStar（2~4）所需的**该职业**徽记数量；越界返回 0。
    /// 普通 10/20/30（低级）；稀有 5/10/20（中级）；传奇 2/5/10（高级）——档位整体后移一档、金额不变（2026-11-30）。
    /// </summary>
    public static int BadgeCost(MercRosterDefs.MercRarity rarity, int targetStar)
    {
        switch (rarity)
        {
            case MercRosterDefs.MercRarity.Legendary:
                return targetStar == 2 ? 2 : targetStar == 3 ? 5 : targetStar == 4 ? 10 : 0;
            case MercRosterDefs.MercRarity.Rare:
                return targetStar == 2 ? 5 : targetStar == 3 ? 10 : targetStar == 4 ? 20 : 0;
            default:
                return targetStar == 2 ? 10 : targetStar == 3 ? 20 : targetStar == 4 ? 30 : 0;
        }
    }

    /// <summary>买重复佣兵转本命碎片的数量（2026-10-22 拍板 10/5/1，替代旧 8/20/50）。</summary>
    public static int DupFragCount(MercRosterDefs.MercRarity rarity)
    {
        switch (rarity)
        {
            case MercRosterDefs.MercRarity.Legendary: return 1;
            case MercRosterDefs.MercRarity.Rare: return 5;
            default: return 10;
        }
    }

    // ============================ 升阶资金门槛（2026-10-22 新增）============================

    /// <summary>
    /// 升阶金币消耗（2026-10-22 主人拍板：升阶消耗玩家资金当门槛，传奇扣钻石、普通/稀有扣金币）。
    /// 以下为建议值待主人调：普通 300/600/1000、稀有 600/1200/2000（按目标星 2/3/4）；
    /// 传奇返回 0（走 DiamondCost）；targetStar 越界返回 0（调用方视为不可升）。档位整体后移一档（2026-11-30）。
    /// </summary>
    public static int GoldCost(MercRosterDefs.MercRarity rarity, int targetStar)
    {
        switch (rarity)
        {
            case MercRosterDefs.MercRarity.Legendary:
                return 0;   // 传奇扣钻石，见 DiamondCost
            case MercRosterDefs.MercRarity.Rare:
                return targetStar == 2 ? 600 : targetStar == 3 ? 1200 : targetStar == 4 ? 2000 : 0;
            default:
                return targetStar == 2 ? 300 : targetStar == 3 ? 600 : targetStar == 4 ? 1000 : 0;
        }
    }

    /// <summary>
    /// 升阶钻石消耗（2026-10-22 主人拍板：传奇消耗钻石）。仅传奇非 0，
    /// 200/400/600（按目标星 2/3/4；2026-11-30 档位整体后移一档，金额不变）；
    /// 其余稀有度、越界一律返回 0。
    /// </summary>
    public static int DiamondCost(MercRosterDefs.MercRarity rarity, int targetStar)
    {
        if (rarity != MercRosterDefs.MercRarity.Legendary) return 0;
        return targetStar == 2 ? 200 : targetStar == 3 ? 400 : targetStar == 4 ? 600 : 0;
    }

    /// <summary>该稀有度从 1 星升满 4 星的总消耗（降权阈值：普通90/稀有70/传奇10，三次升星总量不变）。</summary>
    public static int FullStarFragTotal(MercRosterDefs.MercRarity rarity)
    {
        int total = 0;
        for (int s = 2; s <= MaxOutStar; s++)
            total += StarUpCost(rarity, s);
        return total;
    }

    /// <summary>本命碎片道具 id 前缀（2026-10-22 施工单 T2：背包/邮件等处识别碎片道具用，唯一真源）。</summary>
    public const string FragmentIdPrefix = "item_frag_";

    /// <summary>该佣兵的本命碎片道具 id（item_defs.csv，T1 已落 22 行）。</summary>
    public static string FragmentItemId(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return null;
        return FragmentIdPrefix + hireId;
    }

    /// <summary>
    /// 从碎片道具 id 反解 hireId（2026-10-22 施工单 T2：背包碎片格叠佣兵头像用）；
    /// 不是碎片道具 id 返回 null。
    /// </summary>
    public static string HireIdOfFragmentItem(string defId)
    {
        if (string.IsNullOrEmpty(defId) || !defId.StartsWith(FragmentIdPrefix)) return null;
        var hireId = defId.Substring(FragmentIdPrefix.Length);
        return string.IsNullOrEmpty(hireId) ? null : hireId;
    }
}
