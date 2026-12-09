using System;
using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class HeaderSection : UIWindow
{
    [Header("GM工具按钮")]
    public Button GmBtn;
    
    [Header("显隐控制")] 
    public Button BackBtn;
    public Button LevelPuzzleBtn;
    public GameObject Gap;
    
    [Header("体力系统")]
    public Button energyBtn;
    public Text energyTxt;
    public Text energyTimer;
    public GameObject energyAdd;
    
    [Header("蝶蛹进度")] 
    public Button PupaTable;
    public Text Pupatxt;
    
    [Header("金币钮组")]
    public Button ShopBtn;
    public GameObject GoldImage;
    public Text Goldtxt;    
    public GameObject addObj;
    public GameObject redpoint;
    public GameObject sale;
    public Text discountText;
    
    [Header("未知的")]
    public GameObject GoldLeafredpoint;

    private bool _isShowEnergyAdd = true;
    
    // 缓存金币文本的最原始缩放值
    private Vector3 _originalGoldTextScale = Vector3.zero;

    // ======================= 无限体力缓存 =======================
    private bool _isUnlimitedEnergyActive;
    private double _unlimitedEnergyRemainSeconds;

    protected override void InitializeUIComponents()
    {
        BackBtn.onClick.AddListener(OnBackClick);
        ShopBtn.AddVibraClickAction(OnShopClick);
#if Unity_ShowLog || UNITY_EDITOR
        GmBtn.AddClickAction(OnGmClick, "", false);
#endif
        LevelPuzzleBtn.AddClickAction(OnClickStagePuzzleScreen);
        PupaTable.AddClickAction(()=>SystemManager.Instance.ShowPanel(PanelType.ButterflyHome));
        energyBtn.AddClickAction(()=> SystemManager.Instance.ShowPanel(PanelType.EnergyScreen));
    }

    protected void Start()
    {
        if (Goldtxt != null)
        {
            _originalGoldTextScale = Goldtxt.transform.localScale;
        }
        
        InitUI();
        ThemeManager.Instance.CheckAndUpdateSkinRedPoint();
    }

    private Coroutine _coinAnimCoroutine;

    /// <summary>「关内词语」按钮显隐轮询协程句柄（OnDisable 用它 StopCoroutine；CancelInvoke 对协程无效）。</summary>
    private Coroutine _levelPuzzleCoroutine;
    
    private void InitUI(int value=0,bool isanim=false)
    {
        if(GameDataManager.Instance==null) return;
        
        if (_coinAnimCoroutine != null)
        {
            StopCoroutine(_coinAnimCoroutine);
            if (_originalGoldTextScale != Vector3.zero)
            {
                Goldtxt.transform.localScale = _originalGoldTextScale;
            }
        }
        if(isanim)
        {
            _coinAnimCoroutine = StartCoroutine(AnimateCoinAddition(value));
        }
        else
        {
            Goldtxt.text = GameDataManager.Instance.UserData.Gold.ToString();
        }
        
        // 红点（进店消费入口角标）
        // 同步自 WT 1.9.8：总榜未就绪（CanIsLaunch=false）时先不亮商店红点，避免启动瞬间闪一下
        // ★ 补充（2026-11-21）：金币栏入口红点同样要「通关第 19 关」之后才允许出现，
        //   与金币栏上方的活动礼包角标同一门槛，避免新玩家开局就被红点引导进店。
        bool shopEntryUnlocked = ShopManager.shopManager != null && ShopManager.shopManager.IsShopEntryRedPointUnlocked();
        redpoint.SetActive(shopEntryUnlocked
                           && !GameDataManager.Instance.UserData.isHideShopRedPoint
                           && GameDataManager.Instance.OverallRank.CanIsLaunch);

        // ★ 节日/周末礼包角标：有活动礼包时 sale 显示并展示礼包标签
        RefreshActivityBadge();
    }

    /// <summary>
    /// 刷新商店顶部的节日/周末促销角标：
    ///  - 有活动礼包（节日/周末礼包）：sale 显示，discountText 显示礼包标签；
    ///  - 无活动礼包：sale 隐藏。
    /// </summary>
    /// <summary>
    /// 刷新商店顶部的节日/周末促销角标：
    ///  - 有活动礼包（节日/周末礼包）且未进店消费：sale 显示，discountText 显示"节日X折"或"周末X折"；
    ///  - 无活动礼包 or 已进店消费（跨天自动重置）：sale 隐藏。
    /// </summary>
    private void RefreshActivityBadge()
    {
        ShopEntryBadgeInfo info = null;
        if (ShopManager.shopManager != null)
        {
            // ★ 改为调用 GetHeaderActivityBadge()，返回文案为"节日X折"/"周末X折"，且进店消失
            info = ShopManager.shopManager.GetHeaderActivityBadge();
        }

        bool show = info != null && info.showBadge;

        if (sale != null)
        {
            if (sale.activeSelf != show)
                sale.SetActive(show);
        }

        if (show && discountText != null)
        {
            discountText.text = info.text;
            Debug.Log($"[Shop][HeaderSection] 活动礼包角标: {info.text} (pack={info.pack?.produceNameId})");
        }
        else
        {
            Debug.Log("[Shop][HeaderSection] 无活动礼包或已进店消费，隐藏促销角标");
        }
    }
    
    private IEnumerator AnimateCoinAddition(int amount)
    {
        int startValue = GameDataManager.Instance.UserData.Gold-amount;
        int targetValue = GameDataManager.Instance.UserData.Gold;
        float duration = 0.35f;
        float elapsed = 0f;
        float maxScaleAmount = 0.5f;
        
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            int currentValue = Mathf.RoundToInt(Mathf.Lerp(startValue, targetValue, t));
            Goldtxt.text = currentValue.ToString();
            float scaleCurve = Mathf.Sin(t * Mathf.PI); 
            Goldtxt.transform.localScale = _originalGoldTextScale * (1f + scaleCurve * maxScaleAmount);
            yield return null;
        }
        Goldtxt.text = targetValue.ToString();
        Goldtxt.transform.localScale = _originalGoldTextScale;
    }

    protected override void OnEnable()
    {
        if (GoldLeafredpoint != null)
        {
            GoldLeafredpoint.SetActive(ThemeManager.Instance.IsSkinRedPointActive);
        }
        CustomFlyInManager.Instance.GoldObj= GoldImage.gameObject;
        // ★ 顶栏金币图标也作为奖励飞入落点登记：主页/结算页等没有商店资源栏的场景靠它收落
        if (GoldImage != null)
            CustomFlyInManager.Instance.RegisterAwardTarget(LimitRewordType.Coins, GoldImage.transform);
        ThemeManager.Instance.OnSkinRedPointChanged += OnRedPointChanged;
        EventDispatcher.instance.OnUpdateLayerCoin += UpdateCoinLayer;
        EventDispatcher.instance.OnChangeGoldUI += InitUI;
        EventDispatcher.instance.OnChangeTopRaycast += ChangeTopRaycast;
        EventDispatcher.instance.OnHighlightHeaderUI += HighlightEnergy;
        EventDispatcher.instance.OnHighlightGoldAndEnergy += HighlightGoldAndEnergy;
        
        ApplyLayoutByPanels();

        if (_levelPuzzleCoroutine != null)
        {
            StopCoroutine(_levelPuzzleCoroutine);
            _levelPuzzleCoroutine = null;
        }
        _levelPuzzleCoroutine = StartCoroutine(CheckLevelPuzzleVisibility());
    }

    /// <summary>
    /// 按「当前还开着哪些面板」重算顶栏布局（主页 / 关卡内 / 结算页各一套）。
    /// 从 OnEnable 抽出来，供侧滑退出关卡后强制刷新使用：那时顶栏往往是 active 的，
    /// OnEnable 不会重跑，布局会停在关卡页形态（返回键 + 蝶蛹、没有商店/体力按钮）。
    /// </summary>
    private void ApplyLayoutByPanels()
    {
        if (SystemManager.Instance == null) return;

        bool ishomeshow = SystemManager.Instance.PanelIsShowing(PanelType.PrimaryInterface);
        GmBtn.gameObject.SetActive(ishomeshow);
        BackBtn.gameObject.SetActive(!ishomeshow);
        energyBtn.gameObject.SetActive(ishomeshow);
        ShopBtn.gameObject.SetActive(ishomeshow);
        PupaTable.gameObject.SetActive(false);

        if (SystemManager.Instance.PanelIsShowing(PanelType.StageFinishView) || SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView))
        {
            BackBtn.GetComponent<Image>().sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("UI_Icon_Home");
        }
        else
        {
            BackBtn.GetComponent<Image>().sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("UI_Icon_back");
        }
        EventDispatcher.instance.TriggerChangeTopRaycast(true);
        EventDispatcher.instance.TriggerChangeGoldUI(0, false);

        // ★ 2026-11-30：「关内词语」按钮的显隐**只由** CheckLevelPuzzleVisibility 收口，
        //   这里不再逐分支 SetActive。原来结算分支无条件 SetActive(true)，紧接着协程又把
        //   alpha 归零、0.8s 后才重新淡入，表现为「出现→消失→出现」的闪烁。
        if (SystemManager.Instance.PanelIsShowing(PanelType.GamePlayArea) || SystemManager.Instance.PanelIsShowing(PanelType.HexGamePlayArea))
        {
            BackBtn.gameObject.SetActive(true);
            PupaTable.gameObject.SetActive(StageHexController.Instance.CurStageData.PupaDatas != null);
            if (StageHexController.Instance.CurStageData.PupaDatas != null && !GameDataManager.Instance.ButterflyData.IsOpenButterfly)
            {
                GameDataManager.Instance.ButterflyData.IsOpenButterfly = true;
            }
        }
        else if (SystemManager.Instance.PanelIsShowing(PanelType.ChessPlayArea))
        {
            ShopBtn.gameObject.SetActive(false);

            if (ChessStageController.Instance.CurrStageData.PupaDatas != null && !GameDataManager.Instance.ButterflyData.IsOpenButterfly)
            {
                GameDataManager.Instance.ButterflyData.IsOpenButterfly = true;
            }
        }
        else if (SystemManager.Instance.PanelIsShowing(PanelType.StageFinishView))
        {
            BackBtn.gameObject.SetActive(true);
            ShopBtn.gameObject.SetActive(true);
        }
        else if (SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView))
        {
            BackBtn.gameObject.SetActive(true);
            ShopBtn.gameObject.SetActive(true);
        }

        InitPupaUI();
        InitEnergyUI();
    }

    /// <summary>顶栏隐藏动画（Animator 状态名），用于判断面板是否「active 但实际看不见」。</summary>
    private const string HeaderHideStateName = "Hide";

    /// <summary>
    /// 把顶栏强制拉回「主页可见」形态。侧滑 / 退出关卡回大厅后调用。
    ///
    /// 为什么不能只靠 ShowPanel：
    ///   ① 面板可能本来就是 active，只是 Animator 停在 Hide 状态（隐藏动画末尾的 SetActive(false) 没跑到），
    ///      ShowPanel 对已激活对象只会 SetActive(true)，不会触发 OnEnable，于是「显示」了却依然看不见；
    ///   ② 面板可能停在关卡内布局——OnEnable 是按「当前还开着哪些面板」分支的，
    ///      如果拉顶栏时关卡面板的关闭动画还没跑完，读到的就是「关卡内」，顶栏会被摆成返回键 + 蝶蛹的形态。
    /// 这里：卡在 Hide 状态就做一次「关 → 开」（Animator 重新启用会回默认 Top 状态，并重跑完整 OnEnable）；
    /// 正常可见则只按最新面板状态重算布局，不重播入场动画。
    /// </summary>
    public void ForceShowAsLobbyHeader()
    {
        if (_windowAnimator == null) TryGetComponent(out _windowAnimator);

        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);   // 触发 OnEnable：完整初始化 + 布局 + 金币刷新
            return;
        }

        if (_windowAnimator != null && _windowAnimator.isActiveAndEnabled &&
            _windowAnimator.GetCurrentAnimatorStateInfo(0).IsName(HeaderHideStateName))
        {
            gameObject.SetActive(false);
            gameObject.SetActive(true);
            return;
        }

        ApplyLayoutByPanels();
        EventDispatcher.instance.TriggerUpdateLayerCoin(false, true, false);
    }

    // ======================= 无限体力辅助 =======================

    private bool IsUnlimitedEnergyActive()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null)
            return false;

        var userData = GameDataManager.Instance.UserData;
        if (string.IsNullOrEmpty(userData.unlimitedEnergyEndTime))
            return false;

        DateTime end;
        if (!DateTime.TryParse(userData.unlimitedEnergyEndTime, out end))
            return false;

        return end > DateTime.Now;
    }

    private double GetUnlimitedEnergyRemainSeconds()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null)
            return 0;

        var userData = GameDataManager.Instance.UserData;
        if (string.IsNullOrEmpty(userData.unlimitedEnergyEndTime))
            return 0;

        DateTime end;
        if (!DateTime.TryParse(userData.unlimitedEnergyEndTime, out end))
            return 0;

        double remain = (end - DateTime.Now).TotalSeconds;
        return remain > 0 ? remain : 0;
    }

    private string FormatUnlimitedRemainTime(double remainSeconds)
    {
        int totalSeconds = Mathf.Max(0, Mathf.FloorToInt((float)remainSeconds));
        int hours = totalSeconds / 3600;
        int mins = (totalSeconds % 3600) / 60;
        int secs = totalSeconds % 60;

        if (hours > 0)
            return string.Format("{0}:{1:00}:{2:00}", hours, mins, secs);
        return string.Format("{0:00}:{1:00}", mins, secs);
    }

    private void RefreshUnlimitedEnergyCache()
    {
        _isUnlimitedEnergyActive = IsUnlimitedEnergyActive();
        _unlimitedEnergyRemainSeconds = _isUnlimitedEnergyActive ? GetUnlimitedEnergyRemainSeconds() : 0;
    }

    // ======================= 原有逻辑 =======================

    /// <summary>
    /// 「关内词语」按钮当前是否应该显示：只在两个结算页、且本关确实已找到词时显示。
    /// 主页/关卡内/其它界面一律不显示（替代原来散落在 OnEnable 各分支里的 SetActive）。
    /// </summary>
    private bool ShouldShowLevelPuzzle()
    {
        if (SystemManager.Instance == null) return false;
        if (SystemManager.Instance.PanelIsShowing(PanelType.PrimaryInterface)) return false;

        bool isgameshow = SystemManager.Instance.PanelIsShowing(PanelType.StageFinishView) ||
                          SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView);
        if (!isgameshow) return false;

        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return false;

        if (GameDataManager.Instance.UserData.levelMode == 1)
        {
            var hexStage = StageHexController.Instance != null ? StageHexController.Instance.CurStageData : null;
            return hexStage != null && hexStage.FoundTargetPuzzles != null && hexStage.FoundTargetPuzzles.Count > 0;
        }

        if (GameDataManager.Instance.UserData.levelMode == 2)
        {
            var chessStage = ChessStageController.Instance != null ? ChessStageController.Instance.CurrStageData : null;
            return chessStage != null && chessStage.FoundTargetPuzzles != null && chessStage.FoundTargetPuzzles.Count > 0;
        }

        return false;
    }

    /// <summary>
    /// 一次性把「active + alpha」对齐到目标状态，避免出现「先亮起、再被清零、再淡入」的空窗。
    /// instant=true 用于首帧（直接到位，不播动画）；instant=false 时显示走 0.2s 淡入。
    /// </summary>
    private void ApplyLevelPuzzleVisible(CanvasGroup cg, bool show, bool instant)
    {
        // 已经是「隐藏且全透明」时直接跳过：关卡内每 0.5s 轮询一次，没必要反复 DOKill / 写 alpha
        if (!show && !LevelPuzzleBtn.gameObject.activeSelf && cg.alpha <= 0.001f)
            return;

        if (LevelPuzzleBtn.gameObject.activeSelf != show)
            LevelPuzzleBtn.gameObject.SetActive(show);

        if (instant || !show)
        {
            // 上一轮的 DOFade 可能还在跑（尤其快速进出结算页），先 Kill 再设值，否则会被旧 tween 覆盖
            cg.DOKill();
            cg.alpha = show ? 1f : 0f;
        }
        else if (cg.alpha < 0.99f)
        {
            // 已经完全不透明时不再重复建 tween（轮询每 0.5s 一次，避免无谓开销）
            cg.DOKill();
            cg.DOFade(1f, 0.2f);
        }
    }

    private IEnumerator CheckLevelPuzzleVisibility()
    {
        CanvasGroup cg = LevelPuzzleBtn.GetComponent<CanvasGroup>();

        // ★ 首帧立即对齐：不再「无条件 alpha=0 后再等 0.8s」，
        //   否则进入结算页会看到 图标出现 → 消失 → 重新淡入。
        bool show = ShouldShowLevelPuzzle();
        ApplyLevelPuzzleVisible(cg, show, instant: true);

        // ★ 六边形路径的 ShowPanel 顺序是 HeaderSection 先、StageFinishView 后，
        //   OnEnable 的这一刻结算页还没 active，首帧判不出 true。
        //   这里用逐帧补判兜住，避免按钮要等 0.5s 轮询才出现。
        for (int i = 0; i < 4 && !show; i++)
        {
            yield return null;
            show = ShouldShowLevelPuzzle();
            if (show) ApplyLevelPuzzleVisible(cg, true, instant: false);
        }

        while (true)
        {
            yield return new WaitForSeconds(0.5f);
            ApplyLevelPuzzleVisible(cg, ShouldShowLevelPuzzle(), instant: false);
        }
    }

    private void UpdateCoinLayer(bool istop, bool isshopbtnEnable = true, bool isshowPupa = false,bool shoGap=false)
    {
        GameObject coinObj = ShopBtn.gameObject;
        Canvas canvas = coinObj.GetComponent<Canvas>();
        if (canvas == null)
        {
            canvas = coinObj.AddComponent<Canvas>();
            if (coinObj.GetComponent<GraphicRaycaster>() == null) coinObj.AddComponent<GraphicRaycaster>();
        }
        
        Canvas pupaCanvas = PupaTable.GetComponent<Canvas>();
        if (pupaCanvas == null)
        {
            pupaCanvas = PupaTable.gameObject.AddComponent<Canvas>();
            if (PupaTable.GetComponent<GraphicRaycaster>() == null) PupaTable.gameObject.AddComponent<GraphicRaycaster>();
        }

        bool isActivityOpen = SystemManager.Instance.PanelIsShowing(PanelType.LimitTimeScreen) ||
                              SystemManager.Instance.PanelIsShowing(PanelType.SevenSignScreen) ||
                              SystemManager.Instance.PanelIsShowing(PanelType.DailyTasksScreen) ||
                              SystemManager.Instance.PanelIsShowing(PanelType.ButterflyHome) ||
                              SystemManager.Instance.PanelIsShowing(PanelType.ShopScreen) ||
                              SystemManager.Instance.PanelIsShowing(PanelType.EnergyScreen) ||
                              SystemManager.Instance.PanelIsShowing(PanelType.GetItemScreen);
        
        bool isshowGap=!istop || shoGap;
        
        Gap.gameObject.SetActive(isshowGap);
        bool isFinish = false;
        if (istop || isActivityOpen)
        {
            coinObj.gameObject.SetActive(true);
            bool isOldGamePupa = SystemManager.Instance.PanelIsShowing(PanelType.GamePlayArea)||SystemManager.Instance.PanelIsShowing(PanelType.HexGamePlayArea) && 
                                 StageHexController.Instance.CurStageData.PupaDatas != null;
                             
            bool shouldShowPupa = isshowPupa || SystemManager.Instance.PanelIsShowing(PanelType.ButterflyHome) || isOldGamePupa;
            PupaTable.gameObject.SetActive(shouldShowPupa);
        }
        else if (SystemManager.Instance.PanelIsShowing(PanelType.StageFinishView))
        {
            coinObj.gameObject.SetActive(false);
            PupaTable.gameObject.SetActive(false);
            BackBtn.gameObject.SetActive(true);
        }
        else if (SystemManager.Instance.PanelIsShowing(PanelType.GamePlayArea)||SystemManager.Instance.PanelIsShowing(PanelType.HexGamePlayArea))
        {
            coinObj.gameObject.SetActive(false);
            PupaTable.gameObject.SetActive(StageHexController.Instance.CurStageData.PupaDatas != null);
        }
        else if (SystemManager.Instance.PanelIsShowing(PanelType.ChessPlayArea))
        {
            coinObj.gameObject.SetActive(false);
            PupaTable.gameObject.SetActive(false);
        }
        else if (SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView))
        {
            coinObj.gameObject.SetActive(true);
            PupaTable.gameObject.SetActive(false);
            BackBtn.gameObject.SetActive(true);
            isFinish = true;
        }
        else
        {
            bool isLobby = SystemManager.Instance.PanelIsShowing(PanelType.PrimaryInterface);
            coinObj.gameObject.SetActive(isLobby);
            PupaTable.gameObject.SetActive(isshowPupa);
       
        }
       
        if (istop)
        {
            canvas.overrideSorting = true;
            canvas.sortingLayerName = "RewardPanel";
            canvas.sortingOrder = 100;
            
            pupaCanvas.overrideSorting = true;
            pupaCanvas.sortingLayerName = "RewardPanel";
            pupaCanvas.sortingOrder = 100;
        }
        else
        {
            canvas.overrideSorting = false;
            canvas.sortingLayerName = "TopPanel";
            canvas.sortingOrder = 0;

            pupaCanvas.overrideSorting = false;
            pupaCanvas.sortingLayerName = "TopPanel";
            pupaCanvas.sortingOrder = 0;
        }

        if (coinObj.gameObject.activeSelf)
        {
            if (!isFinish)
            {
                addObj.gameObject.SetActive(isshopbtnEnable);
                ShopBtn.enabled = isshopbtnEnable;
            }
            else
            {
                addObj.gameObject.SetActive(true);
                ShopBtn.enabled = true;
            }
        }
        else
        {
            addObj.gameObject.SetActive(true);
            ShopBtn.enabled = isshopbtnEnable;
        }

        if (isshowPupa)
        {
            InitPupaUI();
        }

        // ★ 回到主页就立刻收起「关内成语」入口，避免从结算页退回时残留一小段时间。
        if (SystemManager.Instance.PanelIsShowing(PanelType.PrimaryInterface))
        {
            LevelPuzzleBtn.gameObject.SetActive(false);
        }

        RefreshUnlimitedEnergyCache();

        if (SystemManager.Instance.PanelIsShowing(PanelType.ChessPlayArea)
            ||SystemManager.Instance.PanelIsShowing(PanelType.HexGamePlayArea)
            ||SystemManager.Instance.PanelIsShowing(PanelType.GamePlayArea))
        {
            energyBtn.gameObject.SetActive(false);
        }
        else
        {
            energyBtn.gameObject.SetActive(!PupaTable.gameObject.activeInHierarchy && 
                                           !SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView));
        }

        if (_isUnlimitedEnergyActive)
        {
            // ★ 无限体力期间：「+」角标照常显示，按钮保持可点，用来打开体力弹窗
            //   （弹窗内的购买/广告按钮会换成 NoCan 图并禁用，见 EnergyScreen.ApplyUnlimitedEnergyState）
            energyAdd.SetActive(true);
            energyBtn.interactable = true;
        }
        
        BackBtn.gameObject.SetActive(!SystemManager.Instance.PanelIsShowing(PanelType.ChessPlayArea)&&
                                     !SystemManager.Instance.PanelIsShowing(PanelType.PrimaryInterface));
        PupaTable.interactable = !isshowPupa;
    }

    public void HighlightEnergy(bool isHighlight)
    {
        RefreshUnlimitedEnergyCache();

        energyAdd.SetActive(!isHighlight);
        Canvas energyCanvas = energyBtn.GetComponent<Canvas>();
        if (energyCanvas == null) energyCanvas = energyBtn.gameObject.AddComponent<Canvas>();
        if (energyBtn.GetComponent<GraphicRaycaster>() == null) energyBtn.gameObject.AddComponent<GraphicRaycaster>();
        if (isHighlight)
        {
            energyBtn.gameObject.SetActive(true);
            energyCanvas.overrideSorting = true;
            energyCanvas.sortingLayerName = UIPanelLayer.TipsPanel;
            energyCanvas.sortingOrder = 101;
            energyBtn.interactable = false;
        }
        else
        {
            energyCanvas.overrideSorting = false;
            energyCanvas.sortingOrder = 0;
            
            if(GameDataManager.Instance==null) return;
            
            var userData = GameDataManager.Instance.UserData;
            int stage = Mathf.Max(userData.CurrentHexStage, userData.CurrentChessStage);
            bool isAdequate = (userData.Energy >= UserData.MAX_NATURAL_ENERGY) || (stage == 1);

            energyBtn.interactable = _isUnlimitedEnergyActive || !isAdequate;
            energyBtn.gameObject.SetActive(false);
        }
        // ★ 无限体力期间也要显示「+」角标，只是点击后弹窗里的按钮不可用
        _isShowEnergyAdd = !isHighlight;
        energyAdd.SetActive(_isShowEnergyAdd);
    }

    private void HighlightGoldAndEnergy(bool isHighlight)
    {
        if(GameDataManager.Instance==null) return;

        RefreshUnlimitedEnergyCache();
        
        Canvas energyCanvas = energyBtn.GetComponent<Canvas>();
        if (energyCanvas == null) energyCanvas = energyBtn.gameObject.AddComponent<Canvas>();
        if (energyBtn.GetComponent<GraphicRaycaster>() == null) energyBtn.gameObject.AddComponent<GraphicRaycaster>();

        Canvas goldCanvas = ShopBtn.GetComponent<Canvas>();
        if (goldCanvas == null) goldCanvas = ShopBtn.gameObject.AddComponent<Canvas>();
        if (ShopBtn.GetComponent<GraphicRaycaster>() == null) ShopBtn.gameObject.AddComponent<GraphicRaycaster>();

        var userData = GameDataManager.Instance.UserData;
        int stage = Mathf.Max(userData.CurrentHexStage, userData.CurrentChessStage);
        bool isAdequate = (userData.Energy >= UserData.MAX_NATURAL_ENERGY) || (stage == 1);
        
        if (isHighlight)
        {
            energyCanvas.overrideSorting = true;
            energyCanvas.sortingLayerName = UIPanelLayer.TipsPanel;
            energyCanvas.sortingOrder = 101;
            energyBtn.interactable = false;

            goldCanvas.overrideSorting = true;
            goldCanvas.sortingLayerName = UIPanelLayer.TipsPanel;
            goldCanvas.sortingOrder = 101;
            ShopBtn.interactable = false;
        }
        else
        {
            energyCanvas.overrideSorting = false;
            energyCanvas.sortingOrder = 0;
            energyBtn.interactable = _isUnlimitedEnergyActive || !isAdequate;
            
            goldCanvas.overrideSorting = false;
            goldCanvas.sortingOrder = 0;
            ShopBtn.interactable = true;
        }
        
        // ★ 无限体力期间也显示「+」角标
        energyAdd.SetActive(_isUnlimitedEnergyActive || !isAdequate);
    }

    private void InitPupaUI()
    {
        ButterflyGrow butterflyGrow =ButterfliesManager.Instance.GetCurrentGrow();
        if(butterflyGrow == null)
            return;
        
        Pupatxt.text = $"{GameDataManager.Instance.ButterflyData.currPupa} / {butterflyGrow.Count}";
    }

    private Coroutine _energyCoroutine;
    private void InitEnergyUI()
    {
        if (_energyCoroutine != null) StopCoroutine(_energyCoroutine);
        _energyCoroutine = StartCoroutine(EnergyTimerCoroutine());
    }

    private IEnumerator EnergyTimerCoroutine()
    {
        WaitForSeconds wait = new WaitForSeconds(1f);
        while (true)
        {
            var userData = GameDataManager.Instance.UserData;
            
            userData.CalculateEnergyRegen();

            RefreshUnlimitedEnergyCache();

            int currentEnergy = userData.Energy;
            int stage = Mathf.Max(userData.CurrentHexStage, userData.CurrentChessStage);

            if (_isUnlimitedEnergyActive)
            {
                energyTxt.text = "∞";
                energyTimer.text = FormatUnlimitedRemainTime(_unlimitedEnergyRemainSeconds);
                energyAdd.SetActive(true);      // ★ 无限体力期间也显示「+」角标
                energyBtn.interactable = true;  // ★ 仍可点开体力弹窗

                yield return wait;
                continue;
            }

            bool isAdequate = (currentEnergy >= UserData.MAX_NATURAL_ENERGY);
            energyBtn.interactable = true;
            if (isAdequate && stage == 1)
            {
                energyTxt.text = "";
                energyTimer.text = "充足";
                energyAdd.SetActive(false);
                energyBtn.interactable = false;
            }
            else if (currentEnergy >= UserData.MAX_NATURAL_ENERGY)
            {
                energyTxt.text = "";
                energyTimer.text = currentEnergy.ToString();
                energyAdd.SetActive(true);
            }
            else
            {
                energyTxt.text = currentEnergy.ToString();
                
                int remainSeconds = userData.GetNextEnergyRegenSeconds();
                if (remainSeconds <= 0)
                {
                    userData.CalculateEnergyRegen();
                    currentEnergy = userData.Energy;
                    energyTxt.text = currentEnergy.ToString();
                    remainSeconds = userData.GetNextEnergyRegenSeconds();
                }
                
                int mins = remainSeconds / 60;
                int secs = remainSeconds % 60;
                energyTimer.text = string.Format("{0:00}:{1:00}", mins, secs);
                energyAdd.SetActive(_isShowEnergyAdd);
            }
           
            if (stage != 1)
            {
                energyBtn.interactable = _isShowEnergyAdd;
                energyAdd.SetActive(_isShowEnergyAdd);
            }
            yield return wait;
        }
    }

    public void ShowPupaTableAnima(Transform startPoint, int pupa = 1, Transform parent  = null)
    {
        ButterflyGrow butterflyGrow =ButterfliesManager.Instance.GetCurrentGrow();
        if(butterflyGrow == null)
            return;

        StartCoroutine(ButterfliesManager.Instance.FlyPupaCoroutine(startPoint, PupaTable.transform.GetChild(0), () =>
        {
            AudioManager.Instance.PlaySoundEffect("getPupa");
            GameDataManager.Instance.ButterflyData.AddPupa(pupa);
            Pupatxt.text = $"{GameDataManager.Instance.ButterflyData.currPupa} / {butterflyGrow.Count}";
            GameDataManager.Instance.UserData.SendCurrencyEvent(pupa,"蝶蛹","关卡内收集");
        }, 1.3f));
    }
 
    private void OnClickPuzzleVocabulary()
    {
        if (GameDataManager.Instance.UserData.levelMode == 1)
            StageHexController.Instance.IsEnterVocabulary = false;
        else if (GameDataManager.Instance.UserData.levelMode == 2)
            ChessStageController.Instance.IsEnterVocabulary = false;
        
        SystemManager.Instance.ShowPanel(PanelType.WordVocabularyScreen);
        ChessGuideSystem.Instance.CloseGuide();
    }
    
    private void OnClickStagePuzzleScreen()
    {
        if(GameDataManager.Instance.UserData.levelMode == 1)
            StageHexController.Instance.IsEnterVocabulary = true;
        else if (GameDataManager.Instance.UserData.levelMode == 2)
            ChessStageController.Instance.IsEnterVocabulary = true;
        
        SystemManager.Instance.ShowPanel(PanelType.LevelWordScreen);
        ChessGuideSystem.Instance.CloseGuide();
    }

    private void OnGmClick()
    {
        if (true) 
        {
            SystemManager.Instance.ShowPanel(PanelType.DebugMenu);
        }
    }

    private void OnShopClick()
    {
        ShopManager.shopManager.OpenFixedStore();
        if (SystemManager.Instance.PanelIsShowing(PanelType.GetItemScreen))
        {
            // ★ 走 GetItemScreen.Close()，不要直接 HidePanel：
            //   道具弹窗的「灯泡一号位曝光未付费 F+3」是在 Close() 里结算的，
            //   直接隐藏会绕过它（玩家从灯泡弹窗点顶栏商店离开 → 这次曝光白记）。
            GetItemScreen itemScreen = SystemManager.Instance.GetPanel(PanelType.GetItemScreen) != null
                ? SystemManager.Instance.GetPanel(PanelType.GetItemScreen).GetComponent<GetItemScreen>()
                : null;
            if (itemScreen != null)
                itemScreen.Close();
            else
                SystemManager.Instance.HidePanel(PanelType.GetItemScreen);
        }
        ChessGuideSystem.Instance.CloseGuide();
    }

    private void OnBackClick()
    {
        base.Close();
        transform.GetComponent<HeaderSection>().AddCloseListener(() =>
        {
            SystemManager.Instance.ShowPanel(PanelType.PrimaryInterface);
            ChangeBackBtnState(false);
        });

        if (SystemManager.Instance.PanelIsShowing(PanelType.StageFinishView))
        {
            SystemManager.Instance.HidePanel(PanelType.StageFinishView);
        }
        if (SystemManager.Instance.PanelIsShowing(PanelType.GamePlayArea))
        {
            AudioManager.Instance.TriggerVibration(40, 50);
            SystemManager.Instance.HidePanel(PanelType.GamePlayArea);
            GameDataManager.Instance.UserData.EndStageTime();
        }    
        
        if (SystemManager.Instance.PanelIsShowing(PanelType.HexGamePlayArea))
        {
            AudioManager.Instance.TriggerVibration(40, 50);
            SystemManager.Instance.HidePanel(PanelType.HexGamePlayArea);
            GameDataManager.Instance.UserData.EndStageTime();
        }    
        
        if (SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView))
        {
            SystemManager.Instance.HidePanel(PanelType.ChessFinishView);
            ChessGuideSystem.Instance.CloseGuide();
            base.CloseImmediately();
        }   
        if (SystemManager.Instance.PanelIsShowing(PanelType.ChessPlayArea))
        {
            AudioManager.Instance.TriggerVibration(40, 50);
            SystemManager.Instance.HidePanel(PanelType.ChessPlayArea);
            GameDataManager.Instance.UserData.EndStageTime();
            // 注：WT 1.9.9 在此处额外补了 ChessGuideSystem.CloseGuide()，且恢复了末尾 base.Close()。
            //     本行保留 HexWord 现有实现（EndStageTime + 下方统一 CloseGuide），差异见同步台账「待确认」一节。
        }    
        
        ChessGuideSystem.Instance.CloseGuide();
    }

    private void OnClickMyThemeBtn()
    {
        if (GameCoreManager.Instance.PanelState == PanelState.MainMenuPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.PrimaryInterface);
        }else if (GameCoreManager.Instance.PanelState == PanelState.GamePingPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.ChessPlayArea);
        }else if (GameCoreManager.Instance.PanelState == PanelState.GameXiaoPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.GamePlayArea);
        }
        
        SystemManager.Instance.HidePanel(PanelType.HeaderSection , true, () =>
        {
            SystemManager.Instance.ShowPanel(PanelType.MyThemeScreen);
        });
    }
    
    public void ChangeBackBtnState(bool isshow)
    {
        BackBtn.gameObject.SetActive(isshow);
    }

    private void ChangeTopRaycast(bool isblock)
    {
        transform.GetComponent<CanvasGroup>().blocksRaycasts = isblock;
    }

    private void OnRedPointChanged(bool show)
    {
        if (GoldLeafredpoint != null)
            GoldLeafredpoint.SetActive(show);
    }
    
    protected override void OnDisable()
    {
        HighlightEnergy(false);
        HighlightGoldAndEnergy(false);
        EventDispatcher.instance.OnUpdateLayerCoin -= UpdateCoinLayer;
        EventDispatcher.instance.OnChangeGoldUI -= InitUI;
        EventDispatcher.instance.OnChangeTopRaycast -= ChangeTopRaycast;
        EventDispatcher.instance.OnHighlightHeaderUI -= HighlightEnergy;
        EventDispatcher.instance.OnHighlightGoldAndEnergy -= HighlightGoldAndEnergy;
        
        if (ThemeManager.Instance != null)
            ThemeManager.Instance.OnSkinRedPointChanged -= OnRedPointChanged;

        // ★ 反注册顶栏金币飞入落点（避免界面隐藏后奖励还飞向它）
        if (GoldImage != null && CustomFlyInManager.Instance != null)
            CustomFlyInManager.Instance.UnregisterAwardTarget(LimitRewordType.Coins, GoldImage.transform);
        
        LevelPuzzleBtn.gameObject.SetActive(false);
        // ★ CancelInvoke 只能取消 Invoke，对 StartCoroutine 启动的协程无效；
        //   这里必须用句柄 StopCoroutine，否则（若将来 HeaderSection 不以 SetActive(false) 隐藏）
        //   多个协程会叠加互相 SetActive / DOFade，表现为持续抖动。
        if (_levelPuzzleCoroutine != null)
        {
            StopCoroutine(_levelPuzzleCoroutine);
            _levelPuzzleCoroutine = null;
        }
        if(_energyCoroutine != null) StopCoroutine(_energyCoroutine);
        base.OnDisable();
    }
}