using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
//using UnityEngine.Purchasing;
using UnityEngine.UI;

public class GiftItem : MonoBehaviour
{
    //private ShopDataItem shopDataItem; // 假设这是一个封装商品数据的类
    [SerializeField] private Image shopIcon;
    [SerializeField] private Text countText;
    [SerializeField] private Button tipBtnPrefab;
    [Header("加赠标识")]
    // <summary>加赠标识节点（Prefab 里加一个 Text "加赠" / 图标，挂到这里）</summary>
    [SerializeField] private GameObject bonusTag;

    [Header("是否为 giftHengItem（横向布局）")]
    [Tooltip("勾选后不修改 countText 的 fontSize / anchoredPosition；图标使用下方 hengIconSize / hengIconAnchoredPosition 独立布局")]
    [SerializeField] private bool isGiftHengItem;

    [Header("giftHengItem 专用图标布局（仅 isGiftHengItem = true 时生效）")]
    [Tooltip("giftHengItem 下 shopIcon 的 sizeDelta")]
    private Vector2 hengIconSize = new Vector2(120f, 130f);
    [Tooltip("giftHengItem 下 shopIcon 的 anchoredPosition")]
    private Vector2 hengIconAnchoredPosition = Vector2.zero;

    private Button tipbtn;
    private int shopid;

    // ======================= ★ 池复用：样式复位 =======================

    /// <summary>Prefab 上 countText 的默认字号（池复用时用来复位，避免上一个资源的大小残留）</summary>
    private int _defaultFontSize;
    private bool _defaultFontSizeCached;
    /// <summary>Prefab 上 countText 的默认 BestFit 开关（池复用时用来复位，避免专属排版关掉后残留到别的礼包）</summary>
    private bool _defaultBestFit;
    private bool _defaultBestFitCached;

    /// <summary>Prefab 上 countText 的默认尺寸（池复用时用来复位，避免放大过的高度残留到别的礼包）</summary>
    private Vector2 _defaultCountSize;
    private bool _defaultCountSizeCached;

    /// <summary>Prefab 上 countText 的默认溢出模式（池复用时用来复位）</summary>
    private HorizontalWrapMode _defaultCountHOverflow;
    private VerticalWrapMode _defaultCountVOverflow;
    private bool _defaultCountOverflowCached;

    /// <summary>Prefab 上 shopIcon 的默认图（池复用时兜底，避免残留上一个资源的图标）</summary>
    private Sprite _defaultIconSprite;
    private bool _defaultIconSpriteCached;

    /// <summary>hengIconSize / hengIconAnchoredPosition 的默认值（与字段初始值保持一致）</summary>
    private static readonly Vector2 DefaultHengIconSize = new Vector2(120f, 130f);
    private static readonly Vector2 DefaultHengIconPosition = Vector2.zero;

    /// <summary>
    /// 池复用前的样式复位：
    /// 原来每个礼包子项都是新建的（天然是 Prefab 默认样式），改成对象池后必须显式复位，
    /// 否则上一个资源改过的字号 / 横向图标尺寸会残留到下一个资源上。
    /// </summary>
    private void ResetStyleForReuse()
    {
        if (countText != null)
        {
            if (!_defaultFontSizeCached)
            {
                _defaultFontSize = countText.fontSize;
                _defaultFontSizeCached = true;
            }
            countText.fontSize = _defaultFontSize;

            if (!_defaultBestFitCached)
            {
                _defaultBestFit = countText.resizeTextForBestFit;
                _defaultBestFitCached = true;
            }
            countText.resizeTextForBestFit = _defaultBestFit;

            // ★ 尺寸 / 溢出模式也要复位：ApplyCountTextLayout 为了放下大字号会把控件加高、
            //   并把 Truncate 改成 Overflow，池复用时不还原会残留给下一个资源。
            RectTransform countRt = countText.rectTransform;
            if (!_defaultCountSizeCached)
            {
                _defaultCountSize = countRt.sizeDelta;
                _defaultCountSizeCached = true;
            }
            countRt.sizeDelta = _defaultCountSize;

            if (!_defaultCountOverflowCached)
            {
                _defaultCountHOverflow = countText.horizontalOverflow;
                _defaultCountVOverflow = countText.verticalOverflow;
                _defaultCountOverflowCached = true;
            }
            countText.horizontalOverflow = _defaultCountHOverflow;
            countText.verticalOverflow = _defaultCountVOverflow;
        }

        // 记下 Prefab 上的默认图标，池复用时遇到「取不到图」的资源要还原，避免残留上一个资源的图
        if (shopIcon != null && !_defaultIconSpriteCached)
        {
            _defaultIconSprite = shopIcon.sprite;
            _defaultIconSpriteCached = true;
        }

        hengIconSize = DefaultHengIconSize;
        hengIconAnchoredPosition = DefaultHengIconPosition;
    }

    /// <summary>
    /// 本次 SetShopData 是否需要改图标 / 文字的表现（尺寸、位置、字号、描边色）。
    /// AdsDiscountScreen 的 DiscountItem 预制体已经排好版（icon 与 countText 的大小、位置、描边都在 Prefab 里定死），
    /// 传 false 就只填内容（图标 sprite、数量文字），不再覆盖任何表现参数。
    /// </summary>
    private bool _applyStyle = true;

    /// <summary>是否为横向布局 Prefab（GiftHengItem）。横向项的图标位置由 hengIconAnchoredPosition 决定，不做外部覆盖。</summary>
    public bool IsHengItem => isGiftHengItem;

    /// <summary>最近一次 SetShopData / SetBuyListData 传入的资源类型（LimitRewordType），供外部按类型排版。</summary>
    public int GiftType { get; private set; }

    /// <summary>
    /// 外部覆盖数量文本（countText）的 y 坐标与字号，并关闭 BestFit（自动缩放）。
    /// 必须在 SetShopData 之后调用（SetShopData 会按资源类型重设位置/字号，这里是最终覆盖）。
    /// 用途：未去广告礼包卡（ItemList 内是「去广告 + 金币」两列）的字体排版。
    ///
    /// ★ 关闭 BestFit 是必须的：开着 BestFit 时 fontSize 只是上限，Text 会按控件宽度自动缩小，
    ///   表现上就是「设了 85 实际却小很多」。
    ///
    /// ★ 但关掉 BestFit 后必须同步把控件撑高 / 放开溢出，否则会**整行不显示**：
    ///   Prefab 上 countText 高 100.04、verticalOverflow = Truncate，靠 BestFit（max 70）
    ///   自动缩小才塞得下；85 号中文字的行高约 100~110，Truncate 直接把这一行裁掉，
    ///   表现就是「永久」/金币数字完全空掉。这里按字号撑高并改成 Overflow，y 与字号保持调用方给定值。
    /// </summary>
    public void ApplyCountTextLayout(float y, int fontSize)
    {
        if (countText == null) return;

        RectTransform rt = countText.rectTransform;
        Vector2 pos = rt.anchoredPosition;
        pos.y = y;
        rt.anchoredPosition = pos;

        countText.resizeTextForBestFit = false;
        countText.fontSize = fontSize;

        // 控件高度至少容纳一行（中文行高约 1.3~1.4 倍字号），再放开溢出兜底
        Vector2 size = rt.sizeDelta;
        float needHeight = fontSize * 1.4f;
        if (size.y < needHeight)
            rt.sizeDelta = new Vector2(size.x, needHeight);

        countText.verticalOverflow = VerticalWrapMode.Overflow;
        countText.horizontalOverflow = HorizontalWrapMode.Overflow;

        // 排查「文字不显示」用：把最终生效的文本/字号/控件尺寸/溢出模式打出来
        // LogManager.ShopLog($"[GiftItem] 数量文本排版: type={GiftType} text=\"{countText.text}\" " +
        //                    $"y={y} fontSize={fontSize} size={rt.sizeDelta} " +
        //                    $"vOverflow={countText.verticalOverflow} hOverflow={countText.horizontalOverflow} " +
        //                    $"active={countText.gameObject.activeInHierarchy}");
    }
    
    public void ApplyAdsCountTextLayout(float y, int fontSize)
    {
        if (countText == null) return;

        RectTransform rt = countText.rectTransform;
        Vector2 pos = rt.anchoredPosition;
        pos.y = y;
        rt.anchoredPosition = pos;

        countText.resizeTextForBestFit = false;
        countText.gameObject.SetActive(false);
    }

    /// <summary>
    /// 直接覆盖图标节点的 anchoredPosition.y 和尺寸（宽 / 高），x 位置保持不变。
    /// 用于 itemEnergyList 内只有 1 个子对象时的排版微调：
    /// 在 SetShopData 设置完之后调用，作为最终覆盖。
    /// </summary>
    public void SetIconAnchoredYAndSize(float y, float width, float height)
    {
        if (shopIcon == null) return;

        RectTransform rt = shopIcon.rectTransform;

        Vector2 pos = rt.anchoredPosition;
        pos.y = y;
        rt.anchoredPosition = pos;

        rt.sizeDelta = new Vector2(width, height);
    }

    
     public void SetBuyListData(List<string> data, int itemid, Color color, string des = "", string pointdes = "")
    {
        string spritename = "";
        shopid = itemid;

        // ★ 池复用：先复位样式 + 藏掉上一次的提示按钮（需要时再由下面各分支重新显示）
        ResetStyleForReuse();
        HideTipsBtn();

        if (des != "")
        {
            SetCountFontSize(70);
        }

        List<Outline> Outlines = countText.GetComponents<Outline>().ToList();

        SetCountAnchoredPosition(new Vector2(0f, -71f));

        // ---------- 礼包名 ----------
        switch (GetItemScreen.limitRewordType)
        {
            case LimitRewordType.ReStartTool:
                break;
            case LimitRewordType.Butterfly:
                break;
            case LimitRewordType.AutoComplete:
                break;
            case LimitRewordType.Tipstool:
                break;
        }

        GiftType = int.Parse(data[0]);

        switch (GiftType)
        {
            case (int)LimitRewordType.Coins:
                spritename = "gold";
                countText.text = "\u00d7" + data[1];
                hengIconSize = new Vector2(100f, 100f);
                SetIconSize(new Vector2(180f, 250f));
                SetIconAnchoredPosition(new Vector2(0f, -10f));
                break;
            case (int)LimitRewordType.Butterfly:
                spritename = "Butterfly";
                countText.text = "\u00d7" + data[1];
                hengIconSize = new Vector2(110f, 100f);
                SetIconSize(new Vector2(220f, 350f));
                SetIconAnchoredPosition(new Vector2(0f, -25f));
                break;
            case (int)LimitRewordType.Tipstool:
                spritename = "shop_reset";
                countText.text = "\u00d7" + data[1];
                SetIconSize(new Vector2(230f, 350f));
                SetIconAnchoredPosition(new Vector2(0f, -25f));
                SetCountAnchoredPosition(new Vector2(8f, -73f));
                break;
            case (int)LimitRewordType.AutoComplete:
                spritename = "rocket";
                countText.text = "\u00d7" + data[1];
                SetIconSize(new Vector2(245f, 350f));
                SetIconAnchoredPosition(new Vector2(0f, -20f));
                break;
            case (int)LimitRewordType.RemoveAds:
                spritename = "shopads";
                hengIconSize = new Vector2(120f, 130f);
                SetIconSize(new Vector2(250f, 250f));
                hengIconAnchoredPosition = new Vector2(-14f, -14f);
                SetIconAnchoredPosition(new Vector2(0f, -10f));
                countText.text = "永久";
                SetCountFontSize(60);
                CreateTipsBtn(pointdes);
                break;
            case (int)LimitRewordType.RemoveDayAds:
                spritename = "shopads";
                countText.text = data[1]+"天";
                SetIconSize(new Vector2(230f, 350f));
                SetIconSize(Vector2.zero);
                hengIconAnchoredPosition = new Vector2(-14f, -14f);
                SetIconAnchoredPosition(new Vector2(0f, -25f));
                SetCountFontSize(60);
                CreateTipsBtn(pointdes);
                break;
            case (int)LimitRewordType.ReStartTool:
                spritename = "clock";
                countText.text = "\u00d7" + data[1];
                SetCountFontSize(60);
                hengIconSize = new Vector2(110f, 100f);
                SetIconSize(Vector2.zero);
                SetIconAnchoredPosition(new Vector2(0f, -5f));
                CreateTipsBtn(pointdes);
                break;
            case (int)LimitRewordType.InfiniteEnergy:
                spritename = "InfiniteEnergy";
                countText.text = data[1]+"时";
                hengIconSize = new Vector2(98f, 100f);
                hengIconAnchoredPosition = new Vector2(8f, -14f);
                SetIconSize(Vector2.zero);
                SetIconAnchoredPosition(new Vector2(0f, 50f));
                SetCountFontSize(60);
                CreateTipsBtn(pointdes);

                
                SetCountAnchoredPosition(new Vector2(0f, -55f));
               
                break;
        }

        Sprite sprite = LoadShopIcon(spritename);
        if (sprite != null)
        {
            shopIcon.sprite = sprite;
            //shopIcon.SetNativeSize();
        }

        for (int i = 1; i < Outlines.Count; i++)
        {
            Outlines[i].effectColor = color;
        }
    }
    
    /// <param name="applyStyle">
    /// true（默认）：按道具类型覆盖图标 / 数量的尺寸、位置、字号与描边色；
    /// false：只填图标 sprite 与数量文字，其它表现全部交给 Prefab（AdsDiscountScreen 用）。
    /// </param>
    /// <param name="coinCountWithMultiplier">金币数量是否带「×」前缀（如 ×300）；默认 false 保持其它礼包原有纯数字口径。</param>
    /// <param name="removeDayAdsIconName">限时去广告（RemoveDayAds）奖励项图标覆盖名；默认 null 用 shopads，去广告一天礼包传 shopadsday。</param>
    public void SetShopData(List<string> data, int itemid, Color color, string des = "", string pointdes = "",
        bool applyStyle = true, string coinIconName = null, bool coinCountWithMultiplier = false,
        string removeDayAdsIconName = null)
    {
        string spritename = "";
        shopid = itemid;
        _applyStyle = applyStyle;

        // ★ 池复用：先复位上一个资源的样式，并藏掉上一次的提示按钮（需要时再由下面各分支重新显示）
        ResetStyleForReuse();
        HideTipsBtn();

        if (des != "")
        {
            SetCountFontSize(70);
        }

        List<Outline> Outlines = countText.GetComponents<Outline>().ToList();

        SetCountAnchoredPosition(new Vector2(0f, -71f));

        // ---------- 礼包名 ----------
        switch (GetItemScreen.limitRewordType)
        {
            case LimitRewordType.ReStartTool:
                break;
            case LimitRewordType.Butterfly:
                break;
            case LimitRewordType.AutoComplete:
                break;
            case LimitRewordType.Tipstool:
                break;
        }

        GiftType = int.Parse(data[0]);

        switch (GiftType)
        {
            case (int)LimitRewordType.Coins:
                // 金币图默认 gold2；复购礼包的大额金币（≥5000）由调用方传 gold4
                spritename = string.IsNullOrEmpty(coinIconName) ? "gold2" : coinIconName;
                countText.text = coinCountWithMultiplier ? "\u00d7" + data[1] : data[1];
                SetIconSize(new Vector2(280f, 350f));
                SetIconAnchoredPosition(new Vector2(0f, -10f));
                break;
            case (int)LimitRewordType.Butterfly:
                spritename = "Butterfly";
                countText.text = "\u00d7" + data[1];
                hengIconSize = new Vector2(110f, 100f);
                SetIconSize(new Vector2(220f, 350f));
                SetIconAnchoredPosition(new Vector2(0f, -25f));
                break;
            case (int)LimitRewordType.Tipstool:
                spritename = "shop_reset";
                countText.text = "\u00d7" + data[1];
                SetIconSize(new Vector2(230f, 350f));
                SetIconAnchoredPosition(new Vector2(0f, -25f));
                SetCountAnchoredPosition(new Vector2(8f, -73f));
                break;
            case (int)LimitRewordType.AutoComplete:
                spritename = "rocket";
                countText.text = "\u00d7" + data[1];
                SetIconSize(new Vector2(245f, 350f));
                SetIconAnchoredPosition(new Vector2(0f, -20f));
                break;
            case (int)LimitRewordType.RemoveAds:
                spritename = "shopads";
                hengIconSize = new Vector2(107f, 100f);
                SetIconSize(new Vector2(250f, 250f));
                hengIconAnchoredPosition = new Vector2(-14f, -10f);
                SetIconAnchoredPosition(new Vector2(0f, -25f));
                countText.text = "永久";
                SetCountFontSize(60);
                CreateTipsBtn(pointdes);
                break;
            case (int)LimitRewordType.RemoveDayAds:
                spritename = string.IsNullOrEmpty(removeDayAdsIconName) ? "shopads" : removeDayAdsIconName;
                countText.text = data[1]+"天";
                hengIconSize = new Vector2(107f, 100f);
                SetIconSize(new Vector2(230f, 350f));
                hengIconAnchoredPosition = new Vector2(-14f, -10f);
                SetIconAnchoredPosition(new Vector2(0f, -25f));
                SetCountFontSize(60);
                CreateTipsBtn(pointdes);
                break;
            case (int)LimitRewordType.ReStartTool:
                spritename = "clock";
                countText.text = "\u00d7" + data[1];
                SetCountFontSize(60);
                hengIconSize = new Vector2(110f, 100f);
                SetIconSize(Vector2.zero);
                SetIconAnchoredPosition(new Vector2(0f, -5f));
                CreateTipsBtn(pointdes);
                break;
            case (int)LimitRewordType.InfiniteEnergy:
                spritename = "InfiniteEnergy";
                countText.text = data[1]+"时";
                hengIconSize = new Vector2(108f, 100f);
                hengIconAnchoredPosition = new Vector2(-14f, -14f);
                SetIconSize(Vector2.zero);
                SetIconAnchoredPosition(new Vector2(0f, 50f));
                SetCountFontSize(60);
                CreateTipsBtn(pointdes);

                
                SetCountAnchoredPosition(new Vector2(0f, -55f));
               
                break;
        }

        Sprite sprite = string.IsNullOrEmpty(spritename) ? null : LoadShopIcon(spritename);
        if (sprite == null && !string.IsNullOrEmpty(coinIconName))
        {
            // 大额/中额金币图还没打进图集时兜底回默认金币图，避免图标空白或残留上一次的图
            sprite = LoadShopIcon("gold2");
            if (sprite != null)
                LogManager.ShopLog($"[GiftItem] 金币图 {coinIconName} 未在图集里，已回退 gold2");
        }

        // ★ 池复用：取不到图时必须还原 Prefab 默认图，否则会残留上一个资源的图标
        if (sprite != null)
        {
            shopIcon.sprite = sprite;
            //shopIcon.SetNativeSize();
        }
        else if (shopIcon != null && _defaultIconSpriteCached)
        {
            shopIcon.sprite = _defaultIconSprite;
        }

        // 描边色也归「表现」：AdsDiscountScreen 的 DiscountItem 在 Prefab 里定好描边，脚本不再改
        if (_applyStyle)
        {
            for (int i = 1; i < Outlines.Count; i++)
            {
                Outlines[i].effectColor = color;
            }
        }
    }

    public void SetBonus(bool isBonus)
    {
        if (bonusTag != null)
            bonusTag.SetActive(isBonus);
    }

    // ======================= 宝箱奖励提示条（BoxAwardTip）=======================

    /// <summary>
    /// 奖励提示条专用：只替换图标与数量文本，**不动**尺寸 / 字号 / 位置
    /// （横条版式在 BoxAwardTip.prefab 里已经排好，走 SetShopData 会把图标撑成礼包尺寸）。
    /// </summary>
    /// <param name="icon">奖励图标</param>
    /// <param name="count">数量文本，形如 "x 150"（跟 prefab 里美术给的样式一致）</param>
    public void SetPreviewReward(Sprite icon, string count)
    {
        if (shopIcon != null && icon != null)
            shopIcon.sprite = icon;

        if (countText == null) return;

        countText.text = count;
        // 数量位数随名次变化（x 2 ~ x 1000），用 BestFit 收敛，避免顶出格子
        countText.resizeTextForBestFit = true;
        countText.resizeTextMinSize = 22;
        countText.resizeTextMaxSize = 38;
    }

    /// <summary>
    /// 奖励预览专用：直接覆盖 shopIcon 的 sizeDelta（不走 _applyStyle / isGiftHengItem 那套商店口径）。
    /// 供 BoxAwardTip 月榜浮层按版面顺序指定每个奖励图标的大小。
    /// </summary>
    public void SetPreviewIconSize(Vector2 size)
    {
        if (shopIcon == null) return;
        shopIcon.rectTransform.sizeDelta = size;
    }

    // ======================= 复购弹窗：奖励图标按资源类型定尺寸 =======================

    /// <summary>Prefab 上 shopIcon 的默认尺寸 / 位置（复购图标覆盖前先还原，避免池子复用残留）</summary>
    private Vector2 _defaultIconSize;
    private Vector2 _defaultIconPos;
    private bool _defaultIconCached;

    private void CacheDefaultIconLayout()
    {
        if (_defaultIconCached || shopIcon == null) return;

        RectTransform rt = shopIcon.rectTransform;
        _defaultIconSize = rt.sizeDelta;
        _defaultIconPos = rt.anchoredPosition;
        _defaultIconCached = true;
    }

    /// <summary>
    /// 复购弹窗专用：按奖励资源类型覆盖 shopIcon 的 x 坐标与宽高（y 保持当前值）。
    /// 不走 _applyStyle 开关（弹窗调用 SetShopData 时传的是 applyStyle:false，但这套参数是运营口径）：
    ///   体力 InfiniteEnergy(9) → 原图大小
    ///   火箭 AutoComplete(3)   → x = -14，250 x 220
    ///   灯泡 Tipstool(2)       → x = 0，  195 x 230
    ///   复活 ReStartTool(8)    → x = 0，  135 x 190
    ///   蝴蝶 Butterfly(1)      → x = 0，  160 x 220
    ///   去广告 RemoveAds(6)/RemoveDayAds(7) → x = 0，175 x 150
    ///   其它（金币等）         → 还原 Prefab 默认
    /// </summary>
    public void ApplyRepurchaseIconLayout(int type)
    {
        if (shopIcon == null) return;

        CacheDefaultIconLayout();

        RectTransform rt = shopIcon.rectTransform;

        // 先还原 Prefab 默认，再按类型覆盖（同一个格子会被不同礼包复用）
        rt.sizeDelta = _defaultIconSize;
        rt.anchoredPosition = _defaultIconPos;

        switch (type)
        {
            case (int)LimitRewordType.InfiniteEnergy:
                if (shopIcon.sprite != null) shopIcon.SetNativeSize();
                return;

            case (int)LimitRewordType.AutoComplete:
                SetIconLayoutRaw(-14f, 250f, 220f);
                return;

            case (int)LimitRewordType.Tipstool:
                SetIconLayoutRaw(0f, 195f, 230f);
                return;

            case (int)LimitRewordType.ReStartTool:
                SetIconLayoutRaw(0f, 135f, 190f);
                return;

            case (int)LimitRewordType.Butterfly:
                SetIconLayoutRaw(0f, 160f, 220f);
                return;

            case (int)LimitRewordType.RemoveAds:
            case (int)LimitRewordType.RemoveDayAds:
                SetIconLayoutRaw(0f, 175f, 150f);
                return;

            default:
                return;
        }
    }

    /// <summary>解析奖励数据（"类型;数量"）后套用复购图标布局。</summary>
    public void ApplyRepurchaseIconLayout(List<string> data)
    {
        if (data == null || data.Count < 1) return;

        int type;
        if (int.TryParse(data[0], out type))
            ApplyRepurchaseIconLayout(type);
    }

    /// <summary>
    /// 把 shopIcon 还原成 Prefab 默认的尺寸/位置。
    /// 非复购弹窗（破冰 / 商店限时折扣）走这里，避免复用池子时残留上一次复购的图标尺寸。
    /// </summary>
    public void ResetIconLayout()
    {
        if (shopIcon == null) return;

        CacheDefaultIconLayout();

        RectTransform rt = shopIcon.rectTransform;
        rt.sizeDelta = _defaultIconSize;
        rt.anchoredPosition = _defaultIconPos;
    }

    /// <summary>只改 x（y 不动）+ 宽高，绕过 _applyStyle 开关。</summary>
    private void SetIconLayoutRaw(float x, float width, float height)
    {
        if (shopIcon == null) return;

        RectTransform rt = shopIcon.rectTransform;
        Vector2 pos = rt.anchoredPosition;
        pos.x = x;
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(width, height);
    }

    // ======================= countText：giftHengItem 时不修改 =======================

    private void SetCountFontSize(int size)
    {
        if (!_applyStyle) return;
        if (isGiftHengItem) return;
        if (countText == null) return;
        countText.fontSize = size;
    }

    private void SetCountAnchoredPosition(Vector2 pos)
    {
        if (!_applyStyle) return;
        if (isGiftHengItem) return;
        if (countText == null) return;
        countText.GetComponent<RectTransform>().anchoredPosition = pos;
    }

    // ======================= shopIcon：giftHengItem 用专用布局 =======================

    /// <summary>
    /// 设置图标节点 sizeDelta。
    /// isGiftHengItem = true → 使用 hengIconSize（单独配置）；
    /// isGiftHengItem = false → 使用调用处传入的普通 size。
    /// </summary>
    private void SetIconSize(Vector2 size)
    {
        if (shopIcon == null) return;
        if (!_applyStyle) return;
        if (!isGiftHengItem&&size==Vector2.zero) return;
        
        shopIcon.rectTransform.sizeDelta = isGiftHengItem ? hengIconSize : size;
    }

    /// <summary>
    /// 设置图标节点 anchoredPosition。
    /// isGiftHengItem = true → 使用 hengIconAnchoredPosition（单独配置）；
    /// isGiftHengItem = false → 使用调用处传入的普通 pos。
    /// </summary>
    private void SetIconAnchoredPosition(Vector2 pos)
    {
        if (shopIcon == null) return;
        if (!_applyStyle) return;
        shopIcon.rectTransform.anchoredPosition = isGiftHengItem ? hengIconAnchoredPosition : pos;
    }

    private void CreateTipsBtn(string tips)
    {
        // ★ 对象池会复用同一个 GiftItem：没说明时要把上一次留下的提示按钮藏掉，
        //   有说明时复用已有按钮（不能每次再 Instantiate 一个，否则会越叠越多）
        if (string.IsNullOrEmpty(tips))
        {
            HideTipsBtn();
            return;
        }

        SetCountFontSize(45);
        if (tipBtnPrefab == null)
            tipBtnPrefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("commonitem", "Shop_tipbtn").GetComponent<Button>();
        if (tipBtnPrefab == null) return;

        if (tipbtn == null)
            tipbtn = Instantiate(tipBtnPrefab, countText.transform).GetComponent<Button>();
        if (tipbtn == null) return;

        tipbtn.gameObject.SetActive(true);

        GameObject tippanel = tipbtn.transform.GetChild(0).gameObject;
        tippanel.gameObject.SetActive(false);

        var tipText = tippanel.GetComponentInChildren<Text>();
        if (tipText != null)
            tipText.text = MultilingualManager.Instance.GetString(tips);

        tipbtn.onClick.RemoveAllListeners();
        tipbtn.onClick.AddListener(() => ClickShopItemtipBtn(tippanel));
    }

    /// <summary>隐藏提示按钮（池复用 / 该资源没有说明时调用）。</summary>
    private void HideTipsBtn()
    {
        if (tipbtn == null) return;

        if (tipbtn.transform.childCount > 0)
        {
            var tippanel = tipbtn.transform.GetChild(0).gameObject;
            if (tippanel != null) tippanel.SetActive(false);
        }

        tipbtn.gameObject.SetActive(false);
    }

    private Sprite LoadShopIcon(string showIcon)
    {
        // 用 Try 版本：缺图不算错误（外层有兜底），否则每张卡每次刷新都会刷一条 Error
        return AdvancedBundleLoader.SharedInstance.TryGetSpriteFromAtlas(showIcon);
    }

    private void ClickShopItemtipBtn(GameObject tippanel)
    {
        if (!ShopManager.shopManager.shopItemsTipsPanel.ContainsKey(shopid))
        {
            ShopManager.shopManager.shopItemsTipsPanel.Add(shopid, tippanel);
        }

        if (ShopManager.shopManager.shopItemsTipsPanel.Count > 0)
        {
            foreach (var item in ShopManager.shopManager.shopItemsTipsPanel)
            {
                if (item.Key != shopid)
                {
                    item.Value.gameObject.SetActive(false);
                }
            }
        }

        tippanel.SetActive(!tippanel.activeSelf);
    }

    private void OnDisable()
    {
        if (tipbtn != null)
        {
            var tippanel = tipbtn.transform.GetChild(0)?.gameObject;
            if (tippanel != null)
            {
                tippanel.SetActive(false);
            }
        }
    }
}