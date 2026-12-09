using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 全屏背景适配器（铺满 / Cover）。
///
/// 解决的问题：背景图原本直接铺在「拉伸铺满」的全屏节点上（anchor 0~1 + PreserveAspect 关），
/// 手机竖屏（9:16、9:19.5）下比例接近原图看不出问题，但一到 iPad（4:3 / 3:4）就会把整张图
/// 横向拉扁，明显变形。
///
/// 做法：不改变父节点布局（父节点上的其它 UI 锚点不受影响），只在运行时按「图片宽高比」
/// 等比放大到刚好盖满父节点（cover），多出来的部分超出屏幕被裁掉 —— 不拉伸、不留黑边。
///
/// 用法：
/// 1. 在需要做背景的节点上挂本脚本（节点自身 anchor 居中即可，尺寸由脚本计算）；
/// 2. 运行时调用 <see cref="SetSprite"/> 换图（换主题 / 换活动背景）；
/// 3. 若直接在 Image 上指定了图片，OnEnable 会自动适配一次；父节点尺寸变化（转屏、分屏、
///    编辑器改分辨率）时自动重算。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public class FullScreenBackgroundFitter : MonoBehaviour
{
    /// <summary>尺寸算完后再多给一点冗余，避免浮点取整后边缘出现 1px 缝隙。</summary>
    private const float PixelPadding = 2f;

    private RectTransform _rect;
    private Image _image;

    private Sprite _fittedSprite;
    private Vector2 _fittedParentSize;

    private void Awake()
    {
        CacheRefs();
    }

    private void OnEnable()
    {
        CacheRefs();
        Refresh(force: true);
    }

    private void Update()
    {
        // 只在父节点（Canvas 根）尺寸变化时才重算，正常情况下就是几次 float 比较
        Refresh();
    }

    /// <summary>
    /// 设置背景图并立即重新适配（换主题 / 换活动背景时使用）。
    /// </summary>
    /// <param name="resetTintWhenEmpty">
    /// true：取不到图时把颜色压成黑色，避免加载期间白屏闪一下（加载页用）；
    /// false：不碰 Image.color，交给调用方自己控制染色/变暗（大厅背景用，它靠 color 做压暗）。
    /// </param>
    public void SetSprite(Sprite sprite, bool resetTintWhenEmpty = false)
    {
        CacheRefs();
        if (_image == null) return;

        _image.sprite = sprite;

        if (resetTintWhenEmpty)
            _image.color = sprite != null ? Color.white : Color.black;

        Refresh(force: true);
    }

    /// <summary>
    /// 按当前图片和父节点尺寸做一次「铺满」适配。
    /// </summary>
    /// <param name="force">true：无论尺寸是否变化都重算（换图时用）。</param>
    public void Refresh(bool force = false)
    {
        CacheRefs();
        if (_rect == null || _image == null) return;

        var parent = _rect.parent as RectTransform;
        if (parent == null) return;

        Vector2 parentSize = parent.rect.size;
        if (parentSize.x <= 0f || parentSize.y <= 0f) return;

        Sprite sprite = _image.sprite;
        if (sprite == null) return;

        // 图片和父节点尺寸都没变就不用再算
        if (!force
            && sprite == _fittedSprite
            && Mathf.Abs(parentSize.x - _fittedParentSize.x) < 0.5f
            && Mathf.Abs(parentSize.y - _fittedParentSize.y) < 0.5f)
        {
            return;
        }

        Rect spriteRect = sprite.rect;
        if (spriteRect.width <= 0f || spriteRect.height <= 0f) return;

        // 保持居中：anchor / pivot 都归中，位置归零，局部缩放归 1
        _rect.anchorMin = new Vector2(0.5f, 0.5f);
        _rect.anchorMax = new Vector2(0.5f, 0.5f);
        _rect.pivot = new Vector2(0.5f, 0.5f);
        _rect.anchoredPosition = Vector2.zero;
        _rect.localScale = Vector3.one;

        // 尺寸由脚本接管，关掉 PreserveAspect 让 Image 直接铺满自身 Rect（否则会二次留边）
        _image.type = Image.Type.Simple;
        _image.preserveAspect = false;
        _image.useSpriteMesh = false;

        float spriteRatio = spriteRect.width / spriteRect.height;   // 图：宽 / 高
        float parentRatio = parentSize.x / parentSize.y;            // 屏幕：宽 / 高

        Vector2 size;
        if (spriteRatio >= parentRatio)
        {
            // 图比屏幕「更宽/更矮」→ 以高度对齐，横向溢出被裁掉
            size = new Vector2(parentSize.y * spriteRatio, parentSize.y);
        }
        else
        {
            // 图比屏幕「更窄/更高」（竖版图放到 iPad 上的典型情况）→ 以宽度对齐，纵向溢出被裁掉
            size = new Vector2(parentSize.x, parentSize.x / spriteRatio);
        }

        _rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Ceil(size.x + PixelPadding));
        _rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Ceil(size.y + PixelPadding));

        _fittedSprite = sprite;
        _fittedParentSize = parentSize;
    }

    private void CacheRefs()
    {
        if (_rect == null) _rect = GetComponent<RectTransform>();
        if (_image == null) _image = GetComponent<Image>();
    }
}
