using System.Collections;
using UnityEngine;

namespace CROW.Combat
{
    public class TimeController : MonoBehaviour
    {
        public static TimeController Instance { get; private set; }

        private Coroutine hitStopRoutine;
        private Coroutine slowMotionRoutine;
        private float currentSlowMotionScale = 1.0f;

        public bool IsSlowMotionActive => slowMotionRoutine != null;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            Time.timeScale = 1.0f;
            currentSlowMotionScale = 1.0f;
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterEditorPlayModeReset()
        {
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange state)
        {
            if (state == UnityEditor.PlayModeStateChange.EnteredEditMode ||
                state == UnityEditor.PlayModeStateChange.ExitingPlayMode)
            {
                Time.timeScale = 1.0f;
            }
        }
#endif

        private void OnDisable()
        {
            if (Instance == this)
            {
                ResetTimeScale();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Time.timeScale = 1.0f;
                Instance = null;
            }
        }

        public void DoHitStop(float duration, float scale = 0.02f)
        {
            if (duration <= 0f || !isActiveAndEnabled)
            {
                return;
            }

            // 중복 호출 시 이전 코루틴이 조기에 Time.timeScale을 원복하지 않도록 캐싱된 코루틴 중단
            if (hitStopRoutine != null)
            {
                StopCoroutine(hitStopRoutine);
                hitStopRoutine = null;
            }

            hitStopRoutine = StartCoroutine(HitStopRoutine(duration, Mathf.Clamp(scale, 0.0f, 1.0f)));
        }

        public void StartSlowMotion(float scale, float maxDuration, System.Action onTimeout = null)
        {
            if (!isActiveAndEnabled) return;

            if (slowMotionRoutine != null)
            {
                StopCoroutine(slowMotionRoutine);
                slowMotionRoutine = null;
            }

            currentSlowMotionScale = Mathf.Clamp(scale, 0.01f, 1.0f);
            slowMotionRoutine = StartCoroutine(SlowMotionRoutine(currentSlowMotionScale, maxDuration, onTimeout));
        }

        public void StopSlowMotion()
        {
            if (slowMotionRoutine != null)
            {
                StopCoroutine(slowMotionRoutine);
                slowMotionRoutine = null;
            }

            currentSlowMotionScale = 1.0f;
            if (hitStopRoutine == null)
            {
                Time.timeScale = 1.0f;
            }
        }

        public void ResetTimeScale()
        {
            if (hitStopRoutine != null)
            {
                StopCoroutine(hitStopRoutine);
                hitStopRoutine = null;
            }

            if (slowMotionRoutine != null)
            {
                StopCoroutine(slowMotionRoutine);
                slowMotionRoutine = null;
            }

            currentSlowMotionScale = 1.0f;
            Time.timeScale = 1.0f;
        }

        private IEnumerator HitStopRoutine(float duration, float scale)
        {
            Time.timeScale = scale;
            yield return new WaitForSecondsRealtime(duration);
            hitStopRoutine = null;
            Time.timeScale = slowMotionRoutine != null ? currentSlowMotionScale : 1.0f;
        }

        private IEnumerator SlowMotionRoutine(float scale, float maxDuration, System.Action onTimeout)
        {
            if (hitStopRoutine == null)
            {
                Time.timeScale = scale;
            }

            float elapsed = 0f;
            while (elapsed < maxDuration)
            {
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }

            slowMotionRoutine = null;
            currentSlowMotionScale = 1.0f;
            if (hitStopRoutine == null)
            {
                Time.timeScale = 1.0f;
            }

            onTimeout?.Invoke();
        }
    }
}
