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
/// - 3 项奖励：底图 314 宽，「品」字排布 —— 第 1 格（莲花）在上排，第 2 格（道具）左下，第 3 格（金币）右下；
/// - 2 项奖励：底图 212 宽，第 1 格莲花、第 2 格金币 / 道具；
/// - 1 项奖励：底图 212 宽，单格。
/// 代码只按项数改底图宽度、按顺序填内容、隐藏多余格；
/// **格子的尺寸、锚点、坐标全部由 prefab（美术）决定，代码不碰。**
/// </summary>
public class BoxAwardTip : MonoBehaviour
{
    /// <summary>第 1 名宝箱（OneBox）上方的纵向偏移（设计分辨率像素）</summary>
    private const float FirstBoxOffsetY = 212f;

    /// <summary>第 2/3 名宝箱（twoBox / threeBox）上方的纵向偏移</summary>
    private const float OtherBoxOffsetY = 195f;

    /// <summary>3 项奖励时的底图宽度（= 美术原图 314）</summary>
    private const float TipWidthThree = 314f;

    /// <summary>2 项 / 1 项奖励时的底图宽度（策划给 212）</summary>
    private const float TipWidthTwo = 212f;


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

    public bool IsShown { get { return gameObject.activeSelf; } }

    /// <summary>当前展示的名次（1/2/3）</summary>
    public int ShownRank { get { return _rank; } }

    /// <summary>
    /// 实例化后调一次（此时父节点已经是该名次的宝箱节点）：
    /// 缓存 RectTransform、按名次摆好位置、收集 3 个奖励格，并先隐藏。
    /// </summary>
    public void Bind(int rank)
    {
        _rank = rank;
        _rect = transform as RectTransform;

        if (_rect != null)
        {
            // 以宝箱中心为基准：x 居中，y 第 1 名 313 / 其余 212
            _rect.anchorMin = new Vector2(0.5f, 0.5f);
            _rect.anchorMax = new Vector2(0.5f, 0.5f);
            _rect.pivot = new Vector2(0.5f, 0.5f);
            _rect.localScale = Vector3.one;
            _rect.anchoredPosition = new Vector2(0f, rank == 1 ? FirstBoxOffsetY : OtherBoxOffsetY);
        }
        else
        {
            Debug.LogWarning("[BoxAwardTip] 根节点不是 RectTransform，无法定位");
        }

        _slots.Clear();
        GiftItem[] items = GetComponentsInChildren<GiftItem>(true);
        _slots.AddRange(items);
        // 按「阅读顺序」排：先上排后下排，同一行从左到右。
        // 不能用兄弟顺序（prefab 里是 1 → 上排 → 2 的顺序，跟版面不一致），
        // 也不能按名字（GiftHengItem (2) 这种是 Unity 复制时生成的，美术会改名）。
        _slots.Sort((a, b) => CompareByPosition(_rect, a, b));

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

        gameObject.SetActive(true);
        // 同 Canvas 下提到最后：保证压在宝箱贴图之上（宝箱自身还有子节点时也不会被盖住）
        transform.SetAsLastSibling();

        // 轻微弹出，避免硬切；缩放与位置互不影响，DOKill 只作用在本节点
        transform.DOKill();
        transform.localScale = Vector3.one * 0.9f;
        transform.DOScale(Vector3.one, 0.12f).SetEase(Ease.OutQuad);
    }

    public void Hide()
    {
        transform.DOKill();
        gameObject.SetActive(false);
    }

    /// <summary>
    /// 把当前名次的奖励按固定顺序填进第 1..N 格：莲花（禅意值）→ 其余道具 → 金币。
    /// 3 项时是「莲花 / 道具 / 金币」三格全亮；2 项时是「莲花 / 金币或道具」两格。
    /// 填完再按项数调底图宽度（212 / 314），多余的格子隐藏。
    /// </summary>
    private void Fill(int rank)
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
            Debug.LogWarning("[BoxAwardTip] 第 " + rank + " 名没有可展示的奖励（检查 MatchConfig 本轮配置）");
    }

    /// <summary>
    /// 按奖励项数调底图宽度（3 项 314 / 2 项以内 212）。
    /// ★ 奖励格子的尺寸与位置全部由 prefab（美术）摆好，代码不设、不缩放、不改锚点。
    /// </summary>
    private void ApplyLayout(int count)
    {
        if (_rect == null) return;

        // 宽度：2 项以内 212，3 项 314（0 项也按窄的算，避免留一条大空条）
        float width = count >= 3 ? TipWidthThree : TipWidthTwo;

        // 高度沿用 prefab（美术给的值），只改宽
        _rect.sizeDelta = new Vector2(width, _rect.sizeDelta.y);
    }

}
