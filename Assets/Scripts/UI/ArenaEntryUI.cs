using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 竞技场主界面入口（2026-10-29）：挂在主界面右列，每日登录按钮下方一格（2026-10-30 纳福入口隐藏后）。
///
/// 【为什么不改预制体】照 <see cref="MiniGameEntryUI"/> 同款套路：运行时克隆 DailyLoginButton
/// （铁律 3：UI 运行时补节点，别改预制体），排版/锚点/字号全部随每日登录按钮走。
/// 【位置】竹篓纳福入口 y - 140（与其上方间距一致）；若竹篓纳福入口不存在（活动下线/已隐藏），
/// 退回「每日登录 y - 140」，即每日签到正下方一格（2026-10-30 起纳福入口已隐藏，走的就是这一档）。
/// </summary>
public static class ArenaEntryUI
{
    public const string NodeName = "ArenaButton";

    /// <summary>主人手摆的入口节点名（GuildHallUI.prefab RightBar 下，与每日登录同父；Label 已写「试炼场」，图标主人自配）。</summary>
    const string HandPlacedName = "对战";

    /// <summary>与每日登录/纳福入口相同的行距（见 MiniGameEntryUI.OffsetY 注释）。</summary>
    const float OffsetY = -140f;

    const string IconPath = "UI/Art/Main/对战";   // 主界面美术包里的对战图标（交叉双剑+蓝红火焰，2026-10-30 主人指定）

    // ── 解锁门槛（2026-11-02 立；11-25 第 5 关；11-27 第 8 关；12-13 第 10 关；12-27 第 12 关；
    //    2027-01-01 22:40 定稿第 11 关（招募回第 7 关后整体顺延 2 关），隔一关一解锁）──────
    // 通关全局第 11 关（第 2 章 sub0 = 0）才开（见 FeatureUnlock.ARENA_UNLOCK_*）。
    // 🔴 关卡一律写全局关号 1~80，不再写「第 1 章第 5 关」「1-10」「2-5 / 3-1」这种两级格式。
    /// <summary>解锁所需的章内节下标（0 起）：第 11 关 = 0（第 2 章）。真源在 FeatureUnlock.ARENA_UNLOCK_SUB0，
    /// 本类只读它——门槛只许有一处常量，别在这里再写一份数字。</summary>
    public static int UnlockSub0 => FeatureUnlock.ARENA_UNLOCK_SUB0;

    /// <summary>试炼场是否已解锁（＝通关第 11 关）。判定收口到 FeatureUnlock.ArenaOpen，
    /// 入口显隐、冒险页 toast、日常任务门槛共用同一个出口（别再在这里写第二份 HasStageCleared）。</summary>
    public static bool IsUnlocked(SaveData data) => FeatureUnlock.ArenaOpen(data);

    /// <summary>在右列补「竞技场」入口。可重复调用（已有则只重新接线，不重建）。</summary>
    public static void EnsureInGuildHall(Button dailyLoginButton)
    {
        if (dailyLoginButton == null)
        {
            Debug.LogError("[ArenaEntry] 每日登录按钮为空，无法定位右列，入口未生成");
            return;
        }
        var parent = dailyLoginButton.transform.parent;
        if (parent == null)
        {
            Debug.LogError("[ArenaEntry] 每日登录按钮没有父节点，入口未生成");
            return;
        }

        // 【2026-11-02 拍板；2027-01-01 22:40 定稿第 11 关】通关后入口才出现：未达标整颗隐藏、不接线。
        // 每次主界面打开都会走到这里（GuildHallUI.WireHallClicks），达标后自动重新点亮。
        // 解锁判断单一真源 = IsUnlocked（冒险页 toast 同用一处）。
        if (!IsUnlocked(SaveSystem.Instance?.Data))
        {
            var hiddenHand = parent.Find(HandPlacedName);
            if (hiddenHand != null) hiddenHand.gameObject.SetActive(false);
            var hiddenClone = parent.Find(NodeName);
            if (hiddenClone != null) hiddenClone.gameObject.SetActive(false);
            GuildHallUI.Instance?.FitRightBarBgToButtons();   // 【2026-11-03 主人】藏按钮后半透黑底跟着缩短
            return;
        }

        // 2026-10-30 主人拍板：主人已在预制体 RightBar 手摆入口（节点名「对战」），运行时【不再克隆第二颗】——
        // 找到就直接接线（原来那颗 onClick 是空的，所以点了没反应），找不到才走下面的克隆兜底。
        var hand = parent.Find(HandPlacedName);
        if (hand != null)
        {
            hand.gameObject.SetActive(true);   // 之前未达标被藏过，达标后重新点亮
            Wire(hand.GetComponent<Button>());
            GuildHallUI.Instance?.FitRightBarBgToButtons();   // 【2026-11-03 主人】按钮回来黑底跟着拉长
            return;
        }

        var exist = parent.Find(NodeName);
        if (exist != null)
        {
            exist.gameObject.SetActive(true);   // 同上
            Wire(exist.GetComponent<Button>());
            GuildHallUI.Instance?.FitRightBarBgToButtons();   // 同上，黑底跟随
            return;
        }

        var go = Object.Instantiate(dailyLoginButton.gameObject, parent);
        go.name = NodeName;

        // 几何：锚点随每日登录按钮，y 取纳福入口再下一格（纳福隐藏时取每日登录下一格）
        var src = dailyLoginButton.GetComponent<RectTransform>();
        var rt = go.GetComponent<RectTransform>();
        if (src != null && rt != null)
        {
            float baseY = src.anchoredPosition.y;
            var mini = parent.Find(MiniGameEntryUI.NodeName);
            if (mini != null)
            {
                var miniRt = mini.GetComponent<RectTransform>();
                if (miniRt != null) baseY = miniRt.anchoredPosition.y;
            }
            rt.anchorMin = src.anchorMin;
            rt.anchorMax = src.anchorMax;
            rt.pivot = src.pivot;
            rt.sizeDelta = src.sizeDelta;
            rt.anchoredPosition = new Vector2(src.anchoredPosition.x, baseY + OffsetY);
        }

        // 克隆会带走每日登录的子节点（红点等）。入口只需要 Icon + Label，其余一律清掉。
        for (int i = go.transform.childCount - 1; i >= 0; i--)
        {
            var child = go.transform.GetChild(i);
            if (child.name != "Icon" && child.name != "Name")
                Object.Destroy(child.gameObject);
        }

        var iconNode = go.transform.Find("Icon");
        if (iconNode != null)
        {
            var img = iconNode.GetComponent<Image>();
            if (img != null)
            {
                var sp = Resources.Load<Sprite>(IconPath);
                if (sp == null)
                    Debug.LogError("[ArenaEntry] 入口图标加载失败，Resources 路径：" + IconPath);
                else
                {
                    img.sprite = sp;
                    img.preserveAspect = true;   // 职业头像进 100×100 槽位不拉伸
                }
            }
        }
        else
        {
            Debug.LogError("[ArenaEntry] 克隆体里没有 Icon 节点，入口图标没处放");
        }

        var labelNode = go.transform.Find("Name");
        if (labelNode != null)
        {
            var txt = labelNode.GetComponent<Text>();
            if (txt != null)
            {
                txt.text = "试炼场";   // 2026-10-30 主人拍板：入口名统一「试炼场」（与公会面板手摆的「对战」入口同名）
                // 每日登录 Label 是按 2~4 字排的，3 个字允许溢出宽度防换行
                txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
        }
        else
        {
            Debug.LogError("[ArenaEntry] 克隆体里没有 Name 节点，入口文字没处放");
        }

        Wire(go.GetComponent<Button>());
    }

    static void Wire(Button btn)
    {
        if (btn == null)
        {
            Debug.LogError("[ArenaEntry] 入口按钮上没有 Button 组件，点了也没反应");
            return;
        }
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(OnClicked);
    }

    static void OnClicked()
    {
        // 跨天/跨月懒结算先对齐，再开弹窗
        ArenaRules.EnsurePeriods(SaveSystem.Instance?.Data);
        ArenaPopupUI.Show();
    }
}
