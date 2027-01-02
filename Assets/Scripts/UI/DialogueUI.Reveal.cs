using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// 剧情对话窗 partial —— 2026-10-18 由 DialogueUI.cs 纯位移拆出（无逻辑改动）
// 职责：换场与黑幕（场景背景挂载、地名大字揭示、黑幕/压暗层、 chrome 显隐）
public partial class DialogueUI
{
    /// <summary>双行黑幕字幕的第二行 Text（样式同主字幕，见 PlayCaptionLines；单行字幕不用它）。</summary>
    Text _captionSecondLine;

    /// <summary>
    /// 全屏剧情背景（会长办公室 / 公会大厅）。sprite 为空则隐藏，露出城镇或战场。
    /// 不改预制体：运行时在 Canvas 最底层生成。
    /// </summary>
    public void SetSceneBackground(Sprite sprite)
    {
        EnsureSceneBackground();
        if (sceneBackgroundImage == null) return;

        Transform host = sceneBackgroundImage.transform.parent != null
            && sceneBackgroundImage.transform.parent != transform
            ? sceneBackgroundImage.transform.parent
            : sceneBackgroundImage.transform;

        if (sprite == null)
        {
            sceneBackgroundImage.sprite = null;
            sceneBackgroundImage.enabled = false;
            host.gameObject.SetActive(false);
            return;
        }

        host.gameObject.SetActive(true);
        sceneBackgroundImage.enabled = true;
        sceneBackgroundImage.sprite = sprite;
        sceneBackgroundImage.color = Color.white;
        sceneBackgroundImage.preserveAspect = true;
        var fitter = sceneBackgroundImage.GetComponent<AspectRatioFitter>();
        if (fitter == null) fitter = sceneBackgroundImage.gameObject.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        float w = sprite.rect.width;
        float h = Mathf.Max(1f, sprite.rect.height);
        fitter.aspectRatio = w / h;
        EnsureBgDim();
        SetBgDim(0f);
        var dim = transform.Find("Dim");
        if (dim != null)
            dim.gameObject.SetActive(false);
    }

    void EnsureSceneBackground()
    {
        if (sceneBackgroundImage != null) return;

        var existing = transform.Find("SceneBackgroundHost/SceneBackground")
                       ?? transform.Find("SceneBackground");
        if (existing != null)
        {
            sceneBackgroundImage = existing.GetComponent<Image>();
            if (sceneBackgroundImage != null) return;
        }

        var hostGo = new GameObject("SceneBackgroundHost", typeof(RectTransform), typeof(RectMask2D));
        hostGo.transform.SetParent(transform, false);
        hostGo.transform.SetAsFirstSibling();
        var hostRt = hostGo.GetComponent<RectTransform>();
        hostRt.anchorMin = Vector2.zero;
        hostRt.anchorMax = Vector2.one;
        hostRt.offsetMin = Vector2.zero;
        hostRt.offsetMax = Vector2.zero;

        var imgGo = new GameObject("SceneBackground", typeof(RectTransform), typeof(Image), typeof(AspectRatioFitter));
        imgGo.transform.SetParent(hostGo.transform, false);
        var imgRt = imgGo.GetComponent<RectTransform>();
        imgRt.anchorMin = new Vector2(0.5f, 0.5f);
        imgRt.anchorMax = new Vector2(0.5f, 0.5f);
        imgRt.pivot = new Vector2(0.5f, 0.5f);
        imgRt.anchoredPosition = Vector2.zero;
        imgRt.sizeDelta = Vector2.zero;

        sceneBackgroundImage = imgGo.GetComponent<Image>();
        sceneBackgroundImage.raycastTarget = false;
        sceneBackgroundImage.preserveAspect = true;
        var fitter = imgGo.GetComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        hostGo.SetActive(false);
    }

    /// <summary>
    /// 换场景：先亮背景 + 地点名，字淡出，背景压暗，再出立绘和对话框。
    /// <para><paramref name="textTimeScale"/> = 地名大字（停留 + 淡出）的时间缩放。
    /// 【2026-10-14 主人拍板】会长办公室/公会大厅传 0.7（字的时间减 30%），
    /// 判定真源 <see cref="StoryBackgrounds.IsFastTextScene"/>；其他场景传 1（默认）。</para>
    /// </summary>
    public IEnumerator PlayLocationReveal(string title, float textTimeScale = 1f)
    {
        _revealing = true;
        _skipReveal = false;
        SetDialogueChromeVisible(false);
        // 换场景前清掉上一句道具（如委托书），否则会盖住「公会大厅」地点名
        ClearStoryPropForReveal();
        EnsureLocationCaption();
        EnsureBgDim();
        EnsureRevealBlack();
        SetBgDim(0f);
        // 【2027-01-02 云测黑屏率 0.4–1.2% 治理】从 0 起淡入（原先置 1 再跳回 0 会在首帧闪一下纯黑）；
        // 背景同步铺好垫在黑幕后面，配合 SetRevealBlack 的 0.8 封顶，保证黑幕期间永不出现纯黑像素。
        SetRevealBlack(0f);
        SetSceneBackgroundAlpha(1f);
        if (!string.IsNullOrEmpty(title))
        {
            float blackInT = 0f;
            while (blackInT < LocBlackInDur && !_skipReveal)
            {
                blackInT += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                SetRevealBlack(Mathf.Clamp01(blackInT / LocBlackInDur));
                yield return null;
            }
            SetRevealBlack(1f);
            // 【2026-12-18 主人拍板】多行字幕（如「一天前\n会长办公室」）逐行先后出、不一起出；
            // 单行走原节奏不变（见 PlayCaptionLines）。
            yield return PlayCaptionLines(title, LocHoldDur * textTimeScale, LocTextFadeDur * textTimeScale);
        }
        SetLocationCaption(title, 0f);
        // 背景先在黑幕后面开满，再单独淡出黑幕；不做交叉淡入，
        // 否则中途两层都半透明会漏出下面明亮的城镇，看着像闪白。
        SetSceneBackgroundAlpha(1f);
        yield return null;
        float bgFadeT = 0f;
        while (bgFadeT < LocBgFadeDur && !_skipReveal)
        {
            bgFadeT += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float p = Mathf.Clamp01(bgFadeT / LocBgFadeDur);
            SetRevealBlack(1f - p);
            yield return null;
        }
        SetSceneBackgroundAlpha(1f);
        SetRevealBlack(0f);

        float dimT = 0f;
        const float dimTarget = 0.42f;
        while (dimT < LocDimDur && !_skipReveal)
        {
            dimT += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            SetBgDim(Mathf.Lerp(0f, dimTarget, Mathf.Clamp01(dimT / LocDimDur)));
            yield return null;
        }
        SetBgDim(dimTarget);
        _revealing = false;
        _skipReveal = false;
    }

    IEnumerator WaitUnscaled(float seconds)
    {
        float t = 0f;
        while (t < seconds && !_skipReveal)
        {
            t += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            yield return null;
        }
    }

    // 【2026-10-24 主人拍板「剧情弹出加黑幕过渡 + 字幕」】开播短黑幕节奏（比地点揭示快一档）
    const float IntroBlackInDur = 0.25f;
    const float IntroHoldDur = 1.0f;
    const float IntroTextFadeDur = 0.5f;
    const float IntroBgFadeDur = 0.6f;

    /// <summary>
    /// 剧情开播黑幕过渡（整段开头补一道；背景没换、走不到 <see cref="PlayLocationReveal"/> 时用）：
    /// 黑幕快速压上 → 字幕短留（地点名或调用方传入的提示语）→ 揭开并压暗到 0.42（与地点揭示同收口）。
    /// 点击跳过与地点揭示同一出口（_skipReveal，见 DialogueUI.Wire）。
    /// </summary>
    public IEnumerator PlayIntroVeil(string caption)
    {
        _revealing = true;
        _skipReveal = false;
        SetDialogueChromeVisible(false);
        EnsureLocationCaption();
        EnsureBgDim();
        EnsureRevealBlack();
        SetBgDim(0f);
        SetRevealBlack(0f);
        SetSceneBackgroundAlpha(1f);
        // 黑幕压上
        float inT = 0f;
        while (inT < IntroBlackInDur && !_skipReveal)
        {
            inT += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            SetRevealBlack(Mathf.Clamp01(inT / IntroBlackInDur));
            yield return null;
        }
        SetRevealBlack(1f);
        // 字幕短留
        if (!string.IsNullOrEmpty(caption))
        {
            // 【2026-12-18 主人拍板】多行字幕逐行先后出（同 PlayLocationReveal），单行走原节奏。
            yield return PlayCaptionLines(caption, IntroHoldDur, IntroTextFadeDur);
        }
        SetLocationCaption("", 0f);
        // 揭开
        yield return null;
        float bgFadeT = 0f;
        while (bgFadeT < IntroBgFadeDur && !_skipReveal)
        {
            bgFadeT += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            SetRevealBlack(1f - Mathf.Clamp01(bgFadeT / IntroBgFadeDur));
            yield return null;
        }
        SetRevealBlack(0f);
        SetBgDim(0.42f);
        _revealing = false;
        _skipReveal = false;
    }

    /// <summary>
    /// 【2026-12-18 主人拍板·口径修正】地点/时间字幕多行时（如「一天前\n会长办公室」）要分开、先后出：
    /// 两行都留在同一个黑幕里——第一行先出（渐变淡入约 1s），第一行出到 80% 时第二行开始出
    ///（各自渐变淡入、重叠交叉），出完停留 perHold，最后两行一起淡出（总停留不变）。
    /// 第二行走独立 Text（_captionSecondLine，与主字幕同款式），行间留空隙（中心距 0.10，比原 0.14 少 30%）。
    /// 单行走原节奏不变；点击跳过沿用 _skipReveal：跳过即断，已出的行随收尾淡出。
    /// </summary>
    IEnumerator PlayCaptionLines(string title, float holdDur, float fadeDur)
    {
        if (string.IsNullOrEmpty(title)) yield break;
        string[] lines = title.Replace("\r", "").Split('\n');
        var realLines = new List<string>();
        for (int i = 0; i < lines.Length; i++)
            if (!string.IsNullOrWhiteSpace(lines[i])) realLines.Add(lines[i].Trim());
        if (realLines.Count == 0) yield break;

        if (realLines.Count == 1)
        {
            // 单行：原节奏不变
            RaiseLocationCaption();
            SetLocationCaption(realLines[0], 1f);
            yield return WaitUnscaled(holdDur);
            float fadeT = 0f;
            while (fadeT < fadeDur && !_skipReveal)
            {
                fadeT += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                SetLocationCaption(realLines[0], 1f - Mathf.Clamp01(fadeT / fadeDur));
                yield return null;
            }
            yield break;
        }

        // 多行：两行都在黑幕里——第一行先出（渐变淡入约 1s），第一行出到 80% 时第二行开始出
        //（各自渐变淡入、重叠交叉，两行都保留在黑幕上），出完停留 perHold，最后一起淡出。
        const float lineFade = 1f;   // 【2026-12-18 主人拍板】一行约 1 秒出来（原 0.35s 太快）
        RaiseLocationCaption();
        PositionCaptionForPair();   // 主字幕挪到上半区，第二行占下半区，行间留空隙
        SetLocationCaption(realLines[0], 0f);
        _locationCaption.gameObject.SetActive(true);   // 0f 会把节点收掉（alpha≤0.02 → SetActive(false)），淡入前先打开
        EnsureSecondCaptionLine();
        bool secondOn = false;
        float t = 0f, t2 = -1f;
        while (t < lineFade && !_skipReveal)
        {
            t += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            SetCaptionAlpha(_locationCaption, Mathf.Clamp01(t / lineFade));
            if (!secondOn && t / lineFade >= 0.8f)
            {
                secondOn = true;
                t2 = t;
                _captionSecondLine.text = WrapTextToWidth(realLines[1], _captionSecondLine);
                _captionSecondLine.gameObject.SetActive(true);
                RaiseLocationCaption();
            }
            if (secondOn) SetCaptionAlpha(_captionSecondLine, Mathf.Clamp01((t - t2) / lineFade));
            yield return null;
        }
        SetCaptionAlpha(_locationCaption, 1f);
        if (secondOn) SetCaptionAlpha(_captionSecondLine, Mathf.Clamp01((t - t2) / lineFade));
        float perHold = holdDur / realLines.Count;
        yield return WaitUnscaled(perHold);
        yield return CoFadeCaptionOut(fadeDur);
    }

    /// <summary>双行字幕布局：主字幕挪到上半区（0.48–0.60），第二行 Text 占下半区（0.38–0.50），
    /// 两行中心距 0.10（2026-12-18 主人拍板「两行之间的间隔减少 30%」：原 0.14 → 0.10），行间留空隙。</summary>
    void PositionCaptionForPair()
    {
        if (_locationCaption == null) return;
        var rt = _locationCaption.rectTransform;
        rt.anchorMin = new Vector2(0.15f, 0.48f);
        rt.anchorMax = new Vector2(0.85f, 0.60f);
    }

    /// <summary>单行字幕布局还原（0.44–0.56），双行演完必须调，别让主字幕停在双行位置。</summary>
    void RestoreCaptionSingle()
    {
        if (_locationCaption == null) return;
        var rt = _locationCaption.rectTransform;
        rt.anchorMin = new Vector2(0.15f, 0.44f);
        rt.anchorMax = new Vector2(0.85f, 0.56f);
    }

    /// <summary>第二行字幕 Text（与主字幕同款：52 号粗体暖白 + 阴影），创建后保持隐藏。</summary>
    void EnsureSecondCaptionLine()
    {
        if (_captionSecondLine != null) return;
        var go = new GameObject("LocationCaptionLine2", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(Shadow));
        go.transform.SetParent(transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.15f, 0.38f);
        rt.anchorMax = new Vector2(0.85f, 0.50f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;
        _captionSecondLine = go.GetComponent<Text>();
        _captionSecondLine.alignment = TextAnchor.MiddleCenter;
        _captionSecondLine.fontSize = 52;
        _captionSecondLine.fontStyle = FontStyle.Bold;
        _captionSecondLine.color = new Color(1f, 0.95f, 0.82f, 1f);
        _captionSecondLine.raycastTarget = false;
        _captionSecondLine.horizontalOverflow = HorizontalWrapMode.Wrap;
        _captionSecondLine.verticalOverflow = VerticalWrapMode.Overflow;
        var font = GameFonts.GetChinese();
        if (font != null) _captionSecondLine.font = font;
        var shadow = go.GetComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.92f);
        shadow.effectDistance = new Vector2(4f, -4f);
        go.SetActive(false);   // SetActive 是 GameObject 的方法，Transform 上没有
    }

    /// <summary>双行字幕一起渐变淡出（1→0），收尾收掉主字幕（内部同步收第二行）并还原单行布局。</summary>
    IEnumerator CoFadeCaptionOut(float dur)
    {
        var pair = new List<Text>();
        if (_locationCaption != null) pair.Add(_locationCaption);
        if (_captionSecondLine != null && _captionSecondLine.gameObject.activeInHierarchy) pair.Add(_captionSecondLine);
        float t = 0f;
        while (t < dur && !_skipReveal)
        {
            t += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float k = 1f - Mathf.Clamp01(t / dur);
            for (int i = 0; i < pair.Count; i++) SetCaptionAlpha(pair[i], k);
            yield return null;
        }
        SetLocationCaption("", 0f);
        RestoreCaptionSingle();
    }

    static void SetCaptionAlpha(Text line, float a)
    {
        if (line == null) return;
        var c = line.color;
        c.a = Mathf.Clamp01(a);
        line.color = c;
    }

    public void SetDialogueChromeVisible(bool on)
    {
        if (dialogueBoxImage != null) dialogueBoxImage.gameObject.SetActive(on);
        if (leftPortraitImage != null && !on) leftPortraitImage.gameObject.SetActive(false);
        if (rightPortraitImage != null && !on) rightPortraitImage.gameObject.SetActive(false);
        if (leftNamePlateImage != null) leftNamePlateImage.gameObject.SetActive(on && !string.IsNullOrEmpty(_initiatorName));
        if (rightNamePlateImage != null) rightNamePlateImage.gameObject.SetActive(on && !string.IsNullOrEmpty(_otherName));
        if (skipButton != null) skipButton.gameObject.SetActive(on);
        // 【2026-12-22 主人拍板「只留一个跳过就行」】去掉 AUTO 按钮，剧情窗只留「跳过」一个按钮。
        if (_autoButton != null) _autoButton.gameObject.SetActive(false);
        if (nextArrowImage != null) nextArrowImage.gameObject.SetActive(on);
        if (advanceButton != null)
        {
            // 【2026-11-06 修·黑屏点击穿透】揭示黑幕期间（_revealing）chrome 关但全屏推进层不能关：
            // RevealBlack.raycastTarget=false、TownIntroVeil.blocksRaycasts=false → 点击会穿透到底下按钮，
            // 把开播剧情再触发一次＝从头。OnClickAdvance 在 _revealing 时只置 _skipReveal（快进黑幕），不推进、不重播。
            bool advanceOn = on || _revealing;
            advanceButton.gameObject.SetActive(advanceOn);
            advanceButton.interactable = advanceOn;
            var img = advanceButton.targetGraphic as Image;
            if (img != null) img.raycastTarget = advanceOn;
        }
        var choice = transform.Find("ChoicePanel");
        if (choice != null && !on) choice.gameObject.SetActive(false);
        if (!on) SetLocationCaption("", 0f);
    }

    void EnsureRevealBlack()
    {
        if (_revealBlack != null) return;
        var go = new GameObject("RevealBlack", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        _revealBlack = go.GetComponent<Image>();
        // 新铁律（2026-09-19）：游戏内揭示黑幕也不给纯黑，封顶 0.8（见 SetRevealBlack）。
        _revealBlack.color = new Color(0f, 0f, 0f, 0.8f);
        _revealBlack.raycastTarget = false;
        go.transform.SetSiblingIndex(1);
    }

    void EnsureBgDim()
    {
        if (_bgDim != null) return;
        EnsureSceneBackground();
        if (sceneBackgroundImage == null) return;
        Transform host = sceneBackgroundImage.transform.parent != null
            ? sceneBackgroundImage.transform.parent
            : sceneBackgroundImage.transform;
        var t = host.Find("BgDim");
        if (t != null)
        {
            _bgDim = t.GetComponent<Image>();
            return;
        }
        var go = new GameObject("BgDim", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(host, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        _bgDim = go.GetComponent<Image>();
        _bgDim.color = new Color(0f, 0f, 0f, 0f);
        _bgDim.raycastTarget = false;
        go.transform.SetAsLastSibling();
    }

    public void SetRevealBlack(float a)
    {
        EnsureRevealBlack();
        if (_revealBlack == null) return;
        // 封顶 0.8（沿用 EnsureRevealBlack 的 2026-09-19「不给纯黑」铁律；原 Clamp01 会让 SetRevealBlack(1f) 变成纯黑）
        if (_revealBlack.gameObject.activeSelf != (a > 0.01f))
            _revealBlack.gameObject.SetActive(a > 0.01f);
        _revealBlack.color = new Color(0f, 0f, 0f, Mathf.Clamp01(a) * 0.8f);
    }

    public void SetBgDim(float a)
    {
        EnsureBgDim();
        if (_bgDim == null) return;
        _bgDim.gameObject.SetActive(a > 0.01f);
        _bgDim.color = new Color(0f, 0f, 0f, Mathf.Clamp01(a));
    }

    /// <summary>
    /// 当前是否还挂着场景背景（图在 + 节点活着）。
    /// 2026-10-10 修：命名界面调 Hide() 会 SetSceneBackground(null) 清掉背景，
    /// 后续台词若背景 ID 没变就不会重装 —— 靠这个查询判断要不要补装。
    /// </summary>
    public bool HasSceneBackground()
    {
        if (sceneBackgroundImage == null) return false;
        if (sceneBackgroundImage.sprite == null) return false;
        var host = sceneBackgroundImage.transform.parent != null
            && sceneBackgroundImage.transform.parent != transform
            ? sceneBackgroundImage.transform.parent
            : sceneBackgroundImage.transform;
        return host.gameObject.activeInHierarchy && sceneBackgroundImage.gameObject.activeInHierarchy;
    }

    public void SetSceneBackgroundAlpha(float a)
    {
        if (sceneBackgroundImage == null) return;
        var c = sceneBackgroundImage.color;
        c.a = Mathf.Clamp01(a);
        sceneBackgroundImage.color = c;
        sceneBackgroundImage.enabled = a > 0.01f && sceneBackgroundImage.sprite != null;
    }

    void EnsureLocationCaption()
    {
        if (_locationCaption != null) return;
        var go = new GameObject("LocationCaption", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(Shadow));
        go.transform.SetParent(transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.15f, 0.44f);
        rt.anchorMax = new Vector2(0.85f, 0.56f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;
        _locationCaption = go.GetComponent<Text>();
        _locationCaption.alignment = TextAnchor.MiddleCenter;
        _locationCaption.fontSize = 52;
        _locationCaption.fontStyle = FontStyle.Bold;
        _locationCaption.color = new Color(1f, 0.95f, 0.82f, 1f);
        _locationCaption.raycastTarget = false;
        _locationCaption.horizontalOverflow = HorizontalWrapMode.Wrap;
        _locationCaption.verticalOverflow = VerticalWrapMode.Overflow;
        var font = GameFonts.GetChinese();
        if (font != null) _locationCaption.font = font;
        var shadow = go.GetComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.92f);
        shadow.effectDistance = new Vector2(4f, -4f);
        go.transform.SetSiblingIndex(2);
    }

    void SetLocationCaption(string title, float alpha)
    {
        EnsureLocationCaption();
        if (_locationCaption == null) return;
        // 与正文同一排版出口（地点名/黑幕字幕/终幕字幕共用），按实际宽度断行
        _locationCaption.text = WrapTextToWidth(title ?? "", _locationCaption);
        var c = _locationCaption.color;
        c.a = Mathf.Clamp01(alpha);
        _locationCaption.color = c;
        bool show = alpha > 0.02f && !string.IsNullOrEmpty(title);
        _locationCaption.gameObject.SetActive(show);
        if (show) RaiseLocationCaption();
        // 双行字幕的第二行随主字幕一起收（见 PlayCaptionLines / CoFadeCaptionOut）
        if (!show && _captionSecondLine != null)
        {
            _captionSecondLine.text = "";
            _captionSecondLine.gameObject.SetActive(false);
        }
    }

    /// <summary>地点名压在黑幕 / 残留道具之上。</summary>
    void RaiseLocationCaption()
    {
        if (_locationCaption == null) return;
        if (_revealBlack != null)
            _locationCaption.transform.SetSiblingIndex(_revealBlack.transform.GetSiblingIndex() + 1);
        _locationCaption.transform.SetAsLastSibling();
        // 第二行压在主字幕之上（双行字幕用）
        if (_captionSecondLine != null)
            _captionSecondLine.transform.SetSiblingIndex(_locationCaption.transform.GetSiblingIndex() + 1);
    }

    void ClearStoryPropForReveal()
    {
        if (_propFadeCo != null)
        {
            StopCoroutine(_propFadeCo);
            _propFadeCo = null;
        }
        SetStoryPropImmediate(null);
    }
}
