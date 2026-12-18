using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// 剧情对话窗 partial —— 立绘出场/退场动画 + 对话框入场
public partial class DialogueUI
{
    const float EntranceSlideDur = 0.45f;
    const float EntranceExitDur = 0.25f;
    const float EntranceSlideDistFrac = 0.5f;
    const float BoxEntranceDur = 0.35f;
    const float BoxEntranceRisePx = 24f;

    Sprite _lastLeftSprite;
    Sprite _lastRightSprite;
    Coroutine _entranceCo;
    bool _entranceSkip;

    IEnumerator CoPortraitEntrance(
        Sprite leftSp, Sprite rightSp,
        bool leftChanged, bool rightChanged,
        bool soloCentered,
        string initiatorPortraitId, string otherPortraitId,
        bool normalizePortraitSize)
    {
        DisableIdleForEntrance(leftPortraitImage, rightPortraitImage);

        float dist = GetCanvasWidth() * EntranceSlideDistFrac;

        // 退出阶段：旧 host 向自己一侧滑出 + 淡出
        if (leftChanged && _lastLeftSprite != null)
        {
            var host = GetPortraitHostRt(leftPortraitImage);
            if (host != null) yield return CoSlideOut(host, leftPortraitImage, -1, dist);
        }
        if (rightChanged && _lastRightSprite != null)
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
                _lastLeftSprite = sp;
                _lastRightSprite = null;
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

        // 入场阶段：新 host 从入场侧滑入 + 淡入
        if (soloCentered)
        {
            var host = GetPortraitHostRt(leftPortraitImage);
            if (host != null) yield return CoSlideIn(host, leftPortraitImage, -1, dist);
        }
        else
        {
            if (leftSp != null)
            {
                var host = GetPortraitHostRt(leftPortraitImage);
                if (host != null) yield return CoSlideIn(host, leftPortraitImage, -1, dist);
            }
            if (rightSp != null)
            {
                var host = GetPortraitHostRt(rightPortraitImage);
                if (host != null) yield return CoSlideIn(host, rightPortraitImage, 1, dist);
            }
        }

        SyncStoryPortraitIdleMotion();
        _entranceCo = null;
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

    IEnumerator CoSlideIn(RectTransform host, Image img, int dir, float dist)
    {
        Vector2 basePos = host.anchoredPosition;
        Color origColor = img.color;
        host.anchoredPosition = basePos + new Vector2(dir * dist, 0f);
        var c = img.color; c.a = 0f; img.color = c;
        float t = 0f;
        while (t < EntranceSlideDur)
        {
            if (_entranceSkip) { host.anchoredPosition = basePos; img.color = origColor; yield break; }
            t += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / EntranceSlideDur);
            host.anchoredPosition = basePos + new Vector2(dir * dist * (1f - k), 0f);
            var cc = img.color; cc.a = k; img.color = cc;
            yield return null;
        }
        host.anchoredPosition = basePos;
        img.color = origColor;
    }

    IEnumerator CoBoxEntrance()
    {
        if (dialogueBoxImage == null) yield break;
        var rt = dialogueBoxImage.rectTransform;
        Vector2 basePos = rt.anchoredPosition;
        Color origColor = dialogueBoxImage.color;
        float riseY = BoxEntranceRisePx;
        rt.anchoredPosition = basePos + new Vector2(0f, riseY);
        var c = dialogueBoxImage.color; c.a = 0f; dialogueBoxImage.color = c;
        float t = 0f;
        while (t < BoxEntranceDur)
        {
            if (_entranceSkip)
            {
                rt.anchoredPosition = basePos;
                var skipC = dialogueBoxImage.color; skipC.a = origColor.a; dialogueBoxImage.color = skipC;
                yield break;
            }
            t += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / BoxEntranceDur);
            rt.anchoredPosition = basePos + new Vector2(0f, riseY * (1f - k));
            var cc = dialogueBoxImage.color; cc.a = origColor.a * k; dialogueBoxImage.color = cc;
            yield return null;
        }
        rt.anchoredPosition = basePos;
        var fc = dialogueBoxImage.color; fc.a = origColor.a; dialogueBoxImage.color = fc;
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
