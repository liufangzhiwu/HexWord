using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using FourWordIdiom.LocalGame.GameScripts.Controller;
using Middleware;
using UnityEngine;
using UnityEngine.UI;

public class ChessBoxItem
{
    public int Id;
    public int Level;
    public List<KeyValuePair<int, int>> Rewards;
}

public class ChessFinishView : UIWindow
{
    [Header("活动按钮")]
    // [SerializeField]
    //[SerializeField] private Button _signBtn;
    [SerializeField] private LimitBtnTable _limitBtnTable;
    [SerializeField] private MatchFishTable _matchFishtable;
    [SerializeField] private TaskTable _tasktable;
    [SerializeField] private Button butterflyBtn;
    [SerializeField] private Button removeAdsBtn; //去广告限时按钮
    [SerializeField] private Button removeAdsGiftBtn; //破冰礼包按钮（去广告一周礼包）
    [SerializeField] private Button giftButton; //限时折扣礼包按钮（复购/升层）
    [SerializeField] private Text removeAds; //去广告限时文本
    // 注：结算页「下一关」按钮上的困难/极难角标已按 WT 移除（hardTable / tehardTable 节点连同引用一并删掉）

    
    [Header("新手奖励活动")]
    [SerializeField] private BeginnerBonusEntryBtn _beginnerBonusEntryBtn; // 结算页右侧的新手奖励入口按钮组件
    
    [Header("禅意飞行特效")]
    [SerializeField] private Text zenScoreText;
    [SerializeField] private ZenRankButton _zenRankBtn;    // 段位榜入口按钮
    [SerializeField] private Image _centerLotusImage;     // 场景里中间那个荷花的 Image 组件
    
    [Space]
    [Header("下一关按钮")]
    [SerializeField] private Button nextStageBtn;
    [SerializeField] private Text levelText;
    [SerializeField] private GameObject stageSpace;
    [SerializeField] private Image nextStageImage;
    [SerializeField] private GameObject specialStageContent; // 特殊关卡：content 里显示该关的图 + 关卡数
    [SerializeField] private GameObject nextUnlockTip;
    [SerializeField] private GameObject _butterflyTimerDisplay;
    
    [Header("蝶园按钮")]
    [SerializeField] private GameObject ButterflyRedpoint;
    [SerializeField] private GameObject ButterflyLock;
    [SerializeField] private GameObject ButterflyLockText;
    
    [Space]
    [Header("限时活动")]
    [SerializeField] private Button Content;
    [SerializeField] private Slider progressSlider;
    [SerializeField] private Text progressText;
    [SerializeField] private Text reachLevelText;
    [SerializeField] private GameObject Showlimiticon;
    [SerializeField] private GameObject Enlimiticon;
    
    [Space]
    [Header("横幅鼓励提示 UI (新增)")]
    [Header("结算页激励文案UI节点 (需手动挂载)")]
    [SerializeField] private GameObject _encourageTitleRoot;   // 顶部标题的父节点 (比如"新纪录！")
    [SerializeField] private Text _encourageTitleText;
    [SerializeField] private GameObject _encouragePhraseRoot;  // 激励长文案的父节点
    [SerializeField] private Text _encouragePhraseText;
    [SerializeField] private Image _encourageEmojiIcon;
    
    private GameObject _treasureBoxEffect;
    private GameObject lotusInstance;
    private GameObject _pupaPrefab;
    private ObjectPool _pupaPool;
    private int _currentProgressSegment = 0;

    private float sliderProgress;

    // 防御数据双重累加的标记
    private bool _isWordsExtracted = false;
    // 标记是否已经播放过本局的奖励和动画
    private bool _hasPlayedRewardSequence = false;
    // 本页「插屏 + 成就横幅」环节是否已走完（竞速入口据此等待后再跳转，见 IsSettlementEffectsDone）
    private bool _settlementEffectsStageDone = true;
    // 再次回到本页时补弹成就横幅的协程（防止重复启动）
    private Coroutine _pendingAchieveBannerRoutine = null;

    /// <summary>
    /// 结算页的「插屏已关闭 + 成就横幅已挂到结算页」是否完成。
    /// ★ 竞速入口（MatchFishTable）进入竞速前会等它变 true：
    ///   否则玩家提前点进竞速后，结算页后台协程会把插屏 / 成就横幅补弹到竞速界面上。
    /// </summary>
    public bool IsSettlementEffectsDone
    {
        get
        {
            if (!_settlementEffectsStageDone) return false;
            if (AdRuleManager.Instance != null)
            {
                // 插屏拉起中（或已拉起等待用户关闭）仍算结算页流程未结束
                if (AdRuleManager.Instance.IsInterstitialShowing) return false;
                // 本页暂缓的广告感谢赠礼还没弹完：它属于结算页，别带进竞速界面
                if (AdRuleManager.Instance.IsRewardVideoGiftPending) return false;
            }
            // 广告感谢赠礼窗（首个广告 50 金大弹窗等）正在展示：等它关掉再进竞速
            if (SystemManager.Instance != null
                && SystemManager.Instance.PanelIsShowing(PanelType.AdsAwardScreen)) return false;
            return true;
        }
    }
    private bool isTriggerFirstWin;
    private bool isShowWinSign;

    // ======================= 限时去广告 BUFF 相关 =======================
    /// <summary>限时去广告倒计时协程</summary>
    private Coroutine _removeAdsCoroutine = null;
    /// <summary>限时去广告 BUFF 图标根节点（若未单独配置，则退化为 removeAdsBtn 本身）</summary>
    private GameObject _removeAdsBuffRoot;

    // ======================= 结算页礼包按钮倒计时 =======================
    /// <summary>结算页礼包按钮倒计时协程</summary>
    private Coroutine _settlementGiftCoroutine = null;
    private GameObject _breakIceTimeObj;
    private Text _breakIceTimeText;
    private GameObject _giftTimeObj;
    private Text _giftTimeText;

    // ======================= 禅意分滚动音效 =======================
    /// <summary>禅意分滚动期间循环播放的音源，滚动结束后需停止回收</summary>
    private AudioSource _zenRollSfx = null;
    
    // 记录当前UI显示的蝶蛹数量，供动画依次递增，防止跳跃
    private int _currentVisualPupa = -1;
    
    protected override void InitializeUIComponents()
    {
        nextStageBtn.AddVibraClickAction(OnNextButtonClick);
        _limitBtnTable._limitTimeEventButton.AddClickAction(OnLimitTimeEventButtonClicked);
       
        // Content（限时活动入口）在预制体里可能未绑定，空引用会直接中断整个结算页 Awake
        if (Content != null)
        {
            Content.onClick.AddListener(() =>
            {
                // ★ 从结算页手动点进灯笼面板：关闭后同样要把领到的蝶蛹补到蝴蝶入口上
                OpenLimitTimeScreenWithPupaSync(Content.transform);

                AchievementManager.Instance.DisableFinishAchieveTable();
            });
        }
        butterflyBtn.AddClickAction(OnButterflyClick);

        // 去广告 BUFF 按钮点击事件
        if (removeAdsBtn != null)
        {
            removeAdsBtn.AddClickAction(OnRemoveAdsBtnClick);
            _removeAdsBuffRoot = removeAdsBtn.gameObject;
        }

        // ======================= 结算页礼包入口（破冰 / 限时折扣） =======================
        // 两个按钮默认隐藏，等结算策略（TryShowSettlementGiftPopup）决定后由 RefreshSettlementGiftButtons 显示
        if (removeAdsGiftBtn != null)
        {
            removeAdsGiftBtn.AddVibraClickAction(OnRemoveAdsGiftBtnClick);
            removeAdsGiftBtn.gameObject.SetActive(false);
        }
        if (giftButton != null)
        {
            giftButton.AddVibraClickAction(OnGiftButtonClick);
            giftButton.gameObject.SetActive(false);
        }
        
        // 初始化莲花状态（放在屏幕中央或者特定初始位置）
        GameObject prefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("commonitem", "lotus_icon");
        lotusInstance = Instantiate(prefab, _centerLotusImage.transform, false);
        _pupaPrefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("commonitem", "Pupa");
        _pupaPool = new ObjectPool(_pupaPrefab, transform, 2, PoolBehaviour.GameObject);
        CustomFlyInManager.Instance.finishlevelBtnObj = nextStageBtn.gameObject;
    }

    private IEnumerator FetchLeaderboardDataMod(string leaderboardName)
    {
       yield return StartCoroutine(ZenRankManager.Instance.FetchLeaderboardDataRoutine(leaderboardName));
       _zenRankBtn.SyncTextFromCache();
    }
    
    protected override void OnEnable()
    {
        base.OnEnable();
        // 横幅仅允许在暂停弹窗 / 拼字结算页展示（受插屏开关与去广告控制）
        AdRuleManager.Instance?.SetBannerSceneVisible(PanelType.ChessFinishView, true);
        GameCoreManager.Instance.PanelState = PanelState.FinishPingPanel;
        SystemManager.Instance.ShowPanel(PanelType.HeaderSection);
        // 强制先刷新按钮状态
        if (_zenRankBtn != null)
            _zenRankBtn.GetComponent<ZenRankButton>().CheckRankProgress();

        if (_zenRankBtn != null && _zenRankBtn.gameObject.activeSelf)
        {
            string boardId = GameDataManager.Instance.UserData.Zenlevel;
            if (!string.IsNullOrEmpty(boardId))
            {
                StartCoroutine(FetchLeaderboardDataMod(boardId));
            }
        }
        //  利用现有的 curIsEnter 判定是否是刚打完一局全新进入的
        if (GameDataManager.Instance.UserData.curIsEnter)
        {
            _hasPlayedRewardSequence = false;
        }
        // 锁定当前的视觉蝶蛹数量，作为所有动画的基础起始点
        int oldPupaCount = GameDataManager.Instance.ButterflyData.currPupa -
                           ChessStageController.Instance.EarnedPupaThisLevel;
        _currentVisualPupa = Mathf.Max(0, oldPupaCount);
        InitializeUI();
        UnlockBtnsUI();
        GameDataManager.Instance.UserData.curIsEnter = false;
        LimitTimeManager.Instance.OnDailyTimeUpdated += UpdateTimeDisplay;
        LimitTimeManager.Instance.OnLimitTimeBtnUI += UpdateSliderProgress;
        DailyTaskManager.Instance.OnDailyButterflyTaskUI += UpdateButterflyTime;
        FishInfoController.Instance.OnFishTimeUpdated += _matchFishtable.UpdateFishTime;
        AudioManager.Instance.PlaySoundEffect("StageFinish");   
        
        StartCoroutine(UpdateFishRankUI());
        DailyTaskManager.Instance.UpateButterflyTaskUI();
        // 蝶园入口显隐/锁定态统一由 RefreshButterflyButtonState 处理（未解锁也要露出带锁入口）
        // ★ 每次打开结算页先把缩放复位：上一页的蝶蛹弹跳动效若被打断（切页/插屏），
        //   按钮可能停在缩小态，这里保证入口回到 1 倍大小。
        if (butterflyBtn != null) butterflyBtn.transform.localScale = Vector3.one;
        RefreshButterflyButtonState();
        // 去重：oldPupaCount 已在方法开头声明，这里直接复用（同步合并时重复引入）
        UpdateButterflyProgressUI(Mathf.Max(0, oldPupaCount), true);

        if (GameDataManager.Instance.UserData.ischangetheme)
        {
            int times = 1;
            if (GameDataManager.Instance.UserData.ThemeItemUses.Keys.Contains(GameDataManager.Instance.UserData
                    .userthemeid))
            {
                times = GameDataManager.Instance.UserData.ThemeItemUses[GameDataManager.Instance.UserData.userthemeid];
            }

            AnalyticMgr.ThemeUse(GameDataManager.Instance.UserData.userthemeid, times);
        }
        isShowWinSign = StreakManager.Instance.IsCanShowWinSign();
        // 注：CheckFishiTable() 为旧版遗留调用，HexWord 已无该方法（捕鱼入口由 UnlockBtnsUI + MatchFishTable.CheckFishBtn 处理）

        // ======================= 刷新限时去广告 BUFF =======================
        RefreshRemoveAdsBuff();

        // 结算页礼包入口（破冰 / 限时折扣）：按当前登记状态刷新（策略尚未决定时两个都隐藏）
        RefreshSettlementGiftButtons();

        // ★ 预登记时入口是隐藏的，真正弹窗发生在 1.2s 后的 PlayPreparedSettlementGiftPopup，
        //   那时要靠这个事件把按钮淡入，否则结算页会一直看不到入口。
        if (ShopManager.shopManager != null)
        {
            ShopManager.shopManager.OnSettlementGiftChanged -= RefreshSettlementGiftButtons; // 防重复订阅
            ShopManager.shopManager.OnSettlementGiftChanged += RefreshSettlementGiftButtons;
        }
    }

    // ======================= 限时去广告 BUFF 逻辑 =======================

    /// <summary>
    /// 刷新限时去广告 BUFF 的显示与倒计时协程。
    /// - 处于限时去广告期间：显示 removeAdsBtn，启动每秒刷新协程；
    /// - 否则：隐藏 removeAdsBtn，停止协程。
    /// </summary>
    private void RefreshRemoveAdsBuff()
    {
        if (removeAdsBtn == null) return;

        // 停旧协程（避免重复启动）
        if (_removeAdsCoroutine != null)
        {
            StopCoroutine(_removeAdsCoroutine);
            _removeAdsCoroutine = null;
        }

        bool isActive = IsLimitRemoveAdsActive();

        if (isActive)
        {
            removeAdsBtn.gameObject.SetActive(true);
            // 立即刷新一次文本，避免等待 1 秒
            UpdateRemoveAdsBuffText();
            _removeAdsCoroutine = StartCoroutine(RemoveAdsBuffTimerCoroutine());
            Debug.Log($"[ChessFinishView] 限时去广告 BUFF 显示, 剩余={ShopManager.shopManager?.GetRemoveAdsRemainSeconds():F0}s");
        }
        else
        {
            removeAdsBtn.gameObject.SetActive(false);
            Debug.Log("[ChessFinishView] 限时去广告 BUFF 隐藏（未生效或已过期）");
        }
    }

    /// <summary>是否处于"限时去广告"生效期间（7天/1天）</summary>
    private bool IsLimitRemoveAdsActive()
    {
        if (ShopManager.shopManager == null) return false;

        // 已拥有永久去广告：BUFF 不需要展示（永久去广告已通过设置页/其他入口展示）
        if (ShopManager.shopManager.IsRemoveAdsOwned()) return false;

        // 限时去广告生效期间
        if (!ShopManager.shopManager.IsRemoveAdsActive()) return false;

        // 剩余时间 > 0
        return ShopManager.shopManager.GetRemoveAdsRemainSeconds() > 0;
    }

    /// <summary>
    /// 限时去广告倒计时协程：每秒刷新一次文本，倒计时结束隐藏 BUFF。
    /// </summary>
    private IEnumerator RemoveAdsBuffTimerCoroutine()
    {
        WaitForSeconds wait = new WaitForSeconds(1f);
        while (true)
        {
            if (!IsLimitRemoveAdsActive())
            {
                // 时间到期或状态失效 → 隐藏 BUFF，退出协程
                if (removeAdsBtn != null)
                    removeAdsBtn.gameObject.SetActive(false);
                Debug.Log("[ChessFinishView] 限时去广告已结束，BUFF 自动隐藏");
                _removeAdsCoroutine = null;
                yield break;
            }

            UpdateRemoveAdsBuffText();
            yield return wait;
        }
    }

    /// <summary>刷新 removeAds 文本：显示剩余时间（如 "1天 23:59:59" / "05:30"）</summary>
    private void UpdateRemoveAdsBuffText()
    {
        if (removeAds == null) return;
        if (ShopManager.shopManager == null)
        {
            removeAds.text = "";
            return;
        }

        double remainSeconds = ShopManager.shopManager.GetRemoveAdsRemainSeconds();
        removeAds.text = FormatRemoveAdsRemainTime(remainSeconds);
    }

    /// <summary>
    /// 剩余时间格式化：多语言「X小时Y分」。
    /// 注：这不是礼包入口 —— 礼包弹窗与礼包按钮的倒计时已统一改为「时:分:秒」
    /// （见 <see cref="UIUtilities.FormatGiftCountdownHms"/>），限时去广告 BUFF 文案保持原格式。
    /// </summary>
    private string FormatRemoveAdsRemainTime(double remainSeconds)
    {
        return UIUtilities.FormatTimeRemaining(TimeSpan.FromSeconds(Math.Max(0d, remainSeconds)));
    }

    /// <summary>
    /// 点击限时去广告 BUFF：弹窗说明当前状态和剩余时间倒计时。
    /// 需求："点击弹窗说明当前状态和剩余时间倒计时，点了解按钮或关闭按钮，关闭弹窗"
    /// TODO：确认 PanelType 名称与弹窗脚本，当前调用示例为 PanelType.RemoveAdsScreen
    /// </summary>
    private void OnRemoveAdsBtnClick()
    {
        Debug.Log($"[ChessFinishView] 点击限时去广告 BUFF, 剩余={ShopManager.shopManager?.GetRemoveAdsRemainSeconds():F0}s");

        // 展示弹窗（RemoveAdsScreen 已在 ShopItem.BuyRemoveAdsEvent 中被调用，此处复用同一面板）
        SystemManager.Instance.ShowPanel(PanelType.RemoveAdsScreen);
    }

    // ======================= 结算页礼包入口（破冰 / 限时折扣） =======================

    /// <summary>
    /// 刷新「破冰礼包 / 限时折扣礼包」按钮的显隐。
    /// 由结算策略决定后调用（ChessStageController 结算流程 + AdsDiscountScreen 关闭时）：
    ///   - 当前结算页登记的是破冰礼包 → 显示 removeAdsGiftBtn；
    ///   - 登记的是复购/升层礼包 → 显示 giftButton；
    ///   - 没有登记（未命中策略 / 活动限时结束）→ 两个都隐藏；
    ///   - 已购买但活动倒计时未结束 → 仍然显示，点击可再次打开弹窗<b>继续购买</b>
    ///     （破冰 / 复购礼包在活动期间允许反复购买）。
    /// </summary>
    public void RefreshSettlementGiftButtons()
    {
        // ★ 入口只属于「礼包弹窗真的弹出来过」的那次结算（需求 2026-11-21）：
        //   被每日连胜 / 灯笼结算 / 新手奖励压掉时，弹窗不出，入口也不出。
        ShopManager.SettlementGiftKind kind = ShopManager.shopManager != null
                                                 && ShopManager.shopManager.SettlementGiftEntryVisible
            ? ShopManager.shopManager.CurrentSettlementGift
            : ShopManager.SettlementGiftKind.None;

        bool showBreakIce = kind == ShopManager.SettlementGiftKind.BreakIce;
        bool showRepurchase = kind == ShopManager.SettlementGiftKind.Repurchase;

        SetSettlementGiftButtonVisible(removeAdsGiftBtn, showBreakIce);
        SetSettlementGiftButtonVisible(giftButton, showRepurchase);

        // RemoveAdsGiftBtn 下的 day / week 图按当前入口商品切换（去广告一天 → day，去广告一周 → week）
        RefreshRemoveAdsGiftDayWeek(removeAdsGiftBtn,
            ShopManager.shopManager != null && ShopManager.shopManager.IsRemoveAdsDayGift(false));

        // 按钮上的限时倒计时（TimeObj/TimeText）跟着礼包的结束时间走
        RefreshSettlementGiftCountdown();

        string packId = ShopManager.shopManager != null ? ShopManager.shopManager.GetSettlementGiftPackId() : string.Empty;
        DateTime giftEndTime = ShopManager.shopManager != null
            ? ShopManager.shopManager.GetSettlementGiftEndTime()
            : DateTime.MinValue;

        Debug.Log($"[ChessFinishView] 结算礼包按钮刷新: kind={kind}, 破冰按钮={showBreakIce}, 限时折扣按钮={showRepurchase}, " +
                  $"礼包={packId}, 截止时间={giftEndTime:yyyy-MM-dd HH:mm:ss}");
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

    /// <summary>
    /// 结算页礼包按钮的显隐：
    ///   - 显示：淡入 + 轻微放大（0.24s），避免跟着结算页「啪」一下冒出来显得突兀；
    ///   - 隐藏：直接关掉并杀掉动画。
    /// 只有状态真的变化时才处理，避免每次刷新都重播动画。
    /// </summary>
    private void SetSettlementGiftButtonVisible(Button btn, bool visible)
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
    /// 结算页礼包按钮上的倒计时：按登记礼包的限时截止时间每秒刷新。
    ///  - 没有倒计时（限时为空）→ 只隐藏 TimeObj，按钮保留；
    ///  - 倒计时归零 → 收起按钮并清掉登记（礼包已过期，点开也没意义）。
    /// </summary>
    private void RefreshSettlementGiftCountdown()
    {
        CacheSettlementGiftTimeNodes();

        if (_settlementGiftCoroutine != null)
        {
            StopCoroutine(_settlementGiftCoroutine);
            _settlementGiftCoroutine = null;
        }

        if (!IsSettlementGiftButtonVisible()) return;

        DateTime endTime = ShopManager.shopManager != null
            ? ShopManager.shopManager.GetSettlementGiftEndTime()
            : DateTime.MinValue;

        double remain = (endTime - DateTime.Now).TotalSeconds;
        if (endTime == DateTime.MinValue || remain <= 0)
        {
            ApplySettlementGiftTime(false, 0);
            return;
        }

        ApplySettlementGiftTime(true, remain);
        if (isActiveAndEnabled)
            _settlementGiftCoroutine = StartCoroutine(SettlementGiftCountdownCoroutine());
    }

    /// <summary>每秒刷新按钮上的剩余时间，归零后收起按钮。</summary>
    private IEnumerator SettlementGiftCountdownCoroutine()
    {
        WaitForSeconds wait = new WaitForSeconds(1f);

        while (IsSettlementGiftButtonVisible())
        {
            DateTime endTime = ShopManager.shopManager != null
                ? ShopManager.shopManager.GetSettlementGiftEndTime()
                : DateTime.MinValue;

            if (endTime == DateTime.MinValue)
            {
                // 没有限时 → 不显示倒计时，按钮保留
                ApplySettlementGiftTime(false, 0);
                break;
            }

            double remain = (endTime - DateTime.Now).TotalSeconds;
            if (remain <= 0)
            {
                ApplySettlementGiftTime(false, 0);
                HideSettlementGiftButtons();
                if (ShopManager.shopManager != null)
                    ShopManager.shopManager.ClearSettlementGift("结算页礼包限时结束");
                Debug.Log("[ChessFinishView] 结算礼包限时结束，按钮收起");
                break;
            }

            ApplySettlementGiftTime(true, remain);
            yield return wait;
        }

        _settlementGiftCoroutine = null;
    }

    private bool IsSettlementGiftButtonVisible()
    {
        return (removeAdsGiftBtn != null && removeAdsGiftBtn.gameObject.activeSelf)
            || (giftButton != null && giftButton.gameObject.activeSelf);
    }

    private void HideSettlementGiftButtons()
    {
        if (removeAdsGiftBtn != null) removeAdsGiftBtn.gameObject.SetActive(false);
        if (giftButton != null) giftButton.gameObject.SetActive(false);
    }

    /// <summary>把倒计时刷到「当前可见」的那个礼包按钮上（另一个按钮隐藏时跳过）。</summary>
    private void ApplySettlementGiftTime(bool show, double remainSeconds)
    {
        SetOneSettlementGiftTime(removeAdsGiftBtn, _breakIceTimeObj, _breakIceTimeText, show, remainSeconds);
        SetOneSettlementGiftTime(giftButton, _giftTimeObj, _giftTimeText, show, remainSeconds);
    }

    private void SetOneSettlementGiftTime(Button btn, GameObject timeObj, Text timeText, bool show, double remainSeconds)
    {
        if (btn == null || !btn.gameObject.activeSelf) return;

        bool visible = show && remainSeconds > 0;
        if (timeObj != null && timeObj.activeSelf != visible) timeObj.SetActive(visible);

        // ★ 格式必须和 AdsDiscountScreen 的倒计时一致（同一个工具方法：时:分:秒，如 23:59:01）
        if (timeText != null && visible)
            timeText.text = UIUtilities.FormatGiftCountdownHms(TimeSpan.FromSeconds(remainSeconds));
    }

    /// <summary>按钮下的倒计时节点（TimeObj/TimeText）没绑定时按路径自动查找。</summary>
    private void CacheSettlementGiftTimeNodes()
    {
        if (_breakIceTimeText == null && removeAdsGiftBtn != null)
            ResolveSettlementGiftTimeNodes(removeAdsGiftBtn.transform, out _breakIceTimeObj, out _breakIceTimeText);

        if (_giftTimeText == null && giftButton != null)
            ResolveSettlementGiftTimeNodes(giftButton.transform, out _giftTimeObj, out _giftTimeText);
    }

    private static void ResolveSettlementGiftTimeNodes(Transform btn, out GameObject timeObj, out Text timeText)
    {
        timeObj = null;
        timeText = null;

        Transform timeNode = btn.Find("TimeObj");
        if (timeNode == null) return;

        timeObj = timeNode.gameObject;
        timeText = timeNode.GetComponentInChildren<Text>(true);
    }

    /// <summary>破冰礼包按钮（去广告一周）：打开破冰礼包弹窗。</summary>
    private void OnRemoveAdsGiftBtnClick()
    {
        Debug.Log("[ChessFinishView] 点击破冰礼包按钮");

        if (ShopManager.shopManager == null
            || !ShopManager.shopManager.HasSettlementGift(ShopManager.SettlementGiftKind.BreakIce))
        {
            // 登记被清掉（换结算 / 活动结束）→ 直接收起按钮，避免点了没反应
            RefreshSettlementGiftButtons();
            return;
        }

        ShopManager.shopManager.OpenSettlementGiftPopup();
    }

    /// <summary>限时折扣礼包按钮（复购/升层）：打开限时折扣礼包弹窗。</summary>
    private void OnGiftButtonClick()
    {
        Debug.Log("[ChessFinishView] 点击限时折扣礼包按钮");

        if (ShopManager.shopManager == null
            || !ShopManager.shopManager.HasSettlementGift(ShopManager.SettlementGiftKind.Repurchase))
        {
            RefreshSettlementGiftButtons();
            return;
        }

        ShopManager.shopManager.OpenSettlementGiftPopup();
    }
    
    /// <summary>
    /// 统一处理活动按钮的三态：未到展示等级隐藏 -> 达到展示未到解锁显示+上锁 -> 达到解锁完全放开
    /// </summary>
    private void SetupActivityButton(Button btn, GameObject lockObj, int showLevel, bool isLegacyOpened)
    {
        if (btn == null) return;

        // 口径与主页 CurrentProgressStage 一致：六边形 / 拼字取大，
        // 否则只在另一个模式里练过级的玩家，结算页会看不到任务 / 限时入口（bug101）。
        int curStage = Mathf.Max(GameDataManager.Instance.UserData.CurrentHexStage,
                                 GameDataManager.Instance.UserData.CurrentChessStage);

        // 1. 显隐控制：未达到展示等级，直接隐藏
        bool isShow = curStage > showLevel || isLegacyOpened;
        btn.gameObject.SetActive(isShow);
        if (!isShow) return;

        // 2. 解锁控制：是否未解锁
        bool isLocked = !isLegacyOpened;

        // 3. 锁头物体显隐
        if (lockObj != null) 
        {
            lockObj.SetActive(isLocked);
        }

        // 4. 交互处理：
        // 如果想要按钮变灰/无法点击，设为 !isLocked；
        // 如果想要玩家点击时弹出“X关解锁”提示，可保持 interactable=true，在点击事件前置拦截。
        btn.interactable = !isLocked;
        if (btn.transform.childCount > 0)
        {
            Image icon = btn.transform.GetChild(0).GetComponent<Image>();
            if (icon != null)
            {
                Color c = icon.color;
                c.a = isLocked ? 0.5f : 1f; // 上锁半透明，解锁恢复100%
                icon.color = c;
            }
        }
    }
    /// <summary>
    /// 蝶园入口三态：未到展示关卡隐藏 → 达到展示关卡（第 8 关通关后）显示带锁态 → 第 12 关解锁。
    /// 锁态表现：蝴蝶图标半透明 + 锁图标 + 「第12关」文本，按钮不可点。
    /// </summary>
    private void RefreshButterflyButtonState()
    {
        if (butterflyBtn == null) return;

        int curStage = GameDataManager.Instance.UserData.CurrentChessStage;
        bool isLegacyOpened = ButterfliesManager.Instance.IsOpen;
        bool isShow = curStage > AppGameSettings.ShowRequirements.ButterflyGardenShowLevel || isLegacyOpened;
        butterflyBtn.gameObject.SetActive(isShow);
        if (!isShow) return;

        bool isLocked = !isLegacyOpened;
        butterflyBtn.interactable = !isLocked;

        // 锁图标 / 解锁文案节点：预制体引用缺失时按节点名兜底查找
        GameObject lockObj = ButterflyLock != null
            ? ButterflyLock
            : FindChildNode(butterflyBtn.transform, "butterfylock");
        GameObject lockTextObj = ButterflyLockText != null
            ? ButterflyLockText
            : FindChildNode(butterflyBtn.transform, "TimeObj");

        if (lockObj != null) lockObj.SetActive(isLocked);

        Slider slider = butterflyBtn.GetComponentInChildren<Slider>(true);
        // 进度文字是 Slider 的子节点，跟着进度条一起收起
        Text pupaText = slider != null ? slider.GetComponentInChildren<Text>(true) : null;

        if (isLocked)
        {
            Image icon = butterflyBtn.GetComponent<Image>();
            if (icon != null)
            {
                Color c = icon.color;
                c.a = 0.9f;
                icon.color = c;
            }

            if (slider != null) slider.gameObject.SetActive(false);
            if (pupaText != null) pupaText.gameObject.SetActive(false);
            if (ButterflyRedpoint != null) ButterflyRedpoint.SetActive(false);
            // 锁态不展示蝶蛹计时（TimeObj/bdTimeText 已被锁文案占用）
            if (_butterflyTimerDisplay != null) _butterflyTimerDisplay.SetActive(false);

            if (lockTextObj != null)
            {
                lockTextObj.SetActive(true);
                Text lockText = lockTextObj.GetComponentInChildren<Text>(true);
                if (lockText != null)
                {
                    // 预制体里这个 Text 组件默认关闭，锁态需要显式打开
                    lockText.enabled = true;
                    lockText.text = $"第{AppGameSettings.UnlockRequirements.ButterflyGardenOpenLevel}关";
                }
                Image bg = lockTextObj.GetComponent<Image>();
                if (bg != null) bg.enabled = true;
            }
            return;
        }

        // 已解锁：复原图标与进度区
        Image unlockedIcon = butterflyBtn.GetComponent<Image>();
        if (unlockedIcon != null)
        {
            Color c = unlockedIcon.color;
            c.a = 1f;
            unlockedIcon.color = c;
        }
        if (lockTextObj != null) lockTextObj.SetActive(false);

        // ★ 这里判的是"蝶园已解锁"，必须和上面的 isLocked 同口径（ButterfliesManager.IsOpen）。
        //   原来误用了 FishOpenLevel(39)：解锁蝶园但没到 39 关的玩家（12~38 关）会出现
        //   "锁图标已去掉、可点进蝶园，但进度条和蝶蛹数被隐藏"的半解锁态。
        if (ButterfliesManager.Instance.IsOpen)
        {
            if (slider != null) slider.gameObject.SetActive(true);
            if (pupaText != null) pupaText.gameObject.SetActive(true);
            UpdateButterflyProgressUI(_currentVisualPupa, true);
        }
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
    
    
    private void CheckReturnFirstWinScreen()
    {
        int curStreak = StreakManager.Instance.GetCurrentStreak();
        int offlineSeconds= PlayerPrefs.GetInt("offline_Seconds", 0);
        int goldcount= GameDataManager.Instance.UserData.Gold;
        int todaywinTime = GameDataManager.Instance.UserData.chessdayPassStageCount;
        int toolcount = GameDataManager.Instance.UserData.toolInfo[102].count +
                        GameDataManager.Instance.UserData.toolInfo[104].count;

        //1296000 15天
        isTriggerFirstWin = offlineSeconds >=1296000 && todaywinTime <= 1 &&goldcount<= 300
                                 && toolcount <= 3 && curStreak == 1;
        
        Debug.Log("是否触发回归奖励: "+isTriggerFirstWin+"离线时间(秒数): "+offlineSeconds+"今日拼字玩法通关次数: "+todaywinTime+"金币数量: "+goldcount+"道具数量: "+toolcount+"连胜天数: "+curStreak);
        
    }

    /// <summary>
    /// 动态刷新顶部过关文本（处理限时活动“还差一关”的精准预判）
    /// </summary>
    private void UpdateLimitEventText()
    {
        int currStage = GameDataManager.Instance.UserData.CurrentChessStage;
        // 默认显示：普通关卡号
        string rawText = MultilingualManager.Instance.GetString("ScheduleLess", "pingzi");
        reachLevelText.text = rawText.Replace("X", currStage.ToString());

        if (LimitTimeManager.Instance == null || LimitTimeManager.Instance.CurlimitData == null)
            return;
        if (!_limitBtnTable._limitTimeEventButton.gameObject.activeSelf || !_limitBtnTable._limitTimeEventButton.interactable)    
            return;
        int pendingWords = _isWordsExtracted ? 0 : ChessStageController.Instance.LimitPuzzleCount;
        int totalDone = GetCompletedWordCount() + pendingWords; // 现在是总词数
        int totalTarget = LimitTimeManager.Instance.CurlimitData.num;
        int remainWords = totalTarget - totalDone;

        // 已经完成或超额，保留默认文本
        if (remainWords <= 0) return;

        bool isDoubleTimeActive = LimitTimeManager.Instance.LimitTimeCanShow();
        // 逐关累加后续关卡词组数，直到满足剩余词数
        int need = remainWords;
        int nextStage = currStage;
        int maxStage = currStage + 50; // 安全边界，防止无限循环
        while (need > 0 && nextStage < maxStage)
        {
            // 获取下一关的词组数（按 pass 中的 '#' 分割计数）
            int wordCount = 5; // 默认兜底
            try
            {
                // ★ 按玩家能力标签取对应版本的关卡（只读查询；变体包缺关会自动回落标准版）
                var conf = AbilityPackRouter.PeekConf(nextStage, out _)
                           ?? ChessStageController.Instance.PackInfos.Get(nextStage);
                if (conf != null && !string.IsNullOrEmpty(conf.pass))
                {
                    wordCount = conf.pass.Split('#').Length;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[UI预判] 获取关卡 {nextStage} 配置失败，使用兜底数量 5。原因: {e.Message}");
            }

            if (isDoubleTimeActive)
            {
                wordCount *= 2;
            }

            need -= wordCount;
            if (need > 0)
            {
                nextStage++; // 如果扣完还是不够，再推入下一关
            }
        }

        // 修复：因为顺序调整了，现在 nextStage == currStage 就代表“只需要打接下来的这一关”
        if (nextStage == currStage)
        {
            reachLevelText.text = MultilingualManager.Instance.GetString("OneMore", "pingzi");
        }
        else
        {
            // 需要多关，替换文本中的占位符
            reachLevelText.text = rawText.Replace("X", nextStage.ToString());
        }
    }

    private void InitializeUI()
    {
        _isWordsExtracted = false; //  每次打开面板，重置提取标记
        // _centerLotusImage.gameObject.SetActive(true);
        if (progressText != null) progressText.gameObject.SetActive(false);
        _centerLotusImage.color = new Color32(255, 255, 255, 0);
        _currentProgressSegment = 0;
        // 面板刚打开时，底层还没加本局词数，直接拿旧进度设定起跑线
        if (progressSlider != null && LimitTimeManager.Instance.CurlimitData != null)
        {
            int oldWordCount = GetCompletedWordCount();
            progressSlider.value = Mathf.Clamp01((float)oldWordCount / LimitTimeManager.Instance.CurlimitData.num);
        }
        
        UpdateLimitEventText();
        if (progressSlider != null)
        {
            if (LimitTimeManager.Instance.IsComplete())
                progressSlider.transform.parent.gameObject.SetActive(false);
            else
                progressSlider.transform.parent.gameObject.SetActive(true);
        }

        // 设置关卡文本
        int stage = GameDataManager.Instance.UserData.CurrentChessStage;
        int stageBgIndex = ChessStageController.Instance.GetLevelGameplayID(stage);
        // 说明：stageSpace / nextUnlockTip 是 WT 结算页独有的占位节点，HexWord 的 ChessFinishView.prefab 里没有这两个节点，
        // 同步过来后必须做空保护，否则整段 OnEnable 会空引用中断，结算页直接出不来。
        if (nextStageImage != null)
            nextStageImage.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("stageBtnBg" + stageBgIndex, "UI_MainBase");
        if (stageSpace != null)
            stageSpace.SetActive(stageBgIndex is not (0 or 4 or 5 or 6));
        levelText.text = MultilingualManager.Instance.GetString("Level") + " " + stage;

        // 普通关卡：用 levelImage 上的关卡文本；特殊关卡：改用 content 显示该关的图（stageBtnBg{index}）+ 关卡数
        // 特殊关卡 = 困难(1)/极难(2)/记忆(3)/emoji(7)；冰块(4)/花朵(5)/树叶(6) 仍走普通关卡那套（levelImage 图集 + levelImage 上的文本）
        bool isSpecialStage = stageBgIndex is not (0 or 4 or 5 or 6);
        if (levelText != null)
            levelText.gameObject.SetActive(!isSpecialStage);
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
                    specialText.text = levelText != null ? levelText.text : MultilingualManager.Instance.GetString("Level") + " " + stage;
            }
        }
        var unlockHint = ChessStageController.Instance.GetNextMechanicUnlockHint(stage);
        if (unlockHint.HasValue && nextUnlockTip != null)
        {
            nextUnlockTip.SetActive(true);
            // 从多语言表获取原始文案，例如 "还差{a}关解锁花朵"
            string rawText = MultilingualManager.Instance.GetString(unlockHint.Value.textKey,"pingzi");
            // 替换占位符并赋值给 UI Text
            Text unlockTipText = nextUnlockTip.GetComponentInChildren<Text>(true);
            if (unlockTipText != null)
                unlockTipText.text = rawText.Replace("{a}", unlockHint.Value.remainCount.ToString());
        }
        else if (nextUnlockTip != null)
        {
            // 没有要预告的机制，隐藏提示气泡
            nextUnlockTip.SetActive(false);
        }
        // 先设置原始分数 (注意防负数保护)
        int addZenCount = ChessStageController.Instance.CurrentTotalScore;
        int oldZenScore = Mathf.Max(0, GameDataManager.Instance.UserData.overallZenScore - addZenCount);
        zenScoreText.text = oldZenScore.ToString();
        
        bool isLimitUnlocked = LimitTimeManager.Instance.IsOpen();
        if (!LimitTimeManager.Instance.IsComplete() && isLimitUnlocked)
        {
            Content.gameObject.SetActive(true);
            // StartCoroutine(UpdateProgress());
        }
        else
        {
            Content.gameObject.SetActive(false);
        }

        if (ChessStageController.Instance.IsCurrentStageSkipped)
        {
            if (_encourageTitleText != null) _encourageTitleText.text = "";
            if (_encouragePhraseText != null) _encouragePhraseText.text = "";
        }
        else
        {
            RenderEncouragementTexts();
        }
        lotusInstance?.SetActive(false);
        // ★ 结算页每局都会重新走（或跳过）奖励序列：先复位为已完成，待真正起播序列时再置 false
        _settlementEffectsStageDone = true;
        // 拦截奖励序列：如果是第一次进，播放动画；如果是从榜单返回，直接展示按钮
        if (!_hasPlayedRewardSequence)
        {
            _hasPlayedRewardSequence = true; // 标记为已播放
            _settlementEffectsStageDone = false;
            nextStageBtn.gameObject.SetActive(false); // 将隐藏逻辑移到这里：只有首次进入才先隐藏，等动画播完再显示
            StartCoroutine(PlayRewardSequence());
        }
        else
        {
            // 已经播放过了（从排行榜返回），直接把下一步按钮显示出来，防止界面卡死
            nextStageBtn.gameObject.SetActive(true);
            nextStageBtn.gameObject.GetComponent<CanvasGroup>().alpha = 1;

            // ★ 本局竞速结算（MatchSuccess / CompetitionFail）完成竞速成就后回到本页：
            //   本页奖励序列不再重播 → 原来不会再走 PlayRewardSequence 里的 InitFinishAchieveTable，
            //   完成的竞速成就横幅就弹不出来。这里补一次：等上层竞速结算 / 竞速开始 / 竞速活动页
            //   全部关闭、真正回到结算页后，把「已完成未领奖」的成就横幅直接弹在本页
            //   （弹出即 Claim 归档；已在竞速开始界面弹过的不会再弹）。
            if (_pendingAchieveBannerRoutine != null)
                StopCoroutine(_pendingAchieveBannerRoutine);
            _settlementEffectsStageDone = false;
            _pendingAchieveBannerRoutine = StartCoroutine(CoShowPendingAchieveBannerOnReShow());

            // 维持限时活动图标的状态
            if (_limitBtnTable._limitTimeEventButton.gameObject.activeSelf && IsLimitTimeReached())
            {
                Showlimiticon.SetActive(true);
            }
            
            if (GameCoreManager.Instance.IsTrueAuto)
            {
                StartCoroutine(AutoClickNextDelay());
            }
        }
        // 刷新新手奖励入口显示（注：不再强制置顶到父节点第一个子对象）
        if (_beginnerBonusEntryBtn != null)
        {
            _beginnerBonusEntryBtn.RefreshVisibility();
            if (_beginnerBonusEntryBtn.gameObject.activeSelf)
            {
                // 注：不再把新手奖励入口强制设为父节点第一个子对象（层级/渲染顺序改由预制体自身顺序决定）
                // _beginnerBonusEntryBtn.transform.SetAsFirstSibling();
                _beginnerBonusEntryBtn.SetPreviousBorderProgress(); // 先钉在旧刻度上
            }
        }
        DailyTaskManager.Instance.UpdateMaxButterflyTime();
    }
    /// <summary>
    /// 再次回到结算页时补弹「已完成未领奖」的成就横幅（竞速结算完成竞速成就后回到本页走这里）。
    /// 先等上层竞速结算页 / 竞速开始页 / 假匹配页 / 竞速活动页全部关闭，避免横幅盖在它们上面：
    ///   · 从拼字结算页进入竞速、本轮结算未晋级 → 结算页关闭后直接在本页弹；
    ///   · 本轮晋级 → MatchSuccess 关掉后先弹竞速开始页 CompetitionStart，晋级成就横幅已在
    ///     CompetitionStart 上弹过并归档，这里只处理仍未弹过的（如同时完成的跃门成就）。
    /// </summary>
    private IEnumerator CoShowPendingAchieveBannerOnReShow()
    {
        while (SystemManager.Instance != null &&
               (SystemManager.Instance.PanelIsShowing(PanelType.MatchSuccess)
                || SystemManager.Instance.PanelIsShowing(PanelType.CompetitionFail)
                || SystemManager.Instance.PanelIsShowing(PanelType.CompetitionStart)
                || SystemManager.Instance.PanelIsShowing(PanelType.ZenRankStartScreen)
                || SystemManager.Instance.PanelIsShowing(PanelType.ZenRankScreen)
                || SystemManager.Instance.PanelIsShowing(PanelType.DashCompetition)))
        {
            yield return null;
        }

        // 等待期间本页已被关闭 / 切走 → 不再补弹
        if (!isActiveAndEnabled || !SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView))
        {
            _settlementEffectsStageDone = true;
            _pendingAchieveBannerRoutine = null;
            yield break;
        }

        // 取数顺序与 InitFinishAchieveTable 一致：有已完成未领奖的就弹（弹出即 Claim 归档，不再重弹）
        TryPopPendingAchieveBanner();

        // 横幅已挂好 → 本环节完成（竞速入口若要等它，见 IsSettlementEffectsDone）
        _settlementEffectsStageDone = true;
        _pendingAchieveBannerRoutine = null;
    }

    /// <summary>
    /// 结算页上把「已完成未领奖」的成就横幅弹出来（每次只弹一条，弹出即 Claim 归档，不再重弹）。
    /// 取数顺序与 AchievementManager.InitFinishAchieveTable 一致；没有待弹成就时为空操作。
    /// </summary>
    private void TryPopPendingAchieveBanner()
    {
        if (AchievementManager.Instance == null || GameDataManager.Instance == null) return;
        int pendingId = GameDataManager.Instance.AchieveSaveDataList.GetFirstCompletedUnclaimedAchieveId();
        if (pendingId >= 0)
            AchievementManager.Instance.InitFinishAchieveTable(transform);
    }

    private IEnumerator AutoClickNextDelay()
    {
        yield return new WaitForSeconds(1.5f);
        OnNextButtonClick();
    }
    /// <summary>
    /// 核心：从 Controller 提取配置，根据概率渲染文案
    /// </summary>
    private void RenderEncouragementTexts()
    {
        // 预制体未绑定鼓励文案节点时直接跳过（避免空引用中断结算页）
        if (_encourageTitleRoot == null && _encouragePhraseRoot == null) return;
        // 1. 获取已经判定好的规则
        var rule = ChessStageController.Instance.CurrentMatchedRule;
        int bannerStyle = ChessStageController.Instance.CurrentBannerStyle;
        // 兜底：先全部隐藏
        if (_encourageTitleRoot != null) _encourageTitleRoot.SetActive(false);
        if (_encouragePhraseRoot != null) _encouragePhraseRoot.SetActive(false);
        
        if (rule == null) return;

        // 2. 扔骰子 (0-99)，根据你的配置表概率控制显示
        int rollTitle = UnityEngine.Random.Range(0, 100);
        int rollPhrase = UnityEngine.Random.Range(0, 100);

        // 3. 处理位置5（顶部标题）
        if (ChessStageController.Instance.CurrentStage-1 > 1 && rule.TitleRate > 0 && rollTitle < rule.TitleRate)
        {
            _encourageTitleRoot.SetActive(true);
            string titleKey = ChessStageController.Instance.GetCurrentMatchedTitleKey();
            _encourageTitleText.text = MultilingualManager.Instance.GetString(titleKey, "pingzi");
            // 进场小动画
            _encourageTitleRoot.transform.DOPunchScale(Vector3.one * 0.1f, 0.4f);
            
        }

        // 4. 处理位置6（结算页长文案及图标）
        if (rule.StimulateRate > 0 && rollPhrase < rule.StimulateRate)
        {
            _encouragePhraseRoot.SetActive(true);
            // 🌟 核心修复：Type 7 专属的双参数文本解析！
            if (rule.Type == 7)
            {
                // 获取配置文案 (兼容配在 PhraseKey 或 LongTextKey 里的情况)
                string targetText = MultilingualManager.Instance.GetString(rule.PhraseKey, "pingzi");
                if (!string.IsNullOrEmpty(rule.LongTextKey))
                {
                    targetText = MultilingualManager.Instance.GetString(rule.LongTextKey, "pingzi");
                }

                // 准备数据：{0}=本局谜题数，{1}=超越百分比
                // int puzzleCount = ChessStageController.Instance.CurrStageInfo.PhraseGroups.Count;
                int puzzleCount = ChessStageController.Instance.CurrStageInfo.StageNumber;
                string zenPercentStr = ChessStageController.Instance.DisplayZenPercent.ToString("F2");
                    
                try 
                {
                    // 注入双参数，彻底解决 FormatException 崩溃问题！
                    _encouragePhraseText.text = "\ud83c\udf1f" + string.Format(targetText, puzzleCount, zenPercentStr);
                }
                catch (Exception e)
                {
                    // 终极护盾：万一策划改配表了，捕获异常并直接显示原文，绝不卡死游戏！
                    _encouragePhraseText.text = "\ud83c\udf1f" + targetText;
                    Debug.LogError($"[文案格式化错误] Type 7 文本解析异常: {e.Message}");
                }
            }
            else
            {
                // 其他常规类型 (Type 0~6) 的原版逻辑保持不动
                // 组装文本（优先读长文案，没有长文案读短文案）
                string phraseText = MultilingualManager.Instance.GetString(rule.PhraseKey, "pingzi");
                if (!string.IsNullOrEmpty(rule.LongTextKey))
                {
                    string rawText = MultilingualManager.Instance.GetString(rule.LongTextKey, "pingzi");
                    float formattedX = ChessStageController.Instance.DisplayZenPercent;
                    _encouragePhraseText.text = "\ud83c\udf1f" + string.Format(rawText, formattedX.ToString("F2")) + phraseText;
                }
                else
                {
                    _encouragePhraseText.text = "\ud83c\udf1f" + phraseText;
                }
            }
                // 加载表情 Emoji
                // if (_encourageEmojiIcon != null && !string.IsNullOrEmpty(rule.EmojiKey))
                // {
                //     var emojiSprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("commonitem", rule.EmojiKey);
                //     if (emojiSprite != null) _encourageEmojiIcon.sprite = emojiSprite;
                // }
        }

        if (bannerStyle != 1 && bannerStyle != 2)
        {
            Debug.Log($"当前横幅类型为 {bannerStyle}，不满足结算页文案展示条件 (需为 1 或 2)，强制隐藏。");
            _encouragePhraseRoot.SetActive(false);
        }
    }

    private void UpdateTimeDisplay(string time)
    {
        if (!_tasktable.TaskBtn.interactable)
        {
            _tasktable.taskTime.gameObject.SetActive(true);
            _tasktable.taskTime.text = $"第{AppGameSettings.UnlockRequirements.DailyMissions}关";
            if (_tasktable.taskTime.transform.parent != null)
            {
                Image bg = _tasktable.taskTime.transform.parent.GetComponent<Image>();
                if (bg != null) bg.enabled = true;
            }
            return;
        }

        bool shouldActivate = !string.IsNullOrEmpty(time);
        _tasktable.taskTime.gameObject.SetActive(shouldActivate);
        
        if (shouldActivate) 
            _tasktable.taskTime.text = time;

        //  3. 核心修复：只控制底板的 Image 显隐
        if (_tasktable.taskTime.transform.parent != null)
        {
            Image bg = _tasktable.taskTime.transform.parent.GetComponent<Image>();
            if (bg != null) 
            {
                // 因为我没看到你的 TaskTable 结构，如果有 taskOver 节点，这里可以加上 || _tasktable.taskOver.activeSelf
                bg.enabled = shouldActivate; 
            }
        }
    }

    private void UpdateButterflyTime(string time = "")
    {
        if (_butterflyTimerDisplay == null) return;
        bool shouldActivate = GameDataManager.Instance.UserData.butterflyTaskIsOpen;
        if (_butterflyTimerDisplay.activeSelf != shouldActivate)
        {
            _butterflyTimerDisplay.gameObject.SetActive(shouldActivate);
        }

        if (shouldActivate)
            _butterflyTimerDisplay.GetComponentInChildren<Text>().text = time;
    }

    /// <summary>
    /// 🌟 新增：刷新结算界面的蝶蛹进度展示
    /// </summary>
    private void UpdateButterflyProgressUI(int targetCount = -1, bool isInit = false)
    {
        // 1. 判断是否开启蝶园
        bool isOpen = ButterfliesManager.Instance.IsOpen;
        if (!isOpen) return;

        bool isAllCollected = ButterfliesManager.Instance.IsAllButterfliesCollected();
        Slider slider = butterflyBtn.GetComponentInChildren<Slider>(true);
        Text pupaText = butterflyBtn.GetComponentInChildren<Text>(true);
        if (isAllCollected)
        {
            // 全收集满：关掉进度条和进度文字
            if (slider != null) slider.gameObject.SetActive(false);
            if (pupaText != null) pupaText.gameObject.SetActive(false);
            return; // 结束执行
        }

        if (slider != null) slider.gameObject.SetActive(true);
        if (pupaText != null) pupaText.gameObject.SetActive(true);

        // 2. 获取目标配置
        ButterflyGrow butterflyGrow = ButterfliesManager.Instance.GetCurrentGrow();
        int displayCount = targetCount >= 0 ? targetCount : Mathf.Max(0, _currentVisualPupa);

        // 3. 计算进度比例 (0.0f ~ 1.0f)
        float progressValue = 0f;
        if (butterflyGrow != null && butterflyGrow.Count > 0)
        {
            progressValue = Mathf.Clamp01((float)displayCount / butterflyGrow.Count);
        }

        // 4. 设置进度条 (支持自定义 ProgressBar 或原生 Image Filled)
        // 如果你用的是原生的 Image Filled 模式：
        if (slider != null)
        {
            slider.DOKill(); // 杀掉这根进度条上的旧动画，防止鬼畜抖动
            if (isInit) slider.value = progressValue;
            // DOValue 是 DOTween 专门给 Slider 写的魔法方法！花 0.5 秒平滑涨过去！
            else slider.DOValue(progressValue, 0.5f).SetEase(Ease.OutQuad);
        }

        // 5. 设置文字 (例如 "10 / 60")
        if (pupaText != null)
        {
            // ★ 用 displayCount 而不是原始参数：targetCount 传 -1 时会显示成 "-1 / 60"
            string newText = $"{displayCount} / {butterflyGrow?.Count.ToString() ?? "&"}";
            if (!isInit && pupaText.text != newText)
            {
                pupaText.text = newText;
            
                // 杀掉旧动画，防止快速连续飞入时动画冲突
                pupaText.transform.DOKill();
                pupaText.transform.localScale = Vector3.one; 
                // 文字瞬间放大 1.3 倍并弹回
                pupaText.transform.DOPunchScale(Vector3.one * 0.03f, 0.3f, 10, 1);
            }
            else
            {
                pupaText.text = newText;
            }
        }
        bool canSynthesize = butterflyGrow != null && displayCount >= butterflyGrow.Count;
        if (ButterflyRedpoint != null)
            // ★ 红点必须跟着「入口已显示的数值」走：data 侧 AddPupa 会在蝉蛹还在飞入时就把
            //   showButterflyRedPoint 置 true，若直接 OR 进去，入口停在 11/12 时红点已经亮了。
            //   这里只认 displayCount 达到当前蝶园所需数量（即入口显示 12/12）才亮红点。
            ButterflyRedpoint.gameObject.SetActive(canSynthesize);
    }
    
    private void UpdateSliderProgress()
    {
        if (LimitTimeManager.Instance == null) return;
        if (progressSlider == null || progressText == null) return;
        if (DOTween.IsTweening(progressSlider)) return;
        
        int wordCount = GetCompletedWordCount();
        LimitDataItem limitData = LimitTimeManager.Instance.CurlimitData;
        if (limitData == null) return;
        float targetProgress = Mathf.Clamp01((float)wordCount / limitData.num);
        // 如果进度没变化（比如本局没获得词），直接瞬间赋值并结束
        if (targetProgress < progressSlider.value || Mathf.Abs(progressSlider.value - targetProgress) < 0.01f)
        {
            progressSlider.DOKill();
            progressSlider.value = targetProgress;
            UpdateLimitEventText();
            return;
        }
        
        progressSlider.DOKill(); // 清理旧动画
        Sequence seq = DOTween.Sequence();
        seq.AppendInterval(0.5f);
        seq.Append(progressSlider.DOValue(targetProgress, 0.8f).SetEase(Ease.OutQuad));
        seq.OnComplete(UpdateLimitEventText);
    }
    
    /// <summary>
    /// 获取当前限时活动已完成词语数
    /// </summary>
    private int GetCompletedWordCount()
    {
        if (LimitTimeManager.Instance == null) return 0;
        return LimitTimeManager.Instance.GetCurWordCount();
    }

    /// <summary>
    /// 当前限时活动进度是否已达标（用于决定是否点亮灯笼图标 / 自动弹出限时面板）。
    /// ★ CurlimitData 只在 GetCurWordCount()/ClaimCurrentReward() 里赋值，
    ///   活动未开放或已领完最后一段配置时会是 null，裸取 .num 会空引用。
    /// </summary>
    private bool IsLimitTimeReached()
    {
        LimitTimeManager limit = LimitTimeManager.Instance;
        if (limit == null) return false;

        int wordCount = GetCompletedWordCount(); // 内部会尝试刷新 CurlimitData
        LimitDataItem limitData = limit.CurlimitData ?? limit.EnsureCurLimitData();
        if (limitData == null) return false;

        return wordCount >= limitData.num;
    }


    /// <summary>
    /// 播放奖励获取序列动画
    /// </summary>
    private IEnumerator PlayRewardSequence()
    {
        _tasktable.taskEffect.gameObject.SetActive(false);
        _matchFishtable.matchEffect.gameObject.SetActive(false);

        // ★ 结算页从这一刻起进入「插屏阶段」：期间到点的灯泡激励视频感谢赠礼先暂缓，
        //   等本页插屏结束再弹（否则玩家用完提示灯快速通关时，感谢弹窗会抢在插屏前面弹出）。
        //   End 在本页插屏回调 / 本页跳过插屏 / OnDisable 兜底三处调用。
        AdRuleManager.Instance?.BeginSettlementInterstitialStage();
        
        isShowWinSign = StreakManager.Instance.IsCanShowWinSign();
        bool isJump = ChessStageController.Instance.IsJump;

        if (isShowWinSign&&!isJump)
        {
            SystemManager.Instance.ShowPanel(PanelType.SignWinScreen);
        }
        else
        {
            CheckReturnFirstWinScreen();
        }

        // ★ 结算页更优先的弹窗（插屏 / 七日胜利 / 灯明心悟 / 锦鲤竞速…）会弹时，破冰/复购礼包不弹、也不出入口
        CancelSettlementGiftIfBlocked();
        
        if (isShowWinSign||isTriggerFirstWin)
        {
            nextStageBtn.gameObject.GetComponent<CanvasGroup>().alpha = 0;
            nextStageBtn.gameObject.SetActive(true);
            nextStageBtn.gameObject.GetComponent<CanvasGroup>().DOFade(1, 0.3f);
            
            yield return new WaitUntil(() => !SystemManager.Instance.PanelIsShowing(PanelType.SignWinScreen)
                                             &&!SystemManager.Instance.PanelIsShowing(PanelType.SevenSignScreen)
                                             &&!SystemManager.Instance.PanelIsShowing(PanelType.ReturnFirstWinScreen));
        }
        
        // ==========================================
        // 队列首位：全权交由专属协程处理禅修榜的三种状态
        // ==========================================
        yield return StartCoroutine(HandleZenRankFlowRoutine());
        
        int cachedLimitCount = ChessStageController.Instance.LimitPuzzleCount;
        int leafCollected = ChessStageController.Instance.CurrStageData.CollectedLeaves;
        if (leafCollected > 0)
        {
            // ★ 与结算链路其它弹窗一致传 showgap:true，保持 HeaderSection.Gap 常显，
            //   避免 Gap 先隐藏、后续弹窗又恢复导致金币栏布局跳动一下。
            EventDispatcher.instance.TriggerUpdateLayerCoin(true, false, false, true);
        }

        // =========================================
        //  队列第二位：限时活动逻辑及面板
        // =========================================
        if (_limitBtnTable._limitTimeEventButton.gameObject.activeSelf && _limitBtnTable._limitTimeEventButton.interactable)
        {
            _limitBtnTable.CheckAndShowLimitedTimeEvent(Enlimiticon.transform);
            _isWordsExtracted = true; // 锁住预判文案
            yield return new WaitForSeconds(FinishFlowTiming.LimitPanelGap);

            bool limitReached = IsLimitTimeReached();

            // ★ 每日任务段提前到这里：不弹限时活动面板时，「任务进度更新 + 叶子飞入」与灯笼动效
            //   「显示进度条」的那一刻对齐（灯笼起播 1s 后淡入 0.2s → InitLimtBtnUI 刷进度条）。
            //   原来这段排在插屏之后，中间隔着一整个插屏的时长，叶子永远比灯笼晚好几秒。
            if (!limitReached)
            {
                Showlimiticon.SetActive(false);
                ChessStageController.Instance.LimitPuzzleCount = cachedLimitCount;
                yield return StartCoroutine(RunDailyTaskSection(true));
            }

            // 根据进度决定是否自动弹出限时活动面板
            if (limitReached)
            {
                Showlimiticon.SetActive(true);
                int pupaBeforeLimit = GameDataManager.Instance.ButterflyData.currPupa;
                
                SystemManager.Instance.ShowPanel(PanelType.LimitTimeScreen);
                yield return new WaitUntil(() => !SystemManager.Instance.PanelIsShowing(PanelType.LimitTimeScreen));
                
                // ★ 统一走 ApplyPupaGainFromLimit：它会在落库延迟时稍等再结算，
                //   并以存档数据兜底校正入口数字（红点亮起时数字不会再停在旧值）
                yield return StartCoroutine(ApplyPupaGainFromLimit(pupaBeforeLimit,
                    _limitBtnTable != null ? _limitBtnTable._limitTimeEventButton.transform : null));

                // 面板关掉后再跑任务段：此时灯笼动效早已播完，不再对齐，按自身节奏播放
                ChessStageController.Instance.LimitPuzzleCount = cachedLimitCount;
                yield return StartCoroutine(RunDailyTaskSection(false));
            }
        }
        else
        {
            // 本局没有限时活动入口（未解锁 / 不展示）：任务段照旧单独跑
            ChessStageController.Instance.LimitPuzzleCount = cachedLimitCount;
            yield return StartCoroutine(RunDailyTaskSection(false));
        }
        // ★ 本页礼包弹窗（破冰 / 复购）已经占住结算页 → 本页不插屏，避免两个全屏营销叠在一起。
        //   这里提前判断是为了不把「主动让位」记成一次插屏失败埋点（AnalyticMgr.InsetAdFail）。
        if (ShopManager.shopManager != null && ShopManager.shopManager.IsSettlementGiftBlockingInterstitial)
        {
            Debug.Log("[ChessFinishView] 结算页礼包弹窗已占位 → 本页跳过插屏");
            // 本页不出插屏 → 立刻放行结算页插屏阶段，被暂缓的感谢赠礼可以正常补弹
            AdRuleManager.Instance?.EndSettlementInterstitialStage();
        }
        else
        {
            // ★ 灯笼加词动效（LimitBtnTable.ShowLimitWordAnim）在 CheckAndShowLimitedTimeEvent 里异步起播，
            //   整段约 2.0s；而上面只等了 LimitPanelGap(0.2s)。
            //   原来插屏就是在这一刻拉起的：全屏一盖，结算页的 DOTween 被冻住 → 玩家看到「灯笼动效卡住」，
            //   插屏关掉后才接着播。这里先等动效播完再出插屏（动效自带超时自愈，最长约 2.2s，
            //   LimitBtnTable 未展示 / 已播完时立即放行）。
            if (_limitBtnTable != null)
                yield return _limitBtnTable.WaitForWordAnimDone();

            // ★ 叶子飞入动效也一起等：它现在与灯笼进度条同时起播（约 1.9s 收尾），
            //   插屏只等灯笼的话，遇到节奏偏差就可能把叶子尾部盖住。
            if (_tasktable != null)
                yield return _tasktable.WaitForTaskAnimDone();

            // ★ 变现体验优化（2026-12-14）：填字结算插屏关闭后弹「插屏赠礼」
            //   传「本次已通关卡数」用于判定「填字 30 关之后」才赠（前 30 关结算弹窗多、金币需求低）；
            //   CurrentChessStage 此时已 +1（指向下一关），所以这里减 1 还原成本次通关关号。
            int interstitialClearedStage = GameDataManager.Instance.UserData.CurrentChessStage - 1;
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
                // ★ 失败原因由广告层旁路记录（加载失败 noFill / 展示超时 / 底层 fail 状态 / 规则拦截），
                //   避免只看到 False 却不知道是"规则拦了"还是"没填充"
                Debug.Log($"[AdRule] 调用广告插屏 {issuccess}" +
                          (issuccess ? "" : $" | 失败原因：{Middleware.AdsFailReason.GetInterstitialOrFallback()}"));

                // 插屏已结束（无论成功/失败/规则拦截）→ 结算页插屏阶段收尾，放行被暂缓的感谢赠礼
                AdRuleManager.Instance?.EndSettlementInterstitialStage();
            }, interstitialClearedStage);
        }
        // 将按钮显示逻辑提出来，并加一个安全判定。确保流程走到这里时，必定会展示按钮
        // ★ 位置保持在插屏之后：按钮一旦可点就会直接进下一关并关掉结算页，
        //   提前露出会把本页插屏跳过去，所以这里仍按「动效播完 → 插屏 → 按钮」的顺序。
        ShowNextStageButton();
        // ==========================================
        // 🌟【新时序接入】：检查并弹出【新手奖励】
        // ==========================================
        int clearedStage = GameDataManager.Instance.UserData.CurrentChessStage - 1;
        if (BeginnerBonusManager.Instance.CheckStageCleared(clearedStage, isJump))
        {
            // 等待新手奖励弹窗关闭（玩家点关闭回结算页，或点“立即参与”直接进下一关）
            yield return new WaitUntil(() => !SystemManager.Instance.PanelIsShowing(PanelType.BeginnerBonusPanel));
            
            // 刷新入口显隐状态
            if (_beginnerBonusEntryBtn != null)
            {
                _beginnerBonusEntryBtn.RefreshVisibility();
            }

            // 如果玩家在新手奖励里点了“立即参与”，结算页已被关闭，安全跳出协程
            if (!SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView))
            {
                _settlementEffectsStageDone = true;
                yield break;
            }
        }
        // ==========================================
        // 平滑涨满本关新增的外边框刻度
        // ==========================================
        if (_beginnerBonusEntryBtn != null && _beginnerBonusEntryBtn.gameObject.activeSelf)
        {
            _beginnerBonusEntryBtn.UpdateBorderProgress(true); // 传入 true，播放 0.5s 平滑填满动画
        }
        if(!isJump)
            AchievementManager.Instance.InitFinishAchieveTable(transform);
        // ★ 成就横幅已挂到结算页（插屏是否已关闭由 IsSettlementEffectsDone 再判）→ 本环节完成
        _settlementEffectsStageDone = true;
        
        // ==========================================
        // “新版禅意总分”数字滚动
        // ==========================================
        if (ChessStageController.Instance.CurrentTotalScore > 0)
        {
            int addZenCount = ChessStageController.Instance.CurrentTotalScore;
            
            // 读取新版独立总分
            int targetZenScore = GameDataManager.Instance.UserData.overallZenScore;
            int oldZenScore = Mathf.Max(0, targetZenScore - addZenCount);
            
            bool isRolling = true;

            // ★ 禅意分开始变化时起播，一直循环到分数加完（2609 A-3(5)）
            _zenRollSfx = AudioManager.Instance.PlaySoundEffectLoop("event_rank_change");

            DOTween.To(() => oldZenScore, x => 
                {
                    zenScoreText.text = x.ToString();
                }, targetZenScore, 1.0f)
                .SetEase(Ease.OutQuad)
                .OnComplete(() => 
                {
                    isRolling = false;
                    // 分数加完，立刻收掉滚动音效，不要拖到下一段
                    AudioManager.Instance.StopLoopSoundEffect(_zenRollSfx);
                    _zenRollSfx = null;
                    zenScoreText.transform.DOPunchScale(Vector3.one * 0.2f, 0.3f);
                });
                
            yield return new WaitUntil(() => !isRolling);
            // 兜底：面板中途关闭等异常路径下也要把音效收掉
            AudioManager.Instance.StopLoopSoundEffect(_zenRollSfx);
            _zenRollSfx = null;
            yield return new WaitForSeconds(FinishFlowTiming.AfterZenRoll);
        }
      
        // // ==========================================
        // // 播放莲花飞向禅意榜的动画！
        // // ==========================================
        bool isRankActive = GameDataManager.Instance.UserData.isJoinedZenRank && 
                            ZenRankManager.Instance.RemainingSeconds > 0;
        if (isRankActive && _zenRankBtn != null && _zenRankBtn.gameObject.activeSelf && ChessStageController.Instance.CurrentTotalScore > 0)
        { 
            yield return StartCoroutine(PlayZenLotusFlyAnim());
        }

        if (butterflyBtn.gameObject.activeSelf && ButterfliesManager.Instance.IsOpen
            && ChessStageController.Instance.EarnedPupaThisLevel > 0)
        {
            // ★ 蝉蛹进度粒子从「禅意分」位置起飞：本关这颗蝉蛹是倒计时兑换的禅意分补够 M2(150) 才拿到的，
            //   从禅意分飞出才能把「分够了 → 蝉蛹来了」串起来；禅意分节点缺失时退回原来的面板中心。
            bool fromZenScore = zenScoreText != null;
            Vector3 pupaFlyStart = fromZenScore ? zenScoreText.transform.position : Vector3.zero;
            yield return StartCoroutine(PlayPupaFlyAnim(ChessStageController.Instance.EarnedPupaThisLevel, pupaFlyStart, fromZenScore));
        }

        //  步骤三：树叶额外金币起飞（从中央飞向 Header 金币槽）
        // ==========================================
        var leafReward = ChessStageController.Instance.GetAllLeafRewards(leafCollected);
        if (leafReward != null && leafReward.Count > 0)
        {
            CustomFlyInManager.Instance.FlyInGold(Content.transform, () =>
            {
                GameDataManager.Instance.UserData.UpdateGold(leafReward[0].Value, true, true, "树叶收集结算获得");
                // EventDispatcher.instance.TriggerChangeGoldUI(leafReward[0].Value, true);
            });
            yield return new WaitForSeconds(FinishFlowTiming.CoinFlyGap);
        }

        // ★ 每日任务段（进度更新 + 叶子飞入动效）已提前到限时活动段旁执行，
        //   详见 RunDailyTaskSection()：这样叶子与灯笼进度条同一刻出现，而不是等插屏关掉后才飞。
        //   这里只保留进度字段清零（捕鱼段之后不再使用）。
        ChessStageController.Instance.LimitPuzzleCount = 0;
        if (FishInfoController.Instance.IsOpen() &&
            FishInfoController.Instance.IsShowFishProgressAnim() && 
            _matchFishtable.FishBtn.gameObject.activeSelf)
        {
            _matchFishtable.ShowFishWordAnim();
            StartCoroutine(UpdateFishRankUI());
            //yield return new WaitForSeconds(1.2f);
        }
        else
        {
            // 本局不播飞入竞速动效 → 立即解冻，避免入口进度一直停在更新前的旧值
            _matchFishtable.ReleaseHeldEntryText();
        }

        AnalyticMgr.UserPropertie();
        
#if Unity_ShowLog || UNITY_EDITOR
        if (GameCoreManager.Instance.IsTrueAuto)
        {
            yield return new WaitForSeconds(1.2f);
            OnNextButtonClick();
        }
#endif
    }

    /// <summary>
    /// 显示「下一关」按钮（首次显示时淡入）。
    /// ★ 幂等：已显示则直接返回，因此可以在多个时点安全调用。
    /// ★ 时点：在动效（灯笼 / 叶子）播完并拉起插屏之后，与原来的顺序一致 ——
    ///   按钮一可点就会关掉结算页进下一关，过早露出会把本页插屏跳过去。
    /// </summary>
    private void ShowNextStageButton()
    {
        if (nextStageBtn == null) return;
        if (nextStageBtn.gameObject.activeSelf) return;

        nextStageBtn.gameObject.SetActive(true);

        CanvasGroup btnCanvasGroup = nextStageBtn.gameObject.GetComponent<CanvasGroup>();
        if (btnCanvasGroup != null)
        {
            btnCanvasGroup.alpha = 0f;
            btnCanvasGroup.DOFade(1f, 0.3f);
        }
    }

    /// <summary>
    /// 结算页每日任务段：更新任务进度并起「叶子飞入每日任务按钮」动效。
    /// ★ 位置被刻意提前到限时活动（灯笼）段旁边：叶子与灯笼进度条同一刻出现，
    ///   而不是等插屏播完、页面回到结算后才飞（那样两者永远错开一整段插屏的时间）。
    /// </summary>
    /// <param name="alignToLantern">
    /// true = 把叶子动效起播时刻对齐到灯笼「显示进度条」的那一刻（灯笼起播 1s + 淡入 0.2s）；
    /// false = 按自身默认节奏（1s 后）播放。
    /// </param>
    private IEnumerator RunDailyTaskSection(bool alignToLantern)
    {
        if (GameDataManager.Instance.UserData.isAllCompleteTask || _tasktable == null
            || !_tasktable.TaskBtn.gameObject.activeSelf)
            yield break;

        // 灯笼动效没在播、或进度条已经显示过 → 返回 -1，TaskTable 回落到默认 1s
        float alignDelay = (alignToLantern && _limitBtnTable != null)
            ? _limitBtnTable.GetDelayToProgressShow()
            : -1f;

        // 先钉住「本局更新前」的每日任务按钮状态（红点 / 完成态），
        // 等叶子飞入动效播完后再刷成现在的状态；必须在 CheckTasksScreen → UpdateTaskProgress 之前抓取
        _tasktable.CapturePreviousTaskState();
        _tasktable.CheckTasksScreen(alignDelay);
        yield return new WaitForSeconds(FinishFlowTiming.TaskPanelGap);
    }

    private IEnumerator UpdateFishRankUI()
    {
        FishInfoController.Instance.RoundResultFishRank();
        _matchFishtable.UpdateFishRank();

        WaitForSeconds wait = new WaitForSeconds(1f);
        while (_matchFishtable.FishBtn.gameObject.activeSelf)
        {
            yield return wait;
            FishInfoController.Instance.RoundResultFishRank();
            _matchFishtable.UpdateFishRank();
        }
    }

    private IEnumerator CheckZenRankBtn()
    {
        if (!ZenRankManager.Instance.IsOpen())
            yield break;
        
        ZenRankButton rankComp = _zenRankBtn.GetComponent<ZenRankButton>();
        WaitForSeconds waitTime = new WaitForSeconds(0.5f);
        while (_zenRankBtn.gameObject.activeSelf)
        {
            yield return waitTime;
            rankComp.CheckRankProgress();
        }
    }

    private void OnNextButtonClick()
    {
        _hasPlayedRewardSequence = false; // 离开结算页去下一关时重置标记

        // ★ 离开结算页不清礼包登记：礼包按「限时截止时间」有效，
        //   主页（PrimaryInterface）要用同一份登记显示入口按钮，玩家回大厅后仍可购买。
        //   失效时机：礼包购买成功 / 限时结束 / 下一次结算重新判定（TryShowSettlementGiftPopup 内 Clear）。
        //
        // ★ 转场不能依赖 HidePanel 的 onComplete：
        //   一、HidePanel 在 _loadedPanels 找不到面板时会直接 return，onComplete 被静默吞掉，
        //      表现为「结算页关了、顶栏还在、下一关永远不进」；
        //   二、HeaderSection 会在拼字网格搭盘完成后被 ShowTopPanel() 重新 Show 回来，
        //      回调时序不稳定。
        //   这里改成先隐藏（纯视觉），再显式进下一关，最后关闭结算页，三者解耦。
        SystemManager.Instance.HidePanel(PanelType.HeaderSection, false);
        LoadNextStage();
        Close();
    }

    private void LoadNextStage()
    {
        ChessStageController.Instance.SetStageData(ChessStageController.Instance.CurrentStage);
        SystemManager.Instance.ShowPanel(PanelType.ChessPlayArea);
    }


    private void UnlockBtnsUI()
    {
        // 1. 蝶园入口
        RefreshButterflyButtonState();
        // 2. 禅修榜入口（委托给组件自身的 CheckRankProgress 处理三态）
        StartCoroutine(CheckZenRankBtn());
        // 3. 每日任务按钮
        SetupActivityButton(
            _tasktable.TaskBtn, 
            _tasktable.LockObj, // 若预制体上有锁图标节点可在此传入
            AppGameSettings.ShowRequirements.DailyMissionsShow, // 若有专属展示等级换成 ShowRequirements
            DailyTaskManager.Instance.IsOpen()
        );

        // 4. 限时活动按钮
        SetupActivityButton(
            _limitBtnTable._limitTimeEventButton, 
            _limitBtnTable.LockObj,
            AppGameSettings.ShowRequirements.TimeLimitShow,
            LimitTimeManager.Instance.IsOpen()
        );
        _limitBtnTable.InitLimtBtnUI();
        
        bool isLimitUnlocked = _limitBtnTable._limitTimeEventButton.gameObject.activeSelf && 
                               _limitBtnTable._limitTimeEventButton.interactable;
        
        if (isLimitUnlocked && !LimitTimeManager.Instance.IsComplete())
        {
            Content.gameObject.SetActive(true);
            DailyTaskManager.Instance.UpateButterflyTaskUI();
        }
        else
        {
            Content.gameObject.SetActive(false);
        }

        // 5. 捕鱼对战入口
        // 口径与首页 CheckFishBtnUI 一致：未解锁前整块隐藏入口，解锁（进度到 39 或老用户豁免且采样≥9）后
        // 沿用活动时间窗显示。显隐逻辑统一收在 MatchFishTable.RefreshEntryState。
        if (_matchFishtable != null && _matchFishtable.FishBtn != null)
        {
            // 先钉住「上一次更新前」的竞速进度，等飞入竞速动效落点后再刷成现在进度
            _matchFishtable.CapturePreviousEntryText();
            _matchFishtable.RefreshEntryState();
            // ★ 本页竞速刷新刚完成本轮并上报了竞速成就：若本页奖励序列已走完（无等待的同步路径），
            //   立即补弹一次成就横幅，保证本轮完成的竞速成就横幅就在当前拼字结算页弹出。
            if (_settlementEffectsStageDone && _pendingAchieveBannerRoutine == null)
                TryPopPendingAchieveBanner();
            if (_matchFishtable.FishBtn.interactable &&
                _matchFishtable.FishBtn.transform.parent.gameObject.activeSelf)
            {
                StartCoroutine(UpdateFishRankUI());
            }
        }

        // 6. 新手奖励入口
        if (_beginnerBonusEntryBtn != null)
        {
            _beginnerBonusEntryBtn.RefreshVisibility();
        }
    }

    private void UnlockButton(Button button, int unlockLevel, string panelName, string openTime)
    {
        int currentStage = Mathf.Max(GameDataManager.Instance.UserData.CurrentChessStage,
            GameDataManager.Instance.UserData.CurrentHexStage);
        bool isUnlocked = currentStage >= unlockLevel || !string.IsNullOrEmpty(openTime);

        button.gameObject.SetActive(isUnlocked);

        if (!isUnlocked) return;
        if (currentStage != unlockLevel) return;

        AudioManager.Instance.PlaySoundEffect("BtnUnlock");
        //SystemManager.Instance.ShowPanel(panelName);
    }

    /// <summary>
    /// 限时活动按钮点击处理
    /// </summary>
    private void OnLimitTimeEventButtonClicked()
    {
        // ★ 手动进灯笼面板同样要同步蝶蛹（原来这里只 ShowPanel，领完蛹入口数字不动）
        OpenLimitTimeScreenWithPupaSync(_limitBtnTable != null ? _limitBtnTable._limitTimeEventButton.transform : null);
        
        AchievementManager.Instance.DisableFinishAchieveTable();
    }

    /// <summary>
    /// 播放莲花飞向禅意排行榜的动画
    /// </summary>
    private IEnumerator PlayZenLotusFlyAnim()
    {
        // 1. 获取本局获得的禅意数量（替换为你实际增加的变量，比如这里测试用 +15）
        int addZenCount =
            ChessStageController.Instance.CurrentTotalScore; // 比如：GameDataManager.Instance.UserData.AddZenCount

        // 如果增加了禅意，且排行榜按钮开启了，才播动画
        if (addZenCount > 0 && _zenRankBtn != null && _zenRankBtn.gameObject.activeSelf)
        {
            Vector3 startPos = _centerLotusImage != null
                ? _centerLotusImage.transform.position
                : zenScoreText.transform.position + new Vector3(0, 80f, 0);

            // ==========================================
            // 🌟 阶段一：原地的暗荷花，直接替换图片变成亮荷花！
            //    ★ 20261204：点亮不再阻塞等待。禅意分一加完，莲花就要立刻起飞；
            //      飞行道具的弹出会盖在中心荷花上，视觉上依旧是"荷花亮起 → 飞走"，
            //      但中间那 0.8s 的盲等被彻底去掉。
            // ==========================================
            // 1. 直接替换图片
            // Image ligh = _centerLotusImage.transform.GetChild(0).GetComponent<Image>();
            _centerLotusImage.DOFade(1, FinishFlowTiming.LotusLightFade).OnComplete(() =>
            {
                // 2. 顺便给它一个“砰”地亮起的弹跳小动效 (放大到 1.02 倍再缩回来)
                _centerLotusImage.transform.DOScale(1.02f, 0.2f).SetLoops(1, LoopType.Yoyo);
            });
            // 3. 点亮与起飞并行：这里不再等待（原先是等 LotusLightFade + LotusLightHold ≈ 0.8s），
            //    直接进入飞行道具初始化，分数加完的第一帧莲花就开始往按钮飞。

            // 初始化莲花状态（放在屏幕中央或者特定初始位置）
            Canvas canvas = lotusInstance.GetComponent<Canvas>();
            if (canvas == null) canvas = lotusInstance.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingLayerName = "PopPanel"; // 保持和你前面配置的一样
            canvas.sortingOrder = 100;
            GraphicRaycaster raycaster = lotusInstance.GetComponent<GraphicRaycaster>();
            if (raycaster == null) raycaster = lotusInstance.AddComponent<GraphicRaycaster>();
            raycaster.enabled = false; // 飞行期间不要阻挡点击
            CanvasGroup cg = lotusInstance.GetComponent<CanvasGroup>();
            if (cg == null) cg = lotusInstance.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.alpha = 1f; // 如果你想稍微有点透明度，可以改成 0.9f
            lotusInstance.SetActive(true);
            Text textComponent = lotusInstance.GetComponentInChildren<Text>();
            if (textComponent != null) textComponent.text = "+" + addZenCount;

            lotusInstance.transform.position = _centerLotusImage.transform.position;
            lotusInstance.transform.localScale = Vector3.zero; // 先缩小，准备弹出
            // ==========================================
            // 第二步：计算绕开中心障碍物的弧线路径
            // ==========================================
            // Vector3 startPos = lotusInstance.transform.position;
            Vector3 endPos = _zenRankBtn.transform.position;
            // 取起点和终点的中心点
            Vector3 midPos = (startPos + endPos) / 2f;
            float distance = Vector3.Distance(startPos, endPos);

            // 🌟 1. 获取当前 Canvas 的真实物理边界
            RectTransform canvasRect = GetComponentInParent<Canvas>().GetComponent<RectTransform>();
            Vector3[] corners = new Vector3[4];
            canvasRect.GetWorldCorners(corners);

            // corners[0]是左下角，corners[2]是右上角
            float canvasRightX = corners[2].x;
            float canvasWidth = corners[2].x - corners[0].x;

            // 🌟 2. 划定护城河：屏幕最右侧往回退 10% 的宽度，作为绝对安全线
            float safeRightX = canvasRightX - (canvasWidth * 0.1f);

            // 🌟 3. 计算理想偏移量（把 0.4 稍微降到 0.35，对长屏幕来说弧度更自然）
            float idealTargetX = midPos.x + (distance * 0.35f);

            // 🌟 4. 核心数学拦截公式：控制点X <= 2 * 安全边界 - 中心点X
            float maxAllowedX = 2f * safeRightX - midPos.x;

            // 🌟 5. 最终取值：谁小听谁的（确保绝不越过安全线）
            midPos.x = Mathf.Min(idealTargetX, maxAllowedX) - 1.2f;

            // 构成 3 个点的路径数组
            Vector3[] pathPoints = new Vector3[] { startPos, midPos, endPos };

            // 2. 使用 DOTween 创建连续动画序列
            Sequence seq = DOTween.Sequence();
            seq.SetLink(lotusInstance);
            seq.AppendCallback(() => AudioManager.Instance.PlaySoundEffect("LotusPop", 0, 1));
            // 动作1：在起点瞬间弹出来，稍微悬浮一下给玩家看清楚
            seq.Append(lotusInstance.transform.DOScale(1.2f, FinishFlowTiming.LotusPopScale).SetEase(Ease.OutBack));
            // 动作2：停顿展示一下数字，让玩家看清楚加了多少
            seq.AppendInterval(FinishFlowTiming.LotusFlyHold);

            // 动作3：朝排行榜按钮飞过去！
            // PathType.CatmullRom 会让物体平滑地穿过我们设定的那个侧边中点
            seq.Append(lotusInstance.transform.DOPath(pathPoints, FinishFlowTiming.LotusFlyDuration, PathType.CatmullRom).SetEase(Ease.InCubic));
            // 边飞边缩小，表现出“飞入框内”的纵深感
            // seq.Join(lotusInstance.transform.DOScale(0.4f, 1.8f).SetEase(Ease.InQuad));
            bool isAnimFinished = false;
            // 动作4：飞到目标后的回调
            seq.OnComplete(() =>
            {
                // 1. 飞到了，把飞行道具隐藏
                lotusInstance.SetActive(false);
                // 2. 通知目标按钮：“砸到你了，请播放你的震动特效和刷新逻辑！”
                _zenRankBtn.PlayAbsorbEffect(addZenCount);
                isAnimFinished = true;

                // 🌟 (可选) 在这里调用刷新排行榜按钮文字/总数的逻辑
                if (_zenRankBtn != null)
                    _zenRankBtn.GetComponent<ZenRankButton>().FetchMyCurrentRank();
            });

            yield return new WaitUntil(() => isAnimFinished);
            // 落位后稍作缓冲，再让结算界面去播下一个（比如灯笼）的动画
            yield return new WaitForSeconds(FinishFlowTiming.AfterLotusLand);
        }
    }

    /// <summary>
    /// 播放蝶蛹飞向蝴蝶按钮，并增加进度的动画
    /// </summary>
    private IEnumerator PlayPupaFlyAnim(int earnedPupa, Vector3 startPos, bool useWorldPos)
    {
        if (ButterfliesManager.Instance.IsAllButterfliesCollected()) yield break;
        // 如果本局获得了蝶蛹，才播放动画
        if (earnedPupa > 0 && butterflyBtn != null)
        {
            int completedCount = 0;
            bool allDone = false;
            // 循环生成蝶蛹 (获得几个就飞几次)
            for (int i = 0; i < earnedPupa; i++)
            {
                GameObject pupaInstance = _pupaPool.GetObject();

                Canvas canvas = pupaInstance.GetComponent<Canvas>();
                if (canvas == null) canvas = pupaInstance.AddComponent<Canvas>();
                
                canvas.overrideSorting = true;
                canvas.sortingLayerName = "PopPanel";
                canvas.sortingOrder = 10;
                pupaInstance.SetActive(true);
                if (useWorldPos)
                    pupaInstance.transform.position = startPos; // 比如从限时按钮飞出
                else
                    pupaInstance.transform.localPosition = startPos; // 比如从屏幕中间飞出
                
                pupaInstance.transform.localScale = Vector3.one;

                Sequence seq = DOTween.Sequence();
                seq.SetLink(pupaInstance);

                // 动作1：向上弹起
                seq.Append(pupaInstance.transform.DOLocalMoveY(150f, 0.4f).SetRelative(true).SetEase(Ease.OutQuad));

                // 动作2：飞向蝴蝶按钮，同时缩小
                seq.Append(pupaInstance.transform.DOMove(butterflyBtn.transform.position, 0.6f).SetEase(Ease.InBack));
                seq.Join(pupaInstance.transform.DOScale(0.5f, 0.6f));
                
                // 动作3：飞到了！
                seq.OnComplete(() =>
                {
                    AudioManager.Instance.PlaySoundEffect("getPupa"); // 播放获得音效
                    completedCount++;
                    _currentVisualPupa++;
                    UpdateButterflyProgressUI(_currentVisualPupa); // 触发 UI 更新动画

                    // 可选：让按钮有个被击中的弹跳反馈
                    // ★ 先清掉上一次未播完的 punch 并复位：DOPunchScale 会以「当前 scale」为基准，
                    //   多个蝶蛹间隔仅 0.12s（PupaStagger）而 punch 时长 0.3s，叠加后会把按钮
                    //   永久留在 0.8 倍大小（红点刚亮起时正是连飞蝶蛹的时刻）。
                    Transform btnTf = butterflyBtn.transform;
                    btnTf.DOKill();
                    btnTf.localScale = Vector3.one;
                    btnTf.DOPunchScale(Vector3.one * 0.08f, 0.25f, 6, 0.5f)
                         .OnComplete(() => { if (btnTf != null) btnTf.localScale = Vector3.one; })
                         .OnKill(() => { if (btnTf != null) btnTf.localScale = Vector3.one; });
                    if (completedCount >= earnedPupa)
                        allDone = true;

                    _pupaPool.ReturnObjectToPool(pupaInstance.GetComponent<PoolObject>());
                });
                // 每个蝶蛹启动后，间隔一小段再启动下一个（最后一个不用等）
                if (i < earnedPupa - 1)
                    yield return new WaitForSeconds(FinishFlowTiming.PupaStagger);
            }
            // 等待所有蝶蛹动画彻底结束
            yield return new WaitUntil(() => allDone);
            // 所有蝶蛹都飞完了，稍微停顿一下再继续后面的流程
            // yield return new WaitForSeconds(0.8f);
        }

        // ★ 动画可能因面板切换 / 对象失活被打断，这里以存档数据兜底校正入口数字与进度条，
        //   避免入口停在比实际少几个的旧值上（红点亮着但数字不对）。
        if (butterflyBtn != null && !ButterfliesManager.Instance.IsAllButterfliesCollected())
        {
            _currentVisualPupa = Mathf.Max(0, GameDataManager.Instance.ButterflyData.currPupa);
            UpdateButterflyProgressUI(_currentVisualPupa, true);
        }
    }

    /// <summary>
    /// 结算页打开限时灯笼面板：面板里领到的蝶蛹会直接进存档（HeaderSection.ShowPupaTableAnima），
    /// 但入口不会自动刷新，所以关闭面板后要按差值补一次飞入 + 进度刷新。
    /// </summary>
    private void OpenLimitTimeScreenWithPupaSync(Transform flyFrom)
    {
        int pupaBefore = GameDataManager.Instance.ButterflyData.currPupa;
        SystemManager.Instance.ShowPanel(PanelType.LimitTimeScreen);
        StartCoroutine(SyncPupaAfterLimitScreen(pupaBefore, flyFrom));
    }

    private IEnumerator SyncPupaAfterLimitScreen(int pupaBefore, Transform flyFrom)
    {
        // 等面板真正关闭（玩家可能反复开关，等到彻底不显示再结算）
        yield return new WaitUntil(() => !SystemManager.Instance.PanelIsShowing(PanelType.LimitTimeScreen));
        yield return null;
        yield return StartCoroutine(ApplyPupaGainFromLimit(pupaBefore, flyFrom));
    }

    /// <summary>
    /// 把限时灯笼面板里获得的蝶蛹补到蝴蝶入口（飞入 + 进度条/红点刷新）。
    /// ★ 面板里的蝶蛹是「先飞到顶栏、落库回调里才 AddPupa」，面板一关落库可能还没发生，
    ///   所以这里要等一小会儿把落库等出来，否则差值恒为 0、入口永远不刷新。
    /// </summary>
    private IEnumerator ApplyPupaGainFromLimit(int pupaBefore, Transform flyFrom)
    {
        int currPupa = GameDataManager.Instance.ButterflyData.currPupa;
        float grace = 0.7f;
        while (currPupa - pupaBefore <= 0 && grace > 0f)
        {
            grace -= Time.unscaledDeltaTime;
            yield return null;
            currPupa = GameDataManager.Instance.ButterflyData.currPupa;
        }

        int gained = currPupa - pupaBefore;
        if (gained > 0)
        {
            // 领奖时数据已经加过了，入口视觉值先退回领奖前，再让蝶蛹逐个飞入补齐
            _currentVisualPupa = Mathf.Max(0, currPupa - gained);

            if (butterflyBtn != null && butterflyBtn.gameObject.activeSelf
                && ButterfliesManager.Instance.IsOpen
                && !ButterfliesManager.Instance.IsAllButterfliesCollected())
            {
                Vector3 startPos = flyFrom != null ? flyFrom.position : butterflyBtn.transform.position;
                yield return StartCoroutine(PlayPupaFlyAnim(gained, startPos, true));
            }
        }

        // 无论有没有差值都以存档为准兜底，保证红点亮起时数字是对的
        if (butterflyBtn != null && !ButterfliesManager.Instance.IsAllButterfliesCollected())
        {
            _currentVisualPupa = Mathf.Max(0, GameDataManager.Instance.ButterflyData.currPupa);
            UpdateButterflyProgressUI(_currentVisualPupa, true);
        }
    }

    private void OnButterflyClick()
    {
        // 未解锁（第 12 关前）只展示带锁入口，不进入蝶园
        if (!ButterfliesManager.Instance.IsOpen) return;
        if (GameCoreManager.Instance.PanelState == PanelState.MainMenuPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.PrimaryInterface);
        }
        else if (GameCoreManager.Instance.PanelState == PanelState.FinishXiaoPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.StageFinishView);
        }
        else if (GameCoreManager.Instance.PanelState == PanelState.FinishPingPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.ChessFinishView);
        }

        SystemManager.Instance.HidePanel(PanelType.HeaderSection, true,
            () => { SystemManager.Instance.ShowPanel(PanelType.ButterflyHome); });
    }

    /// <summary>
    /// 统筹处理禅修榜结算、加入雷达、名次变动的三重状态
    /// </summary>
    private IEnumerator HandleZenRankFlowRoutine()
    {
        // 0. 前置检查：功能是否已经解锁？没解锁直接跳过
        bool isZenUnlocked = _zenRankBtn != null && _zenRankBtn.gameObject.activeSelf;
        if (!isZenUnlocked) yield break;

        // ★ 礼包优先：破冰/复购弹窗先弹、弹完（或被关掉）之后，再走排行榜的开始界面 / 名次变化弹窗
        yield return StartCoroutine(WaitSettlementGiftPopupClosed());
  
        var userData = GameDataManager.Instance.UserData;
        if (userData.isJoinedZenRank && userData.HasUnclaimedUpdateJoin)
        {
            userData.HasUnclaimedUpdateJoin = false;
        }
        // 正常首次解锁的条件（已经包含 !isJoinedZenRank）
        bool isFirstUnlockZen = !userData.isJoinedZenRank &&
                                userData.CurrentChessStage == ZenRankManager.Instance.GetUnlockStageCondition();
        // 升级更新触发的条件，必须要求玩家当前【不在榜单内】
        bool isUpdateUnlockZen = !userData.isJoinedZenRank && userData.HasUnclaimedUpdateJoin;
        
        if (isFirstUnlockZen || isUpdateUnlockZen)
        {
            // ---------- 检查昵称（与 ZenRankButton 点击逻辑一致）----------
            // 判断是否允许弹出起名窗
            if (userData.CanShowCharInfoPopup())
            {
                // 标记已弹出，避免后续重复弹窗
                userData.MarkCharInfoPopupShown();
                // 弹出起名面板，阻塞等待关闭
                SystemManager.Instance.ShowPanel(PanelType.RewardNamePanel);
                yield return new WaitUntil(() => !SystemManager.Instance.PanelIsShowing(PanelType.RewardNamePanel));
            }
            // ---------- 昵称检查结束 ----------
            
            UIWindow radarWindow = SystemManager.Instance.ShowPanel(PanelType.ZenRankStartScreen);
            if (radarWindow != null)
            {
                ZenRankStartScreen startScreen = radarWindow.GetComponent<ZenRankStartScreen>();
                startScreen.SetSourcePanel(PanelType.ChessFinishView);
                startScreen.SetForcedMode(true); // 🌟 开启强制模式，隐藏关闭按钮！
            }

            GameDataManager.Instance.UserData.HasUnclaimedUpdateJoin = false;
            // 既然强制弹出了匹配页，玩家必须点击匹配，匹配完会自动触发进下一关
            // 此时结算页会被强行关闭。所以在这里使用死循环挂起，不让后续代码继续执行！
            yield return new WaitUntil(() => !SystemManager.Instance.PanelIsShowing(PanelType.ZenRankStartScreen));
            yield break; // 匹配结束界面关闭后，直接退出协程
        }
        // ==========================================
        // 🌟【关键修复】：静默检查赛季状态 (绝对不在这里弹窗)
        // ==========================================
        bool hasSettlement = false;
        bool isCheckFinished = false;
        // 直接调用底层 API 请求，不走带 UI 的 Routine
        yield return APIGateway.Instance.LeaderboardApi.CheckZenSettlement((res) =>
        {
            if (res != null)
            {
                hasSettlement = res.has_settlement;
            }
            isCheckFinished = true;
        });

        yield return new WaitUntil(() => isCheckFinished);
        // 如果服务器标记已有结算，或者本地倒计时已经归零，说明处于“赛季交替期”
        if (hasSettlement || ZenRankManager.Instance.RemainingSeconds <= 0)
        {
            Debug.Log("[ZenFlow] 检测到赛季已结束或有待领取的奖励。静默拦截：胜利页不弹结算，跳过排名变化动画。");
            // 直接退出流程！玩家点继续后会回到大厅，由大厅统一管理赛季结算弹窗的弹出。
            yield break; 
        }
        // ==========================================
        int addZenCount = ChessStageController.Instance.CurrentTotalScore;
        // 纯净判断：加入了、赛季没结束、得分>0 -> 弹名次变化面板！
        if (userData.isJoinedZenRank && ZenRankManager.Instance.RemainingSeconds > 0 && addZenCount > 0)
        {
            yield return StartCoroutine(CheckAndShowZenRankChange(addZenCount));
        }
    }

    /// <summary>
    /// 结算页会弹更优先的弹窗时，取消本次破冰/复购礼包（<b>弹窗不出，入口也不出</b>）。
    ///
    /// 需求（2026-11-21 口径）：当前结算页会弹以下任意一个 → 本次礼包整条链路作废：
    ///   1. 插屏 —— <b>例外</b>：插屏不再让礼包作废，改为「礼包让位、插屏播完关闭后再弹礼包」
    ///   2. 每日连胜 / 七日胜利弹窗（SignWinScreen）/ 七日签到（SevenSignScreen）
    ///   3. 灯笼结算 / 灯明心悟页面（LimitTimeScreen，达成进度会自动弹）
    ///   4. 新手奖励活动进度弹窗（BeginnerBonusPanel）
    ///   5. 锦鲤竞速活动开始弹窗（CompetitionStart，玩家点捕鱼入口才弹；展示中会走 ShopManager 的实时拦截）
    ///
    /// ★ 以前这里只"取消弹窗、保留按钮"，玩家会看到一个没弹过窗的礼包入口；
    ///   现在 <see cref="ShopManager.SuppressSettlementGiftPopup"/> 会连登记和入口一起撤掉。
    /// </summary>
    private void CancelSettlementGiftIfBlocked()
    {
        if (ShopManager.shopManager == null) return;
        if (ShopManager.shopManager.IsSettlementGiftPopupSuppressed) return;

        // ★ 礼包弹窗已经真的弹出来了：本页按「礼包优先」走，不再做占位撤销。
        //   否则会把玩家正看着的弹窗底下的登记/入口撤掉，接着插屏还会叠上来（双弹窗）。
        //   插屏侧已在 AdRuleManager.TryShowInterstitial 里对「礼包弹窗展示中/待弹出」做让位。
        if (ShopManager.shopManager.IsSettlementGiftPopupShowing)
        {
            Debug.Log("[ChessFinishView] 结算页礼包弹窗已在展示 → 本页不再因插屏等占位撤销礼包，插屏让位");
            return;
        }

        string reason = null;

        // 2. 每日连胜 / 七日胜利 / 七日签到 / 回归首胜
        if (isShowWinSign || isTriggerFirstWin)
        {
            reason = isShowWinSign ? "每日连胜签到弹窗" : "回归首胜弹窗";
        }
        else if (StreakManager.Instance != null && StreakManager.Instance.IsCanShowWinSign())
        {
            reason = "每日连胜签到弹窗";
        }
        else if (SystemManager.Instance != null
                 && (SystemManager.Instance.PanelIsShowing(PanelType.SignWinScreen)
                     || SystemManager.Instance.PanelIsShowing(PanelType.SignAwardScreen)
                     || SystemManager.Instance.PanelIsShowing(PanelType.SevenSignScreen)))
        {
            reason = "每日连胜/签到弹窗";
        }

        // 1. 插屏（本页 Rank 流程之后会尝试播）
        //   ★ 需求（2026-11-21）：插屏不再让礼包整体作废 —— 礼包「让位」，等插屏播放完关闭后
        //     由 AdRuleManager → ShopManager.NotifyInterstitialClosed() 补弹，两个全屏不叠、礼包也不丢。
        if (reason == null && AdRuleManager.Instance != null
            && (AdRuleManager.Instance.IsInterstitialShowing || AdRuleManager.Instance.CanShowInterstitial()))
        {
            ShopManager.shopManager.DeferSettlementGiftPopupForInterstitial("结算页本页稍后会播插屏");
        }

        // 3. 灯笼结算 / 灯明心悟（限时活动页达成条件会自动弹）
        if (reason == null && WillAutoShowLimitTimePanel())
        {
            reason = "灯笼（限时活动）结算页";
        }

        // 4. 新手奖励活动进度弹窗（本关到节点会弹）
        if (reason == null && BeginnerBonusManager.Instance != null &&
            BeginnerBonusManager.Instance.WillPopupOnStageCleared(
                GameDataManager.Instance.UserData.CurrentChessStage - 1))
        {
            reason = "新手奖励活动进度弹窗";
        }

        if (!string.IsNullOrEmpty(reason))
            ShopManager.shopManager.SuppressSettlementGiftPopup(reason);
    }

    /// <summary>
    /// 本页是否会自动弹「灯笼 / 灯明心悟」限时活动页（与 PlayRewardSequence 里的判定同口径）。
    /// ★ 结算页的词数是在 PlayRewardSequence 里才加进 LimitTimeManager 的，
    ///   这里要把「本局待加的词数」补上再比目标，否则会漏判（礼包先弹、灯笼后弹）。
    /// </summary>
    private bool WillAutoShowLimitTimePanel()
    {
        if (_limitBtnTable == null || _limitBtnTable._limitTimeEventButton == null) return false;
        if (!_limitBtnTable._limitTimeEventButton.gameObject.activeSelf) return false;

        LimitTimeManager limit = LimitTimeManager.Instance;
        if (limit == null || limit.CurlimitData == null) return false;
        if (limit.IsComplete()) return false;

        int pendingWords = 0;
        if (ChessStageController.Instance != null)
            pendingWords = Mathf.Max(0, ChessStageController.Instance.GetDoubleRewardedPuzzleCount());

        return GetCompletedWordCount() + pendingWords >= limit.CurlimitData.num;
    }

    /// <summary>
    /// 等结算礼包弹窗（破冰 / 复购）弹完并被关闭。
    /// 礼包策略在结算页出现之前就已「预登记」，真正弹窗要等 1.2s，所以这里要同时等两个状态：
    ///   1. 还有礼包等着弹（ShopManager.IsSettlementGiftPopupPending）；
    ///   2. AdsDiscountScreen 正在展示。
    /// 都没有 → 立即返回（没礼包时不影响原流程）；超过 maxWait 兜底放行，避免礼包链路异常卡死结算。
    /// </summary>
    private IEnumerator WaitSettlementGiftPopupClosed()
    {
        // ★ 礼包已让位给插屏（插屏先播、礼包插屏关闭后再弹）→ 这里不能等，
        //   否则会一直等到兜底超时，把后面的插屏 / 排行榜流程全卡住。
        if (ShopManager.shopManager != null && ShopManager.shopManager.IsSettlementGiftDeferredForInterstitial)
            yield break;

        const float maxWait = 20f;
        float waited = 0f;

        while (waited < maxWait)
        {
            bool pending = ShopManager.shopManager != null && ShopManager.shopManager.IsSettlementGiftPopupPending;
            bool showing = SystemManager.Instance != null
                           && SystemManager.Instance.PanelIsShowing(PanelType.AdsDiscountScreen);

            if (!pending && !showing) yield break;

            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        Debug.LogWarning("[ChessFinishView] 等待结算礼包弹窗超过 20s，继续后续流程");
    }

    // ==========================================
    // 串行弹窗 1：禅修榜排名变动面板 (已清理净化)
    // ==========================================
    private IEnumerator CheckAndShowZenRankChange(int addZenCount)
    {
        float waitTime = 0f;
        while (ZenRankManager.Instance.IsFetching)
        {
            waitTime += Time.deltaTime;
            if (waitTime > 5f) yield break; // 超时保护
            yield return null;
        }
        var myData = ZenRankManager.Instance.MyCurrentRankData;
        Debug.Log($"【Rank Debug - Flow】是否进入排名变化加载之前 myData: {(myData != null ? "非空" : "空")}");
        
        if (myData != null)
        {
            // 1. 严格使用缓存中的旧数据，如果没缓存(首次)，说明旧分数就是现在分数减去新增
            // int realOldScore = Mathf.Max(0, myData.score - addZenCount);
            int realOldScore = ZenRankManager.Instance.CachedOldScore;
            int realOldRank = ZenRankManager.Instance.CachedOldRank;
            Debug.Log($"【Rank Debug - Flow】[计算前] 从缓存读取到的真实旧分数: {realOldScore}, 旧排名: {realOldRank}, 准备加上的本局得分: {addZenCount}");
            if (realOldScore == 0 && realOldRank == 0 && myData != null)
            {
                // 真实旧分数 = 服务器最新分数 - 本局加分 (最低不小于0，保护雷达入榜底分)
                realOldScore = Mathf.Max(0, myData.score - addZenCount);
    
                // 如果倒推出来的旧分数是0，说明之前完全没分，名次强制给0以触发飞升动画。
                // 如果有底分，暂时借用最新名次进行兜底。
                realOldRank = (realOldScore == 0) ? 0 : Mathf.Max(1, myData.rank);
    
                Debug.Log($"【Rank Debug - Fix】缓存为空，倒推出真实旧数据 -> 旧分数: {realOldScore}, 旧排名: {realOldRank}");
            }else 
            if (realOldRank <= 0)
            {
                realOldScore = 0; // 旧分数强制修正为0
                realOldRank = 0;  // 之前没上榜，旧名次强制修正为0（让UI显示 "-" 并播放飞升动画）
                Debug.Log("【Rank Debug - Flow】检测到之前未上榜(realOldRank <= 0)，将旧分数和排名强行重置为 0。");
            }
            
            // ==========================================
            // 前端“乐观预测” (解决 Laravel 队列未处理完的问题)
            // ==========================================
            // 不管服务器有没有加分，我们自己先把本局得分加上去！
            int expectedNewScore = realOldScore + addZenCount;
            int optimisticNewRank;
            // 如果服务器下发的分数已经 >= 我们预期的分数，
            // 说明后端队列瞬间处理完了！此时直接使用服务器的真实排名，跳过预测！
            if (myData.score >= expectedNewScore)
            {
                optimisticNewRank = myData.rank;
                expectedNewScore = myData.score;
                Debug.Log($"【Rank Debug - Flow】[命中真实数据] 服务器队列已处理完毕，跳过预测，直接使用最新真实排名:{optimisticNewRank}");
            }
            else
            {
                optimisticNewRank = ZenRankManager.Instance.PredictMyRealRank(realOldRank, expectedNewScore);
                Debug.Log($"【Rank Debug - Flow】[预测结果] 服务器数据未同步，执行预测新排名:{optimisticNewRank}");
            }
            Debug.Log($"【Rank Debug - Flow】传入面板的值 -> 旧分数:{realOldScore}, 新分数:{expectedNewScore}, 新增差值:{expectedNewScore - realOldScore}, 最终应用排名:{optimisticNewRank}");
            // 传入智能抓取的“环境玩家”数据，UI 会自动计算谁在上谁在下！
            // List<ZenRankState> contextPlayers = ZenRankManager.Instance.GetContextPlayersForAnimation(realOldRank, myData.rank);
            List<ZenRankState> contextPlayers = ZenRankManager.Instance.GetContextPlayersForAnimation(realOldRank, optimisticNewRank);
            // ⚠️ 删除了强行把 newRank 置为 1 的假逻辑，没上榜就是 <=0，UI层会显示为 "-"
            UIWindow window = SystemManager.Instance.ShowPanel(PanelType.ZenRankChangePanel);
            if (window != null)
            {
                ZenRankChangePanel rankChangePanel = window.GetComponent<ZenRankChangePanel>();
                string levelCode = GameDataManager.Instance.UserData.Zenlevel;
                string levelName = ZenRankManager.Instance.ZenStates.FirstOrDefault(s => s.Code == levelCode)?.Name ?? "";
          
                rankChangePanel.PlayRankChange(
                    realOldRank, optimisticNewRank,
                    realOldScore, expectedNewScore,
                    levelCode, levelName, ZenRankManager.Instance.RemainingSeconds,
                    contextPlayers // 传入真实环境数据
                );

                // ★ 兜底：面板若因异常/卡死一直不关闭，整个结算流程会永远停在这一步
                //   （线上表现就是"结算界面点不了下一关"）。
                //   正常路径：面板自己的看门狗（30s）会把「继续」按钮恢复可点，玩家点了才关闭；
                //   这里的超时只是最后一道保险，取一个足够长的值，避免玩家正在看名次时被强行关掉。
                const float waitLimitSeconds = 180f;
                float waited = 0f;
                while (SystemManager.Instance.PanelIsShowing(PanelType.ZenRankChangePanel)
                       && waited < waitLimitSeconds)
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }

                if (SystemManager.Instance.PanelIsShowing(PanelType.ZenRankChangePanel))
                {
                    Debug.LogError($"[ZenFlow] 排名变化面板 {waitLimitSeconds}s 仍未关闭 → 强制关闭，继续结算流程");
                    SystemManager.Instance.HidePanel(PanelType.ZenRankChangePanel);
                }

                yield return new WaitForSeconds(FinishFlowTiming.StepGap);
            }

            // 动画播完，同步缓存防止重复播
            ZenRankManager.Instance.CachedOldScore = expectedNewScore;
            ZenRankManager.Instance.CachedOldRank = optimisticNewRank;
            // ZenRankManager.Instance.SyncCachedRank();
            Debug.Log($"【Rank Debug - Cache】动画播放完毕，已将最新预测值存入缓存。当前 Cache 旧分数变更为: {ZenRankManager.Instance.CachedOldScore}");
        }
    }

    public override void Close()
    {
        // 关闭动作一开始就收起横幅（不等关闭动画结束触发 OnDisable）
        AdRuleManager.Instance?.SetBannerSceneVisible(PanelType.ChessFinishView, false);
        base.Close();
        AchievementManager.Instance.DisableFinishAchieveTable();
    }

    protected override void OnDisable()
    {
        // 页面已关闭：解除竞速入口等待（协程已随页面停掉，这里兜底标记避免残留 false）
        _settlementEffectsStageDone = true;
        // 结算页提前关闭（协程被打断，没走到插屏）→ 也要收尾插屏阶段，避免赠礼被永久暂缓
        AdRuleManager.Instance?.EndSettlementInterstitialStage();
        // 兜底：对象被直接 SetActive(false) 等路径也要隐藏横幅
        AdRuleManager.Instance?.SetBannerSceneVisible(PanelType.ChessFinishView, false);
        LimitTimeManager.Instance.OnDailyTimeUpdated -= UpdateTimeDisplay;
        DailyTaskManager.Instance.OnDailyButterflyTaskUI -= UpdateButterflyTime;
        LimitTimeManager.Instance.OnLimitTimeBtnUI -= UpdateSliderProgress;
        FishInfoController.Instance.OnFishTimeUpdated -= _matchFishtable.UpdateFishTime;
        if (ShopManager.shopManager != null)
            ShopManager.shopManager.OnSettlementGiftChanged -= RefreshSettlementGiftButtons;
        ChessStageController.Instance.LimitPuzzleCount = 0;
        //GameDataManager.Instance?.UserData.ClearPuzzleVocabulary();

        // ======================= 停止限时去广告倒计时协程 =======================
        if (_removeAdsCoroutine != null)
        {
            StopCoroutine(_removeAdsCoroutine);
            _removeAdsCoroutine = null;
        }

        // ======================= 停止禅意分滚动音效 =======================
        AudioManager.Instance.StopLoopSoundEffect(_zenRollSfx);
        _zenRollSfx = null;

        // EventDispatcher.instance.TriggerUpdateLayerCoin(false,false,false);
        EventDispatcher.instance.TriggerChangeGoldUI(AppGameSettings.LevelCompleteBonus, false);
        if (_treasureBoxEffect != null)
            _treasureBoxEffect.gameObject.SetActive(false);
        base.OnDisable();
    }
}