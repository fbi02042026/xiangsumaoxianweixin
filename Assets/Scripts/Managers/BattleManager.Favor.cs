using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 佣兵好感 · 战斗侧接线（2027-01-01；同日改版：战死 -2、低好感逃跑改「受伤过半 / 见 Boss 前」、逃跑前说通用台词）。
/// <para>只在正式主线局（<see cref="IsFormalMainRun"/>，自动排除引导/羁绊本/竞技场/资源副本/裂隙）
/// 且好感系统已开启（<see cref="FeatureUnlock.MercBondOpen"/>）时生效。</para>
/// <para>逃跑两个触发时机（【2027-01-01 主人拍板「可以打的时候受伤一半或者看到 boss 之前逃跑了」】）：
/// ① 战斗中该佣兵血量 ≤ 上限 × <see cref="MercFavorDefs.WoundedFleeHpRatio"/>（受伤一半）时掷骰；
/// ② Boss 关（<see cref="StageType.Boss"/>）开场、看到 Boss 之前掷骰。
/// 每名佣兵每关只掷一次；命中后先说一句通用台词（<see cref="MercFavorDefs.PickFleeLine"/>）再走出离场。</para>
/// <para>数值与公式唯一出口 = MercFavorDefs（DeathFavorLoss / FleeFavorThreshold / FleeChance / WoundedFleeHpRatio），
/// 账本唯一出口 = MercFavorSystem（OnMercFallenInBattle / RollFlee）。</para>
/// </summary>
public partial class BattleManager
{
    /// <summary>本关已掷过逃跑骰的佣兵（hireId）；每名佣兵每关只掷一次，换关清。</summary>
    readonly HashSet<string> _fleeRolledThisStage = new HashSet<string>();
    /// <summary>关卡序列号：每次 <see cref="ResetMercFleeStage"/> 自增，上一关残留的逃跑协程见到号不对立即作废。</summary>
    int _fleeStageSerial;
    /// <summary>逃跑台词说完到起步离场的停顿（秒）：够玩家看清一句，又不至于拖住战斗。</summary>
    const float FleeLineLeadSec = 0.85f;
    /// <summary>Boss 关开场多人同时命中时依次出场：每人错开这段再说话。</summary>
    const float FleeStaggerSec = 1.35f;

    /// <summary>战场阵亡扣好感 + 头像栏飘「桃心 -X」。由 <see cref="OnMercenaryDead"/> 调用。</summary>
    void ApplyMercFallenFavorPenalty(Mercenary merc)
    {
        if (merc == null) return;
        if (!IsFormalMainRun || IsTutorialRun) return;
        // 【2027-01-01】救场临时友军（H023/H015/H017）只助战、不算玩家佣兵：它们阵亡绝不扣常驻好感，
        // 也不能因为和自己出战名单里同名 hireId 撞上而在玩家头像槽飘字（照 OnDead 订阅链排查所得）。
        if (_rescueSquad != null && _rescueSquad.Contains(merc)) return;
        var data = SaveSystem.Instance?.Data;
        if (data == null || !FeatureUnlock.MercBondOpen(data)) return;   // 好感系统没开之前不掉
        string key = ResolveFavorKey(merc.hireId, merc.mercId);
        if (string.IsNullOrEmpty(key))
        {
            Debug.LogError($"[MercFavor] 阵亡佣兵取不到 hireId（mercId={merc.mercId}），本次不扣好感");
            return;
        }
        // 只扣「本局出战名单」里的那只佣兵：非本局佣兵（救场/剧情临时友军等）阵亡不碰存档好感。
        if (!RunLoadout.IsActive || FindRunMercIndex(key) < 0) return;

        int loss = MercFavorSystem.OnMercFallenInBattle(data, key);
        if (loss <= 0) return;

        SaveSystem.Instance.Save();
        BattleUI.Instance?.PlayMercFavorLossEffect(key, loss);
        Debug.Log($"[MercFavor] 阵亡扣好感：{merc.DisplayName}({key}) -{loss} → "
                  + $"{MercFavorSystem.GetFavor(data, key)}/{MercFavorDefs.FavorMax}");
    }

    /// <summary>
    /// 「看到 Boss 之前跑了」：Boss 关开场（PlacePartyAt 后、开打前）对出战佣兵各掷一次。
    /// 非 Boss 关不掷；命中者排进逃跑序列（说一句通用台词 → 走出离场，复用 <see cref="RunDraftDirector.LeaveMerc"/>，
    /// 不碰存档拥有状态，之后还能再被抽到）。由 <see cref="LoadStage"/> 调用。
    /// </summary>
    void TryRollMercFleeBeforeBoss()
    {
        if (!IsFormalMainRun || IsTutorialRun) return;
        if (!RunLoadout.IsActive) return;
        if (currentStage == null || currentStage.type != StageType.Boss) return;   // 只在 Boss 关：看到 Boss 之前
        var data = SaveSystem.Instance?.Data;
        if (data == null || !FeatureUnlock.MercBondOpen(data)) return;

        var mercs = RunLoadout.Mercs();
        if (mercs == null || mercs.Count == 0) return;

        int hitCount = 0;
        for (int i = 0; i < mercs.Count; i++)
        {
            var e = mercs[i];
            if (e == null) continue;
            string key = ResolveFavorKey(e.hireId, e.mercId);
            if (string.IsNullOrEmpty(key)) continue;
            if (!RollMercFleeOnce(data, key)) continue;
            string name = !string.IsNullOrEmpty(e.displayName) ? e.displayName : e.nickname;
            QueueMercFlee(FindMercUnit(key), key, name, hitCount * FleeStaggerSec);
            hitCount++;
        }
    }

    /// <summary>
    /// 「打的时候受伤一半跑了」：佣兵实际受击后血量 ≤ 上限一半时掷一次（每关每人一次，见 <see cref="_fleeRolledThisStage"/>）。
    /// 由 UnitBase.TakeDamage 的 isAlly 分支调用。
    /// </summary>
    public void TryRollMercFleeOnWounded(UnitBase unit)
    {
        if (unit == null || unit.isDead) return;
        if (!(unit is Mercenary merc) || merc is Pet) return;   // Pet 继承 Mercenary，但不是佣兵、没有好感
        if (!IsFormalMainRun || IsTutorialRun) return;
        if (!RunLoadout.IsActive) return;
        if (_rescueSquad != null && _rescueSquad.Contains(merc)) return;   // 救场临时友军不跑
        var data = SaveSystem.Instance?.Data;
        if (data == null || !FeatureUnlock.MercBondOpen(data)) return;

        float maxHp = unit.attr != null ? unit.attr.GetAttr(AttrType.MaxHp) : 0f;
        if (maxHp <= 0f || unit.currentHp > maxHp * MercFavorDefs.WoundedFleeHpRatio) return;   // 还没伤到一半

        string key = ResolveFavorKey(merc.hireId, merc.mercId);
        if (string.IsNullOrEmpty(key)) return;
        if (FindRunMercIndex(key) < 0) return;                // 只认本局出战名单里的佣兵
        if (_fleeRolledThisStage.Contains(key)) return;       // 本关已掷过（含 Boss 关开场那一次）
        if (!RollMercFleeOnce(data, key)) return;

        string name = !string.IsNullOrEmpty(merc.DisplayName) ? merc.DisplayName : key;
        QueueMercFlee(merc, key, name, 0f);
    }

    /// <summary>本关对该佣兵掷一次逃跑骰（每关每人一次：命中/没中都会记账；好感够高直接不掷）。</summary>
    bool RollMercFleeOnce(SaveData data, string key)
    {
        if (data == null || string.IsNullOrEmpty(key)) return false;
        if (MercFavorDefs.FleeChance(MercFavorSystem.GetFavor(data, key)) <= 0f) return false;   // 好感够高：恒不跑
        if (!_fleeRolledThisStage.Add(key)) return false;
        return MercFavorSystem.RollFlee(data, key);
    }

    /// <summary>排一次低好感逃跑：等 delay → 说一句通用台词 → 停 <see cref="FleeLineLeadSec"/> → 走出离场。</summary>
    void QueueMercFlee(Mercenary unit, string key, string name, float delay)
    {
        if (string.IsNullOrEmpty(key)) return;
        if (unit == null || !gameObject.activeInHierarchy)
        {
            // 找不到场上单位（极端情况）：不拖节奏，直接按名册离队
            DoMercFleeNow(key, name);
            return;
        }
        StartCoroutine(CoMercFlee(unit, key, name, delay, _fleeStageSerial));
    }

    IEnumerator CoMercFlee(Mercenary unit, string key, string name, float delay, int serial)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        if (serial != _fleeStageSerial) yield break;   // 已换关：上一关的逃跑作废
        if (unit == null || unit.isDead) yield break;  // 期间阵亡：走阵亡流程（扣好感），不再跑
        if (FindRunMercIndex(key) < 0) yield break;    // 已不在本局名单

        // 说话：头顶气泡被占用（剧情/引导在说）就等它空出来，最多等 1.5s；等不到也不拦着离队。
        float waited = 0f;
        while (BattleHeadTalkUI.Instance != null && BattleHeadTalkUI.Instance.IsShowing && waited < 1.5f)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        if (serial != _fleeStageSerial) yield break;
        if (unit == null || unit.isDead) yield break;
        string line = MercFavorDefs.PickFleeLine();
        if (!string.IsNullOrEmpty(line)
            && (BattleHeadTalkUI.Instance == null || !BattleHeadTalkUI.Instance.IsShowing))
            BattleHeadTalkUI.Ensure().PlayLine(unit, line, 1.0f);

        yield return new WaitForSeconds(FleeLineLeadSec);
        if (serial != _fleeStageSerial) yield break;
        if (unit == null || unit.isDead) yield break;
        DoMercFleeNow(key, name);
    }

    /// <summary>真正离队：复用 <see cref="RunDraftDirector.LeaveMerc"/>(账本摘掉 + 走出画面 + 刷头像栏) + 说明 Toast。</summary>
    void DoMercFleeNow(string key, string name)
    {
        int idx = FindRunMercIndex(key);
        if (idx < 0) return;
        var director = RunDraftDirector.Instance;
        if (director == null)
        {
            Debug.LogError("[MercFavor] 低好感佣兵该逃跑但 RunDraftDirector 不存在（跑不掉，本关跳过）");
            return;
        }
        int favor = MercFavorSystem.GetFavor(SaveSystem.Instance?.Data, key);
        Debug.Log($"[MercFavor] 低好感逃跑：{name}({key}) 好感 {favor}/{MercFavorDefs.FavorMax}");
        GlobalToastUI.Show(name + " 好感太低，临阵跑了！", true);
        director.LeaveMerc(idx);
    }

    /// <summary>换关统一复位（由 <see cref="ResetWaveProgress"/> 调用）：清本关逃跑骰标记 + 作废上一关残留的逃跑协程。</summary>
    void ResetMercFleeStage()
    {
        _fleeRolledThisStage.Clear();
        _fleeStageSerial++;
    }

    /// <summary>佣兵好感键：优先 hireId；老条目 hireId 为空时按 mercId 反查花名册。</summary>
    static string ResolveFavorKey(string hireId, string mercId)
        => !string.IsNullOrEmpty(hireId) ? hireId : MercRosterDefs.ResolveHireId(mercId);

    /// <summary>按 hireId / mercId 找场上活着的佣兵单位（用于挂逃跑台词气泡）。</summary>
    Mercenary FindMercUnit(string key)
    {
        if (string.IsNullOrEmpty(key) || MercenaryManager.Instance == null) return null;
        var actives = MercenaryManager.Instance.GetActiveMercs();
        for (int i = 0; i < actives.Count; i++)
        {
            var m = actives[i];
            if (m == null || m is Pet || m.isDead) continue;
            if (string.Equals(ResolveFavorKey(m.hireId, m.mercId), key, System.StringComparison.Ordinal))
                return m;
        }
        return null;
    }

    /// <summary>本局账本里按 hireId / mercId 找条目下标；兼容老条目 hireId 为空、只存 assetId 的情况。</summary>
    static int FindRunMercIndex(string hireIdOrMercId)
    {
        if (string.IsNullOrEmpty(hireIdOrMercId)) return -1;
        var mercs = RunLoadout.Mercs();
        for (int i = 0; i < mercs.Count; i++)
        {
            var e = mercs[i];
            if (e == null) continue;
            if (string.Equals(e.hireId, hireIdOrMercId, System.StringComparison.Ordinal)
                || string.Equals(e.mercId, hireIdOrMercId, System.StringComparison.Ordinal)
                || string.Equals(MercRosterDefs.ResolveHireId(e.mercId), hireIdOrMercId, System.StringComparison.Ordinal))
                return i;
        }
        return -1;
    }
}
