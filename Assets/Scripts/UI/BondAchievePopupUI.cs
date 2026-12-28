using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 羁绊达成弹窗（2026-12-13 主人拍板）。
/// <para>🔴 触发口径：<b>佣兵队列（上阵阵容）凑成配方从无 → 有</b>才弹——「上阵」＝进佣兵队列；
/// 只凑成配方但有人没进队列不弹；同一配方本次会话只弹一次。</para>
/// <para>🔴 预制体优先：结构/排版在 <c>Resources/Prefabs/Town/羁绊达成.prefab</c>（主人可开 Inspector 直接调），
/// 运行时按节点名绑定；预制体缺失才回退 <see cref="Build"/> 运行时建树。</para>
/// <para>🔴 图不落预制体：<c>Resources/UI/羁绊/</c> 的图 meta 是 56 字符 guid，
/// 拖进预制体不落盘（AGENTS.md §2.3），所以一律 <see cref="Resources.Load{T}(string)"/> 按路径取图。</para>
/// <para>🔴 头像（2026-12-13 主人改版）：AvatarN/mask/Head——mask 是主人拖的 ImageMask，
/// Head 运行时按 hireId 填（<see cref="MercPortraitSprites.GetHead"/>）；Avatar 自身的框图主人已拖好，代码不覆盖。</para>
/// <para>🔴 小队信息：底部「小队信息」节点运行时填 队名 + 被动/主动两行（真源 SquadBondDef）。</para>
/// <para>层级 <see cref="GameConfig.UiSort.BondAchieve"/>(992)：盖过结算，低于 Toast；
/// 点任意处关闭，剧情开播自动收起（同 <see cref="BondInfoPopupUI"/> 口径）。</para>
/// </summary>
public class BondAchievePopupUI : MonoBehaviour
{
    // ============================================================
    // 资源路径（改目录必须两边一起改）
    // ============================================================
    const string ArtPrefix = "UI/羁绊/羁绊达成游戏界面弹窗_";
    const string FramePath = ArtPrefix + "0003_框";
    const string TitlePath = ArtPrefix + "0001_标题";
    const string LinkPath = ArtPrefix + "0000_连接";
    const string FxPath = "Config/BondAchieveFx";
    /// <summary>结构预制体（Resources 下路径）；缺失时回退 Build() 运行时建树。</summary>
    const string PrefabPath = "Prefabs/Town/羁绊达成";

    // ============================================================
    // 布局（主人可在 Inspector 的 SO 调特效；这里是面板排版常量）
    // ============================================================
    const float PanelW = 600f;
    const float PanelH = 580f;
    const float AvatarSize = 168f;
    const float AvatarPitch = 212f;
    const float ConfettiLifeSec = 6f;

    static readonly Color Ink = new Color(0.96f, 0.94f, 0.88f, 1f);

    static BondAchievePopupUI _instance;
    /// <summary>本次会话已播报过的配方（同配方不重弹）。</summary>
    static readonly HashSet<SquadBondId> _announced = new HashSet<SquadBondId>();

    GameObject _root;
    Text _squadInfo;
    readonly Image[] _heads = new Image[3];

    public static bool IsOpen =>
        _instance != null && _instance._root != null && _instance._root.activeSelf;

    // ============================================================
    // 对外入口
    // ============================================================

    /// <summary>
    /// 队列变动后调用（<see cref="MercDrawPoolUI"/> 的 Commit 唯一出口）：
    /// 队列凑成配方从无 → 有 → 弹一次羁绊达成；同配方本会话不再弹。
    /// </summary>
    public static void NotifyQueueChanged()
    {
        var data = SaveSystem.Instance?.Data;
        if (data?.mercDrawPool == null) return;

        var jobs = new List<MercRosterDefs.MercJobKind>(SquadBondDefs.RecipeSize);
        var members = new List<string>(SquadBondDefs.RecipeSize);
        for (int i = 0; i < data.mercDrawPool.Count; i++)
        {
            string hid = data.mercDrawPool[i];
            if (string.IsNullOrEmpty(hid)) continue;
            jobs.Add(MercRosterDefs.JobKindOf(hid));
            members.Add(hid);
        }

        var bond = SquadBondDefs.Resolve(jobs);
        if (bond == SquadBondId.None) return;      // 没凑成配方（含队列不满）→ 不弹
        if (!_announced.Add(bond)) return;         // 同配方重复凑成 → 不重弹

        Show(bond, members);
    }

    /// <summary>
    /// 队列界面打开时打基线：当前若已成型，记成「已播报」，之后只有从无到有才弹
    /// （老档 / 上一局留下来的成型队列不补弹）。不发信号、不建 UI。
    /// </summary>
    public static void MarkQueueBaseline()
    {
        var bond = ResolveQueueBond();
        if (bond != SquadBondId.None) _announced.Add(bond);
    }

    /// <summary>当前佣兵队列（上阵阵容）能凑出的配方；不满 3 人或凑不成返回 None。</summary>
    static SquadBondId ResolveQueueBond()
    {
        var data = SaveSystem.Instance?.Data;
        if (data?.mercDrawPool == null) return SquadBondId.None;
        var jobs = new List<MercRosterDefs.MercJobKind>(SquadBondDefs.RecipeSize);
        for (int i = 0; i < data.mercDrawPool.Count; i++)
        {
            string hid = data.mercDrawPool[i];
            if (string.IsNullOrEmpty(hid)) continue;
            jobs.Add(MercRosterDefs.JobKindOf(hid));
        }
        return SquadBondDefs.Resolve(jobs);
    }

    public static void Show(SquadBondId bond, IList<string> members)
    {
        var def = SquadBondDefs.Get(bond);
        if (def == null)
        {
            Debug.LogError("[BondAchievePopup] 配方查不到定义：" + bond);
            return;
        }
        var ui = Ensure();
        if (ui == null) return;
        ui.Fill(bond, def, members);
        ui._root.SetActive(true);
        ui.PlayConfetti();
    }

    public static void Close()
    {
        if (_instance != null && _instance._root != null)
            _instance._root.SetActive(false);
    }

    public static void CloseIfOpen()
    {
        if (IsOpen) Close();
    }

    static BondAchievePopupUI Ensure()
    {
        if (_instance != null) return _instance;

        var go = new GameObject("BondAchievePopup", typeof(RectTransform));
        return go.AddComponent<BondAchievePopupUI>();   // Awake 内完成 Spawn
    }

    // ============================================================
    // 生命周期
    // ============================================================

    void Awake()
    {
        if (_instance != null && _instance != this) { Destroy(gameObject); return; }
        _instance = this;
        Spawn();
        _root.SetActive(false);
    }

    /// <summary>
    /// 预制体优先：实例化 <c>Prefabs/Town/羁绊达成</c> 并按节点名绑定；
    /// 预制体缺失才回退 <see cref="Build"/> 运行时建树（幂等，只建一次）。
    /// </summary>
    void Spawn()
    {
        if (_root != null) return;

        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab != null)
        {
            _root = Instantiate(prefab, transform, false);
            _root.name = "羁绊达成弹窗";
            var canvas = _root.GetComponentInChildren<Canvas>(true);
            if (canvas != null)
                UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.BondAchieve);
            Bind();
            return;
        }

        Debug.LogWarning("[BondAchievePopup] 预制体缺失（" + PrefabPath + "），回退运行时建树");
        Build();
    }

    /// <summary>
    /// 按节点名绑定预制体节点（2026-12-13 主人改版）：
    /// 小队信息＝底部文案节点；头像＝AvatarN/mask/Head（mask 是主人拖的 ImageMask，Head 运行时填）。
    /// Avatar 自身的框图主人已拖好，代码<b>不</b>覆盖。
    /// </summary>
    void Bind()
    {
        _squadInfo = FindText("小队信息");

        for (int i = 0; i < 3; i++)
        {
            var av = _root.transform.Find("Avatars/Avatar" + i);
            if (av == null) continue;
            _heads[i] = av.Find("mask/Head")?.GetComponent<Image>(); // 头像（运行时按 hireId 填）
        }

        WireCloseByName("Dim");
        WireCloseByName("Panel");
    }

    void WireCloseByName(string nodeName)
    {
        var t = _root.transform.Find(nodeName);
        if (t == null) return;
        var btn = t.GetComponent<Button>();
        if (btn == null) return;
        var graphic = btn.targetGraphic != null ? btn.targetGraphic : t.GetComponent<Image>();
        WireClose(btn, graphic);
    }

    Text FindText(string nodeName)
    {
        var t = _root.transform.Find(nodeName);
        return t != null ? t.GetComponent<Text>() : null;
    }

    void OnEnable()
    {
        if (_instance == this) StoryDirector.StoryStarted += CloseIfOpen;
    }

    void OnDisable()
    {
        if (_instance == this) StoryDirector.StoryStarted -= CloseIfOpen;
    }

    void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    // ============================================================
    // 建树
    // ============================================================

    void Build()
    {
        UICanvasSetup.EnsureRootStretch(transform as RectTransform);

        _root = Node("Root", transform);
        Stretch(_root.GetComponent<RectTransform>());

        // 遮罩：点任意处关闭
        var dim = Node("Dim", _root.transform);
        var dimRt = dim.GetComponent<RectTransform>();
        Stretch(dimRt);
        var dimImg = dim.AddComponent<Image>();
        dimImg.color = new Color(0f, 0f, 0f, 0.62f);
        WireClose(dim.AddComponent<Button>(), dimImg);

        // 面板：射线挡住遮罩，同时自身也点得关（主人口径「点任意处关闭」）
        var panel = Node("Panel", _root.transform);
        var prt = panel.GetComponent<RectTransform>();
        prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
        prt.pivot = new Vector2(0.5f, 0.5f);
        prt.sizeDelta = new Vector2(PanelW, PanelH);
        prt.anchoredPosition = Vector2.zero;
        var panelImg = panel.AddComponent<Image>();
        var frameSp = LoadSprite(FramePath);
        if (frameSp != null)
        {
            panelImg.sprite = frameSp;
            panelImg.type = Image.Type.Simple;
            panelImg.color = Color.white;
        }
        else panelImg.color = new Color(0.12f, 0.11f, 0.15f, 0.98f);
        panelImg.raycastTarget = true;
        WireClose(panel.AddComponent<Button>(), panelImg);

        // 标题图（羁绊达成）
        var title = Node("Title", panel.transform);
        PlaceTop(title.GetComponent<RectTransform>(), 34f, 460f, 153f);
        var titleImg = title.AddComponent<Image>();
        var titleSp = LoadSprite(TitlePath);
        if (titleSp != null) { titleImg.sprite = titleSp; titleImg.color = Color.white; }
        else { Debug.LogError("[BondAchievePopup] 标题图缺失：" + TitlePath); titleImg.enabled = false; }
        titleImg.raycastTarget = false;

        // 头像行：3 × 头像组（运行时填 Head；框图主人已拖，回退建树只留 Head）
        var row = Node("Avatars", panel.transform);
        PlaceTop(row.GetComponent<RectTransform>(), 30f + 236f, PanelW - 60f, AvatarSize);
        for (int i = 0; i < 3; i++)
        {
            var grp = Node("Avatar" + i, row.transform);
            var grt = grp.GetComponent<RectTransform>();
            grt.anchorMin = grt.anchorMax = new Vector2(0.5f, 0.5f);
            grt.pivot = new Vector2(0.5f, 0.5f);
            grt.sizeDelta = new Vector2(AvatarSize, AvatarSize);
            grt.anchoredPosition = new Vector2((i - 1) * AvatarPitch, 0f);

            var headGo = Node("Head", grp.transform);
            var hrt = headGo.GetComponent<RectTransform>();
            hrt.anchorMin = hrt.anchorMax = new Vector2(0.5f, 0.5f);
            hrt.pivot = new Vector2(0.5f, 0.5f);
            hrt.sizeDelta = new Vector2(AvatarSize - 18f, AvatarSize - 18f);
            hrt.anchoredPosition = Vector2.zero;
            var head = headGo.AddComponent<Image>();
            head.preserveAspect = true;
            head.raycastTarget = false;
            _heads[i] = head;
        }

        // 连接线装饰（头像之间）
        var link = Node("Link", panel.transform);
        PlaceTop(link.GetComponent<RectTransform>(), 30f + 306f, 132f, 128f);
        var linkImg = link.AddComponent<Image>();
        var linkSp = LoadSprite(LinkPath);
        if (linkSp != null) { linkImg.sprite = linkSp; linkImg.color = new Color(1f, 1f, 1f, 0.9f); }
        else { Debug.LogError("[BondAchievePopup] 连接图缺失：" + LinkPath); linkImg.enabled = false; }
        linkImg.raycastTarget = false;
        link.transform.SetAsFirstSibling();   // 压在头像行后面

        // 小队信息（队名+属性两行，运行时 Fill 填；主人改版后属性文案并入此节点）
        _squadInfo = AddText(panel.transform, "小队信息", "", 25, Ink, 30f, 470f, PanelW - 60f, 180f);
        _squadInfo.alignment = TextAnchor.MiddleCenter;
    }

    // ============================================================
    // 填充
    // ============================================================

    void Fill(SquadBondId bond, SquadBondDef def, IList<string> members)
    {
        // 小队信息（2026-12-13 主人改版）：一行队名 + 属性两行（真源 SquadBondDef）
        // 2026-12-28 主人：队名只显示新队名（霜蔷薇队），后面「· 双法队」不再拼
        string squadName = "";
        if (members != null && members.Count > 0)
        {
            var squad = MercSquadDefs.Of(members[0]);
            if (squad != null) squadName = squad.Name;
        }
        _squadInfo.text = string.Join("\n", new[]
        {
            string.IsNullOrEmpty(squadName) ? def.Name : squadName,
            def.PassiveText,
            def.ActiveText,
        });

        for (int i = 0; i < 3; i++)
        {
            string hid = members != null && i < members.Count ? members[i] : null;
            bool has = !string.IsNullOrEmpty(hid);
            if (_heads[i] != null) _heads[i].gameObject.SetActive(has);
            if (!has || _heads[i] == null) continue;

            var head = MercPortraitSprites.GetHead(hid);
            _heads[i].sprite = head;
            _heads[i].enabled = head != null;
            _heads[i].color = head != null ? Color.white : new Color(0.35f, 0.32f, 0.38f, 1f);
            if (head == null)
                Debug.LogError("[BondAchievePopup] 头像加载失败：hireId=" + hid);
        }

        // 主人口径「只有都上阵后才弹」的另一半：成员不足 3 人时不播庆祝
        if (members == null || members.Count < SquadBondDefs.RecipeSize)
            Debug.LogWarning("[BondAchievePopup] 配方成员不足 3 人，弹窗按现有成员显示");
    }

    // ============================================================
    // 庆祝特效（ConfettiBlastOrangePurple，太小就放大见 SO）
    // ============================================================

    void PlayConfetti()
    {
        var defs = Resources.Load<BondAchieveFxDefs>(FxPath);
        if (defs == null)
        {
            Debug.LogError("[BondAchievePopup] 取不到特效配置：" + FxPath + "（庆祝跳过，弹窗照常）");
            return;
        }
        if (defs.confettiPrefab == null)
        {
            Debug.LogWarning("[BondAchievePopup] 特效配置未挂预制体（庆祝跳过，弹窗照常）");
            return;
        }

        var canvas = _root != null ? _root.GetComponentInChildren<Canvas>(true) : null;
        var cam = canvas != null && canvas.worldCamera != null ? canvas.worldCamera : Camera.main;
        if (cam == null)
        {
            Debug.LogError("[BondAchievePopup] 找不到 UI 相机，庆祝特效跳过");
            return;
        }

        var fx = Instantiate(defs.confettiPrefab) as GameObject;
        if (fx == null) return;
        fx.name = "ConfettiBlastOrangePurple";
        // 必须在 UI 面板(planeDistance=100)之前，否则被面板挡住
        fx.transform.SetPositionAndRotation(
            cam.ViewportToWorldPoint(new Vector3(0.5f, defs.viewportY, defs.distanceFromCamera)),
            cam.transform.rotation * Quaternion.Euler(defs.rotationEuler));
        fx.transform.localScale = Vector3.one * Mathf.Max(0.1f, defs.sizeScale);

        // 压到弹窗之上（世界粒子与 UI 同 sorting layer，用 order 抬）
        var renderers = fx.GetComponentsInChildren<ParticleSystemRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
            renderers[i].sortingOrder = GameConfig.UiSort.BondAchieve + 1;

        Destroy(fx, ConfettiLifeSec);
    }

    // ============================================================
    // 小工具
    // ============================================================

    static Sprite LoadSprite(string resPath)
    {
        if (string.IsNullOrEmpty(resPath)) return null;
        var sp = Resources.Load<Sprite>(resPath);
        if (sp == null) Debug.LogError("[BondAchievePopup] 取不到图：" + resPath);
        return sp;
    }

    static GameObject Node(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    /// <summary>顶部锚定放置：yTop = 距面板顶的距离（正数向下）。</summary>
    static void PlaceTop(RectTransform rt, float yTop, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = new Vector2(0f, -yTop);
    }

    /// <summary>顶部锚定文本：x = 左内边距，yTop = 距面板顶的距离。</summary>
    Text AddText(Transform parent, string name, string value, int size, Color color,
        float x, float yTop, float w, float h)
    {
        var go = Node(name, parent);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = new Vector2(x, -yTop);

        var t = go.AddComponent<Text>();
        t.text = value;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var font = GameFonts.GetChinese();
        if (font != null) t.font = font;
        return t;
    }

    void WireClose(Button btn, Graphic target)
    {
        btn.transition = Selectable.Transition.None;
        btn.targetGraphic = target;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(Close);
    }
}
