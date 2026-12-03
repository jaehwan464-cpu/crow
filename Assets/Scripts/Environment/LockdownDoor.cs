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
        private static readonly System.Collections.Generic.List<LockdownDoor> s_AllDoors = new System.Collections.Generic.List<LockdownDoor>(16);
        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorProp = Shader.PropertyToID("_Color");

        public static System.Collections.Generic.IReadOnlyList<LockdownDoor> AllDoors => s_AllDoors;

        public static LockdownDoor Instance
        {
            get
            {
                if (instance == null)
                {
                    var all = Object.FindObjectsByType<LockdownDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i] != null && (all[i].isBossEntranceDoor || all[i].gameObject.name == "Lockdown_ExitDoor"))
                        {
                            instance = all[i];
                            break;
                        }
                    }
                    if (instance == null && all.Length > 0)
                    {
                        instance = all[0];
                    }
                }
                return instance;
            }
            private set => instance = value;
        }

        [Header("Sector / Floor Filter")]
        [SerializeField] private bool filterByFloorY = false;
        [SerializeField] private float minFloorY = -1.0f;
        [SerializeField] private float maxFloorY = 3.0f;
        [SerializeField] private float maxSectorX = 101.5f;
        [SerializeField] private bool isBossEntranceDoor = false;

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

        public static int FloorUnlockVersion { get; private set; }

        public static void BumpUnlockVersion()
        {
            FloorUnlockVersion++;
        }

        public bool IsUnlocked => isUnlocked;
        public int RemainingEnemies => remainingEnemies;
        public int InitialEnemyCount => initialEnemyCount;

        private void Awake()
        {
            if (isBossEntranceDoor || gameObject.name == "Lockdown_ExitDoor" || Instance == null)
            {
                Instance = this;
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

        public void ConfigureFloorGate(float floorY, float heightSpan = 3.2f, float sectorMaxX = 101.5f, bool bossDoor = false)
        {
            filterByFloorY = true;
            minFloorY = floorY - 0.6f;
            maxFloorY = floorY + heightSpan;
            FloorUnlockVersion++;
            maxSectorX = sectorMaxX;
            isBossEntranceDoor = bossDoor;
            if (bossDoor)
            {
                Instance = this;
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

        public static void ResetAllDoors()
        {
            var doors = Object.FindObjectsByType<LockdownDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < doors.Length; i++)
            {
                if (doors[i] != null)
                {
                    doors[i].ResetDoor();
                }
            }
        }

        /// <summary>
        /// 해당 높이(worldY)의 구역 아래에 아직 개방되지 않은 방폭문이 있는지 확인합니다.
        /// 아랫층 섹터 방폭문이 잠겨 있으면 윗층(아직 닫힌 층)의 적은 플레이어를 감지할 수 없습니다.
        /// </summary>
        public static bool IsFloorUnlocked(float worldY)
        {
            for (int i = 0; i < s_AllDoors.Count; i++)
            {
                LockdownDoor door = s_AllDoors[i];
                if (door == null || !door.gameObject.activeInHierarchy) continue;
                if (!door.filterByFloorY || door.isBossEntranceDoor) continue;
                if (door.maxFloorY < worldY - 0.1f && !door.isUnlocked)
                {
                    return false;
                }
            }
            return true;
        }

        private void OnEnable()
        {
            if (!s_AllDoors.Contains(this))
            {
                s_AllDoors.Add(this);
            }
            FloorUnlockVersion++;
            EnemyBase.OnEnemyDiedGlobal += HandleEnemyDied;
        }

        private void OnDisable()
        {
            s_AllDoors.Remove(this);
            FloorUnlockVersion++;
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
                float doorX = filterByFloorY ? maxSectorX : transform.position.x;
                for (int i = 0; i < allEnemies.Length; i++)
                {
                    EnemyBase e = allEnemies[i];
                    if (e == null) continue;
                    Vector3 ePos = e.transform.position;
                    if (ePos.x >= doorX) continue;
                    if (filterByFloorY && (ePos.y < minFloorY || ePos.y > maxFloorY)) continue;

                    // 방폭문(X=13.0 좌측 격벽, X=86.0 우측 격벽) 뒤쪽 계단실 영역에 적이 있으면 전투 구역 안쪽으로 즉시 재배치
                    if (ePos.x < 14.5f || (ePos.x > 84.5f && ePos.x < 101.0f))
                    {
                        float safeX = Mathf.Clamp(ePos.x, 18.0f, 80.0f);
                        e.transform.position = new Vector3(safeX, ePos.y, ePos.z);
                    }
                    mainSectorEnemies.Add(e);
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
            FloorUnlockVersion++;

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
            CROW.Audio.SfxManager.PlayAtWorldPos(CROW.Audio.SfxId.GateLockdown, transform.position, 28f, 0.95f, 0.95f, 1.04f, 0.1f, respectSlowMoPitch: true);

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
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block);
                block.SetColor(BaseColorProp, color);
                block.SetColor(LegacyColorProp, color);
                r.SetPropertyBlock(block);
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
            FloorUnlockVersion++;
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
