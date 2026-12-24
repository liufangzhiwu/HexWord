using System;
using System.Collections;
using DG.Tweening;
using Middleware;
using UnityEngine;
using UnityEngine.UI;

public class TaskTable : MonoBehaviour
{
    public Button TaskBtn;
    public GameObject LockObj; //挂载锁头物体
    [SerializeField] private Image TaskOver;
    public GameObject taskEffect;
    public Text taskTime;
    [SerializeField] private Image taskyezi;
    [SerializeField] private GameObject TaskClaim;

    private void Start()
    {
        InitButton();
    }
    
    private void InitButton()
    {
        TaskBtn.AddClickAction(OnTaskClick);
    }

    private void OnDisable()
    {
        // 面板关闭 / 动效被打断时复位：避免延迟标记残留，下次打开入口红点一直被憋住不亮
        _delayClaimRedDot = false;
        _taskAnimPlaying = false;
        // 兜底：结算页提前关闭 / 叶子动效被打断时，不能让旧状态冻结残留到下次进入
        _holdPreviousTaskState = false;
    }
    
    private void OnTaskClick()
    {
        SystemManager.Instance.ShowPanel(PanelType.DailyTasksScreen);
        
        AchievementManager.Instance.DisableFinishAchieveTable();
    }
    
    /// <summary>
    /// 叶子飞入动效的播放窗口（结算页插屏据此延后，避免插屏把叶子动效盖住）
    /// </summary>
    private bool _taskAnimPlaying;
    private float _taskAnimHardDeadline;
    private float _taskAnimEndTime;
    private const float TaskAnimHardLimit = 10f;

    /// <summary>
    /// 本次叶子动效的起播等待（秒）。-1 = 用默认 1s；
    /// ≥0 = 由结算页传入，用来对齐到「灯笼动效显示进度条」的那一刻。
    /// </summary>
    private float _pendingAlignDelay = -1f;

    /// <summary>
    /// 红点（可领取）延迟显示开关：结算页任务完成时会先播叶子飞入动效，
    /// 动效播放期间憋住 TaskClaim，等整段动效播完再按真实状态刷新，避免「叶子还没落到入口，红点先亮」。
    /// </summary>
    private bool _delayClaimRedDot;

    /// <summary>
    /// 拼字结算页：每日任务按钮状态（可领取红点 / 全部完成）先钉在「本局更新前」的旧状态，
    /// 等叶子飞入动效播完后再解冻、刷新为现在的状态。
    /// 仅当结算页显式调用 <see cref="CapturePreviousTaskState"/> 时生效，其它入口不受影响。
    /// </summary>
    private bool _holdPreviousTaskState;
    private bool _previousTaskClaim;
    private bool _previousTaskAllComplete;

    /// <summary>叶子飞入动效是否仍在播放</summary>
    public bool IsTaskAnimPlaying
    {
        get
        {
            if (!_taskAnimPlaying) return false;
            if (Time.time >= _taskAnimEndTime || Time.realtimeSinceStartup >= _taskAnimHardDeadline)
                _taskAnimPlaying = false;
            return _taskAnimPlaying;
        }
    }

    /// <summary>等叶子飞入动效播完（带超时自愈，动效被打断时不会把插屏永久拖住）</summary>
    public IEnumerator WaitForTaskAnimDone()
    {
        if (!IsTaskAnimPlaying) yield break;
        while (IsTaskAnimPlaying)
            yield return null;
    }

    private void MarkTaskAnimPlaying(float startDelay)
    {
        _taskAnimPlaying = true;
        _taskAnimEndTime = Time.time + startDelay + 1.4f; // 本体最长约 1.2s（淡入0.3+飞行0.5/缩放0.3+缩回0.2）
        _taskAnimHardDeadline = Time.realtimeSinceStartup + TaskAnimHardLimit;
    }

    public void CheckTasksScreen()
    {
        CheckTasksScreen(-1f);
    }

    /// <summary>
    /// </summary>
    /// <param name="alignToLanternDelay">
    /// ≥0：叶子动效先等这么多秒再起手，用于和灯笼动效「显示进度条」同步出现；
    /// -1：沿用默认 1s 节奏（原来行为）。
    /// </param>
    public void CheckTasksScreen(float alignToLanternDelay)
    {
        _pendingAlignDelay = alignToLanternDelay;

        if (!DailyTaskManager.Instance.IsOpen()) return;
        
            DailyTaskManager.Instance.OnDailyTaskBtnUI += InitTaskBtnUI;                
            TaskBtn.gameObject.SetActive(true);
            // ==============================
            // 👉 新增：每日任务的精准防蹭分逻辑 (与限时、捕鱼保持绝对一致)
            // ==============================
            bool isJustUnlocked = false;
        
            // 针对拼字模式 (levelMode == 2) 进行防蹭分
            if (GameDataManager.Instance.UserData.levelMode == 2) 
            {
                int playedStage = ChessStageController.Instance.CurrStageData.StageId; // 刚打完的关卡
                int unlockStage = AppGameSettings.UnlockRequirements.DailyMissions;    // 每日任务解锁关卡
            
                // 判定逻辑：只有当玩家刚好打完门槛前一关，且底层进度刚好迈入了解锁关卡，才是“刚解锁的新手”
                if (playedStage == unlockStage - 1 && GameDataManager.Instance.UserData.CurrentChessStage == unlockStage)
                {
                    isJustUnlocked = true;
                    Debug.Log($"[每日任务防蹭分] 刚打完第{playedStage}关新鲜解锁每日任务，绝不将本局进度带入！");
                }
            }
        
            // 如果是被抓包的新鲜解锁玩家，只刷新UI，直接 return 绝不加分！
            if (isJustUnlocked)
            {
                ReleaseHeldTaskState(); // 无叶子动效可播，立即解冻并刷新为现在的状态
                return;
            }

            // ★ 任务进度更新（UpdateTaskProgress）内部一完成就会同步发 OnDailyTaskBtnUI → InitTaskBtnUI，
            //   若不憋住，红点会在叶子飞入动效起播前（甚至显示延迟期间）就亮。先统一延后，
            //   等 ShowTaskWordAnim 整段播完再放开并刷新；没有动效可播时在下面立刻按真实状态刷新。
            _delayClaimRedDot = true;
            InitTaskBtnUI(); // 立刻先把旧的红点收掉，避免在动效起播前/延迟期间露出
            if (GameDataManager.Instance.UserData.levelMode == 1)
            {
                DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedFindWord,StageHexController.Instance.LimitPuzzlecount);

            }else if (GameDataManager.Instance.UserData.levelMode == 2)
            {
                int puzzlecount = ChessStageController.Instance.LimitPuzzleCount;
                Debug.Log("找出的词语数量: "+puzzlecount );
                DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedFindWord,puzzlecount);
            }
            if (GameDataManager.Instance.UserData.levelMode == 3)
            {
                DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedFindWord,StageHexController.Instance.LimitPuzzlecount);
            }
            
            if(DailyTaskManager.Instance.UpdatetaskItem.Count > 0)
                StartCoroutine(ShowTaskWordAnim());
            else
            {
                // 没有叶子动效要播：立即解冻并刷新为现在的状态
                ReleaseHeldTaskState();
            }
    }
    
    /// <summary>
    /// 播放任务进度更新动画
    /// </summary>
    IEnumerator ShowTaskWordAnim()
    { 
        // ★ 起播时机：结算页会传「距灯笼进度条显示还有多少秒」，让叶子飞入与灯笼进度条同一刻出现；
        //   没传就沿用原来的固定 1s。
        float startDelay = _pendingAlignDelay >= 0f ? _pendingAlignDelay : 1f;
        _pendingAlignDelay = -1f;

        MarkTaskAnimPlaying(startDelay);

        yield return new WaitForSeconds(startDelay);
        GameObject taskye = Instantiate(taskyezi.gameObject,taskyezi.transform);
        taskye.transform.localScale=new Vector3(0.8f,0.8f,0.8f);
        taskye.transform.SetAsLastSibling();
        taskye.transform.localPosition=new Vector3(165f,165f,0f);
        CanvasGroup canvas = taskye.GetComponent<CanvasGroup>();
        if (canvas == null)
        {
            canvas = taskye.AddComponent<CanvasGroup>();
        }
        canvas.alpha = 0f;
        var midPos = (taskyezi.transform.localPosition + taskye.transform.localPosition) / 2;
        var BezierMidPos = (midPos + taskye.transform.localPosition) / 2 + Vector3.left * 50;
        Vector3[] MovePoints = CustomFlyInManager.Instance.CreatTwoBezierCurve(taskye.transform.localPosition,taskyezi.transform.localPosition,BezierMidPos).ToArray();
        
        canvas.DOFade(1, 0.3f).OnComplete(() =>
        {
            taskye.transform.DOLocalPath(MovePoints, 0.5f).OnComplete(() =>
            {
                taskEffect.gameObject.SetActive(true);
                Destroy(taskye);
                InitTaskBtnUI();   
            });
            
            canvas.DOFade(1, 0.4f).OnComplete(() =>
            {
                AudioManager.Instance.PlaySoundEffect("levelOverLimitwordAward");
                taskyezi.transform.DOScale(new Vector3(1.2f,1.15f,1.15f), 0.3f).OnComplete(() =>
                {
                    taskEffect.gameObject.SetActive(false);
                    taskyezi.transform.DOScale(Vector3.one, 0.2f).OnComplete(() =>
                    {
                        _taskAnimPlaying = false;
                        // ★ 整段叶子动效播完 → 立即解冻并刷成现在的状态（红点与动效收尾同步亮起）
                        _delayClaimRedDot = false;
                        InitTaskBtnUI();
                        ReleaseHeldTaskState();
                    });
                });
            });
        });
    }
    
    /// <summary>
    /// 结算页「每日任务」入口三态（与主页 PrimaryInterface.CheckTasksBtnUI 同一口径）：
    ///   1) 进度（六边形 / 拼字取大）未到展示关卡 → 整个按钮隐藏；
    ///   2) 到了展示关卡但还没解锁 → 显示带锁态（锁头 + 「第31关」，图标半透明、不可点）；
    ///   3) 已解锁 → 正常显示。
    /// ★ bug101：以前 StageFinishView 用 UnlockButton 按「解锁关卡」直接显隐，
    ///   进度卡在「展示关卡～解锁关卡」之间时，结束页完全没有任务按钮，回主页却有，故统一到这里。
    /// </summary>
    /// <param name="showLevel">展示关卡（AppGameSettings.ShowRequirements.DailyMissionsShow）</param>
    public void RefreshEntryState(int showLevel)
    {
        if (TaskBtn == null || GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return;

        int progress = Mathf.Max(GameDataManager.Instance.UserData.CurrentHexStage,
                                 GameDataManager.Instance.UserData.CurrentChessStage);
        bool isOpen = DailyTaskManager.Instance.IsOpen();

        // 1. 显隐：未到展示关卡直接隐藏
        bool isShow = progress > showLevel || isOpen;
        TaskBtn.gameObject.SetActive(isShow);
        if (!isShow) return;

        // 2. 锁定态：锁头 + 半透明图标 + 不可点
        bool isLocked = !isOpen;
        TaskBtn.interactable = !isLocked;
        if (LockObj != null) LockObj.SetActive(isLocked);

        if (TaskBtn.transform.childCount > 0)
        {
            Image icon = TaskBtn.transform.GetChild(0).GetComponent<Image>();
            if (icon != null)
            {
                Color c = icon.color;
                c.a = isLocked ? 0.5f : 1f;
                icon.color = c;
            }
        }

        // 3. 文案与领取态：未解锁分支会写「第31关」并铺底板
        InitTaskBtnUI();

        // 解锁瞬间报一声（与 ChessFinishView.UnlockButton 的表现一致）
        if (!isLocked && progress == AppGameSettings.UnlockRequirements.DailyMissions)
            AudioManager.Instance.PlaySoundEffect("BtnUnlock");
    }

    /// <summary>
    /// 抓取「本局进度更新前」的每日任务按钮状态并冻结显示
    /// （拼字结算页在 CheckTasksScreen → UpdateTaskProgress 之前调用）。
    /// 冻结期间 InitTaskBtnUI 一律显示旧状态，直到 <see cref="ReleaseHeldTaskState"/>。
    /// </summary>
    public void CapturePreviousTaskState()
    {
        _holdPreviousTaskState = false;
        if (DailyTaskManager.Instance == null || !DailyTaskManager.Instance.IsOpen())
            return;

        _previousTaskAllComplete = DailyTaskManager.Instance.IsAllComplete();
        _previousTaskClaim = DailyTaskManager.Instance.IsClaim();
        _holdPreviousTaskState = true;
        InitTaskBtnUI(); // 立刻按旧状态渲染，防止后续 UpdateTaskProgress 触发的 UI 刷新抢先亮红点
    }

    /// <summary>解除旧状态冻结，并立即刷新为现在的状态</summary>
    public void ReleaseHeldTaskState()
    {
        if (!_holdPreviousTaskState) return;
        _holdPreviousTaskState = false;
        _delayClaimRedDot = false;
        InitTaskBtnUI();
    }

    private void InitTaskBtnUI()
    {
        if (!DailyTaskManager.Instance.IsOpen())
        {
            taskTime.gameObject.SetActive(true);
            taskTime.text = $"第{AppGameSettings.UnlockRequirements.DailyMissions}关";
            
            if (taskTime.transform.parent != null)
            {
                Image bg = taskTime.transform.parent.GetComponent<Image>();
                if (bg != null) bg.enabled = true;
            }
            
            TaskClaim.gameObject.SetActive(false);
            TaskOver.gameObject.SetActive(false);
            return;
        }
        
        // 冻结期间钉在「本局更新前」的状态，叶子飞入动效播完后再刷成现在的状态
        bool isAllComplete = _holdPreviousTaskState
            ? _previousTaskAllComplete
            : DailyTaskManager.Instance.IsAllComplete();
        bool isClaim = _holdPreviousTaskState
            ? _previousTaskClaim
            : (DailyTaskManager.Instance.IsClaim() && !_delayClaimRedDot);

        if (!isAllComplete)
        {
            if (!isClaim)
            {
                if (TaskClaim.activeSelf)
                {
                    TaskClaim.gameObject.SetActive(false);
                    TaskClaim.GetComponent<CanvasGroup>().alpha = 0;
                }
            }
            else
            {
                TaskClaim.gameObject.SetActive(true);
                TaskClaim.GetComponent<CanvasGroup>().DOFade(1,0.2f);
            }
            TaskOver.gameObject.SetActive(false);
        }
        else
        {
            TaskClaim.gameObject.SetActive(false);
            TaskOver.gameObject.SetActive(true);
        }
    }
    
    
    public void UpdateTimeDisplay(string time)
    {
        if (!string.IsNullOrEmpty(time))
        {
            taskTime.text = time; // 更新文本
        }
    }

}
