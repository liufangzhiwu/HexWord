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
    private bool _restoreDone = false;
    
    // 缓存动画引用，方便随时安全掐断
    private Tween _broomLifecycleTween;

    private ChessStageController StageController => ChessStageController.Instance;
    private ChessStageProgressData CurrData => StageController != null ? StageController.CurrStageData : null;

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
        // 每次重新打开关卡，重置运行时状态（道具是否出现过以存档为准，见 TryRestoreBroomFromSave）
        _hasTriggeredThisLevel = false;
        _isSweeping = false;
        _restoreDone = false;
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
        if (sceneBroom == null) return;
        // 本关道具已出现过（含续局从存档恢复）则不再触发
        if (_hasTriggeredThisLevel || _isSweeping || (CurrData != null && CurrData.ReorganizeBroomShown)) return;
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

        // 出现后不自动消失：记录到关卡进度并立即落盘，重玩/进下一关随新进度重置
        ChessStageProgressData data = CurrData;
        if (data != null)
        {
            data.ReorganizeBroomShown = true;
            data.ReorganizeBroomSlot = targetRow * m + targetCol;
            data.SaveToFile();
        }

        ShowBroomAt(targetRow, targetCol);
    }

    /// <summary>
    /// 按目标槽位（行/列）计算世界坐标并展示扫把。
    /// 出现后常驻，不再有 30 秒自动消失逻辑。
    /// </summary>
    private void ShowBroomAt(int targetRow, int targetCol)
    {
        if (sceneBroom == null) return;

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
        // 出现动画：淡入 0.2s + 缩放弹出，之后常驻（不再自动消失）
        // ====================================================================
        KillBroomTween();
        sceneBroom.SetActive(true);
        Button btn = sceneBroom.GetComponent<Button>();
        if (btn != null) btn.interactable = true;
        CanvasGroup cg = sceneBroom.GetComponent<CanvasGroup>();
        if (cg == null) cg = sceneBroom.AddComponent<CanvasGroup>();
        
        cg.alpha = 0f;
        sceneBroom.transform.localScale = Vector3.one * 0.5f;

        _broomLifecycleTween = DOTween.Sequence()
            .SetLink(sceneBroom)
            .Append(cg.DOFade(1f, 0.2f))
            .Join(sceneBroom.transform.DOScale(1f, 0.2f).SetEase(Ease.OutBack));
    }

    /// <summary>
    /// 续局恢复：本关存档里记录过整理道具已出现且未使用，则按存档槽位还原显示。
    /// 由 ChessBowlGrid.SetupGrid 在字盘布局完成后调用。
    /// </summary>
    public void TryRestoreBroomFromSave()
    {
        if (sceneBroom == null || _restoreDone) return;
        _restoreDone = true;

        ChessStageProgressData data = CurrData;
        if (data == null || !data.ReorganizeBroomShown) return;
        if (_bowlGrid.GridList == null || _bowlGrid.GridList.Count == 0) return;

        _hasTriggeredThisLevel = true;

        GridLayoutGroup grid = _bowlGrid.GetComponent<GridLayoutGroup>();
        int m = Mathf.Max(1, grid.constraintCount);
        int slot = data.ReorganizeBroomSlot;
        int tileCount = _bowlGrid.GridList.Count;
        if (slot < 0) slot = tileCount;
        if (slot > tileCount) slot = tileCount;

        // 续局时已消除的占位符不会重新创建、字块会紧凑排布；
        // 这里在存档槽位补一个透明占位符，让扫把还原到与上次相同的行列空位。
        bool needPlaceholder = slot >= tileCount ||
                               !(_bowlGrid.GridList[slot].bowl.status == 2 || _bowlGrid.GridList[slot].isPlaceholder);
        if (needPlaceholder)
        {
            InsertPlaceholderAt(slot);
        }

        int targetRow = slot / m;
        int targetCol = slot % m;
        ShowBroomAt(targetRow, targetCol);
        Debug.Log($"[整理道具] 续局恢复扫把显示：槽位 {slot}（第 {targetRow} 行第 {targetCol} 列，每行 {m} 格）");
    }

    /// <summary>
    /// 在字盘指定 index 处插入一个透明占位符（只占网格位置，不显示、不响应点击）。
    /// </summary>
    private void InsertPlaceholderAt(int index)
    {
        int clamped = Mathf.Clamp(index, 0, _bowlGrid.GridList.Count);
        BowlView view = _bowlGrid.LetterTilePool.GetObject<BowlView>();
        Bowl dummy = new Bowl { id = "b_broom_slot", letter = "", status = 2, count = 0 };
        view.Setup(dummy, _bowlGrid);
        // Setup 对 status==2 会关掉节点，这里重新打开并转为透明占位符
        view.gameObject.SetActive(true);
        view.TurnIntoPlaceholder();
        view.transform.SetSiblingIndex(Mathf.Min(clamped, view.transform.parent.childCount - 1));
        _bowlGrid.GridList.Insert(clamped, view);
    }

    private void OnBroomClicked()
    {
        // 状态锁：防止连点
        if (_isSweeping) return;
        _isSweeping = true;

        // 1. 掐断扫把出现动画（出现后常驻，无需再处理自动消失时间轴）
        KillBroomTween();

        // 2. 道具已被使用：清掉存档里的"已出现待使用"记录，立即落盘
        ChessStageProgressData data = CurrData;
        if (data != null)
        {
            data.ReorganizeBroomShown = false;
            data.ReorganizeBroomSlot = -1;
            data.SaveToFile();
        }
        
        // 3. 禁用按钮，防止狂点
        Button btn = sceneBroom.GetComponent<Button>();
        if (btn != null) btn.interactable = false;

        // 4. 执行安全的整理流水线
        StartSweepPipeline();
    }

    private void StartSweepPipeline()
    {
        Sequence sweepSeq = DOTween.Sequence().SetLink(gameObject);

        // A. 摇摆动画 (因为你只有一张图，直接让整个图片左右摇一下)
        sweepSeq.Append(sceneBroom.transform.DORotate(new Vector3(0, 0, 15f), 0.12f).SetLoops(4, LoopType.Yoyo));

        // B. 扫把淡出 & 真实字块缩小 (全部变隐形)
        List<BowlView> realTiles = _bowlGrid.GridList.Where(t => t.bowl.status != 2 && !t.isPlaceholder).ToList();
        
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
            List<BowlView> trashes = _bowlGrid.GridList.Where(t => t.bowl.status == 2 || t.isPlaceholder).ToList();
            foreach (var trash in trashes)
            {
                _bowlGrid.GridList.Remove(trash);
                trash.gameObject.SetActive(false);
                _bowlGrid.LetterTilePool.ReturnObjectToPool(trash.GetComponent<PoolObject>());
            }

            // 整理后的待填格子数 n'：按与新关卡进场一致的规则重新判定每行列数与格子尺寸
            // （标准：n'≤24 → 6 列；25~28 → 7 列；29~32 → 8 列；宽屏走 8/9/10 列 + 统一内容列宽）
            int remainingCount = realTiles.Count;
            if (ChessPlayArea.Instance != null)
            {
                ChessPlayArea.Instance.RelayoutBowlGridByCount(remainingCount);
            }
            else
            {
                // 兜底：极端情况拿不到面板时仅重建当前网格
                LayoutRebuilder.ForceRebuildLayoutImmediate(_bowlGrid.GetComponent<RectTransform>());
                Canvas.ForceUpdateCanvases();
            }
        });

        // D. 真实字块放大显现 (在新的完美位置上长出来)
        sweepSeq.AppendInterval(0.05f); // 稍微留 0.05 秒的物理渲染容错差
        sweepSeq.AppendCallback(() =>
        {
            foreach (var tile in realTiles)
            {
                if (tile != null) tile.transform.DOScale(1f, 0.2f).SetEase(Ease.OutBack);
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
