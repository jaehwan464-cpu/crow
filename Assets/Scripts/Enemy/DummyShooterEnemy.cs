using System.Collections;
using UnityEngine;
using CROW.Combat;

namespace CROW.Enemy
{
    public class DummyShooterEnemy : EnemyBase
    {
        [Header("Shooter Settings")]
        [SerializeField] private float fireInterval = 3.0f;
        [SerializeField] private float windupDuration = 0.30f;
        [SerializeField] private float projectileSpeed = 14.0f;
        [SerializeField] private float respawnDelay = 2.0f;
        [SerializeField] private Projectile projectilePrefab;
        [SerializeField] private Transform muzzleTransform;
        private static readonly RaycastHit2D[] s_LosHitBuffer = new RaycastHit2D[16];

        [Header("Movement & Sensing Settings")]
        [SerializeField] private float patrolSpeed = 1.6f;
        [SerializeField] private float advanceSpeed = 2.8f;
        [SerializeField] private float retreatSpeed = 3.2f;
        [SerializeField] private float patrolRadius = 2.0f;
        [SerializeField] private float detectRangeFront = 11.0f;
        [SerializeField] private float detectRangeBack = 3.0f;
        [SerializeField] private float preferredRangeMin = 3.4f;
        [SerializeField] private float preferredRangeMax = 7.0f;

        private Coroutine activeFireRoutine;
        private float fireTimer;
        private float stunTimer;
        private float patrolWaitTimer;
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

            fireTimer = 1.5f;
        }

        private void OnEnable()
        {
            if (knockbackReceiver != null)
            {
                knockbackReceiver.OnWallSplat += HandleWallSplat;
            }
        }

        private void OnDisable()
        {
            if (knockbackReceiver != null)
            {
                knockbackReceiver.OnWallSplat -= HandleWallSplat;
            }
        }

        private void Update()
        {
            if (IsDead)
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

            bool seesPlayer = CanSeePlayer(detectRangeFront, detectRangeBack);
            bool hasTarget = UpdateTargetMemory(seesPlayer);

            if (hasTarget || isClimbingStairs)
            {
                float dist = GetHorizontalDistanceToPlayer();
                float dirToPlayer = GetDirectionToPlayer();
                float advanceDir = GetChaseMoveDirectionX(dirToPlayer);

                float verticalDelta = playerTransform != null ? Mathf.Abs(playerTransform.position.y - transform.position.y) : 0f;
                bool differentFloor = verticalDelta > 1.2f;
                bool hasClearShot = HasClearLineOfFire();

                // 계단 등판 중이거나 층간 이동 중일 때는 이동 진행 방향 주시 (문워크 방지)
                float facing = (isClimbingStairs || differentFloor) ? advanceDir : dirToPlayer;
                SetFacing(facing);

                if (isClimbingStairs || differentFloor)
                {
                    // 계단 등판 중이거나 플레이어와 층이 다를 때: 사격/카이팅 대신 계단 및 목표 층으로 지속 이동
                    SetState(EnemyState.Chase);
                    targetVelocityX = advanceDir * advanceSpeed;
                }
                else if (!hasClearShot)
                {
                    // 사선이 계단 경사면이나 장애물로 가로막힌 경우: 헛총을 쏘지 않고 사선 확보 위치로 전진
                    SetState(EnemyState.Chase);
                    if (HasGroundAhead(advanceDir) && !HasWallAhead(advanceDir))
                    {
                        targetVelocityX = advanceDir * advanceSpeed;
                    }
                    else
                    {
                        targetVelocityX = 0f;
                    }
                }
                else if (dist < preferredRangeMin)
                {
                    // 1) 너무 근접: 위험 감지 후 뒤로 후퇴(Kiting)
                    float retreatDir = -dirToPlayer;
                    if (HasGroundAhead(retreatDir) && !HasWallAhead(retreatDir))
                    {
                        targetVelocityX = retreatDir * retreatSpeed;
                        SetState(EnemyState.Chase);
                    }
                    else
                    {
                        // 뒤가 막혔을 때 배수진 사격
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
                else if (dist > preferredRangeMax)
                {
                    // 2) 너무 멂: 사격 유효 거리 확보를 위해 전진
                    SetState(EnemyState.Chase);
                    advanceDir = GetChaseMoveDirectionX(dirToPlayer);
                    if (HasGroundAhead(advanceDir) && !HasWallAhead(advanceDir))
                    {
                        targetVelocityX = advanceDir * advanceSpeed;
                    }
                    else
                    {
                        targetVelocityX = 0f;
                    }
                }
                else
                {
                    // 3) 적정 사격 거리 (3.4m ~ 7.0m): 제자리 정지 후 사격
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
            if (IsDead) return;

            UpdateStairCollisions();
            ApplyMovementPhysics(targetVelocityX);
        }

        public bool HasClearLineOfFire()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return false;

            Vector2 spawnPos = muzzleTransform != null
                ? (Vector2)muzzleTransform.position
                : (Vector2)transform.position + new Vector2(FacingDirection * 0.52f, 0.75f);

            Vector2 targetPos = (Vector2)playerTransform.position + Vector2.up * 0.7f;
            Vector2 dir = targetPos - spawnPos;
            float dist = dir.magnitude;
            if (dist < 0.2f) return true;

            int hitCount = Physics2D.RaycastNonAlloc(spawnPos, dir.normalized, s_LosHitBuffer, dist, GetGroundLayer());
            for (int i = 0; i < hitCount; i++)
            {
                var hit = s_LosHitBuffer[i];
                if (hit.collider == null || hit.collider.isTrigger) continue;
                if (bodyCollider != null && hit.collider == bodyCollider) continue;

                // 머즐 바로 앞 미세 경계 오차 무시
                if (hit.distance < 0.15f) continue;

                // 계단 경사면, 지형 슬래브, 벽 등 장애물에 사선이 가로막힘
                return false;
            }

            return true;
        }

        private IEnumerator FireSequenceRoutine()
        {
            isFiringSequence = true;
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
            SetState(EnemyState.Attack);
            FireProjectileAtPlayer();

            float recovery = 0.16f;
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

            if (hurtboxObject != null) hurtboxObject.SetActive(false);
            if (bodyCollider != null) bodyCollider.enabled = false;
            if (knockbackReceiver != null) knockbackReceiver.ClearKnockback();

            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
                rb.simulated = false;
            }

            SetState(EnemyState.Dead);

            Color sparkColor = hitInfo.AttackType == AttackType.Projectile
                ? new Color(0f, 1f, 1f, 1f)
                : new Color(0.68f, 0.28f, 0.95f, 1f);

            Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * 0.68f, sparkColor, 0.95f, 0.2f);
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
            fireTimer = 1.0f;
        }

        public override void ResetEnemy()
        {
            ResetBasePhysicsAndPosition();
            activeFireRoutine = null;
            isFiringSequence = false;
            stunTimer = 0f;
            fireTimer = 1.5f;
            targetVelocityX = 0f;
            patrolWaitTimer = 0f;
            patrolDir = 1f;

            FaceTowardsPlayer();
            SetState(EnemyState.Idle, true);
        }
    }
}
