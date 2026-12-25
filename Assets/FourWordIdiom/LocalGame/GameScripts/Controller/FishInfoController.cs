using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;
using System.Linq;

public class FishaiInfoItem
{
    public int id;
    //轮次
    public int round;
    //能力系数（值越大机器人越强）
    public float ability;
    //目标词量（本轮）
    public int wordCount;
    //每次刷新允许不通关的机器人数量上限
    public int laxityNumber;
    //晋级人数（0 = 最后一轮，无晋级）
    public int upNumber;
    //旧字段：保留以兼容老配置表
    public float timeFactor;
    public float minTimer;
}

/// <summary>
/// 竞速轮次配置（KoiTurn.csv）：把「轮次维度」的数值与文案 key 集中到一张表。
/// 列：Turn / wordCount / LaxityNumber / UpNumber / KoiTitle / UpTitle / UpText / DownTitle / DownText / FailTitle / FailText
/// </summary>
public class FishTurnItem
{
    public int turn;
    public int wordCount;
    public int laxityNumber;
    public int upNumber;
    public string koiTitle;
    public string upTitle;
    public string upText;
    public string downTitle;
    public string downText;
    public string failTitle;
    public string failText;
}

public class FishAwardItem
{
    public int roundid;
    //第一名奖励内容
    public List<List<int>> rewardOne;
    //第二名奖励内容
    public List<List<int>> rewardTwo;
    //第三名奖励内容
    public List<List<int>> rewardThree;
    //★ 第四名奖励内容（新配置：所有排名皆有奖励；旧表没有该列时为 null）
    public List<List<int>> rewardFour;
    //★ 第五名奖励内容（旧表没有该列时为 null）
    public List<List<int>> rewardFive;
    //★ 鼓励奖励（莲花分，所有参与者都有）
    public int encourageZen;
    //★ 按轮次的结算文案 key
    public string winTextKey;
    public string loseTextKey;
}

/// <summary>
/// 竞速回合比赛中获取排名
/// </summary>
public class FishRankInfo
{
    public bool IsPlayer { get; set; }
    public string name { get; set; }
    public int Rank { get; set; }
    /// <summary>
    /// 该条目是否真正跑完本轮目标词量。
    /// 名次可以按词量排出 2/3 名，但「晋级」只发给到达终点的人，
    /// 所以结算/飞箱必须同时看这个标记，不能只看 Rank。
    /// </summary>
    public bool Reached { get; set; }
}

public class FishInfoController : MonoBehaviour
{
    #region 单例模式
    public static FishInfoController Instance;
    #endregion

    #region 竞速规则常量（新玩法）
    /// <summary>活动阶段数（1~4，目标词量 30/50/100/150）</summary>
    public const int RoundCount = 4;
    /// <summary>活动每天开放时间（8 点开，次日 0 点关）</summary>
    public const int DailyOpenHour = 8;
    /// <summary>两次进度刷新的最小间隔（秒）：间隔不足则只累计、不结算</summary>
    public const float MinRefreshInterval = 30f;
    /// <summary>单次刷新可回放的最大时间间隔（秒），防止离线多天后机器人瞬间冲线</summary>
    public const float MaxRefreshInterval = 600f;
    /// <summary>玩家速度 V 缺省值（词/秒，≈ 每秒 0.33 个词；等价于 3.03 秒/词）</summary>
    public const float DefaultPlayerSpeed = 0.33f;
    /// <summary>非通关节点刷新时，玩家"本次通关词量"的固定口径</summary>
    public const int FixedWordsChess = 10;   // 填字 / 方块消
    public const int FixedWordsHex = 30;     // 六边形（暂定）
    /// <summary>
    /// 答词速度采样提前量（关）：活动解锁前 N 关就开始本地记录 V。
    /// 解锁关卡见 <see cref="AppGameSettings.UnlockRequirements.FishOpenLevel"/>（当前 39），
    /// 即第 30 关起开始攒样本，保证解锁当天 V' 已有历史数据、不会落到缺省 0.33 词/秒。
    /// </summary>
    public const int SpeedSampleLeadLevels = 9;
    #endregion

    #region 核心字段
    private List<FishaiInfoItem> _fishaiInfoItems = new List<FishaiInfoItem>();
    private List<FishAwardItem> fishAwardItems = new List<FishAwardItem>();
    /// <summary>竞速轮次配置（KoiTurn.csv）：目标词量/不通关上限/晋级人数/各结算文案 key</summary>
    private List<FishTurnItem> _fishTurnItems = new List<FishTurnItem>();
    private readonly HashSet<int> _usedNumbers = new HashSet<int>();
    private readonly Random _rng = new Random();
    private readonly object _syncLock = new object();
    private int _globalPlayerCount;
    public event System.Action<string> OnFishTimeUpdated; // 定义事件
    public event System.Action<bool> OnFishTimeBtnCanHide; // 定义事件
    [HideInInspector] public DashCompetition dashparent;

    public event System.Action OnFishMatchOver; // 定义事件
    #endregion

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject); // 保持广告管理器在场景切换时不销毁
        }
        else
        {
            Destroy(gameObject);
        }       
    }
  
    private void Start()
    {
        InitializeData();

        UpdateFishTime();
    }
    
    public void UpdateFishTime()
    {
        StartCoroutine(WaitUpdateFishTime());
    }

    public IEnumerator WaitUpdateFishTime()
    {
        yield return new WaitForSeconds(0.8f);
        if(!string.IsNullOrEmpty(GameDataManager.Instance.FishUserSave.cloestime) )
            StartCoroutine(UpdateTime());
    }

    private void InitializeData()
    {
        // 从资源管理器获取数据（需替换实际数据源）
        TextAsset csvData = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo","MatchRobatTable");
        TextAsset awardcsvData = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo","MatchConfig");
        // ★ 竞速轮次配置表（目标词量 / 不通关上限 / 晋级人数 / 各结算文案 key）
        TextAsset turnCsvData = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo","KoiTurn");

        if (csvData != null)
        {
            ParseFishaiItems(csvData.text);
        }
        else
        {
            Debug.LogError("Failed to load CSV data.");
        }

        if (turnCsvData != null)
        {
            ParseFishTurnItems(turnCsvData.text);
        }
        else
        {
            // 表未打进 bundle 时回退到 MatchRobatTable + 代码常量，不阻断玩法
            Debug.LogWarning("[Fish] 未找到 KoiTurn 轮次配置表，目标词量/晋级人数/文案 key 回退到 MatchRobatTable 与代码默认");
        }

        if (awardcsvData != null)
        {
            ParseFishAwardItems(awardcsvData.text);
        }
        else
        {
            Debug.LogError("Failed to load CSV data.");
        }
    } 

    #region 公开接口

    public List<List<int>> GetAwardItems()
    {
        var save = GameDataManager.Instance.FishUserSave;
        return GetAwardItemsByRank(save != null ? save.rank : 0);
    }

    /// <summary>
    /// 按「指定名次」取本轮奖励（MatchConfig）：1~3 名 = 面板上三个宝箱，
    /// 结算页（<see cref="GetAwardItems"/>）按玩家实际名次取。
    /// 4/5 名缺列时逐级回退，保证任何名次都能拿到一份奖励，不会出现"空奖励"。
    /// </summary>
    public List<List<int>> GetAwardItemsByRank(int rank)
    {
        var save = GameDataManager.Instance.FishUserSave;
        if (save == null) return new List<List<int>>();

        FishAwardItem awardItem = fishAwardItems.Find((item) => item.roundid == save.curround);
        if (awardItem == null)
        {
            Debug.LogWarning($"[Fish] 未找到轮次 {save.curround} 的奖励配置(MatchConfig)");
            return new List<List<int>>();
        }

        switch (rank)
        {
            case 1:
                return awardItem.rewardOne ?? new List<List<int>>();
            case 2:
                return awardItem.rewardTwo ?? awardItem.rewardOne ?? new List<List<int>>();
            case 3:
                return awardItem.rewardThree ?? awardItem.rewardTwo ?? awardItem.rewardOne ?? new List<List<int>>();
            case 4:
                return awardItem.rewardFour ?? awardItem.rewardThree ?? awardItem.rewardTwo ?? awardItem.rewardOne ?? new List<List<int>>();
            case 5:
                return awardItem.rewardFive ?? awardItem.rewardFour ?? awardItem.rewardThree ?? awardItem.rewardTwo ?? awardItem.rewardOne ?? new List<List<int>>();
        }

        return new List<List<int>>();
    }

    /// <summary>
    /// 计算本轮名次（新玩法）：先按「是否跑完目标词量 + 到达先后」，未到达者按已跑词量降序排在后面。
    /// 名次从 1 开始连续编号；玩家或任一 AI 有进度时即更新排名（玩家 0 进度也参与排序），
    /// 全员均为 0 进度时视为无排名（入口不显示角标）。
    /// ★ 名次 ≠ 晋级：未到达目标词量的条目 Rank 可能是 2/3，但 <see cref="FishRankInfo.Reached"/>
    ///   为 false，结算与飞箱都必须再判一次，避免「AI 停在中途却显示晋级」。
    /// </summary>
    public List<FishRankInfo> RoundResultFishRank()
    {
        var save = GameDataManager.Instance.FishUserSave;
        int round = save.curround;
        int target = GetRoundTargetWordCount(round);
        AppGameSettings.FishTargetWordCount = target;

        var entries = new List<(bool IsPlayer, FishAISaveData Data, int Progress, bool Reached)>();
        if (save.aiSaveDatas != null)
        {
            foreach (var ai in save.aiSaveDatas)
            {
                if (ai == null) continue;
                entries.Add((false, ai, ai.Puzzleprogress, target > 0 && ai.Puzzleprogress >= target));
            }
        }
        bool hasAnyProgress = save.Puzzleprogress > 0;
        if (!hasAnyProgress && save.aiSaveDatas != null)
        {
            foreach (var ai in save.aiSaveDatas)
            {
                if (ai != null && ai.Puzzleprogress > 0)
                {
                    hasAnyProgress = true;
                    break;
                }
            }
        }
        // 有任一参与者产生进度就更新完整排名；玩家即使 0 进度也参与排序，避免 AI 先动时玩家无排名。
        if (hasAnyProgress)
            entries.Add((true, null, save.Puzzleprogress, target > 0 && save.Puzzleprogress >= target));

        // 兜底：已到终点却没记到达序（老存档 / 直接进结算页没走 RefreshRaceProgress），
        // 按已有到达序往后补一个号 —— 否则 key 会掉到未到达者堆里，被已经跑完的人挤到后面。
        if (target > 0 && save.Puzzleprogress >= target && save.playerFinishOrder <= 0)
            save.playerFinishOrder = NextFinishOrder(save);
        if (target > 0 && save.aiSaveDatas != null)
        {
            foreach (var ai in save.aiSaveDatas)
            {
                if (ai != null && ai.Puzzleprogress >= target && ai.finishOrder <= 0)
                    ai.finishOrder = NextFinishOrder(save);
            }
        }

        entries.Sort((a, b) =>
        {
            // ★ 名次首先看「是否到达终点」，而不是「已跑词量」：
            //   到达者（Reached）恒排在未到达者前面。
            if (a.Reached != b.Reached) return a.Reached ? -1 : 1;

            // ★ 到达者按到达序(finishOrder)排名：不同批次到达者到达序不同，按先后排，
            //   不引入「刷新前第3名、刷新后瞬间变第1」的名次跳变；
            //   同一次刷新内一起冲线的玩家与 AI 共用同一到达序(= 同时到达)，走到下方同序分支。
            //   未到达者没有到达序(finishOrder=0 → int.MaxValue)，走到下面按词量降序。
            int fa = a.IsPlayer ? save.playerFinishOrder : (a.Data != null ? a.Data.finishOrder : 0);
            int fb = b.IsPlayer ? save.playerFinishOrder : (b.Data != null ? b.Data.finishOrder : 0);
            int ka = fa > 0 ? fa : int.MaxValue;
            int kb = fb > 0 ? fb : int.MaxValue;
            if (ka != kb) return ka.CompareTo(kb);

            // 到达者到达序相同 = 同一批次同时到达 → 玩家优先（修复"同时到达仍判 AI 获胜"）
            if (a.Reached && b.Reached)
            {
                if (a.IsPlayer != b.IsPlayer) return a.IsPlayer ? -1 : 1;
                if (b.Progress != a.Progress) return b.Progress.CompareTo(a.Progress);
                return (a.Data?.aiid ?? 0).CompareTo(b.Data?.aiid ?? 0);
            }

            // 未到达者(都无到达序)：先按词量降序，词量仍相同才玩家优先
            if (b.Progress != a.Progress) return b.Progress.CompareTo(a.Progress);
            if (a.IsPlayer != b.IsPlayer) return a.IsPlayer ? -1 : 1;
            return (a.Data?.aiid ?? 0).CompareTo(b.Data?.aiid ?? 0);
        });

        var result = new List<FishRankInfo>();
        int rank = 0;
        foreach (var x in entries)
        {
            rank++;
            if (x.IsPlayer) save.rank = rank;
            else x.Data.rank = rank;

            result.Add(new FishRankInfo
            {
                IsPlayer = x.IsPlayer,
                name = x.IsPlayer ? "" : x.Data.ainame,
                Rank = rank,
                Reached = x.Reached
            });
        }

        if (!hasAnyProgress)
            save.rank = 0;

        return result;
    }
    
    /// <summary>
    /// 结算页面是否限时竞速进度动画
    /// </summary>
    /// <returns></returns>
    public bool IsShowFishProgressAnim()
    {
        var save = GameDataManager.Instance.FishUserSave;
        if (RoundFishIsOver()) return false;
        if (string.IsNullOrEmpty(save.roundstarttime)) return false;
        return true;
    }


    /// <summary>
    /// 竞速回合比赛是否结束（新规则）：
    ///   第三名决出即结束（含玩家），所以终点人数 ≥ 3 就结束；
    ///   玩家自己跑到终点也算结束（玩家必在前三）。
    /// </summary>
    /// <returns></returns>
    public bool RoundFishIsOver()
    {
        var save = GameDataManager.Instance.FishUserSave;
        int target = GetRoundTargetWordCount(save.curround);

        if (save.Puzzleprogress >= target)
            return true;

        if (save.aiSaveDatas == null) return false;

        int finished = 0;
        foreach (var ai in save.aiSaveDatas)
        {
            if (ai != null && ai.Puzzleprogress >= target) finished++;
        }

        return finished >= 3;
    }

    /// <summary>
    /// 竞速玩法是否已解锁（同步自 WT 1.9.8，补 HexWord 双模式判定）
    /// 说明：仅新增"解锁"判定，活动周时间窗口仍沿用 HexWord 原有 GetOpenFishFunction 逻辑。
    /// 解锁 = （关卡进度达标 或 老用户豁免标记）且 答词速度采样 ≥ 9 条（2026-12-15 补充需求，2026-12-18 严格启用）。
    /// </summary>
    public bool IsOpen()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return false;

        // 条件 1：等级达标（HexWord 双模式：六边形 / 拼字任一达标即可）
        // 进度语义：CurrentXxxStage = 「当前待玩的关卡」，通关 N 关后变为 N+1。
        // 解锁点：通关第 38 关后（进度到 39）解锁（= 39 关开始可玩竞速）；
        // 2026-12-24 起未解锁前不再露出带锁入口，整块隐藏，动态「第X关」提示已停用。
        bool isLevelReached =
            GameDataManager.Instance.UserData.CurrentHexStage >= AppGameSettings.UnlockRequirements.FishOpenLevel
            || GameDataManager.Instance.UserData.CurrentChessStage >= AppGameSettings.UnlockRequirements.FishOpenLevel;

        // 条件 2：老用户豁免 → 只认持久标记 fishRaceUnlocked（FeatureUnlockMigration 写入）。
        // ★ 不能再用 aiSaveDatas / roundstarttime：这两个是"本回合"状态，
        //   每局结算（MatchSuccess / CompetitionFail 必调 ResetFishData）都会清空，
        //   老玩家（进度 <39 关）打完一局就会从"已解锁"退回"锁定/隐藏"，且比赛进度不再计入。
        bool isLegacyUnlocked = GameDataManager.Instance.UserData.fishRaceUnlocked;

        // 条件 3（2026-12-15 补充需求，2026-12-18 按用户确认严格启用）：本地答词速度采样必须 ≥ 9 条。
        // 目的：避免老用户升级上来采样为空时用缺省 V 参战导致 AI 行为异常——采样不足则玩法保持锁定。
        // ★ 不会死锁：采样入口 MatchFishTable.TryRecordPassSpeed 独立于本判定（结算页一进来就记），
        //   老用户继续「全新开局 + 未跳关」完整通关即可逐步攒满 9 条后自动解锁。
        var fishSave = GameDataManager.Instance.FishUserSave;
        int sampleCount = fishSave != null && fishSave.speedSamples != null ? fishSave.speedSamples.Count : 0;
        bool hasEnoughSamples = sampleCount >= SpeedSampleLeadLevels;

        return (isLevelReached || isLegacyUnlocked) && hasEnoughSamples;
    }

    /// <summary>
    /// 确保竞速时间窗已按「每天 8:00 开、次日 0:00 关」刷新。
    /// 跨天时同步处理上一场的收尾：到达/超过关闭时间（次日 0:00）后一律清空上一场全部状态
    /// （含未完成进度、已匹配待开始、已完成未领奖的结果），轮次回到第 1 轮；
    /// 次日入口重新显示时重新走「加入 + 匹配」流程。
    /// </summary>
    public void EnsureFishTimeWindow()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.FishUserSave == null) return;

        var save = GameDataManager.Instance.FishUserSave;

        DateTime now = DateTime.Now;
        DateTime open = now.Date.AddHours(DailyOpenHour);   // 当天 8:00
        // ★ 关闭时间 = 当天日期的 24:00（即次日 0:00）。
        //   原写法 open.AddDays(1) 把「今天 8:00」加一天算成了「明天 8:00」，
        //   导致 18:13 的剩余时间算成 13 时（实际应到次日 0:00，约 5 时）。
        DateTime close = open.Date.AddDays(1);
        if (now < open)
        {
            // 凌晨 0~8 点：上一场已于今天 0:00 结束（open 是昨天 8:00，close 是今天 0:00）
            open = open.AddDays(-1);
            close = close.AddDays(-1);
        }

        string newOpen = open.ToString();
        string newClose = close.ToString();

        // ★ 已到/已过关闭时间（次日 0:00）：一律清空上一场状态（含未完成的进度、
        //   「已匹配待开始」的 hasMatched、已完成但未领奖的结果），轮次回到第 1 轮，
        //   次日入口重新显示时重新走「加入 + 匹配」流程。
        //   clearedCloseTime 记录已清理过的关闭时间，保证每场只清一次，不会在 0:00~8:00 反复重置。
        DateTime savedClose;
        if (DateTime.TryParse(save.cloestime, out savedClose)
            && now >= savedClose
            && save.clearedCloseTime != save.cloestime)
        {
            save.ResetFishData();
            save.curround = 1;
            save.clearedCloseTime = save.cloestime;
            save.SaveData();
            Debug.Log($"[Fish] 已过活动关闭时间({save.cloestime})，清空上一场全部状态并回到第 1 轮，下次入口重新匹配");
        }

        bool windowChanged = save.cloestime != newClose;
        if (!windowChanged && !string.IsNullOrEmpty(save.opentime)) return;

        save.opentime = newOpen;
        save.cloestime = newClose;
        UpdateFishTime();
    }

    /// <summary>
    /// 获取竞速功能是否开启（新规则：周一到周日每天 8:00 开启，次日 0:00 关闭）
    /// </summary>
    /// <returns></returns>
    public bool GetOpenFishFunction()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.FishUserSave == null) return false;
        return DateTime.Now.Hour >= DailyOpenHour;
    }
    
    /// <summary>
    /// 获取指定轮次的竞速AI保存数据
    /// </summary>
    /// <param name="id"></param>
    /// <returns></returns>
    public List<FishAISaveData> GetRoundFishaiSaveItems(int roundindex)
    {
        List<FishAISaveData> fishAISaves = GameDataManager.Instance.FishUserSave.aiSaveDatas;
        if (fishAISaves == null)
        {
            fishAISaves = new List<FishAISaveData>();
            GameDataManager.Instance.FishUserSave.aiSaveDatas = fishAISaves;
        }

        // 版本迁移：老存档是 5 机器人 / 无能力系数，直接按新配置重建本局机器人
        bool invalid = fishAISaves.Count != 4;
        if (!invalid)
        {
            foreach (var ai in fishAISaves)
            {
                if (ai == null || ai.ability <= 0f) { invalid = true; break; }
            }
        }
        if (invalid)
        {
            Debug.LogWarning($"[Fish] 机器人数据与新版配置不匹配（{fishAISaves.Count} 个），按新配置重建第 {roundindex} 轮");
            fishAISaves.Clear();
        }

        if (fishAISaves.Count <= 0)
        {
            // 每局重新分配机器人昵称：_usedNumbers 是进程级缓存，不清会在多局之后耗尽名字池
            _usedNumbers.Clear();
            // 获取当前玩家真实关卡数
            int playerLevel = GameDataManager.Instance.UserData.CurrentChessStage;
            int maxLevel = playerLevel+100; // 从配置获取最大关卡
            
            List<FishaiInfoItem>  fishaiInfos = GetRoundFishaiItems(roundindex);
            foreach (var aInfo in fishaiInfos)
            {
                // 智能关卡生成系统
                int aiLevel = CalculateAILevel(
                    playerLevel: playerLevel,
                    maxLevel: maxLevel,
                    aiIndex: fishaiInfos.IndexOf(aInfo),
                    totalAI: fishaiInfos.Count,
                    roundIndex: roundindex
                );
                
                var fishAI = new FishAISaveData()
                {
                    aiid = aInfo.id,
                    iscliam = false,
                    rank = 0,
                    ainame = GeneratePlayerName(),
                    updatePuzzleusetime = 0,
                    ailevel = aiLevel,
                    Puzzleprogress = 0,
                    // 新玩法：能力系数来自配置；懈怠系数 L 与到达序号每局从 0 开始
                    ability = aInfo.ability > 0f ? aInfo.ability : 0.5f,
                    laxity = 0f,
                    finishOrder = 0,
                };
                fishAISaves.Add(fishAI);
            }
            Shuffle(fishAISaves);
        }
       
        return fishAISaves;
    }
    
    /// <summary>
    /// 随机获取名称
    /// </summary>
    /// <returns></returns>
    public string GeneratePlayerName()
    {
        // 使用锁确保线程安全（多线程环境下避免竞争条件）
        lock (_syncLock)
        {
            // 获取当前语言配置中名字的最大索引值
            int maxValue = MultilingualManager.Instance.GetNameLength();
    
            // 检查是否所有名字都已被使用（+1是因为Random.Next的上界是排他性的）
            if (_usedNumbers.Count >= maxValue + 1)
            {
                throw new InvalidOperationException("所有名字已用完");
            }

            int number;
            int attempts = 0;
            const int maxAttempts = 10000; // 最大尝试次数限制（防止死循环）
            string currentPlayerName = GameDataManager.Instance.UserData.UserName; // 缓存当前用户名

            // 生成不重复且不等于当前用户名的随机名字
            while (true)
            {
                number = _rng.Next(0, maxValue + 1);
                if (++attempts > maxAttempts)
                {
                    throw new InvalidOperationException($"无法在{maxAttempts}次尝试内生成有效名称");
                }

                if (!_usedNumbers.Contains(number)&&
                    MultilingualManager.Instance.GetName(number) != currentPlayerName)
                {
                    break;
                }
            }

            // 记录已使用的索引
            _usedNumbers.Add(number);
        
            // 直接返回缓存结果（避免二次查询）
            return MultilingualManager.Instance.GetName(number);
        }
    }

    #region 竞速进度刷新（概率模型）

    /// <summary>刷新活动进度的触发来源</summary>
    public enum RaceRefreshReason
    {
        PlayerPass, // 玩家通关
        EnterHome,  // 玩家进入主页
        EnterPanel, // 玩家进入活动页
        Tick        // 活动页驻留定时刷新
    }

    /// <summary>速度采样起点关卡 = 解锁关卡 - <see cref="SpeedSampleLeadLevels"/>（当前 39 - 9 = 第 30 关）</summary>
    public int SpeedSampleStartLevel
    {
        get { return Mathf.Max(1, AppGameSettings.UnlockRequirements.FishOpenLevel - SpeedSampleLeadLevels); }
    }

    /// <summary>
    /// 是否已进入「提前采样」区间。与活动是否解锁 / 时间窗 / 防蹭分无关：
    /// 玩家进度到起点关卡（第 30 关）就开始攒 V 样本，解锁时 V' 直接可用。
    /// 进度语义：通关 N 关后 CurrentXxxStage = N+1，结算时已经 +1，
    /// 所以 `> start` 等价于「刚打完第 30 关及以后」——到解锁（39）刚好攒满 9 条（30~38），
    /// 与 V' 的 9 条窗口严丝合缝。
    /// </summary>
    public bool InSpeedSampleWindow()
    {
        var user = GameDataManager.Instance?.UserData;
        if (user == null) return false;
        int start = SpeedSampleStartLevel;
        return user.CurrentChessStage > start || user.CurrentHexStage > start;
    }

    /// <summary>
    /// 主页 / 结算页锁定态显示的「预计解锁关卡 id」（2026-12-18 需求）。
    /// 公式：max(基础解锁关, 当前进度 + 还差的采样条数)。
    /// 例：新玩家正常显示 39；老用户 50 关、0 条采样 → 59；50 关、8 条 → 51。
    /// 当前进度取拼字 / 六边形较大者，与 IsOpen 的进度语义一致。
    /// </summary>
    public int GetExpectedUnlockLevel()
    {
        var user = GameDataManager.Instance?.UserData;
        if (user == null) return AppGameSettings.UnlockRequirements.FishOpenLevel;

        int current = Mathf.Max(user.CurrentHexStage, user.CurrentChessStage);
        var fishSave = GameDataManager.Instance.FishUserSave;
        int sampleCount = fishSave != null && fishSave.speedSamples != null ? fishSave.speedSamples.Count : 0;
        int remaining = Mathf.Max(0, SpeedSampleLeadLevels - sampleCount);
        return Mathf.Max(AppGameSettings.UnlockRequirements.FishOpenLevel, current + remaining);
    }

    /// <summary>
    /// 记录一次通关的答词速度采样。按需求口径 V = 本关词量 / 通关时长（词/秒）。
    /// 概率式 A×T×V/S、移动式 A×T×V 均以「词/秒」V 代入（见 SimulateRobots）。
    /// V' 取最近 9 条采样（≈ 解锁前 9 关 + 后续滚动窗口）的中位数。
    /// </summary>
    public void RecordLevelSpeed(int wordCount, int seconds)
    {
        if (wordCount <= 0 || seconds <= 0) return;
        var save = GameDataManager.Instance?.FishUserSave;
        if (save == null) return;

        // V = 通关词量 / 通关时长（词/秒）；数值越大答得越快
        save.AddSpeedSample(wordCount / (float)seconds);

        // ★ 采样必须立即落地：活动未解锁时不会走 RefreshRaceProgress（那里才存档），
        //   否则冷启动后提前攒的 9 条样本会全部丢失，解锁当天又退回缺省 0.33 词/秒。
        save.SaveData();
    }

    /// <summary>玩家答词速度 V（词/秒，数值越大越快）：最近 9 关中位数，无数据用缺省值</summary>
    public float GetPlayerSpeed()
    {
        var save = GameDataManager.Instance?.FishUserSave;
        float v = save != null ? save.GetMedianSpeed() : 0f;
        return v > 0.0001f ? v : DefaultPlayerSpeed;
    }

    /// <summary>
    /// GM：直接设置竞速公式里的 V（词/秒 = 通关词量÷通关时长，数值越大越快）。
    /// 2026-12-16 改：输入框直接填 V，写入 9 条速度采样 → GetMedianSpeed/GetPlayerSpeed →
    /// 概率式 P=A×T×V/S 与移动式 move=A×T×V×Z×(L+1) 用到的 V 立即等于该值。
    /// 立即存档，重开游戏仍生效；之后正常通关会追加新采样逐步覆盖。
    /// </summary>
    public void DebugSetRaceV(float v)
    {
        var save = GameDataManager.Instance?.FishUserSave;
        if (save == null)
        {
            Debug.LogWarning("[Fish] GM 设置竞速 V 失败：FishUserSave 为空");
            return;
        }
        if (v <= 0f || float.IsNaN(v) || float.IsInfinity(v))
        {
            Debug.LogWarning("[Fish] GM 设置竞速 V 失败：数值非法（需 >0 词/秒）");
            return;
        }

        save.SetAllSpeedSamples(v);
        save.SaveData();
        Debug.Log($"[Fish] GM 直接设置公式 V = {v:F3} 词/秒（9 条速度采样同值 → GetPlayerSpeed={GetPlayerSpeed():F3}）");
    }

    /// <summary>
    /// 刚通关那一关的用时（秒）。
    /// 优先取「本次通关」在控制器上定格的时长：拼字走 <see cref="ChessStageController.FinishedStageSeconds"/>，
    /// 方块消 / 六边形走 <see cref="StageHexController.FinishedStageSeconds"/>（两者都已排除暂停 / 商店 / 广告时段）。
    /// ★ 旧实现只读 passLevelUseTime，而拼字链路从不写这张字典，导致拼字玩家永远拿到 0（跳过采样）
    ///   或拿到别的模式的旧关卡值（污染 V'）；同时该字典按"关卡号最大"取值，重玩旧关会重复采到旧值。
    /// 返回 0 表示取不到，调用方应跳过本次采样（V 继续沿用历史中位数）。
    /// </summary>
    public int GetJustFinishedLevelSeconds()
    {
        int mode = GameDataManager.Instance?.UserData != null
            ? GameDataManager.Instance.UserData.levelMode
            : (int)LevelType.ChessWord;

        float live = GetFinishedSecondsByMode(mode);
        if (live > 0.01f) return Mathf.Max(1, Mathf.RoundToInt(live));

        // 兜底：本地关卡用时字典（控制器已销毁 / 老存档 / 结算页早于控制器赋值）
        var dict = GameDataManager.Instance?.UserData?.passLevelUseTime;
        if (dict == null || dict.Count == 0) return 0;

        int bestKey = int.MinValue, bestVal = 0;
        foreach (var kv in dict)
        {
            if (kv.Key > bestKey)
            {
                bestKey = kv.Key;
                bestVal = kv.Value;
            }
        }
        return bestVal > 0 ? bestVal : 0;
    }

    /// <summary>
    /// 按玩法取「本次通关」定格的秒数：主控制器存在就只用它的值（未赋值返回 -1 表示这次采不到），
    /// 主控制器不存在时才用另一个作兜底，避免跨玩法拿到上一局的陈旧时长。
    /// </summary>
    private static float GetFinishedSecondsByMode(int mode)
    {
        bool chessMode = mode == (int)LevelType.ChessWord;
        if (chessMode)
        {
            if (ChessStageController.Instance != null) return ChessStageController.Instance.FinishedStageSeconds;
            return StageHexController.Instance != null ? StageHexController.Instance.FinishedStageSeconds : -1f;
        }

        if (StageHexController.Instance != null) return StageHexController.Instance.FinishedStageSeconds;
        return ChessStageController.Instance != null ? ChessStageController.Instance.FinishedStageSeconds : -1f;
    }

    /// <summary>
    /// 本关答词速度是否"有效可采样"（2026-12-15 补充需求）：
    ///   ① 看视频跳关（仅拼字模式）：本关不是完整作答，时长不可信 → 不计入；
    ///   ② 带进度续玩通关（老用户升级上来、活动已解锁时常见）：时长只覆盖后半段，
    ///      不是完整通关时间 → 不计入。
    /// 只有「全新开局 + 未跳关」的完整通关才计入 V'。判断依据由两个关卡控制器在
    /// 进关瞬间定格（IsFreshBoardForFishSpeed），结算时才读，避免进度标记已被改写。
    /// </summary>
    public bool CanRecordSpeedForJustFinishedLevel()
    {
        int mode = GameDataManager.Instance?.UserData != null
            ? GameDataManager.Instance.UserData.levelMode
            : (int)LevelType.ChessWord;

        bool chessMode = mode == (int)LevelType.ChessWord;
        if (chessMode)
        {
            var ctrl = ChessStageController.Instance;
            // 控制器已销毁（极少数时序）→ 无法确认是完整通关，保守不计入
            if (ctrl == null) return false;
            if (ctrl.IsJump) return false;                       // ① 视频跳关
            if (!ctrl.IsFreshBoardForFishSpeed) return false;    // ② 带进度续玩
        }
        else
        {
            var ctrl = StageHexController.Instance;
            if (ctrl == null) return false;
            // 方块消 / 六边形没有「看视频跳关」，只需拦带进度续玩
            if (!ctrl.IsFreshBoardForFishSpeed) return false;    // ② 带进度续玩
        }
        return true;
    }

    /// <summary>
    /// 记录玩家在关卡内消耗的道具，用于宽容系数 Z：
    /// 灯泡 -0.1、蝴蝶 -0.05、火箭 -0.3，在下一次"通关节点"刷新时统一扣除（2026-12-16 需求调整）。
    /// Z 初始 1、每道具扣 a、最小 0。
    /// </summary>
    public void NoteToolUsed(LimitRewordType type)
    {
        var save = GameDataManager.Instance?.FishUserSave;
        if (save == null || !IsRaceRunning(save)) return;

        switch (type)
        {
            case LimitRewordType.Tipstool:      // 灯泡 a=0.1
                save.pendingToolPenalty += 0.1f;
                break;
            case LimitRewordType.Butterfly:     // 蝴蝶 a=0.05
                save.pendingToolPenalty += 0.05f;
                break;
            case LimitRewordType.AutoComplete:  // 火箭 a=0.3
                save.pendingToolPenalty += 0.3f;
                break;
        }
    }

    /// <summary>
    /// 进入新游戏关卡时重置竞速宽容系数 Z（2026-12-17 需求）。
    /// Z 恢复初始值 1，同时清掉本关尚未结算的道具扣减 pendingToolPenalty；
    /// 每关独立计算宽容，避免早几关用道具一直削弱后面所有关卡的 AI。
    /// 由拼字/六边形两个关卡开始入口（SetStageData）调用。
    /// ★ 只在新关（全新棋盘开局）重置；同关续玩（isFreshBoard=false）保留当前 Z 与待扣道具。
    /// </summary>
    /// <param name="isFreshBoard">true=换新关/全新开局（重置），false=同关续玩（保留）</param>
    public void ResetToleranceOnNewLevel(bool isFreshBoard)
    {
        if (!isFreshBoard) return;
        var save = GameDataManager.Instance?.FishUserSave;
        if (save == null) return;
        // 已经是初始状态则无需写盘/刷日志，避免每次进关都存一次档
        if (Mathf.Approximately(save.toleranceZ, 1f) && save.pendingToolPenalty <= 0f) return;
        float zBefore = save.toleranceZ;
        float penaltyBefore = save.pendingToolPenalty;
        save.toleranceZ = 1f;
        save.pendingToolPenalty = 0f;
        save.SaveData();
        Debug.Log($"[Fish] 换新关重置宽容系数: Z {zBefore:F3}→1.000, 待扣道具 {penaltyBefore:F3}→0（同关续玩不重置）");
    }

    /// <summary>本局是否处于进行中（已开局、未结束、未领奖、有机器人数据）</summary>
    public bool IsRaceRunning(FishUserSaveData save)
    {
        return save != null
            && !string.IsNullOrEmpty(save.roundstarttime)
            && !save.isRoundOver
            && !save.iscliam
            && save.aiSaveDatas != null
            && save.aiSaveDatas.Count > 0;
    }

    /// <summary>
    /// 刷新活动进度。三个时机触发：玩家通关 / 进入主页 / 进入活动页（活动页驻留时也按 30s 节奏刷新）。
    /// 两次刷新间隔 ≤ 30s 时只累计本次通关词量，不推进机器人。
    /// </summary>
    public void RefreshRaceProgress(RaceRefreshReason reason, int passedWords)
    {
        var save = GameDataManager.Instance?.FishUserSave;
        if (save == null) return;

        if (passedWords > 0) save.pendingPassWords += passedWords;
        if (!IsRaceRunning(save)) return;

        DateTime now = DateTime.Now;
        DateTime lastTime;
        if (!TryParseTime(save.lastRefreshTime, out lastTime))
        {
            // 首次刷新：以开局时间当作 t0（第 1 次间隔 T1 = t1 - 0）
            if (!TryParseTime(save.roundstarttime, out lastTime)) return;
        }

        double elapsed = (now - lastTime).TotalSeconds;

        int target = GetRoundTargetWordCount(save.curround);
        // ★ 玩家已跑满目标词量 = 本局终局，必须立即结算：
        //   原来 30s 抑制会把"刚好在上一轮刷新后 30s 内打满"的终局挡掉，
        //   战斗结束却不落 isRoundOver / 不算名次，得等下一次进面板才补。
        bool playerArrived = target > 0 && save.Puzzleprogress >= target;

        if (elapsed < MinRefreshInterval && !playerArrived) return; // 间隔不足 30s：累计，等下次
        if (elapsed > MaxRefreshInterval) elapsed = MaxRefreshInterval;

        int s = save.pendingPassWords > 0 ? save.pendingPassWords : GetFixedRefreshWords();
        float v = GetPlayerSpeed();

        // ★ 同一次刷新 = 同一个到达批次：本批冲线的 AI 与玩家共用同一到达序，
        //   使"同时到达"在排序里被识别为同序，从而触发「同序玩家优先」；
        //   不同批次仍按到达序先后排，不会重新引入「刷新瞬间名次跳变」。
        //   注意：先于 SimulateRobots 取号，避免把本批 AI 各自 +1 发成不同号。
        int batchFinishOrder = NextFinishOrder(save);
        SimulateRobots((float)elapsed, v, s, target, batchFinishOrder);

        // ★ 玩家到达终点 → 只记"到达序"，不再替机器人补推。
        //   规则：谁真的跑完目标词量，谁才算到达；没跑完的机器人就停在中途，
        //   名次可以按词量排到第 2/3，但结算/飞箱靠 FishRankInfo.Reached 判定，
        //   不会显示晋级（原来把机器人补推到满词量，等于给"没跑完的人"发了晋级）。
        if (playerArrived)
            RecordPlayerArrival(save, batchFinishOrder);

        save.lastRefreshTime = now.ToString();
        save.pendingPassWords = 0;

        RoundResultFishRank();

        if (RoundFishIsOver())
        {
            save.isRoundOver = true;
        }
        save.SaveData();
    }

    /// <summary>非通关节点刷新时，玩家"本次通关词量"的固定口径（填字/方块消 10，六边形 30）</summary>
    private int GetFixedRefreshWords()
    {
        int mode = GameDataManager.Instance?.UserData != null
            ? GameDataManager.Instance.UserData.levelMode
            : 2;
        return mode == 3 ? FixedWordsHex : FixedWordsChess;
    }

    /// <summary>
    /// 逐个机器人判定：
    ///   通关概率 P = 能力系数A × 时间系数(T×V/S) + 懈怠系数L；
    ///   本次刷新不通关的机器人数量受配置上限约束，满了则后面的机器人必通关；
    ///   通关 → 移动距离 move = A×T2×V×宽容系数Z×(L+1) + 随机数{-2..2}；
    ///          ★ 2026-12-17 口径：move 就是"需要更新的词语数量"，直接作为词数增量加到进度（删除 ×N/M 折算），
    ///          词数保底 9（保底指词语数量，非距离）；L 清零；
    ///   不通关 → 移动 0，L += 0.5。
    /// 说明：V 为"词/秒"（通关词量÷通关时长，数值越大越快），S 为本次刷新的通关词量，T2 为本次刷新时间间隔（秒）。
    ///   2026-12-17：删除旧的绝对时间线/10段/进度 cap，AI 走纯概率判定（通关才移动）；
    ///   同日按最新口径删除 move × N / M（M=900 水道总长）折算，move 直接是词数。
    /// </summary>
    /// <param name="batchFinishOrder">本次刷新批次的到达序：本批所有冲线 AI 共用该值，与玩家同批冲线时视为同时到达</param>
    private void SimulateRobots(float t, float v, int s, int target, int batchFinishOrder)
    {
        var save = GameDataManager.Instance.FishUserSave;
        if (save.aiSaveDatas == null || save.aiSaveDatas.Count == 0) return;
        if (s <= 0) s = FixedWordsChess;
        if (target <= 0) target = 1;

        int round = save.curround;
        int laxityLimit = GetLaxityNumber(round);

        // 宽容系数只在"通关节点"被道具扣减，且只降不升。
        // ★ 2026-12-16 修正：清零必须留在 if 内。原来写在 if 外无条件清零，
        //   若某次有效刷新不是通关节点（pendingPassWords==0）却已消耗道具，
        //   扣减条件不满足、待扣值却被抹掉 → 道具白用。现在只有真正扣进 Z 后才清零，
        //   非通关节点保留 pendingToolPenalty 到下一个通关节点一起扣，贴合策划口径。
        if (save.pendingPassWords > 0 && save.pendingToolPenalty > 0f)
        {
            float zBefore = save.toleranceZ;
            save.toleranceZ = Mathf.Max(0f, save.toleranceZ - save.pendingToolPenalty);
            Debug.Log($"[Fish] 宽容系数扣减: Z {zBefore:F3} - 道具 {save.pendingToolPenalty:F3} = {save.toleranceZ:F3}");
            save.pendingToolPenalty = 0f;
        }

        float z = save.toleranceZ >= 0f ? save.toleranceZ : 1f;
        // 当前 V 为"词/秒"：时间系数 = T×V/S（V 越大行动概率越高）
        float timeFactor = t * v / s;
        int failThisRefresh = 0;

        // ★ 2026-12-17：AI 走纯概率判定，无绝对时间线/分段概念。
        // ★ [Fish] 日志只在有机器人真正移动时才输出（含刷新参数与逐只行动明细）；
        //   全部机器人本轮都没动（不通关/已到终点）则不打任何日志。
        var movedLogs = new List<string>();

        foreach (var ai in save.aiSaveDatas)
        {
            if (ai == null) continue;
            if (ai.Puzzleprogress >= target) continue;

            // ★ AI 走纯概率判定：机器人只要没到终点就参与判定，通关即按 A×T×V×Z×(L+1)+随机 推进。
            float ability = ai.ability > 0f ? ai.ability : 0.5f;
            float p = Mathf.Clamp01(ability * timeFactor + ai.laxity);

            // ★ 强制通关时原来就不摇随机数；这里保持同样的随机消耗顺序，避免加日志改变结果
            bool forcedPass = failThisRefresh >= laxityLimit;
            float roll = -1f;
            bool pass = forcedPass;
            if (!forcedPass)
            {
                roll = UnityEngine.Random.value;
                pass = roll < p;
            }

            if (!pass)
            {
                ai.laxity += 0.5f;
                failThisRefresh++;
                // 未移动不打印日志
                continue;
            }

            float laxityBeforePass = ai.laxity;
            float luck = UnityEngine.Random.Range(-2, 3);
            // 当前 V 用「词/秒」口径：当前速度 × 时间 = 本次增长词数：A×T×V×Z×(L+1)
            float move = ability * t * v * z * (ai.laxity + 1f) + luck;
            // 2026-12-17 最新口径：move 就是"需要更新的词语数量"，直接取整作为词数增量（已删 ×N/M 折算）。
            //   ★ 保底 9 指 9 个"词语数量"（非距离）：词数增量至少 9。
            int delta = Mathf.Max(9, Mathf.RoundToInt(move));
            int oldProgress = ai.Puzzleprogress;

            int oldLevel = ai.ailevel;
            ai.laxity = 0f;
            ai.SetProgress(ai.Puzzleprogress + delta, target);
            // 2026-12-16 口径B：不再封顶到时间线 cap，进度按移动距离实际推进（最多到 target）。
            ai.ailevel++;
            if (ai.Puzzleprogress >= target && ai.finishOrder <= 0)
            {
                // 同批次冲线的 AI 共用 batchFinishOrder，与同批玩家形成"同时到达"同序
                ai.finishOrder = batchFinishOrder;
            }

            // ★ [Fish] 2026-12-17 日志改版：拆成「判定 / 移动」两行，带中文名与算式，便于直接看懂：
            //   判定：概率 P 怎么来的 + 掷点是否命中（或强制通关）；
            //   移动：移动距离公式逐项代入 + 结果怎样取整成推进词数 + 进度/L/等级/到达序。
            string verdict = forcedPass
                ? $"判定：强制通关（本轮不通关名额 {laxityLimit} 已用完，跳过概率掷点）"
                : $"判定：通关（通关概率 P={p:F4} = 能力A{ability:F3}×概率系数{timeFactor:F4} + 懈怠L{laxityBeforePass:F2}，掷点 {roll:F4} < P）";
            movedLogs.Add($"[Fish] 机器人[{ai.ainame}] {verdict}");

            string luckText = luck >= 0f ? $"+{luck:F0}" : $"{luck:F0}";
            movedLogs.Add($"[Fish] 机器人[{ai.ainame}] 移动：能力A{ability:F3} × 间隔T2 {t:F2}s × 速度V{v:F3} × 宽容Z{z:F3} × (懈怠L+1){laxityBeforePass + 1f:F2} + 随机数({luckText}) = 移动距离 {move:F2} → 推进 {delta} 词（四舍五入，保底9）｜进度 {oldProgress}→{ai.Puzzleprogress}/{target}｜懈怠L {laxityBeforePass:F2}→0｜等级 {oldLevel}→{ai.ailevel}｜到达序 {(ai.finishOrder > 0 ? ai.finishOrder.ToString() : "未到达")}");
        }

        if (movedLogs.Count > 0)
        {
            Debug.Log($"[Fish] 机器人刷新：第{round}轮 ｜ 刷新间隔T2={t:F2}s ｜ 玩家速度V={v:F3}词/秒 ｜ 本次通关词量S={s} ｜ 本轮目标词量N={target} ｜ 不通关名额上限={laxityLimit} ｜ 宽容系数Z={z:F3} ｜ 概率系数 T2×V/S={timeFactor:F4}");
            foreach (string line in movedLogs) Debug.Log(line);
        }
    }

    /// <summary>下一个到达终点的序号（1 开始）。玩家的到达序也算在内，避免玩家与 AI 撞号。</summary>
    private int NextFinishOrder(FishUserSaveData save)
    {
        int max = save != null && save.playerFinishOrder > 0 ? save.playerFinishOrder : 0;
        if (save != null && save.aiSaveDatas != null)
        {
            foreach (var ai in save.aiSaveDatas)
            {
                if (ai != null && ai.finishOrder > max) max = ai.finishOrder;
            }
        }
        return max + 1;
    }

    /// <summary>本轮真正跑完目标词量的人数（玩家 + 机器人）。未到达者不计入 —— "到达"只看词量是否跑满。</summary>
    public int CountReached(FishUserSaveData save)
    {
        if (save == null) return 0;
        int target = GetRoundTargetWordCount(save.curround);
        if (target <= 0) return 0;

        int finished = save.Puzzleprogress >= target ? 1 : 0;
        if (save.aiSaveDatas != null)
        {
            foreach (var ai in save.aiSaveDatas)
            {
                if (ai != null && ai.Puzzleprogress >= target) finished++;
            }
        }
        return finished;
    }

    /// <summary>
    /// 玩家到达终点时只做一件事：记到达序。
    /// ★ 不再把机器人补推/硬拉到目标词量 —— 没跑完的机器人就停在中途，
    ///   名次按词量排在后面没问题，但结算与飞箱会用 FishRankInfo.Reached 拦住晋级标识，
    ///   而不是像原来那样"替它跑完"来凑够三名到达者。
    /// </summary>
    private void RecordPlayerArrival(FishUserSaveData save, int batchFinishOrder)
    {
        if (save == null) return;
        if (save.playerFinishOrder <= 0)
            save.playerFinishOrder = batchFinishOrder;
    }

    private static bool TryParseTime(string value, out DateTime result)
    {
        result = default(DateTime);
        return !string.IsNullOrEmpty(value)
            && DateTime.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out result);
    }

    #endregion

    /// <summary>
    /// 兼容旧调用点：AI 进度不再走"绝对时间线"，改为刷新时统一推进。
    /// 保留该签名，避免 FishItem 等历史调用点编译不过。
    /// </summary>
    public void CheckAIPassLevel(int aiid, Action callback)
    {
        RefreshRaceProgress(RaceRefreshReason.Tick, 0);
        callback?.Invoke();
    }

    public void FishMatchOver()
    {
        OnFishMatchOver?.Invoke();
    }
    
    private string Gettime()
    {
        if(string.IsNullOrEmpty(GameDataManager.Instance.FishUserSave.cloestime)) return "";
        DateTime close = DateTime.Parse(GameDataManager.Instance.FishUserSave.cloestime); // 获取当天的 00:00

        // 计算剩余时间
        TimeSpan timeRemaining = close - DateTime.Now;
        if (timeRemaining.TotalMinutes > 0)
        {
            // 与每日任务入口同格式（X时YY分），供竞速页 / 大厅 / 结算页入口统一使用
            string time = FormatActivityRemain(timeRemaining);
            OnFishTimeUpdated?.Invoke(time); // 触发事件，通知所有订阅者
        }
        else
        {
            OnFishTimeBtnCanHide?.Invoke(false);
            return "";
        }
        // 输出倒计时
        return timeRemaining.TotalMinutes.ToString();
    }
    
    private IEnumerator UpdateTime()
    {
        yield return new WaitForSeconds(0.2f); // 等待 10 秒
        string time = Gettime();
       
        while (true)
        {
            time = Gettime();
            if (string.IsNullOrEmpty(time))
            {
                break; // 如果时间为空，退出循环
            }
            
            yield return new WaitForSeconds(1f); // 等待 10 秒
        }
    }

    #endregion

    #region 核心逻辑
    
    
    // 智能关卡生成算法
    private int CalculateAILevel(int playerLevel, int maxLevel, int aiIndex, int totalAI, int roundIndex)
    {
        // 参数配置（可通过ScriptableObject调整）
        float baseRange = Mathf.Clamp(playerLevel * 0.3f, 3, 8); // 动态波动范围
        float progressionBias = 0.4f * (roundIndex + 1);        // 轮次难度加成
        float positionWeight = 0.25f;                           // 列表位置影响系数
    
        // 正态分布随机（μ=0, σ=baseRange/2）
        float gaussian = Mathf.Clamp(
            GaussianRandom(0, baseRange/2), 
            -baseRange, 
            baseRange
        );
    
        // 基于位置的线性增长
        float positionFactor = (float)aiIndex / totalAI * positionWeight;
    
        // 最终关卡计算
        float calculatedLevel = playerLevel 
                                + gaussian 
                                + positionFactor * playerLevel 
                                + progressionBias;
        // 生态限制
        return Mathf.Clamp(
            Mathf.RoundToInt(calculatedLevel),
            1,
            Mathf.Min(maxLevel, playerLevel + 8) // 最高不超过玩家+8关
        );
    }

    // 高斯随机生成器
    private float GaussianRandom(float mean, float stdDev)
    {
        float u1 = 1.0f -  UnityEngine.Random.value;;
        float u2 = 1.0f -  UnityEngine.Random.value;;
        float randStdNormal = Mathf.Sqrt(-2 * Mathf.Log(u1)) * 
                              Mathf.Sin(2 * Mathf.PI * u2);
        return mean + stdDev * randStdNormal;
    }
    
    /// <summary>
    /// 获取指定轮次的竞速AI数据
    /// </summary>
    /// <param name="id"></param>
    /// <returns></returns>
    private List<FishaiInfoItem> GetRoundFishaiItems(int roundindex)
    {
        List<FishaiInfoItem>  fishaiInfos= _fishaiInfoItems.FindAll((item)=>roundindex==item.round);
        Shuffle(fishaiInfos);
        return fishaiInfos;
    }
    
    /// <summary>
    /// 获取指定轮次的竞速AI数据
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    /// <summary>
    /// 获取指定轮次的 AI 配置（★ 注意：按配置 id 查，不是按轮次）。
    /// 需要「本轮目标词量」请用 <see cref="GetRoundTargetWordCount"/>，不要拿 curround 直接调这里。
    /// </summary>
    public FishaiInfoItem GetCurrFishItem(int index)
    {
        return _fishaiInfoItems?.FirstOrDefault((item) => item.id == index);
    }

    /// <summary>
    /// 获取指定轮次的目标词量。
    /// ★ 2026-12-09 新表 MatchRobatTable.csv 已删掉「词量」列（只有 id/round/Ability/LaxityNumber/UpNumber），
    ///   目标词量改为**按轮次常量**：第 1~4 轮 = 30 / 50 / 100 / 150。表里若仍有 wordCount 列则优先用表值。
    /// ★ 历史修复：MatchRobatTable 的 id 是全局唯一（1~16），round 才是 1~4；
    ///   原调用方把 curround 当 id 传给 GetCurrFishItem，导致第 2/3/4 轮取到第 1 轮的目标，提前结算、名次算错。
    /// </summary>
    public int GetRoundTargetWordCount(int round)
    {
        // ★ 优先 KoiTurn 轮次配置表（策划指定该表为竞速轮次配置的权威来源）
        FishTurnItem turn = GetTurnItem(round);
        if (turn != null && turn.wordCount > 0)
            return turn.wordCount;

        // 回退：MatchRobatTable 若仍带 wordCount 列
        FishaiInfoItem item = _fishaiInfoItems?.FirstOrDefault(x => x.round == round);
        if (item != null && item.wordCount > 0)
            return item.wordCount;

        // 配置缺失兜底：按阶段给默认值（30/50/100/150），避免用到上一轮的数值
        switch (round)
        {
            case 1: return 30;
            case 2: return 50;
            case 3: return 100;
            case 4: return 150;
        }
        return AppGameSettings.FishTargetWordCount > 0 ? AppGameSettings.FishTargetWordCount : 30;
    }

    /// <summary>入口「已完成」文案（大厅入口与结算页入口共用，取 MatchLanguage 的 Completed）</summary>
    public string EntryCompletedText => GetMatchText("Completed");

    /// <summary>
    /// 竞速入口文本（三态口径，大厅入口 / 结算页入口共用）：
    ///   1) 本轮未开启（还没点「加入」，roundstarttime 为空）→ 活动限时剩余时间；
    ///   2) 本轮进行中                                          → 词量目标进度「a/X」；
    ///   3) 当前轮次完成（玩家达标，或三名机器人先到导致本轮结束）→「已完成」。
    /// 返回空串时调用方应隐藏文本。
    /// </summary>
    public string GetEntryText()
    {
        var save = GameDataManager.Instance?.FishUserSave;
        if (save == null) return "";

        // 1) 本轮未开启（还没点「加入」）→ 活动限时剩余时间（到次日 0:00）
        if (string.IsNullOrEmpty(save.roundstarttime))
            return GetActivityRemainText();

        // 2) 本轮完成 → 「已完成」（玩家达标，或三名机器人先到导致本轮结束）
        int target = GetRoundTargetWordCount(save.curround);
        if (target <= 0) target = 1;
        if (save.Puzzleprogress >= target || RoundFishIsOver())
            return EntryCompletedText;

        // 3) 进度中 → a/X（a 截断到 [0, X]，避免旧存档超量时显示 120/100）
        int cur = Mathf.Clamp(save.Puzzleprogress, 0, target);
        return $"{cur}/{target}";
    }

    /// <summary>
    /// 活动剩余时间文案（统一口径）：与「每日任务入口 / 限时灯笼入口」完全一致，
    /// 输出「X时YY分」（例：5时20分），分钟补两位，不显示秒。
    /// ★ 原实现用 <see cref="UIUtilities.GetDateDayStyle"/>，只输出小时（"05时"），
    ///   分钟被丢掉，和主页每日任务入口的格式对不上（2026-12-09 修）。
    /// </summary>
    public static string FormatActivityRemain(TimeSpan remain)
    {
        if (remain < TimeSpan.Zero) remain = TimeSpan.Zero;

        // 异常存档（剩余 ≥1 天，活动窗口本身最长只有 24h）才退回「天+时」，避免出现 25时 这类串
        if (remain.TotalHours >= 24) return UIUtilities.GetDateDayStyle(remain);

        return UIUtilities.FormatTimeRemaining(remain);
    }

    /// <summary>活动限时剩余时间（cloestime = 次日 0:00）；时间窗缺失或已过期返回空串</summary>
    public string GetActivityRemainText()
    {
        var save = GameDataManager.Instance?.FishUserSave;
        if (save == null || string.IsNullOrEmpty(save.cloestime)) return "";

        DateTime close;
        if (!DateTime.TryParse(save.cloestime, out close)) return "";

        TimeSpan remain = close - DateTime.Now;
        if (remain.TotalMinutes <= 0) return "";

        return FormatActivityRemain(remain);
    }

    /// <summary>本轮晋级人数（第 4 阶段配置为 0，表示无晋级、活动结束）</summary>
    public int GetUpNumber(int round)
    {
        // ★ 优先 KoiTurn 轮次配置
        FishTurnItem turn = GetTurnItem(round);
        if (turn != null) return Mathf.Max(0, turn.upNumber);
        FishaiInfoItem item = _fishaiInfoItems?.FirstOrDefault(x => x.round == round);
        return item != null ? Mathf.Max(0, item.upNumber) : 0;
    }

    /// <summary>本轮"每次刷新允许不通关的机器人数量上限"</summary>
    public int GetLaxityNumber(int round)
    {
        // ★ 优先 KoiTurn 轮次配置
        FishTurnItem turn = GetTurnItem(round);
        if (turn != null) return Mathf.Max(0, turn.laxityNumber);
        FishaiInfoItem item = _fishaiInfoItems?.FirstOrDefault(x => x.round == round);
        return item != null ? Mathf.Max(0, item.laxityNumber) : 0;
    }

    /// <summary>名次是否晋级（名次 &gt; 0 且在本轮晋级人数以内）</summary>
    public bool IsQualified(int rank)
    {
        if (rank <= 0) return false;
        return rank <= GetUpNumber(GameDataManager.Instance.FishUserSave.curround);
    }

    /// <summary>
    /// 结算是否属于「成功」侧（走 <see cref="MatchSuccess"/> 领奖、飞宝箱）：
    ///   前 3 轮 → 名次在晋级人数内；
    ///   第 4 轮 → 夺冠（名次 1）。KoiTurn 把第 4 轮 UpNumber 配成 0（＝无晋级）时也算成功，
    ///   否则冠军会被判成「挑战失败」进 CompetitionFail；
    ///   第 2 轮起第 3 名（不升不降）→ 同样走成功侧结算，按第 3 名奖励发放，不再走失败页只发安慰莲花分；
    ///   第 3/4 轮第 2 名 → 仅领第 2 名奖励、不晋级（第 3 轮 UpNumber=1 只有冠军晋级；
    ///   第 4 轮决赛同理），关闭后停留在当前轮次（命中 ShouldKeepRound）。
    /// 其余未晋级名次 → 挑战失败（CompetitionFail，发安慰莲花分）。
    /// </summary>
    public bool IsRoundSuccess(int rank)
    {
        if (rank <= 0) return false;
        if (IsQualified(rank)) return true;

        var save = GameDataManager.Instance != null ? GameDataManager.Instance.FishUserSave : null;
        if (save != null && ShouldKeepRound(save.curround, rank)) return true;

        // ★ 第 3/4 轮（淘汰赛/决赛）只有第 1 名晋级：第 2 名走成功侧按第 2 名领奖，但不晋级
        if (save != null && save.curround >= 3 && rank == 2) return true;

        bool isFinalRound = save != null && save.curround >= RoundCount;
        return isFinalRound && rank == 1;
    }

    /// <summary>
    /// 本轮未晋级但「不升不降」：结束后停留在当前轮次，下次继续参与同一轮，并按实际名次领奖。
    /// ★ 策划需求：第 2 轮起第 3 名不升不降（第 2 轮第 3 名不降到第 1 轮；第 3 轮第 3 名同理）。
    ///   第 3/4 轮第 2 名只领第 2 名奖励、不晋级，同样停留在当前轮次（不回初赛）。
    ///   其余未晋级名次仍按原规则回到第 1 轮。
    /// </summary>
    public bool ShouldKeepRound(int round, int rank)
    {
        if (round >= 2 && rank == 3) return true;
        // ★ 第 3/4 轮（淘汰赛/决赛）第 2 名：只领奖不晋级，但保留当前轮次
        return round >= 3 && rank == 2;
    }

    /// <summary>
    /// 锦鲤成就上报（一局只计一次，见 <see cref="FishUserSaveData.achieveCounted"/>）：
    ///   · Dragon 组（19~21「跃门」）：★ 仅第 4 轮（最终轮）完成挑战（跑到终点完赛）+1，
    ///     不限名次（第 1 名及其他完赛名次都算）；前 3 轮完赛、第 4 轮未跑完均不计；
    ///   · Speed 组（16~18「竞速」）：本局晋级（IsQualified）再 +1。
    /// 上报时机（靠 achieveCounted 防一局重复计数）：
    ///   · 拼字结算页上本轮竞速刚好结束（MatchFishTable.CheckFishBtn → RefreshRaceProgress 置 isRoundOver）时先报一次，
    ///     让本轮完成的竞速成就横幅就在当前拼字结算页弹出；
    ///   · 竞速成功结算（MatchSuccess）与失败结算（CompetitionFail）再调一次兜底（已报过则跳过）。
    /// 累计值与三档推进由 AchieveSaveDatas.UpdateAchieveItemData 负责，这里只报组首档位。
    /// </summary>
    public void ReportKoiAchievements()
    {
        FishUserSaveData save = GameDataManager.Instance != null ? GameDataManager.Instance.FishUserSave : null;
        if (save == null || save.achieveCounted) return;

        // 「完成挑战」= 玩家跑到终点完赛；未跑完不算完成
        int target = GetRoundTargetWordCount(save.curround);
        bool playerFinished = save.playerFinishOrder > 0 || (target > 0 && save.Puzzleprogress >= target);
        if (!playerFinished) return;

        save.achieveCounted = true;

        // ★ 跃门口径：只有第 4 轮（最终轮）完成挑战才计一次，不限名次
        if (save.curround >= RoundCount)
            GameDataManager.Instance.AchieveSaveDataList.UpdateAchieveItemData(AchieveType.Dragon1, 1);

        if (IsQualified(save.rank))
            GameDataManager.Instance.AchieveSaveDataList.UpdateAchieveItemData(AchieveType.Speed1, 1);
    }

    /// <summary>本轮是否有下一阶段（第 4 阶段之后活动结束）</summary>
    public bool HasNextRound()
    {
        return GameDataManager.Instance.FishUserSave.curround < RoundCount;
    }

    /// <summary>
    /// 竞速文案（统一入口）：MatchLanguage.csv 优先，缺失时回落 Multilingual，再缺返回 key。
    /// ★ 2026-12-09 起竞速文案独立成表（策划新增 MatchLanguage.csv），不再往 Multilingual 里加 key。
    /// </summary>
    public string GetMatchText(string key)
    {
        if (string.IsNullOrEmpty(key)) return string.Empty;

        MultilingualManager mgr = MultilingualManager.Instance;
        return mgr != null ? mgr.GetMatchString(key) : key;
    }

    /// <summary>阶段标题 key（KoiTurn.koiTitle）：初赛：鱼跃 / 复赛：破浪 / 淘汰赛：跃门 / 决赛：化龙</summary>
    public string GetRoundTitleKey(int round)
    {
        int r = Mathf.Clamp(round, 1, RoundCount);
        FishTurnItem t = GetTurnItem(r);
        if (t != null && !string.IsNullOrEmpty(t.koiTitle)) return t.koiTitle;
        return "KoiTitle" + r;
    }

    /// <summary>
    /// 竞速文案里的数字强调样式：字号 70，两套主色分开：
    ///   · 开始界面（CompetitionStart）→ #DD4400
    ///   · 竞速活动页（DashCompetition）→ #FFDC74
    /// 语言表里只写纯数字占位符（{0}/{1}），样式统一由程序补，改颜色/字号只改这里。
    /// </summary>
    public const string StartMatchNumberStyle = "<size=70><color=#DD4400>{0}</color></size>";
    public const string MatchNumberStyle = "<size=70><color=#FFDC74>{0}</color></size>";

    /// <summary>开始界面数字强调样式（字号 70 + #DD4400）</summary>
    public static string FormatStartMatchNumber(int value)
    {
        return string.Format(StartMatchNumberStyle, value);
    }

    /// <summary>竞速活动页数字强调样式（字号 70 + #FFDC74）</summary>
    public static string FormatMatchNumber(int value)
    {
        return string.Format(MatchNumberStyle, value);
    }

    /// <summary>
    /// 安全格式化：模板里的 {0}/{1} 依次填 args。
    /// 配置多写/少写占位符时**不抛 FormatException**（原来 CarpMatchDes 新增 {1} 后，
    /// 只传 1 个参数的调用会直接崩），出错就返回原模板。
    /// </summary>
    public static string FormatMatchText(string template, params object[] args)
    {
        if (string.IsNullOrEmpty(template)) return string.Empty;
        if (args == null || args.Length == 0) return template;

        try
        {
            return string.Format(template, args);
        }
        catch (FormatException)
        {
            Debug.LogWarning($"[Fish] 文案占位符与参数不匹配，原样输出：{template}");
            return template;
        }
    }

    /// <summary>
    /// 结算**标题**（MatchSuccess.titleText 用，只回标题，不含名次与鼓励文案）：
    ///   晋级            → KoiTurn.upTitle 优先（前三 UpTitle1「恭喜晋级」，第 4 轮 UpTitle2「挑战成功」）；
    ///   晋级但没配 upTitle → 回退 "UpTitle"+（HasNextRound?1:2）；
    ///   未晋级（有名次）  → KoiTurn.downTitle 优先，回退 "DownTitle"+round。
    /// </summary>
    public string GetSettleTitle(bool qualified)
    {
        int round = Mathf.Clamp(GameDataManager.Instance.FishUserSave.curround, 1, RoundCount);
        FishTurnItem t = GetTurnItem(round);

        if (qualified)
        {
            string upTitleKey = (t != null && !string.IsNullOrEmpty(t.upTitle)) ? t.upTitle : GetUpTitleKey();
            return GetMatchText(upTitleKey);
        }

        string downTitleKey = (t != null && !string.IsNullOrEmpty(t.downTitle)) ? t.downTitle : "DownTitle" + round;
        return GetMatchText(downTitleKey);
    }

    /// <summary>
    /// 结算**鼓励文案**（MatchSuccess.wordtips 用，不再拼标题——标题已在 titleText）：
    ///   晋级且还有下一轮 → KoiTurn.upText（前三 UpText1~3）；
    ///   晋级且第 4 轮夺冠 → CompleteChallenge「晋级完成4轮挑战」；
    ///   未晋级          → KoiTurn.downText / 回退 DownText{round}（含「你获得了第 {0} 名」）。
    /// </summary>
    public string GetSettleEncourageText(bool qualified, int rank)
    {
        int round = Mathf.Clamp(GameDataManager.Instance.FishUserSave.curround, 1, RoundCount);
        FishTurnItem t = GetTurnItem(round);

        if (qualified)
        {
            if (HasNextRound())
            {
                // 优先 KoiTurn.UpText（前三轮 UpText1~3），空则回退 MatchLanguage 的 UpText{round}。
                // ★ 2026-12-14 排查：先前按「Down 前缀」拦 key 属于误伤 —— KoiTurn 表里 UpText 列填的是
                //   DownTitle1/2/3（key 命名混乱，但内容「旗开得胜・破浪在即」等本就是给晋级者看的），
                //   一拦就让前三轮晋级的 wordtips 直接为空、整条 tipsbg 被隐藏，表现成「没有鼓励文案」。
                //   现已把该列改成 UpText1~4 并在 MatchLanguage 补齐对应文案，这里不再按前缀过滤。
                string upTextKey = (t != null && !string.IsNullOrEmpty(t.upText)) ? t.upText : "UpText" + round;
                string upText = GetMatchText(upTextKey);
                if (string.IsNullOrEmpty(upText) || upText == upTextKey)
                {
                    // GetMatchString 查不到 key 时会原样返回 key 名，这里再回退一次按轮次的 key
                    string fallbackKey = "UpText" + round;
                    if (fallbackKey != upTextKey)
                        upText = GetMatchText(fallbackKey);

                    if (string.IsNullOrEmpty(upText) || upText == fallbackKey)
                    {
                        Debug.LogWarning("[Fish] 第 " + round + " 轮晋级鼓励文案缺失：请检查 KoiTurn.UpText 与 MatchLanguage.UpText" + round);
                        return string.Empty;
                    }
                }
                return upText;
            }
            return GetMatchText("CompleteChallenge");
        }

        string downTextKey = (t != null && !string.IsNullOrEmpty(t.downText)) ? t.downText : "DownText" + round;
        return FormatMatchText(GetMatchText(downTextKey), rank);
    }

    /// <summary>
    /// 结算整串文案（标题 + 换行 + 鼓励文案），保留给需要一次性显示的调用方。
    /// ★ MatchSuccess 现在分开取：<see cref="GetSettleTitle"/> → titleText，
    ///   <see cref="GetSettleEncourageText"/> → wordtips。
    /// </summary>
    public string GetSettleText(bool qualified, int rank)
    {
        string title = GetSettleTitle(qualified);
        string encourage = GetSettleEncourageText(qualified, rank);
        return string.IsNullOrEmpty(encourage) ? title : title + "\n" + encourage;
    }

    /// <summary>晋级标题兜底 key（表无 upText/upTitle 时用）：前 3 阶段「恭喜晋级」，第 4 阶段「挑战成功」</summary>
    private string GetUpTitleKey()
    {
        return HasNextRound() ? "UpTitle1" : "UpTitle2";
    }

    /// <summary>
    /// 未完成比赛（名次 0，没跑到终点）的文案（CompetitionFail 用）：
    ///   KoiTurn.failTitle「错失机遇！」+ failText（按轮次安慰文案，第 4 轮「下次活动见」）。
    /// ★ 失败页现在只用 <see cref="GetFailEncourageText"/>（标题由 titleImage 图片承担），
    ///   本方法保留给可能还需要"标题+文案"整串的调用方。
    /// </summary>
    public string GetFailText(int rank)
    {
        int round = Mathf.Clamp(GameDataManager.Instance.FishUserSave.curround, 1, RoundCount);
        FishTurnItem t = GetTurnItem(round);
        string failTitleKey = (t != null && !string.IsNullOrEmpty(t.failTitle)) ? t.failTitle : "FailTitle1";
        return GetMatchText(failTitleKey) + "\n" + GetFailEncourageText();
    }

    /// <summary>
    /// 未完成比赛的**鼓励文案**（只取 KoiTurn.failText / 回退 FailText{round}）。
    /// ★ 失败页 titleImage 已经是带特殊样式的「错失机遇！」出图，wordtips 再拼 failTitle 会重复一遍，
    ///   所以这里只返回鼓励文案。
    /// </summary>
    public string GetFailEncourageText()
    {
        int round = Mathf.Clamp(GameDataManager.Instance?.FishUserSave != null ? GameDataManager.Instance.FishUserSave.curround : 1, 1, RoundCount);
        FishTurnItem t = GetTurnItem(round);
        string failTextKey = (t != null && !string.IsNullOrEmpty(t.failText)) ? t.failText : "FailText" + round;
        return GetMatchText(failTextKey);
    }

    /// <summary>兼容旧调用：按胜负取结算文案 key（优先 KoiTurn，回退 MatchLanguage 约定）</summary>
    public string GetRoundTextKey(bool win)
    {
        int round = Mathf.Clamp(GameDataManager.Instance?.FishUserSave != null ? GameDataManager.Instance.FishUserSave.curround : 1, 1, RoundCount);
        FishTurnItem t = GetTurnItem(round);
        if (win)
            return (t != null && !string.IsNullOrEmpty(t.upTitle)) ? t.upTitle : GetUpTitleKey();
        return (t != null && !string.IsNullOrEmpty(t.failTitle)) ? t.failTitle : "FailTitle1";
    }

    /// <summary>
    /// 本轮「鼓励莲花分」列（MatchConfig.encourageZen）。
    /// ★ 2026-12-09 新表已删除该列 → 现在恒为 0；未跑完名次的安慰莲花分改由
    ///   <see cref="GetFailCompensationZen"/> 从各名次奖励格里取。
    ///   这里保留旧语义：只有表里显式配了 encourageZen 才返回（MatchSuccess 追加奖励用）。
    /// </summary>
    public int GetEncourageZen()
    {
        var save = GameDataManager.Instance?.FishUserSave;
        if (save == null) return 0;
        FishAwardItem item = fishAwardItems?.FirstOrDefault(x => x.roundid == save.curround);
        return item != null ? Mathf.Max(0, item.encourageZen) : 0;
    }

    /// <summary>
    /// 未跑完名次（rank = 0，走 CompetitionFail）的安慰莲花分。
    /// ★ 新表把莲花分并进了各名次奖励格（4/5 名那一列只有莲花分，`12;数量`，type 12 = ZenScore），
    ///   所以未完成名次按「本轮最低档」发放：优先取 reward04，缺列时逐级退到 3/2/1 名。
    ///   若策划后续重新加回 encourageZen 列，则以该列为准（便于单独调未完成补偿）。
    /// </summary>
    public int GetFailCompensationZen()
    {
        var save = GameDataManager.Instance?.FishUserSave;
        if (save == null) return 0;

        FishAwardItem item = fishAwardItems?.FirstOrDefault(x => x.roundid == save.curround);
        if (item == null)
        {
            Debug.LogWarning($"[Fish] 未找到轮次 {save.curround} 的奖励配置，未完成名次无安慰莲花分");
            return 0;
        }

        if (item.encourageZen > 0) return item.encourageZen;

        int zen = GetZenAmount(item.rewardFour);
        if (zen <= 0) zen = GetZenAmount(item.rewardThree);
        if (zen <= 0) zen = GetZenAmount(item.rewardTwo);
        if (zen <= 0) zen = GetZenAmount(item.rewardOne);
        return zen;
    }

    /// <summary>从一份奖励配置里取出莲花分总量（type 12 = ZenScore），没有则返回 0</summary>
    public static int GetZenAmount(List<List<int>> award)
    {
        if (award == null || award.Count == 0) return 0;

        int total = 0;
        foreach (var cell in award)
        {
            if (cell == null || cell.Count < 2) continue;
            if (cell[0] == (int)LimitRewordType.ZenScore) total += cell[1];
        }
        return total;
    }
    
    private void Shuffle<T>(IList<T> list)
    {
        lock (_syncLock)
        {
            int n = list.Count;
            while (n > 1)
            {
                n--;
                int k = _rng.Next(n + 1);
                T value = list[k];
                list[k] = list[n];
                list[n] = value;
            }
        }
    }
    
    #endregion

    #region 数据解析

    /// <summary>
    /// 解析 AI 配置表 MatchRobatTable.csv。
    /// ★ 2026-12-09 新表结构（策划已更新）：
    ///     中文表头：机器人ID,轮次,能力系数,每轮机器人不通关的数量上限,晋级人数
    ///     字段名  ：id,round,Ability,LaxityNumber,UpNumber
    ///   **新表已没有「词量」列** → 目标词量改由 <see cref="GetRoundTargetWordCount"/> 按轮次给出（30/50/100/150）。
    ///   这里改成**按字段名定位列**，新表/旧表（id,round,timeFactor,wordCount,minTimer）都能读，
    ///   不会再因为「列数够了但顺序变了」把 laxityNumber 读成 wordCount（旧实现把列数当 schema 版本，
    ///   新表只有 5 列却因尾部逗号凑够 12 个字段，导致目标词量被读成 1、晋级人数读成 0）。
    /// </summary>
    private void ParseFishaiItems(string data)
    {
        var lines = data.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2)
        {
            Debug.LogError("[Fish] MatchRobatTable 为空或缺少表头");
            return;
        }

        // 第 1 行中文表头，第 2 行字段名（英文）
        string[] header = SplitCsvLine(lines[1]);

        int idxId = FindColumn(header, "id");
        int idxRound = FindColumn(header, "round");
        int idxAbility = FindColumn(header, "ability");
        int idxWordCount = FindColumn(header, "wordcount");
        int idxLaxity = FindColumn(header, "laxitynumber");
        int idxUpNumber = FindColumn(header, "upnumber");
        int idxTimeFactor = FindColumn(header, "timefactor");
        int idxMinTimer = FindColumn(header, "mintimer");

        bool headerOk = idxId >= 0 && idxRound >= 0;
        if (!headerOk)
        {
            // 表头认不出来时退回旧的位置约定（id,round,timeFactor,wordCount,minTimer）
            Debug.LogWarning("[Fish] MatchRobatTable 表头无法识别，按旧列序解析");
            idxId = 0;
            idxRound = 1;
            idxTimeFactor = 2;
            idxWordCount = 3;
            idxMinTimer = 4;
        }

        bool newSchema = idxAbility >= 0 || idxLaxity >= 0 || idxUpNumber >= 0;

        for (int i = 2; i < lines.Length; i++)
        {
            string[] fields = SplitCsvLine(lines[i]);
            if (fields.Length <= idxId || fields.Length <= idxRound) continue;

            if (!int.TryParse(GetField(fields, idxId), out int id)) continue;
            if (!int.TryParse(GetField(fields, idxRound), out int round)) continue;

            var item = new FishaiInfoItem { id = id, round = round };

            if (newSchema)
            {
                // 新表：ability / laxityNumber / upNumber，词量按轮次常量给（表里已无该列）
                item.ability = ParseFloat(GetField(fields, idxAbility));
                item.laxityNumber = ParseInt(GetField(fields, idxLaxity));
                item.upNumber = ParseInt(GetField(fields, idxUpNumber));
                item.wordCount = ParseInt(GetField(fields, idxWordCount)); // 表里没有该列 → 0，走按轮常量
            }
            else
            {
                // 旧表：timeFactor 越小 AI 越强 → 能力系数取倒数；词量按列读
                item.timeFactor = ParseFloat(GetField(fields, idxTimeFactor));
                item.minTimer = ParseFloat(GetField(fields, idxMinTimer));
                item.wordCount = ParseInt(GetField(fields, idxWordCount));
                item.ability = item.timeFactor > 0f ? 1f / item.timeFactor : 0.5f;
            }

            _fishaiInfoItems.Add(item);
        }

        // 配置自检
        foreach (int round in _fishaiInfoItems.Select(x => x.round).Distinct().OrderBy(x => x))
        {
            var list = _fishaiInfoItems.Where(x => x.round == round).ToList();
            if (list.Count != 4)
                Debug.LogWarning($"[Fish] 第 {round} 轮配置了 {list.Count} 个机器人（预期 4 个）");
            if (list.Any(x => x.laxityNumber != list[0].laxityNumber))
                Debug.LogWarning($"[Fish] 第 {round} 轮各机器人 laxityNumber 不一致，已按 {list[0].laxityNumber} 处理");
            if (list.Any(x => x.upNumber != list[0].upNumber))
                Debug.LogWarning($"[Fish] 第 {round} 轮各机器人 upNumber 不一致，已按 {list[0].upNumber} 处理");
            if (list.Any(x => x.wordCount > 0 && x.wordCount != list[0].wordCount))
                Debug.LogWarning($"[Fish] 第 {round} 轮各机器人目标词量不一致，已按 {list[0].wordCount} 处理");
        }

        // 一次性打印解析结果，方便真机日志核对配置（目标词量/晋级人数/不通关上限）
        foreach (int round in _fishaiInfoItems.Select(x => x.round).Distinct().OrderBy(x => x))
        {
            var list = _fishaiInfoItems.Where(x => x.round == round).ToList();
            if (list.Count == 0) continue;
            Debug.Log($"[Fish] 轮次{round}: 目标词量={GetRoundTargetWordCount(round)}, 晋级人数={list[0].upNumber}, " +
                      $"不通关上限={list[0].laxityNumber}, 能力系数=[{string.Join(",", list.Select(x => x.ability))}]");
        }
    }

    /// <summary>
    /// 解析竞速轮次配置表 KoiTurn.csv。
    /// 列：Turn,wordCount,LaxityNumber,UpNumber,KoiTitle,UpTitle,UpText,DownTitle,DownText,FailTitle,FailText
    /// ★ 该表中文表头含换行（如 "晋级结算标题\n（前三）"），按行 split 会被拆散，
    ///   所以不假设固定行号，而是遍历找到「字段名行」（首列=Turn 且含 wordCount），再往后读数据行。
    /// </summary>
    private void ParseFishTurnItems(string data)
    {
        _fishTurnItems.Clear();
        if (string.IsNullOrEmpty(data)) return;

        var lines = data.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2)
        {
            Debug.LogError("[Fish] KoiTurn 为空或缺少表头");
            return;
        }

        // 找字段名行（英文表头）：首列 Turn 且含 wordCount 列
        string[] header = null;
        int headerIndex = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            string[] h = SplitCsvLine(lines[i]);
            if (FindColumn(h, "turn") >= 0 && FindColumn(h, "wordcount") >= 0)
            {
                header = h;
                headerIndex = i;
                break;
            }
        }
        if (header == null)
        {
            Debug.LogWarning("[Fish] KoiTurn 表头无法识别，轮次配置回退到 MatchRobatTable/代码默认");
            return;
        }

        int idxTurn = FindColumn(header, "turn");
        int idxWord = FindColumn(header, "wordcount");
        int idxLaxity = FindColumn(header, "laxitynumber");
        int idxUp = FindColumn(header, "upnumber");
        int idxKoiTitle = FindColumn(header, "koititle");
        int idxUpTitle = FindColumn(header, "uptitle");
        int idxUpText = FindColumn(header, "uptext");
        int idxDownTitle = FindColumn(header, "downtitle");
        int idxDownText = FindColumn(header, "downtext");
        int idxFailTitle = FindColumn(header, "failtitle");
        int idxFailText = FindColumn(header, "failtext");

        for (int i = headerIndex + 1; i < lines.Length; i++)
        {
            string[] fields = SplitCsvLine(lines[i]);
            if (fields.Length <= idxTurn) continue;
            if (!int.TryParse(GetField(fields, idxTurn), out int turn)) continue;
            if (turn < 1 || turn > RoundCount) continue;

            _fishTurnItems.Add(new FishTurnItem
            {
                turn = turn,
                wordCount = ParseInt(GetField(fields, idxWord)),
                laxityNumber = ParseInt(GetField(fields, idxLaxity)),
                upNumber = ParseInt(GetField(fields, idxUp)),
                koiTitle = GetField(fields, idxKoiTitle),
                upTitle = GetField(fields, idxUpTitle),
                upText = GetField(fields, idxUpText),
                downTitle = GetField(fields, idxDownTitle),
                downText = GetField(fields, idxDownText),
                failTitle = GetField(fields, idxFailTitle),
                failText = GetField(fields, idxFailText),
            });
        }

        foreach (var t in _fishTurnItems.OrderBy(x => x.turn))
            Debug.Log($"[Fish] KoiTurn 轮次{t.turn}: 词量={t.wordCount}, 不通关上限={t.laxityNumber}, 晋级={t.upNumber}, " +
                      $"标题={t.koiTitle}, 晋级标题={t.upTitle}, 晋级鼓励={t.upText}, 未晋级={t.downTitle}/{t.downText}, 失败={t.failTitle}/{t.failText}");
    }

    /// <summary>取指定轮次的 KoiTurn 配置；表未加载返回 null（调用方回退旧逻辑）</summary>
    private FishTurnItem GetTurnItem(int round)
    {
        return _fishTurnItems?.FirstOrDefault(x => x.turn == round);
    }

    /// <summary>
    /// 解析奖励配置表 MatchConfig.csv。
    /// ★ 2026-12-09 新表结构：奖励ID,第一名奖励,第二名奖励,第三名奖励,第四名、第五名
    ///     字段名：rewardId,reward01,reward02,reward03,reward04（**第四、第五名共用 reward04 一列**）
    ///   改成按字段名定位列，并兼容旧表的 encourageZen / winText / loseText 附加列。
    /// </summary>
    private void ParseFishAwardItems(string data)
    {
        string[] lines = data.Split(new[] { '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 3)
        {
            Debug.LogError("[Fish] MatchConfig 为空或行数不足");
            return;
        }

        string[] header = SplitCsvLine(lines[1]);
        int idxRewardId = FindColumn(header, "rewardid", 0);
        int idxReward1 = FindColumn(header, "reward01", 1);
        int idxReward2 = FindColumn(header, "reward02", 2);
        int idxReward3 = FindColumn(header, "reward03", 3);
        int idxReward4 = FindColumn(header, "reward04", 4);
        int idxReward5 = FindColumn(header, "reward05");          // 新表没有，返回 -1
        int idxEncourage = FindColumn(header, "encouragezen");
        int idxWinText = FindColumn(header, "wintext");
        int idxLoseText = FindColumn(header, "losetext");

        for (int i = 2; i < lines.Length; i++)
        {
            string[] fields = SplitCsvLine(lines[i]);
            if (fields.Length <= idxRewardId)
            {
                Debug.LogWarning($"[Fish] MatchConfig 第 {i + 1} 行字段不足，已跳过");
                continue;
            }

            if (!int.TryParse(GetField(fields, idxRewardId), out int id))
            {
                Debug.LogWarning($"[Fish] MatchConfig 第 {i + 1} 行奖励ID非法('{GetField(fields, idxRewardId)}')，已跳过");
                continue;
            }

            var award = new FishAwardItem
            {
                roundid = id,
                rewardOne = ParseAwardCell(fields, idxReward1),
                rewardTwo = ParseAwardCell(fields, idxReward2),
                rewardThree = ParseAwardCell(fields, idxReward3),
                rewardFour = ParseAwardCell(fields, idxReward4),
                // 4、5 名共用一列时留 null，由 GetAwardItems 回退到 rewardFour
                rewardFive = idxReward5 >= 0 ? ParseAwardCell(fields, idxReward5) : null,
            };

            if (idxEncourage >= 0) award.encourageZen = ParseInt(GetField(fields, idxEncourage));
            if (idxWinText >= 0) award.winTextKey = GetField(fields, idxWinText);
            if (idxLoseText >= 0) award.loseTextKey = GetField(fields, idxLoseText);

            fishAwardItems.Add(award);
        }

        // 一次性打印解析结果，方便核对新奖励表（尤其 4、5 名共用 reward04 一列）
        foreach (var a in fishAwardItems)
        {
            Debug.Log($"[Fish] 奖励轮次{a.roundid}: 1名={DescribeAward(a.rewardOne)}, 2名={DescribeAward(a.rewardTwo)}, " +
                      $"3名={DescribeAward(a.rewardThree)}, 4/5名={DescribeAward(a.rewardFour)}" +
                      $"（4/5名莲花分={GetZenAmount(a.rewardFour)}，未完成补偿莲花分={Mathf.Max(0, a.encourageZen)})");
        }
    }

    /// <summary>把奖励列表打成 "类型:数量|类型:数量" 便于日志核对</summary>
    private static string DescribeAward(List<List<int>> award)
    {
        if (award == null || award.Count == 0) return "无";
        return string.Join("|", award.Select(x => x.Count >= 2 ? $"{x[0]}:{x[1]}" : string.Join(";", x)));
    }

    /// <summary>按字段名（不区分大小写、忽略空格下划线）找列号；找不到返回 fallback</summary>
    private static int FindColumn(string[] header, string name, int fallback = -1)
    {
        if (header == null) return fallback;

        for (int i = 0; i < header.Length; i++)
        {
            if (NormalizeHeader(header[i]) == NormalizeHeader(name))
                return i;
        }
        return fallback;
    }

    private static string NormalizeHeader(string s)
    {
        if (string.IsNullOrEmpty(s)) return string.Empty;
        return s.Trim().Trim('"').Replace(" ", "").Replace("_", "").ToLowerInvariant();
    }

    private static string GetField(string[] fields, int index)
    {
        if (fields == null || index < 0 || index >= fields.Length) return string.Empty;
        return fields[index]?.Trim().Trim('"') ?? string.Empty;
    }

    private static int ParseInt(string s)
    {
        return int.TryParse(s, out int v) ? v : 0;
    }

    private static float ParseFloat(string s)
    {
        return float.TryParse(s, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : 0f;
    }

    /// <summary>切一行 CSV（支持引号包裹的字段，多语言/文案列常用）</summary>
    private static string[] SplitCsvLine(string line)
    {
        if (string.IsNullOrEmpty(line)) return new string[0];

        var result = new List<string>();
        var sb = new System.Text.StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else inQuotes = !inQuotes;
            }
            else if (c == ',' && !inQuotes)
            {
                result.Add(sb.ToString());
                sb.Length = 0;
            }
            else
            {
                sb.Append(c);
            }
        }
        result.Add(sb.ToString());
        return result.ToArray();
    }

    /// <summary>
    /// 竞速奖励表 MatchConfig 认可的「商品种类」id（策划给的口径）：
    ///   0 金币 / 1 蝴蝶 / 2 提示道具 / 3 火箭道具 / 4 5min双倍 / 5 15min双倍
    ///   11 蝶蛹 / 12 禅意值 / 13 金箔 / 14 红心 / 15 闹钟（复活）
    /// ★ 与游戏内枚举 <see cref="LimitRewordType"/> 的差异只有 15：
    ///   表里 15 = 闹钟（复活），枚举里 15 = HeadIcon、复活是 ReStartTool(8)。
    ///   映射在发放层做（<c>MatchSuccess.ToGameRewardType</c>），解析层只负责识别种类。
    /// </summary>
    private static readonly HashSet<int> TableRewardTypes = new HashSet<int>
    {
        0, 1, 2, 3, 4, 5, 11, 12, 13, 14, 15
    };

    /// <summary>
    /// 把一格里的一个「数字;数字」组统一成 [种类, 数量] 输出。
    /// ★ 竞速奖励表的权威口径是<b>「商品种类;数量」</b>，多组用 # 隔开：
    ///   `15;1#12;200` = 闹钟(种类 15)×1 + 禅意值(种类 12)×200。
    /// ★ 容错：历史表里禅意分曾被写成反序 `200;12`（数量在前）。
    ///   判据：第一个数字不是合法商品种类、第二个是 → 认为写反了，自动翻回来并打 Warning，
    ///   避免整格因「种类 200」非法在发放时被静默丢弃（12/9 起竞速莲花分一分没发就是这个原因）。
    /// </summary>
    private static void NormalizeAwardPair(List<int> numbers)
    {
        if (numbers.Count < 2) return;

        int type = numbers[0];
        int count = numbers[1];

        if (!TableRewardTypes.Contains(type) && TableRewardTypes.Contains(count))
        {
            Debug.LogWarning($"[Fish] 奖励格疑似写成「数量;种类」：{type};{count}，" +
                             $"已按 种类{count}×{type} 解析（正确写法应为 {count};{type}）");
            type = numbers[1];
            count = numbers[0];
        }
        else if (!TableRewardTypes.Contains(type))
        {
            Debug.LogWarning($"[Fish] 奖励格种类非法：{type};{count}（合法种类 0~5、11~15），该组将无法发放");
        }

        numbers.Clear();
        numbers.Add(type);
        numbers.Add(count);
    }

    /// <summary>
    /// 解析一格奖励配置，格式 "15;1#12;200" → [[15,1],[12,200]]（统一输出 种类;数量）。
    /// 列不存在或为空时返回 null（区别于"有列但解析为空"）。
    /// </summary>
    private static List<List<int>> ParseAwardCell(string[] fields, int index)
    {
        if (fields == null || index < 0 || index >= fields.Length) return null;

        string cell = fields[index]?.Trim();
        if (string.IsNullOrEmpty(cell)) return null;

        var content = new List<List<int>>();
        foreach (string group in cell.Split('#'))
        {
            var numbers = new List<int>();
            foreach (string temp in group.Split(';'))
            {
                if (int.TryParse(temp, out int number))
                    numbers.Add(number);
            }

            NormalizeAwardPair(numbers);

            if (numbers.Count > 0)
                content.Add(numbers);
        }

        return content.Count > 0 ? content : null;
    }

    public void Dispose()
    {
        //_updateTimer?.Dispose();
        GC.SuppressFinalize(this);
    }
    #endregion
}