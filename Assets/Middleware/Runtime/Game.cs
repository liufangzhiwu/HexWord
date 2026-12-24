using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
#if UNITY_OPENHARMONY
using OpenHarmonyKits.Param;
#endif
using UnityEngine;
#if UNITY_HUAWEI
using UnityEngine.HuaweiAppGallery;
#endif
using UnityEngine.Networking;

namespace Middleware
{
    public enum CommonErrorType
    {
        LoginFail,
        ExitPopup,
    }
    
    public class Game : MonoBehaviour
    {
        public static Game self;
        public IAds Ads { private set; get; }
        public IAttribute Attributes { private set; get; }
        public IAccounts Accounts { private set; get; }
        public IAnalytics Analytics { private set; get; }
        public IShop Shop { private set; get; }
        public IPushs Pushs { private set; get; }
        
        public Transform _uiRoot;
        public CommonErrorType CurrentErrorType { private set; get; }

        public static bool IsNetworkActive { private set; get; }

        private GameObject NetErrorView;
        
        public bool isRigistered = false;
        
        public LoginState State { get; set; }
        
        
        private void Awake()
        {
            if (self != null && self != this)
            {
                // 场景重载（如 Start 重新加载）会再实例化一个 Game：
                // 旧实例已 DontDestroyOnLoad 常驻，这里销毁重复实例并跳过初始化，
                // 否则 CreateAttribute/CreateAnalytic 等会重复执行，导致归因激活重复上报。
                Destroy(gameObject);
                return;
            }
            if (self == null)
            {
                self = this;
                DontDestroyOnLoad(gameObject);
            }
            //gameObject.AddComponent<UnityTimer>();

            StartCoroutine(CheckNetworkConnection());
            CreateAnalytic();
            // 归因在启动阶段初始化：激活事件(1)必须不依赖登录，
            // 也不能被广告/商店等后续模块的异常连带影响
            CreateAttribute();
            InitManagers();
        }

        private void Update()
        {
            // 监听安卓系统返回键 (全面屏侧滑)：按「场景 / 关卡 / 弹窗」分别路由，
            // 规则见 BackGestureRouter（Start→退出面板；大厅/结算→去闯关；拼字关→暂停；六边形关→回主页；弹窗→关闭）
            //
            // 鸿蒙：系统返回手势由 entry/pages/Index.ets 的 onBackPress 拦截（吃掉系统默认退出），
            //       经 SDKManager.NotifyBackGesture() → TuanjieSendMessage → PushMessageReceiver.OnBackGestureSignal
            //       调同一个 BackGestureRouter.HandleBackGesture()。两条通道都开也无妨，路由内部做了去抖。
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                BackGestureRouter.HandleBackGesture();
            }
        }

        /// <summary>
        /// 调试用：手动触发「退出游戏」弹窗。
        /// 用法：Play 时在 Hierarchy 选中 Game 物体 → 组件右上角齿轮 → 「调试/触发退出游戏面板」。
        /// （[ContextMenu] 只在编辑器里有入口，正式包不会有这个菜单，可安全留着。）
        /// 注意：ShowQuitGamePanel 现在由 QuitPanel 统一管理（单实例复用），不会叠层。
        /// </summary>
        [ContextMenu("调试/触发退出游戏面板")]
        public void DebugShowQuitGamePanel()
        {
            if (_uiRoot == null)
            {
                Debug.LogWarning("[QuitPanel] _uiRoot 未初始化，退出面板不会实例化（此时调了也没反应）");
                return;
            }
            Debug.Log("[QuitPanel] 手动触发退出面板，CurrentErrorType=ExitPopup");
            ShowQuitGamePanel();
        }

        public void InitGame()
        { 
            CreateAccounts();
            StartCoroutine(WaitLoginedCreateShop());
        }
        
        private IEnumerator WaitLoginedCreateShop()
        {
            yield return new WaitUntil(()=>Accounts.IsLogin);

            CreateAd();
            CreateShop();
            CreatePush();
        }


        /// <summary>
        /// 鸿蒙：请求 APP_TRACKING_CONSENT（广告追踪 / OAID）系统授权框。
        /// 注意：
        ///   1) 只负责"弹权限框 + 拉起 ArkTS 侧授权请求"，不加载 Banner；
        ///      Banner 的加载/展示/关闭见 Ads_harmony 的 LoadBannerAD / ShowBanner / HideBanner。
        ///   2) 授权框的"弹出时机"由 AdTrackingManager 控制（引导页点"继续"之后才调用），
        ///      不要一进加载页就调，否则会抢在广告追踪引导页之前弹系统权限框。
        ///   3) 允许/拒绝都会通过 TuanjieSendMessage → PushMessageReceiver.OnOAIDClosedSignal 回到 Unity，
        ///      埋点（Pop_up / Pop_accept / Pop_refuse）统一在 AdTrackingManager 里上报。
        /// </summary>
        public void RequestTrackingConsent()
        {
#if UNITY_OPENHARMONY
            // ★ 需求：只有引导页点「继续」（或玩家在设置里主动点「广告关联」）才允许拉起系统追踪弹窗。
            //   这里做最后一道硬约束 —— 任何绕过引导页的调用都会被挡掉，不会抢在引导页之前弹系统框。
            if (!AdTrackingPromptGate.Consume())
            {
                Debug.LogError("[OAID] 已拦截广告追踪授权请求：引导页还没点「继续」，系统弹窗只允许由引导页触发");
                return;
            }

            try
            {
                OpenHarmonyJSObject adsObj = OHSDKKitManager.OHKitAdsManagerObj;
                if (adsObj == null)
                {
                    // 触发一次初始化，拿到 ArkTS 侧 OHKitAdsManager 的实例
                    var _ = OHSDKKitManager.Instance;
                    adsObj = OHSDKKitManager.OHKitAdsManagerObj;
                }

                if (adsObj == null)
                {
                    Debug.LogWarning("[OAID] ArkTS 侧 OHKitAdsManager 未就绪，无法请求广告追踪授权");
                    return;
                }

                if (_trackingConsentCallback == null)
                    _trackingConsentCallback = new OpenHarmonyJSCallback(OnTrackingConsentCallback);

                adsObj.Call("RequestTrackingConsentOnUI", _trackingConsentCallback);
                Debug.Log("[OAID] 已请求广告追踪授权（APP_TRACKING_CONSENT）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[OAID] 请求广告追踪授权失败：" + e.Message +
                                 "（ArkTS 侧桥接方法未更新？需要重新导出鸿蒙工程）");
            }
#endif
        }

        /// <summary>兼容旧调用点：等同于 RequestTrackingConsent（早期语义是"加载 Banner 顺带拉授权框"）</summary>
        public void LoadAds_OAID()
        {
            RequestTrackingConsent();
        }

        /// <summary>
        /// 鸿蒙：静默查询 APP_TRACKING_CONSENT 当前是否已授权（不弹任何系统框）。
        /// 用于启动 / 回前台时核对授权状态（bug34：玩家去系统设置把"广告关联"改成禁止后，
        /// 存档里的状态不会变，导致 IAA 分层不刷新）。
        ///
        /// 实现：ArkTS 侧只调 abilityAccessCtrl.requestPermissionsFromUser ——
        ///   已同意 → 直接返回 granted；已拒绝 → 静默返回 -1（系统不会再弹框）；
        ///   从不去拉 requestPermissionOnSetting 兜底弹窗。
        /// 结果经 TuanjieSendMessage('PushMessageReceiver','OnOAIDQueryResult', state) 回传，
        /// state：'1' 已授权 / '0' 玩家拒绝 / '-1' 未决（系统没弹框 → Unity 侧不写存档）。
        /// ★ 需要重新导出鸿蒙工程（ArkTS 侧是新增的桥接方法），未更新时只会打一条 warning。
        /// </summary>
        public void QueryTrackingConsent()
        {
#if UNITY_OPENHARMONY
            // ★ 引导页正在等玩家点「继续」时一律不查：
            //   鸿蒙的 requestPermissionsFromUser 在权限"未决"时会直接弹系统框，
            //   这种"静默查询"会把系统框抢在引导页前面弹出来（本次需求要修的问题）。
            if (!AdTrackingPromptGate.CanQuerySilently)
            {
                Debug.Log("[OAID] 跳过广告追踪状态静默查询：引导页正在等待玩家点「继续」，查询在未决时会拉起系统框");
                return;
            }

            try
            {
                OpenHarmonyJSObject adsObj = OHSDKKitManager.OHKitAdsManagerObj;
                if (adsObj == null)
                {
                    var _ = OHSDKKitManager.Instance;
                    adsObj = OHSDKKitManager.OHKitAdsManagerObj;
                }

                if (adsObj == null)
                {
                    Debug.LogWarning("[OAID] ArkTS 侧 OHKitAdsManager 未就绪，无法静默查询广告追踪授权状态");
                    return;
                }

                if (_trackingConsentCallback == null)
                    _trackingConsentCallback = new OpenHarmonyJSCallback(OnTrackingConsentCallback);

                adsObj.Call("QueryTrackingConsentOnUI", _trackingConsentCallback);
                Debug.Log("[OAID] 已发起广告追踪授权状态静默查询");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[OAID] 静默查询广告追踪授权状态失败：" + e.Message +
                                 "（ArkTS 侧桥接方法未更新？需要重新导出鸿蒙工程）");
            }
#endif
        }

        /// <summary>
        /// 鸿蒙：无条件拉起「当前应用广告关联（APP_TRACKING_CONSENT）」权限设置弹窗。
        /// 与 RequestTrackingConsent 的区别：不先走标准授权请求 ——
        ///   已授权时 requestPermissionsFromUser 会静默直接返回、界面上什么都看不到；
        ///   而这里直接调 requestPermissionOnSetting（带开关的设置弹窗），开/关状态都能打开。
        /// 玩家关闭弹窗后，ArkTS 按最新状态经 TuanjieSendMessage('PushMessageReceiver',
        /// 'OnOAIDClosedSignal', '1'/'0') 回包，Unity 侧沿用原有回调刷新开关与埋点。
        /// ★ 需要重新导出鸿蒙工程（ArkTS 侧是新增的桥接方法），未更新时只会打一条 warning。
        /// </summary>
        public void OpenTrackingSettings()
        {
#if UNITY_OPENHARMONY
            // 设置弹窗也必须由用户动作触发（播放器点开「广告关联」），避免启动期被动弹出
            if (!AdTrackingPromptGate.Consume())
            {
                Debug.LogError("[OAID] 已拦截广告关联设置弹窗：没有用户主动点击（引导页未点「继续」/ 未点设置开关）");
                return;
            }

            try
            {
                OpenHarmonyJSObject adsObj = OHSDKKitManager.OHKitAdsManagerObj;
                if (adsObj == null)
                {
                    var _ = OHSDKKitManager.Instance;
                    adsObj = OHSDKKitManager.OHKitAdsManagerObj;
                }

                if (adsObj == null)
                {
                    Debug.LogWarning("[OAID] ArkTS 侧 OHKitAdsManager 未就绪，无法打开广告关联设置");
                    return;
                }

                if (_trackingConsentCallback == null)
                    _trackingConsentCallback = new OpenHarmonyJSCallback(OnTrackingConsentCallback);

                adsObj.Call("OpenTrackingSettingsOnUI", _trackingConsentCallback);
                Debug.Log("[OAID] 已请求打开广告关联权限设置弹窗");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[OAID] 打开广告关联设置失败：" + e.Message +
                                 "（ArkTS 侧桥接方法未更新？需要重新导出鸿蒙工程）");
            }
#endif
        }

        /// <summary>
        /// 放行广告请求（鸿蒙专用）。
        /// 现在只用于"隐私协议已同意"这一个前置条件：广告追踪授权（APP_TRACKING_CONSENT）
        /// 不再是广告请求的前置条件（鸿蒙部分用户永远不会看到追踪系统弹窗，把它当硬前置会导致
        /// 整局无广告）。方法幂等；其它平台空实现。
        /// </summary>
        public void AllowAdRequests()
        {
#if UNITY_OPENHARMONY && !UNITY_EDITOR
            Ads_harmony.AllowAdRequests();
#endif
        }

#if UNITY_OPENHARMONY 
        private static OpenHarmonyJSCallback _trackingConsentCallback;

        private static object OnTrackingConsentCallback(params OpenHarmonyJSObject[] args)
        {
            // 授权结果不走这里，统一由 ArkTS 的 TuanjieSendMessage → PushMessageReceiver.OnOAIDClosedSignal 回传
            return true;
        }
#endif
        
        private void InitManagers()
        {
	        GameDataManager.Instance.Init();
            LoadTextManager.Instance.Init();
	        //AudioManager.Instance.Init();
            LimitTimeManager.Instance.Init();
            StreakManager.Instance.Init();
            ThemeManager.Instance.Init();
            AchievementManager.Instance.Init();
            PushManager.Instance.Init();
        }
        
        private void CreateAccounts()
        {
#if UNITY_EDITOR
            Accounts = new Account_android();
#elif UNITY_ANDROID&&!UNITY_HUAWEI
            Accounts = new Account_android();
#elif UNITY_HUAWEI&&!UNITY_EDITOR
            Accounts = new Account_huaweiandroid();
#elif UNITY_OPENHARMONY
            Accounts = new Account_harmony();
#endif
            Accounts.Init(0.001f);
            Debug.LogWarning("CreateAccounts 创建完成");
        }
    
        private void CreateAd()
        {
#if UNITY_EDITOR
            Ads = new Ads_android();
#elif UNITY_HUAWEI
            Ads = new Ads_huawei();
#elif UNITY_IOS
            Ads = new Ads_ios();
#elif UNITY_OPENHARMONY
            Ads = new Ads_harmony();
#endif
            Ads.Init(0.2f);
        }
    
        private void CreateAttribute()
        {
            // 归因初始化失败不能影响游戏主流程，单独兜底
            try
            {
#if UNITY_EDITOR
                Attributes = new EmptyAttribution();
                Attributes.Init(0.1f);
#elif UNITY_HUAWEI
                // 华为安卓：客户端查智能分包(channel/taskid/callback) + AGC 服务端事件回传
                Attributes = new HuaWeiAttribution();
                 Attributes.Init(0.1f);
#elif UNITY_OPENHARMONY&&!UNITY_EDITOR
                // 鸿蒙：客户端无渠道查询接口，走「应用归因服务」登记转化事件，
                // 归因结果由华为回传服务端
                Attributes = new HarmonyAttribution();
                Attributes.Init(0.1f);
#else
                // iOS / 非华为安卓 / 编辑器：暂无归因实现
                Attributes = new EmptyAttribution();
                 Attributes.Init(0.1f);
#endif
               
                // 便于在 hilog 里确认实际走的归因实现（排除"包没更新"的干扰）。
                // 用 Warning 级：部分日志导出工具会过滤 Info 级。
                Debug.LogWarning($"[Attr] 归因实现已就绪: {Attributes.GetType().Name}, delay=0.1s");
            }
            catch (Exception e)
            {
                Debug.LogError("[Attr] 归因初始化失败: " + e.Message);
            }
        }
        
        private void CreateAnalytic()
        {
#if UNITY_ANDROID
            Analytics = new Analytics_android();
#elif UNITY_IOS
            Analytics = new Analytics_ios();
#elif UNITY_OPENHARMONY
            Analytics = new Analytics_harmony();
#endif
            Analytics.Init(0.5f);
        }
        
        private void CreateShop()
        {
#if UNITY_EDITOR
            Shop = new Shop_android();
#elif UNITY_HUAWEI
            Shop = new Shop_huawei();
#elif UNITY_IOS
            Shop = new Shop_ios();
#elif UNITY_OPENHARMONY
            Shop = new Shop_harmony();
#endif
            Shop.Init(0.2f);
        }
        
        private void CreatePush()
        {
#if UNITY_HUAWEI
             //Pushs = new Push_harmony();
#elif UNITY_IOS
            
#elif UNITY_OPENHARMONY
            Pushs = new Push_harmony();
            Pushs.Init(0.5f);
#endif
        }
        
        public void PauseGame()
        {
            Time.timeScale = 0;
            AudioListener.pause = true;
            Ads.IsPlaying = true;
        }
    
        public void ResumeGame()
        {
            Time.timeScale = 1;
            AudioListener.pause = false; 
#if UNITY_OPENHARMONY&&!UNITY_EDITOR
            Ads.IsPlaying = false;
#endif
        }
        
        // ===== 自动过关（DebugMenu「自动过关」开关）倍速档位 =====
        /// <summary>第 1、2 关（新手期）用的倍速</summary>
        private const float AutoPassTimeScaleFrontLevel = 3f;
        /// <summary>第 3 关及以后用的倍速</summary>
        private const float AutoPassTimeScaleNormalLevel = 2f;
        /// <summary>仍走 AutoPassTimeScaleFrontLevel 的关卡上限（含本关）</summary>
        private const int AutoPassFrontLevelMax = 2;

        public void Ratex2Game()
        {
            Time.timeScale = GetAutoPassTimeScale();
            AudioListener.pause = false; 
#if UNITY_OPENHARMONY&&!UNITY_EDITOR
            Ads.IsPlaying = false;
#endif
        }

        /// <summary>
        /// 自动过关换关时刷新倍速（第 1、2 关 5 倍速，其余 2 倍速）。
        /// ★ 与 Ratex2Game 分开的原因：这里只动 timeScale，不碰 AudioListener 与广告播放标记。
        ///   换关可能紧跟在插屏广告之后，此时把 Ads.IsPlaying 置 false 会误改广告状态。
        /// </summary>
        public void RefreshAutoPassTimeScale()
        {
            Time.timeScale = GetAutoPassTimeScale();
        }

        /// <summary>
        /// 自动过关倍速：第 1、2 关 5 倍速，其余关卡 2 倍速。
        /// 取不到关卡号时按「非前两关」处理，回落 2 倍速。
        /// </summary>
        private static float GetAutoPassTimeScale()
        {
            int stage = GetAutoPassCurrentStage();
            bool isFrontLevel = stage >= 1 && stage <= AutoPassFrontLevelMax;
            return isFrontLevel ? AutoPassTimeScaleFrontLevel : AutoPassTimeScaleNormalLevel;
        }

        /// <summary>
        /// 当前关卡号。口径与 AnalyticMgr.CurrentStageForProgressGate / ShopManager 保持一致：
        /// 拼字玩法取 CurrentChessStage，六边形（含词语消除）取 CurrentHexStage。
        /// 语义为「当前正在挑战的关卡」（通关后自动 +1）。
        /// </summary>
        private static int GetAutoPassCurrentStage()
        {
            var userData = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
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
        
        public string GetOAID()
        {
#if UNITY_OPENHARMONY
            // ★ 兼容两种落盘布局，避免"文件明明写了却读不到"导致广告请求带空 oaid：
            //   新包：{persistentDataPath}/files/oaid.txt（SendOAID.sendToFile 写 filesDir/files）
            //   旧包：{persistentDataPath}/oaid.txt（早期直接把 filesDir 当目标目录）
            var root = Application.persistentDataPath;
            var candidates = new[]
            {
                Path.Combine(root, "files", "oaid.txt"),
                Path.Combine(root, "oaid.txt"),
            };

            foreach (var filePath in candidates)
            {
                try
                {
                    if (!File.Exists(filePath)) continue;

                    var value = File.ReadAllText(filePath).Trim();
                    if (value.Length > 0) return value;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[OAID] 读取 {filePath} 失败：{e.Message}");
                }
            }

            return null;
#else
            return SystemInfo.deviceUniqueIdentifier;
#endif
        }

        /// <summary>
        /// 广告追踪授权状态变化后，通知广告模块丢弃 OAID 缓存、下次请求重新读盘。
        /// 背景：Ads_harmony._uniqueId 只在 SDK Init 时取过一次，而那一刻 oaid.txt 还没被
        /// ArkTS 侧写出来（授权回调之后才写），不刷新的话全屏广告请求会一直带空 oaid。
        /// </summary>
        public void RefreshOaidCache()
        {
#if UNITY_OPENHARMONY
            if (Ads is Ads_harmony harmonyAds)
            {
                harmonyAds.RefreshOaid();
            }
#endif
        }
        
        public string GetUniqueId()
        {
            return SystemInfo.deviceUniqueIdentifier;
        }
        
        private IEnumerator CheckNetworkConnection()
        {
            while (true)
            {
                bool isSuccess = false;
                using (UnityWebRequest request = UnityWebRequest.Head("https://www.apple.com/library/test/success.html"))
                {
                    // 设置超时 5 秒
                    request.timeout = 5;
                    request.SendWebRequest();

                    float startTime = Time.time;
                    while (!request.isDone && Time.time - startTime < 5.5f)
                    {
                        yield return null;
                    }

                    // 成功条件：没有网络错误且 HTTP 状态码为 2xx 或 3xx
                    if (!request.isNetworkError && !request.isHttpError)
                    {
                        isSuccess = true;
                    }
                    else
                    {
                        // 可选：记录错误码便于调试
                        Debug.Log($"网络检测失败: {request.error}");
                    }
                }

                IsNetworkActive = isSuccess;
                yield return new WaitForSeconds(5);
            }
        }

        public void ShowLoginErrorPanel()
        {
            if(_uiRoot == null) return;
            
            CurrentErrorType = CommonErrorType.LoginFail;
            GameObject pg = Resources.Load<GameObject>("Privacy/NetErrorView");
            if (NetErrorView == null)
            {
                NetErrorView = Instantiate(pg, _uiRoot.transform);
            }
            
            NetErrorView.SetActive(true);
        }
        
        public void HideLoginErrorPanel()
        {
            if(_uiRoot == null) return;
           
            if (NetErrorView != null)
            {
                NetErrorView.SetActive(false);
            }
        }
        
        public void ShowQuitGamePanel()
        {
            if(_uiRoot == null) return;

            CurrentErrorType = CommonErrorType.ExitPopup;
            // 统一交给 QuitPanel 管理（单实例 + 按形态切按钮），不再每次 Instantiate 叠层
            if (QuitPanel.IsShowing) return;

            QuitPanel.Mode mode = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name
                                  == BackGestureRouter.SceneStart
                ? QuitPanel.Mode.ExitApp
                : QuitPanel.Mode.GoLevel;
            QuitPanel.Show(mode);
        }
    }

}

