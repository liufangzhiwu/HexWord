using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Middleware; // 你的命名空间

/// <summary>
/// 广告规则配置行（对应 adv_general_config 表的一行）。
/// 各字段含义（需求文档）：
///   T1: 秒时间内展示过激励视频的情况下不播插屏
///   T2: 游戏时间 T2 秒不足时，不展示插屏和 Banner
///   T3: 付费以后，T3 内不播插屏
///   T4: 用户从后台切回游戏，T4 秒以内绝对不弹广告
///   T5: 所有插屏，共享时间间隔 T5
///   A1: 疲劳度加 A1 分：播一个插屏广告
///   A2: 疲劳度加 A2 分：看完一个激励视频
///   A3: 疲劳度上限
///   L1: 新用户保护，疲劳度 0-30 分时的额外惩罚 CD
///   L2: 过渡期，疲劳度 31-60 分时的额外惩罚 CD
///   L3: 成熟期，疲劳度 60+ 分时的额外惩罚 CD
///   D:  每日第一关通关后出插屏的概率（0~1）
///   InterAdsSwitch: 插屏开关（0=关闭插屏和 Banner，1=开启）
///   UserLayer: 对应 ShopLayerConfig.InterAdsGroup
/// </summary>
[Serializable]
public class AdGeneralConfigRow
{
    public string UserLayer;
    public float T1;
    public float T2;
    public float T3;
    public float T4;
    public float T5;
    public int A1;
    public int A2;
    public int A3;
    public float L1;
    public float L2;
    public float L3;
    public float D;
    public int InterAdsSwitch;
}

public class AdRuleManager : MonoBehaviour
{
    public static AdRuleManager Instance { get; private set; }

    /// <summary>所有分层配置：UserLayer → 配置行</summary>
    private Dictionary<string, AdGeneralConfigRow> _adConfigRows = new Dictionary<string, AdGeneralConfigRow>();

    /// <summary>
    /// 已成功播放的插屏次数（累计值）。
    /// ★ 持久化在 UserData.interAdsTotalCount 里，跟随存档落盘，重启游戏不清零。
    /// 破冰礼包条件之一（&gt; 3，需求 C-STRAT-08）、结算礼包调度的次数入参都用它。
    /// </summary>
    public int InterAdsCount
    {
        get
        {
            UserData userData = GetUserData();
            return userData != null ? userData.interAdsTotalCount : _interAdsCountFallback;
        }
    }

    /// <summary>
    /// UserData 还没就绪时（极早期调用）的兜底计数，等存档可用后以存档为准。
    /// </summary>
    private int _interAdsCountFallback;

    private static UserData GetUserData()
    {
        return GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
    }

    /// <summary>
    /// 插屏播放成功：累计次数 +1 并立即落盘（避免进程被杀导致计数丢失）。
    /// </summary>
    private void AddOneInterAdsCount()
    {
        UserData userData = GetUserData();
        if (userData != null)
        {
            userData.interAdsTotalCount = Mathf.Max(0, userData.interAdsTotalCount) + 1;
            GameDataManager.Instance.CommitGameData();
            Debug.Log($"[AdRule] 插屏播放成功，累计={userData.interAdsTotalCount}");
            return;
        }

        _interAdsCountFallback++;
        Debug.Log($"[AdRule] 插屏播放成功，累计={_interAdsCountFallback}（存档未就绪，仅内存）");
    }

    /// <summary>
    /// GM/调试：自定义「插屏展示次数」。
    /// 依赖该计数的逻辑（如破冰礼包要求插屏 &gt; 3、结算礼包调度的入参）会立即按新值生效；
    /// 该值已写入存档，重启游戏后依然生效（可用同入口改回 0 重置）。
    /// </summary>
    /// <param name="count">目标次数（小于 0 按 0 处理）</param>
    /// <returns>设置后的实际次数</returns>
    public int SetInterAdsCount(int count)
    {
        int old = InterAdsCount;
        int value = Mathf.Max(0, count);

        UserData userData = GetUserData();
        if (userData != null)
        {
            userData.interAdsTotalCount = value;
            GameDataManager.Instance.CommitGameData(); // 立即落盘，重启后保持
        }
        else
        {
            _interAdsCountFallback = value;
        }

        Debug.Log($"[AdRule] [GM] 自定义插屏展示次数：{old} → {value}（已写入存档）");
        return value;
    }

    /// <summary>默认分层 Key（adv 表中"标准"行对应的 UserLayer 值）</summary>
    private const string DefaultUserLayerKey = "1";

    /// <summary>内置默认配置（表缺失或读不到时的兜底，"标准"参数）</summary>
    private readonly AdGeneralConfigRow _defaultConfig = new AdGeneralConfigRow
    {
        UserLayer = DefaultUserLayerKey,
        T1 = 120f,
        T2 = 2400f,
        T3 = 86400f,
        T4 = 60f,
        T5 = 240f,
        A1 = 3,
        A2 = 2,
        A3 = 100,
        L1 = 60f,
        L2 = 30f,
        L3 = 0f,
        D = 0.30f,
        InterAdsSwitch = 1,
    };

    // ==========================================
    // 【赠礼系统配置】（硬编码，不走配表）
    // 需求：变现体验优化 - 激励视频赠礼 / 插屏赠礼（2026-12-14）
    // ==========================================
    /// <summary>首个广告（首个灯泡激励视频 或 首个插屏）的一次性感谢赠礼金币</summary>
    private const int G6_FirstAdGiftGold = 50;
    /// <summary>激励视频赠礼每日上限（不含首个广告那一次）</summary>
    private const int R1_DailyMaxRewardGift = 3;
    private const int R2_Gold_Step1 = 50;
    private const int R2_Gold_Step2 = 30;
    private const int R2_Gold_Step3 = 20;
    /// <summary>插屏赠礼每日上限</summary>
    private const int I1_DailyMaxInterstitialGift = 5;
    private const int I2_InterstitialGiftGold = 10;
    /// <summary>插屏赠礼解锁关卡：填字玩法 30 关之后（前 30 关结算弹窗多、金币需求低）</summary>
    private const int I3_InterstitialUnlockStage = 30;
    /// <summary>灯泡提示效果收尾后再弹赠礼的额外等待（秒，填字玩法：演出可判定结束）</summary>
    private const float GIFT_DELAY_AFTER_TIP_EFFECT = 0.35f;
    /// <summary>六边形玩法提示是「光效飞入字块」的异步演出（无流程锁），按固定时长等它播完</summary>
    private const float GIFT_DELAY_AFTER_TIP_EFFECT_HEX = 0.9f;
    /// <summary>等提示演出收尾的上限（秒），演出卡住时兜底</summary>
    private const float GIFT_WAIT_TIP_EFFECT_MAX = 3f;
    /// <summary>插屏关闭后等一帧/一小段，避开同一帧补弹的结算礼包</summary>
    private const float GIFT_DELAY_AFTER_INTERSTITIAL = 0.3f;
    /// <summary>本地化 key（本地化表缺失时回落到中文原文）</summary>
    private const string GIFT_TIP_KEY = "AdsnotFun";
    private const string GIFT_TIP_TEXT = "广告并不友好，但您的确帮到了我们。";

    // 运行时状态 (不需要存档的 Session 级数据)
    private DateTime _lastAppResumeTime = DateTime.MinValue;
    private bool _isAppInBackground = false;

    // ★ 赠礼弹窗与「结算页插屏阶段」的先后控制（见 Begin/EndSettlementInterstitialStage）
    private bool _settlementInterstitialStagePending;
    private bool _pendingRewardVideoGift;
    private Coroutine _rewardVideoGiftFlushRoutine;

    /// <summary>是否有被暂缓到结算页插屏结束后的激励视频赠礼（结算页竞速入口据此继续等待）</summary>
    public bool IsRewardVideoGiftPending => _settlementInterstitialStagePending || _pendingRewardVideoGift;

    // ==========================================
    // 当前生效的配置（按 ShopManager 的 InterAdsGroup 从 _adConfigRows 中选）
    // ==========================================
    private AdGeneralConfigRow CurrentConfig
    {
        get
        {
            string key = DefaultUserLayerKey;

            // 1. 从 ShopManager 读取当前分层对应的 InterAdsGroup
            if (ShopManager.shopManager != null)
            {
                string interAdsGroup = ShopManager.shopManager.GetInterAdsGroup();
                if (!string.IsNullOrEmpty(interAdsGroup))
                    key = interAdsGroup;
            }

            // 2. 按 key 查配置行
            AdGeneralConfigRow row;
            if (_adConfigRows.TryGetValue(key, out row) && row != null)
                return row;

            // 3. 回退到"标准"行
            if (_adConfigRows.TryGetValue(DefaultUserLayerKey, out row) && row != null)
                return row;

            // 4. 再回退到内置默认值
            return _defaultConfig;
        }
    }

    /// <summary>
    /// 启动日志：打印当前生效的广告规则配置行（adv_general_config，按 InterAdsGroup 选行）。
    /// 由 ShopManager.LogStartupLayerAndConfig 在每次启动时调用一次。
    /// </summary>
    public void LogCurrentConfig()
    {
        AdGeneralConfigRow row = CurrentConfig;
        string group = ShopManager.shopManager != null ? ShopManager.shopManager.GetInterAdsGroup() : DefaultUserLayerKey;
        Debug.Log($"[AdRule] [启动] 执行的广告规则(adv_general_config) InterAdsGroup={group} → 行Key={row.UserLayer}: " +
                  $"T1={row.T1}, T2={row.T2}, T3={row.T3}, T4={row.T4}, T5={row.T5}, " +
                  $"A1={row.A1}, A2={row.A2}, A3={row.A3}, L1={row.L1}, L2={row.L2}, L3={row.L3}, " +
                  $"D={row.D:F2}, InterAdsSwitch={row.InterAdsSwitch}");
    }

    // ==========================================
    // 便捷访问属性（供内部与其他模块调用）
    // ==========================================
    private float T1_RewardCD => CurrentConfig.T1;
    private float T2_MinPlayTime => CurrentConfig.T2;
    private float T3_PayProtect => CurrentConfig.T3;
    private float T4_ResumeProtect => CurrentConfig.T4;
    private float T5_BaseInterstitialCD => CurrentConfig.T5;
    private int A1_InterstitialFatigue => CurrentConfig.A1;
    private int A2_RewardFatigue => CurrentConfig.A2;
    private int A3_MaxFatigue => CurrentConfig.A3;
    private float L1_ExtraCD => CurrentConfig.L1;
    private float L2_ExtraCD => CurrentConfig.L2;
    private float L3_ExtraCD => CurrentConfig.L3;
    private float D1_FirstLevelAdProb => CurrentConfig.D * 100f;   // 存的是 0.30，转成 30%
    private int InterAdsSwitch => CurrentConfig.InterAdsSwitch;

    // ==========================================
    // 生命周期
    // ==========================================

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject); 
        }
        else
        {
            Destroy(gameObject);
        }   
    }

    private void Start()
    {
        string csvData = null;
        bool isCsvDone = false;

// #if Unity_Release
//         StartCoroutine(APIGateway.Instance.GameConfigApi.GetGameConfig("adv_general_config",
//             onSuccess: (response) => { csvData = response.CsvString; isCsvDone = true; },
//             onError: (error) => { isCsvDone = true; Debug.Log("服务器拉取 广告 配置失败，准备兜底 " + error); }
//         ));
//         float timeout = 2f;
//         while (!isCsvDone && timeout > 0)
//         {
//             timeout -= Time.deltaTime;
//             yield return null;
//         }
// #endif

        if (string.IsNullOrEmpty(csvData))
        {
            TextAsset textAsset = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "adv_general_config");
            csvData = textAsset?.text;
        }

        if (!string.IsNullOrEmpty(csvData))
        {
            LoadConfigFromCSV(csvData);
        }
        else
        {
            Debug.LogError("[AdRule] Failed to load CSV data.");
        }
    }

    private void Update()
    {
        if (!_isAppInBackground)
        {
            GameDataManager.Instance.UserData.TotalPlayTimeSeconds += Time.deltaTime;
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        _isAppInBackground = !hasFocus;
        if (hasFocus)
        {
            _lastAppResumeTime = DateTime.Now;
            TryRecoverLostAdResume();
        }
    }

    /// <summary>
    /// 鸿蒙部分机型只触发 OnApplicationPause、不触发 OnApplicationFocus，
    /// 这里补一个入口，保证「回前台自愈」一定能跑到。
    /// </summary>
    private void OnApplicationPause(bool paused)
    {
        if (!paused) TryRecoverLostAdResume();
    }

    /// <summary>
    /// 回前台自愈：广告展示期间切后台，SDK 的 close/fail 状态信号可能永远不补发，
    /// 而 OnShowAdsTrigger 已经把 Time.timeScale 设成 0。恢复信号一丢，
    /// timeScale 就永久停在 0 —— 结算页的金币飞行动效会定在屏幕上不落地、不消失，
    /// 所有 WaitForSeconds 也一起冻结。
    ///
    /// 触发条件：`timeScale == 0`。全工程只有 `Game.PauseGame()`（唯一调用点是广告展示信号）
    /// 会写 0，所以这里恢复不会踩到别的暂停流程；
    /// `Ads.IsPlaying` 若同时为 true，说明 close 信号彻底丢了，一并复位。
    /// </summary>
    private void TryRecoverLostAdResume()
    {
        if (Time.timeScale != 0f) return;
        if (Game.self == null || Game.self.Ads == null) return;

        if (Game.self.Ads.IsPlaying)
        {
            Debug.LogWarning("[AdRule] 回前台发现 timeScale=0 且 IsPlaying 仍为 true（close 信号丢失），强制收口");
            Game.self.Ads.IsPlaying = false;
        }

        Debug.LogWarning("[AdRule] 回前台强制 ResumeGame（补丢失的广告 close 信号）");
        Game.self.ResumeGame();
    }

    // ==========================================
    // CSV 加载（按 UserLayer 逐行读取）
    // ==========================================

    /// <summary>
    /// 加载 adv_general_config 表。
    /// 表结构：
    ///   - 字段名行（含 "T1" 和 "UserLayer"）：T1, T2, T3, T4, T5, A1, A2, A3, L1, L2, L3, D, InterAdsSwitch, UserLayer
    ///   - 数据行：每个分层一行，UserLayer 列的值为 "1"/"2"/"3"/"0"（对应 ShopLayerConfig.InterAdsGroup）
    /// </summary>
    public void LoadConfigFromCSV(string csvText)
    {
        if (string.IsNullOrEmpty(csvText))
        {
            Debug.LogError("[AdRule] CSV 为空");
            return;
        }

        string[] lines = csvText.Replace("\r", "").Split('\n');
        if (lines.Length < 2)
        {
            Debug.LogError("[AdRule] CSV 行数不足");
            return;
        }

        // 定位字段名行：含 "T1" 且含 "UserLayer"
        int headerRow = -1;
        for (int i = 0; i < Math.Min(lines.Length, 4); i++)
        {
            if (lines[i].Contains("T1") && lines[i].Contains("UserLayer"))
            {
                headerRow = i;
                break;
            }
        }

        if (headerRow < 0)
        {
            Debug.LogError("[AdRule] 未找到字段名行（需同时含 T1 和 UserLayer）");
            return;
        }

        // 构建列名 → 列索引映射
        string[] headers = lines[headerRow].Split(',');
        Dictionary<string, int> colMap = new Dictionary<string, int>();
        for (int i = 0; i < headers.Length; i++)
        {
            string h = headers[i].Trim();
            if (!string.IsNullOrEmpty(h) && !colMap.ContainsKey(h))
                colMap[h] = i;
        }

        if (!colMap.ContainsKey("UserLayer"))
        {
            Debug.LogError("[AdRule] 字段名行缺少 UserLayer 列");
            return;
        }

        _adConfigRows.Clear();

        for (int i = headerRow + 1; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (string.IsNullOrEmpty(line)) continue;

            string[] vals = line.Split(',');
            if (vals.Length < 14) continue;

            // UserLayer 值（例如 "1"/"2"/"3"/"0"）作为字典 key
            string userLayerKey = GetCell(vals, colMap, "UserLayer");
            if (string.IsNullOrEmpty(userLayerKey)) continue;

            AdGeneralConfigRow row = new AdGeneralConfigRow
            {
                UserLayer = userLayerKey,
                T1 = ParseFloat(vals, colMap, "T1"),
                T2 = ParseFloat(vals, colMap, "T2"),
                T3 = ParseFloat(vals, colMap, "T3"),
                T4 = ParseFloat(vals, colMap, "T4"),
                T5 = ParseFloat(vals, colMap, "T5"),
                A1 = (int)ParseFloat(vals, colMap, "A1"),
                A2 = (int)ParseFloat(vals, colMap, "A2"),
                A3 = (int)ParseFloat(vals, colMap, "A3"),
                L1 = ParseFloat(vals, colMap, "L1"),
                L2 = ParseFloat(vals, colMap, "L2"),
                L3 = ParseFloat(vals, colMap, "L3"),
                D = ParsePercent(vals, colMap, "D"),
                InterAdsSwitch = (int)ParseFloat(vals, colMap, "InterAdsSwitch"),
            };

            _adConfigRows[userLayerKey] = row;

            Debug.Log($"[AdRule] 加载配置行: UserLayer={userLayerKey}, " +
                      $"T1={row.T1}, T2={row.T2}, T3={row.T3}, T4={row.T4}, T5={row.T5}, " +
                      $"A1={row.A1}, A2={row.A2}, A3={row.A3}, " +
                      $"L1={row.L1}, L2={row.L2}, L3={row.L3}, D={row.D:F2}, InterAdsSwitch={row.InterAdsSwitch}");
        }

        Debug.Log($"[AdRule] 广告规则配表加载完成, 共 {_adConfigRows.Count} 个分层: [{string.Join(",", _adConfigRows.Keys)}]");
    }

    private string GetCell(string[] vals, Dictionary<string, int> colMap, string colName)
    {
        int idx;
        if (!colMap.TryGetValue(colName, out idx)) return "";
        if (idx < 0 || idx >= vals.Length) return "";
        return (vals[idx] ?? "").Trim();
    }

    private float ParseFloat(string[] vals, Dictionary<string, int> colMap, string colName)
    {
        string s = GetCell(vals, colMap, colName);
        float v;
        if (float.TryParse(s, out v)) return v;
        return 0f;
    }

    /// <summary>解析百分比列（如 "30%" → 0.30；"0" → 0；"0.5" → 0.5）</summary>
    private float ParsePercent(string[] vals, Dictionary<string, int> colMap, string colName)
    {
        string s = GetCell(vals, colMap, colName);
        if (string.IsNullOrEmpty(s)) return 0f;

        bool hasPercentSign = s.Contains("%");
        s = s.Replace("%", "").Trim();

        float v;
        if (!float.TryParse(s, out v)) return 0f;

        // "30%" → 0.30；"0.3" → 0.3；"0" → 0
        if (hasPercentSign) return v / 100f;
        // 无百分号且值 > 1 时也视为百分数（例如 "30" 表示 30%）
        if (v > 1f) return v / 100f;
        return v;
    }

    // ==========================================
    // 广告展示入口
    // ==========================================

    /// <summary>
    /// 插屏是否正在展示（bug54：结算页要弹「复购礼包」时必须避开插屏）。
    /// TryShowInterstitial 拉起到回调期间为 true。
    /// </summary>
    public bool IsInterstitialShowing { get; private set; }

    /// <summary>
    /// 插屏状态看门狗上限（秒）。
    ///
    /// ★ 为什么需要：`IsInterstitialShowing` 是"从拉起插屏到收到结束回调"的区间标记。
    ///   一旦 SDK 拉起失败但不回调（点播卡死 / 桥接异常 / 回调丢失），这个标记会永远是 true，后果是：
    ///     1. 之后所有插屏都被当成"正在播"永久拦截，再也不出广告；
    ///     2. 结算页的破冰 / 复购礼包会让位给它，**永远弹不出来**。
    ///   这里给一个远大于正常插屏时长（一般 5~30s）的上限，到点强制复位状态并唤醒等它的礼包。
    /// </summary>
    private const float InterstitialStateWatchdogSeconds = 45f;

    private Coroutine _interstitialStateWatchdog;

    /// <summary>
    /// 判定本次插屏卡死 / 播放失败，强制把「插屏在播」状态复位。
    /// ★ 只复位状态，绝不重复调用业务回调（避免同一次插屏回调两次、埋点重复）。
    /// 调用方：本类的看门狗、ShopManager 的礼包等待超时。
    /// </summary>
    public void ForceResetInterstitialState(string reason)
    {
        if (!IsInterstitialShowing) return;

        Debug.LogError($"[AdRule] 强制复位插屏状态（{reason}）：插屏拉起后长时间没有收到结束回调，" +
                       "判定为播放失败/回调丢失（不再阻塞插屏与结算礼包）");
        IsInterstitialShowing = false;

        // ★ 回调丢失时结算页的插屏阶段也跟着收尾，否则期间被暂缓的激励视频赠礼永远弹不出来
        EndSettlementInterstitialStage();
    }

    /// <summary>
    /// 插屏状态看门狗：拉起后一直等不到结束回调 → 超时强制复位，并通知等它的结算礼包补弹。
    /// </summary>
    private IEnumerator CoInterstitialStateWatchdog()
    {
        float deadline = Time.realtimeSinceStartup + InterstitialStateWatchdogSeconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            if (!IsInterstitialShowing) { _interstitialStateWatchdog = null; yield break; }
            yield return new WaitForSecondsRealtime(0.5f);
        }

        if (!IsInterstitialShowing) { _interstitialStateWatchdog = null; yield break; }

        ForceResetInterstitialState($"拉起插屏 {InterstitialStateWatchdogSeconds:F0}s 未收到任何回调");

        // 状态复位后，等它的结算礼包要能立刻补弹（否则礼包要等自己的超时才出来）
        if (ShopManager.shopManager != null)
            ShopManager.shopManager.NotifyInterstitialClosed();

        _interstitialStateWatchdog = null;
    }

    /// <summary>
    /// 展示插屏广告
    /// 流程：拦截审核 → 播广告 → onComplete 立即回调（业务继续）→ 再尝试弹赠礼
    /// </summary>
    /// <param name="onComplete">插屏结束回调（成功/失败都会回调）</param>
    /// <param name="chessGiftClearedStage">
    /// 触发本次插屏的填字玩法已通关卡数；传 -1 表示不参与插屏赠礼（如六边形玩法结算插屏）。
    /// 插屏赠礼只认填字玩法 30 关之后（见 <see cref="I3_InterstitialUnlockStage"/>），
    /// 但「首个广告 50 金币」不受此限制。
    /// </param>
    public void TryShowInterstitial(Action<bool> onComplete, int chessGiftClearedStage = -1)
    {
        // 0. 结算页礼包弹窗（破冰 / 复购）已经真实占屏 → 插屏让位。
        //    礼包弹窗是 AdsDiscountScreen（全屏），再叠一个插屏会出现「礼包弹窗 + 插屏」双弹窗。
        //    注意：礼包「已登记、正在等插屏」的状态不在此列（那是插屏优先、礼包后弹）。
        if (ShopManager.shopManager != null && ShopManager.shopManager.IsSettlementGiftBlockingInterstitial)
        {
            Debug.Log("[AdRule] 插屏让位：结算页礼包弹窗（破冰/复购）正在展示");
            AdsFailReason.SetInterstitial("插屏让位：结算页礼包弹窗（破冰/复购）正在展示，本次不发广告");
            onComplete?.Invoke(false);
            return;
        }

        // 1. 拦截审核
        if (!CanShowInterstitial())
        {
            Debug.Log($"[AdRule] 插屏拦截掉了 (当前分层配置 InterAdsSwitch={InterAdsSwitch})");
            // 具体是哪条规则拦的，见上一行 [AdRule] 被拦截(xx) 日志；这里把结论带进统一失败原因，
            // 让业务侧「调用广告插屏 False」那一行也能一眼看出是规则拦截、不是广告层没填充
            AdsFailReason.SetInterstitial("被广告规则拦截（具体规则见同一次调用的 [AdRule] 被拦截(xx) 日志）");
            onComplete?.Invoke(false);
            // 礼包可能正在等这次插屏：插屏播不了，礼包立刻补弹，别让玩家白等
            if (ShopManager.shopManager != null)
                ShopManager.shopManager.NotifyInterstitialClosed();
            return;
        }

#if !UNITY_OPENHARMONY
        AnalyticMgr.InsetAdStart("关卡插屏");
#endif

        // 2. 播广告
        IsInterstitialShowing = true;
        if (_interstitialStateWatchdog == null)
            _interstitialStateWatchdog = StartCoroutine(CoInterstitialStateWatchdog());

        Game.self.Ads.ShowInterstitial((success) =>
        {
            IsInterstitialShowing = false;
            if (success)
            {
                ReportAdShown(Define.AdType.Interstitial);

                // ★ 插屏播放次数（破冰礼包要求 > 3，C-STRAT-08）：持久化累加
                AddOneInterAdsCount();
            }

            onComplete?.Invoke(success);

            // ★ 需求（2026-11-21）：结算页破冰 / 复购礼包让位给插屏时，插屏关闭的这一刻补弹礼包弹窗。
            //   放在 onComplete 之后，让结算页流程先跑完（埋点/按钮态），再叠礼包弹窗。
            if (ShopManager.shopManager != null)
                ShopManager.shopManager.NotifyInterstitialClosed();

            if (success)
            {
                // ★ 变现体验优化（2026-12-14）：玩家关闭插屏后才弹赠礼。
                //   放到下一帧之后再判定，避免与同一时刻补弹的结算礼包（AdsDiscountScreen）叠成两个弹窗。
                StartCoroutine(CoShowInterstitialGiftAfterClosed(chessGiftClearedStage));
            }

            // 全屏广告内部收起了横幅，结束后按当前白名单界面状态恢复/保持隐藏
            ScheduleBannerRefreshAfterAd();
        });
    }

    /// <summary>
    /// 插屏关闭 → 等一小段（让结算页礼包先弹完判定）→ 弹插屏赠礼。
    /// 若此时已有更高优先级的全屏弹窗（结算礼包 / 已有赠礼窗），本次不弹、也不消耗当日次数。
    /// </summary>
    private IEnumerator CoShowInterstitialGiftAfterClosed(int chessGiftClearedStage)
    {
        yield return new WaitForSecondsRealtime(GIFT_DELAY_AFTER_INTERSTITIAL);

        TryShowInterstitialGift(chessGiftClearedStage);
    }

    // ======================= Banner 场景白名单 =======================
    // 需求（2026-12-16）：横幅只允许在「拼字玩法暂停弹窗（PauseGameScreen）」
    // 与「拼字结算页（ChessFinishView）」两个场景展示，且受插屏开关 InterAdsSwitch 与去广告状态控制；
    // 这两个界面关闭时隐藏横幅。
    // 这里用独立标志记录场景可见性：面板关闭动画期间 GameObject 仍是 active、
    // 全屏广告结束回调也可能晚于面板关闭，若只靠直接 Show/Hide 容易被时序误关或误开。
    private bool _bannerScenePauseVisible;
    private bool _bannerSceneFinishVisible;

    /// <summary>
    /// 由 PauseGameScreen / ChessFinishView 在打开、开始关闭时上报自身可见性。
    /// 仅这两个白名单场景会触发横幅显隐；其余场景调用无效。
    /// </summary>
    public void SetBannerSceneVisible(string panelName, bool visible)
    {
        bool changed = false;
        if (panelName == PanelType.PauseGameScreen)
        {
            if (_bannerScenePauseVisible != visible) { _bannerScenePauseVisible = visible; changed = true; }
        }
        else if (panelName == PanelType.ChessFinishView)
        {
            if (_bannerSceneFinishVisible != visible) { _bannerSceneFinishVisible = visible; changed = true; }
        }
        else
        {
            return;
        }

        if (changed) RefreshBannerVisibility();
    }

    /// <summary>当前是否有允许展示横幅的白名单界面处于打开状态</summary>
    private bool IsBannerAllowedSceneVisible => _bannerScenePauseVisible || _bannerSceneFinishVisible;

    /// <summary>展示 Banner（受场景白名单 + 插屏开关 + 去广告控制）</summary>
    public void TryShowBanner()
    {
        if (!IsBannerAllowedSceneVisible)
        {
            Debug.Log("[AdRule] Banner 未展示：当前不在允许展示的界面（仅拼字暂停弹窗 / 拼字结算页）");
            return;
        }

        if (!CanShowBanner())
        {
            Debug.Log("[AdRule] Banner 拦截掉了");
            return;
        }

        if (Game.self == null || Game.self.Ads == null) return;
        Game.self.Ads.ShowBanner();
    }

    /// <summary>关闭 Banner</summary>
    public void HideBannerAd()
    {
        if (Game.self == null || Game.self.Ads == null) return;
        Game.self.Ads.HideBanner();
    }

    /// <summary>按当前白名单界面与广告规则统一决定横幅显隐</summary>
    private void RefreshBannerVisibility()
    {
        if (IsBannerAllowedSceneVisible && CanShowBanner())
            TryShowBanner();
        else
            HideBannerAd();
    }

    /// <summary>
    /// 全屏广告结束后延迟一帧按场景状态重算横幅显隐：
    /// Ads_harmony 在播全屏广告前会收起横幅且不自动恢复（RestoreBannerAfterFullScreenAd 已关闭）。
    /// </summary>
    private void ScheduleBannerRefreshAfterAd()
    {
        if (!isActiveAndEnabled) return;
        StartCoroutine(CoRefreshBannerAfterAd());
    }

    private IEnumerator CoRefreshBannerAfterAd()
    {
        yield return null;
        RefreshBannerVisibility();
    }

    /// <summary>展示激励视频</summary>
    public void TryShowRewardVideo(Define.AdKey adKey, Action<bool> onComplete)
    {
        Game.self.Ads.ShowReward(adKey, (success) =>
        {
            if (success)
            {
                ReportAdShown(Define.AdType.Reward);
            }

            onComplete?.Invoke(success);
            ScheduleBannerRefreshAfterAd();
        });
    }

    /// <summary>展示提示灯道具激励视频</summary>
    public void TryShowTipToolRewardVideo(Define.AdKey adKey, Action<bool> onComplete)
    {
        Game.self.Ads.ShowTipToolReward(adKey, (success) =>
        {
            if (success)
            {
                ReportAdShown(Define.AdType.Reward);
            }

            onComplete?.Invoke(success);
            ScheduleBannerRefreshAfterAd();
        });
    }


    // ==========================================
    // 拦截审核
    // ==========================================

    /// <summary>
    /// 当前是否处于"去广告"生效期间。
    /// </summary>
    private bool IsRemoveAdsActive()
    {
        if (ShopManager.shopManager == null) return false;
        return ShopManager.shopManager.IsRemoveAdsOwned() || ShopManager.shopManager.IsRemoveAdsActive();
    }

    /// <summary>
    /// 拦截审核：当前是否允许播放插屏？
    /// </summary>
    public bool CanShowInterstitial()
    {
        var userData = GameDataManager.Instance.UserData;
        DateTime now = DateTime.Now;

        string layerKey = "1";
        if (ShopManager.shopManager != null)
            layerKey = ShopManager.shopManager.GetInterAdsGroup();

        Debug.Log($"[AdRule] 进入插屏拦截逻辑 | InterAdsGroupId={layerKey}, InterAdsSwitch={InterAdsSwitch}, " +
                  $"T1={T1_RewardCD}, T2={T2_MinPlayTime}, T3={T3_PayProtect}, T4={T4_ResumeProtect}, T5={T5_BaseInterstitialCD}, " +
                  $"L1={L1_ExtraCD}, L2={L2_ExtraCD}, L3={L3_ExtraCD}, D={D1_FirstLevelAdProb:F0}%");

        // 【★ 开关拦截】当前分层配置 InterAdsSwitch=0（如 IAP14） → 完全关闭插屏和 Banner
        if (InterAdsSwitch == 0)
        {
            Debug.Log($"[AdRule] 被拦截(开关)：当前分层 InterAdsSwitch=0，关闭插屏与 Banner");
            return false;
        }

        // 【★ 去广告拦截】去广告生效期间不播插屏
        if (IsRemoveAdsActive())
        {
            bool owned = ShopManager.shopManager != null && ShopManager.shopManager.IsRemoveAdsOwned();
            double remain = ShopManager.shopManager != null ? ShopManager.shopManager.GetRemoveAdsRemainSeconds() : 0;
            Debug.Log($"[AdRule] 被拦截插屏(去广告)：玩家已拥有永久去广告={owned}, 限时去广告剩余={remain:F0}s");
            return false;
        }

        // 【D规则】每日首关插屏概率保护
        if (userData.dayPassStageCount == 0)
        {
            if (!userData.isDayFirstLevelAdChecked)
            {
                userData.isDayFirstLevelAdChecked = true;
                float rand = UnityEngine.Random.Range(0f, 100f);
                userData.isDayFirstLevelAdAllowed = rand < D1_FirstLevelAdProb;

                Debug.Log($"[AdRule] (D规则) 每日首关插屏判定：配置概率 {D1_FirstLevelAdProb:F0}%, 随机点数 {rand:F1}, 是否允许: {userData.isDayFirstLevelAdAllowed}");

                GameDataManager.Instance.CommitGameData();
            }

            if (!userData.isDayFirstLevelAdAllowed)
            {
                Debug.Log("[AdRule] 被拦截(D规则)：每日首关插屏概率未命中");
                return false;
            }
        }

        // 【G2】游戏时间不足 T2
        if (userData.TotalPlayTimeSeconds < T2_MinPlayTime)
        {
            Debug.Log($"[AdRule] 被拦截(G2)：累计时长 {userData.TotalPlayTimeSeconds:F0}s 不足 {T2_MinPlayTime}s");
            return false;
        }

        // 【G3】付费保护
        if (userData.LastPayTimeTicks > 0)
        {
            DateTime lastPayTim = new DateTime(userData.LastPayTimeTicks);
            TimeSpan paySpan = now.Subtract(lastPayTim);
            if (paySpan.TotalSeconds < T3_PayProtect)
            {
                Debug.Log($"[AdRule] 被拦截(G3)：处于付费保护期，保护期 {T3_PayProtect}s，上次付费 {lastPayTim}");
                return false;
            }
        }

        // 【G4】切回前台保护
        TimeSpan resumeSpan = now - _lastAppResumeTime;
        if (resumeSpan.TotalSeconds < T4_ResumeProtect)
        {
            Debug.Log($"[AdRule] 被拦截(G4)：刚切回前台不足 {T4_ResumeProtect}s");
            return false;
        }

        // 【G1】激励视频互斥
        if (userData.LastRewardAdTimeTicks > 0)
        {
            TimeSpan rewardSpan = now - new DateTime(userData.LastRewardAdTimeTicks);
            if (rewardSpan.TotalSeconds < T1_RewardCD)
            {
                Debug.Log($"[AdRule] 被拦截(G1)：距离上次激励视频不足 {T1_RewardCD}s  上次激励视频播放时间戳为 {userData.LastRewardAdTimeTicks:F0}s");
                return false;
            }
        }

        // 【G5 + 疲劳度】插屏冷却
        float extraCD = 0f;
        if (userData.AdFatigueScore <= 30) extraCD = L1_ExtraCD;
        else if (userData.AdFatigueScore <= 60) extraCD = L2_ExtraCD;
        else extraCD = L3_ExtraCD;

        float totalCD = T5_BaseInterstitialCD + extraCD;

        if (userData.LastInterstitialTimeTicks > 0)
        {
            TimeSpan interstitialSpan = now - new DateTime(userData.LastInterstitialTimeTicks);
            if (interstitialSpan.TotalSeconds < totalCD)
            {
                Debug.Log($"[AdRule] 被拦截(G5)：冷却中。需 {totalCD}s（基础{T5_BaseInterstitialCD}+额外{extraCD}），当前仅过 {interstitialSpan.TotalSeconds:F0}s");
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 拦截审核：当前是否允许展示 Banner
    /// </summary>
    public bool CanShowBanner()
    {
        // 【★ 开关拦截】当前分层关闭广告
        if (InterAdsSwitch == 0)
        {
            Debug.Log($"[AdRule] Banner 被拦截(开关)：当前分层 InterAdsSwitch=0");
            return false;
        }

        // 【★ 去广告拦截】
        if (IsRemoveAdsActive())
        {
            bool owned = ShopManager.shopManager != null && ShopManager.shopManager.IsRemoveAdsOwned();
            double remain = ShopManager.shopManager != null ? ShopManager.shopManager.GetRemoveAdsRemainSeconds() : 0;
            Debug.Log($"[AdRule] Banner 被拦截(去广告)：玩家已拥有永久去广告={owned}, 限时去广告剩余={remain:F0}s");
            return false;
        }

        return true;
    }

    // ==========================================
    // 广告账单上报
    // ==========================================
    public void ReportAdShown(Define.AdType type)
    {
        var userData = GameDataManager.Instance.UserData;

        if (type == Define.AdType.Interstitial)
        {
            userData.AdFatigueScore = Mathf.Min(A3_MaxFatigue, userData.AdFatigueScore + A1_InterstitialFatigue);
            userData.LastInterstitialTimeTicks = DateTime.Now.Ticks;
            Debug.Log($"[AdRule] 记录插屏，当前疲劳度：{userData.AdFatigueScore} (上限{A3_MaxFatigue})");
        }
        else if (type == Define.AdType.Reward)
        {
            userData.AdFatigueScore = Mathf.Min(A3_MaxFatigue, userData.AdFatigueScore + A2_RewardFatigue);
            userData.LastRewardAdTimeTicks = DateTime.Now.Ticks;
            Debug.Log($"[AdRule] 记录激励视频，当前疲劳度：{userData.AdFatigueScore} (上限{A3_MaxFatigue})");
        }

        GameDataManager.Instance.CommitGameData();
    }

    // ==========================================
    // 赠礼系统（激励视频赠礼 / 插屏赠礼）
    // 需求（2026-12-14 变现体验优化）：
    //   ① 首个「灯泡道具激励视频」或「插屏」关闭后 → 感谢大弹窗 +50 金币（一次性）
    //   ② 之后每天看完前 3 个灯泡激励视频 → 小弹窗自动送金币（50 / 30 / 20）
    //   ③ 填字玩法 30 关之后，每天前 5 个插屏 → 小弹窗每次 +10 金币
    //   计数与「首个已发」标记都在 UserData（随存档落盘 + 自然日重置），避免重启刷奖励。
    // ==========================================

    /// <summary>
    /// 结算页「插屏阶段」开始（结算页奖励序列起播时调用，直到本页插屏结束才 End）。
    /// ★ 期间到点的灯泡激励视频「感谢赠礼」先暂缓，等本页插屏结束后再弹：
    ///   否则玩家用完提示灯快速通关后，赠礼协程会在结算页动画阶段就弹出感谢弹窗，
    ///   抢在结算页插屏前面（表现为「先弹广告感谢弹窗，再出插屏」）。
    /// </summary>
    public void BeginSettlementInterstitialStage()
    {
        _settlementInterstitialStagePending = true;
    }

    /// <summary>
    /// 结算页「插屏阶段」结束（插屏回调 / 本页跳过插屏 / 页面关闭兜底 / 看门狗超时）。
    /// 若期间有被暂缓的激励视频赠礼，等插屏赠礼判定与结算礼包让位完再补弹。
    /// </summary>
    public void EndSettlementInterstitialStage()
    {
        if (!_settlementInterstitialStagePending) return;
        _settlementInterstitialStagePending = false;

        if (!_pendingRewardVideoGift || _rewardVideoGiftFlushRoutine != null) return;
        _rewardVideoGiftFlushRoutine = StartCoroutine(CoFlushPendingRewardVideoGift());
    }

    private IEnumerator CoFlushPendingRewardVideoGift()
    {
        // 与插屏赠礼同样 0.3s 后起弹：让插屏自家的赠礼先判定（它若弹了，这里会等它关掉）
        yield return new WaitForSecondsRealtime(GIFT_DELAY_AFTER_INTERSTITIAL);

        var sys = SystemManager.Instance;
        // 插屏又在播 / 赠礼窗 / 结算礼包正在展示 → 等它们结束，不叠弹、不抢屏
        while (sys != null && (IsInterstitialShowing
                               || sys.PanelIsShowing(PanelType.AdsAwardScreen)
                               || sys.PanelIsShowing(PanelType.AdsDiscountScreen)))
        {
            yield return new WaitForSecondsRealtime(0.2f);
        }

        _pendingRewardVideoGift = false;
        _rewardVideoGiftFlushRoutine = null;
        TryShowRewardVideoGift();
    }

    /// <summary>
    /// 灯泡道具激励视频「领奖后」调用：等灯泡生效、提示演出收尾，再弹激励视频赠礼。
    /// 由 GetItemScreen 在 UseTips() 之后调用（弹性传入"提示演出是否还在播"的判定）。
    /// </summary>
    /// <param name="isTipEffectRunning">提示演出是否仍在播；为 null 时按固定延迟收尾</param>
    public void NotifyBulbRewardVideoFinished(Func<bool> isTipEffectRunning = null)
    {
        if (AuditConfig.IsAuditOpen)
        {
            Debug.Log("[AdRule][AuditStatus] 灯泡激励视频赠礼跳过：审核开");
            return;
        }

        StartCoroutine(CoShowRewardVideoGiftAfterTipEffect(isTipEffectRunning));
    }

    private IEnumerator CoShowRewardVideoGiftAfterTipEffect(Func<bool> isTipEffectRunning)
    {
        // 等提示光效 / 落字演出播完，避免赠礼弹窗盖住道具生效过程
        if (isTipEffectRunning != null)
        {
            yield return null;   // 先让 UseTips 的协程启动
            float deadline = Time.realtimeSinceStartup + GIFT_WAIT_TIP_EFFECT_MAX;
            while (isTipEffectRunning() && Time.realtimeSinceStartup < deadline)
                yield return new WaitForSecondsRealtime(0.1f);

            yield return new WaitForSecondsRealtime(GIFT_DELAY_AFTER_TIP_EFFECT);
        }
        else
        {
            // 六边形玩法：光效飞入字块是异步演出，没有流程锁可等，按固定时长兜底
            yield return new WaitForSecondsRealtime(GIFT_DELAY_AFTER_TIP_EFFECT_HEX);
        }

        TryShowRewardVideoGift();
    }

    /// <summary>
    /// 激励视频赠礼（非首次）：每天前 3 次，金币 50 / 30 / 20；首个广告那一次走 50 金币大弹窗。
    /// </summary>
    public void TryShowRewardVideoGift(Action onGiftClosed = null)
    {
        // ★ 结算页正好处在「插屏阶段」：感谢赠礼先暂缓，等插屏结束之后由 EndSettlementInterstitialStage 补弹
        if (_settlementInterstitialStagePending)
        {
            _pendingRewardVideoGift = true;
            Debug.Log("[AdRule] 激励视频赠礼暂缓：结算页插屏阶段进行中（避免感谢弹窗先于插屏弹出）");
            return;
        }

        var userData = GameDataManager.Instance.UserData;

        // ① 首个广告（首次）：一次性 50 金币大弹窗，不占用每日 3 次额度
        if (!userData.HasShownFirstAdGift)
        {
            if (!CanShowGiftWindow("激励视频赠礼(首个)"))
            {
                onGiftClosed?.Invoke();
                return;
            }

            userData.HasShownFirstAdGift = true;
            GameDataManager.Instance.CommitGameData();
            ShowGiftWindow(true, G6_FirstAdGiftGold, onGiftClosed);
            return;
        }

        // ② 非首次：每天最多 3 次
        if (userData.DayRewardVideoGiftCount >= R1_DailyMaxRewardGift)
        {
            Debug.Log($"[AdRule] 激励视频赠礼已达每日上限({R1_DailyMaxRewardGift})，本次不赠");
            onGiftClosed?.Invoke();
            return;
        }

        if (!CanShowGiftWindow("激励视频赠礼"))
        {
            onGiftClosed?.Invoke();
            return;
        }

        int giftGold;
        switch (userData.DayRewardVideoGiftCount)
        {
            case 0: giftGold = R2_Gold_Step1; break;
            case 1: giftGold = R2_Gold_Step2; break;
            case 2: giftGold = R2_Gold_Step3; break;
            default: onGiftClosed?.Invoke(); return;   // 兜底：不该走到
        }

        userData.DayRewardVideoGiftCount++;
        GameDataManager.Instance.CommitGameData();
        Debug.Log($"[AdRule] 激励视频赠礼：今日第 {userData.DayRewardVideoGiftCount} 次，+{giftGold} 金币");
        ShowGiftWindow(false, giftGold, onGiftClosed);
    }

    /// <summary>
    /// 插屏赠礼：首个插屏 → 50 金币大弹窗；其余只在填字玩法 30 关之后、每天前 5 个插屏、每次 10 金币。
    /// </summary>
    /// <param name="chessGiftClearedStage">本次插屏对应的填字已通关卡数；-1 表示本次插屏不参与插屏赠礼</param>
    public void TryShowInterstitialGift(int chessGiftClearedStage, Action onGiftClosed = null)
    {
        var userData = GameDataManager.Instance.UserData;

        // ① 首个广告（首次插屏）：一次性 50 金币大弹窗，不限玩法/关卡
        if (!userData.HasShownFirstAdGift)
        {
            if (!CanShowGiftWindow("插屏赠礼(首个)"))
            {
                onGiftClosed?.Invoke();
                return;
            }

            userData.HasShownFirstAdGift = true;
            GameDataManager.Instance.CommitGameData();
            ShowGiftWindow(true, G6_FirstAdGiftGold, onGiftClosed);
            return;
        }

        // ② 非填字玩法插屏（六边形结算等）不赠
        if (chessGiftClearedStage < 0)
        {
            onGiftClosed?.Invoke();
            return;
        }

        // ③ 填字 30 关之后才赠（前 30 关结算弹窗多、金币需求低）
        if (chessGiftClearedStage <= I3_InterstitialUnlockStage)
        {
            Debug.Log($"[AdRule] 插屏赠礼跳过：填字已通关 {chessGiftClearedStage} 关，未超过 {I3_InterstitialUnlockStage} 关");
            onGiftClosed?.Invoke();
            return;
        }

        if (userData.DayInterstitialGiftCount >= I1_DailyMaxInterstitialGift)
        {
            Debug.Log($"[AdRule] 插屏赠礼已达每日上限({I1_DailyMaxInterstitialGift})，本次不赠");
            onGiftClosed?.Invoke();
            return;
        }

        if (!CanShowGiftWindow("插屏赠礼"))
        {
            onGiftClosed?.Invoke();
            return;
        }

        userData.DayInterstitialGiftCount++;
        GameDataManager.Instance.CommitGameData();
        Debug.Log($"[AdRule] 插屏赠礼：今日第 {userData.DayInterstitialGiftCount} 次，+{I2_InterstitialGiftGold} 金币");
        ShowGiftWindow(false, I2_InterstitialGiftGold, onGiftClosed);
    }

    /// <summary>
    /// 弹赠礼窗前的占屏校验：避免和结算礼包（破冰/复购 AdsDiscountScreen）或已有赠礼窗叠弹。
    /// 不满足时本次直接放弃（不消耗当日次数）。
    /// </summary>
    private bool CanShowGiftWindow(string tag)
    {
        var sys = SystemManager.Instance;
        if (sys == null) return false;

        if (sys.PanelIsShowing(PanelType.AdsAwardScreen))
        {
            Debug.Log($"[AdRule] {tag} 跳过：已有赠礼窗在展示");
            return false;
        }

        if (sys.PanelIsShowing(PanelType.AdsDiscountScreen)
            || (ShopManager.shopManager != null && ShopManager.shopManager.IsSettlementGiftBlockingInterstitial))
        {
            Debug.Log($"[AdRule] {tag} 跳过：结算礼包弹窗正在展示，避免双弹窗");
            return false;
        }

        return true;
    }

    /// <summary>本地化取文案；表里没有该 key（返回 key 本身）时回落到中文原文</summary>
    private static string GetGiftTipText()
    {
        if (MultilingualManager.Instance == null) return GIFT_TIP_TEXT;

        string text = MultilingualManager.Instance.GetString(GIFT_TIP_KEY);
        return string.IsNullOrEmpty(text) || text == GIFT_TIP_KEY ? GIFT_TIP_TEXT : text;
    }

    /// <summary>
    /// 弹赠礼窗（复用 AdsAwardScreen 的领取金币交互）：
    /// 关闭按钮与下方按钮走同一回调，效果一致；金币在弹窗打开时即入账（自动获得）。
    /// </summary>
    private void ShowGiftWindow(bool firstAds, int gold, Action onGiftClosed = null)
    {
        var window = SystemManager.Instance.ShowPanel(PanelType.AdsAwardScreen).GetComponent<AdsAwardScreen>();
        window.SetContent(firstAds, gold, GetGiftTipText(), () =>
        {
            // 金币入账 + 埋点（界面显示交给弹窗内的飞入动画）
            GameDataManager.Instance.UserData.UpdateGold(gold, false, false, "广告赠礼");
            GameDataManager.Instance.CommitGameData();
            Debug.Log($"[AdRule] 赠礼发放：+{gold} 金币，首个广告赠礼={firstAds}");
            onGiftClosed?.Invoke();
        });
    }
}