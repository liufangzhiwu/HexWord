using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class OverallEntranceButton : MonoBehaviour
{
    [SerializeField] private Button entranceButton;
    [SerializeField] private Text scoreText;
    [SerializeField] private Text levelText;
    [SerializeField] private Text nameText;
    [SerializeField] private GameObject newBadge;
    [SerializeField] private GameObject noNetIcon;

    /// <summary>禅意分滚动时长：与结算页分数滚动的观感对齐（0.45s 左右）</summary>
    private const float ZenScoreRollDuration = 0.45f;

    /// <summary>
    /// 分数处于「等莲花飞入后再滚上去」的挂起态：此时 <see cref="RefreshState"/> 不能覆盖文本，
    /// 否则主页每 0.5s 的轮询刷新会把旧值直接跳成新值，玩家看不到分数变化。
    /// </summary>
    private bool _zenRollHeld;
    /// <summary>挂起时确定的滚动起点（当前总分 - 本次飞入的莲花分）</summary>
    private int _zenRollFrom;

    /// <summary>
    /// 分数正在滚动中：滚动期间同样不能让 <see cref="RefreshState"/> 覆盖文本，
    /// 否则主页每 0.5s 一次的轮询会把数字直接写成终值，滚动看起来只跳了一下。
    /// </summary>
    private bool _zenRolling;

    private void Awake()
    {
        entranceButton.AddVibraClickAction(OnEntranceClicked);
        RefreshState();
    }

    // Start is called before the first frame update
    private void OnEnable()
    {
        RefreshState();
    }

    /// <summary>
    /// 面板被隐藏会中断主页的飞入协程，此时挂起态必须复位；
    /// 否则下一次进主页时 <see cref="RefreshState"/> 会一直跳过分数文本，数字永远停在旧值。
    /// </summary>
    private void OnDisable()
    {
        if (!_zenRollHeld && !_zenRolling) return;
        _zenRollHeld = false;
        _zenRolling = false;
        if (scoreText != null) scoreText.DOKill();
    }

    public void RefreshState()
    {
        if (OverallRankingManager.Instance == null || 
            OverallRankingManager.Instance.AuditConfig == null || 
            (OverallRankingManager.Instance.AuditConfig.TotalSwitch &&
            !OverallRankingManager.Instance.AuditConfig.ZenSwitch)) // ZenSwitch 为 0 时直接隐藏并拦截
        {
            gameObject.SetActive(false);
            return;
        }
        
        int myScore = GameDataManager.Instance.UserData.overallZenScore;
        
        // 1. 解锁控制：禅意值不为0时解锁
        gameObject.SetActive(myScore != 0);
        if (myScore == 0) return;

        // 2. 刷新分数与等级信息（分数挂起/滚动中不刷，见 _zenRollHeld / _zenRolling）
        if (scoreText != null && !_zenRollHeld && !_zenRolling)
            scoreText.text = myScore.ToString();
        var realmList = OverallRankingManager.Instance.RealmLevelList;
        if (realmList == null || realmList.Count == 0) return;
        
        // 动态计算当前称号
        int currentLevel = OverallRankingManager.Instance.GetZenLevelByScore(myScore);
        var currentRealm = realmList.FirstOrDefault(r => r.Level == currentLevel);
        if (currentRealm != null)
        {
            string desc = MultilingualManager.Instance.GetString("Level","hudie");
            // levelText.text =  desc.Replace("X", currentRealm.Level.ToString());
            levelText.text =  string.Format(desc, currentRealm.Level);
            nameText.text = MultilingualManager.Instance.GetString(currentRealm.NameKey, "hudie");
        }

        // 3. 网络状态
        bool isNoNet = !GameCoreManager.Instance.IsNetworkActive;
        noNetIcon.SetActive(isNoNet);

        // 4. “新”角标控制 (检查本地是否已经点过)
        if (isNoNet)
        {
            newBadge.SetActive(false);
        }
        else
        {
            bool hasClickedBefore = GameDataManager.Instance.OverallRank.HasClickedZenEntrance;
            // 检查总榜是否刚解锁且未点击
            bool isTotalUnlocked = OverallRankingManager.Instance.IsTotalRankUnlocked(myScore);
            bool needShowTotalBadge = isTotalUnlocked && !GameDataManager.Instance.OverallRank.HasViewedTotalRankUnlock;
            // 检查月榜是否刚解锁且未点击
            bool isMonthlyUnlocked = OverallRankingManager.Instance.IsMonthlyRankUnlocked(myScore);
            bool needShowMonthlyBadge = isMonthlyUnlocked && !GameDataManager.Instance.OverallRank.HasViewedMonthlyRankUnlock;
            
            newBadge.SetActive(!hasClickedBefore || needShowTotalBadge || needShowMonthlyBadge);
        }
    }

    // ======================= 莲花分飞入（竞速失败页 → 主页莲心榜入口） =======================

    /// <summary>
    /// 莲花分的显示锚点 = <c>ZenTable/loust</c>（分数 Text 的父节点）。
    /// ★ 主页动效顺序是「先在这里把分数加完，再从这一朵莲花位置起飞飞向 ZenRank 按钮」，
    ///   所以起飞点取的是这个节点而不是面板里别的位置；Text 缺失时退化为自身。
    /// </summary>
    public Transform ZenScoreAnchor
    {
        get
        {
            if (scoreText == null) return transform;
            Transform parent = scoreText.transform.parent;
            return parent != null ? parent : scoreText.transform;
        }
    }

    /// <summary>
    /// 把入口分数暂时退回旧值（当前总分 − <paramref name="addZen"/>），并挂起轮询刷新，
    /// 等 <see cref="RollZenScore"/> 再逐级加上去。
    /// ★ 失败页在关面板前就已经把莲花分入账了，主页一显示分数就是新值；
    ///   不先退回旧值就看不到「分数变化」，所以这里必须先 Hold 一次。
    /// </summary>
    public void HoldZenScoreBeforeRoll(int addZen)
    {
        if (addZen <= 0 || scoreText == null) return;

        int newScore = GameDataManager.Instance.UserData.overallZenScore;
        _zenRollFrom = Mathf.Max(0, newScore - addZen);
        _zenRollHeld = true;
        _zenRolling = false;

        scoreText.DOKill();
        scoreText.text = _zenRollFrom.ToString();
        Debug.Log($"[ZenFlyIn] 莲心榜入口分数挂起：{_zenRollFrom} → {newScore}（+{addZen}）");
    }

    /// <summary>
    /// 在 <c>ZenTable/loust/Text</c> 上把分数从旧值逐级滚到当前总分（0.45s），滚完回调。
    /// ★ 与「莲花飞入」分两步：先加完分，再由调用方从 <see cref="ZenScoreAnchor"/> 起飞。
    /// </summary>
    public void RollZenScore(int addZen, Action onDone = null)
    {
        int newScore = GameDataManager.Instance.UserData.overallZenScore;
        int from = _zenRollHeld ? _zenRollFrom : Mathf.Max(0, newScore - Mathf.Max(0, addZen));

        if (scoreText == null || newScore == from)
        {
            _zenRollHeld = false;
            _zenRolling = false;
            if (scoreText != null) scoreText.text = newScore.ToString();
            if (this != null) RefreshState();
            onDone?.Invoke();
            return;
        }

        _zenRolling = true;
        int shown = from;
        scoreText.DOKill();
        scoreText.text = shown.ToString();

        DOTween.To(() => shown, v =>
            {
                shown = v;
                if (scoreText != null) scoreText.text = v.ToString();
            }, newScore, ZenScoreRollDuration)
            .SetEase(Ease.OutQuad)
            .OnComplete(() =>
            {
                _zenRollHeld = false;
                _zenRolling = false;
                // 滚完再刷新：称号/红点按新分数重算，分数文本保持新值
                if (this != null) RefreshState();
                onDone?.Invoke();
            });
    }

    /// <summary>
    /// 莲花落到莲心榜入口时只做「砸中」的弹跳反馈（分数此时已经在 <see cref="RollZenScore"/> 里加完了）。
    /// 与结算页 <c>ZenRankButton.PlayAbsorbEffect</c> 的力度保持一致。
    /// </summary>
    public void PlayZenLandingPunch()
    {
        transform.DOPunchScale(Vector3.one * 0.12f, 0.35f, 8, 1f)
                 .OnComplete(() => transform.localScale = Vector3.one);
    }

    /// <summary>
    /// 兼容旧调用：一步做「滚分 + 弹跳」。
    /// ★ 主页竞速失败页的动效已改成「先 <see cref="RollZenScore"/>，飞入落地后 <see cref="PlayZenLandingPunch"/>」，
    ///   这里保留给没有分步需求的调用方。
    /// </summary>
    public void PlayZenAbsorbEffect(int addZen)
    {
        RollZenScore(addZen, PlayZenLandingPunch);
    }
    
    private void OnEntranceClicked()
    {
        if (!GameCoreManager.Instance.IsNetworkActive)
        {
            string tip = MultilingualManager.Instance.GetString("PoorNetwork","hudie");
            MessageSystem.Instance.ShowTip(tip);
            bool hasAnyCache = OverallRankingManager.Instance.IsTotalRankCached() || 
                               OverallRankingManager.Instance.IsMonthlyRankCached() || 
                               OverallRankingManager.Instance.IsHallOfFameCached();
            if(!hasAnyCache)  return;
        }
        // 消除角标并持久化保存
        if (newBadge.activeSelf)
        {
            newBadge.SetActive(false);
            GameDataManager.Instance.OverallRank.HasClickedZenEntrance = true;
            int myScore = GameDataManager.Instance.UserData.overallZenScore;
            // 如果此时总榜是解锁的，就将总榜的红点状态标记为已看
            if (OverallRankingManager.Instance.IsTotalRankUnlocked(myScore))
            {
                if (!GameDataManager.Instance.OverallRank.HasViewedTotalRankUnlock)
                {
                    GameDataManager.Instance.OverallRank.HasViewedTotalRankUnlock = true;
                }
            }

            // 如果此时月榜是解锁的，就将月榜的红点状态标记为已看
            if (OverallRankingManager.Instance.IsMonthlyRankUnlocked(myScore))
            {
                if (!GameDataManager.Instance.OverallRank.HasViewedMonthlyRankUnlock)
                {
                    GameDataManager.Instance.OverallRank.HasViewedMonthlyRankUnlock = true;
                }
            }
            GameDataManager.Instance.CommitGameData();
        }
        SystemManager.Instance.HidePanel(PanelType.HeaderSection);
        SystemManager.Instance.HidePanel(PanelType.PrimaryInterface);
        // 打开排行榜主界面

        StartCoroutine(ShowRankingScreen());

        //SystemManager.Instance.ShowPanel(PanelType.OverallRankingScreen);
    }

    IEnumerator ShowRankingScreen()
    {
        yield return new WaitForSeconds(0.1f);
        SystemManager.Instance.ShowPanel(PanelType.OverallRankingScreen);
    }
}
