#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 【2026-11-02 P4】贴图 ASTC 批处理：把进包贴图在微信小游戏（WebGL）/安卓/iOS 平台
/// 统一压成 ASTC，降低纹理在构建数据文件里的体积（2D 游戏贴图常占资源一半以上）。
///
/// 用法：菜单「微信小游戏/包体优化/贴图ASTC(预览)」先看命中数与体积，再「贴图ASTC(应用)」。
/// 应用后建议跑一次 Build Report 核对 Texture 占比下降。
/// 注意：像素风贴图若需保留硬边缘，可在应用后单独把 filterMode 调回 Point；本工具只压格式不动采样。
/// </summary>
public static class TextureAstcMenu
{
    const string MenuPreview = "微信小游戏/包体优化/贴图ASTC(预览)";
    const string MenuApply = "微信小游戏/包体优化/贴图ASTC(应用)";

    // 进包贴图主要分布在这些目录（Resources 全进包；Art/Icons 被预制体引用者也进包）
    static readonly string[] ScanRoots = { "Assets/Resources", "Assets/Icons", "Assets/Art" };

    // ASTC block size：UI/图标用 6x6（清晰），大背景可用 8x8（更小）。这里统一 6x6 起步。
    const TextureImporterFormat Fmt = TextureImporterFormat.ASTC_6x6;

    [MenuItem(MenuPreview)]
    static void Preview()
    {
        var tex = Collect();
        long totalBytes = 0;
        int alreadyAstc = 0;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"[贴图ASTC预览] 命中贴图：{tex.Count}");
        foreach (var p in tex)
        {
            var fi = new FileInfo(p);
            totalBytes += fi.Length;
            var ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (ti != null)
            {
                var web = ti.GetPlatformTextureSettings("WebGL");
                if (web.overridden && web.format == Fmt) alreadyAstc++;
            }
        }
        sb.AppendLine($"源文件总大小：{totalBytes / 1024 / 1024}MB；已为 ASTC：{alreadyAstc}");
        sb.AppendLine($"应用后：WebGL/Android/iPhone 平台统一 {Fmt}，构建数据文件纹理体积预计下降 40~60%（视原格式）。");
        Debug.Log(sb.ToString());
    }

    [MenuItem(MenuApply)]
    static void Apply()
    {
        var tex = Collect();
        int done = 0;
        foreach (var p in tex)
        {
            var ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (ti == null) continue;
            bool changed = false;

            // UI/精灵类关 mipmap（2D 不透视，省体积）
            if (ti.mipmapEnabled) { ti.mipmapEnabled = false; changed = true; }

            foreach (var plat in new[] { "WebGL", "Android", "iPhone" })
            {
                var ps = ti.GetPlatformTextureSettings(plat);
                if (!ps.overridden || ps.format != Fmt)
                {
                    ps.overridden = true;
                    ps.format = Fmt;
                    ps.compressionQuality = 50;
                    ps.maxTextureSize = ps.maxTextureSize <= 0 ? 2048 : ps.maxTextureSize;
                    ti.SetPlatformTextureSettings(ps);
                    changed = true;
                }
            }

            if (changed) { ti.SaveAndReimport(); done++; }
        }
        Debug.Log($"[贴图ASTC应用] 已更新 {done}/{tex.Count} 张贴图的平台压缩设置（{Fmt}）。请跑一次构建核对 Build Report 的 Texture 占比。");
        AssetDatabase.SaveAssets();
    }

    static List<string> Collect()
    {
        var result = new List<string>();
        var ext = new HashSet<string> { ".png", ".jpg", ".jpeg", ".tga", ".psd", ".bmp", ".tiff", ".exr", ".webp" };
        foreach (var root in ScanRoots)
        {
            if (!Directory.Exists(root)) continue;
            var files = Directory.GetFiles(root, "*.*", SearchOption.AllDirectories);
            foreach (var f in files)
            {
                var lower = f.ToLower();
                if (ext.Contains(Path.GetExtension(lower)))
                    result.Add(f.Replace('\\', '/'));
            }
        }
        return result;
    }

    // ===== 2026-12-20 包体瘦身：UI 界面/背景分批 8x8（6x6 → 8x8，纹理数据约 -43.75%）=====
    // 口径：只覆写微信小游戏平台「WeixinMiniGame」；小图标/立绘/VFX/像素精灵不在此批（8x8 会糊边）。
    // 🔴 2026-12-21 16:30 主人拍板：不要 ASTC 8x8（品质下降太厉害），最低 ASTC_6x6。
    //    两个 8x8 菜单已停用（去掉 MenuItem 特性，代码保留备查），禁止再对贴图设 ASTC_8x8。
    const string MenuBatch8x8Preview = "微信小游戏/包体优化/贴图ASTC 8x8(UI界面背景·预览)";
    const string MenuBatch8x8Apply = "微信小游戏/包体优化/贴图ASTC 8x8(UI界面背景·应用)";
    const TextureImporterFormat Batch8x8Fmt = TextureImporterFormat.ASTC_8x8;
    static readonly string[] Batch8x8Roots = { "Assets/Resources/UI" };
    static readonly string[] Batch8x8ExcludeDirs = { "/Icons/", "/EquipIcons/", "/NavCharacter/", "/MercStand/", "/佣兵立绘/", "/VFX/", "/PixelFx/", "/Skills/", "/Talent/", "/立绘/" };
    static readonly string[] Batch8x8ExcludeNameKeys = { "portrait" };
    const int Batch8x8MinSide = 128;
    const int Batch8x8MinLongSide = 256;

    static List<string> CollectBatch8x8()
    {
        var result = new List<string>();
        var ext = new HashSet<string> { ".png", ".jpg", ".jpeg", ".tga", ".psd", ".bmp", ".tiff", ".webp" };
        foreach (var root in Batch8x8Roots)
        {
            if (!Directory.Exists(root)) continue;
            foreach (var f in Directory.GetFiles(root, "*.*", SearchOption.AllDirectories))
            {
                var p = f.Replace('\\', '/');
                var lower = p.ToLower();
                if (!ext.Contains(Path.GetExtension(lower))) continue;
                var rel = "/" + p.Substring(root.Length + 1);
                bool skip = false;
                foreach (var k in Batch8x8ExcludeDirs) if (rel.Contains(k)) { skip = true; break; }
                if (!skip)
                {
                    var name = Path.GetFileName(lower);
                    foreach (var k in Batch8x8ExcludeNameKeys) if (name.Contains(k)) { skip = true; break; }
                }
                if (!skip) result.Add(p);
            }
        }
        return result;
    }

    static long AstcBytes(int w, int h, int block)
    {
        long bw = (w + block - 1) / block;
        long bh = (h + block - 1) / block;
        return bw * bh * 16;
    }

    // [已停用 2026-12-21 主人拍板：不要 8x8] [MenuItem(MenuBatch8x8Preview)]
    static void Batch8x8Preview()
    {
        var all = CollectBatch8x8();
        int hit = 0, already = 0;
        long cur = 0, next = 0;
        foreach (var p in all)
        {
            var ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (ti == null) continue;
            ti.GetSourceTextureWidthAndHeight(out int w, out int h);
            if (w <= 0 || h <= 0) continue;
            if (Mathf.Min(w, h) < Batch8x8MinSide || Mathf.Max(w, h) < Batch8x8MinLongSide) continue;
            var ps = ti.GetPlatformTextureSettings("WeixinMiniGame");
            if (ps.overridden && ps.format == Batch8x8Fmt) { already++; continue; }
            int max = ps.maxTextureSize > 0 ? ps.maxTextureSize : 2048;
            int ww = Mathf.Min(w, max), hh = Mathf.Min(h, max);
            hit++;
            cur += AstcBytes(ww, hh, 6);
            next += AstcBytes(ww, hh, 8);
        }
        Debug.Log($"[ASTC8x8预览] 命中 {hit} 张（已 8x8 跳过 {already}）；纹理数据预计 {cur / 1048576.0:F1}MB → {next / 1048576.0:F1}MB，省 {(cur - next) / 1048576.0:F1}MB。");
    }

    // [已停用 2026-12-21 主人拍板：不要 8x8] [MenuItem(MenuBatch8x8Apply)]
    static void Batch8x8Apply()
    {
        foreach (var p in CollectBatch8x8())
        {
            var ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (ti == null) continue;
            ti.GetSourceTextureWidthAndHeight(out int w, out int h);
            if (w <= 0 || h <= 0) continue;
            if (Mathf.Min(w, h) < Batch8x8MinSide || Mathf.Max(w, h) < Batch8x8MinLongSide) continue;
            var ps = ti.GetPlatformTextureSettings("WeixinMiniGame");
            if (ps.overridden && ps.format == Batch8x8Fmt) continue;
            ps.overridden = true;
            ps.format = Batch8x8Fmt;
            if (ps.maxTextureSize <= 0) ps.maxTextureSize = 2048;
            ti.SetPlatformTextureSettings(ps);
            ti.SaveAndReimport();
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[ASTC8x8应用] 已把 UI 界面/背景批次的 WeixinMiniGame 平台格式设为 ASTC_8x8。请重新构建/转换小游戏核对数据包体积。");
    }
}
#endif
