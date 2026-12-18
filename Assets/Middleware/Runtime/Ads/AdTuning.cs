namespace Middleware
{
    /// <summary>
    /// 鸿蒙激励视频「预加载 + 瀑布流」v4.2 的全部可调参数（R12）。
    /// 项目没有远端配置，改参数 = 改常量 + 发版；灰度开关也集中在这里。
    /// 规则来源：鸿蒙激励视频预加载与瀑布流 · 精简方案 v4.2（R01–R12）。
    /// </summary>
    public static class AdTuning
    {
        // ================== 广告位 ID（2026-12-17 用户确认） ==================
        /// <summary>提示灯 A1（最高价）</summary>
        public const string TipA1AdId = "s0krb2yo2m";
        /// <summary>提示灯 A2（原灯泡视频点 e5dojfoi6c）</summary>
        public const string TipA2AdId = "e5dojfoi6c";
        /// <summary>提示灯 A3（最低价兜底）</summary>
        public const string TipA3AdId = "s72o4knzlo";
        /// <summary>B1（其余激励点位共用，单层单缓存位）</summary>
        public const string B1AdId = "s1emwq0ad9";

        /// <summary>鸿蒙 AdsKit 原生激励广告类型（advertising.AdRequestParams.adType = 7）</summary>
        public const int HarmonyRewardAdType = 7;
        public const int RewardAdWidth = 720;
        public const int RewardAdHeight = 1280;

        // ================== 缓存位（R01） ==================
        public const int TipToolCapacity = 2;
        public const int B1Capacity = 1;

        // ================== 补缓存（R02） ==================
        /// <summary>一轮补缓存总闸：20 秒无结果立即终止</summary>
        public const double RefillDeadlineSeconds = 20;

        // ================== 失败与降级（R03） ==================
        /// <summary>无广告 / 不可播：该层冷却</summary>
        public const double NoFillCooldownSeconds = 60;
        public const double UnplayableCooldownSeconds = 60;
        /// <summary>网络差 / 超时：整个点位后台停 30 秒（不升档、不叠加）</summary>
        public const double NetworkBackoffSeconds = 30;
        /// <summary>配置 / 广告位错误：该层停用 5 分钟；连续 2 次本次进程永久停用</summary>
        public const double ConfigDisableSeconds = 300;
        public const int ConfigFailPermanentCount = 2;
        /// <summary>请求冲突：等 1 秒重试，同层最多 3 次</summary>
        public const int ConflictMaxAttempts = 3;
        public const double ConflictRetryDelaySeconds = 1;
        /// <summary>点位暂停阶梯（只停后台补缓存）：第 1 次 60s / 第 2 次 3min / 第 3 次起 5min 封顶</summary>
        public const double PauseGear1Seconds = 60;
        public const double PauseGear2Seconds = 180;
        public const double PauseGear3Seconds = 300;
        /// <summary>连续失败计数清零：连续 10 分钟未再发生「本轮无新增」</summary>
        public const double FailStreakResetSeconds = 600;
        /// <summary>前台点击时跳过「该层刚失败不到 30 秒」的层</summary>
        public const double FrontLayerSkipSeconds = 30;

        // ================== 前台瀑布（R04） ==================
        /// <summary>前台总预算（默认 5.0 秒；灰度建议 4.5）</summary>
        public const double FrontTotalSeconds = 5.0;
        /// <summary>A1 窗口占比（0.4 → 2.0s / 1.8s @4.5）</summary>
        public const double FrontA1Fraction = 0.4;
        /// <summary>A2 窗口占比（0.5 → 2.5s / 2.25s @4.5）；A3 拿剩余</summary>
        public const double FrontA2Fraction = 0.5;
        /// <summary>10 秒防连点（仅拦前台实时加载，有缓存直接播不受限）</summary>
        public const double FrontClickIntervalSeconds = 10;

        // ================== 有效期（R05） ==================
        /// <summary>超过 53.5 分钟客户端不再展示（仅拦截展示，缓存位占位到 58.5，用户 2026-12-17 确认）</summary>
        public const double UsableMaxAgeSeconds = 53.5 * 60;
        /// <summary>≥58.5 分钟作废并释放缓存位</summary>
        public const double ExpireAgeSeconds = 58.5 * 60;

        // ================== 换新（R06） ==================
        /// <summary>换新窗口：年龄 ∈ [50min, 53min-50s]</summary>
        public const double RenewMinAgeSeconds = 50 * 60;
        public const double RenewMaxAgeSeconds = 53 * 60 - 50;
        /// <summary>换新失败后 2 分钟再试</summary>
        public const double RenewFailBackoffSeconds = 120;
        /// <summary>换新单条请求超时与整轮护线（单条最坏约 50s，两条约 100s）</summary>
        public const double RenewRequestTimeoutSeconds = 50;
        public const double RenewRunDeadlineSeconds = 100;
        /// <summary>B1 是否执行换新（R11：B1 执行 R01–R07，含 R06；用户 2026-12-17 确认）</summary>
        public const bool B1EnableRenew = true;

        // ================== 播放优先级（R07） ==================
        /// <summary>临期（进入 53–53.5 分钟）优先的阈值</summary>
        public const double NearExpireAgeSeconds = 53 * 60;
        /// <summary>灰度开关：关闭时退化为旧的「放得最久先播」</summary>
        public const bool EnablePlayPriority = true;

        // ================== 定向探测（R08 / R09 / R10，仅提示灯） ==================
        /// <summary>探测间隔（默认 300 秒，范围 150–600）</summary>
        public const double ProbeIntervalSeconds = 300;
        /// <summary>同一条缓存广告连续探测失败上限</summary>
        public const int ProbeMaxFailPerAd = 2;
        /// <summary>探测单次请求超时</summary>
        public const double ProbeRequestTimeoutSeconds = 20;
        /// <summary>灰度开关：探测与替换</summary>
        public const bool EnableProbe = true;

        /// <summary>在途请求最长存活时间：超过则回收，防止丢回调的同广告位永久冲突</summary>
        public const double InflightStaleSeconds = 120;

        // ================== 埋点总开关（2026-12-18 接 ThinkingData） ==================
        /// <summary>true：ad_* 埋点同时写 Debug.Log 与 ThinkingData；false：全部关闭（出问题可一键关，改常量发版）</summary>
        public const bool EnableAdTrack = true;

        // ================== 失败分类兜底（方案 §10-4 待真机校准） ==================
        /// <summary>
        /// true：未识别的错误码按 NoFill 处置（该层停 60 秒），并固定打 [AD][UNMAPPED] 日志；
        /// false：未识别错误码不写任何冷却（仅打日志，可能有请求放大风险）。
        /// 真机 errorCode 分布确定后改这里即可，不用动业务代码。
        /// </summary>
        public const bool UnmappedAsNoFill = true;
    }
}
