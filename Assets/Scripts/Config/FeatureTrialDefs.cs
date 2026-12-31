using System.Collections.Generic;

/// <summary>
/// 功能解锁「一次体验」试用包 · 唯一出口（2026-12-27 主人拍板）。
///
/// 口径（主人原话）：
/// · 「开启这个功能的时候要先给一定数量的道具让玩家去试几次，尝到甜头；以后其他的功能都要按这个来，
///    要有前置和试的时间给玩家」；
/// · 【2026-12-27 收口】「按最优效果来，只要达到我要的效果，洗炼只给一次洗炼的道具和金币就行，不用给太多，
///    其他功能也是」——每包只给「刚好体验一次」的量，不屯富余，不做大礼包。
///
/// 只给**有消耗口**的功能配试用包（没消耗的功能本来就能免费点，发了也没用）：
/// ├ 史莱姆农场（第 5 关）→ 钻石 ×50（= 单抽价，体验一次单抽；2026-12-31 抽奖改按钻石）
/// ├ 佣兵招募（第 8 关）→ 金币 ×1000（= 普通佣兵第 1 次招募价；首通另有免费三选一，这是让玩家自己再招一次）
/// └ 装备洗炼（第 10 关）→ 洗练石 ×3 + 金币 ×100（= 稀有品质单件第 1 次洗炼的量）
///
/// 幂等与补发：
/// · 是否已发记在 <c>SaveData.featureTrialMask</c> 的位上（<see cref="Bit*"/>）；
/// · 老档（改版前已解锁这些功能）在存档加载时一次性补发，不重复；
/// · 判定读 <see cref="FeatureUnlock"/> 门槛（同源），不另写关卡号；
/// · 【2026-12-27 主人口径】**静默入账**：开启功能后自动给，不弹 toast、不单独发消息。
///
/// 🔴 改量只改这里的常量（洗炼量直接由 <see cref="EquipReforgeDefs"/> 的消耗公式算出，不写死数字）。
/// </summary>
public static class FeatureTrialDefs
{
    // ── 存档位（SaveData.featureTrialMask）──────────────────────────
    public const int BitSlimeFarm = 1 << 0;
    public const int BitMercRecruit = 1 << 1;
    public const int BitRefine = 1 << 2;
    /// <summary>全部已定义位（用于校验/日志）。</summary>
    public const int AllBits = BitSlimeFarm | BitMercRecruit | BitRefine;

    /// <summary>农场试用诱饵：第 1 章普通诱饵（<see cref="FarmBaitDefs"/> 里 bait_c1_t0 = 酸溜溜的浆果）。【2026-12-27 诱饵停用，保留常量防外部引用】</summary>
    public const string TrialBaitId = "bait_c1_t0";

    /// <summary>农场试用包（2026-12-31 抽奖改按钻石后）：钻石 = 单抽价（现 50 钻），刚好体验一次单抽。</summary>
    public static int TrialSlimeFarmDiamond => TownDrawDefs.SingleCostDiamond;

    /// <summary>洗炼试用包的洗练石量 = 稀有品质单件第 1 次洗炼的消耗（现为 3 石）；不写死数字，跟消耗公式同源。</summary>
    public static int TrialRefineStone => EquipReforgeDefs.StoneCost(Rarity.Rare, 0, 0);
    /// <summary>洗炼试用包的金币量 = 单件第 1 次洗炼的金币消耗（现为 100 金）。</summary>
    public static int TrialRefineGold => EquipReforgeDefs.GoldCost(0);
    /// <summary>招募试用包：金币 = 普通佣兵第 1 次招募价（现为 1000 金；<see cref="MercHireSession.CommonRecruitBaseGold"/>，不写死数字）。
    /// 第 8 关首通已送一次免费三选一；这里让玩家自己再招一次，体验「招募」消耗。</summary>
    public static int TrialRecruitGold => MercHireSession.CommonRecruitBaseGold;

    /// <summary>该位是否已发过。</summary>
    public static bool IsGranted(SaveData data, int bit)
        => data != null && (data.featureTrialMask & bit) != 0;

    /// <summary>
    /// 列出当前**该发却还没发**的位（纯函数，不碰存档、不依赖 SaveSystem，测试直接调）。
    /// 判定与 FeatureUnlock 同源：功能已解锁 且 位未置。
    /// </summary>
    public static List<int> PendingBits(SaveData data)
    {
        var list = new List<int>(3);
        if (data == null) return list;
        if (!IsGranted(data, BitSlimeFarm) && FeatureUnlock.SlimeFarmOpen(data)) list.Add(BitSlimeFarm);
        if (!IsGranted(data, BitMercRecruit) && FeatureUnlock.MercRecruitOpen(data)) list.Add(BitMercRecruit);
        if (!IsGranted(data, BitRefine) && FeatureUnlock.RefineOpen(data)) list.Add(BitRefine);
        return list;
    }

    /// <summary>
    /// 把「该发没发」的试用包全部发进存档（幂等）。
    /// </summary>
    /// <returns>本次实际发放的包数（0 = 没有新的可发）。</returns>
    public static int TryGrantAll()
    {
        var sys = SaveSystem.Instance;
        var data = sys != null ? sys.Data : null;
        if (data == null) return 0;

        var pending = PendingBits(data);
        int granted = 0;
        for (int i = 0; i < pending.Count; i++)
        {
            int bit = pending[i];
            bool ok = GrantOne(bit);
            if (!ok) continue;   // 发放失败不置位，下次再试（不吞玩家的包）
            data.featureTrialMask |= bit;
            granted++;
        }
        return granted;
    }

    /// <summary>按位发一份包（只入账不 Save，Save 由调用方统一做）。</summary>
    static bool GrantOne(int bit)
    {
        switch (bit)
        {
            case BitSlimeFarm:
                // 【2026-12-31】抽奖改按钻石 → 农场试用包发「一次单抽」的钻石（与单抽价同源）
                ResourceWallet.Add(ResourceWallet.ResourceType.Diamond, TrialSlimeFarmDiamond, save: false, notify: false);
                return true;
            case BitMercRecruit:
                ResourceWallet.Add(ResourceWallet.ResourceType.Gold, TrialRecruitGold, save: false, notify: false);
                return true;
            case BitRefine:
                ResourceWallet.Add(ResourceWallet.ResourceType.EnchantStone, TrialRefineStone, save: false, notify: false);
                ResourceWallet.Add(ResourceWallet.ResourceType.Gold, TrialRefineGold, save: false, notify: false);
                return true;
            default:
                return false;
        }
    }
}
