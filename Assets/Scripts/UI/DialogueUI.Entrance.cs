using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// 剧情对话窗 partial —— 立绘出场/退场动画 + 对话框入场
public partial class DialogueUI
{
    const float EntranceSlideDur = 0.45f;
    const float EntranceExitDur = 0.25f;
    const float EntranceSlideDistFrac = 0.5f;   // 仅旧立绘滑出用
    const float BoxEntranceDur = 0.35f;
    const float BoxEntranceRisePx = 24f;
    // 【2026-12-22 主人拍板】对话框先淡入（0.35s），淡到约 70% 时人物开始从中间淡入滑入；
    // 双人对话先左后右轻微错峰（先一个人滑到左边，另一个人滑到右边）。
    const float PortraitStartDelay = 0.24f;
    const float PortraitStaggerDur = 0.12f;

    Sprite _lastLeftSprite;
    Sprite _lastRightSprite;
    Coroutine _entranceCo;
    Coroutine _boxEntranceCo;
    Coroutine _slideLeftCo;
    Coroutine _slideRightCo;
    bool _entranceSkip;
    /// <summary>人物入场协程是否正在跑（权威判据，不用 _entranceCo != null —— 同步跑完的协程句柄仍非空）。</summary>
    bool _entranceRunning;
    /// <summary>对话框淡入协程是否正在跑（供 OnClickAdvance 跳过）。</summary>
    bool _boxEntranceRunning;
    /// <summary>入场滑入期间为真：屏蔽待机呼吸对 anchoredPosition 的抢占（见 SyncStoryPortraitIdleMotion）。</summary>
    bool _portraitEntranceActive;

    IEnumerator CoPortraitEntrance(
        Sprite leftSp, Sprite rightSp,
        bool leftChanged, bool rightChanged,
        bool soloCentered,
        string initiatorPortraitId, string otherPortraitId,
        bool normalizePortraitSize,
        bool delayForBoxEntrance)
    {
        _entranceSkip = false;
        _entranceRunning = true;
        _portraitEntranceActive = true;
        DisableIdleForEntrance(leftPortraitImage, rightPortraitImage);

        float dist = GetCanvasWidth() * EntranceSlideDistFrac;

        // 退出阶段：旧 host 向自己一侧滑出 + 淡出（上一场已收掉立绘则跳过，避免空等 0.25s 拖晚新立绘入场）
        if (leftChanged && _lastLeftSprite != null && leftPortraitImage != null && leftPortraitImage.gameObject.activeSelf)
        {
            var host = GetPortraitHostRt(leftPortraitImage);
            if (host != null) yield return CoSlideOut(host, leftPortraitImage, -1, dist);
        }
        if (rightChanged && _lastRightSprite != null && rightPortraitImage != null && rightPortraitImage.gameObject.activeSelf)
        {
            var host = GetPortraitHostRt(rightPortraitImage);
            if (host != null) yield return CoSlideOut(host, rightPortraitImage, 1, dist);
        }

        // 应用新立绘
        var ctx = BuildPortraitContext();
        ctx.NormalizeSize = normalizePortraitSize;
        CacheLayoutsIfNeeded();
        if (soloCentered)
        {
            Sprite sp = rightSp != null ? rightSp : leftSp;
            if (sp == null)
            {
                if (leftPortraitImage != null) { leftPortraitImage.sprite = null; leftPortraitImage.gameObject.SetActive(false); }
                if (rightPortraitImage != null) { rightPortraitImage.sprite = null; rightPortraitImage.gameObject.SetActive(false); }
                _lastLeftSprite = null;
                _lastRightSprite = null;
            }
            else
            {
                string soloPortraitId = !string.IsNullOrEmpty(otherPortraitId) ? otherPortraitId : initiatorPortraitId;
                StoryPortraitPresenter.ApplySolo(rightPortraitImage, leftPortraitImage, sp, _rightPortraitLayout, _leftPortraitLayout, _portraitProfile, ctx, soloPortraitId);
                // 【2026-12-23 主人「同一个人说好几句就不要淡入淡出」】solo 图实际挂在 rightPortraitImage，
                // 缓存必须按左右槽位如实记（与 ShowLine 里 leftSp=发起方 / rightSp=对方 的比对口径一致）。
                // 旧写法 _lastLeftSprite=sp / _lastRightSprite=null 会让连续同人每句 rightChanged 恒 true、
                // 每句重播淡出+从中间淡入滑入；改为 right=sp 后同一人连说不再重播，换人才播。
                _lastLeftSprite = null;
                _lastRightSprite = sp;
            }
            ApplySoloNamePlate(sp != null);
        }
        else
        {
            RestoreLayout(leftNamePlateImage, _leftPlateLayout);
            RestoreLayout(rightNamePlateImage, _rightPlateLayout);
            StoryPortraitPresenter.ApplyDual(leftPortraitImage, rightPortraitImage, leftSp, rightSp, _leftPortraitLayout, _rightPortraitLayout, _portraitProfile, ctx, initiatorPortraitId, otherPortraitId);
            _lastLeftSprite = leftSp;
            _lastRightSprite = rightSp;
            SetNamePlateIconVisible(leftNameIcon, false);
            SetNamePlateIconVisible(rightNameIcon, false);
        }

        // 禁用新 host 上的 idle，防止抢 anchoredPosition
        DisableIdleForEntrance(leftPortraitImage, rightPortraitImage);

        // 对话框先淡入，快完时（≈70%）人物才开始入场；后续换立绘不重播对话框淡入，直接滑入
        if (delayForBoxEntrance)
        {
            // 【2026-12-22 复查】等待期间新立绘不能先亮在目标位上（否则会「先站定 → 闪回中间再滑出」）：
            // 先关 Image 渲染（不改 color，SetSpeakerHighlight 随后仍会正常写 dim/亮色），
            // 等 CoSlideInFromCenter 起滑时自己打开；被点击跳过则下面统一恢复可见。
            HideNewPortraitsForDelay(soloCentered, leftSp, rightSp);
            float waitT = 0f;
            while (waitT < PortraitStartDelay)
            {
                if (_entranceSkip) break;
                waitT += Time.unscaledDeltaTime;
                yield return null;
            }
            if (_entranceSkip) RestoreNewPortraitsEnabled(soloCentered);
        }

        // 入场阶段：从画布中间淡入并滑到各自目标位（左 / 右 / 单人居中）
        Coroutine leftCo = null;
        Coroutine rightCo = null;
        if (soloCentered)
        {
            // 【2026-12-22 复查】ApplySolo 把单人图放在 rightPortraitImage（leftPortraitImage 已 SetActive(false)），
            // 原来对 leftPortraitImage 做滑入 = 在隐藏节点上做动画，可见的右图硬出；改到 rightPortraitImage。
            // 同时原 solo 分支启动协程后没 yield，父协程立刻收尾把 _portraitEntranceActive 置回 false、
            // 重开 idle 抢 anchoredPosition，滑入被吃掉 —— 下面统一 yield 所有滑入协程再收尾。
            if (rightSp != null || leftSp != null)
            {
                var host = GetPortraitHostRt(rightPortraitImage);
                if (host != null && !_entranceSkip)
                {
                    leftCo = StartCoroutine(CoSlideInFromCenter(host, rightPortraitImage));
                    _slideLeftCo = leftCo;
                }
            }
        }
        else
        {
            if (leftSp != null && !_entranceSkip)
            {
                var host = GetPortraitHostRt(leftPortraitImage);
                if (host != null)
                {
                    leftCo = StartCoroutine(CoSlideInFromCenter(host, leftPortraitImage));
                    _slideLeftCo = leftCo;
                }
            }
            if (rightSp != null && !_entranceSkip)
            {
                if (leftCo != null)
                {
                    float stagT = 0f;
                    while (stagT < PortraitStaggerDur)
                    {
                        if (_entranceSkip) break;
                        stagT += Time.unscaledDeltaTime;
                        yield return null;
                    }
                }
                var host = GetPortraitHostRt(rightPortraitImage);
                if (host != null && !_entranceSkip)
                {
                    rightCo = StartCoroutine(CoSlideInFromCenter(host, rightPortraitImage));
                    _slideRightCo = rightCo;
                }
            }
        }
        // 单人 / 双人都等全部滑入协程结束再收尾（恢复 idle、清 _entranceCo）
        if (leftCo != null) yield return leftCo;
        if (rightCo != null) yield return rightCo;

        _slideLeftCo = null;
        _slideRightCo = null;
        _portraitEntranceActive = false;
        _entranceRunning = false;
        SyncStoryPortraitIdleMotion();
        _entranceCo = null;
    }

    /// <summary>延迟等对话框淡入期间先隐藏本次要入场的新立绘（只关渲染，不改 color）。</summary>
    void HideNewPortraitsForDelay(bool soloCentered, Sprite leftSp, Sprite rightSp)
    {
        if (soloCentered)
        {
            if (rightPortraitImage != null && rightPortraitImage.sprite != null)
                rightPortraitImage.enabled = false;
            return;
        }
        if (leftSp != null && leftPortraitImage != null && leftPortraitImage.sprite != null)
            leftPortraitImage.enabled = false;
        if (rightSp != null && rightPortraitImage != null && rightPortraitImage.sprite != null)
            rightPortraitImage.enabled = false;
    }

    /// <summary>延迟期被点击跳过、不播滑入时，恢复立绘可见（直接显示在目标位）。</summary>
    void RestoreNewPortraitsEnabled(bool soloCentered)
    {
        if (soloCentered)
        {
            if (rightPortraitImage != null && rightPortraitImage.sprite != null)
                rightPortraitImage.enabled = true;
            return;
        }
        if (leftPortraitImage != null && leftPortraitImage.sprite != null) leftPortraitImage.enabled = true;
        if (rightPortraitImage != null && rightPortraitImage.sprite != null) rightPortraitImage.enabled = true;
    }

    /// <summary>
    /// 【2026-12-22 复查】对话窗隐藏时收口入场状态：SetActive(false) 会打断协程，
    /// 若不清理，_entranceCo 残留非空会让下一场非入场句在 OnClickAdvance 里被一直当成
    /// 「正在入场」吃掉点击；CanvasGroup 也可能停在半透明、立绘停在半淡/半滑位置。
    /// </summary>
    void ResetEntranceState()
    {
        if (_entranceCo != null)
        {
            StopCoroutine(_entranceCo);
            _entranceCo = null;
        }
        if (_boxEntranceCo != null)
        {
            StopCoroutine(_boxEntranceCo);
            _boxEntranceCo = null;
        }
        if (_slideLeftCo != null)
        {
            StopCoroutine(_slideLeftCo);
            _slideLeftCo = null;
        }
        if (_slideRightCo != null)
        {
            StopCoroutine(_slideRightCo);
            _slideRightCo = null;
        }
        _portraitEntranceActive = false;
        _entranceRunning = false;
        _boxEntranceRunning = false;
        _entranceSkip = false;
        RestorePortraitImageAfterEntrance(leftPortraitImage);
        RestorePortraitImageAfterEntrance(rightPortraitImage);
        if (dialogueBoxImage != null)
        {
            var cg = dialogueBoxImage.rectTransform.GetComponent<CanvasGroup>();
            if (cg != null) cg.alpha = 1f;
        }
    }

    static void RestorePortraitImageAfterEntrance(Image img)
    {
        if (img == null) return;
        var c = img.color; c.a = 1f; img.color = c;
        if (img.sprite != null) img.enabled = true;
    }

    IEnumerator CoSlideOut(RectTransform host, Image img, int dir, float dist)
    {
        Vector2 basePos = host.anchoredPosition;
        Color origColor = img.color;
        float t = 0f;
        while (t < EntranceExitDur)
        {
            if (_entranceSkip) { host.anchoredPosition = basePos; img.color = origColor; yield break; }
            t += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / EntranceExitDur);
            host.anchoredPosition = basePos + new Vector2(dir * dist * k, 0f);
            var c = img.color; c.a = 1f - k; img.color = c;
            yield return null;
        }
        host.anchoredPosition = basePos;
        img.color = origColor;
    }

    /// <summary>
    /// 从画布水平中心淡入并滑到立绘自己的目标位。
    /// host 锚点 X 为 0.18(左) / 0.5(单人) / 0.82(右)，起点 anchoredPosition.x 取
    /// (0.5 - anchorMin.x) * 父级宽度，即可抵消锚点偏移、让立绘绝对 X 落在正中；Y 保持目标高度不变。
    /// </summary>
    IEnumerator CoSlideInFromCenter(RectTransform host, Image img)
    {
        Vector2 basePos = host.anchoredPosition;
        Color origColor = img.color;
        img.enabled = true;   // 延迟期被 HideNewPortraitsForDelay 关掉渲染，起滑时打开
        var parentRt = host.parent as RectTransform;
        float parentW = parentRt != null ? parentRt.rect.width : GetCanvasWidth();
        float startX = (0.5f - host.anchorMin.x) * parentW;
        Vector2 startPos = new Vector2(startX, basePos.y);
        host.anchoredPosition = startPos;
        var c = img.color; c.a = 0f; img.color = c;
        float t = 0f;
        while (t < EntranceSlideDur)
        {
            if (_entranceSkip) { host.anchoredPosition = basePos; img.color = origColor; yield break; }
            t += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / EntranceSlideDur);
            host.anchoredPosition = Vector2.Lerp(startPos, basePos, k);
            var cc = img.color; cc.a = origColor.a * k; img.color = cc;
            yield return null;
        }
        host.anchoredPosition = basePos;
        img.color = origColor;
    }

    /// <summary>整个对话框（框底 + 正文 + 名牌 + 箭头）一起淡入上浮；用 CanvasGroup 保证子节点同步。</summary>
    IEnumerator CoBoxEntrance()
    {
        if (dialogueBoxImage == null) yield break;
        _boxEntranceRunning = true;
        var rt = dialogueBoxImage.rectTransform;
        Vector2 basePos = rt.anchoredPosition;
        float riseY = BoxEntranceRisePx;
        var cg = rt.GetComponent<CanvasGroup>();
        if (cg == null) cg = rt.gameObject.AddComponent<CanvasGroup>();
        cg.alpha = 0f;
        rt.anchoredPosition = basePos + new Vector2(0f, riseY);
        float t = 0f;
        while (t < BoxEntranceDur)
        {
            if (_entranceSkip)
            {
                rt.anchoredPosition = basePos;
                cg.alpha = 1f;
                _boxEntranceRunning = false;
                _boxEntranceCo = null;
                yield break;
            }
            t += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / BoxEntranceDur);
            rt.anchoredPosition = basePos + new Vector2(0f, riseY * (1f - k));
            cg.alpha = k;
            yield return null;
        }
        rt.anchoredPosition = basePos;
        cg.alpha = 1f;
        _boxEntranceRunning = false;
        _boxEntranceCo = null;
    }

    void DisableIdleForEntrance(Image left, Image right)
    {
        if (left != null)
        {
            var h = GetPortraitHostRt(left);
            if (h != null) { var m = h.GetComponent<PortraitIdleMotion>(); if (m != null) m.enabled = false; }
        }
        if (right != null)
        {
            var h = GetPortraitHostRt(right);
            if (h != null) { var m = h.GetComponent<PortraitIdleMotion>(); if (m != null) m.enabled = false; }
        }
    }

    float GetCanvasWidth()
    {
        var canvasRt = transform as RectTransform;
        return canvasRt != null ? canvasRt.rect.width : 720f;
    }
}
