using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class ZenRankStartScreen : UIWindow, IBackGestureClosePanel
{
    [Header("UI 面板 (阶段1)")]
    [SerializeField] private GameObject stage1Panel;
    [SerializeField] private Button startGameButton;
    [SerializeField] private Text stage1TitleText;
    [SerializeField] private Text stage1TimeText;
    [SerializeField] private Text stage1DescText;
    [SerializeField] private Button closeButton;
    
    [Header("UI 面板 (阶段2 - 雷达匹配)")]
    [SerializeField] private GameObject stage2Panel;
    [SerializeField] private Image stage2MyAvatar;
    [SerializeField] private Image stage2MyFrame;
    [SerializeField] private Text stage2TipText;
    [SerializeField] private Text stage2ProgressText;
    [SerializeField] private Slider progressBar;          // 进度条
    
    [Header("匹配规则设置")]
    [SerializeField] private int targetPlayerCount = 30;     // 莲心榜逻辑上需要匹配的总人数
    [SerializeField] private int fishTargetPlayerCount = 5;  // 竞速假匹配人数（你 + 4 个对手，更贴近一局的 5 人规模）
    [SerializeField] private int maxVisualAvatars = 4;       // 视觉上雷达图最多同时显示的头像数量 (防止拥挤)
    
    [Header("雷达图设置")]
    [SerializeField] private RectTransform radarCenter;   // 雷达中心容器（挂载头像的父节点）
    [SerializeField] private float maxRadarRadius = 420f; // 头像出现的最大半径
    [SerializeField] private float minRadarRadius = 160f;  // 头像出现的最小半径（避免挡住中间的“你”）
    [SerializeField] private RectTransform radarCircle;    // 雷达中心的园从小变大到420
    [SerializeField] private RectTransform radarLine; // 雷达扫描的线
    [SerializeField] private float radarRotateDuration = 2.5f; //  转一圈需要几秒（越小转得越快）
    [SerializeField] private float fishMatchSpeedScale = 0.5f; // 竞速雷达「转速」倍率（越小越快，0.5≈1.25s/圈）；仅作用于竞速，不改莲心榜 30 人匹配
    // ★ 竞速假匹配「总时长」独立参数（秒）：目标约 1.8s（0.2 前置 + 1.4 进度条 + 0.2 收尾）。
    //   与上面的转速解耦——雷达仍快速旋转（约 1.25s/圈），但整个「加入→进竞速页」过程控制在约 1.8s。
    //   调这一个值即可改总时长，不影响莲心榜 30 人匹配。
    [SerializeField] private float fishMatchDuration = 1.8f;
    [SerializeField] private float avatarMinDistance = 120f; // 头像之间的最小安全距离（请根据实际头像 UI 的宽高/直径在 Inspector 中调整）
    
    private Vector2 _originalCircleSize; //用于缓存雷达圆的初始大小
    
    private GameObject avatarPrefab;     // 其他玩家的头像预制体
    private ObjectPool avatarPool;
    // 用于管理已生成的视觉头像列表
    private List<GameObject> activeAvatars = new List<GameObject>();
    private Coroutine matchCoroutine;
    // 一个强制模式的标记
    private bool _isForcedMode = false;
    // 变量类型改为 string
    private string _returnTargetPanel = PanelType.PrimaryInterface;

    // ===== 竞速（Fish）复用同一套雷达假匹配 =====
    /// <summary>是否处于竞速模式：跳过阶段1与莲心榜联网加入，只表演雷达匹配，结束后回调进竞速页。</summary>
    private bool _fishMode;
    /// <summary>匹配完成后的回调（竞速进入 DashCompetition）。</summary>
    private System.Action _fishMatchCallback;

    /// <summary>
    /// 静态请求标记：调用方必须在 ShowPanel 之前调用本方法。
    /// 面板是被懒加载/复用的，OnEnable 早于外部拿到组件，靠实例方法设模式会赶不上，
    /// 所以用「先置静态标记 → OnEnable 消费」的方式保证首次打开就是竞速模式。
    /// </summary>
    private static bool _fishMatchRequested;
    private static System.Action _fishMatchCallbackPending;

    /// <summary>请求以「竞速假匹配」方式打开本面板（须在 ShowPanel 之前调用）。</summary>
    public static void RequestFishMatch(System.Action onMatched)
    {
        _fishMatchRequested = true;
        _fishMatchCallbackPending = onMatched;
    }

    protected override void InitializeUIComponents()
    {
        // 绑定按钮点击事件
        startGameButton.AddClickAction(OnStartGameClicked);
        closeButton.AddClickAction(OnCloseClicked);
        avatarPrefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("commonitem","UserAvatar");
        if (avatarPrefab != null)
            avatarPool = new ObjectPool(avatarPrefab, transform, 5);
        else Debug.LogError("🚨 UserAvatar 预制体加载失败！");
        
        if (radarCircle != null)
            _originalCircleSize = radarCircle.sizeDelta;
    }
    protected override void OnEnable()
    {
        base.OnEnable();
        _isForcedMode = false;
        _returnTargetPanel = PanelType.PrimaryInterface;
        closeButton.gameObject.SetActive(true);
        startGameButton.interactable = true;
        // 初始状态：显示阶段1，隐藏阶段2
        stage1Panel.SetActive(true);
        stage2Panel.SetActive(false);
        InitLanguageAndData();
        ResetRadarUI();
        ClearAllAvatars();

        // ★ 竞速假匹配：跳过阶段1与莲心榜的联网逻辑，直接播放雷达匹配，结束后回调进竞速页
        if (_fishMatchRequested)
        {
            _fishMatchRequested = false;
            _fishMatchCallback = _fishMatchCallbackPending;
            _fishMatchCallbackPending = null;
            PlayFishMatch();
            return;
        }

        _fishMode = false;
        _fishMatchCallback = null;
        _fishMatchCallbackPending = null;

        if (ZenRankManager.Instance != null)
        {
            ZenRankManager.Instance.OnRankTimerTick += UpdateTimerUI;
            string boardId = GameDataManager.Instance.UserData.Zenlevel;
            if (!string.IsNullOrEmpty(boardId))
            {
                StartCoroutine(ZenRankManager.Instance.FetchLeaderboardDataRoutine(boardId));
            }
        }
    }
    
    // 【生命周期安全清理
    protected override void OnDisable()
    {
        // 界面关闭时，必须停止匹配协程，防止后台乱跑
        if (matchCoroutine != null)
        {
            StopCoroutine(matchCoroutine);
            matchCoroutine = null;
        }
        if (ZenRankManager.Instance != null)
        {
            ZenRankManager.Instance.OnRankTimerTick -= UpdateTimerUI;
        }
        radarLine?.DOKill();
        radarCircle?.DOKill();
        _fishMode = false;
        _fishMatchCallback = null;
        foreach (var avatar in activeAvatars)
        {
            if (avatar != null)
            {
                avatar.transform.DOKill(); // 杀掉 DOTween 防止后台报错即可
            }
        }

        // 清理所有动态生成的头像，停止它们身上的 DOTween
        // ClearAllAvatars();
        base.OnDisable();
    }
    private void InitLanguageAndData()
    {
        stage2MyAvatar.sprite = LoadheadIcon("head" + GameDataManager.Instance.UserData.UserHeadId);
        stage2MyFrame.sprite = LoadheadIcon("AvatarFrameIcon" + GameDataManager.Instance.UserData.UserHeadBorderId);
        
        if (stage1TitleText != null) stage1TitleText.text = MultilingualManager.Instance.GetString("MeditationList");
        if (stage1DescText != null) stage1DescText.text = MultilingualManager.Instance.GetString("ZenMatchRule");
        if (startGameButton != null) startGameButton.GetComponentInChildren<Text>().text = MultilingualManager.Instance.GetString("StartGame");
        if (stage2TipText != null) stage2TipText.text = MultilingualManager.Instance.GetString("Matching");
        if (stage1TimeText != null) stage1TimeText.text = "..."; 
        
    }
    // 专门的重置雷达状态方法
    private void ResetRadarUI()
    {
        if (radarLine != null)
        {
            radarLine.DOKill();
            radarLine.localEulerAngles = Vector3.zero; // 重置旋转角度
        }

        if (radarCircle != null)
        {
            radarCircle.DOKill();
            radarCircle.sizeDelta = _originalCircleSize; // 恢复到原始大小
        }

        // ★ 进度条必须归零：面板是复用的（HidePanel 不销毁），上一次匹配结束时 Slider 停在 1（100%）。
        //   第二次打开时若不重置，进度条先满格显示一瞬，再被 DOValue 从 1 拉回到 1/total，
        //   观感就是「进度从 100 回撤到 0」。
        //   DOKill 一定要先做：残留的 DOValue 会把值又推回 1。
        if (progressBar != null)
        {
            progressBar.DOKill();
            progressBar.value = 0f;
        }
        if (stage2ProgressText != null)
            stage2ProgressText.text = string.Empty;
    }
    /// <summary>
    /// 外部调用：设置关闭此界面时需要返回的面板
    /// </summary>
    public void SetSourcePanel(string sourcePanel)
    {
        _returnTargetPanel = sourcePanel;
    }
    
    //  暴露给外部调用的强制模式开关
    public void SetForcedMode(bool isForced)
    {
        _isForcedMode = isForced;
        // if (closeButton != null)
        // {
        //     closeButton.gameObject.SetActive(!isForced); // 强制模式下隐藏关闭按钮
        // }
    }
    
    // 🌟 接收全局计时器推送的文本并刷新 UI
    private void UpdateTimerUI(int seconds, string timeStr)
    {
        if (stage1TimeText != null)
        {
            // 如果你需要拼接前缀（比如"剩余时间:"），可以在这里拼接
            if (seconds > 0)
            {
                stage1TimeText.text = timeStr; 
            }
            else
            {
                stage1TimeText.text = ZenRankManager.Instance?.GetNextRemainingTimeFormatted();
            }
        }
    }
    /// <summary>
    /// 竞速假匹配：直接展示阶段2（雷达），复用莲心榜同一套头像散布 / 进度条 / 雷达动画。
    /// 与莲心榜的区别只有两点：① 不订阅榜单计时器、不拉榜单；② 结束后不请求服务器加入，直接回调进竞速页。
    /// </summary>
    private void PlayFishMatch()
    {
        _fishMode = true;
        _isForcedMode = false;

        stage1Panel.SetActive(false);
        stage2Panel.SetActive(true);
        closeButton.gameObject.SetActive(true);
        startGameButton.interactable = false;

        // 提示文案与莲心榜共用 Multilingual 的 Matching（MatchLanguage 里没有这个 key）
        if (stage2TipText != null)
            stage2TipText.text = MultilingualManager.Instance.GetString("Matching");

        ResetRadarUI();
        ClearAllAvatars();

        if (matchCoroutine != null)
            StopCoroutine(matchCoroutine);
        matchCoroutine = StartCoroutine(SimulateMatchmaking(true));
        StartRadarAnimations(true);
    }

    // 点击开始游戏按钮
    private void OnStartGameClicked()
    {
        startGameButton.interactable = false;
        
        stage1Panel.SetActive(false);
        stage2Panel.SetActive(true);
        
        if (matchCoroutine != null)
        {
            StopCoroutine(matchCoroutine);
        }
        // 开始模拟匹配协程
        matchCoroutine = StartCoroutine(SimulateMatchmaking(false));
        StartRadarAnimations(false);
    }
    // 启动雷达动画逻辑（fishMode=竞速假匹配：整体时长按倍率缩短）
    private void StartRadarAnimations(bool fishMode)
    {
        float rotateDuration = GetRotateDuration(fishMode);

        // 1. 雷达线逻辑：无限匀速旋转
        radarLine?.DOKill();
        radarLine?.DORotate(new Vector3(0, 0, -360), rotateDuration, RotateMode.FastBeyond360)
            .SetLoops(-1, LoopType.Restart)
            .SetEase(Ease.Linear);

        // 2. 雷达圆逻辑：等待 -> 变大 -> 停止变大
        if (radarCircle != null)
        {
            radarCircle.DOKill();
            radarCircle.sizeDelta = _originalCircleSize; // 确保开始时是原始尺寸
            
            // 使用 DOTween 的 Sequence 实现"等待然后变大"的过程
            Sequence circleSeq = DOTween.Sequence().SetLink(gameObject);
            circleSeq.AppendInterval(fishMode ? 0.15f : 0.4f); // 竞速假匹配缩短前置等待
            circleSeq.Append(radarCircle.DOSizeDelta(new Vector2(616,616), rotateDuration*2).SetEase(Ease.OutQuad)); // 慢慢变大
            // Sequence 执行完毕后自动停止，圆不再继续变大，而雷达线还在继续转
        }
    }

    /// <summary>当前匹配模式使用的雷达一圈时长：竞速按 fishMatchSpeedScale 加速，莲心榜保持 prefab 原值。</summary>
    private float GetRotateDuration(bool fishMode)
    {
        return fishMode ? Mathf.Max(0.2f, radarRotateDuration * fishMatchSpeedScale) : radarRotateDuration;
    }
    /// <summary>侧滑 = 点关闭按钮。</summary>
    public void CloseFromBackGesture()
    {
        OnCloseClicked();
    }

    private void OnCloseClicked()
    {
        // 关闭当前窗口并返回大厅
        SystemManager.Instance.HidePanel(PanelType.ZenRankStartScreen, true, () =>
        {
            SystemManager.Instance.ShowPanel(_returnTargetPanel);
            SystemManager.Instance.ShowPanel(PanelType.HeaderSection);
        });
    }
    // 模拟匹配过程（fishMode = true 时为竞速假匹配：不联网加入，结束后回调进竞速页）
    private IEnumerator SimulateMatchmaking(bool fishMode)
    {
        // ★ 竞速用独立人数（5），莲心榜维持原值（30）；循环上限 / 文案都走这个局部变量
        int total = fishMode ? Mathf.Max(2, fishTargetPlayerCount) : targetPlayerCount;
        float rotateDuration = GetRotateDuration(fishMode); // 雷达转速：竞速按倍率加速，莲心榜保持 prefab 原值
        // ★ 进度条走满所需时间（与雷达转速解耦）：
        //   竞速 → 用 fishMatchDuration 减去前后固定等待（0.2 + 0.2）≈1.4s，让「加入→进竞速页」总时长约 1.8s；
        //   莲心榜 → 沿用原「转速 × 1.5」节奏，行为不变。
        float matchSpan = fishMode
            ? Mathf.Max(0.5f, fishMatchDuration - 0.4f)
            : rotateDuration * 1.5f;

        int currentPlayerCount = 1; // 初始只有玩家自己
        UpdateProgressUI(currentPlayerCount, total, true); // 开局瞬间落值：避免从上次的 100% 往回补间
        ClearAllAvatars(); // 清理旧头像
        yield return new WaitForSeconds(fishMode ? 0.2f : 0.5f);
        
        // ========== 2. 预先计算所有头像的触发时间点 ==========
        // 在整个 [0, matchTotalDuration] 区间内随机撒点，再排序
        // 竞速 5 人只撒 4 个对手头像，避免出现「5 人局却刷一堆头像」的违和感
        List<float> avatarSpawnTimes = new List<float>();
        int spawnPointCount = fishMode ? Mathf.Max(1, total - 1) : 12;
        for (int i = 0; i < spawnPointCount; i++)
        {
            // 竞速头像撒点铺满整个匹配时长（≈3.4s），让 4 个对手头像逐步出现，节奏对齐视频倒计时；
            // 莲心榜仍撒在雷达一圈时间内，行为不变。
            avatarSpawnTimes.Add(Random.Range(0f, fishMode ? matchSpan : rotateDuration));
        }
        avatarSpawnTimes.Sort();
        
        // ========== 3. 用一个循环统一驱动进度条和头像 ==========
        float progressUpdateInterval = 0.05f;
        float elapsed = 0f;
        int nextAvatarIndex = 0;
        float lastProgressUpdate = -progressUpdateInterval;
       
        while (currentPlayerCount < total)
        {
            elapsed += Time.deltaTime;
            // ---- 3.1 进度条推进 ----
            if (elapsed - lastProgressUpdate >= progressUpdateInterval)
            {
                lastProgressUpdate = elapsed;
                // ★ 进度条推进：
                //   竞速 → 用 matchSpan（≈1.4s）线性走满，配合头像逐步出现，总时长约 1.8s；
                //   莲心榜 → 保留原 OutQuad（前快后慢）+ 原分母，行为不变。
                float t = Mathf.Clamp01(elapsed / matchSpan);
                float eased = fishMode ? t : (1f - (1f - t) * (1f - t));
                currentPlayerCount = Mathf.RoundToInt(Mathf.Lerp(1, total, eased));
                UpdateProgressUI(currentPlayerCount, total);
            }
            // ---- 3.2 到点就生成头像 ----
            // 注意：这里用 while 是为了防止一帧内跨过多个触发点
            while (nextAvatarIndex < avatarSpawnTimes.Count 
                   && elapsed >= avatarSpawnTimes[nextAvatarIndex])
            {
                SpawnRandomAvatar();
                nextAvatarIndex++;
            }
            yield return null;
        }
        UpdateProgressUI(total, total);
        while (activeAvatars.Count < maxVisualAvatars)
        {
            SpawnRandomAvatar();
            yield return new WaitForSeconds(0.05f);
        }

        // ★ 竞速假匹配：表演到此结束，不做服务器加入，关面板后把控制权交回调用方（进竞速页）
        if (fishMode)
        {
            yield return new WaitForSeconds(0.2f);

            System.Action callback = _fishMatchCallback;
            _fishMatchCallback = null;

            SystemManager.Instance.HidePanel(PanelType.ZenRankStartScreen, true, () => callback?.Invoke());
            yield break;
        }

        bool isSuccess = false;
        yield return StartCoroutine(ZenRankManager.Instance.RequestJoinZenRankRoutine((res) =>
        {
            isSuccess = res;
        }));
        if (!isSuccess)
        {
            if (stage2TipText != null) 
                stage2TipText.text = "<color=#FF5555>网络异常，匹配失败，请重试！</color>";
            // 重置按钮或让玩家手动关闭面板，这里可以根据你的 UI 需求调整
            // 为了安全，不再往下执行强制进游戏的逻辑
            yield return new WaitForSeconds(2.5f);
            SystemManager.Instance.HidePanel(PanelType.ZenRankScreen);
            OnCloseClicked();
        }
        else
        {
            Debug.Log("服务器确认加入成功，进入游戏！");
        
            // 触发进入战斗场景逻辑
            SystemManager.Instance.HidePanel(PanelType.ZenRankStartScreen, true, () =>
            {
                SystemManager.Instance.HidePanel(PanelType.ZenRankScreen);
            
                if (_isForcedMode)
                {
                    SystemManager.Instance.HidePanel(PanelType.ChessFinishView);
                    SystemManager.Instance.HidePanel(PanelType.StageFinishView);
                }
            
                UIWindow uiWindow = SystemManager.Instance.GetPanel(PanelType.PrimaryInterface);
                uiWindow?.GetComponent<PrimaryInterface>().OnPlayClick();
            }); 
        }
    }

    // 更新进度条和文字（total 由调用方按模式传入：竞速 5 / 莲心榜 30）
    // instant=true 时直接落值（不做补间）：用于开局把进度条从「上次的满格」瞬间压到当前值，
    // 否则 DOValue 会从 1 往回补间，看起来像进度回撤。
    private void UpdateProgressUI(int count, int total, bool instant = false)
    {
        if (progressBar != null)
        {
            float progress = total > 0 ? (float)count / total : 0f;
            if (instant)
            {
                progressBar.DOKill();
                progressBar.value = progress;
            }
            else
            {
                progressBar.DOValue(progress,0.1f);
            }
        }
        if (stage2ProgressText != null)
        {
            stage2ProgressText.text = $"<color=#FFDC74>{count}</color>/{total}";
        }
    }

    // 在雷达图上随机位置生成头像
    private void SpawnRandomAvatar()
    {
        if (avatarPool  == null || radarCenter == null) return;

        // 【防拥挤逻辑】：如果当前显示的头像数量已经达到上限，则移除最旧的一个
        if (activeAvatars.Count >= maxVisualAvatars)
        {
            GameObject oldestAvatar = activeAvatars[0];
            activeAvatars.RemoveAt(0);
            
            // 安全销毁：先杀死它身上可能正在运行的 DOTween 动画
            oldestAvatar.transform.DOKill();
            avatarPool.ReturnObjectToPool(oldestAvatar.GetComponent<PoolObject>());
        }
        Vector2 targetPos = Vector2.zero;
        Vector2 myAvatarPos = radarCenter.InverseTransformPoint(stage2MyAvatar.transform.position);

        float randomRadius = 0f;
        bool foundValidPos = false;
        for (int i = 0; i < 30; i++)
        {
            // 1. 随机生成角度和半径
            float randomAngle = Random.Range(0f, 360f) * Mathf.Deg2Rad; // 转换为弧度
            randomRadius = Random.Range(minRadarRadius, maxRadarRadius);
            
            // 2. 利用三角函数计算出 X 和 Y 的坐标
            float x = Mathf.Cos(randomAngle) * randomRadius;
            float y = Mathf.Sin(randomAngle) * randomRadius;
            targetPos = new Vector2(x, y);
            
            // 避免覆盖自己的头像
            if (Vector2.Distance(targetPos, myAvatarPos) < avatarMinDistance)
                continue;
            // 检查与场上现有头像的距离
            
            bool isOverlapping = false;
            foreach (var activeAvatar in activeAvatars)
            {
                if (activeAvatar == null) continue;
                Vector2 existingPos = (activeAvatar.transform as RectTransform)!.anchoredPosition;
                
                // 如果两点之间的距离小于下限值（头像直径），说明重叠了
                if (Vector2.Distance(targetPos, existingPos) < avatarMinDistance)
                {
                    isOverlapping = true;
                    break;
                }
            }
            
            // 如果不重叠，跳出循环，使用这个坐标
            if (!isOverlapping)
            {
                foundValidPos = true;
                break;
            }
        }
        if (!foundValidPos)
        {
            Debug.LogWarning("屏幕太挤了，这次找不到合适的位置，放弃生成！");
            return; 
        }
        // 3. 实例化头像并设置位置
        GameObject newAvatar = avatarPool.GetObject(radarCenter);
        RectTransform rectTransform = newAvatar.GetComponent<RectTransform>();
        rectTransform.anchoredPosition = targetPos;
        Image avatarImage = newAvatar.GetComponent<Image>();
        Image frame = newAvatar.transform.GetChild(0).GetComponent<Image>();
        if (avatarImage != null)
        {
            // 随机抽取一个 1 到 maxHeadIconId 之间的头像
            int randomHeadId = Random.Range(0, 24);
            int randomFrameId = Random.Range(0, 8);
            frame.sprite = LoadheadIcon($"AvatarFrameIcon{randomFrameId}");
            avatarImage.sprite = LoadheadIcon($"head{randomHeadId}");
        }
            
        float t = (randomRadius - minRadarRadius) / (maxRadarRadius - minRadarRadius); // 0~1，0=最内，1=最外
        float baseScale = 0.75f;     // 最内圈的基础缩放
        float minScale = 0.35f;      // 最外圈的最小缩放
        float targetScale = Mathf.Lerp(baseScale, minScale, t);
            
        // 4. (可选) 添加一个弹出的动画效果
        // 如果你使用了 DOTween 插件，可以这样做：
        newAvatar.transform.localScale = Vector3.zero;
        newAvatar.transform.DOScale(Vector3.one * targetScale, 0.3f).SetEase(Ease.OutBack);
        
        activeAvatars.Add(newAvatar);
    }
    
    // 清理所有已生成的头像
    private void ClearAllAvatars()
    {
        foreach (var avatar in activeAvatars)
        {
            if (avatar != null)
            {
                avatar.transform.DOKill(); // 必须 Kill，否则直接 Destroy 会导致 DOTween 报错
                avatarPool.ReturnObjectToPool(avatar.GetComponent<PoolObject>());
            }
        }
        activeAvatars.Clear();
    }
    
    private Sprite LoadheadIcon(string showIcon)
    {
        return AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas(showIcon, "UserHeadIcons");
    }
}