using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// 世界地图弹窗 —— 地图拖拽 / 双指缩放（纯位移拆出，无逻辑改动）
public partial class WorldMapPopup
{
    // ============================================================
    // 地图拖拽 / 缩放实现
    // ============================================================

    bool IsRecentPan()
    {
        return Time.realtimeSinceStartup - _lastPanTime < PanClickSuppressSeconds;
    }

    void Update()
    {
        if (_entering || _mapContent == null) return;
        if (Input.touchCount >= 2) HandlePinch();
        else if (Input.touchCount == 1) HandleSingleTouch();
        else HandleMouse();
    }

    void HandleSingleTouch()
    {
        var t = Input.GetTouch(0);
        if (t.phase == TouchPhase.Began)
        {
            _panLast = t.position;
            _panLastValid = true;
            _panMoved = 0f;
            return;
        }
        if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
        {
            _panLastValid = false;
            return;
        }
        // Moved / Stationary：捏合切回单指时 _panLastValid 为 false，先重新定位避免跳变
        if (!_panLastValid)
        {
            _panLast = t.position;
            _panLastValid = true;
            return;
        }
        var delta = (Vector2)t.position - _panLast;
        _panLast = t.position;
        FeedPanDelta(delta);
    }

    void HandleMouse()
    {
        // 编辑器/PC 用滚轮缩放，以鼠标位置为中心
        float wheel = Input.mouseScrollDelta.y;
        if (!Mathf.Approximately(wheel, 0f))
            ZoomBy(1f + wheel * 0.15f, Input.mousePosition);

        if (Input.GetMouseButtonDown(0))
        {
            _panLast = Input.mousePosition;
            _panLastValid = true;
            _panMoved = 0f;
        }
        else if (Input.GetMouseButton(0) && _panLastValid)
        {
            var delta = (Vector2)Input.mousePosition - _panLast;
            _panLast = Input.mousePosition;
            FeedPanDelta(delta);
        }
        else if (Input.GetMouseButtonUp(0))
        {
            _panLastValid = false;
        }
    }

    void HandlePinch()
    {
        var t0 = Input.GetTouch(0);
        var t1 = Input.GetTouch(1);
        float dist = Vector2.Distance(t0.position, t1.position);
        Vector2 mid = (t0.position + t1.position) * 0.5f;
        bool begin = !_pinchActive || t0.phase == TouchPhase.Began || t1.phase == TouchPhase.Began;
        if (begin)
        {
            _pinchActive = true;
            _pinchPrevDist = dist;
            _pinchPrevMid = mid;
            _panLastValid = false; // 切回单指时重新定位，避免跳变
            return;
        }
        if (dist > 1f && _pinchPrevDist > 1f)
            ZoomBy(dist / _pinchPrevDist, mid);
        var midDelta = mid - _pinchPrevMid;
        if (midDelta.sqrMagnitude > 0f)
        {
            _lastPanTime = Time.realtimeSinceStartup;
            PanByScreenDelta(midDelta);
        }
        _pinchPrevDist = dist;
        _pinchPrevMid = mid;
    }

    void FeedPanDelta(Vector2 screenDelta)
    {
        if (screenDelta.sqrMagnitude <= 0f) return;
        _panMoved += screenDelta.magnitude;
        if (_panMoved < PanStartPixels) return; // 点击抖动不拖图
        _lastPanTime = Time.realtimeSinceStartup;
        PanByScreenDelta(screenDelta);
    }

    void ZoomBy(float factor, Vector2 screenPivot)
    {
        float target = Mathf.Clamp(_mapZoom * factor, mapMinZoom, mapMaxZoom);
        if (Mathf.Approximately(target, _mapZoom)) return;
        float k = target / _mapZoom;

        var rootRt = transform as RectTransform;
        if (!RectTransformUtility.ScreenPointToWorldPointInRectangle(rootRt, screenPivot, GetPopupCamera(), out var pivotWorld))
            return;
        // 以手指/滚轮位置为锚点缩放：让锚点压住的地图点保持不动
        Vector3 deltaWorld = (pivotWorld - _mapContent.position) * (1f - k);
        deltaWorld.z = 0f;
        _mapContent.anchoredPosition += (Vector2)rootRt.InverseTransformVector(deltaWorld);
        _mapContent.localScale = Vector3.one * target;
        _mapZoom = target;
        ClampMapOffset();
    }

    void PanByScreenDelta(Vector2 screenDelta)
    {
        var rootRt = transform as RectTransform;
        var cam = GetPopupCamera();
        if (!RectTransformUtility.ScreenPointToWorldPointInRectangle(rootRt, Vector2.zero, cam, out var w0)) return;
        if (!RectTransformUtility.ScreenPointToWorldPointInRectangle(rootRt, screenDelta, cam, out var w1)) return;
        Vector3 deltaWorld = w1 - w0;
        deltaWorld.z = 0f;
        _mapContent.anchoredPosition += (Vector2)rootRt.InverseTransformVector(deltaWorld);
        ClampMapOffset();
    }

    void ClampMapOffset()
    {
        var max = CalcMaxPanOffset();
        var p = _mapContent.anchoredPosition;
        p.x = Mathf.Clamp(p.x, -max.x, max.x);
        p.y = Mathf.Clamp(p.y, -max.y, max.y);
        _mapContent.anchoredPosition = p;
    }

    /// <summary>
    /// 允许的平移范围：地图出画余量的一半，外加保底小幅余量（不缩放也能上下左右挪一点），
    /// 拖多了边缘会露出底图，属正常效果。
    /// </summary>
    Vector2 CalcMaxPanOffset()
    {
        var rootRt = transform as RectTransform;
        Vector2 view = rootRt.rect.size;
        float baseSlack = 40f * _mapZoom; // 保底小幅拖动余量
        if (mapBackground == null)
            return new Vector2(baseSlack, baseSlack);
        var bgRt = mapBackground.transform as RectTransform;
        float allowX = (bgRt.rect.size.x * _mapZoom - view.x) * 0.5f;
        float allowY = (bgRt.rect.size.y * _mapZoom - view.y) * 0.5f;
        return new Vector2(Mathf.Max(allowX, baseSlack), Mathf.Max(allowY, baseSlack));
    }

    Camera GetPopupCamera()
    {
        var canvas = GetComponent<Canvas>();
        if (canvas == null) canvas = GetComponentInChildren<Canvas>(true);
        return canvas != null ? canvas.worldCamera : null;
    }
}
