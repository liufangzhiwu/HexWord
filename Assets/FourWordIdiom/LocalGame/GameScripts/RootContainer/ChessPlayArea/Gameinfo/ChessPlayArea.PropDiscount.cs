using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/**
 * 道具折扣（局内灯泡 / 火箭）的触发计时与角标
 *
 * 需求（B-2.2 道具折扣机制）：
 *   1. 第 7 关解锁（ShopManager.ShopDiscountConfig.unlockLevel = 7）；
 *   2. 折扣使用一次后立刻灭角标、价格恢复原价（ShopManager.OnDiscountUsed）；
 *   3. 灯泡：答错后 6 秒，且剩余未完成目标词 ≥ 1，且当前持有灯泡 = 0，
 *            且今日次数未达上限，且距上次触发已过配置间隔；
 *   4. 火箭：光标切到某个词之后 3 秒，且该词待填空格 ≥ 3，且当前持有火箭 = 0，
 *            且今日次数未达上限，且距上次触发已过配置间隔；
 *   5. 灯泡与火箭不会同时出现；同时满足时优先灯泡。
 *
 * 实现口径：
 *   - 计时走 Update 累加（TickPropDiscount 由 ChessPlayArea.Timer.Update 调用），
 *     弹窗 / 广告期间该函数不被调用 = 计时天然冻结，与关卡倒计时同口径；
 *   - 「同时满足优先灯泡」在 Tick 内靠**先判灯泡、再判火箭**保证，
 *     ShopManager 侧再做一次互斥兜底；
 *   - 角标节点走可选 SerializeField：预制体没挂也能跑，只是不显示角标。
 */
public partial class ChessPlayArea
{
    [Header("道具折扣角标（可空：预制体没挂也能跑，只是不显示角标）")]
    [SerializeField] private GameObject bulbDiscountMark;    // 灯泡按钮上的折扣角标（HitsBtn/discountobj，未绑定时按名兜底）
    [SerializeField] private GameObject rocketDiscountMark;  // 火箭按钮上的折扣角标（CompleteBtn/discountobj，未绑定时按名兜底）
    /// <summary>角标里的「X折」文本缓存（discountobj/discountText）</summary>
    private Text _bulbDiscountText;
    private Text _rocketDiscountText;

    /// <summary>灯泡折扣判定阈值：答错后等待秒数</summary>
    private const float BulbDiscountWaitSeconds = 6f;
    /// <summary>火箭折扣判定阈值：光标停留秒数</summary>
    private const float RocketDiscountWaitSeconds = 3f;
    /// <summary>火箭折扣判定阈值：当前词待填空格数下限</summary>
    private const int RocketDiscountMinBlanks = 3;
    /// <summary>
    /// 火箭（自动完成）按钮的解锁关：ChessPlayArea.cs 里 CompleteBtn 用同一常量控制显隐。
    /// 折扣配置 unlockLevel 是 7，但火箭按钮 9 关才出现 —— 7/8 关若照常判定，
    /// 会「触发了折扣却看不到按钮/角标，还白扣当日次数」，所以火箭判定必须等按钮可见。
    /// </summary>
    private const int RocketButtonUnlockStageId = 9;

    /// <summary>本关是否已经发生过答错（没答错不计灯泡的 6 秒，避免进关就亮折扣）</summary>
    private bool _propDiscountWrongHappened;
    /// <summary>距最近一次答错的秒数</summary>
    private float _propDiscountWrongIdle;
    /// <summary>光标停在当前词的秒数</summary>
    private float _propDiscountCursorIdle;
    /// <summary>上一次判定时的当前词（用于识别「光标切词」）</summary>
    private string _propDiscountCursorKey = string.Empty;

    /// <summary>
    /// 判定节流累加器：取词要跑 LINQ + 拼串，不能每帧做；
    /// 6s / 3s 的阈值用 0.2s 粒度足够。
    /// </summary>
    private float _propDiscountTickAccum;
    private const float PropDiscountTickStep = 0.2f;

    /// <summary>答错回调（ChessPlayArea.AddWordError 末尾调用）：重置灯泡折扣计时</summary>
    private void NotifyWrongAnswerForDiscount()
    {
        _propDiscountWrongHappened = true;
        _propDiscountWrongIdle = 0f;
    }

    /// <summary>
    /// 每帧推进折扣判定（弹窗 / 广告期间不调用 = 计时冻结）。
    /// 先判灯泡、后判火箭，保证「同时满足优先出灯泡」。
    /// </summary>
    private void TickPropDiscount(float dt)
    {
        // 节流：0.2s 判一次（取当前词要跑 LINQ，不宜每帧）
        _propDiscountTickAccum += dt;
        if (_propDiscountTickAccum < PropDiscountTickStep) return;
        float step = _propDiscountTickAccum;
        _propDiscountTickAccum = 0f;

        ShopManager shop = ShopManager.shopManager;
        if (shop == null || chessboardGrid == null || chessboardGrid.GameOver) return;
        if (CurrStageData == null || CurrStageInfo == null) return;

        // ① 光标切词检测：词变了就重新计 3 秒
        string currentKey = GetCurrentSelectedPhrase();
        bool cursorSwitched = false;
        if (!string.Equals(currentKey, _propDiscountCursorKey))
        {
            _propDiscountCursorKey = currentKey;
            _propDiscountCursorIdle = 0f;
            cursorSwitched = true;
        }
        else if (_hasPlayerOperatedThisLevel)
        {
            // 进关后玩家还没任何操作时不计时：否则开场 3 秒就会亮火箭折扣
            _propDiscountCursorIdle += step;
        }

        // ② 答错计时
        if (_propDiscountWrongHappened)
            _propDiscountWrongIdle += step;

        int stageId = CurrStageData.StageId;
        int remainingWords = Mathf.Max(0,
            CurrStageInfo.PhraseGroups.Count - CurrStageData.FoundTargetPuzzles.Count);
        int bulbCount = GetPropCount(102);      // 102 = 提示灯
        int rocketCount = GetPropCount(104);    // 104 = 火箭（自动完成）
        int blanks = CountPendingBlanks(chessboardGrid);

        // ③ 先灯泡（同时满足时灯泡优先）
        bool bulbFired = false;
        if (shop.IsBulbDiscountShowing)
        {
            LogPropDiscountReason(true, "showing", "折扣已亮着（角标显示中），等待玩家使用", false);
        }
        else if (!_propDiscountWrongHappened)
        {
            LogPropDiscountReason(true, "no_wrong", "本关尚未答错（需答错后开始计 6 秒）", false);
        }
        else if (_propDiscountWrongIdle < BulbDiscountWaitSeconds)
        {
            LogPropDiscountReason(true, "waiting", $"答错后等待 {_propDiscountWrongIdle:0.0}s / {BulbDiscountWaitSeconds:0}s");
        }
        else if (shop.TryTriggerBulbDiscount(stageId,
            Mathf.FloorToInt(_propDiscountWrongIdle), remainingWords, bulbCount))
        {
            _propDiscountWrongHappened = false;   // 本次机会已用掉，下一次答错重新计时
            _propDiscountWrongIdle = 0f;
            _propDiscountCursorIdle = 0f;         // 避免紧接着又判火箭
            bulbFired = true;
        }

        // ④ 灯泡没出，再判火箭（火箭按钮 9 关才显示：7/8 关按钮没有，不能触发，否则白扣次数）
        if (!bulbFired)
        {
            if (shop.IsRocketDiscountShowing)
                LogPropDiscountReason(false, "showing", "折扣已亮着（角标显示中），等待玩家使用", false);
            else if (shop.IsBulbDiscountShowing)
                LogPropDiscountReason(false, "bulb_priority", "灯泡折扣亮着（互斥，同时满足时优先灯泡）", false);
            else if (stageId < RocketButtonUnlockStageId)
                LogPropDiscountReason(false, $"stage_{stageId}", $"第 {stageId} 关 < 火箭按钮解锁关 {RocketButtonUnlockStageId}（按钮未显示，不触发）", false);
            else if (string.IsNullOrEmpty(currentKey))
                LogPropDiscountReason(false, "no_word", "当前未选中任何词（需光标切到某个词后计 3 秒）", false);
            else if (!_hasPlayerOperatedThisLevel)
                LogPropDiscountReason(false, "not_operated", "玩家本关尚未操作（需玩家操作后才开始计时）", false);
            else if (_propDiscountCursorIdle < RocketDiscountWaitSeconds)
                LogPropDiscountReason(false, "waiting", $"光标在当前词停留 {_propDiscountCursorIdle:0.0}s / {RocketDiscountWaitSeconds:0}s" + (cursorSwitched ? "（刚切词，重新计时）" : string.Empty));
            else if (blanks < RocketDiscountMinBlanks)
                LogPropDiscountReason(false, $"blanks_{blanks}", $"当前词待填空格 {blanks} 个 < {RocketDiscountMinBlanks} 个", false);
            else if (shop.TryTriggerRocketDiscount(stageId,
                Mathf.FloorToInt(_propDiscountCursorIdle), blanks, rocketCount))
            {
                _propDiscountCursorIdle = 0f;
            }
        }

        RefreshPropDiscountMarks();
    }

    // ======================= 道具折扣日志（tag=[折扣]） =======================
    // 判定每 0.2s 跑一次：同一条原因按 key 去重，5 秒内只打一次，避免刷屏。
    private const float PropDiscountLogRepeatSeconds = 5f;
    private string _propDiscountLogKeyBulb = string.Empty;
    private string _propDiscountLogKeyRocket = string.Empty;
    private float _propDiscountLogTimeBulb = -999f;
    private float _propDiscountLogTimeRocket = -999f;

    private void LogPropDiscountReason(bool isBulb, string reasonKey, string reason, bool repeat = true)
    {
        float now = Time.unscaledTime;
        string lastKey = isBulb ? _propDiscountLogKeyBulb : _propDiscountLogKeyRocket;
        float lastTime = isBulb ? _propDiscountLogTimeBulb : _propDiscountLogTimeRocket;
        if (reasonKey == lastKey && (!repeat || now - lastTime < PropDiscountLogRepeatSeconds)) return;
        if (isBulb)
        {
            _propDiscountLogKeyBulb = reasonKey;
            _propDiscountLogTimeBulb = now;
        }
        else
        {
            _propDiscountLogKeyRocket = reasonKey;
            _propDiscountLogTimeRocket = now;
        }
        Debug.Log($"[折扣]{(isBulb ? "灯泡" : "火箭")}折扣未出现：{reason}");
    }

    private void ResetPropDiscountLogState()
    {
        _propDiscountLogKeyBulb = string.Empty;
        _propDiscountLogKeyRocket = string.Empty;
        _propDiscountLogTimeBulb = -999f;
        _propDiscountLogTimeRocket = -999f;
    }

    /// <summary>
    /// 刷新灯泡 / 火箭按钮上的折扣角标：
    ///   有折扣 → 显示按钮下的 discountobj（HitsBtn / CompleteBtn），并把内部 discountText 写成「X折」；
    ///   无折扣 → 隐藏 discountobj。
    /// 只在状态 / 文案变化时写 UGUI，避免每帧刷；节点自动按名兜底查找（不依赖 Inspector 绑定）。
    /// </summary>
    private void RefreshPropDiscountMarks()
    {
        ResolvePropDiscountMarkRefs();

        ShopManager shop = ShopManager.shopManager;
        bool bulb = shop != null && shop.IsBulbDiscountShowing;
        bool rocket = shop != null && shop.IsRocketDiscountShowing;
        string label = shop != null ? BuildDiscountRateLabel(shop.ToolDiscountRate) : string.Empty;

        RefreshOneDiscountMark(bulbDiscountMark, ref _bulbDiscountText, bulb, label, "灯泡");
        RefreshOneDiscountMark(rocketDiscountMark, ref _rocketDiscountText, rocket, label, "火箭");
    }

    private static void RefreshOneDiscountMark(GameObject mark, ref Text textCache, bool show, string label, string propName)
    {
        if (mark == null) return;

        bool changed = mark.activeSelf != show;
        if (changed)
        {
            mark.SetActive(show);
            Debug.Log($"[折扣]{propName}按钮角标{(show ? "显示" : "隐藏")}：discountobj={(show ? label : "无折扣")}");
        }
        if (!show) return;

        if (textCache == null) textCache = ResolveDiscountText(mark);
        if (textCache != null && !string.IsNullOrEmpty(label) && textCache.text != label)
            textCache.text = label;
    }

    /// <summary>折扣系数 → 「X折」文案（0.5 → 5折，0.85 → 8.5折；与 GetItemScreen 同口径）。</summary>
    private static string BuildDiscountRateLabel(float rate)
    {
        float zhe = Mathf.Clamp(rate, 0.01f, 1f) * 10f;
        if (Mathf.Abs(zhe - Mathf.Round(zhe)) < 0.05f)
            return $"{Mathf.RoundToInt(zhe)}折";
        return $"{zhe:0.#}折";
    }

    /// <summary>
    /// 解析灯泡 / 火箭按钮下的折扣角标节点：
    ///   HitsBtn/discountobj(discountText) → 灯泡；CompleteBtn/discountobj(discountText) → 火箭。
    /// Inspector 没绑字段时按名兜底，优先 <c>Find("discountobj")</c>，再全子树找同名节点。
    /// </summary>
    private void ResolvePropDiscountMarkRefs()
    {
        if (bulbDiscountMark == null && HitsBtn != null)
            bulbDiscountMark = FindDiscountObj(HitsBtn.transform);
        if (rocketDiscountMark == null && CompleteBtn != null)
            rocketDiscountMark = FindDiscountObj(CompleteBtn.transform);
    }

    private static GameObject FindDiscountObj(Transform buttonRoot)
    {
        if (buttonRoot == null) return null;
        Transform t = buttonRoot.Find("discountobj");
        if (t == null)
        {
            Transform[] all = buttonRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name == "discountobj")
                {
                    t = all[i];
                    break;
                }
            }
        }
        return t != null ? t.gameObject : null;
    }

    private static Text ResolveDiscountText(GameObject discountObj)
    {
        if (discountObj == null) return null;
        Transform t = discountObj.transform.Find("discountText");
        if (t != null)
        {
            Text txt = t.GetComponent<Text>();
            if (txt != null) return txt;
        }
        return discountObj.GetComponentInChildren<Text>(true);
    }

    /// <summary>
    /// 换关 / 重开一局：清本关折扣计时与角标，并通知 ShopManager 清掉未消费的折扣态。
    /// 当日已用次数保留（次数是跨关的日内额度）。
    /// </summary>
    private void ResetPropDiscountState()
    {
        _propDiscountWrongHappened = false;
        _propDiscountWrongIdle = 0f;
        _propDiscountCursorIdle = 0f;
        _propDiscountCursorKey = string.Empty;
        _propDiscountTickAccum = 0f;
        ResetPropDiscountLogState();

        ShopManager shop = ShopManager.shopManager;
        if (shop != null) shop.OnLevelSessionEnd();

        ResolvePropDiscountMarkRefs();
        if (bulbDiscountMark != null) bulbDiscountMark.SetActive(false);
        if (rocketDiscountMark != null) rocketDiscountMark.SetActive(false);
        _bulbDiscountText = null;
        _rocketDiscountText = null;
    }

    /// <summary>取道具持有数量（102 提示灯 / 104 火箭）</summary>
    private static int GetPropCount(int toolId)
    {
        UserData user = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        if (user == null || user.toolInfo == null) return 0;
        return user.toolInfo.TryGetValue(toolId, out ToolInfo info) && info != null ? info.count : 0;
    }

    /// <summary>当前选中词还没填的格子数（玩家肉眼可见的空格）</summary>
    private static int CountPendingBlanks(ChessboardGrid grid)
    {
        if (grid == null || grid.selecteTile == null) return 0;

        List<ChessView> group = grid.GetCurrentSelectGroup2();
        if (group == null || group.Count == 0) return 0;

        int pending = 0;
        for (int i = 0; i < group.Count; i++)
        {
            ChessView view = group[i];
            if (view == null) continue;
            if (view.IsOK || view.CurrState == TileState.Success) continue;
            pending++;
        }
        return pending;
    }
}
