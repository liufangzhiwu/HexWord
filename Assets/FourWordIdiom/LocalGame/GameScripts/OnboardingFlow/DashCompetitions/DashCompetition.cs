using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using Middleware;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UI;


public class DashCompetition : UIWindow
{               
    [SerializeField] private Button CloseBtn; // 关闭按钮    
    [SerializeField] private Button HelpBtn; // 关闭按钮    
    [SerializeField] private Button StartBtn; // 开始按钮    
    [SerializeField] private Image Background; // 关闭按钮    
  
          
    [SerializeField] private GameObject BoxsParent;        
    [SerializeField] private Text titleText;        
    [SerializeField] private Text timeText;        
    [SerializeField] private Text tipsText; 
    [SerializeField] private GameObject FishLists;   
    private Coroutine _showStartBtnRoutine; // 开始按钮延迟显示的协程（OnDisable 时停止，避免面板关闭后回调）
    private FishItem _fishItemPrefab;
    private List<FishItem> fishItems=new List<FishItem>();
    private ObjectPool objectPool; // 对象池实例
    private FishItem userfishItem;
    // 宝箱奖励提示条：每个宝箱各一份（各自实例化在该宝箱节点下），下标 0/1/2 = 第 1/2/3 名
    private readonly BoxAwardTip[] _awardTips = new BoxAwardTip[3];
    
    public Image oneBoxImage;        
    public Image twoBoxImage;        
    public Image threeBoxImage; 
    
    protected void Start()
    {
        LoadPanelUI();
        
        if (_fishItemPrefab == null)
        {
            _fishItemPrefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("commonitem", "FishItem").GetComponent<FishItem>();
        }
    
        // 初始化对象池
        objectPool = new ObjectPool(_fishItemPrefab.gameObject, ObjectPool.CreatePoolContainer(transform, "FishItemPool"));
       
        CrateFishAIItem();
        
        InitButton();
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        // ★ 结算页的成就横幅是独立 Canvas（overrideSorting，order 100），会盖在竞速界面上。
        //   进入竞速界面时统一收起，避免结束页弹过的横幅残留在竞速界面上。
        AchievementManager.Instance.DisableFinishAchieveTable();
        FishInfoController.Instance.dashparent = this;
        InitUI();
        Game.self?.Ads?.HideBanner();
        FishInfoController.Instance.OnFishTimeUpdated += UpdateFishTime;
        FishInfoController.Instance.OnFishMatchOver += OnClosePanel;

        // ★ 开始按钮延迟显示（2026-12-25 口径）：点它直接进入关卡答题，不再随开轮状态隐藏；
        //   严格保证「结算页一定先于按钮」：按钮先隐藏，约 1.5s 后仅在「本轮未结束
        //   （save.isRoundOver == false，不会弹结算页）」时才显示；本轮已结束则按钮始终不显示，
        //   由结算流程（ShowFishAnim → UpdateFishItemUI → PlayerBoxFlyAnim）弹出的
        //   MatchSuccess / CompetitionFail 接管。延迟到点动态复核，覆盖延迟期内刚结束的边界。
        EnsureStartButton();
        if (StartBtn != null)
        {
            StartBtn.gameObject.SetActive(false);
            if (_showStartBtnRoutine != null) StopCoroutine(_showStartBtnRoutine);
            _showStartBtnRoutine = StartCoroutine(ShowStartBtnDelayed());
        }

        // ★ 进入界面后鱼直接显示：shadow 缩放统一恢复为原始尺寸（1 / iPad 1.1），
        //   不再按开轮状态压成 0（开轮已在 CompetitionStart「加入」时完成）
        ApplyFishShadowState();

        // ★ 三个宝箱可点：弹出 BoxAwardTip 预览该名次能拿到的奖励
        InitAwardBoxButtons();

        // ★ 进入活动页即刷新一次活动进度（间隔不足 30s 时只累计、不推进）
        FishInfoController.Instance.RefreshRaceProgress(FishInfoController.RaceRefreshReason.EnterPanel, 0);

        if (fishItems.Count >= 4)
        {
            StartCoroutine(ShowFishAnim(0.5f));
            //StartCoroutine(UpdateFishItemUI());
        }
        CheckUserName();
        AudioManager.Instance.PlaySoundEffect("ShowUI");
        
        EventDispatcher.instance.TriggerUpdateLayerCoin(false,false);
    }

    private void CheckUserName()
    {
        if (!GameDataManager.Instance.UserData.isChangeUserName)
        {
            SystemManager.Instance.ShowPanel(PanelType.HeadScreen);
            GameDataManager.Instance.UserData.isChangeUserName = true;
        }
    }
    
    private void CrateFishAIItem()
    {
        int round= GameDataManager.Instance.FishUserSave.curround;            

        // 从对象池获取 ShopItem 对象
        userfishItem = objectPool.GetObject<FishItem>(FishLists.transform);
        // 赋值 FishItem 的数据
        userfishItem.SetUserFishData(this);
        List<FishAISaveData> fishAISaveDatas = FishInfoController.Instance.GetRoundFishaiSaveItems(round);
        int i = 0;
        foreach (FishAISaveData taskSaveData in fishAISaveDatas)
        {
            // 从对象池获取 ShopItem 对象
            FishItem fishItem = objectPool.GetObject<FishItem>(FishLists.transform);
            // 赋值 FishItem 的数据
            fishItem.SetAiFishData(taskSaveData,this);
            
            if (i == fishAISaveDatas.Count - 1)
            {
                fishItem.line.gameObject.SetActive(false);
            }
            fishItems.Add(fishItem);
            i++;
        }

        // ★ 面板首次打开时 OnEnable 早于本函数（此时还没有 fishItem），这里补一次 shadow 恢复
        ApplyFishShadowState();

        StartCoroutine(ShowFishAnim(2.1f ));
    }

    /// <summary>
    /// 进入界面后把所有鱼（FishItem 里名为 shadow 的节点）缩放恢复为原始尺寸（1 / iPad 1.1）。
    /// 不再有「未开局缩放到 0」的隐藏态：开轮已在 CompetitionStart「加入」时完成，
    /// 进入本面板鱼即直接显示。
    /// </summary>
    private void ApplyFishShadowState()
    {
        ApplyFishShadowState(userfishItem);
        if (fishItems == null) return;
        foreach (var fishItem in fishItems)
            ApplyFishShadowState(fishItem);
    }

    private void ApplyFishShadowState(FishItem fishItem)
    {
        if (fishItem == null) return;
        fishItem.ResetShadowScale();
    }

    /// <summary>开始按钮延迟显示秒数：留出时间让「本轮已结束」的结算界面先弹出</summary>
    private const float StartBtnShowDelay = 1.5f;

    /// <summary>延迟约 1.5s 后、且确认本轮未结束时才显示开始按钮（详见 OnEnable 注释）</summary>
    private IEnumerator ShowStartBtnDelayed()
    {
        yield return new WaitForSeconds(StartBtnShowDelay);
        // ★ 严格保证结算页先于按钮：到点动态复核，本轮已结束（结算页将弹/已弹）则保持隐藏
        var save = GameDataManager.Instance?.FishUserSave;
        bool roundOver = save != null && save.isRoundOver;
        if (StartBtn != null && !roundOver)
            StartBtn.gameObject.SetActive(true);
        _showStartBtnRoutine = null;
    }

    /// <summary>
    /// 点「开始」直接进入拼字玩法关卡（2026-12-24 口径）：
    /// 开轮（OpenRoundTime / 打点 / 成就横幅收起）已在 CompetitionStart「加入」+ 假匹配完成时执行，
    /// 进本面板鱼也已直接显示，所以这里不再二次开轮 / 播鱼放大，只关闭竞速面板并强制进拼字玩法。
    /// 走 PrimaryInterface.OnPlayChessStage（体力检查与主页「开始」一致，并收起残留结算页，
    /// 避免从结算页入口进来时「点开始回到结算页 / 主页」）。
    /// </summary>
    private void OnStartBtn()
    {
        HideFishItems();

        SystemManager.Instance.HidePanel(PanelType.DashCompetition, true, () =>
        {
            UIWindow uiWindow = SystemManager.Instance.GetPanel(PanelType.PrimaryInterface);
            uiWindow?.GetComponent<PrimaryInterface>().OnPlayChessStage();
        });
    }

    /// <summary>关闭面板前收起所有鱼（与 OnClosePanel 一致，避免鱼状态残留）</summary>
    private void HideFishItems()
    {
        if (userfishItem != null) userfishItem.OnHide();
        if (fishItems == null) return;
        foreach (var fishItem in fishItems)
        {
            if (fishItem != null) fishItem.OnHide();
        }
    }

    IEnumerator ShowFishAnim(float time)
    {
        yield return new WaitForSeconds(0.12f);

        // ★ 所有鱼一起出现 / 一起缩放（原来 foreach 里每条鱼 yield 0.12s，4 条鱼要 0.48s 才依次亮完，
        //   进活动页时观感就是"一条一条来"，太慢）。这里去掉逐条等待，同帧全部启用 + 同帧一起放大。
        userfishItem.GetComponent<Animator>().enabled = true;
        foreach (FishItem fishItem in fishItems)
        {
            fishItem.GetComponent<Animator>().enabled = true;
            fishItem.wordbg.transform.localScale = Vector3.zero;
        }

        userfishItem.wordbg.transform.DOScale(Vector3.one, 0.2f);
        foreach (FishItem fishItem in fishItems)
        {
            fishItem.wordbg.transform.DOScale(Vector3.one, 0.2f);
        }
        yield return new WaitForSeconds(time);
        StartCoroutine(UpdateFishItemUI());
    }

    private IEnumerator UpdateFishItemUI()
    {
        // 前置条件检查：确保必要元素存在且比赛未结束
        if(fishItems.Count < 4) 
            yield break;
        
        bool progressComplete=FishInfoController.Instance.RoundFishIsOver();
        
        if (progressComplete)
        {
            // ★ 面板打开时进度已完成：先触发鱼的移动（UpdateUI → FishMove），再发奖励，
            //   否则鱼（fish/shadow）不会移动到终点就直接发奖
            // 进面板前已赛完：所有鱼从起点用 1.2s 匀速到终点，避免 0.4s 冲刺观感。
            userfishItem.UpdateUI(false, 1.2f);
            foreach (var fishItem in fishItems)
            {
                fishItem.UpdateUI(true, 1.2f);
            }
            StartCoroutine(PlayerBoxFlyAnim(null));
            yield break;
        }

        // 优化循环间隔为1秒，提升响应速度
        var waitInterval = new WaitForSeconds(2);

        // 提取重复使用的SaveData引用
        var fishSave = GameDataManager.Instance.FishUserSave;

        // 初始化AI数据（仅执行一次）
        if(fishSave.aiSaveDatas.Count == 0)
        {
            InitializeAIData(fishSave.curround);
        }

        progressComplete=FishInfoController.Instance.RoundFishIsOver();
        if (!progressComplete)
        {
            //更新玩家UI
            userfishItem.UpdateUI(true);       
        }

        while (!fishSave.iscliam)
        {
            // ★ 活动页驻留时按 30s 节奏推进机器人（内部有最小间隔保护）
            FishInfoController.Instance.RefreshRaceProgress(FishInfoController.RaceRefreshReason.Tick, 0);

            progressComplete=FishInfoController.Instance.RoundFishIsOver();
            FishInfoController.Instance.RoundResultFishRank();
            // 合并UI更新逻辑
            UpdateAllFishUI();
            
            if (progressComplete)
            {
                // 优化动画触发条件
                if (SystemManager.Instance.PanelIsShowing(PanelType.DashCompetition))
                {
                    // ★ 等鱼先移动到终点（EnsureArriveFinish 返回移动所需秒数），再发奖励；
                    //   原来固定等 0.9s 与 FishMove 的移动时长（最长 2.5s）不同步
                    float arrivetime = userfishItem.EnsureArriveFinish();
                    yield return new WaitForSeconds(Mathf.Max(0.9f, arrivetime + 0.1f));
                    StartCoroutine(PlayerBoxFlyAnim(null));
                }
            }
            yield return waitInterval;
        }
        
        yield return waitInterval;
    }
   
    // 提取AI初始化逻辑
    private void InitializeAIData(int round)
    {
        var taskSaveDatas = FishInfoController.Instance.GetRoundFishaiSaveItems(round);
        
        // 添加集合边界检查
        for (int i = 0; i < Mathf.Min(taskSaveDatas.Count, fishItems.Count); i++)
        {
            fishItems[i].SetAiFishData(taskSaveDatas[i], this);
            if (i == fishItems.Count - 1)
            {
                fishItems[i].line.gameObject.SetActive(false);
            }
        }
    }

    // 合并UI更新逻辑
    private void UpdateAllFishUI()
    {
        //progressComplete = false;
        //var fishSave = GameDataManager.MainInstance.FishUserSave;

        //更新玩家UI
        userfishItem.UpdateUI(false);
        //bool playerComplete = CheckProgress(userfishItem, fishSave.Puzzleprogress);

        // 更新AI UI
        foreach (var fishItem in fishItems)
        {
            fishItem.UpdateUI();
            //bool aiComplete = CheckProgress(fishItem, fishItem.fishaiSaveData.Puzzleprogress);
            
            //if(aiComplete) progressComplete = true;
        }

       // progressComplete |= playerComplete;
    }

    // 封装进度检查逻辑
    private bool CheckProgress(FishItem item, int progress)
    {
        return progress >= 100 && !item.isclaim;
    }

    private IEnumerator PlayerBoxFlyAnim(Action onComplete)
    {
        List<FishRankInfo> rankInfos = new List<FishRankInfo>();
        rankInfos= FishInfoController.Instance.RoundResultFishRank();

        // ★ 成功面板提前：只要本轮已结束且走成功侧，就先把 MatchSuccess 弹出来，
        //   再播后面的「鱼到位 → 宝箱飞出」。原来等所有箱子飞完再等 1.2s 才弹，
        //   导致竞速界面宝箱已经出现、成功面板还没显示。
        //   RoundResultFishRank() 已写好 save.rank，MatchSuccess.OnEnable 取的是同一份数据，提前弹不会读错。
        bool showSuccessEarly = GameDataManager.Instance.FishUserSave.isRoundOver
                                && FishInfoController.Instance.IsRoundSuccess(GameDataManager.Instance.FishUserSave.rank);
        if (showSuccessEarly)
            SystemManager.Instance.ShowPanel(PanelType.MatchSuccess);

        yield return new WaitForSeconds(0.1f);
        if (rankInfos.Count>0)
        {
            for (int i = 0; i < rankInfos.Count; i++)
            {
                FishRankInfo rankInfo = rankInfos[i];
                if (rankInfo.IsPlayer&&!GameDataManager.Instance.FishUserSave.iscliam)
                {
                    Debug.Log("飞入动画" + rankInfo.name + "排名:" + rankInfo.Rank);
                    // ★ 匀速移动后耗时可能超过固定等待，发箱前同样等玩家鱼到位
                    float playerArrivetime = userfishItem.EnsureArriveFinish();
                    if (playerArrivetime > 0)
                        yield return new WaitForSeconds(playerArrivetime + 0.1f);
                    userfishItem.FlyBoxToTarget(GameDataManager.Instance.FishUserSave.rank);
                    //yield return new WaitForSeconds(0.5f);
                }
                else
                {
                    FishItem fishItem = fishItems.Find((item)=>item.fishaiSaveData.ainame==rankInfo.name);
                    if (fishItem!=null&&!fishItem.isclaim)
                    {
                        Debug.Log("飞入动画"+rankInfo.name+"排名:"+rankInfo.Rank);
                        // ★ AI 鱼同样先等它移动到终点，再飞奖励箱（原来固定时序，鱼可能还在半路）
                        float aiArrivetime = fishItem.EnsureArriveFinish();
                        if (aiArrivetime > 0)
                            yield return new WaitForSeconds(aiArrivetime + 0.1f);
                        fishItem.FlyBoxToTarget(fishItem.fishaiSaveData.rank);
                        //yield return new WaitForSeconds(0.5f);
                    }
                }
            }
            
            if (GameDataManager.Instance.FishUserSave.isRoundOver)
            {
                // ★ 结算页分流按「是否晋级」，不再按「有没有名次」：
                //   晋级（名次 ≤ KoiTurn.UpNumber）→ MatchSuccess 领奖；
                //   第 2 轮起第 3 名（不升不降）→ 同样走 MatchSuccess 按第 3 名发奖（IsRoundSuccess 已含）；
                //   第 3/4 轮第 2 名（只领奖不晋级）→ 同样走 MatchSuccess 按第 2 名发奖（IsRoundSuccess 已含）；
                //   其余未晋级（第 1 轮 4/5 名、第 2~4 轮 4/5 名、第 4 轮 3~5 名等）→ CompetitionFail（发安慰莲花分）。
                //   原来写的是 rank > 0 就进 MatchSuccess（旧口径「所有名次都有奖励」），
                //   于是第 5 名也会弹出结算领奖页，而不是挑战失败页。
                if (!showSuccessEarly)
                {
                    // 未晋级：挑战失败页仍按原来的收尾节奏弹（飞箱循环结束后 0.5s）
                    yield return new WaitForSeconds(0.5f);
                    SystemManager.Instance.ShowPanel(PanelType.CompetitionFail);
                }
                // 成功侧面板已在方法开头弹出，这里不再重复 ShowPanel：
                // 重复调用会再次触发 MatchSuccess.OnEnable（又播一次宝箱 Spine / 埋点 / 成就）。
                onComplete?.Invoke();
            }
        }
       
    }

    private void LoadPanelUI()
    {
        // 获取 RectTransform 组件
        RectTransform rectTransform =FishLists.GetComponent<RectTransform>();
        if (UIUtilities.IsiPad())
        {
            Background.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("fishbigbg");
            FishLists.GetComponent<VerticalLayoutGroup>().spacing = -15;
            // BoxsParent.transform.localScale = new Vector3(1.071f, 1.071f, 1f);
            // BoxsParent.GetComponent<HorizontalLayoutGroup>().spacing =15f;
            // BoxsParent.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, -685);
            //titleText.transform.parent.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, -970);
         
            // 设置偏移值
            rectTransform.offsetMax = new Vector2(0, -993f); // right 和 top
            rectTransform.offsetMin = new Vector2(0, 1543.05f); // Left 和 Bottom
        }
        else
        {
            Background.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("fishbg");
            float scale=UIUtilities.GetScreenRatio();
            FishLists.GetComponent<VerticalLayoutGroup>().spacing = -52;
            // BoxsParent.transform.localScale = Vector3.one*scale;
            // BoxsParent.GetComponent<HorizontalLayoutGroup>().spacing = 40f*scale;
            // BoxsParent.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -670);
            //titleText.transform.parent.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, -985);
            // 设置偏移值
            //rectTransform.offsetMax = new Vector2(0, -1180); // right 和 top
            rectTransform.offsetMax = new Vector2(0, -993); // right 和 top
            rectTransform.offsetMin = new Vector2(0, 1683); // Left 和 Bottom
        }
        
        //titleImage.sprite = AssetBundleLoader.SharedInstance.GetSpriteFromBundle(ToolUtil.GetLanguageBundle(),"ui_dashTitle");
    }
    
    private void InitUI()
    {
        int round = Mathf.Clamp(GameDataManager.Instance.FishUserSave.curround, 1, FishInfoController.RoundCount);
        // ★ 按轮次取目标词量（新表 MatchRobatTable 已无「词量」列，按轮次常量 30/50/100/150）
        int targetWordCount = FishInfoController.Instance.GetRoundTargetWordCount(round);
        // FishItem 内部按全局静态值比较进度，这里同步校准成本轮目标
        AppGameSettings.FishTargetWordCount = targetWordCount;

        // 阶段标题：按实际轮次取 KoiTurn.koiTitle / 回退 KoiTitle{round}（初赛：鱼跃 / 复赛：破浪 / 淘汰赛：跃门 / 决赛：化龙）
        // ★ 原实现从未给 titleText 赋值，prefab 上写死「初赛：鱼跃」，导致第 2~4 轮活动页标题一直是初赛
        if (titleText != null)
        {
            string title = FishInfoController.Instance.GetMatchText(
                FishInfoController.Instance.GetRoundTitleKey(round));
            if (!string.IsNullOrEmpty(title))
            {
                UIUtilities.EnableBestFit(titleText);
                titleText.text = title;
            }
        }

        // 活动页顶部说明：MatchLanguage 的 CarpMatchDes =「答对 {0} 个词赢得奖励，前 {1} 名晋级！」
        // ★ 活动页数字用 <size=70><color=#FFDC74>（开始界面是 #DD4400，两套分开），由 FormatMatchNumber 补样式，语言表只放纯数字。
        int upNumber = FishInfoController.Instance.GetUpNumber(round);
        tipsText.text = FishInfoController.FormatMatchText(
            FishInfoController.Instance.GetMatchText("CarpMatchDes"),
            FishInfoController.FormatMatchNumber(targetWordCount),
            FishInfoController.FormatMatchNumber(upNumber));
    }
   
    private void UpdateFishTime(string time="")
    {
        timeText.text = time;
    }

    protected void InitButton()
    {
        CloseBtn.AddVibraClickAction(OnClosePanel); // 绑定关闭按钮事件
        HelpBtn.AddClickAction(OnHelpPanel);

        // ★ 开始按钮：prefab 上 StartBtn 引用原先是空的，这里兜底按路径找一次再绑定
        EnsureStartButton();
        if (StartBtn != null)
            StartBtn.AddVibraClickAction(OnStartBtn);
    }

    /// <summary>prefab 未绑定 StartBtn 时的兜底查找（节点路径 UIBase/StartBtn）</summary>
    private void EnsureStartButton()
    {
        if (StartBtn != null) return;
        Transform t = transform.Find("UIBase/StartBtn");
        if (t != null) StartBtn = t.GetComponent<Button>();
    }

    /// <summary>
    /// 三个宝箱（左中右 = 第 1/2/3 名）点击 → 在该宝箱上方弹出奖励提示条 BoxAwardTip。
    /// prefab 上这三个只是 Image，没有 Button，这里运行时补一个（transition=None，避免点了变色）。
    /// </summary>
    private void InitAwardBoxButtons()
    {
        BindAwardBox(oneBoxImage, 1);
        BindAwardBox(twoBoxImage, 2);
        BindAwardBox(threeBoxImage, 3);
    }

    /// <summary>
    /// 懒加载该名次宝箱的提示条：commonitem/BoxAwardTip 是纯视觉横条（无 Canvas、无脚本），
    /// ★ 直接实例化在宝箱（BoxImage）子对象下 —— 宝箱被布局 / 缩放带动时提示条自动跟随，
    ///   纵向偏移由 BoxAwardTip 按名次给（第 1 名 313，第 2/3 名 212）。
    /// </summary>
    private BoxAwardTip EnsureAwardTip(Image boxImage, int rank)
    {
        int idx = rank - 1;
        if (boxImage == null || idx < 0 || idx >= _awardTips.Length) return null;
        if (_awardTips[idx] != null) return _awardTips[idx];

        GameObject prefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("commonitem", "BoxAwardTip");
        if (prefab == null)
        {
            Debug.LogWarning("[DashCompetition] 加载 commonitem/BoxAwardTip 失败，宝箱奖励提示不可用");
            return null;
        }

        GameObject go = Instantiate(prefab, boxImage.transform, false);
        go.name = "BoxAwardTip" + rank;

        BoxAwardTip tip = go.GetComponent<BoxAwardTip>();
        if (tip == null) tip = go.AddComponent<BoxAwardTip>();
        tip.Bind(rank);

        // 点提示条自身收起（它不是按钮，玩家点它多半是想关掉）
        Image bg = go.GetComponent<Image>();
        if (bg != null)
        {
            bg.raycastTarget = true;
            Button closeBtn = go.GetComponent<Button>();
            if (closeBtn == null) closeBtn = go.AddComponent<Button>();
            closeBtn.transition = Selectable.Transition.None;
            closeBtn.onClick.RemoveAllListeners();
            closeBtn .onClick.AddListener(() => { if (tip != null) tip.Hide(); });
        }

        go.SetActive(false);
        _awardTips[idx] = tip;
        return tip;
    }

    private void BindAwardBox(Image boxImage, int rank)
    {
        if (boxImage == null) return;

        // 必须可接收射线，否则点不到
        boxImage.raycastTarget = true;

        // 提示条挂在这个宝箱下（先建好，点击时只切显隐）
        EnsureAwardTip(boxImage, rank);

        Button btn = boxImage.GetComponent<Button>();
        if (btn == null) btn = boxImage.gameObject.AddComponent<Button>();

        // 箱子图由美术固定，不要 Button 的按下变色
        btn.transition = Selectable.Transition.None;
        btn.onClick.RemoveAllListeners();

        int boxRank = rank;                             // 闭包捕获：每个箱子名次不同
        Image box = boxImage;
        btn.onClick.AddListener(() => ToggleAwardTip(boxRank, box));
    }

    private void ToggleAwardTip(int rank, Image boxImage)
    {
        BoxAwardTip tip = EnsureAwardTip(boxImage, rank);
        if (tip == null) return;

        // 同一时刻只留一条：点别的宝箱直接换，点同一个收起
        bool willShow = !tip.IsShown;
        HideAwardTips();
        if (willShow) tip.Show();
    }

    private void HideAwardTips()
    {
        for (int i = 0; i < _awardTips.Length; i++)
        {
            if (_awardTips[i] != null) _awardTips[i].Hide();
        }
    }

    private void OnHelpPanel()
    {
        SystemManager.Instance.ShowPanel(PanelType.CompetitionHelp);
    }

    private void OnClosePanel()
    {
        HideFishItems();
        
        
        if (GameCoreManager.Instance.PanelState == PanelState.MainMenuPanel)
        {
            SystemManager.Instance.ShowPanel(PanelType.PrimaryInterface);
        }
        else if (GameCoreManager.Instance.PanelState == PanelState.GameHexPanel)
        {
            SystemManager.Instance.ShowPanel(PanelType.HexGamePlayArea);
        }
        else if (GameCoreManager.Instance.PanelState == PanelState.GamePingPanel)
        {
            ChessPlayArea.Instance?.RestoreFromSubPanel();
        } 
        if (SystemManager.Instance.PanelIsShowing(PanelType.ZenRankScreen))
        {
            Debug.Log("是否存在？" + PanelType.ZenRankScreen);
            SystemManager.Instance.HidePanel(PanelType.ZenRankScreen);
        }
        else if (GameCoreManager.Instance.PanelState == PanelState.FinishPingPanel)
        {
            SystemManager.Instance.ShowPanel(PanelType.ChessFinishView);
        }

        SystemManager.Instance.ShowPanel(PanelType.HeaderSection);
        
        base.Close(); // 隐藏面板
    }
    
    public override void OnHideAnimationEnd()
    {
       
        base.OnHideAnimationEnd();
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        if (_showStartBtnRoutine != null)
        {
            StopCoroutine(_showStartBtnRoutine);
            _showStartBtnRoutine = null;
        }
        FishInfoController.Instance.OnFishTimeUpdated -= UpdateFishTime;
        FishInfoController.Instance.OnFishMatchOver -= OnClosePanel;

        // 离开活动页时把提示条收掉，避免下次进来残留上一条（提示条常驻不销毁）
        HideAwardTips();

        EventDispatcher.instance.TriggerUpdateLayerCoin(false,true);
    }
}
