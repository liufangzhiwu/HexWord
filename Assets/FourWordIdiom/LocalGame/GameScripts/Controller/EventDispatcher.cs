using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 集中管理游戏内事件的发布与订阅
/// </summary>
public class EventDispatcher:MonoBehaviour
{
    public static EventDispatcher instance;
    
    #region 事件声明区域
    private Action<string> _onShowSelectedPuzzle;
    private Action<string, List<int[]>> _onLetterSelected;
    private Action<List<int[]>, bool> _onPlayChoicePuzzle;
    private Action<int, bool> _onChangeGoldUI;
    private Action _onFakeBonusEvent;
    private Action<string> _onRemoveNotePuzzle;
    private Action<bool> _onUpdateRewardPuzzle;
    private Action<bool, bool,bool,bool> _onUpdateLayerCoin;
    
    private Action _onCheckShowChessTutorial; // 填字教程检查
    private Action _onAutoPassLevel; // 自动通过关卡事件
    public event Action<bool> OnLargeTextStateChanged; // 大字体开关（同步自 WT 1.9.9）
    /// <summary>
    /// 设置选中词语展示区显状态
    /// </summary>
    private Action<bool> _onChoicePuzzleSetStatus;
    private Action _onCheckShowTutorial;
    private Action<bool> _onChangeTopRaycast;
    private Action _onUpdateGameLobbyUI;
    
    private Action _onChangeHeadIconUpdateUI;
    
    private Action _onChangeFreeTipsPanel;

    /// <summary>
    /// 更新词库按钮状态
    /// </summary>
    public Action OnWordVocabularyStatus;
    
    /// <summary>
    /// 更新词库
    /// </summary>
    public Action OnWordVocabularyUpdate;
    
    /// <summary>蝶园改变</summary>
    private Action _onButterflyGardenChange;
    /// <summary>蝶蛹数量变化（关卡 / 限时灯笼奖励 / 签到等任意来源）</summary>
    private Action _onButterflyPupaChanged;
    private Action<int, int> _onChessScoreChanged;
    // 在 EventDispatcher.cs 中添加： 改变体力和蝶蛹
    private Action<bool> _onHighlightHeaderUI;
    private Action<bool> _onHighlightGoldAndEnergy;
    private Action _onAwardClaimed;
    private Action _onAwardScreenClosed;
    // 同步自 WT 1.9.8（新手奖励 / emoji 开关）
    private Action _onBeginnerBonusClaimed;
    private Action<bool> _onEmojiStateChanged;
    #endregion

    private void Awake()
    {
        instance = this;
    }

    #region 公共事件接口
    /// <summary>显示选中的词语事件</summary>
    public event Action<string> OnShowSelectedPuzzle
    {
        add => _onShowSelectedPuzzle += value;
        remove => _onShowSelectedPuzzle -= value;
    }

    /// <summary>字母选中事件</summary>
    public event Action<string, List<int[]>> OnLetterSelected
    {
        add => _onLetterSelected += value;
        remove => _onLetterSelected -= value;
    }

    /// <summary>播放字块矩阵动画事件</summary>
    public event Action<List<int[]>, bool> OnPlayChoicePuzzle
    {
        add => _onPlayChoicePuzzle += value;
        remove => _onPlayChoicePuzzle -= value;
    }

    /// <summary>金币数量更新事件</summary>
    public  event Action<int, bool> OnChangeGoldUI
    {
        add => _onChangeGoldUI += value;
        remove => _onChangeGoldUI -= value;
    }

    /// <summary>虚拟奖励事件</summary>
    public event Action OnFakeBonusEvent
    {
        add => _onFakeBonusEvent += value;
        remove => _onFakeBonusEvent -= value;
    }

    /// <summary>移出生词本词语事件</summary>
    public  event Action<string> OnRemoveNotePuzzle
    {
        add => _onRemoveNotePuzzle += value;
        remove => _onRemoveNotePuzzle -= value;
    }

    /// <summary>更新奖励词语事件</summary>
    public event Action<bool> OnUpdateRewardPuzzle
    {
        add => _onUpdateRewardPuzzle += value;
        remove => _onUpdateRewardPuzzle -= value;
    }

    /// <summary>更新金币层级事件</summary>
    public event Action<bool, bool,bool,bool> OnUpdateLayerCoin
    {
        add => _onUpdateLayerCoin += value;
        remove => _onUpdateLayerCoin -= value;
    }

    /// <summary>设置词语展示区状态事件</summary>
    public event Action<bool> OnChoicePuzzleSetStatus
    {
        add => _onChoicePuzzleSetStatus += value;
        remove => _onChoicePuzzleSetStatus -= value;
    }

    /// <summary>检查新手引导事件</summary>
    public event Action OnCheckShowTutorial
    {
        add => _onCheckShowTutorial += value;
        remove => _onCheckShowTutorial -= value;
    }

    /// <summary>切换顶部射线检测事件</summary>
    public event Action<bool> OnChangeTopRaycast
    {
        add => _onChangeTopRaycast += value;
        remove => _onChangeTopRaycast -= value;
    }
    
    /// <summary>
    /// 头像切换时UI界面刷新
    /// </summary>
    public event Action OnUpdateGameLobbyUI  
    {
        add => _onUpdateGameLobbyUI += value;
        remove => _onUpdateGameLobbyUI -= value;
    }
    
    /// <summary>检查填字新手引导事件</summary>
    public event Action OnCheckShowChessTutorial
    {
        add => _onCheckShowChessTutorial += value;
        remove => _onCheckShowChessTutorial -= value;
    }
    
    /// <summary>自动通过关卡事件</summary>
    public event Action OnAutoPassLevel
    {
        add => _onAutoPassLevel += value;
        remove => _onAutoPassLevel -= value;
    }
    /// <summary>蝶园改变事件</summary>
    public event Action OnButterflyGardenChange
    {
        add => _onButterflyGardenChange += value;
        remove => _onButterflyGardenChange -= value;
    } 
    
    /// <summary>蝶蛹数量变化事件（入口进度条 / 红点统一刷新）</summary>
    public event Action OnButterflyPupaChanged
    {
        add => _onButterflyPupaChanged += value;
        remove => _onButterflyPupaChanged -= value;
    }
    
    /// <summary>
    /// 头像切换时UI界面刷新
    /// </summary>
    public event Action OnChangeHeadIconUpdateUI  
    {
        add => _onChangeHeadIconUpdateUI += value;
        remove => _onChangeHeadIconUpdateUI -= value;
    }
    
    
    /// <summary>
    /// 刷新商店免费商品提示面板状态
    /// </summary>
    public event Action OnChangeFreeTipsPanel  
    {
        add => _onChangeFreeTipsPanel += value;
        remove => _onChangeFreeTipsPanel -= value;
    }
    
    /// <summary>禅意分事件</summary>
    public event Action<int,int> OnChessScoreChanged
    {
        add => _onChessScoreChanged += value;
        remove => _onChessScoreChanged -= value;
    }
    
    /// <summary>退出事件</summary>
    public event Action<bool> OnHighlightHeaderUI
    {
        add => _onHighlightHeaderUI += value;
        remove => _onHighlightHeaderUI -= value;
    }
    
    /// <summary>体力事件</summary>
    public event Action<bool> OnHighlightGoldAndEnergy
    {
        add => _onHighlightGoldAndEnergy += value;
        remove => _onHighlightGoldAndEnergy -= value;
    }

    /// <summary>奖励面板（AwardScreen）领取事件：触发后资源栏背景立即变实色</summary>
    public event Action OnAwardClaimed
    {
        add => _onAwardClaimed += value;
        remove => _onAwardClaimed -= value;
    }

    /// <summary>奖励面板（AwardScreen）关闭/隐藏事件：触发后资源栏背景渐隐回半透明</summary>
    public event Action OnAwardScreenClosed
    {
        add => _onAwardScreenClosed += value;
        remove => _onAwardScreenClosed -= value;
    }

    // ===== 同步自 WT 1.9.8 =====
    public event Action OnBeginnerBonusClaimed  
    {
        add => _onBeginnerBonusClaimed += value;
        remove => _onBeginnerBonusClaimed -= value;
    }
    public event Action<bool> OnEmojiStateChanged  
    {
        add => _onEmojiStateChanged += value;
        remove => _onEmojiStateChanged -= value;
    }

    #endregion

    #region 事件触发方法
    public void TriggerShowSelectedPuzzle(string puzzle)
        => _onShowSelectedPuzzle?.Invoke(puzzle);

    public void TriggerLetterSelected(string letter, List<int[]> positions)
        => _onLetterSelected?.Invoke(letter, positions);

    public void TriggerPlayChoicePuzzle(List<int[]> positions, bool state)
        => _onPlayChoicePuzzle?.Invoke(positions, state);

    public void TriggerChangeGoldUI(int amount, bool animate)
        => _onChangeGoldUI?.Invoke(amount, animate);

    public  void TriggerFakeBonusEvent()
        => _onFakeBonusEvent?.Invoke();

    public void TriggerRemoveNotePuzzle(string puzzle)
        => _onRemoveNotePuzzle?.Invoke(puzzle);

    public void TriggerUpdateRewardPuzzle(bool state)
        => _onUpdateRewardPuzzle?.Invoke(state);

    public void TriggerUpdateLayerCoin(bool istop, bool btnshow,bool isshowpupa=false,bool showgap=false)
        => _onUpdateLayerCoin?.Invoke(istop, btnshow,isshowpupa,showgap);

    public void TriggerChoicePuzzleSetStatus(bool visible)
        => _onChoicePuzzleSetStatus?.Invoke(visible);

    public void TriggerCheckShowTutorial()
        => _onCheckShowTutorial?.Invoke();

    public void TriggerChangeTopRaycast(bool enable)
        => _onChangeTopRaycast?.Invoke(enable);
    
    public void TriggerOnUpdateGameLobbyUI()
        => _onUpdateGameLobbyUI?.Invoke();
    
        
    /// <summary>
    /// 触发填字检查
    /// </summary>
    public void TriggerCheckShowChessTutorial()
        => _onCheckShowChessTutorial?.Invoke();
    
    /// <summary>
    /// 触发自动通过关卡事件
    /// </summary>
    public void TriggerAutoPassLevel()
        => _onAutoPassLevel?.Invoke();
    /// <summary>
    /// 蝶园改变事件
    /// </summary>
    public void TriggerChangeButterflyGarden()
        => _onButterflyGardenChange?.Invoke();

    /// <summary>
    /// 蝶蛹数量变化事件
    /// ★ 蝶蛹可能在关卡内、限时灯笼奖励、签到、调试等任意入口被加上，
    ///   统一从这里广播，入口的进度条数字与红点才不会停在旧值上。
    /// </summary>
    public void TriggerButterflyPupaChanged()
        => _onButterflyPupaChanged?.Invoke();
    
    public void TriggerChangeHeadIconUpdateEvent()
        => _onChangeHeadIconUpdateUI?.Invoke();
    
    public void TriggerChangeFreeTipsPanel()
        => _onChangeFreeTipsPanel?.Invoke();
    
    
    public void TriggerChessScoreChanged(int currentScore,int diff)
        => _onChessScoreChanged?.Invoke(currentScore, diff);
    public void TriggerHighlightHeaderUI(bool isHighlight)
        => _onHighlightHeaderUI?.Invoke(isHighlight);
    public void TriggerHighlightGoldAndEnergy(bool isHighlight)
        =>_onHighlightGoldAndEnergy?.Invoke(isHighlight);

    public void TriggerAwardClaimed()
        => _onAwardClaimed?.Invoke();

    public void TriggerAwardScreenClosed()
        => _onAwardScreenClosed?.Invoke();

    // ===== 同步自 WT 1.9.8 =====
    public void TriggerBeginnerBonusClaimed()
        => _onBeginnerBonusClaimed?.Invoke();
    public void TriggerEmojiStateChanged(bool isOn)
        => _onEmojiStateChanged?.Invoke(isOn);

    
    public void TriggerLargeTextStateChanged(bool isOn)
        => OnLargeTextStateChanged?.Invoke(isOn);
    #endregion
}