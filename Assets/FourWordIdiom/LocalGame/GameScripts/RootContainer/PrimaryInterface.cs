using DG.Tweening;
using Middleware;
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主界面控制器 - 处理游戏主界面的UI逻辑和交互
/// </summary>
public class PrimaryInterface : UIWindow
{
    [Header("lOGO")]
    [SerializeField] private Image logo;       // 文字类型组件
    [Header("UI组件")]
    [SerializeField] private Button OverallBtn;         // 名人堂入口
    [SerializeField] private Button ZenRankBtn;         // 禅意排名按钮
    [Header("新手奖励活动")]
    [SerializeField] private BeginnerBonusEntryBtn _beginnerBonusEntryBtn; // 结算页右侧的新手奖励入口按钮组件

    [Header("礼包入口（破冰 / 限时折扣）")]
    [SerializeField] private Button breakIceGiftBtn;     // 破冰礼包入口（与结算页同一份登记）
    [SerializeField] private Button discountGiftBtn;     // 限时折扣/复购礼包入口
    //[SerializeField] private Button HexaBtn;         // 层层消按钮
    [Header("ButterflyGarden")]
    [SerializeField] private Button ButterflyBtn;
    [SerializeField] private GameObject ButterflyRedpoint;
    [SerializeField] private GameObject ButterflyLock;
    [SerializeField] private GameObject ButterflyUnlockText;
    [Header("UI LimitTime")]
    [SerializeField] private Button LimitTimeBtn;
    [SerializeField] private GameObject LimitTimeObj;
    [SerializeField] private GameObject LimitClaim;
    [SerializeField] private GameObject Worddouble;
    [SerializeField] private Text timetxt;
    [SerializeField] private Image limitOver;
    [SerializeField] private GameObject limitLock;
    [Header("UI Task")]
    [SerializeField] private GameObject TaskClaim;
    [SerializeField] private Button TasksBtn;
    [SerializeField] private Text tasktimetxt;
    [SerializeField] private Image taskOver;
    [SerializeField] private GameObject taskLock;
    
    [Header("UI Sign")]
    [SerializeField] private Button SevenSignBtn;
    [SerializeField] private Image notSign;
    [SerializeField] private Image fillSign;
    [Header("UI Fish")]
    [SerializeField] private Button FishBtn;
    [SerializeField] private GameObject FishClaim;
    [SerializeField] private Image fishwifiimage;
    [SerializeField] private Text fishtimetext;
    [SerializeField] private Image fishrankimage;
    [SerializeField] private Text fishrankcount;
    [SerializeField] private GameObject fishLock;   // 捕鱼入口锁图标（WT 预留，未挂则为空）

    /// <summary>
    /// 竞速「可结算」感叹号角标的贴图名（UI_Universal 图集）。
    /// gan.png（51×51）本身就是**带样式的感叹号**，直接整张贴上去，不再拼 "!" 文本。
    /// 图集里没有时退回灰底 + "!"（老表现），并在日志里提示。
    /// </summary>
    private const string FishExclamSprite = "gan";
    /// <summary>感叹号图缺失时的兜底底图（灰底 + 文本 "!"）</summary>
    private const string FishExclamFallbackSprite = "fishbtngrey";
    /// <summary>名次文本的原始字号，用于感叹号放大后还原</summary>
    private int fishRankCountDefaultFontSize = -1;
    /// <summary>名次文本原始的「自动适配字号」开关（感叹号要放大，需临时关掉 BestFit）</summary>
    private bool fishRankCountDefaultBestFit = true;
 
    [Header("UI Butterfly")]
    [SerializeField] private GameObject ButterflyTime;
    public GameObject GoldLeafredpoint;
    [Header("UI Headers")]
    [SerializeField] private Button HeadBtn;
    [SerializeField] private Image headicon;
    [SerializeField] private Image headBorder;
    [SerializeField] private GameObject headRedpoint;
    [SerializeField] private Button myThemeBtn; // 皮肤
    [SerializeField] private GameObject themeGoldLeafredpoint;
    [SerializeField] private GameObject themeLock;
    [SerializeField] private GameObject themeLockText;
    [SerializeField] private Button Puzzlebook;  // 生词本
    [SerializeField] private Button SettingBtn;

    // ===== 同步自 WT 1.9.8：开始关卡区 / 下一元素提示相关引用 =====
    [Header("UI 开始关卡")]
    [SerializeField] private Button GameStageBtn;          // 开始游戏按钮
    [SerializeField] private Text Stagetxt;                // 关卡文本
    [SerializeField] private GameObject hardStageTable;          // 困难模式
    [SerializeField] private GameObject extrahardStageTable;     // 特别困难模式
    /// <summary>「困难」标签下 0 号子对象的文本（显示当前关卡，懒查找并缓存）</summary>
    private Text _hardTagLevelTxt;
    /// <summary>「极难」标签下 0 号子对象的文本（显示当前关卡，懒查找并缓存）</summary>
    private Text _extraHardTagLevelTxt;
    [SerializeField] private Button ModeBtn;          // 模式选择按钮
    [SerializeField] private Animator ModeIndicator;  // 模式按钮指示器
    [SerializeField] private GameObject nextUnlockTip;    // 下一种游戏元素提示
    [SerializeField] private Image nextStageImage;        // 下一种游戏图片
    [SerializeField] private GameObject stageSpace;      // 有图片时占位
    [SerializeField] private GameObject specialStageContent; // 特殊关卡：content 里显示该关的图 + 关卡数

    [Header("配置参数")]
    [SerializeField] private float topPanelDelay = 0.01f; // 顶部面板显示延迟时间

    // ======================= 主页礼包入口（破冰 / 限时折扣） =======================
    /// <summary>礼包入口按钮倒计时协程</summary>
    private Coroutine _settlementGiftCoroutine;
    private GameObject _breakIceTimeObj;
    private Text _breakIceTimeText;
    private GameObject _discountTimeObj;
    private Text _discountTimeText;
    /// <summary>刷新重入保护（ClearSettlementGift 会同步回调刷新事件）</summary>
    private bool _refreshingGiftEntry;

    /// <summary>
    /// 大厅展示动画倍速：2 = 入场动画快一倍（MainShow 原约 0.97s → 约 0.49s）
    /// </summary>
    private const float LobbyEnterSpeed = 2f;

    /// <summary>顶部面板入场后到金币层刷新的常规等待</summary>
    private const float TopPanelRevealGap = 0.3f;

    /// <summary>首次从加载页进大厅时的衔接等待（顶栏已按 2x 播放）</summary>
    private const float TopPanelRevealGapFast = 0.15f;

    /// <summary>
    /// 一次性标记：next 次显示大厅时使用 2 倍速入场动画。
    /// 由 GameCoreManager 在「加载完成 → 首次进大厅」时置位，消费后立刻清空，
    /// 保证从排行榜/商店/关卡等界面返回大厅时仍是正常速度。
    /// </summary>
    public static bool FastEnterOnce = false;

    /// <summary>本次显示是否走了加速入场（供 ShowTopPanel 同步顶栏节奏）</summary>
    private bool _fastEnterThisShow;
    
    private void Start()
    {
        //logo.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromBundle(ToolUtil.GetLanguageBundle(),"ui_logo");
        if (!GameDataManager.Instance.UserData.IsFirstLaunch)
        {
            ModeIndicator.speed = 0.5f;
        }
    }

    /// <summary>
    /// 初始化按钮事件
    /// </summary>
    protected override void InitializeUIComponents()
    {      
        GameStageBtn.AddVibraClickAction(OnPlayClick);
        ModeBtn.AddClickAction(OnModeClick);
        SevenSignBtn.AddVibraClickAction(ShowSevenSignScreen);
        LimitTimeBtn.AddClickAction(ClickLimintTime);
        TasksBtn.AddClickAction(OnTaskClick);
        HeadBtn.AddVibraClickAction(OnHeadClick);
        FishBtn.AddClickAction(OnFishClick);
        
        ButterflyBtn.AddClickAction(OnButterflyClick);
        //HexaBtn.AddClickAction(ClickHexaBtnClick);
        
        myThemeBtn.AddVibraClickAction(OnClickMyThemeBtn);
        Puzzlebook.AddVibraClickAction(OnClickPuzzleVocabulary);
        SettingBtn.AddVibraClickAction(OnSetClick);

        // ======================= 主页礼包入口（破冰 / 限时折扣） =======================
        // 默认隐藏，由 RefreshSettlementGiftEntry 按 ShopManager 的结算礼包登记决定
        if (breakIceGiftBtn != null)
        {
            breakIceGiftBtn.AddVibraClickAction(OnBreakIceGiftBtnClick);
            breakIceGiftBtn.gameObject.SetActive(false);
        }
        if (discountGiftBtn != null)
        {
            discountGiftBtn.AddVibraClickAction(OnDiscountGiftBtnClick);
            discountGiftBtn.gameObject.SetActive(false);
        }
    }
    
    /// <summary>
    /// 当对象启用时调用
    /// </summary>
    protected override void OnEnable()
    {
        // 只有「加载页 → 首次进大厅」这一次走 2 倍速入场（MainShow 原 0.6 倍速 / 0.583s clip ≈ 0.97s）；
        // 从排行榜、商店、关卡等界面返回大厅时保持正常速度。
        _fastEnterThisShow = FastEnterOnce;
        FastEnterOnce = false;
        if (_fastEnterThisShow)
            PlayEnterAtSpeed(LobbyEnterSpeed);

        // 主页出现的第一帧就同步顶部状态：把结算页残留的「关内成语」入口收掉，避免一闪而过
        EventDispatcher.instance.TriggerUpdateLayerCoin(false, true, false);

        InitUI();
        GameCoreManager.Instance.PanelState = PanelState.MainMenuPanel;
        InitUI();
        //EnhancedVideoController.Instance.PlayVideo();
        LimitTimeManager.Instance.OnLimitTimeBtnUI += InitLimtBtnUI;
        DailyTaskManager.Instance.OnDailyTaskBtnUI += UpdateDailyTaskBtnUI;
        DailyTaskManager.Instance.OnDailyButterflyTaskUI += UpdateButterflyTime;
        EventDispatcher.instance.OnChangeHeadIconUpdateUI += UpdateHeadBtnUI;
        // ★ 蝶蛹来源不止关卡（限时灯笼 / 签到 / 调试），统一监听变化，入口进度与红点即时刷新
        EventDispatcher.instance.OnButterflyPupaChanged += RefreshButterflyEntry;
        FishInfoController.Instance.OnFishTimeUpdated += UpdateFishTime;
        EventDispatcher.instance.OnChangeGoldUI += InitUI;
        if (OverallRankingManager.Instance != null)
        {
            OverallRankingManager.Instance.OnAuditConfigLoaded += OnAuditConfigRefreshUI;
        }
    
        CheckButtonsIsOpen();
        StartCoroutine(ShowTopPanel());
        UpdateHeadBtnUI();
        StartCoroutine(CheckOverallRankBtn());
        Game.self.Ads?.HideBanner();
        StartCoroutine(CheckZenRankBtn());
        
        StartCoroutine(CheckLobbyPopupsRoutine());
        DailyTaskManager.Instance.UpdateMaxButterflyTime();
        
        ThemeManager.Instance.OnSkinRedPointChanged += OnRedPointChanged;
        OnRedPointChanged(ThemeManager.Instance.IsSkinRedPointActive);
        
        GameCoreManager.Instance.SetBackgroundImage(new Color(1,1,1,1));
        SevenSignBtn.gameObject.SetActive(StreakManager.Instance.UnlockStreak());
        
        ThemeManager.Instance.themeButton = myThemeBtn.gameObject;
        
        GameCoreManager.Instance.UpdateMyPersonInfo();
        
        string numStr = GameDataManager.Instance.UserData.Zenlevel;
        int zenLevel = int.Parse(numStr.Substring(numStr.Length - 2));
        AchievementManager.Instance.AddAvatarFrameItems(AvatarUnlockType.FlowerRank, zenLevel);

        // 主页礼包入口：订阅登记变化 + 进场立刻按当前登记刷新一次
        if (ShopManager.shopManager != null)
            ShopManager.shopManager.OnSettlementGiftChanged += RefreshSettlementGiftEntry;

        // 审核配置是异步拉取的：就绪后要按「审核态破冰周卡入口解锁」再判一次
        if (ShopManager.shopManager != null)
            ShopManager.shopManager.OnAuditConfigLoaded += OnShopAuditConfigLoaded;

        // ★ 活动期间进主页就要看到入口：结算页登记是内存态，重启/换场景会丢，
        //   所以进主页先按活动条件补登记一次（只登记不弹窗），再刷新显隐。
        RefreshHomeGiftEntryOnEnter();
        StartCoroutine(RefreshHomeGiftEntryDelayed());

        // ★ 竞速失败页（CompetitionFail）领完安慰莲花分后回主页：补播与结算页同款动效
        //   （分数上涨 + 莲花飞入莲心榜入口）。失败页里播会被关闭动画盖住，所以登记到
        //   CustomFlyInManager，等主页显示后再消费。
        PlayPendingZenFlyIn();
    }

    /// <summary>
    /// 有没有正在跑的莲花飞入协程（防止 OnEnable 与失败页显式调用重复播同一笔）
    /// </summary>
    private bool _zenFlyRunning;

    /// <summary>
    /// 主页「禅意分滚动」期间的循环音效（与结算页 ChessFinishView 同一口径）。
    /// 竞速失败领到安慰莲花分后，回主页把分数从旧值滚到新值这一段要出声。
    /// </summary>
    private const string ZenRollSfxName = "event_rank_change";

    /// <summary>
    /// 消费「竞速失败页领到的莲花分」并播放飞入动效。
    /// ★ 主页在竞速过程中可能一直保持 active（竞速面板只是盖在上面），
    ///   此时关闭失败页后再 ShowPanel(PrimaryInterface) 不会触发 OnEnable，
    ///   所以 CompetitionFail 关闭时会显式调用本方法；两处都走这里，内部做了判空与防重入。
    /// </summary>
    public void PlayPendingZenFlyIn()
    {
        if (_zenFlyRunning) return;
        if (CustomFlyInManager.Instance == null || !CustomFlyInManager.Instance.HasPendingZen) return;

        _zenFlyRunning = true;
        StartCoroutine(PlayPendingZenFlyInRoutine());
    }

    /// <summary>
    /// 消费「竞速失败页领到的莲花分」，在主页上补播（顺序按美术要求）：
    ///   ① 先把 <c>ZenTable/loust/Text</c> 的分数从旧值逐级加到新值；
    ///   ② 加完后，从 <c>ZenTable/loust</c> 这朵莲花的位置起飞；
    ///   ③ 飞向主页 ZenRank 按钮并落下（按钮吸收弹跳 + 刷新名次）。
    /// 时长/音效与关卡结算页 ChessFinishView.PlayZenLotusFlyAnim 一致。
    /// </summary>
    private IEnumerator PlayPendingZenFlyInRoutine()
    {
        var fly = CustomFlyInManager.Instance;
        if (fly == null || !fly.HasPendingZen)
        {
            _zenFlyRunning = false;
            yield break;
        }

        // 等主页入场动画与顶栏落位，否则起飞点/落点坐标都还没稳定
        yield return new WaitForSeconds(0.35f);

        int amount = fly.TakePendingZen();
        if (amount <= 0)
        {
            _zenFlyRunning = false;
            yield break;
        }

        OverallEntranceButton entrance = OverallBtn != null ? OverallBtn.GetComponent<OverallEntranceButton>() : null;
        ZenRankButton rankComp = ZenRankBtn != null ? ZenRankBtn.GetComponent<ZenRankButton>() : null;

        // ① 先加分：在 ZenTable/loust/Text 上把分数从旧值逐级滚到新值。
        //   ★ 失败页关面板前就已入账，所以先退回旧值再滚，否则玩家看不到「分数变化」。
        //   ★ 首次上榜时入口可能还藏着（禅意值为 0 时整块隐藏），先按新分刷一次让它显示出来再滚。
        if (entrance != null) entrance.RefreshState();

        bool hasScoreAnchor = entrance != null
                              && entrance.ZenScoreAnchor != null
                              && entrance.ZenScoreAnchor.gameObject.activeInHierarchy;
        if (hasScoreAnchor)
        {
            entrance.HoldZenScoreBeforeRoll(amount);

            // ★ 竞速失败 → 主页「禅意分从旧值滚到新值」这段要出声：口径与结算页
            //   ChessFinishView 的禅意分滚动一致（开始滚就起播、分数加完立刻收掉）。
            //   走循环音源而不是一次性 PlaySoundEffect：滚动时长不固定（按分差/帧率），
            //   一次性播放会在数字还没加完时断掉。
            AudioSource rollSfx = AudioManager.Instance != null
                ? AudioManager.Instance.PlaySoundEffectLoop(ZenRollSfxName)
                : null;

            bool rolled = false;
            entrance.RollZenScore(amount, () =>
            {
                rolled = true;
                // 滚完立刻收，避免和后面莲花飞入的 BtnUnlock 叠在一起
                AudioManager.Instance.StopLoopSoundEffect(rollSfx);
            });

            // 兜底超时：Tween 被 Kill（切场景等）时不会回调，避免协程卡死
            float rollElapsed = 0f;
            while (!rolled && rollElapsed < 2f)
            {
                rollElapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            // 兜底收尾：RollZenScore 走了「分数无变化」分支或补间被 Kill 时也把循环音收掉
            AudioManager.Instance.StopLoopSoundEffect(rollSfx);
        }

        // ② 落点：主页 ZenRank 按钮（需求指定）；未解锁/隐藏时退到莲心榜入口（ZenTable）
        Transform target = null;
        if (ZenRankBtn != null && ZenRankBtn.gameObject.activeInHierarchy)
            target = ZenRankBtn.transform;
        else if (OverallBtn != null && OverallBtn.gameObject.activeInHierarchy)
            target = OverallBtn.transform;

        if (target == null)
        {
            Debug.LogWarning("[ZenFlyIn] 主页没有可见的莲心榜入口，跳过莲花飞入（莲花分已入账）");
            _zenFlyRunning = false;
            yield break;
        }

        // ③ 起点：ZenTable/loust（分数刚加完的那朵莲花）；不可用时退到失败页登记的莲花位置
        Vector3 start = hasScoreAnchor
            ? entrance.ZenScoreAnchor.position
            : (fly.TryGetPendingZenStart(out Vector3 pendingStart)
                ? pendingStart
                : target.position + new Vector3(0f, 240f, 0f));

        Debug.Log($"[ZenFlyIn] 分数已加到 {GameDataManager.Instance.UserData.overallZenScore}，莲花从 loust 起飞 (+{amount}) → {target.name}");

        bool landed = false;
        bool played = fly.PlayZenFlyToTarget(amount, start, target, () => landed = true);

        if (played)
        {
            // 兜底超时：序列被 Kill（切场景等）时不会回调，避免协程卡死
            float timeout = FinishFlowTiming.LotusPopScale + FinishFlowTiming.LotusFlyHold
                            + 0.18f + FinishFlowTiming.LotusFlyDuration + 0.5f;
            float elapsed = 0f;
            while (!landed && elapsed < timeout)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        // ④ 落地：砸中 ZenRank 按钮（含 CheckRankProgress）；落到入口本身时用入口弹跳
        if (rankComp != null && rankComp.gameObject.activeInHierarchy)
            rankComp.PlayAbsorbEffect(amount);
        else if (entrance != null)
            entrance.PlayZenLandingPunch();

        // 分数涨了名次可能变，同步拉一次最新排名
        if (rankComp != null && rankComp.gameObject.activeInHierarchy)
            rankComp.FetchMyCurrentRank();

        _zenFlyRunning = false;
    }

    /// <summary>进主页时补登记「破冰 / 限时折扣」入口并刷新显隐。</summary>
    private void RefreshHomeGiftEntryOnEnter()
    {
        if (ShopManager.shopManager != null)
            ShopManager.shopManager.TryEnsureHomeSettlementGiftEntry();

        RefreshSettlementGiftEntry();
    }

    /// <summary>
    /// 审核配置异步就绪：审核态专属的主页入口（破冰周卡）要按新配置重判一次。
    /// 否则首次进大厅时配置还没回来，入口就一直不显示。
    /// </summary>
    private void OnShopAuditConfigLoaded()
    {
        RefreshHomeGiftEntryOnEnter();
    }

    /// <summary>
    /// 兜底：极早期进主页时商店配置可能还没解析完（选包为空 → 登记不上），
    /// 稍后再补判一次，避免「活动期间第一次进主页没有入口」。
    /// </summary>
    private IEnumerator RefreshHomeGiftEntryDelayed()
    {
        yield return new WaitForSeconds(0.8f);

        if (ShopManager.shopManager == null || !isActiveAndEnabled) yield break;
        if (ShopManager.shopManager.CurrentSettlementGift != ShopManager.SettlementGiftKind.None) yield break;

        RefreshHomeGiftEntryOnEnter();
    }
    
    private void OnRedPointChanged(bool show)
    {
        if (themeGoldLeafredpoint != null)
            themeGoldLeafredpoint.SetActive(show);
    }
    
    private void OnClickMyThemeBtn()
    {
        if (GameCoreManager.Instance.PanelState == PanelState.MainMenuPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.PrimaryInterface);
        }else if (GameCoreManager.Instance.PanelState == PanelState.GamePingPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.ChessPlayArea);
        }else if (GameCoreManager.Instance.PanelState == PanelState.GameXiaoPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.GamePlayArea);
        }else if (GameCoreManager.Instance.PanelState == PanelState.GameHexPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.HexGamePlayArea);
        }
        
        SystemManager.Instance.HidePanel(PanelType.HeaderSection , true, () =>
        {
            SystemManager.Instance.ShowPanel(PanelType.MyThemeScreen);
        });
    }
    
    // ==========================================
    // 🌟 新增：专门管理大厅“按顺序弹窗”的协程
    // ==========================================
    private IEnumerator CheckLobbyPopupsRoutine()
    {
        //HexaBtn.gameObject.SetActive(false);
        // 稍微等一下（0.3秒），让大厅的底图和头部的 TopPanel 先加载完
        // 这样弹窗出来时，背后的画面是完整的，视觉体验更好
        yield return new WaitForSeconds(0.5f);
        // ==========================================
        // 3. 月度榜：每月赛季结算检查
        // ==========================================
        bool hasMonthlySettlement = false;
        yield return StartCoroutine(OverallRankingManager.Instance.CheckMonthlySettlementRoutine(
            (hasBool) =>
            {
                hasMonthlySettlement = hasBool;
            }));
        if (hasMonthlySettlement)
        {
            yield return new WaitUntil(() => !SystemManager.Instance.PanelIsShowing(PanelType.OverallSettlementScreen));
        }
        
        //更改为15关之后出现（16开始出现）
        // HexaBtn.gameObject.SetActive(ChessStageController.Instance.CurrentStage>15||StageController.Instance.CurrentStage>15 );
      
        // ==========================================
        // 1. 禅意榜：赛季结算检查
        // ==========================================
        bool hasTriggeredSettlement = false;
        yield return StartCoroutine(ZenRankManager.Instance.CheckAndShowSettlementRoutine(
            PanelType.PrimaryInterface, (res) => { hasTriggeredSettlement = res; }));

        if (hasTriggeredSettlement)
        {
            yield return new WaitUntil(() => !SystemManager.Instance.PanelIsShowing(PanelType.ZenRankStartScreen));
        }
        // ==========================================
        // 2. 如果已加入新赛季，再拉取当前榜单数据
        // ==========================================
        if (GameDataManager.Instance.UserData.isJoinedZenRank)
        {
            yield return StartCoroutine(ZenRankManager.Instance.FetchLeaderboardDataRoutine(GameDataManager.Instance.UserData.Zenlevel));
        }

        // ==========================================
        // 2. 禅意榜：主动拉取最新排名并赋值给按钮UI
        // ==========================================
        // 走到这里说明结算弹窗已处理完（或者根本没结算），通知按钮拉取最新的排名数据
        if (ZenRankBtn != null)
        {
            ZenRankButton rankBtn = ZenRankBtn.GetComponent<ZenRankButton>();
            if (rankBtn != null)
            {
                rankBtn.CheckRankProgress();

                // CheckRankProgress 可能在未解锁时把 ZenBtn 关掉，关掉后不能起协程
                if (rankBtn.gameObject.activeInHierarchy)
                {
                    rankBtn.FetchMyCurrentRank(); // 主动请求真实排名数据
                }
            }
        }
  
        // ==========================================
        // 💡 架构扩展示例：
        // 以后你所有的自动弹窗都可以按顺序写在这里，绝对不会打架！
        // ==========================================
        
        // 2. 比如检查每日签到
        // if (SignInManager.Instance.NeedShowSignIn())
        // {
        //     SystemManager.Instance.ShowPanel(PanelType.SignWaterScreen);
        //     yield return new WaitUntil(() => !SystemManager.Instance.PanelIsShowing(PanelType.SignWaterScreen));
        // }

        // 3. 比如检查离线挂机收益
        // yield return StartCoroutine(OfflineRewardManager.CheckRoutine());
    }
    private IEnumerator UpdateFishRankUI()
    {
        FishClaim.gameObject.SetActive(false);
        // 提取重复使用的SaveData引用
        //var fishSave = GameDataManager.MainInstance.FishUserSave;
        FishInfoController.Instance.RoundResultFishRank();
        UpdateFishRank();
        while (FishBtn.gameObject.activeSelf)
        {
            yield return new WaitForSeconds(0.5f);
            FishInfoController.Instance.RoundResultFishRank();
            yield return new WaitForSeconds(0.8f);
            
            foreach (var ai in GameDataManager.Instance.FishUserSave.aiSaveDatas)
            {
                FishInfoController.Instance.CheckAIPassLevel(ai.aiid,null);
            }
            
            UpdateFishRank();
        }
    }

    private IEnumerator CheckZenRankBtn()
    {
        ZenRankButton rankComp = ZenRankBtn.GetComponent<ZenRankButton>();
        if (rankComp == null) yield break;
        // 先执行一次初始化刷新
        rankComp.CheckRankProgress();
        
        if (!ZenRankManager.Instance.IsOpen())
            yield break;
        
        WaitForSeconds waitTime = new WaitForSeconds(0.5f);
        while (ZenRankBtn.gameObject.activeSelf)
        {
            yield return waitTime;
            rankComp.CheckRankProgress();
        }
    }
    
    private IEnumerator CheckOverallRankBtn()
    {
        OverallBtn.GetComponent<OverallEntranceButton>().RefreshState();
        WaitForSeconds waitTime = new WaitForSeconds(0.5f);
        while (OverallBtn.gameObject.activeSelf)
        {
            yield return waitTime;
            OverallBtn.GetComponent<OverallEntranceButton>().RefreshState();
        }
    }
    private void OnAuditConfigRefreshUI()
    {
        // 审核配置是异步拉取的：进大厅时 AuditConfig 可能还是默认值，导致排行榜入口先被判成隐藏。
        // 这里在配置就绪后无条件重算一次入口状态（原来只有「已开捕鱼」的玩家才会重算，等于低关卡玩家永远看不到入口）。
        var overallComp = OverallBtn != null ? OverallBtn.GetComponent<OverallEntranceButton>() : null;
        if (overallComp != null) overallComp.RefreshState();

        if (ZenRankBtn != null)
        {
            var zenComp = ZenRankBtn.GetComponent<ZenRankButton>();
            if (zenComp != null) zenComp.CheckRankProgress();
        }
    }
    #region 功能按钮
    private void OnSetClick()
    {
        SystemManager.Instance.ShowPanel(PanelType.OptionsView);
    }
    private void OnClickPuzzleVocabulary()
    {
        if (GameDataManager.Instance.UserData.levelMode == 1)
            StageHexController.Instance.IsEnterVocabulary = false;
        else if (GameDataManager.Instance.UserData.levelMode == 2)
            ChessStageController.Instance.IsEnterVocabulary = false;
       
        SystemManager.Instance.ShowPanel(PanelType.WordVocabularyScreen);
    }
    /// <summary>
    /// 点击选择游戏模式
    /// </summary>
    private void OnModeClick()
    {
        SystemManager.Instance.HidePanel(PanelType.HeaderSection);
        _windowAnimator.SetBool("IsCollapse", true);
        SystemManager.Instance.ShowPanel(PanelType.SelectMode);
    }
    
    private void OnFishClick()
    {
        if (GameCoreManager.Instance.IsNetworkActive)
        {
            // ★ 用 NeedMatchOnEntry 统一判定：未匹配过才走 CompetitionStart（加入+假匹配）；
            //   已匹配待开始 / 已开局都直接进 DashCompetition，不重复匹配。
            if (GameDataManager.Instance.FishUserSave.NeedMatchOnEntry())
            {
                SystemManager.Instance.ShowPanel(PanelType.CompetitionStart);
                //GameDataManager.MainInstance.FishUserSave.UpdateOpenTime();
            }
            else
            {
                
                if (GameCoreManager.Instance.PanelState == PanelState.MainMenuPanel)
                {
                    SystemManager.Instance.HidePanel(PanelType.PrimaryInterface);
                }else if (GameCoreManager.Instance.PanelState == PanelState.GamePingPanel)
                {
                    SystemManager.Instance.HidePanel(PanelType.ChessPlayArea);
                }else if (GameCoreManager.Instance.PanelState == PanelState.GameXiaoPanel)
                {
                    SystemManager.Instance.HidePanel(PanelType.GamePlayArea);
                }else if (GameCoreManager.Instance.PanelState == PanelState.GameHexPanel)
                {
                    SystemManager.Instance.HidePanel(PanelType.HexGamePlayArea);
                }
        
                SystemManager.Instance.HidePanel(PanelType.HeaderSection , true, () =>
                {
                    SystemManager.Instance.ShowPanel(PanelType.DashCompetition);
                });
            }
        }
        else
        {
            MessageSystem.Instance.ShowTip(MultilingualManager.Instance.GetString("RestorePurchasesTips01"), false);
        }
    }
    
    private void OnHeadClick()
    {
        // SystemManager.Instance.HidePanel(PanelType.HeaderSection,true, () =>
        // {
            SystemManager.Instance.ShowPanel(PanelType.PersonInfoScreen);
        // });
        // SystemManager.Instance.HidePanel(PanelType.PrimaryInterface);
    }
    
    private void UpdateFishTime(string time="")
    {
        // 未解锁时入口整块隐藏（CheckFishBtnUI 统一控制），这里不能被活动时间文本反向点亮。
        if (!FishBtn.interactable) return;

        // 断网态由 UpdateFishRank 统一渲染（wifi 图标 + 隐藏文本），这里不要反向把文本点亮
        if (!GameCoreManager.Instance.IsNetworkActive) return;

        // 入口显隐（每天 8:00 开启，次日 0:00 关闭）
        if (FishInfoController.Instance.IsOpen())
        {
            FishBtn.gameObject.SetActive(FishInfoController.Instance.GetOpenFishFunction());
        }

        // 文本/角标统一由 UpdateFishRank 重算（三态：剩余时间 / a/X / 已完成）
        UpdateFishRank();
    }
    
    
    /// <summary>
    /// 竞速入口角标与状态刷新（需求口径）：
    ///   0) 未解锁        → 入口整块隐藏（CheckFishBtnUI 控制），不显示带锁态；
    ///   1) 断网          → 断网态（wifi 图标 + 图标置灰 + 隐藏文本/角标），点击只提示、不进活动页；
    ///   2) 本轮已结束未领 → 角标变感叹号，文本「已完成」，提示可进入结算；
    ///   3) 有排名        → 角标「#N」，与莲心榜同格式；
    ///   4) 无排名        → 无角标。
    /// 文本三态（未加入=活动剩余时间 / 进度中=a/X / 完成=已完成）由 GetEntryText() 统一给出。
    /// </summary>
    private void UpdateFishRank()
    {
        // ---------- 0) 未解锁：入口整块隐藏，不渲染带锁态 ----------
        if (!FishBtn.interactable)
        {
            FishBtn.gameObject.SetActive(false);
            if (FishBtn.transform.parent != null)
                FishBtn.transform.parent.gameObject.SetActive(false);
            return;
        }

        var save = GameDataManager.Instance.FishUserSave;
        // 「有排名」的判定：本轮已开始（roundstarttime 非空）且算出过名次
        bool hasRank = save.rank > 0 && !string.IsNullOrEmpty(save.roundstarttime);

        // ---------- 2) 断网：断网态 ----------
        if (!GameCoreManager.Instance.IsNetworkActive)
        {
            fishwifiimage.gameObject.SetActive(true);
            HideFishRankBadge();
            FishClaim.gameObject.SetActive(false);
            // 文本隐藏，避免和 wifi 图标叠在一起
            fishtimetext.gameObject.SetActive(false);
            SetFishTimeBg(false);
            SetFishIconDimmed(true);
            return;
        }

        fishwifiimage.gameObject.SetActive(false);
        SetFishIconDimmed(false);
        FishClaim.gameObject.SetActive(false);

        // 活动时间窗兜底：每天 8:00 开、次日 0:00 关。
        // 挂机跨 0 点时入口要能自动收起（倒计时协程会先 break，之后没人再刷显隐）。
        FishInfoController.Instance.EnsureFishTimeWindow();
        FishBtn.gameObject.SetActive(FishInfoController.Instance.GetOpenFishFunction());

        // ---------- 3) 角标：感叹号 / #N / 无 ----------
        if (hasRank && FishInfoController.Instance.RoundFishIsOver() && !save.iscliam)
        {
            ShowFishExclamBadge();
        }
        else if (hasRank)
        {
            ApplyFishRankBadge(save.rank);
        }
        else
        {
            HideFishRankBadge();
        }

        // ---------- 4) 文本三态：未加入=剩余时间 / 进度中=a/X / 完成=已完成 ----------
        ApplyFishEntryText();
    }

    /// <summary>
    /// 主页入口文本三态（与结算页入口同一口径，由 FishInfoController.GetEntryText() 统一给出）：
    ///   1) 未加入本轮竞速 → 活动限时剩余时间（每天 8:00 开、次日 0:00 关）；
    ///   2) 进度中        → 词量目标进度「a/X」（X 为本轮目标词数，a 为当前答词进度）；
    ///   3) 本轮完成      → 「已完成」。空串则隐藏文本。
    /// </summary>
    private void ApplyFishEntryText()
    {
        if (fishtimetext == null) return;

        string text = FishInfoController.Instance.GetEntryText();
        if (string.IsNullOrEmpty(text))
        {
            fishtimetext.gameObject.SetActive(false);
            SetFishTimeBg(false);
            return;
        }

        if (fishtimetext.transform.parent != null)
            fishtimetext.transform.parent.gameObject.SetActive(true);

        fishtimetext.gameObject.SetActive(true);
        fishtimetext.text = text;
        SetFishTimeBg(true);
    }

    /// <summary>倒计时底图显隐（统一处理，避免各处重复取 Image）</summary>
    private void SetFishTimeBg(bool enabled)
    {
        if (fishtimetext == null || fishtimetext.transform.parent == null) return;
        Image bg = fishtimetext.transform.parent.GetComponent<Image>();
        if (bg != null) bg.enabled = enabled;
    }

    /// <summary>入口鱼图标置灰（断网 / 未解锁态用）</summary>
    private void SetFishIconDimmed(bool dimmed)
    {
        if (FishBtn == null || FishBtn.transform.childCount == 0) return;
        Image fish = FishBtn.transform.GetChild(0).GetComponent<Image>();
        if (fish != null) fish.color = dimmed ? new Color(1, 1, 1, 0.5f) : Color.white;
    }

    /// <summary>隐藏排名角标并清空文本，防止节点复用时残留上一次的 "#3"</summary>
    private void HideFishRankBadge()
    {
        if (fishrankimage != null) fishrankimage.gameObject.SetActive(false);
        if (fishrankcount != null)
        {
            fishrankcount.text = "";
            RestoreFishRankCountFontSize();
        }
    }

    /// <summary>名次角标：底色按名次，文本统一「#N」（与莲心榜一致）</summary>
    private void ApplyFishRankBadge(int rank)
    {
        if (fishrankimage == null || fishrankcount == null) return;

        switch (rank)
        {
            case 1:
                fishrankimage.sprite = LoadCommonIcon("fishbtnred");
                break;
            case 2:
                fishrankimage.sprite = LoadCommonIcon("fishbtnblue");
                break;
            case 3:
                fishrankimage.sprite = LoadCommonIcon("fishbtngreen");
                break;
            default:
                // ★ 兜底：rank>5 等异常值也走灰底，避免残留上一轮的红/蓝/绿
                fishrankimage.sprite = LoadCommonIcon("fishbtngrey");
                break;
        }

        RestoreFishRankCountFontSize();
        fishrankimage.gameObject.SetActive(true);
        fishrankcount.text = "#" + rank;
    }

    /// <summary>
    /// 感叹号角标：本轮名次已定、可以进结算。
    /// ★ 现在整张 gan 图就是「带样式的感叹号」（51×51，UI_Universal 图集），
    ///   所以只换 Image 的 sprite、把名次文本清空 —— 不再用文本画 "!"。
    ///   Image 是 PreserveAspect，60×60 的框里按原比例居中，不会被拉变形。
    /// </summary>
    private void ShowFishExclamBadge()
    {
        if (fishrankimage == null) return;

        Sprite exclam = AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas(FishExclamSprite);
        if (exclam != null)
        {
            fishrankimage.sprite = exclam;
            fishrankimage.gameObject.SetActive(true);
            // 图里已经带感叹号：文本清空，避免 "!" 叠在图上
            if (fishrankcount != null)
            {
                fishrankcount.text = "";
                RestoreFishRankCountFontSize();
            }
            return;
        }

        // 图集里没这张图（未导入 / 忘打图集）→ 退回"灰底 + !"，至少还能看出可结算
        Debug.LogWarning("[PrimaryInterface] UI_Universal 缺少感叹号图 " + FishExclamSprite + "，回退到灰底+文本");
        if (fishrankcount == null) return;

        fishrankimage.sprite = LoadCommonIcon(FishExclamFallbackSprite);
        fishrankimage.gameObject.SetActive(true);

        // prefab 里名次文本开了 BestFit，fontSize 会被忽略；感叹号要放大需先关掉
        if (fishRankCountDefaultFontSize < 0)
        {
            fishRankCountDefaultFontSize = fishrankcount.fontSize;
            fishRankCountDefaultBestFit = fishrankcount.resizeTextForBestFit;
        }
        fishrankcount.resizeTextForBestFit = false;
        fishrankcount.fontSize = Mathf.RoundToInt(fishRankCountDefaultFontSize * 1.25f);
        fishrankcount.text = "!";
    }

    private void RestoreFishRankCountFontSize()
    {
        if (fishrankcount == null) return;
        if (fishRankCountDefaultFontSize < 0)
        {
            fishRankCountDefaultFontSize = fishrankcount.fontSize;
            fishRankCountDefaultBestFit = fishrankcount.resizeTextForBestFit;
        }
        fishrankcount.resizeTextForBestFit = fishRankCountDefaultBestFit;
        fishrankcount.fontSize = fishRankCountDefaultFontSize;
    }


    private void UpdateHeadBtnUI()
    {
        if (GameDataManager.Instance.UserData.UserHeadId > 0)
        {
            headicon.sprite = LoadheadIcon("head" + GameDataManager.Instance.UserData.UserHeadId);
            headicon.transform.gameObject.SetActive(true);
        }
        else
        {
            headicon.transform.gameObject.SetActive(false);
        }
        
        if (GameDataManager.Instance.UserData.UserHeadBorderId > 0)
        {
            headBorder.sprite = LoadheadIcon("AvatarFrameIcon" + GameDataManager.Instance.UserData.UserHeadBorderId);
            headBorder.transform.gameObject.SetActive(true);
        } else
        {
            headBorder.transform.gameObject.SetActive(false);
        }
    }
    
    private void UpdateDailyTaskBtnUI()
    {
        if (!TasksBtn.interactable) return;
        if (!DailyTaskManager.Instance.IsAllComplete())
        {
            if (!DailyTaskManager.Instance.IsClaim())
            {
                if (TaskClaim.activeSelf)
                {
                    TaskClaim.gameObject.SetActive(false);
                    TaskClaim.GetComponent<CanvasGroup>().alpha = 0;
                }
            }
            else
            {
                TaskClaim.gameObject.SetActive(true);
                TaskClaim.GetComponent<CanvasGroup>().DOFade(1,0.2f);
                tasktimetxt.gameObject.SetActive(false);
            }
            taskOver.gameObject.SetActive(false);
        }
        else
        {
            tasktimetxt.gameObject.SetActive(false);
            TaskClaim.gameObject.SetActive(false);
            taskOver.gameObject.SetActive(true);
        }
    }

    private void CheckButtonsIsOpen()
    {
        HeadBtn.gameObject.SetActive(
            GameDataManager.Instance.UserData.CurrentHexStage >= AppGameSettings.UnlockRequirements.HeadOpenLevel
            || GameDataManager.Instance.UserData.CurrentChessStage >= AppGameSettings.UnlockRequirements.HeadOpenLevel);

        // 同步自 WT 1.9.8：任务/限时/捕鱼/皮肤/蝶园 统一走「入口加锁」刷新
        CheckFishBtnUI();
        CheckTasksBtnUI();
        CheckLimitBtnUI();
        CheckThemeBtnUI();
        CheckButterflyBtnUI();

        if (headRedpoint != null)
            headRedpoint.gameObject.SetActive(GameDataManager.Instance.UserData.isGetNewHeadIcon);
    }

    /// <summary>当前进度：HexWord 双模式取较大值，避免只认拼字关卡把六边形玩家误锁</summary>
    private int CurrentProgressStage =>
        Mathf.Max(GameDataManager.Instance.UserData.CurrentHexStage,
                  GameDataManager.Instance.UserData.CurrentChessStage);

    /// <summary>
    /// 捕鱼（锦鲤竞速）入口显隐（2026-12-24 口径）：
    ///   1) 未解锁前整块隐藏入口，不显示带锁态 / 动态「第X关」文案；
    ///   2) 解锁条件同前：进度到 39（或老用户豁免）且速度采样≥9；
    ///   3) 已解锁后沿用活动时间窗（每天 8:00 开、次日 0:00 关）。
    /// </summary>
    private void CheckFishBtnUI()
    {
        bool isUnlocked = FishInfoController.Instance.IsOpen();
        Transform parent = FishBtn.transform.parent;

        // 未解锁：整块隐藏入口（含锁图标 / 第X关文案 / 半透明图标一并收起）
        if (!isUnlocked)
        {
            FishBtn.interactable = false;
            FishBtn.gameObject.SetActive(false);
            if (fishLock != null) fishLock.SetActive(false);
            if (parent != null) parent.gameObject.SetActive(false);
            return;
        }

        // 已解锁：先补一份竞速时间窗（否则 GetOpenFishFunction() 恒 false），再按活动时间窗显隐
        FishInfoController.Instance.EnsureFishTimeWindow();
        bool isVisible = FishInfoController.Instance.GetOpenFishFunction();
        if (parent != null) parent.gameObject.SetActive(isVisible);

        FishBtn.interactable = true;
        if (fishLock != null) fishLock.SetActive(false);

        Image fish = FishBtn.transform.childCount > 0 ? FishBtn.transform.GetChild(0).GetComponent<Image>() : null;
        if (fish != null) fish.color = Color.white;

        // 活动未开（入口已隐藏）时不再跑排名刷新协程，避免空转
        if (!isVisible) return;

        // ★ 进入主页刷新一次活动进度（间隔不足 30s 时只累计、不推进）
        FishInfoController.Instance.RefreshRaceProgress(FishInfoController.RaceRefreshReason.EnterHome, 0);

        StartCoroutine(UpdateFishRankUI());
    }

    /// <summary>每日任务入口：显隐 + 未解锁态</summary>
    private void CheckTasksBtnUI()
    {
        bool isLegacyOpened = DailyTaskManager.Instance.IsOpen();
        bool isShow = CurrentProgressStage > AppGameSettings.ShowRequirements.DailyMissionsShow || isLegacyOpened;
        if (TasksBtn.transform.parent != null)
            TasksBtn.transform.parent.gameObject.SetActive(isShow);
        if (!isShow) return;

        bool isLocked = !isLegacyOpened;
        TasksBtn.interactable = !isLocked;
        if (taskLock != null) taskLock.SetActive(isLocked);

        Image taskIcon = TasksBtn.transform.childCount > 0 ? TasksBtn.transform.GetChild(0).GetComponent<Image>() : null;
        if (isLocked)
        {
            if (tasktimetxt != null)
            {
                tasktimetxt.gameObject.SetActive(true);
                tasktimetxt.text = $"第{AppGameSettings.UnlockRequirements.DailyMissions}关";
                if (tasktimetxt.transform.parent != null)
                {
                    Image bg = tasktimetxt.transform.parent.GetComponent<Image>();
                    if (bg != null) bg.enabled = true;
                }
            }
            if (taskIcon != null) taskIcon.color = new Color(1, 1, 1, 0.5f);
            if (TaskClaim != null) TaskClaim.gameObject.SetActive(false);
            if (taskOver != null) taskOver.gameObject.SetActive(false);
        }
        else
        {
            if (taskIcon != null) taskIcon.color = Color.white;
            if (TaskClaim != null)
            {
                Text claimTxt = TaskClaim.GetComponentInChildren<Text>();
                if (claimTxt != null) claimTxt.text = MultilingualManager.Instance.GetString("ADPopReceive");
            }
        }
    }

    /// <summary>限时活动入口：显隐 + 未解锁态</summary>
    private void CheckLimitBtnUI()
    {
        bool isLegacyOpened = LimitTimeManager.Instance.IsOpen();
        bool isShow = CurrentProgressStage > AppGameSettings.ShowRequirements.TimeLimitShow || isLegacyOpened;
        LimitTimeBtn.gameObject.SetActive(isShow);
        if (!isShow) return;

        bool isLocked = !isLegacyOpened;
        LimitTimeBtn.interactable = !isLocked;
        if (limitLock != null) limitLock.SetActive(isLocked);

        Image deng = LimitTimeBtn.transform.childCount > 0 ? LimitTimeBtn.transform.GetChild(0).GetComponent<Image>() : null;
        if (isLocked)
        {
            if (timetxt != null)
            {
                timetxt.gameObject.SetActive(true);
                timetxt.text = $"第{AppGameSettings.UnlockRequirements.TimeLimitMode}关";
                if (timetxt.transform.parent != null)
                {
                    Image parentBg = timetxt.transform.parent.GetComponent<Image>();
                    if (parentBg != null) parentBg.enabled = true;
                }
            }
            if (deng != null) deng.color = new Color(1, 1, 1, 0.5f);
            if (LimitTimeBtn.transform.childCount > 1)
                LimitTimeBtn.transform.GetChild(1).gameObject.SetActive(false);
            if (LimitTimeObj != null)
            {
                LimitTimeObj.SetActive(true);
                Image bg = LimitTimeObj.GetComponent<Image>();
                if (bg != null) bg.enabled = true;
            }
        }
        else
        {
            if (deng != null) deng.color = Color.white;
            if (LimitTimeBtn.transform.childCount > 1)
                LimitTimeBtn.transform.GetChild(1).gameObject.SetActive(true);
        }
    }

    /// <summary>皮肤入口：显隐 + 未解锁态</summary>
    private void CheckThemeBtnUI()
    {
        bool isLegacyOpened = ThemeManager.Instance.IsOpen();
        bool isShow = CurrentProgressStage > AppGameSettings.ShowRequirements.ThemeShowLevel || isLegacyOpened;
        myThemeBtn.gameObject.SetActive(isShow);
        if (!isShow) return;

        bool isLocked = !isLegacyOpened;
        myThemeBtn.interactable = !isLocked;
        if (themeLock != null) themeLock.SetActive(isLocked);
        if (isLocked)
        {
            if (themeLockText != null)
            {
                themeLockText.SetActive(true);
                Text lockText = themeLockText.GetComponentInChildren<Text>(true);
                if (lockText != null) lockText.text = $"第{AppGameSettings.UnlockRequirements.ThemeOpenLevel}关";
            }
            if (themeGoldLeafredpoint != null) themeGoldLeafredpoint.SetActive(false);
            return;
        }
        if (themeLockText != null) themeLockText.SetActive(false);
        ThemeManager.Instance.CheckAndUpdateSkinRedPoint();
    }

    /// <summary>
    /// 蝶园入口三态：未到展示关卡隐藏 → 通关第 8 关后显示带锁态 → 第 12 关解锁。
    /// 锁态表现：蝴蝶图标半透明 + 锁图标 + 「第12关」文本，按钮不可点。
    /// </summary>
    private void CheckButterflyBtnUI()
    {
        if (ButterflyBtn == null) return;

        bool isUnlocked = ButterfliesManager.Instance.IsOpen;
        bool isShow = CurrentProgressStage > AppGameSettings.ShowRequirements.ButterflyGardenShowLevel || isUnlocked;
        ButterflyBtn.gameObject.SetActive(isShow);
        if (!isShow) return;

        bool isLocked = !isUnlocked;
        ButterflyBtn.interactable = !isLocked;

        // 锁图标 / 解锁文案节点：HexWord 预制体上这两个引用是空的，按节点名兜底查找
        GameObject lockObj = ButterflyLock != null
            ? ButterflyLock
            : FindChildNode(ButterflyBtn.transform, "butterfylock");
        GameObject unlockTextObj = ButterflyUnlockText != null
            ? ButterflyUnlockText
            : FindChildNode(ButterflyBtn.transform, "TimeObj");

        if (lockObj != null) lockObj.SetActive(isLocked);

        Slider pupaSlider = ButterflyBtn.GetComponentInChildren<Slider>(true);
        // 进度文字是 Slider 的子节点，跟着进度条一起收起
        Text pupaText = pupaSlider != null ? pupaSlider.GetComponentInChildren<Text>(true) : null;

        // 1. 未解锁状态：隐藏进度条、文字和红点，显示锁 + 「第12关」
        if (isLocked)
        {
            if (unlockTextObj != null)
            {
                unlockTextObj.SetActive(true);
                var lockText = unlockTextObj.GetComponentInChildren<Text>(true);
                if (lockText != null)
                {
                    // 预制体里这个 Text 组件默认关闭，锁态需要显式打开
                    lockText.enabled = true;
                    lockText.text = $"第{AppGameSettings.UnlockRequirements.ButterflyGardenOpenLevel}关";
                }
                Image bg = unlockTextObj.GetComponent<Image>();
                if (bg != null) bg.enabled = true;
            }
            if (pupaSlider != null) pupaSlider.gameObject.SetActive(false);
            if (pupaText != null) pupaText.gameObject.SetActive(false);
            if (ButterflyRedpoint != null) ButterflyRedpoint.gameObject.SetActive(false);

            Image lockedIcon = ButterflyBtn.GetComponent<Image>();
            if (lockedIcon != null) lockedIcon.color = new Color(1, 1, 1, 0.9f);
            return;
        }

        // 2. 已解锁状态：复原图标、隐藏锁文本，处理正常的进度逻辑
        Image icon = ButterflyBtn.GetComponent<Image>();
        if (icon != null) icon.color = Color.white;
        if (unlockTextObj != null) unlockTextObj.gameObject.SetActive(false);

        bool isAllCollected = ButterfliesManager.Instance.IsAllButterfliesCollected();
        if (isAllCollected)
        {
            // 🎉 全收集满：关掉进度条和进度文字，给玩家一个干净清爽的满级蝴蝶按钮
            if (pupaSlider != null) pupaSlider.gameObject.SetActive(false);
            if (pupaText != null) pupaText.gameObject.SetActive(false);
        }
        else
        {
            // 🐛 还没满：正常打开并刷新进度
            if (pupaSlider != null) pupaSlider.gameObject.SetActive(true);
            if (pupaText != null) pupaText.gameObject.SetActive(true);
            ButterflyGrow butterflyGrow = ButterfliesManager.Instance.GetCurrentGrow();
            int maxCount = butterflyGrow?.Count ?? 0;
            int currPupa = GameDataManager.Instance.ButterflyData.currPupa;
            
            if (pupaText != null) 
            {
                pupaText.text = $"{currPupa} / {(maxCount > 0 ? maxCount.ToString() : "&")}";
            }
            if (pupaSlider != null)
            {
                pupaSlider.value = maxCount > 0 ? Mathf.Clamp01((float)currPupa / maxCount) : 0f;
            }
            
            if (ButterflyRedpoint != null)
                ButterflyRedpoint.gameObject.SetActive(ButterfliesManager.Instance.showButterflyRedPoint);
        }
    }

    /// <summary>
    /// 蝶蛹数量变化（限时灯笼 / 签到 / 关卡内等任意来源）：立即刷新入口进度条数字与红点，
    /// 避免玩家从灯笼面板领完蝶蛹回到主页时，入口还停着旧数值。
    /// </summary>
    private void RefreshButterflyEntry()
    {
        if (ButterflyBtn == null) return;
        CheckButterflyBtnUI();
    }

    /// <summary>按名字在当前节点及其子层级里查找（预制体引用未绑定时兜底用）。</summary>
    private static GameObject FindChildNode(Transform root, string childName)
    {
        if (root == null) return null;
        Transform direct = root.Find(childName);
        if (direct != null) return direct.gameObject;
        for (int i = 0; i < root.childCount; i++)
        {
            GameObject found = FindChildNode(root.GetChild(i), childName);
            if (found != null) return found;
        }
        return null;
    }
    
    private void UpdateTimeDisplay(string time)
    {
        if (!LimitTimeBtn.interactable)
        {
            timetxt.gameObject.SetActive(true);
            timetxt.text = $"第{AppGameSettings.UnlockRequirements.TimeLimitMode}关";
            
            if (timetxt.transform.parent != null)
            {
                Image bg = timetxt.transform.parent.GetComponent<Image>();
                if (bg != null) bg.enabled = true;
            }
            return;
        }
        
        bool shouldActivate = !string.IsNullOrEmpty(time) && 
                              !LimitTimeManager.Instance.IsClaim() && 
                              LimitTimeBtn.interactable;
        
        timetxt.gameObject.SetActive(shouldActivate);
        if (shouldActivate) timetxt.text = time;
        
        // 🌟 核心修复：控制 LimitTimeObj 的黑色底板 Image
        if (timetxt.transform.parent != null)
        {
            Image bg = timetxt.transform.parent.GetComponent<Image>();
            if (bg != null) 
            {
                // 如果时间文字显示，或者处于已完成状态，底板才显示
                bg.enabled = shouldActivate || limitOver.gameObject.activeSelf;
            }
        }
    }
    
    private void UpdateLimintBtnUI()
    {
        if (!LimitTimeManager.Instance.IsComplete())
        {
            LimitTimeManager.Instance.OnLimitTimeUpdated += UpdateTimeDisplay; // 订阅事件
        }
    
        if (!DailyTaskManager.Instance.IsAllComplete())
        {
            LimitTimeManager.Instance.OnDailyTimeUpdated += UpdateDailyTaskTimeDisplay; // 订阅事件
        }
    
        InitLimtBtnUI();
    }
    
    private void UpdateDailyTaskTimeDisplay(string time)
    {
        if (!TasksBtn.interactable)
        {
            tasktimetxt.gameObject.SetActive(true);
            tasktimetxt.text = $"第{AppGameSettings.UnlockRequirements.DailyMissions}关";
            
            if (tasktimetxt.transform.parent != null)
            {
                Image bg = tasktimetxt.transform.parent.GetComponent<Image>();
                if (bg != null) bg.enabled = true;
            }
            return;
        }
        bool shouldActivate = !string.IsNullOrEmpty(time) && !DailyTaskManager.Instance.IsAllComplete()
                                                          &&!DailyTaskManager.Instance.IsClaim()
                                                          && TasksBtn.interactable;
    
        tasktimetxt.gameObject.SetActive(shouldActivate);
        if (shouldActivate) tasktimetxt.text = time;
        
        // 控制 TimeObj 的黑色底板 Image
        if (tasktimetxt.transform.parent != null)
        {
            Image bg = tasktimetxt.transform.parent.GetComponent<Image>();
            if (bg != null) 
            {
                // 如果时间文字显示，或者任务已完成状态，底板才显示
                bg.enabled = shouldActivate || taskOver.gameObject.activeSelf;
            }
        }
    }

    private void InitLimtBtnUI()
    {
        if (!LimitTimeBtn.interactable)
        {
            LimitTimeObj.gameObject.SetActive(true);
            timetxt.gameObject.SetActive(true);
            timetxt.text = $"第{AppGameSettings.UnlockRequirements.TimeLimitMode}关";
            
            LimitClaim.gameObject.SetActive(false);
            Worddouble.gameObject.SetActive(false);
            limitOver.gameObject.SetActive(false);
            
            Image lockBg = LimitTimeObj.GetComponent<Image>();
            if (lockBg != null) lockBg.enabled = true;
            
            if (timetxt.transform.parent != null)
            {
                Image parentBg = timetxt.transform.parent.GetComponent<Image>();
                if (parentBg != null) parentBg.enabled = true;
            }
            return;
        }
        
        LimitTimeObj.gameObject.SetActive(!LimitTimeManager.Instance.IsClaim());
        LimitClaim.gameObject.SetActive(LimitTimeManager.Instance.IsClaim());
    
        if (!LimitTimeManager.Instance.IsComplete())
        {
            if (!LimitTimeManager.Instance.IsClaim())
            {
                Worddouble.gameObject.SetActive(LimitTimeManager.Instance.LimitTimeCanShow());
            
                if (LimitClaim.activeSelf)
                {
                    LimitClaim.gameObject.SetActive(false);
                    LimitClaim.GetComponent<CanvasGroup>().alpha = 0;
                }
            }
            else
            {
                LimitClaim.gameObject.SetActive(true);
                Worddouble.gameObject.SetActive(false);
                LimitClaim.GetComponent<CanvasGroup>().DOFade(1,0.2f);
            }
            limitOver.gameObject.SetActive(false);
        }
        else
        {
            Worddouble.gameObject.SetActive(false);
            timetxt.gameObject.SetActive(false);
            LimitClaim.gameObject.SetActive(false);
            limitOver.gameObject.SetActive(true);
        }
        Image bg = LimitTimeObj.GetComponent<Image>();
        if (bg != null) 
        {
            bg.enabled = (timetxt.gameObject.activeSelf && !string.IsNullOrEmpty(timetxt.text)) 
                         || limitOver.gameObject.activeSelf;
        }
    }
    
    private void ClickLimintTime()
    {
        SystemManager.Instance.ShowPanel(PanelType.LimitTimeScreen);  
    }
    
    private void OnTaskClick()
    {
        SystemManager.Instance.ShowPanel(PanelType.DailyTasksScreen);
    }

    private void ShowSevenSignScreen()
    {
        SystemManager.Instance.ShowPanel(PanelType.SevenSignScreen);    
    }
    private void UpdateButterflyTime(string time="")
    {
        bool shouldActivate = GameDataManager.Instance.UserData.butterflyTaskIsOpen;
        if (ButterflyTime.activeSelf != shouldActivate)
        {
            ButterflyTime.gameObject.SetActive(shouldActivate);
        }
    
        if(shouldActivate)
            ButterflyTime.GetComponentInChildren<Text>().text=time;
    }
    private void ClickHexaBtnClick()
    {
        AnalyticMgr.PopShow("禅意之境引流");
        Application.OpenURL("https://appgallery.huawei.com/app/detail?id=chengyu.idiom.hexa.zen.huawei");
    }
    
    private void OnButterflyClick()
    {
        // 未解锁（第 12 关前）只展示带锁入口，不进入蝶园
        if (!ButterfliesManager.Instance.IsOpen) return;
        
        if (GameCoreManager.Instance.PanelState == PanelState.MainMenuPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.PrimaryInterface);
        }else if (GameCoreManager.Instance.PanelState == PanelState.FinishXiaoPanel||
            GameCoreManager.Instance.PanelState == PanelState.FinishHexPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.StageFinishView);
        }else if (GameCoreManager.Instance.PanelState == PanelState.FinishPingPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.ChessFinishView);
        }
        
        SystemManager.Instance.HidePanel(PanelType.HeaderSection , true, () =>
        {
            SystemManager.Instance.ShowPanel(PanelType.ButterflyHome);
        });
    }
    
    #endregion

    #region 主页礼包入口（破冰 / 限时折扣）

    /// <summary>
    /// 刷新主页的「破冰礼包 / 限时折扣礼包」入口按钮。
    /// 数据源与结算页完全一致（ShopManager.CurrentSettlementGift）：
    ///   - 结算页登记了破冰礼包 → 显示破冰入口；
    ///   - 登记了复购/升层礼包 → 显示限时折扣入口；
    ///   - 没有登记 / 活动限时已过 → 两个都隐藏（已购买不隐藏，保持到倒计时结束）。
    /// </summary>
    public void RefreshSettlementGiftEntry()
    {
        // ClearSettlementGift 会回调 OnSettlementGiftChanged → 再次进入本方法，这里挡一下重入
        if (_refreshingGiftEntry) return;
        _refreshingGiftEntry = true;

        // ★ 审核开（AuditStatusSwitch=1 且 RemoveAdsWeeklyUnlockHome）：
        //   破冰礼包（RemoveAdsWeek）入口在主页直接解锁，不依赖结算页登记 / 周末 / 冷却。
        //   ★ 注意：它只置 ShopManager.AuditHomeBreakIceEntryActive 这个主页专属标记，
        //     **不再写结算礼包登记**，所以结算页不会跟着冒出一个破冰礼包按钮（2026-11-30 修复）。
        bool auditHomeEntry = false;
        if (ShopManager.shopManager != null)
            auditHomeEntry = ShopManager.shopManager.TryUnlockAuditRemoveAdsWeeklyHomeEntry();

        ShopManager.SettlementGiftKind kind = ShopManager.shopManager != null
                                                 && ShopManager.shopManager.SettlementGiftEntryVisible
            ? ShopManager.shopManager.CurrentSettlementGift
            : ShopManager.SettlementGiftKind.None;

        // ★ 主页破冰入口只由「审核开关」决定（策划口径，2026-11-30 确认）：
        //   审核开（AuditStatusSwitch=1 且 RemoveAdsWeeklyUnlockHome）→ 显示；
        //   审核关 → 主页<b>永远不显示</b>破冰礼包按钮，哪怕结算页那条礼包登记还在。
        //   「结算礼包入口（破冰 / 限时折扣）」的保留只发生在结算页（ChessFinishView 自己读登记），
        //   主页不参与，避免主页与结算页互相污染。
        bool showBreakIce = auditHomeEntry
                            && ShopManager.shopManager != null
                            && ShopManager.shopManager.AuditHomeBreakIceEntryActive;
        bool showDiscount = kind == ShopManager.SettlementGiftKind.Repurchase;

        // 登记还在但限时已经过了（比如玩家挂后台很久） → 清掉登记，避免结算页展示过期礼包。
        // ★ 不再要求「主页正在显示某个入口」才清理：主页破冰入口已改为审核态专属，
        //   审核关闭时主页不显示它，但过期的结算登记仍然要清掉。
        if (kind != ShopManager.SettlementGiftKind.None && ShopManager.shopManager != null)
        {
            DateTime endTime = ShopManager.shopManager.GetSettlementGiftEndTime();
            if (endTime != DateTime.MinValue && DateTime.Now >= endTime)
            {
                ShopManager.shopManager.ClearSettlementGift("主页礼包入口已过期");
                showDiscount = false;
                // 结算登记过期只收结算入口；审核态主页入口是独立的，不能被一起收掉
                showBreakIce = auditHomeEntry
                               && ShopManager.shopManager.AuditHomeBreakIceEntryActive;
            }
        }

        SetGiftEntryVisible(breakIceGiftBtn, showBreakIce);
        SetGiftEntryVisible(discountGiftBtn, showDiscount);

        // RemoveAdsGiftBtn 下的 day / week 子对象按当前入口商品切换（去广告一天 → day，去广告一周 → week）
        RefreshRemoveAdsGiftDayWeek(breakIceGiftBtn,
            ShopManager.shopManager != null && ShopManager.shopManager.IsRemoveAdsDayGift(true));

        RefreshGiftEntryCountdown();

        _refreshingGiftEntry = false;
    }

    /// <summary>
    /// RemoveAdsGiftBtn 按钮下的 day / week 子对象按当前入口商品切换显隐：
    /// 去广告一天（RemoveAdsDay）→ 显示 day、隐藏 week；去广告一周（RemoveAdsWeek2 等）→ 显示 week、隐藏 day。
    /// </summary>
    private static void RefreshRemoveAdsGiftDayWeek(Button btn, bool isDayGift)
    {
        if (btn == null) return;
        Transform day = btn.transform.Find("day");
        Transform week = btn.transform.Find("week");
        if (day != null) day.gameObject.SetActive(isDayGift);
        if (week != null) week.gameObject.SetActive(!isDayGift);
    }

    /// <summary>入口按钮显隐：显示时淡入 + 轻微放大（与结算页礼包按钮一致）。</summary>
    private void SetGiftEntryVisible(Button btn, bool visible)
    {
        if (btn == null) return;

        GameObject go = btn.gameObject;
        if (go.activeSelf == visible) return;

        RectTransform rt = btn.transform as RectTransform;

        if (!visible)
        {
            if (rt != null) rt.DOKill();
            go.SetActive(false);
            return;
        }

        go.SetActive(true);
        if (rt == null) return;

        CanvasGroup group = rt.GetComponent<CanvasGroup>();
        if (group == null) group = go.AddComponent<CanvasGroup>();

        rt.DOKill();
        group.DOKill(false);

        group.alpha = 0f;
        rt.localScale = Vector3.one * 0.9f;

        group.DOFade(1f, 0.18f).SetEase(Ease.OutQuad);
        rt.DOScale(Vector3.one, 0.24f).SetEase(Ease.OutBack);
    }

    /// <summary>
    /// 入口按钮上的限时倒计时：按登记的截止时间每秒刷新；归零后收起按钮并清掉登记。
    /// 没有限时（截止时间为空）→ 只隐藏时间条，按钮保留。
    /// </summary>
    private void RefreshGiftEntryCountdown()
    {
        CacheGiftEntryTimeNodes();
        StopSettlementGiftCountdown();

        // ★ 只有「限时折扣」入口带倒计时；主页破冰入口是审核态无期限入口，不需要跑协程。
        if (discountGiftBtn == null || !discountGiftBtn.gameObject.activeSelf) return;

        DateTime endTime = ShopManager.shopManager != null
            ? ShopManager.shopManager.GetSettlementGiftEndTime()
            : DateTime.MinValue;

        double remain = (endTime - DateTime.Now).TotalSeconds;
        if (endTime == DateTime.MinValue || remain <= 0)
        {
            ApplyGiftEntryTime(false, 0);
            return;
        }

        // ★ 主页破冰入口现在只由审核开关驱动、且是无期限入口，
        //   不能再把「结算礼包登记」的截止时间套到它头上，否则审核入口会挂一个无意义的倒计时。
        //   倒计时只作用于限时折扣入口。
        SetOneGiftEntryTime(breakIceGiftBtn, _breakIceTimeObj, _breakIceTimeText, false, 0);
        SetOneGiftEntryTime(discountGiftBtn, _discountTimeObj, _discountTimeText, true, remain);
        if (isActiveAndEnabled)
            _settlementGiftCoroutine = StartCoroutine(GiftEntryCountdownCoroutine());
    }

    private IEnumerator GiftEntryCountdownCoroutine()
    {
        WaitForSeconds wait = new WaitForSeconds(1f);

        while (IsGiftEntryVisible())
        {
            DateTime endTime = ShopManager.shopManager != null
                ? ShopManager.shopManager.GetSettlementGiftEndTime()
                : DateTime.MinValue;

            if (endTime == DateTime.MinValue)
            {
                ApplyGiftEntryTime(false, 0);
                break;
            }

            double remain = (endTime - DateTime.Now).TotalSeconds;
            if (remain <= 0)
            {
                ApplyGiftEntryTime(false, 0);
                if (ShopManager.shopManager != null)
                    ShopManager.shopManager.ClearSettlementGift("主页礼包入口限时结束");
                Debug.Log("[PrimaryInterface] 礼包入口限时结束，按最新状态重新刷新（审核态主页入口不受影响）");
                _settlementGiftCoroutine = null;
                // ★ 不能直接无脑把两个按钮都关掉：审核态主页入口和结算登记是两回事
                RefreshSettlementGiftEntry();
                yield break;
            }

            // ★ 主页破冰入口是审核态无期限入口，不参与倒计时；只刷限时折扣入口。
            SetOneGiftEntryTime(breakIceGiftBtn, _breakIceTimeObj, _breakIceTimeText, false, 0);
            SetOneGiftEntryTime(discountGiftBtn, _discountTimeObj, _discountTimeText, true, remain);
            yield return wait;
        }

        _settlementGiftCoroutine = null;
    }

    private void StopSettlementGiftCountdown()
    {
        if (_settlementGiftCoroutine != null)
        {
            StopCoroutine(_settlementGiftCoroutine);
            _settlementGiftCoroutine = null;
        }
    }

    private bool IsGiftEntryVisible()
    {
        return (breakIceGiftBtn != null && breakIceGiftBtn.gameObject.activeSelf)
            || (discountGiftBtn != null && discountGiftBtn.gameObject.activeSelf);
    }

    private void ApplyGiftEntryTime(bool show, double remainSeconds)
    {
        SetOneGiftEntryTime(breakIceGiftBtn, _breakIceTimeObj, _breakIceTimeText, show, remainSeconds);
        SetOneGiftEntryTime(discountGiftBtn, _discountTimeObj, _discountTimeText, show, remainSeconds);
    }

    private void SetOneGiftEntryTime(Button btn, GameObject timeObj, Text timeText, bool show, double remainSeconds)
    {
        if (btn == null || !btn.gameObject.activeSelf) return;

        bool visible = show && remainSeconds > 0;
        if (timeObj != null && timeObj.activeSelf != visible) timeObj.SetActive(visible);

        // 格式与结算页 / AdsDiscountScreen 保持一致（时:分:秒，如 23:59:01）
        if (timeText != null && visible)
            timeText.text = UIUtilities.FormatGiftCountdownHms(TimeSpan.FromSeconds(remainSeconds));
    }

    /// <summary>按钮下的倒计时节点（TimeObj/TimeText）没绑定时按路径自动查找。</summary>
    private void CacheGiftEntryTimeNodes()
    {
        if (_breakIceTimeText == null && breakIceGiftBtn != null)
            ResolveGiftEntryTimeNodes(breakIceGiftBtn.transform, out _breakIceTimeObj, out _breakIceTimeText);

        if (_discountTimeText == null && discountGiftBtn != null)
            ResolveGiftEntryTimeNodes(discountGiftBtn.transform, out _discountTimeObj, out _discountTimeText);
    }

    private static void ResolveGiftEntryTimeNodes(Transform btn, out GameObject timeObj, out Text timeText)
    {
        timeObj = null;
        timeText = null;

        Transform timeNode = btn.Find("TimeObj");
        if (timeNode == null) return;

        timeObj = timeNode.gameObject;
        timeText = timeNode.GetComponentInChildren<Text>(true);
    }

    /// <summary>破冰礼包入口：打开破冰礼包弹窗。</summary>
    private void OnBreakIceGiftBtnClick()
    {
        Debug.Log("[PrimaryInterface] 点击破冰礼包入口");

        if (ShopManager.shopManager == null)
        {
            RefreshSettlementGiftEntry();
            return;
        }

        // ★ 审核态主页入口：它没有结算礼包登记（故意的，见 ShopManager.AuditHomeBreakIceEntryActive），
        //   必须走专属打开方法，否则会掉进下面"没有可售礼包 → 只刷新按钮"的分支，表现为点了没反应。
        //   优先用结算登记（带真实限时/加赠），没有才用审核入口。
        if (!ShopManager.shopManager.HasSettlementGift(ShopManager.SettlementGiftKind.BreakIce)
            && ShopManager.shopManager.AuditHomeBreakIceEntryActive)
        {
            if (ShopManager.shopManager.OpenAuditRemoveAdsWeeklyPopup()) return;

            Debug.LogWarning("[PrimaryInterface] 审核态破冰入口打开失败，回退刷新入口");
            RefreshSettlementGiftEntry();
            return;
        }

        // 审核态：入口是「直接解锁」的，点击时先补登记，避免登记被别处清掉后点了没反应
        ShopManager.shopManager.TryUnlockAuditRemoveAdsWeeklyHomeEntry();

        if (!ShopManager.shopManager.HasSettlementGift(ShopManager.SettlementGiftKind.BreakIce))
        {
            RefreshSettlementGiftEntry();
            return;
        }

        ShopManager.shopManager.OpenSettlementGiftPopup();
    }

    /// <summary>限时折扣礼包入口（复购/升层）：打开限时折扣礼包弹窗。</summary>
    private void OnDiscountGiftBtnClick()
    {
        Debug.Log("[PrimaryInterface] 点击限时折扣礼包入口");

        if (ShopManager.shopManager == null
            || !ShopManager.shopManager.HasSettlementGift(ShopManager.SettlementGiftKind.Repurchase))
        {
            RefreshSettlementGiftEntry();
            return;
        }

        ShopManager.shopManager.OpenSettlementGiftPopup();
    }

    #endregion
    /// <summary>
    /// 当对象禁用时调用
    /// </summary>
    protected override void OnDisable()
    {
        //EventManager.OnChangeLanguageUpdateUI -= InitUI;
        EventDispatcher.instance.OnChangeGoldUI -= InitUI;
        
        LimitTimeManager.Instance.OnLimitTimeBtnUI -= InitLimtBtnUI;
        DailyTaskManager.Instance.OnDailyTaskBtnUI -= UpdateDailyTaskBtnUI;
        DailyTaskManager.Instance.OnDailyButterflyTaskUI -= UpdateButterflyTime;
        EventDispatcher.instance.OnChangeHeadIconUpdateUI -= UpdateHeadBtnUI;
        EventDispatcher.instance.OnButterflyPupaChanged -= RefreshButterflyEntry;
        FishInfoController.Instance.OnFishTimeUpdated -= UpdateFishTime;
        if (OverallRankingManager.Instance != null)
        {
            OverallRankingManager.Instance.OnAuditConfigLoaded -= OnAuditConfigRefreshUI;
        }
        if (ThemeManager.Instance != null)
            ThemeManager.Instance.OnSkinRedPointChanged -= OnRedPointChanged;

        if (ShopManager.shopManager != null)
            ShopManager.shopManager.OnSettlementGiftChanged -= RefreshSettlementGiftEntry;
        if (ShopManager.shopManager != null)
            ShopManager.shopManager.OnAuditConfigLoaded -= OnShopAuditConfigLoaded;
        StopSettlementGiftCountdown();

        // ★ 协程随面板隐藏被中断时，标志位必须复位，否则下次回主页永远不会再播莲花飞入
        _zenFlyRunning = false;
 
        if (!LimitTimeManager.Instance.IsComplete())
        {
            LimitTimeManager.Instance.OnLimitTimeUpdated -= UpdateTimeDisplay; // 订阅事件
        }
 
        if (!DailyTaskManager.Instance.IsAllComplete())
        {
            LimitTimeManager.Instance.OnDailyTimeUpdated -= UpdateDailyTaskTimeDisplay; // 订阅事件
        }
        base.OnDisable();
    }

    /// <summary>
    /// 初始化UI
    /// </summary>
    public void InitUI(int index=0,bool active=false)
    {
        // 设置关卡文本
        int Stage = 0;
        LevelModes difficulty = LevelModes.Normal;
        // 设置模式图标
        Sprite sprite = null;
        int currentPlayMode = GameDataManager.Instance.UserData.levelMode;
        switch (currentPlayMode)
        {
            case 1:
            case 3:
                Stage = GameDataManager.Instance.UserData.CurrentHexStage != 0 ? 
                    GameDataManager.Instance.UserData.CurrentHexStage : 1;
                sprite = LoadCommonIcon("icon_xiao");
                StageHexController.Instance.CurLevelMode = GetLevelDifficulty(Stage);
                difficulty = StageHexController.Instance.CurLevelMode;
                break;
            case 2:
                Stage = GameDataManager.Instance.UserData.CurrentChessStage != 0 ? 
                    GameDataManager.Instance.UserData.CurrentChessStage : 1;
                sprite = LoadCommonIcon("icon_pinzi");
                ChessStageController.Instance.CurLevelMode = GetLevelDifficulty(Stage);
                difficulty = ChessStageController.Instance.CurLevelMode;
                break;
        }
        if(sprite != null && ModeBtn != null)
            ModeBtn.GetComponent<Image>().sprite = sprite;
        
        Stage=Stage==0?1:Stage;
        // HexWord 的 PrimaryInterface 预制体没有 WT 的「关卡/下一元素」这一组节点，统一做空保护
        if (Stagetxt != null)
            Stagetxt.text = MultilingualManager.Instance.GetString("Level")+" " + Stage;

        if (currentPlayMode != 2)
        {
            // 1. 开启自身专属 UI
            if (hardStageTable != null) hardStageTable.gameObject.SetActive(difficulty == LevelModes.Hard);
            if (extrahardStageTable != null) extrahardStageTable.gameObject.SetActive(difficulty == LevelModes.ExtraHard);

            // 六边形玩法 + 困难模式：「困难」标签下 0 号子对象的文本显示当前关卡（例：关卡 15）
            // 该 Text 在预制体里写的是占位文案，代码此前从未刷新过，切关后仍是旧内容。
            // 「极难」标签结构相同（0 号子对象同为占位文案），一并刷新，避免同一处显示错误数字。
            if (currentPlayMode is 1 or 3)
            {
                RefreshDifficultyTagLevelText(hardStageTable, ref _hardTagLevelTxt, "困难", Stage);
                RefreshDifficultyTagLevelText(extrahardStageTable, ref _extraHardTagLevelTxt, "极难", Stage);
            }
        
            // 2. 强制关闭拼字模式专属 UI，防止残留
            if (nextUnlockTip != null) nextUnlockTip.SetActive(false);
            // 如果非拼字模式不需要展示底图和占位，可以在这里补上隐藏：
            if (stageSpace != null) stageSpace.SetActive(false);
            if (specialStageContent != null) specialStageContent.SetActive(false);
            if (Stagetxt != null) Stagetxt.gameObject.SetActive(true);
        }
        else
        {
            // 1. 强制关闭消消乐模式专属的难度 UI，防止残留
            if (hardStageTable != null) hardStageTable.gameObject.SetActive(false);
            if (extrahardStageTable != null) extrahardStageTable.gameObject.SetActive(false);
            
            int stageBgIndex = ChessStageController.Instance.GetLevelGameplayID(Stage);
            // if (nextStageImage != null)
            //     nextStageImage.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("stageBtnBg" + stageBgIndex, "UI_MainBase");
            if (stageSpace != null)
                stageSpace.SetActive(stageBgIndex is not (0 or 4 or 5 or 6));

            // 普通关卡：用 levelImage 上的关卡文本；特殊关卡：改用 content 显示该关的图（stageBtnBg{index}）+ 关卡数
            // 特殊关卡 = 困难(1)/极难(2)/记忆(3)/emoji(7)；冰块(4)/花朵(5)/树叶(6) 仍走普通关卡那套（levelImage 图集 + levelImage 上的文本）
            bool isSpecialStage = stageBgIndex is not (0 or 4 or 5 or 6);
            if (Stagetxt != null)
                Stagetxt.gameObject.SetActive(!isSpecialStage);
            if (specialStageContent != null)
            {
                specialStageContent.SetActive(isSpecialStage);
                if (isSpecialStage)
                {
                    Image specialImage = specialStageContent.GetComponent<Image>();
                    if (specialImage != null)
                        specialImage.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("stageBtnBg" + stageBgIndex, "UI_MainBase");
                    Text specialText = specialStageContent.GetComponentInChildren<Text>(true);
                    if (specialText != null)
                        specialText.text = Stagetxt != null ? Stagetxt.text : MultilingualManager.Instance.GetString("Level") + " " + Stage;
                }
            }
            // var unlockHint = ChessStageController.Instance.GetNextMechanicUnlockHint(Stage);
            // if (unlockHint.HasValue)
            // {
            //     nextUnlockTip.SetActive(true);
            //     // 从多语言表获取原始文案，例如 "还差{a}关解锁花朵"
            //     string rawText = MultilingualManager.Instance.GetString(unlockHint.Value.textKey,"pingzi");
            //     // 替换占位符并赋值给 UI Text
            //     nextUnlockTip.GetComponentInChildren<Text>().text = rawText.Replace("{a}", unlockHint.Value.remainCount.ToString());
            // }
            // else
            // {
            //     // 没有要预告的机制，隐藏提示气泡
            //     nextUnlockTip.SetActive(false);
            // }
        }
        
        UpdateWinTimes();
        // ButterflyRedpoint.gameObject.SetActive(ButterfliesManager.Instance.showButterflyRedPoint);
        headRedpoint.gameObject.SetActive(GameDataManager.Instance.UserData.isGetNewHeadIcon);
    }
    
    private void UpdateWinTimes()
    {
        Text winTimes = SevenSignBtn.GetComponentInChildren<Text>();
        
        int curStreak = StreakManager.Instance.GetCurrentStreak();
      
        notSign.gameObject.SetActive(curStreak <= 0);
        fillSign.gameObject.SetActive(curStreak > 0);
       
        if (curStreak <= 0)
        {
            winTimes.text = "0";
            // winTimes.color = new Color(0.509804f, 0.509804f, 0.509804f,1f);
            // winTimes.GetComponent<Outline>().effectColor = new Color(0.509804f, 0.509804f, 0.509804f,1f);
        }
        else
        {
            winTimes.text = curStreak.ToString();
            // winTimes.color = new Color(0.9960785f, 1f, 0.7686275f,1f);
            // winTimes.GetComponent<Outline>().effectColor = new Color(0.9960785f, 1f, 0.7686275f,1f);
        }
    }
    
    /// <summary>
    /// 显示顶部面板
    /// </summary>
    private IEnumerator ShowTopPanel()
    {
        yield return new WaitForSeconds(topPanelDelay);
        UpdateLimintBtnUI();
        UpdateDailyTaskBtnUI();
        UIWindow uiWindow = SystemManager.Instance.ShowPanel(PanelType.HeaderSection);
        // 顶栏入场与大厅本体保持一致：仅首次进大厅时按 2x 播放（Top 状态 0.6 倍速，0.333s clip ≈ 0.56s）
        if (_fastEnterThisShow)
            uiWindow?.PlayEnterAtSpeed(LobbyEnterSpeed);
        Debug.Log("查看是否展示" + uiWindow.IsWindowVisible + " " + uiWindow.gameObject.activeSelf);

        yield return new WaitForSeconds(_fastEnterThisShow ? TopPanelRevealGapFast : TopPanelRevealGap);
        EventDispatcher.instance.TriggerUpdateLayerCoin(false,true,false);
        
        yield return new WaitForSeconds(0.1f);
        // 刷新新手奖励入口显示，并置顶到右侧最高优先级
        if (_beginnerBonusEntryBtn != null)
        {
            _beginnerBonusEntryBtn.RefreshVisibility();
            if (_beginnerBonusEntryBtn.gameObject.activeSelf)
            {
                _beginnerBonusEntryBtn.transform.SetAsFirstSibling();
                _beginnerBonusEntryBtn.SetPreviousBorderProgress(); // 先钉在旧刻度上
            }
        }
        //AdsManager.Instance.HideBannerAd();
    }
    
        
    LevelModes GetLevelDifficulty(int levelNumber) {
        if (levelNumber % 5 == 0) {
            if ((levelNumber / 5) % 2 == 1) {
                return LevelModes.Hard;
            } else {
                return LevelModes.ExtraHard;
            }
        }
        return LevelModes.Normal;
    }

    /// <summary>
    /// 刷新难度标签（困难 / 极难）里的关卡文本：标签节点的 0 号子对象（Text）显示当前关卡，
    /// 文案口径与主页关卡文本 <c>Stagetxt</c> 一致（多语言 Level + 空格 + 关卡数，例："关卡 15"）。
    /// 节点只在首次调用时查找并缓存，之后复用。
    /// </summary>
    /// <param name="tagRoot">难度标签根节点（hardStageTable / extrahardStageTable）</param>
    /// <param name="cachedTxt">缓存的标签文本组件</param>
    /// <param name="tagName">标签名，仅用于日志</param>
    /// <param name="stage">当前关卡号（六边形玩法取 CurrentHexStage）</param>
    private void RefreshDifficultyTagLevelText(GameObject tagRoot, ref Text cachedTxt, string tagName, int stage)
    {
        if (tagRoot == null) return;

        if (cachedTxt == null)
        {
            // 需求指定：取标签节点的 0 号子对象
            Transform child = tagRoot.transform.childCount > 0 ? tagRoot.transform.GetChild(0) : null;
            if (child != null)
                cachedTxt = child.GetComponent<Text>();
            // 兜底：结构被改过时退化为子节点里第一个 Text
            if (cachedTxt == null)
                cachedTxt = tagRoot.GetComponentInChildren<Text>(true);
            if (cachedTxt == null)
            {
                Debug.LogWarning($"[PrimaryInterface] {tagName}标签下未找到 0 号子对象的 Text 组件，跳过关卡文本刷新");
                return;
            }
        }

        if (stage <= 0) stage = 1;
        cachedTxt.text = MultilingualManager.Instance.GetString("Level") + " " + stage;
    }

    

    /// <summary>
    /// 侧滑面板点「去闯关」时调用：收起结算页/模式选择页，然后走和主页「开始」按钮完全一致的流程，
    /// 进入当前模式（拼字 / 六边形 / 消消）的关卡界面。
    /// </summary>
    public void EnterStageFromBackGesture()
    {
        if (SystemManager.Instance.PanelIsShowing(PanelType.StageFinishView))
            SystemManager.Instance.HidePanel(PanelType.StageFinishView, false);

        if (SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView))
            SystemManager.Instance.HidePanel(PanelType.ChessFinishView, false);

        if (SystemManager.Instance.PanelIsShowing(PanelType.SelectMode))
            SystemManager.Instance.HidePanel(PanelType.SelectMode, false);

        OnPlayClick();
    }

    /// <summary>
    /// 点击开始游戏按钮
    /// </summary>
    public void OnPlayClick()
    {
        PlayStage(false);
    }

    /// <summary>
    /// 竞速活动「开始」按钮落点：强制进入拼字玩法（ChessPlayArea）。
    /// 体力检查与主页「开始」完全复用同一套逻辑（体力不足仍弹 EnergyScreen），
    /// 差别仅在：固定走拼字玩法、并先收起可能残留的结算页 / 模式选择页
    /// （从结算页点竞速入口进来时这些界面一直开着，不收起会盖在拼字关卡上）。
    /// </summary>
    public void OnPlayChessStage()
    {
        PlayStage(true);
    }

    private void PlayStage(bool forceChess)
    {
        bool hasUnfinishedSave = (GameDataManager.Instance.UserData.levelMode == 2 && ChessStageController.Instance.HasUnfinishedSave());
        bool hasUnlimitedEnergy = GameDataManager.Instance.UserData.HasUnlimitedEnergy();
        if (!hasUnfinishedSave&& !hasUnlimitedEnergy)
        {
            // 🌟 核心拦截：检查并扣除体力！
            // ConsumeEnergy 会自动处理：如果是第一关返回 true 不扣体力，如果体力>=1返回 true 并扣除。
            if (ChessStageController.Instance.CurrentStage != 1 && GameDataManager.Instance.UserData.Energy <= 0)
            {
                // 体力不足，拦截并提示玩家
                // MessageSystem.Instance.ShowTip("体力不足，休息一下吧！");
                SystemManager.Instance.ShowPanel(PanelType.PrimaryInterface); 
                SystemManager.Instance.ShowPanel(PanelType.EnergyScreen);
                // StartCoroutine(ShowHandleEnergyScreen());
                return; // 终止进入关卡
            }

            // 顺手保存一下扣完体力后的最新数据
            GameDataManager.Instance.CommitGameData();
        }

        // 强制拼字玩法时先收起残留的结算页 / 模式选择页：
        // 从结算页点竞速入口进来时它们一直开着，不收起会表现为「点开始回到结算页」。
        if (forceChess)
        {
            if (SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView))
                SystemManager.Instance.HidePanel(PanelType.ChessFinishView, false);
            if (SystemManager.Instance.PanelIsShowing(PanelType.StageFinishView))
                SystemManager.Instance.HidePanel(PanelType.StageFinishView, false);
            if (SystemManager.Instance.PanelIsShowing(PanelType.SelectMode))
                SystemManager.Instance.HidePanel(PanelType.SelectMode, false);
        }
        
        try
        {
            int mode = forceChess ? 2 : GameDataManager.Instance.UserData.levelMode;
            switch (mode)
            {
                case 1:
                    StageHexController.Instance.SetStageData(StageHexController.Instance.CurrentStage);
                    break;
                case 2:
                    ChessStageController.Instance.SetStageData(ChessStageController.Instance.CurrentStage);
                    break;
                case 3:
                    StageHexController.Instance.SetStageData(StageHexController.Instance.CurrentStage);
                    break;
            }
           
        }catch (System.Exception e)
        {
            Debug.LogError("设置关卡数据失败: " + e);
        }

        
        if (SystemManager.Instance.PanelIsShowing(PanelType.HeaderSection))
        {
            SystemManager.Instance.HidePanel(PanelType.HeaderSection,true, () => OnEnterStage(forceChess));
            SystemManager.Instance.HidePanel(PanelType.PrimaryInterface);
        }
        else
        {
            if (SystemManager.Instance.PanelIsShowing(PanelType.PrimaryInterface))
            {
                SystemManager.Instance.HidePanel(PanelType.PrimaryInterface, true, () => OnEnterStage(forceChess));
            }
            else
            {
                OnEnterStage(forceChess);
            }
        }

        Game.self.Ads.OnEnterGameScene();
    }

    private static void OnEnterStage(bool forceChess)
    {
        if (forceChess)
            SystemManager.Instance.ShowPanel(PanelType.ChessPlayArea);
        else
            OnEnterStageClick();
    }
    
    private Sprite LoadheadIcon(string showIcon)
    {
        return AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas(showIcon,"UserHeadIcons");
    }
    
    private Sprite LoadCommonIcon(string showIcon)
    {
        return AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas(showIcon);
    }

    /// <summary>
    /// 进入关卡回调
    /// </summary>
    private static void OnEnterStageClick()
    {
        switch (GameDataManager.Instance.UserData.levelMode)
        {
            case 1:
                SystemManager.Instance.ShowPanel(PanelType.GamePlayArea);
                break;
            case 2:
                SystemManager.Instance.ShowPanel(PanelType.ChessPlayArea);
                break;
            case 3:
                SystemManager.Instance.ShowPanel(PanelType.HexGamePlayArea);
                break;
        }
    }

}