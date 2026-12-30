using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

// 冒险日志 partial —— 页签切换/内容填充/行重建与奖励红点（纯位移拆出，无逻辑改动）
public partial class AdventureLogUI
{
    void BindRewardRedDots()
    {
        var achTab = transform.Find("Root/Frame/Sidebar/Tabs/Tab4");
        if (achTab != null)
            RedDot.Bind(achTab, RedDot.Achievement);
        var monTab = transform.Find("Root/Frame/Sidebar/Tabs/Tab2");
        if (monTab != null)
            RedDot.Bind(monTab, RedDot.LogMonster);
        var mercTab = transform.Find("Root/Frame/Sidebar/Tabs/Tab3");
        if (mercTab != null)
            RedDot.Bind(mercTab, RedDot.LogMerc);
        // 【2026-11-14 主人报「世界标签没有提示为什么要加红点」】世界页只列世界记录，
        // 页内没有可领/新内容提示；这个红点原本代表的里程等级奖励在「里程商店」面板（侧栏 Emblem 入口）。
        // 世界 Tab 不再挂红点；其它 Tab / 日志入口红点口径照旧，LogWorld 键只报告不清理（铁律 18）。
        // 【2026-11-13 主人拍板】领取按钮不挂红点（截图反馈），Bind 停用；成就行的 ClaimRedDot 不受影响。
        // if (_claim != null)
        //     RedDot.Bind(_claim.transform, RedDot.AchClaim, new Vector2(-16f, -11f));
    }

    void SelectTab(LogTab tab, bool force = false)
    {
        if (!force && _tab == tab)
        {
            if (IsCodexTab(_tab)) ApplyModeVisibility();
            else RefreshBody();
            return;
        }

        _tab = tab;
        if (tab == LogTab.World)
        {
            // 2026-11-12 主人拍板「世界页点开后红点就灭」：记已看并即时刷新灭点。
            var sd = SaveSystem.Instance?.Data;
            if (sd != null && !sd.worldTabSeen)
            {
                sd.worldTabSeen = true;
                SaveSystem.Instance.Save();
            }
            RedDot.RefreshCommon();
        }
        for (int i = 0; i < _tabSelectGems.Count; i++)
        {
            if (_tabSelectGems[i] != null)
                _tabSelectGems[i].SetActive(i == (int)_tab);
        }

        if (_claim != null)
            _claim.SetActive(_tab == LogTab.Achievement);

        ApplyTabIllustration();
        ApplyModeVisibility();
        ApplyBannerVisibility();
        _phase3 = AdventureLogPhase3Panel.Ensure(this);
        _phase3?.SetVisibleForTab(_tab == LogTab.World || _tab == LogTab.Achievement);
        if (!IsCodexTab(_tab))
            RefreshBody();
        else
            _probeBody = CurrentTabName;
    }

    void RefreshBody()
    {
        string title, desc, objective, progress;
        var rows = new List<LogRow>();
        switch (_tab)
        {
            case LogTab.MainStory: FillMain(out title, out desc, out objective, out progress, rows); break;
            case LogTab.SideStory: FillSide(out title, out desc, out objective, out progress, rows); break;
            case LogTab.Monster: FillMonsters(out title, out desc, out objective, out progress, rows); break;
            case LogTab.Merc: FillMerc(out title, out desc, out objective, out progress, rows); break;
            case LogTab.Achievement: FillAchievement(out title, out desc, out objective, out progress, rows); break;
            default: FillWorld(out title, out desc, out objective, out progress, rows); break;
        }

        // 顶部插图只做装饰，不写任务名与简介；非图鉴页标题/描述置空，条目详情走弹窗。
        bool deco = !IsCodexTab(_tab);
        if (_activeTitle != null) _activeTitle.text = deco ? "" : title;
        if (_activeDesc != null) _activeDesc.text = deco ? "" : desc;
        if (_activeObj != null) _activeObj.text = objective;
        if (_activeProg != null) _activeProg.text = progress;

        // 2026-10-22 主人拍板：Paper 顶部小标头（预制体写死「进行中」）改为显示当前页签名；
        // 图鉴页(怪物/佣兵)此节点已被 ApplyModeVisibility 隐藏，不受影响。
        if (_ongoingHeader != null) _ongoingHeader.text = CurrentTabName;

        // 【2026-11-25】顶部 dianshu 节点：主人指定文案格式「里程点数XXX」。数值取里程钱包 Points
        //（与里程商店扣点、进账 toast 同一口径）；字号/颜色/几何全用预制体主人手摆值，代码不覆盖。
        if (_mileageText != null)
        {
            _mileageText.text = "里程点数" + AdventureLogMileage.Points;
            UpdateMileageIconPos();   // 数字位数变化后图标跟着数字走
        }

        // 【2026-12-29 主人拍板】成就页签换新视图（分类标签 + 卡片列表），
        // 不再走旧 RebuildRows 纯文字行；其他页签保持原样。
        if (_tab == LogTab.Achievement)
        {
            // 【2026-12-29 主人拍板「最上面那个当前目标可以去掉了，整体往上移」】
            // 成就页把顶部「当前目标」行（_activeObj/_activeProg）清空，不再占行，卡片列表整体上移。
            if (_activeObj != null) _activeObj.text = "";
            if (_activeProg != null) _activeProg.text = "";
            HideAchievementGrid();
            // 【2026-12-29 二轮】只清文字不够：整个「当前目标」框（Paper/Art）连同木牌一起隐藏，
            // 同时把 Scroll 顶部抬到顶部插图下沿、去掉 Content 顶部 56px 章节头留白 → 5 个分类标签上移。
            ApplyAchievementChrome(true);
            RenderAchievementGrid(null);
        }
        else
        {
            HideAchievementGrid();
            ApplyAchievementChrome(false);
            RebuildRows(rows);
            // 【2026-12-30 主人拍板】主线/支线/世界三页右侧底图换成成就卡片底条；图鉴两页保持预制体原图
            ApplyLogContentBg(_tab == LogTab.MainStory || _tab == LogTab.SideStory || _tab == LogTab.World);
        }

        var sb = new StringBuilder();
        sb.AppendLine(title);
        sb.AppendLine(desc);
        sb.AppendLine(objective);
        sb.AppendLine(progress);
        for (int i = 0; i < rows.Count; i++)
            sb.AppendLine(rows[i].Title + " " + rows[i].Progress);
        _probeBody = sb.ToString();

        if (_scroll != null)
            _scroll.verticalNormalizedPosition = 1f;

        // 成就领取按钮灰/亮随可领状态走（按钮只在成就页显示，其他页顺手刷新无害）
        UpdateClaimButtonState();
    }

    /// <summary>顶部 dianshu 数字后的里程点数图标：挂文字下按 preferredWidth 定位；不改 prefab。</summary>
    void EnsureMileageIcon()
    {
        if (_mileageIcon != null) return;
        var icon = CommonIconSprites.Mileage();
        if (icon == null || _mileageText == null) return;
        _mileageIcon = UiFactory.NewImage(_mileageText.transform, "MileagePointIcon", Color.white);
        var rt = _mileageIcon.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);   // 文字 rect 中心，避开外层拉伸锚点
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(36f, 36f);   // 【2026-11-29 主人「很小」】原 20 → 36（可见内容小于贴图框，给足尺寸）
        _mileageIcon.sprite = icon;
        _mileageIcon.preserveAspect = true;
        _mileageIcon.raycastTarget = false;
        // 【2026-11-29 主人反馈「图标挡住数字」】初始就放文字右侧之外：
        // 万一 UpdateMileageIconPos 首帧量不到宽度早退，也不能停在 (0,0) 文字中心压住数字。
        rt.anchoredPosition = new Vector2(_mileageText.rectTransform.rect.width * 0.5f + 24f, 0f);
        UpdateMileageIconPos();
    }

    /// <summary>【2026-11-29 主人反馈「图标还是压住数字」】按【真实渲染宽度】算，图标恒在数字右边。</summary>
    void UpdateMileageIconPos()
    {
        if (_mileageIcon == null || _mileageText == null) return;
        // 【2026-11-29 诊断出的真根因 —— 连改两版都压字的元凶】
        // 前两版用 Text.preferredWidth 量宽，但它走的是 cachedTextGeneratorForLayout +
        // GetGenerationSettings，后者不带 resizeTextForBestFit → 恒定按 prefab 的 m_FontSize=20 量。
        // 本节点 prefab 开了 BestFit（m_BestFit:1，20~38 号），真实渲染字号远大于 20，
        // 于是图标按 20 号的宽度摆，正好落进放大后的数字里；再怎么调 6/24 这些偏移都是治标。
        // 正解：不再"猜字号 + 量宽"，直接读文字【实际渲染出来的顶点】最右缘。
        // TextGenerator.verts 是像素坐标（Text.OnPopulateMesh 里乘 1/pixelsPerUnit 才转成 UI 局部坐标），
        // 所以 rightPx / pixelsPerUnit 就是文字右缘相对 rect 中心的局部 x —— 与肉眼所见同一口径。
        // 这样 BestFit 放大、富文本、字号改动全都自动跟随，也不用 TextGenerator 上不存在的 preferredWidth。
        Canvas.ForceUpdateCanvases();
        var gen = _mileageText.cachedTextGenerator;
        if (gen == null) return;   // 字体首帧真未就绪：保持创建时的右侧安全位，不回中心
        var verts = gen.verts;
        if (verts == null || verts.Count == 0) return;
        float rightPx = float.NegativeInfinity;
        for (int i = 0; i < verts.Count; i++)
        {
            float x = verts[i].position.x;
            if (x > rightPx) rightPx = x;
        }
        if (rightPx <= 0.01f) return;   // 顶点未就绪：保持创建时的右侧安全位，不回中心
        float textRight = rightPx / Mathf.Max(0.01f, _mileageText.pixelsPerUnit);
        float iconHalf = _mileageIcon.rectTransform.rect.width * 0.5f;
        _mileageIcon.rectTransform.anchoredPosition = new Vector2(textRight + 6f + iconHalf, 0f);
    }

    void FillMain(out string title, out string desc, out string objective, out string progress, List<LogRow> rows)
    {
        // 2026-11-01 主人拍板「不能有两套主线」：主线页与主界面任务栏同一数据源 ——
        // 任务表 MainQuestDefs + MainQuestSystem 状态/进度，列出全部主线任务（含已完成）；
        // 原剧情摘要记录（AdventureLogCatalog.Main）不再混进任务页。
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        int curChapter = MainQuestSystem.CurrentChapter();
        var current = MainQuestSystem.CurrentView();

        var chapters = new List<int>();
        for (int i = 0; i < MainQuestDefs.All.Length; i++)
        {
            int ch = MainQuestDefs.All[i].chapter;
            if (!chapters.Contains(ch)) chapters.Add(ch);
        }
        chapters.Sort();

        int doneCount = 0, totalCount = 0;
        var doneRows = new List<LogRow>();        // 已领取 → 沉底
        var claimableRows = new List<LogRow>();   // 已完成未领取 → 置顶
        for (int c = 0; c < chapters.Count; c++)
        {
            int ch = chapters[c];
            var views = MainQuestSystem.ChapterViews(ch);
            for (int i = 0; i < views.Count; i++)
            {
                var v = views[i];
                totalCount++;
                if (v.done) doneCount++;
                bool reachable = ch <= curChapter;   // 未推到的章节行整体锁定（先做完前面的）
                string how = MainQuestDefs.AutoDesc(v.def);
                string name = string.IsNullOrEmpty(v.def.title) ? how : v.def.title;
                bool claimed = v.done && QuestRewardClaim.IsClaimedMain(v.def.id);
                bool claimable = v.done && !claimed;
                string status = claimed ? "已领取"
                    : v.done ? "已完成"
                    : !reachable ? "未开启"
                    : v.need > 1 ? v.progress + "/" + v.need
                    : "0/1";
                // 【2026-11-12 主人拍板】三档：已完成未领取置顶、未完成居中、已领取沉底。
                // 只改归属列表，行内容与状态词不变。
                AddRow(claimable ? claimableRows : (claimed ? doneRows : rows), name, status,
                    "第" + ch + "章 · " + how,
                    !reachable,
                    v.done ? "已完成：" + how : how,
                    questId: v.def.id, questMain: true,
                    claimed: claimed, claimable: claimable);
            }
        }
        rows.InsertRange(0, claimableRows);   // 已完成未领取置顶
        rows.AddRange(doneRows);              // 已领取沉底

        title = current != null
            ? (string.IsNullOrEmpty(current.def.title) ? MainQuestDefs.AutoDesc(current.def) : current.def.title)
            : "主线任务";
        // 2026-11-01 主人拍板：顶部副标题不要「第X章主线」，就一行「主线简介」，字少点
        desc = "主线简介";
        objective = current != null ? MainQuestDefs.AutoDesc(current.def) : "推进下一章后开启新任务";
        progress = current != null && current.need > 1 ? current.progress + "/" + current.need
            : doneCount + "/" + totalCount;
    }

    void FillSide(out string title, out string desc, out string objective, out string progress, List<LogRow> rows)
    {
        // 2026-11-01 主人拍板「不能有两套支线」：支线页与任务栏同源 —— 支线岛
        // （SideIslandDefs 岛表 + SaveData.branchRoll1/2 派定 + clearedSideIslandIds 通关态，
        // 当前岛直接走 QuestBarData.CurrentSideIsland 同一出口），不再列剧情目录。
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        var currentSide = QuestBarData.CurrentSideIsland();
        int total = SideIslandDefs.Count;
        int clearedCount = 0;
        var doneRows = new List<LogRow>();        // 已领取 → 沉底
        var claimableRows = new List<LogRow>();   // 已通关未领取 → 置顶
        for (int id = 1; id <= total; id++)
        {
            var isl = SideIslandDefs.Get(id);
            if (isl == null)
            {
                Debug.LogError("[AdventureLogUI] SideIslandDefs 缺岛 id=" + id);
                continue;
            }
            bool cleared = SideIslandDefs.IsCleared(id, data);
            if (cleared) clearedCount++;
            bool current = currentSide != null && currentSide.Value.islandId == id;
            // 2026-11-01 主人报「待派定什么玩意」：状态词改直白——没轮到的岛就是「未开启」
            bool claimed = cleared && QuestRewardClaim.IsClaimedSide(id);
            bool claimable = cleared && !claimed;
            string status = claimed ? "已领取"
                : cleared ? "已通关"
                : current ? "可挑战"
                : "未开启";
            // 【2026-11-12 同主线页口径】三档：已通关未领取置顶、未通关居中、已领取沉底。
            AddRow(claimable ? claimableRows : (claimed ? doneRows : rows), isl.name, status,
                "奖励 金币\u00d7" + isl.goldReward + "＋天赋石\u00d7" + isl.talentReward,
                !cleared && !current,
                cleared ? "已通关「" + isl.name + "」" : "通关「" + isl.name + "」",
                questId: id.ToString(), questMain: false,
                claimed: claimed, claimable: claimable);
        }
        rows.InsertRange(0, claimableRows);   // 已通关未领取置顶
        rows.AddRange(doneRows);              // 已领取沉底

        title = currentSide != null ? currentSide.Value.name : "支线岛";
        // 2026-11-01 主人拍板：副标题一行短话，别写「暂无待打支线」这类绕口文案
        desc = "支线简介";
        objective = currentSide != null
            ? "通关「" + currentSide.Value.name + "」（体力" + SideIslandDefs.SIDE_ISLAND_STAMINA_COST + "）"
            : "通关对应篇章后开启";
        progress = clearedCount + "/" + total;
    }

    void FillMonsters(out string title, out string desc, out string objective, out string progress, List<LogRow> rows)
    {
        var list = AdventureLogCatalog.Monsters;
        int unlocked = 0;
        AdventureLogCatalog.MonsterEntry current = default;
        bool hasCurrent = false;
        for (int i = 0; i < list.Length; i++)
        {
            var e = list[i];
            bool on = AdventureLogCatalog.MonsterUnlocked(e);
            if (on)
            {
                unlocked++;
                if (!hasCurrent) { current = e; hasCurrent = true; }
            }
            string tag = e.Kind == "首领" ? "【Boss】" : e.Kind;
            string status = on ? tag : (e.LaterChapter ? "后续层" : e.Unlock);
            if (e.Kind == "首领" && !on)
                status = status + " 【Boss】";
            // 【2026-11-11】标签带图鉴外号（外号就是本号的那两条不重复显示）
            string label = on ? e.Name : "？？？";
            if (on && !string.IsNullOrEmpty(e.Nickname) && e.Nickname != e.Name)
                label = e.Name + " · " + e.Nickname;
            AddRow(rows, label,
                status,
                on ? e.Desc + "\n" + e.Lore : (e.LaterChapter ? "在后续裂隙层中可解锁。" : "解锁条件：" + e.Unlock),
                !on,
                on ? e.Place : "尚未解锁");
        }
        title = hasCurrent ? current.Name : "怪物图鉴";
        desc = hasCurrent ? current.Desc + "\n" + current.Lore : "本版描述偏传闻与实地记录，不代表公会官方立场。";
        objective = hasCurrent ? current.Place : "在裂隙中遭遇并记录";
        progress = unlocked + "/" + list.Length;
    }

    void FillMerc(out string title, out string desc, out string objective, out string progress, List<LogRow> rows)
    {
        var list = AdventureLogCatalog.Mercs;
        int unlocked = 0;
        AdventureLogCatalog.MercEntry current = default;
        bool hasCurrent = false;
        for (int i = 0; i < list.Length; i++)
        {
            var e = list[i];
            bool on = AdventureLogCatalog.MercUnlocked(e);
            if (on)
            {
                unlocked++;
                if (!hasCurrent) { current = e; hasCurrent = true; }
            }
            string label = e.Name;
            if (!string.IsNullOrEmpty(e.Nickname))
                label = e.Name + " · " + e.Nickname;
            AddRow(rows, on ? label : "？？？",
                on ? e.Role : e.Unlock,
                on ? e.Desc + "\n" + e.Lore : "解锁条件：" + e.Unlock,
                !on,
                on ? e.Place : "尚未解锁");
        }
        string curTitle = "佣兵与角色";
        if (hasCurrent)
        {
            curTitle = current.Name;
            if (!string.IsNullOrEmpty(current.Nickname))
                curTitle = current.Name + " · " + current.Nickname;
        }
        title = curTitle;
        desc = hasCurrent ? current.Desc + "\n" + current.Lore : "剧情角色随主线解锁；酒馆招募后记入图鉴。";
        objective = hasCurrent ? current.Place : "在酒馆完成招募";
        progress = unlocked + "/" + list.Length;
    }

    void FillAchievement(out string title, out string desc, out string objective, out string progress, List<LogRow> rows)
    {
        AdventureLogAchievements.EvaluateAll();
        var list = AdventureLogCatalog.Achievements;
        // 【2026-11-07 主人拍板】已领取的条沉到列表最下面。
        // 【2026-11-13 修复】补「可领取置顶」一档，与主线/支线页三档口径一致：
        // 可领取 → 顶、其它（进行中/已完成未领）→ 中、已领取 → 底。先按原表顺序分三批，稳定合并。
        var claimedRows = new List<LogRow>();
        var claimableRows = new List<LogRow>();
        int unlocked = 0;
        int claimable = 0;
        AdventureLogCatalog.AchEntry current = default;
        bool hasCurrent = false;
        for (int i = 0; i < list.Length; i++)
        {
            var e = list[i];
            bool done = AdventureLogAchievements.IsCompleted(e.Id) || AdventureLogCatalog.AchUnlocked(e);
            bool claimed = AdventureLogAchievements.IsClaimed(e.Id);
            bool canClaim = AdventureLogAchievements.CanClaim(e.Id);
            if (done) unlocked++;
            if (canClaim) claimable++;
            if (done && !claimed) { current = e; hasCurrent = true; }
            else if (done && !hasCurrent) { current = e; hasCurrent = true; }

            string prog;
            if (claimed) prog = "已领取";
            else if (canClaim) prog = "可领取";
            else if (done) prog = "已完成";
            else prog = AdventureLogAchievements.FormatProgress(e.Id);

            // 2026-10-31 主人报「成就没写是什么、怎么做什么的」：行标题不再用？？？遮蔽，
            // 未完成成就直接显示名字；点击卡片 = 描述(分类+描述) / 目标(达成条件) / 进度(含计数)。
            string detail = done
                ? e.Desc + "\n奖励：" + AdventureLogAchievements.GetReward(e.Id).Label
                : e.Category + "　" + e.Desc;
            // 【2026-11-07 主人拍板】可领取的条右上角挂红点；已领取的条整条压暗，并排到最后面。
            // 【2026-11-13 修复】可领取的条归到 claimableRows，统一在列表顶部（与主线/支线页同口径）。
            AddRow(claimed ? claimedRows : (canClaim ? claimableRows : rows), e.Name, prog, detail, !done, e.Unlock, e.Id,
                claimed: claimed, claimable: canClaim);
        }
        rows.InsertRange(0, claimableRows);   // 可领取置顶（与主线/支线页同口径）
        rows.AddRange(claimedRows);           // 已领取沉底
        title = hasCurrent ? current.Name : "成就";
        desc = hasCurrent
            ? current.Desc
            : "成长、战斗、收集、养成、探索。达成后请在此领取奖励。";
        // 2026-10-31 校对：原先这里显示 AdventureLogMileage.FormatStatusLine()（里程状态，
        // 属世界页口径，放成就页错位）。2026-11-07 起改为下方「成就达成 x/y」。
        // 2026-11-07 主人拍板：当前目标改「成就达成 x/y」，进度并到同一行，
        // 可领重复数字不再拼在进度槽；只动这一处，其它页签进度不变。
        objective = "成就达成 " + unlocked + "/" + list.Length;
        progress = "";
    }

    void FillWorld(out string title, out string desc, out string objective, out string progress, List<LogRow> rows)
    {
        var list = AdventureLogCatalog.World;
        int unlocked = 0;
        AdventureLogCatalog.WorldEntry current = default;
        bool hasCurrent = false;
        for (int i = 0; i < list.Length; i++)
        {
            var e = list[i];
            bool on = AdventureLogCatalog.WorldUnlocked(e);
            if (on)
            {
                unlocked++;
                if (!hasCurrent) { current = e; hasCurrent = true; }
            }
            // 2026-11-01 主人报「点条后信息不对（组织/组织）」：行目标槽原先也放 Category，
            // 与右侧状态字同词重复。改为显示解锁/来源条件（如「通关第一章后解锁」），
            // 右侧状态字保持分类（世界观/组织/地点/物品）。
            AddRow(rows, on ? e.Name : "？？？",
                on ? e.Category : e.Unlock,
                on ? e.Desc + "\n" + e.Flavor : "解锁条件：" + e.Unlock,
                !on,
                on ? e.Unlock : "尚未解锁", null, i);
        }
        title = hasCurrent ? current.Name : "世界图鉴";
        desc = hasCurrent ? current.Desc + "\n" + current.Flavor : "世界观、地点、组织、物品与传说。";
        // 2026-11-01 主人报「信息还是不对」：
        // ① 「当前目标」原先放当前条目的分类（组织/世界观），与目标槽语义不符 ——
        //    改为第一个未解锁条目的达成条件（与主线/支线页同口径），集齐后「世界记录已集齐」。
        // ② 进度槽原先拼碎片清单换行文本（碎片0…），窄框装不下挤成一团 —— 只留 x/y；
        //    碎片/里程在世界页签的 Phase3 面板里已有展示。
        objective = NextGoal(list, AdventureLogCatalog.WorldUnlocked, e => e.Unlock)
                    ?? "世界记录已集齐";
        progress = unlocked + "/" + list.Length;
    }

    static void AddRow(List<LogRow> rows, string title, string progress, string detail, bool locked,
        string objective, string achId = null, int worldIndex = -1,
        string questId = null, bool questMain = false, bool claimed = false, bool claimable = false)
    {
        rows.Add(new LogRow { Title = title, Progress = progress, Detail = detail,
            Objective = objective, Locked = locked, AchId = achId, WorldIndex = worldIndex,
            QuestId = questId, QuestMain = questMain, Claimed = claimed, Claimable = claimable });
    }

    /// <summary>第一个未达成条目的目标文案；全部达成返回 null。</summary>
    static string NextGoal<T>(T[] list, Func<T, bool> reached, Func<T, string> goal)
    {
        for (int i = 0; i < list.Length; i++)
            if (!reached(list[i]))
                return goal(list[i]);
        return null;
    }

    // 2026-10-31 主人报「这些字有点小」：只调字号不动框（字号属允许项）。
    // 2026-11-01 主人再报「字还是有点小」：整体再上一档 —— 图上标题 22→26、
    // 图上描述 20→24、当前目标正文 22→24、当前目标小标 16→18、行任务名 22→24、
    // 行状态字 18→20（20 为「首次击败森林守护者」这类长条件折行的上限，不再加）。
    void ApplyReadableFontSizes()
    {
        var paperT = transform.Find("Root/Frame/Paper");
        if (paperT == null) return;
        SetFontSize(paperT.Find("ActiveCard/ActiveTitle"), 26);
        SetFontSize(paperT.Find("ActiveCard/ActiveDesc"), 24);
        SetFontSize(paperT.Find("ActiveCard/Art/Objective"), 24);
        // 【2026-12-30 主人报「当前目标进度数字太小、还在右下角 / 没和左边字对齐」】字号对齐 24，
        // 纵向锚点中心 0.5 与 Objective（单点锚点 y=0.5）同一水平线，靠右对齐。
        var activeProg = paperT.Find("ActiveCard/Art/Progress");
        SetFontSize(activeProg, 24);
        if (activeProg is RectTransform progRt)
        {
            progRt.anchorMin = new Vector2(0.66f, 0.25f);
            progRt.anchorMax = new Vector2(0.96f, 0.75f);
            progRt.offsetMin = progRt.offsetMax = Vector2.zero;
        }

        // 「当前目标」小节标：节点名是 Text (Legacy) 且预制体文案写死，按文案找更稳。
        var card = paperT.Find("ActiveCard");
        if (card != null)
        {
            var texts = card.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
                if (texts[i] != null && texts[i].text == "当前目标")
                    texts[i].fontSize = 18;
        }

        // 行模板（已完成）：任务名。从列表 Content 下找，避免撞上
        // Paper1 里隐藏的同名模板（PrepareDoneTemplate 已把可见那份挂到 Content）。
        var done = _listContent != null ? _listContent.Find("已完成") : null;
        if (done != null)
        {
            SetFontSize(done.Find("Objective"), 24);
            var prog = done.Find("Progress")?.GetComponent<Text>();
            if (prog != null && !prog.resizeTextForBestFit) prog.fontSize = 20;
        }
    }
}
