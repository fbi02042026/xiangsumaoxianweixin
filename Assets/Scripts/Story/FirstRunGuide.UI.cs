using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// FirstRunGuide 界面构建与交互（2026-12-29 从 FirstRunGuide.cs 纯位移拆出，内容原样未改）。
/// Build/BuildBubble、Show/Hide、Outro、点击透传、逐字打字机与滚动。
/// </summary>
public partial class FirstRunGuide
{
    // ============================================================
    // 遮罩 / 高亮圈 / 气泡
    // ============================================================

    void Build()
    {
        if (_canvas != null) return;

        // Screen Space Camera 的根必须是 RectTransform（Ensure() 建物体时已经带上，这里兜个底）
        if (GetComponent<RectTransform>() == null)
            gameObject.AddComponent<RectTransform>();
        _canvas = gameObject.GetComponent<Canvas>();
        if (_canvas == null) _canvas = gameObject.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(_canvas, SortOrder);
        if (gameObject.GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();

        _group = gameObject.GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        _group.alpha = 0f;
        _group.blocksRaycasts = false;
        _group.interactable = false;

        // ① 半透明遮罩四条：中间给目标留「洞」
        string[] maskNames = { "MaskTop", "MaskBottom", "MaskLeft", "MaskRight" };
        for (int i = 0; i < 4; i++)
        {
            var img = NewImage(transform, maskNames[i], MaskColor);
            img.raycastTarget = true;
            img.gameObject.SetActive(false);
            _maskRt[i] = img.rectTransform;
        }

        // ② 高亮圈：四条细边，呼吸
        string[] ringNames = { "RingTop", "RingBottom", "RingLeft", "RingRight" };
        for (int i = 0; i < 4; i++)
        {
            var img = NewImage(transform, ringNames[i], RingColor);
            img.raycastTarget = false;
            img.gameObject.SetActive(false);
            _ring[i] = img;
            _ringRt[i] = img.rectTransform;
        }

        // ③ 洞：透明 Button，点它等于点目标按钮
        var hole = NewImage(transform, "Hole", Color.clear);
        hole.raycastTarget = true;
        hole.gameObject.SetActive(false);
        _holeRt = hole.rectTransform;
        _holeImg = hole;
        _holeBtn = hole.gameObject.AddComponent<Button>();
        _holeBtn.transition = Selectable.Transition.None;
        _holeBtn.onClick.AddListener(OnHoleClicked);

        BuildBubble();
        _bubbleRt.SetAsLastSibling();

        GameFonts.ApplyToHierarchy(transform);
    }

    void BuildBubble()
    {
        var bg = NewImage(transform, "Bubble", BubbleColor);
        bg.raycastTarget = false;
        // 2026-09-22 主人要求：气泡背景用回以前的「引导底框」图（与 TutorialHintUI 顶部横幅同一张）。
        // 图本体在 Assets/Art/UI/引导/（不在 Resources 下），这里从 TutorialHintUI 的 prefab 上取
        // 它的 sprite 引用（prefab 在 Resources/Prefabs/UI/，打包后也能加载），不改任何美术文件。
        var plate = LoadGuidePlateSprite();
        if (plate != null)
        {
            bg.sprite = plate;
            bg.type = Image.Type.Simple;
            bg.color = Color.white;
        }
        _bubbleRt = bg.rectTransform;
        _bubbleRt.anchorMin = _bubbleRt.anchorMax = new Vector2(0.5f, 0.5f);
        _bubbleRt.pivot = new Vector2(0.5f, 0.5f);
        _bubbleRt.sizeDelta = new Vector2(0f, BubbleHeight);
        bg.gameObject.SetActive(false);

        _bubbleText = NewText(_bubbleRt, "Text", string.Empty, BubbleFontSize, TextAnchor.MiddleCenter);
        _bubbleText.color = TextColor;
        _bubbleText.horizontalOverflow = HorizontalWrapMode.Wrap;

        // 2026-09-22 主人要求：去掉「继续」按钮，点屏幕任意处进入下一步。
        // 节点保留但永不激活（最小增量，不删预制体结构），推进改为 Update 里全屏点击检测。
        var okImg = NewImage(_bubbleRt, "Ok", OkColor);
        okImg.raycastTarget = true;
        var okRt = okImg.rectTransform;
        okRt.anchorMin = okRt.anchorMax = new Vector2(1f, 0f);
        okRt.pivot = new Vector2(1f, 0f);
        okRt.anchoredPosition = new Vector2(-20f, 18f);
        okRt.sizeDelta = new Vector2(148f, 54f);
        _okBtn = okImg.gameObject.AddComponent<Button>();
        _okBtn.onClick.AddListener(OnOkClicked);
        var okLabel = NewText(okRt, "Label", "继续", 24, TextAnchor.MiddleCenter);
        Stretch(okLabel.rectTransform);
        okLabel.color = new Color(0.14f, 0.11f, 0.05f, 1f);
        okImg.gameObject.SetActive(false);
    }

    /// <summary>从 TutorialHintUI 的 prefab 上借「引导底框」sprite（只借引用，实例立刻销毁）。2026-10-20 起 DailyLoginUI 弹窗内指路气泡也借同一张。</summary>
    public static Sprite LoadGuidePlateSprite()
    {
        var prefab = Resources.Load<GameObject>("Prefabs/UI/TutorialHintUI");
        if (prefab == null) return null;
        var tmp = UnityEngine.Object.Instantiate(prefab);
        var banner = tmp.transform.Find("Banner");
        var img = banner != null ? banner.GetComponent<Image>() : null;
        var sp = img != null ? img.sprite : null;
        UnityEngine.Object.Destroy(tmp);
        return sp;
    }

    void SetTarget(RectTransform target)
    {
        _target = target;
    }

    void Show(RectTransform target, string text, bool tapToAdvance, bool bubbleAbove = false, bool instantClose = false)
    {
        Build();
        if (_canvas != null) UICanvasSetup.RefreshPopup(_canvas, SortOrder);

        SetTarget(target);
        _hasLastRect = false;
        _tapDone = false;
        _tapAdv = tapToAdvance;
        _bubbleAboveOnce = bubbleAbove;
        _lastText = text;
        _lastTapAdv = tapToAdvance;
        _lastBubbleAbove = bubbleAbove;
        _lastInstantClose = instantClose;
        _visible = true;
        _shownAt = Time.unscaledTime;   // 【2026-10-22 加】挂屏看门狗计时起点

        // 2026-09-22：文字改为打字机逐字显示；「继续」按钮去掉，推进走 Update 里的全屏点击
        // 【2026-11-28】收尾单发气泡跳过「第一击补全文、第二击才关」，点一次就消失。
        StartTyping(text);
        if (instantClose) CompleteGuideTyping();
        if (_okBtn != null) _okBtn.gameObject.SetActive(false);

        if (_bubbleText != null)
        {
            // 跟剧情对话框同款：Text 包进固定 580×150 @(0,-7) 的 RectMask2D 裁剪窗，
            // 字顶部对齐，装不下的隐藏，播完可上滑回看
            EnsureBubbleTextClip();
        }

        _holdOverlay = false;
        if (_group != null)
        {
            _group.alpha = 1f;
            _group.blocksRaycasts = true;
            _group.interactable = true;
        }
        // 【2026-11-25 修「气泡位置跳一下」】本步有目标时首帧往往量不到目标矩形，
        // 原样 Display 会先落进无目标分支居中显示、下一帧量到再跳到目标旁＝肉眼可见跳一下。
        // 这里先收起气泡，等 RefreshLayout 量到目标再显形（只改显示时机，不碰位置/尺寸算法）。
        if (_bubbleRt != null) _bubbleRt.gameObject.SetActive(target == null);

        RefreshLayout();
    }

    /// <summary>只收视觉不碰步骤状态：Drive 协程继续等完成条件，下一步 CoPoint 会重新弹气泡。</summary>
    public void Hide()
    {
        _visible = false;
        _target = null;
        _hasLastRect = false;
        _tapDone = false;
        _holdOverlay = false;
        StopTyping();

        if (_group != null)
        {
            _group.alpha = 0f;
            _group.blocksRaycasts = false;
            _group.interactable = false;
        }
        SetAllActive(_maskRt, false);
        SetAllActive(_ringRt, false);
        if (_holeRt != null) _holeRt.gameObject.SetActive(false);
        if (_bubbleRt != null) _bubbleRt.gameObject.SetActive(false);
        if (_canvas != null) _canvas.sortingOrder = SortOrder;
    }

    /// <summary>
    /// 下一帧把当前步骤气泡重新弹回（2026-10-17 加）。
    /// 用途：职业选择界面取消关闭时，把 Open() 暂收掉的「点开始冒险」气泡请回来——
    /// CoPoint 协程还在等完成条件，扳 _hiddenByStory 开关即可，文案/目标由协程局部参数恢复。
    /// </summary>
    public void NudgeReshow()
    {
        if (_drive == null || IsFinished) return;
        _hiddenByStory = true;
    }

    /// <summary>
    /// 【2026-12-17 主人拍板「引导完回到主界面不要先显示主界面再出现引导」】
    /// 剧情收幕、DialogueUI.Hide() 收掉对话窗露出主界面的**同一帧**调用：
    /// 把当前步骤气泡立刻弹回，让主界面与引导同帧出现，不再「主界面先露一帧、引导才叠上来」。
    /// 仅在 CoPoint 正因剧情让位（_hiddenByStory）时生效；目标缺失就交给 CoPoint 下帧自行重解。
    /// CoPoint 下帧醒来见 _visible 已 true，不会重复弹。
    /// </summary>
    public void ReshowNow()
    {
        if (_drive == null || IsFinished) return;
        if (!_hiddenByStory || _target == null || string.IsNullOrEmpty(_lastText)) return;
        _hiddenByStory = false;
        Show(_target, _lastText, _lastTapAdv, _lastBubbleAbove, _lastInstantClose);
    }

    bool _outroPlayed;
    // 【2026-10-22 加】收尾气泡防卡死：弹出时刻 + 剧情占屏闸取证的节流时间戳
    float _outroShownAt = -1f;
    float _gateLogAt;
    /// <summary>本次 Show 的时刻（挂屏看门狗用，2026-10-22 加）。</summary>
    float _shownAt;

    /// <summary>
    /// 收尾单发气泡（2026-10-20 主人拍板）：每日登录弹窗关掉之后才弹「教完了」夸奖，
    /// 点任意处关闭。只对**本会话刚出师**（FinishedThisSession，Drive 收场置位）的新玩家弹——
    /// 老玩家重启后 TownFlow 也会走到这里，不弹；一大会话最多弹一次（_outroPlayed）。
    /// 不走步骤驱动、不动存档游标，只借 Show/Hide 展示一层；
    /// 打字机/点两下收场复用 Update 既有逻辑（_drive==null 分支直接 Hide）。
    /// </summary>
    public void PlayOutro(string text)
    {
        if (_outroPlayed) return;
        if (_drive != null) return;        // 引导还没收完别抢屏（正常时序不会发生）
        if (!FinishedThisSession) return;  // 老玩家/异常态：收尾话跟着引导一起消失，不单独弹
        _outroPlayed = true;
        _outroShownAt = Time.unscaledTime; // 【2026-10-22 加】防卡死看门狗计时起点（Update 里 20s 强制收场）
        Debug.Log("[Guide] 收尾气泡弹出（点任意处关闭，20s 不点自动收场）");
        BeginClickPeek(300f); // 【2026-10-22 加】收尾后 5 分钟点击透视取证（见方法注释）；2026-10-24 起走统一入口
        Show(null, text, true);
    }

    /// <summary>
    /// 【2026-10-22 加】冻结取证器：收尾链跑完后的一段时间里，每次点屏都把
    /// 「这次点击的射线最顶层打到了哪个节点 / 哪层 Canvas / sort 多少」打进日志。
    /// 用途：真机「界面看着正常但点哪都没反应」时——
    ///   · 日志里 top=某个节点 → 隐形遮挡当场报名字，精准修它；
    ///   · 一条 [ClickPeek] 都没有 → Input/主线程层问题（ANR），换方向查；
    ///   · top=正常按钮但界面没反应 → EventSystem 派发层问题。
    /// 平时零开销零日志，只在取证窗口开着时工作。
    /// </summary>

    /// <summary>取证窗口截止时刻（unscaled；-1=未开）。BeginClickPeek 反复调用只顺延。</summary>
    float _peekUntil = -1f;
    bool _peekRunning;

    /// <summary>
    /// 【2026-10-24 加】点击透视取证统一入口：每日登录弹窗打开时也借用（主人报「弹窗点不动」，
    /// 此前取证只罩收尾气泡之后的时段，弹窗在屏时是盲区）。窗口内每次点屏打一条 [ClickPeek]，
    /// 隐形遮挡当场报名字。重复调用只顺延窗口，同一时刻最多一条协程在跑。
    /// </summary>
    public static void BeginClickPeek(float seconds)
    {
        var g = Ensure();
        if (g == null) return;
        g._peekUntil = Time.unscaledTime + seconds;
        if (g._peekRunning) return;
        g._peekRunning = true;
        g.StartCoroutine(g.CoClickPeek());
    }

    IEnumerator CoClickPeek()
    {
        while (Time.unscaledTime < _peekUntil)
        {
            if (ScreenTapped() && EventSystem.current != null)
            {
                var ped = new PointerEventData(EventSystem.current) { position = Input.mousePosition };
                var results = new List<RaycastResult>();
                EventSystem.current.RaycastAll(ped, results);
                if (results.Count == 0)
                {
                    var selected0 = EventSystem.current.currentSelectedGameObject;
                    Debug.Log("[ClickPeek] 本击无任何射线目标（点击没打中任何 UI）"
                              + $" selected={(selected0 != null ? selected0.name : "null")}"
                              + $" touchCount={Input.touchCount}");
                }
                else
                {
                    var r = results[0];
                    var canvas = r.gameObject.GetComponentInParent<Canvas>();
                    // currentSelected：辅助判断 EventSystem 状态是否异常（按压/选中卡在已消失节点上）
                    var selected = EventSystem.current.currentSelectedGameObject;
                    Debug.Log($"[ClickPeek] top={r.gameObject.name}"
                              + $" canvas={(canvas != null ? canvas.name : "null")}"
                              + $" sort={(canvas != null ? canvas.sortingOrder : -1)}"
                              + $" depth={r.depth}（后续命中 {results.Count - 1} 层）"
                              + $" selected={(selected != null ? selected.name : "null")}"
                              + $" touchCount={Input.touchCount}");
                }
            }
            yield return null;
        }
        _peekRunning = false;
    }

    void OnHoleClicked()
    {
        // 【2026-10-19 诊断】主人报「切出再切回点高亮位没反应」：先分清点击有没有到达洞
        Debug.Log($"[Guide] 洞点击：visible={_visible} target={(_target != null ? _target.name : "null")}");
        if (!_visible || _target == null) return;
        // 【2026-10-20 主人拍板】打字没播完时点高亮按钮＝先把全文出完，不触发目标——
        // 防止「点一下按钮就把引导对话整个跳过去」；再点一下才真正作用到目标按钮。
        if (_typing)
        {
            CompleteGuideTyping();
            return;
        }
        var btn = _target.GetComponent<Button>();
        if (btn == null) btn = _target.GetComponentInParent<Button>();
        if (btn != null && btn.interactable)
        {
            _holeTriggered = true;   // 2026-10-20：玩家已点中目标，遮罩立刻收场（见 CoPoint 循环）
            _holeHitTarget = _target;   // 2026-11-23：记下点的是哪个目标，目标换人时这个信号要作废
            btn.onClick.Invoke();
        }
    }

    void OnOkClicked()
    {
        _tapDone = true;
    }

    // ============================================================
    // 打字机 + 点任意处推进（2026-09-22）
    // ============================================================

    void StartTyping(string full)
    {
        if (_typeCo != null)
        {
            StopCoroutine(_typeCo);
            _typeCo = null;
        }
        _fullGuideText = full ?? string.Empty;
        _typing = true;
        _bubbleTypeDone = false;
        if (_bubbleScrollRect != null && _bubbleScrollRect.enabled)
        {
            _bubbleScrollRect.enabled = false; // 打字期间关掉回看，点击全部用于推进
            _bubbleText.raycastTarget = false;
        }
        if (_bubbleText != null) _bubbleText.text = string.Empty;
        _typeCo = StartCoroutine(CoType(_fullGuideText));
    }

    string _fullGuideText;

    IEnumerator CoType(string full)
    {
        if (_bubbleText == null)
        {
            _typing = false;
            yield break;
        }
        float delay = 1f / Mathf.Max(1f, TypeCharsPerSecond);
        for (int i = 1; i <= full.Length; i++)
        {
            _bubbleText.text = full.Substring(0, i);
            ScrollBubbleText();
            float t = 0f;
            while (t < delay)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
        }
        _bubbleText.text = full;
        _typing = false;
        _typeCo = null;
        _bubbleTypeDone = true;
        ScrollBubbleText();
        RefreshBubbleScrollable(); // 播完：正文溢出就放开上下滑动回看
    }

    void StopTyping()
    {
        if (_typeCo != null)
        {
            StopCoroutine(_typeCo);
            _typeCo = null;
        }
        _typing = false;
        if (_bubbleScrollRect != null && _bubbleScrollRect.enabled)
        {
            _bubbleScrollRect.enabled = false;
            if (_bubbleText != null) _bubbleText.raycastTarget = false;
        }
    }

    /// <summary>点击迅速说完：全文立刻出完但不推进（下一次点击才走推进），与剧情对话框 CompleteTyping 同款。</summary>
    void CompleteGuideTyping()
    {
        if (_typeCo != null)
        {
            StopCoroutine(_typeCo);
            _typeCo = null;
        }
        _typing = false;
        _bubbleTypeDone = true;
        if (_bubbleText != null) _bubbleText.text = _fullGuideText;
        ScrollBubbleText();
        RefreshBubbleScrollable(); // 出完：正文溢出才放开上下滑动回看
    }

    // ============================================================
    // 正文裁剪 + 上滑回看（2026-10-16 主人拍板：跟剧情对话框 DialogueUI 同款）
    // 气泡尺寸 / text 内边距都不动：Text 包进 RectMask2D 裁剪窗，
    // 字顶部对齐，装不下的隐藏；打字时贴底滚，播完溢出才放开上下拖回看。
    // ============================================================

    void EnsureBubbleTextClip()
    {
        if (_bubbleText == null || _bubbleTextClip != null) return;
        var src = _bubbleText.rectTransform;
        if (src.parent != null && src.parent.GetComponent<RectMask2D>() != null)
        {
            _bubbleTextClip = src.parent as RectTransform;
            PrepareBubbleTextForClip();
            return;
        }
        var go = new GameObject("TextClip", typeof(RectTransform), typeof(RectMask2D));
        go.transform.SetParent(src.parent, false);
        _bubbleTextClip = go.GetComponent<RectTransform>();
        // 【2026-10-16 主人给参】裁剪窗固定 580×150、中心 (0, -7)，不再拉伸继承气泡
        _bubbleTextClip.anchorMin = new Vector2(0.5f, 0.5f);
        _bubbleTextClip.anchorMax = new Vector2(0.5f, 0.5f);
        _bubbleTextClip.pivot = new Vector2(0.5f, 0.5f);
        _bubbleTextClip.anchoredPosition = new Vector2(0f, -7f);
        _bubbleTextClip.sizeDelta = new Vector2(580f, 150f);
        _bubbleTextClip.SetSiblingIndex(src.GetSiblingIndex());
        _bubbleText.transform.SetParent(_bubbleTextClip, false);
        PrepareBubbleTextForClip();
    }

    void PrepareBubbleTextForClip()
    {
        if (_bubbleText == null || _bubbleTextClip == null) return;
        _bubbleText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _bubbleText.verticalOverflow = VerticalWrapMode.Overflow;
        _bubbleText.resizeTextForBestFit = false;
        var rt = _bubbleText.rectTransform;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = Vector2.zero;
        float h = Mathf.Max(1f, _bubbleTextClip.rect.height);
        rt.sizeDelta = new Vector2(0f, h);
    }

    void ScrollBubbleText()
    {
        EnsureBubbleTextClip();
        if (_bubbleText == null || _bubbleTextClip == null) return;
        float viewH = Mathf.Max(1f, _bubbleTextClip.rect.height);
        float pref = Mathf.Max(viewH, _bubbleText.preferredHeight);
        var rt = _bubbleText.rectTransform;
        rt.sizeDelta = new Vector2(0f, pref);
        // 手动回看模式下位置交给 ScrollRect 拖拽，这里不再抢
        if (_bubbleScrollRect != null && _bubbleScrollRect.enabled) return;
        float overflow = pref - viewH;
        rt.anchoredPosition = overflow > 1f ? new Vector2(0f, overflow) : Vector2.zero;
    }

    void RefreshBubbleScrollable()
    {
        EnsureBubbleTextClip();
        if (_bubbleTextClip == null || _bubbleText == null) return;
        if (_bubbleScrollRect == null)
        {
            var sr = _bubbleTextClip.gameObject.AddComponent<ScrollRect>();
            sr.content = _bubbleText.rectTransform;
            sr.viewport = _bubbleTextClip;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.inertia = true;
            sr.scrollSensitivity = 24f;
            sr.enabled = false;
            _bubbleScrollRect = sr;
        }
        bool overflow = _bubbleText.preferredHeight > _bubbleTextClip.rect.height + 1f;
        bool on = _bubbleTypeDone && overflow;
        if (_bubbleScrollRect.enabled != on)
            _bubbleScrollRect.enabled = on;
        _bubbleText.raycastTarget = on; // 回看时正文接拖拽手势；平时不挡全屏点击推进
        if (on)
            _bubbleScrollRect.verticalNormalizedPosition = 0f; // 贴底停在最新内容
    }

    static bool ScreenTapped()
    {
        if (Input.GetMouseButtonDown(0)) return true;
        if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began) return true;
        return false;
    }
}
