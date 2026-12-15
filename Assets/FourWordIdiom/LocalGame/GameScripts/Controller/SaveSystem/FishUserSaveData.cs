using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

public class FishAISaveData
{
    public int aiid;
    public string ainame;
    public int ailevel;
    public int Puzzleprogress;
    /// <summary>
    /// AI进度所用时长
    /// </summary>
    public int updatePuzzleusetime;
    /// <summary>
    /// 是否已经领取奖励
    /// </summary>
    public bool iscliam;
    /// <summary>
    /// 是否已经领取奖励
    /// </summary>
    public int rank;

    /// <summary>
    /// 能力系数 A（配置表 Ability，值越大机器人越快）
    /// </summary>
    public float ability;
    /// <summary>
    /// 懈怠系数 L：每次判定不通关 +0.5，通关后清零
    /// </summary>
    public float laxity;
    /// <summary>
    /// 到达终点的先后序号（1=第一个到，0=未到达）。第三名产生即回合结束。
    /// </summary>
    public int finishOrder;

    // ============ 绝对时间线（2026-12-15 补充需求）============
    /// <summary>机器人到终点总时间 T = a × 时间系数 × 10（秒）</summary>
    public float targetFinishSeconds;
    /// <summary>把总时间随机分成的 10 段时间点（累计秒，相对 roundstarttime），每段≥40s；长度=10</summary>
    public List<float> segmentDeadlines = new List<float>();
    /// <summary>已完成的时间线段数（0~10），决定当前进度 = segmentIndex × 目标词量/10</summary>
    public int segmentIndex;

    /// <summary>
    /// 更新竞赛活动进度
    /// </summary>
    public void UpdateFishProgress(int progress)
    {
        Puzzleprogress += progress;
        ailevel++;
        if(Puzzleprogress>=AppGameSettings.FishTargetWordCount)
            Puzzleprogress = AppGameSettings.FishTargetWordCount;
    }

    /// <summary>
    /// 按本轮目标词量写入进度（新模拟器用：直接给绝对值并截断，不再依赖全局静态目标）
    /// </summary>
    public void SetProgress(int value, int target)
    {
        if (target <= 0) target = 1;
        Puzzleprogress = Mathf.Clamp(value, 0, target);
    }

    public void UpdatePassLvTime(int second)
    {
        updatePuzzleusetime=second;
    }
}

public class FishUserSaveData
{
    public int Puzzleprogress;
    /// <summary>
    /// 竞速活动开启时间
    /// </summary>
    public string opentime;
    /// <summary>
    /// 竞速活动关闭时间
    /// </summary>
    public string cloestime;
    /// <summary>
    /// 回合开始时间
    /// </summary>
    public string roundstarttime;
    /// <summary>
    /// 是否已经领取奖励
    /// </summary>
    public bool iscliam;
    /// <summary>
    /// 当前回合是否结束
    /// </summary>
    public bool isRoundOver;
    /// <summary>
    /// 是否已经领取奖励
    /// </summary>
    public int rank;
    /// <summary>
    /// 玩家到达终点的先后序号（1=第一个到，0=未到达）。
    /// ★ AI 的到达顺序记在 FishAISaveData.finishOrder；玩家原先没有这个字段，
    ///   导致名次只能按"已跑词量 + 并列时玩家优先"硬排 —— 玩家只要打满就恒为第 1。
    /// ★ 名次 ≠ 晋级：没跑完目标词量的 AI 仍可能排在 2/3 名，
    ///   晋级标识由 FishRankInfo.Reached + IsQualified 共同判定，不看名次就发。
    /// </summary>
    public int playerFinishOrder;
    /// <summary>
    /// 当前轮次
    /// </summary>
    public int curround;
    /// <summary>
    /// 回合比赛用时
    /// </summary>
    public int updatePuzzleusetime;
    /// <summary>
    /// 比赛次数
    /// </summary>
    public int matchCount;
    /// <summary>
    /// ai竞速数据
    /// </summary>
    public List<FishAISaveData> aiSaveDatas=new List<FishAISaveData>();

    // ================= 新竞速模拟（概率模型）所需状态 =================

    /// <summary>上次进度刷新时间点 t_i；为空表示本轮还没刷新过（首次用 roundstarttime 当 t0）</summary>
    public string lastRefreshTime;
    /// <summary>最近 9 关的答词速度采样（秒/词 = 通关时长÷词量，数值越小越快），中位数即 V'</summary>
    public List<float> speedSamples = new List<float>();
    /// <summary>
    /// 最近 9 关的通关时长采样（秒），中位数即「平均通关值 a」（2026-12-15 补充需求）。
    /// 与 speedSamples 同步采集，但口径不同：这里只记完整通关耗时，用于机器人到终点时间 T=a×时间系数×10。
    /// </summary>
    public List<float> clearTimeSamples = new List<float>();
    /// <summary>
    /// 速度采样单位版本：0=旧口径「词/秒」（历史存档），1=新口径「秒/词」。
    /// 读档时若为 0，会把 speedSamples 逐项取倒数转为秒/词并存档一次，避免语义反转导致 AI 冲线。
    /// </summary>
    public int speedSampleUnit;
    /// <summary>宽容系数 Z，初始 1；刷新为通关节点时，玩家每用一个道具扣一次</summary>
    public float toleranceZ = 1f;
    /// <summary>已消耗但尚未结算进 Z 的道具扣减（下一次通关节点刷新时统一扣除）</summary>
    public float pendingToolPenalty;
    /// <summary>本次刷新累计的玩家通关词量 S（>0 表示本次刷新是通关节点）</summary>
    public int pendingPassWords;
    /// <summary>本局是否晋级（领奖后据此决定是否弹下一阶段）</summary>
    public bool advanced;

    /// <summary>
    /// 已完成「加入 + 假匹配」、但还没在 DashCompetition 点「开始」。
    /// 用于入口路由：此时 roundstarttime 仍为空，但不应再走 CompetitionStart 重新匹配，
    /// 直接进 DashCompetition 让玩家点开始。点开始(OpenRoundTime)/结算(ResetFishData)时清掉。
    /// </summary>
    public bool hasMatched;

    /// <summary>
    /// 本局结算是否已计入锦鲤成就（晋级 → Speed 组，完赛 → Dragon 组）。
    /// 结算面板每次进入都会重算 IsQualified，靠这个标记保证一局只累加一次；
    /// ★ 只在 OpenRoundTime（开新一局）重置，ResetFishData 不重置：
    ///   否则同一局结算面板复用/重开时会重复计数。
    /// </summary>
    public bool achieveCounted;

    /// <summary>
    /// 从主页/结算点竞速入口时是否需要先走「开始弹窗 + 假匹配」。
    /// 只有「既没开局、也没匹配过」才需要匹配；已匹配待开始或已开局都直接进 DashCompetition。
    /// </summary>
    public bool NeedMatchOnEntry()
    {
        return string.IsNullOrEmpty(roundstarttime) && !hasMatched;
    }

    /// <summary>
    /// 最近 9 关速度采样（中位数 V'）。数据不足返回 0，由调用方兜底。
    /// </summary>
    public float GetMedianSpeed()
    {
        if (speedSamples == null || speedSamples.Count == 0) return 0f;
        var sorted = new List<float>(speedSamples);
        sorted.Sort();
        int mid = sorted.Count / 2;
        if (sorted.Count % 2 == 1) return sorted[mid];
        return (sorted[mid - 1] + sorted[mid]) * 0.5f;
    }

    /// <summary>最近 9 关通关时长采样的中位数（秒），数据不足返回 0，由调用方兜底默认 180s</summary>
    public float GetMedianClearTime()
    {
        if (clearTimeSamples == null || clearTimeSamples.Count == 0) return 0f;
        var sorted = new List<float>(clearTimeSamples);
        sorted.Sort();
        int mid = sorted.Count / 2;
        if (sorted.Count % 2 == 1) return sorted[mid];
        return (sorted[mid - 1] + sorted[mid]) * 0.5f;
    }

    /// <summary>追加一次答词速度采样（秒/词），只保留最近 9 条</summary>
    public void AddSpeedSample(float secondsPerWord)
    {
        if (secondsPerWord <= 0f || float.IsNaN(secondsPerWord) || float.IsInfinity(secondsPerWord)) return;
        if (speedSamples == null) speedSamples = new List<float>();
        speedSamples.Add(secondsPerWord);
        while (speedSamples.Count > 9)
        {
            speedSamples.RemoveAt(0);
        }
        speedSampleUnit = 1; // 新写入一律按新口径
    }

    /// <summary>追加一次通关时长采样（秒），只保留最近 9 条（用于求平均通关值 a）</summary>
    public void AddClearTimeSample(float seconds)
    {
        if (seconds <= 0f || float.IsNaN(seconds) || float.IsInfinity(seconds)) return;
        if (clearTimeSamples == null) clearTimeSamples = new List<float>();
        clearTimeSamples.Add(seconds);
        while (clearTimeSamples.Count > 9)
        {
            clearTimeSamples.RemoveAt(0);
        }
    }

    /// <summary>
    /// GM：把最近 9 关速度采样全部写成同一个值（秒/词），使中位数 V' 恒等于该值。
    /// 用于调试竞速：固定玩家速度后，AI 推进用到的 V 参数完全可控；
    /// 采样数是 9（奇数），所以中位数就是这一个值，不受排序影响。
    /// </summary>
    public void SetAllSpeedSamples(float secondsPerWord)
    {
        if (secondsPerWord <= 0f || float.IsNaN(secondsPerWord) || float.IsInfinity(secondsPerWord)) return;
        if (speedSamples == null) speedSamples = new List<float>();
        speedSamples.Clear();
        for (int i = 0; i < 9; i++) speedSamples.Add(secondsPerWord);
        speedSampleUnit = 1;
    }

    /// <summary>
    /// GM：把最近 9 关通关时长采样全部写成同一个值（秒），使中位数「平均通关值 a」恒等于该值。
    /// 采样数是 9（奇数），中位数就是这一个值；机器人时间线 T = a × 时间系数 × 10 随之固定。
    /// </summary>
    public void SetAllClearTimeSamples(float seconds)
    {
        if (seconds <= 0f || float.IsNaN(seconds) || float.IsInfinity(seconds)) return;
        if (clearTimeSamples == null) clearTimeSamples = new List<float>();
        clearTimeSamples.Clear();
        for (int i = 0; i < 9; i++) clearTimeSamples.Add(seconds);
    }

    /// <summary>
    /// 读档口径迁移：旧存档 speedSamples 为「词/秒」（unit=0），逐项取倒数转成「秒/词」。
    /// 9 条为奇数，逐项倒数后的中位数 = 旧中位数的倒数，数值行为完全等价。
    /// 迁移后置 unit=1，由调用方存档，避免下次读档重复取倒数。
    /// </summary>
    public void MigrateSpeedUnitIfNeeded()
    {
        if (speedSampleUnit == 1) return;
        if (speedSamples != null)
        {
            for (int i = 0; i < speedSamples.Count; i++)
            {
                float old = speedSamples[i];
                speedSamples[i] = old > 0f ? 1f / old : 3.03f; // 缺省 3.03 秒/词
            }
        }
        speedSampleUnit = 1;
    }
    
    public string Getfilepath
    {
        get
        {
            return Path.Combine(Application.persistentDataPath, "FishUserSaveData.json");
        }
    }
    
       /// <summary>
    /// 首次启动游戏数据初始化
    /// </summary>
    public void InitData()
    {
        Puzzleprogress = 0;
        opentime = "";
        cloestime = "";
        roundstarttime = "";
        iscliam = false;
        isRoundOver = false;
        rank = 0;
        playerFinishOrder = 0;
        curround = 1;
        matchCount = 0;
        aiSaveDatas = new List<FishAISaveData>();
        lastRefreshTime = "";
        speedSamples = new List<float>();
        clearTimeSamples = new List<float>();
        speedSampleUnit = 1; // 全新数据按新口径「秒/词」
        toleranceZ = 1f;
        pendingToolPenalty = 0f;
        pendingPassWords = 0;
        advanced = false;
        hasMatched = false;
        achieveCounted = false;
    }
       
    /// <summary>
    /// 初始化保存的数据
    /// </summary>
    /// <param name="user"></param>
    public void InitData(FishUserSaveData fishUserSaveData)
    {
        Puzzleprogress = fishUserSaveData.Puzzleprogress;
        opentime = fishUserSaveData.opentime;
        cloestime = fishUserSaveData.cloestime;
        roundstarttime = fishUserSaveData.roundstarttime;
        iscliam = fishUserSaveData.iscliam;
        isRoundOver = fishUserSaveData.isRoundOver;
        rank = fishUserSaveData.rank;
        playerFinishOrder = fishUserSaveData.playerFinishOrder;
        curround = fishUserSaveData.curround;
        matchCount = fishUserSaveData.matchCount;
        // ★ 判空必须判断来源数据（老版本 JSON 可能显式 "aiSaveDatas": null），否则 new List<>(null) 抛异常导致整档被重置
        aiSaveDatas = fishUserSaveData.aiSaveDatas != null
            ? new List<FishAISaveData>(fishUserSaveData.aiSaveDatas)
            : new List<FishAISaveData>();

        // 新字段兼容：老存档没有这些字段，反序列化后可能为 null / 0
        lastRefreshTime = fishUserSaveData.lastRefreshTime ?? "";
        // ★ 速度采样口径迁移：先拷贝 unit 与样本，再把旧「词/秒」逐项取倒数转成「秒/词」，
        //   防止老测试存档语义反转导致 AI 瞬间冲线。迁移结果由调用方存档持久化。
        speedSampleUnit = fishUserSaveData.speedSampleUnit;
        speedSamples = fishUserSaveData.speedSamples != null
            ? new List<float>(fishUserSaveData.speedSamples)
            : new List<float>();
        clearTimeSamples = fishUserSaveData.clearTimeSamples != null
            ? new List<float>(fishUserSaveData.clearTimeSamples)
            : new List<float>();
        MigrateSpeedUnitIfNeeded();
        toleranceZ = fishUserSaveData.toleranceZ > 0f ? fishUserSaveData.toleranceZ : 1f;
        pendingToolPenalty = fishUserSaveData.pendingToolPenalty;
        pendingPassWords = fishUserSaveData.pendingPassWords;
        advanced = fishUserSaveData.advanced;
        hasMatched = fishUserSaveData.hasMatched;
        achieveCounted = fishUserSaveData.achieveCounted;

        if (curround <= 0) curround = 1;
        if (curround > FishInfoController.RoundCount) curround = FishInfoController.RoundCount;
    }

    public void OpenRoundTime()
    {
        roundstarttime=DateTime.Now.ToString();
        
        Puzzleprogress=0;
        rank = 0;
        playerFinishOrder = 0;
        matchCount++;
        iscliam = false;
        isRoundOver = false;
        updatePuzzleusetime = 0;
        // 新一局：刷新计时、宽容系数、道具扣减、本次通关词量全部重置
        lastRefreshTime = "";
        toleranceZ = 1f;
        pendingToolPenalty = 0f;
        pendingPassWords = 0;
        advanced = false;
        hasMatched = false; // 已点「开始」→ 清除「已匹配待开始」标记
        achieveCounted = false; // 新一局开始，本局成就计数标记归零
        // ★ 不再清空 aiSaveDatas：4 个 AI 对手已在「加入 + 假匹配」进入面板时
        //   （DashCompetition.CrateFishAIItem → GetRoundFishaiSaveItems）匹配好并写入本列表，
        //   且已绑定到面板上的 fishItems。点「开始」只是正式起跑，不应重新刷新机器人
        //   （否则昵称 / 能力 / 关卡会在开局瞬间再变一次，与面板已展示的对手也对不上）。
        //   AI 数据的清空 / 重建统一收敛到结算 ResetFishData（下一轮加入时重新匹配）。
    }
    
    /// <summary>
    /// 重置回合结束竞速数据
    /// </summary>
    public void ResetFishData()
    {
        roundstarttime="";
        isRoundOver = false;
        iscliam = false;
        if (aiSaveDatas != null) aiSaveDatas.Clear();
        rank = 0;
        playerFinishOrder = 0;
        updatePuzzleusetime = 0;
        lastRefreshTime = "";
        toleranceZ = 1f;
        pendingToolPenalty = 0f;
        pendingPassWords = 0;
        hasMatched = false; // 结算/失败重置 → 下次点入口需重新匹配
    }
   
    
    /// <summary>
    /// 加载数据
    /// ★ 升级兼容加固：任何读档失败分支先备份原始文件再重置，避免进度被静默清零且无法恢复；
    ///   解密失败时尝试按明文 JSON 解析（兼容老版本未加密存档）。
    /// </summary>
    public void LoadData()
    {
        string filePath = Getfilepath;

        try
        {
            if (!File.Exists(filePath))
            {
                Debug.LogWarning("竞速存档不存在, 使用默认数据: " + filePath);
                InitData();
                return;
            }

            string Dejson = File.ReadAllText(filePath, System.Text.Encoding.UTF8);
            string json = SecurityProvider.RestoreData(Dejson); //解密

            // 解密失败（返回空串）时，兼容老版本未加密的明文存档
            if (string.IsNullOrEmpty(json) && !string.IsNullOrEmpty(Dejson))
            {
                Debug.LogWarning("[FishUserSave] 解密失败，尝试按明文 JSON 解析（老版本兼容）");
                json = Dejson;
            }

            Debug.Log("竞速数据加载: 路径=" + filePath + " 解密后=" + json);
            if (!IsValidJson(json))
            {
                // 失败前先保留原始文件，防止后续 SaveData() 覆盖导致进度永久丢失
                BackupCorruptFile(filePath, "invalid");
                Debug.LogError("竞速存档 JSON 格式错误，已备份原文件并重置: " + json);
                InitData();
                return;
            }

            FishUserSaveData fishUser = JsonConvert.DeserializeObject<FishUserSaveData>(json);
            if (fishUser == null || fishUser.curround <= 0)
            {
                BackupCorruptFile(filePath, "baddata");
                Debug.LogError("竞速存档数据异常(curround=" + (fishUser?.curround ?? -1) + ")，已备份原文件并重置");
                InitData();
                return;
            }

            bool speedUnitMigrated = fishUser.speedSampleUnit != 1; // 旧口径词/秒 → 已在 InitData 内转为秒/词
            InitData(fishUser);
            if (speedUnitMigrated)
            {
                // 固化迁移结果，避免下次读档重复转换；迁移本身幂等，即使不落盘也不会累积误差
                SaveData();
                Debug.Log("[Fish] 速度采样口径已迁移：词/秒 → 秒/词（逐项取倒数），并已存档");
            }
            Debug.Log("竞速数据已加载: curround=" + fishUser.curround + " progress=" + fishUser.Puzzleprogress);
        }
        catch (Exception e)
        {
            BackupCorruptFile(filePath, "exception");
            Debug.LogError("竞速数据加载失败，已备份原文件并重置: " + e);
            InitData();
        }
    }

    /// <summary>
    /// 读档失败时把原始存档复制一份留底，避免被下一次 SaveData() 覆盖后无法追回。
    /// </summary>
    private void BackupCorruptFile(string filePath, string reason)
    {
        try
        {
            if (!File.Exists(filePath)) return;
            string bak = filePath + "." + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "." + reason + ".bak";
            File.Copy(filePath, bak, true);
            Debug.LogWarning("[FishUserSave] 已备份异常存档: " + bak);
        }
        catch (Exception ex)
        {
            Debug.LogError("[FishUserSave] 备份异常存档失败: " + ex);
        }
    }
    
    public bool IsValidJson(string json)
    {
        try
        {
            // 尝试解析 JSON 数据，若格式错误会抛出异常
            JToken.Parse(json);
            return true; // JSON 格式正确
        }
        catch (JsonException)
        {
            return false; // JSON 格式错误
        }
    }

    /// <summary>
    /// 更新竞赛活动进度
    /// </summary>
    public void UpdateFishProgress(int progress)
    {
        if(string.IsNullOrEmpty(roundstarttime)) return;
        
        Puzzleprogress += progress;

        // ★ 按轮次取目标词量：原来读全局 AppGameSettings.FishTargetWordCount，
        //   而该值只在 RoundResultFishRank 里被动校准，玩家在面板打开前打关时
        //   可能还是上一轮的目标（第 2~4 轮会被 100 提前截断）。
        int target = FishInfoController.Instance != null
            ? FishInfoController.Instance.GetRoundTargetWordCount(curround)
            : AppGameSettings.FishTargetWordCount;

        if (Puzzleprogress >= target)
        {
            Puzzleprogress = target;
            updatePuzzleusetime = (int)DateTime.Now.Subtract(DateTime.Parse(roundstarttime)).TotalSeconds;
        }

        if (Puzzleprogress <=0)
        {
            Puzzleprogress = 0;
        }
    }
    
    /// <summary>
    /// 更新竞赛回合（新规则共 4 个阶段：30/50/100/150 词）
    /// </summary>
    public void UpdateRound(int value)
    {
        curround += value;
        if (curround >= FishInfoController.RoundCount)
        {
            curround = FishInfoController.RoundCount;
        }

        if (curround <= 1)
        {
            curround = 1;
        }
    }
    
    // 保存数据
    public void SaveData()
    {     
        string filePath = Getfilepath;
        string oldjson = JsonConvert.SerializeObject(this, Formatting.Indented); // 转换为 JSON 格式          
        string json = SecurityProvider.ProtectData(oldjson); //加密
        File.WriteAllText(filePath, json); // 写入文件
        //Debug.Log("用户竞速数据已保存: " + json);
        //PlayerPrefs.SetString(path, JsonMapper.ToJson(data));
    }
   
}



