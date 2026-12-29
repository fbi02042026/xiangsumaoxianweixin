using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

#if UNITY_EDITOR
using UnityEditor;
#endif

// 冒险界面 partial —— 2026-10-18 由 AdventureUI.cs 纯位移拆出（无逻辑改动）
// 职责：关卡详情面板与怪物图鉴（详情文案刷新、敌人图标、怪物信息弹窗及定位）
public partial class AdventureUI
{

    void RefreshDetailPanel()
    {
        bool main = _selectedMode == 0;
        bool activity = IsActivityMode(_selectedMode);
        bool endless = IsEndlessMode(_selectedMode);
        bool playable = main || activity || endless;
        if (stageNameLabel != null)
        {
            if (activity)
                stageNameLabel.text = _selectedActivityKind == ActivityDungeonKind.Badge ? "徽记副本"
                                    : _selectedActivityKind == ActivityDungeonKind.Scroll ? "卷轴副本"
                                    : _selectedActivityKind == ActivityDungeonKind.Gift ? "礼物副本"
                                    : "金币副本";
            else if (endless) stageNameLabel.text = "无限裂隙";
            else if (main)
            {
                // 【2026-12-03 主人「不是全换成新章节玩法了吗，第4关是哪来的」】
                // 主线已整章改为格子地图玩法：信息面板标题不再写「第N关 / 第N关 关名」。
                // 【12-05 主人「这个应该带上第1章」】标题带章号：GetChapterTitleText
                // （「第一章  暮影森林」），与 Newstage 章节条同源；牌宽 209.5 放得下，字号不动。
                stageNameLabel.text = GameConfig.GetChapterTitleText(_selectedChapter);
            }
            else stageNameLabel.text = ModeLabel(_selectedMode);
        }
        if (stageDescLabel != null)
        {
            if (activity)
            {
                // 【2026-10-23 拍板「活动副本一拆二」+ 2026-10-24 主人拍板】
                // 金币=周一/三/六；徽记=周二/四/日；卷轴=周五（通关第 3 章开启）；
                // 三本每日各 2 次，金币/徽记每次 10 体力、卷轴 15 体力；
                // 产出只按难度定死不跟章节：金 500/800/1200、徽记按难度掷档、
                // 卷轴 普通3-5普通/困难+0-1高级/噩梦1-3高级（2026-10-24 主人拍板）
                int gold = GameConfig.GetGoldDungeonClearGold(_selectedChapter, _selectedDiff);
                stageDescLabel.text = _selectedActivityKind == ActivityDungeonKind.Badge
                    ? "通关获得随机佣兵徽记。每周二、四、日开放，每日 2 次。"
                    : _selectedActivityKind == ActivityDungeonKind.Scroll
                    ? "通关获得招募卷轴，难度越高出高级卷轴。每周五开放，每日 2 次。"
                    : _selectedActivityKind == ActivityDungeonKind.Gift
                    ? "通关获得好感礼物，难度越高掉得越多。每周六开放，每日 2 次。"
                    : $"怪物只掉金币。通关获得 {gold} 金币。每周一、三、六开放，每日 2 次。";
            }
            else if (endless)
            {
                // 无限裂隙详情：剩余次数 / 保存点 / 下次起始层（2026-10-17 主人拍板）
                // 【2026-11-02 主人拍板「每 10 层一个保存点」】文案点明存档粒度，否则玩家打完 5 层 BOSS
                // 会以为该存了却没存（小 BOSS 只当节奏爆点，不存档）。
                var data = SaveSystem.Instance?.Data;
                int left = EndlessRiftRules.TriesLeft(data);
                int checkpoint = EndlessRiftRules.CheckpointOf(data?.endlessRiftClearedStage ?? 0);
                stageDescLabel.text =
                    $"今日剩余 {left}/{GameConfig.ENDLESS_DAILY_TRIES} 次，每层存档。\n" +
                    $"已通关第 {checkpoint} 层，下次从第 {checkpoint + 1} 层开始。";
            }
            else if (main)
            {
                // 【2026-12-03 主人「全部换成新的章节玩法」】删掉「本章第 N 关-第 M 关」小关区间提示，
                // 格子地图一章一张图，信息只留章节介绍（GetChapterIntro 唯一出口）。
                stageDescLabel.text = GetChapterIntro(_selectedChapter);
            }
            else
                stageDescLabel.text = $"{ModeLabel(_selectedMode)}即将开放。";
        }

        if (staminaCostLabel != null)
        {
            string cost = (endless ? StaminaSystem.ENDLESS_RIFT_COST
                         : activity ? ActivityDungeonRules.EntryStaminaCost(_selectedActivityKind)
                         : StaminaSystem.ADVENTURE_COST).ToString();
            if (_staminaCostText == null)
                _staminaCostText = staminaCostLabel.transform.Find("Cost")?.GetComponent<Text>();
            if (_staminaCostText != null)
            {
                // 【2026-10-24 主人新布局】消耗值独立在子节点 Cost（预制体默认 "X10"）：
                // 有数字原位替换（保留主人 "X" 前缀样式），没数字整写消耗值；父节点「消耗体力」标签不动
                string t = _staminaCostText.text;
                var sb = new System.Text.StringBuilder();
                bool replaced = false;
                for (int i = 0; i < t.Length; i++)
                {
                    if (char.IsDigit(t[i]))
                    {
                        if (!replaced) { sb.Append(cost); replaced = true; }
                        while (i + 1 < t.Length && char.IsDigit(t[i + 1])) i++;
                    }
                    else sb.Append(t[i]);
                }
                _staminaCostText.text = replaced ? sb.ToString() : cost;
            }
            else
                staminaCostLabel.text = "消耗体力  " + cost;   // 无 Cost 子节点（Build 自建 UI）走旧整写
        }

        if (remainChancesLabel != null)
            remainChancesLabel.text = FormatRemainChances(playable, main, activity);

        EnsureStaminaCostIcon();
        RefreshEnemyIcons();
        RefreshTeamIcons();
        RefreshDropIcons();
        // 【2026-11-02 主人拍板】重置进度钮（只在无限裂隙详情显示，每周 1 次）
        RefreshEndlessResetButton(endless);
        // 【2026-12-20】关卡入口「推荐战力」行（2026-12-27 扩展覆盖主线/活动/无限，不动 prefab）
        // 【2026-12-29】我方战力一并在本行并排显示（不再单独调用），见 RefreshRecommendedPower 内部
        RefreshRecommendedPower();
    }

    // 【2026-12-20】主线关卡入口推荐战力：主人预制体手加的 Text「推荐战力」（根级子节点）；
    // 找不到该节点才走旧兜底（DetailPanel 里新建 RecommendedPower 贴开始冒险按钮上方）。
    Text _recPowerLabel;
    RectTransform _startBtnRt;   // 缓存「开始冒险」按钮，整行（推荐+我方）每次按它几何重算落位
    Color _recPowerBaseColor = new Color(1f, 0.92f, 0.7f);   // 非不足时的原色（不足变红后恢复用）
    bool _recPowerBaseCaptured;

    /// <summary>
    /// 【2026-12-27 主人拍板「按关显示」】当前选中章节的「当前关」下标（0 起）：
    /// 复用 <see cref="FirstUnclearedStage"/>（与章内宝箱节点 / 进本同一真源，精确查单关 key、已做难度隔离）；
    /// 全通时钳到末关。冒险页推荐战力 / 确认框统一走本函数，不另写一份进度判断。
    /// </summary>
    int CurrentStage0ForRecommend()
    {
        int total = ActProgressionDefs.SubsPerGrandOf(_selectedChapter);
        var data = SaveSystem.Instance?.Data;
        int stage1 = FirstUnclearedStage(_selectedChapter, total, data, _selectedDiff);
        return Mathf.Clamp(stage1 - 1, 0, Mathf.Max(0, total - 1));
    }

    /// <summary>
    /// 【2026-12-27 主人「不止主线 其他的支线还有活动 无限都要加」】冒险页当前选中玩法的换算上下文：
    /// 主线 = 当前未通关关（FirstUnclearedStage - 1）；活动副本 = 选中横条种类 + 选中难度；
    /// 无限裂隙 = 下次进入层（EndlessRiftRules.StartStage）；支线岛 / 羁绊本在各自入口处理。
    /// </summary>
    EnemyPowerCalc.EnemyPowerContext SelectedEnemyPowerContext()
    {
        if (IsActivityMode(_selectedMode))
            return EnemyPowerCalc.EnemyPowerContext.ActivityDungeon(_selectedActivityKind, _selectedDiff);
        if (IsEndlessMode(_selectedMode))
            return EnemyPowerCalc.EnemyPowerContext.EndlessRift(EndlessRiftRules.StartStage());
        return EnemyPowerCalc.EnemyPowerContext.MainStage(
            _selectedChapter, CurrentStage0ForRecommend(), _selectedDiff);
    }

    /// <summary>
    /// 【2026-12-27 自检】当前选中槽位是否有可换算的敌方战力上下文：
    /// 主线 / 活动副本 / 无限裂隙三类有效；占位槽（每日副本 / 世界 BOSS）返回 false ——
    /// 否则 SelectedEnemyPowerContext 会兜底成主线，把主线某关的推荐战力错标到未开放玩法上。
    /// </summary>
    bool HasEnemyPowerContext()
    {
        if (IsActivityMode(_selectedMode))
            return _selectedActivityKind >= ActivityDungeonKind.Gold && _selectedActivityKind <= ActivityDungeonKind.Gift;
        if (IsEndlessMode(_selectedMode)) return true;
        return IsMainMode(_selectedMode);
    }

    /// <summary>
    /// 【2026-12-27 按关显示 + 全模式覆盖】关卡入口「推荐战力」（冒险下面的 DetailPanel，位于「冒险入口」标签右侧）：
    /// 推荐值 = <see cref="EnemyPowerCalc.RecommendedPower"/>（当前玩法敌方战力 / 0.75，随怪物表与难度实时换算）；
    /// 对比口径 = <see cref="PowerCalc.TownTeamPower"/>（城镇出战总战力：主角含装备 + 上阵技能 + 队伍佣兵）；
    /// 【2026-12-26 主人拍板】只有红色本身表示战力不足，数值后不再加「· 战力不足」字样；
    /// 不足判据 = <see cref="EnemyPowerCalc.IsPowerInsufficient"/>（我方 &lt; 敌方临界线，或 Boss 单发 ≥ 50% 有效血）；
    /// 取不到推荐值时整行隐藏。
    /// </summary>
    void RefreshRecommendedPower()
    {
        if (_recPowerLabel == null) _recPowerLabel = EnsureRecommendedPowerLabel();
        // 每次重取按钮几何（缓存复用），整行落位幂等
        _startBtnRt = FindStartBtnRt();

        // 【2026-12-27 自检】取不到上下文 / 推荐值 / 我方战力（存档未就绪时 TownTeamPower=0）→ 整行隐藏，
        // 不再出现「推荐战力 400」配「战力 0」却不标红的误导组合。
        bool valid = HasEnemyPowerContext();
        int my = valid ? PowerCalc.TownTeamPower() : 0;
        int rec = valid ? EnemyPowerCalc.RecommendedPower(SelectedEnemyPowerContext()) : 0;
        bool show = rec > 0 && my > 0;
        // 【2026-12-29 主人拍板】我方战力放回左侧（原 prefab「推荐战力」节点位置，见 _myPowerLabel）；
        // 推荐战力独占按钮正上方一行。我方战力跟随推荐行同显隐。
        // 【2026-12-29 P2】先收放我方战力再判推荐文本节点：推荐标签建不起来时也不会残留上一屏的我方战力。
        RefreshMyPower(show);
        if (_recPowerLabel == null) return;
        if (_recPowerLabel.gameObject.activeSelf != show) _recPowerLabel.gameObject.SetActive(show);
        if (!show) return;

        var ctx = SelectedEnemyPowerContext();
        bool low = EnemyPowerCalc.IsPowerInsufficient(ctx, my, out _);
        // 【2026-12-29 主人「推荐战力改成一行 不要两行」】单行「推荐战力 258」；不足只靠红色表达，不加字。
        _recPowerLabel.text = $"推荐战力 {rec}";
        // 预制体节点保留主人摆的颜色，只在战力不足时变红；兜底节点按原口径补色。
        if (low) _recPowerLabel.color = new Color(1f, 0.42f, 0.32f);
        else _recPowerLabel.color = _recPowerBaseCaptured ? _recPowerBaseColor : new Color(1f, 0.92f, 0.7f);
        // 推荐战力落到按钮正上方一行（落位见 PlacePowerRow）
        PlacePowerRow();
    }

    /// <summary>找到「开始冒险」按钮 RectTransform（DetailPanel/难度/StartBtn，兜底 DetailPanel/StartBtn）。
    /// 【2026-12-29 修】不从 label 的 parent 反查（RecommendedPower 与 StartBtn 是兄弟节点，
    /// parent.Find 找不到兄弟），直接从 DetailPanel 根节点逐级查找，保证按钮几何恒取得到。</summary>
    RectTransform FindStartBtnRt()
    {
        var detail = transform.Find("DetailPanel");
        if (detail == null)
        {
            var right = transform.Find("RightContent");
            if (right != null) detail = right.Find("DetailPanel");
        }
        if (detail == null) return null;
        var startBtn = detail.Find("难度/StartBtn") ?? detail.Find("StartBtn");
        return startBtn as RectTransform;
    }

    /// <summary>
    /// 【2026-12-29 主人红圈定位】推荐战力单行居中于「开始冒险」按钮正上方一行：
    /// 行底边贴按钮顶边 + <see cref="RecPowerBtnGap"/>；宽对齐按钮、pivot 底边中心、水平居中。
    /// 幂等：每次 Refresh 按按钮几何重算，不累积。
    /// </summary>
    void PlacePowerRow()
    {
        var startRt = _startBtnRt;
        var recRt = _recPowerLabel != null ? _recPowerLabel.rectTransform : null;
        if (startRt == null || recRt == null) return;

        float rowW = Mathf.Max(1f, startRt.rect.width);
        // 行底边 = 按钮顶边 + 间隙；【2026-12-29 修】StartBtn 自带 0.82 缩放，rect.height 未含缩放会偏高
        float btnTopY = startRt.anchoredPosition.y + startRt.rect.height * startRt.localScale.y;
        float rowBaseY = btnTopY + RecPowerBtnGap;

        // 推荐战力：整宽居中一行（pivot 底边中心，锚点与按钮一致保证水平居中对齐按钮中心）
        recRt.anchorMin = startRt.anchorMin;
        recRt.anchorMax = startRt.anchorMax;
        recRt.pivot = new Vector2(0.5f, 0f);
        recRt.sizeDelta = new Vector2(rowW, RecPowerRowHeight);
        recRt.anchoredPosition = new Vector2(
            startRt.anchoredPosition.x,
            rowBaseY);
    }

    /// <summary>
    /// 【2026-12-20 主人「点击冒险战力不足弹提示」+ 12-27 扩展全模式】当前玩法战力不足
    /// （与 RefreshRecommendedPower 同一口径：<see cref="EnemyPowerCalc.IsPowerInsufficient"/>）→
    /// OnStartBattle 先弹「是否继续挑战」确认框。
    /// </summary>
    bool IsPowerBelowRecommended()
    {
        if (!HasEnemyPowerContext()) return false;
        return EnemyPowerCalc.IsPowerInsufficient(
            SelectedEnemyPowerContext(), PowerCalc.TownTeamPower(), out _);
    }

    /// <summary>
    /// 【2026-12-20 主人「把推荐战力放到开始冒险的按钮正上方，再大点」】锚点从「难度选择」标签右侧
    /// 改为「开始冒险」按钮（DetailPanel/难度/StartBtn）正上方一格：宽度对齐按钮、字号比按钮文字大
    /// <see cref="RecPowerFontBonus"/> 号、居中对齐。幂等：每次 Refresh 按 StartBtn 几何重算位置，
    /// 不累积；不动 prefab 任何节点。战力不足红字见 RefreshRecommendedPower。
    /// </summary>
    const float RecPowerBtnGap = 18f;     // 推荐战力底边与开始冒险按钮顶边的间隙（12-29 主人红圈：要明显悬浮在按钮上方，6px 会跟金底糊一起）
    const int RecPowerFontBonus = 6;      // 字号比按钮文字大 6 号
    const float RecPowerRowHeight = 36f; // 行高（字号加大后跟 36）

    /// <summary>
    /// 【2026-12-29 主人拍板「我方战力放到原来推荐战力那，推荐战力改成一行」】
    /// 推荐战力不再接主人 prefab 手摆的「推荐战力」节点（那个节点改给我方战力原位显示，见 EnsureMyPowerLabel），
    /// 改为代码新建 RecommendedPower 单行居中于「开始冒险」按钮正上方：宽对齐按钮、字号比按钮文字大
    /// <see cref="RecPowerFontBonus"/> 号、水平居中。幂等：每次 Refresh 按 StartBtn 几何重算位置，不累积。
    /// </summary>
    Text EnsureRecommendedPowerLabel()
    {
        var detail = transform.Find("DetailPanel");
        if (detail == null)
        {
            var right = transform.Find("RightContent");
            if (right != null) detail = right.Find("DetailPanel");
        }
        if (detail == null) return null;
        var startBtn = detail.Find("难度/StartBtn") ?? detail.Find("StartBtn");
        if (startBtn == null) return null;
        var startRt = startBtn.GetComponent<RectTransform>();
        if (startRt == null) return null;

        Transform existing = detail.Find("RecommendedPower");
        if (existing == null)
        {
            var go = new GameObject("RecommendedPower", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(startRt.parent, false);
            existing = go.transform;
        }

        var t = existing.GetComponent<Text>();
        if (t == null) return null;
        // 【2026-12-29 修】StartBtn 自身无 Text（文字在子节点 Lbl 上），只 GetComponent<Text>() 会拿到 null
        // → font 为空整段不渲染（按钮上方看不到推荐战力）。改为含子节点查找。
        var srcText = startRt.GetComponent<Text>() ?? startRt.GetComponentInChildren<Text>(true);
        if (srcText != null)
        {
            t.font = srcText.font;
            // 【2026-12-29 主人「推荐战力太大了 缩小一半」】原字号（按钮文字 + RecPowerFontBonus）减半
            t.fontSize = Mathf.Max(1, Mathf.RoundToInt((srcText.fontSize + RecPowerFontBonus) * 0.5f));
            t.color = srcText.color;
        }
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        // 非不足时暖白，不足时红（推荐战力自身口径）
        _recPowerBaseColor = t.color;
        _recPowerBaseCaptured = true;
        return t;
    }

    /// <summary>
    /// 【2026-12-29】我方战力 = 主人 prefab 手摆的「推荐战力」节点（原位左侧，位置/字号/颜色一律不动，
    /// 只把文本换成我方战力）。运行时把它挪进 DetailPanel（跟面板同倍率缩放）；找不到该节点则不显示。
    /// </summary>
    Text EnsureMyPowerLabel()
    {
        Transform prefabNode = transform.Find("DetailPanel/推荐战力") ?? transform.Find("推荐战力");
        if (prefabNode == null) return null;
        var txt = prefabNode.GetComponent<Text>();
        if (txt == null) return null;

        var detail = transform.Find("DetailPanel");
        if (detail == null)
        {
            var right = transform.Find("RightContent");
            if (right != null) detail = right.Find("DetailPanel");
        }
        // 跟面板同倍率缩放（与原推荐战力节点同一修法）
        if (detail != null && prefabNode.parent != detail)
            prefabNode.SetParent(detail, true);
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.raycastTarget = false;
        return txt;
    }

    /// <summary>
    /// 「剩余次数」栏（DetailPanel/you/Chances）。
    /// 主线一关一次（2026-10-29 主人拍板「未通关和已通关」）：当前关没打过=未通关，
    /// 选中的章整章通关（当前关号被钳到最后一个已通关）=已通关；
    /// 金币/徽记/卷轴副本每日各 2 次（2026-10-24 主人拍板「都是2次」），显示今日真值 x/2。
    /// 无限裂隙（2026-11-10）：显示 TriesLeft 真值 x/2，不再硬编码 "0" —— 显示 0 却还能进本就是这么来的。
    /// 裂隙的次数在【进本】时扣 1 次、通关不扣（2026-11-14 拍板「一次进本死亡再出来算一次」），
    /// 见 EndlessRiftRules.TryConsumeEnter；ConsumeStageClear 恒返回 true 只为续层链保留。
    /// </summary>
    string FormatRemainChances(bool playable, bool main, bool activity)
    {
        if (!playable) return "0";
        if (main)
        {
            // 面板标题永远指向「当前关 = 第一个未通关」（2026-10-29 修：精确查单关，不再用最大通关号推断）：
            // 标题那关已通关 ⇔ 该章全部通关（第一个未通关超出范围 = 整章通完，标题显示 1-5 且 5 是通关关）
            int chapterTotal = ChapterSubTotal(_selectedChapter, SaveSystem.Instance?.Data);
            int cur = FirstUnclearedStage(_selectedChapter, chapterTotal, SaveSystem.Instance?.Data, _selectedDiff);
            return cur > chapterTotal ? "已通关" : "未通关";
        }
        if (activity)
            return $"{ActivityDungeonRules.TriesLeft(SaveSystem.Instance?.Data, _selectedActivityKind)}/{ActivityDungeonRules.DAILY_TRIES}";
        if (IsEndlessMode(_selectedMode))
            return $"{EndlessRiftRules.TriesLeft(SaveSystem.Instance?.Data)}/{GameConfig.ENDLESS_DAILY_TRIES}";
        return "0";
    }
    void EnsureStaminaCostIcon()
    {
        if (_staminaCostIcon == null && staminaCostLabel != null)
        {
            _staminaCostIcon = staminaCostLabel.transform.Find("tiliicon")?.GetComponent<Image>();
            if (_staminaCostIcon == null)
                _staminaCostIcon = staminaCostLabel.GetComponentInChildren<Image>(true);
        }
        if (_staminaCostIcon == null) return;
        var sp = LoadStaminaIconSprite();
        if (sp == null) return;
        _staminaCostIcon.sprite = sp;
        _staminaCostIcon.preserveAspect = true;
        _staminaCostIcon.color = Color.white;
    }

    /// <summary>
    /// 【2026-12-04 主人新结构】DetailPanel/玩家信息 = 当前玩家队伍：主角 + 出战佣兵队列。
    /// 槽位 = 佣兵Icons 下 Icon0..IconN（图在子节点 Icon 上，与敌人槽同构）；
    /// 成员不足的槽隐藏。
    /// 【2026-12-27】名单改走 <see cref="MercHireSession.GetDeployedMercHireIds"/>（mercDrawPool），
    /// 与「我方战力」PowerCalc.TownTeamPower 及战斗开局播种同一真源：只显示在阵佣兵，
    /// 不再读回城即清空的 hiredMercs，也不再拿「已解锁但未上阵」凑头像。
    /// </summary>
    void RefreshTeamIcons()
    {
        if (teamIconContainer == null) return;
        var slots = new List<Transform>();
        for (int i = 0; i < teamIconContainer.childCount; i++)
        {
            var c = teamIconContainer.GetChild(i);
            if (c.name.IndexOf("Icon", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
            slots.Add(c);
        }
        if (slots.Count == 0) return;

        var members = new List<Sprite>();
        var shownIds = new HashSet<string>();
        if (MercenaryManager.Instance != null)
        {
            var hero = MercenaryManager.Instance.GetPlayerIcon();
            if (hero != null) members.Add(hero);
        }
        var deployed = MercHireSession.GetDeployedMercHireIds();
        for (int i = 0; i < deployed.Count && members.Count < slots.Count; i++)
        {
            string id = deployed[i];
            if (string.IsNullOrEmpty(id) || shownIds.Contains(id)) continue;
            shownIds.Add(id);
            var sp = MercenaryManager.Instance != null ? MercenaryManager.Instance.GetHeadPortrait(id) : null;
            if (sp != null) members.Add(sp);
        }

        for (int i = 0; i < slots.Count; i++)
        {
            bool on = i < members.Count;
            if (!on) { slots[i].gameObject.SetActive(false); continue; }
            if (!slots[i].gameObject.activeSelf) slots[i].gameObject.SetActive(true);
            var portrait = FindPortraitImage(slots[i]);
            if (portrait != null)
            {
                portrait.sprite = members[i];
                portrait.color = Color.white;
                portrait.preserveAspect = true;
            }
        }
    }

    /// <summary>
    /// 【2026-12-29 主人拍板「我方战力放到原来推荐战力那 + 要两行：第一行字、第二行数」】
    /// 我方战力（<see cref="PowerCalc.TownTeamPower"/>）复用主人 prefab 手摆的「推荐战力」节点
    /// （原位左侧，位置/字号/颜色一律不动，见 <see cref="EnsureMyPowerLabel"/>），
    /// 文本为两行「我方战力\n数值」；不再新建对象、不再跟推荐战力并排。跟随推荐行同显隐。
    /// </summary>
    Text _myPowerLabel;

    /// <summary>【2026-12-27】局外装备变化（洗练 / 换上·替换）后刷新冒险页「我方战力」数字（仅页面在屏时）；
    /// 未打开时空操作，下次 RefreshRecommendedPower 自然重算。</summary>
    public static void RefreshPowerIfOpen()
    {
        if (Instance != null && Instance.gameObject.activeInHierarchy)
            Instance.RefreshMyPowerRowTextOnly();
    }

    /// <summary>只更新我方战力数字（装备变化后热刷新）；标签还没接则跳过，等下次整行刷新。
    /// 文本保持与 RefreshMyPower 同一两行版式（「我方战力\n数值」），避免热刷新时从两行跳回单行。</summary>
    void RefreshMyPowerRowTextOnly()
    {
        if (_myPowerLabel != null)
            _myPowerLabel.text = $"我方战力\n{PowerCalc.TownTeamPower()}";
    }

    void RefreshMyPower(bool rowVisible)
    {
        if (_myPowerLabel == null) _myPowerLabel = EnsureMyPowerLabel();
        // 找不到 prefab 节点就不显示（不新建兜底）
        if (_myPowerLabel == null) return;

        // 显隐跟推荐行走
        if (_myPowerLabel.gameObject.activeSelf != rowVisible)
            _myPowerLabel.gameObject.SetActive(rowVisible);
        if (!rowVisible) return;

        // 【2026-12-29 主人拍板「我方战力要两行：第一行字、第二行数」】
        // 保持原节点在左下角原位，位置/字号/颜色一律不动，只把文本拆成两行：
        // 第一行「我方战力」、第二行数值（\n 换行，水平对齐沿用预制体原值）。
        _myPowerLabel.text = $"我方战力\n{PowerCalc.TownTeamPower()}";
        // 【2026-12-29 主人「我方战力还是没有和按钮对齐」】垂直中心对齐「开始冒险」按钮（水平保持 prefab 左侧原位）
        PlaceMyPowerLabel();
    }

    /// <summary>
    /// 【2026-12-29】把「我方战力」标签的垂直中心对齐到「开始冒险」按钮的视觉中心（含按钮 0.82 缩放），
    /// 水平坐标沿用 prefab 左侧原位不动。幂等：每次 Refresh 按按钮几何重算。
    /// </summary>
    void PlaceMyPowerLabel()
    {
        var myRt = _myPowerLabel != null ? _myPowerLabel.rectTransform : null;
        if (myRt == null) return;
        if (_startBtnRt == null) _startBtnRt = FindStartBtnRt();
        var startRt = _startBtnRt;
        var parent = myRt.parent as RectTransform;
        if (startRt == null || parent == null) return;

        // 按钮视觉中心（TransformPoint 含缩放）换到标签父级本地坐标
        Vector3 btnCenterWorld = startRt.TransformPoint(startRt.rect.center);
        Vector3 local = parent.InverseTransformPoint(btnCenterWorld);
        Vector3 lp = myRt.localPosition;
        myRt.localPosition = new Vector3(lp.x, local.y, lp.z);
    }

    void RefreshEnemyIcons()
    {
        _previewMonsters.Clear();
        if (enemyIconContainer == null) return;

        if (_bossTag == null)
        {
            var bt = enemyIconContainer.Find("BOSS");
            if (bt != null) _bossTag = bt.GetComponent<Text>();
        }

        var slots = new List<Transform>();
        for (int i = 0; i < enemyIconContainer.childCount; i++)
        {
            var c = enemyIconContainer.GetChild(i);
            if (c.name == "BOSS" || c.GetComponent<Text>() != null && c.name.IndexOf("Icon", System.StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            slots.Add(c);
        }

        List<MonsterConfig> all = null;
        if (IsModePlayable(_selectedMode) && ConfigManager.Instance != null)
        {
            // 活动副本（2026-10-24 主人拍板）：战斗场景固定题材章（金=森林/徽=亡灵/卷=洞穴），预览怪跟场景走
            int previewChapter = IsActivityMode(_selectedMode)
                ? ActivityDungeonRules.SceneChapter(_selectedActivityKind)
                : _selectedChapter;
            all = ConfigManager.Instance.GetChapterPreviewMonsters(previewChapter);
        }
        if (all == null) all = new List<MonsterConfig>();

        // 【2026-12-26 主人拍板「第一关不可能有这些怪」】主线敌人预览改为「当前关实际出怪」：
        // 与 ConfigManager.GetAvailableSpriteIndices / GetWaveMonsterPool 同一真源——
        // 按当前未通关关 + 解锁档 + 每只怪的 minWave/unlockClearCount 过滤，非 Boss 关不显示 Boss。
        // 例：第 1 章第 1 关（通关 0 次）只出 1~2 号怪（森野蘑菇 / 喷孢蘑菇），不再摆出石灵等后期怪与 Boss。
        // 活动副本 / 无限裂隙维持原「整章预览」口径不动。
        if (IsMainMode(_selectedMode) && ConfigManager.Instance != null)
        {
            int chapterTotal = ChapterSubTotal(_selectedChapter, SaveSystem.Instance?.Data);
            int cur = FirstUnclearedStage(_selectedChapter, chapterTotal, SaveSystem.Instance?.Data, _selectedDiff);
            int stageIdx0 = Mathf.Clamp(cur - 1, 0, Mathf.Max(0, chapterTotal - 1));
            int bossKind = ActProgressionDefs.BossKindOfStage(stageIdx0);
            int clearCount = ChapterManager.Instance != null
                ? ChapterManager.Instance.GetChapterClearCount(_selectedChapter) : 0;
            var normalIdx = ConfigManager.Instance.GetAvailableSpriteIndices(_selectedChapter, stageIdx0, false);
            var bossIdx = bossKind != 0
                ? ConfigManager.Instance.GetAvailableSpriteIndices(_selectedChapter, stageIdx0, true)
                : new List<int>();
            var filtered = new List<MonsterConfig>();
            for (int i = 0; i < all.Count; i++)
            {
                var m = all[i];
                if (stageIdx0 < m.minWave || clearCount < m.unlockClearCount) continue;
                if (m.isBoss)
                {
                    if (bossKind == 0 || !bossIdx.Contains(m.spriteIndex)) continue;
                }
                else if (!normalIdx.Contains(m.spriteIndex)) continue;
                filtered.Add(m);
            }
            // Boss 关按实战取唯一 Boss（小 Boss=10 号 xiaoboss，大 Boss=本章可取的最大编号，同 WavePlanner.Picks）
            if (bossKind != 0)
            {
                MonsterConfig boss = null;
                for (int i = 0; i < filtered.Count; i++)
                {
                    if (!filtered[i].isBoss) continue;
                    if (boss == null || filtered[i].spriteIndex > boss.spriteIndex) boss = filtered[i];
                }
                filtered.RemoveAll(m => m.isBoss);
                if (boss != null) filtered.Add(boss);
            }
            all = filtered;
        }

        // 【12-04 主人「敌人信息怎么没显示 boss」】预览怪按 isBoss 排序、Boss 在最后，
        // 旧口径直接取前 slots.Count 只 → 4 个槽全被小怪占满，Boss 永远进不了预览。
        // 改为固定留最后一槽给 Boss：先塞小怪到 slots.Count-1，再补 Boss（有才补）。
        int normalSlots = Mathf.Max(0, slots.Count - 1);
        int normalCount = 0;
        for (int i = 0; i < all.Count && normalCount < normalSlots; i++)
        {
            if (all[i].isBoss) continue;
            _previewMonsters.Add(all[i]);
            normalCount++;
        }
        for (int i = 0; i < all.Count; i++)
        {
            if (!all[i].isBoss) continue;
            _previewMonsters.Add(all[i]);
            break;
        }

        Transform bossSlot = null;
        for (int i = 0; i < slots.Count; i++)
        {
            bool on = i < _previewMonsters.Count;
            slots[i].gameObject.SetActive(on);
            if (!on) continue;
            var cfg = _previewMonsters[i];
            var portrait = FindPortraitImage(slots[i]);
            Sprite sp = LoadMonsterSprite(cfg);
            if (portrait != null && sp != null)
                LayoutEnemyPortrait(portrait, sp);
            if (cfg.isBoss) bossSlot = slots[i];
        }

        if (_bossTag != null)
        {
            bool hasBoss = bossSlot != null;
            _bossTag.gameObject.SetActive(hasBoss);
            if (hasBoss)
            {
                _bossTag.text = "BOSS";
                _bossTag.transform.SetParent(bossSlot, false);
                var rt = _bossTag.rectTransform;
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.anchoredPosition = new Vector2(0f, -2f);
                rt.sizeDelta = new Vector2(0f, 24f);
            }
        }
    }

    static Image FindPortraitImage(Transform slot)
    {
        Image[] imgs = slot.GetComponentsInChildren<Image>(true);
        if (imgs == null || imgs.Length == 0) return null;
        if (imgs.Length >= 2) return imgs[imgs.Length - 1];
        return imgs[0];
    }

    static void LayoutEnemyPortrait(Image portrait, Sprite sp, float scale = 1.35f)
    {
        portrait.sprite = sp;
        portrait.color = Color.white;
        portrait.preserveAspect = true;
        var prt = portrait.rectTransform;
        if (prt == null) return;
        prt.anchorMin = new Vector2(0.5f, 0f);
        prt.anchorMax = new Vector2(0.5f, 0f);
        prt.pivot = new Vector2(0.5f, 0f);
        prt.anchoredPosition = Vector2.zero;
        prt.localScale = new Vector3(scale, scale, 1f);
    }

    /// <summary>怪物头像加载唯一出口（2026-11-03 改 public：战斗内词条怪首次登场提示 UI 复用，不再另抄路径表）。</summary>
    public static Sprite LoadMonsterSprite(MonsterConfig cfg)
    {
        if (cfg == null) return null;
        int gameChapter = 1;
        int idCh = 0;
        if (!string.IsNullOrEmpty(cfg.id))
        {
            int us = cfg.id.IndexOf('_');
            if (us >= 0 && us + 1 < cfg.id.Length && int.TryParse(cfg.id.Substring(us + 1, 1), out int n))
                idCh = n;
        }
        // 怪物章号 → 游戏章
        for (int i = 1; i <= 8; i++)
        {
            if (GameConfig.GetMonsterChapter(i) == idCh) { gameChapter = i; break; }
        }
        int monsterChapter = idCh > 0 ? idCh : GameConfig.GetMonsterChapter(gameChapter);
        int spriteIndex = cfg.spriteIndex > 0 ? cfg.spriteIndex : 1;

        var loader = MonsterSpriteLoader.Instance;
        if (loader != null)
        {
            var sp = loader.LoadMonsterSprite(monsterChapter, spriteIndex - 1);
            if (sp != null) return sp;
        }

        string folder = null, prefix = null;
        switch (monsterChapter)
        {
            case 1: folder = "1 Forest"; prefix = "forest_1"; break;
            case 2: folder = "2 Undead"; prefix = "undead_2"; break;
            case 3: folder = "3 Jungle"; prefix = "jungle_3"; break;
            case 4: folder = "4 Field"; prefix = "field_4"; break;
            case 5: folder = "5 Sea"; prefix = "sea_5"; break;
            case 6: folder = "6 Cave"; prefix = "cave_6"; break;
            case 7: folder = "7 Devil"; prefix = "devil_7"; break;
            case 8: folder = "8 Ice"; prefix = "ice_8"; break;
        }
        if (folder == null) return null;
        string path = $"Config/MonsterSpriteRegistry/{folder}/{prefix}{spriteIndex:D2}";
        var sprite = Resources.Load<Sprite>(path);
        if (sprite != null) return sprite;
        var tex = Resources.Load<Texture2D>(path);
        if (tex == null) return null;
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 200f); // 怪物图 2026-12-25 重置为 64×64，PPU 同步 200
    }

    void ShowMonsterTip(MonsterConfig cfg, RectTransform iconAnchor = null)
    {
        if (cfg == null) return;
        // 【2026-11-11 / 12-27】文案与排版权威搬到 MonsterTipContent 单一出口（与战斗内词条怪提示同一份内容）：
        // 出现地点（冒险日志图鉴）+ 攻击方式 / 词条 / 弱点；宽高由 MonsterTipPanel 按正文实测自适应。
        MonsterTipPanel.Show(transform,
            MonsterTipContent.Title(cfg),
            MonsterTipContent.BuildBody(cfg, _selectedChapter),
            null,
            true);   // 2026-12-27：点弹窗内、右上角「×」或弹窗外任意处都能关
        PlaceTipAbove(iconAnchor);
    }

    /// <summary>弹窗下沿离图标中心的距离（图标 52 见方，一半 26 + 8 的呼吸空隙）。</summary>
    const float TipRiseAboveIcon = 34f;

    /// <summary>
    /// 【2026-10-11 主人拍板】把怪物信息弹窗摆到「当前点击的敌人图标」正上方。
    /// 图标与弹窗在同一棵 Canvas 树里，直接换算本地坐标，不去猜预制体的锚点/尺寸；
    /// 再按界面矩形做一次钳制，免得靠边的那只怪把弹窗顶出屏幕。
    /// </summary>
    void PlaceTipAbove(RectTransform iconAnchor)
    {
        var rootRt = transform as RectTransform;
        var tipRt = MonsterTipPanel.RootRt;
        if (rootRt == null || tipRt == null || iconAnchor == null) return;

        Vector3 world = iconAnchor.TransformPoint(iconAnchor.rect.center);
        Vector2 local = rootRt.InverseTransformPoint(world);
        // anchor 取 (0,0) 时参考点是父左下角，而 InverseTransformPoint 以父 pivot 为原点 → 补回 pivot 偏移
        Vector2 pivotOffset = new Vector2(rootRt.pivot.x * rootRt.rect.width,
                                         rootRt.pivot.y * rootRt.rect.height);

        tipRt.anchorMin = tipRt.anchorMax = Vector2.zero;
        tipRt.pivot = new Vector2(0.5f, 0f);

        float x = local.x + pivotOffset.x;
        float y = local.y + pivotOffset.y + TipRiseAboveIcon;

        float w = rootRt.rect.width;
        float h = rootRt.rect.height;
        float halfW = tipRt.sizeDelta.x * 0.5f;
        float tipH = tipRt.sizeDelta.y;
        if (w > halfW * 2f) x = Mathf.Clamp(x, halfW + 8f, w - halfW - 8f);
        if (h > tipH) y = Mathf.Clamp(y, 8f, h - tipH - 8f);

        tipRt.anchoredPosition = new Vector2(x, y);
    }

    void HideTip()
    {
        // 【2026-11-03】弹窗构建/关闭统一走共享组件 MonsterTipPanel（与战斗内词条提示共用同一个）
        MonsterTipPanel.Hide();
    }
}
