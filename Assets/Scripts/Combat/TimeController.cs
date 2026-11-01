using System.Collections;
using UnityEngine;

namespace CROW.Combat
{
    public class TimeController : MonoBehaviour
    {
        public static TimeController Instance { get; private set; }

        private Coroutine hitStopRoutine;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
        }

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

        public void ResetTimeScale()
        {
            if (hitStopRoutine != null)
            {
                StopCoroutine(hitStopRoutine);
                hitStopRoutine = null;
            }

            Time.timeScale = 1.0f;
        }

        private IEnumerator HitStopRoutine(float duration, float scale)
        {
            Time.timeScale = scale;
            yield return new WaitForSecondsRealtime(duration);
            Time.timeScale = 1.0f;
            hitStopRoutine = null;
        }
    }
}
