using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 佣兵 / 宠物出屏边缘指示器。
/// 单位在屏内时无任何显示；跑出屏幕后，在屏幕边缘显示该单位的头像小标，实时指向单位所在方向；
/// 单位回到屏内（或死亡 / 销毁）即消失。跟随单位用 LateUpdate 逐帧刷新，保证不滞后。
/// 头像取图走 MercPortraitSprites（H 编号 / bandit_* 专属头像），取不到回退自身模型 sprite；
/// 宠物（Pet，Mercenary 子类）用自身模型 sprite。层次挂在 BattleUI 根下，战斗结束随 UI 一起销毁。
/// </summary>
public class OffscreenAllyPointerUI : MonoBehaviour
{
    /// <summary>屏幕四边内缩（像素），指示标贴边留出的呼吸边距。</summary>
    const float EdgePadPx = 42f;
    /// <summary>头像小标尺寸（像素）。</summary>
    const float HeadSizePx = 52f;
    /// <summary>箭头尺寸（像素）。</summary>
    const float ArrowSizePx = 16f;
    /// <summary>圆环描边粗细（像素，贴图 128px 下的值按显示尺寸等比缩）。</summary>
    const float RingThicknessPx = 5f;
    /// <summary>单位判定为「出屏」的视口余量（略超出才算出，防止贴边抖动）。</summary>
    const float ViewportMargin = 0.02f;
    /// <summary>头顶指示点相对单位脚下原点的抬升（世界单位）。</summary>
    const float HeadLiftWorld = 0.9f;

    RectTransform _root;
    Canvas _canvas;
    readonly Dictionary<UnitBase, Entry> _entries = new Dictionary<UnitBase, Entry>();
    Sprite _arrowSprite;
    Sprite _circleSprite;
    Sprite _ringSprite;

    class Entry
    {
        public RectTransform Root;
        public Image Head;
        public Image Arrow;
        public Sprite HeadSprite;
    }

    /// <summary>战斗 UI 就绪时调用（幂等）：在 BattleUI 根下建一层，重复调用不叠加。</summary>
    public static void EnsureFor(Transform battleUiRoot)
    {
        if (battleUiRoot == null) return;
        if (battleUiRoot.GetComponentInChildren<OffscreenAllyPointerUI>(true) != null) return;
        var go = new GameObject("OffscreenAllyPointers");
        go.transform.SetParent(battleUiRoot, false);
        go.AddComponent<OffscreenAllyPointerUI>();
    }

    void Awake()
    {
        _canvas = GetComponentInParent<Canvas>();
        _root = gameObject.AddComponent<RectTransform>();
        _root.anchorMin = Vector2.zero;
        _root.anchorMax = Vector2.one;
        _root.offsetMin = Vector2.zero;
        _root.offsetMax = Vector2.zero;
        _arrowSprite = BuildArrowSprite();
        _circleSprite = BuildCircleSprite();
        _ringSprite = BuildRingSprite();
    }

    void LateUpdate()
    {
        if (_canvas == null) _canvas = GetComponentInParent<Canvas>();
        var cam = _canvas != null && _canvas.worldCamera != null ? _canvas.worldCamera : Camera.main;
        if (cam == null) return;

        RefreshTrackedUnits();
        Rect safe = Screen.safeArea;
        float xMin = safe.xMin + EdgePadPx, xMax = safe.xMax - EdgePadPx;
        float yMin = safe.yMin + EdgePadPx, yMax = safe.yMax - EdgePadPx;
        var uiCam = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : cam;

        foreach (var kv in _entries)
        {
            var unit = kv.Key;
            var e = kv.Value;
            if (unit == null || unit.isDead)
            {
                if (e.Root.gameObject.activeSelf) e.Root.gameObject.SetActive(false);
                continue;
            }

            Vector3 world = unit.transform.position + Vector3.up * HeadLiftWorld;
            Vector3 v = cam.WorldToViewportPoint(world);
            bool onScreen = v.z > 0f
                && v.x >= -ViewportMargin && v.x <= 1f + ViewportMargin
                && v.y >= -ViewportMargin && v.y <= 1f + ViewportMargin;
            if (onScreen)
            {
                if (e.Root.gameObject.activeSelf) e.Root.gameObject.SetActive(false);
                continue;
            }

            // 屏幕像素坐标 → 钳进安全区边框内
            float px = Mathf.Clamp(v.x * Screen.width, xMin, xMax);
            float py = Mathf.Clamp(v.y * Screen.height, yMin, yMax);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _root, new Vector2(px, py), uiCam, out Vector2 local))
            {
                if (!e.Root.gameObject.activeSelf) e.Root.gameObject.SetActive(true);
                e.Root.anchoredPosition = local;

                // 箭头从指示标指向单位真实屏幕方向
                float ux = v.x * Screen.width, uy = v.y * Screen.height;
                float ang = Mathf.Atan2(uy - py, ux - px) * Mathf.Rad2Deg;
                e.Arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, ang - 90f);
                e.Arrow.rectTransform.anchoredPosition =
                    new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad))
                    * (HeadSizePx * 0.5f + ArrowSizePx * 0.6f);

                if (e.Head.sprite == null)
                {
                    e.HeadSprite = ResolveHeadSprite(unit);
                    e.Head.sprite = e.HeadSprite;
                }
            }
        }
    }

    /// <summary>同步追踪名单：佣兵（MercenaryManager 活跃表）+ 宠物（BattleManager 出战表）。</summary>
    void RefreshTrackedUnits()
    {
        // 佣兵
        var mm = MercenaryManager.Instance;
        var mercs = mm != null ? mm.GetActiveMercs() : null;
        if (mercs != null)
            for (int i = 0; i < mercs.Count; i++)
                Track(mercs[i]);

        // 宠物不在 GetActiveMercs，从出战表补
        var bm = BattleManager.Instance;
        if (bm != null)
            for (int i = 0; i < bm.allyUnits.Count; i++)
                if (bm.allyUnits[i] is Pet pet && pet != null)
                    Track(pet);

        // 已销毁 / 已死亡的条目移除
        if (_entries.Count > 0)
        {
            List<UnitBase> dead = null;
            foreach (var kv in _entries)
                if (kv.Key == null || (kv.Key.isDead && !kv.Value.Root.gameObject.activeSelf))
                    (dead ?? (dead = new List<UnitBase>())).Add(kv.Key);
            if (dead != null)
                for (int i = 0; i < dead.Count; i++)
                {
                    Destroy(_entries[dead[i]].Root.gameObject);
                    _entries.Remove(dead[i]);
                }
        }
    }

    void Track(UnitBase unit)
    {
        if (unit == null || _entries.ContainsKey(unit)) return;
        var e = new Entry();
        e.Root = new GameObject(unit.name, typeof(RectTransform)).GetComponent<RectTransform>();
        e.Root.SetParent(_root, false);
        e.Root.anchorMin = e.Root.anchorMax = new Vector2(0.5f, 0.5f);
        e.Root.sizeDelta = new Vector2(HeadSizePx, HeadSizePx);
        // 圆框结构（外→内）：圆形裁切 Mask（方头像裁成圆）→ 深色底圆 → 头像 → 金色圆环描边
        var clipGo = new GameObject("Clip", typeof(RectTransform), typeof(Image), typeof(Mask));
        clipGo.transform.SetParent(e.Root, false);
        var clipRt = (RectTransform)clipGo.transform;
        clipRt.anchorMin = clipRt.anchorMax = new Vector2(0.5f, 0.5f);
        float clipSize = HeadSizePx - RingThicknessPx * 2f;
        clipRt.sizeDelta = new Vector2(clipSize, clipSize);
        var clipImg = clipGo.GetComponent<Image>();
        clipImg.sprite = _circleSprite;
        clipImg.raycastTarget = false;
        clipGo.GetComponent<Mask>().showMaskGraphic = false;

        var bgGo = new GameObject("Bg", typeof(RectTransform));
        bgGo.transform.SetParent(clipRt, false);
        var bgRt = (RectTransform)bgGo.transform;
        bgRt.anchorMin = bgRt.anchorMax = new Vector2(0.5f, 0.5f);
        bgRt.sizeDelta = new Vector2(clipSize, clipSize);
        var bgImg = bgGo.AddComponent<Image>();
        bgImg.sprite = _circleSprite;
        bgImg.raycastTarget = false;
        bgImg.color = new Color(0.13f, 0.11f, 0.16f, 0.95f);

        var headGo = new GameObject("Head", typeof(RectTransform));
        headGo.transform.SetParent(clipRt, false);
        var headRt = (RectTransform)headGo.transform;
        headRt.anchorMin = headRt.anchorMax = new Vector2(0.5f, 0.5f);
        headRt.sizeDelta = new Vector2(clipSize, clipSize);
        e.Head = headGo.AddComponent<Image>();
        e.Head.raycastTarget = false;

        var ringGo = new GameObject("Ring", typeof(RectTransform));
        ringGo.transform.SetParent(e.Root, false);
        var ringRt = (RectTransform)ringGo.transform;
        ringRt.anchorMin = ringRt.anchorMax = new Vector2(0.5f, 0.5f);
        ringRt.sizeDelta = new Vector2(HeadSizePx, HeadSizePx);
        var ringImg = ringGo.AddComponent<Image>();
        ringImg.sprite = _ringSprite;
        ringImg.raycastTarget = false;
        ringImg.color = new Color(1f, 0.84f, 0.5f, 1f);

        e.Arrow = CreateArrow(e.Root);
        e.Root.gameObject.SetActive(false);
        _entries[unit] = e;
    }

    Image CreateArrow(RectTransform parent)
    {
        var go = new GameObject("Arrow", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(ArrowSizePx, ArrowSizePx);
        var img = go.AddComponent<Image>();
        img.sprite = _arrowSprite;
        img.raycastTarget = false;
        img.color = new Color(1f, 0.96f, 0.85f, 0.95f);
        return img;
    }

    /// <summary>头像取图：强盗专属 → H 编号 / mercId → 自身模型 sprite；都取不到留白。</summary>
    static Sprite ResolveHeadSprite(UnitBase unit)
    {
        if (unit is Pet pet && pet.sr != null) return pet.sr.sprite;
        if (unit is Mercenary merc)
        {
            var sp = merc.BanditHeadSprite;
            if (sp != null) return sp;
            string id = !string.IsNullOrEmpty(merc.hireId) ? merc.hireId : merc.mercId;
            if (!string.IsNullOrEmpty(id)) sp = MercPortraitSprites.GetHead(id);
            if (sp != null) return sp;
        }
        return unit.sr != null ? unit.sr.sprite : null;
    }

    /// <summary>运行时生成一枚白色实心圆贴图（头像裁切 / 底圆用）。</summary>
    static Sprite BuildCircleSprite()
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color32[size * size];
        float r = size * 0.5f, c = r - 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x - c, dy = y - c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                byte a = (byte)(d <= r - 1.5f ? 255 : d <= r + 0.5f ? 128 : 0);
                px[y * size + x] = new Color32(255, 255, 255, a);
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }

    /// <summary>运行时生成一枚白色圆环贴图（描边框），环厚约 RingThicknessPx 的 128px 版。</summary>
    static Sprite BuildRingSprite()
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color32[size * size];
        float r = size * 0.5f, c = r - 0.5f;
        float thick = RingThicknessPx * (size / HeadSizePx);   // 环厚按贴图分辨率等比放大
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x - c, dy = y - c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float outer = r - 1f, inner = outer - thick;
                byte a = d <= outer && d >= inner ? (byte)255 : (byte)0;
                px[y * size + x] = new Color32(255, 255, 255, a);
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }

    /// <summary>运行时生成一枚白色三角箭头贴图（朝上），旋转由指向角决定。</summary>
    static Sprite BuildArrowSprite()
    {
        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.SetPixels32(new Color32[size * size]);
        int cx = (size - 1) / 2;
        for (int y = 0; y < size; y++)
        {
            // 从顶点到底边逐行加宽的三角形
            int half = Mathf.RoundToInt((size - 1 - y) * 0.5f);
            if (half <= 0 && y < size - 1) half = 0;
            for (int x = cx - half; x <= cx + half; x++)
                tex.SetPixel(x, y, Color.white);
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }
}
