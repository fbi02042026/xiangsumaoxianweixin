using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 全局设置弹窗宿主场景。同一套预制体，按宿主显隐底部按钮。
/// </summary>
public enum SettingsHost
{
    /// <summary>按当前场景自动推断（战斗 / 登录 / 城镇）。</summary>
    Auto = 0,
    Login = 1,
    Town = 2,
    Battle = 3,
}

/// <summary>
/// 可扩展开关行 ID。V1.0 只启用 MasterAudio；日后拆音乐/音效、天气特效时往这里加，不必改布局代码。
/// </summary>
public enum SettingsToggleId
{
    MasterAudio = 0,
    Music = 1,
    Sfx = 2,
    WeatherFx = 3,
    MercSkillAuto = 4,
}

/// <summary>
/// 登录 / 城镇 / 战斗共用设置弹窗。
/// 预制体：Resources/Prefabs/UI/SettingsPopup；缺失时运行时搭一份同结构。
/// 策划口径：音乐/音效分控且全局持久；战斗显「撤离 / 取消」；登录与城镇显「确定」。
/// 佣兵技能强制自动释放，不再提供设置开关。
/// GDD 远期：天气特效开关 —— 用 ToggleList 扩展，勿再各场景各搓一套。
/// </summary>
public class SettingsPopupUI : MonoBehaviour
{
    public const string PrefabPath = "Prefabs/UI/SettingsPopup";

    public static SettingsPopupUI Instance { get; private set; }

    [Header("绑定（预制体按名字也可自动找）")]
    public GameObject root;
    public Button closeButton;
    public Button audioToggleButton;
    public Text audioToggleLabel;
    public Button evacuateButton;
    public Button primaryButton;
    public Button confirmButton;
    public Button clearDataButton;
    /// <summary>【2026-12-25】设置弹窗底部「用户协议和隐私政策」链接（点击打开 AgreementPopupUI）。</summary>
    public Button agreementLinkButton;
    public Text primaryLabel;
    public Transform toggleList;

    [Tooltip("预留：日后「音乐」「音效」「天气」等行挂在这里，运行时按启用表显隐")]
    public List<SettingsToggleRow> extraToggleRows = new List<SettingsToggleRow>();

    SettingsHost _host = SettingsHost.Auto;
    float _prevTimeScale = 1f;

    public bool IsOpen => root != null && root.activeSelf;

    /// <summary>
    /// 设置弹窗是否开着（供引导计时判断的单一出口：弹窗盖着时不要弹/不要计软引导）。
    /// 2026-11-01 主人：点设置弹出的时候不要出现抽奖提示。
    /// </summary>
    public static bool IsBlockingSoftGuide => Instance != null && Instance.IsOpen;
    public Button EvacuateButton => evacuateButton;
    public SettingsHost CurrentHost => ResolveHost(_host);

    [Serializable]
    public class SettingsToggleRow
    {
        public SettingsToggleId id;
        public GameObject root;
        public Button toggleButton;
        public Text stateLabel;
    }

    public static SettingsPopupUI Ensure()
    {
        if (Instance != null)
        {
            Instance.PrepareVisible();
            return Instance;
        }

        var prefab = Resources.Load<GameObject>(PrefabPath);
        GameObject go;
        if (prefab != null)
        {
            go = Instantiate(prefab);
            go.name = "SettingsPopup";
        }
        else
        {
            Debug.LogWarning($"[SettingsPopup] 未找到预制体 {PrefabPath}，改用代码搭建。请跑 Tools/UI/生成设置弹窗预制体");
            go = new GameObject("SettingsPopup");
            var ui = go.AddComponent<SettingsPopupUI>();
            ui.BuildFallbackHierarchy();
            DontDestroyOnLoad(go);
            return ui;
        }

        DontDestroyOnLoad(go);
        var panel = go.GetComponent<SettingsPopupUI>();
        if (panel == null) panel = go.AddComponent<SettingsPopupUI>();
        panel.PrepareVisible();
        return panel;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        PrepareVisible();
        Wire();
        if (root != null) root.SetActive(false);
    }

    /// <summary>预制体根 scale 可能为 0，不修复则弹窗永远不可见。</summary>
    public void PrepareVisible()
    {
        if (transform.localScale == Vector3.zero)
            transform.localScale = Vector3.one;
        Bind();
        var canvas = GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.RefreshPopup(canvas, ResolvePopupSort(CurrentHost));
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        WeChatGameClub.Hide();   // 【2026-11-27】弹窗销毁时收掉原生游戏圈按钮，防残留在画面上
    }

    public static void Toggle(SettingsHost host = SettingsHost.Auto)
    {
        var p = Ensure();
        if (p.IsOpen) p.Close();
        else p.Open(host);
    }

    public void Open(SettingsHost host = SettingsHost.Auto)
    {
        PrepareVisible();
        Wire();
        _host = host;
        _prevTimeScale = Time.timeScale;
        bool battle = CurrentHost == SettingsHost.Battle;
        if (battle) Time.timeScale = 0f;

        // 弹窗盖上时收掉软引导提示（如「点这里抽一次奖」）—— 盖着还晃着只会误导（2026-11-01 主人）。
        TutorialHintUI.Instance?.HideSoft();

        if (root == null) BuildFallbackHierarchy();
        var canvas = GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.RefreshPopup(canvas, ResolvePopupSort(CurrentHost));
        root.SetActive(true);
        root.transform.SetAsLastSibling();
        transform.SetAsLastSibling();
        UiPopupIntro.Play(gameObject);

        RefreshToggles();
        RefreshHostChrome();
        GameFonts.ApplyToHierarchy(transform);

        // 【2026-12-28 恢复游戏圈入口·流量主条件二】仅城镇/登录设置弹出，战斗设置不弹。
        // 弹窗激活当帧 Canvas 布局未跑完，下一帧再换算原生按钮坐标（WeChatGameClub.ShowAt 口径）。
        if (!battle && WeChatGameClub.Available)
            StartCoroutine(ShowGameClubNextFrame());
        else
            WeChatGameClub.Hide();

        // #region agent log
        DebugAgentLog.Log("H11", "SettingsPopupUI.Open", "settings_open",
            $"{{\"host\":\"{CurrentHost}\",\"sort\":{ResolvePopupSort(CurrentHost)},\"rootActive\":{(root != null && root.activeSelf ? "true" : "false")}}}");
        // #endregion
    }

    System.Collections.IEnumerator ShowGameClubNextFrame()
    {
        yield return null;
        if (!IsOpen) yield break;   // 这一帧内被关掉就别再建按钮
        WeChatGameClub.ShowAt(EnsureGameClubAnchor());
    }

    /// <summary>
    /// 游戏圈原生按钮的坐标锚点：纯 RectTransform、无任何 Graphic，挂在 Panel 下（不参与 CollectExtraRows）。
    /// 【2026-12-29 修】原来挂在 ToggleList 下 y=-447，换算到 Panel 空间是 -214~-262，
    /// 正好压在「取消 / 确定」键（Panel 空间 -299~-191）上；现改挂 Panel 底边，
    /// 落在「删除数据」键正上方（音效行底 -28 与删除数据顶 -84 之间），只放文字、不压任何按钮。
    /// </summary>
    RectTransform EnsureGameClubAnchor()
    {
        var panel = FindDeep(transform, "Panel") as RectTransform;
        if (panel == null) return null;

        var rt = FindDeep(transform, "GameClubAnchor") as RectTransform;
        if (rt == null)
        {
            var go = new GameObject("GameClubAnchor", typeof(RectTransform));
            go.transform.SetParent(panel, false);
            rt = go.GetComponent<RectTransform>();
        }
        else if (rt.parent != panel)
        {
            rt.SetParent(panel, false);
        }

        // Panel 运行时高 720（底边 y=-360）。「删除数据」键中心 y=-360+222=-138、高 108，
        // 顶边在 -84；音效行底边在 -28。40px 高的纯文字锚点落在 -36~-76，
        // 上下各留 8px 空隙，x=0 水平居中。
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, 324f);
        rt.sizeDelta = new Vector2(240f, 40f);
        return rt;
    }

    static int ResolvePopupSort(SettingsHost host)
    {
        return ResolveHost(host) == SettingsHost.Battle
            ? GameConfig.UiSort.BattleEvacuate
            : GameConfig.UiSort.TownPopup;
    }

    public void Close()
    {
        if (root != null) root.SetActive(false);
        WeChatGameClub.Hide();   // 【2026-11-27】弹窗关闭即收掉原生游戏圈按钮（原生按钮不随 Unity 隐藏）
        Time.timeScale = _prevTimeScale > 0.01f ? _prevTimeScale : 1f;
    }

    static SettingsHost ResolveHost(SettingsHost host)
    {
        if (host != SettingsHost.Auto) return host;
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        if (scene == GameSceneManager.BATTLE_SCENE) return SettingsHost.Battle;
        if (scene == GameSceneManager.BOOT_SCENE || scene == "Login")
            return SettingsHost.Login;
        return SettingsHost.Town;
    }

    /// <summary>当前是否战斗场景（兼容旧调用）。</summary>
    public static bool IsInBattleScene() => ResolveHost(SettingsHost.Auto) == SettingsHost.Battle;

    void RefreshHostChrome()
    {
        var host = CurrentHost;
        bool battle = host == SettingsHost.Battle;

        if (!battle)
            Time.timeScale = _prevTimeScale > 0.01f ? _prevTimeScale : 1f;

        if (confirmButton != null)
            confirmButton.gameObject.SetActive(!battle);
        if (evacuateButton != null)
            evacuateButton.gameObject.SetActive(battle);
        if (primaryButton != null)
            primaryButton.gameObject.SetActive(battle);
        // 清除数据：只在登录 / 城镇设置里出，战斗设置不放（主人 2026-10-19 口径）
        if (clearDataButton != null)
            clearDataButton.gameObject.SetActive(!battle);
        // 2026-12-20 撤掉的是旧「玩家社区」行（GameClubRow，预制体已无此节点）；
        // 2026-12-28 为流量主条件二改用运行时锚点 GameClubAnchor 承载官方原生按钮，故此处不再强制隐藏。

        ApplyPanelAndButtonLayout();
        ApplyExtraToggleVisibility();
    }

    const float PanelWidth = 560f;
    const float PanelHeight = 720f;
    /// <summary>不再抬高按钮，沿用预制体锚点 Y。</summary>
    const float ButtonLiftY = 0f;

    void ApplyPanelAndButtonLayout()
    {
        var panel = FindDeep(transform, "Panel") as RectTransform;
        if (panel != null)
            panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);

        // ButtonLiftY=0：不覆盖预制体按钮位置（避免撤离/取消偏高）
        if (ButtonLiftY > 0.01f)
        {
            LiftButton(confirmButton, 172f + ButtonLiftY);
            LiftButton(evacuateButton, 223f + ButtonLiftY);
            LiftButton(primaryButton, 115f + ButtonLiftY);
        }
    }

    static void LiftButton(Button btn, float y)
    {
        if (btn == null) return;
        var rt = btn.GetComponent<RectTransform>();
        if (rt == null) return;
        var p = rt.anchoredPosition;
        rt.anchoredPosition = new Vector2(p.x, y);
    }

    void ApplyExtraToggleVisibility()
    {
        bool battle = CurrentHost == SettingsHost.Battle;
        if (extraToggleRows != null)
        {
            for (int i = 0; i < extraToggleRows.Count; i++)
            {
                var row = extraToggleRows[i];
                if (row == null || row.root == null) continue;
                bool on = IsToggleEnabledInBuild(row.id);
                row.root.SetActive(on);
            }
        }

        SetNamedActive("CombatSectionHeader", false);
        SetNamedActive("CombatDivider", false);
        SetNamedActive("MercSkillAutoRow", false);
        SetNamedActive("OtherSectionHeader", battle);
        SetNamedActive("OtherDivider", battle);
        SetSectionHeaderActiveByText("战斗设置", false);
        SetSectionHeaderActiveByText("其他设置", battle);
    }

    void SetNamedActive(string name, bool on)
    {
        var t = FindDeep(transform, name);
        if (t != null) t.gameObject.SetActive(on);
    }

    void SetSectionHeaderActiveByText(string label, bool on)
    {
        if (toggleList == null) return;
        for (int i = 0; i < toggleList.childCount; i++)
        {
            var child = toggleList.GetChild(i);
            if (child == null) continue;
            var texts = child.GetComponentsInChildren<Text>(true);
            for (int t = 0; t < texts.Length; t++)
            {
                if (texts[t] != null && texts[t].text == label)
                {
                    child.gameObject.SetActive(on);
                    break;
                }
            }
        }
    }

    /// <summary>V1.0：音乐/音效；佣兵自动技能已强制开启并隐藏设置项。</summary>
    public static bool IsToggleEnabledInBuild(SettingsToggleId id)
    {
        switch (id)
        {
            case SettingsToggleId.MasterAudio: return false;
            case SettingsToggleId.Music: return true;
            case SettingsToggleId.Sfx: return true;
            case SettingsToggleId.WeatherFx: return false;
            case SettingsToggleId.MercSkillAuto: return false; // 佣兵技能强制自动，不再出设置项
            default: return false;
        }
    }

    void OnEvacuate()
    {
        // 【引导局】禁手动撤离（收尾由 TriggerTutorialEvacuateWithSettlement 自动走）。
        // 关卡图右上角暂停按钮等其它入口最终都汇到这一处，统一在这里拦。
        if (BattleManager.Instance != null && BattleManager.Instance.IsTutorialRun) return;
        // 2026-11-08 主人拍板：撤离先二次确认，取消回设置弹窗继续战斗。
        if (root != null) root.SetActive(false);
        EvacuateConfirmPopupUI.Show(ConfirmEvacuate, OnEvacuateCancelled);
    }

    void OnEvacuateCancelled()
    {
        Time.timeScale = 1f;
        if (root != null) root.SetActive(true);
    }

    void ConfirmEvacuate()
    {
        DoEvacuate();
    }

    void DoEvacuate()
    {
        // #region agent log
        DebugAgentLog.Log("H11", "SettingsPopupUI.DoEvacuate", "evacuate_clicked",
            $"{{\"tutorialRun\":{(BattleManager.Instance != null && BattleManager.Instance.IsTutorialRun ? "true" : "false")},\"waitingEvac\":{(TutorialDirector.Instance != null && TutorialDirector.Instance.WaitingEvacuate ? "true" : "false")}}}");
        // #endregion
        Time.timeScale = 1f;
        if (root != null) root.SetActive(false);
        // 【2026-10-17】撤离也可能从关卡图右上角暂停按钮发起：
        // 先把关卡图收掉（恢复战斗 HUD / timeScale），否则结算界面底下还压着一层关卡图。
        BattleStageMapUI.Instance?.Hide();
        var tutorial = TutorialDirector.Instance;
        if (tutorial != null && tutorial.WaitingEvacuate)
            tutorial.WaitingEvacuate = false;
        bool tutorialEvacuate = BattleManager.Instance != null && BattleManager.Instance.IsTutorialRun;
        if (!tutorialEvacuate)
            TownHubController.PendingOpenAdventure = true;
        BattleManager.Instance?.TriggerEvacuation();
    }

    /// <summary>「清除数据」按钮：预制体没有就挂在 Panel 底部（确定键下方），
    /// 样式复用撤离键红色底图，暗示危险操作。二次 Bind 走 FindButton 命中已有节点，不重复建。</summary>
    Button EnsureClearDataButton()
    {
        var panel = FindDeep(transform, "Panel") as RectTransform;
        if (panel == null) return null;
        return CreateActionButton(panel, "ClearDataButton", "清除数据", "撤离",
            new Vector2(0.5f, 0f), new Vector2(0f, 32f), new Vector2(500f, 64f),
            new Color(0.55f, 0.18f, 0.16f, 1f));
    }

    /// <summary>
    /// 【2026-12-25 主人拍板】设置弹窗底部加一行「用户协议和隐私政策」，点一下打开游戏内协议弹窗。
    /// 文字颜色/描边与登录页《用户协议》《隐私政策》按钮一致（浅绿 0.662,1,0.451,1 + 黑描边 0.5 / 2,-1）。
    /// 运行时补节点（幂等，二次 Bind 走 FindButton 命中已有节点）；挂在 Panel 底部、确定/取消键下方。
    /// </summary>
    Button EnsureAgreementLink()
    {
        var panel = FindDeep(transform, "Panel") as RectTransform;
        if (panel == null) return null;

        var host = new GameObject("AgreementLink", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        host.transform.SetParent(panel, false);
        var rt = host.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        // 确定/取消键底边距 Panel 底 61（键中心 y=115、高 108）；这行字放 14~48，留 13 空隙不压键
        rt.anchoredPosition = new Vector2(0f, 14f);
        rt.sizeDelta = new Vector2(500f, 34f);

        var hit = host.GetComponent<Image>();
        hit.color = new Color(0f, 0f, 0f, 0f);   // 透明热区（同登录页协议按钮：Image alpha 0 + Button）
        hit.raycastTarget = true;

        var btn = host.AddComponent<Button>();
        btn.targetGraphic = hit;
        btn.transition = Selectable.Transition.ColorTint;

        var label = CreateText(host.transform, "Text", "用户协议和隐私政策", 22, TextAnchor.MiddleCenter);
        label.color = new Color(0.66166735f, 1f, 0.45098042f, 1f);   // 与登录页《用户协议》文字同色
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        var outline = label.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.5f);
        outline.effectDistance = new Vector2(2f, -1f);
        Stretch(label.rectTransform);
        return btn;
    }

    void OpenAgreement()
    {
        AgreementPopupUI.Open();
    }

    void OnClearDataClicked()
    {
        StaminaConfirmPopup.Show("清除数据",
            "清除数据将删除本地存档，\n游戏将从新档重新开始，\n是否同意？",
            "同意", OnClearDataConfirmed);
    }

    void OnClearDataConfirmed()
    {
        // #region agent log
        DebugAgentLog.Log("H11", "SettingsPopupUI.OnClearDataConfirmed", "clear_data_confirmed",
            $"{{\"host\":\"{CurrentHost}\"}}");
        // #endregion
        SaveSystem.Instance?.DeleteLocalSaveAndReset();
        // 2026-10-19 主人拍板：清档后回登录界面重新开始游戏，不重启 App；
        // 登录界面清档原地提示即可（本来就在登录界面）
        Close();
        GlobalToastUI.Show("本地存档已清除，游戏将重新开始");
        if (CurrentHost == SettingsHost.Login)
            return;
        GameSceneManager.Instance?.GoLogin();
    }

    void OnToggleAudio()
    {
        GameAudio.AudioEnabled = !GameAudio.AudioEnabled;
        RefreshToggles();
    }

    void OnToggleExtra(SettingsToggleId id)
    {
        switch (id)
        {
            case SettingsToggleId.Music:
                GameAudio.MusicEnabled = !GameAudio.MusicEnabled;
                break;
            case SettingsToggleId.Sfx:
                GameAudio.SfxEnabled = !GameAudio.SfxEnabled;
                break;
            case SettingsToggleId.WeatherFx:
                PlayerPrefs.SetInt("fx.weather.on", PlayerPrefs.GetInt("fx.weather.on", 1) != 0 ? 0 : 1);
                PlayerPrefs.Save();
                break;
        }
        RefreshToggles();
    }

    void RefreshToggles()
    {
        if (extraToggleRows == null) return;
        for (int i = 0; i < extraToggleRows.Count; i++)
        {
            var row = extraToggleRows[i];
            if (row == null || !IsToggleEnabledInBuild(row.id)) continue;
            bool on = ReadToggleState(row.id);
            ApplyToggleLook(row.toggleButton, row.stateLabel, on);
        }
    }

    static bool ReadToggleState(SettingsToggleId id)
    {
        switch (id)
        {
            case SettingsToggleId.MasterAudio: return GameAudio.AudioEnabled;
            case SettingsToggleId.Music: return GameAudio.MusicEnabled;
            case SettingsToggleId.Sfx: return GameAudio.SfxEnabled;
            case SettingsToggleId.WeatherFx: return PlayerPrefs.GetInt("fx.weather.on", 1) != 0;
            case SettingsToggleId.MercSkillAuto: return true;
            default: return true;
        }
    }

    static void ApplyToggleLook(Button btn, Text label, bool on)
    {
        if (label != null) label.text = on ? "开" : "关";
        if (btn == null) return;

        var knob = FindDeep(btn.transform, "Knob");
        if (knob != null)
        {
            var krt = knob as RectTransform;
            if (krt != null)
            {
                krt.anchorMin = krt.anchorMax = new Vector2(on ? 1f : 0f, 0.5f);
                krt.pivot = new Vector2(on ? 1f : 0f, 0.5f);
                krt.anchoredPosition = new Vector2(on ? -4f : 4f, 0f);
            }
            var knobImg = knob.GetComponent<Image>();
            if (knobImg != null)
            {
                var knSp = LoadSettingsSprite(on ? "开" : "关");
                if (knSp != null)
                {
                    knobImg.sprite = knSp;
                    knobImg.color = Color.white;
                    knobImg.preserveAspect = true;
                }
            }
            return;
        }

        var img = btn.targetGraphic as Image;
        if (img == null) return;
        var sp = LoadSettingsSprite(on ? "开" : "关");
        if (sp != null)
        {
            img.sprite = sp;
            img.color = Color.white;
            img.preserveAspect = true;
            img.type = Image.Type.Simple;
            return;
        }
        img.color = on ? new Color(0.45f, 0.32f, 0.62f, 1f) : new Color(0.28f, 0.22f, 0.32f, 1f);
    }

    const string SettingsArtRoot = "Assets/Art/UI/设置/";

    static Sprite _cachedOn;
    static Sprite _cachedOff;
    static bool _spriteCacheTried;

    static Sprite LoadSettingsSprite(string fileName)
    {
        // 2026-10-17 A1 修复：图一直在 Resources/Art/UI/设置/（父节点 Toggle 引用「开」，子节点 Knob 引用「关」），
        // 原路径 UI/Settings/ 目录不存在导致永远加载失败、旋钮贴图不切换。
        var fromRes = Resources.Load<Sprite>("UI/Art/设置/" + fileName);
        if (fromRes != null) return fromRes;
#if UNITY_EDITOR
        // 2026-09-28 主人拍板：编辑器不再回退美术源目录/AssetDatabase，缺图直接露白框。
        if (DeviceParity.EditorFallbackEnabled)
        {
            var ed = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(SettingsArtRoot + fileName + ".png");
            if (ed != null) return ed;
        }
#endif
        EnsureToggleSpriteCache();
        if (fileName == "开") return _cachedOn;
        if (fileName == "关") return _cachedOff;
        return null;
    }

    static void EnsureToggleSpriteCache()
    {
        if (_spriteCacheTried) return;
        _spriteCacheTried = true;
        if (Instance == null) return;
        var knobs = Instance.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < knobs.Length; i++)
        {
            if (knobs[i] == null || knobs[i].name != "Knob") continue;
            var img = knobs[i].GetComponent<Image>();
            if (img == null || img.sprite == null) continue;
            if (_cachedOn == null) _cachedOn = img.sprite;
        }
    }

    void Bind()
    {
        if (root == null)
            root = FindDeep(transform, "Root")?.gameObject ?? gameObject;

        if (closeButton == null) closeButton = FindButton("CloseButton");
        confirmButton = FindButton("ConfirmButton") ?? FindButton("确定Button") ?? confirmButton;
        evacuateButton = FindButton("EvacuateButton") ?? evacuateButton;
        primaryButton = FindButton("PrimaryButton") ?? FindButton("ResumeButton") ?? primaryButton;
        // 清除数据按钮：预制体没有就运行时补一个（幂等，二次 Bind 走 FindButton 命中已有节点）
        // 2026-10-19：主人在预制体里手摆了一个「删除数据」按钮，优先按名字接上，避免运行时重复生成
        clearDataButton = FindButton("ClearDataButton") ?? FindButton("删除数据") ?? EnsureClearDataButton();
        // 底部协议链接：预制体没有就运行时补（幂等，二次 Bind 走 FindButton 命中已有节点）
        agreementLinkButton = FindButton("AgreementLink") ?? EnsureAgreementLink();
        if (primaryLabel == null && primaryButton != null)
            primaryLabel = primaryButton.GetComponentInChildren<Text>(true);

        if (toggleList == null)
            toggleList = FindDeep(transform, "ToggleList");

        if (audioToggleButton == null)
        {
            var audioRow = FindDeep(transform, "AudioRow");
            if (audioRow != null)
            {
                audioToggleButton = FindDeep(audioRow, "Toggle")?.GetComponent<Button>();
                audioToggleLabel = audioToggleButton != null
                    ? audioToggleButton.GetComponentInChildren<Text>(true)
                    : null;
            }
        }

        CollectExtraRows();

        var canvas = GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, ResolvePopupSort(CurrentHost));

        if (GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();
        EnsureEventSystem();
    }

    void CollectExtraRows()
    {
        if (extraToggleRows == null) extraToggleRows = new List<SettingsToggleRow>();
        if (toggleList == null) return;

        // 每次按 ToggleList 子节点重建，避免预制体序列化空/旧引用导致开关接不上
        extraToggleRows.Clear();
        for (int i = 0; i < toggleList.childCount; i++)
        {
            var child = toggleList.GetChild(i);
            if (child == null) continue;
            var id = ParseToggleIdFromName(child.name);
            if (id == SettingsToggleId.MasterAudio) continue;
            if (!IsToggleRowName(child.name)) continue;

            var btn = FindDeep(child, "Toggle")?.GetComponent<Button>();
            Text state = FindDeep(child, "StateLabel")?.GetComponent<Text>();
            if (state == null && btn != null)
                state = btn.GetComponentInChildren<Text>(true);

            extraToggleRows.Add(new SettingsToggleRow
            {
                id = id,
                root = child.gameObject,
                toggleButton = btn,
                stateLabel = state
            });
        }
    }

    static bool IsToggleRowName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        string n = name.ToLowerInvariant();
        return n.Contains("row");
    }

    static SettingsToggleId ParseToggleIdFromName(string name)
    {
        if (string.IsNullOrEmpty(name)) return SettingsToggleId.MasterAudio;
        string n = name.ToLowerInvariant();
        if (n.Contains("music")) return SettingsToggleId.Music;
        if (n.Contains("sfx") || n.Contains("sound")) return SettingsToggleId.Sfx;
        if (n.Contains("weather")) return SettingsToggleId.WeatherFx;
        if (n.Contains("merc") || n.Contains("skillauto") || n.Contains("佣兵") || n.Contains("自动"))
            return SettingsToggleId.MercSkillAuto;
        return SettingsToggleId.MasterAudio;
    }

    void Wire()
    {
        WireOnce(closeButton, Close);
        WireOnce(confirmButton, Close);
        WireOnce(primaryButton, Close);
        WireOnce(audioToggleButton, OnToggleAudio);
        WireOnce(evacuateButton, OnEvacuate);
        WireOnce(clearDataButton, OnClearDataClicked);
        WireOnce(agreementLinkButton, OpenAgreement);
        WireExtraToggles();
    }

    void WireExtraToggles()
    {
        if (extraToggleRows == null) return;
        for (int i = 0; i < extraToggleRows.Count; i++)
        {
            var row = extraToggleRows[i];
            if (row == null || row.toggleButton == null) continue;
            var id = row.id;
            row.toggleButton.onClick.RemoveAllListeners();
            row.toggleButton.onClick.AddListener(() => OnToggleExtra(id));
        }
    }

    static void WireOnce(Button btn, UnityEngine.Events.UnityAction action)
    {
        if (btn == null) return;
        btn.onClick.RemoveListener(action);
        btn.onClick.AddListener(action);
    }

    Button FindButton(string name) => FindDeep(transform, name)?.GetComponent<Button>();

    static Transform FindDeep(Transform parent, string name)
    {
        if (parent == null) return null;
        if (string.Equals(parent.name, name, StringComparison.OrdinalIgnoreCase)) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            var r = FindDeep(parent.GetChild(i), name);
            if (r != null) return r;
        }
        return null;
    }

    static void EnsureEventSystem()
    {
        if (UnityEngine.EventSystems.EventSystem.current != null) return;
        var go = new GameObject("EventSystem");
        go.AddComponent<UnityEngine.EventSystems.EventSystem>();
        go.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
    }

    /// <summary>编辑器生成预制体 / 运行时兜底共用。</summary>
    public void BuildFallbackHierarchy()
    {
        var canvas = gameObject.GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        UICanvasSetup.ApplyPopup(canvas, ResolvePopupSort(SettingsHost.Auto));

        if (gameObject.GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();

        root = new GameObject("Root", typeof(RectTransform));
        root.transform.SetParent(transform, false);
        Stretch(root.GetComponent<RectTransform>());

        var dim = CreateImage(root.transform, "Dim", new Color(0f, 0f, 0f, 0.72f));
        Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        var panel = CreateImage(root.transform, "Panel", new Color(0.08f, 0.06f, 0.1f, 0.98f));
        ApplySprite(panel, null);
        var prt = panel.rectTransform;
        prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
        prt.pivot = new Vector2(0.5f, 0.5f);
        prt.sizeDelta = new Vector2(620f, 900f);

        var titlePlate = CreateImage(panel.transform, "TitlePlate", new Color(0.2f, 0.12f, 0.28f, 0.95f));
        var tprt = titlePlate.rectTransform;
        tprt.anchorMin = tprt.anchorMax = new Vector2(0.5f, 1f);
        tprt.pivot = new Vector2(0.5f, 1f);
        tprt.anchoredPosition = new Vector2(0f, -8f);
        tprt.sizeDelta = new Vector2(420f, 88f);

        var title = CreateText(titlePlate.transform, "Title", "设置", 36, TextAnchor.MiddleCenter);
        title.color = new Color(0.95f, 0.82f, 0.45f, 1f);
        Stretch(title.rectTransform);

        var content = new GameObject("Content", typeof(RectTransform));
        content.transform.SetParent(panel.transform, false);
        var crt = content.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(0.5f, 1f);
        crt.anchorMax = new Vector2(0.5f, 1f);
        crt.pivot = new Vector2(0.5f, 1f);
        crt.anchoredPosition = new Vector2(0f, -108f);
        crt.sizeDelta = new Vector2(540f, 520f);

        var listGo = new GameObject("ToggleList", typeof(RectTransform));
        listGo.transform.SetParent(content.transform, false);
        toggleList = listGo.transform;
        var listRt = listGo.GetComponent<RectTransform>();
        listRt.anchorMin = new Vector2(0.5f, 1f);
        listRt.anchorMax = new Vector2(0.5f, 1f);
        listRt.pivot = new Vector2(0.5f, 1f);
        listRt.anchoredPosition = Vector2.zero;
        listRt.sizeDelta = new Vector2(540f, 520f);

        float y = 0f;
        CreateSectionHeader(toggleList, "SoundSectionHeader", "声音设置", ref y);
        CreateDivider(toggleList, "SoundDivider", ref y);
        CreateSettingsRow(toggleList, "MusicRow", "音乐", "音乐", SettingsToggleId.Music, ref y);
        CreateSettingsRow(toggleList, "SfxRow", "音效", "音效", SettingsToggleId.Sfx, ref y);

        // 佣兵技能强制自动，不再创建「自动释放技能」开关
        CreateSectionHeader(toggleList, "OtherSectionHeader", "其他设置", ref y);
        CreateDivider(toggleList, "OtherDivider", ref y);

        CreateReservedToggle(toggleList, "WeatherRow", "天气特效", SettingsToggleId.WeatherFx, -900f);

        evacuateButton = CreateActionButton(panel.transform, "EvacuateButton", "撤离", "撤离",
            new Vector2(0.5f, 0f), new Vector2(0f, 224f), new Vector2(500f, 80f),
            new Color(0.55f, 0.18f, 0.16f, 1f));

        primaryButton = CreateActionButton(panel.transform, "PrimaryButton", "取消", "取消",
            new Vector2(0.5f, 0f), new Vector2(0f, 120f), new Vector2(500f, 80f),
            new Color(0.28f, 0.16f, 0.38f, 1f));
        primaryLabel = primaryButton.GetComponentInChildren<Text>(true);

        confirmButton = CreateActionButton(panel.transform, "ConfirmButton", "确定", "取消",
            new Vector2(0.5f, 0f), new Vector2(0f, 120f), new Vector2(500f, 80f),
            new Color(0.28f, 0.16f, 0.38f, 1f));

        closeButton = null;
        audioToggleButton = null;
        audioToggleLabel = null;

        GameFonts.ApplyToHierarchy(transform);
        root.SetActive(false);
        extraToggleRows.Clear();
        Bind();
        Wire();
    }

    void CreateSectionHeader(Transform parent, string name, string label, ref float y)
    {
        var header = CreateText(parent, name, label, 26, TextAnchor.MiddleLeft);
        header.color = new Color(0.92f, 0.78f, 0.42f, 1f);
        var rt = header.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(-20f, y);
        rt.sizeDelta = new Vector2(480f, 40f);
        y -= 48f;
    }

    void CreateDivider(Transform parent, string name, ref float y)
    {
        var div = CreateImage(parent, name, new Color(0.55f, 0.42f, 0.22f, 0.85f));
        ApplySprite(div, LoadSettingsSprite("条"));
        var rt = div.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, y);
        rt.sizeDelta = new Vector2(500f, 12f);
        y -= 28f;
    }

    void CreateSettingsRow(Transform parent, string rowName, string label, string iconFile,
        SettingsToggleId id, ref float y)
    {
        var row = new GameObject(rowName, typeof(RectTransform));
        row.transform.SetParent(parent, false);
        var rt = row.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, y);
        rt.sizeDelta = new Vector2(500f, 64f);

        var icon = CreateImage(row.transform, "Icon", Color.white);
        ApplySprite(icon, LoadSettingsSprite(iconFile));
        var irt = icon.rectTransform;
        irt.anchorMin = irt.anchorMax = new Vector2(0f, 0.5f);
        irt.pivot = new Vector2(0f, 0.5f);
        irt.anchoredPosition = new Vector2(8f, 0f);
        irt.sizeDelta = new Vector2(44f, 44f);
        icon.preserveAspect = true;

        var nameText = CreateText(row.transform, "Name", label, 28, TextAnchor.MiddleLeft);
        nameText.color = new Color(0.92f, 0.78f, 0.42f, 1f);
        var nrt = nameText.rectTransform;
        nrt.anchorMin = nrt.anchorMax = new Vector2(0f, 0.5f);
        nrt.pivot = new Vector2(0f, 0.5f);
        nrt.anchoredPosition = new Vector2(64f, 0f);
        nrt.sizeDelta = new Vector2(240f, 48f);

        var btn = CreateToggleButton(row.transform, "Toggle", out var stateLabel);
        var brt = btn.GetComponent<RectTransform>();
        brt.anchorMin = brt.anchorMax = new Vector2(1f, 0.5f);
        brt.pivot = new Vector2(1f, 0.5f);
        brt.anchoredPosition = new Vector2(-12f, 0f);
        brt.sizeDelta = new Vector2(120f, 48f);

        if (extraToggleRows == null) extraToggleRows = new List<SettingsToggleRow>();
        extraToggleRows.Add(new SettingsToggleRow
        {
            id = id,
            root = row,
            toggleButton = btn,
            stateLabel = stateLabel
        });

        row.SetActive(IsToggleEnabledInBuild(id));
        y -= 72f;
    }

    Button CreateToggleButton(Transform parent, string name, out Text stateLabel)
    {
        var track = CreateImage(parent, name, new Color(0.35f, 0.22f, 0.48f, 1f));
        ApplySprite(track, LoadSettingsSprite("条"));
        var rt = track.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(100f, 40f);

        var btn = track.gameObject.AddComponent<Button>();
        btn.targetGraphic = track;
        btn.transition = Selectable.Transition.None;

        var knob = CreateImage(track.transform, "Knob", Color.white);
        ApplySprite(knob, LoadSettingsSprite("开"));
        var krt = knob.rectTransform;
        krt.anchorMin = krt.anchorMax = new Vector2(1f, 0.5f);
        krt.pivot = new Vector2(1f, 0.5f);
        krt.anchoredPosition = new Vector2(-4f, 0f);
        krt.sizeDelta = new Vector2(36f, 36f);
        knob.preserveAspect = true;
        knob.raycastTarget = false;

        stateLabel = CreateText(track.transform, "StateLabel", "开", 22, TextAnchor.MiddleLeft);
        stateLabel.color = new Color(0.92f, 0.78f, 0.42f, 1f);
        var lrt = stateLabel.rectTransform;
        lrt.anchorMin = lrt.anchorMax = new Vector2(0f, 0.5f);
        lrt.pivot = new Vector2(0f, 0.5f);
        lrt.anchoredPosition = new Vector2(8f, 0f);
        lrt.sizeDelta = new Vector2(40f, 36f);

        return btn;
    }

    Button CreateActionButton(Transform parent, string name, string label, string spriteFile,
        Vector2 anchor, Vector2 pos, Vector2 size, Color fallbackColor)
    {
        var img = CreateImage(parent, name, fallbackColor);
        ApplySprite(img, LoadSettingsSprite(spriteFile));
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        img.preserveAspect = false;
        img.type = Image.Type.Sliced;

        var btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.transition = Selectable.Transition.ColorTint;

        var text = CreateText(img.transform, "Label", label, 28, TextAnchor.MiddleCenter);
        text.color = new Color(0.95f, 0.82f, 0.45f, 1f);
        var trt = text.rectTransform;
        trt.anchorMin = new Vector2(0f, 0f);
        trt.anchorMax = new Vector2(1f, 1f);
        trt.offsetMin = new Vector2(72f, 0f);
        trt.offsetMax = new Vector2(-16f, 0f);
        return btn;
    }

    static void ApplySprite(Image img, Sprite sp)
    {
        if (img == null || sp == null) return;
        img.sprite = sp;
        img.color = Color.white;
        img.type = Image.Type.Simple;
        img.preserveAspect = true;
    }

    void CreateReservedToggle(Transform parent, string rowName, string label, SettingsToggleId id, float y)
    {
        float rowY = y;
        CreateSettingsRow(parent, rowName, label, "条", id, ref rowY);
        var last = extraToggleRows[extraToggleRows.Count - 1];
        if (last.root != null)
            last.root.SetActive(false);
    }

    static void Stretch(RectTransform rt)
    {
        UiFactory.Stretch(rt);
    }

    static Image CreateImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    static Text CreateText(Transform parent, string name, string content, int size, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.text = content;
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.font = GameFonts.GetChinese();
        if (t.font == null) t.font = GameFonts.GetDefault();
        return t;
    }

    static Button CreateButton(Transform parent, string name, string label,
        Vector2 anchor, Vector2 pos, Vector2 size, Color color)
    {
        var img = CreateImage(parent, name, color);
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        var text = CreateText(img.transform, "Label", label, 28, TextAnchor.MiddleCenter);
        Stretch(text.rectTransform);
        return btn;
    }
}

/// <summary>兼容旧名：战斗/城镇入口仍可调 BattleSettingsPanel.Ensure()。</summary>
public static class BattleSettingsPanel
{
    public static SettingsPopupUI Instance => SettingsPopupUI.Instance;
    public static Button EvacuateButton => SettingsPopupUI.Instance != null ? SettingsPopupUI.Instance.EvacuateButton : null;
    public static bool IsInBattleScene() => SettingsPopupUI.IsInBattleScene();
    public static SettingsPopupUI Ensure() => SettingsPopupUI.Ensure();
    public static void Toggle() => SettingsPopupUI.Toggle();
}
