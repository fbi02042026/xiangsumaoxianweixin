using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// GuildHallUI 右列按钮与黑底（2026-12-29 从 GuildHallUI.cs 纯位移拆出，内容原样未改）。
/// 每日登录按钮显隐、右列黑底还原与按按钮拉长。
/// </summary>
public partial class GuildHallUI
{
    /// <summary>每日登录按钮：使用主界面预制体右列的 DailyLoginButton 节点（不运行时生成）。点击打开每日登录面板。</summary>
    void EnsureDailyLoginButton()
    {
        if (dailyLoginButton == null)
        {
            Debug.LogError("[GuildHall] 未找到每日登录按钮节点 DailyLoginButton（应在主界面预制体右列）");
            return;
        }
        dailyLoginButton.onClick.RemoveAllListeners();
        dailyLoginButton.onClick.AddListener(() => DailyLoginUI.Show());
        // 位置/显隐不在这里做：2026-12-28 起入口常显在原位，未解锁点击提示见 DailyLoginUI.Show。
    }

    /// <summary>
    /// 【2026-12-28 主人拍板「把位置按以前的位置恢复 功能可以按关卡开放」】
    /// 隐藏 + 右列补位整段停用：每日登录入口常显在原位，功能仍按关卡开放
    ///（点击 → DailyLoginUI.Show → DailyLoginSystem.IsUnlocked 拦截并弹提示）。
    /// 置 EnableDailyLoginHideWhenLocked=true 即恢复 12-27「未开启不显示、下方上移补位」行为。
    /// </summary>
    const bool EnableDailyLoginHideWhenLocked = false;

    /// <summary>
    /// 【2026-12-27 主人「主界面的每日登录如果没有开启的话就不要显示」】
    /// 每日登录未开启（<see cref="DailyLoginSystem.IsUnlocked"/> 为 false，= 未通关第 3 关）时：
    /// 隐藏预制体右列的 DailyLoginButton，并把右列下方可见入口整体上移一格补位（不留空洞）；
    /// 已开启则显示。幂等：隐藏后再调直接跳过（位置已经补过）。
    /// 调用时机必须在全部右列入口（含列尾克隆入口）生成之后、AlignLeftColumnToRightColumn 之前。
    /// </summary>
    void ApplyDailyLoginVisibility()
    {
        if (!EnableDailyLoginHideWhenLocked) return;   // 2026-12-28 位置恢复原样，入口常显
        if (dailyLoginButton == null) return;
        var go = dailyLoginButton.gameObject;
        if (DailyLoginSystem.IsUnlocked)
        {
            if (!go.activeSelf) go.SetActive(true);
            return;
        }
        if (!go.activeSelf) return;   // 已隐藏（防重入）

        var rt = dailyLoginButton.transform as RectTransform;
        var rightBar = dailyLoginButton.transform.parent;
        if (rt == null || rightBar == null)
        {
            go.SetActive(false);
            return;
        }

        Canvas.ForceUpdateCanvases();
        float y0 = rt.anchoredPosition.y;

        // 同列其他可见入口里：上方最近一颗 / 下方最近一颗（右列直接子节点同锚点同轴，只比 anchoredPosition.y）
        bool hasAbove = false, hasBelow = false;
        float aboveY = 0f, belowY = 0f;
        for (int i = 0; i < rightBar.childCount; i++)
        {
            var c = rightBar.GetChild(i);
            if (c == rt || !c.gameObject.activeSelf) continue;
            if (c.GetComponent<Button>() == null) continue;   // bg / 装饰跳过
            var crt = c as RectTransform;
            if (crt == null) continue;
            float y = crt.anchoredPosition.y;
            if (y > y0 + 0.5f)
            {
                if (!hasAbove || y < aboveY) { aboveY = y; hasAbove = true; }
            }
            else if (y < y0 - 0.5f)
            {
                if (!hasBelow || y > belowY) { belowY = y; hasBelow = true; }
            }
        }

        // 补位格距：优先取实际相邻间距（预制体 135 / 各入口 140 同档），取不到退回 140
        float slot;
        if (hasAbove) slot = aboveY - y0;
        else if (hasBelow) slot = y0 - belowY;
        else slot = 140f;
        if (slot <= 1f) slot = 140f;

        // 下方可见入口整体上移一格补位
        for (int i = 0; i < rightBar.childCount; i++)
        {
            var c = rightBar.GetChild(i);
            if (c == rt || !c.gameObject.activeSelf) continue;
            if (c.GetComponent<Button>() == null) continue;
            var crt = c as RectTransform;
            if (crt == null) continue;
            if (crt.anchoredPosition.y < y0 - 0.5f)
                crt.anchoredPosition += new Vector2(0f, slot);
        }

        go.SetActive(false);
        Debug.Log($"[GuildHall] 每日登录未开启（未通关第 3 关）→ 隐藏入口，右列下方入口上移 {slot:0.#}");
    }

    /// <summary>
    /// 右列黑底还原（2026-10-30 主人指令：还原黑底并按两个按钮的长度拉长）。
    /// 图「酒馆_0004_图层-3」的 meta guid 被团结重写为 56 字符标识，prefab 引用断链，
    /// 按 2026-10-23 拍板口径走 Resources 路径加载（同 LoadChestSprite/IslandPaths 模式）。
    /// sprite 引用有效时优先用预制体里的图；【2026-12-20 主人「宽122 高130 z旋转90」】固定写 122×130 + z 旋转 90。
    /// </summary>
    void RestoreRightBarBg()
    {
        var rightBar = dailyLoginButton != null ? dailyLoginButton.transform.parent : null;
        var bgT = rightBar != null ? rightBar.Find("bg") : null;
        if (bgT == null)
        {
            Debug.LogError("[GuildHall] 未找到右列黑底节点 RightBar/bg，黑底还原跳过");
            return;
        }
        var img = bgT.GetComponent<Image>();
        if (img == null)
        {
            Debug.LogError("[GuildHall] RightBar/bg 缺少 Image 组件，黑底还原跳过");
            return;
        }
        // prefab 的 sprite 引用有效就直接用 prefab 的（主人 2026-10-30 指令：以后预制体有了就用预制体里的）；
        // 引用断链时运行时 sprite 为 null，才走路径加载补图
        if (img.sprite == null)
        {
            var sp = Resources.Load<Sprite>("UI/Art/Tavern/酒馆_0004_图层-3");
            if (sp == null)
            {
                Debug.LogError("[GuildHall] 未加载到黑底图 Resources/UI/Art/Tavern/酒馆_0004_图层-3");
                return;
            }
            img.sprite = sp;
        }
        if (EnableRightBarBgForceSpec && bgT is RectTransform rtBg)
        {
            // 【2026-12-20 主人「宽122 高130 z旋转90」】固定规格，不再按按钮数拉长：
            // 宽 122、高 130、z 轴旋转 90ﾰ（预制体原值 130×400 / 旧代码 120.9×270 均作废）。
            rtBg.sizeDelta = new Vector2(122f, 130f);
            rtBg.localRotation = Quaternion.Euler(0f, 0f, 90f);
        }
    }

    /// <summary>
    /// 【2026-12-28 主人「左右两边调好了，以预制体效果为准，不要再覆盖」】
    /// false = 不再把 RightBar/bg 写死成 122×130 + z 旋转 90，尺寸/旋转/位置全以预制体为准（仅 sprite 空时兜底补图）；
    /// 置 true 恢复 12-20 固定规格行为。
    /// </summary>
    const bool EnableRightBarBgForceSpec = false;

    /// <summary>
    /// 【2026-11-02 主人拍板「主界面加个领钻按钮」】右列黑底按「列里实际有几颗可见按钮」拉长。
    /// 【2026-12-20 主人「宽122 高130 z旋转90」起停用】黑底固定 122×130 + z 旋转 90，
    /// 入口数变化不再影响黑底；以下为停用前的历史实现，留档。
    /// 宽度/图/pivot/顶边一律不动，只改高度（底边跟着最低一颗可见按钮走）。
    /// 【2026-11-03 主人报「竞技场隐藏后黑底仍拉长」】三个根因：
    /// ① 旧实现只看 activeSelf —— 父级关闭 / 入口被折叠的按钮仍被算进来；
    /// ② 按钮的锚点是 (0.5,1)、bg 的锚点是 (0.5,0.5)，旧实现直接拿两边 anchoredPosition 当同一套坐标相加，
    ///    天然差 50（RightBar 高 100 的一半），算出来的顶/底都偏；
    /// ③ RestoreRightBarBg 每次把黑底写回 270，且它在 ArenaEntryUI 隐藏按钮之后执行 → 覆盖掉缩回的结果。
    /// 现在：只统计【activeInHierarchy 且实际有高度】的按钮，用世界四角换算到 RightBar 本地坐标取最低底边，
    /// 顶边保持原位（2026-11-01「黑底不要移」），底边 = 最低按钮底边 + <see cref="RightBarBgPadding"/>。
    /// 于是多一颗图标 = 多「它的实际高度 + 列内实际格距」，隐藏一颗 = 同步收回，不写死常量。
    /// 拉伸锚点（anchorMin.y != anchorMax.y）时 sizeDelta 语义不同 → 报错跳过，不硬算。
    /// </summary>
    public void FitRightBarBgToButtons()
    {
        // 【2026-12-20 主人「宽122 高130 z旋转90」】黑底改为固定规格（RestoreRightBarBg 写死），
        // 按按钮数拉长逻辑停用——再拉长会把主人定的 122×130 覆盖掉。开关留着，想恢复拉长改 true。
        if (!EnableRightBarBgStretch) return;
        var rightBar = dailyLoginButton != null ? dailyLoginButton.transform.parent : null;
        var rightBarRt = rightBar as RectTransform;
        var bgT = rightBar != null ? rightBar.Find("bg") as RectTransform : null;
        if (bgT == null || rightBarRt == null) return;   // RestoreRightBarBg 已报过错，这里静默跳过

        if (!Mathf.Approximately(bgT.anchorMin.y, bgT.anchorMax.y))
        {
            Debug.LogError("[GuildHall] 右列黑底 bg 是拉伸锚点，按按钮数拉长会算错，已跳过（要跟随请把 bg 改成固定锚点）");
            return;
        }

        // 黑底当前的真实矩形（世界四角 → RightBar 本地坐标）：只取顶边，顶边不动是 2026-11-01 主人定的约定
        var corners = new Vector3[4];
        bgT.GetWorldCorners(corners);   // 0=左下 1=左上 2=右上 3=右下
        float bgTop = rightBarRt.InverseTransformPoint(corners[1]).y;
        float bgBottom = rightBarRt.InverseTransformPoint(corners[0]).y;
        if (bgTop < bgBottom) { float tmp = bgTop; bgTop = bgBottom; bgBottom = tmp; }
        float oldH = bgT.rect.height;

        // 只统计【当前真正可见、且有实际布局高度】的入口按钮：隐藏/折叠/父级关闭的一律不算
        float lowest = float.MaxValue;
        int counted = 0;
        for (int i = 0; i < rightBar.childCount; i++)
        {
            var child = rightBar.GetChild(i);
            // 必须用 activeInHierarchy：父级被关 / 入口被折叠（竞技场未开放、广告佣兵折叠）都不该算进黑底范围
            if (child == bgT || !child.gameObject.activeInHierarchy) continue;
            if (child.GetComponent<Button>() == null) continue;   // 只算入口按钮，bg/装饰跳过
            var rt = child as RectTransform;
            if (rt == null) continue;

            // 真实矩形（世界四角 → RightBar 本地坐标），兼容按钮的 pivot/锚点/缩放差异
            rt.GetWorldCorners(corners);   // 0=左下 1=左上 2=右上 3=右下
            float childTop = rightBarRt.InverseTransformPoint(corners[1]).y;
            float childBottom = rightBarRt.InverseTransformPoint(corners[0]).y;
            if (childTop < childBottom) { float tmp = childTop; childTop = childBottom; childBottom = tmp; }
            if (childTop - childBottom < 0.01f) continue;   // 高度为 0 = 还没布局，不参与计算

            lowest = Mathf.Min(lowest, childBottom);
            counted++;
        }
        if (counted == 0) return;

        // 底边 = 最低一颗可见按钮的底边 + 留白；顶边固定不动。
        // 多一颗图标 = 正好多「它的实际高度 + 列内实际格距」（矩形求并集，不按数量×高度估算）
        float targetBottom = lowest - RightBarBgPadding;
        float newH = bgTop - targetBottom;
        if (newH < 1f) return;   // 按钮全跑到顶边以上（异常摆位）→ 不硬算

        // bg 的 localScale.y = -1（预制体是镜像的），顶边偏移随 pivot/朝向不同 → 用同一个换算函数求差值，
        // 只改高度、再补偿 anchoredPosition，保证顶边在屏幕上的位置一动不动
        float sy = bgT.localScale.y < 0f ? -1f : 1f;
        float oldTopOff = TopOffsetOf(bgT.pivot.y, oldH, sy);
        float newTopOff = TopOffsetOf(bgT.pivot.y, newH, sy);
        bgT.sizeDelta = new Vector2(bgT.sizeDelta.x, newH);
        bgT.anchoredPosition = new Vector2(bgT.anchoredPosition.x, bgT.anchoredPosition.y + oldTopOff - newTopOff);
    }

    /// <summary>矩形（局部 y 范围 [-pivot*h, (1-pivot)*h] 乘 localScale.y）的上边偏移量。</summary>
    static float TopOffsetOf(float pivotY, float h, float sign)
    {
        float a = -pivotY * h * sign;
        float b = (1f - pivotY) * h * sign;
        return Mathf.Max(a, b);
    }

    /// <summary>右列黑底上下留白（原 270 高罩住两颗按钮反推出来的 30）。</summary>
    const float RightBarBgPadding = 30f;

    /// <summary>
    /// 【2026-12-20 主人「宽122 高130 z旋转90」】右列黑底按按钮数拉长开关：false = 停用，
    /// 黑底固定为 RestoreRightBarBg 写死的 122×130 + z 旋转 90；想恢复旧拉长行为改 true。
    /// 用 static bool 不用 const：const false 会让方法后半段被判不可达（CS0162 警告）。
    /// </summary>
    static bool EnableRightBarBgStretch = false;
}
