using System;
using UnityEngine;
using CROW.Combat;
using CROW.Player;

namespace CROW.Enemy
{
    public enum EnemyState
    {
        Idle,
        Patrol,
        Chase,
        Windup,
        Attack,
        Groggy,
        Dead
    }

    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(KnockbackReceiver))]
    public abstract class EnemyBase : MonoBehaviour, IDamageable
    {
        [Header("Base References")]
        [SerializeField] protected GameObject hurtboxObject;

        public event Action<EnemyState> OnStateChanged;
        public event Action<float> OnFacingChanged;
        public event Action<bool> OnArmorStateChanged;

        protected Rigidbody2D rb;
        protected BoxCollider2D bodyCollider;
        protected KnockbackReceiver knockbackReceiver;
        protected Transform playerTransform;
        [SerializeField] protected Vector3 spawnPosition;
        protected LayerMask groundLayer;
        protected CROW.Environment.StairPlatform[] sceneStairs;
        protected bool isClimbingStairs;
        protected CROW.Environment.StairPlatform activeStair;

        private EnemyState currentState = EnemyState.Idle;
        private float facingDirection = -1f;

        public OwnerType Owner => OwnerType.Enemy;
        public EnemyState CurrentState => currentState;
        public bool IsDead => currentState == EnemyState.Dead;
        public bool IsClimbingStairs => isClimbingStairs;
        public float FacingDirection => facingDirection;
        public Transform PlayerTransform => playerTransform;
        public float LinearVelocityX => rb != null ? rb.linearVelocity.x : 0f;

        protected virtual void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<BoxCollider2D>();
            knockbackReceiver = GetComponent<KnockbackReceiver>();

            if (spawnPosition == Vector3.zero || !Application.isPlaying)
            {
                spawnPosition = transform.position;
            }

            int gLayer = LayerMask.NameToLayer("Ground");
            groundLayer = gLayer != -1 ? (1 << gLayer) : (1 << LayerMask.NameToLayer("Default"));

            ConfigureBodyCollisionExclusions();
            CacheStairs();
            UpdateStairCollisions();

            if (hurtboxObject == null)
            {
                Transform hb = transform.Find("Hurtbox");
                if (hb != null)
                {
                    hurtboxObject = hb.gameObject;
                }
            }
        }

        protected virtual void Start()
        {
            CacheStairs();
            UpdateStairCollisions();
            FindPlayerIfNeeded();
            FaceTowardsPlayer();
            SetState(EnemyState.Idle, true);
        }

        protected virtual void OnValidate()
        {
            if (!Application.isPlaying && transform.position != Vector3.zero)
            {
                spawnPosition = transform.position;
            }
            ConfigureBodyCollisionExclusions();
        }

        protected void ConfigureBodyCollisionExclusions()
        {
            BoxCollider2D col = bodyCollider != null ? bodyCollider : GetComponent<BoxCollider2D>();
            if (col == null) return;

            int pLayer = LayerMask.NameToLayer("Player");
            int eLayer = LayerMask.NameToLayer("Enemy");
            int mask = 0;
            if (pLayer != -1) mask |= (1 << pLayer);
            if (eLayer != -1) mask |= (1 << eLayer);
            col.excludeLayers = mask;

            if (pLayer != -1 && eLayer != -1)
            {
                Physics2D.IgnoreLayerCollision(pLayer, eLayer, true);
                Physics2D.IgnoreLayerCollision(eLayer, eLayer, true);
                Physics2D.IgnoreLayerCollision(pLayer, pLayer, true);
            }
        }

        protected void CacheStairs()
        {
            if (sceneStairs == null || sceneStairs.Length == 0)
            {
                sceneStairs = UnityEngine.Object.FindObjectsByType<CROW.Environment.StairPlatform>(FindObjectsSortMode.None);
            }
        }

        public void UpdateStairCollisions()
        {
            BoxCollider2D col = bodyCollider != null ? bodyCollider : GetComponent<BoxCollider2D>();
            if (col == null) return;
            CacheStairs();
            if (sceneStairs == null || sceneStairs.Length == 0) return;

            Vector2 feetPos = transform.position;
            float halfWidth = col.size.x * 0.5f;

            FindPlayerIfNeeded();
            bool playerIsHigher = playerTransform != null && (playerTransform.position.y > feetPos.y + 0.45f);
            bool shouldTryClimb = playerIsHigher && (currentState == EnemyState.Chase);

            if (activeStair == null)
            {
                for (int i = 0; i < sceneStairs.Length; i++)
                {
                    var stair = sceneStairs[i];
                    if (stair == null || stair.StairCollider == null) continue;

                    float ascendDir = stair.AscendDirectionX;
                    bool nearBottomEntry = stair.IsNearBottomEntry(feetPos, ascendDir);
                    if (shouldTryClimb && nearBottomEntry)
                    {
                        isClimbingStairs = true;
                        activeStair = stair;
                        break;
                    }
                }
            }
            else
            {
                Bounds sBounds = activeStair.StairCollider.bounds;
                float ascendDir = activeStair.AscendDirectionX;
                float leadingFootX = feetPos.x + (ascendDir * halfWidth);
                float surfaceY = activeStair.GetSurfaceYAt(leadingFootX);
                bool horizontallyInStair = (feetPos.x >= sBounds.min.x - 0.25f && feetPos.x <= sBounds.max.x + 0.25f);
                bool nearBottomEntry = activeStair.IsNearBottomEntry(feetPos, ascendDir);

                // 정상 높이에 도달했거나 계단 영역을 벗어난 경우 탑승 해제
                if (feetPos.y >= activeStair.TopY - 0.05f)
                {
                    isClimbingStairs = false;
                    activeStair = null;
                }
                else if (!horizontallyInStair && !nearBottomEntry)
                {
                    isClimbingStairs = false;
                    activeStair = null;
                }
            }

            // 활성 계단만 충돌 켜고 나머지 계단은 모두 통과
            for (int i = 0; i < sceneStairs.Length; i++)
            {
                var stair = sceneStairs[i];
                if (stair == null || stair.StairCollider == null) continue;
                bool shouldCollide = (activeStair != null && stair == activeStair);
                Physics2D.IgnoreCollision(col, stair.StairCollider, !shouldCollide);
            }

            // 4) 2층 관통 발판(PlatformEffector2D)과의 동적 충돌 제어
            // 계단을 등판하는 중에는 발보다 높은 위치의 One-Way 발판 하부 모서리에 걸리지 않도록 일시 무시
            Vector2 scanSize = new Vector2(col.size.x + 3.0f, col.size.y + 2.5f);
            Collider2D[] nearbyPlatforms = Physics2D.OverlapBoxAll(transform.position, scanSize, 0f, GetGroundLayer());
            for (int p = 0; p < nearbyPlatforms.Length; p++)
            {
                var plat = nearbyPlatforms[p];
                if (plat == null || plat == col || plat.isTrigger) continue;
                if (plat.usedByEffector && plat.GetComponent<CROW.Environment.StairPlatform>() == null)
                {
                    // 계단 등판 중 발 높이가 아직 발판 상단면에 도달하지 않았으면 충돌 무시 (관통)
                    bool belowPlatformTop = isClimbingStairs && (feetPos.y < plat.bounds.max.y - 0.05f);
                    Physics2D.IgnoreCollision(col, plat, belowPlatformTop);
                }
            }
        }

        public float GetChaseMoveDirectionX(float defaultDirToPlayer)
        {
            if (activeStair != null && isClimbingStairs)
            {
                // 계단을 오르고 있는 중이면 계단 등판 방향으로 전진
                if (playerTransform != null && playerTransform.position.y > transform.position.y + 0.2f)
                {
                    return activeStair.AscendDirectionX;
                }
                return defaultDirToPlayer;
            }

            CacheStairs();
            if (sceneStairs != null && sceneStairs.Length > 0 && playerTransform != null)
            {
                bool playerOnUpperLevel = playerTransform.position.y > transform.position.y + 0.6f;
                if (playerOnUpperLevel)
                {
                    CROW.Environment.StairPlatform nearestStair = null;
                    float minEntryDist = float.MaxValue;

                    for (int i = 0; i < sceneStairs.Length; i++)
                    {
                        var stair = sceneStairs[i];
                        if (stair == null || stair.StairCollider == null) continue;

                        // 현재 층(발 높이)에서 탑승 가능한 계단 중 가장 가까운 계단 진입구 탐색
                        if (Mathf.Abs(transform.position.y - stair.BottomY) <= 1.2f)
                        {
                            float dist = Mathf.Abs(transform.position.x - stair.BottomEntryX);
                            if (dist < minEntryDist)
                            {
                                minEntryDist = dist;
                                nearestStair = stair;
                            }
                        }
                    }

                    if (nearestStair != null && minEntryDist > 0.15f)
                    {
                        return Mathf.Sign(nearestStair.BottomEntryX - transform.position.x);
                    }
                }
            }

            return defaultDirToPlayer;
        }

        protected void SetState(EnemyState newState, bool forceNotify = false)
        {
            if (!forceNotify && currentState == newState) return;
            currentState = newState;
            OnStateChanged?.Invoke(currentState);
        }

        protected void SetFacing(float dirX)
        {
            float normalized = dirX >= 0f ? 1f : -1f;
            if (Mathf.Approximately(facingDirection, normalized)) return;
            facingDirection = normalized;
            OnFacingChanged?.Invoke(facingDirection);
        }

        protected void FaceTowardsPlayer()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return;

            float dx = playerTransform.position.x - transform.position.x;
            if (Mathf.Abs(dx) > 0.05f)
            {
                SetFacing(dx);
            }
        }

        protected LayerMask GetGroundLayer()
        {
            if (groundLayer.value == 0)
            {
                int gLayer = LayerMask.NameToLayer("Ground");
                groundLayer = gLayer != -1 ? (1 << gLayer) : (1 << LayerMask.NameToLayer("Default"));
            }
            return groundLayer;
        }

        public bool HasGroundAhead(float dirX, float forwardOffset = 0.45f, float downCheckDist = 0.9f)
        {
            float halfWidth = bodyCollider != null ? bodyCollider.size.x * 0.5f : 0.35f;
            float checkDistX = Mathf.Max(forwardOffset, halfWidth + 0.1f);
            Vector2 origin = (Vector2)transform.position + new Vector2(Mathf.Sign(dirX) * checkDistX, 0.2f);
            RaycastHit2D hit = Physics2D.Raycast(origin, Vector2.down, downCheckDist, GetGroundLayer());
            if (hit.collider != null)
            {
                if (bodyCollider != null && Physics2D.GetIgnoreCollision(bodyCollider, hit.collider))
                {
                    return false;
                }
                return true;
            }

            // 계단 등판 중인 경우 바닥 결손(절벽)으로 간주하지 않음
            if (isClimbingStairs) return true;

            return false;
        }

        public bool HasWallAhead(float dirX, float forwardDist = 0.5f)
        {
            float halfWidth = bodyCollider != null ? bodyCollider.size.x * 0.5f : 0.35f;
            float checkDistX = halfWidth + forwardDist;
            Vector2 origin = (Vector2)transform.position + new Vector2(0f, 0.6f);
            RaycastHit2D hit = Physics2D.Raycast(origin, new Vector2(Mathf.Sign(dirX), 0f), checkDistX, GetGroundLayer());
            if (hit.collider == null) return false;

            // 계단 경사면 콜라이더 및 One-Way 관통 발판은 벽으로 간주하지 않음
            if (hit.collider.GetComponent<CROW.Environment.StairPlatform>() != null)
            {
                return false;
            }
            if (hit.collider.usedByEffector)
            {
                return false;
            }

            return true;
        }

        public float GetHorizontalDistanceToPlayer()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return float.MaxValue;
            return Mathf.Abs(playerTransform.position.x - transform.position.x);
        }

        public float GetDirectionToPlayer()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return FacingDirection;
            float dx = playerTransform.position.x - transform.position.x;
            return dx >= 0f ? 1f : -1f;
        }

        public bool CanSeePlayer(float frontRange, float backRange, float maxVerticalDelta = 2.2f)
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return false;

            float dx = playerTransform.position.x - transform.position.x;
            float dy = Mathf.Abs(playerTransform.position.y - transform.position.y);

            // 플레이어가 2층이나 계단 위에 있을 때 시야 유지를 위해 수직 범위 확장
            float effectiveVerticalLimit = maxVerticalDelta;
            if (playerTransform.position.y > transform.position.y + 0.4f)
            {
                effectiveVerticalLimit = Mathf.Max(effectiveVerticalLimit, 4.0f);
            }

            if (dy > effectiveVerticalLimit) return false;

            bool isFacingPlayer = (dx >= 0f && FacingDirection >= 0f) || (dx < 0f && FacingDirection < 0f);
            float dist = Mathf.Abs(dx);
            return isFacingPlayer ? (dist <= frontRange) : (dist <= backRange);
        }

        protected void NotifyArmorState(bool hasArmor)
        {
            OnArmorStateChanged?.Invoke(hasArmor);
        }

        protected void FindPlayerIfNeeded()
        {
            if (playerTransform != null) return;

            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null)
            {
                playerTransform = playerObj.transform;
                return;
            }

            PlayerMovement pm = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
            if (pm != null)
            {
                playerTransform = pm.transform;
            }
        }

        public Vector3 GetSafeSpawnPosition()
        {
            return new Vector3(spawnPosition.x, Mathf.Max(spawnPosition.y, 0.04f), spawnPosition.z);
        }

        protected void ResetBasePhysicsAndPosition()
        {
            StopAllCoroutines();

            if (knockbackReceiver != null)
            {
                knockbackReceiver.ClearKnockback();
            }

            Vector3 safePos = GetSafeSpawnPosition();
            transform.position = safePos;
            if (rb != null)
            {
                rb.simulated = true;
                rb.position = safePos;
                rb.linearVelocity = Vector2.zero;
            }

            if (bodyCollider != null)
            {
                // 플레이어 본체와의 충돌 무시를 명시적으로 보장하여 리스폰 겹침 시 밀침/끼임 완전 방지
                FindPlayerIfNeeded();
                if (playerTransform != null)
                {
                    Collider2D pCol = playerTransform.GetComponent<Collider2D>();
                    if (pCol != null)
                    {
                        Physics2D.IgnoreCollision(bodyCollider, pCol, true);
                    }
                }
                bodyCollider.enabled = true;
            }

            if (hurtboxObject != null)
            {
                hurtboxObject.SetActive(true);
            }

            isClimbingStairs = false;
            activeStair = null;
            UpdateStairCollisions();
        }

        public abstract void ResetEnemy();

        public abstract void TakeDamage(HitInfo hitInfo);
    }
}
