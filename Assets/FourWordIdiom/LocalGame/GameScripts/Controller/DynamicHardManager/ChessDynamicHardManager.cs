using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Middleware;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// 检查关卡配置
/// </summary>
[Serializable]
public readonly struct CheckOpen
{
    public readonly int   Level;  // 第几关检查
    public readonly int   Time;   // 检查小于时间
    public readonly float Value;   // 初始e值
    
    public CheckOpen(int level, int time, float value)
    {
        Level = level;
        Time  = time;
        Value = value;
    }
}

/// <summary>
/// 关卡区间e值配置
/// </summary>
[System.Serializable]
public  class LevelDifficultyData
{
    public int groupId;        // e值id
    public  int wordChange;   // 改变的展示字
    public  float intervalE01;  // 关卡一区间的值
    public  float intervalE02;  // 关卡二区间的值
    public  float intervalE03;  // 关卡三区间的值
    public  float intervalE04;  // 关卡四区间的值
    public  float intervalE05;  // 关卡五区间的值

    public LevelDifficultyData(int groupId,int wordChange, float intervalE01, float intervalE02, float intervalE03,
        float intervalE04, float intervalE05)
    {
        this.groupId = groupId;
        this.wordChange = wordChange;
        this.intervalE01 = intervalE01;
        this.intervalE02 = intervalE02;
        this.intervalE03 = intervalE03;
        this.intervalE04 = intervalE04;
        this.intervalE05 = intervalE05;
    }
}

/// <summary>
/// 金币价值优化（H拼字V3.3 动态难度3优化）：
/// 按玩家持有资产 V 分档，给出减E系数 P 与加E系数 Q。
/// 数据来源：独立配置表 cypz_dynamicConfig_Pay（列：GoldValue 区间 / P / Q1 / Q2，区间左开右闭）
/// </summary>
[Serializable]
public class PayEffectTier
{
    public int   minV;   // 区间下界（左开，仅用于日志与排序）
    public int   maxV;   // 区间上界（右闭）；末档 999999999 视为无穷
    public float p;      // 减E系数（用道具提示时，E - Cn×P）
    public float q1;     // 加E系数：拼字进度 < QStage
    public float q2;     // 加E系数：拼字进度 >= QStage

    public PayEffectTier() { }   // Unity 序列化 / Inspector 增删项需要无参构造

    public PayEffectTier(int minV, int maxV, float p, float q1, float q2)
    {
        this.minV = minV;
        this.maxV = maxV;
        this.p = p;
        this.q1 = q1;
        this.q2 = q2;
    }

    /// <summary>区间文本，如 "(1000, 6000]"；末档显示 "(10000, +∞)"</summary>
    public string RangeText => maxV >= 999999999 ? $"({minV}, +∞)" : $"({minV}, {maxV}]";
}

/// <summary>
/// P/Q 系数计算结果（含中间量 V，仅用于日志核对）
/// </summary>
public readonly struct PayEffectFactor
{
    public readonly float  P;
    public readonly float  Q;
    public readonly double V;
    public readonly bool   Enabled;   // false = 走 1 倍（开关关 / 配置缺失 / 保护期内停用）

    // ---- 以下为日志核对用的中间量，不参与计算 ----
    public readonly string VDetail;      // V 的构成，如 “金币3200 + 灯泡3×80 + 火箭1×150 + 复活0×150”
    public readonly int    TierMaxV;     // 命中档位的上界（999999999 = 无上界）
    public readonly string TierRange;    // 命中档位区间文本，如 "(3000, 6000]"
    public readonly float  PCfg;         // 档位配置里的 P（未做 P 下限保护）
    public readonly float  Q1Cfg;        // 档位配置里的 Q1
    public readonly float  Q2Cfg;        // 档位配置里的 Q2
    public readonly int    Progress;     // 拼字关卡进度（CurrentChessStage）
    public readonly bool   PForcedZero;  // true = V 超过最高有界档，P 被强制为 0
    public readonly string DisabledReason; // Enabled=false 时的原因（开关关/分档空/保护期）

    public PayEffectFactor(float p, float q, double v, bool enabled,
                           string vDetail = "", int tierMaxV = 0, float pCfg = 1f,
                           float q1Cfg = 1f, float q2Cfg = 1f, int progress = 0,
                           bool pForcedZero = false, string disabledReason = "",
                           string tierRange = "")
    {
        P = p; Q = q; V = v; Enabled = enabled;
        VDetail = vDetail; TierMaxV = tierMaxV; PCfg = pCfg;
        Q1Cfg = q1Cfg; Q2Cfg = q2Cfg; Progress = progress;
        PForcedZero = pForcedZero; DisabledReason = disabledReason;
        TierRange = tierRange;
    }

    public static PayEffectFactor Neutral(double v = 0, string reason = "", string vDetail = "")
        => new PayEffectFactor(1f, 1f, v, false, vDetail, 0, 1f, 1f, 1f, 0, false, reason);
}

/// <summary>
/// 拼字动态难度
/// </summary>
public class ChessDynamicHardManager : MonoBehaviour
{
    public static ChessDynamicHardManager Instance;
    readonly string[] intervalFields = { "intervalE01", "intervalE02", "intervalE03", "intervalE04", "intervalE05" };
    
    [Tooltip("动态难度开关")]
    int DynamicHardIsOpen = 0;
    [Tooltip("动态难度启动关卡：低于该关不介入（成语消 2611 改进二：11 → 90，前期改由 AbilityLayer 分层）")]
    // ★ 注意：这是序列化字段，GameLobby 场景里也存了一份旧值 11，改这里必须同步改场景，否则不生效
    public int StartLevel = 100;
    
    [Tooltip("关卡开启配置")]
    public Dictionary<int, CheckOpen>  CheckLevelOpen = new Dictionary<int, CheckOpen>();
    [Tooltip("每日大于该E值减少难度")]
    public float dayEValue = 0;
    [Tooltip("每日几关前")]
    public int dayDecrLevel = 0;
    
    [Header("能力变动参数")]
    
    [Tooltip("关卡区间边界")]
    public List<int> LevelBounds = new List<int>();

    [Tooltip("关卡区间的a值变化")]
    public List<float> aValues = new List<float>();
    [Tooltip("关卡区间的难度变化")]
    public List<int> difficultyModes = new List<int>();
    
    [Space(10)]
    [Header("不同关卡区间的E值变化参数配置")]
    [Tooltip("道具使用E值减少参数")]
    public List<float> PropsReduction = new List<float>();
    [Tooltip("初段时间阈值 前10关")]
    public List<float> TimeThresholds0 = new List<float>();
    public List<float> EChanges0 = new List<float>();
    [Tooltip("一阶段时间阈值 11-20")]
    public List<float> TimeThresholds1 = new List<float>();
    public List<float> EChanges1 = new List<float>();
    [Tooltip("二阶段时间阈值 21-60")]
    public List<float> TimeThresholds2 = new List<float>();
    public List<float> EChanges2 = new List<float>();
    [Tooltip("三阶段时间阈值 61-200")]
    public List<float> TimeThresholds3 = new List<float>();
    public List<float> EChanges3 = new List<float>();
    [Tooltip("四阶段时间阈值 201-500")]
    public List<float> TimeThresholds4 = new List<float>();
    public List<float> EChanges4 = new List<float>();
    [Tooltip("五阶段时间阈值 500以上")]
    public List<float> TimeThresholds5 = new List<float>();
    public List<float> EChanges5 = new List<float>();
    
    [Tooltip("关卡区间的操作配置")]
    public List<LevelDifficultyData> LevelDifficultyDatas = new List<LevelDifficultyData>();

    [Space(10)]
    [Header("金币价值优化（P/Q 系数，H拼字V3.3）")]
    public int PayEffectSwitch = 1;
    /// <summary>主表里是否显式配了 cypz_payEffectSwitch（没配 = 默认开启）</summary>
    private bool payEffectSwitchFromConfig;

    /// <summary>
    /// 内置默认分档表：与 cypz_dynamicConfig_Pay 策划表保持一致。
    /// 该需求默认开启 —— 服务器表没建好 / 兜底包没打进 / 断网拉不到配置时，仍按这张表生效，
    /// 不会因为配置缺失而静默变成 P=Q=1。策划要调档只需改表，无需发版。
    /// 区间左开右闭，末档 999999999 视为无穷。
    /// </summary>
    private static readonly PayEffectTier[] DefaultPayEffectTiers =
    {
        new PayEffectTier(0,     1000,      1f,   1f,   1f),
        new PayEffectTier(1000,  2000,      0.8f, 1.2f, 1.3f),
        new PayEffectTier(2000,  3000,      0.5f, 1.4f, 1.5f),
        new PayEffectTier(3000,  6000,      0.3f, 1.6f, 1.8f),
        new PayEffectTier(6000,  10000,     0.1f, 1.8f, 2f),
        new PayEffectTier(10000, 999999999, 0f,   2f,   2.5f),
    };

    [Tooltip("Q2 的拼字关卡进度门槛：CurrentChessStage >= 该值 用 Q2，否则用 Q1（表头固定写 ≥1000）")]
    public int PayEffectQStage = 1000;

    [Tooltip("已废弃：P 不再设下限，直接取 cypz_dynamicConfig_Pay 表里的值（末档 10000_999999999 的 P=0 即为需求）")]
    public float PayEffectPMin = 0.1f;

    [Tooltip("付费保护期内是否停用 P/Q（1=停用，P=Q=1）。避免与 cypz_payProtect 的降2档互相抵消")]
    public int PayEffectProtectReset = 1;

    [Tooltip("资产分档（由 cypz_dynamicConfig_Pay 解析：区间 左开右闭 / P / Q1 / Q2）")]
    public List<PayEffectTier> PayEffectTiers = new List<PayEffectTier>();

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

    // Start is called before the first frame update
    public void Initialized()
    {
         StartCoroutine(LoadDynamicConfig());
    }

    public bool IsOpenDynamicHard()
    {
        return DynamicHardIsOpen == 1;
    }

    #region 付费保护（LoclalGameConfig 的 cypz_payProtect = X_D）

    /// <summary>Egroup ≥ 该值 = 正在被加难度，付费保护才降档（4 = 从 -1 字这一档开始保护）</summary>
    public const int PayProtectGroupThreshold = 4;

    /// <summary>保护期内实际使用的档位 = Egroup − 该值</summary>
    public const int PayProtectGroupOffset = 2;

    /// <summary>
    /// ★ 任一内购支付成功时调用（4 条支付成功链路统一走这里）：
    /// 到期时刻 = 支付时刻 + D 天；已有未过期保护时取更晚的那个（不叠加）。
    /// 立即落盘，避免"买完杀进程"丢保护。
    /// </summary>
    /// <param name="source">调用来源，仅用于日志</param>
    public static void RecordPayProtect(string source)
    {
        if (!LocalGameConfig.PayProtectSwitch)
        {
            Debug.Log($"<color=#00FFFF>[动态难度 付费保护]</color> 开关已关闭（cypz_payProtect X=0），不记录。来源:{source}");
            return;
        }

        int days = LocalGameConfig.PayProtectDays;
        if (days <= 0)
        {
            Debug.Log($"<color=#00FFFF>[动态难度 付费保护]</color> 保护天数为 {days}，不记录。来源:{source}");
            return;
        }

        if (GameDataManager.Instance == null) return;

        ChessDynamicHardSave save = GameDataManager.Instance.ChessDynamicHardSave;
        if (save == null) return;

        // ★ 起始时间与去广告权益一致：用 GameTime.Now（服务器时间），
        //   不用设备时间 —— 玩家改表调到未来买、再调回来，保护期不会凭空变长/变短。
        //   口径：任一支付时刻 + D 天，不做跨天的 0 点归一化
        DateTime endTime = GameTime.Now.AddDays(days);
        bool changed = save.SetPayProtectEnd(endTime);
        save.SaveData();

        Debug.Log($"<color=#00FFFF>[动态难度 付费保护]</color> {source} 支付成功 → " +
                  (changed
                      ? $"保护到期时刻更新为 <b>{save.PayProtectEndTime}</b>（服务器时间 + {days} 天）"
                      : $"原保护 {save.PayProtectEndTime} 更晚，保持不变") +
                  $" | 剩余 {save.GetPayProtectRemainDays():F2} 天");
    }

    /// <summary>当前是否处于付费保护期（含开关判断）</summary>
    public bool IsPayProtectActive()
    {
        return GameDataManager.Instance != null
               && GameDataManager.Instance.ChessDynamicHardSave.IsPayProtectActive();
    }

    #endregion
    /// <summary>
    /// 加载动态配置表
    /// </summary>
    private IEnumerator LoadDynamicConfig()
    {
        string dynamicCsvData = null;
        string levelCsvData = null;
        string payGoldCsvData = null;          // ★ 金币价值优化独立表 cypz_dynamicConfig_Pay
        // 🌟 1. 定义三把锁
        bool isDynamicDone = false;
        bool isLevelDone = false;
        bool isPayDone = false;
        // ==========================================
        // 1. 获取主配置 (dynamicConfig)
        // ==========================================
        StartCoroutine( APIGateway.Instance.GameConfigApi.GetGameConfig("cypz_dynamicConfig",
            onSuccess: (response) => { dynamicCsvData = response.CsvString; isDynamicDone = true;},
            onError:   (error) => {isDynamicDone = true; Debug.Log("服务器拉取 cypz_dynamicConfig 配置失败，准备兜底"); }
        ));
        // ==========================================
        // 2. 获取关卡难度配置 (cypz_levelDifficultyChange)
        // ==========================================
        StartCoroutine(  APIGateway.Instance.GameConfigApi.GetGameConfig("cypz_levelDifficultyChange",
            onSuccess: (response) => { levelCsvData = response.CsvString; isLevelDone = true;},
            onError:   (error) => {isLevelDone = true; Debug.Log("服务器拉取 cypz_levelDifficultyChange 难度配置失败，准备兜底"); }
        ));
        // ==========================================
        // 3. 获取金币价值配置 (cypz_dynamicConfig_Pay)：按 V 区间给出 P/Q1/Q2
        // ==========================================
        StartCoroutine(  APIGateway.Instance.GameConfigApi.GetGameConfig("cypz_dynamicConfig_Pay",
            onSuccess: (response) => { payGoldCsvData = response.CsvString; isPayDone = true; },
            onError:   (error) => { isPayDone = true; Debug.Log("服务器拉取 cypz_dynamicConfig_Pay 配置失败，准备兜底"); }
        ));

        float timeout = 5f;
        while (!(isDynamicDone && isLevelDone && isPayDone) && timeout > 0)
        {
            timeout -= Time.deltaTime;
            yield return null;
        }
        
        // ==========================================
        // 3. 执行断网兜底逻辑 (读取本地 Bundle)
        // ==========================================
        if (string.IsNullOrEmpty(dynamicCsvData))
        {
            TextAsset csvFile = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "cypz_dynamicConfig");
            dynamicCsvData = csvFile?.text;
            NowConfigSource = csvFile != null ? "本地gameinfo包" : "缺失";
        }
        else
        {
            NowConfigSource = "服务器";
        }
        if (string.IsNullOrEmpty(levelCsvData))
        {
            TextAsset levelCsvFile = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "cypz_levelDifficultyChange");
            levelCsvData = levelCsvFile?.text;
        }
        if (string.IsNullOrEmpty(payGoldCsvData))
        {
            TextAsset payCsvFile = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "cypz_dynamicConfig_Pay");
            payGoldCsvData = payCsvFile?.text;
            PayConfigSource = payCsvFile != null ? "本地gameinfo包" : "缺失";
        }
        else
        {
            PayConfigSource = "服务器";
        }
        
        // ==========================================
        // 4. 解析生效
        // ==========================================
        if (!string.IsNullOrEmpty(dynamicCsvData))
            ConverCSVToJSON(dynamicCsvData);
        else
            Debug.LogError("Failed to load cypz_dynamicConfig csv data.");
        
        if (!string.IsNullOrEmpty(levelCsvData))
            ConvertLevelCSVToJSON(levelCsvData);
        else
            Debug.LogError("Failed to load cypz_levelDifficultyChange csv data.");

        // ★ 金币价值表：必须在 ConverCSVToJSON 之后解析（主表里若残留旧格式 cypz_payEffect，以独立表为准）
        if (!string.IsNullOrEmpty(payGoldCsvData))
            ParsePayTable(payGoldCsvData);
        else
            Debug.LogWarning("未读到 cypz_dynamicConfig_Pay，金币价值 P/Q 将按 1 倍处理（等同于关闭）");

        // 配置装载结果自检：开关是否真的打开、两张表的解析结果是否齐全
        string gateLog = "";
        if (CheckLevelOpen.TryGetValue(1, out var g1))
            gateLog += $"第1关≤{g1.Time}s→E={g1.Value}；";
        if (CheckLevelOpen.TryGetValue(4, out var g4))
            gateLog += $"第4关≤{g4.Time}s→E={g4.Value}；";
        Debug.Log($"<color=#00FFFF>[动态难度-装载完成]</color> 来源:{(string.IsNullOrEmpty(NowConfigSource) ? "未知" : NowConfigSource)} | " +
                  $"开关(DynamicHardIsOpen):<b>{DynamicHardIsOpen}</b> | " +
                  $"提前激活门槛:{CheckLevelOpen.Count}条{(gateLog.Length > 0 ? $"（{gateLog}）" : "（缺失）")} | " +
                  $"难度档位:{LevelDifficultyDatas.Count}档 | 关卡区间:{LevelBounds.Count}段 | 简单模式配置:{difficultyModes.Count}项 | 每日减负:E≥{dayEValue}/{dayDecrLevel}关 | " +
                  $"金币价值:档位={(PayEffectTiers.Count > 0 ? PayEffectTiers.Count.ToString() : "0(用内置默认表6档)")}(来源:{(string.IsNullOrEmpty(PayConfigSource) ? "未读到" : PayConfigSource)})/开关={(payEffectSwitchFromConfig ? (PayEffectSwitch == 1 ? "1(显式)" : "0(显式关闭)") : "默认开启")}/Q门槛={PayEffectQStage}关/保护期停用={PayEffectProtectReset}");
    }

    /// <summary>金币价值表来源（服务器 / 本地包），仅用于日志</summary>
    private string PayConfigSource;

    /// <summary>本次配置来源（服务器 / 本地包），仅用于日志</summary>
    private string NowConfigSource;
    
    #region  解析能力参数
    /// <summary>
    /// 读取关卡难度配置
    /// </summary>
    /// <param name="data"></param>
    private void ConvertLevelCSVToJSON(string data)
    {
        LevelDifficultyDatas.Clear();
        
        string[] lines = data.Split(new[] { '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries);
        for (int i = 2; i < lines.Length; i++)
        {
            string[]  fields = lines[i].Split(',', System.StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length >= 6)
            {
                if (int.TryParse(fields[1], out int word)
                    && float.TryParse(fields[2], out float e1)
                    && float.TryParse(fields[3], out float e2)
                    && float.TryParse(fields[4], out float e3)
                    && float.TryParse(fields[5], out float e4)
                    && float.TryParse(fields[6], out float e5))
                {
                    LevelDifficultyDatas.Add(new LevelDifficultyData(i - 2, word, e1, e2, e3, e4, e5));
                }
                else
                {
                    Debug.LogWarning($"解析难度能力值数据失败: {lines[i]}");
                }
            }
            else
            {
                Debug.LogWarning($"跳过行 {i + 1}: 字段不足.");
            }
        }
        
        // 按E值区间排序，确保后续查找正确
        LevelDifficultyDatas.Sort((a, b) => a.intervalE01.CompareTo(b.intervalE01));

    }

    
    private void ConverCSVToJSON(string data)
    {
        // ★ 必须按「CSV 逻辑行」切分：描述列里可能含换行（如 cypz_difficultChange 的说明文字），
        //   直接 Split('\n') 会把这个参数行劈成两半，导致整行 paramId 对不上、参数静默丢失。
        List<string> lines = SplitCsvRecords(data);

        for (int i = 2; i < lines.Count; i++)
        {
            string[] fields = ToolUtil.ParseCsvLineKeepQuotes(lines[i]);
            if (fields.Length >= 3)
            {
                string paramId = fields[0].Trim();
                string description = fields[1].Trim();
                string valueStr = TrimOuterQuotes(fields[2].Trim());
                if (paramId == "cypz_dynamicLevel3")
                {
                    string[] values = valueStr.Split('_');
                    if (values.Length >= 2)
                    {
                        int.TryParse(values[0], out DynamicHardIsOpen);
                        string[] level2 = values[1].Split(',');
                        string[] level3 = values[2].Split(',');
                        CheckOpen checkOpen2 = new CheckOpen(2, int.Parse(level2[0].Trim()), float.Parse(level2[1].Trim()));
                        CheckOpen checkOpen5 = new CheckOpen(5, int.Parse(level3[0].Trim()), float.Parse(level3[1].Trim()));
                        // 与 WT 保持一致：重复初始化时不再抛 ArgumentException
                        if (!CheckLevelOpen.ContainsKey(1))
                        {
                            CheckLevelOpen.Add(1, checkOpen2);
                        }

                        if (!CheckLevelOpen.ContainsKey(4))
                        {
                            CheckLevelOpen.Add(4, checkOpen5);
                        }
                    }
                }else if (paramId == "cypz_dynamicLevel3E")
                {
                    // Debug.Log("处理能力变动： " + valueStr);
                    ParseDynamicLevelConfig(valueStr);
                }else if (paramId == "cypz_dynamicLevelDayword")
                {
                    string[] values = valueStr.Split('_');
                    float.TryParse(values[0], out dayEValue);
                    int.TryParse(values[1], out dayDecrLevel);
                    GameDataManager.Instance.ChessDynamicHardSave.ReduceWord = dayDecrLevel;
                    // Debug.Log("是否进行了初始化？ " + GameDataManager.Instance.ChessDynamicHardSave.ReduceWord);
                }else if (paramId == "cypz_cv_a")
                {
                    string[] values = valueStr.Split('_');
                    values.ToList().ForEach(v =>
                    { 
                        if(float.TryParse(v, out float num))
                            aValues.Add(num);
                    });
                }else if (paramId == "cypz_difficultChange")
                {
                    string[] values = valueStr.Split('_');
                    values.ToList().ForEach(v =>
                    {
                        if(int.TryParse(v, out int num))
                            difficultyModes.Add(num);
                    });
                }
                // ===== 金币价值优化（H拼字V3.3 动态难度3优化）=====
                // 档位数据已拆到独立表 cypz_dynamicConfig_Pay（见 ParsePayTable）；
                // 主表这里只保留"可选"的开关/门槛覆盖项，配了就生效，不配就用默认。
                else if (paramId == "cypz_payEffectSwitch")
                {
                    if (int.TryParse(valueStr, out int sw)) { PayEffectSwitch = sw; payEffectSwitchFromConfig = true; }
                }
                else if (paramId == "cypz_payEffectQStage")
                {
                    if (int.TryParse(valueStr, out int qStage)) PayEffectQStage = qStage;
                }
                else if (paramId == "cypz_payEffectPMin")
                {
                    if (float.TryParse(valueStr, out float pMin)) PayEffectPMin = pMin;
                }
                else if (paramId == "cypz_payEffectProtectReset")
                {
                    if (int.TryParse(valueStr, out int pr)) PayEffectProtectReset = pr;
                }
                // 兼容旧配置：若主表里还留着 cypz_payEffect 分档行，也能解析（格式：上界V,P,Q1,Q2_...）
                else if (paramId == "cypz_payEffect")
                {
                    ParseLegacyPayEffectTiers(valueStr);
                }
            }
            else
            {
                Debug.LogWarning($"Skipping line {i + 1}: Not enough fields.");
            }
        }
    }

    /// <summary>
    /// 按 CSV 逻辑行切分数据：引号内的换行不当作行尾。
    /// 原实现直接 Split('\n','\r')，遇到"描述列里带换行"的参数行会把一行劈成两行，
    /// 造成 paramId 丢失（cypz_difficultChange 就是这样没被读到的，进而让 difficultyModes 为空，
    /// 最终在 GetHardMode 越界、关卡创建中断、结算页卡死）。
    /// </summary>
    private static List<string> SplitCsvRecords(string data)
    {
        var records = new List<string>();
        if (string.IsNullOrEmpty(data)) return records;

        var sb = new System.Text.StringBuilder();
        bool inQuote = false;

        for (int i = 0; i < data.Length; i++)
        {
            char c = data[i];

            if (c == '"')
            {
                // CSV 的 "" 转义：原样保留，交给 ParseCsvLineKeepQuotes 处理
                if (inQuote && i + 1 < data.Length && data[i + 1] == '"')
                {
                    sb.Append("\"\"");
                    i++;
                    continue;
                }
                inQuote = !inQuote;
                sb.Append(c);
                continue;
            }

            if (!inQuote && (c == '\n' || c == '\r'))
            {
                if (c == '\r' && i + 1 < data.Length && data[i + 1] == '\n') i++; // CRLF 只算一次
                if (sb.Length > 0)
                {
                    records.Add(sb.ToString());
                    sb.Clear();
                }
                continue;
            }

            sb.Append(c);
        }

        if (sb.Length > 0) records.Add(sb.ToString());
        return records;
    }

    /// <summary>
    /// 解析能力变动参数配置
    /// </summary>
    /// <param name="valueStr">JSON格式的配置字符串</param>
    private void ParseDynamicLevelConfig(string valueStr)
    {
        string cleanedJson = valueStr.Trim();
        if (cleanedJson.StartsWith("\"") && cleanedJson.EndsWith("\""))
        {
            cleanedJson = cleanedJson.Substring(1, cleanedJson.Length - 2);
        }
        // 替换全角字符为半角字符
        cleanedJson = cleanedJson.Replace("_", ",")
            .Replace("：", ":")
            .Replace("\"\"", "\"");
        
        // Debug.Log($"清理后的JSON: {cleanedJson}");
        JObject configObj = JObject.Parse(cleanedJson);
        
        // 解析关卡区间边界
        if (configObj["n"] != null)
        {
            string[] bounds = configObj["n"].ToString().Split(',');
            for (int i = 0; i < bounds.Length; i++)
            {
                if (int.TryParse(bounds[i], out var tmp))
                    LevelBounds.Add(tmp);
            }
        }
        // 即系道具使用E值减少参数
        if (configObj["c"] != null)
        {
            string[] reductions = configObj["c"].ToString().Split(',');
            for (int i = 0; i < reductions.Length; i++)
            {
                if(float.TryParse(reductions[i], out var tmp))
                    PropsReduction.Add(tmp);
            }
        }
        // 解析初始阶段参数
        ParseLevelConfig(configObj, "time0", "e0", TimeThresholds0, EChanges0);
        // 解析一阶段参数
        ParseLevelConfig(configObj, "time1", "e1", TimeThresholds1, EChanges1);
        // 解析二阶段参数
        ParseLevelConfig(configObj, "time2", "e2", TimeThresholds2, EChanges2);
        // 解析三阶段参数
        ParseLevelConfig(configObj, "time3", "e3", TimeThresholds3, EChanges3);
        // 解析四阶段参数
        ParseLevelConfig(configObj, "time4", "e4", TimeThresholds4, EChanges4);
        // 解析五阶段参数
        ParseLevelConfig(configObj, "time5", "e5", TimeThresholds5, EChanges5);
    }

    private void ParseLevelConfig(JObject configObj, string timeKey, string eKey, List<float> timeThresholds,
        List<float> eChanges)
    {
        if (configObj[timeKey] != null)
        {
            string[] times = configObj[timeKey].ToString().Split(',');
            for (int i = 0; i < times.Length; i++)
            {
                if(float.TryParse(times[i], out var tmp))
                    timeThresholds.Add(tmp);
            }
        }

        if (configObj[eKey] != null)
        {
            string[] changes = configObj[eKey].ToString().Split(',');
            for (int i = 0; i < changes.Length; i++)
            {
                if (float.TryParse(changes[i], out var tmp))
                    eChanges.Add(tmp);
            }
        }
    }
    
    /// <summary>
    /// 移除字符串首尾的双引号（如果存在）。
    /// 不存在或长度不足2时返回原字符串。
    /// </summary>
    /// <param name="input">原始字符串</param>
    /// <returns>去壳后的字符串</returns>
    private string TrimOuterQuotes(string input)
    {
        if (input.Length >= 2 && input[0] == '"' && input[^1] == '"')
            return input[1..^1];        // .NET 6/Unity 2021.2+ 可用
        // 旧版本兼容写法：
        // return input.Substring(1, input.Length - 2);
        return input;
    }
    #endregion
 
    /// <summary>
    /// 给定e值获取难度值
    /// </summary>
    /// <param name="currentEValue">当前E值</param>
    /// <param name="level">当前关卡</param>
    /// <returns>LevelDifficultyData</returns>
    private LevelDifficultyData GetLevelDifficultyDataByEValue(float currentEValue, int level)
    {
        if (LevelDifficultyDatas == null || LevelDifficultyDatas.Count == 0)
        {
            Debug.LogWarning("难度能力值数据未初始化");
            return null;
        }
        int idx = 0;
        // 找到 level 所在的区间序号
        for (; idx < LevelBounds.Count && level > LevelBounds[idx]; idx++) { }
        // 取对应字段值（反射只做一次，可缓存）
        var field = intervalFields[Mathf.Min(idx, intervalFields.Length - 1)];
        // 一次遍历即可
        foreach (var data in LevelDifficultyDatas)
        {
            var limit = (float)typeof(LevelDifficultyData).GetField(field).GetValue(data);
            if (currentEValue <= limit) return data;
        }
         // 兜底用最后一档
        return LevelDifficultyDatas[^1];
    }
    
    /// <summary>
    /// 按档位号（groupId / Egroup）取难度配置；找不到返回 null。
    /// 用于付费保护的降档读取（档位 → 初始字 的映射全局固定，与关卡区间无关）。
    /// </summary>
    private LevelDifficultyData GetLevelDifficultyDataByGroupId(int groupId)
    {
        if (LevelDifficultyDatas == null) return null;
        foreach (var data in LevelDifficultyDatas)
        {
            if (data != null && data.groupId == groupId) return data;
        }
        return null;
    }

    #region 金币价值优化（P/Q 系数）

    /// <summary>
    /// 解析独立配置表 cypz_dynamicConfig_Pay。
    /// 表结构（前 2 行为表头，从第 3 行起是数据）：
    /// <code>
    /// 玩家持有金币价值 V（左开右闭）, 减E系数, 加E系数, 加E系数(进度≥1000)
    /// GoldValue,                       P,      Q1,     Q2
    /// 0_1000,                          1,      1,      1
    /// 1000_2000,                       0.8,    1.2,    1.3
    /// ...
    /// 10000_999999999,                 0,      2,      2.5
    /// </code>
    /// 第一列是"下界_上界"（左开右闭），末档上界写 999999999 表示无穷。
    /// 解析失败时留空表 → GetPayEffectFactor 返回 1 倍，行为与旧版本一致。
    /// </summary>
    private void ParsePayTable(string data)
    {
        PayEffectTiers.Clear();
        if (string.IsNullOrEmpty(data)) return;

        var records = SplitCsvRecords(data);

        for (int i = 2; i < records.Count; i++)   // 跳过 2 行表头
        {
            string[] fields = ToolUtil.ParseCsvLineKeepQuotes(records[i]);
            if (fields == null || fields.Length < 4) continue;

            string range = TrimOuterQuotes(fields[0]).Trim();
            if (range.Length == 0 || !range.Contains("_")) continue;

            string[] rg = range.Split('_');
            if (rg.Length < 2) continue;
            if (!int.TryParse(rg[0].Trim(), out int lo)) continue;
            if (!int.TryParse(rg[1].Trim(), out int hi)) continue;

            if (!float.TryParse(TrimOuterQuotes(fields[1]).Trim(), out float p)) continue;
            if (!float.TryParse(TrimOuterQuotes(fields[2]).Trim(), out float q1)) continue;
            if (!float.TryParse(TrimOuterQuotes(fields[3]).Trim(), out float q2)) continue;

            PayEffectTiers.Add(new PayEffectTier(lo, hi, p, q1, q2));
        }

        SortPayEffectTiers();

        Debug.Log($"<color=#00FFFF>[动态难度-金币价值表]</color> cypz_dynamicConfig_Pay 解析完成：<b>{PayEffectTiers.Count}</b> 档" +
                  (PayEffectTiers.Count > 0 ? $"（{PayEffectTiers[0].RangeText} ~ {PayEffectTiers[^1].RangeText}）" : "（未读到有效行）"));
    }

    /// <summary>
    /// 兼容旧格式（主表 cypz_payEffect 行）："上界V,P,Q1,Q2_上界V,P,Q1,Q2_..."，末档上界写 -1 表示无穷。
    /// 新配置请用 cypz_dynamicConfig_Pay，这里只为老包/灰度期兜底。
    /// </summary>
    private void ParseLegacyPayEffectTiers(string valueStr)
    {
        PayEffectTiers.Clear();
        if (string.IsNullOrEmpty(valueStr)) return;

        foreach (var seg in valueStr.Split('_'))
        {
            // 分隔符放宽：逗号 / 分号 / 竖线都认。
            string[] f = seg.Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries);
            if (f.Length < 4) continue;
            if (!int.TryParse(f[0].Trim(), out int maxV)) continue;
            if (!float.TryParse(f[1].Trim(), out float p)) continue;
            if (!float.TryParse(f[2].Trim(), out float q1)) continue;
            if (!float.TryParse(f[3].Trim(), out float q2)) continue;
            int lo = 0;
            if (PayEffectTiers.Count > 0) lo = PayEffectTiers[^1].maxV < 0 ? 0 : PayEffectTiers[^1].maxV;
            PayEffectTiers.Add(new PayEffectTier(lo, maxV < 0 ? int.MaxValue : maxV, p, q1, q2));
        }

        SortPayEffectTiers();
        Debug.LogWarning($"[动态难度-金币价值表] 检测到旧格式 cypz_payEffect（{PayEffectTiers.Count} 档），建议迁移到独立表 cypz_dynamicConfig_Pay");
    }

    private void SortPayEffectTiers()
    {
        // 按上界升序，保证"取第一个 V<=上界"的顺序正确
        PayEffectTiers.Sort((a, b) => a.maxV.CompareTo(b.maxV));
    }


    /// <summary>
    /// 玩家持有资产 V = 持有金币 + 灯泡×价 + 火箭×价 + 复活×价。
    /// ★ 价格读 AppGameSettings 常量，不读 toolInfo.cost：后者是存盘字段，会被旧档/礼包改写。
    /// </summary>
    public double CalcHoldValue() => CalcHoldValue(out _);

    /// <summary>
    /// 同上，额外带出 V 的构成明细（仅用于日志核对）。
    /// </summary>
    public double CalcHoldValue(out string detail)
    {
        var user = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        if (user == null) { detail = "UserData 未初始化"; return 0; }

        int ToolCount(int id)
        {
            if (user.toolInfo == null) return 0;
            if (!user.toolInfo.TryGetValue(id, out var info) || info == null) return 0;
            return Mathf.Max(0, info.count);
        }

        int gold   = Mathf.Max(0, user.Gold);
        int c102   = ToolCount(102);   // 灯泡
        int c104   = ToolCount(104);   // 火箭
        int c105   = ToolCount(105);   // 复活

        int price102 = AppGameSettings.ShopItems.SingleHintCost;    // 80
        int price104 = AppGameSettings.ShopItems.AutoCompleteCost;  // 150
        int price105 = AppGameSettings.ShopItems.ReStartCost;       // 150

        double v = gold
                 + c102 * (double)price102
                 + c104 * (double)price104
                 + c105 * (double)price105;

        detail = $"金币 {gold} + 灯泡 {c102}×{price102} + 火箭 {c104}×{price104} + 复活 {c105}×{price105} = {v:F0}";
        return v;
    }

    /// <summary>
    /// 取本次结算应使用的 P/Q 系数。
    /// 该需求**默认开启**：只有主表显式配 cypz_payEffectSwitch=0 才关闭；
    /// 档位优先用 cypz_dynamicConfig_Pay，读不到则回落到内置默认分档表。
    /// 返回 Enabled=false 时 P=Q=1，仅出现在"显式关闭"或"付费保护期内停用"两种情况。
    /// </summary>
    public PayEffectFactor GetPayEffectFactor()
    {
        double v = CalcHoldValue(out string vDetail);

        // 开关默认开启：没显式配置 → 视为开启
        bool enabled = !payEffectSwitchFromConfig || PayEffectSwitch == 1;
        if (!enabled)
            return PayEffectFactor.Neutral(v, $"开关被显式关闭（cypz_payEffectSwitch={PayEffectSwitch}）", vDetail);

        // 档位表：配置读到就用配置，读不到用内置默认表（保证"默认开启"不依赖后台/兜底包）
        bool usingDefault = PayEffectTiers == null || PayEffectTiers.Count == 0;
        var tiers = usingDefault ? new List<PayEffectTier>(DefaultPayEffectTiers) : PayEffectTiers;
        string tierSource = usingDefault ? "内置默认表" : (string.IsNullOrEmpty(PayConfigSource) ? "配置表" : PayConfigSource);

        // 付费保护期内停用：cypz_payProtect 是"支付后降2档（更容易）"，与"资产高则更难"方向相反，
        // 两条同时生效会互相抵消，出现"保护期内没感觉、到期突然变难"的悬崖。
        if (PayEffectProtectReset == 1 && IsPayProtectActive())
            return PayEffectFactor.Neutral(v, "付费保护期内停用（cypz_payEffectProtectReset=1）", vDetail);

        // 区间左开右闭：取第一个 V <= 上界 的档
        PayEffectTier hit = tiers[^1];
        foreach (var tier in tiers)
        {
            if (v <= tier.maxV) { hit = tier; break; }
        }

        int progress = GameDataManager.Instance != null && GameDataManager.Instance.UserData != null
            ? GameDataManager.Instance.UserData.CurrentChessStage
            : 0;

        // P 直接取表值，不再设下限：末档 (10000, +∞) 配的 P=0 即为"V>10000 时 P=0"的需求
        float pCfg = hit.p;
        float p = pCfg;
        bool pForcedZero = pCfg <= 0.0001f;

        float q = progress >= PayEffectQStage ? hit.q2 : hit.q1;

        return new PayEffectFactor(p, q, v, true, vDetail, hit.maxV, pCfg, hit.q1, hit.q2,
                                   progress, pForcedZero, "",
                                   hit.RangeText + (usingDefault ? " [内置默认表]" : ""));
    }

    #endregion

    /// <summary>
    /// 检查是否需要改变难度
    /// </summary>
    /// <param name="level">关卡</param>
    /// <returns></returns>
    public int CheckLevelHardChange(int level)
    {
        int change = 0;
        if (!IsOpenDynamicHard()) return change;

        if (!GameDataManager.Instance.ChessDynamicHardSave.IsEnergy) return change;

        // ★ 老用户升级口径（2026-12-08 策划）：
        //   · 关卡进度 > 100：变体包已无内容（AbilityPackRouter.VariantEndLevel = 100），
        //     按 cypz_levelDifficultyChange 正常生效动态难度；
        //   · 关卡进度 1~100：难度由「能力分层变体包」负责（E∈[12,18]→高手、E>18→大师、其余→标准），
        //     动态难度**不再介入**，否则同一个号会同时吃到「高手包（初始字更少）+ 动态难度再减 N 字」的双重加难。
        //   · 注意：90~100 关的 E 值仍会在结算时正常累积（AdjustEnergyValue 不受此处影响），
        //     只是不改字；到 101 关直接按已积累的 E 生效，不会出现"过 100 关从 0 开始"的断层。
        if (level <= AbilityPackRouter.VariantEndLevel)
        {
            int layer = GameDataManager.Instance != null && GameDataManager.Instance.UserData != null
                ? GameDataManager.Instance.UserData.abilityLayer
                : 0;
            Debug.Log($"<color=#00FFFF>[动态难度-区间跳过]</color> 关卡 <b>{level}</b> ≤ 变体包上限 " +
                      $"<b>{AbilityPackRouter.VariantEndLevel}</b>，难度交给能力分层（当前分层 {layer} " +
                      $"{AbilityTierManager.LayerName(layer)}），动态难度不改字（E值 {GameDataManager.Instance.ChessDynamicHardSave.EnergyValue:F2} 仅记录）");
            return change;
        }

        float playerEValue = GameDataManager.Instance.ChessDynamicHardSave.EnergyValue;
        Debug.Log($"<color=#00FFFF>[动态难度-开局判定]</color> 正在进入关卡 <b>{level}</b> | 玩家当前E值: <color=#FFD700>{playerEValue}</color>");
        LevelDifficultyData levelDiff = GetLevelDifficultyDataByEValue(playerEValue, level);
        if (levelDiff == null)
        {
            Debug.Log($"<color=#FF4500>[动态难度-异常]</color> 关卡 {level} 未能匹配到难度配置，E值: {playerEValue}");
            return change;
        }
        Debug.Log($"<color=#00FFFF>[动态难度-配置匹配]</color> 命中难度组 Group: <b>{JsonConvert.SerializeObject(levelDiff)}</b> | 预设目标增减字数: <color=#FFD700>{levelDiff.wordChange}</color>");
        // 更新最高/当前的E值分组（如果发生了变化）
        if (levelDiff.groupId != GameDataManager.Instance.ChessDynamicHardSave.MaxEnergyLevel)
        {
            GameDataManager.Instance.ChessDynamicHardSave.UpdateMaxEnergyLevel(levelDiff.groupId);
        }
        // 初始赋予正常的配置字数增减量
        change = levelDiff.wordChange;

        // ---- 付费保护：只偏移"读取的档位"，E 值与存档里的 Egroup 都不动（保护到期自动恢复） ----
        //   仍在保护期内，且 Egroup ≥ 4（正在被加难度）→ 实际使用的档位 = Egroup − 2
        //   例：Egroup=4（-1 字）→ 用档位 2（+1 字）；Egroup=7（-4 字）→ 用档位 5（-2 字）
        //   档位低于 4 / 不在保护期内 → 原样走
        if (levelDiff.groupId >= PayProtectGroupThreshold && IsPayProtectActive())
        {
            int shiftedGroupId = levelDiff.groupId - PayProtectGroupOffset;
            LevelDifficultyData shiftedDiff = GetLevelDifficultyDataByGroupId(shiftedGroupId);
            if (shiftedDiff != null)
            {
                float remainDays = GameDataManager.Instance.ChessDynamicHardSave.GetPayProtectRemainDays();
                Debug.Log($"<color=#00FFFF>[动态难度 付费保护-降档]</color> 关卡 <b>{level}</b> | E值 {playerEValue} | " +
                          $"档位 {levelDiff.groupId} → <b>{shiftedGroupId}</b> | " +
                          $"初始字变动 {levelDiff.wordChange} → <color=#FFD700>{shiftedDiff.wordChange}</color> | " +
                          $"剩余 {remainDays:F2} 天（E值/存档档位不变）");
                change = shiftedDiff.wordChange;
            }
            else
            {
                Debug.LogWarning($"<color=#FF4500>[付费保护-降档失败]</color> 未找到档位 {shiftedGroupId} 的配置，按原档位 {levelDiff.groupId} 执行");
            }
        }

        //  如果是新进入一个关卡（非重玩当前关卡），才进行每日减负特权判断
        if (level != GameDataManager.Instance.ChessDynamicHardSave.StageIndex)
        {
            if (CanReduce(change, playerEValue))
            {
                change += 1;
                Debug.Log($"<color=#00FF00>[动态难度-每日减负]</color> 判定生效！玩家E值(<color=#FFD700>{playerEValue}</color>) >= 门槛({dayEValue})。特权抵消1个难度字。最终实际变动字数: <color=#FFD700>{change}</color>");
            }
            else
            {
                Debug.Log($"<color=#00FFFF>[动态难度-正常执行]</color> 减负特权未生效或次数已尽，按配置正常执行。最终实际变动字数: <color=#FFD700>{change}</color>");
            }
            GameDataManager.Instance.ChessDynamicHardSave.StageIndex = level;
            GameDataManager.Instance.ChessDynamicHardSave.SaveData();
        }
        return change;
    }

    /// <summary>
    /// 判断是否满足每日降低一次难度的条件（恢复1个初始字）
    /// </summary>
    /// <param name="wordChange">当前原本应当改变的字数配置</param>
    /// <param name="playerEValue">玩家当前的E值</param>
    private bool CanReduce(int wordChange, float playerEValue)
    {
        if (wordChange > 0) return false;
        
        // Debug.Log($"检查是否达到 {dayEValue} E值要求: 当前E值 {playerEValue}"+" 前三关剩余减负特权次数："+GameDataManager.Instance.ChessDynamicHardSave.ReduceWord);
        // 如果每日的“前3关”特权次数还有剩余
        if (GameDataManager.Instance.ChessDynamicHardSave.ReduceWord > 0)
        {
            GameDataManager.Instance.ChessDynamicHardSave.ReduceWord--;
            // 核心需求判断：若当前 E值 >= 设定的门槛值(如32)，则特权生效，恢复1个字
            if (playerEValue >= dayEValue)
            {
                // 🌟 核心修改：只有特权真正生效时，才扣除特权次数！
                // GameDataManager.Instance.ChessDynamicHardSave.ReduceWord--;
                Debug.Log($"<color=#00FF00>[动态难度-特权触发]</color> E值{playerEValue} 达标 {dayEValue}，消耗1次特权。剩余特权次数：{GameDataManager.Instance.ChessDynamicHardSave.ReduceWord}");
                return true;
            }
            else
            {
                // 未达到门槛：不减字，也不扣除特权次数
                Debug.Log($"<color=#FFA500>[动态难度-门槛未达]</color> 玩家E值({playerEValue})不足({dayEValue})，特权保留，按正常难度正常扣字。");
                return false;
            }
        }
        return false;
    }

    /// <summary>
    /// 获取变简单的模式
    /// </summary>
    /// <param name="level"></param>
    public int GetHardMode(int level)
    {
        for (int i = 0; i < LevelBounds.Count; i++)
        {
            if (level <= LevelBounds[i])
            {
                // ★ 防御：cypz_difficultChange 配置缺失时 difficultyModes 会是空表，
                //   原实现直接索引会抛 ArgumentOutOfRange，异常发生在关卡构造中，
                //   表现为「点结算是下一步没反应/卡住」。这里降级为默认模式并只告警一次。
                if (i < difficultyModes.Count)
                    return difficultyModes[i];

                if (!_warnedHardModeMismatch)
                {
                    _warnedHardModeMismatch = true;
                    Debug.LogError($"[动态难度-配置缺失] cypz_difficultChange 未解析或长度不足（difficultyModes={difficultyModes.Count}，关卡区间={LevelBounds.Count}），本次降级为默认模式 1。请检查配置表该行描述列是否含换行。");
                }
                return 1;
            }
        }
        return 1;
    }
    private static bool _warnedHardModeMismatch;
    /// <summary>
    /// 记录关卡通关时间、道具使用情况和道具提示词数
    /// </summary>
    /// <param name="level">关卡编号</param>
    /// <param name="clearTime">通关时长(秒)</param>
    /// <param name="usedProps">是否使用道具</param>
    /// <param name="propsWordCount">道具提示的词数</param>
    private void RecordLevelClearData(int level, float clearTime, bool usedProps, float propsWordCount = 0f)
    {
        if (!IsOpenDynamicHard()) return;
        
        GameDataManager.Instance.ChessDynamicHardSave.RecordLevelClearTime(level, clearTime);
        
        GameDataManager.Instance.ChessDynamicHardSave.UsedProps = usedProps;
        GameDataManager.Instance.ChessDynamicHardSave.PropsWordCount = propsWordCount;
        
        GameDataManager.Instance.ChessDynamicHardSave.SaveData();
    }

    /// <summary>
    /// 检查关卡通过条件，并执行难度介入
    /// </summary>
    /// <param name="level">当前关卡</param>
    /// <param name="errorCount">连错次数</param>
    /// <param name="clearTime">通关时长(秒)</param>
    /// <param name="usedProps">是否使用道具</param>
    /// <param name="propsWordCount">道具提示的词数</param>
    public void CheckLevelClearConditions(int level, int errorCount, float clearTime, bool usedProps, float propsWordCount = 0f)
    {
        if(!IsOpenDynamicHard())
        {
            Debug.Log($"<color=#FF4500>[动态难度-未开启]</color> 第 <b>{level}</b> 关结算，但 DynamicHardIsOpen != 1（配置未加载或 cypz_dynamicLevel3 首位=0），跳过判定。");
            return;
        }

        // 门槛关（1/4）打印实际值，便于核对为什么没触发
        if (level == 1 || level == 4)
        {
            CheckOpen gate = default;
            bool hasGate = CheckLevelOpen != null && CheckLevelOpen.TryGetValue(level, out gate);
            Debug.Log($"<color=#00FFFF>[动态难度-门槛校验]</color> 第 <b>{level}</b> 关 | 连错:{errorCount} | 用时:{clearTime:F2}s | " +
                      $"用道具:{usedProps}(提示字数:{propsWordCount}) | " +
                      $"门槛:{(hasGate ? $"≤{gate.Time}s→E={gate.Value}" : "缺失")} | " +
                      $"IsEnergy:{GameDataManager.Instance.ChessDynamicHardSave.IsEnergy} | E:{GameDataManager.Instance.ChessDynamicHardSave.EnergyValue}");
        }

        if (level <= StartLevel)
        {
            RecordLevelClearData(level, clearTime, usedProps, propsWordCount);
        }

        bool handle = false;
        float eV = 0;

        // ===== 前期难度分层（成语消 2611 改进二）=====
        // 需求："前 10 关提前判断用户能力、触发动态难度的这段逻辑可以注释掉"。
        // 原因：1-5 关已改由 AbilityTierManager 按「通关时长 + 零失误」打 高手/大师 标签，
        //       并直接切换到对应版本的关卡包，前期不再需要动态难度做能力兜底。
        // 处理：两个门槛分支保留代码（注释）便于回滚，动态难度整体后移到 StartLevel（90 关）才启动。
        //
        // if (level == 1)
        // {
        //     if (CheckLevelOpen != null && CheckLevelOpen.TryGetValue(level, out var checkLevelOpen1))
        //     {
        //         if (errorCount == 0 && usedProps == false &&  clearTime <= checkLevelOpen1.Time)
        //         {
        //             GameDataManager.Instance.ChessDynamicHardSave.IsEnergy = true;
        //             GameDataManager.Instance.ChessDynamicHardSave.SetEnergy(checkLevelOpen1.Value);
        //             GameDataManager.Instance.ChessDynamicHardSave.SaveData();
        //             eV = checkLevelOpen1.Value;
        //             handle = true;
        //         }
        //     }
        // }
        // else if (level == 4 && GameDataManager.Instance.ChessDynamicHardSave.EnergyValue == 0)
        // {
        //     if (CheckLevelOpen != null && CheckLevelOpen.TryGetValue(level, out var checkLevelOpen2))
        //     {
        //         if (errorCount == 0 && usedProps == false && GetCumulativeClearTime(level) <= checkLevelOpen2.Time)
        //         {
        //             GameDataManager.Instance.ChessDynamicHardSave.IsEnergy = true;
        //             GameDataManager.Instance.ChessDynamicHardSave.SetEnergy(checkLevelOpen2.Value);
        //             GameDataManager.Instance.ChessDynamicHardSave.SaveData();
        //             eV = checkLevelOpen2.Value;
        //             handle = true;
        //         }
        //     }
        // }
        if (level >= StartLevel && GameDataManager.Instance.ChessDynamicHardSave.IsEnergy == false)
        {
            GameDataManager.Instance.ChessDynamicHardSave.IsEnergy = true;
            GameDataManager.Instance.ChessDynamicHardSave.SetEnergy(0);
            GameDataManager.Instance.ChessDynamicHardSave.SaveData();
            handle = true;
        }
        if(handle)
            Debug.Log($"<color=#00FFFF>[动态难度-系统介入]</color> 第 <b>{level}</b> 关达到特定要求，强制激活并重置E值为: <color=#FFD700>{eV}</color>");
     
        if (!handle && GameDataManager.Instance.ChessDynamicHardSave.IsEnergy)
        {
            AdjustEnergyValue(level, clearTime, usedProps, propsWordCount);
        }
 
    }
    private float GetCumulativeClearTime(int level)
    {
        float avgTime = GameDataManager.Instance.ChessDynamicHardSave.GetLevelTotalTime(level);
        return avgTime;
    }

    /// <summary>
    /// 根据通关时间和是否使用道具调整E值
    /// </summary>
    private void AdjustEnergyValue(int level, float clearTime, bool usedProps, float propsWordCount)
    {
        float energyChange = 0f;

        // ★ 金币价值优化（H拼字V3.3）：V 与 P/Q 在本次结算入口只取一次快照，
        //   避免同一次结算里两处取值不一致（金币/道具数量在结算过程中可能变化）。
        //   详细公式日志分别由 CalculateEnergyDecrease（P）/ CalculateEnergyIncrease（Q）打印。
        PayEffectFactor pe = GetPayEffectFactor();

        if (usedProps)
        {
            energyChange = CalculateEnergyDecrease(level, propsWordCount, pe);
        }
        else
        {
            energyChange = CalculateEnergyIncrease(level, clearTime, pe);
        }
        float oldEnergy = GameDataManager.Instance.ChessDynamicHardSave.EnergyValue;
        GameDataManager.Instance.ChessDynamicHardSave.UpdateEnergy(energyChange, false);
        var ability = GetLevelDifficultyDataByEValue(GameDataManager.Instance.ChessDynamicHardSave.EnergyValue, level);
        
        // 结构化打印结算信息
        string propStatus = usedProps ? $"<color=#DDA0DD>已使用 (字数:{propsWordCount})</color>" : "未使用";
        string energyColor = energyChange >= 0 ? "#00FF00" : "#FF8C00";
        string sign = energyChange >= 0 ? "+" : "";
        Debug.Log($"<color=#00FFFF>[动态难度-关卡结算]</color> 关卡 <b>{level}</b> 结束。耗时: <b>{clearTime:F1}s</b> | 道具: {propStatus} | E值变动: <color={energyColor}>{sign}{energyChange}</color>");
        
        float DescA = 0;
        if (usedProps && GameDataManager.Instance.ChessDynamicHardSave.IsDecrA && ability.groupId is >= 5 and <= 9) 
        {
            // 减去A值 默认给最后一档
            float aValue = aValues.Count > 0 ? aValues[^1] : 0f;

            for (int i = 0; i < LevelBounds.Count && i < aValues.Count; ++i)
            {
                if (level <= LevelBounds[i])
                {
                    aValue = aValues[i];
                    break;
                }
            }
    
            GameDataManager.Instance.ChessDynamicHardSave.UpdateEnergy(-aValue,true);
            DescA = aValue;
        }
        GameDataManager.Instance.ChessDynamicHardSave.SaveData();
        
        float finalEnergy = GameDataManager.Instance.ChessDynamicHardSave.EnergyValue;
        float netChange = finalEnergy - oldEnergy;
        string changeDirLog = netChange >= 0 ? $"<color=#00FF00>增加 (+{netChange})</color>" : $"<color=#FF8C00>减少 ({netChange})</color>";
        // 动态构建减A状态的彩色日志文本
        string descALog = DescA != 0 ? $"<color=#FF8C00>已触发 (-{DescA})</color>" : "<color=#A9A9A9>未触发</color>";
        // 金币价值系数（未启用时直接打出原因，便于 QA 判断是显式关掉了还是被保护期停用）
        string peLog = pe.Enabled
            ? $"P={pe.P:F2}/Q={pe.Q:F2}（V={pe.V:F0}，{(string.IsNullOrEmpty(pe.TierRange) ? "-" : pe.TierRange)}）"
            : $"未启用：{pe.DisabledReason}";
        // 将【变动方向】和【净差值】明确加入结账打印中
        Debug.Log($"<color=#00FFFF>[动态难度-数据结账]</color> E值轨迹: <color=#FFD700>{oldEnergy}</color> -> <color=#FFD700>{finalEnergy}</color> | 净结果: {changeDirLog} | 所属Group: <b>{ability?.groupId}</b> | 减A机制: {descALog} | 金币价值: {peLog}");
    }
    
    /// <summary>
    /// 计算使用道具时的E值减少量（H拼字V3.3：结果再乘金币价值系数 P）
    /// ★ PropsReduction 配置里存的是负值（如 -2/-2.5/-5），需求写 "E - C1×P" 与 "PropsReduction × P" 等价，乘法保号，勿取绝对值。
    /// </summary>
    private float CalculateEnergyDecrease(int level, float propsWordCount, PayEffectFactor pe)
    {
        // 配置缺失时兜底，避免越界（原实现直接取 [0..2]，空表会抛 IndexOutOfRange）
        if (PropsReduction == null || PropsReduction.Count < 3)
        {
            Debug.LogWarning($"[动态难度-金币价值] PropsReduction 配置不足（{PropsReduction?.Count ?? 0} 项），本次不扣 E 值");
            return 0f;
        }

        float baseValue;   // 配置里的原始扣减（负值）
        int baseIndex;

        if (propsWordCount <= 1f)       { baseIndex = 0; baseValue = PropsReduction[0]; }
        else if (propsWordCount <= 2f)  { baseIndex = 1; baseValue = PropsReduction[1]; }
        else                            { baseIndex = 2; baseValue = PropsReduction[2]; }

        float p = pe.Enabled ? pe.P : 1f;
        float result = baseValue * p;
        // P=0 时 baseValue×0 可能得到 -0.0f，日志会打成 "-0.00"，这里归零避免误读
        if (Mathf.Abs(result) < 0.0001f) result = 0f;

        // ★ 需求：减少E值时，打印 P 及其公式相关变量
        LogPayEffectP(level, propsWordCount, baseIndex, baseValue, p, result, pe);
        return result;
    }

    /// <summary>
    /// 打印「减少E值」时的 P 系数与公式中间量（AssetEffect 未启用时如实标注原因）。
    /// </summary>
    private void LogPayEffectP(int level, float propsWordCount, int baseIndex, float baseValue,
                               float p, float result, PayEffectFactor pe)
    {
        string head = $"<color=#00FFFF>[动态难度-金币价值-P]</color> 关卡 <b>{level}</b> | " +
                      $"<color=#FF8C00>减少E值</color>（使用道具，拼字字数 {propsWordCount}）";

        if (!pe.Enabled)
        {
            Debug.Log($"{head}\n" +
                      $"  ├ V 构成: {pe.VDetail}\n" +
                      $"  ├ P=1.00（未启用：{pe.DisabledReason}）\n" +
                      $"  └ ΔE = PropsReduction[{baseIndex}]({baseValue:F2}) × P(1.00) = <color=#FF8C00>{result:F2}</color>");
            return;
        }

        string tierLog = string.IsNullOrEmpty(pe.TierRange) ? $"V ≤ {pe.TierMaxV}" : pe.TierRange;

        string pNote = pe.PForcedZero
            ? $"<color=#FF4040>V 落在末档 {tierLog}，表里 P=0 → 用道具完全不降 E</color>"
            : $"配置P={pe.PCfg:F2} → 生效P={p:F2}";

        Debug.Log($"{head}\n" +
                  $"  ├ V 构成: {pe.VDetail}\n" +
                  $"  ├ 命中档位: {tierLog} | {pNote}\n" +
                  $"  └ ΔE = PropsReduction[{baseIndex}]({baseValue:F2}) × P({p:F2}) = <color=#FF8C00>{result:F2}</color>");
    }

    /// <summary>
    /// 计算未使用道具时的E值增加量（H拼字V3.3：结果再乘金币价值系数 Q）
    /// </summary>
    private float CalculateEnergyIncrease(int level, float clearTime, PayEffectFactor pe)
    {
        float energyChange = 0f;
        int segIndex = 0;   // 命中的时长分段，仅用于日志
        // ★ 防御：LevelBounds 少于 4 段时下面会越界（配置缺失/解析失败都会导致），
        //   这里统一按「配置不足就落到最后一段」处理，避免结算流程直接抛异常卡死。
        int lb = LevelBounds.Count;

        if (level <= StartLevel)   // 启动关之前沿用第一段阈值（原为 "0-10关"，随 StartLevel 一起后移）
        {
            energyChange = CalculateIncreaseLevel(clearTime, TimeThresholds0, EChanges0);
        }else if (lb > 0 && level <= LevelBounds[0])
        {
            segIndex = 1;
            energyChange = CalculateIncreaseLevel(clearTime, TimeThresholds1, EChanges1);
        }else if (lb > 1 && level > LevelBounds[0] && level <= LevelBounds[1])
        {
            segIndex = 2;
            energyChange = CalculateIncreaseLevel(clearTime, TimeThresholds2, EChanges2);
        }else if (lb > 2 && level > LevelBounds[1] && level <= LevelBounds[2])
        {
            segIndex = 3;
            energyChange = CalculateIncreaseLevel(clearTime, TimeThresholds3, EChanges3);
        }else if (lb > 3 && level > LevelBounds[2] && level <= LevelBounds[3])
        {
            segIndex = 4;
            energyChange = CalculateIncreaseLevel(clearTime, TimeThresholds4, EChanges4);
        }
        else
        {
            segIndex = 5;
            energyChange = CalculateIncreaseLevel(clearTime, TimeThresholds5, EChanges5);
        }

        // ★ 金币价值优化：单关时长分档（a/e/b/h/k）算完后统一乘 Q，
        //   不改 4阈值/5取值 的内部结构（timeN/eN 配的就是这张表）。
        float q = pe.Enabled ? pe.Q : 1f;
        float result = energyChange * q;

        // ★ 需求：增加E值时，打印 Q 及其公式相关变量
        LogPayEffectQ(level, clearTime, segIndex, energyChange, q, result, pe);
        return result;
    }

    /// <summary>
    /// 打印「增加E值」时的 Q 系数与公式中间量（未启用时如实标注原因）。
    /// </summary>
    private void LogPayEffectQ(int level, float clearTime, int segIndex, float baseValue,
                               float q, float result, PayEffectFactor pe)
    {
        string head = $"<color=#00FFFF>[动态难度-金币价值-Q]</color> 关卡 <b>{level}</b> | " +
                      $"<color=#00FF00>增加E值</color>（未使用道具，耗时 {clearTime:F1}s，时长段{segIndex}）";

        if (!pe.Enabled)
        {
            Debug.Log($"{head}\n" +
                      $"  ├ V 构成: {pe.VDetail}\n" +
                      $"  ├ Q=1.00（未启用：{pe.DisabledReason}）\n" +
                      $"  └ ΔE = 基础E({baseValue:F2}) × Q(1.00) = <color=#00FF00>{result:F2}</color>");
            return;
        }

        string tierLog = string.IsNullOrEmpty(pe.TierRange) ? $"V ≤ {pe.TierMaxV}" : pe.TierRange;

        bool useQ2 = pe.Progress >= PayEffectQStage;
        string qNote = useQ2
            ? $"进度 {pe.Progress} ≥ 门槛 {PayEffectQStage} → 用 Q2={pe.Q2Cfg:F2}"
            : $"进度 {pe.Progress} < 门槛 {PayEffectQStage} → 用 Q1={pe.Q1Cfg:F2}";

        Debug.Log($"{head}\n" +
                  $"  ├ V 构成: {pe.VDetail}\n" +
                  $"  ├ 命中档位: {tierLog} | {qNote} → 生效Q={q:F2}\n" +
                  $"  └ ΔE = 基础E({baseValue:F2}) × Q({q:F2}) = <color=#00FF00>{result:F2}</color>");
    }

    /// <summary>
    /// 计算增加的阈值
    /// </summary>
    private float CalculateIncreaseLevel(float clearTime,  List<float> timeThresholds, List<float> eChanges)
    {
        // 1. 先默认给最后一档（就是原来的 else 分支）
       float energyChange = eChanges.Count > 0 ? eChanges[^1] : 0f;

        // 2. 只要没命中任何 threshold，就保持最后一档
        for (int i = 0; i < timeThresholds.Count && i < eChanges.Count - 1; ++i)
        {
            if (clearTime <= timeThresholds[i])
            {
                energyChange = eChanges[i];   // 命中就覆盖
                break;                        // 跳出循环
            }
        }
        // 如果循环走完都没 break，energyChange 仍是最后一档 → 等价于原 else
        return energyChange;
    }
    
    /// <summary>
    /// 清空存储的关卡通关时间
    /// </summary>
    public void ClearStoredLevelTimes()
    {
        // 清空关卡时间
        GameDataManager.Instance.ChessDynamicHardSave.LevelClearTimes.Clear();
        GameDataManager.Instance.ChessDynamicHardSave.UsedProps = false;
        GameDataManager.Instance.ChessDynamicHardSave.PropsWordCount = 0f;
        
        // 保存更新后的数据到JSON文件
        GameDataManager.Instance.ChessDynamicHardSave.SaveData();
    }
    
}
