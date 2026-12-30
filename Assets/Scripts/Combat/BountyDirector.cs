using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 悬赏 HUD 快照（由 <see cref="BountyDirector"/> 每帧产出，<c>BattleBountyHud.Push</c> 只读渲染）。
/// 纯数据，不含 Unity 对象，方便状态机与 UI 解耦。
/// </summary>
public struct BountyHudSnapshot
{
    public bool Visible;
    public BountyPhase Phase;
    public string Title;
    public int Killed;
    public int Total;
    public int RemainingSeconds;
    public int GoldEach;
    public int GoldEarned;
    public int ConfiguredTimeLimitSec;   // 弹窗展示用配置值（秒）
    public int ConfiguredCount;         // 弹窗展示用目标只数
    public int ConfiguredGoldEach;      // 弹窗展示用每只赏金
    public bool Fast;
    public float LastPulseSeconds;
}

/// <summary>悬赏状态机阶段。Off=非悬赏关/关闭；Armed=坑关已定，等入场延迟；Active=客串怪在场、钟在走；Completed/Expired=终态。</summary>
public enum BountyPhase
{
    Off = 0,
    Armed = 1,
    Active = 2,
    Completed = 3,
    Expired = 4,
}

/// <summary>
/// 主线「悬赏狂潮」导演（2026-12-18，v3）。
/// 一件事：在每章固定的两个坑关（默认第 4、9 关 sub0=3/8）额外刷出限时客串金币怪，
/// 管理「入场延迟 → 计时 → 按只发钱 → 全灭神速 / 超时逃走回收」的完整状态机与文案快照。
///
/// 边界（见 .trae/documents/主线悬赏狂潮_plan.md）：
/// · 纯奖励钟：到点只让剩余客串怪「逃走」，绝不判负、不阻断通关；
/// · 客串怪的 Unity 操作（spawn/回收/发钱入口）全部走 <see cref="BattleManager"/> 的 Bounty partial，
///   本类只做规则、计时、计数与幂等；
/// · 不写存档、不存绝对时间戳；钟只吃战斗门控喂入的缩放 dt，暂停/剧情/切后台天然不走。
/// M1 只开放 SWARM 金币鼠群；ELITE/COLOSSUS 与权重随机在 M2 接入（表 key 已预留）。
/// </summary>
public class BountyDirector
{
    readonly BattleManager _bm;

    BountyPhase _phase = BountyPhase.Off;
    int _stageSub0 = -1;   // 传给 Monster.Init 的 waveNum（=章内 sub0）

    // 入场延迟（Armed）
    float _entryTimer;
    float _entryDelay;

    // 悬赏钟（Active）
    float _elapsed;
    float _timeLimit;
    float _lastPulseSec = 10f;

    // 目标 / 赏金
    int _totalTargets;
    int _killed;
    int _goldEach;
    int _goldBase;       // 每只基础赏金累计（神速 bonus 的计算基数）
    int _goldGranted;    // 实际经 GrantRunGold 发放的总额（基础 + 神速）
    int _fastBonus;
    bool _fast;

    bool _rewardCellAdded;
    bool _briefingConfirmed;    // 入场弹窗点「确定」前：入场延迟与钟都不走
    string _summary;

    MonsterConfig _template;
    readonly List<Monster> _extras = new List<Monster>(4);

    public BountyDirector(BattleManager bm)
    {
        _bm = bm;
    }

    public BountyPhase Phase => _phase;
    public bool IsActive => _phase == BountyPhase.Active;
    public string Summary => _summary;

    /// <summary>入场弹窗点「确定」：Armed 阶段解锁入场延迟与钟（active 侧重开弹窗不需要此调用）。</summary>
    public void ConfirmBriefing()
    {
        _briefingConfirmed = true;
    }

    // ---------------------------------------------------------------- 关卡生命周期

    /// <summary>
    /// 每关 setup 完成后调用（首次进关与原地换关共用同一 setup 出口）。
    /// 只判定坑位+门控并缓存模板/数值，状态进 Armed；<b>不立即刷怪</b>（开场演出/UnitsCanAct=false 期间不刷）。
    /// </summary>
    public void OnStageStarted(int chapter, int sub0)
    {
        // 换关/重入先收敛上一关可能残留的客串怪与状态（幂等）
        ResetToOff();

        _stageSub0 = sub0;

        if (!IsBountyAllowedByMode())
            return;

        if (!IsBountySlot(sub0))
            return;

        // 模板提前解析：取不到本关普通怪池就不开悬赏（打 Error，不静默、不造新 config 资产）
        _template = ResolveTemplate(chapter, sub0);
        if (_template == null)
        {
            Debug.LogError($"[BountyDirector] 第{chapter}章 sub0={sub0} 命中悬赏坑，但 GetWaveMonsterPool 无可用 MonsterConfig，本关悬赏取消。");
            return;
        }

        _entryDelay = Mathf.Max(0f, CombatTuningTable.Get("BOUNTY_ENTRY_DELAY_SEC", 1.5f));
        _lastPulseSec = Mathf.Max(0f, CombatTuningTable.Get("BOUNTY_HUD_LAST_PULSE_SEC", 10f));

        // M1：只实现 SWARM。M2 在此按 BOUNTY_WEIGHT_* 抽 ELITE/COLOSSUS。
        _timeLimit = Mathf.Max(1f, CombatTuningTable.Get("BOUNTY_TIME_SWARM", 75f));
        _totalTargets = Mathf.Max(1, CombatTuningTable.GetInt("BOUNTY_SWARM_COUNT", 3));
        _goldEach = Mathf.Max(0, CombatTuningTable.GetInt("BOUNTY_SWARM_GOLD_EACH", 15));

        _phase = BountyPhase.Armed;
        _briefingConfirmed = false;
        Debug.Log($"[BountyDirector] 悬赏关就位：第{chapter}章 sub0={sub0}，模板={_template.id}，鼠群×{_totalTargets}，时限{_timeLimit:0}s，每只{_goldEach}金，{_entryDelay:0.##}s 后闯入。");
    }

    /// <summary>战斗门控内每帧调用（缩放 dt）。负责入场延迟、刷怪与倒计时超时。</summary>
    public void Tick(float dt)
    {
        if (dt <= 0f) return;

        // 入场弹窗未点「确定」前：入场延迟与钟都不走（弹窗期间不刷怪、不计时）
        if (_phase == BountyPhase.Armed && !_briefingConfirmed) return;

        if (_phase == BountyPhase.Armed)
        {
            _entryTimer += dt;
            if (_entryTimer < _entryDelay) return;

            if (!TrySpawnSwarm())
            {
                // spawn 彻底失败：不开悬赏，回到 Off（错误已在 spawn 侧 LogError）
                ResetToOff();
                return;
            }
            _phase = BountyPhase.Active;
            _elapsed = 0f;
            return;
        }

        if (_phase == BountyPhase.Active)
        {
            _elapsed += dt;
            if (_elapsed >= _timeLimit)
                Expire("timeout");
        }
    }

    /// <summary>
    /// 普通怪死亡分流（BattleManager.OnMonsterDead 在所有普通奖励链之前调用）。
    /// 只认 Active 且确实是本导演登记的客串怪；超时/已结算后到达的死亡一律不计。
    /// </summary>
    public void NotifyExtraKilled(Monster m)
    {
        if (_phase != BountyPhase.Active || m == null) return;
        if (!m.IsBountyExtra) return;

        _extras.Remove(m);

        _killed = Mathf.Min(_totalTargets, _killed + 1);

        int gold = m.BountyGold > 0 ? m.BountyGold : _goldEach;
        _goldBase += gold;
        _goldGranted += gold;

        // 经济唯一链：即时入账 + 飘金（奖励格只在终结时加一次，不重复发钱）
        if (_bm != null)
        {
            _bm.GrantRunGold(gold);
            DamageTextSystem.Instance?.SpawnGoldText(m.transform.position, gold);
        }

        if (_killed >= _totalTargets)
            CompleteBounty();
    }

    /// <summary>
    /// 通关落盘前 / 换关收敛时调用：Active 则把剩余存活客串怪按「逃走」回收；
    /// 幂等保证结算格与 summary 只处理一次。返回给结算屏/日志用的一句话（M3 接 BattleResultScreen）。
    /// </summary>
    public string NotifyStageFinishing()
    {
        if (_phase == BountyPhase.Active)
        {
            // 玩家提前进门：不弹「超时」噪音，静默回收并按已击杀数结算
            Expire("stage-finish", silentToast: true);
        }
        else if (_phase == BountyPhase.Armed)
        {
            // 入场延迟都还没走完就离开本关（理论罕见）：干净复位，无奖励
            ResetToOff();
        }
        // Completed / Expired：summary 已在终结时生成，直接返回
        return _summary;
    }

    /// <summary>新 run / 失败回城 / 撤离时强制清理：回收客串怪、隐藏 HUD 由 partial 负责、全部状态复位。</summary>
    public void ClearOnRunEnd()
    {
        DespawnAllTrackedExtras();
        ResetToOff();
    }

    // ---------------------------------------------------------------- 快照

    public BountyHudSnapshot BuildSnapshot()
    {
        var snap = new BountyHudSnapshot
        {
            Phase = _phase,
            LastPulseSeconds = _lastPulseSec,
        };

        switch (_phase)
        {
            case BountyPhase.Armed:
                // 弹窗「确定」后进入 Active 才刷怪；Armed 期间可见，供弹窗重开读数
                snap.Visible = true;
                snap.ConfiguredTimeLimitSec = Mathf.CeilToInt(_timeLimit);
                snap.ConfiguredCount = _totalTargets;
                snap.ConfiguredGoldEach = _goldEach;
                break;

            case BountyPhase.Active:
                snap.Visible = true;
                snap.Title = "悬赏 · 金币鼠群";
                snap.Killed = _killed;
                snap.Total = _totalTargets;
                snap.RemainingSeconds = Mathf.CeilToInt(Mathf.Max(0f, _timeLimit - _elapsed));
                snap.GoldEach = _goldEach;
                snap.GoldEarned = _goldGranted;
                snap.ConfiguredTimeLimitSec = Mathf.CeilToInt(_timeLimit);
                snap.ConfiguredCount = _totalTargets;
                snap.ConfiguredGoldEach = _goldEach;
                break;

            case BountyPhase.Completed:
                snap.Visible = true;
                snap.Title = _fast ? "神速悬赏完成！" : "悬赏完成！";
                snap.Killed = _totalTargets;
                snap.Total = _totalTargets;
                snap.RemainingSeconds = Mathf.CeilToInt(Mathf.Max(0f, _timeLimit - _elapsed));
                snap.GoldEach = _goldEach;
                snap.GoldEarned = _goldGranted;
                snap.Fast = _fast;
                snap.ConfiguredTimeLimitSec = Mathf.CeilToInt(_timeLimit);
                snap.ConfiguredCount = _totalTargets;
                snap.ConfiguredGoldEach = _goldEach;
                break;

            case BountyPhase.Expired:
                snap.Visible = true;
                snap.Title = "悬赏结束";
                snap.Killed = _killed;
                snap.Total = _totalTargets;
                snap.RemainingSeconds = 0;
                snap.GoldEach = _goldEach;
                snap.GoldEarned = _goldGranted;
                snap.ConfiguredTimeLimitSec = Mathf.CeilToInt(_timeLimit);
                snap.ConfiguredCount = _totalTargets;
                snap.ConfiguredGoldEach = _goldEach;
                break;

            default:
                snap.Visible = false;
                break;
        }

        return snap;
    }

    // ---------------------------------------------------------------- 内部：判定 / 模板 / 刷怪

    bool IsBountyAllowedByMode()
    {
        if (!CombatTuningTable.GetBool("BOUNTY_ENABLED", true))
            return false;
        if (_bm == null)
            return false;

        // 正式主线普通模式才出；IsFormalMainRun 已排除副本/竞技场/裂隙，
        // 教学引导（Rules.Active）按表开关再挡一层（第1关剧情坑本来也不在 3/8，双保险）。
        if (!_bm.IsFormalMainRun)
            return false;
        if (CombatTuningTable.GetBool("BOUNTY_REQUIRE_TUTORIAL_DONE", true) && _bm.IsTutorialRun)
            return false;

        return true;
    }

    bool IsBountySlot(int sub0)
    {
        int a = CombatTuningTable.GetInt("BOUNTY_SLOT_A", 3);
        int b = CombatTuningTable.GetInt("BOUNTY_SLOT_B", 8);
        int c = CombatTuningTable.GetInt("BOUNTY_SLOT_C", -1);

        if (sub0 == a || sub0 == b) return true;
        if (c >= 0 && sub0 == c) return true;
        return false;
    }

    MonsterConfig ResolveTemplate(int chapter, int sub0)
    {
        // 优先用本关波次怪物池里的普通怪 config：章节数值/技能/阵营全部正确，且不新建资产。
        var pool = ConfigManager.Instance != null
            ? ConfigManager.Instance.GetWaveMonsterPool(chapter, sub0)
            : null;

        if (pool == null || pool.Count == 0)
            return null;

        for (int i = 0; i < pool.Count; i++)
        {
            if (pool[i] != null)
                return pool[i];
        }
        return null;
    }

    bool TrySpawnSwarm()
    {
        if (_bm == null || _template == null)
            return false;

        int count = Mathf.Max(1, CombatTuningTable.GetInt("BOUNTY_SWARM_COUNT", 3));
        float hpMul = CombatTuningTable.Get("BOUNTY_SWARM_HP_MUL", 0.60f);
        float atkMul = CombatTuningTable.Get("BOUNTY_SWARM_ATK_MUL", 0.70f);

        // 位置：英雄前方可见区内横向错开（算法口径同 WavePlanner 刷怪坐标）
        BattleManager.GetBattleVisibleX(out float minX, out float maxX, 0.7f);
        float heroX = _bm.hero != null ? _bm.hero.transform.position.x : 0f;
        float baseX = Mathf.Clamp(heroX + 3.6f, minX + 1.0f, maxX - 1.0f);
        float groundY = UnitBase.GROUND_Y + (_bm.hero != null ? _bm.hero.LaneY : 0f);
        float z = _bm.unitRoot != null ? _bm.unitRoot.position.z : 0f;

        const string skin = "金币小怪";
        float spacing = 1.5f;
        int spawned = 0;

        for (int i = 0; i < count; i++)
        {
            float offset = (i - (count - 1) * 0.5f) * spacing;
            float x = Mathf.Clamp(baseX + offset, minX + 0.6f, maxX - 0.6f);
            Vector3 pos = new Vector3(x, groundY, z);

            Monster m = _bm.SpawnBountyExtra(_template, _stageSub0, pos, skin, hpMul, atkMul, 1f, _goldEach);
            if (m == null)
            {
                Debug.LogError($"[BountyDirector] 第 {i + 1}/{count} 只金币鼠群 spawn 失败，已刷 {spawned} 只继续。");
                continue;
            }

            _extras.Add(m);
            spawned++;
        }

        if (spawned <= 0)
            return false;

        // 以实际刷出数为准（极端情况下对象池/组件异常少刷，也不做无法完成的 k/N）
        _totalTargets = spawned;
        _killed = 0;
        return true;
    }

    // ---------------------------------------------------------------- 终结 / 奖励 / 回收

    void CompleteBounty()
    {
        if (_phase != BountyPhase.Active) return;

        _phase = BountyPhase.Completed;

        float remain = Mathf.Max(0f, _timeLimit - _elapsed);
        float ratio = _timeLimit > 0.001f ? remain / _timeLimit : 0f;
        float fastRatio = CombatTuningTable.Get("BOUNTY_FAST_RATIO", 0.55f);
        float bonusMul = CombatTuningTable.Get("BOUNTY_FAST_BONUS_MUL", 0.50f);
        float nearMissSec = CombatTuningTable.Get("BOUNTY_NEAR_MISS_SEC", 5f);

        _fast = ratio >= fastRatio;
        _fastBonus = 0;
        if (_fast && _goldBase > 0)
        {
            _fastBonus = Mathf.Max(0, Mathf.RoundToInt(_goldBase * bonusMul));
            if (_fastBonus > 0 && _bm != null)
            {
                _goldGranted += _fastBonus;
                _bm.GrantRunGold(_fastBonus);
                if (_extras.Count == 0)
                {
                    // 全灭时怪都已回池/在死亡动画，飘字挂在英雄头顶更稳
                    Vector3 at = _bm.hero != null ? _bm.hero.transform.position + Vector3.up * 1.4f : Vector3.zero;
                    DamageTextSystem.Instance?.SpawnGoldText(at, _fastBonus);
                }
            }
        }

        EnsureRewardCell();

        if (_fast)
            _summary = $"神速悬赏！剩余 {Mathf.CeilToInt(remain)} 秒，赏金 +{_goldGranted}";
        else if (remain <= nearMissSec)
            _summary = $"惊险压线！赏金 +{_goldGranted}";
        else
            _summary = $"悬赏完成！赏金 +{_goldGranted}";

        GlobalToastUI.ShowFlythrough(_summary);
    }

    void Expire(string reason, bool silentToast = false)
    {
        if (_phase != BountyPhase.Active) return;

        _phase = BountyPhase.Expired;

        int left = Mathf.Max(0, _totalTargets - _killed);

        // 剩余存活客串怪当场「逃走」回收（已死亡的不在 _extras 里：死亡分流时已 Remove）
        DespawnAllTrackedExtras();

        EnsureRewardCell();

        if (_killed <= 0)
        {
            // 一只没杀：不制造挫败噪音，只留 HUD 灰态；不产生结算文案/奖励格
            _summary = null;
            return;
        }

        if (left <= 1)
            _summary = "就差 1 只！悬赏猎物逃走了";
        else
            _summary = $"悬赏结束：击杀 {_killed}/{_totalTargets}，猎物逃走了";

        if (!silentToast)
            GlobalToastUI.ShowFlythrough(_summary);
    }

    /// <summary>终结时把本关悬赏实发总额合并成结算屏 1 格（仅展示；钱已按只/神速发放，不重复发）。</summary>
    void EnsureRewardCell()
    {
        if (_rewardCellAdded) return;
        if (_goldGranted <= 0 || _bm == null || _bm.RunStats == null) return;

        // 【2026-12-29 主人拍板】悬赏金币单独成格、图标上方标「悬赏」（红色大字，在图标框上面），
        // 与普通「金币」格分开，不合并、不混色；下面文案与普通金币格一致只写「金币」，不写「悬赏赏金」。
        Sprite icon = CommonIconSprites.Load("icon_gold");
        var cell = new SettlementRewardCell
        {
            label = "金币",
            count = _goldGranted,
            icon = icon,
            topTag = "悬赏",
            topTagColor = new Color(1f, 0.18f, 0.12f, 1f),
            frameColor = new Color(0.85f, 0.55f, 0.2f, 1f),
        };
        _bm.RunStats.ActivityRewardCells.Add(cell);
        _rewardCellAdded = true;
    }

    /// <summary>回收导演登记的全部存活客串怪；死亡/已回收/Unity null 全部安全跳过，可重入。</summary>
    void DespawnAllTrackedExtras()
    {
        if (_extras.Count == 0) return;

        for (int i = 0; i < _extras.Count; i++)
        {
            Monster m = _extras[i];
            if (m == null) continue;                 // 已被战斗收尾销毁
            if (m.IsBountyExtra && !m.isDead)
                _bm?.DespawnBountyExtra(m);
        }
        _extras.Clear();
    }

    void ResetToOff()
    {
        _phase = BountyPhase.Off;
        _stageSub0 = -1;
        _entryTimer = 0f;
        _elapsed = 0f;
        _timeLimit = 0f;
        _totalTargets = 0;
        _killed = 0;
        _goldEach = 0;
        _goldBase = 0;
        _goldGranted = 0;
        _fastBonus = 0;
        _fast = false;
        _rewardCellAdded = false;
        _briefingConfirmed = false;
        _summary = null;
        _template = null;
        _extras.Clear();
    }
}
