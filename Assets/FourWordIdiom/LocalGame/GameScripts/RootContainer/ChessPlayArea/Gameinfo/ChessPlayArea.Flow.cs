using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FourWordIdiom.LocalGame.GameScripts.Controller;
using UnityEngine;
using UnityEngine.UI;

/**
 * 核心流水线 (ChessPlayArea.Flow.cs)
 * 负责游戏核心流水线：通关、找对词、错误处理
 */
public partial class ChessPlayArea
{
    private IEnumerator SetupGameData()
    {
        // ★ 开局兜底：清掉上一局可能残留的「时间到！」横幅 / 红屏。
        //   横幅的退场靠协程，面板一失活协程就没了，所以进关时再抹一次最保险
        //   （覆盖"没走 OnDisable 就换关 / 直接重开"的路径）。
        DestroyTimeUpBanner();
        ResetTimeUpRedScreen();

        _hasTriggeredHintReminderThisLevel = false;
        _isStuckTimerRunning = false;
        _stuckTimer = 0f;
        // ★ 道具演出的重入锁随关卡会话复位：万一上一局是在演出中途退出的
        //   （协程被面板失活掐断，RunToolFlow 的收尾没跑到），这里兜住，避免道具永久点不动。
        _toolFlowRunning = false;
        // ★ 本关统计口径（错误/道具）随关卡会话重置，见 ResetLevelStatCounters 注释。
        //   换关必清；同关续局保留已累计（不在这里无条件清，避免"退出再进就洗白失误"）。
        //   新开一局的强制清零在 ChessStageController.SetStageData 里做（force=isFreshBoard）。
        ResetLevelStatCounters(CurrStageData.StageId, force: false);
        //清理一下棋盘
        chessboardGrid.Clear();
        puzzleTileTable.Clear();
        ResetIceBreakState();
        yield return new WaitForEndOfFrame();
        EventDispatcher.instance.TriggerChangeTopRaycast(false);
        SetToolButtonsEnabled(false); // 强制禁用所有道具按钮
        chessboardGrid.IsBlockInput = true; // 强制锁死棋盘
        ChessBowlGrid.IsTutorialBlocking = true;
        IsClickAuto = false;
        
        // ==========================================
        // 先执行你原版的缩放和尺寸适配逻辑
        // ==========================================
        RectTransform chessRectTransform = chessboardGrid.GetComponent<RectTransform>();
        RectTransform btnParent = HitsBtn.transform.parent.GetComponentInParent<RectTransform>();
        RectTransform bowlRectTransform = puzzleTileTable.GetComponent<RectTransform>();

        // ==========================================
        // 宽屏（R<1.65）统一内容列宽：
        // 待填字按 8/9/10 列并使用标准 6/7/8 列格子尺寸时，标准 1318 面板放不下，
        // 因此宽屏下把棋盘 / 按钮行 / 待填字三块统一撑到同一列宽 W（居中，内部各自居中布局），
        // 上限为根画布宽度（Expand 缩放下宽屏画布更宽），不足时按可用宽度等比收缩格子。
        // 非宽屏不进入此逻辑，保持原标准效果。
        // ==========================================
        GridLayoutGroup bowlGrid = puzzleTileTable.GetComponent<GridLayoutGroup>();
        int puzzleCount = ChessStageController.Instance.CurrStageData.Puzzles.Count;
        BowlGridLayoutPlan bowlPlan = ComputeBowlGridLayoutPlan(puzzleCount, UIUtilities.REFERENCE_WIDTH + 2f);
        bool isWideScreen = bowlPlan.isWideScreen;
        float wideContentWidth = bowlPlan.contentWidth; // 宽屏统一内容列宽（非宽屏为 0，不启用）

        if (UIUtilities.IsiPad())
        {
            VerticalLayoutGroup vlg = chessboardGrid.transform.parent.GetComponent<VerticalLayoutGroup>();
            if (vlg != null)
            {
                vlg.childControlWidth = false;
                vlg.childForceExpandWidth = false;
                vlg.childAlignment = TextAnchor.UpperCenter; // 保证iPad上的1242容器整体居中
            }

            if (isWideScreen && wideContentWidth > 0f)
            {
                chessRectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, wideContentWidth);
                btnParent.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, wideContentWidth);
                bowlRectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, wideContentWidth);
            }
            else
            {
                chessRectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, UIUtilities.REFERENCE_WIDTH);
                btnParent.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, UIUtilities.REFERENCE_WIDTH);
                bowlRectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, UIUtilities.REFERENCE_WIDTH + 2);
            }
            chessRectTransform.localScale = Vector3.one;
            bowlRectTransform.localScale = Vector3.one;
            btnParent.localScale = Vector3.one;
        }
        else
        {
            float scale = UIUtilities.GetScreenRatio();
            if (scale < 0.85f)
            {
                chessRectTransform.localScale = new Vector3(scale + 0.08f, scale + 0.08f, scale + 0.08f);
                bowlRectTransform.localScale = new Vector3(scale + 0.06f, scale + 0.06f, scale + 0.06f);
                btnParent.localScale = new Vector3(scale, scale, scale);
            }
            else if (scale > 1f)
            {
                VerticalLayoutGroup vlg = chessboardGrid.transform.parent.GetComponent<VerticalLayoutGroup>();
                if (vlg != null)
                {
                    vlg.childControlWidth = false;
                    vlg.childForceExpandWidth = false;
                    vlg.childAlignment = TextAnchor.UpperCenter; // 保证胖手机上的1242容器整体居中
                }

                if (isWideScreen && wideContentWidth > 0f)
                {
                    chessRectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, wideContentWidth);
                    btnParent.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, wideContentWidth);
                    bowlRectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, wideContentWidth);
                }
                else
                {
                    chessRectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                        UIUtilities.REFERENCE_WIDTH);
                    btnParent.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, UIUtilities.REFERENCE_WIDTH);
                    bowlRectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                        UIUtilities.REFERENCE_WIDTH + 2);
                }
            }
        }

        // ==========================================
        // 强制刷新布局，确保下面拿到的是设置后的真实宽度
        // ==========================================
        yield return new WaitForEndOfFrame();
        LayoutRebuilder.ForceRebuildLayoutImmediate(chessboardGrid.GetComponent<RectTransform>());
        float spacing = 4f;
        // 设置尺寸
        // int maxRow = CurrStageData.MaxRow;
        // int maxCol = CurrStageData.MaxCol;
        // int minRow = CurrStageData.MinRow;
        // int minCol = CurrStageData.MinCol;
        int rowCount = CurrStageData.MaxRow - CurrStageData.MinRow + 1;
        int colCount = CurrStageData.MaxCol - CurrStageData.MinCol + 1;
        float boardWidth = chessboardGrid.GetComponent<RectTransform>().rect.width; // 棋盘可用宽度
        float boardHeight = chessboardGrid.GetComponent<RectTransform>().rect.height; // 棋盘可用高度
        float widthTotalSpacing = (rowCount - 1) * spacing;
        float heightTotalSpacing = (colCount - 1) * spacing;

        float usableWidth = boardWidth - spacing * 2 - widthTotalSpacing;
        float usableHeight = boardHeight - spacing * 2 - heightTotalSpacing;

        float singleWidth = Mathf.Min(usableWidth / rowCount, 161f);
        float singleHeight = Mathf.Min(usableHeight / colCount, 161f);
        float usableSize = Mathf.Min(singleWidth, singleHeight);
        float leftMargin = (boardWidth - (usableSize * rowCount + widthTotalSpacing)) / 2f + 2;
        float bottomMargin = (boardHeight - (usableSize * colCount + heightTotalSpacing)) / 2f;

        // Debug.Log($"棋盘宽{boardWidth} 高{boardHeight} 内最大row {maxRow} 最小row {minRow}, 最大col {maxCol} 最小col {minCol}, 相差row {rowCount} 相差col {colCount}");
        // Debug.Log($"左边距{leftMargin} 底边距{bottomMargin} 每格尺寸: {usableSize-1} × {usableSize-2} 像素");
        ChessStageController.Instance.CurrStageData.ActiveSize = new Vector2(usableSize - 1, usableSize - 2);
        startLocation = (leftMargin, bottomMargin);

        //// 设置待填字
        GridLayoutGroup grid = bowlGrid;
        RectTransform gridRect = grid.GetComponent<RectTransform>();
        UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(gridRect.parent.GetComponent<RectTransform>());
        float availableWidth = gridRect.rect.width;
        // 进入关卡与整理道具后共用同一套判定（见 ComputeBowlGridLayoutPlan）
        bowlPlan = ComputeBowlGridLayoutPlan(puzzleCount, availableWidth);
        float cellWidth = bowlPlan.cellWidth;
        int layoutCols = bowlPlan.layoutCols;
        if (bowlPlan.isWideScreen)
            gridRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, bowlPlan.contentWidth);
        float cellHeight = cellWidth - 2f;
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = layoutCols;
        grid.cellSize = new Vector2(cellWidth, cellHeight);
        grid.transform.localScale = Vector3.one;
        
        yield return null;
        puzzleTileTable.transform.parent.gameObject.SetActive(true);
        yield return SetupGame();
        // 数据处理
        UsedPuzzles.Clear();
        // 填入最后一个单词
        var puzzles = CurrStageData.FoundTargetPuzzles;
        if (puzzles != null && puzzles.Count > 0)
        {
            string word = puzzles[^1]; // 或 puzzles[0]
            UpdateLevelData(word);
            foreach (var puzzle in puzzles)
            {
                UsedPuzzles.Add(puzzle);
            }
        }
        
        yield return null;
        if (ChessStageController.Instance.IsFirstEnterStage)
        {
            yield return PlayEnterStimulateFlow();
        }
        // 让棋盘开始显示出来
        yield return PlayEnterAnimation();
        
        // 记忆雷达扫描门卫：只有「本关无进度 + 本局尚未扫过」才播一次。
        // 注意不要把进度判断塞进 CheckMemoryMechanic —— 它还被难度仲裁/关前激励/解锁预告复用，
        // 在那里加门卫会误伤那些类型判定（续局被错判成非记忆关）。
        // IsFirstEnterStage=false 表示存档文件已存在（老存档天然兼容：有进度就直接不播）。
        bool isMemoryStage = ChessStageController.Instance.CheckMemoryMechanic(CurrStageData.StageId, out _);
        bool shouldScanMemory = isMemoryStage
                                && ChessStageController.Instance.IsFirstEnterStage
                                && !CurrStageData.MemoryScanned;
        if (shouldScanMemory)
        {
            // 先打标落盘再播动画：玩家在扫描途中杀进程，下次重进也不会再扫一遍。
            CurrStageData.MemoryScanned = true;
            CurrStageData.SaveToFile();
            Debug.Log($"[记忆雷达] 关卡 {CurrStageData.StageId} 首次扫描，已落盘 MemoryScanned=true");
            yield return StartRadarScanCoroutine();
        }
        else if (isMemoryStage)
        {
            Debug.Log($"[记忆雷达] 关卡 {CurrStageData.StageId} 命中规则但跳过扫描：" +
                      $"首次进入={ChessStageController.Instance.IsFirstEnterStage}, 已扫过={CurrStageData.MemoryScanned}");
        }
        
        _currentWordActiveSeconds = 0f;
        wordUserSeconds = 0;
        ResetTimeWarning();
        _remainingTime = CurrStageData.RemainingTime;

        // ★ 调试（DebugMenu）：如果预先设过"进关时的剩余时间"，这里消费一次。
        //   注意这是覆盖本关初始时间，不会写进存档的关卡进度，只在本次这一局生效。
        if (HasPendingDebugRemainingTime)
        {
            float debugSeconds = ConsumePendingDebugRemainingTime();
            _remainingTime = Mathf.Max(0.01f, debugSeconds);
            CurrStageData.RemainingTime = _remainingTime;
            Debug.Log($"[DebugMenu] 已应用预设剩余时间 {_remainingTime:F2}s（关 {CurrStageData.StageId}）");
        }
        // ★ 新一局（含退出重进 / 换关 / 重开游戏）回到正常倒计时：不限时只在复活的这一局内有效
        SetUnlimitedTime(false);
        _isTimerRunning = false;
        UpdateTimerUI();
        
        if (ChessStageController.Instance.IsFirstEnterStage)
        {
            // yield return new WaitForSeconds(1f);
            // ShopManager.shopManager.ShowLimitAdsPanel();
        }
        
        if (ChessStageController.Instance.IsFirstEnterStage)
        {
            // 记录本关难度模式（困难/极难的 HardView 提示面板已按需求移除，不再弹出）
            ChessStageController.Instance.CurLevelMode =
                ChessStageController.Instance.GetLevelDifficultyMode(CurrStageData.StageId);
        }

        yield return null;
        // 检查一下是否存在错误的成功状态
        chessboardGrid.FixChessState();
        // 触发新手引导检查
        chessboardGrid.IsBlockInput = false;
        ChessBowlGrid.IsTutorialBlocking = false;
        EventDispatcher.instance.TriggerCheckShowChessTutorial();
        yield return new WaitUntil(() => !SystemManager.Instance.PanelIsShowing(PanelType.ChessLearningGuide));
        // 横幅仅允许在暂停弹窗 / 拼字结算页展示（见 AdRuleManager.SetBannerSceneVisible），玩法进行中不再拉起
        yield return new WaitForSeconds(0.1f);
        // 飞蝴蝶道具（bug76：每关开局最多用 1 只，数量为 0 就不飞）
        // ★ 叶子关不自动触发蝴蝶：蝴蝶撒出的金币会与树叶叠图，故叶子关跳过自动飞出（不消耗道具）
        bool isLeafLevel = ChessStageController.Instance.CheckLeafMechanic(ChessStageController.Instance.CurrentStage, out _);
        if (ChessStageController.Instance.IsFirstEnterStage && useButterflyCount > 0 && !isLeafLevel)
        {
            // 第 1 关不飞蝴蝶（HexWord 原逻辑）；金币关卡同样不飞（WT 1.9.9 新增金币关检测）
            bool isGoldLevel = ChessStageController.Instance.CheckGoldMechanic(ChessStageController.Instance.CurrentStage, out _, out _);
            if (!new[] { 1, }.Contains(CurrStageData.StageId) && !isGoldLevel)
            {
                for (int i = 0; i < useButterflyCount; i++)
                {
                    GameObject effectButt = Instantiate(butterflyPrefab, butterflyObj.transform.parent);
                    EffectButterFlays.Add(effectButt);
                }

                ToolInfo toolInfo = GameDataManager.Instance.UserData.toolInfo[103];
                if (toolInfo.count > 0 || GameDataManager.Instance.UserData.butterflyTaskIsOpen)
                {
                    GameBase.GetComponent<CanvasGroup>().blocksRaycasts = false;
                    EventDispatcher.instance.TriggerChangeTopRaycast(false);
                    yield return new WaitForSeconds(0.2f);
                    UseButterfly();
                    yield return new WaitForSeconds(1.2f);
                    GameBase.GetComponent<CanvasGroup>().blocksRaycasts = true;
                }
            }

            // 本关错误/道具计数的清零已移到 ResetLevelStatCounters（SetupGameData 开头 +
            // ChessStageController.SetStageData），与是否飞蝴蝶无关，这里不再重复
        }
        
        SetToolButtonsEnabled(true);
        EventDispatcher.instance.TriggerChangeTopRaycast(true);
        AutoPassLevel();
    }

    public IEnumerator SetupGame()
    {
        // ★ 关键顺序：必须在生成棋盘/字块视图之前复核存档里的金箔标记。
        //   旧版本按「进度值」判定尾数，曾把 isGoldLeaf 写进了本不该出金箔的关卡（如 52），
        //   而该标记会整包落盘并在读档时原样还原，导致之后即使规则改了也一直出金箔。
        ClearResidualGoldLeafIfStageMismatch();

        chessboardGrid.ClearAllGoldLeafOnBowls();
        chessboardGrid.CreateChess();
        puzzleTileTable.CreatePuzzle();
        yield return new WaitUntil(() => chessboardGrid.GridList.Count > 0);

        if (CurrStageData.FoundTargetPuzzles.Count <= 0)
        {
            bool hasGoldLeaf = false;

            foreach (var bowl in CurrStageData.Puzzles)
            {
                if (bowl.isGoldLeaf)
                {
                    hasGoldLeaf = true;
                    break;
                }
            }

            if (hasGoldLeaf)
            {
                // 续局里沿用存档金箔：这里只做记录，便于区分"规则生成"和"存档还原"两种来源
                Debug.Log($"[Theme][金箔] 关卡={CurrStageData.StageId} 沿用存档金箔标记（不重新随机） 数量={CurrStageData.GoldLeafCount}");
            }
            else if (ThemeManager.Instance != null && ThemeManager.Instance.CanShowGoldLeaf())
            {
                //显示金箔
                int showGoldLeafCount =
                    Random.Range(ThemeManager.Instance.CountRange.x, ThemeManager.Instance.CountRange.y + 1);

                //List<ChessView> goldLeafPositions = chessboardGrid.SelectGoldLeafPositions(showGoldLeafCount);
                chessboardGrid.ShowGoldLeafFromChessboard(chessboardGrid, showGoldLeafCount);
            }
        }
        else if (CurrStageData.GoldLeafCount > 0)
        {
            Debug.Log(string.Format("{0} 关，金箔生成数量 {1}", CurrStageData.StageId, CurrStageData.GoldLeafCount));
        }
    }

    /// <summary>
    /// 存档里的金箔标记与「本关是否有金箔资格」不一致时，清掉残留。
    /// 只影响不该有金箔的关卡；合法关卡（尾数命中且非 Emoji、首开关卡之后）读档时保持原样，续局金箔体验不变。
    /// </summary>
    private void ClearResidualGoldLeafIfStageMismatch()
    {
        if (CurrStageData == null || !CurrStageData.HasGoldLeafResidue()) return;

        var theme = ThemeManager.Instance;
        if (theme == null) return;                 // 还没初始化就不动数据，避免误清
        // 用存档里的实际关卡号判定（不能用进度值：进度 53 打 52 关时旧逻辑会误判成尾数 3）
        if (theme.IsGoldLeafStageEligible(CurrStageData.StageId)) return; // 本关规则允许金箔 → 正常续局，保留

        int cleared = CurrStageData.ClearResidualGoldLeaf();
        Debug.LogWarning($"[Theme][金箔] 关卡={CurrStageData.StageId} 存档里有金箔残留（{cleared} 个标记 / GoldLeafCount 已归零），" +
                         $"但按当前规则本关不出金箔 → 已清理。若这是合法关卡请检查尾数配置 levelGeNums=[{string.Join(",", theme.levelGeNums)}] golfFirstLevel={theme.golfFirstLevel}");
    }

    /// <summary>
    /// 处理游戏内操作回调
    /// </summary>
    /// <param name="game">点击的物体</param>
    /// <param name="source">操作名称</param>
    public void HandleGamePlayCall(GameObject game, string source)
    {
        NotifyPlayerInteraction(); // 🌟 触发唤醒计时
        // 只隐藏「道具说明」角标，不能按末位子节点取——末位是「免费」角标（Free），
        // 否则玩家第一次操作就会把第 2 关的「免费」标识一起关掉且不再恢复
        Transform hitsTip = GetHitsTipNode();
        if (hitsTip != null) hitsTip.gameObject.SetActive(false);
        if (SystemManager.Instance.PanelIsShowing(PanelType.ChessLearningGuide))
        {
            // 如果当前正在展示的是“撤回错字 (教程3)”引导，绝对不允许后台迟到的 SetChess 事件进来捣乱！
            if (source == "SetChess" && ChessGuideSystem.Instance.currentTutorial == 3)
            {
                Debug.LogWarning("拦截时序冲突：错误引导展示中，丢弃迟到的 SetChess 事件");
                return;
            }
        }

        ChessGuideSystem.Instance.activeToolObject = game;
        ChessGuideSystem.Instance.toolSourceName = source;
        if (source == "SetChess")
        {
            if (!SystemManager.Instance.PanelIsShowing(PanelType.ChessLearningGuide))
                return;
            ChessGuideSystem.Instance.OnClickCallback();
        }
        else if (source == "ChessError" && GameDataManager.Instance.UserData.ChessTutorialProgress[3] == false)
        {
            // if (game == null) return;
            // ChessView targetChess = game.GetComponent<ChessView>();
            // if (targetChess == null || targetChess.CurrState == TileState.Success || targetChess.IsOK)
            // {
            //     Debug.LogWarning("🚨 [绝对防御] 拦截死锁：目标字块已处于 Success 状态，放弃弹出撤回引导。");
            //     return; 
            // }

            ChessGuideSystem.Instance.ChesspieceList = new List<ChessView> { game.GetComponent<ChessView>() };
            if (SystemManager.Instance.PanelIsShowing(PanelType.ChessLearningGuide))
                ChessGuideSystem.Instance.OnClickCallback();
            else
            {
                ChessGuideSystem.Instance.currentTutorial = 3;
                ChessGuideSystem.Instance.DisplayGuide();
            }
        }
        else if (source == "ClickChess")
        {
            // Debug.LogWarning("点击了棋子：" + source);
            if (!SystemManager.Instance.PanelIsShowing(PanelType.ChessLearningGuide))
                return;

            ChessGuideSystem.Instance.OnClickCallback();
        }
        else if (source == "UseTips")
        {
            ChessGuideSystem.Instance.activeToolObject = game;
            ChessGuideSystem.Instance.OnClickCallback();
        }
        else
        {
            ChessGuideSystem.Instance.CloseGuide();
        }
    }

    // 填字新手检查事件
    private void CheckShowChessTutorialEvent()
    {
#if Unity_ShowLog || UNITY_EDITOR
        if (GameCoreManager.Instance.IsTrueAuto) return;
#endif
        CheckShowChessTutorial();
    }

    private void CheckShowChessTutorial()
    {
        if (CurrStageData.StageId == 1 && !GameDataManager.Instance.UserData.ChessTutorialProgress[1])
        {
            ChessGuideSystem.Instance.ChesspieceList = chessboardGrid.GetCurrentSelectGroup();
            foreach (BowlView bowlView in puzzleTileTable.GridList)
            {
                ChessGuideSystem.Instance.TargetPuzzle.Add(bowlView);
            }

            ChessGuideSystem.Instance.currentTutorial = 1;
            ChessGuideSystem.Instance.toolSourceName = "FirstStage";
            ChessGuideSystem.Instance.activeToolObject = puzzleTileTable.GridList[0].gameObject;
            ChessGuideSystem.Instance.DisplayGuide();
        }
        else if (CurrStageData.StageId == 2 && !GameDataManager.Instance.UserData.ChessTutorialProgress[4])
        {
            ChessGuideSystem.Instance.currentTutorial = 4;
            ChessGuideSystem.Instance.activeToolObject = HitsBtn.gameObject;
            ChessGuideSystem.Instance.toolSourceName = "UseTips";
            ChessGuideSystem.Instance.DisplayGuide();
            SetToolButtonsEnabled(true);
        }
        else if (CurrStageData.StageId == 9 && !GameDataManager.Instance.UserData.ChessTutorialProgress[5])
        {
            ChessGuideSystem.Instance.currentTutorial = 5;
            ChessGuideSystem.Instance.activeToolObject = CompleteBtn.gameObject;
            ChessGuideSystem.Instance.toolSourceName = "UseComplete";
            ChessGuideSystem.Instance.DisplayGuide();
            SetToolButtonsEnabled(true);
        }
        // 冰块新手引导
        bool hasIceInBoard = chessboardGrid.GridList.Values.Any(v => v.chesspiece != null && v.chesspiece.hasIce);
        if (hasIceInBoard && (!GameDataManager.Instance.UserData.ChessTutorialProgress.ContainsKey(6) ||
                                  !GameDataManager.Instance.UserData.ChessTutorialProgress[6]))
        {
                Debug.Log("🌟 [引导注入] 正式弹窗展示冰块新手引导");
                // 寻找棋盘上第一个被冰块冻住的格子，作为小手指向的目标
                var allIceTiles = chessboardGrid.GridList.Values.Where(v => v.chesspiece.hasIce).ToList();
                if (allIceTiles.Count <= 0) return;
                ChessGuideSystem.Instance.ChesspieceList = allIceTiles;
                ChessGuideSystem.Instance.activeToolObject = null;
                ChessGuideSystem.Instance.currentTutorial = 6;
                ChessGuideSystem.Instance.toolSourceName = "IceTutorial";
                ChessGuideSystem.Instance.DisplayGuide();
                return; // 强行拦截一维时间轴，一次只弹一个引导
        }

            // 花朵新手引导
            bool hasFlowerInBoard =
                chessboardGrid.GridList.Values.Any(v => v.chesspiece != null && v.chesspiece.hasFlower);
            if (hasFlowerInBoard && (!GameDataManager.Instance.UserData.ChessTutorialProgress.ContainsKey(7) ||
                                     !GameDataManager.Instance.UserData.ChessTutorialProgress[7]))
            {
                Debug.Log("🌟 [引导注入] 正式弹窗展示花朵新手引导");
                var allFlowerTiles = chessboardGrid.GridList.Values.Where(v => v.chesspiece.hasFlower).ToList();
                if (allFlowerTiles.Count <= 0) return;
                ChessGuideSystem.Instance.ChesspieceList = allFlowerTiles;
                ChessGuideSystem.Instance.activeToolObject = null;
                ChessGuideSystem.Instance.currentTutorial = 7;
                ChessGuideSystem.Instance.toolSourceName = "FlowerTutorial";
                ChessGuideSystem.Instance.DisplayGuide();
                return;
            }

            // 树叶新手引导
            // if (ChessStageController.Instance.CheckLeafMechanic(stageId, out bool isLeafFirst))
            bool isLeafGameplayActive = leafSlider != null && leafSlider.transform.parent.gameObject.activeInHierarchy;
           
            if (isLeafGameplayActive && (!GameDataManager.Instance.UserData.ChessTutorialProgress.ContainsKey(8) ||
                                         !GameDataManager.Instance.UserData.ChessTutorialProgress[8]))
            {
                Debug.Log("🌟 [引导注入] 正式开启树叶新机制两步引导：进入第一步");
                List<ChessView> allRelatedGroups = chessboardGrid.GetCurrentSelectGroup2();
                ChessGuideSystem.Instance.ChesspieceList = allRelatedGroups;
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                foreach (var tile in allRelatedGroups)
                {
                    sb.Append(tile.Answer); // 获取正确答案的字
                }

                ChessGuideSystem.Instance.targetPhrase = sb.ToString();
                // 3. 筛选该词组内所有未填写的格子，并在下方字盘中找出对应的待填字块
                // ChessGuideSystem.Instance.TargetPuzzle.Clear();
                foreach (var tile in allRelatedGroups)
                {
                    if (tile.CurrState is TileState.None or TileState.Check)
                    {
                        BowlView matchingBowl = puzzleTileTable.GridList.FirstOrDefault(b =>
                            b.letter == tile.chesspiece.letter &&
                            b.bowl.status == 0 &&
                            !ChessGuideSystem.Instance.TargetPuzzle.Contains(b));

                        if (matchingBowl != null && !ChessGuideSystem.Instance.TargetPuzzle.Contains(matchingBowl))
                        {
                            ChessGuideSystem.Instance.TargetPuzzle.Add(matchingBowl);
                        }
                    }
                }

                // ChessGuideSystem.Instance.collectionPointObject = leafSlider.transform.parent.gameObject;
                ChessGuideSystem.Instance.activeToolObject = ChessGuideSystem.Instance.TargetPuzzle.Count > 0
                    ? ChessGuideSystem.Instance.TargetPuzzle[0].gameObject
                    : null;
                ChessGuideSystem.Instance.activeToolObject = null;
                ChessGuideSystem.Instance.currentTutorial = 8;
                ChessGuideSystem.Instance.toolSourceName = "LeafTutorialStep1";
                ChessGuideSystem.Instance.DisplayGuide();
                return;
            }
        if (ChessStageController.Instance.IsFirstEnterStage)
        {
            //  触发特殊玩法的新手引导
            // Emoji 关卡气泡提示 (判定是否存在 Emoji 字块)
            bool hasEmoji = CurrStageInfo != null && CurrStageInfo.Puzzles.Any(p => p.isEmoji);
            if (hasEmoji && !GameDataManager.Instance.OverallRank.HasViewedEmojiTip)
            {
                Debug.Log("🌟 [引导注入] 展示 Emoji 关闭提示气泡");
                GameDataManager.Instance.OverallRank.HasViewedEmojiTip = true; // 记录已展示
                ShowEmojiTip();
            }
        }
    }

    // 添加找到的成语
 // 添加找到的成语
    public void AddFoundPuzzle(
        string puzzle, 
        float timeSpent = 0f, 
        bool isFromTool = false,
        bool hadFlower = false,
        bool collectedLeaf = false,
        bool brokeIce = false,
        bool isManualSwitch = false,
        bool isWithdrawSolve = false)
    {
        if (string.IsNullOrEmpty(puzzle) || UsedPuzzles.Contains(puzzle))
            return;

        bool finalIsFromTool = isFromTool || ChessStageController.Instance.IsPhraseAssistedByTool(puzzle);
        float currentWordSeconds = _currentWordActiveSeconds;

        ChessStageController.Instance.AddFoundPuzzle(puzzle, currentWordSeconds);
        RecordPuzzleAnalytics(puzzle, currentWordSeconds);
        ComboErrorCount = 0;
        usetoolCount = 0;

        _isStuckTimerRunning = false;
        _stuckTimer = 0f;
        _noInitialStuckTimer = 0f;
        _operatedStuckTimer = 0f;

        UsedPuzzles.Add(puzzle);
        UpdateLevelData(puzzle);
        puzzleTileTable.ReorganizeManager.CheckReorganizeCondition();

        float progressRatio = ChessStageController.Instance.GetScoreProgressRatio();
        int curScore = ChessStageController.Instance.CurrentTotalScore;
        int maxScore = ChessStageController.Instance.OptimalTotalScore;
        Debug.Log($"当前连击: {ChessStageController.Instance.PuzzleComboCount}, 获得总分: {curScore}, 理论最高分: {maxScore}, 进度比例: {progressRatio * 100}%");
        
        CheckAndTriggerPraise(puzzle, finalIsFromTool, hadFlower, collectedLeaf, brokeIce, isManualSwitch, isWithdrawSolve);
    }

    /// <summary>
    /// 组装完整上下文，压入 0.2s 联合仲裁队列（同时服务于 IQ 激励与普通 Praise 反馈）
    /// </summary>
    public void CheckAndTriggerPraise(
        string completedPuzzle,
        bool isFromTool = false,
        bool hadFlower = false,
        bool collectedLeaf = false,
        bool brokeIce = false,
        bool isManualSwitch = false,
        bool isWithdrawSolve = false)
    {
        PraiseContext context = new PraiseContext
        {
            CompletedPhrase = completedPuzzle,
            IsFirstWord = ChessStageController.Instance.CurrStageData.FoundTargetPuzzles.Count == 1,
            CurrentCombo = ChessStageController.Instance.PuzzleComboCount,
            WordsRemaining = ChessStageController.Instance.CurrStageInfo.PhraseGroups.Count -
                             ChessStageController.Instance.CurrStageData.FoundTargetPuzzles.Count,
            InitialLettersCount = ChessStageController.Instance.GetPhraseInitialCountByWord(completedPuzzle),
            PendingLettersCount = ChessStageController.Instance.GetPhrasePendingCountByWord(completedPuzzle),
            ErrorsOnThisWord = PopCurrentPhraseErrorCount(completedPuzzle),
            TotalErrorsInLevel = wordErrorCount,

            // IQ 专属上下文
            IsFromTool = isFromTool,
            HadUnbloomedFlower = hadFlower,
            CollectedLeafThisMove = collectedLeaf,
            BrokeIceThisMove = brokeIce,
            IsManualCursorSwitch = isManualSwitch,
            IsWithdrawErrorAndSolve = isWithdrawSolve
        };

        ChessStageController.Instance.EnqueuePraiseCheck(context);
    }

    // 有错误调用的
    public void AddWordError(ChessView tile, int tileErrorCount)
    {
        wordErrorCount++;
        ComboErrorCount++;

        // ★ 道具折扣：灯泡折扣要求「答错后 6 秒」，这里重置计时起点
        NotifyWrongAnswerForDiscount();
        // 精准记录特定词组的试错次数
        string targetPhrase = GetCurrentSelectedPhrase(); // 获取玩家正在填的词
        if (chessboardGrid.currentFailingPhrase == targetPhrase)
        {
            // 还是这个词，继续累加
            chessboardGrid.currentPhraseConsecutiveErrors++;
        }
        else
        {
            // 玩家换目标了，或者第一次答错，重置并记录新词
            chessboardGrid.currentFailingPhrase = targetPhrase;
            chessboardGrid.currentPhraseConsecutiveErrors = 1;
        }
        
        if (!_hasTriggeredHintReminderThisLevel)
        {
            if (ComboErrorCount == 3)
            {
                // 刚达到连续3次错误，开始暗中倒计时
                _isStuckTimerRunning = true;
                _stuckTimer = 0f;
            }
            else if (ComboErrorCount > 3 && _isStuckTimerRunning && _stuckTimer >= PropRemindTime)
            {
                // 时间达到了配置表的 X 秒，且玩家再次答错 -> 触发提醒
                _hasTriggeredHintReminderThisLevel = true; // 锁定，本关不再触发
                _isStuckTimerRunning = false;              // 关闭没用的发呆计时器
                StartCoroutine(PlayHintReminderEffectDelay());
            }
            // if (ComboErrorCount == 2)
            // {
            //     // 刚达到连续2次错误，开始暗中倒计时
            //     _isStuckTimerRunning = true;
            //     _stuckTimer = 0f;
            // }
            // else if (ComboErrorCount > 2 && _isStuckTimerRunning && _stuckTimer >= PropRemindTime)
            // {
            //     // 时间达到了配置表的 X 秒，且玩家再次答错 -> 触发提醒
            //     _hasTriggeredHintReminderThisLevel = true; // 锁定，本关不再触发
            //     _isStuckTimerRunning = false;
            //     StartCoroutine(PlayHintReminderEffectDelay());
            // }
        }

        // 核心修改点：记录扣分前后的差值
        int oldScore = ChessStageController.Instance.CurrentTotalScore;

        bool wasPunished = ChessStageController.Instance.OnUpdateRewardPuzzle(false, tileErrorCount);
        if (wasPunished)
        {
            // 获取实际扣除的负数分数 (例如 -5)
            int scoreDiff = ChessStageController.Instance.CurrentTotalScore - oldScore;

            // 触发棋盘上的减分飘字
            if (scoreDiff < 0)
            {
                ShowBoardDeductionFloatingScore(tile.transform, scoreDiff);
            }

            //  既然已经扣过分、飞过粒子了，这波错误就“翻篇”了，计数重置！
            chessboardGrid.TileErrorCounts[tile] = 0;
        }

        if (_comboScreenFX != null)
        {
            _comboScreenFX.SetActive(false);
        }

        if (chessboardGrid != null)
        {
            chessboardGrid.hasPlayedComboSoundThisChain = false;
        }
    }

    private void UpdateLevelData(string puzzle)
    {
        ChessStageController.Instance.PuzzleData.CurPuzzle = puzzle;
        if (!GameDataManager.Instance.UserData.GetWordVocabulary().LevelWords.Contains(puzzle))
        {
            GameDataManager.Instance.UserData.AddStagePuzzle(puzzle);
        }

        int wordIndex = GameDataManager.Instance.UserData.GetWordVocabulary().LevelWords.IndexOf(puzzle);
        ChessStageController.Instance.PuzzleData.IsVocabularyPuzzle = true;
        ChessStageController.Instance.IsEnterVocabulary = true;
        ChessStageController.Instance.IsEnterPuzzle = true;
        ChessStageController.Instance.PuzzleData.PageIndex = wordIndex + 1;
    }

    // 发送数据封装
    private void RecordPuzzleAnalytics(string puzzle, float currentWordSeconds)
    {
        int puzzleId = CurrStageData.FoundTargetPuzzles.Count;
        float energy = GameDataManager.Instance.ChessDynamicHardSave.EnergyValue;

        wordUserSeconds += currentWordSeconds;

        AnalyticMgr.LevelProgress(puzzleId, puzzle, wordUserSeconds,
            ComboErrorCount, ChessStageController.Instance.PuzzleComboCount, usetoolCount, energy);

        wordUserSeconds = 0;
        _currentWordActiveSeconds = 0f; // 🌟 上报完后，直接把秒表清零，准备找下一个字！

        // ★ 每答对一个词就把计时窗口落一次账：结算时长不再只依赖通关那一次封存，
        //   即使中途有未知路径把累计清零，最多只丢"最近一个词"的时长，而不是整局。
        GameDataManager.Instance.UserData.SealStageTime();
    }

    #region 🌟 过关与特效核心流水线重构

    /// <summary>
    /// 游戏结束
    /// </summary>
    /// <param name="isJump">跳关（看广告跳过），不算通关</param>
    /// <param name="fromRestore">
    /// 是否由「重启后恢复出已完成棋盘」触发。此时结算要照常走完（奖励还没落盘，需要补发），
    /// 但不能再上报一次 level_completed —— 上一次通关已经报过，重复上报会让关卡数翻倍、时长叠加。
    /// </param>
    public void GamePlayOver(bool isJump = false, bool fromRestore = false)
    {
        _isTimerRunning = false; // 通关了，立刻停止倒计时！
        // 通关瞬间，立刻强制关闭连击特效！
        if (_comboScreenFX != null)
        {
            _comboScreenFX.SetActive(false);
        }
        SettleStageGoldData("金币词获得");
        EventDispatcher.instance.TriggerChangeTopRaycast(false);
        SetToolButtonsEnabled(false);

        // ★ 通关时长与 level_completed 在「最后一个词连词成功」这一刻定格并上报：
        //   往后再有结算前等待（LevelOutLead）、飞分/横幅动画都不会污染时长；
        //   玩家在结算动画期间杀进程也不会丢掉这条通关事件。
        int timeBonusScore = IsUnlimitedTime ? 0 : Mathf.FloorToInt(_remainingTime / 10f) * 2;
        ChessStageController.Instance.ReportStageCompletedOnLastWord(isJump, timeBonusScore, fromRestore);

        StartCoroutine(HandleStageCompletion(isJump, timeBonusScore));
        if (!isJump) ShowGoldLeafAnim();
        
    }
    
    /// <summary>
    /// 在退出或通关时，读取控制器数据，一次性下发金币奖励！
    /// </summary>
    public void SettleStageGoldData(string reason)
    {
        if (_isGoldSettled) return;
        // 完全信任数据层的记录！
        int totalGoldEarned = ChessStageController.Instance.CurrStageData.CollectedGold;
        
        if (totalGoldEarned > 0)
        {
            // 真实物理发奖，并上报打点
            GameDataManager.Instance.UserData.UpdateGold(totalGoldEarned, false, false, reason);
            Debug.Log($"<color=#FFD700>[金币统一下发]</color> 根据控制器记录，结算本局金币: {totalGoldEarned}，原因: {reason}");
            
            _isGoldSettled = true;
        }
    }

    private void ShowGoldLeafAnim()
    {
        foreach (var chessView in ChessStageController.Instance.GoldLeafChessViews)
        {
            chessView._bg.sprite = AdvancedBundleLoader.SharedInstance.GetSpriteFromAtlas("goldLeaf");
            chessView.FlyToThemeBtn(MyThemeBtn.gameObject, this.transform, null);
        }

        chessboardGrid.ClearAllGoldLeafOnBowls();
    }

    /// <summary>
    /// 处理关卡完成
    /// </summary>
    private IEnumerator HandleStageCompletion(bool isJump, int timeBonusScore)
    {
        wordUserSeconds = 0;
        // ★ 倒计时兑换禅意分：每 10 秒 = 2 分。分值由 GamePlayOver 统一算好传入
        //   （level_completed 已在通关瞬间上报，两处必须用同一个数，避免口径漂移）。
        // ★ 复活后本局处于「不限时」状态：ReviveGame 里 +60s 只是给存档/防逃逸用的兜底秒数，
        //   并不代表玩家真的还剩这么多时间。所以这种情况不换算禅意分，也不播飞分表现
        //   （timeBonusScore = 0 → 下面 PlayTimeBonusToZenScoreFlow 整段跳过）。
        if (IsUnlimitedTime)
        {
            Debug.Log("[结算] 复活后的不限时关卡：不发放倒计时兑换的禅意分，也不播放飞分效果");
        }
        ChessStageController.Instance.TimeBonusScore = timeBonusScore;
        ChessStageController.Instance.FinalizeStageData(isJump);
        yield return null;
        if (!isJump)
        {
            // 👇 🌟 新增：如果是树叶关卡，先播放奖励结算飞行动画，等飞完再继续
            if (CurrStageData.CollectedLeaves > 0)
            {
                yield return StartCoroutine(PlayLeafRewardsFlyOutFlow());
            }
            
            // 👇 新增：2. 结算剩余时间兑换禅意分 (每10秒 = 2分)
            if (timeBonusScore > 0 && CurrStageInfo.StageNumber > 1) 
            {
                yield return StartCoroutine(PlayTimeBonusToZenScoreFlow(timeBonusScore));
            }

            // 👇 新增：3. 倒计时兑换来的禅意分要计入蝉蛹门槛（M2 = GetPupa2 = 150）后再刷新圆环
            //    FinalizeStageData 已把 TimeBonusScore 并入 CurrentTotalScore，和 CompleteStageRoutine
            //    发蝉蛹时读的是同一个数；这里补的是「视觉」：局内分数没到门槛、靠时间奖励补齐时，
            //    从禅意分位置发一颗蝉蛹进度粒子飞入圆环。
            RefreshPupaProgressByTimeBonus();
            // ★ 结算横幅出现前，先等飞向蝉蛹的进度粒子落地并同步圆环，
            //   避免「横幅已经出来了，蝉蛹进度还没满」。
            yield return StartCoroutine(WaitForPupaFlyFinishedBeforeBanner());
            bool isBannerFinished = false;
            // 4选1动态加载横幅预制体；驻留与收场节奏见 ChessPlayArea.Effects.cs 的 ZenBanner* 常量
            StartCoroutine(PlayZenToCenterBannerFlow(() => isBannerFinished = true));
            // 耐心等待横幅播完或玩家点击关闭
            yield return new WaitUntil(() => isBannerFinished);
        }
        else
        {
            // 🌟【时序安全修复】：如果确认为跳关，无缝闪过横幅展示期，不进行任何动态预制体实例化
            yield return null;
        }
        
        ChessStageController.Instance.CompleteStage(CurrStageInfo.StageNumber, wordErrorCount, isJump);
    }

    #endregion

    /// <summary>
    /// 供【暂停弹窗的确认退出】或【失败弹窗的放弃复活】调用
    /// 玩家彻底不玩了，正式扣除体力并退回主界面！
    /// </summary>
    public void QuitGameAndDeductEnergy()
    {
        _isTimerRunning = false;

        SettleStageGoldData("金币词获得");
        // 🌟 核心：在此刻正式扣除体力！
        //    无限体力期间 ConsumeEnergy 内部会直接跳过扣除（返回 true 不扣），这里只负责把日志说清楚。
        bool unlimitedEnergy = GameDataManager.Instance.UserData.HasUnlimitedEnergy();
        GameDataManager.Instance.UserData.ConsumeEnergy(CurrStageInfo.StageNumber, 1, "退出关卡消耗");
        Debug.Log(unlimitedEnergy
            ? "无限体力期间退出关卡，不扣除体力！"
            : "玩家彻底退出关卡，扣除 1 点体力！");
        ChessStageController.Instance.ClearCurrentLevelSave();

        // TODO: 关掉游戏界面，回到主大厅
        SystemManager.Instance.HidePanel(PanelType.ChessPlayArea);
        SystemManager.Instance.ShowPanel(PanelType.PrimaryInterface);
    }

    /// <summary>
    /// 获取当前词组的专属连续错误次数，并在获取后清零
    /// </summary>
    public int PopCurrentPhraseErrorCount(string correctPhrase)
    {
        // 如果玩家刚刚填对的词，正是他之前一直死磕答错的词
        if (chessboardGrid.currentFailingPhrase == correctPhrase)
        {
            int errCount = chessboardGrid.currentPhraseConsecutiveErrors;
        
            // 答对了，记忆清零，避免干扰下一个词
            chessboardGrid.currentFailingPhrase = "";
            chessboardGrid.currentPhraseConsecutiveErrors = 0;
        
            return errCount;
        }
    
        return 0; // 一次性答对，或者之前错的是别的词
    }
    
    /// <summary>
    /// 填词成功鼓励横幅
    /// 在 ChessPlayArea.cs 里的某个合适位置 (比如 AddFoundPuzzle 尾部)
    /// </summary>
    public void CheckAndTriggerPraise(string completedPuzzle)
    {
        // 1. 组装上下文数据 (你需要从当前棋盘或控制器中获取这些真实数据)
        PraiseContext context = new PraiseContext
        {
            IsFirstWord = ChessStageController.Instance.CurrStageData.FoundTargetPuzzles.Count == 1,
            CurrentCombo = ChessStageController.Instance.PuzzleComboCount,
            WordsRemaining = ChessStageController.Instance.CurrStageInfo.PhraseGroups.Count -
                             ChessStageController.Instance.CurrStageData.FoundTargetPuzzles.Count,
            
            // InitialLettersCount = chessboardGrid.GetCurrentPhraseInitialCount(),
            InitialLettersCount = ChessStageController.Instance.GetPhraseInitialCountByWord(completedPuzzle),
            
            ErrorsOnThisWord = PopCurrentPhraseErrorCount(completedPuzzle),
            TotalErrorsInLevel = wordErrorCount
        };
        ChessStageController.Instance.EnqueuePraiseCheck(context);
        // // 2. 请求仲裁
        // PraiseConfig winner = ChessStageController.Instance.EvaluatePraiseFeedback(context);
        //
        // // 3. 播放表现
        // if (winner != null)
        // {
        //     Debug.Log($"[正反馈触发] 抽中反馈ID: {winner.FeedbackID}, 准备播放样式: {winner.BannerStyle}");

            // 随机抽取一句文案
            // string finalPhraseKey = "";
            // if (winner.TextLoop != null && winner.TextLoop.Length > 0)
            // {
            //     finalPhraseKey = winner.TextLoop[UnityEngine.Random.Range(0, winner.TextLoop.Length)];
            // }
            // ShowPraiseUI(winner);
            // 呼叫 UI 播放横幅和文字 (这里对接你具体的 UI 特效逻辑)
            // PlayPraiseUI(winner.BannerStyle, finalPhraseKey, targetTile.transform.position);
        // }
    }

    #region 待填字网格排布（进场与整理道具共用）

    /// <summary>待填字网格排布方案</summary>
    private struct BowlGridLayoutPlan
    {
        public bool isWideScreen;   // 是否宽屏设备（R<1.65）
        public int layoutCols;      // 每行列数
        public float cellWidth;     // 格子宽度
        public float contentWidth;  // 宽屏统一内容列宽（非宽屏为 0）
    }

    /// <summary>
    /// 标准（非宽屏）待填字每行列数判定：n≤18 → 6 列；18&lt;n≤28 → 7 列；n&gt;28（29~32）→ 8 列。
    /// </summary>
    private static int GetStandardBowlCols(int count)
    {
        if (count <= 18) return 6;
        if (count <= 28) return 7;
        return 8;
    }

    /// <summary>
    /// 计算待填字网格排布方案。新关卡进场 / 整理道具后都走这里，保证判定一致：
    /// 标准：n≤18 → 6 列；18&lt;n≤28 → 7 列；29≤n≤32 → 8 列（见 GetStandardBowlCols）。
    /// 宽屏（R&lt;1.65）：n≤24 → 8 列（格子取标准 6 列尺寸）；24&lt;n≤27 → 9 列（标准 7 列尺寸）；n&gt;27 → 10 列（标准 8 列尺寸），
    /// 并按新列数算统一内容列宽（上限为根画布宽-24，不足时等比收缩格子）。
    /// </summary>
    /// <param name="puzzleCount">待填字数量（整理道具时为整理时的剩余待填格子数 n'）</param>
    /// <param name="availableWidthWhenNotWide">非宽屏时的面板可用宽度（宽屏内部不用该值）</param>
    private BowlGridLayoutPlan ComputeBowlGridLayoutPlan(int puzzleCount, float availableWidthWhenNotWide)
    {
        const float WideContentSideMargin = 12f; // 宽屏内容列左右各留的安全边距
        GridLayoutGroup bowlGrid = puzzleTileTable.GetComponent<GridLayoutGroup>();
        float spacingX = bowlGrid.spacing.x;
        float paddingLeft = bowlGrid.padding.left;
        float paddingRight = bowlGrid.padding.right;

        BowlGridLayoutPlan plan = new BowlGridLayoutPlan();
        int count = Mathf.Max(0, puzzleCount);

        if (!UIUtilities.IsWideScreenDevice)
        {
            plan.isWideScreen = false;
            plan.layoutCols = GetStandardBowlCols(count);
            float totalCellWidth = availableWidthWhenNotWide - paddingLeft - paddingRight - (plan.layoutCols - 1) * spacingX;
            plan.cellWidth = Mathf.Min(totalCellWidth / plan.layoutCols, 200f);
            plan.contentWidth = 0f;
            return plan;
        }

        plan.isWideScreen = true;
        int referenceCols;
        if (count <= 24)
        {
            plan.layoutCols = 8;
            referenceCols = 6; // 使用标准每行 6 格的格子尺寸
        }
        else if (count <= 27)
        {
            plan.layoutCols = 9;
            referenceCols = 7; // 使用标准每行 7 格的格子尺寸
        }
        else
        {
            plan.layoutCols = 10;
            referenceCols = 8; // 使用标准每行 8 格的格子尺寸
        }
        // 标准 1318 面板下、按参照列数算出的标准格子宽
        float standardBowlWidth = UIUtilities.REFERENCE_WIDTH + 2f;
        float refCellWidth = (standardBowlWidth - paddingLeft - paddingRight - (referenceCols - 1) * spacingX) / referenceCols;
        refCellWidth = Mathf.Min(refCellWidth, 200f);
        // 按新列数铺标准尺寸所需的面板宽
        float neededWidth = paddingLeft + paddingRight + plan.layoutCols * refCellWidth + (plan.layoutCols - 1) * spacingX;
        float maxWidth = standardBowlWidth;
        Canvas rootCanvas = chessboardGrid.GetComponentInParent<Canvas>();
        if (rootCanvas != null)
        {
            RectTransform canvasRect = rootCanvas.rootCanvas.transform as RectTransform;
            if (canvasRect != null && canvasRect.rect.width > 1f)
                maxWidth = Mathf.Max(standardBowlWidth, canvasRect.rect.width - WideContentSideMargin * 2f);
        }
        plan.contentWidth = Mathf.Min(neededWidth, maxWidth);
        // 画布宽不足时按可用宽度等比收缩格子，保证不溢出屏幕
        plan.cellWidth = (plan.contentWidth - paddingLeft - paddingRight - (plan.layoutCols - 1) * spacingX) / plan.layoutCols;
        return plan;
    }

    /// <summary>
    /// 整理道具使用后，按整理时的待填格子数 n' 重新判定并应用待填字排布，
    /// 与新关卡进场的判定规则完全一致：
    /// 标准：n'≤18 → 6 列；18&lt;n'≤28 → 7 列；29≤n'≤32 → 8 列；
    /// 宽屏（R<1.65）：n'≤24 → 8 列（标准 6 列格子尺寸）；24&lt;n'≤27 → 9 列（标准 7 列尺寸）；n'&gt;27 → 10 列（标准 8 列尺寸）。
    /// 面板宽度不在这里改动（棋盘/按钮行/待填字进场时已统一），格子按当前面板宽与标准尺寸取小值铺满。
    /// </summary>
    /// <param name="remainingCount">整理后的待填格子数 n'（即剩余未消除字块数量）</param>
    public void RelayoutBowlGridByCount(int remainingCount)
    {
        float StandardBowlWidth = UIUtilities.REFERENCE_WIDTH + 2f; // 标准 1318 面板宽
        GridLayoutGroup grid = puzzleTileTable.GetComponent<GridLayoutGroup>();
        RectTransform gridRect = grid.GetComponent<RectTransform>();
        UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(gridRect.parent.GetComponent<RectTransform>());
        float availableWidth = gridRect.rect.width;
        float spacingX = grid.spacing.x;
        float paddingLeft = grid.padding.left;
        float paddingRight = grid.padding.right;
        int count = Mathf.Max(0, remainingCount);

        int layoutCols;
        float standardCap;
        if (UIUtilities.IsWideScreenDevice)
        {
            int referenceCols;
            if (count <= 24)
            {
                layoutCols = 8;
                referenceCols = 6;
            }
            else if (count <= 27)
            {
                layoutCols = 9;
                referenceCols = 7;
            }
            else
            {
                layoutCols = 10;
                referenceCols = 8;
            }
            // 参照标准 1318 面板与参照列数算出的标准格子宽（上限 200）
            standardCap = Mathf.Min((StandardBowlWidth - paddingLeft - paddingRight - (referenceCols - 1) * spacingX) / referenceCols, 200f);
        }
        else
        {
            layoutCols = GetStandardBowlCols(count);
            standardCap = 200f;
        }
        // 按当前面板宽铺满；若面板宽放不下标准格子尺寸则等比微缩（宽屏边界面板略窄时最多缩 ~2%）
        float fitWidth = (availableWidth - paddingLeft - paddingRight - (layoutCols - 1) * spacingX) / layoutCols;
        float cellWidth = Mathf.Min(fitWidth, standardCap);

        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = layoutCols;
        grid.cellSize = new Vector2(cellWidth, cellWidth - 2f);
        grid.transform.localScale = Vector3.one;

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(gridRect);

        // 格子尺寸变化后刷新字块字号与角标字号
        bool isLargeTextOn = GameDataManager.Instance.UserData.IsLargeTextOn;
        foreach (BowlView view in puzzleTileTable.GridList)
        {
            if (view == null) continue;
            view.ApplyFontSize(isLargeTextOn);
            view.UpdateBadge();
        }
        Debug.Log($"[整理道具] 按剩余待填字数 n'={count} 重排待填字：每行 {layoutCols} 格，格子宽 {cellWidth:F1}，面板宽 {availableWidth:F1}");
    }

    #endregion
}