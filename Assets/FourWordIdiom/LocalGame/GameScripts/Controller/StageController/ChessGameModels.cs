using System;
using System.Collections.Generic;
using UnityEngine.UI;

// ==========================================
// 关卡枚举
// ==========================================
public enum LevelModes
{
    Normal,
    Hard,
    ExtraHard,
}

// ==========================================
// 连击与反馈配置
// ==========================================
/// <summary>
/// 连击配置数据结构
/// </summary>
public class ComboConfig
{
    public string State;      // 加减分状态 (add, reduce)
    public int Combo;         // 连击状态
    public int Num;           // 加减分数值
    public int TimeLag;       // 时间窗口（秒）
}

/// <summary>
/// 局内正向反馈配置数据 (鼓励词)
/// </summary>
public class PraiseConfig
{
    public int FeedbackID;      // 反馈ID / 触发条件
    public int Priority;        // 优先级 (用于多条反馈同时满足时，决定播哪条)
    public int BannerStyle;     // 表现样式 (对应预制体或UI动效的类型)
    public float Probability;     // 触发概率 (通常是 0-100 的百分比，或是 0-10000 的万分比)
    public float TimeWindow;    // 时间窗口 (秒，用于控制反馈的有效时间或冷却间隔)
    public string[] TextLoop;   // 轮播文案 (解析后变成多语言Key的数组)
}

// ==========================================
// 拓展玩法机制配置 (冰块、花朵、树叶)
// ==========================================
public class Interval
{
    public int Mode;    // 关卡模式: 1=困难,2=极难,4=个位数为4的关卡
    public int Degree;  // 难度: 0=轻度,1=中度,2=重度
    public int Start;   // 开始关卡
    public int End;     // 结束关卡, 叹号表示后续所有关卡
}

/// <summary>
/// 冰块玩法配置
/// </summary>
public class IceConfig
{
    public bool IsOpen;     // 是否开启
    public int FirstLevel;   // 首次出现的关卡是
    public int FirstDegree;  // 首次的难度
    public Dictionary<int, int> Degree; // 难度配置 {难度级别:数量}
    public Dictionary<int, int> Fixed;  // 固定关卡配置  {关卡id,级别degree}
    public List<Interval> CycleLevels;   // 循环关卡配置
}

/// <summary>
/// 根据叶子的收集数量发放奖励
/// </summary>
public class LeafReward
{
    public int Number;   // 叶子数量
    public int Type;    // 奖励类型
    public int Value;   // 数量
}

/// <summary>
/// 叶子玩法配置
/// </summary>
public class LeafConfig
{
    public bool IsOpen;
    public int FirstLevel;   // 首次出现的
    public List<int> CycleLevels; // 循环关卡, 每个位数匹配出现
    public List<LeafReward> Rewards; // 奖励列表
}

/// <summary>
/// 花朵玩法配置
/// </summary>
public class FlowerConfig
{
    public bool IsOpen;
    public int FirstLevel;
    public int FirstDegree;
    public int InitNumber;      // 初始消除最近花朵数量
    public int MinNumber;       // 最小消除最近花朵数量
    public Dictionary<int, int> Degree; // 难度配置 {难度级别:数量}
    public Dictionary<int, int> Fixed;  // 固定关卡配置  {关卡id,级别degree}
    public List<Interval> CycleLevels;  // 循环关卡配置
}
/// <summary>
/// 记忆扫描配置
/// </summary>
public class MemoryConfig
{
    public int FirstLevel;
    public List<int> CycleLevels;
}
/// <summary>
/// 金币盖住棋子关卡配置
/// </summary>
public class GoldCoverConfig
{
    public bool IsOpen;             // 是否开启
    public int FirstLevel;          // 首次出现的关卡
    public List<int> CycleLevels;   // 循环关卡配置（个位数匹配）
}

/// <summary>
/// 答题环境上下文，用于正反馈判定
/// </summary>
public struct PraiseContext
{
    public bool IsFirstWord;        // 是否是本关解开的第一个词
    public int InitialLettersCount; // 该词初始自带的字数
    public int ErrorsOnThisWord;    // 答对这个词之前，在这个词上判错的次数
    public int WordsRemaining;      // 答对该词后，关卡还剩下的词数
    public int CurrentCombo;        // 当前连击数
    public int TotalErrorsInLevel; // 本关卡累计的总错误次数
    
    // --- 🌟 新增：IQ 激励专属判定上下文 ---
    public string CompletedPhrase;       // 刚刚完成的成语字符串
    public int PendingLettersCount;      // 该词的初始待填字数（挖空数）
    public bool IsFromTool;              // 是否由道具（提示/自动完成/蝴蝶）直接促成完成
    public bool HadUnbloomedFlower;      // 答对瞬间，该词内部是否含有未绽放的花骨朵遮挡
    public bool CollectedLeafThisMove;   // 本次答对是否收集到了树叶
    public bool BrokeIceThisMove;        // 本次答对是否震碎了周围或自身的冰块
    public bool IsManualCursorSwitch;    // 是否属于“玩家主动切光标到该词，并顺利答对”
    public bool IsWithdrawErrorAndSolve; // 是否属于“填错后主动撤回，且中间未答对其他词并重新答对”
}
/// <summary>
/// 关前激励配置数据 (EnterStimulate)
/// </summary>
public class EnterStimulateConfig
{
    public int StimulateID;       // 激励ID
    public int Priority;          // 触发判断优先级
    public int LevelType;         // 关卡类型 (0:普通, 1:困难, 2:极难 等)
    public int BannerType;        // 横幅类型
    public int LifeDay;           // 生命周期第X天之后才能出现
    public int LevelProgress;     // 通过填字第X关才能出现
    public float Probability;     // 触发概率 (去掉%后的数值，如50表示50%)
    public int TimeWindow;        // 时间窗口（秒）
    public int IconPosition;      // 是否有图标及位置
    public string[] Emojis;       // 图标文件名数组 (支持多个图标随机/轮播)
    public string[] TextLoop;     // 循环激励文案Key
}
/// <summary>
/// 交付给 UI 层的最终关前激励渲染数据
/// </summary>
public struct EnterStimulateResult
{
    public int LevelType;
    public int BannerType;    // 横幅样式类型
    public string Emoji;      // 最终决定展示的图标 (可能为空)
    public string TextKey;    // 最终决定展示的多语言文案 Key
}

/// <summary>
/// IQ 激励配置表数据结构 (对应 cyoz_Intelligence.csv)
/// </summary>
[Serializable]
public class IQIncentiveConfig
{
    public int IQID;                 // 激励ID (1~8)
    public int Priority;             // 触发判断优先级 (数字越小优先级越高)
    public float TimeWindow;         // 时间窗口冷却 (秒)
    public string[] IQStyle;         // IQ图标样式循环数组 (如 IQ05, IQ04)
    public string[] ArtisticLoop;    // 美术字文案Key循环数组 (如 Artistic01, Artistic02)
    public string Remark;            // 备注
}

/// <summary>
/// 最终交付给 UI 播放的 IQ 激励结果
/// </summary>
public struct IQTriggerResult
{
    public int IQID;
    public int Priority;
    public string IconStyle;         // 本次轮询命中的图标名 (如 "IQ01")
    public string ArtisticKey;       // 本次轮询命中的美术字多语言Key (如 "Artistic01")
}