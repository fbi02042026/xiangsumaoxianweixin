using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// 顶部状态栏、任务面板、金币与关卡进度条。
/// BattleUI 的 partial 分部，与 BattleUI.cs 同属一个类，成员签名保持原名。
/// </summary>
public partial class BattleUI : MonoBehaviour
{
    static Sprite _questGoldSprite;

    // 2026-10-18 任务奖励金真实值来自 battle_quest.csv（普通关 40+5×章节，Boss 关 60~400，主人拍板提额），
    // 默认值同步同档，避免首帧显示一个过期的量级。
    // 【2026-10-31 主人拍板「没有任务通关金这个」】任务不再发金币 → 默认 0（0 = 整块奖励区隐藏，
    // 不再出现「×45」这种过期数字）。
    int _questRewardGold = 0;

    /// <summary>任务奖励区：金币图标 + 数量（预制体默认是宝箱图）。</summary>
    public void RefreshQuestReward(int goldAmount = -1)
    {
        if (goldAmount >= 0) _questRewardGold = goldAmount;
        else _questRewardGold = BattleManager.Instance != null
            ? Mathf.Max(0, BattleManager.Instance.StageQuestClearGold)
            : 0;

        // 【2026-10-31 主人拍板「没有任务通关金这个」】没有奖励金就整块奖励区（图标 + 数字）藏起来 ——
        // 留着会显示「×0」，比不显示更像 bug。有金额的模式（将来恢复）自动显示回来。
        bool showReward = _questRewardGold > 0;
        if (questRewardIcon != null && questRewardIcon.gameObject.activeSelf != showReward)
            questRewardIcon.gameObject.SetActive(showReward);
        if (questRewardAmount != null && questRewardAmount.gameObject.activeSelf != showReward)
            questRewardAmount.gameObject.SetActive(showReward);
        if (!showReward) return;

        if (questRewardIcon != null)
        {
            Sprite sp = LoadQuestGoldSprite();
            if (sp != null)
            {
                questRewardIcon.sprite = sp;
                questRewardIcon.preserveAspect = true;
            }
        }
        if (questRewardAmount != null)
            questRewardAmount.text = $"×{_questRewardGold}";
    }

    static Sprite LoadQuestGoldSprite()
    {
        if (_questGoldSprite != null) return _questGoldSprite;
        // 【2026-10-18 主人拍板「顶部的是玩家本局获得的金币」】任务奖励金进「本局获得金币」那本账
        //（GrantRunGold → 顶栏），图标跟随顶栏用金币图（icon_gold）；
        // 抽奖币池（icon_draft_coin）另有显示位（抽奖面板旁），两本账不混图。
        // 缺图时返回 null（保持预制体原图并报错，不静默拿别的图顶）。
        if (Instance == null) return null;
        var sp = Resources.Load<Sprite>("UI/Art/Icons/Common/icon_gold");
        if (sp == null)
            Debug.LogError("[BattleUI] 金币图标取不到：Art/UI/Icons/Common/icon_gold —— 任务奖励维持原图");
        _questGoldSprite = sp;
        return _questGoldSprite;
    }

    /// <summary>
    /// 更新关卡信息（章节地区、难度、金币）并刷新资源条。
    ///
    /// 【2026-10-06 主人拍板】两条口径定死：
    /// ① <b>地区 = 章节地点</b>（暮影森林 / 幽冥墓园 …），取自 <see cref="GameConfig.GetChapterMapName"/>；
    /// ② <b>难度 = 玩家选的难度</b>（普通/困难/噩梦），引导局锁普通 —— 真源是
    ///    <c>BattleManager.BattleDifficulty</c>（引导开局写 0），<b>不再</b>按关卡类型显示「精英/Boss」。
    ///    旧实现那段 <c>StageTypeToDifficulty</c> 已删：同一格子里「精英」和「困难」会读成两个意思。
    /// ③ <b>引导局也照常显示</b>：旧实现按 <c>TutorialDirector.IsTutorialBattle</c> 整块藏掉
    ///    （连底框一起藏），主人看到的是左上角空一片，以为根本没做这个 HUD —— 判据已彻底删除。
    /// </summary>
    public void UpdateStageInfo(int chapter, int stage, string difficulty, long gold)
    {
        if (stageLabel != null)
        {
            ShowLabelWithFrame(stageLabel);
            // 【2026-11-25 主人拍板】左上角关卡名字与开场黑幕同源：显纯关名（如「落羽林道」），
            // 走 ChapterStoryBeats.StageNameOf 唯一出口，不再自己拼「第X关」。
            // 副本/竞技场/裂隙/支线岛/终章等非主线模式没有章内关号概念，仍显章节地名（口径①仅主线让位）。
            var cm = ChapterManager.Instance;
            var bmHud = BattleManager.Instance;
            bool mainRun = bmHud == null || bmHud.IsFormalMainRun;
            // 【2026-11-15】无限裂隙左上角改显当前层数，不再显映射章地名（暮影森林 / 幽冥墓园 …）。
            // 裂隙按绝对层数推进，映射章只是背景素材来源、没有进度含义；与下方难度格同源同值。
            stageLabel.text = bmHud != null && bmHud.IsEndlessRift
                ? $"第{Mathf.Max(1, bmHud.EndlessRiftStage)}层"
                : (mainRun && cm != null
                    ? ChapterStoryBeats.StageNameOf(cm.currentChapter, cm.CurrentSubIndex0)
                    : GameConfig.GetChapterMapName(chapter));
            // 【2026-10-18 主人反馈】左上角地区名/难度字偏大，运行时收一档（不动预制体）
            stageLabel.fontSize = 19;
        }
        if (difficultyLabel != null)
        {
            ShowLabelWithFrame(difficultyLabel);
            // 【2026-10-18 主人拍板】无限裂隙：左上角难度格改显「当前层数」，每打一层自动更新
            // （本方法由每层 LoadStage → RefreshBattleHud 驱动）。裂隙没有难度选择（恒普通），
            // 这格显示难度没信息量，拿来显示层数正好。普通关仍显难度名，不受影响。
            var bm = BattleManager.Instance;
            if (bm != null && bm.IsEndlessRift)
            {
                difficultyLabel.text = $"第{Mathf.Max(1, bm.EndlessRiftStage)}层";
                // 预制体这格宽 64 是按难度名（2~3 字）摆的；层数打到三位数别换行裁字，放开横向溢出
                difficultyLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            else
            {
                difficultyLabel.text = string.IsNullOrEmpty(difficulty)
                    ? GameConfig.DifficultyNames[0]
                    : difficulty;
            }
            difficultyLabel.fontSize = 16;
        }
        UpdateGold(gold);
        UpdateTopBarResources();
    }

    /// <summary>
    /// 把「地区 / 难度」标签连同它的底框一起点亮。
    /// 标签是底框（StageIcon / DifficultyIcon）的子节点，只点亮文字会留一个空壳底框，
    /// 所以往上找一层带 Image 的父节点整块点亮（父节点是共用的多子容器时不碰，只点亮文字）。
    /// </summary>
    static void ShowLabelWithFrame(Text label)
    {
        if (label == null) return;
        label.gameObject.SetActive(true);
        Transform parent = label.transform.parent;
        if (parent != null && parent.GetComponent<Image>() != null && parent.childCount <= 3)
            parent.gameObject.SetActive(true);
    }

    /// <summary>
    /// 更新顶部资源：金币 / 天赋石 / 材料。
    /// 金币走 UpdateGold（局内实时），这里只补另外两项。
    /// </summary>
    public void UpdateTopBarResources()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;

        // 【2026-10-26 主人拍板「只留一个抽奖券，把金币和天赋石隐藏」】
        // 金币条 / 天赋石条整条隐藏，顶栏资源区只留 DraftDisplay 抽奖券条。
        // （覆盖 2026-10-07「天赋石顶栏显示且没有写 0」的旧口径，以主人最新指令为准。）
        // 放在刷新开头重申一遍：AutoGameInitializer / TutorialDirector 也会单独调本方法，防被点亮复活。
        ApplyTopBarResourceVisibility();

        if (decomposeMatText != null)
            decomposeMatText.text = data.decomposeMats.ToString();
    }

    /// <summary>
    /// 【2026-10-26 主人拍板「顶栏只留一个抽奖券」】金币条与天赋石条整条隐藏。
    /// 从资源数字文本（goldText / talentStoneText）往上找第一个带 Image 的祖先
    ///（= 图标+数字共用的胶囊底框，即整条资源条节点，如 GoldDisplay），
    /// SetActive(false)；上溯最多 3 层、撞到 TopBar 本体就停，绝不误伤整条顶栏。幂等，可反复调用。
    /// UpdateGold / UpdateDraftCoin 只写文本、不点亮节点，隐藏一次即长期生效。
    /// </summary>
    public void ApplyTopBarResourceVisibility()
    {
        // 【2026-11-09 主人拍板「点亮原来隐藏的替换现在抽奖币的位置 累计」】金币本点亮金币条
        //（GoldDisplay，图标本就是金币）显示本局逐怪累计金币（真源 RunEarnedGold，UpdateGold 驱动，
        // 逐怪发放走 GrantRunGold 唯一出口）；其余模式维持 2026-10-26 的整条隐藏。
        // 【2026-11-28】探测走 InstanceQuiet：本方法在 BattleUI.Awake 里就会调，早于 AutoGameInitializer
        // 装配 BattleManager。拿不到 = 模式未知 → 先按「非金币本」落位，系统就绪后
        // AutoGameInitializer 会再调一次 UpdateTopBarResources() 纠正。
        var bmHud = BattleManager.InstanceQuiet;
        if (bmHud != null && bmHud.IsGoldDungeon)
            ShowTopBarEntryByLabel(goldText);
        else
            HideTopBarEntryByLabel(goldText);          // 金币条（GoldDisplay）
        HideTopBarEntryByLabel(talentStoneText);   // 天赋石（新布局直绑的 TalentText 等）
        // 【2026-11-09 主人拍板「去掉抽奖币资源条」】资源副本（金币/徽记/卷轴/礼物）抽奖全免费、
        // 局内抽奖币无消费出口 → DraftDisplay 整条隐藏；竞技场（「剩余N次」）/裂隙/正式关不受影响。
        // 【2026-12-16 主人拍板「局内取消抽奖、去掉抽奖币这个单位」】抽奖总开关关闭 → 顶栏抽奖币条全模式隐藏。
        if (!SlotMachineDefs.RUN_DRAFT_ENABLED || (bmHud != null && (bmHud.IsResourceDungeon || bmHud.IsBondDungeon)))
            HideTopBarEntryByLabel(draftCoinText);
        else
            ShowTopBarEntryByLabel(draftCoinText);   // 【11-11】只藏不亮补齐：主线/裂隙/竞技场恢复（刚打过资源本后条不亮）
    }

    /// <summary>按资源数字文本隐藏其所在资源条（见 <see cref="ApplyTopBarResourceVisibility"/>）。</summary>
    static void HideTopBarEntryByLabel(Text label)
    {
        if (label == null) return;
        Transform cur = label.transform.parent;
        Transform entry = null;
        for (int i = 0; i < 3 && cur != null; i++)
        {
            if (cur.name == "TopBar") break;
            if (cur.GetComponent<UnityEngine.UI.Image>() != null) { entry = cur; break; }
            cur = cur.parent;
        }
        if (entry != null && entry.gameObject.activeSelf)
            entry.gameObject.SetActive(false);
    }

    /// <summary>
    /// 【2026-11-09 主人拍板】按资源数字文本点亮其所在资源条（<see cref="HideTopBarEntryByLabel"/> 的镜像：
    /// 同一条上溯链找第一个带 Image 的祖先整条 SetActive(true)）。金币本金币条专用，幂等可反复调用。
    /// </summary>
    static void ShowTopBarEntryByLabel(Text label)
    {
        if (label == null) return;
        Transform cur = label.transform.parent;
        for (int i = 0; i < 3 && cur != null; i++)
        {
            if (cur.name == "TopBar") break;
            if (cur.GetComponent<UnityEngine.UI.Image>() != null) { cur.gameObject.SetActive(true); return; }
            cur = cur.parent;
        }
    }

    /// <summary>
    /// 更新任务信息
    /// </summary>
    public void UpdateQuest(string desc, int current, int total, int rewardGold = -1)
    {
        if (questDesc != null) questDesc.text = desc;
        if (questProgress != null) questProgress.text = $"({current}/{total})";
        RefreshQuestReward(rewardGold);
    }

    /// <summary>
    /// 更新金币显示
    /// </summary>
    long _lastGoldShown = -1;
    Coroutine _goldPulseCo;
    Color _goldBaseColor;
    bool _goldBaseColorCached;
    // 金币文本缩放基准（2026-11-11）：首次脉冲前缓存预制体原始 localScale，
    // 之后按「基准 × 倍率」写，主人改预制体里金币数字大小后跳动区间整体跟着变。
    Vector3 _goldBaseScale = Vector3.one;
    bool _goldBaseScaleCached;
    Transform _goldBaseScaleSrc;   // 绑定的 Text 若被运行时重绑，基准要跟着重新抓

    public void UpdateGold(long gold)
    {
        if (goldText == null) return;
        // 数字没变就不碰（频繁刷新也不闪），只在「钱变了」时跳动一次。
        if (gold == _lastGoldShown) return;
        _lastGoldShown = gold;
        goldText.text = gold.ToString();
        if (!_goldBaseColorCached) { _goldBaseColor = goldText.color; _goldBaseColorCached = true; }
        if (!_goldBaseScaleCached || _goldBaseScaleSrc != goldText.transform)
        {
            var s = goldText.transform.localScale;
            _goldBaseScale = (s.x <= 0.0001f || s.y <= 0.0001f || s.z <= 0.0001f) ? Vector3.one : s;
            _goldBaseScaleSrc = goldText.transform;
            _goldBaseScaleCached = true;
        }
        if (_goldPulseCo != null) StopCoroutine(_goldPulseCo);
        _goldPulseCo = StartCoroutine(CoGoldPulse());
    }

    /// <summary>【2026-10-13 #9】金币变化时 scale 1→1.18→1（180ms）+ 短暂变 #FFB833，让「钱在涨」被看见。</summary>
    IEnumerator CoGoldPulse()
    {
        if (goldText == null) { _goldPulseCo = null; yield break; }
        Color baseCol = _goldBaseColorCached ? _goldBaseColor : goldText.color;
        goldText.color = new Color(1f, 0.72f, 0.2f); // #FFB833
        float t = 0f;
        while (t < 0.18f)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / 0.18f);
            goldText.transform.localScale = _goldBaseScale * (1f + 0.18f * Mathf.Sin(k * Mathf.PI));
            yield return null;
        }
        goldText.transform.localScale = _goldBaseScale;
        goldText.color = baseCol;
        _goldPulseCo = null;
    }

    /// <summary>
    /// 顶栏 DraftDisplay 抽奖币资源条（主人 2026-10-18 摆的节点）：数字 = BattleManager.currentGold
    ///（抽奖唯一能花的那本账，启动金/补贴/抽中金币，带不出本局）。
    /// 变化统一走 BattleEntryDraftPanel.NotifyPoolGoldChanged（AddRunGold/SpendBattleGold 调），
    /// 别处不许直接改文本。没做跳动特效 —— 抽奖扣钱/进钱都在抽奖面板上有完整反馈，这里只对数。
    /// </summary>
    // 【2026-12-30 C3】顶栏抽奖币/次数数值变化脉冲（与金币条 CoGoldPulse 同款，不改预制体）
    Coroutine _draftCoinPulseCo;
    Vector3 _draftCoinBaseScale = Vector3.one;
    Color _draftCoinBaseColor;
    Transform _draftCoinBaseSrc;
    bool _draftCoinBaseCached;
    bool _draftCoinInit;

    public void UpdateDraftCoin(long coins)
    {
        if (draftCoinText == null) return;
        // 【2026-10-31 主人拍板「那个抽奖币的金币也不用了 改成剩余几次」】竞技场不吃金币：
        // 顶栏抽奖币位改显示剩余抽奖次数（真源 = SlotMachineSystem.FreeDrawsLeft，随每抽刷新）。
        // 图标是主人预制体摆的，代码不猜节点不动它；要连图标一起换说一声。
        var bm = BattleManager.Instance;
        string next = (bm != null && bm.IsArena)
            ? $"剩余{SlotMachineSystem.FreeDrawsLeft()}次"
            : coins.ToString();
        if (draftCoinText.text == next) return;
        bool first = !_draftCoinInit;
        _draftCoinInit = true;
        draftCoinText.text = next;
        if (!first) PulseDraftCoin();
    }

    void PulseDraftCoin()
    {
        if (draftCoinText == null) return;
        Transform t = draftCoinText.transform;
        if (!_draftCoinBaseCached || _draftCoinBaseSrc != t)
        {
            var s = t.localScale;
            _draftCoinBaseScale = (s.x <= 0.0001f || s.y <= 0.0001f || s.z <= 0.0001f) ? Vector3.one : s;
            _draftCoinBaseColor = draftCoinText.color;
            _draftCoinBaseSrc = t;
            _draftCoinBaseCached = true;
        }
        if (_draftCoinPulseCo != null)
        {
            StopCoroutine(_draftCoinPulseCo);
            t.localScale = _draftCoinBaseScale;
            draftCoinText.color = _draftCoinBaseColor;
        }
        _draftCoinPulseCo = StartCoroutine(CoDraftCoinPulse());
    }

    /// <summary>数值变化：scale 1→1.16→1（180ms）+ 短暂提亮，让顶栏数字跳一下。</summary>
    IEnumerator CoDraftCoinPulse()
    {
        if (draftCoinText == null) { _draftCoinPulseCo = null; yield break; }
        const float dur = 0.18f;
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / dur);
            float wave = Mathf.Sin(k * Mathf.PI);
            draftCoinText.transform.localScale = _draftCoinBaseScale * (1f + 0.16f * wave);
            draftCoinText.color = Color.Lerp(_draftCoinBaseColor, Color.white, 0.55f * wave);
            yield return null;
        }
        draftCoinText.transform.localScale = _draftCoinBaseScale;
        draftCoinText.color = _draftCoinBaseColor;
        _draftCoinPulseCo = null;
    }

    // 击杀抽奖券增量的顶栏提示（2026-11-29 主人口径：怪身上飘「+N」像加血，改到顶栏资源条上弹）。
    Text _draftGainText;
    Coroutine _draftGainCo;

    /// <summary>
    /// 击杀获得的抽奖券在顶栏 DraftDisplay 上弹一个「+N」。
    /// 只由击杀发奖点调用；启动金/通关补贴/抽中金币仍只走 UpdateDraftCoin 刷数字，不弹这个。
    /// 字号/颜色/rect 全部现场读 DraftCoinText，主人改预制体后自动跟随。
    /// </summary>
    public void ShowDraftCoinGain(int amount)
    {
        // 【2026-12-16】抽奖币下线：击杀不再掉币，飘字入口一并关闭（保留方法便于回退）
        if (!SlotMachineDefs.RUN_DRAFT_ENABLED) return;
        if (amount <= 0 || draftCoinText == null || !draftCoinText.gameObject.activeInHierarchy) return;
        var baseRt = (RectTransform)draftCoinText.transform;
        if (_draftGainText == null)
        {
            var go = new GameObject("DraftCoinGain", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.transform.SetParent(baseRt.parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = baseRt.anchorMin;
            rt.anchorMax = baseRt.anchorMax;
            rt.pivot = baseRt.pivot;
            rt.sizeDelta = baseRt.sizeDelta;
            var t = go.GetComponent<Text>();
            t.font = draftCoinText.font;
            t.fontSize = draftCoinText.fontSize;
            t.fontStyle = draftCoinText.fontStyle;
            t.alignment = draftCoinText.alignment;
            t.horizontalOverflow = draftCoinText.horizontalOverflow;
            t.verticalOverflow = draftCoinText.verticalOverflow;
            t.raycastTarget = false;
            _draftGainText = t;
        }
        var gainRt = (RectTransform)_draftGainText.transform;
        gainRt.anchoredPosition = baseRt.anchoredPosition + Vector2.down * 26f; // 只动纵向 y，不遮余额
        gainRt.localScale = baseRt.localScale;
        _draftGainText.text = $"+{amount}";
        Color c = draftCoinText.color;
        c.a = 1f;
        _draftGainText.color = c;
        _draftGainText.gameObject.SetActive(true);
        if (_draftGainCo != null) StopCoroutine(_draftGainCo);
        _draftGainCo = StartCoroutine(CoDraftCoinGain());
    }

    IEnumerator CoDraftCoinGain()
    {
        if (_draftGainText == null) { _draftGainCo = null; yield break; }
        var rt = (RectTransform)_draftGainText.transform;
        Vector2 from = rt.anchoredPosition;
        Vector3 baseScale = rt.localScale;
        Color c = _draftGainText.color;
        const float dur = 0.6f;
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / dur);
            float pulse = u < 0.25f
                ? Mathf.Lerp(0.85f, 1.15f, u / 0.25f)
                : Mathf.Lerp(1.15f, 1f, (u - 0.25f) / 0.75f);
            rt.localScale = baseScale * pulse;
            c.a = u < 0.4f ? 1f : 1f - (u - 0.4f) / 0.6f;
            _draftGainText.color = c;
            rt.anchoredPosition = from + Vector2.up * (10f * u);
            yield return null;
        }
        _draftGainText.gameObject.SetActive(false);
        _draftGainCo = null;
    }

    /// <summary>
    /// 更新进度条：按关卡索引把 PlayerMarker 挂到对应 Node 下；Boss 通关后挂到 EndFlag
    /// </summary>
    public void UpdateProgress(float progress)
    {
        UpdateStageProgress(-1, progress, false);
    }

    /// <param name="stageIndex">0-based 关卡；&lt;0 时用 progress 0~1</param>
    /// <param name="atEndFlag">打完 Boss 后停在最右旗子</param>
    public void UpdateStageProgress(int stageIndex, float progress = -1f, bool atEndFlag = false)
    {
        if (progressContainer == null) BindProgressBar();
        if (playerMarker == null) return;

        // 【2026-10-26 主人拍板】顶部进度条整条去掉：所有战斗都不再显示
        //（覆盖 2026-10-16「引导战才藏、正式关再开」口径）。绑定/推进逻辑保留不动，
        // 只在显隐处统一关死，BossHpBar 让顶逻辑也不会再点亮它。
        if (progressContainer.gameObject.activeSelf)
            progressContainer.gameObject.SetActive(false);

        RectTransform markerRT = playerMarker.rectTransform;
        if (atEndFlag && endFlag != null)
        {
            AttachMarkerUnder(endFlag.transform);
            return;
        }

        if (progressNodes != null && progressNodes.Count > 0 && stageIndex >= 0)
        {
            int idx = Mathf.Clamp(stageIndex, 0, progressNodes.Count - 1);
            if (progressNodes[idx] != null)
            {
                AttachMarkerUnder(progressNodes[idx].transform);
                return;
            }
        }

        // 兜底：仍挂在 ProgressBar 下，按 0~1 插值
        if (playerMarker.transform.parent != progressContainer)
            playerMarker.transform.SetParent(progressContainer, false);
        if (progress < 0f) progress = 0f;
        float containerWidth = ((RectTransform)progressContainer).rect.width;
        Vector2 pos = markerRT.anchoredPosition;
        pos.x = Mathf.Lerp(-containerWidth * 0.45f, containerWidth * 0.45f, Mathf.Clamp01(progress));
        markerRT.anchoredPosition = pos;
    }

    /// <summary>
    /// 【2026-10-21 主人拍板】顶部进度条改按「当前关波次」推进：clearedWaves = 已清完波数，totalWaves = 本关总波数。
    /// 内部走 UpdateStageProgress 的 0~1 插值兜底分支（stageIndex 传 -1，progressNodes 挂点分支不触发），
    /// 复用同一条进度条和 playerMarker，不新增 UI 节点。
    /// </summary>
    public void UpdateWaveProgress(int clearedWaves, int totalWaves)
    {
        UpdateStageProgress(-1, totalWaves > 0 ? Mathf.Clamp01((float)clearedWaves / totalWaves) : 0f, false);
    }

    void AttachMarkerUnder(Transform parent)
    {
        if (playerMarker == null || parent == null) return;
        if (playerMarker.transform.parent != parent)
            playerMarker.transform.SetParent(parent, false);
        RectTransform markerRT = playerMarker.rectTransform;
        markerRT.anchorMin = new Vector2(0.5f, 0.5f);
        markerRT.anchorMax = new Vector2(0.5f, 0.5f);
        markerRT.pivot = new Vector2(0.5f, 0.5f);
        markerRT.anchoredPosition = Vector2.zero;
        markerRT.localScale = Vector3.one;
        playerMarker.transform.SetAsLastSibling();
    }
}
