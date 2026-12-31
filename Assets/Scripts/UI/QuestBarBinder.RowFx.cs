using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>任务栏：完成态 / 盖章 / 横条刷新滑入动效（从主文件按行数阈值分片出来）。</summary>
public partial class QuestBarBinder
{
    // ── 完成态表现（2026-12-30 主人拍板）：主线/日常行「已完成未领取」时 行变暗 + 任务条中间显示「任务完成」图标 ──
    /// <summary>完成态变暗系数：行内图元原色 × 该系数（只压 RGB，alpha 不动；从原色算，不累乘）。</summary>
    const float DoneDimFactor = 0.55f;
    /// <summary>「任务完成」图标资源（Resources 路径，与任务栏其它图同目录）。</summary>
    const string ArtTaskDonePath = "UI/Art/Main/任务栏/任务完成";
    /// <summary>图标在行内的位置（行中心锚点系）与尺寸：落在「正文右缘 ~ 前往箭头左缘」的空位。
    /// 【2026-12-30 二轮】主人「图标可再大点 再往左点」：42→54，x 215→190（想再调只改这两个值）。</summary>
    static readonly Vector2 DoneMarkPos = new Vector2(190f, -13f);
    const float DoneMarkSize = 54f;

    // ── 盖章动效（2026-12-30 主人「任务完成时要有个盖章的动效：先变暗，然后这个图标从大瞬间变小回弹一下」）──
    /// <summary>盖章起手图标倍数（行先变暗，图标以大姿态悬一下再砸下）。</summary>
    const float StampStartScale = 2.6f;
    /// <summary>大图标悬停一拍（秒）：先把变暗和图标亮相看清，再瞬间缩小。
    /// 【2026-12-31 主人「盖上完成标志有点太快了」】0.07 → 0.14，大图标先看清再落印。</summary>
    const float StampHoldSec = 0.14f;
    /// <summary>大图标瞬间缩小（秒）：从大缩到略小于基准（压过一点像盖章落印）。0.10 → 0.14。</summary>
    const float StampDropSec = 0.14f;
    /// <summary>缩到底后的回弹归位（秒）：OutBack 带过冲回一下再精确回 1。0.16 → 0.22。</summary>
    const float StampBounceSec = 0.22f;
    /// <summary>瞬间缩小的落点（相对基准 1 略小，回弹的起点）。</summary>
    const float StampSqueezeScale = 0.86f;

    // ── 横条刷新特效（2026-12-30 主人「点了后加一个横条的刷新特效」；2026-12-31 主人「任务条从左边滑进来，滑完再盖章」）──
    //   参照逐行弹入 CoRowPopIn：起始摆在左外侧（RowSlideOut）→ 滑到基准位（ease-out-cubic）+ 前 40% 淡入，unscaled；
    //   时长比逐行弹入（0.114s）放慢，避免看起来像「闪现进来」；滑入期间先把完成图标藏掉（scale 0），
    //   滑完再接力播盖章（ReplayRowStamp），不再和滑入同时起手。不动 anchor / pivot / sizeDelta，播完精确还原基准值。
    /// <summary>刷新滑入时长（秒）：肉眼看得清的左侧滑入。</summary>
    const float RefreshSlideSec = 0.30f;

    /// <summary>一行的完成态表现（变暗 + 中间 ✓ 图标）：原色只在 Bind 记一次，变暗/还原都从原色算。</summary>
    class RowDoneFx
    {
        public Graphic[] graphics;
        public Color[] baseColors;
        public GameObject mark;
        public bool applied;
        public Coroutine stampCo;
    }
    RowDoneFx _mainDoneFx, _dailyDoneFx;

    /// <summary>一行的横条刷新展开动画记录（用于重入先还原、OnDisable 中断也还原，不留缩放/位置/透明残留）。</summary>
    class RowRefreshAnim
    {
        public Vector2 basePos;
        public Vector3 baseScale;
        public float baseAlpha;
        public Coroutine co;
    }
    readonly Dictionary<Transform, RowRefreshAnim> _rowRefreshAnims = new Dictionary<Transform, RowRefreshAnim>();

    /// <summary>
    /// 【2026-12-30 主人拍板】建一行的完成态表现：行变暗 + 任务条中间显示「任务完成」图标。
    /// 只收【行的直接子节点】上的图元（Icon 底图 / Name 行名 / Info 正文 / 前往 箭头）——
    /// 不能递归收：两行制下支线行挂在主线行里面，递归会把支线行一起变暗。
    /// 图标运行时新建（不改预制体），层级排在行内最后（盖在底图/正文之上），raycastTarget=false（点击仍由行按钮接）。
    /// </summary>
    RowDoneFx BuildRowDoneFx(Transform row)
    {
        if (row == null) return null;
        var fx = new RowDoneFx();
        var list = new List<Graphic>();
        for (int i = 0; i < row.childCount; i++)
        {
            var g = row.GetChild(i).GetComponent<Graphic>();
            if (g != null) list.Add(g);
        }
        fx.graphics = list.ToArray();
        fx.baseColors = new Color[fx.graphics.Length];
        for (int i = 0; i < fx.graphics.Length; i++) fx.baseColors[i] = fx.graphics[i].color;

        var go = new GameObject("DoneMark", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(row, false);
        var img = go.GetComponent<Image>();
        img.sprite = LoadArt(ArtTaskDonePath, "任务完成图标");
        img.color = Color.white;
        img.preserveAspect = true;
        img.raycastTarget = false;
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = DoneMarkPos;
        rt.sizeDelta = new Vector2(DoneMarkSize, DoneMarkSize);
        rt.localScale = Vector3.one;
        go.SetActive(false);
        fx.mark = go;
        return fx;
    }

    /// <summary>
    /// 套/撤完成态：变暗 = 行内图元颜色 ×DoneDimFactor（从原色算，不累乘）+ 显示/隐藏中间 ✓ 图标。
    /// 【2026-12-30 二轮】行进入完成态（含每次进主界面首次刷到可领取、以及游戏中任务刚完成）时，
    /// 先立即变暗并亮出大图标，再播「盖章」协程（大图标瞬间缩小 → 回弹归位）；
    /// 已在完成态的后续 0.5s 轮询 Refresh 因 applied==done 直接返回，不重播、不闪。
    /// </summary>
    void ApplyRowDone(RowDoneFx fx, bool done)
    {
        if (fx == null || fx.applied == done) return;
        bool playStamp = done;
        fx.applied = done;

        // 切状态前先收尾上一段可能还在跑的盖章，避免旧协程继续写新状态图标
        if (fx.stampCo != null)
        {
            StopCoroutine(fx.stampCo);
            fx.stampCo = null;
        }

        for (int i = 0; i < fx.graphics.Length; i++)
        {
            var g = fx.graphics[i];
            if (g == null) continue;
            Color c = fx.baseColors[i];
            g.color = done ? new Color(c.r * DoneDimFactor, c.g * DoneDimFactor, c.b * DoneDimFactor, c.a) : c;
        }

        if (fx.mark == null) return;
        var mrt = fx.mark.transform as RectTransform;
        fx.mark.SetActive(done);
        if (mrt != null) mrt.localScale = Vector3.one;   // 先归零基准，盖章协程再从大起手

        if (playStamp && gameObject.activeInHierarchy && fx.mark.activeInHierarchy)
        {
            fx.mark.transform.SetAsLastSibling();   // 确保盖在行内文字之上
            fx.stampCo = StartCoroutine(CoStampMark(fx, mrt));
        }
    }

    /// <summary>
    /// 【2026-12-30】已处于完成态时重播盖章动效：有多个完成待领任务时点掉一条，下一条顶上仍是完成态
    /// （applied 不变，ApplyRowDone 直接返回不重播），由领取点击处显式调用本方法把盖章动效重播一遍。
    /// </summary>
    void ReplayRowStamp(RowDoneFx fx)
    {
        if (fx == null || !fx.applied || fx.mark == null) return;
        if (!gameObject.activeInHierarchy || !fx.mark.activeInHierarchy) return;
        if (fx.stampCo != null)
        {
            StopCoroutine(fx.stampCo);
            fx.stampCo = null;
        }
        var mrt = fx.mark.transform as RectTransform;
        if (mrt != null) mrt.localScale = Vector3.one;
        fx.mark.transform.SetAsLastSibling();
        fx.stampCo = StartCoroutine(CoStampMark(fx, mrt));
    }

    /// <summary>
    /// 盖章动效：行已变暗 → 大图标悬停一拍 → 瞬间缩小（略压过基准到 StampSqueezeScale）→ OutBack 回弹 → 精确回 1。
    /// 全程 unscaled（主界面 timeScale 可能被动过也不受影响）；图标 scale 基准恒为 1。
    /// </summary>
    System.Collections.IEnumerator CoStampMark(RowDoneFx fx, RectTransform markRt)
    {
        // ① 悬停一拍：先看到行变暗 + 大图标
        float t = 0f;
        while (t < StampHoldSec)
        {
            if (markRt == null) { if (fx != null) fx.stampCo = null; yield break; }
            t += Time.unscaledDeltaTime;
            markRt.localScale = Vector3.one * StampStartScale;
            yield return null;
        }

        // ② 瞬间缩小：ease-in 加速下落，落到 StampSqueezeScale（略压扁过冲）
        t = 0f;
        while (t < StampDropSec)
        {
            if (markRt == null) { if (fx != null) fx.stampCo = null; yield break; }
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / StampDropSec);
            float e = u * u;
            float s = Mathf.Lerp(StampStartScale, StampSqueezeScale, e);
            markRt.localScale = Vector3.one * s;
            yield return null;
        }

        // ③ 回弹归位：从略小弹回 1（OutBack 过冲到略大再落回，「回弹一下」）
        t = 0f;
        while (t < StampBounceSec)
        {
            if (markRt == null) { if (fx != null) fx.stampCo = null; yield break; }
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / StampBounceSec);
            float e = StampEaseOutBack(u, 1.7f);
            float s = Mathf.LerpUnclamped(StampSqueezeScale, 1f, e);
            markRt.localScale = Vector3.one * s;
            yield return null;
        }

        if (markRt != null) markRt.localScale = Vector3.one;
        if (fx != null) fx.stampCo = null;
    }

    static float StampEaseOutBack(float u, float c1)
    {
        float c3 = c1 + 1f;
        float p = u - 1f;
        return 1f + c3 * p * p * p + c1 * p * p;
    }

    /// <summary>停掉指定行的横条刷新协程并按记录还原（basePos/baseScale/baseAlpha 三者一起）。</summary>
    void StopRowRefresh(Transform row)
    {
        if (row == null || !_rowRefreshAnims.TryGetValue(row, out var rec) || rec == null) return;
        _rowRefreshAnims.Remove(row);
        if (rec.co != null) StopCoroutine(rec.co);
        var rt = row as RectTransform;
        if (rt != null)
        {
            rt.anchoredPosition = rec.basePos;
            rt.localScale = rec.baseScale;
        }
        var cg = row.GetComponent<CanvasGroup>();
        if (cg != null) cg.alpha = rec.baseAlpha;
        // 滑入期间被中断时完成图标可能还停在 scale 0（藏图标），归 1 防残留
        var fx = DoneFxFor(row);
        if (fx != null && fx.mark != null) fx.mark.transform.localScale = Vector3.one;
    }

    /// <summary>行对应的完成态表现（主线 / 日常），用于滑入中断时还原图标缩放。</summary>
    RowDoneFx DoneFxFor(Transform row)
    {
        if (row == _rowMain) return _mainDoneFx;
        if (row == _rowDaily) return _dailyDoneFx;
        return null;
    }

    void StopAllRowRefresh()
    {
        // 先拷 key 防遍历中删元素；逐个 StopRowRefresh 自会从字典移除并还原
        var keys = new List<Transform>(_rowRefreshAnims.Keys);
        for (int i = 0; i < keys.Count; i++) StopRowRefresh(keys[i]);
    }

    /// <summary>
    /// 【2026-12-30 二轮 / 2026-12-31 改】点击领取后横条刷新特效：任务条从左外侧滑入
    /// （与逐行弹入 CoRowPopIn 同一套手感：RowSlideOut 位移 + ease-out-cubic + 前 40% 淡入，时长 RefreshSlideSec），
    /// 滑完再接力播盖章（ReplayRowStamp）——滑入期间先藏完成图标，避免「没滑进来就先扣章」。
    /// 播完精确还原基准位置/缩放/透明度。
    /// </summary>
    void PlayRowRefreshFx(Transform row, RowDoneFx stampFx)
    {
        if (row == null || !row.gameObject.activeInHierarchy) return;
        StopRowRefresh(row);   // 上一次还没播完先还原，再从头播

        var rt = row as RectTransform;
        if (rt == null) return;
        var cg = GetRowPopGroup(rt);   // 没有 CanvasGroup 就建一个（仅借 alpha 做淡入，交互设置与原弹入一致）
        var rec = new RowRefreshAnim
        {
            basePos = rt.anchoredPosition,
            baseScale = rt.localScale,
            baseAlpha = cg != null ? cg.alpha : 1f
        };

        // 滑入期间先藏完成图标（scale 0），等滑完由 ReplayRowStamp 从大起手盖下来
        if (stampFx != null && stampFx.applied && stampFx.mark != null)
        {
            if (stampFx.stampCo != null)
            {
                StopCoroutine(stampFx.stampCo);
                stampFx.stampCo = null;
            }
            stampFx.mark.transform.localScale = Vector3.zero;
        }

        rec.co = StartCoroutine(CoRowRefreshOpen(rt, rec, stampFx));
        _rowRefreshAnims[row] = rec;
    }

    System.Collections.IEnumerator CoRowRefreshOpen(RectTransform rt, RowRefreshAnim rec, RowDoneFx stampFx)
    {
        // 注意：Unity 的 StopCoroutine 不会执行协程 finally 块，中断还原靠 StopRowRefresh 用 rec 里的基准值写回
        Vector2 fromPos = new Vector2(rec.basePos.x - RowSlideOut, rec.basePos.y);
        rt.anchoredPosition = fromPos;
        float t = 0f;
        while (t < RefreshSlideSec)
        {
            if (rt == null || rec == null) yield break;
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / RefreshSlideSec);
            float ease = 1f - (1f - u) * (1f - u) * (1f - u);   // ease-out-cubic（同 CoRowPopIn）
            rt.anchoredPosition = new Vector2(Mathf.Lerp(fromPos.x, rec.basePos.x, ease), rec.basePos.y);
            var cg = rt.GetComponent<CanvasGroup>();
            if (cg != null) cg.alpha = rec.baseAlpha * Mathf.Clamp01(u / 0.4f);
            yield return null;
        }

        if (rt != null)
        {
            rt.localScale = rec.baseScale;
            rt.anchoredPosition = rec.basePos;
            var cg = rt.GetComponent<CanvasGroup>();
            if (cg != null) cg.alpha = rec.baseAlpha;
        }
        if (rt != null && _rowRefreshAnims.TryGetValue(rt, out var cur) && cur == rec)
            _rowRefreshAnims.Remove(rt);

        // 滑入完成 → 再盖章（仍处于完成待领态才扣）
        if (stampFx != null && stampFx.applied && stampFx.mark != null && gameObject.activeInHierarchy)
            ReplayRowStamp(stampFx);
    }
}
