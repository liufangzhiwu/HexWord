using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FourWordIdiom.LocalGame.GameScripts.Controller;
using Middleware;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// 关卡管理系统（非MonoBehaviour单例）
/// 功能：
/// 1. 管理所有关卡数据加载与切换
/// 2. 处理关卡进度保存
/// 3. 协调关卡完成流程
/// </summary>
public partial class ChessStageController
{
    #region 单例实现

    private static readonly ChessStageController _instance = new ChessStageController();

    public static ChessStageController Instance => _instance;

    public LevelModes CurLevelMode;

    private ChessStageController()
    {
    }

    #endregion

    public bool IsJump { get; set; }

    /// <summary>
    /// 竞速答词速度采样专用：本关是否为「全新棋盘开局」（非带进度续玩）。
    /// 只有全新开局且未跳关的完整通关才计入 V'；带进度续玩 / 视频跳关的一局时长不完整，不计入。
    /// ★ 必须在进关读取进度快照时定格：ResetStageState 会把 CurrStageData.IsFirstEnter 改成 false，
    ///   若结算时才读会永远拿到 false。2026-12-15 补充需求。
    /// </summary>
    public bool IsFreshBoardForFishSpeed { get; private set; } = true;


    #region 运行时数据

    public ChessStageInfo CurrStageInfo { get; private set; } // 当前关卡配置数据
    public ChessStageProgressData CurrStageData { get; private set; } // 当前关卡进度数据
    public PuzzleData PuzzleData = new PuzzleData();
    public bool IsEnterPuzzle { get; set; } //是否从目标词进入
    public bool IsEnterVocabulary { get; set; } // 是否进入关卡内
    public bool IsFirstEnterStage { get; private set; } = true; // 是否首次进入当前关卡

    public int _limitPuzzleCount = 0; // 限时活动连词计数
    public int PuzzleComboCount { get; set; } = 0; // 当前正在维持的连击 连续正确次数
    public int TotalCumulativeCombos { get; set; } = 0; // 累计有效连击总次数
    public int MaxComboCount { get; private set; } = 0; // 本关达到过的最大连续数字

    /// <summary>
    /// 「最后一个词连词成功」那一刻定格的关卡时长（秒）。结算流程与埋点共用这一个值，
    /// -1 表示本局还没定格。放在这里是因为 level_completed 已前移到通关瞬间上报。
    /// </summary>
    public float FinishedStageSeconds { get; private set; } = -1f;

    // 本局是否已经上报过 level_completed：防止 GamePlayOver 被重复触发时发出两条通关事件
    private bool _stageCompletedReported;
    public float LastCorrectWordTimestamp { get; set; } // 记录上一个词找对的绝对时间点
    public int ComboErrorCount { get; set; } = 0; // 连续错误次数
    public int UseTipToolCount { get; set; } = 0; // 使用提示工具次数
    public int UseCompleteCount { get; set; } = 0; // 使用完成工具的字数

    /// <summary>
    /// 本关主动使用的道具数量（埋点 level_completed.props_used）：
    /// 灯泡 + 火箭 + 复活，每次真实使用 +1；复活前后累计在一起，蝴蝶不算。新开一局时清零。
    /// </summary>
    public int LevelPropsUsed { get; private set; } = 0;
    /// <summary>
    /// 本关复活次数（埋点 level_completed.Retry_used）：复活改为不限时后只可能为 0 或 1，异常重入不重复计。
    /// </summary>
    public int LevelRetryUsed { get; private set; } = 0;

    /// <summary>
    /// 记录本关一次主动道具使用（埋点 props_used / Retry_used 用）。
    /// 调用点：灯泡 UseTips、火箭 UseComplete、复活 ReviveGame。
    /// </summary>
    public void RecordLevelPropUsed(bool isRevive)
    {
        if (isRevive)
        {
            if (LevelRetryUsed >= 1) return; // 本关只可能复活 1 次；异常重复调用不重复计数
            LevelRetryUsed = 1;
        }
        LevelPropsUsed++;
    }

    public float ActiveTileSize { get; set; } // 字块显示尺寸

    /// <summary> 皮肤金箔字 </summary>
    public readonly List<ChessView> GoldLeafChessViews = new List<ChessView>();

    public int CurrentTotalScore { get; set; } // 当前获得的总分数
    public int OptimalTotalScore { get; private set; } // 当前关卡的理论最高总分
    public int EarnedPupaThisLevel { get; private set; } = 0; //  专门记录这“这一关”到底获取了几个蝶蛹
    public int TimeBonusScore { get; set; } = 0; // 记录时间兑换的禅意分
    public StimulateRuleConfig CurrentMatchedRule { get; private set; }
    public int CurrentBannerStyle { get; private set; } // 过关横幅选取
    public float LinearZenPercent { get; private set; } // 计算连击百分比
    public float DisplayZenPercent { get; private set; } // 展示用超越百分比（0~99.98）

    /// <summary>
    /// 记录每个 FeedbackID 上次触发的真实游戏时间 (Time.time)
    /// </summary>
    private readonly Dictionary<int, float> _lastPraiseTriggerTimes = new Dictionary<int, float>();
    // 记录本关内被道具（提示/自动完成/蝴蝶）填过字的词组
    private readonly HashSet<string> _toolAssistedPhrases = new HashSet<string>();
    // 👇 记录全局最后一次触发任何鼓励动效的时间
    private float _lastGlobalPraiseTime = -999f;

    // 👇 设定横幅在屏幕上停留的霸体时间 (与 UI 层的 2.0f 保持一致)
    private const float GLOBAL_PRAISE_COOLDOWN = 2.0f;

    private List<PraiseContext> _praiseQueue = new List<PraiseContext>();

    // 🌟 新增：标记当前关卡是否是被跳过的
    public bool IsCurrentStageSkipped { get; set; } = false;

    public List<string> CurrentLevelFourCharWords { get; private set; } = new List<string>();
    public List<string> CurrentLevelOtherWords { get; private set; } = new List<string>();

    #endregion

    #region 关卡管理

    /// <summary>
    /// 设置指定关卡数据
    /// </summary>
    /// <param name="StageIndex">关卡编号</param>
    public void SetStageData(int StageIndex)
    {
        IsCurrentStageSkipped = false;

        // ★ 每关开始：解锁推荐位 + 按关卡刷新提示/复活视频次数（换关才清零，同关重进保留）
        if (ShopManager.shopManager != null)
        {
            ShopManager.shopManager.UnlockAllSlots();
            ShopManager.shopManager.SyncToolVideoLevel(StageIndex, true);
            // ★ 新人礼全局唯一：进关就决出本关归属槽（灯泡＞复活＞火箭），避免三个槽各出一个
            ShopManager.shopManager.ResetNewcomerGiftForNewLevel(StageIndex);
        }

        // ★ 新一局开始：清掉复活弹窗「本关已购礼包」记录（bug31：退出关卡重进同一关时，
        //   关卡号没变，静态记录会一直生效，导致推荐位被过滤空、时间耗尽后没有内购展示）
        FailGameScreen.ResetPurchasedPackTracking();

        // 初始化关卡配置
        IsFirstEnterStage = GameDataManager.Instance.IsNewLevelEntry(StageIndex, true);

        // ★ 前期难度分层：进关前刷新窗口状态 + 清掉上一关的选包缓存
        AbilityTierManager.OnStageEnter(StageIndex);
        AbilityPackRouter.BeginStage(StageIndex);

        CurrStageInfo = CreateStageInfo(StageIndex);
        CurrStageData = GameDataManager.Instance.RetrieveLevelProgress(CurrStageInfo);

        // int ctrlInfoCount = CurrStageInfo.CurrBoardData.Count(p => p.hasIce);
        // int ctrlDataCount = CurrStageData.BoardSnapshot.Count(p => p.hasIce);
        // Debug.LogWarning($"<color=#00FFFF>[冰块追踪-步骤3-控制器沉淀]</color> 核心交付数据：静态配置层中的冰块数 = {ctrlInfoCount} | 即将提供给 UI 的进度快照中的冰块数 = {ctrlDataCount}");
        
        // 如果不是第一次进，且读出来的存档「剩余时间已经归零」，说明玩家上次在失败界面杀了进程（视作放弃关卡）。
        // ★ 这里只看剩余时间，不看 IsPausedOrFailed：
        //    失败界面只会在倒计时归零后出现，归零就是判定逃逸的充分条件；
        //    而暂停弹窗会把这个标记写成 false 并存档（见 PauseGameScreen.SaveCurrentLevelProgress），
        //    暂停后杀进程时剩余时间 > 0，不能当成逃逸，否则会清掉玩家本局进度。
        if (!CurrStageData.IsFirstEnter && CurrStageData.RemainingTime <= 0f)
        {
            Debug.LogWarning("[防逃逸系统] 检测到玩家上次在失败界面强退！视作放弃关卡，执行扣除体力惩罚！");
            if (CurrStageData.CollectedGold > 0)
            {
                // 发放上次强退前没结算的遗产
                GameDataManager.Instance.UserData.UpdateGold(CurrStageData.CollectedGold, false, false, "金币词获得");
                Debug.Log($"<color=#FFD700>[断线遗产回收]</color> 找回上局强退前吃到的金币: {CurrStageData.CollectedGold}");
                CurrStageData.CollectedGold = 0;
            }
            // ① 执行失败惩罚：扣除体力
            GameDataManager.Instance.UserData.ConsumeEnergy(StageIndex, 1, "进程中断消耗");
            GameDataManager.Instance.UserData.SaveData();
            // ② 抹杀坏档：清理他上次卡死的存档文件和内存
            ClearCurrentLevelSave();

            // ③ 重新做人：为他生成一份干干净净的全新开局数据
            CurrStageData.InitializeFromStageInfo(CurrStageInfo);
        }

        bool isFreshBoard = CurrStageData.IsFirstEnter;
        // ★ 竞速速度采样（2026-12-15）：在进关瞬间定格「是否全新棋盘开局」，
        //   结算时据此拦截「带进度续玩通关 / 视频跳关」的不完整时长，不计入 V'。
        IsFreshBoardForFishSpeed = isFreshBoard;
        Debug.Log($"终生首次进入: {IsFirstEnterStage} | 是否为全新棋盘开局: {isFreshBoard}");

        // ★ 换新关重置竞速宽容系数 Z（2026-12-17 需求）：isFreshBoard=true=新关/全新开局才重置，
        //   同关续玩（带进度续局）保留当前 Z 与待扣道具，不被洗掉。
        FishInfoController.Instance?.ResetToleranceOnNewLevel(isFreshBoard);

        // ★ 本关运行时统计（答错/道具，存于 ChessPlayArea）随关卡会话重置：
        //   换关必清；同关续局保留已累计；新开一局强制清零。
        //   修复前这些计数嵌在「飞蝴蝶道具」分支里，蝴蝶为 0 时不清零，
        //   导致第 3 关的答错数被算进第 1 关的门槛判定（见 ResetLevelStatCounters 注释）。
        ChessPlayArea playArea = ChessPlayArea.Instance;
        if (playArea != null) playArea.ResetLevelStatCounters(CurrStageData.StageId, isFreshBoard);

        // 每次进入关卡，重算本关理论最高分
        CalculateOptimalScore();

        // 先封存上一段计时窗口，避免上一段时间被静默丢弃
        GameDataManager.Instance.UserData.SealStageTime();
        AnalyticMgr.SetCommonProperties();
        FinishedStageSeconds = -1f; // 新的一次进关，清掉上一局定格的通关时长
        _stageCompletedReported = false;

        // 首次进入关卡的特殊处理, 重置关卡内的分析数据
        // 这里改成用 isFreshBoard 判断，只清理游戏内数据，不干涉横幅和道具
        if (isFreshBoard)
        {
            CurrentLevelFourCharWords.Clear();
            CurrentLevelOtherWords.Clear();

            GameDataManager.Instance.UserData.GetWordVocabulary().LevelWords.Clear();
            // 新开一局：累计清零并开窗（同一关被重复进关时不会清零，见 UserData.BeginStageTime）
            GameDataManager.Instance.UserData.BeginStageTime(StageIndex);
            ResetStageState(StageIndex);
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

            CurrentTotalScore = CurrStageData.CurrentTotalScore;
            PuzzleComboCount = CurrStageData.CurrentCombo;
            MaxComboCount = CurrStageData.MaxCombo;
            EarnedPupaThisLevel = CurrStageData.EarnedPupaCount;
            TotalCumulativeCombos = CurrStageData.TotalCumulativeCombos;

            CurrentLevelFourCharWords.Clear();
            CurrentLevelOtherWords.Clear();

            foreach (var puzzle in CurrStageData.FoundTargetPuzzles)
            {
                if (puzzle.Length == 4) CurrentLevelFourCharWords.Add(puzzle);
                else CurrentLevelOtherWords.Add(puzzle);
            }
        }

        GameDataManager.Instance.UpdateLevelProgress(CurrStageData);
        CheckRateUsConditions(StageIndex);

        foreach (var puzzle in CurrStageData.FoundTargetPuzzles)
        {
            GameDataManager.Instance.UserData.AddStagePuzzle(puzzle);
        }

        CurrStageData.SaveToFile();

        // ★ 自动过关倍速按关卡分档（第 1、2 关 5 倍速，其余 2 倍速）：
        //   结算页自动跳关不会重置 timeScale，换关后必须重算一次，
        //   否则在第 1 关打开的 5 倍速会一路带到后续所有关卡。
        if (GameCoreManager.Instance != null && GameCoreManager.Instance.IsTrueAuto && Game.self != null)
        {
            Game.self.RefreshAutoPassTimeScale();
        }
    }

    /// <summary>
    /// 创建关卡数据
    /// </summary>
    public ChessStageInfo CreateStageInfo(int stageIndex, bool isAi = false)
    {
        int wordCount = ChessDynamicHardManager.Instance.CheckLevelHardChange(stageIndex);

        int actualStageId = CalculateActualStageId(stageIndex);

        // ★ 前期难度分层：按玩家 AbilityLayer 选 标准版 / 高手版 / 大师版 关卡。
        //   第 1 关三版一致、101 关起无变体，路由内部会自动回落标准版。
        ChessLevelConf levelConf = AbilityPackRouter.GetConf(actualStageId, stageIndex, out int packVariant);
        if (levelConf == null)
        {
            Debug.LogError($"[能力分层] 第 {stageIndex} 关（实际 {actualStageId}）关卡配置为空，回落标准包查询");
            levelConf = PackInfos.Get(actualStageId);
        }

        var stageInfo = new ChessStageInfo(
            levelConf,
            actualStageId,
            stageIndex,
            wordCount
        );

        stageInfo.PackVariant = packVariant;

        PackInfos.CurrentStageInfo = stageInfo;
        return stageInfo;
    }

    /// <summary>
    /// 计算实际关卡ID(处理循环关卡逻辑)
    /// </summary>
    private int CalculateActualStageId(int stageIndex)
    {
        if (stageIndex <= StagePackInfo.PackInfos.Count)
            return stageIndex;

        int startStage = PackInfos.PackInfos.Count - AppGameSettings.LoopLevelStart;
        int overflow = stageIndex - startStage;
        return startStage + (overflow % (PackInfos.PackInfos.Count - startStage));
    }

    /// <summary>
    /// 重置关卡
    /// </summary>
    private void ResetStageState(int stageIndex)
    {
        _limitPuzzleCount = 0;
        PuzzleComboCount = 0;
        MaxComboCount = 0; //  首次进入关卡，最高连击清零
        TotalCumulativeCombos = 0;
        ComboErrorCount = 0;
        UseCompleteCount = 0;
        UseTipToolCount = 0;
        LevelPropsUsed = 0;
        LevelRetryUsed = 0;
        CurrentTotalScore = 0; //  首次进入，总分清零
        CurrStageData.CurrentTotalScore = 0; //  同步进存档
        EarnedPupaThisLevel = 0;
        TimeBonusScore = 0;
        CurrStageData.IsFirstEnter = false;
        
        _toolAssistedPhrases.Clear();
        ResetIQStageState();
    }

    /// <summary>
    /// 检查评分弹窗条件
    /// </summary>
    private void CheckRateUsConditions(int stageIndex)
    {
        var userData = GameDataManager.Instance.UserData;

        // 第9关首次触发
        if (stageIndex == 8 && userData.showRateusCount <= 0)
        {
            SystemManager.Instance.ShowPanel(PanelType.RateUsScreen);
            return;
        }

        // 每日通关条件
        if (userData.dayPassStageCount == 8 &&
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

    /// <summary>
    /// 更新连击状态
    /// </summary>
    /// <param name="isCorrect">当前回答是否正确</param>
    /// <param name="currentWordErrorCount">当前回答是否正确</param>
    /// <param name="timeSpent">当前时间</param>
    public bool OnUpdateRewardPuzzle(bool isCorrect, int currentWordErrorCount, float timeSpent = 0f)
    {
        if (isCorrect)
        {
            // 🌟 检查是否发呆超时断连击
            if (PuzzleComboCount > 0)
            {
                int timeLimit = GetComboTimeLag(PuzzleComboCount);
                if (timeSpent > timeLimit)
                {
                    // 超时了！连击无情断掉
                    PuzzleComboCount = 0;
                    Debug.Log($"[连击断裂] 找词耗时 {timeSpent:F1}秒，超过了当前连击允许的 {timeLimit}秒限制！");
                }
            }

            HandleCorrectAnswer();
            return false;
        }
        else
        {
            PuzzleComboCount = 0;
            CurrStageData.CurrentCombo = 0;
            int penalty = 0;
            bool isPunished = false; // 🌟 新增标记

            if (currentWordErrorCount > 0 && _reduceConfigDict.Count > 0)
            {
                int maxErrorKey = _reduceConfigDict.Keys.Max();
                int targetKey = Mathf.Min(currentWordErrorCount, maxErrorKey);
                if (_reduceConfigDict.TryGetValue(targetKey, out var config))
                {
                    penalty = config.Num;
                    if (penalty > 0) penalty = -penalty; // 强转负数
                }
            }

            if (penalty != 0)
            {
                int oldScore = CurrentTotalScore;
                CurrentTotalScore += penalty;
                if (CurrentTotalScore < 0) CurrentTotalScore = 0;

                CurrStageData.CurrentTotalScore = CurrentTotalScore;
                int realDiff = CurrentTotalScore - oldScore;
                EventDispatcher.instance.TriggerChessScoreChanged(CurrentTotalScore, realDiff);

                Debug.Log(
                    $"[触发惩罚] 同一个词连错 {currentWordErrorCount} 次，扣除 {Mathf.Abs(penalty)} 分，当前总分降至: {CurrentTotalScore}");
                isPunished = true;
            }

            return isPunished; // 🌟 返回是否被惩罚了
        }
    }

    // --- 🌟 新增：供 UI 实时调用的接口 ---
    /// <summary>
    /// 获取当前连击剩余时间的百分比 (0.0f ~ 1.0f)
    /// 供 ChessPlayArea 在 Update 中刷新连击进度条
    /// </summary>
    private float GetComboTimeProgress()
    {
        if (PuzzleComboCount <= 0) return 0f;

        int timeLimit = GetComboTimeLag(PuzzleComboCount);
        float elapsed = Time.time - LastCorrectWordTimestamp;

        float progress = 1f - (elapsed / timeLimit);
        return Mathf.Clamp01(progress);
    }

    /// <summary>
    /// 检查连击是否已经由于发呆而自动失效
    /// </summary>
    public void CheckAndResetComboOnIdle()
    {
        if (PuzzleComboCount <= 0) return;

        if (GetComboTimeProgress() <= 0)
        {
            PuzzleComboCount = 0;
            Debug.Log("[连击失效] 玩家发呆过久，连击自动结束");
            // 这里可以触发一个事件通知 UI 隐藏连击特效
            EventDispatcher.instance.TriggerChessScoreChanged(CurrentTotalScore, 0);
        }
    }

    /// <summary>
    /// 处理正确答案逻辑
    /// </summary>
    private void HandleCorrectAnswer()
    {
        int baseScore = GetBaseScore();
        int comboBonus = GetComboScoreReward(PuzzleComboCount);

        int currentScoreEarned = baseScore + comboBonus;
        CurrentTotalScore += currentScoreEarned;

        if (PuzzleComboCount > 0)
        {
            TotalCumulativeCombos++;
        }

        PuzzleComboCount++;
        MaxComboCount = Mathf.Max(MaxComboCount, PuzzleComboCount);
        CurrStageData.CurrentTotalScore = CurrentTotalScore;
        CurrStageData.CurrentCombo = PuzzleComboCount;
        CurrStageData.MaxCombo = MaxComboCount;
        CurrStageData.TotalCumulativeCombos = TotalCumulativeCombos;
        CurrStageData.SaveToFile();
        EventDispatcher.instance.TriggerChessScoreChanged(CurrentTotalScore, currentScoreEarned);
    }

    #endregion

    #region 关卡流程控制

    /// <summary>
    /// 【阶段一：结账期】在游戏刚结束、任何动画都没播之前，瞬间结算所有分数并决定横幅样式
    /// </summary>
    public void FinalizeStageData(bool isJump)
    {
        IsJump = isJump;
        // 🚨 如果是跳过关卡，不加分，不计算超越百分比，不抽横幅
        if (isJump)
        {
            IsCurrentStageSkipped = true;
            CurrentTotalScore = 0;
            PuzzleComboCount = 0;
            MaxComboCount = 0;
            MaxComboCount = 0;
            MaxComboCount = 0;
            EarnedPupaThisLevel = 0;
            TimeBonusScore = 0;
            _limitPuzzleCount = 0;
            if (CurrStageData != null)
            {
                CurrStageData.CurrentTotalScore = 0;
                CurrStageData.CollectedLeaves = 0;
                CurrStageData.CurBreakIceCount = 0;
                CurrStageData.CurPickFlowerLeavesCount = 0;
                CurrStageData.CurrPerfectCount = false;
                CurrStageData.EarnedPupaCount = 0;
            }

            return;
        }

        // 1. 计算树叶附带的【禅意分】奖励
        int collectedLeaves = CurrStageData.CollectedLeaves;
        int leafZenReward = 0;
        if (collectedLeaves > 0 && LeafConfig != null && LeafConfig.IsOpen)
        {
            List<LeafReward> earnedRewards = GetAllLeafRewards(collectedLeaves);
            foreach (var reward in earnedRewards)
            {
                if (reward.Type == 12) leafZenReward += reward.Value; // 莲花大满贯
            }
        }

        // 2. 将树叶分正式并入总分
        CurrentTotalScore += leafZenReward;
        CurrentTotalScore += TimeBonusScore;
        CurrStageData.CurrentTotalScore = CurrentTotalScore; // 同步内存

        // 3. 计算最终百分比与决定使用哪款横幅
        // 这一步里你原有的代码已经处理了 sMax 理论最高分和百分比的计算
        CalculateEndGameBanner();
    }

    /// <summary>
    /// 完成关卡主逻辑
    /// </summary>
    public void CompleteStage(int stageNumber, int wordErrorCount, bool isJump = false)
    {
        ComboErrorCount = wordErrorCount;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 诊断用：结算流程入口的计时快照。若这里实时时长就已经很小，说明时长在进结算前已经丢了；
        // 若这里正常、而取值时很小，说明是结算流程内部那次封存出问题。
        {
            var u = GameDataManager.Instance.UserData;
            Debug.Log($"[关卡计时][结算入口] isJump={isJump} 已封存={u.curStageElapsedMs}ms | " +
                      $"实时={u.GetStageElapsedMs()}ms | sessionOpen={u.curStageSessionOpen} | timerActive={u.curStageTimerActive} | " +
                      $"关卡={u.curStageTimerStageId} | 起点={u.curStageStartTime}");
        }
#endif

        if (CurrStageData.GoldLeafCount > 0 && !isJump)
        {
            // ★ bug43：局内获得金箔，埋点表里有专门的原因「金箔收集」，
            //   原来报的是「通关结算」（更早的版本 message 为空直接落「其他」）。
            GameDataManager.Instance.UserData.UpdateGoldLeaf(CurrStageData.GoldLeafCount,
                message: string.Empty, reasonIndex: ResReason.IdxGoldLeaf, reasonCategory: ResReason.InLevel);
        }

        CoroutineRunner.StartCoroutine(CompleteStageRoutine(stageNumber, isJump));
        GoldLeafChessViews.Clear();
    }

    /// <summary>
    /// 关卡完成协程
    /// </summary>
    /// <param name="stageNumber"></param>
    /// <param name="isJump"></param>
    private IEnumerator CompleteStageRoutine(int stageNumber, bool isJump)
    {
        ActiveTileSize = 0;
        if (stageNumber == CurrentStage)
        {
            GameDataManager.Instance.UserData.UpdateChessStage();
        }

        if (!isJump)
        {
            // 保存数据
            bool isButterflyFinished = ButterfliesManager.Instance.IsPupaSufficientForAllRemaining();
            // 1. 【优先计算树叶奖励】
            int collectedLeaves = CurrStageData.CollectedLeaves;
            int leafGoldReward = 0;
            int leafPupaReward = 0;
            if (collectedLeaves > 0)
            {
                List<LeafReward> earnedRewards = GetAllLeafRewards(collectedLeaves);
                foreach (var reward in earnedRewards)
                {
                    if (reward.Type == 0) leafGoldReward = reward.Value;
                    else if (reward.Type == 11 && !isButterflyFinished) leafPupaReward = reward.Value;
                    // else if (reward.Type == 12) leafZenReward = reward.Value; // 莲花大满贯
                }
            }

            // 蝶蛹计算
            int basePupa = 0;
            int threshold = ButterfliesManager.Instance.GetScoreThresholdForPupa();
            if (!isButterflyFinished && ButterfliesManager.Instance.CanShowPupaProgressBarThisLevel(OptimalTotalScore))
            {
                basePupa = CurrentTotalScore >= threshold ? 1 : 0;
            }
            // ★ bug111：发蛹必须和入口/结算页用同一口径（ButterfliesManager.IsOpen）。
            //   原来用 stageNumber >= 12 的硬门槛：老用户靠 legacy 豁免看到已解锁入口、进度条也显示，
            //   但结算时被这道门槛拦下 → 达标却 0 蛹；六边形玩家（hex 进度达标、chess 进度未达标）同样中招。
            if (ButterfliesManager.Instance.IsOpen)
            {
                EarnedPupaThisLevel = basePupa + leafPupaReward;
                if (EarnedPupaThisLevel > 0)
                {
                    GameDataManager.Instance.ButterflyData.AddPupa(EarnedPupaThisLevel);

                    // ★ bug72 / bug75：蝉蛹的「获得」事件以前完全没报，两个来源分别上报：
                    //   ① 通关分数达标奖励 → 关卡内行为 / 通关结算
                    //   ② 叶子收集奖励     → 关卡内行为 / 叶子收集
                    if (basePupa > 0)
                    {
                        AnalyticMgr.ResourceGet("蝶蛹", basePupa, string.Empty, string.Empty,
                            ResReason.IdxLevelSettle, ResReason.InLevel);
                    }

                    if (leafPupaReward > 0)
                    {
                        AnalyticMgr.ResourceGet("蝶蛹", leafPupaReward, string.Empty, string.Empty,
                            ResReason.IdxLeafCollect, ResReason.InLevel);
                    }

                    Debug.Log($"[蝉蛹] 本关获得 {EarnedPupaThisLevel}（通关奖励 {basePupa} + 叶子收集 {leafPupaReward}），" +
                              $"当前 {GameDataManager.Instance.ButterflyData.currPupa}");
                }
            }
            else
            {
                EarnedPupaThisLevel = 0; // 没解锁强行清空，防止结算页乱飞动画
            }
            
            // if(leafGoldReward > 0)
            // {
            //     GameDataManager.Instance.UserData.UpdateGold(leafGoldReward, false, false, "树叶收集结算");
            // }
            if (stageNumber >= AppGameSettings.UnlockRequirements.DailyMissions)
            {
                DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedPassLevel, 1);
            }
            if (CheckLeafMechanic(stageNumber, out _))
            {
                LeafGenCounter++;
                Debug.Log($"[树叶轮询] 成功通关一个树叶关卡！当前树叶轮询总进度为: {LeafGenCounter}");
            }

            GameDataManager.Instance.UserData.UpdateOnlineStageTime();
            GameDataManager.Instance.UserData.dayPassStageCount++;
            GameDataManager.Instance.UserData.chessdayPassStageCount++;
            // 👉 禅意分，在这里真正加进内存！
            GameDataManager.Instance.UserData.zenCount += CurrentTotalScore;
            GameDataManager.Instance.UserData.overallZenScore += CurrentTotalScore;
            // ★ 掌握成语按词去重：只累计此前未掌握的词，跨关/循环关/重复通关不再重复计数
            GameDataManager.Instance.UserData.RecordMasteredWords(CurrentLevelFourCharWords, CurrentLevelOtherWords);
            GameDataManager.Instance.UserData.MaxComboCount =
                Mathf.Max(MaxComboCount, GameDataManager.Instance.UserData.MaxComboCount);


            int perfect = CurrStageData.CurrPerfectCount ? 1 : 0;

            GameDataManager.Instance.AchieveSaveDataList.UpdateAchieveItemData(AchieveType.DoubleHit1,
                TotalCumulativeCombos);
            GameDataManager.Instance.AchieveSaveDataList.UpdateAchieveItemData(AchieveType.BreakIce1,
                CurrStageData.CurBreakIceCount);
            GameDataManager.Instance.AchieveSaveDataList.UpdateAchieveItemData(AchieveType.CollectLeaves1,
                CurrStageData.CollectedLeaves);
            GameDataManager.Instance.AchieveSaveDataList.UpdateAchieveItemData(AchieveType.PickFlowers1,
                CurrStageData.CurPickFlowerLeavesCount);
            GameDataManager.Instance.AchieveSaveDataList.UpdateAchieveItemData(AchieveType.Perfect1, perfect);
        }

        GameDataManager.Instance.CommitGameData();
        ClearCurrentLevelSave();
        yield return PlayCompletionEffects(stageNumber, isJump);
    }

    /// <summary>
    /// 最后一个词连词成功时调用：立刻定格本局时长，并上报 level_completed。
    /// 以前这一步在结算流程末尾（等 LevelOutLead + 飞分/横幅动画之后），带来两个问题：
    /// ① 时长会被结算流程本身拉长；② 玩家在动画期间杀进程，这条通关事件就彻底丢了。
    /// </summary>
    /// <param name="isJump">跳关（暂停页看广告跳过）不算通关，不报 level_completed</param>
    /// <param name="timeBonusScore">倒计时兑换的禅意分，仅用于把 zen_score 对齐到原口径</param>
    public void ReportStageCompletedOnLastWord(bool isJump, int timeBonusScore, bool fromRestore = false)
    {
        // 先取值再封存：此刻即"最后一词连词成功"的瞬间，之后的等待与动画都不再计入
        FinishedStageSeconds = GameDataManager.Instance.UserData.SealAndGetStageSeconds();

        // ★ fromRestore：重启后恢复出「已完成棋盘」触发的结算。通关事件在上一局已经上报过，
        //   这里必须跳过上报，否则会重复计一次关卡通过、并把存档里的累计时长再报一遍（表现为时长翻倍）。
        if (fromRestore)
        {
            Debug.LogWarning($"[关卡计时][恢复] 本关为重启恢复的已完成棋盘，跳过重复上报（" +
                             $"已累计 {FinishedStageSeconds:F2}s，关卡 {CurrentStage}）");
            return;
        }

        if (isJump || _stageCompletedReported) return;
        _stageCompletedReported = true;

        float energy = GameDataManager.Instance.ChessDynamicHardSave.EnergyValue;
        AnalyticMgr.LevelCompleted(FinishedStageSeconds, energy, PeekFinalZenScore(timeBonusScore), MaxComboCount,
            CurrStageInfo != null ? CurrStageInfo.PackVariant : 0, LevelPropsUsed, LevelRetryUsed);
    }

    /// <summary>
    /// 预测 FinalizeStageData 之后的 zen_score（只读，不改任何状态）。
    /// 上报前移后 FinalizeStageData 还没跑，这里把树叶奖励 + 倒计时奖励提前算进来，
    /// 保证 zen_score 与历史口径一致。改动 FinalizeStageData 的加分项时这里要同步。
    /// </summary>
    private int PeekFinalZenScore(int timeBonusScore)
    {
        int leafZenReward = 0;
        int collectedLeaves = CurrStageData != null ? CurrStageData.CollectedLeaves : 0;
        if (collectedLeaves > 0 && LeafConfig != null && LeafConfig.IsOpen)
        {
            List<LeafReward> earnedRewards = GetAllLeafRewards(collectedLeaves);
            foreach (var reward in earnedRewards)
            {
                if (reward.Type == 12) leafZenReward += reward.Value; // 莲花大满贯
            }
        }
        return CurrentTotalScore + leafZenReward + timeBonusScore;
    }

    /// <summary>
    /// 播放关卡完成效果 纯粹的 UI 切换与打点，不再包含任何业务算分逻辑
    /// </summary>
    private IEnumerator PlayCompletionEffects(int stageNumber, bool isJump)
    {
        if (!isJump) AudioManager.Instance.PlaySoundEffect("success");

        yield return new WaitForSeconds(FinishFlowTiming.LevelOutLead);
        // 时长已在"最后一词连词成功"时定格；这里只在异常情况下兜底重新取值
        float duration = FinishedStageSeconds >= 0f
            ? FinishedStageSeconds
            : GameDataManager.Instance.UserData.SealAndGetStageSeconds();

        // ★ 与埋点共用同一套兜底判据（AnalyticMgr.ResolveAbnormalStageDuration）：
        //   计时窗口丢段时（例：上一关结算协程迟到的 EndStageTime 把本关刚开的会话关掉，
        //   上报只剩 0.06s），能力分层 / 动态难度不能吃这个脏值。
        //   词耗时之和是本局真实游玩的可靠下界，直接顶上；并回写 FinishedStageSeconds，
        //   让后续任何消费者读到同一个修正值。
        float rawDuration = duration;
        duration = AnalyticMgr.ResolveAbnormalStageDuration(duration, out bool durationFellBack);
        if (durationFellBack)
        {
            FinishedStageSeconds = duration;
            Debug.LogWarning($"<color=#FFB300>[能力分层]</color> 第 {stageNumber} 关计时时长异常" +
                             $"（原始 {rawDuration:F2}s，词耗时合计 {AnalyticMgr.LevelWordDurationSum:F2}s），" +
                             $"已改用词耗时之和兜底");
        }

        if (!isJump)
        {
            // ★ 前期难度分层：用与动态难度同一套 t（SealAndGetStageSeconds 已排除暂停/商店/广告时段）。
            //   放在这里而不是更后面，是为了把"结算动画期间杀进程导致标签丢失"的窗口压到最小。
            var abilityStats = new AbilityLevelStats
            {
                LevelId = stageNumber,
                DurationSeconds = duration,
                ErrorCount = ComboErrorCount,        // 实为本关累计答错次数（变量名历史遗留）
                TipToolCount = UseTipToolCount,
                CompleteToolCount = UseCompleteCount,
                FailCount = GameDataManager.Instance.UserData.abilityFailCount,
                PackVariant = CurrStageInfo != null ? CurrStageInfo.PackVariant : 0,
            };
            AbilityTierManager.OnLevelCompleted(abilityStats);

            GameDataManager.Instance.UserData.MaxComboCount =
                Mathf.Max(GameDataManager.Instance.UserData.MaxComboCount, MaxComboCount);
            // level_completed 已前移到「最后一词连词成功」时上报（ReportStageCompletedOnLastWord），
            // 这里不再重复上报，避免同一关产生两条通关事件。
            if (ChessDynamicHardManager.Instance.IsOpenDynamicHard())
                CheckDynamicDifficultyIntervention(stageNumber, ComboErrorCount, duration);
        }
        else
        {
            // ★ 跳关（暂停页看广告跳过）也必须产出能力分层结果，口径是「本关不算通关 → 不达标」。
            //   以前整段判定都写在 !isJump 里，跳关在能力分层侧完全无声，事后无从解释。
            //   跳关不参与阈值比较：传给判定器的时长/错误数只用于日志留痕。
            var skipStats = new AbilityLevelStats
            {
                LevelId = stageNumber,
                DurationSeconds = duration,
                ErrorCount = ComboErrorCount,
                TipToolCount = UseTipToolCount,
                CompleteToolCount = UseCompleteCount,
                FailCount = GameDataManager.Instance.UserData.abilityFailCount,
                PackVariant = CurrStageInfo != null ? CurrStageInfo.PackVariant : 0,
                IsSkipped = true,
            };
            AbilityTierManager.OnLevelSkipped(skipStats);
        }
        yield return new WaitForSeconds(FinishFlowTiming.LevelOutBeforeHide);
        // UI切换
        SystemManager.Instance.HidePanel(PanelType.HeaderSection);
        SystemManager.Instance.HidePanel(PanelType.ChessPlayArea);

        // 等待关卡界面收起（ChessPlayArea 的 Hide 动画 0.42s，这里按转场节奏取 0.4s）
        yield return new WaitForSeconds(FinishFlowTiming.LevelOutToFinish);

        // ★ 结算页礼包：先把策略跑完并「预登记」（只登记、不弹窗），
        //   这样破冰/复购按钮能跟结算页一起出现，不再是结算页出来 1.2s 后才冒出来。
        if (ShopManager.shopManager != null)
        {
            ShopManager.shopManager.PrepareSettlementGift(
                AdRuleManager.Instance != null ? AdRuleManager.Instance.InterAdsCount : 0);
        }

        SystemManager.Instance.ShowPanel(PanelType.ChessFinishView);
        SystemManager.Instance.ShowPanel(PanelType.HeaderSection);
        // ---- 结算完成：结束本次计时会话，避免结算页停留被计入下一局 ----
        GameDataManager.Instance.UserData.EndStageTime();
        
        // ★ 结算页礼包弹窗：破冰 → 复购（需求 C-STRAT-08/09/12），等结算页展示 1.2s 后再弹预登记好的那一个
        yield return new WaitForSeconds(1.2f);
        if (ShopManager.shopManager != null)
        {
            ShopManager.shopManager.PlayPreparedSettlementGiftPopup();

            // 兜底刷新结算页的「破冰礼包 / 限时折扣礼包」按钮（显隐与登记状态保持一致）
            if (SystemManager.Instance != null && SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView))
            {
                SystemManager.Instance.GetPanel(PanelType.ChessFinishView)
                    ?.GetComponent<ChessFinishView>()?.RefreshSettlementGiftButtons();
            }
        }
    }

    /// <summary>
    /// 动态难度关卡初值设定机制
    /// </summary>
    /// <param name="currentLevel"></param>
    /// <param name="errorCount"></param>
    /// <param name="timeSpent"></param>
    private void CheckDynamicDifficultyIntervention(int currentLevel, int errorCount, float timeSpent)
    {
        float propswordCount = GetUserToolCount();
        Debug.Log($"使用道具提示字总数 {propswordCount} 自动完成字数{UseCompleteCount}");
        bool usedprops = propswordCount > 0;

        ChessDynamicHardManager.Instance.CheckLevelClearConditions(
            level: currentLevel,
            errorCount: errorCount,
            clearTime: timeSpent,
            usedProps: usedprops,
            propsWordCount: propswordCount);
    }

    private int GetUserToolCount()
    {
        return UseTipToolCount + UseCompleteCount; // 加上自动完成的
    }

    public Vector2 ScreenToLocalPosition(Vector2 screenPos, RectTransform parent)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parent,
            screenPos,
            null,
            out Vector2 localPos);
        return localPos;
    }

    #endregion

    #region 游戏逻辑

    public int LimitPuzzleCount
    {
        get => _limitPuzzleCount;
        set => _limitPuzzleCount = value;
    }
    /// <summary>
    /// 🌟 新增：获取指定关卡的所有成语/词组（用于界面展示往期已通关关卡的词语）
    /// </summary>
    public List<string> GetStageAllWords(int stageIndex)
    {
        int actualStageId = CalculateActualStageId(stageIndex);
        ChessLevelConf conf = PackInfos.Get(actualStageId);
        List<string> words = new List<string>();
        
        if (conf != null && !string.IsNullOrEmpty(conf.pass))
        {
            // 解析配置表里的 pass 字段 (格式类似 "12,1,ABC#23,0,DEF")
            string[] chunks = conf.pass.Split('#');
            foreach (string chunk in chunks)
            {
                string[] block = chunk.Split(',');
                // block[2] 即为词语本身
                if (block.Length >= 3 && !words.Contains(block[2]))
                {
                    words.Add(block[2]);
                }
            }
        }
        return words;
    }
    // 2. 专门提供一个获取“翻倍后奖励”的方法
    public int GetDoubleRewardedPuzzleCount()
    {
        bool canshow = LimitTimeManager.Instance.LimitTimeCanShow();
        return LimitPuzzleCount * (canshow ? 2 : 1);
    }

    /// <summary>
    /// 添加已找到的词语
    /// </summary>
    public void AddFoundPuzzle(string puzzle, float timeSpent = 0f)
    {
        CurrStageData.FoundTargetPuzzles ??= new List<string>();
        CurrStageData.FoundTargetPuzzles.Add(puzzle);
        GameDataManager.Instance.UserData.AddStagePuzzle(puzzle);

        if (!string.IsNullOrEmpty(puzzle))
        {
            if (puzzle.Length == 4)
                CurrentLevelFourCharWords.Add(puzzle);
            else
                CurrentLevelOtherWords.Add(puzzle);
        }

        _limitPuzzleCount += 1;

        OnUpdateRewardPuzzle(true, 0, timeSpent);
        LastCorrectWordTimestamp = Time.time;
    }

    /// <summary>
    /// 修改棋盘内的值
    /// </summary>
    public void ModifyChreepiece(Chesspiece chesspiece)
    {
        // CurrStageData.BoardSnapshot.Remove(chesspiece);
        // CurrStageData.BoardSnapshot.Add(chesspiece);
        CurrStageData.BoardSnapshot.RemoveWhere(p => p.row == chesspiece.row && p.col == chesspiece.col);

        CurrStageData.BoardSnapshot.Add(chesspiece);
    }

    /// <summary>
    ///  修改光标
    /// </summary>
    public void ModifyCursor(int row, int col)
    {
        var list = CurrStageData.Cousor;
        if (list.Count == 2) // 复用容量
        {
            list[0] = row;
            list[1] = col;
        }
        else // 第一次或长度不对
        {
            list.Clear();
            list.Add(row);
            list.Add(col);
        }
    }

    /// <summary>
    /// 修改字堆单元， id是不变的
    /// </summary>
    public void ModifyBowl(Bowl bowl)
    {
        CurrStageData.Puzzles.RemoveWhere(b => b.id == bowl.id);
        CurrStageData.Puzzles.Add(bowl);
    }

    /// <summary>
    /// 彻底清理当前关卡的游戏状态 (包括内存数据和本地物理存档)
    /// 供玩家中途强行退出、或失败放弃时调用
    /// </summary>
    public void ClearCurrentLevelSave()
    {
        // ★ 本局进度被丢弃（通关结算完成 / 失败强退 / 超时 / 重开本关）：
        //   计时累计必须一并清零，否则存档里保留的 elapsed 会被下一局继承，时长越滚越大。
        GameDataManager.Instance.UserData.ResetStageTime();

        //  获取当前关卡对应的存档文件名并物理删除
        int currentStage = CurrentStage;
        string saveFileName = ChessStageProgressData.CreateLevelIdentifier(currentStage);
        string filePath = Path.Combine(Application.persistentDataPath, saveFileName);

        if (File.Exists(filePath))
        {
            File.Delete(filePath);
            Debug.Log($"[Controller] 已彻底物理清理关卡 {currentStage} 的游戏状态存档！");
        }

        GameDataManager.Instance.ClearChessLevelCache(currentStage);
        // 3. 同步重置内存中的存档对象标志位
        if (CurrStageData != null)
        {
            CurrStageData.IsFirstEnter = true;
            // CurrStageData.CurrentTotalScore = 0;
            CurrStageData.RemainingTime = 300f;
        }
    }

    /// <summary>
    /// 检查当前关卡是否有未完成的残余存档 (用于判断异常退出)
    /// </summary>
    public bool HasUnfinishedSave()
    {
        int currentStage = CurrentStage;
        string saveFileName = ChessStageProgressData.CreateLevelIdentifier(currentStage);
        string filePath = Path.Combine(Application.persistentDataPath, saveFileName);

        // 如果文件存在，说明玩家上次没打完就强退了
        return File.Exists(filePath);
    }

    #endregion

    #region 连击与计分系统

    /// <summary>
    /// 获取当前连击数对应的【额外连击加分】 (绝对不包含基础分)
    /// </summary>
    public int GetComboScoreReward(int combo)
    {
        if (combo <= 0 || _comboConfigDict.Count == 0) return 0;

        int maxCombo = _comboConfigDict.Keys.Max();
        int targetCombo = Mathf.Min(combo, maxCombo);

        if (_comboConfigDict.TryGetValue(targetCombo, out var config))
        {
            return config.Num;
        }

        return 0;
    }

    /// <summary>
    /// 获取填对一个词的【基础分】 (0连击时的分数，兜底为5分)
    /// </summary>
    public int GetBaseScore()
    {
        return _comboConfigDict.TryGetValue(0, out var config0) ? config0.Num : 5;
    }

    /// <summary>
    /// 获取当前连击数允许的最大间隔时间
    /// </summary>
    public int GetComboTimeLag(int combo)
    {
        if (_comboConfigDict.Count == 0) return 999999;

        int maxCombo = _comboConfigDict.Keys.Max();
        int targetCombo = Mathf.Min(combo, maxCombo);

        if (_comboConfigDict.TryGetValue(targetCombo, out var config))
        {
            // 配置表里如果没有配时间（例如0连击时），给予极大值不限制
            return config.TimeLag > 0 ? config.TimeLag : 999999;
        }

        return 999999;
    }

    /// <summary>
    /// 计算本关的理论最高分 (即：0失误、全程连击不断的情况)
    /// </summary>
    public void CalculateOptimalScore()
    {
        // 假设 PhraseGroups 代表本关所有的目标词数量
        int totalWordsInStage = CurrStageInfo.PhraseGroups.Count;
        OptimalTotalScore = 0;

        int baseScore = GetBaseScore();

        for (int i = 0; i < totalWordsInStage; i++)
        {
            // 模拟从 0 连击一直连到通关
            OptimalTotalScore += (baseScore + GetComboScoreReward(i));
        }

        // 兜底，防止分母为 0
        if (OptimalTotalScore <= 0) OptimalTotalScore = 1;
    }

    /// <summary>
    /// 提供给 UI 层调用的方法：获取当前分数的进度比例 (0.0f ~ 1.0f)
    /// </summary>
    public float GetScoreProgressRatio()
    {
        if (OptimalTotalScore == 0) return 0f;
        return Mathf.Clamp01((float)CurrentTotalScore / OptimalTotalScore);
    }

    #endregion

    #region 新玩法配置获取 (冰块、花朵、树叶)

    /// <summary>
    /// 辅助方法：获取关卡难度枚举 (从 UI 抽离到底层计算)
    /// </summary>
    public LevelModes GetLevelDifficultyMode(int levelNumber)
    {
        if (levelNumber % 5 == 0)
        {
            if ((levelNumber / 5) % 2 == 1) return LevelModes.Hard;
            else return LevelModes.ExtraHard;
        }

        return LevelModes.Normal;
    }

    /// <summary>
    /// 获取当前关卡的冰块配置状态
    /// </summary>
    /// <param name="stageIndex">要查询的关卡ID</param>
    /// <param name="isFirstTime">是否首次出现（用于触发新手引导）</param>
    /// <param name="degree">输出的难度层级</param>
    /// <returns>当前关卡是否生成冰块</returns>
    public bool CheckIceMechanic(int stageIndex, out bool isFirstTime, out int degree)
    {
        isFirstTime = false;
        degree = 0;

        if (IceConfig == null || !IceConfig.IsOpen) return false;
        if (stageIndex < IceConfig.FirstLevel) return false;

        bool hasMechanic = false;
        // 1. 检查是否为首次出现 (优先级最高)
        if (stageIndex == IceConfig.FirstLevel)
        {
            hasMechanic = true;
            degree = IceConfig.FirstDegree;
        }
        else
            // 2. 检查特定关卡固定难度配置
        if (IceConfig.Fixed != null && IceConfig.Fixed.TryGetValue(stageIndex, out int fixedDegree))
        {
            hasMechanic = true;
            degree = fixedDegree;
        }
        else
            // 3. 检查循环/区间配置
        if (IceConfig.CycleLevels != null)
        {
            LevelModes curMode = GetLevelDifficultyMode(stageIndex);

            foreach (var interval in IceConfig.CycleLevels)
            {
                // 💡 提示：JSON 里的 "!" 如果用 int 接收会报错，建议在反序列化时将 "!" 转为 -1 或 0
                // 这里把 <=0 或 int.MaxValue 当作 "无限后续关卡"
                bool isInfinity = interval.End <= 0 || interval.End == int.MaxValue;
                // 判断是否在区间内
                if (stageIndex >= interval.Start && (isInfinity || stageIndex <= interval.End))
                {
                    // 匹配关卡模式 (0为不限, 1为困难, 2为极难)
                    if (interval.Mode == 0 ||
                        (interval.Mode == 1 && curMode == LevelModes.Hard) ||
                        (interval.Mode == 2 && curMode == LevelModes.ExtraHard))
                    {
                        hasMechanic = true;
                        degree = interval.Degree;
                        break; // 找到匹配的区间就跳出
                    }
                }
            }
        }

        if (hasMechanic)
        {
            // 🌟 核心兼容：只要当前关卡有冰块，且玩家本地未完成引导，就强制触发新手引导！
            // 注意：请在引导结束时执行 GameDataManager.Instance.UserData.HasGuidedIce = true;
            bool hasGuided = GameDataManager.Instance.UserData.ChessTutorialProgress.ContainsKey(6) &&
                             GameDataManager.Instance.UserData.ChessTutorialProgress[6];
            isFirstTime = !hasGuided;
            return true;
        }

        return false;
    }

    /// <summary>
    /// 获取当前关卡的花朵配置状态 (逻辑与冰块相同)
    /// </summary>
    public bool CheckFlowerMechanic(int stageIndex, out bool isFirstTime, out int degree)
    {
        isFirstTime = false;
        degree = 0;

        if (FlowerConfig == null || !FlowerConfig.IsOpen) return false;
        if (stageIndex < FlowerConfig.FirstLevel) return false;

        // 困难关 / 极难关只会出冰块，一定不会出花骨朵
        LevelModes curMode = GetLevelDifficultyMode(stageIndex);
        if (curMode != LevelModes.Normal) return false;

        bool hasMechanic = false;

        if (stageIndex == FlowerConfig.FirstLevel)
        {
            hasMechanic = true;
            degree = FlowerConfig.FirstDegree;
        }
        else if (FlowerConfig.Fixed != null && FlowerConfig.Fixed.TryGetValue(stageIndex, out int fixedDegree))
        {
            hasMechanic = true;
            degree = fixedDegree;
        }
        else if (FlowerConfig.CycleLevels != null)
        {
            foreach (var interval in FlowerConfig.CycleLevels)
            {
                bool isInfinity = interval.End <= 0 || interval.End == int.MaxValue;
                if (stageIndex >= interval.Start && (isInfinity || stageIndex <= interval.End))
                {
                    // Mode: 0=不限, 1=困难关, 2=极难关, 4=个位数为4的关卡（配置表 4# 写法）
                    if (interval.Mode == 0 ||
                        (interval.Mode == 1 && curMode == LevelModes.Hard) ||
                        (interval.Mode == 2 && curMode == LevelModes.ExtraHard) ||
                        (interval.Mode == 4 && stageIndex % 10 == 4))
                    {
                        hasMechanic = true;
                        degree = interval.Degree;
                        break;
                    }
                }
            }
        }

        if (hasMechanic)
        {
            // 🌟 完美兼容：查阅花朵(7)是否已经引导过
            bool hasGuided = GameDataManager.Instance.UserData.ChessTutorialProgress.ContainsKey(7) &&
                             GameDataManager.Instance.UserData.ChessTutorialProgress[7];
            isFirstTime = !hasGuided;
            return true;
        }

        return false;
    }

    /// <summary>
    /// 获取当前关卡的树叶配置状态
    /// </summary>
    /// <returns>当前关卡是否有树叶收集玩法</returns>
    public bool CheckLeafMechanic(int stageIndex, out bool isFirstTime)
    {
        isFirstTime = false;
        if (LeafConfig == null || !LeafConfig.IsOpen) return false;
        if (CurrStageData != null&& CurrStageData.StageId == stageIndex && CurrStageData.CollectedLeaves >= 10)
        {
            return false;
        }

        if (stageIndex < LeafConfig.FirstLevel) return false;

        bool hasMechanic = false;
        // 1. 首次出现
        if (stageIndex == LeafConfig.FirstLevel)
        {
            hasMechanic = true;
        }
        else // 2. 检查循环关卡 (判断个位数)
        if (LeafConfig.CycleLevels != null && LeafConfig.CycleLevels.Count > 0)
        {
            int unitDigit = stageIndex % 10; // 提取当前关卡的个位数
            if (LeafConfig.CycleLevels.Contains(unitDigit))
            {
                hasMechanic = true;
            }
        }

        if (hasMechanic)
        {
            // 🌟 完美兼容：查阅树叶(8)是否已经引导过
            bool hasGuided = GameDataManager.Instance.UserData.ChessTutorialProgress.ContainsKey(8) &&
                             GameDataManager.Instance.UserData.ChessTutorialProgress[8];
            isFirstTime = !hasGuided;
            return true;
        }

        return false;
    }

    /// <summary>
    /// 🌟 获取玩家当前收集数量下，所有已解锁的树叶奖励（累加机制）
    /// </summary>
    public List<LeafReward> GetAllLeafRewards(int collectedCount)
    {
        if (LeafConfig == null || LeafConfig.Rewards == null || LeafConfig.Rewards.Count == 0)
            return new List<LeafReward>();
        bool isButterflyFinished = ButterfliesManager.Instance.IsPupaSufficientForAllRemaining();
        int maxLeavesInStage = CurrStageInfo.PhraseGroups.Count;
        Debug.Log($"[树叶奖励] 当前收集叶子数: {collectedCount}，本关成语总数 n = {maxLeavesInStage}");

        return LeafConfig.Rewards.Where(r =>
        {
            int requireNum = r.Number;
            if (r.Number == -1) requireNum = maxLeavesInStage - 1;
            if (r.Number < -1) requireNum = maxLeavesInStage + (r.Number + 1);
            Debug.Log(
                $"[树叶奖励] 配置：NumberRaw={r.Number}, Type={r.Type}, Value={r.Value}, 解析后需要数量={requireNum}, 是否满足={requireNum <= collectedCount}");
            if (requireNum > collectedCount) return false;
            if (isButterflyFinished && r.Type == 11) return false;
            // 核心修复：只要目标需求量 <= 当前收集量，全都要！
            return true;
        }).ToList();
    }

    #endregion

    #region StimulateRule 过关横幅激励词规则

    /// <summary>
    /// 根据概率配置，权重随机抽取横幅样式编号
    /// </summary>
    public int GetRandomBannerStyle(BannerType[] banners)
    {
        if (banners == null || banners.Length == 0) return 1; // 兜底返回样式1

        int totalWeight = banners.Sum(b => b.Rate);
        if (totalWeight <= 0) return banners[0].Number;

        int randomVal = UnityEngine.Random.Range(0, totalWeight);
        int currentWeight = 0;

        foreach (var b in banners)
        {
            currentWeight += b.Rate;
            if (randomVal < currentWeight)
            {
                return b.Number;
            }
        }

        return banners[0].Number; // 理论上不会走到这里，兜底
    }

    /// <summary>
    /// 核心算法：计算通关成绩并仲裁最合适的鼓励配置
    /// </summary>
    public void CalculateEndGameBanner()
    {
        var stageData = CurrStageData;
        var stageInfo = CurrStageInfo;
        var userData = GameDataManager.Instance.UserData;

        int n = stageInfo.PhraseGroups.Count; // 当前关卡成语总数
        int stageIndex = stageData.StageId; // 当前关卡ID
        // 在算百分比时，先确认并当场加上还没来得及加的树叶禅意分，确保绝对同步
        int collectedLeaves = stageData.CollectedLeaves;
        Debug.Log("收集的叶子数量" + collectedLeaves);
        int pendingLeafZenReward = 0;
        if (collectedLeaves > 0 && LeafConfig != null && LeafConfig.IsOpen)
        {
            var earnedRewards = GetAllLeafRewards(collectedLeaves);
            Debug.Log("查看所有的叶子奖励" + JsonConvert.SerializeObject(earnedRewards));
            foreach (var reward in earnedRewards)
            {
                if (reward.Type == 12) pendingLeafZenReward += reward.Value; // 莲花大满贯禅意分
            }
        }

        // 实际总分 = 最终总分 - 还没来得及加的树叶分 - 剩余时间兑换的分数
        int pureGameScore = CurrentTotalScore - pendingLeafZenReward - TimeBonusScore;
        Debug.Log($"当前计算的实际分数： {pureGameScore} , 总分{CurrentTotalScore}, 树叶分{pendingLeafZenReward}");
        float timeSpent = stageData.TotalActiveSeconds;

        // 1. 理论极值与禅意百分比计算
        int baseScore = GetBaseScore();
        int sMin = n * baseScore;
        int sMax = sMin;
        for (int i = 0; i < n; i++)
        {
            sMax += GetComboScoreReward(i);
        }

        LinearZenPercent = (sMax > sMin) ? Mathf.Max(0, (float)(pureGameScore - sMin) / (sMax - sMin) * 100f) : 100f;
        if (sMax > 0)
        {
            //计算时用的是 pureGameScore / Smax，并非 (pureGameScore - Smin) / (Smax - Smin)，完全符合规则描述。
            float ratio = Mathf.Clamp01((float)pureGameScore / sMax);
            // float sqrtPercent = Mathf.Sqrt(ratio) * 100f;
            float quadPercent = Mathf.Pow(ratio, 0.25f) * 100f;
            DisplayZenPercent = Mathf.Min(99.98f, quadPercent);
        }
        else
        {
            DisplayZenPercent = 99.98f;
        }

        float zenPercent = LinearZenPercent; // 用于激励匹配
        // 2. 本地记录判定：破纪录与极速通关
        bool isNewRecord = pureGameScore > userData.HighestZenScore;
        if (isNewRecord)
        {
            userData.HighestZenScore = pureGameScore; // 刷新最高分记录
        }

        bool isNewBestTime = false;
        if (n >= 9 && stageIndex > 20) // 是否添加大于20关才记录
        {
            float currentBest = userData.GetBestClearTime(n);
            if (currentBest <= 0)
            {
                isNewBestTime = false;
                userData.SetBestClearTime(n, timeSpent); // 首次进入该规格关卡，仅作为基准时长录入，不触发破纪录表现
                Debug.Log($"[极速记录核对] 首次完成 {n} 个词关卡: {stageIndex} | 建立基准耗时: {timeSpent:F2}秒 已保存");
            }
            else if (timeSpent < currentBest)
            {
                // 真正打破了已有的旧记录
                isNewBestTime = true;
                userData.SetBestClearTime(n, timeSpent); // 刷新极速记录
                Debug.Log($"[极速记录核对] 关卡: {stageIndex} 规格: {n}个词 | 本局耗时: {timeSpent:F2}秒 已保存");
            }
        }

        // 其他判定条件
        // 【Type 2】：叶子全部收集
        bool isAllLeavesCollected = stageData.CollectedLeaves >= n;
        // 【Type 4】：不仅百分百禅意分(超越比达99.98或分数达max)，还需获取叶子最后一档奖励(通常为10片)
        bool isMaxZenAndLastLeaf =
            (LinearZenPercent >= 99.98f || pureGameScore >= sMax) && (stageData.CollectedLeaves >= 10);
        // 【Type 6】：没有使用任何提示或完成工具，且通过了困难/极难关卡
        bool isHardOrExtraLevel = (CurLevelMode == LevelModes.Hard || CurLevelMode == LevelModes.ExtraHard);
        bool noAnyToolsUsed = (UseTipToolCount == 0 && UseCompleteCount == 0);
        bool isHardLevelNoPressure = isHardOrExtraLevel && noAnyToolsUsed;
       
        // 额外指定关卡触发：通关第12、16、21、25、29时触发
        bool isBeginnerBonusStage = (stageIndex == 12 || stageIndex == 16 || 
                                     stageIndex == 21 || stageIndex == 25 || stageIndex == 29);
        bool isBeginnerBonusAlive = BeginnerBonusManager.Instance.IsActivityAlive();
        bool matchBeginnerIncentive = isBeginnerBonusAlive && isBeginnerBonusStage;
        
        // 3. 过滤并匹配规则表 (优先保证 StimulateRules 已经解析并赋值)
        List<StimulateRuleConfig> validRules = new List<StimulateRuleConfig>();
        foreach (var rule in StimulateRules)
        {
            bool match = false;
            switch (rule.Type)
            {
                case 0: // 🌟 处理 1-10 关以内的禅意分
                    if (stageIndex <= 9 && rule.ZenPercent != null && rule.ZenPercent.Length >= 2)
                    {
                        // 处理 100_100 等右区间闭合的情况
                        if (rule.ZenPercent[1] >= 100)
                            match = (zenPercent >= rule.ZenPercent[0] && zenPercent <= rule.ZenPercent[1]);
                        else
                            match = (zenPercent >= rule.ZenPercent[0] && zenPercent < rule.ZenPercent[1]);
                    }

                    break;
                case 1: // 禅意百分比
                    if (stageIndex > 9 && rule.ZenPercent != null && rule.ZenPercent.Length >= 2)
                    {
                        if (rule.ZenPercent[1] >= 100) // 右边界包含100
                            match = (zenPercent >= rule.ZenPercent[0] && zenPercent <= rule.ZenPercent[1]);
                        else
                            match = (zenPercent >= rule.ZenPercent[0] && zenPercent < rule.ZenPercent[1]);
                    }

                    break;
                case 2:
                    if (isAllLeavesCollected) match = true;
                    break; // 2-叶子全收集
                case 3:
                    if (isNewBestTime) match = true;
                    break; // 3-极速通关 (8个词以上, 20关以后且刷新时间)
                case 4:
                    if (isMaxZenAndLastLeaf) match = true;
                    break;
                case 5:
                    if (isNewRecord && stageIndex > 20) match = true;
                    break;
                case 6:
                    if (isHardLevelNoPressure) match = true;
                    break;
                case 7:
                    if (matchBeginnerIncentive)
                    {
                        match = true;
                    }
                    break;
            }

            if (match) validRules.Add(rule);
        }

        // 4. 优先级仲裁与表现层概率抽卡
        CurrentMatchedRule = validRules.OrderBy(r => r.Priority)
            .ThenBy(r =>
                (r.Type == 0 || r.Type == 1) && r.ZenPercent != null && r.ZenPercent.Length >= 2
                    ? r.ZenPercent[1] - r.ZenPercent[0] // 区间越小越靠前
                    : int.MaxValue).FirstOrDefault();

        if (CurrentMatchedRule != null)
        {
            CurrentBannerStyle = GetRandomBannerStyle(CurrentMatchedRule.BannerTypes);
        }
        else
        {
            CurrentBannerStyle = 1; // 兜底标准样式
        }

        stageData.CurrPerfectCount = LinearZenPercent >= 99.98f || pureGameScore >= sMax;
        // =========================================================================
        // 🌟 新增：详细日志打印区
        // =========================================================================
        System.Text.StringBuilder log = new System.Text.StringBuilder();
        log.AppendLine($"<color=#00FFFF>【激励横幅结算报告】当前关卡: {stageIndex}</color>");
        log.AppendLine($"<color=#00FF00>[关卡统计] 词组总数(N): {n} 个 | 通关实际耗时: {timeSpent:F2} 秒</color>");
        log.AppendLine($"最低分(全基础): {sMin}  最高分(全连击): {sMax}  差值: {sMax - sMin}");
        log.AppendLine($"[核心数据] 实际得分: {pureGameScore} | 理论满分: {sMax} | 原始得分比: {LinearZenPercent:F4}");
        log.AppendLine($"[禅意进度] 最终展示超越百分比 (BeyondPercent): <color=#00FF00>{DisplayZenPercent:F2}%</color>");
        log.AppendLine(
            $"[触发状态] 叶子全收集:{isAllLeavesCollected} | 极速通关:{isNewBestTime} | 完美通关:{isMaxZenAndLastLeaf} | 新纪录:{isNewRecord} | 困难无压力:{isHardLevelNoPressure}");

        log.Append("[合格规则池] ");
        if (validRules.Count > 0)
        {
            foreach (var r in validRules)
            {
                log.Append($"<Type:{r.Type}, 优先级Priority:{r.Priority}> ");
            }
        }
        else
        {
            log.Append("无");
        }

        log.AppendLine();

        if (CurrentMatchedRule != null)
        {
            log.AppendLine(
                $"<color=#FFFF00>[最终仲裁] 胜出规则 -> Type: {CurrentMatchedRule.Type} | Priority: {CurrentMatchedRule.Priority}</color>");
            log.AppendLine(
                $"标题Key:{CurrentMatchedRule.TitleKey}  文案Key:{CurrentMatchedRule.PhraseKey}  表情Key:{CurrentMatchedRule.EmojiKey}");
            log.AppendLine($"长文案Key:{CurrentMatchedRule.LongTextKey}  撒花:{CurrentMatchedRule.ScatterFlowers}");
            log.AppendLine($"[样式抽取] 最终抽取的 BannerStyle: {CurrentBannerStyle}");
            log.AppendLine($"[配置抽取] 最终抽取的规则配置: {JsonConvert.SerializeObject(CurrentMatchedRule)}");
        }
        else
        {
            log.AppendLine("<color=#FF0000>[异常兜底] 没有匹配到任何规则！使用默认兜底样式: 1</color>");
        }

        Debug.Log(log.ToString());
    }
    public string GetCurrentMatchedTitleKey()
    {
        if (CurrentMatchedRule == null) return "";
    
        // 如果配置了多个标题循环 (如 T13_T15)
        if (CurrentMatchedRule.TitleKeys != null && CurrentMatchedRule.TitleKeys.Length > 1)
        {
            // 取出本地存的轮播索引 (如保存在 OverallRank 或 UserData 中)
            int idx = GameDataManager.Instance.OverallRank.BeginnerTitleLoopIndex;
            string key = CurrentMatchedRule.TitleKeys[idx % CurrentMatchedRule.TitleKeys.Length];
        
            // 索引递增推进下一次
            GameDataManager.Instance.OverallRank.BeginnerTitleLoopIndex = idx + 1;
            return key;
        }

        return CurrentMatchedRule.TitleKey;
    }
    #endregion

    #region 填词鼓励系统

    private bool _isProcessingQueue = false;

    public void EnqueuePraiseCheck(PraiseContext context)
    {
        // 将这次触发加入队列
        _praiseQueue.Add(context);
        // 如果当前没有正在运行的仲裁逻辑，开启处理
        if (!_isProcessingQueue)
        {
            CoroutineRunner.StartCoroutine(ProcessPraiseQueue());
        }
    }

    private IEnumerator ProcessPraiseQueue()
    {
        _isProcessingQueue = true;

        // 等待 0.2 秒，让交叉字产生的多次 AddFoundPuzzle 调用全部落入队列
        yield return new WaitForSeconds(0.2f);
        // ★ IQ 动效总开关（默认关）：关闭时完全不评估 IQ，直接走普通 Praise，
        //   也不消费 IQ 的「终身一次」标记与图标轮播索引，后续打开开关仍可正常触发。
        bool iqEffectEnabled = LocalGameConfig.IQEffectSwitch;
        List<IQIncentiveConfig> iqCandidates = new List<IQIncentiveConfig>();
        List<PraiseConfig> praiseConfigs = new List<PraiseConfig>();
        foreach (var queue in _praiseQueue)
        {
            // 1. 先更新 IQ 激励的跨词连续状态，并评估是否命中 IQ 激励
            if (iqEffectEnabled)
            {
                UpdateIQConsecutiveStates(queue);
                var iqWinner = EvaluateIQFeedback(queue);
                if (iqWinner != null) iqCandidates.Add(iqWinner);
            }
            
            // 2. 独立评估普通 Praise 反馈（保证冷却与逻辑正常流转，不打断连击体系）
            var praiseWinner = EvaluatePraiseFeedback(queue);
            if (praiseWinner != null) praiseConfigs.Add(praiseWinner);
            
        }

        // ==========================================
        // 👑 终极仲裁：IQ 激励整体优先级高于普通局内反馈
        // ==========================================
        if (iqCandidates.Count > 0)
        {
            // 数字越小优先级越高 (1 最高)
            var bestIQ = iqCandidates.OrderBy(w => w.Priority).First();
            IQTriggerResult result = BuildIQTriggerResult(bestIQ);

            Debug.Log(
                $"<color=#00FF00>👑 [联合仲裁] IQ激励胜出 (IQID:{result.IQID}, 优先:{result.Priority})，压制普通局内反馈！图标:{result.IconStyle}, 文案:{result.ArtisticKey}</color>");
            ChessPlayArea.Instance.ShowIQIncentiveUI(result);
        }
        else if (praiseConfigs.Count > 0)
        {
            // 从队列中选出一个优先级最高的进行仲裁
            // 这里你可以根据 context 里的信息，或者直接取优先级最高的
            var bestWinner = praiseConfigs.OrderByDescending(w => w.Priority).First();
            // 触发 UI 播放
            ChessPlayArea.Instance.ShowPraiseUI(bestWinner);
        }
        
        iqCandidates.Clear();
        praiseConfigs.Clear();
        _praiseQueue.Clear();
        _isProcessingQueue = false;
    }
    /// <summary>
    /// 标记某个格子所属的所有词组均已受道具辅助
    /// </summary>
    public void MarkTileAssistedByTool(int row, int col)
    {
        if (CurrStageInfo == null || CurrStageInfo.PhraseGroups == null) return;

        foreach (var group in CurrStageInfo.PhraseGroups)
        {
            if (group.chesspieces.Any(p => p.row == row && p.col == col))
            {
                string phrase = string.Join("", group.chesspieces.Select(p => p.letter));
                if (!string.IsNullOrEmpty(phrase))
                {
                    _toolAssistedPhrases.Add(phrase);
                }
            }
        }
    }
    /// <summary>
    /// 查询该词组在本关是否受过道具辅助
    /// </summary>
    public bool IsPhraseAssistedByTool(string phrase)
    {
        return !string.IsNullOrEmpty(phrase) && _toolAssistedPhrases.Contains(phrase);
    }
    
    /// <summary>
    /// 核心方法：评估并获取当前最合适的正反馈配置
    /// </summary>
    public PraiseConfig EvaluatePraiseFeedback(PraiseContext context)
    {
        if (PraiseConfigDict == null || PraiseConfigDict.Count == 0) return null;
        if (context.IsFromTool)
        {
            Debug.Log("<color=#808080>[局内反馈拦截] 本次完成受道具影响，跳过 Praise 反馈评估。</color>");
            return null;
        }
        if (CurrentStage == 1) return null;
        System.Text.StringBuilder logSb = new System.Text.StringBuilder();
        logSb.AppendLine($"<color=#00FFFF>【填词鼓励系统 (Praise) 仲裁报告】</color>");
        // ==========================================
        // 🌟 核心修复：全局表现层锁 (防止同帧叠加或快速连击重叠)
        // ==========================================
        // if (Time.time - _lastGlobalPraiseTime < GLOBAL_PRAISE_COOLDOWN)
        // {
        //     logSb.AppendLine($"<color=#FFA500>[表现层拦截] 屏幕上已有横幅正在展示中，直接丢弃本次请求！</color>");
        //     Debug.Log(logSb.ToString());
        //     return null; // 强行中断，不再占用 CPU 去做后面的规则计算
        // }

        logSb.AppendLine(
            $"[输入上下文] 首词:{context.IsFirstWord} | 初始字:{context.InitialLettersCount} | 单词试错:{context.ErrorsOnThisWord} | 剩余词:{context.WordsRemaining} | 当前连击:{context.CurrentCombo} | 总试错数:{context.TotalErrorsInLevel}");

        List<PraiseConfig> validCandidates = new List<PraiseConfig>();

        logSb.AppendLine("[阶段一：基础条件匹配]");
        // 1. 遍历所有规则，匹配触发条件
        foreach (var kvp in PraiseConfigDict)
        {
            PraiseConfig config = kvp.Value;
            bool isMet = IsConditionMet(config.FeedbackID, context, out string reason);

            if (isMet)
            {
                validCandidates.Add(config);
                logSb.AppendLine($"  <color=#00FF00>✔ ID {config.FeedbackID}: 匹配成功 ({reason})</color>");
            }
            else
            {
                logSb.AppendLine($"  <color=#808080>✖ ID {config.FeedbackID}: 匹配失败 -> {reason}</color>");
            }
        }

        // 如果没有匹配到任何规则，直接返回
        if (validCandidates.Count == 0)
        {
            logSb.AppendLine("<color=#FF0000>[仲裁中断] 没有任何规则满足基础触发条件。</color>");
            Debug.Log(logSb.ToString());
            return null;
        }

        logSb.AppendLine("[阶段二：冷却(CD)过滤]");
        // 2. 过滤冷却时间 (TimeWindow)
        float currentTime = Time.time;
        var afterCdCandidates = new List<PraiseConfig>();
        foreach (var config in validCandidates)
        {
            if (config.TimeWindow <= 0)
            {
                afterCdCandidates.Add(config);
                logSb.AppendLine($"  <color=#00FF00>✔ ID {config.FeedbackID}: 无冷却要求</color>");
            }
            else if (_lastPraiseTriggerTimes.TryGetValue(config.FeedbackID, out float lastTime))
            {
                float passedTime = currentTime - lastTime;
                if (passedTime >= config.TimeWindow)
                {
                    afterCdCandidates.Add(config);
                    logSb.AppendLine(
                        $"  <color=#00FF00>✔ ID {config.FeedbackID}: 冷却完毕 (已过 {passedTime:F1}s / 需要 {config.TimeWindow}s)</color>");
                }
                else
                {
                    logSb.AppendLine(
                        $"  <color=#FFA500>✖ ID {config.FeedbackID}: 冷却中 (剩余 {config.TimeWindow - passedTime:F1}s)</color>");
                }
            }
            else
            {
                afterCdCandidates.Add(config);
                logSb.AppendLine($"  <color=#00FF00>✔ ID {config.FeedbackID}: 首次触发，无CD阻碍</color>");
            }
        }

        if (afterCdCandidates.Count == 0)
        {
            logSb.AppendLine("<color=#FF0000>[仲裁中断] 命中的规则全部处于冷却中。</color>");
            Debug.Log(logSb.ToString());
            return null;
        }

        logSb.AppendLine("[阶段三：概率(Probability)过滤]");
        // 3. 概率掷骰过滤 (Probability)
        // 注意：配置表里的 Probability 是 0.5、1.0 这种浮点数
        var afterProbCandidates = new List<PraiseConfig>();
        foreach (var config in afterCdCandidates)
        {
            if (config.Probability >= 1.0f)
            {
                afterProbCandidates.Add(config);
                logSb.AppendLine($"  <color=#00FF00>✔ ID {config.FeedbackID}: 必触发 (概率 1.0)</color>");
            }
            else
            {
                float roll = UnityEngine.Random.value;
                if (roll <= config.Probability)
                {
                    afterProbCandidates.Add(config);
                    logSb.AppendLine(
                        $"  <color=#00FF00>✔ ID {config.FeedbackID}: 概率命中 (Roll={roll:F2} <= 目标={config.Probability})</color>");
                }
                else
                {
                    logSb.AppendLine(
                        $"  <color=#FFA500>✖ ID {config.FeedbackID}: 概率未命中 (Roll={roll:F2} > 目标={config.Probability})</color>");
                }
            }
        }

        if (afterProbCandidates.Count == 0)
        {
            logSb.AppendLine("<color=#FF0000>[仲裁中断] 存活的规则全部因脸黑被概率过滤。</color>");
            Debug.Log(logSb.ToString());
            return null;
        }

        logSb.AppendLine("[阶段四：优先级(Priority)仲裁]");
        // 4. 优先级仲裁 (Priority)
        // 假设 Priority 数字越小优先级越高 (1最高)
        PraiseConfig winner = afterProbCandidates.OrderBy(config => config.Priority).First();

        string finalIds = string.Join(", ", afterProbCandidates.Select(c => $"ID:{c.FeedbackID}(优先:{c.Priority})"));
        logSb.AppendLine($"  进入最终仲裁池: [{finalIds}]");
        logSb.AppendLine($"  <color=#FFFF00>👑 胜出者: ID {winner.FeedbackID} (将播放样式: {winner.BannerStyle})</color>");

        Debug.Log(logSb.ToString()); // 统一打印出这篇长长的报告
        // 5. 记录触发时间，并返回赢家
        _lastPraiseTriggerTimes[winner.FeedbackID] = currentTime;
        // 👇 更新全局表现层锁的时间
        // _lastGlobalPraiseTime = currentTime;
        return winner;
    }

    /// <summary>
    /// 根据配置表硬编码判断条件。
    /// 规则表说明 (拼字玩法配置表 - Praise)：
    /// ID 1 (样式一/大拇指) - 第一次艰难答对：关卡内解开第一个词，同时满足：1.该词的初始字=2；2.答对之前，判断次数>=2次；（不论判断哪个词）
    /// ID 2 (样式一/大拇指) - 第一次轻松答对：关卡内解开第一个词，同时满足：1.该词的初始字=2；2.答对之前，判断次数<=1；（不论判断哪个词）
    /// ID 3 (样式一/大拇指) - 第一次答对难的词：关卡内解开第一个词，且该词的初始字<=1；
    /// ID 4 (样式二/两个大拇指) - 盲答对：存在某个词，这个词不是关卡内解开的第一个词，且无初始字，并且一次性填对（这个词没有判定过错误）；
    /// ID 5 (样式三/鼓掌) - 反复试错答对：存在某个词，这个词不是关卡内解开的第一个词，连续答错次数>=X(X=3)，且之后答对的也是这个词；
    /// ID 6 (样式四/金色光效) - 临界过关：玩家答对一个词之后，只剩下最后一个词；
    /// ID 7 (长横幅颜色一) - 2连击：连击达2次；
    /// ID 8 (长横幅颜色二) - 5连击：连击达5次；
    /// ID 9 (长横幅颜色三) - 8连击：连击达8次；
    /// ID 10 (长横幅颜色四) - >=11连击：连击达11次及以上。
    /// </summary>
    private bool IsConditionMet(int feedbackID, PraiseContext context, out string reason)
    {
        reason = "";
        switch (feedbackID)
        {
            case 1: // 第一次艰难答对
                if (!context.IsFirstWord)
                {
                    reason = "必须是本关解开的首个词";
                    return false;
                }

                if (context.InitialLettersCount != 2)
                {
                    reason = $"要求初始字=2 (当前:{context.InitialLettersCount})";
                    return false;
                }

                // if (context.ErrorsOnThisWord < 2)
                if (context.TotalErrorsInLevel < 2)
                {
                    reason = $"要求全局累计错误>=2 (当前:{context.TotalErrorsInLevel})";
                    return false;
                }

                reason = "满足: 首词 且 初始字=2 且 错误>=2";
                return true;

            case 2: // 第一次轻松答对
                if (!context.IsFirstWord)
                {
                    reason = "必须是本关解开的首个词";
                    return false;
                }

                if (context.InitialLettersCount != 2)
                {
                    reason = $"要求初始字=2 (当前:{context.InitialLettersCount})";
                    return false;
                }

                if (context.TotalErrorsInLevel > 1)
                {
                    reason = $"要求全局累计错误<=1 (当前:{context.TotalErrorsInLevel})";
                    return false;
                }

                reason = "满足: 首词 且 初始字=2 且 几乎没错";
                return true;

            case 3: // 第一次答对难的词
                if (!context.IsFirstWord)
                {
                    reason = "必须是本关解开的首个词";
                    return false;
                }

                if (context.InitialLettersCount > 1)
                {
                    reason = $"要求初始字<=1 (当前:{context.InitialLettersCount})";
                    return false;
                }

                reason = "满足: 首词 且 初始字<=1 的难词";
                return true;

            case 4: // 盲答对
                if (context.IsFirstWord)
                {
                    reason = "不能是本关首个词";
                    return false;
                }

                if (context.InitialLettersCount != 0)
                {
                    reason = $"要求无初始字 (当前:{context.InitialLettersCount})";
                    return false;
                }

                if (context.ErrorsOnThisWord != 0)
                {
                    reason = $"要求一次答对零失误 (当前错误:{context.ErrorsOnThisWord})";
                    return false;
                }

                reason = "满足: 非首词 且 全空盲答对 且 零失误";
                return true;

            case 5: // 反复试错答对 (X=3)
                if (context.IsFirstWord)
                {
                    reason = "不能是本关首个词";
                    return false;
                }

                if (context.ErrorsOnThisWord < 3)
                {
                    reason = $"要求死磕连续试错>=3次 (当前:{context.ErrorsOnThisWord})";
                    return false;
                }

                reason = "满足: 非首词 且 反复试错后答对";
                return true;

            case 6: // 临界过关
                if (context.WordsRemaining != 1)
                {
                    reason = $"要求只剩最后1个词 (当前剩余:{context.WordsRemaining})";
                    return false;
                }

                reason = "满足: 临界过关 (仅剩最后1词)";
                return true;

            // 连击类判定
            case 7:
                if (context.CurrentCombo != 2)
                {
                    reason = $"要求恰好2连击 (当前:{context.CurrentCombo})";
                    return false;
                }

                reason = "满足: 2连击";
                return true;
            case 8:
                if (context.CurrentCombo != 5)
                {
                    reason = $"要求恰好5连击 (当前:{context.CurrentCombo})";
                    return false;
                }

                reason = "满足: 5连击";
                return true;
            case 9:
                if (context.CurrentCombo != 8)
                {
                    reason = $"要求恰好8连击 (当前:{context.CurrentCombo})";
                    return false;
                }

                reason = "满足: 8连击";
                return true;
            case 10:
                if (context.CurrentCombo < 11)
                {
                    reason = $"要求>=11连击 (当前:{context.CurrentCombo})";
                    return false;
                }

                reason = "满足: >=11连击";
                return true;

            default:
                reason = "未知的反馈ID";
                return false;
        }
    }

    /// <summary>
    /// 供鼓励系统使用：根据刚刚完成的成语字符串，反查它在关卡初始状态下有几个固定字
    /// </summary>
    public int GetPhraseInitialCountByWord(string phrase)
    {
        if (CurrStageInfo == null || CurrStageInfo.PhraseGroups == null)
            return 0;

        foreach (var group in CurrStageInfo.PhraseGroups)
        {
            // 将组内字块的 letter 拼接成完整词组
            string groupPhrase = string.Join("", group.chesspieces.Select(p => p.letter));

            // 如果匹配到了玩家刚刚填对的词
            if (groupPhrase == phrase)
            {
                // 统计该组在初始配置中，状态为 Default (初始固定显示) 的字数
                return group.chesspieces.Count(p => p.isInitialFixed);
            }
        }

        return 0; // 兜底
    }

    #endregion

    #region 开局激励横幅

    /// <summary>
    /// 评估并获取当前关卡的激励类型 (对应配置表的 LevelType)
    /// </summary>
    public int GetEnterLevelType(int stageIndex, ChessStageInfo stageInfo)
    {
        // 1. 获取基础难度
        LevelModes mode = GetLevelDifficultyMode(stageIndex);
        // 2. 获取各类机制状态
        bool hasIce = CheckIceMechanic(stageIndex, out _, out int iceDegree);
        bool hasFlower = CheckFlowerMechanic(stageIndex, out _, out _);
        bool hasLeaf = CheckLeafMechanic(stageIndex, out _);

        // 检查是否有长度 >= 7 的成语/词组
        bool hasLongWord = stageInfo != null && stageInfo.PhraseGroups.Any(g => g.chesspieces.Count >= 7);
        
        // bool hasEmoji = false; // 是否为 Emoji 关卡，请替换为你的真实判断
        bool hasEmoji = stageInfo != null && stageInfo.Puzzles.Any(p => p.isEmoji);
        bool isNormalGold = CheckGoldMechanic(stageIndex, out _,out _); // 是否为普通金币关，请替换为你的真实判断
        bool hasMemory = CheckMemoryMechanic(stageIndex, out _);

        // ================= 开始按图纸优先级进行排他性仲裁 =================

        // 类型 8: 困难/极难 + 重度冰块(假设Degree为2) + 存在长度>=7的词
        if ((mode == LevelModes.Hard || mode == LevelModes.ExtraHard) && hasIce && iceDegree == 2 && hasLongWord)
            return 8;

        // 类型 6: 记忆机制
        if (hasMemory) return 6;

        // 类型 3: emoji关卡
        if (hasEmoji) return 3;

        // 类型 7: 普通金币关
        if (isNormalGold) return 7;

        // 类型 5: 关卡中【只】出现了花朵元素 (不管困难还是普通)
        if (hasFlower && !hasIce && !hasLeaf) return 5;

        // 类型 4: 普通关中的叶子元素关卡
        if (mode == LevelModes.Normal && hasLeaf) return 4;

        // 类型 2: 极难 (前面已经排除了5、6、8，直接返回)
        if (mode == LevelModes.ExtraHard) return 2;

        // 类型 1: 困难 (前面已经排除了5、6、8，直接返回)
        if (mode == LevelModes.Hard) return 1;

        // 类型 0: 普通关兜底 (前面已自然排除了3、4、5、6、7)
        return 0;
    }
    /// <summary>
    /// 获取当前关卡所有适用的关前激励类型（按优先级从高到低排序）
    /// 核心修复：用于在高级横幅未命中概率时，自动向下兼容降级展示低级横幅！
    /// </summary>
    public List<int> GetAllValidEnterLevelTypes(int stageIndex, ChessStageInfo stageInfo)
    {
        List<int> validTypes = new List<int>();
        
        LevelModes mode = GetLevelDifficultyMode(stageIndex);
        bool hasIce = CheckIceMechanic(stageIndex, out _, out int iceDegree);
        bool hasFlower = CheckFlowerMechanic(stageIndex, out _, out _);
        bool hasLeaf = CheckLeafMechanic(stageIndex, out _);
        
        bool hasLongWord = stageInfo != null && stageInfo.PhraseGroups.Any(g => g.chesspieces.Count >= 7);
        bool hasEmoji = stageInfo != null && stageInfo.Puzzles.Any(p => p.isEmoji);
        bool isGoldLevel = CheckGoldMechanic(stageIndex, out _, out bool isGrandSlam);
        bool isNormalGoldBanner = isGoldLevel && !isGrandSlam; // 只有普通金币才算作 Type 7
        bool hasMemory = CheckMemoryMechanic(stageIndex, out _);

        // 优先级严格按你原本的顺序依次压入队列
        if ((mode == LevelModes.Hard || mode == LevelModes.ExtraHard) && hasIce && iceDegree == 2 && hasLongWord)
            validTypes.Add(8);
        if (hasMemory) validTypes.Add(6);
        if (hasEmoji) validTypes.Add(3);
        if (isNormalGoldBanner) validTypes.Add(7);
        if (hasFlower && !hasIce && !hasLeaf) validTypes.Add(5);
        if (mode == LevelModes.Normal && hasLeaf) validTypes.Add(4);
        if (mode == LevelModes.ExtraHard) validTypes.Add(2);
        if (mode == LevelModes.Hard) validTypes.Add(1);
        
        // 兜底普通关卡
        validTypes.Add(0);

        return validTypes;
    }
    /// <summary>
    /// 仲裁并获取当前关卡适用的关前激励配置。如果没有或不满足条件，则返回 null。
    /// </summary>
    public EnterStimulateResult? GetValidEnterStimulate()
    {
        System.Text.StringBuilder logSb = new System.Text.StringBuilder();
        logSb.AppendLine("<color=#00FFFF>【关前激励 (EnterStimulate) 仲裁报告】</color>");
        // 1. 拦截：判断是否是首次进入 (断线重连、杀进程恢复时不弹)
        if (CurrStageData == null || !IsFirstEnterStage)
        {
            logSb.AppendLine(
                $"<color=#FF0000>[排查拦截] 被门卫拦截！CurrStageData为空? {CurrStageData == null} | 是否首次进入: {IsFirstEnterStage}</color>");
            Debug.Log(logSb.ToString());
            return null;
        }
        int currentStage = CurrStageData.StageId;
        // ==========================================
        // 读取全局存档，验证该关卡是否已经弹过横幅
        // ==========================================
        if (GameDataManager.Instance.OverallRank.HasShownEnterBanner(currentStage))
        {
            logSb.AppendLine($"<color=#FFA500>[排查拦截] 关卡 {currentStage} 历史已经展示过开局激励，退出重进拒绝二次触发！</color>");
            Debug.Log(logSb.ToString());
            return null;
        }
        // // ==========================================
        // // 1.5 拦截：大满贯金币关卡互斥判定！
        // // 如果当前关卡命中了【大满贯金币】特殊机制，强制取消关前横幅展示
        // // ==========================================
        // CheckGoldMechanic(CurrStageData.StageId, out _, out bool isGrandSlam);
        // if (isGrandSlam)
        // {
        //     logSb.AppendLine(
        //         $"<color=#FFA500>[排查拦截] 关卡:{CurrStageData.StageId} 触发了【大满贯金币机制】，规则互斥，强制取消关前横幅展示！</color>");
        //     Debug.Log(logSb.ToString());
        //     return null;
        // }
        // 2. 统一获取存档数据引用
        var lastEnterStimulateTimes = GameDataManager.Instance.OverallRank.LastEnterStimulateTimes;
        var textLoopIndices = GameDataManager.Instance.OverallRank.TextLoopIndices;
        var emojiLoopIndices = GameDataManager.Instance.OverallRank.EmojiLoopIndices;
 
        int lifeDays = 0;
        if (!string.IsNullOrEmpty(GameDataManager.Instance.UserData.firstLoginTime) &&
            DateTime.TryParse(GameDataManager.Instance.UserData.firstLoginTime, out var firstLoginDate))
        {
            lifeDays = (DateTime.Now.Date - firstLoginDate.Date).Days + 1;
        }
        float currentTime = Time.time;
        List<int> validLevelTypes = GetAllValidEnterLevelTypes(currentStage, CurrStageInfo);
        logSb.AppendLine($"[输入上下文] 关卡:{currentStage} | 适用的玩法层级队列:[{string.Join(", ", validLevelTypes)}] | 玩家生命天数:{lifeDays}");
        
        // 🌟开始逐级降级匹配
        foreach (int currentLevelType in validLevelTypes)
        {
            logSb.AppendLine($"\n<color=#FFFF00>--- 开始评估 LevelType: {currentLevelType} ---</color>");
            
            // 3. 初步筛选：匹配基础条件
            var matchedConfigs = new List<EnterStimulateConfig>();
            foreach (var config in EnterStimulateConfigDict.Values)
            {
                if (config.LevelType != currentLevelType) continue;
                if (lifeDays < config.LifeDay)
                {
                    logSb.AppendLine($"  <color=#808080>✖ ID {config.StimulateID}: 天数不足</color>");
                    continue;
                }
                if (currentStage <= config.LevelProgress)
                {
                    logSb.AppendLine($"  <color=#808080>✖ ID {config.StimulateID}: 关卡进度不足</color>");
                    continue;
                }
                if (config.TimeWindow > 0 && lastEnterStimulateTimes.TryGetValue(config.StimulateID, out float lastTime))
                {
                    if (currentTime - lastTime < config.TimeWindow)
                    {
                        logSb.AppendLine($"  <color=#FFA500>✖ ID {config.StimulateID}: CD冷却中</color>");
                        continue;
                    }
                }

                matchedConfigs.Add(config);
                logSb.AppendLine($"  <color=#00FF00>✔ ID {config.StimulateID}: 基础条件匹配成功</color>");
            }

            if (matchedConfigs.Count == 0)
            {
                logSb.AppendLine($"<color=#FF0000>[降级流转] LevelType {currentLevelType} 无匹配规则，降级检查下一级！</color>");
                continue; // 降级！检查下一种低优先级的横幅
            }

            logSb.AppendLine($"[阶段二：概率过滤]");
            // 4. 概率过滤
            var finalCandidates = new List<EnterStimulateConfig>();
            foreach (var config in matchedConfigs)
            {
                if (config.Probability >= 100)
                {
                    finalCandidates.Add(config);
                    logSb.AppendLine($"  <color=#00FF00>✔ ID {config.StimulateID}: 必触发 (概率 100%)</color>");
                }
                else
                {
                    float roll = UnityEngine.Random.Range(0f, 100f);
                    if (roll <= config.Probability)
                    {
                        finalCandidates.Add(config);
                        logSb.AppendLine($"  <color=#00FF00>✔ ID {config.StimulateID}: 概率命中 (Roll={roll:F2} <= 目标={config.Probability})</color>");
                    }
                    else
                        logSb.AppendLine($"  <color=#FFA500>✖ ID {config.StimulateID}: 概率未命中 (Roll={roll:F2} > 目标={config.Probability})</color>");
                }
            }

            // 🌟 最重要的修复：如果高级规则全部没命中概率，不返回 null，而是 Continue 降级！
            if (finalCandidates.Count == 0)
            {
                logSb.AppendLine($"<color=#FF0000>[降级流转] LevelType {currentLevelType} 所有规则均被概率击杀，向下降级寻找保底！</color>");
                continue; 
            }

            logSb.AppendLine($"[阶段三：优先级仲裁]");
            EnterStimulateConfig winner = finalCandidates.OrderBy(c => c.Priority).First();
            string finalIds = string.Join(", ", finalCandidates.Select(c => $"ID:{c.StimulateID}(优先:{c.Priority})"));
            logSb.AppendLine($"  进入最终池: [{finalIds}]");
            logSb.AppendLine($"  <color=#FFFF00>👑 胜出者: ID {winner.StimulateID} (将播放样式: {winner.BannerType})</color>");

            lastEnterStimulateTimes[winner.StimulateID] = currentTime;
            
            string finalEmoji = "";
            string finalTextKey = "";
            int currentTextIdx = 0;
            int currentEmojiIdx = 0;
            
            if (winner.TextLoop != null && winner.TextLoop.Length > 0)
            {
                currentTextIdx = textLoopIndices.GetValueOrDefault(winner.StimulateID, 0);
                finalTextKey = winner.TextLoop[currentTextIdx % winner.TextLoop.Length]; 
                textLoopIndices[winner.StimulateID] = currentTextIdx + 1; 
            }
            
            if (winner.Emojis != null && winner.Emojis.Length > 0)
            {
                currentEmojiIdx = emojiLoopIndices.GetValueOrDefault(winner.StimulateID, 0);
                finalEmoji = winner.Emojis[currentEmojiIdx % winner.Emojis.Length];
                emojiLoopIndices[winner.StimulateID] = currentEmojiIdx + 1;
            }

            logSb.AppendLine($"[最终交付] 文本Key:{finalTextKey} (Idx:{currentTextIdx}) | 图标:{finalEmoji} (Idx:{currentEmojiIdx})");
            Debug.Log(logSb.ToString());
            GameDataManager.Instance.OverallRank.MarkEnterBannerShown(currentStage);
            // 一旦有胜出者，立刻返回，不再往下降级！
            return new EnterStimulateResult
            {
                LevelType = winner.LevelType,
                BannerType = winner.BannerType,
                Emoji = finalEmoji,
                TextKey = finalTextKey
            };
        }
        
        logSb.AppendLine("<color=#FF0000>[仲裁彻底失败] 遍历了所有适用的玩法层级，全部阵亡！无横幅可展示。</color>");
        Debug.Log(logSb.ToString());
        return null;
    }

    #endregion

    #region 获取当前关卡的玩法

    /// <summary>
    /// 获取当前关卡玩法的唯一分类 ID (用于 UI 展示不同的关卡图标)
    /// </summary>
    public int GetLevelGameplayID(int stageIndex)
    {
        // 1. 提取关卡基础属性
        LevelModes mode = GetLevelDifficultyMode(stageIndex);
        bool hasIce = CheckIceMechanic(stageIndex, out _, out int iceDegree);
        bool hasFlower = CheckFlowerMechanic(stageIndex, out _, out _);
        bool hasLeaf = CheckLeafMechanic(stageIndex, out _);
        // 判断是否为记忆机制关卡
        bool isMemoryLevel = CheckMemoryMechanic(stageIndex, out _);
        bool isEmojiLevel = false;
        int actualStageId = CalculateActualStageId(stageIndex);
        // ★ 预告要与玩家实际会看到的关卡一致：按标签取变体包（只读查询，不污染进关缓存）
        ChessLevelConf nextConf = AbilityPackRouter.PeekConf(actualStageId, out _) ?? PackInfos.Get(actualStageId);
        if (nextConf != null)
        {
            // 判断是否含有 Emoji (只要配置表里的 emoji 字符串不为空)
            if (!string.IsNullOrEmpty(nextConf.emoji)) 
                isEmojiLevel = true;
            
            // 顺手兜底：如果策划在 elem 里强制写死了冰块和花朵，这里也必须识别出来显示对应图标
            if (!string.IsNullOrEmpty(nextConf.elem))
            {
                if (nextConf.elem.Contains(",8") || nextConf.elem.Contains(",9")) hasIce = true;
                if (nextConf.elem.Contains(",3")) hasFlower = true;
            }
        }
        
        // ==========================================
        // 3. 权重仲裁 (越靠前优先级越高)
        // ==========================================
        // 【次优先级】：基础难度区分
        if (mode == LevelModes.ExtraHard) return 2; // 极难关卡
        if (mode == LevelModes.Hard) return 1; // 困难关卡
        
        // 【最高优先级】：特殊玩法机制
        if (isMemoryLevel) return 3; // 记忆关卡
        if (hasIce) return 4; // 冰块关卡
        if (hasFlower) return 5; // 花朵关卡
        if (hasLeaf) return 6; // 树叶关卡
        if (isEmojiLevel) return 7; // emoji关卡
        
        // [权重 0] 普通关卡 (兜底)
        return 0;
    }

    #endregion

    #region 机制解锁预告 (UI提示)

    /// <summary>
    /// 「第一个配了 emoji 的关卡」缓存：
    ///   -1 = 还没算过；
    ///    0 = 整张关卡表都没有 emoji（此时不展示 Emoji 解锁预告）；
    ///   &gt;0 = 首个 emoji 关卡号。
    /// 以前全表没配 emoji 时兜底成 9999，会让第 2 关之后的每次结算都显示
    /// 「还差 9999-当前关 关解锁 Emoji」（第 3 关即 9996），而且因为 currentStage &lt; 9999 恒成立，
    /// 后面 冰块 / 记忆 / 叶子 / 花朵 的预告永远走不到。
    /// </summary>
    private static int _firstEmojiLevel = -1;

    /// <summary>关卡包（A/B 词库）重新加载后清一次缓存，避免沿用上一套表算出来的结果。</summary>
    public static void ResetMechanicUnlockCache()
    {
        _firstEmojiLevel = -1;
    }

    /// <summary>
    /// 获取下一个即将解锁的机制提示信息 (供大厅/关卡入口 UI 调用)
    /// </summary>
    /// <param name="currentStage">玩家当前准备挑战的关卡 (如通关了第1关，此时传入2)</param>
    /// <returns>返回多语言 Key 和剩余关卡数。如果返回 null 说明没有需要预告的机制。</returns>
    public (string textKey, int remainCount)? GetNextMechanicUnlockHint(int currentStage)
    {
        // 关卡包还没加载完时不猜（否则会把「没有 emoji」这个结论缓存下来）
        if (PackInfos == null) return null;

        // 按照配置表解锁顺序依次判断
        // "第N关通关" 意味着当前关卡 currentStage >= N + 1
        if (_firstEmojiLevel == -1)
        {
            _firstEmojiLevel = 0;

            // 遍历关卡配置，找到第一个配了 emoji 字符串的关卡
            for (int i = 1; i <= PackInfos.PackInfos.Count; i++)
            {
                var conf = PackInfos.Get(i);
                if (conf == null) break; // 读到底了
                if (!string.IsNullOrEmpty(conf.emoji))
                {
                    _firstEmojiLevel = i;
                    break;
                }
            }

            if (_firstEmojiLevel == 0)
                Debug.LogWarning("[解锁预告] 关卡表里没有任何 emoji 关卡（ChessPackInfo.emoji 全为空），" +
                                 "Emoji 解锁预告不再展示；冰块/记忆/叶子/花朵的预告可正常显示");
        }

        // 1. Emoji (展示条件：第1关通关 -> currentStage >= 2)
        // 注意：需要确保你的配置系统里有 EmojiConfig 并能获取到 FirstLevel
        if (_firstEmojiLevel > 0 && currentStage >= 2 && currentStage < _firstEmojiLevel)
        {
            return ("UnlockEmoji", _firstEmojiLevel - currentStage);
        }

        // 2. 冰块 (展示条件：第3关通关 -> currentStage >= 4)
        if (currentStage >= 4 && IceConfig != null && IceConfig.IsOpen && currentStage < IceConfig.FirstLevel)
        {
            return ("UnlockIce", IceConfig.FirstLevel - currentStage);
        }

        // 3. 记忆机制 (展示条件：第9关通关 -> currentStage >= 10)
        if (currentStage >= 10 && MemoryConfig != null && currentStage < MemoryConfig.FirstLevel)
        {
            return ("UnlockMemory", MemoryConfig.FirstLevel - currentStage);
        }

        // 4. 叶子 (展示条件：第15关通关 -> currentStage >= 16)
        if (currentStage >= 16 && LeafConfig != null && LeafConfig.IsOpen && currentStage < LeafConfig.FirstLevel)
        {
            return ("UnlockLeaf", LeafConfig.FirstLevel - currentStage);
        }

        // 5. 花朵 (展示条件：第55关通关 -> currentStage >= 56)
        if (currentStage >= 56 && FlowerConfig != null && FlowerConfig.IsOpen && currentStage < FlowerConfig.FirstLevel)
        {
            return ("UnlockFlower", FlowerConfig.FirstLevel - currentStage);
        }

        // 当前没有任何需要解锁的机制预告
        return null;
    }
   
    #endregion

    /// <summary>
    /// 检查当前关卡是否展示【记忆机制】(雷达扫描)
    /// </summary>
    /// <param name="stageIndex">当前关卡ID</param>
    /// <param name="isFirstTime">是否为首次遇到(用于触发新手引导)</param>
    public bool CheckMemoryMechanic(int stageIndex, out bool isFirstTime)
    {
        isFirstTime = false;

        // 1. 配置判空与总开关检查
        if (MemoryConfig == null)
        {
            Debug.LogWarning($"[记忆雷达机制检查] 关卡: {stageIndex} | 结果: 不触发 | 原因: MemoryConfig 为空");
            return false;
        }

        // 若后续需要开启总开关注释，可直接恢复此处
        /*
        if (!MemoryConfig.IsOpen)
        {
            Debug.Log($"[记忆雷达机制检查] 关卡: {stageIndex} | 结果: 不触发 | 原因: 配置总开关 MemoryConfig.IsOpen 为 false");
            return false;
        }
        */

        // 2. 首开关卡阈值判定
        if (stageIndex < MemoryConfig.FirstLevel)
        {
            Debug.Log(
                $"[记忆雷达机制检查] 关卡: {stageIndex} | 结果: 不触发 | 原因: 当前关卡小于首开门槛 (FirstLevel: {MemoryConfig.FirstLevel})");
            return false;
        }

        // 3. 命中规则判定
        bool hasMechanic = false;
        string matchReason = string.Empty;

        if (stageIndex == MemoryConfig.FirstLevel)
        {
            hasMechanic = true;
            matchReason = $"命中首次解锁关卡 (FirstLevel: {MemoryConfig.FirstLevel})";
        }
        else if (MemoryConfig.CycleLevels != null && MemoryConfig.CycleLevels.Count > 0)
        {
            int unitDigit = stageIndex % 10;
            if (MemoryConfig.CycleLevels.Contains(unitDigit))
            {
                hasMechanic = true;
                matchReason =
                    $"命中循环周期尾数 (个位数: {unitDigit}, CycleLevels: [{string.Join(", ", MemoryConfig.CycleLevels)}])";
            }
            else
            {
                matchReason =
                    $"未匹配循环尾数 (个位数: {unitDigit}, CycleLevels: [{string.Join(", ", MemoryConfig.CycleLevels)}])";
            }
        }
        else
        {
            matchReason = "CycleLevels 列表为空或未配置，且不等于首发关卡";
        }

        // 4. 最终结果结算与引导判定
        if (hasMechanic)
        {
            // 假设记忆机制的新手引导ID为 9
            const int memoryTutorialId = 9;
            bool hasGuided = GameDataManager.Instance.UserData.ChessTutorialProgress.ContainsKey(memoryTutorialId) &&
                             GameDataManager.Instance.UserData.ChessTutorialProgress[memoryTutorialId];

            isFirstTime = !hasGuided;

            Debug.Log(
                $"<color=#00FF00>[记忆雷达机制检查] 关卡: {stageIndex} | 结果: 触发成功 | 命中原因: {matchReason} | 引导完成状态: {hasGuided} (isFirstTime: {isFirstTime})</color>");
            return true;
        }

        Debug.Log($"[记忆雷达机制检查] 关卡: {stageIndex} | 结果: 不触发 | 原因: {matchReason}");
        return false;
    }

    /// <summary>
    /// 检查当前关卡是否展示【金币机制】
    /// </summary>
    public bool CheckGoldMechanic(int stageIndex, out bool isFirstTime, out bool isGrandSlam)
    {
        isFirstTime = false;
        isGrandSlam = false;
    
        // 1. 安全检查，确保当前关卡数据存在
        if (GoldCoverConfig == null || !GoldCoverConfig.IsOpen) return false;
        if (stageIndex < GoldCoverConfig.FirstLevel) return false;
        
        // 假设金币机制的新手引导ID为 10
        bool hasGuided = GameDataManager.Instance.UserData.ChessTutorialProgress.ContainsKey(10) &&
                         GameDataManager.Instance.UserData.ChessTutorialProgress[10];
        isFirstTime = !hasGuided;
        
        // ==========================================
        // 核心修复：彻底封死多重计算漏洞！
        // 判定依据：如果当前正在运行的关卡数据 (CurrStageData) 存在，
        // 并且你要查询的 stageIndex 正好是当前这一关 (说明你在局内，或者大厅准备进)，
        // 并且这关的命运已经结算过了 (HasEvaluatedGold = true)！
        // 那么不管是谁调用的，直接读取存档结果返回，坚决不再掷第二次骰子！
        // ==========================================
        if (CurrStageData != null && CurrStageData.StageId == stageIndex && CurrStageData.HasEvaluatedGold)
        {
            isGrandSlam = CurrStageData.IsGrandSlamGold;
            return CurrStageData.IsGoldLevel;
        }
        
        // ==========================================
        // 保护大厅结算页的“只读预判”！
        // 如果要查的不是当前关卡（比如结算页在查下下一关的情况），并且没有任何本局数据，判定为只读模式！
        // ==========================================
        
        bool isPreview = (CurrStageData == null || CurrStageData.StageId != stageIndex);
        if (!isPreview && GameDataManager.Instance.OverallRank.HasClaimedGoldInStage(stageIndex))
        {
            if (CurrStageData != null)
            {
                CurrStageData.IsGoldLevel = false;
                CurrStageData.IsGrandSlamGold = false;
                CurrStageData.HasEvaluatedGold = true;
            }
            Debug.Log($"<color=#FF0000>[金币机制防刷]</color> 关卡: {stageIndex} | 拦截: 非首次挑战本关，没收金币生成资格");
            return false;
        }
        bool isGoldLevel = false;
        LevelModes mode = GetLevelDifficultyMode(stageIndex);
        string matchReason = ""; // 用于收集单行打印日志的详细原因
        // ==========================================
        // 1. 特殊金币关 (大满贯) 逻辑判定
        // 触发条件：15关(含)之后，且必须为困难或极难关卡
        // ==========================================
        if (stageIndex >= 15 && (mode == LevelModes.Hard || mode == LevelModes.ExtraHard))
        {
            float p = CalculateSpecialGoldProbability(mode, out float baseProb, out float forceC, out float demandD);
            float randomVal = UnityEngine.Random.value; // 生成 0.0 到 1.0 的随机数
            matchReason = ($"<color=#00FFFF>[金币概率运算]</color> 关卡:{stageIndex} | 模式:{mode} | 基础概率:{baseProb} | 逼迫系数C:{forceC} | 需求系数D:{demandD} | 最终概率P:{p:F3} | 掷骰结果:{randomVal:F3}");
            if (randomVal <= p)
            {
                // 触发特殊金币关
                isGrandSlam = true;
                isGoldLevel = true;
                // 触发后，将逼迫系数 C 重置为 0
                if (!isPreview)
                {
                    GameDataManager.Instance.OverallRank.SpecialGoldForceC = 0f;

                    // 如果是极难关，标记"第一次极难必出"已被消耗
                    if (mode == LevelModes.ExtraHard)
                    {
                        GameDataManager.Instance.OverallRank.HasTriggeredFirstExtraHardGold = true;
                    }
                    matchReason += $" 大满贯触发成功 (概率P:{p:F2}, C已清零)";
                }
            }
            else
            {
                // 只有“这辈子第一次玩这关”没抽中大满贯时，才给 +0.05 补偿！
                // 防止玩家通过反复消耗体力“退出重进”来恶意白嫖保底概率
                if (!isPreview && IsFirstEnterStage)
                {
                    // 未触发，逼迫系数 C 累加 0.05
                    GameDataManager.Instance.OverallRank.SpecialGoldForceC += 0.05f;
                    matchReason += $" 大满贯未触发 (概率P:{p:F2}, 骰子:{randomVal:F2}, 首次挑战补偿C增加至:{GameDataManager.Instance.OverallRank.SpecialGoldForceC:F2})";
                }
                else
                {
                    matchReason += $" 大满贯未触发 (概率P:{p:F2}, 骰子:{randomVal:F2}, 重复挑战不增加补偿)";
                }
            }
        }
        
        // ==========================================
        // 2. 普通金币关 逻辑判定
        // 触发条件：首次13关；后续逢3和8的关卡
        // ==========================================
        if (!isGoldLevel) // 若已被特殊金币关截胡，则跳过普通判定
        {
            bool isOrdinaryGoldMatched = false;
            if (stageIndex == GoldCoverConfig.FirstLevel)
            {
                isOrdinaryGoldMatched = true;
            }
            else if (GoldCoverConfig.CycleLevels != null && GoldCoverConfig.CycleLevels.Count > 0)
            {
                int unitDigit = stageIndex % 10;
                if (GoldCoverConfig.CycleLevels.Contains(unitDigit))
                {
                    isOrdinaryGoldMatched = true;
                }
                
            }
            if (isOrdinaryGoldMatched)
            {
                // 互斥检查：万一配置冲突，优先出现花骨朵或叶子，绝对不出普通金币
                bool hasFlower = CheckFlowerMechanic(stageIndex, out _, out _);
                bool hasLeaf = CheckLeafMechanic(stageIndex, out _);

                if (hasFlower || hasLeaf)
                {
                    matchReason += $" 规则互斥降级 (被花朵或树叶顶替)";
                    isGoldLevel = false;
                    isGrandSlam = false;
                }
                else
                {
                    matchReason += " 命中配置表普通金币轮询";
                    isGrandSlam = false;
                    isGoldLevel = true;
                }
            }
        }
        // ==========================================
        //  3. 状态烘焙：运算完毕，立刻将结果写入本关存档，永久封死大门
        // ==========================================
        if (!isPreview && CurrStageData != null)
        {
            CurrStageData.IsGoldLevel = isGoldLevel;
            CurrStageData.IsGrandSlamGold = isGrandSlam;
            CurrStageData.HasEvaluatedGold = true;
            CurrStageData.SaveToFile(); // 立刻存盘，防止玩家在此刻杀进程重置命运
            if (isGoldLevel)
            {
                GameDataManager.Instance.OverallRank.MarkStageGoldGenerated(stageIndex);
            }
        }
        if (isGoldLevel)
        {
            string modeDesc = isGrandSlam ? "特殊金币关(全盘待填字)" : "普通金币关(配置表)";
            Debug.Log($"<color=#FFD700>[金币机制检查]</color> 关卡: {stageIndex} | 结果: 触发成功 | 模式: <color=#FFA500>{modeDesc}</color> | 详情: {matchReason}");
        }
        else
        {
            // 没触发金币时，只在控制台留下一条普通痕迹，不刷屏
            Debug.Log($"[金币机制检查] 关卡: {stageIndex} | 结果: 不触发 | 详情: {(string.IsNullOrEmpty(matchReason) ? "未命中任何配置" : matchReason)}");
        }
        return isGoldLevel;
    }
    
    /// <summary>
    /// 根据公式计算特殊金币关的触发概率 P
    /// 公式：P = 基础概率 + 逼迫系数C × 需求系数D
    /// </summary>
    private float CalculateSpecialGoldProbability(LevelModes mode, out float baseProb, out float forceC, out float demandD)
    {
        int currentGold = GameDataManager.Instance.UserData.Gold;
    
        // 1. 获取基础概率
        baseProb = 0f;
        if (mode == LevelModes.Hard) 
        {
            baseProb = 0.05f;
        }
        else if (mode == LevelModes.ExtraHard)
        {
            bool isFirstExtraHard = !GameDataManager.Instance.OverallRank.HasTriggeredFirstExtraHardGold;
            baseProb = isFirstExtraHard ? 1.0f : 0.15f; // 第1次必出(1.0)，非第1次(0.15)
        }

        // 2. 获取逼迫系数 C
        forceC = GameDataManager.Instance.OverallRank.SpecialGoldForceC;

        // 3. 计算需求系数 D (基于当前持有金币数量)
        demandD = 0f;
        if (currentGold >= 0 && currentGold < 80) demandD = 3f;
        else if (currentGold >= 80 && currentGold < 160) demandD = 2f;
        else if (currentGold >= 160 && currentGold < 480) demandD = 1f;
        else if (currentGold >= 480 && currentGold < 1000) demandD = 0.5f;
        else if (currentGold >= 1000) demandD = 0f;

        // 4. 返回最终概率 P
        return baseProb + (forceC * demandD);
    }
    
    #region IQ 激励运行时状态与联合仲裁
    // 记录每个 IQID 上次触发的真实游戏时间 (Time.time)
    private readonly Dictionary<int, float> _lastIQTriggerTimes = new Dictionary<int, float>();

    // 🌟 IQ 连续状态追踪器（跨词状态）
    public int ConsecutiveNoInitialWordsCount { get; set; } = 0; // ID 2：连续答对无初始字成语计数
    public int ConsecutiveLeafWordsCount { get; set; } = 0;      // ID 5：连续答对且伴随收集树叶计数
    public int ConsecutiveIceBreakWordsCount { get; set; } = 0;  // ID 6：连续答对且伴随破冰计数

    /// <summary>
    /// 在 ResetStageState(int stageIndex) 中调用此方法（或直接把内部代码放进 ResetStageState）
    /// </summary>
    public void ResetIQStageState()
    {
        ConsecutiveNoInitialWordsCount = 0;
        ConsecutiveLeafWordsCount = 0;
        ConsecutiveIceBreakWordsCount = 0;
    }

    /// <summary>
    /// 根据成语字符串，获取该词在关卡初始状态下的【待填字数（挖空数）】
    /// </summary>
    public int GetPhrasePendingCountByWord(string phrase)
    {
        if (CurrStageInfo == null || CurrStageInfo.PhraseGroups == null) return 0;

        foreach (var group in CurrStageInfo.PhraseGroups)
        {
            string groupPhrase = string.Join("", group.chesspieces.Select(p => p.letter));
            if (groupPhrase == phrase)
            {
                return group.chesspieces.Count(p => !p.isInitialFixed);
            }
        }
        return 0;
    }
/// <summary>
    /// 每次答对成语时，更新 IQ 激励所需的连续计数器（ID 2, 5, 6）
    /// </summary>
    private void UpdateIQConsecutiveStates(PraiseContext ctx)
    {
        // 🚨 策划核心规则：使用道具导致满足条件的，不触发 IQ 激励，同时打断自然连续计数
        if (ctx.IsFromTool)
        {
            ConsecutiveNoInitialWordsCount = 0;
            ConsecutiveLeafWordsCount = 0;
            ConsecutiveIceBreakWordsCount = 0;
            return;
        }

        // 1. 维护 ID 2：连续答对没有初始字的成语
        if (ctx.InitialLettersCount == 0)
            ConsecutiveNoInitialWordsCount++;
        else
            ConsecutiveNoInitialWordsCount = 0;

        // 2. 维护 ID 5：连续答对成语，且每次答对都伴随收集到一片叶子
        if (ctx.CollectedLeafThisMove)
            ConsecutiveLeafWordsCount++;
        else
            ConsecutiveLeafWordsCount = 0;

        // 3. 维护 ID 6：连续答对成语，且每次答对都伴随破碎冰块
        if (ctx.BrokeIceThisMove)
            ConsecutiveIceBreakWordsCount++;
        else
            ConsecutiveIceBreakWordsCount = 0;
    }

    /// <summary>
    /// 评估单次填词上下文命中的最佳 IQ 激励配置
    /// </summary>
    public IQIncentiveConfig EvaluateIQFeedback(PraiseContext context)
    {
        if (IQConfigDict == null || IQConfigDict.Count == 0)
        {
            Debug.Log("<color=#FF0000>[IQ激励拦截] 字典为空，未能加载到 cyoz_Intelligence 配置表！</color>");
            return null;
        }
        
        // 🚨 铁律：使用道具导致完成，绝对不触发对应的 IQ 激励效果
        if (context.IsFromTool)
        {
            Debug.Log("<color=#808080>[IQ激励拦截] 本次完成由道具触发，跳过 IQ 激励评估。</color>");
            return null;
        }

        System.Text.StringBuilder logSb = new System.Text.StringBuilder();
        logSb.AppendLine("<color=#00FFFF>【局内 IQ 图标激励仲裁报告】</color>");
        logSb.AppendLine($"[上下文] 词语:{context.CompletedPhrase} | 首词:{context.IsFirstWord} | 初始字:{context.InitialLettersCount} | 待填字:{context.PendingLettersCount} | 花遮挡:{context.HadUnbloomedFlower} | 连无初始字:{ConsecutiveNoInitialWordsCount} | 连收叶:{ConsecutiveLeafWordsCount} | 连破冰:{ConsecutiveIceBreakWordsCount} | 切光标:{context.IsManualCursorSwitch} | 撤回重答:{context.IsWithdrawErrorAndSolve}");

        List<IQIncentiveConfig> matchedList = new List<IQIncentiveConfig>();
        float currentTime = Time.time;
        logSb.AppendLine("[基础条件匹配]");
        foreach (var kvp in IQConfigDict)
        {
            var config = kvp.Value;
            if (IsIQConditionMet(config.IQID, context, out string reason))
            {
                // 检查时间窗口冷却 (TimeWindow)
                // if (config.TimeWindow > 0 && _lastIQTriggerTimes.TryGetValue(config.IQID, out float lastTime))
                // {
                //     float passed = currentTime - lastTime;
                //     if (passed < config.TimeWindow)
                //     {
                //         logSb.AppendLine($"  <color=#FFA500>✖ IQID {config.IQID}: 满足条件但处于CD中 (剩余 {config.TimeWindow - passed:F1}s)</color>");
                //         continue;
                //     }
                // }

                matchedList.Add(config);
                logSb.AppendLine($"  <color=#00FF00>✔ IQID {config.IQID} (Priority:{config.Priority}): 匹配成功 ({reason})</color>");
            }
        }

        if (matchedList.Count == 0)
        {
            logSb.AppendLine("<color=#808080>[仲裁中断] 没有任何 IQ 规则满足触发条件，将机会让给普通局内反馈。</color>");
            Debug.Log(logSb.ToString());
            return null;
        }

        // 按 Priority 升序排列（1 为最高优先级）
        IQIncentiveConfig winner = matchedList.OrderBy(c => c.Priority).First();
        _lastIQTriggerTimes[winner.IQID] = currentTime;

        // 若胜出者是终身仅一次的 ID 7 或 ID 8，永久写入存档标记
        // if (winner.IQID == 7)
        // {
        //     HasTriggeredIQ7ThisLevel = true;
        // }
        // else if (winner.IQID == 8)
        // {
        //     HasTriggeredIQ8ThisLevel = true;
        // }

        logSb.AppendLine($"  👑 胜出者: ID {winner.IQID}");
        Debug.Log(logSb.ToString());
        return winner;
    }

    /// <summary>
    /// 严格按照策划表格判定 IQID 1 ~ 8 的触发条件
    /// </summary>
    private bool IsIQConditionMet(int iqID, PraiseContext ctx, out string reason)
    {
        reason = "";
        switch (iqID)
        {
            case 1: // 词中有花骨朵遮住的情况下，将词答对
                if (ctx.HadUnbloomedFlower)
                {
                    reason = "词中存在未绽放的花骨朵遮挡并成功答对";
                    return true;
                }
                return false;

            case 2: // 连续答对两个没有初始字的成语 (逢2的倍数触发)
                if (ConsecutiveNoInitialWordsCount > 0 && ConsecutiveNoInitialWordsCount % 2 == 0)
                {
                    reason = $"连续答对两个无初始字成语 (当前连数:{ConsecutiveNoInitialWordsCount})";
                    return true;
                }
                return false;

            case 3: // 关卡内解开第一个词，且该词的初始字<=1 且 待填字>4
                if (ctx.IsFirstWord && ctx.InitialLettersCount <= 1 && ctx.PendingLettersCount > 4)
                {
                    reason = $"首词 且 初始字({ctx.InitialLettersCount})<=1 且 待填字({ctx.PendingLettersCount})>4";
                    return true;
                }
                return false;

            case 4: // 盲答对某个词，这个词不是关内解开的第一个词，这个词没有初始字且待填字>4（且零失误一次填对）
                if (!ctx.IsFirstWord && ctx.InitialLettersCount == 0 && ctx.PendingLettersCount > 4 && ctx.ErrorsOnThisWord == 0)
                {
                    reason = $"非首词盲答零失误 且 无初始字 且 待填字({ctx.PendingLettersCount})>4";
                    return true;
                }
                return false;

            case 5: // 连续答对成语，且每次答对都伴随收集到一片叶子，每次形成 三连 和 六连 时
                if (ConsecutiveLeafWordsCount > 0 && (ConsecutiveLeafWordsCount % 3 == 0))
                {
                    reason = $"伴随收叶连续答对形成 {ConsecutiveLeafWordsCount} 连 (3/6连倍数)";
                    return true;
                }
                return false;

            case 6: // 连续答对成语，且每次答对都伴随破碎冰块，每次形成 三连 和 六连 时
                if (ConsecutiveIceBreakWordsCount > 0 && (ConsecutiveIceBreakWordsCount % 3 == 0))
                {
                    reason = $"伴随破冰连续答对形成 {ConsecutiveIceBreakWordsCount} 连 (3/6连倍数)";
                    return true;
                }
                return false;

            case 7: // 第一次完成特殊操作（只会出现一次）：主动切光标，并且切了光标后，答对该成语
                if (!GameDataManager.Instance.OverallRank.HasTriggeredIQ7_SwitchCursor && ctx.IsManualCursorSwitch)
                // if (!HasTriggeredIQ7ThisLevel && ctx.IsManualCursorSwitch)
                {
                    reason = "首次主动切换光标并直接答对该词";
                    return true;
                }
                return false;

            case 8: // 第一次完成特殊操作（只会出现一次）：某成语填了错误字，玩家主动撤回，再重新答对该成语（中间没有答对其他成语）
                if (!GameDataManager.Instance.OverallRank.HasTriggeredIQ8_WithdrawError && ctx.IsWithdrawErrorAndSolve)
                // if (!HasTriggeredIQ8ThisLevel && ctx.IsWithdrawErrorAndSolve)
                {
                    reason = "首次填错后主动撤回并直接重新答对该词";
                    return true;
                }
                return false;

            default:
                return false;
        }
    }

    /// <summary>
    /// 按顺序循环提取胜出规则的 IQStyle 图标与 ArtisticLoop 美术字文案
    /// </summary>
    private IQTriggerResult BuildIQTriggerResult(IQIncentiveConfig winner)
    {
        var overallRank = GameDataManager.Instance.OverallRank;

        // 🌟 仅在最终仲裁胜出、确认播放时消耗终身次数并立即落盘
        if (winner.IQID == 7 && !overallRank.HasTriggeredIQ7_SwitchCursor)
        {
            overallRank.HasTriggeredIQ7_SwitchCursor = true;
        }
        else if (winner.IQID == 8 && !overallRank.HasTriggeredIQ8_WithdrawError)
        {
            overallRank.HasTriggeredIQ8_WithdrawError = true;
        }

        var styleIndices = overallRank.IQStyleLoopIndices;
        var artIndices = overallRank.IQArtisticLoopIndices;
        
        string iconStyle = "IQ01";
        if (winner.IQStyle != null && winner.IQStyle.Length > 0)
        {
            int idx = styleIndices.GetValueOrDefault(winner.IQID, 0);
            iconStyle = winner.IQStyle[idx % winner.IQStyle.Length];
            styleIndices[winner.IQID] = idx + 1;
        }

        string artKey = "Artistic01";
        if (winner.ArtisticLoop != null && winner.ArtisticLoop.Length > 0)
        {
            int idx = artIndices.GetValueOrDefault(winner.IQID, 0);
            artKey = winner.ArtisticLoop[idx % winner.ArtisticLoop.Length];
            artIndices[winner.IQID] = idx + 1;
        }

        return new IQTriggerResult
        {
            IQID = winner.IQID,
            Priority = winner.Priority,
            IconStyle = iconStyle,
            ArtisticKey = artKey
        };
    }
    #endregion
}