using System;
using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class MatchFishTable : MonoBehaviour
{
    public Button FishBtn;
    public GameObject LockObj; // 挂载锁头物体
    public Animator animator;
    public GameObject matchEffect;
    [SerializeField] private Text fishTime;
    [SerializeField] private Image matchfishImage;
    [SerializeField] private Image fishwifiimage;
    [SerializeField] private Image rankimage;
    [SerializeField] private Text rankcount;
    [SerializeField] private GameObject claimObj;
    [SerializeField] private Text claimText;

    /// <summary>
    /// 感叹号角标贴图（UI_Universal 图集）：gan.png 本身就是带样式的感叹号，直接整张显示。
    /// 缺图时退回灰底 + "!" 文本。
    /// </summary>
    private const string FishExclamSprite = "gan";
    private const string FishExclamFallbackSprite = "fishbtngrey";
    private int rankCountDefaultFontSize = -1;
    private bool rankCountDefaultBestFit = true;

    /// <summary>
    /// 拼字结算页：竞速入口进度先钉在「本局更新前」的旧值，
    /// 等飞入竞速动效（ShowFishWordAnim）落点后再解冻、刷新为现在的最新进度。
    /// 仅当结算页显式调用 <see cref="CapturePreviousEntryText"/> 时生效，其它入口不受影响。
    /// </summary>
    private bool _holdPreviousEntryText;
    private string _previousEntryText;
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        FishBtn.AddClickAction(OnFishClick);
    }
    
    // 已点竞速但还在等拼字结算页把插屏 / 成就横幅播完（防连点重复起协程）
    private bool _waitingSettlementEffects;

    public void OnFishClick()
    {
        if (!GameCoreManager.Instance.IsNetworkActive)
        {
            MessageSystem.Instance.ShowTip(MultilingualManager.Instance.GetString("RestorePurchasesTips01"), false);
            return;
        }

        // ★ 若当前在拼字结算页、且本页的「插屏 + 成就横幅」还没走完：
        //   先停留在结算页等它们在本页完成，再进入竞速 —— 否则结算页后台协程会在竞速界面上补弹插屏 / 成就横幅。
        ChessFinishView finishView = GetComponentInParent<ChessFinishView>();
        if (finishView != null && !finishView.IsSettlementEffectsDone)
        {
            if (!_waitingSettlementEffects)
                StartCoroutine(CoEnterFishAfterSettlement(finishView));
            return;
        }
        
        EnterFish();
    }

    /// <summary>等拼字结算页的插屏关闭 + 成就横幅挂好（或结算页已关闭）后再进竞速</summary>
    private IEnumerator CoEnterFishAfterSettlement(ChessFinishView finishView)
    {
        _waitingSettlementEffects = true;
        yield return new WaitUntil(() => finishView == null
                                        || !finishView.isActiveAndEnabled
                                        || finishView.IsSettlementEffectsDone);
        _waitingSettlementEffects = false;

        if (!GameCoreManager.Instance.IsNetworkActive)
        {
            MessageSystem.Instance.ShowTip(MultilingualManager.Instance.GetString("RestorePurchasesTips01"), false);
            yield break;
        }
        EnterFish();
    }

    private void EnterFish()
    {
        // ★ 用 NeedMatchOnEntry 统一判定：未匹配过才走 CompetitionStart（加入+假匹配）；
        //   已匹配待开始 / 已开局都直接进 DashCompetition，不重复匹配。
        if (GameDataManager.Instance.FishUserSave.NeedMatchOnEntry())
        {
            SystemManager.Instance.ShowPanel(PanelType.CompetitionStart);
        }
        else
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
            }else if (GameCoreManager.Instance.PanelState == PanelState.FinishPingPanel)
            {
                SystemManager.Instance.HidePanel(PanelType.ChessFinishView);
            }
        
            SystemManager.Instance.HidePanel(PanelType.HeaderSection , true, () =>
            {
                SystemManager.Instance.ShowPanel(PanelType.DashCompetition);
            });
        }
    }
    
    public void CheckFishBtn()
    {
        claimObj.gameObject.SetActive(false);
        if (!FishBtn.interactable) return;

        // 时间窗初始化统一交给 FishInfoController（首页/结算页共用一份，避免各写一套）
        FishInfoController.Instance.EnsureFishTimeWindow();

        bool fishOpen = FishInfoController.Instance.GetOpenFishFunction();
        FishBtn.gameObject.SetActive(fishOpen);
        FishBtn.gameObject.transform.parent.gameObject.SetActive(fishOpen);

        if (!FishInfoController.Instance.IsOpen()) return;

        bool isJustUnlocked = false;
        // 主要针对模式2（拼字玩法）进行防蹭分拦截
        if (GameDataManager.Instance.UserData.levelMode == 2)
        {
            int playedStage = ChessStageController.Instance.CurrStageData.StageId; // 刚打完的关卡
            int unlockStage = AppGameSettings.UnlockRequirements.FishOpenLevel;    // 解锁关卡（通关第 38 关后，进度到 39）

            // 进度语义：通关 N 关后 CurrentChessStage = N+1，
            // 所以「刚打完 38 关、进度变 39」这一局就是新鲜解锁的结算局
            if (playedStage == unlockStage - 1 && GameDataManager.Instance.UserData.CurrentChessStage == unlockStage)
            {
                isJustUnlocked = true;
                Debug.Log($"[捕鱼防蹭分] 刚打完第{playedStage}关新鲜解锁捕鱼，绝不将本局进度白送给比赛！");
            }
        }

        if (isJustUnlocked) return;

        // 本关通关词量（= 本次"通关节点"的 S）
        int passedWords = GetPassedWords();
        if (passedWords <= 0) return;

        // ① 累加本轮比赛进度
        GameDataManager.Instance.FishUserSave.UpdateFishProgress(passedWords);

        // ② 通关节点刷新活动进度（玩家通关 / 进入主页 / 进入活动页 三处之一）
        FishInfoController.Instance.RefreshRaceProgress(FishInfoController.RaceRefreshReason.PlayerPass, passedWords);

        // ★ 拼字结算页上本轮竞速刚好结束（如本关通关词量让玩家到达终点）→ 立即上报竞速成就：
        //   原先只在进竞速活动弹 MatchSuccess / CompetitionFail 时才上报，结算页上永远不会「完成竞速成就」，
        //   横幅也就弹不出来。这里提前上报，让本页的成就横幅环节（PlayRewardSequence → InitFinishAchieveTable）
        //   立即弹出竞速成就横幅（弹出即 Claim 归档；之后结算页再调 Report 由 achieveCounted 防重）。
        var save = GameDataManager.Instance.FishUserSave;
        if (save != null && save.isRoundOver && !save.achieveCounted)
        {
            FishInfoController.Instance.ReportKoiAchievements();
            if (save.achieveCounted)
            {
                // 成就状态与本局计数标记立即落盘，避免玩家在竞速结算前退出导致下次重复计数
                GameDataManager.Instance.AchieveSaveDataList.SaveData();
                save.SaveData();
            }
        }
    }

    /// <summary>上次已采样的关卡标识（关卡号×10+玩法）：RefreshEntryState 会重复调用，避免同一关重复采样</summary>
    private int _lastSpeedSampleKey = -1;

    /// <summary>本关通关的词量（各玩法口径不同：方块消 / 六边形取已消词数，拼字取词组数）</summary>
    private int GetPassedWords()
    {
        var user = GameDataManager.Instance?.UserData;
        if (user == null) return 0;

        switch (user.levelMode)
        {
            case 1:
            case 3:
                return StageHexController.Instance != null ? StageHexController.Instance.LimitPuzzlecount : 0;
            case 2:
                return ChessStageController.Instance != null && ChessStageController.Instance.CurrStageInfo != null
                    ? ChessStageController.Instance.CurrStageInfo.PhraseGroups.Count
                    : 0;
        }
        return 0;
    }

    /// <summary>当前结算页对应的关卡号（用于采样去重）</summary>
    private int GetSettleStageId()
    {
        var user = GameDataManager.Instance?.UserData;
        if (user == null) return -1;

        if (user.levelMode == 2)
        {
            return ChessStageController.Instance != null && ChessStageController.Instance.CurrStageData != null
                ? ChessStageController.Instance.CurrStageData.StageId
                : -1;
        }
        return StageHexController.Instance != null ? StageHexController.Instance.CurrentStage : -1;
    }

    /// <summary>
    /// 记录本次通关的答词速度采样（词/秒 = 通关词量÷通关时长）。关卡号到「解锁前 9 关」后才开始攒样本，
    /// 与活动是否解锁无关——提前攒好，解锁时 V' 直接可用。
    /// ★ 2026-12-15 补充：仅「全新开局 + 未跳关」的完整通关计入；视频跳关、带进度续玩
    ///   这关的速度无效，不写入采样（否则时长被压短/只覆盖后半段，V 虚高带崩 AI）。
    /// </summary>
    private void TryRecordPassSpeed()
    {
        if (FishInfoController.Instance == null) return;

        float vBefore = FishInfoController.Instance.GetPlayerSpeed();
        float freshSampleV = 0f;   // 本关真实写入的 V 采样（词/秒），0 = 未写入

        // 每关通关统一打印一次当前生效 V：V 变了不带括号，没变则在括号中写明原因。
        // 放在统一入口，才能覆盖所有门槛（跳关/续玩/去重/时长/窗口/词量）。
        void LogCurrentV(string noChangeReason)
        {
            float vAfter = FishInfoController.Instance.GetPlayerSpeed();
            var samples = GameDataManager.Instance.FishUserSave.speedSamples;
            string samplesText = samples != null && samples.Count > 0
                ? string.Join(", ", samples.ConvertAll(x => x.ToString("F3")))
                : "无";
            Debug.Log($"[Fish][竞速采样] 最近9条样本({(samples?.Count ?? 0)}条): [{samplesText}]");
            if (Mathf.Abs(vAfter - vBefore) > 0.0001f)
            {
                Debug.Log($"[Fish][竞速采样] 通关后当前V={vAfter:F3} 词/秒 V已更新");
                return;
            }
            if (string.IsNullOrEmpty(noChangeReason))
            {
                noChangeReason = freshSampleV > 0f
                    ? $"中位数惯性：本关新采样 {freshSampleV:F3} 词/秒未挤入中位数（9条中需 ≥5 条高于现值才会上升、低于现值才会下降）"
                    : "V采样未写入";
            }
            Debug.Log($"[Fish][竞速采样] 通关后当前V={vAfter:F3} 词/秒（{noChangeReason}）");
        }

        // ★ 本关速度无效（跳关 / 带进度续玩）→ 不采样（速度与通关时长都不记）
        if (!FishInfoController.Instance.CanRecordSpeedForJustFinishedLevel())
        {
            Debug.Log("[Fish][竞速采样] 本关非完整通关（跳关或带进度续玩），速度不计入");
            LogCurrentV("本关非完整通关（跳关或带进度续玩），未采样");
            return;
        }

        // 去重键带上玩法，避免不同玩法同关卡号互相顶掉
        int stageId = GetSettleStageId();
        int mode = GameDataManager.Instance?.UserData != null ? GameDataManager.Instance.UserData.levelMode : 0;
        int sampleKey = stageId * 10 + mode;
        if (stageId > 0 && sampleKey == _lastSpeedSampleKey)
        {
            LogCurrentV("同一关重复结算（已去重），未采样");
            return;
        }

        // 本次完整通关耗时（本关定格时长），用于计算答词速度 V = 时长/词量
        int seconds = FishInfoController.Instance.GetJustFinishedLevelSeconds();
        if (seconds <= 0)
        {
            LogCurrentV("取不到本关通关时长（秒数≤0），未采样");
            return;
        }

        // 答词速度 V 采样仍需在「解锁前 9 关」窗口内才攒
        string vReason = null;
        if (FishInfoController.Instance.InSpeedSampleWindow())
        {
            int passedWords = GetPassedWords();
            if (passedWords > 0)
            {
                freshSampleV = seconds / (float)passedWords;
                FishInfoController.Instance.RecordLevelSpeed(passedWords, seconds);
            }
            else
            {
                vReason = "本关通关词量为0，V采样未写入";
            }
        }
        else
        {
            vReason = $"进度未进入速度采样窗口（需通关 > 第{FishInfoController.Instance.SpeedSampleStartLevel}关），V采样未写入";
        }
        _lastSpeedSampleKey = sampleKey;

        LogCurrentV(vReason);
    }

    /// <summary>
    /// 结算页锦鲤（竞速）入口刷新（2026-12-24 口径）：
    ///   1) 未解锁前整块隐藏入口，不显示带锁态 / 动态「第X关」文案；
    ///   2) 解锁条件同前：进度到 39（或老用户豁免）且速度采样≥9；
    ///   3) 已解锁后沿用活动时间窗（每天 8:00 开、次日 0:00 关）。
    /// 保留 <see cref="allowLockedEntry"/> 参数仅为兼容既有调用，语义上未解锁一律隐藏。
    /// </summary>
    public void RefreshEntryState(bool allowLockedEntry = true)
    {
        if (FishBtn == null || GameDataManager.Instance == null || GameDataManager.Instance.UserData == null) return;

        // ★ 答词速度采样（活动解锁前 9 关就开始）：结算页一进来就记一条，
        //   与解锁状态 / 入口显隐无关。未解锁时入口整块隐藏、CheckFishBtn 不会执行，
        //   所以采样挂在这里，而不是 CheckFishBtn 里。
        TryRecordPassSpeed();

        bool isUnlocked = FishInfoController.Instance.IsOpen();
        Transform parent = FishBtn.transform.parent;

        // 未解锁：整块隐藏入口，收起锁图标与所有活动状态
        if (!isUnlocked)
        {
            HideFishEntry();
            return;
        }

        // 已解锁：先补一份竞速时间窗，否则 GetOpenFishFunction() 恒 false → 入口永远不出现
        FishInfoController.Instance.EnsureFishTimeWindow();
        bool isVisible = FishInfoController.Instance.GetOpenFishFunction();
        if (parent != null) parent.gameObject.SetActive(isVisible);
        if (!isVisible) return;

        FishBtn.interactable = true;
        if (LockObj != null) LockObj.SetActive(false);

        Image fishIcon = matchfishImage;
        if (fishIcon != null)
        {
            Color c = fishIcon.color;
            c.a = 1f;
            fishIcon.color = c;
        }

        CheckFishBtn();
    }

    /// <summary>
    /// 未解锁时整块隐藏锦鲤入口：按钮、父节点、锁图标、「第X关」文本与底板、排名/领取/网络状态一并收起。
    /// 保留 ShowLockedState 方法名仅为兼容既有调用点，语义已改为隐藏（不再展示锁态）。
    /// </summary>
    public void ShowLockedState(bool showTimeBg = true)
    {
        HideFishEntry();
    }

    private void HideFishEntry()
    {
        if (FishBtn != null)
        {
            FishBtn.interactable = false;
            FishBtn.gameObject.SetActive(false);
            Transform parent = FishBtn.transform.parent;
            if (parent != null) parent.gameObject.SetActive(false);
        }
        if (LockObj != null) LockObj.SetActive(false);
        if (fishTime != null)
        {
            fishTime.gameObject.SetActive(false);
            if (fishTime.transform.parent != null)
            {
                Image bg = fishTime.transform.parent.GetComponent<Image>();
                if (bg != null) bg.enabled = false;
            }
        }
        if (rankimage != null) rankimage.gameObject.SetActive(false);
        if (claimObj != null) claimObj.gameObject.SetActive(false);
        if (fishwifiimage != null) fishwifiimage.gameObject.SetActive(false);
    }
    

    public void UpdateFishTime(string time="")
    {
        //  1. 未解锁：整块隐藏入口（不再显示锁图标 / 「第X关」文案）
        if (!FishInfoController.Instance.IsOpen())
        {
            HideFishEntry();
            return; 
        }
        //  断网态由 UpdateFishRank 统一渲染（隐藏文本），这里不要反向点亮文本
        if (!GameCoreManager.Instance.IsNetworkActive) return;

        //  2. 入口显隐（每天 8:00 开启，次日 0:00 关闭）
        FishBtn.gameObject.SetActive(FishInfoController.Instance.GetOpenFishFunction());

        //  3. 文本按三态重算：倒计时只在「本轮未开启」时出现，
        //     进度中/已完成不能被秒级刷新覆盖成时间串
        UpdateFishRank();
    }
    
    /// <summary>
    /// 结算页竞速入口角标（与大厅入口同一套口径）：
    ///   未解锁 → 锁态；断网 → 断网态；已结束未领 → 感叹号；
    ///   有排名 → "#N"；无排名 → 无角标。
    /// 文本三态（活动剩余时间 / a/X / 已完成）由 FishInfoController.GetEntryText() 统一给出。
    /// </summary>
    public void UpdateFishRank()
    {
        // 1) 未解锁：整块隐藏入口
        if (!FishInfoController.Instance.IsOpen())
        {
            HideFishEntry();
            return;
        }

        var save = GameDataManager.Instance.FishUserSave;
        bool hasRank = save.rank > 0 && !string.IsNullOrEmpty(save.roundstarttime);

        // 2) 断网：断网态
        if (!GameCoreManager.Instance.IsNetworkActive)
        {
            if (fishwifiimage != null) fishwifiimage.gameObject.SetActive(true);
            HideRankBadge();
            if (claimObj != null) claimObj.gameObject.SetActive(false);
            SetFishTimeVisible(false);
            return;
        }

        if (fishwifiimage != null) fishwifiimage.gameObject.SetActive(false);
        if (claimObj != null) claimObj.gameObject.SetActive(false);

        // 3) 角标：感叹号 / #N / 无
        if (hasRank && FishInfoController.Instance.RoundFishIsOver() && !save.iscliam)
        {
            ShowExclamBadge();
        }
        else if (hasRank)
        {
            ApplyRankBadge(save.rank);
        }
        else
        {
            HideRankBadge();
        }

        // 4) 文本：未开启活动=活动剩余时间 / 进度中=a/X / 完成=已完成
        ApplyEntryText();
    }

    /// <summary>
    /// 抓取「本局进度更新前」的入口文本并冻结显示（拼字结算页在 RefreshEntryState 之前调用）。
    /// 冻结期间 UpdateFishRank / UpdateFishTime 等所有刷新都显示旧值，直到 <see cref="ReleaseHeldEntryText"/>。
    /// </summary>
    public void CapturePreviousEntryText()
    {
        _holdPreviousEntryText = false;
        _previousEntryText = null;
        // 只有已加入竞速回合（roundstarttime 非空）时入口显示的才是 a/X 进度；
        // 未加入时显示的是「活动剩余倒计时」，不属于进度，不能被冻结
        var save = GameDataManager.Instance != null ? GameDataManager.Instance.FishUserSave : null;
        if (save == null || string.IsNullOrEmpty(save.roundstarttime) || FishInfoController.Instance == null)
            return;

        string text = FishInfoController.Instance.GetEntryText();
        // 只冻结「进度中」的 a/X 文本；「已完成」无需冻结
        if (string.IsNullOrEmpty(text) || !text.Contains("/")) return;

        _previousEntryText = text;
        _holdPreviousEntryText = true;
    }

    /// <summary>解除旧进度冻结，并立即刷新为现在的进度值</summary>
    public void ReleaseHeldEntryText()
    {
        if (!_holdPreviousEntryText) return;
        _holdPreviousEntryText = false;
        _previousEntryText = null;
        UpdateFishRank();
    }

    private void OnDisable()
    {
        // 兜底：结算页提前关闭 / 飞入动效被打断时，不能让旧进度冻结残留到下次进入
        _holdPreviousEntryText = false;
        _previousEntryText = null;
    }

    /// <summary>入口文本三态渲染（活动剩余时间 / a/X / 已完成），空串则隐藏</summary>
    private void ApplyEntryText()
    {
        if (fishTime == null) return;

        // 冻结期间钉在「上一次更新前」的进度值，飞入动效完成后再刷成现在的值
        string text = _holdPreviousEntryText
            ? _previousEntryText
            : FishInfoController.Instance.GetEntryText();
        if (string.IsNullOrEmpty(text))
        {
            SetFishTimeVisible(false);
            return;
        }

        SetFishTimeVisible(true);
        fishTime.text = text;
    }

    private void SetFishTimeVisible(bool visible)
    {
        if (fishTime == null) return;
        fishTime.gameObject.SetActive(visible);
        if (fishTime.transform.parent != null)
        {
            Image bg = fishTime.transform.parent.GetComponent<Image>();
            if (bg != null) bg.enabled = visible;
            // 只收文本与底板，父节点保持 active —— 否则后续 ShowLockedState 再打开文本会看不到
        }
    }

    private void HideRankBadge()
    {
        if (rankimage != null) rankimage.gameObject.SetActive(false);
        if (rankcount != null)
        {
            rankcount.text = "";
            RestoreRankCountFontSize();
        }
    }

    private void ApplyRankBadge(int rank)
    {
        if (rankimage == null || rankcount == null) return;

        switch (rank)
        {
            case 1:
                rankimage.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("fishbtnred");
                break;
            case 2:
                rankimage.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("fishbtnblue");
                break;
            case 3:
                rankimage.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("fishbtngreen");
                break;
            default:
                rankimage.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("fishbtngrey");
                break;
        }

        RestoreRankCountFontSize();
        rankimage.gameObject.SetActive(true);
        rankcount.text = "#" + rank;   // 与莲心榜统一格式
    }

    /// <summary>
    /// 感叹号角标（可进结算）。gan 图自带感叹号样式 → 只换 sprite、清空文本，
    /// 不再用 "!" 文本拼（文本会叠在图上）。图集缺图时回退灰底 + 文本。
    /// </summary>
    private void ShowExclamBadge()
    {
        if (rankimage == null) return;

        Sprite exclam = AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas(FishExclamSprite);
        if (exclam != null)
        {
            rankimage.sprite = exclam;
            rankimage.gameObject.SetActive(true);
            if (rankcount != null)
            {
                rankcount.text = "";
                RestoreRankCountFontSize();
            }
            return;
        }

        Debug.LogWarning("[MatchFishTable] UI_Universal 缺少感叹号图 " + FishExclamSprite + "，回退到灰底+文本");
        if (rankcount == null) return;

        rankimage.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas(FishExclamFallbackSprite);
        rankimage.gameObject.SetActive(true);

        if (rankCountDefaultFontSize < 0)
        {
            rankCountDefaultFontSize = rankcount.fontSize;
            rankCountDefaultBestFit = rankcount.resizeTextForBestFit;
        }
        // prefab 开了 BestFit，fontSize 会被忽略，感叹号放大前先关掉
        rankcount.resizeTextForBestFit = false;
        rankcount.fontSize = Mathf.RoundToInt(rankCountDefaultFontSize * 1.25f);
        rankcount.text = "!";
    }

    private void RestoreRankCountFontSize()
    {
        if (rankcount == null) return;
        if (rankCountDefaultFontSize < 0)
        {
            rankCountDefaultFontSize = rankcount.fontSize;
            rankCountDefaultBestFit = rankcount.resizeTextForBestFit;
        }
        rankcount.resizeTextForBestFit = rankCountDefaultBestFit;
        rankcount.fontSize = rankCountDefaultFontSize;
    }
    
    
    /// <summary>
    /// 播放竞速进度更新动画
    /// </summary>
    public void ShowFishWordAnim()
    { 
        GameObject taskyu = Instantiate(matchfishImage.gameObject,matchfishImage.transform);
        taskyu.transform.localScale=new Vector3(0.8f,0.8f,0.8f);
        taskyu.transform.SetAsLastSibling();
        taskyu.transform.localPosition=new Vector3(-165f,165f,0f);
        CanvasGroup canvas = taskyu.GetComponent<CanvasGroup>();
        if (canvas == null)
        {
            canvas = taskyu.AddComponent<CanvasGroup>();
        }
        canvas.alpha = 0f;
        var midPos = (matchfishImage.transform.localPosition + taskyu.transform.localPosition) / 2;
        var BezierMidPos = (midPos + taskyu.transform.localPosition) / 2 + Vector3.left * 50;
        Vector3[] MovePoints = CustomFlyInManager.Instance.CreatTwoBezierCurve(taskyu.transform.localPosition,matchfishImage.transform.localPosition,BezierMidPos).ToArray();
        
        canvas.DOFade(1, 0.3f).OnComplete(() =>
        {
            taskyu.transform.DOLocalPath(MovePoints, 0.5f).OnComplete(() =>
            {
                matchEffect.gameObject.SetActive(true);
                Destroy(taskyu);
                // 飞入竞速动效落点 → 立即把入口进度从「上一次更新前」切到「现在」的进度值
                ReleaseHeldEntryText();
            });
            
            canvas.DOFade(1, 0.4f).OnComplete(() =>
            {
                AudioManager.Instance.PlaySoundEffect("levelOverLimitwordAward");
                matchfishImage.transform.DOScale(new Vector3(1.2f,1.15f,1.15f), 0.3f).OnComplete(() =>
                {
                    matchfishImage.transform.DOScale(Vector3.one, 0.2f);
                });
            });
        });
    }
}
