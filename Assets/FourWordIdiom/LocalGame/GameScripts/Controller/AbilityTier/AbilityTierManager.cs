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

    /// <summary>
    /// 本关是否由「暂停 → 看广告跳关」跳过（未真正通关）。
    /// 跳关的时长/错误数没有判定意义，一律按**不达标**处理，只留痕不参与阈值比较。
    /// </summary>
    public bool IsSkipped;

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

    /// <summary>窗口状态：0=未判定 1=门槛通过 2=门槛失败 3=窗口已关闭 4=部分达标（第1关已过、待第2关确认）</summary>
    public const int GateStateNone = 0;
    public const int GateStatePassed = 1;
    public const int GateStateFailed = 2;
    public const int GateStateClosed = 3;

    /// <summary>
    /// 部分达标：门槛关 1-2 需**两关都达标**，第 1 关过了只是半程，不足以进入分流。
    /// 只有 4 这个值能继续升到 Passed；None 不能（说明第 1 关没参与判定，见下）。
    /// </summary>
    public const int GateStatePartial = 4;

    /// <summary>
    /// 档位数值 → 中文级别名。**仅用于日志可读性**，不参与任何判定逻辑。
    /// 5=普通 / 7=高手 / 9=大师。
    /// </summary>
    public static string LayerName(int layer)
    {
        switch (layer)
        {
            case LayerNormal: return "普通";
            case LayerExpert: return "高手";
            case LayerMaster: return "大师";
            default: return "未知";
        }
    }

    #endregion

    #region 老用户升级分流（H拼字 V3.3 · 2026-12-05）

    // 口径（策划）：升级上来、拼字进度仍在 1~100 关的老用户，不重走 1~5 关判定，
    // 直接按存档里的 E 值定档：
    //     E ∈ [12,18] → 高手(7)
    //     E  > 18     → 大师(9)
    //     其余        → 标准(5)
    // 边界取值：12、18 都算高手（18 不算大师）；18.01 起才是大师。
    // 这两个值只是"老用户定档的阈值"，与 cypz_levelDifficultyChange 的分段是**两套东西**，
    // 调 E 分段表时不要顺手改这里。

    /// <summary>老用户 E 值 → 高手档下界（含）</summary>
    public const float LegacyExpertEnergyMin = 12f;

    /// <summary>老用户 E 值 → 高手档上界（含）；严格大于此值转大师</summary>
    public const float LegacyExpertEnergyMax = 18f;

    /// <summary>老用户 E 值 → 大师档门槛（严格大于）</summary>
    public const float LegacyMasterEnergyAbove = 18f;

    /// <summary>
    /// 老用户按 E 值定档（只算标签，不写存档、不判断是否该写）。
    /// 调用方负责「只升不降」：<c>target &gt; abilityLayer</c> 才落地。
    /// </summary>
    /// <param name="energy">存档里的动态难度 E 值（ChessDynamicHardSave.EnergyValue）</param>
    /// <param name="reason">可直接进日志的判定依据</param>
    public static int ResolveLegacyLayerByEnergy(float energy, out string reason)
    {
        if (energy > LegacyMasterEnergyAbove)
        {
            reason = $"＞ {LegacyMasterEnergyAbove:F0} → 大师 {LayerMaster}";
            return LayerMaster;
        }

        if (energy >= LegacyExpertEnergyMin)
        {
            reason = $"∈ [{LegacyExpertEnergyMin:F0},{LegacyExpertEnergyMax:F0}] → 高手 {LayerExpert}";
            return LayerExpert;
        }

        reason = $"＜ {LegacyExpertEnergyMin:F0} → 标准 {LayerNormal}";
        return LayerNormal;
    }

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

        // ---------- 三项公共条件（错误/失败/道具）----------
        bool commonOk = stats.ErrorCount <= rule.Wrong
                        && stats.FailCount <= rule.Fail
                        && stats.ItemCount <= rule.Item;

        // ---------- 时长条件 ----------
        // 门槛关（1-2 关）的 GST 与 DST 完全相同（都是 (0,6]），只需判断"是否落在门槛区间内"；
        // 分流关（3-5 关）的 GST/DST 互斥，交给下方"先大师后高手"分别判定。
        bool durationOk = AbilityRangeUtil.InRange(rule.DST, stats.DurationSeconds)
                          || AbilityRangeUtil.InRange(rule.GST, stats.DurationSeconds);

        // ---------- 门槛关：只记状态，不打标签 ----------
        // ★ 门槛 = 公共条件 + 时长，两者都满足才算"本关达标"。
        //   修复前这里只判 commonOk，导致玩了 21s（门槛 6s）也判通过，见
        //   能力分层_编辑器测试报告_20261201.md 缺陷 1。
        //
        // ★ 2026-12-01 语义变更（策划拍板）：1-2 关需**两关都达标**才通过。
        //   状态机：None --第1关达标--> Partial --第2关达标--> Passed
        //   任一门槛关不达标（处于 None/Partial 时）→ Failed，3-5 关不再打标。
        //   Passed / Failed 一旦成立不再改变（已通过不回退、已失败不翻盘）。
        if (stats.LevelId <= GateLevelTo)
        {
            bool levelOk = commonOk && durationOk;
            bool isLastGateLevel = stats.LevelId >= GateLevelTo;
            int prev = user.abilityGateState;
            string stateNote;

            if (levelOk)
            {
                if (prev == GateStateNone)
                {
                    if (isLastGateLevel)
                    {
                        // 第 1 关没有判定记录（跳关 / 异常退出），不能冒充"两关都达标"
                        stateNote = "（第1关无判定记录，第2关单独达标不算通过）";
                    }
                    else
                    {
                        user.abilityGateState = GateStatePartial;
                        GameDataManager.Instance.CommitGameData();
                        stateNote = "→ 门槛状态 未判定→部分达标（第1关已过，待第2关确认）";
                    }
                }
                else if (prev == GateStatePartial)
                {
                    if (isLastGateLevel)
                    {
                        user.abilityGateState = GateStatePassed;
                        GameDataManager.Instance.CommitGameData();
                        stateNote = "→ 门槛状态 部分达标→通过（1-2 关均达标）";
                    }
                    else
                    {
                        stateNote = "（第1关已达标，重复通关不改变状态）";
                    }
                }
                else if (prev == GateStatePassed)
                {
                    stateNote = "（门槛此前已通过）";
                }
                else
                {
                    stateNote = "（门槛此前已失败，本关达标也不恢复）";
                }

                // ★ 每一关门槛都要出结果，不能只在"首次置位"时上报。
                //   修复前这段被 `if (gateState == None)` 整体包住，第 2 关达标时一声不响，
                //   既看不到日志，也拿不到 level_id=2 的门槛通过率数据（需求 531 行：
                //   「门槛关结算时上报，用于观察门槛通过率」）。
                AnalyticMgr.AbilityGateResult(stats, true);
                Debug.Log($"<color=#FFB300>[能力分层]</color> 第 {stats.LevelId} 关门槛达标" +
                          $"（时长={stats.DurationSeconds:F2}s 门槛={rule.DST} " +
                          $"错误={stats.ErrorCount}/{rule.Wrong} 失败={stats.FailCount}/{rule.Fail} " +
                          $"道具={stats.ItemCount}/{rule.Item}）{stateNote}");
            }
            else
            {
                AnalyticMgr.AbilityGateResult(stats, false);
                string detail = $"（时长={stats.DurationSeconds:F2}s 门槛={rule.DST} " +
                                $"错误={stats.ErrorCount}/{rule.Wrong} 失败={stats.FailCount}/{rule.Fail} " +
                                $"道具={stats.ItemCount}/{rule.Item}）";

                if (prev == GateStateNone || prev == GateStatePartial)
                {
                    user.abilityGateState = GateStateFailed;
                    GameDataManager.Instance.CommitGameData();
                    Debug.Log($"<color=#FFB300>[能力分层]</color> 第 {stats.LevelId} 关门槛未达标{detail}" +
                              "→ 门槛状态 失败（1-2 关需两关都达标），3-5 关不再打标");
                }
                else if (prev == GateStatePassed)
                {
                    // 已通过后本关失手：按 M4 不回退，但仍要留痕，否则这一关又是一片空白
                    Debug.Log($"<color=#FFB300>[能力分层]</color> 第 {stats.LevelId} 关门槛未达标{detail}" +
                              "→ 门槛此前已通过，状态不回退");
                }
                else
                {
                    Debug.Log($"<color=#FFB300>[能力分层]</color> 第 {stats.LevelId} 关门槛未达标{detail}" +
                              "→ 门槛此前已失败，保持失败");
                }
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
        // ★ 分流关同样必须先过公共条件：用时达标但答错/失败/用道具的玩家不应打标。
        //   修复前这里从不引用 commonOk，只比时长，见同一报告的缺陷 2。
        if (commonOk)
        {
            // ★ 大师优先：恰好落在边界点（如 30.00s）时，DST 的 (0,30] 命中、GST 的 (30,40] 不命中
            if (AbilityRangeUtil.InRange(rule.DST, stats.DurationSeconds)) target = LayerMaster;
            else if (AbilityRangeUtil.InRange(rule.GST, stats.DurationSeconds)) target = LayerExpert;
        }
        else
        {
            Debug.Log($"<color=#FFB300>[能力分层]</color> 第 {stats.LevelId} 关未过公共条件，不打标" +
                      $"（用时={stats.DurationSeconds:F2}s " +
                      $"错误={stats.ErrorCount}/{rule.Wrong} 失败={stats.FailCount}/{rule.Fail} " +
                      $"道具={stats.ItemCount}/{rule.Item}）");
        }

        bool tagged = false;
        if (target != 0 && target != user.abilityLayer)
        {
            int previous = user.abilityLayer;
            if (user.TrySetAbilityLayer(target))
            {
                tagged = true;
                GameDataManager.Instance.CommitGameData();
                Debug.Log($"<color=#FFB300>[能力分层]</color> 第 {stats.LevelId} 关 {stats.DurationSeconds:F2}s " +
                          $"→ 标签 {previous}（{LayerName(previous)}） → {target}（{LayerName(target)}）");
                AnalyticMgr.NotifyAbilityLayerChanged(previous, target);
                AnalyticMgr.AbilityTierTagged(stats, previous, target);
            }
        }
        else if (commonOk)
        {
            // 公共条件已过，只是时长没落在任何区间（或命中的档位与当前相同，无需变更）
            Debug.Log($"[能力分层] 第 {stats.LevelId} 关 {stats.DurationSeconds:F2}s 未命中阈值" +
                      $"（GST={rule.GST} DST={rule.DST}）");
        }

        if (stats.LevelId >= WindowEndLevel) CloseWindow(user);
        return tagged;
    }

    /// <summary>
    /// 跳关结算时调用（暂停页「跳关」看完广告后走 <c>GamePlayOver(isJump: true)</c>）。
    ///
    /// 跳关 = 本关没有真正通关，**一律按"不达标"处理**，且不参与任何阈值比较：
    ///   · 门槛关（1-2）：直接判本关不达标 → 处于未判定/部分达标时置失败，等价于该关失手；
    ///   · 分流关（3-5）：不打标（跳关拿不到成绩），到第 5 关照常关闭窗口。
    ///
    /// 之所以要单独一个入口：跳关走的 <c>!isJump == false</c> 分支，原先整段能力分层判定都被跳过，
    /// 导致「跳过关卡」既不产出日志也没有任何埋点，事后完全无法解释玩家为什么没被分层。
    /// </summary>
    public static bool OnLevelSkipped(AbilityLevelStats stats)
    {
        if (!IsEnabled) return false;

        UserData user = GetUserData();
        if (user == null) return false;

        if (user.abilityLayer == LayerMaster) return false;
        if (user.abilityGateState == GateStateClosed) return false;

        AbilityTierRule rule = GetRule(stats.LevelId);
        if (rule == null) return false;

        stats.IsSkipped = true;

        string detail = $"（跳关前已玩={stats.DurationSeconds:F2}s " +
                        $"错误={stats.ErrorCount}/{rule.Wrong} 失败={stats.FailCount}/{rule.Fail} " +
                        $"道具={stats.ItemCount}/{rule.Item}）";

        // ---------- 门槛关：跳关视为本关不达标 ----------
        if (stats.LevelId <= GateLevelTo)
        {
            int prev = user.abilityGateState;

            // 埋点仍复用 ability_gate_result，用 skipped=1 区分「跳关」与「真的没过」
            AnalyticMgr.AbilityGateResult(stats, false);

            if (prev == GateStateNone || prev == GateStatePartial)
            {
                user.abilityGateState = GateStateFailed;
                GameDataManager.Instance.CommitGameData();
                Debug.Log($"<color=#FFB300>[能力分层]</color> 第 {stats.LevelId} 关跳关{detail}" +
                          "→ 跳关算不达标，门槛状态 失败（1-2 关需两关都达标），3-5 关不再打标");
            }
            else if (prev == GateStatePassed)
            {
                Debug.Log($"<color=#FFB300>[能力分层]</color> 第 {stats.LevelId} 关跳关{detail}" +
                          "→ 门槛此前已通过，状态不回退");
            }
            else
            {
                Debug.Log($"<color=#FFB300>[能力分层]</color> 第 {stats.LevelId} 关跳关{detail}" +
                          "→ 门槛此前已失败，保持失败");
            }
            return false;
        }

        // ---------- 分流关：跳关不打标 ----------
        if (user.abilityGateState != GateStatePassed)
        {
            Debug.Log($"<color=#FFB300>[能力分层]</color> 第 {stats.LevelId} 关跳关{detail}" +
                      "→ 门槛未通过，本就不打标");
            if (stats.LevelId >= WindowEndLevel) CloseWindow(user);
            return false;
        }

        Debug.Log($"<color=#FFB300>[能力分层]</color> 第 {stats.LevelId} 关跳关{detail}" +
                  $"→ 跳关算不达标，不打标（当前标签仍为 {user.abilityLayer}（{LayerName(user.abilityLayer)}））");

        if (stats.LevelId >= WindowEndLevel) CloseWindow(user);
        return false;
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

    /// <summary>
    /// 打印「当前能力分层」摘要（只读，不改状态、不埋点）。
    ///
    /// 用于启动/读档/云档覆盖完成后留痕，方便排查「这个号为什么是这个档位」。
    /// 输出：当前标签（5普通/7高手/9大师）、门槛状态、窗口内累计失败次数、当前拼字进度、功能开关。
    /// </summary>
    public static void LogCurrentLayer(string source)
    {
        UserData user = GetUserData();
        if (user == null)
        {
            Debug.LogWarning($"[能力分层] {source}：GameDataManager/UserData 尚未就绪，无法打印当前分层");
            return;
        }

        string gate = user.abilityGateState switch
        {
            GateStateNone => "未判定",
            GateStatePassed => "门槛通过",
            GateStateFailed => "门槛失败",
            GateStateClosed => "窗口关闭",
            GateStatePartial => "部分达标（第1关已过）",
            _ => $"未知({user.abilityGateState})",
        };

        Debug.Log($"<color=#FFB300>[能力分层]</color> {source}：当前分层 " +
                  $"{user.abilityLayer}（{LayerName(user.abilityLayer)}）" +
                  $" | 门槛状态={gate}({user.abilityGateState})" +
                  $" | 窗口内失败={user.abilityFailCount}" +
                  $" | 拼字进度=第 {user.CurrentChessStage} 关" +
                  $" | 开关={(IsEnabled ? "开" : "关")}");
    }

    private static UserData GetUserData()
    {
        if (GameDataManager.Instance == null) return null;
        return GameDataManager.Instance.UserData;
    }

    #endregion
}
