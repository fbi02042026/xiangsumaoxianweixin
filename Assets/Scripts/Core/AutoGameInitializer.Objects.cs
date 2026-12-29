using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 战斗场景初始化 partial —— 持久根/相机/生成点/英雄与怪物预制体装配（纯位移拆出，无逻辑改动）
public partial class AutoGameInitializer
{
    // ===== 持久根节点 =====

    static void EnsurePersistentRoot()
    {
        GameObject root = GameObject.Find("PersistentRoot");
        if (root == null)
        {
            root = new GameObject("PersistentRoot");
            Object.DontDestroyOnLoad(root);
            root.AddComponent<SaveSystem>();
            root.AddComponent<ConfigManager>();
            root.AddComponent<GameSceneManager>();
            Debug.Log("[AutoInit] PersistentRoot 已创建（直接Play Battle场景时）");
        }
        if (root.GetComponent<StoryDirector>() == null)
            root.AddComponent<StoryDirector>();
        if (root.GetComponent<TutorialDirector>() == null)
            root.AddComponent<TutorialDirector>();
    }

    // ===== 场景基础对象 =====

    /// <summary>
    /// 运行时保证 CharacterBar 在 BattleUI 下可见，sorting 高于 map。
    /// （不再塞进 BackpackPanel，避免被 Mask/WorldSpace 裁掉）
    /// </summary>
    static void EnsureCharacterBarVisibleRuntime()
    {
        BattleUI battleUI = Object.FindObjectOfType<BattleUI>();
        if (battleUI == null) return;
        Transform bar = FindDeepChildIgnoreCase(battleUI.transform, "CharacterBar");
        if (bar == null) return;

        // 禁止强行改父节点：会打乱美术锚点，造成头像「位置/分辨率」错乱
        // 仅当被 map（sorting=10）挡住时提高 overrideSorting
        bar.gameObject.SetActive(true);
        EnsureNestedSortOrder(bar, 110);

        for (int i = 0; i < bar.childCount; i++)
            bar.GetChild(i).gameObject.SetActive(true);

        Debug.Log("[AutoInit] CharacterBar 可见 sorting=110（保留原父节点）");
    }

    /// <summary>已废弃：把头像塞进背包会被裁切，改用 EnsureCharacterBarVisibleRuntime</summary>
    static void NestCharacterBarIntoBackpack()
    {
        EnsureCharacterBarVisibleRuntime();
    }

    /// <summary>
    /// 世界锚点规范化：禁止 Destroy RectTransform/Canvas（Unity 会报错且弄坏 UI）。
    /// 仅重置锚点便于读世界坐标。
    /// </summary>
    static void NormalizeToWorldTransform(GameObject go)
    {
        if (go == null) return;
        RectTransform rt = go.GetComponent<RectTransform>();
        if (rt == null) return;

        Vector3 worldPos = go.transform.position;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        go.transform.position = worldPos;
    }

    /// <summary>
    /// 把世界对象归入 WorldRoot 父节点（保持世界坐标不变）
    /// </summary>
    static void ReparentToWorldRoot(GameObject go, Transform worldRoot)
    {
        if (go == null || worldRoot == null) return;
        if (go.transform.parent == worldRoot) return;
        // 如果挂在Canvas下，先分离到场景根，再挂到WorldRoot
        go.transform.SetParent(worldRoot, true); // worldPositionStays=true 保持世界坐标
    }

    static Camera EnsureCamera()
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            GameObject camGo = new GameObject("Main Camera");
            cam = camGo.AddComponent<Camera>();
            camGo.tag = "MainCamera";
            cam.orthographic = true;
            cam.orthographicSize = 5.4f;
            cam.backgroundColor = new Color(0.5f, 0.7f, 0.9f);
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 20000f; // 足够大，兼容用户预制体中 z=-16000 的子节点
            camGo.AddComponent<AudioListener>();
            cam.transform.position = new Vector3(-7f, 0f, -10f);
            cam.transform.rotation = Quaternion.LookRotation(Vector3.forward);
        }

        // 相机已存在时不再覆盖用户配置，仅确保cullingMask和farClipPlane正确
        cam.cullingMask = ~0; // 所有层
        if (cam.farClipPlane < 20000f)
            cam.farClipPlane = 20000f;
        if (cam.orthographic)
            cam.orthographicSize = BattleViewportFit.ResolveOrthoSize();

        // 【修复】URP下相机ClearFlags为Skybox但无天空盒时，画面会变暗/黑
        // 强制改为纯色清屏 + 亮背景色，保证背景可见
        if (cam.clearFlags == CameraClearFlags.Skybox)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.6f, 0.78f, 0.95f, 1f); // 亮天蓝
            Debug.Log("[AutoInit] 相机ClearFlags已改为SolidColor(消除暗屏)");
        }

        Debug.Log($"[AutoInit] 相机就绪: pos={cam.transform.position}, ortho={cam.orthographicSize:F2}");

        return cam;
    }

    /// <summary>
    /// 给相机添加跟随脚本，确保角色始终在屏幕内可见
    /// </summary>
    static void EnsureCameraFollow(Camera cam, Transform heroTransform, Transform spawnPoint, Transform endPoint)
    {
        if (cam == null) return;

        CameraFollow follow = cam.GetComponent<CameraFollow>();
        if (follow == null)
            follow = cam.gameObject.AddComponent<CameraFollow>();

        follow.offset = new Vector2(GameConfig.CAMERA_FOLLOW_OFFSET_X, 0f);
        follow.smoothTime = 0f; // 硬跟随，避免视差相对速度忽快忽慢
        float spawnX = spawnPoint != null ? spawnPoint.position.x : -7f;
        float endX = endPoint != null ? endPoint.position.x : 13f;
        follow.minX = spawnX - 0.5f;
        // 无限跑图：不要用短 EndPoint 锁死镜头，BattleManager 会随进度再 Extend
        follow.maxX = Mathf.Max(endX + 2f, spawnX + 80f);

        // 只跟 X：开战锁当前相机 Y/Z，战斗中不按玩家 LaneY 重锁
        follow.LockYZFromCurrent();
        if (heroTransform != null)
            follow.SetTarget(heroTransform);
        // 相机保持场景根，绝不把 WorldRoot 挂进来
        if (cam.transform.parent != null)
            cam.transform.SetParent(null, true);

        Debug.Log($"[AutoInit] CameraFollow 仅X跟随就绪 minX={follow.minX:F1} maxX={follow.maxX:F1} camY={cam.transform.position.y:F2}");
    }

    static Transform EnsureSpawnPoint(Transform worldRoot)
    {
        GameObject sp = GameObject.Find("SpawnPoint");
        if (sp != null)
        {
            // 如果在Canvas下，分离到场景根级别（Canvas坐标系与世界坐标系不兼容）
            Canvas parentCanvas = sp.GetComponentInParent<Canvas>();
            if (parentCanvas != null)
            {
                sp.transform.SetParent(null);
                Debug.Log("[AutoInit] SpawnPoint从Canvas中分离到场景根");
            }
        }
        else
        {
            sp = new GameObject("SpawnPoint");
        }
        // 【关键】把RectTransform/Canvas根节点转成普通Transform
        // 世界锚点必须用普通Transform，否则spawnPoint.position读取会受RectTransform换算干扰
        NormalizeToWorldTransform(sp);
        // 挂到WorldRoot父节点下统一控制层级（保持世界坐标）
        ReparentToWorldRoot(sp, worldRoot);
        // 尊重用户摆放的 SpawnPoint；仅未摆放时用默认左侧
        Vector3 cur = sp.transform.position;
        if (IsUnsetWorldAnchor(cur))
        {
            float gy = SampleDefaultGroundY(worldRoot);
            GameConfig.SetWorldPosition(sp, new Vector3(-7f, gy, 0f));
            Debug.Log($"[AutoInit] SpawnPoint未摆放，已兜底: pos={sp.transform.position}");
        }
        else
        {
            Debug.Log($"[AutoInit] SpawnPoint保留用户设定: pos={sp.transform.position}");
        }
        return sp.transform;
    }

    static Transform EnsureEndPoint(Transform worldRoot)
    {
        GameObject ep = GameObject.Find("EndPoint");
        if (ep != null)
        {
            Canvas parentCanvas = ep.GetComponentInParent<Canvas>();
            if (parentCanvas != null)
            {
                ep.transform.SetParent(null);
                Debug.Log("[AutoInit] EndPoint从Canvas中分离到场景根");
            }
        }
        else
        {
            ep = new GameObject("EndPoint");
            SpriteRenderer eSr = ep.AddComponent<SpriteRenderer>();
            eSr.color = new Color(1f, 0.8f, 0.2f);
            eSr.sortingLayerName = "Ground";
            eSr.sortingOrder = 1;
            ep.transform.localScale = new Vector3(0.5f, 3f, 1f);
        }
        // 【关键】把RectTransform/Canvas根节点转成普通Transform
        NormalizeToWorldTransform(ep);
        // 挂到WorldRoot父节点下统一控制层级（保持世界坐标）
        ReparentToWorldRoot(ep, worldRoot);
        // 尊重用户设定：只在未摆放（接近原点）时兜底，禁止用 y>0 判废
        Vector3 cur = ep.transform.position;
        if (IsUnsetWorldAnchor(cur))
        {
            float gy = SampleDefaultGroundY(worldRoot);
            GameConfig.SetWorldPosition(ep, new Vector3(8f, gy, 0f));
            Debug.Log($"[AutoInit] EndPoint未摆放，已兜底: pos={ep.transform.position}");
        }
        else
        {
            Debug.Log($"[AutoInit] EndPoint保留用户设定: pos={ep.transform.position}");
        }
        return ep.transform;
    }

    static Transform[] EnsureMonsterSpawnPoints(Transform worldRoot)
    {
        // 收集场景中已有的 MonsterSpawn_*（支持用户摆放 0..N）
        var found = new List<Transform>();
        var all = Object.FindObjectsOfType<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == null || t.gameObject == null) continue;
            string n = t.gameObject.name;
            if (!n.StartsWith("MonsterSpawn")) continue;
            // 跳过容器节点（如名为 Monster 的父物体），只收具体点
            if (n == "MonsterSpawn" || n == "MonsterSpawns") continue;

            Canvas parentCanvas = t.GetComponentInParent<Canvas>();
            if (parentCanvas != null)
            {
                t.SetParent(null);
                Debug.Log($"[AutoInit] {n}从Canvas中分离到场景根");
            }
            NormalizeToWorldTransform(t.gameObject);
            // 先记下世界坐标（此时若仍挂在 Ground scale.x=30 下，position 已是正确世界值）
            Vector3 worldPos = t.position;
            ReparentToWorldRoot(t.gameObject, worldRoot);
            t.localScale = Vector3.one;
            GameConfig.SetWorldPosition(t, worldPos);

            Vector3 cur = t.position;
            if (IsUnsetWorldAnchor(cur))
            {
                float gy = SampleDefaultGroundY(worldRoot);
                GameConfig.SetWorldPosition(t, new Vector3(4f + found.Count * 1.5f, gy, 0f));
                Debug.Log($"[AutoInit] {n}未摆放，已兜底: pos={t.position}");
            }
            else
            {
                Debug.Log($"[AutoInit] {n}保留用户设定: pos={t.position}");
            }
            found.Add(t);
        }

        // 按编号数字排序（MonsterSpawn_0..N），再写入 BM
        found.Sort((a, b) =>
        {
            int Parse(string n)
            {
                int us = n.LastIndexOf('_');
                if (us >= 0 && int.TryParse(n.Substring(us + 1), out int v)) return v;
                return 0;
            }
            int c = Parse(a.name).CompareTo(Parse(b.name));
            if (c != 0) return c;
            return a.position.x.CompareTo(b.position.x);
        });

        // 场景一个都没有时，创建 3 个默认点
        if (found.Count == 0)
        {
            float gy = SampleDefaultGroundY(worldRoot);
            for (int i = 0; i < 3; i++)
            {
                var sp = new GameObject($"MonsterSpawn_{i}");
                ReparentToWorldRoot(sp, worldRoot);
                GameConfig.SetWorldPosition(sp, new Vector3(4f + i * 1.5f, gy, 0f));
                found.Add(sp.transform);
                Debug.Log($"[AutoInit] 创建默认 {sp.name}: pos={sp.transform.position}");
            }
        }

        Debug.Log($"[AutoInit] 怪物出生点共 {found.Count} 个 (按编号排序)");
        return found.ToArray();
    }

    static void EnsureEventSystem()
    {
        if (UnityEngine.EventSystems.EventSystem.current == null)
        {
            GameObject esObj = new GameObject("EventSystem");
            esObj.AddComponent<UnityEngine.EventSystems.EventSystem>();
            esObj.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
        }
    }

    // ===== GameRoot 和系统组件 =====

    /// <summary>
    /// GameRoot：所有常驻系统的宿主。战斗必需单例由这里 AddIfMissing，禁止 Singleton getter 抢先 new。
    /// </summary>
    static GameObject EnsureGameRoot()
    {
        GameObject root = null;

        // 战斗单例禁止 getter 自动 new：用 Find 复用已挂组件，没有则本方法 AddIfMissing
        BattleManager existing = Object.FindObjectOfType<BattleManager>(true);
        if (existing != null) root = existing.gameObject;

        if (root == null) root = GameObject.Find("GameRoot");
        if (root == null) root = new GameObject("GameRoot");
        if (root.name != "GameRoot") root.name = "GameRoot";

        if (!root.activeSelf)
        {
            Debug.LogWarning("[AutoInit] GameRoot 处于未激活状态 → 已强制激活");
            root.SetActive(true);
        }

        Object.DontDestroyOnLoad(root);

        AddIfMissing<PoolManager>(root);
        AddIfMissing<ChapterManager>(root);
        AddIfMissing<BattleBagSystem>(root);
        AddIfMissing<UIManager>(root);
        AddIfMissing<DamageTextSystem>(root);
        AddIfMissing<BattleVFXSystem>(root);
        AddIfMissing<CombatJuice>(root);
        AddIfMissing<HeroThunderUltimate>(root);
        AddIfMissing<MonsterSpriteLoader>(root);
        AddIfMissing<SkillSystem>(root);
        AddIfMissing<SkillRegistry>(root);
        AddIfMissing<BattleStateSaver>(root);
        AddIfMissing<AchievementSystem>(root);
        AddIfMissing<TownSystem>(root);
        AddIfMissing<MercenaryManager>(root);
        AddIfMissing<BattleManager>(root);
        AddIfMissing<StoryDirector>(root);
        AddIfMissing<TutorialDirector>(root);

        return root;
    }

    /// <summary>场景里已存在该系统时复用，避免重复组件被 Singleton 销毁</summary>
    static void AddIfMissing<T>(GameObject root) where T : MonoBehaviour
    {
        T inScene = Object.FindObjectOfType<T>();
        if (inScene != null)
        {
            // 已在别处：把它并到 GameRoot 下便于统一管理（组件无法搬家，仅保证不再重复添加）
            return;
        }
        if (root.GetComponent<T>() == null)
            root.AddComponent<T>();
    }

    // ===== Hero =====

    static void EnsureStageClearRewardDirector()
    {
        var dir = StageClearRewardDirector.Instance;
        if (dir == null)
        {
            var go = new GameObject("StageClearRewardDirector");
            dir = go.AddComponent<StageClearRewardDirector>();
        }
        dir.CacheSceneRefs();
    }

    static Hero EnsureHero(Transform parent, BattleManager bm)
    {
        Hero hero = Object.FindObjectOfType<Hero>();
        if (hero != null)
        {
            GameConfig.AttachToUnitRoot(hero.transform);
            if (hero.transform.parent != parent)
                hero.transform.SetParent(parent, false);
            float s = GameConfig.UNIT_SCALE;
            float sign = hero.transform.localScale.x < 0 ? -1f : 1f;
            hero.transform.localScale = new Vector3(sign * s, s, s);
            hero.costumeManager?.EnsureRigReady();
            bm.hero = hero;
            // 2026-10-06 主人拍板：玩家阴影透明度减少 10%（真源仍是预制体 Shadow 的 alpha，这里只乘一次系数）
            UnitShadowAlpha.ApplyPlayer(hero.transform);
            return hero;
        }

        // 加载SPUM玩家预制体
        GameObject heroPrefab = Resources.Load<GameObject>("Units/wanjia");
        GameObject heroGo;
        Rigidbody2D heroRb;
        SpriteRenderer heroSr;

        if (heroPrefab != null)
        {
            // 实例化，不保持世界坐标（预制体有RectTransform和奇怪的初始位置）
            heroGo = Object.Instantiate(heroPrefab, parent, false);
            heroGo.name = "Hero";
            heroGo.tag = "Player";

            // 重置位置和旋转，由BattleManager设置最终位置
            // RectTransform 根节点用 anchoredPosition3D 设置，普通 Transform 用 position
            GameConfig.SetWorldPosition(heroGo, parent.position);
            heroGo.transform.localRotation = Quaternion.identity;
            // 统一缩放：普通单位 100
            heroGo.transform.localScale = Vector3.one * GameConfig.UNIT_SCALE;

            // 【关键修复1】处理SPUM预制体根节点的RectTransform
            // SPUM预制体根是RectTransform（UI组件），但我们用在世界空间
            // 强制把pivot设为中心，同时保存/恢复世界位置，避免被重置到 (0,0)
            RectTransform rootRT = heroGo.GetComponent<RectTransform>();
            if (rootRT != null)
            {
                Vector3 worldPos = heroGo.transform.position;
                rootRT.anchorMin = new Vector2(0.5f, 0.5f);
                rootRT.anchorMax = new Vector2(0.5f, 0.5f);
                rootRT.pivot = new Vector2(0.5f, 0.5f);
                rootRT.sizeDelta = new Vector2(100, 100);
                GameConfig.SetWorldPosition(heroGo, worldPos);
                Debug.Log("[AutoInit] Hero根RectTransform已重置");
            }

            // 添加/获取Rigidbody2D
            heroRb = heroGo.GetComponent<Rigidbody2D>();
            if (heroRb == null) heroRb = heroGo.AddComponent<Rigidbody2D>();
            heroRb.gravityScale = 0;
            heroRb.freezeRotation = true;

            heroSr = null;
            SpriteRenderer[] allSrs = heroGo.GetComponentsInChildren<SpriteRenderer>(true);
            foreach (var sr in allSrs)
            {
                if (sr.sprite != null)
                {
                    heroSr = sr;
                    break;
                }
            }
            if (heroSr == null && allSrs.Length > 0)
                heroSr = allSrs[0];
            foreach (var sr in allSrs)
            {
                // 2026-12-13 修复：脚下阴影不能被归一化到 alpha=1（否则纯黑不透明，比佣兵/怪物黑一大截）。
                // 复用 UnitShadowAlpha 的判定口径（父链带 shadow 即算影），只跳过它的 alpha，其余身体部件照旧 =1。
                if (UnitShadowAlpha.IsShadowNode(sr.transform)) continue;
                Color c = sr.color;
                c.a = 1f;
                sr.color = c;
                sr.enabled = true;
            }

            hero = heroGo.AddComponent<Hero>();
            hero.rb = heroRb;
            hero.sr = heroSr;

            Vector3 heroPos = heroGo.transform.position;
            heroPos.z = parent != null ? parent.position.z : -5f;
            GameConfig.SetWorldPosition(heroGo, heroPos);

            Debug.Log($"[AutoInit] SPUM玩家已加载: SpriteRenderer={allSrs.Length}, " +
                      $"pos={heroGo.transform.position}, scale={heroGo.transform.localScale}, parent={heroGo.transform.parent?.name}");
        }
        else
        {
            heroGo = new GameObject("Hero");
            heroGo.transform.SetParent(parent, false);
            heroGo.tag = "Player";
            heroSr = heroGo.AddComponent<SpriteRenderer>();
            heroSr.color = new Color(0.2f, 0.4f, 0.8f);
            heroSr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            heroSr.sortingOrder = GameConfig.SORT_UNIT;
            heroGo.transform.localScale = Vector3.one * GameConfig.UNIT_SCALE;
            heroRb = heroGo.AddComponent<Rigidbody2D>();
            heroRb.gravityScale = 0;
            heroRb.freezeRotation = true;
            hero = heroGo.AddComponent<Hero>();
            hero.rb = heroRb;
            hero.sr = heroSr;
            Debug.LogWarning("[AutoInit] wanjia.prefab未找到，使用兜底方块");
        }

        // 换装管理器
        HeroCostumeManager costumeMgr = heroGo.GetComponent<HeroCostumeManager>();
        if (costumeMgr == null)
            heroGo.AddComponent<HeroCostumeManager>();

        bm.hero = hero;
        // 2026-10-06 主人拍板：玩家阴影透明度减少 10%（真源仍是预制体 Shadow 的 alpha，这里只乘一次系数）
        UnitShadowAlpha.ApplyPlayer(hero.transform);
        return hero;
    }

    // ===== 确保ParallaxBackground =====

    /// <summary>
    /// 在 BattleUI 的 map 节点上仅配置已有视差组件；不添加 Canvas / GraphicRaycaster 等层级组件。
    /// </summary>
    static void EnsureParallaxOnMaproot()
    {
        BattleUI battleUI = Object.FindObjectOfType<BattleUI>();
        if (battleUI == null) return;

        Transform mapTransform = FindDeepChildIgnoreCase(battleUI.transform, "map");
        if (mapTransform == null)
            mapTransform = FindDeepChildIgnoreCase(battleUI.transform, "Maproot");
        if (mapTransform == null)
            mapTransform = FindDeepChildIgnoreCase(battleUI.transform, "Map");
        if (mapTransform == null) return;

        // 只补视差逻辑组件，不改 map 的 Canvas/层级（用户已调好）
        ParallaxBackground parallax = mapTransform.GetComponent<ParallaxBackground>();
        if (parallax == null)
            parallax = mapTransform.gameObject.AddComponent<ParallaxBackground>();

        Transform layerRoot = FindDirectChildIgnoreCase(mapTransform, "main");
        if (layerRoot == null) layerRoot = mapTransform;
        parallax.SetLayerRoot(layerRoot);
        Debug.Log($"[AutoInit] map 视差组件就绪 layerRoot={layerRoot.name}");
    }

    static Transform FindDirectChildIgnoreCase(Transform parent, string name)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform c = parent.GetChild(i);
            if (string.Equals(c.name, name, System.StringComparison.OrdinalIgnoreCase))
                return c;
        }
        return null;
    }

    // ===== Monster预制体 =====

    /// <summary>
    /// 【2026-10-05 主人拍板「资源层 fail fast」】返回怪物预制体是否就绪。
    /// 缺预制体属于致命错误：波次层不做任何兜底（不伪造怪、不重试放行），
    /// 由初始化侧直接不放行开战，让问题暴露在日志里，而不是变成「下一波来袭」无限重播。
    /// </summary>
    static bool EnsureMonsterPrefab()
    {
        if (PoolManager.Instance == null)
        {
            Debug.LogError("[AutoInit] PoolManager 未就绪，无法加载怪物预制体");
            return false;
        }
        if (PoolManager.Instance._monsterPrefab != null) return true;

        // 优先 Monstersmoban，其次 Monster.prefab
        GameObject monsterPrefabObj = Resources.Load<GameObject>("Prefabs/Monster/Monstersmoban");
        if (monsterPrefabObj == null)
            monsterPrefabObj = Resources.Load<GameObject>("Prefabs/Monster/Monster");
        if (monsterPrefabObj == null)
            monsterPrefabObj = Resources.Load<GameObject>("Monster");
#if UNITY_EDITOR
        // 2026-09-28 主人拍板：编辑器不再回退美术源目录/AssetDatabase，缺图直接露白框。
        if (DeviceParity.EditorFallbackEnabled)
        {
            if (monsterPrefabObj == null)
                monsterPrefabObj = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/Monster/Monstersmoban.prefab");
            if (monsterPrefabObj == null)
                monsterPrefabObj = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/Monster/Monster.prefab");
        }
#endif

        if (monsterPrefabObj != null)
        {
            PoolManager.Instance.Preload("Monster", monsterPrefabObj, MONSTER_POOL_WARM);
            PoolManager.Instance._monsterPrefab = monsterPrefabObj;
            Debug.Log($"[AutoInit] 怪物预制体已入池: {monsterPrefabObj.name} path=Prefabs/Monster/");
            return true;
        }

        Debug.LogError("[AutoInit] 怪物预制体未找到：Resources/Prefabs/Monster/Monstersmoban 或 Monster");
        return false;
    }

    /// <summary>
    /// 怪物对象池预热数量。【2026-10-05】多点出生点后一整波是同帧成批出海的，
    /// 原来只预热 6 / Preload 8，一波 8 只时会边打边实例化（首波卡顿）。取 12 覆盖最大波。
    /// </summary>
    const int MONSTER_POOL_WARM = 12;

    // ===== 辅助 =====

    static Transform FindDeepChild(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.gameObject.name == name) return child;
            var result = FindDeepChild(child, name);
            if (result != null) return result;
        }
        return null;
    }

    /// <summary>
    /// 大小写不敏感的深度查找子物体
    /// </summary>
    static Transform FindDeepChildIgnoreCase(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (string.Equals(child.gameObject.name, name, System.StringComparison.OrdinalIgnoreCase))
                return child;
            var result = FindDeepChildIgnoreCase(child, name);
            if (result != null) return result;
        }
        return null;
    }
}
