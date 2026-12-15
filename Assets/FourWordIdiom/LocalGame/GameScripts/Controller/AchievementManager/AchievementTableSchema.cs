using System.Collections.Generic;

/// <summary>
/// 成就配置表的「行号口径」（必须与 <see cref="AchieveType"/> 一致）。
///
/// 策划表存在两种导出口径，代码必须都吃得下：
///   ① 逐行 ID：每行一个唯一的「成就类型ID」（1..N，旧表 1..15）。
///   ② 组 ID + 三档：同一个「成就类型ID」出现 3 行（类型 1..7，各 3 档，对应需求截图里
///      「成就类型ID 6 = 锦鲤破浪 / 7 = 锦鲤跃门，三档配置条件 X」）。
///
/// 但存档里的 <c>achieveTypeId</c> 必须是**唯一行号**，且三档连号——
/// <c>AchieveSaveData.UpdateAchieveItemData</c> 用 <c>(int)type .. +2</c> 推档、<c>ClaimAchieveItemData</c> 按行领奖。
/// 所以组 ID 口径要换算成 <c>(组ID-1)*3 + 档位序号</c>：组 1..5 → 1..15（与旧表逐行 ID 完全重合），
/// 组 6 → 16/17/18（锦鲤竞速）、组 7 → 19/20/21（锦鲤跃门）。
/// </summary>
public static class AchievementTableSchema
{
    /// <summary>组 ID 口径下，每个成就类型固定 3 档</summary>
    public const int TiersPerType = 3;

    /// <summary>
    /// 判定口径：同一类型 ID 出现多次 = 「组 ID + 三档」；全部唯一 = 「逐行 ID」。
    /// 空列表按逐行 ID 处理。
    /// </summary>
    public static bool IsGroupIdSchema(IList<int> rawIds)
    {
        if (rawIds == null || rawIds.Count == 0) return false;

        HashSet<int> seen = new HashSet<int>();
        for (int i = 0; i < rawIds.Count; i++)
        {
            if (!seen.Add(rawIds[i])) return true;
        }
        return false;
    }

    /// <summary>组 ID + 档位序号（0 起）→ 唯一行号（组 1 档 0 = 1；组 6 档 0 = 16）</summary>
    public static int ResolveRowId(int typeId, int tierIndex)
    {
        return (typeId - 1) * TiersPerType + tierIndex + 1;
    }
}
