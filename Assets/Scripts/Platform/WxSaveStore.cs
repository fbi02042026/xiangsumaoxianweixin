using System;
using System.IO;
using UnityEngine;
#if UNITY_WECHATMINIGAME && !UNITY_EDITOR
using WeChatWASM;
#endif

/// <summary>
/// 微信小游戏存档持久层（2027-01-01 P0 修复，问题清单③⑤根因落点）。
///
/// <para>【根因】wx 小游戏下 Unity 的 <c>Application.persistentDataPath</c> 解析到
/// <c>/idbfs/&lt;hash&gt;</c>（Emscripten IDBFS 挂载点，本质 MEMFS 内存盘）；
/// 而 framework.js 的 <c>_JS_FileSystem_Sync()</c> 在 <c>Module.IsWxGame</c> 为真时直接 return，
/// IDBFS → IndexedDB 的落盘同步被彻底关闭（已实测：本地预览的 IndexedDB 里只有
/// <c>__GAME_FILE_CACHE</c> 的 AB 缓存，没有任何 player.dat / FILE_DATA 条目）。
/// 于是 <c>File.WriteAllBytes(player.dat)</c> 写的存档只活在页面内存里，
/// <b>刷新/杀进程即全部丢失</b> —— 表现为「每次冷启动引导/天赋/主线整体回滚」。</para>
///
/// <para>【方案】主档/备份载荷经 Base64 分块写入 <c>wx.setStorageSync</c> 持久存储
/// （键上限 1MB，这里每块 ≤20 万字符）。读写统一走 <c>WeChatWASM.WXBase.Storage*Sync</c>
/// 官方同步桥（storage.js：写为异步串行队列落 wx 存储、读优先内存缓存）。
/// 双槽 A/B 交替提交：<b>先写非活跃槽、成功后翻转换头</b>（head 是提交标记）——
/// 被替换下来的旧版天然就是备份，语义与文件版「备份=上一次的主档」对齐；
/// 中途断电只可能丢「最新一次尚未提交」的写入，主档/备份不会同烂。</para>
///
/// <para>Editor / 非微信平台本类不编译生效（Available=false），SaveSystem 照旧走 System.IO。</para>
/// </summary>
public static class WxSaveStore
{
    /// <summary>每块最大字符数。wx 存储单键上限 1MB，留足余量。</summary>
    const int ChunkChars = 200_000;

    /// <summary>单槽最大块数（≥16 = 载荷 ≤ 3.2MB Base64 ≈ 2.4MB JSON），超出直接报错拒写。</summary>
    const int MaxChunks = 16;

    const string HeadKey = "xsmx_save_head";
    const string SlotAPrefix = "xsmx_slot_a_";
    const string SlotBPrefix = "xsmx_slot_b_";
    const string CorruptKey = "xsmx_save_corrupt";

    /// <summary>换头格式："v1|&lt;槽位A/B&gt;|&lt;载荷总长&gt;|&lt;块数&gt;"。</summary>
    const string HeadVersion = "v1";

#if UNITY_WECHATMINIGAME && !UNITY_EDITOR

    /// <summary>本会话活跃槽（Load 时按换头同步；Save 写入时翻转）。</summary>
    static char _activeSlot = 'A';

    public static bool Available => true;

    static string HeadValue => WXBase.StorageGetStringSync(HeadKey, "");

    public static bool HeadExists() => !string.IsNullOrEmpty(HeadValue);

    static bool ParseHead(string head, out char slot, out int chunks)
    {
        slot = 'A';
        chunks = -1;
        if (string.IsNullOrEmpty(head)) return false;
        var parts = head.Split('|');
        if (parts.Length < 4 || parts[0] != HeadVersion) return false;
        if (!int.TryParse(parts[3], out chunks) || chunks < 0 || chunks > MaxChunks) return false;
        slot = parts[1] == "B" ? 'B' : 'A';
        return true;
    }

    static string SlotPrefix(char slot) => slot == 'B' ? SlotBPrefix : SlotAPrefix;

    static string ReadSlot(char slot, int chunks)
    {
        if (chunks <= 0) return null;
        var sb = new System.Text.StringBuilder(chunks * ChunkChars);
        for (int i = 0; i < chunks; i++)
        {
            string part = WXBase.StorageGetStringSync(SlotPrefix(slot) + i, "");
            if (string.IsNullOrEmpty(part)) return null;   // 缺块 = 损坏，整体作废走备份
            sb.Append(part);
        }
        return sb.ToString();
    }

    static void WriteSlot(char slot, string payloadB64)
    {
        int chunks = (payloadB64.Length + ChunkChars - 1) / ChunkChars;
        if (chunks > MaxChunks)
            throw new IOException($"wx 存档载荷过大：{payloadB64.Length} 字符需 {chunks} 块（上限 {MaxChunks} 块）");
        for (int i = 0; i < chunks; i++)
        {
            int start = i * ChunkChars;
            int len = Math.Min(ChunkChars, payloadB64.Length - start);
            WXBase.StorageSetStringSync(SlotPrefix(slot) + i, payloadB64.Substring(start, len));
        }
        // 上一版更长时残留的旧块清掉，避免读侧按新块数读到拼接错位的数据
        ClearSlotTail(slot, chunks);
    }

    static void ClearSlotTail(char slot, int fromChunk)
    {
        for (int i = fromChunk; i < MaxChunks; i++)
        {
            string key = SlotPrefix(slot) + i;
            if (WXBase.StorageHasKeySync(key))
                WXBase.StorageDeleteKeySync(key);
        }
    }

    /// <summary>读主档（Base64 载荷）。null = 无档 / 换头损坏 / 块缺失。</summary>
    public static string ReadMain()
    {
        if (!ParseHead(HeadValue, out char slot, out int chunks))
            return null;
        _activeSlot = slot;
        return ReadSlot(slot, chunks);
    }

    /// <summary>读备份（= 被当前主档替换下来的上一版，位于另一槽）。</summary>
    public static string ReadBackup()
    {
        if (!ParseHead(HeadValue, out char slot, out int chunks))
            return null;
        return ReadSlot(slot == 'A' ? 'B' : 'A', chunks);
    }

    /// <summary>
    /// 写入新主档：先写非活跃槽、成功后翻转换头（提交标记最后落）。
    /// 备份 = 被替换下来的上一版；若主档槽刚被判定损坏，下次写入会把坏槽一并覆写自愈。
    /// </summary>
    public static void WriteMain(string payloadB64)
    {
        if (string.IsNullOrEmpty(payloadB64))
            throw new IOException("wx 存档载荷为空，拒绝写入");
        char next = _activeSlot == 'A' ? 'B' : 'A';
        WriteSlot(next, payloadB64);
        int chunks = (payloadB64.Length + ChunkChars - 1) / ChunkChars;
        _activeSlot = next;
        // 换头是提交标记：写在块之后（storage.js 是串行队列，天然保证顺序）
        WXBase.StorageSetStringSync(HeadKey,
            HeadVersion + "|" + next + "|" + payloadB64.Length + "|" + chunks);
    }

    /// <summary>
    /// 坏档留证 + 清键重建（wx 存储没有文件改名，无法像 PreserveCorruptSaves 那样挪走原件）：
    /// 载荷快照（Base64 或明文 JSON 均可）截断后塞进 CorruptKey 留证，再清换头与双槽。
    /// </summary>
    public static void StashCorruptAndReset(string reason, string payloadSnapshot)
    {
        Debug.LogError($"[SaveSystem][wx] 存档损坏（{reason}）：主档/备份键都解析不了，重建新档（载荷已尽力留证到 {CorruptKey}）");
        try
        {
            if (!string.IsNullOrEmpty(payloadSnapshot))
                WXBase.StorageSetStringSync(CorruptKey,
                    payloadSnapshot.Length <= ChunkChars ? payloadSnapshot : payloadSnapshot.Substring(0, ChunkChars));
            else
                WXBase.StorageSetStringSync(CorruptKey, "<载荷不可恢复 " + reason + ">");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[SaveSystem][wx] 坏档留证失败（不阻断重建）：" + e.Message);
        }
        WXBase.StorageDeleteKeySync(HeadKey);
        ClearSlot('A');
        ClearSlot('B');
    }

    static void ClearSlot(char slot)
    {
        for (int i = 0; i < MaxChunks; i++)
        {
            string key = SlotPrefix(slot) + i;
            if (WXBase.StorageHasKeySync(key))
                WXBase.StorageDeleteKeySync(key);
        }
    }

    /// <summary>清档：删除换头、双槽、留证键（设置页清档 / 版本清档用）。</summary>
    public static void DeleteAll()
    {
        WXBase.StorageDeleteKeySync(HeadKey);
        ClearSlot('A');
        ClearSlot('B');
        if (WXBase.StorageHasKeySync(CorruptKey))
            WXBase.StorageDeleteKeySync(CorruptKey);
        Debug.Log("[SaveSystem][wx] 已清除 wx 持久存储中的存档键（head/双槽/留证）");
    }

#else

    /// <summary>Editor / 非微信平台：不生效（SaveSystem 走 System.IO 文件通道），空实现保编译。</summary>
    public static bool Available => false;

    public static string ReadMain() => null;
    public static string ReadBackup() => null;
    public static bool HeadExists() => false;
    public static void WriteMain(string payloadB64)
        => Debug.LogError("[SaveSystem][wx] WxSaveStore 在非微信平台不可用（Available=false）却收到写入请求");
    public static void StashCorruptAndReset(string reason, string payloadB64) { }
    public static void DeleteAll() { }

#endif
}
