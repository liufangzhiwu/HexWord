using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Middleware;
using UnityEngine;
#if UNITY_IOS
using UnityEngine.Purchasing;
#endif

/// <summary>
/// 内购推荐位权重配置
/// </summary>
[Serializable]
public class ShopRecommendConfig
{
    public string nameID;
    public int giftType;
    public int baseWeight;
    public int maxWeight;
    public int specialWeight;
    public int peakWeight;
    public int returnWeight;
    public int featured;
}

/// <summary>
/// 决策权重的完整拆解（计算与日志共用同一份数据，避免两处算法走偏）。
/// </summary>
public struct DecisionWeightInfo
{
    /// <summary>是否算出有效权重（false 时看 skipReason）</summary>
    public bool valid;
    /// <summary>跳过原因（中文）</summary>
    public string skipReason;

    public float baseWeight;        // 配置基础权重
    public float payTendency;       // 付费倾向分
    public float exploreScore;      // 探价分
    public float failScore;         // 转化失败分
    public float packWeight;        // 礼包分（base+pay(+explore-fail)，已封顶）
    public float cap;               // 封顶值
    public float specialWeight;     // 节日/周末加权
    public float peakWeight;        // 高峰时段加权
    public float returnWeight;      // 流失回归加权
    public float cooldown;          // 冷却系数
    public float pushIndex;         // 推送指数
    public float decision;          // 最终权重
}

/// <summary>
/// 道具折扣机制配置
/// </summary>
[Serializable]
public class ShopDiscountConfig
{
    public bool enable = true;
    public int bulbDailyLimit = 3;
    public int rocketDailyLimit = 2;
    public int triggerInterval = 300;
    /// <summary>解锁关卡：第 7 关起允许出现道具折扣（需求口径，1 为第 1 关）</summary>
    public int unlockLevel = 7;

    /// <summary>
    /// 折扣价系数：折后单价 = 原价 × priceRate。
    /// 由 cypz_propDiscount 第 2 段「折扣」（X 折）换算：5 → 0.5。
    /// 表里没配时用 0.5 兜底。
    /// </summary>
    public float priceRate = 0.5f;
}

// ======================= 商店模式 =======================

public enum ShopMode
{
    FixedStore,
    DynamicStore
}

// ======================= 审核配置（内嵌，不新增脚本） =======================

/// <summary>道具内购位类型：灯泡 / 火箭 / 复活（时钟）</summary>
public enum PropShopType
{
    Lamp = 0,
    Rocket = 1,
    Revive = 2
}

/// <summary>
/// 审核配置静态数据。
/// 默认全部关闭：AuditStatusSwitch=0 时所有内购特殊处理不生效，走原推送逻辑。
/// 审核开时：礼包不走推送权限，全部展示；白名单为空即自动全部展示。
/// </summary>
public static class AuditConfig
{
    public static bool AuditStatusSwitch;
    public static bool IsAuditOpen => AuditStatusSwitch;

    public static bool ZenSwitch;
    public static int LotusHeartAppearCondition;
    public static int LotusHeartUnlockCondition;

    public static bool Gold6ReplaceVideoPos;
    public static bool RemoveAdsWeeklyUnlockHome;

    public static readonly List<string> AuditFixedShopItemIds = new List<string>();
    public static readonly Dictionary<PropShopType, List<string>> AuditPropShopItemIds
        = new Dictionary<PropShopType, List<string>>
        {
            { PropShopType.Lamp,   new List<string>() },
            { PropShopType.Rocket, new List<string>() },
            { PropShopType.Revive, new List<string>() }
        };

    public static bool HasAuditFixedShopWhitelist => AuditFixedShopItemIds.Count > 0;

    public static bool HasAuditPropShopWhitelist(PropShopType type)
        => GetPropShopItems(type).Count > 0;

    public static List<string> GetPropShopItems(PropShopType type)
    {
        if (AuditPropShopItemIds.TryGetValue(type, out var list) && list != null)
            return list;
        return new List<string>();
    }

    public static void ResetToDefault()
    {
        AuditStatusSwitch = false;
        ZenSwitch = false;
        LotusHeartAppearCondition = 0;
        LotusHeartUnlockCondition = 0;
        Gold6ReplaceVideoPos = false;
        RemoveAdsWeeklyUnlockHome = false;

        AuditFixedShopItemIds.Clear();
        foreach (var kv in AuditPropShopItemIds)
            if (kv.Value != null) kv.Value.Clear();
    }
}

/// <summary>
/// 商店管理器主脚本（核心）。
/// </summary>
public partial class ShopManager : MonoBehaviour
{
    // ======================= 常量 =======================

    public const string ProductRemoveAds = "RemoveADS";
    public const string ProductSingleGoods = "SingleGoods";
    public const string ProductSingleClock = "SingleClockS";
    public const string ProductGold6 = "Gold6";
    /// <summary>
    /// 1 天去广告（推送礼包，0.9 元，配置限时 48 小时）。
    /// 出现条件：弹出第一个插屏之后的下一次关卡通关后弹出。
    /// </summary>
    public const string ProductRemoveAdsDaily = "RemoveAdsDay";
    /// <summary>7 天（一周）去广告（破冰礼包，2.9 元），配置表 ID 为 RemoveAdsWeek2。</summary>
    public const string ProductRemoveAdsWeekly = "RemoveAdsWeek2";
    /// <summary>老破冰商品 ID（已弃用，仅用于兼容历史存档 / 旧购买记录）。</summary>
    public const string ProductRemoveAdsWeekLegacy = "RemoveAdsWeek";

    /// <summary>审核开时不展示的商品（固定商店）</summary>
    private const string ProductGold3ExcludedInAudit = "Gold3";
    /// <summary>审核开时不展示的礼包（固定商店/动态商店）</summary>
    private const string ProductBoxTimeExcludedInAudit = "BoxTime";

    /// <summary>审核开时补入固定商店的特惠礼包</summary>
    public string ProductSpecialPackageA = "SpecialPackageA";
    public string ProductSpecialPackageB = "SpecialPackageB";

    private const int BreakIceCooldownBaseDays = 7;
    private const int BreakIceCooldownStepDays = 3;
    private const int RepurchaseCooldownDays = 7;
    /// <summary>去广告一天礼包（RemoveAdsDay）默认限时（小时），配置表 limitedTime 未填时兜底。</summary>
    private const int RemoveAdsDayOfferDefaultHours = 48;
    private const float AdFailCooldownSeconds = 3600f;
    private const float ShareSuccessMinSeconds = 3f;
    private const float FailScoreChangeInterval = 30f;
    private const int PeakHourStart = 19;
    private const int PeakHourEnd = 23;
    private const int ChurnReturnDays = 7;

    /// <summary>
    /// 商店金币（FreeGoods）当日首次「免广告」免费领取的金币数。
    /// 当日首次领过之后，卡片转为激励视频领取，金额走配置表 shop.csv（当前 100，见 ShopGoldVideoReward）。
    /// </summary>
    public const int ShopGoldFreeReward = 50;

    /// <summary>商店金币（FreeGoods）看完激励视频领取的金币数（配置表缺失时的兜底值）</summary>
    public const int ShopGoldVideoReward = 100;

    // ======================= 审核配置加载状态 =======================

    public bool IsAuditConfigReady { get; private set; }
    public event Action OnAuditConfigLoaded;

    private string AuditConfigKey = "Zen_AuditStatus_AZ";
    private const float AuditRequestTimeout = 5f;

    // ======================= 商品/状态 =======================

    private List<ShopDataItem> allShopItems = new List<ShopDataItem>();
    private List<ShopDataItem> shopItems = new List<ShopDataItem>();

    public ShopDataItem curshopAdsItem;
    public static ShopManager shopManager;

    // ======================= 礼包弹窗数据源（破冰 / 复购 复用 AdsDiscountScreen） =======================

    /// <summary>礼包弹窗模式：无 / 破冰 / 复购。</summary>
    public enum GiftPopupMode
    {
        None = 0,
        BreakIce = 1,      // 破冰礼包（去广告周卡，引导首次付费）
        Repurchase = 2     // 复购/升层礼包（加量不加价）
    }

    /// <summary>待展示的礼包弹窗商品（AdsDiscountScreen.OnEnable 读取）。</summary>
    public ShopDataItem pendingGiftPopupItem;

    /// <summary>待展示的礼包弹窗模式。</summary>
    public GiftPopupMode pendingGiftPopupMode = GiftPopupMode.None;

    /// <summary>礼包弹窗限时截止时间（无限时为 DateTime.MinValue）。</summary>
    public System.DateTime pendingGiftPopupEndTime = System.DateTime.MinValue;

    /// <summary>设置待展示的礼包弹窗数据。</summary>
    public void SetPendingGiftPopup(ShopDataItem item, GiftPopupMode mode, System.DateTime endTime)
    {
        pendingGiftPopupItem = item;
        pendingGiftPopupMode = mode;
        pendingGiftPopupEndTime = endTime;
         Debug.Log($"[Shop]SetPendingGiftPopup: mode={mode}, item={(item != null ? item.produceNameId : "null")}, endTime={(endTime == System.DateTime.MinValue ? "无限时" : endTime.ToString("yyyy-MM-dd HH:mm:ss"))}");
    }

    /// <summary>清空礼包弹窗数据（弹窗关闭时调用）。</summary>
    public void ClearPendingGiftPopup()
    {
        pendingGiftPopupItem = null;
        pendingGiftPopupMode = GiftPopupMode.None;
        pendingGiftPopupEndTime = System.DateTime.MinValue;

        // 加赠金币跟着弹窗走：弹窗关了没买，赠品也要作废
        _pendingGiftBonusPackId = null;
        _pendingGiftBonusGold = 0;
    }

    // ---- 复购礼包「加量不加价」的加赠金币（只对弹窗里卖出的那一单生效）----

    /// <summary>待生效的加赠金币对应礼包 produceNameId</summary>
    private string _pendingGiftBonusPackId;

    /// <summary>待生效的加赠金币数量</summary>
    private int _pendingGiftBonusGold;

    /// <summary>
    /// 登记「这个礼包这一单要额外加赠 N 金币」。
    /// 注意：不去改商店里的真实 ShopDataItem（以前 AddPackBonus 直接往 productContent 里塞，
    /// 弹两次就叠两遍，而且之后从商店正常买也会白送金币）。
    /// </summary>
    public void SetPendingGiftBonus(string packProduceNameId, int bonusGold)
    {
        _pendingGiftBonusPackId = bonusGold > 0 ? packProduceNameId : null;
        _pendingGiftBonusGold = bonusGold > 0 ? bonusGold : 0;
         Debug.Log($"[Shop]SetPendingGiftBonus: pack={packProduceNameId}, bonusGold={bonusGold}");
    }

    /// <summary>取出并清空该礼包的加赠金币（购买成功时用；不匹配返回 0）。</summary>
    public int ConsumePendingGiftBonus(string packProduceNameId)
    {
        if (_pendingGiftBonusGold <= 0) return 0;
        if (string.IsNullOrEmpty(packProduceNameId) || _pendingGiftBonusPackId != packProduceNameId) return 0;

        int bonus = _pendingGiftBonusGold;
        _pendingGiftBonusPackId = null;
        _pendingGiftBonusGold = 0;
         Debug.Log($"[Shop]ConsumePendingGiftBonus: pack={packProduceNameId}, +{bonus} 金币");
        return bonus;
    }

    /// <summary>
    /// 当前弹窗里这个礼包的加赠金币（不做消耗，给界面展示用；例如 AdsDiscountScreen 的 GiftAddItem）。
    /// </summary>
    public int GetPendingGiftBonus(string packProduceNameId)
    {
        if (_pendingGiftBonusGold <= 0) return 0;
        if (string.IsNullOrEmpty(packProduceNameId) || _pendingGiftBonusPackId != packProduceNameId) return 0;
        return _pendingGiftBonusGold;
    }

    /// <summary>
    /// 把「加赠金币」并进礼包里已有的金币条目（加量不加价）。
    /// ★ 不再新增一条内容：礼包本来 7 个奖励，多加一条会变成 8 个奖励项（初心礼包的问题）。
    /// 礼包里完全没有金币条目时才新增一条。
    /// </summary>
    public static void MergeBonusGoldIntoContent(ShopDataItem item, int bonusGold)
    {
        if (item == null || bonusGold <= 0) return;

        if (item.productContent == null)
            item.productContent = new List<List<string>>();

        foreach (var entry in item.productContent)
        {
            if (entry == null || entry.Count < 2) continue;

            int type;
            if (!int.TryParse(entry[0], out type) || type != (int)LimitRewordType.Coins) continue;

            int count;
            int.TryParse(entry[1], out count);
            entry[1] = (count + bonusGold).ToString();
            return;
        }

        // 礼包里没有金币条目 → 只能单独加一条
        item.productContent.Add(new List<string>
        {
            ((int)LimitRewordType.Coins).ToString(), bonusGold.ToString()
        });
    }

    // ======================= 结算页礼包入口（破冰 / 复购按钮） =======================

    /// <summary>结算页礼包类型。</summary>
    public enum SettlementGiftKind
    {
        None = 0,
        BreakIce = 1,     // 破冰礼包（去广告一周）
        Repurchase = 2    // 限时折扣礼包（复购/升层）
    }

    /// <summary>
    /// 当前结算页可售的礼包类型。
    /// 结算策略（TryShowBreakIcePopup / TryShowRepurchasePopup）决定后登记在这里，
    /// 结算页据此显示「破冰礼包 / 限时折扣礼包」按钮；弹窗被关掉也能用按钮再次打开。
    /// </summary>
    public SettlementGiftKind CurrentSettlementGift { get; private set; } = SettlementGiftKind.None;

    /// <summary>
    /// 结算页 / 主页的礼包入口是否可见。
    ///
    /// 需求（2026-11-21）：<b>只有礼包弹窗真的弹出过，才允许显示礼包入口</b>。
    /// 结算页要被更优先的弹窗（每日连胜 / 灯笼结算 / 新手奖励进度 / 锦鲤竞速 / 插屏）占位时，
    /// 这一次既不出礼包弹窗，也不能在结束页（或主页）留下入口按钮 ——
    /// 否则玩家关掉那个更优先的界面后会看到一个"从来没弹过、也说不清哪来的"礼包入口。
    ///
    /// 语义：
    ///   - RegisterSettlementGift(entryVisible:false) → 只存数据，入口隐藏（预登记阶段）；
    ///   - OpenSettlementGiftPopup（弹窗真正 ShowPanel）→ 置 true 并通知 UI 淡入入口；
    ///   - 抑制 / 取消 / 清空登记 → 置 false。
    /// </summary>
    public bool SettlementGiftEntryVisible { get; private set; }

    /// <summary>登记的结算页礼包（展示用副本，含加赠金币）</summary>
    private ShopDataItem _settlementGiftItem;

    private System.DateTime _settlementGiftEndTime = System.DateTime.MinValue;
    private int _settlementGiftBonusGold;
    private string _settlementGiftBonusPackId;

    /// <summary>为 true 时 ShowSettlementGift 只登记不弹窗（结算页先出按钮，稍后再弹）</summary>
    private bool _suspendGiftPopup;

    /// <summary>预登记结束后，是否还有一个礼包弹窗等着被弹出来</summary>
    private bool _settlementGiftPopupPending;

    /// <summary>
    /// 礼包弹窗是否「让位给插屏、等插屏播完再弹」。
    ///
    /// 需求（2026-11-21）：结算页要推破冰 / 复购礼包，而本页同时还要播关卡插屏时，
    /// <b>先播插屏，插屏播放完关闭的那一刻再弹礼包弹窗</b>（两个全屏营销不叠，但礼包也不丢）。
    /// 该标记为 true 时 `_settlementGiftPopupPending` 仍保持 true（登记与入口都保留），
    /// 由 AdRuleManager 的插屏关闭回调 `NotifyInterstitialClosed()` 触发真正弹出。
    /// </summary>
    private bool _settlementGiftDeferredForInterstitial;

    /// <summary>让位给插屏后，等它结束的轮询协程（见 CoSettlementGiftWaitInterstitial）。</summary>
    private Coroutine _settlementGiftDeferCo;

    /// <summary>
    /// 让位后先给插屏的宽限时间（秒）。
    /// 插屏是"拉起 → 点播等待 → 真正播放"，刚让位时 IsInterstitialShowing 可能还没置上/还在加载，
    /// 这段宽限内不做任何补弹判定，避免礼包抢在插屏前面弹出来。
    /// </summary>
    private const float InterstitialDeferGraceSeconds = 2f;

    /// <summary>
    /// 礼包让位给插屏的**最长**等待（秒）。到点仍未收到插屏结束信号 → 判定插屏播放失败/回调丢失，
    /// 强制收尾并补弹礼包（宁可礼包晚到，也不能被插屏异常吞掉）。
    /// 正常插屏（含关闭操作）一般 5~30s，取 30s 与之相当。
    /// </summary>
    private const float InterstitialDeferMaxWaitSeconds = 30f;

    /// <summary>让位期间的轮询间隔（秒）</summary>
    private const float InterstitialDeferPollSeconds = 0.25f;

    /// <summary>
    /// 本次结算的破冰礼包「预登记完成、已排队等弹窗」，但**次数与冷却还没记账**。
    ///
    /// ★ 为什么需要它：破冰的次数/冷却以前是在预登记阶段就写 PlayerPrefs，
    ///   而预登记之后弹窗还要等 1.2s（结算页展示）才真正 ShowPanel，中间可能被
    ///   插屏让位 / 其它结算弹窗 / 玩家直接点下一关 取消掉。
    ///   一旦取消，本地就已经记成「本活动期已弹过」→ 下一次结算只出按钮不再弹窗，
    ///   玩家整轮活动期都看不到弹窗。现在改成弹窗真正打开（OpenSettlementGiftPopup）时才记账。
    /// </summary>
    private bool _breakIcePopupCommitPending;

    /// <summary>
    /// 本次结算的「去广告一天」推送礼包（RemoveAdsDay）预登记完成、等弹窗真正打开后才记 48 小时限时/已弹标记。
    /// 与破冰同构：避免预登记后被插屏/其它弹窗/离开结算页取消却留下"已弹过"的脏数据。
    /// </summary>
    private bool _removeAdsDayPopupCommitPending;

    /// <summary>
    /// 本次结算的复购礼包「预登记完成、已排队等弹窗」，但**活动期展示记录还没记账**
    /// （`SaveRepurchaseLastPopupTime` / `SaveRepurchaseLastPopupEndTime`）。
    ///
    /// ★ 与破冰完全同构的问题：这两个值以前在预登记阶段就写盘，而弹窗还要等 1.2s 才真正打开，
    ///   中间被插屏让位 / 其它结算弹窗 / 玩家点下一关取消掉，本地就记成「本活动期已弹过」。
    ///   之后每次结算都走 inOfferCountdown 分支 → 只登记「限时折扣礼包」按钮、整轮活动期不再弹窗。
    ///   现在改成弹窗真正打开（OpenSettlementGiftPopup）时才记账。
    /// </summary>
    private bool _repurchasePopupCommitPending;

    /// <summary>
    /// 本次结算「不弹礼包弹窗、也不出入口」。
    /// 结算页会弹更优先的弹窗（每日连胜 / 灯笼结算 / 新手奖励进度 / 锦鲤竞速开始 / 插屏）时置 true。
    ///
    /// ★ 2026-11-21 口径变更：以前是"只保留入口按钮"，现在连入口都不给 ——
    ///   入口只属于"弹窗真的弹出来过"的那一次结算。这里顺手把已经登记（并已露出）的入口撤掉，
    ///   避免策略先登记、后判定被占位的顺序留下一个孤零零的按钮。
    /// </summary>
    private bool _settlementGiftPopupSuppressed;

    /// <summary>本次结算不弹窗的原因（仅用于日志）</summary>
    private string _settlementGiftSuppressReason;

    /// <summary>标记本次结算既不弹窗也不出入口。</summary>
    public void SuppressSettlementGiftPopup(string reason)
    {
        if (!_settlementGiftPopupSuppressed)
             Debug.Log($"[Shop][结算礼包] 本次结算不主动弹窗原因：{reason}（既不出弹窗，也不显示入口）");

        _settlementGiftPopupSuppressed = true;
        _settlementGiftSuppressReason = reason;
        _settlementGiftPopupPending = false;
        _settlementGiftDeferredForInterstitial = false;
        _breakIcePopupCommitPending = false;   // 不弹窗 → 破冰的次数/冷却不记账
        _removeAdsDayPopupCommitPending = false; // 不弹窗 → 去广告一天礼包不记账
        _repurchasePopupCommitPending = false; // 不弹窗 → 复购的活动期展示记录也不记账

        // ★ 去广告一天（RemoveAdsDay）常驻入口例外：本轮已弹过、48 小时内且未成交 →
        //   即使本次结算被更优先弹窗占位（含复活后下一次结算），也只抑制主动弹窗，
        //   不撤销常驻入口，保证「未成交且 48h 内一直显示 day 入口」。
        DateTime removeAdsDayOfferEnd = GetRemoveAdsDayOfferEndTime();
        bool keepRemoveAdsDayEntry = IsRemoveAdsDayGiftCurrent
                                     && !IsRemoveAdsDayPurchasedInCurrentOffer
                                     && HasRemoveAdsDayPopupShown
                                     && removeAdsDayOfferEnd != DateTime.MinValue
                                     && DateTime.Now < removeAdsDayOfferEnd;
        if (keepRemoveAdsDayEntry)
        {
             Debug.Log($"[Shop][结算礼包] 本次结算不主动弹窗原因：{reason}；" +
                       "但去广告一天入口本轮未成交且 48 小时内 → 保留常驻入口");
            return;
        }

        // 已经登记过（策略先登记、后判定被占位）→ 把入口和数据一起撤掉
        if (SettlementGiftEntryVisible || CurrentSettlementGift != SettlementGiftKind.None)
            ClearSettlementGift($"本次结算不弹窗，撤销入口 原因：（{reason}）");
    }

    /// <summary>本次结算是否只登记入口、不主动弹窗。</summary>
    public bool IsSettlementGiftPopupSuppressed => _settlementGiftPopupSuppressed;

    /// <summary>
    /// 结算礼包弹窗是否还在「等待弹出」阶段（预登记完成、等结算页展示一小会儿后才真正弹）。
    /// 结算页的排行榜等后续弹窗用它来让礼包弹窗优先。
    /// </summary>
    public bool IsSettlementGiftPopupPending => _settlementGiftPopupPending;

    /// <summary>
    /// 结算礼包弹窗（破冰 / 复购）此刻是否真的在展示中。
    /// ★ 插屏播放入口据此让位：礼包弹窗已经占了全屏，再叠一个插屏会出现「破冰弹窗 + 插屏」双弹窗。
    /// </summary>
    public bool IsSettlementGiftPopupShowing =>
        CurrentSettlementGift != SettlementGiftKind.None
        && SystemManager.Instance != null
        && SystemManager.Instance.PanelIsShowing(PanelType.AdsDiscountScreen);

    /// <summary>
    /// 结算礼包弹窗（破冰 / 复购）是否已经让位给插屏、正在等插屏关闭后再弹。
    /// </summary>
    public bool IsSettlementGiftDeferredForInterstitial => _settlementGiftDeferredForInterstitial;

    /// <summary>
    /// 结算礼包弹窗是否<b>已经真实占屏</b>（AdsDiscountScreen 正在展示）。
    /// 供 AdRuleManager / ChessFinishView 判断「本页插屏要不要让位」。
    ///
    /// ★ 口径（2026-11-21）：<b>插屏先播、礼包后弹</b>。
    ///   只有礼包弹窗真的已经在屏上时才挡插屏（避免两个全屏叠在一起）；
    ///   「已登记但让位给插屏、等它播完」的状态<b>不挡</b>插屏，否则插屏永远播不出来。
    /// </summary>
    public bool IsSettlementGiftBlockingInterstitial => IsSettlementGiftPopupShowing;

    /// <summary>
    /// 让位给插屏：礼包弹窗延后到「插屏播放完关闭」时再弹。
    /// 登记 / 入口 / `_settlementGiftPopupPending` 全部保留，只置延后标记。
    /// 调用方：结算页流程（CancelSettlementGiftIfBlocked 判定本页会插屏时）、PlayPreparedSettlementGiftPopup。
    /// </summary>
    public void DeferSettlementGiftPopupForInterstitial(string reason)
    {
        if (!_settlementGiftPopupPending) return;
        if (_settlementGiftDeferredForInterstitial) return;

        _settlementGiftDeferredForInterstitial = true;
        Debug.Log($"[Shop][结算礼包] 礼包弹窗让位给插屏，等插屏播完再弹（{reason}）: " +
                  $"kind={CurrentSettlementGift}, 礼包={GetSettlementGiftPackId()}");

        // ★ 不再只依赖插屏的「关闭回调」（插屏播放失败/回调丢失时那个回调根本不会来，
        //   礼包会被永久吞掉）。这里启动一个轮询：插屏一停就补弹，同时保留 NotifyInterstitialClosed
        //   作为事件式快路径，两条路谁先到谁弹（HasPending 已清理则不会重复弹）。
        if (_settlementGiftDeferCo != null)
        {
            StopCoroutine(_settlementGiftDeferCo);
            _settlementGiftDeferCo = null;
        }
        _settlementGiftDeferCo = StartCoroutine(CoSettlementGiftWaitInterstitial());
    }

    /// <summary>
    /// 等插屏结束再补弹礼包（轮询版，兼容插屏播放失败）。
    ///
    /// 三种收尾方式：
    ///   1. 插屏真的开始播了（IsInterstitialShowing=true）→ 它一停就补弹（正常关闭 / 播放失败 / 被强制结束）；
    ///   2. 插屏始终没开始播，且按规则已经不可能播（被拦截 / 冷却 / 去广告）→ 立刻补弹，不白等；
    ///   3. 超过 InterstitialDeferMaxWaitSeconds 仍然"在播"（SDK 没回调）→ 强制复位插屏状态并补弹。
    /// 所有分支都走 NotifyInterstitialClosed / ForcePlayDeferredSettlementGiftPopup，
    /// 由它们统一做「结算页是否还在」「是否有更优先弹窗」的复核。
    /// </summary>
    private System.Collections.IEnumerator CoSettlementGiftWaitInterstitial()
    {
        float startTime = Time.realtimeSinceStartup;
        float nextProbeAt = startTime + InterstitialDeferGraceSeconds;
        bool seenShowing = false;

        while (Time.realtimeSinceStartup - startTime < InterstitialDeferMaxWaitSeconds)
        {
            // 被取消 / 已被事件式回调消费 → 直接退出
            if (!_settlementGiftDeferredForInterstitial || !_settlementGiftPopupPending)
            {
                _settlementGiftDeferCo = null;
                yield break;
            }

            bool showing = AdRuleManager.Instance != null && AdRuleManager.Instance.IsInterstitialShowing;
            if (showing) seenShowing = true;

            if (seenShowing)
            {
                // 插屏开始过 → 它一停就补弹
                if (!showing)
                {
                    _settlementGiftDeferCo = null;
                    NotifyInterstitialClosed();
                    yield break;
                }
            }
            else if (Time.realtimeSinceStartup >= nextProbeAt)
            {
                // CanShowInterstitial() 每次都会打日志、且含每日首关的概率判定，不宜高频调用 → 1 秒探一次
                nextProbeAt = Time.realtimeSinceStartup + 1f;
                if (AdRuleManager.Instance == null || !AdRuleManager.Instance.CanShowInterstitial())
                {
                    _settlementGiftDeferCo = null;
                    Debug.Log("[Shop][结算礼包] 让位期间插屏始终没有开始播放（规则已不允许播）→ 立即补弹礼包");
                    NotifyInterstitialClosed();
                    yield break;
                }
            }

            yield return new WaitForSecondsRealtime(InterstitialDeferPollSeconds);
        }

        if (!_settlementGiftDeferredForInterstitial || !_settlementGiftPopupPending)
        {
            _settlementGiftDeferCo = null;
            yield break;
        }

        // 超时：插屏状态一直挂着（SDK 无回调 / 点播卡死）→ 强制收尾，绝不让礼包被吞掉
        Debug.LogWarning($"[Shop][结算礼包] 礼包等插屏超过 {InterstitialDeferMaxWaitSeconds:F0}s 仍无结束信号" +
                         "（插屏大概率播放失败/回调丢失）→ 强制补弹礼包弹窗");

        if (AdRuleManager.Instance != null)
            AdRuleManager.Instance.ForceResetInterstitialState("礼包等插屏超时");

        _settlementGiftDeferCo = null;
        ForcePlayDeferredSettlementGiftPopup("等插屏超时兜底");
    }

    /// <summary>
    /// 插屏播放结束（已关闭）时由 AdRuleManager 回调。
    /// 只有处于「礼包让位给插屏」状态时才有动作：立刻补弹礼包弹窗。
    /// </summary>
    public void NotifyInterstitialClosed()
    {
        if (!_settlementGiftDeferredForInterstitial) return;
        if (!_settlementGiftPopupPending) { _settlementGiftDeferredForInterstitial = false; return; }

        // 插屏期间玩家可能已经离开结算页（点下一关 / 回主页）→ 不在关卡画面里硬弹礼包
        // ★ StageFinishView：六边形玩法的结算页。以前这里只认 ChessFinishView（拼字结算）和主页，
        //   六边形结算让位给插屏后，插屏一关就被判成"结算页已关闭"→ 礼包直接被取消，
        //   玩家整轮活动期都看不到这个推送礼包。
        bool stillOnSettlement = SystemManager.Instance != null
                                 && (SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView)
                                     || SystemManager.Instance.PanelIsShowing(PanelType.StageFinishView)
                                     || SystemManager.Instance.PanelIsShowing(PanelType.PrimaryInterface));
        if (!stillOnSettlement)
        {
            _settlementGiftDeferredForInterstitial = false;
            CancelPreparedSettlementGiftPopup("插屏结束时结算页/主页已关闭");
            return;
        }

        // 插屏刚关，页面上可能还有更优先的弹窗（七日胜利 / 灯明心悟 / 锦鲤竞速…）接着弹
        if (IsSettlementOtherPopupShowing())
        {
            _settlementGiftDeferredForInterstitial = false;
            CancelPreparedSettlementGiftPopup("插屏结束后仍有更优先的结算页弹窗在展示");
            return;
        }

        _settlementGiftDeferredForInterstitial = false;
        _settlementGiftPopupPending = false;
        Debug.Log($"[Shop][结算礼包] 插屏已关闭 → 补弹礼包弹窗: kind={CurrentSettlementGift}, 礼包={GetSettlementGiftPackId()}");

        // 走到这里说明插屏已经结束（或被强制判定结束）→ 绕过入口处的「插屏在播」闸门，
        // 否则状态没来得及复位时会再次 defer，礼包又被挂起一轮。
        OpenSettlementGiftPopupInternal(ignoreInterstitialGate: true);
    }

    /// <summary>
    /// 强制补弹：已经确定插屏不会再播 / 插屏异常卡死时，直接弹礼包（不再走让位闸门）。
    /// 与 NotifyInterstitialClosed 的区别：这条路径自己清理让位与待弹标记，不需要外部先复位插屏状态。
    /// </summary>
    private void ForcePlayDeferredSettlementGiftPopup(string reason)
    {
        if (!_settlementGiftPopupPending) return;

        _settlementGiftDeferredForInterstitial = false;
        _settlementGiftPopupPending = false;
        Debug.LogWarning($"[Shop][结算礼包] {reason} → 强制补弹礼包弹窗: " +
                         $"kind={CurrentSettlementGift}, 礼包={GetSettlementGiftPackId()}");

        OpenSettlementGiftPopupInternal(ignoreInterstitialGate: true);
    }

    /// <summary>
    /// 取消「待弹出」的结算礼包弹窗。
    /// ★ 2026-11-21：以前这里<b>保留</b>结算页按钮的登记（玩家仍可手动点开），现在连入口一起撤 ——
    ///   本次礼包弹窗没能真正弹出来，就不该在结束页留入口。
    /// 用于结算页要弹更优先的弹窗（插屏 / 七日胜利 / 灯明心悟 / 锦鲤竞速…）时。
    /// </summary>
    public void CancelPreparedSettlementGiftPopup(string reason)
    {
        if (!_settlementGiftPopupPending) return;

        _settlementGiftPopupPending = false;
        _settlementGiftDeferredForInterstitial = false;
         Debug.Log($"[Shop][结算礼包] 取消本次礼包弹窗（{reason}），入口一并撤销: " +
                $"kind={CurrentSettlementGift}, 礼包={GetSettlementGiftPackId()}");

        ClearSettlementGift($"礼包弹窗被取消，撤销入口（{reason}）");
    }

    /// <summary>结算页是否指定类型（破冰 / 复购）的礼包可售。</summary>
    public bool HasSettlementGift(SettlementGiftKind kind)
    {
        return kind != SettlementGiftKind.None && CurrentSettlementGift == kind;
    }

    /// <summary>
    /// 登记结算页礼包并立刻弹出 AdsDiscountScreen。
    /// 调用方：TryShowBreakIcePopup（破冰）/ ShowRepurchasePopup（复购）。
    /// 处于「预登记」状态（PrepareSettlementGift）时只登记数据，弹窗留给 PlayPreparedSettlementGiftPopup；
    /// 入口按钮在这两种情况下都<b>先不显示</b>，等弹窗真正打开时由 OpenSettlementGiftPopup 点亮。
    /// </summary>
    public void ShowSettlementGift(SettlementGiftKind kind, ShopDataItem displayItem, System.DateTime endTime,
                                   int bonusGold = 0, string bonusPackId = null)
    {
        // ★ 本次结算会被更优先的弹窗占位：既不出礼包弹窗，也不登记入口（需求 2026-11-21）。
        if (_settlementGiftPopupSuppressed)
        {
            _settlementGiftPopupPending = false;
            _breakIcePopupCommitPending = false;   // 本次不弹窗 → 不记账
            _removeAdsDayPopupCommitPending = false; // 本次不弹窗 → 不记账
            _repurchasePopupCommitPending = false; // 本次不弹窗 → 不记账
             Debug.Log($"[Shop][结算礼包] 本次结算不弹窗（{_settlementGiftSuppressReason}），也不出入口: " +
                    $"kind={kind}, 礼包={displayItem?.produceNameId}");
            return;
        }

        // 预登记阶段先只存数据（入口隐藏），等 OpenSettlementGiftPopup 真正弹窗后再点亮入口
        RegisterSettlementGift(kind, displayItem, endTime, bonusGold, bonusPackId, entryVisible: false);

        if (CurrentSettlementGift == SettlementGiftKind.None) return;   // 登记失败（礼包为空）

        if (_suspendGiftPopup)
        {
            _settlementGiftPopupPending = true;
             Debug.Log($"[Shop][结算礼包] 预登记（暂不弹窗）kind={kind}，等结算页展示后再弹");
            return;
        }

        OpenSettlementGiftPopup();
    }

    /// <summary>
    /// 只登记结算页礼包、<b>不弹窗</b>（结算页的「破冰礼包 / 限时折扣礼包」按钮据此显示）。
    /// 场景：礼包在本活动期已经主动弹过一次 → 后续结算只保留按钮，不再主动弹出。
    /// 这类调用说明「弹窗出现过」，所以默认 entryVisible = true。
    /// </summary>
    public void RegisterSettlementGift(SettlementGiftKind kind, ShopDataItem displayItem, System.DateTime endTime,
                                       int bonusGold = 0, string bonusPackId = null, bool entryVisible = true)
    {
        if (displayItem == null)
        {
             Debug.Log($"[Shop]RegisterSettlementGift 跳过: 礼包为空 (kind={kind})");
            return;
        }

        CurrentSettlementGift = kind;
        _settlementGiftItem = displayItem;
        _settlementGiftEndTime = endTime;
        _settlementGiftBonusGold = bonusGold;
        _settlementGiftBonusPackId = bonusPackId;
        SettlementGiftEntryVisible = entryVisible;

        // ★ 破冰 / 复购礼包在活动期间允许【反复购买】，所以这里不恢复任何「已购买」锁：
        //   每关结算重新登记都可以再次打开弹窗购买，直到活动倒计时结束。
         Debug.Log($"[Shop]RegisterSettlementGift: 登记结算页礼包 kind={kind}, item={displayItem.produceNameId}, " +
                $"入口可见={entryVisible}, " +
                $"endTime={(endTime == System.DateTime.MinValue ? "无限时" : endTime.ToString("yyyy-MM-dd HH:mm:ss"))}, 加赠={bonusGold}");

        NotifySettlementGiftChanged();
    }

    // ======================= 结算页礼包：成交状态 =======================

    /// <summary>
    /// 结算页礼包「已成交」状态。
    /// ★ 需求（2026-12-07）：复购礼包在<b>活动期间也只能购买一次</b>，成交后入口立即消失，
    ///   本活动期不再重新登记 / 不再弹窗（与破冰礼包同口径）。
    /// 破冰由 IsBreakIcePurchasedInCurrentOffer 单独判定，这里只在复购成交后返回 true。
    /// </summary>
    public bool IsSettlementGiftPurchased =>
        CurrentSettlementGift == SettlementGiftKind.Repurchase && IsRepurchasePurchasedInCurrentOffer;

    /// <summary>
    /// 结算页礼包登记变化事件（登记 / 清空 / 购买 / 过期）。
    /// 结算页与主页的「破冰礼包 / 限时折扣礼包」入口都订阅它来刷新显隐。
    /// </summary>
    public event System.Action OnSettlementGiftChanged;

    private void NotifySettlementGiftChanged()
    {
        OnSettlementGiftChanged?.Invoke();
    }

    /// <summary>
    /// 结算页礼包按钮点击：用登记过的数据再次打开弹窗（弹窗关掉也能重开）。
    /// </summary>
    public void OpenSettlementGiftPopup()
    {
        OpenSettlementGiftPopupInternal(ignoreInterstitialGate: false);
    }

    /// <summary>
    /// 真正弹结算礼包弹窗。
    /// </summary>
    /// <param name="ignoreInterstitialGate">
    /// true = 跳过入口处「插屏正在播 → 让位」的闸门。
    /// 只给"已经确认插屏结束（或判定插屏异常）"的补弹路径用，否则会二次让位、礼包又被挂起。
    /// </param>
    private void OpenSettlementGiftPopupInternal(bool ignoreInterstitialGate)
    {
        if (CurrentSettlementGift == SettlementGiftKind.None || _settlementGiftItem == null)
        {
            LogShop("OpenSettlementGiftPopup 跳过: 当前结算页没有可售礼包");
            return;
        }

        // ★ 统一兜底：插屏正在播 → 礼包弹窗让位，等插屏关闭后由
        //   AdRuleManager.NotifyInterstitialClosed() 补弹（两个全屏营销不叠，礼包也不丢）。
        //
        //   为什么必须放在这里而不是只放在 PlayPreparedSettlementGiftPopup：
        //   拼字结算（ChessStageController → PrepareSettlementGift → PlayPreparedSettlementGiftPopup）
        //   走的是预登记 + 让位流程，没问题；但六边形结算（StageHexController.PlayCompletionEffects）
        //   是「先拉起插屏，1.5s 后直接调 TryShowSettlementGiftPopup → ShowSettlementGift →
        //   OpenSettlementGiftPopup」，绕过了预登记，也让位判断落空 ——
        //   于是 IAA 层破冰礼包（结算页推送礼包）会直接盖在正在播放的插屏上。
        //   这里做最后一道闸门，任何调用路径都绕不过去。
        if (!ignoreInterstitialGate
            && AdRuleManager.Instance != null
            && AdRuleManager.Instance.IsInterstitialShowing)
        {
            _settlementGiftPopupPending = true;
            DeferSettlementGiftPopupForInterstitial("弹窗到点时关卡插屏正在播（通用兜底）");
            return;
        }

        // ★ 破冰 / 复购礼包在活动期间允许反复购买：这里不再做「已购买」拦截，也不弹「该礼包已购买」提示。
        //   只要活动倒计时未结束（入口还在），点一次就以登记的数据重新打开弹窗，可以继续买。

        GiftPopupMode mode = CurrentSettlementGift == SettlementGiftKind.BreakIce
            ? GiftPopupMode.BreakIce
            : GiftPopupMode.Repurchase;

        // ★ 记录「破冰弹窗真的弹出来过」：主页入口只在结束页弹过窗之后才允许补登记，
        //   启动直接进主页时不能抢先把入口亮出来（需求：先结束页弹窗 → 之后主页/结束页都展示）。
        //   复购同理（下面 HasRepurchasePopupShown）。
        // ★ 去广告一天礼包（RemoveAdsDay）沿用破冰弹窗层级/样式（GiftPopupMode.BreakIce），
        //   记账走自己那套 48 小时限时状态，不污染破冰的次数/冷却。
        bool isRemoveAdsDayPack = _settlementGiftItem != null
                                  && _settlementGiftItem.produceNameId == ProductRemoveAdsDaily;

        if (mode == GiftPopupMode.BreakIce)
        {
            if (isRemoveAdsDayPack)
            {
                CommitRemoveAdsDayPopupStateOnShow();
            }
            else
            {
                MarkBreakIcePopupShown();
                CommitBreakIcePopupStateOnShow();
            }
        }
        else
        {
            MarkRepurchasePopupShown();
            CommitRepurchasePopupStateOnShow();
        }

        SetPendingGiftPopup(_settlementGiftItem, mode, _settlementGiftEndTime);
        SetPendingGiftBonus(_settlementGiftBonusPackId, _settlementGiftBonusGold);

        // ★ 弹窗真的弹出来了 → 这时候才允许结束页 / 主页显示礼包入口（需求 2026-11-21）。
        //   先置位再 Notify，UI 收到的就是"该亮入口了"，按钮跟着弹窗一起淡入。
        if (!SettlementGiftEntryVisible)
        {
            SettlementGiftEntryVisible = true;
            NotifySettlementGiftChanged();
        }

        if (SystemManager.Instance != null)
            SystemManager.Instance.ShowPanel(PanelType.AdsDiscountScreen);

         Debug.Log($"[Shop]OpenSettlementGiftPopup: kind={CurrentSettlementGift}, item={_settlementGiftItem.produceNameId}");
    }

    /// <summary>
    /// 破冰礼包弹窗**真正打开**时才记账：累计次数 +1、写入本轮冷却起点。
    ///
    /// 只有 <c>_breakIcePopupCommitPending</c> 为 true（本次结算预登记了一个待弹的破冰礼包）才动作：
    ///   - 主页「只登记入口」（entryOnly）不置该标记 → 不消耗次数/冷却；
    ///   - 本活动期已弹过、只保留按钮的分支也不会走到这里；
    ///   - 预登记后被插屏/其它弹窗/离开结算页取消 → 标记被清掉，同样不记账。
    /// </summary>
    private void CommitBreakIcePopupStateOnShow()
    {
        if (!_breakIcePopupCommitPending) return;
        _breakIcePopupCommitPending = false;

        BreakIcePopupCount = BreakIcePopupCount + 1;
        SaveBreakIcePopupState(_settlementGiftEndTime, BreakIcePopupCount);
        _lastBreakIcePopupTime = System.DateTime.Now;
    }

    /// <summary>
    /// 复购礼包弹窗**真正打开**时才记账：写入本活动期的展示时间 / 倒计时结束时间 / 展示的礼包。
    ///
    /// 只有 <c>_repurchasePopupCommitPending</c> 为 true（本次结算预登记了一个待弹的复购礼包）才动作：
    ///   - 本活动期已弹过、只保留按钮的分支（RegisterRepurchaseSettlementButton）不置该标记；
    ///   - 预登记后被插屏 / 其它弹窗 / 离开结算页取消 → 标记被清掉，同样不记账；
    ///   - 玩家从结算页按钮手动重开弹窗也不会重复记账（标记已被消费）。
    /// </summary>
    private void CommitRepurchasePopupStateOnShow()
    {
        if (!_repurchasePopupCommitPending) return;
        _repurchasePopupCommitPending = false;

        SaveRepurchaseLastPopupTime(System.DateTime.Now);
        SaveRepurchaseLastPopupEndTime(_settlementGiftEndTime, _settlementGiftBonusPackId);
        LogShop($"[Shop][复购] 弹窗真正打开 → 记录本活动期展示: 限时截止={_settlementGiftEndTime:yyyy-MM-dd HH:mm:ss}, " +
                $"礼包={_settlementGiftBonusPackId}");
    }

    /// <summary>清空结算页礼包登记（换结算 / 离开结算页 / 活动限时结束）。</summary>
    public void ClearSettlementGift(string reason)
    {
        _settlementGiftPopupPending = false;
        _settlementGiftDeferredForInterstitial = false;
        // ★ 还没真正弹窗 → 预登记的破冰不记账（否则会变成"没弹过却已消耗次数/冷却"）
        _breakIcePopupCommitPending = false;
        _removeAdsDayPopupCommitPending = false;
        // ★ 复购同理：没弹过就不该记「本活动期已展示」，否则之后整轮只出按钮
        _repurchasePopupCommitPending = false;

        // 入口可见性必须无条件复位：哪怕登记已被清掉（kind=None），也不能留下"入口还亮着"的鬼状态
        bool entryWasVisible = SettlementGiftEntryVisible;
        SettlementGiftEntryVisible = false;

        if (CurrentSettlementGift == SettlementGiftKind.None)
        {
            if (entryWasVisible) NotifySettlementGiftChanged();
            return;
        }

        CurrentSettlementGift = SettlementGiftKind.None;
        _settlementGiftItem = null;
        _settlementGiftEndTime = System.DateTime.MinValue;
        _settlementGiftBonusGold = 0;
        _settlementGiftBonusPackId = null;

         Debug.Log($"[Shop]ClearSettlementGift: {reason}");

        NotifySettlementGiftChanged();
    }

    /// <summary>
    /// 结算页登记礼包的限时截止时间（结算页按钮倒计时用）。
    /// 没有登记 / 该礼包没有倒计时 → DateTime.MinValue。
    /// </summary>
    public System.DateTime GetSettlementGiftEndTime()
    {
        if (CurrentSettlementGift == SettlementGiftKind.None) return System.DateTime.MinValue;
        return _settlementGiftEndTime;
    }

    /// <summary>结算页登记礼包的 ID（日志 / 排查用）。</summary>
    public string GetSettlementGiftPackId()
    {
        return _settlementGiftItem != null ? _settlementGiftItem.produceNameId : string.Empty;
    }

    private Dictionary<int, ShopLimitData> shoplimitDatas = new Dictionary<int, ShopLimitData>();
    private List<ShopDataItem> _limitAdsGifts = new List<ShopDataItem>();

    public Action<string, bool> UpdateAdsBtnUI;
    public Dictionary<int, GameObject> shopItemsTipsPanel = new Dictionary<int, GameObject>();
    [HideInInspector] public bool paysuccess;

    /// <summary>
    /// 本次「道具弹窗曝光」期间是否真的拉起过系统收银台（不管最终支付成功还是取消）。
    /// 由 GetItemScreen.OnEnable 复位、OnPurchaseCanceled 置位。
    /// 用途：关闭弹窗时判断这次曝光是不是"点过支付又退出"，用于把 +3 和这次取消绑成同一事件。
    /// </summary>
    [HideInInspector] public bool payinvoked;

    /// <summary>
    /// 本次曝光里「转化失败 +5」是否真的加上了（被 30 秒节流拦下 / 第 1 档跳过时都是 false）。
    /// 用途：关闭弹窗时决定那笔「曝光未支付 +3」要不要跟随同一事件豁免 30 秒节流。
    /// 需求口径：首次点支付又退出，且金币&lt;80、灯泡火箭=0 → F 变化 = +5（取消）+ 3（曝光未支付）。
    /// </summary>
    [HideInInspector] public bool payfailapplied;

    // ======================= 推荐位决策共享状态 =======================

    private Dictionary<string, ShopRecommendConfig> _recommendConfigs = new Dictionary<string, ShopRecommendConfig>();

    private Dictionary<string, bool> _slotLockedThisLevel = new Dictionary<string, bool>();
    private Dictionary<string, ShopDataItem> _slotLastShownPack = new Dictionary<string, ShopDataItem>();

    private Dictionary<string, int> _payInvokeCount = new Dictionary<string, int>();
    private readonly Dictionary<int, int> _tierBuyCount = new Dictionary<int, int>();
    private readonly Dictionary<RecommendSlot, string> _shownNewcomer = new Dictionary<RecommendSlot, string>();

    /// <summary>
    /// 本关唯一允许出「新人礼」的推荐位槽（灯泡 / 复活 / 火箭）。
    /// 进入关卡时一次性决出，避免"先点开的弹窗先拿到新人礼"导致三个槽各出一个。
    /// </summary>
    private RecommendSlot? _newcomerOwner;
    private bool _newcomerOwnerResolved;
    /// <summary>上次做新人礼重置的关卡号，用于"同关重进不重置"</summary>
    private int _newcomerResetStage = -1;

    private ShopDataItem _lastPurchasedPack;

    // ======================= 道具折扣状态 =======================

    private ShopDiscountConfig _discountConfig = new ShopDiscountConfig();
    private int _bulbDiscountToday;
    private int _rocketDiscountToday;
    private string _discountDate = "";
    private DateTime _lastBulbDiscountTime;
    private DateTime _lastRocketDiscountTime;
    private bool _bulbDiscountConsumed;
    private bool _rocketDiscountConsumed;

    /// <summary>
    /// 折扣「已触发、尚未使用」状态：由 TryTrigger* 置位、OnDiscountUsed / 跨天清位。
    /// 道具弹窗据此判断本次打开是否走「折扣价 + 数量回到 1」的特殊逻辑。
    /// 同一时间只允许一个道具处于折扣态（需求：道具折扣只限一个道具）。
    /// </summary>
    private bool _bulbDiscountActive;
    private bool _rocketDiscountActive;

    // ======================= 激励视频/插屏赠礼状态 =======================
    // ★ 2026-12-14：赠礼计数与「首个广告已发」标记统一收到 AdRuleManager + UserData（随存档落盘、自然日重置），
    //   这里不再保留内存态字段，避免重启游戏后又能刷一遍赠礼。

    [Header("商店模式")]
    public ShopMode shopMode = ShopMode.FixedStore;

    private void Awake()
    {
        if (shopManager == null)
        {
            shopManager = this;
            DontDestroyOnLoad(gameObject);
        }
    }

    void Start()
    {
        TextAsset data = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "shop");
        if (data != null)
        {
            ParseShopItems(data.text);
             Debug.Log($"[Shop]Start: 商店商品解析完成, 商品总数={allShopItems.Count}, shopItems={shopItems.Count}");
        }
        else
        {
            Debug.LogError("Failed to load CSV data.");
        }

        paysuccess = false;

        LoadRuntimeConfigs();

        // ★ 调试开关（LogManager 上勾选）：启动时先清掉「永久去广告」状态 + 对应购买记录
        //   （= 彻底回到没买过去广告的新号），再 Initialize 重建限购缓存
        if (LogManager.ClearPermanentRemoveAdsOnStart)
            ClearPermanentRemoveAds("LogManager 启动开关", blockRestore: true, clearPurchaseRecords: true);
        else if (IsPermanentRemoveAdsRestoreBlocked())
            LogShop("[去广告] 当前处于「永久去广告补单拦截」状态（之前调试清除留下）：" +
                    "平台已购订单不会补发回来；重新购买永久去广告或 GM 重置存档可解除");

        Initialize();

         Debug.Log($"[Shop]Start 完成: shopMode={shopMode}, 推荐位配置数={_recommendConfigs.Count}, 限购数据={shoplimitDatas.Count}, 限时礼包={_limitAdsGifts.Count}");
    }

    private void LoadRuntimeConfigs()
    {
        LoadBulbBoxConfig();
        LoadRocketBoxConfig();
        LoadClockBoxConfig();
        LoadDynamicStoreConfig();
        LoadLayerConfig();
        LoadHolidayWeekendTable();
        LoadDiscountConfig();

         Debug.Log($"[Shop]LoadRuntimeConfigs 完成: 推荐位配置数={_recommendConfigs.Count}, 折扣开关={_discountConfig.enable}, 灯泡每日={_discountConfig.bulbDailyLimit}, 火箭每日={_discountConfig.rocketDailyLimit}, 间隔={_discountConfig.triggerInterval}s");
    }

    private void LoadClockBoxConfig()
    {
        TextAsset rec = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "shop_clockbox");
        if (rec != null)
        {
            ParseRecommendConfigs(rec.text);
             //Debug.Log($"[Shop]LoadClockBoxConfig: 从 Bundle 加载 shop_clockbox");
        }
        else
        {
             Debug.Log($"[Shop]LoadClockBoxConfig: 未找到 shop_clockbox, 使用默认值");
        }
    }

    public void Initialize()
    {
        shoplimitDatas = GameDataManager.Instance.UserData.limitShopItems
            .Where(x => x != null)
            .GroupBy(x => x.id)
            .ToDictionary(g => g.Key, g => g.First());
        _limitAdsGifts = GetLimitAdsGifts();

         Debug.Log($"[Shop]Initialize: 限购数据={shoplimitDatas.Count}, 限时礼包={_limitAdsGifts.Count}");
    }

    public void RefreshLimitData()
    {
        shoplimitDatas = GameDataManager.Instance.UserData.limitShopItems
            .Where(x => x != null)
            .GroupBy(x => x.id)
            .ToDictionary(g => g.Key, g => g.First());
        _limitAdsGifts = GetLimitAdsGifts();

         Debug.Log($"[Shop]RefreshLimitData: 限购数据={shoplimitDatas.Count}, 限时礼包={_limitAdsGifts.Count}");
    }

    /// <summary>
    /// 存档被整体重置（GM 重置游戏数据 / 清档 / 新号）后，重建商店的全部运行时缓存。
    ///
    /// 为什么需要专门做一次：`UserData.InitData()` 只是把存档字段归零、换掉 limitShopItems 整张表，
    /// 而 ShopManager 里这些缓存不会自动跟着变，会留下"重置前的旧状态"：
    ///   - `shoplimitDatas` / `_limitAdsGifts` → 旧对象变孤儿，之后写入 F 全部落在表外；
    ///   - `_slotLastShownPack` / `_shownNewcomer` / `_slotLockedThisLevel` → 重开界面时
    ///     仍按重置前的展示记录做决策变化判定与回显，看起来就像"没有重新计算权重"；
    ///   - `_slot1Decision` → 共享 1 号位决策不重算，直接返回旧结果；
    ///   - `_propVideoTimes` → 当日视频次数还按重置前的缓存走。
    /// 重置的语义是"回到干净新号"，所以这些必须一起清。
    /// </summary>
    public void OnGameDataWiped(string reason = "重置游戏数据")
    {
        RefreshLimitData();

        _slotLastShownPack.Clear();
        _slotLockedThisLevel.Clear();
        _shownNewcomer.Clear();
        ResetSlot1Decision(reason);

        paysuccess = false;
        _lastPurchasedPack = null;

        // 视频次数按 UserData.adLimit 重新加载（存档已被 InitData 归零）
        _propVideoTimes = null;
        _propVideoTimesLoaded = false;

        LogShop($"[Shop]存档已重置，运行时缓存重建完成（{reason}）：限购={shoplimitDatas.Count}, 限时礼包={_limitAdsGifts.Count}");
    }

    // ======================= 日志 =======================

    /// <summary>
    /// 商店日志（关键事件：进店、推荐位决策、购买、售罄、限购）。
    /// 开关在 LogManager 上（enableShopLog，默认开启）；落盘策略见 LogManager.ShopLog。
    /// </summary>
    private void LogShop(string message)
    {
        LogManager.ShopLog(message);
    }

    // ======================= 审核配置加载与解析 =======================

    public void StartAuditStatusLoad()
    {
        StartCoroutine(LoadAuditStatusConfigRoutine());
    }

    private IEnumerator LoadAuditStatusConfigRoutine()
    {
        AuditConfig.ResetToDefault();
        IsAuditConfigReady = false;

        bool isDone = false;
        bool localConfigApplied = false;
        GameConfigResponse serverResponse = null;

        yield return new WaitForSeconds(2f);

#if UNITY_OPENHARMONY
        AuditConfigKey = "AuditStatus";
#else
        AuditConfigKey = "Zen_AuditStatus_AZ";
#endif

        yield return APIGateway.Instance.GameConfigApi.GetGameConfig(
            AuditConfigKey,
            onSuccess: (response) => { serverResponse = response; isDone = true; },
            onError: (err) =>
            {
                Debug.LogWarning($"[{AuditConfigKey}] 在线拉取失败，准备使用本地兜底: {err}");
                TextAsset localAuditAsset = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", AuditConfigKey);
                if (localAuditAsset != null && !string.IsNullOrEmpty(localAuditAsset.text))
                {
                    ParseAuditStatusConfig(localAuditAsset.text, "本地预载(防闪烁)");
                    localConfigApplied = true;
                }
                else
                {
                    AuditConfig.AuditStatusSwitch = true;
                    AuditConfig.ZenSwitch = false;
                }
                isDone = true;
            }
        );

        float timeout = AuditRequestTimeout;
        while (!isDone && timeout > 0f)
        {
            timeout -= Time.deltaTime;
            yield return null;
        }

        if (serverResponse != null && !string.IsNullOrEmpty(serverResponse.CsvString))
        {
            string localVersion = Application.version.Trim();
            string configVersion = serverResponse.Version != null
                ? serverResponse.Version.Trim() : string.Empty;

            if (string.Equals(localVersion, configVersion, StringComparison.OrdinalIgnoreCase))
                ParseAuditStatusConfig(serverResponse.CsvString,
                    $"服务端下发 (匹配版本: {localVersion})");
            else
            {
                AuditConfig.ResetToDefault();
                Debug.Log($"{AuditConfigKey} 版本号不一致 (本地:{localVersion} vs 服务器配置:{configVersion})，忽略配置，审核关。");
            }
        }
        else if (localConfigApplied)
        {
            // 已经用本地表兜底解析过了，这里不能再 Reset：否则本地预载等于白读
            Debug.Log($"{AuditConfigKey} 无有效服务端配置，沿用本地表配置 (审核开={AuditConfig.IsAuditOpen})。");
        }
        else
        {
            AuditConfig.ResetToDefault();
            Debug.LogWarning($"{AuditConfigKey} 无有效服务端配置，使用默认审核关。");
        }

        IsAuditConfigReady = true;
        OnAuditConfigLoaded?.Invoke();

         Debug.Log($"[Shop]{AuditConfigKey} 审核配置就绪: IsAuditOpen={AuditConfig.IsAuditOpen}, " +
                $"FixedWhitelist={AuditConfig.AuditFixedShopItemIds.Count}, " +
                $"LampWhitelist={AuditConfig.GetPropShopItems(PropShopType.Lamp).Count}, " +
                $"RocketWhitelist={AuditConfig.GetPropShopItems(PropShopType.Rocket).Count}, " +
                $"ReviveWhitelist={AuditConfig.GetPropShopItems(PropShopType.Revive).Count}");
    }

    private void ParseAuditStatusConfig(string csvText, string source)
    {
        try
        {
            AuditConfig.ResetToDefault();

            List<List<string>> records = SplitCsvLines(csvText);
            if (records == null || records.Count <= 2)
            {
                Debug.LogWarning($"{AuditConfigKey} CSV 行数不足，使用默认审核关 (来源: {source})");
                return;
            }

            List<string> fields = records[2];
            if (fields == null || fields.Count < 1)
            {
                Debug.LogWarning($"{AuditConfigKey} CSV 字段不足，使用默认审核关 (来源: {source})");
                return;
            }

            AuditConfig.AuditStatusSwitch = GetAuditBool(fields, 0);
            AuditConfig.ZenSwitch = GetAuditBool(fields, 1);

            string lotusRaw = GetAuditField(fields, 2);
            if (!string.IsNullOrEmpty(lotusRaw))
            {
                string[] lotus = lotusRaw.Split('_');
                int appear = 0, unlock = 0;
                if (lotus.Length >= 1) int.TryParse(lotus[0], out appear);
                if (lotus.Length >= 2) int.TryParse(lotus[1], out unlock);
                AuditConfig.LotusHeartAppearCondition = appear;
                AuditConfig.LotusHeartUnlockCondition = unlock;
            }

            // ★ 新增的两个审核子开关（Gold6 替代金币视频位 / 破冰周卡解锁主页入口）：
            //   线上服务端配置表可能还没补这两列，列缺失时按「审核态默认开启」处理，
            //   显式填 0 才关闭 —— 否则新需求会因为列不存在而永远不生效。
            AuditConfig.Gold6ReplaceVideoPos = GetAuditBoolDefaultOn(fields, 3);
            AuditConfig.RemoveAdsWeeklyUnlockHome = GetAuditBoolDefaultOn(fields, 4);

            AuditConfig.AuditFixedShopItemIds.Clear();
            AuditConfig.AuditFixedShopItemIds.AddRange(
                ParseAuditIdList(GetAuditField(fields, 5)));

            FillAuditPropShopItems(fields, 6, PropShopType.Lamp);
            FillAuditPropShopItems(fields, 7, PropShopType.Rocket);
            FillAuditPropShopItems(fields, 8, PropShopType.Revive);

             Debug.Log($"[Shop]{AuditConfigKey} 解析完成，来源【{source}】 | " +
                    $"AuditStatusSwitch={AuditConfig.IsAuditOpen}, " +
                    $"Gold6ReplaceVideoPos={AuditConfig.Gold6ReplaceVideoPos}, " +
                    $"RemoveAdsWeeklyUnlockHome={AuditConfig.RemoveAdsWeeklyUnlockHome}");
        }
        catch (Exception ex)
        {
            AuditConfig.ResetToDefault();
            Debug.LogError($"{AuditConfigKey} 解析异常，回默认审核关 (来源: {source}): {ex.Message}");
        }
    }

    private static void FillAuditPropShopItems(List<string> fields, int index, PropShopType type)
    {
        List<string> target = AuditConfig.GetPropShopItems(type);
        target.Clear();
        target.AddRange(ParseAuditIdList(GetAuditField(fields, index)));
    }

    private static string GetAuditField(List<string> fields, int index)
    {
        if (fields == null || index < 0 || index >= fields.Count) return string.Empty;
        return fields[index] != null ? fields[index].Trim().Trim('"') : string.Empty;
    }

    private static bool GetAuditBool(List<string> fields, int index)
        => GetAuditField(fields, index) == "1";

    /// <summary>
    /// 布尔字段读取，「列缺失 / 空值」时默认 true。
    /// 用于后加的审核子开关：老配置表里没有这一列时不至于把新需求整条关掉。
    /// </summary>
    private static bool GetAuditBoolDefaultOn(List<string> fields, int index)
    {
        string raw = GetAuditField(fields, index);
        if (string.IsNullOrEmpty(raw)) return true;
        return raw == "1";
    }

    private static List<string> ParseAuditIdList(string raw)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(raw)) return result;

        string[] parts = raw.Split(new[] { '|', ';' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string p in parts)
        {
            string id = p.Trim();
            if (!string.IsNullOrEmpty(id)) result.Add(id);
        }
        return result;
    }

    // ======================= 审核业务 =======================

    /// <summary>
    /// 按 produceNameId 获取商店商品（供广告失败弹窗等外部模块读取单道具商品的价格/折扣/文案）。
    /// </summary>
    public ShopDataItem GetShopItemByProduceName(string produceNameId)
    {
        if (string.IsNullOrEmpty(produceNameId)) return null;
        return allShopItems.FirstOrDefault(x => x.produceNameId == produceNameId);
    }

    private List<ShopDataItem> GetItemsByIds(List<string> ids)
    {
        var result = new List<ShopDataItem>();
        foreach (string id in ids)
        {
            if (string.IsNullOrEmpty(id)) continue;
            ShopDataItem item = allShopItems.FirstOrDefault(x => x.produceNameId == id);
            if (item != null) result.Add(item);
            else  Debug.Log($"[Shop][AuditStatus] 商品ID无效或未配置: {id}");
        }
        return result;
    }

    // 审核开时按分类函数收集 allShopItems 中所有匹配礼包（去重、只保留可售商品）
    private List<ShopDataItem> CollectAuditPacks(Predicate<string> matchId)
    {
        var result = new List<ShopDataItem>();
        var seen = new HashSet<string>();

        foreach (var item in allShopItems)
        {
            if (item == null || string.IsNullOrEmpty(item.produceNameId)) continue;
            if (seen.Contains(item.produceNameId)) continue;
            if (!matchId(item.produceNameId)) continue;
            if (item.purchaseType < 0) continue; // 仅数据，不售卖

            seen.Add(item.produceNameId);
            result.Add(item);
        }
        return result;
    }

    /// <summary>
    /// 审核固定商店商品列表。
    /// 审核关返回空列表；审核开：
    ///  - 白名单非空 → 按白名单顺序；
    ///  - 白名单为空 → 所有动态商店礼包（NewcomerBox / SpecialPackageA/B / BoxTime / Box0~9），
    ///    排除 Gold3，补入特惠礼包A/B，排序：新手礼包 → 特惠A → 特惠B → 其余按 sort。
    /// Gold6 若配置替代金币视频点，则不在固定商店网格重复展示。
    /// </summary>
    public List<ShopDataItem> GetAuditFixedStoreItems()
    {
        if (!AuditConfig.IsAuditOpen) return new List<ShopDataItem>();

        List<ShopDataItem> result;

        if (AuditConfig.HasAuditFixedShopWhitelist)
        {
            result = GetItemsByIds(AuditConfig.AuditFixedShopItemIds);
        }
        else
        {
            result = BuildAuditFixedStoreBaseList();

             Debug.Log($"[Shop][AuditStatus] 商店审核固定礼包 {result.Count} 个: " +
                    $"[{string.Join(",", result.Select(x => x.produceNameId))}]");
        }

        if (ShouldReplaceCoinVideoSlotWithGold6())
            result = result.Where(x => x.produceNameId != ProductGold6).ToList();

        return result;
    }

    /// <summary>
    /// 审核开时固定商店基础列表：
    ///  - 基础：所有动态商店礼包（NewcomerBox / SpecialPackageA/B / BoxTime / Box0~9），
    ///    只匹配礼包前缀，天然排除金币/道具等普通商品；
    ///  - 排除 Gold3、BoxTime（审核开不展示）；
    ///  - 补入特惠礼包A（SpecialPackageA）、特惠礼包B（SpecialPackageB）兜底；
    ///  - 排序：新手礼包 → 特惠A → 特惠B → 其余按 sort。
    /// </summary>
    private List<ShopDataItem> BuildAuditFixedStoreBaseList()
    {
        // 动态商店礼包全集（NewcomerBox 一定在内，金币商品一定不在内）
        var baseList = CollectAuditPacks(IsDynamicStorePack);

        // 审核开不展示 Gold3、BoxTime（玲珑礼包）
        baseList = baseList
            .Where(x => x.produceNameId != ProductGold3ExcludedInAudit)
            .Where(x => x.produceNameId != ProductBoxTimeExcludedInAudit)
            .ToList();

        // 补入特惠礼包A / 特惠礼包B（若前缀未匹配上，用此兜底）
        EnsureAuditExtraPack(baseList, ProductSpecialPackageA);
        EnsureAuditExtraPack(baseList, ProductSpecialPackageB);

        return SortAuditFixedStoreItems(baseList);
    }

    private void EnsureAuditExtraPack(List<ShopDataItem> list, string nameId)
    {
        if (list == null || string.IsNullOrEmpty(nameId)) return;
        if (list.Any(x => x.produceNameId == nameId)) return;

        ShopDataItem item = allShopItems.FirstOrDefault(x => x.produceNameId == nameId);
        if (item != null)
        {
            list.Add(item);
             Debug.Log($"[Shop][AuditStatus] 补入审核固定商店礼包: {nameId}");
        }
        else
        {
             Debug.Log($"[Shop][AuditStatus] 特惠礼包未在商店表找到，跳过: {nameId}");
        }
    }

    /// <summary>
    /// 审核固定商店排序：
    ///  - NewcomerBox（新手礼包）最前；
    ///  - 紧随其后 SpecialPackageA（特惠礼包A）、SpecialPackageB（特惠礼包B）；
    ///  - 其余按原 sort 升序（sort=0 排末尾），再按 id。
    /// </summary>
    private List<ShopDataItem> SortAuditFixedStoreItems(List<ShopDataItem> items)
    {
        if (items == null) return new List<ShopDataItem>();

        return items
            .OrderBy(GetAuditFixedStoreGroup)
            .ThenBy(x =>
            {
                if (GetAuditFixedStoreGroup(x) < 3) return 0;
                return x.sort == 0 ? int.MaxValue : x.sort;
            })
            .ThenBy(x => x.id)
            .ToList();
    }

    private int GetAuditFixedStoreGroup(ShopDataItem item)
    {
        if (item == null || string.IsNullOrEmpty(item.produceNameId)) return 3;

        string id = item.produceNameId;
        if (id == "NewcomerBox") return 0;          // 新手礼包
        if (id == ProductSpecialPackageA) return 1;  // 特惠礼包A
        if (id == ProductSpecialPackageB) return 2;  // 特惠礼包B
        return 3;                                    // 其余
    }
    
    /// <summary>
    /// 审核开时返回某 slot 全部礼包（不走推送权限）。
    /// 白名单非空时按白名单；否则从 allShopItems 全量按分类匹配：
    ///   Bulb → 所有提示灯礼包；Rocket → 所有火箭礼包；Clock → 所有复活礼包；
    ///   DynamicStore/FixedStore → 所有动态商店礼包（排除 Gold3、BoxTime）。
    /// </summary>
    public List<ShopDataItem> GetAuditPacksForSlot(RecommendSlot slot)
    {
        if (!AuditConfig.IsAuditOpen) return new List<ShopDataItem>();

        PropShopType? propType = MapRecommendSlotToPropShopType(slot);
        if (propType.HasValue && AuditConfig.HasAuditPropShopWhitelist(propType.Value))
        {
            return GetItemsByIds(AuditConfig.GetPropShopItems(propType.Value)).ToList();
        }

        Predicate<string> matcher = null;
        bool isSort = false;
        switch (slot)
        {
            case RecommendSlot.Bulb:         matcher = IsBulbPack; break;
            case RecommendSlot.Rocket:       matcher = IsRocketPack; break;
            case RecommendSlot.Clock:        matcher = IsClockPack; break;
            case RecommendSlot.DynamicStore:
            case RecommendSlot.FixedStore:
            {
                isSort = true; 
                matcher = IsDynamicStorePack; 
                break;
            }
        }
        if (matcher == null) return new List<ShopDataItem>();

        var result = CollectAuditPacks(matcher);

        // 动态商店 / 固定商店审核开排除 Gold3、BoxTime
        if (slot == RecommendSlot.DynamicStore || slot == RecommendSlot.FixedStore)
        {
            result = result
                .Where(x => x.produceNameId != ProductGold3ExcludedInAudit)
                .Where(x => x.produceNameId != ProductBoxTimeExcludedInAudit)
                .ToList();
        }

        if(isSort)  
            result = result.OrderBy(x => x.price).ToList();

         Debug.Log($"[Shop][AuditStatus] slot={slot} 审核全量礼包 {result.Count} 个: [{string.Join(",", result.Select(x => x.produceNameId))}]");
        return result;
    }

    private PropShopType? MapRecommendSlotToPropShopType(RecommendSlot slot)
    {
        switch (slot)
        {
            case RecommendSlot.Bulb:   return PropShopType.Lamp;
            case RecommendSlot.Rocket: return PropShopType.Rocket;
            case RecommendSlot.Clock:  return PropShopType.Revive;
            default: return null;
        }
    }

    /// <summary>
    /// 审核态「金币视频点」是否换成 Gold6 付费金币商品。
    /// 商店里 FreeGoods（每日免费金币 / 看视频领金币）这一格，审核开时不展示广告链路，
    /// 改卖 Gold6（shop.csv id=9，600 金币 / 3 元）。
    /// </summary>
    public bool ShouldReplaceCoinVideoSlotWithGold6()
        => AuditConfig.IsAuditOpen && AuditConfig.Gold6ReplaceVideoPos;

    public ShopDataItem GetAuditGold6Item()
    {
        if (!ShouldReplaceCoinVideoSlotWithGold6()) return null;
        ShopDataItem item = allShopItems.FirstOrDefault(x => x.produceNameId == ProductGold6);
        if (item == null)
             Debug.Log($"[Shop][AuditStatus] Gold6 商品未在商店表中找到: {ProductGold6}");
        return item;
    }

    /// <summary>
    /// 审核态「破冰周卡主页入口」是否处于解锁态。
    ///
    /// ★ 2026-11-30 修复：以前审核解锁是直接调 RegisterSettlementGift 写「结算礼包登记」，
    ///   于是这份只在主页用的入口把全局登记改成了 BreakIce + 无限时，
    ///   结算页（ChessFinishView 读同一份登记）就凭空冒出破冰礼包按钮，
    ///   而那份数据不是本次结算登记的，点开的链路也是断的 → 表现为"点了没反应"。
    ///   现在它只是一个独立标记，<b>完全不碰</b> CurrentSettlementGift / SettlementGiftEntryVisible，
    ///   结算页永远看不到它；主页把它和结算登记「取或」显示。
    /// </summary>
    public bool AuditHomeBreakIceEntryActive { get; private set; }

    /// <summary>审核态主页破冰入口用的礼包（RemoveAdsWeek 副本）</summary>
    private ShopDataItem _auditHomeBreakIcePack;

    public bool IsRemoveAdsWeeklyHomeEntryUnlocked()
    {
        if (AuditConfig.IsAuditOpen && AuditConfig.RemoveAdsWeeklyUnlockHome)
            return true;
        return IsRemoveAdsWeeklyOwned();
    }

    /// <summary>
    /// 审核开 + 配置「破冰礼包解锁主页入口」：让主页直接显示去广告周卡入口，
    /// 不再依赖「结算页弹过破冰弹窗」与周末/节假日/冷却/插屏累计等运营条件。
    /// 审核员进主页就能看到并打开去广告周卡，链路里没有任何广告激励。
    /// </summary>
    /// <returns>true = 入口已处于解锁态（本次新登记或之前已登记）</returns>
    public bool TryUnlockAuditRemoveAdsWeeklyHomeEntry()
    {
        if (!AuditConfig.IsAuditOpen || !AuditConfig.RemoveAdsWeeklyUnlockHome)
        {
            // 审核关闭 / 配置关掉 → 入口立即收起（本地标记不做持久化，重启自然归位）
            if (AuditHomeBreakIceEntryActive)
            {
                AuditHomeBreakIceEntryActive = false;
                _auditHomeBreakIcePack = null;
                NotifySettlementGiftChanged();
            }
            return false;
        }

        // ★ 需求（2026-11-21）：破冰礼包买过之后入口不能再亮（审核态也不例外）
        if (IsBreakIcePurchasedInCurrentOffer)
        {
            if (AuditHomeBreakIceEntryActive)
            {
                AuditHomeBreakIceEntryActive = false;
                _auditHomeBreakIcePack = null;
                NotifySettlementGiftChanged();
            }
            return false;
        }

        if (AuditHomeBreakIceEntryActive && _auditHomeBreakIcePack != null) return true;

        ShopDataItem pack = allShopItems.FirstOrDefault(
            x => x != null && x.produceNameId == ProductRemoveAdsWeekly);
        if (pack == null)
        {
            LogShop($"[Shop][AuditStatus] 破冰礼包入口解锁失败：商店表未配置 {ProductRemoveAdsWeekly}");
            return false;
        }

        _auditHomeBreakIcePack = pack;
        AuditHomeBreakIceEntryActive = true;
        // 让主页（订阅了 OnSettlementGiftChanged）立刻刷新一次显隐
        NotifySettlementGiftChanged();

        LogShop($"[Shop][AuditStatus] 审核开 → 破冰礼包主页入口解锁: {pack.produceNameId}（仅主页，不写结算礼包登记）");
        return true;
    }

    /// <summary>
    /// 审核态主页破冰入口点击：直接用 RemoveAdsWeek 打开礼包弹窗。
    /// ★ 不走 OpenSettlementGiftPopup：那条路要求「有结算礼包登记」，
    ///   审核入口 purposely 没有登记（见 AuditHomeBreakIceEntryActive），走那条路就会被判"没有可售礼包"而无反应。
    /// </summary>
    public bool OpenAuditRemoveAdsWeeklyPopup()
    {
        ShopDataItem pack = _auditHomeBreakIcePack;
        if (pack == null)
            pack = allShopItems.FirstOrDefault(x => x != null && x.produceNameId == ProductRemoveAdsWeekly);
        if (pack == null)
        {
            LogShop("[Shop][AuditStatus] 破冰礼包主页入口点击失败：商店表未配置 RemoveAdsWeek");
            return false;
        }

        _auditHomeBreakIcePack = pack;
        SetPendingGiftPopup(pack, GiftPopupMode.BreakIce, System.DateTime.MinValue);
        SetPendingGiftBonus(null, 0);

        if (SystemManager.Instance != null)
            SystemManager.Instance.ShowPanel(PanelType.AdsDiscountScreen);

        LogShop($"[Shop][AuditStatus] 审核态主页入口 → 打开去广告周卡弹窗: {pack.produceNameId}");
        return true;
    }

    private bool IsRemoveAdsWeeklyOwned()
    {
        ShopDataItem item = allShopItems.FirstOrDefault(
            x => x.produceNameId == ProductRemoveAdsDaily
              || x.produceNameId == ProductRemoveAdsWeekly
              || x.produceNameId == ProductRemoveAdsWeekLegacy);
        if (item == null) return false;

        ShopLimitData limit = GetLimitData(item);
        return limit != null && limit.isget && !limit.isoverdate;
    }

    private bool IsActivityBadgeSuppressedByAudit()
    {
        if (!AuditConfig.IsAuditOpen) return false;
        LogShop("[AuditStatus] 审核开，促销角标禁用");
        return true;
    }

    // ======================= ShopLimitData 读写 =======================

    /// <summary>
    /// 取缓存里的限购跟踪数据，并校验它**仍在 UserData.limitShopItems 表内**。
    ///
    /// 为什么必须校验：`limitShopItems` 会被整表换掉（读档 InitData / 服务器覆盖 / GM 重置清档），
    /// 而 `shoplimitDatas` 是 ShopManager 的缓存字典，不会自动跟着换。
    /// 一旦表换了而缓存没换，缓存里就全是"表外孤儿"：
    ///   - GetOrCreateLimitData 返回孤儿 → F / buyCount 写到表外 → 存档里没有 → 重进游戏归零；
    ///   - 读的时候又读到孤儿上过期的值，看起来像"权重没重算"。
    /// 这里用引用比较（ShopLimitData 是 class，Contains 走 Equals→引用）做兜底，
    /// 即使哪条路径漏了 RefreshLimitData，也不会再往表外写。
    /// </summary>
    private bool TryGetCachedLimitData(int id, out ShopLimitData data)
    {
        data = null;
        if (!shoplimitDatas.TryGetValue(id, out data) || data == null)
            return false;

        var table = GameDataManager.Instance != null && GameDataManager.Instance.UserData != null
            ? GameDataManager.Instance.UserData.limitShopItems
            : null;

        if (table != null && table.Contains(data))
            return true;

        // 孤儿：从缓存剔除，让调用方回表里重新取
        shoplimitDatas.Remove(id);
        Debug.LogWarning($"[Shop]限购缓存与存档表脱钩，已剔除孤儿: id={id}, nameid={data.nameid}, " +
                         $"F={data.conversionFailScore:F1}, 表内条数={table?.Count ?? -1}");
        data = null;
        return false;
    }

    // ======================= F（转化失败分）变化节流 =======================
    //
    // 需求：礼包的 F 每发生一次数值变化（加分 / 归零 / 清空），该礼包在
    //       FailScoreChangeInterval（30s）内不能再次变化。
    // 统一收口在 TryBeginFailScoreChange + ApplyFailScoreChanged，
    // 避免各条路径各写一份时间戳判断，出现「某条忘了检查 / 忘了刷新时间戳」的漏网。

    /// <summary>F 冷却剩余秒数（0 = 现在可以变化）。日志统一用它输出倒数。</summary>
    public float GetFailScoreCooldownRemain(ShopLimitData limit)
    {
        if (limit == null) return 0f;
        DateTime last = limit.GetLastFailScoreTime();
        if (last == DateTime.MinValue) return 0f;
        float remain = FailScoreChangeInterval - (float)(DateTime.Now - last).TotalSeconds;
        return remain > 0f ? remain : 0f;
    }

    /// <summary>F 冷却文案：给日志用（权重日志 / 变化日志统一口径）。</summary>
    public string FailScoreCooldownText(ShopLimitData limit)
    {
        float remain = GetFailScoreCooldownRemain(limit);
        return remain > 0f ? $"倒计时剩余 {remain:F1}s" : "可变化";
    }

    /// <summary>
    /// F 变化前的节流检查；false = 本次变化必须跳过（未满 30 秒）。
    /// </summary>
    /// <param name="ignoreCooldown">
    /// 强事件豁免（如「购买成功」）：不受 30 秒间隔约束，立即生效。
    /// 需求口径：买了礼包就该清零，不能因为刚加过分而被节流拦下。
    /// </param>
    private bool TryBeginFailScoreChange(ShopLimitData limit, string tag, bool ignoreCooldown = false)
    {
        if (limit == null) return false;

        float remain = GetFailScoreCooldownRemain(limit);
        if (remain <= 0f) return true;

        if (ignoreCooldown)
        {
            Debug.Log($"[Shop][失败分节流] {tag} 豁免强事件: {limit.nameid} 失败分清零，倒计时剩清零，立即生效");
            return true;
        }

         Debug.Log($"[Shop][失败分节流] {tag} 跳过: {limit.nameid} 当前失败分={limit.conversionFailScore:F1}，" +
                  $"倒计时剩余 {remain:F1}s（需满 {FailScoreChangeInterval:F0}s，上次变化={limit.lastFailScoreTime}）");
        return false;
    }

    /// <summary>
    /// F 变化提交：刷新时间戳 + 统一日志（变化后倒计时重新计 30s）。
    /// </summary>
    /// <param name="clearCooldown">
    /// 强事件（购买成功）用：变化后直接清空冷却记录，让该礼包立刻可以重新累计 F，
    /// 不把"买完"当成"刚被惩罚过"。
    /// </param>
    private void ApplyFailScoreChanged(ShopLimitData limit, float before, float after, string tag,
                                       string extra = null, bool clearCooldown = false)
    {
        if (limit == null) return;

        if (clearCooldown)
            limit.SetLastFailScoreTime(DateTime.MinValue);   // 存空串 → 冷却视为已结束
        else
            limit.SetLastFailScoreTime(DateTime.Now);

        string tail = string.IsNullOrEmpty(extra) ? string.Empty : "，" + extra;
        string cooldownText = clearCooldown
            ? "冷却已清空（强事件，可立即再次变化）"
            : $"下次可变化倒计时 {GetFailScoreCooldownRemain(limit):F1}s（间隔 {FailScoreChangeInterval:F0}s）";

         Debug.Log($"[Shop][失败分变化] {tag}: {limit.nameid} F {before:F1} → {after:F1}{tail}，{cooldownText}");
    }

    private ShopLimitData GetOrCreateLimitData(ShopDataItem item)
    {
        if (item == null) return null;

        ShopLimitData data;
        if (TryGetCachedLimitData(item.id, out data))
            return data;

        data = GameDataManager.Instance.UserData.limitShopItems
            .FirstOrDefault(x => x != null && x.id == item.id);

        if (data == null)
        {
            data = new ShopLimitData
            {
                id = item.id,
                nameid = item.produceNameId,
                pushStateIndex = 1f,
            };
            GameDataManager.Instance.UserData.limitShopItems.Add(data);
             Debug.Log($"[Shop]GetOrCreateLimitData 新建跟踪数据: id={item.id}, nameid={item.produceNameId}");
        }

        shoplimitDatas[item.id] = data;
        return data;
    }

    private ShopLimitData GetLimitData(ShopDataItem item)
    {
        if (item == null) return null;

        ShopLimitData data;
        if (TryGetCachedLimitData(item.id, out data))
            return data;

        data = GameDataManager.Instance.UserData.limitShopItems
            .FirstOrDefault(x => x != null && x.id == item.id);

        if (data != null)
            shoplimitDatas[item.id] = data;

        return data;
    }

    // ======================= ★ 道具购买埋点（按内购商品口径上报） =======================

    /// <summary>
    /// 提示灯 / 火箭 / 复活道具这三个「道具支付」行为，资源变动统一按【内购商品】口径上报：
    ///   change_reason = 内购（ResReason.Iap）
    ///   reason_index  = 该道具对应的礼包商品名（如「萤火礼盒」）
    ///
    /// 背景：这三个道具在 shop.csv 里没有单独的内购 SKU，只能通过礼包获得；
    /// 但产品要求把「金币买道具」这一支付行为按内购口径统计，
    /// 所以 reason_index 取该道具推荐位上的礼包商品名（也就是玩家在这个场景被推荐的礼包）。
    ///
    /// 兜底：取不到礼包时回退成道具名（「提示灯」「火箭」「复活道具」），
    /// 保证 reason_index 不会落到 XXX，也不会因为推荐位为空就丢埋点。
    /// </summary>
    /// <param name="toolType">道具类型（Tipstool / AutoComplete / ReStartTool）</param>
    /// <returns>用于 resource_change 的 (change_reason, reason_index)</returns>
    public ResReason.Ctx GetToolPurchaseIapCtx(LimitRewordType toolType)
    {
        string productName = GetToolRecommendPackName(toolType);
        if (string.IsNullOrEmpty(productName))
        {
            productName = GetToolFallbackReasonIndex(toolType);
             Debug.Log($"[Shop][ToolIap] {toolType} 未取到推荐礼包，reason_index 回退为「{productName}」");
        }
        else
        {
             Debug.Log($"[Shop][ToolIap] {toolType} 按内购口径上报，reason_index=「{productName}」");
        }

        return ResReason.IapItem(productName);
    }

    /// <summary>
    /// 取该道具在道具弹窗里被推荐的礼包商品名（name 列，如「萤火礼盒」）。
    /// 推荐位映射：提示灯 → Bulb，火箭 → Rocket，复活道具 → Clock。
    /// 取不到（未配置推荐位 / 全部售罄）时返回 null，由调用方兜底。
    /// </summary>
    private string GetToolRecommendPackName(LimitRewordType toolType)
    {
        RecommendSlot slot;
        switch (toolType)
        {
            case LimitRewordType.Tipstool: slot = RecommendSlot.Bulb; break;
            case LimitRewordType.AutoComplete: slot = RecommendSlot.Rocket; break;
            case LimitRewordType.ReStartTool: slot = RecommendSlot.Clock; break;
            default: return null;
        }

        try
        {
            List<ShopDataItem> packs = GetRecommendPacks(slot);
            if (packs == null || packs.Count == 0) return null;

            ShopDataItem first = packs[0];
            if (first == null) return null;

            // 优先用中文商品名（与内购埋点「商品名」列口径一致），没有则回退 produceNameId
            if (!string.IsNullOrEmpty(first.name)) return first.name;
            return string.IsNullOrEmpty(first.produceNameId) ? null : first.produceNameId;
        }
        catch (Exception e)
        {
             Debug.Log($"[Shop][ToolIap] GetToolRecommendPackName 异常({toolType}): {e.Message}");
            return null;
        }
    }

    /// <summary>推荐礼包取不到时的 reason_index 兜底：直接用道具名。</summary>
    private static string GetToolFallbackReasonIndex(LimitRewordType toolType)
    {
        switch (toolType)
        {
            case LimitRewordType.Tipstool: return "提示灯";
            case LimitRewordType.AutoComplete: return "火箭";
            case LimitRewordType.ReStartTool: return "复活道具";
            default: return ResReason.IdxUnknown;
        }
    }

    // ======================= 去广告 =======================

    public bool IsRemoveAdsProduct(string produceNameId)
    {
        return produceNameId == ProductRemoveAds
            || produceNameId == ProductRemoveAdsDaily
            || produceNameId == ProductRemoveAdsWeekly
            || produceNameId == ProductRemoveAdsWeekLegacy;
    }

    /// <summary>
    /// 当前登记的结算礼包是不是「去广告一天」推送礼包（RemoveAdsDay）。
    /// 它与破冰（去广告一周）共用同一个登记类型（SettlementGiftKind.BreakIce）与结算页/主页入口。
    /// </summary>
    private bool IsRemoveAdsDayGiftCurrent =>
        _settlementGiftItem != null
        && _settlementGiftItem.produceNameId == ProductRemoveAdsDaily;

    /// <summary>
    /// 当前「去广告礼包」入口（结算页与主页共用 RemoveAdsGiftBtn）对应的是「去广告一天」还是「去广告一周」。
    /// true = 去广告一天（RemoveAdsDay）→ 按钮下显示 day、隐藏 week；
    /// false = 去广告一周（RemoveAdsWeek2 / RemoveAdsWeek）→ 显示 week、隐藏 day。
    /// homeEntry=true 取审核态主页专属礼包（_auditHomeBreakIcePack），否则取结算登记礼包（_settlementGiftItem）。
    /// </summary>
    public bool IsRemoveAdsDayGift(bool homeEntry = false)
    {
        string packId = homeEntry
            ? (_auditHomeBreakIcePack != null ? _auditHomeBreakIcePack.produceNameId : string.Empty)
            : GetSettlementGiftPackId();
        return packId == ProductRemoveAdsDaily;
    }

    /// <summary>
    /// 「去广告一天」推送礼包弹窗此刻是否真的在屏上展示（供破冰礼包出现条件互斥使用）。
    /// </summary>
    public bool IsRemoveAdsDayGiftPopupShowing =>
        CurrentSettlementGift == SettlementGiftKind.BreakIce
        && _settlementGiftItem != null
        && _settlementGiftItem.produceNameId == ProductRemoveAdsDaily
        && SystemManager.Instance != null
        && SystemManager.Instance.PanelIsShowing(PanelType.AdsDiscountScreen);

    public bool IsRemoveAdsOwned()
    {
        return GameDataManager.Instance.UserData.limitShopItems
            .Any(item => item.isget && !item.isoverdate && item.adstype == (int)LimitRewordType.RemoveAds);
    }

    /// <summary>
    /// ★ 获得「永久去广告」后，立刻刷新商店里「去除广告」相关卡片的状态。
    /// 覆盖所有购买入口（商店卡片 / 破冰 / 复购弹窗 / 结算页礼包按钮 / 道具弹窗礼包）：
    ///  - 去广告独立商品卡（RemoveADS）→ 价格「已购买」、按钮置灰；
    ///  - 含去广告项的礼包卡 → 去广告项立即隐藏、底图与排版同步刷新。
    /// 商店没在展示时什么都不做（下次进店会按新状态重建）。
    /// </summary>
    public void RefreshRemoveAdsCardsIfShopShowing()
    {
        if (SystemManager.Instance == null) return;
        if (!SystemManager.Instance.PanelIsShowing(PanelType.ShopScreen)) return;

        ShopScreen shopScreen = SystemManager.Instance.GetPanel(PanelType.ShopScreen) as ShopScreen;
        if (shopScreen == null)
        {
            LogShop("[去广告] 商店面板未找到，跳过购买后的卡片刷新");
            return;
        }

        shopScreen.RefreshRemoveAdsRelatedCards();
        LogShop($"[去广告] 已获得永久去广告 → 立刻刷新商店内去广告相关卡片（IsRemoveAdsOwned={IsRemoveAdsOwned()}）");
    }

    /// <summary>
    /// 「领取界面 / 购买记录」的统一展示口径：已拥有永久去广告时，
    /// 礼包内容里的去广告项（6 永久 / 7 限时 N 天）一律不展示。
    ///
    /// 背景：玩家买了永久去广告后，再买到含「限时去广告」的内购，奖励内容里仍会列一条 7;N，
    ///      领取弹窗（AwardScreen）和购买记录（BuyListScreen / PurchaseRecordItem）看起来像"又买了一份广告权益"。
    ///
    /// 例外：这一单本身就是「永久去广告」独立商品（商品名 RemoveADS）→ 保留展示，
    ///      否则玩家刚买完永久去广告，领取界面反而看不到自己买的东西。
    ///
    /// ★ 注意：不能再用「内容里含 6 就保留」来判定。明心/大觉/圆满礼包（Box2/Box3/Box4）
    ///   现在内容里都带一条 6;1（永久去广告），若仍按老规则，玩家已购永久去广告后再买这几个礼包，
    ///   领取界面和购买记录里又会列一条去广告。正确口径是「购买前是否已拥有」：
    ///   领奖界面传购买前快照 <paramref name="ownedBeforePurchase"/>，已拥有 → 隐藏。
    ///
    /// 说明：只影响展示，不影响发放（发放侧见 GrantProductContent / ShopGiftItem.IsContentSkippedOnPurchase）。
    ///      购买记录（PurchaseRecordItem）现在也传自己的快照
    ///      <see cref="PurchaseRecord.ownedRemoveAdsBeforePurchase"/>：
    ///      第一次买到去广告 → 展示；之后再买含去广告的礼包 → 隐藏。
    ///      老记录没有该字段（null）→ 按当前是否拥有判定。
    /// </summary>
    /// <param name="produceNameId">商品/订单的商品名（PurchaseRecord.produceNameId）</param>
    /// <param name="ownedBeforePurchase">
    /// 「本单购买前」是否已拥有永久去广告（领奖界面 / 购买记录传购买前快照）；
    /// 传 null 时按当前是否拥有判定（旧存档的购买记录 / 其它历史数据）。
    /// </param>
    public static bool ShouldHideRemoveAdsReward(string produceNameId, bool? ownedBeforePurchase = null)
    {
        ShopManager sm = shopManager;
        if (sm == null) return false;

        var userData = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        if (userData == null) return false;

        bool owned = ownedBeforePurchase ?? sm.IsRemoveAdsOwned();
        if (!owned) return false;

        // 本单卖的就是永久去广告独立商品 → 保留（领取界面要让玩家看到买到了什么）
        if (produceNameId == ProductRemoveAds) return false;

        // 已拥有永久去广告 → 礼包里的去广告项（6 永久 / 7 限时）一律不展示
        return true;
    }

    /// <summary>
    /// 「本次购买前」是否已拥有永久去广告的快照。
    /// 由购买入口在发放奖励【之前】调用 <see cref="CaptureRemoveAdsOwnedBeforePurchase"/> 写入，
    /// 供领取界面（AwardScreen）判断礼包里的去广告项要不要展示 ——
    /// 只有「买之前没有、买完才有」的这种情况才需要把去广告项列出来。
    /// </summary>
    public bool RemoveAdsOwnedBeforeCurrentPurchase { get; private set; }

    /// <summary>购买入口在发放奖励之前调用，记录当前（购买前）是否已拥有永久去广告。</summary>
    public void CaptureRemoveAdsOwnedBeforePurchase()
    {
        RemoveAdsOwnedBeforeCurrentPurchase = IsRemoveAdsOwned();
    }

    public bool IsRemoveAdsActive()
    {
        // ★ 加一道实时到期判断：isoverdate 只在读档 / 打开商店时刷新（CheckShopBuyData），
        //   局内跨过 endtime 时靠它兜住，广告能按时恢复。
        return GameDataManager.Instance.UserData.limitShopItems
            .Any(item => item.isget && !item.isoverdate
                && item.adstype == (int)LimitRewordType.RemoveDayAds
                && (string.IsNullOrEmpty(item.endtime) || item.GetEndTime() > GameTime.Now));
    }

    public double GetRemoveAdsRemainSeconds()
    {
        double remain = 0;
        foreach (var item in GameDataManager.Instance.UserData.limitShopItems)
        {
            if (!item.isget || item.isoverdate) continue;
            if (item.adstype != (int)LimitRewordType.RemoveAds && item.adstype != (int)LimitRewordType.RemoveDayAds)
                continue;

            DateTime end = item.GetEndTime();
            if (end != DateTime.MinValue)
            {
                // ★ 用 GameTime.Now（服务器时间）：毫秒级跟"真实流逝"走，
                //   玩家把设备时间调到未来买、再调回来，都不会让剩余时长变长（线上 286时55分 即此类）。
                remain = Math.Max(remain, end.Subtract(GameTime.Now).TotalSeconds);
            }
        }
        return Math.Max(0, remain);
    }

    public bool IsRemoveAdsGift()
    {
        return IsRemoveAdsOwned() || IsRemoveAdsActive();
    }

    /// <summary>
    /// 清除「永久去广告」状态（把 isget 的 RemoveAds 记录整条移除）。
    /// 清除后 IsRemoveAdsOwned() 变 false，广告会恢复正常展示。
    ///
    /// 用途：开发/测试反复验证「去广告购买 → IAA 分层 / 广告链路」时，
    /// 不用清整份存档；入口有两个：
    ///   · `LogManager.clearPermanentRemoveAdsOnStart` 勾选 → 每次启动自动做「彻底回到新号」的清理；
    ///   · 代码里直接调 `ShopManager.shopManager.ClearPermanentRemoveAds("原因")`。
    ///
    /// ★ 只清 limitShopItems 不够：永久去广告在平台侧是**非消耗型商品**，
    ///   每次启动 `Game.self.Shop.Restore()` 都会把这张已完成的订单查回来，
    ///   `DeliverRestoredPurchase` 只按「购买记录 orderId」去重 —— 记录还在就不会重复发，
    ///   但只要记录缺失（老版本购买 / GM 清过档 / 重装换机 / 记录超 100 条被截断 / 平台没回 orderId），
    ///   下次启动就会被当成一笔"待补单"重新发放，永久去广告又回来了。
    ///   所以这里同时写一个**本地拦截标记**（PlayerPrefs，跨进程有效），
    ///   由 `DeliverRestoredPurchase` 拦掉永久去广告的补单；玩家重新购买或 GM 重置存档时自动解除。
    ///
    /// ★ 明确要求「连购买记录一起清、彻底回到新号」（测试去广告相关功能）时，
    ///   传 `clearPurchaseRecords: true` —— 会删掉 RemoveADS 的订单记录（含订单历史列表里的那一条），
    ///   之后只能靠上面的拦截标记来阻止平台重新补发，两者必须同时启用。
    /// </summary>
    /// <param name="reason">调用来源，仅用于日志</param>
    /// <param name="blockRestore">是否同时拦截后续的平台补单（默认 true；调试想验证补单链路时传 false）</param>
    /// <param name="clearPurchaseRecords">是否把「永久去广告」的购买记录一起删掉（默认 false；LogManager 开关会传 true）</param>
    /// <returns>被清除的 limitShopItems 记录条数</returns>
    public int ClearPermanentRemoveAds(string reason = "手动清除", bool blockRestore = true,
        bool clearPurchaseRecords = false)
    {
        UserData user = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        if (user == null || user.limitShopItems == null)
        {
             Debug.Log($"[Shop][去广告] 清除永久去广告失败：UserData 未就绪（{reason}）");
            return 0;
        }

        // ★ 先置拦截：即使本次没有可清的记录（已经清过 / 上次被 GM 清档清掉了），
        //   也要拦住平台补单，否则下一次 Restore 又会把它发回来。
        if (blockRestore) SetPermanentRemoveAdsRestoreBlock(true, reason);

        int removed = user.limitShopItems.RemoveAll(x => x != null
            && x.isget
            && x.adstype == (int)LimitRewordType.RemoveAds);

        // 连购买记录一起清：删掉的是「永久去广告」这个商品本身的订单（RemoveADS）。
        // 注意不能删普通礼包的记录 —— 那些是消耗型，删了只会让订单历史缺一条，对补单没有意义。
        int removedRecords = 0;
        if (clearPurchaseRecords)
        {
            removedRecords = user.RemovePurchaseRecords(
                r => r != null && r.produceNameId == ProductRemoveAds);
        }

        if (removed <= 0 && removedRecords <= 0)
        {
             Debug.Log($"[Shop][去广告] 清除永久去广告：没有已生效的永久去广告记录 / 购买记录（{reason}）");
            return 0;
        }

        if (GameDataManager.Instance != null) GameDataManager.Instance.CommitGameData();
        RefreshLimitData();

        // 通知外部（结算页/商店的去广告入口、广告规则）按"无去广告"刷新
        UpdateAdsBtnUI?.Invoke(null, false);

         Debug.Log($"[Shop][去广告] 已清除永久去广告：状态记录 {removed} 条" +
                (clearPurchaseRecords ? $"、购买记录 {removedRecords} 条" : "") +
                $"（{reason}），当前 IsRemoveAdsOwned={IsRemoveAdsOwned()}，" +
                $"补单拦截={IsPermanentRemoveAdsRestoreBlocked()}");
        return removed;
    }

    /// <summary>
    /// 是否正在拦截「永久去广告」的平台补单（由 <see cref="ClearPermanentRemoveAds"/> 置位，
    /// 玩家重新购买 / GM 重置存档 / 手动调用 <see cref="SetPermanentRemoveAdsRestoreBlock"/> 解除）。
    /// </summary>
    public bool IsPermanentRemoveAdsRestoreBlocked()
    {
        return PlayerPrefs.GetInt(PrefRemoveAdsRestoreBlock, 0) == 1;
    }

    /// <summary>开启/关闭「永久去广告补单拦截」（本地持久化，杀进程也不丢）。</summary>
    public void SetPermanentRemoveAdsRestoreBlock(bool blocked, string reason = "")
    {
        bool current = IsPermanentRemoveAdsRestoreBlocked();
        if (current == blocked) return;

        if (blocked) PlayerPrefs.SetInt(PrefRemoveAdsRestoreBlock, 1);
        else PlayerPrefs.DeleteKey(PrefRemoveAdsRestoreBlock);

        PlayerPrefs.Save();
         Debug.Log($"[Shop][去广告] 补单拦截 {(blocked ? "已开启" : "已解除")}（{reason}）");
    }

    /// <summary>
    /// 是否「永久去广告」商品：商品名是 RemoveADS，或礼包内容里带 6（RemoveAds）。
    /// 注意不含 7（限时去广告）—— 那个是消耗型，补单本身就靠购买记录去重。
    ///
    /// ★ 礼包（type=2）不参与本判定：明心/大觉/圆满礼包（Box2/Box3/Box4）内容里也带 6;1，
    ///   但它们本质是「金币 + 道具 + 去广告」的一次性消耗礼包，一旦被当成非消耗型去广告商品：
    ///     · 补单会被「永久去广告补单拦截」标记整单拦掉（玩家付了钱什么都收不到）；
    ///     · 恢复购买会走 removeAdsOnlyRestore，只还去广告权益、金币/道具全丢。
    ///   礼包按普通消耗型商品处理，补单靠 order_id 去重即可。
    /// </summary>
    private bool IsPermanentRemoveAdsProduct(ShopDataItem item)
    {
        if (item == null) return false;
        if (item.produceNameId == ProductRemoveAds) return true;

        // 礼包：按消耗型处理（见上）
        if (item.type == 2) return false;

        if (item.productContent != null)
        {
            for (int i = 0; i < item.productContent.Count; i++)
            {
                var content = item.productContent[i];
                if (content != null && content.Count > 0
                    && GetInt(content[0]) == (int)LimitRewordType.RemoveAds)
                    return true;
            }
        }
        return false;
    }

    // ======================= 推荐位推送规则 =======================

    public enum RecommendSlot
    {
        Bulb,
        Rocket,
        Clock,
        DynamicStore,
        FixedStore
    }

    private void ParseRecommendConfigs(string data)
    {
        var records = SplitCsvLines(data);
        if (records.Count == 0)
        {
            LogShop("ParseRecommendConfigs: CSV 记录为空");
            return;
        }

        int nameRow = -1;
        for (int i = 0; i < Math.Min(records.Count, 3); i++)
        {
            var row = records[i];
            if (row.Count > 2 && (row[2] == "nameID" || row[0] == "nameID"))
            {
                nameRow = i;
                break;
            }
        }

        int startRow;
        Dictionary<string, int> colMap = null;
        bool hasGiftType = false;

        if (nameRow >= 0)
        {
            colMap = new Dictionary<string, int>();
            var header = records[nameRow];
            for (int j = 0; j < header.Count; j++)
            {
                string h = (header[j] ?? "").Trim();
                if (!string.IsNullOrEmpty(h) && !colMap.ContainsKey(h))
                    colMap[h] = j;
            }
            hasGiftType = colMap.ContainsKey("GiftType");
            startRow = nameRow + 1;
        }
        else
        {
            startRow = 1;
        }

        int parsed = 0;
        for (int i = startRow; i < records.Count; i++)
        {
            var f = records[i];
            if (f.Count < 7) continue;
            if (f.Count > 0 && (f[0] == "这列忽略" || f[0] == "价格" || f[0] == "nameID")) continue;

            string nameID;
            if (colMap != null && colMap.ContainsKey("nameID"))
                nameID = GetField(f, colMap["nameID"]);
            else
                nameID = GetField(f, 2);

            if (string.IsNullOrEmpty(nameID)) continue;

            ShopRecommendConfig cfg = new ShopRecommendConfig
            {
                nameID = nameID,
                giftType = hasGiftType ? GetInt(GetField(f, colMap["GiftType"])) : 3,
                baseWeight = GetInt(GetField(f, colMap != null && colMap.ContainsKey("BaseWeight") ? colMap["BaseWeight"] : 4)),
                maxWeight = GetInt(GetField(f, colMap != null && colMap.ContainsKey("MaxWeight") ? colMap["MaxWeight"] : 5)),
                specialWeight = GetInt(GetField(f, colMap != null && colMap.ContainsKey("SpecialWeight") ? colMap["SpecialWeight"] : 6)),
                peakWeight = GetInt(GetField(f, colMap != null && colMap.ContainsKey("PeakWeight") ? colMap["PeakWeight"] : 7)),
                returnWeight = GetInt(GetField(f, colMap != null && colMap.ContainsKey("ReturnWeight") ? colMap["ReturnWeight"] : 8)),
                featured = GetInt(GetField(f, colMap != null && colMap.ContainsKey("Featured") ? colMap["Featured"] : 9))
            };
            _recommendConfigs[cfg.nameID] = cfg;
            parsed++;
        }

         Debug.Log($"[Shop]ParseRecommendConfigs: 解析 {parsed} 条推荐位配置, 累计={_recommendConfigs.Count}");
    }

    private void AddRecommend(string nameID, int giftType, int baseW, int maxW, int specialW, int peakW, int returnW, int featured)
    {
        _recommendConfigs[nameID] = new ShopRecommendConfig
        {
            nameID = nameID,
            giftType = giftType,
            baseWeight = baseW,
            maxWeight = maxW,
            specialWeight = specialW,
            peakWeight = peakW,
            returnWeight = returnW,
            featured = featured
        };
    }

    /// <summary>该礼包是否在本次决策的排除列表里（excludeIds 为 null 时一律返回 false）。</summary>
    private static bool IsExcludedPack(ShopDataItem item, ICollection<int> excludeIds)
    {
        return item != null && excludeIds != null && excludeIds.Contains(item.id);
    }

    /// <summary>
    /// 过滤掉本次决策要排除的礼包。
    /// 列表是新建的副本，不会改动 ShopManager 内部的推荐配置集合 / 候选缓存。
    /// </summary>
    private static List<ShopDataItem> FilterExcludedPacks(List<ShopDataItem> packs, ICollection<int> excludeIds)
    {
        if (packs == null || packs.Count == 0) return packs;
        if (excludeIds == null || excludeIds.Count == 0) return packs;

        var filtered = new List<ShopDataItem>(packs.Count);
        for (int i = 0; i < packs.Count; i++)
        {
            ShopDataItem item = packs[i];
            if (IsExcludedPack(item, excludeIds)) continue;
            filtered.Add(item);
        }
        return filtered;
    }

    // ======================= 1 号位共享决策（bug52） =======================

    /// <summary>1 号位决策的上下文 key（关卡 / 审核开关 / 是否已拥有永久去广告），变了就重新决策</summary>
    private string _slot1DecisionKey;

    /// <summary>1 号位已决定的礼包（固定商店 / 动态商店共用）</summary>
    private ShopDataItem _slot1Decision;

    /// <summary>构造 1 号位决策上下文 key</summary>
    private string BuildSlot1DecisionKey()
    {
        var ctrl = ChessStageController.Instance;
        string stage = (ctrl != null && ctrl.CurrStageInfo != null)
            ? $"{GameDataManager.Instance.UserData.levelMode}_{ctrl.CurrStageInfo.StageNumber}"
            : "-";

        return $"{stage}|AuditStatus={AuditConfig.IsAuditOpen}|rmads={IsRemoveAdsOwned()}";
    }

    /// <summary>
    /// 固定商店 / 动态商店共用的 1 号位决策。
    /// 缓存仍然有效（同关卡、未被限购、未被排除、仍在候选里）就直接复用，保证两个入口展示同一个礼包；
    /// 否则重新跑一次 DecideWinner 并记下结果。
    /// </summary>
    private List<ShopDataItem> DecideSharedSlot1Winner(List<ShopDataItem> candidates, RecommendSlot slot, ICollection<int> excludeIds)
    {
        // ★ 迎新礼包不再「固定占位」，改为和普通礼包一样参与权重竞争
        //   （策划口径：未购买时一起比权重，谁高谁上；购买之后才退出权重计算与竞争）。
        //   这里只做兜底剔除：GetSlotCandidates 已挡过一次，但候选也可能从别的入口传进来。
        List<ShopDataItem> newcomerBoxes = candidates.Where(c => IsNewcomerBox(c)).ToList();
        foreach (ShopDataItem box in newcomerBoxes)
        {
            bool purchased = IsNewcomerPurchased(box);
            bool excluded = IsExcludedPack(box, excludeIds);
            if (purchased || excluded)
            {
                 Debug.Log($"[Shop]  1号位共享决策: 迎新礼包 {box.produceNameId} 不参与竞争（" +
                          (purchased ? "已购买" : "已被本次排除") + $"），从候选剔除");
                candidates = candidates.Where(c => c != box).ToList();
            }
            else
            {
                 Debug.Log($"[Shop]  1号位共享决策: 迎新礼包 {box.produceNameId} 未购买，" +
                          $"与其他候选一起参与权重竞争（本次入口={slot}），结果见下方权重拆解与 DecideWinner");
            }
        }

        if (candidates.Count == 0)
        {
            _slot1Decision = null;
            _slot1DecisionKey = null;
             Debug.Log($"[Shop]  1号位共享决策: 候选为空（迎新礼包已剔除且无其它候选），清空决策缓存，本次入口={slot}");
            return null;
        }

        string key = BuildSlot1DecisionKey();

        // 缓存复用前重新校验当前决策权重：权重可能因失败分/冷却/推送指数变化而归零，
        // 不能直接复用旧的 >0 决策，否则会绕过本次「1 号位只推权重 > 0」的规则。
        float cachedWeight = _slot1Decision != null
            ? EvaluateDecisionWeight(_slot1Decision, GetCfg(_slot1Decision.produceNameId), slot).decision
            : 0f;

        if (_slot1Decision != null
            && _slot1DecisionKey == key
            && !IsLimitedOut(_slot1Decision)
            && !IsExcludedPack(_slot1Decision, excludeIds)
            && candidates.Any(c => c != null && c.id == _slot1Decision.id)
            && cachedWeight > 0f)
        {
             Debug.Log($"[Shop]  1号位共享决策: 复用 {_slot1Decision.produceNameId}（本次入口={slot}，当前权重={cachedWeight:F2}）" +
                      $"—— 同一关卡内两个商店共用同一份决策，本次未重算完整权重拆解");
            return new List<ShopDataItem> { _slot1Decision };
        }

        if (_slot1Decision != null && _slot1DecisionKey == key && cachedWeight <= 0f)
        {
             Debug.Log($"[Shop]  1号位共享决策: 缓存礼包 {_slot1Decision.produceNameId} 当前决策权重={cachedWeight:F2}≤0，不复用，重新决策");
        }

        var winner = DecideWinner(candidates, slot, requirePositiveWeight: true);
        if (winner != null && winner.Count > 0)
        {
            _slot1DecisionKey = key;
            _slot1Decision = winner[0];
             Debug.Log($"[Shop]  1号位共享决策: 新决策 {winner[0].produceNameId}（本次入口={slot}），后续两个商店共用");
        }
        else
        {
            // 权重全 0（或无有效候选）时清掉旧决策，避免同关卡另一个商店入口误复用。
            _slot1Decision = null;
            _slot1DecisionKey = null;
             Debug.Log($"[Shop]  1号位共享决策: 本次无决策权重>0的礼包，清空决策缓存（本次入口={slot}）");
        }

        return winner;
    }

    /// <summary>清空 1 号位共享决策（换关 / 购买后重新决策）</summary>
    private void ResetSlot1Decision(string reason)
    {
        if (_slot1Decision == null) return;

        _slot1Decision = null;
        _slot1DecisionKey = null;
         Debug.Log($"[Shop]  1号位共享决策已清空（{reason}）");
    }

    private List<ShopDataItem> GetSlotCandidates(RecommendSlot slot, int featured)
    {
        List<ShopDataItem> list = new List<ShopDataItem>();
        foreach (var kv in _recommendConfigs)
        {
            if (kv.Value.featured != featured) continue;
            bool inSlot;
            switch (slot)
            {
                case RecommendSlot.Bulb: inSlot = IsBulbPack(kv.Key); break;
                case RecommendSlot.Rocket: inSlot = IsRocketPack(kv.Key); break;
                case RecommendSlot.Clock: inSlot = IsClockPack(kv.Key); break;
                case RecommendSlot.DynamicStore: inSlot = IsDynamicStorePack(kv.Key); break;
                case RecommendSlot.FixedStore: inSlot = IsDynamicStorePack(kv.Key); break;
                default: inSlot = false; break;
            }
            if (!inSlot) continue;

            ShopDataItem item = allShopItems.FirstOrDefault(x => x.produceNameId == kv.Key);
            if (item != null && !IsRemoveAdsProduct(item.produceNameId))
            {
                // ★ 迎新礼包已购买 → 直接不进候选，后续既不参与权重计算也不参与竞争。
                //   放在候选层剔除而不是只靠 IsLimitedOut：老存档可能没写限购跟踪数据，
                //   IsNewcomerPurchased 还能用 purchaseRecords 兜底识别。
                if (IsNewcomerBox(item) && IsNewcomerPurchased(item))
                {
                     Debug.Log($"[Shop]    候选剔除迎新礼包 {item.produceNameId}: 已购买，不再参与权重计算与竞争");
                    continue;
                }

                if (!IsLimitedOut(item))
                    list.Add(item);
            }
        }
        return list;
    }

    private bool IsClockPack(string nameId)
    {
        return nameId.StartsWith("ClockBox");
    }

    public bool IsLimitedOut(ShopDataItem item)
    {
        if (item == null) return false;
        int limited = GetEffectiveLimited(item);
        if (limited <= 0) return false;
        ShopLimitData data = GetLimitData(item);
        int buyCount = data?.buyCount ?? 0;
        return buyCount >= limited;
    }

    /// <summary>
    /// 有效限购次数（配置值 + 特惠礼包永久限购规则）。
    ///
    /// ★ 特惠礼包 A/B（周末/节日特惠礼包）不能直接写死在 shop 表：
    ///   周一到周五它们也会按权重推送，只是**不带限时**、不限制购买次数。
    ///
    /// ★ 需求（2026-12-06）：这两个礼包改成**永久限购**——
    ///   只要历史上买过一次（buyCount &gt; 0 或 lastBuyTime 有值），
    ///   不论当天是不是周末/节日、跨多少个活动期，都返回限购次数 1 → 永久售罄、入口不再出现。
    ///   以前是按活动期返回限购 1 次，周末一开新活动期就把 buyCount 清零 → 每周末都能再买一次。
    /// </summary>
    public int GetEffectiveLimited(ShopDataItem item)
    {
        if (item == null) return 0;

        // 表里明确配了限购次数 → 以配置为准（迎新礼包等）
        if (item.limited > 0) return item.limited;

        if (IsSpecialOfferPack(item))
        {
            // 买过 → 永久限购（任何一天都算售罄）
            if (HasSpecialOfferEverPurchased(item)) return SpecialOfferActivityLimited;
            // 没买过 → 活动期仍限购 1 次，工作日不限购（原口径不变）
            if (IsHolidayOrWeekend()) return SpecialOfferActivityLimited;
        }

        return 0;
    }

    /// <summary>
    /// 特惠礼包 A/B 历史上是否已经买过（永久限购判定的依据）。
    /// - buyCount &gt; 0：主依据（改动后不再按活动期清零，会一直累计）；
    /// - lastBuyTime 有值：兜底老存档——上线前每个活动期都会把 buyCount 清零，
    ///   老玩家身上的 buyCount 可能已经是 0，但购买时间只写不清，仍能证明「买过」。
    /// </summary>
    public bool HasSpecialOfferEverPurchased(ShopDataItem item)
    {
        if (item == null) return false;
        ShopLimitData data = GetLimitData(item);
        if (data == null) return false;
        return data.buyCount > 0 || data.GetLastBuyTime() != DateTime.MinValue;
    }

    /// <summary>特惠礼包的限购次数（活动期 1 次 / 买过之后永久 1 次）。</summary>
    public const int SpecialOfferActivityLimited = 1;

    /// <summary>
    /// 该礼包当前是否处于「活动期限购」状态（用于 UI 显示"仅限一次"）。
    /// ★ 与永久限购无关：买过之后卡片已被 IsLimitedOut 隐藏，不会走到文案层；
    ///   未买过的包仍只在活动期显示"仅限一次"（工作日不限购，不显示）。
    /// </summary>
    public bool IsSpecialOfferLimitActive(ShopDataItem item)
    {
        return item != null && item.limited <= 0 && IsSpecialOfferPack(item) && IsHolidayOrWeekend();
    }

    /// <summary>
    /// 审核态「限购礼包已买满」：审核开（IsAuditOpen=1）时限购礼包买满后**不隐藏**，
    /// 保留卡片并把购买按钮置灰、拦截点击，避免审核过程中重复购买；
    /// 非审核态返回 false，调用方沿用原有「隐藏 / 不展示」逻辑。
    /// </summary>
    public bool IsAuditSoldOutLimited(ShopDataItem item)
    {
        if (item == null) return false;
        if (GetEffectiveLimited(item) <= 0) return false;
        if (!AuditConfig.IsAuditOpen) return false;
        return IsLimitedOut(item);
    }

    // ======================= 推荐位锁定 =======================

    private string SlotKey(RecommendSlot slot, int featured)
    {
        return $"{slot}_{featured}";
    }

    public bool IsSlotLocked(RecommendSlot slot, int featured)
    {
        bool locked;
        return _slotLockedThisLevel.TryGetValue(SlotKey(slot, featured), out locked) && locked;
    }

    public void LockSlot(RecommendSlot slot, int featured, ShopDataItem shownPack)
    {
        string key = SlotKey(slot, featured);
        _slotLockedThisLevel[key] = true;
        if (shownPack != null)
        {
            _slotLastShownPack[key] = shownPack;
        }
         Debug.Log($"[Shop]LockSlot: {slot}, featured={featured}, shownPack={(shownPack != null ? shownPack.produceNameId : "null")}");
    }

    public ShopDataItem GetLastShownPack(RecommendSlot slot, int featured)
    {
        ShopDataItem pack;
        if (_slotLastShownPack.TryGetValue(SlotKey(slot, featured), out pack))
            return pack;
        return null;
    }

    /// <summary>记录该推荐位本次展示的礼包；若是道具弹窗的新人礼则登记本关已出（用于互斥）。</summary>
    public void RecordSlotShownPack(RecommendSlot slot, int featured, ShopDataItem pack)
    {
        if (pack == null) return;

        _slotLastShownPack[SlotKey(slot, featured)] = pack;

        // ★ 迎新礼包（商店专属）不参与新人礼互斥，不登记到 _shownNewcomer，
        //   否则日志里会出现「本关该槽已出过新人礼」的误导信息。
        if (IsNewcomerLabel(pack.labelZh) && !IsNewcomerBox(pack))
            MarkNewcomerShown(slot, pack.produceNameId);
    }

    /// <summary>
    /// 决策结果变化时，把上一次展示礼包的转化失败分 F 归零（需求 C-RECO-04）。
    /// 换包说明上一次的 F 已不适用于新决策，避免旧分持续压制/抬高候选。
    ///
    /// ★ 归零也是一次"F 数值变化"，同样受 FailScoreChangeInterval（30s）节流约束：
    ///   刚加过分 30 秒内不会归零，避免「加 3 → 立刻归零 → 再加」的自我抵消。
    /// </summary>
    public void ResetFailScoreOnDecisionChange(RecommendSlot slot, int featured, ShopDataItem newPack)
    {
        if (newPack == null) return;

        ShopDataItem last = GetLastShownPack(slot, featured);
        if (last != null && last.produceNameId != newPack.produceNameId)
        {
            ShopLimitData limit = GetLimitData(last);

            // ★ 旧包是新人礼、且本关被规则排除（新人礼互斥/归属别的槽）时，换包不是 F 压下去的，
            //   而是「本关不能再出」。这时归零等于把刚累计的 F 白清掉，
            //   等下一关新人礼重新可展示时 F 已经没了，惩罚彻底失效 → 这里保留 F。
            // ★ 迎新礼包不参与新人礼互斥，所以它换下去是「权重输了」，不是「规则排除」，
            //   这里的 F 必须照常归零，否则它的失败分越攒越高、永远翻不了身。
            if (limit != null && limit.conversionFailScore != 0f
                && IsNewcomerLabel(last.labelZh) && !IsNewcomerBox(last)
                && IsNewcomerBlockedForSlot(slot))
            {
                 Debug.Log($"[Shop][决策变化归零] {slot}_{featured} 跳过: {last.produceNameId} 是新人礼且本关不可再展示（规则排除，非 F 生效），" +
                          $"保留 F={limit.conversionFailScore:F1}，新决策={newPack.produceNameId}");
            }
            else if (limit != null && limit.conversionFailScore != 0f
                && TryBeginFailScoreChange(limit, $"[决策变化归零] {slot}_{featured}"))
            {
                float before = limit.conversionFailScore;
                limit.conversionFailScore = 0f;
                ApplyFailScoreChanged(limit, before, 0f, $"[决策变化归零] {slot}_{featured}",
                                      $"新决策={newPack.produceNameId}");

                // 归零同样是权重输入变化，延迟落盘
                if (GameDataManager.Instance != null)
                    GameDataManager.Instance.CommitGameDataDelayed();
            }
        }

        RecordSlotShownPack(slot, featured, newPack);
    }

    /// <summary>
    /// 该推荐位当前是否被「槽位互斥」挡住（不能出新人礼）。不产生额外日志。
    /// 注意：本关已出过新人礼**不再**算被挡（同槽允许重复出）。
    /// </summary>
    private bool IsNewcomerBlockedForSlot(RecommendSlot slot)
    {
        ResolveNewcomerOwner();
        if (!_newcomerOwner.HasValue) return true;             // 本关没有归属槽，谁都不能出
        return _newcomerOwner.Value != slot;                    // 已归属别的槽
    }

    public void UnlockAllSlots()
    {
        _slotLockedThisLevel.Clear();
        _slotLastShownPack.Clear();
        _bulbDiscountConsumed = false;
        _rocketDiscountConsumed = false;
        // 折扣触发态跟随关卡：上一关触发但没用的折扣不带到下一关
        _bulbDiscountActive = false;
        _rocketDiscountActive = false;
        // ★ bug52：换关/重进关卡要重新决策 1 号位（固定商店与动态商店共用这一份）
        ResetSlot1Decision("UnlockAllSlots（进关/换关）");
        // 提示/复活视频次数改由 SyncToolVideoLevel 按"关卡变化"刷新（并持久化），
        // 这里不再无条件清空，避免同一关重进/重启游戏时误清零。
        LogShop("UnlockAllSlots: 全部推荐位解锁, 折扣消费标记复位, 回显记录已清空");
    }

    private RecommendSlot? GetSlotOfPack(ShopDataItem item)
    {
        if (item == null) return null;
        string id = item.produceNameId;
        if (string.IsNullOrEmpty(id)) return null;

        if (IsBulbPack(id)) return RecommendSlot.Bulb;
        if (IsRocketPack(id)) return RecommendSlot.Rocket;
        if (IsClockPack(id)) return RecommendSlot.Clock;
        if (IsDynamicStorePack(id)) return RecommendSlot.DynamicStore;

        return null;
    }

    // ======================= 决策权重 =======================

    public float CalculateDecisionWeight(ShopDataItem item, ShopRecommendConfig cfg, RecommendSlot slot)
    {
        if (item == null || cfg == null)
        {
             Debug.Log($"[Shop]计算决策权重(CalculateDecisionWeight) 跳过：礼包={(item == null ? "null" : item.produceNameId)}，" +
                    $"配置={(cfg == null ? "null" : cfg.nameID)}，推荐位={SlotNameCn(slot)}");
            return 0;
        }

        DecisionWeightInfo info = EvaluateDecisionWeight(item, cfg, slot);

        if (!info.valid)
        {
             Debug.Log($"[Shop]计算决策权重(CalculateDecisionWeight) 跳过：{item.produceNameId} {info.skipReason}");
            return 0;
        }

         Debug.Log($"[Shop]计算决策权重(CalculateDecisionWeight) {item.produceNameId}（推荐位={SlotNameCn(slot)}）：" +
                $"基础={info.baseWeight:F1}，付费倾向={info.payTendency:F1}，探价={info.exploreScore:F1}，" +
                $"失败分={info.failScore:F1}({FailScoreCooldownText(GetLimitData(item))})" +
                $" → 礼包分={info.packWeight:F2}(封顶{info.cap:F0})；" +
                $"节日周末={info.specialWeight:F2}，高峰={info.peakWeight:F2}，流失回归={info.returnWeight:F2}，" +
                $"冷却={info.cooldown:F2}，推送指数={info.pushIndex:F2} → 最终权重={info.decision:F2}");

        return info.decision;
    }

    /// <summary>
    /// 计算决策权重并返回完整拆解（算法唯一入口，CalculateDecisionWeight / 购买后日志快照都走这里）。
    /// </summary>
    private DecisionWeightInfo EvaluateDecisionWeight(ShopDataItem item, ShopRecommendConfig cfg, RecommendSlot slot)
    {
        DecisionWeightInfo info = new DecisionWeightInfo();

        if (item == null || cfg == null)
        {
            info.valid = false;
            info.skipReason = $"缺少数据(item={(item == null ? "null" : item.produceNameId)}, cfg={(cfg == null ? "null" : cfg.nameID)})";
            return info;
        }

        if (IsLimitedOut(item))
        {
            ShopLimitData ld = GetLimitData(item);
            info.valid = false;
            info.skipReason = $"限购已满(限购={item.limited}, 已购={ld?.buyCount ?? 0})";
            return info;
        }

        ShopLimitData limit = GetLimitData(item);
        info.baseWeight = cfg.baseWeight;
        info.payTendency = limit?.payTendencyScore ?? 0f;
        info.exploreScore = limit?.exploreScore ?? 0f;
        info.failScore = limit?.conversionFailScore ?? 0f;
        info.pushIndex = limit?.pushStateIndex ?? 1f;

        float packWeight = cfg.baseWeight + info.payTendency;
        // ★ 固定商店 / 动态商店的 1 号位是同一个推荐位（bug52），权重口径必须一致：
        //   之前只有灯泡和动态商店算探价/失败分，固定商店不算 → 同一份候选池算出不同礼包。
        if (slot == RecommendSlot.Bulb
            || slot == RecommendSlot.DynamicStore
            || slot == RecommendSlot.FixedStore)
        {
            packWeight += info.exploreScore - info.failScore;
        }
        packWeight = Mathf.Max(0, packWeight);

        info.cap = cfg.maxWeight > 0 ? cfg.maxWeight : 100f;
        info.packWeight = Mathf.Min(packWeight, info.cap);

        info.specialWeight = IsHolidayOrWeekend() ? cfg.specialWeight : 0;
        info.peakWeight = IsPeakHour() ? cfg.peakWeight : 0;
        info.returnWeight = IsChurnReturn() ? cfg.returnWeight : 0;
        info.cooldown = GetCooldownCoefficient(item);

        info.decision = (info.packWeight + info.specialWeight + info.peakWeight + info.returnWeight)
                        * info.cooldown * info.pushIndex;
        info.valid = true;
        return info;
    }

    private bool IsPeakHour()
    {
        int hour = DateTime.Now.Hour;
        return hour >= PeakHourStart && hour < PeakHourEnd;
    }

    /// <summary>上次打印流失回归日志的结论（只在结论变化时打印，避免每个礼包刷一条）。</summary>
    private bool? _lastChurnReturnLogged;

    /// <summary>
    /// 「流失回归」判定：最近 ChurnReturnDays(7) 天未登录。
    ///
    /// ★ 不能用 UserData.logoutTime 直接判断：`UserData.SaveData()` 每次存档都会把 logoutTime 刷成"现在"，
    ///   玩家回归后只要触发一次自动存档（进关/购买/切后台…），间隔就变成 0，
    ///   回归权重从此变成 0 且整次会话不再恢复 —— 这正是"成功触发一次之后，再次满足条件也没有权重"的原因。
    ///
    /// 现在用两个来源取或：
    ///   ① GameDataManager.SessionLogoutTime：启动/应用服务器存档时抓的「上次离开时间」快照（整次会话不变）；
    ///   ② 当前 logoutTime：覆盖"App 一直挂在后台好几天"的情况（切后台时会存档，此时它=离开时间）。
    /// 只要其中一个间隔 ≥ 7 天就算回归，不会因为后续存档把已生效的权重冲掉。
    /// </summary>
    private bool IsChurnReturn()
    {
        DateTime now = DateTime.Now;

        DateTime snapshotLogout = GameDataManager.SessionLogoutTime;
        DateTime currentLogout;
        if (!DateTime.TryParse(GameDataManager.Instance?.UserData?.logoutTime, out currentLogout))
            currentLogout = DateTime.MinValue;

        double snapshotDays = snapshotLogout == DateTime.MinValue ? 0 : (now - snapshotLogout).TotalDays;
        double currentDays = currentLogout == DateTime.MinValue ? 0 : (now - currentLogout).TotalDays;
        // 设备时间被回拨时可能算出负数，按 0 处理
        if (snapshotDays < 0) snapshotDays = 0;
        if (currentDays < 0) currentDays = 0;

        bool isReturn = snapshotDays >= ChurnReturnDays || currentDays >= ChurnReturnDays;

        if (_lastChurnReturnLogged != isReturn)
        {
            _lastChurnReturnLogged = isReturn;
             Debug.Log($"[Shop][权重] 流失回归: 现在={now:yyyy-MM-dd HH:mm}, 启动前离开={FormatTime(snapshotLogout)}({snapshotDays:F1}天前), " +
                    $"当前 logoutTime={FormatTime(currentLogout)}({currentDays:F1}天前), " +
                    $"阈值={ChurnReturnDays}天 → {isReturn}");
        }

        return isReturn;
    }

    private static string FormatTime(DateTime t)
    {
        return t == DateTime.MinValue ? "无" : t.ToString("yyyy-MM-dd HH:mm");
    }

    private float GetCooldownCoefficient(ShopDataItem item)
    {
        ShopLimitData limit = GetLimitData(item);
        DateTime limitEndTime = limit?.GetLimitEndTime() ?? DateTime.MinValue;
        DateTime lastBuyTime = limit?.GetLastBuyTime() ?? DateTime.MinValue;

        if (limitEndTime != DateTime.MinValue && limitEndTime <= DateTime.Now)
        {
            double hours = DateTime.Now.Subtract(limitEndTime).TotalHours;
            if (hours <= 48) return 0f;
            if (hours <= 120) return 0.5f;
            return 1f;
        }

        if (lastBuyTime != DateTime.MinValue)
        {
            double hours = DateTime.Now.Subtract(lastBuyTime).TotalHours;
            if (hours <= 12) return 0.2f;
            if (hours <= 72) return 0.5f;
        }
        return 1f;
    }

    // ======================= 推荐位决策入口 =======================

    /// <summary>
    /// 取某推荐位本次要展示的礼包。
    /// </summary>
    /// <param name="excludeIds">
    /// 需要排除的礼包 id（例如「本关已经买过、本次不想再推」的礼包）。
    /// 传 null 表示不排除。★ 注意：只是本次决策时跳过，不会改动任何积分/冷却数据。
    /// </param>
    public List<ShopDataItem> GetRecommendPacks(RecommendSlot slot, ICollection<int> excludeIds = null)
    {
        // ★ 特惠礼包（周末/节日）：维护本期活动标记与结束时间（用于限时标签、复购候选排除、冷却系数）。
        //   ★ 需求（2026-12-06）：这两个礼包改为永久限购，这里**不再清零 buyCount**
        //     （旧实现每周末开新活动期就清零一次，导致每个周末都能再买一次）。
        EnsureSpecialOfferPeriodMarked();

        int maxFeatured = 1;
        
        // ★ 审核开：完全绕过推送权限，返回该类目全部礼包
        if (AuditConfig.IsAuditOpen)
        {
            switch (slot)
            {
                case RecommendSlot.Bulb:
                case RecommendSlot.Rocket:
                case RecommendSlot.Clock:
                {
                    // ★ 这三个推荐位在审核开时直接返回全量礼包，不经过 DecideWinner，
                    //   以前连一条 [Shop] 日志都没有，看起来就像"商店/弹窗没算权重"。
                    List<ShopDataItem> auditPacks = FilterExcludedPacks(GetAuditPacksForSlot(slot), excludeIds);
                     Debug.Log($"[Shop]========== GetRecommendPacks 审核开: slot={slot} 直返全量礼包(未走权重决策), " +
                              $"数量={auditPacks.Count}, 商品=[{string.Join(",", auditPacks.Select(x => x.produceNameId))}] ==========");
                    return auditPacks;
                }
                case RecommendSlot.DynamicStore: maxFeatured = 2; break;
                case RecommendSlot.FixedStore: maxFeatured = 1;break;
            }
        }
        else
        {
            switch (slot)
            {
                case RecommendSlot.Bulb: maxFeatured=3;break;
                case RecommendSlot.DynamicStore: maxFeatured = 2; break;
                case RecommendSlot.Rocket:
                case RecommendSlot.Clock:
                case RecommendSlot.FixedStore: maxFeatured = 1;break;
            }
        }

         Debug.Log($"[Shop]========== GetRecommendPacks 开始: slot={slot}, shopMode={shopMode}, 排除数={(excludeIds == null ? 0 : excludeIds.Count)}, 时间={DateTime.Now:HH:mm:ss} ==========");

        List<ShopDataItem> result = new List<ShopDataItem>();
        bool slot1Empty = false;

        for (int featured = 1; featured <= maxFeatured; featured++)
        {
            if (IsSlotLocked(slot, featured))
            {
                ShopDataItem lastShown = GetLastShownPack(slot, featured);
                if (lastShown != null && !IsLimitedOut(lastShown) && !IsExcludedPack(lastShown, excludeIds))
                {
                    result.Add(lastShown);
                     Debug.Log($"[Shop]  featured={featured} 已锁定（本关该推荐位购买过），回显礼包: {lastShown.produceNameId}");
                }
                else
                {
                     Debug.Log($"[Shop]  featured={featured} 已锁定，但回显礼包为空/已限购/已排除，跳过");
                }
                continue;
            }

            // ★ 固定商店 / 动态商店共用的 1 号位：无论候选是否为空，都必须走下面的补位决策。
            //   否则「候选数=0」（如迎新礼包已购买被剔除、featured=1 无其它礼包）会被 continue 掉，
            //   1 号位直接空着，不会触发去广告补位 —— 这正是「1号位全0/无候选 + 去广告未购买应显示去广告」漏掉的场景。
            bool isSlot1 = (slot == RecommendSlot.DynamicStore || slot == RecommendSlot.FixedStore) && featured == 1;

            List<ShopDataItem> candidates = FilterExcludedPacks(GetSlotCandidates(slot, featured), excludeIds);
             Debug.Log($"[Shop]  featured={featured}, 候选数={candidates.Count}, 候选=[{string.Join(",", candidates.Select(x => x.produceNameId))}]");

            // 非 1 号位的空候选照旧跳过；1 号位空候选继续往下交给 DecideSharedSlot1Winner → 补位逻辑。
            if (candidates.Count == 0 && !isSlot1) continue;

            if (isSlot1)
            {
                // ★ bug52：固定商店与动态商店的 1 号位是同一个推荐位，必须展示同一个礼包。
                //   两个入口各自调一次 GetRecommendPacks，之前每次都是「重新决策」（还有随机并列兜底、
                //   以及固定商店把探价/失败分排除在权重外），所以两边经常算出不同的礼包。
                //   现在 1 号位决策按「关卡 + 审核开关 + 是否已拥有永久去广告」缓存一次，两个商店共用。
                var winners = DecideSharedSlot1Winner(candidates, slot, excludeIds);
                if (winners == null || winners.Count == 0)
                {
                    slot1Empty = true;
                     Debug.Log($"[Shop]  {slot} 一号位无决策权重>0的胜出礼包，进入补位: IsRemoveAdsOwned={IsRemoveAdsOwned()}");
                    if (!IsRemoveAdsOwned())
                    {
                        ShopDataItem ad = allShopItems.FirstOrDefault(x => x.produceNameId == ProductRemoveAds);
                        if (ad != null)
                        {
                            result.Add(ad);
                             Debug.Log($"[Shop]  {slot} 一号位补位去广告: {ad.produceNameId}");
                        }
                    }
                    continue;
                }
                result.AddRange(winners);
            }
            else
            {
                var winner = DecideWinner(candidates, slot);
                if (winner != null && winner.Count > 0)
                    result.AddRange(winner);
            }

            // ★ 记录本次展示 + 决策变化时把上一次礼包的 F 归零（C-RECO-04）
            if (result.Count > 0)
                ResetFailScoreOnDecisionChange(slot, featured, result[result.Count - 1]);
        }

        if (slot == RecommendSlot.DynamicStore && slot1Empty && IsRemoveAdsOwned()
            && !IsSlotLocked(slot, 2))
        {
            List<ShopDataItem> second = FilterExcludedPacks(GetSlotCandidates(slot, 2), excludeIds);
            var secondSorted = second
                .OrderByDescending(x => CalculateDecisionWeight(x, GetCfg(x.produceNameId), slot))
                .ThenBy(x => x.price)
                .ToList();
             Debug.Log($"[Shop]  动态商店一号位空且去广告已拥有, 二号位放开: 候选数={secondSorted.Count}, 排序=[{string.Join(",", secondSorted.Select(x => x.produceNameId))}]");
            for (int i = 0; i < Math.Min(2, secondSorted.Count); i++)
            {
                result.Add(secondSorted[i]);
                 Debug.Log($"[Shop]    二号位追加: {secondSorted[i].produceNameId}");
            }
        }

        var distinctResult = result.Distinct().ToList();
         Debug.Log($"[Shop]========== GetRecommendPacks 结果: slot={slot}, 数量={distinctResult.Count}, 商品=[{string.Join(",", distinctResult.Select(x => $"{x.produceNameId}(price={x.price},giftType={x.giftType})"))}] ==========");
        return distinctResult;
    }

    private List<ShopDataItem> DecideWinner(List<ShopDataItem> candidates, RecommendSlot slot, bool requirePositiveWeight = false)
    {
         Debug.Log($"[Shop]    --- DecideWinner 开始: slot={slot}, 初始候选数={candidates.Count} ---");

        // ★ 活动礼包粘性（需求）：本次节日/周末里已经胜出的活动礼包，
        //   只要限时没结束、也没被买到限购上限，就一直占着这个推荐位，不被后续重算换掉。
        ShopDataItem stickyPack = candidates
            .Where(c => c != null && IsActivityPackActive(c))
            .OrderByDescending(c => GetActivityPackEndTime(c))
            .FirstOrDefault();
        if (stickyPack != null)
        {
             Debug.Log($"[Shop]    DecideWinner 活动礼包粘性: 继续展示 {stickyPack.produceNameId}" +
                    $"（限时截止 {GetActivityPackEndTime(stickyPack):yyyy-MM-dd HH:mm}）");
            return new List<ShopDataItem> { stickyPack };
        }

        List<ShopDataItem> valid = candidates
            .Where(c => !IsLimitedOut(c) && GetCooldownCoefficient(c) > 0f)
            .ToList();

         Debug.Log($"[Shop]    过滤后有效候选数={valid.Count}, 有效=[{string.Join(",", valid.Select(x => x.produceNameId))}]");
        if (valid.Count == 0)
        {
             Debug.Log($"[Shop]    DecideWinner 结果: 无有效候选");
            return null;
        }

        // ★ 迎新礼包（NewcomerBox）不进「新人礼互斥」这套规则：
        //   这里的互斥池是给道具弹窗（灯泡/复活/火箭）的新人礼用的，归属槽只在三者之间决出，
        //   商店槽永远拿不到归属 → 一旦纳入，迎新礼包会被无条件剔出 pool、永远不可能胜出。
        //   策划口径是「未购买就正常参与权重竞争」，所以把它从 newcomers 里排除，正常进 pool 比权重。
        List<ShopDataItem> newcomers = valid
            .Where(c => IsNewcomerLabel(c.labelZh) && !IsNewcomerBox(c))
            .ToList();
        bool newcomerAllowed = true;
        if (newcomers.Count > 0)
        {
            newcomerAllowed = CanShowNewcomerGift(slot);
             Debug.Log($"[Shop]    新人礼候选=[{string.Join(",", newcomers.Select(x => x.produceNameId))}], newcomerAllowed={newcomerAllowed}");
        }

        List<ShopDataItem> pool = newcomerAllowed
            ? valid
            : valid.Where(c => !IsNewcomerLabel(c.labelZh) || IsNewcomerBox(c)).ToList();
        if (pool.Count == 0)
        {
             Debug.Log($"[Shop]    DecideWinner 结果: 新人礼互斥后无候选");
            return null;
        }

        // ★ 权重计算与「能否展示」解耦：
        //   以前直接对 pool 算权重，新人礼被互斥剔除后连权重都不算、日志也不打，
        //   于是它身上记的曝光失败分 F 永远不会被「重新计算」，看起来像 F 没生效。
        //   现在：全部有效候选都算权重并打日志（F 真正参与计算），
        //        但只有 pool 内的礼包才有资格胜出（展示规则不变）。
        List<KeyValuePair<ShopDataItem, float>> scored = valid
            .Select(c => new KeyValuePair<ShopDataItem, float>(c, CalculateDecisionWeight(c, GetCfg(c.produceNameId), slot)))
            .ToList();

        foreach (var kv in scored)
        {
            var item = kv.Key;
            ShopLimitData limit = GetLimitData(item);
            bool selectable = pool.Contains(item);
             // Debug.Log($"[Shop]      候选明细 {item.produceNameId}: 权重={kv.Value:F2}, " +
             //        $"giftType={item.giftType}, price={item.price}, " +
             //        $"payTendency={limit?.payTendencyScore ?? 0f:F1}, explore={limit?.exploreScore ?? 0f:F1}, fail={limit?.conversionFailScore ?? 0f:F1}, " +
             //        $"pushIndex={limit?.pushStateIndex ?? 1f:F2}, cooldown={GetCooldownCoefficient(item):F2}, label={item.labelZh}, " +
             //        $"可展示={(selectable ? "是" : "否(新人礼本关已出/归属其他槽)")}");
        }

        // 胜出只在可展示池里挑（与旧逻辑等价）
        List<KeyValuePair<ShopDataItem, float>> selectableScored = scored.Where(kv => pool.Contains(kv.Key)).ToList();

        // ★ 固定商店 / 动态商店共用的 1 号位：只推决策权重 > 0 的礼包。
        //   若所有可展示礼包最终权重都为 0，返回空位，由 GetRecommendPacks 进入补位逻辑：
        //   去广告未购买 → 1 号位展示去广告；去广告已购买 → 2 号位展示权重前两名。
        //   其它推荐位（灯泡/复活/火箭/时钟、动态商店 2 号位）保持原行为，不过滤 0 权重。
        if (requirePositiveWeight)
        {
            int scoredCount = selectableScored.Count;
            selectableScored = selectableScored.Where(kv => kv.Value > 0f).ToList();
            if (selectableScored.Count == 0)
            {
                 Debug.Log($"[Shop]    DecideWinner 结果: 1号位可展示礼包决策权重均≤0（可展示候选={scoredCount}），返回空位");
                return null;
            }
        }

        float max = selectableScored.Max(x => x.Value);
        var top = selectableScored.Where(x => Mathf.Approximately(x.Value, max)).ToList();

        // 权重并列：先按「低价优先」（需求 C-RECO-09），同价再随机
        float minPrice = top.Min(x => x.Key.price);
        var cheapest = top.Where(x => Mathf.Approximately(x.Key.price, minPrice)).ToList();
        ShopDataItem winner = cheapest[UnityEngine.Random.Range(0, cheapest.Count)].Key;
        if (top.Count > 1)
             Debug.Log($"[Shop]    权重并列 {top.Count} 个(max={max:F2})，低价优先取 {winner.produceNameId}(price={winner.price})");

        ShopRecommendConfig cfg = GetCfg(winner.produceNameId);
        bool isActivity = cfg != null && cfg.specialWeight != 0 && IsHolidayOrWeekend();

        ShopLimitData winnerLimit = GetOrCreateLimitData(winner);
        winnerLimit.isActivityPack = isActivity;
        if (isActivity)
        {
            winnerLimit.SetLimitEndTime(GetCurrentHolidayEndTime());
        }
        else
        {
            winnerLimit.SetLimitEndTime(DateTime.MinValue);
        }

         Debug.Log($"[Shop]    --- DecideWinner 结果: 胜出={winner.produceNameId}, 权重={max:F2}, isActivityPack={isActivity}, isHolidayOrWeekend={IsHolidayOrWeekend()} ---");

        return new List<ShopDataItem> { winner };
    }

    private ShopRecommendConfig GetCfg(string nameId)
    {
        ShopRecommendConfig cfg;
        return _recommendConfigs.TryGetValue(nameId, out cfg) ? cfg : null;
    }

    /// <summary>
    /// 礼包档位（策划的 GiftType 字段）。
    /// 优先取商店表 shop.csv 的「礼包档位」列；推荐配置表（shop_clockbox / shop_rocketbox）里没有 GiftType 列，
    /// 解析时全被默认成 3，不能作为档位依据，只作为兜底。
    /// </summary>
    private static int GetPackTier(ShopDataItem item, ShopRecommendConfig cfg = null)
    {
        if (item != null && item.giftType > 0) return item.giftType;
        if (cfg != null && cfg.giftType > 0) return cfg.giftType;
        return 0;
    }

    /// <summary>
    /// 当前推荐位本关是否允许出「新人礼」（需求 C-RECO-09）。
    /// 规则：只做「槽位互斥」——本关只有一个槽能出新人礼（灯泡 ＞ 复活 ＞ 火箭）。
    ///
    /// ★ 已取消「同一关内出过一次就不再出」：
    ///   那条会让新人礼**自己把自己**标记成出过（_shownNewcomer[slot] = 自己），
    ///   重开弹窗时新人礼被整包踢出候选，记在它身上的曝光失败分 F 就永远不参与决策，
    ///   表现为「触发 F 后重开界面权重没重算」。现在允许同槽重复出，由 F 逐步压低它的权重，
    ///   压到低于其他候选时自然换包。
    ///   _shownNewcomer 仍保留（只用于日志/排查，不再作为拦截条件）。
    /// </summary>
    private bool CanShowNewcomerGift(RecommendSlot slot)
    {
        // 兜底：正常流程在进关时就已决出 owner（ResetNewcomerGiftForNewLevel），
        // 这里再判一次是防止有其它入口在关卡开始前就打开了道具弹窗。
        ResolveNewcomerOwner();

        if (!_newcomerOwner.HasValue)
        {
             Debug.Log($"[Shop]CanShowNewcomerGift=false: 本关没有槽位被判定为新人礼归属槽，{slot} 不允许出");
            return false;
        }

        // 本关只有决出的那个槽能出新人礼（全局唯一，避免三个槽同时出现）
        if (_newcomerOwner.Value != slot)
        {
             Debug.Log($"[Shop]CanShowNewcomerGift=false: 本关新人礼已归属 {_newcomerOwner.Value}，{slot} 不允许出");
            return false;
        }

        // 仅提示，不再拦截：同槽重复出新人礼是允许的，交给 F 权重决定是否换包
        if (_shownNewcomer.ContainsKey(slot))
        {
             Debug.Log($"[Shop]CanShowNewcomerGift: 本关 {slot} 已出过新人礼({_shownNewcomer[slot]})，" +
                      $"按「仅槽位互斥」口径允许重复出，F 决定是否换包");
        }

        return true;
    }

    /// <summary>
    /// 进入关卡时调用：清空本关新人礼记录，并**提前**决出唯一的归属槽。
    /// 需求：灯泡/复活/火箭的新人礼不能同时出现，优先级 灯泡 ＞ 复活 ＞ 火箭；
    /// 同一槽内多个新人礼候选时，价格低 ＞ 价格高。
    /// </summary>
    /// <param name="stageIndex">关卡号。同一关重复进入时不重置，保留本关已出过新人礼的状态。</param>
    public void ResetNewcomerGiftForNewLevel(int stageIndex)
    {
        if (_newcomerResetStage == stageIndex && _newcomerOwnerResolved)
        {
             Debug.Log($"[Shop][新人礼] 同一关({stageIndex})重进，保留本关新人礼状态");
            return;
        }

        _newcomerResetStage = stageIndex;
        _shownNewcomer.Clear();
        _newcomerOwner = null;
        _newcomerOwnerResolved = false;

        // 进关即判定，而不是等玩家点开某个弹窗时"先到先得"
        ResolveNewcomerOwner();
    }

    /// <summary>决出本关新人礼归属槽（每关只判一次）。</summary>
    private void ResolveNewcomerOwner()
    {
        if (_newcomerOwnerResolved) return;
        _newcomerOwnerResolved = true;

        // 审核态走"全部礼包展示"，不参与推送规则
        if (AuditConfig.IsAuditOpen)
        {
            LogShop("[新人礼] 审核态，跳过归属槽决策");
            return;
        }

        // 优先级：灯泡 3 ＞ 复活 2 ＞ 火箭 1
        RecommendSlot[] order = { RecommendSlot.Bulb, RecommendSlot.Clock, RecommendSlot.Rocket };
        foreach (RecommendSlot slot in order)
        {
            ShopDataItem cand = FindCheapestNewcomerCandidate(slot);
            if (cand == null) continue;

            _newcomerOwner = slot;
             Debug.Log($"[Shop][新人礼] 本关归属槽={slot}, 礼包={cand.produceNameId}(price={cand.price}, giftType={cand.giftType})");
            return;
        }

        LogShop("[新人礼] 本关无槽位可出新人礼");
    }

    /// <summary>
    /// 取该槽当前真正可出的新人礼（同槽多个时取价格最低）。
    /// 过滤口径与 DecideWinner 的 valid 一致：未限购满、冷却系数不为 0。
    /// </summary>
    private ShopDataItem FindCheapestNewcomerCandidate(RecommendSlot slot)
    {
        // 灯泡有三个推荐位，复活/火箭各一个
        int maxFeatured = slot == RecommendSlot.Bulb ? 3 : 1;

        List<ShopDataItem> pool = new List<ShopDataItem>();
        for (int featured = 1; featured <= maxFeatured; featured++)
        {
            pool.AddRange(GetSlotCandidates(slot, featured));
        }

        return pool
            .Where(c => IsNewcomerLabel(c.labelZh))
            .Where(c => !IsLimitedOut(c) && GetCooldownCoefficient(c) > 0f)
            .OrderBy(c => c.price)
            .FirstOrDefault();
    }

    private static bool IsNewcomerLabel(string label)
    {
        return label == "新人礼" || label == "新手礼";
    }

    /// <summary>
    /// 是否是「迎新礼包」（商店专属的 NewcomerBox）。
    ///
    /// ★ 它的 labelZh 也是「新人礼」，但和道具弹窗（灯泡/复活/火箭）的新人礼不是同一批商品：
    ///   迎新礼包只出现在商店，必须正常参与权重竞争（策划要求「未购买就参与竞争，买了才退出」），
    ///   所以它不能走道具槽的「新人礼互斥」池——那套池子的归属槽只在 Bulb/Clock/Rocket 里决出，
    ///   商店槽永远拿不到归属，等于把迎新礼包永久踢出胜出池。
    /// </summary>
    private static bool IsNewcomerBox(ShopDataItem item)
    {
        return item != null && item.produceNameId == ProductNewcomerBox;
    }

    public void MarkNewcomerShown(RecommendSlot slot, string nameId)
    {
        if (string.IsNullOrEmpty(nameId)) return;
        _shownNewcomer[slot] = nameId;
        // Debug.Log($"[Shop]MarkNewcomerShown: slot={slot}, nameId={nameId}");
    }

    public void ClearNewcomerShown()
    {
        _shownNewcomer.Clear();
        LogShop("ClearNewcomerShown");
    }

    public bool IsLastPurchasedPack(ShopDataItem item)
    {
        return item != null && _lastPurchasedPack != null
            && item.produceNameId == _lastPurchasedPack.produceNameId
            && item.type == 2;
    }

    // ======================= 复购策略的本地记录（bug54） =======================
    // 说明：以前这几个数据（最近购买礼包A / 支付调起次数 / 上次弹窗时间）都只存在运行时字段里，
    //      玩家杀进程或换一局就全丢 → 结算页永远凑不齐条件，"IAP 层推送礼包不触发"。

    private const string PrefRepurchaseLastPack = "shop_repurchase_last_pack";
    private const string PrefRepurchaseLastPopupTime = "shop_repurchase_last_popup_time";
    private const string PrefRepurchaseLastPopupEnd = "shop_repurchase_last_popup_end";
    private const string PrefRepurchaseLastOfferPack = "shop_repurchase_last_offer_pack";
    private const string PrefPayInvokePrefix = "shop_pay_invoke_";
    // 复购弹窗是否真的在结束页弹出过（「本活动期已弹过」的倒计时在策略阶段就会落盘，这里单独记「实际弹过」）
    private const string PrefRepurchasePopupShown = "shop_repurchase_popup_shown";
    // 复购礼包已成交：本活动期的截止时间（成交后入口立即收起，且本活动期不再出现）
    private const string PrefRepurchasePurchasedUntil = "shop_repurchase_purchased_until";

    // 破冰礼包：冷却起点（倒计时结束时间）+ 已展示次数（决定冷却 7/10/13 天）
    private const string PrefBreakIceCooldownStart = "shop_breakice_cooldown_start";
    private const string PrefBreakIceCount = "shop_breakice_count";
    // 破冰弹窗是否真的在结束页弹出过（弹窗次数在策略阶段就 +1，这里单独记「实际弹过」）
    private const string PrefBreakIcePopupShown = "shop_breakice_popup_shown";
    // 破冰礼包已成交：本活动期的截止时间（成交后入口立即收起，且本活动期不再出现）
    private const string PrefBreakIcePurchasedUntil = "shop_breakice_purchased_until";

    // 去广告一天推送礼包（RemoveAdsDay）：本活动期（48 小时）倒计时结束时间 + 是否真的弹过 + 已成交截止
    private const string PrefRemoveAdsDayOfferEnd = "shop_removeadsday_offer_end";
    private const string PrefRemoveAdsDayPopupShown = "shop_removeadsday_popup_shown";
    private const string PrefRemoveAdsDayPurchasedUntil = "shop_removeadsday_purchased_until";

    // 调试用：手动清除「永久去广告」后，阻止平台非消耗型补单把它重新发回来
    private const string PrefRemoveAdsRestoreBlock = "shop_removeads_restore_block";

    /// <summary>
    /// 清空「复购 / 破冰礼包」推送用到的**全部**本地记录与运行时状态（GM 重置存档时调用）。
    ///
    /// 这些数据都存在 PlayerPrefs 里（礼包A、支付调起次数、弹窗倒计时截止时间、破冰冷却与次数），
    /// 而 `GameDataManager.WipeAllGameData()` 只删 persistentDataPath 下的存档文件，删不到 PlayerPrefs，
    /// 所以重置存档后复购/破冰的倒计时、冷却、已弹次数都还会残留。
    /// </summary>
    public void ClearPromotionLocalData(string reason = "清理推广弹窗数据")
    {
        PlayerPrefs.DeleteKey(PrefRepurchaseLastPack);
        PlayerPrefs.DeleteKey(PrefRepurchaseLastPopupTime);
        PlayerPrefs.DeleteKey(PrefRepurchaseLastPopupEnd);
        PlayerPrefs.DeleteKey(PrefRepurchaseLastOfferPack);
        PlayerPrefs.DeleteKey(PrefRepurchasePopupShown);
        PlayerPrefs.DeleteKey(PrefRepurchasePurchasedUntil);
        PlayerPrefs.DeleteKey(PrefBreakIceCooldownStart);
        PlayerPrefs.DeleteKey(PrefBreakIceCount);
        PlayerPrefs.DeleteKey(PrefBreakIcePopupShown);
        PlayerPrefs.DeleteKey(PrefBreakIcePurchasedUntil);
        PlayerPrefs.DeleteKey(PrefRemoveAdsDayOfferEnd);
        PlayerPrefs.DeleteKey(PrefRemoveAdsDayPopupShown);
        PlayerPrefs.DeleteKey(PrefRemoveAdsDayPurchasedUntil);

        // 重置存档 = 回到干净状态：永久去广告的补单拦截也一并解除
        PlayerPrefs.DeleteKey(PrefRemoveAdsRestoreBlock);

        // 支付调起次数是「一个礼包一个 key」，按当前礼包表逐个删
        for (int i = 0; i < allShopItems.Count; i++)
        {
            ShopDataItem item = allShopItems[i];
            if (item == null || string.IsNullOrEmpty(item.produceNameId)) continue;
            PlayerPrefs.DeleteKey(PrefPayInvokePrefix + item.produceNameId);
        }

        PlayerPrefs.Save();

        // 运行时状态
        _lastPurchasedPack = null;
        if (_payInvokeCount != null) _payInvokeCount.Clear();
        _lastBreakIcePopupTime = DateTime.MinValue;
        _breakIceCountCache = -1;          // 下次读会重新从 PlayerPrefs 取（已删 = 0）

        // 结算页礼包登记 / 待弹窗数据 / 共享 1 号位决策
        ClearSettlementGift(reason);
        ClearPendingGiftPopup();
        ResetSlot1Decision(reason);

         Debug.Log($"[Shop][推广] 已清理复购/破冰本地数据与运行时状态: {reason}");
    }

    /// <summary>
    /// 破冰礼包本轮冷却的起点：上次弹窗的「倒计时结束时间」
    /// （非周末/节假日弹出、没有倒计时时，退化为弹窗时刻）。
    /// </summary>
    public DateTime GetBreakIceCooldownStart()
    {
        string s = PlayerPrefs.GetString(PrefBreakIceCooldownStart, "");
        DateTime t;
        return DateTime.TryParse(s, out t) ? t : DateTime.MinValue;
    }

    /// <summary>
    /// 破冰弹窗是否在结束页真正弹出过（本地持久化）。
    /// 主页入口的补登记以它为前置条件：没弹过窗就不提前显示入口。
    /// </summary>
    public bool HasBreakIcePopupShown
    {
        get { return PlayerPrefs.GetInt(PrefBreakIcePopupShown, 0) == 1; }
    }

    private void MarkBreakIcePopupShown()
    {
        if (HasBreakIcePopupShown) return;
        PlayerPrefs.SetInt(PrefBreakIcePopupShown, 1);
        PlayerPrefs.Save();
         Debug.Log("[Shop][破冰] 结束页弹窗已触发 → 之后主页/结束页入口可展示");
    }

    /// <summary>
    /// 破冰礼包是否已在「本轮活动期」内成交。
    /// 成交后入口立即收起，且本轮活动结束前不再重新登记 / 不再弹窗（需求 2026-11-21）。
    /// </summary>
    public bool IsBreakIcePurchasedInCurrentOffer
    {
        get
        {
            string s = PlayerPrefs.GetString(PrefBreakIcePurchasedUntil, "");
            DateTime until;
            if (!DateTime.TryParse(s, out until)) return false;
            return DateTime.Now < until;
        }
    }

    /// <summary>
    /// 去广告一天礼包（RemoveAdsDay）本轮限时（48 小时）结束时间（弹窗真正打开后才写入）。
    /// </summary>
    public DateTime GetRemoveAdsDayOfferEndTime()
    {
        string s = PlayerPrefs.GetString(PrefRemoveAdsDayOfferEnd, "");
        DateTime t;
        return DateTime.TryParse(s, out t) ? t : DateTime.MinValue;
    }

    /// <summary>去广告一天礼包是否在结束页真正弹出过（本地持久化，主页入口补登记前置条件）。</summary>
    public bool HasRemoveAdsDayPopupShown
    {
        get { return PlayerPrefs.GetInt(PrefRemoveAdsDayPopupShown, 0) == 1; }
    }

    private void MarkRemoveAdsDayPopupShown()
    {
        if (HasRemoveAdsDayPopupShown) return;
        PlayerPrefs.SetInt(PrefRemoveAdsDayPopupShown, 1);
        PlayerPrefs.Save();
         Debug.Log("[Shop][去广告一天] 结束页弹窗已触发 → 之后结算页/主页入口可展示");
    }

    /// <summary>
    /// 弹窗真正打开时记账：写入本轮 48 小时限时截止时间，并标记「结束页真的弹过」。
    /// 只有 <c>_removeAdsDayPopupCommitPending</c> 为 true 时才动作（预登记后被取消/被插屏让位不记账）。
    /// </summary>
    private void CommitRemoveAdsDayPopupStateOnShow()
    {
        if (!_removeAdsDayPopupCommitPending) return;
        _removeAdsDayPopupCommitPending = false;

        MarkRemoveAdsDayPopupShown();
        DateTime offerEnd = _settlementGiftEndTime != DateTime.MinValue
            ? _settlementGiftEndTime
            : DateTime.Now.AddHours(RemoveAdsDayOfferDefaultHours);
        PlayerPrefs.SetString(PrefRemoveAdsDayOfferEnd, offerEnd.ToString("yyyy-MM-dd HH:mm:ss"));
        PlayerPrefs.Save();
         Debug.Log($"[Shop][去广告一天] 弹窗真正打开 → 本轮限时截止 {offerEnd:yyyy-MM-dd HH:mm:ss}");
    }

    /// <summary>去广告一天礼包是否已在本轮限时（48 小时）内成交。</summary>
    public bool IsRemoveAdsDayPurchasedInCurrentOffer
    {
        get
        {
            string s = PlayerPrefs.GetString(PrefRemoveAdsDayPurchasedUntil, "");
            DateTime until;
            if (!DateTime.TryParse(s, out until)) return false;
            return DateTime.Now < until;
        }
    }

    private void MarkRemoveAdsDayPurchased(DateTime offerEndTime)
    {
        if (offerEndTime == DateTime.MinValue)
            offerEndTime = DateTime.Now.AddHours(RemoveAdsDayOfferDefaultHours);

        PlayerPrefs.SetString(PrefRemoveAdsDayPurchasedUntil, offerEndTime.ToString("yyyy-MM-dd HH:mm:ss"));
        PlayerPrefs.Save();
         Debug.Log($"[Shop][去广告一天] 礼包已成交 → 入口立即收起，本活动期（至 {offerEndTime:yyyy-MM-dd HH:mm}）不再展示");
    }

    /// <summary>
    /// 记录「破冰礼包已成交」：写入本轮活动期的截止时间。
    /// 活动没有明确截止时间（非周末/节假日弹出的情况，endTime = MinValue）→ 按成交时刻起 7 天内不再推。
    /// </summary>
    private void MarkBreakIcePurchased(DateTime offerEndTime)
    {
        if (offerEndTime == DateTime.MinValue)
            offerEndTime = DateTime.Now.AddDays(BreakIceCooldownBaseDays);

        PlayerPrefs.SetString(PrefBreakIcePurchasedUntil, offerEndTime.ToString("yyyy-MM-dd HH:mm:ss"));
        PlayerPrefs.Save();
         Debug.Log($"[Shop][破冰] 礼包已成交 → 入口立即收起，本活动期（至 {offerEndTime:yyyy-MM-dd HH:mm}）不再展示");
    }

    /// <summary>
    /// 这笔购买是否算「破冰礼包成交」：
    /// 破冰主力商品是一周去广告（RemoveAdsWeek），渠道没建周卡时会回退成最低价礼包，两种都算成交。
    /// </summary>
    private bool IsBreakIcePackPurchase(ShopDataItem item)
    {
        if (item == null) return false;
        if (IsRemoveAdsProduct(item.produceNameId)) return true;

        return _settlementGiftItem != null
            && !string.IsNullOrEmpty(_settlementGiftItem.produceNameId)
            && _settlementGiftItem.produceNameId == item.produceNameId;
    }

    /// <summary>
    /// 复购（限时折扣）弹窗是否在结束页真正弹出过（本地持久化）。
    /// 与破冰同口径：主页入口只在弹过窗之后才允许补登记。
    /// </summary>
    public bool HasRepurchasePopupShown
    {
        get { return PlayerPrefs.GetInt(PrefRepurchasePopupShown, 0) == 1; }
    }

    private void MarkRepurchasePopupShown()
    {
        if (HasRepurchasePopupShown) return;
        PlayerPrefs.SetInt(PrefRepurchasePopupShown, 1);
        PlayerPrefs.Save();
         Debug.Log("[Shop][复购] 结束页弹窗已触发 → 之后主页/结束页入口可展示");
    }

    /// <summary>
    /// 复购礼包是否已在「本轮活动期」内成交。
    /// ★ 需求（2026-12-07）：活动期间只允许购买一次；成交后入口立即收起，
    ///   本轮活动结束前不再重新登记 / 不再弹窗（与破冰礼包 2026-11-21 口径一致）。
    /// </summary>
    public bool IsRepurchasePurchasedInCurrentOffer
    {
        get
        {
            string s = PlayerPrefs.GetString(PrefRepurchasePurchasedUntil, "");
            DateTime until;
            if (!DateTime.TryParse(s, out until)) return false;
            return DateTime.Now < until;
        }
    }

    /// <summary>
    /// 记录「复购礼包已成交」：写入本轮活动期的截止时间。
    /// 活动没有明确截止时间（endTime = MinValue）→ 按成交时刻起 RepurchaseCooldownDays 天内不再推。
    /// </summary>
    private void MarkRepurchasePurchased(DateTime offerEndTime)
    {
        if (offerEndTime == DateTime.MinValue)
            offerEndTime = DateTime.Now.AddDays(RepurchaseCooldownDays);

        PlayerPrefs.SetString(PrefRepurchasePurchasedUntil, offerEndTime.ToString("yyyy-MM-dd HH:mm:ss"));
        PlayerPrefs.Save();
         Debug.Log($"[Shop][复购] 礼包已成交 → 入口立即收起，本活动期（至 {offerEndTime:yyyy-MM-dd HH:mm}）不再展示");
    }

    /// <summary>
    /// 这笔购买是否算「本次登记的复购礼包成交」：按登记的礼包 ID 比对。
    /// 复购礼包候选池已排除去广告、只取 type=2，所以不需要像破冰那样额外判断去广告商品。
    /// </summary>
    private bool IsRepurchasePackPurchase(ShopDataItem item)
    {
        if (item == null) return false;
        return _settlementGiftItem != null
            && !string.IsNullOrEmpty(_settlementGiftItem.produceNameId)
            && _settlementGiftItem.produceNameId == item.produceNameId;
    }

    /// <summary>记录破冰礼包本次展示：冷却起点 + 累计次数（本地持久化）。</summary>
    public void SaveBreakIcePopupState(DateTime cooldownStart, int popupCount)
    {
        PlayerPrefs.SetString(PrefBreakIceCooldownStart, cooldownStart.ToString("yyyy-MM-dd HH:mm:ss"));
        PlayerPrefs.SetInt(PrefBreakIceCount, popupCount);
        PlayerPrefs.Save();

        int cooldownDays = BreakIceCooldownBaseDays + popupCount * BreakIceCooldownStepDays;
         Debug.Log($"[Shop][破冰] 记录本次展示: 次数={popupCount}, 冷却起点（倒计时结束）={cooldownStart:yyyy-MM-dd HH:mm:ss}，" +
                $"下次需间隔 {cooldownDays} 天");
    }

    /// <summary>
    /// 记录「支付调起次数」（点击礼包、成功拉起系统支付但没完成购买时 +1），本地持久化。
    ///
    /// 需求·弹出礼包 2：只对礼包统计（金币商品 / 两个去广告不参与复购选包），无效数据不记。
    /// 价格门槛（&gt; MAX(A,10)）不在这里判：A 会随玩家购买变化，按当时的 A 过滤会丢掉历史有效次数，
    /// 统一放到选包时按「当前 A」筛。
    /// </summary>
    public void RecordPayInvoke(string produceNameId)
    {
        if (string.IsNullOrEmpty(produceNameId)) return;

        ShopDataItem item = GetProduct(produceNameId) ?? FormAllItemsGetProduct(produceNameId);
        if (item != null && (item.type != 2 || IsRemoveAdsProduct(produceNameId)))
        {
             Debug.Log($"[Shop][复购] 不记调起次数（非礼包 / 去广告商品）: {produceNameId}, type={item.type}");
            return;
        }

        int c = GetPayInvokeCount(produceNameId) + 1;
        _payInvokeCount[produceNameId] = c;

        PlayerPrefs.SetInt(PrefPayInvokePrefix + produceNameId, c);
        PlayerPrefs.Save();

         Debug.Log($"[Shop][复购] 支付调起次数 {produceNameId} = {c}（已本地记录）");
    }

    public int GetPayInvokeCount(string produceNameId)
    {
        if (string.IsNullOrEmpty(produceNameId)) return 0;

        int c;
        if (_payInvokeCount.TryGetValue(produceNameId, out c)) return c;

        c = PlayerPrefs.GetInt(PrefPayInvokePrefix + produceNameId, 0);
        _payInvokeCount[produceNameId] = c;
        return c;
    }

    /// <summary>
    /// 记录「最近一次完成购买的商店礼包 A」。
    /// 需求：不含金币商品和两个去广告商品 → 只记 type==2 的礼包，且排除去广告 SKU。
    /// </summary>
    private void SaveRepurchaseLastPack(ShopDataItem item)
    {
        if (item == null) return;
        if (item.type != 2)
        {
             Debug.Log($"[Shop][复购] 不记录为礼包A（非礼包商品）: {item.produceNameId}, type={item.type}");
            return;
        }
        if (IsRemoveAdsProduct(item.produceNameId))
        {
             Debug.Log($"[Shop][复购] 不记录为礼包A（去广告商品）: {item.produceNameId}");
            return;
        }

        PlayerPrefs.SetString(PrefRepurchaseLastPack, item.produceNameId);
        PlayerPrefs.Save();
         Debug.Log($"[Shop][复购] 记录礼包A={item.produceNameId}(price={item.price}, giftType={item.giftType})");
    }

    /// <summary>取「最近一次完成购买的礼包 A」（优先本地记录，回退运行时记录 / 购买记录，兼容老存档）。</summary>
    public ShopDataItem GetRepurchaseBasePack()
    {
        string id = PlayerPrefs.GetString(PrefRepurchaseLastPack, "");
        ShopDataItem item = null;
        if (!string.IsNullOrEmpty(id))
            item = GetProduct(id) ?? FormAllItemsGetProduct(id);

        if (item == null && _lastPurchasedPack != null)
            item = _lastPurchasedPack;

        // 兼容升级前的老存档：那时候没有本地记录，只能从购买记录（最新在前）里找最近一笔礼包
        if (item == null)
        {
            var records = GameDataManager.Instance != null && GameDataManager.Instance.UserData != null
                ? GameDataManager.Instance.UserData.purchaseRecords
                : null;

            if (records != null)
            {
                for (int i = 0; i < records.Count; i++)
                {
                    PurchaseRecord r = records[i];
                    if (r == null || string.IsNullOrEmpty(r.produceNameId)) continue;
                    if (IsRemoveAdsProduct(r.produceNameId)) continue;

                    ShopDataItem p = GetProduct(r.produceNameId) ?? FormAllItemsGetProduct(r.produceNameId);
                    if (p == null || p.type != 2) continue;

                    item = p;
                     Debug.Log($"[Shop][复购] 本地无记录，从购买记录回推礼包A={p.produceNameId}（{r.buyTime}）");
                    break;
                }
            }
        }

        if (item == null)
             Debug.Log($"[Shop][复购] 取礼包A失败：本地记录='{id}'，运行时记录={(_lastPurchasedPack != null ? _lastPurchasedPack.produceNameId : "null")}，购买记录也未命中");
        else
             Debug.Log($"[Shop][复购] 礼包A={item.produceNameId}(price={item.price}, giftType={item.giftType})，本地记录='{id}'");

        return item;
    }

    /// <summary>上次复购弹窗时间（本地持久化，仅日志/排查用）。</summary>
    public DateTime GetRepurchaseLastPopupTime()
    {
        string s = PlayerPrefs.GetString(PrefRepurchaseLastPopupTime, "");
        DateTime t;
        return DateTime.TryParse(s, out t) ? t : DateTime.MinValue;
    }

    /// <summary>记录本次复购弹窗时间（本地持久化）。</summary>
    public void SaveRepurchaseLastPopupTime(DateTime time)
    {
        PlayerPrefs.SetString(PrefRepurchaseLastPopupTime, time.ToString("yyyy-MM-dd HH:mm:ss"));
        PlayerPrefs.Save();
         Debug.Log($"[Shop][复购] 记录弹窗时间 {time:yyyy-MM-dd HH:mm:ss}");
    }

    // ---- 冷却口径：从「弹窗倒计时结束」开始算 7 天（策划口径） ----
    // 倒计时期间（Now < 上次倒计时结束）属于本次限时展示期内 → 继续展示；
    // 倒计时结束后再过 7 天，才允许出新的复购弹窗。

    /// <summary>上次复购弹窗的「倒计时结束时间」（本地持久化）。</summary>
    public DateTime GetRepurchaseLastPopupEndTime()
    {
        string s = PlayerPrefs.GetString(PrefRepurchaseLastPopupEnd, "");
        DateTime t;
        return DateTime.TryParse(s, out t) ? t : DateTime.MinValue;
    }

    /// <summary>记录本次复购弹窗的倒计时结束时间 + 本次展示的礼包（本地持久化）。</summary>
    public void SaveRepurchaseLastPopupEndTime(DateTime endTime, string packProduceNameId)
    {
        PlayerPrefs.SetString(PrefRepurchaseLastPopupEnd, endTime.ToString("yyyy-MM-dd HH:mm:ss"));
        PlayerPrefs.SetString(PrefRepurchaseLastOfferPack, packProduceNameId ?? "");
        PlayerPrefs.Save();
         Debug.Log($"[Shop][复购] 记录本次展示: 礼包={packProduceNameId}, 倒计时结束={endTime:yyyy-MM-dd HH:mm:ss}；" +
                $"该时间点之后需间隔 {RepurchaseCooldownDays} 天才有新弹窗");
    }

    /// <summary>上次展示的礼包（倒计时未结束时继续展示同一款，保持限时与加赠一致）。</summary>
    public ShopDataItem GetRepurchaseLastOfferPack()
    {
        string id = PlayerPrefs.GetString(PrefRepurchaseLastOfferPack, "");
        if (string.IsNullOrEmpty(id)) return null;
        return GetProduct(id) ?? FormAllItemsGetProduct(id);
    }

    /// <summary>
    /// 只更新「上次展示的礼包」，不动倒计时/冷却。
    /// 用途：本活动期已弹过复购弹窗后，上次那款售罄需要换个替补礼包给结算页按钮用（但不再弹窗）。
    /// </summary>
    public void SaveRepurchaseOfferPack(string packProduceNameId)
    {
        PlayerPrefs.SetString(PrefRepurchaseLastOfferPack, packProduceNameId ?? "");
        PlayerPrefs.Save();
         Debug.Log($"[Shop][复购] 更新本次展示的礼包(不弹窗) = {packProduceNameId}");
    }

    public void AddConversionFail(ShopDataItem item)
    {
        if (item == null) return;

        // 先复位：本次调用要么真的加上 +5（下面置 true），要么被跳过（档位 / 节流 / 无数据）
        payfailapplied = false;

        if (item.giftType <= 1)
        {
             Debug.Log($"[Shop]AddConversionFail 跳过: {item.produceNameId} giftType={item.giftType} <= 1");
            return;
        }

        ShopLimitData limit = GetOrCreateLimitData(item);
        if (limit == null) return;

        // ★ F 每变化一次要间隔 FailScoreChangeInterval 秒才能再变（统一节流）
        if (!TryBeginFailScoreChange(limit, "转化失败+5"))
            return;

        float before = limit.conversionFailScore;
        limit.conversionFailScore = before + 5;
        ApplyFailScoreChanged(limit, before, limit.conversionFailScore, "转化失败+5");
        payfailapplied = true;

        // F 是决策权重输入，写入后延迟落盘，避免杀进程丢失
        if (GameDataManager.Instance != null)
            GameDataManager.Instance.CommitGameDataDelayed();
    }

    public void ResetConversionFail(ShopDataItem item)
    {
        if (item == null) return;
        ShopLimitData limit = GetOrCreateLimitData(item);
        if (limit == null || limit.conversionFailScore == 0f) return;

        // ★ 归零同样是一次"数值变化"，同样受 30 秒间隔约束
        if (!TryBeginFailScoreChange(limit, "转化失败归零"))
            return;

        float before = limit.conversionFailScore;
        limit.conversionFailScore = 0f;
        ApplyFailScoreChanged(limit, before, 0f, "转化失败归零");
    }

    // ======================= 购买流程 =======================

    /// <summary>
    /// 统一发放礼包内容（shop.csv 的 productContent）。购买 / 补发 / 推送礼包都走这里，
    /// 避免各处各写一份 switch 导致「某个入口少了一种类型 → 奖励不到账」。
    ///
    /// 支持的资源类型（LimitRewordType）：
    ///   0  Coins          金币
    ///   1  Butterfly      蝴蝶道具
    ///   2  Tipstool       提示（放大镜）
    ///   3  AutoComplete   火箭（自动完成本关）
    ///   6  RemoveAds      永久去广告
    ///   7  RemoveDayAds   N 天限时去广告（count = 天数）
    ///   8  ReStartTool    复活道具
    ///   9  InfiniteEnergy N 小时无限体力（产品名自带 Energy 时交给 HandleUnlimitedEnergyPurchase，避免重复叠加）
    ///   1002 ReviveToolType 旧的复活类型，按提示灯兜底
    ///
    /// 目前礼包表没用到 4/5(限时双倍)、10(重置)、11(蛹)、12(禅意分)、13(金叶)、14(体力)、15(头像)、16~18(月卡)，
    /// 命中会打 warning，方便以后补。
    /// </summary>
    /// <param name="item">礼包配置</param>
    /// <param name="reason">资源变动原因（日志 / 埋点）</param>
    /// <param name="logPrefix">日志前缀</param>
    /// <param name="skipNonPositive">count ≤ 0 的项跳过（补发路径口径）</param>
    /// <returns>内容里是否发过 6/7（调用方据此决定要不要再按商品名兜底发去广告）</returns>
    private bool GrantProductContent(ShopDataItem item, string reason,
                                     string logPrefix = "  发放奖励", bool skipNonPositive = false,
                                     bool asIap = false)
    {
        bool removeAdsGranted = false;
        if (item == null || item.productContent == null) return false;

        // ★ 内购口径：change_reason = 内购，reason_index = 商品名（shop.csv「商品名」列）。
        //   原来这里只传一段自由文本 reason（如「萤火礼盒礼包购买」），ResReason.Resolve 认不出来，
        //   reason_index 会落到 XXX。内购是明确的封闭场景，直接显式给值，不走文本推断。
        string iapIndex = null;
        if (asIap)
        {
            iapIndex = !string.IsNullOrEmpty(item.name) ? item.name : item.produceNameId;
            if (string.IsNullOrEmpty(iapIndex)) iapIndex = ResReason.IdxUnknown;
        }

        foreach (var dataitem in item.productContent)
        {
            if (dataitem == null || dataitem.Count < 2)
            {
                 Debug.Log($"[Shop]{logPrefix} 跳过无效 productContent 项 (Count<2)");
                continue;
            }

            int count = GetInt(dataitem[1]);
            int type = GetInt(dataitem[0]);
            if (skipNonPositive && count <= 0) continue;

             Debug.Log($"[Shop]{logPrefix}: type={type}({(LimitRewordType)type}), count={count}, item={item.produceNameId}");

            switch (type)
            {
                case (int)LimitRewordType.Coins:
                    GameDataManager.Instance.UserData.UpdateGold(count, false, false, reason,
                        asIap ? iapIndex : null, asIap ? ResReason.Iap : null);
                    break;

                // 道具类：蝴蝶 / 提示 / 火箭 / 复活
                case (int)LimitRewordType.Butterfly:
                case (int)LimitRewordType.Tipstool:
                case (int)LimitRewordType.AutoComplete:
                case (int)LimitRewordType.ReStartTool:
                    GameDataManager.Instance.UserData.UpdateTool((LimitRewordType)type, count, reason,
                        string.Empty,
                        asIap ? iapIndex : null, asIap ? ResReason.Iap : null);
                    break;

                case (int)LimitRewordType.RemoveAds:
                    // 内容里的 6;N = 永久去广告（N 无意义，按永久发）
                    // ★ 已拥有永久去广告 → 礼包里的这条不发放（明心/大觉/圆满礼包含 6;1）。
                    //   与展示口径一致（ShouldHideRemoveAdsReward / ShopGiftItem.IsContentSkippedOnPurchase）。
                    if (item.produceNameId != ProductRemoveAds && IsRemoveAdsOwned())
                    {
                         Debug.Log($"[Shop]{logPrefix} 已拥有永久去广告，跳过内容里的永久去广告发放 (item={item.produceNameId})");
                        break;
                    }
                    GrantRemoveAdsByContent((int)LimitRewordType.RemoveAds, 0, item);
                    removeAdsGranted = true;
                    break;

                case (int)LimitRewordType.RemoveDayAds:
                    // 内容里的 7;N = N 天限时去广告
                    // ★ 已拥有永久去广告 → 限时去广告没有意义，不发放（也不叠加时长）
                    if (IsRemoveAdsOwned())
                    {
                         Debug.Log($"[Shop]{logPrefix} 已拥有永久去广告，跳过内容里的限时去广告发放 (item={item.produceNameId})");
                        break;
                    }
                    GrantRemoveAdsByContent((int)LimitRewordType.RemoveDayAds, count * 24, item);
                    removeAdsGranted = true;
                    break;

                case (int)LimitRewordType.InfiniteEnergy:
                    // 内容里的 9;N = N 小时无限体力
                    if (!IsUnlimitedEnergyProduct(item.produceNameId))
                        GrantUnlimitedEnergyHours(count, item);
                    break;

                case ReviveToolType:
                    GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.Tipstool, count, reason,
                        string.Empty,
                        asIap ? iapIndex : null, asIap ? ResReason.Iap : null);
                    Debug.LogWarning("[ShopManager] 旧复活类型 ReviveToolType=1002 按提示灯发放，请与道具系统确认");
                    break;

                default:
                     Debug.Log($"[Shop]{logPrefix} 未处理的商品类型: type={type}({(LimitRewordType)type}), count={count}（奖励未发放）");
                    break;
            }
        }

        return removeAdsGranted;
    }

    public void HandleGiftTablePurchaseRewards(ShopDataItem shopDataItem, ProductItem productItem)
    {
        if (shopDataItem == null)
        {
            LogShop("HandleGiftTablePurchaseRewards 跳过: shopDataItem 为空");
            return;
        }

         Debug.Log($"[Shop]HandleGiftTablePurchaseRewards 开始: {shopDataItem.produceNameId}, " +
                $"type={shopDataItem.type}, giftType={shopDataItem.giftType}, price={shopDataItem.price}");

        // 内容统一发放（0/1/2/3/6/7/8/9 全类型）
        // ★ asIap: true —— 这是道具弹窗（GetItemScreen）里的礼包内购，资源变动按内购口径上报
        bool removeAdsGrantedByContent = GrantProductContent(shopDataItem, shopDataItem.name + "礼包购买",
            asIap: true);

        if (IsRemoveAdsProduct(shopDataItem.produceNameId) && !removeAdsGrantedByContent)
        {
            // 商品本身就是去广告 SKU（RemoveADS / RemoveAdsWeek）：内容里没写 6/7 时按商品名兜底
             Debug.Log($"[Shop]  非消耗型: 去广告 {shopDataItem.produceNameId}");
            HandleRemoveAdsPurchase(shopDataItem);
        }

        if (IsUnlimitedEnergyProduct(shopDataItem.produceNameId))
        {
             Debug.Log($"[Shop]  非消耗型: 无限体力 {shopDataItem.produceNameId}");
            HandleUnlimitedEnergyPurchase(shopDataItem);
        }

        OnPackPurchased(shopDataItem);

        // ★ 道具弹窗（GetItemScreen）买到的礼包若让玩家获得永久去广告 → 商店若开着也立刻刷新
        if (IsRemoveAdsOwned() && !RemoveAdsOwnedBeforeCurrentPurchase)
            RefreshRemoveAdsCardsIfShopShowing();

         Debug.Log($"[Shop]HandleGiftTablePurchaseRewards 结束: {shopDataItem.produceNameId}");
    }

    // ======================= 补发 / 恢复购买（bug49 / bug50 / bug51） =======================

    /// <summary>
    /// 补发（补单 / 恢复购买）统一发货入口。
    ///
    /// 调用方：平台层在「启动补单」「已购查询」「恢复购买」里查到「已支付、但本地还没发过奖」的订单时进来
    /// （鸿蒙：Shop_harmony.GrantRewardIfNeeded → 这里）。
    ///
    /// 与正常购买的区别：不弹 AwardScreen、不报 PurchaseFinished 埋点（这不是一次新的转化）。
    /// 除此之外【必须完全一致】：
    ///   - 以前补发只发金币 / 蝴蝶 / 提示 / 火箭，礼包里的「无限体力(9)」「限时去广告(7)」「复活道具(8)」全丢（bug49）；
    ///   - 以前补发不写购买记录，玩家在「购买记录」里看不到这笔（bug50）。
    ///
    /// 幂等：同一 orderId 已经有购买记录 → 直接跳过（防止重复发货、重复累加支付统计）。
    ///
    /// 例外（非消耗型只恢复权益）：永久去广告（含去广告的礼包）在平台侧是非消耗型商品，
    /// 换机/重装/清档/购买记录被裁剪时会被反复查回来。这类商品只恢复 6/7 去广告权益，
    /// 金币(0)、蝴蝶(1)、提示(2)、自动完成(3)、复活(8)、无限体力(9) 等消耗品一律跳过，
    /// 否则「恢复购买」会变成可以反复刷金币的漏洞（详见方法内的 removeAdsOnlyRestore）。
    /// </summary>
    /// <param name="item">平台回调的订单信息（order_id 一定要带上，用于幂等）</param>
    /// <param name="source">日志用来源标记（启动补单 / 恢复购买）</param>
    /// <returns>true=本次真的发了货；false=跳过（找不到商品 / 已发过）</returns>
    public bool DeliverRestoredPurchase(ProductItem item, string source)
    {
        if (item == null) return false;

        string productId = !string.IsNullOrEmpty(item.ProductId) ? item.ProductId : item.ItemName;
        ShopDataItem shopDataItem = GetProduct(productId) ?? FormAllItemsGetProduct(productId);

        if (shopDataItem == null)
        {
             Debug.Log($"[Shop][补发] 未找到商品配置: {productId}（source={source}），跳过");
            return false;
        }

        // ★ 永久去广告是平台侧的非消耗型商品：清掉本地状态后，每次启动的已购查询都会把它查回来。
        //   这里按「手动清除时置的拦截标记」拦掉，避免"清完 → 重启 → 又被补单恢复"。
        //   玩家重新购买 / GM 重置存档 会解除该标记（见 GrantRemoveAdsByContent / ClearPromotionLocalData）。
        if (IsPermanentRemoveAdsProduct(shopDataItem) && IsPermanentRemoveAdsRestoreBlocked())
        {
             Debug.Log($"[Shop][补发] 永久去广告补单已拦截（本地状态被手动清除过）: " +
                    $"order={item.order_id}, source={source}；如需恢复请重新购买或重置存档");
            return false;
        }

        if (HasPurchaseRecordForOrder(item.order_id))
        {
             Debug.Log($"[Shop][补发] 订单 {item.order_id} 已有购买记录，视为已发货，跳过（source={source}）");
            return false;
        }

        // ★ 永久去广告（非消耗型）的「恢复」只恢复权益，不补发消耗品。
        //   这类商品的内容是「6;1#0;300」（去广告 + 300 金币），以前恢复时金币会跟着一起补：
        //   换机/重装/清存档、购买记录被 100 条上限挤掉、或正常购买时 order_id 为空（写成 Guid），
        //   都会让订单号去重失效 → 每恢复一次就白送一次金币（鸿蒙每次启动的已购查询都会把它查回来，可反复刷）。
        //   权益侧（GrantRemoveAdsByContent）本身幂等，重复发无害；金币 / 道具 / 体力是消耗品，
        //   恢复购买在语义上只该「把权益还回来」，所以这里只放行 6/7（去广告），其余类型一律跳过。
        //   正常购买不受影响（走 ShopItemBase / GiftTable 的完整发货）。
        bool removeAdsOnlyRestore = IsPermanentRemoveAdsProduct(shopDataItem);
        if (removeAdsOnlyRestore)
        {
             Debug.Log($"[Shop][补发] {shopDataItem.produceNameId} 为永久去广告（非消耗型）→ " +
                    $"本次只恢复去广告权益，跳过金币/道具等消耗品（order={item.order_id}, source={source}）");
        }

         Debug.Log($"[Shop][补发] 开始发货: {shopDataItem.produceNameId}(id={shopDataItem.id}), " +
                $"order={item.order_id}, price={item.LocalizedPrice}, currency={item.IsoCurrencyCode}, source={source}");

        if (shopDataItem.productContent != null)
        {
            foreach (var dataitem in shopDataItem.productContent)
            {
                if (dataitem == null || dataitem.Count < 2) continue;

                int type = GetInt(dataitem[0]);
                int count = GetInt(dataitem[1]);
                if (count <= 0) continue;

                // 非消耗型的恢复：只放行去广告类（6 永久 / 7 限时），其余（0 金币、1 蝴蝶、2 提示、
                // 3 自动完成、8 复活、9 无限体力 …）都是消耗品，恢复了就等于凭空补发一次奖励。
                if (removeAdsOnlyRestore
                    && type != (int)LimitRewordType.RemoveAds
                    && type != (int)LimitRewordType.RemoveDayAds)
                {
                     Debug.Log($"[Shop][补发] 跳过消耗品: type={type}, count={count}" +
                            $"（永久去广告恢复只发权益，不发消耗品）");
                    continue;
                }

                 Debug.Log($"[Shop][补发] 发放: type={type}, count={count}");
                switch (type)
                {
                    case (int)LimitRewordType.Coins:
                        // ★ bug65：以前 updateui=false，补单发生在主页已经显示之后，
                        //   金币栏收不到刷新事件，必须切一次界面再回来才正常。
                        //   这里改成同步刷新 UI。
                        GameDataManager.Instance.UserData.UpdateGold(count, false, true, $"{source}补发 {item.ItemName}");
                        break;
                    case (int)LimitRewordType.Butterfly:
                        GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.Butterfly, count, $"{source}补发 {item.ItemName}");
                        break;
                    case (int)LimitRewordType.Tipstool:
                        GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.Tipstool, count, $"{source}补发 {item.ItemName}");
                        break;
                    case (int)LimitRewordType.AutoComplete:
                        GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.AutoComplete, count, $"{source}补发 {item.ItemName}");
                        break;
                    case (int)LimitRewordType.ReStartTool:
                        // 复活道具（toolId=105）
                        GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.ReStartTool, count, $"{source}补发 {item.ItemName}");
                        break;
                    case (int)LimitRewordType.InfiniteEnergy:
                        // 内容里的 9;N = N 小时无限体力
                        GrantUnlimitedEnergyHours(count, shopDataItem);
                        break;
                    case (int)LimitRewordType.RemoveAds:
                        GrantRemoveAdsByContent((int)LimitRewordType.RemoveAds, 0, shopDataItem);
                        break;
                    case (int)LimitRewordType.RemoveDayAds:
                        // 内容里的 7;N = N 天限时去广告
                        GrantRemoveAdsByContent((int)LimitRewordType.RemoveDayAds, count * 24, shopDataItem);
                        break;
                    default:
                         Debug.Log($"[Shop][补发] 未处理的商品类型: type={type}, count={count}");
                        break;
                }
            }
        }

        // ---------- 支付统计（补发说明这次支付第一次成功落盘，按正常购买记账） ----------
        var userData = GameDataManager.Instance.UserData;
        bool firstPay = userData.TotalPayTimes == 0;
        if (firstPay) userData.firstPayTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        userData.lastPayTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        userData.LastPayTimeTicks = DateTime.Now.Ticks;
        userData.TotalPayTimes++;
        // 平台订单价的单位要归一成「元」再记账（华为/鸿蒙是分），否则统计会放大 100 倍
        float paidYuan = ToYuanPrice(item.LocalizedPrice, shopDataItem.price);
        userData.TotalRevenue += paidYuan;
        if (paidYuan > userData.MaxSinglePayAmount)
            userData.MaxSinglePayAmount = paidYuan;

        // ★ 付费保护（cypz_payProtect）：补单也代表这笔支付真实成功，按支付时刻续保护
        ChessDynamicHardManager.RecordPayProtect("补单");

        // ---------- 购买记录（bug50） ----------
        AddPurchaseRecordForRestore(shopDataItem, item, source);

        // ---------- 限购计数 / 付费倾向 / 推荐位锁定 ----------
        OnPackPurchased(shopDataItem);

        // ---------- 立刻落盘：下次启动才不会又补一遍 / 又丢一遍（bug51） ----------
        GameDataManager.Instance.CommitGameData();

        // ★ bug65 兜底：补单拿到的道具 / 金币可能不是通过 UpdateGold 发的（或补单早于主页订阅），
        //   这里统一广播一次「全量刷新」，让已经打开的金币栏 / 工具栏立刻同步，不用切界面。
        EventDispatcher.instance?.TriggerChangeGoldUI(0, true);

         Debug.Log($"[Shop][补发] 发货完成并已落盘: {shopDataItem.produceNameId}, order={item.order_id}");
        return true;
    }

    /// <summary>该订单号是否已经写过购买记录（补发幂等判断）。空订单号一律视为没有记录。</summary>
    public bool HasPurchaseRecordForOrder(string orderId)
    {
        if (string.IsNullOrEmpty(orderId)) return false;

        var records = GameDataManager.Instance != null && GameDataManager.Instance.UserData != null
            ? GameDataManager.Instance.UserData.purchaseRecords
            : null;
        if (records == null) return false;

        for (int i = 0; i < records.Count; i++)
        {
            if (records[i] != null && records[i].orderId == orderId) return true;
        }
        return false;
    }

    /// <summary>
    /// 把平台回传的价格归一成「元」。
    /// 华为 / 鸿蒙的订单价单位是分（华为 <c>getPrice()</c> 注释即"单位：分"，鸿蒙 <c>order.price</c> 同理），
    /// Google Play 的 <c>localizedPrice</c> 是元。这里用配置价做参照：
    /// 更接近「配置价 × 100」就判定为分，除以 100；否则原样返回。
    /// 没有配置价可参照时原样返回，不做无依据的换算。
    /// </summary>
    /// <param name="rawPrice">平台回调/订单查询给的价格</param>
    /// <param name="configPrice">本地商品配置价（元），没有则传 0</param>
    public static float ToYuanPrice(float rawPrice, float configPrice)
    {
        if (rawPrice <= 0f) return 0f;

        // 有配置价（元）作参照：比较「按分理解」和「按元理解」哪个更接近配置价
        if (configPrice > 0f)
        {
            float asFen  = Mathf.Abs(rawPrice - configPrice * 100f);
            float asYuan = Mathf.Abs(rawPrice - configPrice);
            if (asFen < asYuan) return rawPrice / 100f;
            return rawPrice;
        }

        // 没有配置价参照：华为 / 鸿蒙的订单价单位固定是「分」
        // （Shop_huawei 的 getPrice() 注释即“单位：分”，Shop_harmony 的 order.price 同为分），
        // 因此这两端可无条件归一；iOS / Android 的价格本身是元，不做换算。
#if UNITY_HUAWEI || UNITY_OPENHARMONY
        return rawPrice / 100f;
#else
        return rawPrice;
#endif
    }

    /// <summary>补发时写一条购买记录（结构 / 快照规则与 GiftTable.RecordPurchase、ShopItemBase.RecordPurchase 一致）。</summary>
    private void AddPurchaseRecordForRestore(ShopDataItem shopDataItem, ProductItem item, string source)
    {
        try
        {
            // ★ 补单金额 100 倍问题：华为/鸿蒙的订单价单位是「分」（华为 getPrice() 注释即"单位：分"，
            //   鸿蒙 order.price 同样是分），而「消费记录」里的 price 统一按「元」展示
            //   （正常购买写的是 ShopDataItem.price 配置价）。以前这里直接取 item.LocalizedPrice，
            //   补单记录就变成了 配置价×100。
            //   口径：优先配置价（元，与正常购买一致），配置价缺失时才用平台价并做分→元换算。
            float platformPrice = ToYuanPrice(item?.LocalizedPrice ?? 0f, shopDataItem.price);
            float price = shopDataItem.price > 0 ? shopDataItem.price : platformPrice;

            string nameText = MultilingualManager.Instance?.GetString(shopDataItem.name)
                              ?? shopDataItem.name
                              ?? shopDataItem.produceNameId
                              ?? "";

            var record = new PurchaseRecord
            {
                orderId = string.IsNullOrEmpty(item?.order_id)
                    ? Guid.NewGuid().ToString("N")
                    : item.order_id,
                produceNameId = shopDataItem.produceNameId ?? "",
                nameKey = shopDataItem.name ?? "",
                nameText = nameText,
                price = price,
                originalPrice = shopDataItem.originalPrice,
                currency = item?.IsoCurrencyCode ?? "",
                showIcon = shopDataItem.showIcon ?? "",
                limitRewordType = shopDataItem.type,
                buyTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                productContent = shopDataItem.DeepCopy()?.productContent ?? new List<List<string>>(),
            };

            GameDataManager.Instance?.UserData?.AddPurchaseRecord(record);

             Debug.Log($"[Shop][补发] 购买记录已写入（{source}）: name={record.nameText}, order={record.orderId}, " +
                    $"price={record.price}, contentCount={record.productContent.Count}");
        }
        catch (Exception ex)
        {
             Debug.Log($"[Shop][补发] 购买记录写入异常: {ex.Message}");
        }
    }

    /// <summary>
    /// 按礼包内容发放去广告（6=永久 / 7=限时 N 天）。
    /// 与 ShopItemBase.HandleRemoveAdsPurchaseInternal 同一套数据结构（UserData.limitShopItems + adstype），
    /// 只是把「读商品名猜类型」改成「读内容类型」，这样补发也能正确发限时去广告。
    /// </summary>
    private void GrantRemoveAdsByContent(int adstype, int hours, ShopDataItem source)
    {
        bool permanent = adstype == (int)LimitRewordType.RemoveAds;
        if (!permanent && hours <= 0) hours = 24;   // 内容里没写时长时兜底 1 天

        // ★ 玩家真的又买到了永久去广告（或礼包里含 6）→ 之前"清除后拦截补单"的标记失效，
        //   否则重装/换机时的正常补单会被误拦。
        if (permanent) SetPermanentRemoveAdsRestoreBlock(false, $"永久去广告重新发放（{source?.produceNameId}）");

         Debug.Log($"[Shop][补发] 去广告发放: adstype={adstype}, permanent={permanent}, hours={hours}, item={source?.produceNameId}");

        ShopLimitData exist = GameDataManager.Instance.UserData.limitShopItems
            .Find(x => x.adstype == adstype);

        // ★ bug64：同 adstype 的记录一律「续期」，不再区分是否 isoverdate。
        //   以前 isoverdate 为 true 时会走 else 新建一条记录，把玩家还没用完的剩余时长直接丢掉，
        //   还会留下多条同 adstype 的重复记录（Find 只取第一条，容易读到旧的那条）。
        if (exist != null)
        {
            if (permanent)
            {
                exist.isget = true;
                exist.isopen = false;
                exist.isoverdate = false;
                exist.endtime = "";
                exist.gettime = GameTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            }
            else
            {
                // 基准时间 = max(原结束时间, 当前时间)：剩余时长保留并叠加，绝不倒退
                DateTime now = GameTime.Now;
                DateTime baseEnd = now;
                DateTime oldEnd = exist.GetEndTime();
                if (oldEnd != DateTime.MinValue && oldEnd > now) baseEnd = oldEnd;

                DateTime newEnd = baseEnd.AddHours(hours);
                exist.endtime = newEnd.ToString("yyyy-MM-dd HH:mm:ss");
                exist.isget = true;
                exist.isopen = false;
                exist.isoverdate = false;
                exist.gettime = now.ToString("yyyy-MM-dd HH:mm:ss");
                 Debug.Log($"[Shop][补发] 限时去广告续期: 原结束={oldEnd:yyyy-MM-dd HH:mm:ss}, 新结束={newEnd:yyyy-MM-dd HH:mm:ss}");
            }
        }
        else
        {
            DateTime now = GameTime.Now;
            DateTime newEnd = permanent ? DateTime.MinValue : now.AddHours(hours);
            GameDataManager.Instance.UserData.limitShopItems.Add(new ShopLimitData
            {
                id = source != null ? source.id : 0,
                nameid = source != null ? source.produceNameId : "",
                endtime = permanent ? "" : newEnd.ToString("yyyy-MM-dd HH:mm:ss"),
                isopen = false,
                gettime = now.ToString("yyyy-MM-dd HH:mm:ss"),
                adstype = adstype,
                isget = true,
                isoverdate = false,
            });
             Debug.Log($"[Shop][补发] 新增去广告记录: adstype={adstype}, permanent={permanent}, " +
                    $"endtime={(permanent ? "永久" : newEnd.ToString("yyyy-MM-dd HH:mm:ss"))}");
        }

        OnRemoveAdsApplied(adstype);
        if (AdRuleManager.Instance != null) AdRuleManager.Instance.HideBannerAd();
        UpdateAdsBtnUI?.Invoke(permanent ? null : GameTime.Now.ToString(), true);
        RefreshLimitData();
    }

    /// <param name="purchaseSource">
    /// 购买来源（写进「消费记录」便于对账）。推送礼包的三个入口由弹窗显式传入：
    /// 破冰弹窗 / 复购弹窗 / 结算页礼包按钮（这三者都经 <c>AdsDiscountScreen</c>）、广告失败页单道具。
    /// 不传则按 <see cref="pendingGiftPopupMode"/> 推断，再不行归为「单道具购买」。
    /// </param>
    public void OnPurchaseSuccess(ProductItem item, string purchaseSource = null)
    {
         Debug.Log($"[Shop]========== OnPurchaseSuccess 开始: ProductId={item?.ProductId}, ItemName={item?.ItemName}, LocalizedPrice={item?.LocalizedPrice}, source={purchaseSource} ==========");

        string recordSource = string.IsNullOrEmpty(purchaseSource)
            ? (pendingGiftPopupMode == GiftPopupMode.None ? "单道具购买" : "推送礼包")
            : purchaseSource;

        ShopDataItem shopDataItem = GetProduct(item.ProductId);
        if (shopDataItem == null)
        {
             Debug.Log($"[Shop]购买成功但商店未找到该商品: {item.ProductId}");
            // ★ 商品没匹配到商店配置也要留痕：否则一旦配置漏了 / 动态档位没进表，
            //   玩家付了钱却在「消费记录」里什么都看不到，客服完全无法对账。
            RecordPurchaseFallback(item, recordSource);
            return;
        }

         Debug.Log($"[Shop]匹配到商店商品: id={shopDataItem.id}, produceNameId={shopDataItem.produceNameId}, type={shopDataItem.type}, giftType={shopDataItem.giftType}, price={shopDataItem.price}, label={shopDataItem.labelZh}");

        // ★ bug54：复购弹窗的「加量不加价」加赠金币只对这一单生效（不污染商店里的商品数据）
        int giftBonusGold = ConsumePendingGiftBonus(shopDataItem.produceNameId);

        Game.self.Shop.CurrentShopDataItem = shopDataItem.DeepCopy();
        if (giftBonusGold > 0)
        {
            // 内购成功弹窗里也要看到这份加赠（并进已有金币条目，不新增奖励项）
            MergeBonusGoldIntoContent(Game.self.Shop.CurrentShopDataItem, giftBonusGold);
        }

        // ★ 记录「购买前是否已拥有永久去广告」快照：AwardScreen 的 OnEnable 在 ShowPanel 时就跑，
        //   必须在这之前采集，否则发完礼包里的 6;1 之后状态已变成「已拥有」。
        CaptureRemoveAdsOwnedBeforePurchase();

        SystemManager.Instance.ShowPanel(PanelType.AwardScreen);

        // ★ 推送礼包（破冰 / 复购弹窗、结算页礼包按钮、广告失败页单道具）都走这里。
        //   以前这份 switch 缺 8 复活道具 / 9 无限体力，7 天去广告也只刷了 UI 没写存档 → 礼包奖励没到账；
        //   现在统一走 GrantProductContent（与礼包表购买、补发同一套逻辑）。
        // ★ asIap: true —— 商店内购成功，资源变动按内购口径上报（reason_index 取中文商品名）
        bool removeAdsGrantedByContent = GrantProductContent(shopDataItem, "商店购买" + item.ItemName,
            asIap: true);

        // 商品本身就是去广告 SKU（RemoveADS / RemoveAdsWeek）：内容里没写 6/7 时才按商品名兜底
        if (IsRemoveAdsProduct(shopDataItem.produceNameId) && !removeAdsGrantedByContent)
        {
             Debug.Log($"[Shop]非消耗型: 去广告 {shopDataItem.produceNameId}");
            HandleRemoveAdsPurchase(shopDataItem);
        }
        if (IsUnlimitedEnergyProduct(shopDataItem.produceNameId))
        {
             Debug.Log($"[Shop]非消耗型: 无限体力 {shopDataItem.produceNameId}");
            HandleUnlimitedEnergyPurchase(shopDataItem);
        }

        // ★ bug54：复购礼包加赠金币（弹窗里卖出才有的那份）
        if (giftBonusGold > 0)
        {
            GameDataManager.Instance.UserData.UpdateGold(giftBonusGold, false, false, "复购礼包加量不加价","推送礼包加赠",ResReason.Iap);
             Debug.Log($"[Shop][复购] 已发放加赠金币 +{giftBonusGold}（{shopDataItem.produceNameId}）");
        }

        shopManager.paysuccess = true;

        bool firstPay = GameDataManager.Instance.UserData.TotalPayTimes == 0;
        if (firstPay)
            GameDataManager.Instance.UserData.firstPayTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        GameDataManager.Instance.UserData.lastPayTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        GameDataManager.Instance.UserData.LastPayTimeTicks = DateTime.Now.Ticks;
        GameDataManager.Instance.UserData.TotalPayTimes++;
        GameDataManager.Instance.UserData.TotalRevenue += item.LocalizedPrice;
        DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedShopBuy, 1);

        // ★ 付费保护（cypz_payProtect）：内购成功 → 保护到期时刻 = 支付时刻 + D 天
        ChessDynamicHardManager.RecordPayProtect("商店内购");

         Debug.Log($"[Shop]支付统计: firstPay={firstPay}, TotalPayTimes={GameDataManager.Instance.UserData.TotalPayTimes}, TotalRevenue={GameDataManager.Instance.UserData.TotalRevenue}");

        if (!UIUtilities.isEditMode)
        {
            AnalyticMgr.PurchaseFinished(item, firstPay);
#if UNITY_HUAWEI
            item?.OnShipmentCompleted(true);
#endif
        }

        OnPackPurchased(shopDataItem);

        // ★ 本次购买让玩家获得了永久去广告（本单商品 / 礼包内容里的 6;N）→ 立刻刷新商店里去广告相关卡片。
        //   覆盖破冰 / 复购弹窗、结算页礼包按钮等「不在商店卡片上成交」的入口：
        //   原来这些入口买完后，商店里「去除广告」那张卡还显示原价、按钮还能点，必须关店重进才刷新。
        if (IsRemoveAdsOwned() && !RemoveAdsOwnedBeforeCurrentPurchase)
            RefreshRemoveAdsCardsIfShopShowing();

        // ★ 购买记录：推送礼包（破冰 / 复购弹窗、结算页礼包按钮）和广告失败页单道具都只走这条链路，
        //   而以前这里<b>完全没写购买记录</b> → 「商店→消费记录」里看不到这些订单。
        //   口径与 ShopItemBase.RecordPurchase / GiftTable.RecordPurchase 保持一致。
        RecordPurchaseForShopItem(shopDataItem, item, recordSource);

        if (shopDataItem.produceNameId == ProductSingleGoods)
        {
            if (!GameDataManager.Instance.UserData.isDayMoneyBuy)
            {
                GameDataManager.Instance.UserData.isDayMoneyBuy = true;
            }
        }

        // ★ 复购礼包（复购弹窗 / 结算页「限时折扣」按钮）成交后不再弹「xxx 购买成功！」toast：
        //   AwardScreen 已经是成功反馈，这里再弹一次是重复提示。
        if (pendingGiftPopupMode != GiftPopupMode.Repurchase)
            MessageSystem.Instance.ShowTip($"{shopDataItem.name} 购买成功！");
        MessageSystem.Instance.HideLoadingAnimation();

        // ★ bug50/bug51：立刻落盘，避免「买完杀进程」导致奖励丢失且平台已标记发货不再补发
        if (GameDataManager.Instance != null) GameDataManager.Instance.CommitGameData();

         Debug.Log($"[Shop]========== OnPurchaseSuccess 结束: {shopDataItem.produceNameId} ==========");
    }

    public const int ReviveToolType = 1002;

    // ======================= ★ 购买记录写入（推送礼包链路） =======================

    /// <summary>
    /// 写入一条购买记录到 <c>UserData.purchaseRecords</c>（商店「消费记录」弹窗的数据源）。
    ///
    /// 背景：只有商店界面（<see cref="ShopItemBase"/>）和礼包表（GiftTable）两条链路写了记录，
    /// 破冰礼包 / 复购礼包弹窗、结算页礼包按钮、广告失败页单道具都走
    /// <see cref="OnPurchaseSuccess"/>，这里以前没写 → 「消费记录」里完全看不到这些订单。
    ///
    /// 口径（与 ShopItemBase.RecordPurchase / GiftTable.RecordPurchase 一致）：
    ///   - 名称：优先 MultilingualManager 翻译 nameKey，回退 produceNameId；
    ///   - 价格：ShopDataItem.price（商店配置价，与其它记录口径一致）；
    ///   - 内容：productContent 深拷贝快照；<b>带复购加赠金币的这一单用 CurrentShopDataItem</b>，
    ///     让玩家在记录里看到实际拿到的内容（加赠已并进金币条目）；
    ///   - 时间：yyyy-MM-dd HH:mm:ss；订单号取第三方 order_id，没有则生成 GUID。
    /// </summary>
    public void RecordPurchaseForShopItem(ShopDataItem shopDataItem, ProductItem item, string source = "推送礼包")
    {
        try
        {
            if (shopDataItem == null)
            {
                LogShop($"[购买记录] {source}: shopDataItem 为空，跳过写入");
                return;
            }

            // 内容快照源：本次成交的商品副本（复购加赠已并入），否则用配置项
            ShopDataItem snapshotSource = shopDataItem;
            if (Game.self != null && Game.self.Shop != null)
            {
                ShopDataItem current = Game.self.Shop.CurrentShopDataItem;
                if (current != null && current.produceNameId == shopDataItem.produceNameId)
                    snapshotSource = current;
            }

            string nameText = MultilingualManager.Instance != null
                ? MultilingualManager.Instance.GetString(shopDataItem.name)
                : null;
            if (string.IsNullOrEmpty(nameText)) nameText = shopDataItem.name;
            if (string.IsNullOrEmpty(nameText)) nameText = shopDataItem.produceNameId ?? "";

            var record = new PurchaseRecord
            {
                orderId = string.IsNullOrEmpty(item?.order_id)
                    ? Guid.NewGuid().ToString("N")
                    : item.order_id,

                produceNameId = shopDataItem.produceNameId ?? "",
                nameKey = shopDataItem.name ?? "",
                nameText = nameText,

                price = shopDataItem.price,
                originalPrice = shopDataItem.originalPrice,
                currency = item?.IsoCurrencyCode ?? "",

                showIcon = shopDataItem.showIcon ?? "",
                limitRewordType = shopDataItem.type,

                buyTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),

                // ★ 本单购买前是否已拥有永久去广告（发放前在购买入口采集的快照），
                //   购买记录据此决定去广告项展示与否。
                ownedRemoveAdsBeforePurchase = shopManager != null
                    ? shopManager.RemoveAdsOwnedBeforeCurrentPurchase
                    : (bool?)null,

                productContent = snapshotSource.DeepCopy()?.productContent ?? new List<List<string>>()
            };

            GameDataManager.Instance?.UserData?.AddPurchaseRecord(record);

            LogShop($"[购买记录] {source} 已写入: {record.nameText}({record.produceNameId}), " +
                    $"价格={record.price}, 内容={record.productContent.Count} 项, 时间={record.buyTime}");
        }
        catch (Exception ex)
        {
            LogShop($"[购买记录] {source} 写入异常: {ex.Message}");
        }
    }

    /// <summary>
    /// 兜底购买记录：商品在商店配置里查不到时（动态档位 / 配置漏配），仍按第三方回调里的信息留一条，
    /// 保证「付了钱但消费记录空白」不会发生。名称/价格只能取支付回调本身带的信息。
    /// </summary>
    private void RecordPurchaseFallback(ProductItem item, string source)
    {
        try
        {
            if (item == null) return;

            // ★ 价格口径统一为「配置价优先 + 平台价兜底并做分→元归一」：
            //   当前商店列表（shopItems）没匹配到配置时，再从「全量商品表」（allShopItems）捞一次，
            //   能捞到就用它的配置价（元，与正常购买记录一致）作记录价，同时用它作分/元判定参照；
            //   实在捞不到才用平台价，并交给 ToYuanPrice 归一。
            ShopDataItem allConfig = null;
            if (!string.IsNullOrEmpty(item.ProductId))
            {
                try { allConfig = FormAllItemsGetProduct(item.ProductId); }
                catch (Exception ex) { LogShop($"[购买记录] {source} 全量商品表查找异常: {ex.Message}"); }
            }

            float configPrice   = allConfig != null && allConfig.price > 0f ? allConfig.price : 0f;
            float platformPrice = ToYuanPrice(item.LocalizedPrice, configPrice);
            float price         = configPrice > 0f ? configPrice : platformPrice;
            float originalPrice = allConfig != null && allConfig.originalPrice > 0f
                ? allConfig.originalPrice
                : price;

            string produceNameId = !string.IsNullOrEmpty(item.ProductId) ? item.ProductId : item.ItemName;
            string nameText = MultilingualManager.Instance != null
                ? MultilingualManager.Instance.GetString(item.ItemName)
                : null;
            if (string.IsNullOrEmpty(nameText)) nameText = item.ItemName;
            if (string.IsNullOrEmpty(nameText)) nameText = produceNameId ?? "";

            var record = new PurchaseRecord
            {
                orderId = string.IsNullOrEmpty(item.order_id) ? Guid.NewGuid().ToString("N") : item.order_id,
                produceNameId = produceNameId ?? "",
                nameKey = item.ItemName ?? "",
                nameText = nameText,
                price = price,
                originalPrice = originalPrice,
                currency = item.IsoCurrencyCode ?? "",
                showIcon = allConfig != null ? (allConfig.showIcon ?? "") : "",
                limitRewordType = allConfig != null ? allConfig.type : 0,
                buyTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                productContent = allConfig != null
                    ? (allConfig.DeepCopy()?.productContent ?? new List<List<string>>())
                    : new List<List<string>>()
            };

            GameDataManager.Instance?.UserData?.AddPurchaseRecord(record);

            LogShop($"[购买记录] {source} 兜底写入（商店未匹配配置）: {record.nameText}({record.produceNameId}), " +
                    $"价格={record.price}（配置价={configPrice}, 平台价={item.LocalizedPrice}→{platformPrice}）, 时间={record.buyTime}");
        }
        catch (Exception ex)
        {
            LogShop($"[购买记录] {source} 兜底写入异常: {ex.Message}");
        }
    }

    private bool IsUnlimitedEnergyProduct(string produceNameId)
    {
        return produceNameId != null && produceNameId.Contains("Energy");
    }

    /// <summary>
    /// 直接发放 N 小时无限体力（供礼包内容里的 9;N 使用，与产品级的 HandleUnlimitedEnergyPurchase 区分）。
    /// </summary>
    private void GrantUnlimitedEnergyHours(int hours, ShopDataItem item)
    {
        if (hours <= 0) return;

        var userData = GameDataManager.Instance.UserData;

        double beforeRemain = userData.GetUnlimitedEnergyRemainSeconds();
        DateTime newEnd = userData.AddUnlimitedEnergy(hours);
        double afterRemain = userData.GetUnlimitedEnergyRemainSeconds();

         Debug.Log($"[Shop]礼包发放无限体力: {item?.produceNameId}, +{hours}h, " +
                $"原剩余={TimeSpan.FromSeconds(beforeRemain):hh\\:mm\\:ss}, " +
                $"新剩余={TimeSpan.FromSeconds(afterRemain):hh\\:mm\\:ss}, " +
                $"新结束={newEnd:yyyy-MM-dd HH:mm:ss}");

        EventDispatcher.instance.TriggerUpdateLayerCoin(false, true);
    }

    private void HandleRemoveAdsPurchase(ShopDataItem shopDataItem)
    {
        int adstype = (int)LimitRewordType.RemoveDayAds;
        bool permanent = shopDataItem.produceNameId == ProductRemoveAds;
        int hours = 0;
        if (permanent)
        {
            adstype = (int)LimitRewordType.RemoveAds;
            hours = 0;
        }
        else if (shopDataItem.produceNameId == ProductRemoveAdsDaily
              || shopDataItem.produceNameId == ProductRemoveAdsWeekly
              || shopDataItem.produceNameId == ProductRemoveAdsWeekLegacy)
        {
            adstype = (int)LimitRewordType.RemoveDayAds;
            // 1 天去广告（RemoveAdsDay）24h；一周去广告（RemoveAdsWeek2）与已弃用的老 RemoveAdsWeek 168h
            hours = shopDataItem.produceNameId == ProductRemoveAdsDaily ? 1 * 24 : 7 * 24;
        }

         Debug.Log($"[Shop]HandleRemoveAdsPurchase: {shopDataItem.produceNameId}, permanent={permanent}, hours={hours}");

        ShopLimitData exist = GameDataManager.Instance.UserData.limitShopItems.Find(x => x.adstype == adstype);
        // ★ bug64：同 adstype 一律续期（见 GrantRemoveAdsByContent 同款处理），避免剩余时长被覆盖 / 产生重复记录
        if (exist != null)
        {
            if (permanent)
            {
                // 永久去广告不该有结束时间（以前这里会把 endtime 写成「当前时间」，等于刚买就过期显示）
                exist.endtime = "";
                exist.isget = true;
                exist.isopen = false;
                exist.isoverdate = false;
                exist.gettime = GameTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                 Debug.Log($"[Shop]  永久去广告续期: 记录已更新 (id={exist.id})");
            }
            else
            {
                DateTime now = GameTime.Now;
                DateTime baseEnd = now;
                DateTime oldEnd = exist.GetEndTime();
                if (oldEnd != DateTime.MinValue && oldEnd > now)
                    baseEnd = oldEnd;

                DateTime newEnd = baseEnd.AddHours(hours);
                exist.SetEndTime(newEnd);
                exist.isget = true;
                exist.isopen = false;
                exist.isoverdate = false;
                exist.gettime = now.ToString("yyyy-MM-dd HH:mm:ss");
                 Debug.Log($"[Shop]  续期: 原结束={oldEnd}, 新结束={newEnd}");
            }
        }
        else
        {
            DateTime now = GameTime.Now;
            DateTime newEnd = hours > 0 ? now.AddHours(hours) : DateTime.MinValue;
            GameDataManager.Instance.UserData.limitShopItems.Add(new ShopLimitData()
            {
                id = shopDataItem.id,
                nameid = shopDataItem.produceNameId,
                endtime = hours > 0 ? newEnd.ToString("yyyy-MM-dd HH:mm:ss") : "",
                isopen = false,
                gettime = now.ToString("yyyy-MM-dd HH:mm:ss"),
                adstype = adstype,
                isget = true,
                isoverdate = false,
            });
             Debug.Log($"[Shop]  新增记录: adstype={adstype}, endtime={(hours > 0 ? newEnd.ToString("yyyy-MM-dd HH:mm:ss") : "永久")}");
        }

        OnRemoveAdsApplied(adstype);
        UpdateAdsBtnUI?.Invoke(permanent ? null : GameTime.Now.ToString(), true);

        RefreshLimitData();
    }

    private void HandleUnlimitedEnergyPurchase(ShopDataItem shopDataItem)
    {
        int hours = ParseUnlimitedEnergyHours(shopDataItem);
        if (hours <= 0)
        {
             Debug.Log($"[Shop]HandleUnlimitedEnergyPurchase 跳过: {shopDataItem.produceNameId} 未解析到有效小时数");
            return;
        }

        var userData = GameDataManager.Instance.UserData;

        double beforeRemain = userData.GetUnlimitedEnergyRemainSeconds();
        DateTime newEnd = userData.AddUnlimitedEnergy(hours);
        double afterRemain = userData.GetUnlimitedEnergyRemainSeconds();

         Debug.Log($"[Shop]HandleUnlimitedEnergyPurchase: {shopDataItem.produceNameId}, +{hours}h, " +
                $"原剩余={TimeSpan.FromSeconds(beforeRemain):hh\\:mm\\:ss}, " +
                $"新剩余={TimeSpan.FromSeconds(afterRemain):hh\\:mm\\:ss}, " +
                $"新结束={newEnd:yyyy-MM-dd HH:mm:ss}");

        EventDispatcher.instance.TriggerUpdateLayerCoin(false, true);
    }

    private int ParseUnlimitedEnergyHours(ShopDataItem item)
    {
        if (item == null) return 0;
        if (string.IsNullOrEmpty(item.produceNameId)) return 0;
        string s = item.produceNameId;

        int idx = s.Length - 1;
        while (idx >= 0 && char.IsDigit(s[idx])) idx--;
        if (idx == s.Length - 1) return 0;

        int hours;
        return int.TryParse(s.Substring(idx + 1), out hours) ? hours : 0;
    }

    /// <summary>
    /// 礼包购买后的统一收口：付费倾向 / 探价 / 档位累计 / 购买次数 / 推荐位锁定 + 购买后权重快照。
    /// 调用方：GiftTable（复活、道具弹窗）、ShopManager.OnPurchaseSuccess、ShopItemBase（商店界面 1/2 号位等）。
    /// 注意：这里会 buyCount++，调用方不要再自行累加。
    /// </summary>
    public void OnPackPurchased(ShopDataItem shopDataItem)
    {
         Debug.Log($"[Shop]OnPackPurchased 开始: {shopDataItem.produceNameId}, type={shopDataItem.type}, giftType={shopDataItem.giftType}, price={shopDataItem.price}");

        if (shopDataItem.type == 2)
        {
            _lastPurchasedPack = shopDataItem;
             Debug.Log($"[Shop]  记录上次购买礼包: {_lastPurchasedPack.produceNameId}");

            // ★ bug54：复购策略要以「最近一次完成购买的礼包A」为基准，必须跨进程保存
            SaveRepurchaseLastPack(shopDataItem);
        }

        // ★ 需求（2026-11-21）：破冰礼包 —— 买过之后入口必须立即隐藏，本活动期也不再出现
        //   （破冰是「首购引导」型礼包，卖的是去广告周卡，重复推没有意义）。
        //
        // ★ 需求（2026-12-07）：复购礼包 —— 活动期间<b>也只能购买一次</b>，成交后入口立即消失，
        //   本活动期不再重新登记 / 不再弹窗（口径与破冰对齐，取代原「活动期内可反复购买」）。
        //
        //   注意：两个分支都必须在 ClearSettlementGift 之前取截止时间与礼包 ID，
        //   因为 Clear 会把 _settlementGiftItem / _settlementGiftEndTime 一起清空。
        if (CurrentSettlementGift == SettlementGiftKind.BreakIce && IsBreakIcePackPurchase(shopDataItem))
        {
            // ★ 共用破冰登记槽位：登记的是去广告一天礼包（RemoveAdsDay）时走它自己的成交状态
            if (IsRemoveAdsDayGiftCurrent)
            {
                // IsBreakIcePackPurchase 对任意去广告商品（永久/周/一天）都返回 true，
                // 这里必须再核对「买的是不是去广告一天本身」：
                // 购买其它商品（含其它去广告商品、普通礼包）不隐藏去广告一天的结算页入口。
                if (shopDataItem.produceNameId == ProductRemoveAdsDaily)
                {
                    MarkRemoveAdsDayPurchased(GetSettlementGiftEndTime());
                    ClearSettlementGift("去广告一天礼包已购买，入口立即收起");
                }
                else
                {
                     Debug.Log($"[Shop]OnPackPurchased: 结算页登记去广告一天入口，但本次购买其它商品({shopDataItem.produceNameId}) → 保留入口");
                }
            }
            else
            {
                MarkBreakIcePurchased(GetSettlementGiftEndTime());
                ClearSettlementGift("破冰礼包已购买，入口立即收起");
            }
        }
        else if (CurrentSettlementGift == SettlementGiftKind.Repurchase && IsRepurchasePackPurchase(shopDataItem))
        {
            MarkRepurchasePurchased(GetSettlementGiftEndTime());
            ClearSettlementGift("复购礼包已购买，入口立即收起");
        }

        ShopLimitData limit = GetOrCreateLimitData(shopDataItem);

        limit.SetLastBuyTime(DateTime.Now);

        int a = GetPackTier(shopDataItem, GetCfg(shopDataItem.produceNameId));
        if (a > 0)
        {
            // ★ 付费倾向积分规则（策划文档）：
            //   与购买礼包【同档位】的礼包 +2；【档位 a+1】的礼包 +1；【档位 a+2】的礼包 +0.5。
            //   档位统一取 shop.csv 的「礼包档位」列（GetPackTier），低于 a 或高于 a+2 的档位都不加分。
            //   （bug32：原来写成 tier >= a+2，会把 a+3、a+4 也 +0.5，与需求不符）
            int sameTierCount = 0;
            int nextTierCount = 0;
            int aboveTierCount = 0;

            foreach (var cfg in _recommendConfigs)
            {
                ShopDataItem it = allShopItems.FirstOrDefault(x => x.produceNameId == cfg.Key);
                if (it == null) continue;

                ShopLimitData ld = GetOrCreateLimitData(it);
                int tier = GetPackTier(it, cfg.Value);

                if (tier == a)
                {
                    ld.payTendencyScore += 2f;
                    sameTierCount++;
                }
                else if (tier == a + 1)
                {
                    ld.payTendencyScore += 1f;
                    nextTierCount++;
                }
                else if (tier == a + 2)
                {
                    ld.payTendencyScore += 0.5f;
                    aboveTierCount++;
                }
            }

             Debug.Log($"[Shop]  付费倾向积分更新（基准档 a={a}）：同档位 +2 → {sameTierCount} 个，" +
                    $"a+1 +1 → {nextTierCount} 个，a+2 +0.5 → {aboveTierCount} 个");
        }

        limit.exploreScore += 3f;
         Debug.Log($"[Shop]  探价加分: {shopDataItem.produceNameId} +3, 当前={limit.exploreScore:F1}");
        if (a > 0)
        {
            int tierCount = GetTierBuyCount(a) + 1;
            SetTierBuyCount(a, tierCount);
             Debug.Log($"[Shop]  档位 a={a} 累计购买次数={tierCount}");
            if (tierCount % 3 == 0)
            {
                foreach (var cfg in _recommendConfigs)
                {
                    ShopDataItem it = allShopItems.FirstOrDefault(x => x.produceNameId == cfg.Key);
                    if (it == null) continue;

                    if (GetPackTier(it, cfg.Value) == a + 1)
                    {
                        ShopLimitData ld = GetOrCreateLimitData(it);
                        ld.exploreScore += 6f;
                         Debug.Log($"[Shop]    探价加分: 下一档 {it.produceNameId} +6");
                    }
                }
            }
        }

        // ★ 购买成功是强事件：豁免 30 秒节流，买了就直接清零，并清空该礼包的 F 冷却记录
        if (limit.conversionFailScore != 0f
            && TryBeginFailScoreChange(limit, "购买成功归零", ignoreCooldown: true))
        {
            float failBefore = limit.conversionFailScore;
            limit.conversionFailScore = 0f;
            ApplyFailScoreChanged(limit, failBefore, 0f, "购买成功归零",
                                  $"礼包={shopDataItem.produceNameId}", clearCooldown: true);
        }

        limit.buyCount++;

        // ★ 特惠礼包 A/B 在活动期内购买后，保留「本期结束时间」（限时标签 / 复购候选排除 / 冷却系数要用）。
        // ★ 需求（2026-12-06）：这两个礼包已改为**永久限购**，售罄靠 buyCount 累积（见 GetEffectiveLimited），
        //   不再依赖「本期结束时间」做重置判断；这里清不清 limitEndTime 都不会让它们复活。
        if (IsSpecialOfferPack(shopDataItem) && IsHolidayOrWeekend())
        {
            limit.isActivityPack = true;
            limit.SetLimitEndTime(GetCurrentHolidayEndTime());
        }
        else
        {
            limit.isActivityPack = false;
            limit.SetLimitEndTime(DateTime.MinValue);
        }

        // ★ bug52：买过礼包后积分/限购都变了，1 号位共享决策要作废（下个入口重新算，两边仍然一致）
        ResetSlot1Decision($"购买 {shopDataItem.produceNameId} 后");

        RecommendSlot? slot = GetSlotOfPack(shopDataItem);
        ShopRecommendConfig packCfg = GetCfg(shopDataItem.produceNameId);
        int featured = packCfg != null ? packCfg.featured : 0;

        if (slot.HasValue && featured > 0)
        {
            LockSlot(slot.Value, featured, shopDataItem);
             Debug.Log($"[Shop]  锁定推荐位: slot={slot.Value}, featured={featured}, 回显礼包={shopDataItem.produceNameId}");
        }
        else
        {
             Debug.Log($"[Shop]  无法定位 {shopDataItem.produceNameId} 所属 slot/featured，跳过锁定 (slot={(slot.HasValue ? slot.Value.ToString() : "null")}, featured={featured})");
        }

         Debug.Log($"[Shop]OnPackPurchased 结束: {shopDataItem.produceNameId}, payTendency={limit.payTendencyScore:F1}, explore={limit.exploreScore:F1}, fail={limit.conversionFailScore:F1}, buyCount={limit.buyCount}");

        // ★ 购买后打印权重快照：当前礼包 + 同档位所有礼包（此时各项积分都已更新）
        if (shopDataItem.type == 2 || shopDataItem.giftType > 0)
        {
            LogWeightSnapshotAfterPurchase(shopDataItem);
        }
    }

    // ======================= ★ 购买后权重快照日志 =======================

    /// <summary>
    /// 购买礼包后打印权重快照：**当前礼包** + **同档位（礼包档位 giftType）的所有礼包**。
    /// 数据取的是购买后的最新状态（付费倾向 / 探价 / 转化失败分 / 限购次数都已刷新）。
    /// </summary>
    private void LogWeightSnapshotAfterPurchase(ShopDataItem purchased)
    {
        if (purchased == null) return;

        ShopRecommendConfig purchasedCfg = GetCfg(purchased.produceNameId);
        int tier = GetPackTier(purchased, purchasedCfg);
        RecommendSlot? purchasedSlot = GetSlotOfPack(purchased);

        LogShop("========== 【购买后权重快照】 ==========");
         Debug.Log($"[Shop]刚购买的礼包：{purchased.produceNameId}" +
                $"（档位={tier}，推荐位={SlotNameCn(purchasedSlot)}，featured={(purchasedCfg != null ? purchasedCfg.featured : 0)}，价格={purchased.price:0.##}）");

        LogPackWeightLine("当前礼包", purchased, purchasedSlot);

         Debug.Log($"[Shop]---------- 同档位（档位={tier}）其它礼包 ----------");
        int sameTierCount = 0;
        foreach (var kv in _recommendConfigs)
        {
            ShopRecommendConfig cfg = kv.Value;
            if (cfg == null) continue;

            ShopDataItem other = allShopItems.FirstOrDefault(x => x != null && x.produceNameId == kv.Key);
            if (other == null) continue;
            if (other.produceNameId == purchased.produceNameId) continue;
            if (GetPackTier(other, cfg) != tier) continue;

            sameTierCount++;
            // 每个礼包按它自己所属推荐位计算（explore/fail 只对灯泡、动态商店生效）
            LogPackWeightLine("同档位", other, GetSlotOfPack(other) ?? purchasedSlot ?? RecommendSlot.DynamicStore);
        }

        if (sameTierCount == 0)
            LogShop("（没有其它同档位礼包）");

        LogShop("======================================");
    }

    /// <summary>打印单个礼包的权重明细（中文标注）。</summary>
    private void LogPackWeightLine(string label, ShopDataItem item, RecommendSlot? slot)
    {
        if (item == null) return;

        ShopRecommendConfig cfg = GetCfg(item.produceNameId);
        ShopLimitData limit = GetLimitData(item);
        int buyCount = limit != null ? limit.buyCount : 0;

        string basic = $"[{label}] {item.produceNameId}" +
                       $"（档位={GetPackTier(item, cfg)}，" +
                       $"推荐位={SlotNameCn(slot)}，" +
                       $"限购={(item.limited > 0 ? item.limited.ToString() : "不限")}，" +
                       $"已购={buyCount}）";

        if (cfg == null)
        {
             Debug.Log($"[Shop]{basic} → 无推荐配置（shop_recommend 里没有该礼包），不参与权重计算");
            return;
        }

        DecisionWeightInfo info = EvaluateDecisionWeight(item, cfg, slot ?? RecommendSlot.DynamicStore);
        if (!info.valid)
        {
             Debug.Log($"[Shop]{basic} → 不参与推荐：{info.skipReason}");
            return;
        }

         Debug.Log($"[Shop]{basic} → 基础权重={info.baseWeight:F1}，付费倾向={info.payTendency:F1}，" +
                $"探价={info.exploreScore:F1}，转化失败分={info.failScore:F1}({FailScoreCooldownText(GetLimitData(item))})，" +
                $"礼包分={info.packWeight:F2}(封顶{info.cap:F0})；" +
                $"节日周末={info.specialWeight:F1}，高峰={info.peakWeight:F1}，流失回归={info.returnWeight:F1}；" +
                $"冷却={info.cooldown:F2}，推送指数={info.pushIndex:F2} → 最终权重={info.decision:F2}");
    }

    /// <summary>推荐位中文名（日志用）。</summary>
    private static string SlotNameCn(RecommendSlot? slot)
    {
        if (!slot.HasValue) return "未归属";

        switch (slot.Value)
        {
            case RecommendSlot.Bulb: return "灯泡";
            case RecommendSlot.Rocket: return "火箭";
            case RecommendSlot.Clock: return "复活";
            case RecommendSlot.DynamicStore: return "动态商店";
            case RecommendSlot.FixedStore: return "固定商店";
            default: return slot.Value.ToString();
        }
    }

    private int GetTierBuyCount(int tier)
    {
        int c;
        return _tierBuyCount.TryGetValue(tier, out c) ? c : 0;
    }

    private void SetTierBuyCount(int tier, int count)
    {
        _tierBuyCount[tier] = count;
    }

    /// <summary>
    /// 购买未完成（取消 / 失败）统一入口。
    /// </summary>
    /// <param name="productId">商品 id</param>
    /// <param name="invokedSystemPay">是否真的拉起过系统收银台</param>
    /// <param name="reason">失败原因：平台错误码/错误信息，或客户端内部 reason；为空按「玩家取消」处理</param>
    public void OnPurchaseCanceled(string productId, bool invokedSystemPay = true, string reason = null)
    {
        bool userCancel = BuyFailScreen.LooksLikeUserCancel(reason);
         Debug.Log($"[Shop]OnPurchaseCanceled: productId={productId}, invokedSystemPay={invokedSystemPay}, userCancel={userCancel}, reason={reason}");
        ShopDataItem shopDataItem = GetProduct(productId);
        if (shopDataItem != null)
        {
            // ★ 需求·弹出礼包 1：「点击礼包（成功拉起系统支付但未完成购买）」才算一次调起。
            //   平台初始化失败 / 客户端内部错误（OnPurchaseFailed 传 invokedSystemPay=false）不计数，
            //   否则会把「压根没弹收银台」也算进调起次数，选包结果被污染。
            if (invokedSystemPay)
            {
                // ★ 只要真的拉起过收银台，本次曝光就算"已进入支付流程"，
                //   关闭道具弹窗时不再重复记「曝光未付费 +3」（避免同一次取消被 +5/+3 各记一遍）。
                payinvoked = true;

                RecordPayInvoke(productId);
                AddConversionFail(shopDataItem);
            }
            else
            {
                 Debug.Log($"[Shop]  未拉起系统支付（invokedSystemPay=false）→ 不计调起次数: {productId}");
            }
        }
        else
        {
             Debug.Log($"[Shop]  未找到商品: {productId}");
        }

        // ★ 弹窗文案按「玩家取消 / 其它失败」两态展示（取消：取消购买+继续；失败：购买失败+具体原因+关闭）
        BuyFailScreen.SetFailure(reason, userCancel);
        SystemManager.Instance.ShowPanel(PanelType.BuyFailScreen);
    }

    public void OnPurchaseFailed(string productId, string error)
    {
         Debug.Log($"[Shop]OnPurchaseFailed: productId={productId}, error={error}");
        OnPurchaseCanceled(productId, false, error);
    }

    public void RestorePurchases()
    {
        LogShop("RestorePurchases 调用");

        if (Game.self == null || Game.self.Shop == null)
        {
            LogShop("RestorePurchases: 商店未初始化，跳过");
            MessageSystem.Instance?.ShowTip("商店暂不可用，请稍后再试");
            return;
        }

        MessageSystem.Instance?.ShowLoadingAnimation();

        // 平台回调可能永远不来（安卓实现是空的），用超时兜底，别把 loading 卡死
        _restoreCallbackInvoked = false;
        StartCoroutine(CoRestoreTimeout(4f));

        Game.self.Shop.Restore((success, items) =>
        {
            _restoreCallbackInvoked = true;
            MessageSystem.Instance?.HideLoadingAnimation();

            int count = items != null ? items.Length : 0;
             Debug.Log($"[Shop]RestorePurchases 回调: success={success}, 恢复商品数={count}" +
                    (count > 0
                        ? $", 商品=[{string.Join(",", items.Select(x => x != null ? x.ProductId : "null"))}]"
                        : ""));

            if (count > 0)
            {
                MessageSystem.Instance?.ShowTip($"已恢复 {count} 笔内购");
                EventDispatcher.instance?.TriggerChangeGoldUI(0, true);
                RefreshLimitData();
            }
            else if (success)
            {
                MessageSystem.Instance?.ShowTip("没有可恢复的内购");
            }
            else
            {
                MessageSystem.Instance?.ShowTip("没有可恢复的内购");
            }
        });
    }

    /// <summary>恢复购买回调是否已经回来（超时兜底用）</summary>
    private bool _restoreCallbackInvoked;

    private IEnumerator CoRestoreTimeout(float seconds)
    {
        float waited = 0f;
        while (waited < seconds && !_restoreCallbackInvoked)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        if (_restoreCallbackInvoked) yield break;

         Debug.Log($"[Shop]RestorePurchases: {seconds}s 内没有平台回调，按「没有可恢复的内购」处理");
        MessageSystem.Instance?.HideLoadingAnimation();
        MessageSystem.Instance?.ShowTip("没有可恢复的内购");
    }

    /// <summary>
    /// 购买记录（本地 UserData.purchaseRecords，GiftTable 购买成功时写入，最新在前）。
    /// 返回可直接展示的字符串：购买时间 | 礼包名称 | 价格币种。
    /// </summary>
    public List<string> GetPurchaseRecords()
    {
        var result = new List<string>();
        var records = GetPurchaseRecordList();
        foreach (var r in records)
        {
            string name = string.IsNullOrEmpty(r.nameText) ? r.nameKey : r.nameText;
            if (string.IsNullOrEmpty(name)) name = r.produceNameId;
            result.Add($"{r.buyTime} | {name} | {r.price:0.##}{r.currency}");
        }
         Debug.Log($"[Shop]GetPurchaseRecords: 共 {result.Count} 条本地记录");
        return result;
    }

    /// <summary>原始购买记录列表（供购买记录弹窗/日志使用），无数据时返回空列表。</summary>
    public List<PurchaseRecord> GetPurchaseRecordList()
    {
        var records = GameDataManager.Instance?.UserData?.purchaseRecords;
        if (records == null || records.Count == 0)
            return new List<PurchaseRecord>();
        return records;
    }

    // ======================= 道具折扣机制 =======================

    /// <summary>
    /// 解析折扣参数：开关_折扣_灯泡每日次数_火箭每日次数_触发间隔(秒)
    /// 例：1_5_3_2_300 = 开 / 5 折 / 灯泡 3 次 / 火箭 2 次 / 间隔 300 秒。
    ///
    /// ★ 20261214 修复：第 2 段「折扣」原来整段被跳过（只读 0/2/3/4 段），
    ///   折扣力度实际一直吃代码默认 0.5，策划改表不生效。
    /// </summary>
    private void ParseDiscountConfig(string param)
    {
        string[] p = string.IsNullOrEmpty(param) ? null : param.Split('_');
        if (p == null || p.Length < 5) return;

        _discountConfig.enable = p[0] == "1";
        _discountConfig.bulbDailyLimit = GetInt(p[2]);
        _discountConfig.rocketDailyLimit = GetInt(p[3]);
        _discountConfig.triggerInterval = GetInt(p[4]);

        // 第 2 段「折扣」：X 折口径（1~10），5 → 0.5；
        // 兼容直接写系数（0.xx）的旧写法，其余非法值保持默认 0.5。
        int discount = GetInt(p[1]);
        if (discount >= 1 && discount <= 10)
            _discountConfig.priceRate = Mathf.Clamp(discount / 10f, 0.01f, 1f);
        else if (float.TryParse(p[1], System.Globalization.NumberStyles.Float,
                     System.Globalization.CultureInfo.InvariantCulture, out float rate)
                 && rate > 0f && rate <= 1f)
            _discountConfig.priceRate = rate;

        // 可选第 6 段：折扣价系数直接覆盖（保留旧口径，优先级最高）
        if (p.Length >= 6
            && float.TryParse(p[5], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float rateOverride))
        {
            _discountConfig.priceRate = Mathf.Clamp(rateOverride, 0.01f, 1f);
        }

         Debug.Log($"[折扣]配置解析：开关={_discountConfig.enable}, 折后系数={_discountConfig.priceRate}, 灯泡日限={_discountConfig.bulbDailyLimit}, 火箭日限={_discountConfig.rocketDailyLimit}, 触发间隔={_discountConfig.triggerInterval}s, 解锁关={_discountConfig.unlockLevel}");
    }

    /// <summary>
    /// 读本地参数表 cypz_propDiscount（gameinfo/LoclalGameConfig.csv）。
    /// 表里没配 / 包内缺失 → 用策划默认 "1_5_3_2_300" 兜底。
    /// </summary>
    private void LoadDiscountConfig()
    {
        string discountParam = LocalGameConfig.GetString(
            LocalGameConfig.KeyPropDiscount, LocalGameConfig.PropDiscountDefault);
        ParseDiscountConfig(discountParam);
    }

    /// <summary>
    /// 灯泡（提示灯）折扣判定。
    /// 需同时满足：关卡 ≥ 解锁关（默认 7）、答错已过 6 秒、剩余目标词 ≥ 1、持有=0、
    /// 今日次数未达上限、距上次触发已过 interval。
    /// 灯泡与火箭互斥：火箭折扣正亮着时不再出灯泡（同一时刻只允许一个道具处于折扣态）。
    /// </summary>
    public bool TryTriggerBulbDiscount(int levelId, int wrongAnswerSeconds, int remainTargetWords, int bulbCount)
    {
        if (!_discountConfig.enable)
        {
            LogDiscountReject(true, "disabled", "折扣开关关闭（cypz_propDiscount 第 1 段 ≠ 1）", true);
            return false;
        }
        if (AuditConfig.IsAuditOpen)
        {
            LogDiscountReject(true, "audit", "审核模式开启，屏蔽道具折扣", true);
            return false;
        }
        RefreshDailyCounters();
        if (levelId < _discountConfig.unlockLevel)
        {
            LogDiscountReject(true, $"stage_{levelId}", $"关卡 {levelId} < 解锁关 {_discountConfig.unlockLevel}", true);
            return false;
        }
        if (IsBulbDiscountShowing)
        {
            LogDiscountReject(true, "showing", "灯泡折扣已亮着，不重复触发", true);
            return false;   // ★ 已亮着：不重复触发（否则停 6s 就再扣一次当日次数、重置间隔）
        }
        if (wrongAnswerSeconds < 6 || remainTargetWords < 1)
        {
            LogDiscountReject(true, "base", $"答错后 {wrongAnswerSeconds}s（需≥6s）或剩余目标词 {remainTargetWords}（需≥1）不满足", false);
            return false;
        }
        if (bulbCount > 0)
        {
            LogDiscountReject(true, "owned", $"当前持有灯泡 {bulbCount} 个（需=0）", true);
            return false;
        }
        if (_bulbDiscountToday >= _discountConfig.bulbDailyLimit)
        {
            LogDiscountReject(true, "daily", $"今日触发次数 {_bulbDiscountToday}/{_discountConfig.bulbDailyLimit} 已达上限", true);
            return false;
        }
        double bulbSince = (DateTime.Now - _lastBulbDiscountTime).TotalSeconds;
        if (bulbSince < _discountConfig.triggerInterval)
        {
            LogDiscountReject(true, "interval", $"距上次触发 {bulbSince:0}s，未满间隔 {_discountConfig.triggerInterval}s（还差 {_discountConfig.triggerInterval - bulbSince:0}s）", false);
            return false;
        }
        if (IsRocketDiscountShowing)
        {
            LogDiscountReject(true, "rocket_showing", "火箭折扣已亮着（互斥，同一时间只允许一个折扣）", false);
            return false;
        }

        // ★ 20261214 修复：原来这里用 `_bulbDiscountConsumed` 直接 return false，
        //   而 consumed 只有跨天/重启才会清 —— 结果「当天用掉一次后就再也触发不了」，
        //   与「灯泡每日 3 次」直接冲突。次数约束只认每日上限，消费标记只作用于当次折扣态。
        _bulbDiscountToday++;
        _lastBulbDiscountTime = DateTime.Now;
        _bulbDiscountActive = true;      // 折扣生效中：道具弹窗按「折扣价 + 数量回到 1」处理
        _bulbDiscountConsumed = false;   // 新一次折扣，消费标记复位
        _rocketDiscountActive = false;   // 同一时间只允许一个道具折扣
        SaveDailyDiscountCounters();
        LogDiscountAppear(true, $"关卡={levelId}, 答错后={wrongAnswerSeconds}s, 剩余目标词={remainTargetWords}, 今日次数={_bulbDiscountToday}/{_discountConfig.bulbDailyLimit}, 折后系数={_discountConfig.priceRate}");
        return true;
    }

    /// <summary>
    /// 火箭（自动完成）折扣判定。
    /// 需同时满足：关卡 ≥ 解锁关（默认 7）、光标停在当前词已 3 秒、该词待填空格 ≥ 3、持有=0、
    /// 今日次数未达上限、距上次触发已过 interval。灯泡折扣亮着时不触发（互斥）。
    /// </summary>
    public bool TryTriggerRocketDiscount(int levelId, int cursorSeconds, int blankCount, int rocketCount)
    {
        if (!_discountConfig.enable)
        {
            LogDiscountReject(false, "disabled", "折扣开关关闭（cypz_propDiscount 第 1 段 ≠ 1）", true);
            return false;
        }
        if (AuditConfig.IsAuditOpen)
        {
            LogDiscountReject(false, "audit", "审核模式开启，屏蔽道具折扣", true);
            return false;
        }
        RefreshDailyCounters();
        if (levelId < _discountConfig.unlockLevel)
        {
            LogDiscountReject(false, $"stage_{levelId}", $"关卡 {levelId} < 解锁关 {_discountConfig.unlockLevel}", true);
            return false;
        }
        if (IsRocketDiscountShowing)
        {
            LogDiscountReject(false, "showing", "火箭折扣已亮着，不重复触发", true);
            return false;  // ★ 已亮着：不重复触发（否则停 3s 就再扣一次当日次数、重置间隔）
        }
        if (cursorSeconds < 3 || blankCount < 3)
        {
            LogDiscountReject(false, "base", $"光标停留 {cursorSeconds}s（需≥3s）或待填空格 {blankCount}（需≥3）不满足", false);
            return false;
        }
        if (rocketCount > 0)
        {
            LogDiscountReject(false, "owned", $"当前持有火箭 {rocketCount} 个（需=0）", true);
            return false;
        }
        if (_rocketDiscountToday >= _discountConfig.rocketDailyLimit)
        {
            LogDiscountReject(false, "daily", $"今日触发次数 {_rocketDiscountToday}/{_discountConfig.rocketDailyLimit} 已达上限", true);
            return false;
        }
        double rocketSince = (DateTime.Now - _lastRocketDiscountTime).TotalSeconds;
        if (rocketSince < _discountConfig.triggerInterval)
        {
            LogDiscountReject(false, "interval", $"距上次触发 {rocketSince:0}s，未满间隔 {_discountConfig.triggerInterval}s（还差 {_discountConfig.triggerInterval - rocketSince:0}s）", false);
            return false;
        }
        if (IsBulbDiscountShowing)
        {
            LogDiscountReject(false, "bulb_showing", "灯泡折扣亮着（互斥，同时满足时优先灯泡）", false);
            return false;   // 互斥：灯泡折扣亮着时不出火箭（灯泡优先）
        }

        _rocketDiscountToday++;
        _lastRocketDiscountTime = DateTime.Now;
        _rocketDiscountActive = true;    // 折扣生效中：道具弹窗按「折扣价 + 数量回到 1」处理
        _rocketDiscountConsumed = false; // 新一次折扣，消费标记复位
        _bulbDiscountActive = false;     // 同一时间只允许一个道具折扣
        SaveDailyDiscountCounters();
        LogDiscountAppear(false, $"关卡={levelId}, 光标停留={cursorSeconds}s, 待填空格={blankCount}, 今日次数={_rocketDiscountToday}/{_discountConfig.rocketDailyLimit}, 折后系数={_discountConfig.priceRate}");
        return true;
    }

    // ======================= 道具折扣日志（tag=[折扣]） =======================
    // 同一条原因 5 秒内不重复打印：判定由 Update 每 0.2s 驱动，不去重会刷屏。
    private const float DiscountLogRepeatSeconds = 5f;
    private string _discountLogLastKeyBulb = string.Empty;
    private string _discountLogLastKeyRocket = string.Empty;
    private float _discountLogLastTimeBulb = -999f;
    private float _discountLogLastTimeRocket = -999f;

    private void LogDiscountReject(bool isBulb, string reasonKey, string reason, bool levelOnce)
    {
        // levelOnce：整关状态类原因（开关/审核/关卡不足），状态不变就不重复刷
        float now = Time.unscaledTime;
        string lastKey = isBulb ? _discountLogLastKeyBulb : _discountLogLastKeyRocket;
        float lastTime = isBulb ? _discountLogLastTimeBulb : _discountLogLastTimeRocket;
        if (reasonKey == lastKey && (levelOnce || now - lastTime < DiscountLogRepeatSeconds)) return;
        if (isBulb)
        {
            _discountLogLastKeyBulb = reasonKey;
            _discountLogLastTimeBulb = now;
        }
        else
        {
            _discountLogLastKeyRocket = reasonKey;
            _discountLogLastTimeRocket = now;
        }
        Debug.Log($"[折扣]{(isBulb ? "灯泡" : "火箭")}折扣未出现：{reason}");
    }

    private void LogDiscountAppear(bool isBulb, string detail)
    {
        if (isBulb)
        {
            _discountLogLastKeyBulb = string.Empty;
            _discountLogLastTimeBulb = -999f;
        }
        else
        {
            _discountLogLastKeyRocket = string.Empty;
            _discountLogLastTimeRocket = -999f;
        }
        Debug.Log($"[折扣]{(isBulb ? "灯泡" : "火箭")}折扣出现：{detail}");
    }

    /// <summary>灯泡折扣是否正亮着（局内按钮角标用）。</summary>
    public bool IsBulbDiscountShowing => _bulbDiscountActive && _discountConfig.enable && !AuditConfig.IsAuditOpen;

    /// <summary>火箭折扣是否正亮着（局内按钮角标用）。</summary>
    public bool IsRocketDiscountShowing => _rocketDiscountActive && _discountConfig.enable && !AuditConfig.IsAuditOpen;

    /// <summary>当前折扣力度（0.01~1 的系数，UI 可换算成「X 折」文案）。</summary>
    public float ToolDiscountRate => _discountConfig.priceRate;

    /// <summary>道具弹窗用：说明该道具当前为何没有折扣生效（无折扣时输出 [折扣] 日志用）。</summary>
    public string GetToolDiscountInactiveReason(LimitRewordType type)
    {
        if (!_discountConfig.enable) return "折扣开关关闭（cypz_propDiscount 第 1 段 ≠ 1）";
        if (AuditConfig.IsAuditOpen) return "审核模式开启，屏蔽道具折扣";
        if (type != LimitRewordType.Tipstool && type != LimitRewordType.AutoComplete)
            return "该道具不参与折扣（仅灯泡/火箭）";

        bool active = type == LimitRewordType.Tipstool ? _bulbDiscountActive : _rocketDiscountActive;
        bool consumed = type == LimitRewordType.Tipstool ? _bulbDiscountConsumed : _rocketDiscountConsumed;
        if (consumed) return "折扣已使用过（角标已消失，价格恢复原价）";
        if (!active) return "当前没有已触发的折扣（未触发 / 换关已清理 / 跨天重置）";
        return "未知原因";
    }

    /// <summary>
    /// 该道具当前是否处于折扣生效态（道具弹窗打开时调用）。
    /// 生效时：购买数量强制回到 1、折扣角标亮起、首件按折后价、加购部分按原价。
    /// </summary>
    public bool IsToolDiscountActive(LimitRewordType type)
    {
        if (!_discountConfig.enable || AuditConfig.IsAuditOpen) return false;

        switch (type)
        {
            case LimitRewordType.Tipstool:
                return _bulbDiscountActive && !_bulbDiscountConsumed;
            case LimitRewordType.AutoComplete:
                return _rocketDiscountActive && !_rocketDiscountConsumed;
            default:
                return false;
        }
    }

    /// <summary>
    /// 折扣生效时的首件单价（原价 → 折后价）。系数见 ShopDiscountConfig.priceRate。
    /// </summary>
    public int GetToolDiscountPrice(int originPrice)
    {
        if (originPrice <= 0) return originPrice;
        int price = Mathf.RoundToInt(originPrice * Mathf.Clamp(_discountConfig.priceRate, 0.01f, 1f));
        return Mathf.Clamp(price, 1, originPrice);
    }

    /// <summary>
    /// 折扣被消费（玩家按折后价买走）→ 立即熄灭角标、回到原价。
    /// 只清当前折扣态，不动当日次数（次数在触发时已计）。
    /// </summary>
    public void OnDiscountUsed(bool isBulb)
    {
        if (isBulb) { _bulbDiscountConsumed = true; _bulbDiscountActive = false; }
        else { _rocketDiscountConsumed = true; _rocketDiscountActive = false; }
        ResetDiscountLogState();
        Debug.Log($"[折扣]{(isBulb ? "灯泡" : "火箭")}折扣已使用（isBulb={isBulb}）：角标消失，价格恢复原价");
    }

    /// <summary>
    /// 换关 / 重开一局时调用：清掉未消费的折扣态（避免上一关的折扣价带到下一关）。
    /// 当日已用次数保留。
    /// </summary>
    public void OnLevelSessionEnd()
    {
        if (_bulbDiscountActive || _rocketDiscountActive)
        {
            Debug.Log($"[折扣]换关清理未消费折扣：灯泡亮着={_bulbDiscountActive}, 火箭亮着={_rocketDiscountActive}");
            ResetDiscountLogState();
        }
        _bulbDiscountActive = false;
        _rocketDiscountActive = false;
    }

    /// <summary>调试 / 验收用：直接点亮某个道具折扣（不受触发条件约束）。</summary>
    public void DebugForceDiscount(bool isBulb)
    {
        if (isBulb) { _bulbDiscountActive = true; _rocketDiscountActive = false; }
        else { _rocketDiscountActive = true; _bulbDiscountActive = false; }
        ResetDiscountLogState();
        LogDiscountAppear(isBulb, $"调试强制点亮，折后系数={_discountConfig.priceRate}");
    }

    private void ResetDiscountLogState()
    {
        _discountLogLastKeyBulb = string.Empty;
        _discountLogLastKeyRocket = string.Empty;
        _discountLogLastTimeBulb = -999f;
        _discountLogLastTimeRocket = -999f;
    }

    // 每日次数持久化：改用 PlayerPrefs，保证「当天杀进程重进」次数不被重置
    private const string PrefDiscountDate = "propDiscountDate";
    private const string PrefDiscountBulb = "propDiscountBulb";
    private const string PrefDiscountRocket = "propDiscountRocket";
    /// <summary>上次触发时间（DateTime.Ticks）：落盘后杀进程重进仍受「触发间隔」约束。</summary>
    private const string PrefLastBulbTicks = "propDiscountLastBulbTicks";
    private const string PrefLastRocketTicks = "propDiscountLastRocketTicks";

    /// <summary>
    /// 刷新当日次数：跨天（含首次启动）清次数 + 折扣态 + 消费标记；
    /// 同一天则从 PlayerPrefs 续上已用次数。
    /// ★ 20261214 修复：原来跨天只清次数，不清 `_xDiscountConsumed`，
    ///   导致「用掉一次折扣后，第二天仍然触发不了」。
    /// </summary>
    private void RefreshDailyCounters()
    {
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        string savedDate = PlayerPrefs.GetString(PrefDiscountDate, string.Empty);

        if (savedDate == today)
        {
            _discountDate = today;
            _bulbDiscountToday = PlayerPrefs.GetInt(PrefDiscountBulb, _bulbDiscountToday);
            _rocketDiscountToday = PlayerPrefs.GetInt(PrefDiscountRocket, _rocketDiscountToday);

            // ★ 触发间隔也要续上：原来只存内存，重启后 _lastXxxDiscountTime = default
            //   → (Now - default) 巨大 → 间隔判定永真，300 秒间隔被重启绕过。
            if (long.TryParse(PlayerPrefs.GetString(PrefLastBulbTicks, string.Empty), out long bulbTicks) && bulbTicks > 0)
                _lastBulbDiscountTime = new DateTime(bulbTicks);
            if (long.TryParse(PlayerPrefs.GetString(PrefLastRocketTicks, string.Empty), out long rocketTicks) && rocketTicks > 0)
                _lastRocketDiscountTime = new DateTime(rocketTicks);
            return;
        }

        _discountDate = today;
        _bulbDiscountToday = 0;
        _rocketDiscountToday = 0;
        _bulbDiscountActive = false;
        _rocketDiscountActive = false;
        _bulbDiscountConsumed = false;
        _rocketDiscountConsumed = false;
        _lastBulbDiscountTime = default;
        _lastRocketDiscountTime = default;
        SaveDailyDiscountCounters();
        ResetDiscountLogState();
        Debug.Log($"[折扣]跨天重置：日期={today}，灯泡/火箭次数与触发间隔清零，折扣角标状态复位");
    }

    private void SaveDailyDiscountCounters()
    {
        PlayerPrefs.SetString(PrefDiscountDate, _discountDate);
        PlayerPrefs.SetInt(PrefDiscountBulb, _bulbDiscountToday);
        PlayerPrefs.SetInt(PrefDiscountRocket, _rocketDiscountToday);
        PlayerPrefs.SetString(PrefLastBulbTicks, _lastBulbDiscountTime.Ticks.ToString());
        PlayerPrefs.SetString(PrefLastRocketTicks, _lastRocketDiscountTime.Ticks.ToString());
        PlayerPrefs.Save();
    }

    // ======================= 激励视频赠礼 / 插屏赠礼 =======================
    // ★ 2026-12-14：实现统一收敛到 AdRuleManager（计数持久化 + AdsAwardScreen 领取交互），
    //   这里保留同名入口仅供旧调用点/其他分支复用，逻辑不再各自维护一份。

    /// <summary>灯泡道具激励视频听完（灯泡已生效）→ 交给广告规则管理器弹赠礼</summary>
    public void OnBulbRewardVideoFinished()
    {
        if (AdRuleManager.Instance != null)
            AdRuleManager.Instance.NotifyBulbRewardVideoFinished();
    }

    /// <summary>插屏关闭 → 交给广告规则管理器按「首个插屏 / 填字 30 关后每日 5 次」判定赠礼</summary>
    /// <param name="currentLevel">本次插屏对应的填字已通关卡数</param>
    public void OnInterstitialClosed(int currentLevel)
    {
        if (AdRuleManager.Instance != null)
            AdRuleManager.Instance.TryShowInterstitialGift(currentLevel);
    }

    // ======================= 礼包主动弹出策略 =======================

    public async void ShowLimitAdsPanel()
    {
        LogShop("[ShopManager] ShowLimitAdsPanel 原主动弹出逻辑已删除，请接入破冰/复购策略");
        await Task.Delay(1);
    }

    // ======================= 工具方法 =======================

    private static string Localize(string key)
    {
        return key;
    }

    public void UpdateAdsBtnUIEvent(string gettime, bool updateui)
    {
        UpdateAdsBtnUI?.Invoke(gettime, updateui);
    }

    private List<ShopDataItem> GetLimitAdsGifts()
    {
        return shopItems.FindAll(item => !string.IsNullOrEmpty(item.limitedTime));
    }

    private void BuyRemoveAdsEvent(int type)
    {
         Debug.Log($"[Shop]BuyRemoveAdsEvent: type={type}");
        OnRemoveAdsApplied(type);

        if (type == (int)LimitRewordType.RemoveAds)
        {
            ShopManager.shopManager.UpdateAdsBtnUIEvent(null, true);
        }
        else if (type == (int)LimitRewordType.RemoveDayAds)
        {
            ShopManager.shopManager.UpdateAdsBtnUIEvent(GameTime.Now.ToString(), true);
        }
    }

    protected virtual void OnRemoveAdsApplied(int adstype)
    {
         Debug.Log($"[Shop]OnRemoveAdsApplied: adstype={adstype} (TODO 广告系统)");
    }

    // ======================= 静态打开入口 =======================

    public void OpenFixedStore()
    {
        shopMode = ShopMode.FixedStore;
        // Debug.Log($"[Shop]OpenFixedStore: 打开固定商店");
        SystemManager.Instance.ShowPanel(PanelType.ShopScreen);
    }

    public void OpenDynamicStore()
    {
        shopMode = ShopMode.DynamicStore;
        // Debug.Log($"[Shop]OpenDynamicStore: 打开动态商店");
        SystemManager.Instance.ShowPanel(PanelType.ShopScreen);
    }
}