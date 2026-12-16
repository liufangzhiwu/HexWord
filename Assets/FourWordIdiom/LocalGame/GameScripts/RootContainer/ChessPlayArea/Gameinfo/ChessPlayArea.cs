using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using FourWordIdiom.LocalGame.GameScripts.Controller;
using Middleware;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

/**
 * 核心与生命周期 (ChessPlayArea.Core.cs)
 * 主文件，负责生命周期与核心引用
 */
public partial class ChessPlayArea : UIWindow
{
    public static ChessPlayArea Instance;
    [SerializeField] private GameObject GameBase;
    [Header("关卡数据")]
    [SerializeField] private GameObject _hardTagObj;      // “困难”标签节点
    [SerializeField] private GameObject _extraHardTagObj; // “极难”标签节点
    [SerializeField] private Text Stagetxt;
    [Tooltip("游戏内专属：蝶蛹圆形进度条")]
    public GameObject pupaObj;             // 进度条的总开关节点
    public Image pupaProgressBar;          // 你的圆形 Fill 进度条 (Image Type = Filled)
    public GameObject _pupaCompleteEffectNode;
    [Header("金币收集点")] 
    [SerializeField] public GameObject ColdTable;
    [SerializeField] private Text coldNumberText;
    [Header("禅意分数展示")]
    [SerializeField] private GameObject zentable;
    [SerializeField] private Text _zenScoreText;        // 总分数展示文本 (图里的 "188")
    [Tooltip("禅意分飞入落点（美术锚点）。留空时运行时自动取 Zentable/floatpoint")]
    [SerializeField] private Transform _zenScoreFlyAnchor; // 飞分落点：分数牌的视觉中心
    [SerializeField] private Image _scoreBorder;        // 分数牌的边框 (用于闪红/闪黄)
    [SerializeField] private GameObject _floatingScoreOriginalPos;          // 记录飘字的初始坐标
    [SerializeField] private GameObject _lotusParticle; // 莲花图标周围的光点粒子节点
    [Header("皮肤按钮")]
    [SerializeField] private Button MyThemeBtn;
    [SerializeField] private GameObject MyThemeRedPoint;
    [Header("时间与控制")]
    [SerializeField] private Button pauseBtn;
    [SerializeField] private Image gameTimeBg;   // 时间的背景图组件
    [SerializeField] private Text _timerText;    // 倒计时文本显示
    [Tooltip("复活时钟抖动后飞入 pauseBtn 的 ShadowMissile 粒子预制体")]
    [SerializeField] private GameObject _reviveMissilePrefab;
    [SerializeField] private GameObject emojiTip; // emoji关卡提示气泡
    [Header("道具按钮")]
    [SerializeField] public Button HitsBtn;      // 提示按钮
    [SerializeField] public Button CompleteBtn;     // 完成按钮
    [SerializeField] private Button PuzzleBtn;   //  关内词语按钮
    [SerializeField] public GameObject butterflyPrefab; // 蝴蝶特效
    [SerializeField] public GameObject butterflyObj;   // 蝴蝶节点
    [Header("词语面板")]
    // 字块矩阵面板
    [SerializeField] public ChessboardGrid chessboardGrid;
    [HideInInspector]public (float row, float col) startLocation = (0, 0);
    // 待填入字块集面板
    [SerializeField] public ChessBowlGrid puzzleTileTable;

    [Header("记忆雷达")] 
    [SerializeField] private GameObject radarRoot;  // 雷达父类
    [SerializeField] private Image radarMaskImage;   // 拖入：移到 CoreStage 上方的雷达隐形 Mask
    [SerializeField] private Image radarVisualImage; // 拖入：放在最底部的发光 point
    [SerializeField] private Text radarScanText;  // 时间文本
    [Header("树叶进度控制")] 
    [SerializeField] private Slider leafSlider;     // 树叶进度条
    [SerializeField] private GameObject leafFlyPoint;  // 叶子飞入点
    [SerializeField] private GameObject leafGold;    // 叶子金币奖励图标
    [SerializeField] private GameObject leafPupa;    //  叶子蝶蛹奖励图标
    [SerializeField] private GameObject leafLotus;    // 叶子莲花奖励
    [SerializeField] private GameObject leafZenReplacement;
    [Header("冰块破冰广告物体")]
    [SerializeField] private Button IceBreakTable;   // 破冰广告点，放在树叶进度的位置, 树叶隐藏,冰块关卡显示
    [SerializeField] private GameObject IceHammerObj;
    [SerializeField] private Text IceBreakText;
    [SerializeField] private GameObject iceFreeObj;
    [SerializeField] private GameObject iceAdsObj;
    [SerializeField] private Slider  iceTimerSlider;
    [Header("Combo 特效")]
    [SerializeField] private GameObject _comboScreenFX; // 拖入你挂在面板下的特效物体
    [Header("飞行特效预制体与对象池")]
    [SerializeField] private GameObject _pupaTrailPrefab;       // 飞向蝶蛹的拖尾粒子
    [SerializeField] private GameObject _zenCorrectTrailPrefab; // 飞向禅意分的黄色拖尾粒子
    [SerializeField] private GameObject _zenWrongTrailPrefab;   // 飞向禅意分的红色拖尾粒子
    [Header("分数 UI 对象池预制体")]
    private GameObject _rollingScorePrefab; // 拖入老虎机滚出的旧分数预制体
    private GameObject _floatingScorePrefab; // 拖入飘字预制体
    [Header("卡关道具提醒 (新增)")]
    private bool _hasTriggeredHintReminderThisLevel = false; // 本关是否已经触发过特效
    private bool _isStuckTimerRunning = false;               // 卡关计时器是否在跑
    private float _stuckTimer = 0f;                          // 卡关计时(秒)
    [Header("金币栏动画控制")]
    private Vector2 _coldTableTargetPos;      // 记录编辑器中的完美坐标（包含X和Y）
    private float _coldTableOffScreenX;       // 动态计算出的屏幕外X坐标
    private bool _isColdTablePosRecorded = false; // 是否已记录
    // 假设这是你从配置表读取的数据，请替换为你实际的配置表读取代码，如 GameDataManager.Instance.Config.PropRemindTime
    private static float PropRemindTime => 15f;
    
    private ObjectPool _pupaTrailPool;
    private ObjectPool _zenCorrectTrailPool;
    private ObjectPool _zenWrongTrailPool;
    private ObjectPool _rollingScorePool;
    private ObjectPool _floatingScorePool;
    // 🌟  改用 Dictionary 存储池子，支持多皮肤多特效
    private Dictionary<int, ObjectPool> _leafPoolDict = new Dictionary<int, ObjectPool>();
    [Header("横幅对象缓存池")]
    // 键为 styleNumber (1~4)，值为对应的横幅实例
    private Dictionary<int, GameObject> _bannerCachePool = new Dictionary<int, GameObject>();
    private GameObject _bannerLiziCache;   // 横幅的飞行粒子缓存
    
    public GameObject lightParticlePrefab; // 飞行的粒子/光效预制体
    private ObjectPool _lightParticlePool; // 青蛙跳和提示光效的对象池
    
    private int _lastZenScore = 0;                      // 记录上次的分数，用来计算差值
    
    #region 计时系统数据
    private float _remainingTime = 300f;            // 剩余时间 (初始 300 秒 = 5 分钟)
    private bool _isWarningTriggered = false;       // 是否已经触发过警告特效
    private bool _internalTimerRunning = false;
    private bool _isTimerRunning // 计时器开关
    {
        get { return _internalTimerRunning; }
        set
        {
            _internalTimerRunning = value;
            // 只要任何逻辑（比如从皮肤、暂停界面返回）将时间启动，就强制视为玩家已交互！
            if (value == true)
            {
                _hasPlayerOperatedThisLevel = true;
            }
        }
    }
    #endregion
    
    private int usetoolCount;     // 所有道具使用
    private int ComboErrorCount;  // 连续错误计数
    private int wordErrorCount;   // 总错误计数
    /// <summary>这三个计数当前归属的关卡号（-1=未归属）。换关必清，同关续局保留。</summary>
    private int _levelStatStageId = -1;

    /// <summary>
    /// 清零本关运行时统计（答错 / 道具）。
    /// 调用点：进关时（SetupGameData）与关卡装载时（ChessStageController.SetStageData）。
    ///
    /// ★ 修复记录（2026-12-01）：这三个计数原先嵌在「飞蝴蝶道具」的
    ///   <c>if (IsFirstEnterStage && useButterflyCount &gt; 0)</c> 里，导致蝴蝶为 0（GM 重置后必为 0）
    ///   或非终生首进时整段跳过，**上一关的答错数被算到本关头上**。
    ///   实测：第 3 关错 1 次 → GM 重置进第 1 关完美通关，门槛日志仍是「错误=1」。
    ///
    /// 语义：<paramref name="force"/>=true 表示新开一局（重开 / 换关 / 清档重来），必清；
    /// 否则只在关卡号变化时清零（同一关续局保留已累计的错误数，避免"退出再进就洗白失误"）。
    /// 计数只存在内存，杀进程仍会丢。
    /// </summary>
    public void ResetLevelStatCounters(int stageId, bool force)
    {
        if (!force && stageId == _levelStatStageId) return;

        ComboErrorCount = 0;
        wordErrorCount = 0;
        usetoolCount = 0;
        _levelStatStageId = stageId;

        // ★ 换关 / 重开：清道具折扣的计时与未消费折扣态（当日次数保留）
        ResetPropDiscountState();
    }

    // 蝴蝶道具设置
    List<GameObject> EffectButterFlays = new List<GameObject>();
    List<ChessView> butterChess = new List<ChessView>();
    private int useButterflyCount;
    private bool firstenter;

    private GameObject _bottomLine;
    #region 数据相关
    private float _currentWordActiveSeconds = 0f;
    /// <summary>
    /// 单个词语消除使用时长
    /// </summary>
    private float wordUserSeconds;
    private HashSet<string> UsedPuzzles = new HashSet<string>(); //找出的词组
    
    
    #endregion
    // 当前关卡配置数据
    public ChessStageInfo CurrStageInfo
    {
        get => ChessStageController.Instance.CurrStageInfo;
    }
    private ChessStageProgressData CurrStageData
    {
        get => ChessStageController.Instance.CurrStageData;
    }

    [HideInInspector]
    [Tooltip("当前使用的教学工具对象")]
    private GameObject activeObject; // 当前操作对象
    private string sourceName;   // 操作来源名称
    private bool IsClickAuto;    // 是否在教学关点击的自动完成
    [HideInInspector] public Vector3? ScoreFlyPos = null; // 🌟 接收指定的起飞坐标
    // 用于接收刚完成的词组计算出的 IQ 弹窗完美展示坐标
    [HideInInspector] public Vector3? CurrentIQTargetPos = null;
    #region 生命周期
    protected override void Awake()
    {
        base.Awake();
        Instance = this;
    }

    protected override void InitializeUIComponents()
    {
        HitsBtn.AddVibraClickAction(UseTips, "");
        CompleteBtn.AddVibraClickAction(() => UseComplete(), "");
        PuzzleBtn.AddClickAction(ClickLevelPuzzle);
        MyThemeBtn.AddVibraClickAction(OnClickMyThemeBtn);
        pauseBtn.AddClickAction(OnPauseClicked);
        _pupaIcon = pupaObj.GetComponent<Image>();
        BoardInitialize();
    }
    /// <summary>
    /// 棋盘初始化 (终极安全版)
    /// </summary>
    private void BoardInitialize()
    {
        // ==========================================
        // 1. 蝶蛹特效加载与池化
        // ==========================================
        if (_pupaTrailPrefab == null)
        {
            _pupaTrailPrefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("useritems", "GreenTrailEffect");
        }
        if (_pupaTrailPrefab != null) 
        {
            _pupaTrailPool = new ObjectPool(_pupaTrailPrefab, ObjectPool.CreatePoolContainer(transform,"pupaTrailPool"), 3, PoolBehaviour.GameObject);
        }
        else 
        {
            Debug.LogError("🚨 AB包加载失败：在 useritems 中找不到 GreenTrailEffect！");
        }

        // ==========================================
        // 2. 正确加分特效加载与池化
        // ==========================================
        if (_zenCorrectTrailPrefab == null)
        {
            _zenCorrectTrailPrefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("useritems", "huaEffect");
        }
        if (_zenCorrectTrailPrefab != null)
        {
            _zenCorrectTrailPool = new ObjectPool(_zenCorrectTrailPrefab, ObjectPool.CreatePoolContainer(transform,"zenCorrectTrailPool"), 3, PoolBehaviour.GameObject);
        }
        else 
        {
            Debug.LogError("🚨 AB包加载失败：在 useritems 中找不到 huaEffect！");
        }

        // ==========================================
        // 3. 错误扣分特效加载与池化
        // ==========================================
        if (_zenWrongTrailPrefab == null)
        {
            // 如果你有单独的红色特效，替换名字；没有的话可以复用，或者留空
            _zenWrongTrailPrefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("useritems", "huaEffect"); 
        }
        if (_zenWrongTrailPrefab != null)
        {
            _zenWrongTrailPool = new ObjectPool(_zenWrongTrailPrefab, ObjectPool.CreatePoolContainer(transform,"zenWrongTrailPool"), 3, PoolBehaviour.GameObject);
        }
        else 
        {
            Debug.LogError("🚨 AB包加载失败：错误特效为空！");
        }
        // ==========================================
        // 4. 分数动画对象池初始化
        // ==========================================
        if (_rollingScorePrefab == null)
        {
            _rollingScorePrefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("commonitem", "RollingScore"); 
        }
        if (_rollingScorePrefab != null) 
        {
            _rollingScorePool = new ObjectPool(_rollingScorePrefab, ObjectPool.CreatePoolContainer(transform, "RollingScorePool"), 3, PoolBehaviour.GameObject);
        }
        if (_floatingScorePrefab == null)
        {
            _floatingScorePrefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("commonitem", "FloatingScore"); 
        }
        if (_floatingScorePrefab != null) 
        {
            _floatingScorePool = new ObjectPool(_floatingScorePrefab, ObjectPool.CreatePoolContainer(transform, "FloatingScorePool"), 3, PoolBehaviour.GameObject);
        }

        InitAllLeafPools();
        chessboardGrid.Initialize(this);
        puzzleTileTable.Initialize(this);
    }
    
    protected void Start()
    {
        lightParticlePrefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("useritems", "ShowTipTuowei");
        _lightParticlePool = new ObjectPool(lightParticlePrefab, ObjectPool.CreatePoolContainer(transform, "LightParticlePool"), 4, PoolBehaviour.GameObject);
        // 只给「道具说明」角标设文案；HexWord 预制体没有这个节点，不能用末位子节点兜底
        // （末位是「免费」角标 Free，误设会把第 2 关的「免费」文案冲掉）
        Transform hitsTipNode = GetHitsTipNode();
        if (hitsTipNode != null)
        {
            Text tipText = hitsTipNode.GetComponentInChildren<Text>(true);
            if (tipText != null)
                tipText.text = MultilingualManager.Instance.GetString("ItemDes01", "pingzi");
        }
    }
    
    // 初始化所有池子（在 BoardInitialize 或 Start 中调用）
    private void InitAllLeafPools()
    {
        for (int i = 1; i <= 4; i++)
        {
            // 假设预制体名字分别是 LeafPrefab_1, LeafPrefab_2...
            GameObject prefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("useritems", $"UIEffect_shuye0{i}");
            _leafPoolDict[i] = new ObjectPool(prefab, ObjectPool.CreatePoolContainer(transform, $"LeafPool_{i}"), 4, PoolBehaviour.GameObject);
        }
    }
    
    protected override void OnEnable()
    {
        base.OnEnable();
        PrepareForAnimation();
        UpdateUI();
        _isGoldSettled = false;
        _visualEarnedGold = 0; // 重新开局，视觉缓存归零
        _nextCoinArriveTime = 0f;
        _remainingTime = CurrStageData.RemainingTime;
        GameCoreManager.Instance.PanelState = PanelState.GamePingPanel;
       
        EventDispatcher.instance.OnCheckShowChessTutorial += CheckShowChessTutorialEvent;
        EventDispatcher.instance.OnAutoPassLevel += AutoPassLevel;
        // 👇 新增：监听分数变化事件，并初始化当前分数
        EventDispatcher.instance.OnChessScoreChanged += OnChessScoreChanged;
        EventDispatcher.instance.OnChangeGoldUI += InitToolUI;

        // ★ 奖励飞入落点：本界面上的提示 / 自动完成按钮
        //   （非商店场景弹的奖励面板靠注册表找到落点，否则奖励只能凭空到账）
        RegisterAwardFlyTargets();
        ThemeManager.Instance.OnSkinRedPointChanged += OnRedPointChanged;
        EventDispatcher.instance.OnHighlightHeaderUI += HighlightPupaUI;
        EventDispatcher.instance.OnEmojiStateChanged += RefreshAllEmojiDisplay;
        
        _lastZenScore = ChessStageController.Instance.CurrentTotalScore;
        _zenScoreText.text = _lastZenScore.ToString();
        
        StartCoroutine(SetupGameData());
        AudioManager.Instance.PlaySoundEffect("EnterLevel");
        
        ToolInfo toolInfo = GameDataManager.Instance.UserData.toolInfo[103];
        if (GameDataManager.Instance.UserData.butterflyTaskIsOpen)
        {
            useButterflyCount = AppGameSettings.MaxButterfliesPerLevel;
        }
        else
        {
            // bug76：每关开局最多 1 只（MaxButterfliesPerLevel），背包不足时按实际数量
            useButterflyCount = Mathf.Min(toolInfo != null ? toolInfo.count : 0, AppGameSettings.MaxButterfliesPerLevel);
        }
        butterChess.Clear();
        UpdateTimerUI();
        ClearAndResetLeafSliderComponents();
        GameCoreManager.Instance.SetBackgroundImage(new Color(1,1,1,0.75f));
        ThemeManager.Instance.CheckAndUpdateSkinRedPoint();

        // ★ 开局兜底再复位一次鼓励横幅：覆盖"没走 OnDisable 就换关"（直接重开/切关）的路径，
        //   否则上一关残留的鼓掌 + 底板会在新关卡第一帧就亮出来。
        ResetPraiseEffects("进入关卡");
    }
    #endregion
   
    #region UI操作
    /// <summary>
    /// 更新游戏区域的UI
    /// </summary>
    private void UpdateUI()
    {
        if (SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView))
        {
            SystemManager.Instance.HidePanel(PanelType.ChessFinishView);
        }
        // 1. 设置关卡文字
        Stagetxt.text = MultilingualManager.Instance.GetString("Level")+ " " + CurrStageInfo.StageNumber;
        _lastZenScore = ChessStageController.Instance.CurrentTotalScore;
        _zenScoreText.text = _lastZenScore.ToString();
        IceBreakText.text = MultilingualManager.Instance.GetString("IceBreak","pingzi");
        iceFreeObj.GetComponentInChildren<Text>().text = MultilingualManager.Instance.GetString("Free","pingzi");
     
        // ==========================================
        // 只隐藏「道具说明」角标，不能按末位子节点取——末位是「免费」角标（Free）
        Transform hitsTip = GetHitsTipNode();
        if (hitsTip != null) hitsTip.gameObject.SetActive(false);
        HitsBtn.gameObject.SetActive(CurrStageData.StageId >= 2);
        CompleteBtn.gameObject.SetActive(CurrStageData.StageId >= RocketButtonUnlockStageId);
        
        pauseBtn.gameObject.SetActive(ChessStageController.Instance.CurrentStage>1);
        if (emojiTip != null) emojiTip.SetActive(false);
        
        // 刷新蝶蛹进度
        bool showPupaProgress = ButterfliesManager.Instance.CanShowPupaProgressBarThisLevel(ChessStageController.Instance.OptimalTotalScore);
        pupaObj.SetActive(showPupaProgress);
        UpdatePupaProgress(ChessStageController.Instance.CurrentTotalScore, true);
        OnRedPointChanged(ThemeManager.Instance.IsSkinRedPointActive);
        InitToolUI();
        
        bool isGoldLevel = ChessStageController.Instance.CheckGoldMechanic(ChessStageController.Instance.CurrentStage, out _, out _);
        if (isGoldLevel && ColdTable != null)
        {
            ColdTable.SetActive(true);
            Canvas cans = ColdTable.GetComponent<Canvas>();
            if (cans != null) cans.sortingLayerName = UIPanelLayer.BasePanel;
            if (coldNumberText != null)
                coldNumberText.text = GameDataManager.Instance.UserData.Gold.ToString();
            
        }
        else if (ColdTable != null)
        {
            ColdTable.SetActive(false);
        }
        
        bool isLegacyOpened = ThemeManager.Instance.IsOpen();
        
        bool isShow = GameDataManager.Instance.UserData.CurrentChessStage >= AppGameSettings.UnlockRequirements.ThemeOpenLevel || isLegacyOpened;
        MyThemeBtn.gameObject.SetActive(isShow);
    }

    #endregion

    
    
    /// <summary>
    /// 打开关内词语本
    /// </summary>
    private void ClickLevelPuzzle()
    {
        ChessStageController.Instance.IsEnterVocabulary = true;
        SystemManager.Instance.ShowPanel(PanelType.LevelWordScreen);
    }
    
    /// <summary>
    /// 获取当前成语
    /// </summary>
    private string GetCurrentSelectedPhrase()
    {
        if (chessboardGrid.selecteTile == null) return "";

        // 获取当前格子所属的第一个词组（通常提示或自动完成针对的就是当前高亮的这组）
        var phraseGroup = chessboardGrid.GetCurrentSelectGroup2(); 
        if (phraseGroup == null || phraseGroup.Count == 0) return "";

        // 拼接成语
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        foreach (var view in phraseGroup)
        {
            sb.Append(view.Answer); // 注意：这里要用 Answer (正确答案)
        }
        return sb.ToString();
    }

    /// <summary>
    /// 蝴蝶字自动完成并给金币
    /// </summary>
    /// <param name="word"></param>
    public void ButterWordAddIcon(ChessView  word)
    {
       ChessView view = butterChess.Find(ch=>ch == word);
       if (view == null) return;
       butterChess.Remove(view);
        CustomFlyInManager.Instance.FlyInGold(view.transform,() =>
        {
            //coinObject.transform.DOLocalMoveY(0,0);
            GameDataManager.Instance.UserData.Gold += 1;
            EventDispatcher.instance.TriggerChangeGoldUI(1, true);
        },1);
    }
    protected override  void OnDisable()
    {
        SettleStageGoldData("金币词获得");
        chessboardGrid.Clear();
        puzzleTileTable.Clear();
        // ★ 面板失活会掐断协程，演出中途退关时 RunToolFlow 的收尾跑不到，这里复位重入锁
        _toolFlowRunning = false;
        _cachedTutorialStageNumber = -1;
        _cachedHitsTutorial = false;
        _cachedCompleteTutorial = false;
        
        EventDispatcher.instance.OnChangeGoldUI -= InitToolUI;

        // ★ 反注册奖励飞入落点，避免界面关掉后奖励还往隐藏按钮上飞
        UnregisterAwardFlyTargets();
        EventDispatcher.instance.OnCheckShowChessTutorial -= CheckShowChessTutorialEvent;
        EventDispatcher.instance.OnAutoPassLevel -= AutoPassLevel;
        EventDispatcher.instance.OnChessScoreChanged -= OnChessScoreChanged;
        ThemeManager.Instance.OnSkinRedPointChanged -= OnRedPointChanged;
        EventDispatcher.instance.OnHighlightHeaderUI -= HighlightPupaUI;
        EventDispatcher.instance.OnEmojiStateChanged -= RefreshAllEmojiDisplay;
        
        if (EffectButterFlays.Count > 0)
        {
            foreach (GameObject effect in EffectButterFlays)
            {
                if (effect != null) Destroy(effect);
            }
        }
        EffectButterFlays.Clear();
        butterflyObj.GetComponent<RectTransform>().DOAnchorPosX(-200, 0f);
        foreach (var banner in _bannerCachePool.Values)
        {
            if (banner != null) banner.SetActive(false);
        }
        if (_bannerLiziCache != null) _bannerLiziCache.SetActive(false); // 安全卸载粒子
        // ★ 局内鼓励横幅（鼓掌 UIEffect_shoushi01_x + 底板 UIEffect_shoushi02_x）
        //   协程随面板失活被掐断，finally 不会执行，池实例会停在 activeSelf=true，
        //   下次进关卡就"复活"成上次那条横幅。这里显式复位。
        ResetPraiseEffects("退出关卡");
        // CanvasScaler scaler = FindObjectOfType<Canvas>().GetComponent<CanvasScaler>();
        // scaler.screenMatchMode     = CanvasScaler.ScreenMatchMode.Expand;
        _isTimerRunning = false; // 隐藏界面时停止计时
        // ★ 收掉复活转场残留：停协程、销毁飞入中的时钟、复位倒计时溶解补间
        StopReviveTimerTransition(true);
        ResetTimerDissolveVisual();

        // ★ 时间到演出（红屏 + 「时间到！」横幅）是运行期拼出来的子节点，
        //   面板失活会把协程掐断、演出后半段（淡出 + Destroy）永远不执行，
        //   节点又挂在本面板下 → 退出关卡再进来横幅还顶在最上层。
        //   这里显式收掉，避免残留在下一局。
        DestroyTimeUpBanner();
        ResetTimeUpRedScreen();

        if (_remainingTime <= 0f)
        {
            ChessStageController.Instance.ClearCurrentLevelSave();
        }
        _timerText?.transform.DOKill(); // 清理警告动画
        if (_comboScreenFX != null) _comboScreenFX.SetActive(false);
        _zenScoreText.DOKill(true);
        _zenScoreText.rectTransform.DOKill(true);
        _zenScoreText.transform.localScale = Vector3.one;
        _scoreBorder.gameObject.SetActive(false);
        if(_radarTween != null) StopRadarScan();
        
        ClearAndResetLeafSliderComponents();
        GameCoreManager.Instance.SetBackgroundImage(Color.white);
        HideEmojiTip();
        InterruptCurrentPraiseUI();
        foreach (var kvp in _praiseCachePool)
        {
            if (kvp.Value != null) kvp.Value.SetActive(false);
        }
        // ★ 面板失活会掐断协程/补间：清空飞行计数，避免下一关结算前等待到残留计数
        _pupaFlyInFlightCount = 0;
        CurrentIQTargetPos = null;
        base.OnDisable();
    }
 
    /// <summary>
    /// 卡关后延迟2秒播放道具提醒动画
    /// </summary>
    private IEnumerator PlayHintReminderEffectDelay()
    {
        // 1. 等待 2 秒钟
        yield return new WaitForSeconds(2f);

        // 2. 确认游戏还没结束，且提示按钮在界面上是开启状态
        if (HitsBtn != null && HitsBtn.gameObject.activeInHierarchy && !chessboardGrid.GameOver)
        {
            // 方案A：使用 DOTween 做一个强烈的视觉提示 (如：Q弹呼吸放大)
            HitsBtn.transform.DOKill(true); // 杀掉旧动画防止冲突
            HitsBtn.transform.DOScale(1.2f, 0.25f)
                .SetLoops(6, LoopType.Yoyo)
                .SetEase(Ease.OutQuad)
                .OnComplete(() => HitsBtn.transform.localScale = Vector3.one);

            // 方案B：如果你有专门的流光/高亮特效预制体，可以直接在这里实例化
            // GameObject hintFx = Instantiate(HintReminderPrefab, HitsBtn.transform);
            
            // 建议配合一个轻微的“叮”音效吸引注意力
            // AudioManager.Instance.PlaySoundEffect("HintShowEffect");
        }
    }
    
    // 自动完成的字
    public void AddCompleteCount(ChessView  word)
    {
        if (CurrStageInfo.StageNumber == 5 && IsClickAuto)
            return;
        
        // ButterWordAddIcon(word);
        ChessStageController.Instance.UseCompleteCount++;
    }

    // 自动跑关
    public void AutoPassLevel()
    {
#if Unity_ShowLog || UNITY_EDITOR
        if (GameCoreManager.Instance.IsTrueAuto)
        {
            // 实现业务
            StartCoroutine(HandleCoroutine());
        }
#endif
    }

    private IEnumerator HandleCoroutine()
    {
        yield return new WaitForSeconds(0.2f);
        if (!string.IsNullOrEmpty(chessboardGrid.selecteTile.Answer))
        {
            BowlView bowl = puzzleTileTable.GridList.FirstOrDefault(v => 
                v.letter == chessboardGrid.selecteTile.Answer &&
                v.bowl.status == 0);
            if(bowl!=null)
                puzzleTileTable.OnPuzzleSelected(bowl);
        }
        yield return null;
    }
    /// <summary>
    /// 暂停/恢复 切换
    /// </summary>
    private void PauseGame()
    {
        _isTimerRunning = !_isTimerRunning;
    }
    
    /// <summary>
    /// 供【暂停弹窗】调用：玩家点击了“继续游戏”
    /// </summary>
    public void ResumeGame()
    {
        _isTimerRunning = true; // 恢复时间流逝
    }
    /// <summary>
    /// 从皮肤、词典等半透明覆盖层返回时调用
    /// </summary>
    public void RestoreFromSubPanel()
    {
        // 1. 视觉恢复：把游戏面板重新显示出来
        CanvasGroup cg = GetComponent<CanvasGroup>();
        if (cg != null)
        {
            cg.alpha = 1;
            cg.blocksRaycasts = true;
        }
        
        // 2. 唤醒时间（借助之前的拦截器，自动点亮操作标记）
        _isTimerRunning = true; 
    }
    /// <summary>
    /// 时间耗尽：先播「红色呼吸 + 闹钟 + 时间到横幅」，再弹失败/复活界面
    /// </summary>
    private void HandleTimeOut()
    {
        _isTimerRunning = false; // 停住时间
        CurrStageData.RemainingTime = 0f;
        CurrStageData.SaveToFile();

        // 屏蔽屏幕操作
        EventDispatcher.instance.TriggerChangeTopRaycast(false);

        // ★ 时间到演出期间（约 2.5s，直到失败界面弹出）必须彻底封住拼字操作：
        //   TriggerChangeTopRaycast 只关了顶栏（HeaderSection）的 blocksRaycasts，
        //   棋盘拖字、下方字盘、道具按钮都还能点。所以这里补两刀：
        //   ① 打开棋盘输入锁 —— ChessView.OnPointerDown / ChessBowlGrid.OnPuzzleSelected /
        //      UseTips / UseComplete 都读这个标记，挡掉数据层的落子；
        //   ② 盖一层全屏透明拦截层 —— 连暂停、皮肤、词库、破冰广告这些不读锁的按钮一起挡掉。
        if (chessboardGrid != null) chessboardGrid.IsBlockInput = true;
        ShowTimeUpInputBlocker();

        StartCoroutine(CoHandleTimeOut());
    }

    private IEnumerator CoHandleTimeOut()
    {
        // 时间到演出：数字呼吸 + 红屏呼吸各 1s + 闹钟音效，横幅立刻出现；
        // 约 2.5s 后弹失败界面 —— 横幅到这里就结束，不再让它自己飘完 5s。
        yield return StartCoroutine(PlayTimeUpSequence());

        // ★ 失败界面出现的同一帧收掉「时间到！」横幅：
        //   横幅挂在 TopPanel 层、且是 ChessPlayArea 的运行期子节点，
        //   留着会一直飘在失败界面外的空档里；玩家这时快速退关再进来，
        //   面板失活会掐断协程，横幅就永远留在层级里（本 bug 的根因）。
        DestroyTimeUpBanner();

        SystemManager.Instance.ShowPanel(PanelType.FailGameScreen);
    }
    
    /// <summary>
    /// 给指定区域拍个快照
    /// </summary>
    /// <param name="targetRect">想要截取的区域（通常是包含背景和棋盘的父节点）</param>
    /// <param name="onCaptured">截取完成后的回调，返回生成的 Sprite</param>
    private IEnumerator CaptureBoardSnapshot(RectTransform targetRect, Action<Sprite> onCaptured)
    {
        // 1. 临时隐藏你不想出现在快照里的东西（比如底部的字盘、按钮等）
        // puzzleTileTable.gameObject.SetActive(false);
        // HitsBtn.gameObject.SetActive(false);
        // CompleteBtn.gameObject.SetActive(false);
        // 如果有顶部的分数栏，也可以在这里 SetActive(false)

        // 2. 🌟 关键：必须等到这一帧所有的 UI 都渲染完毕，才能开始截图
        yield return new WaitForEndOfFrame();

        // 3. 计算想要截图的区域在屏幕上的坐标和大小
        Vector3[] corners = new Vector3[4];
        targetRect.GetWorldCorners(corners);
        
        // 判断 Canvas 的渲染模式
        Canvas canvas = targetRect.GetComponentInParent<Canvas>();
        Camera cam = (canvas.renderMode == RenderMode.ScreenSpaceOverlay) ? null : canvas.worldCamera;
        
        Vector2 bottomLeft = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
        Vector2 topRight = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);

        int width = Mathf.FloorToInt(topRight.x - bottomLeft.x);
        int height = Mathf.FloorToInt(topRight.y - bottomLeft.y);
        Rect rect = new Rect(bottomLeft.x, bottomLeft.y, width, height);

        // 4. 读取屏幕像素并生成贴图
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        tex.ReadPixels(rect, 0, 0);
        tex.Apply();

        // 5. 将 Texture2D 转换为 Sprite
        Sprite snapshotSprite = Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f));

        // 6. 恢复刚才隐藏的 UI
        // puzzleTileTable.gameObject.SetActive(true);
        // HitsBtn.gameObject.SetActive(true);
        // CompleteBtn.gameObject.SetActive(true);

        // 7. 返回结果
        onCaptured?.Invoke(snapshotSprite);
    }
    
    /// <summary>
    /// 开关切换后，重绘当前棋盘与待填字盘中的 Emoji / 文字
    /// </summary>
    private void RefreshAllEmojiDisplay(bool isEmojiOn)
    {
        // 1. 刷新棋盘所有存活格子
        if (chessboardGrid != null && chessboardGrid.GridList != null)
        {
            foreach (var tile in chessboardGrid.GridList.Values)
            {
                if (tile != null)
                {
                    tile.UpdateTile();
                }
            }
        }

        // 2. 刷新下方所有待填字块
        if (puzzleTileTable != null && puzzleTileTable.GridList != null)
        {
            foreach (var bowl in puzzleTileTable.GridList)
            {
                if (bowl != null && bowl.bowl != null)
                {
                    bowl.RefreshContentDisplay();
                }
            }
        }
    }
    
}
