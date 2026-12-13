using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 【2026-12-13 特效接入】羁绊小队脚下符阵。
/// <para>单一职责：只在"战斗进行中"给<b>我方全体存活单位（含玩家）</b>脚下挂符阵，换队/收局时全部清掉。
/// 不做数值、不做 UI、不碰伤害链——符阵只是羁绊身份的可视化标识。</para>
/// <para>🔴 只给"身份鲜明的 5 队"挂：读 <see cref="SquadBondDef.GroundFxId"/>，留空（双修/特殊/野队）不挂。
/// 图案与颜色见《特效接入》待办清单 §2.2，01 队伍一个图案、五队各不相同。</para>
/// <para>🔴 为什么靠轮询 allyUnits 而不是在每个 allyUnits.Add 处挂点：佣兵在 3 个不同代码路径生成
///（tavern / 招募 / 续队），逐点挂必漏；allyUnits 同屏最多 4 个，低频比对成本可忽略，收口一处最稳。</para>
/// </summary>
public class BondGroundFx : MonoBehaviour
{
    /// <summary>单例（战斗特效宿主，随 BattleManager 存在期间存活；不存在时按需创建）。</summary>
    public static BondGroundFx Instance { get; private set; }

    /// <summary>每个单位脚下挂的符阵实例（单位 → 符阵）。单位死亡/离场时一并销毁。</summary>
    readonly Dictionary<UnitBase, GameObject> _anchored = new Dictionary<UnitBase, GameObject>();

    /// <summary>符阵 prefab 缓存（按 GroundFxId 名），避免每次 Resources.Load。</summary>
    readonly Dictionary<string, GameObject> _prefabCache = new Dictionary<string, GameObject>();

    const string FX_ROOT = "VFX/Bond/";
    /// <summary>符阵相对单位根的整体缩放（pack 默认偏大，先压到 0.7；实机不合适再调）。</summary>
    const float GROUND_FX_SCALE = 0.7f;
    /// <summary>低频比对间隔（秒）：4 个单位足够，没必要每帧。</summary>
    const float SYNC_INTERVAL = 0.25f;

    float _syncTimer;

    public static BondGroundFx Ensure()
    {
        if (Instance != null)
        {
            // 换关复用同一宿主：开新局先把上一关的残留符阵清掉（旧单位可能已回池未销毁，
            // 仅靠 Sync 的 isDead/Contains 判据存在时间窗，这里主动清一遍最稳）
            Instance.ClearAll();
            return Instance;
        }
        var go = new GameObject("BondGroundFx");
        Instance = go.AddComponent<BondGroundFx>();
        return Instance;
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        // 只在战斗进行中维护；非战斗（城镇/结算）不生成、并清残留
        var bm = BattleManager.Instance;
        if (bm == null || !bm.isInBattle)
        {
            if (_anchored.Count > 0) ClearAll();
            return;
        }

        _syncTimer += Time.deltaTime;
        if (_syncTimer < SYNC_INTERVAL) return;
        _syncTimer = 0f;

        Sync(bm);
    }

    /// <summary>对齐当前队伍：新来的挂符阵、死了/离场了/非本队的清掉。全部依据当前 SquadBondRuntime.Def。</summary>
    void Sync(BattleManager bm)
    {
        var def = SquadBondRuntime.Def;
        string fxId = def != null ? def.GroundFxId : null;

        // 1) 先清掉"不该再有"的：单位已死 / 不在 allyUnits / 换队后 fxId 变了
        if (_anchored.Count > 0)
        {
            var stale = new List<UnitBase>();
            foreach (var kv in _anchored)
            {
                var u = kv.Key;
                bool gone = u == null || u.isDead || !bm.allyUnits.Contains(u);
                if (gone) stale.Add(u);
            }
            for (int i = 0; i < stale.Count; i++) Detach(stale[i]);
        }

        // 2) 本队无符阵（双修/特殊/野队）→ 什么都不挂
        if (string.IsNullOrEmpty(fxId)) return;

        var prefab = LoadPrefab(fxId);
        if (prefab == null) return;   // 资源缺失：LoadPrefab 已 Warn，直接不挂（不兜底造特效）

        // 3) 给每个存活的我方单位补挂（含玩家：Hero.isAlly == true）
        var allies = bm.allyUnits;
        for (int i = 0; i < allies.Count; i++)
        {
            var u = allies[i];
            if (u == null || u.isDead || !u.isAlly) continue;
            if (_anchored.ContainsKey(u)) continue;
            Attach(u, prefab);
        }
    }

    /// <summary>把一个符阵实例挂到单位脚下（作为单位子物体 → 天然跟随移动、单位销毁一起没）。</summary>
    /// <para>做法对齐现成的《传奇佣兵脚下法阵》<c>Mercenary.LegendaryFx.EnsureLegendaryField</c>：
    /// X=-100 平躺、Local 模拟跟随不拖尾、粒子渲染修正、SortingGroup 层级。同一套口径，避免两套脚下特效长歪。</para>
    void Attach(UnitBase unit, GameObject prefab)
    {
        // 挂进单位的 SortingGroup host（与传奇法阵 / 足印同层口径）；没有就退回单位根
        Transform host = unit.transform;
        var sg = unit.GetComponent<UnityEngine.Rendering.SortingGroup>();
        if (sg == null) sg = unit.GetComponentInChildren<UnityEngine.Rendering.SortingGroup>(true);
        if (sg != null) host = sg.transform;

        var fx = Instantiate(prefab, host);
        fx.name = "BondGroundFx_" + prefab.name;

        // 脚下倾斜：位置微抬 0.02、绕 X 40（-100 太扁，主人 2026-12-13 改 40 看效果）
        fx.transform.localPosition = new Vector3(0f, 0.02f, 0f);
        fx.transform.localRotation = Quaternion.Euler(40f, 0f, 0f);
        // 挂子物体会继承单位根缩放；用单位 lossyScale 反补，保证各队脚下符阵尺寸一致
        Vector3 parentScale = host.lossyScale;
        float sx = parentScale.x != 0f ? 1f / parentScale.x : 1f;
        float sy = parentScale.y != 0f ? 1f / parentScale.y : 1f;
        float sz = parentScale.z != 0f ? 1f / parentScale.z : 1f;
        fx.transform.localScale = Vector3.Scale(prefab.transform.localScale,
            new Vector3(sx * GROUND_FX_SCALE, sy * GROUND_FX_SCALE, sz * GROUND_FX_SCALE));

        // 粒子渲染修正（对齐传奇法阵：renderMode/maxParticleSize/sorting），符阵压到单位之后不挡角色
        var renderers = fx.GetComponentsInChildren<ParticleSystemRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null) continue;
            if (r.renderMode == ParticleSystemRenderMode.None && r.sharedMaterial != null)
                r.renderMode = ParticleSystemRenderMode.Billboard;
            if (r.maxParticleSize < 2f) r.maxParticleSize = 100f;
            r.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            r.sortingOrder = -10;   // 组内相对值：单位之后（不挡血条/角色）
        }

        // Local 模拟：符阵跟随单位移动，不留拖尾在原地（World 会拖尾）
        var pss = fx.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < pss.Length; i++)
        {
            if (pss[i] == null) continue;
            var main = pss[i].main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
        }

        _anchored[unit] = fx;
    }

    void Detach(UnitBase unit)
    {
        if (unit == null) return;
        if (_anchored.TryGetValue(unit, out var fx))
        {
            if (fx != null) Destroy(fx);
            _anchored.Remove(unit);
        }
    }

    /// <summary>收局/换关/死亡收尾：清掉全部符阵（由 BattleManager 各收尾出口调用）。</summary>
    public void ClearAll()
    {
        foreach (var kv in _anchored)
            if (kv.Value != null) Destroy(kv.Value);
        _anchored.Clear();
    }

    GameObject LoadPrefab(string fxId)
    {
        if (_prefabCache.TryGetValue(fxId, out var cached) && cached != null) return cached;
        var p = Resources.Load<GameObject>(FX_ROOT + fxId);
        if (p == null)
        {
            Debug.LogWarning($"[BondGroundFx] 缺符阵资源 Resources/{FX_ROOT}{fxId}（本队不显示符阵）");
            return null;
        }
        _prefabCache[fxId] = p;
        return p;
    }
}
