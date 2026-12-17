#if UNITY_OPENHARMONY
using UnityEngine;

namespace Middleware
{
    /// <summary>
    /// 激励视频引擎的帧驱动（unscaled 时钟）：每帧调用 RewardAdEngine.Tick。
    /// 单独一个隐藏的 DontDestroyOnLoad 对象，避免 Ads_harmony（非 MonoBehaviour）无法收到 Update。
    /// </summary>
    public class AdEngineTicker : MonoBehaviour
    {
        private static AdEngineTicker _instance;
        private RewardAdEngine _engine;

        public static void Ensure(RewardAdEngine engine)
        {
            if (engine == null) return;
            if (_instance != null)
            {
                _instance._engine = engine;
                return;
            }

            var go = new GameObject("AdEngineTicker");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<AdEngineTicker>();
            _instance._engine = engine;
        }

        private void Update()
        {
            if (_engine != null)
                _engine.Tick(Time.unscaledTimeAsDouble);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }
    }
}
#endif
