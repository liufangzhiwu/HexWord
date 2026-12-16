using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Middleware;
using Newtonsoft.Json;
using UnityEngine;

public class LimitDataItem
{
    public int id;
    //奖励内容
    public List<List<int>> rewardContent;
    // 蝶蛹收集完后的替换奖励内容（与 rewardContent 一一对应，可能为 null）
    public List<List<int>> alternativeRewardContent;
    //需要的成语数
    public int num;
}


//对应限时奖励配置表中奖励配置批准中的奖励索引表示的类型
public enum LimitRewordType
{
    Coins,Butterfly,Tipstool,AutoComplete,Min5Double,Min15Double,RemoveAds,RemoveDayAds,ReStartTool=8,InfiniteEnergy=9,Resettool,Pupas=11,
    ZenScore=12,GoldLeaf,Energy,HeadIcon,MonthlyGold,MonthlySilver,MonthlyBronze,
}

public class LimitTimeManager : Singleton<LimitTimeManager>
{
    private List<LimitDataItem> limitItems;
    public event Action<string> OnLimitTimeUpdated; // 定义事件
    public event Action<string> OnDailyTimeUpdated; // 定义事件
    public event Action OnLimitTimeBtnUI; // 定义事件
    public LimitDataItem CurlimitData;
    

    public override void Init()
    {
        TextAsset data = AdvancedBundleLoader.SharedInstance.LoadTextFile("gameinfo", "limittime");
        if (data != null)
        {
            ParseLimitItems(data.text);
        }
        else
        {
            Debug.LogError("Failed to load CSV data.");
        }
    }

    public void StartTickTimer()
    {
        CheckLimtEvent();
        GameCoreManager.Instance.StartCoroutine(TickTime());
    }
    
    /// <summary>
    /// 系统是否已解锁
    /// </summary>
    public bool IsOpen()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return false;

        var userData = GameDataManager.Instance.UserData;

        // 条件 1：等级达标（新版本的新用户）—— HexWord 双模式：六边形 / 拼字任一达标即可
        bool isLevelReached = userData.CurrentHexStage >= AppGameSettings.UnlockRequirements.TimeLimitMode
                              || userData.CurrentChessStage >= AppGameSettings.UnlockRequirements.TimeLimitMode;

        // 条件 2：老用户豁免（bug114）
        //   ★ 只能用持久标记。原来读 timerePuzzleid / timePuzzlecount，而这两个字段是"当日限时进度"，
        //   每天 0 点被 UserData.ResetDailyData() 清零（读档时也会触发）→ 升级当天显示解锁、跨天/重启后变回锁定。
        bool isLegacyUnlocked = userData.timeLimitUnlocked;

        return isLevelReached || isLegacyUnlocked;
    }
    
    IEnumerator TickTime()
    {
        var wait = new WaitForSeconds(1f);
        while (true)
        {
            yield return wait;
          
            if (!IsOpen()) continue;
            
            // 假设 logoutTime 是用户的登出时间
            DateTime nDateTime = DateTime.Now;
            DateTime midnight = nDateTime.Date.AddDays(1); // 获取当天的 00:00

            // 计算剩余时间
            TimeSpan timeRemaining = midnight - nDateTime;
        
            // Debug.Log("判断时间："+midnight+" "+timeRemaining);
        
            if (timeRemaining.TotalMinutes >= 0)
            {
                // 如果上次打开时间为空，则初始化为当前时间
                if (string.IsNullOrEmpty(GameDataManager.Instance.UserData.limitOpenTime))
                {
                    GameDataManager.Instance.UserData.limitOpenTime = DateTime.Now.ToString();
                }
                else
                {
                    // 解析上次打开时间
                    DateTime lastTime = DateTime.Parse(GameDataManager.Instance.UserData.limitOpenTime);
    
                    // Debug.Log("判断时间： 上次开启时间"+lastTime+"  今天： "+DateTime.Today);
                    
                    // 判断上次打开日期与今天是否为同一天
                    if (lastTime.Date != DateTime.Today)
                    {
                        // 不是同一天，执行每日重置逻辑
                        GameDataManager.Instance.UserData.CheckResetDailyTime();
                        // 重置后，将上次打开时间更新为当前时间
                        CheckLimtEvent();
                    }
                }
                string time = UIUtilities.FormatTimeRemaining(timeRemaining);
                OnLimitTimeUpdated?.Invoke(time); // 触发事件，通知所有订阅者
                OnDailyTimeUpdated?.Invoke(time); // 触发事件，通知所有订阅者
            }
        }
    }
 
    
    /// <summary>
    /// 领取当前阶段奖励，处理溢出词数结转到下一阶段。
    /// ★ 注意：本方法内部会调 AdvanceStageAfterClaim() 推进阶段，**不要**在调用它之前
    ///   再手动 AdvanceStageAfterClaim()——那样在有溢出词数时 id 会一次跳两段，
    ///   中间那段灯笼不会点亮、奖励也发不出去（2026-11-24 修限时活动跳格 bug 时的定位结论）。
    ///   限时活动界面（LimitTimeScreen）现在统一用 AdvanceStageAfterClaim() 单点推进。
    /// </summary>
    public void ClaimCurrentReward()
    {
        if (CurlimitData == null) return;
        var userData = GameDataManager.Instance.UserData;
        int currentStage = userData.timerePuzzleid;
        int totalBefore = 0;
        // 计算之前所有阶段的总需求
        for (int i = 0; i < currentStage; i++)
        {
            var item = GetLimitItem(i);
            if (item != null) totalBefore += item.num;
        }
        // 当前阶段的需求
        int currentNeed = CurlimitData.num;
        // 当前已完成的词数（基于累计值）
        int totalDone = userData.timePuzzlecount;
        int completed = totalDone - totalBefore;
        if (completed >= currentNeed)
        {
            int overflow = completed - currentNeed;
            // 将完成数截断到本阶段满额
            userData.timePuzzlecount = totalBefore + currentNeed;
            // 保存溢出词数，在下一阶段生效
            userData.timePuzzlecount += overflow;
            // 递增阶段（最后一段 → 幸运循环，见 AdvanceStageAfterClaim）
            AdvanceStageAfterClaim();
        }
        // 刷新UI
        UpdateLimitTimeBtnUI();
    }

    #region 幸运循环（最后一个灯笼无尽循环）

    /// <summary>限时活动最后一段（“幸运循环”段）的配置 id；配置为空时返回 -1。</summary>
    public int GetLastLimitId()
    {
        if (limitItems == null || limitItems.Count == 0) return -1;
        return limitItems[limitItems.Count - 1].id;
    }

    /// <summary>当前是否处在最后一段（幸运循环段）。</summary>
    public bool IsLastLimitStage()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return false;
        int lastId = GetLastLimitId();
        return lastId >= 0 && GameDataManager.Instance.UserData.timerePuzzleid >= lastId;
    }

    /// <summary>幸运循环是否已开启（最后一段至少完成过一次；开启后最后一个灯笼循环可领）。</summary>
    public bool IsLuckyLoop()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return false;
        return GameDataManager.Instance.UserData.luckyLoopEntered && IsLastLimitStage();
    }

    /// <summary>最后一段之前所有阶段的需求总和（幸运循环每轮进度归零的基准值）。</summary>
    public int GetWordsBeforeLastStage()
    {
        int lastId = GetLastLimitId();
        int total = 0;
        for (int i = 0; i < lastId; i++)
        {
            var item = GetLimitItem(i);
            if (item != null) total += item.num;
        }
        return total;
    }

    /// <summary>
    /// 进入 / 继续幸运循环：
    ///   1. timerePuzzleid 固定在最后一段（不再自增 → IsComplete() 不会成立，活动页不会“领完”）；
    ///   2. timePuzzlecount 回到最后一段起点 → 灯笼回到待完成状态，进度条从 0 重新走；
    ///   3. 置 luckyLoopEntered → 最后一个灯笼显示“幸运循环”，且不显示打勾。
    /// ★ 这里会丢弃溢出词数：最后一段本身可以无限重复，若把溢出结转进来会出现“瞬间连领多次”的刷奖励漏洞。
    /// </summary>
    public void EnterLuckyLoop()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return;
        int lastId = GetLastLimitId();
        if (lastId < 0) return;

        var userData = GameDataManager.Instance.UserData;
        userData.luckyLoopEntered = true;
        userData.timerePuzzleid = lastId;
        userData.timePuzzlecount = GetWordsBeforeLastStage();
        CurlimitData = GetLimitItem(lastId);

        Debug.Log($"[LimitTime] 进入幸运循环：stage={lastId} base={userData.timePuzzlecount} need={CurlimitData?.num}");
        UpdateLimitTimeBtnUI();
    }

    /// <summary>
    /// 领取完当前段后推进阶段。
    /// 普通段 → 走原来的 UpdateLImitid；最后一段 → 进入幸运循环（不推进 id，进度清零）。
    /// </summary>
    public void AdvanceStageAfterClaim()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return;

        if (IsLastLimitStage())
        {
            EnterLuckyLoop();
            return;
        }

        var userData = GameDataManager.Instance.UserData;
        userData.UpdateLImitid();
        CurlimitData = GetLimitItem(userData.timerePuzzleid);
    }

    /// <summary>
    /// 老存档兼容：上一版本把最后一段也当成普通段推进，领完最后一段后 timerePuzzleid 会越过最后一段（如 12）。
    /// 这种存档直接归位到最后一段的幸运循环，避免活动页出现“没有任何可领阶段”的空状态。
    /// </summary>
    public void EnsureEndlessState()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return;
        if (limitItems == null || limitItems.Count == 0) return;

        int lastId = GetLastLimitId();
        var userData = GameDataManager.Instance.UserData;
        if (userData.timerePuzzleid <= lastId) return;

        userData.timerePuzzleid = lastId;
        userData.timePuzzlecount = GetWordsBeforeLastStage();
        userData.luckyLoopEntered = true;
        CurlimitData = GetLimitItem(lastId);
        Debug.Log($"[LimitTime] 老存档迁移到幸运循环：stage={lastId}");
    }

    #endregion
    
    // <summary>
    /// 根据蝶蛹是否收集满，返回应使用的奖励列表
    /// </summary>
    public List<List<int>> GetEffectiveRewards(LimitDataItem item)
    {
        if (item == null) return null;
        bool pupaFull = ButterfliesManager.Instance.IsPupaSufficientForAllRemaining(); // 蛹足够时就替换
        if (!pupaFull || item.alternativeRewardContent == null)
            return item.rewardContent;

        // 蝶蛹已满且有替代配置：逐项替换，没有替代的保留原奖励
        var result = new List<List<int>>();
        for (int i = 0; i < item.rewardContent.Count; i++)
        {
            result.Add(item.alternativeRewardContent[i] ?? item.rewardContent[i]);
        }
        return result;
    }
    
    private void CheckLimtEvent()
    {
        if (!IsOpen()) return;
        
        if (GameDataManager.Instance.UserData.isDayEnterLimint)
        {      
            AnalyticMgr.ActivityBegin("限时活动");
            GameDataManager.Instance.UserData.EveryDayOpenLimit();
        }
    }
    
    void ParseLimitItems(string data)
    {
        // 将 CSV 数据转换为 JSON 格式
        ConvertCSVToJSON(data);

        // 现在limitItems列表中包含所有商品
        // Debug.Log("Limit items loaded: " + limitItems.Count);
    }
    
    /// <summary>
    /// 获取当前连词数量
    /// </summary>
    /// <returns></returns>
    public int GetCurWordCount()
    {
        if (!IsOpen()) return 0;
        EnsureEndlessState();   // 老存档（已越过最后一段）先归位到幸运循环

        int needword = 0;
        for (int i = 0; i <= GameDataManager.Instance.UserData.timerePuzzleid; i++)
        {
            LimitDataItem TemplimitData=GetLimitItem(i);
            if (TemplimitData != null)
            {
                if (i == GameDataManager.Instance.UserData.timerePuzzleid)
                {
                    CurlimitData = TemplimitData;
                    if (GameDataManager.Instance.UserData.timePuzzlecount >= needword + CurlimitData.num)
                        return CurlimitData.num;
                    if (GameDataManager.Instance.UserData.timePuzzlecount - needword < 0)
                    {
                        int count=needword - GameDataManager.Instance.UserData.timePuzzlecount;
                        int value = CurlimitData.num - count;
                        
                        GameDataManager.Instance.UserData.timePuzzlecount=needword+value;
                        return value;
                    }
                    else
                    {
                        return GameDataManager.Instance.UserData.timePuzzlecount - needword;
                    }
                }
                needword += TemplimitData.num;
            }         
        }

        return 0;
    }

    private void ConvertCSVToJSON(string data)
    {
        List<LimitDataItem> items = new List<LimitDataItem>();
        string[] lines = data.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);

        for (int i = 2; i < lines.Length; i++) // 跳过标题行
        {
            string[] fields = lines[i].Split(',');
            if (fields.Length >= 3)
            {
                int id = int.Parse(fields[0].Trim());

                List<List<int>> normalRewards = new List<List<int>>();
                List<List<int>> alternativeRewards = new List<List<int>>();

                string[] groups = fields[1].Split('#');
                foreach (string group in groups)
                {
                    // 按 '_' 分割原始奖励和替换奖励
                    string[] parts = group.Split('_');
                    string normalPart = parts[0];
                    string alternativePart = parts.Length > 1 ? parts[1] : null;

                    // 解析正常奖励
                    normalRewards.Add(ParseNumbers(normalPart));
                    // 解析替换奖励（如果有）
                    alternativeRewards.Add(alternativePart != null ? ParseNumbers(alternativePart) : null);
                }

                int count = int.Parse(fields[2].Trim());

                LimitDataItem item = new LimitDataItem
                {
                    id = id,
                    rewardContent = normalRewards,
                    alternativeRewardContent = alternativeRewards.Any(r => r != null) ? alternativeRewards : null, // 只有存在替换时才赋值
                    num = count
                };
                items.Add(item);
            }
        }
        limitItems = items;
    }
    
    // 辅助方法：解析 "1;2;3" 为 List<int>
    private List<int> ParseNumbers(string str)
    {
        List<int> numbers = new List<int>();
        string[] parts = str.Split(';');
        foreach (string part in parts)
        {
            if (int.TryParse(part, out int num))
                numbers.Add(num);
        }
        return numbers;
    }


    public List<LimitDataItem> GetLimitItems()
    {
        return limitItems;
    }

    /// <summary>
    /// 限时奖励是否领取完成
    /// </summary>
    /// <returns></returns>
    public bool IsComplete()
    {
        if (!IsOpen()) return false;
        
        if(GameDataManager.Instance==null) return false;

        // 配置表没加载出来时按「已结束」处理，避免后面取 .Count 空引用
        if (limitItems == null) return true;

        return GameDataManager.Instance.UserData.timerePuzzleid>limitItems.Count;
    }
    
    /// <summary>
    /// 限时奖励是否可以领取
    /// </summary>
    /// <returns></returns>
    public bool IsClaim()
    {
        if (!IsOpen()) return false;
        int wordCount = GetCurWordCount();
        if (CurlimitData == null) return false;
        return wordCount>=CurlimitData.num;
    }

    /// <summary>
    /// 限时活动翻倍时间是否可以显示
    /// </summary>
    /// <param name="num"></param>
    /// <returns></returns>
    public bool LimitTimeCanShow()
    {
        if (!string.IsNullOrEmpty(GameDataManager.Instance.UserData.limitEndTime))
        {
            DateTime endTime = DateTime.Parse(GameDataManager.Instance.UserData.limitEndTime);
            if (endTime > DateTime.Now)
            {
                return true;
            }
        }
        return false;
    }

    public void UpdateLimitTimeBtnUI()
    {
        OnLimitTimeBtnUI?.Invoke();
    }

    /// <summary>
    /// 最近一次 UpdateLimitProgress 之前，当前段已完成的进度（0~1）。
    /// 供 LimitTimeScreen 进度条从「更新前的值」起播、再推进到「现在的进度」，避免进度条回退。
    /// -1 表示没有待消费的更新前进度。
    /// </summary>
    private float _progressBeforeLastUpdate = -1f;
    /// <summary>记录「更新前进度」时所在的阶段 id，防止跨段误用</summary>
    private int _progressBeforeUpdateStage = -1;

    public void UpdateLimitProgress(int value)
    {
        if (!IsOpen()) return;

        // ★ 先记下更新前的本段进度：结算页加词后活动页打开时，进度条要「旧值 → 新值」正向推进，
        //   不能从上次残留的高进度回退到现在的低进度。
        int stageId = GameDataManager.Instance.UserData.timerePuzzleid;
        int wordBefore = GetCurWordCount();   // 同时同步 CurlimitData
        LimitDataItem dataBefore = CurlimitData ?? EnsureCurLimitData();
        if (value > 0 && dataBefore != null && dataBefore.num > 0)
        {
            _progressBeforeLastUpdate = Mathf.Clamp01((float)wordBefore / dataBefore.num);
            _progressBeforeUpdateStage = stageId;
        }
        else
        {
            _progressBeforeLastUpdate = -1f;
            _progressBeforeUpdateStage = -1;
        }

        GameDataManager.Instance.UserData.timePuzzlecount += value;
    }

    /// <summary>
    /// 取出「更新前的进度」供进度条作初始值（只消费一次）。
    /// 无记录 / 阶段不匹配 / 旧值反而大于当前进度时，返回 currentProgress（直接停在当前进度，不回退）。
    /// </summary>
    public float ConsumeProgressBeforeLastUpdate(int currentStageId, float currentProgress)
    {
        float result = currentProgress;
        if (_progressBeforeLastUpdate >= 0f
            && _progressBeforeUpdateStage == currentStageId
            && _progressBeforeLastUpdate <= currentProgress)
        {
            result = _progressBeforeLastUpdate;
        }
        _progressBeforeLastUpdate = -1f;
        _progressBeforeUpdateStage = -1;
        return Mathf.Clamp(result, 0f, Mathf.Clamp01(currentProgress));
    }
    
    /// <summary>
    /// 获取限时活动翻倍时间剩余分钟
    /// </summary>
    /// <param name="num"></param>
    /// <returns></returns>
    public int GetLimitWordMinTime()
    {
        DateTime endtime = DateTime.Parse(GameDataManager.Instance.UserData.limitEndTime);
        if (endtime > DateTime.Now)
        {
            TimeSpan timeSpan = endtime - DateTime.Now;
            return (int)Math.Ceiling(timeSpan.TotalMinutes);
        }
        
        return 0;
    }

    /// <summary>
    /// 兜底获取当前阶段的限时活动配置。
    /// ★ CurlimitData 只在 GetCurWordCount()/ClaimCurrentReward() 里才会被赋值：
    ///   - 活动未开放（IsOpen()==false）时 GetCurWordCount 直接 return 0，不会赋值；
    ///   - ClaimCurrentReward 领完最后一段后 GetLimitItem 可能返回 null，也会把它写成 null。
    ///   这两条路径都会让结算页拿到 null 的 CurlimitData，直接取 .num 就是空引用。
    ///   这里按玩家当前阶段 id 重新取一次配置，取不到返回 null，由调用方判空。
    /// </summary>
    public LimitDataItem EnsureCurLimitData()
    {
        if (CurlimitData != null) return CurlimitData;
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return null;

        CurlimitData = GetLimitItem(GameDataManager.Instance.UserData.timerePuzzleid);
        return CurlimitData;
    }

    public LimitDataItem GetLimitItem(int limitItemID)
    {
        if (limitItems == null) return null;
        foreach (var limitItem in limitItems)
        {
            if (limitItem.id == limitItemID)
            {
                return limitItem;
            }
        }
        return null;
    }
}