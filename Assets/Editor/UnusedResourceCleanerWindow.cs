#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 未用资源扫描 / 核对 / 移出工具（仅编辑器，不进包）。
/// 菜单：Tools/资源清理/未用资源扫描器
///
/// 用法：
///   1) 打开窗口 → 点「扫描」；默认扫描 Assets/Resources 下「无任何 YAML/代码/配置引用」的资源。
///   2) 勾选要处理的项（每行可点「定位」在 Project 窗口高亮 / 右侧看大图和路径）。
///   3) 点「移动勾选项到项目外」→ 连同 .meta 一起移到项目目录之外的备份文件夹
///      （默认 E:/xiangsumaoxian_backup_assets/UnusedAssetsBackup_*，没有该盘时退化为工程同级 _UnusedAssetsBackup_*），
///      不在工程内就不会被任何构建打包；同时写 manifest 到 Logs/，随时可「撤销上次移动」。
///   4) 第二个页签「程序生成界面」列出代码 new GameObject/AddComponent 动态创建 UI 的脚本，可一键定位到脚本。
///
/// 安全口径：只移动、不删除；任何被 prefab/scene/asset 引用或被代码/配置字面量命中的资源都不会进入候选。
/// </summary>
public class UnusedResourceCleanerWindow : EditorWindow
{
    const string PrefBackupRoot = "UnusedResourceCleaner.BackupRoot";
    const string PrefLastManifest = "UnusedResourceCleaner.LastManifest";
    const string ScanRoot = "Assets/Resources";

    static readonly Regex GuidRegex = new Regex(@"guid:\s*([0-9a-f]{32}|[A-Za-z0-9+/]{55}=)", RegexOptions.Compiled);
    static readonly Regex LitRegex = new Regex("\"([^\"\\n]{3,120})\"", RegexOptions.Compiled);

    static readonly HashSet<string> YamlExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".prefab", ".unity", ".asset", ".controller", ".overridecontroller", ".mat",
        ".anim", ".playable", ".mask", ".signal", ".guiskin", ".renderTexture", ".spriteatlas"
    };

    static readonly HashSet<string> SkipExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".meta", ".cs", ".dll", ".so", ".aar", ".jar", ".pdf", ".xml", ".lighting"
    };

    static readonly string[] UiControlNames =
    {
        "Image", "RawImage", "Text", "Button", "Toggle", "Slider", "Canvas",
        "CanvasScaler", "GraphicRaycaster", "ScrollRect", "LayoutElement",
        "VerticalLayoutGroup", "HorizontalLayoutGroup", "GridLayoutGroup",
        "ContentSizeFitter", "Mask", "RectMask2D"
    };

    class Entry
    {
        public string path;
        public long bytes;
        public string guid;
        public bool uiSuspect;
        public bool selected;
        public string note;
    }

    class ProcEntry
    {
        public string path;
        public string className;
        public int newGo;
        public int uiCtl;
        public string controls;
    }

    enum Tab { UnusedAssets, ProceduralUI }

    Tab _tab = Tab.UnusedAssets;
    List<Entry> _entries = new List<Entry>();
    List<ProcEntry> _proc = new List<ProcEntry>();
    bool _procIncludeAll;
    bool _scanned;
    bool _scanning;
    string _search = "";
    Entry _focused;
    Vector2 _scroll;
    Vector2 _procScroll;
    string _backupRoot;
    string _status = "点「扫描」开始（只读，不会改动任何文件）。";

    [MenuItem("Tools/资源清理/未用资源扫描器")]
    public static void Open()
    {
        var w = GetWindow<UnusedResourceCleanerWindow>("未用资源扫描器");
        w.minSize = new Vector2(820, 540);
        w.Show();
    }

    void OnEnable()
    {
        _backupRoot = EditorPrefs.GetString(PrefBackupRoot, "");
        if (string.IsNullOrEmpty(_backupRoot))
            _backupRoot = DefaultBackupRoot();
    }

    static string ProjectRoot
    {
        get { return Path.GetDirectoryName(Application.dataPath).Replace('\\', '/'); }
    }

    static string DefaultBackupRoot()
    {
        string ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        // 历史备份都在 E:/xiangsumaoxian_backup_assets，存在就集中放那里；否则放工程同级目录
        string known = "E:/xiangsumaoxian_backup_assets";
        if (Directory.Exists(known))
            return known + "/UnusedAssetsBackup_" + ts;
        string parent = Path.GetDirectoryName(ProjectRoot).Replace('\\', '/').TrimEnd('/');
        if (string.IsNullOrEmpty(parent)) parent = Path.GetPathRoot(ProjectRoot).Replace('\\', '/').TrimEnd('/');
        return parent + "/_UnusedAssetsBackup_" + ts;
    }

    static string Abs(string assetPath)
    {
        return ProjectRoot + "/" + assetPath;
    }

    static string ToAssetPath(string abs)
    {
        return abs.Replace('\\', '/');
    }

    // 跨盘/跨分区时 File.Move 会抛 IOException，这里退化为 复制+删除
    static void MoveFileSafe(string src, string dst)
    {
        if (File.Exists(dst)) File.Delete(dst);
        try
        {
            File.Move(src, dst);
        }
        catch (IOException)
        {
            File.Copy(src, dst, true);
            File.Delete(src);
        }
    }

    // 绝对路径 -> "Assets/..." 相对资源路径
    static string ToAssetPathFromAbs(string abs)
    {
        string a = abs.Replace('\\', '/');
        string root = ProjectRoot + "/";
        if (a.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            return a.Substring(root.Length);
        int i = a.IndexOf("/Assets/", StringComparison.OrdinalIgnoreCase);
        if (i >= 0) return a.Substring(i + 1);
        return a;
    }

    // 直接读 .meta 文件里写的 guid 字符串（与 YAML 里的引用原文同一形态，便于直接比对）
    static string ReadMetaGuid(string assetAbsPath)
    {
        string meta = assetAbsPath + ".meta";
        try
        {
            if (!File.Exists(meta)) return null;
            foreach (var line in File.ReadLines(meta))
            {
                if (!line.StartsWith("guid:")) continue;
                string g = line.Substring(5).Trim();
                if (g.Length > 0) return g;
            }
        }
        catch (Exception) { }
        return null;
    }

    // 该资源是否被任一 YAML 引用（meta 里的 guid 原文 / AssetDatabase 取到的 guid 任一命中即算在用）
    static bool IsReferenced(string assetPath, HashSet<string> refGuids, out string guid)
    {
        guid = ReadMetaGuid(Abs(assetPath));
        if (string.IsNullOrEmpty(guid)) guid = AssetDatabase.AssetPathToGUID(assetPath);
        string g2 = AssetDatabase.AssetPathToGUID(assetPath);
        if (!string.IsNullOrEmpty(guid) && refGuids.Contains(guid)) return true;
        if (!string.IsNullOrEmpty(g2) && refGuids.Contains(g2)) return true;
        return false;
    }

    void OnGUI()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        if (GUILayout.Button("扫描", EditorStyles.toolbarButton, GUILayout.Width(70))) DoScan();
        GUILayout.Space(4);
        if (GUILayout.Button(_tab == Tab.UnusedAssets ? "● 未用资源" : "未用资源", EditorStyles.toolbarButton, GUILayout.Width(90)))
            _tab = Tab.UnusedAssets;
        if (GUILayout.Button(_tab == Tab.ProceduralUI ? "● 程序生成界面" : "程序生成界面", EditorStyles.toolbarButton, GUILayout.Width(120)))
        {
            _tab = Tab.ProceduralUI;
            if (_proc == null || _proc.Count == 0) ScanProceduralUI();
        }
        GUILayout.FlexibleSpace();
        _search = GUILayout.TextField(_search, EditorStyles.toolbarSearchField, GUILayout.Width(180));
        EditorGUILayout.EndHorizontal();

        if (_tab == Tab.UnusedAssets) DrawUnusedTab();
        else DrawProcTab();

        EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
        EditorGUILayout.LabelField(_status, GUILayout.ExpandWidth(true));
        EditorGUILayout.EndHorizontal();
    }

    // ==================== 页签1：未用资源 ====================

    void DrawUnusedTab()
    {
        if (_scanning)
        {
            EditorGUILayout.HelpBox("扫描中……", MessageType.Info);
            return;
        }

        var filtered = FilterEntries();
        int selCount = _entries.Count(e => e.selected);
        long selBytes = _entries.Where(e => e.selected).Sum(e => e.bytes);

        EditorGUILayout.BeginHorizontal();
        GUILayout.Label("候选 " + _entries.Count + " 个 / 共 " + (_entries.Sum(e => e.bytes) / 1048576f).ToString("0.00") + " MB；勾选 " + selCount + " 个 / " + (selBytes / 1048576f).ToString("0.00") + " MB", EditorStyles.boldLabel);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("全选当前", GUILayout.Width(90))) { foreach (var e in filtered) e.selected = true; }
        if (GUILayout.Button("全不选", GUILayout.Width(70))) { foreach (var e in _entries) e.selected = false; }
        if (GUILayout.Button("导出TSV", GUILayout.Width(80))) ExportTsv();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        GUILayout.Label("备份目录（项目外）：", GUILayout.Width(140));
        string newRoot = EditorGUILayout.TextField(_backupRoot, GUILayout.ExpandWidth(true));
        if (newRoot != _backupRoot)
        {
            _backupRoot = newRoot;
            EditorPrefs.SetString(PrefBackupRoot, _backupRoot);
        }
        if (GUILayout.Button("选…", GUILayout.Width(46)))
        {
            string picked = EditorUtility.OpenFolderPanel("选择项目外的备份目录", _backupRoot, "");
            if (!string.IsNullOrEmpty(picked))
            {
                _backupRoot = picked.Replace('\\', '/');
                EditorPrefs.SetString(PrefBackupRoot, _backupRoot);
            }
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        GUI.enabled = selCount > 0 && !EditorApplication.isPlaying;
        if (GUILayout.Button("移动勾选项到项目外（连同 .meta）", GUILayout.Height(26)))
            MoveSelected(selCount, selBytes);
        GUI.enabled = true;
        if (GUILayout.Button("撤销上次移动", GUILayout.Width(110), GUILayout.Height(26)))
            UndoLastMove();
        if (GUILayout.Button("打开备份目录", GUILayout.Width(100), GUILayout.Height(26)))
        {
            if (Directory.Exists(_backupRoot)) EditorUtility.RevealInFinder(_backupRoot);
            else EditorUtility.DisplayDialog("未用资源", "备份目录还不存在：\n" + _backupRoot, "好");
        }
        EditorGUILayout.EndHorizontal();

        if (!_scanned)
        {
            EditorGUILayout.HelpBox("点左上角「扫描」：列出 Assets/Resources 下无任何 prefab/scene/asset 引用、且代码与配置里也没有按路径/文件名加载的资源。\n扫描是只读的，不会动任何文件。", MessageType.Info);
            return;
        }

        EditorGUILayout.BeginHorizontal();
        // 左：列表
        EditorGUILayout.BeginVertical(GUILayout.Width(position.width - 300));
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("勾选", GUILayout.Width(36));
        GUILayout.Label("大小", GUILayout.Width(66));
        GUILayout.Label("路径（点击行看右侧大图）", GUILayout.ExpandWidth(true));
        GUILayout.Label("定位", GUILayout.Width(44));
        EditorGUILayout.EndHorizontal();

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        for (int i = 0; i < filtered.Count; i++)
        {
            var e = filtered[i];
            EditorGUILayout.BeginHorizontal();
            e.selected = GUILayout.Toggle(e.selected, "", GUILayout.Width(28));
            GUILayout.Label((e.bytes / 1024f).ToString("0.0") + " KB", GUILayout.Width(62));
            string display = e.path.Substring("Assets/Resources/".Length);
            if (e.uiSuspect) display = "[界面图] " + display;
            var old = GUI.backgroundColor;
            if (ReferenceEquals(_focused, e)) GUI.backgroundColor = new Color(0.55f, 0.75f, 1f, 0.55f);
            if (GUILayout.Button(display, EditorStyles.label, GUILayout.ExpandWidth(true)))
            {
                _focused = e;
                var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(e.path);
                if (obj != null) Selection.activeObject = obj;
            }
            GUI.backgroundColor = old;
            if (GUILayout.Button("定位", GUILayout.Width(40)))
            {
                _focused = e;
                var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(e.path);
                if (obj != null) EditorGUIUtility.PingObject(obj);
            }
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();

        // 右：详情
        EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Width(290), GUILayout.ExpandHeight(true));
        if (_focused == null)
        {
            EditorGUILayout.LabelField("点击左侧某一行查看详情", EditorStyles.wordWrappedLabel);
        }
        else
        {
            EditorGUILayout.LabelField(Path.GetFileName(_focused.path), EditorStyles.boldLabel);
            var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(_focused.path);
            Texture2D preview = null;
            if (obj != null)
            {
                preview = AssetPreview.GetAssetPreview(obj);
                if (preview == null) preview = AssetPreview.GetMiniThumbnail(obj);
            }
            if (preview != null)
            {
                Rect r = GUILayoutUtility.GetRect(260, 260, GUILayout.ExpandWidth(false));
                float scale = Mathf.Min(1f, 260f / Mathf.Max(preview.width, preview.height));
                float pw = preview.width * scale, ph = preview.height * scale;
                EditorGUI.DrawPreviewTexture(new Rect(r.x + (260 - pw) * 0.5f, r.y + (260 - ph) * 0.5f, pw, ph), preview, null, ScaleMode.ScaleToFit);
            }
            else if (obj != null && AssetPreview.IsLoadingAssetPreview(obj.GetInstanceID()))
            {
                // 预览图还在异步生成，刷新一下下一帧再取
                EditorGUILayout.LabelField("（预览生成中…）", GUILayout.Height(24));
                Repaint();
            }
            else
            {
                EditorGUILayout.LabelField("（无预览）", GUILayout.Height(24));
            }
            EditorGUILayout.SelectableLabel(_focused.path, EditorStyles.wordWrappedLabel, GUILayout.Height(56));
            EditorGUILayout.LabelField("大小：" + (_focused.bytes / 1024f).ToString("0.0") + " KB");
            EditorGUILayout.LabelField("说明：" + (_focused.note ?? "零引用"));
            if (GUILayout.Button("在 Project 窗口定位"))
            {
                if (obj != null) EditorGUIUtility.PingObject(obj);
            }
            if (GUILayout.Button("在资源管理器中显示"))
            {
                EditorUtility.RevealInFinder(Abs(_focused.path));
            }
        }
        EditorGUILayout.EndVertical();
        EditorGUILayout.EndHorizontal();
    }

    List<Entry> FilterEntries()
    {
        if (string.IsNullOrEmpty(_search)) return _entries;
        string q = _search.ToLowerInvariant();
        return _entries.Where(e => e.path.ToLowerInvariant().Contains(q)).ToList();
    }

    string _codeText;
    HashSet<string> _literals;
    HashSet<string> _prefixLits;
    string _confText;

    // 代码/配置字面量是否命中了该资源（只认引号内字符串：完整路径 / 带路径的文件名 / 目录前缀）
    string CodeRefReason(string rel, string noext, string baseName, string dir)
    {
        if (_literals.Contains(noext)) return "字面量:完整路径";
        if (_literals.Contains(baseName)) return "字面量:文件名";
        string stem = Path.GetFileNameWithoutExtension(rel);
        if (_literals.Contains(stem)) return "字面量:文件名";
        if (!string.IsNullOrEmpty(dir) && _literals.Contains(dir)) return "字面量:目录";
        foreach (var l in _prefixLits)
        {
            if (l == noext || noext.StartsWith(l + "/") || rel.StartsWith(l + "/")) return "字面量前缀:" + l;
        }
        return null;
    }

    void ExportTsv()
    {
        if (_entries == null || _entries.Count == 0)
        {
            EditorUtility.DisplayDialog("未用资源", "还没有扫描结果。", "好");
            return;
        }
        string dir = ProjectRoot + "/Logs";
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        string f = dir + "/UnusedResourceCleaner_export_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".tsv";
        var sb = new StringBuilder();
        sb.AppendLine("size_kb\tpath");
        foreach (var e in _entries.OrderByDescending(x => x.bytes))
            sb.AppendLine((e.bytes / 1024f).ToString("0.0") + "\t" + e.path);
        File.WriteAllText(f, sb.ToString(), new UTF8Encoding(false));
        _status = "已导出 " + _entries.Count + " 条到 " + f;
        EditorUtility.RevealInFinder(f);
    }

    void DoScan()
    {
        _scanning = true;
        try
        {
            ScanUnusedInternal();
            _scanned = true;
            _status = "扫描完成：候选 " + _entries.Count + " 个，合计 " + (_entries.Sum(e => e.bytes) / 1048576f).ToString("0.00") + " MB。（只读扫描，未改动任何文件）";
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            _status = "扫描失败：" + ex.Message;
        }
        finally
        {
            _scanning = false;
            Repaint();
        }
    }

    void ScanUnusedInternal()
    {
        string[] allAssets = AssetDatabase.GetAllAssetPaths();

        // 1) 全库 YAML 引用集合（按 guid）
        var refGuids = new HashSet<string>();
        foreach (var p in allAssets)
        {
            if (!p.StartsWith("Assets/")) continue;
            if (!YamlExt.Contains(Path.GetExtension(p))) continue;
            string abs = Abs(p);
            if (!File.Exists(abs)) continue;
            try
            {
                string txt = File.ReadAllText(abs);
                foreach (Match m in GuidRegex.Matches(txt)) refGuids.Add(m.Groups[1].Value);
            }
            catch (Exception) { }
        }

        // 2) 代码与配置文本
        StringBuilder code = new StringBuilder();
        StringBuilder conf = new StringBuilder();
        string scriptsDir = Path.Combine(Application.dataPath, "Scripts");
        if (Directory.Exists(scriptsDir))
        {
            foreach (var f in Directory.GetFiles(scriptsDir, "*.cs", SearchOption.AllDirectories))
            {
                try { code.Append(File.ReadAllText(f)).Append('\n'); } catch (Exception) { }
            }
        }
        string assetsAbs = Application.dataPath;
        foreach (var f in Directory.GetFiles(assetsAbs, "*.*", SearchOption.AllDirectories))
        {
            string ext = Path.GetExtension(f).ToLowerInvariant();
            if (ext == ".csv" || ext == ".json" || ext == ".txt" || ext == ".bytes")
            {
                try { conf.Append(File.ReadAllText(f)).Append('\n'); } catch (Exception) { }
            }
        }
        _codeText = code.ToString();
        _confText = conf.ToString();

        // 3) 代码/配置里的字符串字面量（只认引号内字符串，不做裸子串匹配）
        _literals = new HashSet<string>();
        _prefixLits = new HashSet<string>();
        foreach (var src in new[] { _codeText, _confText })
        {
            foreach (Match m in LitRegex.Matches(src))
            {
                string lit = m.Groups[1].Value.Trim().Trim('/');
                if (lit.Length == 0) continue;
                _literals.Add(lit);
                string norm = lit.Replace('\\', '/');
                if (norm != lit) _literals.Add(norm);
                if (norm.Contains("/") && norm.Length >= 4) _prefixLits.Add(norm);
            }
        }

        // 4) 候选
        var list = new List<Entry>();
        foreach (var p in allAssets)
        {
            if (!p.StartsWith(ScanRoot + "/")) continue;
            if (SkipExt.Contains(Path.GetExtension(p))) continue;
            string abs = Abs(p);
            if (!File.Exists(abs)) continue;
            if (Directory.Exists(abs)) continue;

            string guid;
            if (IsReferenced(p, refGuids, out guid)) continue;

            string rel = p.Substring((ScanRoot + "/").Length);
            string noext = Path.ChangeExtension(rel, null).Replace('\\', '/');
            string baseName = Path.GetFileName(rel);
            string dir = Path.GetDirectoryName(rel)?.Replace('\\', '/') ?? "";

            string why = CodeRefReason(rel, noext, baseName, dir);
            if (why != null) continue;

            long sz = 0;
            try { sz = new FileInfo(abs).Length; } catch (Exception) { }

            list.Add(new Entry
            {
                path = p,
                bytes = sz,
                guid = guid,
                uiSuspect = p.StartsWith("Assets/Resources/UI/"),
                selected = false,
                note = p.StartsWith("Assets/Resources/UI/") ? "界面目录：可能是界面在用但引用对不上的图，删前务必核对" : "会进包但零引用（YAML/字面量路径均未命中）"
            });
        }

        list.Sort((a, b) => b.bytes.CompareTo(a.bytes));
        _entries = list;
        _focused = null;
        Repaint();

        // 诊断：把每个资源被哪条规则排除写进 Logs，便于核对数量对不上时排查
        try
        {
            var dbg = new List<string>();
            dbg.Add("资源\t大小KB\t结果\t原因");
            int all = 0, kept = 0;
            foreach (var p in allAssets)
            {
                if (!p.StartsWith(ScanRoot + "/")) continue;
                if (SkipExt.Contains(Path.GetExtension(p))) continue;
                string abs0 = Abs(p);
                if (!File.Exists(abs0) || Directory.Exists(abs0)) continue;
                all++;
                string g; bool refd = IsReferenced(p, refGuids, out g);
                string rel0 = p.Substring((ScanRoot + "/").Length);
                string noext0 = Path.ChangeExtension(rel0, null).Replace('\\', '/');
                string base0 = Path.GetFileName(rel0);
                string dir0 = Path.GetDirectoryName(rel0)?.Replace('\\', '/') ?? "";
                string why = refd ? "被YAML引用" : CodeRefReason(rel0, noext0, base0, dir0);
                long sz0 = 0; try { sz0 = new FileInfo(abs0).Length; } catch (Exception) { }
                if (why == null) { kept++; dbg.Add(rel0 + "\t" + (sz0 / 1024f).ToString("0.0") + "\t候选\t-"); }
                else dbg.Add(rel0 + "\t" + (sz0 / 1024f).ToString("0.0") + "\t排除\t" + why);
            }
            dbg.Insert(1, "合计:\t" + all + "\t候选:\t" + kept);
            string dbgDir = ProjectRoot + "/Logs";
            if (!Directory.Exists(dbgDir)) Directory.CreateDirectory(dbgDir);
            File.WriteAllLines(dbgDir + "/UnusedResourceCleaner_scan_detail.txt", dbg, new UTF8Encoding(false));
            Debug.Log("[未用资源] 扫描明细已写 Logs/UnusedResourceCleaner_scan_detail.txt（资源 " + all + "，候选 " + kept + "）");
        }
        catch (Exception ex) { Debug.LogWarning("[未用资源] 写诊断明细失败: " + ex.Message); }
    }

    void MoveSelected(int selCount, long selBytes)
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("未用资源", "Play 模式下不执行移动，请先退出 Play。", "好");
            return;
        }
        var sel = _entries.Where(e => e.selected).ToList();
        if (sel.Count == 0) return;
        if (string.IsNullOrEmpty(_backupRoot) || !Path.IsPathRooted(_backupRoot))
        {
            EditorUtility.DisplayDialog("未用资源", "请先设置备份目录（必须是项目目录之外的绝对路径）。", "好");
            return;
        }
        string bkFull = Path.GetFullPath(_backupRoot).Replace('\\', '/');
        string projFull = Path.GetFullPath(ProjectRoot).Replace('\\', '/');
        if (bkFull.StartsWith(projFull))
        {
            EditorUtility.DisplayDialog("未用资源", "备份目录必须在工程目录之外（当前在工程内）：\n" + bkFull, "好");
            return;
        }

        bool ok = EditorUtility.DisplayDialog(
            "确认移出项目",
            "将把 " + sel.Count + " 个资源（" + (selBytes / 1048576f).ToString("0.00") + " MB）连同 .meta 移动到项目外：\n" + bkFull +
            "\n\n文件不会删除，移动后立即从工程资产库移除，不会被任何构建打包；可随时点「撤销上次移动」还原。",
            "移动", "取消");
        if (!ok) return;

        string ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        Directory.CreateDirectory(bkFull);
        var manifest = new List<string>();
        int moved = 0, failed = 0;

        for (int i = 0; i < sel.Count; i++)
        {
            var e = sel[i];
            EditorUtility.DisplayProgressBar("移出未用资源", e.path, (float)i / Mathf.Max(1, sel.Count));
            try
            {
                string src = Abs(e.path);
                if (!File.Exists(src)) { failed++; continue; }
                string dst = bkFull + "/" + e.path.Replace('\\', '/');
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                MoveFileSafe(src, dst);
                if (File.Exists(src + ".meta")) MoveFileSafe(src + ".meta", dst + ".meta");
                manifest.Add(e.path + "\t" + dst);
                moved++;
            }
            catch (Exception ex)
            {
                failed++;
                Debug.LogWarning("[未用资源] 移动失败 " + e.path + " : " + ex.Message);
            }
        }
        EditorUtility.ClearProgressBar();

        string logDir = ProjectRoot + "/Logs";
        if (!Directory.Exists(logDir)) Directory.CreateDirectory(logDir);
        string mf = logDir + "/UnusedResourceCleaner_manifest_" + ts + ".txt";
        File.WriteAllLines(mf, manifest, new UTF8Encoding(false));
        EditorPrefs.SetString(PrefLastManifest, mf);

        Debug.Log("[未用资源] 已移出 " + moved + " 个资源到 " + bkFull + "，失败 " + failed + "；manifest=" + mf);
        _status = "已移出 " + moved + " 个到项目外：" + bkFull + "（失败 " + failed + "，manifest：" + Path.GetFileName(mf) + "）";
        // 移动/刷新放到 delayCall，避免在 OnGUI 里刷新资产库导致布局中断
        EditorApplication.delayCall += () =>
        {
            AssetDatabase.Refresh();
            ScanUnusedInternal();
            _scanned = true;
            Repaint();
        };
    }

    void UndoLastMove()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("未用资源", "Play 模式下不执行还原，请先退出 Play。", "好");
            return;
        }
        string mf = EditorPrefs.GetString(PrefLastManifest, "");
        if (string.IsNullOrEmpty(mf) || !File.Exists(mf))
        {
            EditorUtility.DisplayDialog("未用资源", "没有找到上次移动的 manifest。", "好");
            return;
        }
        var lines = File.ReadAllLines(mf).Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (lines.Count == 0)
        {
            EditorUtility.DisplayDialog("未用资源", "manifest 为空，无可还原。", "好");
            return;
        }
        if (!EditorUtility.DisplayDialog("撤销上次移动", "将把上次移出的 " + lines.Count + " 个资源（连同 .meta）从备份区拷回工程。继续？", "还原", "取消"))
            return;

        int ok = 0, miss = 0;
        foreach (var line in lines)
        {
            var parts = line.Split('\t');
            if (parts.Length < 2) continue;
            string assetPath = parts[0];
            string dst = parts[1].Replace('\\', '/');
            string src = Abs(assetPath);
            try
            {
                if (!File.Exists(dst)) { miss++; continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(src));
                if (File.Exists(src)) File.Delete(src);
                File.Copy(dst, src);
                if (File.Exists(dst + ".meta"))
                {
                    if (File.Exists(src + ".meta")) File.Delete(src + ".meta");
                    File.Copy(dst + ".meta", src + ".meta");
                }
                ok++;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[未用资源] 还原失败 " + assetPath + " : " + ex.Message);
            }
        }
        AssetDatabase.Refresh();
        _status = "已从 manifest 还原 " + ok + " 个资源（备份区缺文件 " + miss + "）。";
        Debug.Log("[未用资源] " + _status);
        EditorApplication.delayCall += () =>
        {
            ScanUnusedInternal();
            _scanned = true;
            Repaint();
        };
    }

    // ==================== 页签2：程序生成界面 ====================

    void ScanProceduralUI()
    {
        var list = new List<ProcEntry>();
        string scriptsDir = Path.Combine(Application.dataPath, "Scripts");
        if (Directory.Exists(scriptsDir))
        {
            string addPattern = "AddComponent\\s*<\\s*(?:UnityEngine\\.UI\\.)?(" + string.Join("|", UiControlNames) + ")\\s*>";
            var addRegex = new Regex(addPattern, RegexOptions.Compiled);
            var newGoRegex = new Regex("new\\s+GameObject\\s*\\(", RegexOptions.Compiled);
            var clsRegex = new Regex("class\\s+(\\w+)", RegexOptions.Compiled);
            foreach (var f in Directory.GetFiles(scriptsDir, "*.cs", SearchOption.AllDirectories))
            {
                string s;
                try { s = File.ReadAllText(f); } catch (Exception) { continue; }
                int newGo = newGoRegex.Matches(s).Count;
                var cm = addRegex.Matches(s);
                int ctl = cm.Count;
                if (newGo == 0 && ctl == 0) continue;
                var cls = clsRegex.Match(s);
                var names = new HashSet<string>();
                foreach (Match m in cm) names.Add(m.Groups[1].Value);
                list.Add(new ProcEntry
                {
                    path = ToAssetPathFromAbs(f),
                    className = cls.Success ? cls.Groups[1].Value : "?",
                    newGo = newGo,
                    uiCtl = ctl,
                    controls = string.Join(",", names)
                });
            }
        }
        list.Sort((a, b) => (b.uiCtl + b.newGo).CompareTo(a.uiCtl + a.newGo));
        _proc = list;
        Repaint();
    }

    void DrawProcTab()
    {
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label("代码动态创建 UI 的脚本（new GameObject / AddComponent<Image|Text|Button|…>）", EditorStyles.boldLabel);
        GUILayout.FlexibleSpace();
        _procIncludeAll = GUILayout.Toggle(_procIncludeAll, "包含仅少量 GO 的脚本", GUILayout.Width(180));
        if (GUILayout.Button("重新扫描", GUILayout.Width(80))) ScanProceduralUI();
        EditorGUILayout.EndHorizontal();

        var shown = _proc.Where(p =>
        {
            if (!_procIncludeAll && p.uiCtl < 2) return false;
            if (string.IsNullOrEmpty(_search)) return true;
            string q = _search.ToLowerInvariant();
            return p.path.ToLowerInvariant().Contains(q) || p.className.ToLowerInvariant().Contains(q);
        }).ToList();

        GUILayout.Label("命中 " + shown.Count + " 个脚本（总 " + _proc.Count + " 个）");
        _procScroll = EditorGUILayout.BeginScrollView(_procScroll);
        foreach (var p in shown)
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(p.className, GUILayout.Width(190));
            GUILayout.Label("GO " + p.newGo, GUILayout.Width(52));
            GUILayout.Label("控件 " + p.uiCtl, GUILayout.Width(62));
            GUILayout.Label(p.controls, GUILayout.Width(210));
            GUILayout.Label(p.path.StartsWith("Assets/") ? p.path.Substring("Assets/".Length) : p.path, EditorStyles.miniLabel, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("定位", GUILayout.Width(40)))
            {
                var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(p.path);
                if (obj != null) { EditorGUIUtility.PingObject(obj); Selection.activeObject = obj; }
            }
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndScrollView();
    }
}
#endif
