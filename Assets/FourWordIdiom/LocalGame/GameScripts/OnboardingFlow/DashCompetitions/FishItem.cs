using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using Spine;
using Spine.Unity;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UI;

public class FishItem : MonoBehaviour
{
    public Image line;
    [SerializeField] private Image box;
    [SerializeField] private Transform fishtrans;
    [SerializeField] private Transform fishtransparent;
    [SerializeField] private Transform targettrans;
    [SerializeField] private Image ainamebg;
    [SerializeField] private Text userName;
    [SerializeField] private Text userLevel;
    [SerializeField] private Text targetcount;
    [SerializeField] private Image NameImage; 
    public Image wordbg;
    [SerializeField] private Image RankImage;
    private DashCompetition dashparent;
    [HideInInspector] public FishAISaveData  fishaiSaveData;
    private GameObject fish01Spine;
    private GameObject fish02Spine;
    
    private ObjectPool objectPoolBox; // 对象池实例
    
    private bool curisai;
    private float startx;
    private float distanceX;
    private int offlevel;
    private RectTransform targetRect;
    private RectTransform fishRect;
    private GameObject spinefishitem;
    //[SerializeField] private float moveSpeed = 350f;
    [HideInInspector] public bool isclaim = false;

    /// <summary>
    /// 鱼本体节点（prefab 里名为 shadow）的原始缩放。fishtrans 序列化指向的正是该节点，
    /// 鱼身（fishicon）与词量气泡（wordbg）都是它的子节点；iPad 上美术给了 1.1 倍，不能写死 Vector3.one。
    /// </summary>
    private Vector3 _shadowBaseScale = Vector3.one;
    /// <summary>未开局时的隐藏态（缩放到 0）：数据重绑 / 对象池复用后会走 InitUI，需要重新应用</summary>
    private bool _shadowHidden;
    /// <summary>只接管缩放 tween，避免 DOKill 把同节点上的移动 tween（DOAnchorPosX）一起杀掉</summary>
    private Tweener _shadowScaleTween;
    /// <summary>
    /// 只接管移动 tween：fishRect 即 fish 本体（prefab 的 shadow / fishtrans），
    /// 不能对 fishRect.DOKill()——那会把同节点上 PlayShadowGrow 的 DOScale 缩放 tween 一起杀掉，
    /// 鱼会停在「缩小到一半」的尺寸继续移动（概率触发，见 KillMoveTween）。
    /// </summary>
    private Tweener _activeMoveTween;

    /// <summary>AI 鱼 nameText / level 的「索引 1 Outline」颜色：hsla(219,100%,22%,1) = #002770</summary>
    private static readonly Color AiNameOutlineColor = new Color(0f, 39f / 255f, 112f / 255f, 1f);
    /// <summary>玩家鱼 nameText / level 的「索引 1 Outline」颜色：hsla(152,90%,20%,1) = #056136</summary>
    private static readonly Color PlayerNameOutlineColor = new Color(5f / 255f, 97f / 255f, 54f / 255f, 1f);
 
    private void InitSpine()
    {
        if (fish01Spine == null)
        {
            fish01Spine = Resources.Load<GameObject>("Effect_Fish01");
        }
        
        if (fish02Spine == null)
        {
            fish02Spine = Resources.Load<GameObject>("Effect_Fish02");
        }

        if (objectPoolBox == null)
        {
            // 初始化对象池
            objectPoolBox = new ObjectPool(fish01Spine.gameObject, ObjectPool.CreatePoolContainer(transform, "Fish01Pool"));
        }

    }
    
    private void LoadPanelUI()
    {
        // 鱼本体（shadow=fishtrans）的目标缩放，与下面三处赋值共用同一个值，避免"设置的节点"与"记录基准的节点"不一致。
        Vector3 baseScale = UIUtilities.IsiPad() ? new Vector3(1.1f, 1.1f, 1.1f) : Vector3.one;
        if (UIUtilities.IsiPad())
        {
            Vector3 ipadvetor = baseScale;
            box.transform.parent.transform.localScale = ipadvetor;
            // ★ 用 fishtrans 本身赋值（语义即 shadow），不再绕 fishtransparent.parent，防止层级/引用偏差导致 fishtrans 仍停留在隐藏态 0
            if (fishtrans != null) fishtrans.localScale = ipadvetor;
            else fishtransparent.parent.transform.localScale = ipadvetor;
            NameImage.transform.localScale = ipadvetor;
            line.sprite = LoadtaskIcon("bigfishline");
            //wordbg.transform.localScale = ipadvetor;    
        }
        else
        {
            if (fishtrans != null) fishtrans.localScale = baseScale;
            else fishtransparent.parent.transform.localScale = baseScale;
            box.transform.parent.transform.localScale = baseScale;
            NameImage.transform.localScale = baseScale;
            //wordbg.transform.localScale = Vector3.one;
            line.sprite = LoadtaskIcon("fishline");
        }

        // ★ 记录鱼本体（shadow）的原始缩放：直接用上面确定的目标值，
        //   不读 fishtrans.localScale——对象池复用时它可能正停在上一局的隐藏态(0)或放大中间态，读进来会把基准污染成小值，
        //   导致 PlayShadowGrow/ResetShadowScale 把鱼恢复成一个极小的尺寸。
        _shadowBaseScale = baseScale;
    }

    public void SetAiFishData(FishAISaveData data,DashCompetition daparent)
    {
        InitSpine();
        LoadPanelUI();
        curisai = true;
        fishaiSaveData = data;
        dashparent = daparent;
        UpdateFishLocation();
        //objectPool=bjectPool;
        InitUI();
        
    }

    private void UpdateFishLocation()
    {
        targetRect = targettrans.transform.GetComponent<RectTransform>();
        fishRect = fishtrans.transform.GetComponent<RectTransform>();
        
        if (distanceX <= 0)
        {
            startx = fishRect.anchoredPosition.x;
            //float totalWidth = GetComponent<RectTransform>().rect.width*UIUtilities.GetScreenRatio();
            float totalWidth = transform.parent.GetComponent<RectTransform>().rect.width-230;
            distanceX = totalWidth -targetRect.rect.width-fishRect.rect.width;
            // 计算水平距离（基于锚点坐标系）
            //distanceX = Mathf.Abs( targetRect.anchoredPosition.x-fishRect.anchoredPosition.x);
            Debug.Log($"[Fish] {(curisai ? "机器人" : "玩家")}[{(curisai && fishaiSaveData != null ? fishaiSaveData.ainame : "自己")}] " +
                      $"赛道距离初始化: 父容器宽={totalWidth:F1}, 终点标宽={targetRect.rect.width:F1}, 鱼宽={fishRect.rect.width:F1}, " +
                      $"distanceX={distanceX:F2}, 起点startx={startx:F2}");
            // 像素 distanceX 仅用于本文件 UI 定位（2026-12-17 起 Controller 已删除 ×N/M 折算，不再依赖任何像素/水道长度）。
        }
    }
    
    public void SetUserFishData(DashCompetition daparent)
    {
        InitSpine();
        LoadPanelUI();
        curisai = false;
        dashparent = daparent;
        UpdateFishLocation();
        InitUI();
    }

    public void InitUI()
    {
        // ★ nameText / level 上「索引 1 的 Outline」按身份着色：AI 蓝 #002770、玩家绿 #056136。
        //   prefab 里两个 Text 各挂了两个 Outline（索引 0 白底、索引 1 主色），且 AI/玩家共用同一 prefab，
        //   所以必须运行时按 curisai 分别设，不能写死在 prefab 上。
        ApplyNameLevelOutlineColor();

        if (curisai)
        {
            // 机器人进度由 FishInfoController 在刷新时机统一推进，这里只负责展示
            if(spinefishitem==null)
                spinefishitem = Instantiate(fish02Spine, fishtransparent);
            
            spinefishitem.GetComponent<SkeletonAnimation>().AnimationState.SetAnimation(0, "idle", true);
            spinefishitem.GetComponent<SkeletonAnimation>().DOPlay();
            //fishSpine = Resources.Load<GameObject>("wightfish");
            userName.text = fishaiSaveData.ainame;
            userLevel.text = $"{MultilingualManager.Instance.GetString("Level")} {fishaiSaveData.ailevel}";
            targetcount.text = fishaiSaveData.Puzzleprogress.ToString();
        }
        else
        {
            if(spinefishitem==null)
                spinefishitem = Instantiate(fish01Spine, fishtransparent);
            
            
            spinefishitem.GetComponent<SkeletonAnimation>().AnimationState.SetAnimation(0, "idle", true);
            spinefishitem.GetComponent<SkeletonAnimation>().DOPlay();
          
            //fishIcon.sprite = LoadtaskIcon("rightfish");
            if (string.IsNullOrEmpty(GameDataManager.Instance.UserData.UserName))
            {
                GameDataManager.Instance.UserData.UserName = FishInfoController.Instance.GeneratePlayerName();
                AnalyticMgr.NameChange(GameDataManager.Instance.UserData.UserName);
            }
            // ★ 玩家自己的名称恒定显示「你」，不展示账号昵称（AI 分支仍显示 ainame）
            userName.text = "你";
            userLevel.text= $"{MultilingualManager.Instance.GetString("Level")} {GameDataManager.Instance.UserData.CurrentHexStage}"; 
            targetcount.text = GameDataManager.Instance.FishUserSave.Puzzleprogress.ToString();
        }
        ainamebg.gameObject.SetActive(curisai);
       
        isclaim = false;

        // ★ 进入界面即显示鱼：每次数据重绑（对象池复用、AI 数据二次赋值都会走 LoadPanelUI → InitUI）
        //   都把 shadow 恢复为原始缩放，避免沿用对象池上一次残留的隐藏态(0)
        ResetShadowScale();

        userLevel.transform.DOMoveZ(0, 0.5f).OnComplete(() =>
        {
            FishMove(out float waittime);
            
            userLevel.transform.DOMoveZ(0,waittime-0.4f).OnComplete(() =>
            {
                // 与 UpdateUI 口径一致：词进度为 0（比赛刚开始/未开始）时不显示名次背景与 rankbg，
                // 否则开局瞬间第一名/第二名/第三名的 rankbg 会提前亮出来。
                int rank = curisai
                    ? (fishaiSaveData.Puzzleprogress > 0 ? fishaiSaveData.rank : 0)
                    : (GameDataManager.Instance.FishUserSave.Puzzleprogress > 0 ? GameDataManager.Instance.FishUserSave.rank : 0);

                switch (rank)
                {
                    case 1:
                        wordbg.sprite = LoadtaskIcon("targetred");
                        RankImage.sprite= LoadtaskIcon("rank1");
                        RankImage.gameObject.SetActive(true);
                        break;
                    case 2:
                        wordbg.sprite = LoadtaskIcon("targetblue");
                        RankImage.sprite = LoadtaskIcon("rank2");
                        RankImage.gameObject.SetActive(true);
                        break;
                    case 3:
                        wordbg.sprite = LoadtaskIcon("targetgreen");
                        RankImage.sprite = LoadtaskIcon("rank3");
                        RankImage.gameObject.SetActive(true);
                        break;
                    case 4:
                    case 5:
                    case 0:
                        wordbg.sprite = LoadtaskIcon("targetgrey");
                        RankImage.gameObject.SetActive(false);
                        break;

                }
            });
            
        });
    }

    /// <summary>
    /// 给 nameText / userLevel 两个 Text 上「索引 1 的 Outline」着色（索引 0 是白色底描边，不动）。
    /// 用 GetComponents&lt;Outline&gt;()[1] 而不是按名字找，是因为这两个 Text 各挂了两个 Outline，
    /// prefab 上的顺序是白底（0）+ 主色（1），策划口径明确改索引 1。
    /// </summary>
    private void ApplyNameLevelOutlineColor()
    {
        Color color = curisai ? AiNameOutlineColor : PlayerNameOutlineColor;
        SetSecondOutline(userName, color);
        SetSecondOutline(userLevel, color);
    }

    private static void SetSecondOutline(Text text, Color color)
    {
        if (text == null) return;
        Outline[] outlines = text.GetComponents<Outline>();
        if (outlines.Length > 1)
            outlines[1].effectColor = color;
        else
            Debug.LogWarning($"[Fish] {text.name} 的 Outline 数量不足 2（当前 {outlines.Length}），无法着色索引 1");
    }

    /// <summary>
    /// （已停用）旧流程「未点开始时把鱼本体 shadow 缩到 0」。
    /// 2026-12-24 起进入竞速界面即显示鱼、开轮在 CompetitionStart 完成，不再调用本方法；
    /// 保留仅为兼容，勿再用于进入界面的隐藏态。
    /// </summary>
    public void HideShadowImmediate()
    {
        _shadowHidden = true;
        if (fishtrans == null) return;
        KillShadowScaleTween();
        fishtrans.localScale = Vector3.zero;
    }

    /// <summary>点「开始」：鱼在 duration 秒内从 0 放大回原始缩放（默认 0.2s）</summary>
    public void PlayShadowGrow(float duration = 0.2f)
    {
        _shadowHidden = false;
        if (fishtrans == null) return;
        EnsureBaseScaleValid();
        KillShadowScaleTween();
        fishtrans.localScale = Vector3.zero;
        _shadowScaleTween = fishtrans.DOScale(_shadowBaseScale, Mathf.Max(0.01f, duration))
                                      .SetEase(Ease.OutQuad)
                                      .OnComplete(() => _shadowScaleTween = null);
    }

    /// <summary>本局已开局（中途进面板 / 冷启动回到面板）：直接恢复原始缩放，不播放大动画</summary>
    public void ResetShadowScale()
    {
        _shadowHidden = false;
        if (fishtrans == null) return;
        EnsureBaseScaleValid();
        KillShadowScaleTween();
        fishtrans.localScale = _shadowBaseScale;
    }

    /// <summary>
    /// 兜底：基准缩放必须接近 1（正常为 1 或 iPad 的 1.1）。
    /// 若被异常写成 0 或极小值，重置为 1 并打日志，避免鱼被恢复成"缩放很小"。
    /// </summary>
    private void EnsureBaseScaleValid()
    {
        if (_shadowBaseScale.x < 0.5f || _shadowBaseScale.y < 0.5f || _shadowBaseScale.z < 0.5f)
        {
            Debug.LogWarning($"[Fish] fishtrans 基准缩放异常 ({_shadowBaseScale}), 已重置为 1（防止鱼缩放很小）");
            _shadowBaseScale = Vector3.one;
        }
    }

    /// <summary>只杀缩放 tween：同节点上还有 FishMove 的 DOAnchorPosX，整体 DOKill 会把移动也打断</summary>
    private void KillShadowScaleTween()
    {
        if (_shadowScaleTween != null && _shadowScaleTween.IsActive())
            _shadowScaleTween.Kill();
        _shadowScaleTween = null;
    }

    /// <summary>
    /// 只杀移动 tween。★ 不能对 fishRect 调 DOKill()：fishRect 就是 fish 本体
    /// （prefab 的 shadow / fishtrans），点「开始」的 PlayShadowGrow 在该节点上跑 DOScale(0→原尺寸, 0.2s)，
    /// 每 2s 的 UpdateAllFishUI → UpdateUI → FishMove 若落在这 0.2s 窗口内，DOKill() 会把缩放 tween
    /// 一起杀掉且不会触发 OnComplete → 鱼停在缩小到一半的尺寸继续移动（概率触发）。
    /// 缩放 tween 由 <see cref="KillShadowScaleTween"/> 单独管理。
    /// </summary>
    private void KillMoveTween()
    {
        if (_activeMoveTween != null && _activeMoveTween.IsActive())
            _activeMoveTween.Kill();
        _activeMoveTween = null;
    }

    public void UpdateUI(bool ismove=true, float moveSeconds=0f)
    {
        float duration = ismove ? 1.0f : 0.5f;
        if (curisai)
        {
            if (!FishInfoController.Instance.RoundFishIsOver() && fishaiSaveData.Puzzleprogress < AppGameSettings.FishTargetWordCount)
            {
                // 机器人进度已在刷新时机统一推进，这里只同步展示（鱼移动 + 等级/词量）
                FishMove(out float waittime, true, moveSeconds);
                duration=waittime;
                userLevel.text = $"{MultilingualManager.Instance.GetString("Level")} {fishaiSaveData.ailevel}";
                targetcount.text = fishaiSaveData.Puzzleprogress.ToString();
                
                if (fishaiSaveData.Puzzleprogress <= AppGameSettings.FishTargetWordCount)
                {
                    box.gameObject.SetActive(false);
                }
            }
            else
            {
                FishMove(out float waittime, true, moveSeconds);
                duration=waittime;
                targetcount.text = fishaiSaveData.Puzzleprogress.ToString();
            }
            //if(offlevel>fishaiSaveData.ailevel)
            //    FishMove();
        }
        else
        {
            // ★ 玩家自己的名称恒定显示「你」，不展示账号昵称（AI 分支仍显示 ainame）
            userName.text = "你";
            userLevel.text = $"{MultilingualManager.Instance.GetString("Level")} {GameDataManager.Instance.UserData.CurrentChessStage}";
            targetcount.text = GameDataManager.Instance.FishUserSave.Puzzleprogress.ToString();
            if (GameDataManager.Instance.FishUserSave.Puzzleprogress <= AppGameSettings.FishTargetWordCount)
            {
                box.gameObject.SetActive(false);
            }
            // userLevel.transform.DOMoveZ(0, 0.5f).OnComplete(() =>
            // {
                FishMove(out float waittime, ismove, moveSeconds);
                duration=waittime;
            //});
        }
        
        userLevel.transform.DOMoveZ(0,duration).OnComplete(() =>
        {
            int rank = 0;
            if (curisai)
            {
                rank = fishaiSaveData.Puzzleprogress>0? fishaiSaveData.rank:0;
            }
            else
            {
                rank = GameDataManager.Instance.FishUserSave.Puzzleprogress>0? GameDataManager.Instance.FishUserSave.rank:0;
            }

            switch (rank)
            {
                case 1:
                    wordbg.sprite = LoadtaskIcon("targetred");
                    RankImage.sprite = LoadtaskIcon("rank1");
                    RankImage.gameObject.SetActive(true);
                    break;
                case 2:
                    wordbg.sprite = LoadtaskIcon("targetblue");
                    RankImage.sprite = LoadtaskIcon("rank2");
                    RankImage.gameObject.SetActive(true);
                    break;
                case 3:
                    wordbg.sprite = LoadtaskIcon("targetgreen");
                    RankImage.sprite = LoadtaskIcon("rank3");
                    RankImage.gameObject.SetActive(true);
                    break;
                case 4:
                case 5:
                case 0:
                    wordbg.sprite = LoadtaskIcon("targetgrey");
                    RankImage.gameObject.SetActive(false);
                    break;
            }               
        });
    }

    private void FishMove(out float waittime,bool isneedmove=true, float moveSeconds=0f)
    {
        float point = 0, targetx = 0;
        int round= GameDataManager.Instance.FishUserSave.curround;
        // ★ 修复：按轮次取目标词量（原来把 round 当配置 id 查，第 2~4 轮取错）
        int fishTargetWordCount = FishInfoController.Instance.GetRoundTargetWordCount(round);
        int curProgress = fishaiSaveData != null ? fishaiSaveData.Puzzleprogress : GameDataManager.Instance.FishUserSave.Puzzleprogress;
        point = curProgress / (float)fishTargetWordCount;

        // ★ 只在进度真正变化时才打印行动日志：进活动页 / 结算动画会重复调用 FishMove，
        //   进度没变时不再刷屏；移动与词数同步照常执行。
        string progressText = curProgress.ToString();
        bool progressChanged = targetcount == null || targetcount.text != progressText;
        if (targetcount != null) targetcount.text = progressText;
        bool logMove = progressChanged;

        targetx=distanceX*point+startx;

        if (logMove)
        {
            Debug.Log($"[Fish] {(curisai ? "机器人行动" : "玩家行动")}[{(curisai && fishaiSaveData != null ? fishaiSaveData.ainame : "自己")}]: " +
                      $"进度={curProgress}/{fishTargetWordCount}, " +
                      $"point={point:F4}, distanceX={distanceX:F2}, startx={startx:F2}, 目标x={targetx:F2}, 当前x={fishRect.anchoredPosition.x:F2}");
            // ★ 机器人只要游动（包括玩家到达后结算阶段 EnsureArriveFinish 触发的那次），
            //   就把气泡里的词语数量同步为本次移动所用的进度。
            //   原来只有 UpdateUI() 写 targetcount；结算动画直接走 FishMove 不经过 UpdateUI，
            //   于是出现「AI 鱼动了，头顶词数还是旧值」。
            if (curisai && fishaiSaveData != null && targetcount != null)
            {
                Debug.Log($"[Fish] 机器人行动[{fishaiSaveData.ainame}] 词语数量同步: {targetcount.text}/{fishTargetWordCount}");
            }
        }

        if (point > 0&&isneedmove)
        {
            if(Mathf.Approximately(fishRect.anchoredPosition.x, targetx)) {
                if (logMove) Debug.LogWarning("[Fish] 目标位置相同，跳过本次行动");
                waittime = 0;
                return ;
            }            
            
            SkeletonAnimation fishSpine = spinefishitem.GetComponent<SkeletonAnimation>();
            // 播放动画并记录动画时长
            TrackEntry runTrack = fishSpine.AnimationState.SetAnimation(0, "run", true); // 关键点：设置为不循环
            fishSpine.DOPlay();
                
            // 计算移动所需时间（匀速：全程走完按 FullTrackSeconds 秒的恒定速度，位移越长耗时越长）
            float currentX = fishRect.anchoredPosition.x;
            float distance = Mathf.Abs(targetx - currentX);
            float moveDuration = GetMoveDuration(distance, logMove, moveSeconds);
            _activeMoveSeconds = moveDuration;

            // 开始移动（只杀上一条移动 tween，不能用 fishRect.DOKill()，否则会连 shadow 的缩放 tween 一起杀）
            KillMoveTween();
            _activeMoveTween = fishRect.DOAnchorPosX(targetx, moveDuration).OnComplete(() =>
            {
                _activeMoveTween = null;
                _activeMoveSeconds = 0f;
                // 强制切换到idle动画
                TrackEntry idleTrack= fishSpine.AnimationState.SetAnimation(0, "idle", true);
                fishSpine.DOPlay();
            });
            waittime = moveDuration;
            return;
        }
        else
        {
            SkeletonAnimation fishSpine = spinefishitem.GetComponent<SkeletonAnimation>();

            // 开始移动（同样按匀速，替代原来的 0.1s 瞬移贴位，避免"刷新即跳一大格"）
            float distance2 = Mathf.Abs(targetx - fishRect.anchoredPosition.x);
            float moveDuration2 = GetMoveDuration(distance2, logMove);
            if (logMove)
            {
                Debug.Log($"[Fish] {(curisai ? "机器人行动" : "玩家行动")}[{(curisai && fishaiSaveData != null ? fishaiSaveData.ainame : "自己")}] " +
                          $"贴位: {fishRect.anchoredPosition.x:F2}→{targetx:F2}, 距离={distance2:F2}, 时长={moveDuration2:F3}s, 外层等待={Mathf.Min(moveDuration2, 0.5f):F3}s");
            }
            KillMoveTween();
            _activeMoveTween = fishRect.DOAnchorPosX(targetx, moveDuration2).OnComplete(() =>
            {
                _activeMoveTween = null;
                // 强制切换到idle动画
                TrackEntry idleTrack= fishSpine.AnimationState.SetAnimation(0, "idle", true);
                fishSpine.DOPlay();
            });
            waittime = Mathf.Min(moveDuration2, 0.5f);
        }
    }

    /// <summary>
    /// 统一移动时长：所有鱼同一时刻开始、同一时刻到位。
    /// ★ 原来按距离换算（0.2~1.5s），进度高的鱼游得久、低的很快停，进活动页看进度变化时
    ///   就是"一条一条先后到位"，太慢。现在改成固定短时长，四条鱼同步游、同步停。
    ///   distance 仍记录日志便于排查进度，但不再决定时长。
    /// </summary>
    private const float FishMoveSeconds = 0.4f;
    private float _activeMoveSeconds;
    private float GetMoveDuration(float distance, bool log = true, float moveSeconds = 0f)
    {
        float duration = moveSeconds > 0f ? moveSeconds : FishMoveSeconds;
        if (log)
        {
            Debug.Log($"[Fish] 行动距离规则: 距离={distance:F2}, 赛道长={Mathf.Max(1f, distanceX):F2}, " +
                      $"统一时长={duration:F3}s（所有鱼同步到位）");
        }
        return duration;
    }
    
    // private float CalculateMoveDuration(float from, float to) {
    //     float distance = Mathf.Abs(to - from);
    //     return distance / moveSpeed;
    // }

    /// <summary>
    /// ★ 确保鱼移动到当前进度对应的位置（进度=100 时即终点），返回移动所需秒数（0=已在目标位置）。
    /// 供发奖励前等待鱼先到位，避免"鱼没到终点就发奖励"。
    /// </summary>
    public float EnsureArriveFinish()
    {
        if (_activeMoveSeconds > 0f) return _activeMoveSeconds;
        if (fishRect == null) UpdateFishLocation();
        FishMove(out float waittime, true);
        return waittime;
    }

    /// <summary>本条（玩家或机器人）是否真正跑完本轮目标词量</summary>
    private bool HasReachedTarget()
    {
        var save = GameDataManager.Instance.FishUserSave;
        int target = FishInfoController.Instance.GetRoundTargetWordCount(save.curround);
        if (target <= 0) return false;
        int progress = curisai
            ? (fishaiSaveData != null ? fishaiSaveData.Puzzleprogress : 0)
            : save.Puzzleprogress;
        return progress >= target;
    }

    public void FlyBoxToTarget(int rank)
    {
        // ★ 只有「真正跑完目标词量 + 真正晋级（名次 ≤ KoiTurn.UpNumber）」才显示/飞箱：
        //   第 2 轮晋级名额只有 2 个，第 3 名虽「不升不降」仍走 MatchSuccess 领奖，但不算晋级；
        //   第 3 轮第 2 名「只领奖不晋级」同理。未晋级者一律走下方 !showBox 隐藏 box，
        //   既不显示 levelup 晋级图，也不显示宝箱图。
        int round = GameDataManager.Instance.FishUserSave.curround;
        bool isFinalRound = round >= FishInfoController.RoundCount;
        bool reached = HasReachedTarget();
        bool isQualified = reached && FishInfoController.Instance.IsQualified(rank);
        bool showBox = isQualified;

        if (showBox)
        {
            // levelup 是晋级标识，前 3 轮晋级的用 levelup；最后一轮用对应名次的宝箱。
            if (!isFinalRound)
            {
                box.sprite = LoadtaskIcon("levelup");
            }
            else
            {
                // 按名次取对应宝箱；4/5 名没有专属箱子，兜底用第三名箱子位，
                // 避免 default 落到"第一名箱子"造成名次视觉错位。
                GameObject start;
                switch (rank)
                {
                    case 1:
                        start = dashparent.oneBoxImage.gameObject;
                        break;
                    case 2:
                        start = dashparent.twoBoxImage.gameObject;
                        break;
                    case 3:
                    default:
                        start = dashparent.threeBoxImage.gameObject;
                        break;
                }
                box.sprite = start.GetComponent<Image>().sprite;
            }
        }

        // 前三名与 4/5 名都要把本轮标记为已结束（原来只有 case 3 里设置，4/5 名会漏）
        if (rank >= 3)
        {
            GameDataManager.Instance.FishUserSave.isRoundOver = true;
        }

        if (!curisai)
        {
            GameDataManager.Instance.FishUserSave.isRoundOver = true;
            isclaim=true;
        }
        else
        {
            fishaiSaveData.iscliam = true;
            isclaim=true;
        }

        // 未晋级名次（如第 4 名）不显示 box、不播飞箱动画；显式隐藏，避免上一轮残留。
        if (!showBox)
        {
            box.gameObject.SetActive(false);
            return;
        }
        box.gameObject.SetActive(true);
        box.transform.DOLocalMoveX(-48,0.2f);
        //FlyInManager.Instance.FlyInBox(start.transform, box, start, null);
    } 

    private Sprite LoadtaskIcon(string showIcon)
    {
        return AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas(showIcon);
    }

    private void HideBosSpine()
    {
        box.transform.DOLocalMoveX(60,0f);
        box.gameObject.SetActive(false);
        // if (box.childCount>0)
        // {
        //     for (int i = box.childCount - 1; i >= 0; i--)
        //     {
        //         Transform child = box.GetChild(i);
        //         child.gameObject.SetActive(false);
        //         Destroy(child.gameObject);
        //     }
        // }
    }

    public void OnHide()
    {
        if (string.IsNullOrEmpty(GameDataManager.Instance.FishUserSave.roundstarttime))
        {
            float targetx=distanceX*0+startx;
            
            fishRect.anchoredPosition = new Vector2(targetx, fishRect.anchoredPosition.y);
            isclaim = false;
            if (curisai&&fishaiSaveData!=null)
            {               
                fishaiSaveData.iscliam = false;
                fishaiSaveData.Puzzleprogress = 0;
                fishaiSaveData.rank = 0;
            }
            else
            {
                GameDataManager.Instance.FishUserSave.Puzzleprogress = 0;
                GameDataManager.Instance.FishUserSave.rank = 0;
            }
            
            targetcount.text = "0";
            wordbg.sprite = LoadtaskIcon("targetgrey");
            RankImage.gameObject.SetActive(false);
            HideBosSpine();
        }
        else
        {
            FishMove(out float waittime, false);
        }
        
        transform.GetComponent<Animator>().enabled = false;
        wordbg.transform.localScale = Vector3.zero;
        NameImage.GetComponent<RectTransform>().anchoredPosition=new Vector2(-138f,42f);
    }
}