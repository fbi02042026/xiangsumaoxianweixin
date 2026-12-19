using UnityEngine;

/// <summary>
/// BattleManager partial —— 主线「悬赏狂潮」接线层（2026-12-18）。
/// 本文件只做两件事：
/// 1. 把 Waves/MonsterDeath/StagePortal/BattleManager 主流程的 4 个生命周期钩子转发给 <see cref="BountyDirector"/>；
/// 2. 作为客串悬赏怪唯一的 Unity 侧操作面（<see cref="SpawnBountyExtra"/> / <see cref="DespawnBountyExtra"/>），
///    算法/状态/赏金规则全在 BountyDirector，本文件不写规则。
/// 大文件铁律：Waves.cs/MonsterDeath.cs/StagePortal.cs/BattleManager.cs 只允许各加 1-3 行转发。
/// </summary>
public partial class BattleManager
{
    BountyDirector _bounty;

    BountyDirector Bounty
    {
        get
        {
            if (_bounty == null)
                _bounty = new BountyDirector(this);
            return _bounty;
        }
    }

    /// <summary>每关 setup（UpdateQuest 之后）调用：判定坑位/门控并进入 Armed；非坑关零 HUD、零刷怪。</summary>
    internal void BountyStageStarted()
    {
        int sub0 = currentStage != null
            ? currentStage.stageIndex
            : (ChapterManager.Instance != null ? ChapterManager.Instance.currentStageIndex : 0);

        Bounty.OnStageStarted(CurrentChapter, sub0);
        var snap = Bounty.BuildSnapshot();
        BattleBountyHud.Push(snap);
        // 入场告知弹窗：仅 Armed 以 readOnly=false 拉起（点「确定」才解锁入场延迟与钟）
        if (snap.Phase == BountyPhase.Armed)
            BattleBountyBriefPanel.Show(snap, false);
    }

    /// <summary>战斗 tick 门控内每帧调用（缩放 dt；暂停/剧情/顿帧/切后台不走）。</summary>
    internal void BountyTick(float scaledDt)
    {
        if (_bounty == null) return;
        _bounty.Tick(scaledDt);
        BattleBountyHud.Push(_bounty.BuildSnapshot());
    }

    /// <summary>OnMonsterDead 前置分流命中客串怪时调用（在普通奖励/任务/连杀/清波链之前）。</summary>
    internal void BountyNotifyExtraKilled(Monster m)
    {
        if (_bounty == null || m == null) return;
        _bounty.NotifyExtraKilled(m);
    }

    /// <summary>通关落盘前 / 换关收敛调用：回收存活客串怪并返回一句话结算文案（M3 接结算屏）。</summary>
    internal string BountyNotifyStageFinishing()
    {
        if (_bounty == null) return null;
        string summary = _bounty.NotifyStageFinishing();
        BattleBountyHud.Push(_bounty.BuildSnapshot());
        return summary;
    }

    /// <summary>新 run / 失败 / 撤离出口调用：强制回收 + 隐藏 HUD + 状态复位（director 幂等）。</summary>
    internal void BountyClearOnRunEnd()
    {
        if (_bounty != null)
            _bounty.ClearOnRunEnd();
        BattleBountyHud.Dismiss();
    }

    /// <summary>入场弹窗「确定」按钮转发（BattleBountyBriefPanel 调用）：解锁 Armed 入场延迟与钟。</summary>
    internal void BountyConfirmBriefing()
    {
        if (_bounty != null)
            _bounty.ConfirmBriefing();
    }

    // ---------------------------------------------------------------- 客串怪 spawn / 回收（唯一操作面）

    /// <summary>
    /// 额外刷出一只客串悬赏怪。六步照抄 WavePlanner.SpawnMonsterAt 范本，但：
    /// · Init 传 bountySkin（Reset 之后、LoadSprite 之前灌金币皮）；
    /// · Init 后挂 IsBountyExtra/BountyGold 与悬赏强度/体型缩放；
    /// · 订阅 OnDead 并加入 monsters（英雄/佣兵/技能索敌只认这个列表）；
    /// · <b>不</b>递增 _totalMonstersSpawnedThisStage、<b>不</b>动 wave.aliveCount（客串不属于任何波，
    ///   且 CountAliveMonsters 已排除 IsBountyExtra，双保险不卡清场）。
    /// </summary>
    internal Monster SpawnBountyExtra(MonsterConfig template, int stageIdx, Vector3 pos,
        string skin, float hpMul, float atkMul, float bodyScale, int bountyGold)
    {
        if (template == null)
        {
            Debug.LogError("[BattleManager.Bounty] SpawnBountyExtra 失败：MonsterConfig 为空。");
            return null;
        }
        if (PoolManager.Instance == null)
        {
            Debug.LogError("[BattleManager.Bounty] SpawnBountyExtra 失败：PoolManager.Instance 为空。");
            return null;
        }

        GameObject go = PoolManager.Instance.Get("Monster", pos, Quaternion.identity);
        if (go == null && PoolManager.Instance._monsterPrefab != null)
        {
            go = UnityEngine.Object.Instantiate(PoolManager.Instance._monsterPrefab, pos, Quaternion.identity);
            PoolManager.Instance.RegisterExternal(go, "Monster");
        }
        if (go == null)
        {
            Debug.LogError("[BattleManager.Bounty] SpawnBountyExtra 失败：无法从对象池/预制体取得 Monster。");
            return null;
        }

        go.SetActive(true);
        if (unitRoot != null)
            go.transform.SetParent(unitRoot, true);
        else
            GameConfig.AttachToUnitRoot(go.transform);

        Monster monster = go.GetComponent<Monster>();
        if (monster == null)
            monster = go.AddComponent<Monster>();

        // 第 6 参 bountySkin 会在 Init 内部 ResetForReuse 之后赋给 BountySkinOverride，保证 LoadSprite 读到
        monster.Init(template, stageIdx, CurrentChapter, 1f, 0, skin);

        // Init 全部乘区算完后再挂悬赏身份与专属数值（本次 Init 的 Reset 已执行过，不会被清）
        monster.IsBountyExtra = true;
        monster.BountyGold = bountyGold;
        monster.ApplyBountyStatScale(hpMul, atkMul);
        monster.ApplyBountyBodyScale(bodyScale);

        // 保留调用方传入坐标（与标准 SpawnMonster 同口径，禁止钉死站立线）
        GameConfig.SetWorldPosition(monster.GetBodyTransform(), pos);
        monster.SyncLaneYFromWorld();

        // 先退订防池化叠加，再订阅统一死亡入口
        monster.OnDead -= OnMonsterDead;
        monster.OnDead += OnMonsterDead;

        monsters.Add(monster);
        InvalidateAliveMonsterCache();
        return monster;
    }

    /// <summary>
    /// 超时「逃走」/换关收敛时回收一只仍存活的客串怪。幂等：
    /// 已死亡的怪由 UnitBase 死亡协程自行 Release，这里不重复回收；Release 内部会 ResetForReuse 清悬赏字段。
    /// </summary>
    internal void DespawnBountyExtra(Monster m)
    {
        if (m == null) return;

        monsters.Remove(m);
        InvalidateAliveMonsterCache();

        m.OnDead -= OnMonsterDead;

        if (!m.isDead && m.gameObject != null && m.gameObject.activeSelf)
            PoolManager.Instance?.Release(m.gameObject);
    }
}
