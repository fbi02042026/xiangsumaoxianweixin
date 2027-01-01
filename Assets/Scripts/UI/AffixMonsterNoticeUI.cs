using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 【2026-11-03 主人拍板】表定词条怪（monster_stats.affix 列）首次登场提示：
/// - 该怪在正式主线关第一次出现时，屏幕左缘出现它的头像 + 大号黄色感叹号；
/// - 点击后弹出与冒险日志图鉴<b>同一个</b>怪物信息弹窗（共用 MonsterTipPanel，主人拍板「用的是一个就行」；
///   2026-11-11 主人拍板「怪物信息用通用窗体」→ 弹窗皮已换 Common/通用窗体1 九宫格），
///   正文为该怪的词条介绍；点弹窗任意处关闭 = 已看过 → 写存档标记，之后永久消失；
/// - 不强制观看：不点也照常打，没看过的怪下次进战斗还会再提示；
/// - 同一场战斗（场景）同一种怪只提示一次，场景重载后自动重置。
/// - 【2026-11-12 主人拍板】已读粒度从「怪物 id」改为「词条种类」(MonsterAffixId，共 7 种)：
///   某种词条的弹窗看过一次后，所有带该词条的怪都不再弹图标；同场景去重也按词条种类。
///   图标外观与 MonsterTipPanel 弹窗全部保持原样，只改触发与已读判定。
/// - 【2026-11-12 补丁】同场景再叠一道「同一只怪(cfg.id)只提示一次」的图标去重(_shownMonsterIds)：
///   防止分裂子怪/重复刷出等路径绕过词条去重后，同一张怪物头像在左缘出现两张一模一样的槽；
///   与「每词条各一个」不冲突（不同怪仍各弹一个）。
/// Canvas 走统一出口 UICanvasSetup.ApplyPopup（铁律 4.6：Screen Space - Camera + 自动适配）；
/// 怪物头像复用 AdventureUI.LoadMonsterSprite（唯一出口，不另抄路径表）。
/// </summary>
public static class AffixMonsterNoticeUI
{
    class Entry
    {
        public MonsterConfig Cfg;
        public GameObject Slot;
        public List<MonsterAffixId> Affixes;   // 【2026-11-12】该怪所带词条，供 OnViewed 标已读
    }

    /// <summary>当前是否有左缘词条怪介绍槽（供 BattleBountyHud 让位判断）。</summary>
    public static bool HasActiveNotice => _canvas != null && _entries.Count > 0;

    static Canvas _canvas;
    static RectTransform _stack;
    static readonly List<Entry> _entries = new List<Entry>();
    // 【2026-11-12 主人拍板】已读粒度从「怪物 id」改为「词条种类」：_shownThisScene 现按词条种类去重（存 MonsterAffixId 枚举名字符串），不再是怪物 id。
    static readonly HashSet<string> _shownThisScene = new HashSet<string>();
    // 【2026-11-12 补丁】同场景「同一只怪（cfg.id）」只提示一次：图标去重，防止分裂子怪/重复刷出等路径
    // 绕过词条去重后，同一张怪物头像在左缘出现两张一模一样的槽。与「每词条各一个」不冲突（不同怪仍各弹）。
    static readonly HashSet<string> _shownMonsterIds = new HashSet<string>();

    /// <summary>战斗内怪物信息弹窗 Canvas 排序：压过战斗内全部常驻 UI 层（BattleSideHud 955 / MercJoinBanner 995 等），低于 Toast 11000。</summary>
    const int SortOrder = 1000;
    const float IconSize = 88f;
    const float IconGap = 14f;
    /// <summary>
    /// 【2026-11-11 主人报「手机上图标偏下、和下面的面板重叠」】图标栈顶距屏幕顶的距离（逻辑像素）。
    /// 根因：原写法锚画布中心 (0,0.5)+y120 —— 逻辑宽恒 720、瘦屏逻辑高 = 720÷屏比（≤1600，铁律 13），
    /// 画布越高中心越靠下，图标栈跟着往下漂（1600 高屏比 1280 设计屏低 160px）；
    /// 再加上 4 种词条怪叠满 4 格（4×88+3×14 = 394），底端直接压进底部战斗背包面板（锚底、高 600）顶边。
    /// 改为锚顶 + 固定距顶（与 2026-10-22 BossBar 改贴顶锚同一口径：贴顶锚不随画布中心漂）。
    /// 取值依据：BossBar 锚顶 y=-173、美术半高约 60 → 顶栏区底约 233（再叠加刘海 inset，约 293），
    /// 取 340 既躲开血条又不贴刘海；手机 1600 逻辑高上 4 格栈底 = 734，仍远在背包面板顶 1000 之上。
    /// 要整体上下微调只动这一个数（每 −1 上移 1，每 +1 下移 1）。
    /// </summary>
    const float NoticeTopOffset = 340f;
    // 【2026-11-15 主人拍板「半透改成70%」】百分比 = 不透明度 alpha（同 11-15 战前剧情背景 70% 口径）。
    // 只动 alpha，RGB 与槽位几何一字未改。
    static readonly Color SlotBg = new Color(0.10f, 0.08f, 0.06f, 0.70f);
    static readonly Color YellowBang = new Color(1f, 0.84f, 0.10f);

    /// <summary>
    /// Monster.Init 在表定词缀挂接成功后调用（仅正式主线关、非精英/Boss 普通怪）。
    /// 已看过（存档）或同场景提示过的怪直接静默返回。
    /// </summary>
    public static void Notify(MonsterConfig cfg, List<MonsterAffixId> affixes)
    {
        if (cfg == null || affixes == null || affixes.Count == 0) return;
        if (string.IsNullOrEmpty(cfg.id)) return;
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null) return;

        // 【2026-11-12】已读粒度按词条种类：该怪所带词条里只要还有没看过的，就允许提示。
        // 同场景去重也按词条：只对未看过的词条种类 Add，只要有一个是新的就弹图标。
        bool anyNewKind = false;
        for (int i = 0; i < affixes.Count; i++)
        {
            var id = affixes[i];
            if (data.HasSeenAffixKind(id)) continue;   // 该词条种类的弹窗看过一次 -> 跳过
            if (_shownThisScene.Add(id.ToString())) anyNewKind = true;   // 同场景同词条只提示一次
        }
        if (!anyNewKind) return;   // 词条全看过、或本场景都已提示过 -> 静默
        if (_shownMonsterIds.Contains(cfg.id)) return;   // 同场景同一只怪只提示一次（图标去重，防重复刷出）

        EnsureCanvas();
        if (_stack == null) return;
        BuildSlot(cfg, affixes);
        _shownMonsterIds.Add(cfg.id);
    }

    // ---------------------------------------------------------------- canvas

    static void EnsureCanvas()
    {
        if (_canvas != null) return;

        // 场景切换后旧 Canvas 已随场景销毁（Unity 伪空），把残留引用清干净再重建
        _entries.Clear();
        _shownThisScene.Clear();
        _shownMonsterIds.Clear();

        // 战斗场景若无 EventSystem（理论上战斗 UI 已带），补一个保证点击可用
        if (Object.FindObjectOfType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            Object.DontDestroyOnLoad(es);
        }

        var root = new GameObject("AffixMonsterNoticeCanvas",
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        _canvas = root.GetComponent<Canvas>();
        // 统一出口：Camera 模式 + 排序 + 根铺满（AGENTS.md 4.6）
        UICanvasSetup.ApplyPopup(_canvas, SortOrder);

        // 左缘竖排图标栈：锚【左上】+ 固定距顶（不随画布中心漂，见 NoticeTopOffset 注释），手动向下排布
        var stackGo = new GameObject("NoticeStack", typeof(RectTransform));
        stackGo.transform.SetParent(_canvas.transform, false);
        _stack = (RectTransform)stackGo.transform;
        _stack.anchorMin = new Vector2(0f, 1f);
        _stack.anchorMax = new Vector2(0f, 1f);
        _stack.pivot = new Vector2(0f, 1f);
        _stack.sizeDelta = new Vector2(IconSize, 0f);
        _stack.anchoredPosition = new Vector2(10f, -NoticeTopOffset);
    }

    static void BuildSlot(MonsterConfig cfg, List<MonsterAffixId> affixes)
    {
        int index = _entries.Count;
        var slot = new GameObject("AffixNotice_" + cfg.id,
            typeof(RectTransform), typeof(Image), typeof(Button));
        slot.transform.SetParent(_stack, false);
        var slotRt = (RectTransform)slot.transform;
        // 手动定位：第 index 个槽位向下排，等宽等距，不依赖 LayoutGroup
        slotRt.anchorMin = slotRt.anchorMax = new Vector2(0f, 1f);
        slotRt.pivot = new Vector2(0f, 1f);
        slotRt.anchoredPosition = new Vector2(0f, -index * (IconSize + IconGap));
        slotRt.sizeDelta = new Vector2(IconSize, IconSize);
        slot.GetComponent<Image>().color = SlotBg;

        // 怪物头像（居中留 6px 边距）
        var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
        iconGo.transform.SetParent(slotRt, false);
        var iconRt = (RectTransform)iconGo.transform;
        iconRt.anchorMin = iconRt.anchorMax = iconRt.pivot = new Vector2(0.5f, 0.5f);
        iconRt.anchoredPosition = Vector2.zero;
        iconRt.sizeDelta = new Vector2(IconSize - 12f, IconSize - 12f);
        var icon = iconGo.GetComponent<Image>();
        var sp = AdventureUI.LoadMonsterSprite(cfg);
        if (sp != null)
        {
            icon.sprite = sp;
            icon.preserveAspect = true;
            icon.color = Color.white;
        }

        // 大号黄色感叹号（右上角，黑描边保证浅色怪图上也看得清）
        var bangGo = new GameObject("Bang", typeof(RectTransform), typeof(Text));
        bangGo.transform.SetParent(slotRt, false);
        var bangRt = (RectTransform)bangGo.transform;
        bangRt.anchorMin = bangRt.anchorMax = bangRt.pivot = new Vector2(1f, 1f);
        bangRt.anchoredPosition = new Vector2(-4f, -4f);
        bangRt.sizeDelta = new Vector2(44f, 52f);
        var bang = bangGo.GetComponent<Text>();
        bang.text = "!";
        bang.fontSize = 46;
        bang.fontStyle = FontStyle.Bold;
        bang.alignment = TextAnchor.MiddleCenter;
        bang.color = YellowBang;
        bang.font = GameFonts.GetChinese();
        bang.raycastTarget = false;
        var outline = bangGo.AddComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(2f, -2f);

        var entry = new Entry { Cfg = cfg, Slot = slot, Affixes = affixes };
        slot.GetComponent<Button>().onClick.AddListener(() => ShowPopup(entry));

        _entries.Add(entry);
        GameFonts.ApplyToHierarchy(slot.transform);
    }

    // ---------------------------------------------------------------- popup

    /// <summary>
    /// 弹出怪物信息。弹窗即图鉴同一个 MonsterTipPanel（挂本 Canvas 下）；
    /// 内容走 MonsterTipContent 单一出口（出现地点 + 攻击方式 / 词条 / 弱点，与冒险日志 Tip 完全一致），
    /// 点弹窗关闭 = 已看过 → 存档标记永久消失 + 移除左缘图标。
    /// </summary>
    static void ShowPopup(Entry entry)
    {
        if (_canvas == null || entry == null || entry.Cfg == null) return;
        var cfg = entry.Cfg;
        int chapter = BattleManager.Instance != null ? BattleManager.Instance.CurrentChapter : 1;
        MonsterTipPanel.Show(_canvas.transform,
            MonsterTipContent.Title(cfg),
            MonsterTipContent.BuildBody(cfg, chapter, true),   // 【2026-12-22】战斗内弹窗带职业克制提示行
            () => OnViewed(entry),
            true);   // 战斗中点击面板之外（四周空白处）也关闭弹窗
    }

    static void OnViewed(Entry entry)
    {
        if (entry == null || entry.Cfg == null || string.IsNullOrEmpty(entry.Cfg.id)) return;

        // 【2026-11-12】存档标记：把该怪所带的所有词条种类全部标已读；
        // 看过某种词条的弹窗一次后，所有带该词条的怪都不再弹图标（镜像由 SyncListsFromRuntime 落盘，Save 即写）。
        var save = SaveSystem.Instance;
        var data = save != null ? save.Data : null;
        if (data != null)
        {
            if (entry.Affixes != null)
            {
                for (int i = 0; i < entry.Affixes.Count; i++)
                    data.MarkAffixKindSeen(entry.Affixes[i]);
            }
            save.Save();
        }
        RemoveEntry(entry.Cfg.id);
    }

    static void RemoveEntry(string monsterId)
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            var e = _entries[i];
            if (e == null || e.Cfg == null || e.Cfg.id != monsterId) continue;
            if (e.Slot != null) Object.Destroy(e.Slot);
            _entries.RemoveAt(i);
        }
    }

    /// <summary>
    /// 换关清零（2026-11-14 主人报「怪物信息也带到了下一关」）：
    /// 根因是重置只靠「场景切换后 _canvas 变伪空」这条路 —— <c>ContinueToNextStageInPlace</c>
    /// 是原地换关不切场景，_canvas 还活着 → <c>EnsureCanvas</c> 第一行直接 return，
    /// 上一关的图标栈与两张去重表全套跟着进下一关。
    /// 现口径：<c>BattleManager.LoadStage</c>（唯一进关出口）每关开头调本方法，
    /// 上层怪已随 ClearAllMonsters 清掉，图标/去重/弹窗都该归零。
    /// </summary>
    public static void ResetForNewStage()
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            if (e != null && e.Slot != null) Object.Destroy(e.Slot);
        }
        _entries.Clear();
        _shownThisScene.Clear();
        _shownMonsterIds.Clear();
        // 还开着的怪物信息弹窗（共用组件）一并收起，不让它飘进新关
        MonsterTipPanel.Hide();
    }
}
