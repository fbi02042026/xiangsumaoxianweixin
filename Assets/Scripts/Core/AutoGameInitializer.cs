using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Battle场景初始化器：挂在Battle场景的空GameObject上
/// 查找或创建场景所需的所有对象（Camera、Ground、SpawnPoint、Hero、Monster等）
///
/// 开战唯一入口：Battle 场景中本组件 Awake → Initialize。
/// BattleUI 不再后备调用（Phase 5）。场景必须挂本脚本（GameSceneBuilder / Battle.unity 已有）。
/// </summary>
public partial class AutoGameInitializer : MonoBehaviour
{
    /// <summary>防重入标志：确保系统组件只装配一次</summary>
    private static bool _initialized = false;

    /// <summary>每次进 Battle 场景递增；同一次加载只允许 StartNewRun 一次，避免双入口叠开战</summary>
    static int _battleSceneGeneration;
    static int _startNewRunGeneration = -1;

    /// <summary>本次进 Battle 场景后初始化是否完成（供 Loading 等待）</summary>
    public static bool IsBattleLoadComplete { get; private set; }

    /// <summary>
    /// 怪物预制体是否就绪。【2026-10-05 主人拍板「资源层 fail fast」】
    /// 为 false 时不放行开战 —— 波次层不做兜底，硬开只会变成「刷不出怪 → 下一波来袭无限重播」。
    /// </summary>
    static bool MonsterPrefabReady;

    public static void ResetForSceneLoad()
    {
        IsBattleLoadComplete = false;
        MonsterPrefabReady = false;
        _battleSceneGeneration++;
    }

    /// <summary>同一次 Battle 加载会话内只开战一次；二次进战靠 ResetForSceneLoad 换代。</summary>
    static bool TryStartNewRunOnce(BattleManager bm, bool clearMonstersFirst)
    {
        if (bm == null) return false;
        if (_startNewRunGeneration == _battleSceneGeneration)
        {
            GamePerf.Log("[AutoInit] 本场 Battle 已 StartNewRun，跳过重复开战（防双入口）");
            return false;
        }
        _startNewRunGeneration = _battleSceneGeneration;
        if (clearMonstersFirst)
            bm.ClearAllMonsters();
        bm.StartNewRun();
        return true;
    }

    static void ReportInitStep(int step)
    {
        SceneLoadingCoordinator.ReportPostLoadStep(step, 8);
    }

    void Awake()
    {
        if (!GameSceneGate.IsBattle) return;
        Initialize();
    }

    /// <summary>
    /// Battle 场景初始化入口。仅本组件 Awake 调用；二次进战走 RebindSceneAndRestartBattle。
    /// </summary>
    public static void Initialize()
    {
        if (!GameSceneGate.IsBattle)
        {
            GamePerf.Log($"[AutoInit] 跳过：当前场景「{GameSceneGate.ActiveName}」不是 Battle");
            return;
        }
        // GameRoot / BattleManager 是 DontDestroyOnLoad：二次进战斗不能整段跳过，否则不刷怪、引用已毁
        bool systemsReady = _initialized && GameObject.Find("GameRoot") != null
                            && BattleManager.Instance != null;

        if (systemsReady)
        {
            GamePerf.Log("[AutoInit] 系统已存在 → 仅重绑场景引用并重新开战");
            WeChatMiniGameConfig.EnsureDesignResolution();
            RebindSceneAndRestartBattle();
            return;
        }

        IsBattleLoadComplete = false;
        _initialized = true;
        GamePerf.ApplyStartup();

        GamePerf.Log("[AutoInit] ===== Battle场景初始化开始 =====");

        // 确保跨场景持久根节点存在（由BootManager创建，但如果直接Play Battle场景则可能没有）
        EnsurePersistentRoot();
        GamePerf.Log("[AutoInit] 1/8 PersistentRoot就绪");
        ReportInitStep(1);

        // 查找或创建场景基础对象
        Camera cam = EnsureCamera();
        GamePerf.Log("[AutoInit] 2/8 相机就绪");
        ReportInitStep(2);

        // 修复场景中所有RectTransform scale=0的问题
        // BattleUI预制体根节点(Root)的scale可能为0，导致整个UI和子节点不可见
        FixAllScaleZero();
        GamePerf.Log("[AutoInit] 3/8 Scale修复完成");
        ReportInitStep(3);

        // 查找或创建出生点/终点/怪物刷新点（先摆 Spawn，再定 unit 站立线）
        Transform worldRoot = EnsureWorldRoot();
        EnsureCombatWorldDetached(worldRoot, cam);
        Transform spawnPoint = EnsureSpawnPoint(worldRoot);
        Transform endPoint = EnsureEndPoint(worldRoot);
        Transform[] monsterSpawnPoints = EnsureMonsterSpawnPoints(worldRoot);
        Transform unitRoot = EnsureUnitRoot(worldRoot);

        // 站立线 = 用户调好的 unit.y（禁止再加偏移）
        UnitBase.GROUND_Y = unitRoot.position.y;
        BattleLaneBounds.EnsureInScene(unitRoot, hideVisualInPlay: true);
        GamePerf.Log($"[AutoInit] 4/8 站立线Y={UnitBase.GROUND_Y:F2} (=unit.y，无偏移)");
        ReportInitStep(4);

        // Ground 仅保证存在碰撞（可选），不参与站位
        EnsureGround(worldRoot);

        // 确保EventSystem
        EnsureEventSystem();

        // 创建GameRoot和所有系统
        GameObject gameRoot = EnsureGameRoot();
        GamePerf.Log("[AutoInit] 5/8 GameRoot就绪");
        ReportInitStep(5);

        // 初始化BattleManager引用（优先用单例，避免拿到将被销毁的重复组件）
        BattleManager bm = BattleManager.Instance != null
            ? BattleManager.Instance
            : gameRoot.GetComponent<BattleManager>();
        bm.spawnPoint = spawnPoint;
        bm.endPoint = endPoint;
        bm.monsterSpawnPoints = monsterSpawnPoints;
        bm.unitRoot = unitRoot;

        // 加载Hero（挂到 unit 下）
        Hero hero = EnsureHero(unitRoot, bm);
        hero.endPoint = endPoint;
        GamePerf.Log("[AutoInit] 6/8 Hero就绪");
        ReportInitStep(6);

        // 相机只跟 X，不改用户调好的 Y（禁止 AlignCamera 改站位）
        BattleViewportFit.Apply(cam);
        EnsureCameraFollow(cam, hero.transform, spawnPoint, endPoint);

        // BattleUI：map=10，HUD=100，CharacterBar=110（头像必须在 map 之上）
        FixBattleUICanvas(cam);
        EnsureCharacterBarVisibleRuntime();
        EnsureParallaxOnMaproot();
        // 视差挂好后再算一次 map 条带与世界相机裁切
        BattleViewportFit.Apply(cam);

        // 加载Monster预制体到对象池并预热，减轻首波卡顿
        MonsterPrefabReady = EnsureMonsterPrefab();
        if (MonsterPrefabReady)
            PoolManager.Instance?.Warm("Monster", MONSTER_POOL_WARM);
        GamePerf.Log($"[AutoInit] 7/8 怪物池预热完成 ready={MonsterPrefabReady}");
        ReportInitStep(7);

        // 加载战斗特效（内部有缓存，不重复 Load）
        if (BattleVFXSystem.Instance != null)
            BattleVFXSystem.Instance.AutoLoadPrefabs();
        MonsterAttackStyleTable.Reload();
        AttackRangeTable.Reload();

        // 开始新一局（同场次只一次）
        EnsureStageClearRewardDirector();
        // 【2026-10-05 主人拍板「资源层 fail fast」】缺怪物预制体就不放行开战：
        // 波次层不做任何兜底，硬开只会变成「刷不出怪 → 下一波来袭无限重播」。
        if (MonsterPrefabReady)
            TryStartNewRunOnce(bm, clearMonstersFirst: false);
        else
            Debug.LogError("[AutoInit] 怪物预制体缺失 → 不放行开战（波次层无兜底，请先补 Resources/Prefabs/Monster/）");
        if (hero != null)
        {
            GameConfig.AttachToUnitRoot(hero.transform);
            // 只用 unit 的 Y/Z（用户草地），不强制 z=0
            float z = unitRoot.position.z;
            GameConfig.SetWorldPosition(hero.gameObject,
                new Vector3(hero.transform.position.x, UnitBase.GROUND_Y, z));
            float s = GameConfig.UNIT_SCALE;
            float sign = hero.transform.localScale.x < 0 ? -1f : 1f;
            hero.transform.localScale = new Vector3(sign * s, s, s);
            // 不改 SPUM Sorting
            ForceEnableRenderers(hero.gameObject);
            hero.costumeManager?.EnsureRigReady();
            hero.costumeManager?.RefreshCostume();
            Debug.Log($"[AutoInit] Hero parent={hero.transform.parent?.name} pos={hero.transform.position} lossy={hero.transform.lossyScale}");
        }
        GamePerf.Log("[AutoInit] 8/8 StartNewRun完成");
        ReportInitStep(8);

        // 刷新UI角色栏（血条、头像、进度条）— 系统已就绪后再绑一次
        BattleUI.Instance?.RebindAfterSystemsReady();
        BattleUI.Instance?.UpdateTopBarResources();
        BattleSideHud.EnsureOn(BattleUI.Instance != null ? BattleUI.Instance.transform : null);
        EnsureCharacterBarVisibleRuntime();
        // 【2026-10-06 主人拍板 · 方案 A】不等抽奖弹面板，UI 一就绪就把 BattleEntryDraftPanel 建出来：
        // 它的 LateUpdate 是从第一帧就把 map 钳在收起位（250/1.13）的唯一守卫。
        // 不提前建 → 战斗一开始没人钳 → map 停在适配给的展开位 361（主人报「一上来就在上面」）。
        BattleEntryDraftPanel.Prewarm();
        // 【2026-10-06 主人拍板】玩家头顶战力（艺术字）跟住 Hero，只算本局、算上所有获得物。
        if (Hero.Instance != null) PlayerPowerHud.Ensure(Hero.Instance.transform);

        GamePerf.Log("[AutoInit] Battle场景初始化完成");
        IsBattleLoadComplete = true;
        SceneLoadingCoordinator.Finish();
    }

    /// <summary>二次进战斗：场景锚点/Hero 已随旧场景销毁，必须重绑再 StartNewRun</summary>
    static void RebindSceneAndRestartBattle()
    {
        IsBattleLoadComplete = false;
        FixAllScaleZero();
        Camera cam = EnsureCamera();
        Transform worldRoot = EnsureWorldRoot();
        EnsureCombatWorldDetached(worldRoot, cam);
        Transform spawnPoint = EnsureSpawnPoint(worldRoot);
        Transform endPoint = EnsureEndPoint(worldRoot);
        Transform[] monsterSpawnPoints = EnsureMonsterSpawnPoints(worldRoot);
        Transform unitRoot = EnsureUnitRoot(worldRoot);
        UnitBase.GROUND_Y = unitRoot.position.y;
        ReportInitStep(4);

        EnsureGround(worldRoot);
        EnsureEventSystem();

        BattleManager bm = BattleManager.Instance;
        if (bm == null)
        {
            var root = EnsureGameRoot();
            bm = BattleManager.Instance != null ? BattleManager.Instance : root.GetComponent<BattleManager>();
        }
        if (bm != null && !bm.gameObject.activeSelf)
        {
            Debug.LogWarning("[AutoInit] BattleManager 宿主未激活 → 强制激活");
            bm.gameObject.SetActive(true);
        }
        bm.spawnPoint = spawnPoint;
        bm.endPoint = endPoint;
        bm.monsterSpawnPoints = monsterSpawnPoints;
        bm.unitRoot = unitRoot;

        // 旧 Hero 已随 Battle 卸载销毁（Unity 假 null）
        if (!bm.hero)
            bm.hero = null;
        Hero hero = EnsureHero(unitRoot, bm);
        hero.endPoint = endPoint;
        ReportInitStep(6);

        BattleViewportFit.Apply(cam);
        EnsureCameraFollow(cam, hero.transform, spawnPoint, endPoint);
        FixBattleUICanvas(cam);
        EnsureCharacterBarVisibleRuntime();
        EnsureParallaxOnMaproot();
        MonsterPrefabReady = EnsureMonsterPrefab();
        if (MonsterPrefabReady)
            PoolManager.Instance?.Warm("Monster", MONSTER_POOL_WARM);
        ReportInitStep(7);

        StageClearRewardDirector.Instance?.InvalidateSceneCache();
        EnsureStageClearRewardDirector();
        bool started = false;
        // 同上：缺怪物预制体不放行开战
        if (MonsterPrefabReady)
            started = TryStartNewRunOnce(bm, clearMonstersFirst: true);
        else
            Debug.LogError("[AutoInit] 怪物预制体缺失 → 不放行开战（波次层无兜底，请先补 Resources/Prefabs/Monster/）");
        if (!started)
            GamePerf.Log("[AutoInit] 重绑完成但跳过重复 StartNewRun");

        GameConfig.AttachToUnitRoot(hero.transform);
        float z = unitRoot.position.z;
        GameConfig.SetWorldPosition(hero.gameObject,
            new Vector3(hero.transform.position.x, UnitBase.GROUND_Y, z));
        float s = GameConfig.UNIT_SCALE;
        float sign = hero.transform.localScale.x < 0 ? -1f : 1f;
        hero.transform.localScale = new Vector3(sign * s, s, s);
        ForceEnableRenderers(hero.gameObject);
        hero.costumeManager?.EnsureRigReady();
        hero.costumeManager?.RefreshCostume();

        BattleUI.Instance?.RebindAfterSystemsReady();
        BattleUI.Instance?.UpdateTopBarResources();
        BattleSideHud.EnsureOn(BattleUI.Instance != null ? BattleUI.Instance.transform : null);
        EnsureCharacterBarVisibleRuntime();
        // 【2026-10-06 主人拍板 · 方案 A】二次进战斗同理：UI 就绪即建，不等抽奖弹面板。
        BattleEntryDraftPanel.Prewarm();
        // 二次进战斗 Hero 是重建的，头顶战力必须重新跟一次。
        if (Hero.Instance != null) PlayerPowerHud.Ensure(Hero.Instance.transform);
        GamePerf.Log(started
            ? "[AutoInit] 二次进战斗重绑完成，已 StartNewRun"
            : "[AutoInit] 二次进战斗重绑完成（本场已开战）");
        ReportInitStep(8);
        IsBattleLoadComplete = true;
        SceneLoadingCoordinator.Finish();
    }


}
