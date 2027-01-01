using UnityEngine;
using UnityEngine.UI;

// 冒险界面 partial —— 2026-12-19 新增：挂机宝箱接线
//
// 【2026-12-19 主人拍板】冒险页 guaji 节点下 box = 挂机宝箱：
//   AdventureUI.ShowPage → WireIdleChest()（幂等）+ IdleDriver.EnsureStarted（挂机 tick 开跑）；
//   点 box → IdleRewardPopup.Create（弹窗展示已累积奖励，收取走 IdleChestSystem.Claim）；
//   AdventureUI.HidePage → IdleDriver.Shutdown（停 tick + 存档）。
// 【2026-12-25 主人调整层级】guaji 由冒险页根下移到 DetailPanel/guaji（box 位置/尺寸以 prefab 手摆为准，
//   随 DetailPanel 整体缩放移动，不再走 FitIdleChestAbovePanel 的根下上抬避让）。
// 节点查找走 transform.Find（候选名 box/chest/宝箱），不写死 guid；缺节点只 LogError 报位置不崩。
public partial class AdventureUI
{
    /// <summary>挂机宝箱容器节点路径（相对冒险页根，prefab 真值：DetailPanel/guaji）。</summary>
    const string IdleRootNode = "DetailPanel/guaji";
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
        // 【2027-01-01 主人「史莱姆农场往后开启」】挂机宝箱随史莱姆农场开放：未通关第 5 关整颗隐藏
        //（只切节点显隐，不动预制体位置/尺寸；解锁后回冒险页 ShowPage 自动恢复可见）。
        Transform gateRoot = transform.Find(IdleRootNode);
        if (gateRoot != null && gateRoot.gameObject.activeSelf != IdleChestSystem.Unlocked)
            gateRoot.gameObject.SetActive(IdleChestSystem.Unlocked);

        // 【2026-12-27】先拉起挂机驱动再判接线幂等：原先把 EnsureStarted 放在 _idleBoxWired 早退之后，
        // HidePage→ShowPage 回来（驱动已被 Shutdown）再进页不会重启 tick，要等点一次宝箱才跑。
        // EnsureStarted 本身幂等（同屏仅一个驱动），放这里每次 ShowPage 都会补齐。
        IdleDriver.EnsureStarted(transform);
        if (_idleBoxWired) return;

        Transform root = transform.Find(IdleRootNode);
        if (root == null)
        {
            Debug.LogError("[AdventureUI] 缺节点 " + IdleRootNode + "（transform.Find 未命中，挂机宝箱不接线，不兜底）");
            return;
        }
        Transform box = FindIdleBox(root);
        if (box == null)
        {
            Debug.LogError("[AdventureUI] 缺节点 " + IdleRootNode + "/" + string.Join("/", IdleBoxCandidates) +
                           "（挂机宝箱点击位未找到，不接线，不兜底）");
            return;
        }

        var btn = box.GetComponent<Button>() ?? box.gameObject.AddComponent<Button>();
        btn.onClick.AddListener(OnClickIdleBox);
        _idleBoxWired = true;

        // 挂机宝箱动画：单状态循环播放盖子一张一合（2026-12-25 主人拍板，不再按满仓切段）
        var img = box.GetComponent<Image>();
        if (img == null)
        {
            Debug.LogError("[AdventureUI] " + IdleRootNode + "/" + string.Join("/", IdleBoxCandidates) +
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

    /// <summary>
    /// 点挂机宝箱 → 弹独立的「挂机奖励」面板（Prefabs/UI/挂机奖励Popup，不再复用获得奖励窗口）。
    /// 【2026-12-25 主人拍板】未攒满/已就绪均打开面板看挂机时间与攒满倒计时；
    /// 只要攒满半小时有奖励即可免费领取，领取后重新攒半小时（不限次数、不收钻石）。
    /// </summary>
    void OnClickIdleBox()
    {
        if (!IdleChestSystem.Unlocked) return;   // 【2027-01-01】未解锁（未通关第 5 关）不响应
        IdleDriver.EnsureStarted(transform);

        if (IdleRewardPopup.Create(transform) == null)
            Debug.LogError("[AdventureUI] 挂机奖励弹窗创建失败（prefab 或节点缺失，见 IdleRewardPopup 报错）");
    }

    // ============================================================
    // 【2027-01-01 留存钩子 P0-2】次登首屏提示（每会话一次，不刷屏）
    // 依据：Docs/《留存钩子体系》设计稿_2027-01-01.md §3「次登首屏」、§12 优先级 P0-2
    // ============================================================
    static bool _idleReadyHookShown;      // 挂机宝箱已攒满提示（每会话一次）
    static string _lastCapHookKey = "";   // 等级上限提示（上限档变了才再弹）
    static int _lastNearHookLevel = -1;   // 差一点升级提示（等级变了才再弹）

    /// <summary>
    /// 进冒险页首屏钩子（仅在玩家真正进页时调，进镇预热那一遍不走）：
    /// ① 挂机宝箱已攒满 → 「可领取」；否则 ② 到等级上限 → 卡在哪、怎么解；否则
    /// ③ 经验条差一点升级（≥85%，含 D1 第 5 关后 90.8%）→ 「还差 X 经验 · 领挂机宝箱即可补满」。
    /// 三个分支互斥、各自按状态去重；只报文本，不动预制体任何节点。
    /// </summary>
    void TryShowIdleHookToast()
    {
        if (UIManager.Instance == null) return;

        if (IdleChestSystem.HasReward)
        {
            if (_idleReadyHookShown) return;
            _idleReadyHookShown = true;
            UIManager.Instance.ShowToast("挂机宝箱已攒满，点宝箱领取");
            return;
        }

        string capHint = LevelSystem.LevelCapHint();
        if (!string.IsNullOrEmpty(capHint))
        {
            if (_lastCapHookKey == capHint) return;
            _lastCapHookKey = capHint;
            UIManager.Instance.ShowToast(capHint);
            return;
        }

        string nearHint = LevelSystem.NearLevelUpHint();
        if (!string.IsNullOrEmpty(nearHint) && _lastNearHookLevel != LevelSystem.CurrentLevel)
        {
            _lastNearHookLevel = LevelSystem.CurrentLevel;
            UIManager.Instance.ShowToast(nearHint);
        }
    }
}
