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
                    ? "通关获得随机职业徽记。每周二、四、日开放，每日 2 次。"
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
        // 【2026-12-20】主线关卡入口「推荐战力」行（DetailPanel 冒险入口标签右侧，运行时补 Text，不动 prefab）
        RefreshRecommendedPower(main);
    }

    // 【2026-12-20】主线关卡入口推荐战力：主人预制体手加的 Text「推荐战力」（根级子节点）；
    // 找不到该节点才走旧兜底（DetailPanel 里新建 RecommendedPower 贴开始冒险按钮上方）。
    Text _recPowerLabel;
    bool _recPowerFromPrefab;   // true = 接的是主人预制体节点（位置/字号/颜色一律不动）

    /// <summary>
    /// 【2026-12-20】主线关卡入口「推荐战力」（冒险下面的 DetailPanel，位于「冒险入口」标签右侧）：
    /// 推荐值 = <see cref="PowerCalc.ChapterRecommendedPower"/>（真源 combat_tuning 的 POWER_REC_CH1..8）；
    /// 对比口径 = <see cref="PowerCalc.TownPlayerPower"/>（城镇战力，与主界面战力同源）；
    /// 当前战力 &lt; 推荐 × <see cref="PowerCalc.RecommendedPowerWarnRatio"/>（0.9）→ 红字「战力不足」；
    /// 非主线模式（活动副本 / 无限裂隙）或取不到推荐值时整行隐藏。
    /// </summary>
    void RefreshRecommendedPower(bool main)
    {
        if (_recPowerLabel == null) _recPowerLabel = EnsureRecommendedPowerLabel();
        if (_recPowerLabel == null) return;

        int rec = main ? PowerCalc.ChapterRecommendedPower(_selectedChapter) : 0;
        bool show = rec > 0;
        if (_recPowerLabel.gameObject.activeSelf != show) _recPowerLabel.gameObject.SetActive(show);
        if (!show) return;

        int my = PowerCalc.TownPlayerPower();
        bool low = my > 0 && my < rec * PowerCalc.RecommendedPowerWarnRatio();
        // 【2026-12-20】两行格式与主人预制体文本一致（「推荐战力」+ 数值各一行）。
        _recPowerLabel.text = low ? $"推荐战力\n{rec} · 战力不足" : $"推荐战力\n{rec}";
        // 预制体节点保留主人摆的颜色，只在战力不足时变红；兜底节点按原口径补色。
        if (low) _recPowerLabel.color = new Color(1f, 0.42f, 0.32f);
        else if (!_recPowerFromPrefab) _recPowerLabel.color = new Color(1f, 0.92f, 0.7f);
    }

    /// <summary>
    /// 【2026-12-20 主人「点击冒险战力不足弹提示」】主线模式且当前战力低于本章推荐 × 0.9
    /// （与 RefreshRecommendedPower 同一口径）→ OnStartBattle 先弹「是否继续挑战」确认框。
    /// </summary>
    bool IsPowerBelowRecommended()
    {
        if (!IsMainMode(_selectedMode)) return false;
        int rec = PowerCalc.ChapterRecommendedPower(_selectedChapter);
        int my = PowerCalc.TownPlayerPower();
        return rec > 0 && my > 0 && my < rec * PowerCalc.RecommendedPowerWarnRatio();
    }

    /// <summary>
    /// 【2026-12-20 主人「把推荐战力放到开始冒险的按钮正上方，再大点」】锚点从「难度选择」标签右侧
    /// 改为「开始冒险」按钮（DetailPanel/难度/StartBtn）正上方一格：宽度对齐按钮、字号比按钮文字大
    /// <see cref="RecPowerFontBonus"/> 号、居中对齐。幂等：每次 Refresh 按 StartBtn 几何重算位置，
    /// 不累积；不动 prefab 任何节点。战力不足红字见 RefreshRecommendedPower。
    /// </summary>
    const float RecPowerBtnGap = 6f;      // 推荐战力底边与开始冒险按钮顶边的间隙
    const int RecPowerFontBonus = 6;      // 字号比按钮文字大 6 号
    const float RecPowerRowHeight = 36f; // 行高（字号加大后跟 36）

    Text EnsureRecommendedPowerLabel()
    {
        var detail = transform.Find("DetailPanel");
        if (detail == null)
        {
            var right = transform.Find("RightContent");
            if (right != null) detail = right.Find("DetailPanel");
        }

        // 【2026-12-20 主人「我加了一个推荐战力的节点 你去接下代码」】优先接主人预制体里手加的
        // 「推荐战力」Text（根级子节点，中文名）：位置/字号/字体/颜色一律不动（以预制体为准），只填数值。
        Transform prefabNode = transform.Find("推荐战力");
        if (prefabNode != null)
        {
            _recPowerFromPrefab = true;
            var prefabTxt = prefabNode.GetComponent<Text>();
            if (prefabTxt != null)
            {
                // 【2026-12-20 主人「推荐战力太小了 为什么不做自适应 预制体里大小我都调好了」】
                // 病根：该节点挂在冒险页根下、不是 DetailPanel 的子节点 → 面板整块等比放大时它不跟着放大。
                // 修法：运行时挪进 DetailPanel（保留当刻世界位姿），此后跟面板同倍率缩放、同位移；
                // 字号/尺寸/颜色仍以预制体为准，不动 prefab 文件。
                if (detail != null && prefabNode.parent != detail)
                    prefabNode.SetParent(detail, true);
                prefabTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
                prefabTxt.verticalOverflow = VerticalWrapMode.Overflow;
                prefabTxt.raycastTarget = false;
                return prefabTxt;
            }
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
        var rt = (RectTransform)existing;
        PlaceRecPowerLabel(rt, startRt);

        var t = existing.GetComponent<Text>();
        if (t == null) return null;
        var srcText = startRt.GetComponent<Text>();
        if (srcText != null)
        {
            t.font = srcText.font;
            t.fontSize = srcText.fontSize + RecPowerFontBonus;
            t.color = srcText.color;
        }
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    /// <summary>推荐战力行落位：底边贴「开始冒险」按钮顶边 + 间隙，x 与按钮同锚点同位置（居中于按钮宽）。</summary>
    void PlaceRecPowerLabel(RectTransform rt, RectTransform startRt)
    {
        if (rt == null || startRt == null) return;
        rt.anchorMin = startRt.anchorMin;
        rt.anchorMax = startRt.anchorMax;
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(
            startRt.anchoredPosition.x,
            startRt.anchoredPosition.y + startRt.rect.height + RecPowerBtnGap);
        rt.sizeDelta = new Vector2(Mathf.Max(1f, startRt.rect.width), RecPowerRowHeight);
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
    /// 【2026-12-04 主人新结构】DetailPanel/玩家信息 = 当前玩家队伍：主角 + 本局雇佣佣兵。
    /// 槽位 = 佣兵Icons 下 Icon0..IconN（图在子节点 Icon 上，与敌人槽同构）；
    /// 成员不足的槽隐藏。雇佣名单走 MercHireSession 口径（酒馆雇佣、下本离队）。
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
        var data = SaveSystem.Instance?.Data;
        // 再补本局雇佣（队列外的临时队员）
        var hired = MercHireSession.GetHired();
        for (int i = 0; i < hired.Count && members.Count < slots.Count; i++)
        {
            var m = hired[i];
            if (m == null) continue;
            string id = !string.IsNullOrEmpty(m.hireId) ? m.hireId : m.mercId;
            if (string.IsNullOrEmpty(id) || shownIds.Contains(id)) continue;
            shownIds.Add(id);
            var sp = MercenaryManager.Instance != null ? MercenaryManager.Instance.GetHeadPortrait(id) : null;
            if (sp != null) members.Add(sp);
        }
        // 兜底：雇佣名单空时，按已解锁名单补（旧档首次进页）
        if (data != null && data.unlockedMercIds != null && hired.Count == 0)
        {
            foreach (var id in data.unlockedMercIds)
            {
                if (members.Count >= slots.Count) break;
                if (string.IsNullOrEmpty(id) || shownIds.Contains(id)) continue;
                shownIds.Add(id);
                var sp = MercenaryManager.Instance != null ? MercenaryManager.Instance.GetHeadPortrait(id) : null;
                if (sp != null) members.Add(sp);
            }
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
        // 【2026-11-11 主人拍板「注意排版 主要就是说明词条和弱点」】文案与排版权威搬到
        // MonsterTipContent 单一出口（与战斗内词条怪提示同一份内容）：战力速览 / 词条 / 弱点 三段，
        // 血量按章首实战值、弱点按战斗公式的物法分流如实写。高度由 MonsterTipPanel 按正文自动算。
        MonsterTipPanel.Show(transform,
            MonsterTipContent.Title(cfg),
            MonsterTipContent.BuildBody(cfg, _selectedChapter));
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
