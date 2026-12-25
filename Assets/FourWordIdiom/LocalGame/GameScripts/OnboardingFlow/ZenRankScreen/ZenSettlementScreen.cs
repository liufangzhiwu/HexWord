using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using Sequence = DG.Tweening.Sequence;

public class ZenRewardData
{
    public int Id;     // 奖励项id
    public int State;  // 所属段位
    public int Rank;   // 排名
    public Dictionary<int, int> rewards;   // {0,100}{1,20} 奖励列表, 键是奖品id,值是奖品数量
}
public class ZenSettlementScreen : UIWindow
{
    [Header("步骤1, 展示段位")]
    [SerializeField] private CanvasGroup step1CanvasGroup;
    [SerializeField] private Text step1TitleText;
    [SerializeField] private Text step1RankDescText;
    [SerializeField] private Image step1LotusImage;
    [SerializeField] private Text step1LevelTagText;
    [SerializeField] private Text step1ContinueText;

    [Header("步骤2, 展示奖励")]
    [SerializeField] private CanvasGroup step2CanvasGroup;
    [SerializeField] private Transform rewardChestIcon;  // 🌟 动画目标1：顶部的宝箱/金币图标
    [SerializeField] private Text step2CoinText;
    [Header("奖励生成区域")]
    [SerializeField] private Transform rewardsContainer; // 🌟 动画目标2：下方的奖励列表容器
    [SerializeField] private GameObject rewardTemplate;  // 🌟 将容器里的第一个子物体拖给这个变量！
    [SerializeField] private Transform wordAppear;  // 粒子
    
    [Header("交互控件")]
    [SerializeField] private Button nextBtn;
    
    // 步骤1那个盖满全屏的「继续」按钮（挂在 step1CanvasGroup 上），缓存起来避免每帧 GetComponent
    private Button _step1Btn;

    // 缓存当前需要发放的奖励
    private Dictionary<int, int> currentRewards;
    private int currentRank;
    private string targetLevelName;
    private string currentSettlementType; // 🌟 缓存当前的结算类型(up, down, keep)
    
    private bool hasGrantedRewards = false; // 防连点保护
    private bool isAnimating = false;
    private int currentStep = 1;
    // 👇 新增一个变量缓存旧段位
    private string cachedOldLevelCode;
    
    protected override void Awake()
    {
        base.Awake();
        _step1Btn = step1CanvasGroup != null ? step1CanvasGroup.GetComponent<Button>() : null;
        // ★ 预制体里 WordAppear 还没挂到字段上（序列化数据缺失，运行时为 null），按路径兜底查找
        if (wordAppear == null)
        {
            Transform t = step2CanvasGroup != null ? step2CanvasGroup.transform.Find("WordAppear") : null;
            if (t == null) t = transform.Find("Stage2Panel/WordAppear");
            if (t != null) wordAppear = t;
        }
    }

    // Start is called before the first frame update
    void Start()
    {
        nextBtn.AddVibraClickAction(OnNextButtonClicked);
        if (_step1Btn != null) _step1Btn.AddVibraClickAction(OnNextButtonClicked);
        // 初始隐藏模板
        if (rewardTemplate != null) rewardTemplate.SetActive(false);
        
    }

    protected override void OnEnable()
    {
        base.OnEnable();
    
        step1CanvasGroup.gameObject.SetActive(false);
        step2CanvasGroup.gameObject.SetActive(false);
        isAnimating = false;
        hasGrantedRewards = false;
        // ★ 面板可能是复用的实例，上一次失败留下的 interactable=false 必须复位，
        //   否则下一次打开整块界面点不动。
        SetButtonsInteractable(true);
    }

    /// <summary>
    /// 统一开关「继续 / 领取」的点击能力。
    /// ★ 动画期间只把按钮设为不可交互，而不是靠 isAnimating 在回调里 return——
    ///   后者玩家能看到按钮、能听到点击音效、按钮还会缩一下，但业务被拦掉，主观上就是「点了没反应」。
    /// </summary>
    private void SetButtonsInteractable(bool value)
    {
        if (nextBtn != null) nextBtn.interactable = value;
        if (_step1Btn != null) _step1Btn.interactable = value;
    }

    /// <summary>
    /// 外部调用：打开结算界面并传入奖励数据, 
    /// </summary>
    public void ShowSettlement(int rank, Dictionary<int, int> rewards, string oldLevel, string nextLevel, string settlementType)
    {
        currentRank = rank;
        currentRewards = rewards;
        cachedOldLevelCode = oldLevel; // 缓存传进来的旧段位 (比如 "ZenState01")
        targetLevelName = nextLevel; // 缓存传进来的新段位名称
        currentSettlementType = settlementType; // 记录结算状态
        currentStep = 1;
        RefreshWordAppear(); // ★ 先按本次段位/奖励复位粒子，避免沿用上一次结算的显隐状态
        StartCoroutine(PlayStep1Anim());
        
    }
    // ==========================================
    // 🎬 动画序列 2：过渡淡出 -> 升段提示 -> 新段位徽章
    // ==========================================
    private IEnumerator PlayStep1Anim()
    {
        isAnimating = true; // 上锁
        SetButtonsInteractable(false);
        step1CanvasGroup.gameObject.SetActive(true);
        step1CanvasGroup.alpha = 0;
        step1CanvasGroup.DOFade(1, 0.3f); 
        
        step1ContinueText.text = MultilingualManager.Instance.GetString("ClickContinue");
        step1TitleText.text = MultilingualManager.Instance.GetString("ZenRankingEnd");
        // 获取多语言的旧段位名称和新段位名称
        string oldLevelName = MultilingualManager.Instance.GetString(cachedOldLevelCode) ?? cachedOldLevelCode;
        string newLevelName = MultilingualManager.Instance.GetString(targetLevelName) ?? targetLevelName;
        
        // 👇=== 2. 核心文案逻辑：判断是否有排名 ===👇
        if (currentRank > 0)
        {
            // 有排名的正常情况
            string desc = "";
            if (currentSettlementType == "up") desc = MultilingualManager.Instance.GetString("ZenRise");
            else if (currentSettlementType == "down") desc = MultilingualManager.Instance.GetString("ZenDecline");
            else desc = MultilingualManager.Instance.GetString("ZenHold");
            
            // 格式化输出：例如 "你在【枯淡界】排名第5，成功晋级！"
            step1RankDescText.text = string.Format(desc, currentRank, newLevelName);
        }
        else
        {
            // 没有排名的缺席/降级情况 (请确保在多语言表中配置 "ZenUnranked" 字段)
            // 中文配表参考："您上期在【{0}】中未上榜，段位下降！"
            string unrankedDesc = MultilingualManager.Instance.GetString("ZenDecline2");
            if (unrankedDesc == "ZenDecline2")
            {
                unrankedDesc = "您上期在【{0}】中未上榜，段位下降至【{1}】！";
            }
            step1RankDescText.text = string.Format(unrankedDesc, oldLevelName, newLevelName);
        }
        
        step1LevelTagText.text = newLevelName;
        string zenLevel = UIUtilities.ExtractNumber(GameDataManager.Instance.UserData.Zenlevel);
        step1LotusImage.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("lotus_p"+zenLevel);
        
        // 初始状态：升段提示 和 实际段位 都隐藏
        // 开始编排步骤2动画
        Sequence seq = DOTween.Sequence();
        // 弹出 "跃升境界!" 提示字样
        seq.Append(step1RankDescText.transform.DOScale(1f, 0.4f).SetEase(Ease.OutBack));
        //   砸出真实的新段位徽章/文本
        seq.Append(step1LevelTagText.transform.parent.DOScale(1f, 0.5f).SetEase(Ease.OutBack));
        seq.AppendInterval(0.8f);
        yield return WaitSequence(seq, 5f, "PlayStep1Anim");
        SetButtonsInteractable(true);
        isAnimating = false; // 解锁，允许玩家点继续以关闭界面
    }

    // ==========================================
    // 🎬 动画序列 1：宝箱先出 -> 列表弹出
    // ==========================================
    private IEnumerator PlayStep2Anim()
    {
        isAnimating = true; // 上锁防点击
        // ★ 「领取」按钮只要一显示就不可点，等动画播完再放开。
        //   以前是按钮 t≈0.3s 就可见、但要到 t≈1.25s 才解除 isAnimating，
        //   中间近 1 秒「看得见、点得着、但被 return 掉」，玩家必踩。
        SetButtonsInteractable(false);
        bool hasRewards = currentRewards != null && currentRewards.Count > 0;
        if (!hasRewards)
        {
            SetButtonsInteractable(true);
            OnClose();
            yield break;
        }
        step1CanvasGroup.DOFade(0, 0.3f); // 淡出步骤1
        yield return new WaitForSeconds(0.3f);
        step1CanvasGroup.gameObject.SetActive(false);
        step2CanvasGroup.gameObject.SetActive(true);
        nextBtn.GetComponentInChildren<Text>().text = MultilingualManager.Instance.GetString("ADPopReceive");
        // 1. 设置宝箱ICON数据
        SetRankIcon(currentRank);
        RefreshWordAppear(); // ★ 顶部是宝箱时藏掉 WordAppear 粒子，避免和宝箱叠在一起穿帮
        bool onlyHasGold = currentRewards.Count == 1 && currentRewards.ContainsKey(0);
        if (onlyHasGold)
        {
            step2CoinText.text = "× " +currentRewards[0].ToString();
            step2CoinText.gameObject.SetActive(true);
            rewardsContainer.gameObject.SetActive(false);
        }
        else
        {
            rewardsContainer.gameObject.SetActive(true);
            step2CoinText.gameObject.SetActive(false);
            // 2. 清理并生成新奖励列表
            foreach (Transform child in rewardsContainer)
            {
                if (child.gameObject != rewardTemplate) Destroy(child.gameObject);
            }
            foreach (var kvp in currentRewards)
            {
                GameObject itemObj = Instantiate(rewardTemplate, rewardsContainer);
                itemObj.SetActive(true);
                Image icon = itemObj.transform.GetChild(0).GetComponent<Image>();
                icon.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("give_"+kvp.Key);
                icon.SetNativeSize();
                itemObj.GetComponentInChildren<Text>().text = "× " + kvp.Value;
            }
        }
        step2CanvasGroup.alpha = 1;
        currentStep = 2; // 正式进入步骤2
        
        // 初始状态：把宝箱和列表都缩小到看不见
        // rewardChestIcon.localScale = Vector3.zero;
        rewardsContainer.localScale = Vector3.zero;
        // 使用 Sequence 编排动画
        Sequence seq = DOTween.Sequence();
        // 1. 宝箱“咚”地弹出来 (OutBack带一点回弹效果非常生动)
        seq.Append(rewardChestIcon.DOScale(1f, 0.4f).SetEase(Ease.OutBack));
        // 2. 停顿 0.15 秒，营造期待感
        seq.AppendInterval(0.15f);
        // 3. 奖励列表整体弹出来
        seq.Append(rewardsContainer.DOScale(1f, 0.4f).SetEase(Ease.OutBack));
        // 等待整个序列播完
        yield return WaitSequence(seq, 5f, "PlayStep2Anim");
        // ★ 动画真正播完（或超时兜底）之后才让按钮可点，与「可见」同步
        SetButtonsInteractable(true);
        isAnimating = false; // 解锁，允许玩家点继续
    }
   
    // ==========================================
    // 👆 按钮点击统筹
    // ==========================================
    private void OnNextButtonClicked()
    {
        if (isAnimating) return; // 动画期间绝对禁止点击！

        if (currentStep == 1)
        {
            bool hasRewards = currentRewards != null && currentRewards.Count > 0;
            if (hasRewards)
            {
                // 有奖励，进入展示奖励宝箱阶段
                StartCoroutine(PlayStep2Anim());
            }
            else
            {
                // 没奖励（比如未上榜降级），跳过步骤2，直接执行发放并关闭
                StartCoroutine(GrantAndCloseRoutine());
            }
        }
        else if (currentStep == 2)
        {
            // 在步骤 2 等待完毕时点击，关闭界面
            StartCoroutine(GrantAndCloseRoutine());
        }
    }
    /// <summary>
    /// 侧滑返回：等价于点「继续 / 领取」按钮，而不是把面板关掉。
    /// 领取奖励、上报服务器、清缓存这些副作用全在按钮流程里，侧滑必须复用它，
    /// 否则玩家一滑就跳过领奖（或关掉下层 ZenRankScreen 造成状态错位）。
    /// 动画播放期间与点按钮一致：忽略本次操作。
    /// </summary>
    public void AdvanceFromBackGesture()
    {
        if (isAnimating)
        {
            Debug.Log("[BackGesture] 段位结算动画中，侧滑忽略（等价于按钮不可点）");
            return;
        }
        OnNextButtonClicked();
    }

    // 🌟 专用于不展示第二阶段时，等待金币飞完直接关闭界面
    private IEnumerator GrantAndCloseRoutine()
    {
        // ★ 幂等：同一笔奖励只允许发起一次请求。
        //   以前 hasGrantedRewards 只写不读（写在 PlayStep2Anim 里），等于没有防重。
        if (hasGrantedRewards)
        {
            Debug.LogWarning("[ZenSettle] 领奖请求已发起过，忽略重复点击");
            yield break;
        }
        hasGrantedRewards = true;

        isAnimating = true; // 锁定点击
        SetButtonsInteractable(false);

        bool isRequestDone = false;
        bool isSuccess = false;
        yield return APIGateway.Instance.LeaderboardApi.ClaimZenReward((res) =>
        {
            if (res != null && res.status == "success")
            {
                // 服务器确认发放成功，拿到最新的真实段位
                GameDataManager.Instance.UserData.Zenlevel = res.new_level;
                
                // 🌟 核心状态切换：踢出榜单，准备重新匹配
                // ★ bug113：这里清的是"本季参赛态"，不能连带把"功能已解锁"一起清掉，
                //   否则老用户（进度还没到 26 关）结算领奖后首页入口直接消失、再也点不进来。
                GameDataManager.Instance.UserData.zenRankUnlocked = true;
                GameDataManager.Instance.UserData.isJoinedZenRank = false; 
                ZenRankManager.Instance.ClearRankCache();
                isSuccess = true;
            }
            else
            {
                Debug.LogError("服务器领奖确认失败！");
            }
            isRequestDone = true;
        });
        // 等网络请求返回（★ 带真实时间超时：请求回调彻底丢失时不会把整块界面锁死）
        yield return WaitUntilOrTimeout(() => isRequestDone, 10f, "ClaimZenReward");
        if (!isRequestDone) isSuccess = false; // 超时按失败处理

        if (isSuccess)
        {
            // 2. 🌟 服务器点头了，本地才真正开始发资产、飞金币！
            yield return StartCoroutine(GrantLocalRewardsRoutine());
            
            // 3. 关闭结算面板
            OnClose();
        }
        else
        {
            // 如果请求失败（比如断网），解锁界面让玩家重试
            if (nextBtn != null) 
                nextBtn.GetComponentInChildren<Text>().text = "网络异常，点击重试";

            // ★ 以前这里只改文案，isAnimating 仍然为 true，而且 2.5s 后还会自动 OnClose——
            //   玩家既点不动重试，奖励也没到账。现在真正解锁，等玩家自己再点一次。
            hasGrantedRewards = false;
            isAnimating = false;
            SetButtonsInteractable(true);
            yield break;
        }
       
    }
    private IEnumerator ShowHeaderSection()
    {
        if (!SystemManager.Instance.PanelIsShowing(PanelType.HeaderSection))
        {
            SystemManager.Instance.ShowPanel(PanelType.HeaderSection);
        }
        yield return new WaitForSeconds(0.1f);
        // ★ 处于 ChessFinishView 界面弹出的段位结算，升级(up)时不隐藏 HeaderSection.Gap：
        //   TriggerUpdateLayerCoin 第 4 参 showgap 传 true，令 HeaderSection.UpdateCoinLayer
        //   的 isshowGap = !istop || shoGap 恒为 true；其余场景沿用原口径(false)。
        bool keepGap = currentSettlementType == "up"
                       && SystemManager.Instance.PanelIsShowing(PanelType.ChessFinishView);
        EventDispatcher.instance.TriggerUpdateLayerCoin(true, false, false, keepGap);
    }
    private IEnumerator GrantLocalRewardsRoutine()
    {
        if (currentRewards != null && currentRewards.Count > 0)
        {
            
            int gold = 0;
            foreach (var kvp in currentRewards)
            {
                int itemId = kvp.Key;
                int count = kvp.Value;

                if (itemId == 0) gold += count;
                else
                {
                    LimitRewordType toolType = ConvertIdToToolType(itemId);
                    GameDataManager.Instance.UserData.UpdateTool(toolType, count, "排行榜赛季结算");
                }
            }
            if (gold > 0)
            {
                yield return ShowHeaderSection();
                bool flyFinished = false; // 标记动画是否结束
                bool goldGranted = false; // ★ 加币只能发生一次（回调正常 / 超时兜底 二选一）

                Action grantGold = () =>
                {
                    if (goldGranted) return;
                    goldGranted = true;
                    GameDataManager.Instance.UserData.UpdateGold(gold, true, true, "排行榜赛季结算");
                    GameDataManager.Instance.CommitGameData();
                    flyFinished = true; // 动画播完，标记完成！
                };

                CustomFlyInManager.Instance.FlyInGold(rewardChestIcon, grantGold);

                // 🌟 等飞金币动画结束。★ 带超时兜底：tween 被 Kill / 协程被打断时回调不会来，
                //   以前会永久挂起，结算面板再也关不掉，而且金币实际没加。
                yield return WaitUntilOrTimeout(() => flyFinished, 6f, "FlyInGold");
                if (!flyFinished) grantGold(); // 超时：直接补发，保证资产一定到账
            }
        }
    }
    
    private void SetRankIcon(int rank)
    {
        switch (rank)
        {
            case 1: rewardChestIcon.GetComponent<Image>().sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("give_coin_1"); break;
            case 2: rewardChestIcon.GetComponent<Image>().sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("give_coin_2"); break;
            case 3: rewardChestIcon.GetComponent<Image>().sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("give_coin_3"); break;
            default: rewardChestIcon.GetComponent<Image>().sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("give_coin_0"); break;
        }
        rewardChestIcon.GetComponent<Image>().SetNativeSize();
    }

    /// <summary>
    /// WordAppear 是第二步「恭喜获得」的装饰粒子，顶部大图是宝箱时叠在一起会穿帮 —— 发宝箱时把它藏掉。
    /// 每次进结算都显式设置一次（面板实例会被复用），避免上一次隐藏/显示的状态残留到下一次。
    /// </summary>
    private void RefreshWordAppear()
    {
        if (wordAppear == null) return;

        wordAppear.gameObject.SetActive(!HasChestReward());
    }

    /// <summary>
    /// 本次结算顶部大图是否为宝箱：段位榜前 3 名用的是宝箱图（give_coin_1~3），4 名及以后是金币堆（give_coin_0）。
    /// 兜底再看奖励里有没有金银铜奖牌（16/17/18），与月榜结算（OverallSettlementScreen）保持同一口径。
    /// </summary>
    private bool HasChestReward()
    {
        if (currentRank >= 1 && currentRank <= 3) return true;

        if (currentRewards != null &&
            (currentRewards.ContainsKey(16) || currentRewards.ContainsKey(17) || currentRewards.ContainsKey(18)))
        {
            return true;
        }
        return false;
    }
    
    /// <summary>
    /// 辅助方法：将配置表里的数字 ID 转换为对应的道具枚举
    /// </summary>
    private LimitRewordType ConvertIdToToolType(int id)
    {
        return id switch
        {
            3 => LimitRewordType.AutoComplete,     // 重置
            2 => LimitRewordType.Tipstool,      // 提示
            1 => LimitRewordType.Butterfly,     // 蝴蝶
            4 => LimitRewordType.AutoComplete,  // 自动拼字
            _ => default
        };
    }
    private Sprite SelectItemIcon(int itemId)
    {
        Sprite sprite = null;
        switch (itemId)
        {
            case 0:
                sprite =  AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("gold");
                break;
            case 1:
                sprite =  AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("UI_Icon_Butterfly");
                break;
            case 2:
                sprite =  AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("Tips");
                break;
        }

        return sprite;
    }

    /// <summary>
    /// 等待 DOTween 序列播完，带真实时间超时兜底。
    /// ★ 不能用 seq.WaitForCompletion()：tween 被 Kill 时 OnComplete 不会触发（只有 OnKill），
    ///   一旦被外部打断就会永久挂起，isAnimating 永远为 true，整个界面彻底点不动。
    /// </summary>
    private IEnumerator WaitSequence(Sequence seq, float timeoutSeconds, string tag)
    {
        if (seq == null) yield break;

        bool completed = false;
        seq.OnComplete(() => completed = true);
        seq.OnKill(() => completed = true);

        bool seenActive = seq.IsActive() || seq.IsPlaying();
        float start = Time.realtimeSinceStartup;

        while (!completed)
        {
            bool active = seq.IsActive() || seq.IsPlaying();
            if (active) seenActive = true;
            else if (seenActive) break; // 自然结束

            if (Time.realtimeSinceStartup - start >= timeoutSeconds)
            {
                Debug.LogError($"[ZenSettle] 动画等待超时 {timeoutSeconds}s: {tag}");
                break;
            }
            yield return null;
        }
    }

    /// <summary>
    /// 等待条件成立，带真实时间超时。
    /// 用 Time.realtimeSinceStartup 计时，不受 Time.timeScale 影响（广告暂停时 timeScale=0 也能正常超时）。
    /// </summary>
    private IEnumerator WaitUntilOrTimeout(Func<bool> condition, float timeoutSeconds, string tag)
    {
        if (condition == null) yield break;

        float start = Time.realtimeSinceStartup;
        while (!condition())
        {
            if (Time.realtimeSinceStartup - start >= timeoutSeconds)
            {
                Debug.LogError($"[ZenSettle] 等待超时 {timeoutSeconds}s: {tag}");
                yield break;
            }
            yield return null;
        }
    }

    private void OnClose()
    {
        isAnimating = false;
        SystemManager.Instance.HidePanel(PanelType.ZenSettlementScreen);
        // SystemManager.Instance.HidePanel(PanelType.ZenSettlementScreen, true, () =>
        // {
        //     SystemManager.Instance.ShowPanel(PanelType.ZenRankStartScreen);
        // });
    }
    protected override void OnDisable()
    {
        EventDispatcher.instance.TriggerUpdateLayerCoin(false,true,false);
        if (SystemManager.Instance.PanelIsShowing(PanelType.ZenRankScreen))
        {
            SystemManager.Instance.HidePanel(PanelType.HeaderSection);
        }
     
        base.OnDisable();
    }
}
