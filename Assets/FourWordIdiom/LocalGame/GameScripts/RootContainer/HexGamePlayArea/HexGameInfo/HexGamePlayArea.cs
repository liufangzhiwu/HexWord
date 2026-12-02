using System.Collections;
using System.Collections.Generic;
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using Middleware;
using Random = System.Random;

public class HexGamePlayArea : UIWindow
{
    [SerializeField] private GameObject GameBase;   
    [SerializeField] private GameObject ButterflyPrefab;
    [SerializeField] private GameObject ButterflyObj;
    [SerializeField] private GameObject StageOverObj;      
    [SerializeField] private GameObject TipCostObj;      
    [SerializeField] private GameObject TipLight;      
    [SerializeField] private GameObject AutoTipLight;
    [SerializeField] private GameObject TipsCounttxt;        
         
    [SerializeField] private GameObject PupaProgress;       
    [SerializeField] private GameObject AutoTipCostObj;       
    [SerializeField] private GameObject AutoTipCounttxt;        

    [SerializeField] private Button AutoTipsBtn;
    [SerializeField] private Button TipsButton;
    [SerializeField] private Button ShopBtn;
    [SerializeField] private Text Stagetxt;
    
    public GameObject redpoint;
    public GameObject sale;
    
    //选定词面板
    [SerializeField] private ChoicePuzzleTable choicePuzzleTable;
    //字块矩阵面板
    [SerializeField] private CrossPuzzleGrid crossPuzzleGrid = null;
    //组成词处理面板
    [SerializeField] private PuzzleTileBoard PuzzleTileBoard = null;
    //可选词汇列表
    private HashSet<string> selectablePuzzles;
    // 获取棋盘上所有剩余的单词
    List<string> leftPuzzles;
    private ObjectPool tileLetterTextPool;
    private WordMatrixExplorer boardExplorer;
    private DateTime StartTime;

    List<GameObject> Effect_Butterflys=new List<GameObject>(); 
    //连词错误次数
    private int wordErrorCount;
    private int usetoolCount;
    
    private int useButterflyCount;
    private bool IsUseButterfly;
    /// <summary>
    /// 是否显示错误次数提示
    /// </summary>
    private bool IsShowTipLight;
    private bool firstenter;
    
    private float inactivityThreshold = 5f; // 无操作判定阈值（秒）

    private StageInfo CurStageInfo
    {
        get { return StageHexController.Instance.CurStageInfo; }
    }
    
    private StageProgressData CurStageData
    {
        get { return StageHexController.Instance.CurStageData; }
    }

    protected override void Awake()
    {
        base.Awake();
        InitializeButtons();
        Initialize();
        firstenter = true;
        IsUseButterfly=false;
        IsShowTipLight=false;
    }

    protected  void InitializeButtons()
    {
        TipsButton.AddClickAction(UseTips,"");
        AutoTipsBtn.AddClickAction(UseAutoTips,"");
        ShopBtn.AddClickAction(OnClickShop);
    }

    public void Initialize()
    {
        selectablePuzzles = new HashSet<string>();
        
        choicePuzzleTable.Initialize();
        //PuzzleTileBoard.InitPuzzleTileBoard();      
        crossPuzzleGrid.Initialize();
    }

    private void InitUI()
    {
        Stagetxt.text =MultilingualManager.Instance.GetString("Level")+" " + CurStageInfo.StageNumber;
        InitToolUI();
    }

    private void InitToolUI(int value=0,bool isfirst=false)
    {
        // 提示灯（toolInfo[102]）与火箭/自动完成（toolInfo[104]）共用同一套角标规则：
        //   数量 > 0  → 显示数量文本，隐藏「+」
        //   数量 <= 0 → 隐藏数量文本，显示「+」（提示可补充）
        //   角标底板常显，否则玩家在数量为 0 时看不到补充入口。
        // 注意字段名的历史包袱：TipCostObj / AutoTipCostObj 实际指向的是角标底板
        // （TipsBtn/TipCoutBg、rocketBtn/AutoCoutBg），不是金币价格容器。
        RefreshToolCountBadge(AutoTipCostObj, AutoTipCounttxt, 104);
        RefreshToolCountBadge(TipCostObj, TipsCounttxt, 102);

        redpoint.SetActive(!GameDataManager.Instance.UserData.isHideShopRedPoint);
        sale.SetActive(!GameDataManager.Instance.UserData.isHideShopRedPoint);
    }

    /// <summary>
    /// 刷新道具按钮的数量角标。
    /// </summary>
    /// <param name="countBadge">角标底板节点（TipsBtn/TipCoutBg 或 rocketBtn/AutoCoutBg）</param>
    /// <param name="countTextNode">数量文本节点（TipCoutBg/CountText 或 AutoCoutBg/TipsText）</param>
    /// <param name="toolId">道具 ID：102=提示灯，104=自动完成（火箭）</param>
    private void RefreshToolCountBadge(GameObject countBadge, GameObject countTextNode, int toolId)
    {
        if (countBadge == null) return;

        int count = 0;
        var userData = GameDataManager.Instance != null ? GameDataManager.Instance.UserData : null;
        if (userData != null && userData.toolInfo != null &&
            userData.toolInfo.TryGetValue(toolId, out ToolInfo tool) && tool != null)
        {
            count = tool.count;
        }

        // 角标底板常显：数量为 0 时也要露出「+」，让玩家知道这里能补充道具
        if (!countBadge.activeSelf) countBadge.SetActive(true);

        // 按名字找「+」号，避免预制体子节点顺序变动时点错节点
        Transform addIcon = null;
        foreach (Transform child in countBadge.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == "AddIcon")
            {
                addIcon = child;
                break;
            }
        }

        bool hasCount = count > 0;

        if (countTextNode != null)
        {
            countTextNode.SetActive(hasCount);
            if (hasCount)
            {
                Text text = countTextNode.GetComponentInChildren<Text>(true);
                if (text != null) text.text = count.ToString();
            }
        }

        if (addIcon != null) addIcon.gameObject.SetActive(!hasCount);
    }

    /// <summary>
    /// 关卡时长计时的暂停判据：暂停页 / 商店 / 道具与词典弹窗 / 失败页 / 评分页，以及广告播放期间。
    /// 这些时段不计入关卡时长。
    /// </summary>
    private bool IsLevelTimePausedByUI()
    {
        var sm = SystemManager.Instance;
        if (sm == null) return true;

        bool isPopShowing =
            sm.PanelIsShowing(PanelType.LevelWordScreen) ||
            sm.PanelIsShowing(PanelType.GetItemScreen) ||
            sm.PanelIsShowing(PanelType.ShopScreen) ||
            sm.PanelIsShowing(PanelType.PauseGameScreen) ||
            sm.PanelIsShowing(PanelType.FailGameScreen) ||
            sm.PanelIsShowing(PanelType.ContinueGameWindow) ||
            sm.PanelIsShowing(PanelType.RateUsScreen);

        bool isAdPlaying = Game.self != null && Game.self.Ads != null && Game.self.Ads.IsPlaying;

        return isPopShowing || isAdPlaying;
    }

    private void Update()
    {
        if (GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return;
        GameDataManager.Instance.UserData.SyncStageTime(IsLevelTimePausedByUI());
    }

    protected override void OnEnable()
    {
        GameCoreManager.Instance.PanelState = PanelState.GameHexPanel;
        InitUI();
        EventDispatcher.instance.OnLetterSelected += OnLetterSelected;
        //EventManager.OnComboTriggerButterfly +=UseButterfly;
        EventDispatcher.instance.OnChoicePuzzleSetStatus += ChoicePuzzleSetStatus;
        EventDispatcher.instance.OnCheckShowTutorial += CheackShowTotrialEvent;
        EventDispatcher.instance.OnAutoPassLevel += AutoPassLevel;
        
        StartCoroutine(SetupGameData());
        boardExplorer = new WordMatrixExplorer(CurStageData.BoardSnapshot,CurStageData.GetLeftPuzzles());
        AudioManager.Instance.PlaySoundEffect("EnterStage");
        EventDispatcher.instance.TriggerChoicePuzzleSetStatus(true);
        //LevelPuzzleBtn.gameObject.SetActive(false);
        
        StartTime = DateTime.Now;
        EventDispatcher.instance.OnChangeGoldUI += InitToolUI;

        // ★ 奖励飞入落点：本界面上的提示灯 / 火箭按钮
        //   （非商店场景弹的奖励面板靠注册表找到这两个落点，否则奖励只能凭空到账）
        RegisterAwardFlyTargets();
        // 开始检测协程
        if (CurStageInfo.StageNumber <= 1)
        {
            StartCoroutine(CheckInactivity());
            StageHexController.Instance.tipPuzzle = "";
        }
        
        TipsButton.enabled = false;
        AutoTipsBtn.enabled = false;
        
        GameCoreManager.Instance.SetBackgroundImage(new Color(1,1,1,0.75f));
    }
    
    LevelModes GetLevelDifficulty(int levelNumber) {
        if (levelNumber % 5 == 0) {
            if ((levelNumber / 5) % 2 == 1) {
                return LevelModes.Hard;
            } else {
                return LevelModes.ExtraHard;
            }
        }
        return LevelModes.Normal;
    }

    IEnumerator SetupGameData()
    {
        IsUseButterfly=false;
        // 等待当前帧的所有渲染操作完成
        yield return new WaitForSeconds(0.2f);
        
        StageHexController.Instance.CurLevelMode=GetLevelDifficulty(CurStageData.StageId);
        // 记录本关难度模式（困难/极难的 HardView 提示面板已按需求移除，不再弹出）

        SetupGame();
        AutoTipsBtn.gameObject.SetActive(CurStageData.StageId >=10);
        TipsButton.gameObject.SetActive(CurStageData.StageId >=2);
        // 获取 RectTransform 组件
        RectTransform rectTransform = GetComponent<RectTransform>();
        rectTransform.offsetMin = new Vector2(0, 100); // Left 和 Bottom
        if (GameDataManager.Instance.UserData.CurrentHexStage >= 2)
        {
#if UNITY_HUAWEI||UNITY_ANDROID
            rectTransform.offsetMin = new Vector2(0, -40); // Left 和 Bottom
#endif
        }
        //在第7关且词语少于9个的时候可以显示横幅广告
        //int rows=StageHexController.Instance.CurStageInfo.CurBoardData.rows-StageHexController.Instance.CurStageInfo.CurBoardData.minRow;
        if (CurStageInfo.StageNumber >= 1)
        {
#if UNITY_OPENHARMONY
            // ★ 与拼字玩法（ChessPlayArea）同口径：Banner 统一走广告规则层，
            //   不再直接 Game.self.Ads.ShowBanner()——直连会绕过「去广告生效 / 分层开关关闭」的拦截，
            //   导致买了去广告（永久或限时）后六边形玩法里横幅照样出现。
            if (AdRuleManager.Instance != null && AdRuleManager.Instance.CanShowBanner())
            {
                AdRuleManager.Instance.TryShowBanner();
                rectTransform.offsetMin = new Vector2(0, 150); // Left 和 Bottom
                Debug.LogError("底部位置" + rectTransform.offsetMin);
            }
            else
            {
                // Banner 不展示时不给底部额外留白，避免棋盘下方空一条
                Debug.Log("[HexGamePlayArea] Banner 被拦截（去广告生效 / 分层开关关闭），底部不额外留白");
            }
#endif
        }

        yield return new WaitForSeconds(0.4f);
        
        if (CurStageData.StageId !=1&&CurStageData.StageId !=2&&CurStageData.StageId !=3&&CurStageData.StageId !=6&& CurStageData.PuzzleHints.Count <= 0
            &&StageHexController.Instance.IsFirstEnterStage)
        {
            if (useButterflyCount <= 2)
            {
                for (int i = 0; i < useButterflyCount; i++)
                {
                    GameObject Effect_Butt=Instantiate(ButterflyPrefab,ButterflyObj.transform.parent); 
                    Effect_Butterflys.Add(Effect_Butt);
                }
            }
            //ToolInfo toolInfo =  GameDataManager.Instance.UserData.toolInfo[103];

            crossPuzzleGrid.SetPuzzleBoardState(true);
        }
        else
        {
            crossPuzzleGrid.SetPuzzleBoardState(true);
        }
        
        if (StageHexController.Instance.IsFirstEnterStage)
        {
            wordErrorCount = 0;
            usetoolCount = 0;
            yield return new WaitForSeconds(1f);
            ShopManager.shopManager.ShowLimitAdsPanel();

            StageHexController.Instance.IsFirstEnterStage = false;
            yield return new WaitForSeconds(0.5f);
            TipsButton.enabled = true;
            AutoTipsBtn.enabled = true;
        }
        else
        {
            yield return new WaitForSeconds(1.5f);
            TipsButton.enabled = true;
            AutoTipsBtn.enabled = true;
        }
        
        TipLight.gameObject.SetActive(false);
        AutoTipLight.gameObject.SetActive(false);
        
        
    }

    //设置当前关卡数据（配置数据、保存进度数据）
    public void SetupGame()
    {
        // 确保所选单词不可见
        choicePuzzleTable.Reset();

        // 根据关卡数据生产字块矩阵
        crossPuzzleGrid.CreatePuzzles(true);

        //先设置单词列表处理器
        PuzzleTileBoard.Setup(CurStageInfo, CurStageData);   
        
        UpdateSelectablePuzzles();
        UpdateLeftPuzzles();
    } 

    /// <summary>
    /// 选中词语回调事件
    /// </summary>
    private void OnLetterSelected(string Puzzle, List<int[]> gridCellPositions)
    {
        /// <summary>
        /// 检查词语是否为当前关卡词语
        /// </summary>
        if (StageHexController.Instance.CurStageInfo.IsPuzzleInStage(Puzzle))
        {
            StartCoroutine(PuzzleSelectedEvent(Puzzle, gridCellPositions));
            //是否新手引导的词
            if (Puzzle == GuideSystem.Instance.targetPuzzle && GameDataManager.Instance.UserData.GetTutorialProgress() <= 2)
            {
                GuideSystem.Instance.CloseGuide();
            }
            
            TipLight.gameObject.SetActive(false);
            AutoTipLight.gameObject.SetActive(false);
        }
        else
        {
             EventDispatcher.instance.TriggerPlayChoicePuzzle(gridCellPositions, true);
             EventDispatcher.instance.TriggerUpdateRewardPuzzle(false);
             wordErrorCount++;
             
             if(wordErrorCount>=3&&!IsShowTipLight)
             {
                 ShowToolTipLight();
             }
        }
    }

    private void ShowToolTipLight()
    {
        IsShowTipLight=true;
        
        ToolInfo SingletoolInfo = GameDataManager.Instance.UserData.toolInfo[102];
        ToolInfo WordtoolInfo = GameDataManager.Instance.UserData.toolInfo[104];

        if (CurStageInfo.StageNumber >= 10)
        {
            if (SingletoolInfo.count>0&&WordtoolInfo.count>0)
            {
                if (SingletoolInfo.count >= WordtoolInfo.count)
                {
                    TipLight.gameObject.SetActive(true);
                    AutoTipLight.gameObject.SetActive(false);
                }
                else
                {
                    AutoTipLight.gameObject.SetActive(true);
                    TipLight.gameObject.SetActive(false);
                }
            }
            else
            {
                if (SingletoolInfo.count > 0)
                {
                    TipLight.gameObject.SetActive(true);
                    AutoTipLight.gameObject.SetActive(false);
                }
                else if (WordtoolInfo.count > 0)
                {
                    AutoTipLight.gameObject.SetActive(true);
                    TipLight.gameObject.SetActive(false);
                }
                else
                {
                    TipLight.gameObject.SetActive(true);
                    AutoTipLight.gameObject.SetActive(false);
                }
            }
        }
        else
        {
            TipLight.gameObject.SetActive(true);
            AutoTipLight.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// 处理已组合词语事件（重构版）
    /// 新增差异化处理：根据词语类型和游戏状态执行不同逻辑
    /// </summary>
    IEnumerator PuzzleSelectedEvent(string puzzle, List<int[]> gridCellPositions)
    {
        // 第一阶段：基础响应
        choicePuzzleTable.FadeOut(0.2f);      

        // 检查是否已找到
        if (choicePuzzleTable.CheckPuzzleFound(puzzle)) yield break;
        
        // 保存词语
         StageHexController.Instance.AddFoundPuzzle(puzzle);

        // 差异化点2：根据词语类型选择动画
        PlayPuzzleAnimation(puzzle, gridCellPositions);
        
        StartCoroutine(FlyPupaToPuzzle(gridCellPositions));

        // 禁用网格单元
        crossPuzzleGrid.RemovePuzzleFound(gridCellPositions);
        
        // 差异化点3：根据游戏模式调整反馈
        PlaySelectionFeedback();

        yield return new WaitForSeconds(0.2f);
        
        // 更新单词进度
        PuzzleTileBoard.UpdateWordProgress();

        // 更新可选词语
        UpdateSelectablePuzzles();

        // 关卡完成检查
        bool stageCompleted = CheckStageComplete();
        if (stageCompleted)
        {
            EventDispatcher.instance.TriggerChangeTopRaycast(false);
            StartCoroutine(HandleStageCompletion());
        }
        else
        {
            EventDispatcher.instance.TriggerUpdateRewardPuzzle(true);
            EventDispatcher.instance.TriggerCheckShowTutorial();
            yield return new WaitForSeconds(1f);
            EventDispatcher.instance.TriggerAutoPassLevel();
        }

        UpdateLeftPuzzles();
        RecordPuzzleAnalytics(puzzle);

        // ★ 最后一词的 level_progress 落完之后，立刻定格本局时长并上报 level_completed，
        //   不再等结算流程里的 0.7s 等待与动画（那时长会被拉长，中途杀进程还会丢事件）。
        if (stageCompleted)
            StageHexController.Instance.ReportStageCompletedOnLastWord();

        wordErrorCount = 0;
        usetoolCount = 0;
    }
    
    private IEnumerator FlyPupaToPuzzle(List<int[]> gridCellPositions)
    {
        if(CurStageData.PupaDatas==null) yield break;
        
        crossPuzzleGrid.CheckPupaleTileAnim(gridCellPositions);
        
        if(CurStageData.PupaDatas.breakProgress>=4)
        {
            ButterfliesManager.Instance.AddObtainedPupaOnGamePanel(crossPuzzleGrid.PupatileView.transform);

            CurStageData.PupaDatas = null;
            yield return new WaitForSeconds(0.5f);
            crossPuzzleGrid.PupatileView.HideElement();
            crossPuzzleGrid.PupatileView = null;
            AudioManager.Instance.PlaySoundEffect("getPupa");
        }
    }
    
    // 数据分析封装
    private void RecordPuzzleAnalytics(string puzzle)
    {   
        int puzzleId = CurStageData.FoundTargetPuzzles.Count;
        TimeSpan timeSpan = DateTime.Now.Subtract(StartTime);
        // 获取数值
        float secondsValue = (float)Math.Round(timeSpan.TotalSeconds, 1);
        // 规范 lv_content.level_e 要求每个词都带用户难度e值，六边形玩法同样有动态难度
        float energy = GameDataManager.Instance.ChessDynamicHardSave.EnergyValue;
        
        AnalyticMgr.LevelProgress(puzzleId, puzzle, secondsValue,
            wordErrorCount,StageHexController.Instance.PuzzleComboCount,usetoolCount, energy);

        // ★ 同棋盘玩法：每答对一个词落一次账，避免结算时长只依赖通关那一次封存
        GameDataManager.Instance.UserData.SealStageTime();

        StartTime = DateTime.Now;
    }

    // 差异化点2：动画选择
    private void PlayPuzzleAnimation(string puzzle, List<int[]> positions)
    {
        // 根据词语长度选择不同动画
        if (puzzle.Length > 4)
        {
             //LettersToMovePuzzleTileAnim(puzzle, positions);
        }
        else
        {
            LettersToMovePuzzleTileAnim(puzzle, positions);
        }
        
    }
  

    // 差异化点3：反馈调整
    private void PlaySelectionFeedback()
    {
        // 基础音效
        AudioManager.Instance.PlaySoundEffect("ciright");
        //AudioManager.Instance.TriggerVibration(30, 40);
    }


    // 差异化点6：完成处理
    private IEnumerator HandleStageCompletion()
    {       
        StageHexController.Instance.CompleteStage(CurStageInfo.StageNumber);

        yield return new WaitForSeconds(0.2f);
        
        _windowAnimator.Play("StageOver");
        StageOverObj.gameObject.SetActive(true);
        StageHexController.Instance.ActiveTileSize = 0;
    }
    
    private void ChoicePuzzleSetStatus(bool status)
    {
        choicePuzzleTable.gameObject.SetActive(status);
    }

    private void AutoPassLevel()
    {
        if (GameCoreManager.Instance.IsTrueAuto)
        {
            string selectedPuzzle = GetRandomTipsPuzzle();
            if (!string.IsNullOrEmpty(selectedPuzzle))
            {
                List<PuzzleTile> puzzleDatas = crossPuzzleGrid.GetPuzzleTileRowCol(selectedPuzzle);
                EventDispatcher.instance.TriggerLetterSelected(selectedPuzzle, crossPuzzleGrid.GetPuzzleGridRowCol(puzzleDatas));
            }
        }
    }

    private void CheackShowTotrialEvent()
    {
        StartCoroutine(CheackShowTotrial());
    }
    
    IEnumerator CheackShowTotrial()
    { 
        yield return new WaitForSeconds(0.1f);
        
        if (GameDataManager.Instance.UserData.GetTutorialProgress() < 2)
        {
            string Str = GetRandomTipsPuzzle(true);
            selectablePuzzles.Contains(Str);
            GuideSystem.Instance.PuzzleGrids= crossPuzzleGrid.GetPuzzleTileRowCol(Str);
            GuideSystem.Instance.targetPuzzle = Str;
            GuideSystem.Instance.DisplayGuide();
        }

        if (CurStageData.StageId == 2&&GameDataManager.Instance.UserData.GetTutorialProgress()==2)
        {
            yield return new WaitForSeconds(0.2f);
            //提示首字
            GuideSystem.Instance.activeToolObject= TipsButton.gameObject;
            GuideSystem.Instance.DisplayGuide();
        }
        
        if (CurStageData.StageId == 10&&GameDataManager.Instance.UserData.GetTutorialProgress()==3)
        {
            yield return new WaitForSeconds(0.2f);
            GuideSystem.Instance.activeToolObject =AutoTipsBtn.gameObject;
            GuideSystem.Instance.DisplayGuide();
        }
    }
    
    /// <summary>
	/// 更新当前关卡可以直接选择组合的成语
	/// </summary>
	private void UpdateSelectablePuzzles()
    {
        selectablePuzzles.Clear();
        selectablePuzzles = boardExplorer.ExploreWordMatrix();
        
        if (boardExplorer.leftBlock != null&&selectablePuzzles.Count>0)
        {
            string str=selectablePuzzles.ElementAt(0);
            if(str.Contains(boardExplorer.leftBlock.character))
            {
                //更新重置的字块
                List<char> layers = CurStageData.BoardSnapshot.board[boardExplorer.leftBlock.position.x][boardExplorer.leftBlock.position.y];
                crossPuzzleGrid.UpdateRemainingTiles(boardExplorer.leftBlock.position.x, boardExplorer.leftBlock.position.y, layers);
            }
        }
    }

    private void UpdateLeftPuzzles()
    {
        if(CurStageData.FoundTargetPuzzles!=null)
            leftPuzzles = CurStageInfo.Puzzles.FindAll(Puzzle => !CurStageData.FoundTargetPuzzles.Contains(Puzzle));
    }

    /// <summary>
	/// 检查关卡是否完成
	/// </summary>
	private bool CheckStageComplete()
    {
        for (int i = 0; i < CurStageInfo.Puzzles.Count; i++)
        {
            if (!CurStageData.FoundTargetPuzzles.Contains(CurStageInfo.Puzzles[i]))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// 字符串移动到组合词面板动画
    /// </summary>
    private void LettersToMovePuzzleTileAnim(string Puzzle, List<int[]> gridPositions)
    {
        List<PuzzleTile> gridLetterTiles = crossPuzzleGrid.GetPuzzleGridsAtPos(gridPositions);
        PuzzleTileItem puzzleTile = PuzzleTileBoard.GetPuzzleTile(Puzzle);

        // Sanity check
        if (Puzzle.Length == 0 || Puzzle.Length != gridLetterTiles.Count || Puzzle.Length != puzzleTile.currentPuzzle.Length)
        {
            Debug.LogError("[GridController] AnimateLettersToPuzzleList: The Puzzle length does not match!!");
            return;
        }

        // 如果字母对象池为空，则创建
        if (tileLetterTextPool == null)
        {
            CreateTileLetterTextPool(gridLetterTiles[0]);
        }
        
        //飞入动画
        for (int i = 0; i < gridPositions.Count; i++)
        {
            int leid = i;
            
            PuzzleTile gridLetterTile = gridLetterTiles[i];
            
            Text letterText = tileLetterTextPool.GetObject<Text>();    
            letterText.text = gridLetterTile.Letter.ToString();
            letterText.transform.position = gridLetterTile.TileView.transform.position;
            letterText.transform.localScale = Vector3.one;
            Vector2 toScale = puzzleTile.TextPuzzles[leid].transform.localScale;         
            letterText.transform.SetParent(transform, true);   
            float startDelay =0.6f;
           
            toScale *= puzzleTile.TextPuzzles[leid].fontSize / (float)letterText.fontSize;           

            letterText.transform.DOScaleZ(1f, 0.12f).OnComplete(() =>
            {

                // 修改后的曲线路径动画
                Vector3 startPos = letterText.transform.position;
                Vector3 endPos = puzzleTile.TextPuzzles[leid].transform.position;

                // 创建贝塞尔曲线控制点（在起点和终点之间添加偏移量）
                Vector3 controlPoint = CalculateCurveControlPoint(startPos, endPos);

                // 创建路径点数组（起点 -> 控制点 -> 终点）
                Vector3[] pathPoints = new Vector3[] {
                    controlPoint,
                    endPos
                };

                // 创建路径动画
                letterText.transform.DOPath(
                    pathPoints,          // 路径点数组
                    startDelay         // 动画持续时间
                )
                .SetEase(Ease.OutCubic);  // 设置缓动函数使结尾更平滑

                //letterText.transform.DOMove(puzzleTile.TextPuzzles[leid].transform.position, startDelay);               
            });           

            letterText.transform.DOScale(toScale, 0.5f).OnComplete(() =>
            {
                //显示到组成词面板
                PuzzleTileBoard.ShowPuzzleFound(Puzzle, leid,() => {
                    tileLetterTextPool.ReturnObjectToPool(letterText.GetComponent<PoolObject>()); 
                });
            });
        }
    }

    // 计算曲线控制点的辅助方法
    Vector3 CalculateCurveControlPoint(Vector3 start, Vector3 end)
    {
        // 计算起点和终点的中点
        Vector3 midPoint = (start + end) / 2f;

        // 计算垂直偏移方向（可根据需要调整）
        Vector3 direction = (end - start).normalized;
        Vector3 perpendicular = Vector3.Cross(direction, Vector3.left).normalized;

        // 计算偏移量（基于距离动态调整）
        float distance = Vector3.Distance(start, end);
        float offsetMagnitude = Mathf.Clamp(distance * 0.5f, 1f, 5f);

        // 添加随机偏移使每条路径略有不同
        float randomOffset = UnityEngine.Random.Range(-0.3f, 0.3f);

        // 返回最终控制点位置
        return midPoint + (perpendicular * offsetMagnitude) + (Vector3.left * randomOffset);
    }

    /// <summary>
    /// 创建字母块文本池。
    /// </summary>
    /// <param name="letterTile">Letter tile.</param>
    private void CreateTileLetterTextPool(PuzzleTile letterTile)
    {
        Text letterTileTextTemplate = Instantiate(letterTile.TileView._textDisplay);
        letterTileTextTemplate.name = "letter_tile";
        letterTileTextTemplate.gameObject.SetActive(false);
        letterTileTextTemplate.transform.SetParent(transform);
        
        Transform letterTransform = ObjectPool.CreatePoolContainer(transform, "Text_pool");
        
        tileLetterTextPool = new ObjectPool(letterTileTextTemplate.gameObject,letterTransform);
       
    }
    
    private void OnClickShop()
    {
        SystemManager.Instance.ShowPanel(PanelType.ShopScreen);
    }

    private bool CanUseTool(ToolInfo toolInfo)
    {
        if (toolInfo.cost <= GameDataManager.Instance.UserData.Gold)
        {                
            return true;
        }
        return false;
    }

    /// <summary>
    /// 使用首字提示工具
    /// </summary>
    public void UseTips()
    {
        ToolInfo toolInfo = GameDataManager.Instance.UserData.toolInfo[102];
        
        if (toolInfo == null)
        {
            Debug.LogError("[GameManager] There is no hint with the given hint id: ");
            TipsButton.enabled = true;
            return;
        }

        //bool useCoins =CanUseTool(toolInfo);

        if (toolInfo.count <= 0) 
        {
            GetItemScreen.limitRewordType = LimitRewordType.Tipstool;
            SystemManager.Instance.ShowPanel(PanelType.GetItemScreen);
            TipsButton.enabled = true;
            return;
        }
       
        usetoolCount++;

        string Str = GetRandomTipsPuzzle();
        if (!string.IsNullOrEmpty(Str))
        {
            GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.Tipstool, -1, "关卡内使用");
            InitToolUI();
            
            DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedUseTipWordTool,1);
            AudioManager.Instance.PlaySoundEffect("chongzhidaoju");
            
            CurStageData.AddPuzzleHints(Str);
            CurStageData.AddCharacterHints(Str);
            List<PuzzleTile> puzzleDatas = crossPuzzleGrid.GetPuzzleTileRowCol(Str);
            ShowLetterTips(puzzleDatas[0],TipsButton.transform);
        }  
        else
        {
            MessageSystem.Instance.ShowTip("TipAllWordPrompted");
            
            AnalyticMgr.BugRecord("关卡卡关 "+Application.version,"");
        }   
        
        TipLight.gameObject.SetActive(false);
        AutoTipLight.gameObject.SetActive(false);
    }
    
    // private void UpdateAdsRewardUI(bool isShow)
    // {
    //     if (isShow)
    //     {
    //         usetoolCount++;
    //         GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.AutoComplete, 1,"看广告获取提示灯道具");
    //         
    //         string Str = GetRandomTipsPuzzle();
    //         if (!string.IsNullOrEmpty(Str))
    //         {
    //             GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.AutoComplete, -1, "关卡内使用");
    //             InitToolUI();
    //             DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedUseTipWordTool,1);
    //             AudioManager.Instance.PlaySoundEffect("chongzhidaoju");
    //         
    //             CurStageData.AddPuzzleHints(Str);
    //             CurStageData.AddCharacterHints(Str);
    //             List<PuzzleTile> puzzleDatas = crossPuzzleGrid.GetPuzzleTileRowCol(Str);
    //             ShowLetterTips(puzzleDatas[0],TipsButton.transform);
    //         }  
    //         else
    //         {
    //             MessageSystem.Instance.ShowTip("TipAllWordPrompted");
    //         }   
    //         
    //         AnalyticMgr.VideoAdSuccess("提示灯广告");
    //     }
    //     else
    //     {
    //         MessageSystem.Instance.ShowTip("广告加载失败，请稍后重试。");
    //         AnalyticMgr.VideoAdFail("提示灯广告");
    //     }
    // }
    
    /// <summary>
    /// 显示字母作为提示
    /// </summary>
    public void ShowLetterTips(PuzzleTile puzzleTile, Transform start = null)
    {
        if (puzzleTile == null)
        {
            Debug.Log(puzzleTile.Letter + "无法找到目标词块");
            return;
        }

        if (start != null)
        {
            Transform startTransform = puzzleTile.TileView.gameObject.transform;
            GameObject effect = AdvancedBundleLoader.SharedInstance.LoadGameObject("useritems", "ShowTipTuowei");
            CustomFlyInManager.Instance.FlyIn(start, startTransform, effect, () =>
            {
                puzzleTile.TileView.ShowTipPuzzle();       
            });
        }
        else
        {
            puzzleTile.TileView.ShowTipPuzzle();       
        }
    }

    private async void GamPuzzleBoard()
    {
        await PuzzleMatrixGenerator.Shared.RebuildPuzzleMatrixAsync(() =>
        {
            // 根据关卡数据生产字块矩阵
            crossPuzzleGrid.ResetPuzzles(true);
            UpdateSelectablePuzzles(); 
        });
        //yield return new WaitForSeconds(0.8f);
        TipsButton.enabled = true;
    }

    private void OnClickPuzzleVocabulary()
    {
        StageHexController.Instance.IsEnterVocabulary = true;
        //UIManager.Instance.ShowPanel(PanelName.StagePuzzleScreen);
    }

    /// <summary>
    /// 使用提示工具
    /// </summary>
    public void UseAutoTips()
    {
        ToolInfo toolInfo = GameDataManager.Instance.UserData.toolInfo[104];
        
        if (toolInfo == null)
        {
            Debug.LogError("[GameManager] There is no hint with the given hint id: ");
            return;
        }
       

        if (toolInfo.count <= 0)
        {
            GetItemScreen.limitRewordType = LimitRewordType.AutoComplete;
            SystemManager.Instance.ShowPanel(PanelType.GetItemScreen);
            return;
        }

        usetoolCount++;
        string Str = GetRandomTipsPuzzle();
        if (!string.IsNullOrEmpty(Str))
        {
            CurStageData.AddPuzzleHints(Str);
            List<PuzzleTile> puzzleDatas= crossPuzzleGrid.GetPuzzleTileRowCol(Str);
            StartCoroutine(ShowTipsPuzzle(puzzleDatas));
            // if (useCoins)
            // {
            //     // 关卡内用金币买火箭道具，购买与立即使用都归到“金币购买道具火箭”
            //     GameDataManager.Instance.UserData.UpdateGold(-toolInfo.cost,false,true, ResReason.InLevel,
            //         ResReason.IdxBuyRocket, ResReason.InLevel);
            //     GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.AutoComplete, 1, ResReason.InLevel,
            //         string.Empty, ResReason.IdxBuyRocket, ResReason.InLevel);
            //     GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.AutoComplete, -1, ResReason.InLevel,
            //         string.Empty, ResReason.IdxBuyRocket, ResReason.InLevel);
            //     AudioManager.Instance.PlaySoundEffect("tishidaoju");
            //     DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedUseAutoTool,1);
            // }
            // else
            // {
                GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.AutoComplete,-1,"关卡内使用");
                InitToolUI();
                AudioManager.Instance.PlaySoundEffect("tishidaoju");
                DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedUseAutoTool,1);
            //}
        }
        else
        {
            MessageSystem.Instance.ShowTip("TipAllWordPrompted");
            AnalyticMgr.BugRecord("关卡卡关 "+Application.version,"");
        }    
        
        TipLight.gameObject.SetActive(false);
        AutoTipLight.gameObject.SetActive(false);
    }

    private IEnumerator ShowTipsPuzzle(List<PuzzleTile> puzzleDatas)
    {
        foreach (var item in puzzleDatas)
        {
            item.TileView.ShowTipPuzzle();
            yield return new WaitForSeconds(0.05f);
        }
    }
    
    private IEnumerator ShowNoDoTipsPuzzle(List<PuzzleTile> puzzleDatas)
    {
        foreach (var item in puzzleDatas)
        {
            item.TileView.ShowNoDoTipPuzzle();
            yield return new WaitForSeconds(0.05f);
        }
    }

    /// <summary>
    /// 未操作时显示提示
    /// </summary>
    public void ShowTipPuzzle()
    {
        string Str = GetRandomTipsPuzzle();
        if (!string.IsNullOrEmpty(Str))
        {
            //CurStageData.AddPuzzleHints(Str);
            StageHexController.Instance.tipPuzzle = Str;
            //int index= CurStageData.GetPuzzleHintCount(Str)+1;
            List<PuzzleTile> puzzleDatas= crossPuzzleGrid.GetPuzzleTileRowCol(Str);

            StartCoroutine(ShowNoDoTipsPuzzle(puzzleDatas));
            
        }
    }

    /// <summary>
    /// 从剩余可选词汇中随机选取一个未被完全提示的成语。
    /// </summary>
    /// <returns>未被完全提示的成语，如果没有则返回 null。</returns>
    private string GetRandomTipsPuzzle(bool isguide=false)
    {
        //从存储的提示数据中找到未显示完的成语进行提示(且是可选择成语)
        string str = CurStageData.FindFirstHintedPuzzle(selectablePuzzles);
        if (!string.IsNullOrEmpty(str))
        {
            return str;
        }

        str = GetSelectablePuzzle(isguide);
        return str;
    }

    /// <summary>
    /// 从剩余可选词汇中随机选取一个未被完全提示的成语。
    /// </summary>
    /// <returns>未被完全提示的成语，如果没有则返回 null。</returns>
    private string GetSelectablePuzzle(bool isguide=false)
    {
        // 从关卡组合成语中找到未显示的成语进行提示
        var availablePuzzles = selectablePuzzles.ToList();
        if(CurStageData.PuzzleHints !=null)
            availablePuzzles = availablePuzzles.Where(Puzzle => !CurStageData.PuzzleHints.Contains(Puzzle)).ToList();
        
        if (availablePuzzles.Count > 0)
        {
            // 随机选择并返回
            int randomIndex = isguide?0: new Random().Next(availablePuzzles.Count);
            string str = availablePuzzles[randomIndex];
            return str;
        }
        return null; // 或者抛出异常
    }
    
    // 检测无操作的协程
    private IEnumerator CheckInactivity()
    {
        // 使用WaitForSecondsRealtime避免时间缩放影响
        WaitForSecondsRealtime wait = new WaitForSecondsRealtime(0.5f);
    
        yield return new WaitForSeconds(4.5f);
        
        while (true)
        {
            float elapsed = Time.time - StageHexController.Instance.lastActivityTime;
        
            Debug.Log($"无操作时间:{elapsed} 提示词 {StageHexController.Instance.tipPuzzle}");
            
            // 检查是否超过阈值
            if (elapsed > inactivityThreshold&&GameDataManager.Instance.UserData.GetTutorialProgress()>=2
                                             &&string.IsNullOrEmpty(StageHexController.Instance.tipPuzzle))
            {
                ShowTipPuzzle(); // 直接调用UseTips方法
                // 可选: 触发后暂停检查一段时间，避免频繁调用
                yield return new WaitForSecondsRealtime(2f);
            }
        
            yield return wait;
        }
    }

    public override void Close()
    {
        base.Close();
        if (crossPuzzleGrid.PupatileView != null)
        {
            crossPuzzleGrid.PupatileView.TileTransform.GetComponent<CanvasGroup>().DOFade(0, 0.3f);
            crossPuzzleGrid.PupatileView.gameObject.SetActive(false);
        }
    }


    // ======================= 奖励飞入落点 =======================

    /// <summary>
    /// 把本界面上的「提示灯 / 火箭」按钮登记为奖励飞入落点。
    /// 谁在显示资源数量谁负责登记，奖励面板只管按类型取落点。
    /// </summary>
    private void RegisterAwardFlyTargets()
    {
        var fly = CustomFlyInManager.Instance;
        if (fly == null) return;

        if (TipsButton != null) fly.RegisterAwardTarget(LimitRewordType.Tipstool, TipsButton.transform);
        if (AutoTipsBtn != null) fly.RegisterAwardTarget(LimitRewordType.AutoComplete, AutoTipsBtn.transform);
    }

    private void UnregisterAwardFlyTargets()
    {
        var fly = CustomFlyInManager.Instance;
        if (fly == null) return;

        if (TipsButton != null) fly.UnregisterAwardTarget(LimitRewordType.Tipstool, TipsButton.transform);
        if (AutoTipsBtn != null) fly.UnregisterAwardTarget(LimitRewordType.AutoComplete, AutoTipsBtn.transform);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        firstenter = false;
        //StageOverObj.gameObject.SetActive(false);
        EventDispatcher.instance.OnLetterSelected -= OnLetterSelected;
        EventDispatcher.instance.OnAutoPassLevel -= AutoPassLevel;
        //EventManager.OnChangeLanguageUpdateUI -= InitUI;
        //EventManager.OnComboTriggerButterfly -=UseButterfly;
        EventDispatcher.instance.OnChoicePuzzleSetStatus -= ChoicePuzzleSetStatus;
        EventDispatcher.instance.OnCheckShowTutorial -= CheackShowTotrialEvent;
        EventDispatcher.instance.OnChangeGoldUI -= InitToolUI;

        // ★ 反注册奖励飞入落点，避免界面关掉后奖励还往隐藏按钮上飞
        UnregisterAwardFlyTargets();
        Effect_Butterflys.Clear();
        StageOverObj.gameObject.SetActive(false);
        
        Game.self?.Ads?.HideBanner();
        //StopCoroutine(CheckInactivity());
    }

}



