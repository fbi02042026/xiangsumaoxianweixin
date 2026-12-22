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
    }
}
