using System;
using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using Random = UnityEngine.Random;


public class CustomFlyInManager : MonoBehaviour
{
    public static CustomFlyInManager  Instance;
    public Transform AwardRoot;
    [HideInInspector] public GameObject GoldObj;
    [HideInInspector] public GameObject ShopGoldObj;
    [HideInInspector] public GameObject ShopTipObj;
    [HideInInspector] public GameObject ShopAutoObj;
    [HideInInspector] public GameObject ShopButterflyObj;
    [HideInInspector] public GameObject ShopRestartObj;
    [HideInInspector] public GameObject GoldPrefab;
    [HideInInspector] public GameObject finishlevelBtnObj;
    private float BizerValue = 3.0f;

    [Header("奖励飞入曲线（贝塞尔）")]
    [Tooltip("弯曲程度：0=直线，越大越弯。按飞行距离等比计算，不会因屏幕尺寸失真")]
    [SerializeField] private float BezierBendRatio = 0.10f;

    [Header("金币飞行时长（秒）")]
    [Tooltip("棋盘金币飞向金币栏的时长下限/上限。之前是 0.35~0.8，多枚金币同时起飞时显得又急又乱")]
    [SerializeField] private float CoinFlyMinSeconds = 0.55f;
    [SerializeField] private float CoinFlyMaxSeconds = 1.0f;

    [Tooltip("按飞行距离换算时长的除数。越大越慢（参考分辨率下的像素/秒）")]
    [SerializeField] private float CoinFlyDistanceDivisor = 2000f;

    [Header("金币飞入尺寸")]
    [Tooltip("FlyInGold 默认起飞缩放（count>=5 时）")]
    [SerializeField] private float CoinFlyStartScale = 0.85f;
    [Tooltip("FlyInGold 默认落点缩放（飞行结束时收缩到的尺寸）。商店领取传 0.6")]
    [SerializeField] private float CoinFlyEndScale = 0.78f;

    // ======================= 金币音效 =======================
    /// <summary>金币入袋音效名（ui_coin_add_eff，0.18s）</summary>
    private const string CoinAddSound = "ui_coin_add_eff";
    /// <summary>金币入袋连播次数</summary>
    private const int CoinAddSoundTimes = 3;
    /// <summary>金币入袋连播间隔，间隔短于音效本身时长，尾音叠出"叮叮叮"的效果</summary>
    private const float CoinAddSoundInterval = 0.08f;
    
    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            //DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void Start()
    {
        GoldPrefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("commonitem", "GameGole");
    }
    
    /// <summary>
    /// 自定义起终点的金币飞行方法 (用于关卡内结算等特殊需求)
    /// </summary>
    /// <param name="start">起飞点</param>
    /// <param name="target">终点</param>
    public void FlyInGoldToTarget(Transform start, Transform target, Action call = null, int count = 5)
    {
        Vector3 scale = start.localScale;
        bool isaudio = true;
        if (count >= 5) scale = new Vector3(0.85f, 0.85f, 0.85f);
        if (count == 1)
        {
            scale = new Vector3(0.65f, 0.65f, 0.65f);
            isaudio = false;
        }
        
        // 开启一个传入了自定义 target 的协程
        StartCoroutine(FlyInValueGoldWithTarget(start, target, count, scale, call, isaudio));
    }

    private IEnumerator FlyInValueGoldWithTarget(Transform start, Transform target, int count, Vector3 scale, Action call, bool isaudio)
    {
        // ★ 金币上移悬浮：整批只播一次"出现"音效，替换掉原来每个金币各播一次的 filyGold
        PlayCoinShowSound();

        for (int i = 0; i < count; i++)
        {
            float s = 0.55f - i * 0.01f;
            yield return new WaitForSeconds(0.085f);

            // 🌟 重点：这里把 target 传给了底层的飞行逻辑，而不是写死的 GoldObj
            // 入袋音效只由第一个金币触发，避免 N 枚金币叠加成一片噪音
            StartCoroutine(FlyInGoldCoroutine(start, target, GoldPrefab, true, null, scale, s, i == 0));
        }
        yield return new WaitForSeconds(0.35f);
        call?.Invoke();
    }
    
    /// <summary>
    /// 通用金币飞入（飞到 GoldObj）。
    /// </summary>
    /// <param name="start">起飞点</param>
    /// <param name="call">全部金币飞完后的回调</param>
    /// <param name="count">金币枚数（&gt;=5 用 0.85 起飞，=1 用 0.65 起飞）</param>
    /// <param name="endScale">落点缩放：飞行结束时收缩到的尺寸；&lt;=0 时用默认值 CoinFlyEndScale</param>
    public void FlyInGold(Transform start,Action call=null,int count=5,float endScale=-1f)
    {
        Vector3 scale = start.localScale;
        bool isaudio=true;
        if(count>=5) scale=new Vector3(CoinFlyStartScale,CoinFlyStartScale,CoinFlyStartScale);
        if (count == 1)
        {
            scale=new Vector3(0.65f,0.65f,0.65f);
            isaudio = false;
        }

        // ★ 落点尺寸：商店「免费领取 / 看视频领取」原来写死收缩到 0.78，比资源栏金币图标（68×64）大不少；
        //   现在改成由调用方指定（商店传 0.6），其它调用方不传则保持原来的 0.78。
        if (endScale <= 0f) endScale = CoinFlyEndScale;

        //BizerValue = Random.Range(1.3f, 4.5f);
        StartCoroutine(FlyInValueGold(start,count,scale,call,isaudio,endScale));
    }

    /// <summary>
    /// 按「落点金币图标的屏幕高度」反算飞入金币应使用的 localScale，让飞入的金币与金币图标视觉等高。
    /// 返回 &lt;= 0 表示算不出来（缺预制体 / 落点不是 UI 对象）。
    /// 说明：商店领取现在改用固定 0.85→0.6，不再依赖此方法，保留给需要精确对齐图标的场景调用。
    /// </summary>
    /// <param name="target">落点图标（一般是金币栏 / 商店资源栏的金币图标）</param>
    public float GetScaleMatchedToCoinIcon(Transform target)
    {
        if (target == null || GoldPrefab == null) return -1f;

        RectTransform coinRt = GoldPrefab.transform as RectTransform;
        RectTransform targetRt = target as RectTransform;
        if (coinRt == null || targetRt == null) return -1f;

        float coinH = coinRt.rect.height;
        float targetH = targetRt.rect.height;
        if (coinH <= 0.001f || targetH <= 0.001f) return -1f;

        // 金币克隆体挂在 _uiRoot 下：世界高度 = rect.height × localScale × uiRoot 的 lossyScale
        float rootScale = 1f;
        if (SystemManager.Instance != null && SystemManager.Instance._uiRoot != null)
            rootScale = Mathf.Abs(SystemManager.Instance._uiRoot.lossyScale.y);
        if (rootScale <= 0.001f) rootScale = 1f;

        // 落点图标的世界高度已包含 UI 层级缩放（含分辨率适配），直接用世界尺寸对齐
        float targetWorldH = targetH * Mathf.Abs(targetRt.lossyScale.y);
        float scale = targetWorldH / (coinH * rootScale);

        return Mathf.Clamp(scale, 0.05f, 3f);
    }

    IEnumerator FlyInValueGold(Transform start,int count,Vector3 scale,Action call,bool isaudio,float endScale)
    {
        // ★ 金币上移悬浮：整批只播一次"出现"音效
        PlayCoinShowSound();

        for (int i = 0; i < count; i++)
        {
            float s = 0.55f - i * 0.01f;
            yield return new WaitForSeconds(0.085f);
            // 入袋音效只由第一个金币触发
            StartCoroutine(FlyInGoldCoroutine(start,GoldObj.transform,GoldPrefab,true,null,scale,s, i == 0, endScale));
        }
        yield return new WaitForSeconds(0.35f);
        call?.Invoke();
    }

    /// <summary>金币浮起/出现音效（统一入口，便于后续替换）</summary>
    private void PlayCoinShowSound()
    {
        AudioManager.Instance.PlaySoundEffect("ui_coin_show_eff");
    }

    /// <summary>金币入袋音效：与金币栏接触时连播 3 次（统一入口，便于后续替换）</summary>
    private void PlayCoinAddSound()
    {
        AudioManager.Instance.PlaySoundEffectRepeat(CoinAddSound, CoinAddSoundTimes, CoinAddSoundInterval);
    }

    public void FlyIn(Transform start,Transform target,GameObject effect,Action call,float duration=0f)
    {
        StartCoroutine(FlyInCoroutine(start,target,effect,call,duration));
    }
    
    public void FlyAwardInRight(Vector3 start,GameObject effect,Action call)
    {
        GameObject effecttemp=Instantiate(effect,start,Quaternion.identity,SystemManager.Instance._uiRoot);
        effecttemp.GetComponentInChildren<Text>().transform.gameObject.SetActive(false);
        effecttemp.transform.localScale = new Vector3(0.6f,0.6f,0.6f);
        //Vector3 endPos = new Vector3(finishlevelBtnObj.transform.position.x+1,finishlevelBtnObj.transform.position.y,finishlevelBtnObj.transform.position.z);
        StartCoroutine(FlyAwardVectorToEndLevelBtn(start, finishlevelBtnObj, effecttemp, Vector3.right, () =>
        {
            Destroy(effecttemp.gameObject);
            call?.Invoke();
        }));
    }
    
    public void FlyAwardInLeft(Vector3 start,GameObject effect,Action call)
    {
        GameObject effecttemp=Instantiate(effect,start,Quaternion.identity,SystemManager.Instance._uiRoot);
        effecttemp.GetComponentInChildren<Text>().transform.gameObject.SetActive(false);
        effecttemp.transform.localScale = new Vector3(0.6f,0.6f,0.6f);
        //Vector3 endPos = new Vector3(finishlevelBtnObj.transform.position.x-1,finishlevelBtnObj.transform.position.y,finishlevelBtnObj.transform.position.z);
        StartCoroutine(FlyAwardVectorToEndLevelBtn(start, finishlevelBtnObj, effecttemp, Vector3.left, () =>
        {
            Destroy(effecttemp.gameObject);
            call?.Invoke();
        }));
    }
    
    public void FlyAwardIn(Vector3 start,GameObject endGameObject,GameObject effect,Action call)
    {        GameObject effecttemp = Instantiate(effect, AwardRoot);

        RectTransform rect = effecttemp.GetComponent<RectTransform>();

        // 1. 固定锚点和轴心，让 anchoredPosition = (0,0) 表示居中
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);

        // 2. 坐标转换：将世界坐标 start 转为相对于 parent 的 UI 坐标
        Vector2 screenPoint = Camera.main.WorldToScreenPoint(start);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            SystemManager.Instance._uiRoot as RectTransform, 
            screenPoint, 
            Camera.main, 
            out Vector2 localPos
        );

        // 3. ✅ 用 anchoredPosition 设置正确位置（不再使用 transform.position）
        rect.anchoredPosition = localPos;

        // 4. 缩放
        effecttemp.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
        call?.Invoke();
        StartCoroutine(FlyAwardVectorToEnd(start, endGameObject, effecttemp, Vector3.left, () =>
        {
             Destroy(effecttemp.gameObject);
            
        },0.55f));
    }
    
    // ======================= 奖励飞入落点注册表（非商店场景） =======================
    //
    // 背景：AwardScreen 的飞入落点原先写死取商店顶部的资源图标（ShopGoldObj / ShopTipObj…），
    //   而商店图标只在 ShopScreen 打开时才有意义。分享奖励等「非商店场景」弹的 AwardScreen
    //   没有商店资源栏可落，飞入就整个不播（表现为点领取后奖励凭空到账）。
    // 方案：谁在屏幕上显示某个资源的数量，谁就注册自己的图标；
    //   AwardScreen 先问注册表，问不到再回退商店图标 / 顶栏金币。
    //   注册时机放在面板 OnEnable、反注册放 OnDisable，保证只命中当前真正在显示的那个。

    private readonly Dictionary<LimitRewordType, Transform> _awardTargets = new Dictionary<LimitRewordType, Transform>();

    /// <summary>
    /// 注册某类奖励的飞入落点（一般是屏幕上显示该资源数量的那个图标）。
    /// 同一类型后注册的会覆盖先注册的（后显示的面板优先级更高）。
    /// </summary>
    public void RegisterAwardTarget(LimitRewordType type, Transform target)
    {
        if (target == null) return;
        _awardTargets[type] = target;
    }

    /// <summary>
    /// 反注册飞入落点。<paramref name="target"/> 传了则只在当前登记的仍是同一个对象时才清掉，
    /// 避免 A 面板关掉时把 B 面板刚注册的落点一起误删。
    /// </summary>
    public void UnregisterAwardTarget(LimitRewordType type, Transform target = null)
    {
        if (!_awardTargets.TryGetValue(type, out Transform cur)) return;
        if (target != null && cur != target) return;
        _awardTargets.Remove(type);
    }

    /// <summary>
    /// 解析某类奖励的飞入落点，按优先级取第一个**当前可见**的图标：
    ///   1) 注册表（当前屏幕上真正显示该类资源的面板，后注册的优先）；
    ///   2) 商店顶部资源图标（ShopScreen 打开时才有值）；
    ///   3) 金币 → 顶栏金币图标（HeaderSection）。
    /// 返回 null 表示屏幕上没有可落的图标，调用方应跳过飞入。
    /// </summary>
    public Transform ResolveAwardTarget(LimitRewordType type)
    {
        if (_awardTargets.TryGetValue(type, out Transform registered) && IsUsableTarget(registered))
            return registered;

        GameObject shopTarget = null;
        switch (type)
        {
            case LimitRewordType.Coins:         shopTarget = ShopGoldObj != null ? ShopGoldObj : GoldObj; break;
            case LimitRewordType.Butterfly:     shopTarget = ShopButterflyObj; break;
            case LimitRewordType.Tipstool:      shopTarget = ShopTipObj; break;
            case LimitRewordType.AutoComplete:  shopTarget = ShopAutoObj; break;
            case LimitRewordType.ReStartTool:   shopTarget = ShopRestartObj; break;
        }

        return IsUsableTarget(shopTarget != null ? shopTarget.transform : null) ? shopTarget.transform : null;
    }

    /// <summary>落点是否可用：存在且处于显示状态（飞到隐藏对象上等于奖励凭空消失）。</summary>
    private static bool IsUsableTarget(Transform target)
    {
        return target != null && target.gameObject.activeInHierarchy;
    }

    /// <summary>
    /// 把奖励图标从 <paramref name="start"/> 飞向该类资源在屏幕上的落点。
    /// 返回 false 表示当前没有可用落点（调用方跳过即可，不要留半截动画）。
    /// </summary>
    public bool FlyAwardToResource(LimitRewordType type, Vector3 start, GameObject effect, Action call)
    {
        Transform target = ResolveAwardTarget(type);
        if (target == null)
        {
             Debug.Log($"[FlyIn] 奖励={type} 找不到可见落点，跳过飞入");
            return false;
        }

        FlyAwardIn(start, target.gameObject, effect, call);
        return true;
    }

    // ======================= 莲花分飞入（跨面板：竞速失败页 → 主页莲心榜入口） =======================
    //
    // 背景：失败页（CompetitionFail）领完安慰莲花分就直接关面板回主页，玩家看不到任何得分反馈；
    //   而关卡结算页（ChessFinishView）是「分数滚动 → 莲花点亮 → 飞进莲心榜按钮 → 按钮吸收」。
    //   失败页自己不能播：面板正在关闭，动画会被一起隐藏。所以改成两步：
    //     ① 失败页关闭时把「待飞入的莲花分 + 起飞点」登记到本管理器（常驻单例，跨面板存活）；
    //     ② 主页（PrimaryInterface）显示后再取走，在莲心榜入口上补播同一套动效。
    //   起飞点用世界坐标记录（失败页与主页同属 RootCanvas，Overlay 下世界坐标即屏幕像素），
    //   面板隐藏后 transform 位置依然有效。

    private int _pendingZenAmount;
    private Vector3 _pendingZenStart;
    private bool _hasPendingZenStart;

    /// <summary>
    /// 竞速失败 → 主页补播「莲花分飞入莲心榜」的音效（策划口径 BtnUnlock）。
    /// 只作用于这条跨面板补播链路；结算页 ChessFinishView 的莲花飞入仍用 LotusPop。
    /// </summary>
    private const string ZenFlyInSfxName = "BtnUnlock";

    /// <summary>是否有待播的莲花分飞入</summary>
    public bool HasPendingZen => _pendingZenAmount > 0;

    /// <summary>待飞入的莲花分数量</summary>
    public int PendingZenAmount => _pendingZenAmount;

    /// <summary>待飞入莲花的起飞点（世界坐标）；未登记时返回 false</summary>
    public bool TryGetPendingZenStart(out Vector3 start)
    {
        start = _pendingZenStart;
        return _hasPendingZenStart;
    }

    /// <summary>登记一笔待飞入的莲花分（可多次累加），等目标界面显示后再播。</summary>
    public void QueueZenFlyIn(int amount, Vector3 worldStart)
    {
        if (amount <= 0) return;

        _pendingZenAmount += amount;
        _pendingZenStart = worldStart;
        _hasPendingZenStart = true;
        Debug.Log($"[ZenFlyIn] 登记待飞入莲花分 +{amount}（累计 {_pendingZenAmount}），等回到主页再播");
    }

    /// <summary>取走全部待飞入莲花分（取完即清零，避免重复播放）。</summary>
    public int TakePendingZen()
    {
        int amount = _pendingZenAmount;
        _pendingZenAmount = 0;
        return amount;
    }

    /// <summary>丢弃待飞入登记（无可用落点 / 不打算回主页时调用，避免动画延迟到很久以后才冒出来）。</summary>
    public void ClearPendingZen(string reason = null)
    {
        if (_pendingZenAmount <= 0) return;
        Debug.Log($"[ZenFlyIn] 丢弃待飞入莲花分 {_pendingZenAmount}（{reason ?? "未说明"}）");
        _pendingZenAmount = 0;
        _hasPendingZenStart = false;
    }

    /// <summary>
    /// 播「莲花从 <paramref name="start"/> 飞向 <paramref name="target"/>」的动效，
    /// 时长/缩放/音效与关卡结算页（ChessFinishView.PlayZenLotusFlyAnim）保持一致。
    /// <paramref name="onLanded"/> 在落位后回调（用于入口吸收特效 + 分数滚动）。
    /// 返回 false 表示无法播放（缺资源 / 落点不可见），调用方应直接补做入账后的收尾。
    /// </summary>
    public bool PlayZenFlyToTarget(int amount, Vector3 start, Transform target, Action onLanded = null)
    {
        if (amount <= 0) { onLanded?.Invoke(); return false; }
        if (target == null || !target.gameObject.activeInHierarchy)
        {
            Debug.LogWarning("[ZenFlyIn] 落点不可见，跳过莲花飞入");
            onLanded?.Invoke();
            return false;
        }

        GameObject prefab = AdvancedBundleLoader.SharedInstance.LoadGameObject("commonitem", "lotus_icon");
        if (prefab == null)
        {
            Debug.LogWarning("[ZenFlyIn] commonitem/lotus_icon 加载失败，跳过莲花飞入");
            onLanded?.Invoke();
            return false;
        }

        // 挂到 _uiRoot 下（与奖励飞入一致），保证盖在主页面板之上
        Transform root = SystemManager.Instance != null && SystemManager.Instance._uiRoot != null
            ? SystemManager.Instance._uiRoot
            : null;
        GameObject lotus = root != null ? Instantiate(prefab, root) : Instantiate(prefab);
        lotus.name = "ZenLotusFly";

        RectTransform rect = lotus.GetComponent<RectTransform>();
        if (rect == null) rect = lotus.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);

        // 飞行期间不要吃掉点击
        Canvas canvas = lotus.GetComponent<Canvas>();
        if (canvas == null) canvas = lotus.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingLayerName = "PopPanel";
        canvas.sortingOrder = 100;
        GraphicRaycaster raycaster = lotus.GetComponent<GraphicRaycaster>();
        if (raycaster == null) raycaster = lotus.AddComponent<GraphicRaycaster>();
        raycaster.enabled = false;
        CanvasGroup group = lotus.GetComponent<CanvasGroup>();
        if (group == null) group = lotus.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.alpha = 1f;

        Text text = lotus.GetComponentInChildren<Text>(true);
        if (text != null)
        {
            text.gameObject.SetActive(true);
            text.text = "+" + amount;
        }

        lotus.transform.position = start;
        lotus.transform.localScale = Vector3.zero;
        lotus.SetActive(true);

        Vector3 end = target.position;
        Vector3 mid = (start + end) * 0.5f;
        // 弧线：中点朝上抬一点，与结算页的「绕开中心、从上方掠过」观感一致
        mid += Vector3.up * (Vector3.Distance(start, end) * 0.18f);

        Vector3[] path = { start, mid, end };

        Sequence seq = DOTween.Sequence();
        seq.SetLink(lotus);
        seq.Append(lotus.transform.DOScale(1.15f, FinishFlowTiming.LotusPopScale).SetEase(Ease.OutBack));
        // 悬停展示「+N」：结算页只有 0.06s（后面还有分数滚动铺垫），这里前面没有别的信息，
        // 稍微多留一点让玩家看清加了多少
        seq.AppendInterval(FinishFlowTiming.LotusFlyHold + 0.18f);
        seq.Append(lotus.transform.DOPath(path, FinishFlowTiming.LotusFlyDuration, PathType.CatmullRom).SetEase(Ease.InCubic));
        // ★ 竞速失败 → 主页补播这一套，音效按策划要求改为 BtnUnlock，且**落到按钮那一刻才响**
        //   （原来挂在起飞瞬间，音效本身很短，飞的过程里就播完了）。
        //   结算页 ChessFinishView 自己的莲花飞入仍用 LotusPop，不受影响。
        seq.AppendCallback(() => AudioManager.Instance.PlaySoundEffect(ZenFlyInSfxName, 0, 1));
        seq.OnComplete(() =>
        {
            if (lotus != null) Destroy(lotus);
            onLanded?.Invoke();
        });
        seq.Play();
        return true;
    }

    private IEnumerator FlyAwardVectorToEnd(Vector3 start, GameObject endGameObject, GameObject gold, Vector3 left, Action call, float duration = 0.8f)
    {
        Vector3 endPos = endGameObject.transform.position;

        // ---- 1. 准备透明度控制组件（适用于 UI） ----
        CanvasGroup cg = gold.GetComponent<CanvasGroup>();
        if (cg == null) cg = gold.AddComponent<CanvasGroup>();
        cg.alpha = 0f; // 初始透明

        // ---- 2. 主序列（三次贝塞尔曲线飞入 + 金色星光拖尾，无起手上浮） ----
        Sequence flySeq = DOTween.Sequence();

        // 2.1 主体：三次贝塞尔曲线飞入
        //     ★ 不走 DOTween 的 PathType.CubicBezier（实验性，waypoint 需按 终点/IN/OUT 每 3 个一组、起点自动补），
        //       这里直接按贝塞尔公式逐帧求值，曲线精确、无格式限制。
        //     控制点 = 起终连线 1/3、2/3 处 + 垂直偏移；偏移按飞行距离等比，避免分辨率不同导致过弯或看不出弧度。
        Vector3 p0 = start;
        Vector3 p3 = endPos;
        Vector3 chord = p3 - p0;
        float chordLen = chord.magnitude;

        Vector3 bendOffset = Vector3.zero;
        if (chordLen > 0.001f)
        {
            Vector3 perp = new Vector3(-chord.y, chord.x, 0f) / chordLen; // 屏幕平面内与飞行方向垂直
            if (perp.y < 0f) perp = -perp;                                 // 统一取朝上的一侧
            bendOffset = perp * (chordLen * BezierBendRatio);
        }

        Vector3 p1 = p0 + chord * (1f / 3f) + bendOffset;
        Vector3 p2 = p0 + chord * (2f / 3f) + bendOffset;

        Transform goldTf = gold.transform;
        float bezierT = 0f;
        flySeq.Append(DOTween.To(
                () => bezierT,
                v =>
                {
                    bezierT = v;
                    goldTf.position = EvaluateCubicBezier(p0, p1, p2, p3, v);
                },
                1f, duration)
            .SetEase(Ease.InOutSine));

        // 2.2 起始快速淡入（与飞行并行）
        flySeq.Join(cg.DOFade(1f, 0.12f).SetEase(Ease.OutQuad));

        // 2.3 飞行中轻微缩小（与飞行并行）
        flySeq.Join(gold.transform.DOScale(new Vector3(0.45f, 0.45f, 0.45f), duration));

        // 2.4 到达后淡出（顺序）
        flySeq.Append(cg.DOFade(0f, 0.15f).SetEase(Ease.InQuad));

        // 2.5 到达时目标计数器弹跳反馈（与淡出并行）
        flySeq.Join(endGameObject.transform.DOScale(new Vector3(1.12f, 1.12f, 1.12f), 0.1f)
            .SetEase(Ease.OutBack)
            .OnComplete(() => endGameObject.transform.DOScale(Vector3.one, 0.1f)));

        // ---- 3. 飞行期间并行生成金色星光拖尾 ----
        StartCoroutine(SparkleTrailRoutine(gold.transform, duration + 0.15f));

        yield return flySeq.WaitForCompletion();

        // 执行回调（此处会销毁 gold 等）
        call?.Invoke();
    }

    /// <summary>
    /// 三次贝塞尔曲线求值：B(t) = (1-t)³P0 + 3(1-t)²t·P1 + 3(1-t)t²·P2 + t³P3，t ∈ [0,1]。
    /// </summary>
    private static Vector3 EvaluateCubicBezier(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float u = 1f - t;
        float uu = u * u;
        float tt = t * t;
        return uu * u * p0 + 3f * uu * t * p1 + 3f * u * tt * p2 + tt * t * p3;
    }

    // ======================= ★ 金色星光拖尾（对齐参考视频飞入效果） =======================

    private static Sprite _sparkleSprite;

    /// <summary>生成一枚柔和白色圆点精灵（金色星光着色用），仅创建一次并缓存。</summary>
    private static Sprite GetSparkleSprite()
    {
        if (_sparkleSprite != null) return _sparkleSprite;
        const int size = 32;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float half = (size - 1) / 2f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - half, dy = y - half;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / half;
                float a = Mathf.Clamp01(1f - d);
                a *= a; // 柔和边缘
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        tex.wrapMode = TextureWrapMode.Clamp;
        _sparkleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return _sparkleSprite;
    }

    /// <summary>沿飞行物体轨迹周期性撒出金色星光，形成拖尾。</summary>
    private IEnumerator SparkleTrailRoutine(Transform coin, float duration)
    {
        const float interval = 0.032f;
        float elapsed = 0f;
        Transform parent = AwardRoot != null ? AwardRoot : coin.parent;

        // 参考尺寸：飞行金币当前渲染高度，用于星光大小成比例
        float referenceSize = 90f;
        RectTransform coinRt = coin as RectTransform;
        if (coinRt == null) coinRt = coin.GetComponent<RectTransform>();

        while (elapsed < duration)
        {
            if (coin != null)
            {
                if (coinRt != null)
                    referenceSize = coinRt.rect.height * Mathf.Abs(coin.localScale.y);
                SpawnSparkle(parent, coin.position, referenceSize);
            }
            elapsed += interval;
            yield return new WaitForSeconds(interval);
        }
    }

    /// <summary>在指定世界坐标生成一枚金色星光：上飘、缩小、淡出后销毁。</summary>
    private void SpawnSparkle(Transform parent, Vector3 worldPos, float referenceSize)
    {
        GameObject go = new GameObject("goldSparkle", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        float size = Mathf.Clamp(referenceSize * Random.Range(0.16f, 0.30f), 6f, 48f);
        rt.sizeDelta = new Vector2(size, size);

        Image img = go.GetComponent<Image>();
        img.sprite = GetSparkleSprite();
        img.raycastTarget = false;
        img.color = new Color(1f, 0.86f, 0.4f, 0.95f); // 金色星光

        go.transform.position = worldPos;

        // 轻微上飘 + 缩小 + 淡出
        Vector3 drift = new Vector3(Random.Range(-0.02f, 0.02f), Random.Range(0.01f, 0.06f), 0f);
        float life = Random.Range(0.35f, 0.55f);
        go.transform.DOMove(worldPos + drift, life).SetEase(Ease.OutQuad);
        img.DOFade(0f, life).SetEase(Ease.InQuad);
        go.transform.DOScale(0.2f, life).SetEase(Ease.InQuad);
        Destroy(go, life + 0.05f);
    }
    
    
    private IEnumerator FlyAwardVectorToEndLevelBtn(Vector3 start, GameObject endGameObject, GameObject gold, Vector3 left, Action call, float duration = 0.8f)
    {
        Vector3 endPos = new Vector3(endGameObject.transform.position.x-1,endGameObject.transform.position.y,endGameObject.transform.position.z);
        Vector3 starttemp = new Vector3(start.x,start.y+0.5f,endPos.z);

        // ---- 1. 准备透明度控制组件（适用于 UI） ----
        CanvasGroup cg = gold.GetComponent<CanvasGroup>();
        if (cg == null) cg = gold.AddComponent<CanvasGroup>();
        cg.alpha = 0f; // 初始透明

        // ---- 2. 构建主序列 ----
        Sequence flySeq = DOTween.Sequence();

        // 2.1 淡入（0.2s）
        flySeq.Join(cg.DOFade(1f, 0.2f).SetEase(Ease.OutQuad));
        
        // 2.2 悬浮效果（前 0.5 秒）：上下脉冲，自动回到原位
        flySeq.Append(gold.transform.DOMove(starttemp, 0.2f).OnComplete(() =>
            {
                flySeq.Append(gold.transform.DOMove(start, 0.2f));
            })
            .SetEase(Ease.OutQuad));

        // 2.3 曲线飞入（使用 CatmullRom）
       
        Vector3 mid = (start + endPos) / 2 + left * 1.5f;
        Vector3[] path = new Vector3[] { start, mid, endPos };
        flySeq.Append(gold.transform.DOPath(path, duration, PathType.CatmullRom)
            .SetEase(Ease.InOutSine));

        // 2.4 淡出（0.2s）— 飞入完成后逐渐消失
        flySeq.Append(cg.DOFade(1f, 0.2f).SetEase(Ease.InQuad));

        // ---- 3. 等待整个序列完成 ----
        //yield return flySeq.WaitForCompletion();

        // ---- 4. 飞入完成后，按钮缩放反馈 + 回调 ----
        flySeq.Join(endGameObject.transform.DOScale(new Vector3(1.1f, 1.1f, 1.1f), 0.1f)
            .SetEase(Ease.OutBack)
            .OnComplete(() => endGameObject.transform.DOScale(Vector3.one, 0.1f)));
        
        yield return flySeq.WaitForCompletion();
        
        // 执行回调（此处会销毁 gold 等）
        call?.Invoke();
    }
    
    private IEnumerator FlyInGoldCoroutine(Transform start,Transform target,GameObject gold,bool isCurve,Action call,Vector3 scale,float duration=0.45f,bool playLandSound=false,float endScale=0.78f)
    {
        GameObject Gold = Instantiate(gold,SystemManager.Instance._uiRoot);
        Gold.transform.position = start.position; // 设置起始位置
        Gold.transform.localScale = scale;

        // ★ 金币必须渲染在弹窗（PopPanel/UpPopPanel）之上，否则从结算类弹窗里起飞的金币
        //   会被面板画布整体盖住，表现为"没有金币飞入效果"。TipsPanel 是项目最顶层。
        Canvas goldCanvas = Gold.GetComponent<Canvas>();
        if (goldCanvas == null) goldCanvas = Gold.AddComponent<Canvas>();
        goldCanvas.overrideSorting = true;
        goldCanvas.sortingLayerName = "TipsPanel";
       
        Vector3 endPosition = target.position; // 设置起始位置

        // 计算距离
        float distance = Vector3.Distance(start.position, endPosition);
        float speed = 20.0f; // 例如：每秒移动2个单位
        duration = distance / speed;
        if(duration<0.30f) duration = 0.30f;
  
        // 根据距离计算移动时长
        Color color = Gold.GetComponent<Image>().color; // 获取当前颜色
        color.a = 0; // 设置透明度为 0
        Gold.GetComponent<Image>().color = color;
        Gold.GetComponent<Image>().DOFade(1, 0.2f);
        
        if (isCurve)
        {
            var midPos = (endPosition + start.position) / 2;
            var BezierMidPos = (midPos + start.position) / 2 + Vector3.up * 2;
            //var MidEndPos = (midPos + endPosition) / 2 + Vector3.right *0.78f;
            Vector3[] MovePoints = CreatTwoBezierCurve(start.position,endPosition,BezierMidPos).ToArray();
            Gold.transform.DOPath(MovePoints, duration).SetEase(Ease.Linear).OnComplete(() =>
            {
                call?.Invoke();
                // 确保元素最终位置在目标位置
            });
        }
        else
        {
            Gold.transform.DOMove(endPosition,duration).SetEase(Ease.Linear).OnComplete(() =>
            {
                call?.Invoke();
                // 确保元素最终位置在目标位置
            });
        }
        
        // ★ 飞行过程中收缩到落点尺寸（默认 0.85→0.78；商店领取传 0.6，落下时明显小一圈、不再糊脸）
        Gold.transform.DOScale(new Vector3(endScale, endScale, 1f), duration);
        yield return new WaitForSeconds(duration);

        // ★ 金币与金币栏接触的瞬间：连播 3 次入袋音效（只由本批第一枚金币触发）
        if (playLandSound)
            PlayCoinAddSound();

        Gold.GetComponent<Image>().DOFade(0, 0.1f).OnComplete(() =>
        {
            Gold.gameObject.SetActive(false);
        });
        
        yield return new WaitForSeconds(5.0f);
        Destroy(Gold.gameObject);
    }
    
    /// <summary>
    ///二阶贝塞尔,nultiple光滑度
    /// </summary>
    public List<Vector3> CreatTwoBezierCurve(Vector3 startPoint, Vector3 endPoint, Vector3 middlePoint, int nultiple = 5)
    {
        List<Vector3> allPoints = new List<Vector3>();
        for (int i = 0; i < nultiple; i++)
        {
            float tempPercent = (float)i / (float)nultiple;
            float dis1 = Vector3.Distance(startPoint, middlePoint);
            Vector3 point1 = startPoint + Vector3.Normalize(middlePoint - startPoint) * dis1 * tempPercent;
            float dis2 = Vector3.Distance(middlePoint, endPoint);
            Vector3 point2 = middlePoint + Vector3.Normalize(endPoint - middlePoint) * dis2 * tempPercent;
            float dis3 = Vector3.Distance(point1, point2);
            Vector3 linePoint = point1 + Vector3.Normalize(point2 - point1) * dis3 * tempPercent;
            allPoints.Add(linePoint);
        }
        allPoints.Add(endPoint);
        return allPoints;
    }
    
    private IEnumerator FlyInCoroutine(Transform start,Transform target,GameObject effect,Action call,float duration=0f)
    {
        GameObject Effect = Instantiate(effect);
        Effect.transform.position = start.position; // 设置起始位置
        Effect.gameObject.SetActive(true);
        Vector3 endPosition = target.position; // 设置起始位置
        // 计算距离
        float distance = Vector3.Distance(start.position, endPosition);

        // 根据距离计算移动时长
        // 根据距离计算移动时长
        if(duration<0.2f)  duration = distance / 30f;

        if(duration<0.45f) duration = 0.45f;
        Debug.LogWarning("提示道具粒子效果运动 距离："+distance+"时长"+duration);
        
        var midPos = (endPosition + start.position) / 2;
        var BezierMidPos = (midPos + start.position) / 2 + Vector3.right * 2;
        //var MidEndPos = (midPos + endPosition) / 2 + Vector3.right *0.78f;
        Vector3[] MovePoints = CreatTwoBezierCurve(start.position,endPosition,BezierMidPos).ToArray();
        
        Effect.transform.DOPath(MovePoints, duration).SetEase(Ease.Linear).OnComplete(() =>
        {
            call?.Invoke();
            // 确保元素最终位置在目标位置
            Effect.gameObject.SetActive(false);
        });
        
        //Effect.transform.DOMove(endPosition,duration).SetEase(Ease.Linear).OnComplete(() =>
        //{
        //    call?.Invoke();
        //    // 确保元素最终位置在目标位置
        //   
        //});
       
       yield return new WaitForSeconds(5.0f);
       Destroy(Effect.gameObject);
    }
    
    /// <summary>
    /// 🌟 新增：专门用于棋盘金币收集的纯 DOTween 飞行方法（不影响任何老逻辑）
    /// </summary>
    /// <param name="start">起飞点</param>
    /// <param name="target">目标点 (收集栏)</param>
    /// <param name="onReachTarget">到达终点后的回调</param>
    /// <param name="durationOverride">飞行时长覆盖；<=0 时按距离自动计算</param>
    /// <param name="startDelay">起飞前的错峰延迟（秒）。多枚金币同时消除时用它拉开间隔，避免糊成一片</param>
    public void FlyInGoldAdvanced(Transform start, Transform target, Action onReachTarget, float durationOverride = -1f, float startDelay = 0f)
    {
        if (GoldPrefab == null) return;

        // 1. 实例化克隆体，放在最顶层 UI 根节点，完全无视原有层级遮挡
        GameObject goldClone = Instantiate(GoldPrefab, SystemManager.Instance._uiRoot);
        goldClone.transform.position = start.position;
        // 初始大小设为 0.8，防止比棋盘上的格子还大
        goldClone.transform.localScale = new Vector3(0.8f, 0.8f, 0.8f);

        Image img = goldClone.GetComponent<Image>();
        if (img != null)
        {
            Color c = img.color;
            c.a = 0; // 初始全透明
            img.color = c;
        }

        // 2. 飞行参数计算
        Vector3 startWorldPos = start.position;
        Vector3 targetWorldPos = target.position;
        float distance = Vector3.Distance(startWorldPos, targetWorldPos);

        // 根据屏幕距离动态计算飞行时间，确保丝滑
        // ★ 下限从 0.35s 提到 0.55s：棋盘金币一次可能飞出十几二十枚，太快会看不清落点、整体显乱
        float duration = durationOverride > 0
            ? durationOverride
            : Mathf.Clamp(distance / CoinFlyDistanceDivisor, CoinFlyMinSeconds, CoinFlyMaxSeconds);

        // 3. 构建内置贝塞尔飞行路径 (智能判断防出界)
        Vector3 midPos = (startWorldPos + targetWorldPos) / 2f;

        // 判断是"横向飞行"还是"纵向飞行"
        if (Mathf.Abs(startWorldPos.x - targetWorldPos.x) > Mathf.Abs(startWorldPos.y - targetWorldPos.y))
        {
            // 【横向飞行】(例如树叶到收集栏)：跨越屏幕横向飞时，让Y轴向下或向上鼓起弧度
            // 这里选择往下鼓起 ( -= )，弧线会像抛物线一样坠一下再进入钱袋，不仅不会出屏幕，手感还极佳
            midPos.y -= distance * UnityEngine.Random.Range(0.15f, 0.3f);
        }
        else
        {
            // 【纵向飞行】(例如棋盘底部到顶部收集栏)：上下飞时，让X轴随机左右鼓起防止连线
            // ★ 随机幅度收敛到 0.12~0.22：之前 0.25 会让多枚金币的弧线甩得过开、交错穿插，反而更乱
            midPos.x += distance * UnityEngine.Random.Range(-0.22f, 0.22f);
            // 再叠一点纵向的随机深度，让多枚金币不会走完全重合的曲线
            midPos.y -= distance * UnityEngine.Random.Range(0.02f, 0.10f);
        }
        Vector3[] path = new Vector3[] { startWorldPos, midPos, targetWorldPos };

        // 4. 组装 DOTween 时间轴
        Sequence seq = DOTween.Sequence();
        seq.SetLink(goldClone); // 防报错护盾：如果场景切换导致克隆体销毁，动画自动安全停止

        // (0) 错峰：先等一小会儿再起飞，让多枚金币有先后节奏
        if (startDelay > 0f) seq.AppendInterval(startDelay);

        // (1) 淡入显现
        if (img != null) seq.Append(img.DOFade(1f, 0.25f));

        // (2) 沿弧线飞行
        // ★ 缓动从 InQuad 改成 InOutSine：InQuad 后半段会猛冲，落到收集栏时像"砸"进去；
        //   InOutSine 起收都更柔和，多枚同时飞时层次清楚
        seq.Join(goldClone.transform.DOPath(path, duration, PathType.CatmullRom).SetEase(Ease.InOutSine));
        // (3) 飞行中伴随微缩，制造一种向远方/上方飞去的空间透视感
        seq.Join(goldClone.transform.DOScale(new Vector3(0.55f, 0.55f, 0.55f), duration));

        // 5. 抵达终点后的处理
        seq.OnComplete(() =>
        {
            if (img != null)
            {
                // 落地时花 0.1 秒快速淡出，然后销毁触发加分
                img.DOFade(0f, 0.2f).OnComplete(() =>
                {
                    onReachTarget?.Invoke();
                    Destroy(goldClone);
                });
            }
            else
            {
                onReachTarget?.Invoke();
                Destroy(goldClone);
            }
        });
    }
}


