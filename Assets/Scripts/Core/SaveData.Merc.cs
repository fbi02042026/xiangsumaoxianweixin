using System;
using System.Collections.Generic;

/// <summary>
/// SaveData 佣兵相关读写（2026-12-29 从 SaveData.cs 纯位移拆出，内容原样未改）。
/// 局外星/等级/经验/养成、招募、抽奖池、信任好感与礼物、卷轴迁移。
/// </summary>
public partial class SaveData
{
    /// <summary>查佣兵局外星（hireId；没有记录 = 1 星 = 首次获得档）。【2026-11-30 主人拍板】</summary>
    public int GetMercOutStar(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return 1;
        return mercOutStars != null && mercOutStars.TryGetValue(hireId, out int v) ? Math.Max(1, v) : 1;
    }

    /// <summary>写佣兵局外星（只落运行时字典；entries 由 SyncListsFromRuntime 在存档时镜像）。下限 1 星。</summary>
    public void SetMercOutStar(string hireId, int star)
    {
        if (string.IsNullOrEmpty(hireId)) return;
        mercOutStars ??= new Dictionary<string, int>();
        mercOutStars[hireId] = Math.Max(1, star);
    }

    /// <summary>查佣兵等级原值（hireId；无记录返回 0 = 从没写过，调用方按 Lv1 处理）。</summary>
    public int GetMercLevelRaw(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return 0;
        return mercLevels != null && mercLevels.TryGetValue(hireId, out int v) ? v : 0;
    }

    /// <summary>写佣兵等级（只落运行时字典；entries 由 SyncListsFromRuntime 在存档时镜像）。</summary>
    public void SetMercLevel(string hireId, int level)
    {
        if (string.IsNullOrEmpty(hireId)) return;
        mercLevels ??= new Dictionary<string, int>();
        mercLevels[hireId] = Math.Max(1, level);
    }

    /// <summary>查佣兵当前级内经验（hireId；无记录返回 0）。</summary>
    public int GetMercExpRaw(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return 0;
        return mercExp != null && mercExp.TryGetValue(hireId, out int v) ? v : 0;
    }

    /// <summary>写佣兵当前级内经验（只落运行时字典；entries 由 SyncListsFromRuntime 镜像）。</summary>
    public void SetMercExp(string hireId, int exp)
    {
        if (string.IsNullOrEmpty(hireId)) return;
        mercExp ??= new Dictionary<string, int>();
        mercExp[hireId] = Math.Max(0, exp);
    }

    /// <summary>查佣兵养成记录（hireId；没有记录返回 null，调用方按 Lv1 无加成处理，旧存档兼容）。</summary>
    public MercGrowEntry GetMercGrow(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return null;
        return mercGrow != null && mercGrow.TryGetValue(hireId, out var e) ? e : null;
    }

    /// <summary>
    /// 卷轴体系改版迁移（2026-10-17 主人拍板）：稀有用「普通卷轴」、传奇用「高级招募卷轴」招募后，
    /// 旧「稀有招募卷」（mercScrollRare）失去用途——一次性折算进普通卷轴并清零（幂等：清零后不再触发）。
    /// </summary>
    void MigrateMercScrolls()
    {
        if (mercScrollRare > 0)
        {
            mercScrollCommon += mercScrollRare;
            mercScrollRare = 0;
        }
    }

    /// <summary>
    /// 【2026-12-15 主人拍板】新档不再默认送任何佣兵（「默认两白」整体取消）：
    /// 第一位来自第 5 关小白剧情（H011），第二位来自第 7 关酒馆三选一，另可第 4 关每日登录领塔克。
    /// 本方法保留为空名单的幂等播种口（老档已有解锁的不受影响），别再往里塞默认 H 编号。
    /// </summary>
    void SeedDefaultUnlockedMercs()
    {
        unlockedMercIds ??= new HashSet<string>();
        foreach (string id in DefaultUnlockedMercIds)
        {
            unlockedMercIds.Add(id);
            // 【2026-10-20 主人拍板】默认名单也记获得顺序（幂等），初始三白按名单序排最前
            RecordMercUnlockOrder(id);
        }
        unlockedMercEntries = FromIdSet(unlockedMercIds);
        // 【2026-10-13 主人拍板】抽奖池同步播种：默认名单进池
        // （2026-10-20 塔克移出默认名单后初期 3 白占 3 格，第 4 格由 D1 领塔克后 EnsurePoolFilled 补上）
        SeedDrawPoolIfEmpty();
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】抽奖池播种（幂等，新档 / 老档第一次进新版都走）：
    /// 池子不满开放格数就走 <see cref="EnsurePoolFilled"/> 自动补满
    /// （主人拍板「池子最少要补全 会自动补全」，玩家点开酒馆时池子已经是满的）。
    /// 【2026-10-20 二次拍板】塔克不再在此无条件补进解锁——改由每日登录 D1 真发本体，
    /// GrantOne 解锁佣兵后自动 EnsurePoolFilled 补进池子（照 MailSystem 先例）。
    /// </summary>
    void SeedDrawPoolIfEmpty()
    {
        mercDrawPool ??= new List<string>();
        EnsurePoolFilled();
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】池子自动补全：不足开放格数时，从未上架的已解锁佣兵按
    /// 稀有度（传说 → 稀有 → 普通）+ 花名册表序补满；候选耗尽（已获得全在池里）才留空格。
    /// 下架（<see cref="RemoveFromDrawPool"/>）后系统立即调它 —— 玩家点开酒馆看到的池子永远是满的。
    /// </summary>
    public bool EnsurePoolFilled()
    {
        if (mercDrawPool == null) mercDrawPool = new List<string>();
        if (unlockedMercIds == null) return false;
        int slots = DrawPoolSlots;
        bool changed = false;
        // 【2026-12-12 主人拍板「砍到 3 固定」】老档若存了 4~5 条（旧 5 格口径攒的），裁到容量内：
        // 保序留前 slots 条，多出的不再显示/不可上阵，避免隐形残留
        if (mercDrawPool.Count > slots)
        {
            while (mercDrawPool.Count > slots) mercDrawPool.RemoveAt(mercDrawPool.Count - 1);
            changed = true;
        }
        IReadOnlyList<MercRosterDefs.Def> all = MercRosterDefs.All;
        // 稀有度从高到低三段扫（不猜枚举数值，显式按档位过）
        for (int pass = 0; pass < 3 && mercDrawPool.Count < slots; pass++)
        {
            var tier = pass == 0 ? MercRosterDefs.MercRarity.Legendary
                : pass == 1 ? MercRosterDefs.MercRarity.Rare
                : MercRosterDefs.MercRarity.Common;
            for (int i = 0; i < all.Count && mercDrawPool.Count < slots; i++)
            {
                var d = all[i];
                if (d.Rarity != tier) continue;
                if (!unlockedMercIds.Contains(d.HireId)) continue;
                // 【2026-12-13 主人拍板】「待玩家手动上阵」的佣兵不自动补进队列（每日登录 D1 塔克）：
                // 玩家领了但没点「上阵」时，队列必须保持空的那些格，引导才有意义。
                if (!string.IsNullOrEmpty(pendingEnlistHireId) && d.HireId == pendingEnlistHireId) continue;
                if (!mercDrawPool.Contains(d.HireId)) { mercDrawPool.Add(d.HireId); changed = true; }
            }
        }
        if (changed) mercDrawPoolEntries = FromIdList(mercDrawPool);
        return changed;
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】上架进池（酒馆点已获得佣兵）。池满返回 false（UI 走替换弹窗流）。
    /// 返回是否变化。
    /// </summary>
    public bool AddToDrawPool(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return false;
        if (unlockedMercIds == null || !unlockedMercIds.Contains(hireId)) return false;
        if (mercDrawPool == null) mercDrawPool = new List<string>();
        if (mercDrawPool.Contains(hireId)) return false;
        if (mercDrawPool.Count >= DrawPoolSlots) return false;
        mercDrawPool.Add(hireId);
        // 【2026-12-13】玩家亲手把它上阵了：清掉「待上阵」标记（此后补池不再跳过它）。
        if (pendingEnlistHireId == hireId) pendingEnlistHireId = "";
        mercDrawPoolEntries = FromIdList(mercDrawPool);
        return true;
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】从池里移除并立即自动补全（池格右上角红「−」的下架流）。
    /// 候选耗尽（已获得全在池里）才留空格。返回是否变化。
    /// </summary>
    public bool RemoveFromDrawPool(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return false;
        if (mercDrawPool == null || !mercDrawPool.Remove(hireId)) return false;
        EnsurePoolFilled();
        mercDrawPoolEntries = FromIdList(mercDrawPool);
        return true;
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】池满时点已获得佣兵 → 弹替换弹窗 → 换入换出（一次成对操作）。
    /// 两者都须已解锁、被换的须在池里。返回是否变化。
    /// 【2026-10-20 主人拍板】换上的原地顶替被换下的那个位置（按位置来，不追加队尾不排序）。
    /// </summary>
    public bool SwapInDrawPool(string inHireId, string outHireId)
    {
        if (string.IsNullOrEmpty(inHireId) || string.IsNullOrEmpty(outHireId)) return false;
        if (inHireId == outHireId) return false;
        if (unlockedMercIds == null || !unlockedMercIds.Contains(inHireId)) return false;
        if (mercDrawPool == null || !mercDrawPool.Contains(outHireId) || mercDrawPool.Contains(inHireId)) return false;
        int idx = mercDrawPool.IndexOf(outHireId);
        if (idx < 0) return false;
        mercDrawPool[idx] = inHireId;
        // 【2026-12-13】替换上阵也算玩家亲手操作：清掉「待上阵」标记。
        if (pendingEnlistHireId == inHireId) pendingEnlistHireId = "";
        mercDrawPoolEntries = FromIdList(mercDrawPool);
        return true;
    }

    /// <summary>
    /// 【2026-12-15 主人拍板「把默认的两白去掉」】新档**不默认解锁任何佣兵**。
    /// H011 小白改由第 5 关剧情入队并记为已获得；H003 塔克走第 4 关每日登录 D1；
    /// 第 7 关开放酒馆三选一时免费抽一位。老档已解锁的不回收。
    /// 保留空数组而非删字段，避免外部引用断链；任何恢复默认名单的写法都是口径回退。
    /// </summary>
    public static readonly string[] DefaultUnlockedMercIds = new string[0];

    // === 佣兵招募次数（2026-10-31 主人拍板「同样的佣兵每次抽加500」）===

    /// <summary>该佣兵累计被招募（购买）过几次；旧档 / 没买过 = 0。
    /// 普通佣兵招募价 = 1000 + 500 × 本值（唯一消费方 <see cref="MercHireSession.GoldCost"/>）。</summary>
    public int GetMercRecruitCount(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return 0;
        mercRecruitCountEntries ??= new List<StringIntEntry>();
        for (int i = 0; i < mercRecruitCountEntries.Count; i++)
        {
            var e = mercRecruitCountEntries[i];
            if (e != null && e.id == hireId) return e.value;
        }
        return 0;
    }

    /// <summary>记一次招募：首次购买与「重复购买转本命碎片」都算一次 → 该佣兵下次价格 +500。
    /// 由 <see cref="MercHireSession.NoteRecruit"/> 统一调用（别在 UI 里直接改列表）。</summary>
    public void NoteMercRecruit(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return;
        mercRecruitCountEntries ??= new List<StringIntEntry>();
        for (int i = 0; i < mercRecruitCountEntries.Count; i++)
        {
            var e = mercRecruitCountEntries[i];
            if (e != null && e.id == hireId) { e.value++; return; }
        }
        mercRecruitCountEntries.Add(new StringIntEntry { id = hireId, value = 1 });
    }

    /// <summary>该佣兵是否已在酒馆解锁（进战斗三选一池的必要条件）。</summary>
    public bool IsMercUnlocked(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return false;
        if (unlockedMercIds == null) unlockedMercIds = new HashSet<string>();
        return unlockedMercIds.Contains(hireId);
    }

    /// <summary>解锁佣兵；返回是否本次新解锁。</summary>
    public bool UnlockMerc(string hireId)    {
        if (string.IsNullOrEmpty(hireId)) return false;
        if (unlockedMercIds == null) unlockedMercIds = new HashSet<string>();
        if (!unlockedMercIds.Add(hireId)) return false;
        unlockedMercEntries = FromIdSet(unlockedMercIds);
        // 【2027-01-01】招募即得基础好感 10%（6 分）：只在「新解锁」这一处给，不覆盖已有记录
        MercFavorSystem.EnsureRecruitBaseFavor(this, hireId);
        // 【2026-10-20 主人拍板】记获得顺序（只追加不删，下标即获得先后），供队列/列表双重排序
        RecordMercUnlockOrder(hireId);
        // 【2026-10-29】每日任务「招贤纳士」计数：任何来源的新解锁都算（酒馆/抽卡/登录/邮件）
        CountRecruit();
        // 【2026-12-11】执照考核进度条件统计：全项目唯一获得口，新解锁即累计（获得佣兵条件读它）。
        licenceMercsOwned++;
        return true;
    }

    /// <summary>获得顺序追加一条（幂等：同一佣兵只记首次；旧档/默认名单兜底播种共用）。</summary>
    void RecordMercUnlockOrder(string hireId)
    {
        mercUnlockOrder ??= new List<StringIdEntry>();
        for (int i = 0; i < mercUnlockOrder.Count; i++)
            if (mercUnlockOrder[i] != null && mercUnlockOrder[i].id == hireId) return;
        mercUnlockOrder.Add(new StringIdEntry { id = hireId });
    }

    // === 佣兵信任（2026-10-26 主人拍板「信任交流」）===

    /// <summary>酒馆闲话图标每日点击上限（「对话」按钮，见 TavernUI.OnGossipClicked）。</summary>
    public const int TavernGossipDailyLimit = 3;

    /// <summary>该佣兵当前信任值（无记录 = 0）。</summary>
    public int GetMercTrust(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return 0;
        mercTrust ??= new Dictionary<string, int>();
        return mercTrust.TryGetValue(hireId, out int v) ? v : 0;
    }

    /// <summary>该佣兵是否已有好感记录（无记录 = 从未参与好感系统，GetMercTrust 读 0）。</summary>
    public bool HasMercTrustRecord(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return false;
        mercTrust ??= new Dictionary<string, int>();
        return mercTrust.ContainsKey(hireId);
    }

    /// <summary>直接写入好感（仅补基础好感时用；日常加减一律走 AddMercTrust）。</summary>
    public int SetMercTrust(string hireId, int value)
    {
        if (string.IsNullOrEmpty(hireId)) return 0;
        mercTrust ??= new Dictionary<string, int>();
        int next = Math.Max(0, value);
        mercTrust[hireId] = next;
        SyncMercTrustEntries();
        return next;
    }

    /// <summary>加信任并同步 entries；返回加完后的值（delta 可为负，但不会低于 0）。</summary>
    public int AddMercTrust(string hireId, int delta)
    {
        if (string.IsNullOrEmpty(hireId)) return 0;
        mercTrust ??= new Dictionary<string, int>();
        mercTrust.TryGetValue(hireId, out int cur);
        int next = Math.Max(0, cur + delta);
        mercTrust[hireId] = next;
        SyncMercTrustEntries();
        return next;
    }

    void SyncMercTrustEntries()
    {
        mercTrustEntries = new List<StringIntEntry>(mercTrust.Count);
        foreach (var kv in mercTrust)
            mercTrustEntries.Add(new StringIntEntry { id = kv.Key, value = kv.Value });
    }

    /// <summary>闲话图标：今日剩余次数（跨天自动重置为满额）。</summary>
    public int TavernGossipLeft()
    {
        if (tavernGossipDay != TrustTodayKey()) return TavernGossipDailyLimit;
        return Math.Max(0, TavernGossipDailyLimit - tavernGossipUsed);
    }

    /// <summary>闲话图标：消耗一次；false = 今日已用完。</summary>
    public bool ConsumeTavernGossip()
    {
        int today = TrustTodayKey();
        if (tavernGossipDay != today)
        {
            tavernGossipDay = today;
            tavernGossipUsed = 0;
        }
        if (tavernGossipUsed >= TavernGossipDailyLimit) return false;
        tavernGossipUsed++;
        tavernGossipCount++;   // 【2026-10-31】累计回数（跨天不清零），老板娘文案轮换的驱动源；落盘由调用方 Save 负责
        return true;
    }

    static int TrustTodayKey() => int.Parse(DateTime.Now.ToString("yyyyMMdd"));

    // === 佣兵好感：礼物仓 / 羁绊通关名单（2026-10-26 佣兵好感界面；对话槽判定在 MercFavorSystem）===

    /// <summary>礼物持有数（无记录 = 0）。</summary>
    public int GetFavorGiftCount(string giftId)
    {
        if (string.IsNullOrEmpty(giftId)) return 0;
        favorGifts ??= new Dictionary<string, int>();
        return favorGifts.TryGetValue(giftId, out int n) ? n : 0;
    }

    /// <summary>加礼物（发放口唯一出口；不存档不弹提示，由调用方决定）。n ≤ 0 忽略。</summary>
    public void AddFavorGift(string giftId, int n)
    {
        if (string.IsNullOrEmpty(giftId) || n <= 0) return;
        favorGifts ??= new Dictionary<string, int>();
        favorGifts.TryGetValue(giftId, out int cur);
        favorGifts[giftId] = cur + n;
    }

    /// <summary>扣 1 个礼物（送礼用）；没有或不足返回 false 且不动数据。</summary>
    public bool ConsumeFavorGift(string giftId)
    {
        if (string.IsNullOrEmpty(giftId)) return false;
        favorGifts ??= new Dictionary<string, int>();
        if (!favorGifts.TryGetValue(giftId, out int cur) || cur <= 0) return false;
        favorGifts[giftId] = cur - 1;
        return true;
    }

    /// <summary>该佣兵的羁绊地图是否已通关（一次性）。</summary>
    public bool IsMercBondCleared(string hireId)
        => !string.IsNullOrEmpty(hireId) && favorBondClearedIds != null && favorBondClearedIds.Contains(hireId);

    /// <summary>标记羁绊地图通关（幂等双写）。返回 false = 之前已通。</summary>
    public bool MarkMercBondCleared(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return false;
        favorBondClearedIds ??= new HashSet<string>();
        if (!favorBondClearedIds.Add(hireId)) return false;
        favorBondClearedEntries = FromIdSet(favorBondClearedIds);
        return true;
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】该佣兵是否在抽奖池里。池子是**格子制**（酒馆 6 格、初期开放 4 格）：
    /// 格子里有谁才抽谁；**空池 = 本局抽不到新佣兵**（升级 / 升星卡照常出，不会弹「没能出结果」）。
    /// </summary>
    public bool IsMercInDrawPool(string hireId)
    {
        if (string.IsNullOrEmpty(hireId)) return false;
        if (mercDrawPool == null) mercDrawPool = new List<string>();
        return mercDrawPool.Contains(hireId);
    }

    /// <summary>
    /// 【2026-10-13 主人拍板】整池替换抽奖池（酒馆「佣兵抽奖池」弹窗确定时调用）。
    /// 只保留已解锁的 hireId（下架的不该变成暗池）；超出开放格数按花名册表序截断（UI 层已拦，这里防御）；
    /// 返回是否真的变了（没变就不重写 entries）。
    /// </summary>
    public bool SetMercDrawPool(HashSet<string> ids)
    {
        var next = ids != null ? new HashSet<string>(ids) : new HashSet<string>();
        if (unlockedMercIds != null)
            next.RemoveWhere(id => !unlockedMercIds.Contains(id));
        int slots = DrawPoolSlots;
        if (next.Count > slots)
        {
            // HashSet 无序，截断必须走花名册表序，否则随机砍配置
            var keep = new HashSet<string>();
            IReadOnlyList<MercRosterDefs.Def> all = MercRosterDefs.All;
            for (int i = 0; i < all.Count && keep.Count < slots; i++)
                if (next.Contains(all[i].HireId)) keep.Add(all[i].HireId);
            next = keep;
        }
        if (mercDrawPool == null) mercDrawPool = new List<string>();
        bool same = mercDrawPool.Count == next.Count;
        if (same)
        {
            foreach (string id in next)
            {
                if (!mercDrawPool.Contains(id)) { same = false; break; }
            }
        }
        if (same) return false;
        mercDrawPool = new List<string>(next);
        mercDrawPoolEntries = FromIdList(mercDrawPool);
        return true;
    }

    /// <summary>
    /// 抽奖池当前开放格数。【2026-12-12 主人拍板「砍到 3 固定」】容量恒 3 格——
    /// 第 4 格（通关第 16 关）与第 5 格（100 钻）解锁口径作废，抽奖也不再产出佣兵（只手动换人）。
    /// </summary>
    public int DrawPoolSlots
    {
        get { return DrawPoolMaxSlots; }
    }
}
