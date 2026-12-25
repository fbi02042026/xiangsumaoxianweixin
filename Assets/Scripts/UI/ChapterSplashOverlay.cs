using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// 开场黑屏+章节标题：完整显示 Hold 秒后，Fade 秒渐隐并自毁。
/// </summary>
public class ChapterSplashOverlay : MonoBehaviour
{
    public bool IsFinished { get; private set; }

    /// <summary>当前活跃的章节卡实例（全项目唯一）；战斗侧用它等「章节卡演完」。</summary>
    public static ChapterSplashOverlay Current { get; private set; }

    /// <summary>
    /// 【2026-10-20 主人拍板】进战斗顺序改为「Loading 装载完 → 章节卡 → 开打」：
    /// GameSceneManager 在 Loading 关闭前置 true（本章要演卡），章节卡 Show 出来后置 false。
    /// 战斗侧（BattleStartSequenceCoroutine）等它归 false 且 Current 演完，才让队伍进场/开刷。
    /// </summary>
    public static bool BattleSplashPending;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Current = null;
        BattleSplashPending = false;
    }

    public const float HoldSeconds = 2.5f;
    public const float FadeSeconds = 1.5f;
    /// <summary>新手教学关：标题多留一会儿让玩家读完。</summary>
    public const float TutorialHoldSeconds = 2.88f;
    public const float TutorialFadeSeconds = 1.28f;

    /// <summary>
    /// 章节文字整体上抬幅度：占逻辑高度的比例（2026-09-26 主人要求「章节开头文字往上移一点」）。
    /// 0.05 = 5%，落在主人给的 4%~6% 区间内；要再高/再低只改这一个数。
    /// 作用于 Title / Body / Quote 三段的共同父容器 Content —— 整体位移一次，
    /// 不动各段的字号、颜色、锚点，也不动淡入淡出时长与不透明底那套逻辑。
    /// 2026-10-11 主人拍板：看截图仍是「整体偏下」，5% 不够 → 抬到 0.10（10%）。
    /// </summary>
    public const float ContentLiftY = 0.10f;

    // =========================================================================
    // 2026-09-27 主人拍板（**不要改回逐字**）：章节文字不再「一个字一个字」出现。
    // 现在的口径是：三段（标题 → 正文 → 引言）**整段**出现，从上到下接力 ——
    // 上一段「出现」进度走到 80% 时，下一段才开始出现；出现完停留，最后整卡淡出（消失）。
    // 状态序列即：消失（透明）→ 出现（整段淡入）→ 消失（卡片 Fade）。
    // 逐字实现（原 CoRevealTexts / CharRevealEnabled / CharRevealInterval / GroupRevealGap）
    // 已**整体删除**，不是留开关关掉 —— 目的就是防止以后又被打开、问题复发。
    // 若主人再要调快慢/先后，只改下面这两个常量，别动 CoRevealLines 的结构。
    // =========================================================================

    /// <summary>单段文字「出现」所用的时长（秒）。整段一起淡入，不是逐字。
    /// 2026-09-27 主人要求「出现的时间再延长一倍」：0.35 → 0.70（只用这一个数调快慢）。
    /// 【2026-12-18 主人拍板】一行约 1 秒出来：0.70 → 1.00（原「一秒出来一行」太快）。</summary>
    public const float LineRevealSeconds = 1.0f;
    /// <summary>
    /// 接力比例：下一段在**上一段出现进度走到本比例**时开始出现。主人要 80% → 0.8。
    /// 相邻两段的起始间隔 = LineRevealSeconds × LineStaggerRatio。
    /// </summary>
    public const float LineStaggerRatio = 0.8f;

    /// <summary>一段待显现的文字：Text 引用 + 整段目标串 + 该段原本的不透明度（淡入的终点）。</summary>
    struct RevealItem
    {
        public Text text;
        public string target;
        public float alpha;
    }

    CanvasGroup _group;
    /// <summary>黑底 Build 时的起始不透明度。淡出时三段字要归到这个基准，才能和黑底一起消失。</summary>
    float _backdropAlpha = 1f;
    bool _isTutorial;
    bool _waitLoadingBeforeHold;
    /// <summary>Loading 期间的战斗章节卡：底要全不透明，否则会透出 Loading 的「加载中/百分比」。</summary>
    bool _opaqueBackdrop;
    /// <summary>战斗章节卡：Loading 没关之前一直不透明盖着，别把底下的 LoadingUI 又露出来。</summary>
    bool _coverUntilLoadingGone;
    /// <summary>引言覆盖：战斗章节卡按「关」传进来（每关一句）；空 = 沿用旧的按章取词。</summary>
    string _quoteOverride;
    /// <summary>需要逐字显现的三段（标题/描述/引用），按显现顺序登记。</summary>
    readonly List<RevealItem> _revealItems = new List<RevealItem>();
    /// <summary>【2026-12-18 主人拍板】多行标题行间空隙总量（占标题区高度比例，在行间均分）；
    /// 12:14 主人拍板「两行之间的间隔减少 30%」：0.22 → 0.154。</summary>
    const float TitleLineGap = 0.154f;
    /// <summary>文字是否已全部显现（点击跳过也视为已显现）；外部用它判断「卡片字演完了」。</summary>
    public bool IsRevealed { get; private set; }

    public static ChapterSplashOverlay Show(string title, string body = null, bool isTutorial = false,
        bool waitLoadingBeforeHold = false, bool opaqueBackdrop = false, string quote = null)
    {
        var leftovers = Object.FindObjectsOfType<ChapterSplashOverlay>();
        for (int i = 0; i < leftovers.Length; i++)
        {
            if (leftovers[i] != null)
                Object.Destroy(leftovers[i].gameObject);
        }
        Current = null;

        GameObject root = new GameObject("ChapterSplash");
        DontDestroyOnLoad(root);
        var driver = root.AddComponent<ChapterSplashOverlay>();
        driver._isTutorial = isTutorial;
        driver._waitLoadingBeforeHold = waitLoadingBeforeHold;
        driver._opaqueBackdrop = opaqueBackdrop;
        driver._quoteOverride = quote;
        driver.Build(title, body);
        Current = driver;
        driver.StartCoroutine(driver.RunRoutine());
        return driver;
    }

    /// <summary>战斗开场章节卡：由 GameSceneManager 在 Loading 关闭后调用（顺序：Loading → 章节卡 → 开打）。
    /// 【2026-11-25 主人拍板「每关特有」】title / body / quote 全部按 (章, 章内关下标) 取，
    /// 真源 ChapterStoryBeats.StageNames / StageBodies / StageQuotes；取不到由那边 LogError 报出来，
    /// 不回落按章文案（项目口径：不兜底）。
    /// 【2026-12-17 主人拍板「引导黑幕直接写暮影森林试炼场」】引导关不是正式关卡：黑幕标题固定
    /// 「暮影森林试炼场」，不带关号关名、也不带每关正文/引言（那两句是正式关的推进预告）；
    /// 停留时长仍走 Tutorial 档。剧情前的短线黑幕不再另播（那会与这张卡连出两次黑幕）。</summary>
    public static ChapterSplashOverlay ShowBattleChapter(int chapter, int sub0, bool isTutorial)
    {
        string title;
        string body;
        string quote;
        if (isTutorial)
        {
            title = "暮影森林\n试炼场";   // 2026-12-17 主人拍板：标题分两行（上行地名、下行"试炼场"）
            body = null;
            quote = "";   // 空串 = 明确不要引言（Build 只对 null 走按章回落）
        }
        else
        {
            title = ChapterStoryBeats.StageIntroTitle(chapter, sub0);
            body = ChapterStoryBeats.StageOpeningLine(chapter, sub0);
            quote = ChapterStoryBeats.StageQuote(chapter, sub0);
        }
        // 底要全不透明：万一套在 Loading 上（兜底时序），半透会把「加载中 x%」和章节文字叠在一起。
        var card = Show(title, body, isTutorial, waitLoadingBeforeHold: false, opaqueBackdrop: true, quote: quote);
        // 保留盖板语义：万一 Loading 因异常没收（5s 兜底超时后仍挂着），卡片演完仍等它关掉再淡出，
        // 不把「加载中 x%」漏给玩家。正常时序下 Loading 已关，这段等待立即通过。
        if (card != null) card._coverUntilLoadingGone = true;
        return card;
    }

    void Build(string title, string body)
    {
        var canvas = gameObject.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.FullscreenFx);
        var scaler = gameObject.GetComponent<CanvasScaler>();
        if (scaler != null)
            // fit-exempt: 全屏盖板恒按宽（铺满整屏，故意不走 ResolveUiMatch）
            scaler.matchWidthOrHeight = 0f;

        _group = gameObject.AddComponent<CanvasGroup>();
        _group.alpha = 1f;
        _group.blocksRaycasts = true;
        _group.interactable = false;

        var bgGo = new GameObject("Black");
        bgGo.transform.SetParent(transform, false);
        var bg = bgGo.AddComponent<Image>();
        bg.sprite = CreateSolidSprite();
        // 新铁律（2026-09-19）：全屏遮罩最多半透，不许完全遮住背后 UI。
        // 0.72：衬得住白字，又看得见战斗 UI 轮廓。
        // 例外（2026-09-26）：Loading 期间的战斗章节卡（_opaqueBackdrop）背后只有 LoadingUI，
        // 半透会让「加载中 x%」和章节文字两层同时可见，故这里用全不透明，演完渐隐再露出 Loading。
        bg.color = new Color(0f, 0f, 0f, _opaqueBackdrop ? 1f : 0.72f);
        _backdropAlpha = bg.color.a;
        bg.raycastTarget = true;
        var bgRt = bg.rectTransform;
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;

        // 章节文字（标题/描述/引用）统一挂在这个容器下，整体往上抬 ContentLiftY。
        // 底图 Black 留在根节点不跟着动；文字三段的相对排版保持原样。
        var contentGo = new GameObject("Content");
        contentGo.transform.SetParent(transform, false);
        var contentRt = contentGo.AddComponent<RectTransform>();
        // 上抬用锚点整体 +lift 表达：与分辨率/参考分辨率无关，就是「逻辑高度的百分比」。
        contentRt.anchorMin = new Vector2(0f, ContentLiftY);
        contentRt.anchorMax = new Vector2(1f, 1f + ContentLiftY);
        contentRt.pivot = new Vector2(0.5f, 0.5f);
        contentRt.offsetMin = Vector2.zero;
        contentRt.offsetMax = Vector2.zero;

        // 【2026-12-18 主人拍板】两行标题（进引导黑幕「暮影森林\n试炼场」、章节卡两行标题）要分开、
        // 一行一行先后出、不一起出：逐行建独立 Text 登记进 _revealItems，走既有整段接力淡入
        //（上一行渐变到 80% 下一行才起淡入，两行都保留在卡上）；行间按 TitleLineGap 留空隙。
        // 单行标题仍走原单 Text 路径，行为不变。
        string[] titleLines = (title ?? "").Replace("\r", "").Split('\n');
        int titleLineCount = 0;
        for (int i = 0; i < titleLines.Length; i++)
            if (!string.IsNullOrWhiteSpace(titleLines[i])) titleLineCount++;

        if (titleLineCount > 1)
        {
            var titleHost = new GameObject("Title", typeof(RectTransform));
            titleHost.transform.SetParent(contentRt, false);
            var hostRt = titleHost.GetComponent<RectTransform>();
            hostRt.anchorMin = new Vector2(0.05f, string.IsNullOrEmpty(body) ? 0.35f : 0.48f);
            hostRt.anchorMax = new Vector2(0.95f, string.IsNullOrEmpty(body) ? 0.65f : 0.72f);
            hostRt.offsetMin = Vector2.zero;
            hostRt.offsetMax = Vector2.zero;

            int titleLineIdx = 0;
            for (int i = 0; i < titleLines.Length; i++)
            {
                string line = titleLines[i].Trim();
                if (line.Length == 0) continue;
                var lineGo = new GameObject("TitleLine" + titleLineIdx);
                lineGo.transform.SetParent(titleHost.transform, false);
                var lineText = AddTitleText(lineGo, line);
                // 各行在标题区内竖向分布，行间留空隙（TitleLineGap 总量在行之间均分）：
                // 第 0 行贴顶，最后一行贴底，中间空出来 —— 两行不会挤在一起。
                var lrt = lineText.rectTransform;
                float gapBetween = titleLineCount > 1 ? TitleLineGap / (titleLineCount - 1) : 0f;
                float lineSpan = (1f - TitleLineGap) / titleLineCount;
                float bottom = 1f - (titleLineIdx + 1f) * lineSpan - titleLineIdx * gapBetween;
                float top = 1f - titleLineIdx * lineSpan - titleLineIdx * gapBetween;
                lrt.anchorMin = new Vector2(0f, bottom);
                lrt.anchorMax = new Vector2(1f, top);
                lrt.offsetMin = Vector2.zero;
                lrt.offsetMax = Vector2.zero;
                titleLineIdx++;
            }
        }
        else
        {
            var textGo = new GameObject("Title");
            textGo.transform.SetParent(contentRt, false);
            var text = textGo.AddComponent<Text>();
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.fontSize = 65;   // 2026-12-18 主人拍板「黑幕的字小10%」：72 → 65
            text.fontStyle = FontStyle.Bold;
            text.color = new Color(1f, 1f, 1f, 1f); // 纯白不透明
            text.raycastTarget = false;
            text.font = GameFonts.GetChinese(); // 章节中文：fusion-pixel
            // 【2026-12-18 主人拍板「暮影森林和试炼场中间有点间隔」】标题两行也套统一行距下限
            // （单行标题不受影响）；与 body 同一出口 GameFonts.MinLineSpacing，不另立数值。
            text.lineSpacing = GameFonts.MinLineSpacing;
            _revealItems.Add(new RevealItem { text = text, target = title ?? "", alpha = text.color.a });

            var outline = textGo.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 1f);
            outline.effectDistance = new Vector2(4f, -4f);

            var trt = text.rectTransform;
            trt.anchorMin = new Vector2(0.05f, string.IsNullOrEmpty(body) ? 0.35f : 0.48f);
            trt.anchorMax = new Vector2(0.95f, string.IsNullOrEmpty(body) ? 0.65f : 0.72f);
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
        }

        if (!string.IsNullOrEmpty(body))
        {
            var bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(contentRt != null ? (Transform)contentRt : transform, false);
            var bodyText = bodyGo.AddComponent<Text>();
            bodyText.alignment = TextAnchor.MiddleCenter;
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            // 【2026-12-25 主人拍板「正式关黑幕中间和下面的字小」】28 → 36（引言 26 → 34，层次比不变）。
            // 按 720 逻辑宽、正文区宽 576、最长单行 20 字核算：36 字号下最多折 2 行/原文行，
            // 总计最多 4 行 × 36 × 1.3 行距 ≈ 187 < 正文区高 307，不越界不压引言。
            bodyText.fontSize = 36;
            // 2026-10-11 主人拍板：正文两行贴在一起看不出分行 → 套全项目统一行距下限。
            // 与本局其它多行字同一个出口（GameFonts.MinLineSpacing），不在这里另立数值。
            bodyText.lineSpacing = GameFonts.MinLineSpacing;
            bodyText.color = new Color(1f, 1f, 1f, 0.92f);
            bodyText.raycastTarget = false;
            bodyText.font = GameFonts.GetChinese();
            _revealItems.Add(new RevealItem { text = bodyText, target = body, alpha = bodyText.color.a });
            var brt = bodyText.rectTransform;
            brt.anchorMin = new Vector2(0.1f, 0.22f);
            brt.anchorMax = new Vector2(0.9f, 0.46f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
        }

        // 开章引言：战斗章节卡走 ShowBattleChapter 按「关」传进来的 _quoteOverride（每关一句钩子）；
        // 其它调用方不传时，沿用旧的按章取词（ChapterStoryBeats.ChapterQuote）路径。
        // 落在标题/正文下方的留白处，不改动既有标题/正文的位置字号颜色。
        // 只对 null（调用方没传）回落；传空串 = 明确不要引言（引导关黑幕只显地图名）。
        string quote = _quoteOverride;
        if (quote == null)
        {
            int qChapter = ChapterManager.Instance != null ? ChapterManager.Instance.currentChapter : 1;
            quote = ChapterStoryBeats.ChapterQuote(qChapter);
        }
        if (!string.IsNullOrEmpty(quote))
        {
            var quoteGo = new GameObject("Quote");
            quoteGo.transform.SetParent(contentRt != null ? (Transform)contentRt : transform, false);
            var quoteText = quoteGo.AddComponent<Text>();
            quoteText.alignment = TextAnchor.MiddleCenter;
            quoteText.horizontalOverflow = HorizontalWrapMode.Wrap;
            quoteText.verticalOverflow = VerticalWrapMode.Overflow;
            // 【2026-12-25 主人拍板「正式关黑幕中间和下面的字小」】26 → 34。
            // 引言最长 20 字，34 字号下最多 2 行 × 34 × 1.3 ≈ 88 < 引言区高 179，不越界。
            quoteText.fontSize = 34;
            quoteText.fontStyle = FontStyle.Italic;
            quoteText.color = new Color(1f, 1f, 1f, 0.85f); // 纯白，略低于正文以区分层次
            quoteText.raycastTarget = false;
            quoteText.font = GameFonts.GetChinese(); // 与标题/正文同款中文字体
            _revealItems.Add(new RevealItem { text = quoteText, target = quote, alpha = quoteText.color.a });
            var qrt = quoteText.rectTransform;
            // 正文底沿在 0.22：引言放在其下方 0.04–0.18 的留白带，避免与标题/正文重叠。
            qrt.anchorMin = new Vector2(0.1f, 0.04f);
            qrt.anchorMax = new Vector2(0.9f, 0.18f);
            qrt.offsetMin = Vector2.zero;
            qrt.offsetMax = Vector2.zero;
        }

        ApplyRevealState();
        IsFinished = false;
    }

    /// <summary>多行标题的单行 Text（样式同单行标题：65 号粗体白字 + 4px 黑描边），并登记进 _revealItems。</summary>
    Text AddTitleText(GameObject host, string content)
    {
        var text = host.AddComponent<Text>();
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.fontSize = 65;
        text.fontStyle = FontStyle.Bold;
        text.color = new Color(1f, 1f, 1f, 1f);
        text.raycastTarget = false;
        text.font = GameFonts.GetChinese();
        text.lineSpacing = GameFonts.MinLineSpacing;
        text.text = content;
        var outline = host.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 1f);
        outline.effectDistance = new Vector2(4f, -4f);
        _revealItems.Add(new RevealItem { text = text, target = content, alpha = text.color.a });
        return text;
    }

    /// <summary>
    /// 三段文字**整段**就位（文案一次写全），先把不透明度压到 0 = 「消失」态，
    /// 再交给 <see cref="CoRevealLines"/> 从上到下接力淡入（「出现」）。
    /// 与逐字无关：这里不再碰 text 的内容，只管透明度。
    /// </summary>
    void ApplyRevealState()
    {
        for (int i = 0; i < _revealItems.Count; i++)
        {
            var t = _revealItems[i].text;
            if (t == null) continue;
            t.text = _revealItems[i].target;
            SetLineAlpha(_revealItems[i], 0f);
        }
    }

    /// <summary>把三段一次性补齐到「已出现」态（点击跳过时用）：文案写全 + 不透明度回到原值。</summary>
    void FinishRevealAll()
    {
        for (int i = 0; i < _revealItems.Count; i++)
        {
            var t = _revealItems[i].text;
            if (t == null) continue;
            t.text = _revealItems[i].target;
            SetLineAlpha(_revealItems[i], 1f);
        }
        IsRevealed = true;
    }

    /// <summary>把某一段的不透明度设为「原值 × k」（k=0 消失，k=1 完全出现）。</summary>
    static void SetLineAlpha(RevealItem item, float k)
    {
        var t = item.text;
        if (t == null) return;
        var c = t.color;
        c.a = item.alpha * Mathf.Clamp01(k);
        t.color = c;
    }

    /// <summary>
    /// 标题 → 正文 → 引言 从上到下**整段接力出现**：
    /// 第 g 段的起点 = g × (LineRevealSeconds × LineStaggerRatio)，
    /// 即上一段走到 80% 时下一段开始 —— 全程只改不透明度，不碰文案/字号/位置。
    /// </summary>
    IEnumerator CoRevealLines()
    {
        int n = _revealItems.Count;
        if (n <= 0) { IsRevealed = true; yield break; }

        float step = LineRevealSeconds * LineStaggerRatio;
        float total = (n - 1) * step + LineRevealSeconds;

        float t = 0f;
        while (t < total)
        {
            if (IsRevealed) break;      // 已被跳过（FinishRevealAll 补齐过）
            t += DeltaT();
            for (int g = 0; g < n; g++)
                SetLineAlpha(_revealItems[g], (t - g * step) / LineRevealSeconds);
            yield return null;
        }
        for (int g = 0; g < n; g++)
            SetLineAlpha(_revealItems[g], 1f);
        IsRevealed = true;
    }

    /// <summary>
    /// 动画计时步长：用未缩放时间，退化时按一帧 0.016s 兜底。
    /// 【2026-12-20 修「一进战斗黑幕一闪就没、没有过渡」】钳制单帧上限 50ms：
    /// 进战斗是切场景后的首帧，真机 unscaledDeltaTime 常达几百毫秒~1~2 秒，
    /// 不钳制会把文字淡入/停留/黑底淡出几帧走完 → alpha 瞬间归 0，演出被吞。
    /// 卡顿的真实时间不该从演出里扣；玩家仍可点屏跳过，RunRoutine 的 15s 超时兜底不变。
    /// </summary>
    static float DeltaT()
    {
        float dt = Time.unscaledDeltaTime;
        if (dt <= 0.0001f) return 0.016f;
        return Mathf.Min(dt, 0.05f);
    }

    IEnumerator RunRoutine()
    {
        _group.alpha = 1f;

        if (_waitLoadingBeforeHold)
        {
            const float maxWait = 15f;
            float guard = 0f;
            while ((SceneLoadingCoordinator.IsActive || BattleLoadingOverlay.IsShowing) && guard < maxWait)
            {
                guard += Time.unscaledDeltaTime > 0.0001f ? Time.unscaledDeltaTime : 0.016f;
                yield return null;
            }
            yield return null;
        }

        float holdSec = _isTutorial ? TutorialHoldSeconds : HoldSeconds;
        float fadeSec = _isTutorial ? TutorialFadeSeconds : FadeSeconds;

        // 整段接力显现与 Hold 共用同一计时：卡片停留 = max(Hold, 显现耗时)，不额外拖长时间。
        StartCoroutine(CoRevealLines());
        float hold = 0f;
        while (hold < holdSec || !IsRevealed)
        {
            hold += DeltaT();   // 2026-12-20：钳制单帧，防首帧卡顿把停留时间一口吞掉
            if (Clicked()) break;
            yield return null;
        }
        if (!IsRevealed) FinishRevealAll(); // 点击跳过：补齐剩下的字，别停在半句
        IsRevealed = true;

        // 战斗章节卡：Loading 还没关就保持不透明盖着（2026-09-26 修「章节字完后 loading 又冒出来」）。
        // 卡片排在 LoadingUI 之上，一旦先淡出就会露出「加载中 x%」，故这里等 Loading 关掉再淡出。
        if (_coverUntilLoadingGone)
        {
            const float coverMaxWait = 8f;
            float coverT = 0f;
            while ((SceneLoadingCoordinator.IsActive || BattleLoadingOverlay.IsShowing) && coverT < coverMaxWait)
            {
                coverT += DeltaT();
                if (Clicked()) break;
                yield return null;
            }
        }

        float t = 0f;
        while (t < fadeSec)
        {
            t += DeltaT();   // 2026-12-20：钳制单帧，防首帧卡顿把淡出一口吞掉（黑幕一闪就没）
            _group.alpha = 1f - Mathf.Clamp01(t / fadeSec);
            // 黑底是半透的、字是不透明的：只靠 CanvasGroup 统一乘，两者起点不同，
            // 视觉上字会比黑底消失得慢。淡出前 1/4 把三段字平滑压到黑底同一基准，
            // 之后字与黑底的有效不透明度完全重合，同一帧一起归零。
            float align = Mathf.Clamp01(t / (fadeSec * 0.25f));
            for (int i = 0; i < _revealItems.Count; i++)
            {
                var item = _revealItems[i];
                if (item.text == null) continue;
                var c = item.text.color;
                c.a = Mathf.Lerp(item.alpha, _backdropAlpha, align);
                item.text.color = c;
            }
            if (Clicked() && t > 0.2f) break;
            yield return null;
        }
        _group.alpha = 0f;
        IsFinished = true;
        Destroy(gameObject);
    }

    static bool Clicked()
    {
        if (Input.GetMouseButtonDown(0)) return true;
        if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began) return true;
        return false;
    }

    static Sprite CreateSolidSprite()
    {
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
        tex.Apply(false, false);
        return Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 100f);
    }

    void OnDestroy()
    {
        IsFinished = true;
        if (Current == this) Current = null;
    }
}
