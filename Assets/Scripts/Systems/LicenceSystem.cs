using UnityEngine;

/// <summary>
/// 冒险执照状态（2026-12-11 主人拍板：执照 = **考出来的**）。
/// <para>单一职责：只回答「我现在是第几档、下一档能不能考、通过了怎么记、奖励领没领」。
/// 不碰战斗、不碰 UI（奖励发放明细在 <see cref="LicenceRewards"/>）。</para>
/// <para>【2027-01-01 主人「考执照改成按等级解锁」】报名只看玩家等级 ≥ LicenceDefs.UnlockLevel
/// （2027-01-02 五档定稿 D15/C35/B60/A85/S110）；原战力 / 通关章节 / 进度消耗条件全部停用。
/// 通过不再当场发奖：通过后记「待领取」，回执照界面点「领取奖励」才发（主人「领取执照奖励一定要在考执照的界面领取」）。</para>
/// </summary>
public static class LicenceSystem
{
    /// <summary>
    /// 考核通过事件（2026-12-11 主人接「执照提升」特效）：Pass 落盘后触发 (旧档下标, 新档下标)。
    /// 系统不引用 UI：LicencePromotionUI 自行订阅，播一次 icon1(旧)→icon2(新) 升级特效。
    /// </summary>
    public static event System.Action<int, int> Passed;

    /// <summary>
    /// 执照功能总门。【2027-01-01 主人「其他的都修改了」】原门 = 广告位 ID 配好才开放（2026-12-20，因 B/S 档报名要
    /// 「累计看广告」）；执照已改**只按等级解锁**（2027-01-02 五档 D15/C35/B60/A85/S110，广告条件撤除），旧前提消失，
    /// 门恒开——否则 adUnitId 为空时执照入口整块隐藏，D2 到 15 级解锁 D 档这条钩子在正式包里根本看不见。
    /// 属性保留（两端入口仍读它），将来要再关只改这一处。
    /// </summary>
    public static bool FeatureOpen => true;

    /// <summary>哨兵值：老档没有 licenceRewardClaimed 字段（旧流程通过即发奖）。</summary>
    const int ClaimUninitialized = -2;

    /// <summary>
    /// 【2027-01-01 23:45 七档→五档；2027-01-02 最优口径】老档下标换算（只跑一次，标记 licenceTier5Migrated，由存档加载调）：
    /// 旧表 F0/E1/D2/C3/B4/A5/S6 → 新表 D0/C1/B2/A3/S4。
    /// 旧 F/E/D（下标 0/1/2）一律折算为 0（已过新 D）—— 旧 F 考官就是马库斯（新 D 考官同为马库斯），
    /// 已通过的人不必重考、不掉档；旧 C/B/A/S（3~6）→ 1~4。旧档 F/E 已领过奖的人 claimed 同步映射到 0，不重复发 D 奖。
    /// 未初始化哨兵 -2 / 无执照 -1 原样保留。幂等：第二次进来标记为 true 直接返回。
    /// </summary>
    public static void MigrateTierLadder(SaveData data)
    {
        if (data == null || data.licenceTier5Migrated) return;
        data.playerLicence = MapOldTier(data.playerLicence);
        if (data.licenceRewardClaimed != ClaimUninitialized)
            data.licenceRewardClaimed = MapOldTier(data.licenceRewardClaimed);
        data.licenceTier5Migrated = true;
    }

    static int MapOldTier(int old) => old < 0 ? old : (old <= 2 ? 0 : old - 2);

    /// <summary>老档归一：未初始化的已领档位按「已通过的档」补齐（旧档不补领）。</summary>
    static void EnsureClaimState(SaveData data)
    {
        if (data == null) return;
        if (data.licenceRewardClaimed == ClaimUninitialized)
            data.licenceRewardClaimed = data.playerLicence;
    }

    /// <summary>当前已通过的最高档下标（0=D … 4=S）；-1 = 一档都没过（新档默认）。</summary>
    public static int Current
    {
        get
        {
            var data = SaveSystem.Instance?.Data;
            if (data == null) return -1;
            return Mathf.Clamp(data.playerLicence, -1, LicenceDefs.Count - 1);
        }
    }

    /// <summary>是否已取得任意一档（无执照时主界面徽章隐藏、卡片显示「尚未取得」）。</summary>
    public static bool HasAny => Current >= 0;

    /// <summary>当前执照短名（名牌用），如「D级」；无执照返回「无执照」。</summary>
    public static string Name => HasAny ? LicenceDefs.NameOf(Current) : "无执照";

    /// <summary>当前执照全称（角色页用），如「D 级冒险者」；无执照返回「尚未取得执照」。</summary>
    public static string FullName => HasAny ? LicenceDefs.FullOf(Current) : "尚未取得执照";

    /// <summary>是否还有下一档可考（满 S 后为 false）。</summary>
    public static bool HasNext => Current < LicenceDefs.Count - 1;

    /// <summary>下一档下标（满档时返回当前档，配合 HasNext 判）；无执照时 = 0（D 档）。</summary>
    public static int NextIndex => Mathf.Min(Current + 1, LicenceDefs.Count - 1);

    /// <summary>下一档考核的标题，如「C级考核 · 快弓 · 艾拉」；已满档返回空串。</summary>
    public static string NextExamTitle => HasNext ? LicenceDefs.ExamTitleOf(NextIndex) : "";

    /// <summary>
    /// 考核战是否已可打（2026-12-11 批 2 已接：BattleModeId.LicenceExam 全链路落地 ——
    /// 入口 LicenceUI.OnExam 立 PendingLicenceExam → ResolveMode → StartLicenceExam 建关 →
    /// 考官生成（LicenceExamSpawner / 波表模板）→ 通关 SettleLicenceExam 升档记奖励待领）。
    /// </summary>
    public static bool ExamReady => true;

    /// <summary>
    /// 下一档考核的报名条件文案（弹窗展示用）。2027-01-01 起唯一条件 = 玩家等级 ≥ UnlockLevel。
    /// </summary>
    public static string NextExamConditions
    {
        get
        {
            if (!HasNext) return "";
            var e = LicenceDefs.Of(NextIndex);
            return $"等级 ≥ {e.UnlockLevel}";
        }
    }

    /// <summary>
    /// 下一档考核是否可报名：**只看玩家等级**（2027-01-01 主人「考执照改成按等级解锁」）。
    /// 原有战力 / 章节 / 进度消耗门槛已停用（en 字段留档不读）。
    /// </summary>
    public static bool IsExamAvailable()
    {
        if (!HasNext) return false;
        var e = LicenceDefs.Of(NextIndex);
        return LevelSystem.CurrentLevel >= e.UnlockLevel;
    }

    /// <summary>不可报名时第一条未满足的原因（给玩家看的文案）；可报名返回 null。</summary>
    public static string ExamBlockReason()
    {
        if (!HasNext) return "已是最高级执照";
        var e = LicenceDefs.Of(NextIndex);
        int lv = LevelSystem.CurrentLevel;
        if (lv < e.UnlockLevel)
            return $"需达到 {e.UnlockLevel} 级才能报考（当前 {lv} 级）";
        return null;
    }

    /// <summary>
    /// 【2027-01-01 主人「到考执照的界面点领取奖励才发」】是否有已通过但没点的奖励。
    /// 判定 = 已通过的档位 &gt; 已领的档位。
    /// </summary>
    public static bool HasPendingReward
    {
        get
        {
            var data = SaveSystem.Instance?.Data;
            if (data == null) return false;
            EnsureClaimState(data);
            return data.playerLicence > data.licenceRewardClaimed;
        }
    }

    /// <summary>
    /// 领取全部待领奖励（一次把所有已通过未领的档一起发，逐档走 LicenceRewards 定稿表），
    /// 发完落盘并记已领档位。没有可领的返回 null；成功返回发放汇总文案（给 toast 用）。
    /// </summary>
    public static string ClaimPendingRewards()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Debug.LogError("[Licence] 存档未就绪，奖励无法领取（不兜底）");
            return null;
        }
        EnsureClaimState(data);
        int from = data.licenceRewardClaimed + 1;
        int to = Mathf.Min(data.playerLicence, LicenceDefs.Count - 1);
        if (to < from) return null;

        string summary = LicenceRewards.ClaimRange(data, from, to);
        data.licenceRewardClaimed = to;
        SaveSystem.Instance?.Save();
        RedDot.Set(RedDot.Licence, HasPendingReward);   // 领完灭红点
        Analytics.LicenceRewardClaim(from, to);
        return summary;
    }

    /// <summary>
    /// 考核通过：把执照记到 idx（只升不降，防御性 Mathf.Max）。
    /// 由考核战结算调用，调用前先确认 idx == Current + 1（只准考下一档）。
    /// 【2027-01-01】通过只记档位，不再当场发奖：奖励走 HasPendingReward / ClaimPendingRewards。
    /// </summary>
    public static bool Pass(int idx)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Debug.LogError("[Licence] 存档未就绪，考核结果无法落盘（不兜底）");
            return false;
        }
        EnsureClaimState(data);   // 先归一老档，避免通过后把老档已领的档也当成待领
        int target = Mathf.Clamp(idx, 0, LicenceDefs.Count - 1);
        int before = data.playerLicence;
        if (target <= before) return false;   // 不重复升级、不许跳档
        data.playerLicence = target;
        SaveSystem.Instance?.Save();

        var e = LicenceDefs.Of(target);
        Debug.Log($"[Licence] 考核通过：{e.Name}（考官 {e.Examiner}，难度锚第 {e.Chapter} 章）—— 奖励待领取");
        RedDot.Set(RedDot.Licence, true);   // 通过未领 → 主界面/角色页执照入口亮红点，叫玩家回来点「领取奖励」
        Analytics.LicencePass(target, LevelSystem.CurrentLevel);
        Passed?.Invoke(before, target);       // UI 的升级特效挂这里；系统不引用 UI
        return true;
    }

    /// <summary>【清档硬规则】进程级 static 无状态可清，保留接口与 NewGameReset 对齐（执照读存档，清档即回落无执照）。</summary>
    public static void ResetForNewGame()
    {
        // 执照状态全在存档里（playerLicence / licenceRewardClaimed），清档后自然回落；此处无需动作，仅保留调用点。
    }

    /// <summary>【测试/调试入口】直接记一次通过并触发升级特效（不走考核战）。</summary>
    public static bool DebugPassNext()
    {
        if (!HasNext)
        {
            Debug.LogError("[Licence] 已是最高级执照，无法再考（调试入口）");
            return false;
        }
        return Pass(NextIndex);
    }
}
