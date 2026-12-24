using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/**
 * 道具与交互 (ChessPlayArea.Tools.cs)
 * 负责道具逻辑与 UI 刷新
 */
public partial class ChessPlayArea 
{
    /// <summary>
    /// 道具演出（提示 / 火箭）是否还在跑。
    /// ★ 20261205：从点击那一刻起，到整段协程（含飞行、填字、计分、破冰/花朵、闪光框淡出、通关检查）
    ///   全部结束为止。用于拦住连点 —— 输入锁虽然提前放开了（<see cref="ChessboardGrid.ReleaseToolInputLock"/>），
    ///   但演出没播完就允许再点一次，会开出第二条协程同时改棋盘，表现为"提示多按几次就乱"。
    ///   注意不能复用 ChessboardGrid 的 _isCurrentMoveFromTool：提示的光效飞行阶段它还没置位，会漏掉。
    /// </summary>
    private bool _toolFlowRunning;

    /// <summary>
    /// 只读：道具演出（提示 / 火箭）是否仍在播。
    /// 供「看激励视频获取灯泡」后的赠礼弹窗对齐时序 —— 道具生效并播完提示效果后再弹，避免弹窗盖住演出。
    /// </summary>
    public bool IsToolFlowRunning => _toolFlowRunning;

    /// <summary>
    /// 包一层协程，保证无论正常结束、提前 yield break 还是中途出错，都把 <see cref="_toolFlowRunning"/> 复位。
    /// </summary>
    private IEnumerator RunToolFlow(IEnumerator flow)
    {
        _toolFlowRunning = true;
        yield return StartCoroutine(flow);
        _toolFlowRunning = false;
    }

    private int _cachedTutorialStageNumber = -1;
    private bool _cachedHitsTutorial = false;
    private bool _cachedCompleteTutorial = false;
    
    /// <summary>
    /// 判断当前是否处于“提示”道具的新手引导阶段
    /// </summary>
    private bool IsHitsTutorialActive
    {
        get
        {
            if (CurrStageInfo == null) return false;
            RefreshTutorialCacheIfNeed();
            return _cachedTutorialStageNumber == 2 && _cachedHitsTutorial;
        }
    }
    /// <summary>
    /// 判断当前是否处于“自动完成”道具的新手引导阶段
    /// </summary>
    private bool IsCompleteTutorialActive
    {
        get
        {
            if (CurrStageInfo == null) return false;
            RefreshTutorialCacheIfNeed();
            return _cachedTutorialStageNumber == 9 && _cachedCompleteTutorial;
        }
    }
    private void RefreshTutorialCacheIfNeed()
    {
        if (CurrStageInfo != null && _cachedTutorialStageNumber != CurrStageInfo.StageNumber)
        {
            _cachedTutorialStageNumber = CurrStageInfo.StageNumber;
            
            // 初始化当前关卡是否处于提示道具引导期
            _cachedHitsTutorial = CurrStageInfo.StageNumber == 2 &&
                                  (!GameDataManager.Instance.UserData.ChessTutorialProgress.ContainsKey(4) ||
                                   !GameDataManager.Instance.UserData.ChessTutorialProgress[4]);
                                   
            // 初始化当前关卡是否处于自动完成道具引导期
            _cachedCompleteTutorial = CurrStageInfo.StageNumber == 9 &&
                                      (!GameDataManager.Instance.UserData.ChessTutorialProgress.ContainsKey(5) ||
                                       !GameDataManager.Instance.UserData.ChessTutorialProgress[5]);
        }
    }
    
    /// <summary>
    /// 更新道具按钮
    /// </summary>
    /// <param name="value"></param>
    /// <param name="isfirst"></param>
    public void InitToolUI(int value =0, bool isfirst = false)
    {
        // 火箭（自动完成 toolInfo[104]）→ CompleteBtn：引导关走「免费」角标，不显示数量
        UpdateToolCountUI(CompleteBtn, 104, IsCompleteTutorialActive);
        // 提示（toolInfo[102]）→ HitsBtn：新手引导关（第 2 关）走「免费」角标，不显示数量
        UpdateToolCountUI(HitsBtn, 102, IsHitsTutorialActive);
    }

    // ======================= 奖励飞入落点 =======================

    /// <summary>
    /// 把本界面上的「提示 / 自动完成」按钮登记为奖励飞入落点。
    /// 谁在显示资源数量谁负责登记，奖励面板只管按类型取落点。
    /// </summary>
    private void RegisterAwardFlyTargets()
    {
        var fly = CustomFlyInManager.Instance;
        if (fly == null) return;

        // if (HitsBtn != null)     fly.RegisterAwardTarget(LimitRewordType.Tipstool, HitsBtn.transform);
        // if (CompleteBtn != null) fly.RegisterAwardTarget(LimitRewordType.AutoComplete, CompleteBtn.transform);
    }

    private void UnregisterAwardFlyTargets()
    {
        var fly = CustomFlyInManager.Instance;
        if (fly == null) return;

        // if (HitsBtn != null)     fly.UnregisterAwardTarget(LimitRewordType.Tipstool, HitsBtn.transform);
        // if (CompleteBtn != null) fly.UnregisterAwardTarget(LimitRewordType.AutoComplete, CompleteBtn.transform);
    }

    /// <summary>
    /// 提示按钮上的「道具说明」角标节点（WT 预制体里是末位子节点 TipTable）。
    /// ⚠️ 不要用“末位子节点”兜底：HexWord 的提示按钮子节点顺序是
    /// CostContainer / CountBg / Free，末位正是第 2 关要常显的「免费」角标，
    /// 按末位取会把免费标识误关掉。找不到说明节点就直接返回 null。
    /// </summary>
    private Transform GetHitsTipNode()
    {
        if (HitsBtn == null) return null;

        Transform tip = HitsBtn.transform.Find("TipTable");
        if (tip != null) return tip;

        return HitsBtn.transform.Find("ItemDes");
    }

    /// <summary>
    /// 刷新单个道具按钮的数量角标（子对象 CountBg）。
    /// - 数量充足（&gt; 0）：显示 CountBg，显示数量文本，隐藏「+」号
    /// - 数量不足（&lt;= 0）：显示 CountBg，隐藏数量文本，显示「+」号（提示可补充）
    /// 注意：旧逻辑在数量不足时把整个 CountBg 隐藏了，导致玩家看不到补充入口，此处改为常显。
    /// </summary>
    /// <param name="btn">道具按钮</param>
    /// <param name="toolId">道具 ID：104=火箭/自动完成，102=提示</param>
    /// <param name="isTutorialFree">是否处于该道具的新手引导关（此时显示「免费」角标、不显示数量）</param>
    private void UpdateToolCountUI(Button btn, int toolId, bool isTutorialFree)
    {
        if (btn == null) return;

        // 免费角标（对应 WT 里按钮第 3 个子节点，这里按名字找更稳）
        Transform freeBadge = btn.transform.Find("Free");
        if (freeBadge != null)
        {
            freeBadge.gameObject.SetActive(isTutorialFree);
            if (isTutorialFree)
            {
                Text freeText = freeBadge.GetComponentInChildren<Text>(true);
                if (freeText != null) freeText.text = MultilingualManager.Instance.GetString("Free", "pingzi");
            }
        }

        // 优先按名字找，兼容层级变动；找不到再回退到第 2 个子节点（CountBg 的位置）
        Transform countBg = btn.transform.Find("CountBg");
        if (countBg == null && btn.transform.childCount > 1)
            countBg = btn.transform.GetChild(1);
        if (countBg == null) return;

        // 引导关只显示「免费」，不显示数量
        if (isTutorialFree)
        {
            countBg.gameObject.SetActive(false);
            return;
        }

        int count = 0;
        if (GameDataManager.Instance != null && GameDataManager.Instance.UserData != null)
        {
            ToolInfo toolInfo = null;
            if (GameDataManager.Instance.UserData.toolInfo != null
                && GameDataManager.Instance.UserData.toolInfo.TryGetValue(toolId, out toolInfo)
                && toolInfo != null)
            {
                count = toolInfo.count;
            }
        }

        // 需求：道具数量不足时也要显示 CountBg
        countBg.gameObject.SetActive(true);

        Transform countText = countBg.childCount > 0 ? countBg.GetChild(0) : null;  // TipsText：数量
        Transform addIcon = countBg.childCount > 1 ? countBg.GetChild(1) : null;    // AddIcon：「+」号

        if (count > 0)
        {
            if (countText != null)
            {
                Text t = countText.GetComponent<Text>();
                if (t != null) t.text = count.ToString();
                countText.gameObject.SetActive(true);
            }
            if (addIcon != null) addIcon.gameObject.SetActive(false);
        }
        else
        {
            if (countText != null) countText.gameObject.SetActive(false);
            if (addIcon != null) addIcon.gameObject.SetActive(true);
        }
    }
    
    private void OnClickMyThemeBtn()
    {
        // SystemManager.Instance.HidePanel(PanelType.ChessPlayArea,true, () =>
        // {
        PauseGame(); 
        // 视觉隐藏：将当前面板变透明并取消交互，但绝对不销毁生命周期！
        CanvasGroup cg = GetComponent<CanvasGroup>();
        if (cg != null)
        {
            cg.alpha = 0;
            cg.blocksRaycasts = false;
        }
        SystemManager.Instance.ShowPanel(PanelType.MyThemeScreen);
        // });
    }
    private void OnRedPointChanged(bool show)
    {
        if (MyThemeRedPoint != null)
            MyThemeRedPoint.SetActive(show);
    }
    private void OnPauseClicked()
    {
        HideEmojiTip();
        if (SystemManager.Instance.PanelIsShowing(PanelType.ChessPlayArea))
        {
            // 调用游戏内的暂停逻辑（里面包含了停住时间和弹出面板）
            PauseGame(); 
            ChessStageController.Instance.CurrStageData.RemainingTime = _remainingTime;
            SystemManager.Instance.ShowPanel(PanelType.PauseGameScreen);
        }
        else
        {
            // 兜底保护
            SystemManager.Instance.ShowPanel(PanelType.PauseGameScreen);
        }
    }

    /// <summary>
    /// 侧滑返回时调用：拼字关卡内触发暂停界面（与点击暂停按钮完全同一套逻辑）。
    /// </summary>
    public void RequestPauseFromBackGesture()
    {
        OnPauseClicked();
    }

    private void SetToolButtonsEnabled(bool enabled)
    {
        // 按钮可交互
        CompleteBtn.interactable = enabled;
        HitsBtn.interactable = enabled;
        pauseBtn.interactable = enabled;
        MyThemeBtn.interactable = enabled;
        PuzzleBtn.interactable = enabled;
        // 禁用时的背景色：#C8C8C8 透明度 128
        Color disabledColor = new Color(200f / 255f, 200f / 255f, 200f / 255f, 128f / 255f);
        Color enabledColor = Color.white;
        void TintBadgeNode(Transform badgeNode)
        {
            if (badgeNode == null) return;
        
            // 获取该节点及其所有子节点下的图形组件 (true代表包含隐藏节点)
            Graphic[] graphics = badgeNode.GetComponentsInChildren<Graphic>(true);
            foreach (var g in graphics)
            {
                g.color = enabled ? enabledColor : disabledColor;
            }
        }
        // 按名字取角标，避免不同版本预制体子节点顺序不一致时颜色刷到错误的节点上
        Transform Badge(Button btn, string nodeName, int fallbackIndex)
        {
            if (btn == null) return null;
            Transform t = btn.transform.Find(nodeName);
            if (t != null) return t;
            return fallbackIndex < btn.transform.childCount ? btn.transform.GetChild(fallbackIndex) : null;
        }
        Transform compCount = Badge(CompleteBtn, "CountBg", 1);
        Transform compFree = Badge(CompleteBtn, "Free", 2);
        Transform hintCount = Badge(HitsBtn, "CountBg", 1);
        Transform hintFree = Badge(HitsBtn, "Free", 2);
        TintBadgeNode(compCount);
        TintBadgeNode(compFree);
        TintBadgeNode(hintCount);
        TintBadgeNode(hintFree);
    }
    public void UseComplete(bool isReset = false)
    {
        NotifyPlayerInteraction(); // 🌟 触发唤醒计时
        
        if (chessboardGrid.IsBlockInput || chessboardGrid.GameOver) return;

        // ★ 20261205：上一段道具演出还没收尾（含 0.7s 闪光框淡出）时直接吞掉这次点击，
        //   既不扣道具也不开第二条协程 —— 两条流程并发改棋盘，就是"多点几次就有问题"的来源。
        if (_toolFlowRunning)
        {
            return;
        }

        // 新手引导关（火箭对应关卡）里火箭是「免费」的：不校验数量、不扣道具（与 WT 一致）
        if (!IsCompleteTutorialActive)
        {
            ToolInfo toolInfo = GameDataManager.Instance.UserData.toolInfo[104];
            if (toolInfo == null) return;

            if (toolInfo.count <= 0)
            {
                // if (GameDataManager.Instance.UserData.Gold < toolInfo.cost)
                // {
                //     ShopManager.shopManager.OpenDynamicStore();
                //     return;
                // }
                GetItemScreen.limitRewordType = LimitRewordType.AutoComplete;
                // GetItemScreen.targetWord = GetCurrentSelectedPhrase(); // 🌟 赋值
                SystemManager.Instance.ShowPanel(PanelType.GetItemScreen);
                return;
            }
            usetoolCount++; // 计入真实道具使用
            ChessStageController.Instance.RecordLevelPropUsed(false); // 埋点 props_used：火箭
            GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.AutoComplete, -1, "关卡内使用", GetCurrentSelectedPhrase());
            InitToolUI();
        }
        else IsClickAuto = true;
        
        chessboardGrid.IsBlockInput = true;
        EventDispatcher.instance.TriggerChangeTopRaycast(false);
        DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedUseAutoTool,1);

        AudioManager.Instance.PlaySoundEffect("ItemUSe02");
        // 实现业务（RunToolFlow 负责"演出进行中"的重入锁，跑完自动复位）
        StartCoroutine(RunToolFlow(chessboardGrid.CompletedPhrase()));
        // 触发新手引导检查
        HandleGamePlayCall(CompleteBtn.gameObject, "UseComplete");
    }
    
     /// <summary>
    /// 自动完成道具的“青蛙跳”光效
    /// </summary>
    public void PlayAutoCompleteJumpEffect(List<ChessView> targets, Action onComplete)
    {
        // 开启一个协程来完美接管时间轴
        StartCoroutine(JumpAndRevealCoroutine(targets, onComplete));
    }
    private IEnumerator JumpAndRevealCoroutine(List<ChessView> targets, Action onComplete)
    {
        if (targets == null || targets.Count == 0 || lightParticlePrefab == null) 
        {
            onComplete?.Invoke();
            yield break;
        }

        List<ChessView> emptyTargets = targets.Where(t => 
            t.CurrState == TileState.None || 
            t.CurrState == TileState.Error || 
            t.CurrState == TileState.Fill ||
            t.CurrState == TileState.Check).ToList();

        if (emptyTargets.Count == 0)
        {
            onComplete?.Invoke();
            yield break;
        }
        
        GameObject particle = _lightParticlePool.GetObject(transform);
        particle.transform.position = CompleteBtn.transform.position; 
        particle.transform.SetAsLastSibling();
        
        Vector3 startPos = particle.transform.position;
        Vector3 firstTargetPos = emptyTargets[0].transform.position;
        Vector3[] firstPath = CreateBezierPath(startPos, firstTargetPos, -0.3f);
        
        Sequence seq = DOTween.Sequence();
        
        // 1. 飞到第 1 个格子（★ 20261205：0.4→0.30，整条青蛙跳压缩约 30%，让道具响应更快）
        seq.Append(particle.transform.DOPath(firstPath, 0.30f, PathType.Linear).SetEase(Ease.InOutSine));
        seq.AppendCallback(() => {
            // 删掉外面的 SetTipMessage，因为你的 PlayRevealAnimation 里面已经有了，防止重复调用！
            emptyTargets[0].PlayRevealAnimation1(emptyTargets[0].transform); 
        });
        
        // 2. 依次跳跃
        for (int i = 1; i < emptyTargets.Count; i++)
        {
            int currentIndex = i;
            // 🔥 核心修复：动态计算跳跃高度！绝对完美的青蛙跳比例！
            // 取“上一个格子”和“当前格子”的距离
            float distance = Vector3.Distance(emptyTargets[currentIndex - 1].transform.position, emptyTargets[currentIndex].transform.position);
            // 跳跃高度设定为距离的一半（比如相距 100 像素，就往上跳 50 像素）
            float jumpHeight = distance * 0.5f;
            seq.Append(particle.transform.DOJump(emptyTargets[currentIndex].transform.position, jumpHeight, 1, 0.15f).SetEase(Ease.Linear));
            
            seq.AppendCallback(() => {
                emptyTargets[currentIndex].PlayRevealAnimation1(emptyTargets[currentIndex].transform); 
            });
        }
        
        // 钻进去消失
        seq.Append(particle.transform.DOScale(Vector3.zero, 0.1f));
        
        // ==========================================
        // 🔥 核心时间轴控制：耐心等待特效播放完毕
        // ==========================================
        
        // 1. 死等 DOTween 的青蛙跳和飞行彻底结束
        yield return seq.WaitForCompletion();
        _lightParticlePool.ReturnObjectToPool(particle.GetComponent<PoolObject>());
        // 2. 此时，最后一个格子的 PlayRevealAnimation 协程才刚刚被触发！
        // 你的协程逻辑是：等 0.2 秒 -> 弹文字缩放(0.3秒) -> 等 3.5 秒 -> 销毁。
        // 💡 为了最佳的爽快感：我们只等文字完美弹出来（0.2 + 0.3 = 0.5秒），就立刻变绿！
        // 千万不要等 3.5 秒特效全删了才变绿，那样玩家会觉得卡顿。背景残留着华丽的粒子时整句变绿，视觉冲击力最强！
        // ★ 20261205：0.35→0.18，配合上面的跳跃压缩，让道具用完能更快接下一个。
        yield return new WaitForSeconds(0.18f);

        // 3. 时间刚刚好！通知游戏，播放整句变绿的成功波浪动画！
        onComplete?.Invoke();
    }
    
    
    
    /// <summary>
    /// 使用提示工具
    /// </summary>
    public void UseTips()
    {
        NotifyPlayerInteraction(); // 🌟 触发唤醒计时
        if (chessboardGrid.IsBlockInput || chessboardGrid.GameOver) return;

        // ★ 20261205：同一时间只允许一条道具演出（提示 / 火箭共用），避免连点叠流程。
        if (_toolFlowRunning)
        {
            return;
        }

        // if (GameDataManager.Instance.UserData.Gold < toolInfo.cost&&toolInfo.Count <= 0)
        // {
        //     ShopManager.shopManager.OpenDynamicStore();
        //     return;
        // }

        // 新手引导关（第 2 关）里提示灯是「免费」的：不校验数量、不扣道具（与 WT 一致）
        if (!IsHitsTutorialActive)
        {
            ToolInfo toolInfo = GameDataManager.Instance.UserData.toolInfo[102];
            if (toolInfo == null || toolInfo.count <= 0)
            {
                GetItemScreen.limitRewordType = LimitRewordType.Tipstool;
                SystemManager.Instance.ShowPanel(PanelType.GetItemScreen);
                return;
            }
            usetoolCount++;
            ChessStageController.Instance.RecordLevelPropUsed(false); // 埋点 props_used：灯泡
            ChessStageController.Instance.UseTipToolCount++;
            GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.Tipstool, -1, "关卡内使用",GetCurrentSelectedPhrase());
            InitToolUI();
        }
        
        chessboardGrid.IsBlockInput = true;
        EventDispatcher.instance.TriggerChangeTopRaycast(false);
        AudioManager.Instance.PlaySoundEffect("ItemUSe01");
        DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedUseTipWordTool,1);
        StartCoroutine(RunToolFlow(FlyHintEffect(chessboardGrid.selecteTile)));
        // 触发新手引导检查
        if (IsHitsTutorialActive)
        {
            BowlView hitBowl = puzzleTileTable.GridList
                .FirstOrDefault(bowl => bowl.letter == chessboardGrid.selecteTile.chesspiece.letter);
            HandleGamePlayCall(hitBowl!.gameObject, "UseTips");
        }
    }
    
    
    private IEnumerator FlyHintEffect(ChessView targetTile)
    {
        if (lightParticlePrefab == null) yield break;

        // 1. 在提示按钮的位置生成光效
        GameObject particle = _lightParticlePool.GetObject(transform);
        particle.transform.position = HitsBtn.transform.position;
        particle.transform.SetAsLastSibling(); // 放到最顶层
        // 🔥 解决“太小”的问题：初始设为0，瞬间放大到原来的 2.5倍 (倍数可根据你的预制体自己调)
        Vector3 targetScale = Vector3.one * 2.5f; 
        particle.transform.localScale = Vector3.zero;
        particle.transform.DOScale(targetScale, 0.2f).SetEase(Ease.OutBack);
        // 2. 计算动态距离和时长
        Vector3 startPos = particle.transform.position;
        Vector3 endPos = targetTile.transform.position;
        float duration = 0.5f;
        // 3. 生成贝塞尔弧线路径
        Vector3[] pathPoints = CreateBezierPath(startPos, endPos, 0.3f); // 150f是弧度，可以调大调小
        // 锁定屏幕防止飞行时玩家乱点
        EventDispatcher.instance.TriggerChangeTopRaycast(false);
        // 4. 沿着弧线飞行
        bool isFlying = true;
        particle.transform.DOPath(pathPoints, duration, PathType.Linear).SetEase(Ease.InOutSine).OnComplete(() =>
        {
            isFlying = false;
        });
        particle.transform.DOScale(Vector3.zero, 0.15f).SetDelay(duration - 0.15f);
        // 等待飞到目标
        yield return new WaitUntil(() => !isFlying);
        
        // 3. 到达目标！销毁粒子
        _lightParticlePool.ReturnObjectToPool(particle.GetComponent<PoolObject>());
        yield return StartCoroutine(chessboardGrid.ExecuteHintFillFlow(targetTile));
        
        EventDispatcher.instance.TriggerChangeTopRaycast(true);
        chessboardGrid.IsBlockInput = false;
    }
    /// <summary>
    /// 生成二阶贝塞尔曲线路径点 (完美适配任意分辨率和Canvas缩放)
    /// </summary>
    /// <param name="bendFactor">弯曲比例（0.2~0.5之间效果最好，正负代表向左/向右弯）</param>
    private Vector3[] CreateBezierPath(Vector3 start, Vector3 end, float bendFactor = 0.3f, int segments = 10)
    {
        Vector3[] path = new Vector3[segments + 1];
        Vector3 mid = (start + end) / 2f;
        
        // 1. 获取起点到终点的方向，并计算实际世界距离
        Vector3 dir = (end - start).normalized;
        float dist = Vector3.Distance(start, end);
        
        // 2. 计算出垂直于飞行方向的向量 (2D平面内的法线)
        Vector3 perpendicular = new Vector3(-dir.y, dir.x, 0); 
        
        // 3. 控制点：中点 + 垂直方向 * (总距离 * 弯曲比例)
        // 这样无论 UI 被缩放得多小，弧线永远是刚好鼓出去一截的完美状态！
        Vector3 controlPoint = mid + perpendicular * (dist * bendFactor);

        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            float u = 1 - t;
            path[i] = (u * u * start) + (2 * u * t * controlPoint) + (t * t * end);
        }
        return path;
    }
    /// <summary>
    /// 使用蝴蝶道具。
    ///
    /// bug76：蝴蝶已改为和灯泡（提示道具）一致的行为 ——「选一个空格，自动把正确字块填进去」，
    /// 不再像以前那样把随机几个格子「点亮（tip）」；
    /// 同时每关开局最多只用 1 只（<see cref="AppGameSettings.MaxButterfliesPerLevel"/>，以前是 2 只），
    /// 所以这里取消了「用完一只自动递归再用一只」的旧逻辑，一只蝴蝶只填一格。
    /// </summary>
    private void UseButterfly()
    {
        if (chessboardGrid == null || butterflyObj == null) return;

        // 用 TryGetValue：养成模式 / 老存档里可能没有 103 这个键，直接索引会 KeyNotFoundException
        ToolInfo toolInfo = null;
        GameDataManager.Instance.UserData.toolInfo.TryGetValue(103, out toolInfo);
        bool taskOpen = GameDataManager.Instance.UserData.butterflyTaskIsOpen;

        if ((toolInfo == null || toolInfo.count <= 0) && !taskOpen)
        {
            Debug.LogError("蝴蝶道具数据为空！");
            butterflyObj.GetComponent<RectTransform>().DOAnchorPosX(-300, 0.3f);
            return;
        }

        // 本关的蝴蝶次数已用完（bug76：每关最多 1 只）
        if (useButterflyCount <= 0)
        {
            LogButterfly("本关蝴蝶次数已用完，本次不使用");
            butterflyObj.GetComponent<RectTransform>().DOAnchorPosX(-300, 0.3f);
            return;
        }

        // 先找落点：与灯泡一致，优先填「当前选中的空格」，没选中就随机挑一个可填的空格；
        // 找不到可填的格子直接收手【不消耗道具、不扣本关次数】，避免旧代码里 selectView 为 null 时后面空引用
        ChessView targetTile = PickButterflyTargetTile();
        if (targetTile == null)
        {
            LogButterfly("没有可填入的空位，本次不使用蝴蝶（不消耗道具）");
            butterflyObj.GetComponent<RectTransform>().DOAnchorPosX(-300, 0.3f);
            EventDispatcher.instance.TriggerChangeTopRaycast(true);
            return;
        }

        if (!taskOpen)
        {
            GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.Butterfly, -1, "关卡内使用", targetTile.Answer);
        }

        DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedUseButterflyTool, 1);
        useButterflyCount--;

        // 取本次蝴蝶对应的特效对象（数量在进关时按 useButterflyCount 创建；复活补发时列表可能为空，做一次兜底）
        GameObject Effect_Butterfly = null;
        if (EffectButterFlays.Count > 0)
        {
            Effect_Butterfly = EffectButterFlays[Mathf.Clamp(useButterflyCount, 0, EffectButterFlays.Count - 1)];
        }

        Text counterText = butterflyObj.GetComponentInChildren<Text>();
        if (counterText != null) counterText.text = (useButterflyCount + 1).ToString();
        if (Effect_Butterfly != null) Effect_Butterfly.SetActive(false);

        if (useButterflyCount == 0)
            AudioManager.Instance.PlaySoundEffect("showButterfly");

        // 飞行期间锁输入，落点填字完成后再放开
        chessboardGrid.IsBlockInput = true;
        EventDispatcher.instance.TriggerChangeTopRaycast(false);

        RectTransform butterflyRect = butterflyObj.GetComponent<RectTransform>();
        butterflyRect.DOAnchorPosX(0, 0.3f).OnComplete(() =>
        {
            if (Effect_Butterfly == null)
            {
                // 没有特效对象也不影响功能：直接把字块填进去
                StartCoroutine(CoButterflyFillThenFlyBack(null, targetTile));
                return;
            }

            Vector3[] MovePoints = GetButterflyPath(butterflyObj.transform,
                targetTile.transform.position + new Vector3(3f, 0, 0));

            // 计数器动画（原有的「场上还剩几只」飘字流程，保持不变）
            Effect_Butterfly.transform.DOScale(new Vector3(50, 50, 50), 0.1f).OnComplete(() =>
            {
                Effect_Butterfly.transform.DOLocalRotate(Vector3.zero, 0f);
                Effect_Butterfly.gameObject.SetActive(true);
                if (counterText != null) counterText.text = useButterflyCount.ToString();

                Effect_Butterfly.transform.DOScale(new Vector3(50, 50, 50), 0.25f).OnComplete(() =>
                {
                    butterflyRect.DOAnchorPosX(-300, 0.3f);
                });
            });

            Effect_Butterfly.transform.DOPath(MovePoints, 1.2f).SetEase(Ease.Linear)
                .OnUpdate(() =>
                {
                    if (Effect_Butterfly != null && Effect_Butterfly.gameObject.activeInHierarchy)
                    {
                        chessboardGrid.CheckButterflyGoldDrop(Effect_Butterfly.transform.position);
                    }
                })
                .OnComplete(() =>
            {
                Effect_Butterfly.transform.DOLocalRotate(new Vector3(0f, 150f, 20f), 0f);
                Effect_Butterfly.transform.DOScale(new Vector3(40, 40, 40), 0.1f);

                Vector3 endWorld = targetTile.TileTransform.TransformPoint(targetTile.TileTransform.rect.center);
                Vector3 endLocal = Effect_Butterfly.transform.parent.InverseTransformPoint(endWorld);

                Effect_Butterfly.transform.DOLocalMove(endLocal, 0.85f).SetEase(Ease.Linear).OnComplete(() =>
                {
                    // ★ 蝴蝶落定 → 自动填入字块（与灯泡同一条填字流水线）
                    StartCoroutine(CoButterflyFillThenFlyBack(Effect_Butterfly, targetTile));
                });
            });
        });
    }

    /// <summary>
    /// 蝴蝶落点：优先「当前选中的空格」（与灯泡一致），选中的格子不合法时随机挑一个可填的空格。
    /// </summary>
    private ChessView PickButterflyTargetTile()
    {
        if (chessboardGrid == null) return null;

        ChessView selected = chessboardGrid.selecteTile;
        if (selected != null
            && selected.chesspiece != null
            && selected.CurrState != TileState.Success
            && selected.CurrState != TileState.Default)
        {
            return selected;
        }

        return chessboardGrid.GetRandomNoneNonTipChess();
    }

    /// <summary>
    /// 蝴蝶落到格子上后：自动把正确字块填进去，再把蝴蝶收回屏幕外，并恢复输入。
    /// </summary>
    private IEnumerator CoButterflyFillThenFlyBack(GameObject effectButterfly, ChessView targetTile)
    {
        yield return StartCoroutine(chessboardGrid.ExecuteHintFillFlow(targetTile));

        if (effectButterfly != null)
        {
            effectButterfly.transform.DOScale(new Vector3(40, 40, 40), 0.4f).OnComplete(() =>
            {
                effectButterfly.transform.DOLocalMoveY(1480, 0.7f);
                effectButterfly.transform.DOLocalMoveX(-300, 0.7f).SetEase(Ease.Linear).OnComplete(() =>
                {
                    effectButterfly.transform.localPosition = new Vector3(-300f, 0f, 0f);
                    effectButterfly.gameObject.SetActive(false);
                    effectButterfly.transform.DOLocalRotate(Vector3.zero, 0f);
                });
            });
        }

        if (butterflyObj != null)
            butterflyObj.GetComponent<RectTransform>().DOAnchorPosX(-300, 0.3f);

        chessboardGrid.IsBlockInput = false;
        EventDispatcher.instance.TriggerChangeTopRaycast(true);
        LogButterfly($"蝴蝶填入完成：目标格 ({targetTile.Row},{targetTile.Col})，本关剩余 {useButterflyCount}");
    }
    private Vector3[] GetButterflyPath(Transform starttrans, Vector3 endPos)
    {
        Vector3 butterflyEndPos = endPos;
        var midPos = (butterflyEndPos + starttrans.position) / 1.5f;
        var bezierMidPos = (midPos + starttrans.position) / 2; // + Vector3.right * 8;
        Vector3[] movePoints = CustomFlyInManager.Instance.CreatTwoBezierCurve(starttrans.position,butterflyEndPos,bezierMidPos).ToArray();
        return movePoints;
    }

    // ======================= 复活赠送的蝴蝶：立刻使用（bug47） =======================

    /// <summary>复活后自动使用蝴蝶时，要求棋盘上的空位（还没填字的格子）大于这个值</summary>
    private const int ReviveAutoUseButterflyMinEmpty = 5;

    /// <summary>等失败界面关闭的最长时间（秒），超时也照飞，避免卡在等待里</summary>
    private const float ReviveWaitPanelCloseTimeout = 1.5f;

    private Coroutine _reviveButterflyRoutine;

    /// <summary>
    /// 复活后（失败界面关闭后）如果场上空位 &gt; 5，立刻把蝴蝶飞出去提示一次。
    ///
    /// 背景（bug47）：进关时的「飞蝴蝶」只在 IsFirstEnterStage &amp;&amp; useButterflyCount &lt;= 2 时跑一次，
    /// 复活赠送的蝴蝶只是躺在背包里，玩家不点就一直不生效。
    ///
    /// 判定口径：
    ///  - 「场上空位」= 棋盘上还没填字的格子（TileState.None），和策划说的"空位"一致；
    ///  - 背包里没有蝴蝶（且不是蝴蝶养成模式）→ 不处理；
    ///  - 空位 ≤ 5 → 不处理（留给玩家，下次复活再说）；
    ///  - 每次复活只用 1 只（useButterflyCount 置 1），不会把背包里的全放完。
    ///
    /// 说明：不管是「金币复活 / 道具复活 / 广告复活 / 免费复活」，只要复活后背包里有蝴蝶、空位够，都会飞。
    /// （复活赠送的那只本来就是在这条链路上发放的，不区分来源更不容易漏。）
    /// 例外：叶子关不自动触发（蝴蝶撒币会与树叶叠图），复活附送的蝴蝶只送进背包、不生效。
    /// </summary>
    /// <param name="grantedThisRevive">本次复活是否刚赠送了蝴蝶（只用于日志）</param>
    public void TryAutoUseButterflyAfterRevive(bool grantedThisRevive = false)
    {
        // ★ 叶子关：复活附送的蝴蝶「只送不生效」—— 赠送已在 FailGameScreen.GrantFreeButterToolIfNeeded
        //   完成（道具进背包），这里不再自动飞出/消耗，避免蝴蝶撒币与树叶叠图；蝴蝶留待非叶子关使用。
        bool isLeafLevel = ChessStageController.Instance.CheckLeafMechanic(ChessStageController.Instance.CurrentStage, out _);
        if (isLeafLevel)
        {
            LogButterfly($"复活自动使用跳过：当前为叶子关，赠送的蝴蝶只送不生效（本次赠送={grantedThisRevive}）");
            return;
        }

        if (chessboardGrid == null || butterflyObj == null || butterflyPrefab == null)
        {
            Debug.LogWarning("[蝴蝶] 复活自动使用跳过：棋盘/蝴蝶节点/特效预制体未就绪 " +
                             $"(grid={(chessboardGrid != null)}, obj={(butterflyObj != null)}, prefab={(butterflyPrefab != null)})");
            return;
        }

        ToolInfo toolInfo = null;
        if (GameDataManager.Instance != null && GameDataManager.Instance.UserData != null)
            GameDataManager.Instance.UserData.toolInfo.TryGetValue(103, out toolInfo);

        int bagCount = toolInfo != null ? toolInfo.count : 0;
        bool taskOpen = GameDataManager.Instance.UserData.butterflyTaskIsOpen;

        int emptyCount = chessboardGrid.GetEmptySlotCount();
        int usableCount = chessboardGrid.GetNoneNonTipChessCount();

        LogButterfly($"复活自动使用检查：本次赠送={grantedThisRevive}, 背包={bagCount}, 养成模式={taskOpen}, " +
                     $"场上空位={emptyCount}（None+Check）, 可落点={usableCount}, 棋盘={chessboardGrid.GetTileStateSummary()}");

        if (bagCount <= 0 && !taskOpen)
        {
            LogButterfly("复活自动使用跳过：背包里没有蝴蝶道具");
            return;
        }

        if (emptyCount <= ReviveAutoUseButterflyMinEmpty)
        {
            LogButterfly($"复活自动使用跳过：场上空位={emptyCount}，未超过 {ReviveAutoUseButterflyMinEmpty}");
            return;
        }

        if (_reviveButterflyRoutine != null)
        {
            StopCoroutine(_reviveButterflyRoutine);
            _reviveButterflyRoutine = null;
        }

        _reviveButterflyRoutine = StartCoroutine(CoAutoUseButterflyAfterRevive(emptyCount));
    }

    private IEnumerator CoAutoUseButterflyAfterRevive(int emptyCount)
    {
        // 1. 等失败界面真正关掉（有关闭动画），否则蝴蝶会飞在弹窗后面看不见
        float waited = 0f;
        while (waited < ReviveWaitPanelCloseTimeout
               && SystemManager.Instance != null
               && SystemManager.Instance.PanelIsShowing(PanelType.FailGameScreen))
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        yield return null;                 // 让弹窗销毁/隐藏的那一帧先跑完
        yield return new WaitForSeconds(0.15f);

        // 2. 每次复活只用 1 只（useButterflyCount 是"本关还能用几只"，进关快照里没有复活赠送的这只）
        useButterflyCount = 1;

        // 特效对象池里没有就补上（进关时数量为 0 的话列表是空的）
        while (EffectButterFlays.Count < useButterflyCount)
        {
            GameObject effectButt = Instantiate(butterflyPrefab, butterflyObj.transform.parent);
            EffectButterFlays.Add(effectButt);
        }

        LogButterfly($"复活后场上空位={emptyCount} > {ReviveAutoUseButterflyMinEmpty}，自动使用蝴蝶 x1");

        CanvasGroup gameCanvas = GameBase != null ? GameBase.GetComponent<CanvasGroup>() : null;
        if (gameCanvas != null) gameCanvas.blocksRaycasts = false;
        EventDispatcher.instance.TriggerChangeTopRaycast(false);

        yield return new WaitForSeconds(0.2f);

        // 3. 飞出去（UseButterfly 内部找不到落点会自己收手、不扣道具）
        UseButterfly();

        // UseButterfly 内部是 DOTween 逐段动画，等它飞完再恢复点击（与进关流程的 1.2s 保持一致）
        yield return new WaitForSeconds(1.6f);
        if (gameCanvas != null) gameCanvas.blocksRaycasts = true;

        _reviveButterflyRoutine = null;
    }

    private static void LogButterfly(string msg)
    {
        Debug.Log($"[蝴蝶] {msg}");
    }
}
