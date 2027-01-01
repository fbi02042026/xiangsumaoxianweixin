using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 执照领取宝箱演出（2027-01-01 主人拍板「移植到项目里，界面复用已有的」）。
/// <para>触发：执照界面点「领取奖励」（LicenceUI.OnExam → 本类 TryOpen）。
/// 领取动作当场完成（LicenceSystem.ClaimPendingRewards，防重复触发），演出只是发放仪式。</para>
/// <para>流程（预览页定稿曲线）：点领取 → 黑遮罩盖下 + 宝箱直接出现 → 心跳蓄力（低频大摆、
/// 由慢到快一气呵成、等比收紧到 80%）→ 突然放大开盖（easeOutBack 冲过头回落 + 白闪/光柱）→
/// <b>宝箱保持放大状态（不缩小）等光效走完</b> → 直接弹「获得奖励」弹窗（外观 + 属性绿字）→
/// 点「确定」直接穿上 → 遮罩撤、执照界面复原。</para>
/// <para>复用：宝箱皮 = 游戏内金箱 <c>UI/box/jinbox_close|open</c>；遮罩宿主 = 主人摆好的
/// LicencePopup 预制体（只借 Canvas）；<b>奖励弹窗 = 游戏内现成的「获得奖励」弹窗
/// <see cref="RewardPopupUI"/>（Resources/Prefabs/UI/RewardPopup，主人手摆的确定按钮与入场动效）</b>，
/// 不新做弹窗界面；字体 = GameFonts 统一 fusion-pixel。
/// 外观掉落与属性 = LicenceAppearanceSystem / LicenceAppearanceTable（数值走表）。</para>
/// </summary>
public static class LicenceChestPopupUI
{
    const string HostPrefabPath = "Prefabs/UI/LicencePopup";
    const string ChestClosePath = "UI/box/jinbox_close";
    const string ChestOpenPath = "UI/box/jinbox_open";

    // ── 时间轴（秒，预览页 licence_aura_preview_v2 定稿值）──
    public const float MaskFadeSec = 0.25f;
    public const float ChargeSec = 1.7f;    // 心跳蓄力（预览页主人拍板「晃动缩短 30%」后的值）
    public const float OpenSec = 0.6f;      // 突然放大开盖
    public const float LightHoldSec = 0.25f; // 开盖后宝箱保持放大（1.22，与开盖末帧一致）、极短等光效 → 弹窗提前盖出挡住
    /// <summary>白闪光晕直径：预览稿 .flash = 240px / 340px 舞台（0.7 倍）；这里舞台 420 → 取 340 让光晕大一圈。</summary>
    public const float FlashSize = 340f;

    static GameObject _host;

    /// <summary>
    /// 打开执照宝箱演出。当场领取待领奖励（含外观随机掉落），
    /// <paramref name="onClosed"/> 在演出完全关闭后回调（调用方刷新界面）。
    /// 没有待领奖励时直接返回 false、不弹（防御重复点击）。
    /// </summary>
    public static bool TryOpen(System.Action onClosed)
    {
        if (!LicenceSystem.HasPendingReward) return false;

        string summary = LicenceSystem.ClaimPendingRewards();
        GuildHallUI.RefreshAllHudStatic();
        if (string.IsNullOrEmpty(summary))
        {
            Debug.LogError("[LicenceChest] HasPendingReward 为真但领取返回空（不兜底）");
            return false;
        }

        // 外观掉落：当场掷出并落盘（点「确定」才穿上）
        int wingIdx = LicenceAppearanceSystem.RollGrantWing();

        if (_host != null) Object.Destroy(_host);   // 重入保护

        var prefab = Resources.Load<GameObject>(HostPrefabPath);
        if (prefab == null)
        {
            Debug.LogError("[LicenceChest] 找不到宿主预制体 Resources/" + HostPrefabPath + "（不兜底）");
            return false;
        }
        _host = Object.Instantiate(prefab);
        _host.name = "LicenceChestPopup";

        var rt = _host.transform as RectTransform;
        var canvas = _host.GetComponent<Canvas>();
        if (rt == null || canvas == null)
        {
            Debug.LogError("[LicenceChest] 宿主预制体根不是带 Canvas 的 RectTransform（不兜底）");
            Object.Destroy(_host);
            _host = null;
            return false;
        }
        rt.localScale = Vector3.one;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;
        // 遮罩/宝箱舞台层级必须低于「获得奖励」弹窗(RewardPopup=905)，弹窗才盖得住；
        // 又高于执照界面(TownPopup=900)，压暗时盖在执照界面上。
        UICanvasSetup.ApplyPopup(canvas, GameConfig.UiSort.RewardPopup - 1, UICanvasSetup.ResolveUiCamera());

        // 只借宿主的 Canvas：主人摆的 Panel 内容与根 Dim 全部隐藏（与 LicencePromotionUI 同口径）
        var panel = rt.Find("Panel");
        if (panel != null)
            for (int i = 0; i < panel.childCount; i++)
                panel.GetChild(i).gameObject.SetActive(false);
        var rootDim = rt.Find("Dim");
        if (rootDim != null) rootDim.gameObject.SetActive(false);

        Sprite closeSp = Resources.Load<Sprite>(ChestClosePath);
        Sprite openSp = Resources.Load<Sprite>(ChestOpenPath);
        if (closeSp == null || openSp == null)
        {
            Debug.LogError("[LicenceChest] 金箱皮缺失 Resources/" + ChestClosePath + "|" + ChestOpenPath + "（不兜底）");
            Object.Destroy(_host);
            _host = null;
            return false;
        }

        var white = WhiteSprite();

        // ── 黑遮罩 ──
        var mask = UiImage(rt, "Mask", white, new Color(0.02f, 0.035f, 0.065f, 0f), stretch: true);
        mask.raycastTarget = true;   // 演出期间挡住下层一切点击

        // ── 舞台（宝箱居中）──
        var stage = UiNode(rt, "Stage", new Vector2(0.5f, 0.42f), new Vector2(420f, 420f));
        var chestC = UiImage(stage, "ChestC", closeSp, Color.white);
        chestC.rectTransform.sizeDelta = new Vector2(240f, 210f);
        chestC.preserveAspect = true;
        var chestO = UiImage(stage, "ChestO", openSp, Color.white);
        chestO.rectTransform.sizeDelta = new Vector2(240f, 210f);
        chestO.preserveAspect = true;
        chestO.gameObject.SetActive(false);
        var flash = UiImage(stage, "Flash", GlowSprite(), new Color(1f, 1f, 1f, 0f));
        flash.rectTransform.sizeDelta = new Vector2(FlashSize, FlashSize);
        flash.raycastTarget = false;
        var beam = UiImage(stage, "Beam", white, new Color(1f, 0.9f, 0.55f, 0f));
        beam.rectTransform.sizeDelta = new Vector2(30f, 320f);
        beam.rectTransform.anchoredPosition = new Vector2(0f, 230f);
        beam.raycastTarget = false;

        // ── 奖励弹窗条目：走游戏内现成的「获得奖励」弹窗（RewardPopupUI），不新做界面 ──
        List<RewardPopupUI.Entry> entries = null;
        if (wingIdx >= 0)
        {
            var def = LicenceAppearanceSystem.Wings[wingIdx];
            var e = new RewardPopupUI.Entry(Resources.Load<Sprite>(def.spritePath), def.name);
            var lines = LicenceAppearanceSystem.DescribeStats(def.item);
            if (lines != null && lines.Length > 0) e.note = string.Join("\n", lines);
            entries = new List<RewardPopupUI.Entry> { e };
        }
        // 三款翅膀都拿过（wingIdx=-1）：没有外观条目可展示，光效走完直接结算 + toast，不硬塞空条目

        var motion = _host.AddComponent<LicenceChestMotion>();
        motion.Play(new LicenceChestMotion.Refs
        {
            owner = _host,
            mask = mask.rectTransform,
            stage = stage,
            chestC = chestC.rectTransform,
            chestO = chestO.rectTransform,
            flash = flash.rectTransform,
            beam = beam.rectTransform,
            onLightDone = () =>
            {
                if (entries != null)
                {
                    // 直接复用游戏内「获得奖励」弹窗：主人手摆的底图/确定按钮/入场冲击动效全保留，
                    // 关闭回调里结算外观（点确定自动装备）再撤遮罩。
                    RewardPopupUI.Show(entries, () =>
                    {
                        FinishClaim(wingIdx, summary, onClosed);
                        motion.PlayClose();
                    });
                }
                else
                {
                    FinishClaim(wingIdx, summary, onClosed);
                    motion.PlayClose();
                }
            },
        });
        return true;
    }

    /// <summary>弹窗关闭后的结算：翅膀穿上 + 提示 + 刷新执照界面（界面上的按钮状态由 onClosed 驱动）。</summary>
    static void FinishClaim(int wingIdx, string summary, System.Action onClosed)
    {
        if (wingIdx >= 0) LicenceAppearanceSystem.EquipWing(wingIdx);
        // 【2027-01-02 主人「获得的奖励 toast 和这个翅膀不一致」】toast 里写明拿到的翅膀名，和奖励弹窗对得上
        string wingTxt = wingIdx >= 0 ? " 获得外观「" + LicenceAppearanceSystem.Wings[wingIdx].name + "」并已装备" : "";
        UIManager.Instance?.ShowToast("领取成功 " + summary + wingTxt, true);
        onClosed?.Invoke();
    }

    /// <summary>【清档硬规则】收掉在播的宝箱演出窗。</summary>
    public static void ResetForNewGame()
    {
        if (_host != null) Object.Destroy(_host);
        _host = null;
    }

    /// <summary>关演出窗。owner 非空时只关「自己那一窗」（防重入误杀，与 LicencePromotionUI 同口径）。</summary>
    public static void Close(GameObject owner = null)
    {
        if (_host == null) return;
        if (owner != null && owner != _host) return;
        Object.Destroy(_host);
        _host = null;
    }

    // ── UI 构建小工具 ──
    static Sprite _white;
    static Sprite WhiteSprite()
    {
        if (_white == null)
            _white = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
        return _white;
    }

    static Sprite _glow;
    /// <summary>
    /// 【2027-01-02 主人「遮罩怎么这个颜色 还这么小」】圆形径向光晕（白芯 → 暖黄 → 透明）：
    /// 旧白闪是 stretch 铺满 420×420 舞台的纯白方板 → 落在屏幕上就是一个发灰小方块（被当成遮罩看不惯）。
    /// 照预览稿 .flash 的 radial-gradient（0% 纯白 / 30% 暖黄 / 72% 透明）运行时烘 96×96 贴图，不新增美术资源。
    /// </summary>
    static Sprite GlowSprite()
    {
        if (_glow != null) return _glow;
        const int N = 96;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var core = new Color(1f, 1f, 1f, 1f);
        var warm = new Color(1f, 0.90f, 0.63f, 1f);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = r >= 0.94f ? 0f : Mathf.Pow(Mathf.Clamp01(1f - r / 0.94f), 1.7f);
                var c = Color.Lerp(warm, core, Mathf.Clamp01(1f - r / 0.45f));
                tex.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
            }
        tex.Apply(false, true);
        _glow = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
        return _glow;
    }

    static RectTransform UiNode(Transform parent, string name, Vector2 anchor, Vector2 size, Vector2? pos = null)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.sizeDelta = size;
        rt.anchoredPosition = pos ?? Vector2.zero;
        return rt;
    }

    static Image UiImage(RectTransform parent, string name, Sprite sp, Color color, bool stretch = false)
    {
        var rt = stretch
            ? StretchNode(parent, name)
            : UiNode(parent, name, new Vector2(0.5f, 0.5f), new Vector2(100f, 100f));
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sp;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static RectTransform StretchNode(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;
        return rt;
    }
}

/// <summary>
/// 宝箱演出驱动（一次性，播完随窗销毁）。时间轴与缩放曲线照预览页定稿：
/// 心跳蓄力＝低频大摆（3.2→11.7Hz）由慢到快一气呵成 + 等比收紧到 80%；
/// 开盖＝0.8→1.22 easeOutBack 弹射 + 白闪/光柱；之后<b>宝箱保持 1.22 定格（与开盖末帧同一倍率，不回缩）</b>，
/// 微等光效走完 → 回调 onLightDone 快速弹「获得奖励」弹窗盖住宝箱；弹窗关闭后 PlayClose 把遮罩淡出再销毁。
/// 全程 unscaledDeltaTime（不受时间缩放影响）。
/// </summary>
class LicenceChestMotion : MonoBehaviour
{
    public struct Refs
    {
        public GameObject owner;
        public RectTransform mask, stage, chestC, chestO, flash, beam;
        public System.Action onLightDone;
    }

    Refs _r;
    bool _running;
    bool _lightFired;
    float _t;
    bool _closing;
    float _closeT;

    public void Play(Refs r)
    {
        _r = r;
        _running = true;
        _lightFired = false;
        _closing = false;
        _t = 0f;
        _closeT = 0f;
        if (_r.stage != null) _r.stage.gameObject.SetActive(true);
        if (_r.chestO != null) _r.chestO.gameObject.SetActive(false);
    }

    /// <summary>弹窗关闭后调用：遮罩淡出 → 销毁整窗。</summary>
    public void PlayClose()
    {
        _running = false;
        _closing = true;
        _closeT = 0f;
    }

    static float EaseOutBack(float q)
    {
        return 1f + 2.7f * Mathf.Pow(q - 1f, 3f) + 1.7f * Mathf.Pow(q - 1f, 2f);
    }

    void Update()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);

        if (_closing)
        {
            // 收尾：遮罩淡出 → 销毁
            _closeT += dt;
            float f = Mathf.Clamp01(1f - _closeT / 0.3f);
            SetImageAlpha(_r.mask, 0.85f * f);
            if (f <= 0f)
            {
                _closing = false;
                LicenceChestPopupUI.Close(_r.owner);
            }
            return;
        }
        if (!_running) return;
        _t += dt;

        // ① 黑遮罩盖下（宝箱同时出现）
        float maskA = Mathf.Clamp01(_t / LicenceChestPopupUI.MaskFadeSec) * 0.85f;
        SetImageAlpha(_r.mask, maskA);
        if (_t < LicenceChestPopupUI.MaskFadeSec) return;

        // ② 心跳蓄力：由慢到快一气呵成 + 等比收紧到 80%
        float ct = _t - LicenceChestPopupUI.MaskFadeSec;
        if (ct < LicenceChestPopupUI.ChargeSec)
        {
            float p = ct / LicenceChestPopupUI.ChargeSec;
            float amp = 3f + 9f * p * p;
            float freq = 3.2f + 8.5f * p;
            float shake = amp * Mathf.Sin(ct * freq * 6.2832f);
            float jit = 0.02f * p * Mathf.Sin(ct * freq * 6.2832f);
            float sc = 1f - 0.20f * Mathf.Min(1f, p * 1.05f);
            SetChest(shake, sc + jit, sc - jit, 1f);
            // 蓄力泛光：透光随进度渐强（白闪轻打在宝箱上）
            SetImageAlpha(_r.flash, 0.06f + 0.20f * p);
            SetImageAlpha(_r.beam, 0f);
            return;
        }

        // ③ 突然放大开盖：0.8→1.22 弹射 + 白闪 + 光柱
        float ot = ct - LicenceChestPopupUI.ChargeSec;
        if (ot < LicenceChestPopupUI.OpenSec)
        {
            if (!_r.chestO.gameObject.activeSelf)
            {
                _r.chestC.gameObject.SetActive(false);
                _r.chestO.gameObject.SetActive(true);
            }
            float q = Mathf.Min(1f, ot / LicenceChestPopupUI.OpenSec * 1.5f);
            float sc = 0.8f + 0.42f * EaseOutBack(q);
            SetChest(0f, sc, sc, 1f);
            SetImageAlpha(_r.flash, 1f - 0.55f * Mathf.Clamp01(ot / LicenceChestPopupUI.OpenSec));   // 白闪驻留衰减
            float beamP = Mathf.Clamp01(ot / LicenceChestPopupUI.OpenSec * 2f);
            SetImageAlpha(_r.beam, 0.85f * beamP);
            _r.beam.localScale = new Vector3(1f, 0.2f + 0.8f * beamP, 1f);
            // 开盖瞬间的舞台震动（0.32s）
            float sh = ot < 0.32f ? 5f * (1f - ot / 0.32f) : 0f;
            _r.stage.localPosition = new Vector3(Mathf.Sin(Time.unscaledTime * 70f) * sh, Mathf.Cos(Time.unscaledTime * 55f) * sh * 0.6f, 0f);
            return;
        }

        // ④ 保持 1.22 定格（＝开盖曲线终点，避免从 1.22 回缩到 1.10 的末帧抽缩），微等光效 → 弹窗快速盖出挡住
        float ht = ot - LicenceChestPopupUI.OpenSec;
        _r.stage.localPosition = Vector3.zero;
        SetChest(0f, 1.22f, 1.22f, 1f);
        SetImageAlpha(_r.flash, Mathf.Max(0f, 0.45f * (1f - ht / LicenceChestPopupUI.LightHoldSec))); // 白闪残留跟着定格期收完
        SetImageAlpha(_r.beam, Mathf.Max(0f, 0.85f * (1f - ht / LicenceChestPopupUI.LightHoldSec))); // 光柱走完才收

        if (ht >= LicenceChestPopupUI.LightHoldSec && !_lightFired)
        {
            _lightFired = true;
            _running = false;
            if (_r.stage != null) _r.stage.gameObject.SetActive(false);   // 光效结束：宝箱直接收掉（不做缩小/淡出）
            _r.onLightDone?.Invoke();
        }
    }

    void SetChest(float shakeX, float sx, float sy, float alpha)
    {
        var pos = _r.chestC.gameObject.activeSelf ? _r.chestC : _r.chestO;
        pos.localPosition = new Vector3(shakeX, 0f, 0f);
        pos.localScale = new Vector3(sx, sy, 1f);
        SetImageAlpha(_r.chestC, alpha);
        SetImageAlpha(_r.chestO, alpha);
    }

    static void SetImageAlpha(RectTransform rt, float a)
    {
        var img = rt.GetComponent<Image>();
        if (img == null) return;
        var c = img.color;
        c.a = a;
        img.color = c;
    }
}
