using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 单关结算统计快照（供能力分层判定使用）。
/// 四项数据的取值来源：
///   DurationSeconds  ← UserData.SealAndGetStageSeconds()（已排除暂停/商店/广告时段）
///   ErrorCount       ← ChessStageController.ComboErrorCount（实为本关累计答错次数，变量名历史遗留）
///   TipToolCount     ← ChessStageController.UseTipToolCount（提示道具）
///   CompleteToolCount← ChessStageController.UseCompleteCount（自动完成道具）
///   FailCount        ← UserData.abilityFailCount（窗口内累计失败次数，本次新增）
/// </summary>
public struct AbilityLevelStats
{
    public int LevelId;
    public float DurationSeconds;
    public int ErrorCount;
    public int TipToolCount;
    public int CompleteToolCount;
    public int FailCount;

    /// <summary>关卡包版本：0=标准 7=高手 9=大师（与 level_completed 的 pack_variant 同口径）</summary>
    public int PackVariant;

    /// <summary>使用道具个数 = 提示 + 自动完成（复活属于失败次数口径，见需求待确认 Q4/Q5）</summary>
    public int ItemCount => TipToolCount + CompleteToolCount;
}

/// <summary>
/// 前期难度分层（AbilityLayer）判定中心。
///
/// 需求要点：
///   1. 第 1-2 关只过「门槛条件」，不打标签；
///   2. 第 3-5 关过门槛后，命中大师条件→大师(9)，命中高手条件→高手(7)；
///   3. 标签打上后不可逆（只升不降）；
///   4. 下一关才切换关卡（判定发生在通关时，选包发生在进关时，天然满足）；
///   5. 阈值改动只对新用户生效、老标签不回溯（窗口只有 1-5 关，老用户天然越过）。
///
/// 判定结果不做任何 UI 反馈，只写 UserData + 埋点。
/// </summary>
public static class AbilityTierManager
{
    #region 常量

    public const int LayerNormal = 5;
    public const int LayerExpert = 7;
    public const int LayerMaster = 9;

    /// <summary>门槛判定关（只过条件、不打标）</summary>
    public const int GateLevelFrom = 1;
    public const int GateLevelTo = 2;

    /// <summary>分流判定关</summary>
    public const int SplitLevelFrom = 3;
    public const int SplitLevelTo = 5;

    public const int WindowEndLevel = SplitLevelTo;

    /// <summary>窗口状态：0=未判定 1=门槛通过 2=门槛失败 3=窗口已关闭</summary>
    public const int GateStateNone = 0;
    public const int GateStatePassed = 1;
    public const int GateStateFailed = 2;
    public const int GateStateClosed = 3;

    #endregion

    #region 配置

    private static readonly Dictionary<int, AbilityTierRule> Rules = new Dictionary<int, AbilityTierRule>();

    public static int RuleCount => Rules.Count;

    public static bool HasRules => Rules.Count > 0;

    public static void SetRules(IEnumerable<AbilityTierRule> rules)
    {
        Rules.Clear();
        if (rules == null) return;

        foreach (AbilityTierRule rule in rules)
        {
            if (rule == null) continue;
            Rules[rule.LID] = rule;
        }

        Validate();
    }

    public static AbilityTierRule GetRule(int level)
    {
        if (Rules.Count == 0) return null;
        return Rules.TryGetValue(level, out AbilityTierRule rule) ? rule : null;
    }

    /// <summary>
    /// 功能总开关：只读本地参数表（cypz_abilityTierSwitch，1=开 0=关）。
    /// 远端下发开关已移除（2026-11-27），关停/灰度统一走本地参数表。
    /// 关闭时不动已打的标签，仅停止判定与选包（避免回滚后体验断裂）。
    /// </summary>
    public static bool IsEnabled => LocalGameConfig.AbilityTierSwitch;

    #endregion

    #region 生命周期钩子

    /// <summary>
    /// 进关时调用（ChessStageController.SetStageData 开头）。
    /// 只做窗口状态维护：越过第 5 关后永久关闭窗口，之后不再产生任何判定开销。
    /// </summary>
    public static void OnStageEnter(int stageIndex)
    {
        UserData user = GetUserData();
        if (user == null) return;

        if (stageIndex > WindowEndLevel && user.abilityGateState != GateStateClosed)
        {
            user.abilityGateState = GateStateClosed;
            GameDataManager.Instance.CommitGameData();
        }
    }

    /// <summary>
    /// 失败时调用（FailGameScreen.OnEnable，每次弹出失败页计 1 次）。
    /// ★ 复活也走失败页，因此复活同样计一次失败——需求口径见待确认 Q5。
    /// </summary>
    public static void OnLevelFailed(int stageIndex)
    {
        UserData user = GetUserData();
        if (user == null) return;
        if (stageIndex < GateLevelFrom || stageIndex > WindowEndLevel) return;
        if (user.abilityGateState == GateStateClosed) return;

        user.abilityFailCount++;
    }

    /// <summary>
    /// 通关结算时调用（ChessStageController.PlayCompletionEffects 的 !isJump 分支）。
    /// 返回是否本次打上了新标签。
    /// </summary>
    public static bool OnLevelCompleted(AbilityLevelStats stats)
    {
        if (!IsEnabled) return false;

        UserData user = GetUserData();
        if (user == null) return false;

        // 已到最高档 / 窗口已关闭 → 不再判定
        if (user.abilityLayer == LayerMaster) return false;
        if (user.abilityGateState == GateStateClosed) return false;

        AbilityTierRule rule = GetRule(stats.LevelId);
        if (rule == null) return false;

        bool commonOk = stats.ErrorCount <= rule.Wrong
                        && stats.FailCount <= rule.Fail
                        && stats.ItemCount <= rule.Item;

        // ---------- 门槛关：只记状态，不打标签 ----------
        if (stats.LevelId <= GateLevelTo)
        {
            if (commonOk)
            {
                if (user.abilityGateState == GateStateNone)
                {
                    user.abilityGateState = GateStatePassed;
                    AnalyticMgr.AbilityGateResult(stats, true);
                }
            }
            else
            {
                user.abilityGateState = GateStateFailed;
                AnalyticMgr.AbilityGateResult(stats, false);
            }
            return false;
        }

        // ---------- 分流关：必须已过门槛 ----------
        if (user.abilityGateState != GateStatePassed)
        {
            if (stats.LevelId >= WindowEndLevel) CloseWindow(user);
            return false;
        }

        int target = 0;
        // ★ 大师优先：恰好落在边界点（如 30.00s）时，DST 的 (0,30] 命中、GST 的 (30,40] 不命中
        if (AbilityRangeUtil.InRange(rule.DST, stats.DurationSeconds)) target = LayerMaster;
        else if (AbilityRangeUtil.InRange(rule.GST, stats.DurationSeconds)) target = LayerExpert;

        bool tagged = false;
        if (target != 0 && target != user.abilityLayer)
        {
            int previous = user.abilityLayer;
            if (user.TrySetAbilityLayer(target))
            {
                tagged = true;
                GameDataManager.Instance.CommitGameData();
                AnalyticMgr.NotifyAbilityLayerChanged(previous, target);
                AnalyticMgr.AbilityTierTagged(stats, previous, target);
                Debug.Log($"<color=#FFB300>[能力分层]</color> 第 {stats.LevelId} 关 {stats.DurationSeconds:F2}s " +
                          $"→ 标签 {previous} → {target}");
            }
        }
        else
        {
            Debug.Log($"[能力分层] 第 {stats.LevelId} 关 {stats.DurationSeconds:F2}s 未命中阈值" +
                      $"（GST={rule.GST} DST={rule.DST}）");
        }

        if (stats.LevelId >= WindowEndLevel) CloseWindow(user);
        return tagged;
    }

    private static void CloseWindow(UserData user)
    {
        if (user.abilityGateState == GateStateClosed) return;
        user.abilityGateState = GateStateClosed;
        GameDataManager.Instance.CommitGameData();
    }

    #endregion

    #region 自检

    /// <summary>
    /// 配置表加载后自检。只打日志不阻断（异常时判定自然不生效，游戏仍可玩）。
    /// 目的是把"配置表格式问题导致静默不打标"变成一眼可见的 LogError。
    /// </summary>
    public static void Validate()
    {
        if (Rules.Count == 0)
        {
            Debug.LogError("[能力分层] 分层条件表为空，打标功能不会生效（检查 gameinfo/cypz_abilityTier）");
            return;
        }

        for (int lid = GateLevelFrom; lid <= WindowEndLevel; lid++)
        {
            if (!Rules.ContainsKey(lid))
                Debug.LogError($"[能力分层] 缺少 LID={lid} 的配置行");
        }

        foreach (AbilityTierRule rule in Rules.Values)
        {
            if (!AbilityRangeUtil.TryParse(rule.GST, out _, out _))
                Debug.LogError($"[能力分层] LID={rule.LID} 的 GST 无法解析：\"{rule.GST}\"（疑似全角括号未归一）");
            if (!AbilityRangeUtil.TryParse(rule.DST, out _, out _))
                Debug.LogError($"[能力分层] LID={rule.LID} 的 DST 无法解析：\"{rule.DST}\"");
        }

        Debug.Log($"[能力分层] 配置加载完成，共 {Rules.Count} 行");
    }

    #endregion

    #region 工具

    private static UserData GetUserData()
    {
        if (GameDataManager.Instance == null) return null;
        return GameDataManager.Instance.UserData;
    }

    #endregion
}
