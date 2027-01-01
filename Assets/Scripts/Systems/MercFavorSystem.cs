using System;
using System.Collections.Generic;

/// <summary>
/// 佣兵好感系统层（2026-10-26 主人拍板「佣兵好感界面」，预制体 Resources/Prefabs/Town/佣兵好感.prefab）。
///
/// 单一出口原则：
/// - 好感值本体 = SaveData.mercTrust（与酒馆闲话 +1 共用一套成长，加值只走 SaveData.AddMercTrust）。
/// - 每日对话（2026-11-09 口径）：一天一轮、一轮一问、一次只选一个答案；三个答案分别对应
///   +10 / +5 / +0 三档回报（<see cref="MercFavorDefs.TalkTierAt"/>），按 天+佣兵 轮换挂槽、分值不展示、
///   选完才揭晓；+10 档额外回 1 个普通品质礼物。跨天按本地日历日 0 点清零
///   （日键 <c>SaveData.favorTalkDayKey</c>，已聊记录 = "hireId:序号"，一次一条）。
/// - 送礼：扣 <c>SaveData.favorGifts</c> 加好感（礼物表 <see cref="MercFavorDefs.Gifts"/>）。
/// - 羁绊地图：好感满 <see cref="MercFavorDefs.FavorMax"/> 解锁；通关标记 <c>SaveData.favorBondClearedIds</c>
///   （二期专属双人关结算时写，属性乘区 ×1.5 也随二期挂）。
/// </summary>
public static class MercFavorSystem
{
    /// <summary>该佣兵当前好感值（唯一读口）。</summary>
    public static int GetFavor(SaveData d, string hireId)
        => d != null ? d.GetMercTrust(hireId) : 0;

    /// <summary>好感是否已满（羁绊地图解锁线）。</summary>
    public static bool IsBondOpen(SaveData d, string hireId) => GetFavor(d, hireId) >= MercFavorDefs.FavorMax;

    /// <summary>羁绊地图是否已通关（一次性）。</summary>
    public static bool IsBondCleared(SaveData d, string hireId) => d != null && d.IsMercBondCleared(hireId);

    // —— 招募基础好感（2027-01-01）——

    /// <summary>
    /// 招募即得基础好感（10% = 6 分，数值见 MercFavorDefs.RecruitBaseFavor）：只在该佣兵还没有好感记录时写入一次。
    /// 新解锁走 SaveData.UnlockMerc，老档已拥有的在 SaveSystem.Load 补发（幂等）。
    /// </summary>
    public static bool EnsureRecruitBaseFavor(SaveData d, string hireId)
    {
        if (d == null || string.IsNullOrEmpty(hireId)) return false;
        if (d.HasMercTrustRecord(hireId)) return false;
        d.SetMercTrust(hireId, MercFavorDefs.RecruitBaseFavor);
        return true;
    }

    /// <summary>老档补发：已拥有但没有好感记录的佣兵逐个补基础好感。返回补发个数（幂等，第二次 = 0）。</summary>
    public static int EnsureRecruitBaseFavor(SaveData d)
    {
        if (d == null || d.unlockedMercIds == null || d.unlockedMercIds.Count == 0) return 0;
        int n = 0;
        foreach (var hid in d.unlockedMercIds)
            if (EnsureRecruitBaseFavor(d, hid)) n++;
        return n;
    }

    // —— 战场阵亡扣好感 / 低好感逃跑（2027-01-01）——

    /// <summary>
    /// 战场阵亡扣好感（唯一出口）：死亡一次 -MercFavorDefs.DeathFavorLoss，最低 0。
    /// 返回本次实际扣掉的分数（0 = 没扣：无 hireId / 好感已是 0）。
    /// 调用方负责存档 + 头像栏飘「桃心 -X」。
    /// </summary>
    public static int OnMercFallenInBattle(SaveData d, string hireId)
    {
        if (d == null || string.IsNullOrEmpty(hireId)) return 0;
        int before = d.GetMercTrust(hireId);
        if (before <= 0) return 0;
        int after = d.AddMercTrust(hireId, -MercFavorDefs.DeathFavorLoss);
        return before - after;
    }

    /// <summary>低好感逃跑掷骰（唯一出口）：概率由 MercFavorDefs.FleeChance 算，好感 ≥ 阈值恒不跑。
    /// 触发时机（战斗中受伤过半 / 进 Boss 关前）由 BattleManager.Favor.cs 决定，本方法只管概率。</summary>
    public static bool RollFlee(SaveData d, string hireId)
    {
        if (d == null || string.IsNullOrEmpty(hireId)) return false;
        float chance = MercFavorDefs.FleeChance(d.GetMercTrust(hireId));
        if (chance <= 0f) return false;
        return UnityEngine.Random.value < chance;
    }

    // —— 每日对话 ——

    /// <summary>跨天清零已聊记录（UI 打开/刷新前调用一次；照 TavernGossipLeft 的懒检查口径）。</summary>
    public static void EnsureTalkDay(SaveData d)
    {
        if (d == null) return;
        string today = TodayKey().ToString();   // 日键 = yyyyMMdd 字符串（存档字段同格式）
        if (d.favorTalkDayKey != today)
        {
            d.favorTalkDayKey = today;
            d.favorTalkedToday = new HashSet<string>();
        }
    }

    /// <summary>该佣兵今天已聊次数（0..TalksPerDay）。</summary>
    public static int TalkedCount(SaveData d, string hireId)
    {
        if (d == null || string.IsNullOrEmpty(hireId)) return 0;
        EnsureTalkDay(d);
        string prefix = hireId + ":";
        int n = 0;
        foreach (var id in d.favorTalkedToday)
        {
            if (id != null && id.StartsWith(prefix)) n++;
        }
        return n;
    }

    /// <summary>今天还能不能聊（每佣兵每天 TalksPerDay 次）。</summary>
    public static bool CanTalk(SaveData d, string hireId)
        => TalkedCount(d, hireId) < MercFavorDefs.TalksPerDay;

    /// <summary>
    /// 今天三档回报分别落在哪个答案槽：按 天+佣兵 确定性轮换（循环移位，保证 +10/+5/+0 各占一槽），
    /// 同一天内不变、跨天换位；界面不展示分值，选中后才揭晓。
    /// </summary>
    public static int TalkTierOfSlot(SaveData d, string hireId, int slot)
    {
        long h = 0;
        if (!string.IsNullOrEmpty(hireId))
            for (int i = 0; i < hireId.Length; i++) h = h * 31 + hireId[i];
        long seed = (long)TodayKey() * 31 + h;
        if (seed < 0) seed = -seed;
        return (int)((slot + seed) % MercFavorDefs.DialogueOptionCount);
    }

    /// <summary>指定答案槽本次加多少好感（三档每天轮换，唯一出口）。</summary>
    public static int FavorOfSlot(SaveData d, string hireId, int slot)
        => MercFavorDefs.TalkTierAt(TalkTierOfSlot(d, hireId, slot));

    /// <summary>
    /// 执行一次对话：加好感 + 记一次（一天一轮、一次选一个答案）。
    /// 返回本次实际增量（加完后的总好感 - 加之前的总好感）；-1 = 今天已聊 / 好感已满（不可执行）。
    /// +10 档额外回 1 个普通品质礼物（grantedGiftId 带出，Toast 由 GrantRandomGift 自己弹）。
    /// 调用方负责存档（SaveSystem.Instance.Save()）与刷新 UI。
    /// </summary>
    public static int Talk(SaveData d, string hireId, int slot, out string grantedGiftId)
    {
        grantedGiftId = null;
        if (d == null || string.IsNullOrEmpty(hireId)) return -1;
        // 好感已满：对话不再吃次数、不加好感（返回 -1，调用方提示「好感已满」）
        if (IsBondOpen(d, hireId)) return -1;
        if (!CanTalk(d, hireId)) return -1;
        if (slot < 0 || slot >= MercFavorDefs.DialogueOptionCount) return -1;

        int before = d.GetMercTrust(hireId);

        d.favorTalkedToday.Add(TalkKey(hireId, TalkedCount(d, hireId)));
        // 对话加值同样封顶 60（差 1 点选 +10 档只加 1）
        int tierFavor = FavorOfSlot(d, hireId, slot);
        int room = MercFavorDefs.FavorMax - before;
        int after = d.AddMercTrust(hireId, Math.Min(tierFavor, room));

        // 最高档额外回 1 个普通品质礼物（发放口 = GrantRandomGift 唯一出口，不多开第二条发放链）
        if (tierFavor == MercFavorDefs.BestTalkFavor) grantedGiftId = GrantRandomGift(commonOnly: true);
        d.CountMercTalk();   // 【2026-11-25】日常「佣兵闲话」计数：聊天真正生效（过完所有拦截）后 +1
        return after - before;
    }

    static string TalkKey(string hireId, int ordinal) => hireId + ":" + ordinal;

    // —— 礼物 ——

    /// <summary>
    /// 随机发 1 个礼物（唯一发放口；来源 = 对话 +10 档回礼 + 礼物副本掉落）。
    /// 每日回礼默认 <c>includeLegendary=false</c>：传奇礼物只在副本 / 里程商店获得，不走对话回礼。
    /// <paramref name="commonOnly"/> = true 时只从普通品质池抽（对话最高档回礼用）。
    /// 发放 + 落盘 + force Toast。返回礼物 id；null = 存档未就绪（不发不吞，照副本掉落口径）。
    /// </summary>
    public static string GrantRandomGift(bool commonOnly = false)
    {
        var granted = GrantRandomGifts(1, false, commonOnly);
        if (granted == null || granted.Count == 0) return null;
        foreach (var kv in granted) return kv.Key;   // count=1 只有一个
        return null;
    }

    /// <summary>
    /// 随机发 n 个礼物（批量发放唯一出口；礼物副本结算用，一次结算只弹一条 Toast）。
    /// <paramref name="includeLegendary"/> = false 时跳过传奇礼物（每日对话回礼用）；
    /// = true 时全品质都可掉（礼物副本 / 羁绊副本等「副本」来源用，传奇只在副本获得）。
    /// <paramref name="commonOnly"/> = true 时只发普通品质（对话 +10 档回礼用）。
    /// 发放 + 落盘 + force Toast「获得礼物 面包×2、苹果×1」。返回 各礼物发放数（id→数量）；null = 存档未就绪。
    /// </summary>
    public static Dictionary<string, int> GrantRandomGifts(int count, bool includeLegendary, bool commonOnly = false)
    {
        if (count <= 0) return null;
        var d = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (d == null) return null;
        var gifts = MercFavorDefs.Gifts;
        // 【2026-10-27 主人拍板】传奇礼物只在副本获得：回礼时只从非传奇池抽
        int[] pool = null;
        if (!includeLegendary || commonOnly)
        {
            var tmp = new System.Collections.Generic.List<int>();
            for (int i = 0; i < gifts.Length; i++)
            {
                if (commonOnly)
                {
                    if (gifts[i].Quality == MercFavorDefs.GiftQuality.Common) tmp.Add(i);
                }
                else if (!MercFavorDefs.IsLegendary(gifts[i])) tmp.Add(i);
            }
            pool = tmp.Count > 0 ? tmp.ToArray() : null;   // 极端情况（表里全传奇）兜底退全池
        }
        var granted = new Dictionary<string, int>();
        for (int i = 0; i < count; i++)
        {
            int idx = pool != null
                ? pool[UnityEngine.Random.Range(0, pool.Length)]
                : UnityEngine.Random.Range(0, gifts.Length);
            var def = gifts[idx];
            d.AddFavorGift(def.Id, 1);
            granted.TryGetValue(def.Id, out int cur);
            granted[def.Id] = cur + 1;
        }
        SaveSystem.Instance?.Save();
        var sb = new System.Text.StringBuilder("获得礼物 ");
        bool first = true;
        foreach (var kv in granted)
        {
            MercFavorDefs.TryGetGift(kv.Key, out var def);
            if (!first) sb.Append("、");
            sb.Append(def.Name).Append("×").Append(kv.Value);
            first = false;
        }
        GlobalToastUI.Show(sb.ToString(), true);
        return granted;
    }

    /// <summary>
    /// 送礼给指定佣兵：扣 1 个礼物加对应好感（礼物表查不到 id = false，fail closed）。
    /// 返回本次实际增量（加完后的总好感 - 加之前的总好感）；-1 = 没有礼物 / 非法 id / 好感已满。
    /// 调用方负责存档与刷新 UI。
    /// </summary>
    public static int GiveGift(SaveData d, string hireId, string giftId)
    {
        if (d == null || string.IsNullOrEmpty(hireId)) return -1;
        // 【2026-11-04 主人拍板】好感到顶后不再收礼：先判满再扣礼物，避免「礼物被扣、好感不涨」
        if (IsBondOpen(d, hireId)) return -1;
        if (!MercFavorDefs.TryGetGift(giftId, out var def)) return -1;
        if (!d.ConsumeFavorGift(giftId)) return -1;
        int before = d.GetMercTrust(hireId);
        // 【2026-11-04 主人拍板】加到顶就停：差 1 点时送 +2 礼物只加 1（不越 60，不写 61/60）
        int room = MercFavorDefs.FavorMax - before;
        int after = d.AddMercTrust(hireId, Math.Min(def.Favor, room));
        return after - before;
    }

    /// <summary>按本地日历日算日键（唯一出口；题库按日轮换与跨天清零共用）。</summary>
    public static int DayKey(DateTime day) => int.Parse(day.ToString("yyyyMMdd"));
    public static int TodayKey() => DayKey(DateTime.Now);
    public static int TomorrowKey() => DayKey(DateTime.Now.AddDays(1));
}
