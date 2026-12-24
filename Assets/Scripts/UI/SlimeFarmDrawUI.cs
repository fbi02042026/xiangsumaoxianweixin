using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 局外「史莱姆农场」抽奖界面（2026-12-16 主人拍板形式 E；同日 17:26 三次改版：宝箱 +1 / 凑满 10 奖 / 庆典横幅）。
/// <para>【最新玩法口径】界面打开即农场：场上有几只普通史莱姆走动；底部是「抽奖 / 10连抽」两个按钮
/// （主界面美术自带按钮，命中区透明叠在上面）。</para>
/// <para>压扁是等待 / 演出过程：十连里每只史莱姆**可能带一个宝箱**（稀有 / 史诗必有，普通有几率），
/// 被压扁时头顶向上飘「宝箱 +1」（玩家看不到具体奖励）；宝箱总数恒为 10 个。</para>
/// <para>全部压扁后：统一结算 → 统一发放 → 先弹「抽奖完成」金色庆典横幅（约 0.9s 自动收起，点击可跳过）
/// → 再弹获得弹窗（RewardPopupUI，展示本场 1 / 10 份奖励）→ 关窗后恢复农场。</para>
/// <para>单抽：扣金币 → 场上随机一只史莱姆被压扁（squash 序列帧，不飘宝箱）→ 横幅 → 获得弹窗（1 件）
/// → 关后补一只新的普通史莱姆。</para>
/// <para>十连：扣金币 → 场上史莱姆清空、重新出现 12 只普通 + 1~2 只特殊（稀有 / 史诗，保底规则见 TownDrawDefs）
/// → 它们随机先后自动被压扁，玩家也可以点任意一只手动按扁 → 全压扁后横幅 → 获得弹窗（10 件）→ 关后恢复常驻普通史莱姆。</para>
/// <para>界面形式与其它城镇弹窗一致：顶栏标题 + 右上角关闭 + 顶部资源条（ResourceStrip 借用 / 归还）；
/// 庆典横幅层见 .Result.cs；宝箱飘字见 .Fx.cs；建树见 .Build.cs；付款 / 掷奖 / 发放走 TownDrawSystem。</para>
/// </summary>
public partial class SlimeFarmDrawUI : MonoBehaviour
{
    static SlimeFarmDrawUI _instance;

    /// <summary>场上的一只史莱姆（走动 / 压扁都作用在它身上）。</summary>
    class SlimeView
    {
        public int Index;
        public RectTransform Rt;
        public Button Btn;
        public SlimeFrameAnimator Anim;
        public bool Squashed;
        /// <summary>【2026-12-20】农场攒着的史莱姆（放诱饵出土）：可点 → 免费抽奖；常驻氛围史莱姆恒 false。</summary>
        public bool FarmOwned;
        // 走动
        public Vector2 Pos;
        public Vector2 Dir;
        public float Speed;
        public float TurnTimer;
        public bool Moving;
        public float PauseTimer;
        /// <summary>十连自动压扁时刻（<= 0 表示不自动压扁；单抽常驻史莱姆恒 0）。</summary>
        public float AutoAt;
    }

    GameObject _root;
    RectTransform _field;
    Button _btnSingle;
    Button _btnTen;

    readonly List<SlimeView> _slimes = new List<SlimeView>();
    TownDrawSession _session;
    Coroutine _flowCo;
    bool _busy;          // 结算 / 弹获得窗期间：按钮不可点
    bool _tenRunning;    // 十连自动压扁进行中（此时点史莱姆 = 手动按扁）
    bool _tenFinishing;  // 已进入十连收尾（防重复触发）
    float _tenClock;

    // 【2026-12-21 主人拍板】农场弹窗专用 BGM：开窗顶掉大厅曲，关窗恢复进窗前的曲子。
    GameBgm.Track _bgmBeforeFarm;
    bool _farmBgmActive;

    public bool IsOpen => _root != null && _root.activeSelf;

    // ============================================================
    // 入口（唯一）
    // ============================================================

    public static void Show()
    {
        // 【2026-12-23】未通关全局第 5 关不开放（与入口显隐同源 FeatureUnlock.SlimeFarmOpen）
        if (!FeatureUnlock.SlimeFarmOpen(SaveSystem.Instance?.Data))
        {
            UIManager.Instance?.ShowToast("通关第 5 关后开启史莱姆农场");
            return;
        }
        var ui = Ensure();
        if (ui != null) ui.Open();
    }

    static SlimeFarmDrawUI Ensure()
    {
        if (_instance != null) return _instance;
        var go = new GameObject("SlimeFarmDrawUI", typeof(RectTransform));
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<SlimeFarmDrawUI>();
        _instance.BuildTree();
        return _instance;
    }

    void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
    }

    void OnDestroy()
    {
        RestoreBgmAfterFarm();  // 场景切换 / 异常销毁时也不让农场曲漏到大厅
        AbortDrawVideo();       // 视频层是微信原生全屏层，销毁时一并收掉，防残留盖住大厅
        if (_flowCo != null) { StopCoroutine(_flowCo); _flowCo = null; }
        if (_bannerCo != null) { StopCoroutine(_bannerCo); _bannerCo = null; }
        if (_root != null && _root.activeSelf) ResourceStrip.Release();
        if (_instance == this) _instance = null;
    }

    void Open()
    {
        // 【AGENTS.md §4.6】DDOL 弹窗每次 Show/Open 先 RefreshPopup：重绑相机 + 重算适配（幂等）。
        var canvas = GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.RefreshPopup(canvas, GameConfig.UiSort.TownPopup);

        if (_root != null)
        {
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
        }

        EnterFarmBgm();  // 【2026-12-21】开窗：大厅曲淡出，农场曲淡入

        // 清掉上次残留（中途关窗已结算，这里只兜底）
        if (_flowCo != null) { StopCoroutine(_flowCo); _flowCo = null; }
        if (_session != null) SettleAbandoned();
        _busy = false;
        _tenRunning = false;
        _tenFinishing = false;
        _tenClock = 0f;

        // 界面打开：初始几只普通史莱姆在上面走动
        HideCompleteBanner();
        ClearSlimes();
        SpawnAmbient();
        SetButtonsEnabled(true);
        UpdateHint();

        // 【2026-12-20 诱饵经营】背包满暂存的诱饵先补入；同步农场攒着的史莱姆
        FarmBaitDrop.TryGrantPending();
        SyncFarmSlimes();
        RefreshFarmCount();

        // 【2026-10-24 主人拍板】城镇弹窗顶条资源条统一借全局唯一 ResourceStrip（开窗借、关窗归还）
        if (_root != null)
            ResourceStrip.Show(_root.transform, ResourceStrip.Mode.GoldDia);
        GameFonts.ApplyToHierarchy(transform);
    }

    void Close()
    {
        // 中途关闭不能吞已付款的奖励：把当前场次静默结算发放掉
        if (_session != null) SettleAbandoned();
        AbortDrawVideo();  // 视频播放中点关闭：收掉原生视频层（已付款奖励上面已静默发放）
        OnPanelClosed();   // 【2026-12-20】停掉出怪窗口协程（关掉农场不算浪费已用诱饵——史莱姆已入账）
        if (_flowCo != null) { StopCoroutine(_flowCo); _flowCo = null; }
        _busy = false;
        _tenRunning = false;
        _tenFinishing = false;
        HideCompleteBanner();
        ClearChestFloats();
        ResourceStrip.Release();
        RestoreBgmAfterFarm();  // 【2026-12-21】关窗：大厅曲恢复
        if (_root != null) _root.SetActive(false);
    }

    // ============================================================
    // BGM 生命周期（2026-12-21）
    // ============================================================

    /// <summary>开窗：记住进窗前的曲子（大厅曲），显式切农场曲。SetPending 在前，
    /// 保证 Loading / 片头静音期被拦下的 Play 在解除静音后也会按农场曲恢复，不会把大厅曲放回来。</summary>
    void EnterFarmBgm()
    {
        if (_farmBgmActive) return;
        _bgmBeforeFarm = GameBgm.Current;
        _farmBgmActive = true;
        GameBgm.SetPending(GameBgm.Track.SlimeFarm);
        GameBgm.Play(GameBgm.Track.SlimeFarm);
    }

    /// <summary>关窗：农场曲淡出，恢复进窗前的曲子；进窗前无曲（音乐关 / 静音期）按大厅曲兜底。</summary>
    void RestoreBgmAfterFarm()
    {
        if (!_farmBgmActive) return;
        _farmBgmActive = false;
        var restore = _bgmBeforeFarm;
        if (restore == GameBgm.Track.None || restore == GameBgm.Track.SlimeFarm)
            restore = GameBgm.Track.Town;
        GameBgm.SetPending(restore);
        GameBgm.Play(restore);
    }

    // ============================================================
    // 每帧：史莱姆走动 + 十连自动压扁
    // ============================================================

    void Update()
    {
        if (_root == null || !_root.activeSelf) return;
        float dt = Time.unscaledDeltaTime;
        if (dt > 0.1f) dt = 0.1f;
        TickWalk(dt);
        TickTenAuto(dt);
    }

    void TickWalk(float dt)
    {
        for (int i = 0; i < _slimes.Count; i++)
        {
            var v = _slimes[i];
            if (v == null || v.Rt == null || v.Squashed) continue;
            if (!v.Rt.gameObject.activeSelf) continue;

            if (v.Moving)
            {
                v.TurnTimer -= dt;
                if (v.TurnTimer <= 0f)
                {
                    // 走一阵子：要么原地停一下（idle），要么换个方向继续走
                    if (Random.value < 0.35f)
                    {
                        v.Moving = false;
                        v.PauseTimer = Random.Range(0.35f, 0.9f);
                        v.Anim.Play(TownDrawDefs.FrameState.Idle, TownDrawDefs.FpsIdle, true);
                    }
                    else
                    {
                        StartWalking(v);
                    }
                }
                Vector2 p = v.Pos + v.Dir * v.Speed * dt;
                if (p.x < FieldMinX) { p.x = FieldMinX; v.Dir.x = Mathf.Abs(v.Dir.x); }
                else if (p.x > FieldMaxX) { p.x = FieldMaxX; v.Dir.x = -Mathf.Abs(v.Dir.x); }
                if (p.y < FieldMinY) { p.y = FieldMinY; v.Dir.y = Mathf.Abs(v.Dir.y); }
                else if (p.y > FieldMaxY) { p.y = FieldMaxY; v.Dir.y = -Mathf.Abs(v.Dir.y); }
                v.Pos = p;
                v.Rt.anchoredPosition = p;
                ApplyFlip(v);
            }
            else
            {
                v.PauseTimer -= dt;
                if (v.PauseTimer <= 0f) StartWalking(v);
            }
        }
    }

    void TickTenAuto(float dt)
    {
        if (!_tenRunning || _session == null) return;
        _tenClock += dt;
        for (int i = 0; i < _slimes.Count; i++)
        {
            var v = _slimes[i];
            if (v == null || v.Squashed) continue;
            if (v.AutoAt > 0f && _tenClock >= v.AutoAt)
                SquashSlime(v);
        }
        if (_session.AllSquashed && !_tenFinishing)
        {
            _tenFinishing = true;
            _tenRunning = false;
            _flowCo = StartCoroutine(CoTenFinish());
        }
    }

    // ============================================================
    // 按钮入口
    // ============================================================

    /// <summary>单抽：开抽即预掷 → 有全屏视频则播普通/史诗片、播完发奖弹窗；无视频回退压扁流程。</summary>
    void OnSingleClick()
    {
        if (_busy || _session != null) return;
        TownDrawSession session;
        if (!TownDrawSystem.TryBegin(false, out session)) return;

        _session = session;
        _busy = true;
        SetButtonsEnabled(false);

        // 先预掷一次（缓存进 session）：视频按普通/史诗选片，发奖与选片必须是同一份奖励。
        session.PreRolledPrizes = TownDrawSystem.Resolve(session);
        // 【2026-12-24】勾选「跳过抽奖视频」：不弹视频，直接发奖 + 弹获得窗（复用视频收尾）。
        if (ShouldSkipDrawVideo())
        {
            OnDrawVideoFinished(false);
            UpdateHint();
            return;
        }
        bool epic = HasEpicPrizes(session.PreRolledPrizes);
        if (TryPlayDrawVideo(false, epic, () => OnDrawVideoFinished(false)))
        {
            UpdateHint();
            return;
        }

        var target = PickLiveSlime();
        if (target == null) target = SpawnSlime(0, TownDrawDefs.SlimeColor.Normal, RandomFieldPos(0f), false);
        UpdateHint();
        SquashSlime(target, OnSingleSquashed);
    }

    void OnSingleSquashed()
    {
        if (_session == null) return;
        _session.MarkSquashed(0);
        if (_flowCo == null) _flowCo = StartCoroutine(CoResolveAndPopup(false));
    }

    /// <summary>十连：扣钱前先预检随身仓库空间（不足则提示、不扣钱不消耗次数）→ 预掷 → 有全屏视频则播 10 连普通/史诗片、播完发奖弹窗；无视频回退压扁流程。</summary>
    void OnTenClick()
    {
        if (_busy || _session != null) return;
        // 【2026-12-24 主人拍板「背包空间不足 10 连要提示」】扣钱前预检，不足直接提示并阻止开抽
        List<TownDrawPrize> preview;
        int needCells, freeCells;
        if (!TownDrawSystem.PreviewTen(out preview, out needCells, out freeCells))
        {
            StaminaConfirmPopup.ShowNotice("背包空间不足",
                "随身仓库剩余 " + freeCells + " 格，本次十连预计需要 " + needCells + " 格。\n请先整理背包或解锁更多格子后再抽。",
                "知道了", null);
            return;
        }

        TownDrawSession session;
        if (!TownDrawSystem.TryBegin(true, out session)) return;

        _session = session;
        _busy = true;
        SetButtonsEnabled(false);

        // 预检与选片/发放同源：直接用预掷结果，避免二次掷奖导致「预检够、实发不够」
        session.PreRolledPrizes = preview;
        // 【2026-12-24】勾选「跳过抽奖视频」：不弹视频，直接发奖 + 弹获得窗（复用视频收尾）。
        if (ShouldSkipDrawVideo())
        {
            OnDrawVideoFinished(true);
            UpdateHint();
            return;
        }
        bool epic = HasEpicPrizes(session.PreRolledPrizes);
        if (TryPlayDrawVideo(true, epic, () => OnDrawVideoFinished(true)))
        {
            UpdateHint();
            return;
        }

        _tenRunning = true;
        _tenFinishing = false;
        _tenClock = 0f;
        ClearSlimes();
        BuildTenSlimes(session);
        UpdateHint();
    }

    /// <summary>全屏视频播完：同步发放（与关窗结算互斥，防重复/空发）→ 弹获得弹窗 → 恢复农场。</summary>
    void OnDrawVideoFinished(bool rebuildAmbient)
    {
        if (_flowCo != null) { StopCoroutine(_flowCo); _flowCo = null; }
        var session = _session;
        if (session == null) return;   // 视频播放期间已关窗，奖励已在 SettleAbandoned 结算
        // 视频已是演出，不再弹「抽奖完成」横幅；同步发奖后弹获得弹窗。
        var prizes = TownDrawSystem.Resolve(session);
        TownDrawSystem.GrantAll(prizes);
        _session = null;
        _flowCo = StartCoroutine(CoVideoPopup(rebuildAmbient, prizes, session.IsTen));
    }

    IEnumerator CoVideoPopup(bool rebuildAmbient, List<TownDrawPrize> prizes, bool isTen)
    {
        bool popupClosed = false;
        ShowDrawResultPopup(prizes, isTen, () => popupClosed = true);
        float guard = 0f;
        while (!popupClosed && guard < 120f)
        {
            guard += Time.unscaledDeltaTime;
            yield return null;
        }

        _flowCo = null;
        _busy = false;
        SetButtonsEnabled(true);
        if (rebuildAmbient)
        {
            ClearSlimes();
            SpawnAmbient();
        }
        else
        {
            EnsureAmbientCount();
        }
        UpdateHint();
    }

    /// <summary>玩家点中一只史莱姆：农场攒的 → 免费抽奖；十连期间 → 手动压扁。</summary>
    void OnSlimeClicked(SlimeView v)
    {
        if (_root == null || !_root.activeSelf) return;
        if (v != null && v.FarmOwned) { DoFreeDraw(v); return; }
        if (!_tenRunning || _session == null) return;
        SquashSlime(v);
    }

    // ============================================================
    // 生成 / 压扁
    // ============================================================

    void SpawnAmbient()
    {
        for (int i = 0; i < TownDrawDefs.AmbientSlimeCount; i++)
        {
            var v = SpawnSlime(i, TownDrawDefs.SlimeColor.Normal, RandomFieldPos(110f), false);
            StartWalking(v);
        }
    }

    /// <summary>单抽之后补回常驻普通史莱姆（补到 AmbientSlimeCount 只，多余的被压扁的一并清掉）。</summary>
    void EnsureAmbientCount()
    {
        for (int i = _slimes.Count - 1; i >= 0; i--)
        {
            var v = _slimes[i];
            if (v == null || v.Rt == null || v.Squashed)
            {
                if (v != null && v.Rt != null) Destroy(v.Rt.gameObject);
                _slimes.RemoveAt(i);
            }
        }
        int need = TownDrawDefs.AmbientSlimeCount - _slimes.Count;
        for (int i = 0; i < need; i++)
        {
            int idx = _slimes.Count > 0 ? _slimes[_slimes.Count - 1].Index + 1 : 0;
            var v = SpawnSlime(idx, TownDrawDefs.SlimeColor.Normal, RandomFieldPos(110f), false);
            StartWalking(v);
        }
    }

    void BuildTenSlimes(TownDrawSession session)
    {
        int n = session.Slimes.Count;
        // 十连场上 12 只普通 + 1~2 只特殊（共 13~14 只）：5 列 × 3 行铺在草地活动区（见 .Build.cs 的 TenSlotW/H）
        const int cols = 5;
        for (int i = 0; i < n; i++)
        {
            int row = i / cols;
            int col = i % cols;
            int inRow = (i / cols == (n - 1) / cols) ? (n - (n - 1) / cols * cols) : cols;
            float x = (col - (inRow - 1) * 0.5f) * TenSlotW + Random.Range(-10f, 10f);
            float y = 100f - row * TenSlotH + Random.Range(-10f, 10f);
            var v = SpawnSlime(i, session.Slimes[i], new Vector2(x, y), true);
            var captured = v;
            // 先播 spawn，再进入走动（若中途被压扁则不再走）
            v.Anim.PlayOnce(TownDrawDefs.FrameState.Spawn, TownDrawDefs.FpsSpawn, () =>
            {
                if (captured != null && !captured.Squashed) StartWalking(captured);
            });
        }

        // 随机先后自动压扁：随机排列 → 依次排时刻
        var order = new List<int>();
        for (int i = 0; i < n; i++) order.Add(i);
        for (int i = order.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            int tmp = order[i]; order[i] = order[j]; order[j] = tmp;
        }
        float t = TenAutoStartDelay;
        for (int k = 0; k < order.Count; k++)
        {
            int idx = order[k];
            if (idx >= 0 && idx < _slimes.Count && _slimes[idx] != null)
                _slimes[idx].AutoAt = t + Random.Range(0f, 0.08f);
            t += TenAutoStep;
        }
    }

    SlimeView SpawnSlime(int index, TownDrawDefs.SlimeColor color, Vector2 pos, bool clickable)
    {
        var go = new GameObject("Slime_" + index, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(_field != null ? _field : _root.transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = SlimeSize(color);
        rt.anchoredPosition = pos;
        rt.localScale = Vector3.one;

        var img = go.GetComponent<Image>();
        img.preserveAspect = true;
        img.raycastTarget = true;

        var anim = go.AddComponent<SlimeFrameAnimator>();
        anim.Bind(img, color);

        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        btn.transition = Selectable.Transition.None;

        var view = new SlimeView
        {
            Index = index,
            Rt = rt,
            Btn = btn,
            Anim = anim,
            Pos = pos,
            AutoAt = 0f,
        };
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(() => OnSlimeClicked(view));
        btn.interactable = clickable;
        _slimes.Add(view);
        return view;
    }

    void StartWalking(SlimeView v)
    {
        if (v == null || v.Squashed) return;
        v.Moving = true;
        v.Dir = RandomDir();
        v.Speed = Random.Range(MinWalkSpeed, MaxWalkSpeed);
        v.TurnTimer = Random.Range(1.2f, 2.6f);
        v.Anim.Play(TownDrawDefs.FrameState.Walk, TownDrawDefs.FpsWalk, true);
        ApplyFlip(v);
    }

    static void ApplyFlip(SlimeView v)
    {
        if (v == null || v.Rt == null) return;
        float sx = v.Dir.x >= 0f ? 1f : -1f;
        v.Rt.localScale = new Vector3(sx, 1f, 1f);
    }

    /// <summary>压扁一只史莱姆：锁点击 + 记压扁 +（十连带宝箱则头顶飘「宝箱 +1」）+ 播 squash 一次性序列帧 → 播完隐藏并回调。</summary>
    void SquashSlime(SlimeView v, System.Action onDone = null)
    {
        if (v == null || v.Squashed) return;
        v.Squashed = true;
        v.Moving = false;
        if (v.Btn != null) v.Btn.interactable = false;
        if (_session != null && v.Index >= 0 && v.Index < _session.Total)
        {
            _session.MarkSquashed(v.Index);
            // 十连：带宝箱的史莱姆（稀有 / 史诗必有，普通有几率）被压扁时头顶飘「宝箱 +1」；单抽不涉及宝箱不飘
            if (_session.IsTen && v.Index < _session.HasChest.Count && _session.HasChest[v.Index])
            {
                float h = v.Rt != null ? v.Rt.sizeDelta.y : 75f;
                SpawnChestFloat(v.Pos, h);
            }
        }
        UpdateHint();
        v.Anim.PlayOnce(TownDrawDefs.FrameState.Squash, TownDrawDefs.FpsSquash, () =>
        {
            if (v.Rt != null) v.Rt.gameObject.SetActive(false);
            onDone?.Invoke();
        });
    }

    void ClearSlimes()
    {
        for (int i = 0; i < _slimes.Count; i++)
        {
            var v = _slimes[i];
            if (v != null && v.Rt != null) Destroy(v.Rt.gameObject);
        }
        _slimes.Clear();
        ClearChestFloats();
    }

    SlimeView PickLiveSlime()
    {
        var live = new List<SlimeView>();
        for (int i = 0; i < _slimes.Count; i++)
            if (_slimes[i] != null && !_slimes[i].Squashed && _slimes[i].Rt != null) live.Add(_slimes[i]);
        if (live.Count == 0) return null;
        return live[Random.Range(0, live.Count)];
    }

    Vector2 RandomDir()
    {
        float a = Random.Range(0f, Mathf.PI * 2f);
        return new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.55f).normalized;
    }

    Vector2 RandomFieldPos(float minGap)
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            var p = new Vector2(Random.Range(FieldMinX, FieldMaxX), Random.Range(FieldMinY, FieldMaxY));
            if (minGap <= 0f) return p;
            bool tooClose = false;
            for (int i = 0; i < _slimes.Count; i++)
            {
                var v = _slimes[i];
                if (v == null || v.Squashed) continue;
                if ((v.Pos - p).sqrMagnitude < minGap * minGap) { tooClose = true; break; }
            }
            if (!tooClose) return p;
        }
        return new Vector2(Random.Range(FieldMinX, FieldMaxX), Random.Range(FieldMinY, FieldMaxY));
    }

    // ============================================================
    // 结算 + 获得弹窗
    // ============================================================

    IEnumerator CoTenFinish()
    {
        float wait = 0.35f;
        while (wait > 0f) { wait -= Time.unscaledDeltaTime; yield return null; }
        yield return CoResolveAndPopup(true);
    }

    /// <summary>全部压扁后：统一结算 → 统一发放 → 弹「抽奖完成」庆典横幅 → 再弹获得弹窗 → 关后恢复农场。</summary>
    IEnumerator CoResolveAndPopup(bool rebuildAmbient)
    {
        // 压扁只是等待过程：这里才一次性结算本场全部史莱姆，发一次奖。
        bool isTen = _session != null && _session.IsTen;
        var prizes = TownDrawSystem.Resolve(_session);
        // 发放在弹横幅 / 获得窗之前做完：玩家看到奖励时装备已永久入库、技能已解锁、道具已进随身仓库。
        TownDrawSystem.GrantAll(prizes);
        _session = null;

        // ① 「抽奖完成」金色庆典横幅：约 0.9s 自动收起，玩家点任意处立刻跳过
        ShowCompleteBanner();
        float bannerT = 0f;
        while (!_bannerSkipped && bannerT < BannerAutoClose)
        {
            bannerT += Time.unscaledDeltaTime;
            yield return null;
        }
        HideCompleteBanner();

        // ② 再出获得弹窗（展示本场 1 / 10 份奖励；关窗回调唤醒本协程）
        bool popupClosed = false;
        ShowDrawResultPopup(prizes, isTen, () => popupClosed = true);
        // 兜底上限：弹窗被外部关掉等异常情况不把流程卡死（正常由「确定」立刻唤醒）
        float guard = 0f;
        while (!popupClosed && guard < 120f)
        {
            guard += Time.unscaledDeltaTime;
            yield return null;
        }

        _flowCo = null;
        _busy = false;
        _tenRunning = false;
        _tenFinishing = false;
        SetButtonsEnabled(true);
        if (rebuildAmbient)
        {
            ClearSlimes();
            SpawnAmbient();
        }
        else
        {
            EnsureAmbientCount();
        }
        UpdateHint();
    }

    /// <summary>
    /// 【2026-12-24 主人拍板】十连（IsTen）走十连专属结果演出（RewardPopupUI.ShowTenDraw：一排 10 个、好货随机非首位、
    /// 史诗漩涡→缩小 2s→放大图标砸地颤动+稀有度色旋转描边，演出时后续照 0.5s CD 继续出；稀有只换框）；单抽仍走普通 Show。
    /// </summary>
    void ShowDrawResultPopup(List<TownDrawPrize> prizes, bool isTen, System.Action onClosed)
    {
        var entries = BuildEntries(prizes);
        if (isTen && RewardPopupUI.EnableTenDrawReveal)
            RewardPopupUI.ShowTenDraw(entries, onClosed);
        else
            RewardPopupUI.Show(entries, onClosed);
    }

    /// <summary>把本场奖品转成获得弹窗条目（装备走稀有度框体 + 品质色；技能 / 道具 / 金币 / 钻石各自图标与颜色）。</summary>
    List<RewardPopupUI.Entry> BuildEntries(List<TownDrawPrize> prizes)
    {
        var list = new List<RewardPopupUI.Entry>();
        if (prizes == null) return list;
        for (int i = 0; i < prizes.Count; i++)
        {
            var p = prizes[i];
            if (p == null) continue;

            Sprite icon = null;
            Sprite frame = null;
            Color? nameColor = null;
            string label = p.Title;

            switch (p.Kind)
            {
                case TownDrawDefs.PrizeKind.Equip:
                    if (p.Equip != null)
                    {
                        icon = p.Equip.icon;
                        frame = EquipRarityFrame.SpriteOf(p.Equip.rarity);
                        nameColor = RarityPalette.Get(p.Equip.rarity);
                    }
                    break;
                case TownDrawDefs.PrizeKind.Skill:
                    icon = BattleUI.LoadRunSkillIcon(p.SkillId);
                    if (!string.IsNullOrEmpty(p.SkillId))
                        nameColor = RarityPalette.Get(SkillDraftMeta.Rarity(p.SkillId));
                    break;
                case TownDrawDefs.PrizeKind.Item:
                    icon = ItemDefs.LoadIcon(p.ItemId);
                    label = p.Title + " ×" + p.Amount;
                    nameColor = RarityPalette.Get(p.Tier >= 2 ? Rarity.Epic : Rarity.Rare);
                    break;
                case TownDrawDefs.PrizeKind.Gold:
                    icon = CommonIconSprites.Load("icon_gold");
                    label = "金币 ×" + p.Amount;
                    nameColor = RarityPalette.Gold;
                    break;
                default:
                    icon = CommonIconSprites.Load("icon_diamond_blue");
                    label = "钻石 ×" + p.Amount;
                    nameColor = RarityPalette.Get(Rarity.Rare);
                    break;
            }

            var e = new RewardPopupUI.Entry(icon, label);
            e.nameColor = nameColor;
            e.frameSprite = frame;
            e.drawTier = p.Tier;   // 【2026-12-24】十连专属演出按品质分流（0 普通 / 1 稀有换框 / ≥2 史诗长演出）
            list.Add(e);
        }
        return list;
    }

    /// <summary>中途关窗：已付款场次静默结算发放（不吞奖励、不弹窗）。</summary>
    void SettleAbandoned()
    {
        if (_session == null) return;
        var s = _session;
        _session = null;
        var prizes = TownDrawSystem.Resolve(s);
        TownDrawSystem.GrantAll(prizes);
        Debug.Log("[SlimeFarmDrawUI] 中途关闭：已静默结算并发放 " + prizes.Count + " 份奖励（不丢奖励）");
    }

    void SetButtonsEnabled(bool on)
    {
        if (_btnSingle != null) _btnSingle.interactable = on;
        if (_btnTen != null) _btnTen.interactable = on;
    }

    /// <summary>2026-12-20 主人拍板去掉顶部介绍文字；保留壳，收尾统一刷新「跳过视频」勾选框显隐（2026-12-24）。</summary>
    void UpdateHint() { RefreshSkipVideo(); RefreshPityProgress(); }
}
