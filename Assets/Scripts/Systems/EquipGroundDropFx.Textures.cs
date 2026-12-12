using UnityEngine;

/// <summary>
/// <see cref="EquipGroundDropFx"/> 的素材加载分片。
///
/// 【2026-12-12 主人否掉程序生成版】原话「不要程序生成的」——代码算出来的渐变做不出参考图那种质感。
/// 现改用现成的掉落光柱素材：<b>Loot Beam Loop（vinish.dev，CC BY 4.0）</b>，
/// 64 帧 30fps 无缝循环，自带亮芯 / 地面光环 / 上升光点。
/// 素材已裁紧并转成「纯白 + 亮度写在 alpha」，颜色一律由 <c>SpriteRenderer.color</c> 乘品质色；
/// 亮芯泛白由 <c>SpriteAdditive</c> shader 按 alpha 提，所以一张白图能出所有品质。
///
/// 文件与出处见 <c>Resources/VFX/EquipDrop/loot_beam_meta.json</c>；
/// 授权（CC BY 4.0 需署名）见 <c>Docs/第三方素材授权.md</c>。
/// 缺图 / 缺 shader 一律 <c>LogError</c>，<b>不兜底</b>（绝不拿程序生成的图顶上）。
/// </summary>
public partial class EquipGroundDropFx
{
    /// <summary>资源目录（相对 Resources）。</summary>
    const string BEAM_RES_DIR = "VFX/EquipDrop/";
    /// <summary>素材网格：8 列 × 8 行 = 64 帧。</summary>
    const int SHEET_COLS = 8;
    const int SHEET_ROWS = 8;
    /// <summary>光环贴图的 pivot（环心高度，见 loot_beam_meta.json 的 ring_pivot_y）。</summary>
    const float RING_PIVOT_Y = 0.6304f;

    static Sprite[] _beamFrameCache;
    static Sprite[] _ringFrameCache;
    static bool _beamMissingLogged;
    static Material _additiveMat;
    static Sprite _glowSprite;
    static bool _glowMissingLogged;

    /// <summary>
    /// 白色径向光晕（512×512）。两处用它：① 贴身外发光的「圆形方案」与最外层弥散雾；
    /// ② 默认的「跟随装备外形」方案里那层很淡的背景雾。缺失按铁律报错、不造替代图。
    /// </summary>
    static Sprite ResolveGlowSprite()
    {
        if (_glowSprite != null) return _glowSprite;
        var tex = Resources.Load<Texture2D>("VFX/Skills/_Deps/Textures/glow");
        if (tex == null)
        {
            if (!_glowMissingLogged)
            {
                _glowMissingLogged = true;
                Debug.LogError("[EquipGroundDrop] 品质光晕贴图缺失：Resources/VFX/Skills/_Deps/Textures/glow.png 加载失败，贴身外发光不显示");
            }
            return null;
        }
        _glowSprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        _glowSprite.name = "EquipGroundDropGlow";
        return _glowSprite;
    }

    /// <summary>切出光柱 / 光环各 64 帧（一次性缓存）。取不到素材时返回 null 并报错一次。</summary>
    static void ResolveLootBeamFrames(out Sprite[] beamFrames, out Sprite[] ringFrames)
    {
        if (_beamFrameCache != null && _ringFrameCache != null)
        {
            beamFrames = _beamFrameCache;
            ringFrames = _ringFrameCache;
            return;
        }

        _beamFrameCache = SliceSheet(BEAM_RES_DIR + "loot_beam_col_sheet", 0f);
        _ringFrameCache = SliceSheet(BEAM_RES_DIR + "loot_beam_ring_sheet", RING_PIVOT_Y);

        if (_beamFrameCache == null || _ringFrameCache == null)
        {
            if (!_beamMissingLogged)
            {
                _beamMissingLogged = true;
                Debug.LogError("[EquipGroundDrop] 掉落光柱素材缺失：Resources/VFX/EquipDrop/loot_beam_col_sheet.png "
                             + "或 loot_beam_ring_sheet.png 加载失败，品质光柱不显示（不兜底造图）");
            }
            _beamFrameCache = null;
            _ringFrameCache = null;
        }

        beamFrames = _beamFrameCache;
        ringFrames = _ringFrameCache;
    }

    /// <summary>把一张 8×8 的 sheet 切成 64 个 sprite；pivotY 是每格内的纵向锚点（0 = 底边）。</summary>
    static Sprite[] SliceSheet(string resPath, float pivotY)
    {
        var tex = Resources.Load<Texture2D>(resPath);
        if (tex == null) return null;

        int cw = tex.width / SHEET_COLS;
        int ch = tex.height / SHEET_ROWS;
        if (cw <= 0 || ch <= 0) return null;

        var arr = new Sprite[SHEET_COLS * SHEET_ROWS];
        for (int row = 0; row < SHEET_ROWS; row++)
        {
            for (int col = 0; col < SHEET_COLS; col++)
            {
                // sheet 第 0 行在图片顶部，Unity 纹理坐标 y 从底往上算 → 要翻过来
                float x = col * cw;
                float y = tex.height - (row + 1) * ch;
                var sp = Sprite.Create(tex, new Rect(x, y, cw, ch), new Vector2(0.5f, pivotY), ch);
                sp.name = resPath + "_" + (row * SHEET_COLS + col);
                arr[row * SHEET_COLS + col] = sp;
            }
        }
        return arr;
    }

    /// <summary>
    /// 加色混合材质（全场共用一个实例，可合批）。缺 shader 返回 null 并报错——
    /// 没有加色混合，光会变成「半透明灰糊」，不如不显示。
    /// </summary>
    static Material ResolveAdditiveMaterial()
    {
        if (_additiveMat != null) return _additiveMat;

        var shader = Resources.Load<Shader>("Shaders/SpriteAdditive");
        if (shader == null) return null;

        _additiveMat = new Material(shader);
        _additiveMat.name = "EquipGroundDropAdditive";
        _additiveMat.SetFloat("_Whiteness", BEAM_CORE_WHITENESS);
        return _additiveMat;
    }
}
