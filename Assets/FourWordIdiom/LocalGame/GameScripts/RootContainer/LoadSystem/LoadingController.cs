using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using DG.Tweening;
using FourWordIdiom.LocalGame.GameScripts.Controller.SaveSystem;
using Middleware;
using Newtonsoft.Json;
using UnityEngine;
#if UNITY_HUAWEI
using UnityEngine.HuaweiAppGallery;
using UnityEngine.HuaweiAppGallery.Listener;
using UnityEngine.HuaweiAppGallery.Model;
#endif
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Game = Middleware.Game;
using Random = UnityEngine.Random;


/// <summary>
/// 游戏加载控制器
/// 主要功能：
/// 1. 管理游戏初始化加载流程
/// 2. 显示加载进度和提示信息
/// 3. 预加载关键游戏资源
/// 与原LoadPanel的主要差异：
/// - 完全重构的加载流程管理
/// - 新增资源依赖系统
/// - 改进进度反馈机制
/// </summary>
public class LoadingController : MonoBehaviour
{
    public static LoadingController self;

    [Header("UI组件引用")]
    [SerializeField] private Text loadingHintText;    // 加载提示文本
    [SerializeField] private Slider progressSlider;   // 进度条组件
    [SerializeField] private GameObject Loading;      // 进度条容器
    [SerializeField] private RectTransform rollingObject;   // 滚动的方块 (Image)
    [SerializeField] private FullScreenBackgroundFitter backgroundFitter; // 背景图适配器（子节点 Bg，铺满裁切防变形）
    private float _objectRadius;    // 方块半径

    private AsyncOperation sceneLoadOperation;        // 场景加载操作
    private float loadStartTime;                      // 加载开始时间
    [SerializeField] private float minLoadingTime = 0.75f;

    /// <summary>进度条模拟时长（原 4s，按「进大厅快一倍」压到 2s）</summary>
    private const float SimulatedProgressDuration = 2f;

    /// <summary>引导页关闭后到正式进大厅的停顿（原 0.35s）</summary>
    private const float EnterLobbyDelay = 0.2f;

    /// <summary>主场景加载等待上限（秒，realtime；不受 timeScale 影响）。超时只报警+兜底，不再静默永久等待。</summary>
    private const float MainSceneWaitTimeout = 20f;

    private UserData serverData;               // 服务器数据
    private UserData selectData;               // 选择的数据
    private LoginResponse loginResponse;       // 登录响应数据
    private bool isLogined = false;

    private UserData serverUserData;          // 解析后的主数据
    private FishUserSaveData serverFishData;      // 解析后的鱼数据
    private ButterflyData serverButterflyData;    // 解析后的蝴蝶数据
    private OverallRankData serverOverallRankData;// 解析后总榜数据
    private AchieveSaveDatas serverAchieveSaveDatas;// 解析后成就数据

    private bool IsLocalDataNull;// 本地数据是否为空

    /// <summary>本地存档是否属于「别的渠道账号」（华为账号切换）→ 必须放弃本地，直接用云端数据。</summary>
    private bool _accountSwitched;

    public float loginStart;
    public float loginTimeout;

    private void Awake()
    {
        self = this;
        loadingHintText.text = "";
    }

    private void Start()
    {
        _objectRadius = (rollingObject.rect.width * rollingObject.lossyScale.x) / 2f;
    }

    private void OnEnable()
    {
        StartCoroutine(InitBg());
        UnityMainThreadDispatcher.Instance();

        // ★ 首次加载（隐私已同意）时，在加载页之上弹广告追踪引导页；
        //   加载流程会在 allowSceneActivation 前等它结束（见 LoadingSequence）
        AdTrackingManager.EnsureInstance().BeginStartupFlow(transform);

        StartLoading();
    }
    

    private IEnumerator InitBg()
    {
        IsLocalDataNull = GameDataManager.Instance.UserData.LocalDataIsNull();

        // ★ 背景图不再铺在根节点上：根节点本身是「全屏拉伸」的容器（anchor 0~1），
        //   背景图挂在这里会被按屏幕比例硬拉，iPad（4:3）上会明显横向变形。
        //   现在根节点只留纯黑兜底，真正的背景图在子节点 Bg 上，由 FullScreenBackgroundFitter
        //   按图片比例等比放大到盖满屏幕（cover），多余部分裁掉 —— 不变形、不留黑边。
        Image rootImage = this.transform.GetComponent<Image>();
        if (rootImage != null)
        {
            rootImage.sprite = null;
            rootImage.color = Color.black;
        }

        yield return AdvancedBundleLoader.SharedInstance.LoadAtlas(
            "ui_theme",
            "UI_Theme");
        yield return null;

        ThemeDataItem curDataItem = ThemeManager.Instance.GetThemeDataItem(GameDataManager.Instance.UserData.userthemeid);
        Sprite sprite = GetSprite(curDataItem.iconName);

        if (backgroundFitter != null)
        {
            backgroundFitter.SetSprite(sprite, resetTintWhenEmpty: true);
        }
        else if (rootImage != null)
        {
            // 兜底：没挂适配器时退回老逻辑（会拉伸，但至少背景能出来）
            rootImage.sprite = sprite;
            rootImage.color = sprite != null ? Color.white : Color.black;
        }
    }


    public void StartLoading()
    {
        StartCoroutine(InitializeLoadingProcess());
    }


    private void OnApplicationFocus(bool focusStatus)
    {
        HandleFocusChange(focusStatus);
    }

    private void HandleFocusChange(bool hasFocus)
    {
        // 应用进入后台（用户可能正在华为登录界面操作）
        if (!hasFocus)
        {
            Debug.Log("应用进入后台，暂停登录超时计时");
        }
        else
        {
            // 回到前台，重置计时窗口（超时时间不变）
            loginStart = Time.time;
            Debug.Log("应用回到前台，重置登录超时计时");
        }
    }

    /// <summary>
    /// 初始化加载流程
    /// </summary>
    IEnumerator InitializeLoadingProcess()
    {
        SetupRandomLoadingHint();


#if UNITY_HUAWEI&&!UNITY_EDITOR
            HuaweiGameService.AppInit();
#endif

        loadStartTime = Time.time;
        // 本地化
        MultilingualManager.Instance.LoadLocalization();
        LoadWordVocabulary();
        // 说明：鸿蒙的 OAID/广告追踪授权与 LoadBanner 耦合，已统一挪到 AdTrackingManager 的引导流程里触发
        // （避免进入加载页就先弹系统权限框，抢在"广告追踪引导页"之前）

        yield return new WaitForSeconds(0.25f);
       
        Game.self.InitGame();
        
        // ================= 等待登录（基于 LoginState 枚举）=================
        loginTimeout = 10f;        // ← 超时时间保持不变
        loginStart = Time.time;

        while (true)
        {
            var state = Game.self.State;

            // 1) 登录成功 → 跳出
            if (state == LoginState.Success) break;

            // 3) None / Logging / Timeout → 继续等待
            float elapsed = Time.time - loginStart;
            if (elapsed >= loginTimeout)
            {
                if (!Application.isFocused)
                {
                    // 应用在后台，说明用户正在华为登录界面输入账号 → 重置计时
                    loginStart = Time.time;
                }
                else
                {
                    // 回到游戏仍超时：不报错，只打日志，继续等用户完成登录
                    Debug.LogWarning("[Loading] 登录等待已超过10秒，但状态仍为 " + state + "，继续等待用户完成登录");
                    loginStart = Time.time; // 重置，避免日志刷屏
                }
                
                // 2) 明确失败 / 用户取消 → 跳出，走错误流程
                if (state == LoginState.Failed || state == LoginState.Canceled)
                    break;
            }

            yield return new WaitForSeconds(1f);
        }
        // =================================================================

        if (Game.self.State != LoginState.Success)
        {
            Debug.LogError("登录失败，State = " + Game.self.State);
            Game.self.ShowLoginErrorPanel();
            yield break;
        }
        
        yield return APIGateway.Instance.LoginApi.Login((res) =>
        {
            if (res != null)
            {
                loginResponse = res as LoginResponse;
            }
            isLogined = true;
        });

        yield return new WaitUntil(() => isLogined);
        
        
        // ★ 启动审核配置拉取
        ShopManager.shopManager.StartAuditStatusLoad();

        yield return APIGateway.Instance.LoginApi.GetUserData(LoadUserData);
        yield return APIGateway.Instance.LoginApi.FetchUserProfile((res) =>
        {
            if (res != null)
            {
                Debug.Log("获取用户信息成功！" + res.uid);
            }
        });
        
    }


    // 加载数据
    private void LoadUserData(GameDataDto response)
    {
        // ★ 先判定：本地存档归属账号（启动时抓的快照）是否就是当前华为账号
        //   账号 A 买完去广告 → 切账号 B（进度更大）→ 再切回 A 时，本地是 B 的存档，
        //   按"比进度取大"的老逻辑会用 B 的存档顶掉 A 的云端数据，A 的去广告记录一并丢失。
        //   现在只要归属对不上，直接放弃本地，强制用当前账号的云端数据。
        _accountSwitched = GameDataManager.Instance.IsLocalSaveFromOtherAccount(GameDataManager.GetCurrentAccountId());
        if (_accountSwitched)
        {
            Debug.LogWarning($"<color=orange>[Loading] 检测到账号切换：本地存档归属={GameDataManager.LocalSaveOwnerId}，" +
                             $"当前账号={GameDataManager.GetCurrentAccountId()}，将放弃本地存档并加载云端数据。</color>");
        }

        if (response == null)
        {
            Debug.Log("获取数据接口错误！，使用默认数据");
            if (_accountSwitched) DiscardLocalSaveOfOtherAccount();
            StartCoroutine(LoadingSequence());
            AnalyticMgr.Login();
            return;
        }
        if (string.IsNullOrEmpty(response.UserData))
        {
            Debug.Log("服务端主数据为空，视为新号或异常，使用本地初始化逻辑！");
            // 本地是别的账号的存档：不能给这个新号继承，先在内存里复位成新号
            if (_accountSwitched) DiscardLocalSaveOfOtherAccount();
            UserLocalData(); // 没数据就直接走本地逻辑
            return;
        }

        try
        {
            serverUserData = JsonConvert.DeserializeObject<UserData>(response.UserData);
            Debug.Log("UserData 解析成功");
            if (response.ExtraData != null)
            {
                Debug.Log("FishUserSave 开始解析");
                if (!string.IsNullOrEmpty(response.ExtraData.FishUserSave))
                    serverFishData = JsonConvert.DeserializeObject<FishUserSaveData>(response.ExtraData.FishUserSave);
                Debug.Log("FishUserSave 解析成功");
                Debug.Log("Butterfly 开始解析" + response.ExtraData.Butterfly);
                if (!string.IsNullOrEmpty(response.ExtraData.Butterfly))
                    serverButterflyData = JsonConvert.DeserializeObject<ButterflyData>(response.ExtraData.Butterfly);
                Debug.Log("Butterfly 解析成功");
                Debug.Log("OverallRank 开始解析" + response.ExtraData.OverallRank);
                if (!string.IsNullOrEmpty(response.ExtraData.OverallRank))
                    serverOverallRankData = JsonConvert.DeserializeObject<OverallRankData>(response.ExtraData.OverallRank);
                if (!string.IsNullOrEmpty(response.ExtraData.AchieveSaveDatas))
                    serverAchieveSaveDatas = JsonConvert.DeserializeObject<AchieveSaveDatas>(response.ExtraData.AchieveSaveDatas);
                Debug.Log("OverallRank 解析成功");
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"解析服务器数据失败: {ex.Message} {ex.ToString()} ，回退到本地数据");
            if (_accountSwitched) DiscardLocalSaveOfOtherAccount();
            UserLocalData();
            return;
        }

        // 对比逻辑 (服务器 vs 本地)
        CompareAndSelectData();
    }

    /// <summary>
    /// 本地存档属于别的账号、且当前账号的云端数据拿不到时：
    /// 内存复位成新号 + 把归属改绑到当前账号（避免这份新数据下次又被当成别人的存档）。
    /// </summary>
    private void DiscardLocalSaveOfOtherAccount()
    {
        GameDataManager.Instance.ResetLocalSaveForOtherAccount();

        string accountId = GameDataManager.GetCurrentAccountId();
        if (!string.IsNullOrEmpty(accountId))
            GameDataManager.Instance.BindLocalSaveOwner(accountId);
    }


    // 抽离对比逻辑，保持代码整洁
    private void CompareAndSelectData()
    {
        // ★ 账号切换优先于所有进度比较：本地存档是别的账号的，直接让云端数据覆盖本地
        if (_accountSwitched)
        {
            UserServerData();
            Debug.LogWarning("<color=green>[Loading] 本地存档属于其它账号，强制使用当前账号的云端数据（不做进度比较）。</color>");
            return;
        }

        if (IsLocalDataNull)
        {
            UserServerData();
            Debug.Log("本地用户数据为空，直接使用服务器数据, 服务器数据同步完成！");
            return;
        }

        // A. 优先比对关卡进度
        if (serverUserData.CurrentChessStage != GameDataManager.Instance.UserData.CurrentChessStage)
        {
            if (serverUserData.CurrentChessStage > GameDataManager.Instance.UserData.CurrentChessStage)
            {
                UserServerData();
                Debug.Log("服务器关卡进度更优，使用服务器数据, 服务器数据同步完成！");
            }
            else
            {
                UserLocalData();
                Debug.Log("本地关卡进度更优，使用本地数据");
            }
        }
        else if (serverUserData.overallZenScore != GameDataManager.Instance.UserData.overallZenScore)
        {
            if (serverUserData.overallZenScore > GameDataManager.Instance.UserData.overallZenScore)
            {
                UserServerData();
                Debug.Log("服务器禅意分更多，使用服务器数据, 服务器数据同步完成！");
            }
            else
            {
                UserLocalData();
                Debug.Log("本地禅意分更多，使用本地数据");
            }
        }
        else // B. 关卡进度相同时，比对离线时间
        {
            // 安全的时间解析，防止 Parse 报错
            DateTime.TryParse(GameDataManager.Instance.UserData.logoutTime, out DateTime localTime);
            DateTime.TryParse(serverUserData.logoutTime, out DateTime serverTime);
            Debug.Log($"本地时间: {localTime}  <--> 服务器时间: {serverTime}");
            if (localTime <= serverTime)
            {
                Debug.Log("服务器存档时间更新，使用服务器数据");
                UserServerData();
            }
            else
            {
                Debug.Log("本地存档时间更新，使用本地数据");
                UserLocalData();
            }
        }
    }

    private void UserLocalData()
    {
        GameDataManager.Instance.SetInitailized(true);
        GameDataManager.HasSyncedThisSession = true;

        // ★ 老存档没记录归属账号（升级后的第一次启动 / 游客）：认领为当前渠道账号，
        //   之后真正发生账号切换时才能识别出来。
        string accountId = GameDataManager.GetCurrentAccountId();
        if (!string.IsNullOrEmpty(accountId) && !GameDataManager.Instance.IsLocalSaveOwnerKnown)
            GameDataManager.Instance.BindLocalSaveOwner(accountId);

        ModifyUserWithABtest();
        StartCoroutine(LoadingSequence());
        AnalyticMgr.Login();
    }

    private void UserServerData()
    {
        GameDataManager.Instance.UserData.InitData(serverUserData);

        // ★ 云端数据就是当前渠道账号的存档 → 绑定归属，避免下次启动被误判成"别人的存档"
        string accountId = GameDataManager.GetCurrentAccountId();
        if (!string.IsNullOrEmpty(accountId))
            GameDataManager.Instance.BindLocalSaveOwner(accountId);

        // ★ 服务器存档覆盖了本地数据 → 「上次离开时间」快照要跟着更新
        //   （商店流失回归权重靠它判断"最近 7 天未登录"，而 logoutTime 随后会被自动存档刷成现在）
        //   ★ 但只能保留更早的那个：服务器侧可能把 logoutTime 回填成"本次登录时间"，
        //     直接覆盖会把真正的上次离开冲成 0 天（线上日志里快照 == 当前时间就是这个问题）。
        //   ★ 只有换账号时才强制覆盖：此时旧快照属于别的身份，保留它就是错的。
        GameDataManager.CaptureSessionLogoutTime(GameDataManager.Instance.UserData.logoutTime, force: _accountSwitched);

        if (serverFishData != null)
            GameDataManager.Instance.FishUserSave.InitData(serverFishData);
        if (serverButterflyData != null)
            GameDataManager.Instance.ButterflyData.InitData(serverButterflyData);
        if (serverOverallRankData != null)
            GameDataManager.Instance.OverallRank.InitData(serverOverallRankData);
        if (serverAchieveSaveDatas != null)
            GameDataManager.Instance.AchieveSaveDataList.InitData(serverAchieveSaveDatas);

        GameDataManager.Instance.ClearAllLevelProgressFiles();
        GameDataManager.HasSyncedThisSession = true;
        GameDataManager.Instance.SetInitailized(true);
        ModifyUserWithABtest();
        StartCoroutine(LoadingSequence());
        AnalyticMgr.Login();
    }


    // 处理ABtest数据
    public void ModifyUserWithABtest()
    {
        UserData user = GameDataManager.Instance.UserData;
        user.PlayerId = loginResponse.uid;
        try
        {
            user.ABName = (string)loginResponse.abtest.GetValueOrDefault("pack_name", "0");
            Dictionary<string, object> parameterValues = new Dictionary<string, object>();
            if (loginResponse.abtest.TryGetValue("parameter_value", out object value))
            {
                parameterValues = JsonConvert.DeserializeObject<Dictionary<string, object>>(value.ToString());
            }
            Type userType = typeof(UserData);
            foreach (var kvp in parameterValues)
            {
                PropertyInfo prop = userType.GetProperty(kvp.Key, BindingFlags.Public | BindingFlags.Instance);
                if (prop == null)
                {
                    FieldInfo field = userType.GetField(kvp.Key, BindingFlags.Public | BindingFlags.Instance);

                    if (field != null)
                    {
                        field.SetValue(user, Convert.ChangeType(kvp.Value, field.FieldType));
                    }
                }
                else
                {
                    object convertedValue = Convert.ChangeType(kvp.Value, prop.PropertyType);
                    prop.SetValue(user, convertedValue, null);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError("ABtest参数解析失败！" + ex.Message);
        }

        if (loginResponse.is_version_upgraded)
        {
            GameDataManager.Instance.UserData.HasUnclaimedUpdateJoin = true;
        }

        GameDataManager.Instance.SetNewUser(user);

        // ★ bug111~114：老用户功能解锁持久化迁移。必须放在 SetNewUser 之后（此刻 user 才是真正生效的那份存档），
        //   且要在广告追踪引导流程 / 首页入口刷新之前完成。
        FeatureUnlockMigration.EnsureMigrated(user, loginResponse.is_version_upgraded);
    }


    public async void LoadWordVocabulary()
    {
        Debug.Log("开始加载词库资源");
        await WordVocabularyManager.Instance.LoadEntriesAsync();
        Debug.Log("完成加载词库资源");
    }

    /// <summary>
    /// 设置随机加载提示
    /// </summary>
    private void SetupRandomLoadingHint()
    {
        string key = LoadTextManager.Instance.GetNextText();
        string des = MultilingualManager.Instance.GetString(key, "hudie");
        if (des.Contains(" "))
        {
            des = des.Replace(" ", "\u00A0");
        }
        loadingHintText.text = des;
    }

    /// <summary>
    /// 主加载序列协程
    /// </summary>
    private IEnumerator LoadingSequence()
    {
        // 4. 资源加载与进度模拟（并行）
        Coroutine resourceLoad = StartCoroutine(LoadEssentialResources());
        Coroutine simProgress = StartCoroutine(SimulateLoadingProgress());

        yield return resourceLoad;
        yield return simProgress;

        // 保证最短加载时间
        float elapsed = Time.time - loadStartTime;
        if (elapsed < minLoadingTime)
            yield return new WaitForSeconds(minLoadingTime - elapsed);

        // ★ 广告追踪引导页没关之前不切场景：避免玩家"没看到加载页"就直接进游戏
        //   （引导页覆盖在加载页上方，此时加载其实已经在后台跑完了）
        yield return AdTrackingManager.EnsureInstance().WaitStartupFlowFinished();

        // 引导页关闭后，让玩家看到加载页进度走完这一帧再进游戏（版号信息/防沉迷提示都在这一屏）
        yield return new WaitForSecondsRealtime(EnterLobbyDelay);

        sceneLoadOperation.allowSceneActivation = true;
    }


    /// <summary>
    /// 模拟加载进度（确保最小加载时间）
    /// </summary>
    private IEnumerator SimulateLoadingProgress()
    {
        loadStartTime = Time.time;  // 先设置开始时间
        Loading.GetComponent<CanvasGroup>().DOFade(1, 0.1f);

        RectTransform sliderBackground = progressSlider.transform.GetChild(0).GetComponent<RectTransform>();
        Vector3 localStart = new Vector3(sliderBackground.rect.xMin, 0, 0);
        Vector3 localEnd = new Vector3(sliderBackground.rect.xMax, 0, 0);

        Vector3 worldStart = sliderBackground.TransformPoint(localStart);
        Vector3 worldEnd = sliderBackground.TransformPoint(localEnd);

        float startY = rollingObject.position.y;

        float elapsedTime = 0;
        float progress = 0;

        while (progress < 1f)
        {
            elapsedTime = Time.time - loadStartTime;
            progress = Mathf.Clamp01(elapsedTime / SimulatedProgressDuration);

            progressSlider.value = progress;
            Vector3 currentPos = Vector3.Lerp(worldStart, worldEnd, progress);
            currentPos.y = startY;
            rollingObject.position = currentPos;
            rollingObject.localEulerAngles = new Vector3(0, 0, -progress * 360f);
            yield return null;
        }
        Loading.GetComponent<CanvasGroup>().DOFade(0, 0.1f);
    }

    /// <summary>
    /// 加载核心游戏资源
    /// </summary>
    private IEnumerator LoadEssentialResources()
    {
        Debug.Log("开始预加载游戏资源");

        yield return AdvancedBundleLoader.SharedInstance.LoadAtlas(
           "ui_universal",
           "UI_Universal");

        //LoadFont();
        // 加载字体资源
        Font mainFont = AdvancedBundleLoader.SharedInstance.LoadFont(
             "stagefonts",
             "FZKTK");
        //loadingHintText.font = mainFont;

        // 并行加载其他关键资源
        yield return AdvancedBundleLoader.SharedInstance.LoadAtlas(
            "effect_sprite",
            "trailAltas");

        yield return AdvancedBundleLoader.SharedInstance.LoadMaterialResource(
            "effectsitemmats",
            "Circle");
       

        //预加载关卡文件
        StageHexController.Instance.LoadPackInfos();
        // 与 WT 保持一致：动态难度配置先初始化，并让出一帧，再初始化关卡控制器，
        // 避免 ChessStageController 建关时读到 DynamicHardIsOpen 仍为 0 的默认值
        ChessDynamicHardManager.Instance.Initialized();
        yield return null;
        ChessStageController.Instance.Initialized();
        // 开始场景加载
        yield return LoadMainSceneAsync();
    }

    private Sprite GetSprite(string spriteName)
    {
        return AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas(spriteName, "UI_Theme");
    }

    /// <summary>
    /// 异步加载主场景
    /// </summary>
    private IEnumerator LoadMainSceneAsync()
    {
        sceneLoadOperation = SceneManager.LoadSceneAsync("GameLobby");
        sceneLoadOperation.allowSceneActivation = false;
        Debug.Log("开始加载主场景");

        // 原来是一个无超时的 WaitUntil：三条条件（场景进度 / 模拟进度条 / 登录）是「与」关系，
        // 任一条永久为 false 就会永久停在加载页，日志里也只留一句「开始加载主场景」，
        // 真机/编辑器都无法自愈，也看不出卡在哪一条。这里改成带超时的轮询 + 现场打印 + 兜底放行。
        float deadline = Time.realtimeSinceStartup + MainSceneWaitTimeout;
        while (!(sceneLoadOperation.progress >= 0.9f && progressSlider.value >= 1f && isLogined))
        {
            if (Time.realtimeSinceStartup > deadline)
            {
                Debug.LogError($"[Loading] 主场景加载等待超过 {MainSceneWaitTimeout}s 仍未满足条件："
                    + $"sceneProgress={sceneLoadOperation.progress:F3}, "
                    + $"sliderValue={progressSlider.value:F3}, "
                    + $"isLogined={isLogined}, timeScale={Time.timeScale}, frame={Time.frameCount}");

                // 场景本身已就绪，只是模拟进度条被冻住（典型：timeScale=0、或编辑器失焦停帧）
                // → 直接把进度条补满放行，别让玩家永远停在 100% 之前的加载页。
                if (sceneLoadOperation.progress >= 0.9f && isLogined)
                {
                    progressSlider.value = 1f;
                    break;
                }

                // 场景加载本身推不动（如 AssetDatabase 事务失败），再等一轮，但每轮都会留下一条 error。
                deadline = Time.realtimeSinceStartup + MainSceneWaitTimeout;
            }
            yield return null;
        }

        Debug.Log("主场景加载完成");
    }

}