using System.Collections;
using UnityEngine;
using CROW.Enemy;

namespace CROW.Environment
{
    /// <summary>
    /// 구역 봉쇄 격벽 (Lockdown Exit Door).
    /// 맵 내 모든 적(23마리)이 생존해 있는 동안 격벽이 닫혀 통과할 수 없으며,
    /// 모든 적 처치 시 붉은색 네온 경고등이 초록색으로 변경되며 격벽이 위로 개방됩니다.
    /// 플레이어가 문을 통과하면 구역 클리어 이벤트(향후 보스전 진입 연결)가 트리거됩니다.
    /// </summary>
    public class LockdownDoor : MonoBehaviour
    {
        private static LockdownDoor instance;
        public static LockdownDoor Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = Object.FindFirstObjectByType<LockdownDoor>();
                }
                return instance;
            }
            private set => instance = value;
        }

        [Header("Door Visual References")]
        [SerializeField] private Renderer doorFrameRenderer;
        [SerializeField] private Renderer doorPanelRenderer;
        [SerializeField] private Renderer neonStatusRenderer;
        [SerializeField] private Renderer[] additionalNeonRenderers;
        [SerializeField] private Transform doorPanelTransform;

        [Header("Colliders")]
        [SerializeField] private BoxCollider2D solidCollider;
        [SerializeField] private BoxCollider2D exitTriggerCollider;

        [Header("Neon Lighting Colors")]
        [SerializeField] private Color lockedNeonColor = new Color(1.0f, 0.15f, 0.15f, 1.0f);   // 경고 레드
        [SerializeField] private Color unlockedNeonColor = new Color(0.2f, 1.0f, 0.45f, 1.0f); // 해제 그린

        [Header("Door Slide Animation")]
        [SerializeField] private float openSlideDistance = 3.0f;
        [SerializeField] private float slideDuration = 0.8f;

        private Vector3 initialPanelLocalPos;
        private int initialEnemyCount;
        private readonly System.Collections.Generic.List<EnemyBase> mainSectorEnemies = new System.Collections.Generic.List<EnemyBase>(32);
        private int remainingEnemies;
        private bool isUnlocked;
        private bool playerClearedArea;
        private Coroutine slideCoroutine;

        public bool IsUnlocked => isUnlocked;
        public int RemainingEnemies => remainingEnemies;
        public int InitialEnemyCount => initialEnemyCount;

        private void Awake()
        {
            if (Instance == null || !Instance)
            {
                Instance = this;
            }
            else if (Instance != this)
            {
                if (Application.isPlaying)
                {
                    Destroy(gameObject);
                    return;
                }
                else
                {
                    Instance = this;
                }
            }

            if (doorPanelTransform != null)
            {
                initialPanelLocalPos = doorPanelTransform.localPosition;
            }
            else if (doorPanelRenderer != null)
            {
                initialPanelLocalPos = doorPanelRenderer.transform.localPosition;
            }

            EnsureColliders();
            CountInitialEnemies();
            UpdateVisuals();
        }

        private void OnEnable()
        {
            EnemyBase.OnEnemyDiedGlobal += HandleEnemyDied;
        }

        private void OnDisable()
        {
            EnemyBase.OnEnemyDiedGlobal -= HandleEnemyDied;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Start()
        {
            CountInitialEnemies();
            UpdateVisuals();
        }

        private void EnsureColliders()
        {
            if (solidCollider == null || exitTriggerCollider == null)
            {
                BoxCollider2D[] colliders = GetComponents<BoxCollider2D>();
                for (int i = 0; i < colliders.Length; i++)
                {
                    if (colliders[i].isTrigger)
                    {
                        if (exitTriggerCollider == null) exitTriggerCollider = colliders[i];
                    }
                    else
                    {
                        if (solidCollider == null) solidCollider = colliders[i];
                    }
                }
            }
        }

        private bool isCountingEnemies = false;

        public void CountInitialEnemies()
        {
            if (isCountingEnemies) return;
            isCountingEnemies = true;

            try
            {
                mainSectorEnemies.Clear();
                EnemyBase[] allEnemies = Object.FindObjectsByType<EnemyBase>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                float doorX = transform.position.x;
                for (int i = 0; i < allEnemies.Length; i++)
                {
                    if (allEnemies[i] != null && allEnemies[i].transform.position.x < doorX)
                    {
                        mainSectorEnemies.Add(allEnemies[i]);
                    }
                }
                initialEnemyCount = mainSectorEnemies.Count;
                remainingEnemies = CalculateLivingCount();
                Debug.Log($"[LockdownDoor] 메인 구역 적 감지: {initialEnemyCount}명 (현재 생존: {remainingEnemies}명)");
            }
            finally
            {
                isCountingEnemies = false;
            }
        }

        private int CalculateLivingCount()
        {
            int count = 0;
            for (int i = 0; i < mainSectorEnemies.Count; i++)
            {
                EnemyBase enemy = mainSectorEnemies[i];
                if (enemy != null && enemy.gameObject.activeInHierarchy && !enemy.IsDead)
                {
                    count++;
                }
            }
            return count;
        }

        public int GetLivingEnemyCount()
        {
            if (mainSectorEnemies.Count == 0 && !isCountingEnemies)
            {
                CountInitialEnemies();
            }
            return CalculateLivingCount();
        }

        private void HandleEnemyDied(EnemyBase deadEnemy)
        {
            remainingEnemies = GetLivingEnemyCount();
            Debug.Log($"[LockdownDoor] 적 제거 감지 ({deadEnemy.gameObject.name}) - 잔여 적: {remainingEnemies}/{initialEnemyCount}");

            if (remainingEnemies <= 0 && !isUnlocked)
            {
                UnlockDoor();
            }
            else
            {
                UpdateVisuals();
            }
        }

        [ContextMenu("Force Unlock Door")]
        public void UnlockDoor()
        {
            if (isUnlocked) return;
            isUnlocked = true;

            // 1. 단단한 충돌체 비활성화 (플레이어 통과 허용)
            if (solidCollider != null)
            {
                solidCollider.enabled = false;
            }

            // 2. 탈출 트리거 활성화
            if (exitTriggerCollider != null)
            {
                exitTriggerCollider.enabled = true;
            }

            // 3. 네온 사인 그린으로 변경
            SetNeonColor(unlockedNeonColor);

            // 4. 격벽 상향 개폐 연출 실행
            if (slideCoroutine != null) StopCoroutine(slideCoroutine);
            slideCoroutine = StartCoroutine(SlideDoorOpenRoutine());

            Debug.Log("<color=#00FF88>[LockdownDoor] ★ 구역 봉쇄 해제! 모든 적을 소탕했습니다. 격벽이 개방되었습니다. (동쪽 출구로 이동하세요) ★</color>");
        }

        private IEnumerator SlideDoorOpenRoutine()
        {
            Transform targetTransform = doorPanelTransform != null ? doorPanelTransform : (doorPanelRenderer != null ? doorPanelRenderer.transform : null);
            if (targetTransform == null) yield break;

            Vector3 startPos = targetTransform.localPosition;
            Vector3 targetPos = initialPanelLocalPos + new Vector3(0f, openSlideDistance, 0f);
            float elapsed = 0f;

            while (elapsed < slideDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / slideDuration);
                // Ease Out Quad
                t = t * (2f - t);
                targetTransform.localPosition = Vector3.Lerp(startPos, targetPos, t);
                yield return null;
            }

            targetTransform.localPosition = targetPos;
        }

        [ContextMenu("Force Close Door")]
        public void CloseDoor(bool immediate = false)
        {
            isUnlocked = false;

            // 1. 단단한 충돌체 활성화 (퇴로 차단)
            if (solidCollider != null)
            {
                solidCollider.enabled = true;
            }

            // 2. 경고 레드 네온 사인 적용
            SetNeonColor(lockedNeonColor);

            // 3. 하향 폐쇄 연출
            if (slideCoroutine != null) StopCoroutine(slideCoroutine);

            if (immediate)
            {
                Transform targetTransform = doorPanelTransform != null ? doorPanelTransform : (doorPanelRenderer != null ? doorPanelRenderer.transform : null);
                if (targetTransform != null)
                {
                    targetTransform.localPosition = initialPanelLocalPos;
                }
            }
            else
            {
                slideCoroutine = StartCoroutine(SlideDoorCloseRoutine());
            }

            Debug.Log("<color=#FF3333>[LockdownDoor] ★ 보스룸 입구 봉쇄! 격벽이 닫혔습니다. ★</color>");
        }

        private IEnumerator SlideDoorCloseRoutine()
        {
            Transform targetTransform = doorPanelTransform != null ? doorPanelTransform : (doorPanelRenderer != null ? doorPanelRenderer.transform : null);
            if (targetTransform == null) yield break;

            Vector3 startPos = targetTransform.localPosition;
            Vector3 targetPos = initialPanelLocalPos;
            float elapsed = 0f;
            float duration = 0.45f; // 묵직하게 쾅 닫힘

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                // Ease In Quad
                t = t * t;
                targetTransform.localPosition = Vector3.Lerp(startPos, targetPos, t);
                yield return null;
            }

            targetTransform.localPosition = targetPos;
            if (CROW.CameraSystem.CameraFollow.Instance != null)
            {
                CROW.CameraSystem.CameraFollow.Instance.Shake(0.24f, 0.14f);
            }
        }

        private void ApplyColorToRenderer(Renderer r, Color color)
        {
            if (r == null) return;
            if (r is SpriteRenderer sr)
            {
                sr.color = color;
            }
            else
            {
                if (Application.isPlaying)
                {
                    r.material.color = color;
                }
                else if (r.sharedMaterial != null)
                {
                    r.sharedMaterial.color = color;
                }
            }
        }

        private void SetNeonColor(Color color)
        {
            ApplyColorToRenderer(neonStatusRenderer, color);
            if (additionalNeonRenderers != null)
            {
                for (int i = 0; i < additionalNeonRenderers.Length; i++)
                {
                    ApplyColorToRenderer(additionalNeonRenderers[i], color);
                }
            }
        }

        private void UpdateVisuals()
        {
            SetNeonColor(isUnlocked ? unlockedNeonColor : lockedNeonColor);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!isUnlocked || playerClearedArea) return;

            if (other.CompareTag("Player") || other.GetComponentInParent<CROW.Player.PlayerMovement>() != null)
            {
                playerClearedArea = true;
                Debug.Log("<color=#FFD700>==================================================</color>");
                Debug.Log("<color=#FFD700>★ [구역 클리어] 플레이어가 탈출문에 도달했습니다! ★</color>");
                Debug.Log("<color=#FFD700>★ 다음 페이즈(보스전)로의 이동 게이트 통과 완료 ★</color>");
                Debug.Log("<color=#FFD700>==================================================</color>");
            }
        }

        public void ResetDoor()
        {
            if (slideCoroutine != null)
            {
                StopCoroutine(slideCoroutine);
                slideCoroutine = null;
            }

            isUnlocked = false;
            playerClearedArea = false;

            Transform targetTransform = doorPanelTransform != null ? doorPanelTransform : (doorPanelRenderer != null ? doorPanelRenderer.transform : null);
            if (targetTransform != null)
            {
                targetTransform.localPosition = initialPanelLocalPos;
            }

            if (solidCollider != null)
            {
                solidCollider.enabled = true;
            }

            if (exitTriggerCollider != null)
            {
                exitTriggerCollider.enabled = true;
            }

            CountInitialEnemies();
            UpdateVisuals();

            Debug.Log("[LockdownDoor] 봉쇄 격벽 초기화 완료 (재봉쇄).");
        }
    }
}
