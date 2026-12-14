using UnityEngine;

/// <summary>
/// 挂在 BattleUI：Game 视图切分辨率时重算适配，避免只在启动时算一次。
/// </summary>
public class ViewportFitDriver : MonoBehaviour
{
    int _lastW;
    int _lastH;
    /// <summary>
    /// 【2026-12-14】切分辨率后要连续补算的帧数。
    /// 只算一帧不够：Screen 尺寸变的当帧 CanvasScaler 还没把新尺寸应用到 RectTransform，
    /// 此时量 map 抬升量会拿到中间态（实测 1080×2340→1920 往返后 map 停在 279 没回到 419）。
    /// 连补几帧 → 布局稳定那一帧必然算对；ApplyNow 本身幂等，多跑几帧无副作用。
    /// </summary>
    int _pendingFrames;

    void OnEnable()
    {
        _lastW = Screen.width;
        _lastH = Screen.height;
        _pendingFrames = 2;
        ApplyNow();
    }

    void LateUpdate()
    {
        if (Screen.width != _lastW || Screen.height != _lastH)
        {
            _lastW = Screen.width;
            _lastH = Screen.height;
            _pendingFrames = 3;
        }
        if (_pendingFrames <= 0) return;
        _pendingFrames--;
        ApplyNow();
    }

    void ApplyNow()
    {
        Camera cam = Camera.main;
        Canvas root = GetComponentInParent<Canvas>();
        if (root == null) root = GetComponent<Canvas>();
        BattleViewportFit.Apply(cam, root);
        // 【2026-12-14】map「抬到背包面板上方」的量随屏高变（1080×1920 是 164，1080×2340 只有 24），
        // 而 map 位置的唯一出口在入场面板里，这里必须喊它重算一次 —— 否则切分辨率后 map 会停在旧抬升量上，
        // 高屏上被抬过头 140px。面板不存在 / 正在播入场归位动画时它自己会跳过，不会插队。
        BattleEntryDraftPanel.RefreshMapPlacement();
    }
}
