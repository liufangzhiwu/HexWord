using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Middleware;
using Newtonsoft.Json;
using UnityEngine;

/**
 * ChessStageController.Config
 * 配置文件加载
 */
public partial class ChessStageController
{
    #region 数据配置
    private readonly Dictionary<int, ComboConfig> _comboConfigDict = new Dictionary<int, ComboConfig>();
    private readonly Dictionary<int, ComboConfig> _reduceConfigDict = new Dictionary<int, ComboConfig>();
    public IceConfig IceConfig { get; private set; }          // 冰块
    public LeafConfig LeafConfig { get; private set; }        // 叶子
    public FlowerConfig FlowerConfig { get; private set; }    // 花朵
    public MemoryConfig MemoryConfig { get; private set; }    // 展示记忆功能
    public GoldCoverConfig GoldCoverConfig { get; private set; }        // 金币盖住棋子机制功能
    
    public readonly List<StimulateRuleConfig> StimulateRules = new List<StimulateRuleConfig>();   // 关卡鼓励词规则配置
    /// <summary>
    /// 局内正向反馈配置数据
    /// </summary>
    public readonly Dictionary<int, PraiseConfig> PraiseConfigDict = new Dictionary<int, PraiseConfig>();
    /// <summary>
    /// 关前激励配置字典
    /// </summary>
    public readonly Dictionary<int, EnterStimulateConfig> EnterStimulateConfigDict = new Dictionary<int, EnterStimulateConfig>();
    /// <summary>
    /// IQ 激励配置字典
    /// Key = IQID
    /// </summary>
    public readonly Dictionary<int, IQIncentiveConfig> IQConfigDict = new Dictionary<int, IQIncentiveConfig>();
    #endregion
    // 🌟 新增：记录本关卡总共生成过几片叶子（用于皮肤循环切换）
    public int LeafGenCounter
    {
        get
        {
            // 防御性编程：若底层数据尚未完成初始化，自动返回0安全兜底
            if (GameDataManager.Instance == null || GameDataManager.Instance.ButterflyData == null)
                return 0;

            return GameDataManager.Instance.ButterflyData.leafSkinCounter;
        }
        set
        {
            if (GameDataManager.Instance != null && GameDataManager.Instance.ButterflyData != null)
            {
                GameDataManager.Instance.ButterflyData.leafSkinCounter = value;

                // 每次发生数据变动（如通关时累加），立刻批准调用物理SaveData落盘，打扫干净战场！
                GameDataManager.Instance.ButterflyData.SaveData();
            }
        }
    }

    
    #region 属性封装
    private ChessPackInfo StagePackInfo;           // 关卡配置
    public ChessPackInfo PackInfos => StagePackInfo;
    public int CurrentStage
    {
        get => GameDataManager.Instance.UserData.CurrentChessStage;
        set => GameDataManager.Instance.UserData.CurrentChessStage = value;
    }
    #endregion
    
    #region 配置初始化方法

    public void Initialized()
    {
        CoroutineRunner.StartCoroutine(LoadDynamicConfig());
    }

    /// <summary>
    /// 加载当前语言的关卡配置
    /// </summary>
    private IEnumerator LoadDynamicConfig()
    {
        string levelConfigName =
            GameDataManager.Instance.UserData.ABName == "1" ? "ChessPackInfo_A" : "ChessPackInfo_A";
        // string levelConfigName = "ChessPackInfo_A";   

        StagePackInfo =
            AdvancedBundleLoader.SharedInstance.LoadScriptableObject(ToolUtil.GetLanguageBundle(), levelConfigName) as
                ChessPackInfo;
        if (StagePackInfo == null)
        {
            StagePackInfo =
                AdvancedBundleLoader.SharedInstance.LoadScriptableObject("chinesesimplified", levelConfigName) as
                    ChessPackInfo;
        }

        Debug.LogWarning("当前初始化的关卡包是 " + levelConfigName);

        // ===== 前期难度分层：加载高手版 / 大师版关卡包（差异区间 2-100 关）=====
        // ★ 独立 SO，绝不混进标准包的 list —— CalculateActualStageId 用 PackInfos.Count 算循环起点，
        //   混装会让总关数变化、180 关后的循环取模整体错位。
        // ★ 包缺失时路由自动退化为全标准版（AbilityPackRouter.Resolve 判空），不会阻断启动。
        ChessPackInfo expertPack = TryLoadVariantPack("ChessPackInfo_A_GS");
        ChessPackInfo masterPack = TryLoadVariantPack("ChessPackInfo_A_DS");

        AbilityPackRouter.SetPacks(StagePackInfo, expertPack, masterPack);
        if (expertPack == null || masterPack == null)
            Debug.LogWarning($"[能力分层] 变体关卡包未就绪（高手包={expertPack != null}, 大师包={masterPack != null}），" +
                             "当前所有玩家均使用标准版关卡");

        // 换了关卡包（A/B 词库）→ 机制解锁预告里「第一个 emoji 关卡」的缓存要重算
        ResetMechanicUnlockCache();

        // ===== 前期难度分层条件表（打标阈值）=====
        TextAsset abilityTierCsvObj = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "cypz_abilityTier");
        if (abilityTierCsvObj != null)
        {
            LoadAbilityTierConfig(abilityTierCsvObj.text);
        }
        else
        {
            Debug.LogError("[能力分层] 未找到 gameinfo/cypz_abilityTier，打标功能不会生效");
        }

        TextAsset praiseCsvObj = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "cypz_Praise");
        if (praiseCsvObj != null)
        {
            LoadPraiseConfig(praiseCsvObj.text);
        }
        TextAsset iqCsvObj  = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "cyoz_Intelligence");
        if (iqCsvObj != null)
        {
            LoadIqConfig(iqCsvObj.text);
        }
        // 🌟 1. 各个在线配置的异步状态与账本数据准备
        bool isComboDone = false;
        bool isMechanicsDone = false;
        bool isStimulateDone = false;

        string comboCsvData = null;
        string mechanicsCsvData = null;
        string stimulateCsvData = null;
        // 🌟 2. 并发拉取机制：每个配置独立分配 Key，同时向服务器发出请求，不互相阻塞
        // A. 拉取连击配置
        CoroutineRunner.StartCoroutine(APIGateway.Instance.GameConfigApi.GetGameConfig("ComboConfig",
            onSuccess: (response) =>
            {
                comboCsvData = response.CsvString;
                isComboDone = true;
            },
            onError: (error) =>
            {
                isComboDone = true;
                Debug.Log("⚠️ 服务器拉取 ComboConfig 失败，准备使用本地资源兜底: " + error);
            }
        ));
        // B. 拉取核心机制配置 (冰块、花朵、树叶)
        CoroutineRunner.StartCoroutine(APIGateway.Instance.GameConfigApi.GetGameConfig("Mechanics",
            onSuccess: (response) =>
            {
                mechanicsCsvData = response.CsvString;
                isMechanicsDone = true;
            },
            onError: (error) =>
            {
                isMechanicsDone = true;
                Debug.Log("⚠️ 服务器拉取 Mechanics 失败，准备使用本地资源兜底: " + error);
            }
        ));
        // C. 拉取关卡完结横幅与鼓励词配置
        CoroutineRunner.StartCoroutine(APIGateway.Instance.GameConfigApi.GetGameConfig("Stimulate",
            onSuccess: (response) =>
            {
                stimulateCsvData = response.CsvString;
                isStimulateDone = true;
            },
            onError: (error) =>
            {
                isStimulateDone = true;
                Debug.Log("⚠️ 服务器拉取 Stimulate 失败，准备使用本地资源兜底: " + error);
            }
        ));
        // 🌟 3. 统一收网守候：用最大时间窗口安全等待所有线上的数据结账
        float timeout = 5f;
        while ((!isComboDone || !isMechanicsDone || !isStimulateDone) && timeout > 0)
        {
            timeout -= Time.deltaTime;
            yield return null;
        }

        // 🌟 4. 数据落地清算与安全退路（Fallbacks）
        // ======= A. 结算连击配置 =======
        if (string.IsNullOrEmpty(comboCsvData))
        {
            TextAsset comboCsvObj = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "cypz_ComboConfig");
            comboCsvData = comboCsvObj?.text;
        }

        if (!string.IsNullOrEmpty(comboCsvData))
        {
            LoadComboConfig(comboCsvData);
        }
        else
        {
            Debug.LogError("严重错误：连击配置表（在线/本地）全部加载失败，请核对资源名！");
        }

        // ======= B. 结算核心游戏机制（冰/花/叶） =======
        if (string.IsNullOrEmpty(mechanicsCsvData))
        {
            TextAsset mechainCsvObj = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "cypz_Mechanics");
            mechanicsCsvData = mechainCsvObj?.text;
        }

        if (!string.IsNullOrEmpty(mechanicsCsvData))
        {
            LoadMechainConfig(mechanicsCsvData);
        }
        else
        {
            Debug.LogError("严重错误：游戏机制配置（冰/花/叶）（在线/本地）全部加载失败！");
        }

        // ======= C. 结算结算横幅与鼓励词 =======
        if (string.IsNullOrEmpty(stimulateCsvData))
        {
            TextAsset stimulateCsvObj = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "cypz_Stimulate");
            stimulateCsvData = stimulateCsvObj?.text;
        }

        if (!string.IsNullOrEmpty(stimulateCsvData))
        {
            LoadStimulateRuleConfig(stimulateCsvData);
        }
        else
        {
            Debug.LogError("严重错误：关卡完成鼓励词配置（在线/本地）全部加载失败！");
        }
        TextAsset enterStimulateCsvObj = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "cypz_EnterStimulate");
        if (enterStimulateCsvObj != null)
        {
            LoadEnterStimulateConfig(enterStimulateCsvObj.text);
        }
        yield return null;
        // 5. 组装完毕，拉起当前进度的关卡沙盒数据
        SetStageData(GameDataManager.Instance.UserData.CurrentChessStage);
    }

    #endregion

    /// <summary>
    /// 解析 拼字玩法配置表 - Praise（局内正反馈）_2.csv
    /// </summary>
    private void LoadPraiseConfig(string csvText)
    {
        PraiseConfigDict.Clear();

        if (string.IsNullOrEmpty(csvText))
        {
            Debug.LogError("Praise 配置表内容为空！");
            return;
        }

        // 使用现有的工具类按行分割
        List<string> lines = ToolUtil.SplitCsvLines(csvText);

        // 假设第0行是中文说明，第1行是英文变量名，真实数据从第2行开始
        for (int i = 2; i < lines.Count; i++)
        {
            // 核心：复用现有的双引号剥离与逗号切割方法
            string[] fields = ParseCsvLineAndCleanQuotes(lines[i]);

            // 健壮性防御：跳过彻底的空行或无效行
            if (fields == null || fields.Length < 6 || string.IsNullOrEmpty(fields[0])) continue;

            try
            {
                PraiseConfig config = new PraiseConfig();
                // 1. 解析基础数值
                int.TryParse(fields[0], out config.FeedbackID);
                int.TryParse(fields[1], out config.Priority);
                int.TryParse(fields[2], out config.BannerStyle);
                float.TryParse(fields[3], out config.Probability);
                float.TryParse(fields[4], out config.TimeWindow);
                // 2. 解析轮播文案 (假设策划是用分号 ; 隔开的多个Key)
                if (!string.IsNullOrEmpty(fields[5]))
                {
                    config.TextLoop = fields[5].Split(new char[] { ';', '_' }, StringSplitOptions.RemoveEmptyEntries);
                }
                else
                {
                    config.TextLoop =  Array.Empty<string>(); // 兜底空数组防空指针
                }
                PraiseConfigDict[config.FeedbackID] = config;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"解析 拼字玩法配置表 - Praise（局内正反馈）_2.csv 第 {i} 行时崩溃! 错误: {ex.Message}");
            }
        }

        Debug.Log($"[配置加载] 局内正反馈表加载完毕，共解析 {PraiseConfigDict.Count} 条规则。 " +JsonConvert.SerializeObject(PraiseConfigDict));
    }

    /// <summary>
    /// 解析局内 IQ 图标激励配置
    /// </summary>
    private void LoadIqConfig(string csvText)
    {
        IQConfigDict.Clear();

        if (string.IsNullOrWhiteSpace(csvText))
        {
            Debug.LogError("[IQ配置] 配置内容为空！");
            return;
        }

        // 复用现有的 CSV 行解析方法
        List<string> lines = ToolUtil.SplitCsvLines(csvText);

        if (lines == null || lines.Count < 3)
        {
            Debug.LogError("[IQ配置] CSV 数据行不足！");
            return;
        }

        // 第0行中文标题，第1行英文字段，第2行开始为数据
        for (int i = 2; i < lines.Count; i++)
        {
            try
            {
                string[] fields = ParseCsvLineAndCleanQuotes(lines[i]);

                if (fields == null || fields.Length < 5 ||
                    string.IsNullOrWhiteSpace(fields[0]))
                    continue;

                if (!int.TryParse(fields[0], out int iqID) ||
                    !int.TryParse(fields[1], out int priority) ||
                    !float.TryParse(
                        fields[2],
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out float timeWindow))
                {
                    Debug.LogError($"[IQ配置] 第 {i + 1} 行数值错误！");
                    continue;
                }

                if (IQConfigDict.ContainsKey(iqID))
                {
                    Debug.LogError($"[IQ配置] 重复IQID：{iqID}");
                    continue;
                }

                IQIncentiveConfig config = new IQIncentiveConfig
                {
                    IQID = iqID,
                    Priority = priority,
                    TimeWindow = timeWindow,

                    IQStyle = fields[3]
                        .Split(new[] { '_' },
                            StringSplitOptions.RemoveEmptyEntries),

                    ArtisticLoop = fields[4]
                        .Split(new[] { '_' },
                            StringSplitOptions.RemoveEmptyEntries),

                    Remark = fields.Length > 5 ? fields[5] : ""
                };

                IQConfigDict.Add(config.IQID, config);
            }
            catch (Exception ex)
            {
                Debug.LogError(
                    $"[IQ配置] 第 {i + 1} 行解析异常：{ex.Message}");
            }
        }

        Debug.Log(
            $"[IQ配置] 加载完成，共 {IQConfigDict.Count} 条配置：\n" +
            JsonConvert.SerializeObject(IQConfigDict));
    }

    /// <summary>
    /// 加载并解析连击配置表 CSV (需要在游戏初始化时调用)
    /// </summary>
    /// <param name="csvText">CSV 文件的纯文本内容</param>
    private void LoadComboConfig(string csvText)
    {
        _comboConfigDict.Clear();
        _reduceConfigDict.Clear(); // 记得清空旧的扣分字典

        // 按行分割，支持不同操作系统的换行符
        string[] lines = csvText.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

        // 从索引 2 开始遍历 (跳过第0行中文表头 和 第1行英文表头)
        for (int i = 2; i < lines.Length; i++)
        {
            string[] cols = lines[i].Split(',');
            if (cols.Length >= 3) // 至少要有状态、连击数、数值
            {
                string state = cols[0].Trim().ToLower();
                int combo = int.Parse(cols[1]);
                int num = int.Parse(cols[2]);

                // 解析时间窗口 (如果为空或0，默认给个极大值代表无限制)
                int timeLag = 999999;
                if (cols.Length >= 4 && !string.IsNullOrEmpty(cols[3]))
                {
                    int.TryParse(cols[3], out timeLag);
                }

                ComboConfig config = new ComboConfig
                {
                    State = state,
                    Combo = combo,
                    Num = num,
                    TimeLag = timeLag
                };
                // 👇 分门别类存入不同的字典
                if (state == "add") _comboConfigDict[combo] = config;
                else if (state is "reduce" or "sub") _reduceConfigDict[combo] = config;
            }
        }

        Debug.Log($"IQ激励配置解析完成后: {JsonConvert.SerializeObject(_comboConfigDict)}");
    }

    /// <summary>
    /// 新玩法配置获取 (冰块、花朵、树叶)
    /// </summary>
    private void LoadMechainConfig(string text)
    {
        string[] lines = text.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => !string.IsNullOrEmpty(line))
            .ToArray();

        string[] cols = lines.Last().Split(',', StringSplitOptions.RemoveEmptyEntries);

        // 定义一个安全的布尔值解析局部方法 (C# 7.0+)
        bool TryParseBool(string[] arr, int index, bool defaultValue = false)
        {
            if (arr == null || index < 0 || index >= arr.Length)
                return defaultValue; // 防止 IndexOutOfRangeException

            string val = arr[index].Trim().ToLower();

            // 兼容配置表常见的 1/0 写法
            if (val == "1" || val == "true") return true;
            if (val == "0" || val == "false") return false;

            // 标准 TryParse 后备
            if (bool.TryParse(val, out bool result)) return result;

            return defaultValue; // 无法解析时返回默认值，防止崩溃
        }

        string[] opens = cols[0].Split("_");
        if (cols.Length > 3)
        {
            IceConfig = new IceConfig
            {
                IsOpen = TryParseBool(opens, 0),
                Fixed = new Dictionary<int, int>(),
                CycleLevels = new List<Interval>(),
                Degree = new Dictionary<int, int>()
            };
            string[] degree = cols[1].Split('_');
            for (int i = 0; i < degree.Length; i++)
            {
                IceConfig.Degree.Add(i, int.Parse(degree[i]));
            }

            string[] levels = cols[2].Split(';');
            string[] first = levels[0].Split('_');
            IceConfig.FirstLevel = int.Parse(first[0]);
            IceConfig.FirstDegree = int.Parse(first[1]);
            for (int i = 1; i < levels.Length; i++)
            {
                degree = levels[i].Split('_');
                IceConfig.Fixed.Add(int.Parse(degree[0]), int.Parse(degree[1]));
            }

            string[] cycles = cols[3].Split(';');
            for (int i = 0; i < cycles.Length; i++)
            {
                string[] mode = cycles[i].Split('#');
                degree = mode[1].Split("*");
                string[] steps = degree[0].Split('_');
                Interval interval = new Interval
                {
                    Mode = int.Parse(mode[0]),
                    Degree = int.Parse(degree[1]),
                    Start = int.Parse(steps[0])
                };
                if (steps.Length >= 2 && int.TryParse(steps[1], out int end))
                    interval.End = end;
                else interval.End = int.MaxValue;
                IceConfig.CycleLevels.Add(interval);
            }

            Debug.Log("解析完成后的冰块配置: " + JsonConvert.SerializeObject(IceConfig));
        }

        if (cols.Length >= 5)
        {
            LeafConfig = new LeafConfig
            {
                IsOpen = TryParseBool(opens, 1),
                FirstLevel = int.Parse(cols[4]),
                CycleLevels = new List<int>(),
                Rewards = new List<LeafReward>()
            };
            string[] cycles = cols[5].Split('_');
            for (int i = 0; i < cycles.Length; i++)
            {
                LeafConfig.CycleLevels.Add(int.Parse(cycles[i]));
            }

            string[] rewardGroups = cols[6].Split('_');
            HashSet<(string NumberRaw, int Type)> seen = new HashSet<(string, int)>();
            foreach (string groupStr in rewardGroups)
            {
                if (string.IsNullOrWhiteSpace(groupStr)) continue;
                string[] rewards = groupStr.Split(';');

                foreach (string r in rewards)
                {
                    string[] parts = r.Split('#');
                    if (parts.Length < 2) continue;

                    string[] rewardValue = parts[1].Split('*');
                    if (rewardValue.Length < 2) continue;

                    int type = int.Parse(rewardValue[1]);
                    LeafReward leafReward = new LeafReward
                    {
                        Type = type,
                        Value = int.Parse(rewardValue[0])
                    };

                    // 解析 Number 字段（支持 n、n-1 等）
                    string numStr = parts[0];
                    if (int.TryParse(numStr, out int num))
                    {
                        leafReward.Number = num;
                    }
                    else if (numStr == "n")
                    {
                        leafReward.Number = -1;
                    }
                    else if (numStr.StartsWith("n-") && int.TryParse(numStr.Substring(2), out int delta))
                    {
                        leafReward.Number = -delta;
                    }
                    else
                    {
                        throw new FormatException($"无法解析的数量: {numStr}");
                    }

                    var key = (numStr, type);
                    if (seen.Contains(key)) continue;
                    seen.Add(key);
                    LeafConfig.Rewards.Add(leafReward);
                }
            }

            Debug.Log("解析完成后的树叶配置: " + JsonConvert.SerializeObject(LeafConfig));
        }

        if (cols.Length >= 9)
        {
            string[] levels = cols[9].Split(';');
            string[] first = levels[0].Split('_');
            string[] removes = cols[8].Split("_");
            FlowerConfig = new FlowerConfig
            {
                IsOpen = TryParseBool(opens, 2),
                FirstLevel = int.Parse(first[0]),
                FirstDegree = int.Parse(first[1]),
                InitNumber = int.Parse(removes[0]),
                MinNumber = int.Parse(removes[1]),
                Degree = new Dictionary<int, int>(),
                Fixed = new Dictionary<int, int>(),
                CycleLevels = new List<Interval>(),
            };
            for (int i = 1; i < levels.Length; i++)
            {
                string[] next = levels[i].Split('_');
                FlowerConfig.Fixed.Add(int.Parse(next[0]), int.Parse(next[1]));
            }

            string[] degrees = cols[7].Split("_");
            for (int i = 0; i < degrees.Length; i++)
            {
                FlowerConfig.Degree.Add(i, int.Parse(degrees[i]));
            }

            string[] cycles = cols[10].Split(';');
            for (int i = 0; i < cycles.Length; i++)
            {
                string[] mode = cycles[i].Split('#');
                string[] degree = mode[1].Split("*");
                string[] steps = degree[0].Split('_');
                Interval interval = new Interval
                {
                    Mode = int.Parse(mode[0]),
                    Degree = int.Parse(degree[1]),
                    Start = int.Parse(steps[0]),
                };
                if (steps.Length >= 2 && int.TryParse(steps[1], out int end))
                    interval.End = end;
                else interval.End = int.MaxValue;

                FlowerConfig.CycleLevels.Add(interval);
            }

            Debug.Log("解析完成后的花朵配置: " + JsonConvert.SerializeObject(FlowerConfig));
        }
        
        if (cols.Length >= 12)
        {
            string first = cols[11].Trim();
            string[] levels = cols[12].Split('_');
            MemoryConfig = new MemoryConfig { FirstLevel = int.Parse(first), CycleLevels = levels.Select(int.Parse).ToList() };
            Debug.Log("解析完成后的记忆雷达配置: " + JsonConvert.SerializeObject(MemoryConfig));
        }
        // 金币机制解析
        if (cols.Length >= 14)
        {
            string first = cols[13].Trim();
            string[] levels = cols[14].Split('_', StringSplitOptions.RemoveEmptyEntries);
            GoldCoverConfig = new GoldCoverConfig 
            { 
                IsOpen = TryParseBool(opens, 4, true), // 默认给 true 兜底
                FirstLevel = int.Parse(first), 
                CycleLevels = levels.Select(int.Parse).ToList() 
            };
            Debug.Log("解析完成后的金币机制配置: " + JsonConvert.SerializeObject(GoldCoverConfig));
        }
    }

    /// <summary>
    /// 加载变体关卡包（高手 / 大师）。缺资源或抛异常都返回 null，绝不中断配置加载协程
    /// —— 一旦协程被打断，后面的 Praise / Combo / Mechanics 配置全都加载不上。
    /// </summary>
    private ChessPackInfo TryLoadVariantPack(string assetName)
    {
        try
        {
            ChessPackInfo pack = AdvancedBundleLoader.SharedInstance
                .LoadScriptableObject(ToolUtil.GetLanguageBundle(), assetName) as ChessPackInfo;

            if (pack == null)
                pack = AdvancedBundleLoader.SharedInstance
                    .LoadScriptableObject("chinesesimplified", assetName) as ChessPackInfo;

            if (pack == null)
                Debug.LogWarning($"[能力分层] 未找到关卡包 {assetName}（需新建 ChessPackInfo 并用烘培器导入 gs/ds 的 json）");

            return pack;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[能力分层] 加载关卡包 {assetName} 异常，回落标准版：{ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 前期难度分层条件表 cypz_abilityTier.csv
    /// 双表头（第 1 行中文说明、第 2 行英文变量名），第 3 行起为数据。
    /// 字段：LID / GST / DST / Wrong / Fail / Item
    ///
    /// ★ 四个必须做的容错（策划表原件实测，任何一条漏掉都会静默不打标）：
    ///   1. UTF-8 BOM —— 首行首列实际是 "\uFEFF关卡ID"
    ///   2. 尾部空列 —— 原件数据行尾部有 13 个空列，不能按列数强校验
    ///   3. 列位校验 —— 区间值含逗号必须带引号；引号丢了会整体右移 1 列且不报错
    ///   4. 全角括号 —— GST 部分行 / DST 全部行是全角「（）」，不归一会 TryParse 失败
    /// </summary>
    private void LoadAbilityTierConfig(string assetText)
    {
        var rules = new List<AbilityTierRule>();
        List<string> lines = ToolUtil.SplitCsvLines(assetText);

        for (int i = 2; i < lines.Count; i++)
        {
            string line = lines[i];
            if (string.IsNullOrWhiteSpace(line)) continue;

            line = line.TrimStart('\uFEFF');
            string[] fields = ParseCsvLineAndCleanQuotes(line);
            if (fields == null || fields.Length < 6) continue;
            if (string.IsNullOrWhiteSpace(fields[0])) continue;

            try
            {
                if (!int.TryParse(fields[0].Trim(), out int lid)) continue;

                // ★ 列位校验：末三列必须是整数，否则说明区间值的引号丢失、列已右移
                if (!int.TryParse(fields[3].Trim(), out int wrong) ||
                    !int.TryParse(fields[4].Trim(), out int fail) ||
                    !int.TryParse(fields[5].Trim(), out int item))
                {
                    Debug.LogError($"[能力分层] 第 {i + 1} 行疑似列错位（末三列非整数），已丢弃：{line}");
                    continue;
                }

                rules.Add(new AbilityTierRule
                {
                    LID = lid,
                    GST = fields[1].Trim(),
                    DST = fields[2].Trim(),
                    Wrong = wrong,
                    Fail = fail,
                    Item = item,
                });
            }
            catch (Exception ex)
            {
                Debug.LogError($"[能力分层] 解析第 {i + 1} 行失败：{line} | {ex.Message}");
            }
        }

        AbilityTierManager.SetRules(rules);
        foreach (AbilityTierRule rule in rules)
            Debug.Log($"[能力分层] {rule}");
    }

    /// <summary>
    ///  StimulateRule 结算横幅激励词规则
    /// </summary>
    private void LoadStimulateRuleConfig(string assetText)
    {
        StimulateRules.Clear();
        List<string> lines = ToolUtil.SplitCsvLines(assetText);
        for (int i = 2; i < lines.Count; i++)
        {
            string[] fields = ParseCsvLineAndCleanQuotes(lines[i]);
            // 健壮性防御：如果当前行是彻底的空行，直接跳过
            if (fields == null || fields.Length == 0 || string.IsNullOrEmpty(fields[0])) continue;
            try
            {
                string[] banners = fields[0].Split(';', StringSplitOptions.RemoveEmptyEntries);
                StimulateRuleConfig stimulateRule = new StimulateRuleConfig
                {
                    BannerTypes = new BannerType[banners.Length], TitleRate = 0, StimulateRate = 0,
                };
                for (int j = 0; j < banners.Length; j++)
                {
                    string[] bType = banners[j].Split('_');
                    stimulateRule.BannerTypes[j] = new BannerType
                    {
                        Number = int.Parse(bType[0]),
                        Rate = int.Parse(bType[1])
                    };
                }

                string[] tRates = fields[1].Split(';', StringSplitOptions.RemoveEmptyEntries);
                if (tRates.Length >= 2)
                {
                    // 🌟 修复 2：优雅地切出 _ 后面的数字，替代危险的 Substring(-1)
                    stimulateRule.TitleRate = int.Parse(tRates[0].Split('_')[1]);
                    stimulateRule.StimulateRate = int.Parse(tRates[1].Split('_')[1]);
                }

                stimulateRule.ScatterFlowers = (fields[2] == "1"); // 如果填1表示开启撒花
                stimulateRule.Priority = string.IsNullOrEmpty(fields[3]) ? 0 : int.Parse(fields[3]);
                stimulateRule.Type = string.IsNullOrEmpty(fields[4]) ? 0 : int.Parse(fields[4]);
                if (!string.IsNullOrEmpty(fields[5]))
                {
                    string[] percents = fields[5].Split('_');
                    if (percents.Length >= 2)
                    {
                        stimulateRule.ZenPercent = new[] { int.Parse(percents[0]), int.Parse(percents[1]) };
                    }
                }

                stimulateRule.TitleKey = fields[6];
                if (!string.IsNullOrEmpty(fields[6]))
                {
                    stimulateRule.TitleKeys = fields[6].Split(new char[] { '_', ';' }, StringSplitOptions.RemoveEmptyEntries);
                }
                else
                {
                    stimulateRule.TitleKeys = Array.Empty<string>();
                }
                stimulateRule.PhraseKey = fields[7];
                stimulateRule.EmojiKey = fields[8];
                stimulateRule.LongTextKey = fields[9];
                StimulateRules.Add(stimulateRule);
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"解析第 {i} 行数据时崩溃! 内容: {lines[i]} | 错误: {ex.Message}\n{ex.StackTrace}");
            }
        }

        Debug.Log("鼓励词配置解析完成! " + JsonConvert.SerializeObject(StimulateRules));
    }

    /// <summary>
    /// 辅助方法：完美切分 CSV 列，并剥离外围双引号，同时保留单元格内容中的换行与逗号
    /// </summary>
    private string[] ParseCsvLineAndCleanQuotes(string line)
    {
        var list = new List<string>();
        var cur = new System.Text.StringBuilder();
        bool inQuote = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];

            if (c == '"')
            {
                if (i + 1 < line.Length && line[i + 1] == '"')
                {
                    cur.Append('"'); // 转义双引号
                    i++;
                }
                else
                {
                    inQuote = !inQuote; // 只切换状态，外层包裹的引号不录入内容
                }
            }
            else if (c == ',' && !inQuote)
            {
                list.Add(cur.ToString().Trim());
                cur.Clear();
            }
            else
            {
                cur.Append(c);
            }
        }

        list.Add(cur.ToString().Trim());
        return list.ToArray();
    }
    
    /// <summary>
    /// 解析 拼字玩法配置表 - EnterStimulate(关前激励).csv
    /// </summary>
    private void LoadEnterStimulateConfig(string csvText)
    {
    EnterStimulateConfigDict.Clear();

    if (string.IsNullOrEmpty(csvText))
    {
        Debug.LogError("EnterStimulate (关前激励) 配置表内容为空！");
        return;
    }

    // 借助现有工具类按行分割
    List<string> lines = ToolUtil.SplitCsvLines(csvText);

    // 索引 2 开始（跳过第0行中文说明，第1行英文变量名）
    for (int i = 2; i < lines.Count; i++)
    {
        string[] fields = ParseCsvLineAndCleanQuotes(lines[i]);

        // 健壮性防御：长度应至少覆盖到文本Key列 (索引10)
        if (fields == null || fields.Length < 11 || string.IsNullOrEmpty(fields[0])) continue;

        try
        {
            EnterStimulateConfig config = new EnterStimulateConfig();
            
            int.TryParse(fields[0], out config.StimulateID);
            int.TryParse(fields[1], out config.Priority);
            int.TryParse(fields[2], out config.LevelType);
            int.TryParse(fields[3], out config.BannerType);
            int.TryParse(fields[4], out config.LifeDay);
            int.TryParse(fields[5], out config.LevelProgress);

            // 处理包含 "%" 的概率字段 (如 "50%")
            string probStr = fields[6].Replace("%", "").Trim();
            float.TryParse(probStr, out config.Probability);

            int.TryParse(fields[7], out config.TimeWindow);
            int.TryParse(fields[8], out config.IconPosition);

            // 解析可能存在多个的图标组 (利用 _ 拆分)
            if (!string.IsNullOrEmpty(fields[9]))
            {
                config.Emojis = fields[9].Split(new char[] { '_', ';' }, StringSplitOptions.RemoveEmptyEntries);
            }
            else
            {
                config.Emojis = Array.Empty<string>();
            }

            // 解析本地化多语言Key文案组
            if (!string.IsNullOrEmpty(fields[10]))
            {
                config.TextLoop = fields[10].Split(new char[] { '_', ';' }, StringSplitOptions.RemoveEmptyEntries);
            }
            else
            {
                config.TextLoop = Array.Empty<string>();
            }

            EnterStimulateConfigDict[config.StimulateID] = config;
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"解析 关前激励表(EnterStimulate) 第 {i} 行时崩溃! 错误: {ex.Message}");
        }
    }

    Debug.Log($"[配置加载] 关前激励表加载完毕，共解析 {EnterStimulateConfigDict.Count} 条规则。");
    }
}