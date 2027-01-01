using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 执照提升特效（2026-12-11 主人口述）：考核通过后弹一次。
/// <para>预制体复用 LicencePopup 里主人摆好的「执照提升」节点（内含 Dim / icon1 / icon2 / 粒子），
/// 代码只做：取旧档 icon1、新档 icon2 塞图 → 粒子播一遍 → 播完自动销毁。不改预制体尺寸排版。</para>
/// <para>解耦：本类不反向引用 LicenceSystem 的调用方，只订阅 <see cref="LicenceSystem.Passed"/> 事件；
/// 触发点在 LicenceSystem.Pass 落盘后。考核战尚未接，事件在考核结算调用 Pass 时自然触发。</para>
/// <para>缺节点 / 缺图一律 LogError，不兜底。</para>
/// </summary>
public static class LicencePromotionUI
{
    const string PrefabPath = "Prefabs/UI/LicencePopup";
    const string FxNode = "执照提升";
    const string Icon1Path = "icon1";
    const string Icon2Path = "icon2";
    const float TailBuffer = 1.2f;   // 粒子播完后再留一点收尾时间

    static bool _subscribed;
    static GameObject _host;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Subscribe()
    {
        if (_subscribed) return;
        LicenceSystem.Passed += OnPassed;
        _subscribed = true;
    }

    static void OnPassed(int oldIdx, int newIdx) => Show(oldIdx, newIdx);

    /// <summary>播放一次升级特效（外部也可直接调，如调试/补播）。oldIdx=旧档下标，newIdx=新档下标。</summary>
    public static void Show(int oldIdx, int newIdx)
    {
        if (_host != null) UnityEngine.Object.Destroy(_host);   // 重入保护：连考只留最后一窗

        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError("[Licence] 提升特效找不到预制体 Resources/" + PrefabPath + "（不兜底）");
            return;
        }

        _host = UnityEngine.Object.Instantiate(prefab);
        _host.name = "LicencePromotion";
        // 【2026-12-15 修「晋级特效几乎看不到」】触发点 BattleManager.SettleLicenceExam 在 Pass() 里当场弹窗，
        // 紧接着 EndRunAndReturnToTown() 立即 ReturnToTown() 切场景；非 DDOL 实例会同帧被销毁。
        // 按项目 DDOL 弹窗口径挂常驻：sceneLoaded 时 UICanvasSetup.RefreshDdolCanvases 会重绑相机 + 根铺满。
        UnityEngine.Object.DontDestroyOnLoad(_host);
        // prefab 根 RT 是归一态 scale=0（编辑态收起）：实例化后必须展开，否则整窗不可见
        var hostRt = _host.transform as RectTransform;
        if (hostRt == null)
        {
            Debug.LogError("[Licence] 提升特效预制体根不是 RectTransform，不弹（不兜底）");
            Close();
            return;
        }
        hostRt.localScale = Vector3.one;
        hostRt.anchorMin = Vector2.zero;
        hostRt.anchorMax = Vector2.one;
        hostRt.sizeDelta = Vector2.zero;

        var canvas = _host.GetComponent<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("[Licence] 提升特效预制体根缺 Canvas，不弹（不兜底）");
            Close();
            return;
        }
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.LevelUpPopup, UICanvasSetup.ResolveUiCamera());

        var root = _host.transform;
        var panel = root.Find("Panel");
        var fx = panel != null ? panel.Find(FxNode) : null;
        if (panel == null || fx == null)
        {
            Debug.LogError("[Licence] 提升特效预制体缺 Panel/" + FxNode + "，不弹（不兜底）");
            Close();
            return;
        }

        // 只留特效节点：其余 Panel 子节点与根 Dim 全隐藏，避免两个黑幕叠加
        for (int i = 0; i < panel.childCount; i++)
        {
            var child = panel.GetChild(i);
            if (child != fx) child.gameObject.SetActive(false);
        }
        var rootDim = root.Find("Dim");
        if (rootDim != null) rootDim.gameObject.SetActive(false);
        fx.gameObject.SetActive(true);

        // 【2027-01-02 主人「顶部要加上恭喜提升执照什么的」】提升窗顶部补两行贺词（旧版只有徽章、没有文字）
        AddCongratsTitle(panel, LicenceDefs.Of(newIdx));

        var icon1 = fx.Find(Icon1Path) != null ? fx.Find(Icon1Path).GetComponent<Image>() : null;
        var icon2 = fx.Find(Icon2Path) != null ? fx.Find(Icon2Path).GetComponent<Image>() : null;
        if (icon1 == null || icon2 == null)
        {
            Debug.LogError("[Licence] 提升特效缺 icon1/icon2 的 Image，不弹（不兜底）");
            Close();
            return;
        }
        icon1.sprite = LicenceUI.SpriteOf("普通" + LicenceDefs.Of(oldIdx).Id);  // 旧档：普通版
        icon2.sprite = LicenceUI.SpriteOf("特效" + LicenceDefs.Of(newIdx).Id);  // 新档：发光版

        // 【2026-12-15 修】Animator 必须开：tisheng.anim 是 1.5s 的完整动画（m_Color.a 淡入淡出、
        // m_LocalScale 弹出、m_AnchoredPosition 位移、m_IsActive 显隐），controller 也有 tisheng 默认状态。
        // 旧代码注释「无状态机」并 enabled=false，结果只播粒子、两个徽章不换（icon1/icon2 显隐全靠动画关键帧）。
        // 控制器 guid 按项目口径走路径加载，不依赖 prefab 可能的断链引用。
        var animator = fx.GetComponent<Animator>();
        if (animator == null)
        {
            Debug.LogError("[Licence] 提升特效节点缺 Animator，图标切换动画不会播（不兜底）");
        }
        else
        {
            var ctrl = Resources.Load<RuntimeAnimatorController>("Effect/Ani/执照提升/zhizhaotisheng");
            if (ctrl != null)
            {
                animator.runtimeAnimatorController = ctrl;
                animator.Play("tisheng", 0, 0f);   // 从第一帧重播：重入时不吃上一轮残留状态
            }
            animator.enabled = true;
        }

        // 粒子播一遍：Stop(clear) → Play，避免 playOnAwake 在实例化时已播过导致「看不到」
        var systems = fx.GetComponentsInChildren<ParticleSystem>(true);
        float duration = 0f;
        for (int i = 0; i < systems.Length; i++)
        {
            var ps = systems[i];
            var main = ps.main;
            main.loop = false;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.Play();
            duration = Mathf.Max(duration, ps.main.duration + ps.main.startLifetime.constant);
        }

        // Dim 挂 Button：点一下可提前关（不新增节点，只加组件）
        var dimNode = fx.Find("Dim");
        if (dimNode != null)
        {
            var btn = dimNode.GetComponent<Button>();
            if (btn == null) btn = dimNode.gameObject.AddComponent<Button>();
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => Close());   // Close 带可选参数，方法组无法转 UnityAction，必须包一层
        }

        var driver = _host.AddComponent<LicencePromotionMotion>();
        driver.Play(Mathf.Clamp(duration + TailBuffer, 1.5f, 8f), _host);
    }

    /// <summary>提升特效顶部贺词：主标题「恭喜提升执照！」+ 副标题「晋升为 X 级冒险者」（照 Z 序画在最上层）。</summary>
    static void AddCongratsTitle(Transform panel, LicenceDefs.Exam exam)
    {
        var font = GameFonts.GetChinese();
        if (font == null) Debug.LogError("[Licence] 提升贺词取不到中文字体（不兜底）");
        AddTitleLine(panel, "CongratsTitle", "恭喜提升执照！", 58, 430f, new Color(1f, 0.95f, 0.68f, 1f), font);
        if (!string.IsNullOrEmpty(exam.Full))
            AddTitleLine(panel, "CongratsSub", "晋升为 " + exam.Full, 40, 356f, Color.white, font);
    }

    static void AddTitleLine(Transform panel, string nodeName, string text, int fontSize, float y, Color color, Font font)
    {
        var go = new GameObject(nodeName, typeof(RectTransform));
        go.layer = panel.gameObject.layer;
        go.transform.SetParent(panel, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, y);
        rt.sizeDelta = new Vector2(660f, 80f);
        var t = go.AddComponent<Text>();
        t.font = font;
        t.fontSize = fontSize;
        t.fontStyle = FontStyle.Bold;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = color;
        t.text = text;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        var outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(0.22f, 0.10f, 0.30f, 1f);
        outline.effectDistance = new Vector2(3f, -3f);
    }

    /// <summary>关特效窗。<paramref name="owner"/> 非空时只关「自己那一窗」——重入时旧实例的驱动
    /// 可能比新实例先到期，不能让它把刚弹出来的新窗一起关掉。</summary>
    public static void Close(GameObject owner = null)
    {
        if (_host == null) return;
        if (owner != null && owner != _host) return;
        UnityEngine.Object.Destroy(_host);
        _host = null;
    }

    /// <summary>【清档硬规则】进程级静态状态复位：收掉在播的提升窗。</summary>
    public static void ResetForNewGame() => Close();
}

/// <summary>提升特效一次性驱动：按 unscaledDeltaTime 计时，播完销毁；挂在特效实例上随窗销毁。</summary>
class LicencePromotionMotion : MonoBehaviour
{
    float _life;
    bool _running;
    GameObject _owner;

    public void Play(float seconds, GameObject owner)
    {
        _life = Mathf.Max(0.1f, seconds);
        _running = true;
        _owner = owner;
    }

    void Update()
    {
        if (!_running) return;
        _life -= Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        if (_life <= 0f)
        {
            _running = false;
            LicencePromotionUI.Close(_owner);   // 只关自己那一窗，不误杀重入后的新窗
        }
    }
}
