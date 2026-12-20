using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主界面「城镇入口 · 大地图」入口（2026-11-22 主人拍板：入口从关卡界面搬到主界面）。
/// 照 <see cref="MiniGameHubEntryUI"/> 套路：运行时克隆 DailyLoginButton 落到右列列尾，
/// 不改预制体（铁律 3：UI 运行时补节点）。点击唯一出口 = SlgKingdomUI.Show()（天空王国城堡地图 → 城门 → 大地图）。
/// 【解锁】门槛 = 第 1 章第 10 关通关（SlgSystem.IsUnlocked 单一真源，未达标整颗隐藏）。
/// 【图】按路径加载（56 字符 guid 不进引用链），取不到直接 LogError，不兜底。
/// </summary>
public static class SlgTownEntryUI
{
    /// <summary>
    /// 入口总开关（2026-11-22 主人拍板：主界面入口先隐藏）。
    /// 当前为 false —— 本体逻辑全部保留，置 true 即恢复（同 MiniGameEntryUI.EntryEnabled 模式）。
    /// </summary>
    public const bool EntryEnabled = false;

    /// <summary>运行时生成的入口节点名（RightBar 下，与每日登录同父）。</summary>
    public const string NodeName = "SlgMapButton";

    /// <summary>列内标准格距（与 RunEntryUI / ArenaEntryUI / DiamondAdEntryUI 同档）。</summary>
    const float OffsetY = -140f;

    /// <summary>入口图标（玩家主城城堡图，主人 2026-11-22「加原来那个城堡的icon」；按路径加载）。</summary>
    const string IconPath = SlgDefs.EntryIconPath;

    /// <summary>入口文字（克隆来的 Label 按 2~4 字排的，3 字允许溢出宽度防换行）。</summary>
    const string LabelText = "大地图";

    /// <summary>在右列补「大地图」入口。可重复调用（已有则只重新接线 + 重算位置，不重建）。</summary>
    public static void EnsureInGuildHall(Button dailyLoginButton)
    {
        if (!EntryEnabled) return;   // 先隐藏：不生成、不接线（同 MiniGameEntryUI 模式）

        if (dailyLoginButton == null)
        {
            Debug.LogError("[SlgTownEntry] 每日登录按钮为空，无法定位右列，入口未生成");
            return;
        }
        var parent = dailyLoginButton.transform.parent;
        if (parent == null)
        {
            Debug.LogError("[SlgTownEntry] 每日登录按钮没有父节点，入口未生成");
            return;
        }

        // 解锁判断单一真源 = SlgSystem.IsUnlocked（与 SlgKingdomUI / SlgMapUI 同一处）。
        // 每次主界面打开都会走到这里（GuildHallUI.WireHallClicks），达标后自动重新点亮。
        if (!SlgSystem.IsUnlocked())
        {
            var hiddenClone = parent.Find(NodeName);
            if (hiddenClone != null) hiddenClone.gameObject.SetActive(false);
            GuildHallUI.Instance?.FitRightBarBgToButtons();   // 藏按钮后半透黑底跟着缩短
            return;
        }

        var exist = parent.Find(NodeName);
        if (exist != null)
        {
            exist.gameObject.SetActive(true);
            PlaceAtColumnBottom(exist as RectTransform, dailyLoginButton, parent);
            Wire(exist.GetComponent<Button>());
            GuildHallUI.Instance?.FitRightBarBgToButtons();   // 列内按钮数可能变了（前序入口显隐），黑底跟着对
            return;
        }

        var go = Object.Instantiate(dailyLoginButton.gameObject, parent);
        go.name = NodeName;
        go.SetActive(true);

        // 克隆会带走每日登录的子节点（红点等）。入口只需要 Icon + Label，其余一律清掉。
        for (int i = go.transform.childCount - 1; i >= 0; i--)
        {
            var child = go.transform.GetChild(i);
            if (child.name != "Icon" && child.name != "Name")
                Object.Destroy(child.gameObject);
        }

        PlaceAtColumnBottom(go.GetComponent<RectTransform>(), dailyLoginButton, parent);
        ApplyIcon(go.transform);
        ApplyLabel(go.transform);
        Wire(go.GetComponent<Button>());

        // 黑底按「现在列里有几颗按钮」重新拉长（跟随既有排版，不换图不换宽）
        GuildHallUI.Instance?.FitRightBarBgToButtons();
    }

    /// <summary>
    /// 摆到列尾：x 跟每日登录一致，y = 列内所有可见按钮里最低的那个再下移一格。
    /// 只认带 Button 的节点（bg / 装饰节点没有 Button，不会被算进去）。
    /// </summary>
    static void PlaceAtColumnBottom(RectTransform rt, Button dailyLoginButton, Transform parent)
    {
        if (rt == null) return;
        var src = dailyLoginButton.GetComponent<RectTransform>();
        if (src == null) return;

        float lowestY = src.anchoredPosition.y;
        for (int i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child == rt || !child.gameObject.activeSelf) continue;
            if (child.GetComponent<Button>() == null) continue;   // bg / 装饰跳过
            var crt = child as RectTransform;
            if (crt == null) continue;
            if (crt.anchoredPosition.y < lowestY) lowestY = crt.anchoredPosition.y;
        }

        rt.anchorMin = src.anchorMin;
        rt.anchorMax = src.anchorMax;
        rt.pivot = src.pivot;
        rt.sizeDelta = src.sizeDelta;
        rt.anchoredPosition = new Vector2(src.anchoredPosition.x, lowestY + OffsetY);
    }

    static void ApplyIcon(Transform root)
    {
        var iconNode = root.Find("Icon");
        if (iconNode == null)
        {
            Debug.LogError("[SlgTownEntry] 克隆体里没有 Icon 节点，入口图标没处放");
            return;
        }
        var img = iconNode.GetComponent<Image>();
        if (img == null) return;
        var sp = Resources.Load<Sprite>(IconPath);
        if (sp == null)
            Debug.LogError("[SlgTownEntry] 入口图标加载失败，Resources 路径：" + IconPath);
        else
        {
            img.sprite = sp;
            img.preserveAspect = true;   // 城堡图进槽位不拉伸
        }
    }

    static void ApplyLabel(Transform root)
    {
        var labelNode = root.Find("Name");
        if (labelNode == null)
        {
            Debug.LogError("[SlgTownEntry] 克隆体里没有 Name 节点，入口文字没处放");
            return;
        }
        var txt = labelNode.GetComponent<Text>();
        if (txt != null)
        {
            txt.text = LabelText;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;   // 3 字防换行（同 ArenaEntryUI）
        }
    }

    static void Wire(Button btn)
    {
        if (btn == null)
        {
            Debug.LogError("[SlgTownEntry] 入口按钮上没有 Button 组件，点了也没反应");
            return;
        }
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(SlgKingdomUI.Show);   // 点击唯一出口：天空王国城堡地图 → 城门 → 大地图
    }
}
