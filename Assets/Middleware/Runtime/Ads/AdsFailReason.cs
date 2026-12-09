using UnityEngine;

namespace Middleware
{
    /// <summary>
    /// 广告失败原因记录（轻量静态旁路，供业务层打日志 / 埋点使用）。
    ///
    /// ★ 为什么不用改 IAds 回调签名：ShowInterstitial 的回调只有 bool，
    ///   而失败原因分散在「加载失败 noFill / 展示超时 / 底层 fail 状态 / 信号异常」等多个出口，
    ///   逐个改签名会牵动 4 个平台实现和全部调用点。这里用静态字段旁路记录：
    ///   广告层在每个失败出口 Set 一次，业务层在回调里直接读。
    ///   Unity 主线程同步回调，Set 与读取在同一条同步调用链上，不存在跨线程竞争。
    /// </summary>
    public static class AdsFailReason
    {
        private static string _interstitial = "";

        /// <summary>最近一次插屏失败原因（成功时会被清空）。</summary>
        public static string Interstitial
        {
            get { return _interstitial; }
        }

        public static void SetInterstitial(string reason)
        {
            _interstitial = string.IsNullOrEmpty(reason) ? "未标注原因" : reason;
            Debug.LogWarning("[AD] 插屏失败原因：" + _interstitial);
        }

        public static void ClearInterstitial()
        {
            _interstitial = "";
        }

        /// <summary>取插屏失败原因，空串时给一个兜底文案（避免日志出现"失败原因："空尾巴）。</summary>
        public static string GetInterstitialOrFallback(string fallback = "未知（广告层未回传原因）")
        {
            return string.IsNullOrEmpty(_interstitial) ? fallback : _interstitial;
        }
    }
}
