using DG.Tweening;
using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 格子状态
/// </summary>
public enum PuzzleState
{
    NORMAL,
    GHOST,
}

[Serializable]
public class BowlView : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public delegate void ClickHandler(BowlView data);
    [HideInInspector] public event ClickHandler OnClickHandler;
    [Header("UI组件")]
    [SerializeField] private Text _textDisplay;    // 文字显示
    [SerializeField] private GameObject _mesk;     // 蒙版覆盖
    [SerializeField] private Image _bg;     // 图片
    [SerializeField] private Image _emojiDisplay;
    // 👇 新增：角标的UI组件
    [SerializeField] private GameObject _badgeGroup; // 角标的背景图(红色圆圈等)
    [SerializeField] private Text _badgeText;        // 角标里的数字Text
    [Header("自适应字号比例")]
    [SerializeField, Range(0.5f, 0.95f)] private float _normalFontRatio = 0.82f; // 标准模式占可用区域短边的比例
    [SerializeField, Range(0.5f, 0.95f)] private float _largeFontRatio = 0.92f;  // 大字模式占可用区域短边的比例
    
    private const float LargeFontScale = 1.2f;
    
    [JsonIgnore]
    [HideInInspector] public string letter => bowl?.letter ?? "";  // 生成的字
    [JsonIgnore]
    [HideInInspector] public bool locked => bowl.status == 1;   // 是否锁定
    [HideInInspector] public bool isPlaceholder = false;
    
    public Bowl bowl { get; private set; }        // 设置的词
    private ChessBowlGrid _bowlGrid;               // 父类状态
    
    public void ClearGoldLeaf() => SetGoldLeaf(false);

    private void Awake()
    {
        _mesk.SetActive(false);
    }

    private bool _isGoldLeaf = false;
    
    public void SetGoldLeaf(bool active)
    {
        _isGoldLeaf = active;
        if (bowl != null)
        {
            bowl.isGoldLeaf = active;
            if (active && bowl.totalcount == 0)
            {
                bowl.totalcount = bowl.count;
            }
        }
        UpdateBadge(); // 刷新角标显示
    }
    
    public void Setup(Bowl bowl, ChessBowlGrid bowlGrid)
    {
        this.bowl = bowl;
        this._bowlGrid = bowlGrid;
        this.gameObject.SetActive(true);
        Canvas cv = GetComponent<Canvas>();
        if (cv != null)
        {
            cv.overrideSorting = false;
            cv.sortingLayerName = UIPanelLayer.BasePanel;
            cv.sortingOrder = 0;
        }
        // 从对象池拿出来时，强制重置所有UI组件的物理状态，防止上一次的残留！
        _bg.gameObject.SetActive(true);
        _bg.enabled = true;
        _textDisplay.enabled = true;
        if (_emojiDisplay != null) _emojiDisplay.enabled = true;
        isPlaceholder = false;
        var raycaster = GetComponent<GraphicRaycaster>();
        if (raycaster != null) raycaster.enabled = true;
        
        // emoji 显示节点是 WT 新增的，HexWord 的字盘预制体暂无该节点，需做空保护
        bool isEmojiActive = _emojiDisplay != null && bowl.isEmoji && GameDataManager.Instance.UserData.IsEmojiOn;
        
        if (isEmojiActive)
        {
            _textDisplay.gameObject.SetActive(false);
            _emojiDisplay.gameObject.SetActive(true);
            _emojiDisplay.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas(bowl.letter);
        }
        else
        {
            _textDisplay.text = bowl.letter;
            _textDisplay.gameObject.SetActive(true);
            if (_emojiDisplay != null) _emojiDisplay.gameObject.SetActive(false);
        }
        
        _mesk.SetActive(locked);
        _bg.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("fill_bg");
        if(bowl.status == 2 )
        {
            gameObject.SetActive(false);
        }
        //初始化时更新角标
        UpdateBadge();
        
        if (bowl.isGoldLeaf)
        {
            SetGoldLeaf(true);
        }
        else
        {
            _isGoldLeaf = false;
        }
    }
    
    public void ApplyFontSize(bool isLargeTextOn)
    {
        if (_textDisplay == null)
            return;
        
        _textDisplay.alignment = TextAnchor.MiddleCenter;
        // 根据预制体的原始字号计算
        // 优先取 WordText 自身的可用区域（已自动扣除了 Top/Bottom/Left/Right 边距，如 Bottom=14）
        Rect textRect = _textDisplay.rectTransform.rect;
        float availableSize = Mathf.Min(textRect.width, textRect.height);

        // 兜底：若刚从对象池取出尚未经过 Layout 重建，直接读取父节点 GridLayoutGroup 的 cellSize
        if (availableSize <= 1f && _bowlGrid != null)
        {
            var grid = _bowlGrid.GetComponent<GridLayoutGroup>();
            if (grid != null)
            {
                // 扣除 RectTransform 的上下左右边距
                Vector2 offsetSize = _textDisplay.rectTransform.offsetMin - _textDisplay.rectTransform.offsetMax;
                float w = grid.cellSize.x - offsetSize.x;
                float h = grid.cellSize.y - offsetSize.y;
                availableSize = Mathf.Min(w, h);
            }
        }

        if (availableSize > 1f)
        {
            float ratio = isLargeTextOn ? _largeFontRatio : _normalFontRatio;
            _textDisplay.fontSize = Mathf.RoundToInt(availableSize * ratio);
        }
        
    }
    // 更新角标的方法
    public void UpdateBadge()
    {
        if (_badgeGroup != null && _badgeText != null)
        {
            if (bowl.isGoldLeaf)
            {
                if (bowl.count > 1)
                {
                    _bg.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("fill_bg");
                    _badgeText.color = new Color32(168, 122, 81, 255);
                    _badgeGroup.SetActive(true);
                    _badgeText.text = bowl.count.ToString();
                    _isGoldLeaf = false;
                    //bowl.totalcount=bowl.count;
                }
                else
                {
                    _bg.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("goldLeaf");
                    _badgeGroup.SetActive(false);
                    _isGoldLeaf = true;
                }
              
            }else if (bowl.count > 1)
            {
                _badgeGroup.SetActive(true);
                _badgeText.text = bowl.count.ToString();
                _badgeText.color = new Color32(168, 122, 81, 255);
                _bg.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("fill_bg");
            }
            else
            {
                // 只有 1 个的时候隐藏角标
                _badgeGroup.SetActive(false);
                _bg.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("fill_bg");
            }
            float cellWidth = ((RectTransform)transform).rect.width;
            if (cellWidth <= 1f && _bowlGrid != null)
            {
                var grid = _bowlGrid.GetComponent<GridLayoutGroup>();
                if (grid != null) cellWidth = grid.cellSize.x;
            }

            if (cellWidth > 1f)
            {
                // 198 宽度的格子对应约 45 号字，168 宽度对应约 38 号字
                _badgeText.fontSize = Mathf.Clamp(Mathf.RoundToInt(cellWidth * 0.23f), 26, 48);
            }
        }
    }
    public void FlyToCell(ChessView tile, Transform parent, Action onComplete)
    {
        
        RectTransform selfRT = GetComponent<RectTransform>();
        GameObject clone = _bowlGrid.PhantomPool.GetObject();
        clone.transform.SetParent(parent.parent, false); // 设到指定的飞行层级
        BowlView cloneView = clone.GetComponent<BowlView>();
        if (cloneView != null) 
        {
            if (cloneView._badgeGroup != null) cloneView._badgeGroup.SetActive(false); 
            if (cloneView._mesk != null) cloneView._mesk.SetActive(false);

            bool isEmojiActive = this.bowl.isEmoji && GameDataManager.Instance.UserData.IsEmojiOn;
            if (isEmojiActive)
            {
                if (cloneView._textDisplay != null)
                {
                    cloneView._textDisplay.gameObject.SetActive(false);
                }

                if (cloneView._emojiDisplay != null && this._emojiDisplay != null)
                {
                    cloneView._emojiDisplay.gameObject.SetActive(true);
                    cloneView._emojiDisplay.sprite = this._emojiDisplay.sprite;
                    cloneView._emojiDisplay.color = this._emojiDisplay.color;
                }
            }
            else
            {
                if (cloneView._emojiDisplay != null)
                {
                    cloneView._emojiDisplay.gameObject.SetActive(false);
                }
                // 复制文字内容和颜色，解决“看不到字”的问题
                if (cloneView._textDisplay != null && this._textDisplay != null) 
                {
                    cloneView._textDisplay.gameObject.SetActive(true);
                    cloneView._textDisplay.enabled = true;
                    cloneView._textDisplay.text = this._textDisplay.text;
                    cloneView._textDisplay.color = this._textDisplay.color;
                    cloneView._textDisplay.resizeTextForBestFit = false;
                    cloneView._textDisplay.fontSize = _textDisplay.fontSize;

                    cloneView._textDisplay.alignment = _textDisplay.alignment;
                    cloneView._textDisplay.horizontalOverflow =
                        _textDisplay.horizontalOverflow;
                    cloneView._textDisplay.verticalOverflow =
                        _textDisplay.verticalOverflow;
                }
            }
           
            
            // 复制初始底板图，解决“上次飞行被染绿/红后，下次起飞直接是绿/红”的问题
            if (transform.childCount > 0 && clone.transform.childCount > 0)
            {
                Image myBg = transform.GetChild(0).GetComponent<Image>();
                Image cloneBg = clone.transform.GetChild(0).GetComponent<Image>();
                if (myBg != null && cloneBg != null)
                {
                    cloneBg.sprite = myBg.sprite;
                    cloneBg.color = myBg.color;
                }
            }
        } 
        
        RectTransform cloneRT = clone.GetComponent<RectTransform>();
        Canvas canvas = clone.GetComponent<Canvas>();
        // if(canvas == null ) 
        //     canvas = clone.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingLayerName = UIPanelLayer.TipsPanel;
        canvas.sortingOrder = 10;
        
        // 2. 一次性复制原尺寸+锚点
        cloneRT.anchorMin = new Vector2(0.5f,0.5f);
        cloneRT.anchorMax = new Vector2(0.5f,0.5f);
        cloneRT.sizeDelta = selfRT.sizeDelta;
        cloneRT.pivot = selfRT.pivot;
        cloneRT.localScale = selfRT.localScale * 1.1f;
        clone.transform.position = selfRT.position;
        
        // ======================= 核心修改：计算到达边缘的位置 =======================
        Vector3 startWorld = clone.transform.position;
        // 目标格子的中心点
        Vector3 centerWorld = tile.TileTransform.TransformPoint(tile.TileTransform.rect.center);
        // 计算目标格子在世界空间下的一半宽度（即边缘半径）
        float tileEdgeRadius = tile.TileTransform.TransformVector(new Vector3(tile.TileTransform.rect.width * 0.5f, 0, 0)).magnitude;
        Vector3 dir = (centerWorld - startWorld).normalized;
        // 新的飞行终点设为：目标格子的边缘
        Vector3 endWorld = centerWorld - dir * tileEdgeRadius;
        float fullDistance = Vector3.Distance(startWorld, centerWorld);
        float flyDistance = Vector3.Distance(startWorld, endWorld);
        if (fullDistance <= tileEdgeRadius)
        {
            endWorld = centerWorld;
            flyDistance = fullDistance;
        }
        // Vector3 endWorld = tile.TileTransform.TransformPoint(tile.TileTransform.rect.center);
        // float distance = Vector3.Distance(clone.transform.position, endWorld);
        float duration1 = Mathf.Sqrt(flyDistance) * 0.08f;
        float duration = Mathf.Clamp(duration1, 0.15f, 0.45f);
        // Debug.Log($"飞行距离: {flyDistance}, 预计时间: {duration1}, 最终限制时间: {duration}");
        float   switchDist = cloneRT.TransformVector(new Vector3(cloneRT.sizeDelta.x * 0.5f, 0, 0)).magnitude;    // 剩余 半格宽度 时换图
        // bool    hasSwitched = false;                // 只换一次
        clone.transform.DOMove(endWorld, duration).SetEase(Ease.Linear);
            // .OnUpdate(() =>
            // {
            //     if (hasSwitched || !clone) return;
            //     float remain = Vector3.Distance(clone.transform.position, endWorld);
            //     // Debug.Log($"当前距离 {remain} 检查距离 {switchDist} 当前位置{clone.transform.position} 目标位置{endWorld} ");
            //     if (remain <= switchDist) 
            //     {
            //         if (tile.CurrState == TileState.Success)
            //         {
            //             if (_isGoldLeaf)
            //             {
            //                 if (bowl.count >= 1)
            //                 {
            //                     tile._isGoldLeaf = false;
            //                     clone.transform.GetChild(0).GetComponent<Image>().sprite =  AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("success_bg");
            //                 }
            //                 else
            //                 {
            //                     clone.transform.GetChild(0).GetComponent<Image>().sprite =  AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("goldLeaf");
            //                     tile._isGoldLeaf = _isGoldLeaf;
            //                 }
            //             }
            //             else
            //             {
            //                 clone.transform.GetChild(0).GetComponent<Image>().sprite =  AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("success_bg");
            //                 tile._isGoldLeaf = _isGoldLeaf;
            //             }
            //            
            //         }else if (tile.CurrState is TileState.Error or TileState.Fill)
            //         {
            //             if (_isGoldLeaf)
            //             {
            //                 if (bowl.count >= 1)
            //                 {
            //                     clone.transform.GetChild(0).GetComponent<Image>().sprite =  AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("error_bg");
            //                 }
            //                 else
            //                 {
            //                     clone.transform.GetChild(0).GetComponent<Image>().sprite =  AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("goldLeaf");
            //                    
            //                 }
            //             }
            //             else
            //             {
            //                 clone.transform.GetChild(0).GetComponent<Image>().sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("error_bg");
            //             }
            //             tile._isGoldLeaf = _isGoldLeaf;
            //         }
            //         hasSwitched = true;
            //     }
            // });
        clone.transform.DOScale(tile.TileTransform.localScale * 0.5f, duration).SetEase(Ease.Linear)
            .OnComplete(() =>
            {
                // Vector3 targetWorldScale = tile.TileTransform.lossyScale;
                // clone.transform.DOScale(targetWorldScale, 0.01f).SetEase(Ease.Linear)
                //     .OnComplete(() =>
                //     {
                //         if(clone && clone.activeInHierarchy) 
                //         {
                //             _bowlGrid.PhantomPool.ReturnObjectToPool(clone.GetComponent<PoolObject>());
                //         }
                //         onComplete?.Invoke();
                //     });
                if(clone && clone.activeInHierarchy) 
                {
                    _bowlGrid.PhantomPool.ReturnObjectToPool(clone.GetComponent<PoolObject>());
                }
                onComplete?.Invoke();
            });
    }
    /// <summary>
    /// 将字块变成透明占位符，保留网格位置但不响应点击
    /// </summary>
    public void TurnIntoPlaceholder()
    {
        isPlaceholder = true;
        _bg.gameObject.SetActive(false);
        _textDisplay.gameObject.SetActive(false);
        if (_emojiDisplay != null) _emojiDisplay.gameObject.SetActive(false);
        _badgeGroup.SetActive(false);
        _mesk.SetActive(false);
    
        // 关闭射线检测，防止被点击
        var raycaster = GetComponent<GraphicRaycaster>();
        if (raycaster != null) raycaster.enabled = false;
    }
    /// <summary>
    /// 恢复为正常状态（对象池复用时调用）
    /// </summary>
    public void ResetFromPlaceholder()
    {
        isPlaceholder = false;
        _bg.gameObject.SetActive(true);
        var raycaster = GetComponent<GraphicRaycaster>();
        if (raycaster != null) raycaster.enabled = true;
    }
    
    #region 点击事件
    public void Lock()
    {
        _mesk.SetActive(true);
        if (_badgeGroup != null) _badgeGroup.SetActive(false);
    }
    public void Unlock()
    {
        _mesk.SetActive(false);
        _bg.enabled = true; // 恢复底图
        _bg.gameObject.SetActive(true);
        
        // 确保能被再次点击
        isPlaceholder = false;
        var raycaster = GetComponent<GraphicRaycaster>();
        if (raycaster != null) raycaster.enabled = true;
        
        RefreshContentDisplay();
        UpdateBadge(); // 恢复角标数字
    }

    private enum ClickState { Idle, ScalingUp, Ready, ScalingDown }
    private ClickState _currentState = ClickState.Idle;
    private Coroutine _clickRoutine;
    public void OnPointerDown(PointerEventData eventData)
    {
        ChessPlayArea.Instance?.NotifyPlayerInteraction();
        //if (!PassDebounce()) return;
        //_bowlHanding = true;
        transform.DOScale(1.05f, 0.01f);
        AudioManager.Instance.PlaySoundEffect("WordClick");
        
        //if (ChessBowlGrid._isProcessing) return;
        //if(_clickRoutine != null) StopCoroutine(_clickRoutine);
        //_clickRoutine = StartCoroutine(ClickSequence());
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        //if (!_bowlHanding && !PassDebounce()) return;
        transform.DOScale(1f, 0.01f);
        OnClickHandler?.Invoke(this);                    // 业务回调
        AudioManager.Instance.TriggerVibration(40,40);
        
        //_bowlHanding = false;
        //if(_currentState != ClickState.Ready) return;
        //if(_clickRoutine != null) StopCoroutine(_clickRoutine);
        //_clickRoutine = StartCoroutine(ReleaseSequence());
    }
    private IEnumerator ClickSequence()
    {
        _currentState = ClickState.ScalingUp;
        transform.DOScale(1.15f, 0.1f);
        AudioManager.Instance.PlaySoundEffect("WordClick");
        yield return new WaitForSeconds(0.01f);
        _currentState = ClickState.Ready;
        yield return new WaitForSeconds(0.05f);
    }
    private IEnumerator ReleaseSequence()
    {
        _currentState = ClickState.ScalingDown;
        transform.DOScale(1f, 0.1f);
        OnClickHandler?.Invoke(this);
        yield return new WaitForSeconds(0.01f);
        _currentState = ClickState.Idle;
    }
    private float lastClickTime = -1f;
    private const float DEBOUNCE_INTERVAL = 0.15f;   // 可调
    /// <summary>
    /// 点击防抖
    /// </summary>
    /// <returns></returns>
    private bool PassDebounce()
    {
        if (Time.time - lastClickTime < DEBOUNCE_INTERVAL)
        {
            return false;
        }
        lastClickTime = Time.time;
        return true;
    }
    #endregion
    private void OnDisable()
    {
        OnClickHandler = null;
        _mesk.SetActive(false);
        _textDisplay.text = "";
        bowl = null;
    }
    
    /// <summary>
    /// 统一刷新文字与 Emoji 的互斥显隐（供 Setup、Unlock、开关切换共用）
    /// </summary>
    public void RefreshContentDisplay()
    {
        // 已消除的占位符或无效数据不处理，避免破坏网格占位
        if (bowl == null || isPlaceholder || bowl.status == 2) return;

        bool isEmojiActive = bowl.isEmoji && GameDataManager.Instance.UserData.IsEmojiOn;

        if (isEmojiActive)
        {
            _textDisplay.gameObject.SetActive(false);
            if (_emojiDisplay != null)
            {
                _emojiDisplay.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas(bowl.letter);
                _emojiDisplay.enabled = true;
                _emojiDisplay.gameObject.SetActive(true);
            }
        }
        else
        {
            if (_emojiDisplay != null)
            {
                _emojiDisplay.gameObject.SetActive(false);
            }
            _textDisplay.text = bowl.letter;
            _textDisplay.enabled = true;
            _textDisplay.gameObject.SetActive(true);
            ApplyFontSize(GameDataManager.Instance.UserData.IsLargeTextOn);
        }
    }
}
