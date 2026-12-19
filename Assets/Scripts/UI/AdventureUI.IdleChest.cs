using UnityEngine;
using UnityEngine.UI;

// 冒险界面 partial —— 2026-12-19 新增：挂机宝箱接线
//
// 【2026-12-19 主人拍板】冒险页 guaji 节点下 box = 挂机宝箱：
//   AdventureUI.ShowPage → WireIdleChest()（幂等）+ IdleDriver.EnsureStarted（挂机 tick 开跑）；
//   点 box → IdleRewardPopup.Create（弹窗展示已累积奖励，收取走 IdleChestSystem.Claim）；
//   AdventureUI.HidePage → IdleDriver.Shutdown（停 tick + 存档）。
// 节点查找走 transform.Find（候选名 box/chest/宝箱），不写死 guid；缺节点只 LogError 报位置不崩。
// 不动美术排版（guaji 220×170、box 80×80 以 prefab 为准）。
public partial class AdventureUI
{
    /// <summary>挂机宝箱容器节点名（prefab 真值）。</summary>
    const string IdleRootNode = "guaji";
    /// <summary>挂机宝箱点击节点候选名（按序找，第一个命中即用）。</summary>
    static readonly string[] IdleBoxCandidates = { "box", "chest", "宝箱" };

    /// <summary>box 按钮是否已接线（幂等防重）。</summary>
    bool _idleBoxWired;

    /// <summary>
    /// 接线 + 启动挂机驱动（在 ShowPage 调用，幂等）：
    /// ① guaji 下找 box（候选名）→ 挂 Button 点击 → 弹挂机奖励弹窗；
    /// ② IdleDriver.EnsureStarted（读档 + 离线补算 + 每秒 tick）。
    /// 缺节点 LogError 报位置，不兜底不崩。
    /// </summary>
    public void WireIdleChest()
    {
        if (_idleBoxWired) return;

        Transform root = transform.Find(IdleRootNode);
        if (root == null)
        {
            Debug.LogError("[AdventureUI] 缺节点 guaji（冒险页根下 transform.Find 未命中，挂机宝箱不接线，不兜底）");
            return;
        }
        Transform box = FindIdleBox(root);
        if (box == null)
        {
            Debug.LogError("[AdventureUI] 缺节点 guaji/" + string.Join("/", IdleBoxCandidates) +
                           "（挂机宝箱点击位未找到，不接线，不兜底）");
            return;
        }

        var btn = box.GetComponent<Button>() ?? box.gameObject.AddComponent<Button>();
        btn.onClick.AddListener(OnClickIdleBox);
        _idleBoxWired = true;

        // 挂机宝箱动画：收集中 / 满仓待领取 两段序列帧（状态真源 IdleChestSystem.CanClaim）
        var img = box.GetComponent<Image>();
        if (img == null)
        {
            Debug.LogError("[AdventureUI] guaji/" + string.Join("/", IdleBoxCandidates) +
                           " 缺 Image 组件（挂机宝箱动画不接线，只有点击生效）");
        }
        else
        {
            var anim = box.gameObject.GetComponent<GuajiBoxAnimator>();
            if (anim == null) anim = box.gameObject.AddComponent<GuajiBoxAnimator>();
            anim.Bind(img);
        }

        // 挂机 tick 启动（幂等：同屏仅一个驱动实例）
        IdleDriver.EnsureStarted(transform);
    }

    /// <summary>guaji 下按候选名找 box；全未命中返回 null（调用方报错）。</summary>
    static Transform FindIdleBox(Transform root)
    {
        for (int i = 0; i < IdleBoxCandidates.Length; i++)
        {
            var t = root.Find(IdleBoxCandidates[i]);
            if (t != null) return t;
        }
        return null;
    }

    /// <summary>点挂机宝箱：未满时间 → Toast 提示；已满 → 弹挂机奖励弹窗（prefab 缺/缺节点只 LogError，不崩）。</summary>
    void OnClickIdleBox()
    {
        IdleDriver.EnsureStarted(transform);
        if (!IdleChestSystem.CanClaim)
        {
            GlobalToastUI.Show("刚收集完，在等等吧");
            return;
        }
        if (IdleRewardPopup.Create(transform) == null)
            Debug.LogError("[AdventureUI] 挂机奖励弹窗创建失败（prefab 或节点缺失，见 IdleRewardPopup 报错）");
    }
}
