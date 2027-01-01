using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Town 内页签切换：所有功能页进 Town 时预加载，点击只做 Show/Hide。
/// 挂在 GuildHallUI 根上，共用 MainBottomNav + TopBar。
/// </summary>
public class TownHubController : MonoBehaviour
{
    public static TownHubController Instance { get; private set; }

    /// <summary>从战斗撤离等回城后，进 Town 自动打开冒险页。</summary>
    public static bool PendingOpenAdventure;

    /// <summary>
    /// 【2026-11-28 主人拍板】战斗失败界面点「去提升」→ 回城后自动打开角色页
    /// （装备强化 / 佣兵 / 天赋都在这一页，玩家下一步就是变强）。
    /// 与 <see cref="PendingOpenAdventure"/> 同款一次性旗；两者同时置位时角色页后消费 → 盖住冒险页。
    /// </summary>
    public static bool PendingOpenCharacter;

    /// <summary>
    /// 进镇预热是否已收起。片头等它结束再起播，避免与 AdventureUI.ShowPage/ApplyAdventureFit
    /// 的同步重活并发——那会占满主线程、把 VideoPlayer 帧推进饿死（片头黑屏几秒）。
    /// 无 controller 视为已收，片头不必等。
    /// </summary>
    public static bool WarmupDone => Instance == null || Instance._warmupDone;

    static GameObject _tavernPrefabCache;
    static GameObject _adventurePrefabCache;

    AdventureLogUI _log;
    TavernUI _tavern;
    AdventureUI _adventure;
    CharacterUI _character;
    MainBottomNav _nav;
    bool _wired;
    bool _pagesPreloaded;
    /// <summary>已经显示过一次的页：这些页再切只是 Show/Hide，不会卡，不用遮挡。</summary>
    readonly System.Collections.Generic.HashSet<MainNavTab> _shownOnce =
        new System.Collections.Generic.HashSet<MainNavTab>();
    /// <summary>首次切页正在协程里等下一帧，期间再点直接忽略（避免叠加两次构建）。</summary>
    bool _firstSwitchBusy;
    /// <summary>等待下一帧执行的切页（连点时取消上一个，只保留最后一次）。</summary>
    Coroutine _pendingSwitch;
    Image _switchVeil;
    MainNavTab _current = MainNavTab.Guild;
    bool _wasLandladyBanned;
    TavernNavBanHud _tavernBanHud;
    /// <summary>进镇预热（含 Loading）已收起：此前主界面被 Loading 盖着，不许弹玩家可见提示。</summary>
    bool _warmupDone;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    // 禁入状态存在 PlayerPrefs 里，倒计时只精确到秒，不必每帧去读
    const float BanPollInterval = 0.25f;
    float _banPollTimer;

    void Update()
    {
        _banPollTimer -= Time.unscaledDeltaTime;
        if (_banPollTimer > 0f) return;
        _banPollTimer = BanPollInterval;

        bool banned = TavernLandladyTease.IsBanned;
        if (_wasLandladyBanned && !banned && _tavern != null)
            _tavern.MarkWelcomeBack();
        _wasLandladyBanned = banned;
        RefreshTavernNavBannedVisual(banned);
        // 【2026-11-16】弹窗占屏时收掉会浮到弹窗上的外层换人气泡（①③），回滚标记防吞
        if (MercSwapHint.PopupOnScreen()) MercSwapHint.DismissOuterOnPopup(rollback: true);
        // 【2026-11-09】首次可升星：进镇预热收起后持续轮询（复用 0.25s 节流，已弹过直接短路）。
        // 不限制当前停在哪个功能页——只要底栏酒馆菜单可见，由 MercStarReadyHint 自行判定。
        if (_warmupDone && _nav != null && _nav.tavernButton != null)
            MercStarReadyHint.TryShow(_nav.tavernButton.transform as RectTransform);
        // 【2026-11-16 主人需求】获得佣兵后的换人指引，三条各只在自己那一页弹：
        // 主界面（Guild）→ 指底部酒馆；酒馆页 → 指「佣兵队列」入口卡；队列弹窗里 → 指那张没上阵的卡。
        // 不按页派发的话，气泡会在酒馆页/队列里也指底栏酒馆按钮，玩家根本没到那一步。
        // （与上面同一节流；几条气泡互相礼让，MercSwapHint 内部判 TutorialHintUI.IsVisible。）
        if (_warmupDone && _nav != null && _nav.tavernButton != null)
        {
            if (_current == MainNavTab.Guild)
                MercSwapHint.TryShowTavernIcon(_nav.tavernButton.transform as RectTransform);
            else if (_current == MainNavTab.Tavern && _tavern != null && _tavern.questButton != null)
                MercSwapHint.TryShowTavernQueue(_tavern.questButton.transform as RectTransform);
        }
        // 【2026-11-25 主人需求】主界面：能解锁宠物 / 有天赋可点 → 箭头气泡指底栏「角色」入口。
        // 两条同时满足也只弹一条（宠物优先，见 PetTalentHint）；进了角色页不再提示（此处只在 Guild 页判）；
        // 引导阶段 guideDone=false 由 PetTalentHint 自行让位；_warmupDone 闸门避开进镇预热点亮。
        if (_warmupDone && _current == MainNavTab.Guild && _nav != null
            && _nav.characterButton != null)
        {
            PetTalentHint.TryShow(_nav.characterButton.transform as RectTransform);
        }
    }

    void RefreshTavernNavBannedVisual(bool banned)
    {
        EnsureNavBound();
        if (_nav == null || _nav.tavernButton == null) return;
        if (_tavernBanHud == null)
            _tavernBanHud = TavernNavBanHud.EnsureOn(_nav.tavernButton);
        _tavernBanHud?.Refresh(banned, TavernLandladyTease.BanRemainingSeconds);
    }

    void Start()
    {
        TownSaveAlign.AlignAll();
        EnsureWired();
        if (!_pagesPreloaded)
            PreloadAllPages();
        ConsumePendingAdventure();
        ConsumePendingCharacter();   // 【2026-11-28】失败界面「去提升」→ 回城直接开角色页（排在冒险页之后，盖住它）
        PetFeatureGuide.TryConsumeOnTown();   // 1-3 首通宠物功能引导（回城后开冒险页阶段，引导内部等预热完成）
        ArenaPopupUI.ConsumePendingOpen();        // 竞技场战斗返回 → 回到竞技场界面（2026-10-31 主人拍板）
        MercFavorUI.ConsumePendingOpen();         // 【T11】羁绊副本返回 → 回到好感界面，不跳冒险页
        StartCoroutine(CoWarmupPages());
        StartCoroutine(CoDefeatComfort());
    }

    /// <summary>
    /// 【2026-10-18 彩蛋批次】连败≥3 回城：等看板娘就位后由前台小姐姐说句安慰；
    /// 最多等 10 秒，等不到就降级为 toast。
    /// </summary>
    IEnumerator CoDefeatComfort()
    {
        string line = TavernEggState.ConsumePendingComfort();
        if (line == null) yield break;
        for (int i = 0; i < 600; i++)
        {
            if (SpeechBubbleTalker.SayFromReceptionist(line)) yield break;
            yield return null;
        }
        UIManager.Instance?.ShowToast(line, true);
    }

    /// <summary>
    /// 进镇预热（2026-09-18 用户要求：加载过程中把要提前加载的都加载掉）：
    /// 亮 Loading 界面 → ① StartupPreloader 预加载常用资源 → ② 把常点页面逐帧
    /// 「点亮一遍再藏回去」完成首次构建 → 收起 Loading。
    /// 之后点任何入口都是纯 Show/Hide。若玩家已经在用某页（回城自动开冒险）则放弃预热。
    /// </summary>
    System.Collections.IEnumerator CoWarmupPages()
    {
        var order = new[] { MainNavTab.Character, MainNavTab.Adventure, MainNavTab.Tavern, MainNavTab.Log };

        // 玩家已在用某页（回城自动开冒险）→ 不遮、不预热
        foreach (var tab in order)
        {
            var mb0 = PageOf(tab) as MonoBehaviour;
            if (mb0 != null && mb0.gameObject.activeSelf)
            {
                _warmupDone = true;   // 玩家已在用某页：本就不遮 Loading，主界面直接可见
                yield break;
            }
        }

        var loading = EnsureWarmupLoading();

        // ① 常用资源预加载（字体 / 底图 / 插图 / 图标 / 城镇页 prefab）
        if (loading != null)
        {
            var lv = loading;
            yield return StartCoroutine(StartupPreloader.Run((v, tip) =>
            {
                if (lv != null)
                {
                    lv.SetProgress(0.05f + v * 0.35f);
                    if (!string.IsNullOrEmpty(tip)) lv.SetTip(tip);
                }
            }));
        }
        else
        {
            yield return StartCoroutine(StartupPreloader.Run(null));
        }

        // ② 常点页面逐帧构建一次（首建成本提前摊掉）
        for (int i = 0; i < order.Length; i++)
        {
            var tab = order[i];
            var page = PageOf(tab);
            var mb = page as MonoBehaviour;
            if (page == null || mb == null) continue;
            if (mb.gameObject.activeSelf) continue;
            // 【2026-10-19 修复】预热点亮不是真实进店：酒馆页跳过老板娘问候，
            // 否则新进游戏人在公会大厅就弹「又去裂隙了？」，且当天真进酒馆反而没问候。
            if (page is TavernUI warmTavern) warmTavern.SuppressEggOnce = true;
            // 【2026-10-28 主人报「一进还是出现会长说第七小队的剧情」】同一坑，冒险页：
            // 预热点亮会走 AdventureUI.ShowPage → 支线岛情报指引在 Loading 后面就开播
            // （同页的「上一局意外退出」询问也一样会在预热帧里弹出来）。
            // 预热不是玩家进冒险页 → 这一趟跳过玩家可见弹窗（不写已播标记、不清中断快照，
            // 玩家真进冒险页时照常弹）。先例 = 酒馆 TavernUI.SuppressEggOnce。
            if (page is AdventureUI warmAdventure) warmAdventure.SuppressGuideOnce = true;
            if (loading != null)
            {
                loading.SetTip(LoadingFlavorText.Next());
                loading.SetProgress(0.4f + 0.55f * ((i + 1) / (float)order.Length));
            }
            page.ShowPage();
            _shownOnce.Add(tab);
            yield return null;
            page.HidePage();
        }

        if (loading != null)
        {
            loading.SetTip(LoadingFlavorText.Next());
            loading.SetProgress(1f);
            yield return null;
            Destroy(loading.gameObject);
        }
        ShowGuildOnly(); // 恢复大厅底图状态（清掉预热期间页面设置的 overlay 模式）
        _warmupDone = true;   // Loading 已收起，此后才允许弹玩家可见提示
        GlobalToastUI.FlushHeldToast();   // 放出预热期间攥住的 toast（如宠物引导第一拍）
    }

    /// <summary>预热用的 Loading 实例（自己持有，不抢 BattleLoadingOverlay 的单例，避免被场景流程提前 Hide）。</summary>
    LoadingUI EnsureWarmupLoading()
    {
        var prefab = Resources.Load<GameObject>(LoadingUI.ResourcePath);
        if (prefab == null) return null;
        var go = Instantiate(prefab, transform, false);
        go.name = "WarmupLoading";
        var ui = go.GetComponent<LoadingUI>() ?? go.AddComponent<LoadingUI>();
        ui.PrepareCanvas();
        ui.SetTip(LoadingFlavorText.Next());
        ui.SetProgress(0.05f);
        go.transform.SetAsLastSibling();
        return ui;
    }

    /// <summary>回城后打开冒险页（撤离等场景用）。可在 Bootstrap 完成后再调一次。
    /// 【2026-12-31 主人「回到主界面 若开启新功能 在没有其他界面的情况下优先弹这个界面 不要到了冒险界面才弹」】
    /// 欠弹新功能开启窗时先不让位：记下旗位、保留 PendingOpenAdventure，等新功能窗关掉后由
    /// <see cref="TownFeatureUnlockDriver.OnPopupClosed"/> 回调本方法补开冒险页。</summary>
    public static void ConsumePendingAdventure()
    {
        if (!PendingOpenAdventure) return;
        if (TownFeatureUnlockDriver.HasPending)
        {
            TownFeatureUnlockDriver.DeferAdventureOpen();
            return;
        }
        PendingOpenAdventure = false;
        if (Instance == null) return;
        Instance.OpenAdventure(suppressGuide: true);
    }

    /// <summary>回城后打开角色页（2026-11-28 失败界面「去提升」用）。与 ConsumePendingAdventure 同款一次性旗。</summary>
    public static void ConsumePendingCharacter()
    {
        if (!PendingOpenCharacter) return;
        PendingOpenCharacter = false;
        if (Instance == null) return;
        Instance.OpenCharacter();
    }

    /// <param name="suppressGuide">
    /// true = 这次是撤离/返回城镇的「自动开页」，不是玩家自己点进冒险页。
    /// 与进镇预热 CoWarmupPages 的 SuppressGuideOnce 同一口径：跳过本页插播的支线岛情报指引
    /// 等玩家可见弹窗，且不写已播标记，等玩家自己点进冒险页时照常播。
    /// </param>
    public void OpenAdventure(bool suppressGuide = false)
    {
        TownSaveAlign.AlignAll();
        EnsureWired();
        if (!_pagesPreloaded) PreloadAllPages();
        // 撤离回城时不要再被教程拦截进战斗
        _nav?.SetSelected(MainNavTab.Adventure, notify: false);
        _tavern?.HidePage();
        _character?.HidePage();
        _log?.HidePage();
        if (suppressGuide && _adventure != null) _adventure.SuppressGuideOnce = true;
        _adventure?.ShowPage();
        _current = MainNavTab.Adventure;
        Debug.Log($"[BgmDiag] OpenAdventure before Town current={GameBgm.Current}");
        GameBgm.Play(GameBgm.Track.Town);
    }

    void OnDestroy()
    {
        if (_nav != null)
            _nav.OnTabSelected -= OnTabSelected;
        if (Instance == this) Instance = null;
    }

    public static TownHubController EnsureOn(GameObject hallRoot)
    {
        if (hallRoot == null) return null;
        var hub = hallRoot.GetComponent<TownHubController>();
        if (hub == null) hub = hallRoot.AddComponent<TownHubController>();
        hub.EnsureWired();
        return hub;
    }

    /// <summary>Town 启动时调用：实例化并 Preload 全部功能页（隐藏）</summary>
    public void PreloadAllPages()
    {
        if (_pagesPreloaded) return;
        EnsureNavBound();
        EnsureTavernPreloaded();
        EnsureAdventurePreloaded();
        EnsureCharacterPreloaded();
        EnsureLogPreloaded();
        _pagesPreloaded = true;
        ShowGuildOnly();
        if (_nav != null)
            _nav.SetSelected(MainNavTab.Guild, notify: false);
        _current = MainNavTab.Guild;
        _shownOnce.Add(MainNavTab.Guild);   // 公会页是进 Town 的默认页，不算「首次点击」
        _wired = true;
    }

    public void EnsureWired()
    {
        EnsureNavBound();
        if (!_pagesPreloaded)
            return;
        if (!_wired)
        {
            ShowGuildOnly();
            if (_nav != null)
                _nav.SetSelected(MainNavTab.Guild, notify: false);
            _wired = true;
        }
    }

    bool OnTabOverride(MainNavTab tab)
    {
        if (tab == MainNavTab.Guild || tab == MainNavTab.Tavern || tab == MainNavTab.Adventure
            || tab == MainNavTab.Character || tab == MainNavTab.Log)
        {
            SwitchTab(tab);
            return true;
        }
        return false;
    }

    void OnTabSelected(MainNavTab tab) { }

    /// <summary>轻量切页：无 Instantiate / Resources.Load</summary>
    public void SwitchTab(MainNavTab tab)
    {
        if (!_pagesPreloaded)
            PreloadAllPages();

        // 每一页第一次显示时要同步构建整页内容（冒险日志最重：要对齐存档 + 建整个列表），
        // 同步做会卡一帧、点击像没反应。这里先亮一层全屏罩、拖到下一帧才真切，
        // 让点击立刻有反馈，构建开销藏在罩后面。第二次以后是纯 Show/Hide，直接走。
        if (!_firstSwitchBusy && !_shownOnce.Contains(tab))
        {
            _firstSwitchBusy = true;
            StartCoroutine(CoFirstSwitch(tab));
            return;
        }

        // 第二次以后：底栏高亮已在 MainBottomNav.HandleClick 里当帧生效，
        // 这里把整段切页推到下一帧，避免点击这一帧就承担整页重建（点了像卡住）。
        if (_pendingSwitch != null) StopCoroutine(_pendingSwitch);
        _pendingSwitch = StartCoroutine(CoSwitchNextFrame(tab));
    }

    System.Collections.IEnumerator CoSwitchNextFrame(MainNavTab tab)
    {
        yield return null;
        _pendingSwitch = null;
        SwitchTabNow(tab);
        _shownOnce.Add(tab);
    }

    System.Collections.IEnumerator CoFirstSwitch(MainNavTab tab)
    {
        var veil = EnsureSwitchVeil();
        if (veil != null)
        {
            veil.transform.SetAsLastSibling();
            veil.gameObject.SetActive(true);
        }
        yield return null;          // 先让罩渲染出来一帧，再承担构建开销
        SwitchTabNow(tab);
        _shownOnce.Add(tab);
        _firstSwitchBusy = false;
        if (veil != null)
            veil.gameObject.SetActive(false);
    }

    Image EnsureSwitchVeil()
    {
        if (_switchVeil != null) return _switchVeil;
        var go = new GameObject("SwitchVeil", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        _switchVeil = go.GetComponent<Image>();
        _switchVeil.color = new Color(0f, 0f, 0f, 0.35f);
        _switchVeil.raycastTarget = true;   // 顺手吃掉这期间的多余点击
        go.SetActive(false);
        return _switchVeil;
    }

    void SwitchTabNow(MainNavTab tab)
    {
        if (tab == MainNavTab.Tavern && TavernLandladyTease.IsBanned)
        {
            if (_tavernBanHud == null && _nav != null)
                _tavernBanHud = TavernNavBanHud.EnsureOn(_nav.tavernButton);
            _tavernBanHud?.ShowBannedBubble();
            // 停在当前页，底栏选中也还原
            if (_nav != null)
                _nav.SetSelected(_current, notify: false);
            return;
        }

        // 【2026-11-24】切到别的页时收掉「换人引导」外层气泡：气泡跟随的目标页已被 Hide，
        // TutorialHintUI 的目标失效 ghost 分支会沿用旧位置继续挂满 5s（保位设计，全局不能动），
        // 表现就是切到冒险页气泡不消失。回滚标记，玩家回原页（还没完成上阵）时重新弹。
        // 只认 MercSwapHint 外层①③，其它引导零影响。
        if (_current != tab && tab != MainNavTab.Guild && tab != MainNavTab.Tavern)
            MercSwapHint.DismissOuterOnPopup(rollback: true);

        // 【2026-11-25 主人拍板】天赋/宠物白气泡只属于主界面：切到角色页等其它页立刻收掉，不留残影
        if (tab != MainNavTab.Guild) PetTalentHint.DismissIfShowing();
        _current = tab;
        _nav?.SetSelected(tab, notify: false);

        // 目标页已在前台：只保持底栏高亮，不再重跑 ShowPage。
        // 之前每次点同一入口都会整页重建（背包/地图/日志列表全量重来），点一下卡一帧。
        var target = PageOf(tab);
        if (target != null && IsPageActive(target))
            return;

        // 已经隐藏的页不再跑 HidePage：Hide 里若销毁整页内容，重复调用纯属浪费。
        HideIfVisible(_tavern);
        HideIfVisible(_adventure);
        HideIfVisible(_character);
        HideIfVisible(_log);

        if (tab == MainNavTab.Tavern)
        {
            TutorialDirector.Instance?.NotifyTownTab(tab);
            _tavern?.ShowPage();
            GameBgm.Play(GameBgm.Track.Tavern);
        }
        else if (tab == MainNavTab.Adventure)
        {
            _adventure?.ShowPage();
            TutorialDirector.Instance?.NotifyAdventureOpened();
            Debug.Log($"[BgmDiag] SwitchTabNow Adventure before Town current={GameBgm.Current}");
            GameBgm.Play(GameBgm.Track.Town);
        }
        else if (tab == MainNavTab.Character)
        {
            TutorialDirector.Instance?.NotifyTownTab(tab);
            _character?.ShowPage();
            // 2026-11-23 酒馆气泡模式：玩家自己点进角色页时通知宠物引导推进（不再由引导自动切页）
            PetFeatureGuide.NotifyCharacterPageOpened();
            GameBgm.Play(GameBgm.Track.Town);
        }
        else if (tab == MainNavTab.Log)
        {
            EnsureLogPreloaded();
            _log?.ShowPage();
            GameBgm.Play(GameBgm.Track.Town);
        }
        else
        {
            ShowGuildOnly();
            GameBgm.Play(GameBgm.Track.Town);
        }
    }

    ITownPage PageOf(MainNavTab tab)
    {
        if (tab == MainNavTab.Tavern) return _tavern;
        if (tab == MainNavTab.Adventure) return _adventure;
        if (tab == MainNavTab.Character) return _character;
        if (tab == MainNavTab.Log) return _log;
        return null;
    }

    static bool IsPageActive(ITownPage page)
    {
        var mb = page as MonoBehaviour;
        return mb != null && mb.gameObject.activeSelf;
    }

    static void HideIfVisible(ITownPage page)
    {
        if (page == null) return;
        if (!IsPageActive(page)) return;
        page.HidePage();
    }

    void ShowGuildOnly()
    {
        TavernUI.SetGuildHallOverlayMode(false);
        TownSharedChrome.RaiseSharedChrome(transform);

        // 显示公会页 = 底栏默认入口，必须把选中态拉回公会。
        // 预热协程会逐页 ShowPage，而 AdventureLogUI.ShowPage() 里会把底栏钉成 Log，
        // 预热结束回到公会页时若不还原，玩家一进主界面就看到「冒险日志」亮着。
        // notify:false：只刷视觉，不走 OnTabSelected / OnTabClickOverride，避免切页回环。
        EnsureNavBound();
        _nav?.SetSelected(MainNavTab.Guild, notify: false);
        _current = MainNavTab.Guild;
    }

    void EnsureNavBound()
    {
        if (_nav != null) return;
        _nav = GetComponentInChildren<MainBottomNav>(true);
        if (_nav == null) _nav = MainBottomNav.Instance;
        if (_nav == null) return;
        _nav.OnTabSelected -= OnTabSelected;
        _nav.OnTabSelected += OnTabSelected;
        _nav.OnTabClickOverride -= OnTabOverride;
        _nav.OnTabClickOverride += OnTabOverride;
    }

    void EnsureCharacterPreloaded()
    {
        if (_character != null) return;

        var prefab = Resources.Load<GameObject>("Prefabs/Town/CharacterUI");
        if (prefab != null)
        {
            var go = Instantiate(prefab, transform, false);
            go.name = "CharacterUI";
            _character = go.GetComponent<CharacterUI>();
            if (_character == null) _character = go.AddComponent<CharacterUI>();
        }
        else
        {
            var go = new GameObject("CharacterUI", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            Stretch(go);
            _character = go.AddComponent<CharacterUI>();
        }

        _character.PreloadOnce();
        _character.HidePage();
    }

    void EnsureLogPreloaded()
    {
        if (_log != null) return;

        var prefab = Resources.Load<GameObject>("Prefabs/Town/AdventureLogUI");
        if (prefab != null)
        {
            var go = Instantiate(prefab, transform, false);
            go.name = "AdventureLogUI";
            Stretch(go);
            _log = go.GetComponent<AdventureLogUI>();
            if (_log == null) _log = go.AddComponent<AdventureLogUI>();
        }
        else
        {
            var go = new GameObject("AdventureLogUI", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            Stretch(go);
            _log = go.AddComponent<AdventureLogUI>();
        }

        _log.PreloadOnce();
        _log.HidePage();
    }

    public void OpenCharacter()
    {
        EnsureWired();
        if (!_pagesPreloaded) PreloadAllPages();
        _nav?.SetSelected(MainNavTab.Character, notify: true);
        SwitchTab(MainNavTab.Character);
    }

    public void OpenAdventureLog()
    {
        EnsureWired();
        if (!_pagesPreloaded) PreloadAllPages();
        _nav?.SetSelected(MainNavTab.Log, notify: false);
        SwitchTab(MainNavTab.Log);
    }

    void EnsureAdventurePreloaded()
    {
        if (_adventure != null) return;

        var prefab = Resources.Load<GameObject>("Prefabs/Town/AdventureUI");
        if (prefab != null)
        {
            var go = Instantiate(prefab, transform, false);
            go.name = "AdventureUI";
            _adventure = go.GetComponent<AdventureUI>();
            if (_adventure == null) _adventure = go.AddComponent<AdventureUI>();
        }
        else
        {
            // 兜底：资源路径断链时仍可用运行时建树
            var go = new GameObject("AdventureUI", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            Stretch(go);
            _adventure = go.AddComponent<AdventureUI>();
        }

        _adventure.PreloadOnce();
        _adventure.HidePage();
    }

    void EnsureTavernPreloaded()
    {
        if (_tavern != null) return;

        if (_tavernPrefabCache == null)
            _tavernPrefabCache = Resources.Load<GameObject>("Prefabs/Town/TavernUI");

        if (_tavernPrefabCache != null)
        {
            var go = Instantiate(_tavernPrefabCache, transform, false);
            go.name = "TavernUI";
            _tavern = go.GetComponent<TavernUI>();
            if (_tavern == null) _tavern = go.AddComponent<TavernUI>();
        }
        else
        {
            var runtime = new GameObject("TavernUI", typeof(RectTransform));
            runtime.transform.SetParent(transform, false);
            Stretch(runtime);
            _tavern = runtime.AddComponent<TavernUI>();
        }

        _tavern.PreloadOnce();
        _tavern.HidePage();
    }

    static void Stretch(GameObject go)
    {
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    public void OpenTavern()
    {
        EnsureWired();
        if (!_pagesPreloaded) PreloadAllPages();
        _nav?.SetSelected(MainNavTab.Tavern, notify: true);
        SwitchTab(MainNavTab.Tavern);
    }

    public void OpenGuild()
    {
        EnsureWired();
        if (!_pagesPreloaded) PreloadAllPages();
        _nav?.SetSelected(MainNavTab.Guild, notify: true);
        SwitchTab(MainNavTab.Guild);
    }

    // 兼容旧调用
    void ApplyTab(MainNavTab tab) => SwitchTab(tab);
}
