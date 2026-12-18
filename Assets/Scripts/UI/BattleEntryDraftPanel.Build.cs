using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 进关抽奖面板 partial —— 2026-10-18 由 BattleEntryDraftPanel.cs 纯位移拆出（无逻辑改动）
// 职责：构建按钮（Build/AddSlot、概率公示按钮、连抽提示、币池计数、EnsureClickable）
public partial class BattleEntryDraftPanel
{
    /// <summary>
    /// 【2026-12-13 主人拍板「抽奖只抽装备，不要技能和佣兵了」】Build 时现算一次的候选类别。
    /// AddSlot 据此决定三个定向按钮显不显示：候选只剩一类时（当前只有装备）三个定向全隐、
    /// 随机按钮居中——表现复用「没过第一章」那一套，不动预制体坐标。
    /// </summary>
    List<DraftCategory> _availCats;

    /// <summary>
    /// 【2026-12-13 主人拍板「以预制体为准」】预制体里主人把**唯一露出来的那个按钮摆在哪**。
    /// 单类别（当前只有装备）时三个定向按钮全隐、只留随机按钮，就把随机按钮搬到这个位置 ——
    /// 否则随机按钮还在自己原来的 (x=-255, y=0)，而展开态 DraftRoot 现在是预制体原位（本地 -99），
    /// 整组落在面板下面 ⇒ 面板里一个抽奖按钮都看不见（主人报「抽奖按钮呢」就是这个）。
    /// </summary>
    Vector2 _singleSlotPos;
    /// <summary>抓没抓到 BtnEquip 的位置；没抓到就退回「只居中 X、保留原位 Y」。</summary>
    bool _hasSingleSlotPos;

    /// <summary>
    /// 建按钮索引：4 个占位节点（主人摆好的 RectTransform，图在子节点 icon 上）
    /// 各补一个 Button，并把 name / 金额 两个 Text 的引用抓到手。
    /// 不新建 Image、不新建 Text —— 那些是主人在预制体里调好的美术。
    /// </summary>
    void Build()
    {
        if (_built) return;
        _built = true;

        if (_panel == null) return;
        _draftRoot = FindDeep(_panel, NodeDraftRoot);
        var content = FindDeep(_panel, NodeContent);
        if (content == null)
            Debug.LogError("[BattleEntryDraftPanel] 找不到内容节点 BackpackPanel/" + NodeContent);
        else
            _contentRt = content as RectTransform;

        // 网格背包与 zhuangshi 同层，记下它没被动过时的 y —— 展开时按<b>同一个位移量</b>跟着走。
        // 不这么做就变成「zhuangshi 动了、网格背包没动」，主人要的整体移动就散了。
        var grid = FindDeep(_panel, NodeGrid) as RectTransform;
        if (grid == null)
            Debug.LogError("[BattleEntryDraftPanel] 找不到网格背包节点 BackpackPanel/" + NodeGrid);
        else
            _followers.Add(new ContentFollower { Rt = grid, BaseY = grid.anchoredPosition.y });

        if (_draftRoot == null)
        {
            Debug.LogError("[BattleEntryDraftPanel] 找不到抽奖容器 BackpackPanel/" + NodeDraftRoot);
        }
        else
        {
            _draftRt = _draftRoot as RectTransform;
            // 【2026-12-13 主人拍板】候选类别现算一次（只读，无副作用），供 AddSlot 判显隐
            _availCats = SlotMachineSystem.AvailableCategories();
            // 【2026-12-13 主人报告「抽奖按钮呢」】先记下主人摆好的那个「露出来」的按钮位置
            //（预制体里 BtnEquip 单独抬高到面板内，其余三个仍藏在 DraftRoot 原位），
            // 单类别时随机按钮要搬到这个位置，否则落在面板外看不见。
            var singleSrc = FindDeep(_draftRoot, "BtnEquip") as RectTransform;
            if (singleSrc != null)
            {
                _singleSlotPos = singleSrc.anchoredPosition;
                _hasSingleSlotPos = true;
            }
            // 顺序与预制体里主人摆的一致：普通 / 佣兵 / 装备 / 技能
            AddSlot("BtnNormal", null);
            AddSlot("BtnMerc", DraftCategory.Merc);
            AddSlot("BtnEquip", DraftCategory.Equip);
            AddSlot("BtnSkill", DraftCategory.Skill);

            // 【2026-10-13 #9】连抽提示（见 BuildComboText 注释）
            BuildComboText();
            // 【2026-12-16 主人拍板「局内取消抽奖」】总开关关闭时四个抽奖按钮整组隐藏：
            // 面板容器 /「开始战斗」/「继续」按钮与整套时序一律不动，只把抽奖按钮本身收掉；
            // 改回 SlotMachineDefs.RUN_DRAFT_ENABLED=true 按钮自动回来（下线≠删除）。
            if (!SlotMachineDefs.RUN_DRAFT_ENABLED)
            {
                for (int i = 0; i < _slots.Count; i++)
                    if (_slots[i].Root != null) _slots[i].Root.gameObject.SetActive(false);
                // 【2026-12-16 主人拍板「把左右两个装饰去掉」】DraftRoot 下左右两个「装饰」一并隐藏（只关显隐、不动预制体）
                HideDraftDecorations();
            }
            // 【2026-10-21 主人拍板「抽奖数都在顶部」】原 BuildPoolChip（按钮上方抽奖币计数）已拆，
            // 余额只走顶栏 DraftDisplay 抽奖币条（BattleUI.UpdateDraftCoin）。
        }

        var cont = FindDeep(_panel, NodeContinue);
        if (cont == null)
        {
            Debug.LogError("[BattleEntryDraftPanel] 找不到「继续」按钮节点");
        }
        else
        {
            _continueBtn = EnsureClickable(cont);
            // 2026-11-09 主人拍板：字在按钮的子节点（预制体里的 Text），这里只管父节点显隐，
            // 不再关子节点；新换的按钮底图本身不带字，关掉就成了空白按钮。
            if (_continueBtn != null) _continueBtn.onClick.AddListener(OnContinueClicked);
        }

        var bp = FindDeep(_panel, NodeBackpack);
        if (bp == null)
        {
            Debug.LogError("[BattleEntryDraftPanel] 找不到「背包」按钮节点");
        }
        else
        {
            // 背包是纯图标按钮，不加文字
            _backpackBtn = EnsureClickable(bp);
            if (_backpackBtn != null) _backpackBtn.onClick.AddListener(OnBackpackClicked);
            // 【2026-12-18 主人拍板】引导期间隐藏背包按钮，等正式关再显示
            var bmForBag = BattleManager.InstanceQuiet;
            if (bmForBag != null && bmForBag.IsTutorialRun)
                _backpackBtn.gameObject.SetActive(false);
        }

        // 【2026-11-13 主人拍板「抽奖面板默认是打开的」】初始化态不再无条件拍回收起态。
        // 常显实时抽玩法（判据与 Waves.cs / Settlement.cs 的 liveStartEarly 同口径）从 Prewarm
        // 建出这一刻起就是展开态：面板 750 / zhuangshi +80 / DraftRoot -250，四个按钮与「继续」可见；
        // 剧情窗 order=13000 仍在面板之上，播放顺序与层级一律不动。
        // 引导局（10-08 开局不抽）、羁绊本（T8 全程无抽）、裂隙与四本资源副本（旧面板）仍默认收起，
        // 由各自流程 Hide / Show 接管 —— 绝不让「默认打开」在这四类玩法里冒出抽奖按钮。
        // ⚠ 只落显隐与几何，不动 _expanded / _animK / _liveMode：状态机仍由 BeginLive 唯一出口补齐
        //   （同帧幂等再写一次 1f）。跳过 SetExpanded 是为守住 10-31「不走动画」拍板，
        //   也避免 IsLotteryOpen 在 LiveMode 就绪前被误判成旧面板展开。
        var bm = BattleManager.InstanceQuiet;
        // 底部收带量在 ApplyPanelState 之前定下来（避免首帧旧高度）。
        // NoDraftBottomCut 当前为 0：底框按预制体现值，不再收掉底部空带；保留该通路仅供回退。
        _noDraftBottomCut = SlotMachineDefs.RUN_DRAFT_ENABLED ? 0f : NoDraftBottomCut;
        bool defaultOpen = bm != null && SlotMachineDefs.RUN_DRAFT_ENABLED
            && !bm.IsTutorialRun && !bm.IsBondDungeon && !bm.IsEndlessRift && !bm.IsResourceDungeon;
        if (bm == null)
            Debug.LogError("[BattleEntryDraftPanel] Build 时拿不到 BattleManager，无法判定默认展开，按收起态落位");
        SetDraftVisible(defaultOpen);
        // 【2026-11-09 主人拍板】map 恒在常驻终态（中心Y 350 / scale 1.4），初始化期一次性落到终态。
        // 【2026-11-11 主人拍板 A】世界层 +0.85 抬升已删净，unitRoot 恒在 GROUND_Y。
        ApplyPanelState(defaultOpen ? 1f : 0f);
        ApplyMapState(1f);

        // 【2026-12-13 主人报「刚上来抽奖按钮数字不对，后来才刷新」】只要按钮一建出来就可见
        //（正式关默认展开 / 引导局常驻），就立刻按真实价 / 余额写一遍；否则先露的是预制体里的示例数字，
        // 要等 Begin / BeginLive 才刷。⚠ 必须排在 KeepVisibleGrayedInternal 之前 ——
        // 那里的 SetSlotsGray(true) 才是引导局的最终可点态，不能被 Refresh 的「余额够就亮」覆盖掉。
        if (bm != null && (defaultOpen || bm.IsTutorialRun)) RefreshFromRunState();

        // 【2026-12-13 主人拍板「引导局抽奖按钮全程显示」】引导战从建面板这一刻起就是展开常驻态：
        // 面板 720 / DraftRoot 展开位、四个按钮可见但置灰、「继续」收回。
        // 复用 KeepVisibleGrayedInternal 一处落位（含 _expanded/_animK，遮罩判据 IsLotteryOpen 才会
        // 让开、按钮才看得见）；上面的 defaultOpen 判据留给其余玩法，不在这里再复制一套数值。
        if (bm != null && bm.IsTutorialRun && SlotMachineDefs.RUN_DRAFT_ENABLED) KeepVisibleGrayedInternal();
    }

    /// <summary>
    /// 【2026-12-16 主人拍板「把左右两个装饰去掉」】隐藏 DraftRoot 下主人摆的左右两个装饰节点
    /// （节点名「装饰」「装饰 (1)」是预制体原名，带空格/括号）。只 SetActive(false)、不动预制体；
    /// 缺节点只告警不抛（装饰是纯美术，缺了不影响流程）。
    /// </summary>
    void HideDraftDecorations()
    {
        if (_draftRoot == null) return;
        string[] names = { "装饰", "装饰 (1)" };
        for (int i = 0; i < names.Length; i++)
        {
            var node = FindDeep(_draftRoot, names[i]);
            if (node == null)
            {
                Debug.LogWarning("[BattleEntryDraftPanel] DraftRoot 下找不到装饰节点: " + names[i]);
                continue;
            }
            node.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// 在一个占位节点上补出可点的抽奖按钮。
    /// 名字 / 金额两个 Text 走预制体里主人调好的，这里只拿到引用，不重建。
    /// </summary>
    void AddSlot(string nodeName, DraftCategory? cat)
    {
        var t = FindDeep(_draftRoot, nodeName);
        if (t == null)
        {
            Debug.LogError("[BattleEntryDraftPanel] 抽奖容器下找不到占位节点: " + nodeName);
            return;
        }

        var rt0 = t as RectTransform;

        // 【2026-10-07 主人拍板】定向招募 = 装备 / 佣兵 / 技能 三个按钮，**通过第一章后才开放**；
        // 没过第一章只留「普通」（随机）抽奖。
        // 平时用「隐藏」而不是「置灰」：置灰还会占位、玩家点了才知道不能抽，隐藏更干净。
        // 只在这里动显隐（单一出口），SetDraftVisible 管的是整个容器，不会把它们再打开。
        // 【2026-10-29 主人拍板】无限裂隙**先不开启定向抽** —— 只留随机抽，表现复用
        // 「没过第一章」这一套（隐藏三定向 + 随机按钮挪容器中间）。机制全保留，以后要开只删这个判定。
        bool isEndless = BattleManager.InstanceQuiet != null && BattleManager.InstanceQuiet.IsEndlessRift;
        bool focusUnlocked = SaveSystem.Instance?.Data?.HasClearedChapter(1) == true && !isEndless;
        // 【2026-12-13 主人拍板「抽奖只抽装备，不要技能和佣兵了」】定向按钮还要该类"有内容"才显示；
        // 候选只剩一类（当前只有装备）时三个定向全隐——否则「装备」定向会和已改名的随机按钮重复。
        bool hasContent = cat.HasValue && _availCats != null && _availCats.Contains(cat.Value);
        bool singleCategory = _availCats == null || _availCats.Count <= 1;
        if (cat.HasValue)
        {
            t.gameObject.SetActive(focusUnlocked && hasContent && !singleCategory);
        }
        else if (rt0 != null && (!focusUnlocked || singleCategory))
        {
            // 【2026-12-13 主人拍板「以预制体为准」】四个按钮原摆在 x=-255/-85/85/255、y 都在 DraftRoot 原行；
            // 只有预制体里的 BtnEquip 被主人单独抬进了面板（y=262）。展开态 DraftRoot 现在保持预制体原位
            //（本地 -99），所以随机按钮必须搬到主人摆好的那个可见位，不能只居中 X ——
            // 只居中会留在 y=0 ⇒ 整组落在面板下，一个按钮都看不见（主人报「抽奖按钮呢」）。
            if (_hasSingleSlotPos)
                rt0.anchoredPosition = _singleSlotPos;
            else
                rt0.anchoredPosition = new Vector2(0f, rt0.anchoredPosition.y);
        }

        var slot = new DraftSlot { Root = t as RectTransform, Cat = cat };
        int idx = _slots.Count;

        slot.Btn = EnsureClickable(t);
        // 【2026-12-14 主人报「引导时不能点的按钮看起来没变灰」】置灰色改用项目统一禁用灰
        // PurchasePriceStyle.BuyDisabledColor（0.55，11-10 主人拍板「所有界面统一置灰」）。
        // 原写法只把默认 disabledColor(0.784 灰) 的 alpha 从 0.502 提到 1，图标实际只暗 21.6%，
        // 肉眼看不出置灰；统一灰压到 0.55 后 icon 主图明显变暗，一眼能分辨「不可点」。
        // 仍只走 Button.interactable + ColorBlock.disabledColor，不碰美术、不碰文字色、不动置灰语义。
        var btnColors = slot.Btn.colors;
        btnColors.disabledColor = PurchasePriceStyle.BuyDisabledColor;
        slot.Btn.colors = btnColors;

        var nameNode = FindDeep(t, "name");
        if (nameNode != null) slot.NameText = nameNode.GetComponent<Text>();
        // 价格节点是按钮的<b>直接</b>子节点，跟 icon / name 平级 —— 不是在 name 下面。
        // 早期写成 FindDeep(nameNode, ...) 导致永远拿不到引用、价格数字不显示。
        var costNode = FindDeep(t, NodeCost);
        if (costNode != null) slot.CostText = costNode.GetComponent<Text>();

        // 【2026-10-13 #7】价格下方的「还差 N」红字（币不够才显示），挂在 Cost 节点下方，不动主人调好的美术。
        if (costNode != null)
        {
            var sf = new GameObject("Shortfall", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            sf.transform.SetParent(costNode, false);
            var sfrt = sf.GetComponent<RectTransform>();
            sfrt.anchorMin = new Vector2(0.5f, 0f);
            sfrt.anchorMax = new Vector2(0.5f, 0f);
            sfrt.pivot = new Vector2(0.5f, 1f);
            sfrt.anchoredPosition = new Vector2(0f, -2f);
            sfrt.sizeDelta = new Vector2(160f, 24f);
            var sft = sf.GetComponent<Text>();
            sft.fontSize = 16;
            sft.color = new Color(1f, 0.42f, 0.42f);   // #FF6B6B
            sft.alignment = TextAnchor.UpperCenter;
            sft.raycastTarget = false;
            sft.horizontalOverflow = HorizontalWrapMode.Overflow;
            var sff = GameFonts.GetChinese();
            if (sff != null) sft.font = sff;
            slot.ShortfallText = sft;
            sf.SetActive(false);
        }

        // 按钮左侧的货币图标（2026-10-07 主人拍板）：建在 Cost 左外侧，不动主人调好的美术。
        if (costNode != null) BuildCoinIcon(slot, costNode);
        else Debug.LogError("[BattleEntryDraftPanel] 抽奖按钮 " + nodeName + " 找不到价格节点 " + NodeCost + "，货币图标没地方挂");

        // 【2026-10-29 主人拍板·实时抽 CD】按钮 CD 遮罩：Filled Vertical（Origin=Top），
        // CD 期间 fillAmount 1→0 = 遮罩从上往下消退（主人给的二选一「转圈 或 遮罩从上到下的过渡」取后者）。
        // 挂在按钮占位节点最上层（AddChild 默认排最后），raycastTarget=false 绝不挡点击；
        // 中央叠一个剩余秒数。LiveMode 才会亮出来（TickLiveCooldown 管显隐与数值）。
        var cdGo = new GameObject("CdMask", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        cdGo.transform.SetParent(t, false);
        var cdRt = cdGo.GetComponent<RectTransform>();
        cdRt.anchorMin = Vector2.zero;
        cdRt.anchorMax = Vector2.one;
        cdRt.offsetMin = Vector2.zero;
        cdRt.offsetMax = Vector2.zero;
        var cdImg = cdGo.GetComponent<Image>();
        cdImg.type = Image.Type.Filled;
        cdImg.fillMethod = Image.FillMethod.Vertical;
        cdImg.fillOrigin = (int)Image.OriginVertical.Top;
        cdImg.fillAmount = 0f;
        cdImg.color = new Color(0f, 0f, 0f, 0.55f);
        cdImg.raycastTarget = false;
        slot.CdMask = cdImg;

        var cdTextGo = new GameObject("CdSec", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        cdTextGo.transform.SetParent(cdGo.transform, false);
        var cdTextRt = cdTextGo.GetComponent<RectTransform>();
        cdTextRt.anchorMin = new Vector2(0.5f, 0.5f);
        cdTextRt.anchorMax = new Vector2(0.5f, 0.5f);
        cdTextRt.pivot = new Vector2(0.5f, 0.5f);
        cdTextRt.sizeDelta = new Vector2(80f, 40f);
        var cdText = cdTextGo.GetComponent<Text>();
        cdText.fontSize = 26;
        cdText.color = Color.white;
        cdText.alignment = TextAnchor.MiddleCenter;
        cdText.raycastTarget = false;
        var cdFont = GameFonts.GetChinese();
        if (cdFont != null) cdText.font = cdFont;
        slot.CdText = cdText;
        cdGo.SetActive(false);

        if (slot.Btn != null)
        {
            int captured = idx;
            slot.Btn.onClick.AddListener(() => OnDraftClicked(captured));
        }
        _slots.Add(slot);
    }

    /// <summary>【2026-10-13 #9】「已连抽 ×N」提示：挂在抽奖容器上方，≥2 才显示（不新建美术节点）。</summary>
    void BuildComboText()
    {
        if (_draftRt == null || _comboText != null) return;
        var go = new GameObject("ComboHint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(_draftRt, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, 120f);   // 抽奖按钮上方
        rt.sizeDelta = new Vector2(260f, 28f);
        var t = go.GetComponent<Text>();
        t.fontSize = 16;
        t.color = new Color(1f, 0.72f, 0.2f);   // #FFB833
        t.alignment = TextAnchor.MiddleCenter;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        var f = GameFonts.GetChinese();
        if (f != null) t.font = f;
        go.SetActive(false);
        _comboText = t;
    }

    /// <summary>【2026-10-13 #9】刷新连抽提示：≥2 显示「已连抽 ×N」；达到 3/5/8 连抽闪一次金。</summary>
    void RefreshCombo()
    {
        if (_comboText == null) return;
        bool show = _comboCount >= 2;
        _comboText.gameObject.SetActive(show);
        if (show) _comboText.text = $"已连抽 ×{_comboCount}";
        if (_comboCount == 3 || _comboCount == 5 || _comboCount == 8)
        {
            if (_comboFlashCo != null) StopCoroutine(_comboFlashCo);
            _comboFlashCo = StartCoroutine(CoComboFlash());
        }
    }

    /// <summary>【2026-10-13 #9】连抽里程碑（3/5/8）金闪三次；保守实现为闪提示本身，不碰按钮 icon 美术。</summary>
    IEnumerator CoComboFlash()
    {
        if (_comboText == null) { _comboFlashCo = null; yield break; }
        Color gold = new Color(1f, 0.72f, 0.2f);
        Color dim = new Color(0.85f, 0.88f, 0.95f);
        for (int i = 0; i < 3; i++)
        {
            _comboText.color = gold;
            _comboText.transform.localScale = Vector3.one * 1.15f;
            yield return new WaitForSecondsRealtime(0.06f);
            _comboText.color = dim;
            _comboText.transform.localScale = Vector3.one;
            yield return new WaitForSecondsRealtime(0.06f);
        }
        _comboText.color = gold;                 // 还原基准金色
        _comboText.transform.localScale = Vector3.one;
        _comboFlashCo = null;
    }

    /// <summary>
    /// 抽奖币池变化的轻量刷新出口（<see cref="BattleManager.AddRunGold"/> / SpendBattleGold 调）：
    /// 【2026-10-21 主人拍板「抽奖数都在顶部」】原按钮上方 DraftPoolChip 计数已拆，
    /// 现在只刷顶栏 DraftDisplay 抽奖币条（BattleUI.UpdateDraftCoin）。
    /// 面板不存在（未建/已销毁）时静默跳过，下次 Show 自然带上最新值。
    /// </summary>
    public static void NotifyPoolGoldChanged(long coins)
    {
        // 顶栏 DraftDisplay 抽奖币条（2026-10-18 主人摆的节点）—— 余额唯一显示处
        BattleUI.Instance?.UpdateDraftCoin(coins);
        // 【2026-10-29 修·主人报「战斗到第二波就不让抽奖，按钮一直显示币不够」】
        // 余额一变必须重算按钮置灰：击杀直发抽奖币（AddRunGold）只涨顶栏数字，
        // 按钮的「还差 N」/ interactable 却停在最后一抽时的旧余额上；置灰时点按钮
        // 连 OnDraftClicked 都不触发 → RefreshLive 永远走不到 → 死锁。
        // RefreshLive 开头有 !_liveMode 守卫，裂隙/引导旧面板路径不受影响。
        Instance?.RefreshLive();
    }

    /// <summary>
    /// 给已有节点补 Button，让它能点。
    /// 优先用节点自己的 Image 做点击反馈；本体没有 Image 时（抽奖按钮就是这种，
    /// 图在子节点 icon 上）用 icon 的 Image —— <b>绝不在本体上硬加 Image</b>，
    /// 否则会多出一块白底盖住美术。
    /// 注意：不创建任何 Text，名字/金额都是主人在预制体里调好的。
    /// </summary>
    static Button EnsureClickable(Transform t)
    {
        var btn = t.GetComponent<Button>();
        if (btn == null) btn = t.gameObject.AddComponent<Button>();
        var g = t.GetComponent<Image>();
        if (g == null)
        {
            var icon = FindDeep(t, "icon");
            if (icon != null) g = icon.GetComponent<Image>();
        }
        if (g != null) btn.targetGraphic = g;
        return btn;
    }

}
