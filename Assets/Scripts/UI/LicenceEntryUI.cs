using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主界面左列「执照考核」入口（2026-12-11 主人拍板）：与里程商店同款形态
/// （半透黑底竖条 + 图标 + 文字），运行时克隆 DailyLoginButton 落到 LeftBar，
/// 按项目原来的形式往下排（取列内可见入口最低 y，按固定格距 -140 再下一格），不改任何预制体（铁律 3）。
/// <para>点击单一出口 = <see cref="LicenceUI.Show"/>，与角色页右列入口共用同一弹窗，不做第二份。</para>
/// <para>图标 = 王冠羽笔认证徽章（主人 12-11 给的图），Resources 路径加载，取不到 LogError 不兜底。</para>
/// </summary>
public static class LicenceEntryUI
{
    /// <summary>运行时生成的入口节点名（LeftBar 下）。</summary>
    public const string NodeName = "LicenceButton";

    /// <summary>
    /// 入口图标（王冠羽笔认证徽章，按路径加载）。
    /// 2027-01-01 修：图已在 be91f7af8 由「王冠羽笔认证徽章.png」改名为「执照.png」（内容/guid 未变），
    /// 这里没跟着改导致 Resources.Load 恒空；以现存文件名「执照」为准，别再改回去。
    /// </summary>
    const string IconPath = "UI/执照/执照";

    /// <summary>入口文字（4 字，Label 按溢出排，不换行）。</summary>
    const string LabelText = "执照考核";

    /// <summary>半透黑底：照右列 RightBar/bg 与左列里程商店同一张图、同一个 alpha，不新增美术。</summary>
    const string BgSpritePath = "UI/Art/Tavern/酒馆_0004_图层-3";

    /// <summary>列内标准格距（与右列 RunEntryUI / ArenaEntryUI / MiniGameHubEntryUI 同档）。</summary>
    const float OffsetY = -140f;
    /// <summary>左列没有任何可见入口时的兜底基准 y（里程商店折叠位）。</summary>
    const float FallbackBaseY = -173f;

    // ── 几何：与里程商店入口同款（130 宽竖条 + 100×60 图标槽 + 下方文字），两颗入口视觉一致 ──
    const float StripWidth = 130f;
    const float StripTopPad = 8f;
    const float StripBottomPad = 8f;
    const float IconTopEdge = 30f;
    const float LabelBottomEdge = -65f;
    const float StripHeight = IconTopEdge - LabelBottomEdge + StripTopPad + StripBottomPad;
    const float StripCenterY = (IconTopEdge + StripTopPad + LabelBottomEdge - StripBottomPad) * 0.5f;

    /// <summary>在主界面左列补「执照考核」入口。可重复调用（已有则只重排位置 / 重新接线，不重建）。</summary>
    public static void EnsureInGuildHall(Button dailyLoginButton)
    {
        // 【2026-12-20 主人拍板】广告位未配置前执照功能隐藏（等流量主开通填 adUnitId 后自动恢复，见 LicenceSystem.FeatureOpen）。
        if (!LicenceSystem.FeatureOpen) return;
        if (dailyLoginButton == null)
        {
            Debug.LogError("[LicenceEntry] 每日登录按钮为空，取不到入口模板，执照入口未生成");
            return;
        }
        var hall = GuildHallUI.Instance;
        if (hall == null)
        {
            Debug.LogError("[LicenceEntry] 主界面实例为空，执照入口未生成");
            return;
        }
        var leftBar = hall.transform.Find("LeftBar");
        if (leftBar == null)
        {
            Debug.LogError("[LicenceEntry] 主界面缺 LeftBar 节点，执照入口未生成");
            return;
        }

        var exist = leftBar.Find(NodeName);
        if (exist != null)
        {
            exist.gameObject.SetActive(true);
            // 【2026-12-28 主人「以预制体效果为准，不要再覆盖」】
            // 不再 PlaceAtColumnBottom 重排、不再 EnsureBackplate；
            // 位置/尺寸/preserveAspect/overflow 一律不动，只补图标/文字内容（走 Resources 路径）。
            ApplyIcon(exist, touchPreserveAspect: false);
            ApplyLabel(exist, touchOverflow: false);
            Wire(exist.GetComponent<Button>());
            BindRedDot(exist);
            return;
        }

        var go = Object.Instantiate(dailyLoginButton.gameObject, leftBar);
        go.name = NodeName;
        go.SetActive(true);

        // 克隆会带走每日登录的子节点（红点等）。入口只需要 Icon + Label，其余一律清掉。
        for (int i = go.transform.childCount - 1; i >= 0; i--)
        {
            var child = go.transform.GetChild(i);
            if (child.name != "Icon" && child.name != "Name")
                Object.Destroy(child.gameObject);
        }

        PlaceAtColumnBottom(go.GetComponent<RectTransform>(), leftBar);
        EnsureBackplate(go.transform);
        ApplyIcon(go.transform);
        ApplyLabel(go.transform);
        Wire(go.GetComponent<Button>());
        BindRedDot(go.transform);
    }

    /// <summary>【2027-01-01】「通过未领」红点：挂在入口图标右上角（键 = RedDot.Licence，判定在 LicenceSystem.HasPendingReward）。</summary>
    static void BindRedDot(Transform root)
    {
        if (root == null) return;
        var icon = root.Find("Icon");
        RedDot.Bind(icon != null ? icon : root, RedDot.Licence);
    }

    /// <summary>
    /// 摆到列尾：x 跟列内最低那颗可见入口一致（天然对齐里程商店那条竖条），
    /// y = 列内可见入口里最低的 anchoredPosition.y 再下移一格（-140）。
    /// 与右列 <c>RunEntryUI.PlaceAtColumnBottom</c> 同款写法，只认带 Button 的节点（Bg / 装饰跳过）。
    /// </summary>
    static void PlaceAtColumnBottom(RectTransform rt, Transform parent)
    {
        if (rt == null) return;

        float lowestY = float.NaN;
        float refX = float.NaN;
        for (int i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child == rt || !child.gameObject.activeSelf) continue;
            if (child.GetComponent<Button>() == null) continue;   // bg / 装饰跳过
            var crt = child as RectTransform;
            if (crt == null) continue;
            if (float.IsNaN(lowestY) || crt.anchoredPosition.y < lowestY)
            {
                lowestY = crt.anchoredPosition.y;
                refX = crt.anchoredPosition.x;
            }
        }
        if (float.IsNaN(lowestY))
        {
            Debug.LogError("[LicenceEntry] 左列找不到任何可见入口按钮，执照入口退回兜底位置（不静默）");
            lowestY = FallbackBaseY;
            refX = 0f;
        }

        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(100f, 60f);
        rt.anchoredPosition = new Vector2(refX, lowestY + OffsetY);
    }

    /// <summary>给入口垫同款半透竖条，垫在 Icon / Label 之下（SetAsFirstSibling），不抢点击。每次调用重算几何（幂等）。</summary>
    static void EnsureBackplate(Transform root)
    {
        const string bgName = "Bg";
        var t = root.Find(bgName);
        if (t == null)
        {
            var go = new GameObject(bgName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(root, false);
            go.transform.SetAsFirstSibling();
            t = go.transform;
        }
        var bgRt = (RectTransform)t;
        bgRt.anchorMin = bgRt.anchorMax = new Vector2(0.5f, 0.5f);
        bgRt.pivot = new Vector2(0.5f, 0.5f);
        bgRt.sizeDelta = new Vector2(StripWidth, StripHeight);
        bgRt.anchoredPosition = new Vector2(0f, StripCenterY);
        bgRt.localScale = new Vector3(1f, -1f, 1f);   // 照 RightBar/bg：图上下翻

        var img = t.GetComponent<Image>();
        if (img == null) return;
        var sp = Resources.Load<Sprite>(BgSpritePath);
        if (sp == null)
            Debug.LogError("[LicenceEntry] 半透黑底加载失败，Resources 路径：" + BgSpritePath);
        else
            img.sprite = sp;
        img.type = Image.Type.Sliced;
        img.color = new Color(1f, 1f, 1f, 0.5058824f);   // 与右列 / 里程商店同一个 alpha
        img.raycastTarget = false;
    }

    static void ApplyIcon(Transform root, bool touchPreserveAspect = true)
    {
        var iconNode = root.Find("Icon");
        if (iconNode == null)
        {
            Debug.LogError("[LicenceEntry] 克隆体里没有 Icon 节点，执照图标没处放");
            return;
        }
        var img = iconNode.GetComponent<Image>();
        if (img == null) return;
        var sp = Resources.Load<Sprite>(IconPath);
        if (sp == null)
            Debug.LogError("[LicenceEntry] 执照图标加载失败，Resources 路径：" + IconPath);
        else
        {
            img.sprite = sp;
            if (touchPreserveAspect) img.preserveAspect = true;   // 方图进 100×60 槽位按比例居中，不拉伸（预制体节点不改）
        }
    }

    static void ApplyLabel(Transform root, bool touchOverflow = true)
    {
        var labelNode = root.Find("Name");
        if (labelNode == null)
        {
            Debug.LogError("[LicenceEntry] 克隆体里没有 Name 节点，入口文字没处放");
            return;
        }
        var txt = labelNode.GetComponent<Text>();
        if (txt != null)
        {
            txt.text = LabelText;
            if (touchOverflow) txt.horizontalOverflow = HorizontalWrapMode.Overflow;   // 4 字防换行（预制体节点不改）
        }
    }

    static void Wire(Button btn)
    {
        if (btn == null)
        {
            Debug.LogError("[LicenceEntry] 入口按钮上没有 Button 组件，点了也没反应");
            return;
        }
        btn.onClick.RemoveAllListeners();
        // LicenceUI.Show() 有返回值（失败返回 null），不能当 UnityAction 直接传，包一层。
        btn.onClick.AddListener(() => LicenceUI.Show());   // 点击唯一出口：执照考核弹窗
    }
}
