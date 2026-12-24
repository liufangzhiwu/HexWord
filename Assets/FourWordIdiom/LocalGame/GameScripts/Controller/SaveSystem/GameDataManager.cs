using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.IO;
using System.Linq;
using FourWordIdiom.LocalGame.GameScripts.Controller.SaveSystem;
using Middleware;
using Newtonsoft.Json;

public class GameDataManager : SingletonMono<GameDataManager>
{
    #region 数据字段
    private UserData playerProfile = new UserData();
    private RankSaveData leaderboardCache = new RankSaveData();
    private Dictionary<string, StageProgressData> LevelProgressDict = new Dictionary<string, StageProgressData>();
    private Dictionary<string, ChessStageProgressData> ChessLevelProgressDict = new Dictionary<string, ChessStageProgressData>();
    private FishUserSaveData fishUserSave = new FishUserSaveData(); 
    private DynamicHardSave dynamicHard = new DynamicHardSave();
    private ChessDynamicHardSave chessDynamicHard = new ChessDynamicHardSave();
    private ButterflyData butterfly = new ButterflyData();
    private OverallRankData overallRankData = new OverallRankData();
    private AchieveSaveDatas achieveSaveDatas = new AchieveSaveDatas();
    
    public bool dataInitialized = false;
    public bool IsBeiData=false;
    public bool IsSetData=false;
    private bool requireFocusCheck = false;
    private DateTime lastSaveTime;
    // 加入记录时间的变量
    private float _lastSaveRealTime = 0f;
    public static bool HasSyncedThisSession = false;
    #endregion

    #region 属性
    public FishUserSaveData FishUserSave { get { return fishUserSave; } }
    public RankSaveData Leaderboard { get { return leaderboardCache; } }
    public UserData UserData { get { return playerProfile; } }
    public ButterflyData ButterflyData { get { return butterfly; } }
    public OverallRankData OverallRank { get { return overallRankData; } }
    
    public DynamicHardSave DynamicHardSave { get { return dynamicHard; } }
    public ChessDynamicHardSave ChessDynamicHardSave { get { return chessDynamicHard; } }
    public AchieveSaveDatas AchieveSaveDataList { get { return achieveSaveDatas; } }
    
    private Coroutine _trackingCoroutine;
    private float _currentSessionTime = 0f; // 当前会话时长（秒）
    private bool _isTracking = false;
    // 更新频率（秒）
    [SerializeField] private float updateInterval = 60f;
    // 状态锁：标记是否正在等待玩家处理历史记录弹窗
    [HideInInspector] public bool IsWaitingForHistoryResolution = false; 
    #endregion

    #region Unity生命周期方法
    
    /// <summary>上次做「前台跨零点」每日检查的日期。</summary>
    private DateTime _lastDailyRolloverCheckDate;

    void Update()
    {
        // ★ 纯前台挂到第二天也能立即重置每日数据（红点/免费金币等），
        //   不依赖切后台或重启；一天只进入一次检查，开销可忽略。
        CheckForegroundDailyRollover();

        if (ChessDynamicHardSave.EnergyValue == 5.96046448e-8f || Mathf.Approximately(ChessDynamicHardSave.EnergyValue, 5.96046448e-8f))
        {
            Debug.LogError($"energy异常值 detected at frame {Time.frameCount}");
            Debug.LogError($"Time.deltaTime: {Time.deltaTime}, timeScale: {Time.timeScale}");
            //Debug.LogStackTrace();  // 显示调用栈
        }
    }

    private void CheckForegroundDailyRollover()
    {
        // 读档完成前先不记账：等 dataInitialized 后再做首次检查（LoadFrom 末尾自己也会调 CheckResetDailyTime）
        if (!dataInitialized || playerProfile == null) return;

        DateTime today = DateTime.Now.Date;
        if (_lastDailyRolloverCheckDate == today) return;
        _lastDailyRolloverCheckDate = today;

        playerProfile.CheckResetDailyTime();
    }

    public override void Init()
    {
        // ★ 会话起点要最先记：之后任何一次 SaveData 都会把 logoutTime 刷成“现在”，
        //   有了这个基准才能识别出“读到的时间其实是本会话刷出来的”，不再当成上次离开。
        MarkSessionStart();

        // ★ 最先初始化可信时间：读档时会立刻走 CheckShopBuyData 修复「未来时间购买」的脏数据，
        //   必须在任何权益时间比较之前完成回拨检测。
        GameTime.Init();

        lastSaveTime = DateTime.Now;
        Game.self.Analytics.OnSdkInit += AnalyticMgr.OnAnalyticsSdkInit;
        // Application.wantsToQuit += OnWantsToQuit;
        // 游戏启动时开始追踪
        StartTracking();

        LoadPlayerProfile();
    }

    private void OnApplicationFocus(bool focusStatus)
    {
        HandleFocusChange(focusStatus);
    }

    private void OnApplicationPause(bool pauseState)
    {
        HandlePauseState(pauseState);
    }

    protected override void OnApplicationQuit()
    {
        HandleQuitEvent();
        base.OnApplicationQuit();
    }

    #endregion

    #region 初始化方法

    /// <summary>
    /// 本次启动读到的「上次离开游戏的时间」（UserData.logoutTime 的快照）。
    ///
    /// ★ 为什么需要快照：`UserData.SaveData()` 每次存档都会把 logoutTime 刷成"现在"，
    ///   所以 "最近 N 天未登录"（商店的流失回归权重）这类判断不能在存档之后再去读 logoutTime，
    ///   否则玩家回归后只要发生一次自动存档，权重就立刻变 0（且整次会话都不再恢复）。
    ///   这份快照在启动加载存档时抓一次，整次会话不变。
    /// </summary>
    public static DateTime SessionLogoutTime { get; private set; } = DateTime.MinValue;

    /// <summary>本次进程启动时刻（会话基准，只记一次）。</summary>
    public static DateTime SessionStartTime { get; private set; } = DateTime.MinValue;

    /// <summary>抓取「上次离开时间」快照（启动加载存档 / 应用服务器存档时调用）。</summary>
    public static void MarkSessionStart()
    {
        if (SessionStartTime != DateTime.MinValue) return;
        SessionStartTime = DateTime.Now;
        Debug.Log($"[GameDataManager] 会话启动时间快照: {SessionStartTime:yyyy-MM-dd HH:mm:ss}");
    }

    /// <summary>
    /// 抓取「上次离开时间」快照（启动加载存档 / 应用服务器存档时调用）。
    ///
    /// 两条硬性约束，避免把“现在”当成“上次离开”：
    ///   ① 时间必须早于本次会话启动 —— 启动阶段读到的时间如果 ≥ 启动时刻，只可能是
    ///      本次已经存过档（SaveData 会把 logoutTime 刷成现在），或服务器按登录时间回填的，
    ///      一律视为“已被刷新”，直接忽略；
    ///   ② 多次装载（本地读档 → 云端数据覆盖）只保留**更晚且合法**的那个：
    ///      “最近一次真实活动”越晚越准确（例如在别的设备上昨天玩过，服务器时间比本地新）。
    /// force = true 用于换账号 / 清档：此时旧快照属于别的身份，必须无条件替换。
    /// </summary>
    public static void CaptureSessionLogoutTime(string rawLogoutTime, bool force = false)
    {
        DateTime parsed;
        if (!DateTime.TryParse(rawLogoutTime, out parsed) || parsed.Year < 2000)
        {
            Debug.LogWarning($"[GameDataManager] 上次离开时间无效，忽略: '{rawLogoutTime}'");
            return;
        }

        if (SessionStartTime == DateTime.MinValue) MarkSessionStart();

        // 本次会话开始时读到“现在/未来”，只可能是本会话刚存过档或服务器回填 → 不是上次离开
        if (!force && parsed >= SessionStartTime)
        {
            Debug.LogWarning($"[GameDataManager] 读到的时间 {parsed:yyyy-MM-dd HH:mm:ss} 不早于本次启动 " +
                             $"{SessionStartTime:yyyy-MM-dd HH:mm:ss}，判定为已被本会话刷新，忽略" +
                             $"（保留上次离开快照: {(SessionLogoutTime == DateTime.MinValue ? "无" : SessionLogoutTime.ToString("yyyy-MM-dd HH:mm:ss"))}）");
            return;
        }

        if (force || SessionLogoutTime == DateTime.MinValue || parsed > SessionLogoutTime)
        {
            SessionLogoutTime = parsed;
            Debug.Log($"[GameDataManager] 上次离开时间快照更新: {SessionLogoutTime:yyyy-MM-dd HH:mm:ss}{(force ? "（强制覆盖）" : "")}");
        }
        else
        {
            Debug.Log($"[GameDataManager] 读到的时间 {parsed:yyyy-MM-dd HH:mm:ss} 早于已有快照 " +
                      $"{SessionLogoutTime:yyyy-MM-dd HH:mm:ss}，保留更晚的（最近一次真实活动）");
        }
    }

    #region 本地存档归属账号（防跨账号互相覆盖）

    /// <summary>设备级兜底记录：上一次真正落盘的存档属于哪个渠道账号（华为 OpenId）。</summary>
    private const string PrefSaveOwnerId = "save_owner_openid";

    /// <summary>
    /// 本次启动时「本地存档归属账号」的快照。
    /// ★ 必须在渠道登录把 UserData.UserId 覆写成当前账号之前抓取（LoadPlayerProfile 里），
    ///   否则账号 A 的存档会被误认成账号 B 的。
    /// 空字符串 = 无法判定（老存档没记录过账号，或当前是游客/无渠道账号）→ 交给老的进度比对逻辑。
    /// </summary>
    public static string LocalSaveOwnerId { get; private set; } = "";

    /// <summary>抓取本地存档归属账号快照（LoadPlayerProfile 末尾调用，整次会话不再变化）。</summary>
    public void CaptureLocalSaveOwner()
    {
        string fromSave = playerProfile != null ? playerProfile.UserId : null;
        if (string.IsNullOrEmpty(fromSave))
            fromSave = PlayerPrefs.GetString(PrefSaveOwnerId, "");

        LocalSaveOwnerId = string.IsNullOrEmpty(fromSave) ? "" : fromSave;
        Debug.Log($"[GameDataManager] 本地存档归属账号快照: {(IsLocalSaveOwnerKnown ? LocalSaveOwnerId : "<未记录>")}");
    }

    /// <summary>本地存档是否记录了归属账号（老存档/游客账号可能没有）。</summary>
    public bool IsLocalSaveOwnerKnown { get { return !string.IsNullOrEmpty(LocalSaveOwnerId); } }

    /// <summary>当前渠道账号 id（华为 = 登录返回的 OpenId/Pid）；取不到时返回空字符串。</summary>
    public static string GetCurrentAccountId()
    {
        var accounts = (Game.self != null) ? Game.self.Accounts : null;
        string id = accounts != null ? accounts.UserId : null;
        return string.IsNullOrEmpty(id) ? "" : id;
    }

    /// <summary>
    /// 本地存档是否属于「别的账号」。
    /// 返回 true 时：本次启动必须放弃本地存档，直接用当前渠道账号的云端数据，
    /// 否则本地（另一个账号的、进度可能更大的）存档会把云端数据顶掉，购买记录也会一起丢失。
    /// </summary>
    public bool IsLocalSaveFromOtherAccount(string currentAccountId)
    {
        if (string.IsNullOrEmpty(currentAccountId)) return false;   // 拿不到渠道账号 → 不判定，走老逻辑
        if (!IsLocalSaveOwnerKnown) return false;                    // 老存档没记录 → 走老逻辑（并顺手认领）
        return !string.Equals(LocalSaveOwnerId, currentAccountId, StringComparison.Ordinal);
    }

    /// <summary>
    /// 绑定「本地存档归属账号」：确定使用哪份数据后调用，把归属写进存档与 PlayerPrefs。
    /// 注意：只在选定数据之后调用，不要放进 CommitGameData —— 那里可能还没完成账号校验。
    /// </summary>
    public void BindLocalSaveOwner(string accountId)
    {
        if (string.IsNullOrEmpty(accountId)) return;

        LocalSaveOwnerId = accountId;
        PlayerPrefs.SetString(PrefSaveOwnerId, accountId);
        PlayerPrefs.Save();
        Debug.Log($"[GameDataManager] 本地存档已绑定归属账号: {accountId}");
    }

    /// <summary>
    /// 本地存档属于别的账号、且当前账号的云端数据不可用时使用：
    /// 把内存里的数据全部复位成新号数据（磁盘上的旧文件不主动删除，等新数据落盘时自然覆盖）。
    /// </summary>
    public void ResetLocalSaveForOtherAccount()
    {
        playerProfile.InitData();
        // 身份已切换：旧快照属于别的账号，必须强制替换
        CaptureSessionLogoutTime(playerProfile.logoutTime, force: true);

        fishUserSave.InitData();
        dynamicHard.InitData();
        chessDynamicHard.InitData();
        butterfly.InitData();
        overallRankData.InitData();
        achieveSaveDatas.InitData();

        ClearAllLevelProgressFiles();

        // 归属快照一并清掉：调用方随后会用当前账号重新绑定（BindLocalSaveOwner）
        LocalSaveOwnerId = "";
        Debug.LogWarning("[GameDataManager] 本地存档属于其它账号，已在内存中复位为新号数据");
    }

    #endregion

    public void LoadPlayerProfile()
    {
        playerProfile.LoadData();
        fishUserSave.LoadData();
        dynamicHard.LoadData();
        chessDynamicHard.LoadData();
        butterfly.LoadData();
        overallRankData.LoadData();
        AchieveSaveDataList.LoadData();

        // ★ bug111~114：离线/本地存档路径也要跑一次解锁迁移（联网路径见 LoadingController.ModifyUserWithABtest）
        //   persist=false：读档阶段不写文件，避免凭空造存档影响 LocalDataIsNull() 的新号判断
        FeatureUnlockMigration.EnsureMigrated(playerProfile, false, persist: false);

        // ★ 立刻抓「上次离开时间」快照（此后 logoutTime 会被存档不断刷新）
        CaptureSessionLogoutTime(playerProfile.logoutTime);

        // ★ 立刻抓「本地存档归属账号」快照：必须在渠道登录覆写 UserData.UserId 之前
        CaptureLocalSaveOwner();
        
        if (string.IsNullOrEmpty(playerProfile.ABName))
        {
            playerProfile.ABName = playerProfile.IsFirstLaunch ? (UnityEngine.Random.Range(0, 2) == 0 ? "0" : "1") : "0";
        }
        
        // dataInitialized = true;
        Debug.Log($"初始化时是： {playerProfile.ABName}" );
        //leaderboardCache.LoadData();

        // ★ 重启后打印当前能力分层（本地读档 + 迁移归一化完成后的最终态）。
        //   云存档覆盖走 OverwriteLocalWithServerData，那一条链路单独再打一次。
        AbilityTierManager.LogCurrentLayer("启动读档");
    }
    public void SetNewUser(UserData user)
    {
        if(user == null) return;

        playerProfile = user;
    }
    public void SetInitailized(bool init)
    {
        dataInitialized = init;
    }
    #endregion

    #region 关卡数据管理
    private void FetchLevelProgress(StageInfo levelDetails)
    {
        StageProgressData progress = new StageProgressData();
        progress.LoadFromFile(levelDetails);
        string identifier = CreateLevelIdentifier(levelDetails.StageNumber);
        LevelProgressDict[identifier] = progress;
    }

    private string CreateLevelIdentifier(int levelId)
    {
        return $"StageProgress_{levelId}.json";
    }

    public bool IsNewLevelEntry(int StageNumber, bool isChessStage = false)
    {
        string saveFileName;
        if (isChessStage)
            saveFileName = ChessStageProgressData.CreateLevelIdentifier(StageNumber);
        else
            saveFileName= CreateLevelIdentifier(StageNumber);

        string filePath = Path.Combine(Application.persistentDataPath, saveFileName);

        if (!File.Exists(filePath))
        {
            Debug.LogWarning("未找到关卡进度文件");
            return true;
        }
        return false;
    }

    public StageProgressData RetrieveLevelProgress(StageInfo levelDetails)
    {
        string identifier = CreateLevelIdentifier(levelDetails.StageNumber);

        if (!LevelProgressDict.ContainsKey(identifier))
        {
            FetchLevelProgress(levelDetails);
        }

        // 无用数据转换
        var tempData = LevelProgressDict[identifier];
        return tempData;
    }

    public void UpdateLevelProgress(StageProgressData progressData)
    {
        string identifier = CreateLevelIdentifier(progressData.StageId);
        if (LevelProgressDict.ContainsKey(identifier))
        {
            LevelProgressDict[identifier] = progressData;
        }

        // 无用更新检查
        if (progressData.StageId % 2 == 0)
        {
            Debug.Log($"更新了偶数关卡 {progressData.StageId}");
        }
    }
    public ChessStageProgressData RetrieveLevelProgress(ChessStageInfo levelDetails)
    {
        string identifier = ChessStageProgressData.CreateLevelIdentifier(levelDetails.StageNumber);

        if (!ChessLevelProgressDict.ContainsKey(identifier))
        {
            ChessStageProgressData progress = new ChessStageProgressData();
            progress.LoadFromFile(levelDetails);
            ChessLevelProgressDict[identifier] = progress;
        }

        // 无用数据转换
        var tempData = ChessLevelProgressDict[identifier];
        return tempData;
    }
    // 更新拼字关卡进度
    public void UpdateLevelProgress(ChessStageProgressData progressData)
    {
        string identifier = ChessStageProgressData.CreateLevelIdentifier(progressData.StageId);
        if (ChessLevelProgressDict.ContainsKey(identifier))
        {
            ChessLevelProgressDict[identifier] = progressData;
        }
    }
    
    
    
    /// <summary>
    /// 开始追踪玩家在线时长
    /// </summary>
    public void StartTracking()
    {
        if (_isTracking) return;
        
        _isTracking = true;
        _trackingCoroutine = StartCoroutine(TrackPlayTime());
        
        Debug.Log("玩家生命周期追踪已启动");
    }
    
    /// <summary>
    /// 停止追踪玩家在线时长
    /// </summary>
    public void StopTracking()
    {
        if (!_isTracking) return;
        
        _isTracking = false;
        
        if (_trackingCoroutine != null)
        {
            StopCoroutine(_trackingCoroutine);
            _trackingCoroutine = null;
        }
        
        // 保存当前的会话时长
        SaveSessionTime();
        
        Debug.Log("玩家生命周期追踪已停止");
    }
    
    private IEnumerator TrackPlayTime()
    {
        var waitTime = new WaitForSecondsRealtime(updateInterval);
        
        while (_isTracking)
        {
            yield return waitTime;
            
            // 更新当前会话时长
            _currentSessionTime += updateInterval;
            
            // 转换为分钟并添加到总在线时长
            float minutesToAdd = updateInterval / 60f;
            
            // 调用UserData添加在线时长
            AddOnlineMinutes(minutesToAdd);
            
            Debug.Log($"更新在线时长: {minutesToAdd:F2}分钟, 当前会话: {_currentSessionTime / 60f:F1}分钟");
        }
    }
    
    /// <summary>
    /// 保存当前会话时长到用户数据
    /// </summary>
    private void SaveSessionTime()
    {
        if (_currentSessionTime <= 0) return;
        
        float minutesToAdd = _currentSessionTime / 60f;
        AddOnlineMinutes(minutesToAdd);
        _currentSessionTime = 0f;
    }
    
    /// <summary>
    /// 添加在线时长到用户数据
    /// </summary>
    private void AddOnlineMinutes(float minutes)
    {
        if (Instance == null || UserData == null)
        {
            Debug.LogWarning("无法添加在线时长：用户数据未初始化");
            return;
        }
        UserData.AddOnlineMinutes(minutes);
    }
    
    #endregion

    #region 数据保存
    public void CommitGameData()
    {
        playerProfile.SaveData();
        fishUserSave.SaveData();
        dynamicHard.SaveData();
        chessDynamicHard.SaveData();
        butterfly.SaveData();
        overallRankData.SaveData();
        AchieveSaveDataList.SaveData();
        // Debug.LogFormat("保存用户时的数据: {0}", JsonConvert.SerializeObject(playerProfile));
        // StartCoroutine(PushServerData());
        //leaderboardCache.SaveData();
        string currentLevelId = CreateLevelIdentifier(playerProfile.CurrentHexStage);
        if (LevelProgressDict.ContainsKey(currentLevelId))
        {
            LevelProgressDict[currentLevelId].SaveToFile();
        }
        string chessCurrentLevelId = ChessStageProgressData.CreateLevelIdentifier(playerProfile.CurrentChessStage);
        if (ChessLevelProgressDict.ContainsKey(chessCurrentLevelId))
        {
            ChessLevelProgressDict[chessCurrentLevelId].SaveToFile();
        }

        // 本次已经真正落盘，清掉延迟提交的待办
        ClearPendingCommit();
        
        if (!dataInitialized)
        {
            Debug.Log("<color=yellow>[GameDataManager] 游戏尚未初始化完成(Loading中)，跳过服务器上传。</color>");
            return;
        }
        
        // 如果正在等待玩家处理历史弹窗，阻断服务器上传
        if (IsWaitingForHistoryResolution)
        {
            Debug.Log("<color=yellow>[GameDataManager] 正在等待历史记录处理，暂停上传服务器数据，防止旧数据覆盖新数据。</color>");
            return;
        }
        if (!HTTPClient.Instance.IsTokenValid())
        {
            Debug.Log("<color=orange>[GameDataManager] 当前未登录(无Token)，仅保存本地，跳过服务器上传。</color>");
            return;
        }
        StartCoroutine(PushServerData());
    }

    #region 延迟合并提交

    private Coroutine _delayedCommitRoutine;
    private bool _hasPendingCommit;

    /// <summary>当前是否有还没落盘的数据（延迟提交用）。</summary>
    public bool HasPendingCommit { get { return _hasPendingCommit; } }

    /// <summary>
    /// 延迟合并提交：先标记脏数据，过 delay 秒再统一落盘。
    ///
    /// 用途：像「进商店」这种不改数值、只记录一个状态的地方，没必要在打开界面的那一帧就做
    /// 「7 份 JSON 序列化 + AES 加密 + 写文件 + 2 份关卡进度写盘」——那是主线程 IO 尖峰。
    /// 切后台 / 退出 / 真正改数值的地方仍然走 <see cref="CommitGameData"/>，不会丢数据。
    /// </summary>
    public void CommitGameDataDelayed(float delay = 1.5f)
    {
        _hasPendingCommit = true;

        if (!isActiveAndEnabled)
        {
            // 不能起协程（对象未激活/即将销毁）→ 直接存
            CommitGameData();
            return;
        }

        if (_delayedCommitRoutine != null)
            StopCoroutine(_delayedCommitRoutine);

        _delayedCommitRoutine = StartCoroutine(DelayedCommitRoutine(delay));
    }

    private IEnumerator DelayedCommitRoutine(float delay)
    {
        // 至少错开一帧，避开界面打开 / 切页的那一帧
        yield return null;
        if (delay > 0f)
            yield return new WaitForSecondsRealtime(delay);

        _delayedCommitRoutine = null;
        if (!_hasPendingCommit) yield break;

        CommitGameData();
    }

    /// <summary>清掉延迟提交待办（已经真正落盘时调用）。</summary>
    private void ClearPendingCommit()
    {
        _hasPendingCommit = false;
        if (_delayedCommitRoutine != null)
        {
            StopCoroutine(_delayedCommitRoutine);
            _delayedCommitRoutine = null;
        }
    }

    #endregion
  
    private IEnumerator PushServerData()
    {
        bool saveOver = false;
        yield return APIGateway.Instance.LoginApi.UpdateUserData(new GameDataDto
        {
            UserData = JsonConvert.SerializeObject(playerProfile),
            ExtraData = new ExtraDataDto
            {
                FishUserSave = JsonConvert.SerializeObject(fishUserSave),
                Butterfly = JsonConvert.SerializeObject(butterfly),
                OverallRank = JsonConvert.SerializeObject(overallRankData),
                AchieveSaveDatas = JsonConvert.SerializeObject(achieveSaveDatas),
            }
        }, over => saveOver = over);
        yield return new WaitUntil(() => saveOver);
    }
    
    /// <summary>
    /// 🌟 玩家选择服务器数据后，强行覆盖本地数据
    /// </summary>
    public void OverwriteLocalWithServerData(UserData serverUser, ExtraDataDto serverExtraData)
    {
        // 1. 清理本地所有旧的残局进度文件 (避免新关卡读取到旧的进度)
        ClearAllLevelProgressFiles();

        // 2. 覆盖主数据并保存到本地硬盘
        if (serverUser != null)
        {
            string jsonData = JsonConvert.SerializeObject(serverUser, Formatting.Indented);
            Debug.Log($"历史用户数据: {jsonData}");
            playerProfile.InitData(serverUser);
        }

        // 3. 解析并覆盖 ExtraData (周边系统)
        if (serverExtraData != null)
        {
            if (!string.IsNullOrEmpty(serverExtraData.FishUserSave))
            {
                var serverFishData = JsonConvert.DeserializeObject<FishUserSaveData>(serverExtraData.FishUserSave);
                fishUserSave.InitData(serverFishData);
            }

            if (!string.IsNullOrEmpty(serverExtraData.Butterfly))
            {
                var serverButterflyData = JsonConvert.DeserializeObject<ButterflyData>(serverExtraData.Butterfly);
                butterfly.InitData(serverButterflyData);
            }

            if (!string.IsNullOrEmpty(serverExtraData.OverallRank))
            {
                var serverOverallRankData =JsonConvert.DeserializeObject<OverallRankData>(serverExtraData.OverallRank);
                overallRankData.InitData(serverOverallRankData);
            }
        }

        // 4. 标记当前会话已同步，避免无限弹窗
        // ★ 服务器数据就是当前渠道账号的 → 重新绑定本地存档归属，避免下次启动把这份存档误判成"别人的"
        BindLocalSaveOwner(GetCurrentAccountId());

        CommitGameData();
        HasSyncedThisSession = true;
        SetInitailized(true);
        Debug.Log("<color=green>[GameDataManager] 已用服务器数据彻底覆盖本地内存与本地文件！</color>");

        // ★ 云档覆盖后重打一次当前分层：云端标签可能覆盖本地，这里才是最终态
        AbilityTierManager.LogCurrentLayer("云档覆盖");
    }
    #endregion

    #region 应用程序状态处理
    private void HandleFocusChange(bool hasFocus)
    {
        // 应用进入后台
        if (!hasFocus)
        {
            // 进后台先暂停关卡计时，后台停留时长不计入关卡；回前台由玩法层 Update 自动恢复
            if (dataInitialized && UserData != null)
                UserData.PauseStageTime();

            //初始化完成后才可以保存，不然保存的数据都为默认数值
            if (dataInitialized)
                CommitGameData();
       
            requireFocusCheck = true;
            AnalyticMgr.GameEnd();
            
            if(Game.self.Ads?.IsPlaying==true) return; //播放广告中
           
            StopTracking();

            try
            {
                int isPushRequested = PlayerPrefs.GetInt("is_push_requested", 0);
                if (isPushRequested == 1&&UserData.IsAutoPush)
                {
                    // 应用后台时，刷新一下代理推送文案
                    Game.self.Pushs.RequestEnableNotification();
                }
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }
            
            Debug.Log("应用进入后台，数据已保存");
        }
        else if (requireFocusCheck)
        {
            // ★ 后台切回前台不算一次登录：只刷新会话时间与用户属性，
            //   不累加 total_login / active_day，也不上报 ta_app_start / 启动转化
            AnalyticMgr.GameStart(false);
            
            if(Game.self.Ads?.IsPlaying==true) return; //播放广告中
            
            StartTracking();
            Debug.Log("应用回到前台，验证数据");
            requireFocusCheck = false;
            playerProfile?.CheckResetDailyTime();
            
               
            int isPushRequested = PlayerPrefs.GetInt("is_push_requested", 0);
            if (isPushRequested == 1)
            {
                // 应用前台时，关闭代理推送文案
                Game.self.Pushs.CancelAllReminders();
            }
        }
    }

    private void HandlePauseState(bool isPaused)
    {
        if (isPaused && dataInitialized)
        {
            // 暂停期间不计入关卡时长（放在防抖之前，避免 1 秒内重复暂停时漏掉）
            if (UserData != null)
                UserData.PauseStageTime();

            // 防抖：1秒内不重复保存
            if (Time.realtimeSinceStartup - _lastSaveRealTime < 1f) return;
            _lastSaveRealTime = Time.realtimeSinceStartup;

            CommitGameData();
            //StopTracking();
            //Debug.Log("应用暂停，数据已保存");
        }
        else
        {
            //Debug.Log("应用运行中");
        }
    }

    private void HandleQuitEvent()
    {
        if (dataInitialized)
        {           
            overallRankData.CanIsLaunch = true;
            CommitGameData();
            StopTracking();
            AnalyticMgr.GameEnd();
            // StartCoroutine(APIGateway.Instance.LoginApi.Logout(playerProfile, null));
        }
    }

    bool logoutCompleted = false;

    #endregion

    #region 数据清理
    public void WipeAllGameData()
    {
        PurgePersistentFiles();

        playerProfile.InitData();

        // 清档后 logoutTime 变成"现在"，快照也要同步刷新，避免被当成"流失回归"
        CaptureSessionLogoutTime(playerProfile.logoutTime, force: true);

        fishUserSave.InitData();
        LevelProgressDict.Clear();
        ChessLevelProgressDict.Clear();
        dynamicHard.InitData();
        chessDynamicHard.InitData();
        butterfly.InitData();
        overallRankData.InitData();
        achieveSaveDatas.InitData();
    }

    public void PurgePersistentFiles()
    {
        string storagePath = Application.persistentDataPath;

        if (Directory.Exists(storagePath))
        {
            try
            {
                string[] allFiles = Directory.GetFiles(storagePath);
                foreach (string filePath in allFiles)
                {
                    File.Delete(filePath);
                    Debug.Log($"已移除文件: {filePath}");
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"清除存储数据时出错: {ex.Message}");
            }
        }
    }
    /// <summary>
    /// 彻底清除某个关卡在内存中的残局缓存
    /// </summary>
    public void ClearChessLevelCache(int stageNumber)
    {
        string identifier = ChessStageProgressData.CreateLevelIdentifier(stageNumber);
        if (ChessLevelProgressDict.ContainsKey(identifier))
        {
            ChessLevelProgressDict.Remove(identifier);
            Debug.Log($"[GameDataManager] 已清理关卡 {stageNumber} 的内存字典缓存！");
        }
    }
    /// <summary>
    /// 清理所有关卡进度缓存文件
    /// </summary>
    public void ClearAllLevelProgressFiles()
    {
        LevelProgressDict.Clear();
        ChessLevelProgressDict.Clear();

        string storagePath = Application.persistentDataPath;
        if (Directory.Exists(storagePath))
        {
            string[] allFiles = Directory.GetFiles(storagePath);
            foreach (string filePath in allFiles)
            {
                // 只删除关卡进度文件，保留其他正常数据文件
                string fileName = Path.GetFileName(filePath);
                if (fileName.StartsWith("StageProgress_") || fileName.StartsWith("ChessStageProgress_"))
                {
                    File.Delete(filePath);
                }
            }
        }
    }
    #endregion
}