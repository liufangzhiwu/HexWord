#if UNITY_OPENHARMONY
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using OpenHarmonyKits.Param;

namespace Middleware
{
    /// <summary>激励视频点位（TipTool = 提示灯三层；B1 = 其余激励单层）。后续扩点位 = 在 AdEngine 构造函数加一条 SlotConfig。</summary>
    public enum RewardSlotId
    {
        TipTool = 0,
        B1 = 1,
    }

    internal enum RewardTaskPurpose
    {
        Refill = 0,
        Renew = 1,
        Probe = 2,
        Front = 3,
    }

    public enum RewardFailClass
    {
        None = 0,
        NoFill = 1,
        Network = 2,
        Conflict = 3,
        Unplayable = 4,
        ConfigError = 5,
    }

    /// <summary>一次加载回包的统一结构（由 Ads_harmony 的桥接回调解析后传入）。</summary>
    public class RewardLoadResult
    {
        public bool Success;
        public Advertisement Ad;
        public string Code = "";
        public string Message = "";
    }

    /// <summary>
    /// 奖励视频逻辑需要的宿主能力（由 Ads_harmony 实现：发请求、播广告、loading 显隐、OAID、SDK 就绪判定）。
    /// 把 I/O 剥出来后，引擎本身只做状态机与计时。
    /// </summary>
    public interface IRewardAdHost
    {
        bool IsPlaying { get; }
        bool IsSdkReady { get; }
        string GetOaid();
        bool SendRewardLoad(int reqTag, string adId);
        void ShowLoading();
        void HideLoading();
        void PlayRewardAd(Advertisement ad, RewardSlotId slot, Define.AdKey key, Action<bool> callback);
    }

    /// <summary>
    /// 鸿蒙激励视频调度器：按「点位 × 层级」维护缓存、冷却、暂停、补缓存序列、换新、定向探测、前台瀑布。
    /// 规则口径见《鸿蒙激励视频预加载与瀑布流_实现方案_20261217.md》。
    /// 所有时间都是秒（unscaled 单调时钟），有效期按「加载成功回调时刻」起算。
    /// </summary>
    public sealed class RewardAdEngine
    {
        // ================== 配置 ==================
        private sealed class SlotConfig
        {
            public RewardSlotId id;
            public string name;
            public string[] adIds;      // 索引即层级：0=A1, 1=A2, 2=A3（B1 只有 0）
            public int capacity;
            public bool tiered;
            public bool enableProbe;
            public bool enableRenew;
            public int[] refillPlan;    // 补缓存序列（层级索引），A1×1 A2×2 A3×2
        }

        private sealed class CachedAd
        {
            public Advertisement ad;
            public string adId;
            public int tier;
            public double loadedAt;
            public int probeFailStreak;

            public double Age(double now)
            {
                return now - loadedAt;
            }
        }

        private sealed class LayerState
        {
            public double cooldownUntil = double.NegativeInfinity;
            public double disabledUntil = double.NegativeInfinity;
            public int configFailCount;
            public bool permanentlyDisabled;
            public double lastFailAt = double.NegativeInfinity;
        }

        private sealed class RefillRun
        {
            public int roundId;
            public int[] plan;
            public int planIdx;
            public int pendingTier = -1;
            public int conflictCount;
            public double retryAt = double.NegativeInfinity;
            public double startedAt;
            public double deadline;
            public int activeReqTag;
            public bool hadSuccess;
            public bool addedOne;
            public bool skipTerminalFailure;
        }

        private sealed class RenewRun
        {
            public int tierIdx;
            public int pendingTier = -1;
            public int conflictCount;
            public double retryAt = double.NegativeInfinity;
            public double startedAt;
            public double deadline;
            public int activeReqTag;
        }

        private sealed class ProbeRun
        {
            public int step;            // 0 = 探 A1；1 = 顺带探 A2
            public int activeReqTag;
            public double startedAt;
            public int targetTier;
        }

        private sealed class FrontRun
        {
            public RewardSlotId slot;
            public Define.AdKey key;
            public Action<bool> callback;
            public double startedAt;
            public double total;
            public int[] tiers;
            public double[] offsets;    // 每层窗口结束的绝对偏移（相对 startedAt），长度 = tiers.Length
            public int idx;
            public int activeReqTag;
            public int curTier = -1;
            public double tierDeadline;
            public double tierWindow;
            public int clickId;
            public bool finished;
        }

        private sealed class InFlight
        {
            public int reqTag;
            public RewardSlotId slot;
            public int tier;
            public string adId;
            public RewardTaskPurpose purpose;
            public double sentAt;
            public bool abandoned;
            public bool orphan;
        }

        private sealed class SlotState
        {
            public SlotConfig cfg;
            public readonly List<CachedAd> cache = new List<CachedAd>();
            public LayerState[] layers;

            public double pausedUntil = double.NegativeInfinity;   // 点位暂停（缓存仍为空 / 本轮无新增）
            public double backoffUntil = double.NegativeInfinity;  // 网络差 30 秒（不升档）
            public int failStreak;
            public double lastStreakFailAt = double.NegativeInfinity;

            public double renewRetryAt = double.NegativeInfinity;
            public double nextProbeAt = double.NegativeInfinity;
            public int roundSeq;
            public double lastFrontClickAt = double.NegativeInfinity;

            public RefillRun refill;
            public RenewRun renewal;
            public ProbeRun probe;
            public FrontRun front;
        }

        // ================== 字段 ==================
        private readonly IRewardAdHost _host;
        private readonly SlotState[] _slots;
        private readonly Dictionary<int, InFlight> _inflight = new Dictionary<int, InFlight>();
        private readonly Dictionary<string, SlotState> _slotByAdId = new Dictionary<string, SlotState>();

        private int _nextReqTag = 1;
        private int _nextClickId = 1;
        private double _now;
        private bool _entered;

        public double Now { get { return _now; } }

        // ================== 构造 ==================
        public RewardAdEngine(IRewardAdHost host)
        {
            _host = host;
            _slots = new SlotState[2];
            _slots[(int)RewardSlotId.TipTool] = BuildSlot(
                RewardSlotId.TipTool, "TipTool",
                new[] { AdTuning.TipA1AdId, AdTuning.TipA2AdId, AdTuning.TipA3AdId },
                AdTuning.TipToolCapacity, true, true, AdTuning.EnableProbe,
                new[] { 0, 1, 1, 2, 2 });
            _slots[(int)RewardSlotId.B1] = BuildSlot(
                RewardSlotId.B1, "B1",
                new[] { AdTuning.B1AdId },
                AdTuning.B1Capacity, false, AdTuning.B1EnableRenew, false,
                new[] { 0 });

            foreach (var s in _slots)
            {
                for (int i = 0; i < s.cfg.adIds.Length; i++)
                    _slotByAdId[s.cfg.adIds[i]] = s;
            }
        }

        private static SlotState BuildSlot(RewardSlotId id, string name, string[] adIds, int capacity,
            bool tiered, bool enableRenew, bool enableProbe, int[] refillPlan)
        {
            var s = new SlotState
            {
                cfg = new SlotConfig
                {
                    id = id,
                    name = name,
                    adIds = adIds,
                    capacity = capacity,
                    tiered = tiered,
                    enableRenew = enableRenew,
                    enableProbe = enableProbe,
                    refillPlan = refillPlan,
                },
                layers = new LayerState[adIds.Length],
            };
            for (int i = 0; i < adIds.Length; i++) s.layers[i] = new LayerState();
            return s;
        }

        private SlotState GetSlot(RewardSlotId id)
        {
            return _slots[(int)id];
        }

        /// <summary>层级展示名：分层点位输出 A1/A2/A3；单层点位（B1）输出 B1，不再误报成 A1（2026-12-18 修）。</summary>
        private static string TierName(SlotState s, int tier)
        {
            if (tier < 0) return "-";
            if (!s.cfg.tiered) return "B1";
            return tier == 0 ? "A1" : (tier == 1 ? "A2" : "A3");
        }

        // ================== 埋点（2026-12-18 接 ThinkingData：Debug.Log + AnalyticMgr.AdTrack） ==================
        // 约定：kv 为 k1,v1,k2,v2... 偶数个；值必须按真实类型传（int/double/bool/string），null 直接不传；
        // 枚举统一小写短名；时间单位秒（*_ms 字段除外）。埋点字典见《ad埋点字典_v1_20261218.md》。
        private static void Track(string evt, params object[] kv)
        {
            if (!AdTuning.EnableAdTrack) return;
            var props = new Dictionary<string, object>(kv.Length / 2);
            var sb = new System.Text.StringBuilder();
            sb.Append("[AD][TRACK] ").Append(evt);
            for (int i = 0; i + 1 < kv.Length; i += 2)
            {
                string k = (string)kv[i];
                object v = kv[i + 1];
                if (v == null) continue;
                props[k] = v;
                sb.Append(' ').Append(k).Append('=').Append(v);
            }
            Debug.Log(sb.ToString());
            AnalyticMgr.AdTrack(evt, props);
        }

        /// <summary>耗时/年龄/秒数统一保留 3 位小数（按 double 上报，便于 TD 求和/平均/分位数）。</summary>
        private static double R(double v)
        {
            return Math.Round(v, 3);
        }

        private static double Ms(double seconds)
        {
            return Math.Round(seconds * 1000.0, 0);
        }

        private static string PurposeName(RewardTaskPurpose p)
        {
            switch (p)
            {
                case RewardTaskPurpose.Refill: return "refill";
                case RewardTaskPurpose.Renew: return "renew";
                case RewardTaskPurpose.Probe: return "probe";
                case RewardTaskPurpose.Front: return "front";
                default: return "unknown";
            }
        }

        /// <summary>统一口径：可播缓存条数（年龄 &lt; 53.5 分钟）。53.5–58.5 占位但不计入（2026-12-18 选项 C）。</summary>
        private static int UsableCount(SlotState s, double now)
        {
            int n = 0;
            for (int i = 0; i < s.cache.Count; i++)
                if (s.cache[i].Age(now) < AdTuning.UsableMaxAgeSeconds) n++;
            return n;
        }

        private static bool CanAddCache(SlotState s, double now)
        {
            return UsableCount(s, now) < s.cfg.capacity;
        }

        private static string F(double v)
        {
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }

        // ================== 生命周期 ==================
        public void EnterGameScene()
        {
            _entered = true;
            Debug.Log("[AD][Engine] 进入游戏场景，激励视频调度开始");
        }

        public void OnPlaybackEnded()
        {
            Debug.Log("[AD][Engine] 激励视频播放结束，后台任务恢复调度");
        }

        public void Tick(double now)
        {
            if (now > _now) _now = now;
            SweepStaleInflight(_now);
            for (int i = 0; i < _slots.Length; i++)
                TickSlot(_slots[i], _now);
        }

        /// <summary>回收永远等不到回包的在途请求（SDK 丢回调），避免同广告位被永久占成"请求冲突"。</summary>
        private void SweepStaleInflight(double now)
        {
            if (_inflight.Count == 0) return;
            List<int> stale = null;
            foreach (var kv in _inflight)
            {
                if (now - kv.Value.sentAt > AdTuning.InflightStaleSeconds)
                {
                    if (stale == null) stale = new List<int>();
                    stale.Add(kv.Key);
                }
            }
            if (stale == null) return;
            for (int i = 0; i < stale.Count; i++)
            {
                var inf = _inflight[stale[i]];
                _inflight.Remove(stale[i]);
                Debug.LogWarning($"[AD][Engine] 在途请求超时回收 reqTag={inf.reqTag} adId={inf.adId} purpose={inf.purpose} 已等待 {F(now - inf.sentAt)}s");
            }
        }

        private void TickSlot(SlotState s, double now)
        {
            ResetStreakIfNeeded(s, now);
            PurgeExpired(s, now);
            TickTimeouts(s, now);

            if (s.front != null) return;
            if (!_entered) return;
            if (_host.IsPlaying) return;
            if (!_host.IsSdkReady) return;
            if (now < s.pausedUntil || now < s.backoffUntil) return;

            TryStartRenew(s, now);
            TryStartProbe(s, now);
            TryStartRefill(s, now);
        }

        private void ResetStreakIfNeeded(SlotState s, double now)
        {
            if (s.failStreak > 0 && now - s.lastStreakFailAt >= AdTuning.FailStreakResetSeconds)
            {
                Debug.Log($"[AD][Engine] {s.cfg.name} 连续失败计数清零（10 分钟内无新失败，原={s.failStreak}）");
                s.failStreak = 0;
            }
        }

        private void PurgeExpired(SlotState s, double now)
        {
            for (int i = s.cache.Count - 1; i >= 0; i--)
            {
                var c = s.cache[i];
                double age = c.Age(now);
                if (age >= AdTuning.ExpireAgeSeconds)
                {
                    s.cache.RemoveAt(i);
                    Track("ad_expire", "slot", s.cfg.name, "tier", TierName(s, c.tier), "ad_uid", c.adId, "age_s", R(age), "reason", "58.5");
                    Debug.Log($"[AD][Engine] {s.cfg.name} 缓存条目到 58.5 分钟作废释放位：{TierName(s, c.tier)} age={F(age / 60)}min 剩余={s.cache.Count}/{s.cfg.capacity}");
                }
            }
        }

        // ================== 超时收口 ==================
        private void TickTimeouts(SlotState s, double now)
        {
            // 前台
            if (s.front != null)
            {
                var run = s.front;
                if (now >= run.startedAt + run.total)
                {
                    AbandonFrontActive(s, run, now, "total_timeout");
                    FinishFrontFail(s, run, now, "total_timeout");
                    return;
                }
                if (run.activeReqTag != 0 && now >= run.tierDeadline)
                {
                    if (_inflight.TryGetValue(run.activeReqTag, out var inf))
                    {
                        inf.abandoned = true;   // 墓碑：不移出 _inflight，迟到回包在 OnLoadResponse 记 ad_callback_discarded
                        Track("ad_front_result", "slot", s.cfg.name, "tier", TierName(s, inf.tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "click_id", run.clickId, "result", "timeout", "cost_ms", Ms(now - inf.sentAt));
                        Debug.Log($"[AD][Engine] {s.cfg.name} 前台 {TierName(s, inf.tier)} 窗口超时，丢弃该层转下一层");
                    }
                    run.activeReqTag = 0;
                    run.idx++;
                    BeginFrontTier(s, run, now);
                    if (s.front == null) return;
                }
            }

            // 补缓存 20 秒总闸
            if (s.refill != null && now >= s.refill.deadline)
            {
                var run = s.refill;
                if (run.activeReqTag != 0 && _inflight.TryGetValue(run.activeReqTag, out var inf))
                {
                    inf.abandoned = true;
                    Track("ad_refill_result", "slot", s.cfg.name, "tier", TierName(s, inf.tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "round_id", run.roundId, "result", "timeout_abandoned", "cost_ms", Ms(now - inf.sentAt));
                }
                Debug.Log($"[AD][Engine] {s.cfg.name} 补缓存 20 秒总闸到点，终止本轮 round={run.roundId}");
                FinishRefill(s, run, now, false);
            }

            // 换新单条超时 / 整轮护线 / 冲突等待
            if (s.renewal != null)
            {
                var run = s.renewal;
                if (run.activeReqTag != 0)
                {
                    bool has = _inflight.TryGetValue(run.activeReqTag, out var inf);
                    if (!has || now - inf.sentAt >= AdTuning.RenewRequestTimeoutSeconds || now >= run.deadline)
                    {
                        if (has)
                        {
                            inf.abandoned = true;
                            Track("ad_renew_result", "slot", s.cfg.name, "tier", TierName(s, inf.tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "result", "timeout_abandoned", "cost_ms", Ms(now - inf.sentAt));
                        }
                        Debug.Log($"[AD][Engine] {s.cfg.name} 换新请求超时，转下一层");
                        run.activeReqTag = 0;
                        AdvanceRenewal(s, now);
                    }
                }
                else if (run.pendingTier >= 0 && now >= run.retryAt)
                {
                    AdvanceRenewal(s, now);
                }
                else if (now >= run.deadline)
                {
                    FailRenewal(s, now, "deadline");
                }
            }

            // 探测单次超时
            if (s.probe != null)
            {
                var run = s.probe;
                if (run.activeReqTag != 0 && _inflight.TryGetValue(run.activeReqTag, out var inf))
                {
                    if (now - inf.sentAt >= AdTuning.ProbeRequestTimeoutSeconds)
                    {
                        inf.abandoned = true;
                        int tier = inf.tier;
                        run.activeReqTag = 0;
                        Track("ad_probe_result", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "result", "timeout", "cost_ms", Ms(now - inf.sentAt));
                        Debug.Log($"[AD][Engine] {s.cfg.name} 探测 {TierName(s, tier)} 超时");
                        OnProbeFailure(s, run, tier, now);
                    }
                }
            }
        }

        // ================== 加载回包入口 ==================
        public void OnLoadResponse(int reqTag, RewardLoadResult result, double now)
        {
            if (now > _now) _now = now;

            if (!_inflight.TryGetValue(reqTag, out var inf))
            {
                Debug.LogWarning($"[AD][Engine] 未知 reqTag={reqTag} 的回包，丢弃（该请求已被回收，或 reqTag 未被桥接原样带回）");
                return;
            }
            _inflight.Remove(reqTag);

            var s = GetSlot(inf.slot);

            if (inf.abandoned)
            {
                // 超时后的迟到回包：不产 ad_fail_reason（不算真实失败），单记 ad_callback_discarded 便于排障
                var cls = result.Success ? RewardFailClass.None : Classify(result.Code, result.Message);
                Track("ad_callback_discarded", "slot", s.cfg.name, "tier", TierName(s, inf.tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "purpose", PurposeName(inf.purpose), "success", result.Success, "waited_ms", Ms(now - inf.sentAt), "code", Trim(result.Code, 40));
                Debug.Log($"[AD][Engine] {s.cfg.name} 已超时放弃的请求回包被丢弃（tier={TierName(s, inf.tier)} success={result.Success} class={cls}）");
                return;
            }

            // 前台在途（含收编的后台请求）
            if (s.front != null && s.front.activeReqTag == reqTag)
            {
                HandleFrontResponse(s, s.front, inf, result, now);
                return;
            }

            if (inf.orphan)
            {
                HandleOrphanResult(s, inf, result, now);
                return;
            }

            if (s.refill != null && s.refill.activeReqTag == reqTag)
            {
                HandleRefillResponse(s, s.refill, inf, result, now);
                return;
            }
            if (s.renewal != null && s.renewal.activeReqTag == reqTag)
            {
                HandleRenewResponse(s, s.renewal, inf, result, now);
                return;
            }
            if (s.probe != null && s.probe.activeReqTag == reqTag)
            {
                HandleProbeResponse(s, s.probe, inf, result, now);
                return;
            }

            // 任务已取消但请求还在途：按孤儿请求处置
            HandleOrphanResult(s, inf, result, now);
        }

        private void HandleOrphanResult(SlotState s, InFlight inf, RewardLoadResult result, double now)
        {
            double cost = now - inf.sentAt;
            if (result.Success && IsPlayable(result.Ad))
            {
                if (CanAddCache(s, now))
                {
                    LogLoadSuccess(s, inf.tier, inf.adId, result.Ad, now, "Orphan");
                    AddCached(s, result.Ad, inf.tier, inf.adId, now);
                    TrackBgResult(s, inf, "success", Ms(cost), true, 0, "cached", true);
                    Debug.Log($"[AD][Engine] {s.cfg.name} 孤儿后台请求成功，入缓存 tier={TierName(s, inf.tier)} 缓存={s.cache.Count}/{s.cfg.capacity}");
                }
                else
                {
                    TrackBgResult(s, inf, "success", Ms(cost), true, 0, "cached", false);
                    Debug.Log($"[AD][Engine] {s.cfg.name} 孤儿后台请求成功但缓存已满，丢弃 tier={TierName(s, inf.tier)}");
                }
            }
            else
            {
                var cls = result.Success ? RewardFailClass.Unplayable : Classify(result.Code, result.Message);
                TrackBgResult(s, inf, result.Success ? "unplayable" : cls.ToString(), Ms(cost), true, 0);
                Debug.Log($"[AD][Engine] {s.cfg.name} 孤儿后台请求失败，忽略（tier={TierName(s, inf.tier)} code={result.Code} msg={Trim(result.Message, 60)}）");
            }
        }

        /// <summary>后台类请求（refill/renew/probe）的结果行，按原始 purpose 落到对应 *_result 事件。</summary>
        private static void TrackBgResult(SlotState s, InFlight inf, string result, double costMs, bool orphan, int roundId, string extraKey = null, object extraVal = null)
        {
            string evt = inf.purpose == RewardTaskPurpose.Renew ? "ad_renew_result"
                : inf.purpose == RewardTaskPurpose.Probe ? "ad_probe_result"
                : "ad_refill_result";
            Track(evt, "slot", s.cfg.name, "tier", TierName(s, inf.tier), "ad_uid", inf.adId, "req_tag", inf.reqTag,
                "round_id", roundId > 0 ? (object)roundId : null, "result", result, "cost_ms", costMs, "orphan", orphan,
                extraKey, extraVal);
        }

        // ================== 补缓存（R02 / R03） ==================
        private void TryStartRefill(SlotState s, double now)
        {
            if (IsBusy(s)) return;
            // 2026-12-18 选项 C：按「可播缓存数」触发补缓存（53.5–58.5 占位条目不占满名额，但仍在 58.5 才释放位）
            if (UsableCount(s, now) >= s.cfg.capacity) return;

            var run = new RefillRun
            {
                roundId = ++s.roundSeq,
                plan = s.cfg.refillPlan,
                startedAt = now,
                deadline = now + AdTuning.RefillDeadlineSeconds,
            };
            s.refill = run;
            Debug.Log($"[AD][Engine] {s.cfg.name} 启动补缓存 round={run.roundId} 缓存={s.cache.Count}/{s.cfg.capacity} failStreak={s.failStreak}");
            AdvanceRefill(s, run, now);
        }

        private void AdvanceRefill(SlotState s, RefillRun run, double now)
        {
            if (run == null || s.refill != run) return;
            if (run.activeReqTag != 0) return;

            if (now >= run.deadline)
            {
                FinishRefill(s, run, now, false);
                return;
            }

            while (true)
            {
                if (run.pendingTier >= 0)
                {
                    if (now < run.retryAt) return;
                    int pt = run.pendingTier;
                    if (LayerBlocked(s, pt, now))
                    {
                        run.pendingTier = -1;
                        run.conflictCount = 0;
                        continue;
                    }
                    int newTag = SendOrConflict(s, pt, RewardTaskPurpose.Refill, now, out bool conflict);
                    if (newTag > 0)
                    {
                        run.pendingTier = -1;
                        run.conflictCount = 0;
                        run.activeReqTag = newTag;
                        LogRefillSent(s, run, pt, newTag);
                        return;
                    }
                    if (conflict)
                    {
                        run.conflictCount++;
                        if (run.conflictCount >= AdTuning.ConflictMaxAttempts)
                        {
                            Debug.LogWarning($"[AD][Engine] {s.cfg.name} 补缓存 {TierName(s, pt)} 请求冲突重试耗尽，换下一步");
                            run.pendingTier = -1;
                            run.conflictCount = 0;
                            continue;
                        }
                        run.retryAt = now + AdTuning.ConflictRetryDelaySeconds;
                        Debug.Log($"[AD][Engine] {s.cfg.name} 补缓存 {TierName(s, pt)} 请求冲突，1 秒后重试（第 {run.conflictCount} 次）");
                        return;
                    }
                    // SDK 发不出去
                    run.pendingTier = -1;
                    run.skipTerminalFailure = true;
                    FinishRefill(s, run, now, true);
                    return;
                }

                if (run.planIdx >= run.plan.Length)
                {
                    FinishRefill(s, run, now, false);
                    return;
                }

                int tier = run.plan[run.planIdx++];
                if (LayerBlocked(s, tier, now))
                {
                    Debug.Log($"[AD][Engine] {s.cfg.name} 补缓存跳过 {TierName(s, tier)}（层冷却/停用中）round={run.roundId}");
                    continue;
                }

                int tag = SendOrConflict(s, tier, RewardTaskPurpose.Refill, now, out bool conflict2);
                if (tag > 0)
                {
                    run.activeReqTag = tag;
                    LogRefillSent(s, run, tier, tag);
                    return;
                }
                if (conflict2)
                {
                    run.pendingTier = tier;
                    run.conflictCount = 1;
                    run.retryAt = now + AdTuning.ConflictRetryDelaySeconds;
                    Debug.Log($"[AD][Engine] {s.cfg.name} 补缓存 {TierName(s, tier)} 请求冲突，1 秒后重试");
                    return;
                }
                run.skipTerminalFailure = true;
                FinishRefill(s, run, now, true);
                return;
            }
        }

        private void LogRefillSent(SlotState s, RefillRun run, int tier, int reqTag)
        {
            Debug.Log($"[AD][Engine] {s.cfg.name} 补缓存请求 round={run.roundId} step={run.planIdx}/{run.plan.Length} tier={TierName(s, tier)} adId={s.cfg.adIds[tier]} reqTag={reqTag} 缓存={s.cache.Count}/{s.cfg.capacity}");
            Track("ad_refill_sent", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", s.cfg.adIds[tier], "req_tag", reqTag, "round_id", run.roundId);
        }

        private void HandleRefillResponse(SlotState s, RefillRun run, InFlight inf, RewardLoadResult result, double now)
        {
            if (run == null || s.refill != run) return;
            run.activeReqTag = 0;
            double cost = now - inf.sentAt;
            int tier = inf.tier;

            if (result.Success)
            {
                if (!IsPlayable(result.Ad))
                {
                    LogFailReason(s, tier, RewardFailClass.Unplayable, "invalid_ad_object", "ad loaded but unplayable");
                    Track("ad_fail_reason", "slot", s.cfg.name, "tier", TierName(s, tier), "fail_class", "Unplayable", "code", "invalid_ad_object", "msg", "ad loaded but unplayable", "scene", "refill");
                    Track("ad_refill_result", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "round_id", run.roundId, "result", "unplayable", "cost_ms", Ms(cost));
                    ApplyBgFailure(s, tier, RewardFailClass.Unplayable, now);
                    AdvanceRefill(s, run, now);
                    return;
                }

                LogLoadSuccess(s, tier, inf.adId, result.Ad, now, "Refill");
                bool added = CanAddCache(s, now);
                Track("ad_refill_result", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "round_id", run.roundId, "result", "success", "cost_ms", Ms(cost), "cached", added);

                if (added)
                {
                    AddCached(s, result.Ad, tier, inf.adId, now);
                    run.addedOne = true;
                    run.hadSuccess = true;
                    s.failStreak = 0;
                    Debug.Log($"[AD][Engine] {s.cfg.name} 补缓存成功 tier={TierName(s, tier)} 缓存={s.cache.Count}/{s.cfg.capacity}（可播 {UsableCount(s, now)}）");
                }
                else
                {
                    Debug.LogWarning($"[AD][Engine] {s.cfg.name} 补缓存成功但可播缓存已满，丢弃该条 tier={TierName(s, tier)}");
                    run.skipTerminalFailure = true;
                }
                FinishRefill(s, run, now, false);
                return;
            }

            var cls = Classify(result.Code, result.Message);
            LogFailReason(s, tier, cls, result.Code, result.Message);
            Track("ad_fail_reason", "slot", s.cfg.name, "tier", TierName(s, tier), "fail_class", cls.ToString(), "code", Trim(result.Code, 40), "msg", Trim(result.Message, 60), "scene", "refill");
            Track("ad_refill_result", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "round_id", run.roundId, "result", cls.ToString(), "cost_ms", Ms(cost));

            bool abortRound = ApplyBgFailure(s, tier, cls, now);
            if (abortRound)
            {
                run.skipTerminalFailure = true;
                FinishRefill(s, run, now, true);
                return;
            }
            AdvanceRefill(s, run, now);
        }

        private void FinishRefill(SlotState s, RefillRun run, double now, bool skipTerminalFailure)
        {
            if (s.refill != run) return;
            s.refill = null;

            if (run.hadSuccess)
            {
                Debug.Log($"[AD][Engine] {s.cfg.name} 补缓存 round={run.roundId} 成功结束（成功即停）");
                return;
            }

            if (skipTerminalFailure || run.skipTerminalFailure)
            {
                Debug.Log($"[AD][Engine] {s.cfg.name} 补缓存 round={run.roundId} 结束，本轮不参与失败计数（网络/发请求失败）");
                return;
            }

            // 用户 2026-12-17 确认：本轮无新增（含 1/2 半满补不上）都记一次失败，走同一套暂停阶梯
            s.failStreak++;
            s.lastStreakFailAt = now;
            double pause = PauseSecondsForStreak(s.failStreak);
            s.pausedUntil = now + pause;
            int gear = s.failStreak >= 3 ? 3 : s.failStreak;
            string reason = UsableCount(s, now) == 0 ? "CacheStillEmpty" : "NoNewAdThisRound";
            Debug.LogWarning($"[AD][Engine] {s.cfg.name} 补缓存 round={run.roundId} 结束无新增 → 记第 {s.failStreak} 次连续失败，点位暂停后台 {F(pause)}s（档位 {gear}）");
            Track("ad_point_pause", "slot", s.cfg.name, "duration_s", R(pause), "gear", gear, "fail_streak", s.failStreak, "reason", reason);
        }

        private static double PauseSecondsForStreak(int streak)
        {
            if (streak <= 1) return AdTuning.PauseGear1Seconds;
            if (streak == 2) return AdTuning.PauseGear2Seconds;
            return AdTuning.PauseGear3Seconds;
        }

        /// <summary>后台失败处置；返回 true 表示整轮后台应立即中止（网络差 → 点位停 30 秒）。</summary>
        private bool ApplyBgFailure(SlotState s, int tier, RewardFailClass cls, double now)
        {
            var layer = s.layers[tier];
            switch (cls)
            {
                case RewardFailClass.NoFill:
                    layer.cooldownUntil = now + AdTuning.NoFillCooldownSeconds;
                    layer.lastFailAt = now;
                    Debug.Log($"[AD][Engine] {s.cfg.name} {TierName(s, tier)} 无广告 → 该层冷却 {AdTuning.NoFillCooldownSeconds}s");
                    return false;
                case RewardFailClass.Network:
                    s.backoffUntil = Math.Max(s.backoffUntil, now + AdTuning.NetworkBackoffSeconds);
                    layer.lastFailAt = now;
                    Track("ad_point_pause", "slot", s.cfg.name, "duration_s", AdTuning.NetworkBackoffSeconds, "gear", 0, "fail_streak", s.failStreak, "reason", "Network");
                    Debug.LogWarning($"[AD][Engine] {s.cfg.name} 网络差/超时 → 点位后台停 {AdTuning.NetworkBackoffSeconds}s（不升档）");
                    return true;
                case RewardFailClass.ConfigError:
                    layer.configFailCount++;
                    layer.disabledUntil = now + AdTuning.ConfigDisableSeconds;
                    layer.lastFailAt = now;
                    if (layer.configFailCount >= AdTuning.ConfigFailPermanentCount)
                        layer.permanentlyDisabled = true;
                    Debug.LogWarning($"[AD][Engine] {s.cfg.name} {TierName(s, tier)} 配置/广告位错误 → 该层停用 {AdTuning.ConfigDisableSeconds}s，连续={layer.configFailCount} 永久停用={layer.permanentlyDisabled}");
                    return false;
                case RewardFailClass.Unplayable:
                    layer.cooldownUntil = now + AdTuning.UnplayableCooldownSeconds;
                    layer.lastFailAt = now;
                    Debug.LogWarning($"[AD][Engine] {s.cfg.name} {TierName(s, tier)} 加载了但不可播 → 作废该条并冷却 {AdTuning.UnplayableCooldownSeconds}s");
                    return false;
                default:
                    return false;
            }
        }

        // ================== 换新（R06） ==================
        private void TryStartRenew(SlotState s, double now)
        {
            if (!s.cfg.enableRenew || IsBusy(s)) return;
            if (UsableCount(s, now) < s.cfg.capacity) return;
            if (now < s.renewRetryAt) return;

            CachedAd candidate = null;
            for (int i = 0; i < s.cache.Count; i++)
            {
                double age = s.cache[i].Age(now);
                if (age >= AdTuning.RenewMinAgeSeconds && age <= AdTuning.RenewMaxAgeSeconds)
                {
                    candidate = s.cache[i];
                    break;
                }
            }
            if (candidate == null) return;

            var run = new RenewRun
            {
                startedAt = now,
                deadline = now + AdTuning.RenewRunDeadlineSeconds,
            };
            s.renewal = run;
            Debug.Log($"[AD][Engine] {s.cfg.name} 启动换新（候选年龄 {F(candidate.Age(now) / 60)}min）");
            AdvanceRenewal(s, now);
        }

        private void AdvanceRenewal(SlotState s, double now)
        {
            var run = s.renewal;
            if (run == null) return;
            if (run.activeReqTag != 0) return;
            if (now >= run.deadline)
            {
                FailRenewal(s, now, "deadline");
                return;
            }

            while (true)
            {
                if (run.pendingTier >= 0)
                {
                    if (now < run.retryAt) return;
                    int pt = run.pendingTier;
                    if (s.layers[pt].permanentlyDisabled)
                    {
                        run.pendingTier = -1;
                        run.conflictCount = 0;
                        continue;
                    }
                    int tag = SendOrConflict(s, pt, RewardTaskPurpose.Renew, now, out bool conflict);
                    if (tag > 0)
                    {
                        run.pendingTier = -1;
                        run.conflictCount = 0;
                        run.activeReqTag = tag;
                        Track("ad_renew_sent", "slot", s.cfg.name, "tier", TierName(s, pt), "ad_uid", s.cfg.adIds[pt], "req_tag", tag);
                        Debug.Log($"[AD][Engine] {s.cfg.name} 换新请求 tier={TierName(s, pt)} reqTag={tag}");
                        return;
                    }
                    if (conflict)
                    {
                        run.conflictCount++;
                        if (run.conflictCount >= AdTuning.ConflictMaxAttempts)
                        {
                            run.pendingTier = -1;
                            run.conflictCount = 0;
                            continue;
                        }
                        run.retryAt = now + AdTuning.ConflictRetryDelaySeconds;
                        return;
                    }
                    FailRenewal(s, now, "send_failed");
                    return;
                }

                if (run.tierIdx >= s.cfg.adIds.Length)
                {
                    FailRenewal(s, now, "all_tiers_failed");
                    return;
                }

                int tier = run.tierIdx++;
                if (s.layers[tier].permanentlyDisabled) continue;

                int t2 = SendOrConflict(s, tier, RewardTaskPurpose.Renew, now, out bool conflict2);
                if (t2 > 0)
                {
                    run.activeReqTag = t2;
                    Track("ad_renew_sent", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", s.cfg.adIds[tier], "req_tag", t2);
                    Debug.Log($"[AD][Engine] {s.cfg.name} 换新请求 tier={TierName(s, tier)} reqTag={t2}");
                    return;
                }
                if (conflict2)
                {
                    run.pendingTier = tier;
                    run.conflictCount = 1;
                    run.retryAt = now + AdTuning.ConflictRetryDelaySeconds;
                    return;
                }
                FailRenewal(s, now, "send_failed");
                return;
            }
        }

        private void HandleRenewResponse(SlotState s, RenewRun run, InFlight inf, RewardLoadResult result, double now)
        {
            if (s.renewal != run) return;
            run.activeReqTag = 0;
            double cost = now - inf.sentAt;
            int tier = inf.tier;

            if (result.Success && IsPlayable(result.Ad))
            {
                LogLoadSuccess(s, tier, inf.adId, result.Ad, now, "Renew");
                Track("ad_renew_result", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "result", "success", "cost_ms", Ms(cost));

                CachedAd oldest = PickOldest(s.cache);
                int fromTier = oldest != null ? oldest.tier : -1;
                double fromAge = oldest != null ? oldest.Age(now) : 0;
                if (oldest != null) s.cache.Remove(oldest);

                // 替换式入缓存：移出 1 条后按可播口径补回 1 条（2026-12-18 选项 C：不因 53.5–58.5 占位条目丢新广告）
                if (CanAddCache(s, now))
                    AddCached(s, result.Ad, tier, inf.adId, now);
                else
                    Debug.LogWarning($"[AD][Engine] {s.cfg.name} 换新成功但可播缓存仍满，丢弃新广告");

                Track("ad_replace", "slot", s.cfg.name, "reason", "Renew", "from_tier", TierName(s, fromTier), "from_age_s", R(fromAge), "to_tier", TierName(s, tier), "ad_uid", inf.adId, "req_tag", inf.reqTag);
                Debug.Log($"[AD][Engine] {s.cfg.name} 换新成功：{TierName(s, fromTier)}（年龄 {F(fromAge / 60)}min）→ {TierName(s, tier)}");
                s.renewal = null;
                return;
            }

            var cls = result.Success ? RewardFailClass.Unplayable : Classify(result.Code, result.Message);
            LogFailReason(s, tier, cls, result.Code, result.Message);
            Track("ad_fail_reason", "slot", s.cfg.name, "tier", TierName(s, tier), "fail_class", cls.ToString(), "code", Trim(result.Code, 40), "msg", Trim(result.Message, 60), "scene", "renew");
            Track("ad_renew_result", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "result", cls.ToString(), "cost_ms", Ms(cost));
            // 换新失败不写层冷却、不触发停用（保留旧广告，2 分钟后再试）
            AdvanceRenewal(s, now);
        }

        private void FailRenewal(SlotState s, double now, string reason)
        {
            if (s.renewal == null) return;
            s.renewal = null;
            s.renewRetryAt = now + AdTuning.RenewFailBackoffSeconds;
            Debug.Log($"[AD][Engine] {s.cfg.name} 换新失败（{reason}），保留旧广告，{AdTuning.RenewFailBackoffSeconds}s 后再试");
            Track("ad_renew_fail", "slot", s.cfg.name, "reason", reason, "retry_in_s", AdTuning.RenewFailBackoffSeconds);
        }

        // ================== 定向探测（R08 / R09 / R10） ==================
        private void TryStartProbe(SlotState s, double now)
        {
            if (!s.cfg.enableProbe || IsBusy(s)) return;
            if (UsableCount(s, now) < s.cfg.capacity) return;
            if (now < s.nextProbeAt) return;

            bool hasNonA1 = false;
            for (int i = 0; i < s.cache.Count; i++)
                if (s.cache[i].tier > 0) { hasNonA1 = true; break; }
            if (!hasNonA1) return;

            var target = PickCheapest(s.cache);
            if (target == null) return;
            if (target.probeFailStreak >= AdTuning.ProbeMaxFailPerAd)
            {
                s.nextProbeAt = now + AdTuning.ProbeIntervalSeconds;
                Debug.Log($"[AD][Engine] {s.cfg.name} 最便宜缓存条已连续探测失败 {target.probeFailStreak} 次，本轮跳过探测");
                return;
            }

            var run = new ProbeRun { startedAt = now, targetTier = target.tier };
            s.probe = run;
            s.nextProbeAt = now + AdTuning.ProbeIntervalSeconds;
            Debug.Log($"[AD][Engine] {s.cfg.name} 启动定向探测（当前最便宜={TierName(s, target.tier)}）");
            BeginProbeStep(s, run, 0, now);
        }

        private void BeginProbeStep(SlotState s, ProbeRun run, int step, double now)
        {
            run.step = step;
            int tier = step == 0 ? 0 : 1;
            if (tier >= s.cfg.adIds.Length)
            {
                EndProbe(s, run, now, "no_tier");
                return;
            }
            if (s.layers[tier].permanentlyDisabled)
            {
                OnProbeSkipOrBlocked(s, run, tier, now);
                return;
            }
            int tag = SendOrConflict(s, tier, RewardTaskPurpose.Probe, now, out bool conflict);
            if (tag > 0)
            {
                run.activeReqTag = tag;
                Track("ad_probe_sent", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", s.cfg.adIds[tier], "req_tag", tag);
                Debug.Log($"[AD][Engine] {s.cfg.name} 探测请求 tier={TierName(s, tier)} reqTag={tag}");
                return;
            }
            if (conflict)
            {
                Debug.Log($"[AD][Engine] {s.cfg.name} 探测 {TierName(s, tier)} 遇到请求冲突，本轮跳过该层");
            }
            OnProbeSkipOrBlocked(s, run, tier, now);
        }

        private void OnProbeSkipOrBlocked(SlotState s, ProbeRun run, int tier, double now)
        {
            if (run.step == 0 && tier != 1 && s.cfg.adIds.Length >= 3 && CurrentMaxCachedTier(s) >= 2
                && !s.layers[1].permanentlyDisabled)
            {
                var cheapest = PickCheapest(s.cache);
                if (cheapest != null && cheapest.probeFailStreak < AdTuning.ProbeMaxFailPerAd)
                {
                    BeginProbeStep(s, run, 1, now);
                    return;
                }
            }
            EndProbe(s, run, now, "skipped");
        }

        private void HandleProbeResponse(SlotState s, ProbeRun run, InFlight inf, RewardLoadResult result, double now)
        {
            if (s.probe != run) return;
            run.activeReqTag = 0;
            double cost = now - inf.sentAt;
            int tier = inf.tier;

            if (result.Success && IsPlayable(result.Ad))
            {
                LogLoadSuccess(s, tier, inf.adId, result.Ad, now, "Probe");
                Track("ad_probe_result", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "result", "success", "cost_ms", Ms(cost));

                // 原子替换：确认可播后才移除旧广告
                var cheapest = PickCheapest(s.cache);
                int fromTier = cheapest != null ? cheapest.tier : -1;
                double fromAge = cheapest != null ? cheapest.Age(now) : 0;
                if (cheapest != null) s.cache.Remove(cheapest);
                if (CanAddCache(s, now))
                    AddCached(s, result.Ad, tier, inf.adId, now);

                Track("ad_replace", "slot", s.cfg.name, "reason", "Probe", "from_tier", TierName(s, fromTier), "from_age_s", R(fromAge), "to_tier", TierName(s, tier), "ad_uid", inf.adId, "req_tag", inf.reqTag);
                Debug.Log($"[AD][Engine] {s.cfg.name} 探测成功：替换最便宜缓存条 {TierName(s, fromTier)}（年龄 {F(fromAge / 60)}min）→ {TierName(s, tier)}");
                EndProbe(s, run, now, "success");
                return;
            }

            var cls = result.Success ? RewardFailClass.Unplayable : Classify(result.Code, result.Message);
            LogFailReason(s, tier, cls, result.Code, result.Message);
            Track("ad_fail_reason", "slot", s.cfg.name, "tier", TierName(s, tier), "fail_class", cls.ToString(), "code", Trim(result.Code, 40), "msg", Trim(result.Message, 60), "scene", "probe");
            Track("ad_probe_result", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "result", cls.ToString(), "cost_ms", Ms(cost));
            OnProbeFailure(s, run, tier, now);
        }

        private void OnProbeFailure(SlotState s, ProbeRun run, int tier, double now)
        {
            // 探测失败：不写冷却、不抑制补缓存、不触发停用/升档；只累计「被替换目标」的探测连败
            var cheapest = PickCheapest(s.cache);
            if (cheapest != null)
            {
                cheapest.probeFailStreak++;
                if (cheapest.probeFailStreak >= AdTuning.ProbeMaxFailPerAd)
                    Debug.Log($"[AD][Engine] {s.cfg.name} 缓存条 {TierName(s, cheapest.tier)} 连续探测失败 {cheapest.probeFailStreak} 次，暂停探测该条");
            }

            if (tier == 0)
            {
                bool lowestIsA3 = CurrentMaxCachedTier(s) >= 2;
                var target = PickCheapest(s.cache);
                bool suppressed = target != null && target.probeFailStreak >= AdTuning.ProbeMaxFailPerAd;
                if (lowestIsA3 && !suppressed && s.cfg.adIds.Length >= 3 && !s.layers[1].permanentlyDisabled)
                {
                    BeginProbeStep(s, run, 1, now);
                    return;
                }
            }
            EndProbe(s, run, now, "fail");
        }

        private void EndProbe(SlotState s, ProbeRun run, double now, string reason)
        {
            if (s.probe != run) return;
            s.probe = null;
            Debug.Log($"[AD][Engine] {s.cfg.name} 探测轮次结束（{reason}）");
        }

        // ================== 前台瀑布（R04） ==================
        public void ShowReward(RewardSlotId slotId, Define.AdKey key, Action<bool> callback)
        {
            var s = GetSlot(slotId);
            double now = _now;
            int clickId = _nextClickId++;
            if (_nextClickId <= 0) _nextClickId = 1;

            if (_host.IsPlaying || s.front != null)
            {
                string busyReason = _host.IsPlaying ? "playing" : "front_busy";
                Debug.LogWarning($"[AD][Engine] {s.cfg.name} 正在播放或前台加载中，忽略本次点击");
                Track("ad_click_blocked", "slot", s.cfg.name, "click_id", clickId, "tier", "-", "reason", busyReason);
                InvokeFail(s, "-", "", clickId, busyReason, callback);
                return;
            }

            // 1) 有可播缓存（年龄 < 53.5 分钟）→ 直接按 R07 播，不受 10 秒限制
            CachedAd picked = PickForPlay(s, now);
            if (picked != null)
            {
                int cacheLen = s.cache.Count;
                string cacheTiers, cacheAges;
                DescribeCache(s, now, out cacheTiers, out cacheAges);
                double age = picked.Age(now);
                s.cache.Remove(picked);
                Track("ad_play_select", "slot", s.cfg.name, "click_id", clickId, "picked", TierName(s, picked.tier), "picked_age_s", R(age),
                    "near_expire", age >= AdTuning.NearExpireAgeSeconds, "cache_tiers", cacheTiers, "cache_ages_s", cacheAges, "cache_len", cacheLen);
                Track("ad_impression", "slot", s.cfg.name, "tier", TierName(s, picked.tier), "ad_uid", picked.adId, "age_s", R(age), "from_cache", true, "click_id", clickId);
                Debug.Log($"[AD][Engine] {s.cfg.name} 命中缓存：{TierName(s, picked.tier)} age={F(age / 60)}min，剩余缓存={s.cache.Count}/{s.cfg.capacity}");

                AnalyticMgr.SetAdCtx(s.cfg.name, TierName(s, picked.tier), picked.adId, clickId, "");
                AbortAllBackground(now, true);
                _host.PlayRewardAd(picked.ad, slotId, key, callback);
                return;
            }

            // 2) SDK 未就绪：先判断、不记 10 秒点击时间（2026-12-18 修：原先先记时间，未就绪点一次后真就绪也被拦 10 秒）
            if (!_host.IsSdkReady)
            {
                Debug.LogWarning($"[AD][Engine] {s.cfg.name} SDK 未就绪，不启动前台瀑布");
                Track("ad_click_blocked", "slot", s.cfg.name, "click_id", clickId, "tier", "-", "reason", "sdk_not_ready");
                InvokeFail(s, "-", "", clickId, "sdk_not_ready", callback);
                return;
            }

            // 3) 10 秒防连点（只拦前台实时加载）
            if (now - s.lastFrontClickAt < AdTuning.FrontClickIntervalSeconds)
            {
                Debug.LogWarning($"[AD][Engine] {s.cfg.name} 10 秒内已发起过前台加载，直接回调 false（Ads 层不弹提示）");
                Track("ad_click_blocked", "slot", s.cfg.name, "click_id", clickId, "tier", "-", "reason", "blocked_10s");
                InvokeFail(s, "-", "", clickId, "blocked_10s", callback);
                return;
            }
            s.lastFrontClickAt = now;

            // 4) 启动前台瀑布：先停掉该点位后台任务（在途请求转为孤儿/可被收编）
            AbortBackgroundForSlot(s, now);

            var run = new FrontRun
            {
                slot = slotId,
                key = key,
                callback = callback,
                startedAt = now,
                total = AdTuning.FrontTotalSeconds,
                tiers = s.cfg.tiered ? new[] { 0, 1, 2 } : new[] { 0 },
                clickId = clickId,
            };
            run.offsets = ComputeFrontOffsets(run.total, s.cfg.tiered);
            s.front = run;

            _host.ShowLoading();
            Debug.Log($"[AD][Engine] {s.cfg.name} 启动前台瀑布（总预算 {F(run.total)}s，缓存={s.cache.Count}/{s.cfg.capacity} click_id={clickId}）");
            BeginFrontTier(s, run, now);
        }

        private static void InvokeFail(SlotState s, string tier, string adUid, int clickId, string failReason, Action<bool> callback)
        {
            AnalyticMgr.SetAdCtx(s.cfg.name, tier, adUid, clickId, failReason);
            SafeInvoke(callback, false);
        }

        private static double[] ComputeFrontOffsets(double total, bool tiered)
        {
            if (!tiered) return new[] { total };
            return new[]
            {
                total * AdTuning.FrontA1Fraction,
                total * (AdTuning.FrontA1Fraction + AdTuning.FrontA2Fraction),
                total,
            };
        }

        private static double FrontTierStart(FrontRun run, int idx)
        {
            return idx <= 0 ? 0 : run.offsets[Math.Min(idx - 1, run.offsets.Length - 1)];
        }

        private void BeginFrontTier(SlotState s, FrontRun run, double now)
        {
            if (run == null || run.finished || s.front != run) return;

            while (true)
            {
                if (now >= run.startedAt + run.total)
                {
                    FinishFrontFail(s, run, now, "total_timeout");
                    return;
                }
                if (run.idx >= run.tiers.Length)
                {
                    FinishFrontFail(s, run, now, "all_failed");
                    return;
                }

                int tier = run.tiers[run.idx];
                var layer = s.layers[tier];
                double endOffset = run.offsets[run.idx];
                double startOffset = FrontTierStart(run, run.idx);
                double duration = endOffset - startOffset;
                double tierDeadlineAbs = run.startedAt + endOffset;

                if (now >= tierDeadlineAbs)
                {
                    // 该层窗口已被前面耗时吃光，直接下一层
                    run.idx++;
                    continue;
                }

                if (layer.permanentlyDisabled || now < layer.disabledUntil || now - layer.lastFailAt < AdTuning.FrontLayerSkipSeconds)
                {
                    Debug.Log($"[AD][Engine] {s.cfg.name} 前台跳过 {TierName(s, tier)}（停用/最近失败不足 {AdTuning.FrontLayerSkipSeconds}s）");
                    run.idx++;
                    continue;
                }

                string adId = s.cfg.adIds[tier];

                // 收编该层同广告位的后台在途请求
                var adopt = FindInFlightByAdId(adId);
                if (adopt != null)
                {
                    adopt.purpose = RewardTaskPurpose.Front;
                    adopt.orphan = false;
                    run.activeReqTag = adopt.reqTag;
                    run.curTier = tier;
                    run.tierWindow = duration;
                    run.tierDeadline = Math.Min(now + duration, run.startedAt + run.total);
                    Track("ad_front_sent", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", adId, "req_tag", adopt.reqTag, "click_id", run.clickId, "adopted", true);
                    Debug.Log($"[AD][Engine] {s.cfg.name} 前台收编在途请求 {TierName(s, tier)} reqTag={adopt.reqTag}，窗口从现在起算 {F(run.tierDeadline - now)}s");
                    return;
                }

                if (IsAdBusy(adId))
                {
                    Debug.Log($"[AD][Engine] {s.cfg.name} 前台 {TierName(s, tier)} 同广告位仍在途，视为该层失败转下一层");
                    run.idx++;
                    continue;
                }

                int tag = SendOrConflict(s, tier, RewardTaskPurpose.Front, now, out bool conflict);
                if (tag <= 0)
                {
                    Debug.LogWarning($"[AD][Engine] {s.cfg.name} 前台 {TierName(s, tier)} 发请求失败（conflict={conflict}）");
                    run.idx++;
                    continue;
                }

                run.activeReqTag = tag;
                run.curTier = tier;
                run.tierWindow = duration;
                run.tierDeadline = Math.Min(now + duration, run.startedAt + run.total);
                Track("ad_front_sent", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", adId, "req_tag", tag, "click_id", run.clickId, "adopted", false);
                Debug.Log($"[AD][Engine] {s.cfg.name} 前台请求 {TierName(s, tier)} adId={adId} reqTag={tag} 窗口={F(run.tierDeadline - now)}s");
                return;
            }
        }

        private void HandleFrontResponse(SlotState s, FrontRun run, InFlight inf, RewardLoadResult result, double now)
        {
            if (run.finished)
            {
                Track("ad_front_result", "slot", s.cfg.name, "tier", TierName(s, inf.tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "click_id", run.clickId, "result", "discarded_after_finish", "cost_ms", Ms(now - inf.sentAt));
                return;
            }

            // 到点未处理（Tick 还没来得及跑）→ 按超时丢弃并推进
            if (now > run.tierDeadline + 0.0005)
            {
                inf.abandoned = true;
                Track("ad_front_result", "slot", s.cfg.name, "tier", TierName(s, inf.tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "click_id", run.clickId, "result", "discarded_timeout", "cost_ms", Ms(now - inf.sentAt), "callback_discarded", true);
                Debug.Log($"[AD][Engine] {s.cfg.name} 前台 {TierName(s, inf.tier)} 超时后迟到的回包丢弃");
                run.activeReqTag = 0;
                run.idx++;
                BeginFrontTier(s, run, now);
                return;
            }

            run.activeReqTag = 0;
            double cost = now - inf.sentAt;
            int tier = inf.tier;

            if (result.Success)
            {
                if (!IsPlayable(result.Ad))
                {
                    LogFailReason(s, tier, RewardFailClass.Unplayable, "invalid_ad_object", "front ad loaded but unplayable");
                    Track("ad_fail_reason", "slot", s.cfg.name, "tier", TierName(s, tier), "fail_class", "Unplayable", "code", "invalid_ad_object", "msg", "front ad loaded but unplayable", "scene", "front");
                    Track("ad_front_result", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "click_id", run.clickId, "result", "unplayable", "cost_ms", Ms(cost));
                    ApplyFrontFailureEffects(s, tier, RewardFailClass.Unplayable, now);
                    run.idx++;
                    BeginFrontTier(s, run, now);
                    return;
                }

                LogLoadSuccess(s, tier, inf.adId, result.Ad, now, "Front");
                string tierName = TierName(s, tier);
                Track("ad_front_result", "slot", s.cfg.name, "tier", tierName, "ad_uid", inf.adId, "req_tag", inf.reqTag, "click_id", run.clickId, "result", "success", "cost_ms", Ms(cost));
                Track("ad_impression", "slot", s.cfg.name, "tier", tierName, "ad_uid", inf.adId, "age_s", R(0), "from_cache", false, "click_id", run.clickId);
                Track("ad_front_end", "slot", s.cfg.name, "tier", tierName, "click_id", run.clickId, "result", "success", "reason", "success", "from_cache", false, "waited_total_ms", Ms(now - run.startedAt));
                Debug.Log($"[AD][Engine] {s.cfg.name} 前台 {tierName} 成功，耗时 {F(cost)}s，直接播放（不入缓存）");

                AnalyticMgr.SetAdCtx(s.cfg.name, tierName, inf.adId, run.clickId, "");
                run.finished = true;
                s.front = null;
                _host.HideLoading();
                AbortAllBackground(now, true);
                _host.PlayRewardAd(result.Ad, run.slot, run.key, run.callback);
                return;
            }

            var cls = Classify(result.Code, result.Message);
            LogFailReason(s, tier, cls, result.Code, result.Message);
            Track("ad_fail_reason", "slot", s.cfg.name, "tier", TierName(s, tier), "fail_class", cls.ToString(), "code", Trim(result.Code, 40), "msg", Trim(result.Message, 60), "scene", "front");
            Track("ad_front_result", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "click_id", run.clickId, "result", cls.ToString(), "cost_ms", Ms(cost));
            ApplyFrontFailureEffects(s, tier, cls, now);
            run.idx++;
            BeginFrontTier(s, run, now);
        }

        private void ApplyFrontFailureEffects(SlotState s, int tier, RewardFailClass cls, double now)
        {
            var layer = s.layers[tier];
            switch (cls)
            {
                case RewardFailClass.NoFill:
                    layer.cooldownUntil = now + AdTuning.NoFillCooldownSeconds;
                    layer.lastFailAt = now;
                    break;
                case RewardFailClass.Unplayable:
                    layer.cooldownUntil = now + AdTuning.UnplayableCooldownSeconds;
                    layer.lastFailAt = now;
                    break;
                case RewardFailClass.Network:
                    s.backoffUntil = Math.Max(s.backoffUntil, now + AdTuning.NetworkBackoffSeconds);
                    layer.lastFailAt = now;
                    Track("ad_point_pause", "slot", s.cfg.name, "duration_s", AdTuning.NetworkBackoffSeconds, "gear", 0, "fail_streak", s.failStreak, "reason", "Network");
                    break;
                case RewardFailClass.ConfigError:
                    layer.configFailCount++;
                    layer.disabledUntil = now + AdTuning.ConfigDisableSeconds;
                    layer.lastFailAt = now;
                    if (layer.configFailCount >= AdTuning.ConfigFailPermanentCount)
                        layer.permanentlyDisabled = true;
                    Debug.LogWarning($"[AD][Engine] {s.cfg.name} 前台 {TierName(s, tier)} 配置/广告位错误，该层停用 5 分钟（连续 {layer.configFailCount} 次，永久={layer.permanentlyDisabled}）");
                    break;
            }
        }

        private void AbandonFrontActive(SlotState s, FrontRun run, double now, string reason)
        {
            if (run.activeReqTag == 0) return;
            if (_inflight.TryGetValue(run.activeReqTag, out var inf))
            {
                inf.abandoned = true;
                Track("ad_front_result", "slot", s.cfg.name, "tier", TierName(s, inf.tier), "ad_uid", inf.adId, "req_tag", inf.reqTag, "click_id", run.clickId, "result", "timeout", "cost_ms", Ms(now - inf.sentAt), "reason", reason);
            }
            run.activeReqTag = 0;
        }

        private void FinishFrontFail(SlotState s, FrontRun run, double now, string reason)
        {
            if (run == null || run.finished) return;
            run.finished = true;
            AbandonFrontActive(s, run, now, reason);
            if (s.front == run) s.front = null;

            _host.HideLoading();
            double waited = now - run.startedAt;
            Track("ad_front_end", "slot", s.cfg.name, "tier", TierName(s, run.curTier), "click_id", run.clickId, "result", "fail", "reason", reason, "from_cache", false, "waited_total_ms", Ms(waited));
            Debug.LogWarning($"[AD][Engine] {s.cfg.name} 前台瀑布失败结束（{reason}），等待 {F(waited)}s，回调 false");

            var cb = run.callback;
            run.callback = null;
            InvokeFail(s, TierName(s, run.curTier), "", run.clickId, reason, cb);
        }

        private static void SafeInvoke(Action<bool> callback, bool value)
        {
            if (callback == null) return;
            try { callback.Invoke(value); }
            catch (Exception e) { Debug.LogError("[AD][Engine] 业务回调报错: " + e.Message); }
        }

        // ================== 后台任务取消 / 播放期停调度 ==================
        private bool IsBusy(SlotState s)
        {
            return s.refill != null || s.renewal != null || s.probe != null;
        }

        /// <summary>取消该点位当前后台任务；在途请求标 orphan（成功仍可入缓存，失败忽略）。</summary>
        private void AbortBackgroundForSlot(SlotState s, double now)
        {
            if (s.refill != null)
            {
                if (s.refill.activeReqTag != 0 && _inflight.TryGetValue(s.refill.activeReqTag, out var inf)) inf.orphan = true;
                Debug.Log($"[AD][Engine] {s.cfg.name} 取消补缓存任务 round={s.refill.roundId}");
                s.refill = null;
            }
            if (s.renewal != null)
            {
                if (s.renewal.activeReqTag != 0 && _inflight.TryGetValue(s.renewal.activeReqTag, out var inf)) inf.orphan = true;
                Debug.Log($"[AD][Engine] {s.cfg.name} 取消换新任务");
                s.renewal = null;
            }
            if (s.probe != null)
            {
                if (s.probe.activeReqTag != 0 && _inflight.TryGetValue(s.probe.activeReqTag, out var inf)) inf.orphan = true;
                Debug.Log($"[AD][Engine] {s.cfg.name} 取消探测任务");
                s.probe = null;
            }
        }

        private void AbortAllBackground(double now, bool forPlayback)
        {
            for (int i = 0; i < _slots.Length; i++)
                AbortBackgroundForSlot(_slots[i], now);
        }

        // ================== 缓存操作 / 排序 ==================
        private void AddCached(SlotState s, Advertisement ad, int tier, string adId, double now)
        {
            s.cache.Add(new CachedAd
            {
                ad = ad,
                adId = adId,
                tier = tier,
                loadedAt = now,
                probeFailStreak = 0,
            });
            s.layers[tier].configFailCount = 0;
        }

        private void LogLoadSuccess(SlotState s, int tier, string adId, Advertisement ad, double now, string scene)
        {
            // ad_uid = 广告位 ID（cfg.adIds[tier]，2026-12-18 定名：沿用旧字段名 ad_uid，不再用 adId/ad_unit_id）
            Track("ad_load_success", "slot", s.cfg.name, "tier", TierName(s, tier), "ad_uid", adId, "scene", scene);
            if (tier == 0)
                Track("ad_a1_arrival", "slot", s.cfg.name, "ad_uid", adId, "scene", scene);
        }

        private static void LogFailReason(SlotState s, int tier, RewardFailClass cls, string code, string msg)
        {
            Debug.LogWarning($"[AD][Engine] {s.cfg.name} {TierName(s, tier)} 失败分类={cls} code={code} msg={Trim(msg, 120)}");
        }

        private static string Trim(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, max);
        }

        private static bool IsPlayable(Advertisement ad)
        {
            if (ad == null) return false;
            if (string.IsNullOrEmpty(ad.uniqueId)) return false;
            if (ad.adType != AdTuning.HarmonyRewardAdType) return false;
            return true;
        }

        private bool LayerBlocked(SlotState s, int tier, double now)
        {
            var l = s.layers[tier];
            if (l.permanentlyDisabled) return true;
            if (now < l.disabledUntil) return true;
            if (now < l.cooldownUntil) return true;
            return false;
        }

        /// <summary>按 R07 选出可播缓存（年龄 &lt; 53.5 分钟）；没有则返回 null。</summary>
        private CachedAd PickForPlay(SlotState s, double now)
        {
            CachedAd best = null;
            for (int i = 0; i < s.cache.Count; i++)
            {
                var c = s.cache[i];
                if (c.Age(now) >= AdTuning.UsableMaxAgeSeconds) continue;
                if (best == null || CompareForPlay(c, best, now) < 0) best = c;
            }
            return best;
        }

        /// <summary>
        /// 排序键（越小越先播）：1) 临期（≥53 分钟）优先；2) 层级高优先（A1&gt;A2&gt;A3）；3) 同层放得更久优先。
        /// </summary>
        private static int CompareForPlay(CachedAd a, CachedAd b, double now)
        {
            if (AdTuning.EnablePlayPriority)
            {
                bool aNear = a.Age(now) >= AdTuning.NearExpireAgeSeconds;
                bool bNear = b.Age(now) >= AdTuning.NearExpireAgeSeconds;
                if (aNear != bNear) return aNear ? -1 : 1;
                if (a.tier != b.tier) return a.tier < b.tier ? -1 : 1;
                return a.loadedAt < b.loadedAt ? -1 : (a.loadedAt > b.loadedAt ? 1 : 0);
            }
            // 关闭 R07 灰度开关：退化到旧的「放得最久先播」
            return a.loadedAt < b.loadedAt ? -1 : (a.loadedAt > b.loadedAt ? 1 : 0);
        }

        private static CachedAd PickOldest(List<CachedAd> cache)
        {
            CachedAd best = null;
            for (int i = 0; i < cache.Count; i++)
            {
                if (best == null || cache[i].loadedAt < best.loadedAt) best = cache[i];
            }
            return best;
        }

        /// <summary>价格最低（层级索引最大）；同层取放得最久的。</summary>
        private static CachedAd PickCheapest(List<CachedAd> cache)
        {
            CachedAd best = null;
            for (int i = 0; i < cache.Count; i++)
            {
                var c = cache[i];
                if (best == null) { best = c; continue; }
                if (c.tier > best.tier) best = c;
                else if (c.tier == best.tier && c.loadedAt < best.loadedAt) best = c;
            }
            return best;
        }

        private static int CurrentMaxCachedTier(SlotState s)
        {
            int max = -1;
            for (int i = 0; i < s.cache.Count; i++)
                if (s.cache[i].tier > max) max = s.cache[i].tier;
            return max;
        }

        /// <summary>播放选择快照：cache_tiers="A1,A2"、cache_ages_s="12.3,190.4"（秒制；空缓存传 "-"）。</summary>
        private static void DescribeCache(SlotState s, double now, out string tiers, out string ages)
        {
            if (s.cache.Count == 0) { tiers = "-"; ages = "-"; return; }
            var sbT = new System.Text.StringBuilder();
            var sbA = new System.Text.StringBuilder();
            for (int i = 0; i < s.cache.Count; i++)
            {
                if (i > 0) { sbT.Append(','); sbA.Append(','); }
                var c = s.cache[i];
                sbT.Append(TierName(s, c.tier));
                sbA.Append(R(c.Age(now)).ToString("0.###", CultureInfo.InvariantCulture));
            }
            tiers = sbT.ToString();
            ages = sbA.ToString();
        }

        // ================== 请求发送 / 冲突 ==================
        // 注意：超时后保留的墓碑（abandoned=true）不算占位，不拦新请求，也不算可收编在途
        private bool IsAdBusy(string adId)
        {
            foreach (var kv in _inflight)
                if (kv.Value.adId == adId && !kv.Value.abandoned) return true;
            return false;
        }

        private InFlight FindInFlightByAdId(string adId)
        {
            foreach (var kv in _inflight)
                if (kv.Value.adId == adId && !kv.Value.abandoned) return kv.Value;
            return null;
        }

        /// <summary>若同广告位有在途请求 → conflict=true 返回 0；否则发请求并返回 reqTag，失败返回 -1。</summary>
        private int SendOrConflict(SlotState s, int tier, RewardTaskPurpose purpose, double now, out bool conflict)
        {
            conflict = false;
            string adId = s.cfg.adIds[tier];
            if (IsAdBusy(adId))
            {
                conflict = true;
                return 0;
            }

            int tag = _nextReqTag++;
            if (tag <= 0) { _nextReqTag = 2; tag = 1; }

            var inf = new InFlight
            {
                reqTag = tag,
                slot = s.cfg.id,
                tier = tier,
                adId = adId,
                purpose = purpose,
                sentAt = now,
            };
            _inflight[tag] = inf;

            bool ok;
            try { ok = _host.SendRewardLoad(tag, adId); }
            catch (Exception e)
            {
                Debug.LogError($"[AD][Engine] SendRewardLoad 异常: {e.Message}");
                ok = false;
            }
            if (!ok)
            {
                _inflight.Remove(tag);
                Debug.LogWarning($"[AD][Engine] {s.cfg.name} {TierName(s, tier)} 请求发不出去（SDK 未就绪？）adId={adId}");
                return -1;
            }
            return tag;
        }

        // ================== 失败分类器 ==================
        /// <summary>
        /// 把 AdsKit 的 errorCode / errorMsg 归到 R03 六类。未识别码打 [AD][UNMAPPED] 并按 AdTuning.UnmappedAsNoFill 兜底。
        /// </summary>
        public static RewardFailClass Classify(string code, string message)
        {
            string c = code ?? "";
            string msg = message ?? "";
            string lower = msg.ToLowerInvariant();

            // 配置 / 广告位错误：401 参数非法、21800002 广告位/配置类
            if (c == "401" || c == "21800002"
                || lower.Contains("invalid input")
                || lower.Contains("invalid parameter")
                || lower.Contains("invalid ad")
                || lower.Contains("config error"))
                return RewardFailClass.ConfigError;

            // 网络差 / 超时
            if (lower.Contains("timeout") || lower.Contains("timed out") || lower.Contains("network")
                || lower.Contains("dns") || lower.Contains("connect") || lower.Contains("socket")
                || lower.Contains("offline") || lower.Contains("wifi"))
                return RewardFailClass.Network;

            // 没广告 / 无填充：21800003 以及常见文案
            if (c == "21800003"
                || lower.Contains("no fill") || lower.Contains("nofill") || lower.Contains("no ad")
                || lower.Contains("无填充") || lower.Contains("无广告"))
                return RewardFailClass.NoFill;

            Debug.LogWarning($"[AD][UNMAPPED] 未识别错误码 code={c} msg={Trim(msg, 120)} → 兜底按{(AdTuning.UnmappedAsNoFill ? "NoFill（层停 60s）" : "不写冷却")}处理");
            if (AdTuning.UnmappedAsNoFill) return RewardFailClass.NoFill;

            // 不写任何冷却：返回 None 由调用方跳过失败效果（步骤仍会继续）
            return RewardFailClass.None;
        }
    }
}
#endif
