using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 挂机奖励弹窗（2026-12-19 建，小游戏端；结构仿安卓端 IdleRewardPopup）。
/// <para>单一职责：展示挂机宝箱可领取的确定奖励（图标网格每行 5 个、数量自适应、面板随内容伸缩），</para>
/// <para>点「收取」走 IdleChestSystem.Claim 唯一发放口（内部弹一条汇总 Toast），然后关闭弹窗。</para>
/// <para>不改 prefab：CellTemplate 只做模板克隆，布局全部运行时计算；缺节点只 LogError 不兜底（项目口径）。</para>
/// </summary>
public partial class IdleRewardPopup : MonoBehaviour
{
    const string PrefabPath = "Prefabs/UI/挂机奖励Popup";
    const string PanelNode = "Panel";
    const string CellNode = "CellTemplate";
    const string ConfirmNode = "ConfirmBtn";
    const string TileNode = "Tile";
    const string IconNode = "Icon";
    const string LabelNode = "Label";

    // 图标（Resources 路径，取不到即报错，不兜底）
    const string IconGold = "UI/Icons/Common/icon_gold";
    const string IconExp = "UI/Art/Icons/Common/exp";
    const string IconStone = "UI/Icons/Common/icon_talent_stone";
    const string IconDiamond = "UI/Icons/Common/icon_diamond_blue";

    const int Cols = 5;                 // 每行 5 个（主人 12-10 口径）
    const float CellW = 109f;           // CellTemplate 宽
    const float CellH = 108f;           // CellTemplate 高
    const float Gap = 8f;               // 格间距
    const float SidePad = 12f;          // 面板左右留白
    const float TileH = 148f;           // 顶部 Tile 美术高
    const float BtnH = 74f;             // ConfirmBtn 高
    const float SectionGap = 12f;       // 各区块之间的间距

    RectTransform _panel;
    Transform _cellTemplate;
    Button _confirmBtn;

    /// <summary>实例化弹窗到 parent（页面根），展开根 RT，返回控制器；失败返回 null（已报错）。</summary>
    public static IdleRewardPopup Create(Transform parent)
    {
        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError("[IdleRewardPopup] 找不到 prefab：" + PrefabPath + "（Resources/Prefabs/UI/）");
            return null;
        }

        var go = Instantiate(prefab, parent, false);
        go.name = "IdleRewardPopup";
        var rt = go.transform as RectTransform;
        if (rt == null)
        {
            Debug.LogError("[IdleRewardPopup] prefab 根节点不是 RectTransform，弹窗无效");
            Destroy(go);
            return null;
        }
        rt.localScale = Vector3.one;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;

        var popup = go.GetComponent<IdleRewardPopup>();
        if (popup == null) popup = go.AddComponent<IdleRewardPopup>();
        popup.Build();
        return popup;
    }

    void Build()
    {
        _panel = transform.Find(PanelNode) as RectTransform;
        _cellTemplate = transform.Find(CellNode);
        var confirmTf = transform.Find(ConfirmNode);
        var tileTf = transform.Find(TileNode);

        if (_panel == null || _cellTemplate == null || confirmTf == null || tileTf == null)
        {
            Debug.LogError("[IdleRewardPopup] 缺节点：Panel/CellTemplate/ConfirmBtn/Tile 未找到（prefab=" +
                           PrefabPath + " 弹窗关闭，不兜底）");
            Destroy(gameObject);
            return;
        }

        _confirmBtn = confirmTf.GetComponent<Button>() ?? confirmTf.gameObject.AddComponent<Button>();
        _confirmBtn.onClick.AddListener(OnConfirm);

        RenderCells();
    }

    void OnConfirm()
    {
        // 【2026-12-22 主人拍板】第 1 次免费，第 2 次钻石×100 或广告，第 3 次钻石×200 或广告
        int claimIdx = IdleChestSystem.ClaimCount; // 当前是第几次收取（0-based → 第 1 次=0）
        int cost = claimIdx == 1 ? IdleConfig.DiamondCost2nd
                 : claimIdx == 2 ? IdleConfig.DiamondCost3rd
                 : 0;

        if (cost <= 0)
        {
            // 第 1 次：免费直接收取
            var result = IdleChestSystem.Claim();
            if (result != null) gameObject.SetActive(false);
            return;
        }

        // 第 2/3 次：双通道——先广告后钻石（口径同 MercenaryRecruitPopupUI.OnRefresh）
        if (AdGateway.Ready)
        {
            AdGateway.TryWatch("idle_chest_claim", ok =>
            {
                if (!ok)
                {
                    UIManager.Instance?.ShowToast("激励未完成，未收取", true);
                    return;
                }
                var result = IdleChestSystem.Claim();
                if (result != null) gameObject.SetActive(false);
            });
            return;
        }

        // 广告不可用 → 走钻石确认门（先扣钻成功再发奖，扣钻唯一出口 TrySpendDiamond）
        DiamondSpendGate.Request("收取挂机宝箱",
            $"第 {claimIdx + 1} 次收取（需钻石 ×{cost} 或看广告）。", cost, () =>
        {
            if (!ResourceWallet.TrySpendDiamond(cost, "挂机宝箱收取"))
                return;
            var result = IdleChestSystem.Claim();
            if (result != null) gameObject.SetActive(false);
        });
    }

    /// <summary>按 Resources 路径加载图标，取不到即报错（不兜底）。</summary>
    static Sprite LoadIcon(string path)
    {
        var sp = Resources.Load<Sprite>(path);
        if (sp == null) Debug.LogError("[IdleRewardPopup] 图标取不到：" + path + "（Resources/ 下）");
        return sp;
    }

    /// <summary>奖励条目（图标 + 文案），供 RenderCells / BuildGrid 共用。</summary>
    class RewardItem
    {
        public Sprite icon;
        public string label;
        public RewardItem(Sprite icon, string label) { this.icon = icon; this.label = label; }
    }
}
