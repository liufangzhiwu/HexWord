using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 锦鲤竞速「开始」弹窗。
///
/// ★ 开/关动画全部复用 <c>RewardAdsScreen.controller</c>（prefab 根节点上的 Animator），不用代码搓动画：
///   - 入场 AdsShow：UIBase 缩放 0.8 → 1.05 → 1 + 面板/遮罩 alpha 淡入（state speed 2，clip 0.5s ≈ 0.25s）；
///   - 退场 Hide   ：IsHidden=true → UIBase 1 → 0.835 + alpha 1 → 0（0.13s），
///                   片段末尾的动画事件回调 <see cref="UIWindow.OnHideAnimationEnd"/> 完成隐藏与 onComplete。
///   该控制器被签到 / 广告奖励 / 结算等 10 个弹窗共用，改一处全局生效 —— 所以这里刻意
///   **不** 覆盖 CustomOpenAnimation / CustomCloseAnimation、**不** 禁用 Animator、
///   也 **不** 在 Awake 里补 CanvasGroup（动画资源里已经绑好了 UIBase 的 CanvasGroup 与 Background 的 Image）。
///
/// ★ 及时性：AdsShow → Hide 过渡原本是 HasExitTime=1 / ExitTime=0.5，开窗后 0.125s 内点关闭要等入场
///   播到一半才退场。现已把该过渡改成 HasExitTime=0，点关闭立刻退场（共用此控制器的弹窗一起受益）。
/// </summary>
public class CompetitionStart : UIWindow
{
    [SerializeField] private Button closeBtn; // 关闭按钮
    [SerializeField] private Button startBtn; // 加入按钮
    [SerializeField] private Text targettips;
    [SerializeField] private Text nexttips;
    [SerializeField] private Text titleText;
    [SerializeField] private Text timeText;

    [Tooltip("按钮按下到弹窗开始退场的间隔：让按下的 0.9 缩放先被看见，再交给 Animator 退场")]
    [SerializeField] private float pressFeedbackDelay = 0.06f;

    private bool _closing;        // 退场流程已启动，防止连点重复触发
    private bool _joinRequested;  // 「加入」已点过，匹配流程进行中

    protected override void OnEnable()
    {
        // 状态机置 Opening + 播放入场动画（Animator 默认 state = AdsShow）
        base.OnEnable();

        // 注意：加入/匹配弹窗阶段不关闭结算页成就横幅，统一在进入竞速活动界面（DashCompetition.OnEnable）时收起

        // 每次打开复位：上次可能被「加入 / 关闭」置过标记，按钮也可能停在被按下的 0.9 缩放上
        _closing = false;
        _joinRequested = false;
        if (closeBtn != null) closeBtn.transform.localScale = Vector3.one;
        if (startBtn != null) startBtn.transform.localScale = Vector3.one;

        InitUI();

        // 顶部活动剩余时间：与主页每日任务入口 / 竞速入口同一口径（X时YY分），并跟随每秒刷新
        FishInfoController.Instance.OnFishTimeUpdated += UpdateActivityTime;
        RefreshActivityTime();

        AudioManager.Instance.PlaySoundEffect("ShowUI");

        // ★ 成就横幅默认只在拼字结算页 ChessFinishView 弹出（InitFinishAchieveTable → ClaimAchieveItemData
        //   弹出即归档、移出 achieveSaveDatalist，故同一成就不会重复弹）；本面板默认不弹，
        //   只有 MatchSuccess 认定「从拼字界面进入竞速结算且完成晋级类竞速成就」后显式调
        //   ShowFinishedAchieveBanner() 才在本面板补弹。
    }

    /// <summary>
    /// 在当前打开的开始面板上弹出「已完成未领奖」的成就横幅。
    /// 复用 AchievementManager.InitFinishAchieveTable（挂到本面板 transform 下，弹出即 Claim 归档、
    /// 移出 achieveSaveDatalist → 后续拼字结算页不会再重复弹同一条）。
    /// 调用时机：CompetitionStart 已 ShowPanel 打开之后（见 MatchSuccess.OnCloseBtn）。
    /// </summary>
    public void ShowFinishedAchieveBanner()
    {
        if (AchievementManager.Instance == null) return;
        AchievementManager.Instance.InitFinishAchieveTable(transform);
    }

    /// <summary>
    /// 活动剩余时间（每天 8:00 开、次日 0:00 关）。
    /// 口径统一走 <see cref="FishInfoController.GetActivityRemainText"/>，与每日任务入口完全一致。
    /// </summary>
    private void RefreshActivityTime()
    {
        if (timeText == null) return;

        string text = FishInfoController.Instance != null
            ? FishInfoController.Instance.GetActivityRemainText()
            : "";

        SetTimeText(text);
    }

    /// <summary>每秒回调：time 是 FishInfoController 已格式化好的「X时YY分」</summary>
    private void UpdateActivityTime(string time)
    {
        if (timeText == null) return;

        // 空串 = 活动已结束（时间窗过期），走统一刷新隐藏，避免残留旧时间
        if (string.IsNullOrEmpty(time))
            RefreshActivityTime();
        else
            SetTimeText(time);
    }

    private void SetTimeText(string text)
    {
        bool show = !string.IsNullOrEmpty(text);
        timeText.gameObject.SetActive(show);

        // 时间挂在 timebg 底板下，文本为空时底板一起收起，避免出现空底框
        if (timeText.transform.parent != null && timeText.transform.parent.name == "timebg")
            timeText.transform.parent.gameObject.SetActive(show);

        if (show) timeText.text = text;
    }

    private void InitUI()
    {
        var fish = FishInfoController.Instance;
        int round = Mathf.Clamp(GameDataManager.Instance.FishUserSave.curround, 1, FishInfoController.RoundCount);
        // ★ 按轮次取目标词量（新表 MatchRobatTable 已无「词量」列，按轮次常量 30/50/100/150）
        int targetWordCount = fish.GetRoundTargetWordCount(round);
        int upNumber = fish.GetUpNumber(round);

        // 阶段标题：MatchLanguage 的 KoiTitle1~4（初赛：鱼跃 / 复赛：破浪 / 淘汰赛：跃门 / 决赛：化龙）
        if (titleText != null)
            SetAutoFitText(titleText, fish.GetMatchText(fish.GetRoundTitleKey(round)));

        // 正文：表里是一整句「率先答对 {0} 个词赢得惊喜奖励！…」，
        // 界面上拆成 targettips（词量行）+ nexttips（晋级行）两个文本节点。
        // ★ 开始界面数字用 #DD4400（字号 70），竞速活动页用 #FFDC74，两套分开；语言表里只放纯数字。
        // ★ 按轮次选 nexttips 文案 key（2026-12-25 口径）：
        //   第 1/2 轮 → CarpMatchStartDes（…前 {1} 名晋级下一轮！）
        //   第 3 轮   → CarpMatchStartDes1（…第 {1} 名晋级下一轮！）
        //   第 4 轮   → CarpMatchStartDes2（…第 {1} 名完成跃门挑战！）
        string desKey = round >= 4 ? "CarpMatchStartDes2"
                      : round == 3 ? "CarpMatchStartDes1"
                      : "CarpMatchStartDes";
        string desTemplate = fish.GetMatchText(desKey);
        // 表里缺该 key（GetMatchText 回落返回 key 本身）时退回 CarpMatchStartDes
        if ((string.IsNullOrEmpty(desTemplate) || desTemplate == desKey) && desKey != "CarpMatchStartDes")
            desTemplate = fish.GetMatchText("CarpMatchStartDes");

        string full = FishInfoController.FormatMatchText(
            desTemplate,
            FishInfoController.FormatStartMatchNumber(targetWordCount),
            FishInfoController.FormatStartMatchNumber(upNumber));
        SplitStartDescription(full, out string wordLine, out string upLine);

        SetAutoFitText(targettips, wordLine);
        SetAutoFitText(nexttips, upLine);

        // 按钮文案：取竞速语言表的 Join（「加入」），不再写死 StartRace
        startBtn.GetComponentInChildren<Text>().text = fish.GetMatchText("Join");
    }

    /// <summary>
    /// 把「A！B！」拆成两段：A 给词量行、B 给晋级行。
    /// 配置里只有一句（没有第二个感叹号）时，B 为空 → 隐藏晋级行，不硬拆。
    /// </summary>
    private static void SplitStartDescription(string full, out string wordLine, out string upLine)
    {
        wordLine = full;
        upLine = string.Empty;
        if (string.IsNullOrEmpty(full)) return;

        int idx = full.IndexOf('！');
        if (idx < 0) idx = full.IndexOf('!');
        if (idx < 0 || idx >= full.Length - 1) return;

        wordLine = full.Substring(0, idx + 1).Trim();
        upLine = full.Substring(idx + 1).Trim();
    }

    /// <summary>
    /// 文案长度随语言变化（新文案比 prefab 占位串长），prefab 是固定字号 60 → 统一开自适应当底。
    /// </summary>
    private static void SetAutoFitText(Text text, string content)
    {
        if (text == null) return;

        bool show = !string.IsNullOrEmpty(content);
        text.gameObject.SetActive(show);
        if (!show) return;

        // 只在第一次开自适应时取基准字号，避免面板反复开关把 max/min 越压越小
        UIUtilities.EnableBestFit(text);
        text.text = content;
    }

    protected void Start()
    {
        InitButton();
    }

    protected void InitButton()
    {
        // ★ 音效改成「按下即响」：Button.onClick 是抬手才触发，本身晚 50~100ms，
        //   再叠加设备音频延迟，关闭这种 0.13s 就结束的弹窗会明显听到"面板没了才响"。
        //   所以两个按钮都用 AddPressSound 在 PointerDown 播，onClick 侧关掉自带音效避免叠音。
        closeBtn.AddPressSound();
        closeBtn.AddVibraClickAction(RequestClose, includeAnimation: false, playSound: false);

        startBtn.AddPressSound();
        startBtn.AddVibraClickAction(ClickStartBtn, playSound: false);
    }

    /// <summary>
    /// 关闭请求：立即退场。
    /// ★ 不再等 pressFeedbackDelay —— 音效已经在 PointerDown 播过，再等 0.06s 只是纯延迟，
    ///   与「一点击就响应」的预期相反。
    /// 连点只触发一次。
    /// </summary>
    private void RequestClose()
    {
        if (_closing) return;
        _closing = true;
        OnCloseBtn();
    }

    private void ClickStartBtn()
    {
        if (_joinRequested) return;
        _joinRequested = true;
        _closing = true;

        // ★ 必须在 ShowPanel 之前置请求标记：匹配面板是懒加载/复用的，OnEnable 早于外部拿到组件。
        ZenRankStartScreen.RequestFishMatch(EnterCompetition);

        // 按下反馈先可见 → 弹窗退场（Animator 播 Hide）→ 退场结束后再弹匹配面板，
        // 避免"弹窗还在淡出、匹配页已经盖上来了"的叠层。
        DOVirtual.DelayedCall(pressFeedbackDelay, () =>
        {
            
            if (GameCoreManager.Instance.PanelState == PanelState.MainMenuPanel)
            {
                SystemManager.Instance.HidePanel(PanelType.PrimaryInterface);
            }else if (GameCoreManager.Instance.PanelState == PanelState.GamePingPanel)
            {
                SystemManager.Instance.HidePanel(PanelType.ChessPlayArea);
            }else if (GameCoreManager.Instance.PanelState == PanelState.GameXiaoPanel)
            {
                SystemManager.Instance.HidePanel(PanelType.GamePlayArea);
            }else if (GameCoreManager.Instance.PanelState == PanelState.GameHexPanel)
            {
                SystemManager.Instance.HidePanel(PanelType.HexGamePlayArea);
            }
            else if (GameCoreManager.Instance.PanelState == PanelState.FinishPingPanel)
            {
                SystemManager.Instance.HidePanel(PanelType.ChessFinishView);
            }

            SystemManager.Instance.HidePanel(PanelType.HeaderSection);
            
            SystemManager.Instance.HidePanel(PanelType.CompetitionStart, true,
                () => SystemManager.Instance.ShowPanel(PanelType.ZenRankStartScreen));

            
        }, true);
    }

    /// <summary>
    /// 假匹配结束 → 正式开轮并打开竞速面板（2026-12-24 口径）。
    /// ★ 点「开始/加入」即开启竞速活动轮次：假匹配一完成就 OpenRoundTime（清进度 / 开计时 / 打点），
    ///   并进入 DashCompetition；此时 roundstarttime 非空，鱼直接显示、开始按钮常驻，
    ///   玩家点 DashCompetition 的开始按钮直接进入关卡答题（不再做二次开轮）。
    /// </summary>
    private void EnterCompetition()
    {
        var save = GameDataManager.Instance.FishUserSave;
        // 正式开轮：清玩家进度 / 开计时 / 打点（OpenRoundTime 不清 AI 数据，也不再需要 hasMatched 标记）
        save.OpenRoundTime();
        AchievementManager.Instance.DisableFinishAchieveTable();
        AnalyticMgr.ActivityBegin("竞速活动");
        SystemManager.Instance.ShowPanel(PanelType.DashCompetition);
    }

    private void OnCloseBtn()
    {
        // base.Close() → CustomCloseAnimation（基类）→ Animator.SetBool("IsHidden", true)
        base.Close();
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        if (FishInfoController.Instance != null)
            FishInfoController.Instance.OnFishTimeUpdated -= UpdateActivityTime;
    }
}
