using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 装备页「洗练」入口接线（2026-12-13 小游戏端适配：原挂机页接线组件改挂 CharacterUI）。
/// <para>独立组件：不修改 CharacterUI 现有逻辑，零侵入。职责：
/// ① 找到装备页里名为「洗练」的节点（增量 Editor 脚本新增，只有 RectTransform+Image+Button）；
/// ② 按 Resources 路径给图标赋洗练徽章图（56 字符 guid 的图不写进 prefab）；
/// ③ 接点击 → 弹 EquipRefinePopup；
/// ④ 无该节点时静默跳过（新增节点是可选入口，缺了不影响主流程，不算断链兜底）。</para>
/// </summary>
public class IdleRefineEntryBinder : MonoBehaviour
{
    const string NodeName = "洗练";
    const string IconRes = "UI/Art/Adventure/icon/icon_refine_badge";

    void Start()
    {
        var tf = FindDeep(transform, NodeName);
        if (tf == null) return;   // 入口尚未摆入时静默跳过（可选入口）

        var img = tf.GetComponent<Image>();
        var sp = Resources.Load<Sprite>(IconRes);
        if (sp == null)
            Debug.LogError("[IdleRefineEntryBinder] 取不到洗练图标：" + IconRes + "（不兜底）");
        else if (img != null)
            img.sprite = sp;

        var btn = tf.GetComponent<Button>();
        if (btn == null) btn = tf.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(OnRefineClicked);
    }

    void OnRefineClicked()
    {
        // 【2026-12-27 主人拍板「每个新功能都要有前置」】洗炼门槛 = 通关第 10 关（FeatureUnlock.RefineOpen 唯一出口）；
        // 未达标只提示、不弹洗炼窗（入口不隐藏，让玩家知道有这功能、差多少关）。
        if (!FeatureUnlock.RefineOpen(SaveSystem.Instance?.Data))
        {
            GlobalToastUI.Show(FeatureUnlock.RefineLockHint());
            return;
        }
        EquipRefinePopup.Create(transform);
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
