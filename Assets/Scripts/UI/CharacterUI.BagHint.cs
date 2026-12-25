using UnityEngine;
using UnityEngine.UI;

// 角色页 partial —— 2026-10-31 新增，2026-12-20 改造
// 职责：随身仓库「背包已满」提示标签（静态常驻，不滑动、不闪烁、不拦点击）。
//
// 【2026-12-20 主人拍板】原来这里是一只左右滑动的引导箭头（纯装饰），但角色页背包
// 一页铺完、没有第二页可翻，滑了没有任何反应，且每次进页必弹，反而打扰。
// 现在改成：只有背包真正占满（used >= unlocked）才在面板顶部显示「背包已满」，
// 不满即隐藏。不挂 Button、不接手势、raycastTarget=false，绝不影响格子点击。
public partial class CharacterUI
{
    GameObject _bagFullHintGo;

    /// <summary>每次进角色页重置（EnsureBagAlwaysOpen 调）：先把满格提示收掉，再由 RefreshBag 按当前状态决定是否亮。</summary>
    void ResetBagFullHint()
    {
        if (_bagFullHintGo != null && _bagFullHintGo.activeSelf)
            _bagFullHintGo.SetActive(false);
    }

    /// <summary>
    /// RefreshBag 里调：背包占满（已用 ≥ 可用格数）就常驻显示「背包已满」，否则隐藏。
    /// 不做一次性播放、不做动画——满格是持续状态，提示也常驻；每次刷新都按最新 used/unlocked 重判。
    /// </summary>
    void UpdateBagFullHint(int used, int unlocked)
    {
        if (bagPanelRoot == null) return;

        bool full = unlocked > 0 && used >= unlocked;
        if (!full)
        {
            if (_bagFullHintGo != null && _bagFullHintGo.activeSelf)
                _bagFullHintGo.SetActive(false);
            return;
        }

        EnsureBagFullHintNode();
        if (_bagFullHintGo == null) return;
        if (!_bagFullHintGo.activeSelf)
        {
            _bagFullHintGo.SetActive(true);
            _bagFullHintGo.transform.SetAsLastSibling();   // 压在格子上层，别被图标盖住
        }
    }

    /// <summary>建提示节点（只建一次）。纯装饰：无 Button、不拦射线。</summary>
    void EnsureBagFullHintNode()
    {
        if (_bagFullHintGo != null || bagPanelRoot == null) return;

        var img = CreateImg(bagPanelRoot, "BagFullHint", new Color(0.35f, 0.12f, 0.10f, 0.88f));
        var rt = img.rectTransform;
        // 面板顶部空白区（2026-12-25：面板 715×476，GridContainer 顶边在面板局部 y≈411），贴顶居中不盖格子
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(220f, 46f);
        rt.anchoredPosition = new Vector2(0f, -6f);
        img.raycastTarget = false;             // 铁律：提示不抢点击

        var txt = CreateTxt(img.transform, "Label", "背包已满", 26, new Color(1f, 0.72f, 0.55f, 1f));
        Stretch(txt.rectTransform);

        _bagFullHintGo = img.gameObject;
        _bagFullHintGo.SetActive(false);
    }
}
