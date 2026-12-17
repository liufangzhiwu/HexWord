using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_HUAWEI
using UnityEngine.HuaweiAppGallery;
#endif
using UnityEngine.UI;

public class Launch : MonoBehaviour
{
    [SerializeField] private Button _ageTip;

    /// <summary>启动页停留时长（原 3s，现按发行要求定为 2.2s）</summary>
    private const float SplashHoldSeconds = 2.2f;

    private float timer = 0f;
    public bool isTiming = false;
    private void OnEnable()
    {
        // 启动时记录设备长宽比 R=长/宽，供宽屏适配（如宽屏待填字每行列数）使用
        UIUtilities.InitDeviceAspectRatio();
        MultilingualManager.Instance.LoadLocalization();
        GameDataManager.Instance.LoadPlayerProfile();

        StartCoroutine(InitUI());
    }

    // Start is called before the first frame update
    private IEnumerator InitUI()
    {
        // 原来直接 GetChild(GetSiblingIndex() + 1)：Start 场景的 Canvas 只有 Launch 一个子节点时
        // 会抛 ArgumentOutOfRangeException，协程当场中断 → isTiming 永远是 false → 永久停在启动页。
        GameObject nextPage = GetNextPage(true);
        if (nextPage != null) nextPage.SetActive(false);

        _ageTip.AddClickAction(OnAgeTipClick);
        yield return new WaitForSeconds(0.15f);

        if (!GameDataManager.Instance.UserData.IsAgreePrivacy)
        {
#if UNITY_HUAWEI
             GameDataManager.Instance.UserData.IsAgreePrivacy = true;
             isTiming = true;
#elif UNITY_OPENHARMONY||UNITY_IOS
            yield return new WaitForSeconds(2f);
            GameObject pg = Resources.Load<GameObject>("Privacy/PrivacyGuidance");
            GameObject ps = Instantiate(pg, transform);
            ps.SetActive(true);
#elif UNITY_EDITOR
            // 编辑器里没有可点的隐私引导页：这条分支缺失时 isTiming 永远是 false，
            // Update 每帧直接 return，表现为「启动页永久不动」。编辑器下按已同意放行。
            Debug.LogWarning("[Launch] 编辑器环境无隐私引导流程，按已同意处理以放行启动页。");
            GameDataManager.Instance.UserData.IsAgreePrivacy = true;
            isTiming = true;
#endif
        }
        else
        {
            isTiming = true;
        }
    }

    // Update is called once per frame
    void Update()
    {
        if (!isTiming) return;
        timer += Time.deltaTime;
        if (timer >= SplashHoldSeconds)
        {
            isTiming = false;
            OpenNextPage();
        }
    }

    public void OpenNextPage()
    {
        GameObject nextPage = GetNextPage(false);
        if (nextPage == null)
        {
            // 没有下一页时不要把自己藏起来，否则就是纯黑屏、什么都看不到。
            Debug.LogError("[Launch] 找不到下一页节点，保持启动页显示。请检查 Start 场景 Canvas 的子节点结构。");
            return;
        }

        gameObject.SetActive(false);
        nextPage.SetActive(true);
    }

    /// <summary>
    /// 取同一个 Canvas 下的「下一页」节点（约定为当前节点的下一个兄弟）。
    /// 取不到时返回 null 而不是抛异常——启动流程最怕在这里静默断掉。
    /// </summary>
    private GameObject GetNextPage(bool warnIfMissing)
    {
        Transform parent = transform.parent;
        int nextIndex = transform.GetSiblingIndex() + 1;

        if (parent != null && nextIndex < parent.childCount)
            return parent.GetChild(nextIndex).gameObject;

        if (warnIfMissing)
        {
            Debug.LogWarning($"[Launch] 启动页缺少下一个兄弟节点（Canvas 子节点数={parent?.childCount ?? 0}），"
                             + "已跳过隐藏动作，启动页将继续正常计时。");
        }
        return null;
    }
    
    private void OnAgeTipClick()
    {
        GameObject go = Resources.Load<GameObject>("Privacy/AgeWindow");
        GameObject aw = Instantiate(go, transform);
        aw.SetActive(true);
    }
}