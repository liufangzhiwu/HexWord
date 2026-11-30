using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 商店管理器 - 特殊节日&周末配置部分类。
/// 职责：加载"HolidayWeekend特殊节日&周末匹配表"，判断当天是否为节日/周末，
///      计算活动礼包限时时间（连续节日/周末日期取截至时间）。
/// 注意：预设时间表最晚日期距打包不足2个月时，需提醒更新周末/节日表。
/// </summary>
public partial class ShopManager : MonoBehaviour
{
    /// <summary>节日/周末表：日期(yyyy-MM-dd) → 节日名/周末</summary>
    private Dictionary<string, string> _holidayWeekendTable = new Dictionary<string, string>();

    /// <summary>
    /// 节日/周末表的「固定文案标签」列（可选）：日期 → 活动礼包标签文案。
    /// 策划在表里配了就用它当礼包状态标签（如「国庆狂欢」），没配则按 节日特惠 / 周末特惠 兜底。
    /// </summary>
    private Dictionary<string, string> _holidayFixedTagTable = new Dictionary<string, string>();

    /// <summary>
    /// 加载节日/周末表（HolidayWeekend特殊节日&周末匹配表 202×20）。
    /// 列：日期 | 节日/周末。配置放本地（Bundle），表内最晚日期距当前不足 2 个月时告警提醒更新。
    /// </summary>
    private void LoadHolidayWeekendTable()
    {
        TextAsset hw = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "holiday_weekend");
        if (hw != null)
            ParseHolidayWeekendTable(hw.text);

        // 需求：预设时间表最晚日期距打包不足2个月要代码备注提醒更新周末/节日表
        DateTime latest = DateTime.MinValue;
        foreach (var kv in _holidayWeekendTable)
        {
            DateTime d;
            if (DateTime.TryParse(kv.Key, out d) && d > latest)
                latest = d;
        }
        if (latest != DateTime.MinValue && latest.Subtract(DateTime.Now).TotalDays < 60)
        {
            Debug.LogWarning($"[ShopManager] 节日/周末预设表最晚日期 {latest:yyyy-MM-dd} 距当前不足2个月，请更新HolidayWeekend特殊节日&周末匹配表（当前 {DateTime.Now:yyyy-MM-dd}）");
        }
    }

    private void ParseHolidayWeekendTable(string data)
    {
        _holidayWeekendTable.Clear();
        _holidayFixedTagTable.Clear();
        var records = SplitCsvLines(data);

        // 表头列位：默认「日期 | 活动标签」，若表头能识别出「固定文案标签」列则一并读取
        int dateCol = 0;
        int labelCol = 1;
        int fixedTagCol = -1;

        for (int i = 0; i < Math.Min(records.Count, 3); i++)
        {
            var header = records[i];
            for (int j = 0; j < header.Count; j++)
            {
                string h = (header[j] ?? "").Trim();
                if (string.IsNullOrEmpty(h)) continue;
                if (h == "日期" || h == "Date") dateCol = j;
                else if (h == "活动标签" || h == "Label") labelCol = j;
                else if (h == "固定文案标签" || h == "活动文案标签" || h == "标签文案" || h == "TagLabel") fixedTagCol = j;
            }
        }

        for (int i = 0; i < records.Count; i++)
        {
            var f = records[i];
            if (f.Count < 2) continue;
            string dateStr = GetField(f, dateCol);
            string label = GetField(f, labelCol);
            if (dateStr == "日期" || dateStr == "Date" || string.IsNullOrEmpty(dateStr)) continue;
            DateTime date;
            if (DateTime.TryParse(dateStr, out date) && !string.IsNullOrEmpty(label))
            {
                string key = date.ToString("yyyy-MM-dd");
                _holidayWeekendTable[key] = label;

                if (fixedTagCol >= 0)
                {
                    string fixedTag = GetField(f, fixedTagCol);
                    if (!string.IsNullOrEmpty(fixedTag))
                        _holidayFixedTagTable[key] = fixedTag;
                }
            }
        }
    }

    /// <summary>
    /// 今天是否为节日或周末（需求：节日/周末权重、商店入口角标、破冰/复购判断均命中）
    /// 优先级：预设表（节日）＞自然周末。
    /// </summary>
    private bool IsHolidayOrWeekend()
    {
        string today = DateTime.Now.ToString("yyyy-MM-dd");

        // ★ 特惠礼包限购判定会高频调用本方法（每个候选礼包 / 每张卡片 / 每次权重计算），
        //   按天缓存一次，避免反复做日期字符串格式化 + 字典查找。
        if (_holidayOrWeekendCachedDate == today)
            return _holidayOrWeekendCached;

        bool result = _holidayWeekendTable.ContainsKey(today)
                      || DateTime.Now.DayOfWeek == DayOfWeek.Saturday
                      || DateTime.Now.DayOfWeek == DayOfWeek.Sunday;

        _holidayOrWeekendCachedDate = today;
        _holidayOrWeekendCached = result;
        return result;
    }

    /// <summary>IsHolidayOrWeekend 的按天缓存。</summary>
    private string _holidayOrWeekendCachedDate;
    private bool _holidayOrWeekendCached;

    /// <summary>
    /// 二十四节气名。表里会把节气也写进「活动标签」（如 2026-11-07 立冬），
    /// 但节气不是购物节日，落在周末时角标应显示「周末 X 折」而不是「节日 X 折」（bug45）。
    /// </summary>
    private static readonly HashSet<string> SolarTerms = new HashSet<string>
    {
        "立春", "雨水", "惊蛰", "春分", "清明", "谷雨",
        "立夏", "小满", "芒种", "夏至", "小暑", "大暑",
        "立秋", "处暑", "白露", "秋分", "寒露", "霜降",
        "立冬", "小雪", "大雪", "冬至", "小寒", "大寒",
    };

    private static bool IsSolarTerm(string label)
    {
        return !string.IsNullOrEmpty(label) && SolarTerms.Contains(label);
    }

    /// <summary>
    /// 获取今天的节日/周末标签："周末"、"中秋节"、"国庆节"等；非节日周末返回空串。
    /// 优先级：法定/传统节日 ＞ 自然周末 ＞ 节气（节气落在周末时按周末算）。
    /// </summary>
    private string GetTodayHolidayLabel()
    {
        DateTime now = DateTime.Now;
        string today = now.ToString("yyyy-MM-dd");
        bool isWeekend = now.DayOfWeek == DayOfWeek.Saturday || now.DayOfWeek == DayOfWeek.Sunday;

        string label;
        if (_holidayWeekendTable.TryGetValue(today, out label))
        {
            // ★ bug45：2026-11-07 是周六，表里写着「立冬」→ 角标原本显示「节日 5 折」。
            //   节气不是节日，周末当天应按自然周末走标签。
            if (!(isWeekend && IsSolarTerm(label)))
                return label;
        }

        if (isWeekend)
            return "周末";

        return "";
    }

    /// <summary>
    /// 计算当前节日/周末的截至时间（活动礼包限时 = 本次节日/周末结束时间 - 当前时间）。
    /// 基于预设表连续日期段计算：从今天起连续命中节日/周末的最后一天 23:59:59。
    /// </summary>
    private DateTime GetCurrentHolidayEndTime()
    {
        DateTime now = DateTime.Now;
        DateTime end = now.Date.AddDays(1).AddSeconds(-1); // 兜底：今天结束

        // 从明天起连续检查（今天已命中）
        DateTime cursor = now.Date.AddDays(1);
        int guard = 0;
        while (guard++ < 30)
        {
            string key = cursor.ToString("yyyy-MM-dd");
            bool inTable = _holidayWeekendTable.ContainsKey(key);
            bool isWeekend = cursor.DayOfWeek == DayOfWeek.Saturday || cursor.DayOfWeek == DayOfWeek.Sunday;
            if (!inTable && !isWeekend) break;
            end = cursor.AddDays(1).AddSeconds(-1);
            cursor = cursor.AddDays(1);
        }
        return end;
    }

    // ======================= 活动礼包（特惠礼包）展示 =======================

    /// <summary>特惠礼包命名用的标识 key（shop 表 nameKey 列；文本形如「{0}特惠礼包」，{0}=节日名/周末）</summary>
    public const string SpecialOfferNameKey = "SpecialOffer";

    /// <summary>既非节日也非周末时的特惠礼包名称（特惠礼包A/B 均显示此名）。</summary>
    public const string SpecialOfferPlainName = "特惠礼包";

    /// <summary>当前活动段的名称：节日名（如「国庆节」）／「周末」；非节日周末返回空串。</summary>
    public string GetCurrentHolidayName()
    {
        return GetTodayHolidayLabel();
    }

    /// <summary>
    /// 是否为「特惠礼包A/B」这两个动态命名礼包。
    /// shop 表里它们的 nameKey 都是 SpecialOffer，商品名ID 为 SpecialPackageA/B。
    /// </summary>
    public bool IsSpecialOfferPack(ShopDataItem item)
    {
        if (item == null) return false;
        if (item.nameKey == SpecialOfferNameKey) return true;
        return item.produceNameId == ProductSpecialPackageA || item.produceNameId == ProductSpecialPackageB;
    }

    /// <summary>
    /// 特惠礼包A/B 的显示名（按当天日期动态变化，不再带 A/B 后缀）：
    ///   节日 → 「{节日名}特惠礼包」，如「国庆节特惠礼包」「中秋节特惠礼包」；
    ///   周末 → 「周末特惠礼包」；
    ///   其他（工作日、仅节气等）→ 「特惠礼包」。
    /// </summary>
    public string GetSpecialOfferDisplayName()
    {
        string label = GetTodayHolidayLabel();

        // 节气不是购物节日（bug45 同理），工作日节气也按「其他情况」处理
        if (string.IsNullOrEmpty(label) || IsSolarTerm(label))
            return SpecialOfferPlainName;

        return label + SpecialOfferPlainName;
    }

    /// <summary>节日/周末表里当前活动段配置的固定文案标签（没配返回空串）。</summary>
    public string GetCurrentHolidayFixedTag()
    {
        string tag;
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (_holidayFixedTagTable.TryGetValue(today, out tag) && !string.IsNullOrEmpty(tag))
            return tag;
        return "";
    }

    /// <summary>
    /// 该礼包当前是否仍是「活动礼包（特惠礼包）」：
    /// 决策胜出时打过 isActivityPack 标记，且本次节日/周末限时未结束、还没被买完。
    /// 限时一结束 / 售罄 → 立刻退回普通礼包（不再显示限时与特惠标签，也不再固定占推荐位）。
    /// </summary>
    public bool IsActivityPackActive(ShopDataItem item)
    {
        if (item == null) return false;

        ShopLimitData limit = GetLimitData(item);
        if (limit == null || !limit.isActivityPack) return false;

        DateTime end = limit.GetLimitEndTime();
        if (end == DateTime.MinValue || DateTime.Now >= end) return false;

        return !IsLimitedOut(item);
    }

    /// <summary>活动礼包限时截止时间（= 本次连续节日/周末结束时间）；非活动礼包返回 MinValue。</summary>
    public DateTime GetActivityPackEndTime(ShopDataItem item)
    {
        ShopLimitData limit = GetLimitData(item);
        return limit != null ? limit.GetLimitEndTime() : DateTime.MinValue;
    }

    /// <summary>
    /// 活动礼包的状态标签文案：
    ///   1. 礼包自己配了固定标签（shop 表 LabelZh）→ 优先用它；
    ///   2. 节日/周末表里配了「固定文案标签」→ 用它；
    ///   3. 兜底：「周末特惠」/「节日特惠」。
    /// 非活动礼包返回空串（不显示标签）。
    /// </summary>
    public string GetActivityPackTag(ShopDataItem item)
    {
        if (!IsActivityPackActive(item)) return "";

        if (!string.IsNullOrEmpty(item.labelZh)) return item.labelZh;

        string fixedTag = GetCurrentHolidayFixedTag();
        if (!string.IsNullOrEmpty(fixedTag)) return fixedTag;

        return GetTodayHolidayLabel() == "周末" ? "周末特惠" : "节日特惠";
    }

    /// <summary>
    /// 礼包展示名：
    ///  - 特惠礼包A/B → 按当天日期动态命名（节日：xx节特惠礼包 / 周末：周末特惠礼包 / 其他：特惠礼包）；
    ///  - 其他活动礼包 → 按本地化 key「SpecialOffer」（{0}特惠礼包）用当前节日名/「周末」填充；
    ///  - 普通礼包 → 本地化文本。
    /// </summary>
    public string GetPackDisplayName(ShopDataItem item)
    {
        if (item == null) return "";

        // ★ 特惠礼包A/B：名称只跟着日期走，与是否处于活动限时无关（其他情况也要显示「特惠礼包」）
        if (IsSpecialOfferPack(item))
            return GetSpecialOfferDisplayName();

        string raw = MultilingualManager.Instance != null
            ? MultilingualManager.Instance.GetString(item.name)
            : item.name;

        if (!IsActivityPackActive(item)) return raw;

        string label = GetCurrentHolidayName();
        if (string.IsNullOrEmpty(label)) return raw;

        if (!string.IsNullOrEmpty(raw) && raw.Contains("{0}"))
            return string.Format(raw, label);

        return raw;
    }

    // ======================= 特惠礼包：活动期内限购一次 =======================

    /// <summary>
    /// 特惠礼包（SpecialPackageA / SpecialPackageB）的活动期限购初始化。
    ///
    /// 需求：只有周末 / 节日的「限时特惠礼包」限购 1 次，购买后入口消失；
    ///       周一到周五也会推这两个礼包，但不带限时、**不限购**，所以限购次数不能写死在表里
    ///       （见 ShopManager.GetEffectiveLimited）。
    ///
    /// 本方法负责「每个活动期开始时把购买次数清零」：
    ///   - `ShopLimitData.limitEndTime` 记录的是「本期活动结束时间」；
    ///   - 进入活动期后第一次调用时它是上一期的值（或空）→ 与当前算出的结束时间不同 → 清零；
    ///   - 同一活动期内反复调用，算出的结束时间一致 → 不做任何事，买过就保持售罄；
    ///   - 工作日直接 return，避免把活动期内的购买状态误清。
    /// </summary>
    private void EnsureSpecialOfferLimitResetIfHolidayEnded()
    {
        if (AuditConfig.IsAuditOpen) return;
        if (!IsHolidayOrWeekend()) return;

        DateTime currentEnd = GetCurrentHolidayEndTime();
        if (currentEnd == DateTime.MinValue) return;

        bool resetDone = false;
        ResetSpecialOfferLimitIfNewPeriod(ProductSpecialPackageA, currentEnd, ref resetDone);
        ResetSpecialOfferLimitIfNewPeriod(ProductSpecialPackageB, currentEnd, ref resetDone);

        if (resetDone && GameDataManager.Instance != null)
        {
            // 进店/推推荐位的高频路径，用延迟合并提交，避免主线程 IO 尖峰
            GameDataManager.Instance.CommitGameDataDelayed();
        }
    }

    private void ResetSpecialOfferLimitIfNewPeriod(string nameId, DateTime currentEnd, ref bool resetDone)
    {
        ShopDataItem item = GetProduct(nameId);
        if (item == null) return;

        ShopLimitData limit = GetOrCreateLimitData(item);
        if (limit == null) return;

        DateTime recordedEnd = limit.GetLimitEndTime();
        // 记录的是本期结束时间 → 说明本期已初始化过，不能重复清零
        bool isNewPeriod = recordedEnd == DateTime.MinValue || recordedEnd != currentEnd;
        if (!isNewPeriod) return;

        if (limit.buyCount != 0)
        {
            Debug.Log($"[Shop] 特惠礼包 {nameId} 进入新活动期，限购次数 {limit.buyCount} → 0");
            limit.buyCount = 0;
            resetDone = true;
        }

        // 打上本次活动标记并记录本期结束时间：
        //   1) 本期再次调用不会重复重置；
        //   2) 结算页复购候选会把「活动礼包」排除掉（BuildRepurchaseCandidates 里的 IsActivityPack）。
        limit.isActivityPack = true;
        limit.SetLimitEndTime(currentEnd);
    }
}
//（注：内容由AI生成）
