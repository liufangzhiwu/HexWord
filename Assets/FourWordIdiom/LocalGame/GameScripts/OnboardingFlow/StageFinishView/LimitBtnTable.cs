using System;
using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class LimitBtnTable : MonoBehaviour
{
    
    [Header("UI LimitBtn")]
    public Button _limitTimeEventButton;
    public GameObject LockObj; //挂载锁头物体
    [SerializeField] private Image limitOver;
    [SerializeField] private Image lantern;
    [SerializeField] private Text txtwordprogress;
    [SerializeField] private GameObject LimitClaim;
    [SerializeField] private GameObject Worddouble;
    [SerializeField] private GameObject TimeObj;
    [SerializeField] private Text AddCount;
    [SerializeField] private GameObject Effect;
    [SerializeField] private GameObject lightAnim;


    public void InitUI()
    {
        AddCount.transform.DOLocalMoveY(-10, 0.1f);
        LimitClaim.GetComponentInChildren<Text>().text= MultilingualManager.Instance.GetString("ADPopReceive");
    }
    
     /// <summary>
    /// 检查并显示限时活动
    /// </summary>
    public void CheckAndShowLimitedTimeEvent(Transform parent)
    {
        InitLimtBtnUI();
        
        if (!_limitTimeEventButton.interactable) return;
        
        bool isJustUnlocked = false;
        
        if (GameDataManager.Instance.UserData.levelMode == 2) 
        {
            int playedStage = ChessStageController.Instance.CurrStageData.StageId; // 刚打完的关卡
            int unlockStage = AppGameSettings.UnlockRequirements.TimeLimitMode;    // 解锁要求的关卡
            
            // 如果玩家刚好打完门槛前一关，且底层进度刚好迈入了解锁关卡
            if (playedStage == unlockStage - 1 && GameDataManager.Instance.UserData.CurrentChessStage == unlockStage)
            {
                isJustUnlocked = true;
                Debug.Log($"[限时活动防蹭分] 刚打完第{playedStage}关新鲜解锁限时活动，绝不将本局进度白送给活动！");
            }
        }
        // 如果是被抓包的新鲜解锁玩家，直接 return，只亮图标展示解锁状态，绝不加分！
        if (isJustUnlocked)
        {
            return; 
        }
        
            // 限时活动逻辑
            // 用 SubscribeLimitTimeBtnUI 做去重订阅：本方法每次结算都会调用，
            // 而对象若一直 inactive 则 OnDisable 不触发、旧写法会让同一委托被反复 +=
            SubscribeLimitTimeBtnUI();
            _limitTimeEventButton.gameObject.SetActive(true);
            LimitTimeManager.Instance.UpdateLimitTimeBtnUI();
            
            int wordcount = 0;
            switch ((LevelType)GameDataManager.Instance.UserData.levelMode)
            {
                case LevelType.BlockWord:
                    wordcount=StageHexController.Instance.LimitPuzzlecount;
                    break;
                case LevelType.ChessWord:
                    wordcount=ChessStageController.Instance.GetDoubleRewardedPuzzleCount();
                    break;
                case LevelType.HexWord:
                    wordcount=StageHexController.Instance.LimitPuzzlecount;//立刻清零
                    break;
            }
            
            if (!LimitTimeManager.Instance.IsComplete())
            {
                //txtwordprogress.text = wordcount + "/" + LimitTimeManager.Instance.CurlimitData.num;
                if (wordcount > 0)
                {
                    // ★ 进度累加必须执行：拼字/六边形结算都靠这里把本局词数记进限时活动
                    LimitTimeManager.Instance.UpdateLimitProgress(wordcount);
                    Effect.gameObject.SetActive(false);
                    AddCount.gameObject.SetActive(false);
                    AddCount.text = "+" + wordcount;
                    // ★ 灯笼飞入只是纯视觉动画，必须在对象激活时才能起协程：
                    //   ChessFinishView.prefab 里把整个 LImitTime 覆盖成 m_IsActive=0（拼字结算不展示限时入口），
                    //   而子按钮 LimitTimeBtn 的 activeSelf 仍是 true，调用方按 activeSelf 判断会照旧调进来，
                    //   直接 StartCoroutine 就会报 "Coroutine couldn't be started because the game object 'LImitTime' is inactive"
                    //   并把调用方 PlayRewardSequence 整个中断（下一步按钮/任务/竞速动画全停）。不可见时跳过动画即可。
                    if (isActiveAndEnabled)
                        StartCoroutine(ShowLimitWordAnim(parent));
                }
                LimitTimeManager.Instance.UpdateLimitTimeBtnUI();
            }
            else
            {
                txtwordprogress.gameObject.SetActive(false);
                LimitClaim.gameObject.SetActive(false);
                Worddouble.gameObject.SetActive(false);
                limitOver.gameObject.SetActive(true);
                Effect.gameObject.SetActive(false);
            }
    }
    
    public void InitLimtBtnUI()
    {
        bool isLocked = !LimitTimeManager.Instance.IsOpen();
        // 锁定态在按钮右上角显示锁头（预制体上的 limitlock 节点）
        if (LockObj != null) LockObj.SetActive(isLocked);
        if (isLocked)
        {
            // 强制显示底板和文本
            TimeObj.gameObject.SetActive(true);
            txtwordprogress.gameObject.SetActive(true);
            txtwordprogress.text = $"第{AppGameSettings.UnlockRequirements.TimeLimitMode}关";
            
            Worddouble.gameObject.SetActive(false);
            LimitClaim.gameObject.SetActive(false);
            limitOver.gameObject.SetActive(false);
            
            if (lightAnim != null) lightAnim.gameObject.SetActive(false);
            // 确保底板 Image 是开启的
            Image lockBg = TimeObj.GetComponent<Image>();
            if (lockBg != null) lockBg.enabled = true;
            
            if (txtwordprogress.transform.parent != null)
            {
                Image parentBg = txtwordprogress.transform.parent.GetComponent<Image>();
                if (parentBg != null) parentBg.enabled = true;
            }
            return;
        }
        
        TimeObj.gameObject.SetActive(!LimitTimeManager.Instance.IsClaim());
        if (!LimitTimeManager.Instance.IsComplete())
        {
            if (lightAnim != null) lightAnim.gameObject.SetActive(true);
            
            if (!LimitTimeManager.Instance.IsClaim())
            {
                Worddouble.gameObject.SetActive(LimitTimeManager.Instance.LimitTimeCanShow());
                int wordcount = LimitTimeManager.Instance.GetCurWordCount();
                // CurlimitData 可能为 null（活动未开放 / 已领完最后一段配置），判空后再拼文本
                LimitDataItem curLimitData = LimitTimeManager.Instance.CurlimitData ?? LimitTimeManager.Instance.EnsureCurLimitData();
                txtwordprogress.gameObject.SetActive(true); // 确保文本是开启的
                txtwordprogress.text = curLimitData != null ? (wordcount + "/" + curLimitData.num) : wordcount.ToString();
                if (LimitClaim.activeSelf)
                {
                    LimitClaim.gameObject.SetActive(false);
                    LimitClaim.GetComponent<CanvasGroup>().alpha = 0;
                }
            }
            else
            {
                LimitClaim.gameObject.SetActive(true);
                Worddouble.gameObject.SetActive(false);
                LimitClaim.GetComponent<CanvasGroup>().DOFade(1,0.2f);
            }
            limitOver.gameObject.SetActive(false);
        }
        else
        {
            txtwordprogress.gameObject.SetActive(false);
            LimitClaim.gameObject.SetActive(false);
            Worddouble.gameObject.SetActive(false);
            limitOver.gameObject.SetActive(true);
        }
        Image bg = TimeObj.GetComponent<Image>();
        if (bg != null) 
        {
            bg.enabled = (txtwordprogress.gameObject.activeSelf && !string.IsNullOrEmpty(txtwordprogress.text)) 
                         || limitOver.gameObject.activeSelf;
        }
    }
    
    // ======================= 灯笼加词动效的「播放中」窗口 =======================
    // ★ 为什么需要：结算页（ChessFinishView.PlayRewardSequence）在 CheckAndShowLimitedTimeEvent
    //   之后只等 LimitPanelGap(0.2s) 就拉起插屏，而灯笼动效整段约 2.0s。
    //   插屏一盖上来，结算页被全屏遮住 + 焦点切换，DOTween 直接停住 → 玩家看到的就是「灯笼动效卡住」，
    //   插屏关掉后才继续。这里对外暴露一个"动效是否还在播"的窗口，让插屏等它播完再出。

    /// <summary>协程起手到灯笼实例化之间的固定等待（与 ShowLimitWordAnim 里的 WordAnimLeadIn 保持一致）</summary>
    private const float WordAnimLeadIn = 0.1f;

    /// <summary>淡入 0.2 + 飘字 1.0 + 变色 0.5 + 淡出 0.2 = 1.9s，留 0.1s 余量（含前置 0.1s 共约 2.0s）</summary>
    private const float WordAnimDuration = 2.0f;

    /// <summary>realtime 硬上限：timeScale 被意外置 0 时也能放行，避免插屏被永久拖住</summary>
    private const float WordAnimHardLimit = 10f;

    private bool _wordAnimPlaying;
    private float _wordAnimStartTime;    // 动效起播时刻（Time.time），供其它动效对齐出现时机
    private float _wordAnimEndTime;      // 以 Time.time 计（与 DOTween 默认时间源一致）
    private float _wordAnimHardDeadline; // 以 Time.realtimeSinceStartup 计

    /// <summary>
    /// 灯笼加词动效是否仍在播放。结算页插屏据此决定是否延后。
    /// ★ 自己带超时自愈：动效对象被隐藏时 DOTween 会暂停、回调永远不来，
    ///   只靠「播完回调置 false」会把插屏永久卡住，所以这里按时间窗判定。
    /// </summary>
    public bool IsWordAnimPlaying
    {
        get
        {
            if (!_wordAnimPlaying) return false;

            if (Time.time >= _wordAnimEndTime || Time.realtimeSinceStartup >= _wordAnimHardDeadline)
                _wordAnimPlaying = false;

            return _wordAnimPlaying;
        }
    }

    /// <summary>等灯笼加词动效播完（含前置共约 2.0s，异常时由自身超时放行）</summary>
    public IEnumerator WaitForWordAnimDone()
    {
        if (!IsWordAnimPlaying) yield break;

        while (IsWordAnimPlaying)
            yield return null;
    }

    /// <summary>
    /// 返回「从现在到灯笼动效显示进度条的那一刻」还需等待的秒数。
    /// 进度条是在动效起播后 <see cref="WordAnimLeadIn"/> + 淡入 0.2s 时由 InitLimtBtnUI() 刷新的，
    /// 其它动效（每日任务叶子飞入）用这个值把出现时机对齐到同一刻。
    /// 动效没在播、或该时刻已经过去 → 返回 -1，调用方沿用默认节奏。
    /// </summary>
    public float GetDelayToProgressShow()
    {
        if (!IsWordAnimPlaying) return -1f;

        float target = _wordAnimStartTime + WordAnimLeadIn + 0.2f;
        float wait = target - Time.time;
        return wait > 0.05f ? wait : -1f;
    }

    private void MarkWordAnimPlaying()
    {
        _wordAnimPlaying = true;
        _wordAnimStartTime = Time.time;
        _wordAnimEndTime = Time.time + WordAnimLeadIn + WordAnimDuration;
        _wordAnimHardDeadline = Time.realtimeSinceStartup + WordAnimHardLimit;
    }

     /// <summary>
    /// 播放连词更新动画
    /// </summary>
    IEnumerator ShowLimitWordAnim(Transform parent)
    { 
        MarkWordAnimPlaying();

        yield return new WaitForSeconds(WordAnimLeadIn);
        GameObject dengObj = Instantiate(lantern.gameObject,parent);
        AddCount.transform.SetParent(parent);
        AddCount.transform.localPosition=new Vector3(0f,0f,0f); 
        Effect.transform.SetParent(parent);
        Effect.transform.localPosition=new Vector3(0f,0f,0f); 
        
        dengObj.transform.localScale=new Vector3(1.2f,1.2f,1.2f);
        dengObj.transform.SetAsLastSibling();
        // ★ 直接落在目标图标正中（原来的 (165,165) 是「从图标右上方外面飞进来」的起点，
        //   不飞了还留在那个偏移上，看起来就是「凭空在图标外面冒出来」）。
        dengObj.transform.localPosition=new Vector3(0f,0f,0f);
        CanvasGroup canvas = dengObj.GetComponent<CanvasGroup>();
        if (canvas == null)
        {
            canvas = dengObj.AddComponent<CanvasGroup>();
        }
        canvas.alpha = 0f;

        // ★ 已按要求移除「沿贝塞尔曲线飞向灯笼图标 + 灯泡放大/缩回」这一段：
        //   灯笼直接在图标位置淡入 0.2s，不再飞行、不再缩放目标图标；
        //   淡入后原地淡出并销毁，避免切页/插屏时残留一个悬在半空的灯笼。
        //   原来挂在飞行 OnComplete 上的「激活特效/飘字、InitLimtBtnUI」也一并挪到这里，
        //   否则移除飞行后飘字和特效永远不会触发。
        canvas.DOFade(1, 0.2f).OnComplete(() =>
        {
            Effect.gameObject.SetActive(true);
            AddCount.color = Color.clear;
            AddCount.gameObject.SetActive(true);
            InitLimtBtnUI();
            canvas.DOFade(0, 0.2f).OnComplete(() => Destroy(dengObj));

            AudioManager.Instance.PlaySoundEffect("levelOverLimitwordAward");

            AddCount.DOColor(Color.white, 0.2f);
            // 「+N」飘字上移：1.3s → 1s
            AddCount.transform.DOLocalMoveY(130, 1f).OnComplete(() =>
            {
                // 变色 0.5s + 淡出 0.2s（合计 0.7s，保持原节奏）
                AddCount.DOColor(Color.white, 0.5f).OnComplete(() =>
                {
                    // 动效真正收尾（飘字淡出）：立刻放出"可插屏"信号，不必等时间窗走完
                    AddCount.DOColor(Color.clear, 0.2f).OnComplete(() => _wordAnimPlaying = false);
                });
            });
        });
    }

    /// <summary>是否已订阅 LimitTimeManager.OnLimitTimeBtnUI，防止重复 += 累积</summary>
    private bool _limitTimeBtnUISubscribed;

    private void OnEnable()
    {
        SubscribeLimitTimeBtnUI();
    }

    private void OnDisable()
    {
        UnsubscribeLimitTimeBtnUI();
    }

    /// <summary>
    /// 对象真正被销毁时兜底退订：
    /// 若本节点从创建起就是 inactive（如 ChessFinishView 把 LImitTime 覆盖为关闭），
    /// OnEnable/OnDisable 都不会触发，只有 OnDestroy 能保证解绑，避免事件持有已销毁对象。
    /// </summary>
    private void OnDestroy()
    {
        UnsubscribeLimitTimeBtnUI();
    }

    /// <summary>订阅限时活动按钮刷新事件（幂等，可重复调用）</summary>
    private void SubscribeLimitTimeBtnUI()
    {
        if (_limitTimeBtnUISubscribed) return;
        if (LimitTimeManager.Instance == null) return; // 管理器尚未就绪时放弃，后续调用会再试
        LimitTimeManager.Instance.OnLimitTimeBtnUI += InitLimtBtnUI;
        _limitTimeBtnUISubscribed = true;
    }

    /// <summary>退订限时活动按钮刷新事件（幂等）</summary>
    private void UnsubscribeLimitTimeBtnUI()
    {
        if (!_limitTimeBtnUISubscribed) return;
        if (LimitTimeManager.Instance != null)
            LimitTimeManager.Instance.OnLimitTimeBtnUI -= InitLimtBtnUI;
        _limitTimeBtnUISubscribed = false;
    }
}
