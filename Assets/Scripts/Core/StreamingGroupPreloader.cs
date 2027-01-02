using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 流式资源组预下载（微信小游戏 AutoStreaming）—— 首包瘦身 T2d。
/// 首包只保留引导必需资源（Tools/SubpackageProbe/keep_first_pack.txt 的 [首包]），
/// 其余贴图/音频按 [组:xxx@N] 功能分组流式；每次进城镇 Loading 时按存档进度预下载「已解锁且本会话未加载」的组，
/// 新功能在解锁它的那一关打完回城 Loading 时加载（@N = 通关全局第 N 关；@0 = 首次回城即加载），
/// 避免剧情 / 主界面 / 软引导首次显示时还是占位图（模糊）。
/// 资源清单：Resources/Data/StreamingGroups.txt（SubpackageProbe 09_生成流式数据与占位 自动生成）。
/// 仅微信真机且 AutoStreaming 开启时生效；编辑器 / 其它平台直接跳过（本地资源本就是原图）。
/// </summary>
public static class StreamingGroupPreloader
{
    public const string ManifestResourcePath = "Data/StreamingGroups";
    /// <summary>非 Resources 流式贴图的引用挂载预制体（09 自动生成；没有非 Resources 流式资源时不存在）。</summary>
    public const string ExtraRefsResourcePath = "Data/StreamingExtraRefs";
    /// <summary>单组预下载超时：超时只报错放行，不卡死 Loading。</summary>
    const float GroupTimeoutSeconds = 90f;

    static readonly HashSet<string> LoadedGroups = new HashSet<string>();
    static List<Entry> _entries;
    static Dictionary<string, int> _unlockStages;
    static bool _manifestTried;
    static string _manifestError;
    static bool _extraRefsDone;

    sealed class Entry
    {
        public string group;
        public string type;
        public string path;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        LoadedGroups.Clear();
        _entries = null;
        _unlockStages = null;
        _manifestTried = false;
        _manifestError = null;
        _extraRefsDone = false;
    }

    public static bool IsGroupLoaded(string group) => LoadedGroups.Contains(group);

    /// <summary>
    /// 预下载清单里所有本会话尚未处理的分组（按清单顺序逐组进行，组间释放临时引用）。
    /// report(0~1 总进度, 当前分组名)。
    /// </summary>
    public static IEnumerator PreloadRemainingGroups(Action<float, string> report)
    {
        if (!CanRun())
        {
            report?.Invoke(1f, null);
            yield break;
        }

        EnsureManifest();
        if (_entries == null || _entries.Count == 0)
        {
            if (!string.IsNullOrEmpty(_manifestError))
                Debug.LogError("[StreamingPreload] " + _manifestError);
            yield return PreloadExtraRefsOnce();
            report?.Invoke(1f, null);
            yield break;
        }

        // 按存档进度只预下载「已解锁」的组：新功能在解锁它的那一关打完回城 Loading 时加载；
        // 未解锁组不记为已处理，等通关后下一次回城 Loading 再下。
        int cleared = ClearedGlobalStage();
        var order = new List<string>();
        var locked = new List<string>();
        var byGroup = new Dictionary<string, List<Entry>>();
        for (int i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            if (LoadedGroups.Contains(e.group)) continue;
            if (!IsGroupUnlocked(e.group, cleared))
            {
                if (!locked.Contains(e.group)) locked.Add(e.group);
                continue;
            }
            if (!byGroup.TryGetValue(e.group, out var list))
            {
                list = new List<Entry>();
                byGroup[e.group] = list;
                order.Add(e.group);
            }
            list.Add(e);
        }
        if (order.Count == 0)
        {
            if (locked.Count > 0)
                Debug.Log("[StreamingPreload] 已通关全局第 " + cleared + " 关，本次无可加载组（未解锁: " + string.Join(",", locked.ToArray()) + "）");
            yield return PreloadExtraRefsOnce();
            report?.Invoke(1f, null);
            yield break;
        }
        Debug.Log("[StreamingPreload] 已通关全局第 " + cleared + " 关，本次预下载组: " + string.Join(",", order.ToArray())
            + (locked.Count > 0 ? "；未解锁跳过: " + string.Join(",", locked.ToArray()) : ""));

        float total = order.Count;
        for (int gi = 0; gi < order.Count; gi++)
        {
            string group = order[gi];
            var list = byGroup[group];
            float g0 = gi / total;
            float span = 1f / total;
            report?.Invoke(g0, group);
            yield return PreloadOneGroup(group, list, p => report?.Invoke(g0 + span * Mathf.Clamp01(p), group));
            // 超时/失败也记为已处理，避免每次进城镇重复等同一组；错误已在上方 LogError。
            LoadedGroups.Add(group);
            // 【2027-01-02 R1 内存峰值】每组结束后立即卸载无引用贴图（原先是全部组跑完才卸一次，
            // 导致 431 条资源在 RAM 里全组叠加、峰值超阈 1100MB+）。已下载文件仍在 AutoStreaming 本地缓存，
            // 之后 Resources.Load 直接命中本地缓存换真图，不走网络；正在界面使用的资源有引用不会被卸。
            yield return null;   // 等 PreloadOneGroup 末尾的 Destroy(root) 本帧末真正执行完
            var groupUnload = Resources.UnloadUnusedAssets();
            if (groupUnload != null) yield return groupUnload;
        }

        // 非 Resources 流式贴图（章节战斗背景 / VFX 等）：无法按路径加载，走引用挂载预制体一起预下载。
        yield return PreloadExtraRefsOnce();

        // ExtraRefs 临时实例也已销毁（其内部 yield 过一帧）：再清一次无引用资源。
        var unload = Resources.UnloadUnusedAssets();
        if (unload != null) yield return unload;
        report?.Invoke(1f, null);
    }

    /// <summary>
    /// 预下载不在 Resources 下的流式贴图：加载 09 生成的引用挂载预制体 → PreDownloadAsAssetAsync → 等待完成 → 销毁。
    /// 预制体不存在（没有这类资源）时静默跳过。
    /// </summary>
    static IEnumerator PreloadExtraRefsOnce()
    {
        if (_extraRefsDone) yield break;
        _extraRefsDone = true;

        var prefab = Resources.Load<GameObject>(ExtraRefsResourcePath);
        if (prefab == null) yield break;

        GameObject inst = null;
        try { inst = UnityEngine.Object.Instantiate(prefab); }
        catch (Exception ex) { Debug.LogError("[StreamingPreload] group=额外资源(非Resources) 实例化异常: " + ex); }
        if (inst == null) yield break;

        AsyncOperation op = null;
        try { op = AutoStreaming.PreDownloadAsAssetAsync(inst); }
        catch (Exception ex) { Debug.LogError("[StreamingPreload] group=额外资源(非Resources) PreDownload 调用异常: " + ex); }

        float t = 0f;
        while (op != null && !op.isDone && t < GroupTimeoutSeconds)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }

        if (op == null)
            Debug.LogError("[StreamingPreload] group=额外资源(非Resources) PreDownloadAsAssetAsync 返回 null");
        else if (!op.isDone)
            Debug.LogError("[StreamingPreload] group=额外资源(非Resources) 预下载超时 " + GroupTimeoutSeconds + "s progress=" + op.progress.ToString("F2"));
        else
            Debug.Log("[StreamingPreload] group=额外资源(非Resources) 预下载完成 用时=" + t.ToString("F1") + "s");

        UnityEngine.Object.Destroy(inst);
        yield return null;   // 确保销毁在帧末生效，随后外层 UnloadUnusedAssets 才能回收引用
    }

    static bool CanRun()
    {
        if (Application.isEditor) return false;
        try { return AutoStreaming.autoStreaming; }
        catch { return false; }
    }

    static void EnsureManifest()
    {
        if (_manifestTried) return;
        _manifestTried = true;
        var ta = Resources.Load<TextAsset>(ManifestResourcePath);
        if (ta == null)
        {
            _manifestError = "缺少流式分组清单 Resources/" + ManifestResourcePath + ".txt，无法预下载剩余资源组（请先执行 09_生成流式数据与占位）";
            return;
        }
        var list = new List<Entry>();
        var unlock = new Dictionary<string, int>();
        string[] lines = ta.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0) continue;
            if (line[0] == '#')
            {
                // #unlock<TAB>group<TAB>N = 该组需通关全局第 N 关后回城 Loading 才预下载
                if (line.StartsWith("#unlock", StringComparison.Ordinal))
                {
                    string[] uc = line.Split('\t');
                    int st;
                    if (uc.Length >= 3 && int.TryParse(uc[2].Trim(), out st))
                        unlock[uc[1].Trim()] = st;
                }
                continue;
            }
            string[] cols = line.Split('\t');
            if (cols.Length < 3) continue;
            list.Add(new Entry { group = cols[0].Trim(), type = cols[1].Trim(), path = cols[2].Trim() });
        }
        _entries = list;
        _unlockStages = unlock;
    }

    /// <summary>该组解锁关号（0 = 首次回城即加载；清单没写按 0 处理）。</summary>
    static bool IsGroupUnlocked(string group, int clearedGlobalStage)
    {
        if (_unlockStages == null) return true;
        int need;
        if (!_unlockStages.TryGetValue(group, out need)) return true;
        return need <= 0 || clearedGlobalStage >= need;
    }

    /// <summary>存档里已通关的最大全局关号（1~80）；无存档返回 0。
    /// 与 FeatureUnlock 同源口径：普通难度 clearedStages 的 "章_章内节下标0"。</summary>
    static int ClearedGlobalStage()
    {
        SaveData data = null;
        try { data = SaveSystem.Instance != null ? SaveSystem.Instance.Data : null; }
        catch { data = null; }
        if (data == null) return 0;
        int max = 0;
        int acts = ActProgressionDefs.ActCount;
        for (int a = 1; a <= acts; a++)
        {
            int n = ActProgressionDefs.StageCountOf(a);
            for (int s = 0; s < n; s++)
            {
                if (!data.HasStageCleared(a, s)) continue;
                int g = ActProgressionDefs.GlobalStageNumber(a, s);
                if (g > max) max = g;
            }
        }
        return max;
    }

    static IEnumerator PreloadOneGroup(string group, List<Entry> list, Action<float> onProgress)
    {
        // 【2027-01-02 云测 R5 内存减负】单组不再一次性把 239 张全部 Resources.Load 挂在一个 root 上，
        // 拆成每批最多 BatchSize 张装载→提交 PreDownloadAsAssetAsync→销毁临时 root 并等一帧。
        // 预下载的组清单、完成时机（仍在 Loading 阶段全部下完）、总超时上限均不变，避免降频导致占位图模糊。
        const int BatchSize = 40;
        int loaded = 0;
        float totalT = 0f;
        bool timedOut = false;
        bool nullOpReported = false;

        for (int start = 0; start < list.Count; start += BatchSize)
        {
            if (totalT >= GroupTimeoutSeconds)
            {
                timedOut = true;
                break;
            }
            int end = Mathf.Min(start + BatchSize, list.Count);
            // 不挂 Canvas → Image/RawImage 不会渲染；AudioSource 不播放。
            var root = new GameObject("StreamingPreload_" + group + "_" + start);
            for (int i = start; i < end; i++)
            {
                var e = list[i];
                if (e.type == "audio")
                {
                    var clip = Resources.Load<AudioClip>(e.path);
                    if (clip != null)
                    {
                        var child = new GameObject("a");
                        child.transform.SetParent(root.transform, false);
                        var src = child.AddComponent<AudioSource>();
                        src.playOnAwake = false;
                        src.clip = clip;
                        loaded++;
                    }
                }
                else
                {
                    var sp = Resources.Load<Sprite>(e.path);
                    if (sp != null)
                    {
                        var child = new GameObject("s", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                        child.transform.SetParent(root.transform, false);
                        var img = child.GetComponent<Image>();
                        img.raycastTarget = false;
                        img.sprite = sp;
                        loaded++;
                    }
                    else
                    {
                        var tex = Resources.Load<Texture2D>(e.path);
                        if (tex != null)
                        {
                            var child = new GameObject("t", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
                            child.transform.SetParent(root.transform, false);
                            var raw = child.GetComponent<RawImage>();
                            raw.raycastTarget = false;
                            raw.texture = tex;
                            loaded++;
                        }
                    }
                }
            }
            onProgress?.Invoke(list.Count > 0 ? (end / (float)list.Count) * 0.1f : 0f);

            AsyncOperation op = null;
            try { op = AutoStreaming.PreDownloadAsAssetAsync(root); }
            catch (Exception ex) { Debug.LogError("[StreamingPreload] group=" + group + " PreDownload 调用异常: " + ex); }

            if (op == null && !nullOpReported)
            {
                nullOpReported = true;
                Debug.LogError("[StreamingPreload] group=" + group + " AutoStreaming.PreDownloadAsAssetAsync 返回 null");
            }

            float batchT = 0f;
            float remainBudget = Mathf.Max(1f, GroupTimeoutSeconds - totalT);
            while (op != null && !op.isDone && batchT < remainBudget)
            {
                float dt = Time.unscaledDeltaTime;
                batchT += dt;
                totalT += dt;
                float groupFrac = list.Count > 0 ? (start + (end - start) * Mathf.Clamp01(op.progress)) / (float)list.Count : 1f;
                onProgress?.Invoke(0.1f + 0.9f * groupFrac);
                yield return null;
            }

            UnityEngine.Object.Destroy(root);
            yield return null;   // 等临时 GameObject 本帧末真正销毁，单批驻留贴图降到 ≤BatchSize 张
            if (op != null && !op.isDone)
            {
                timedOut = true;
                break;
            }
        }

        if (loaded <= 0)
            Debug.LogError("[StreamingPreload] group=" + group + " 清单 " + list.Count + " 条但一条也没加载到，请核对 StreamingGroups.txt 路径");
        else if (timedOut)
            Debug.LogError("[StreamingPreload] group=" + group + " 预下载超时 " + GroupTimeoutSeconds + "s assets=" + loaded + "/" + list.Count);
        else
            Debug.Log("[StreamingPreload] group=" + group + " 预下载完成 assets=" + loaded + "/" + list.Count + " 用时=" + totalT.ToString("F1") + "s");

        onProgress?.Invoke(1f);
    }
}
