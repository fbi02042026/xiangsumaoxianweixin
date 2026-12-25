using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>引导手指指针图（【2026-12-25 主人拍板】统一用 Resources/UI/Common/手.png）。</summary>
public static class TutorialPointerArt
{
    public const string AssetPath = "Assets/Art/UI/引导/引导.png";
    /// <summary>主手指图：与真机同一 Resources 路径加载，不依赖 prefab sprite guid。</summary>
    public const string CommonHandResourcePath = "UI/Common/手";
    const string LegacyHandResourcePath = "UI/Tutorial/pointer_hand";

    static Sprite _cached;

    public static Sprite Get()
    {
        if (_cached != null) return _cached;

        // 手.png 的 meta pivot=(0.5,0.5)，而引导定位/旋转一律按「指尖＝锚点 pivot=(0.5,1)」算
        // （PlaceForRect 里旋转 180° 后指尖落在 anchoredPosition）。故走 Texture2D + Sprite.Create
        // 指定指尖锚点，不改公共图 meta、不影响其它可能引用它的地方。
        _cached = LoadFingertipAnchored(CommonHandResourcePath);
        if (_cached != null) return _cached;

        // 旧图兜底（同样按指尖锚点）
        _cached = LoadFingertipAnchored(LegacyHandResourcePath);
#if UNITY_EDITOR
        // 2026-09-28 主人拍板：编辑器不再走美术源目录，与真机口径一致；仅在 Resources 全缺时兜底。
        if (_cached == null && DeviceParity.EditorFallbackEnabled)
        {
            _cached = AssetDatabase.LoadAssetAtPath<Sprite>(AssetPath);
            if (_cached == null)
            {
                var edTex = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetPath);
                if (edTex != null)
                    _cached = CreateFingertipSprite(edTex);
            }
        }
#endif
        return _cached;
    }

    static Sprite LoadFingertipAnchored(string resourcePath)
    {
        if (string.IsNullOrEmpty(resourcePath)) return null;
        var tex = Resources.Load<Texture2D>(resourcePath);
        return tex != null ? CreateFingertipSprite(tex) : null;
    }

    static Sprite CreateFingertipSprite(Texture2D tex)
    {
        var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 1f), 100f);
        sp.name = tex.name;
        return sp;
    }
}
