using UnityEngine;

/// <summary>
/// 冒险执照状态（2026-12-11 主人拍板：执照 = **考出来的**，不是等级给的）。
/// <para>单一职责：只回答「我现在是第几档、下一档能不能考、通过了怎么记」。
/// 不碰战斗、不碰 UI、不碰奖励发放（奖励由调用方在通过时发）。</para>
/// <para>【与等级的关系】彻底解耦。等级仍是属性成长的来源（每级 +1 倾向属性），
/// 但等级变化<b>不会</b>再触发任何执照变化 —— 上一版「升到 11 级自动变铁级」已作废。</para>
/// </summary>
public static class LicenceSystem
{
    /// <summary>
    /// 考核通过事件（2026-12-11 主人接「执照提升」特效）：Pass 落盘后触发 (旧档下标, 新档下标)。
    /// 系统不引用 UI：LicencePromotionUI 自行订阅，播一次 icon1(旧)→icon2(新) 升级特效。
    /// </summary>
    public static event System.Action<int, int> Passed;

    /// <summary>
    /// 【2026-12-20 主人拍板「先把执照功能隐藏，等能看了再开放」】
    /// 执照功能总门：微信激励视频广告位 ID 配置好（流量主开通后填 WeChatMiniGameConfig.RewardedAdUnitId）才开放。
    /// 原因：B 档 / S 档考核报名条件要求「累计观看广告 ≥3 / ≥8 条」，广告位未配置时正式包广告通道恒断，
    /// 玩家战力/章节再够也会被 Toast 拦死且无替代通道 —— 入口先隐藏，避免「看得见却报不了名」。
    /// 填上真实 adUnitId 后本属性自动翻 true，两端入口（主界面左列 / 角色页右列）自动恢复，无需再改代码。
    /// </summary>
    public static bool FeatureOpen
    {
        get { return !string.IsNullOrEmpty(WeChatMiniGameConfig.RewardedAdUnitId); }
    }

    /// <summary>当前执照下标（0=F … 6=S）。读存档，无存档回落 0。</summary>
    public static int Current
    {
        get
        {
            var data = SaveSystem.Instance?.Data;
            if (data == null) return 0;
            return Mathf.Clamp(data.playerLicence, 0, LicenceDefs.Count - 1);
        }
    }

    /// <summary>当前执照短名（名牌两处用），如「F级」。</summary>
    public static string Name => LicenceDefs.NameOf(Current);

    /// <summary>当前执照全称（角色页用），如「F 级冒险者」。</summary>
    public static string FullName => LicenceDefs.FullOf(Current);

    /// <summary>是否还有下一档可考（满 S 后为 false）。</summary>
    public static bool HasNext => Current < LicenceDefs.Count - 1;

    /// <summary>下一档下标（满档时返回当前档，配合 HasNext 判）。</summary>
    public static int NextIndex => Mathf.Min(Current + 1, LicenceDefs.Count - 1);

    /// <summary>下一档考核的标题，如「E级考核 · 老兵 · 格罗姆」；已满档返回空串。</summary>
    public static string NextExamTitle => HasNext ? LicenceDefs.ExamTitleOf(NextIndex) : "";

    /// <summary>
    /// 考核战是否已可打（2026-12-11 批 2 已接：BattleModeId.LicenceExam 全链路落地 ——
    /// 入口 LicenceUI.OnExam 立 PendingLicenceExam → ResolveMode → StartLicenceExam 建关 →
    /// 考官生成（LicenceExamSpawner / 波表模板）→ 通关 SettleLicenceExam 升档发奖）。
    /// </summary>
    public static bool ExamReady => true;

    /// <summary>
    /// 下一档考核的报名条件文案（弹窗展示用；全部读 LicenceDefs 表，无硬编码）。
    /// </summary>
    public static string NextExamConditions
    {
        get
        {
            if (!HasNext) return "";
            var e = LicenceDefs.Of(NextIndex);
            return $"战力 ≥ {e.PowerRequired} · 通关第 {e.ChapterRequired} 章" + CostText(e);
        }
    }

    /// <summary>进度消耗条件文案（累计钻石 / 累计广告 / 累计佣兵）；无条件返回空串。</summary>
    static string CostText(LicenceDefs.Exam e)
    {
        switch (e.CostKind)
        {
            case LicenceDefs.CostDiamondSpent: return $" · 累计消耗钻石 ≥ {e.CostAmount}";
            case LicenceDefs.CostAdsWatched: return $" · 累计观看广告 ≥ {e.CostAmount} 条";
            case LicenceDefs.CostMercOwned: return $" · 累计获得佣兵 ≥ {e.CostAmount} 名";
            default: return "";
        }
    }

    /// <summary>进度消耗条件当前累计值（CostKind=0 返回 0）；数据全在存档统计真源。</summary>
    static long CostProgress(SaveData data, LicenceDefs.Exam e)
    {
        switch (e.CostKind)
        {
            case LicenceDefs.CostDiamondSpent: return data.licenceDiamondSpent;
            case LicenceDefs.CostAdsWatched: return data.licenceAdsWatched;
            case LicenceDefs.CostMercOwned: return data.licenceMercsOwned;
            default: return 0;
        }
    }

    /// <summary>进度消耗条件中文名（拦截文案用）。</summary>
    static string CostName(int kind)
    {
        switch (kind)
        {
            case LicenceDefs.CostDiamondSpent: return "累计消耗钻石";
            case LicenceDefs.CostAdsWatched: return "累计观看广告";
            case LicenceDefs.CostMercOwned: return "累计获得佣兵";
            default: return "进度条件";
        }
    }

    /// <summary>
    /// 下一档考核是否可报名（2026-12-11 主人「战力达到多少 / 通关了哪关 / 进度消耗条件」）：
    /// ① 只准考下一档（顺序锁）② 战力门槛（城镇出战总战力 <see cref="PowerCalc.TownTeamPower"/>：
    /// 主角含装备 + 上阵技能 + 队伍佣兵，与冒险页「战力 N」/「推荐战力」对比同一口径 —— 2026-12-27 自检从
    /// 主角单人 TownPlayerPower 统一过来，避免同屏两个「战力」数字互相打架；考核战本身也带技能与佣兵入场）
    /// ③ 真通关章节（SaveData.HasTrulyClearedChapter）④ 进度消耗条件（累计钻石 / 累计广告 / 累计获得佣兵，读存档统计）。
    /// 数据全在 LicenceDefs 表，改表即改门槛，逻辑零改动。
    /// </summary>
    public static bool IsExamAvailable()
    {
        if (!HasNext) return false;
        var e = LicenceDefs.Of(NextIndex);
        if (e.PowerRequired > 0 && PowerCalc.TownTeamPower() < e.PowerRequired) return false;
        var data = SaveSystem.Instance?.Data;
        if (data != null && e.ChapterRequired > 0 && !data.HasTrulyClearedChapter(e.ChapterRequired)) return false;
        if (data != null && e.CostKind != LicenceDefs.CostNone && CostProgress(data, e) < e.CostAmount) return false;
        return true;
    }

    /// <summary>不可报名时第一条未满足的原因（给玩家看的文案）；可报名返回 null。</summary>
    public static string ExamBlockReason()
    {
        if (!HasNext) return "已是最高级执照";
        var e = LicenceDefs.Of(NextIndex);
        if (e.PowerRequired > 0 && PowerCalc.TownTeamPower() < e.PowerRequired)
            return $"战力不足：当前 {PowerCalc.TownTeamPower()} / 需要 {e.PowerRequired}";
        var data = SaveSystem.Instance?.Data;
        if (data != null && e.ChapterRequired > 0 && !data.HasTrulyClearedChapter(e.ChapterRequired))
            return $"需通关第 {e.ChapterRequired} 章才能报考";
        if (data != null && e.CostKind != LicenceDefs.CostNone)
        {
            string what = CostName(e.CostKind);
            return $"{what}不足：当前 {CostProgress(data, e)} / 需要 {e.CostAmount}";
        }
        return null;
    }

    /// <summary>
    /// 考核通过：把执照记到 idx（只升不降，防御性 Mathf.Max）。
    /// 由考核战结算调用，调用前先确认 idx == Current + 1（只准考下一档）。
    /// </summary>
    public static bool Pass(int idx)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null)
        {
            Debug.LogError("[Licence] 存档未就绪，考核结果无法落盘（不兜底）");
            return false;
        }
        int target = Mathf.Clamp(idx, 0, LicenceDefs.Count - 1);
        int before = data.playerLicence;
        if (target <= before) return false;   // 不重复升级、不许跳档
        data.playerLicence = target;
        SaveSystem.Instance?.Save();

        var e = LicenceDefs.Of(target);
        Debug.Log($"[Licence] 考核通过：{e.Name}（考官 {e.Examiner}，难度锚第 {e.Chapter} 章）");
        Passed?.Invoke(before, target);       // UI 的升级特效挂这里；系统不引用 UI
        return true;
    }

    /// <summary>【清档硬规则】进程级 static 无状态可清，保留接口与 NewGameReset 对齐（执照读存档，清档即回落 F）。</summary>
    public static void ResetForNewGame()
    {
        // 执照状态全在存档里（playerLicence），清档后自然回落 0；此处无需动作，仅保留调用点。
    }

    /// <summary>【测试/调试入口】直接记一次通过并触发升级特效（不走考核战）。仅考核战未接期间用。</summary>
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
