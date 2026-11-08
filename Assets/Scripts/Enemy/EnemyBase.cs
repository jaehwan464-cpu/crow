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

        public static event Action<Vector2, float> OnAlertBroadcast;
        public static event Action<EnemyBase> OnEnemyDiedGlobal;

        public static void BroadcastAlert(Vector2 origin, float radius = 12.0f)
        {
            OnAlertBroadcast?.Invoke(origin, radius);
        }

        public void NotifyEnemyDied()
        {
            OnEnemyDiedGlobal?.Invoke(this);
        }

        protected Rigidbody2D rb;
        protected BoxCollider2D bodyCollider;
        protected KnockbackReceiver knockbackReceiver;
        protected Transform playerTransform;
        [SerializeField] protected Vector3 spawnPosition;
        protected LayerMask groundLayer;
        protected CROW.Environment.StairPlatform[] sceneStairs;
        protected bool isClimbingStairs;
        protected CROW.Environment.StairPlatform activeStair;
        protected float defaultGravityScale = 3.5f;

        private static readonly RaycastHit2D[] s_GroundHitBuffer = new RaycastHit2D[16];
        private static readonly RaycastHit2D[] s_WallHitBuffer = new RaycastHit2D[16];
        private static readonly Collider2D[] s_PlatformBuffer = new Collider2D[16];

        [Header("Target Tracking Settings")]
        [SerializeField] protected float targetMemoryDuration = 3.5f;
        protected float targetMemoryTimer = 0f;
        protected Vector3 lastKnownPlayerPosition;
        protected float stairMountCooldownTimer = 0f;

        [Header("Facing & Patrol Settings")]
        [SerializeField] protected float initialFacingDirection = -1f;

        private EnemyState currentState = EnemyState.Idle;
        private float facingDirection = -1f;

        public OwnerType Owner => OwnerType.Enemy;
        public EnemyState CurrentState => currentState;
        public bool IsDead => currentState == EnemyState.Dead;
        public bool IsClimbingStairs => isClimbingStairs;
        public float FacingDirection => facingDirection;
        public Transform PlayerTransform => playerTransform;
        public float LinearVelocityX => rb != null ? rb.linearVelocity.x : 0f;
        public bool HasActiveTarget => targetMemoryTimer > 0f;

        public bool UpdateTargetMemory(bool seesPlayer)
        {
            if (seesPlayer)
            {
                targetMemoryTimer = targetMemoryDuration;
                if (playerTransform != null) lastKnownPlayerPosition = playerTransform.position;
                return true;
            }

            if (targetMemoryTimer > 0f)
            {
                targetMemoryTimer -= Time.deltaTime;
                return true;
            }

            return false;
        }

        protected void EnsureComponents()
        {
            if (rb == null)
            {
                rb = GetComponent<Rigidbody2D>();
                if (rb != null) defaultGravityScale = rb.gravityScale;
            }
            if (bodyCollider == null) bodyCollider = GetComponent<BoxCollider2D>();
            if (knockbackReceiver == null) knockbackReceiver = GetComponent<KnockbackReceiver>();
        }

        protected virtual void Awake()
        {
            EnsureComponents();
            facingDirection = initialFacingDirection;

            spawnPosition = transform.position;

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

            if (hurtboxObject != null)
            {
                hurtboxObject.SetActive(true);
                var hCol = hurtboxObject.GetComponent<Collider2D>();
                if (hCol != null) hCol.enabled = true;
            }

            OnAlertBroadcast += HandleAlertBroadcast;
        }

        protected virtual void OnDestroy()
        {
            OnAlertBroadcast -= HandleAlertBroadcast;
        }

        protected virtual void HandleAlertBroadcast(Vector2 origin, float radius)
        {
            if (IsDead || !gameObject.activeInHierarchy) return;
            float distSqr = ((Vector2)transform.position - origin).sqrMagnitude;
            if (distSqr <= radius * radius)
            {
                targetMemoryTimer = Mathf.Max(targetMemoryTimer, 4.0f);
                if (playerTransform != null) lastKnownPlayerPosition = playerTransform.position;
                if (currentState == EnemyState.Idle || currentState == EnemyState.Patrol)
                {
                    FaceTowardsPlayer();
                    SetState(EnemyState.Chase);
                }
            }
        }

        protected virtual void Start()
        {
            if (hurtboxObject != null)
            {
                hurtboxObject.SetActive(true);
                var hCol = hurtboxObject.GetComponent<Collider2D>();
                if (hCol != null) hCol.enabled = true;
            }
            CacheStairs();
            UpdateStairCollisions();
            FindPlayerIfNeeded();
            SetFacing(initialFacingDirection);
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
                sceneStairs = CROW.Environment.StairPlatform.GetCachedStairs();
                if (sceneStairs == null || sceneStairs.Length == 0)
                {
                    sceneStairs = UnityEngine.Object.FindObjectsByType<CROW.Environment.StairPlatform>(FindObjectsSortMode.None);
                }
            }
        }

        public void UpdateStairCollisions()
        {
            EnsureComponents();
            BoxCollider2D col = bodyCollider;
            if (col == null) return;
            CacheStairs();
            if (sceneStairs == null || sceneStairs.Length == 0) return;

            Vector2 feetPos = transform.position;
            float halfWidth = col.size.x * 0.5f;

            if (stairMountCooldownTimer > 0f)
            {
                stairMountCooldownTimer -= Time.deltaTime;
            }

            FindPlayerIfNeeded();
            bool hasTarget = (currentState == EnemyState.Chase) || (targetMemoryTimer > 0f);
            bool playerIsHigher = playerTransform != null && (playerTransform.position.y > feetPos.y + 0.35f);
            bool playerIsLower = playerTransform != null && (playerTransform.position.y < feetPos.y - 0.35f);
            bool shouldTryClimb = (playerIsHigher || isClimbingStairs) && hasTarget;

            if (activeStair == null)
            {
                if (stairMountCooldownTimer > 0f) return;

                for (int i = 0; i < sceneStairs.Length; i++)
                {
                    var stair = sceneStairs[i];
                    if (stair == null || stair.StairCollider == null) continue;

                    float ascendDir = stair.AscendDirectionX;
                    Bounds sBounds = stair.StairCollider.bounds;
                    float topEntryX = ascendDir > 0f ? sBounds.max.x : sBounds.min.x;

                    // 1) 아래에서 위로 탑승
                    bool nearBottomEntry = stair.IsNearBottomEntry(feetPos, ascendDir);
                    if (shouldTryClimb && nearBottomEntry)
                    {
                        isClimbingStairs = true;
                        activeStair = stair;

                        // 계단 표면 위로 즉시 스냅 (계단 밑에 파묻히거나 매달리는 현상 원천 차단)
                        float surfaceY = stair.GetSurfaceYAt(transform.position.x);
                        if (transform.position.y < surfaceY)
                        {
                            transform.position = new Vector3(transform.position.x, surfaceY, transform.position.z);
                            if (rb != null) rb.position = transform.position;
                        }
                        break;
                    }

                    // 2) 위에서 아래로 탑승 (플레이어가 아래층에 있고 적이 상단 진입구 근처일 때)
                    bool nearTopEntry = Mathf.Abs(feetPos.x - topEntryX) <= 1.5f && Mathf.Abs(feetPos.y - stair.TopY) <= 0.6f;
                    if (playerIsLower && nearTopEntry && hasTarget)
                    {
                        isClimbingStairs = true;
                        activeStair = stair;
                        float surfaceY = stair.GetSurfaceYAt(transform.position.x);
                        if (transform.position.y < surfaceY)
                        {
                            transform.position = new Vector3(transform.position.x, surfaceY, transform.position.z);
                            if (rb != null) rb.position = transform.position;
                        }
                        break;
                    }
                }
            }
            else
            {
                Bounds sBounds = activeStair.StairCollider.bounds;
                float ascendDir = activeStair.AscendDirectionX;
                float topEntryX = ascendDir > 0f ? sBounds.max.x : sBounds.min.x;
                float bottomEntryX = activeStair.BottomEntryX;

                float leadEdgeX = feetPos.x + ascendDir * halfWidth;
                float backEdgeX = feetPos.x - ascendDir * halfWidth;
                float vx = rb != null ? rb.linearVelocity.x : 0f;

                // 1) 상단 착지 판정 (위로 등판 중이고 상단에 도달한 경우)
                bool movingUp = vx * ascendDir >= -0.05f;
                bool reachedTop = movingUp && (feetPos.y >= activeStair.TopY - 0.25f) && ((leadEdgeX - topEntryX) * ascendDir >= -0.1f);

                // 2) 하단 착지 판정 (아래로 하강 중이고 하단 입구에 도달한 경우)
                bool movingDown = vx * ascendDir <= 0.05f;
                bool reachedBottom = movingDown && (feetPos.y <= activeStair.BottomY + 0.15f) && ((backEdgeX - bottomEntryX) * ascendDir <= 0.1f);

                bool horizontallyInStair = (feetPos.x >= sBounds.min.x - 0.6f && feetPos.x <= sBounds.max.x + 0.6f);

                // 상단 착지 완료 처리: 2층/3층 바닥면 위로 안전하게 착지 및 중력/수직속도 복구
                if (reachedTop)
                {
                    float dismountX = topEntryX + ascendDir * (halfWidth + 0.15f);
                    transform.position = new Vector3(dismountX, activeStair.TopY + 0.04f, transform.position.z);
                    if (rb != null)
                    {
                        rb.position = transform.position;
                        rb.linearVelocity = new Vector2(rb.linearVelocity.x, 0f);
                        rb.gravityScale = defaultGravityScale;
                    }
                    isClimbingStairs = false;
                    activeStair = null;
                    stairMountCooldownTimer = 0.4f;
                }
                // 하단 착지 완료 처리: 1층 바닥면 위로 안전하게 착지 및 중력/수직속도 복구
                else if (reachedBottom)
                {
                    float dismountX = bottomEntryX - ascendDir * (halfWidth + 0.15f);
                    transform.position = new Vector3(dismountX, activeStair.BottomY + 0.04f, transform.position.z);
                    if (rb != null)
                    {
                        rb.position = transform.position;
                        rb.linearVelocity = new Vector2(rb.linearVelocity.x, 0f);
                        rb.gravityScale = defaultGravityScale;
                    }
                    isClimbingStairs = false;
                    activeStair = null;
                    stairMountCooldownTimer = 0.4f;
                }
                else if (!horizontallyInStair && !activeStair.IsNearBottomEntry(feetPos, ascendDir))
                {
                    if (rb != null)
                    {
                        rb.gravityScale = defaultGravityScale;
                        rb.linearVelocity = new Vector2(rb.linearVelocity.x, 0f);
                    }
                    isClimbingStairs = false;
                    activeStair = null;
                    stairMountCooldownTimer = 0.3f;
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

            // 4) 상단 착지 바닥(Floor 슬래브) 모서리 및 One-Way 관통 발판 걸림 방지
            // 계단 등판 중 적의 발 높이가 아직 바닥 상단면에 도달하지 않았으면 충돌 일시 무시하여 수직 벽면 끼임 완전 차단
            Vector2 scanSize = new Vector2(col.size.x + 3.0f, col.size.y + 2.5f);
            int platCount = Physics2D.OverlapBoxNonAlloc(transform.position, scanSize, 0f, s_PlatformBuffer, GetGroundLayer());
            for (int p = 0; p < platCount; p++)
            {
                var plat = s_PlatformBuffer[p];
                if (plat == null || plat == col || plat.isTrigger) continue;
                if (!CROW.Environment.StairPlatform.IsStairCollider(plat))
                {
                    bool belowPlatformTop = isClimbingStairs && (feetPos.y < plat.bounds.max.y - 0.05f);
                    Physics2D.IgnoreCollision(col, plat, belowPlatformTop);
                }
            }
        }

        public void ApplyMovementPhysics(float targetVx)
        {
            EnsureComponents();
            if (rb == null) return;
            if (knockbackReceiver != null && knockbackReceiver.IsKnockedBack) return;

            if (isClimbingStairs && activeStair != null)
            {
                float ascendDir = activeStair.AscendDirectionX;
                float currentVx = targetVx;

                // 30도 경사면 탄젠트 비율: tan(30°) ≈ 0.577350269f
                // currentVx 부호에 따라 올라갈 때는 targetVy > 0, 내려갈 때는 targetVy < 0으로 양방향 등판/하강 자연 지원
                float slopeRatio = ascendDir * 0.577350269f;
                float targetVy = currentVx * slopeRatio;

                // 계단 표면 높이 추종 (스프링 P-Controller 속도 보정으로 물리 스냅 떨림 0% 달성)
                float surfaceY = activeStair.GetSurfaceYAt(transform.position.x);
                float yError = surfaceY - transform.position.y;

                // 극심한 관통(0.35m 초과) 시에만 안전 스냅, 평상시에는 속도 보정만으로 부드럽게 흡수하여 화면 진동/지터링 원천 제거
                if (yError > 0.35f || yError < -0.45f)
                {
                    transform.position = new Vector3(transform.position.x, surfaceY, transform.position.z);
                    rb.position = transform.position;
                    yError = 0f;
                }

                rb.gravityScale = 0f;
                rb.linearVelocity = new Vector2(currentVx, targetVy + yError * 12.0f);
            }
            else
            {
                rb.gravityScale = defaultGravityScale;
                rb.linearVelocity = new Vector2(targetVx, rb.linearVelocity.y);
            }
        }

        public float GetChaseMoveDirectionX(float defaultDirToPlayer)
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return FacingDirection;

            float dy = playerTransform.position.y - transform.position.y;
            float dx = playerTransform.position.x - transform.position.x;

            if (activeStair != null && isClimbingStairs)
            {
                float ascendDir = activeStair.AscendDirectionX;

                // 1) 플레이어가 적보다 명확히 아래에 있는 경우 -> 즉시 뒤돌아 계단 하강!
                if (dy < -0.35f)
                {
                    return -ascendDir;
                }
                // 2) 플레이어가 적보다 명확히 위에 있는 경우 -> 계단 지속 상승!
                else if (dy > 0.35f)
                {
                    return ascendDir;
                }
                // 3) 높이 차이가 0.35m 이내로 좁혀진 경우 (계단 상단/하단 출구 도달 또는 층간 진입):
                else
                {
                    // 하단 출구 근처(발 높이가 BottomY + 0.6m 이내)라면, 1층 바닥으로의 완전한 탈출을 위해 하강 지속(-ascendDir)
                    if (transform.position.y <= activeStair.BottomY + 0.6f)
                    {
                        return -ascendDir;
                    }
                    // 상단 출구 근처(발 높이가 TopY - 0.6m 이상)라면, 2층/3층 바닥으로의 완전한 안착을 위해 등판 지속(ascendDir)
                    else if (transform.position.y >= activeStair.TopY - 0.6f)
                    {
                        return ascendDir;
                    }
                    // 그 외 계단 중턱에서 플레이어와 높이가 겹쳤을 때는 기존 진행 모멘텀 유지
                    else
                    {
                        float vx = rb != null ? rb.linearVelocity.x : 0f;
                        return (vx * ascendDir >= -0.05f) ? ascendDir : -ascendDir;
                    }
                }
            }

            CacheStairs();
            if (sceneStairs != null && sceneStairs.Length > 0 && playerTransform != null)
            {
                bool playerOnUpperLevel = dy > 0.5f;
                bool playerOnLowerLevel = dy < -0.5f;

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

                    if (nearestStair != null)
                    {
                        if (minEntryDist > 0.35f)
                        {
                            return Mathf.Sign(nearestStair.BottomEntryX - transform.position.x);
                        }
                        else
                        {
                            // 계단 입구에 다다랐으면 계단 등판 방향으로 전진하여 탑승 유도
                            return nearestStair.AscendDirectionX;
                        }
                    }
                }
                else if (playerOnLowerLevel)
                {
                    CROW.Environment.StairPlatform nearestStair = null;
                    float minEntryDist = float.MaxValue;

                    for (int i = 0; i < sceneStairs.Length; i++)
                    {
                        var stair = sceneStairs[i];
                        if (stair == null || stair.StairCollider == null) continue;

                        // 상단 진입구 탐색
                        if (Mathf.Abs(transform.position.y - stair.TopY) <= 1.2f)
                        {
                            float topEntryX = stair.AscendDirectionX > 0f ? stair.StairCollider.bounds.max.x : stair.StairCollider.bounds.min.x;
                            float dist = Mathf.Abs(transform.position.x - topEntryX);
                            if (dist < minEntryDist)
                            {
                                minEntryDist = dist;
                                nearestStair = stair;
                            }
                        }
                    }

                    if (nearestStair != null)
                    {
                        float topEntryX = nearestStair.AscendDirectionX > 0f ? nearestStair.StairCollider.bounds.max.x : nearestStair.StairCollider.bounds.min.x;
                        if (minEntryDist > 0.35f)
                        {
                            return Mathf.Sign(topEntryX - transform.position.x);
                        }
                        else
                        {
                            // 상단 입구에 다다랐으면 계단 하강 방향으로 전진하여 탑승 유도
                            return -nearestStair.AscendDirectionX;
                        }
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
            EnsureComponents();

            // 계단 등판/하강 중에는 경사면 및 착지 슬래브를 따라 이동하므로 항상 전진 보장
            if (isClimbingStairs) return true;

            float halfWidth = bodyCollider != null ? bodyCollider.size.x * 0.5f : 0.35f;
            float checkDistX = Mathf.Max(forwardOffset, halfWidth + 0.1f);
            Vector2 origin = (Vector2)transform.position + new Vector2(Mathf.Sign(dirX) * checkDistX, 0.2f);
            int hitCount = Physics2D.RaycastNonAlloc(origin, Vector2.down, s_GroundHitBuffer, downCheckDist, GetGroundLayer());
            for (int i = 0; i < hitCount; i++)
            {
                var hit = s_GroundHitBuffer[i];
                if (hit.collider == null || hit.collider.isTrigger) continue;
                if (bodyCollider != null && hit.collider == bodyCollider) continue;

                // 충돌 무시(IgnoreCollision) 중인 콜라이더(예: 탑승하지 않고 아래로 통과하는 계단 경사면)는
                // 허공 취급하고 그 아래의 실제 평지 바닥을 계속 탐색
                if (bodyCollider != null && Physics2D.GetIgnoreCollision(bodyCollider, hit.collider))
                {
                    continue;
                }

                // 실제로 딛고 설 수 있는 유효 바닥 검출 완료
                return true;
            }

            return false;
        }

        public bool HasWallAhead(float dirX, float forwardDist = 0.5f)
        {
            if (isClimbingStairs) return false; // 계단 등판 중에는 정면 벽 체크 무시 (상단 착지 슬래브 오감지 방지)

            EnsureComponents();
            float halfWidth = bodyCollider != null ? bodyCollider.size.x * 0.5f : 0.35f;
            float checkDistX = halfWidth + forwardDist;
            Vector2 origin = (Vector2)transform.position + new Vector2(0f, 0.6f);
            int hitCount = Physics2D.RaycastNonAlloc(origin, new Vector2(Mathf.Sign(dirX), 0f), s_WallHitBuffer, checkDistX, GetGroundLayer());
            for (int i = 0; i < hitCount; i++)
            {
                var hit = s_WallHitBuffer[i];
                if (hit.collider == null || hit.collider.isTrigger) continue;
                if (bodyCollider != null && hit.collider == bodyCollider) continue;
                if (bodyCollider != null && Physics2D.GetIgnoreCollision(bodyCollider, hit.collider)) continue;

                // 계단 경사면 콜라이더 및 One-Way 관통 발판은 벽으로 간주하지 않음
                if (CROW.Environment.StairPlatform.IsStairCollider(hit.collider)) continue;
                if (hit.collider.usedByEffector) continue;

                return true;
            }

            return false;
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

            // 경계(추격/타깃기억/계단) 상태일 때만 시야 범위를 전방위 및 층간(상하 5.0m)으로 대폭 확장
            float effectiveVerticalLimit = maxVerticalDelta;
            float effectiveFrontRange = frontRange;
            float effectiveBackRange = backRange;

            bool isAlert = (currentState == EnemyState.Chase) || (targetMemoryTimer > 0f) || isClimbingStairs;
            if (isAlert)
            {
                effectiveVerticalLimit = Mathf.Max(effectiveVerticalLimit, 5.0f);
                effectiveFrontRange = Mathf.Max(effectiveFrontRange, 14.0f);
                effectiveBackRange = Mathf.Max(effectiveBackRange, 8.0f); // 어그로 상태에서는 뒤통수 시야도 8m로 확장
            }

            if (dy > effectiveVerticalLimit) return false;

            bool isFacingPlayer = (dx >= 0f && FacingDirection >= 0f) || (dx < 0f && FacingDirection < 0f);
            float dist = Mathf.Abs(dx);
            return isFacingPlayer ? (dist <= effectiveFrontRange) : (dist <= effectiveBackRange);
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
            if (spawnPosition == Vector3.zero)
            {
                spawnPosition = transform.position;
            }
            return new Vector3(spawnPosition.x, Mathf.Max(spawnPosition.y, 0.04f), spawnPosition.z);
        }

        protected void ResetBasePhysicsAndPosition()
        {
            EnsureComponents();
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
                rb.gravityScale = defaultGravityScale;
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

            Physics2D.SyncTransforms();

            if (hurtboxObject != null)
            {
                hurtboxObject.SetActive(true);
                var hCol = hurtboxObject.GetComponent<Collider2D>();
                if (hCol != null) hCol.enabled = true;
            }

            isClimbingStairs = false;
            activeStair = null;
            targetMemoryTimer = 0f;
            UpdateStairCollisions();

            var vf = GetComponent<EnemyVisualFeedback>();
            if (vf != null)
            {
                vf.ResetVisualState();
            }
        }

        public abstract void ResetEnemy();

        public abstract void TakeDamage(HitInfo hitInfo);
    }
}
