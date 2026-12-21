using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// 用户分层配置（来源：商店表"用户分层付费设计20260906（禅意之境）/（成语消消闯关）"）
/// 相关字段：用户标记 AdTracking（开关_活跃天数）与 AdTrackingStimulate（S_G）、
///          AdFailed（S_F_T_A_B_C 广告失败策略）、BrokenIce（破碎冰块动态视频点 S_P）、
///          InterAdsGroup（插屏分组）、特惠礼包主动弹出（开/关，第11列）。
/// </summary>
[Serializable]
public class ShopLayerConfig
{
    public string userLayer = "";   // 当前用户分层（初始为空，第一次 GetCurrentUserLayer 时被填充）
    public string adFailed = "1_1_60_4_-1_3";   // 广告失败策略 S_F_T_A_B_C
    public string brokenIce = "1_1";      // 破碎冰块动态视频点（开关_触发概率 S_P，与破冰礼包无关）
    public string interAdsGroup = "0";    // 插屏分组（插屏>3 次数判断用）
    public string adTrackingStimulate = "0_0"; // 广告追踪刺激 S_G（活跃天数/金币数）
    public bool allowSpecialPopup = true; // 特惠礼包主动弹出（开/关）
}

/// <summary>
/// 广告失败策略参数（解析自 S_F_T_A_B_C）：
///   S = 开关（1 开 / 0 关）——关闭时全部"假广告失败弹窗"逻辑停用，正常请求广告；
///   F = 每天分享次数限制；
///   T = 限制时间（秒）——任意一次弹"广告失败弹窗"后，T 秒内点任意视频点都直接弹该弹窗；
///       T 结束后恢复正常请求广告（假失败每个入口只弹 1 次，不占用视频点次数）；
///   A = 当前关卡灯泡道具视频按钮，看完 A 次广告后，弹假的广告获取失败弹窗（引导付费）；-1 表示不干预；
///   B = 当前关卡复活道具视频按钮，看完 B 次广告后，弹假的广告获取失败弹窗（引导付费）；-1 表示不干预；
///   C = 商店金币视频按钮，看完 C 次广告后，弹假的广告获取失败弹窗（引导付费）；-1 表示不干预。
/// 注：
///   ★ A / B / C 是"广告观看次数"阈值，**不是**视频按钮的使用上限。上限在
///     cypz_Mechanics 表的 PropVideoTimes（格式 A_B_C，如 5_3_5），见 GetToolVideoTotalLimit。
///   - A / B 的"已看完次数"按"当前关卡"统计（进入关卡时由 SyncToolVideoLevel 按关卡标识刷新）；
///   - 视频点已用次数：灯泡按"关卡"统计（换关清零），复活 / 商店金币按"自然日"统计（跨天清零）；
///   - C 与 F 的计数按"自然日"统计；
///   - 所有计数持久化在 UserData.adLimit，关闭游戏后仍继承；
///   - T 冷却跨所有视频入口共享（灯泡/复活/商店金币视频），同样持久化。
/// </summary>
public struct AdFailedParams
{
    public bool enabled;                 // S：总开关（1 开 / 0 关）
    public int shareDailyLimit;          // F：每天分享次数上限
    public float tipFailCooldown;        // T：广告失败弹窗冷却（秒）
    public int bulbVideoPerLevel;        // A：灯泡看完 A 次广告后开始弹假失败（-1 不干预）
    public int reviveVideoPerLevel;      // B：复活看完 B 次广告后开始弹假失败（-1 不干预）
    public int shopGoldVideoLimit;       // C：商店金币看完 C 次广告后开始弹假失败（-1 不干预）
    public bool isCooldown;              // 运行状态：当前是否处于 T 秒冷却内
}

/// <summary>
/// 商店管理器 - 用户分层设计部分类。
/// 职责：用户分层配置加载与查询、广告获取失败策略（提示道具视频/金币视频/分享）、
///      破冰礼包策略、复购/升层策略。分层与分层跳转（L层升级）由外部分层模块驱动。
///
/// 分层依据（需求《用户标记及分层策略规则》）：
///   1. 广告追踪权限状态（PushMessageReceiver.OnOAIDClosedSignal 回调写入 UserData.adTrackingEnabled）；
///   2. 活跃周期天数 N（调试宏 Unity_ShowLog 下用首次登录起算的 lifeDays，
///      正式包 Unity_Release 下用累加型 UserData.activeDayCnt，详见 GetActiveDayCount）；
///   3. 付费状态（UserData.TotalPayTimes > 0）+ 单次付费最大金额 A + 付费累积次数。
///
/// ★ IAA 层（未付费）分 6 层：
///   ┌──────────────┬──────────────┬───────────────────┐
///   │ 广告追踪权限 │ 活跃天数 N   │ 分层              │
///   ├──────────────┼──────────────┼───────────────────┤
///   │ 未通过       │ N <= 3       │ IAA00（默认）     │
///   │ 通过         │ N <= 3       │ IAA10             │
///   │ 未通过       │ 3 < N < 14   │ IAA01             │
///   │ 通过         │ 3 < N < 14   │ IAA11             │
///   │ 未通过       │ N >= 14      │ IAA02             │
///   │ 通过         │ N >= 14      │ IAA12             │
///   └──────────────┴──────────────┴───────────────────┘
///
/// ★ IAP 层（已付费）分 4 层：
///   ┌──────────┬──────────────────────────┬──────────────────────┐
///   │ 分层     │ 单次付费最大金额 A       │ 付费累积次数         │
///   ├──────────┼──────────────────────────┼──────────────────────┤
///   │ IAP14    │ A >= 25                  │ —                    │
///   │ IAP13    │ 25 > A > 9               │ —                    │
///   │ IAP12    │ A <= 9                   │ 付费累积次数 > 1     │
///   │ IAP11    │ A <= 9                   │ 付费累积次数 = 1     │
///   └──────────┴──────────────────────────┴──────────────────────┘
///
/// ★ 每次调用 GetCurrentUserLayer() 都会：
///   1. 根据"广告追踪权限 × 活跃天数 × 付费状态"计算当前分层 layer；
///   2. 从缓存的配置表中按 layer 查询对应行，刷新 _layerConfig；
///   3. 若分层与上次不同，打印切换日志；若相同则静默返回。
/// </summary>
public partial class ShopManager : MonoBehaviour
{
    /// <summary>当前用户分层配置（每次 GetCurrentUserLayer 都会根据当前分层刷新）</summary>
    private ShopLayerConfig _layerConfig = new ShopLayerConfig();

    /// <summary>标记 _layerConfig 是否已经从配置表应用过一次（避免首次误跳过）</summary>
    private bool _layerConfigApplied = false;

    // ======================= 分层配置表缓存 =======================

    /// <summary>分层配置表的 CSV 记录缓存（首次 LoadLayerConfig 时填充）</summary>
    private List<List<string>> _layerRecords;
    /// <summary>分层配置表的列名 → 列号映射</summary>
    private Dictionary<string, int> _layerColMap;
    /// <summary>分层配置表的数据起始行（跳过说明行和字段名行）</summary>
    private int _layerDataStartRow = -1;

    // ======================= 广告失败策略运行状态（持久化） =======================
    //
    // 所有计数统一落在 UserData.adLimit（随存档序列化），保证"关闭游戏后数据继承"：
    //   - 商店金币视频（C）/ 分享（F）：按自然日刷新（跨天清零）；
    //   - 提示/复活视频（A/B）：按关卡刷新（换关清零，同关重进保留）。
    // 内存字段仅作 UserData 不可用时的兜底。

    /// <summary>UserData 尚不可用时的兜底容器（正常流程不会走到）。</summary>
    private readonly AdLimitSaveData _fallbackAdLimit = new AdLimitSaveData();

    /// <summary>分享点击时间（切回前台成功判定用，纯运行时状态，无需持久化）</summary>
    private DateTime _shareClickedTime;

    /// <summary>广告限次持久化数据的统一访问入口。</summary>
    private AdLimitSaveData AdLimitData
    {
        get
        {
            var user = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
            if (user == null) return _fallbackAdLimit;
            if (user.adLimit == null) user.adLimit = new AdLimitSaveData();
            return user.adLimit;
        }
    }

    private static string TodayString() => DateTime.Now.ToString("yyyy-MM-dd");

    /// <summary>把广告限次数据立即落盘（避免进程被直接杀掉时丢失计数）。</summary>
    private void PersistAdLimit()
    {
        var user = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        if (user == null) return;
        user.SaveData();
    }

    /// <summary>商店金币视频（C）：按自然日归一化，跨天清零。</summary>
    private void EnsureShopGoldDay()
    {
        AdLimitSaveData d = AdLimitData;
        string today = TodayString();
        if (d.shopGoldDate != today)
        {
            d.shopGoldDate = today;
            d.shopGoldUsed = 0;
            d.shopGoldClickUsed = 0;
            d.shopGoldFakeFailDone = false;
        }

        // ★ 存量存档迁移（2026-11-17 口径变更：视频点上限不再包含当日首次免费）：
        //   新口径下"看广告次数"与"视频点已用次数"恒等（免费领取两边都不加），
        //   旧存档里免费那次被多记了 1，这里按 shopGoldUsed 校正，避免更新当天白白少一次广告额度。
        //   幂等：校正后两者相等，条件不再成立。
        if (d.shopGoldClickUsed > d.shopGoldUsed)
        {
            d.shopGoldClickUsed = d.shopGoldUsed;
            PersistAdLimit();
        }
    }

    /// <summary>分享（F）：按自然日归一化，跨天清零。</summary>
    private void EnsureShareDay()
    {
        AdLimitSaveData d = AdLimitData;
        string today = TodayString();
        if (d.shareDate != today)
        {
            d.shareDate = today;
            d.shareUsed = 0;
        }
    }

    /// <summary>复活道具视频点（PropVideoTimes 的 B 位）：按自然日归一化，跨天清零（换关不再清零）。</summary>
    private void EnsureReviveClickDay()
    {
        AdLimitSaveData d = AdLimitData;
        string today = TodayString();
        if (d.reviveClickDate != today)
        {
            d.reviveClickDate = today;
            d.reviveClickUsed = 0;
        }
    }

    private static int GetToolUsed(AdLimitSaveData d, LimitRewordType type)
    {
        return type == LimitRewordType.ReStartTool ? d.reviveUsed : d.bulbUsed;
    }

    private static void SetToolUsed(AdLimitSaveData d, LimitRewordType type, int value)
    {
        if (type == LimitRewordType.ReStartTool) d.reviveUsed = value;
        else d.bulbUsed = value;
    }

    // ======================= 视频点次数上限：PropVideoTimes（cypz_Mechanics） =======================
    //
    // 2026-11-16 口径：
    //   分层表 AdFailed 的 A/B/C 只是"广告观看次数"阈值（看完第 A 次之后的第一次点击弹假失败），
    //   视频按钮**总共能用几次**由 cypz_Mechanics 表的 PropVideoTimes 决定，格式 "A_B_C"：
    //     A = 灯泡每关视频点次数上限（每关 X=a，换关刷新）
    //     B = 复活每日视频点次数上限（每日 X=b，自然日刷新；换关不再清零）
    //     C = 商店金币每日**看广告**视频点次数上限（★2026-11-17 起不含当日首次免费）
    //   假失败那次点击**不占用**视频点次数，且每个入口只弹 1 次；弹窗会开启 T 秒冷却，
    //   冷却内点任何视频点都重弹弹窗，冷却结束后恢复真实广告。
    //   例：5_3_5 + AdFailed 的 A=4 / B=-1 / C=3 →
    //     灯泡：本关 5 次真广告额度；看完第 4 次后的下一次点击弹 1 次假失败（不扣额度），T 过后继续出广告；
    //     复活：当日 3 次真广告额度（换关不重置，跨天才重置），用满后视频按钮隐藏（B=-1 不弹假失败）；
    //     金币：1 次免费（不占额度）+ 5 次真广告；满 C=3 次后的下一次点击弹 1 次假失败（不扣额度）。

    /// <summary>PropVideoTimes 解析结果：[0]=灯泡 [1]=复活 [2]=商店金币（仅看广告次数，不含首次免费）。</summary>
    private int[] _propVideoTimes;

    /// <summary>是否已经尝试过加载 PropVideoTimes（无论成功失败只读一次表）。</summary>
    private bool _propVideoTimesLoaded;

    /// <summary>配置缺失时的兜底值，与策划给的 5_3_5 一致。</summary>
    private static readonly int[] PropVideoTimesFallback = { 5, 3, 5 };

    /// <summary>
    /// 惰性解析 cypz_Mechanics 表的 PropVideoTimes 列（"A_B_C"）。
    /// 表结构：第 0 行中文说明、第 1 行备注、第 2 行字段名、第 3 行（最后一行）数据。
    /// 解析失败（列不存在 / 内容为空）时退回 5_3_5，保证限次链路不会因为配表问题失效。
    /// </summary>
    private void EnsurePropVideoTimesLoaded()
    {
        if (_propVideoTimesLoaded) return;
        _propVideoTimesLoaded = true;
        _propVideoTimes = (int[])PropVideoTimesFallback.Clone();

        TextAsset asset = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "cypz_Mechanics");
        if (asset == null || string.IsNullOrEmpty(asset.text))
        {
            LogShop("[PropVideoTimes] cypz_Mechanics 未加载到，使用兜底 5_3_5");
            return;
        }

        string[] lines = asset.text.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);

        // 1. 找字段名行里的 PropVideoTimes 列号
        int col = -1, headerRow = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            string[] cells = lines[i].Split(',');
            int idx = Array.IndexOf(cells, "PropVideoTimes");
            if (idx >= 0)
            {
                col = idx;
                headerRow = i;
                break;
            }
        }

        if (col < 0)
        {
            LogShop("[PropVideoTimes] cypz_Mechanics 未找到 PropVideoTimes 列，使用兜底 5_3_5");
            return;
        }

        // 2. 字段名行之后的第一条非空数据
        for (int i = headerRow + 1; i < lines.Length; i++)
        {
            string[] cells = lines[i].Split(',');
            if (cells.Length <= col) continue;

            string raw = cells[col].Trim().Trim('"');
            if (string.IsNullOrEmpty(raw)) continue;

            string[] parts = raw.Split('_');
            for (int k = 0; k < _propVideoTimes.Length && k < parts.Length; k++)
            {
                if (int.TryParse(parts[k], out int v)) _propVideoTimes[k] = v;
            }

             Debug.Log($"[Shop][PropVideoTimes] 解析成功: {raw} → 灯泡={_propVideoTimes[0]}, 复活={_propVideoTimes[1]}, 商店金币={_propVideoTimes[2]}");
            return;
        }

        LogShop("[PropVideoTimes] PropVideoTimes 列没有数据，使用兜底 5_3_5");
    }

    /// <summary>灯泡（每关）/ 复活（每日）：视频点次数上限（&lt;0 表示不限制）。</summary>
    public int GetToolVideoTotalLimit(LimitRewordType toolType)
    {
        EnsurePropVideoTimesLoaded();

        if (toolType == LimitRewordType.Tipstool) return _propVideoTimes[0];
        if (toolType == LimitRewordType.ReStartTool) return _propVideoTimes[1];
        return -1;
    }

    /// <summary>商店金币视频：当日可看广告领取的视频点次数上限（不含当日首次免费；&lt;0 表示不限制）。</summary>
    public int GetShopGoldVideoTotalLimit()
    {
        EnsurePropVideoTimesLoaded();
        return _propVideoTimes[2];
    }

    /// <summary>
    /// 灯泡/复活：已用掉的视频点次数（只有真实激励视频播完才 +1，假失败不占次数）。
    /// 灯泡按"关卡"统计，换关清零；复活按"自然日"统计，跨天清零（换关不清），
    /// 两者均持久化在存档里，杀进程重进仍然继承。
    /// </summary>
    public int GetToolVideoClickUsed(LimitRewordType toolType)
    {
        AdLimitSaveData d = AdLimitData;
        if (toolType == LimitRewordType.ReStartTool)
        {
            EnsureReviveClickDay();
            return d.reviveClickUsed;
        }
        return d.bulbClickUsed;
    }

    private void IncreaseToolVideoClickUsed(LimitRewordType toolType)
    {
        AdLimitSaveData d = AdLimitData;
        if (toolType == LimitRewordType.ReStartTool)
        {
            EnsureReviveClickDay();
            d.reviveClickUsed++;
        }
        else
        {
            d.bulbClickUsed++;
        }
        PersistAdLimit();
    }

    /// <summary>商店金币：当日已看广告用掉的视频点次数（不含当日首次免费领取）。</summary>
    public int GetShopGoldVideoClickUsed()
    {
        EnsureShopGoldDay();
        return AdLimitData.shopGoldClickUsed;
    }

    /// <summary>
    /// 灯泡/复活：视频点次数是否已经用满（用满后视频按钮隐藏，金币按钮居中）。
    /// 上限 &lt;0 视为不限制。
    /// </summary>
    public bool IsToolVideoExhausted(LimitRewordType toolType)
    {
        int total = GetToolVideoTotalLimit(toolType);
        if (total < 0) return false;
        return GetToolVideoClickUsed(toolType) >= total;
    }

    /// <summary>
    /// 商店金币视频：当日看广告机会是否已经用满（用满后视频按钮置灰、点击无效）。
    /// ★ 只看"看广告"的次数，当日首次免费领取不占用额度，因此免费领完不影响这里。
    /// 上限 &lt;0 视为不限制。
    /// </summary>
    public bool IsShopGoldVideoExhausted()
    {
        int total = GetShopGoldVideoTotalLimit();
        if (total < 0) return false;
        return GetShopGoldVideoClickUsed() >= total;
    }

    /// <summary>构造关卡标识：isChess=true 用拼字关卡，否则用六边形/方块关卡。</summary>
    private static string BuildToolLevelKey(int stageIndex, bool isChess)
    {
        return (isChess ? "C:" : "H:") + stageIndex;
    }

    private DateTime GetAdFailBlockedUntil()
    {
        long ticks = AdLimitData.adFailBlockedUntilTicks;
        if (ticks <= 0) return DateTime.MinValue;
        try { return new DateTime(ticks); }
        catch { return DateTime.MinValue; }
    }

    private void SetAdFailBlockedUntil(DateTime value)
    {
        AdLimitSaveData d = AdLimitData;
        d.adFailBlockedUntilTicks = value == DateTime.MinValue ? 0 : value.Ticks;
        PersistAdLimit();
    }

    /// <summary>最近一次广告失败弹窗对应的道具类型（灯泡/复活/商店金币），供弹窗读取以决定单道具商品按钮</summary>
    private LimitRewordType _lastAdFailedToolType = LimitRewordType.Tipstool;

    /// <summary>道具视频类型（灯泡提示灯 / 复活）</summary>
    public enum ToolVideoType
    {
        Bulb = (int)LimitRewordType.Tipstool,      // 灯泡（提示道具，弹窗按钮）
        Revive = (int)LimitRewordType.ReStartTool  // 复活（Restart 道具）
    }

    /// <summary>金币视频状态（商店金币视频：每次看完 100 金币）</summary>
    public struct ShopGoldVideoState
    {
        public bool used;         // 当日是否已达到 C 阈值（再点将弹假的广告获取失败面板）
        public int total;         // 当日已正常观看次数（不含首次免费）
        public bool freeReady;    // 是否可以正常观看（= !used）
        public int clickUsed;     // 当日看广告已用的视频点次数（不含首次免费）
        public int clickTotal;    // 当日看广告视频点次数上限（PropVideoTimes 第 3 位，不含首次免费）
        public bool exhausted;    // 视频点次数是否用满（用满后按钮置灰、点击无效）
    }

    // ======================= 分层加载（缓存 CSV） =======================

    /// <summary>
    /// 加载用户分层配置 CSV 并缓存（只做一次）。
    /// 真正的"按分层查询并填充 _layerConfig"由 ApplyLayerConfig(layer) 完成。
    /// </summary>
    private void LoadLayerConfig()
    {
        TextAsset layer = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "shop_layer");
        if (layer == null)
        {
            LogShop("LoadLayerConfig: 未找到 shop_layer 配置表，后续走默认值兜底");
            return;
        }

        CacheLayerCsv(layer.text);
    }

    /// <summary>
    /// 解析并缓存 CSV：定位字段名行、构建列映射、记录数据起始行。
    /// </summary>
    private void CacheLayerCsv(string data)
    {
        _layerRecords = SplitCsvLines(data);
        if (_layerRecords == null || _layerRecords.Count == 0)
        {
            LogShop("CacheLayerCsv: CSV 记录为空");
            return;
        }

        // 定位字段名行：前 4 行内第 0 列 == "分层标记"
        int nameRow = -1;
        for (int i = 0; i < Math.Min(_layerRecords.Count, 4); i++)
        {
            if (_layerRecords[i].Count > 0 && _layerRecords[i][0] == "分层标记")
            {
                nameRow = i;
                break;
            }
        }
        if (nameRow < 0)
        {
            LogShop("CacheLayerCsv: 未找到字段名行（第0列=分层标记）");
            return;
        }

        // 构建列映射
        _layerColMap = new Dictionary<string, int>();
        var header = _layerRecords[nameRow];
        for (int j = 0; j < header.Count; j++)
        {
            string h = (header[j] ?? "").Trim();
            if (!string.IsNullOrEmpty(h) && !_layerColMap.ContainsKey(h))
                _layerColMap[h] = j;
        }

        _layerDataStartRow = nameRow + 1;
         Debug.Log($"[Shop]CacheLayerCsv: CSV 已缓存, 记录数={_layerRecords.Count}, 数据起始行={_layerDataStartRow}, 列数={_layerColMap.Count}");
    }

    // ======================= 分层应用（按 layer 查表并填充 _layerConfig） =======================

    /// <summary>
    /// 按给定分层名从缓存的 CSV 中查到对应行并填充 _layerConfig。
    /// 若缓存缺失或未找到该分层行，走默认值兜底。
    /// 分层与 _layerConfig.userLayer 相同时静默跳过（避免重复日志和重复赋值）。
    /// </summary>
    private void ApplyLayerConfig(string layer)
    {
        if (string.IsNullOrEmpty(layer)) return;

        string previousLayer = _layerConfig != null ? _layerConfig.userLayer : "";

        // ---------- 从缓存 CSV 查表 ----------
        if (_layerRecords != null && _layerColMap != null && _layerDataStartRow > 0)
        {
            for (int i = _layerDataStartRow; i < _layerRecords.Count; i++)
            {
                var f = _layerRecords[i];
                if (f.Count < 6) continue;
                if (GetField(f, 0) != layer) continue;

                // 命中：按字段填充
                _layerConfig = new ShopLayerConfig();
                _layerConfig.userLayer = layer;

                _layerConfig.adFailed = GetField(f, _layerColMap.ContainsKey("AdFailed") ? _layerColMap["AdFailed"] : 6);
                if (string.IsNullOrEmpty(_layerConfig.adFailed))
                    _layerConfig.adFailed = "0_1_60_-1_-1_-1";

                _layerConfig.brokenIce = GetField(f, _layerColMap.ContainsKey("BrokenIce") ? _layerColMap["BrokenIce"] : 7);
                if (string.IsNullOrEmpty(_layerConfig.brokenIce))
                    _layerConfig.brokenIce = "1_1";

                _layerConfig.interAdsGroup = GetField(f, _layerColMap.ContainsKey("InterAdsGroup") ? _layerColMap["InterAdsGroup"] : 8);

                _layerConfig.adTrackingStimulate = GetField(f, _layerColMap.ContainsKey("AdTrackingStimulate") ? _layerColMap["AdTrackingStimulate"] : 9);

                int specialPopupCol = _layerColMap.ContainsKey("特惠礼包主动弹出") ? _layerColMap["特惠礼包主动弹出"] : 10;
                _layerConfig.allowSpecialPopup = GetField(f, specialPopupCol) == "开";

                _layerConfigApplied = true;

                if (previousLayer != layer)
                {
                     Debug.Log($"[Shop][UserLayer] 分层切换: {previousLayer} → {layer} | " +
                            $"AdFailed={_layerConfig.adFailed}, BrokenIce={_layerConfig.brokenIce}, " +
                            $"InterAdsGroup={_layerConfig.interAdsGroup}, AdTrackingStimulate={_layerConfig.adTrackingStimulate}, " +
                            $"AllowSpecialPopup={_layerConfig.allowSpecialPopup}");
                }
                else
                {
                     Debug.Log($"[Shop][UserLayer] 应用分层配置: {layer} (首次) | " +
                            $"AdFailed={_layerConfig.adFailed}, BrokenIce={_layerConfig.brokenIce}, " +
                            $"InterAdsGroup={_layerConfig.interAdsGroup}, AdTrackingStimulate={_layerConfig.adTrackingStimulate}, " +
                            $"AllowSpecialPopup={_layerConfig.allowSpecialPopup}");
                }
                return;
            }
        }
    }

    // ======================= 启动日志（分层 + 生效配置） =======================

    /// <summary>启动日志是否已打印（每次进程启动只打一次）</summary>
    private bool _startupLayerLogged;

    /// <summary>
    /// 启动日志：打印当前用户分层与正在执行的配置（每次启动调用一次，内部去重）。
    /// 由 AdTrackingManager 启动流程收尾（FinishStartupFlow / 超时放行）触发。
    /// </summary>
    public void LogStartupLayerAndConfig()
    {
        if (_startupLayerLogged) return;
        _startupLayerLogged = true;

        var userData = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        string layer = GetCurrentUserLayer();   // 顺带按当前分层刷新 _layerConfig

        string basis = userData == null
            ? "UserData=null（走默认层）"
            : $"adTrackingEnabled={userData.adTrackingEnabled}, 判定天数={GetActiveDayCount(userData)}, " +
              $"isPaid={userData.TotalPayTimes > 0}, MaxSinglePayAmount={userData.MaxSinglePayAmount:F2}, " +
              $"TotalPayTimes={userData.TotalPayTimes}";

        LogShop("[启动] ========== 用户分层与生效配置 ==========");
         Debug.Log($"[Shop][启动] 当前用户分层={layer} | 分层依据: {basis}");
         Debug.Log($"[Shop][启动] 执行的分层配置(shop_layer/{layer}): AdFailed={_layerConfig.adFailed}, " +
                $"BrokenIce={_layerConfig.brokenIce}, InterAdsGroup={_layerConfig.interAdsGroup}, " +
                $"AdTrackingStimulate={_layerConfig.adTrackingStimulate}, AllowSpecialPopup={_layerConfig.allowSpecialPopup}");

        if (AdRuleManager.Instance != null)
        {
            AdRuleManager.Instance.LogCurrentConfig();
        }
        else
        {
            LogShop("[启动] AdRuleManager 未初始化，跳过广告规则配置日志");
        }
    }

    // ======================= 获取当前用户分层（含配置刷新） =======================

    /// <summary>
    /// 取「用于分层判定的天数」。两种口径按编译宏切换：
    ///
    /// 【Unity_ShowLog / UNITY_EDITOR】调试模式 → 用生命周期天数 lifeDays
    ///   lifeDays = (今天 - 首次登录日期).Days + 1，按日期差实时计算。
    ///   好处：改本地系统时间后立刻生效，方便验证各个分层档位。
    ///
    /// 【Unity_Release 等正式包】→ 用累加型活跃天数 activeDayCnt
    ///   只在真正登录（GameStart(true)）时 +1，同一天多次登录不重复计。
    ///   好处：不受用户改系统时间影响，避免刷分层。
    /// </summary>
    private int GetActiveDayCount(UserData userData)
    {
        if (userData == null) return 0;

// #if Unity_ShowLog || UNITY_EDITOR
//         // 调试：按首次登录日期实时算生命周期天数，改本地时间即可生效
//         if (!string.IsNullOrEmpty(userData.firstLoginTime) &&
//             DateTime.TryParse(userData.firstLoginTime, out var firstLogin))
//         {
//             int lifeDays = (DateTime.Now.Date - firstLogin.Date).Days + 1;
//             return lifeDays > 0 ? lifeDays : 1;
//         }
//         // 首次登录时间缺失时回退累加值
//         return userData.activeDayCnt;
// #else
        //活跃周期天数
        return userData.activeDayCnt;
//#endif
    }

    /// <summary>
    /// 获取当前用户分层，并同时按分层刷新 _layerConfig。
    ///
    /// 分层依据（需求《用户标记及分层策略规则》）：
    ///   1. 广告追踪权限状态：UserData.adTrackingEnabled；
    ///   2. 活跃周期天数 N：调试模式用 lifeDays，正式包用 UserData.activeDayCnt（见 GetActiveDayCount）；
    ///   3. 付费状态：UserData.TotalPayTimes > 0 → IAP 层；
    ///      付费金额 / 次数细分：
    ///        - 单次付费最大金额 A ≥ 25         → IAP14
    ///        - 25 > A > 9                     → IAP13
    ///        - A ≤ 9 且 付费累积次数 > 1       → IAP12
    ///        - A ≤ 9 且 付费累积次数 = 1       → IAP11
    /// </summary>
    public string GetCurrentUserLayer()
    {
        var userData = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        if (userData == null)
        {
            LogShop("GetCurrentUserLayer: UserData 为空，回退默认层 IAA00");
            ApplyLayerConfig("IAA00");
            return "IAA00";
        }

        bool hasAdTracking = userData.adTrackingEnabled == "1";   // 若为 string 请改为 == "1"
        int activeDayCnt = GetActiveDayCount(userData);
        bool isPaid = userData.TotalPayTimes > 0;

        string layer;

        // ---------- 1. 已付费玩家 → IAP 层（按单次付费最大金额 A + 付费累积次数细分） ----------
        if (isPaid)
        {
            float maxSinglePayAmount = userData.MaxSinglePayAmount;
            float totalPayAmount = userData.TotalRevenue;
            int payTimes = userData.TotalPayTimes;

            if (maxSinglePayAmount >= 2500)
            {
                layer = "IAP14";
            }
            else if (maxSinglePayAmount > 900)
            {
                layer = "IAP13";
            }
            else
            {
                // A ≤ 9：付费累积次数 > 1 → IAP12，= 1 → IAP11
                // （bug35：原来写成 payTimes > 100，导致买了 2 次的用户被判成 IAP11）
                layer = (payTimes > 1) ? "IAP12" : "IAP11";
            }

             Debug.Log($"[Shop]GetCurrentUserLayer 计算: isPaid=True, MaxSinglePayAmount={maxSinglePayAmount:F2},TotalPayAmount={totalPayAmount}, TotalPayTimes={payTimes} => layer={layer}");
        }
        else
        {
            // ---------- 2. 未付费玩家 → IAA 层（按广告追踪权限 × 活跃天数分 6 层） ----------
            if (hasAdTracking)
            {
                if (activeDayCnt <= 3) layer = "IAA10";
                else if (activeDayCnt < 14) layer = "IAA11";
                else layer = "IAA12";
            }
            else
            {
                if (activeDayCnt <= 3) layer = "IAA00";
                else if (activeDayCnt < 14) layer = "IAA01";
                else layer = "IAA02";
            }

             Debug.Log($"[Shop]GetCurrentUserLayer 计算: isPaid=False, hasAdTracking={hasAdTracking}, activeDayCnt={activeDayCnt} => layer={layer}");
        }

        // ★ 计算完分层后立刻按分层刷新 _layerConfig
        string previousLayer = _layerConfig != null ? _layerConfig.userLayer : string.Empty;
        ApplyLayerConfig(layer);

        // ★ 分层发生变化 → 立即上报用户属性（UserPropertie：UserLayer / 金币 / 道具 / 关卡 / 去广告状态等）
        //   相同分层由 AnalyticMgr.NotifyUserLayerChanged 内部去重，这里不必再判断。
        if (previousLayer != layer)
        {
            AnalyticMgr.NotifyUserLayerChanged(previousLayer, layer);
        }

        return layer;
    }

    /// <summary>
    /// 分层变更后重新加载配置并打印（外部主动调用的入口）。
    /// 一般由 PushMessageReceiver.OnOAIDClosedSignal / 切回前台 / 日切 / 购买成功等触发。
    /// </summary>
    public void RefreshLayer()
    {
        // 重新加载 CSV 缓存（防止热更配置）
        LoadLayerConfig();

        // 强制重算一次（ApplyLayerConfig 内部分层没变会静默跳过，这里先清空标记强制刷）
        _layerConfigApplied = false;
        string layer = GetCurrentUserLayer();

         Debug.Log($"[Shop][UserLayer] RefreshLayer 完成: 当前分层={layer}, " +
                $"AdFailed={_layerConfig.adFailed}, BrokenIce={_layerConfig.brokenIce}, " +
                $"InterAdsGroup={_layerConfig.interAdsGroup}, AdTrackingStimulate={_layerConfig.adTrackingStimulate}, " +
                $"AllowSpecialPopup={_layerConfig.allowSpecialPopup}");
    }

    /// <summary>
    /// 获取当前分层对应的"插屏控制参数"分组 Key。
    /// 该值对应 adv_general_config 表的 UserLayer 列：
    ///   1=标准 / 2=低 / 3=高 / 0=不弹插屏和Banner
    /// </summary>
    public string GetInterAdsGroup()
    {
        if (_layerConfig == null) return "1";
        string v = _layerConfig.interAdsGroup;
        return string.IsNullOrEmpty(v) ? "1" : v.Trim();
    }

    /// <summary>
    /// 解析当前分层的"广告追踪激励策略" AdTrackingStimulate（S_G）：
    ///   S = 0 关闭 / 1 开启（关闭时设置里不出"广告关联"开关，也不发奖励）
    ///   G = 激励金币数量
    /// 数据来源：shop_layer.csv 的 AdTrackingStimulate 列（如 IAA01 = 1_200）。
    /// </summary>
    public bool TryGetAdTrackingStimulate(out bool enabled, out int gold)
    {
        enabled = false;
        gold = 0;

        // 保证 _layerConfig 是当前分层的最新值（授权状态/活跃天数可能刚变化）
        GetCurrentUserLayer();

        string raw = _layerConfig != null ? _layerConfig.adTrackingStimulate : null;
        if (string.IsNullOrEmpty(raw)) return false;

        string[] parts = raw.Split('_');
        if (parts.Length < 2) return false;

        enabled = GetInt(parts[0]) == 1;
        gold = Mathf.Max(0, GetInt(parts[1]));
        return true;
    }

    /// <summary>
    /// 按**指定分层名**解析 AdTrackingStimulate（S_G），不改变 _layerConfig。
    ///
    /// 用途：广告追踪授权会即时改变 IAA 分层（未授权 IAA01/IAA02 → 已授权 IAA11/IAA12，
    /// 后者的 AdTrackingStimulate 通常是 0_0）。授权回调里如果直接读"当前分层"，
    /// 会读到已经变成 0_0 的配置，奖励就发不出去。所以 AdTrackingManager 会在授权前
    /// 记下分层名，授权后按这个名字回查本方法。
    ///
    /// 返回 false 表示"配置表还没就绪"（而不是 S=0），调用方可据此继续等待。
    /// </summary>
    /// <summary>TryGetAdTrackingStimulateByLayer 的兜底加载只尝试一次，避免协程每帧重读配置刷日志</summary>
    private bool _layerLoadTriedOnce;

    public bool TryGetAdTrackingStimulateByLayer(string layer, out bool enabled, out int gold)
    {
        enabled = false;
        gold = 0;
        if (string.IsNullOrEmpty(layer)) return false;

        // 配置表可能还没缓存（首启早期），兜底加载一次；仍为空就返回 false 让调用方继续等
        if ((_layerRecords == null || _layerColMap == null || _layerDataStartRow <= 0) && !_layerLoadTriedOnce)
        {
            _layerLoadTriedOnce = true;
            LoadLayerConfig();
        }
        if (_layerRecords == null || _layerColMap == null || _layerDataStartRow <= 0)
            return false;

        int col = _layerColMap.ContainsKey("AdTrackingStimulate") ? _layerColMap["AdTrackingStimulate"] : 9;

        for (int i = _layerDataStartRow; i < _layerRecords.Count; i++)
        {
            var f = _layerRecords[i];
            if (f == null || f.Count < 6) continue;
            if (GetField(f, 0) != layer) continue;

            string raw = GetField(f, col);
            if (string.IsNullOrEmpty(raw)) return false;

            string[] parts = raw.Split('_');
            if (parts.Length < 2) return false;

            enabled = GetInt(parts[0]) == 1;
            gold = Mathf.Max(0, GetInt(parts[1]));
            return true;
        }

        // 表里没有这个分层行
        LogShop($"[AdTracking] 分层 {layer} 在 shop_layer 表中不存在，激励配置读取失败");
        return false;
    }

    /// <summary>是否 IAA 层（纯广告变现层；破冰礼包只对 IAA 层生效）</summary>
    private bool IsIaaLayer()
    {
        string layer = GetCurrentUserLayer();
        return layer != null && layer.StartsWith("IAA");
    }

    // ======================= 广告获取失败策略（S_F_T_A_B_C 解析） =======================

    /// <summary>
    /// 解析广告失败策略参数（S_F_T_A_B_C），来源：用户分层表 AdFailed 列。
    /// 解析规则：
    ///   S = 开关（1 开 / 0 关）
    ///   F = 每天分享次数上限
    ///   T = 冷却秒数（任意一次弹"广告失败弹窗"后 T 秒内，点任意视频点都直接弹该弹窗）
    ///   A = 灯泡看完 A 次广告后开始弹假失败（-1 不干预）
    ///   B = 复活看完 B 次广告后开始弹假失败（-1 不干预）
    ///   C = 商店金币看完 C 次广告后开始弹假失败（-1 不干预）
    /// ★ A/B/C 是"看完次数"阈值，视频按钮的总次数上限是 cypz_Mechanics 的 PropVideoTimes。
    /// </summary>
    public AdFailedParams GetAdFailedParams()
    {
        AdFailedParams p = new AdFailedParams();
        string[] parts = _layerConfig.adFailed.Split('_');
        p.enabled             = parts.Length > 0 && GetInt(parts[0]) == 1;
        p.shareDailyLimit     = parts.Length > 1 ? GetInt(parts[1]) : 1;
        p.tipFailCooldown     = parts.Length > 2 ? GetInt(parts[2]) : 60;
        p.bulbVideoPerLevel   = parts.Length > 3 ? GetInt(parts[3]) : -1;
        p.reviveVideoPerLevel = parts.Length > 4 ? GetInt(parts[4]) : -1;
        p.shopGoldVideoLimit  = parts.Length > 5 ? GetInt(parts[5]) : -1;
        p.isCooldown          = DateTime.Now < GetAdFailBlockedUntil();
        return p;
    }

    // ======================= 灯泡 / 复活 视频次数与假失败判定 =======================

    /// <summary>
    /// 获取指定道具类型在"当前关卡"的假失败阈值（A/B）；未识别类型返回 -1（不干预）。
    /// </summary>
    private int GetToolVideoLevelLimit(LimitRewordType toolType)
    {
        AdFailedParams p = GetAdFailedParams();
        if (toolType == LimitRewordType.Tipstool)    return p.bulbVideoPerLevel;
        if (toolType == LimitRewordType.ReStartTool) return p.reviveVideoPerLevel;
        return -1;
    }

    private int GetToolVideoUsedCount(LimitRewordType type)
    {
        return GetToolUsed(AdLimitData, type);
    }

    private void IncreaseToolVideoUsed(LimitRewordType type)
    {
        AdLimitSaveData d = AdLimitData;
        SetToolUsed(d, type, GetToolUsed(d, type) + 1);
        PersistAdLimit();
    }

    /// <summary>
    /// 关卡进入时调用：只有"关卡标识变化"才清零提示/复活的道具视频计数。
    ///   - 换关（关卡号或模式变化）→ 清零，满足"每关初始 X=a"；
    ///   - 同一关重进 / 关掉游戏再打开继续本关 → 保留已用次数，满足"数据继承"；
    ///   - 清零项：A/B 已看完次数、灯泡视频点已用次数（bulbClickUsed）、假失败标记。
    ///     ★ 复活视频点已用次数（reviveClickUsed）**不在此清零**：它按自然日刷新，
    ///       由 EnsureReviveClickDay 在跨天时重置（2026-11-16 需求变更：复活视频点上限改为每天刷新）。
    /// 换关同时清掉「广告失败冷却 T」：冷却只约束"同一关内不要反复弹"，
    /// 否则上一关用完次数弹过 AdsFailScreen 后，T（90~150s）会压到下一关，
    /// 新关卡视频点还有可用次数却一点就弹「广告无法加载」。
    /// </summary>
    /// <param name="stageIndex">即将进入的关卡号</param>
    /// <param name="isChess">是否拼字关卡（false = 六边形/方块关卡）</param>
    public void SyncToolVideoLevel(int stageIndex, bool isChess)
    {
        AdLimitSaveData d = AdLimitData;
        string key = BuildToolLevelKey(stageIndex, isChess);
        if (d.toolLevelKey == key) return;

        d.toolLevelKey = key;
        d.bulbUsed = 0;
        d.reviveUsed = 0;
        d.bulbClickUsed = 0;
        d.bulbFakeFailDone = false;
        d.reviveFakeFailDone = false;

        // ★ 换关刷新广告失败冷却（T）：A/B 次数已按新关卡重置，冷却不应跨关生效。
        bool hadCooldown = d.adFailBlockedUntilTicks > 0 && DateTime.Now < GetAdFailBlockedUntil();
        d.adFailBlockedUntilTicks = 0;

        PersistAdLimit();
         Debug.Log($"[Shop][AdFailed] 换关 → {key}，提示/复活视频次数与灯泡视频点次数已刷新" +
                $"（复活视频点按自然日：{d.reviveClickUsed}/{GetToolVideoTotalLimit(LimitRewordType.ReStartTool)} 保留）" +
                (hadCooldown ? "，上一关的广告失败冷却已清除" : string.Empty));
    }

    /// <summary>
    /// 强制清空当前关卡的灯泡/复活使用计数（调试或特殊流程使用）。
    /// 常规关卡刷新请走 <see cref="SyncToolVideoLevel"/>，避免同关重进误清。
    /// 复活视频点是按自然日计数的，这里一并清掉并把日期对齐到当天。
    /// </summary>
    public void ResetLevelVideoUsed()
    {
        AdLimitSaveData d = AdLimitData;
        d.bulbUsed = 0;
        d.reviveUsed = 0;
        d.bulbClickUsed = 0;
        d.reviveClickUsed = 0;
        d.reviveClickDate = TodayString();
        d.bulbFakeFailDone = false;
        d.reviveFakeFailDone = false;
        d.shopGoldFakeFailDone = false;
        PersistAdLimit();
        LogShop("[AdFailed] 提示/复活视频使用次数与视频点次数已强制清零");
    }

    /// <summary>
    /// 判断针对指定道具类型是否应该直接弹"假的广告获取失败弹窗"（不请求真实广告）。
    /// 判定顺序：
    ///   1. S=0 → 不弹（关闭整个假失败逻辑）；
    ///   2. 处于 T 秒冷却中 → 弹；
    ///   3. A/B = -1 → 不弹；
    ///   4. 当前关卡已看完的广告次数 >= A/B → 弹；
    ///   5. 该入口已经弹过一次假失败（灯泡/复活看本关，商店金币看当日）→ 不再弹（T 结束后恢复真实广告）。
    /// 注意：视频点次数用满（PropVideoTimes）时不弹，由 IsToolVideoExhausted 负责隐藏按钮。
    /// </summary>
    public bool ShouldShowFakeAdFailed(LimitRewordType toolType)
    {
        AdFailedParams p = GetAdFailedParams();
        if (!p.enabled) return false;
        if (p.isCooldown) return true;

        int limit = GetToolVideoLevelLimit(toolType);
        if (limit < 0) return false;

        if (GetToolVideoUsedCount(toolType) < limit) return false;

        // 已弹过假失败 → 冷却结束后恢复正常广告，不再弹
        return !IsFakeFailDone(toolType);
    }

    /// <summary>该入口是否已经弹过假失败弹窗（灯泡/复活随关卡清零，商店金币随自然日清零）。</summary>
    private bool IsFakeFailDone(LimitRewordType toolType)
    {
        AdLimitSaveData d = AdLimitData;
        if (toolType == LimitRewordType.Tipstool) return d.bulbFakeFailDone;
        if (toolType == LimitRewordType.ReStartTool) return d.reviveFakeFailDone;
        EnsureShopGoldDay();
        return d.shopGoldFakeFailDone;
    }

    /// <summary>标记该入口已弹过假失败弹窗。</summary>
    private void MarkFakeFailDone(LimitRewordType toolType)
    {
        AdLimitSaveData d = AdLimitData;
        if (toolType == LimitRewordType.Tipstool) d.bulbFakeFailDone = true;
        else if (toolType == LimitRewordType.ReStartTool) d.reviveFakeFailDone = true;
        else
        {
            EnsureShopGoldDay();
            d.shopGoldFakeFailDone = true;
        }
        PersistAdLimit();
    }

    /// <summary>
    /// 灯泡/复活点击的便捷入口：
    ///   - 返回 true  → 已拦截，调用方不要再去请求真实广告
    ///                  （视频点已用满 / 假失败弹窗已弹出）；
    ///   - 返回 false → 调用方正常请求广告。
    ///
    /// 计数口径（2026-11-13 调整）：
    ///   - 视频点次数已用满 → 只提示，不再计数（按钮本应已隐藏，这里兜底）；
    ///   - T 秒冷却内重复点击 → 只重弹弹窗，不占用新的视频点次数、也不延长冷却；
    ///   - 达到 A/B 阈值 → 弹假失败弹窗并开启 T 秒冷却，**不占用**视频点次数；
    ///   - 该入口已弹过假失败 → 直接放行真实广告（T 结束后恢复正常）。
    /// </summary>
    public bool TryHandleToolClickAsFakeFail(LimitRewordType toolType)
    {
        // ① 视频点次数用满：视频按钮应已隐藏，这里做兜底拦截
        if (IsToolVideoExhausted(toolType))
        {
             Debug.Log($"[Shop][AdFailed] {toolType} 视频点次数已用完（{GetToolVideoClickUsed(toolType)}/{GetToolVideoTotalLimit(toolType)}），拦截点击");
            MessageSystem.Instance.ShowTip("今日视频次数已用完");
            return true;
        }

        AdFailedParams p = GetAdFailedParams();
        if (!p.enabled) return false;

        // ② T 秒冷却内：重弹弹窗，不扣次数、不刷新冷却
        if (p.isCooldown)
        {
            ShowAdFailedPanel(toolType, false);
            return true;
        }

        // ③ 达到 A/B 阈值且本关还没弹过：弹假失败弹窗（开启 T），不占用视频点次数
        int limit = GetToolVideoLevelLimit(toolType);
        if (limit >= 0
            && GetToolVideoUsedCount(toolType) >= limit
            && !IsFakeFailDone(toolType))
        {
            MarkFakeFailDone(toolType);
            ShowAdFailedPanel(toolType, true);
            return true;
        }

        // ④ 其余情况（含 T 结束后本关已弹过假失败）：正常请求广告
        return false;
    }

    /// <summary>
    /// 能否请求真实广告（= 视频点次数没用满 且 不该弹假失败）。
    /// 保留原方法名与签名，语义调整为"是否可以请求真实广告"。
    /// </summary>
    public bool CanPlayToolVideo(LimitRewordType toolType)
    {
        if (IsToolVideoExhausted(toolType)) return false;
        return !ShouldShowFakeAdFailed(toolType);
    }

    /// <summary>
    /// 展示"广告失败弹窗"（真实失败与假失败共用）。
    /// </summary>
    /// <param name="refreshCooldown">
    /// true = 同时刷新 T 秒冷却（真实广告加载失败时用）；
    /// false = 不刷新冷却（假失败/冷却期内重弹，冷却已由第一次弹窗设定）。
    /// </param>
    public void ShowAdFailedPanel(LimitRewordType toolType, bool refreshCooldown = true)
    {
        AdFailedParams p = GetAdFailedParams();
        if (refreshCooldown && p.tipFailCooldown > 0)
            SetAdFailBlockedUntil(DateTime.Now.AddSeconds(p.tipFailCooldown));

        _lastAdFailedToolType = toolType;
         Debug.Log($"[Shop]ShowAdFailedPanel: toolType={toolType}, 刷新冷却={refreshCooldown}, 冷却={p.tipFailCooldown}s, " +
                $"截止={GetAdFailBlockedUntil():HH:mm:ss}, 视频点={GetToolVideoClickUsed(toolType)}/{GetToolVideoTotalLimit(toolType)}");
        SystemManager.Instance.ShowPanel(PanelType.AdsFailScreen);
    }

    /// <summary>
    /// 通用"广告失败弹窗"（无具体道具类型时使用，例如商店金币视频的假失败）。
    /// </summary>
    /// <param name="refreshCooldown">
    /// true = 同时开启 T 秒冷却（假失败首次弹出 / 真实广告加载失败）；
    /// false = 冷却期内重弹，不延长冷却。
    /// </param>
    public void ShowAdFailedPanel(bool refreshCooldown = true)
    {
        AdFailedParams p = GetAdFailedParams();
        if (refreshCooldown && p.tipFailCooldown > 0)
            SetAdFailBlockedUntil(DateTime.Now.AddSeconds(p.tipFailCooldown));

        _lastAdFailedToolType = LimitRewordType.Coins; // 通用入口 = 商店金币视频路径
         Debug.Log($"[Shop]ShowAdFailedPanel (通用): 开启冷却={refreshCooldown}, 冷却={p.tipFailCooldown}s, " +
                $"截止={GetAdFailBlockedUntil():HH:mm:ss}");
        SystemManager.Instance.ShowPanel(PanelType.AdsFailScreen);
    }

    /// <summary>最近一次广告失败弹窗对应的道具类型（灯泡 Tipstool / 复活 ReStartTool / 商店金币 Coins）。</summary>
    public LimitRewordType LastAdFailedToolType
    {
        get { return _lastAdFailedToolType; }
    }

    /// <summary>
    /// 今日分享换奖励是否还可用（未达 F 次上限）。
    /// 供广告失败弹窗决定是否显示「分享」按钮；F<=0 或策略关闭时不可用。
    /// </summary>
    public bool IsShareRewardAvailable()
    {
        AdFailedParams p = GetAdFailedParams();
        if (!p.enabled || p.shareDailyLimit <= 0) return false;

        EnsureShareDay();
        return AdLimitData.shareUsed < p.shareDailyLimit;
    }

    /// <summary>
    /// 今日分享换奖励的剩余次数（= F - 当日已成功次数，最小 0）。
    /// 供 AdsFailScreen 显示「剩余次数/上限次数」。
    /// 策略关闭或 F&lt;=0 时返回 0。
    /// </summary>
    public int GetShareRemainCount()
    {
        AdFailedParams p = GetAdFailedParams();
        if (!p.enabled || p.shareDailyLimit <= 0) return 0;

        EnsureShareDay();
        return Mathf.Max(0, p.shareDailyLimit - AdLimitData.shareUsed);
    }

    /// <summary>
    /// 灯泡/复活视频成功观看后调用：累计"当前关卡已看完次数"（A/B 假失败阈值判断）
    /// 与"视频点已用次数"（PropVideoTimes 上限判断）。
    /// </summary>
    public void OnToolVideoWatched(LimitRewordType toolType)
    {
        IncreaseToolVideoUsed(toolType);
        IncreaseToolVideoClickUsed(toolType);
         Debug.Log($"[Shop]OnToolVideoWatched: toolType={toolType}, 已看完={GetToolVideoUsedCount(toolType)}, " +
                $"视频点={GetToolVideoClickUsed(toolType)}/{GetToolVideoTotalLimit(toolType)}");
    }

    // ======================= 剩余可看次数（供 UI 显示 X/a） =======================

    /// <summary>
    /// 灯泡/复活的剩余视频点次数 X（对应 UI 的「X/a」），a 取 PropVideoTimes。
    /// 返回 -1 表示不限制（配置为 -1）。
    /// </summary>
    public int GetToolVideoRemainCount(LimitRewordType toolType)
    {
        int total = GetToolVideoTotalLimit(toolType);
        if (total < 0) return -1;

        return Mathf.Max(0, total - GetToolVideoClickUsed(toolType));
    }

    /// <summary>
    /// 商店金币视频当日剩余视频点次数 X（对应 UI 的「X/a」），a 取 PropVideoTimes 第 3 位。
    /// ★ 只统计看广告的次数，当日首次免费领取不占额度（2026-11-17 口径）。
    /// 返回 -1 表示不限制（配置为 -1）。
    /// </summary>
    public int GetShopGoldVideoRemainCount()
    {
        int total = GetShopGoldVideoTotalLimit();
        if (total < 0) return -1;

        EnsureShopGoldDay();
        return Mathf.Max(0, total - AdLimitData.shopGoldClickUsed);
    }

    // ======================= 商店金币视频（S 开关 / C 假失败阈值 / PropVideoTimes 上限） =======================

    /// <summary>
    /// 商店金币视频当前状态：
    ///   - used       = 当日是否已达到 C 阈值（再点将弹假的广告获取失败面板）；
    ///   - total      = 当日已正常观看次数（不含首次免费领取）；
    ///   - freeReady  = 是否可以正常观看（已达 C 阈值后为 false）；
    ///   - exhausted  = 当日看广告机会是否用满（不含首次免费；用满后视频按钮置灰、点击无效）。
    /// </summary>
    public ShopGoldVideoState GetShopGoldVideoState()
    {
        ShopGoldVideoState s = new ShopGoldVideoState();

        EnsureShopGoldDay();

        AdFailedParams p = GetAdFailedParams();
        s.total = AdLimitData.shopGoldUsed;
        s.clickUsed = AdLimitData.shopGoldClickUsed;
        s.clickTotal = GetShopGoldVideoTotalLimit();
        s.exhausted = IsShopGoldVideoExhausted();

        // C=-1 → 不干预，始终可正常观看
        if (p.shopGoldVideoLimit < 0)
        {
            s.used = false;
            s.freeReady = true;
        }
        else
        {
            s.used = AdLimitData.shopGoldUsed >= p.shopGoldVideoLimit;
            s.freeReady = !s.used;
        }

        return s;
    }

    /// <summary>
    /// 判断商店金币视频当前是否应该弹"假的广告获取失败弹窗"（不请求真实广告）。
    /// 判定顺序：
    ///   1. S=0 → 不弹；
    ///   2. 处于 T 秒冷却中 → 弹；
    ///   3. C=-1 → 不弹；
    ///   4. 当日已看完次数 >= C → 弹；
    ///   5. 当日已弹过一次假失败 → 不再弹（T 结束后恢复真实广告）。
    /// 注意：视频点次数用满（PropVideoTimes）时不弹，改由 IsShopGoldVideoExhausted 置灰按钮。
    /// </summary>
    public bool ShouldShowFakeAdFailedForShopGold()
    {
        AdFailedParams p = GetAdFailedParams();
        if (!p.enabled) return false;
        if (p.isCooldown) return true;

        int limit = p.shopGoldVideoLimit;
        if (limit < 0) return false;

        EnsureShopGoldDay();
        if (AdLimitData.shopGoldUsed < limit) return false;

        return !AdLimitData.shopGoldFakeFailDone;
    }

    /// <summary>
    /// 商店金币视频点击便捷入口：
    ///   - 返回 true  → 已拦截，调用方不要再去请求真实广告
    ///                  （视频点已用满 / 假失败弹窗已弹出）；
    ///   - 返回 false → 调用方正常请求广告。
    /// 计数口径与灯泡/复活一致（2026-11-13 调整）：
    ///   用满只提示；冷却内重点只重弹、不扣次数也不延长冷却；
    ///   达到 C 阈值 → 弹假失败并开启 T，**不占用**视频点次数；当天已弹过则直接放行真实广告。
    /// </summary>
    public bool TryHandleShopGoldClickAsFakeFail()
    {
        // ① 视频点次数用满：按钮应已置灰，这里做兜底拦截
        if (IsShopGoldVideoExhausted())
        {
             Debug.Log($"[Shop][AdFailed] 商店金币视频点次数已用完（{GetShopGoldVideoClickUsed()}/{GetShopGoldVideoTotalLimit()}），拦截点击");
            MessageSystem.Instance.ShowTip("今日视频次数已用完");
            return true;
        }

        AdFailedParams p = GetAdFailedParams();
        if (!p.enabled) return false;

        // ② T 秒冷却内：重弹弹窗，不扣次数、不刷新冷却
        if (p.isCooldown)
        {
            ShowAdFailedPanel(false);
            return true;
        }

        // ③ 达到 C 阈值且当天还没弹过：弹假失败弹窗（开启 T），不占用视频点次数
        EnsureShopGoldDay();
        int limit = p.shopGoldVideoLimit;
        if (limit >= 0
            && AdLimitData.shopGoldUsed >= limit
            && !AdLimitData.shopGoldFakeFailDone)
        {
            MarkFakeFailDone(LimitRewordType.Coins);
            ShowAdFailedPanel(true);
            return true;
        }

        // ④ 其余情况（含 T 结束后当天已弹过假失败）：正常请求广告
        return false;
    }

    /// <summary>
    /// 商店金币视频正常观看成功后的发放入口（广告已播完，必发奖 + 必扣一次视频点次数）。
    ///
    /// ★ 2026-11-13 修正：原实现里「达到 C 阈值就 return false」会把这一次广告白吞——
    ///   既不发金币、也不扣视频点次数，表现为「冷却结束后看完广告，X/a 不减、卡片永远不置灰」。
    ///   C 阈值只是"从第几次之后开始弹假失败引导付费"，拦截放在点击前
    ///   （<see cref="TryHandleShopGoldClickAsFakeFail"/>），一旦广告真的播完就必须结算。
    /// </summary>
    /// <param name="reward">本次发放金币数（默认取 ShopGoldVideoReward=100；商品侧会按配置表 shop.csv 传入）</param>
    /// <returns>是否真的发放了金币</returns>
    public bool OnShopGoldClaimed(int reward = ShopGoldVideoReward)
    {
        // 先按自然日归一化，再做累加：跨天后计数要从 0 开始
        EnsureShopGoldDay();

        AdFailedParams p = GetAdFailedParams();
        AdLimitSaveData d = AdLimitData;

        // 广告已播完：无条件记账（已看完次数 + 视频点已用次数），保证 X/a 与置灰判断永远跟得上
        d.shopGoldUsed++;
        d.shopGoldClickUsed++;
        PersistAdLimit();

        GameDataManager.Instance.UserData.UpdateGold(reward, false, false, "商店金币视频");
        //MessageSystem.Instance.ShowTip($"+{reward} 金币");
         Debug.Log($"[Shop]OnShopGoldClaimed: 发放={reward}, 今日已看完={d.shopGoldUsed}, C阈值={p.shopGoldVideoLimit}, " +
                $"视频点={d.shopGoldClickUsed}/{GetShopGoldVideoTotalLimit()}, 已用满={IsShopGoldVideoExhausted()}");
        return true;
    }

    /// <summary>
    /// 商店金币视频正常观看成功后仅累计次数（不发放金币）。
    /// 用于 FreeGoods 商品等"由商品自身发放奖励"的视频路径，避免重复发奖。
    /// </summary>
    public void RecordShopGoldVideoWatched()
    {
        EnsureShopGoldDay();

        AdLimitSaveData d = AdLimitData;
        d.shopGoldUsed++;
        d.shopGoldClickUsed++;
        PersistAdLimit();
         Debug.Log($"[Shop]RecordShopGoldVideoWatched: 今日已看完={d.shopGoldUsed}, C阈值={GetAdFailedParams().shopGoldVideoLimit}, " +
                $"视频点={d.shopGoldClickUsed}/{GetShopGoldVideoTotalLimit()}");
    }

    /// <summary>
    /// 商店金币视频「当日首次免费领取」：不播广告，也不占用视频点次数。
    /// ★ 2026-11-17 口径变更：PropVideoTimes 第 3 位只表示「每天可看广告领取的次数」，
    ///   首次免费是额外赠送的一次，不参与限次（旧口径是"视频点 + 免费"的合计上限）。
    /// </summary>
    public void OnShopGoldFreeClaimed()
    {
        EnsureShopGoldDay();
        Debug.Log($"[Shop]OnShopGoldFreeClaimed: 首次免费不占用视频点次数，剩余={GetShopGoldVideoRemainCount()}/{GetShopGoldVideoTotalLimit()}");
    }

    // ======================= 分享奖励（F：每天分享次数上限） =======================

    public void OnShareClicked()
    {
        _shareClickedTime = DateTime.Now;
         Debug.Log($"[Shop]OnShareClicked: {_shareClickedTime:HH:mm:ss}");
    }

    /// <summary>分享奖励数额：金币</summary>
    public const int ShareGoldReward = 50;

    /// <summary>分享奖励数额：提示道具 / 复活道具</summary>
    public const int ShareToolReward = 1;

    /// <summary>
    /// 分享成功后按来源实际发放的资源数量（弹窗卡面展示用）：
    /// 商店金币 → 金币 50；提示道具 / 复活道具 → 道具 1。
    /// 必须与 <see cref="GrantShareReward"/> 发奖口径保持一致，避免卡面数字和到手不一致。
    /// </summary>
    public int GetShareRewardAmount(LimitRewordType toolType)
    {
        switch (toolType)
        {
            case LimitRewordType.Coins: return ShareGoldReward;
            case LimitRewordType.ReStartTool: return ShareToolReward;
            default: return ShareToolReward;   // 提示道具（含兜底）
        }
    }

    /// <summary>
    /// 分享成功后按来源实际发放的资源类型（与 <see cref="GrantShareReward"/> 一一对应）：
    /// 商店金币 → Coins；复活道具 → ReStartTool；其它 → Tipstool。
    /// </summary>
    public LimitRewordType GetShareRewardType(LimitRewordType toolType)
    {
        switch (toolType)
        {
            case LimitRewordType.Coins: return LimitRewordType.Coins;
            case LimitRewordType.ReStartTool: return LimitRewordType.ReStartTool;
            default: return LimitRewordType.Tipstool;
        }
    }

    /// <summary>
    /// 分享返回结算（按弹窗的触发来源发奖，2026-11-13 调整）：
    ///   - 商店金币弹窗（Coins）        → 只发金币 50；
    ///   - 提示道具弹窗（Tipstool）     → 只发提示道具 1；
    ///   - 复活道具弹窗（ReStartTool）  → 只发复活道具 1。
    /// 入口类型缺省取最近一次广告失败弹窗的来源（LastAdFailedToolType）。
    /// </summary>
    public bool OnShareReturned(bool fromBackground)
    {
        return OnShareReturned(fromBackground, _lastAdFailedToolType);
    }

    /// <summary>分享返回结算：校验每日上限/间隔，按触发来源只发对应资源。返回是否真正发奖。</summary>
    public bool OnShareReturned(bool fromBackground, LimitRewordType toolType)
    {
        EnsureShareDay();
        if (AdLimitData.shareUsed >= GetAdFailedParams().shareDailyLimit)
        {
            LogShop("OnShareReturned 跳过: 今日分享已达上限");
            return false;
        }

        if (!fromBackground)
        {
            LogShop("OnShareReturned 跳过: 非切回前台");
            return false;
        }
        if ((DateTime.Now - _shareClickedTime).TotalSeconds < ShareSuccessMinSeconds)
        {
            LogShop("OnShareReturned 跳过: 切回间隔不足3秒");
            return false;
        }

        AdLimitData.shareUsed++;
        PersistAdLimit();
        GrantShareReward(toolType);

        // 奖励改用 AwardScreen 展示（替代原先的 Toast）
        ShowShareAwardScreen(toolType);

         Debug.Log($"[Shop]OnShareReturned: 分享成功, 来源={toolType}, 今日次数={AdLimitData.shareUsed}");
        return true;
    }

    /// <summary>
    /// 按弹窗触发来源发放分享奖励（三选一，不叠加）：
    ///   商店金币 → 金币；提示道具 → 提示道具；复活道具 → 复活道具。
    /// </summary>
    private void GrantShareReward(LimitRewordType toolType)
    {
        switch (toolType)
        {
            case LimitRewordType.Coins:
                GameDataManager.Instance.UserData.UpdateGold(ShareGoldReward, false, false, "分享奖励");
                break;

            case LimitRewordType.ReStartTool:
                GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.ReStartTool, ShareToolReward, "分享奖励");
                break;

            default: // 提示道具（含兜底）
                GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.Tipstool, ShareToolReward, "分享奖励");
                break;
        }
    }

    /// <summary>
    /// 分享成功奖励弹窗：按触发来源只展示对应的一种资源
    /// （商店金币→金币 50 / 提示道具→灯泡 1 / 复活道具→复活 1）。
    /// 通过 AwardScreen.OverrideRewards 展示，不复用商店商品数据。
    /// </summary>
    private void ShowShareAwardScreen(LimitRewordType toolType)
    {
        AwardScreen.OverrideRewards = new List<RewardItem>();

        switch (toolType)
        {
            case LimitRewordType.Coins:
                AwardScreen.OverrideRewards.Add(new RewardItem { type = (int)LimitRewordType.Coins, amount = ShareGoldReward });
                break;

            case LimitRewordType.ReStartTool:
                AwardScreen.OverrideRewards.Add(new RewardItem { type = (int)LimitRewordType.ReStartTool, amount = ShareToolReward });
                break;

            default:
                AwardScreen.OverrideRewards.Add(new RewardItem { type = (int)LimitRewordType.Tipstool, amount = ShareToolReward });
                break;
        }

        Debug.Log($"[Shop] 分享成功（来源={toolType}），弹出 AwardScreen 展示奖励");
        SystemManager.Instance.ShowPanel(PanelType.AwardScreen);
    }

    // ======================= 破冰礼包策略 =======================

    private DateTime _lastBreakIcePopupTime = DateTime.MinValue;

    /// <summary>
    /// 破冰弹窗已展示次数（本地持久化，决定冷却天数 7/10/13…）。
    /// 以前只在内存里，杀进程就回到 0 → 冷却天数也跟着退回 7 天。
    /// </summary>
    private int _breakIceCountCache = -1;
    private int BreakIcePopupCount
    {
        get
        {
            if (_breakIceCountCache < 0)
                _breakIceCountCache = PlayerPrefs.GetInt(PrefBreakIceCount, 0);
            return _breakIceCountCache;
        }
        set
        {
            _breakIceCountCache = value;
            PlayerPrefs.SetInt(PrefBreakIceCount, value);
            PlayerPrefs.Save();
        }
    }

    /// <summary>
    /// 破冰主力商品：一周去广告（配置表 RemoveAdsWeek）；
    /// 渠道没建周卡时回退到定价最低的礼包（不去用终身去广告，价格过高不适合破冰）。
    /// </summary>
    private ShopDataItem ResolveBreakIcePack()
    {
        ShopDataItem pack = allShopItems.FirstOrDefault(x => x.produceNameId == ProductRemoveAdsWeekly);
        if (pack != null) return pack;

        pack = allShopItems
            .Where(x => x.price > 0 && !IsRemoveAdsProduct(x.produceNameId))
            .OrderBy(x => x.price)
            .FirstOrDefault();

        if (pack != null)
             Debug.Log($"[Shop]TryShowBreakIcePopup: 未配置 {ProductRemoveAdsWeekly}，回退最低价礼包 {pack.produceNameId}");

        return pack;
    }

    /// <summary>
    /// 读取「破碎冰块动态视频点」参数（shop_layer.csv 的 BrokenIce 列，格式 <c>S_P</c>）：
    ///   S = 开关（1 开 / 0 关）——0 时拼字玩法里本关不展示破冰视频点；
    ///   P = 满足该视频点触发条件时的触发概率（0~1，越界自动收敛，缺省 1 = 100%）。
    /// 例：<c>BrokenIce=1_0.1</c> → 开启，条件满足时 10% 概率触发。
    /// ★ 只服务于 ChessPlayArea 的破冰视频点，与「破冰礼包」主动弹窗无关。
    /// </summary>
    /// <returns>配置是否可用（分层配置未加载时返回 false，调用方按默认值处理）</returns>
    public bool TryGetBrokenIceParams(out bool enabled, out float probability)
    {
        enabled = true;
        probability = 1f;

        string raw = _layerConfig != null ? _layerConfig.brokenIce : null;
        if (string.IsNullOrEmpty(raw)) return false;

        string[] parts = raw.Split('_');
        if (parts.Length >= 1)
            enabled = parts[0].Trim() == "1";

        if (parts.Length >= 2)
        {
            float p;
            if (float.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out p))
            {
                probability = Mathf.Clamp01(p);
            }
        }

        return true;
    }

    /// <summary>去广告一天推送礼包（RemoveAdsDay == 0.9 元）专用商品；不在时返回 null（不做回退）。</summary>
    private ShopDataItem ResolveRemoveAdsDayPack()
    {
        return allShopItems.FirstOrDefault(x => x != null && x.produceNameId == ProductRemoveAdsDaily);
    }

    /// <summary>去广告一天礼包的限时时长（小时）：取配置表 limitedTime，缺失/非法时兜底 48 小时。</summary>
    private int GetRemoveAdsDayOfferHours(ShopDataItem pack)
    {
        int hours;
        if (pack != null
            && !string.IsNullOrEmpty(pack.limitedTime)
            && int.TryParse(pack.limitedTime.Trim(), out hours)
            && hours > 0)
        {
            return hours;
        }
        return RemoveAdsDayOfferDefaultHours;
    }

    /// <summary>
    /// 「去广告一天」推送礼包策略（RemoveAdsDay，0.9 元，配置限时 48 小时）。
    ///
    /// 出现条件（策划）：
    ///   1. 弹出过第一个插屏（累计插屏次数 >= 1）之后的下一次关卡通关后弹出；
    ///   2. 弹窗层级 / 顺序与「周去广告（破冰礼包）」相同（共用 GiftPopupMode.BreakIce 弹窗样式），
    ///      结算页与主页的礼包入口也与周去广告共用同一个按钮；
    ///   3. 只推送一次：本轮 48 小时限时内弹过一次后只保留入口、不再主动弹窗；48 小时结束后也不再复弹；
    ///      成交后入口立即收起。
    ///
    /// 与破冰礼包互斥：破冰礼包出现条件要求「当前没有去广告一天推送礼包处于弹出状态」，
    /// 调度顺序上先去广告一天、再破冰、最后复购。
    /// </summary>
    public bool TryShowRemoveAdsDayPopup(int interAdsCount, bool entryOnly = false)
    {
        if (!IsIaaLayer())
        {
            LogShop("TryShowRemoveAdsDayPopup 跳过: 非 IAA 层");
            return false;
        }

        // 条件 1：必须已经弹出过第一个插屏（插屏累计次数 >= 1；从 0 变 1 的那次结算之后的下一次通关生效，
        // 拼字结算的 PrepareSettlementGift 发生在本次插屏之前，天然满足「下一次通关」）
        if (interAdsCount <= 0)
        {
            LogShop("TryShowRemoveAdsDayPopup 跳过: 尚未弹出过第一个插屏");
            return false;
        }

        // 本轮限时内已成交 → 入口收起，本活动期不再展示
        if (IsRemoveAdsDayPurchasedInCurrentOffer)
        {
            if (IsRemoveAdsDayGiftCurrent)
                ClearSettlementGift("去广告一天礼包已购买，入口收起");
            LogShop("TryShowRemoveAdsDayPopup 跳过: 本轮限时内已购买去广告一天礼包");
            return false;
        }

        DateTime offerEnd = GetRemoveAdsDayOfferEndTime();

        // ★ 去广告一天礼包整个生命周期只推送一次（弹窗真正打开即记 MarkRemoveAdsDayPopupShown，永久保留）：
        //   - 本轮 48 小时限时内 → 只保留共用入口，不再自动弹窗；
        //   - 48 小时限时已过 → 不再触发新的推送，直接跳过。
        if (HasRemoveAdsDayPopupShown)
        {
            if (offerEnd == DateTime.MinValue || DateTime.Now >= offerEnd)
            {
                LogShop("TryShowRemoveAdsDayPopup 跳过: 去广告一天礼包已推送过一次（限时已结束，不再复弹）");
                return false;
            }

            if (IsRemoveAdsOwned())
            {
                LogShop("TryShowRemoveAdsDayPopup: 本轮已弹过且已拥有永久去广告 → 不出入口");
                return false;
            }

            ShopDataItem shownPack = ResolveRemoveAdsDayPack();
            if (shownPack == null)
            {
                LogShop("TryShowRemoveAdsDayPopup: 本轮已弹过，但当前没有可售去广告一天礼包 → 不出入口");
                return false;
            }

            RegisterSettlementGift(SettlementGiftKind.BreakIce, shownPack, offerEnd,
                entryVisible: true);
            LogShop($"TryShowRemoveAdsDayPopup: 已主动弹过一次（截止 {offerEnd:yyyy-MM-dd HH:mm}）" +
                    $"→ 只登记共用入口，不再自动弹窗（礼包={shownPack.produceNameId}）");
            return true;
        }

        // 主页只补登记已弹过窗的本轮入口，不提前触发新的推送
        if (entryOnly)
        {
            LogShop("TryShowRemoveAdsDayPopup: 主页补登记未命中（去广告一天礼包尚未弹过）");
            return false;
        }

        if (IsExclusivePopupShowing())
        {
            LogShop("TryShowRemoveAdsDayPopup 跳过: 已有互斥弹窗在展示");
            return false;
        }

        if (IsSettlementOtherPopupShowing())
        {
            SuppressSettlementGiftPopup("结算页会弹更优先的弹窗（去广告一天）");
        }

        // 已拥有去广告（永久 / 限时生效中）不弹
        if (IsRemoveAdsOwned() || IsRemoveAdsActive())
        {
            LogShop($"TryShowRemoveAdsDayPopup 跳过: 已拥有去广告(永久={IsRemoveAdsOwned()}, 限时生效={IsRemoveAdsActive()})");
            return false;
        }

        ShopDataItem pack = ResolveRemoveAdsDayPack();
        if (pack == null)
        {
            LogShop($"TryShowRemoveAdsDayPopup 跳过: 商店表未配置 {ProductRemoveAdsDaily}");
            return false;
        }

        DateTime endTime = DateTime.Now.AddHours(GetRemoveAdsDayOfferHours(pack));

        if (!_settlementGiftPopupSuppressed)
        {
            _removeAdsDayPopupCommitPending = true;
            LogShop("TryShowRemoveAdsDayPopup: 本次预登记已排队弹窗，48 小时限时与已弹标记等弹窗真正打开后再记账");
        }
        else
        {
            LogShop("TryShowRemoveAdsDayPopup: 本次结算不弹窗（被更优先弹窗占位）→ 不记账");
        }

        // 共用破冰礼包登记槽位与弹窗层级（GiftPopupMode.BreakIce）
        ShowSettlementGift(SettlementGiftKind.BreakIce, pack, endTime);

        LogShop($"TryShowRemoveAdsDayPopup: 展示去广告一天礼包 {pack.produceNameId}, " +
                $"限时截止={endTime:yyyy-MM-dd HH:mm}");
        return true;
    }

    /// <summary>
    /// 破冰礼包策略。
    /// ★ 2026-11-21 口径：同一个活动期内只主动弹一次；之后结算只登记入口按钮，不再自动弹窗。
    /// </summary>
    /// <param name="interAdsCount">已成功播放的插屏累计次数（存档持久化）</param>
    /// <param name="entryOnly">
    /// true = 只登记入口按钮、不弹窗、不消耗弹窗次数与冷却（主页进场判定用）。
    /// false = 结算页正常流程（登记 + 弹窗）。
    /// </param>
    public bool TryShowBreakIcePopup(int interAdsCount, bool entryOnly = false)
    {
        // ★ 注意：破冰礼包与 shop_layer.csv 的 BrokenIce 列**无关**。
        //   BrokenIce（S_P）只控制「拼字玩法里的破碎冰块动态视频点」（见 ChessPlayArea.IceBreak），
        //   以前这里误读 bi[0] 当开关，会让视频点的开关顺带关掉破冰礼包，已移除。
        if (!IsIaaLayer())
        {
            LogShop("TryShowBreakIcePopup 跳过: 非 IAA 层");
            return false;
        }

        // ★ 出现条件（新增）：当前没有「去广告一天」推送礼包处于弹出状态，否则破冰礼包不出现
        if (IsRemoveAdsDayGiftPopupShowing)
        {
            LogShop("TryShowBreakIcePopup 跳过: 当前有去广告一天推送礼包正在弹出");
            return false;
        }

        if (interAdsCount <= 3)
        {
             Debug.Log($"[Shop]TryShowBreakIcePopup 跳过: 累计插屏={interAdsCount} <= 3");
            return false;
        }

        // ★ 需求（2026-11-21）：破冰礼包买过之后入口立即收起，本轮活动期内也不再重新登记 / 不再弹窗。
        //   购买当时的即时隐藏见 ShopManager.OnPackPurchased；这里管「后续每次结算 / 进主页」不再复活入口。
        if (IsBreakIcePurchasedInCurrentOffer)
        {
            if (CurrentSettlementGift == SettlementGiftKind.BreakIce)
                ClearSettlementGift("破冰礼包已购买，入口收起");
            LogShop("TryShowBreakIcePopup 跳过: 本轮活动期已购买破冰礼包");
            return false;
        }

        // 破冰冷却：从「上次弹窗倒计时结束」起算（策划口径，与复购/升层一致）
        //   - 倒计时还没结束 → 本活动期已经主动弹过一次；
        //   - 倒计时结束后 N 天内（N = 7/10/13 递增）→ 冷却中；
        //   - 无倒计时（非周末/节假日弹出的情况）→ 退化为从弹窗那一刻算，保持原行为。
        int cooldownDays = BreakIceCooldownBaseDays + BreakIcePopupCount * BreakIceCooldownStepDays;
        DateTime lastCooldownStart = GetBreakIceCooldownStart();

        // ★ 兜底：「有冷却起点」不等于「弹窗真的弹过」。
        //   旧版在预登记阶段就写冷却起点，如果那次弹窗被插屏/其它弹窗/玩家点下一关取消掉，
        //   本地就留下"已弹过"的脏数据 → 这一整轮活动期都只出按钮、不再弹窗。
        //   这里要求「结束页确实弹过窗」才算处于本活动期的后续展示期，脏数据会自动恢复成可弹状态。
        bool inOfferCountdown = lastCooldownStart != DateTime.MinValue
                                && DateTime.Now < lastCooldownStart
                                && HasBreakIcePopupShown;

        if (lastCooldownStart != DateTime.MinValue && DateTime.Now < lastCooldownStart && !HasBreakIcePopupShown)
        {
             Debug.Log($"[Shop]TryShowBreakIcePopup: 发现历史脏数据（冷却起点={lastCooldownStart:yyyy-MM-dd HH:mm}，" +
                      $"但结束页从未真正弹过窗）→ 视为未弹过，重新走弹窗流程");
        }

        // ★ 2026-11-21 口径补充：本活动期已经主动弹过一次 → 后续结算**只保留入口按钮，不再主动弹窗**。
        //   旧实现在这段倒计时里每关都走 ShowSettlementGift，六边形玩法通关频繁时表现为「通关必弹礼包」。
        //   入口照旧登记（玩家从结算页/主页按钮点开仍可复购，活动期内可反复购买），只是不再自动弹。
        if (inOfferCountdown)
        {
            // 永久去广告仍然拦（周卡对它没有意义）；「限时去广告生效中」不拦（活动期内可继续叠加时长）
            if (IsRemoveAdsOwned())
            {
                LogShop("TryShowBreakIcePopup: 本活动期已弹过且已拥有永久去广告 → 不出入口");
                return false;
            }

            ShopDataItem shownPack = ResolveBreakIcePack();
            if (shownPack == null)
            {
                LogShop("TryShowBreakIcePopup: 本活动期已弹过，但当前没有可售破冰礼包 → 不出入口");
                return false;
            }

            RegisterSettlementGift(SettlementGiftKind.BreakIce, shownPack, lastCooldownStart, entryVisible: true);
            LogShop($"TryShowBreakIcePopup: 本活动期已主动弹过一次（倒计时截止 {lastCooldownStart:yyyy-MM-dd HH:mm}）" +
                    $"→ 只登记入口，不再自动弹窗（礼包={shownPack.produceNameId}）");
            return true;
        }

        // 【弹窗条件 5】当前时间必须 ∈ 周末 或 节假日 —— 硬条件。
        // 旧逻辑是「非周末/节假日时 30% 随机放行」，导致 2026-11-09（周一）也弹了破冰礼包；
        // 策划口径是非周末/节假日不弹（周末/节假日的判定见 ShopManager_HolidayWeekend.IsHolidayOrWeekend）。
        if (!IsHolidayOrWeekend())
        {
             Debug.Log($"[Shop]TryShowBreakIcePopup 跳过: 今天({DateTime.Now:yyyy-MM-dd} {DateTime.Now.DayOfWeek})不是周末/节假日");
            return false;
        }

        // 已有互斥弹窗在展示时不叠加（注意：结算页本身是 UpPopPanel，不能直接用 IsPanelTypeShowing）
        // 主页「只登记入口」不弹窗，不需要看当前有没有别的弹窗
        if (!entryOnly && IsExclusivePopupShowing())
        {
            LogShop("TryShowBreakIcePopup 跳过: 已有互斥弹窗在展示");
            return false;
        }

        // 条件3：结算页其它弹窗（插屏 / 每日连胜 / 灯笼结算 / 新手奖励进度 / 锦鲤竞速开始 等）
        //   ★ 这些更优先的弹窗会弹时：破冰礼包「不弹窗，也不登记入口」（需求 2026-11-21）——
        //     入口只属于"弹窗真的弹出来过"的那一次结算。
        if (!entryOnly && IsSettlementOtherPopupShowing())
        {
            SuppressSettlementGiftPopup("结算页会弹更优先的弹窗（破冰）");
        }

        // 已拥有去广告（永久 / 限时生效中）都不弹
        if (IsRemoveAdsOwned() || IsRemoveAdsActive())
        {
             Debug.Log($"[Shop]TryShowBreakIcePopup 跳过: 已拥有去广告(永久={IsRemoveAdsOwned()}, 限时生效={IsRemoveAdsActive()})");
            return false;
        }

        if (lastCooldownStart != DateTime.MinValue
            && DateTime.Now.Subtract(lastCooldownStart).TotalDays < cooldownDays)
        {
             Debug.Log($"[Shop]TryShowBreakIcePopup 跳过: 冷却中（上次倒计时结束={lastCooldownStart:yyyy-MM-dd HH:mm}，" +
                    $"已过 {DateTime.Now.Subtract(lastCooldownStart).TotalDays:F1} 天，需满 {cooldownDays} 天）");
            return false;
        }

        // 破冰主力商品：一周去广告（配置表 RemoveAdsWeek）
        ShopDataItem pack = ResolveBreakIcePack();

        if (pack == null)
        {
             Debug.Log($"[Shop]TryShowBreakIcePopup 跳过: 未找到 {ProductRemoveAdsWeekly} 且无可用回退礼包");
            return false;
        }

        // 限时 = 本次连续周末或节假日区间（本活动期已弹过的情况上面已提前返回）
        DateTime endTime = GetCurrentHolidayEndTime();

        // 新一轮：累计次数 +1，并记录本轮冷却起点（倒计时结束时间）
        // ★ 本次结算只登记入口、不弹窗（被更优先的结算页弹窗占位）→ 不消耗弹窗次数/冷却，
        //   等下一次没有抢占弹窗的结算再正常弹。
        // ★ 主页「只登记入口」（entryOnly）同样不消耗：进主页不该把破冰的弹窗次数用掉。
        // ★ 2026-11-23：这里不再直接记账，只置「待记账」标记。
        //   预登记 → 1.2s 后弹窗之间还可能被插屏让位 / 其它结算弹窗 / 玩家点下一关取消，
        //   提前写盘会留下"没弹过却已消耗次数+冷却"的脏数据，导致之后整轮活动期只出按钮不弹窗。
        //   真正记账在 OpenSettlementGiftPopup() → CommitBreakIcePopupStateOnShow()。
        if (entryOnly)
        {
            LogShop("TryShowBreakIcePopup: 主页只登记入口 → 不消耗弹窗次数与冷却");
        }
        else if (!_settlementGiftPopupSuppressed)
        {
            _breakIcePopupCommitPending = true;
            LogShop("TryShowBreakIcePopup: 本次预登记已排队弹窗，次数与冷却等弹窗真正打开后再记账");
        }
        else
        {
            LogShop("TryShowBreakIcePopup: 本次结算不弹窗（被更优先弹窗占位）→ 不消耗弹窗次数与冷却");
        }

        // 登记到「结算页礼包」并弹窗：结算页的破冰礼包按钮据此显示，关掉弹窗也能再打开
        if (entryOnly)
        {
            RegisterSettlementGift(SettlementGiftKind.BreakIce, pack, endTime);
             Debug.Log($"[Shop]TryShowBreakIcePopup: 主页只登记破冰入口 {pack.produceNameId}，" +
                    $"限时截止={(endTime == DateTime.MinValue ? "无" : endTime.ToString("yyyy-MM-dd HH:mm"))}");
        }
        else
        {
            ShowSettlementGift(SettlementGiftKind.BreakIce, pack, endTime);
        }

         Debug.Log($"[Shop]TryShowBreakIcePopup: 展示破冰礼包 {pack.produceNameId}, 累计次数={BreakIcePopupCount}, " +
                $"下次冷却={BreakIceCooldownBaseDays + BreakIcePopupCount * BreakIceCooldownStepDays}天" +
                $"（从倒计时结束 {endTime:yyyy-MM-dd HH:mm} 起算）, " +
                $"限时截止={(endTime == DateTime.MinValue ? "无" : endTime.ToString("yyyy-MM-dd HH:mm"))}");
        return true;
    }

    // ======================= 复购/升层策略（bug54） =======================

    /// <summary>弹窗门槛：玩家持有金币 &lt; 200 才弹（需求·弹窗条件 6）</summary>
    private const long RepurchaseMaxGold = 200;

    /// <summary>金币 &lt; 100 时才按「支付调起次数最多」选包（需求·弹出礼包 3）</summary>
    private const long RepurchaseLowGoldThreshold = 100;

    /// <summary>基准价：MAX(A, 10)</summary>
    private const float RepurchaseMinBasePrice = 10f;

    /// <summary>
    /// 结算页「复购/升层礼包」弹窗（IAP 层）。
    ///
    /// 弹窗条件（策划）：
    ///   1. 用户属于任意 IAP 层；
    ///   2. 关卡通关、结算时（由 TryShowSettlementGiftPopup 调用）；
    ///   3. 结算页没有其它弹窗（插屏 / 七日胜利 / 灯明心悟（LimitTimeScreen）/ 新手奖励进度（项目暂无）/ 锦鲤竞速开始 等）；
    ///   4. 当前是周末或节假日；
    ///   5. 弹窗冷却：同一个活动期内**只主动弹一次**（弹过之后本次活动的后续结算不再主动弹，
    ///      但结算页的「限时折扣」按钮整个活动期都保留，见 RegisterRepurchaseSettlementButton）；
    ///      活动（倒计时）结束后满 7 天才会有新的弹窗。
    ///   6. 金币 &lt; 200。
    ///
    /// 弹出哪一款（★ 策划口径 2026-11-21 修订）：
    ///   <b>前提</b>：必须存在「最近一次成功购买的礼包 A」（type=2，不含金币商品和两个去广告）。
    ///     没有 A → <b>不弹</b>；A 已限购售罄 → <b>不弹</b>。
    ///   1. 金币 &lt; 100，且存在「价格 &gt; MAX(A,10)」的可售礼包（排除有限购次数的礼包和节日活动礼包）
    ///      → 弹<b>支付调起次数最多</b>的那款；次数并列 → 取价格最低的；
    ///   2. 金币 &lt; 100，但更贵的礼包都没被点击过（调起次数全 0）→ 回落弹 A；
    ///   3. 金币 ≥ 100，或不存在价格更高的可售礼包 → 弹 A 的优惠款；
    ///   4. 优惠款 = 加量不加价（额外金币 = 取整(礼包金币价值 × 10%)，显示在 GiftAddItem 里）；
    ///   5. 限时 = 本次连续周末 / 节假日结束时间。
    ///
    /// ★ bug54 根因：A / 调起次数 / 上次弹窗时间以前都是运行时字段，杀进程就丢 → 条件永远凑不齐；
    ///   且没有「周末或节假日」这一条、选了「升档礼包（giftType+1）」而不是策划要求的调起次数规则、限时也没设。
    /// </summary>
    /// <param name="entryOnly">
    /// true = 只登记入口按钮、不弹窗、不记「本活动期已弹过」（主页进场判定用）。
    /// false = 结算页正常流程（登记 + 弹窗）。
    /// </param>
    public bool TryShowRepurchasePopup(ShopDataItem lastPurchasedPack, bool entryOnly = false)
    {
        LogShop("========== 复购礼包判定开始 ==========");

        // 兼容旧调用方：外部传进来的礼包A作为兜底（本地记录优先）
        if (lastPurchasedPack != null) _lastPurchasedPack = lastPurchasedPack;

        // 条件1：只对 IAP 层推（IAA 层走破冰礼包）
        if (IsIaaLayer())
        {
             Debug.Log($"[Shop] 结算礼包 复购 TryShowRepurchasePopup 跳过: 当前是 IAA 层（{GetCurrentUserLayer()}）");
            return false;
        }

        // ★ 需求（2026-12-07）：复购礼包活动期间只能买一次 —— 成交后本活动期不再登记入口、不再弹窗。
        //   购买当时的即时收起见 OnPackPurchased；这里管「后续每次结算 / 进主页」不把入口复活。
        if (IsRepurchasePurchasedInCurrentOffer)
        {
            if (CurrentSettlementGift == SettlementGiftKind.Repurchase)
                ClearSettlementGift("复购礼包已购买，入口收起");
            LogShop("结算礼包 复购 TryShowRepurchasePopup 跳过: 本轮活动期已购买复购礼包");
            return false;
        }

        // 条件4：只在周末 / 节假日弹
        if (!IsHolidayOrWeekend())
        {
             Debug.Log($"[Shop] 结算礼包 复购 TryShowRepurchasePopup 跳过: 今天既不是周末也不是节假日（{DateTime.Now:yyyy-MM-dd dddd}）");
            return false;
        }

        // 条件5 的「本次展示期」判定提前到这里：Now < 上次倒计时结束 = 本活动期已经主动弹过一次。
        // ★ 新口径（2026-11-08）：同一个活动期内**只主动弹一次**，之后不再主动弹出；
        //   但活动期间结算页的「限时折扣（复购）」按钮要一直保留（玩家想买随时能点开）。
        DateTime lastPopupEndTime = GetRepurchaseLastPopupEndTime();
        // ★ 兜底（与破冰同口径）：「有倒计时结束时间」不等于「弹窗真的弹过」。
        //   旧版在预登记阶段就写这两个值，如果那次弹窗被插屏/其它弹窗/玩家点下一关取消掉，
        //   本地就留下"已弹过"的脏数据 → 这一整轮活动期都只出按钮、不再弹窗。
        //   这里要求「结束页确实弹过复购弹窗」才算处于本活动期的后续展示期，脏数据自动恢复成可弹状态。
        bool inOfferCountdown = lastPopupEndTime != DateTime.MinValue
                                && DateTime.Now < lastPopupEndTime
                                && HasRepurchasePopupShown;

        if (lastPopupEndTime != DateTime.MinValue && DateTime.Now < lastPopupEndTime && !HasRepurchasePopupShown)
        {
             Debug.Log($"[Shop] 结算礼包 复购: 发现历史脏数据（倒计时结束={lastPopupEndTime:yyyy-MM-dd HH:mm}，" +
                      $"但结束页从未真正弹过窗）→ 视为未弹过，重新走弹窗流程");
        }

        if (inOfferCountdown)
        {
            RegisterRepurchaseSettlementButton(lastPopupEndTime);
            return true;
        }

        // 条件6：金币 < 200
        long gold = GetPlayerGold();
        if (gold >= RepurchaseMaxGold)
        {
             Debug.Log($"[Shop] 结算礼包 复购 TryShowRepurchasePopup 跳过: 金币={gold} >= {RepurchaseMaxGold}");
            return false;
        }

        // 条件3：结算页其它弹窗（插屏 / 每日连胜 / 灯笼结算 / 新手奖励进度 / 锦鲤竞速开始 等）
        //   ★ 这些更优先的弹窗会弹时：复购礼包「不弹窗，也不登记入口」（需求 2026-11-21）——
        //     入口只属于"弹窗真的弹出来过"的那一次结算。
        if (!entryOnly && IsSettlementOtherPopupShowing())
        {
            SuppressSettlementGiftPopup("结算页会弹更优先的弹窗（复购）");
        }

        // 条件5：弹窗冷却（策划口径：从「上次弹窗倒计时结束」开始算 7 天）
        //   - 倒计时结束后 7 天内 → 冷却中，不弹（这时候也不给按钮，活动已经结束）；
        //   - 倒计时结束后满 7 天 → 可以出新的弹窗。
        if (lastPopupEndTime != DateTime.MinValue
            && DateTime.Now.Subtract(lastPopupEndTime).TotalDays < RepurchaseCooldownDays)
        {
             Debug.Log($"[Shop] 结算礼包 复购 TryShowRepurchasePopup 跳过: 冷却中（上次倒计时结束={lastPopupEndTime:yyyy-MM-dd HH:mm}，" +
                    $"已过 {DateTime.Now.Subtract(lastPopupEndTime).TotalDays:F1} 天，需满 {RepurchaseCooldownDays} 天）");
            return false;
        }

        // 基准礼包 A：最近一次完成购买的商店礼包（本地记录，排除金币商品/去广告）。
        ShopDataItem a = GetRepurchaseBasePack();

        // ★ 前提（策划 2026-11-21 新增）：必须存在「最近一次成功购买的礼包 A」（type=2，排除金币商品和两个去广告）。
        //   从没成功买过礼包 → 复购不弹。以前这里会退化成「按调起次数推一款玩家从没买过的礼包」。
        if (a == null)
        {
            LogShop(" 结算礼包 复购 TryShowRepurchasePopup 跳过: 没有成功购买过的礼包A（非去广告礼包）→ 不弹");
            return false;
        }

        // A 已经限购售罄 → 它自己买不了了；按策划口径「A 售罄则不弹」，不再退化成调起次数规则
        if (IsLimitedOut(a))
        {
            LogShop($" 结算礼包 复购 TryShowRepurchasePopup 跳过: 礼包A={a.produceNameId} 已售罄 → 不弹");
            return false;
        }

        float basePrice = Mathf.Max(a.price, RepurchaseMinBasePrice);

        // 候选：价格 > MAX(A,10) 的可售礼包（排除限购次数礼包 / 节日活动礼包 / 去广告）
        List<ShopDataItem> candidates = BuildRepurchaseCandidates(basePrice);

        LogShop($" 结算礼包 [复购] 礼包A={a.produceNameId}(price={a.price})，基准价={basePrice}，金币={gold}，" +
                $"候选={candidates.Count} 个：[{string.Join(", ", candidates.Select(x => $"{x.produceNameId}({x.price}/调起{GetPayInvokeCount(x.produceNameId)}次)"))}]");

        // 走到这里说明本活动期还没弹过（inOfferCountdown 已在上面 return）→ 正常选包 + 主动弹窗
        ShopDataItem chosen = PickRepurchasePack(a, candidates, gold);
        // 限时 = 本次连续周末 / 节假日结束时间
        DateTime endTime = GetCurrentHolidayEndTime();

        if (chosen == null)
        {
            LogShop(" 结算礼包 复购 TryShowRepurchasePopup 跳过: 选包结果为空");
            return false;
        }

        // 优惠款：加量不加价（额外金币 = 取整(礼包金币价值 V × 10%)）
        int bonusGold = Mathf.RoundToInt(chosen.coinValue * 0.1f);

        if (entryOnly)
        {
            // 主页只登记入口：不弹窗、不记「本活动期已弹过」/冷却起点，玩家点入口时再打开弹窗
            RegisterSettlementGift(SettlementGiftKind.Repurchase, chosen.DeepCopy(), endTime, bonusGold, chosen.produceNameId);
             Debug.Log($"[Shop] 结算礼包 复购 主页只登记入口 chosen={chosen.produceNameId}, 加赠金币={bonusGold}, " +
                    $"限时截止={endTime:yyyy-MM-dd HH:mm:ss}");
            return true;
        }

        ShowRepurchasePopup(chosen, a, bonusGold, endTime);
        return true;
    }

    /// <summary>
    /// 复购候选礼包池：type=2、非去广告、未售罄、非活动礼包、不限购；要求价格 <b>严格大于</b> MAX(A,10)。
    ///
    /// 需求·弹出礼包 3：「存在价格 &gt; A 的礼包（排除有限购次数的礼包和节日活动礼包）」——
    /// 基准取 MAX(A,10)（需求·弹出礼包 2 的统计口径），用 &gt; 而不是 &gt;=，A 自己正好等于基准价会被自然排除。
    /// </summary>
    private List<ShopDataItem> BuildRepurchaseCandidates(float basePrice)
    {
        return shopItems
            .Where(x => x != null && x.type == 2
                        && x.price > basePrice
                        && !IsRemoveAdsProduct(x.produceNameId)
                        && !IsLimitedOut(x)
                        && !IsActivityPack(x)
                        && x.limited == 0)
            .OrderBy(x => x.price)
            .ToList();
    }

    /// <summary>
    /// 本活动期复购弹窗已经主动弹过一次 → 之后的结算只登记「限时折扣」按钮，<b>不再主动弹窗</b>。
    /// 礼包沿用上次展示的那款；它已经卖完就换一款（只换展示，不动倒计时/冷却）。
    /// </summary>
    private void RegisterRepurchaseSettlementButton(DateTime offerEndTime)
    {
        ShopDataItem offer = GetRepurchaseLastOfferPack();
        if (offer != null && IsLimitedOut(offer))
        {
             Debug.Log($"[Shop] 结算礼包 复购 上次展示的 {offer.produceNameId} 已售罄 → 换一款给结算页按钮（不弹窗）");
            offer = null;
        }

        if (offer == null)
        {
            ShopDataItem a = GetRepurchaseBasePack();

            // 前提：必须有成功购买过的礼包 A；A 限购售罄则不弹（策划口径）→ 按钮也不给
            if (a == null)
            {
                LogShop("[Shop] 结算礼包 复购 没有成功购买过的礼包A → 结算页不显示复购按钮");
                ClearSettlementGift("没有成功购买过的礼包A");
                return;
            }
            if (IsLimitedOut(a))
            {
                LogShop($"[Shop] 结算礼包 复购 礼包A={a.produceNameId} 已售罄 → 结算页不显示复购按钮");
                ClearSettlementGift("礼包A已售罄");
                return;
            }

            float basePrice = Mathf.Max(a.price, RepurchaseMinBasePrice);
            offer = PickRepurchasePack(a, BuildRepurchaseCandidates(basePrice), GetPlayerGold());
            if (offer != null) SaveRepurchaseOfferPack(offer.produceNameId);
        }

        if (offer == null)
        {
            LogShop("[Shop] 结算礼包 复购 本活动已展示过，但已无可用礼包 → 结算页不显示复购按钮");
            ClearSettlementGift("复购无可用礼包");
            return;
        }

        // 优惠款：加量不加价（额外金币 = 取整(礼包金币价值 V × 10%)），与主动弹窗口径一致
        int bonusGold = Mathf.RoundToInt(offer.coinValue * 0.1f);
        ShopDataItem display = offer.DeepCopy();

        // ★ 只登记不弹窗（ShowSettlementGift 才会 OpenSettlementGiftPopup）
        RegisterSettlementGift(SettlementGiftKind.Repurchase, display, offerEndTime, bonusGold, offer.produceNameId);

         Debug.Log($"[Shop] 结算礼包 复购 本活动已主动弹过 → 不再弹出，仅保留结算页按钮: {offer.produceNameId}, " +
                $"加赠金币={bonusGold}, 限时截止={offerEndTime:yyyy-MM-dd HH:mm:ss}");
    }

    /// <summary>
    /// 选包（策划口径 2026-11-21 修订）：
    ///   <b>前提</b>：必须存在「最近一次成功购买的礼包 A」（type=2，排除金币商品和两个去广告）。
    ///     从没成功买过礼包 → 复购<b>不弹</b>（以前会退化成按调起次数推一款没买过的礼包）。
    ///   1. 金币 &lt; 100 且存在「价格 &gt; MAX(A,10)」的可售礼包 → 挑<b>支付调起次数最多</b>的那款；
    ///      次数并列 → 取<b>价格最低</b>的；
    ///   2. 金币 &lt; 100 但更贵的礼包都<b>没被点击过</b>（调起次数全 0）→ 回落弹 A；
    ///   3. 金币 ≥ 100 / 没有更贵的可售礼包 → 弹 A 的优惠款。
    /// </summary>
    private ShopDataItem PickRepurchasePack(ShopDataItem a, List<ShopDataItem> candidates, long gold)
    {
        // ★ 前提（新增）：必须有成功购买过的礼包 A
        if (a == null)
        {
            LogShop(" [Shop] 结算礼包 复购 没有成功购买过的礼包A（非去广告礼包）→ 不弹");
            return null;
        }

        // ★ 金币 < 100 且存在价格 > MAX(A,10) 的可售礼包 → 优先推「调起次数最多」的那款
        if (gold < RepurchaseLowGoldThreshold && candidates != null && candidates.Count > 0)
        {
            int maxInvoke = 0;
            for (int i = 0; i < candidates.Count; i++)
                maxInvoke = Mathf.Max(maxInvoke, GetPayInvokeCount(candidates[i].produceNameId));

            if (maxInvoke > 0)
            {
                // 次数并列 → 价格最低
                ShopDataItem picked = candidates
                    .Where(x => GetPayInvokeCount(x.produceNameId) == maxInvoke)
                    .OrderBy(x => x.price)
                    .FirstOrDefault();

                 Debug.Log($"[Shop] 结算礼包 复购 金币={gold} < {RepurchaseLowGoldThreshold} 且存在 {candidates.Count} 个更贵礼包 → " +
                        $"取调起次数最多({maxInvoke})的礼包：{picked?.produceNameId}(price={picked?.price})");
                return picked ?? a;
            }

            LogShop($"[Shop] 结算礼包 复购 金币={gold} < {RepurchaseLowGoldThreshold}，{candidates.Count} 个更贵礼包都没有调起记录 → 回落弹礼包A");
        }
        else
        {
            LogShop(gold >= RepurchaseLowGoldThreshold
                ? $"[Shop] 结算礼包 复购 金币={gold} ≥ {RepurchaseLowGoldThreshold} → 弹礼包A的优惠款"
                : "[Shop] 结算礼包 复购 没有价格更高的可售礼包 → 弹礼包A的优惠款");
        }

        // 兜底：弹 A 的优惠款
        Debug.Log($"[Shop] 结算礼包 复购 弹最近一次成功购买礼包的优惠款：{a.produceNameId}(price={a.price})");
        return a;
    }

    #region GM：强制展示复购礼包

    /// <summary>
    /// GM（调试菜单）：直接弹出「复购礼包」弹窗（AdsDiscountScreen），
    /// <b>忽略</b>用户层 / 金币 &lt; 200 / 周末节假日 / 活动期冷却 / 本活动期已购买 等全部业务条件。
    ///
    /// 选包顺序（只为保证 GM 一定弹得出来）：
    ///   1. 最近一次成功购买的礼包 A（GetRepurchaseBasePack）；
    ///   2. 没有购买记录 / A 已售罄 → 商店表里第一款可售的 type=2 礼包（排除去广告、限购售罄、活动礼包）；
    ///   3. 还找不到 → 任意一款可售礼包。
    /// 优惠款：按正常口径「加量不加价」（额外金币 = 取整(礼包金币价值 × 10%)）。
    /// 限时：本次周末 / 节假日结束时间；不在活动期则给 24 小时，避免倒计时显示成 0。
    /// </summary>
    public bool DebugShowRepurchasePopup()
    {
        if (shopItems == null || shopItems.Count == 0)
        {
            Debug.LogWarning("[Shop][GM] 商店商品表还没加载完，无法弹复购礼包");
            return false;
        }

        // 礼包 A：优先真实购买记录，其次任一可售礼包（GM 兜底）
        ShopDataItem a = GetRepurchaseBasePack();
        if (a == null || IsLimitedOut(a))
        {
            a = shopItems.FirstOrDefault(x => x != null && x.type == 2
                                              && !IsRemoveAdsProduct(x.produceNameId)
                                              && !IsLimitedOut(x)
                                              && !IsActivityPack(x))
                ?? shopItems.FirstOrDefault(x => x != null && !IsLimitedOut(x));
        }

        if (a == null)
        {
            Debug.LogWarning("[Shop][GM] 商店里没有可用的礼包，无法弹复购礼包");
            return false;
        }

        // 候选与选包都按线上口径走（PickRepurchasePack），GM 只跳过前置条件，不改选包结果：
        //   金币 < 100 → 取调起次数最多的候选（无记录则弹 A）；否则 / 候选为空 → 弹 A 的优惠款。
        float basePrice = Mathf.Max(a.price, RepurchaseMinBasePrice);
        List<ShopDataItem> candidates = BuildRepurchaseCandidates(basePrice);
        ShopDataItem chosen = PickRepurchasePack(a, candidates, GetPlayerGold()) ?? a;

        int bonusGold = Mathf.RoundToInt(chosen.coinValue * 0.1f);

        DateTime endTime = GetCurrentHolidayEndTime();
        if (endTime == DateTime.MinValue || endTime <= DateTime.Now)
            endTime = DateTime.Now.AddDays(1);

        // 清掉上一次结算可能残留的「本次不弹窗」标记，否则 ShowSettlementGift 会直接 return
        _settlementGiftPopupSuppressed = false;
        _settlementGiftSuppressReason = null;

        Debug.Log($"[Shop][GM] 强制展示复购礼包: A={a.produceNameId}, chosen={chosen.produceNameId}, " +
                  $"price={chosen.price}, 加赠金币={bonusGold}, 限时截止={endTime:yyyy-MM-dd HH:mm:ss}");

        ShowRepurchasePopup(chosen, a, bonusGold, endTime);
        return true;
    }

    #endregion

    /// <summary>展示复购弹窗：展示用副本里补一条加赠金币，真实商品数据不动，加赠只在成交那一单发放。</summary>
    private void ShowRepurchasePopup(ShopDataItem pack, ShopDataItem basePack, int bonusGold, DateTime endTime)
    {
        if (pack == null) return;

        ShopDataItem display = pack.DeepCopy();
        // 展示副本保持礼包原始内容（7 个就是 7 个）；
        // 加赠金币不塞进 productContent，由 AdsDiscountScreen 的 GiftAddItem 单独展示

        // 记录「本次展示」：冷却从倒计时结束开始算（策划口径），并记住这款礼包，
        // 倒计时未结束时下次结算继续展示同一款。
        // ★ 本次结算只登记入口、不弹窗（被更优先的结算页弹窗占位）→ 不算「本活动期已弹过」，
        //   下次没有抢占弹窗的结算仍然可以正常弹。
        // ★ 2026-11-23：这里不再直接写盘，只置「待记账」标记。
        //   预登记 → 1.2s 后弹窗之间还可能被插屏让位 / 其它结算弹窗 / 玩家点下一关取消，
        //   提前写盘会留下"没弹过却已记成弹过"的脏数据，之后整轮活动期只出按钮不弹窗。
        //   真正记账在 OpenSettlementGiftPopup() → CommitRepurchasePopupStateOnShow()。
        if (!_settlementGiftPopupSuppressed)
        {
            _repurchasePopupCommitPending = true;
            LogShop("结算礼包 复购: 本次预登记已排队弹窗，活动期展示记录等弹窗真正打开后再记账");
        }
        else
        {
            LogShop("[Shop] 结算礼包 复购 本次结算不弹窗（被更优先弹窗占位）→ 不记「本活动期已弹过」");
        }

        // 登记到「结算页礼包」（结算页的限时折扣礼包按钮据此显示），并弹出 AdsDiscountScreen
        // （展示用副本 + 加赠金币都由 ShowSettlementGift/OpenSettlementGiftPopup 写进 pending 数据）
        ShowSettlementGift(SettlementGiftKind.Repurchase, display, endTime, bonusGold, pack.produceNameId);

         Debug.Log($"[Shop] 结算礼包 复购 TryShowRepurchasePopup: 展示复购礼包 A={basePack?.produceNameId}, chosen={pack.produceNameId}, " +
                $"price={pack.price}, 加赠金币={bonusGold}(coinValue={pack.coinValue}), " +
                $"限时截止={endTime:yyyy-MM-dd HH:mm:ss}, 当前金币={GetPlayerGold()}");
    }

    /// <summary>
    /// 结算页是否有「不能同时弹复购礼包」的其它界面。
    ///
    /// 需求第 3 条（结算页不弹的几类）与本项目界面对应关系：
    ///   1. 插屏                      → AdRuleManager.IsInterstitialShowing
    ///   2. 每日连胜 / 七日胜利        → PanelType.SignWinScreen / SignAwardScreen / SevenSignScreen
    ///   3. 灯笼结算（限时活动页）     → PanelType.LimitTimeScreen
    ///   4. 新手奖励活动进度弹窗      → PanelType.BeginnerBonusPanel
    ///   5. 锦鲤竞速活动开始弹窗      → PanelType.CompetitionStart（同族 DashCompetition / MatchSuccess / CompetitionFail / CompetitionHelp）
    ///
    /// 判定分两层：
    ///   A. 正在展示的界面（PanelIsShowing / 插屏状态）—— 兜底，任何调用方都拦得住；
    ///   B. 本轮结算页「稍后会自动弹」的界面（预测）—— 因为礼包在结算页出来 1.2s 就弹，
    ///      而上面这些弹窗往往在更后面才出，只靠 A 会来不及。
    ///
    /// 命中会打日志说明被谁挡住，方便按实际表现增删。
    /// </summary>
    private bool IsSettlementOtherPopupShowing()
    {
        if (SystemManager.Instance == null) return false;

        // 1. 插屏广告（不是 Panel，单独取广告规则状态）
        if (AdRuleManager.Instance != null && AdRuleManager.Instance.IsInterstitialShowing)
        {
            LogShop("[结算礼包] 被拦截：插屏正在展示");
            return true;
        }

        // 已有的互斥弹窗（内购成功 / 广告奖励 / 七日签到 / 每日任务 / 破冰复购弹窗本身 ...）
        if (IsExclusivePopupShowing()) return true;

        string[] others =
        {
            // 3. 灯笼结算 / 灯明心悟（限时活动页）
            PanelType.LimitTimeScreen,

            // 2. 每日连胜 / 七日胜利弹窗 / 七日签到
            PanelType.SignWinScreen,
            PanelType.SignAwardScreen,
            PanelType.SevenSignScreen,

            // 4. 新手奖励活动进度弹窗
            PanelType.BeginnerBonusPanel,

            // 5. 锦鲤竞速（活动开始弹窗 + 同族结算/失败/说明）
            PanelType.CompetitionStart,
            PanelType.DashCompetition,
            PanelType.MatchSuccess,
            PanelType.CompetitionFail,
            PanelType.CompetitionHelp,

            // 禅修榜 / 总榜结算与变动面板（结算页队列里排在礼包之后的串行弹窗）
            PanelType.ZenSettlementScreen,
            PanelType.OverallSettlementScreen,
            PanelType.ZenRankStartScreen,
            PanelType.ZenRankChangePanel,
            PanelType.RewardNamePanel,

            // 其它可能挡在结算页上的弹窗
            PanelType.ReturnFirstWinScreen,   // 回归首胜
            PanelType.RateUsScreen,           // 评分
            PanelType.PolicyView,             // 隐私协议
            PanelType.HardView,               // 难度提示
            PanelType.ButterflyHome           // 蝴蝶花园（蝶蛹结算后跳转）
        };

        foreach (var p in others)
        {
            if (SystemManager.Instance.PanelIsShowing(p))
            {
                 Debug.Log($"[Shop][结算礼包] 被拦截：{p} 正在展示");
                return true;
            }
        }

        // ============================================================
        // B. 预测：本轮结算页「稍后一定会自动弹」的更优先弹窗
        //    礼包在结算页出来 1.2s 就弹，而下面这些弹窗要更后面才出，
        //    只看「正在展示」会来不及，必须提前预判。
        // ============================================================

        // 每日连胜（每日胜利签到）：今天还没签 → 结算页立刻会弹 SignWinScreen
        if (StreakManager.Instance != null && StreakManager.Instance.IsCanShowWinSign())
        {
            LogShop("[结算礼包] 被拦截（预测）：结算页会弹每日连胜签到");
            return true;
        }

        // 新手奖励活动进度弹窗：本关通关后到节点会弹 BeginnerBonusPanel
        if (WillBeginnerBonusPopupAtSettlement())
        {
            LogShop("[结算礼包] 被拦截（预测）：结算页会弹新手奖励活动进度");
            return true;
        }

        // 灯笼结算（限时活动页）：本局词数够了会自动弹 LimitTimeScreen
        if (WillAutoShowLimitTimePanelAtSettlement())
        {
            LogShop("[结算礼包] 被拦截（预测）：结算页会弹灯笼（限时活动）结算");
            return true;
        }

        return false;
    }

    /// <summary>本轮结算页是否会弹「新手奖励活动进度」弹窗（纯判定，不触发弹窗）。</summary>
    private bool WillBeginnerBonusPopupAtSettlement()
    {
        if (BeginnerBonusManager.Instance == null) return false;
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return false;

        return BeginnerBonusManager.Instance.WillPopupOnStageCleared(GetJustClearedStage());
    }

    /// <summary>刚打完（还没进下一关）的那一关关卡号；按当前展示的是哪个结算页来取。</summary>
    private int GetJustClearedStage()
    {
        var user = GameDataManager.Instance.UserData;

        // 拼字结算页 ChessFinishView 用 CurrentChessStage-1；六边形/词语消除结算页用 CurrentHexStage-1
        bool isChessFinish = SystemManager.Instance != null
                             && SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView);
        if (isChessFinish) return user.CurrentChessStage - 1;

        bool isHexFinish = SystemManager.Instance != null
                           && SystemManager.Instance.PanelIsShowing(PanelType.StageFinishView);
        if (isHexFinish) return user.CurrentHexStage - 1;

        // 兜底：按模式取（2 拼字 / 1、3 走六边形控制器）
        return user.levelMode == (int)LevelType.ChessWord ? user.CurrentChessStage - 1 : user.CurrentHexStage - 1;
    }

    /// <summary>
    /// 本轮结算页是否会自动弹「灯笼（限时活动）结算页」。
    /// 与结算页 CheckAndShowLimitedTimeEvent 口径一致：进度 + 本局新增词数 ≥ 目标词数。
    /// （结算页词数是在页面出来之后才加进 LimitTimeManager 的，这里要把本局待加的词补上）
    /// </summary>
    private bool WillAutoShowLimitTimePanelAtSettlement()
    {
        LimitTimeManager limit = LimitTimeManager.Instance;
        if (limit == null || limit.CurlimitData == null) return false;
        if (!limit.IsOpen() || limit.IsComplete()) return false;

        int pendingWords = 0;
        switch ((LevelType)GameDataManager.Instance.UserData.levelMode)
        {
            case LevelType.ChessWord:
                if (ChessStageController.Instance != null)
                    pendingWords = ChessStageController.Instance.GetDoubleRewardedPuzzleCount();
                break;
            default:
                if (StageHexController.Instance != null)
                    pendingWords = StageHexController.Instance.LimitPuzzlecount;
                break;
        }
        if (pendingWords < 0) pendingWords = 0;

        return limit.GetCurWordCount() + pendingWords >= limit.CurlimitData.num;
    }

    // ======================= 弹窗互斥 =======================

    /// <summary>
    /// 是否有「互斥弹窗」正在展示（用于主动弹窗的并发控制）。
    /// 不能用 SystemManager.IsPanelTypeShowing：结算页 ChessFinishView / StageFinishView
    /// 本身是 UpPopPanel，会把主动弹窗永远挡住。
    /// </summary>
    private bool IsExclusivePopupShowing()
    {
        if (SystemManager.Instance == null) return false;

        string[] exclusive =
        {
            PanelType.SpecialOfferPopup,   // 特惠礼包（旧）
            PanelType.AdsDiscountScreen,   // 礼包弹窗（破冰/复购）
            PanelType.AdsFailScreen,            // 广告获取失败
            PanelType.BuyFailScreen,       // 取消购买
            PanelType.AwardScreen,         // 内购成功
            PanelType.AdsAwardScreen,      // 广告奖励
            PanelType.BuyListScreen,       // 购买记录
            PanelType.SevenSignScreen,     // 七日签到
            PanelType.DailyTasksScreen     // 每日任务
        };

        foreach (var p in exclusive)
        {
            if (SystemManager.Instance.PanelIsShowing(p))
            {
                 Debug.Log($"[Shop]IsExclusivePopupShowing=true: {p} 正在展示");
                return true;
            }
        }
        return false;
    }

    // ======================= 结算页弹窗调度（破冰 → 复购） =======================

    /// <summary>
    /// 主页礼包入口登记：进入主页时按同一套策略补登记一次，让入口按钮有数据可显示。
    ///
    /// 背景：结算页的礼包登记是内存态，杀进程/换场景就没了 → 以前只有「刚打完一局并结算」才看得到入口。
    ///
    /// ★ 时序要求（策划，破冰 / 复购一致）：
    ///   先按条件在<b>结束页弹出弹窗</b>，<b>之后</b>主页和结束页才展示入口。
    ///   所以主页补登记的前置条件是「这款礼包已经在结束页真的弹过窗
    ///   （<see cref="ShopManager.HasBreakIcePopupShown"/> / <see cref="ShopManager.HasRepurchasePopupShown"/>）
    ///     且本轮活动倒计时还没结束」——
    ///   启动直接进主页时绝不提前把入口亮出来（否则等于跳过弹窗直接给了入口）。
    ///
    /// 主页命中也<b>只登记不弹窗</b>（点入口才打开礼包弹窗），且不消耗破冰的弹窗次数/冷却、
    /// 也不记复购「本活动期已弹过」，结算页的弹窗节奏完全不变。
    /// </summary>
    /// <returns>登记后主页是否应显示礼包入口</returns>
    public bool TryEnsureHomeSettlementGiftEntry()
    {
        // ★ 审核开：破冰礼包（RemoveAdsWeek）入口无条件解锁，不走下面的运营条件
        if (TryUnlockAuditRemoveAdsWeeklyHomeEntry())
        {
            LogShop("[主页礼包入口][AuditStatus] 审核开 → 破冰礼包入口直接解锁");
            return true;
        }

        // 结算页带过来的登记还在、且入口当时是"弹过窗才亮"的可见态 → 直接用
        if (SettlementGiftEntryVisible && CurrentSettlementGift != SettlementGiftKind.None)
            return true;

        bool breakIceRestorable = CanRestoreBreakIceEntry();
        bool removeAdsDayRestorable = CanRestoreRemoveAdsDayEntry();
        bool repurchaseRestorable = CanRestoreRepurchaseEntry();

        if (!IsHolidayOrWeekend() && !breakIceRestorable && !removeAdsDayRestorable && !repurchaseRestorable)
            return false;   // 活动期间之外（且两者都不在展示期），主页不显示礼包入口

        int interAdsCount = AdRuleManager.Instance != null ? AdRuleManager.Instance.InterAdsCount : 0;

        if (removeAdsDayRestorable)
        {
            if (TryShowRemoveAdsDayPopup(interAdsCount, true))
            {
                LogShop("[主页礼包入口] 结束页已弹过去广告一天礼包 → 主页补登记共用入口");
                return true;
            }
        }

        if (breakIceRestorable)
        {
            if (TryShowBreakIcePopup(interAdsCount, true))
            {
                LogShop("[主页礼包入口] 结束页已弹过破冰弹窗 → 主页补登记破冰入口");
                return true;
            }
        }
        else
        {
            LogShop("[主页礼包入口] 破冰还没在结束页弹过窗 → 不提前显示破冰入口");
        }

        if (repurchaseRestorable)
        {
            if (TryShowRepurchasePopup(null, true))
            {
                LogShop("[主页礼包入口] 结束页已弹过限时折扣弹窗 → 主页补登记限时折扣入口");
                return true;
            }
        }
        else
        {
            LogShop("[主页礼包入口] 限时折扣还没在结束页弹过窗 → 不提前显示限时折扣入口");
        }

        LogShop("[主页礼包入口] 条件未满足 → 不显示入口");
        return false;
    }

    /// <summary>
    /// 破冰入口能否在主页「补登记」：必须满足
    ///   1. 结束页已经真的弹出过破冰弹窗（本地持久化，跨进程保留）；
    ///   2. 本轮活动倒计时还没结束（入口要一直保留到倒计时走完）。
    /// 两者都满足才说明现在处于「弹窗后的后续展示期」，主页才允许亮入口。
    /// </summary>
    private bool CanRestoreBreakIceEntry()
    {
        if (!HasBreakIcePopupShown) return false;

        DateTime cooldownStart = GetBreakIceCooldownStart();   // = 上次弹窗的倒计时结束时间
        return cooldownStart != DateTime.MinValue && DateTime.Now < cooldownStart;
    }

    /// <summary>
    /// 去广告一天礼包入口能否在主页「补登记」：结束页真的弹过该弹窗 + 本轮 48 小时限时未结束。
    /// </summary>
    private bool CanRestoreRemoveAdsDayEntry()
    {
        if (!HasRemoveAdsDayPopupShown) return false;

        DateTime offerEnd = GetRemoveAdsDayOfferEndTime();
        return offerEnd != DateTime.MinValue && DateTime.Now < offerEnd;
    }

    /// <summary>
    /// 复购（限时折扣）入口能否在主页「补登记」：口径与破冰一致 ——
    /// 结束页真的弹过复购弹窗 + 本活动倒计时还没结束。
    /// </summary>
    private bool CanRestoreRepurchaseEntry()
    {
        if (!HasRepurchasePopupShown) return false;

        DateTime offerEndTime = GetRepurchaseLastPopupEndTime();   // = 上次弹窗的倒计时结束时间
        return offerEndTime != DateTime.MinValue && DateTime.Now < offerEndTime;
    }

    /// <summary>
    /// 结算页统一入口：按 破冰 → 复购 顺序尝试弹出礼包弹窗（需求 C-STRAT-12）。
    /// 两者互斥，任一弹出即返回 true；调用方无需关心内部策略。
    /// </summary>
    /// <param name="interAdsCount">已成功播放的插屏累计次数（存档持久化，破冰要求 > 3）</param>
    public bool TryShowSettlementGiftPopup(int interAdsCount)
    {
        if (ShopManager.shopManager == null) return false;

        // 每次结算重新决定：先清掉上一次结算遗留的礼包登记（结算页按钮据此显示）
        ClearSettlementGift("新的结算开始");

        // 每次结算重新判定「能不能主动弹窗」（上一次结算的拦截标记不沿用）
        _settlementGiftPopupSuppressed = false;
        _settlementGiftSuppressReason = null;

         Debug.Log($"[Shop] 结算礼包 开始调度: 累计插屏={interAdsCount}, 分层={GetCurrentUserLayer()}, " +
                $"金币={GetPlayerGold()}, 周末/节假日={IsHolidayOrWeekend()}, " +
                $"上次复购倒计时结束={GetRepurchaseLastPopupEndTime():yyyy-MM-dd HH:mm}");

        // 调度顺序：去广告一天（共用去广告礼包层级）→ 破冰（去广告一周）→ 复购
        // ★ 去广告一天与破冰互斥：处于去广告一天推送状态时占住共用入口，破冰不会出现
        if (TryShowRemoveAdsDayPopup(interAdsCount))
            return true;

        if (TryShowBreakIcePopup(interAdsCount))
            return true;

        // 礼包A 由 TryShowRepurchasePopup 内部从本地记录取（跨进程保留），这里不用再传
        return TryShowRepurchasePopup(null);
    }

    /// <summary>
    /// 【预登记】只跑策略、只登记礼包数据（不弹窗，<b>入口也先不显示</b>）。
    /// 之后再调 PlayPreparedSettlementGiftPopup() 才真正弹 AdsDiscountScreen，
    /// 弹窗弹出的那一刻才把结束页/主页的礼包入口点亮（需求 2026-11-21）。
    /// 用于拼字结算页：策略提前跑完，避免结算页出来才发现没礼包。
    /// </summary>
    public bool PrepareSettlementGift(int interAdsCount)
    {
        if (ShopManager.shopManager == null) return false;

        _suspendGiftPopup = true;
        try
        {
            TryShowSettlementGiftPopup(interAdsCount);
        }
        finally
        {
            _suspendGiftPopup = false;
        }
       
        return CurrentSettlementGift != SettlementGiftKind.None;
    }

    /// <summary>结算页展示一小会儿后，把预登记好的礼包弹窗弹出来（没有则为空操作）。</summary>
    public void PlayPreparedSettlementGiftPopup()
    {
        if (!_settlementGiftPopupPending) return;
        if (_settlementGiftDeferredForInterstitial) return;   // 已经在等插屏播完

        // ★ 1.2s 的等待期间玩家可能已经点「下一关」/回主页：结算页都关了还照弹，
        //   礼包会盖在下一关开局或主页上。这里当次作废（弹窗和入口都不给），
        //   等下一次结算再重新走完整策略 —— 反正这次还没记账，不会污染活动期状态。
        bool stillOnFinishView = SystemManager.Instance != null
                                 && SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView);
        if (!stillOnFinishView)
        {
            CancelPreparedSettlementGiftPopup("等待弹窗期间结算页已关闭");
            return;
        }

        // ★ 需求（2026-11-21）：本页插屏正在播 / 稍后要播 → 破冰礼包弹窗让位，
        //   等插屏播放完关闭的那一刻再由 AdRuleManager.NotifyInterstitialClosed() 补弹。
        //   这里只延后，不取消：登记、入口、pending 全部保留。
        if (IsInterstitialPlayingOrUpcoming())
        {
            DeferSettlementGiftPopupForInterstitial("到点时本页插屏正在播或稍后要播");
            return;
        }

        // ★ 到点前再确认一次：结算页已经被七日胜利 / 灯明心悟 / 锦鲤竞速等占住
        //   → 礼包不弹，并且入口也不给（本次礼包整体作废，需求 2026-11-21）
        if (IsSettlementOtherPopupShowing())
        {
            CancelPreparedSettlementGiftPopup("到点时有更优先的结算页弹窗在展示");
            return;
        }

        _settlementGiftPopupPending = false;
         Debug.Log($"[Shop][结算礼包] 预登记礼包到点弹窗: kind={CurrentSettlementGift}, 礼包={GetSettlementGiftPackId()}");
        OpenSettlementGiftPopup();
    }

    /// <summary>本页插屏是否「正在播」或「按规则稍后确实会播」。</summary>
    private bool IsInterstitialPlayingOrUpcoming()
    {
        if (AdRuleManager.Instance == null) return false;
        return AdRuleManager.Instance.IsInterstitialShowing || AdRuleManager.Instance.CanShowInterstitial();
    }

    // ======================= 数据访问桩 =======================

    protected virtual long GetPlayerGold()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return 0;
        return GameDataManager.Instance.UserData.Gold;
    }

    protected virtual int GetPlayerToolCount()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return 0;
        return GameDataManager.Instance.UserData.toolInfo[102].count;
    }
}