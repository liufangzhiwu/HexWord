using UnityEngine;

/// <summary>
/// 关卡包路由：按玩家 AbilityLayer 选择 标准版 / 高手版 / 大师版 关卡。
///
/// ── 为什么需要单独一层 ──────────────────────────────────────────────
/// 1. 三套关卡必须用**独立 ScriptableObject**，不能塞进同一个 ChessPackInfo.List：
///    ChessStageController.CalculateActualStageId 用 PackInfos.Count 算 180 关后的循环起点，
///    混装会让总关数从 7201 变 7401，循环取模整体错位。
/// 2. 选包不能挂在 ABName 上：ChessStageController.Config.cs 里 A/B 包选择被写死成 A
///    （三元表达式两个分支都是 ChessPackInfo_A），挂上去要连带修死代码。
///
/// ── 差异区间 ──────────────────────────────────────────────────────
/// 2-100 关有差异；第 1 关三版完全一致；101 关起回落标准版。
/// 因此本类对第 1 关直接跳过变体包，即使标签配错也不会影响新手第一关。
/// </summary>
public static class AbilityPackRouter
{
    /// <summary>差异区间起点（第 1 关三版一致，不查变体包）</summary>
    public const int VariantStartLevel = 2;

    /// <summary>差异区间终点（第 101 关起回落标准版）</summary>
    public const int VariantEndLevel = 100;

    private static ChessPackInfo _standard;
    private static ChessPackInfo _expert;   // 高手版（layer 7）
    private static ChessPackInfo _master;   // 大师版（layer 9）

    /// <summary>当前关卡已解析的包版本（0=标准 7=高手 9=大师），-1 表示还未解析</summary>
    private static int _cachedVariant = -1;
    private static int _cachedStageIndex = int.MinValue;
    private static ChessLevelConf _cachedConf;

    public static void SetPacks(ChessPackInfo standard, ChessPackInfo expert, ChessPackInfo master)
    {
        _standard = standard;
        _expert = expert;
        _master = master;
        ClearCache();
    }

    /// <summary>变体包是否至少加载到一个（未接入时路由自动退化为全标准版）</summary>
    public static bool HasVariantPacks => _expert != null || _master != null;

    /// <summary>
    /// 进关时调用：清掉上一关的解析缓存。
    /// 目的：同一关失败重进时不重新选包，避免"关卡内容中途变了"。
    /// </summary>
    public static void BeginStage(int stageIndex)
    {
        if (_cachedStageIndex != stageIndex)
        {
            _cachedStageIndex = stageIndex;
            _cachedVariant = -1;
            _cachedConf = null;
        }
    }

    /// <summary>
    /// 取本关应使用的关卡配置。
    /// </summary>
    /// <param name="actualStageId">已处理 180 关循环的实际关卡 ID（必须用这个，不能用 stageIndex）</param>
    /// <param name="stageIndex">玩家进度关号（用于缓存同一关不重复选包）</param>
    /// <param name="variant">输出：0=标准 7=高手 9=大师（埋点用）</param>
    public static ChessLevelConf GetConf(int actualStageId, int stageIndex, out int variant)
    {
        // 同一关重复进入（失败重试 / 暂停恢复）→ 复用上次结果
        if (_cachedStageIndex == stageIndex && _cachedConf != null)
        {
            variant = Mathf.Max(0, _cachedVariant);
            return _cachedConf;
        }

        ChessLevelConf conf = Resolve(actualStageId, out variant);
        _cachedStageIndex = stageIndex;
        _cachedVariant = variant;
        _cachedConf = conf;
        return conf;
    }

    /// <summary>
    /// 只读查询，不写缓存。用于"下一关预告 / 结算页词数预判"这类**尚未真正进关**的读取。
    ///
    /// ★ 必须与 GetConf 分开：GetConf 会按 stageIndex 缓存选包结果（保证同一关重进不换包），
    ///   如果预告用了缓存版，玩家在第 3 关通关打标后进入第 4 关时，
    ///   会命中"打标前预告算出的旧包版本"，导致第 4 关仍用标准版。
    /// </summary>
    public static ChessLevelConf PeekConf(int actualStageId, out int variant)
    {
        return Resolve(actualStageId, out variant);
    }

    private static ChessLevelConf Resolve(int actualStageId, out int variant)
    {
        variant = 0;

        if (_standard == null)
        {
            Debug.LogError("[能力分层] 标准关卡包未初始化，无法取关卡");
            return null;
        }

        ChessLevelConf standardConf = _standard.Get(actualStageId);

        if (!AbilityTierManager.IsEnabled) return standardConf;

        UserData user = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        if (user == null) return standardConf;

        int layer = user.abilityLayer;
        if (layer != AbilityTierManager.LayerExpert && layer != AbilityTierManager.LayerMaster) return standardConf;

        // 第 1 关三版一致 / 101 关起无变体 → 直接用标准版
        if (actualStageId < VariantStartLevel || actualStageId > VariantEndLevel) return standardConf;

        ChessPackInfo pack = layer == AbilityTierManager.LayerMaster ? _master : _expert;
        if (pack == null) return standardConf;

        ChessLevelConf conf = pack.Get(actualStageId);
        // 缺关 / 关卡用尽 → 回落标准版。
        // 同时校验 pass：变体包若被错误烘焙（例如拿完整 emoji 表烘出只有 emoji 没有 pass 的空关卡），
        // 这里必须挡住，否则 ParseStageContent 会在 stageConf.pass.Split('#') 上空引用。
        if (conf == null || string.IsNullOrEmpty(conf.pass)) return standardConf;

        variant = layer;
        return conf;
    }

    private static void ClearCache()
    {
        _cachedVariant = -1;
        _cachedStageIndex = int.MinValue;
        _cachedConf = null;
    }
}
