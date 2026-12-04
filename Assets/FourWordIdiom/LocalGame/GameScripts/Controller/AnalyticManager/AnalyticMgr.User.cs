using System;
using System.Collections.Generic;
using System.Globalization;
using Middleware;
using UnityEngine;
using Random = UnityEngine.Random;

public static class ItemConstants
{
    public const int Audo = 104;   // 重置道具
    public const int Tip = 102;     // 提示道具
    public const int Fly = 103;     // 飞行道具
}

/// <summary>
/// resource_change.resource_id 规范编码（来源：飞书《通用数数埋点方案 / #事件数据 / resource_change》）
/// 规范内取值 0~13；14 起为规范未定义、本工程在用，需回填规范表后再启用。
/// </summary>
public static class ResId
{
    public const string Gold = "0";        // 金币
    public const string Fly = "1";         // 蝴蝶
    public const string Tip = "2";         // 提示道具
    public const string Reset = "13";       // 重置道具
    public const string Double5Min = "4";  // 5min 双倍
    public const string Double15Min = "5"; // 15min 双倍
    public const string NoAd = "6";        // 去广告
    public const string NoAd7Day = "7";    // 7 天去广告
    public const string Rocket = "3";      // 放大镜/火箭道具
    public const string MagicWand = "9";   // 魔法棒（六边形玩法）
    public const string Pupa = "11";       // 蝶蛹
    public const string GoldLeaf = "12";   // 金箔
    public const string Revive = "8";     // 复活道具

    // 规范未定义，待回填（回填前先按临时编码上报，便于先观察）
    public const string Energy = "14";     // 体力
    public const string SpecialHead = "15";// 特殊头像

    private static readonly Dictionary<string, string> Map = new Dictionary<string, string>
    {
        { "金币", Gold },
        { "蝴蝶道具", Fly },
        { "提示道具", Tip },
        { "重置道具", Reset },
        { "限时奖励5分钟翻倍", Double5Min },
        { "限时奖励15分钟翻倍", Double15Min },
        { "火箭道具", Rocket },
        { "魔法棒", MagicWand },
        { "蝶蛹", Pupa },
        { "蚕蛹", Pupa },            // 与蝶蛹为同一资源，统一归到 11
        { "限时奖励蚕蛹", Pupa },
        { "签到奖励蚕蛹", Pupa },
        { "金箔", GoldLeaf },
        { "复活道具", Revive },
        { "体力", Energy },
        { "特殊头像", SpecialHead },
    };

    /// <summary>把资源中文名归一成规范编码；未登记的原样返回并打日志，避免静默丢数。</summary>
    public static string Normalize(string name)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;
        if (Map.TryGetValue(name, out var code)) return code;
        Debug.LogWarning($"[Analytics] resource_id 未登记，原样上报：{name}");
        return name;
    }
}

/// <summary>
/// resource_change 的原因两级口径：change_reason（一级，仅 5 个封闭大类）+ reason_index（二级，具体场景）。
///
/// 背景：原 change_reason 枚举膨胀到 20+ 项，看板无法筛选；20261106 需求把原因收敛为 5 类，
/// 细节统一丢给 reason_index，取值对照如下（来源：飞书《通用数数埋点方案 / #事件数据 / resource_change》）：
///
///   change_reason   reason_index
///   内购            商品表「商品名」列的内容
///   系统活动        任务 / 竞速 / 莲心榜 / 月榜 / 限时奖励(灯笼) / 连胜(7、10、20、30 日)
///   激励视频        对应的视频点名称
///   关卡内行为      叶子收集 / 金币关 / 金币购买道具灯泡 / 火箭 / 复活 / 通关结算
///   其他            分享奖励 / 商店免费金币 / 抽取皮肤 / 自然恢复体力 / 金币购买体力 / 改名奖励 /
///                   广告追踪激励 / 插屏赠礼；都不符合时用 XXX，并找策划补 reason_index 枚举
/// </summary>
public static class ResReason
{
    #region 一级：change_reason（只允许这 5 个取值）
    public const string Iap = "内购";
    public const string SystemActivity = "系统活动";
    public const string RewardVideo = "激励视频";
    public const string InLevel = "关卡内行为";
    public const string Other = "其他";
    #endregion

    #region 二级：reason_index 常用取值
    // 系统活动
    public const string IdxTask = "任务";
    public const string IdxRace = "竞速";
    public const string IdxZenRank = "莲心榜";
    public const string IdxMonthRank = "月榜";
    public const string IdxLimitReward = "限时奖励";
    public const string IdxCombo = "连胜";
    public const string IdxNewPlayer = "新手奖励活动完成";

    // 关卡内行为
    public const string IdxLeafCollect = "叶子收集";
    /// <summary>局内获得金箔（bug43：埋点表里有专门的金箔原因，不能落到"其他/通关结算"）。</summary>
    public const string IdxGoldLeaf = "金箔收集";
    public const string IdxGoldLevel = "金币关";
    public const string IdxBuyBulb = "金币购买道具灯泡";
    public const string IdxBuyRocket = "金币购买道具火箭";
    public const string IdxBuyRevive = "金币购买道具复活";
    public const string IdxLevelSettle = "通关结算";
    /// <summary>关卡内直接用掉库存道具（非金币购买）。需求表未列，待策划确认是否并入“金币购买道具XXX”。</summary>
    public const string IdxLevelUse = "关卡内使用道具";

    // 其他
    public const string IdxShare = "分享奖励";
    public const string IdxShopFreeGold = "商店免费金币";
    public const string IdxSkinDraw = "抽取皮肤";
    public const string IdxEnergyRecover = "自然恢复体力";
    public const string IdxEnergyBuy = "金币购买体力";
    public const string IdxRename = "改名奖励";
    public const string IdxAdTracking = "广告追踪激励";
    public const string IdxInterstitialGift = "插屏赠礼";
    /// <summary>需求表未列，待策划确认。</summary>
    public const string IdxIceRefund = "冰块拦截退还";
    /// <summary>需求表未列，待策划确认。</summary>
    public const string IdxReturnWin = "回归首胜奖励";
    /// <summary>需求表未列，待策划确认。</summary>
    public const string IdxSign = "签到";
    /// <summary>调试菜单直接改资源，仅测试环境出现。</summary>
    public const string IdxDebug = "调试加资源";

    /// <summary>上表场景都无法覆盖时的兜底值；一旦出现在正式数据里，必须找策划补枚举。</summary>
    public const string IdxUnknown = "XXX";
    #endregion

    /// <summary>一级 + 二级的成对取值。</summary>
    public struct Ctx
    {
        public readonly string Category;
        public readonly string Index;

        public Ctx(string category, string index)
        {
            Category = string.IsNullOrEmpty(category) ? Other : category;
            Index = string.IsNullOrEmpty(index) ? IdxUnknown : index;
        }
    }

    /// <summary>内购：reason_index = 商品表「商品名」列的内容。</summary>
    public static Ctx IapItem(string productName) => new Ctx(Iap, productName);

    /// <summary>激励视频：reason_index = 对应的视频点名称（建议与 videoAd_show.adName 保持一致）。</summary>
    public static Ctx VideoPoint(string pointName) => new Ctx(RewardVideo, pointName);

    /// <summary>“其他”类固定场景，例如 ResReason.OtherOf(ResReason.IdxShare)。</summary>
    public static Ctx OtherOf(string index) => new Ctx(Other, index);

    /// <summary>
    /// 把历史自由文本原因收敛成 (change_reason, reason_index)。
    /// 保留给既有调用点（UpdateGold/UpdateTool 的 message 参数）；新代码建议直接传 Ctx 的 Category/Index。
    /// </summary>
    public static Ctx Resolve(string reason)
    {
        string raw = reason == null ? string.Empty : reason.Trim();
        if (raw.Length == 0) return new Ctx(Other, IdxUnknown);

        // ---------- 内购：reason_index 取商品名 ----------
        if (raw == Iap) return new Ctx(Iap, IdxUnknown);
        if (raw.StartsWith("补单发货")) return new Ctx(Iap, Strip(raw, "补单发货"));
        if (raw.Contains("商店购买") || raw.Contains("购买金币"))
            return new Ctx(Iap, ExtractProductName(raw));

        // ---------- 这几条必须先于通用“广告”判断 ----------
        if (raw.Contains("广告追踪")) return new Ctx(Other, IdxAdTracking);
        // “复活广告消耗金币 / 金币复活赠送蝴蝶”属于关卡内行为，不能落到激励视频
        if (raw.Contains("复活")) return new Ctx(InLevel, IdxBuyRevive);

        // ---------- 激励视频：reason_index 取视频点名称 ----------
        if (raw.Contains("看广告") || raw.Contains("激励视频") || raw.Contains("商店金币视频"))
            return new Ctx(RewardVideo, raw);

        if (raw.Contains("插屏")) return new Ctx(Other, IdxInterstitialGift);

        // ---------- 关卡内行为 ----------
        if (raw.Contains("树叶") || raw.Contains("叶子")) return new Ctx(InLevel, IdxLeafCollect);
        // 金箔：必须排在通用“结算”之前，否则“金箔结算”会被兜底成通关结算
        if (raw.Contains("金箔")) return new Ctx(InLevel, IdxGoldLeaf);
        if (raw.Contains("金币关") || raw.Contains("金币词")) return new Ctx(InLevel, IdxGoldLevel);
        if (raw.Contains("通关结算")) return new Ctx(InLevel, IdxLevelSettle);
        // 金币购买道具：调用点应按道具类型细分成 灯泡/火箭/复活，这里只兜底
        if (raw.Contains("金币购买道具") || raw.Contains("道具购买") || raw.Contains("购买道具"))
            return new Ctx(InLevel, IdxUnknown);
        if (raw.Contains("关卡内使用") || raw.Contains("退出关卡") || raw.Contains("进程中断"))
            return new Ctx(InLevel, IdxLevelUse);

        // ---------- 系统活动 ----------
        if (raw.Contains("月榜")) return new Ctx(SystemActivity, IdxMonthRank);
        if (raw.Contains("赛季") || raw.Contains("排行榜")) return new Ctx(SystemActivity, IdxZenRank);
        if (raw.Contains("限时奖励") || raw.Contains("限时宝箱") || raw.Contains("灯笼"))
            return new Ctx(SystemActivity, IdxLimitReward);
        if (raw.Contains("竞速")) return new Ctx(SystemActivity, IdxRace);
        if (raw.Contains("任务")) return new Ctx(SystemActivity, IdxTask);
        if (raw.Contains("连胜")) return new Ctx(SystemActivity, IdxCombo);
        if (raw.Contains("签到")) return new Ctx(SystemActivity, IdxSign);

        // ---------- 其他 ----------
        if (raw.Contains("分享")) return new Ctx(Other, IdxShare);
        if (raw.Contains("皮肤")) return new Ctx(Other, IdxSkinDraw);
        if (raw.Contains("自然恢复") || raw.Contains("时间恢复")) return new Ctx(Other, IdxEnergyRecover);
        if (raw.Contains("购买体力")) return new Ctx(Other, IdxEnergyBuy);
        if (raw.Contains("改名")) return new Ctx(Other, IdxRename);
        if (raw.Contains("冰块")) return new Ctx(Other, IdxIceRefund);
        if (raw.Contains("回归首胜")) return new Ctx(Other, IdxReturnWin);
        if (raw.Contains("DebugMenu") || raw.Contains("调试")) return new Ctx(Other, IdxDebug);

        // 兜底：通关类结算（如“树叶收集结算”已在上面拦掉，这里只剩无来源的“结算”）
        if (raw.Contains("结算")) return new Ctx(InLevel, IdxLevelSettle);

        Debug.LogWarning($"[Analytics] reason_index 未登记，按 {IdxUnknown} 上报：{raw}（请补枚举或调用点显式传值）");
        return new Ctx(Other, IdxUnknown);
    }

    /// <summary>从“商品名 + 商店购买XXX / 商品名 + 购买金币”这类拼接串里切出商品名。</summary>
    private static string ExtractProductName(string raw)
    {
        string s = raw;

        int buy = s.IndexOf("商店购买");
        if (buy > 0) s = s.Substring(0, buy);          // “金币礼包商店购买蝴蝶” → 金币礼包
        else if (buy == 0) s = s.Substring(4);          // “商店购买” + 商品名 → 商品名

        int gold = s.IndexOf("购买金币");
        if (gold >= 0) s = s.Substring(0, gold);        // “金币礼包购买金币” → 金币礼包

        s = s.Trim();
        return s.Length == 0 ? IdxUnknown : s;
    }

    private static string Strip(string raw, string prefix)
    {
        string s = raw.Substring(prefix.Length).Trim();
        return s.Length == 0 ? IdxUnknown : s;
    }
}


public partial class AnalyticMgr
{
    #region 进度相关
    private static DateTime? _startTime;// 使用 记录开始时间
    private static DateTime firstLoginTime = DateTime.MinValue;
    
    /// <summary>
    /// 游戏开始（登录）。
    /// </summary>
    /// <param name="countAsLogin">
    /// true：真正的登录（启动、换号），会累加 total_login / active_day 并上报 ta_app_start；
    /// false：从后台切回前台，只刷新会话时间与用户属性，**不计一次登录**。
    /// </param>
    public static void GameStart(bool countAsLogin = true)
    {
        SetLoginProperties(countAsLogin);
        // 计时窗口的恢复交给玩法层（ChessPlayArea / HexGamePlayArea 的 Update 按弹窗/广告状态自动判定），
        // 这里不再直接改写 curStageStartTime，避免在非关卡界面误开计时。
    }

    public static void GameEnd()
    {
        if(GameDataManager.Instance.UserData == null||Game.self == null) return;
        SetCommonProperties();
        SetLogoutProperties();
    }

    /// <summary>
    /// 登录时用户数据。
    /// 注意：这是 total_login / active_day / first_login_time 的【唯一】写入口，
    /// 其它地方（含 SetCommonProperties）只读，避免累计值被埋点调用次数刷高。
    /// </summary>
    /// <param name="countAsLogin">
    /// true 才累加 total_login / active_day 并上报启动事件；
    /// 从后台回前台时传 false，只刷新会话时间与用户属性。
    /// </param>
    private static void SetLoginProperties(bool countAsLogin = true)
    {
        // 记录本次会话开始时间（回前台也算一次新会话，用于时长统计）
        var now = DateTime.Now;
        _startTime = now;
        var userData = GameDataManager.Instance.UserData;
        var today = now.Date;

        if (countAsLogin)
        {
            // 处理首次登录（仅在首次时设置，避免 OnAnalyticsSdkInit 中重复覆盖）
            if (string.IsNullOrEmpty(userData.firstLoginTime))
            {
                userData.firstLoginTime = now.ToString("yyyy-MM-dd HH:mm:ss");
                userData.activeDayCnt = 1;
                userData.lastLoginDay = today.ToString("yyyy-MM-dd");
                userData.totallogin = 1;
            }
            else
            {
                // 非首次登录：更新活跃天数（基于上次登录日期）
                if (DateTime.TryParse(userData.lastLoginDay, out var lastLoginDate))
                {
                    if (lastLoginDate.Date != today)
                    {
                        userData.activeDayCnt++;
                    }
                }
                else
                {
                    // 解析失败，保守增加
                    userData.activeDayCnt++;
                }

                if (userData.activeDayCnt <= 0) userData.activeDayCnt = 1;

                userData.totallogin++;
                userData.lastLoginDay = today.ToString("yyyy-MM-dd");
            }
        }
        else if (string.IsNullOrEmpty(userData.firstLoginTime))
        {
            // 兜底：首次登录一定先于回前台，这里只防止下面 Parse 抛异常
            userData.firstLoginTime = now.ToString("yyyy-MM-dd HH:mm:ss");
        }

        firstLoginTime = DateTime.Parse(userData.firstLoginTime);

        // 计算生命周期天数（基于首次登录时间）
        int lifeDays = (today - firstLoginTime.Date).Days+ 1; // +1 表示第1天
        Debug.Log("当前时间："+today.ToString("yyyy-MM-dd HH:mm:ss")+"周期天数 life:"+lifeDays);

        // 留存回传只在真正的登录时机上报一次（回前台不算登录，不重复上报）
        if (countAsLogin && lifeDays == 2)
        {
#if UNITY_HUAWEI || UNITY_OPENHARMONY
            long nowTimeMilliseconds = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            Game.self.Attributes?.ReportRetention(nowTimeMilliseconds);
#endif
        }
        
        ResolveAdFreeState(userData, out bool loginLifeAdFree, out bool loginLimitedAdFree);

        var properties = new Dictionary<string, object>
        {
            //时间类
            { "last_login_time", now.ToString("yyyy-MM-dd HH:mm:ss")},
            { "first_pay_time", GameDataManager.Instance.UserData.firstPayTime},
            { "last_pay_time", GameDataManager.Instance.UserData.lastPayTime},
            //累积类
            { "total_revenue", GameDataManager.Instance.UserData.TotalRevenue },
            { "total_login", GameDataManager.Instance.UserData.totallogin},
            { "total_pay_times", GameDataManager.Instance.UserData.TotalPayTimes },
            { "total_ad_times", GameDataManager.Instance.UserData.totalSeeAds},
            { "total_item_cost", GameDataManager.Instance.UserData.GetTotalToolCost()},
            { "active_day", userData.activeDayCnt},
            { "role_name", GameDataManager.Instance.UserData.UserId},
            { "openId", GameDataManager.Instance.UserData.UserId},
            //{ "ws_discountpanel_open_ab", lifeDays},
            // 去广告状态：1 有 0 无（规范 #用户数据）
            // ★ 以前只在 UserPropertie() 里上报，而那个入口只有「分层变化 / 切后台」才走，
            //   登录（新装、每天首次进入）这条必然上报的路径里是没有这两个字段的，
            //   导致后台很长时间看不到／看到的是旧值。这里补进登录上报。
            { "Life_AdFree", loginLifeAdFree ? 1 : 0 },
            { "LimitedTime_AdFree", loginLimitedAdFree ? 1 : 0 },
        };
        Debug.Log($"[Analytics] 登录上报去广告状态: Life_AdFree={(loginLifeAdFree ? 1 : 0)}, " +
                  $"LimitedTime_AdFree={(loginLimitedAdFree ? 1 : 0)}（countAsLogin={countAsLogin}）");
        Game.self?.Analytics.SetUserProperty(properties, Define.DataTarget.Think);

        // user_setOnce：首登时间与首装版本只写一次
        var onceProperties = new Dictionary<string, object>
        {
            { "first_login_time", firstLoginTime.ToString("yyyy-MM-dd HH:mm:ss") },
            { "first_version", string.IsNullOrEmpty(userData.first_version) ? Application.version : userData.first_version },
        };
        Game.self?.Analytics.SetUserPropertyOnce(onceProperties, Define.DataTarget.Think);

        // 榜单类用户属性（规范 #用户数据 current_weekly_rank / current_total_rank 为 user_set）
        RefreshRankUserProperties();

        SetCommonProperties();

        // ★ ta_app_start 回前台也要发：用于会话/启动事件的配对统计。
        //   注意它只代表「应用回到前台」，不等于一次登录 —— 登录计数与启动转化在下面按 countAsLogin 处理。
        Game.self?.Analytics.LogEvent("ta_app_start", Define.DataTarget.Think);

        if (!countAsLogin)
        {
            Debug.Log("[Analytics] 回到前台：已上报 ta_app_start，但不累加登录次数、不报启动转化");
            return;
        }

        UnityTimer.Delay(3, () =>
        {
            if (!string.IsNullOrEmpty(GameDataManager.Instance.UserData.adTrackingEnabled))
            {
                //PushMessageReceiver._instance.OnOAIDClosedSignal(GameDataManager.Instance.UserData.adTrackingEnabled);
            }
            else
            {
#if UNITY_EDITOR 
            
                string enRange=Random.Range(0, 2).ToString();
                PushMessageReceiver._instance.OnOAIDClosedSignal(enRange);
#endif
            }
        });
        // 标准转化事件编码：0 安装 / 1 激活 / 2 启动 / 3 次日留存 / 4 付费。
        // 登录即视为一次「启动应用」(2)；「激活应用」(1) 已在 HarmonyAttribution.Init
        // 的启动阶段上报，不依赖登录，这里不再重复。
        Game.self?.Attributes?.ReportConversion("2");
    }

    /// <summary>
    /// 解析「去广告」状态，供埋点 user_set 使用（规范 #用户数据）：
    ///  - lifeAdFree：是否已拥有**永久**去广告（type=6 RemoveAds）；
    ///  - limitedAdFree：是否处于**限时**去广告有效期（type=7 RemoveDayAds 且未到期）。
    ///
    /// ★ 口径与 ShopManager.IsRemoveAdsOwned / IsRemoveAdsActive 保持一致，但**不依赖
    ///   ShopManager 实例**：埋点可能在 ShopManager 初始化之前上报（登录上报），
    ///   早期用实例兜底会把「已购买去广告」误报成 0。
    /// ★ 到期判断用 GameTime.Now（服务器时间），和商店侧同源，避免改设备时间影响。
    /// </summary>
    private static void ResolveAdFreeState(UserData userData, out bool lifeAdFree, out bool limitedAdFree)
    {
        lifeAdFree = false;
        limitedAdFree = false;

        var items = userData != null ? userData.limitShopItems : null;
        if (items == null) return;

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item == null || !item.isget || item.isoverdate) continue;

            if (item.adstype == (int)LimitRewordType.RemoveAds)
            {
                lifeAdFree = true;
            }
            else if (item.adstype == (int)LimitRewordType.RemoveDayAds)
            {
                if (string.IsNullOrEmpty(item.endtime) || item.GetEndTime() > GameTime.Now)
                    limitedAdFree = true;
            }
        }
    }

    /// <summary>
    /// 用户属性（user_set）全量上报：金币/道具/关卡/去广告状态/用户分层等。
    /// 调用时机：登出（SetLogoutProperties）、用户分层变化（NotifyUserLayerChanged）。
    /// </summary>
    private static void UserPropertie()
    {
        var userData = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        if (userData == null) return;
        int levelId = GameDataManager.Instance.UserData.CurrentChessStage;
        
        switch ((LevelType)GameDataManager.Instance.UserData.levelMode)
        {
            case LevelType.BlockWord:
                levelId = GameDataManager.Instance.UserData.CurrentHexStage;
                break;
            case LevelType.ChessWord:
                levelId = GameDataManager.Instance.UserData.CurrentChessStage;
                break;
            case LevelType.HexWord:
                levelId = GameDataManager.Instance.UserData.CurrentHexStage;
                break;
        }
        
        int tipCount = userData.toolInfo.TryGetValue(ItemConstants.Tip, out var tip) ? tip.count : 0;
        int resetCount = userData.toolInfo.TryGetValue(ItemConstants.Audo, out var reset) ? reset.count : 0;
        int flyCount = userData.toolInfo.TryGetValue(ItemConstants.Fly, out var fly) ? fly.count : 0;

        // ★ 直接查存档，不依赖 ShopManager 实例：
        //   UserPropertie 可能在 ShopManager 初始化之前（SetLoginProperties）被调用，
        //   以前用 ShopManager.shopManager != null 兜底，实例没起来时两个值恒为 0（上报成「无去广告」）。
        ResolveAdFreeState(userData, out bool lifeAdFree, out bool limitedAdFree);
        Debug.Log($"[Analytics] 去广告状态: Life_AdFree={(lifeAdFree ? 1 : 0)}, " +
                  $"LimitedTime_AdFree={(limitedAdFree ? 1 : 0)}" +
                  $"（limitShopItems={userData.limitShopItems?.Count ?? 0}, ShopManager={(ShopManager.shopManager != null)}）");

        string layer = ShopManager.shopManager != null ? ShopManager.shopManager.GetCurrentUserLayer() : string.Empty;   // 分层刷新 _layerConfig

        // ★ 分层口径自检：合法值只可能是 IAAxx / IAPxx（见 ShopManager.GetCurrentUserLayer）。
        //   出现过 "1"/"2"/"3"/"0" 这类值，说明取到的是 InterAdsGroup（插屏分组）而不是分层，
        //   或者分层表没加载；用空字符串上报也会污染 TA 上的字段类型，所以这里显式告警。
        if (string.IsNullOrEmpty(layer))
        {
            Debug.LogError("[Analytics] UserLayer 为空：ShopManager 未初始化或分层计算失败，本次按空串上报");
        }
        else if (!layer.StartsWith("IAA") && !layer.StartsWith("IAP"))
        {
            Debug.LogError($"[Analytics] UserLayer 取值异常：\"{layer}\"（应为 IAAxx / IAPxx，疑似取到了插屏分组 InterAdsGroup）");
        }
        else
        {
            Debug.Log($"[Analytics] 上报用户属性 UserLayer={layer}");
        }

        var properties = new Dictionary<string, object>
        {
            { "current_coin", userData.Gold },
            { "current_tipItem", tipCount },
            { "current_resetItem", resetCount },
            { "current_flyItem", flyCount },
            { "current_level", levelId },
            { "current_pupa", GameDataManager.Instance.ButterflyData.pupa},
            { "current_goldFoil", userData.GoldLeaf},
            // 去广告状态：1 有 0 无（规范 #用户数据）
            { "Life_AdFree", lifeAdFree ? 1 : 0 },
            { "LimitedTime_AdFree", limitedAdFree ? 1 : 0 },
            //用户分层
            { "UserLayer", layer },
            // 前期难度分层标签：5=普通 7=高手 9=大师（分群看通关数据用）
            { "AbilityLayer", userData.abilityLayer },
        };
       
        Game.self?.Analytics?.SetUserProperty(properties, Define.DataTarget.Think);
    }

    // ======================= 用户分层变化 → 立即上报用户属性 =======================

    /// <summary>上次已上报给埋点的用户分层（去重用，保证只在"变化"时上报）</summary>
    private static string _lastReportedUserLayer = string.Empty;

    /// <summary>
    /// SDK 未 Init 完成时收到分层变化：先挂起，Init 后补报一次。
    /// （TD SDK 在 Init 之前调用会直接丢弃数据，见 IsSdkReady 注释）
    /// </summary>
    private static bool _pendingUserLayerReport;

    /// <summary>
    /// 用户分层发生变化时由 ShopManager 调用：立刻把 UserPropertie() 里的整套用户属性
    /// （UserLayer、金币、道具、关卡、去广告状态等）以 user_set 上报一次。
    ///
    /// 去重：与上次上报的分层相同则直接返回，因此可以被高频调用点安全触发
    /// （每次 GetCurrentUserLayer 都会判断一次）。
    /// 时序：SDK 未就绪时挂起，OnAnalyticsSdkInit 末尾补报，避免数据被丢弃。
    /// </summary>
    /// <param name="previousLayer">变化前的分层（仅用于日志/排查）</param>
    /// <param name="currentLayer">变化后的分层</param>
    public static void NotifyUserLayerChanged(string previousLayer, string currentLayer)
    {
        if (string.IsNullOrEmpty(currentLayer)) return;
        if (currentLayer == _lastReportedUserLayer) return;

        // ★ 先写标记再上报：UserPropertie 内部会再次调用 GetCurrentUserLayer，
        //   提前落标记可防止"变化回调 → 上报 → 再回调"的递归。
        _lastReportedUserLayer = currentLayer;

        if (!IsSdkReady)
        {
            _pendingUserLayerReport = true;
            Debug.Log($"[Analytics] 用户分层变化 {previousLayer} → {currentLayer}，SDK 未就绪，挂起等 Init 后补报");
            return;
        }

        Debug.Log($"[Analytics] 用户分层变化 {previousLayer} → {currentLayer}，立即上报用户属性(UserLayer 等)");
        UserPropertie();
    }

    /// <summary>SDK Init 完成后补报挂起的"分层变化"用户属性（OnAnalyticsSdkInit 末尾调用）</summary>
    private static void FlushPendingUserLayerReport()
    {
        if (!_pendingUserLayerReport) return;
        _pendingUserLayerReport = false;
        if (string.IsNullOrEmpty(_lastReportedUserLayer)) return;

        Debug.Log($"[Analytics] 补报挂起的用户分层属性：UserLayer={_lastReportedUserLayer}");
        UserPropertie();
    }

    /// <summary>清空分层上报缓存（登出 / 切号时调用，避免换号后命中上一账号的去重值）</summary>
    private static void ResetUserLayerReportCache()
    {
        _lastReportedUserLayer = string.Empty;
        _pendingUserLayerReport = false;
    }

    // ================= 前期难度分层（AbilityLayer）埋点 =================

    /// <summary>
    /// 能力分层标签变化时上报整套用户属性（含 AbilityLayer）。
    /// SDK 未就绪时挂起，由 OnAnalyticsSdkInit 末尾的 FlushPendingUserLayerReport 补报。
    /// </summary>
    public static void NotifyAbilityLayerChanged(int previousLayer, int currentLayer)
    {
        if (previousLayer == currentLayer) return;

        if (!IsSdkReady)
        {
            _pendingUserLayerReport = true;
            Debug.Log($"[Analytics] 能力分层变化 {previousLayer}（{AbilityTierManager.LayerName(previousLayer)}） → " +
                      $"{currentLayer}（{AbilityTierManager.LayerName(currentLayer)}），SDK 未就绪，挂起等 Init 后补报");
            return;
        }

        Debug.Log($"[Analytics] 能力分层变化 {previousLayer}（{AbilityTierManager.LayerName(previousLayer)}） → " +
                  $"{currentLayer}（{AbilityTierManager.LayerName(currentLayer)}），立即上报用户属性(AbilityLayer)");
        UserPropertie();
    }

    /// <summary>
    /// 打标事件：ability_tier_tag
    /// 用于回答"谁在第几关、以什么成绩被打上了什么标签"。
    /// </summary>
    public static void AbilityTierTagged(AbilityLevelStats stats, int fromLayer, int toLayer)
    {
        var properties = new Dictionary<string, object>
        {
            { "level_id", stats.LevelId },
            { "duration", Math.Round((double)stats.DurationSeconds, 2) },
            { "error_count", stats.ErrorCount },
            { "fail_count", stats.FailCount },
            { "item_count", stats.ItemCount },
            { "from_layer", fromLayer },
            { "to_layer", toLayer },
            { "pack_variant", stats.PackVariant },
        };
        //Game.self.Analytics.LogEvent("ability_tier_tag", properties, Define.DataTarget.Think);

        // ★ 暂不上报，先走本地日志（tag=能力分层），方便内测/线上抓日志核对分层结果
        //   readable 后缀只输出到本地日志，不写进 properties，避免污染埋点字段口径
        LogAbilityTierEvent("ability_tier_tag", properties,
            $"标签 {fromLayer}（{AbilityTierManager.LayerName(fromLayer)}）→ {toLayer}（{AbilityTierManager.LayerName(toLayer)}）");
    }

    /// <summary>
    /// 门槛结果事件：ability_gate_result
    /// 门槛是 6 秒 + 零失误，通过率需要重点观察（太低说明门槛过严，会损失可分层人群）。
    /// </summary>
    public static void AbilityGateResult(AbilityLevelStats stats, bool passed)
    {
        var properties = new Dictionary<string, object>
        {
            { "level_id", stats.LevelId },
            { "passed", passed ? 1 : 0 },
            { "duration", Math.Round((double)stats.DurationSeconds, 2) },
            { "error_count", stats.ErrorCount },
            { "fail_count", stats.FailCount },
            { "item_count", stats.ItemCount },
            { "skipped", stats.IsSkipped ? 1 : 0 },   // 1=暂停页广告跳关（算不达标），与真失手区分
        };
        //Game.self.Analytics.LogEvent("ability_gate_result", properties, Define.DataTarget.Think);

        // ★ 暂不上报，先走本地日志（tag=能力分层）
        LogAbilityTierEvent("ability_gate_result", properties);
    }

    /// <summary>
    /// 能力分层相关埋点的本地日志输出（这两个事件暂不上报）。
    /// 输出格式：`[能力分层] 事件名 key=value key=value ...  <readable>`
    /// tag 与 AbilityTierManager 里已有的打标日志保持同一套高亮色，方便在控制台按「能力分层」过滤。
    /// 恢复上报后保留本方法即可同时拿到日志与上报，便于比对。
    /// </summary>
    /// <param name="readable">可选的中文可读后缀，只进本地日志，不进埋点数据</param>
    private static void LogAbilityTierEvent(string eventName, Dictionary<string, object> properties, string readable = null)
    {
        string body;
        if (properties == null || properties.Count == 0)
        {
            body = eventName;
        }
        else
        {
            var parts = new List<string>(properties.Count);
            foreach (var kv in properties)
                parts.Add($"{kv.Key}={kv.Value}");
            body = $"{eventName} {string.Join(" ", parts)}";
        }

        if (!string.IsNullOrEmpty(readable))
            body = $"{body}  【{readable}】";

        Debug.Log($"<color=#FFB300>[能力分层]</color> {body}");
    }

    /// <summary>
    /// 登出时用户数据
    /// </summary>
    private static void SetLogoutProperties()
    {
        UserPropertie();
        
        //处理异常，确保_startTime有值
        if (!_startTime.HasValue)
        {
            _startTime = DateTime.Now;
        }
        var durationSeconds = (DateTime.Now - _startTime.Value).TotalSeconds;
        durationSeconds = Math.Max(0, durationSeconds);
         
        var outproperties = new Dictionary<string, object>(){{"#duration", durationSeconds.ToString("0.00")}};
        Game.self.Analytics?.LogEvent("ta_app_end",outproperties, Define.DataTarget.Think);
    }
    
    /// <summary>
    /// 刷新公共事件属性。
    /// 【只读】：这里只计算、不修改 UserData，累计类字段（total_login/active_day 等）只在 SetLoginProperties 里写。
    /// </summary>
    public static void SetCommonProperties()
    {
        var userData = GameDataManager.Instance?.UserData;
        if (userData == null) return;

        int levelId = userData.CurrentChessStage;
        
        switch ((LevelType)userData.levelMode)
        {
            case LevelType.BlockWord:
                levelId = userData.CurrentHexStage;
                break;
            case LevelType.ChessWord:
                levelId = userData.CurrentChessStage;
                break;
            case LevelType.HexWord:
                levelId = userData.CurrentHexStage;
                break;
        }

        int tipCount = userData.toolInfo.TryGetValue(ItemConstants.Tip, out var tip) ? tip.count : 0;
        int resetCount = userData.toolInfo.TryGetValue(ItemConstants.Audo, out var reset) ? reset.count : 0;
        int flyCount = userData.toolInfo.TryGetValue(ItemConstants.Fly, out var fly) ? fly.count : 0;

        // 生命周期天数：基于已记录的首登时间只读计算，首日 = 1
        int lifeDays = 1;
        var first = firstLoginTime;
        if (first == DateTime.MinValue && !string.IsNullOrEmpty(userData.firstLoginTime))
        {
            DateTime.TryParse(userData.firstLoginTime, out first);
        }
        if (first != DateTime.MinValue)
        {
            lifeDays = Math.Max(1, (DateTime.Now.Date - first.Date).Days + 1);
        }

        var properties = new Dictionary<string, object>
        {
            { "gold", userData.Gold },
            { "tipItem", tipCount },
            { "resetItem", resetCount },
            { "flyItem", flyCount },
            { "level_id", levelId },
            { "level_type", userData.GetLevelMode() },
            { "game_package", userData.ABName ?? "-1" },
            { "active_day_event", userData.activeDayCnt },
            { "life_day_event", lifeDays },
        };

        Game.self.Analytics.SetCommonProperties(properties);
    }

    /// <summary>
    /// 刷新榜单类用户属性（规范 #用户数据：current_weekly_rank / current_total_rank，更新方式 user_set）
    /// </summary>
    public static void RefreshRankUserProperties()
    {
        if (Game.self == null || GameDataManager.Instance == null) return;

        var props = new Dictionary<string, object>
        {
            { "current_weekly_rank", ZenRankManager.Instance != null ? (object)ZenRankManager.Instance.CachedOldScore : 0 },
            { "current_total_rank", GameDataManager.Instance.OverallRank != null ? (object)GameDataManager.Instance.OverallRank.ZenScore : 0 },
        };
        Game.self.Analytics?.SetUserProperty(props, Define.DataTarget.Think);
    }

    /// <summary>
    /// 登出埋点：清账号ID与公共事件属性，避免换号后属性串到下一个账号
    /// </summary>
    public static void Logout()
    {
        Game.self?.Analytics?.Logout();
        // 换号后新账号的分层要能重新上报一次，不能命中旧账号的去重值
        ResetUserLayerReportCache();
    }

    
    /// <summary>
    /// 安装事件的本地标记键。放 PlayerPrefs 而不是 UserData：
    /// 卸载会清除、覆盖安装会保留，语义与"安装"完全一致，且与游戏存档解耦。
    /// </summary>
    private const string InstallReportedKey = "ta_install_reported";

    /// <summary>
    /// 首次启动上报安装事件 ta_app_install（替代 SDK 的 AppInstall 自动埋点）。
    /// 原生 SDK 的判定只认 firstInstallTime == lastUpdateTime 的"纯净首装"，
    /// 且首次启动即无条件落盘 firstInstallTime，一旦没报出去该设备就永久丢失，
    /// 因此覆盖安装（内测→正式 / adb install -r / 渠道换包）的机器永远不会有该事件。
    /// 这里改成自建标记，口径可解释、可重试。
    /// </summary>
    public static void ReportInstallOnce()
    {
        try
        {
            if (PlayerPrefs.GetInt(InstallReportedKey, 0) == 1) return;

            Game.self?.Analytics?.LogEvent("ta_app_install", Define.DataTarget.Think);

            PlayerPrefs.SetInt(InstallReportedKey, 1);
            PlayerPrefs.Save();
            Debug.Log("[Analytics] 首次启动，已上报 ta_app_install");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Analytics] ta_app_install 上报异常：{e.Message}");
        }
    }

    /// <summary>
    /// 埋点 SDK 是否已经 Init 完成。
    /// TD SDK 在 Init 之前调用 Track 会直接丢弃事件（所以 ta_app_install / ta_app_startFirst
    /// 都是在 OnAnalyticsSdkInit 里补报的）。启动页在 1.2s 就弹广告追踪引导页，
    /// 早于 SDK 就绪时这条 Pop_up 会被丢掉（bug44），所以这里暴露一个就绪标记给调用方等待。
    /// </summary>
    public static bool IsSdkReady { get; private set; }

    public static void OnAnalyticsSdkInit(object sender, EventArgs e)
    {
        IsSdkReady = true;
        var uid = Game.self.GetUniqueId();
        SetCommonProperties();

        // 安装事件：SDK 初始化完成后立刻判定，只报一次
        ReportInstallOnce();
        var cacheUid = GameDataManager.Instance.UserData.UserId;
        if (string.IsNullOrEmpty(cacheUid) || cacheUid != uid)
        {
            GameDataManager.Instance.UserData.UserId = uid;
            //Game.self.Analytics.Login(GameDataManager.Instance.UserData.UserId);
        }

        if (!GameDataManager.Instance.UserData.Rigister)
        {
            Game.self.Analytics.LogEvent("ta_app_startFirst", Define.DataTarget.Think);
            Game.self.Analytics.LogEvent("register", Define.DataTarget.Think);
            GameDataManager.Instance.UserData.Rigister = true;
            GameDataManager.Instance.UserData.first_version = Application.version;
        }
        GameStart();

        // 启动阶段若已算出分层（早于 SDK 就绪），这里补报一次 UserLayer 等用户属性
        FlushPendingUserLayerReport();
    }

    public static void Login()
    {
        SetCommonProperties();
        Game.self.Analytics.LogEvent("login", Define.DataTarget.Think);
    }
    
    public static void SetLoginUser(string tuid)
    {
        var uid = tuid;
        if (string.IsNullOrEmpty(uid))
        {
#if UNITY_EDITOR
            uid =Game.self.GetUniqueId();
#else
            Debug.LogError("uid is empty");
#endif
            //uid = Game.GetUniqueId();
        }
        
        var cacheUid = GameDataManager.Instance.UserData.UserId;

        Debug.Log("用户唯一id为："+uid+"当前用户id"+cacheUid);
        if (string.IsNullOrEmpty(cacheUid) || cacheUid != uid)
        {
            // 切号：先清掉上一个账号的 #account_id 与公共事件属性，再写入新账号
            if (!string.IsNullOrEmpty(cacheUid))
            {
                Game.self?.Analytics?.Logout();
            }

            Debug.Log("赋值中用户唯一id为："+uid);
            GameDataManager.Instance.UserData.UserId = uid;

            if (!string.IsNullOrEmpty(GameDataManager.Instance.UserData.UserId))
            {
                //Game.self?.Analytics?.Login(GameDataManager.Instance.UserData.UserId);
            }
        }

        // 用户身份变更后再刷新公共属性，避免把新账号的数值挂在旧身份下
        SetCommonProperties();
        
        Debug.Log("赋值后用户唯一id为："+ GameDataManager.Instance.UserData.UserId);
    }
    
    public static void GuideBegin()
    {
        int mode = GameDataManager.Instance.UserData.levelMode;
        int id = GameDataManager.Instance.UserData.TutorialProgress+1;
        
        switch ((LevelType)mode)
        {
            case LevelType.BlockWord:
                id = GameDataManager.Instance.UserData.TutorialProgress+1;
                break;
            case LevelType.ChessWord:
                id = ChessGuideSystem.Instance.currentTutorial;
                break;
            case LevelType.HexWord:
                id = GameDataManager.Instance.UserData.TutorialProgress+1;
                break;
        }
     
        var properties = new Dictionary<string, object>(){{"guide_step", id}};
        Game.self.Analytics.LogEvent("guide_begin", properties, Define.DataTarget.Think);
    }
    
    public static void GuideComplete()
    {
        int mode = GameDataManager.Instance.UserData.levelMode;
        
        int id = GameDataManager.Instance.UserData.TutorialProgress+1;
        
        switch ((LevelType)mode)
        {
            case LevelType.BlockWord:
                id = GameDataManager.Instance.UserData.TutorialProgress+1;
                break;
            case LevelType.ChessWord:
                id = ChessGuideSystem.Instance.currentTutorial;
                break;
            case LevelType.HexWord:
                id = GameDataManager.Instance.UserData.TutorialProgress+1;
                break;
        }
        var properties = new Dictionary<string, object>{{"guide_step", id}};
        Game.self.Analytics.LogEvent("guide_complete", properties, Define.DataTarget.Think);
    }
    
    /// <summary>level_progress 上报关卡上限（规范 20261012：前 1000 关）</summary>
    public const int LevelProgressMaxStage = 1000;

    /// <summary>按当前玩法取关卡进度，避免两个重载各判一个字段导致口径不一致</summary>
    private static int CurrentStageForProgressGate()
    {
        var userData = GameDataManager.Instance?.UserData;
        if (userData == null) return 0;
        switch ((LevelType)userData.levelMode)
        {
            case LevelType.BlockWord:
            case LevelType.HexWord:
                return userData.CurrentHexStage;
            case LevelType.ChessWord:
                return userData.CurrentChessStage;
            default:
                return userData.CurrentChessStage;
        }
    }

    /// <summary>本局所有词的耗时之和，用于关卡时长异常时的兜底</summary>
    private static float _levelWordDurationSum;

    /// <summary>
    /// 本局词耗时之和（秒）。来自 Time.deltaTime（单调、暂停不计），是本局真实游玩时长的可靠下界。
    /// 埋点、能力分层、动态难度都用它做关卡时长的兜底值，不要各自另算一套。
    /// </summary>
    public static float LevelWordDurationSum => _levelWordDurationSum;

    /// <summary>
    /// 关卡时长兜底判据（埋点 / 能力分层 / 动态难度共用同一口径）：
    /// 计时时长约等于 0，或明显小于词耗时之和（&lt; wordSum × 0.6）→ 判定为计时窗口丢段，
    /// 用词耗时之和顶上。典型场景：上一关结算协程迟到的 EndStageTime 把本关刚开的计时会话关掉，
    /// 本关上报只剩几十毫秒，而词耗时之和是正常值。
    /// <para>本方法幂等：返回值再次传入不会二次放大。</para>
    /// </summary>
    /// <param name="fellBack">true 表示本次返回的是兜底值（调用方自行决定要不要打日志/上报）</param>
    public static float ResolveAbnormalStageDuration(float duration, out bool fellBack)
    {
        fellBack = false;

        float wordSum = _levelWordDurationSum;
        bool obviouslyTooShort = wordSum >= 3f && duration < wordSum * 0.6f;
        if (duration > 0.01f && !obviouslyTooShort) return duration;
        if (wordSum <= 0.01f) return duration;

        fellBack = true;
        return Mathf.Max(wordSum, duration);
    }

    public static void LevelStart(float energy, bool isResume = false)
    {
        _levelWordDurationSum = 0f;
        var properties = new Dictionary<string, object>
        {
            // 规范为数值类型，直接传 float，禁止 ToString，避免被锁成字符串字段
            { "level_difficulty_e", Math.Round((double)energy, 2) },
            { "is_resume", isResume ? 1 : 0 },
            { "level_start_ts", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }
        };
        Game.self.Analytics.LogEvent("level_start", properties, Define.DataTarget.Think);
    }
    
    public static void LevelProgress(int wordIndex,string word,float duration,int errorCount,int combo,int userToolCount)
    {
        _levelWordDurationSum += Mathf.Max(0f, duration);

        if (CurrentStageForProgressGate() > LevelProgressMaxStage) 
            return;
        
        var contentArray = new List<Dictionary<string, object>>();
        var contentItem = new Dictionary<string, object>
        {
            {"WordIndex", wordIndex},
            {"WordContent", word},
            {"WordDuration", duration},
            {"WordErrorNum", errorCount},
            {"WordComboLv", combo},
            {"WordItemNum", userToolCount},
        };
        contentArray.Add(contentItem);

        var properties = new Dictionary<string, object>
        {
            {"lv_content", contentArray}
        };
        Game.self.Analytics.LogEvent("level_progress", properties, Define.DataTarget.Think);
    }
    
    public static void LevelProgress(int wordIndex, string word, float duration, int errorCount, int combo, int userToolCount, float energy)
    {
        _levelWordDurationSum += Mathf.Max(0f, duration);

        // 保留 HexWord 侧改装：按进度门槛判定（WT 侧为固定 1000 关，此处不采用）
        if (CurrentStageForProgressGate() > LevelProgressMaxStage) return;

        var contentItem = new Dictionary<string, object>
        {
            { "WordIndex", wordIndex },
            { "WordContent", word },
            { "WordDuration", duration },
            { "WordErrorNum", errorCount },
            { "WordComboLv", combo },
            { "WordItemNum", userToolCount },
            { "level_e", Math.Round((double)energy, 2) }
        };

        var properties = new Dictionary<string, object>
        {
            { "lv_content", new List<Dictionary<string, object>> { contentItem } }
        };
        Game.self.Analytics.LogEvent("level_progress", properties, Define.DataTarget.Think);
    }
    
    /// <summary>
    /// 关卡完成。duration 单位为秒，已排除暂停页 / 商店 / 广告等暂停时段。
    /// 当计时异常（duration 约等于 0）时，用本局词耗时之和兜底并打标，避免把 0 当正常值上报。
    /// </summary>
    public static void LevelCompleted(float duration, float energy, float zenScore = 0f, int maxCombo = 0,
        int packVariant = 0)
    {
        bool durationFallback = false;
        // 兜底判据必须是"相对"的：词耗时之和来自 Time.deltaTime（单调、暂停不计），
        // 是本局真实游玩时长的可靠下界。关卡时长明显小于它 → 计时窗口丢段，用词耗时顶上。
        // 判据抽到 ResolveAbnormalStageDuration，能力分层 / 动态难度共用同一套（见 ChessStageController）。
        float wordSum = _levelWordDurationSum;
        float rawDuration = duration;
        bool obviouslyTooShort = wordSum >= 3f && rawDuration < wordSum * 0.6f;
        duration = ResolveAbnormalStageDuration(duration, out durationFallback);
        if (durationFallback)
        {
            Debug.LogWarning($"[埋点][关卡时长] 上报值 {rawDuration:F2}s 明显异常（词耗时合计 {wordSum:F2}s），" +
                             $"改用词耗时之和兜底");
        }

        // 时长异常 → 随 Bug_record 上报（每局最多一次），把本局计时流水带回数据后台，
        // 线上再出现同类脏数据时可直接看到"是谁、在什么时候把累计清零/把窗口挪到此刻"。
        if (obviouslyTooShort || (rawDuration <= 0.01f && wordSum > 0.01f))
            ReportStageTimerAbnormal(rawDuration, duration, wordSum);

        var thinkProps = new Dictionary<string, object>
        {
            { "lv_duration", Math.Round((double)duration, 2) },
            { "duration_ms", (long)Math.Round(duration * 1000.0) },
            { "duration_fallback", durationFallback ? 1 : 0 },
            { "level_difficulty_e", Math.Round((double)energy, 2) },
            { "zen_score", zenScore },
            { "max_combo", maxCombo},
            // 关卡包版本：0=标准 7=高手 9=大师（前期难度分层分群用）
            { "pack_variant", packVariant }
        };
        Game.self.Analytics.LogEvent("level_completed", thinkProps, Define.DataTarget.Think);
    }

    /// <summary>
    /// 关卡时长异常上报（走 Bug_record）。同一局只上报一次，内容含原始值/兜底值/词耗时之和 +
    /// 本局计时流水（谁在前一刻改写了累计或窗口）。任何异常都不允许影响正常结算。
    /// </summary>
    private static void ReportStageTimerAbnormal(float raw, float final, float wordSum)
    {
        try
        {
            var userData = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
            if (userData == null) return;
            if (!userData.TryMarkStageTimerAbnormalReported()) return;

            string content = $"stage={userData.curStageTimerStageId} raw={raw:F2}s final={final:F2}s " +
                             $"wordSum={wordSum:F2}s ver={Application.version}\n" +
                             userData.BuildStageTimerTraceText();
            Debug.LogWarning($"[埋点][关卡时长异常] {content}");
            BugRecord("关卡时长异常", content);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[埋点][关卡时长异常] 上报失败：{e.Message}");
        }
    }
    
    public static void LevelFailed()
    {
        //var properties = new Dictionary<string, object> { };
        Game.self.Analytics.LogEvent("level_fail", Define.DataTarget.Think);
    }
    
    public static void LevelExit()
    {
        //var properties = new Dictionary<string, object> { };
        Game.self.Analytics.LogEvent("level_quit", Define.DataTarget.Think);
    }
    
    
    /// <summary>
    /// 上报生命周期事件
    /// </summary>
    /// <param name="levelIndex">事件等级索引</param>
    /// <param name="minutes">目标分钟数</param>
    public static void ReportLifecycleEvent(int levelIndex, int minutes)
    {
        string eventName = $"time_level_{levelIndex}";
        
        // 上报埋点
        if (Game.self != null && Game.self.Analytics != null)
        {
            Game.self.Analytics.LogEvent(eventName, Define.DataTarget.Think);
        }
        
        Debug.Log($"上报生命周期事件: {eventName}, 累计时长: {GameDataManager.Instance.UserData.TotalOnlineMinutes:F1}分钟, 目标: {minutes}分钟");
       
    }
    
    #endregion


    #region 属性相关
   
    public static void NameChange(string name)
    {
        
    }
    
    /// <summary>
    /// 设置头像
    /// </summary>
    public static void HeadChange()
    {
        var properties = new Dictionary<string, object>{{"after_id", GameDataManager.Instance.UserData.UserHeadId.ToString()}};
        Game.self.Analytics.LogEvent("change_role_head", properties, Define.DataTarget.Think);
    }
    
    /// <summary>
    /// 获得资源与道具
    /// </summary>
    public static void ResourceGet(string resName,int changeNum,string reason)
        => ResourceChange(resName, changeNum, reason, string.Empty);

    /// <summary>
    /// 资源变化（获得或消耗）。
    /// change_reason 只上报 5 个大类，细节走 reason_index。
    /// </summary>
    /// <param name="resId">资源名（中文），内部统一归一成规范编码 0~15</param>
    /// <param name="changeNum">变化数量（正数为获得，负数为消耗）</param>
    /// <param name="reason">变化原因（历史自由文本，内部会收敛成 5 大类 + reason_index）</param>
    /// <param name="word">关联的词语，无则传空</param>
    /// <param name="reasonIndex">reason_index 显式值；传了就不再做关键字推断（内购传商品名、激励视频传视频点名称）</param>
    /// <param name="reasonCategory">change_reason 显式值；与 reasonIndex 同时传时完全跳过推断</param>
    public static void ResourceChange(string resId, int changeNum, string reason, string word,
        string reasonIndex = null, string reasonCategory = null)
    {
        string category = reasonCategory;
        string index = reasonIndex;

        // 两个都没显式给，才走历史文本推断；只给一个时另一个用推断结果补齐
        if (string.IsNullOrEmpty(category) || string.IsNullOrEmpty(index))
        {
            ResReason.Ctx ctx = ResReason.Resolve(reason);
            if (string.IsNullOrEmpty(category)) category = ctx.Category;
            if (string.IsNullOrEmpty(index)) index = ctx.Index;
        }

        string changeType = changeNum >= 0 ? "获得" : "消耗";
        var properties = new Dictionary<string, object>
        {
            { "resource_id", ResId.Normalize(resId) },
            { "change_type", changeType },
            { "change_num", Math.Abs(changeNum) },
            { "change_reason", category },
            { "reason_index", index },
            { "tip_word", word ?? string.Empty }
        };
        Game.self.Analytics.LogEvent("resource_change", properties, Define.DataTarget.Think);
    }

    // 保留原有方法便于调用，内部调用统一方法
    public static void ResourceGet(string resName, int changeNum, string reason, string word,
        string reasonIndex = null, string reasonCategory = null)
        => ResourceChange(resName, changeNum, reason, word, reasonIndex, reasonCategory);

    public static void ResourceReduce(string resId, int changeNum, string reason, string word,
        string reasonIndex = null, string reasonCategory = null)
        => ResourceChange(resId, -changeNum, reason, word, reasonIndex, reasonCategory);
    
    #endregion
    
    
    
}