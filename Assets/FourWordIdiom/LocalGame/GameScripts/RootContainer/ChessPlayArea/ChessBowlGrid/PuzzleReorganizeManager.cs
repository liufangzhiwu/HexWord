using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(ChessBowlGrid))]
public class PuzzleReorganizeManager : MonoBehaviour
{
    [Header("配置")]
    public GameObject sceneBroom;
    
    private ChessBowlGrid _bowlGrid;

    // 状态锁，防止并发和重复触发
    private bool _hasTriggeredThisLevel = false;
    private bool _isSweeping = false;
    
    // 缓存动画引用，方便随时安全掐断
    private Tween _broomLifecycleTween; 

    private void Awake()
    {
        _bowlGrid = GetComponent<ChessBowlGrid>();
        if (sceneBroom != null)
        {
            sceneBroom.SetActive(false); 
            Button btn = sceneBroom.GetComponent<Button>();
            if (btn != null) btn.onClick.AddListener(OnBroomClicked);
        }
    }

    private void OnEnable()
    {
        // 每次重新打开关卡，重置状态
        _hasTriggeredThisLevel = false;
        _isSweeping = false;
        if (sceneBroom != null) sceneBroom.SetActive(false);
        KillBroomTween();
    }

    private void OnDisable()
    {
        // 界面关闭时，绝对安全地清理所有状态
        KillBroomTween();
    }


    /// <summary>
    /// 在每次玩家答对一个词后调用
    /// </summary>
    public void CheckReorganizeCondition()
    {
        if (_hasTriggeredThisLevel || _isSweeping || sceneBroom == null) return;
        if (_bowlGrid.GridList == null || _bowlGrid.GridList.Count == 0) return;

        GridLayoutGroup gridLayout = _bowlGrid.GetComponent<GridLayoutGroup>();
        int m = gridLayout.constraintCount; // m是每行的最大字块占位数
        var allTiles = _bowlGrid.GridList;
        
        // S: 待填字块占位数 (字块被临时填入，未判定正确前，仍算占位状态)
        // 也就是说，只有 status == 2 (被彻底销毁过关) 的才不算 S
        int S = allTiles.Count(t => t.bowl.status != 2);
        if (S == 0) return;

        // 计算 n' (有待填字块占位的行数)
        // 找到最后一个非 status==2 的字块索引
        int lastRealIndex = allTiles.FindLastIndex(t => t.bowl.status != 2);
        if (lastRealIndex == -1) return;
        
        int n_prime = (lastRealIndex / m) + 1; 

        // 策划条件判定 1：n' >= 3
        if (n_prime < 3) return;
        
        // 策划条件判定 2：n' * m - S >= m  (整理道具至少得帮玩家减少一行)
        int emptySlotsCount = (n_prime * m) - S;
        if (emptySlotsCount < m) return;

        // 策划条件判定 3：n'的每行的空位数 >= 2 
        // 修正：要求这 n' 行中，【每一行】都必须至少空出 2 个位置（或者全空）
        for (int row = 0; row < n_prime; row++)
        {
            int emptyCountInRow = 0;
            for (int col = 0; col < m; col++)
            {
                int index = row * m + col;
                // 如果索引超界，或者该位置的字块已经被消除(status==2)或者变成了占位符
                if (index >= allTiles.Count || allTiles[index].bowl.status == 2 || allTiles[index].isPlaceholder)
                {
                    emptyCountInRow++;
                }
            }
            
            // 如果某一行（在 0 到 n_prime-1 范围内）空出的位置小于2个，直接否决本次触发
            if (emptyCountInRow < 2) return; 
        }

        SpawnBroom(n_prime, m, allTiles);
    }

    private void SpawnBroom(int n_prime, int m, List<BowlView> allTiles)
    {
        // 策划规则：从下往上找，如果这行还有待填字未填入，则在这行，从左向右取第一个空位
        int targetRow = -1;
        int targetCol = -1;
        
        for (int row = n_prime - 1; row >= 0; row--)
        {
            bool rowHasUnfilledTile = false;
            int firstEmptyColInThisRow = -1;
            
            for (int col = 0; col < m; col++)
            {
                int index = row * m + col;
                
                // 只要这个字还没被彻底消掉 (status != 2) 就算这行活着
                if (index < allTiles.Count && allTiles[index].bowl.status != 2 && !allTiles[index].isPlaceholder)
                {
                    rowHasUnfilledTile = true;
                }
                
                // 找这行的第一个空位（被消除的、占位符、或者超界不存在的）
                if (firstEmptyColInThisRow == -1)
                {
                    if (index >= allTiles.Count || allTiles[index].bowl.status == 2 || allTiles[index].isPlaceholder)
                    {
                        firstEmptyColInThisRow = col;
                    }
                }
            }

            // 只要这行还有活着的字，且找到了空位，就在这行的空位出道具！
            if (rowHasUnfilledTile && firstEmptyColInThisRow != -1)
            {
                targetRow = row;
                targetCol = firstEmptyColInThisRow;
                break; // 找到目标，立刻停止往上层寻找
            }
        }

        // 如果没找到符合条件的位置，安全退出
        if (targetRow == -1 || targetCol == -1) return; 

        _hasTriggeredThisLevel = true;

        // ====================================================================
        // 🌟 核心修复：纯数学推算 GridLayoutGroup 的绝对世界坐标！绝对不会盖在实体字上！
        // ====================================================================
        GridLayoutGroup grid = _bowlGrid.GetComponent<GridLayoutGroup>();
        RectTransform gridRect = grid.GetComponent<RectTransform>();
        
        // 获取 GridLayoutGroup 的所有核心参数
        float cellWidth = grid.cellSize.x;
        float cellHeight = grid.cellSize.y;
        float spacingX = grid.spacing.x;
        float spacingY = grid.spacing.y;
        float paddingLeft = grid.padding.left;
        float paddingTop = grid.padding.top;

        // 计算目标空位在 GridLayoutGroup 内部的精确 LocalPosition
        // 注意：UGUI 坐标系中，向下延伸 Y 是负数
        float localX = paddingLeft + targetCol * (cellWidth + spacingX) + (cellWidth * 0.5f);
        float localY = -(paddingTop + targetRow * (cellHeight + spacingY) + (cellHeight * 0.5f));

        // 因为我们要计算的是锚点在左上角时的坐标，需要根据 gridRect 的实际 Pivot 进行修正
        // 一般 GridLayoutGroup 的 Pivot 是 (0.5, 0.5)
        float pivotOffsetX = gridRect.rect.width * gridRect.pivot.x;
        float pivotOffsetY = gridRect.rect.height * (1f - gridRect.pivot.y);
        
        Vector2 targetLocalPos = new Vector2(localX - pivotOffsetX, localY + pivotOffsetY);

        // 将算出的本地完美坐标转换到世界坐标系
        Vector3 targetWorldPos = gridRect.TransformPoint(targetLocalPos);
        
        // 赋予扫把绝对位置
        sceneBroom.transform.position = targetWorldPos;

        // ====================================================================
        // 下面保持你原有的 DOTween 动画逻辑不变
        // ====================================================================
        sceneBroom.SetActive(true);
        sceneBroom.GetComponent<Button>().interactable = true;
        CanvasGroup cg = sceneBroom.GetComponent<CanvasGroup>();
        if (cg == null) cg = sceneBroom.AddComponent<CanvasGroup>();
        
        cg.alpha = 0f;
        sceneBroom.transform.localScale = Vector3.one * 0.5f;

        _broomLifecycleTween = DOTween.Sequence()
            .SetLink(sceneBroom) 
            .Append(cg.DOFade(1f, 0.2f))
            .Join(sceneBroom.transform.DOScale(1f, 0.2f).SetEase(Ease.OutBack))
            .AppendInterval(30f) 
            .Append(cg.DOFade(0f, 0.2f))
            .Join(sceneBroom.transform.DOScale(0.5f, 0.2f).SetEase(Ease.InQuad))
            .OnComplete(() =>
            {
                sceneBroom.SetActive(false); 
            });
    }
    private void OnBroomClicked()
    {
        // 状态锁：防止连点
        if (_isSweeping) return;
        _isSweeping = true;

        // 1. 掐断 30 秒自动消失的时间轴
        KillBroomTween();
        
        // 2. 禁用按钮，防止狂点
        sceneBroom.GetComponent<Button>().interactable = false;

        // 3. 执行安全的整理流水线
        StartSweepPipeline();
    }

    private void StartSweepPipeline()
    {
        Sequence sweepSeq = DOTween.Sequence().SetLink(gameObject);

        // A. 摇摆动画 (因为你只有一张图，直接让整个图片左右摇一下)
        sweepSeq.Append(sceneBroom.transform.DORotate(new Vector3(0, 0, 15f), 0.12f).SetLoops(4, LoopType.Yoyo));

        // B. 扫把淡出 & 真实字块缩小 (全部变隐形)
        List<BowlView> realTiles = _bowlGrid.GridList.Where(t => t.bowl.status != 2).ToList();
        
        sweepSeq.Append(sceneBroom.GetComponent<CanvasGroup>().DOFade(0f, 0.2f));
        sweepSeq.Join(sceneBroom.transform.DOScale(0f, 0.2f));
        foreach (var tile in realTiles)
        {
            sweepSeq.Join(tile.transform.DOScale(0f, 0.2f).SetEase(Ease.InBack));
        }

        // C. 数据清理与强制刷新排版 (趁着隐形，瞬间挪位)
        sweepSeq.AppendCallback(() =>
        {
            sceneBroom.SetActive(false); // 彻底隐藏扫把

            // 回收底层真正的废弃网格占位符
            List<BowlView> trashes = _bowlGrid.GridList.Where(t => t.bowl.status == 2).ToList();
            foreach (var trash in trashes)
            {
                _bowlGrid.GridList.Remove(trash);
                trash.gameObject.SetActive(false);
                _bowlGrid.LetterTilePool.ReturnObjectToPool(trash.GetComponent<PoolObject>());
            }

            // 在这里强制重建，让剩下的格子瞬间吸附过去
            LayoutRebuilder.ForceRebuildLayoutImmediate(_bowlGrid.GetComponent<RectTransform>());
            Canvas.ForceUpdateCanvases(); // 补充一句，确保 Unity 底层 UI 引擎立刻结算完毕新坐标
        });

        // D. 真实字块放大显现 (在新的完美位置上长出来)
        sweepSeq.AppendInterval(0.05f); // 稍微留 0.05 秒的物理渲染容错差
        sweepSeq.AppendCallback(() =>
        {
            foreach (var tile in realTiles)
            {
                tile.transform.DOScale(1f, 0.2f).SetEase(Ease.OutBack);
            }
            
            // 重置角度防残留
            sceneBroom.transform.localRotation = Quaternion.identity; 
            _isSweeping = false; 
        });
    }
    private void KillBroomTween()
    {
        if (_broomLifecycleTween != null && _broomLifecycleTween.IsActive())
        {
            _broomLifecycleTween.Kill();
            _broomLifecycleTween = null;
        }
    }
}