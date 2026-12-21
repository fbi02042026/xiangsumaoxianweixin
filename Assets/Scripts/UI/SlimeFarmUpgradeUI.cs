using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 史莱姆农场升级面板（2026-12-20）：底图 = Resources/UI/史莱姆农场/农场升级面板.png；
/// 3 轨（鸡腿冷却 / 出现概率 / 农场扩容），按钮复用同款代码按钮、按钮上直接写金额；
/// 整体按父级宽度等比缩放自适应（瘦屏不裁切）。金币升级写 SaveData.farmUp*。
/// </summary>
public class SlimeFarmUpgradeUI : MonoBehaviour
{
    const string BgPath = "UI/史莱姆农场/农场升级面板";
    const float DesignW = 640f, DesignH = 780f;

    static SlimeFarmUpgradeUI _instance;
    RectTransform _root;
    SlimeFarmDrawUI _farm;
    Button[] _btnTracks = new Button[3];
    Text[] _infoTexts = new Text[3];

    public static void Show(SlimeFarmDrawUI farm)
    {
        if (_instance != null)
        {
            _instance.Open(farm);
            return;
        }
        var go = new GameObject("SlimeFarmUpgradeUI", typeof(RectTransform));
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<SlimeFarmUpgradeUI>();
        _instance.Build();
        _instance.Open(farm);
    }

    void Awake()
    {
        if (_instance != null && _instance != this) { Destroy(gameObject); return; }
        _instance = this;
    }

    void OnDestroy()
    {
        if (_root != null && _root.gameObject.activeSelf) _root.gameObject.SetActive(false);
        if (_instance == this) _instance = null;
    }

    void Build()
    {
        _root = (RectTransform)transform;
        _root.anchorMin = _root.anchorMax = new Vector2(0.5f, 0.5f);
        _root.pivot = new Vector2(0.5f, 0.5f);
        _root.sizeDelta = new Vector2(DesignW, DesignH);

        var bgImg = gameObject.AddComponent<Image>();
        var sp = Resources.Load<Sprite>(BgPath);
        if (sp == null) Debug.LogError("[FarmUpgrade] 底图缺失：Resources/" + BgPath + "（不造图）");
        bgImg.sprite = sp;
        bgImg.type = Image.Type.Sliced;
        bgImg.preserveAspect = false;
        bgImg.raycastTarget = true;

        var canvas = gameObject.AddComponent<Canvas>();
        canvas.sortingOrder = GameConfig.UiSort.TownPopup;
        UICanvasSetup.RefreshPopup(canvas, GameConfig.UiSort.TownPopup);
        gameObject.AddComponent<GraphicRaycaster>();

        for (int i = 0; i < 3; i++)
        {
            float y = -60f - i * 150f;
            var infoGo = new GameObject("Info" + i, typeof(RectTransform), typeof(Text));
            infoGo.transform.SetParent(transform, false);
            var irt = (RectTransform)infoGo.transform;
            irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
            irt.sizeDelta = new Vector2(560f, 90f);
            irt.anchoredPosition = new Vector2(0f, y + 45f);
            _infoTexts[i] = (Text)infoGo.transform.GetComponent<Text>();
            _infoTexts[i].font = GameFonts.GetChinese();
            _infoTexts[i].fontSize = 20;
            _infoTexts[i].alignment = TextAnchor.UpperCenter;
            _infoTexts[i].color = new Color(1f, 0.96f, 0.85f);
            _infoTexts[i].horizontalOverflow = HorizontalWrapMode.Overflow;
            _infoTexts[i].verticalOverflow = VerticalWrapMode.Overflow;

            var btnGo = new GameObject("Btn" + i, typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(transform, false);
            var brt = (RectTransform)btnGo.transform;
            brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(240f, 56f);
            brt.anchoredPosition = new Vector2(0f, y - 30f);
            var bimg = btnGo.GetComponent<Image>();
            bimg.color = new Color(0.45f, 0.32f, 0.1f, 1f);
            bimg.raycastTarget = true;
            // 按钮上直接写金额（主人 13:29 口径：不加图标）
            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(btnGo.transform, false);
            var lrt = (RectTransform)labelGo.transform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            var lt = (Text)labelGo.transform.GetComponent<Text>();
            lt.font = GameFonts.GetChinese();
            lt.fontSize = 21;
            lt.alignment = TextAnchor.MiddleCenter;
            lt.color = new Color(1f, 0.96f, 0.78f, 1f);
            lt.raycastTarget = false;

            var btn = btnGo.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = bimg;
            _btnTracks[i] = btn;
        }

        // 圆形×关闭钮（主人 2026-12-20 口径：关闭用圆 X 按钮，不要文字）
        var closeGo = new GameObject("Close", typeof(RectTransform), typeof(Image), typeof(Button));
        closeGo.transform.SetParent(transform, false);
        var crt = (RectTransform)closeGo.transform;
        crt.anchorMin = crt.anchorMax = new Vector2(1f, 1f);
        crt.pivot = new Vector2(1f, 1f);
        crt.sizeDelta = new Vector2(72f, 72f);
        crt.anchoredPosition = new Vector2(-16f, -16f);
        var cimg = closeGo.GetComponent<Image>();
        var csp = Resources.Load<Sprite>("UI/Art/小游戏/关闭");
        if (csp == null) Debug.LogError("[FarmUpgrade] 圆形关闭钮缺失：Resources/UI/Art/小游戏/关闭");
        else cimg.sprite = csp;
        cimg.preserveAspect = true;
        var closeBtn = closeGo.GetComponent<Button>();
        closeBtn.transition = Selectable.Transition.None;
        closeBtn.targetGraphic = cimg;
        closeBtn.onClick.AddListener(() => Close());
    }

    void Open(SlimeFarmDrawUI farm)
    {
        _farm = farm;
        // 【AGENTS.md §4.6】DDOL 弹窗每次 Show/Open 先 RefreshPopup：重绑相机 + 重算适配（幂等）。
        var canvas = GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.RefreshPopup(canvas, GameConfig.UiSort.TownPopup);
        FitScale();
        Refresh();
        _root.gameObject.SetActive(true);
        _root.transform.SetAsLastSibling();
    }

    /// <summary>自适应：父级可视宽 < 设计宽时整体等比缩放（不裁切不重叠）。</summary>
    void FitScale()
    {
        if (_root == null) return;
        var parent = _root.parent as RectTransform;
        float parentW = parent != null ? parent.rect.width : DesignW;
        float s = Mathf.Min(1f, parentW / DesignW);
        _root.localScale = Vector3.one * s;
    }

    void Refresh()
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        UpgradeRow(0, data.farmUpCooldown,
            lv => FarmBaitDefs.CooldownMin(lv) <= 60f ? "1 小时" : FarmBaitDefs.CooldownMin(lv) + " 分钟",
            "下次放诱饵的间隔");
        UpgradeRow(1, data.farmUpChance,
            lv => FarmBaitDefs.SpawnChance(lv) >= 0.9f ? "90%" : FarmBaitDefs.SpawnChance(lv).ToString("0%"),
            "史莱姆出土概率");
        UpgradeRow(2, data.farmUpCap,
            lv => FarmBaitDefs.FarmCap(lv) + " 只",
            "农场容量");
    }

    void UpgradeRow(int i, int level, System.Func<int, string> effect, string label)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null || _btnTracks[i] == null) return;
        var info = _infoTexts[i];
        var btn = _btnTracks[i];
        btn.onClick.RemoveAllListeners();
        if (level >= MaxOf(i))
        {
            info.text = label + " · 已满级（" + effect(level) + "）";
            btn.interactable = false;
            SetBtnLabel(btn, "已满级");
            return;
        }
        int cost = CostOf(i, level);
        info.text = label + " · Lv" + level + " → " + effect(level + 1) + "（当前 " + effect(level) + "）";
        bool affordable = ResourceWallet.Get(data, ResourceWallet.ResourceType.Gold) >= cost;
        btn.interactable = affordable;
        SetBtnLabel(btn, cost + " 金币");
        int lv = level, c = cost;
        btn.onClick.AddListener(() =>
        {
            if (!ResourceWallet.TrySpend(ResourceWallet.ResourceType.Gold, c, true, true)) return;
            Set(i, lv + 1);
            SaveSystem.Instance.Save();
            Refresh();
            if (_farm != null) _farm.RefreshFarmCount();
        });
    }

    void SetBtnLabel(Button btn, string label)
    {
        var t = btn.GetComponentInChildren<Text>();
        if (t != null) t.text = label;
    }

    int MaxOf(int i) => i == 0 ? FarmBaitDefs.CooldownLevels : i == 1 ? FarmBaitDefs.ChanceLevels : FarmBaitDefs.CapLevels;
    int CostOf(int i, int level) => i == 0 ? FarmBaitDefs.CooldownCost(level)
        : i == 1 ? FarmBaitDefs.ChanceCost(level) : FarmBaitDefs.CapCost(level);

    void Set(int i, int lv)
    {
        var data = SaveSystem.Instance?.Data;
        if (data == null) return;
        if (i == 0) data.farmUpCooldown = lv;
        else if (i == 1) data.farmUpChance = lv;
        else data.farmUpCap = lv;
    }

    void Close()
    {
        if (_root != null) _root.gameObject.SetActive(false);
    }
}
