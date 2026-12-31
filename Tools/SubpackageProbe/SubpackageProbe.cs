using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace SubpackageProbe
{
    /// <summary>
    /// 微信小游戏分包 T0 临时探测脚本（本机测试用，不入库，测试完删除）
    /// </summary>
    public static class SubpackageProbe
    {
        const string LogFile = "Logs/SubpackageProbe.log";
        static AddRequest s_AddRequest;
        static double s_AddStart;

        static void Log(string s)
        {
            Directory.CreateDirectory("Logs");
            File.AppendAllText(LogFile, "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s + "\n", Encoding.UTF8);
            Debug.Log("[SubpackageProbe] " + s);
        }

        static SerializedObject GetPlayerSettingsSO()
        {
            var objs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (objs == null || objs.Length == 0) return null;
            return new SerializedObject(objs[0]);
        }

        public static bool GetAutoStreaming()
        {
            var so = GetPlayerSettingsSO();
            if (so == null) return false;
            var p = so.FindProperty("autoStreaming");
            return p != null && p.boolValue;
        }

        public static bool SetAutoStreaming(bool value)
        {
            var so = GetPlayerSettingsSO();
            if (so == null) return false;
            var p = so.FindProperty("autoStreaming");
            if (p == null) { Log("ProjectSettings.autoStreaming 字段不存在"); return false; }
            p.boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Log("Set autoStreaming=" + value + " -> now " + p.boolValue);
            return true;
        }

        static Type FindType(string fullName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = null;
                try { t = asm.GetType(fullName, false); } catch { }
                if (t != null) return t;
            }
            return null;
        }

        static IEnumerable<Type> SafeTypes(Assembly asm)
        {
            try { return asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { return e.Types.Where(x => x != null); }
            catch { return new Type[0]; }
        }

        static string DumpType(Type t, bool dumpMethods)
        {
            var sb = new StringBuilder();
            sb.AppendLine("--- TYPE " + t.FullName + " (asm=" + t.Assembly.GetName().Name + ", public=" + t.IsPublic + ")");
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            foreach (var f in t.GetFields(flags))
            {
                object v = null;
                try { if (f.IsStatic) v = f.GetValue(null); } catch (Exception e) { v = "<err " + e.Message + ">"; }
                string vs = v == null ? "null" : v.ToString();
                if (vs.Length > 200) vs = vs.Substring(0, 200) + "...";
                sb.AppendLine("  field " + (f.IsStatic ? "static " : "") + f.FieldType.Name + " " + f.Name + " = " + vs);
            }
            foreach (var p in t.GetProperties(flags))
            {
                object v = null;
                try { if (p.GetIndexParameters().Length == 0) v = p.GetValue(null, null); }                 catch (Exception) { v = "<err>"; }
                string vs = v == null ? "null" : v.ToString();
                if (vs.Length > 200) vs = vs.Substring(0, 200) + "...";
                sb.AppendLine("  prop " + p.PropertyType.Name + " " + p.Name + " = " + vs);
            }
            if (dumpMethods)
            {
                foreach (var m in t.GetMethods(flags).Where(m => !m.IsSpecialName))
                {
                    sb.AppendLine("  method " + (m.IsStatic ? "static " : "") + m.ReturnType.Name + " " + m.Name + "(" +
                                  string.Join(", ", m.GetParameters().Select(pi => pi.ParameterType.Name + " " + pi.Name)) + ")");
                }
            }
            return sb.ToString();
        }

        [MenuItem("Tools/分包测试/00_环境体检")]
        public static void EnvCheck()
        {
            var sb = new StringBuilder();
            sb.AppendLine("===== ENV CHECK " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " =====");
            sb.AppendLine("unity=" + Application.unityVersion + " platform=" + Application.platform);
            sb.AppendLine("PlayerSettings.autoStreaming=" + GetAutoStreaming());
            sb.AppendLine("dataPath=" + Application.dataPath);

            sb.AppendLine("--- assemblies matching InstantGame/AutoStreaming ---");
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var n = asm.GetName().Name;
                if (n.IndexOf("InstantGame", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("AutoStream", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sb.AppendLine("asm: " + n + " types=" + SafeTypes(asm).Count());
                }
            }

            var tPipeline = FindType("Unity.InstantGame.IGBuildPipeline");
            sb.AppendLine("IGBuildPipeline found=" + (tPipeline != null));
            if (tPipeline != null)
            {
                try
                {
                    var m = tPipeline.GetMethod("GetInstantGameCDNRoot", BindingFlags.Public | BindingFlags.Static);
                    var r = m != null ? m.Invoke(null, null) : null;
                    sb.AppendLine("GetInstantGameCDNRoot()=\"" + (r ?? "null") + "\"");
                }
                catch (Exception e) { sb.AppendLine("GetInstantGameCDNRoot err: " + e); }
            }

            var tSettings = FindType("Unity.AutoStreaming.AutoStreamingSettings");
            if (tSettings != null) sb.Append(DumpType(tSettings, true));
            else sb.AppendLine("AutoStreamingSettings type NOT FOUND");

            var tUOS = FindType("Unity.AutoStreaming.ASUOSHelper");
            if (tUOS != null) sb.Append(DumpType(tUOS, true));
            else sb.AppendLine("ASUOSHelper type NOT FOUND");

            var tConst = FindType("Unity.AutoStreaming.ASBuildConstants");
            if (tConst != null) sb.Append(DumpType(tConst, false));

            // MiniGameConfig 读取
            try
            {
                var cfgType = FindType("WeChatWASM.MiniGameConfig") ?? AppDomain.CurrentDomain.GetAssemblies()
                    .SelectMany(a => SafeTypes(a)).FirstOrDefault(t => t.Name == "MiniGameConfig");
                if (cfgType != null)
                {
                    sb.AppendLine("MiniGameConfig type: " + cfgType.FullName + " (" + cfgType.Assembly.GetName().Name + ")");
                    var assetPath = "Assets/WX-WASM-SDK-V3/Editor/MiniGameConfig.asset";
                    var obj = AssetDatabase.LoadAssetAtPath(assetPath, cfgType);
                    sb.AppendLine("MiniGameConfig asset loaded=" + (obj != null));
                    if (obj != null)
                    {
                        foreach (var f in cfgType.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                        {
                            object v = null;
                            try { v = f.GetValue(obj); } catch { }
                            string vs = v == null ? "null" : v.ToString();
                            if (vs.Length > 120) vs = vs.Substring(0, 120) + "...";
                            sb.AppendLine("  cfg." + f.Name + " = " + vs);
                        }
                    }
                }
                else sb.AppendLine("MiniGameConfig type NOT FOUND");
            }
            catch (Exception e) { sb.AppendLine("MiniGameConfig dump err: " + e.Message); }

            sb.AppendLine("===== END ENV CHECK =====");
            File.AppendAllText(LogFile, sb.ToString(), Encoding.UTF8);
            Debug.Log("[SubpackageProbe] EnvCheck done, see " + LogFile);
        }

        [MenuItem("Tools/分包测试/01_安装InstantGame")]
        public static void InstallInstantGame()
        {
            if (FindType("Unity.InstantGame.IGBuildPipeline") != null)
            {
                Log("InstantGame 已安装，跳过");
                return;
            }
            if (s_AddRequest != null && !s_AddRequest.IsCompleted)
            {
                Log("已有安装请求在进行中");
                return;
            }
            Log("Client.Add(com.unity.instantgame@1.0.15) 发起");
            s_AddStart = EditorApplication.timeSinceStartup;
            s_AddRequest = Client.Add("com.unity.instantgame@1.0.15");
            EditorApplication.update += PollAdd;
        }

        [MenuItem("Tools/分包测试/06_安装InstantGame_1.1.5")]
        public static void InstallInstantGame115()
        {
            if (FindType("Unity.InstantGame.IGBuildPipeline") != null)
            {
                Log("InstantGame 已安装，跳过");
                return;
            }
            if (s_AddRequest != null && !s_AddRequest.IsCompleted)
            {
                Log("已有安装请求在进行中");
                return;
            }
            Log("Client.Add(com.unity.instantgame@1.1.5) 发起");
            s_AddStart = EditorApplication.timeSinceStartup;
            s_AddRequest = Client.Add("com.unity.instantgame@1.1.5");
            EditorApplication.update += PollAdd;
        }

        static void PollAdd()
        {
            if (s_AddRequest == null) { EditorApplication.update -= PollAdd; return; }
            if (!s_AddRequest.IsCompleted)
            {
                if (EditorApplication.timeSinceStartup - s_AddStart > 180)
                {
                    Log("安装请求超时 180s，status=" + s_AddRequest.Status);
                    EditorApplication.update -= PollAdd;
                    s_AddRequest = null;
                }
                return;
            }
            EditorApplication.update -= PollAdd;
            try
            {
                if (s_AddRequest.Status == StatusCode.Success)
                {
                    var p = s_AddRequest.Result;
                    Log("安装成功: " + p.name + "@" + p.version + " resolved=" + p.resolvedPath);
                }
                else
                {
                    Log("安装失败: status=" + s_AddRequest.Status + " error=" + (s_AddRequest.Error != null ? s_AddRequest.Error.message : "null"));
                }
            }
            catch (Exception e) { Log("安装结果异常: " + e); }
            s_AddRequest = null;
        }

        [MenuItem("Tools/分包测试/03_开关AutoStreaming_开")]
        public static void EnableAutoStreaming() { SetAutoStreaming(true); }

        [MenuItem("Tools/分包测试/04_开关AutoStreaming_关")]
        public static void DisableAutoStreaming() { SetAutoStreaming(false); }

        [MenuItem("Tools/分包测试/05_转储引擎AutoStreaming类型")]
        public static void DumpEngineAutoStreaming()
        {
            var sb = new StringBuilder();
            sb.AppendLine("===== ENGINE AUTOSTREAMING TYPES " + DateTime.Now.ToString("HH:mm:ss") + " =====");
            var asms = AppDomain.CurrentDomain.GetAssemblies().Where(a =>
            {
                var n = a.GetName().Name;
                return n == "UnityEditor" || n == "UnityEditor.CoreModule" || n == "UnityEngine.AutoStreamingModule" || n == "UnityEngine.CoreModule";
            }).ToList();
            foreach (var asm in asms)
            {
                foreach (var t in SafeTypes(asm))
                {
                    if (t.Name.IndexOf("AutoStreaming", StringComparison.OrdinalIgnoreCase) >= 0 || t.Name.IndexOf("InstantGame", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        sb.AppendLine("[" + asm.GetName().Name + "] " + t.FullName + " public=" + t.IsPublic);
                    }
                }
            }
            var tSettings = FindType("UnityEditor.AutoStreamingSettings");
            if (tSettings != null) sb.Append(DumpType(tSettings, true));
            var tEditor = FindType("Unity.AutoStreaming.AutoStreamingEditor");
            if (tEditor != null) sb.Append(DumpType(tEditor, true));
            sb.AppendLine("===== END =====");
            File.AppendAllText(LogFile, sb.ToString(), Encoding.UTF8);
            Debug.Log("[SubpackageProbe] DumpEngineAutoStreaming done");
        }

        [MenuItem("Tools/分包测试/02_打开AutoStreaming窗口")]
        public static void OpenASWindow()
        {
            var t = FindType("Unity.AutoStreaming.ASMainWindow");
            if (t == null) { Log("ASMainWindow type NOT FOUND（instantgame 未装）"); return; }
            try
            {
                var mi = t.GetMethod("ShowWindow", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (mi != null) { mi.Invoke(null, null); Log("ShowWindow invoked"); }
                else
                {
                    var w = EditorWindow.GetWindow(t, false, "Auto Streaming");
                    if (w != null) w.Show();
                    Log("GetWindow(ASMainWindow) invoked");
                }
            }
            catch (Exception e) { Log("OpenASWindow err: " + e); }
        }

        // ================= 07: 开 AutoStreaming + 同步 + 导出资源清单 =================
        static Type ASType() { return FindType("UnityEditor.AutoStreamingSettings"); }

        static object ASStatic(string method, params object[] args)
        {
            var t = ASType();
            if (t == null) throw new Exception("AutoStreamingSettings type NOT FOUND");
            MethodInfo mi = null;
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            {
                if (m.Name != method) continue;
                var ps = m.GetParameters();
                if (ps.Length != args.Length) continue;
                bool ok = true;
                for (int k = 0; k < ps.Length; k++)
                {
                    if (args[k] == null) continue;
                    if (!ps[k].ParameterType.IsInstanceOfType(args[k])) { ok = false; break; }
                }
                if (ok) { mi = m; break; }
            }
            if (mi == null) throw new MissingMethodException("AutoStreamingSettings." + method + "/" + args.Length);
            return mi.Invoke(null, args);
        }

        [MenuItem("Tools/分包测试/07_开AS_同步_导出清单")]
        public static void EnableAndDumpResources()
        {
            try
            {
                SetAutoStreaming(true);
                var tPS = FindType("UnityEditor.PlayerSettings");
                if (tPS != null)
                {
                    var pFont = tPS.GetProperty("fontStreaming", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    Log("PlayerSettings.fontStreaming prop=" + (pFont != null ? Convert.ToString(pFont.GetValue(null, null)) : "<none>"));
                }

                var ext = FindType("Unity.AutoStreaming.ExternalCodeHelper");
                if (ext != null)
                {
                    foreach (var mn in new[] { "SyncTextures", "SyncAudios", "SyncMeshes", "SyncAnimationes", "SyncScenes", "SyncSharedAssets" })
                    {
                        var mi = ext.GetMethod(mn, BindingFlags.Public | BindingFlags.Static);
                        if (mi == null) { Log("ExternalCodeHelper." + mn + " NOT FOUND"); continue; }
                        try
                        {
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            if (mn == "SyncTextures") mi.Invoke(null, new object[] { false }); else mi.Invoke(null, null);
                            Log(mn + " done in " + sw.ElapsedMilliseconds + "ms");
                        }
                        catch (Exception e) { Log(mn + " err: " + (e.InnerException ?? e)); }
                    }
                }
                else
                {
                    Log("ExternalCodeHelper NOT FOUND, fallback AutoStreamingSettings");
                    try { ASStatic("SyncTextures", false); ASStatic("SyncAudios"); ASStatic("SyncMeshes"); ASStatic("SyncAnimations"); ASStatic("SyncScenes"); ASStatic("SyncSharedSceneAssets"); }
                    catch (Exception e) { Log("fallback sync err: " + (e.InnerException ?? e)); }
                }
                DumpResources();
            }
            catch (Exception e) { Log("EnableAndDumpResources err: " + (e.InnerException ?? e)); }
        }

        [MenuItem("Tools/分包测试/07b_仅导出清单")]
        public static void DumpResourcesOnly()
        {
            try { DumpResources(); } catch (Exception e) { Log("DumpResourcesOnly err: " + (e.InnerException ?? e)); }
        }

        public static void DumpResources()
        {
            var sb = new StringBuilder();
            sb.AppendLine("type\tid\tflag\tvalue\tabSize\trtSize\textra\tpath");
            int n = Convert.ToInt32(ASStatic("GetTextureCount"));
            for (int i = 0; i < n; i++)
            {
                try
                {
                    string p = Convert.ToString(ASStatic("GetTexAssetPath", i));
                    bool up = Convert.ToBoolean(ASStatic("GetTexUsePlaceholder", i));
                    int ab = Convert.ToInt32(ASStatic("GetTexAssetBundleSize", i));
                    int rt = Convert.ToInt32(ASStatic("GetTexRuntimeMemorySize", i));
                    int w = Convert.ToInt32(ASStatic("GetTexWidth", i));
                    int h = Convert.ToInt32(ASStatic("GetTexHeight", i));
                    sb.AppendLine("tex\t" + i + "\tusePlaceholder\t" + up + "\t" + ab + "\t" + rt + "\t" + w + "x" + h + "\t" + p);
                }
                catch (Exception e) { sb.AppendLine("tex\t" + i + "\tERR\t" + (e.InnerException ?? e).Message); }
            }
            n = Convert.ToInt32(ASStatic("GetAudioCount"));
            for (int i = 0; i < n; i++)
            {
                try
                {
                    string p = Convert.ToString(ASStatic("GetAudioAssetPath", i));
                    bool od = Convert.ToBoolean(ASStatic("GetAudioOnDemandDownload", i));
                    int rt = Convert.ToInt32(ASStatic("GetAudioRuntimeMemorySize", i));
                    sb.AppendLine("audio\t" + i + "\tonDemand\t" + od + "\t\t" + rt + "\t\t" + p);
                }
                catch (Exception e) { sb.AppendLine("audio\t" + i + "\tERR\t" + (e.InnerException ?? e).Message); }
            }
            n = Convert.ToInt32(ASStatic("GetMeshCount"));
            for (int i = 0; i < n; i++)
            {
                try
                {
                    string p = Convert.ToString(ASStatic("GetMeshAssetPath", i));
                    bool od = Convert.ToBoolean(ASStatic("GetMeshOnDemandDownload", i));
                    int rt = Convert.ToInt32(ASStatic("GetMeshRuntimeMemorySize", i));
                    sb.AppendLine("mesh\t" + i + "\tonDemand\t" + od + "\t\t" + rt + "\t\t" + p);
                }
                catch (Exception e) { sb.AppendLine("mesh\t" + i + "\tERR\t" + (e.InnerException ?? e).Message); }
            }
            n = Convert.ToInt32(ASStatic("GetAnimationCount"));
            for (int i = 0; i < n; i++)
            {
                try
                {
                    string p = Convert.ToString(ASStatic("GetAnimationAssetPath", i));
                    bool od = Convert.ToBoolean(ASStatic("GetAnimationOnDemandDownload", i));
                    int rt = Convert.ToInt32(ASStatic("GetAnimationRuntimeMemorySize", i));
                    sb.AppendLine("anim\t" + i + "\tonDemand\t" + od + "\t\t" + rt + "\t\t" + p);
                }
                catch (Exception e) { sb.AppendLine("anim\t" + i + "\tERR\t" + (e.InnerException ?? e).Message); }
            }
            n = Convert.ToInt32(ASStatic("GetSceneCount"));
            for (int i = 0; i < n; i++)
            {
                try
                {
                    string p = Convert.ToString(ASStatic("GetSceneAssetPath", i));
                    bool od = Convert.ToBoolean(ASStatic("GetSceneOnDemandDownload", i));
                    int ab = Convert.ToInt32(ASStatic("GetSceneAssetBundleSize", i));
                    sb.AppendLine("scene\t" + i + "\tonDemand\t" + od + "\t" + ab + "\t\t\t" + p);
                }
                catch (Exception e) { sb.AppendLine("scene\t" + i + "\tERR\t" + (e.InnerException ?? e).Message); }
            }
            n = Convert.ToInt32(ASStatic("GetSharedSceneAssetCount"));
            for (int i = 0; i < n; i++)
            {
                try
                {
                    string p = Convert.ToString(ASStatic("GetSharedSceneAssetPath", i));
                    bool inc = Convert.ToBoolean(ASStatic("GetIncludedInSharedSceneAssetsAB", i));
                    int rt = Convert.ToInt32(ASStatic("GetRuntimeMemorySizeOfSharedSceneAsset", i));
                    sb.AppendLine("shared\t" + i + "\tincluded\t" + inc + "\t\t" + rt + "\t\t" + p);
                }
                catch (Exception e) { sb.AppendLine("shared\t" + i + "\tERR\t" + (e.InnerException ?? e).Message); }
            }
            string outFile = Path.Combine(Application.dataPath, "../Logs/AutoStreamingResources.tsv");
            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(false));
            Log("DumpResources -> " + Path.GetFullPath(outFile) + " lines=" + sb.ToString().Split('\n').Length);
        }

        // ================= 08: 按白名单标记流式（首包白名单 + 功能分组） =================
        // 规则文件格式见 keep_first_pack.txt 顶部：
        //   [首包]      -> 留首包
        //   [组:组名]   -> 标流式并归入该功能组（仅用于校验/统计/预下载分组）
        // 未列入首包且不属于任何组的资源：报错写 Logs/SubpackageUnassigned.txt（仍按流式处理，不静默留首包）。
        static string[] s_KeepRules = new string[0];
        static List<GroupRule> s_Groups = new List<GroupRule>();
        static int s_RuleErrors;

        class GroupRule
        {
            public string Name;
            /// <summary>解锁关卡：通关全局第 N 关后回城 Loading 才需要加载本组；0 = 引导结束首次回城就加载。</summary>
            public int UnlockStage;
            public readonly List<string> Prefixes = new List<string>();
        }

        static void LoadRules()
        {
            var keep = new List<string>();
            var groups = new List<GroupRule>();
            s_RuleErrors = 0;
            string f = Path.Combine(Application.dataPath, "../Tools/SubpackageProbe/keep_first_pack.txt");
            if (!File.Exists(f)) { Log("规则文件不存在: " + f); s_RuleErrors++; }
            else
            {
                GroupRule cur = null;
                bool inKeep = false;
                int lineNo = 0;
                foreach (var raw in File.ReadAllLines(f))
                {
                    lineNo++;
                    var l = raw.Trim();
                    if (l.Length == 0 || l.StartsWith("#")) continue;
                    if (l.StartsWith("[") && l.EndsWith("]"))
                    {
                        string name = l.Substring(1, l.Length - 2).Trim();
                        if (name == "首包") { inKeep = true; cur = null; }
                        else
                        {
                            inKeep = false;
                            if (name.StartsWith("组:") || name.StartsWith("组：")) name = name.Substring(2).Trim();
                            int unlock = 0;
                            int at = name.LastIndexOf('@');
                            if (at > 0)
                            {
                                string s = name.Substring(at + 1).Trim();
                                if (!int.TryParse(s, out unlock) || unlock < 0)
                                {
                                    Log("规则文件第 " + lineNo + " 行: 组解锁关号 @ 后不是非负整数: " + l);
                                    s_RuleErrors++;
                                    unlock = 0;
                                }
                                name = name.Substring(0, at).Trim();
                            }
                            cur = groups.FirstOrDefault(g => g.Name == name);
                            if (cur == null) { cur = new GroupRule { Name = name, UnlockStage = unlock }; groups.Add(cur); }
                            else if (cur.UnlockStage != unlock)
                            {
                                Log("规则文件第 " + lineNo + " 行: 组 " + name + " 解锁关号前后不一致 (" + cur.UnlockStage + " vs " + unlock + ")");
                                s_RuleErrors++;
                            }
                        }
                        continue;
                    }
                    if (l.StartsWith("!"))
                    {
                        Log("规则文件第 " + lineNo + " 行: 新格式不再支持 ! 剔除，请改用 [组:xxx] 分组: " + l);
                        s_RuleErrors++;
                        continue;
                    }
                    if (inKeep) keep.Add(l);
                    else if (cur != null) cur.Prefixes.Add(l);
                    else { Log("规则文件第 " + lineNo + " 行: 不在任何段内，已忽略: " + l); s_RuleErrors++; }
                }
            }
            s_KeepRules = keep.ToArray();
            s_Groups = groups;
            Log("规则: keep=" + s_KeepRules.Length + " groups=" + s_Groups.Count
                + " (" + string.Join(",", s_Groups.Select(g => g.Name + (g.UnlockStage > 0 ? "@" + g.UnlockStage : "@0") + ":" + g.Prefixes.Count)) + ")"
                + " errors=" + s_RuleErrors);
        }

        static bool IsKeep(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            foreach (var k in s_KeepRules) { if (path.StartsWith(k, StringComparison.OrdinalIgnoreCase)) return true; }
            return false;
        }

        static string GroupOf(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            foreach (var g in s_Groups)
                foreach (var p in g.Prefixes)
                    if (path.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return g.Name;
            return "";
        }

        static void RecordGroup(StringBuilder rows, Dictionary<string, long[]> stats, List<string> unassigned,
            string type, string path, long ab, long rt, bool streaming)
        {
            string g = streaming ? GroupOf(path) : "首包";
            if (streaming && g.Length == 0)
            {
                unassigned.Add(type + "\t" + path);
                g = "未分组";
            }
            if (!stats.TryGetValue(g, out var a)) { a = new long[2]; stats[g] = a; }
            a[0]++;
            a[1] += rt;
            rows.AppendLine(type + "\t" + g + "\t" + ab + "\t" + rt + "\t" + path);
        }

        [MenuItem("Tools/分包测试/08_按白名单标记流式")]
        public static void MarkStreamingByWhitelist()
        {
            try
            {
                LoadRules();
                var sb = new StringBuilder();
                var rows = new StringBuilder();
                rows.AppendLine("type\tgroup\tabSize\trtSize\tpath");
                var stats = new Dictionary<string, long[]>();
                var unassigned = new List<string>();

                int tOn = 0, tKeep = 0; long tOnRt = 0, tKeepRt = 0;
                int n = Convert.ToInt32(ASStatic("GetTextureCount"));
                for (int i = 0; i < n; i++)
                {
                    string p = Convert.ToString(ASStatic("GetTexAssetPath", i));
                    bool target = !IsKeep(p);
                    bool cur = Convert.ToBoolean(ASStatic("GetTexUsePlaceholder", i));
                    if (cur != target) ASStatic("SetTexUsePlaceholder", i, target);
                    int rt = Convert.ToInt32(ASStatic("GetTexRuntimeMemorySize", i));
                    int ab = Convert.ToInt32(ASStatic("GetTexAssetBundleSize", i));
                    if (target) { tOn++; tOnRt += rt; } else { tKeep++; tKeepRt += rt; }
                    RecordGroup(rows, stats, unassigned, "tex", p, ab, rt, target);
                }
                sb.AppendLine("tex: onDemand=" + tOn + " rt=" + (tOnRt / 1048576.0).ToString("F2") + "MiB, keep=" + tKeep + " rt=" + (tKeepRt / 1048576.0).ToString("F2") + "MiB");

                int aOn = 0, aKeep = 0; long aOnRt = 0, aKeepRt = 0;
                n = Convert.ToInt32(ASStatic("GetAudioCount"));
                for (int i = 0; i < n; i++)
                {
                    string p = Convert.ToString(ASStatic("GetAudioAssetPath", i));
                    bool target = !IsKeep(p);
                    bool cur = Convert.ToBoolean(ASStatic("GetAudioOnDemandDownload", i));
                    if (cur != target) ASStatic("SetAudioOnDemandDownload", i, target);
                    int rt = Convert.ToInt32(ASStatic("GetAudioRuntimeMemorySize", i));
                    if (target) { aOn++; aOnRt += rt; } else { aKeep++; aKeepRt += rt; }
                    RecordGroup(rows, stats, unassigned, "audio", p, 0, rt, target);
                }
                sb.AppendLine("audio: onDemand=" + aOn + " rt=" + (aOnRt / 1048576.0).ToString("F2") + "MiB, keep=" + aKeep + " rt=" + (aKeepRt / 1048576.0).ToString("F2") + "MiB");

                int mOn = 0, mKeep = 0;
                n = Convert.ToInt32(ASStatic("GetMeshCount"));
                for (int i = 0; i < n; i++)
                {
                    string p = Convert.ToString(ASStatic("GetMeshAssetPath", i));
                    bool target = !IsKeep(p);
                    bool cur = Convert.ToBoolean(ASStatic("GetMeshOnDemandDownload", i));
                    if (cur != target) ASStatic("SetMeshOnDemandDownload", i, target);
                    if (target) mOn++; else mKeep++;
                    RecordGroup(rows, stats, unassigned, "mesh", p, 0, 0, target);
                }
                sb.AppendLine("mesh: onDemand=" + mOn + " keep=" + mKeep);

                int nOn = 0, nKeep = 0;
                n = Convert.ToInt32(ASStatic("GetAnimationCount"));
                for (int i = 0; i < n; i++)
                {
                    string p = Convert.ToString(ASStatic("GetAnimationAssetPath", i));
                    bool target = !IsKeep(p);
                    bool cur = Convert.ToBoolean(ASStatic("GetAnimationOnDemandDownload", i));
                    if (cur != target) ASStatic("SetAnimationOnDemandDownload", i, target);
                    if (target) nOn++; else nKeep++;
                    RecordGroup(rows, stats, unassigned, "anim", p, 0, 0, target);
                }
                sb.AppendLine("anim: onDemand=" + nOn + " keep=" + nKeep);

                // 场景本轮不动：全部保持 onDemandDownload=false
                n = Convert.ToInt32(ASStatic("GetSceneCount"));
                for (int i = 0; i < n; i++)
                {
                    bool cur = Convert.ToBoolean(ASStatic("GetSceneOnDemandDownload", i));
                    if (cur) ASStatic("SetSceneOnDemandDownload", i, false);
                }
                sb.AppendLine("scene: all keep (unchanged)");

                // 功能分组统计 + 分组明细（供校验 / 预下载 / 运行时按组加载使用）
                foreach (var kv in stats.OrderByDescending(k => k.Value[1]).ThenBy(k => k.Key))
                    sb.AppendLine("group " + kv.Key + ": assets=" + kv.Value[0] + " rt=" + (kv.Value[1] / 1048576.0).ToString("F2") + "MiB");
                Directory.CreateDirectory("Logs");
                File.WriteAllText("Logs/SubpackageGroups.tsv", rows.ToString(), new UTF8Encoding(false));
                if (unassigned.Count > 0)
                {
                    File.WriteAllLines("Logs/SubpackageUnassigned.txt", unassigned.ToArray(), Encoding.UTF8);
                    sb.AppendLine("ERROR 未分组流式资源 " + unassigned.Count + " 条（已写 Logs/SubpackageUnassigned.txt；仍按流式处理，不留在首包）");
                }
                if (s_RuleErrors > 0)
                    sb.AppendLine("ERROR 规则文件有 " + s_RuleErrors + " 处错误，请查看上方日志");

                AssetDatabase.SaveAssets();
                File.AppendAllText(LogFile, sb.ToString(), Encoding.UTF8);
                Debug.Log("[SubpackageProbe] MarkStreamingByWhitelist done:\n" + sb);
            }
            catch (Exception e) { Log("MarkStreamingByWhitelist err: " + (e.InnerException ?? e)); }
        }

        // ================= 09: 生成流式数据与占位 =================
        [MenuItem("Tools/分包测试/09_生成流式数据与占位")]
        public static void GenerateStreamingDataAndPlaceholders()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                ASStatic("GenerateTexturePlaceholders");
                Log("GenerateTexturePlaceholders done at " + sw.ElapsedMilliseconds + "ms");

                var tUI = FindType("Unity.AutoStreaming.ASTextureUI");
                if (tUI == null) { Log("ASTextureUI NOT FOUND"); return; }
                var mi = tUI.GetMethod("GenerateStreamingData", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
                if (mi == null) { Log("ASTextureUI.GenerateStreamingData NOT FOUND"); return; }
                mi.Invoke(null, new object[] { false });
                Log("GenerateStreamingData done at " + sw.ElapsedMilliseconds + "ms");

                var ext = FindType("Unity.AutoStreaming.ExternalCodeHelper");
                if (ext != null)
                {
                    var sm = ext.GetMethod("SyncTextures", BindingFlags.Public | BindingFlags.Static);
                    if (sm != null) { sm.Invoke(null, new object[] { true }); Log("SyncTextures(true) done at " + sw.ElapsedMilliseconds + "ms"); }
                }

                // 取消小图（abSize < 5KB 且非 spriteatlas）标记，对齐 ExternalCodeHelper 默认策略
                int smallOff = 0;
                int n = Convert.ToInt32(ASStatic("GetTextureCount"));
                for (int i = 0; i < n; i++)
                {
                    bool cur = Convert.ToBoolean(ASStatic("GetTexUsePlaceholder", i));
                    if (!cur) continue;
                    string p = Convert.ToString(ASStatic("GetTexAssetPath", i));
                    int ab = Convert.ToInt32(ASStatic("GetTexAssetBundleSize", i));
                    if (ab < 5120 && !p.EndsWith(".spriteatlas") && !p.EndsWith(".spriteatlasv2"))
                    {
                        ASStatic("SetTexUsePlaceholder", i, false);
                        smallOff++;
                    }
                }
                Log("取消小图(<5KB)标记: " + smallOff + " 张; total=" + sw.ElapsedMilliseconds + "ms");

                // 输出标记后统计
                DumpResources();
                AssetDatabase.SaveAssets();
                // T2d：生成运行时按组预下载清单（只列最终标记为流式的 Resources 内贴图/音频）
                try { WriteStreamingGroupManifest(); }
                catch (Exception e) { Log("WriteStreamingGroupManifest err: " + (e.InnerException ?? e)); }
                Log("GenerateStreamingDataAndPlaceholders ALL DONE " + sw.ElapsedMilliseconds + "ms");
            }
            catch (Exception e) { Log("GenerateStreamingDataAndPlaceholders err: " + (e.InnerException ?? e) + " at " + sw.ElapsedMilliseconds + "ms"); }
        }

        // ================= 流式资源分组清单（运行时预下载用，T2d） =================
        // 输出 Assets/Resources/Data/StreamingGroups.txt，每行：group<TAB>type<TAB>Resources相对路径(无扩展名)
        // 只收 Assets/Resources/ 下的流式贴图/音频（可被 Resources.Load 按路径加载）；
        // 非 Resources 资源（如章节战斗背景 / VFX 贴图）无法按路径加载，另生成引用挂载预制体
        // Resources/Data/StreamingExtraRefs.prefab，运行时由 StreamingGroupPreloader 一并预下载。
        static void WriteStreamingGroupManifest()
        {
            LoadRules();
            var sb = new StringBuilder();
            sb.AppendLine("# 流式资源分组清单（SubpackageProbe 09_生成流式数据与占位 自动生成，勿手改）");
            sb.AppendLine("# 格式: group<TAB>type<TAB>Resources相对路径(无扩展名)");
            sb.AppendLine("# #unlock<TAB>group<TAB>N = 该组需通关全局第 N 关后回城 Loading 才预下载（0 = 首次回城即加载）");
            foreach (var g in s_Groups)
                sb.AppendLine("#unlock\t" + g.Name + "\t" + g.UnlockStage);
            var perGroup = new Dictionary<string, List<string>>();
            var nonResTex = new List<string>();
            int skippedNonResources = 0;
            Action<string, string> add = (type, assetPath) =>
            {
                const string res = "Assets/Resources/";
                if (!assetPath.StartsWith(res, StringComparison.OrdinalIgnoreCase))
                {
                    skippedNonResources++;
                    if (type == "tex") nonResTex.Add(assetPath);
                    return;
                }
                string rel = assetPath.Substring(res.Length).Replace('\\', '/');
                int dot = rel.LastIndexOf('.');
                if (dot > 0) rel = rel.Substring(0, dot);
                string g = GroupOf(assetPath);
                if (string.IsNullOrEmpty(g)) g = "未分组";
                if (!perGroup.TryGetValue(g, out var list)) { list = new List<string>(); perGroup[g] = list; }
                list.Add(type + "\t" + rel);
            };
            int n = Convert.ToInt32(ASStatic("GetTextureCount"));
            for (int i = 0; i < n; i++)
            {
                if (Convert.ToBoolean(ASStatic("GetTexUsePlaceholder", i)))
                    add("tex", Convert.ToString(ASStatic("GetTexAssetPath", i)));
            }
            n = Convert.ToInt32(ASStatic("GetAudioCount"));
            for (int i = 0; i < n; i++)
            {
                if (Convert.ToBoolean(ASStatic("GetAudioOnDemandDownload", i)))
                    add("audio", Convert.ToString(ASStatic("GetAudioAssetPath", i)));
            }
            var counts = new List<string>();
            int total = 0;
            foreach (var g in s_Groups)
            {
                if (!perGroup.TryGetValue(g.Name, out var list)) continue;
                foreach (var row in list) sb.AppendLine(g.Name + "\t" + row);
                counts.Add(g.Name + ":" + list.Count);
                total += list.Count;
            }
            if (perGroup.TryGetValue("未分组", out var un))
            {
                foreach (var row in un) sb.AppendLine("未分组\t" + row);
                counts.Add("未分组:" + un.Count);
                total += un.Count;
            }
            string outFile = Path.Combine(Application.dataPath, "Resources/Data/StreamingGroups.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(outFile));
            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(false));
            AssetDatabase.ImportAsset("Assets/Resources/Data/StreamingGroups.txt", ImportAssetOptions.ForceUpdate);
            Log("StreamingGroupManifest -> Assets/Resources/Data/StreamingGroups.txt total=" + total
                + " (" + string.Join(",", counts.ToArray()) + ") skippedNonResources=" + skippedNonResources);
            BuildStreamingExtraRefsPrefab(nonResTex);
        }

        // 把不在 Resources 下的流式贴图（章节战斗背景 / VFX 等，无法 Resources.Load 按路径加载）
        // 挂进 Resources/Data/StreamingExtraRefs.prefab；运行时 StreamingGroupPreloader 加载该预制体后
        // 调 AutoStreaming.PreDownloadAsAssetAsync 预下载，避免首次进战斗/界面时还是占位图。
        static void BuildStreamingExtraRefsPrefab(List<string> texPaths)
        {
            const string prefabPath = "Assets/Resources/Data/StreamingExtraRefs.prefab";
            var root = new GameObject("StreamingExtraRefs");
            int spriteCount = 0, rawCount = 0, miss = 0;
            try
            {
                for (int i = 0; i < texPaths.Count; i++)
                {
                    string p = texPaths[i];
                    var sp = AssetDatabase.LoadAssetAtPath<Sprite>(p);
                    if (sp != null)
                    {
                        var c = new GameObject("s", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
                        c.transform.SetParent(root.transform, false);
                        c.GetComponent<UnityEngine.UI.Image>().raycastTarget = false;
                        c.GetComponent<UnityEngine.UI.Image>().sprite = sp;
                        spriteCount++;
                        continue;
                    }
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                    if (tex != null)
                    {
                        var c = new GameObject("t", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.RawImage));
                        c.transform.SetParent(root.transform, false);
                        c.GetComponent<UnityEngine.UI.RawImage>().raycastTarget = false;
                        c.GetComponent<UnityEngine.UI.RawImage>().texture = tex;
                        rawCount++;
                        continue;
                    }
                    miss++;
                    Log("StreamingExtraRefs 无法加载资源: " + p);
                }
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            AssetDatabase.SaveAssets();
            Log("StreamingExtraRefs -> " + prefabPath + " sprite=" + spriteCount + " tex=" + rawCount + " miss=" + miss);
        }

        // ================= 13: 构建微信包 + 上传首包资源（等价面板「生成并转换」）=================
        [MenuItem("Tools/分包测试/13_构建并上传首包")]
        public static void BuildAndUploadFirstBundle()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var t = FindType("WeChatWASM.WXConvertCore");
                if (t == null) { Log("WXConvertCore NOT FOUND"); return; }
                var mi = t.GetMethod("DoExport", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (mi == null) { Log("WXConvertCore.DoExport NOT FOUND"); return; }
                Log("DoExport(true) start (BuildAndUpload)");
                var r = mi.Invoke(null, new object[] { true });
                Log("DoExport(true) end: " + r + " in " + sw.ElapsedMilliseconds + "ms");

                var fbp = t.GetField("FirstBundlePath", BindingFlags.Public | BindingFlags.Static);
                string first = fbp != null ? Convert.ToString(fbp.GetValue(null)) : "";
                Log("FirstBundlePath=" + first);

                var ig = FindType("Unity.InstantGame.IGBuildPipeline");
                if (ig == null) { Log("IGBuildPipeline NOT FOUND"); return; }
                var up = ig.GetMethod("UploadWeChatDataFile", BindingFlags.Public | BindingFlags.Static);
                if (up == null) { Log("UploadWeChatDataFile NOT FOUND"); return; }
                var ok = up.Invoke(null, new object[] { first });
                Log("UploadWeChatDataFile -> " + ok + " in " + sw.ElapsedMilliseconds + "ms");
            }
            catch (Exception e) { Log("BuildAndUploadFirstBundle err: " + (e.InnerException ?? e) + " in " + sw.ElapsedMilliseconds + "ms"); }
        }

        // ================= 10: 构建微信包 =================
        [MenuItem("Tools/分包测试/10_构建微信包")]
        public static void BuildWeChatPackage()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var t = FindType("WeChatWASM.WXConvertCore");
                if (t == null) { Log("WXConvertCore NOT FOUND"); return; }
                var mi = t.GetMethod("DoExport", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (mi == null) { Log("WXConvertCore.DoExport NOT FOUND"); return; }
                Log("DoExport(true) start");
                mi.Invoke(null, new object[] { true });
                Log("DoExport(true) end in " + sw.ElapsedMilliseconds + "ms");
            }
            catch (Exception e) { Log("BuildWeChatPackage err: " + (e.InnerException ?? e) + " in " + sw.ElapsedMilliseconds + "ms"); }
        }
    }
}
