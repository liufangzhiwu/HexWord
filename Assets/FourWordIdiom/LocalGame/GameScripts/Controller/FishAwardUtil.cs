using UnityEngine;

/// <summary>
/// 竞速奖励的「配置口径 → 游戏枚举 + 图标」统一映射。
///
/// 背景：MatchConfig.csv 的「商品种类」口径与游戏内 <see cref="LimitRewordType"/> 并不完全一致
/// （表里 15 = 闹钟/复活，而枚举里 15 = HeadIcon、复活是 ReStartTool(8)），
/// 因此配置值不能直接强转，必须先过 <see cref="ToGameRewardType"/>。
/// 结算页（MatchSuccess）与宝箱奖励提示条（BoxAwardTip）共用这一份映射，避免两边图标/口径走偏。
/// </summary>
public static class FishAwardUtil
{
    /// <summary>MatchConfig 里「闹钟（复活）」的种类值。</summary>
    public const int TableTypeRestart = 15;

    /// <summary>
    /// 配置口径 → 游戏内枚举。
    /// 其余口径与枚举一致：0 金币 / 1 蝴蝶 / 2 提示 / 3 火箭 / 4 5min双倍 / 5 15min双倍 /
    /// 11 蝶蛹 / 12 禅意值 / 13 金箔 / 14 红心。
    /// </summary>
    public static LimitRewordType ToGameRewardType(int tableType)
    {
        return tableType == TableTypeRestart ? LimitRewordType.ReStartTool : (LimitRewordType)tableType;
    }

    /// <summary>奖励图标（与结算页同一套取图顺序，缺失时逐级兜底，避免出现白图）。</summary>
    public static Sprite GetIcon(LimitRewordType type)
    {
        AdvancedBundleLoader loader = AdvancedBundleLoader.SharedInstance;
        switch (type)
        {
            case LimitRewordType.Coins:
                return loader.GetSpriteFromAtlas("gold1");

            case LimitRewordType.Butterfly:
            {
                Sprite s = loader.GetSpriteFromAtlas("Butterfly");
                if (s == null) s = loader.TryGetSpriteFromAtlas("UI_Icon_Butterfly");
                return s;
            }

            case LimitRewordType.Tipstool:
            {
                Sprite s = loader.GetSpriteFromAtlas("tipicon");
                if (s == null) s = loader.TryGetSpriteFromAtlas("UI_Icon_tip");
                return s;
            }

            case LimitRewordType.AutoComplete:
            {
                // 火箭（自动完成本关）：图集名 rocket（与 AwardScreen / AdsFailScreen 一致）
                Sprite s = loader.TryGetSpriteFromAtlas("rocket");
                if (s == null) s = loader.TryGetSpriteFromAtlas("Coin2");
                return s;
            }

            case LimitRewordType.ZenScore:
            {
                // 莲花分图标在 OnboardingFlow 图集（不在默认 UI_Universal）
                Sprite s = loader.TryGetSpriteFromAtlas("Lotus_Light", "OnboardingFlow");
                if (s == null) s = loader.TryGetSpriteFromAtlas("lotus_icon");
                if (s == null) s = loader.TryGetSpriteFromAtlas("Coin2");
                return s;
            }

            case LimitRewordType.ReStartTool:
            {
                // 复活道具（闹钟）：UI_Universal 里的 UI_Icon_clock
                Sprite s = loader.TryGetSpriteFromAtlas("UI_Icon_clock");
                if (s == null) s = loader.TryGetSpriteFromAtlas("clock");
                if (s == null) s = loader.TryGetSpriteFromAtlas("Coin2");
                return s;
            }

            case LimitRewordType.GoldLeaf:
            {
                Sprite s = loader.TryGetSpriteFromAtlas("GoldLeaf");
                if (s == null) s = loader.TryGetSpriteFromAtlas("goldleaf");
                return s;
            }

            case LimitRewordType.Energy:
            {
                Sprite s = loader.TryGetSpriteFromAtlas("InfiniteEnergy");
                if (s == null) s = loader.TryGetSpriteFromAtlas("energy");
                return s;
            }

            default:
                // ★ 不兜底成金币：宁可不显示这一项，也不要让玩家在奖励预览里看到"假金币"
                Debug.LogWarning($"[FishAwardUtil] 奖励图标缺失：类型 {(int)type}（{type}）");
                return null;
        }
    }

    /// <summary>奖励数量文本（统一用「×N」）。</summary>
    public static string FormatAmount(int amount)
    {
        return "\u00d7" + amount;
    }
}
