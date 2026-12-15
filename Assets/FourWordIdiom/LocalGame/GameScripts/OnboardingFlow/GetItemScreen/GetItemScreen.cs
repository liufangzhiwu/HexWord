using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using Middleware;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class GetItemScreen : UIWindow, IBackGestureClosePanel
{
    [SerializeField] private Button closeBtn; // 关闭按钮
    [SerializeField] private List<Button> pointBtns; // 页面按钮模板（只用 [0] 实例化）
    [SerializeField] private Text title; // 音效文本显示
    [SerializeField] private Text tips; // 语言选择文本显示
    [SerializeField] private Transform AdsCanUseTable; 
    [SerializeField] private Text AdsUseCountText; 
    [SerializeField] private Image AwardIcon; // 语言选择文本显示
    [SerializeField] private Image adsloading;
    [SerializeField] private Image adsIcon;
    [SerializeField] private Button ClaimGoldBtn;
    [SerializeField] private Button ClaimAdsBtn;

    /// <summary>礼包 Prefab（普通礼包用；运行时会被复制到 scrollRect.content 下）</summary>
    [SerializeField] private GiftTable giftTable;
    /// <summary>左侧礼包 Prefab（LuckyBag1 / LuckyBag2 用；样式与普通礼包不同）</summary>
    [SerializeField] private GiftTable gftLeftTable;

    [SerializeField] private ScrollRect scrollRect;
    [SerializeField] private Transform pointTransform;
    [SerializeField] private Transform tipEffectTransform;
    [SerializeField] private Transform rocketEffectTransform;

    [Header("购买数量（AddBuyTable）")]
    /// <summary>数量整块（含 - / 数量 / +）。未绑定时按子节点名 AddBuyTable 自动查找</summary>
    [SerializeField] private Transform addBuyTable;
    [SerializeField] private Button reduceBuyBtn;
    [SerializeField] private Button addBuyBtn;
    [SerializeField] private Text buyCountText;
    /// <summary>「支付按钮总价 &gt; 持有金币」时的文字颜色</summary>
    [SerializeField] private Color notEnoughGoldColor = new Color(1f, 0.235f, 0.235f, 1f);

    [Header("道具折扣角标（ClaimGoldBtn 下，未绑定时按节点名兜底）")]
    /// <summary>折扣角标整块：ClaimGoldBtn/discountobj。折扣未生效时必须隐藏。</summary>
    [SerializeField] private GameObject discountObj;
    /// <summary>原价文本：ClaimGoldBtn/oldprice（节点自带删除线 Image，文本直接挂在该节点上）。</summary>
    [SerializeField] private Text oldPriceText;
    /// <summary>角标文案：ClaimGoldBtn/discountobj/discountText，内容按折扣系数换算成「X折」。</summary>
    [SerializeField] private Text discountText;

    /// <summary>支付按钮里的金币数字（原逻辑用 GetComponentInChildren&lt;Text&gt; 取）</summary>
    private Text _goldCostText;
    private Color _goldCostNormalColor = Color.white;

    /// <summary>price 节点（ClaimGoldBtn/price）的 RectTransform：折扣角标显隐时要切换它的 Y 坐标。</summary>
    private RectTransform _priceRect;
    /// <summary>
    /// price 节点的 Y 坐标（相对锚点，预制体原值 7）：
    ///   无折扣 / 角标隐藏 → 7；折扣态（角标亮、显示折后价）→ -15。
    /// </summary>
    private const float PriceYNormal = 7f;
    private const float PriceYDiscount = -15f;
    private bool _reduceBuyBound;
    private bool _addBuyBound;

    /// <summary>本次弹窗内的购买数量</summary>
    private int _buyCount = 1;
    /// <summary>进入弹窗时初始化得到的数量（默认数量）。用于「金币不足」是否标红：
    /// 默认 1 → 即使总价 &gt; 金币也保持白色；默认 &gt; 1 且总价 &gt; 金币才标红。</summary>
    private int _initBuyCount = 1;
    /// <summary>本次是否展示数量 UI（火箭恒为 true；灯泡看金币 &gt; 2P）</summary>
    private bool _showBuyCount;
    /// <summary>本次打开时道具折扣是否生效（生效：数量回 1、首件折后价、加购原价）</summary>
    private bool _discountActive;
    /// <summary>当前道具 ID（102 灯泡 / 104 火箭）与单价（原价）</summary>
    private int _toolId;
    private int _unitPrice;
    /// <summary>折扣生效时的首件单价</summary>
    private int _firstUnitPrice;
    /// <summary>玩家主动改过数量 → 关闭时落盘</summary>
    private bool _buyCountDirty;
    /// <summary>金币快照：弹窗开着时去动态商店买金币回来，要重算价格颜色 / 显示形态</summary>
    private int _lastGoldSnapshot = -1;
    /// <summary>上一次角标显示态：null=尚未判定（每次打开弹窗重置），用于只在状态变化时打 [折扣] 日志</summary>
    private bool? _lastDiscountMarkShown;

    public static LimitRewordType limitRewordType;

    [Header("翻页设置")]
    /// <summary>吸附动画时长（秒）。越短越快，推荐 0.15 ~ 0.3</summary>
    public float snapDuration = 0.2f;
    /// <summary>吸附曲线的平滑度：0=纯匀速（线性），1=强烈缓入缓出</summary>
    [Range(0f, 1f)] public float snapSmoothness = 0.6f;
    /// <summary>拖动速度阈值：低于该值时认为"拖动结束"</summary>
    public float stopVelocityThreshold = 50f;

    private float[] pagePositions;
    private float targetPosition;
    private bool isSnapping;
    private bool wasDragging;
    private int pageCount;
    private float pageWidth;

    // —— 吸附动画状态 ——
    private float snapStartPos;   // 吸附起点（归一化）
    private float snapTimer;      // 吸附已进行时长

    private float dragStartPosition; // 记录拖动开始时的位置
    private bool isDragStartRecorded = false; // 是否已记录拖动起始点
    private int currentPageIndex; // 当前页面索引

    private string eventDes;
    public static string targetWord; // 🌟 新增：用于存储当前目标词组

    /// <summary>当前道具的主礼包（取推荐位第一个，供其他逻辑兼容使用）</summary>
    private ShopDataItem shopDataItem;

    /// <summary>曝光时刻快照（金币 / 灯泡 / 火箭），用于关闭时判定「曝光未付费」F+3。
    /// 需求口径是「曝光那一刻玩家金币&lt;80 且灯泡、火箭=0」，不能在关闭时才取实时值。</summary>
    private int _exposureGold;
    private int _exposureBulbCount;
    private int _exposureRocketCount;

    /// <summary>本次实例化的 GiftTable 列表（每次打开重新生成）</summary>
    private readonly List<GiftTable> _giftTableInstances = new List<GiftTable>();

    /// <summary>运行时动态生成的页面按钮（每次刷新礼包时重建）</summary>
    private readonly List<Button> _runtimePointBtns = new List<Button>();

    /// <summary>[Shop] 标签日志</summary>
    private void LogGetItem(string message)
    {
        Debug.Log($"[Shop][GetItemScreen] {message}");
    }

    // ======================= 生命周期 =======================

    protected override void OnEnable()
    {
        base.OnEnable();

        // ★ 金币栏必须和弹窗同帧出现：
        //   关卡内 HeaderSection 是被隐藏的（进关时 HidePanel 掉了），打开道具弹窗会把它重新显示出来，
        //   而它默认播的 Top 状态速度是 0.6（0.333s 的 clip 被拉到 0.56s），金币栏就跟着整条顶栏慢慢滑下来。
        //   这里用 ShowPanelImmediate 跳过顶栏入场动画，让金币栏和弹窗同一帧到位。
        if (SystemManager.Instance.PanelIsShowing(PanelType.ChessPlayArea)
            || SystemManager.Instance.PanelIsShowing(PanelType.HexGamePlayArea)
            || SystemManager.Instance.PanelIsShowing(PanelType.GamePlayArea))
        {
            SystemManager.Instance.ShowPanelImmediate(PanelType.HeaderSection);
        }

        EventDispatcher.instance.TriggerUpdateLayerCoin(true, true, false, true);

        _buyCountDirty = false; // 每次打开重置「数量已改」标记（记忆本身在 UserData 里）
        InitUI();
        AudioManager.Instance.PlaySoundEffect("ShowUI");

        // ★ 每次打开道具弹窗重置购买标记，用于关闭时判定「曝光未付费」（C-RECO-04 F+3）
        //   payinvoked：本次曝光是否拉起过收银台；payfailapplied：本次曝光里 +5 是否真的加上了。
        //   两个标记一起决定关闭时那笔 +3 要不要跟随「取消」事件豁免 30 秒节流。
        if (ShopManager.shopManager != null)
        {
            ShopManager.shopManager.paysuccess = false;
            ShopManager.shopManager.payinvoked = false;
            ShopManager.shopManager.payfailapplied = false;
        }

        // ★ 曝光快照：F+3 的判定口径是"曝光这一刻"的金币 / 道具持有数。
        //   如果等到关闭时再取实时值，玩家在弹窗内看广告领了金币（≥80）就会被误判为不满足条件，
        //   这次未付费曝光就漏记了。这里在弹窗打开时抓一次，关闭时原样带回。
        UserData userData = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        _exposureGold = userData != null ? userData.Gold : 0;
        _exposureBulbCount = GetToolCount(userData, 102);   // 提示灯（灯泡）
        _exposureRocketCount = GetToolCount(userData, 104); // 火箭（自动完成）
    }

    private static int GetToolCount(UserData userData, int toolId)
    {
        if (userData == null || userData.toolInfo == null) return 0;
        ToolInfo info;
        return userData.toolInfo.TryGetValue(toolId, out info) && info != null ? info.count : 0;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        targetWord = ""; // 🌟 每次关闭弹窗清空目标词
        // 商店活动礼包：关闭（未弹出过则内部直接返回）
        AnalyticMgr.ShopActivityClose();
        ClaimGoldBtn.interactable = true;
        closeBtn.interactable = true;
        EventDispatcher.instance.TriggerChangeGoldUI(0, true);
        EventDispatcher.instance.TriggerUpdateLayerCoin(false, true, false);

        if (SystemManager.Instance.PanelIsShowing(PanelType.ChessPlayArea))
        {
            SystemManager.Instance.HidePanel(PanelType.HeaderSection);
        }

        // 清理本次生成的礼包表
        ClearGiftTables();

        // ★ 购买数量记忆落盘（只记玩家主动点 +/- 的最后一次；系统降档不写）
        if (_buyCountDirty)
        {
            _buyCountDirty = false;
            if (GameDataManager.Instance != null) GameDataManager.Instance.CommitGameData();
        }

        // 清理运行时页面按钮
        ClearRuntimePagePoints();

        // 复位吸附状态，防止下次打开时残留
        isSnapping = false;
        wasDragging = false;
        isDragStartRecorded = false;
    }

    protected override void InitializeUIComponents()
    {
        closeBtn.AddClickAction(Close);
        ClaimAdsBtn.AddClickAction(ClickClaimBtn);
        ClaimGoldBtn.AddClickAction(ClickClaimGoldBtn);

        // ★ 购买数量 UI：优先用 Prefab 绑定，未绑定时按节点名兜底
        ResolveBuyCountRefs();
        TryBindBuyCountButtons();

        // 记录支付按钮金币数字的原始颜色，用于「金币不足变红」后恢复
        // ★ 20261214：ClaimGoldBtn 下新增了 oldprice / discountobj/discountText 两个 Text，
        //   GetComponentInChildren<Text> 取到的第一个 Text 不再保证是价格文本（可能拿到原价或「X折」），
        //   改成按节点名 price 精确取，找不到再走排除法兜底。
        if (ClaimGoldBtn != null)
        {
            _goldCostText = ResolveGoldCostText();
            if (_goldCostText != null) _goldCostNormalColor = _goldCostText.color;
        }

        // ★ 折扣角标：预制体上默认是显示的，这里先按「无折扣」刷一次，避免打开弹窗就露出「X折 / 原价」
        ResolveDiscountRefs();
        RefreshDiscountMark();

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

    // ======================= 页面按钮 =======================

    /// <summary>
    /// 点击页面按钮：滚动到对应的礼包页。
    /// </summary>
    private void OnPagePointClicked(int index)
    {
        if (index < 0 || index >= pageCount)
        {
            LogGetItem($"OnPagePointClicked 忽略: index={index}, pageCount={pageCount}");
            return;
        }

        LogGetItem($"点击页面按钮 index={index}, 当前页={currentPageIndex}");

        if (index == currentPageIndex && !isSnapping)
        {
            // 已在目标页，无需再滚
            return;
        }

        ScrollToPage(index);
        UpdatePagePointState();
    }

    /// <summary>
    /// 根据礼包数量重建页面按钮：
    ///  - 用 pointBtns[0] 作为模板，实例化 count 个到 pointTransform 下；
    ///  - 每个按钮绑定 OnPagePointClicked(index)；
    ///  - count > 1 时显示 pointTransform，否则隐藏。
    /// </summary>
    private void RebuildPagePoints(int count)
    {
        ClearRuntimePagePoints();

        if (pointBtns == null || pointBtns.Count == 0 || pointBtns[0] == null)
        {
            LogGetItem("RebuildPagePoints 跳过: pointBtns 模板未配置");
            return;
        }
        if (pointTransform == null)
        {
            LogGetItem("RebuildPagePoints 跳过: pointTransform 未配置");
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

        LogGetItem($"页面按钮重建: count={count}, pointTransform={(showPoint ? "显示" : "隐藏")}");
    }

    /// <summary>清理运行时动态生成的页面按钮。</summary>
    private void ClearRuntimePagePoints()
    {
        for (int i = _runtimePointBtns.Count - 1; i >= 0; i--)
        {
            if (_runtimePointBtns[i] != null)
                Destroy(_runtimePointBtns[i].gameObject);
        }
        _runtimePointBtns.Clear();
    }

    /// <summary>
    /// 刷新页面按钮的显示与选中状态：
    ///  - 超出礼包数量的按钮 → 整体隐藏；
    ///  - 当前页按钮 → 第 0 个子对象显示（选中态）；
    ///  - 其他按钮 → 第 0 个子对象隐藏（未选中态）。
    /// </summary>
    private void UpdatePagePointState()
    {
        for (int i = 0; i < _runtimePointBtns.Count; i++)
        {
            Button btn = _runtimePointBtns[i];
            if (btn == null) continue;

            bool shouldShow = i < pageCount;
            if (btn.gameObject.activeSelf != shouldShow)
                btn.gameObject.SetActive(shouldShow);

            if (!shouldShow) continue;

            bool isSelected = (i == currentPageIndex);
            if (btn.transform.childCount > 0)
            {
                Transform selectedChild = btn.transform.GetChild(0);
                if (selectedChild.gameObject.activeSelf != isSelected)
                    selectedChild.gameObject.SetActive(isSelected);
            }

            btn.interactable = true;
        }
    }

    // ======================= 初始化 UI =======================

    private void InitUI()
    {
        ClaimAdsBtn.GetComponentInChildren<Text>().text = "免费";
        adsloading.gameObject.SetActive(false);
        adsIcon.gameObject.SetActive(true);
        scrollRect.horizontal = false;

        // ★ 价格文本节点：ClaimGoldBtn 下新增 oldprice / discountobj 后，
        //   GetComponentInChildren<Text> 可能取到原价或「X折」，这里统一按名字解析一次并复用
        if (_goldCostText == null) _goldCostText = ResolveGoldCostText();

        shopDataItem = null;
        // ★ 数量模式标记先复位：RefreshAdsUseCountUI 会读它决定视频按钮显隐，
        //   若沿用上次打开的值，灯泡从「数量」切回「视频点」时会漏掉视频按钮。
        _showBuyCount = false;

        RectTransform rectTransform = AwardIcon.GetComponent<RectTransform>();
        tipEffectTransform.gameObject.SetActive(false);
        rocketEffectTransform.gameObject.SetActive(false);

        switch (limitRewordType)
        {
            case LimitRewordType.Coins:
                break;
            case LimitRewordType.Butterfly:
                AwardIcon.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("UI_Icon_Butterfly");
                break;
            case LimitRewordType.Tipstool: // 提示灯道具
                title.text = MultilingualManager.Instance.GetString("ItemName01", "pingzi");
                tips.text = MultilingualManager.Instance.GetString("ItemDes01", "pingzi");
                UpdateCliamBtn(true);
                if (_goldCostText != null)
                    _goldCostText.text = GameDataManager.Instance.UserData.toolInfo[102].cost.ToString();
                AwardIcon.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("tipicon");                eventDes = title.text + "弹窗广告";
                rectTransform.sizeDelta = new Vector2(310, 310);
                scrollRect.horizontal = true;
                tipEffectTransform.gameObject.SetActive(true);
                break;
            case LimitRewordType.AutoComplete: // 火箭道具
                UpdateCliamBtn(false);
                title.text = MultilingualManager.Instance.GetString("ItemName02", "pingzi");
                tips.text = MultilingualManager.Instance.GetString("ItemDes02", "pingzi");
                if (_goldCostText != null)
                    _goldCostText.text = GameDataManager.Instance.UserData.toolInfo[104].cost.ToString();
                AwardIcon.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("rocket");
                rectTransform.sizeDelta = new Vector2(460, 460);
                eventDes = title.text + "弹窗广告";
                rocketEffectTransform.gameObject.SetActive(true);
                if (AuditConfig.IsAuditOpen)
                {
                    scrollRect.horizontal = true;
                }
                break;
        }

        // 广告位展示：仅提示灯/火箭这类有激励视频的点位才上报
        if (!string.IsNullOrEmpty(eventDes))
        {
            AnalyticMgr.VideoAdShow(eventDes);
        }

        // 刷新礼包表（提示灯/火箭按配置数量生成）
        RefreshGiftTables();

        // 刷新「广告剩余可用次数」显示（仅提示灯道具）
        RefreshAdsUseCountUI();

        // ★ 购买数量（必须在 RefreshAdsUseCountUI 之后：数量模式下要压掉视频按钮与次数文本）
        InitBuyCountUI();
    }

    // ======================= 广告剩余可用次数显示 =======================

    /// <summary>
    /// 刷新「视频剩余次数 / 每关上限」显示（仅提示灯/灯泡道具），X/a 显示在道具按钮下方。
    /// - a = cypz_Mechanics 表 PropVideoTimes 的灯泡位（如 5_3_5 里的 5，每关初始 X=a，换关刷新）；
    /// - X = a - 本关已看完的激励视频数（只有真广告播完才 -1，假失败不占次数，持久化在 UserData.adLimit）；
    /// - X=0 时：视频按钮隐藏，次数文本（X/a）一并隐藏，金币按钮由父级 HorizontalLayoutGroup 自动居中。
    /// </summary>
    private void RefreshAdsUseCountUI()
    {
        if (limitRewordType != LimitRewordType.Tipstool || ShopManager.shopManager == null)
        {
            if (AdsCanUseTable != null) AdsCanUseTable.gameObject.SetActive(false);
            return;
        }

        // 数量模式：视频按钮 / 次数文本整体让位给「- 数量 +」
        if (_showBuyCount)
        {
            if (AdsCanUseTable != null) AdsCanUseTable.gameObject.SetActive(false);
            if (ClaimAdsBtn != null) ClaimAdsBtn.gameObject.SetActive(false);
            return;
        }

        int total = ShopManager.shopManager.GetToolVideoTotalLimit(LimitRewordType.Tipstool);
        int remain = ShopManager.shopManager.GetToolVideoRemainCount(LimitRewordType.Tipstool);
        bool exhausted = ShopManager.shopManager.IsToolVideoExhausted(LimitRewordType.Tipstool);

        // X=0 → 次数文本一并隐藏（不再显示 0/a）
        if (AdsCanUseTable != null)
        {
            AdsCanUseTable.gameObject.SetActive(total >= 0 && !exhausted);
            if (total >= 0 && AdsUseCountText != null)
                AdsUseCountText.text = $"{remain}/{total}";
        }

        // X=0 → 视频按钮隐藏（金币按钮居中由布局组负责）
        if (ClaimAdsBtn != null)
            ClaimAdsBtn.gameObject.SetActive(!exhausted);
    }

    // ======================= 购买数量（AddBuyTable） =======================

    /// <summary>
    /// 解析数量 UI 引用：优先用 Prefab 上绑定的字段；未绑定时按 AddBuyTable / count / reduceBtn / addBtn
    /// 的固定节点名兜底（预制体里已按该命名搭好，无需改 Prefab）。
    /// </summary>
    private void ResolveBuyCountRefs()
    {
        if (addBuyTable == null)
        {
            // 实际层级是 GetItemScreen/UIBase/buttons/AddBuyTable，不能只用直接子节点查找
            Transform node = FindDeepChild(transform, "AddBuyTable");
            if (node != null) addBuyTable = node;
        }

        if (addBuyTable == null)
        {
            LogGetItem("未找到 AddBuyTable 节点，购买数量功能不启用");
            return;
        }

        if (buyCountText == null)
        {
            Transform node = addBuyTable.Find("count");
            if (node != null) buyCountText = node.GetComponent<Text>();
        }
        if (reduceBuyBtn == null)
        {
            Transform node = addBuyTable.Find("reduceBtn");
            if (node != null) reduceBuyBtn = node.GetComponent<Button>();
        }
        if (addBuyBtn == null)
        {
            Transform node = addBuyTable.Find("addBtn");
            if (node != null) addBuyBtn = node.GetComponent<Button>();
        }
    }

    /// <summary>给 +/- 按钮挂点击（引用晚于 InitializeUIComponents 才解析出来时，由 InitBuyCountUI 补挂）。</summary>
    private void TryBindBuyCountButtons()
    {
        if (!_reduceBuyBound && reduceBuyBtn != null)
        {
            _reduceBuyBound = true;
            reduceBuyBtn.AddClickAction(OnClickReduceBuyCount);
        }
        if (!_addBuyBound && addBuyBtn != null)
        {
            _addBuyBound = true;
            addBuyBtn.AddClickAction(OnClickAddBuyCount);
        }
    }

    /// <summary>按名字递归查找子节点（含未激活），用于未在 Prefab 上绑定引用时的兜底。</summary>
    private static Transform FindDeepChild(Transform root, string childName)
    {
        if (root == null) return null;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].name == childName) return all[i];
        }
        return null;
    }

    // ======================= 道具折扣角标（ClaimGoldBtn/discountobj、oldprice） =======================

    /// <summary>
    /// 支付按钮上的价格文本：优先按节点名 ClaimGoldBtn/price 精确取。
    /// 找不到时再走排除法（跳过 oldprice 与 discountobj/discountText），避免拿到原价或「X折」。
    /// </summary>
    private Text ResolveGoldCostText()
    {
        if (ClaimGoldBtn == null) return null;

        Transform price = ClaimGoldBtn.transform.Find("price");
        if (price != null)
        {
            _priceRect = price as RectTransform;
            Text t = price.GetComponent<Text>();
            if (t != null) return t;
        }

        Text[] all = ClaimGoldBtn.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;
            Transform node = all[i].transform;
            if (node.name == "oldprice" || node.name == "discountText") continue;
            if (node.parent != null && node.parent.name == "discountobj") continue;
            return all[i];
        }
        return null;
    }

    /// <summary>
    /// 解析折扣角标引用：discountobj / oldprice / discountobj/discountText。
    /// 预制体上没挂引用时按节点名兜底，两者都没有就静默跳过（不影响弹窗其它逻辑）。
    /// </summary>
    private void ResolveDiscountRefs()
    {
        if (ClaimGoldBtn == null) return;

        if (discountObj == null)
        {
            Transform node = ClaimGoldBtn.transform.Find("discountobj");
            if (node != null) discountObj = node.gameObject;
        }

        if (oldPriceText == null)
        {
            Transform node = ClaimGoldBtn.transform.Find("oldprice");
            if (node != null) oldPriceText = node.GetComponent<Text>();
        }

        if (discountText == null)
        {
            Transform node = ClaimGoldBtn.transform.Find("discountobj/discountText");
            if (node != null) discountText = node.GetComponent<Text>();
        }
    }

    /// <summary>
    /// 折扣此刻是否仍然生效：_discountActive 是打开弹窗时的快照，
    /// 弹窗开启期间玩家可能通过广告白拿道具而把折扣消费掉，成交价必须按实时态算，
    /// 否则会继续按折后价卖（少收金币）。
    /// </summary>
    private bool DiscountActiveNow
    {
        get
        {
            if (!_discountActive) return false;
            ShopManager shop = ShopManager.shopManager;
            return shop != null && shop.IsToolDiscountActive(limitRewordType);
        }
    }

    /// <summary>
    /// 刷新折扣角标与原价：
    ///   折扣生效 → 亮 discountobj、oldprice 显示划线原价（数量 n 时为 n×原价，与支付总价同基准）；
    ///   未生效  → 两者都隐藏（预制体默认是显示的，不隐藏会一直露着）。
    /// 折扣在弹窗打开期间被消费（例如走广告白拿）时，这里也会自动熄灭。
    /// </summary>
    private void RefreshDiscountMark(int count = 1, bool logDecision = true)
    {
        ResolveDiscountRefs();

        bool show = DiscountActiveNow;

        ShopManager shop = ShopManager.shopManager;
        float rate = shop != null ? shop.ToolDiscountRate : 1f;
        // 系数 >= 1 等于没打折，不亮角标（避免出现「10折」）
        if (show && rate >= 0.999f) show = false;

        // —— [折扣] 日志：只在角标显隐状态变化时输出一次，说明出现 / 不出现的原因 ——
        if (logDecision && (!_lastDiscountMarkShown.HasValue || _lastDiscountMarkShown.Value != show))
        {
            _lastDiscountMarkShown = show;
            string propName = limitRewordType == LimitRewordType.Tipstool ? "灯泡" : "火箭";
            if (show)
            {
                int origin = _unitPrice > 0 ? _unitPrice : GetCurrentToolCost();
                Debug.Log($"[折扣]{propName}折扣角标出现（道具弹窗）：{BuildDiscountLabel(rate)}，原价={origin}，首件折后价={_firstUnitPrice}，数量={Mathf.Max(1, count)}");
            }
            else
            {
                string reason;
                if (!_discountActive)
                    reason = shop != null
                        ? "打开弹窗时无折扣生效：" + shop.GetToolDiscountInactiveReason(limitRewordType)
                        : "打开弹窗时无折扣生效：ShopManager 为空";
                else if (rate >= 0.999f)
                    reason = $"折扣系数={rate:0.##} ≥ 1，没有折扣力度";
                else if (shop == null)
                    reason = "ShopManager 为空";
                else
                    reason = "弹窗打开期间折扣失效：" + shop.GetToolDiscountInactiveReason(limitRewordType);
                Debug.Log($"[折扣]{propName}折扣角标未出现（道具弹窗）：{reason}");
            }
        }

        if (discountObj != null) discountObj.SetActive(show);

        if (oldPriceText != null)
        {
            oldPriceText.gameObject.SetActive(show);
            if (show)
            {
                int origin = _unitPrice > 0 ? _unitPrice : GetCurrentToolCost();
                oldPriceText.text = (origin * Mathf.Max(1, count)).ToString();
            }
        }

        if (show && discountText != null)
            discountText.text = BuildDiscountLabel(rate);

        // ★ 价格位置跟随折扣态切换（视觉稿）：角标亮 / 折后价 → price.y = -15；角标灭 / 原价 → price.y = 7
        //   只改 Y，保留 X（预制体原值 x=114.81701），锚点居中、scale=1，直接用 anchoredPosition
        RectTransform priceRect = ResolvePriceRect();
        if (priceRect != null)
        {
            float targetY = show ? PriceYDiscount : PriceYNormal;
            Vector2 pos = priceRect.anchoredPosition;
            if (!Mathf.Approximately(pos.y, targetY))
            {
                pos.y = targetY;
                priceRect.anchoredPosition = pos;
            }
        }
    }

    /// <summary>解析 price 节点的 RectTransform（未在 ResolveGoldCostText 里解析到时兜底按名查找）。</summary>
    private RectTransform ResolvePriceRect()
    {
        if (_priceRect != null) return _priceRect;
        if (ClaimGoldBtn == null) return null;
        Transform price = ClaimGoldBtn.transform.Find("price");
        if (price != null) _priceRect = price as RectTransform;
        return _priceRect;
    }

    /// <summary>折扣系数 → 「X折」文案（0.5 → 5折，0.85 → 8.5折）。</summary>
    private static string BuildDiscountLabel(float rate)
    {
        float zhe = Mathf.Clamp(rate, 0.01f, 1f) * 10f;
        if (Mathf.Abs(zhe - Mathf.Round(zhe)) < 0.05f)
            return $"{Mathf.RoundToInt(zhe)}折";
        return $"{zhe:0.#}折";
    }

    /// <summary>
    /// 初始化购买数量：
    ///   1. 火箭（AutoComplete）恒显示数量；
    ///   2. 灯泡（Tipstool）仅在「持有金币 &gt; 2P」时显示，否则保持原来的视频点；
    ///   3. 折扣生效时数量强制回 1（玩家记忆不生效，也不写回）；
    ///   4. 非折扣时读玩家记忆 n，并按金币降档：n = min(n, ⌊X/P⌋)，最小 1。
    /// </summary>
    private void InitBuyCountUI()
    {
        _showBuyCount = false;
        _discountActive = false;
        _lastDiscountMarkShown = null;   // 每次打开弹窗重新判定，保证首次 [折扣] 日志一定输出
        // 先按「无折扣」刷一次：预制体上角标 / 原价默认是显示的，任何分支提前 return 都不能漏掉这一步
        // 这次只是按默认态复位（此时 _discountActive 还没算出来），不打 [折扣] 日志，避免误报「未出现」
        RefreshDiscountMark(1, false);
        _buyCount = UserData.ToolBuyCountDefault;
        _initBuyCount = UserData.ToolBuyCountDefault;

        if (limitRewordType != LimitRewordType.Tipstool && limitRewordType != LimitRewordType.AutoComplete)
        {
            if (addBuyTable != null) addBuyTable.gameObject.SetActive(false);
            return;
        }

        ResolveBuyCountRefs();
        TryBindBuyCountButtons();

        UserData userData = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        if (userData == null) return;

        _lastGoldSnapshot = userData.Gold;

        _toolId = limitRewordType == LimitRewordType.Tipstool ? 102 : 104;

        ToolInfo toolInfo = null;
        if (userData.toolInfo != null) userData.toolInfo.TryGetValue(_toolId, out toolInfo);
        _unitPrice = toolInfo != null ? Mathf.Max(1, toolInfo.cost) : 0;

        _discountActive = ShopManager.shopManager != null
                          && ShopManager.shopManager.IsToolDiscountActive(limitRewordType);
        _firstUnitPrice = _discountActive
            ? ShopManager.shopManager.GetToolDiscountPrice(_unitPrice)
            : _unitPrice;

        // ★ 展示规则：火箭恒显示；灯泡严格「金币 > 2P」才显示
        _showBuyCount = limitRewordType == LimitRewordType.AutoComplete
                        || userData.Gold > 2 * _unitPrice;

        if (addBuyTable != null) addBuyTable.gameObject.SetActive(_showBuyCount);

        // 数量模式压掉视频按钮 / 视频次数（两者互斥）
        if (_showBuyCount)
        {
            if (ClaimAdsBtn != null) ClaimAdsBtn.gameObject.SetActive(false);
            if (AdsCanUseTable != null) AdsCanUseTable.gameObject.SetActive(false);
        }

        if (!_showBuyCount)
        {
            RefreshGoldCostText(1);
            LogGetItem($"购买数量：不展示（gold={userData.Gold}, P={_unitPrice}, 需 gold>2P）");
            return;
        }

        // ★ 折扣生效：数量回到 1，玩家上次的数量设置本次不生效（也不覆盖记忆）
        if (_discountActive)
        {
            _initBuyCount = 1;
            SetBuyCount(1, false);
            RefreshDiscountMark(1);   // 亮角标 + 原价（SetBuyCount 内部刷新会先跑，这里再兜一次）
            LogGetItem($"购买数量：折扣生效，数量=1（首件 {_firstUnitPrice} / 原价 {_unitPrice}，角标={BuildDiscountLabel(ShopManager.shopManager != null ? ShopManager.shopManager.ToolDiscountRate : 1f)}）");
            return;
        }

        int saved = userData.GetToolBuyCount(_toolId);
        int count = saved;

        // ★ 金币不够一次性买 n 个 → 降到能买得起的最大数量，最小 1
        if (_unitPrice > 0)
        {
            int affordable = userData.Gold / _unitPrice;
            if (count > affordable) count = affordable;
        }
        count = Mathf.Clamp(count, 1, UserData.ToolBuyCountMax);

        _initBuyCount = count;
        SetBuyCount(count, false);
        LogGetItem($"购买数量：记忆={saved}, 金币={userData.Gold}, P={_unitPrice}, 实际={count}");
    }

    /// <summary>设置数量并刷新文本 / 按钮态 / 支付金额；save=true 表示玩家主动操作，需要写记忆。</summary>
    private void SetBuyCount(int count, bool save)
    {
        _buyCount = Mathf.Clamp(count, 1, UserData.ToolBuyCountMax);

        if (buyCountText != null) buyCountText.text = _buyCount.ToString();
        if (reduceBuyBtn != null) reduceBuyBtn.interactable = _buyCount > 1;
        if (addBuyBtn != null) addBuyBtn.interactable = _buyCount < UserData.ToolBuyCountMax;

        RefreshGoldCostText(_buyCount);

        if (save)
        {
            GameDataManager.Instance?.UserData?.SetToolBuyCount(_toolId, _buyCount);
            _buyCountDirty = true;
        }
    }

    /// <summary>支付按钮金额 = 购买数量 × 单价（折扣生效时首件折后价、其余按原价），不足则变红。</summary>
    private void RefreshGoldCostText(int count)
    {
        if (_goldCostText == null && ClaimGoldBtn != null)
            _goldCostText = ResolveGoldCostText();   // 不能用 GetComponentInChildren：会先取到 oldprice / discountText

        // 划线原价跟着数量 / 金币一起刷（金币变化时价格文本会重刷，这里顺带同步）
        RefreshDiscountMark(count);

        if (_goldCostText == null) return;

        int total = GetTotalCost(count);
        _goldCostText.text = total.ToString();

        int gold = GameDataManager.Instance != null ? GameDataManager.Instance.UserData.Gold : 0;
        // ★ 标红条件（20261205 调整）：
        //   - 进入时默认数量 > 1 且总价 > 金币 → 红；
        //   - 默认数量 = 1 时不标红；但玩家点「+」把数量加到超过默认值后再超金币 → 红。
        bool notEnough = _showBuyCount && (_initBuyCount > 1 || _buyCount > _initBuyCount) && total > gold;
        _goldCostText.color = notEnough ? notEnoughGoldColor : _goldCostNormalColor;
    }

    /// <summary>本次支付总额：折扣生效 = 首件折后价 + (n-1)×原价；否则 = n×原价。</summary>
    private int GetTotalCost(int count)
    {
        count = Mathf.Max(1, count);
        int origin = _unitPrice > 0 ? _unitPrice : GetCurrentToolCost();

        if (DiscountActiveNow)
            return _firstUnitPrice + (count - 1) * origin;

        return count * origin;
    }

    /// <summary>取当前弹窗对应道具的配置单价（数量 UI 未初始化时的兜底）。</summary>
    private int GetCurrentToolCost()
    {
        UserData userData = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        if (userData == null || userData.toolInfo == null) return 0;

        int toolId = limitRewordType switch
        {
            LimitRewordType.Tipstool => 102,
            LimitRewordType.AutoComplete => 104,
            LimitRewordType.ReStartTool => 105,
            _ => 102
        };

        return userData.toolInfo.TryGetValue(toolId, out ToolInfo info) && info != null ? info.cost : 0;
    }

    private void OnClickAddBuyCount()
    {
        if (!_showBuyCount) return;
        SetBuyCount(_buyCount + 1, true);
    }

    private void OnClickReduceBuyCount()
    {
        if (!_showBuyCount) return;
        SetBuyCount(_buyCount - 1, true);
    }

    // ======================= 礼包表生成 =======================

    private int GetGiftTableCountForType(LimitRewordType type)
    {
        switch (type)
        {
            case LimitRewordType.Tipstool: // 提示灯
                if (AuditConfig.IsAuditOpen)
                {
                    return ShopManager.shopManager.GetBulbBoxCount();
                }
                return 3;
            default:
                if (AuditConfig.IsAuditOpen)
                {
                    return ShopManager.shopManager.GetBulbBoxCount();
                }
                return 1;
        }
    }

    private List<ShopDataItem> GetRecommendPacksForCurrentTool()
    {
        if (ShopManager.shopManager == null)
        {
            LogGetItem("ShopManager 未初始化，跳过礼包获取");
            return new List<ShopDataItem>();
        }

        switch (limitRewordType)
        {
            case LimitRewordType.Tipstool:
                return ShopManager.shopManager.GetRecommendPacks(ShopManager.RecommendSlot.Bulb);
            case LimitRewordType.AutoComplete:
                return ShopManager.shopManager.GetRecommendPacks(ShopManager.RecommendSlot.Rocket);
            default:
                return new List<ShopDataItem>();
        }
    }

    /// <summary>
    /// 特殊礼包：LuckyBag1 / LuckyBag2 使用 gftLeftTable 进行实例化。
    /// </summary>
    private static bool IsLeftTablePack(string produceNameId)
    {
        return produceNameId == "LuckyBag1" || produceNameId == "LuckyBag2";
    }

    /// <summary>
    /// 根据礼包 ID 选择实例化用的 Prefab：
    ///  - LuckyBag1 / LuckyBag2 → gftLeftTable；
    ///  - 其他 → giftTable；
    ///  - gftLeftTable 为空时回退到 giftTable。
    /// </summary>
    private GiftTable GetPrefabForPack(ShopDataItem item)
    {
        if (item != null && IsLeftTablePack(item.produceNameId))
        {
            if (gftLeftTable != null) return gftLeftTable;
            LogGetItem($"礼包 {item.produceNameId} 应使用 gftLeftTable，但未配置，回退 giftTable");
        }
        return giftTable;
    }

    private void RefreshGiftTables()
    {
        ClearGiftTables();

        if (giftTable == null && gftLeftTable == null)
        {
            LogGetItem("GiftTable / gftLeftTable 均未配置，无法生成礼包表");
            if (scrollRect != null) scrollRect.gameObject.SetActive(false);
            RebuildPagePoints(0);
            UpdatePagePointState();
            return;
        }

        if (scrollRect == null || scrollRect.content == null)
        {
            LogGetItem("ScrollRect 或 content 未配置，无法生成礼包表");
            return;
        }

        List<ShopDataItem> packs = GetRecommendPacksForCurrentTool();
        int wantCount = GetGiftTableCountForType(limitRewordType);
        int actualCount = Mathf.Min(wantCount, packs.Count);

        LogGetItem($"准备生成礼包表: limitRewordType={limitRewordType}, 需求数量={wantCount}, 推荐位候选={packs.Count}, 实际生成={actualCount}");

        if (actualCount <= 0)
        {
            scrollRect.gameObject.SetActive(false);
            RebuildPagePoints(0);
            UpdatePagePointState();
            return;
        }

        scrollRect.gameObject.SetActive(true);

        // 主礼包兼容字段（取推荐位第一个，即 1 号位）
        shopDataItem = packs[0];

        // ★ 从后往前遍历：packs[last]（3 号位）先创建 → 物理最左；packs[0]（1 号位）最后创建 → 物理最右
        for (int i = actualCount - 1; i >= 0; i--)
        {
            ShopDataItem item = packs[i];

            // ★ 按礼包 ID 选择 Prefab（LuckyBag1/LuckyBag2 → gftLeftTable，其余 → giftTable）
            GiftTable prefab = GetPrefabForPack(item);
            if (prefab == null)
            {
                LogGetItem($"礼包 {item.produceNameId} 无可用 Prefab，跳过");
                continue;
            }

            GiftTable gt = Instantiate(prefab, scrollRect.content);
            gt.gameObject.SetActive(true);
            // i 即号位（0 基）：提示灯礼包 3 号位的标签背景要用 discountTip1
            gt.InitUI(limitRewordType, item, i);
            _giftTableInstances.Add(gt);

            int visualIndex = _giftTableInstances.Count - 1;
            string prefabName = prefab == gftLeftTable ? "gftLeftTable" : "giftTable";
            LogGetItem($"生成礼包 [视觉位置={visualIndex}, Prefab={prefabName}]: {item.produceNameId}(id={item.id}, price={item.price}, giftType={item.giftType}) ← packs[{i}]");
        }

        UpdatePageLayout(actualCount);
        ScrollToPage(0, true);

        // ★ 按实际礼包数量重建页面按钮，再刷新选中态
        RebuildPagePoints(actualCount);
        UpdatePagePointState();
    }

    private void ClearGiftTables()
    {
        for (int i = _giftTableInstances.Count - 1; i >= 0; i--)
        {
            if (_giftTableInstances[i] != null)
                Destroy(_giftTableInstances[i].gameObject);
        }
        _giftTableInstances.Clear();
    }

    private void UpdatePageLayout(int count)
    {
        pageCount = Mathf.Max(0, count);
        pageWidth = 1104;

        if (pageCount <= 0)
        {
            pagePositions = new float[0];
            return;
        }

        pagePositions = new float[pageCount];
        for (int i = 0; i < pageCount; i++)
        {
            pagePositions[i] = (pageCount == 1) ? 0f : (float)i / (pageCount - 1);
        }

        currentPageIndex = Mathf.Clamp(currentPageIndex, 0, pageCount - 1);
        LogGetItem($"翻页布局已刷新: pageCount={pageCount}, pageWidth={pageWidth:F1}");
    }

    // ======================= 翻页逻辑 =======================

    private void Update()
    {
        HandleAutoSnapping();
        RefreshBuyCountOnGoldChanged();
    }

    /// <summary>
    /// 弹窗开着时金币变了（去动态商店买完金币返回 / 领广告金币）：
    /// 重算支付金额颜色；灯泡跨过「2P」阈值时切换「数量 UI / 视频点」。
    /// </summary>
    private void RefreshBuyCountOnGoldChanged()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return;

        int gold = GameDataManager.Instance.UserData.Gold;
        if (gold == _lastGoldSnapshot) return;
        _lastGoldSnapshot = gold;

        if (limitRewordType != LimitRewordType.Tipstool && limitRewordType != LimitRewordType.AutoComplete)
            return;

        if (limitRewordType == LimitRewordType.Tipstool && _unitPrice > 0
            && (gold > 2 * _unitPrice) != _showBuyCount)
        {
            InitBuyCountUI();
            return;
        }

        if (_showBuyCount) RefreshGoldCostText(_buyCount);
    }

    private int GetCurrentPageIndex()
    {
        if (pagePositions == null || pagePositions.Length == 0) return 0;

        int nearestPage = 0;
        float minDistance = float.MaxValue;

        for (int i = 0; i < pageCount; i++)
        {
            float distance = Mathf.Abs(scrollRect.horizontalNormalizedPosition - pagePositions[i]);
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
        if (pagePositions == null || pagePositions.Length == 0)
        {
            wasDragging = false;
            return;
        }

        bool isDraggingNow = Mathf.Abs(scrollRect.velocity.x) > stopVelocityThreshold;

        if (!wasDragging && isDraggingNow)
        {
            isSnapping = false;
            dragStartPosition = scrollRect.horizontalNormalizedPosition;
            isDragStartRecorded = true;
            currentPageIndex = GetCurrentPageIndex();
        }

        if (wasDragging && !isDraggingNow && isDragStartRecorded)
        {
            float dragEndPosition = scrollRect.horizontalNormalizedPosition;
            float pixelDelta = (dragEndPosition - dragStartPosition) * pageWidth;
            float absPixelDelta = Mathf.Abs(pixelDelta);
            const float pixelThreshold = 10f;

            if (absPixelDelta > pixelThreshold)
            {
                if (pixelDelta > 0)
                {
                    SnapToNextPage();
                    Debug.Log($"右滑翻页 位移:{pixelDelta:F2}px");
                }
                else
                {
                    SnapToPreviousPage();
                    Debug.Log($"左滑翻页 位移:{pixelDelta:F2}px");
                }
            }
            else
            {
                SnapToNearestPage();
                Debug.Log($"微调吸附 位移:{pixelDelta:F2}px");
            }

            isDragStartRecorded = false;
            UpdatePagePointState();
        }

        wasDragging = isDraggingNow;

        if (isSnapping)
        {
            snapTimer += Time.deltaTime;

            float t = snapDuration <= 0f
                ? 1f
                : Mathf.Clamp01(snapTimer / snapDuration);

            float smoothT = Mathf.SmoothStep(0f, 1f, t);
            float easedT = Mathf.Lerp(t, smoothT, snapSmoothness);

            scrollRect.horizontalNormalizedPosition = Mathf.Lerp(snapStartPos, targetPosition, easedT);

            if (t >= 1f)
            {
                scrollRect.horizontalNormalizedPosition = targetPosition;
                isSnapping = false;
                currentPageIndex = GetCurrentPageIndex();

                // ★ 吸附完成后刷新页面按钮状态
                UpdatePagePointState();
            }
        }
    }

    private void SnapToPreviousPage()
    {
        int targetPage = Mathf.Max(0, currentPageIndex - 1);
        ScrollToPage(targetPage);
    }

    private void SnapToNextPage()
    {
        int targetPage = Mathf.Min(pageCount - 1, currentPageIndex + 1);
        ScrollToPage(targetPage);
    }

    private void SnapToNearestPage()
    {
        ScrollToPage(GetCurrentPageIndex());
    }

    public void ScrollToPage(int pageIndex, bool instant = false)
    {
        if (pagePositions == null || pageIndex < 0 || pageIndex >= pageCount) return;

        targetPosition = pagePositions[pageIndex];
        currentPageIndex = pageIndex;

        if (instant || snapDuration <= 0f)
        {
            scrollRect.horizontalNormalizedPosition = targetPosition;
            isSnapping = false;
            snapTimer = 0f;
            snapStartPos = targetPosition;
            UpdatePagePointState();
            return;
        }

        snapStartPos = scrollRect.horizontalNormalizedPosition;
        snapTimer = 0f;
        isSnapping = true;
    }

    // ======================= 按钮回调 =======================

    private void ClickClaimBtn()
    {
        AnalyticMgr.VideoAdClick(eventDes);
        StartCoroutine(ShowAdsRewardUI());
    }

    IEnumerator ShowAdsRewardUI()
    {
        yield return new WaitForSeconds(0.05f);

        // ★ 广告获取失败策略 A：灯泡道具视频达到阈值后弹"假的广告失败"引导付费
        if (limitRewordType == LimitRewordType.Tipstool
            && ShopManager.shopManager != null
            && ShopManager.shopManager.TryHandleToolClickAsFakeFail(LimitRewordType.Tipstool))
        {
            yield break;
        }

        // 同步自 WT 1.9.8：按道具类型走不同底层广告位
        // 注：WT 侧 Tipstool 用的是 RewardAdIdItemGold，会切换线上广告位，这里保持 HexWord 现有 RewardAdIdStoreGold
        if (limitRewordType == LimitRewordType.Tipstool)
        {
            AdRuleManager.Instance.TryShowTipToolRewardVideo(Define.AdKey.RewardAdIdStoreGold, UpdateAdsRewardUI);
        }
        else
        {
            // 其它免费获取道具（如火箭/自动完成）走普通激励视频位
            AdRuleManager.Instance.TryShowRewardVideo(Define.AdKey.RewardAdIdStoreGold, UpdateAdsRewardUI);
        }
    }

    /// <summary>
    /// 道具支付（金币买提示灯 / 火箭 / 复活道具）的埋点口径：内购 + 对应礼包商品名。
    ///
    /// 取商品名的顺序：
    ///   ① 本界面已缓存的 shopDataItem（推荐位 1 号礼包，RefreshGiftTables 时赋值）—— 零开销；
    ///   ② 缓存为空（推荐位全售罄等）→ 交给 ShopManager 按推荐位再取一次；
    ///   ③ 仍取不到 → 回退道具名，保证 reason_index 不落到 XXX。
    /// </summary>
    private ResReason.Ctx ResolveToolPayCtx()
    {
        // ① 本界面缓存的主礼包
        if (shopDataItem != null)
        {
            string cachedName = !string.IsNullOrEmpty(shopDataItem.name)
                ? shopDataItem.name
                : shopDataItem.produceNameId;

            if (!string.IsNullOrEmpty(cachedName))
                return ResReason.IapItem(cachedName);
        }

        // ② / ③ 交给 ShopManager（内部含兜底）
        if (ShopManager.shopManager != null)
            return ShopManager.shopManager.GetToolPurchaseIapCtx(limitRewordType);

        return ResReason.IapItem(ResReason.IdxUnknown);
    }

    private void ClickClaimGoldBtn()
    {
        int count = _showBuyCount ? _buyCount : 1;
        int totalCost = GetTotalCost(count);

        // ★ 支付按钮金额 > 持有金币：进动态商店（金币不足）
        if (totalCost > GameDataManager.Instance.UserData.Gold)
        {
            ShopManager.shopManager.OpenDynamicStore();
            //Close();
            return;
        }

        // ★ 提示灯 / 火箭 / 复活道具的「道具支付」按【内购商品】口径上报：
        //   change_reason = 内购，reason_index = 该道具对应的礼包商品名。
        //   原来这里用的是「关卡内行为 / 金币购买道具灯泡」，产品要求统一改成内购口径。
        //   优先用本界面已缓存的 shopDataItem（它就是推荐位 1 号礼包），避免再跑一次推荐计算。
        ResReason.Ctx payCtx = ResolveToolPayCtx();

        // ★ 一次买 count 个（折扣生效时总额 = 首件折后价 + 其余原价）
        GameDataManager.Instance.UserData.UpdateTool(limitRewordType, count, string.Empty, string.Empty,
            payCtx.Index, payCtx.Category);
        GameDataManager.Instance.UserData.UpdateGold(-totalCost, true, true, string.Empty,
            payCtx.Index, payCtx.Category);

        // 折扣已消费：本次成交即用掉，下次打开恢复原价（按实时态判断，避免重复消费）
        if (DiscountActiveNow && ShopManager.shopManager != null)
            ShopManager.shopManager.OnDiscountUsed(limitRewordType == LimitRewordType.Tipstool);

        // ★ 购买后立刻使用 1 个（UseTips / UseComplete 内部扣 1），剩余 count-1 留在背包
        if (limitRewordType == LimitRewordType.Tipstool)
        {
            if (SystemManager.Instance.PanelIsShowing(PanelType.HexGamePlayArea))
            {
                SystemManager.Instance.GetPanel(PanelType.HexGamePlayArea)?.GetComponent<HexGamePlayArea>()
                    ?.UseTips();
            }

            if (SystemManager.Instance.PanelIsShowing(PanelType.ChessPlayArea))
            {
                SystemManager.Instance.GetPanel(PanelType.ChessPlayArea)?.GetComponent<ChessPlayArea>()
                    ?.UseTips();
            }
        }
        else if (limitRewordType == LimitRewordType.AutoComplete)
        {
            if (SystemManager.Instance.PanelIsShowing(PanelType.HexGamePlayArea))
            {
                SystemManager.Instance.GetPanel(PanelType.HexGamePlayArea)?.GetComponent<HexGamePlayArea>()
                    ?.UseAutoTips();
            }

            if (SystemManager.Instance.PanelIsShowing(PanelType.ChessPlayArea))
            {
                SystemManager.Instance.GetPanel(PanelType.ChessPlayArea)?.GetComponent<ChessPlayArea>()
                    ?.UseComplete();
            }
        }

        Close();
    }

    private void UpdateAdsRewardUI(bool isShow)
    {
        MessageSystem.Instance.HideLoadingAnimation();
        if (isShow)
        {
            Debug.Log("上报的词语2" + targetWord);

            // ★ 折扣消费（20261214）：广告白拿也算「用掉一次」——需求是「使用一次后立刻消失角标、恢复原价」。
            //   若产品口径只认「金币成交」，删掉这一段（金币成交那条在 ClickClaimGoldBtn 里）即可。
            if (DiscountActiveNow && ShopManager.shopManager != null)
            {
                ShopManager.shopManager.OnDiscountUsed(limitRewordType == LimitRewordType.Tipstool);
                RefreshDiscountMark();
            }

            if (SystemManager.Instance.PanelIsShowing(PanelType.HexGamePlayArea))
            {
                GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.Tipstool, 1, "看广告获取" + title.text + "道具");

                SystemManager.Instance.GetPanel(PanelType.HexGamePlayArea)?.GetComponent<HexGamePlayArea>()
                    ?.UseTips();
            }

            if (SystemManager.Instance.PanelIsShowing(PanelType.ChessPlayArea))
            {
                GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.Tipstool, 1, "看广告获取" + title.text + "道具");

                SystemManager.Instance.GetPanel(PanelType.ChessPlayArea)?.GetComponent<ChessPlayArea>()
                    ?.UseTips();
            }

            // ★ 变现体验优化（2026-12-14）：灯泡激励视频赠礼
            //   上面 UseTips() 已经让灯泡道具生效，这里把「演出是否还在播」交给 AdRuleManager，
            //   等提示效果收尾后再弹赠礼小窗（首个广告为 50 金币大弹窗，之后每日前 3 次 50/30/20）。
            if (limitRewordType == LimitRewordType.Tipstool)
            {
                Func<bool> isTipEffectRunning = null;
                if (SystemManager.Instance.PanelIsShowing(PanelType.ChessPlayArea))
                {
                    ChessPlayArea chess = SystemManager.Instance.GetPanel(PanelType.ChessPlayArea)
                        ?.GetComponent<ChessPlayArea>();
                    if (chess != null)
                        isTipEffectRunning = () => chess != null && chess.IsToolFlowRunning;
                }

                AdRuleManager.Instance.NotifyBulbRewardVideoFinished(isTipEffectRunning);
            }

            // ★ 广告获取失败策略：灯泡视频成功观看，累计当前关卡次数（A 阈值判断）
            if (limitRewordType == LimitRewordType.Tipstool && ShopManager.shopManager != null)
                ShopManager.shopManager.OnToolVideoWatched(LimitRewordType.Tipstool);

            AnalyticMgr.VideoAdSuccess(eventDes);
            Close();
        }
        else
        {
            MessageSystem.Instance.ShowTip("广告加载失败，请稍后重试。");
            AnalyticMgr.VideoAdFail(eventDes);
        }
    }

    private void UpdateCliamBtn(bool canClaimed)
    {
        ClaimAdsBtn.gameObject.SetActive(canClaimed);
        ClaimGoldBtn.gameObject.SetActive(true);
    }

    // ======================= 关闭 =======================

    /// <summary>
    /// 侧滑 = 右上角关闭按钮（本界面 Close()）。
    ///
    /// 直接 HidePanel 会跳过 Close() 里的曝光未付费埋点（灯泡位 F+3）以及震动反馈，
    /// 因此统一走按钮逻辑；「领取」按钮要拉激励视频，侧滑不代替玩家看广告。
    /// </summary>
    public void CloseFromBackGesture()
    {
        Close();
    }

    public void Close()
    {
        AudioManager.Instance.TriggerVibration(10, 200);

        // ★ 曝光未付费：**仅灯泡界面**（limitRewordType=Tipstool）关闭时，给本次实际展示的
        //   灯泡一号位礼包（shopDataItem = packs[0]）F+3（C-RECO-04）。
        //   ★ 必须把类型判断放在调用外层：本界面被灯泡/火箭(AutoComplete)/复活(ReStartTool)等共用，
        //     以前只在"传参"上做判断、方法照样被调用，方法内部再兜底去抓灯泡位候选，
        //     结果火箭界面关闭时把 F+3 记到了 BulbBox01 上（日志：来源=候选池兜底）。
        //   ★ 需求口径：首次点支付又退出、且金币<80、灯泡和火箭=0 → 这笔 F 变化 = +5（取消）+ 3（曝光未支付）。
        //     所以这里不再把「点过支付」排除掉，而是：若本次 +5 真的加上了（payfailapplied），
        //     这笔 +3 作为**同一事件的后半段**豁免 30 秒节流；否则按常规节流判定。
        if (ShopManager.shopManager != null
            && !ShopManager.shopManager.paysuccess
            && limitRewordType == LimitRewordType.Tipstool)
        {
            bool accompanyCancel = ShopManager.shopManager.payfailapplied;
            ShopManager.shopManager.AddBulbExposureFail(shopDataItem,
                _exposureGold, _exposureBulbCount, _exposureRocketCount, accompanyCancel);
        }

        base.Close();
    }

    public override void OnHideAnimationEnd()
    {
        base.OnHideAnimationEnd();
    }
}