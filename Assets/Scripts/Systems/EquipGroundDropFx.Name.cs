using System.Collections;
using UnityEngine;

/// <summary>
/// <see cref="EquipGroundDropFx"/> 的装备名分片（2026-12-12 主人追加「再加个名字，名字也按品质改变」）。
///
/// 三条设计口径（都是照着预览调出来的，改之前先看一遍）：
/// ① 名字节点挂<b>根节点</b>而不是 Item —— Item 会被下落拉伸、落地挤压、吸入缩小，
///    字跟着缩放会糊成一团；这里每帧只同步位置，字号恒定。
/// ② 位置在<b>框上方</b>：框底本来就贴着地，下沿那点空间正好压在地面光环上，
///    字会被加色光糊掉。
/// ③ 字体走 <see cref="GameFonts.GetChinese"/>（与佣兵头顶名牌同一出口），
///    颜色走 <see cref="RarityPalette"/>，描边用全项目统一的 <see cref="RarityPalette.Outline"/>；
///    缺字体只报错、不造字兜底。
///
/// <b>对象池（2026-12-12）：</b>5 个 TextMesh 在骨架里建一次，之后每场只改 text / characterSize，
/// 不 new 节点。复用 TextMesh 的关键是<b>先</b> <c>font.RequestCharactersInTexture</c> <b>再</b>赋 text ——
/// 顺序反了，字体纹理里没请求到的字会显示成空白（新字尤其容易踩）。
/// </summary>
public partial class EquipGroundDropFx
{
    // ============================================================
    // 装备名（品质色 + 四向描边，字体与佣兵头顶名牌同一出口）
    // ============================================================

    static readonly Vector2[] NameOutlineDirs =
    {
        new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(0f, -1f),
    };

    /// <summary>与字体纹理请求的尺寸一致（TextMesh 的 fontSize，不是世界字高）。</summary>
    const int NAME_FONT_SIZE = 22;

    Transform _nameRoot;
    TextMesh _nameFill;
    TextMesh[] _nameOutlines;
    MeshRenderer[] _nameOutlineRenderers;
    /// <summary>本场有没有装备名（空名 / 字体缺失时为 false，LateUpdate 直接跳过）。</summary>
    bool _hasName;
    /// <summary>名字淡入倍率（0 = 还没落地，1 = 完全显示）；吸入时再压回 0。</summary>
    float _nameAlphaMul;

    /// <summary>
    /// 骨架：Name 根 + 4 个描边 + 1 个实心，<b>只建一次</b>（对象池复用）。
    /// 位置 / 字号先按默认值摆好，真正的文本每场由 <see cref="ApplyNameLabel"/> 填。
    /// </summary>
    void EnsureNameSkeleton()
    {
        if (_nameRoot != null) return;

        var font = GameFonts.GetChinese();
        if (font == null)
        {
            Debug.LogError("[EquipGroundDrop] 中文字体缺失（Resources/Fonts/fusion-pixel），装备名不显示");
            return;
        }

        var rootGo = new GameObject("Name");
        _nameRoot = rootGo.transform;
        _nameRoot.SetParent(transform, false);

        float outlineStep = NAME_CHAR_SIZE * 0.22f;
        _nameOutlines = new TextMesh[NameOutlineDirs.Length];
        _nameOutlineRenderers = new MeshRenderer[NameOutlineDirs.Length];
        for (int i = 0; i < NameOutlineDirs.Length; i++)
        {
            var o = MakeNameMesh("Outline" + i, font, _nameRoot);
            o.transform.localPosition = new Vector3(
                NameOutlineDirs[i].x * outlineStep, NameOutlineDirs[i].y * outlineStep, 0.002f);
            _nameOutlines[i] = o;
            var mr = o.GetComponent<MeshRenderer>();
            _nameOutlineRenderers[i] = mr;
            if (mr != null)
            {
                mr.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
                mr.sortingOrder = ORDER_NAME - 1;
            }
        }

        _nameFill = MakeNameMesh("Fill", font, _nameRoot);
        var fillRenderer = _nameFill.GetComponent<MeshRenderer>();
        if (fillRenderer != null)
        {
            fillRenderer.sortingLayerName = GameConfig.BATTLE_SORTING_LAYER;
            fillRenderer.sortingOrder = ORDER_NAME;
        }

        _nameRoot.gameObject.SetActive(false);
    }

    static TextMesh MakeNameMesh(string nodeName, Font font, Transform parent)
    {
        var go = new GameObject(nodeName, typeof(TextMesh));
        go.transform.SetParent(parent, false);
        var tm = go.GetComponent<TextMesh>();
        tm.font = font;
        tm.fontSize = NAME_FONT_SIZE;
        tm.fontStyle = FontStyle.Bold;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null && font != null && font.material != null) mr.sharedMaterial = font.material;
        return tm;
    }

    /// <summary>
    /// 填本场的名字。空名 / 缺字体就整组关掉（不显示、不报第二次）。
    /// <para>长名字按字数等比缩字（<see cref="NAME_MAX_CHARS"/>），描边偏移跟着字高一起缩 ——
    /// 否则长名的描边会显得又粗又散（原来只在构建时按默认字高算一次，复用后会露这个 bug）。</para>
    /// </summary>
    void ApplyNameLabel(string text)
    {
        _hasName = false;
        if (_nameRoot == null) return;

        if (string.IsNullOrEmpty(text))
        {
            _nameRoot.gameObject.SetActive(false);
            return;
        }

        var font = GameFonts.GetChinese();
        if (font == null)
        {
            Debug.LogError("[EquipGroundDrop] 中文字体缺失（Resources/Fonts/fusion-pixel），装备名不显示");
            return;
        }

        // 必须先请求字符再赋 text，否则复用节点时新字会显示空白
        font.RequestCharactersInTexture(text, NAME_FONT_SIZE, FontStyle.Bold);

        float charSize = text.Length > NAME_MAX_CHARS
            ? NAME_CHAR_SIZE * NAME_MAX_CHARS / text.Length
            : NAME_CHAR_SIZE;
        float outlineStep = charSize * 0.22f;

        for (int i = 0; i < _nameOutlines.Length; i++)
        {
            var o = _nameOutlines[i];
            if (o == null) continue;
            o.text = text;
            o.characterSize = charSize;
            o.transform.localPosition = new Vector3(
                NameOutlineDirs[i].x * outlineStep, NameOutlineDirs[i].y * outlineStep, 0.002f);
        }

        if (_nameFill != null)
        {
            _nameFill.text = text;
            _nameFill.characterSize = charSize;
        }

        if (!_nameRoot.gameObject.activeSelf) _nameRoot.gameObject.SetActive(true);
        _nameAlphaMul = 0f;
        _hasName = true;
        ApplyNameAlpha();
    }

    /// <summary>名字透明度 = 淡入倍率 × 全局倍率；颜色永远是品质色，描边永远是统一的 Outline 色。</summary>
    void ApplyNameAlpha()
    {
        float a = Mathf.Clamp01(_nameAlphaMul * _globalAlpha);
        if (_nameFill != null)
        {
            var c = _rarityColor;
            c.a = a;
            _nameFill.color = c;
        }
        if (_nameOutlines == null) return;
        var oc = RarityPalette.Outline;
        oc.a = a;
        for (int i = 0; i < _nameOutlines.Length; i++)
            if (_nameOutlines[i] != null) _nameOutlines[i].color = oc;
    }

    /// <summary>落地后淡入（与弹跳并行，不拖节奏）。</summary>
    IEnumerator CoNameFadeIn()
    {
        if (!_hasName) yield break;
        float t = 0f;
        while (t < NAME_FADE_SEC)
        {
            t += Time.unscaledDeltaTime;
            _nameAlphaMul = Mathf.Clamp01(t / NAME_FADE_SEC);
            ApplyNameAlpha();
            yield return null;
        }
        _nameAlphaMul = 1f;
        ApplyNameAlpha();
    }

    /// <summary>名字跟随 Item 的 X / Y（在框上方），并兜一层「不低于地面」的保险。</summary>
    void LateUpdate()
    {
        if (!_hasName || _itemRoot == null || _nameRoot == null) return;
        Vector3 p = _itemRoot.position;
        float y = p.y + NameGap;
        float floorY = _groundPoint.y + 0.30f * _itemScale;   // 保险：任何异常位置都不让名字埋进地里
        if (y < floorY) y = floorY;
        _nameRoot.position = new Vector3(p.x, y, p.z);
    }
}
