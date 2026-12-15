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
    [SerializeField] private Text titleText; 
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

    // ★ 宝箱动画节奏（出现 → 飞到中间 → 打开），2026-12-15 整体加速：
    //   原时间线 0.4 + 0.1 + 0.5(飞) + 0.5 + 0.5 + 0.5 ≈ 2.0s，压缩到约 1.35s。
    //   BoxFlyDuration 保留 0.45 是因为 CustomFlyInManager.FlyInCoroutine 里有 0.45s 下限钳制，
    //   传更小的值也会被钳回 0.45，等待必须与实际飞入时长一致，否则开箱动画会在飞入回调前就起播。
    private const float BoxAppearWait  = 0.22f; // 原 0.4：out 出现动画展示
    private const float BoxIdleWait    = 0.06f; // 原 0.1：idle01 过渡
    private const float BoxFlyDuration = 0.45f; // 原 0.5：飞到中间（FlyIn 时长 + 等待同步）
    private const float BoxOpenWait    = 0.32f; // 原 0.5：end 开箱动画
    private const float BoxOpenHold    = 0.30f; // 原 0.5：开箱音效后停留，再切 idle02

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

        ReportKoiAchievements();
    }

    /// <summary>
    /// 锦鲤成就上报（一局只报一次，见 <see cref="FishUserSaveData.achieveCounted"/>）：
    ///   · Dragon 组（19~21「跃门」）：进入本结算面板 = 完成一次鱼跃龙门挑战（名次 &gt; 0 才算，没跑到终点的 Fail 面板不计）；
    ///   · Speed 组（16~18「竞速」）：本局晋级再 +1（rank 在本轮晋级人数内，第 4 轮夺冠算「挑战成功」也计晋级）。
    /// 累计值与三档推进由 <see cref="AchieveSaveDatas.UpdateAchieveItemData"/> 负责，这里只报组首档位。
    /// </summary>
    private void ReportKoiAchievements()
    {
        FishUserSaveData save = GameDataManager.Instance.FishUserSave;
        if (save == null || save.achieveCounted) return;
        if (save.rank <= 0) return; // 未跑完（名次 0）不算完成挑战

        save.achieveCounted = true;

        GameDataManager.Instance.AchieveSaveDataList.UpdateAchieveItemData(AchieveType.Dragon1, 1);

        if (FishInfoController.Instance.IsQualified(save.rank))
            GameDataManager.Instance.AchieveSaveDataList.UpdateAchieveItemData(AchieveType.Speed1, 1);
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
        // 缩放补间 0.8s 比出现阶段 0.4s 还长（原来就是个没放完的补间），一并收敛到出现阶段时长
        _boxSpine.transform.DOScale(new Vector3(0.7f, 0.7f, 0.7f), BoxAppearWait);
        yield return new WaitForSeconds(BoxAppearWait);
        _boxSpine.GetComponent<SkeletonAnimation>().AnimationState.SetAnimation(0, "idle01", true);
        _boxSpine.GetComponent<SkeletonAnimation>().DOPlay();
        yield return new WaitForSeconds(BoxIdleWait);
        _boxSpine.gameObject.SetActive(false);
        _boxSpine.transform.localScale = new Vector3(0.7f, 0.7f, 0.7f) ;
        CustomFlyInManager.Instance.FlyIn(_boxSpine.transform,boxImageParent.transform,_boxSpine, () =>
        {
            _boxSpine.gameObject.SetActive(true);
            _boxSpine.transform.SetParent(boxImageParent);
            _boxSpine.transform.localScale = new Vector3(120, 120, 120);
            _boxSpine.transform.localPosition = Vector3.zero;
        },BoxFlyDuration);
        yield return new WaitForSeconds(BoxFlyDuration);
        _boxSpine.GetComponent<SkeletonAnimation>().AnimationState.SetAnimation(0, "end", false);
        _boxSpine.GetComponent<SkeletonAnimation>().DOPlay();
        yield return new WaitForSeconds(BoxOpenWait);
        AudioManager.Instance.PlaySoundEffect("FishBoxOpen");
        yield return new WaitForSeconds(BoxOpenHold);
        _boxSpine.GetComponent<SkeletonAnimation>().AnimationState.SetAnimation(0, "idle02", true);
        _boxSpine.GetComponent<SkeletonAnimation>().DOPlay();
    }

    private void InitUI()
    {
        closeBtn.GetComponentInChildren<Text>().text = MultilingualManager.Instance.GetString("ADPopReceive");

        // ★ 按轮次的结算文案（MatchLanguage.csv），标题 / 鼓励文案分开两个 Text：
        //   titleText ← 结算标题（晋级 UpTitle1「恭喜晋级」/ 第 4 轮 UpTitle2「挑战成功」，未晋级 DownTitle{round}）
        //   wordtips  ← 结算鼓励文案（UpText* / 第 4 轮 CompleteChallenge，未晋级 DownText{round}「你获得了第 N 名」）
        int rank = GameDataManager.Instance.FishUserSave.rank;
        bool qualified = FishInfoController.Instance.IsQualified(rank);
        FishInfoController fish = FishInfoController.Instance;

        if (titleText != null)
        {
            titleText.text = fish.GetSettleTitle(qualified);
            // 标题长度按轮次会变（恭喜晋级 / 挑战成功 / 未晋级标题），prefab 字号固定 → 开自适应
            UIUtilities.EnableBestFit(titleText);
            // ★ 字体发光（UI/FontGlow）暂时停用：观感未达标，等美术定参数后再开。
            //   要用时恢复下面一行即可（shader 与 UIUtilities.EnableFontGlow 都还在）：
            //   UIUtilities.EnableFontGlow(titleText, fillColor: UIUtilities.DefaultFontGlowFillColor);
        }

        string encourage = fish.GetSettleEncourageText(qualified, rank);
        wordtips.text = encourage;
        // 没配鼓励文案（如前三轮晋级）时不留空行/空白条：连同文字的父级（prefab 里是 tipsbg）一起隐藏；
        // 文字直接挂在面板根下时只隐藏文字本身。
        Transform tipsRoot = wordtips.transform.parent != null && wordtips.transform.parent != transform
            ? wordtips.transform.parent
            : wordtips.transform;
        tipsRoot.gameObject.SetActive(!string.IsNullOrEmpty(encourage));
        // 文案长度不固定，prefab 是固定字号 → 开自适应当底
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
    /// 竞速奖励表 MatchConfig 的「商品种类」口径 → 游戏内枚举。
    /// 映射统一放在 <see cref="FishAwardUtil"/>（宝箱奖励提示条 BoxAwardTip 共用同一份），
    /// 这里保留一个转发，避免散落在两处各写一遍 15=闹钟 的特例。
    /// </summary>
    private static LimitRewordType ToGameRewardType(int tableType)
    {
        return FishAwardUtil.ToGameRewardType(tableType);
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
            count.text = "x " + award[1].ToString();

            // 图标映射与宝箱奖励预览共用 FishAwardUtil（取图顺序 / 兜底完全一致）
            awardIcon.sprite = FishAwardUtil.GetIcon(type);
            if (type == LimitRewordType.Coins)
            {
                awardObj = awarditem;
                _hasGold = true;
            }
            if (awardIcon.sprite == null)
                Debug.LogWarning($"[MatchSuccess] 奖励图标缺失：类型 {(int)type}");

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




