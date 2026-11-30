using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// 前期难度分层条件表（cypz_abilityTier.csv）的一行。
/// 字段与策划表一一对应：LID / GST / DST / Wrong / Fail / Item。
/// 表结构为双表头：第 1 行中文说明、第 2 行英文变量名，第 3 行起是数据。
/// </summary>
public class AbilityTierRule
{
    /// <summary>关卡 ID（1-5）</summary>
    public int LID;

    /// <summary>高手通关时长区间，形如 "(30,40]"（注意可能是全角括号）</summary>
    public string GST;

    /// <summary>大师通关时长区间，形如 "(0,30]"</summary>
    public string DST;

    /// <summary>答题错误次数上限（≤ 该值才算满足）</summary>
    public int Wrong;

    /// <summary>失败次数上限</summary>
    public int Fail;

    /// <summary>使用道具个数上限</summary>
    public int Item;

    public override string ToString()
    {
        return $"LID={LID} GST={GST} DST={DST} Wrong={Wrong} Fail={Fail} Item={Item}";
    }
}

/// <summary>
/// 区间字符串解析工具。
///
/// ★ 为什么需要它：策划给的表里 括号全角/半角混用
///   （GST 第 1/2/5 行是全角「（」，第 3/4 行是半角「(」；DST 5 行全是全角），
///   直接 float.TryParse("（0") 会失败 → 区间永远判不中 → 静默不打标，且不报任何错。
///
/// ★ 语义：左开右闭 (lo, hi]，与表里 "(0,30]" 的写法一致。
///   因此恰好 30.00 秒归大师档（(0,30] 含 30，(30,40] 不含 30）。
/// </summary>
public static class AbilityRangeUtil
{
    /// <summary>全角标点 / 空白归一</summary>
    public static string Normalize(string range)
    {
        if (string.IsNullOrEmpty(range)) return string.Empty;
        return range
            .Replace('（', '(')
            .Replace('）', ')')
            .Replace('，', ',')
            .Replace(" ", string.Empty)
            .Trim();
    }

    /// <summary>把 "(30,40]" 拆成 lo=30, hi=40。失败返回 false。</summary>
    public static bool TryParse(string range, out float lo, out float hi)
    {
        lo = 0f;
        hi = 0f;

        string s = Normalize(range).Trim('(', ')', '[', ']');
        if (string.IsNullOrEmpty(s)) return false;

        string[] parts = s.Split(',');
        if (parts.Length != 2) return false;

        // ★ InvariantCulture：部分语言环境下小数点是逗号，用当前区域设置会把 12.5 解析成 125 或 0
        if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out lo)) return false;
        if (!float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out hi)) return false;

        return hi >= lo;
    }

    /// <summary>左开右闭区间判定：lo &lt; t &lt;= hi</summary>
    public static bool InRange(string range, float t)
    {
        if (!TryParse(range, out float lo, out float hi)) return false;
        return t > lo && t <= hi;
    }
}
