using System;
using System.Collections;
using System.Collections.Generic;
using Middleware;
using UnityEngine;

public enum LevelType
{
    BlockWord=1,//词语消除
    ChessWord=2,//拼字游戏
    HexWord=3,//六边形游戏
}

public enum HexType
{
    PingHexagon=0,//平顶六边形
    JianHexagon=1,//尖顶六边形
}

/// <summary>
/// 词语数据类 - 存储当前选中的词语信息
/// </summary>
public class PuzzleData
{
    public int PageIndex;                     // 当前页码索引
    public string CurPuzzle = null;             // 当前选中的词语
    public bool IsVocabularyPuzzle = false;     // 是否来自词库的词语
}

/// <summary>
/// 关卡管理系统（非MonoBehaviour单例）
/// 功能：
/// 1. 管理所有关卡数据加载与切换
/// 2. 处理关卡进度保存
/// 3. 协调关卡完成流程
/// </summary>
public class StageHexController
{
    #region 单例实现
    private static readonly StageHexController _instance = new StageHexController();
    
    public static StageHexController Instance => _instance;
    
    private StageHexController() 
    {
        // 私有构造函数防止外部实例化
        //LoadPackInfos();
    }
    #endregion

    #region 数据配置
    // 多语言关卡配置
    private PackInfo PackInfo_Stage;      // 关卡配置  

    // 游戏配置参数
    public float ActiveTileSize { get; set; }  // 字块显示尺寸

    /// <summary>
    /// 「最后一个词连词成功」那一刻定格的关卡时长（秒），-1 表示本局还没定格。
    /// level_completed 已前移到通关瞬间上报，结算流程复用这个值，保证两处口径一致。
    /// </summary>
    public float FinishedStageSeconds { get; private set; } = -1f;

    // 本局是否已经上报过 level_completed，防止重复触发发出两条通关事件
    private bool _stageCompletedReported;

    /// <summary>
    /// 本关主动使用的道具数量（埋点 level_completed.props_used）：灯泡 + 火箭，蝴蝶不算。新开一局时清零。
    /// </summary>
    public int LevelPropsUsed { get; private set; } = 0;
    /// <summary>本关复活次数（六边形玩法无复活入口，恒为 0；保留字段与拼字口径一致）。</summary>
    public int LevelRetryUsed { get; private set; } = 0;

    /// <summary>记录本关一次主动道具使用（埋点 props_used 用），调用点：六边形 UseTips / UseAutoTips。</summary>
    public void RecordLevelPropUsed(bool isRevive = false)
    {
        if (isRevive)
        {
            if (LevelRetryUsed >= 1) return;
            LevelRetryUsed = 1;
        }
        LevelPropsUsed++;
    }
    #endregion

    #region 运行时数据
    public StageInfo CurStageInfo { get; private set; } // 当前关卡配置数据
    public StageProgressData CurStageData { get; private set; } // 当前关卡进度数据   
    public BoardGame BoardData { get; set; } = new BoardGame(); // 棋盘数据
    
    public PuzzleData PuzzleData=new PuzzleData();

    // 状态标记
    public bool IsEnterPuzzle { get; set; }       // 是否从目标词进入熟语
    public bool IsEnterVocabulary { get; set; } // 是否进入关卡内熟语
    public bool IsGMEnterStage { get; set; }    // 是否通过GM工具进入关卡
    public bool IsFirstEnterStage { get; set; } // 是否首次进入当前关卡

    /// <summary>
    /// 竞速答词速度采样专用：本关是否为「全新开局」（非带进度续玩）。
    /// 只有全新开局且完整通关的一局才计入 V'；带进度续玩的一局时长不完整，不计入。
    /// ★ 在进关瞬间定格（curIsEnter=false 表示新开一局），结算时 Read。2026-12-15 补充需求。
    /// </summary>
    public bool IsFreshBoardForFishSpeed { get; private set; } = true;

    // 引用组件（通过方法注入）
    public PuzzleTile UpPuzzleGrid { get; set; }    // 字块矩阵中最上方字块
    private int _limitPuzzleCount = 0;            // 限时活动连词计数
    public int PuzzleComboCount = 0;            // 连击次数
    public int PuzzleZenCount = 0;            // 连击次数
    
    public float lastActivityTime;
    
    public string tipPuzzle = "";
    
    public LevelModes CurLevelMode;
    
    #endregion

    #region 属性封装
    /// <summary>
    /// 获取当前语言对应的关卡配置
    /// </summary>
    public PackInfo PackInfos
    {
        get
        {
            return PackInfo_Stage;
           
        }
    }

    /// <summary>
    /// 当前关卡编号（代理保存系统的当前关卡）
    /// </summary>
    public int CurrentStage
    {
        get => GameDataManager.Instance.UserData.CurrentHexStage;
        private set => GameDataManager.Instance.UserData.CurrentHexStage = value;
    }
    #endregion

    #region 初始化方法
    /// <summary>
    /// 加载当前语言的关卡配置
    /// </summary>
    public void LoadPackInfos()
    {
        //string languageCode = GameDataManager.Instance.UserData.LanguageCode;
        
        // if (languageCode == "ChineseSimplified" && PackInfo_Stage == null)
        // {
            PackInfo_Stage = LoadPackInfoAsset("CS_Content");
        // }
        // else if (languageCode == "ChineseTraditional" && PackInfo_Stage == null)
        // {
        //     PackInfo_Stage = LoadPackInfoAsset("CT_Content");
        // }
        // else if (PackInfo_Stage == null)
        // {
        //     PackInfo_Stage = LoadPackInfoAsset("JP_Content");
        // }
    }

    /// <summary>
    /// 从AssetBundle加载关卡配置
    /// </summary>
    private PackInfo LoadPackInfoAsset(string assetName)
    {
        return AdvancedBundleLoader.SharedInstance.LoadScriptableObject(
            "objects", 
            assetName
        ) as PackInfo;
    }
    #endregion

    #region 关卡管理
    /// <summary>
    /// 设置当前关卡数据
    /// </summary>
    /// <param name="StageIndex">关卡编号</param>
    public void SetStageData(int StageIndex)
    {
        // ★ 每关开始：解锁推荐位 + 按关卡刷新提示/复活视频次数（换关才清零，同关重进保留）
        if (ShopManager.shopManager != null)
        {
            ShopManager.shopManager.UnlockAllSlots();
            ShopManager.shopManager.SyncToolVideoLevel(StageIndex, false);
            // ★ 新人礼全局唯一：进关就决出本关归属槽（灯泡＞复活＞火箭），避免三个槽各出一个
            ShopManager.shopManager.ResetNewcomerGiftForNewLevel(StageIndex);
        }

        // ★ 新一局开始：清掉复活弹窗「本关已购礼包」记录（bug31：退出关卡重进同一关时，
        //   关卡号没变，静态记录会一直生效，导致推荐位被过滤空、时间耗尽后没有内购展示）
        FailGameScreen.ResetPurchasedPackTracking();

        // 先封存上一段计时窗口，避免上一段时间被静默丢弃
        GameDataManager.Instance.UserData.SealStageTime();

        // 初始化关卡配置
        //IsFirstEnterStage = GetIsFirstEnterStage();
        
        CurStageInfo = CreateStageInfo(StageIndex);
        CurStageData = GameDataManager.Instance.RetrieveLevelProgress(CurStageInfo);

        // 重置关卡状态
        ResetStageState(StageIndex);
        
        AnalyticMgr.SetCommonProperties();
        FinishedStageSeconds = -1f; // 新的一次进关，清掉上一局定格的通关时长
        _stageCompletedReported = false;

        // ★ 竞速速度采样（2026-12-15）：进关瞬间定格「是否全新开局」，
        //   curIsEnter=false=全新开局、true=带进度续局；结算时据此拦截不完整时长。
        IsFreshBoardForFishSpeed = !GameDataManager.Instance.UserData.curIsEnter;

        // ★ 换新关重置竞速宽容系数 Z（2026-12-17 需求）：curIsEnter=false=全新开局才重置，
        //   同关续玩（带进度续局）保留当前 Z 与待扣道具，不被洗掉。
        FishInfoController.Instance?.ResetToleranceOnNewLevel(IsFreshBoardForFishSpeed);

        // 首次进入关卡的特殊处理
        if (!GameDataManager.Instance.UserData.curIsEnter)
        {
            IsFirstEnterStage = true;
            GameDataManager.Instance.UserData.GetWordVocabulary().LevelWords.Clear();
            PuzzleComboCount = 0;
            PuzzleZenCount = 0;
            // 新开一局：累计清零并开窗（同一关被重复进关时不会清零，见 UserData.BeginStageTime）
            GameDataManager.Instance.UserData.BeginStageTime(StageIndex);
            // 可在此处添加分析事件...
            float energy = GameDataManager.Instance.ChessDynamicHardSave.EnergyValue;
            AnalyticMgr.LevelStart(energy);
            GameDataManager.Instance.UserData.curIsEnter = true;
            GameDataManager.Instance.UserData.ClearPuzzleVocabulary();
        }
        else
        {
            // 续局：保留已累计时长，重新开窗
            GameDataManager.Instance.UserData.ReopenStageTime();
            float energy = GameDataManager.Instance.ChessDynamicHardSave.EnergyValue;
            AnalyticMgr.LevelStart(energy, true);
        }
        
        CheckRateUsConditions(StageIndex);

        // ★ 自动过关倍速按关卡分档（第 1、2 关 5 倍速，其余 2 倍速）：
        //   结算页自动跳关不会重置 timeScale，换关后必须重算一次，
        //   否则在第 1 关打开的 5 倍速会一路带到后续所有关卡。
        if (GameCoreManager.Instance != null && GameCoreManager.Instance.IsTrueAuto && Game.self != null)
        {
            Game.self.RefreshAutoPassTimeScale();
        }
    }
    
    public bool GetIsFirstEnterStage()
    {
        return GameDataManager.Instance.IsNewLevelEntry(CurrentStage);
    }

    /// <summary>
    /// 创建关卡配置信息
    /// </summary>
    public StageInfo CreateStageInfo(int StageId,bool isAi=false)
    {
        int actualStageId = CalculateActualStageId(StageId);
        var stageInfo = new StageInfo(
            PackInfos.StageFiles[actualStageId - 1],
            actualStageId,
            StageId
        );
        PackInfos.CurrentStageInfo = stageInfo;
        return stageInfo;
    }

    /// <summary>
    /// 计算实际关卡ID（处理循环关卡逻辑）
    /// </summary>
    private int CalculateActualStageId(int StageId)
    {
        // 未超过总关卡数直接返回
        if (StageId <= PackInfos.StageFiles.Count)
            return StageId;

        // 计算循环关卡ID
        int startStage = PackInfos.StageFiles.Count - AppGameSettings.LoopLevelStart;
        int overflow = StageId - startStage;
        return startStage + (overflow % (PackInfos.StageFiles.Count - startStage));
    }

    /// <summary>
    /// 重置关卡状态
    /// </summary>
    private void ResetStageState(int StageIndex)
    {
        EventDispatcher.instance.TriggerUpdateRewardPuzzle(false);
        _limitPuzzleCount = 0;
        LevelPropsUsed = 0;
        LevelRetryUsed = 0;
    }
    #endregion

    #region 关卡流程控制
    /// <summary>
    /// 完成关卡主逻辑
    /// </summary>
    public void CompleteStage(int StageNumber)
    {
        CoroutineRunner.StartCoroutine(CompleteStageRoutine(StageNumber));
    }

    /// <summary>
    /// 关卡完成协程
    /// </summary>
    private IEnumerator CompleteStageRoutine(int StageNumber)
    {
        // 更新进度
        if (StageNumber == CurrentStage)
        {
            GameDataManager.Instance.UserData.UpdateHexStage();
        }
        
        UpdateLimitPuzzleCount();
        
        // 播放效果
        yield return PlayCompletionEffects(StageNumber);

        // 更新任务
        DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedPassLevel, 1);
        
        //提交游戏数据
        GameDataManager.Instance.CommitGameData();
    }

    /// <summary>
    /// 最后一个词连词成功时调用：立刻定格本局时长并上报 level_completed。
    /// 以前这一步在 0.7s 等待 + 结算动画之后，时长被结算流程拉长、玩家中途退出还会丢事件。
    /// </summary>
    public void ReportStageCompletedOnLastWord()
    {
        // 先取值再封存：此刻即"最后一词连词成功"的瞬间
        FinishedStageSeconds = GameDataManager.Instance.UserData.SealAndGetStageSeconds();
        if (_stageCompletedReported) return;
        _stageCompletedReported = true;

        float energy = GameDataManager.Instance.ChessDynamicHardSave.EnergyValue;
        AnalyticMgr.LevelCompleted(FinishedStageSeconds, energy, 0, 0, 0, LevelPropsUsed, LevelRetryUsed);
    }

    /// <summary>
    /// 播放关卡完成效果
    /// </summary>
    private IEnumerator PlayCompletionEffects(int StageNumber)
    {
        //EventDispatcher.instance.TriggerChoicePuzzleSetStatus(false);
        AudioManager.Instance.PlaySoundEffect("PassStage");

        yield return new WaitForSeconds(0.7f);

        // 时长已在「最后一词连词成功」时定格；这里只在异常情况下兜底重新取值
        float duration = FinishedStageSeconds >= 0f
            ? FinishedStageSeconds
            : GameDataManager.Instance.UserData.SealAndGetStageSeconds();
        if (duration <= 0.01f)
        {
            // 不再把 start 兜底成"现在"（那必然产 0），改为交给 LevelCompleted 用词耗时兜底并打标
            Debug.LogError("关卡id:" + StageNumber + " 关卡时长异常(<=0)，将使用本局词耗时兜底");
        }

        // level_completed 已前移到通关瞬间上报，这里不再重复上报
        GameDataManager.Instance.UserData.UpdateLevelUseTimes(StageNumber,(int)duration);
        GameDataManager.Instance.UserData.EndStageTime();
        
        if (StageNumber >= 1)
        {

#if UNITY_OPENHARMONY || UNITY_HUAWEI

            // ★ 结算页礼包弹窗（破冰 / 复购）已经真占屏 → 本页不插屏，也不会把「主动让位」记成一次广告失败埋点。
            //   与 ChessFinishView 的提前判断口径一致（AdRuleManager 内部也会让位，但那里会回调 false → 误记 InsetAdFail）。
            if (ShopManager.shopManager != null && ShopManager.shopManager.IsSettlementGiftBlockingInterstitial)
            {
                Debug.Log("[StageHexController] 结算页礼包弹窗已占位 → 本页跳过插屏");
            }
            else
            {
                // ★ 与拼字结算页同口径：本页插屏期间，到点的灯泡感谢赠礼暂缓到插屏结束后再弹
                AdRuleManager.Instance?.BeginSettlementInterstitialStage();
                AdRuleManager.Instance.TryShowInterstitial((issuccess) =>
                {
                    if (issuccess)
                    {
                        AnalyticMgr.InsetAdSuccess("关卡插屏");
                        GameDataManager.Instance.UserData.totalInsetSeeAds++;
                    }
                    else
                    {
                        AnalyticMgr.InsetAdFail("关卡插屏");
                    }
                    // 与拼字结算页保持一致的失败原因输出（规则拦截 / 没填充 / 展示超时）
                    Debug.Log($"[AdRule] 调用广告插屏 {issuccess}" +
                              (issuccess ? "" : $" | 失败原因：{Middleware.AdsFailReason.GetInterstitialOrFallback()}"));
                    AdRuleManager.Instance?.EndSettlementInterstitialStage();
                });
            }
            
            // // 显示插屏广告
            // Game.self.Ads.ShowInterstitial((bool issuccess) => 
            // {
            //     if (issuccess)
            //     {
            //         AnalyticMgr.InsetAdSuccess("关卡插屏");
            //         GameDataManager.Instance.UserData.totalSeeAds++;
            //     }
            //     else
            //     {
            //         AnalyticMgr.InsetAdFail("关卡插屏");
            //     }
            // });
#endif
        }

        // 更新每日计数
        GameDataManager.Instance.UserData.dayPassStageCount++;

        yield return new WaitForSeconds(0.5f);

        // 播放过关视频
        //EnhancedVideoController.Instance.PlayVideo();

        // UI切换
        SystemManager.Instance.HidePanel(PanelType.HeaderSection);
        SystemManager.Instance.HidePanel(PanelType.HexGamePlayArea);

        yield return new WaitForSeconds(0.8f);

        SystemManager.Instance.ShowPanel(PanelType.HeaderSection);
        SystemManager.Instance.ShowPanel(PanelType.StageFinishView);

        // ★ 结算页礼包弹窗调度：破冰 → 复购（需求 C-STRAT-08/09/12）
        yield return new WaitForSeconds(0.2f);
        if (ShopManager.shopManager != null)
            ShopManager.shopManager.TryShowSettlementGiftPopup(
                AdRuleManager.Instance != null ? AdRuleManager.Instance.InterAdsCount : 0);
    }
    
    /// <summary>
    /// 检查评分弹窗条件
    /// </summary>
    private void CheckRateUsConditions(int StageIndex)
    {
        var userData = GameDataManager.Instance.UserData;

        // 第5关首次触发
        if (StageIndex == 8 && userData.showRateusCount <= 0)
        {
            SystemManager.Instance.ShowPanel(PanelType.RateUsScreen);
            return;
        }

        // 每日通关条件
        if (userData.dayPassStageCount == 5 && 
            userData.showRateusCount < 3 &&
            !string.IsNullOrEmpty(userData.showRateusTime))
        {
            DateTime lastTime = DateTime.Parse(userData.showRateusTime).Date;
            if ((DateTime.Now.Date - lastTime).TotalDays >= 1)
            {
                SystemManager.Instance.ShowPanel(PanelType.RateUsScreen);
            }
        }
    }
    
    #endregion

    #region 游戏逻辑
    
    // 重置无操作计时器
    public void ResetInactivityTimer()
    {
        lastActivityTime = Time.time;
    }
    
    /// <summary>
    /// 添加已找到的词语
    /// </summary>
    public void AddFoundPuzzle(string Puzzle)
    {
        // 初始化集合
        CurStageData.FoundTargetPuzzles ??= new List<string>();

        // 添加词语
        CurStageData.UpdateFoundTargetPuzzle(Puzzle);
        GameDataManager.Instance.UserData.AddStagePuzzle(Puzzle);

        // 限时活动计数
        // if (CurStageInfo.StageNumber >= CurrentStage)
        // {
        //     UpdateLimitPuzzleCount(1);
        // }
    }
    
    /// <summary>
    /// 限时奖励活动中记录连词的数量
    /// </summary>
    public int LimitPuzzlecount { 
        get 
        {
            bool canshow = LimitTimeManager.Instance.LimitTimeCanShow();
            return _limitPuzzleCount * (canshow ? 2 : 1);
        }
        set 
        {
            _limitPuzzleCount = value;
        } 
    }

    /// <summary>
    /// 更新限时活动计数
    /// </summary>
    public void UpdateLimitPuzzleCount(int increment=0)
    {
        _limitPuzzleCount = CurStageInfo.Puzzles.Count;
    }

    /// <summary>
    /// 屏幕坐标转UI本地坐标
    /// </summary>
    public Vector2 ScreenToLocalPosition(Vector2 screenPos, RectTransform parent)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parent,
            screenPos,
            SystemManager.Instance.MainCamera,
            out Vector2 localPos
        );
        return localPos;
    }
    #endregion
}

/// <summary>
/// 协程运行辅助类（替代MonoBehaviour协程支持）
/// </summary>
public static class CoroutineRunner
{
    private class Runner : MonoBehaviour { }
    
    private static Runner _instance;
    
    public static Coroutine StartCoroutine(IEnumerator routine)
    {
        if (_instance == null)
        {
            _instance = new GameObject("CoroutineRunner")
                .AddComponent<Runner>();
            UnityEngine.Object.DontDestroyOnLoad(_instance.gameObject);
        }
        return _instance.StartCoroutine(routine);
    }
}