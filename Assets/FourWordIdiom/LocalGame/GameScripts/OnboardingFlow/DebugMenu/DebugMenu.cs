using UnityEngine;
using UnityEngine.UI;
using System.Net.Mail;
using System.Net;
using System;
using System.Collections;
using System.IO;
using Middleware;

using UnityEngine.Networking;
using UnityEngine.Serialization;


public class DebugMenu : UIWindow
{
    [SerializeField] private Button CloseBtn;

    [SerializeField] private Button PassStageBtn; // 一键通关     
    [SerializeField] private Button ReSetGameBtn; //清空存档
    [SerializeField] private Button MailBtn; 

    [SerializeField] private Button AddGoldBtn; //增加金币
    [SerializeField] private Button EnterStageBtn; // 跳关   
    [SerializeField] private Button ChessStageBtn; // 跳关   
    [SerializeField] private Button ChessEBtn; // 拼字E值   
    [FormerlySerializedAs("AddResetToolBtn")]
    [SerializeField] private Button AddRocketToolBtn; //火箭道具（LimitRewordType.AutoComplete / toolInfo[104]）
    [SerializeField] private Button AddHintToolBtn; //提示道具
    [SerializeField] private Button AddButterflyToolBtn; //蝴蝶道具
    [SerializeField] private Button setAbBtButton; //设置AB包
    [SerializeField] private Button SeeAdsBtn; //蝴蝶道具
    [SerializeField] private Button FindPuzzleBtn; //蝴蝶道具
    [SerializeField] private Button OnlineTimeBtn; //蝴蝶道具
    [SerializeField] private Button LightLimtBtn; //蝴蝶道具
    [SerializeField] private Button UseButterflyBtn; //蝴蝶道具
    
    [SerializeField] private Button AddPupaBtn;
    [SerializeField] private Button AddGoldLeafBtn;
    [SerializeField] private Button AddStreakWinDays;
    [SerializeField] private Button GetAllHeadIcons;
    [SerializeField] private Button PushTestBtn;
    [SerializeField] private Toggle AutoToggle;
    
    [SerializeField] private Button AddZenScoreBtn;
    [SerializeField] private Button AddComboCountBtn;
    [SerializeField] private Button AddCollectLeafBtn;
    [SerializeField] private Button AddBreakIceBtn;
    [SerializeField] private Button AddPickFlowerBtn;
    [SerializeField] private Button AddPerfectBtn;
    [SerializeField] private Button SetInsertAdsBtn;
    [SerializeField] private Button SetStageTimeBtn; // 设置当前关卡倒计时剩余时间（秒）
    [SerializeField] private Button SetFishVBtn; // GM：设置竞速 AI 的 V 值 = 前 9 关通关时间（秒）
    [SerializeField] private Button OpenIapBtn; // 直接弹出「复购礼包」弹窗（AdsDiscountScreen）

    public InputField EmailText; 
    public Text FPSText; 
    public Text logText; // 用于显示日志信息的 UI 文本 
    private bool isRebuilding = false;
    private string ABName;


    // private float deltaTime;
    // private int frameCount;
    private float totalTime;

    protected override void Awake()
    {
        base.Awake();
        InitializeButtons();
        //detailPanel.SetActive(false); // 隐藏详细信息面板
    }

    protected override void OnEnable()
    {           
        // 注册日志回调
        Application.logMessageReceived += HandleLog;
        HandleLog("","",LogType.Log);
        InitUIData();
    }

    protected void InitializeButtons()
    {
        AutoToggle.onValueChanged.AddListener(OnAutoToggleValueChanged);
        CloseBtn.AddClickAction(OnCloseBtn);
        MailBtn.AddClickAction(SendMail);
        EnterStageBtn.AddClickAction(OnEnterStageClick);
        ChessStageBtn.AddClickAction(OnChessStageClick);
        AddGoldBtn.AddClickAction(OnAddGoldClick);
        AddRocketToolBtn.AddClickAction(AddRocketCountClick);
        AddHintToolBtn.AddClickAction(AddHintCountClick);
        AddButterflyToolBtn.AddClickAction(AddButterflyCountClick);
        ReSetGameBtn.AddClickAction(OnReSetClick);
        PassStageBtn.AddClickAction(OnPassStageClick);
        SeeAdsBtn.AddClickAction(OnSeeAdsClick);
        FindPuzzleBtn.AddClickAction(OnFindPuzzleClick);
        OnlineTimeBtn.AddClickAction(OnLineTimeTaskClick);
        LightLimtBtn.AddClickAction(OnLightLimitClick);
        UseButterflyBtn.AddClickAction(OnUserButterflyClick);
      
        AddPupaBtn.AddClickAction(OnAddPupaClick);
        ChessEBtn.AddClickAction(OnChessEnergyClick);
        setAbBtButton.AddClickAction(OnSetABBtnClick);
        AddGoldLeafBtn.AddClickAction(OnAddGoldLeafClick);
        AddStreakWinDays.AddClickAction(OnAddStreakWinDays);
        GetAllHeadIcons.AddClickAction(OnGetAllHeadIcons);
        PushTestBtn.AddClickAction(OnPushTestBtn);
        
        AddComboCountBtn.AddClickAction(OnComboCountClick);
        AddCollectLeafBtn.AddClickAction(OnCollectLeafClick);
        AddBreakIceBtn.AddClickAction(OnBreakIceClick);
        AddPickFlowerBtn.AddClickAction(OnPickFlowerClick);
        AddPerfectBtn.AddClickAction(OnPerfectClick);
        AddZenScoreBtn.AddClickAction(OnAddZenCount);
        // 自定义插屏展示次数（输入框填目标次数，点按钮生效）
        if (SetInsertAdsBtn != null)
            SetInsertAdsBtn.AddClickAction(OnSetInsertAdsClick);
        // 设置当前关卡倒计时剩余时间（输入框填秒数，点按钮生效）
        if (SetStageTimeBtn != null)
            SetStageTimeBtn.AddClickAction(OnSetStageTimeClick);
        // GM：设置竞速 AI 的 V 值 = 前 9 关通关时间（输入框填秒数，点按钮生效）
        if (SetFishVBtn != null)
            SetFishVBtn.AddClickAction(OnSetFishVClick);
        // 直接弹出「复购礼包」弹窗（AdsDiscountScreen），不校验任何业务条件
        if (OpenIapBtn != null)
            OpenIapBtn.AddClickAction(OnOpenIapClick);
    }

    /// <summary>
    /// GM：直接弹出「复购礼包」弹窗（AdsDiscountScreen）。
    /// 走 ShopManager.DebugShowRepurchasePopup —— 用户层 / 金币 / 周末 / 冷却 / 已购买 全部跳过，
    /// 礼包按「最近购买的 A → 任意可售礼包」兜底，保证一定能看到界面。
    /// 弹窗前先把 GM 面板收起来，否则会被 GM 面板盖住看不见。
    /// </summary>
    private void OnOpenIapClick()
    {
        if (ShopManager.shopManager == null)
        {
            MessageSystem.Instance.ShowTip("ShopManager 未初始化，无法弹复购礼包");
            return;
        }

        if (SystemManager.Instance != null)
            SystemManager.Instance.HidePanel(PanelType.DebugMenu);

        if (!ShopManager.shopManager.DebugShowRepurchasePopup())
            MessageSystem.Instance.ShowTip("复购礼包展示失败（没有可用礼包），请看日志");
    }

    private void InitUIData()
    {
        InitBtnData(AddGoldBtn,"100");
        InitBtnData(AddRocketToolBtn, "10");
        InitBtnData(AddHintToolBtn, "10");
        InitBtnData(EnterStageBtn, "10");
        InitBtnData(AddButterflyToolBtn, "10");
        InitBtnData(SeeAdsBtn, "10");
        InitBtnData(FindPuzzleBtn, "10");
        InitBtnData(OnlineTimeBtn, "10");
        InitBtnData(LightLimtBtn, "10");
        InitBtnData(UseButterflyBtn, "10");
        InitBtnData(AddPupaBtn, "10");
        InitBtnData(AddGoldLeafBtn, "10");
        InitBtnData(AddStreakWinDays, "10");
        InitBtnData(AddComboCountBtn, "10");
        InitBtnData(AddCollectLeafBtn, "10");
        InitBtnData(AddBreakIceBtn, "10");
        InitBtnData(AddPickFlowerBtn, "10");
        InitBtnData(AddPerfectBtn, "10");
        // 插屏次数默认显示当前本次启动已累计的次数，方便直接改成想要的值
        InitInsertAdsBtnData();
        InitStageTimeBtnData();
        InitFishVBtnData();
        ChessEBtn.GetComponentInChildren<InputField>().text = GameDataManager.Instance.ChessDynamicHardSave.EnergyValue.ToString("0.00");
        ChessStageBtn.GetComponentInChildren<InputField>().text = GameDataManager.Instance.UserData.CurrentChessStage.ToString();
        
        string bagName=GameDataManager.Instance.UserData.ABName=="1"?"B 包":"A 包";
        logText.text = "拼字玩法当前为"+bagName+"\n 其中0为A包 1为B包"; // 清空 UI 文本
    }

    private void OnAutoToggleValueChanged(bool value)
    {
        GameCoreManager.Instance.SetAutoLevelTalbe(value);
    }
    
    
    private void OnSetABBtnClick()
    {
        if (GameDataManager.Instance.UserData.ABName == "1")
        {
            GameDataManager.Instance.UserData.ABName = "0";
        }else 
            GameDataManager.Instance.UserData.ABName = "1";
        
        string bagName=GameDataManager.Instance.UserData.ABName=="1"?"B 包":"A 包";
        ChessStageController.Instance.Initialized();
        ChessDynamicHardManager.Instance.Initialized();
        ABName = GameDataManager.Instance.UserData.ABName;
        logText.text = "拼字玩法当前为"+bagName+"\n 其中0为A包 1为B包"; // 清空 UI 文本
    }
    
    
    private void OnComboCountClick()
    {
        InputField Stagenumtxt = AddComboCountBtn.GetComponentInChildren<InputField>();
        int value = int.Parse(Stagenumtxt.text);
        GameDataManager.Instance.AchieveSaveDataList.UpdateAchieveItemData(AchieveType.DoubleHit1, value);
        MessageSystem.Instance.ShowTip($"添加成功连击数量 {value} 个");
    }
    
    private void OnCollectLeafClick()
    {
        InputField Stagenumtxt = AddCollectLeafBtn.GetComponentInChildren<InputField>();
        int value = int.Parse(Stagenumtxt.text);
        GameDataManager.Instance.AchieveSaveDataList.UpdateAchieveItemData(AchieveType.CollectLeaves1, value);
        MessageSystem.Instance.ShowTip($"添加成功连击数量 {value} 个");
    }
    
    private void OnBreakIceClick()
    {
        InputField Stagenumtxt = AddBreakIceBtn.GetComponentInChildren<InputField>();
        int value = int.Parse(Stagenumtxt.text);
        GameDataManager.Instance.AchieveSaveDataList.UpdateAchieveItemData(AchieveType.BreakIce1, value);
        MessageSystem.Instance.ShowTip($"添加成功连击数量 {value} 个");
    }
    
    private void OnGetAllHeadIcons()
    { 
        for (int i = 25; i < 40; i++)
        {
            GameDataManager.Instance.UserData.AddHeadIcon(i);
        }
        
        EventDispatcher.instance.TriggerChangeGoldUI(0, false);
    }
    
    private void OnPickFlowerClick()
    {
        InputField Stagenumtxt = AddPickFlowerBtn.GetComponentInChildren<InputField>();
        int value = int.Parse(Stagenumtxt.text);
        GameDataManager.Instance.AchieveSaveDataList.UpdateAchieveItemData(AchieveType.PickFlowers1, value);
        MessageSystem.Instance.ShowTip($"添加成功连击数量 {value} 个");
    }
    
    private void OnPerfectClick()
    {
        InputField Stagenumtxt = AddPerfectBtn.GetComponentInChildren<InputField>();
        int value = int.Parse(Stagenumtxt.text);
        GameDataManager.Instance.AchieveSaveDataList.UpdateAchieveItemData(AchieveType.Perfect1, value);
        MessageSystem.Instance.ShowTip($"添加成功连击数量 {value} 个");
    }
    
    /// <summary>
    /// 自定义插屏展示次数（SetInsertAdsBtn）。
    /// 生效对象是 AdRuleManager.InterAdsCount（已成功播放的插屏累计次数，持久化在存档里）：
    /// 依赖它的逻辑会立刻按新值走 —— 破冰礼包「插屏 &gt; 3」、结算礼包调度的次数入参等。
    /// 该值会写入存档，重启游戏后依然生效；改回 0 即可重置。
    /// </summary>
    private void OnSetInsertAdsClick()
    {
        if (AdRuleManager.Instance == null)
        {
            MessageSystem.Instance.ShowTip("AdRuleManager 未初始化，无法设置插屏次数");
            return;
        }

        InputField numText = SetInsertAdsBtn != null ? SetInsertAdsBtn.GetComponentInChildren<InputField>() : null;
        if (numText == null || !int.TryParse(numText.text, out int value) || value < 0)
        {
            MessageSystem.Instance.ShowTip("请输入有效的插屏次数（≥0 的整数）");
            return;
        }

        int current = AdRuleManager.Instance.SetInterAdsCount(value);
        numText.text = current.ToString();
        MessageSystem.Instance.ShowTip($"插屏展示次数已设为 {current}（已存档）");
    }

    /// <summary>
    /// 「设置插屏次数」输入框初始化：默认填当前已累计的插屏次数（存档值）。
    /// </summary>
    private void InitInsertAdsBtnData()
    {
        if (SetInsertAdsBtn == null) return;

        InputField numText = SetInsertAdsBtn.GetComponentInChildren<InputField>();
        if (numText == null) return;

        int current = AdRuleManager.Instance != null ? AdRuleManager.Instance.InterAdsCount : 0;
        numText.text = current.ToString();
    }

    /// <summary>
    /// 「设置关卡剩余时间」输入框初始化：在关内就填当前实际剩余秒数，否则填待应用的预设值（没有则 10）。
    /// </summary>
    private void InitStageTimeBtnData()
    {
        if (SetStageTimeBtn == null) return;

        InputField numText = SetStageTimeBtn.GetComponentInChildren<InputField>();
        if (numText == null) return;

        float seconds = 10f;
        if (IsInChessLevel())
        {
            seconds = ChessPlayArea.Instance.DebugRemainingTime;
        }
        else if (ChessPlayArea.HasPendingDebugRemainingTime)
        {
            seconds = ChessPlayArea.PendingDebugRemainingTime;
        }

        numText.text = Mathf.CeilToInt(Mathf.Max(0f, seconds)).ToString();
    }

    /// <summary>当前是否正在拼字关卡内（只有拼字玩法有局内倒计时）</summary>
    private static bool IsInChessLevel()
    {
        return ChessPlayArea.Instance != null
               && SystemManager.Instance != null
               && SystemManager.Instance.PanelIsShowing(PanelType.ChessPlayArea);
    }

    /// <summary>
    /// 调试：设置当前关卡倒计时剩余时间（秒）。填 0 表示立刻走「时间到」流程。
    ///
    /// 两条路径（DebugMenu 只能从首页 GM 按钮打开，进关后 HeaderSection 会被隐藏）：
    ///   1) 正在拼字关内 → 立刻改本关剩余时间（连击/破冰等其它逻辑不受影响）；
    ///   2) 不在关内 → 记成预设值，由 ChessPlayArea.SetupGameData 在进关时消费一次，
    ///      作为本关的初始剩余时间（只在这一次这一局生效，不改存档里的关卡进度）。
    /// 六边形/方块玩法本身没有倒计时，此按钮对它无效。
    /// </summary>
    private void OnSetStageTimeClick()
    {
        InputField numText = SetStageTimeBtn != null ? SetStageTimeBtn.GetComponentInChildren<InputField>() : null;
        if (numText == null || !float.TryParse(numText.text, out float seconds) || seconds < 0f)
        {
            MessageSystem.Instance.ShowTip("请输入有效的剩余秒数（≥0，0 = 立即超时）");
            return;
        }

        if (IsInChessLevel())
        {
            ChessPlayArea.Instance.DebugSetRemainingTime(seconds);
            numText.text = Mathf.CeilToInt(seconds).ToString();
            MessageSystem.Instance.ShowTip(seconds <= 0f
                ? "已设为立即超时，下一帧走「时间到」流程"
                : $"当前关卡剩余时间已设为 {Mathf.CeilToInt(seconds)} 秒");
            return;
        }

        ChessPlayArea.SetPendingDebugRemainingTime(seconds);
        numText.text = Mathf.CeilToInt(seconds).ToString();
        MessageSystem.Instance.ShowTip(seconds <= 0f
            ? "当前不在拼字关卡内，已预设：进入下一关时立即超时"
            : $"当前不在拼字关卡内，已预设：进入下一关时剩余 {Mathf.CeilToInt(seconds)} 秒");
    }

    /// <summary>「设置竞速通关时间」输入框初始化：显示当前生效的平均通关值 a（秒），方便在它基础上改。</summary>
    private void InitFishVBtnData()
    {
        if (SetFishVBtn == null) return;
        InputField numText = SetFishVBtn.GetComponentInChildren<InputField>();
        if (numText == null) return;

        float a = FishInfoController.Instance != null ? FishInfoController.Instance.GetAverageClearTime() : 0f;
        numText.text = a.ToString("0.#");
    }

    /// <summary>
    /// GM：设置竞速 AI 的 V 值 = 前 9 关通关时间（秒）。输入框填秒数（>0），点按钮把最近 9 关
    /// 通关时长采样全部写成该值 → 中位数 a = 该值 → 机器人到终点时间 T = a × 时间系数 × 10；
    /// 同时按「通关时长 ÷ 当前轮目标词量」折算 V（秒/词）写入 9 条速度采样。
    /// 已匹配的机器人立即重建时间线；立即存档，重开游戏仍生效；之后正常通关会追加新采样逐步覆盖。
    /// </summary>
    private void OnSetFishVClick()
    {
        InputField numText = SetFishVBtn != null ? SetFishVBtn.GetComponentInChildren<InputField>() : null;
        if (numText == null || !float.TryParse(numText.text, out float seconds) || seconds <= 0f)
        {
            MessageSystem.Instance.ShowTip("请输入有效的前 9 关通关时间（秒，>0）");
            return;
        }

        if (FishInfoController.Instance == null || GameDataManager.Instance?.FishUserSave == null)
        {
            MessageSystem.Instance.ShowTip("竞速数据未初始化，无法设置通关时间");
            return;
        }

        FishInfoController.Instance.DebugSetRaceClearTime(seconds);
        numText.text = seconds.ToString("0.#");
        float a = FishInfoController.Instance.GetAverageClearTime();
        MessageSystem.Instance.ShowTip($"前 9 关通关时间已设为 {seconds:0.#} 秒（a={a:0.#}s，AI 到达时间 T=a×时间系数×10）");
    }

    private void OnAddZenCount()
    {
        InputField Stagenumtxt = AddZenScoreBtn.GetComponentInChildren<InputField>();
        int value = int.Parse(Stagenumtxt.text);

        int old = GameDataManager.Instance.UserData.overallZenScore;
        GameDataManager.Instance.UserData.overallZenScore = value;
        
        MessageSystem.Instance.ShowTip($"添加成功  原分数{old}, 最新{GameDataManager.Instance.UserData.overallZenScore}");
        
        GameDataManager.Instance.CommitGameData();
    }
    
    private void OnPushTestBtn()
    {
        string codePointStr = "1F60A";
        int code = Convert.ToInt32(codePointStr, 16);
        string emoji = char.ConvertFromUtf32(code);
        Game.self.Pushs.Push("成语消：禅意之境",emoji+"成语消：禅意之境 推送测试！！！！！");
    }
    
    private void OnAddStreakWinDays()
    { 
        InputField Stagenumtxt = AddStreakWinDays.GetComponentInChildren<InputField>();
        int value = int.Parse(Stagenumtxt.text);
        
        GameDataManager.Instance.UserData._signSaveData.AddDodaySigneDays(value);

        StreakManager.Instance.UpdateWinStreak();
        
        if (value > 30&&GameDataManager.Instance.UserData._signSaveData.winAwardClaims.Count>=3)
            GameDataManager.Instance.UserData._signSaveData.winAwardClaims.Clear();
        
        EventDispatcher.instance.TriggerChangeGoldUI(0, false);
    }
    
    private void OnAddGoldLeafClick()
    {
        InputField Stagenumtxt = AddGoldLeafBtn.GetComponentInChildren<InputField>();
        int value = int.Parse(Stagenumtxt.text);
        GameDataManager.Instance.UserData.UpdateGoldLeaf(value,
            message: string.Empty, reasonIndex: ResReason.IdxDebug, reasonCategory: ResReason.Other);
        MessageSystem.Instance.ShowTip($"添加成功 {value} 个");
    }

    private void InitBtnData(Button button, string count)
    {
        InputField Stagenumtxt = button.GetComponentInChildren<InputField>();
        string value = Stagenumtxt.text;
        if (string.IsNullOrEmpty(value))
        {
            Stagenumtxt.text = count;
        }
    }
    private void OnAddPupaClick()
    {
        InputField Stagenumtxt = AddPupaBtn.GetComponentInChildren<InputField>();
        int value = int.Parse(Stagenumtxt.text);
        GameDataManager.Instance.ButterflyData.AddPupa(value);
        MessageSystem.Instance.ShowTip($"添加成功 {value} 个");
    }
    
    private void OnUserButterflyClick()
    {
        InputField Stagenumtxt = UseButterflyBtn.GetComponentInChildren<InputField>();
        int value = int.Parse(Stagenumtxt.text);
        DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedUseButterflyTool,value);
    }
    
    private void OnLightLimitClick()
    {
        InputField Stagenumtxt = LightLimtBtn.GetComponentInChildren<InputField>();
        int value = int.Parse(Stagenumtxt.text);
        DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedLightLimit,value);
    }
    
    private void OnLineTimeTaskClick()
    {
        InputField Stagenumtxt = OnlineTimeBtn.GetComponentInChildren<InputField>();
        int value = int.Parse(Stagenumtxt.text);
        DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedOnlineTime,value);
    }

    private void OnSeeAdsClick()
    {
        InputField Stagenumtxt = SeeAdsBtn.GetComponentInChildren<InputField>();
        int value = int.Parse(Stagenumtxt.text);
        DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedSeeAds,value);
    }
    
    private void OnFindPuzzleClick()
    {
        InputField Stagenumtxt = FindPuzzleBtn.GetComponentInChildren<InputField>();
        int value = int.Parse(Stagenumtxt.text);
        DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedFindWord,value);
        LimitTimeManager.Instance.UpdateLimitProgress(value);
        GameDataManager.Instance.FishUserSave.UpdateFishProgress(value);
    }
    private void OnChessEnergyClick()
    {
        InputField Stagenumtxt = ChessEBtn.GetComponentInChildren<InputField>();
        float value = float.Parse(Stagenumtxt.text);
        // 调试设 E 值时一并打开 IsEnergy，否则 CheckLevelHardChange 会直接返回 0，看不到任何效果
        GameDataManager.Instance.ChessDynamicHardSave.IsEnergy = true;
        GameDataManager.Instance.ChessDynamicHardSave.SetEnergy(value);
        GameDataManager.Instance.ChessDynamicHardSave.SaveData();
        Debug.Log($"<color=#00FFFF>[调试]</color> 拼字动态难度已强制开启：IsEnergy=true, E={value}");
    }
    
    private void OnPassStageClick()
    {
        GameDataManager.Instance.UserData.UpdateHexStage();
        //EventManager.OnChangeLanguageUpdateUI?.Invoke();
        MessageSystem.Instance.ShowTip("通关成功！");
        DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedPassLevel,1);
    }

    private void OnReSetClick()
    {           
        GameDataManager.Instance.WipeAllGameData();            

        // ★ 复购/破冰礼包的本地记录（礼包A、支付调起次数、弹窗倒计时截止、冷却与已弹次数）存在 PlayerPrefs，
        //   WipeAllGameData 只删 persistentDataPath 下的存档文件，删不到它们 → 这里要单独清
        if (ShopManager.shopManager != null)
            ShopManager.shopManager.ClearPromotionLocalData("GM重置游戏数据");

        // ★ 存档已整体归零（limitShopItems 换成空表），商店的运行时缓存必须一起重建：
        //   否则缓存里全是"表外孤儿"，之后加的曝光失败分 / 购买计数都写不回去，
        //   重进界面也仍按重置前的展示记录做决策 → 表现为"失败分没生效、重启后归零"。
        if (ShopManager.shopManager != null)
            ShopManager.shopManager.OnGameDataWiped("GM重置游戏数据");

        //EventDispatcher.instance.TriggerChangeGoldUI(0,false);
        //EventDispatcher.OnChangeLanguageUpdateUI?.Invoke();
        StageHexController.Instance.LimitPuzzlecount = 0;
        LimitTimeManager.Instance.UpdateLimitTimeBtnUI();
        //AdsManager.Instance.HideBannerAd();
        DailyTaskManager.Instance.GetTaskSaveData();
        DailyTaskManager.Instance.isResetDailyTask = true;

        //同步到服务器
        GameDataManager.Instance.CommitGameData();
       
        GameDataManager.Instance.UserData.ABName = ABName;
        ChessStageController.Instance.ClearCurrentLevelSave();
    }

    /// <summary>
    /// 统一的"增加道具"逻辑（火箭 / 提示 / 蝴蝶共用）。
    /// 火箭在道具系统里就是「自动完成本关」= LimitRewordType.AutoComplete（toolInfo[104]），
    /// 商店购买、领奖、埋点都走这个类型，所以没有单独的"重置"道具。
    /// </summary>
    private void AddToolCount(LimitRewordType type, Button btn, string toolName, int toolId)
    {
        InputField numText = btn != null ? btn.GetComponentInChildren<InputField>() : null;
        if (numText == null || !int.TryParse(numText.text, out int value) || value == 0)
        {
            MessageSystem.Instance.ShowTip($"请输入有效的{toolName}数量");
            return;
        }

        UserData user = GameDataManager.Instance.UserData;
        user.UpdateTool(type, value, $"DebugMenu增加{toolName}",
            reasonIndex: ResReason.IdxDebug, reasonCategory: ResReason.Other);
        GameDataManager.Instance.CommitGameData();

        // 同步刷新大厅/关卡里的道具数量
        if (EventDispatcher.instance != null)
        {
            EventDispatcher.instance.TriggerChangeGoldUI(0, false);
        }

        int current = 0;
        if (user.toolInfo != null && user.toolInfo.TryGetValue(toolId, out ToolInfo info) && info != null)
        {
            current = info.count;
        }

        string delta = value > 0 ? "+" + value : value.ToString();
        MessageSystem.Instance.ShowTip($"{toolName}{delta}，当前 {current}");
    }

    /// <summary>火箭道具（自动完成本关）</summary>
    private void AddRocketCountClick()
    {
        AddToolCount(LimitRewordType.AutoComplete, AddRocketToolBtn, "火箭道具", 104);
    }

    /// <summary>蝴蝶道具</summary>
    private void AddButterflyCountClick()
    {
        AddToolCount(LimitRewordType.Butterfly, AddButterflyToolBtn, "蝴蝶道具", 103);
    }

    /// <summary>提示（放大镜）道具</summary>
    private void AddHintCountClick()
    {
        AddToolCount(LimitRewordType.Tipstool, AddHintToolBtn, "提示道具", 102);
    }

    private void OnAddGoldClick()
    {
        InputField Stagenumtxt = AddGoldBtn.GetComponentInChildren<InputField>();
        int Stagenum = int.Parse(Stagenumtxt.text);
        GameDataManager.Instance.UserData.UpdateGold(Stagenum,
            reasonIndex: ResReason.IdxDebug, reasonCategory: ResReason.Other);

        MessageSystem.Instance.ShowTip("金币增加成功！");
    }

    private void OnEnterStageClick()
    {
        InputField Stagenumtxt = EnterStageBtn.GetComponentInChildren<InputField>();
        int Stagenum = int.Parse(Stagenumtxt.text);
        
        if (Stagenum < 1)
        {
            MessageSystem.Instance.ShowTip("关卡编号无效");
        }
        
        //设置关卡数据 向前跳转关卡后，进度需要跟关卡同步；向后跳关不需要同步
        if (Stagenum > GameDataManager.Instance.UserData.CurrentHexStage)
        {
            GameDataManager.Instance.UserData.UpdateHexStage(Stagenum,true);
        }
        StageHexController.Instance.IsFirstEnterStage = true;
        StageHexController.Instance.SetStageData(Stagenum);
        StageHexController.Instance.IsGMEnterStage = true;

        OnPlayClick();
        //EventManager.RequestChangeBack(true);
    }
    private void OnChessStageClick()
    {
        InputField Stagenumtxt = ChessStageBtn.GetComponentInChildren<InputField>();
        int Stagenum = int.Parse(Stagenumtxt.text);
        
        if (Stagenum < 1)
        {
            MessageSystem.Instance.ShowTip("关卡编号无效");
        }
        
        //设置关卡数据 向前跳转关卡后，进度需要跟关卡同步；向后跳关不需要同步
        if (Stagenum > GameDataManager.Instance.UserData.CurrentChessStage)
        {
            GameDataManager.Instance.UserData.UpdateChessStage(Stagenum,true);
        }
        ChessStageController.Instance.SetStageData(Stagenum);

        SystemManager.Instance.HidePanel(PanelType.HeaderSection,true,()=> SystemManager.Instance.ShowPanel(PanelType.ChessPlayArea));
        SystemManager.Instance.HidePanel(PanelType.PrimaryInterface);
        Close();
        //EventManager.RequestChangeBack(true);
    }
    private void OnPlayClick()
    {
        SystemManager.Instance.HidePanel(PanelType.HeaderSection,true,EnterStageClick);
        SystemManager.Instance.HidePanel(PanelType.PrimaryInterface);
        Close();
    }

    private void EnterStageClick()
    {
        //StageController.Instance.SetStageData(StageController.Instance.CurStageData.StageId);
        SystemManager.Instance.ShowPanel(PanelType.HexGamePlayArea);
        //EventManager.RequestChangeBack(true);
    }
    
    
    private void HandleLog(string logString, string stackTrace, LogType type)
    {
        if (isRebuilding) return; // 如果正在重建，则直接返回

        isRebuilding = true;

        // 添加新日志信息
        LogManager.Instance.logBuilder.AppendLine(logString);
        // 限制文本长度，避免文本过大
        const int maxLogLength = 8000; // 设置最大日志长度
        if (LogManager.Instance.logBuilder.Length > maxLogLength)
        {
            // 删除旧的内容，保留最新的部分
            LogManager.Instance.logBuilder.Remove(0, LogManager.Instance.logBuilder.Length - maxLogLength);
        }

        // 更新 UI 文本
        if (logText != null)
        {
            logText.text = LogManager.Instance.logBuilder.ToString();
        }
        isRebuilding = false;
    }
    
    
       private async void SendMail()
        {        
            // 日志文件路径           
            string logFilePath = Path.Combine(Application.persistentDataPath, "logs/log_0.txt");

            // 设置 SMTP 服务器信息
            string smtpAddress = "smtp.qq.com"; // QQ 邮箱的 SMTP 地址
            int portNumber = 587; // 使用 TLS 的端口号
            bool enableSSL = true; // 是否启用 SSL

            // 发送者和接收者的电子邮件地址
            string emailFrom = "f2608544640@foxmail.com"; // 发送者的QQ邮箱
            string password = "grwdqvewgxwzeagc"; // QQ邮箱的授权码
            string emailTo = "f2608544640@foxmail.com"; // 接收者的邮箱
            string subject = EmailText.text;
            string body = "Please find the attached log file.";

            MessageSystem.Instance.ShowTip("邮件已发送！");
            MailBtn.enabled = false;

            // 创建邮件
            using (MailMessage mail = new MailMessage())
            {
                mail.From = new MailAddress(emailFrom);
                mail.To.Add(emailTo);
                mail.Subject = subject;
                mail.Body = body;
                mail.IsBodyHtml = true; // 如果邮件内容是 HTML 格式，设置为 true

                // 添加日志文件作为附件
                if (File.Exists(logFilePath))
                {
                    Attachment attachment = new Attachment(logFilePath);
                    mail.Attachments.Add(attachment);
                }
                else
                {
                    Console.WriteLine("Log file does not exist.");
                    MailBtn.enabled = true;
                    return;
                }

                // 发送邮件
                using (SmtpClient smtp = new SmtpClient(smtpAddress, portNumber))
                {
                    smtp.Credentials = new NetworkCredential(emailFrom, password);
                    smtp.EnableSsl = enableSSL; // 启用 SSL
                    //try
                    //{
                        await smtp.SendMailAsync(mail);  // 使用异步发送邮件
                    //}
                    //catch (Exception ex)
                    //{
                    //    Console.WriteLine("Error sending email: " + ex.Message);
                    //}
                }
            }

            MailBtn.enabled = true;
        }


    public void ShowDetail(string logEntry)
    {
        //detailText.text = logEntry; // 显示详细信息
        //detailPanel.SetActive(true); // 显示详细信息面板
    }

    public void ClearLogs()
    {
        //LogSystem.Instance.logBuilder.Clear();
        if (logText != null)
        {
            logText.text = string.Empty; // 清空 UI 文本
        }
        //File.WriteAllText(logFilePath, string.Empty); // 清空文件
    }

    public void HideDetailPanel()
    {
        //detailPanel.SetActive(false); // 隐藏详细信息面板
    }

    private void OnCloseBtn()
    {
        SystemManager.Instance.HidePanel(PanelType.DebugMenu);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        Application.logMessageReceived -= HandleLog;
    }

}



