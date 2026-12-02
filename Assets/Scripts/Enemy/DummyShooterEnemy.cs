using System.Collections;
using UnityEngine;
using CROW.Combat;

namespace CROW.Enemy
{
    public class DummyShooterEnemy : EnemyBase
    {
        [Header("Shooter Settings")]
        [SerializeField] private float fireInterval = 1.15f;
        [SerializeField] private float windupDuration = 0.17f;
        [SerializeField] private float projectileSpeed = 16.5f;
        [SerializeField] private float respawnDelay = 2.0f;
        [SerializeField] private Projectile projectilePrefab;
        [SerializeField] private Transform muzzleTransform;

        [Header("Movement & Sensing Settings")]
        [SerializeField] private float patrolSpeed = 2.0f;
        [SerializeField] private float advanceSpeed = 8.0f;
        [SerializeField] private float retreatSpeed = 8.0f;
        [SerializeField] private float patrolRadius = 2.0f;
        [SerializeField] private float detectRangeFront = 11.0f;
        [SerializeField] private float detectRangeBack = 3.0f;
        [SerializeField] private float preferredRangeMin = 3.4f;
        [SerializeField] private float preferredRangeMax = 7.0f;

        private Coroutine activeFireRoutine;
        private float fireTimer;
        private float stunTimer;
        private float maxStunDuration;
        private float patrolWaitTimer;

        public override float GroggyNormalizedRemaining => stunTimer > 0f
            ? Mathf.Clamp01(stunTimer / Mathf.Max(0.01f, maxStunDuration))
            : 0f;
        private float patrolDir = 1f;
        private float targetVelocityX;
        private bool isFiringSequence;

        protected override void Awake()
        {
            base.Awake();

            if (muzzleTransform == null)
            {
                muzzleTransform = transform.Find("Muzzle");
            }

            fireTimer = 0f;
        }

        private void OnEnable()
        {
            if (knockbackReceiver != null)
            {
                knockbackReceiver.OnWallSplat += HandleWallSplat;
            }
        }

        protected override void OnDisable()
        {
            if (knockbackReceiver != null)
            {
                base.OnDisable();
                knockbackReceiver.OnWallSplat -= HandleWallSplat;
            }
        }

        private void Update()
        {
            if (IsDead || IsUsingStairDoor)
            {
                targetVelocityX = 0f;
                return;
            }

            if (stunTimer > 0f)
            {
                targetVelocityX = 0f;
                stunTimer -= Time.deltaTime;
                if (stunTimer <= 0f)
                {
                    stunTimer = 0f;
                    FaceTowardsPlayer();
                    SetState(EnemyState.Idle);
                }
                return;
            }

            if (isFiringSequence)
            {
                targetVelocityX = 0f;
                return;
            }

            if (fireTimer > 0f)
            {
                fireTimer -= Time.deltaTime;
            }

            if (TickSleepOnLockedFloor())
            {
                targetVelocityX = 0f;
                SetState(EnemyState.Idle);
                return;
            }

            bool seesPlayer = CanSeePlayer(detectRangeFront, detectRangeBack);
            bool hasTarget = UpdateTargetMemory(seesPlayer);

            if (hasTarget || isClimbingStairs)
            {
                float dirToPlayer = GetDirectionToPlayer();
                bool differentFloor = IsOnDifferentNavigationZone();
                float horizDist = GetHorizontalDistanceToPlayer();

                Vector2 targetCenter = playerTransform != null
                    ? (Vector2)playerTransform.position + Vector2.up * 0.7f
                    : (Vector2)transform.position + new Vector2(dirToPlayer * 5f, 0.7f);
                Vector2 aimMuzzlePos = GetMuzzlePositionForDirection(dirToPlayer);
                bool hasClearShot = HasClearLineOfFireTo(aimMuzzlePos, targetCenter, 0.16f);
                float dist2D = playerTransform != null ? Vector2.Distance(aimMuzzlePos, targetCenter) : horizDist;
                bool inShootRange = differentFloor ? (dist2D <= preferredRangeMax + 1.8f) : (horizDist <= preferredRangeMax);

                if (IsMidAirOrDoorTraversal || !hasClearShot || !inShootRange)
                {
                    // 점프/하강/계단문 이동 중이거나 고체 바닥·벽에 사선이 막혔거나 사거리 밖이면 경로 이동
                    float advanceDir = GetChaseMoveDirectionX(dirToPlayer);
                    SetFacing(advanceDir);
                    SetState(EnemyState.Chase);
                    if (IsMidVerticalTraversal || differentFloor || (HasGroundAhead(advanceDir) && !HasWallAhead(advanceDir)))
                    {
                        targetVelocityX = advanceDir * advanceSpeed;
                    }
                    else
                    {
                        targetVelocityX = 0f;
                    }
                }
                else if (!isClimbingStairs && !differentFloor && horizDist < preferredRangeMin)
                {
                    ClearNavigationIntent();
                    // 동일 층 근접: 장전 완료 상태면 즉시 사격, 쿨다운 중일 때만 뒤로 후퇴(Kiting)
                    if (fireTimer <= 0f)
                    {
                        SetFacing(dirToPlayer);
                        targetVelocityX = 0f;
                        fireTimer = fireInterval;
                        activeFireRoutine = StartCoroutine(FireSequenceRoutine());
                    }
                    else
                    {
                        float retreatDir = -dirToPlayer;
                        if (HasGroundAhead(retreatDir) && !HasWallAhead(retreatDir))
                        {
                            SetFacing(retreatDir);
                            targetVelocityX = retreatDir * retreatSpeed;
                            SetState(EnemyState.Chase);
                        }
                        else
                        {
                            SetFacing(dirToPlayer);
                            targetVelocityX = 0f;
                            SetState(EnemyState.Idle);
                        }
                    }
                }
                else
                {
                    ClearNavigationIntent();
                    // 사선 확보 및 사거리 내(다른 층 포함): 제자리 정지 후 사격
                    SetFacing(dirToPlayer);
                    targetVelocityX = 0f;
                    if (fireTimer <= 0f)
                    {
                        fireTimer = fireInterval;
                        activeFireRoutine = StartCoroutine(FireSequenceRoutine());
                    }
                    else
                    {
                        SetState(EnemyState.Idle);
                    }
                }
            }
            else
            {
                if (TryTickWorkingIdle(out targetVelocityX)) return;

                SetState(EnemyState.Patrol);
                if (patrolWaitTimer > 0f)
                {
                    targetVelocityX = 0f;
                    patrolWaitTimer -= Time.deltaTime;
                }
                else
                {
                    float offsetFromSpawn = transform.position.x - spawnPosition.x;
                    if (offsetFromSpawn > patrolRadius && patrolDir > 0f)
                    {
                        patrolDir = -1f;
                        patrolWaitTimer = 1.0f;
                    }
                    else if (offsetFromSpawn < -patrolRadius && patrolDir < 0f)
                    {
                        patrolDir = 1f;
                        patrolWaitTimer = 1.0f;
                    }
                    else if (!HasGroundAhead(patrolDir) || HasWallAhead(patrolDir))
                    {
                        patrolDir = -patrolDir;
                        patrolWaitTimer = 1.0f;
                    }

                    SetFacing(patrolDir);
                    targetVelocityX = patrolDir * patrolSpeed;
                }
            }
        }

        private void FixedUpdate()
        {
            if (IsDead || IsFloorSleeping) return;

            UpdateStairCollisions();
            ApplyMovementPhysics(targetVelocityX);
        }

        private Vector2 GetMuzzlePositionForDirection(float dirSign)
        {
            return (Vector2)transform.position + new Vector2(dirSign * 0.52f, 0.75f);
        }

        public bool HasClearLineOfFire()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return false;

            Vector2 spawnPos = muzzleTransform != null
                ? (Vector2)muzzleTransform.position
                : GetMuzzlePositionForDirection(FacingDirection);
            Vector2 targetPos = (Vector2)playerTransform.position + Vector2.up * 0.7f;
            return HasClearLineOfFireTo(spawnPos, targetPos, 0.16f);
        }

        private IEnumerator FireSequenceRoutine()
        {
            isFiringSequence = true;
            targetVelocityX = 0f;
            if (rb != null && IsGrounded)
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            }
            FaceTowardsPlayer();

            // 1. 사격 전조 (레이저 & 바이저 점멸)
            SetState(EnemyState.Windup);
            float timer = windupDuration;
            while (timer > 0f)
            {
                if (IsDead || stunTimer > 0f)
                {
                    isFiringSequence = false;
                    yield break;
                }

                FaceTowardsPlayer();
                timer -= Time.deltaTime;
                yield return null;
            }

            // 2. 발사 및 총기 반동 (Attack)
            FaceTowardsPlayer();
            SetState(EnemyState.Attack);
            FireProjectileAtPlayer();

            float recovery = 0.12f;
            while (recovery > 0f)
            {
                if (IsDead || stunTimer > 0f)
                {
                    isFiringSequence = false;
                    yield break;
                }

                recovery -= Time.deltaTime;
                yield return null;
            }

            isFiringSequence = false;
            activeFireRoutine = null;

            if (!IsDead && stunTimer <= 0f)
            {
                SetState(EnemyState.Idle);
            }
        }

        /// <summary>
        /// 튜토리얼 연출용으로 플레이어 흉부를 향해 지정 속도의 단일 권총탄을 즉시 발사합니다.
        /// </summary>
        public Projectile FireScriptedTutorialShot(float customSpeed = 12f)
        {
            FindPlayerIfNeeded();
            Vector2 targetPos = playerTransform != null
                ? (Vector2)playerTransform.position + Vector2.up * 0.65f
                : (Vector2)transform.position + new Vector2(-5f, 0.65f);

            float facingDir = targetPos.x >= transform.position.x ? 1f : -1f;
            SetFacing(facingDir);

            if (muzzleTransform != null)
            {
                muzzleTransform.localPosition = new Vector3(facingDir * 0.52f, 0.75f, 0f);
            }

            Vector2 spawnPos = muzzleTransform != null
                ? (Vector2)muzzleTransform.position
                : (Vector2)transform.position + new Vector2(facingDir * 0.52f, 0.75f);

            Vector2 aimDir = (targetPos - spawnPos).normalized;
            if (aimDir.sqrMagnitude < 0.001f)
            {
                aimDir = new Vector2(facingDir, 0f);
            }

            SetState(EnemyState.Attack);
            Projectile instance = SpawnProjectileInstance(spawnPos);
            if (instance != null)
            {
                instance.Initialize(aimDir, OwnerType.Enemy, customSpeed > 0f ? customSpeed : projectileSpeed, transform);
            }
            return instance;
        }

        private void FireProjectileAtPlayer()
        {
            FindPlayerIfNeeded();

            Vector2 targetPos = playerTransform != null
                ? (Vector2)playerTransform.position + Vector2.up * 0.7f
                : (Vector2)transform.position + new Vector2(-5f, 0.7f);

            float facingDir = targetPos.x >= transform.position.x ? 1f : -1f;
            SetFacing(facingDir);

            if (muzzleTransform != null)
            {
                muzzleTransform.localPosition = new Vector3(facingDir * 0.52f, 0.75f, 0f);
            }

            Vector2 spawnPos = muzzleTransform != null
                ? (Vector2)muzzleTransform.position
                : (Vector2)transform.position + new Vector2(facingDir * 0.52f, 0.75f);

            Vector2 aimDir = (targetPos - spawnPos).normalized;
            if (aimDir.sqrMagnitude < 0.001f)
            {
                aimDir = new Vector2(facingDir, 0f);
            }

            BroadcastAlert(spawnPos, 12f);
            Projectile instance = SpawnProjectileInstance(spawnPos);
            if (instance != null)
            {
                instance.Initialize(aimDir, OwnerType.Enemy, projectileSpeed, transform);
            }
        }

        private static readonly System.Collections.Generic.List<Projectile> s_ProceduralProjectilePool = new System.Collections.Generic.List<Projectile>(16);

        private Projectile SpawnProjectileInstance(Vector2 spawnPos)
        {
            for (int i = 0; i < s_ProceduralProjectilePool.Count; i++)
            {
                Projectile p = s_ProceduralProjectilePool[i];
                if (p != null && !p.gameObject.activeSelf)
                {
                    p.transform.position = spawnPos;
                    p.gameObject.SetActive(true);
                    TrailRenderer trCached = p.GetComponent<TrailRenderer>();
                    if (trCached != null) trCached.Clear();
                    return p;
                }
            }

            if (projectilePrefab != null)
            {
                Projectile spawned = Instantiate(projectilePrefab, spawnPos, Quaternion.identity);
                spawned.gameObject.SetActive(true);
                s_ProceduralProjectilePool.Add(spawned);
                return spawned;
            }

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "EnemyProjectile_Runtime";
            Collider col3D = go.GetComponent<Collider>();
            if (col3D != null) Destroy(col3D);

            go.transform.position = spawnPos;
            go.transform.localScale = new Vector3(0.45f, 0.22f, 1f);

            CircleCollider2D cc = go.AddComponent<CircleCollider2D>();
            cc.radius = 0.25f;
            cc.isTrigger = true;

            Rigidbody2D projRb = go.AddComponent<Rigidbody2D>();
            projRb.gravityScale = 0f;

            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh != null)
            {
                Material mat = new Material(sh);
                go.GetComponent<MeshRenderer>().sharedMaterial = mat;
                tr.sharedMaterial = mat;
            }

            Hitbox hb = go.AddComponent<Hitbox>();
            hb.Configure(OwnerType.Enemy, AttackType.Projectile, 7f, transform);

            Projectile created = go.AddComponent<Projectile>();
            s_ProceduralProjectilePool.Add(created);
            return created;
        }

        private void HandleWallSplat(float bonusGroggy, Vector2 impactPoint)
        {
            if (IsDead) return;

            if (activeFireRoutine != null)
            {
                StopCoroutine(activeFireRoutine);
                activeFireRoutine = null;
            }
            isFiringSequence = false;

            stunTimer += bonusGroggy;
            maxStunDuration = Mathf.Max(stunTimer, 0.01f);
            SetState(EnemyState.Groggy);
        }

        public override void TakeDamage(HitInfo hitInfo)
        {
            if (IsDead) return;

            stunTimer = 0f;
            isFiringSequence = false;

            if (activeFireRoutine != null)
            {
                StopCoroutine(activeFireRoutine);
                activeFireRoutine = null;
            }

            ExecuteDeathImpact(hitInfo);

            Color sparkColor = hitInfo.AttackType == AttackType.Projectile
                ? new Color(0f, 1f, 1f, 1f)
                : new Color(0.95f, 0.2f, 0.25f, 1f);

            Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * 0.2f, sparkColor, 0.95f, 0.2f);
            Debug.Log($"[Enemy] {gameObject.name} 처치됨 ({hitInfo.AttackType})");

            BroadcastAlert(transform.position, 12f);
            NotifyEnemyDied();
        }

        private IEnumerator RespawnRoutine()
        {
            yield return CROW.Combat.WaitCache.ForSeconds(respawnDelay);

            ResetBasePhysicsAndPosition();
            activeFireRoutine = null;
            isFiringSequence = false;
            stunTimer = 0f;
            targetVelocityX = 0f;
            patrolWaitTimer = 0.25f;
            patrolDir = 1f;

            FaceTowardsPlayer();
            SetState(EnemyState.Idle, true);
            fireTimer = 0f;
        }

        protected override void OnStairDoorTransitStarted()
        {
            if (activeFireRoutine != null)
            {
                StopCoroutine(activeFireRoutine);
                activeFireRoutine = null;
            }
            isFiringSequence = false;
        }

        public override void ResetEnemy()
        {
            ResetBasePhysicsAndPosition();
            activeFireRoutine = null;
            isFiringSequence = false;
            stunTimer = 0f;
            fireTimer = 0f;
            targetVelocityX = 0f;
            patrolWaitTimer = 0.5f;
            patrolDir = initialFacingDirection >= 0f ? 1f : -1f;

            SetFacing(initialFacingDirection);
            SetState(EnemyState.Idle, true);
        }
    }
}
