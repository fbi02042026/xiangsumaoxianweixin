using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主界面左列「史莱姆农场」常驻入口（2026-12-16 主人拍板）。
/// 照 <see cref="LicenceEntryUI"/> 同款形态：运行时克隆 DailyLoginButton 落到 LeftBar，
/// 排到列尾，不改任何预制体（AGENTS.md §4 最小增量）。
/// <para>点击唯一出口 = <see cref="SlimeFarmDrawUI.Show"/>。</para>
/// <para>图标 = 主人提供的像素风魔法宝箱图（Resources/UI/史莱姆农场/抽奖入口图标）；缺图只 LogError 不造图。</para>
/// </summary>
public static class SlimeFarmEntryUI
{
    public const string NodeName = "SlimeFarmButton";
    const string LabelText = "史莱姆农场";
    const string BgSpritePath = "UI/Art/Tavern/酒馆_0004_图层-3";
    const float OffsetY = -140f;
    const float FallbackBaseY = -173f;

    const float StripWidth = 130f;
    const float StripHeight = 111f;
    const float StripCenterY = 0f;

    /// <summary>可重复调用：已有则只重排 / 重接线，不重建。</summary>
    public static void EnsureInGuildHall(Button dailyLoginButton)
    {
        if (dailyLoginButton == null)
        {
            Debug.LogError("[SlimeFarmEntry] 每日登录按钮为空，取不到入口模板");
            return;
        }
        var hall = GuildHallUI.Instance;
        if (hall == null)
        {
            Debug.LogError("[SlimeFarmEntry] 主界面实例为空，入口未生成");
            return;
        }
        var leftBar = hall.transform.Find("LeftBar");
        if (leftBar == null)
        {
            Debug.LogError("[SlimeFarmEntry] 主界面缺 LeftBar 节点，入口未生成");
            return;
        }

        // 【2026-12-23 主人拍板「史莱姆农场后面才开，怎么引导完就有了」】
        // 门槛收口到 FeatureUnlock.SlimeFarmOpen（通关全局第 5 关），照 ArenaEntryUI 同款：
        // 未达标整颗隐藏、不接线；每次主界面打开都走到这里，达标后自动点亮。
        if (!FeatureUnlock.SlimeFarmOpen(SaveSystem.Instance?.Data))
        {
            var hidden = leftBar.Find(NodeName);
            if (hidden != null) hidden.gameObject.SetActive(false);
            return;
        }

        var exist = leftBar.Find(NodeName);
        if (exist != null)
        {
            exist.gameObject.SetActive(true);
            // 【2026-12-28 主人「以预制体效果为准，不要再覆盖」】
            // 不再 PlaceAtColumnBottom 重排、不再 EnsureBackplate（现由 LeftBar 整列 bg 承担）；
            // 位置/尺寸/preserveAspect/overflow 一律不动，只补图标/文字内容（走 Resources 路径）。
            ApplyIcon(exist, touchPreserveAspect: false);
            ApplyLabel(exist, touchOverflow: false);
            Wire(exist.GetComponent<Button>());
            return;
        }

        var go = Object.Instantiate(dailyLoginButton.gameObject, leftBar);
        go.name = NodeName;
        go.SetActive(true);
        // 只保留 Icon / Name / Bg，其余（红点等）清掉
        for (int i = go.transform.childCount - 1; i >= 0; i--)
        {
            var child = go.transform.GetChild(i);
            if (child.name != "Icon" && child.name != "Name" && child.name != "Bg")
                Object.Destroy(child.gameObject);
        }
        PlaceAtColumnBottom(go.GetComponent<RectTransform>(), leftBar);
        EnsureBackplate(go.transform);
        ApplyIcon(go.transform);
        ApplyLabel(go.transform);
        Wire(go.GetComponent<Button>());
    }

    static void PlaceAtColumnBottom(RectTransform rt, Transform parent)
    {
        if (rt == null) return;
        float lowestY = float.NaN, refX = float.NaN;
        for (int i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child == rt || !child.gameObject.activeSelf) continue;
            if (child.GetComponent<Button>() == null) continue;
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
            Debug.LogError("[SlimeFarmEntry] 左列找不到可见入口按钮，退回兜底位置（不静默）");
            lowestY = FallbackBaseY;
            refX = 0f;
        }
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(100f, 60f);
        rt.anchoredPosition = new Vector2(refX, lowestY + OffsetY);
    }

    static void EnsureBackplate(Transform root)
    {
        var t = root.Find("Bg");
        if (t == null)
        {
            var go = new GameObject("Bg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(root, false);
            go.transform.SetAsFirstSibling();
            t = go.transform;
        }
        var rt = (RectTransform)t;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(StripWidth, StripHeight);
        rt.anchoredPosition = new Vector2(0f, StripCenterY);
        rt.localScale = new Vector3(1f, -1f, 1f);
        var img = t.GetComponent<Image>();
        if (img == null) return;
        var sp = Resources.Load<Sprite>(BgSpritePath);
        if (sp == null) Debug.LogError("[SlimeFarmEntry] 半透黑底加载失败：" + BgSpritePath);
        else img.sprite = sp;
        img.type = Image.Type.Sliced;
        img.color = new Color(1f, 1f, 1f, 0.5058824f);
        img.raycastTarget = false;
    }

    static void ApplyIcon(Transform root, bool touchPreserveAspect = true)
    {
        var node = root.Find("Icon");
        if (node == null)
        {
            Debug.LogError("[SlimeFarmEntry] 克隆体里没有 Icon 节点");
            return;
        }
        var img = node.GetComponent<Image>();
        if (img == null) return;
        var sp = Resources.Load<Sprite>(TownDrawDefs.ArtEntryIcon);
        if (sp == null)
            Debug.LogError("[SlimeFarmEntry] 宝箱入口图缺失：Resources/" + TownDrawDefs.ArtEntryIcon);
        else
        {
            img.sprite = sp;
            if (touchPreserveAspect) img.preserveAspect = true;   // 预制体节点不改，以预制体为准
        }
    }

    /// <summary>
    /// 【2026-12-20 修「左侧图标没有名字」】DailyLoginButton 模板里文字节点实际叫 Name（见 GuildHallUI.prefab），
    /// 旧版按 Label 找 → 克隆清理把 Name 删掉 + 这儿 LogError → 名字永远不显示；同 LicenceEntryUI 口径改用 Name。
    /// </summary>
    static void ApplyLabel(Transform root, bool touchOverflow = true)
    {
        var node = root.Find("Name");
        if (node == null)
        {
            Debug.LogError("[SlimeFarmEntry] 克隆体里没有 Name 节点");
            return;
        }
        var txt = node.GetComponent<Text>();
        if (txt != null)
        {
            txt.text = LabelText;
            if (touchOverflow) txt.horizontalOverflow = HorizontalWrapMode.Overflow;   // 预制体节点不改，以预制体为准
        }
    }

    static void Wire(Button btn)
    {
        if (btn == null)
        {
            Debug.LogError("[SlimeFarmEntry] 入口没有 Button 组件");
            return;
        }
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(() => SlimeFarmDrawUI.Show());
    }
}
