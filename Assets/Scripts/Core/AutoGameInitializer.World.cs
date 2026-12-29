using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 战斗场景初始化 partial —— 场景修复/地面/世界根/渲染器兜底（纯位移拆出，无逻辑改动）
public partial class AutoGameInitializer
{
    // ===== 修复方法 =====

    /// <summary>
    /// 修复场景中所有RectTransform scale=0的问题
    /// BattleUI预制体根节点(Root)可能因为编辑器操作导致scale归零，
    /// 这会导致整个UI和所有子节点(SpawnPoint/MonsterSpawn等)不可见
    /// 必须遍历所有RectTransform，不仅仅是Canvas组件上的
    /// </summary>
    static void FixAllScaleZero()
    {
        RectTransform[] allRTs = Object.FindObjectsOfType<RectTransform>();
        foreach (RectTransform rt in allRTs)
        {
            // 真正归零必须修；SSC 的 ~0.01 正常值不要动
            if (rt.localScale != Vector3.zero) continue;

            Canvas canvas = rt.GetComponent<Canvas>();
            string n = rt.gameObject.name.ToLower();
            bool isUiRoot = canvas != null ||
                            n.Contains("battleui") || n == "root" ||
                            rt.gameObject.transform.parent == null;
            if (isUiRoot)
            {
                rt.localScale = Vector3.one;
                Debug.Log($"[AutoInit] 修复scale归零: {rt.gameObject.name} → (1,1,1)");
            }
        }
    }

    /// <summary>
    /// Ground 仅作可选碰撞：不恢复贴图、不强制显示（用户用 Maproot 草地）。
    /// </summary>
    static void EnsureGround(Transform worldRoot)
    {
        GameObject ground = GameObject.Find("Ground");
        if (ground == null)
            return; // 不需要则不创建

        // 若误挂在 Canvas 下，挪到 WorldRoot，但不改位置数值意图
        if (worldRoot != null && ground.transform.IsChildOf(worldRoot) == false)
            ReparentToWorldRoot(ground, worldRoot);

        // 隐藏 Ground 精灵（用户反馈 Ground 不应再出现）
        SpriteRenderer sr = ground.GetComponent<SpriteRenderer>();
        if (sr != null)
        {
            Color c = sr.color;
            c.a = 0f;
            sr.color = c;
            sr.enabled = false;
        }
        Debug.Log("[AutoInit] Ground 已隐藏贴图（仅保留碰撞若存在）");
    }

    /// <summary>
    /// 仅当坐标几乎在原点时视为「未摆放」。
    /// 注意：禁止用 y&gt;0 判废——用户把 Spawn 摆在 Ground 附近（Y 略大于 0）是合法的。
    /// </summary>
    static bool IsUnsetWorldAnchor(Vector3 worldPos)
    {
        return Mathf.Abs(worldPos.x) < 0.01f && Mathf.Abs(worldPos.y) < 0.01f;
    }

    /// <summary>从场景 Ground 采样默认站立 Y；找不到则回退 -3.5</summary>
    static float SampleDefaultGroundY(Transform worldRoot)
    {
        GameObject ground = GameObject.Find("Ground");
        if (ground != null)
        {
            var col = ground.GetComponent<Collider2D>();
            if (col != null)
                return col.bounds.max.y;
            return ground.transform.position.y;
        }
        return -3.5f;
    }

    /// <summary>
    /// BattleUI 根=0；map 嵌套 Canvas override=10；背包等 HUD 提到 100，避免压住人/怪(15)/特效(50)。
    /// </summary>
    static void FixBattleUICanvas(Camera mainCam)
    {
        BattleUI battleUI = Object.FindObjectOfType<BattleUI>();
        if (battleUI == null)
        {
            Debug.LogWarning("[AutoInit] BattleUI未找到，跳过Canvas修复");
            return;
        }

        Canvas rootCanvas = battleUI.GetComponentInParent<Canvas>();
        if (rootCanvas == null)
            rootCanvas = battleUI.GetComponentInChildren<Canvas>();

        if (rootCanvas == null)
        {
            Debug.LogWarning("[AutoInit] BattleUI Canvas未找到");
            return;
        }

        UICanvasSetup.Apply(rootCanvas, mainCam);
        rootCanvas.overrideSorting = true;
        rootCanvas.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        rootCanvas.sortingOrder = GameConfig.SORT_BATTLE_UI;

        BattleViewportFit.Apply(mainCam, rootCanvas);

        // 只做嵌套 overrideSorting，绝不把子 Canvas 改成独立 SSC（否则脱离 Scaler → 左右裁切）
        EnsureNestedSortOrder(FindDeepChildIgnoreCase(battleUI.transform, "map")
            ?? FindDeepChildIgnoreCase(battleUI.transform, "Maproot")
            ?? FindDeepChildIgnoreCase(battleUI.transform, "Map"), GameConfig.SORT_MAPROOT);

        // CharacterBar 单独 110，保证头像/头像框不被 map 挡住
        string[] hudNames =
        {
            "TopBar", "TopStatus", "ProgressBar",
            "QuestText", "QuestPanel", "BackpackPanel",
            "BottomBar", "SkillBar", "PausePanel", "SettingsPanel"
        };
        for (int i = 0; i < hudNames.Length; i++)
            EnsureNestedSortOrder(FindDeepChildIgnoreCase(battleUI.transform, hudNames[i]), 100);

        EnsureNestedSortOrder(FindDeepChildIgnoreCase(battleUI.transform, "CharacterBar"), 110);
        BattleSideHud.EnsureOn(battleUI.transform);

        // 保险丝：Canvas 修复后兜底修复底部 4 个被动技能槽（容器/槽列表/Canvas抬序/激活/sibling 顺序）
        battleUI.EnsureRunSkillSlotsRepaired();

        if (battleUI.GetComponent<ViewportFitDriver>() == null)
            battleUI.gameObject.AddComponent<ViewportFitDriver>();

        Debug.Log($"[AutoInit] BattleUI 适配 MatchWidth ortho={mainCam?.orthographicSize:F2} screen={Screen.width}x{Screen.height}");
    }

    /// <summary>
    /// 嵌套排序：只设 overrideSorting，绝不 Destroy Canvas/RectTransform（会把头像等弄没）。
    /// </summary>
    static void EnsureNestedSortOrder(Transform t, int order)
    {
        if (t == null) return;
        Canvas c = t.GetComponent<Canvas>();
        if (c == null)
            c = t.gameObject.AddComponent<Canvas>();
        c.overrideSorting = true;
        c.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
        c.sortingOrder = order;
        if (t.GetComponent<UnityEngine.UI.GraphicRaycaster>() == null)
            t.gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>();
    }

    /// <summary>
    /// 战斗世界与镜头必须解耦：WorldRoot/unit 不得挂在 Camera 或 Canvas 下，
    /// Camera 也不得挂在 WorldRoot/主角下。否则 CameraFollow 一跟主角，全场单位一起平移。
    /// </summary>
    static void EnsureCombatWorldDetached(Transform worldRoot, Camera cam)
    {
        if (cam != null && cam.transform.parent != null)
        {
            Debug.LogWarning($"[AutoInit] Camera 从 {cam.transform.parent.name} 脱到场景根（避免带动战斗单位）");
            cam.transform.SetParent(null, true);
        }

        if (worldRoot == null) return;

        if (worldRoot.parent != null)
        {
            Debug.LogWarning($"[AutoInit] WorldRoot 从 {worldRoot.parent.name} 脱到场景根");
            worldRoot.SetParent(null, true);
        }
        // Do NOT force localScale=1 after SetParent(..., worldPositionStays:true).
        // Detach from Canvas/Camera encodes previous lossy scale into localScale;
        // resetting to 1 flings unit/Ground world Y and characters fall under the floor.


        // 误挂到相机下的 unit / Ground 一并拖回 WorldRoot
        if (cam == null) return;
        Transform camTf = cam.transform;
        for (int i = camTf.childCount - 1; i >= 0; i--)
        {
            Transform child = camTf.GetChild(i);
            if (child == null) continue;
            string n = child.name;
            if (n == "WorldRoot" || n == "unit" || n == "Unit" || n == "Ground")
            {
                child.SetParent(worldRoot, true);
                Debug.LogWarning($"[AutoInit] {n} 已从 Camera 移回 WorldRoot");
            }
        }
    }

    /// <summary>
    /// WorldRoot 必须在场景根（真世界坐标），与特效/相机同一空间。
    /// 挂进 BattleUI Canvas 会导致人物与特效错位、视差飙车。
    /// </summary>
    static Transform EnsureWorldRoot()
    {
        GameObject wr = GameObject.Find("WorldRoot");
        if (wr == null)
        {
            wr = new GameObject("WorldRoot");
            Debug.Log("[AutoInit] WorldRoot 已创建（场景根）");
        }
        // 若误挂在 Canvas 或 Camera 下，脱回场景根并保持世界坐标
        if (wr.GetComponentInParent<Canvas>() != null || wr.GetComponentInParent<Camera>() != null)
        {
            wr.transform.SetParent(null, true);
            wr.transform.localScale = Vector3.one;
            Debug.LogWarning("[AutoInit] WorldRoot 已从 Canvas/Camera 移回场景根");
        }
        else
        {
            wr.transform.localScale = Vector3.one;
        }
        return wr.transform;
    }

    /// <summary>
    /// 只用场景里的 unit（可在 Ground/unit）。不改缩放、不加 SortingGroup。
    /// 仅当误挂在 Canvas 下时迁出，保持世界坐标。
    /// </summary>
    static Transform EnsureUnitRoot(Transform worldRoot)
    {
        BattleUI battleUI = Object.FindObjectOfType<BattleUI>();
        Transform u = null;

        if (worldRoot != null)
            u = FindDeepChildIgnoreCase(worldRoot, "unit");
        if (u == null && battleUI != null)
            u = FindDeepChildIgnoreCase(battleUI.transform, "unit");
        if (u == null)
        {
            GameObject byName = GameObject.Find("unit") ?? GameObject.Find("Unit");
            if (byName != null) u = byName.transform;
        }

        if (u == null)
        {
            var go = new GameObject("unit");
            if (worldRoot != null) go.transform.SetParent(worldRoot, false);
            Camera cam = Camera.main;
            float x = cam != null ? cam.transform.position.x - 1.2f : -7f;
            float y = cam != null ? cam.transform.position.y - 2f : -3.5f;
            go.transform.position = new Vector3(x, y, 0f);
            u = go.transform;
            Debug.LogWarning("[AutoInit] 已新建 unit");
        }
        else if (u.GetComponentInParent<Canvas>() != null && worldRoot != null)
        {
            // 只迁出 Canvas；Ground/unit 结构保持不动
            Transform ground = worldRoot.Find("Ground");
            Transform parent = ground != null ? ground : worldRoot;
            u.SetParent(parent, true);
            Debug.Log("[AutoInit] unit 从 Canvas 迁到 " + parent.name + "（保持世界坐标，不改缩放）");
        }
        else if (u.GetComponentInParent<Camera>() != null && worldRoot != null)
        {
            Transform ground = worldRoot.Find("Ground");
            Transform parent = ground != null ? ground : worldRoot;
            u.SetParent(parent, true);
            Debug.LogWarning("[AutoInit] unit 从 Camera 迁到 " + parent.name + "（保持世界坐标）");
        }

        Debug.Log($"[AutoInit] unit 就绪 path={GetPath(u)} pos={u.position} lossy={u.lossyScale} parentScale={(u.parent != null ? u.parent.lossyScale.ToString() : "null")}");
        return u;
    }

    static string GetPath(Transform t)
    {
        if (t == null) return "";
        string p = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            p = t.name + "/" + p;
        }
        return p;
    }

    static void ForceEnableRenderers(GameObject go)
    {
        if (go == null) return;
        var srs = go.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < srs.Length; i++)
        {
            srs[i].enabled = true;
            // 2026-12-13 修复：脚下阴影保留预制体半透 alpha，不能被归一化到 1（否则纯黑不透明）。
            if (UnitShadowAlpha.IsShadowNode(srs[i].transform)) continue;
            Color c = srs[i].color;
            c.a = 1f;
            srs[i].color = c;
        }
        var mrs = go.GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < mrs.Length; i++)
            mrs[i].enabled = true;
    }
}
