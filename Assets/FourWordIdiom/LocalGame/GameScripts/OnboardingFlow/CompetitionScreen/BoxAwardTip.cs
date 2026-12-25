using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

/// <summary>
/// 竞速活动页（DashCompetition）三个宝箱的「奖励提示条」。
///
/// 它是 commonitem/BoxAwardTip 这个横条（矩形 1003 底板 + 3 个 GiftHengItem）的控制器，
/// **不是弹窗面板**：没有遮罩、不进 SystemManager 的 PanelType 体系。
///
/// 每个宝箱各挂一份：创建时直接实例化在该宝箱（BoxImage）子对象下，
/// 宝箱被布局 / 缩放带动时提示条自动跟随；纵向偏移按名次给
/// （第 1 名宝箱 OneBox 上方 313，第 2/3 名 212，设计定的值）。
///
/// 数据来源：`MatchConfig.csv` 本轮对应名次那一列，与结算页 <see cref="FishInfoController.GetAwardItemsByRank"/>
/// 同源，所以「提示条里看到的」和「结算真正到账的」是同一份配置。这里只展示，不发奖。
///
/// 格子数与底图宽度联动（策划口径）：
/// - 3 项奖励：底图 314 宽，第 1 格（莲花）在上排，第 2 格（道具）左下（x=78.5），第 3 格（金币）右下；
/// - 2 项奖励：底图 212 宽，第 1 格莲花在上、第 2 格金币 / 道具在下（x=105）；
/// - 1 项奖励：底图 212 宽，单格。
/// 代码按项数改底图宽度、按顺序填内容、隐藏多余格，并切换第 2 格的横向位置（105 / 78.5）；
/// **格子的尺寸、锚点、其余坐标由 prefab（美术）决定，代码不碰。**
/// </summary>
public class BoxAwardTip : MonoBehaviour
{
    /// <summary>第 1 名宝箱（OneBox）上方的纵向偏移（设计分辨率像素）</summary>
    private const float FirstBoxOffsetY = 121f;

    /// <summary>第 2/3 名宝箱（twoBox / threeBox）上方的纵向偏移</summary>
    private const float OtherBoxOffsetY = 105f;

    /// <summary>3 项奖励时的底图宽度（= 美术原图 314）</summary>
    private const float TipWidthThree = 314f;

    /// <summary>2 项 / 1 项奖励时的底图宽度（策划给 212）</summary>
    private const float TipWidthTwo = 212f;

    /// <summary>
    /// 第 2 格横向位置（距底图**左边缘**的距离，策划值）：
    /// 2 项时 105，3 项时 78.5（跟第 3 格并排，与底图 314 的四等分对齐）。
    /// ★ 用"距左边缘"而不是 anchoredPosition 原始值：三格锚点不统一（有贴左、有居中），
    ///   换算一次后无论是哪种锚点，格子中心都落在同一处。
    /// </summary>
    private const float SecondSlotXTwo = 105f;
    private const float SecondSlotXThree = 78.5f;

    /// <summary>
    /// 底板（矩形 1003，314×178）底部向下尖角的中心距底板**左边缘**的距离（像素）。
    /// 尖角在九宫格左/下边框内，宽度从 212 切到 314 时位置不变；
    /// prefab 原 pivot.x=0.54735523 × 212 ≈ 116.04 正是指尖角，月榜浮层据此让尖角对准宝箱中心 X。
    /// </summary>
    private const float PointerTipOffsetX = 116.5f;

    /// <summary>
    /// 月榜浮层三个奖励格 icon（shopIcon）的 sizeDelta，按版面顺序 = 第 1/2/3 项（策划口径）：
    /// 85×85 / 55×55 / 70×70。
    /// </summary>
    private static readonly Vector2[] MonthlyIconSizes = new Vector2[]
    {
        new Vector2(85f, 85f),
        new Vector2(55f, 55f),
        new Vector2(70f, 70f),
    };

    /// <summary>月榜浮层第 2 / 第 3 格 GiftHengItem 的 anchoredPosition.x（策划口径 90 / 103.5）。</summary>
    private const float MonthlySecondSlotX = 90f;
    private const float MonthlyThirdSlotX = 103.5f;


    /// <summary>prefab 里的奖励格子（GiftItem），按版面顺序 = 第 1~3 项</summary>
    private readonly List<GiftItem> _slots = new List<GiftItem>();

    /// <summary>待填格的奖励（图标 + 数量文本）</summary>
    private struct RewardPreview
    {
        public Sprite Icon;
        public string Count;

        public RewardPreview(Sprite icon, string count)
        {
            Icon = icon;
            Count = count;
        }
    }

    private RectTransform _rect;
    private int _rank;

    /// <summary>
    /// 奖励数据源模式：false = 竞速（FishInfoController.GetAwardItemsByRank，默认），
    /// true = 禅意榜月榜（OverallRankingManager.GetMonthlyRewards + give_{id} 图标）。
    /// 由 <see cref="BindMonthly"/> 置位，竞速侧 <see cref="Bind"/> 保持默认 false。
    /// </summary>
    private bool _monthlyMode;

    /// <summary>显示动画时长（缩放 0→1）</summary>
    private const float ShowDuration = 0.2f;

    /// <summary>展开后自动收起的等待时间（策划口径 5 秒）</summary>
    private const float AutoHideDelay = 5f;

    /// <summary>隐藏动画时长（缩放 1→0）</summary>
    private const float HideDuration = 0.2f;

    /// <summary>
    /// 逻辑可见态。不能用 gameObject.activeSelf 判断：收起动画要演 0.2s，
    /// 这期间节点还是 active 的，用 activeSelf 会把「正在收起」当成「已展开」，
    /// 导致同一宝箱连点两次时第二次点不响应（被判成收起）。
    /// </summary>
    private bool _isVisible;

    /// <summary>5 秒自动收起的计时句柄（每次 Show 重排，手动收起时杀掉）</summary>
    private Tween _autoHideTween;

    public bool IsShown { get { return _isVisible; } }

    /// <summary>当前展示的名次（1/2/3）</summary>
    public int ShownRank { get { return _rank; } }

    /// <summary>
    /// 实例化后调一次（此时父节点已经是该名次的宝箱节点）：
    /// 缓存 RectTransform、按名次摆好位置、收集 3 个奖励格，并先隐藏。
    /// </summary>
    /// <summary>浮层模式的挂点：被点宝箱 + 跨行置顶的浮层根节点（如 OverallRankingScreen 的 worldAndMonthlyPanel）
    /// + 可视区边界（ScrollRect.viewport，用于 clamp，缺省回退到 overlayRoot）。</summary>
    private RectTransform _overlayBox;
    private RectTransform _overlayRoot;
    private RectTransform _overlayBounds;
    private bool _overlayMode;

    public void Bind(int rank)
    {
        _monthlyMode = false;
        _overlayMode = false;
        _overlayBox = null;
        _overlayRoot = null;
        _overlayBounds = null;
        _rank = rank;
        _rect = transform as RectTransform;

        if (_rect != null)
        {
            // 以宝箱中心为基准：x 居中，y 第 1 名 313 / 其余 212
            _rect.localScale = Vector3.one;
            _rect.anchoredPosition = new Vector2(0f, rank == 1 ? FirstBoxOffsetY : OtherBoxOffsetY);
        }
        else
        {
            Debug.LogWarning("[BoxAwardTip] 根节点不是 RectTransform，无法定位");
        }

        InitSlots();
    }

    /// <summary>
    /// 禅意榜月榜的浮层绑定：不挂在宝箱节点下，而是挂在榜单面板根层，
    /// 按被点 Box 的世界坐标定位并 clamp 在面板内，SetAsLastSibling 保证跨行置顶不被列表遮挡。
    /// 数据源改用 <see cref="OverallRankingManager.GetMonthlyRewards"/> + give_{id} 图标。
    /// </summary>
    public void BindMonthlyOverlay(int rank, RectTransform box, RectTransform overlayRoot,
                                   RectTransform bounds = null)
    {
        _monthlyMode = true;
        _overlayMode = true;
        _overlayBox = box;
        _overlayRoot = overlayRoot;
        _overlayBounds = bounds != null ? bounds : overlayRoot;
        _rank = rank;
        _rect = transform as RectTransform;

        if (_rect != null)
        {
            // 浮层用世界坐标定位，anchor 统一到中心；pivot 在 PlaceOverlay 里按当前宽度设为「尖角」位置
            _rect.anchorMin = new Vector2(0.5f, 0.5f);
            _rect.anchorMax = new Vector2(0.5f, 0.5f);
            _rect.localScale = Vector3.one;
        }
        else
        {
            Debug.LogWarning("[BoxAwardTip] 根节点不是 RectTransform，无法定位");
        }

        InitSlots();
    }

    private void InitSlots()
    {
        _slots.Clear();
        GiftItem[] items = GetComponentsInChildren<GiftItem>(true);
        _slots.AddRange(items);
        // 按「阅读顺序」排：先上排后下排，同一行从左到右。
        // 不能用兄弟顺序（prefab 里是 1 → 上排 → 2 的顺序，跟版面不一致），
        // 也不能按名字（GiftHengItem (2) 这种是 Unity 复制时生成的，美术会改名）。
        _slots.Sort((a, b) => CompareByPosition(_rect, a, b));

        _isVisible = false;
        if (_autoHideTween != null)
        {
            _autoHideTween.Kill();
            _autoHideTween = null;
        }
        gameObject.SetActive(false);
    }

    private static int CompareByPosition(RectTransform root, GiftItem a, GiftItem b)
    {
        RectTransform ra = a.transform as RectTransform;
        RectTransform rb = b.transform as RectTransform;
        if (ra == null || rb == null) return 0;

        // ★ 三个格子的锚点并不统一（有的贴左、有的居中），直接比 anchoredPosition 会把
        //   左右列算错；统一换算到提示条自身的局部坐标再比，美术改版面/锚点都不用动代码。
        Vector3 pa = root != null ? root.InverseTransformPoint(ra.position) : ra.position;
        Vector3 pb = root != null ? root.InverseTransformPoint(rb.position) : rb.position;

        if (Mathf.Abs(pa.y - pb.y) > 0.5f) return pb.y.CompareTo(pa.y); // y 大的在上
        if (Mathf.Abs(pa.x - pb.x) > 0.5f) return pa.x.CompareTo(pb.x); // 同一行从左到右
        return a.transform.GetSiblingIndex().CompareTo(b.transform.GetSiblingIndex());
    }

    /// <summary>点同一个宝箱收起。</summary>
    public void Toggle()
    {
        if (IsShown) Hide();
        else Show();
    }

    /// <summary>按本实例绑定的名次填充奖励并显示。</summary>
    public void Show()
    {
        Fill(_rank);
        if (_overlayMode) PlaceOverlay();

        gameObject.SetActive(true);
        // 同 Canvas 下提到最后：保证压在宝箱贴图之上（宝箱自身还有子节点时也不会被盖住；
        // 浮层模式下即压在榜单所有行之上，跨行置顶）
        transform.SetAsLastSibling();

        // ★ 显示动画：缩放 0 → 1，0.2s（策划口径）。
        //   先 DOKill 再置 0：重复点同一个宝箱时，上一次的缩放补间不能残留，
        //   否则会出现「从上次停住的 0.6 继续放大」而看不到从 0 起的过程。
        transform.DOKill();
        transform.localScale = Vector3.zero;
        transform.DOScale(Vector3.one, ShowDuration).SetEase(Ease.OutQuad).SetLink(gameObject);

        _isVisible = true;

        // ★ 展开后 5 秒自动收起（走同一套 1→0 收起动画）：每次 Show 重新计时，
        //   先杀旧计时，避免连点宝箱时上一次的 5 秒到点把刚展开的条收掉。
        if (_autoHideTween != null) _autoHideTween.Kill();
        _autoHideTween = DOVirtual.DelayedCall(AutoHideDelay, Hide).SetLink(gameObject);
    }

    /// <summary>
    /// 收起：先播 1→0 缩放 0.2s，再真正隐藏节点。
    /// 停用后把 scale 复位到 1 —— 下次 Show 从 0 开始起，节点本身不占布局，复位不会露出来。
    /// </summary>
    public void Hide()
    {
        if (_autoHideTween != null)
        {
            _autoHideTween.Kill();
            _autoHideTween = null;
        }

        // 已收起 / 从未展开（例如父级整体隐藏时把三条都 Hide 一遍）：不做动画，直接落位
        if (!_isVisible || !gameObject.activeSelf)
        {
            _isVisible = false;
            transform.DOKill();
            transform.localScale = Vector3.one;
            gameObject.SetActive(false);
            return;
        }

        _isVisible = false;
        transform.DOKill();
        transform.DOScale(Vector3.zero, HideDuration)
            .SetEase(Ease.InQuad)
            .SetLink(gameObject)
            .OnComplete(() =>
            {
                transform.localScale = Vector3.one;
                gameObject.SetActive(false);
            });
    }

    /// <summary>
    /// 把当前名次的奖励按固定顺序填进第 1..N 格：莲花（禅意值）→ 其余道具 → 金币。
    /// 3 项时是「莲花 / 道具 / 金币」三格全亮；2 项时是「莲花 / 金币或道具」两格。
    /// 填完再按项数调底图宽度（212 / 314），多余的格子隐藏。
    /// </summary>
    /// <summary>按当前数据源模式填充：竞速走 MatchConfig，月榜走 OverallRankingManager 配置表。</summary>
    private void Fill(int rank)
    {
        if (_monthlyMode) FillMonthly(rank);
        else FillCompetition(rank);
    }

    /// <summary>禅意榜月榜奖励：与 OverallSettlementScreen.FillStep2 同源（give_{id} 图标 + "× 数量"），按配置顺序填格。</summary>
    private void FillMonthly(int rank)
    {
        Dictionary<int, int> rewards = OverallRankingManager.Instance != null
            ? OverallRankingManager.Instance.GetMonthlyRewards(rank)
            : new Dictionary<int, int>();

        List<RewardPreview> ordered = new List<RewardPreview>(_slots.Count);
        foreach (KeyValuePair<int, int> kvp in rewards)
        {
            if (kvp.Value <= 0) continue;
            Sprite icon = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("give_" + kvp.Key);
            if (icon == null)
            {
                Debug.LogWarning("[BoxAwardTip] 月榜第 " + rank + " 名奖励图标缺失：give_" + kvp.Key);
                continue;
            }
            ordered.Add(new RewardPreview(icon, "\u00d7 " + kvp.Value));
        }

        ApplyPreviews(ordered, rank);
    }

    /// <summary>竞速奖励（原逻辑）：按莲花 → 其他道具 → 金币排序后填格。</summary>
    private void FillCompetition(int rank)
    {
        List<List<int>> awards = FishInfoController.Instance != null
            ? FishInfoController.Instance.GetAwardItemsByRank(rank)
            : null;

        RewardPreview lotus = default(RewardPreview);
        RewardPreview coin = default(RewardPreview);
        bool hasLotus = false, hasCoin = false;
        List<RewardPreview> others = new List<RewardPreview>();

        if (awards != null)
        {
            for (int i = 0; i < awards.Count; i++)
            {
                List<int> award = awards[i];
                if (award == null || award.Count < 2 || award[1] <= 0) continue;

                LimitRewordType type = FishAwardUtil.ToGameRewardType(award[0]);
                Sprite icon = FishAwardUtil.GetIcon(type);
                // 取不到图标的项不展示：宁可少一项，也不要让玩家看到别的道具顶上
                if (icon == null) continue;

                RewardPreview item = new RewardPreview(icon, "x " + award[1]);
                if (type == LimitRewordType.ZenScore && !hasLotus)
                {
                    lotus = item;
                    hasLotus = true;
                }
                else if (type == LimitRewordType.Coins && !hasCoin)
                {
                    coin = item;
                    hasCoin = true;
                }
                else
                {
                    others.Add(item);
                }
            }
        }

        // 顺序固定：莲花 → 其他道具 → 金币。
        // ★ 不能先按「第 1/3 格」硬塞再补空：2 项时第 3 格是不存在的，
        //   金币只有排到第 2 格才不会丢（且与 3 项时的左右顺序一致）。
        List<RewardPreview> ordered = new List<RewardPreview>(_slots.Count);
        if (hasLotus) ordered.Add(lotus);
        ordered.AddRange(others);
        if (hasCoin) ordered.Add(coin);

        ApplyPreviews(ordered, rank, "检查 MatchConfig 本轮配置");
    }

    /// <summary>按固定顺序把预览奖励填进第 1..N 格，并按项数调底图宽度、隐藏多余格。</summary>
    private void ApplyPreviews(List<RewardPreview> ordered, int rank, string emptyHint = "没有可展示的奖励")
    {
        int count = Mathf.Min(ordered.Count, _slots.Count);
        ApplyLayout(count); // 先定底图宽度，再填内容

        for (int i = 0; i < _slots.Count; i++)
        {
            if (i >= count)
            {
                _slots[i].gameObject.SetActive(false);
                continue;
            }

            _slots[i].gameObject.SetActive(true);
            _slots[i].SetPreviewReward(ordered[i].Icon, ordered[i].Count);
        }

        if (count == 0)
            Debug.LogWarning("[BoxAwardTip] 第 " + rank + " 名" + emptyHint);
    }

    /// <summary>
    /// 浮层定位（禅意榜月榜）：底图是底部带向下尖角的气泡，以尖角为基准点，
    /// 让尖角落在被点 Box 正上方（Box 中心 X、Box 顶边上方 gap），气泡主体自然在其上方；
    /// 横向如气泡会超出可视区左右范围则整体平移，保证不出界；
    /// 竖向不做 viewport 顶部 clamp（前三名宝箱位于列表最上方，向上溢出列表可视区仍属正常显示），
    /// 浮层挂在 Rank Scroll View 根层 + Show 里 SetAsLastSibling，跨行置顶不被列表遮挡。
    /// </summary>
    private void PlaceOverlay()
    {
        if (_rect == null || _overlayBox == null || _overlayRoot == null) return;

        Vector3[] boxCorners = new Vector3[4];
        _overlayBox.GetWorldCorners(boxCorners);
        // GetWorldCorners 顺序：0=左下 1=左上 2=右上 3=右下
        float boxTop = boxCorners[2].y;
        float boxCenterX = (boxCorners[0].x + boxCorners[2].x) * 0.5f;

        // 可视区横向 clamp 边界（优先 ScrollRect.viewport，缺省为 overlayRoot 本身）
        RectTransform bounds = _overlayBounds != null ? _overlayBounds : _overlayRoot;
        Vector3[] boundCorners = new Vector3[4];
        bounds.GetWorldCorners(boundCorners);
        float rootMinX = boundCorners[0].x;
        float rootMaxX = boundCorners[2].x;

        // 同一 Canvas 下提示条与根节点缩放一致，用根节点 lossyScale 把 rect 尺寸换算到世界坐标
        float scaleX = Mathf.Abs(_overlayRoot.lossyScale.x) > 0.0001f ? _overlayRoot.lossyScale.x : 1f;
        float scaleY = Mathf.Abs(_overlayRoot.lossyScale.y) > 0.0001f ? _overlayRoot.lossyScale.y : 1f;
        // 宽度由 ApplyLayout 刚改过 sizeDelta，直接取 sizeDelta 而非 rect（同帧 rect 可能尚未重建）
        float width = _rect.sizeDelta.x;
        float gap = 12f * scaleY;

        // 底图底部尖角（距左边缘 PointerTipOffsetX）作为 pivot：
        // 尖角即 pivot 点，_rect.position 直接控制「尖角」的世界坐标
        float pointerOffset = Mathf.Clamp(PointerTipOffsetX, 0f, width);
        _rect.pivot = new Vector2(width > 0.0001f ? pointerOffset / width : 0.5f, 0f);

        float pointerOffsetWorld = pointerOffset * scaleX;
        float rightExtentWorld = (width - pointerOffset) * scaleX;

        // 竖向：尖角位于宝箱顶部上方 gap（pivot 在底边 y=0，故 position.y 即尖角/底边高度）。
        // 不做「超出 viewport 顶部则翻到下方」的兜底：前三名宝箱就在列表最上方，向上放必然超出 viewport，
        // 之前翻到下方会盖住宝箱与下方行。浮层挂在 Rank Scroll View 根层（不在 Viewport Mask 内），
        // 允许向上溢出列表可视区，上方是页签/横幅区域，仍在屏幕内且层级压在页面之上。
        float targetY = boxTop + gap;

        // 横向：尖角对准 Box 中心 X；若气泡左右会超出可视区则整体平移（clamp 尖角可放的范围）
        float minPointerX = rootMinX + pointerOffsetWorld;
        float maxPointerX = rootMaxX - rightExtentWorld;
        float targetX = Mathf.Clamp(boxCenterX, minPointerX, Mathf.Max(minPointerX, maxPointerX));

        // 直接设世界坐标，不依赖父节点 anchor / 缩放的假设（pivot 已指向尖角）
        _rect.position = new Vector3(targetX, targetY, _overlayBox.position.z);
    }

    /// <summary>
    /// 按奖励项数调底图宽度（3 项 314 / 2 项以内 212），并把第 2 格横向位置按项数摆好
    /// （2 项 105 / 3 项 78.5，见 <see cref="SecondSlotXTwo"/>）。
    /// ★ 格子的尺寸、锚点不动；只有第 2 格的 x 随项数变化 —— 因为同一份 prefab 要放两种版面，
    ///   靠美术摆位做不到，由代码按项数切一下。
    /// </summary>
    private void ApplyLayout(int count)
    {
        if (_rect == null) return;

        // 宽度：2 项以内 212，3 项 314（0 项也按窄的算，避免留一条大空条）
        float width = count >= 3 ? TipWidthThree : TipWidthTwo;

        // 高度沿用 prefab（美术给的值），只改宽
        _rect.sizeDelta = new Vector2(width, _rect.sizeDelta.y);

        if (_monthlyMode)
        {
            ApplyMonthlyLayout(count);
            return;
        }

        // 竞速侧原布局：第 2 格 3 项时跟第 3 格并排（78.5），2 项时单独居中偏右（105）。
        if (count >= 2 && _slots.Count > 1)
        {
            RectTransform second = _slots[1].transform as RectTransform;
            if (second != null)
            {
                float leftOffset = count >= 3 ? SecondSlotXThree : SecondSlotXTwo;
                second.anchoredPosition = new Vector2(
                    SlotAnchoredXFromLeftEdge(second, width, leftOffset),
                    second.anchoredPosition.y);
            }
        }
    }

    /// <summary>
    /// 月榜浮层专用布局（竞速侧不受影响）：
    /// - 3 个奖励格 icon 尺寸按版面顺序设为 85×85 / 55×55 / 70×70；
    /// - 第 2 / 第 3 格 GiftHengItem 的 anchoredPosition.x 设为 90 / 103.5（y 保持 prefab 值）。
    /// ★ 月榜浮层是单例复用，每次 Show 都会重跑 ApplyLayout，故无需担心上次残留。
    /// </summary>
    private void ApplyMonthlyLayout(int count)
    {
        for (int i = 0; i < count && i < _slots.Count; i++)
        {
            GiftItem slot = _slots[i];
            if (slot == null) continue;

            if (i < MonthlyIconSizes.Length)
                slot.SetPreviewIconSize(MonthlyIconSizes[i]);

            RectTransform slotRt = slot.transform as RectTransform;
            if (slotRt == null) continue;

            float targetX;
            if (i == 1) targetX = MonthlySecondSlotX;
            else if (i == 2) targetX = MonthlyThirdSlotX;
            else continue;

            slotRt.anchoredPosition = new Vector2(targetX, slotRt.anchoredPosition.y);
        }
    }

    /// <summary>
    /// 把「格子中心距底图左边缘的距离」换算成该格自己的 anchoredPosition.x。
    /// 换算公式与锚点 / pivot / 格子宽度无关地成立：
    ///   中心 = 父左边 + anchorMin.x × W + anchoredPosition.x + (0.5 - pivot.x) × 格宽。
    /// </summary>
    private static float SlotAnchoredXFromLeftEdge(RectTransform slot, float parentWidth, float leftOffset)
    {
        float anchorX = slot.anchorMin.x;
        float pivotX = slot.pivot.x;
        float slotWidth = slot.rect.width;
        return leftOffset - anchorX * parentWidth - (0.5f - pivotX) * slotWidth;
    }

}
