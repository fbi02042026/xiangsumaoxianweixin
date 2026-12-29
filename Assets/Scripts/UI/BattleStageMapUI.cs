using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 战斗内关卡石墩图。
///
/// 流程：进图 → 下一关石墩上的锁晃两下再放大消失 → 滚盘选类型
/// → 类型旗落到当前石墩并挂 btn06 描边 → 玩家点石墩进入。
///
/// 石墩三态：
/// · 当前可打：Banner + Icon + btn06 描边，可点
/// · 已打过：ClearedMark（变灰旗子），不可点
/// · 未解锁：只有石墩 + Lock，无旗子
///
/// 从下往上打：Pedestal_0 在最下面，默认无锁。
/// </summary>
public partial class BattleStageMapUI : MonoBehaviour
{
    public const string PrefabPath = "Prefabs/Battle/BattleStageMap";
    public const int PedestalCount = 10;

    public static BattleStageMapUI Instance { get; private set; }

    [Header("可绑节点")]
    public GameObject root;
    public Image backdrop;
    public Text titleText;
    public Transform pedestalRoot;
    public List<PedestalRefs> pedestals = new List<PedestalRefs>();
    [Tooltip("当前关描边：拖 btn06。空则试 Resources/Materials/btn06")]
    public Material currentOutlineMaterial;

    [Serializable]
    public class PedestalRefs
    {
        public GameObject root;
        public Button button;
        public Image stone;
        public Image banner;
        public Image icon;
        /// <summary>已通关的灰旗（ClearedMark 节点本身就是灰旗图）</summary>
        public GameObject clearedMark;
        /// <summary>未解锁锁头；解锁动画播在这个节点上</summary>
        public GameObject lockIcon;
        public Image outlineTarget; // 挂 btn06 的 Image，默认用 Banner 或 Stone
    }

    StageData _next;
    Action<StageData> _onPick;
    readonly List<StageData> _candidates = new List<StageData>();
    readonly HashSet<int> _candidateIndices = new HashSet<int>();
    bool _branchSelectMode;
    float _prevTimeScale = 1f;
    Coroutine _flow;
    Coroutine _backdropPulse;
    Color _backdropBase = Color.white;
    Material _btn06;
    readonly Dictionary<Image, Material> _savedMats = new Dictionary<Image, Material>();
    /// <summary>右上角暂停按钮（运行时补建，不落预制体）。</summary>
    GameObject _pauseBtn;

    /// <summary>进关卡图并跑完整流程（解锁 → 滚盘 → 落旗 → 等点击）。</summary>
    public static void BeginFlow(StageData next, Action<StageData> onPick)
    {
        if (next == null)
        {
            onPick?.Invoke(null);
            return;
        }
        var list = new List<StageData> { next };
        BeginFlow(list, onPick);
    }

    /// <summary>多候选路线：分支时让玩家选石墩，再滚盘。</summary>
    public static void BeginFlow(List<StageData> candidates, Action<StageData> onPick)
    {
        if (candidates == null || candidates.Count == 0)
        {
            onPick?.Invoke(null);
            return;
        }
        if (candidates.Count == 1)
            Ensure().StartFlow(candidates[0], onPick);
        else
            Ensure().StartBranchFlow(candidates, onPick);
    }

    public static BattleStageMapUI Ensure()
    {
        // 【2026-10-11 主人拍板】关卡选择（关卡图 / 老虎机）放专用曲「战后小歇」。
        // 放在这里 = 每次进关卡图都切一次，静音期间 GameBgm.Play 自己会拦（不抢写 pending），不用再加开关。
        GameBgm.Play(GameBgm.Track.StageSelect);
        if (Instance != null) return Instance;

        var prefab = Resources.Load<GameObject>(PrefabPath);
        GameObject go;
        if (prefab != null)
        {
            go = Instantiate(prefab);
            go.name = "BattleStageMap";
        }
        else
        {
            Debug.LogWarning($"[BattleStageMap] 未找到预制体 {PrefabPath}，代码搭建临时界面");
            go = new GameObject("BattleStageMap", typeof(RectTransform));
            BuildHierarchy(go);
        }
        DontDestroyOnLoad(go);

        var ui = go.GetComponent<BattleStageMapUI>();
        if (ui == null) ui = go.AddComponent<BattleStageMapUI>();
        return ui;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        BindRefs();
        if (root != null) root.SetActive(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (root == null || !root.activeSelf) return;

        // 【2026-10-17 主人要求加暂停】图开着期间战斗必须保持冻结：
        // 设置弹窗 Close() 会把 timeScale 恢复成 1（它记的 _prevTimeScale 是开图时的 0），
        // 这里按帧压回 0；图一收（CoPedestalAccept / Hide）本守卫即失效，不影响正常恢复。
        if (Time.timeScale != 0f)
            Time.timeScale = 0f;

        // 暂停按钮只在「等玩家点石墩」的静置期出现：滚盘 / 解锁 / 确认动画期间藏起，
        // 也顺带杜绝「老虎机没转完就开弹窗撤离」这种半路状态组合。
        if (_pauseBtn != null)
            _pauseBtn.SetActive(_flow == null);
    }

    /// <summary>
    /// 【2026-10-17 主人要求】右上角暂停按钮：运行时补建（不动预制体，铁律 3），
    /// 复用战斗右上角设置同款图（Resources/Art/UI/battle/设置.png）。
    /// 点击打开 SettingsPopupUI（Battle 宿主）＝战斗内暂停同款弹窗：继续 / 音乐音效 / 撤离。
    /// </summary>
    void EnsurePauseButton()
    {
        if (_pauseBtn != null) return;

        var host = root != null ? root.transform : transform;
        var go = new GameObject("PauseButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(host, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-40f, -40f);
        rt.sizeDelta = new Vector2(110f, 110f);

        var img = go.GetComponent<Image>();
        var sp = Resources.Load<Sprite>("UI/Art/battle/设置");
        if (sp != null)
        {
            img.sprite = sp;
            img.preserveAspect = true;
        }
        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(OnOpenPause);
        _pauseBtn = go;

        // 刘海 / 挖孔避让：只挪 anchoredPosition，锚点语义不动
        SafeAreaFitter.ApplyTopOffset(transform, "PauseButton");
    }

    void OnOpenPause()
    {
        SettingsPopupUI.Ensure().Open(SettingsHost.Battle);
    }

    void StartFlow(StageData next, Action<StageData> onPick)
    {
        BindRefs();
        _branchSelectMode = false;
        _candidates.Clear();
        _candidateIndices.Clear();
        _candidateIndices.Add(next.stageIndex);
        _next = next;
        _onPick = onPick;

        EnsureCanvas();
        _prevTimeScale = Time.timeScale;
        Time.timeScale = 0f;

        int chapter = ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;
        if (titleText != null)
            titleText.text = GameConfig.GetChapterMapName(chapter);

        RefreshPedestals(Phase.BeforeRoll);

        if (root != null) root.SetActive(true);
        EnsurePauseButton();
        transform.SetAsLastSibling();
        GameFonts.ApplyToHierarchy(transform);

        // 【2026-10-12 主人拍板】关卡图期间隐藏整个战斗 HUD —— 否则技槽（自带 Canvas 921）
        // 比本图(880)高，会穿在图上面（主人报「技能跑到老虎机界面了」）。唯一出口见 BattleUI.SetHiddenForStageMap。
        BattleUI.Instance?.SetHiddenForStageMap(true);

        StartBackdropPulse();
        if (_flow != null) StopCoroutine(_flow);
        _flow = StartCoroutine(CoFlow());
    }

    void StartBranchFlow(List<StageData> candidates, Action<StageData> onPick)
    {
        BindRefs();
        _branchSelectMode = true;
        _candidates.Clear();
        _candidateIndices.Clear();
        for (int i = 0; i < candidates.Count; i++)
        {
            if (candidates[i] == null) continue;
            _candidates.Add(candidates[i]);
            _candidateIndices.Add(candidates[i].stageIndex);
        }
        _next = null;
        _onPick = onPick;

        EnsureCanvas();
        _prevTimeScale = Time.timeScale;
        Time.timeScale = 0f;

        int chapter = ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;
        if (titleText != null)
            titleText.text = GameConfig.GetChapterMapName(chapter);

        RefreshPedestals(Phase.BranchSelect);

        if (root != null) root.SetActive(true);
        EnsurePauseButton();
        transform.SetAsLastSibling();
        GameFonts.ApplyToHierarchy(transform);

        // 【2026-10-12 主人拍板】同上：分支选路也是关卡图，期间同样关掉战斗 HUD（防技槽穿层）。
        BattleUI.Instance?.SetHiddenForStageMap(true);

        StartBackdropPulse();
        if (_flow != null) StopCoroutine(_flow);
        _flow = StartCoroutine(CoBranchSelectFlow());

        GlobalToastUI.Show("选择下一关路线");
    }

    enum Phase
    {
        BeforeRoll,
        AfterRoll,
        BranchSelect
    }

    IEnumerator CoBranchSelectFlow()
    {
        foreach (int idx in _candidateIndices)
        {
            if (idx > 0)
                yield return PlayUnlockAnim(idx);
        }
        yield return WaitUnscaled(0.2f);
        RefreshPedestals(Phase.BranchSelect);
        _flow = null;
    }

    IEnumerator CoFlow()
    {
        int nextIdx = _next != null ? _next.stageIndex : 0;

        if (nextIdx > 0)
            yield return PlayUnlockAnim(nextIdx);
        else
            yield return WaitUnscaled(0.25f);

        yield return CoRouletteAndFinalize(nextIdx);
    }

    IEnumerator CoRouletteAndFinalize(int nextIdx)
    {
        int chapter = ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;
        bool rolled = false;
        StageData picked = _next;
        NextStageRouletteUI.Show(chapter, _next, p =>
        {
            if (p != null) picked = p;
            rolled = true;
        });
        // 【2026-10-11 主人报「老虎机轮到恢复关卡后弹不出界面 卡到这了」】
        // 这个等待原来<b>没有出口</b>：老虎机只要没回调（面板没起来 / 「进入关卡」按钮没绑上 / 结果没出来），
        // rolled 永远 false → _flow 一直不为 null → OnPedestalClicked 第一行就 return → 石墩全点不动 → 卡死。
        // 现在加超时保险：超时打 Error（把真因留给日志），同时放开流程让玩家还能点石墩继续。
        // 这是 fail closed，不是兜底：不假装转成功了，只是不再把玩家锁死在这一屏。
        const float RollTimeout = 20f;
        float waited = 0f;
        while (!rolled && waited < RollTimeout)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        if (!rolled)
            Debug.LogError($"[BattleStageMap] 老虎机 {RollTimeout}s 内没有回调"
                + $"（本关类型={(_next != null ? _next.type.ToString() : "?")}）→ 已放开流程避免卡死。"
                + "查 NextStageRouletteUI：结果「进入关卡」按钮是不是没弹出来 / enterButton 没绑上");

        _next = picked;

        // 【2026-10-20 主人拍板】恢复关不进战斗：老虎机随到后在关卡界面立即弹「生命恢复」窗，
        // 点恢复按钮回血、关窗后直接重开关卡图滚下一关；石墩点击 / LoadStage 全部跳过。
        // 单路滚动与分支选路都汇入本协程，此处是恢复关的唯一分流点。
        if (picked != null && picked.type == StageType.Rest)
        {
            yield return CoRestStageFlow(picked);
            yield break;
        }

        RefreshPedestals(Phase.AfterRoll);
        ApplyCurrentOutline(nextIdx);
        // 【2026-10-18 主人要求】老虎机转到关卡类型后，地图上当前关卡的旗子
        // 从大到小「砸地」落下（下坠 + 落地压扁回弹），演出转到哪关就落在哪。
        yield return CoFlagSlamAnim(nextIdx);
        _flow = null;
    }

    /// <summary>
    /// 恢复关专用流程（2026-10-20 主人拍板）：老虎机随到恢复关后立即在关卡界面弹「生命恢复」窗，
    /// 玩家点恢复按钮回血、关窗后通关恢复关并重开关卡图滚下一关——全程不重新进战斗。
    /// 弹窗关闭回调里 ShowStageSelectUI → StartFlow 会重新接管 _flow，故本协程结束后保持
    /// _flow 引用不置空：继续挡住石墩点击、暂停按钮也不露出，直到下一轮流程接手。
    /// </summary>
    IEnumerator CoRestStageFlow(StageData rest)
    {
        // 停一拍：让「命运已定」的恢复关结果看清，再弹窗
        yield return WaitUnscaled(0.6f);

        // 只推进进度指针到恢复关；绝不走 SelectStage —— 那条会 LoadStage 重新进战斗（主人明确不要）
        ChapterManager.Instance?.SelectRestStage(rest);

        RestStagePopupUI.Show(() =>
        {
            // 关窗 = 通关恢复关 → 回关卡界面，老虎机随下一关
            ChapterManager.Instance?.OnStageComplete();
            UIManager.Instance?.ShowStageSelectUI(ChapterManager.Instance?.availableNextStages);
        });
    }

    /// <summary>
    /// 【2026-10-18 主人要求】当前关卡旗子的砸地动画：
    /// ① 下坠 0.22s：2.6 倍 → 基准（ease-in 越掉越快）；
    /// ② 砸地 0.16s：横向微鼓 + 纵向微压（压扁感）再弹回基准。
    /// unscaled 时间（关卡图把 timeScale 压 0）；基准 scale 取旗子当前 localScale
    /// （预制体里 ClearedMark 不一定是 1，不写死）。播完必须精确还原基准 scale。
    /// 只在老虎机停稳后播这一处，分支选路 / 已打败旗不播。
    /// </summary>
    IEnumerator CoFlagSlamAnim(int index)
    {
        if (index < 0 || index >= pedestals.Count) yield break;
        var p = pedestals[index];
        if (p == null || p.clearedMark == null) yield break;
        Transform flag = p.clearedMark.transform;

        Vector3 baseScale = flag.localScale;

        // finally 还原：协程中途被 StopCoroutine 打断时，旗子不许卡在放大/压扁的中间态
        //（旧教训：协程改状态必须保证中断时归还，否则闸门/状态永久错）
        try
        {
            const float DropDur = 0.22f;
            float t = 0f;
            while (t < DropDur)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / DropDur);
                float e = k * k;                               // ease-in：越掉越快
                flag.localScale = baseScale * (2.6f - 1.6f * e);
                yield return null;
            }

            const float SquashDur = 0.16f;
            t = 0f;
            while (t < SquashDur)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / SquashDur);
                float w = Mathf.Sin(k * Mathf.PI);             // 0 → 1 → 0
                flag.localScale = Vector3.Scale(baseScale, new Vector3(1f + 0.14f * w, 1f - 0.12f * w, 1f));
                yield return null;
            }
        }
        finally
        {
            flag.localScale = baseScale;
        }
    }

    IEnumerator PlayUnlockAnim(int index)
    {
        if (index < 0 || index >= pedestals.Count) yield break;
        var p = pedestals[index];
        if (p == null || p.lockIcon == null)
        {
            yield return WaitUnscaled(0.2f);
            yield break;
        }

        var lockTf = p.lockIcon.transform;
        p.lockIcon.SetActive(true);
        Vector3 baseScale = Vector3.one;
        Vector3 basePos = lockTf.localPosition;
        lockTf.localScale = baseScale;

        // 晃两下
        for (int shake = 0; shake < 2; shake++)
        {
            float t = 0f;
            const float dur = 0.22f;
            while (t < 1f)
            {
                t += Time.unscaledDeltaTime / dur;
                float w = Mathf.Sin(t * Mathf.PI * 4f) * (1f - t) * 12f;
                lockTf.localPosition = basePos + new Vector3(w, 0f, 0f);
                lockTf.localRotation = Quaternion.Euler(0f, 0f, w * 0.8f);
                yield return null;
            }
            lockTf.localPosition = basePos;
            lockTf.localRotation = Quaternion.identity;
            yield return WaitUnscaled(0.06f);
        }

        // 放大消失
        float u = 0f;
        const float pop = 0.35f;
        while (u < 1f)
        {
            u += Time.unscaledDeltaTime / pop;
            float e = Mathf.Clamp01(u);
            lockTf.localScale = baseScale * (1f + e * 1.4f);
            SetLockAlpha(p.lockIcon, 1f - e);
            yield return null;
        }

        p.lockIcon.SetActive(false);
        lockTf.localScale = baseScale;
        lockTf.localPosition = basePos;
        SetLockAlpha(p.lockIcon, 1f);
    }

    static void SetLockAlpha(GameObject lockGo, float a)
    {
        if (lockGo == null) return;
        var imgs = lockGo.GetComponentsInChildren<Image>(true);
        for (int i = 0; i < imgs.Length; i++)
        {
            var c = imgs[i].color;
            c.a = a;
            imgs[i].color = c;
        }
    }

    void RefreshPedestals(Phase phase)
    {
        var cm = ChapterManager.Instance;
        int currentDone = cm != null ? cm.currentStageIndex : -1;
        int nextIdx = _next != null ? _next.stageIndex : currentDone + 1;

        ClearAllOutlines();

        for (int i = 0; i < pedestals.Count; i++)
        {
            var p = pedestals[i];
            if (p == null || p.root == null) continue;

            bool cleared = i <= currentDone;
            bool isCandidate = _candidateIndices.Contains(i);

            var hi = p.root.transform.Find("Highlight");
            if (hi != null) hi.gameObject.SetActive(false);

            // 旗子只走 SetFlagNone / SetFlagTurned / SetFlagDefeated 三个出口，
            // 下面任何分支都不许再直接 SetActive(banner/clearedMark)（2026-10-11 主人拍板）。
            if (phase == Phase.BranchSelect)
            {
                if (cleared)
                {
                    if (p.lockIcon != null) p.lockIcon.SetActive(false);
                    SetFlagDefeated(p);                 // 已打败 → Banner 暗旗 #646464
                    SetFlagTypeLabel(p, TypeOfStage(i)); // 看得出这一关原来是什么类型
                    if (p.stone != null) p.stone.color = new Color(0.85f, 0.85f, 0.85f, 1f);
                    SetClickable(p, false, i);
                }
                else if (isCandidate)
                {
                    if (p.lockIcon != null) p.lockIcon.SetActive(false);
                    SetFlagNone(p);                     // 候选关还没转老虎机 → 不显示旗子
                    if (p.stone != null) p.stone.color = Color.white;
                    SetClickable(p, true, i);
                }
                else
                {
                    SetFlagNone(p);
                    if (p.lockIcon != null) p.lockIcon.SetActive(true);
                    if (p.stone != null) p.stone.color = new Color(0.55f, 0.55f, 0.55f, 0.95f);
                    SetClickable(p, false, i);
                }
                continue;
            }

            bool isNext = _next != null ? i == _next.stageIndex : i == nextIdx;

            if (isNext)
            {
                if (phase == Phase.BeforeRoll)
                {
                    bool showLock = nextIdx > 0;
                    SetFlagNone(p);                     // 没转老虎机 → 不显示旗子
                    if (p.lockIcon != null) p.lockIcon.SetActive(showLock);
                    if (p.stone != null) p.stone.color = Color.white;
                    SetClickable(p, false, i);
                }
                else
                {
                    if (p.lockIcon != null) p.lockIcon.SetActive(false);
                    SetFlagTurned(p);                   // 老虎机转到 → ClearedMark 旗（保留美术原色）
                    // 【2026-10-12 主人拍板】这里**不再贴类型图标**（原 ApplyTypeIcon 调用已删）。
                    // 原因：类型图标素材 Art/UI/关卡/stage_*.png 本身画的就是**一整面旗子**，
                    // 贴到旗子中央 = 旗子里再套一面旗（主人原话「现在变成旗子里面有个旗子了」）。
                    // 主人要的是「跟最下面的那个一样是个骷髅」= 所有旗子保持预制体原样。
                    // ⚠ 要恢复「旗子上显示**类型图标**」，必须先有**纯标志图**（只有骷髅/图标、不含旗面），
                    //   由美术出图后再接回 ApplyTypeIcon —— 现有 stage_* 一律不能当标志用。
                    //   在那之前用文字标签顶着（SetFlagTypeLabel），保证精英/恢复/首领看得出来。
                    SetFlagTypeLabel(p, _next != null ? _next.type : TypeOfStage(i));
                    if (p.stone != null) p.stone.color = Color.white;
                    SetClickable(p, true, i);
                }
            }
            else if (cleared)
            {
                if (p.lockIcon != null) p.lockIcon.SetActive(false);
                SetFlagDefeated(p);                     // 已打败 → Banner 暗旗
                SetFlagTypeLabel(p, TypeOfStage(i));
                if (p.stone != null) p.stone.color = new Color(0.85f, 0.85f, 0.85f, 1f);
                SetClickable(p, false, i);
            }
            else
            {
                SetFlagNone(p);                         // 未解锁 → 不显示旗子
                if (p.lockIcon != null) p.lockIcon.SetActive(true);
                if (p.stone != null) p.stone.color = new Color(0.55f, 0.55f, 0.55f, 0.95f);
                SetClickable(p, false, i);
            }
        }
    }


    void OnPedestalClicked(int index)
    {
        if (_flow != null) return;

        if (_branchSelectMode && _next == null)
        {
            if (!_candidateIndices.Contains(index)) return;

            StageData picked = null;
            for (int i = 0; i < _candidates.Count; i++)
            {
                if (_candidates[i] != null && _candidates[i].stageIndex == index)
                {
                    picked = _candidates[i];
                    break;
                }
            }
            if (picked == null) return;

            ChapterManager.Instance?.SelectBranchAndRoll(picked);
            _next = picked;
            _branchSelectMode = false;
            _candidateIndices.Clear();
            _candidateIndices.Add(index);

            if (_flow != null) StopCoroutine(_flow);
            _flow = StartCoroutine(CoRouletteAndFinalize(index));
            return;
        }

        if (_next == null || index != _next.stageIndex) return;

        // 【2026-10-11 主人拍板】点石墩 → **旗子弹跳放大**作为确认反馈，播完再进关（石墩本身不动）。
        if (_flow != null) StopCoroutine(_flow);
        _flow = StartCoroutine(CoPedestalAccept(index));
    }

    /// <summary>石墩被点中：旗子弹一下（1 → 1.28 → 1）→ 收图进关。期间 _flow 守卫挡重复点击。</summary>
    IEnumerator CoPedestalAccept(int index)
    {
        var p = pedestals[index];
        Transform flag = null;
        if (p != null)
        {
            if (p.banner != null) flag = p.banner.transform;
            else if (p.icon != null) flag = p.icon.transform;
        }
        if (flag != null)
        {
            Vector3 baseScale = flag.localScale;
            float t = 0f;
            const float dur = 0.34f;
            while (t < 1f)
            {
                t += Time.unscaledDeltaTime / dur;
                float k = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);   // 0→1→0 的正弦包络
                flag.localScale = baseScale * (1f + 0.28f * k);
                yield return null;
            }
            flag.localScale = baseScale;
        }

        StopBackdropPulse();
        ClearAllOutlines();
        Time.timeScale = _prevTimeScale > 0.01f ? _prevTimeScale : 1f;
        if (root != null) root.SetActive(false);

        // 【2026-10-12 主人拍板】收图进关 → 必须先恢复战斗 HUD，再回调进关，
        // 否则下一关开打时 HUD（金币/技槽/角色栏）不显示。顺序不可调换。
        BattleUI.Instance?.SetHiddenForStageMap(false);

        var stage = _next;
        var cb = _onPick;
        _onPick = null;
        _next = null;
        _branchSelectMode = false;
        _candidates.Clear();
        _candidateIndices.Clear();
        _flow = null;
        cb?.Invoke(stage);
    }

    public void Hide()
    {
        if (_flow != null)
        {
            StopCoroutine(_flow);
            _flow = null;
        }
        StopBackdropPulse();
        ClearAllOutlines();
        if (root != null) root.SetActive(false);
        Time.timeScale = _prevTimeScale > 0.01f ? _prevTimeScale : 1f;

        // 【2026-10-12 主人拍板】关图 → 恢复战斗 HUD（与开图时的隐藏配对，唯一出口）。
        BattleUI.Instance?.SetHiddenForStageMap(false);
    }

    // ===== Backdrop 灯光昏暗抖动 =====

    void StartBackdropPulse()
    {
        if (backdrop == null) return;
        _backdropBase = backdrop.color;
        if (_backdropPulse != null) StopCoroutine(_backdropPulse);
        _backdropPulse = StartCoroutine(CoBackdropPulse());
    }

    void StopBackdropPulse()
    {
        if (_backdropPulse != null)
        {
            StopCoroutine(_backdropPulse);
            _backdropPulse = null;
        }
        if (backdrop != null) backdrop.color = _backdropBase;
    }

    IEnumerator CoBackdropPulse()
    {
        // 【2026-10-11 主人拍板】主人原话「关卡地图闪的有点厉害 别闪了或者闪的慢点」→
        // 折中：保留氛围但**大幅放慢（旧节奏 ×3~4）+ 减小变暗幅度**，并去掉 0.12~0.18s 的快速频闪。
        while (true)
        {
            float deep = UnityEngine.Random.Range(0.88f, 0.96f);          // 旧 0.72~0.88，暗得更轻
            float toDark = UnityEngine.Random.Range(1.4f, 2.2f);          // 旧 0.35~0.7
            float toLight = UnityEngine.Random.Range(1.6f, 2.8f);         // 旧 0.4~0.9
            yield return LerpBackdrop(_backdropBase, _backdropBase * deep, toDark);
            yield return LerpBackdrop(_backdropBase * deep, _backdropBase, toLight);
        }
    }

    IEnumerator LerpBackdrop(Color from, Color to, float seconds)
    {
        float t = 0f;
        seconds = Mathf.Max(0.05f, seconds);
        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / seconds;
            if (backdrop != null)
            {
                Color c = Color.Lerp(from, to, Mathf.Clamp01(t));
                c.a = _backdropBase.a;
                backdrop.color = c;
            }
            yield return null;
        }
    }

    static IEnumerator WaitUnscaled(float seconds)
    {
        float t = 0f;
        while (t < seconds)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
    }

}
