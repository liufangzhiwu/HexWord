using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public enum RankTabType
{
    World,      // 世界总榜
    Monthly,    // 本月榜
    HallOfFame  // 禅贤阁
}

public class OverallRankingScreen : UIWindow, IBackGestureClosePanel
{
    [Header("Top Bar UI")]
    [SerializeField] private Button backHome;
    [SerializeField] private Button helpButton;
    [SerializeField] private Text titleText;
    
    [Header("Banner Component")]
    [SerializeField] private OverallRankingBannerUI bannerUI;
    [Header("Tabs & Content UI")]
    [SerializeField] private Toggle worldTab;
    [SerializeField] private Toggle monthlyTab;
    [SerializeField] private Toggle hallOfFameTab;
    
    [SerializeField] private GameObject worldAndMonthlyPanel;
    [SerializeField] private OverallRankItem myRankItem;   // 世界和月榜都有,世界不显示奖励,月榜显示奖励
    [SerializeField] private GameObject hallOfFamePanel;
    [Header("世界榜")]
    [SerializeField] private Transform worldAndMonthlyListContent;
    [SerializeField] private MainRankingList mainRankingList;
    [Header("名人堂")]
    [SerializeField] private Transform hallOfFameContent;
    [SerializeField] private HallOfFameList hallOfFameList;

    [Header("更新时间提示文本")] 
    [SerializeField] private Text footerTipsText; // 底部提示文本："20分钟刷新一次" 等
    
    [Header("未进榜展位图")]
    [SerializeField] private GameObject emptyStatePanel;  // 未进榜展示图
    [SerializeField] private GameObject networkErrorIcon;  // 没有网络展示的图, 在未进榜站位图中
    [SerializeField] private GameObject lockedLotusIcon;       // 莲花图标, 与未进榜文本一起显示
    [SerializeField] private Text emptyStateText;          // 图中的提示

    private RankTabType _currentTab = RankTabType.HallOfFame;

    /// <summary>月榜宝箱奖励提示条（单例浮层，挂在 worldAndMonthlyPanel 根层跨行置顶）</summary>
    private BoxAwardTip _monthlyAwardTip;
    private int _monthlyAwardTipRank;
    private ScrollRect _worldAndMonthlyScrollRect;


    protected override void Awake()
    {
        base.Awake();
        
        ClearEditorTemplates(worldAndMonthlyListContent);
        ClearEditorTemplates(hallOfFameContent);
    }
    
    // 销毁 Content 下的所有原生子节点（非对象池生成的模板）
    private void ClearEditorTemplates(Transform contentParent)
    {
        if (contentParent == null) return;
        for (int i = contentParent.childCount - 1; i >= 0; i--)
        {
            Destroy(contentParent.GetChild(i).gameObject);
        }
    }
    protected override void InitializeUIComponents()
    {
        base.InitializeUIComponents();
        backHome.AddClickAction(OnClickBack);
        helpButton.AddClickAction(()=> SystemManager.Instance.ShowPanel(PanelType.OverallRankingHelp));
        worldTab.onValueChanged.AddListener((isOn) => { if(isOn) SwitchTab(RankTabType.World); });
        monthlyTab.onValueChanged.AddListener((isOn) => { if(isOn) SwitchTab(RankTabType.Monthly); });
        hallOfFameTab.onValueChanged.AddListener((isOn) => { if(isOn) SwitchTab(RankTabType.HallOfFame); });

        titleText.text = MultilingualManager.Instance.GetString("ZenBoard", "hudie");

        // 月榜宝箱点击 → 浮层奖励提示条
        if (mainRankingList != null)
            mainRankingList.OnBoxAwardTipRequest = ShowMonthlyBoxAwardTip;
        // 列表滚动时收起浮层（浮层按点击瞬间的 Box 世界坐标定位，滚动后位置会失效）
        _worldAndMonthlyScrollRect = worldAndMonthlyPanel != null
            ? worldAndMonthlyPanel.GetComponent<ScrollRect>()
            : null;
        if (_worldAndMonthlyScrollRect != null)
            _worldAndMonthlyScrollRect.onValueChanged.AddListener(_ => HideMonthlyBoxAwardTip());
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        HideMonthlyBoxAwardTip();
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        AudioManager.Instance.PlaySoundEffect("ShowUI");
        OverallRankingManager.Instance.InvalidateAllRanksCache();
        bannerUI.RefreshBannerInfo();
        // 1. 获取玩家分数与各榜单的解锁条件
        int myScore = GameDataManager.Instance.UserData.overallZenScore;
        int worldUnlockScore = OverallRankingManager.Instance.RankConfig.TotalRankUnlockScore;
        int monthlyUnlockScore = OverallRankingManager.Instance.RankConfig.MonthlyRankUnlockScore;
        RankTabType targetTab = RankTabType.World;
        if (myScore < worldUnlockScore)
        {
            if (myScore >= monthlyUnlockScore)
            {
                targetTab = RankTabType.Monthly; // 月榜已达标，降级看月榜
            }
        }
        
        worldTab.isOn = (targetTab == RankTabType.World);
        monthlyTab.isOn = (targetTab == RankTabType.Monthly);
        hallOfFameTab.isOn = (targetTab == RankTabType.HallOfFame);
        
        // 默认打开世界榜
        SwitchTab(targetTab);
        AdaptBanner();
        AnalyticMgr.ZenRankEnter("禅意榜");
    }
    private void AdaptBanner()
    {
        // 1. 找到该物体 (建议在脚本中用 public RectTransform overallRankingBanner; 拖拽赋值以提高性能。这里提供动态查找方法)
        Transform bannerTransform = transform.Find("OverallRankingBanner");
        if (bannerTransform == null) return;

        RectTransform bannerRect = bannerTransform.GetComponent<RectTransform>();

        // 2. 计算屏幕比例 (竖屏游戏通常 宽/高 < 1)
        // 传统的 16:9 比例约为 0.5625 (较宽)，而现代全面屏 19.5:9 约为 0.46 (较窄)
        float aspectRatio = (float)Screen.width / Screen.height;
        float targetMargin = 30f; // 默认给窄屏的 30
        // 设定分界线，0.5 约等于 18:9，大于它通常视为较宽的屏幕 (如 iPad, 老款 16:9 手机)
        if (UIUtilities.IsiPad())
        {
            targetMargin = 50f;
        }

        // 3. 设置 Left 和 Right
        // Left = offsetMin.x
        bannerRect.offsetMin = new Vector2(targetMargin, bannerRect.offsetMin.y);
        // Right = -offsetMax.x (向内缩进必须是负数)
        bannerRect.offsetMax = new Vector2(-targetMargin, bannerRect.offsetMax.y);
    }
    private IEnumerator CheckOpenHelp(bool isUnlocked, int ranks = 0)
    {
        yield return new WaitForSeconds(0.5f);
        if (!GameDataManager.Instance.OverallRank.HasShowZenHelp && _currentTab != RankTabType.World) 
        {
            SystemManager.Instance.ShowPanel(PanelType.OverallRankingHelp);
            GameDataManager.Instance.OverallRank.HasShowZenHelp = true;
        }

        yield return new WaitUntil(() =>
            GameDataManager.Instance.OverallRank.HasShowZenHelp &&
            !SystemManager.Instance.PanelIsShowing(PanelType.OverallRankingHelp));
        
        if (isUnlocked && ranks > 0 && string.IsNullOrEmpty(GameDataManager.Instance.UserData.UserName))
        {
         
            if (!GameDataManager.Instance.OverallRank.HasShowName)
            {
                // 弹出起名/奖励面板
                SystemManager.Instance.ShowPanel(PanelType.RewardNamePanel);
                GameDataManager.Instance.OverallRank.HasShowName = true;
            }
            else
            {
                // 弹窗次数已用完，提示用户手动前往设置
                MessageSystem.Instance.ShowTip("请前往设置昵称后再查看排行榜");
            }
        }
    }
    // ==========================================
    // 🌟 Tab 切换与数据加载调度
    // ==========================================
    private Coroutine _currentLoadCoroutine;
    private void SwitchTab(RankTabType tabType)
    {
        HideMonthlyBoxAwardTip(); // 切换页签时收起月榜宝箱奖励浮层
        _currentTab = tabType;
        int myScore = GameDataManager.Instance.UserData.overallZenScore;
        bool isUnlocked = true;
        
        // 1. 优先判断当前请求的页签是否在 Manager 中存在有效的缓存
        bool hasCache = false;
        if (tabType == RankTabType.World) hasCache = OverallRankingManager.Instance.IsTotalRankCached();
        else if (tabType == RankTabType.Monthly) hasCache = OverallRankingManager.Instance.IsMonthlyRankCached();
        else if (tabType == RankTabType.HallOfFame) hasCache = OverallRankingManager.Instance.IsHallOfFameCached();
        
        // 先检查是否有网络, 再检查是否达到开启条件
        if (!GameCoreManager.Instance.IsNetworkActive && !hasCache)
        {
            Debug.Log("[RankingDebug] 拦截：没有网络");
            ShowNoneState(true, true, MultilingualManager.Instance.GetString("PoorNetwork","hudie"));
            isUnlocked = false;
        }
        else if (tabType == RankTabType.World)
        {
            int unlockScore = OverallRankingManager.Instance.RankConfig.TotalRankUnlockScore;
            // int unlockScore = 10;
            Debug.Log($"[RankingDebug] 世界榜所需分数: {unlockScore}");
            if (myScore < unlockScore)
            {
                ShowNoneState(true, false, string.Format(MultilingualManager.Instance.GetString("OpenBoard","hudie"), unlockScore));
                isUnlocked = false;
            }
            else
            {
                ShowNoneState(false);
                footerTipsText.text = MultilingualManager.Instance.GetString("Refresh","hudie");
            }
        }
        else if (tabType == RankTabType.Monthly)
        {
            
            int unlockScore = OverallRankingManager.Instance.RankConfig.MonthlyRankUnlockScore;
            // int unlockScore = 10;
            Debug.Log($"[RankingDebug] 月榜所需分数: {unlockScore}");
            if (myScore < unlockScore)
            {
                ShowNoneState(true, false, string.Format(MultilingualManager.Instance.GetString("OpenBoard","hudie"), unlockScore));
                isUnlocked = false;
            }
            else
            {
                ShowNoneState(false);
                footerTipsText.text = MultilingualManager.Instance.GetString("Reset", "hudie");
            }
        }
        else if (tabType == RankTabType.HallOfFame)
        {
            ShowNoneState(false);
            footerTipsText.text = MultilingualManager.Instance.GetString("HallOfFameDesc", "hudie") ?? "历代宗师云集之地";
        }
        // 2. 核心优化：严格的互斥显隐控制
        if (isUnlocked)
        {
            // 面板显隐控制
            worldAndMonthlyPanel.SetActive(tabType is RankTabType.World or RankTabType.Monthly);
            hallOfFamePanel.SetActive(tabType == RankTabType.HallOfFame);
            bannerUI.SetTimer(false); // 默认关闭倒计时
            
            if (_currentLoadCoroutine != null)
            {
                StopCoroutine(_currentLoadCoroutine);
                _currentLoadCoroutine = null;
            
                // 兜底：如果掐死旧协程时 loading 还在，强制关掉，防止卡屏幕
                MessageSystem.Instance.HideLoadingAnimation(); 
            }
            // 记录新的协程引用
            _currentLoadCoroutine = StartCoroutine(LoadTabDataRoutine(tabType));
        }
        else
        {
            worldAndMonthlyPanel.SetActive(false);
            hallOfFamePanel.SetActive(false);
            if (mainRankingList != null) mainRankingList.ClearAllUiItem();
            if (hallOfFameList != null) hallOfFameList.ClearAllUiItem();
            StartCoroutine(CheckOpenHelp(false, 0));
        }
    }
    
    // ==========================================
    // 🌟 月榜宝箱奖励提示条（浮层，跨行置顶）
    // ==========================================

    private BoxAwardTip EnsureMonthlyAwardTip()
    {
        if (_monthlyAwardTip != null) return _monthlyAwardTip;
        if (worldAndMonthlyPanel == null) return null;

        GameObject prefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("commonitem", "BoxAwardTip");
        if (prefab == null)
        {
            Debug.LogWarning("[OverallRanking] 加载 commonitem/BoxAwardTip 失败，月榜宝箱奖励提示不可用");
            return null;
        }

        // 挂在榜单面板根层（不是循环列表 cell 下）：滚动/复用不会带走它，SetAsLastSibling 压在所有行之上
        GameObject go = Instantiate(prefab, worldAndMonthlyPanel.transform, false);
        go.name = "MonthlyBoxAwardTip";

        BoxAwardTip tip = go.GetComponent<BoxAwardTip>();
        if (tip == null) tip = go.AddComponent<BoxAwardTip>();

        // 点提示条自身收起（与竞速侧一致）
        Image bg = go.GetComponent<Image>();
        if (bg != null)
        {
            bg.raycastTarget = true;
            Button closeBtn = go.GetComponent<Button>();
            if (closeBtn == null) closeBtn = go.AddComponent<Button>();
            closeBtn.transition = Selectable.Transition.None;
            closeBtn.onClick.RemoveAllListeners();
            closeBtn.onClick.AddListener(() => { if (tip != null) tip.Hide(); });
        }

        go.SetActive(false);
        _monthlyAwardTip = tip;
        return tip;
    }

    private void ShowMonthlyBoxAwardTip(int rank, RectTransform box)
    {
        // 点同一个名次 → 收起（与竞速侧 toggle 一致）
        if (_monthlyAwardTip != null && _monthlyAwardTip.IsShown && _monthlyAwardTipRank == rank)
        {
            HideMonthlyBoxAwardTip();
            return;
        }
        HideMonthlyBoxAwardTip(); // 同一时刻只留一条：先收起旧名次
        BoxAwardTip tip = EnsureMonthlyAwardTip();
        if (tip == null) return;

        RectTransform bounds = _worldAndMonthlyScrollRect != null
            ? _worldAndMonthlyScrollRect.viewport
            : null;
        tip.BindMonthlyOverlay(rank, box, worldAndMonthlyPanel.transform as RectTransform, bounds);
        _monthlyAwardTipRank = rank;
        tip.Show();
    }

    private void HideMonthlyBoxAwardTip()
    {
        if (_monthlyAwardTip != null) _monthlyAwardTip.Hide();
    }

    private void ShowNoneState(bool show, bool isWifiError = false, string text = "")
    {
        emptyStatePanel.SetActive(show);
        if (show)
        {
            networkErrorIcon.SetActive(isWifiError);
            lockedLotusIcon.SetActive(!isWifiError);
            emptyStateText.text = text;
        }
    }
    // ==========================================
    // 🌟 列表渲染逻辑
    // ==========================================
    private IEnumerator LoadTabDataRoutine(RankTabType tabType)
    {
        bool isCached = false; // 记录当前页签是否使用了缓存
        switch (tabType)
        {
            case RankTabType.World:
                isCached = OverallRankingManager.Instance.IsTotalRankCached();
                if (!isCached) MessageSystem.Instance.ShowLoadingAnimation(); // 仅在无缓存时显示
                yield return OverallRankingManager.Instance.FetchTotalRankRoutine();
                if (!isCached) MessageSystem.Instance.HideLoadingAnimation(); // 数据请求完毕后隐藏
                if (_currentTab != tabType) yield break;
                // 确保无论是新拉取的数据，还是20分钟内的缓存，都在渲染前将最新分数同步进去
                OverallRankingManager.Instance.SyncLocalScoreToCache();
                // 1. 将底层网络数据转换为 UI 展示数据
                var worldStates = new List<OverallRankState>();
                // 世界榜只展示前 200 名，200 名以后统一显示为 "200+"（自己的名次在底部常驻条目展示）
                foreach (var entry in OverallRankingManager.Instance.TotalRanks.Take(OverallRankingManager.FullRankDisplayCount))
                {
                    worldStates.Add(ConvertEntryToState(entry, false));
                }
                StartCoroutine(CheckOpenHelp(true, worldStates.Count));
                
                // 2. 传给列表渲染
                mainRankingList.IsMonthly = false;
                if (worldStates.Count > 0) mainRankingList.Initlize(worldStates, true); 
                else mainRankingList.ClearAllUiItem(); // 如果没有数据，清空列表表现
               
                // 3. 单独刷新底部的"我自己"的常驻UI
                UpdateMyRankItem(OverallRankingManager.Instance.MyTotalRankData, false);
                break;
            case RankTabType.Monthly:
                isCached = OverallRankingManager.Instance.IsMonthlyRankCached();
                if (!isCached) MessageSystem.Instance.ShowLoadingAnimation();
                yield return OverallRankingManager.Instance.FetchMonthlyRankRoutine();
                if (!isCached) MessageSystem.Instance.HideLoadingAnimation();
                if (_currentTab != tabType) yield break;
                // 假设后端返回了倒计时字段 (由于没有直接引用 Response，这里使用你 Manager 里的属性，如果没有请自行补充)
                bannerUI.SetTimer(true, OverallRankingManager.Instance.GetActualMonthlyRemainingSeconds()); 
                // 确保无论是新拉取的数据，还是20分钟内的缓存，都在渲染前将最新分数同步进去
                OverallRankingManager.Instance.SyncLocalScoreToCache();
            
                //  1. 转换数据
                var monthlyStates = new List<OverallRankState>();
                // 月榜同样只展示前 200 名，200 名以后统一显示为 "200+"
                foreach (var entry in OverallRankingManager.Instance.MonthlyRanks.Take(OverallRankingManager.FullRankDisplayCount))
                {
                    monthlyStates.Add(ConvertEntryToState(entry, true));
                }
                StartCoroutine(CheckOpenHelp(true,monthlyStates.Count));
                
                //  2. 传给列表渲染
                mainRankingList.IsMonthly = true;
                if (monthlyStates.Count > 0) mainRankingList.Initlize(monthlyStates, true);
                else mainRankingList.ClearAllUiItem();
               
                // 3. 单独刷新底部的"我自己"的常驻UI
                UpdateMyRankItem(OverallRankingManager.Instance.MyMonthlyRankData, true);
                break;

            case RankTabType.HallOfFame:
                isCached = OverallRankingManager.Instance.IsHallOfFameCached();
                if (!isCached) MessageSystem.Instance.ShowLoadingAnimation();
                yield return OverallRankingManager.Instance.FetchHallOfFameRoutine();
                if (!isCached) MessageSystem.Instance.HideLoadingAnimation();
                if (_currentTab != tabType) yield break;
                // 1. 按月份分组，并转换为循环列表需要的 HallOfFameGroupData 结构
                var list = OverallRankingManager.Instance.HallOfFameRanks;
                var groupedData = list.GroupBy(x => x.period_date).ToList();
                var hallOfFameStates = new List<HallOfFameGroupData>();
                foreach (var group in groupedData)
                {
                    hallOfFameStates.Add(new HallOfFameGroupData
                    {
                        Date = group.Key,
                        TopPlayers = group.OrderBy(x => x.rank).Take(3).Select(entry => new MonthlyTopPlayer
                        {
                            Rank = entry.rank,
                            Avatar = entry.avatar,
                            Frame = entry.avatar_frame,
                            Name = entry.nickname,
                            Score = entry.score
                        }).ToList()
                    });
                }
                // 2. 注入名人堂循环列表并刷新
                if (hallOfFameStates.Count > 0) hallOfFameList.Initlize(hallOfFameStates, true);
                else hallOfFameList.ClearAllUiItem();
                break;
        }
    }
    // 辅助方法：控制底部自己排名的显示与隐藏
    private void UpdateMyRankItem(LeaderboardEntry myData, bool isMonthly)
    {
        if (myData != null && myData.rank > 0) 
        {
            myRankItem.gameObject.SetActive(true);
            myRankItem.SetRankInfo(ConvertEntryToState(myData, isMonthly), isMonthly, true);
        }
        else
        {
            myRankItem.gameObject.SetActive(false);
        }
    }
    // ==========================================
    // 🌟 数据转换与辅助工具
    // ==========================================
    private OverallRankState ConvertEntryToState(LeaderboardEntry entry, bool isMonthly)
    {
        var state = new OverallRankState
        {
            PlayerId = entry.user_id,
            Rank = entry.rank,
            Avatar = entry.avatar,
            Frame = entry.avatar_frame,
            Name = entry.nickname,
            Score = entry.score,
            Reward = 0
        };

        // 如果是月榜，根据排名附带金币奖励信息（前三名是宝箱，不需要金币数值）
        // bug74：以前这里写死 200，没有读取配置表；现在统一从 OverallZenContrl.RankBox 查表。
        if (isMonthly && entry.rank >= 4)
        {
            state.Reward = OverallRankingManager.Instance != null
                ? OverallRankingManager.Instance.GetMonthlyGoldReward(entry.rank)
                : 0;
        }

        return state;
    }
    private void ClearPool(ObjectPool pool, Transform parent)
    {
        // 遍历 Content 下的所有活跃子节点并回收
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            var poolObj = parent.GetChild(i).GetComponent<PoolObject>();
            if (poolObj != null)
            {
                pool.ReturnObjectToPool(poolObj);
            }
        }
    }
    /// <summary>侧滑 = 点界面返回按钮。</summary>
    public void CloseFromBackGesture()
    {
        OnClickBack();
    }

    private void OnClickBack()
    {
        if (GameCoreManager.Instance.PanelState == PanelState.MainMenuPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.PrimaryInterface);
        }
        else if (GameCoreManager.Instance.PanelState == PanelState.FinishXiaoPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.StageFinishView);
        }else if (GameCoreManager.Instance.PanelState == PanelState.FinishPingPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.ChessFinishView);
        }
        else if (GameCoreManager.Instance.PanelState == PanelState.GameXiaoPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.GamePlayArea);
        }
        else if (GameCoreManager.Instance.PanelState == PanelState.GameHexPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.HexGamePlayArea);
        }
        else if (GameCoreManager.Instance.PanelState == PanelState.GamePingPanel)
        {
            SystemManager.Instance.HidePanel(PanelType.ChessPlayArea);
        }
        if (SystemManager.Instance.PanelIsShowing(PanelType.ButterflyHome))
        {
            SystemManager.Instance.HidePanel(PanelType.ButterflyHome);
        }
        SystemManager.Instance.HidePanel(PanelType.OverallRankingScreen, true, () =>
        {
            SystemManager.Instance.ShowPanel(PanelType.PrimaryInterface);
            SystemManager.Instance.ShowPanel(PanelType.HeaderSection);
        });
   
    }
}
