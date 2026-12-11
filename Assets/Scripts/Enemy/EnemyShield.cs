using System.Collections;
using UnityEngine;
using CROW.CameraSystem;
using CROW.Combat;
using CROW.Player;

namespace CROW.Enemy
{
    public class EnemyShield : EnemyBase
    {
        [Header("Front Shield Guard Settings")]
        [SerializeField] private FrontShield frontShield;
        [SerializeField] private float shieldArcHalfAngleDeg = 45f; // 전방 90도 (±45도) 커버
        [SerializeField] private float shieldLocalOffsetX = 0.44f;
        [SerializeField] private float shieldLocalOffsetY = 0.72f;
        [SerializeField] private float normalBlockPlayerKnockback = 4.5f;
        [SerializeField] private float normalBlockRecoilDuration = 0.16f;
        [SerializeField] private float dashSlashGuardBreakDuration = 0.375f;

        [Header("Shield Bash Settings")]
        [SerializeField] private float bashTriggerRange = 1.6f;
        [SerializeField] private float bashWindupDuration = 0.14f;
        [SerializeField] private float bashDashDuration = 0.18f;
        [SerializeField] private float bashDashSpeed = 10.0f;
        [SerializeField] private float bashKnockbackForce = 8.0f;
        [SerializeField] private float bashStunDuration = 0.8f;
        [SerializeField] private float bashPostDelayDuration = 0.85f;
        [SerializeField] private GameObject bashHitboxObject;

        [Header("Movement, Patrol & Turn Settings")]
        [SerializeField] private float patrolSpeed = 1.6f;
        [SerializeField] private float chaseSpeed = 5.5f;
        [SerializeField] private float patrolRadius = 1.8f;
        [SerializeField] private float detectRangeFront = 8.5f;
        [SerializeField] private float detectRangeBack = 3.5f;
        [SerializeField] private float turnAroundDelay = 0.38f;
        [SerializeField] private float respawnDelay = 2.0f;

        private Hitbox bashHitbox;
        private EnemyVisualFeedback visualFeedback;
        private Coroutine activeBashRoutine;
        private float patrolWaitTimer;
        private float patrolDir = -1f;
        private float turnDelayTimer;
        private float targetVelocityX;
        private bool isBashingSequence;
        private bool isInBashPostDelay;
        private bool isGuardBroken;
        private Coroutine activeGuardBreakRoutine;
        private float dodgeCatchCooldownTimer;
        private float guardBreakTimer;
        private float guardBreakMaxDuration;

        public bool IsGuardActive => !IsDead && !isGuardBroken;
        public bool IsGuardBroken => isGuardBroken;
        public override float GroggyNormalizedRemaining => isGuardBroken && guardBreakTimer > 0f
            ? Mathf.Clamp01(guardBreakTimer / Mathf.Max(0.01f, guardBreakMaxDuration))
            : 0f;
        public bool IsBashingSequence => isBashingSequence;
        public bool IsInBashPostDelay => isInBashPostDelay;
        public FrontShield ShieldComponent => frontShield;
        public float BashTriggerRange => bashTriggerRange;

        protected override void Awake()
        {
            base.Awake();

            visualFeedback = GetComponent<EnemyVisualFeedback>();
            patrolDir = initialFacingDirection >= 0f ? 1f : -1f;

            if (frontShield == null)
            {
                Transform fs = transform.Find("FrontShield");
                if (fs != null)
                {
                    frontShield = fs.GetComponent<FrontShield>();
                }
            }

            if (frontShield != null)
            {
                frontShield.gameObject.SetActive(true);
                if (frontShield.ShieldCollider != null)
                {
                    frontShield.ShieldCollider.enabled = true;
                }
            }

            if (bashHitboxObject == null)
            {
                Transform bh = transform.Find("BashHitbox");
                if (bh != null)
                {
                    bashHitboxObject = bh.gameObject;
                }
            }

            if (bashHitboxObject != null)
            {
                bashHitbox = bashHitboxObject.GetComponent<Hitbox>();
                if (bashHitbox != null)
                {
                    bashHitbox.Configure(OwnerType.Enemy, AttackType.Melee, bashKnockbackForce, transform);
                }
                bashHitboxObject.SetActive(false);
            }

            UpdateShieldAndHitboxTransforms(FacingDirection);
        }

        protected override void Start()
        {
            if (frontShield != null)
            {
                frontShield.gameObject.SetActive(true);
                if (frontShield.ShieldCollider != null)
                {
                    frontShield.ShieldCollider.enabled = true;
                }
            }
            NotifyArmorState(true);
            base.Start();
            UpdateShieldAndHitboxTransforms(FacingDirection);
        }

        private void OnEnable()
        {
            OnFacingChanged += UpdateShieldAndHitboxTransforms;

            if (bashHitbox != null)
            {
                bashHitbox.OnHitConfirmed -= HandleBashHitConfirmed;
                bashHitbox.OnHitConfirmed += HandleBashHitConfirmed;
            }
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            OnFacingChanged -= UpdateShieldAndHitboxTransforms;

            if (bashHitbox != null)
            {
                bashHitbox.OnHitConfirmed -= HandleBashHitConfirmed;
            }
        }

        private void Update()
        {
            if (IsDead || IsUsingStairDoor)
            {
                targetVelocityX = 0f;
                return;
            }

            if (dodgeCatchCooldownTimer > 0f)
            {
                dodgeCatchCooldownTimer -= Time.deltaTime;
            }

            // 가드 파괴(그로기) 상태 시 이동 및 공격 완전 정지
            if (isGuardBroken)
            {
                targetVelocityX = 0f;
                return;
            }

            // 방패 밀치기 시퀀스(선딜 0.3초 -> 돌진 0.2초 -> 후딜 1.5초 방어 태세) 진행 중에는 코루틴이 제어
            if (isBashingSequence)
            {
                return;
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
                bool playerInFront = (dirToPlayer * FacingDirection) > 0f;
                bool canBashNow = CanAttackOnCurrentSurface(dist, bashTriggerRange);

                if (canBashNow)
                {
                    ClearNavigationIntent();
                    targetVelocityX = 0f;

                    // 플레이어가 뒤로 돌아갔을 때 무거운 방패 회전 딜레이 적용 (점프 배후 급습 허용)
                    if (!playerInFront)
                    {
                        SetState(EnemyState.Idle);
                        turnDelayTimer += Time.deltaTime;
                        if (turnDelayTimer >= turnAroundDelay)
                        {
                            turnDelayTimer = 0f;
                            SetFacing(dirToPlayer);
                        }
                        return;
                    }

                    turnDelayTimer = 0f;
                    activeBashRoutine = StartCoroutine(ShieldBashRoutine());
                    return;
                }

                float chaseMoveDir = GetChaseMoveDirectionX(dirToPlayer);
                bool differentFloor = IsOnDifferentNavigationZone();

                if (isClimbingStairs || differentFloor)
                {
                    turnDelayTimer = 0f;
                    SetFacing(chaseMoveDir);
                    SetState(EnemyState.Chase);
                    if ((IsMidVerticalTraversal || differentFloor || HasGroundAhead(chaseMoveDir)) && !HasWallAhead(chaseMoveDir))
                    {
                        targetVelocityX = chaseMoveDir * chaseSpeed;
                    }
                    else
                    {
                        targetVelocityX = 0f;
                    }
                    return;
                }

                if (!playerInFront)
                {
                    targetVelocityX = 0f;
                    SetState(EnemyState.Idle);
                    turnDelayTimer += Time.deltaTime;
                    if (turnDelayTimer >= turnAroundDelay)
                    {
                        turnDelayTimer = 0f;
                        SetFacing(dirToPlayer);
                    }
                    return;
                }

                turnDelayTimer = 0f;
                SetState(EnemyState.Chase);
                if (HasGroundAhead(chaseMoveDir) && !HasWallAhead(chaseMoveDir))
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
                turnDelayTimer = 0f;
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
            CheckCatchDodgingPlayer();
        }

        private void CheckCatchDodgingPlayer()
        {
            if (IsDead || IsUsingStairDoor || isGuardBroken || dodgeCatchCooldownTimer > 0f) return;

            FindPlayerIfNeeded();
            if (playerTransform == null) return;

            if (cachedPlayerMovement == null) cachedPlayerMovement = playerTransform.GetComponent<PlayerMovement>();
            PlayerMovement pm = cachedPlayerMovement;
            if (pm == null) return;

            PlayerDodge pd = pm.GetComponent<PlayerDodge>();
            if (pd == null || !pd.IsDodging) return;

            float dx = playerTransform.position.x - transform.position.x;
            float dy = Mathf.Abs(playerTransform.position.y - transform.position.y);
            if (dy > 1.2f) return;

            // 플레이어가 방패 정면(FacingDirection)에 있고, 거리가 1.4m 이내인 경우 즉시 회피 차단
            bool playerInFront = (FacingDirection < 0f && dx < 0.2f && dx > -1.4f) ||
                                 (FacingDirection > 0f && dx > -0.2f && dx < 1.4f);

            if (playerInFront)
            {
                CatchDodgingPlayer(pm);
            }
        }

        private IEnumerator ShieldBashRoutine()
        {
            isBashingSequence = true;
            isInBashPostDelay = false;
            targetVelocityX = 0f;

            float bashDir = FacingDirection;
            UpdateShieldAndHitboxTransforms(bashDir);

            // 1) [선딜레이 0.3초]: 방패를 뒤로 살짝 뺐다가 노란색 경고 점멸
            SetState(EnemyState.Windup);
            float windupTimer = bashWindupDuration;
            while (windupTimer > 0f)
            {
                if (IsDead)
                {
                    CleanupBashState();
                    yield break;
                }

                targetVelocityX = 0f;
                windupTimer -= Time.deltaTime;
                yield return null;
            }

            // 2) [밀치기 돌진 0.2초]: 전방으로 0.2초간 빠르게 전진하며 Hitbox 활성화
            SetState(EnemyState.Attack);
            if (bashHitboxObject != null)
            {
                if (bashHitbox != null)
                {
                    bashHitbox.Configure(OwnerType.Enemy, AttackType.Melee, bashKnockbackForce, transform);
                    bashHitbox.ResetHitRegistry();
                }
                UpdateShieldAndHitboxTransforms(bashDir);
                bashHitboxObject.SetActive(true);
                CROW.Audio.SfxManager.PlayAtWorldPos(CROW.Audio.SfxId.EnemyMeleeSwing, transform.position, 18f, 0.92f, 0.84f, 0.94f, 0.04f, respectSlowMoPitch: true);
            }

            float dashTimer = bashDashDuration;
            while (dashTimer > 0f)
            {
                if (IsDead)
                {
                    CleanupBashState();
                    yield break;
                }

                if (HasGroundAhead(bashDir, 0.35f) && !HasWallAhead(bashDir, 0.35f))
                {
                    targetVelocityX = bashDir * bashDashSpeed;
                }
                else
                {
                    targetVelocityX = 0f;
                }

                UpdateShieldAndHitboxTransforms(bashDir);
                dashTimer -= Time.deltaTime;
                yield return null;
            }

            if (bashHitboxObject != null)
            {
                bashHitboxObject.SetActive(false);
            }
            targetVelocityX = 0f;

            // 3) [후딜레이 1.5초]: 밀치기 완료 후 1.5초간 방패를 내리지 않고 제자리 방어 태세 유지
            isInBashPostDelay = true;
            SetState(EnemyState.Idle);

            float postTimer = bashPostDelayDuration;
            while (postTimer > 0f)
            {
                if (IsDead)
                {
                    CleanupBashState();
                    yield break;
                }

                targetVelocityX = 0f;
                postTimer -= Time.deltaTime;
                yield return null;
            }

            isInBashPostDelay = false;
            isBashingSequence = false;
            activeBashRoutine = null;

            if (!IsDead)
            {
                SetState(EnemyState.Chase);
            }
        }

        private void CleanupBashState()
        {
            if (bashHitboxObject != null)
            {
                bashHitboxObject.SetActive(false);
            }
            targetVelocityX = 0f;
            isInBashPostDelay = false;
            isBashingSequence = false;
            activeBashRoutine = null;
        }

        private void HandleBashHitConfirmed(Hurtbox targetHurtbox)
        {
            if (IsDead || targetHurtbox == null || targetHurtbox.Owner != OwnerType.Player)
            {
                return;
            }

            Transform playerRoot = targetHurtbox.transform.root;
            PlayerDodge pDodge = playerRoot.GetComponent<PlayerDodge>();
            if (pDodge != null && pDodge.IsDodging)
            {
                return;
            }

            PlayerHealth pHealth = playerRoot.GetComponent<PlayerHealth>();
            if (pHealth != null && pHealth.IsDead)
            {
                return;
            }

            PlayerMovement pMove = playerRoot.GetComponent<PlayerMovement>();
            KnockbackReceiver pKb = playerRoot.GetComponent<KnockbackReceiver>();

            // 플레이어 조작 차단 코루틴(Stun) 0.8초 부여 (벽 충돌 시 Wall Splat +0.5초 추가 활성화)
            if (pMove != null)
            {
                pMove.ApplyStun(bashStunDuration, true);
            }

            // 플레이어 뒤쪽(방패병 밀치기 전진 방향)으로 강한 넉백 (Knockback Force: 8.0f)
            float pushDirX = FacingDirection;
            if (pKb != null)
            {
                pKb.ApplyKnockback(new Vector2(pushDirX, 0.25f), bashKnockbackForce, 0.28f);
            }

            Hitbox.SpawnSparkEffect((Vector2)targetHurtbox.transform.position + Vector2.up * 0.7f, new Color(0.3f, 0.78f, 1f, 1f), 0.85f, 0.18f);
            if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.07f, 0.02f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.26f, 0.15f);

            Debug.Log($"[EnemyShield] 방패 밀치기 적중! (체력 -1, 넉백 Force {bashKnockbackForce:F1}, 스턴 {bashStunDuration:F1}초)");
        }

        private void UpdateShieldAndHitboxTransforms(float facing)
        {
            float sign = facing >= 0f ? 1f : -1f;

            if (frontShield != null)
            {
                frontShield.transform.localPosition = new Vector3(sign * shieldLocalOffsetX, shieldLocalOffsetY, 0f);
            }

            if (bashHitboxObject != null)
            {
                bashHitboxObject.transform.localPosition = new Vector3(sign * 0.72f, 0.72f, 0f);
                if (bashHitboxObject.TryGetComponent<Rigidbody2D>(out Rigidbody2D bashRb))
                {
                    bashRb.position = bashHitboxObject.transform.position;
                }
            }
        }

        public Vector2 GetCenterPosition()
        {
            return (Vector2)transform.position + Vector2.up * 0.7f;
        }

        /// <summary>
        /// 공격 원점(또는 타격 지점)이 방패병이 바라보는 전방 90도(±45도) 범위 내에 있는지 판정합니다.
        /// </summary>
        public bool IsAttackInFrontShieldArc(Vector2 attackerOriginOrHitPoint, Vector2 hitDirection)
        {
            if (IsDead || !IsGuardActive) return false;

            Vector2 center = GetCenterPosition();
            Vector2 forward = new Vector2(FacingDirection, 0f);

            if (hitDirection.sqrMagnitude > 0.0001f)
            {
                float headOnDot = Vector2.Dot(forward, -hitDirection.normalized);
                if (headOnDot < 0.25f)
                {
                    return false;
                }
            }

            Vector2 toSource = attackerOriginOrHitPoint - center;
            if (toSource.sqrMagnitude < 0.001f)
            {
                toSource = -hitDirection;
            }

            if (toSource.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            Vector2 dirToSource = toSource.normalized;
            float cosThreshold = Mathf.Cos(shieldArcHalfAngleDeg * Mathf.Deg2Rad); // cos(45°) ≈ 0.7071
            float dot = Vector2.Dot(forward, dirToSource);
            return dot >= cosThreshold;
        }

        public void BreakGuard(float duration = 1.8f)
        {
            if (IsDead) return;

            if (activeBashRoutine != null)
            {
                StopCoroutine(activeBashRoutine);
                activeBashRoutine = null;
            }
            CleanupBashState();

            if (activeGuardBreakRoutine != null)
            {
                StopCoroutine(activeGuardBreakRoutine);
            }
            activeGuardBreakRoutine = StartCoroutine(GuardBreakRoutine(duration));
        }

        private IEnumerator GuardBreakRoutine(float duration)
        {
            isGuardBroken = true;
            NotifyArmorState(false);
            SetState(EnemyState.Groggy);
            targetVelocityX = 0f;

            if (visualFeedback != null)
            {
                visualFeedback.TriggerGuardBlockFlash();
            }

            Hitbox.SpawnSparkEffect(GetCenterPosition(), new Color(1f, 0.85f, 0.2f, 1f), 1.2f, 0.22f);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.ShieldBreak, 0.96f, 0.95f, 1.05f, 0.05f, respectSlowMoPitch: false);
            if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.08f, 0.02f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.28f, 0.16f);

            Debug.Log($"[EnemyShield] {gameObject.name} 돌진 베기에 방패 가드 완전 파괴! {duration:F1}초간 그로기(무방비) 상태.");

            guardBreakMaxDuration = Mathf.Max(0.01f, duration);
            guardBreakTimer = duration;
            while (guardBreakTimer > 0f)
            {
                if (IsDead)
                {
                    guardBreakTimer = 0f;
                    yield break;
                }
                targetVelocityX = 0f;
                guardBreakTimer -= Time.deltaTime;
                yield return null;
            }
            guardBreakTimer = 0f;

            isGuardBroken = false;
            NotifyArmorState(true);
            activeGuardBreakRoutine = null;

            if (!IsDead)
            {
                SetState(EnemyState.Chase);
            }
        }

        public bool CatchDodgingPlayer(PlayerMovement playerMovement)
        {
            if (IsDead || isGuardBroken || playerMovement == null) return false;
            if (dodgeCatchCooldownTimer > 0f) return false;

            PlayerDodge pDodge = playerMovement.GetComponent<PlayerDodge>();
            if (pDodge == null || !pDodge.IsDodging) return false;

            dodgeCatchCooldownTimer = 0.5f;

            // 1. 플레이어의 회피(구르기) 모션 및 무적 시간 즉각 해제
            pDodge.CancelDodge();

            // 2. 플레이어에게 1.0초간 조작 차단 스턴 부여
            playerMovement.ApplyStun(1.0f, false);

            // 3. 뒤쪽으로 튕겨내는 반사 넉백 (파워 5.0f)
            KnockbackReceiver pKb = playerMovement.GetComponent<KnockbackReceiver>();
            if (pKb != null)
            {
                pKb.ApplyKnockback(new Vector2(FacingDirection, 0.2f), 5.0f, 0.2f);
            }

            // 4. 타격 충격 피드백 (스파크, 히트스톱, 셰이크)
            Vector2 clashPos = frontShield != null
                ? (Vector2)frontShield.transform.position
                : (Vector2)transform.position + new Vector2(FacingDirection * shieldLocalOffsetX, shieldLocalOffsetY);

            Hitbox.SpawnSparkEffect(clashPos, new Color(0.2f, 0.6f, 1f, 1f), 1.0f, 0.2f);
            if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.08f, 0.02f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.25f, 0.15f);

            if (visualFeedback != null)
            {
                visualFeedback.TriggerShieldRepel();
            }

            Debug.Log($"[EnemyShield] {gameObject.name} 정면 회피(구르기) 진입 차단! 플레이어에게 1.0초 경직 부여.");
            return true;
        }

        public void NotifyDashSlashBlocked(Vector2 impactPoint)
        {
            if (IsDead) return;

            Hitbox.SpawnSparkEffect(impactPoint, new Color(1f, 0.92f, 0.2f, 1f), 0.9f, 0.18f);
            if (visualFeedback != null)
            {
                visualFeedback.TriggerGuardBlockFlash();
            }

            // 플레이어 돌진베기 충돌 시 방패병에게 스턴(가드 파괴 및 그로기) 부여
            BreakGuard(dashSlashGuardBreakDuration);
        }

        public override bool WillDieFromDashSlash(Vector2 attackerOrigin, Vector2 dashDir, bool ignoresGuard)
        {
            if (IsDead) return false;
            if (isGuardBroken || CurrentState == EnemyState.Groggy) return true;
            if (ignoresGuard) return true;
            return !IsAttackInFrontShieldArc(attackerOrigin, dashDir);
        }

        public override void TakeDamage(HitInfo hitInfo)
        {
            if (IsDead) return;

            FindPlayerIfNeeded();

            // 가드 파괴(그로기) 상태인 경우: 정면/후방 구분 없이 즉시 1-Hit Kill 처형!
            if (isGuardBroken || CurrentState == EnemyState.Groggy)
            {
                Die(hitInfo);
                return;
            }

            Vector2 attackOrigin = hitInfo.HitPoint;
            if (hitInfo.Attacker == OwnerType.Player && hitInfo.AttackType == AttackType.Melee && playerTransform != null)
            {
                attackOrigin = (Vector2)playerTransform.position + Vector2.up * 0.7f;
            }

            // 1. 정면 90도 방패 가드 범위 내 공격인 경우: 과부하 공격이면 방패 관통/파괴 후 즉사, 일반 공격이면 대미지 무효화
            if (IsAttackInFrontShieldArc(attackOrigin, hitInfo.HitDirection))
            {
                if (hitInfo.IgnoresGuard)
                {
                    isGuardBroken = true;
                    NotifyArmorState(false);
                    if (visualFeedback != null) visualFeedback.TriggerGuardBlockFlash();
                    Vector2 piercePos = frontShield != null
                        ? (Vector2)frontShield.transform.position
                        : (Vector2)transform.position + new Vector2(FacingDirection * shieldLocalOffsetX, shieldLocalOffsetY);
                    Hitbox.SpawnSparkEffect(piercePos, new Color(1f, 0.28f, 0.15f, 1f), 1.15f, 0.22f);
                    CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.ShieldBreak, 0.96f, 0.95f, 1.05f, 0.05f, respectSlowMoPitch: false);
                    Debug.Log($"[EnemyShield] {gameObject.name} 과부하로 정면 방패 가드 관통 파괴! 1-Hit Kill.");
                    Die(hitInfo);
                    return;
                }

                HandleFrontShieldBlock(hitInfo);
                return;
            }

            // 2. 후방(뒤통수) 또는 방패 각도(±45도)를 벗어난 공중 급습 피격: 즉시 1-Hit Kill 사망
            Die(hitInfo);
        }

        private void HandleFrontShieldBlock(HitInfo hitInfo)
        {
            Vector2 clashPos = frontShield != null
                ? (Vector2)frontShield.transform.position
                : (Vector2)transform.position + new Vector2(FacingDirection * shieldLocalOffsetX, shieldLocalOffsetY);

            Hitbox.SpawnSparkEffect(clashPos, new Color(1f, 0.92f, 0.2f, 1f), 0.8f, 0.16f);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.ShieldBlock, 0.94f, 0.94f, 1.06f, 0.04f, respectSlowMoPitch: false);

            if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.07f, 0.02f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.22f, 0.12f);

            if (visualFeedback != null)
            {
                visualFeedback.TriggerGuardBlockFlash();
            }

            if (hitInfo.Attacker == OwnerType.Player && hitInfo.AttackType == AttackType.Melee && playerTransform != null)
            {
                PlayerAttack pAttack = playerTransform.GetComponent<PlayerAttack>();
                if (pAttack != null)
                {
                    pAttack.CancelCurrentAttackState();
                }

                KnockbackReceiver pKb = playerTransform.GetComponent<KnockbackReceiver>();
                if (pKb != null)
                {
                    pKb.ApplyKnockback(new Vector2(FacingDirection, 0.18f), normalBlockPlayerKnockback, normalBlockRecoilDuration);
                }
            }

            Debug.Log($"[EnemyShield] {gameObject.name} 정면 방패 가드 성공! 대미지 무효화 및 플레이어 약한 넉백 반사.");
        }

        public void Die()
        {
            HitInfo defaultHit = new HitInfo
            {
                Attacker = OwnerType.Player,
                AttackType = AttackType.Melee,
                HitDirection = new Vector2(-FacingDirection, 0f),
                KnockbackForce = 6f,
                HitPoint = GetCenterPosition()
            };
            Die(defaultHit);
        }

        private void Die(HitInfo hitInfo)
        {
            if (IsDead) return;
            NotifyValidPlayerHit(hitInfo);

            if (activeBashRoutine != null)
            {
                StopCoroutine(activeBashRoutine);
                activeBashRoutine = null;
            }
            CleanupBashState();

            if (frontShield != null && frontShield.ShieldCollider != null)
            {
                frontShield.ShieldCollider.enabled = false;
            }
            ExecuteDeathImpact(hitInfo);

            Color sparkColor = hitInfo.AttackType == AttackType.Projectile
                ? new Color(0f, 1f, 1f, 1f)
                : new Color(1f, 0.2f, 0.2f, 1f);

            Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * 0.2f, sparkColor, 0.95f, 0.2f);
            Debug.Log($"[EnemyShield] {gameObject.name} 후방/사각지대 피격으로 처치됨 (1-Hit Kill)");

            BroadcastAlert(transform.position, 12f);
            NotifyEnemyDied();
        }

        private IEnumerator RespawnRoutine()
        {
            yield return CROW.Combat.WaitCache.ForSeconds(respawnDelay);

            ResetEnemy();
        }

        public override void ResetEnemy()
        {
            if (activeBashRoutine != null)
            {
                StopCoroutine(activeBashRoutine);
                activeBashRoutine = null;
            }
            CleanupBashState();

            if (activeGuardBreakRoutine != null)
            {
                StopCoroutine(activeGuardBreakRoutine);
                activeGuardBreakRoutine = null;
            }
            isGuardBroken = false;
            dodgeCatchCooldownTimer = 0f;

            ResetBasePhysicsAndPosition();
            turnDelayTimer = 0f;
            targetVelocityX = 0f;
            patrolWaitTimer = 0.2f;
            patrolDir = initialFacingDirection >= 0f ? 1f : -1f;

            if (frontShield != null && frontShield.ShieldCollider != null)
            {
                frontShield.ShieldCollider.enabled = true;
            }

            NotifyArmorState(true);
            SetFacing(initialFacingDirection);
            UpdateShieldAndHitboxTransforms(FacingDirection);
            SetState(EnemyState.Idle, true);
        }
    }
}
