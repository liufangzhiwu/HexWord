using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using Spine.Unity;
using UnityEngine;
using UnityEngine.UI;

public class MatchSuccess : UIWindow, IBackGestureClosePanel
{        
    [SerializeField] private Button closeBtn; // 关闭按钮
    [SerializeField] private Text wordtips;
    [SerializeField] private Image titleImage; 
    [SerializeField] private Transform boxImageParent;
    //[SerializeField] private Image closeboxImage;
    [SerializeField] private Image awardIconprofab; 
    [SerializeField] private Transform awarditemParent; 
    // 修正私有字段命名
    private GameObject _boxSpine; 
    private ObjectPool _objectPool; // 对象池实例
    private Transform awardObj;

    // 修正私有字段命名
    private List<Transform> _awardobjs = new List<Transform>();
    private List<List<int>> _awards = new List<List<int>>();

    // 关闭流程防重入（按钮连点 / 侧滑与按钮同时到达）
    private bool _closing;
    private bool _hasGold;
    // 本局金币奖励总额：金币先入账但不刷顶栏数字，等金币飞入到达后再一次性刷新，
    // 避免「打开结算时数字先滚一次 + 点领取金币再飞一次」被看成两段金币动效
    private int _goldReward;

    protected void Start()
    {
        // 初始化对象池
        _objectPool = new ObjectPool(awardIconprofab.gameObject, ObjectPool.CreatePoolContainer(transform, "RewardItemPool"));
        InitButton();
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        _closing = false; // 界面复用时重置防重入标记
        _goldReward = 0;
        _hasGold = false;
        InitUI();
        StartCoroutine(PlayBoxSpineAnim());
        DailyTaskManager.Instance.UpdateTaskProgress(TaskEvent.NeedWinMatch, 1);
        AudioManager.Instance.PlaySoundEffect("ShowUI");
        
        AchievementManager.Instance.AddAvatarFrameItems(AvatarUnlockType.FishMatch,GameDataManager.Instance.FishUserSave.rank);
    }

    IEnumerator PlayBoxSpineAnim()
    {
        // 移除未使用的初始化值
        GameObject fispine;
        string spinePath = "Effect_FishBox01";
        // 修正局部变量命名
        Vector3 startVector = FishInfoController.Instance.dashparent.threeBoxImage.transform.position;
        switch (GameDataManager.Instance.FishUserSave.rank)
        {
            case 1:
                spinePath = "Effect_FishBox01";
                startVector = FishInfoController.Instance.dashparent.oneBoxImage.transform.position;
                break;
            case 2:
                spinePath = "Effect_FishBox02";
                startVector = FishInfoController.Instance.dashparent.twoBoxImage.transform.position;
                break;
            case 3:
                spinePath = "Effect_FishBox03";
                startVector = FishInfoController.Instance.dashparent.threeBoxImage.transform.position;
                break;
        }

        fispine = Resources.Load<GameObject>(spinePath);
        _boxSpine = Instantiate(fispine);
        
        _boxSpine.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
        _boxSpine.transform.position = startVector;
        _boxSpine.gameObject.SetActive(true);
        AudioManager.Instance.PlaySoundEffect("FishBoxFly");
        _boxSpine.GetComponent<SkeletonAnimation>().AnimationState.SetAnimation(0, "out", false);
        _boxSpine.GetComponent<SkeletonAnimation>().DOPlay();
        _boxSpine.transform.DOScale(new Vector3(0.7f, 0.7f, 0.7f), 0.8f);
        yield return new WaitForSeconds(0.4f);
        _boxSpine.GetComponent<SkeletonAnimation>().AnimationState.SetAnimation(0, "idle01", true);
        _boxSpine.GetComponent<SkeletonAnimation>().DOPlay();
        yield return new WaitForSeconds(0.1f);
        _boxSpine.gameObject.SetActive(false);
        _boxSpine.transform.localScale = new Vector3(0.7f, 0.7f, 0.7f) ;
        CustomFlyInManager.Instance.FlyIn(_boxSpine.transform,boxImageParent.transform,_boxSpine, () =>
        {
            _boxSpine.gameObject.SetActive(true);
            _boxSpine.transform.SetParent(boxImageParent);
            _boxSpine.transform.localScale = new Vector3(100, 100, 100);
            _boxSpine.transform.localPosition = Vector3.zero;
        },0.5f);
        yield return new WaitForSeconds(0.5f);
        _boxSpine.GetComponent<SkeletonAnimation>().AnimationState.SetAnimation(0, "end", false);
        _boxSpine.GetComponent<SkeletonAnimation>().DOPlay();
        yield return new WaitForSeconds(0.5f);
        AudioManager.Instance.PlaySoundEffect("FishBoxOpen");
        yield return new WaitForSeconds(0.5f);
        _boxSpine.GetComponent<SkeletonAnimation>().AnimationState.SetAnimation(0, "idle02", true);
        _boxSpine.GetComponent<SkeletonAnimation>().DOPlay();
    }

    private void InitUI()
    {
        closeBtn.GetComponentInChildren<Text>().text = MultilingualManager.Instance.GetString("ADPopReceive");

        // ★ 按轮次的结算文案（MatchLanguage.csv）：
        //   晋级 → UpTitle1「恭喜晋级」/ 第4轮夺冠 → UpTitle2「挑战成功」+ CompleteChallenge；
        //   未晋级 → DownTitle{round} + DownText{round}（含「你获得了第 N 名」）。
        bool qualified = FishInfoController.Instance.IsQualified(GameDataManager.Instance.FishUserSave.rank);
        wordtips.text = FishInfoController.Instance.GetSettleText(qualified, GameDataManager.Instance.FishUserSave.rank);
        // 两行文案（标题 + 名次/鼓励语）长度不固定，prefab 是固定字号 → 开自适应当底
        UIUtilities.EnableBestFit(wordtips);

        // 浅拷贝：下面会追加"鼓励莲花分"，不能污染配置里的奖励列表
        _awards = new List<List<int>>(FishInfoController.Instance.GetAwardItems() ?? new List<List<int>>());

        // 鼓励奖励：所有参与者都有（若干莲花分，见竞速奖励表）
        int encourageZen = FishInfoController.Instance.GetEncourageZen();
        if (encourageZen > 0)
            _awards.Add(new List<int> { (int)LimitRewordType.ZenScore, encourageZen });

        GetAwardValue();

        StartCoroutine(PlayAwardAnim());
    }

    /// <summary>
    /// 竞速奖励表 MatchConfig 的「商品种类」口径里 15 = 闹钟（复活）。
    /// ★ 游戏内枚举 <see cref="LimitRewordType"/> 里 15 是 HeadIcon、复活是 ReStartTool(8)，
    ///   两套 id 只有这一个不一致，所以配置值不能直接强转，必须先过 <see cref="ToGameRewardType"/>。
    ///   （其余口径与枚举一致：0 金币 / 1 蝴蝶 / 2 提示 / 3 火箭 / 4 5min双倍 / 5 15min双倍 /
    ///     11 蝶蛹 / 12 禅意值 / 13 金箔 / 14 红心）
    /// </summary>
    private const int TableTypeRestart = 15;

    private static LimitRewordType ToGameRewardType(int tableType)
    {
        return tableType == TableTypeRestart ? LimitRewordType.ReStartTool : (LimitRewordType)tableType;
    }

    private void GetAwardValue()
    {
        foreach (var award in _awards)
        {
            LimitRewordType type = ToGameRewardType(award[0]);
            string message = "竞速获得";
            switch (type)
            {
                case LimitRewordType.Coins:
                    // ★ 只入账、不刷 UI：顶栏数字留到金币飞入到达后再刷新（见 RefreshGoldUIAfterFlyIn）。
                    //   原来是 UpdateGold(count, isanim:true, updateui:true)，界面一打开数字就先滚一遍，
                    //   点「领取」金币再飞一遍，观感上就是「两段金币飞入」。
                    _goldReward += award[1];
                    GameDataManager.Instance.UserData.UpdateGold(award[1], false, false, message);
                    break;
                case LimitRewordType.Butterfly:
                    GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.Butterfly, award[1],message);
                    break;
                case LimitRewordType.Tipstool:
                    GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.Tipstool, award[1],message);
                    break;
                case LimitRewordType.AutoComplete:
                    GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.AutoComplete, award[1],message);
                    break;
                case LimitRewordType.ReStartTool:
                    GameDataManager.Instance.UserData.UpdateTool(LimitRewordType.ReStartTool, award[1],message);
                    break;
                case LimitRewordType.ZenScore:
                    // ★ 新配置：竞速奖励含莲花分，计入当前开启的莲心榜（与关卡内莲花分同一口径）
                    GameDataManager.Instance.UserData.zenCount += award[1];
                    GameDataManager.Instance.UserData.overallZenScore += award[1];
                    break;
                default:
                    Debug.LogWarning($"[MatchSuccess] 未处理的竞速奖励类型 {(int)type}（表口径 {award[0]}，数量 {award[1]}），已跳过发放");
                    break;
            }
        }
    }

    /// <summary>
    /// 播放奖励动画
    /// </summary>
    /// <returns></returns>
    private IEnumerator PlayAwardAnim()
    {
        yield return new WaitForSeconds(0.01f);
        _hasGold = false;
        foreach (var award in _awards)
        {
            LimitRewordType type = ToGameRewardType(award[0]);
            // 修正局部变量命名
            Transform awarditem = _objectPool.GetObject<Transform>(awarditemParent);
            awarditem.transform.localScale = Vector3.zero;
            awarditem.transform.position = boxImageParent.transform.position;
            
            Image awardIcon = awarditem.GetComponent<Image>();
            Text count = awarditem.GetComponentInChildren<Text>();
            count.text = award[1].ToString();
            switch (type)
            {
                case LimitRewordType.Coins:
                    awardIcon.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("Coin2");
                    awardObj=awarditem;
                    _hasGold=true;
                    break;
                case LimitRewordType.Butterfly:
                    awardIcon.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("Butterfly");
                    if (awardIcon.sprite == null) awardIcon.sprite = AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas("UI_Icon_Butterfly");
                    break;
                case LimitRewordType.Tipstool:
                    awardIcon.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("Tips");
                    if (awardIcon.sprite == null) awardIcon.sprite = AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas("UI_Icon_tip");
                    break;
                case LimitRewordType.AutoComplete:
                    // 火箭（自动完成本关）：图集名 rocket（与 AwardScreen / AdsFailScreen 一致）。
                    //   原来这里取的是 "Reset"（复位图标），与复活道具的图标撞了。
                    awardIcon.sprite = AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas("rocket");
                    if (awardIcon.sprite == null) awardIcon.sprite = AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas("Coin2");
                    break;
                case LimitRewordType.ZenScore:
                    // 莲花分图标在 OnboardingFlow 图集（不在默认 UI_Universal，原来取不到会回落金币）；
                    //   兜底顺序：OnboardingFlow/Lotus_Light → UI_Universal/lotus_icon → 金币图标
                    Sprite lotus = AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas("Lotus_Light", "OnboardingFlow");
                    if (lotus == null) lotus = AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas("lotus_icon");
                    if (lotus == null) lotus = AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas("Coin2");
                    awardIcon.sprite = lotus;
                    break;
                case LimitRewordType.ReStartTool:
                    // 复活道具（闹钟）图标：UI_Universal 里的 UI_Icon_clock，缺失再退 clock / 金币
                    Sprite clock = AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas("UI_Icon_clock");
                    if (clock == null) clock = AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas("clock");
                    if (clock == null) clock = AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas("Coin2");
                    awardIcon.sprite = clock;
                    break;
                default:
                    Debug.LogWarning($"[MatchSuccess] 奖励图标缺失：类型 {(int)type}");
                    break;
            }                
            
            awarditem.gameObject.SetActive(true);
            awarditem.transform.DOScale(Vector3.one, 0.4f);
            _awardobjs.Add(awarditem);
        }
    }

    /// <summary>
    /// 金币飞入金币栏（点「领取」时触发，只此一处）。落点用 ResolveAwardTarget 解析
    /// （注册表 → 商店图标 → 顶栏金币），解析不到就打日志并兜底刷新数字。
    /// 注意：这里刻意不做成 MonoBehaviour 协程 —— 面板紧跟着 Close，协程会被随对象禁用，
    /// 飞入与刷新回调都会静默丢失；飞行本身由常驻单例 CustomFlyInManager 的协程驱动。
    /// </summary>
    private void FlyCoinAward(Transform flyStart)
    {
        _hasGold = false;

        if (CustomFlyInManager.Instance == null)
        {
            Debug.LogWarning("[MatchSuccess] CustomFlyInManager 不存在，跳过金币飞入");
            RefreshGoldUIAfterFlyIn(); // 数字已经入账，兜底刷一次，避免顶栏一直显示旧值
            return;
        }
        Transform target = CustomFlyInManager.Instance.ResolveAwardTarget(LimitRewordType.Coins);
        if (target == null)
        {
            Debug.LogWarning("[MatchSuccess] 没有可用金币栏落点（GoldObj 未注册或不可见），跳过金币飞入");
            RefreshGoldUIAfterFlyIn();
            return;
        }

        Debug.Log($"[MatchSuccess] 金币飞入: start={flyStart.position} → target={target.position}");
        // 飞完之后再刷顶栏数字（与商店/TaskItem 同一套口径）：数字从旧值滚到新值，只做一次
        CustomFlyInManager.Instance.FlyInGoldToTarget(flyStart, target, RefreshGoldUIAfterFlyIn, 2);
    }

    /// <summary>
    /// 金币飞入到达后刷新金币栏：amount 传本局奖励额，数字从「旧值」滚到「新值」。
    /// 只在飞到之后调用（或没有落点时的兜底），保证界面生命周期内金币动效只有一段。
    /// </summary>
    private void RefreshGoldUIAfterFlyIn()
    {
        int amount = _goldReward;
        _goldReward = 0;
        if (amount <= 0) return;
        EventDispatcher.instance.TriggerChangeGoldUI(amount, true);
    }

    protected void InitButton()
    {
        closeBtn.AddVibraClickAction(OnCloseBtn); // 绑定关闭按钮事件
    }

    /// <summary>
    /// 侧滑（安卓返回键 / 鸿蒙返回手势）= 点「ADPopReceive」关闭按钮。
    ///
    /// 这个界面的收尾全在 OnCloseBtn 里：竞速时长打点（AnalyticMgr.ActivityComplete）、
    /// UpdateRound(1) 记局数、ResetFishData() 清本局数据、FishMatchOver() 交还竞速流程、
    /// 以及销毁飞入的宝箱 Spine。若侧滑让路由直接 HidePanel，这些一步都不会执行 ——
    /// 局数不加、本局数据不清、FishMatchOver 不触发，下一局竞速会带着上一局的状态进去。
    /// </summary>
    public void CloseFromBackGesture()
    {
        OnCloseBtn();
    }

    private void OnCloseBtn()
    {
        // 侧滑与按钮点击（或连点）可能在同一帧附近先后到达，防重复结算
        if (_closing) return;
        _closing = true;

        // 显式指定字符串区域性
        if (string.IsNullOrEmpty(GameDataManager.Instance.FishUserSave.roundstarttime)) 
            GameDataManager.Instance.FishUserSave.roundstarttime = DateTime.Now.ToString(System.Globalization.CultureInfo.InvariantCulture);
        
        TimeSpan ts = DateTime.Now.Subtract(DateTime.Parse(GameDataManager.Instance.FishUserSave.roundstarttime, System.Globalization.CultureInfo.InvariantCulture));
        //int progress = GameDataManager.MainInstance.FishUserSave.matchCount;
        AnalyticMgr.ActivityComplete("竞速活动",(int)ts.TotalSeconds);
        
        var save = GameDataManager.Instance.FishUserSave;
        bool qualified = FishInfoController.Instance.IsQualified(save.rank);
        bool hasNextRound = qualified && FishInfoController.Instance.HasNextRound();

        if (qualified)
        {
            if (hasNextRound)
            {
                // 一~三阶段晋级：进入下一阶段
                save.UpdateRound(1);
            }
            else
            {
                // 四阶段完成：本次活动全部轮次结束，下次从第一阶段重新参与
                save.curround = 1;
            }
        }
        else
        {
            // ★ 需求6：挑战失败（未晋级）→ 回到阶段1，玩家在活动周期内可从第一阶段重新参与
            save.curround = 1;
        }

        save.ResetFishData();
        FishInfoController.Instance.FishMatchOver();
        
        // 宝箱 Spine 由 PlayBoxSpineAnim 异步创建，极端情况下（界面刚打开就被关）可能还没生成
        if (_boxSpine != null)
        {
            _boxSpine.gameObject.SetActive(false);
            Destroy(_boxSpine);
            _boxSpine = null;
        }
        
        // ★ 金币奖励：从奖励图标飞入金币栏（复用 CustomFlyInManager，落点用 ResolveAwardTarget 解析）
        //   起飞点必须在关面板之前取（奖励项随后回池），且刷数字由飞入回调完成 —— 全程只有一段金币动效
        if (_hasGold && awardObj != null)
            FlyCoinAward(awardObj);
        else
            RefreshGoldUIAfterFlyIn(); // 无金币奖励时 _goldReward=0，这里是安全空操作
      
        base.Close(); // 隐藏面板

        // ★ 一~三阶段晋级：领奖关闭后立刻推送「下一阶段活动开始」弹窗（CompetitionStart）。
        //   点「加入」→ 走假匹配页（ZenRankStartScreen）→ 匹配完成进入并刷新活动页（DashCompetition）；
        //   点关闭 → 正常关闭弹窗。这条链路在 CompetitionStart 内已实现。
        if (hasNextRound)
        {
            SystemManager.Instance.ShowPanel(PanelType.CompetitionStart);
        }
        else
        {
            // 第四阶段全部完成（成功晋级）或未晋级：本次活动已结束 → 主动退回主页。
            // 玩家需主动点入口再次参与（此时 curround=1、roundstarttime 已清空，会重新走匹配）。
            SystemManager.Instance.ShowPanel(PanelType.PrimaryInterface);
        }
    }

    private void HideAwardObjs()
    {
        foreach (var item in _awardobjs)
        {
            _objectPool.ReturnObjectToPool(item.GetComponent<PoolObject>());
            //Destroy(item);
        } 
    }

    public override void OnHideAnimationEnd()
    {
        HideAwardObjs();
        base.OnHideAnimationEnd();
    }

    // 移除冗余的重写方法
    // protected override void OnDisable()
    // {
    //     base.OnDisable();
    // }
}




