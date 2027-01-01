using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 项目字体：
/// 2026-11-10 主人二次拍板：全项目统一 fusion-pixel（Assets/Resources/Fonts/fusion-pixel.ttf）
/// </summary>
public static class GameFonts
{
    static Font _numberFont;
    static Font _chineseFont;

    /// <summary>数字、金币、血量等（全项目统一 fusion-pixel）</summary>
    public static Font GetNumber()
    {
        if (_numberFont != null) return _numberFont;
        _numberFont = Resources.Load<Font>("Fonts/fusion-pixel");
#if UNITY_EDITOR
        // 2026-09-28 主人拍板：编辑器不再回退美术源目录/AssetDatabase，缺图直接露白框。
        if (DeviceParity.EditorFallbackEnabled)
        {
            if (_numberFont == null)
            {
                _numberFont = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>(
                    "Assets/Resources/Fonts/fusion-pixel.ttf");
                if (_numberFont == null)
                    _numberFont = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>(
                        "Assets/Resources/Fonts/fusion-pixel.otf");
            }
        }
#endif
        if (_numberFont == null)
            _numberFont = GetChinese();
        return _numberFont;
    }

    /// <summary>中文正文/标题（fusion-pixel）</summary>
    public static Font GetChinese()
    {
        if (_chineseFont != null) return _chineseFont;

        // 优先 ttf，再 otf
        _chineseFont = Resources.Load<Font>("Fonts/fusion-pixel");
#if UNITY_EDITOR
        // 2026-09-28 主人拍板：编辑器不再回退美术源目录/AssetDatabase，缺图直接露白框。
        if (DeviceParity.EditorFallbackEnabled)
        {
            if (_chineseFont == null)
            {
                _chineseFont = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>(
                    "Assets/Resources/Fonts/fusion-pixel.ttf");
                if (_chineseFont == null)
                    _chineseFont = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>(
                        "Assets/Resources/Fonts/fusion-pixel.otf");
            }
        }
#endif
        if (_chineseFont == null)
        {
            _chineseFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei", "微软雅黑", "SimHei" }, 64);
        }
#if UNITY_2022_1_OR_NEWER
        if (_chineseFont == null)
            _chineseFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
#else
        if (_chineseFont == null)
            _chineseFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
#endif
        return _chineseFont;
    }

    /// <summary>兼容旧调用：默认中文</summary>
    public static Font GetDefault() => GetChinese();

    /// <summary>兼容旧调用</summary>
    public static Font GetChineseSafe() => GetChinese();

    /// <summary>
    /// 【2026-10-11 主人拍板】多行文本行距下限。
    /// 主人反馈多处两行字挤成一坨、上下看不出分行（点名看板娘气泡等）→ 统一在本入口抬到下限。
    /// **只增不减**：预制体里已调得比下限更大的行距保留原样，不会被这次统一压小。
    /// 单行文本不受影响（lineSpacing 只作用在行与行之间）。
    /// 这里是全项目「套字体」的唯一出口，所以行距口径也只有这一处，不再各界面各写一遍。
    /// </summary>
    public const float MinLineSpacing = 1.3f;

    /// <summary>
    /// 【2027-01-02 主人拍板「全项目统一处理确定的字歪了」】fusion-pixel 是 12px 点阵字体：
    /// 字号非 12 整数倍时「确」这类笔画密的中文点阵会错位发歪（同一按钮「定」字不歪）。
    /// 含「确」字的文本把字号规整到最近的 12 倍数（下限 12），其余文本不动，避免大面积改排版。
    /// BestFit 文本字号由系统自动缩放，跳过。
    /// </summary>
    const int PixelGrid = 12;

    static void NormalizeQueFontSize(Text t)
    {
        if (t.resizeTextForBestFit) return;
        string s = t.text;
        if (string.IsNullOrEmpty(s) || s.IndexOf('确') < 0) return;
        int size = t.fontSize;
        if (size <= 0 || size % PixelGrid == 0) return;
        t.fontSize = Mathf.Max(PixelGrid, ((size + PixelGrid / 2) / PixelGrid) * PixelGrid);
    }

    /// <summary>
    /// 给一整棵 UI 树套字体：全项目统一 fusion-pixel（含数字类控件）。
    /// </summary>
    public static void ApplyToHierarchy(Transform root)
    {
        if (root == null) return;
        Font cn = GetChinese();
        Font num = GetNumber();
        var texts = root.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            Text t = texts[i];
            if (t == null) continue;
            NormalizeQueFontSize(t);
            // 【2026-11-01 主人拍板「尊重预制体字体」】预制体已指定项目中文字体（fusion-pixel）的
            // 不再按「数字规则」换成 PixelFont——同字号 PixelFont 数字明显偏小，冒险页详情面板
            // 「消耗体力 X10 / 剩余次数」就是被这条换小的。只修仍挂着默认/旧字体的节点。
            if (t.font == cn) { KeepMinLineSpacing(t); continue; }
            // 含中文的控件一律 fusion-pixel（即使名字像数值控件）
            bool useNum = IsNumberText(t) && !HasCjk(t.text);
            t.font = useNum ? num : cn;
            KeepMinLineSpacing(t);
        }
    }

    /// <summary>多行行距统一抬到下限（见 <see cref="MinLineSpacing"/> 注释，只增不减）。</summary>
    static void KeepMinLineSpacing(Text t)
    {
        if (t.lineSpacing < MinLineSpacing) t.lineSpacing = MinLineSpacing;
    }

    static bool IsNumberText(Text t)
    {
        string n = t.gameObject.name ?? "";
        // 常见数值控件名
        if (ContainsIgnoreCase(n, "Gold")) return true;
        if (ContainsIgnoreCase(n, "Stamina") || n.Contains("体力")) return true;
        if (ContainsIgnoreCase(n, "Regen")) return true;
        if (ContainsIgnoreCase(n, "HP") || ContainsIgnoreCase(n, "Hp")) return true;
        if (ContainsIgnoreCase(n, "Lan") || ContainsIgnoreCase(n, "Mana")) return true;
        if (ContainsIgnoreCase(n, "Energy")) return true;
        if (ContainsIgnoreCase(n, "Cooldown")) return true;
        if (ContainsIgnoreCase(n, "Level") || ContainsIgnoreCase(n, "Lv")) return true;
        if (ContainsIgnoreCase(n, "Damage") || ContainsIgnoreCase(n, "Dmg")) return true;
        if (ContainsIgnoreCase(n, "Count") || ContainsIgnoreCase(n, "Timer")) return true;
        if (ContainsIgnoreCase(n, "Countdown")) return true;
        if (ContainsIgnoreCase(n, "WaveTimer") || ContainsIgnoreCase(n, "ComboValue")) return true;
        if (ContainsIgnoreCase(n, "Progress") && !ContainsIgnoreCase(n, "Bar")) return true;
        if (ContainsIgnoreCase(n, "Talent") && ContainsIgnoreCase(n, "Text")) return true;
        if (ContainsIgnoreCase(n, "Enchant") && ContainsIgnoreCase(n, "Text")) return true;
        if (ContainsIgnoreCase(n, "Decompose") && ContainsIgnoreCase(n, "Text")) return true;
        if (ContainsIgnoreCase(n, "Diamond")) return true;
        if (ContainsIgnoreCase(n, "Stone")) return true;
        if (ContainsIgnoreCase(n, "Mat")) return true;
        // 纯数字内容也倾向数字字体
        string s = t.text;
        if (!string.IsNullOrEmpty(s))
        {
            bool onlyNum = true;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsDigit(c) || c == '/' || c == '%' || c == '+' || c == '-' || c == '.' || c == ',' || c == ' ' || c == 'x' || c == 'X')
                    continue;
                onlyNum = false;
                break;
            }
            if (onlyNum) return true;
        }
        return false;
    }

    static bool ContainsIgnoreCase(string hay, string needle)
    {
        return hay.IndexOf(needle, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static bool HasCjk(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c >= 0x4E00 && c <= 0x9FFF) return true;
            if (c >= 0x3400 && c <= 0x4DBF) return true;
        }
        return false;
    }
}
