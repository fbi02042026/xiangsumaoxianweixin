using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 本局雇佣的佣兵（下本结束离队）。图鉴见 AdventureCodex / seenMerc。
///
/// 图标口径提醒：职业相关的图有三套，各走各的入口，取图前先看清
/// <see cref="LoadMercJobBadge"/> 上方那段说明，别再拿玩家职业 icon 画佣兵。
/// </summary>
public static class MercHireSession
{
    public const int RefreshCooldownSeconds = 3 * 60 * 60;   // 2026-10-17 主人拍板：手动刷新冷却 30 分钟 → 3 小时

    public static List<MercenaryData> GetHired()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return new List<MercenaryData>();
        data.hiredMercs ??= new List<MercenaryData>();
        return data.hiredMercs;
    }

    /// <summary>
    /// 【2026-12-27 战力口径统一】出战佣兵名单唯一出口（真源 = 酒馆编队队列 <c>SaveData.mercDrawPool</c>）：
    /// 战斗开局播种（RunDraftDirector.SeedDefaultRunMercs）、城镇出战总战力（PowerCalc.TownTeamPower）、
    /// 冒险页「玩家信息」队伍头像（AdventureUI.RefreshTeamIcons）三处必须共用本方法，
    /// 否则「冒险页战力」与「进战斗后的战力 HUD」佣兵段必然对不上。
    /// 规则：未解锁跳过、去重、最多 <see cref="RunLoadout.MaxRunMercs"/> 人（与局内佣兵上限一致）。
    /// </summary>
    public static List<string> GetDeployedMercHireIds(SaveData data = null)
    {
        data ??= SaveSystem.Instance?.Data;
        var result = new List<string>();
        if (data?.mercDrawPool == null) return result;
        for (int i = 0; i < data.mercDrawPool.Count; i++)
        {
            string hid = data.mercDrawPool[i];
            if (string.IsNullOrEmpty(hid)) continue;
            if (!data.IsMercUnlocked(hid)) continue;
            if (result.Contains(hid)) continue;
            result.Add(hid);
            if (result.Count >= RunLoadout.MaxRunMercs) break;
        }
        return result;
    }

    public static int HiredCount()
    {
        var list = GetHired();
        int n = 0;
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null && !string.IsNullOrEmpty(list[i].mercId)) n++;
        return n;
    }

    public static bool CanHireMore()
    {
        int max = MercenaryManager.Instance != null
            ? MercenaryManager.Instance.GetMaxMercSlots()
            : Mathf.Clamp(SaveSystem.Instance?.Data?.townLevel?.tavern ?? 0, 0, 2);
        if (max < 1) max = 1; // 酒馆至少允许招 1 人进临时队
        return HiredCount() < max;
    }

    public static void AddHired(MercenaryData m)
    {
        if (m == null) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.hiredMercs ??= new List<MercenaryData>();
        data.hiredMercs.Add(m);
        if (data.townLevel == null) data.townLevel = new TownLevel();
        if (data.townLevel.tavern < 1) data.townLevel.tavern = 1;
        AdventureCodex.MarkMercSeen(m.mercId);
        AdventureLogAchievements.OnMercRecruited();
        SaveSystem.Instance.Save();
    }

    /// <summary>下本结束回城：记下上局出战 hireId 后清空临时雇佣。</summary>
    public static void ClearHired(bool save = true)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.lastRunMercHireIds ??= new List<string>();
        data.lastRunMercHireIds.Clear();
        if (data.hiredMercs != null)
        {
            for (int i = 0; i < data.hiredMercs.Count; i++)
            {
                var m = data.hiredMercs[i];
                if (m == null) continue;
                string id = !string.IsNullOrEmpty(m.hireId) ? m.hireId : m.mercId;
                if (string.IsNullOrEmpty(id)) continue;
                if (!data.lastRunMercHireIds.Contains(id))
                    data.lastRunMercHireIds.Add(id);
            }
            data.hiredMercs.Clear();
        }
        if (save) SaveSystem.Instance.Save();
    }

    public static bool WasInLastRun(string hireIdOrMercId)
    {
        if (string.IsNullOrEmpty(hireIdOrMercId)) return false;
        var data = SaveSystem.Instance?.Data;
        var list = data?.lastRunMercHireIds;
        if (list == null) return false;
        return list.Contains(hireIdOrMercId);
    }

    public static bool IsAlreadyHired(MercenaryData offer)
    {
        if (offer == null) return false;
        var list = GetHired();
        for (int i = 0; i < list.Count; i++)
        {
            var m = list[i];
            if (m == null) continue;
            if (!string.IsNullOrEmpty(offer.hireId) && m.hireId == offer.hireId)
                return true;
            if (!string.IsNullOrEmpty(offer.mercId) && m.mercId == offer.mercId
                && (string.IsNullOrEmpty(offer.hireId) || string.IsNullOrEmpty(m.hireId)))
                return true;
        }
        return false;
    }

    /// <summary>
    /// 该招募候选对应的佣兵是否已永久解锁（进「已拥有」）。
    /// 【2026-10-19 主人拍板】酒馆招募购买口径 = 首次购买永久解锁进已拥有，与雇佣队列 / 临时出战名单无关；
    /// 【2026-10-25 主人拍板】已拥有的候选也可购买 = 重复获得转本命碎片（不再拦截）。
    /// </summary>
    public static bool IsMercOwned(MercenaryData offer)
    {
        if (offer == null) return false;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        string hid = offer.hireId;
        if (string.IsNullOrEmpty(hid) && MercRosterDefs.TryGetByAssetId(offer.mercId, out var def))
            hid = def.HireId;
        return !string.IsNullOrEmpty(hid) && data.IsMercUnlocked(hid);
    }

    // ==========================================================================
    // 【2026-10-31 主人拍板】普通佣兵招募价 = 1000 金币，同一个佣兵每招募一次 +500
    //   主人原话：「把三选一普通佣兵金币抽奖改成1000 同样的佣兵每次抽加500」。
    //   · 「三选一」= 酒馆招募的三张候选卡（不是战斗里的抽奖面板）；
    //   · 计数 = 该 hireId 累计被招募次数（SaveData.mercRecruitCountEntries），
    //     首次购买与「重复购买转本命碎片」都算一次 → 1000 / 1500 / 2000 …；
    //   · 稀有 / 传奇仍走卷轴（价格不参与扣费），GoldCost 保留原口径给卡面文案用。
    //   想调价只改这两个常量。
    // ==========================================================================

    /// <summary>普通佣兵招募基础价（金币）。</summary>
    public const int CommonRecruitBaseGold = 1000;

    /// <summary>同一个佣兵每被招募一次，下次贵多少（金币）。</summary>
    public const int CommonRecruitRepeatStep = 500;

    /// <summary>候选/名册条目对应的 hireId（offer.hireId 优先，缺了用 mercId 反查花名册）。</summary>
    public static string HireIdOf(MercenaryData offer)
    {
        if (offer == null) return null;
        if (!string.IsNullOrEmpty(offer.hireId)) return offer.hireId;
        return MercRosterDefs.TryGetByAssetId(offer.mercId, out var def) ? def.HireId : null;
    }

    /// <summary>该候选佣兵已累计被招募几次（价格公式的唯一计数源）。</summary>
    public static int RecruitTimesOf(MercenaryData offer)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return 0;
        return data.GetMercRecruitCount(HireIdOf(offer));
    }

    /// <summary>记一次招募成功（首次购买 / 重复购买转碎片都算）→ 该佣兵下次价格 +500。
    /// 调用点只有两个：<c>MercenaryRecruitPopupUI.TryHireOffer</c> 与 <c>TryBuyDuplicateOffer</c>。</summary>
    public static void NoteRecruit(MercenaryData offer)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.NoteMercRecruit(HireIdOf(offer));
    }

    public static int GoldCost(MercenaryData offer)
    {
        if (offer == null) return CommonRecruitBaseGold;
        // 【2026-10-31 主人拍板】普通档（金币招募那一档）改独立定价：1000 起，同一佣兵每招一次 +500。
        // 这一档不再读花名册 RecruitGold（主人明确「改成 1000」）。
        var rarity = OfferRarity(offer);
        if (rarity == MercRosterDefs.MercRarity.Common)
            return CommonRecruitBaseGold + CommonRecruitRepeatStep * RecruitTimesOf(offer);
        if (MercRosterDefs.TryGetByAssetId(offer.mercId, out var def) && def.RecruitGold > 0)
            return def.RecruitGold;
        if (rarity == MercRosterDefs.MercRarity.Legendary) return 5000;
        if (rarity == MercRosterDefs.MercRarity.Rare) return 1500;
        return 500;
    }

    public static MercRosterDefs.MercRarity OfferRarity(MercenaryData offer)
    {
        if (offer == null) return MercRosterDefs.MercRarity.Common;
        // 【2026-10-22 主人拍板 T13】招募零星：offer.star 恒 0，StarToRarity(star) 会把稀有/传奇全判成普通
        //（卡面稀有度与卷轴/金币支付口径全错）—— 改从花名册解析（ hireId → AssetId），StarToRarity 只作兜底。
        if (!string.IsNullOrEmpty(offer.hireId) && MercRosterDefs.TryGetByHireId(offer.hireId, out var byHire))
            return byHire.Rarity;
        if (!string.IsNullOrEmpty(offer.mercId) && MercRosterDefs.TryGetByAssetId(offer.mercId, out var byAsset))
            return byAsset.Rarity;
        return MercSkillMapping.StarToRarity(offer.star);
    }

    /// <summary>
    /// 卷轴口径（2026-10-19 主人拍板）：普通佣兵=金币雇佣（不走卷）；
    /// 稀有佣兵用【普通卷轴】（mercScrollCommon）；传奇佣兵用【稀有卷轴】（存档字段 mercScrollLegendary）。
    /// </summary>
    public static bool HasScrollFor(MercRosterDefs.MercRarity rarity)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        if (rarity == MercRosterDefs.MercRarity.Legendary) return data.mercScrollLegendary > 0;
        if (rarity == MercRosterDefs.MercRarity.Rare) return data.mercScrollCommon > 0;
        return false;
    }

    // 【2026-10-31 主人需求「招募界面不足时按钮字变红，统一其他界面」】
    /// <summary>余额不足时价格文字统一红色（与 MercObtainPopupUI.ApplyFallenCharm「没护符字变红」先例同值）。</summary>
    public static readonly Color InsufficientPriceColor = new Color(1f, 0.4f, 0.4f);

    /// <summary>
    /// 招募购买力统一判定（单一出口）：普通=金币够不够；稀有/传奇=对应卷轴有没有。
    /// 招募三选一卡钮（MercenaryRecruitPopupUI）、佣兵信息弹窗购买钮（MercObtainPopupUI）
    /// 与点击拦截口（OnBuyButtonClicked / TryHireOffer）同用这一套口径，不许各写各的。
    /// </summary>
    public static bool CanAffordOffer(MercenaryData offer)
    {
        if (offer == null) return false;
        var rarity = OfferRarity(offer);
        if (rarity == MercRosterDefs.MercRarity.Common)
            return ResourceWallet.Get(SaveSystem.Instance?.Data, ResourceWallet.ResourceType.Gold)
                >= GoldCost(offer);
        return HasScrollFor(rarity);
    }

    /// <summary>
    /// 【2026-11-04 主人拍板】卷轴退款唯一出口（招募扣费后到账失败时回补）：
    /// 稀有=普通卷（mercScrollCommon）、传奇=稀有卷（mercScrollLegendary），与 TrySpendScroll 镜像。
    /// </summary>
    public static void RefundScroll(MercRosterDefs.MercRarity rarity)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        if (rarity == MercRosterDefs.MercRarity.Legendary) data.mercScrollLegendary++;
        else if (rarity == MercRosterDefs.MercRarity.Rare) data.mercScrollCommon++;
    }

    public static bool TrySpendScroll(MercRosterDefs.MercRarity rarity)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        if (rarity == MercRosterDefs.MercRarity.Legendary)
        {
            if (data.mercScrollLegendary <= 0) return false;
            data.mercScrollLegendary--;
            return true;
        }
        if (rarity == MercRosterDefs.MercRarity.Rare)
        {
            if (data.mercScrollCommon <= 0) return false;
            data.mercScrollCommon--;
            return true;
        }
        return false;
    }

    public static void EnsureDailyOfferRefresh()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        // 本地日历日 0 点
        string today = DateTime.Now.ToString("yyyyMMdd");
        if (data.mercOfferDayKey == today) return;
        data.mercOfferDayKey = today;
        // 【2026-11-03 修复玩家反馈「3 小时自动刷新没刷，只能钻石刷」】
        // 日切不再重置 mercOfferRefreshUtc：该字段只记「真实刷新」（手动免费 / 钻石），
        // 0 点自动重掷不算刷新。旧行为 = 每天首开酒馆必锁 3 小时免费冷却，
        // 每日只开一次酒馆且会话短于 3 小时的玩家永远见不到免费刷新。
        data.mercOfferDirty = true;
    }

    /// <summary>
    /// 0 点自动重掷后的落账（2026-11-03）：只清 dirty 并落盘，【不动】手动刷新冷却
    /// （mercOfferRefreshUtc 保持上次真实刷新时刻，到点免费刷新照常出现）。
    /// 手动免费刷新 / 钻石刷新仍走 <see cref="MarkRefreshed"/>（那才要重置 3 小时冷却）。
    /// </summary>
    public static void MarkDayRerolled()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.mercOfferDirty = false;
        SaveSystem.Instance.Save();
    }

    /// <summary>
    /// 3 小时自动刷新是否到期（remainSec = 距下次自动刷新的剩余秒）。
    /// 【2026-11-08 改口径】不再是「玩家可手动免费刷新」的判定：免费手动刷新已取消，
    /// 到点由 UI 自动重掷候选；手动点刷新一律走钻石刷新（含二次确认弹窗）。
    /// 计时仍由 MarkRefreshed / TryDiamondRefresh 重置。
    /// </summary>
    public static bool CanManualRefresh(out int remainSec)
    {
        remainSec = 0;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return true;
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        long last = data.mercOfferRefreshUtc;
        long elapsed = now - last;
        if (last <= 0 || elapsed >= RefreshCooldownSeconds) return true;
        remainSec = (int)(RefreshCooldownSeconds - elapsed);
        return false;
    }

    public static void MarkRefreshed()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.mercOfferRefreshUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        data.mercOfferDayKey = DateTime.Now.ToString("yyyyMMdd");
        data.mercOfferDirty = false;
        SaveSystem.Instance.Save();
    }

    // ==========================================================================
    // 酒馆三选一「钻石刷新」（2026-10-23 主人拍板）
    // 冷却中也能刷：每天限 2 次，第 1 次 50 钻、第 2 次 100 钻；用完当天只能等免费冷却。
    // ==========================================================================

    /// <summary>每天钻石刷新次数上限。</summary>
    public const int DiamondRefreshPerDay = 2;
    /// <summary>第 1 次钻石刷新价格。</summary>
    public const int DiamondRefreshCost1 = 50;
    /// <summary>第 2 次钻石刷新价格。</summary>
    public const int DiamondRefreshCost2 = 100;

    /// <summary>第 N 次（0 起）钻石刷新的价格：第 1 次 50、第 2 次 100。</summary>
    public static int DiamondRefreshCost(int usedToday)
        => usedToday <= 0 ? DiamondRefreshCost1 : DiamondRefreshCost2;

    /// <summary>
    /// 跨天清零并返回今天是否还能钻石刷新。<paramref name="usedToday"/> = 已用次数，
    /// <paramref name="cost"/> = 下一次的价格。
    /// </summary>
    public static bool CanDiamondRefresh(out int usedToday, out int cost)
    {
        usedToday = 0;
        cost = 0;
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        string today = DateTime.Now.ToString("yyyyMMdd");
        if (data.mercDiamondRefreshDayKey != today)
        {
            data.mercDiamondRefreshDayKey = today;
            data.mercDiamondRefreshUsed = 0;
        }
        usedToday = Mathf.Clamp(data.mercDiamondRefreshUsed, 0, DiamondRefreshPerDay);
        cost = DiamondRefreshCost(usedToday);
        return usedToday < DiamondRefreshPerDay;
    }

    /// <summary>
    /// 花钻石立即刷新酒馆三选一（冷却中可用）。成功 = 已扣钻 + 已重置冷却（内部落盘），返回 true；
    /// 次数用完或钻石不足返回 false（不足时 TrySpend 已弹「钻石不足」提示，调用方不必重复弹）。
    /// </summary>
    public static bool TryDiamondRefresh()
    {
        if (!CanDiamondRefresh(out int usedToday, out int cost)) return false;
        if (!ResourceWallet.TrySpendDiamond(cost, "佣兵招募刷新", save: false, notify: true))
            return false;
        MarkRefreshed();   // 内部 Save，扣钻一并落盘
        return true;
    }

    /// <summary>
    /// 【2026-11-25 主人拍板「双通道 · 先广告后钻石」】广告刷新成功后的入账：**不扣钻石，
    /// 但照占同一个日计数** <c>mercDiamondRefreshUsed</c>。
    /// 为什么必须占次数：不占就能无限看广告刷新，招募经济直接崩；共用计数还意味着
    /// 「广告看不了 → 花钻」和「看广告」共享同一份每日 2 次，不会因为两条通道而白送额度。
    /// 返回 false = 窗口期跨天后又用完 / 存档没了，本次不发（广告已经看完，但没有可发的额度）。
    /// </summary>
    public static bool CommitAdRefresh()
    {
        if (!CanDiamondRefresh(out _, out _)) return false;   // 内部已重对跨天，别跳
        var data = SaveSystem.Instance?.Data;
        if (data == null) return false;
        data.mercDiamondRefreshUsed++;   // CanDiamondRefresh 刚确认 < DiamondRefreshPerDay，不会溢出
        MarkRefreshed();                 // 内部 Save：计数 + 刷新时间戳一笔落盘
        return true;
    }

    // ==========================================================================
    // ★★★ 三套「职业图标」的口径，别再互相搞混（2026-09-26 主人反馈「总和玩家职业icon搞混」）★★★
    //
    // 1) 佣兵职业分类徽标（四分类）—— Assets/Art/UI/Icons/职业icon/{物攻,法术,防御,恢复}.png
    //    用途：战斗左下角角色栏的「职业 icon」（玩家槽和佣兵槽都要这一套）、招募三选一卡的 Role 角标。
    //    取图唯一入口：JobIconResolver.CombatBadge（2026-09-26 收口，本类只保留转调）。
    //    注意：Resources 副本目前放在 Icons/Job（与 Art 源同名同图），所以两个路径都试。
    //
    // 2) 玩家职业立绘头像 —— Assets/Art/UI/Icons/职业头像icon/（PlayerJobDefs.IconArtFolder）
    //    用途：职业选择 / 三选一卡面那种「人像」。入口：PlayerJobDefs.TryLoadJobIcon。
    //    ⚠ 不要拿它当左下角的职业分类 icon。
    //
    // 3) 玩家职业 icon（6 张）—— Assets/Art/UI/Icons/玩家职业icon/{剑盾,法师,游侠,牧师,狂战,重武}.png
    //    ⚠ 这是玩家职业的，不要拿它画佣兵，也不要拿它当左下角分类 icon。
    //
    // 另有一套「佣兵养成·职业徽记」（6 职业 × 普通/稀有/传奇，见 MercGrowSprites.LoadJobBadge），
    // 那是徽章不是分类图，同样别混进来。
    // ==========================================================================

    /// <summary>佣兵职业分类徽标（四分类）Resources 主目录：主人指定的美术源是 Icons/职业icon。</summary>
    public const string MercJobBadgeRes = JobIconResolver.BadgeRes;

    /// <summary>
    /// 佣兵职业分类徽标（四分类：物攻 / 法术 / 防御 / 恢复）。
    /// 2026-09-26：取图实现已收口到唯一入口 <see cref="JobIconResolver.CombatBadge"/>，这里只做转调，
    /// 旧调用点不用改也不会断；换图 / 改路径一律改 JobIconResolver 那一处。逻辑与收口前完全一致。
    /// </summary>
    public static Sprite LoadMercJobBadge(string jobName) => JobIconResolver.CombatBadge(jobName);

    // 【2026-10-23 主人拍板】[Obsolete] LoadJobIcon / JobIconFile 已删除，职业图标唯一入口 = JobIconResolver。
    /// <summary>佣兵职业名 → 四分类文件名。实现在 <see cref="JobIconResolver.BadgeFile"/>（唯一入口）。</summary>
    public static string MercJobBadgeFile(string jobName) => JobIconResolver.BadgeFile(jobName);

    public static Material LoadScrollButtonMaterial(MercRosterDefs.MercRarity rarity)
    {
        // 【2026-10-23 主人拍板】与边框图同款：按路径缓存（材质只读，各卡共用同一份即可）。
        string path = rarity == MercRosterDefs.MercRarity.Legendary ? "Materials/btn10_chuanqi"
            : rarity == MercRosterDefs.MercRarity.Rare ? "Materials/btn09_xiyou" : null;
        if (string.IsNullOrEmpty(path)) return null;
        if (_materialCache.TryGetValue(path, out var hit)) return hit;
        var mat = Resources.Load<Material>(path);
        if (mat != null) _materialCache[path] = mat;
        return mat;
    }

    // 【2026-10-23 主人拍板】Resources 加载结果缓存：招募/抽奖界面每次刷新都重建几十张卡，
    // 每张卡重复 Load 同一批边框图 + LoadAll（后者最贵）。图是只读资源，按路径缓存一次即可。
    // ⚠️ 只缓存「加载成功」的结果：缺图不写进缓存，补上图之后下次刷新就能生效（不掩盖问题）。
    static readonly Dictionary<string, Sprite> _spriteCache = new Dictionary<string, Sprite>();
    static readonly Dictionary<string, Material> _materialCache = new Dictionary<string, Material>();

    static Sprite CachedSprite(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_spriteCache.TryGetValue(path, out var hit)) return hit;
        var sp = Resources.Load<Sprite>(path);
        if (sp == null)
        {
            var all = Resources.LoadAll<Sprite>(path);
            sp = all != null && all.Length > 0 ? all[0] : null;
        }
        if (sp != null) _spriteCache[path] = sp;
        return sp;
    }

    // ⚠️ 这是「三选一招募卡」自己的边框，不要再改成头像框那套。
    // 【2026-11-11 主人拍板】真源 = Resources/UI/Art/招募/ 的三张酒馆卡面（传奇金框/稀有蓝框/普通银框）。
    // 旧 UI/Recruit/frame_* 是另一版旧图（主人报「看的效果不对」「总是不按我的来」）—— 三张酒馆图
    // 的 meta guid 是团结 56 字符长串拖预制体必断链，按 AGENTS.md §2.3 一律路径加载、不修 guid。
    public static Sprite LoadRarityFrame(MercRosterDefs.MercRarity rarity)
    {
        string name = rarity == MercRosterDefs.MercRarity.Legendary ? "酒馆_0000s_0006_传奇"
            : rarity == MercRosterDefs.MercRarity.Rare ? "酒馆_0000s_0010_稀有" : "酒馆_0000s_0009_普通";
        return CachedSprite("UI/Art/招募/" + name);
    }

    /// <summary>
    /// 酒馆卡组「卡框」三档（2026-10-16 主人拍板：抽奖池列表卡与池格同框）：传奇金 / 稀有蓝 / 普通银。
    /// 真源 Resources/Art/UI/Tavern/酒馆头像/（204×248，池格预制体序列化的就是这套，走路径加载）。
    /// ⚠️ 别混用 <see cref="LoadRarityFrame"/>——那是三选一高卡（219×789 插画卡底），压到 200×300 卡上会变形。
    /// </summary>
    public const string TavernCardFrameDir = "UI/Art/Tavern/酒馆头像";

    public static Sprite LoadTavernCardFrame(MercRosterDefs.MercRarity rarity)
    {
        string name = rarity == MercRosterDefs.MercRarity.Legendary ? "传奇头像框"
            : rarity == MercRosterDefs.MercRarity.Rare ? "稀有头像框" : "普通头像框";
        return CachedSprite(TavernCardFrameDir + "/" + name);
    }

    /// <summary>
    /// 酒馆卡组「名字底牌」三档（2026-10-16 主人拍板：名字跟稀有度走，换图不代码改色）：
    /// 传奇名字框 / 稀有名字框 / 普通名字框，同目录 <see cref="TavernCardFrameDir"/>。
    /// </summary>
    public static Sprite LoadTavernNamePlate(MercRosterDefs.MercRarity rarity)
    {
        string name = rarity == MercRosterDefs.MercRarity.Legendary ? "传奇名字框"
            : rarity == MercRosterDefs.MercRarity.Rare ? "稀有名字框" : "普通名字框";
        return CachedSprite(TavernCardFrameDir + "/" + name);
    }

    /// <summary>
    /// 战斗 HUD 的**头像框**（三档）：普通灰白 / 稀有蓝 / 传奇（史诗）橙金。
    /// 与三选一招募卡的边框是两套东西，别混用。
    /// 美术原图在 Assets/Art/UI/Common/头像框，运行时副本在 Resources/UI/Common/头像框
    /// （两处都要放，Resources 那份才是 Resources.Load 能拿到的）。
    /// </summary>
    public const string PortraitFrameDir = "UI/Common/头像框";

    public static Sprite LoadPortraitFrame(MercRosterDefs.MercRarity rarity)
    {
        // 史诗头像框 = 最高档，对应枚举 Legendary
        string name = rarity == MercRosterDefs.MercRarity.Legendary ? "史诗头像框"
            : rarity == MercRosterDefs.MercRarity.Rare ? "稀有头像框" : "普通头像框";
        var sp = CachedSprite(PortraitFrameDir + "/" + name);
        if (sp != null) return sp;
        // 副本缺失时退回三选一那套，避免开天窗
        return LoadRarityFrame(rarity);
    }

    /// <summary>玩家头像框稀有度。默认普通，日后「大厅考证」提档只需改这里。</summary>
    public static MercRosterDefs.MercRarity PlayerFrameRarity = MercRosterDefs.MercRarity.Common;

    /// <summary>玩家头像框（当前一律普通，等大厅考证系统接入后按存档取值）。</summary>
    public static Sprite LoadPlayerPortraitFrame() => LoadPortraitFrame(PlayerFrameRarity);

    // 【2026-10-23 主人拍板】本体改走 CachedSprite（带缓存），旧名保留为转调，调用点不用改。
    static Sprite LoadFrameSprite(string path) => CachedSprite(path);
}
