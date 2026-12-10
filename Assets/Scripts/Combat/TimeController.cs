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
        public bool IsHitStopActive => hitStopRoutine != null;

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

        /// <summary>
        /// 타격 순간 짧은 정지(HitStop) 후 순간 슬로우모션 감속 꼬리(slowTail)를 거쳐 정상 속도로 복귀시킵니다.
        /// </summary>
        public void DoHitStop(float duration, float scale = 0.02f, float slowTailDuration = -1f, float slowTailScale = 0.30f)
        {
            if (duration <= 0f || !isActiveAndEnabled)
            {
                return;
            }

            float effectiveTailDur = slowTailDuration < 0f
                ? Mathf.Clamp(duration * 1.55f, 0.07f, 0.16f)
                : slowTailDuration;
            float effectiveTailScale = Mathf.Clamp(slowTailScale, 0.05f, 0.95f);

            // 중복 호출 시 이전 코루틴이 조기에 Time.timeScale을 원복하지 않도록 캐싱된 코루틴 중단
            if (hitStopRoutine != null)
            {
                StopCoroutine(hitStopRoutine);
                hitStopRoutine = null;
            }

            hitStopRoutine = StartCoroutine(HitStopRoutine(duration, Mathf.Clamp(scale, 0.0f, 1.0f), effectiveTailDur, effectiveTailScale));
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

        private IEnumerator HitStopRoutine(float duration, float scale, float slowTailDuration, float slowTailScale)
        {
            // Phase 1: 짧은 역경직 정지(Impact Freeze)
            float freezeElapsed = 0f;
            while (freezeElapsed < duration)
            {
                if (!CROW.UI.KatanaGameLoopUI.IsBlockingGameplayInput &&
                    !CROW.Environment.TutorialGateController.IsBulletFreezeWaiting)
                {
                    Time.timeScale = scale;
                    freezeElapsed += Time.unscaledDeltaTime;
                }
                yield return null;
            }

            // Phase 2: 타격 직후 찰나 슬로우모션 감속 복귀 (Katana ZERO 스타일 타격감)
            if (slowTailDuration > 0.005f && slowMotionRoutine == null)
            {
                float tailElapsed = 0f;
                float startScale = Mathf.Max(scale, slowTailScale);
                while (tailElapsed < slowTailDuration)
                {
                    if (slowMotionRoutine != null)
                    {
                        break;
                    }
                    if (!CROW.UI.KatanaGameLoopUI.IsBlockingGameplayInput &&
                        !CROW.Environment.TutorialGateController.IsBulletFreezeWaiting)
                    {
                        tailElapsed += Time.unscaledDeltaTime;
                        float u = Mathf.Clamp01(tailElapsed / slowTailDuration);
                        float eased = u * u * (3f - 2f * u);
                        Time.timeScale = Mathf.Lerp(startScale, 1.0f, eased);
                    }
                    yield return null;
                }
            }

            hitStopRoutine = null;
            if (!CROW.UI.KatanaGameLoopUI.IsBlockingGameplayInput &&
                !CROW.Environment.TutorialGateController.IsBulletFreezeWaiting)
            {
                Time.timeScale = slowMotionRoutine != null ? currentSlowMotionScale : 1.0f;
            }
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
