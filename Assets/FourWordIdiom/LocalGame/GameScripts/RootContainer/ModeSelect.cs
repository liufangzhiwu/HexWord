using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class ModeSelect : UIWindow, IBackGestureClosePanel
{
    [Header("弹出窗组件")] 
    [SerializeField] private RectTransform popupPanel;
    [SerializeField] private Button backBtn;
    [SerializeField] private Button wordBtn;
    [SerializeField] private Button chessBtn;
    [SerializeField] private Button hexaBtn;
    [SerializeField] private Text titleText;
    //[SerializeField] private RectTransform content;

    private float slideDuration = 0.3f;
    private AnimationCurve sliderCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    private bool _isClosing;
    private Coroutine _slideRoutine;
    private Vector2 hiddenPosition;
    private Vector2 shownPosition;
    // Start is called before the first frame update
    void Start()
    {
        titleText.text = MultilingualManager.Instance.GetString("EntranceUITitle");
    }

    protected override void InitializeUIComponents()
    {
        base.InitializeUIComponents();
        hiddenPosition = new Vector2(0, -2254f);
        shownPosition =  new Vector2(0f, -850f);
        
        // 设置初始状态
        popupPanel.anchoredPosition = hiddenPosition;
        backBtn.gameObject.SetActive(false);
        
        //绑定背景点击事件
        backBtn.AddClickAction(ClosePopup);
        
        wordBtn.AddClickAction(()=> SelectMode((int)LevelType.BlockWord),"",false);
        chessBtn.AddClickAction(()=> SelectMode((int)LevelType.ChessWord),"",false);
        hexaBtn.AddClickAction(()=> SelectMode((int)LevelType.HexWord),"",false);

        InitDefaulLevelType();
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        _isClosing = false;
        _slideRoutine = null;
        InitUI();
        OpenPopup();
    }

    private void InitDefaulLevelType()
    {
        int levelMode = NormalizeMode(GameDataManager.Instance.UserData.levelMode);

        // 当前模式排到最前面
        Button currentBtn = GetModeButton(levelMode);
        if (currentBtn != null) currentBtn.transform.SetAsFirstSibling();

        ApplySelectionState(levelMode);
    }

    /// <summary>
    /// 把存档里的模式号收敛到当前 UI 真正存在的三种模式，非法值按拼字处理（与原默认值一致）。
    /// </summary>
    private int NormalizeMode(int mode)
    {
        if (mode == (int)LevelType.BlockWord
            || mode == (int)LevelType.ChessWord
            || mode == (int)LevelType.HexWord)
        {
            return mode;
        }

        return (int)LevelType.ChessWord;
    }

    /// <summary>
    /// 模式 → 入口卡片。成语消（BlockWord）卡片在当前预制体里是关闭的，
    /// 这种情况下回落到层层消，与点击该卡片的实际行为保持一致。
    /// </summary>
    private Button GetModeButton(int mode)
    {
        switch ((LevelType)mode)
        {
            case LevelType.ChessWord:
                return chessBtn;
            case LevelType.BlockWord:
                return (wordBtn != null && wordBtn.gameObject.activeSelf) ? wordBtn : hexaBtn;
            case LevelType.HexWord:
                return hexaBtn;
            default:
                return null;
        }
    }

    /// <summary>
    /// 卡片里的勾选节点叫 Select，但三张卡的下标并不统一（成语消是第 2 个子节点，另两张是第 4 个），
    /// 所以按名字取，取不到再退回原下标 3。
    /// </summary>
    private static Transform GetSelectNode(Button btn)
    {
        if (btn == null) return null;

        Transform select = btn.transform.Find("Select");
        if (select == null && btn.transform.childCount > 3)
        {
            select = btn.transform.GetChild(3);
        }

        return select;
    }

    /// <summary>
    /// 按模式刷新三个勾选框：只让当前模式那张卡显示勾选。
    /// 重启游戏时预制体默认勾在拼字卡上，必须由存档的 levelMode 覆盖。
    /// </summary>
    private void ApplySelectionState(int mode)
    {
        Button currentBtn = GetModeButton(mode);
        if (currentBtn == null) return;

        Button[] allBtns = { wordBtn, chessBtn, hexaBtn };
        foreach (Button btn in allBtns)
        {
            Transform select = GetSelectNode(btn);
            if (select == null) continue;
            select.gameObject.SetActive(btn == currentBtn);
        }

        Debug.Log($"[SelectMode] 选择框同步：levelMode={mode}({(LevelType)mode})，卡片={currentBtn.name}");
    }

    private void InitUI()
    {
        InitLevelType(LevelType.BlockWord);
        InitLevelType(LevelType.ChessWord);
        InitLevelType(LevelType.HexWord);

        // 每次打开都按当前存档重新勾选，避免别的入口改了 levelMode 后勾选还是旧的
        ApplySelectionState(NormalizeMode(GameDataManager.Instance.UserData.levelMode));

        GameCoreManager.Instance.ToggleBackgroundBlur(true);
    }

    private void InitLevelType(LevelType levelType)
    {
        Button LevelBtn = null;
        int stage = 0;
        LevelModes levelMode = LevelModes.Normal;
        
        switch (levelType)
        {
            case LevelType.BlockWord:
            case LevelType.HexWord:
                LevelBtn = hexaBtn;
                stage = GameDataManager.Instance.UserData.CurrentHexStage;
                levelMode = ChessStageController.Instance.GetLevelDifficultyMode(stage);
                break;
            case LevelType.ChessWord:
                LevelBtn = chessBtn;
                stage = GameDataManager.Instance.UserData.CurrentChessStage;
                levelMode = ChessStageController.Instance.GetLevelDifficultyMode(stage);
                break;
        }
      
       
        Transform modeName = LevelBtn.transform.GetChild(1);
        Transform stageText = LevelBtn.transform.GetChild(2);
        
        string levelName = MultilingualManager.Instance.GetString("EntranceUIName0"+(int)levelType);
        
        // 填文字
        modeName.GetComponent<Text>().text = levelName;
        if (levelType != LevelType.HexWord)
        {
            stageText.GetComponent<Text>().text =
                $"{MultilingualManager.Instance.GetString("Level")} {stage}";
            
            SetDiffMode(levelMode, stageText.GetChild(0));

        }
    }
    
    private void SetDiffMode(LevelModes levelMode, Transform diffObj )
    {
        Image dmg = diffObj.GetComponent<Image>();
        Text diffText = diffObj.GetComponentInChildren<Text>(true);
        switch (levelMode)
        {
            case LevelModes.Normal:
                dmg.gameObject.SetActive(false);
                break;
            case LevelModes.Hard:
                dmg.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("Difficulty1","UI_MainBase");
                diffText.text = "潜心破局";
                dmg.gameObject.SetActive(true);
                break;
            case LevelModes.ExtraHard:
                dmg.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("Difficulty2","UI_MainBase");
                diffText.text = "极限巅峰";
                dmg.gameObject.SetActive(true);
                break;
        }
    }

    /// <summary>
    /// 侧滑 = 点击「当前模式」那个模式按钮（wordBtn / chessBtn / hexaBtn 的事件完全一致）：
    /// 记录 levelMode → 打勾 → 关闭弹窗回到主页。
    /// </summary>
    public void CloseFromBackGesture()
    {
        // 关闭动画期间再侧滑直接忽略，避免重复走「选模式 + 存盘 + 回主页」
        if (_isClosing) return;

        int mode = GameDataManager.Instance.UserData.levelMode;
        if (mode != (int)LevelType.BlockWord
            && mode != (int)LevelType.ChessWord
            && mode != (int)LevelType.HexWord)
        {
            mode = (int)LevelType.BlockWord;
        }

        Debug.Log($"[BackGesture] 侧滑 = 点击当前模式关卡按钮：{(LevelType)mode}");
        SelectMode(mode);
    }

    private void SelectMode(int mode)
    {
        mode = NormalizeMode(mode);

        // Debug.Log("当前选择的模式" + (mode+1));
        GameDataManager.Instance.UserData.levelMode = mode;

        // 只显示当前模式的勾选，另外两个关掉（勾选节点下标不统一，统一走 Select 名字查找）
        ApplySelectionState(mode);

        GameDataManager.Instance.UserData.SaveData();

        ClosePopup();
    }

    private void OpenPopup()
    {
        backBtn.gameObject.SetActive(true);
        StartSlide(true);
    }

    private void ClosePopup()
    {
        // 侧滑可能连击（或点在关闭动画期间），重复执行会把返回主页那套流程跑两遍
        if (_isClosing) return;
        _isClosing = true;
        StartSlide(false);
    }

    /// <summary>同一时刻只跑一条滑动协程，避免「打开动画未播完就关闭」时两条协程互相拉扯。</summary>
    private void StartSlide(bool isOpen)
    {
        if (_slideRoutine != null)
        {
            StopCoroutine(_slideRoutine);
            _slideRoutine = null;
        }
        _slideRoutine = StartCoroutine(SlidePopup(isOpen));
    }

    private IEnumerator SlidePopup(bool isOpen)
    {
        yield return new WaitForSeconds(0.2f);
        
        Vector2 startPos = popupPanel.anchoredPosition;
        Vector2 targetPos = isOpen ? shownPosition : hiddenPosition;

        float elapsedTime = 0f;

        while (elapsedTime < slideDuration)
        {
            elapsedTime += Time.deltaTime;
            float t = elapsedTime / slideDuration;
            float curveValue = sliderCurve.Evaluate(t);

            popupPanel.anchoredPosition = Vector2.Lerp(startPos, targetPos, curveValue);
            yield return null;
        }

        popupPanel.anchoredPosition = targetPos;

        if (!isOpen)
        {
            SystemManager.Instance.ShowPanel(PanelType.HeaderSection);
            PrimaryInterface uiWindow = (PrimaryInterface)SystemManager.Instance.ShowPanel(PanelType.PrimaryInterface);
            uiWindow.PlayNameAnimationBool("IsCollapse", false);
            // uiWindow.PlayNameAnimationBool("");
            uiWindow.InitUI();
            SystemManager.Instance.HidePanel(PanelType.SelectMode);
        }
    }
    
    protected override void OnDisable()
    {
        GameCoreManager.Instance.ToggleBackgroundBlur(false);
        base.OnDisable();
    }
}
