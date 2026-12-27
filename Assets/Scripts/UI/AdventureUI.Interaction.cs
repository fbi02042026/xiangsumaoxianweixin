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
// 职责：交互逻辑（WireClicks 接线、选模式/章节/难度、滑动翻章手势、进战流程、怪物信息点击）
public partial class AdventureUI
{

    // ────────────────────────────────────────────────────
    // 交互逻辑
    // ────────────────────────────────────────────────────

    void WireClicks()
    {
        for (int i = 0; i < modeButtons.Length; i++)
        {
            if (modeButtons[i] == null) continue;
            int idx = i;
            modeButtons[i].onClick.RemoveAllListeners();
            modeButtons[i].onClick.AddListener(() => OnSelectMode(idx));
        }
        for (int i = 0; i < difficultyButtons.Length; i++)
        {
            if (difficultyButtons[i] == null) continue;
            int idx = i;
            difficultyButtons[i].onClick.RemoveAllListeners();
            difficultyButtons[i].onClick.AddListener(() => OnSelectDiff(idx));
        }
        prevChapterBtn?.onClick.RemoveAllListeners();
        nextChapterBtn?.onClick.RemoveAllListeners();
        startBtn?.onClick.RemoveAllListeners();
        sweepBtn?.onClick.RemoveAllListeners();
        chapterRewardBtn?.onClick.RemoveAllListeners();
        adventureLogBtn?.onClick.RemoveAllListeners();
        addChancesBtn?.onClick.RemoveAllListeners();

        prevChapterBtn?.onClick.AddListener(OnPrevChapter);
        nextChapterBtn?.onClick.AddListener(OnNextChapter);
        startBtn?.onClick.AddListener(OnStartBattle);
        // 扫荡 / 章节奖励未做：隐藏入口
        if (sweepBtn != null) sweepBtn.gameObject.SetActive(false);
        if (chapterRewardBtn != null) chapterRewardBtn.gameObject.SetActive(false);
        adventureLogBtn?.onClick.AddListener(OnAdventureLog);
        addChancesBtn?.onClick.AddListener(OnAddChances);

        HideUnfinishedEntries();
        BindMapLayers();
        WireEnemyIconClicks();
        WireBoxReward();
    }

    /// <summary>隐藏尚未实现的玩法入口，避免误点「即将开放」。</summary>
    void HideUnfinishedEntries()
    {
        // 模式：主线(0) + 无限裂隙(2) + 活动副本(4)（2026-10-23 主人拍板「活动副本一拆二」：
        // 点活动标签右侧出金币/徽记两横条列表）；每日副本(1)/BOSS挑战(3) 仍隐藏
        for (int i = 0; i < modeButtons.Length; i++)
        {
            if (modeButtons[i] == null) continue;
            modeButtons[i].gameObject.SetActive(i == 0 || i == 2 || i == 4);
        }
        // 不再无条件重置主线：切页保留上次选择；只有停在了未开放入口（每日/BOSS）或还没解锁的标签（裂隙/活动，2026-10-24 拍板）才回主线
        if (_selectedMode == 1 || _selectedMode == 3 || !IsModePlayable(_selectedMode) || IsModeTabLocked(_selectedMode))
            _selectedMode = 0;
        // 难度：2026-09-17「地狱」已删除，按钮只建 3 个，不再需要隐藏逻辑
        if (addChancesBtn != null)
            addChancesBtn.gameObject.SetActive(false);
    }

    /// <summary>StageNodes 下是整张章节地图（Node_1..8），不是关卡图标。关掉 Button 避免点按变色。</summary>
    void BindMapLayers()
    {
        _stageNodeBtns.Clear();
        if (stageNodeContainer == null) return;
        for (int i = 0; i < stageNodeContainer.childCount; i++)
        {
            var t = stageNodeContainer.GetChild(i);
            var btn = t.GetComponent<Button>();
            if (btn != null)
            {
                btn.onClick.RemoveAllListeners();
                btn.enabled = false;
                btn.transition = Selectable.Transition.None;
            }
            var img = t.GetComponent<Image>();
            if (img != null) img.raycastTarget = false;
        }
    }

    void WireEnemyIconClicks()
    {
        if (enemyIconContainer == null) return;
        for (int i = 0; i < enemyIconContainer.childCount; i++)
        {
            var slot = enemyIconContainer.GetChild(i);
            if (slot.name == "BOSS" || slot.name == "direnxinxi") continue;
            var btn = slot.GetComponent<Button>();
            if (btn == null) btn = slot.gameObject.AddComponent<Button>();
            int idx = ParseIconIndex(slot.name, i);
            // 【2026-10-11】把被点的图标节点一起传下去 —— 弹窗要显示在这个敌人上面
            var slotRt = slot as RectTransform;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => OnClickEnemyIcon(idx, slotRt));
        }
    }

    void WireBoxReward()
    {
        Transform mapBottom = null;
        var right = transform.Find("RightContent");
        var mapRoot = right != null ? right.Find("MapRoot") : null;
        if (mapRoot != null) mapBottom = mapRoot.Find("MapBottomBar");
        if (mapBottom == null) return;
        var box = mapBottom.Find("boxbg") ?? mapBottom.Find("boxbg_kelingqu");
        if (box == null) return;
        var btn = box.GetComponent<Button>() ?? box.gameObject.AddComponent<Button>();
        if (box.GetComponent<Image>() != null) btn.targetGraphic = box.GetComponent<Image>();
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(OnChapterReward);
    }

    static int ParseIconIndex(string name, int fallback)
    {
        if (string.IsNullOrEmpty(name)) return fallback;
        for (int i = name.Length - 1; i >= 0; i--)
        {
            if (char.IsDigit(name[i]))
            {
                int end = i;
                while (i >= 0 && char.IsDigit(name[i])) i--;
                if (int.TryParse(name.Substring(i + 1, end - i), out int n))
                    return n;
                break;
            }
        }
        return fallback;
    }

    void OnSelectMode(int idx)
    {
        // 【2026-10-24 主人拍板】标签锁：无限裂隙/活动副本 通关第 1 章后才可切入；
        // 没通就停在当前页 + 提示（标签常显示灰显锁态，方案=主人「或者把无限和活动也常显示」那条）
        if (IsModeTabLocked(idx))
        {
            // 【2026-10-31】提示文案跟门槛同源（FeatureUnlock 单一出口），别在这里另写一份
            Toast(IsActivityMode(idx) ? FeatureUnlock.ActivityTabLockHint() : FeatureUnlock.RiftLockHint());
            return;
        }
        _selectedMode = idx;
        if (!IsDiffUnlockedForSelectedMode(_selectedDiff))
            _selectedDiff = 0;
        HideTip();
        if (IsActivityMode(idx))
        {
            EnsureActivityRowsWired();
            // 默认选中今天开放且门槛已到的副本：当前选择仍有效则保留（切标签来回不丢选中，2026-10-24 主人拍板），
            // 失效才切到别的开放本（三本周一至周日每天恰有一本开：金=一三六 / 徽=二四日 / 卷=五）。
            // 显隐/灰显/选中节点统一由 ApplyActivityRowStates 处理（RefreshAll 里会刷）。
            if (!IsActivityRowSelectable(_selectedActivityKind))
            {
            if (IsActivityRowSelectable(ActivityDungeonKind.Gold)) _selectedActivityKind = ActivityDungeonKind.Gold;
            else if (IsActivityRowSelectable(ActivityDungeonKind.Badge)) _selectedActivityKind = ActivityDungeonKind.Badge;
            else if (IsActivityRowSelectable(ActivityDungeonKind.Scroll)) _selectedActivityKind = ActivityDungeonKind.Scroll;
            else if (IsActivityRowSelectable(ActivityDungeonKind.Gift)) _selectedActivityKind = ActivityDungeonKind.Gift;
            }
        }
        if (!IsModePlayable(idx))
            Toast($"{ModeLabel(idx)}即将开放");
        RefreshAll();
        // 【2026-10-23 主人要求】切模式后新页面弹出（见 AdventureUI.Anim.cs）
        PlayRightModePopIn();
        // 【2026-11-09】首次点进无限裂隙：一次性玩法说明（每 10 层才有保存点，
        // 免得玩家打完第 1 层看到出生点没变，以为进度没记上）
        if (IsEndlessMode(idx))
            TryShowEndlessIntro();
    }

    /// <summary>
    /// 【2026-11-09】无限裂隙首次进入的一次性玩法说明。
    /// 账号全局只弹一次，标记落 SaveData（换机/重开/清档都按存档走，不重弹）。
    /// 弹窗复用「出生点已保存」同款告知窗（StaminaConfirmPopup.ShowNotice），零新增 UI / 预制体 / 图片。
    /// </summary>
    void TryShowEndlessIntro()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null || data.endlessRiftIntroShown) return;
        StaminaConfirmPopup.ShowNotice(
            title: "无限裂隙玩法",
            body: "越往上打，敌人越强。\n" +
                  "每十层有一个保存点，\n" +
                  "打通它才记录进度。",
            okLabel: "知道了",
            onClose: null);
        // 只有弹窗真显示出来才记档（照 MercStarReadyHint 口径），建不出来下次还能弹
        if (!StaminaConfirmPopup.IsOpen) return;
        data.endlessRiftIntroShown = true;
        SaveSystem.Instance?.Save();
    }

    // ────────────────────────────────────────────────────
    // 左侧模式标签锁（2026-10-24 主人拍板）：无限裂隙(2)/活动副本(4) 通关第 1 章后才能切入。
    // 标签常显示、锁态灰显（alpha 0.5）、点击拦截弹提示（主人「或者把无限和活动也常显示
    // 只是点击切不过去 提示通关第一章后开启」那条方案）；主线(0) 恒开，每日(1)/BOSS(3) 本就隐藏。
    // 门槛不看 TEST_OPEN_ALL 总闸（总闸只旁路开放日/进本，方便进本测试；锁不旁路才能看到锁态）。
    // ────────────────────────────────────────────────────

    /// <summary>
    /// 该模式标签当前是否锁定。
    /// 【2026-10-31 重做】B2 落地后「通第 1 章」= 50 小关 ≈ 1.2 天，两个标签必须分开判，
    /// 否则会出现「标签能点、点进去被 toast 拦」的假开门：
    /// · 裂隙(2) → 第 1 座大关通关（与进本门槛 FeatureUnlock.RiftOpen 同源）；
    /// · 活动副本(4) → 任一副本已解锁（12-05 起四类副本统一第一章通关解锁）。
    /// </summary>
    bool IsModeTabLocked(int idx)
    {
        if (idx == 0 || idx == 1 || idx == 3) return false;   // 主线恒开；每日/BOSS 隐藏位无锁概念
        var data = SaveSystem.Instance?.Data;
        if (IsActivityMode(idx)) return !FeatureUnlock.AnyDungeonOpen(data);
        return !FeatureUnlock.RiftOpen(data);
    }

    /// <summary>标签锁态视觉：灰显 alpha 0.5（保持可点——点了要弹提示），解锁即回 1。RefreshAll 每次刷。</summary>
    void ApplyModeTabLock(Button btn, int idx)
    {
        var cg = btn.GetComponent<CanvasGroup>();
        if (cg == null) cg = btn.gameObject.AddComponent<CanvasGroup>();
        float target = IsModeTabLocked(idx) ? ModeTabLockAlpha : 1f;
        if (!Mathf.Approximately(cg.alpha, target)) cg.alpha = target;
        cg.blocksRaycasts = true;   // 锁态也要接点击（弹提示），只降透明度不关射线
    }

    // ────────────────────────────────────────────────────
    // 活动副本列表（2026-10-23 主人拍板「活动副本一拆二」）
    // prefab 已摆好 RightContent/活动副本 下金币/徽记两个横条（bg/icon/Name/Info），
    // 但没挂 Button、没有选中态 → 运行时补按钮 + 用底图颜色做选中高亮（不改 prefab、不动排版）。
    // ────────────────────────────────────────────────────

    /// <summary>给两个横条补 Button 并接线（只做一次；找不到横条 LogError 不兜底，不重试防刷屏）。</summary>
    void EnsureActivityRowsWired()
    {
        if (_activityRowsWired) return;
        _activityRowsWired = true;   // 无论成败只绑一次：失败的情形（预制体被改）每次刷新都重报只会刷屏
        var list = transform.Find("RightContent/" + ActivityNodeName);
        if (list == null)
        {
            Debug.LogError($"[AdventureUI] RightContent 下找不到「{ActivityNodeName}」节点，活动列表无法交互（缺真值不兜底）");
            return;
        }
        WireActivityRow(list.Find(ActivityGoldRowName), ActivityDungeonKind.Gold);
        WireActivityRow(list.Find(ActivityBadgeRowName), ActivityDungeonKind.Badge);
        WireActivityRow(list.Find(ActivityScrollRowName), ActivityDungeonKind.Scroll);
        WireActivityRow(EnsureGiftRow(list), ActivityDungeonKind.Gift);
    }

    /// <summary>
    /// 礼物横条（2026-10-26 主人拍板「新加一个掉落礼物的活动副本周六开启」，2026-10-27 已落盘为 prefab 实体条）：
    /// prefab 已摆好「礼物」实体条，本方法 exist != null 直接返回；克隆卷轴条仅作兜底（prefab 被改缺实体条才触发）。
    /// 文案「礼物副本 / 好感礼物每周六开启」，选中高亮子节点照用；bg/选中 复用原背景图（prefab 引用，不做单独图片）。
    /// </summary>
    Transform EnsureGiftRow(Transform list)
    {
        var exist = list.Find(ActivityGiftRowName);
        if (exist != null) return exist;

        var src = list.Find(ActivityScrollRowName);
        if (src == null)
        {
            Debug.LogError($"[AdventureUI] 活动列表缺「{ActivityScrollRowName}」横条，礼物横条无从克隆（缺真值不兜底）");
            return null;
        }
        var clone = Instantiate(src, list);
        clone.name = ActivityGiftRowName;

        // 摆位：贴在卷轴条下方一行（纵向 y 排版 = 列表填充必要介入，行距照追查条口径运行时实测）
        var gold = list.Find(ActivityGoldRowName) as RectTransform;
        var badge = list.Find(ActivityBadgeRowName) as RectTransform;
        var scroll = src as RectTransform;
        var crt = clone as RectTransform;
        if (gold != null && badge != null && scroll != null)
        {
            float rowDist = (gold as RectTransform).anchoredPosition.y - badge.anchoredPosition.y;
            crt.anchoredPosition = new Vector2(scroll.anchoredPosition.x, scroll.anchoredPosition.y - rowDist);
        }

        var nameTxt = clone.Find("Name")?.GetComponent<Text>();
        if (nameTxt != null) nameTxt.text = "礼物副本";
        else Debug.LogError("[AdventureUI] 礼物横条缺 Name 文本节点（缺真值不兜底）");
        var infoTxt = clone.Find("Info")?.GetComponent<Text>();
        if (infoTxt != null) infoTxt.text = "好感礼物每周六开启";
        return clone;
    }

    void WireActivityRow(Transform row, ActivityDungeonKind kind)
    {
        if (row == null)
        {
            Debug.LogError($"[AdventureUI] 活动列表缺横条节点（{ActivityDungeonRules.DungeonName(kind)}），该副本无法选择（缺真值不兜底）");
            return;
        }
        var btn = row.GetComponent<Button>();
        if (btn == null) btn = row.gameObject.AddComponent<Button>();
        var bgImg = row.Find("bg")?.GetComponent<Image>();
        if (bgImg != null)
        {
            btn.targetGraphic = bgImg;
            if (!_activityRowBaseColors.ContainsKey(bgImg))
                _activityRowBaseColors[bgImg] = bgImg.color;
            // prefab 里若关了射线，点击会整个失效 → 接按钮时强制打开（只有 bg 这一个接收面）
            bgImg.raycastTarget = true;
        }
        else
        {
            Debug.LogError($"[AdventureUI] 活动横条 {ActivityDungeonRules.DungeonName(kind)} 下找不到 bg 底图，选中高亮失效（缺真值不兜底）");
        }
        btn.transition = Selectable.Transition.ColorTint;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(() => OnSelectActivityRow(kind));
    }

    void OnSelectActivityRow(ActivityDungeonKind kind)
    {
        // 门槛没到：提示开启条件（2026-11-01 主人拍板「活动副本全部显示」后，锁条也要给说法；
        // 文案与门槛同源 FeatureUnlock.DungeonLockHint，不在这里另写一份）
        if (!FeatureUnlock.DungeonOpen(SaveSystem.Instance?.Data, kind))
        {
            Toast(FeatureUnlock.DungeonLockHint(kind));
            return;
        }
        // 没轮到（今天不开放）：不选中，只提示开启日期（2026-10-24 主人拍板「点击提示开启日期」）
        if (!ActivityDungeonRules.IsOpenToday(kind))
        {
            Toast(ActivityDungeonRules.OpenDayHint(kind));
            return;
        }
        _selectedActivityKind = kind;
        ApplyActivityRowStates();
        RefreshDetailPanel();
    }

    /// <summary>
    /// 该横条当前能不能作为选中项（= 今天可玩）：门槛已到 + 今天开放。
    /// 显隐/灰显/排序/选中判断同源（2026-11-01 主人拍板「全部显示，开放的放上面、未开放的放下面」，
    /// 覆盖 2026-10-24 晚「门槛没到整条隐藏」的旧口径）。
    /// 章节门槛<b>不被</b> TEST_OPEN_ALL 总闸旁路（总闸只旁路开放日/进本），显示层永远按真实存档门槛走。
    /// </summary>
    bool IsActivityRowSelectable(ActivityDungeonKind kind)
    {
        if (!ActivityDungeonRules.IsOpenToday(kind)) return false;
        var data = SaveSystem.Instance?.Data;
        return FeatureUnlock.DungeonOpen(data, kind);
    }

    /// <summary>
    /// 活动横条状态统一出口（2026-11-01 主人拍板「活动副本全部显示，开放的放上面、未开放的放下面」，
    /// 覆盖 2026-10-24 的「门槛没到整条隐藏」）：
    /// ① 四条横条全部常显，不再按章节门槛隐藏；
    /// ② 未开放（门槛没到 或 今天没轮到）→ 灰显（bg 压灰），点击弹对应提示
    ///    （门槛没到 → DungeonLockHint；没轮到 → OpenDayHint，见 OnSelectActivityRow）；
    /// ③ 排序落位：开放的排上面、未开放的排下面（ApplyActivityRowOrder，组内保持预制体先后序）；
    /// ④ 选中效果 = 主人在 prefab 摆好的「选中」子节点，可玩且被选中即亮。
    /// 切战斗标签来回时 RefreshAll 会重刷本方法 → 选中状态不丢。
    /// </summary>
    void ApplyActivityRowStates()
    {
        var list = transform.Find("RightContent/" + ActivityNodeName);
        if (list == null) return;
        var kinds = new[] { ActivityDungeonKind.Gold, ActivityDungeonKind.Badge, ActivityDungeonKind.Scroll, ActivityDungeonKind.Gift };
        var names = new[] { ActivityGoldRowName, ActivityBadgeRowName, ActivityScrollRowName, ActivityGiftRowName };
        for (int i = 0; i < kinds.Length; i++)
        {
            var row = list.Find(names[i]);
            if (row == null) continue;
            // ① 全部显示（门槛没到的也不再隐藏；显示层不被 TEST_OPEN_ALL 总闸旁路，口径不变）
            if (!row.gameObject.activeSelf) row.gameObject.SetActive(true);
            bool playable = IsActivityRowSelectable(kinds[i]);
            // ② 灰显：未开放（门槛没到/没轮到）bg 压灰，可玩恢复原色
            var bgImg = row.Find("bg")?.GetComponent<Image>();
            if (bgImg != null)
            {
                if (!_activityRowBaseColors.TryGetValue(bgImg, out var baseColor))
                {
                    baseColor = bgImg.color;
                    _activityRowBaseColors[bgImg] = baseColor;
                }
                bgImg.color = playable ? baseColor : baseColor * ActivityRowGrayFactor;
            }
            // ④ 选中节点：主人 prefab 已摆（bg/选中/Name/Info），可玩且被选中即亮
            var sel = row.Find("选中");
            if (sel != null)
                sel.gameObject.SetActive(playable && _selectedActivityKind == kinds[i]);
            // ⑤【2026-12-04 主人】剩余次数挪进横条（DetailPanel 的 Chances 节点已删）：
            // 开放的横条 Info 末尾拼「今日剩余 X/Y」；未开放的保持 prefab 原文案。
            // 原文案首次读到就缓存（_activityRowBaseInfo），刷新叠加不会越拼越长。
            var infoTxt = row.Find("Info")?.GetComponent<Text>();
            if (infoTxt != null)
            {
                if (!_activityRowBaseInfo.TryGetValue(infoTxt, out var baseInfo))
                {
                    baseInfo = infoTxt.text;
                    _activityRowBaseInfo[infoTxt] = baseInfo;
                }
                int left = ActivityDungeonRules.TriesLeft(SaveSystem.Instance?.Data, kinds[i]);
                infoTxt.text = playable
                    ? $"{baseInfo} · 今日剩余 {left}/{ActivityDungeonRules.DAILY_TRIES}"
                    : baseInfo;
            }
        }
        // ③ 排序落位：开放的在上、未开放的在下（只动 y；x/缩放归 FitActivityRowsScale 管）
        ApplyActivityRowOrder(list);
    }

    void OnSelectChapter(int chapter)
    {
        if (chapter < 1 || chapter > 8) return;
        // 【2026-11-05】难度模式下按难度集合把关（普通模式 _selectedDiff=0 时等价于 CanEnter）。
        if (!ChapterRouteTable.CanEnterAtDiff(chapter, _selectedDiff, SaveSystem.Instance?.Data))
        {
            Toast("通关当前区域后开启");
            return;
        }
        _selectedChapter = chapter;
        RefreshAll();
    }

    /// <summary>
    /// 定位到指定章（切选中章并刷新）。
    /// 【2026-10-26 主人拍板「任务栏前往即使没开启也可以定位到」】任务点击走 ignoreLock=true：
    /// 锁着的章也照样切过去看（关卡列表自带锁态展示），普通点击（玩家手点页签）仍受 CanEnter 把关。
    /// 【2026-11-05 建议修】<paramref name="difficulty"/> ≥ 0 时按任务自身难度落位并切换难度模式；
    /// -1 = 保持当前难度。锁判定统一走 <see cref="ChapterRouteTable.CanEnterAtDiff"/>（难度模式下按难度集合）。
    /// </summary>
    public void FocusChapter(int chapter, bool ignoreLock = false, int difficulty = -1)
    {
        if (chapter < 1 || chapter > 8) return;
        int useDiff = difficulty >= 0 ? Mathf.Clamp(difficulty, 0, 2) : _selectedDiff;
        if (!ignoreLock && !ChapterRouteTable.CanEnterAtDiff(chapter, useDiff, SaveSystem.Instance?.Data)) return;

        _selectedDiff = useDiff;
        _selectedChapter = chapter;
        if (_built && gameObject.activeInHierarchy)
        {
            PlayChapterFadeIn();
            RefreshAll();
        }
    }

    void OnSelectDiff(int idx)
    {
        if (!IsModePlayable(_selectedMode))
        {
            Toast($"{ModeLabel(_selectedMode)}即将开放");
            return;
        }
        if (!IsDiffUnlockedForSelectedMode(idx))
        {
            // 活动副本（2026-10-23 主人拍板「打通前一难度才开下一难度」）：提示口径与主线不同
            if (IsActivityMode(_selectedMode))
            {
                Toast("先通关上一难度才开启下一难度");
                return;
            }
            // 主线难度锁定提示统一出口（2026-10-23 主人拍板：困难=通关第一章、噩梦=通关第三章）
            Toast(DiffLockHint(idx));
            return;
        }
        // 【2026-11-05】重复点同一难度直接返回：否则会把玩家手动选中的篇重置回真源篇。
        if (idx == _selectedDiff) return;
        _selectedDiff = idx;
        // 【2026-11-05 主人拍板】切难度必须重置冒险页的手动选中篇（**只影响展示，不写存档**）：
        // 不许把上一个难度选中的章带过来，一律按新难度真源重新推导应推进的篇，
        // 这样切到困难再切回普通时，普通会落回普通真源篇，而不是停在难度模式选中的那篇。
        // 活动副本难度走 ActivityDungeonRules 自己的逐级解锁，不牵动章节。
        if (IsMainMode(_selectedMode))
        {
            int prevChapter = _selectedChapter;
            _selectedChapter = ChapterRouteTable.CurrentChapterToAdvanceAtDiff(_selectedDiff, SaveSystem.Instance?.Data);
            if (_selectedChapter != prevChapter) PlayChapterFadeIn();
        }
        RefreshDiffHighlight();
        RefreshAvailableChapters();   // 【2026-11-05 难度落位】按新难度重建可选集合，滑动/箭头不再用旧难度的列表
        RefreshChapterChrome();
        RefreshDetailPanel();
        RefreshChestNodes();   // 【2026-10-24 难度逐章解锁】难度变了：关卡列灰锁/当前关标识按新难度重算
    }

    /// <summary>
    /// 手动翻章（滑屏/箭头共用）能不能去该章。
    /// 【2026-10-24 主人拍板「手动滑屏只能滑到已在世界地图开启的章」】：没在世界地图看到开启的章
    /// 不能滑跨章——进世界地图开图即记档（WorldMapPopup.MaxSeenChapterId），看过才能滑过去。
    /// 不通过时已 Toast，调用方留在原地即可。
    /// </summary>
    bool CanManualSwipeTo(int chapter)
    {
        if (chapter <= WorldMapPopup.MaxSeenChapterId()) return true;
        Toast("先在世界地图开启新的区域");
        return false;
    }

    void OnPrevChapter()
    {
        if (_availableChapters.Count <= 1)
        {
            Toast("暂无其它区域");
            return;
        }
        int idx = AvailableIndex();
        idx = (idx - 1 + _availableChapters.Count) % _availableChapters.Count;
        int target = _availableChapters[idx];
        // 【2026-10-24 主人拍板】没在世界地图看到开启的章不许滑跨章（含循环回绕的那一下）
        if (!CanManualSwipeTo(target)) return;
        // 【2026-10-24 主人拍板「难度逐章解锁」】该章在当前难度未开启 → 提示后留在原地
        if (IsMainMode(_selectedMode)
            && !ChapterRouteTable.CanEnterAtDiff(target, _selectedDiff, SaveSystem.Instance?.Data))
        {
            Toast(ChapterRouteTable.DiffChapterLockHint);
            return;
        }
        _selectedChapter = target;
        PlayChapterFadeIn();
        RefreshAll();
    }

    void OnNextChapter()
    {
        if (_availableChapters.Count <= 1)
        {
            Toast("通关本区域后开启下一张地图");
            return;
        }
        int idx = AvailableIndex();
        // 【2026-10-19 主人拍板 B】最后一章不再循环回第 1 章，提示后留在原地
        if (idx >= _availableChapters.Count - 1)
        {
            Toast("已经是最后一章");
            return;
        }
        int target = _availableChapters[idx + 1];
        // 【2026-10-24 主人拍板】手动翻章只能去世界地图里看到开启过的章；没看过 → 提示后留在原地
        if (!CanManualSwipeTo(target)) return;
        _selectedChapter = target;
        // 【2026-10-24 主人拍板「难度逐章解锁」】该章在当前难度未开启 → 提示后留在原地
        if (IsMainMode(_selectedMode)
            && !ChapterRouteTable.CanEnterAtDiff(_selectedChapter, _selectedDiff, SaveSystem.Instance?.Data))
        {
            _selectedChapter = _availableChapters[idx];
            Toast(ChapterRouteTable.DiffChapterLockHint);
            return;
        }
        PlayChapterFadeIn();
        RefreshAll();
        // 成功滑到后续章节 → 「世界地图引导」永久关闭（滑动到后续章也算完成了引导目标）
        if (_selectedChapter > 1) MarkWorldMapGuideDone();
    }

    // ────────────────────────────────────────────────────
    // 翻章过渡动效（2026-10-19 主人拍板 A）：切章后新地图淡入 0.18s
    // 只动 StageNodes 的 CanvasGroup 透明度（运行时补挂，不改预制体）；
    // 连续切章会重启动画，页面隐藏时复原，不会停在半透明。
    // ────────────────────────────────────────────────────

    /// <summary>新地图淡入时长（秒）。</summary>
    const float ChapterFadeInDur = 0.18f;

    Coroutine _chapterFadeRoutine;

    void PlayChapterFadeIn()
    {
        if (stageNodeContainer == null || !gameObject.activeInHierarchy) return;
        var cg = stageNodeContainer.GetComponent<CanvasGroup>();
        if (cg == null) cg = stageNodeContainer.gameObject.AddComponent<CanvasGroup>();
        if (_chapterFadeRoutine != null) StopCoroutine(_chapterFadeRoutine);
        cg.alpha = 0f;
        _chapterFadeRoutine = StartCoroutine(CoChapterFadeIn(cg));
    }

    IEnumerator CoChapterFadeIn(CanvasGroup cg)
    {
        float t = 0f;
        while (t < ChapterFadeInDur)
        {
            t += Time.unscaledDeltaTime;
            cg.alpha = Mathf.Clamp01(t / ChapterFadeInDur);
            yield return null;
        }
        cg.alpha = 1f;
        _chapterFadeRoutine = null;
    }

    void OnDisable()
    {
        // 页面隐藏时停掉淡入并复原透明度，避免下次打开停在半透明
        if (_chapterFadeRoutine != null)
        {
            StopCoroutine(_chapterFadeRoutine);
            _chapterFadeRoutine = null;
        }
        if (stageNodeContainer != null)
        {
            var cg = stageNodeContainer.GetComponent<CanvasGroup>();
            if (cg != null) cg.alpha = 1f;
        }
        // 【2026-10-23 主人要求】弹出动效收尾：停协程 + 还原缩放/透明度，别停在半程
        // 【2026-10-24 主人拍板】左侧标签滑入动效半途隐藏页面时归位，防止标签永久停在屏幕外
        RestorePopAnims();
    }

    // ────────────────────────────────────────────────────
    // 滑动翻章（2026-10-17 主人要求）：在地图区横向拖拽切上一章/下一章
    // 事件冒泡到根：按下点在 RightContent/MapRoot 子树内才响应，其他区域忽略。
    // ────────────────────────────────────────────────────

    /// <summary>滑动翻章触发阈值（屏幕像素）；不足视为轻点/误触，不翻页。</summary>
    const float ChapterSwipeThresholdPx = 100f;

    bool _chapterSwipeActive;
    float _chapterSwipeDx;

    /// <summary>拖拽起点是否落在地图区（主线节点 / StageNodes 子树）内。
    /// 【2026-10-23 主人新布局】翻章只对主线有意义：RightContent/主线 节点 + 根下 StageNodes；
    /// 无限/活动模式拖拽不响应（裂隙无章、活动无章）。</summary>
    bool IsMapDragStart(PointerEventData eventData)
    {
        if (_selectedMode != 0) return false;
        var hit = eventData.pointerPressRaycast.gameObject;
        if (hit == null) return false;
        var right = transform.Find("RightContent");
        var mainNode = right != null ? right.Find(MainNodeName) : null;
        if (mainNode != null && hit.transform.IsChildOf(mainNode)) return true;
        return stageNodeContainer != null && hit.transform.IsChildOf(stageNodeContainer);
    }

    /// <summary>
    /// 按下点是否落在关卡滑动列表（关卡Viewport，2026-10-24 主人拍板「关卡列改滑动列表」）子树内。
    /// 滑动列表自己吃竖向拖拽，翻章手势要在这里让路，否则竖着滑关卡会误触发横向翻章。
    /// </summary>
    bool IsInsideChestViewport(GameObject hit)
    {
        if (hit == null) return false;
        var right = transform.Find("RightContent");
        var mainNode = right != null ? right.Find(MainNodeName) : null;
        var viewport = mainNode != null ? mainNode.Find(ChestViewportName) : null;
        return viewport != null && hit.transform.IsChildOf(viewport);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        // 关卡滑动列表子树内的拖拽归 ScrollRect（竖滑关卡），不触发翻章
        _chapterSwipeActive = IsMapDragStart(eventData) && !IsInsideChestViewport(eventData.pointerPressRaycast.gameObject);
        _chapterSwipeDx = 0f;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (_chapterSwipeActive) _chapterSwipeDx += eventData.delta.x;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!_chapterSwipeActive) return;
        _chapterSwipeActive = false;
        if (Mathf.Abs(_chapterSwipeDx) < ChapterSwipeThresholdPx) return;
        if (_chapterSwipeDx < 0f) OnNextChapter();  // 向左滑 → 下一章
        else OnPrevChapter();                       // 向右滑 → 上一章
    }

    void OnChapterReward() => Toast("章节奖励（即将开放）");
    void OnAdventureLog()
    {
        var hub = TownHubController.Instance;
        if (hub != null) hub.OpenAdventureLog();
        else Toast("请从底栏打开冒险日志");
    }
    // 【2026-10-29 主人拍板「主线一关一次」】+ 号是占位按钮：主线报新口径；
    // 活动/裂隙报当日真值（老文案「主线不限次数」与新口径打架，一并废）
    void OnAddChances()
    {
        if (IsMainMode(_selectedMode))
        {
            Toast("主线一关一次，通关后不能重打");
            return;
        }
        var data = SaveSystem.Instance?.Data;
        Toast(IsActivityMode(_selectedMode)
            ? $"今日剩余 {ActivityDungeonRules.TriesLeft(data, _selectedActivityKind)}/{ActivityDungeonRules.DAILY_TRIES} 次"
            : $"今日剩余 {EndlessRiftRules.TriesLeft(data)}/{GameConfig.ENDLESS_DAILY_TRIES} 次");
    }

    void OnStartBattle()
    {
        if (!IsModePlayable(_selectedMode))
        {
            Toast($"{ModeLabel(_selectedMode)}即将开放");
            return;
        }
        if (!IsDiffUnlockedForSelectedMode(_selectedDiff))
        {
            // 活动副本（2026-10-23 主人拍板）：逐级解锁，提示口径与主线不同
            if (IsActivityMode(_selectedMode))
            {
                Toast("先通关上一难度才开启下一难度");
                return;
            }
            Toast(DiffLockHint(_selectedDiff));
            return;
        }
        // 【2026-10-24 主人拍板「难度逐章解锁」】该章在当前难度未开启（上一章该难度没通）→ 提示不进
        if (IsMainMode(_selectedMode)
            && !ChapterRouteTable.CanEnterAtDiff(_selectedChapter, _selectedDiff, SaveSystem.Instance?.Data))
        {
            Toast(ChapterRouteTable.DiffChapterLockHint);
            return;
        }

        // 无限裂隙不播剧情（2026-10-18 主人拍板）：大厅开场剧情只挂在主线冒险入口
        // 活动副本同样不播（2026-10-23 活动一拆二：金币/徽记都是单场战斗，不该被剧情拦一道）
        if (StoryProgress.TutorialDone && !StoryProgress.Chapter1IntroDone
            && _selectedChapter <= 1 && !IsEndlessMode(_selectedMode) && !IsActivityMode(_selectedMode)
            && BattleManager.NormalOnlyContentAllowed(_selectedDiff))   // 剧情只普通难度：困难/噩梦不播大厅开场
        {
            // 【2026-10-24 主人报「点开始冒险弹剧情，主界面 BGM 还在响」】
            // 根因：StoryDirector.PlayRoutine 只在战斗场景（IsBattleScene）才切剧情曲，
            // 大厅开场剧情在城镇场景播 → bgm_town 整段照播。
            // 修法：本入口先切剧情曲（BeginBattleStory=切 bgm_story 并记住恢复曲），
            // 播完在 onDone 里恢复；若被 StopPlaying 强停，其内部也会调 EndBattleStory 归位，
            // 计数不漏。随后 TryEnterBattle 进加载时 MuteForLoading 接管，恢复协程会让位。
            GameBgm.BeginBattleStory();
            Chapter1Story.PlayHallIntro(() =>
            {
                GameBgm.EndBattleStory();
                TryEnterBattle();
            });
            return;
        }

        // 【2026-12-20 主人「点击冒险弹个提示战力不足是否继续挑战」+ 12-27 扩展全模式】战力低于当前玩法推荐 → 先弹确认
        //（复用体力确认框双按钮：继续挑战 / 取消，取消只关窗不进本；确认才走 TryEnterBattle）。
        // 【2026-12-27 自检】文案按真实触发原因出（EnemyPowerCalc.InsufficientHint 唯一出口）：
        // 战力闸 → 标题「战力不足」+「当前战力 X，低于…推荐战力 rec」；仅一击闸 → 标题「危险提示」+
        // 「Boss 单发约 X，占你有效血量 Y%」——不再出现「我方战力高于推荐值却说低于推荐」的矛盾文案。
        if (IsPowerBelowRecommended())
        {
            var ctx = SelectedEnemyPowerContext();
            int my = PowerCalc.TownTeamPower();
            bool lowPower = my > 0 && my < EnemyPowerCalc.EnemyPower(ctx);
            string hint = EnemyPowerCalc.InsufficientHint(ctx, my);
            if (string.IsNullOrEmpty(hint))
                hint = $"当前战力 {my}，低于{ctx.DisplayName}推荐战力 {EnemyPowerCalc.RecommendedPower(ctx)}";
            StaminaConfirmPopup.Show(lowPower ? "战力不足" : "危险提示",
                $"{hint}\n是否继续挑战？", "继续挑战", TryEnterBattle);
            return;
        }
        TryEnterBattle();
    }

    public void ForceSelectChapterForTutorial(int chapter, int diff)
    {
        _selectedChapter = Mathf.Max(1, chapter);
        _selectedDiff = Mathf.Clamp(diff, 0, 2);
        _selectedMode = 0;
        RefreshAll();
    }

    /// <summary>
    /// 【2026-12-12 引导改版 T2】新档首登直接进引导战：绕过「开始冒险」的 IntroDone 闸门、
    /// 体力 / 活动 / 裂隙检查（引导局免费进本），进本序列与 TryEnterBattle 的 tutorialRun 分支完全相同。
    /// </summary>
    public void StartFirstTutorialBattle()
    {
        HidePage();   // 城镇里 实例方法先收冒险页；Boot 直进走静态入口（无实例、无页可收）
        StartFirstTutorialBattleDirect();
    }

    /// <summary>
    /// 【2026-12-13 主人拍板·方案A】新档从 Boot 直接进引导战：**不依赖 AdventureUI 实例**
    /// （跳过 Town 时没有实例），进本序列与 StartFirstTutorialBattle 的 tutorialRun 分支完全一致。
    /// 老档/城镇入口仍走实例方法（先 HidePage 再转这里）。
    /// </summary>
    public static void StartFirstTutorialBattleDirect()
    {
        StoryProgress.QueueTutorialBattle();
        StoryProgress.ResetTutorialRunInventoryIfNeeded();
        AdventureUI.PendingBattleChapter = 1;
        AdventureUI.PendingBattleDifficulty = 0;
        ChapterManager.Instance?.SetChapter(1);
        TutorialHintUI.Instance?.Hide();   // Boot 里没有提示实例则跳过；城镇路径照常收起残留提示
        var gsm = GameSceneManager.Instance;
        if (gsm == null)
        {
            Debug.LogError("[AdventureUI] StartFirstTutorialBattleDirect：GameSceneManager 为空，进不了战斗场景");
            return;
        }
        gsm.LoadBattleScene();
    }

    /// <summary>
    /// 【2026-10-25 主人需求「冒险界面显示体力和钻石；体力不足点购买与顶条加号效果一致」】
    /// 进本体力不足弹窗：双按钮确认框一律走 StaminaConfirmPopup（硬规则）。
    /// 弹窗里显示主人要的两项——当前体力（含上限）与持有钻石；
    /// 确认键 = ResourceAdRewards.TryClaimStamina()，与顶条体力加号同一条链、同一阶梯
    /// （每日 2 免费 → 2 广告 → 50 钻 → 100 钻 → 封顶，含飘字/埋点，效果天然一致，不另写一份）。
    /// 档位文案现算现显（ResolveClaimKind 唯一出口，这里不抄阶梯逻辑）；领取后不自动进本，玩家再点一次进入。
    /// </summary>
    void ShowStaminaLackPopup(int enterCost)
    {
        var data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null;
        if (data == null)
        {
            Toast("体力不足");
            return;
        }
        ResourceAdRewards.EnsureDay(data);
        var kind = ResourceAdRewards.ResolveClaimKind(
            data.adStaminaClaimCount, ResourceAdRewards.StaminaFreePerDay, out int price);
        string tier;
        if (kind == ResourceAdRewards.ClaimKind.Free)
            tier = "本次免费领 " + ResourceAdRewards.StaminaPerAd + " 体力";
        else if (kind == ResourceAdRewards.ClaimKind.Ad)
            tier = AdKillSwitch.AdsOff
                ? "广告维护中，请稍后再试"
                : "看广告领 " + ResourceAdRewards.StaminaPerAd + " 体力";
        else if (kind == ResourceAdRewards.ClaimKind.Diamond)
            tier = "花 " + price + " 钻领 " + ResourceAdRewards.StaminaPerAd + " 体力";
        else
            tier = "今日补给已达上限\n（可等体力自然回复）";

        string body = "进本需 " + enterCost + " 体力，当前 " + StaminaSystem.Current + "/" + StaminaSystem.Max
                    + "\n持有钻石 " + ResourceWallet.Get(data, ResourceWallet.ResourceType.Diamond)
                    + "\n体力补给：" + tier;
        StaminaConfirmPopup.Show("体力不足", body, "购买体力", () => ResourceAdRewards.TryClaimStamina());
    }

    void TryEnterBattle()
    {
        // 兜底清掉中断存档（正常情况下启动阶段就已结算完毕）
        BattleStateSaver.ClearInterruptedSave();

        // 无限裂隙：进本标记每次重设（防上次残留污染）；先查每日次数，再查体力（15/次）
        bool tutorialRun = !StoryProgress.TutorialDone
            && !StoryProgress.TutorialBattleCleared
            && StoryProgress.TutorialIntroDone;

        // 引导期一律走引导局，不让裂隙跟引导抢流程
        bool endless = IsEndlessMode(_selectedMode) && !tutorialRun;
        // 活动副本（2026-10-23 主人拍板「活动副本一拆二」+ 2026-10-24 加卷轴）：金币/徽记/卷轴按横条选中态分流
        bool activity = IsActivityMode(_selectedMode) && !tutorialRun;
        ActivityDungeonKind actKind = _selectedActivityKind;

        // 【2026-10-31】门槛全部改走 FeatureUnlock 单一出口（活动门槛受 TEST_OPEN_ALL 测试总闸旁路，
        // 打包前总闸改回 false 即恢复）。裂隙门槛与左列标签锁同源，杜绝「标签能点、进本被拦」。
        var gateData = SaveSystem.Instance?.Data;
        if (activity && !ActivityDungeonRules.TEST_OPEN_ALL
            && !FeatureUnlock.DungeonOpen(gateData, actKind))
        {
            Toast(FeatureUnlock.DungeonLockHint(actKind));
            return;
        }
        if (endless && !FeatureUnlock.RiftOpen(gateData))
        {
            Toast(FeatureUnlock.RiftLockHint());
            return;
        }

        int enterCost = endless ? StaminaSystem.ENDLESS_RIFT_COST
                      : activity ? ActivityDungeonRules.EntryStaminaCost(actKind)   // 2026-10-24 拍板：金币/徽记 10、卷轴 15
                      : StaminaSystem.ADVENTURE_COST;
        PendingEndlessRift = endless;
        if (endless && EndlessRiftRules.TriesLeft(SaveSystem.Instance?.Data) <= 0)
        {
            Toast($"今天的裂隙挑战次数已用完（{GameConfig.ENDLESS_DAILY_TRIES}/{GameConfig.ENDLESS_DAILY_TRIES}）");
            PendingEndlessRift = false;
            return;
        }

        // 活动副本：先查交替开放日（金=一三六 / 徽=二四日 / 卷=五），再查每日各 2 次（2026-10-24 主人拍板）
        if (activity)
        {
            if (!ActivityDungeonRules.IsOpenToday(actKind))
            {
                Toast(ActivityDungeonRules.OpenDayHint(actKind));
                return;
            }
            if (ActivityDungeonRules.TriesLeft(gateData, actKind) <= 0)
            {
                Toast($"今天的{ActivityDungeonRules.DungeonName(actKind)}次数已用完（{ActivityDungeonRules.DAILY_TRIES}/{ActivityDungeonRules.DAILY_TRIES}）");
                return;
            }
        }

        if (StaminaSystem.Current < enterCost)
        {
            PendingEndlessRift = false;
            ShowStaminaLackPopup(enterCost);   // 【2026-10-25 主人需求】显示体力/钻石 + 购买走顶条加号同链
            return;
        }

        TutorialHintUI.Ensure().Hide();

        // 【2026-11-20 主人拍板「起名后选定职业，进战斗不用再选职业」】
        // 进本不再弹 PlayerJobSelectUI：职业真源 = SaveData.selectedPlayerJobId（起名后首次定 / 角色页换职业写）。
        // BattleManager 进战时 ApplyForBattle 按 GetSelected 发武器，无需在进本前再 SetSelected。
        // 体力预扣从弹窗确认搬到这里（点进战斗按钮当帧就扣、顶条当场变）：
        //  裂隙走 EndlessRiftRules.PrechargeStamina，主线/活动走 StaminaSystem.PrechargeForEnter；
        //  进本由 EnterAfterJobSelect 的 TryConsumeEnter / TrySpendForAdventure 消费标志，绝不重复扣。
        //  取消 / 中断由各自 Refund 幂等退还（AskEndlessStartChoice 弹保存点期间也保持预扣，选退出才退）。
        if (endless)
        {
            if (!EndlessRiftRules.PrechargeStamina()) return;
            AskEndlessStartChoice(EnterAfterJobSelect);
        }
        else
        {
            if (!StaminaSystem.PrechargeForEnter(enterCost))
            {
                ShowStaminaLackPopup(enterCost);
                return;
            }
            EnterAfterJobSelect();
        }
        // 进本主流程（原先由职业弹窗确认后回调进来，2026-11-20 起由上方直接调用）。
        void EnterAfterJobSelect()
        {
            // 进本标记统一重设（2026-10-28）：先全清再各自立标记，防上一次残留污染（如礼物本残留误判羁绊本）
            AdventureUI.ResetPendingFlags();
            AdventureUI.PendingEndlessRift = endless;   // 裂隙标记在职业选择前已按 endless 立过（TryEnterBattle:749），这里重立防被 Reset 清掉

            // 无限裂隙：进本 = 扣 1 次每日机会 + 15 体力一起扣（TryConsumeEnter 内含提示），成功后标记进本
            if (endless)
            {
                if (!EndlessRiftRules.TryConsumeEnter())
                {
                    AdventureUI.PendingEndlessRift = false;
                    return;
                }
                // 不调 SetChapter：裂隙章节状态由 StartEndlessRift 全权负责
            }
            else if (activity)
            {
                // 活动副本（金币/徽记/卷轴/礼物，2026-10-24 主人拍板「都是2次」+ 卷轴 15 体力）：
                // 每日次数 + 体力一起扣（TryConsumeEnter 内含提示），成功后标记进本
                if (!ActivityDungeonRules.TryConsumeEnter(actKind))
                {
                    StaminaSystem.RefundEnterPrecharge();   // 次数落空：退回按钮当帧预扣的体力（幂等）
                    return;
                }
                // 活动副本章节上下文取固定题材章，不跟冒险页选中章，否则 Loading 背景/章节卡会误用主线第 N 章
                int actChapter = ActivityDungeonRules.SceneChapter(actKind);
                AdventureUI.PendingBattleChapter = actChapter;
                AdventureUI.PendingBattleDifficulty = _selectedDiff;
                AdventureUI.PendingGoldDungeon = actKind == ActivityDungeonKind.Gold;
                AdventureUI.PendingBadgeDungeon = actKind == ActivityDungeonKind.Badge;
                AdventureUI.PendingScrollDungeon = actKind == ActivityDungeonKind.Scroll;
                AdventureUI.PendingGiftDungeon = actKind == ActivityDungeonKind.Gift;
                ChapterManager.Instance?.SetChapter(actChapter);
            }
            else if (!StaminaSystem.TrySpendForAdventure())
            {
                ShowStaminaLackPopup(StaminaSystem.ADVENTURE_COST);   // 同上：显示体力/钻石 + 顶条同链购买
                return;
            }

            if (tutorialRun)
            {
                StoryProgress.QueueTutorialBattle();
                StoryProgress.ResetTutorialRunInventoryIfNeeded();
                AdventureUI.PendingBattleChapter = 1;
                AdventureUI.PendingBattleDifficulty = 0;
                ChapterManager.Instance?.SetChapter(1);
            }
            else if (!endless && !activity)
            {
                // 主线（活动副本已在上面 activity 分支处理完进本标记）
                AdventureUI.PendingBattleChapter = _selectedChapter;
                AdventureUI.PendingBattleDifficulty = _selectedDiff;
                ChapterManager.Instance?.SetChapter(_selectedChapter);
                NoteChosenBranch(_selectedChapter);
            }
            HidePage();
            GameSceneManager.Instance?.LoadBattleScene();
        }

        // 【2026-11-20】保存点确认属于进本入口（不是死亡当场）：裂隙进本先问「是否返回上回保存点」
        // 再走 EnterAfterJobSelect；「从头开始」由无限页右下角重置徽章负责（每周 1 次）。
        // 旧的「进本前弹职业三选一」已下线（职业改起名后首次定 / 角色页换职业），调用见上方 TryEnterBattle。
    }

    /// <summary>
    /// 【2026-10-23 合并方案退役】原「进 2/3/4 时兜底补写 chosenBranch」保险丝——
    /// 主线改线性（ChapterRouteTable 合并方案）、派定改掷支线岛后不再需要，直接空转保留（下线≠删除）。
    /// </summary>
    void NoteChosenBranch(int chapter)
    {
        // 退役空转：主线 1→8 线性化后进章无需派定；支线岛派定见 ChapterRouteTable.EnsureForkRoll。
    }

    void OnSweep() => Toast("扫荡（即将开放）");

    /// <summary>
    /// 点敌人图标 → 弹该怪信息。
    /// 【2026-10-11 主人拍板】弹窗要显示在「当前点击的敌人上面」→ 把被点的图标节点带下去定位。
    /// </summary>
    void OnClickEnemyIcon(int idx, RectTransform icon = null)
    {
        if (idx < 0 || idx >= _previewMonsters.Count)
        {
            HideTip();
            return;
        }
        ShowMonsterTip(_previewMonsters[idx], icon);
    }
}
