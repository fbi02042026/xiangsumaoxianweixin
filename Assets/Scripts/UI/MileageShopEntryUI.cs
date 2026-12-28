using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主界面左列「里程商店」入口（2026-11-29 主人拍板：多加一个入口，主界面方便点击查看）。
/// 照 <see cref="MiniGameHubEntryUI"/> 套路：运行时克隆 DailyLoginButton 落到左列 LeftBar，不改预制体（铁律 3）。
/// 点击出口 = 已在冒险日志页就直接弹商店；不在则切页并挂 RequestShopOnNextShow，
/// 由日志页 ShowPage 末尾**同帧**弹商店（2026-11-29 主人报「先闪日志页」后改，原 2 帧协程已删）。
/// 【图】主界面专用商店图标（Main/商店图标），按路径加载；冒险日志侧栏 Emblem 仍走预制体，互不影响。
/// </summary>
public static class MileageShopEntryUI
{
    /// <summary>运行时生成的入口节点名（LeftBar 下）。</summary>
    public const string NodeName = "MileageShopButton";

    /// <summary>
    /// 入口图标（2026-12-20 主人拍板「主界面商店换图标，冒险日志里那个不变」）：
    /// 用 Main/商店图标.png 替换原里程商店徽记图；冒险日志侧栏 Emblem 仍走预制体，不受此影响。
    /// 按路径加载，preserveAspect 保持比例不拉伸。
    /// </summary>
    const string IconPath = "UI/Art/Main/商店图标";

    /// <summary>入口文字。</summary>
    const string LabelText = "里程商店";

    /// <summary>入口半透黑底：照右列 RightBar/bg 同一张图、同一个 alpha，不新增美术资源。</summary>
    const string BgSpritePath = "UI/Art/Tavern/酒馆_0004_图层-3";

    /// <summary>
    /// 底板形态（2026-11-29 主人「直接把右边那个形式复制过来，然后对齐到左边」）：
    /// 直接照右列 <c>RightBar/bg</c> —— 同图、同 alpha、同宽 130 的一条竖条；右列的条贴屏幕右缘，
    /// 这里镜像过来贴屏幕左缘，图标+文字居中在条上（与右列同比例）。
    /// 右列实测：bg 尺寸 130×400、pivot(1,0)、scale.y=-1、color.a=0.5058824、按钮 x=-60（条内居中）。
    /// 竖向范围：图标顶(+30) 到文字底(-65)，上下各留 8。
    /// ⚠️ 根节点 100×100，图标+文字仍需竖条单独算高 → 竖条绝不能按根矩形拉伸。
    /// </summary>
    const float StripWidth = 130f;          // = RightBar/bg 的 m_SizeDelta.x
    const float StripTopPad = 8f;
    const float StripBottomPad = 8f;
    const float IconTopEdge = 50f;          // 100×100 图标铺满根矩形 → 顶边 +50
    const float LabelBottomEdge = -65f;     // Label 锚根节点底边再 -23、高 24 → 底边 -65
    const float StripHeight = IconTopEdge - LabelBottomEdge + StripTopPad + StripBottomPad;
    const float StripCenterY = (IconTopEdge + StripTopPad + LabelBottomEdge - StripBottomPad) * 0.5f;

    /// <summary>
    /// 入口横向位置（LeftBar 局部）：100 宽的图标在 130 宽的左缘竖条上居中（左右各留 15），
    /// 与右列「72 宽按钮居中在 130 宽条上」同比例镜像。LeftBar 中心距屏幕左缘 50 → 15 = 65 - 50。
    /// </summary>
    const float EntryX = 15f;

    /// <summary>
    /// 入口视觉体从中心到**顶边**的距离：竖条顶 = 中心 + StripCenterY + StripHeight/2 = +58（图标顶 +50）。
    /// 排位时必须按这个算，不能按图标半高 50 —— 否则竖条上探的那 8 会把 12 的呼吸位吃掉，看着像压着任务条。
    /// </summary>
    const float EntryTopExtent = StripCenterY + StripHeight * 0.5f;
    /// <summary>与任务栏黑底（panl/Dim）底边的呼吸间距。</summary>
    const float EntryGap = 12f;
    /// <summary>任务栏折叠（黑底隐藏）时的兜底 y：prefab 三行 + 黑底底边下方。</summary>
    const float FallbackEntryY = -173f;

    /// <summary>在主界面左列补「里程商店」入口。可重复调用（已有则只重新接线，不重建）。</summary>
    public static void EnsureInGuildHall(Button dailyLoginButton)
    {
        if (dailyLoginButton == null)
        {
            Debug.LogError("[MileageShopEntry] 每日登录按钮为空，取不到按钮模板，里程商店入口未生成");
            return;
        }
        var hall = GuildHallUI.Instance;
        if (hall == null)
        {
            Debug.LogError("[MileageShopEntry] 主界面实例为空，里程商店入口未生成");
            return;
        }
        var leftBar = hall.transform.Find("LeftBar");
        if (leftBar == null)
        {
            Debug.LogError("[MileageShopEntry] 主界面缺 LeftBar 节点，里程商店入口未生成");
            return;
        }

        var exist = leftBar.Find(NodeName);
        if (exist != null)
        {
            exist.gameObject.SetActive(true);
            // 【2026-12-28 主人「以预制体效果为准，不要再覆盖」】
            // 不再调 EnsureBackplate（会在节点下新建/重算 Bg，覆盖预制体排版——现由 LeftBar 整列 bg 承担）；
            // 位置/尺寸/preserveAspect/overflow 一律不动，只补图标/文字内容（走 Resources 路径，不依赖 prefab sprite 引用）。
            ApplyIcon(exist, touchPreserveAspect: false);
            ApplyLabel(exist, touchOverflow: false);
            Wire(exist.GetComponent<Button>());
            return;
        }

        var go = Object.Instantiate(dailyLoginButton.gameObject, leftBar);
        go.name = NodeName;
        go.SetActive(true);

        // 克隆会带走每日登录的子节点（红点等）。入口只需要 Icon + Name，其余一律清掉。
        for (int i = go.transform.childCount - 1; i >= 0; i--)
        {
            var child = go.transform.GetChild(i);
            if (child.name != "Icon" && child.name != "Name")
                Object.Destroy(child.gameObject);
        }

        // 几何：商店图标 100×100 方图（2026-12-27 从 200×200 缩齐每日登录图标源分辨率，
        // 使 UI_IconWhiteOutline 材质按 100/纹理宽 归一化的描边两边同粗），preserveAspect 下铺满 100×100 槽位 → 根节点给 100×100（与右列同尺寸）。
        // 【2026-11-29 主人反馈「任务条和里程商店重叠」】不再落 LeftBar 中心（那正是日常行的位置），
        // 改为贴任务栏黑底（panl/Dim）底边下方；黑底折叠时退回 prefab 基准位。
        // 【2026-11-29 二次】x 从 0 挪到 EntryX：让图标在左缘那条 130 宽的半透竖条上居中（与右列同比例）。
        var rt = go.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(100f, 100f);
            rt.anchoredPosition = new Vector2(EntryX, EntryYBelowQuestBar(leftBar));
        }

        EnsureBackplate(go.transform);
        ApplyIcon(go.transform);
        ApplyLabel(go.transform);
        Wire(go.GetComponent<Button>());
    }

    /// <summary>
    /// 入口中心 y（LeftBar 局部，pivot 0.5）：量出任务栏整块的**最低底边**，再往下让出竖条顶到中心的
    /// <see cref="EntryTopExtent"/> + 呼吸 <see cref="EntryGap"/>。
    /// 用世界四角而不是 anchoredPosition，自动吃掉 LeftBar 偏移 / 安全区 / 画布缩放 / 行高变化。
    /// 🔴 2026-11-29 主人「左边的位置注意不要和任务条重叠」：
    ///  ① 不再只量 <c>panl/Dim</c>：目前最低的可见底边就是 Dim（282.5×300、pivot 居中、pos(0,10) → LeftBar 局部 -103），
    ///     但「日常/主线/支线/折叠」各行高度随支线显隐变化，只量一条会在行变高时被压；改成遍历任务栏子树取最低底边。
    ///     遍历时只认**画得出东西**的节点（见 <see cref="RendersSomething"/>）：每行那个 120×171 的「前往」
    ///     点击热区底边到 -143.7、比黑底还低 40，但 sprite 引用已断、画不出像素，不能让它白占位。
    ///  ② 让位按竖条顶（+38）算，不能按图标半高（+30），否则竖条上探的 8 会吃掉呼吸位。
    ///  ③ 兜底 -173 比 Dim 底（-103）低 70 → 竖条顶 -135，离任务栏 32 的空隙；面板长高时 want 会更低、自动跟随。
    /// 折叠时黑底整块隐藏 → 退回 prefab 基准位，入口不会跟着折叠按钮跑到屏幕左边缘。
    /// </summary>
    static float EntryYBelowQuestBar(Transform leftBar)
    {
        var host = leftBar as RectTransform;
        var quest = leftBar.Find("任务栏");
        if (host == null || quest == null || !quest.gameObject.activeInHierarchy) return FallbackEntryY;

        var corners = new Vector3[4];
        bool any = false;
        float lowest = 0f;   // LeftBar 局部 y（最低底边）
        foreach (var rt in quest.GetComponentsInChildren<RectTransform>(false))
        {
            if (rt == null || !RendersSomething(rt)) continue;
            rt.GetWorldCorners(corners);   // 0=左下 1=左上 2=右上 3=右下
            float worldBottom = Mathf.Min(corners[0].y, Mathf.Min(corners[1].y, Mathf.Min(corners[2].y, corners[3].y)));
            float worldMidX = (corners[0].x + corners[2].x) * 0.5f;
            // z 用该节点顶点自身的平面（摄像机模式下画布 z≠0，硬写 0 会把 y 换算歪）
            float bottom = host.InverseTransformPoint(new Vector3(worldMidX, worldBottom, corners[0].z)).y;
            if (float.IsNaN(bottom)) continue;
            if (!any || bottom < lowest)
            {
                lowest = bottom;
                any = true;
            }
        }
        if (!any) return FallbackEntryY;

        float want = lowest - EntryTopExtent - EntryGap;
        // 首帧画布未量准时世界四角可能是离谱值；只在合理区间内采信，否则退回 prefab 基准。
        // 同时保证只往更下方取，绝不比基准更靠上（不压任务栏）。
        return (float.IsNaN(want) || want < -600f || want > FallbackEntryY)
            ? FallbackEntryY
            : want;
    }

    /// <summary>
    /// 这个节点是否「画得出东西」：有 sprite 的 Image，或有文字的 Text，且 alpha &gt; 0。
    /// 为什么需要：任务栏每行都挂着一个 120×171 的「前往」点击区，比行高得多、底边比黑底还低 40（≈ -143.7，
    /// 黑底 Dim 是 -103），但它只是点选热区（sprite 引用 guid 6bd94d… 在工程里已断，画不出像素）。
    /// 按矩形一律参与会让入口白让 40 的空位，所以纯点击区不算视觉占位。
    /// </summary>
    static bool RendersSomething(RectTransform rt)
    {
        var img = rt.GetComponent<Image>();
        if (img != null && img.enabled && img.sprite != null && img.color.a > 0.01f) return true;
        var txt = rt.GetComponent<Text>();
        if (txt != null && txt.enabled && !string.IsNullOrEmpty(txt.text) && txt.color.a > 0.01f) return true;
        return false;
    }

    /// <summary>
    /// 【2026-11-29 主人「左侧应该和右侧模式一样有个半透黑底」】给入口垫一条半透竖条，
    /// 与右列 <c>RightBar/bg</c> 同图、同 alpha、同宽 130（按路径加载，56 字符 guid 不进引用链）。
    /// 垫在 Icon/Label 之下（SetAsFirstSibling），不抢点击。
    /// 🔴 2026-11-29 二次修正：上一版把底板全拉伸到根节点 → 底板 = 100×60，与图标同尺寸，
    /// 被 89% 不透明的图标整块盖住、且够不到根矩形下方的文字，肉眼等于没有底。
    /// 现在照右列形态：固定 130 宽、竖向罩住「图标 + 文字」，左缘贴屏幕左缘（右列是右缘贴右缘），
    /// 每次调用都重写几何（幂等），节点复用时也能纠正。
    /// </summary>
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
        // 几何每次重算：不读根节点矩形（根节点 100×100，装不下图标 + 文字）
        var bgRt = (RectTransform)t;
        bgRt.anchorMin = bgRt.anchorMax = new Vector2(0.5f, 0.5f);
        bgRt.pivot = new Vector2(0.5f, 0.5f);
        bgRt.sizeDelta = new Vector2(StripWidth, StripHeight);
        bgRt.anchoredPosition = new Vector2(StripCenterX(root), StripCenterY);
        bgRt.localScale = new Vector3(1f, -1f, 1f);   // 照 RightBar/bg：预制体里 y 也是 -1（图是上下翻的）

        var img = t.GetComponent<Image>();
        if (img == null) return;
        var sp = Resources.Load<Sprite>(BgSpritePath);
        if (sp == null)
            Debug.LogError("[MileageShopEntry] 半透黑底加载失败，Resources 路径：" + BgSpritePath);
        else
            img.sprite = sp;
        img.type = Image.Type.Sliced;    // 照 RightBar/bg（m_Type:1）：该图 spriteBorder 左右各 219/233，靠九宫格拉伸
        img.color = new Color(1f, 1f, 1f, 0.5058824f);   // 与 RightBar/bg 同一个 alpha
        img.raycastTarget = false;
    }

    /// <summary>
    /// 竖条中心 x（入口局部）：让 130 宽的条左缘正好贴屏幕左缘 —— 右列是 bg 右缘贴屏幕右缘（pivot x=1 + 中心在屏幕右缘）。
    /// 屏幕左缘优先取**根 Canvas** 的世界四角（Canvas 矩形就是屏幕，自动吃掉安全区 / 画布缩放 / 分辨率）；
    /// 大厅根节点是 0×0 的运行时铺满容器（GuildHallUI.prefab 根 anchor/sizeDelta 全 0），只在拿不到 Canvas 时兜底。
    /// 都拿不到就退回 0（条居中在入口上），不硬算。
    /// </summary>
    static float StripCenterX(Transform root)
    {
        var host = root as RectTransform;
        if (host == null) return 0f;

        var canvas = root.GetComponentInParent<Canvas>();
        var screenRt = canvas != null ? canvas.rootCanvas.transform as RectTransform : null;
        if (screenRt == null && GuildHallUI.Instance != null)
            screenRt = GuildHallUI.Instance.transform as RectTransform;
        if (screenRt == null) return 0f;

        var c = new Vector3[4];
        screenRt.GetWorldCorners(c);   // 0=左下 1=左上 2=右上 3=右下
        float worldLeft = Mathf.Min(c[0].x, Mathf.Min(c[1].x, Mathf.Min(c[2].x, c[3].x)));
        // y/z 只在同一平面内做换算，取左下角即可（不旋转/不缩放，x 不受 y 影响）
        float leftLocal = host.InverseTransformPoint(new Vector3(worldLeft, c[0].y, c[0].z)).x;
        bool sane = !float.IsNaN(leftLocal) && leftLocal > -600f && leftLocal <= 0f;
        return sane ? leftLocal + StripWidth * 0.5f : 0f;
    }

    static void ApplyIcon(Transform root, bool touchPreserveAspect = true)
    {
        var iconNode = root.Find("Icon");
        if (iconNode == null)
        {
            Debug.LogError("[MileageShopEntry] 克隆体里没有 Icon 节点，入口图标没处放");
            return;
        }
        var img = iconNode.GetComponent<Image>();
        if (img == null) return;
        var sp = Resources.Load<Sprite>(IconPath);
        if (sp == null)
            Debug.LogError("[MileageShopEntry] 入口图标加载失败，Resources 路径：" + IconPath);
        else
        {
            img.sprite = sp;
            if (touchPreserveAspect) img.preserveAspect = true;   // 方图进槽位不拉伸（预制体节点不改，以预制体为准）
        }
    }

    /// <summary>
    /// 【2026-12-20 修「左侧图标没有名字」】DailyLoginButton 模板里文字节点实际叫 Name（见 GuildHallUI.prefab），
    /// 旧版按 Label 找 → 克隆清理把 Name 删掉 + 这儿 LogError → 名字永远不显示；同 LicenceEntryUI 口径改用 Name。
    /// </summary>
    static void ApplyLabel(Transform root, bool touchOverflow = true)
    {
        var labelNode = root.Find("Name");
        if (labelNode == null)
        {
            Debug.LogError("[MileageShopEntry] 克隆体里没有 Name 节点，入口文字没处放");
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
            Debug.LogError("[MileageShopEntry] 入口按钮上没有 Button 组件，点了也没反应");
            return;
        }
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(OpenMileageShopFromMain);
    }

    /// <summary>
    /// 点击出口：切到冒险日志（商店面板宿主）并**同帧**弹出商店。
    /// 【2026-11-29 主人报「第一次点商店先出现日志界面再自动进商店」】原实现等 2 帧才弹，
    /// 玩家能看见日志页闪一下；现改为「ShowPage 末尾消费待办标记」，页面与商店同一帧出现。
    /// </summary>
    static void OpenMileageShopFromMain()
    {
        var hub = TownHubController.Instance;
        if (hub == null)
        {
            Debug.LogError("[MileageShopEntry] TownHubController 实例为空，里程商店打不开");
            return;
        }
        // ① 已在日志页：直接弹，不切页（零闪烁）
        var log = AdventureLogUI.Instance;
        if (log != null && log.gameObject.activeInHierarchy)
        {
            log.OpenMileageShop(returnToMainOnClose: true);
            return;
        }
        // ② 切页（第二次以后是下一帧完成；首次要等罩子一帧）
        hub.OpenAdventureLog();
        log = AdventureLogUI.Instance;
        if (log == null)
        {
            Debug.LogError("[MileageShopEntry] 冒险日志实例为空，里程商店打不开");
            return;
        }
        // ③ 切页已当帧完成：直接弹
        if (log.gameObject.activeInHierarchy)
        {
            log.OpenMileageShop(returnToMainOnClose: true);
            return;
        }
        // ④ 还在等 ShowPage：挂待办，ShowPage 末尾同帧弹商店（不闪日志页）
        log.RequestShopOnNextShow();
    }
}
