using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

public class CompetitionFail : UIWindow, IBackGestureClosePanel
{
    // 关闭收尾防重入（按钮连点 / 侧滑与按钮同时到达），复用面板时在 OnEnable 复位
    private bool _finished;        
    // 入场动画播完前不允许关闭：StartBtn 从面板打开第一帧就可接收点击（入场只是 UIBase 淡入），
    // 刚出现被点一下就会直接关掉，失败提示与安慰奖励都还没看清（见 CoUnlockCloseBtn）
    private bool _canClose;
    private float _unlockDeadline;
    // 面板打开后至少经过这么久才允许关闭：覆盖 AdsShow.anim（0.267s）淡入 + 短暂停留
    private const float CloseUnlockDelay = 0.5f;
    [SerializeField] private Button closeBtn; // 关闭按钮
    [SerializeField] private Text wordtips;
    [SerializeField] private Text awardCount;
    [SerializeField] private Image awardIcon; 
    [SerializeField] private Image titleImage; 

    /// <summary>本次在面板里实际发出去的安慰莲花分（用于回主页后补播飞入动效）</summary>
    private int _grantedZen;
    /// <summary>莲花的起飞点（面板里莲花图标的世界坐标）</summary>
    private Vector3 _grantedZenStart;
    
    
    protected void Start()
    {
        InitButton();
    }
    
    protected override void OnEnable()
    {
        base.OnEnable();
        _finished = false; // 界面复用时重置防重入标记
        _canClose = false;
        _unlockDeadline = Time.unscaledTime + 3f; // 兜底：动画异常时不至于永久锁死关闭
        InitUI();
        StartCoroutine(CoUnlockCloseBtn());
        // 失败结算同样可能出现在第 4 轮（已完赛但未夺冠等名次，或未跑完）：
        // 跃门计数（第 4 轮完成挑战）在此上报，与 MatchSuccess 共用 achieveCounted 防一局重复计数；
        // 内部已过滤非第 4 轮与未跑完。
        FishInfoController.Instance.ReportKoiAchievements();
        AudioManager.Instance.PlaySoundEffect("ShowUI");
    }

    private void InitUI()
    {
        // ★ 失败页只显示「鼓励文案」：标题「错失机遇！」由 titleImage 图片（已带特殊样式）承担，
        //   wordtips 再走 failTitle 会重复一遍。取 KoiTurn.failText（按轮次安慰文案，第 4 轮「下次活动见」）。
        wordtips.text = FishInfoController.Instance.GetFailEncourageText();
        UIUtilities.EnableBestFit(wordtips);

        // 安慰奖励（莲花分）：即使没跑完名次（rank = 0）也发，计入莲心榜，并在界面上展示数量与图标。
        // ★ 2026-12-09 新 MatchConfig 删掉了 encourageZen 列，莲花分并进了 4/5 名那一列（纯莲花分），
        //   未完成名次按「本轮最低档」取，见 FishInfoController.GetFailCompensationZen()。
        int encourageZen = FishInfoController.Instance.GetFailCompensationZen();
        bool hasEncourage = encourageZen > 0;

        if (awardCount != null)
        {
            awardCount.gameObject.SetActive(hasEncourage);
            if (hasEncourage) awardCount.text = "\u00d7 " + encourageZen.ToString();
        }
        if (awardIcon != null)
        {
            awardIcon.gameObject.SetActive(hasEncourage);
            if (hasEncourage)
            {
                //   UI_Universal/Lotus_Light
                Sprite lotus = AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas("Lotus_Light");
                awardIcon.sprite = lotus;
            }
        }

        // 发放只做一次：面板若被重复 OnEnable（关闭动画未结束又被打开），不能重复加莲花分。
        //   复用 iscliam（本轮奖励已领取）作幂等标记，Close 时 ResetFishData 会清掉。
        var save = GameDataManager.Instance.FishUserSave;
        if (hasEncourage && !save.iscliam)
        {
            GameDataManager.Instance.UserData.zenCount += encourageZen;
            GameDataManager.Instance.UserData.overallZenScore += encourageZen;
            save.iscliam = true;
            _grantedZen += encourageZen;
            Debug.Log($"[Fish] 未完成名次安慰莲花分发放 +{encourageZen}（第 {save.curround} 轮，zenCount={GameDataManager.Instance.UserData.zenCount}）");
        }
        if (hasEncourage)
        {
            // 兜底起点：主页正常情况下是用 ZenTable/loust 作为起飞点的，
            //   只有在主页找不到分数锚点时才退回到这里的莲花图标位置。
            Transform startNode = awardIcon != null ? awardIcon.transform : closeBtn != null ? closeBtn.transform : transform;
            _grantedZenStart = startNode.position;
        }
    }
   
    protected void InitButton()
    {
        // 原 closeBtn.AddVibraClickAction(OnCloseBtn)；改为先校验 _canClose：
        // 入场动画未播完时吞掉点击，也不播音效/震动（避免"点了有反馈但界面没反应"）。
        closeBtn.onClick.AddListener(() =>
        {
            if (!_canClose || _finished) return;

            AudioManager.Instance.PlaySoundEffect("Button");
            AudioManager.Instance.TriggerVibration(40, 50);
            OnCloseBtn();

            if (closeBtn == null || closeBtn.transform == null) return;
            closeBtn.transform.DOScale(new Vector3(0.9f, 0.9f, 0.9f), 0.11f).OnComplete(() =>
            {
                if (closeBtn != null && closeBtn.transform != null)
                    closeBtn.transform.DOScale(Vector3.one, 0.11f);
            });
        });
    }

    /// <summary>
    /// 解锁关闭按钮：等面板入场动画（AdsShow.anim 约 0.27s 淡入）与最短展示时间过后，
    /// 再允许点「领取」/ 侧滑关闭，避免刚出现被点一下就关掉、奖励没看清。
    /// </summary>
    private IEnumerator CoUnlockCloseBtn()
    {
        float minReady = Time.unscaledTime + CloseUnlockDelay;
        while (Time.unscaledTime < minReady && Time.unscaledTime < _unlockDeadline)
            yield return null;

        if (!isActiveAndEnabled) yield break;
        _canClose = true;
    }
    
    /// <summary>
    /// 侧滑 / 系统返回键关闭（IBackGestureClosePanel）：必须与点关闭按钮完全等价，
    /// 否则走路由直接 HidePanel 会跳过 OnCloseBtn 里的全部收尾 ——
    /// curround 不回 1、ResetFishData 不清，存档仍停在「本轮已完成」，
    /// 主页竞速入口就会一直显示「已完成」直到当天 24 点。
    /// </summary>
    public void CloseFromBackGesture()
    {
        OnCloseBtn();
    }

    private void OnCloseBtn()
    {
        // 侧滑与按钮点击（或连点）可能先后到达，防重复收尾（重复扣轮次/重复打点/重复加莲花分）
        // 入场动画未播完前不允许关闭，侧滑同样被拦住
        if (_finished || !_canClose) return;
        _finished = true;

        if (string.IsNullOrEmpty(GameDataManager.Instance.FishUserSave.roundstarttime)) 
            GameDataManager.Instance.FishUserSave.roundstarttime = DateTime.Now.ToString();
        
        TimeSpan ts = DateTime.Now.Subtract(DateTime.Parse(GameDataManager.Instance.FishUserSave.roundstarttime));
        AnalyticMgr.ActivityComplete("竞速活动",(int)ts.TotalSeconds);
       
        // ★ 需求6：挑战失败（未完赛/未晋级）→ 回到阶段1，玩家在活动周期内可从第一阶段重新参与
        //   （原来是不退阶段、可再次挑战当前阶段；更早是 UpdateRound(-1) 退上一阶段）
        // ★ 例外：第 2 轮起第 3 名「不升不降」、第 3/4 轮第 2 名「只领奖不晋级」→ 停留在当前轮次，不能置回 1；其余名次仍回第一轮
        var failSave = GameDataManager.Instance.FishUserSave;
        if (!FishInfoController.Instance.ShouldKeepRound(failSave.curround, failSave.rank))
            failSave.curround = 1;
        GameDataManager.Instance.FishUserSave.ResetFishData();
        FishInfoController.Instance.FishMatchOver();

        // ★ 安慰莲花分是在 OnEnable 里直接加到 UserData 的，这里显式落盘（含云端推送），
        //   避免玩家看完界面直接杀进程导致莲花分丢失。
        GameDataManager.Instance.CommitGameData();

        // ★ 回主页后补播动效：先在 ZenTable/loust/Text 上把莲花分逐级加上去，
        //   加完再从这朵莲花起飞，飞向主页的 ZenRank 按钮（与关卡结算页同款手感）。
        //   在本面板里播会被关闭动画盖住，所以登记给常驻的 CustomFlyInManager，由主页消费。
        //   只有确实要回大厅时才登记；其余去向直接丢弃，避免动画延迟到很久以后才冒出来。
        QueuePendingZenFlyIn();

        if (GameCoreManager.Instance.PanelState == PanelState.MainMenuPanel)
        {
            UIWindow lobby = SystemManager.Instance.ShowPanel(PanelType.PrimaryInterface);
            // ★ 竞速过程中主页通常一直 active（竞速面板只是盖在上面），
            //   这时 ShowPanel 不会触发 PrimaryInterface.OnEnable，
            //   所以显式叫一次莲花飞入（内部有 pending 判空 + 防重入，两处都调也只播一次）。
            PrimaryInterface primary = lobby as PrimaryInterface;
            if (primary != null)
                primary.PlayPendingZenFlyIn();
            else
                Debug.LogWarning("[ZenFlyIn] 拿不到 PrimaryInterface 实例，跳过莲花飞入（莲花分已入账）");
        }else if (GameCoreManager.Instance.PanelState == PanelState.FinishHexPanel)
        {
            //SystemManager.Instance.ShowPanel(PanelType.StageFinishView);
        }

        SystemManager.Instance.ShowPanel(PanelType.HeaderSection);
        
        base.Close(); // 隐藏面板
    }

    public override void OnHideAnimationEnd()
    {
        base.OnHideAnimationEnd();
    }

    /// <summary>
    /// 把本次领到的安慰莲花分登记给飞入管理器，等回主页再播「分数上涨 + 飞入莲心榜入口」。
    /// 只有「回大厅」这一条路径才登记（PanelState == MainMenuPanel），
    /// 其它去向（结算页/关卡内）直接丢弃，避免动画延迟到很久以后才冒出来。
    /// </summary>
    private void QueuePendingZenFlyIn()
    {
        if (_grantedZen <= 0) return;

        if (CustomFlyInManager.Instance == null)
        {
            _grantedZen = 0;
            return;
        }

        if (GameCoreManager.Instance.PanelState == PanelState.MainMenuPanel)
        {
            CustomFlyInManager.Instance.QueueZenFlyIn(_grantedZen, _grantedZenStart);
            Debug.Log($"[Fish] 已登记回主页播放的莲花飞入 +{_grantedZen}");
        }
        else
        {
            CustomFlyInManager.Instance.ClearPendingZen("失败页关闭后不是回主页");
        }

        _grantedZen = 0;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
    }
}



