using System.Collections.Generic;
using Middleware;
using Newtonsoft.Json;

public partial class AnalyticMgr
{
    /// <summary>
    /// 购买商品
    /// </summary>
    /// <param name="transactionId">交易ID</param>
    /// <param name="currency">货币类型</param>
    /// <param name="value">金额</param>
    /// <param name="items">商品列表</param>
    public class Item
    {
        public string item_id;//如SKU_12345
        public string item_name;//如Stan或FriendsTee
        public int quantity;//如3
    }
    
     public static void PurchaseStart(string transactionId)
    {
        var properties = new Dictionary<string, object>
        {
            {"pay_reason", transactionId}
        }; 

        Game.self.Analytics.LogEvent("order_start", properties, Define.DataTarget.Think);
    }
    
    /// <summary>
    /// 购买成功
    /// </summary>
    /// <param name="product"></param>
    /// <param name="firstPay"></param>
    /// <param name="items"></param>
    public static void PurchaseFinished(ProductItem product,bool firstPay,List<Item> items=null)
    {
        // 1. 获取商品信息
        string transactionid = product.order_id;
        //string itemId = product.definition.id;
        string itemName = product.ItemName;
        float price = product.LocalizedPrice;
        string paytype = product.IsoCurrencyCode;
        string paymethod = "";
#if UNITY_OPENHARMONY
        paymethod = "huaweiOpenHarmony";
#elif UNITY_HUAWEI
        paymethod = "huaweiAndroid";
#endif
        
        var itemJson = JsonConvert.SerializeObject(items);
        var properties = new Dictionary<string, object>
        {
            {"order_id", transactionid},
            {"pay_type", paytype},
            {"pay_amount",price},
            {"pay_reason",itemName},
            {"is_first_pay", firstPay},
            {"pay_method",paymethod},
            // 规范 #事件数据 order_finish.pay_tianzi_levelID：填字关卡进度（数值）
            {"pay_tianzi_levelID", GameDataManager.Instance != null ? GameDataManager.Instance.UserData.CurrentChessStage : 0},
        }; 
        
        Game.self.Analytics.LogEvent("order_finish", properties, Define.DataTarget.Think);
    }
    
    public static void PurchaseFailed(string transactionId,string reason)
    {
        var properties = new Dictionary<string, object>
        {
            {"pay_reason", transactionId},
            {"failed_reason", reason},
        }; 

        Game.self.Analytics.LogEvent("order_failed", properties, Define.DataTarget.Think);
    }
    
    /// <summary>
    /// 插屏广告开始
    /// </summary>
    public static void InsetAdStart(string adName)
    {
        var properties = new Dictionary<string, object>
        {
            {"adName",adName},
        }; 
        Game.self.Analytics.LogEvent("insertAd_start", properties, Define.DataTarget.Think);
    }
    
    /// <summary>
    /// 插屏广告失败
    /// </summary>
    public static void InsetAdFail(string adName)
    {
        var properties = new Dictionary<string, object>
        {
            {"adName",adName},
        }; 

        Game.self.Analytics.LogEvent("insertAd_fail", properties, Define.DataTarget.Think);
    }
    
    /// <summary>
    /// 插屏广告成功
    /// </summary>
    public static void InsetAdSuccess(string adName)
    {
        var properties = new Dictionary<string, object>
        {
            {"adName",adName},
        }; 

        Game.self.Analytics.LogEvent("insertAd_success", properties, Define.DataTarget.Think);
    }
    
    // ================== 激励视频埋点（2026-12-18 接 ThinkingData） ==================
    // 广告位上下文：由 RewardAdEngine 在播放前 / 失败回调前写入，videoAd_start/success/fail 自动带上
    // slot / tier / ad_uid / click_id；videoAd_click 不带（业务点点击时本方法先于引擎调用，上下文还是上一次的）。
    private static string _adSlot = "";
    private static string _adTier = "";
    private static string _adUid = "";
    private static int _adClickId = 0;
    private static string _adFailReason = "";

    public static void SetAdCtx(string slot, string tier, string adUid, int clickId, string failReason)
    {
        _adSlot = slot ?? "";
        _adTier = tier ?? "";
        _adUid = adUid ?? "";
        _adClickId = clickId;
        _adFailReason = failReason ?? "";
    }

    public static void SetAdFailReason(string failReason)
    {
        if (string.IsNullOrEmpty(_adFailReason)) _adFailReason = failReason ?? "";
    }

    /// <summary>ad_* 引擎事件统一入口：写 ThinkingData（Think 目标）；Debug.Log 由引擎侧打印。</summary>
    public static void AdTrack(string evt, Dictionary<string, object> properties)
    {
        var g = Game.self;
        if (g == null || g.Analytics == null) return;
        g.Analytics.LogEvent(evt, properties, Define.DataTarget.Think);
    }

    private static Dictionary<string, object> BuildVideoProps(string adName, bool withCtx)
    {
        var properties = new Dictionary<string, object> { { "adName", adName } };
        if (withCtx)
        {
            if (!string.IsNullOrEmpty(_adSlot)) properties["slot"] = _adSlot;
            if (!string.IsNullOrEmpty(_adTier)) properties["tier"] = _adTier;
            if (!string.IsNullOrEmpty(_adUid)) properties["ad_uid"] = _adUid;
            if (_adClickId > 0) properties["click_id"] = _adClickId;
        }
        return properties;
    }

    /// <summary>
    /// 视频广告开始
    /// </summary>
    public static void VideoStart(string adName)
    {
        var properties = BuildVideoProps(adName, true);
        Game.self.Analytics.LogEvent("videoAd_start", properties, Define.DataTarget.Think);
    }
    
    /// <summary>
    /// 视频广告失败
    /// </summary>
    public static void VideoAdFail(string adName)
    {
        var properties = BuildVideoProps(adName, true);
        if (!string.IsNullOrEmpty(_adFailReason)) properties["fail_reason"] = _adFailReason;
        Game.self.Analytics.LogEvent("videoAd_fail", properties, Define.DataTarget.Think);
    }
    
    /// <summary>
    /// 视频广告成功
    /// </summary>
    public static void VideoAdSuccess(string adName)
    {
        var properties = BuildVideoProps(adName, true);
        Game.self.Analytics.LogEvent("videoAd_success", properties, Define.DataTarget.Think);
    }
    
    /// <summary>
    /// 视频广告点击
    /// </summary>
    public static void VideoAdClick(string adName)
    {
        var properties = BuildVideoProps(adName, false);
        Game.self.Analytics.LogEvent("videoAd_click", properties, Define.DataTarget.Think);
    }
    
    /// <summary>
    /// 视频按钮展示
    /// </summary>
    public static void VideoAdShow(string adName)
    {
        var properties = new Dictionary<string, object>
        {
            {"adName",adName},
        }; 
        Game.self.Analytics.LogEvent("videoAd_show", properties, Define.DataTarget.Think);
    }
}