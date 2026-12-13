#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;

/// <summary>
/// 装备页「洗练」入口节点增量注入器（2026-12-13 小游戏端适配：原挂机页注入器改挂 CharacterUI）。
///
/// 菜单：Tools/UI/给装备页加洗练入口
/// 作用：在 CharacterUI.prefab 的右侧按钮列加一个「洗练」节点（RectTransform + Image + Button），
///       与「装备Button」同父（RightButtons，GridLayoutGroup 自动排版），尺寸 100×100 与其他入口一致。
///
/// 🔴 增量铁律：
///   · 只 **新增** 一个节点，绝不删改任何现有节点/组件/坐标（主人的排版是唯一真值）；
///   · 幂等：已存在「洗练」节点直接跳过，重复点菜单不会重复加；
///   · 图标不写进 prefab（56 字符 guid 不落盘），由 IdleRefineEntryBinder 运行时按 Resources 路径赋图；
///   · 执行前请 master 确认 CharacterUI.prefab 已保存；备份在 .workbuddy/backup/。
///   · 位置/尺寸由 RightButtons 的 GridLayoutGroup 接管；手改坐标后本脚本再跑也不会覆盖（幂等跳过）。
/// </summary>
public class IdleRefineEntryInjector
{
    const string PrefabPath = "Assets/Resources/Prefabs/Town/CharacterUI.prefab";
    const string NodeName = "洗练";
    const string ParentName = "装备Button";        // 与装备Button 同父（RightButtons 右侧按钮列）
    const float DEFAULT_X = 0f;                    // RightButtons 挂 GridLayoutGroup：坐标由布局自动排，初值仅占位
    const float DEFAULT_Y = 0f;

    [MenuItem("Tools/UI/给装备页加洗练入口")]
    public static void Inject()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError("[IdleRefineEntryInjector] 找不到 prefab：" + PrefabPath + "（不兜底）");
            return;
        }

        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        if (FindDeep(root.transform, NodeName) != null)
        {
            Debug.Log("[IdleRefineEntryInjector] 「" + NodeName + "」节点已存在，跳过（幂等）。");
            PrefabUtility.UnloadPrefabContents(root);
            EditorUtility.DisplayDialog("无需改动", "「洗练」入口已存在，未做任何改动。", "确定");
            return;
        }

        var parent = FindDeep(root.transform, ParentName);
        if (parent == null)
        {
            Debug.LogError("[IdleRefineEntryInjector] 找不到父节点「" + ParentName + "」（不兜底）");
            PrefabUtility.UnloadPrefabContents(root);
            return;
        }

        // 新增节点：RectTransform + CanvasRenderer + Image + Button
        var go = new GameObject(NodeName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent.parent, false);   // 与装备Button 同级（RightButtons）
        var rt = go.transform as RectTransform;
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = new Vector2(DEFAULT_X, DEFAULT_Y);
        rt.sizeDelta = new Vector2(100f, 100f);

        var img = go.GetComponent<Image>();
        img.color = Color.white;
        img.raycastTarget = true;
        // sprite 留空：56 字符 guid 图不能写进 prefab，由 IdleRefineEntryBinder 运行时赋图
        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;

        // 装备页 Binder 所在物体补挂入口接线组件（若没有则加）——仍不改其现有逻辑
        EnsureEntryBinder(root);

        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[IdleRefineEntryInjector] 已在装备页新增「" + NodeName + "」入口节点（RightButtons 列）。");
        EditorUtility.DisplayDialog("完成",
            "装备页已新增「洗练」入口（RightButtons 列，与装备Button 同排）。\n\n图标与点击由 IdleRefineEntryBinder 运行时接入。\n位置/尺寸由 GridLayoutGroup 自动排版。", "确定");
    }

    static void EnsureEntryBinder(GameObject root)
    {
        // Binder 挂在 CharacterUI 所在物体上（即装备页根），保证 FindDeep 能扫到新节点
        var host = root.GetComponent<CharacterUI>();
        if (host == null) host = root.GetComponentInChildren<CharacterUI>(true);
        if (host == null)
        {
            Debug.LogWarning("[IdleRefineEntryInjector] 找不到 CharacterUI 所在物体，入口接线组件未挂；请手动挂 IdleRefineEntryBinder。");
            return;
        }
        if (host.GetComponent<IdleRefineEntryBinder>() == null)
            host.gameObject.AddComponent<IdleRefineEntryBinder>();
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        if (root.name == name) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            var hit = FindDeep(root.GetChild(i), name);
            if (hit != null) return hit;
        }
        return null;
    }
}
#endif
