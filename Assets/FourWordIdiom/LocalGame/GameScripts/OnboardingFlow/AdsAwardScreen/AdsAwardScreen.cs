using System;
using System.Collections;
using System.Collections.Generic;
using Middleware;
using UnityEngine;
using UnityEngine.UI;

public class AdsAwardScreen : UIWindow, IBackGestureClosePanel
{
    [Header("UI Elements")]
    [SerializeField] private Image bImage;
    [SerializeField] private GameObject backUI;
    [SerializeField] private GameObject windowsUI;
    
    [SerializeField] private Button agreeButton;
    [SerializeField] private Text goldValueText;
    [SerializeField] private Text tipText;
    [SerializeField] private Button closeButton;
    
    [SerializeField] private Text _wgoldValueText;

    private int _goldAmount;
    private string _tipContent;
    private Action _onClaimed;
    private bool _hasContent;
    private bool _firstAds;
    private bool _closing;

    /// <summary>金币从弹窗里飞出后，延迟多久再关闭弹窗（秒）</summary>
    private const float CloseDelayAfterFlyStart = 0.3f;

    private void Start()
    {
        // 关闭按钮和下方按钮走同一个回调：都会获得金币并关闭弹窗
        agreeButton.AddClickAction(OnCloseClicked);
        closeButton.AddVibraClickAction(OnCloseClicked);
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        _closing = false;   // 面板复用：每次打开复位关闭标记
        ApplyContent();
    }

    /// <summary>
    /// 由 AdRuleManager 调用，注入本次弹窗内容
    /// </summary>
    public void SetContent(bool firstAds,int gold, string tip, Action onClaimed)
    {
        _firstAds = firstAds;
        _goldAmount = gold;
        _tipContent = tip;
        _onClaimed = onClaimed;
        _hasContent = true;
        ApplyContent();
    }

    private void ApplyContent()
    {
        
        if (!SystemManager.Instance.PanelIsShowing(PanelType.HeaderSection))
        {
            SystemManager.Instance.ShowPanel(PanelType.HeaderSection);
        }
        
        EventDispatcher.instance.TriggerUpdateLayerCoin(true,true,false,true);
        
        if (!_hasContent) return;
        if (goldValueText != null) goldValueText.text = _goldAmount.ToString();
        if (_wgoldValueText != null) _wgoldValueText.text = _goldAmount.ToString();
        if (tipText != null) tipText.text = _tipContent;
        
        bImage.gameObject.SetActive(_firstAds);
        backUI.gameObject.SetActive(_firstAds);
        
        windowsUI.gameObject.SetActive(!_firstAds);

        if (!_firstAds)
        {
            StartCoroutine(AutoHide());
        }
        
        StartCoroutine(ShowGoldTable());
    }

    IEnumerator ShowGoldTable()
    {
        yield return new WaitForSeconds(0.01f);
        
        
        _onClaimed?.Invoke();
    }

    IEnumerator AutoHide()
    {
        yield return new WaitForSeconds(1.8f);
        OnCloseClicked();
    }

    /// <summary>
    /// 侧滑 = 「领取/关闭」按钮（两者本来就共用 OnCloseClicked）。
    ///
    /// 直接 HidePanel 会跳过金币飞入与 HeaderSection 的隐藏，留下一个常驻的顶栏，
    /// 并且下一次金币弹窗会叠在它上面，所以统一走按钮逻辑。
    /// </summary>
    public void CloseFromBackGesture()
    {
        OnCloseClicked();
    }

    /// <summary>
    /// 关闭和下方按钮共用：奖励已在弹窗打开时入账（ShowGoldTable 里回调 _onClaimed），
    /// 这里负责「在弹窗还没关闭的时候」播放金币飞入，再延迟关窗。
    /// </summary>
    private void OnCloseClicked()
    {
        if (_closing) return;   // 侧滑与 AutoHide 协程可能同时到，防重复飞入/重复关面板
        _closing = true;

        //var cb = _onClaimed;
        _onClaimed = null;  // 防止重复触发
        //cb?.Invoke();

        // ★ 金币要先从尚未关闭的弹窗里飞出，再关闭弹窗（原来先 Close() 再飞，弹窗关了才看到金币）。
        //   起飞点取当前展示形态里可见的金币数字/窗口：首次大弹窗用 bvalue（windowsUI 此时未激活），
        //   小弹窗沿用 windowsUI。
        Transform flyStart = windowsUI != null && windowsUI.activeInHierarchy
            ? windowsUI.transform
            : (goldValueText != null ? goldValueText.transform : transform);

        if (CustomFlyInManager.Instance != null)
        {
            CustomFlyInManager.Instance.FlyInGold(flyStart, () =>
            {
                EventDispatcher.instance.TriggerChangeGoldUI(0,true);

                // ★ 拼字玩法内顶栏默认是隐藏的（进关时 HidePanel 掉了），而本界面 ApplyContent 为了
                //   显示金币栏 / 承接金币飞入会强制 ShowPanel(HeaderSection)。关闭本界面时必须把顶栏一并
                //   收回去，否则关卡上方会残留一条 HeaderSection（与 GetItemScreen.OnDisable 同口径）。
                if (SystemManager.Instance != null
                    && SystemManager.Instance.PanelIsShowing(PanelType.ChessPlayArea)
                    && SystemManager.Instance.PanelIsShowing(PanelType.HeaderSection))
                {
                    SystemManager.Instance.HidePanel(PanelType.HeaderSection);
                }
            });
        }

        // 金币起飞后稍作停留（与其它弹窗一致约 0.3s）再关窗，保证「弹窗未关时金币已经飞出」
        StartCoroutine(CoCloseAfterFlyStart());
    }

    /// <summary>金币起飞后延迟关窗（兜底：即使飞入管理器缺失也要关闭弹窗）</summary>
    private IEnumerator CoCloseAfterFlyStart()
    {
        yield return new WaitForSeconds(CloseDelayAfterFlyStart);
        Close();
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        _onClaimed = null;
        _hasContent = false;
    }
}