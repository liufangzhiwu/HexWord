using System.Collections.Generic;
using UnityEngine;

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
    [SerializeField] private GameObject bulbDiscountMark;    // 灯泡按钮上的折扣角标
    [SerializeField] private GameObject rocketDiscountMark;  // 火箭按钮上的折扣角标

    /// <summary>灯泡折扣判定阈值：答错后等待秒数</summary>
    private const float BulbDiscountWaitSeconds = 6f;
    /// <summary>火箭折扣判定阈值：光标停留秒数</summary>
    private const float RocketDiscountWaitSeconds = 3f;
    /// <summary>火箭折扣判定阈值：当前词待填空格数下限</summary>
    private const int RocketDiscountMinBlanks = 3;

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
        if (!string.Equals(currentKey, _propDiscountCursorKey))
        {
            _propDiscountCursorKey = currentKey;
            _propDiscountCursorIdle = 0f;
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
        if (_propDiscountWrongIdle >= BulbDiscountWaitSeconds
            && shop.TryTriggerBulbDiscount(stageId,
                Mathf.FloorToInt(_propDiscountWrongIdle), remainingWords, bulbCount))
        {
            _propDiscountWrongHappened = false;   // 本次机会已用掉，下一次答错重新计时
            _propDiscountWrongIdle = 0f;
            _propDiscountCursorIdle = 0f;         // 避免紧接着又判火箭
            bulbFired = true;
        }

        // ④ 灯泡没出，再判火箭
        if (!bulbFired
            && _propDiscountCursorIdle >= RocketDiscountWaitSeconds
            && blanks >= RocketDiscountMinBlanks
            && shop.TryTriggerRocketDiscount(stageId,
                Mathf.FloorToInt(_propDiscountCursorIdle), blanks, rocketCount))
        {
            _propDiscountCursorIdle = 0f;
        }

        RefreshPropDiscountMarks();
    }

    /// <summary>刷新灯泡 / 火箭按钮上的折扣角标（只在状态变化时写 active，避免每帧刷 UGUI）</summary>
    private void RefreshPropDiscountMarks()
    {
        ShopManager shop = ShopManager.shopManager;
        bool bulb = shop != null && shop.IsBulbDiscountShowing;
        bool rocket = shop != null && shop.IsRocketDiscountShowing;

        if (bulbDiscountMark != null && bulbDiscountMark.activeSelf != bulb)
            bulbDiscountMark.SetActive(bulb);
        if (rocketDiscountMark != null && rocketDiscountMark.activeSelf != rocket)
            rocketDiscountMark.SetActive(rocket);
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

        ShopManager shop = ShopManager.shopManager;
        if (shop != null) shop.OnLevelSessionEnd();

        if (bulbDiscountMark != null) bulbDiscountMark.SetActive(false);
        if (rocketDiscountMark != null) rocketDiscountMark.SetActive(false);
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
