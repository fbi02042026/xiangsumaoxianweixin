using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Boot 入口：初始化持久对象与存档；微信小游戏（含编辑器，因编辑器同样带 UNITY_WECHATMINIGAME 宏）点开即玩，
/// 直接进引导战/城镇；其它平台仍走 工作室 Logo → 健康忠告 → 登录动画 → 登录界面。
/// 流程：Boot → Town(主界面) → 冒险 → Battle。
/// </summary>
public class BootManager : MonoBehaviour
{
    const string LoginPrefabPath = ContentPaths.Prefab.Login;

    [Header("加载延迟")]
    public float loadDelay = 0.3f;

    LoginUI _login;
    bool _enteringTown;

    void Awake()
    {
        if (!GameSceneGate.IsBoot) return;

        Application.runInBackground = true;
        GamePerf.ApplyStartup();
        PersistentUiCamera.Ensure();
        EnsureCamera();
        ShowBootVeil();

        GameObject persistentRoot = GameObject.Find("PersistentRoot");
        if (persistentRoot == null)
        {
            persistentRoot = new GameObject("PersistentRoot");
            DontDestroyOnLoad(persistentRoot);

            persistentRoot.AddComponent<SaveSystem>();
            persistentRoot.AddComponent<ConfigManager>();
            persistentRoot.AddComponent<GameSceneManager>();

            GamePerf.Log("[Boot] PersistentRoot 已创建（跨场景保留）");
        }
        if (persistentRoot.GetComponent<StoryDirector>() == null)
            persistentRoot.AddComponent<StoryDirector>();
        if (persistentRoot.GetComponent<TutorialDirector>() == null)
            persistentRoot.AddComponent<TutorialDirector>();

        EnsureEventSystem();
        SpotlightBuild.ApplyRuntimeGuards();
    }

    void Start()
    {
        WeChatMiniGameConfig.EnsureDesignResolution();
        Analytics.Init(); // 埋点：会话开始（内部记 session_start）
        if (!GameSceneGate.IsBoot) return;

#if UNITY_WECHATMINIGAME
        // 【2026-12-25 主人拍板】微信小游戏端点开即玩：不播厂标、健康忠告、登录视频、登录界面，
        // Boot 加载完直接进游戏（EnterTown → 新档 Loading → 引导关黑幕「暮影森林/试炼场」→ 引导战；老档 → Loading → 城镇）。
        // 【2026-12-25 14:12 主人补拍板「编辑器也跳过登录」】去掉 !UNITY_EDITOR：
        // ProjectSettings.asset 的 scriptingDefineSymbols 已给 WeixinMiniGame 定义 UNITY_WECHATMINIGAME，
        // 编辑器同样带该宏，故编辑器 Play 也直接进游戏；其它平台仍走 #else 完整启动链可测。
        // AdKillSwitch 原在 LoginUI.OnEnable 启动（幂等），跳过登录后在此补上；黑幕在 Loading 拉起的同一帧撤掉。
        GamePerf.Log("[Boot] 微信小游戏（含编辑器）：跳过厂标/健康忠告/登录视频/登录界面，直接进入游戏");
        AdKillSwitch.EnsureStarted();
        HideBootVeil();
        EnterTown();
#else
        LoginIntroSplash.Prewarm(); // 黑屏优化：厂标+健康忠告展示期间后台 Prepare 登录视频，点掉忠告即刻出画面
        StudioLogoSplash.Present(() =>
            HealthNoticeUI.Present(() =>
                LoginIntroSplash.Present(ShowLogin)));
#endif
    }

    static GameObject _bootVeil;

    static void ShowBootVeil()
    {
        if (_bootVeil != null) return;
        _bootVeil = new GameObject("BootVeil");
        DontDestroyOnLoad(_bootVeil);
        var canvas = _bootVeil.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.StoryDialogue, UICanvasSetup.ResolveUiCamera());
        var imgGo = new GameObject("Black", typeof(RectTransform), typeof(Image));
        imgGo.transform.SetParent(_bootVeil.transform, false);
        var rt = imgGo.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        // 保留纯黑依据：引擎启动到健康忠告之间的 Boot 黑幕，最早一帧，底下无任何 UI。
        imgGo.GetComponent<Image>().color = Color.black;
    }

    static void HideBootVeil()
    {
        if (_bootVeil != null)
        {
            Destroy(_bootVeil);
            _bootVeil = null;
        }
    }

    /// <summary>忠告 UI 就绪后撤掉启动黑幕（避免 Start 里过早销毁造成闪屏）。</summary>
    public static void ReleaseBootVeil() => HideBootVeil();

    void ShowLogin()
    {
        if (_login != null) return;

        GameObject prefab = Resources.Load<GameObject>(LoginPrefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[Boot] 未找到登录预制体 Resources/{LoginPrefabPath}，直接进 Town");
            EnterTown();
            return;
        }

        GameObject go = Instantiate(prefab);
        go.name = "LoginUI";
        UICanvasSetup.ApplyOn(go, UICanvasSetup.ResolveUiCamera());

        _login = go.GetComponent<LoginUI>();
        if (_login == null)
            _login = go.AddComponent<LoginUI>();

        _login.BindEnterTown(EnterTown);
        GameFonts.ApplyToHierarchy(go.transform);
        HideBootVeil();
        GamePerf.Log("[Boot] 已显示登录界面");
    }

    public void EnterTown()
    {
        if (_enteringTown) return;
        _enteringTown = true;
        GamePerf.Log("[Boot] 登录完成 → 进入主界面 Town");
        // 【2026-10-25 主人拍板「动效每次登录出现一次」】登录重置主界面入场动效标记：
        // 本次登录进主界面播一轮；之后战斗回城等再进 Town 场景不重播。唯一重置出口在这。
        TownEntranceMotion.ResetForLogin();
        TutorialDirector.PrewarmOpeningIntro(); // 黑屏优化：进城镇 Loading 期间后台 Prepare 首次片头

        if (_login != null)
        {
            Destroy(_login.gameObject);
            _login = null;
        }

        // 【2026-12-13 主人拍板·方案A「一进游戏就是战斗」】新档（未起名 + 未打引导战 + 未完成引导）
        // 直接从 Boot 进引导战，跳过 Town：少一段 Loading、不让玩家先看空城镇。
        // 老档/已打过的档照旧进 Town（进城后走 TownAfterBattleRoutine / 正常主页）。
        if (!StoryProgress.TutorialDone && !StoryProgress.TutorialBattleCleared && !StoryProgress.HasPlayerName())
        {
            GamePerf.Log("[Boot] 新档 → 直接进引导战（跳过 Town）");
            AdventureUI.StartFirstTutorialBattleDirect();
            return;
        }

        if (GameSceneManager.Instance != null)
            GameSceneManager.Instance.GoMainHub();
        else
            UnityEngine.SceneManagement.SceneManager.LoadScene("Town");
    }

    static void EnsureCamera()
    {
        if (Camera.main != null) return;
        var camGo = new GameObject("Main Camera");
        var cam = camGo.AddComponent<Camera>();
        camGo.tag = "MainCamera";
        cam.orthographic = true;
        cam.orthographicSize = 5.4f;
        cam.backgroundColor = new Color(0.12f, 0.14f, 0.2f);
        if (camGo.GetComponent<AudioListener>() == null)
            camGo.AddComponent<AudioListener>();
    }

    static void EnsureEventSystem()
    {
        if (EventSystem.current != null) return;
        var es = new GameObject("EventSystem");
        es.AddComponent<EventSystem>();
        es.AddComponent<StandaloneInputModule>();
    }
}
