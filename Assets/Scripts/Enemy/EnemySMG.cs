using System.Collections;
using UnityEngine;
using CROW.Combat;

namespace CROW.Enemy
{
    public class EnemySMG : EnemyBase
    {
        [Header("SMG Combat Settings")]
        [SerializeField] private float attackRange = 7.0f;
        [SerializeField] private float detectionRange = 10.0f;
        [SerializeField] private int burstCount = 8;
        [SerializeField] private float burstInterval = 0.06f;
        [SerializeField] private float spreadAngle = 8.0f;
        [SerializeField] private float reloadCooldown = 1.05f;
        [SerializeField] private float aimDuration = 0.18f;
        [SerializeField] private float projectileSpeed = 15.0f;
        [SerializeField] private float respawnDelay = 2.0f;
        [SerializeField] private Projectile projectilePrefab;
        [SerializeField] private Transform muzzleTransform;
        private static readonly RaycastHit2D[] s_LosHitBuffer = new RaycastHit2D[16];
        [SerializeField] private LineRenderer aimLaser;

        [Header("Movement & Patrol Settings")]
        [SerializeField] private float patrolSpeed = 1.9f;
        [SerializeField] private float advanceSpeed = 8.0f;
        [SerializeField] private float retreatSpeed = 8.0f;
        [SerializeField] private float patrolRadius = 2.0f;
        [SerializeField] private float detectRangeBack = 3.0f;
        [SerializeField] private float preferredRangeMin = 3.4f;

        [Header("Laser Sight Settings")]
        [SerializeField] private Color laserColor = new Color(1f, 0.2f, 0.2f, 0.95f);
        [SerializeField] private float laserWidth = 0.065f;

        private Coroutine activeAttackRoutine;
        private float stunTimer;
        private float maxStunDuration;
        private float reloadTimer;
        private float patrolWaitTimer;

        public override float GroggyNormalizedRemaining => stunTimer > 0f
            ? Mathf.Clamp01(stunTimer / Mathf.Max(0.01f, maxStunDuration))
            : 0f;
        private float patrolDir = 1f;
        private float targetVelocityX;
        private bool isAttacking;
        private bool isReloading;

        public bool IsAttacking => isAttacking;
        public bool IsReloading => isReloading;
        public float AttackRange => attackRange;
        public float DetectionRange => detectionRange;

        protected override void Awake()
        {
            base.Awake();

            if (muzzleTransform == null)
            {
                muzzleTransform = transform.Find("Muzzle");
            }

            if (aimLaser == null)
            {
                Transform gunT = transform.Find("VisualRoot/Weapon_SMG");
                if (gunT == null) gunT = transform.Find("VisualRoot/Weapon_Gun");
                if (gunT != null)
                {
                    aimLaser = gunT.GetComponent<LineRenderer>();
                }
            }

            if (aimLaser != null)
            {
                aimLaser.enabled = false;
            }

            reloadTimer = 0f; // 사정거리 진입 시 조준(aimDuration) 후 즉시 사격 개시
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
                SetLaserSight(false);
                targetVelocityX = 0f;
                return;
            }

            if (stunTimer > 0f)
            {
                SetLaserSight(false);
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

            if (isAttacking)
            {
                targetVelocityX = 0f;
                return;
            }

            if (reloadTimer > 0f)
            {
                reloadTimer -= Time.deltaTime;
                if (reloadTimer <= 0f)
                {
                    reloadTimer = 0f;
                    if (isReloading)
                    {
                        isReloading = false;
                        SetState(EnemyState.Chase);
                    }
                }
            }
            else if (isReloading)
            {
                isReloading = false;
            }

            if (TickSleepOnLockedFloor())
            {
                SetLaserSight(false);
                targetVelocityX = 0f;
                SetState(EnemyState.Idle);
                return;
            }

            bool seesPlayer = CanSeePlayer(detectionRange, detectRangeBack);
            bool hasTarget = UpdateTargetMemory(seesPlayer);

            if (hasTarget || isClimbingStairs)
            {
                SetLaserSight(false);
                float dirToPlayer = GetDirectionToPlayer();
                bool differentFloor = IsOnDifferentNavigationZone();
                float horizDist = GetHorizontalDistanceToPlayer();

                Vector2 targetCenter = playerTransform != null
                    ? (Vector2)playerTransform.position + Vector2.up * 0.7f
                    : (Vector2)transform.position + new Vector2(dirToPlayer * 5f, 0.7f);
                Vector2 aimMuzzlePos = GetMuzzlePositionForDirection(dirToPlayer);
                bool hasClearShot = HasClearLineOfFireTo(aimMuzzlePos, targetCenter, 0.2f);
                float dist2D = playerTransform != null ? Vector2.Distance(aimMuzzlePos, targetCenter) : horizDist;
                bool inShootRange = differentFloor ? (dist2D <= attackRange + 1.8f) : (horizDist <= attackRange);

                if (!IsMidAirOrDoorTraversal && !isClimbingStairs && !differentFloor && hasClearShot && inShootRange && horizDist < preferredRangeMin)
                {
                    ClearNavigationIntent();
                    bool canSeeNow = CanSeePlayer(detectionRange, detectRangeBack);
                    if (canSeeNow && !isAttacking && !isReloading && reloadTimer <= 0f)
                    {
                        SetFacing(dirToPlayer);
                        targetVelocityX = 0f;
                        activeAttackRoutine = StartCoroutine(FireBurstSequenceRoutine());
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
                else if (isReloading)
                {
                    targetVelocityX = 0f;
                    SetState(EnemyState.Idle);
                }
                else if (IsMidAirOrDoorTraversal || !hasClearShot || !inShootRange)
                {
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
                else
                {
                    ClearNavigationIntent();
                    SetFacing(dirToPlayer);
                    targetVelocityX = 0f;
                    bool canSeeNow = CanSeePlayer(detectionRange, detectRangeBack);
                    if (canSeeNow && !isAttacking && !isReloading && reloadTimer <= 0f)
                    {
                        activeAttackRoutine = StartCoroutine(FireBurstSequenceRoutine());
                    }
                    else
                    {
                        SetState(EnemyState.Idle);
                    }
                }
            }
            else
            {
                SetLaserSight(false);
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

        public bool HasClearLineOfFire()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return false;

            Vector2 spawnPos = GetMuzzlePosition();
            Vector2 targetPos = (Vector2)playerTransform.position + Vector2.up * 0.7f;
            return HasClearLineOfFireTo(spawnPos, targetPos, 0.2f);
        }

        private IEnumerator FireBurstSequenceRoutine()
        {
            isAttacking = true;
            targetVelocityX = 0f;
            if (rb != null && IsGrounded)
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            }
            FaceTowardsPlayer();

            // 1) [조준 전조 - 0.5초]:
            // LineRenderer를 활용하여 총구에서 플레이어를 향해 붉은 반투명 조준선(Laser Sight) 0.5초 표시
            // 플레이어를 정면으로 바라보며 이동 정지
            SetState(EnemyState.Windup);
            SetLaserSight(true);

            float aimTimer = aimDuration;
            while (aimTimer > 0f)
            {
                if (IsDead || stunTimer > 0f)
                {
                    SetLaserSight(false);
                    isAttacking = false;
                    yield break;
                }

                FaceTowardsPlayer();
                UpdateLaserSightPosition();
                aimTimer -= Time.deltaTime;
                yield return null;
            }

            // 2) [고속 연사 및 탄퍼짐 발사]:
            // 조준선 제거 후 기준 조준 방향(baseAimDir)을 고정하고,
            // 0.08초 간격으로 ±spreadAngle 탄퍼짐을 적용하여 탄환 연속 발사
            SetLaserSight(false);
            FaceTowardsPlayer();
            SetState(EnemyState.Attack);

            FindPlayerIfNeeded();
            Vector2 muzzlePos = GetMuzzlePosition();
            Vector2 targetPos = playerTransform != null
                ? (Vector2)playerTransform.position + Vector2.up * 0.7f
                : muzzlePos + new Vector2(FacingDirection * 5f, 0f);

            Vector2 baseAimDir = (targetPos - muzzlePos).normalized;
            if (baseAimDir.sqrMagnitude < 0.001f)
            {
                baseAimDir = new Vector2(FacingDirection, 0f);
            }

            for (int i = 0; i < burstCount; i++)
            {
                if (IsDead || stunTimer > 0f)
                {
                    isAttacking = false;
                    yield break;
                }

                // 탄퍼짐 계산: 기준 방향에 ±spreadAngle 무작위 각도 편차 부여
                float spread = Random.Range(-spreadAngle, spreadAngle);
                Vector2 shotDir = (Quaternion.Euler(0f, 0f, spread) * baseAimDir).normalized;

                if (i == 0) BroadcastAlert(muzzlePos, 12f);
                FireSingleProjectile(shotDir);

                if (i < burstCount - 1)
                {
                    yield return CROW.Combat.WaitCache.ForSeconds(burstInterval);
                }
            }

            // 발사 완료 후 짧은 반동 수습 대기 (약 0.08초)
            yield return CROW.Combat.WaitCache.ForSeconds(0.08f);

            // 3) [재장전 - 2.5초]:
            // 사격 완료 후 2.5초간 재장전 상태(이동 및 공격 불가 딜타임) 유지
            // 재장전 카운트다운은 Update에서 독립적으로 처리
            SetState(EnemyState.Idle);
            isAttacking = false;
            isReloading = true;
            reloadTimer = reloadCooldown;
            activeAttackRoutine = null;
        }

        private void FireSingleProjectile(Vector2 aimDir)
        {
            Vector2 spawnPos = GetMuzzlePosition();

            Projectile instance = SpawnProjectileInstance(spawnPos);
            if (instance != null)
            {
                instance.Initialize(aimDir, OwnerType.Enemy, projectileSpeed, transform);
            }
        }

        private Vector2 GetMuzzlePosition()
        {
            float facing = FacingDirection;
            if (muzzleTransform != null)
            {
                muzzleTransform.localPosition = new Vector3(facing * 0.58f, 0.75f, 0f);
                return muzzleTransform.position;
            }
            return GetMuzzlePositionForDirection(facing);
        }

        private Vector2 GetMuzzlePositionForDirection(float dirSign)
        {
            return (Vector2)transform.position + new Vector2(dirSign * 0.58f, 0.75f);
        }

        private static readonly System.Collections.Generic.List<Projectile> s_ProceduralProjectilePool = new System.Collections.Generic.List<Projectile>(32);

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

        private void SetLaserSight(bool active, bool windupBlink = true)
        {
            if (aimLaser == null) return;

            aimLaser.enabled = active;
            if (active)
            {
                aimLaser.useWorldSpace = true;
                aimLaser.sortingLayerName = "Default";
                aimLaser.sortingOrder = 35;
                aimLaser.positionCount = 2;
                aimLaser.startWidth = windupBlink ? laserWidth : 0.025f;
                aimLaser.endWidth = windupBlink ? laserWidth : 0.015f;
                UpdateLaserSightPosition(windupBlink);
            }
        }

        private void UpdateLaserSightPosition(bool windupBlink = true)
        {
            if (aimLaser == null) return;

            Vector2 spawnPos = GetMuzzlePosition();
            FindPlayerIfNeeded();

            Vector2 targetPos = playerTransform != null
                ? (Vector2)playerTransform.position + Vector2.up * 0.7f
                : spawnPos + new Vector2(FacingDirection * attackRange, 0f);

            Vector2 aimDir = (targetPos - spawnPos).normalized;
            if (aimDir.sqrMagnitude < 0.001f)
            {
                aimDir = new Vector2(FacingDirection, 0f);
            }

            float maxDist = attackRange + 4f;
            Vector2 endPoint = spawnPos + aimDir * maxDist;

            RaycastHit2D hit = default;
            int laserHitCount = Physics2D.RaycastNonAlloc(spawnPos, aimDir, s_LosHitBuffer, maxDist, GetGroundLayer());
            float nearestLaserDist = float.MaxValue;
            for (int i = 0; i < laserHitCount; i++)
            {
                var candidate = s_LosHitBuffer[i];
                if (candidate.collider == null || candidate.collider.isTrigger || candidate.collider.usedByEffector) continue;
                if (bodyCollider != null && candidate.collider == bodyCollider) continue;
                if (candidate.distance < nearestLaserDist)
                {
                    nearestLaserDist = candidate.distance;
                    hit = candidate;
                }
            }
            if (hit.collider != null)
            {
                endPoint = hit.point;
            }

            aimLaser.useWorldSpace = true;
            aimLaser.sortingLayerName = "Default";
            aimLaser.sortingOrder = 35;
            aimLaser.positionCount = 2;
            aimLaser.SetPosition(0, new Vector3(spawnPos.x, spawnPos.y, -0.15f));
            aimLaser.SetPosition(1, new Vector3(endPoint.x, endPoint.y, -0.15f));

            if (windupBlink)
            {
                bool whitePhase = Mathf.PingPong(Time.time * 24f, 1f) > 0.5f;
                Color blinkColor = whitePhase ? Color.white : laserColor;
                aimLaser.startColor = blinkColor;
                aimLaser.endColor = blinkColor;
            }
            else
            {
                Color trackCol = new Color(1f, 0.2f, 0.35f, 0.5f);
                Color trackFade = new Color(1f, 0.2f, 0.35f, 0.15f);
                aimLaser.startColor = trackCol;
                aimLaser.endColor = trackFade;
            }
        }

        private void HandleWallSplat(float bonusGroggy, Vector2 impactPoint)
        {
            if (IsDead) return;

            if (activeAttackRoutine != null)
            {
                StopCoroutine(activeAttackRoutine);
                activeAttackRoutine = null;
            }
            isAttacking = false;
            isReloading = false;
            SetLaserSight(false);

            stunTimer += bonusGroggy;
            maxStunDuration = Mathf.Max(stunTimer, 0.01f);
            SetState(EnemyState.Groggy);
        }

        public override void TakeDamage(HitInfo hitInfo)
        {
            if (IsDead) return;

            stunTimer = 0f;
            isAttacking = false;
            isReloading = false;
            SetLaserSight(false);

            if (activeAttackRoutine != null)
            {
                StopCoroutine(activeAttackRoutine);
                activeAttackRoutine = null;
            }

            ExecuteDeathImpact(hitInfo);

            Color sparkColor = hitInfo.AttackType == AttackType.Projectile
                ? new Color(0f, 1f, 1f, 1f)
                : new Color(0.95f, 0.45f, 0.10f, 1f);

            Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * 0.2f, sparkColor, 0.95f, 0.2f);
            Debug.Log($"[EnemySMG] {gameObject.name} 처치됨 ({hitInfo.AttackType})");

            BroadcastAlert(transform.position, 12f);
            NotifyEnemyDied();
        }

        private IEnumerator RespawnRoutine()
        {
            yield return CROW.Combat.WaitCache.ForSeconds(respawnDelay);

            ResetBasePhysicsAndPosition();
            activeAttackRoutine = null;
            isAttacking = false;
            isReloading = false;
            stunTimer = 0f;
            reloadTimer = 0f;
            targetVelocityX = 0f;
            patrolWaitTimer = 0.25f;
            patrolDir = 1f;

            SetLaserSight(false);
            FaceTowardsPlayer();
            SetState(EnemyState.Idle, true);
        }

        protected override void OnStairDoorTransitStarted()
        {
            if (activeAttackRoutine != null)
            {
                StopCoroutine(activeAttackRoutine);
                activeAttackRoutine = null;
            }
            isAttacking = false;
            SetLaserSight(false);
        }

        public override void ResetEnemy()
        {
            ResetBasePhysicsAndPosition();
            activeAttackRoutine = null;
            isAttacking = false;
            isReloading = false;
            stunTimer = 0f;
            reloadTimer = 0f;
            targetVelocityX = 0f;
            patrolWaitTimer = 0.5f;
            patrolDir = initialFacingDirection >= 0f ? 1f : -1f;

            SetLaserSight(false);
            SetFacing(initialFacingDirection);
            SetState(EnemyState.Idle, true);
        }
    }
}
