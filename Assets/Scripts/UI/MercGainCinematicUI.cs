using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 「获得佣兵」全屏演出（2026-10-20 主人拍板）：
/// 背景淡入 → 立绘登场 → 脚下名字淡入上移 → 点击任意处关闭。
///
/// 【2026-10-28 主人重做预制体】层级重构：root/panl（挂 Animator 出场动画，lihui 控制器 +
/// chuchang 片段 4.85s）/panl/BG、panl/佣兵（嵌套 Canvas 11502，下含 Stand、bg、quan 特效）/panl/NamePlate。
/// 节点绑定改走 UiFind.Deep 全深查找（不再假设 BG/Stand/NamePlate 挂根下）。
/// 出场动画以预制体为准：代码不再程序化驱动立绘，只等 Animator 播完；取不到 Animator 时
/// LogError 并退回旧三段式程序化登场（CoPortraitEntrance 保留）。
///
/// 预制体：Assets/Resources/Prefabs/Town/MercGainCinematic。
/// 【2026-11-03 主人拍板「按我的动画来，代码只替换立绘」】佣兵画布/Stand 的渲染模式、
/// 缩放、位置全部归预制体与出场动画管，代码不做任何改写（旧 10-29 画布改模式、
/// 旧 LateUpdate/FitStageAlignment 对 Stand 的 ×k 贴台均已删）。
/// 【位置以预制体为准】名字颜色由代码按稀有度刷（RarityPalette 真源），预制体里改色无效。
/// </summary>
public class MercGainCinematicUI : MonoBehaviour
{
    const string PrefabPath = "Prefabs/Town/MercGainCinematic";

    const float BgFadeIn = 0.25f;      // 背景淡入
    const float HeadIn = 0.22f;        // 【登场①基准时长】淡入（实际 = ×SlowMo，之后进入上半身横扫）
    const float BodySlide = 0.5f;      // 【登场②基准时长】下半身横扫（①上半身横扫时长 = (HeadIn+BodySlide*0.5)×SlowMo）
    const float SlamIn = 0.16f;        // 【登场③基准时长】正上方加速猛砸回落（×SlowMo）
    const float SlamSettle = 0.12f;    // 【登场③基准时长】落地一压一弹回正（×SlowMo）
    const float ZoomScale = 3f;        // 起手放大倍数（2026-10-27 主人拍板：放大 3 倍）
    const float SlowMo = 6f;           // 【2026-10-27 晚主人拍板】登场动效整体慢 3 倍后又加长一倍（各段时长 ×此值）
    const float NameRise = 0.15f;      // 名字上移淡入时长（落定即起跑，不再叠 0.15s 延迟 + 0.3s 二次淡入）
    const float AutoCloseAfter = 8f;   // 无点击兜底自动关（防卡流程）

    Transform _stand;
    Text _name;
    RectTransform _bgRt;
    CanvasGroup _bgCg, _standCg, _nameCg;
    Vector2 _nameBasePos;
    float _bgTargetAlpha;
    Coroutine _co;
    System.Action _onClosed;

    /// <summary>【2026-11-16 主人需求】正在播「获得佣兵」展示界面（全屏演出）。
    /// 城镇轮询的箭头提示（MercSwapHint 指酒馆那条）要等这场演出关掉、玩家真回到主界面再弹：
    /// 演出层 11500 会把 600 的气泡整个盖住，气泡 5 秒照跑完、标记照写 → 提示等于被吞掉。
    /// </summary>
    public static bool IsShowing { get; private set; }

    /// <summary>播一场获得佣兵演出；关闭（点击 / 超时）后回调 onClosed。预制体缺失时直接回调不阻塞流程。
    /// subtitle 非空时在名字下方显示副标题（引导入队用「已加入小队」；领取场景不传）。
    /// 【2026-12-15 重排】默认名单已清空（不再有开局白给），此闸保留为空数组的幂等守卫：
    /// 小白第 5 关剧情入队 / 塔克 D1 / 酒馆三选一都算真「获得」，照常弹演出。
    /// 若以后恢复默认名单，闸门会重新生效（老行为不丢）。</summary>
    public static void Show(string hireId, System.Action onClosed, string subtitle = null)
    {
        string resolved = MercRosterDefs.ResolveHireId(hireId) ?? hireId;
        if (System.Array.IndexOf(SaveData.DefaultUnlockedMercIds, resolved) >= 0)
        {
            onClosed?.Invoke();
            return;
        }
        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[MercGainCinematic] 找不到预制体 {PrefabPath}——先跑 Tools → 生成获得佣兵演出预制体");
            onClosed?.Invoke();
            return;
        }
        var go = Object.Instantiate(prefab);
        var ui = go.GetComponent<MercGainCinematicUI>() ?? go.AddComponent<MercGainCinematicUI>();
        ui.Play(hireId, onClosed, subtitle);
    }

    void Play(string hireId, System.Action onClosed, string subtitle = null)
    {
        _onClosed = onClosed;
        IsShowing = true;
        var canvas = GetComponent<Canvas>();
        if (canvas != null)
            UICanvasSetup.RefreshPopup(canvas, GameConfig.UiSort.MercGainCinematic);

        // 【2026-11-03 主人拍板「按我的动画来，代码只替换立绘」】佣兵节点回归预制体原样：
        // 旧 2026-10-29 适配在这里把 佣兵 画布改 ScreenSpace 相机渲染并删 CanvasScaler——
        // 运行时改写渲染模式会重算嵌套画布矩形，把主人在预制体里摆的坐标系（佣兵 0.5 缩放
        // × Stand 4 倍）打乱 → 滑入变 4 倍大、位置跑飞。现在不碰 佣兵 画布任何参数，
        // 出场动画照预制体播，代码只换 Stand 的 sprite。
        var mercGo = UiFind.Deep(transform, "\u4F63\u5175");
        // 【2026-11-07】佣兵 画布的缩放/大小完全交给预制体与出场动画，代码一行参数都不写。
        // 旧实现曾在这里把 localScale 强行归一为 1，覆盖了动画里调好的大小，已删。

        var bg = UiFind.Deep(transform, "BG");
        _stand = UiFind.Deep(transform, "Stand");
        var nameTr = UiFind.Deep(transform, "NamePlate");
        if (bg == null || _stand == null || nameTr == null)
        {
            Debug.LogError("[MercGainCinematic] 预制体缺 BG/Stand/NamePlate 节点，演出跳过");
            Done();
            return;
        }
        _bgRt = bg as RectTransform;

        // 【2026-11-07 主人拍板「按父节点整体等比缩放」】旧做法把 panl 拉伸铺满根画布，
        // 只有背景矩形变大；立绘/名字/特效都是 panl 中心锚固定坐标，不跟着父矩形走 →
        // 「界面放大了、佣兵还是原来大小、和原来位置对不上」。现在 panl 保持预制体原样
        // （100×100 中心节点，锚点/尺寸一行不写），只给它一次等比 localScale：
        // 所有子节点（BG/佣兵/NamePlate/特效）一起等比放大，相对位置一个像素不变，
        // 展示动画里调好的大小数值一个不碰。chuchang.anim 只绑 panl 的子节点轨道，
        // 没有 panl 自身的 m_LocalScale，不会被 Animator 覆盖。
        // 背景单独拉伸铺满根画布（offset 按根画布尺寸反算，天然吃掉 panl 的缩放），
        // 即主人给的「如果有拉伸就只拉伸背景，或者按高度适配」。
        // 标准屏 s=1 → 与改动前完全一致；瘦屏按逻辑高/设计高等比放大。
        var panlRt = UiFind.Deep(transform, "panl") as RectTransform;
        var viewRootRt = transform as RectTransform;   // 与下方紫色背景板那段的 rootRt 区分，避免重复声明
        if (panlRt != null)
        {
            float s = Mathf.Clamp(
                UiLayoutStretch.ResolveUiLogicalHeight() / GameConfig.DESIGN_HEIGHT, 1f, 1.3f);
            panlRt.localScale = new Vector3(s, s, 1f);
            if (_bgRt != null && viewRootRt != null)
            {
                Canvas.ForceUpdateCanvases();
                // BG 是 anchor 0~1 的 stretch：rect = panl.rect + 两端 offset。
                // 目标局部尺寸 = 根画布尺寸 / s，乘回 s 后世界尺寸正好等于根画布 → 背景全屏不裁边。
                float extraW = viewRootRt.rect.width / s - panlRt.rect.width;
                float extraH = viewRootRt.rect.height / s - panlRt.rect.height;
                var half = new Vector2(extraW * 0.5f, extraH * 0.5f);
                _bgRt.offsetMin = -half;
                _bgRt.offsetMax = half;
            }
        }

        // 【2026-11-01 主人拍板「直接把背景全屏就行」】紫色背景板 佣兵/bg 不再按预制体固定矩形摆、
        // 也不再量缝补缝：直接把它的可视矩形撑到根画布大小（世界四角对齐，InverseTransformPoint
        // 回父级局部空间，天然吃掉 佣兵 嵌套画布的缩放），任何屏比从上到下都盖满、无缝。
        // 出场动画对 佣兵/bg 只有 m_Color.a 淡入淡出轨道，不碰矩形，不受影响。
        Canvas.ForceUpdateCanvases();
        var mercBgTf = mercGo != null ? mercGo.Find("bg") : null;
        if (mercBgTf is RectTransform mercBgRt)
        {
            var rootRt = transform as RectTransform;
            var parentRt = mercBgRt.parent as RectTransform;
            if (rootRt != null && parentRt != null)
            {
                var wc = new Vector3[4];
                rootRt.GetWorldCorners(wc);
                Vector2 p0 = parentRt.InverseTransformPoint(wc[0]);   // 根画布左下 → 父级局部
                Vector2 p2 = parentRt.InverseTransformPoint(wc[2]);   // 根画布右上 → 父级局部
                mercBgRt.localScale = Vector3.one;
                mercBgRt.anchorMin = new Vector2(0.5f, 0.5f);
                mercBgRt.anchorMax = new Vector2(0.5f, 0.5f);
                mercBgRt.pivot = new Vector2(0.5f, 0.5f);
                mercBgRt.sizeDelta = p2 - p0;                         // 父级局部空间下的根画布尺寸
                mercBgRt.anchoredPosition = (p0 + p2) * 0.5f;         // 中心对齐根画布中心
            }
        }
        else if (mercGo != null)
        {
            Debug.LogError("[MercGainCinematic] 佣兵 下缺 bg 节点（紫色背景板铺不了全屏）");
        }

        // 副标题（可选）：挂在 NamePlate 子节点，随名字一起淡入上移；null / 空 → 隐藏
        var subTr = nameTr.Find("SubTitle");
        if (subTr != null)
        {
            var subTxt = subTr.GetComponent<Text>();
            bool hasSub = !string.IsNullOrEmpty(subtitle);
            if (subTxt != null) subTxt.text = subtitle;
            subTr.gameObject.SetActive(hasSub);
        }

        _bgCg = EnsureGroup(bg.gameObject, out _bgTargetAlpha);
        // 【2026-10-28 主人重做预制体】Stand 不再压 alpha：出场动画由 panl 上的 Animator 负责
        // （chuchang 片段只动 Stand 位置/缩放和 bg 图淡入，**没有 Stand 的 alpha 轨道**），
        // 这里若再把 CanvasGroup 压 0，立绘会全程隐形。只取/补组件不动 alpha（程序化退路仍要用）。
        _standCg = _stand.GetComponent<CanvasGroup>() ?? _stand.gameObject.AddComponent<CanvasGroup>();
        _nameCg = EnsureGroup(nameTr.gameObject, out _);

        // 【2026-11-01 主人报「到了展示环节我加的特效都没有了」·修】删掉代码对特效的全部干预
        // （原 2026-10-20 口径：开场 Stop + playOnAwake=false、CoPlay 统一 Play）。根因：重做后的
        // 出场动画把 BG 下特效节点（TreasureChestGlowRays / BasicZoneYellow）摆成「0 秒关、4.52 秒
        // 才开」——统一 Play 时节点还没被动画激活（activeInHierarchy=false）播了个空；等动画打开
        // 节点时 playOnAwake 已被代码关掉，再没人调 Play → 展示环节节点亮着、特效全空。
        // 现在特效时机完全归预制体/动画：playOnAwake 保持预制体值，节点被动画 SetActive(true) 的
        // 瞬间 OnEnable 自动开播，主人在预制体里加什么特效就播什么特效，代码一个不碰。

        // 2026-10-20 主人报「背景拉伸后人物离开台子」：先把立绘/名字/BG 特效贴回背景台子，
        // 再取 _nameBasePos（名字动画基准要取贴台后的位置）
        FitStageAlignment(nameTr);

        // 【2026-10-31 主人报「背景没有全屏有个缝」】panl 的顶部避让整体删除：
        // EnsureTopOffset 内部恒定附带顶栏专用的固定下移量 TopBarExtraDropUnits=20
        //（SafeAreaFitter.TotalTopInsetUnits），全屏背景跟着下移就会在顶部露出一条
        // 底层界面的缝——编辑器/无刘海机也照露。全屏演出背景不做顶部避让：
        // 背景图里「恭喜获得」横幅顶沿距顶约 126 设计单位，常规刘海（≈90~110）盖不到。
        // 底部手势条避让只挂 NamePlate：只挪名字、不动 panl → BG 四边始终铺满全屏。
        // 必须挂在 FitStageAlignment 之后——SafeAreaFitter.Offset 模式把「当前 anchoredPosition」当基准，
        // 贴台 ×k 的 y 与 safeArea 偏移叠加而非被覆盖；名字基准 _nameBasePos 也在本次挂载后取值，
        // 使底部手势条偏移一并算进名字动画基准（CoNameIn 的每帧覆写不再把它抹掉）。
        SafeAreaFitter.EnsureBottomOffset(nameTr as RectTransform);

        _name = nameTr.GetComponent<Text>();
        _nameBasePos = nameTr.GetComponent<RectTransform>().anchoredPosition;

        ApplyPortrait(hireId);
        ApplyName(hireId);

        var btn = bg.GetComponent<Button>() ?? bg.gameObject.AddComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(Close);
        // 【2026-10-24 主人拍板】点背景只关闭，不要缩放：UICanvasSetup.RefreshPopup 已给全屏
        // BG 按钮自动挂了 UiButtonPressFeedback（按下整屏缩到 0.94 + 变暗一闪），这里压掉。
        UiButtonPressFeedback.Suppress(bg.gameObject);

        _co = StartCoroutine(CoPlay());
    }

    void ApplyName(string hireId)
    {
        if (_name == null) return;
        bool hasRoster = MercRosterDefs.TryGetByHireId(hireId, out var rd);
        string fullName = hasRoster && !string.IsNullOrEmpty(rd.Name) ? rd.Name : hireId;
        _name.text = fullName;
        var rarity = hasRoster ? rd.Rarity : MercRosterDefs.MercRarity.Common;
        var c = RarityPalette.Get(rarity);
        c.a = 1f;
        _name.color = c;
    }

    /// <summary>
    /// 立绘按 hireId 刷（2026-10-20 修·主人报「人物立绘不对」）：预制体 Stand 摆的是 H011
    /// 路加的静态图，此前代码只刷名字从不换图 → 获得谁都显示路加。统一入口
    /// MercPortraitSprites.GetStand（与酒馆招募卡/图鉴同源，预制体摆的 H011 也是这套）；
    /// 只换 sprite 不动排版。取不到 LogError 并清空，不留上一次的图（同 MercObtainPopupUI 口径）。
    /// </summary>
    void ApplyPortrait(string hireId)
    {
        if (_stand == null) return;
        var img = _stand.GetComponent<Image>();
        if (img == null)
        {
            Debug.LogError("[MercGainCinematic] Stand 节点上没有 Image，立绘不显示");
            return;
        }
        var sp = MercPortraitSprites.GetStand(hireId);
        if (sp == null)
            Debug.LogError("[MercGainCinematic] 取不到佣兵立绘 " + hireId +
                           "（Resources/Icons/MercStand/ 下缺图，需主人补图）");
        img.sprite = sp;
        img.enabled = sp != null;
        MercRarityFx.ApplyPortraitShine(img, hireId);   // 【2026-11-05】传奇佣兵立绘金色流光
    }

    /// <summary>
    /// 2026-10-20 主人报「随着背景拉伸，人物离开背景上台子位置了」的贴台适配（本界面专属）：
    /// BG 是拉伸铺满（锚点 0~1 + Simple 拉伸），瘦屏逻辑高会超过 1280，背景图里的台子随拉伸
    /// 上下移动；而 NamePlate（-437）/ BG 下特效（台子光圈 -292、光线 134）都是固定坐标 → 飘离台子。
    /// 修法：名字/BG 特效的 y 一律乘「BG 实际高 ÷ 设计高 1280」——归一化后钉在背景图同一个点上。
    /// 720×1280 设计分辨率下因子=1，预制体摆的值一个像素不动；只有被拉伸时才补偿。x 居中不动。
    /// 【2026-11-03 主人拍板「按我的动画来」】立绘 Stand 从此不参与贴台缩放：它的 y 是主人
    /// 出场动画的轨道数据，代码每帧 ×k 会跟动画抢位置（也是 11-01「砸完还往下移」的根源），
    /// 这里只保留名字与 BG 特效的补偿，Stand 的位置/缩放一律以动画为准。
    /// </summary>
    void FitStageAlignment(Transform nameTr)
    {
        if (_bgRt == null) return;
        Canvas.ForceUpdateCanvases();
        float h = _bgRt.rect.height;
        if (h <= 0f) h = (transform as RectTransform).rect.height;   // 兜底读根画布
        if (h <= 0f) return;
        float k = h / GameConfig.DESIGN_HEIGHT;
        if (Mathf.Approximately(k, 1f)) return;

        // 名字：跟台子走（必须在取 _nameBasePos 之前调，见 Play 里的顺序）
        var nrt = nameTr as RectTransform;
        if (nrt != null)
            nrt.anchoredPosition = new Vector2(nrt.anchoredPosition.x, nrt.anchoredPosition.y * k);

        // BG 下特效（台子光圈 BasicZoneYellow / 光线 TreasureChestGlowRays）跟着背景里的位置走
        for (int i = 0; i < _bgRt.childCount; i++)
        {
            var child = _bgRt.GetChild(i);
            var p = child.localPosition;
            child.localPosition = new Vector3(p.x, p.y * k, p.z);
        }
    }

    static CanvasGroup EnsureGroup(GameObject go, out float targetAlpha)
    {
        var img = go.GetComponent<Image>();
        targetAlpha = img != null ? img.color.a : 1f;
        var cg = go.GetComponent<CanvasGroup>() ?? go.AddComponent<CanvasGroup>();
        cg.alpha = 0f;
        return cg;
    }

    IEnumerator CoPlay()
    {
        float t = 0f;
        // ① 背景先出现
        while (t < BgFadeIn) { t += Time.unscaledDeltaTime; _bgCg.alpha = _bgTargetAlpha * Mathf.Clamp01(t / BgFadeIn); yield return null; }
        _bgCg.alpha = _bgTargetAlpha;

        // ② 立绘登场（2026-10-28 主人重做预制体）：出场动画已由 panl 上的 Animator 制作
        //    （lihui 控制器 + chuchang 片段，4.85s 非循环），Instantiate 后自动播；
        //    代码只负责等它播完再出名字。取不到 Animator/控制器时 LogError 并退回
        //    旧的三段式程序化登场（CoPortraitEntrance），不让演出整段报废。
        var anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.runtimeAnimatorController != null)
        {
            // 【2026-11-04 主人拍板「动画连续播完不冻住」】抽奖/进关阶段 Time.timeScale=0，
            // Animator 默认 Normal 按缩放时间推进 → 整段 chuchang 卡在 t=0 的 scale=4，
            // 12s 保护超时后 anim.enabled=false 又把它永久冻在 4 倍（截图里那个巨大立绘）。
            // 改按真实时间连续推进：4.85s 完整播完，4.5→4.85 连续缩到 1，不跳不冻。
            // 只改运行时更新模式，预制体与 chuchang.anim 都不动。
            anim.updateMode = AnimatorUpdateMode.UnscaledTime;
            // 【2026-11-03 主人拍板「按我的动画来」】动画期间代码不再每帧改写 Stand y
            // （旧 LateUpdate ×k 贴台已删），位置/缩放全程以预制体动画轨道为准。
            yield return CoWaitEntranceDone(anim, BgFadeIn);
            // chuchang 是非循环片段，播完停在末帧（落定 scale=1）；禁用 Animator 只是不再覆写属性，
            // 不是把画面冻在中途——最后一帧姿态即最终落点。
            anim.enabled = false;
        }
        else
        {
            Debug.LogError("[MercGainCinematic] 预制体上没有可用的 Animator/控制器（出场动画不播），退回程序化登场");
            yield return StartCoroutine(CoPortraitEntrance());
        }

        // ③ 名字从脚下淡入上移（立绘落定即起跑，不再叠额外延迟与二次淡入）
        yield return StartCoroutine(CoNameIn());

        // ④ 等点击 / 超时（点击即 Close 直接销毁，协程随之结束，无需 _closing 标记）
        float wait = 0f;
        while (wait < AutoCloseAfter)
        {
            wait += Time.unscaledDeltaTime;
            yield return null;
        }
        Close();
    }

    /// <summary>
    /// 等 panl 上的出场动画播完。
    /// 【2026-11-14 修「名字比以前更慢」】改按出场片段的真实时长计时，不再看
    /// 「当前状态 length &gt; 0 且 normalizedTime ≥ 1」：现版 lihui.controller 给 chuchang 挂了
    /// exitTime 0.948（4.6s）自动过渡到 idle（单帧、0 长度片段），过渡完成后当前状态变成 idle、
    /// length = 0 → 旧判据永不成立，只能白等 12s 保护超时，名字从 5.3s 被拖到 12.45s 才出现。
    /// 现在取出场片段时长（chuchang 4.85s；idle 是 0 长度单帧，取不到就走最长片段）计时，
    /// 主人以后改动画长度自动跟随，代码不写死秒数。
    /// 12s 真实时间上限保留： Animator 被异常关掉/状态机卡死时不至于把整个演出卡死。
    /// 【2026-11-04 主人拍板「动画连续播完不冻住」】超时也不能把立绘冻在中途 4 倍姿态：
    /// 先把当前状态推到末帧（落定 scale=1）再退出，避免任何异常下出现「卡住 + 硬跳」。
    /// 【2026-11-14 再修「名字还是慢」】Animator 从 Instantiate 起播，旧代码先花 BgFadeIn 0.25s
    /// 再从 0 计满 dur，比动画落定多等 0.25s；elapsed = 动画已播的真实时间，等待按动画起点对齐。
    /// 只改计时基准，按片段时长计时 / 12s 上限 / 推末帧三条逻辑一行不动。
    /// </summary>
    IEnumerator CoWaitEntranceDone(Animator anim, float elapsed)
    {
        float dur = 0f;
        var cur = anim.GetCurrentAnimatorClipInfo(0);
        if (cur != null && cur.Length > 0 && cur[0].clip != null) dur = cur[0].clip.length;
        if (dur <= 0f)
        {
            var ac = anim.runtimeAnimatorController;
            if (ac != null)
                foreach (var c in ac.animationClips)
                    if (c != null && c.length > dur) dur = c.length;
        }
        if (dur <= 0f) dur = 12f;   // 取不到片段时长就只走上限保护

        float t = 0f;
        while (t + elapsed < dur && t < 12f)
        {
            t += Time.unscaledDeltaTime;
            if (!anim.isActiveAndEnabled) yield break;
            yield return null;
        }

        var end = anim.GetCurrentAnimatorStateInfo(0);
        if (end.length > 0f && end.normalizedTime < 1f)
        {
            anim.Play(end.shortNameHash, 0, 1f);
            anim.Update(0f);
        }
    }

    /// <summary>
    /// 立绘三段式登场（2026-10-27 晚主人二次拍板·全程慢 3 倍 + 完整出画横移版）：
    /// ① 3 倍大淡入，上半身取景从右侧屏幕外一路移到左侧屏幕外；
    /// ② 下半身取景从左侧屏幕外移回右侧屏幕外（换 y 的瞬间在画外，看不见跳变）；
    /// ③ 跳到落点的正上方（完全出上边界）→ 加速猛砸落位，落地一压（0.92）一弹回正，落定值严格还原。
    /// 出画幅度按父容器实际宽高 + 立绘 3 倍视觉尺寸推导，不写死布局尺寸；
    /// 动画只改 alpha / scale / anchoredPosition 相对偏移，结束严格还原预制体值。
    /// </summary>
    IEnumerator CoPortraitEntrance()
    {
        var srt = (RectTransform)_stand;
        Canvas.ForceUpdateCanvases();
        Vector2 basePos = srt.anchoredPosition;             // 预制体摆的落定位置
        float baseScale = srt.localScale.x;                 // 预制体摆的落定缩放（应为 1）
        float w = srt.rect.width;
        float h = srt.rect.height;
        if (w <= 0f || h <= 0f)                             // rect 未就绪的极端兜底，量级对齐设计分辨率
        {
            w = GameConfig.DESIGN_WIDTH;
            h = GameConfig.DESIGN_HEIGHT;
        }
        var prt = _stand.parent as RectTransform;           // 出画边界按父容器实际宽高算
        float halfW = prt != null ? prt.rect.width * 0.5f : GameConfig.DESIGN_WIDTH * 0.5f;
        float halfH = prt != null ? prt.rect.height * 0.5f : GameConfig.DESIGN_HEIGHT * 0.5f;
        const float ExitMargin = 40f;                       // 完全出画后再多挪的余量
        float visualHalfW = w * ZoomScale * 0.5f;           // 3 倍时立绘半宽
        // pivot=底部中心：底边即 anchored y；完全出画 = 视觉边缘越过父容器边界再多挪余量
        float exitRight = (halfW - basePos.x) + visualHalfW + ExitMargin;   // ①起点：完全出右边界
        float exitLeft  = -(halfW + basePos.x) - visualHalfW - ExitMargin;  // ①终点/②起点：完全出左边界
        float dropY = (halfH - basePos.y) + ExitMargin;     // ③起点：正上方完全出上边界
        float upperY = -(ZoomScale - 0.9f) * h;             // ①上半身取景：立绘顶部落到脚底上方 0.9h 处
        float lowerY = -(ZoomScale - 2.2f) * h;             // ②下半身取景：露出腿脚
        // 全程慢 3 倍后再长一倍（2026-10-27 晚主人拍板：SlowMo=6）
        float durSweep1 = (HeadIn + BodySlide * 0.5f) * SlowMo;
        float durSweep2 = BodySlide * SlowMo;
        float durSlam = SlamIn * SlowMo;
        float durSettle = SlamSettle * SlowMo;
        float t;

        // ① 3 倍大·上半身从右侧屏幕外 → 左侧屏幕外（起点已在画外，淡入只是保险）
        srt.localScale = Vector3.one * baseScale * ZoomScale;
        srt.anchoredPosition = basePos + new Vector2(exitRight, upperY);
        t = 0f;
        while (t < durSweep1)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / durSweep1);
            _standCg.alpha = Mathf.Clamp01(t / (HeadIn * SlowMo));
            float ease = u * u * (3f - 2f * u);             // smoothstep：两端缓、中间匀速扫过
            srt.anchoredPosition = basePos + new Vector2(Mathf.Lerp(exitRight, exitLeft, ease), upperY);
            yield return null;
        }
        _standCg.alpha = 1f;

        // ② 下半身从左侧屏幕外 → 右侧屏幕外（y 换档发生在画外）
        t = 0f;
        while (t < durSweep2)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / durSweep2);
            float ease = u * u * (3f - 2f * u);
            srt.anchoredPosition = basePos + new Vector2(Mathf.Lerp(exitLeft, exitRight, ease), lowerY);
            yield return null;
        }
        srt.anchoredPosition = basePos + new Vector2(exitRight, lowerY);

        // ③ 跳到落点正上方（完全出画）→ 加速猛砸回落 + 落地一压一弹
        srt.anchoredPosition = basePos + new Vector2(0f, dropY);
        t = 0f;
        while (t < durSlam)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / durSlam);
            float ease = u * u;                              // easeIn：越落越快，砸感
            srt.localScale = Vector3.one * baseScale * Mathf.Lerp(ZoomScale, 0.92f, ease);
            srt.anchoredPosition = basePos + new Vector2(0f, Mathf.Lerp(dropY, 0f, ease));
            yield return null;
        }
        srt.localScale = Vector3.one * baseScale * 0.92f;    // 落地瞬间压扁
        srt.anchoredPosition = basePos;                      // 落定 = 预制体位置
        t = 0f;
        while (t < durSettle)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / durSettle);
            // 0.92 → 过冲 1.04 → 回正 1，正弦半波 + 线性抬升模拟弹回（u=1 时恰好回到 baseScale）
            float s = baseScale * (0.92f + (1.04f - 0.92f) * Mathf.Sin(u * Mathf.PI) + (u * 0.08f));
            srt.localScale = Vector3.one * s;
            yield return null;
        }
        srt.localScale = Vector3.one * baseScale;            // 回正 = 预制体缩放
        _standCg.alpha = 1f;
    }

    IEnumerator CoNameIn()
    {
        float t = 0f;
        while (t < NameRise)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / NameRise);
            float ease = 1f - (1f - u) * (1f - u);
            _nameCg.alpha = ease;
            var rt = _name.transform.GetComponent<RectTransform>();
            rt.anchoredPosition = _nameBasePos + new Vector2(0f, (1f - ease) * 26f);
            yield return null;
        }
        _nameCg.alpha = 1f;
        _name.transform.GetComponent<RectTransform>().anchoredPosition = _nameBasePos;
    }

    /// <summary>点击任意处 / 超时 → 直接关闭。
    /// 【2026-10-22 主人拍板】原实现是 0.2 秒全体淡出，主人看「背景像被缩放了一下」；改为不要任何动画，点击立即关。</summary>
    public void Close()
    {
        Done();
    }

    void Done()
    {
        var cb = _onClosed;
        _onClosed = null;
        IsShowing = false;
        Destroy(gameObject);
        cb?.Invoke();
    }

    /// <summary>场景卸载 / 异常销毁也要把状态位放干净：残留 true 会让酒馆提示永久不弹。</summary>
    void OnDestroy()
    {
        IsShowing = false;
    }
}
