using System.Collections.Generic;

/// <summary>表 CSV 轻量解析（跳过 # 注释与空行）。</summary>
public static class GameTableCsv
{
    public static List<string[]> ParseRows(string raw)
    {
        var rows = new List<string[]>();
        if (string.IsNullOrEmpty(raw)) return rows;

        // 🔴 2026-12-03：UTF-8 BOM 必须在这里剥掉。带 BOM 的表首行会变成 "\uFEFF#..."，
        //    Trim() 不认 U+FEFF → 注释行当数据行解析（曾让新表开局刷一条"未知类型"错误日志）。
        if (raw.Length > 0 && raw[0] == '\uFEFF') raw = raw.Substring(1);

        string[] lines = raw.Split(new[] { '\r', '\n' }, System.StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;
            rows.Add(SplitCsvLine(line));
        }
        return rows;
    }

    /// <summary>单行 CSV → 列数组（引号内的逗号不切分）。全项目唯一实现，各表不许再自己 split。</summary>
    public static string[] SplitCsvLine(string line)
    {
        var cols = new List<string>();
        int start = 0;
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }
            if (c == ',' && !inQuotes)
            {
                cols.Add(line.Substring(start, i - start).Trim());
                start = i + 1;
            }
        }
        cols.Add(line.Substring(start).Trim());
        return cols.ToArray();
    }

    public static bool IsWildcard(string s) =>
        string.IsNullOrEmpty(s) || s == "*" || s == "-";

    public static bool TryInt(string s, out int v)
    {
        v = 0;
        if (IsWildcard(s)) return false;
        return int.TryParse(s.Trim(), out v);
    }

    public static bool TryFloat(string s, out float v)
    {
        v = 0f;
        if (IsWildcard(s)) return false;
        return float.TryParse(s.Trim(), out v);
    }

    /// <summary>按列下标取整；越界 / 通配 / 解析失败都返回 def（配表少写几列不会炸）。</summary>
    public static int TryInt(string[] row, int index, int def)
    {
        if (row == null || index < 0 || index >= row.Length) return def;
        return TryInt(row[index], out int v) ? v : def;
    }

    /// <summary>按列下标取浮点；越界 / 通配 / 解析失败都返回 def。</summary>
    public static float TryFloat(string[] row, int index, float def)
    {
        if (row == null || index < 0 || index >= row.Length) return def;
        return TryFloat(row[index], out float v) ? v : def;
    }

    /// <summary>按列下标取布尔；越界 / 通配 / 解析失败都返回 def。</summary>
    public static bool TryBool(string[] row, int index, bool def)
    {
        if (row == null || index < 0 || index >= row.Length) return def;
        return TryBool(row[index], out bool v) ? v : def;
    }

    public static bool TryBool(string s, out bool v)
    {
        v = false;
        if (IsWildcard(s)) return false;
        s = s.Trim().ToLowerInvariant();
        if (s == "1" || s == "true" || s == "yes") { v = true; return true; }
        if (s == "0" || s == "false" || s == "no") { v = false; return true; }
        return false;
    }
}
