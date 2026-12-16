using System;
using System.Collections;
using System.Collections.Generic;
using FourWordIdiom.LocalGame.GameScripts.Controller;
using Middleware;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class FailGameScreen : UIWindow, IPointerDownHandler, IPointerUpHandler
{
    [Header("面板节点")]
    [SerializeField] private GameObject failPanel;
    [SerializeField] private GameObject continuePanel;

    [Header("主失败界面按钮")]
    [SerializeField] private Button adsAddTimeBtn;
    [SerializeField] private Button exitBtn;
    [SerializeField] private Button goldAddTimeBtn;
    [SerializeField] private Text reviveAdsText;
    [SerializeField] private GameObject adsIcon;
    [SerializeField] private Text timeText;    // 上局时间

    [Header("内购礼包推荐位（复活礼包）")]
    [SerializeField] private ScrollRect scrollRect;
    [SerializeField] private Transform pointTransform;
    /// <summary>页面按钮模板（只用 [0] 实例化）</summary>
    [SerializeField] private List<Button> pointBtns;
    /// <summary>
    /// 复活礼包位：场景里挂一个 GiftTable 实例。
    /// 审核关或候选≤1：直接使用该实例显示单礼包；
    /// 审核开且候选>1：作为 content 下第一个礼包容器，其余动态实例化。
    /// </summary>
    [SerializeField] private GiftTable giftTable;

    [SerializeField] private Text addSecondText; // 复活增加秒数
    [SerializeField] private GameObject freeGetButterToolTable; // 免费赠送一个蝴蝶道具
    [SerializeField] private GameObject adsCanUseTable; // 广告可以用次数
    [SerializeField] private Text adsUseCountText;      // 广告剩余可用次数/总可用次数

    [Header("二次确认界面按钮")]
    [SerializeField] private Text conTitleText;
    [SerializeField] private Text conTipText;
    [SerializeField] private Button realExitBtn;
    [SerializeField] private Button adsAddTimeBtn2;
    [SerializeField] private Button goldAddTimeBtn2;
    [Tooltip("二次确认页看广告复活按钮的文本（留空则运行时自动取 AdsAddTimeBtn2 下的 Text）")]
    [SerializeField] private Text reviveAdsText2;
    [Tooltip("二次确认页看广告复活按钮的广告图标（留空则运行时自动取 AdsAddTimeBtn2 下的 AdsIcon）")]
    [SerializeField] private GameObject adsIcon2;
    [SerializeField] private GameObject freeGetButterToolTable2; // 免费赠送一个蝴蝶道具
    [SerializeField] private GameObject confirmPupaIcon;
    
    [SerializeField] private GameObject adsCanUseTable2; // 广告可以用次数
    [SerializeField] private Text adsUseCountText2;      // 广告剩余可用次数/总可用次数

    [Header("金币复活按钮（持有复活道具时切换为道具复活）")]
    [Tooltip("复活道具图标在 UI_Universal 图集里的名字")]
    [SerializeField] private string reviveToolIconName = "clock";
    [Tooltip("主失败页金币按钮的图标（留空则运行时自动取 GoldAddTimeBtn 下的 Icon）")]
    [SerializeField] private Image goldReviveIcon;
    [Tooltip("主失败页金币按钮的数量文本（留空则运行时自动取 GoldAddTimeBtn 下的 Text）")]
    [SerializeField] private Text goldReviveCountText;
    [Tooltip("二次确认页金币按钮的图标（留空则运行时自动取 GoldAddTimeBtn2 下的 Icon）")]
    [SerializeField] private Image goldReviveIcon2;
    [Tooltip("二次确认页金币按钮的数量文本（留空则运行时自动取 GoldAddTimeBtn2 下的 Text）")]
    [SerializeField] private Text goldReviveCountText2;

    [Header("复活时钟飞入动效（复活后飞入暂停按钮）")]
    [Tooltip("复活后实例化的时钟模板（FailGameScreen/UIBase/Content/clock）")]
    [SerializeField] private GameObject reviveClockTemplate;
    [Tooltip("时钟实例化后挂的材质（Eff_Menu_Text）")]
    [SerializeField] private Material reviveClockMaterial;

    /// <summary>复活道具在 UserData.toolInfo 里的 id（见 UserData.GetToolIdByType）</summary>
    private const int ReviveToolId = 105;
    /// <summary>金币复活的价格（金币）</summary>
    private const int ReviveGoldCost = 100;
    /// <summary>蝴蝶道具在 UserData.toolInfo 里的 id（见 UserData.GetToolIdByType）</summary>
    private const int ButterflyToolId = 103;

    /// <summary>首次免费复活时广告按钮上显示的文案</summary>
    private const string FreeReviveText = "免费复活";
    /// <summary>免费复活用完后广告按钮恢复的文案</summary>
    private const string PaidReviveText = "复活";

    // 主失败页金币按钮的默认表现（金币图标 + 价格文本）
    private Sprite _goldButtonDefaultIcon;
    private string _goldButtonDefaultText;
    private bool _goldButtonDefaultCached;

    // 二次确认页金币按钮的默认表现
    private Sprite _goldButton2DefaultIcon;
    private string _goldButton2DefaultText;
    private bool _goldButton2DefaultCached;

    /// <summary>复活道具图标（首次用时从图集取一次，之后复用）</summary>
    private Sprite _reviveToolIconSprite;
    /// <summary>复活道具图标取过一次但失败，避免重复请求 / 重复报错</summary>
    private bool _reviveToolIconLoadFailed;
    /// <summary>上一次刷新时玩家的复活道具数量（-1 表示尚未刷新，用于「数量变化才刷新」）</summary>
    private int _lastReviveToolCount = -1;

    [Header("翻页设置（审核多礼包模式）")]
    public float snapDuration = 0.2f;
    [Range(0f, 1f)] public float snapSmoothness = 0.6f;
    public float stopVelocityThreshold = 50f;

    [Header("长按空白处查看棋盘")]
    [Tooltip("按住多久触发隐藏（秒）")]
    [SerializeField] private float longPressDelay = 0.25f;
    [Tooltip("按下后移动超过这个像素就当作滑动，不再触发隐藏")]
    [SerializeField] private float longPressMoveTolerance = 30f;
    [Tooltip("关闭后长按空白处不再隐藏弹窗")]
    [SerializeField] private bool enableLongPressHide = true;

    private CanvasGroup _canvasGroup;
    /// <summary>空白处按下的时刻（unscaledTime），&lt;0 表示当前没有按住</summary>
    private float _pressStartTime = -1f;
    /// <summary>按下时的屏幕坐标，用来区分「长按」和「滑动」</summary>
    private Vector2 _pressStartPos;
    private bool _isPressing;
    private bool _isHiddenByLongPress = false;
    /// <summary>全屏透明接收层：保证「空白处」一定有射线目标，按下事件能冒泡到本窗口</summary>
    private GameObject _longPressCatcher;

    // ======================= 审核多礼包状态 =======================

    private bool _auditMultiMode = false;
    private readonly List<GiftTable> _giftTableInstances = new List<GiftTable>();
    private readonly List<Button> _runtimePointBtns = new List<Button>();

    private float[] _pagePositions;
    private float _targetPosition;
    private bool _isSnapping;
    private bool _wasDragging;
    private int _pageCount;
    private float _pageWidth = 1104f;
    private float _snapStartPos;
    private float _snapTimer;
    private float _dragStartPosition;
    private bool _isDragStartRecorded = false;
    private int _currentPageIndex;

    /// <summary>[Shop] 标签日志</summary>
    private void LogFailGame(string message)
    {
        Debug.Log($"[Shop][FailGameScreen] {message}");
    }

    // ======================= 生命周期 =======================

    /// <summary>
    /// Awake 阶段就把长按所需的组件准备好。
    /// 说明：原来 _canvasGroup 是在 Start() 里才取的，一旦 Start 里前面任何一行
    /// （按钮绑定 / 多语言文本）抛异常，_canvasGroup 就会一直是 null，
    /// 长按协程里 `_canvasGroup.alpha = 0f` 直接 NRE 中断 —— 表现就是「长按没反应」。
    /// </summary>
    protected override void InitializeUIComponents()
    {
        base.InitializeUIComponents();
        EnsureLongPressSupport();
    }

    /// <summary>
    /// 准备长按隐藏所需的组件：CanvasGroup（控制整体透明度）+ 全屏透明接收层。
    /// 可重复调用，不会产生重复节点。
    /// </summary>
    private void EnsureLongPressSupport()
    {
        if (_canvasGroup == null)
        {
            _canvasGroup = GetComponent<CanvasGroup>();
            if (_canvasGroup == null) _canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }

        // 只有一种可能拿不到：物体正在被销毁
        if (_canvasGroup != null)
        {
            _canvasGroup.alpha = 1f;
            _canvasGroup.interactable = true;
            _canvasGroup.blocksRaycasts = true; // 隐藏时仍拦截点击，避免误触棋盘
        }

        EnsureLongPressCatcher();
    }

    /// <summary>
    /// 建一个全屏透明的接收层放在最底层（不遮挡、不抢任何已有元素的点击）。
    /// 空白处按下时即使场景里的 Background 关掉了 RaycastTarget，
    /// 也能命中它并冒泡到本窗口的 OnPointerDown。
    /// </summary>
    private void EnsureLongPressCatcher()
    {
        if (_longPressCatcher != null) return;

        _longPressCatcher = new GameObject("LongPressCatcher", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _longPressCatcher.layer = gameObject.layer;

        RectTransform rt = (RectTransform)_longPressCatcher.transform;
        rt.SetParent(transform, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.localScale = Vector3.one;
        rt.SetAsFirstSibling(); // 放到所有内容后面

        Image img = _longPressCatcher.GetComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0f); // 完全透明，但 raycastTarget 仍然生效
        img.raycastTarget = true;
        img.raycastPadding = Vector4.zero;
    }

    private void Start()
    {
        adsAddTimeBtn.AddClickAction(OnReviveClicked);
        goldAddTimeBtn.AddClickAction(OnGoldReviveClicked);
        goldAddTimeBtn2.AddClickAction(OnGoldReviveClicked);
        exitBtn.AddClickAction(() => SwitchPanel(false));
        adsAddTimeBtn2.AddClickAction(OnReviveClicked);
        realExitBtn.AddClickAction(OnRealExitClicked);

        conTitleText.text = MultilingualManager.Instance.GetString("AreYouSure");
        conTipText.text = MultilingualManager.Instance.GetString("YouWillLose");

        // ★ 注意：realExitBtn 挂的是确认页右上角的 CloseBtn（纯图标，没有 Text 子节点）。
        // 原来这里直接 GetComponentInChildren<Text>().text 会抛 NullReferenceException，
        // 导致 Start 后面的逻辑（包括初始化 _canvasGroup）全部被跳过 —— 长按隐藏因此彻底失效。
        // 这里做空值保护，找不到文本就跳过，不能因为一个文案让整个界面初始化中断。
        Text realExitLabel = realExitBtn != null ? realExitBtn.GetComponentInChildren<Text>(true) : null;
        if (realExitLabel != null)
            realExitLabel.text = MultilingualManager.Instance.GetString("ConfirmExit");

        EnsureLongPressSupport();

        // ★ pointBtns 只作为模板，场景里原有按钮全部隐藏，运行时动态生成
        if (pointBtns != null)
        {
            for (int i = 0; i < pointBtns.Count; i++)
            {
                if (pointBtns[i] != null)
                    pointBtns[i].gameObject.SetActive(false);
            }
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        AudioManager.Instance.PlaySoundEffect("fail");

        SwitchPanel(true); // 每次打开弹窗，强制显示主失败页
        RefreshReviveUI(); // 刷新复活按钮的UI表现 (是否免费)
        RefreshFreeButterToolUI(); // 刷新「免费赠送蝴蝶道具」提示显隐
        RefreshPupaIconVisibility();
        AnalyticMgr.LevelFailed();
        AnalyticMgr.VideoAdShow("复活广告");

        ChessStageController.Instance.CurrStageData.IsPausedOrFailed = true;

        // ★ 前期难度分层：窗口内（第 1-5 关）每弹一次失败页计 1 次失败，
        //   复活也走这里，因此复活同样计一次（需求口径见说明文档 Q5）。
        if (GameDataManager.Instance.UserData.levelMode == 2 &&
            ChessStageController.Instance.CurrStageInfo != null)
        {
            AbilityTierManager.OnLevelFailed(ChessStageController.Instance.CurrStageInfo.StageNumber);
        }

        GameDataManager.Instance.CommitGameData();

        EventDispatcher.instance.TriggerUpdateLayerCoin(true, true,false,true);
        
        EventDispatcher.instance.TriggerHighlightHeaderUI(true);

        // ★ 刷新复活界面内购推荐位
        RefreshGiftTables();

        // ★ 复位长按状态（防止上次被长按隐藏后没松手就关窗，导致下次打开是透明的）
        ResetLongPressState();

        // ★ 复活道具的奖励飞入落点：本页的金币复活按钮（持有道具时会切成道具复活）
        if (CustomFlyInManager.Instance != null && goldAddTimeBtn != null)
            CustomFlyInManager.Instance.RegisterAwardTarget(LimitRewordType.ReStartTool, goldAddTimeBtn.transform);
    }

    protected override void OnDisable()
    {
        // 🌟 我关闭了，通知头部恢复原状！
        EventDispatcher.instance.TriggerHighlightHeaderUI(false);

        // ★ 清理本次生成的礼包实例和页面按钮
        ClearGiftTables();
        ClearRuntimePagePoints();

        // 复位状态
        _auditMultiMode = false;
        _isSnapping = false;
        _wasDragging = false;
        _isDragStartRecorded = false;

        // ★ 长按隐藏的透明度必须复位，否则下次打开弹窗会是全透明的
        ResetLongPressState();

        // ★ 反注册复活道具飞入落点，避免页面关掉后奖励还往隐藏按钮上飞
        if (CustomFlyInManager.Instance != null && goldAddTimeBtn != null)
            CustomFlyInManager.Instance.UnregisterAwardTarget(LimitRewordType.ReStartTool, goldAddTimeBtn.transform);

        base.OnDisable();
    }

    private void Update()
    {
        if (_auditMultiMode)
        {
            HandleAutoSnapping();
        }

        UpdateLongPress();

        // ★ 复活道具数量变化时同步金币按钮表现（弹窗内买礼包/领奖后也能立刻切换）
        UpdateGoldReviveButtonState();
    }

    // ======================= 复活界面内购推荐位 =======================

    /// <summary>
    /// 刷新复活界面的内购推荐位。
    ///  - 审核关或候选 ≤ 1：原逻辑，单礼包使用场景里的 giftTable；
    ///  - 审核开且候选 > 1：横滑多礼包模式，场景 giftTable 作为第一个礼包容器，
    ///    其余动态 Instantiate 到 scrollRect.content；同时重建页面按钮。
    /// </summary>
    private void RefreshGiftTables()
    {
        ClearGiftTables();
        ClearRuntimePagePoints();
        _auditMultiMode = false;

        if (giftTable == null)
        {
            LogFailGame("GiftTable 未配置，跳过礼包推荐位");
            return;
        }

        if (ShopManager.shopManager == null)
        {
            LogFailGame("ShopManager 未初始化，隐藏礼包推荐位");
            giftTable.gameObject.SetActive(false);
            if (scrollRect != null) scrollRect.gameObject.SetActive(false);
            if (pointTransform != null) pointTransform.gameObject.SetActive(false);
            return;
        }

        // 审核开 → 全部复活礼包；审核关 → 原权重推荐结果
        List<ShopDataItem> packs = AuditConfig.IsAuditOpen
            ? ShopManager.shopManager.GetAuditPacksForSlot(ShopManager.RecommendSlot.Clock)
            : ShopManager.shopManager.GetRecommendPacks(ShopManager.RecommendSlot.Clock);

        // ★ 本关已经买过的推荐礼包不再展示（进入下一关 / 重新开局 / 重启游戏后自动恢复）
        packs = FilterPurchasedPacksThisLevel(packs);

        // ★ 兜底（bug31）：过滤后推荐位空了（例如本关只推过一个礼包、且玩家刚买掉），
        //   排除已购礼包重新走一次决策，把次优礼包补上，避免「后台算了权重但界面什么都不展示」。
        if ((packs == null || packs.Count == 0) && _purchasedPackIdsThisLevel.Count > 0)
        {
            LogFailGame($"本关已购 {_purchasedPackIdsThisLevel.Count} 个礼包，过滤后无候选 → 排除已购礼包重新决策");
            packs = ShopManager.shopManager.GetRecommendPacks(ShopManager.RecommendSlot.Clock, _purchasedPackIdsThisLevel);
            LogFailGame($"重新决策候选数={(packs != null ? packs.Count : 0)}");
        }

        int count = packs != null ? packs.Count : 0;
        LogFailGame($"复活礼包候选数={count}, 审核开={AuditConfig.IsAuditOpen}");

        if (count <= 0)
        {
            giftTable.gameObject.SetActive(false);
            if (scrollRect != null) scrollRect.gameObject.SetActive(false);
            if (pointTransform != null) pointTransform.gameObject.SetActive(false);
            LogFailGame("无候选礼包，隐藏复活礼包位");
            return;
        }

        // ★ 审核关 或 候选 ≤ 1：原单礼包逻辑
        if (!AuditConfig.IsAuditOpen || count <= 1)
        {
            // 购买后隐藏推荐位时会把 scrollRect 一起收起，重新打开要恢复，否则 giftTable 在隐藏父节点下显示不出来
            if (scrollRect != null) scrollRect.gameObject.SetActive(true);
            giftTable.gameObject.SetActive(true);
            giftTable.InitUI(LimitRewordType.ReStartTool, packs[0], 0);
            if (pointTransform != null) pointTransform.gameObject.SetActive(false);
            LogFailGame($"单礼包模式: {packs[0].produceNameId}(id={packs[0].id}, price={packs[0].price})");
            return;
        }

        // ★ 审核开 + 候选 > 1：横滑多礼包
        if (scrollRect == null || scrollRect.content == null)
        {
            LogFailGame("ScrollRect / content 未配置，退回单礼包");
            if (scrollRect != null) scrollRect.gameObject.SetActive(true);
            giftTable.gameObject.SetActive(true);
            giftTable.transform.SetParent(scrollRect.content);
            giftTable.InitUI(LimitRewordType.ReStartTool, packs[0], 0);
            return;
        }

        if (giftTable.transform.parent != scrollRect.content)
        {
            LogFailGame("提示：giftTable 不在 scrollRect.content 下，横滑布局可能异常");
        }

        _auditMultiMode = true;
        scrollRect.gameObject.SetActive(true);
        scrollRect.horizontal = true;

        // 用场景 giftTable 作视觉最左（packs[count-1]）
        giftTable.gameObject.SetActive(true);
        giftTable.InitUI(LimitRewordType.ReStartTool, packs[count - 1], count - 1);
        _giftTableInstances.Add(giftTable);

        // 实例化其余（packs[count-2] ... packs[0]，依次向右）
        for (int i = count - 2; i >= 0; i--)
        {
            GiftTable gt = Instantiate(giftTable, scrollRect.content);
            gt.gameObject.SetActive(true);
            gt.InitUI(LimitRewordType.ReStartTool, packs[i], i);
            _giftTableInstances.Add(gt);

            LogFailGame($"生成礼包 [视觉位置={_giftTableInstances.Count - 1}]: {packs[i].produceNameId}(id={packs[i].id}, price={packs[i].price})");
        }

        UpdatePageLayout(count);
        ScrollToPage(0, true);

        // 页面按钮
        RebuildPagePoints(count);
        UpdatePagePointState();

        LogFailGame($"多礼包模式: 共 {count} 个，页面按钮已重建");
    }

    private void ClearGiftTables()
    {
        for (int i = _giftTableInstances.Count - 1; i >= 0; i--)
        {
            GiftTable gt = _giftTableInstances[i];
            if (gt == null) continue;

            if (gt == giftTable)
            {
                // 场景实例，只隐藏不销毁
                giftTable.gameObject.SetActive(false);
            }
            else
            {
                Destroy(gt.gameObject);
            }
        }
        _giftTableInstances.Clear();
    }

    // ======================= ★ 购买礼包后隐藏推荐位 =======================

    /// <summary>
    /// 本关内已经购买过、需要从推荐位隐藏的礼包 id。
    /// 关卡切换（ChessStageController.SetStageData）或重启游戏后自动清空，礼包恢复推荐。
    /// </summary>
    private static string _purchasedPackLevelKey;
    private static readonly HashSet<int> _purchasedPackIdsThisLevel = new HashSet<int>();

    /// <summary>当前关卡标识（levelMode_关卡号），用于判断是否已经换关。</summary>
    private static string GetCurrentLevelKey()
    {
        var ctrl = ChessStageController.Instance;
        if (ctrl == null || ctrl.CurrStageInfo == null) return string.Empty;

        string mode = GameDataManager.Instance != null && GameDataManager.Instance.UserData != null
            ? GameDataManager.Instance.UserData.levelMode.ToString()
            : "0";

        return $"{mode}_{ctrl.CurrStageInfo.StageNumber}";
    }

    /// <summary>关卡变了就清空「本关已购买」记录。</summary>
    private static void SyncPurchasedPackLevelKey()
    {
        string key = GetCurrentLevelKey();
        if (_purchasedPackLevelKey == key) return;

        _purchasedPackLevelKey = key;
        _purchasedPackIdsThisLevel.Clear();
    }

    /// <summary>
    /// 清空「本关已购买」记录。由关卡开始（ChessStageController / StageHexController.SetStageData）调用。
    ///
    /// 为什么不能只按关卡标识判断（bug31）：
    ///   关卡标识是 levelMode_关卡号，玩家【退出关卡再重进同一关】时标识没变，
    ///   静态记录会一直留着 → 复活推荐位里的礼包全被过滤 → 时间耗尽后弹复活界面没有内购
    ///   （但后台权重照常计算，日志里能看到候选）。
    ///   所以每次真正开局（SetStageData）都清一次：新一局重新推荐，同一局内买了才不再推。
    /// </summary>
    public static void ResetPurchasedPackTracking()
    {
        _purchasedPackLevelKey = null;
        _purchasedPackIdsThisLevel.Clear();
    }

    /// <summary>
    /// 过滤掉本关已经购买过的推荐礼包（传进来的列表会被复制，避免改动 ShopManager 内部集合）。
    /// </summary>
    private List<ShopDataItem> FilterPurchasedPacksThisLevel(List<ShopDataItem> packs)
    {
        if (packs == null || packs.Count == 0) return packs;

        SyncPurchasedPackLevelKey();
        if (_purchasedPackIdsThisLevel.Count == 0) return packs;

        var filtered = new List<ShopDataItem>(packs.Count);
        for (int i = 0; i < packs.Count; i++)
        {
            ShopDataItem item = packs[i];
            if (item != null && _purchasedPackIdsThisLevel.Contains(item.id))
            {
                LogFailGame($"本关已购买，跳过推荐礼包: {item.produceNameId}(id={item.id})");
                continue;
            }
            filtered.Add(item);
        }

        return filtered;
    }

    /// <summary>
    /// 复活弹窗推荐位里购买成功后由 GiftTable 回调：
    /// 立刻隐藏刚买的那个礼包；如果推荐位里已经没有可见礼包，把滚动区/页码一起收起。
    /// 本次弹窗生命周期内保持隐藏；进入下一关 / 重启游戏后重新推荐。
    /// </summary>
    public void HideGiftTableAfterPurchase(GiftTable purchasedTable, ShopDataItem purchasedData)
    {
        // ★ 记下「本关已购买」，下次打开弹窗（同一关）也不会再推这个礼包
        if (purchasedData != null)
        {
            SyncPurchasedPackLevelKey();
            _purchasedPackIdsThisLevel.Add(purchasedData.id);
        }

        if (purchasedTable == null) return;

        bool wasVisible = purchasedTable.gameObject.activeSelf;
        purchasedTable.gameObject.SetActive(false);
        LogFailGame($"购买成功，隐藏礼包推荐位（{(purchasedTable == giftTable ? "场景实例" : purchasedTable.name)}），之前可见={wasVisible}");

        if (AnyGiftTableVisible()) return;

        if (scrollRect != null) scrollRect.gameObject.SetActive(false);
        if (pointTransform != null) pointTransform.gameObject.SetActive(false);
        LogFailGame("推荐位内已无可见礼包，收起滚动区与页码");
    }

    /// <summary>推荐位里是否还有可见的礼包。</summary>
    private bool AnyGiftTableVisible()
    {
        if (giftTable != null && giftTable.gameObject.activeSelf) return true;

        for (int i = 0; i < _giftTableInstances.Count; i++)
        {
            GiftTable gt = _giftTableInstances[i];
            if (gt != null && gt.gameObject.activeSelf) return true;
        }

        return false;
    }

    // ======================= 页面按钮 =======================

    private void OnPagePointClicked(int index)
    {
        if (index < 0 || index >= _pageCount)
        {
            LogFailGame($"OnPagePointClicked 忽略: index={index}, pageCount={_pageCount}");
            return;
        }

        if (index == _currentPageIndex && !_isSnapping)
            return;

        ScrollToPage(index);
        UpdatePagePointState();
    }

    private void RebuildPagePoints(int count)
    {
        ClearRuntimePagePoints();

        if (pointBtns == null || pointBtns.Count == 0 || pointBtns[0] == null)
        {
            LogFailGame("RebuildPagePoints 跳过: pointBtns 模板未配置");
            return;
        }
        if (pointTransform == null)
        {
            LogFailGame("RebuildPagePoints 跳过: pointTransform 未配置");
            return;
        }

        Button template = pointBtns[0];

        for (int i = 0; i < count; i++)
        {
            Button btn = Instantiate(template, pointTransform);
            btn.gameObject.SetActive(true);
            int index = i;
            btn.AddClickAction(() => OnPagePointClicked(index));
            _runtimePointBtns.Add(btn);
        }

        bool showPoint = count > 1;
        if (pointTransform.gameObject.activeSelf != showPoint)
            pointTransform.gameObject.SetActive(showPoint);

        LogFailGame($"页面按钮重建: count={count}, pointTransform={(showPoint ? "显示" : "隐藏")}");
    }

    private void ClearRuntimePagePoints()
    {
        for (int i = _runtimePointBtns.Count - 1; i >= 0; i--)
        {
            if (_runtimePointBtns[i] != null)
                Destroy(_runtimePointBtns[i].gameObject);
        }
        _runtimePointBtns.Clear();
    }

    private void UpdatePagePointState()
    {
        for (int i = 0; i < _runtimePointBtns.Count; i++)
        {
            Button btn = _runtimePointBtns[i];
            if (btn == null) continue;

            bool shouldShow = i < _pageCount;
            if (btn.gameObject.activeSelf != shouldShow)
                btn.gameObject.SetActive(shouldShow);

            if (!shouldShow) continue;

            bool isSelected = (i == _currentPageIndex);
            if (btn.transform.childCount > 0)
            {
                Transform selectedChild = btn.transform.GetChild(0);
                if (selectedChild.gameObject.activeSelf != isSelected)
                    selectedChild.gameObject.SetActive(isSelected);
            }

            btn.interactable = true;
        }
    }

    // ======================= 翻页逻辑 =======================

    private void UpdatePageLayout(int count)
    {
        _pageCount = Mathf.Max(0, count);

        if (_pageCount <= 0)
        {
            _pagePositions = new float[0];
            return;
        }

        _pagePositions = new float[_pageCount];
        for (int i = 0; i < _pageCount; i++)
        {
            _pagePositions[i] = (_pageCount == 1) ? 0f : (float)i / (_pageCount - 1);
        }

        _currentPageIndex = Mathf.Clamp(_currentPageIndex, 0, _pageCount - 1);
        LogFailGame($"翻页布局已刷新: pageCount={_pageCount}, pageWidth={_pageWidth:F1}");
    }

    private int GetCurrentPageIndex()
    {
        if (_pagePositions == null || _pagePositions.Length == 0) return 0;

        int nearestPage = 0;
        float minDistance = float.MaxValue;

        for (int i = 0; i < _pageCount; i++)
        {
            float distance = Mathf.Abs(scrollRect.horizontalNormalizedPosition - _pagePositions[i]);
            if (distance < minDistance)
            {
                minDistance = distance;
                nearestPage = i;
            }
        }
        return nearestPage;
    }

    private void HandleAutoSnapping()
    {
        if (_pagePositions == null || _pagePositions.Length == 0)
        {
            _wasDragging = false;
            return;
        }

        bool isDraggingNow = Mathf.Abs(scrollRect.velocity.x) > stopVelocityThreshold;

        if (!_wasDragging && isDraggingNow)
        {
            _isSnapping = false;
            _dragStartPosition = scrollRect.horizontalNormalizedPosition;
            _isDragStartRecorded = true;
            _currentPageIndex = GetCurrentPageIndex();
        }

        if (_wasDragging && !isDraggingNow && _isDragStartRecorded)
        {
            float dragEndPosition = scrollRect.horizontalNormalizedPosition;
            float pixelDelta = (dragEndPosition - _dragStartPosition) * _pageWidth;
            float absPixelDelta = Mathf.Abs(pixelDelta);
            const float pixelThreshold = 10f;

            if (absPixelDelta > pixelThreshold)
            {
                if (pixelDelta > 0) SnapToNextPage();
                else SnapToPreviousPage();
            }
            else
            {
                SnapToNearestPage();
            }

            _isDragStartRecorded = false;
            UpdatePagePointState();
        }

        _wasDragging = isDraggingNow;

        if (_isSnapping)
        {
            _snapTimer += Time.deltaTime;

            float t = snapDuration <= 0f
                ? 1f
                : Mathf.Clamp01(_snapTimer / snapDuration);

            float smoothT = Mathf.SmoothStep(0f, 1f, t);
            float easedT = Mathf.Lerp(t, smoothT, snapSmoothness);

            scrollRect.horizontalNormalizedPosition = Mathf.Lerp(_snapStartPos, _targetPosition, easedT);

            if (t >= 1f)
            {
                scrollRect.horizontalNormalizedPosition = _targetPosition;
                _isSnapping = false;
                _currentPageIndex = GetCurrentPageIndex();
                UpdatePagePointState();
            }
        }
    }

    private void SnapToPreviousPage()
    {
        int targetPage = Mathf.Max(0, _currentPageIndex - 1);
        ScrollToPage(targetPage);
    }

    private void SnapToNextPage()
    {
        int targetPage = Mathf.Min(_pageCount - 1, _currentPageIndex + 1);
        ScrollToPage(targetPage);
    }

    private void SnapToNearestPage()
    {
        ScrollToPage(GetCurrentPageIndex());
    }

    private void ScrollToPage(int pageIndex, bool instant = false)
    {
        if (_pagePositions == null || pageIndex < 0 || pageIndex >= _pageCount) return;

        _targetPosition = _pagePositions[pageIndex];
        _currentPageIndex = pageIndex;

        if (instant || snapDuration <= 0f)
        {
            scrollRect.horizontalNormalizedPosition = _targetPosition;
            _isSnapping = false;
            _snapTimer = 0f;
            _snapStartPos = _targetPosition;
            UpdatePagePointState();
            return;
        }

        _snapStartPos = scrollRect.horizontalNormalizedPosition;
        _snapTimer = 0f;
        _isSnapping = true;
    }

    // ======================= 面板切换 =======================

    private void SwitchPanel(bool showFailPanel)
    {
        if (GameDataManager.Instance.UserData.HasUnlimitedEnergy() && !showFailPanel)
        {
            OnRealExitClicked();
            return;
        }

        float rawTime = ChessStageController.Instance.CurrStageData.RemainingTime;
        float safeTime = Mathf.Max(0, rawTime);
        int minutes = Mathf.FloorToInt(safeTime / 60F);
        int seconds = Mathf.FloorToInt(safeTime % 60F);
        timeText.text = string.Format("{0:00}:{1:00}", minutes, seconds);
        timeText.gameObject.SetActive(showFailPanel);

        if (failPanel != null) failPanel.SetActive(showFailPanel);
        if (continuePanel != null) continuePanel.SetActive(!showFailPanel);

        // ★ 切页时同步「免费复活」表现：
        //   玩家可能没在主失败页用掉首次免费复活就直接进了二次确认页，
        //   那里的看广告复活按钮也必须是「免费复活」，且点击不走广告视频。
        RefreshFreeReviveVisual();

        // ★ 免费蝴蝶提示也按最新的蝴蝶数量刷新（两个页面一起）
        RefreshFreeButterToolUI();

        if (showFailPanel)
            SystemManager.Instance.ShowPanel(PanelType.HeaderSection);

        //EventDispatcher.instance.TriggerHighlightHeaderUI(!showFailPanel);
    }

    private void RefreshReviveUI()
    {
        // ★ 首次免费复活：主失败页 + 二次确认页的看广告复活按钮都要同步表现
        RefreshFreeReviveVisual();

        // ★ 刷新复活视频「剩余可用次数/总可用次数」显示
        RefreshAdsUseCountUI();

        // ★ 金币复活按钮：持有复活道具时切换为「道具图标 + 道具数量」
        RefreshGoldReviveButton();
    }

    // ======================= 首次免费复活（两个页面共用一个判定） =======================

    /// <summary>
    /// 刷新两个页面「看广告复活」按钮的免费复活表现：
    ///  - 尚未使用过首次免费复活 → 文案「免费复活」+ 隐藏广告图标；
    ///  - 已使用过 → 文案「复活」+ 显示广告图标。
    /// 首次免费复活的判定是全局的（UserData.hasUsedFreeRevive），
    /// 所以即使玩家在主失败页没点免费复活就进了二次确认页，那里也应该显示「免费复活」。
    /// </summary>
    private void RefreshFreeReviveVisual()
    {
        EnsureAdsFreeReviveRefs();

        bool isFree = !GameDataManager.Instance.UserData.hasUsedFreeRevive;

        ApplyFreeReviveVisual(reviveAdsText, adsIcon, isFree);
        ApplyFreeReviveVisual(reviveAdsText2, adsIcon2, isFree);
    }

    /// <summary>把一套（文本 + 广告图标）刷成「免费复活」或「看广告复活」。</summary>
    private void ApplyFreeReviveVisual(Text label, GameObject adsIconObj, bool isFree)
    {
        if (label != null)
            label.text = isFree ? FreeReviveText : PaidReviveText;

        if (adsIconObj != null)
            adsIconObj.SetActive(!isFree);
    }

    /// <summary>
    /// 自动绑定两个页面「看广告复活」按钮的文本 / 广告图标（Inspector 已指定则跳过）。
    /// 预制体里两个按钮是各自独立的节点（AdsAddTimeBtn 下各有一个 AdsIcon + Text），
    /// 原来只绑了主失败页那一套，二次确认页的文案永远不会变。
    /// </summary>
    private void EnsureAdsFreeReviveRefs()
    {
        if (reviveAdsText == null && adsAddTimeBtn != null)
            reviveAdsText = FindChildComponent<Text>(adsAddTimeBtn.transform);

        if (adsIcon == null && adsAddTimeBtn != null)
        {
            Image icon = FindChildComponent<Image>(adsAddTimeBtn.transform);
            if (icon != null) adsIcon = icon.gameObject;
        }

        if (reviveAdsText2 == null && adsAddTimeBtn2 != null)
            reviveAdsText2 = FindChildComponent<Text>(adsAddTimeBtn2.transform);

        if (adsIcon2 == null && adsAddTimeBtn2 != null)
        {
            Image icon = FindChildComponent<Image>(adsAddTimeBtn2.transform);
            if (icon != null) adsIcon2 = icon.gameObject;
        }
    }

    /// <summary>
    /// 在给定节点下找第一个挂了 T 的子节点（不含节点自身）。
    /// 按钮自身的 Image 是底图，不能当图标用，所以跳过自身。
    /// </summary>
    private static T FindChildComponent<T>(Transform root) where T : Component
    {
        if (root == null) return null;

        T[] comps = root.GetComponentsInChildren<T>(true);
        for (int i = 0; i < comps.Length; i++)
        {
            if (comps[i] != null && comps[i].gameObject != root.gameObject)
                return comps[i];
        }

        return null;
    }

    /// <summary>
    /// 刷新复活视频「广告剩余可用次数 / 总可用次数」显示（主失败页 + 二次确认页）。
    /// </summary>
    private void RefreshAdsUseCountUI()
    {
        RefreshAdsUseCountPanel(adsCanUseTable, adsUseCountText, adsAddTimeBtn);
        RefreshAdsUseCountPanel(adsCanUseTable2, adsUseCountText2, adsAddTimeBtn2);
    }

    /// <summary>
    /// 刷新复活视频「剩余次数 / 每日上限」显示（主失败页 + 二次确认页），X/a 显示在按钮下方。
    /// a = cypz_Mechanics 表 PropVideoTimes 的复活位（每日初始 X=a，自然日刷新，换关不重置）；X=0 时视频按钮与次数文本（X/a）一并隐藏，
    /// 金币按钮由父级 HorizontalLayoutGroup 自动居中（与 GetItemScreen 灯泡口径一致）。
    /// </summary>
    private void RefreshAdsUseCountPanel(GameObject canUseTable, Text useCountText, Button adsBtn)
    {
        if (ShopManager.shopManager == null) return;

        int total = ShopManager.shopManager.GetToolVideoTotalLimit(LimitRewordType.ReStartTool);
        int remain = ShopManager.shopManager.GetToolVideoRemainCount(LimitRewordType.ReStartTool);
        bool exhausted = ShopManager.shopManager.IsToolVideoExhausted(LimitRewordType.ReStartTool);
        
        bool isFree = !GameDataManager.Instance.UserData.hasUsedFreeRevive;

        // 每个面板只刷新自己的「剩余次数」表，避免两个面板互相把对方重新激活；
        // 首次免费复活不消耗视频点，或视频点已用满（X=0）时隐藏 AdsCanUseTable。
        bool showCountTable = !isFree && total >= 0 && !exhausted;
        if (canUseTable != null)
        {
            canUseTable.SetActive(showCountTable);
            if (showCountTable && useCountText != null)
                useCountText.text = $"{remain}/{total}";
        }

        if (adsBtn != null)
        {
            // 首次免费复活不消耗视频点次数，按钮仍要保留
            bool freeReviveAvailable = GameDataManager.Instance != null
                                       && GameDataManager.Instance.UserData != null
                                       && !GameDataManager.Instance.UserData.hasUsedFreeRevive;
            adsBtn.gameObject.SetActive(!exhausted || freeReviveAvailable);
        }
    }

    // ======================= ★ 金币复活按钮：持有复活道具时改成「消耗道具复活」 =======================

    /// <summary>
    /// 玩家当前持有的复活道具数量（toolInfo[105]）。
    /// </summary>
    private int GetReviveToolCount()
    {
        var userData = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        if (userData == null || userData.toolInfo == null) return 0;

        if (userData.toolInfo.TryGetValue(ReviveToolId, out var info) && info != null)
            return Mathf.Max(0, info.count);

        return 0;
    }

    /// <summary>
    /// 自动绑定金币复活按钮的图标 / 文本节点，并缓存它们的默认表现（金币图标 + 金币价格）。
    /// 只在第一次调用时缓存，之后复用。主失败页（goldAddTimeBtn）与二次确认页（goldAddTimeBtn2）各一套。
    /// </summary>
    private void EnsureGoldReviveButtonRefs()
    {
        BindGoldButton(goldAddTimeBtn, ref goldReviveIcon, ref goldReviveCountText,
            ref _goldButtonDefaultIcon, ref _goldButtonDefaultText, ref _goldButtonDefaultCached);

        BindGoldButton(goldAddTimeBtn2, ref goldReviveIcon2, ref goldReviveCountText2,
            ref _goldButton2DefaultIcon, ref _goldButton2DefaultText, ref _goldButton2DefaultCached);
    }

    /// <summary>绑定单个金币按钮的 icon / 文本，并缓存默认表现（只缓存一次）。</summary>
    private void BindGoldButton(Button button, ref Image icon, ref Text countText,
        ref Sprite defaultIcon, ref string defaultText, ref bool cached)
    {
        if (button == null) return;

        if (icon == null)
        {
            // 按钮自身也有 Image（底图），所以要跳过按钮所在节点，取第一个子节点的 Image（Icon）
            var images = button.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                if (images[i] != null && images[i].gameObject != button.gameObject)
                {
                    icon = images[i];
                    break;
                }
            }
        }

        if (countText == null)
            countText = button.GetComponentInChildren<Text>(true);

        if (cached) return;
        if (icon == null || countText == null) return;

        defaultIcon = icon.sprite;
        defaultText = countText.text;
        cached = true;
    }

    /// <summary>
    /// 按当前复活道具数量刷新两个金币按钮：
    ///  - 数量 > 0 → 图标换成复活道具图标、文本换成道具数量（点击走「消耗 1 个道具复活」）；
    ///  - 数量 = 0 → 还原为金币图标 + 金币价格（点击走原来的金币购买逻辑）。
    /// </summary>
    private void RefreshGoldReviveButton()
    {
        EnsureGoldReviveButtonRefs();

        int reviveCount = GetReviveToolCount();
        _lastReviveToolCount = reviveCount;

        bool useItem = reviveCount > 0;

        ApplyGoldButtonVisual(goldReviveIcon, goldReviveCountText,
            _goldButtonDefaultIcon, _goldButtonDefaultText, useItem, reviveCount);

        ApplyGoldButtonVisual(goldReviveIcon2, goldReviveCountText2,
            _goldButton2DefaultIcon, _goldButton2DefaultText, useItem, reviveCount);

        LogFailGame($"金币复活按钮刷新: 复活道具={reviveCount}, 使用道具复活={useItem}");
    }

    /// <summary>把一套图标 / 文本刷成「道具态」或「金币态」。</summary>
    private void ApplyGoldButtonVisual(Image icon, Text countText, Sprite defaultIcon, string defaultText,
        bool useItem, int reviveCount)
    {
        if (icon != null)
        {
            Sprite targetSprite = useItem ? GetReviveToolIcon() : defaultIcon;
            if (targetSprite != null) icon.sprite = targetSprite;
        }

        if (countText != null)
        {
            if (useItem)
                countText.text = reviveCount.ToString();
            else if (!string.IsNullOrEmpty(defaultText))
                countText.text = defaultText;
        }
    }

    /// <summary>取复活道具图标（图集只会请求一次，失败也只报一次错）。</summary>
    private Sprite GetReviveToolIcon()
    {
        if (_reviveToolIconSprite != null || _reviveToolIconLoadFailed) return _reviveToolIconSprite;

        if (AdvancedBundleLoader.SharedInstance != null && !string.IsNullOrEmpty(reviveToolIconName))
        {
            _reviveToolIconSprite = AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas(reviveToolIconName);
        }

        if (_reviveToolIconSprite == null)
        {
            _reviveToolIconLoadFailed = true;
            Debug.LogError($"[Shop][FailGameScreen] 复活道具图标缺失: {reviveToolIconName} @ UI_Universal");
        }

        return _reviveToolIconSprite;
    }

    /// <summary>
    /// 每帧低频同步（数量变化才刷新），保证在弹窗内买了含复活道具的礼包后按钮也能立刻切过来。
    /// </summary>
    private void UpdateGoldReviveButtonState()
    {
        if (GetReviveToolCount() != _lastReviveToolCount)
            RefreshGoldReviveButton();
    }

    /// <summary>
    /// 尝试消耗 1 个复活道具。返回 true 表示已消耗（调用方直接复活，不再走金币逻辑）。
    /// </summary>
    private bool TryConsumeReviveTool()
    {
        if (GetReviveToolCount() <= 0) return false;

        // ★ 复活道具的「支付/消耗」按【内购商品】口径上报：
        //   change_reason = 内购，reason_index = 复活道具对应的礼包商品名。
        ResReason.Ctx payCtx = GetReviveToolIapCtx();

        GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.ReStartTool, -1, string.Empty,
            string.Empty, payCtx.Index, payCtx.Category);
        LogFailGame($"消耗复活道具 x1 复活（不限时），剩余 {GetReviveToolCount()}");

        RefreshGoldReviveButton();
        return true;
    }

    /// <summary>
    /// 复活道具支付用的内购埋点口径（change_reason=内购，reason_index=复活道具推荐礼包商品名）。
    /// ShopManager 不可用时回退成「复活道具」，保证不会丢埋点。
    /// </summary>
    private static ResReason.Ctx GetReviveToolIapCtx()
    {
        if (ShopManager.shopManager != null)
            return ShopManager.shopManager.GetToolPurchaseIapCtx(LimitRewordType.ReStartTool);

        return ResReason.IapItem("复活道具");
    }

    // ======================= 免费赠送蝴蝶道具（复活按钮触发） =======================

    /// <summary>
    /// 是否显示「免费赠送蝴蝶道具」提示：玩家尚未通过复活按钮获得过赠送 && 玩家没有蝴蝶道具。
    /// </summary>
    private bool ShouldShowFreeButterTool()
    {
        var userData = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        if (userData == null) return false;
        if (userData.hasUsedGoldRevive) return false;

        // 玩家没有蝴蝶道具（toolId = 103）
        if (userData.toolInfo != null
            && userData.toolInfo.TryGetValue(ButterflyToolId, out var butterflyInfo)
            && butterflyInfo != null
            && butterflyInfo.count > 0)
        {
            return false;
        }

        return true;
    }

    /// <summary>刷新「免费赠送蝴蝶道具」提示的显隐（主失败页 + 二次确认页）。</summary>
    private void RefreshFreeButterToolUI()
    {
        bool show = ShouldShowFreeButterTool();
        if (freeGetButterToolTable != null) freeGetButterToolTable.SetActive(show);
        if (freeGetButterToolTable2 != null) freeGetButterToolTable2.SetActive(show);
    }

    /// <summary>玩家当前持有的蝴蝶道具数量（toolInfo[103]）。</summary>
    private int GetButterflyToolCount()
    {
        var userData = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        if (userData == null || userData.toolInfo == null) return 0;

        if (userData.toolInfo.TryGetValue(ButterflyToolId, out var info) && info != null)
            return info.count;

        return 0;
    }

    /// <summary>「免费赠送蝴蝶道具」面板当前是否处于显示状态（主失败页 / 二次确认页任一）。</summary>
    private bool IsFreeButterToolPanelShowing()
    {
        // 两个节点都没配置时退化为只看业务条件（ShouldShowFreeButterTool），避免不配节点就永远不赠送
        if (freeGetButterToolTable == null && freeGetButterToolTable2 == null) return true;

        if (freeGetButterToolTable != null && freeGetButterToolTable.activeInHierarchy) return true;
        if (freeGetButterToolTable2 != null && freeGetButterToolTable2.activeInHierarchy) return true;
        return false;
    }

    /// <summary>
    /// 复活成功后按「免费赠送蝴蝶道具」规则发放：
    /// 蝴蝶道具数量 ≤ 0 且 FreeGetButterToolTable 面板正在显示 → 发放 1 个蝴蝶道具（并关掉该提示）。
    /// 「消耗复活道具复活」和「金币购买复活」两条路径都会调用；同一次复活只发一次。
    /// </summary>
    private bool GrantFreeButterToolIfNeeded(string source)
    {
        // 蝴蝶道具数量必须 ≤ 0
        if (GetButterflyToolCount() > 0) return false;

        // FreeGetButterToolTable 面板必须处于显示状态
        if (!IsFreeButterToolPanelShowing()) return false;

        // 兼容旧规则（已赠送过 / 已用金币复活过就不再赠送）
        if (!ShouldShowFreeButterTool()) return false;

        var userData = GameDataManager.Instance.UserData;
        userData.UpdateTool(LimitRewordType.Butterfly, 1, $"{source}赠送蝴蝶",ResReason.InLevel, ResReason.IdxBuyRevive);
        userData.hasUsedGoldRevive = true;

        //MessageSystem.Instance.ShowTip("赠送蝴蝶道具 x1");

        // 立刻收起提示（两个页面一起）
        RefreshFreeButterToolUI();

        LogFailGame($"{source}触发：蝴蝶数量≤0 且免费蝴蝶提示显示中 → 发放蝴蝶道具 x1，当前数量={GetButterflyToolCount()}");
        return true;
    }

    private void OnGoldReviveClicked()
    {
        // ★ 持有复活道具 → 直接消耗 1 个道具复活（不限时），不再走金币购买逻辑
        if (TryConsumeReviveTool())
        {
            // ★ 消耗复活道具复活同样适用「免费赠送蝴蝶道具」规则
            bool grantedButterfly = GrantFreeButterToolIfNeeded("复活道具复活");
            ExecuteRevive(grantedButterfly);
            return;
        }

        bool isGold = GameDataManager.Instance.UserData.Gold >= ReviveGoldCost;

        if (isGold)
        {
            Debug.Log("使用金币复活！");
            // ★ 金币复活属于金币购买道具复活
            GameDataManager.Instance.UserData.UpdateGold(-ReviveGoldCost, true, true, string.Empty,
                ResReason.InLevel, ResReason.IdxBuyRevive);

            // ★ bug71：金币购买复活要和其它道具（灯泡/火箭）保持同一套上报逻辑 ——
            //   先报「获得 复活道具 x1」（花金币买到），再报「消耗 复活道具 x1」（当场用掉），
            //   以前只报了金币消耗，复活这条资源的获得/消耗在埋点里是完全缺失的。
            GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.ReStartTool, 1, string.Empty,
                string.Empty, ResReason.InLevel, ResReason.IdxBuyRevive);
            GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.ReStartTool, -1, string.Empty,
                string.Empty, ResReason.InLevel, ResReason.IdxBuyRevive);

            // ★ 金币购买复活 + 蝴蝶数量≤0 + 免费蝴蝶提示显示中 → 赠送一个蝴蝶道具
            bool grantedButterfly = GrantFreeButterToolIfNeeded("金币复活");

            ExecuteRevive(grantedButterfly);
        }
        else
        {
            ShopManager.shopManager.OpenDynamicStore();
            //MessageSystem.Instance.ShowTip("TipGoldInsufficient");
        }
    }

    private void OnReviveClicked()
    {
        bool isFree = !GameDataManager.Instance.UserData.hasUsedFreeRevive;

        if (isFree)
        {
            // ★ 首次免费复活：主失败页 / 二次确认页共用这个判定，都不走广告视频
            Debug.Log("使用首次免费复活！");
            GameDataManager.Instance.UserData.hasUsedFreeRevive = true;
            ExecuteRevive();
        }
        else
        {
            // ★ 广告获取失败策略 B：复活道具视频达到阈值后弹"假的广告失败"引导付费
            if (ShopManager.shopManager != null
                && ShopManager.shopManager.TryHandleToolClickAsFakeFail(LimitRewordType.ReStartTool))
            {
                return;
            }

            Debug.Log("免费次数已用完，准备播放激励视频广告...");
            AnalyticMgr.VideoAdClick("复活广告");
            AdRuleManager.Instance.TryShowRewardVideo(Define.AdKey.RewardAdIdStoreGold, success =>
            {
                if (success)
                {
                    AnalyticMgr.VideoAdSuccess("复活广告");

                    // ★ 广告获取失败策略：复活视频成功观看，累计当前关卡次数（B 阈值判断）
                    if (ShopManager.shopManager != null)
                        ShopManager.shopManager.OnToolVideoWatched(LimitRewordType.ReStartTool);

                    ExecuteRevive();
                    GameDataManager.Instance.UserData.totalSeeAds++;
                }
                else
                {
                    MessageSystem.Instance.ShowTip("广告未播放完成，无法复活！");
                    AnalyticMgr.VideoAdFail("复活广告");
                }
            });
        }
    }

    /// <summary>
    /// 执行复活并关闭失败弹窗。
    /// ★ 复活后为「不限时」：不再倒计时、界面不显示倒计时，也不会再因时间耗尽失败；
    ///   退出关卡仍按原逻辑（扣体力 + 清档），不限时只在当前这一局有效。
    /// </summary>
    /// <param name="autoUseGrantedButterfly">
    /// 本次复活是否刚赠送了蝴蝶。为 true 时交给 ChessPlayArea.ReviveGame 判断
    /// 「场上空位 &gt; 5 就立刻把蝴蝶飞出去提示」（bug47）。
    /// </param>
    private void ExecuteRevive(bool autoUseGrantedButterfly = false)
    {
        // 复活转场：实例化时钟节点（挂 Eff_Menu_Text 材质），挂到拼字玩法界面下
        // 由 ChessPlayArea 播「抖动 → 飞入 pauseBtn → 倒计时 UIDissolve → 隐藏 timerBg」
        GameObject reviveClock = SpawnReviveClock();
        SystemManager.Instance.HidePanel(PanelType.FailGameScreen);
        ChessStageController.Instance.CurrStageData.IsPausedOrFailed = false;
        GameDataManager.Instance.CommitGameData();
        ChessPlayArea.Instance.ReviveGame(60f, autoUseGrantedButterfly, reviveClock); // 60f 只作为内部兜底秒数，界面已改为不限时
        
        EventDispatcher.instance.TriggerUpdateLayerCoin(false, false,false,true);
    }

    /// <summary>
    /// 复活时实例化时钟对象：克隆模板节点到 ChessPlayArea 下，并挂上 Eff_Menu_Text 材质。
    /// 模板或玩法界面缺失时返回 null，玩法侧会退化为只播倒计时溶解。
    /// </summary>
    private GameObject SpawnReviveClock()
    {
        if (reviveClockTemplate == null || ChessPlayArea.Instance == null) return null;

        GameObject clock = Instantiate(reviveClockTemplate, ChessPlayArea.Instance.transform);
        clock.name = "ReviveClock";
        clock.SetActive(true);

        RectTransform rt = clock.transform as RectTransform;
        if (rt != null) rt.localScale = Vector3.one;

        Image img = clock.GetComponent<Image>();
        if (img != null)
        {
            if (reviveClockMaterial != null) img.material = reviveClockMaterial;
            img.raycastTarget = false;
        }
        clock.transform.SetAsLastSibling();
        return clock;
    }

    /// <summary>
    /// 侧滑入口：等价于点击本界面当前的 CloseBtn。
    /// 主失败页的 CloseBtn 就是「退出」按钮（进入二次确认页）；
    /// 二次确认页的 CloseBtn 就是「确认退出」（真正结束本局）。两条路径与原按钮完全一致。
    /// </summary>
    public void CloseFromBackGesture()
    {
        if (continuePanel != null && continuePanel.activeSelf)
            OnRealExitClicked();
        else
            SwitchPanel(false);
    }

    private void OnRealExitClicked()
    {
        if (ChessPlayArea.Instance != null)
        {
            if (ChessPlayArea.Instance.chessboardGrid != null)
            {
                ChessPlayArea.Instance.chessboardGrid.IsBlockInput = true;
            }
            ChessBowlGrid.IsTutorialBlocking = true;
        }
        EventDispatcher.instance.TriggerHighlightHeaderUI(false);
        SystemManager.Instance.HidePanel(PanelType.HeaderSection, false);
        ChessPlayArea.Instance.QuitGameAndDeductEnergy();

        if (ChessStageController.Instance.CurrStageData != null)
        {
            AnalyticMgr.LevelExit();
        }

        SystemManager.Instance.HidePanel(PanelType.FailGameScreen);
        ChessGuideSystem.Instance.CloseGuide();
    }

    private void RefreshPupaIconVisibility()
    {
        if (confirmPupaIcon == null) return;

        int currentScore = ChessStageController.Instance.CurrentTotalScore;
        int threshold = ButterfliesManager.Instance.GetScoreThresholdForPupa();
        bool currentlyHasPupa = currentScore >= threshold;

        int optimalScore = ChessStageController.Instance.OptimalTotalScore;
        bool canLevelProduce = ButterfliesManager.Instance.CanShowPupaProgressBarThisLevel(optimalScore);

        bool shouldShow = canLevelProduce && currentlyHasPupa;
        confirmPupaIcon.SetActive(shouldShow);
    }

    // ==========================================
    // 🌟 长按空白处 → 临时隐藏弹窗（看棋盘，松手恢复）
    // ==========================================
    // 说明：
    //  1. 按下点落在按钮 / ScrollRect 等可交互控件上时，事件会被控件自己消费，
    //     不会冒泡到这里 —— 天然实现「只有空白处才触发」。
    //  2. 计时改到 Update 里用 unscaledTime 判断，不再用协程 + WaitForSeconds，
    //     避免协程被 StopAllCoroutines / 帧时间异常影响导致「按了没反应」。
    //  3. _canvasGroup 在 Awake 就已准备好，任何情况下都不会是 null。

    public new void OnPointerDown(PointerEventData eventData)
    {
        if (!enableLongPressHide) return;
        if (!isActiveAndEnabled) return;

        _isPressing = true;
        _pressStartTime = Time.unscaledTime;
        _pressStartPos = eventData != null ? eventData.position : (Vector2)Input.mousePosition;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        EndLongPress();
    }

    /// <summary>每帧检查是否已经按够时长</summary>
    private void UpdateLongPress()
    {
        if (!enableLongPressHide || !_isPressing) return;

        // 兜底：切后台 / 多指 / 事件被系统吃掉时可能收不到 OnPointerUp，
        // 用原始输入状态判断松手，避免弹窗一直停在全透明的状态。
        if (Input.touchCount == 0 && !Input.GetMouseButton(0))
        {
            EndLongPress();
            return;
        }

        // 手指移动了（比如横滑礼包）就当作滑动，不算长按
        if (!_isHiddenByLongPress &&
            Vector2.Distance(GetPointerPosition(), _pressStartPos) > longPressMoveTolerance)
        {
            _isPressing = false;
            _pressStartTime = -1f;
            return;
        }

        if (_isHiddenByLongPress) return;

        if (Time.unscaledTime - _pressStartTime < longPressDelay) return;

        // 主失败页 / 二次确认页都支持长按隐藏
        // （二次确认页是嵌套预制体 ContinueUI，仍在 FailGameScreen 根节点下，隐藏根 CanvasGroup 即可一起隐藏）
        EnterLongPressHidden();
    }

    /// <summary>当前指针位置（触摸/鼠标都兼容）</summary>
    private static Vector2 GetPointerPosition()
    {
        if (Input.touchCount > 0) return Input.GetTouch(0).position;
        return Input.mousePosition;
    }

    private void EnterLongPressHidden()
    {
        if (_isHiddenByLongPress) return;

        EnsureLongPressSupport();
        if (_canvasGroup == null) return;

        _isHiddenByLongPress = true;
        _canvasGroup.alpha = 0f;   // 视觉隐藏；blocksRaycasts 保持 true，防止误触棋盘
        EventDispatcher.instance.TriggerUpdateLayerCoin(false, true);
        EventDispatcher.instance.TriggerHighlightHeaderUI(false);

        LogFailGame("长按空白处 → 隐藏复活弹窗");
    }

    private void EndLongPress()
    {
        _isPressing = false;
        _pressStartTime = -1f;

        if (!_isHiddenByLongPress) return;

        _isHiddenByLongPress = false;
        ShowSelfAfterLongPress();

        LogFailGame("松手 → 恢复复活弹窗");
    }

    /// <summary>把弹窗透明度恢复为 1（松手 / 关窗时调用）</summary>
    private void ShowSelfAfterLongPress()
    {
        EnsureLongPressSupport();
        if (_canvasGroup != null) _canvasGroup.alpha = 1f;

        // ★ 长按取消（松手）后要把顶栏恢复成「失败弹窗打开时」的样子：
        //   EnterLongPressHidden 里关掉了金币层（TriggerUpdateLayerCoin(false, ...)）和蝶蛹高亮
        //   （TriggerHighlightHeaderUI(false)），只把弹窗 alpha 拉回来是不够的 ——
        //   顶栏的金币/蝶蛹会一直不显示。这里按 OnEnable 的同一组参数重放一次：
        //   TriggerUpdateLayerCoin(true, true, false, true) + TriggerHighlightHeaderUI(true)。
        EventDispatcher.instance.TriggerUpdateLayerCoin(true, true, false, true);
        EventDispatcher.instance.TriggerHighlightHeaderUI(true);
    }

    /// <summary>无任何前置状态地复位（打开 / 关闭弹窗时调用）</summary>
    private void ResetLongPressState()
    {
        _isPressing = false;
        _pressStartTime = -1f;
        _isHiddenByLongPress = false;
        EnsureLongPressSupport();
        if (_canvasGroup != null) _canvasGroup.alpha = 1f;
    }
}