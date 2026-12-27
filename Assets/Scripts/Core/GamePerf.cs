using UnityEngine;

/// <summary>
/// 小游戏性能开关：默认关日志、60FPS、低开销渲染。
/// </summary>
public static class GamePerf
{
    /// <summary>开发时改为 true 才打详细日志</summary>
    public static bool VerboseLog = false;

    /// <summary>
    /// 【2026-12-27 主人反馈「操作有点顿、推摇杆要卡一下才移动」】30 → 60：
    /// 30fps 下单帧 33.3ms，触控采样 + 摇杆起手要 2~3 帧（≈66~100ms）才看到位移；60fps 减半到 ~33~50ms。
    /// </summary>
    const int TargetFrameRate = 60;

    public static void ApplyStartup()
    {
        Application.targetFrameRate = TargetFrameRate;
        QualitySettings.vSyncCount = 0;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        // 不改阴影/AA，避免影响现有渲染管线导致角色/怪物看不见
    }

    public static void Log(string msg)
    {
        if (VerboseLog) Debug.Log(msg);
    }

    public static void LogWarning(string msg)
    {
        if (VerboseLog) Debug.LogWarning(msg);
    }
}
