using System.Collections;
using UnityEngine;
using CROW.Combat;

namespace CROW.Enemy
{
    public class DummyBatonEnemy : EnemyBase
    {
        [Header("Baton Attack Settings")]
        [SerializeField] private float attackInterval = 1.15f;
        [SerializeField] private float windupDuration = 0.20f;
        [SerializeField] private float swingDuration = 0.14f;
        [SerializeField] private float batonKnockbackForce = 16f;
        [SerializeField] private Vector2 swingOffset = new Vector2(1.1f, 0.7f);

        [Header("Movement & Sensing Settings")]
        [SerializeField] private float patrolSpeed = 1.9f;
        [SerializeField] private float chaseSpeed = 8.0f;
        [SerializeField] private float cautiousSpeed = 2.1f;
        [SerializeField] private float patrolRadius = 2.2f;
        [SerializeField] private float detectRangeFront = 8.0f;
        [SerializeField] private float detectRangeBack = 2.5f;
        [SerializeField] private float attackRange = 1.35f;
        [SerializeField] private float cautiousRange = 1.7f;

        [Header("Armor, Clash & Respawn Settings")]
        [SerializeField] private int maxGuardCount = 1;
        [SerializeField] private float guardPushbackForce = 6.5f;
        [SerializeField] private float clashGroggyDuration = 0.45f;
        [SerializeField] private float clashKnockbackForce = 18.5f;
        [SerializeField] private float respawnDelay = 2.0f;

        [Header("Baton References")]
        [SerializeField] private GameObject meleeHitboxObject;

        private Hitbox meleeHitbox;
        private Coroutine activeAttackRoutine;
        private float attackTimer;
        private float groggyTimer;
        private float maxGroggyDuration;
        private float patrolWaitTimer;

        public override float GroggyNormalizedRemaining => groggyTimer > 0f
            ? Mathf.Clamp01(groggyTimer / Mathf.Max(0.01f, maxGroggyDuration))
            : 0f;
        private float patrolDir = 1f;
        private float targetVelocityX;
        private int currentGuardCount;
        private bool isAttacking;

        protected override void Awake()
        {
            base.Awake();
            currentGuardCount = maxGuardCount;

            if (meleeHitboxObject == null)
            {
                Transform mh = transform.Find("MeleeHitbox");
                if (mh != null) meleeHitboxObject = mh.gameObject;
            }

            if (meleeHitboxObject != null)
            {
                meleeHitbox = meleeHitboxObject.GetComponent<Hitbox>();
                if (meleeHitbox != null)
                {
                    meleeHitbox.Configure(OwnerType.Enemy, AttackType.Melee, batonKnockbackForce, transform);
                }
                meleeHitboxObject.SetActive(false);
            }

            attackTimer = 0f;
        }

        protected override void Start()
        {
            NotifyArmorState(currentGuardCount > 0);
            base.Start();
        }

        private void OnEnable()
        {
            if (meleeHitbox != null)
            {
                meleeHitbox.OnClash += HandleClash;
            }

            if (knockbackReceiver != null)
            {
                knockbackReceiver.OnWallSplat += HandleWallSplat;
            }
        }

        protected override void OnDisable()
        {
            if (meleeHitbox != null)
            {
                base.OnDisable();
                meleeHitbox.OnClash -= HandleClash;
            }

            if (knockbackReceiver != null)
            {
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

            if (groggyTimer > 0f)
            {
                targetVelocityX = 0f;
                groggyTimer -= Time.deltaTime;
                if (groggyTimer <= 0f)
                {
                    groggyTimer = 0f;
                    attackTimer = 0.30f;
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

            if (attackTimer > 0f)
            {
                attackTimer -= Time.deltaTime;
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
                float dist = GetHorizontalDistanceToPlayer();
                float dirToPlayer = GetDirectionToPlayer();
                bool differentFloor = IsOnDifferentNavigationZone();
                float chaseMoveDir = GetChaseMoveDirectionX(dirToPlayer);
                bool canReachToAttack = CanAttackOnCurrentSurface(dist, attackRange);

                // 계단 오르내림 중이거나 층간 이동 중일 때는 공격 사거리 밖에서만 이동 진행 방향을 주시 (문워크 방지)
                if ((isClimbingStairs || differentFloor) && !canReachToAttack)
                {
                    SetFacing(chaseMoveDir);
                }
                else
                {
                    SetFacing(dirToPlayer);
                }

                bool hasGuard = currentGuardCount > 0;
                if (hasGuard)
                {
                    // 1) 가드 보유 시: 적극적 전진 압박
                    if (canReachToAttack)
                    {
                        ClearNavigationIntent();
                        targetVelocityX = 0f;
                        if (attackTimer <= 0f)
                        {
                            attackTimer = attackInterval;
                            activeAttackRoutine = StartCoroutine(AttackPatternRoutine());
                        }
                        else
                        {
                            SetState(EnemyState.Idle);
                        }
                    }
                    else
                    {
                        SetState(EnemyState.Chase);
                        if ((isClimbingStairs || differentFloor || HasGroundAhead(chaseMoveDir)) && !HasWallAhead(chaseMoveDir))
                        {
                            targetVelocityX = chaseMoveDir * chaseSpeed;
                        }
                        else
                        {
                            targetVelocityX = 0f;
                        }
                    }
                }
                else
                {
                    // 2) 가드 파괴 시: 공격 가능 범위면 즉시 공격, 사거리 밖이면서 계단/층간 이동 중이면 지속 전진, 평지에서는 안전거리 조절
                    if (canReachToAttack && attackTimer <= 0f)
                    {
                        ClearNavigationIntent();
                        targetVelocityX = 0f;
                        attackTimer = attackInterval;
                        activeAttackRoutine = StartCoroutine(AttackPatternRoutine());
                    }
                    else if (isClimbingStairs || differentFloor)
                    {
                        if (canReachToAttack)
                        {
                            targetVelocityX = 0f;
                            SetState(EnemyState.Idle);
                        }
                        else
                        {
                            SetState(EnemyState.Chase);
                            targetVelocityX = chaseMoveDir * chaseSpeed;
                        }
                    }
                    else if (attackTimer <= 0f)
                    {
                        SetState(EnemyState.Chase);
                        if ((isClimbingStairs || differentFloor || HasGroundAhead(chaseMoveDir)) && !HasWallAhead(chaseMoveDir))
                        {
                            targetVelocityX = chaseMoveDir * chaseSpeed;
                        }
                        else
                        {
                            targetVelocityX = 0f;
                        }
                    }
                    else
                    {
                        // 쿨다운 중 거리 유지: 히스테리시스(1.4m ~ 2.0m) 적용으로 제자리 진동 완전 방지
                        if (dist < cautiousRange - 0.25f)
                        {
                            float retreatDir = -dirToPlayer;
                            if (HasGroundAhead(retreatDir) && !HasWallAhead(retreatDir))
                            {
                                targetVelocityX = retreatDir * cautiousSpeed;
                            }
                            else
                            {
                                targetVelocityX = 0f;
                            }
                            SetState(EnemyState.Idle);
                        }
                        else if (dist > cautiousRange + 0.35f)
                        {
                            if ((isClimbingStairs || differentFloor || HasGroundAhead(chaseMoveDir)) && !HasWallAhead(chaseMoveDir))
                            {
                                targetVelocityX = chaseMoveDir * cautiousSpeed;
                            }
                            else
                            {
                                targetVelocityX = 0f;
                            }
                            SetState(EnemyState.Patrol);
                        }
                        else
                        {
                            targetVelocityX = 0f;
                            SetState(EnemyState.Idle);
                        }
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
                        patrolWaitTimer = 0.9f;
                    }
                    else if (offsetFromSpawn < -patrolRadius && patrolDir < 0f)
                    {
                        patrolDir = 1f;
                        patrolWaitTimer = 0.9f;
                    }
                    else if (!HasGroundAhead(patrolDir) || HasWallAhead(patrolDir))
                    {
                        patrolDir = -patrolDir;
                        patrolWaitTimer = 0.9f;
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

        private IEnumerator AttackPatternRoutine()
        {
            isAttacking = true;
            FaceTowardsPlayer();
            float attackDir = FacingDirection;

            // 1. 진압봉 예비동작 (Windup)
            SetState(EnemyState.Windup);
            float windupTimer = windupDuration;
            while (windupTimer > 0f)
            {
                if (groggyTimer > 0f || IsDead)
                {
                    isAttacking = false;
                    yield break;
                }

                windupTimer -= Time.deltaTime;
                yield return null;
            }

            // 2. 강화 넉백 진압봉 내려치기 (Attack)
            SetState(EnemyState.Attack);
            if (meleeHitboxObject != null)
            {
                if (meleeHitbox != null)
                {
                    meleeHitbox.Configure(OwnerType.Enemy, AttackType.Melee, batonKnockbackForce, transform);
                }
                UpdateHitboxTransform(attackDir);
                meleeHitboxObject.SetActive(true);
            }

            float activeTimer = swingDuration;
            while (activeTimer > 0f)
            {
                if (groggyTimer > 0f || IsDead || (meleeHitbox != null && meleeHitbox.IsCancelled))
                {
                    break;
                }

                if (meleeHitboxObject != null && meleeHitboxObject.activeSelf)
                {
                    UpdateHitboxTransform(attackDir);
                }

                activeTimer -= Time.deltaTime;
                yield return null;
            }

            if (meleeHitboxObject != null)
            {
                meleeHitboxObject.SetActive(false);
            }

            isAttacking = false;
            activeAttackRoutine = null;

            if (!IsDead && groggyTimer <= 0f)
            {
                SetState(EnemyState.Idle);
            }
        }

        private void UpdateHitboxTransform(float facingDir)
        {
            if (meleeHitboxObject == null) return;
            meleeHitboxObject.transform.position = (Vector2)transform.position + new Vector2(facingDir * swingOffset.x, swingOffset.y);
            meleeHitboxObject.transform.rotation = Quaternion.Euler(0f, 0f, facingDir >= 0f ? 0f : 180f);
        }

        private void HandleClash(Hitbox opposingHitbox, Vector2 clashPoint)
        {
            if (IsDead) return;

            if (activeAttackRoutine != null)
            {
                StopCoroutine(activeAttackRoutine);
                activeAttackRoutine = null;
            }

            isAttacking = false;
            if (meleeHitboxObject != null)
            {
                meleeHitboxObject.SetActive(false);
            }

            currentGuardCount = 0;
            NotifyArmorState(false);

            groggyTimer = clashGroggyDuration;
            maxGroggyDuration = clashGroggyDuration;
            SetState(EnemyState.Groggy);

            float awayX = 1f;
            if (opposingHitbox != null && opposingHitbox.OwnerRoot != null)
            {
                awayX = transform.position.x >= opposingHitbox.OwnerRoot.position.x ? 1f : -1f;
            }

            if (knockbackReceiver != null)
            {
                knockbackReceiver.ApplyKnockback(new Vector2(awayX, 0.25f), clashKnockbackForce, 0.5f);
            }
        }

        private void HandleWallSplat(float bonusGroggy, Vector2 impactPoint)
        {
            if (IsDead) return;

            currentGuardCount = 0;
            NotifyArmorState(false);

            groggyTimer += bonusGroggy;
            maxGroggyDuration = Mathf.Max(groggyTimer, 0.01f);
            SetState(EnemyState.Groggy);
        }

        public override bool WillDieFromDashSlash(Vector2 attackerOrigin, Vector2 dashDir, bool ignoresGuard)
        {
            if (IsDead) return false;
            return ignoresGuard || groggyTimer > 0f || currentGuardCount <= 0;
        }

        public override void TakeDamage(HitInfo hitInfo)
        {
            if (IsDead) return;

            // 비그로기 상태에서 가드 횟수가 남아있으면 1회 가드 및 넉백 저항 발동 (과부하 공격 시 가드 즉시 파괴 및 1타 처치)
            if (!hitInfo.IgnoresGuard && groggyTimer <= 0f && currentGuardCount > 0)
            {
                currentGuardCount--;
                NotifyArmorState(currentGuardCount > 0);
                Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * 0.75f, new Color(1f, 0.65f, 0.2f, 1f), 0.7f, 0.16f);

                if (knockbackReceiver != null)
                {
                    knockbackReceiver.ApplyKnockback(hitInfo.HitDirection, guardPushbackForce, 0.18f);
                }

                Debug.Log($"[Enemy] {gameObject.name} 진압봉 가드 발동! (가드 파괴됨)");
                return;
            }

            if (hitInfo.IgnoresGuard && currentGuardCount > 0)
            {
                currentGuardCount = 0;
                NotifyArmorState(false);
                Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * 0.75f, new Color(1f, 0.35f, 0.15f, 1f), 1.0f, 0.2f);
                Debug.Log($"[Enemy] {gameObject.name} 과부하 가드 파괴! 1타 즉사 적용.");
            }

            groggyTimer = 0f;
            isAttacking = false;

            if (activeAttackRoutine != null)
            {
                StopCoroutine(activeAttackRoutine);
                activeAttackRoutine = null;
            }

            if (meleeHitboxObject != null) meleeHitboxObject.SetActive(false);
            ExecuteDeathImpact(hitInfo);

            Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * 0.2f, new Color(0.95f, 0.2f, 0.25f, 1f), 0.95f, 0.2f);
            Debug.Log($"[Enemy] {gameObject.name} 처치됨 ({hitInfo.AttackType})");

            BroadcastAlert(transform.position, 12f);
            NotifyEnemyDied();
        }

        private IEnumerator RespawnRoutine()
        {
            yield return CROW.Combat.WaitCache.ForSeconds(respawnDelay);

            ResetBasePhysicsAndPosition();
            activeAttackRoutine = null;
            isAttacking = false;
            groggyTimer = 0f;
            targetVelocityX = 0f;
            patrolWaitTimer = 0.25f;
            patrolDir = 1f;

            currentGuardCount = maxGuardCount;
            NotifyArmorState(currentGuardCount > 0);

            if (meleeHitboxObject != null)
            {
                meleeHitboxObject.SetActive(false);
            }

            FaceTowardsPlayer();
            SetState(EnemyState.Idle, true);
            attackTimer = 0f;
        }

        protected override void OnStairDoorTransitStarted()
        {
            if (activeAttackRoutine != null)
            {
                StopCoroutine(activeAttackRoutine);
                activeAttackRoutine = null;
            }
            isAttacking = false;
            if (meleeHitboxObject != null) meleeHitboxObject.SetActive(false);
        }

        public override void ResetEnemy()
        {
            ResetBasePhysicsAndPosition();
            activeAttackRoutine = null;
            isAttacking = false;
            groggyTimer = 0f;
            attackTimer = 0f;
            targetVelocityX = 0f;
            patrolWaitTimer = 0.5f;
            patrolDir = initialFacingDirection >= 0f ? 1f : -1f;

            currentGuardCount = maxGuardCount;
            NotifyArmorState(currentGuardCount > 0);

            if (meleeHitboxObject != null)
            {
                meleeHitboxObject.SetActive(false);
            }

            SetFacing(initialFacingDirection);
            SetState(EnemyState.Idle, true);
        }
    }
}
