using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 【2026-12-24 停用】战斗 HUD · 羁绊技两个槽（2026-12-02，B2c）。
/// <para>🔴 2026-12-24 主人拍板「注意羁绊技能不显示在技能栏了 技能按佣兵自己的走」：
/// 技能栏不再创建/显示羁绊两槽（<see cref="BattleUI"/> 已不再调 <see cref="Ensure"/>；
/// 老预制体的 bg_bond / label_bond 由 BattleUI.HideBondHudChrome 兜底隐藏）。
/// 本文件整段保留便于回退；羁绊主动仍由 <see cref="SquadBondActive"/> 驱动存活佣兵自动释放，
/// 佣兵技能只走各自角色卡里的 skill 槽（MercSlot*/skill，按佣兵自己的技能显示）。</para>
/// <para>位置：玩家技能槽（BattleUI.skillSlotRoot）最右边再挂两个 —— 左「被动」右「主动」，
/// 与技能槽同尺寸、同底图（复刻最后一格的 RectTransform 与 Image.sprite，不新做美术）。</para>
/// <para>🔴 不改预制体：运行时在 SkillBar 下建一个 <c>BondSkillBar</c> 容器；
/// BattleUI 绑定技能槽时会按名字跳过它（见 BattleUI.IsSkillBarExtraNode）。</para>
/// <para>显示规则：野队（没凑成配方）两个槽整体隐藏；成型配方恒显示两个。
/// 【2026-12-13】主动槽改纯 CD 制：底部一条冷却遮罩（剩余比例，从满退到空）+ 中央整秒倒计时，
/// CD 中点击无效、CD 好可点（数值真源 = SquadBondActive.CooldownRatio / CooldownRemain）。蓄能条已废弃。</para>
/// <para>建树时机：进本时技能槽可能还没绑定完 → 本组件每 0.5 秒重试一次，最多 20 次（约 10 秒）。</para>
/// </summary>
public class BondSkillBarUI : MonoBehaviour
{
    public static BondSkillBarUI Instance { get; private set; }

    const float SlotGap = 8f;
    const float FillH = 6f;
    const float RetryInterval = 0.5f;
    const int MaxRetry = 20;
    /// <summary>
    /// 【2026-12-24 主人拍板「把羁绊技能改成佣兵自己释放」】战斗 HUD 不再挂两个羁绊槽：
    /// ① 主动技已改佣兵自动释放，不需要手点槽；
    /// ② 两个槽按 last+step 右移到 icon底3 右侧，正好压住「自动」勾选框并抢它的点击。
    /// 置 false = 只建不显（整段代码保留便于回退）；说明弹窗入口 BondInfoPopupUI.Show 仍保留。
    /// </summary>
    const bool ShowHudSlots = false;

    RectTransform _bar;
    Image _passiveSlot;
    Image _activeSlot;
    Text _passiveLabel;
    Text _activeLabel;
    Image _activeFill;
    SquadBondId _shownCombo = SquadBondId.None;
    float _retryTimer;
    int _retryCount;
    bool _built;

    static readonly Color NormalText = new Color(0.94f, 0.92f, 0.84f, 1f);
    static readonly Color ReadyText = new Color(1f, 0.84f, 0.32f, 1f);
    static readonly Color FillColor = new Color(0.98f, 0.78f, 0.28f, 1f);

    public static BondSkillBarUI Ensure()
    {
        if (Instance != null) return Instance;
        var bui = BattleUI.Instance;
        if (bui == null) return null;
        var go = new GameObject("BondSkillBar", typeof(RectTransform));
        go.transform.SetParent(bui.transform, false);
        return go.AddComponent<BondSkillBarUI>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        TryBuild();   // 大多数情况进本时技能槽已绑定好；没绑好由 Update 每 0.5 秒重试
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>把自身挂到 SkillBar 下并铺满它（这样 _bar 的 anchoredPosition 与技能槽同一坐标系）。</summary>
    bool TryBuild()
    {
        var bui = BattleUI.Instance;
        if (bui == null || bui.skillSlotRoot == null) return false;
        if (bui.runSkillSlots == null || bui.runSkillSlots.Count == 0) return false;

        RectTransform last = null;
        for (int i = bui.runSkillSlots.Count - 1; i >= 0; i--)
        {
            var s = bui.runSkillSlots[i];
            if (s != null && s.root != null) { last = s.root.transform as RectTransform; break; }
        }
        if (last == null) return false;

        // 铺满 SkillBar，作为 _bar 的坐标系
        var self = transform as RectTransform;
        if (self.parent != bui.skillSlotRoot) self.SetParent(bui.skillSlotRoot, false);
        self.anchorMin = Vector2.zero;
        self.anchorMax = Vector2.one;
        self.offsetMin = Vector2.zero;
        self.offsetMax = Vector2.zero;

        float step = 0f;
        if (bui.skillSlotRoot.childCount >= 2)
            step = Mathf.Abs(bui.skillSlotRoot.GetChild(1).position.x - bui.skillSlotRoot.GetChild(0).position.x);
        float w = last.rect.width > 0f ? last.rect.width : 100f;
        float h = last.rect.height > 0f ? last.rect.height : 100f;
        if (step <= 0f) step = w;

        var barGo = new GameObject("Slots", typeof(RectTransform));
        barGo.transform.SetParent(self, false);
        _bar = barGo.GetComponent<RectTransform>();
        _bar.anchorMin = last.anchorMin;
        _bar.anchorMax = last.anchorMax;
        _bar.pivot = last.pivot;
        _bar.sizeDelta = new Vector2(w * 2f + SlotGap, h);
        _bar.anchoredPosition = last.anchoredPosition + new Vector2(step, 0f);

        var lastImg = last.GetComponent<Image>();
        var frameSprite = lastImg != null ? lastImg.sprite : null;
        var frameType = lastImg != null ? lastImg.type : Image.Type.Simple;

        _passiveSlot = MakeSlot("Passive", frameSprite, frameType, w, h, 0f, out _passiveLabel);
        _activeSlot = MakeSlot("Active", frameSprite, frameType, w, h, w + SlotGap, out _activeLabel);
        _activeFill = MakeFill(_activeSlot.transform);
        WireActiveSlotClick();
        WirePassiveSlotClick();
        MakeInfoBadge();

        _bar.gameObject.SetActive(false);
        _built = true;
        return true;
    }

    Image MakeSlot(string name, Sprite sprite, Image.Type type, float w, float h, float x, out Text label)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(_bar, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0.5f);
        rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = new Vector2(x, 0f);

        var img = go.GetComponent<Image>();
        img.raycastTarget = false;
        if (sprite != null) { img.sprite = sprite; img.type = type; img.color = Color.white; }
        else img.color = new Color(0.16f, 0.15f, 0.20f, 0.92f);

        var textGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGo.transform.SetParent(go.transform, false);
        var trt = textGo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(0f, FillH);
        trt.offsetMax = Vector2.zero;
        var t = textGo.GetComponent<Text>();
        t.fontSize = 16;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = NormalText;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        var f = GameFonts.GetChinese();
        if (f != null) t.font = f;
        label = t;
        return img;
    }

    /// <summary>主动槽底部 CD 条：CD 好=满宽金色，冷却中按比例缩短（就绪度 = 1 - CooldownRatio）。</summary>
    Image MakeFill(Transform parent)
    {
        var go = new GameObject("Cooldown", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0f);
        rt.sizeDelta = new Vector2(0f, FillH);
        rt.anchoredPosition = new Vector2(2f, 2f);
        var img = go.GetComponent<Image>();
        img.color = FillColor;
        img.raycastTarget = false;
        return img;
    }

    /// <summary>
    /// 【2026-12-13 定稿】羁绊主动槽可点：点它 = 释放（CD 中 / 小队全灭时内部直接返回 false）。
    /// 与玩家技能槽同范式 —— 运行时补透明点击层式的 Button，不改预制体。
    /// </summary>
    void WireActiveSlotClick()
    {
        if (_activeSlot == null) return;
        _activeSlot.raycastTarget = true;
        var btn = _activeSlot.gameObject.GetComponent<Button>();
        if (btn == null)
        {
            btn = _activeSlot.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
        }
        btn.targetGraphic = _activeSlot;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(OnActiveSlotClick);
    }

    void OnActiveSlotClick()
    {
        // 点一下就是明确的释放意图：CD 中 / 小队全灭 / 场上没目标时内部直接返回 false
        SquadBondActive.TryReleaseManually();
    }

    /// <summary>
    /// 【2026-12-02 · B2e】被动槽整格可点 = 打开羁绊说明（它本来没有释放功能，不抢主动槽的点击）。
    /// </summary>
    void WirePassiveSlotClick()
    {
        if (_passiveSlot == null) return;
        _passiveSlot.raycastTarget = true;
        var btn = _passiveSlot.gameObject.GetComponent<Button>();
        if (btn == null) btn = _passiveSlot.gameObject.AddComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.targetGraphic = _passiveSlot;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(BondInfoPopupUI.Show);
    }

    /// <summary>
    /// 【2026-12-02 · B2e】主动槽右上角放一个 "?" 角标 = 打开羁绊说明。
    /// 主动槽本体的点击仍是「释放」（B2d 口径不变）——角标是子 Button，会先吃掉自己的点击，不冒泡到父槽。
    /// </summary>
    void MakeInfoBadge()
    {
        if (_activeSlot == null) return;
        var go = new GameObject("Info", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(_activeSlot.transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.sizeDelta = new Vector2(22f, 22f);
        rt.anchoredPosition = new Vector2(-2f, -2f);

        var img = go.GetComponent<Image>();
        img.color = new Color(0.12f, 0.12f, 0.16f, 0.95f);
        img.raycastTarget = true;

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGo.transform.SetParent(go.transform, false);
        var trt = textGo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        var t = textGo.GetComponent<Text>();
        t.text = "?";
        t.fontSize = 15;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = ReadyText;
        t.raycastTarget = false;
        var f = GameFonts.GetChinese();
        if (f != null) t.font = f;

        var btn = go.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.targetGraphic = img;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(BondInfoPopupUI.Show);
    }

    void Update()
    {
        // 技能槽可能比本组件晚绑定：定时重试建树
        if (!_built)
        {
            _retryTimer += Time.unscaledDeltaTime;
            if (_retryTimer >= RetryInterval)
            {
                _retryTimer = 0f;
                _retryCount++;
                if (!TryBuild() && _retryCount >= MaxRetry)
                {
                    Debug.LogWarning("[BondSkillBar] 技能槽 10 秒内没绑定成功，羁绊技两个槽本次不显示");
                    enabled = false;
                }
            }
            return;
        }

        var def = SquadBondRuntime.Def;
        // 2026-12-24：HUD 羁绊槽停用（主动改佣兵自动放 + 避免右移压住「自动」勾选框）。
        bool show = ShowHudSlots && def != null;
        if (_bar != null && _bar.gameObject.activeSelf != show) _bar.gameObject.SetActive(show);
        if (!show) { _shownCombo = SquadBondId.None; return; }

        if (_shownCombo != def.Id)
        {
            _shownCombo = def.Id;
            if (_passiveLabel != null) _passiveLabel.text = "羁绊·被动";
        }

        // 【2026-12-13】纯 CD 制：底部条 = 就绪度（CD 好满宽金色，冷却中按比例缩短）
        float ready = 1f - SquadBondActive.CooldownRatio;
        if (_activeFill != null)
        {
            var rt = _activeFill.rectTransform;
            float w = _activeSlot != null && _activeSlot.rectTransform.rect.width > 0f
                ? _activeSlot.rectTransform.rect.width - 4f
                : 92f;
            rt.sizeDelta = new Vector2(Mathf.Max(0f, w * ready), FillH);
            _activeFill.color = ready >= 1f ? ReadyText : FillColor;
        }
        // 中央文字：冷却中显示整秒倒计时，CD 好显示技能短名 + 点击提示；不再自动释放，一律玩家手点
        if (_activeLabel != null)
        {
            float remain = SquadBondActive.CooldownRemain;
            if (remain > 0.05f)
            {
                _activeLabel.color = NormalText;
                string cdTip = Mathf.CeilToInt(remain).ToString();
                if (_activeLabel.text != cdTip) _activeLabel.text = cdTip;
            }
            else
            {
                _activeLabel.color = ReadyText;
                // 槽宽有限，就绪提示沿用原来的短文案（完整技能名在羁绊说明弹窗里看）
                string tip = "羁绊·主动 点";
                if (_activeLabel.text != tip) _activeLabel.text = tip;
            }
        }
        if (_passiveLabel != null)
            _passiveLabel.color = NormalText;
    }
}
