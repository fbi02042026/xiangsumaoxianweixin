using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 局外「史莱姆农场」抽奖界面（2026-12-27 主人拍板改版：不按压扁、改「抽取」抽一只少一只；
/// 去掉诱饵与农田升级，只有单抽 / 10连；新增「史诗史莱姆王」）。
/// <para>【玩法口径】界面打开即农场：场上普通史莱姆按存档数量走动（首次 4 只，之后每 10 分钟有概率 +1，最多 20 只）；
/// 点普通史莱姆播放压扁动画并给少量金币/道具后消失，点史莱姆王弹出随机台词气泡（不可压扁）。
/// 底部「抽奖 / 10连抽」按钻石 + 广告：单抽每日首次免费 → 第二次看广告 → 之后 50 钻，十连 450 钻
/// （见 <see cref="SlimeFarmDrawUI.SingleDraw"/>）；诱饵图标可开启 30 分钟刷新加速（见 <see cref="SlimeFarmDrawUI.BaitBuff"/>）。</para>
/// 【2026-12-31】史诗史莱姆王 = 好货预告：保底将触发（保底计数 ≥ <see cref="TownDrawDefs.PityLegendPulls"/> -
/// <see cref="TownDrawDefs.KingGoodWindowPulls"/>）必出现，或每次抽完小概率出现；王在场时接下来
/// <see cref="TownDrawDefs.KingGoodWindowPulls"/> 抽内大概率出史诗（单抽 <see cref="TownDrawDefs.KingSingleGoodChance"/>、
/// 十连保底位 <see cref="TownDrawDefs.KingGuaranteeLegendChance"/>），抽到史诗及以上或预告抽数用完王消失（不再抽中王加成）。</para>
/// <para>演出：有全屏视频（见 <see cref="SlimeFarmDrawUI.Video"/>）时点按钮先抽走史莱姆 → 播视频 → 发奖弹窗 → 回农场；
/// 勾选跳过视频 / 无视频时走「抽走动画 → 抽奖完成横幅 → 获得弹窗」回退流程。发奖唯一出口仍为 <see cref="TownDrawSystem"/>。</para>
/// </summary>
public partial class SlimeFarmDrawUI : MonoBehaviour
{
    static SlimeFarmDrawUI _instance;

    /// <summary>场上的一只史莱姆（走动 / 被抽走都作用在它身上）。</summary>
    class SlimeView
    {
        public int Index;
        public RectTransform Rt;
        public Button Btn;
        public SlimeFrameAnimator Anim;
        /// <summary>已被抽走（不再参与走动 / 计数，等待销毁）。</summary>
        public bool Taken;
        /// <summary>【2026-12-27】史诗史莱姆王（十连加成；抽完消失）。</summary>
        public bool IsKing;
        /// <summary>【2026-12-20 诱饵经营停用，字段保留】农场攒着的史莱姆（放诱饵出土）。</summary>
        public bool FarmOwned;
        /// <summary>【2026-12-31】是否计入存档农场数量（定时刷新/初始生成的普通史莱姆 = true；抽奖演出临时补的 = false）。</summary>
        public bool FieldCounted;
        /// <summary>【2026-12-31】闪光史莱姆（金色染色，压扁必出大奖；槽位持久化在存档 farmShinySlots）。</summary>
        public bool IsShiny;
        // 走动
        public Vector2 Pos;
        public Vector2 Dir;
        public float Speed;
        public float TurnTimer;
        public bool Moving;
        public float PauseTimer;
    }

    GameObject _root;
    RectTransform _field;
    Button _btnSingle;
    Button _btnTen;

    readonly List<SlimeView> _slimes = new List<SlimeView>();
    /// <summary>史莱姆王头顶名牌（挂 _field 跟随移动，不吃史莱姆左右翻转镜像）。</summary>
    RectTransform _kingNameplate;
    TownDrawSession _session;
    Coroutine _flowCo;
    bool _busy;          // 结算 / 弹获得窗期间：按钮不可点

    // 抽取动画（不按压扁）：轻微上浮放大 → 收缩淡出消失
    const float TakeAwayTime = 0.36f;
    const float TakeAwayRise = 70f;
    /// <summary>无视频回退：抽走动画播完再弹横幅 / 结果（秒）。</summary>
    const float TakeAwayWait = 0.5f;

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

        // 开窗铺一批普通史莱姆（存档里有王在场则一并上场）；保底将触发时补上史莱姆王（好货预告）
        HideCompleteBanner();
        ClearChestFloats();
        SyncKingState();
        SpawnField();
        RefreshSquashMeters();
        SetButtonsEnabled(true);
        UpdateHint();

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
        OnPanelClosed();   // 【2026-12-20】停掉出怪窗口协程（诱饵经营已停用，保留收尾）
        if (_flowCo != null) { StopCoroutine(_flowCo); _flowCo = null; }
        _busy = false;
        HideCompleteBanner();
        ClearChestFloats();
        ResourceStrip.Release();
        HideKingBubble();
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
    // 每帧：史莱姆走动
    // ============================================================

    void Update()
    {
        if (_root == null || !_root.activeSelf) return;
        float dt = Time.unscaledDeltaTime;
        if (dt > 0.1f) dt = 0.1f;
        TickWalk(dt);
        TickFieldSpawn();
        TickBaitBuffLabel();
    }

    void TickWalk(float dt)
    {
        for (int i = 0; i < _slimes.Count; i++)
        {
            var v = _slimes[i];
            if (v == null || v.Rt == null || v.Taken) continue;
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
                if (v.IsKing)
                {
                    FollowKingNameplate(v.Pos);
                    FollowKingBubble(v.Pos);
                }
            }
            else
            {
                v.PauseTimer -= dt;
                if (v.PauseTimer <= 0f) StartWalking(v);
            }
        }
    }

    // ============================================================
    // 按钮入口（单抽入口在 SlimeFarmDrawUI.SingleDraw.cs：每日免费 / 看广告 / 钻石）
    // ============================================================

    /// <summary>十连：先清场补满展示史莱姆并选普通目标（王留在场上只做预告，不抽走）→ 预检随身仓库空间 → 钻石二次确认扣费 → 抽走选中目标 → 有全屏视频则播 10 连普通/史诗片；无视频回退。</summary>
    void OnTenClick()
    {
        if (_busy || _session != null) return;

        // 【2026-12-24 主人拍板「背包空间不足 10 连要提示」】扣钱前预检，不足直接提示并阻止开抽
        List<TownDrawPrize> preview;
        int needCells, freeCells;
        TownDrawSession previewSession;
        if (!TownDrawSystem.PreviewTen(out preview, out needCells, out freeCells, out previewSession))
        {
            StaminaConfirmPopup.ShowNotice("背包空间不足",
                "随身仓库剩余 " + freeCells + " 格，本次十连预计需要 " + needCells + " 格。\n请先整理背包或解锁更多格子后再抽。",
                "知道了", null);
            return;
        }

        // 【2026-12-31】十连改按钻石 450 抽：钻石扣费先经 DiamondSpendGate 二次确认，确认后才扣钻开抽
        DiamondSpendGate.Request("十连抽", "花费 " + TownDrawDefs.TenCostDiamond + " 钻石十连抽 10 次？",
            TownDrawDefs.TenCostDiamond, () =>
            {
                if (_busy || _session != null) return;
                TownDrawSession session;
                // 预检结果直接转正（PreRolledPrizes 已带好）：预检 / 选片 / 发放同一份奖励，不再二次掷奖
                if (!TownDrawSystem.TryBegin(true, out session, previewSession)) return;

                _session = session;
                _busy = true;
                SetButtonsEnabled(false);

                // 确认扣费后才补演出用的临时史莱姆（取消确认不会在场上留下多余史莱姆）
                EnsureFieldFullForTen();
                var picked = PickTenFieldSlimes();
                // 抽取：抽走选中的普通展示只（王留在场上，抽到史诗后收尾才消失）
                for (int i = 0; i < picked.Count; i++) TakeSlimeAway(picked[i], i * 0.02f);

                // 【2026-12-24】勾选「跳过抽奖视频」：不弹视频，直接发奖 + 弹获得窗（复用视频收尾）。
                if (ShouldSkipDrawVideo())
                {
                    OnDrawVideoFinished();
                    UpdateHint();
                    return;
                }
                bool epic = HasEpicPrizes(session.PreRolledPrizes);
                if (TryPlayDrawVideo(true, epic, OnDrawVideoFinished))
                {
                    UpdateHint();
                    return;
                }

                // 无视频回退：等抽走动画播完 → 「抽奖完成」横幅 → 获得弹窗
                if (_flowCo == null) _flowCo = StartCoroutine(CoResolveAndPopup(TakeAwayWait));
                UpdateHint();
            }, "确认", GameConfig.UiSort.TownConfirm);
    }

    /// <summary>全屏视频播完：同步发放（与关窗结算互斥，防重复/空发）→ 弹获得弹窗 → 恢复农场。</summary>
    void OnDrawVideoFinished()
    {
        if (_flowCo != null) { StopCoroutine(_flowCo); _flowCo = null; }
        var session = _session;
        if (session == null) return;   // 视频播放期间已关窗，奖励已在 SettleAbandoned 结算
        // 视频已是演出，不再弹「抽奖完成」横幅；同步发奖后弹获得弹窗。
        var prizes = TownDrawSystem.Resolve(session);
        TownDrawSystem.GrantAll(prizes);
        _session = null;
        _flowCo = StartCoroutine(CoVideoPopup(prizes, session.IsTen));
    }

    IEnumerator CoVideoPopup(List<TownDrawPrize> prizes, bool isTen)
    {
        bool popupClosed = false;
        ShowDrawResultPopup(prizes, isTen, () => popupClosed = true);
        float guard = 0f;
        while (!popupClosed && guard < 120f)
        {
            guard += Time.unscaledDeltaTime;
            yield return null;
        }
        FinishDrawFlow();
    }

    /// <summary>抽奖收尾（视频 / 回退共用）：解锁按钮 → 场上空则补一批 → 同步王在场/消失 → 按保底/幸运判定是否出现王 → 刷新提示。</summary>
    void FinishDrawFlow()
    {
        _flowCo = null;
        _busy = false;
        SetButtonsEnabled(true);
        SyncKingView();
        TrySpawnKingAfterDraw();
        UpdateHint();
    }

    // ============================================================
    // 场上史莱姆（抽一只少一只）
    // ============================================================

    /// <summary>按存档数量铺出场上普通史莱姆（首次 4 只；离线期间到点判定补算；存档里王在场则一并放上）。</summary>
    void SpawnField()
    {
        InitFieldPopulation();
        ProcessOfflineFieldSpawn();
        ClearSlimes();
        var data = SaveSystem.Instance?.Data;
        int n = data != null ? Mathf.Clamp(data.farmSlimeCount, 0, TownDrawDefs.FieldSlimeMax) : 0;
        EnsureShinyRolled(data, n);
        for (int i = 0; i < n; i++)
            SpawnFieldSlime(i, TownDrawDefs.SlimeColor.Normal, RandomFieldPos(60f), IsShinySlot(data, i));
        if (data != null && data.townDrawKingActive) SpawnKing();
    }

    SlimeView SpawnFieldSlime(int index, TownDrawDefs.SlimeColor color, Vector2 pos, bool shiny = false)
    {
        var v = SpawnSlime(index, color, pos, true);
        if (v != null)
        {
            v.FieldCounted = true;
            v.IsShiny = shiny;
            if (shiny)
            {
                v.Rt.sizeDelta = SlimeSize(color) * 1.08f;
                AddShinyHalo(v.Rt);
            }
            var captured = v;
            // 先播 spawn 再进入走动（若中途被抽走 / 压扁则不再走）
            v.Anim.PlayOnce(TownDrawDefs.FrameState.Spawn, TownDrawDefs.FpsSpawn, () =>
            {
                if (captured != null && !captured.Taken) StartWalking(captured);
            });
        }
        return v;
    }

    /// <summary>场上活着的史莱姆数量（含史莱姆王、不含已抽走）。</summary>
    int CountAliveAll()
    {
        int n = 0;
        for (int i = 0; i < _slimes.Count; i++)
        {
            var v = _slimes[i];
            if (v != null && !v.Taken && v.Rt != null) n++;
        }
        return n;
    }

    /// <summary>场上活着的普通史莱姆数量（不含王、不含已抽走）。</summary>
    int CountNormalAlive()
    {
        int n = 0;
        for (int i = 0; i < _slimes.Count; i++)
        {
            var v = _slimes[i];
            if (v != null && !v.Taken && !v.IsKing && v.Rt != null) n++;
        }
        return n;
    }

    /// <summary>单抽前：场上没有普通史莱姆时临时补 1 只做抽走演出（不占存档数量，抽走即销毁）。</summary>
    void EnsureFieldForSingle()
    {
        if (CountNormalAlive() >= 1) return;
        var v = SpawnFieldSlime(-1, TownDrawDefs.SlimeColor.Normal, RandomFieldPos(0f));
        if (v != null) v.FieldCounted = false;
    }

    /// <summary>十连前：场上普通史莱姆不足 4 只时临时补齐做抽走演出（不占存档数量）。</summary>
    void EnsureFieldFullForTen()
    {
        int have = CountNormalAlive();
        for (int i = have; i < TownDrawDefs.FieldSlimeCount; i++)
        {
            var v = SpawnFieldSlime(-1, TownDrawDefs.SlimeColor.Normal, RandomFieldPos(60f));
            if (v != null) v.FieldCounted = false;
        }
    }

    /// <summary>十连目标（展示用）：清走全部普通展示只（王留在场上，不抽走）。</summary>
    List<SlimeView> PickTenFieldSlimes()
    {
        var picked = new List<SlimeView>();
        for (int i = 0; i < _slimes.Count; i++)
        {
            var v = _slimes[i];
            if (v == null || v.Taken || v.Rt == null) continue;
            if (v.IsKing) continue;
            picked.Add(v);
        }
        for (int i = picked.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            var tmp = picked[i]; picked[i] = picked[j]; picked[j] = tmp;
        }
        if (picked.Count > TownDrawDefs.TenRewardCount) picked.RemoveRange(TownDrawDefs.TenRewardCount, picked.Count - TownDrawDefs.TenRewardCount);
        return picked;
    }

    SlimeView FindKing()
    {
        for (int i = 0; i < _slimes.Count; i++)
        {
            var v = _slimes[i];
            if (v != null && v.IsKing && !v.Taken && v.Rt != null) return v;
        }
        return null;
    }

    /// <summary>
    /// 史莱姆王上场：复用史诗史莱姆序列帧放大 1.35 倍 + 金色名牌「史莱姆王」。
    /// 项目暂无史莱姆王专属美术资源（不造图，缺资源先复用史诗档，后续有专属图再替换）。
    /// </summary>
    SlimeView SpawnKing()
    {
        var exist = FindKing();
        if (exist != null) return exist;
        float x = Random.Range(FieldMinX + 50f, FieldMaxX - 50f);
        var v = SpawnSlime(-1, TownDrawDefs.SlimeColor.Legend, new Vector2(x, FieldMinY + 75f), true);
        if (v == null) return null;
        v.IsKing = true;
        v.Rt.sizeDelta = SlimeSize(TownDrawDefs.SlimeColor.Legend) * 1.35f;
        if (_field != null)
        {
            var label = MakeText(_field, "KingNameplate", "史莱姆王", 24, TextAnchor.MiddleCenter,
                v.Pos + new Vector2(0f, 74f), new Vector2(220f, 36f));
            label.color = new Color(1f, 0.86f, 0.28f, 1f);
            _kingNameplate = label.rectTransform;
        }
        var captured = v;
        v.Anim.PlayOnce(TownDrawDefs.FrameState.Spawn, TownDrawDefs.FpsSpawn, () =>
        {
            if (captured != null && !captured.Taken) StartWalking(captured);
        });
        return v;
    }

    void FollowKingNameplate(Vector2 pos)
    {
        if (_kingNameplate != null) _kingNameplate.anchoredPosition = pos + new Vector2(0f, 74f);
    }

    /// <summary>【2026-12-31 主人拍板】史莱姆王 = 好货预告：保底将触发（再抽 KingGoodWindowPulls 次内必出史诗）必出现；
    /// 或每次抽完小概率随机出现（接下来 10 抽内大概率出史诗）。已在场不重复掷。</summary>
    void TrySpawnKingAfterDraw()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null || data.townDrawKingActive) return;
        bool pitySoon = data.townDrawPityPulls >= TownDrawDefs.PityLegendPulls - TownDrawDefs.KingGoodWindowPulls;
        bool lucky = Random.value < TownDrawDefs.KingSpawnChance;
        if (!pitySoon && !lucky) return;
        ActivateKing(pitySoon ? "保底将至，史诗史莱姆王现身！接下来 " + TownDrawDefs.KingGoodWindowPulls + " 抽内必出史诗"
                              : "史诗史莱姆王现身！接下来 " + TownDrawDefs.KingGoodWindowPulls + " 抽内大概率出史诗");
    }

    /// <summary>开窗补判定：保底将触发但存档还没标王在场时，直接让王出现（好货预告）。</summary>
    void SyncKingState()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null || data.townDrawKingActive) return;
        if (data.townDrawPityPulls < TownDrawDefs.PityLegendPulls - TownDrawDefs.KingGoodWindowPulls) return;
        data.townDrawKingActive = true;
        data.townDrawKingPullsLeft = TownDrawDefs.KingGoodWindowPulls;
        SaveSystem.Instance?.Save();
    }

    /// <summary>让史莱姆王出现并开启好货预告窗口（存档标记 + 场上生成 + 提示）。</summary>
    void ActivateKing(string toast)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        data.townDrawKingActive = true;
        data.townDrawKingPullsLeft = TownDrawDefs.KingGoodWindowPulls;
        SaveSystem.Instance?.Save();
        if (FindKing() == null) SpawnKing();
        if (!string.IsNullOrEmpty(toast)) UIManager.Instance?.ShowToast(toast);
    }

    /// <summary>按存档同步场上的王：存档已无王（抽到史诗 / 窗口用完）→ 场上王消失；存档有王但场上没有 → 补一只。</summary>
    void SyncKingView()
    {
        var data = SaveSystem.Instance?.Data;
        bool on = data != null && data.townDrawKingActive;
        var king = FindKing();
        if (on && king == null) SpawnKing();
        else if (!on && king != null)
        {
            if (_kingNameplate != null)
            {
                Destroy(_kingNameplate.gameObject);
                _kingNameplate = null;
            }
            RemoveView(king);
        }
    }

    /// <summary>抽走一只史莱姆（不按压扁）：轻微上浮放大 → 收缩淡出消失（delay 为错峰延迟，十连用）。</summary>
    void TakeSlimeAway(SlimeView v, float delay = 0f)
    {
        if (v == null || v.Taken || v.Rt == null) return;
        v.Taken = true;
        v.Moving = false;
        if (v.Btn != null) v.Btn.interactable = false;
        ConsumeFieldSlot(v);
        if (v.IsKing && _kingNameplate != null)
        {
            Destroy(_kingNameplate.gameObject);
            _kingNameplate = null;
        }
        StartCoroutine(CoTakeAway(v, delay));
    }

    IEnumerator CoTakeAway(SlimeView v, float delay)
    {
        if (delay > 0f)
        {
            float w = delay;
            while (w > 0f && v != null && v.Rt != null) { w -= Time.unscaledDeltaTime; yield return null; }
        }
        var rt = v != null ? v.Rt : null;
        if (rt == null) { RemoveView(v); yield break; }
        var cg = rt.GetComponent<CanvasGroup>();
        if (cg == null) cg = rt.gameObject.AddComponent<CanvasGroup>();
        cg.blocksRaycasts = false;
        Vector2 start = rt.anchoredPosition;
        float signX = rt.localScale.x >= 0f ? 1f : -1f;   // 保留左右翻转方向
        float t = 0f;
        while (t < TakeAwayTime)
        {
            if (rt == null) break;
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / TakeAwayTime);
            float scale = k < 0.25f
                ? Mathf.Lerp(1f, 1.18f, k / 0.25f)
                : Mathf.Lerp(1.18f, 0f, (k - 0.25f) / 0.75f);
            rt.localScale = new Vector3(signX * scale, scale, 1f);
            rt.anchoredPosition = start + new Vector2(0f, TakeAwayRise * (1f - (1f - k) * (1f - k)));
            cg.alpha = 1f - Mathf.Clamp01((k - 0.35f) / 0.65f);
            yield return null;
        }
        RemoveView(v);
    }

    void RemoveView(SlimeView v)
    {
        if (v == null) return;
        if (v.IsKing) HideKingBubble();
        if (v.Rt != null) Destroy(v.Rt.gameObject);
        _slimes.Remove(v);
    }

    SlimeView SpawnSlime(int index, TownDrawDefs.SlimeColor color, Vector2 pos, bool clickable)
    {
        var go = new GameObject("Slime_" + index, typeof(RectTransform), typeof(Button));
        go.transform.SetParent(_field != null ? _field : _root.transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = SlimeSize(color);
        rt.anchoredPosition = pos;
        rt.localScale = Vector3.one;

        // 【2026-12-31】身体单独一层（根节点只做走动 / 翻转 / 按钮）：闪光光环才能插在身体后面
        var bodyGo = new GameObject("Body", typeof(RectTransform), typeof(Image));
        bodyGo.transform.SetParent(go.transform, false);
        Stretch(bodyGo.GetComponent<RectTransform>());
        var img = bodyGo.GetComponent<Image>();
        img.preserveAspect = true;
        img.raycastTarget = true;

        var anim = bodyGo.AddComponent<SlimeFrameAnimator>();
        anim.Bind(img, color);

        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        btn.transition = Selectable.Transition.None;
        btn.interactable = clickable;

        var view = new SlimeView
        {
            Index = index,
            Rt = rt,
            Btn = btn,
            Anim = anim,
            Pos = pos,
        };
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(() => OnSlimeClicked(view));
        _slimes.Add(view);
        return view;
    }

    void StartWalking(SlimeView v)
    {
        if (v == null || v.Taken) return;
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

    void ClearSlimes()
    {
        for (int i = 0; i < _slimes.Count; i++)
        {
            var v = _slimes[i];
            if (v != null && v.Rt != null) Destroy(v.Rt.gameObject);
        }
        _slimes.Clear();
        if (_kingNameplate != null)
        {
            Destroy(_kingNameplate.gameObject);
            _kingNameplate = null;
        }
        HideKingBubble();
        ClearChestFloats();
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
                if (v == null || v.Taken) continue;
                if ((v.Pos - p).sqrMagnitude < minGap * minGap) { tooClose = true; break; }
            }
            if (!tooClose) return p;
        }
        return new Vector2(Random.Range(FieldMinX, FieldMaxX), Random.Range(FieldMinY, FieldMaxY));
    }

    // ============================================================
    // 结算 + 获得弹窗
    // ============================================================

    /// <summary>无视频回退：等抽走动画播完 → 统一结算 → 统一发放 → 弹「抽奖完成」庆典横幅 → 再弹获得弹窗 → 关后恢复农场。</summary>
    IEnumerator CoResolveAndPopup(float preWait)
    {
        if (preWait > 0f)
        {
            float w = preWait;
            while (w > 0f) { w -= Time.unscaledDeltaTime; yield return null; }
        }
        // 抽取动画只是等待过程：这里一次性结算本场全部奖励并发放
        bool isTen = _session != null && _session.IsTen;
        var prizes = TownDrawSystem.Resolve(_session);
        // 发放在弹横幅 / 获得窗之前做完：玩家看到奖励时装备已永久入库、道具已进随身仓库。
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
        FinishDrawFlow();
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

    /// <summary>把本场奖品转成获得弹窗条目（装备走稀有度框体 + 品质色；道具 / 洗练石 / 金币 / 钻石各自图标与颜色）。</summary>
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
                    // 【2026-12-27】普通池道具 Tier0 按普通白、稀有道具 Tier1 按稀有紫、史诗道具 Tier≥2 按史诗色
                    nameColor = RarityPalette.Get(p.Tier >= 2 ? Rarity.Epic : (p.Tier == 1 ? Rarity.Rare : Rarity.Common));
                    break;
                case TownDrawDefs.PrizeKind.Gold:
                    icon = CommonIconSprites.Load("icon_gold");
                    label = "金币 ×" + p.Amount;
                    nameColor = RarityPalette.Gold;
                    break;
                case TownDrawDefs.PrizeKind.EnchantStone:
                    // 【2026-12-27】洗练石：与 MailDetailUI / DailyLoginUI / 洗练弹窗同源图标（蓝晶体带锤）
                    icon = CommonIconSprites.Load("icon_weapon_enhance");
                    label = "洗练石 ×" + p.Amount;
                    nameColor = RarityPalette.Get(Rarity.Rare);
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

    /// <summary>2026-12-20 主人拍板去掉顶部介绍文字；保留壳，收尾统一刷新「跳过视频」勾选框 / 保底进度 / 史莱姆王提示。</summary>
    void UpdateHint() { RefreshSkipVideo(); RefreshPityProgress(); RefreshKingHint(); RefreshSingleButtonLabel(); }
}
