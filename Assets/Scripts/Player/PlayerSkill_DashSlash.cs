using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using CROW.CameraSystem;
using CROW.Combat;
using CROW.Enemy;
using CROW.Environment;

namespace CROW.Player
{
    [RequireComponent(typeof(PlayerMovement))]
    public class PlayerSkill_DashSlash : MonoBehaviour
    {
        private const float PlayerCenterOffsetY = 0.65f;

        [Header("Charges & Cooldown")]
        [SerializeField] private int maxCharges = 3;
        [SerializeField] private float chargeCooldown = 3.0f;
        [SerializeField] private float maxRange = 7.5f;

        [Header("Aim & Slow-Motion Settings")]
        [SerializeField] private float slowMotionScale = 0.4f;
        [SerializeField] private float maxAimDuration = 0.8f;

        [Header("Post-Delay Durations & Slowdown")]
        [SerializeField] private float stunSolidDuration = 1.0f;
        [SerializeField] private float stunMissDuration = 1.0f;
        [SerializeField] private float stunFrontShieldDuration = 1.0f;
        [SerializeField, Range(0.1f, 1.0f)] private float postDelayMoveSpeedMultiplier = 1.0f;

        [Header("Shield Bounce Settings")]
        [SerializeField] private float shieldBounceRecoilForce = 5.5f;
        [SerializeField] private float shieldBounceRecoilDuration = 0.22f;

        [Header("Afterimage Settings")]
        [SerializeField] private Material afterimageMaterial;
        [SerializeField] private int maxAfterimageGhosts = 7;
        [SerializeField] private float afterimageSpacing = 0.90f;
        [SerializeField] private float afterimageMinAlpha = 0.20f;
        [SerializeField] private float afterimageMaxAlpha = 0.46f;
        [SerializeField] private float afterimageMinDuration = 0.28f;
        [SerializeField] private float afterimageMaxDuration = 0.48f;
        [SerializeField] private float afterimageHoldRatio = 0.06f;

        // State properties
        public int MaxCharges => maxCharges;
        public int CurrentCharges { get; private set; } = 3;
        public float ChargeTimer { get; private set; }
        public bool IsAiming { get; private set; }
        public bool IsPostDelay { get; private set; }
        public float PostDelayTimer { get; private set; }
        public float PostDelayDuration { get; private set; }
        public float PostDelayMoveSpeedMultiplier => postDelayMoveSpeedMultiplier;
        public int LastExecuteFrame { get; private set; } = -1;
        public bool IsInputBlocked { get; set; }

        private PlayerMovement playerMovement;
        private PlayerHealth playerHealth;
        private PlayerAttack playerAttack;
        private PlayerDodge playerDodge;
        private PlayerVisualFeedback playerVisualFeedback;
        private PlayerSkill_Overload playerOverload;
        private KnockbackReceiver knockbackReceiver;
        private DashSlashIndicator dashIndicator;
        private bool isScriptedAimPreview;
        private Camera mainCamera;
        private static Material sharedSparkMaterial;
        private static Material sharedTrailMaterial;
        private static Material sharedAfterimageMaterial;
        private Animator animator;
        private SpriteRenderer playerSpriteRenderer;
        private readonly List<DashPathFxBundle> fxPool = new List<DashPathFxBundle>(4);
        private static readonly int AccentColorProp = Shader.PropertyToID("_AccentColor");
        private static readonly int FlashColorProp = Shader.PropertyToID("_FlashColor");
        private static readonly int BodyColorProp = Shader.PropertyToID("_BodyColor");
        private static readonly int CoreColorProp = Shader.PropertyToID("_CoreColor");
        private static readonly int GlowBoostProp = Shader.PropertyToID("_GlowBoost");
        private static readonly RaycastHit2D[] ShieldHitBuffer = new RaycastHit2D[16];
        private static int s_EnemyLayer = -1;
        private static int s_GroundLayer = -1;
        private static int EnemyLayer => s_EnemyLayer != -1 ? s_EnemyLayer : (s_EnemyLayer = LayerMask.GetMask("Enemy"));
        private static int GroundLayer => s_GroundLayer != -1 ? s_GroundLayer : (s_GroundLayer = LayerMask.GetMask("Ground"));
        private static readonly List<RaycastHit2D> s_EnemyAimHitList = new List<RaycastHit2D>(16);
        private static readonly List<Collider2D> s_RangeOverlapColliders = new List<Collider2D>(24);
        private static readonly List<DashLockTarget> s_LockTargets = new List<DashLockTarget>(24);
        private static readonly Dictionary<IDamageable, float> s_AimedEntityDistances = new Dictionary<IDamageable, float>(16);
        private static readonly HashSet<IDamageable> s_RangeLockEntities = new HashSet<IDamageable>();
        private static readonly RaycastHit2D[] s_GroundAimHits = new RaycastHit2D[16];
        private static readonly RaycastHit2D[] s_GroundRayHits = new RaycastHit2D[16];
        private static readonly RaycastHit2D[] s_FloorProbeHits = new RaycastHit2D[8];
        private static readonly float[] s_FloorProbeXOffsets = { 0f, -0.16f, 0.16f };
        private static readonly RaycastHit2D[] s_SliceEnemyHits = new RaycastHit2D[32];
        private static readonly System.Collections.Generic.HashSet<IDamageable> s_DamagedEntities = new System.Collections.Generic.HashSet<IDamageable>();

        // Post-delay overhead red shrinking bar
        private OverheadBarVisual postDelayBar;

        private void Awake()
        {
            EnsureReferences();
            CurrentCharges = maxCharges;
            ChargeTimer = 0f;
            EnsurePostDelayUI();
        }

        private void EnsureReferences()
        {
            if (playerMovement == null) playerMovement = GetComponent<PlayerMovement>();
            if (playerHealth == null) playerHealth = GetComponent<PlayerHealth>();
            if (playerAttack == null) playerAttack = GetComponent<PlayerAttack>();
            if (playerDodge == null) playerDodge = GetComponent<PlayerDodge>();
            if (playerVisualFeedback == null) playerVisualFeedback = GetComponent<PlayerVisualFeedback>();
            if (playerOverload == null) playerOverload = GetComponent<PlayerSkill_Overload>();
            if (knockbackReceiver == null) knockbackReceiver = GetComponent<KnockbackReceiver>();
            if (animator == null) animator = GetComponent<Animator>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (playerSpriteRenderer == null)
            {
                playerSpriteRenderer = playerVisualFeedback != null ? playerVisualFeedback.PlayerSpriteRenderer : null;
                if (playerSpriteRenderer == null) playerSpriteRenderer = GetComponent<SpriteRenderer>();
                if (playerSpriteRenderer == null) playerSpriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }
            if (mainCamera == null) mainCamera = Camera.main;

            if (dashIndicator == null)
            {
                dashIndicator = GetComponentInChildren<DashSlashIndicator>();
                if (dashIndicator == null)
                {
                    GameObject indicatorObj = new GameObject("DashSlash_IndicatorRoot");
                    indicatorObj.transform.SetParent(transform, false);
                    dashIndicator = indicatorObj.AddComponent<DashSlashIndicator>();
                }
            }
        }

        private void EnsurePostDelayUI()
        {
            if (postDelayBar == null)
            {
                postDelayBar = new OverheadBarVisual(
                    transform,
                    "DashSlash_PostDelayUI",
                    new Vector3(0f, 2.08f, -0.22f),
                    0.82f,
                    0.075f,
                    new Color(1.0f, 0.16f, 0.22f, 1.0f),
                    55);
            }
        }

        private void Update()
        {
            // 1. Charge natural recharge loop
            if (CurrentCharges < maxCharges)
            {
                ChargeTimer += Time.unscaledDeltaTime;
                if (ChargeTimer >= chargeCooldown)
                {
                    ChargeTimer = 0f;
                    CurrentCharges++;
                    if (playerVisualFeedback != null)
                    {
                        playerVisualFeedback.OnDashChargeRecharged();
                    }
                }
            }
            else
            {
                ChargeTimer = 0f;
            }

            // Sync visual palette to current charge state
            if (playerVisualFeedback != null)
            {
                float progress = chargeCooldown > 0f ? (ChargeTimer / chargeCooldown) : 0f;
                playerVisualFeedback.UpdateDashChargeVisual(CurrentCharges, progress);
            }

            // 2. Post-delay timer loop
            if (IsPostDelay)
            {
                PostDelayTimer -= Time.unscaledDeltaTime;
                UpdatePostDelayUI();
                if (PostDelayTimer <= 0f)
                {
                    EndPostDelay();
                }
            }

            // 3. Aiming input handling
            HandleAimingInput();
        }

        private void HandleAimingInput()
        {
            bool blockedOrDead = IsInputBlocked
                || (playerHealth != null && playerHealth.IsDead)
                || (playerMovement != null && (playerMovement.IsInputBlocked || playerMovement.IsStunned || !playerMovement.CanMove));
            if (blockedOrDead)
            {
                if (IsAiming && !isScriptedAimPreview)
                {
                    CancelAiming();
                }
                return;
            }

            bool rightMouseDown = Mouse.current != null ? Mouse.current.rightButton.wasPressedThisFrame : Input.GetMouseButtonDown(1);
            bool rightMouseHold = Mouse.current != null ? Mouse.current.rightButton.isPressed : Input.GetMouseButton(1);
            bool rightMouseUp = Mouse.current != null ? Mouse.current.rightButton.wasReleasedThisFrame : Input.GetMouseButtonUp(1);
            bool leftMouseDown = Mouse.current != null ? Mouse.current.leftButton.wasPressedThisFrame : Input.GetMouseButtonDown(0);

            // Start aiming
            if (rightMouseDown && CurrentCharges > 0 && !IsPostDelay)
            {
                StartAiming();
            }

            // While aiming
            if (IsAiming)
            {
                if (mainCamera == null) mainCamera = Camera.main;

                Vector3 mouseScreen = Mouse.current != null ? (Vector3)Mouse.current.position.ReadValue() : Input.mousePosition;
                Vector3 mouseWorld = mainCamera != null ? mainCamera.ScreenToWorldPoint(new Vector3(mouseScreen.x, mouseScreen.y, -mainCamera.transform.position.z)) : transform.position;
                mouseWorld.z = 0f;

                Vector2 playerCenter = (Vector2)transform.position + Vector2.up * PlayerCenterOffsetY;
                Vector2 aimVector = (Vector2)mouseWorld - playerCenter;
                float currentDistance = aimVector.magnitude;
                Vector2 aimDir = currentDistance > 0.05f ? aimVector.normalized : (playerMovement != null ? new Vector2(playerMovement.FacingDirection, 0f) : Vector2.right);
                float aimAngle = Mathf.Atan2(aimDir.y, aimDir.x) * Mathf.Rad2Deg;

                // 1. Check for solid obstacles along aim line up to maxRange (walls, ceilings, regular solid platforms)
                Vector2 playerFeet = (Vector2)transform.position;
                bool hitSolidObstacle = DetectSolidWall(playerCenter, playerFeet, aimAngle, aimDir, maxRange, out RaycastHit2D closestSolidObstacle);
                float maxScanDist = hitSolidObstacle
                    ? (closestSolidObstacle.normal.y > 0.7f ? Mathf.Min(maxRange, closestSolidObstacle.distance + 0.6f) : closestSolidObstacle.distance)
                    : maxRange;

                // 2. Real-time trajectory scan for ALL enemies along aim line up to solid obstacle
                bool hasTarget = ScanAimPathEntities(playerCenter, aimDir, maxScanDist, out float distToTarget);

                // 3. Dash distance calculation: if locked on enemy, guarantee dash cuts through the target
                float dashDistance;
                if (hasTarget)
                {
                    dashDistance = Mathf.Clamp(Mathf.Max(currentDistance, distToTarget + 0.8f), 0.4f, maxRange);
                }
                else
                {
                    dashDistance = Mathf.Clamp(currentDistance, 0.4f, maxRange);
                }

                // 4. Populate range lock brackets AND exact lethal-kill cross marks for enemies that will die on cast
                BuildRangeAndKillTargets(playerCenter, playerFeet, aimDir, aimAngle, dashDistance);

                Vector2 indicatorTargetPos = playerCenter + aimDir * (hitSolidObstacle ? Mathf.Min(dashDistance, closestSolidObstacle.distance) : dashDistance);
                Vector2 targetPos = playerCenter + aimDir * dashDistance;

                if (dashIndicator != null)
                {
                    Color visorAccent = playerVisualFeedback != null ? playerVisualFeedback.ActiveAccentColor : new Color(0.15f, 0.90f, 1f, 1f);
                    dashIndicator.UpdateAimTargets(playerCenter, indicatorTargetPos, maxRange, hasTarget, s_LockTargets, visorAccent);
                }

                // Fire trigger: Left click while aiming
                if (leftMouseDown)
                {
                    ExecuteDashSlash(playerCenter, targetPos, aimDir, dashDistance);
                }
                // Cancel trigger: Right click released
                else if (rightMouseUp || !rightMouseHold)
                {
                    CancelAiming();
                }
            }
        }

        private void StartAiming()
        {
            EnsureReferences();
            if (IsInputBlocked || (playerHealth != null && playerHealth.IsDead) || (playerMovement != null && playerMovement.IsInputBlocked))
            {
                return;
            }
            if (playerAttack != null && playerAttack.IsAttacking)
            {
                playerAttack.CancelCurrentAttackState();
            }

            IsAiming = true;
            CROW.Audio.SfxManager.PlayExclusive(CROW.Audio.SfxId.DashSlashCharge, 0.88f, 0.98f, 1.02f, 0.05f, respectSlowMoPitch: false);
            if (dashIndicator != null)
            {
                dashIndicator.SetVisible(true);
            }

            if (TimeController.Instance != null)
            {
                TimeController.Instance.StartSlowMotion(slowMotionScale, maxAimDuration, () =>
                {
                    // 1.5s timeout: slow motion naturally returns to 1.0f, but aiming stays active until released
                });
            }
        }

        public void CancelAiming()
        {
            isScriptedAimPreview = false;
            CROW.Audio.SfxManager.Stop(CROW.Audio.SfxId.DashSlashCharge);
            if (!IsAiming) return;
            IsAiming = false;

            if (dashIndicator != null)
            {
                dashIndicator.SetVisible(false);
            }

            if (TimeController.Instance != null)
            {
                TimeController.Instance.StopSlowMotion();
            }
        }

        /// <summary>
        /// 연출용 돌진 베기 조준 UI(사거리 원, 조준선, 타겟 레티클, 슬로우 모션)를 실제 조작처럼 표시합니다.
        /// </summary>
        public void UpdateScriptedAimPreview(Vector2 targetEnemyPos, Vector2 currentAimPoint, bool lockedOn, bool startSlowMotion)
        {
            EnsureReferences();
            bool wasPreview = isScriptedAimPreview;
            isScriptedAimPreview = true;
            IsAiming = true;

            Vector2 playerCenter = (Vector2)transform.position + Vector2.up * PlayerCenterOffsetY;
            Vector2 delta = currentAimPoint - playerCenter;
            float dist = Mathf.Clamp(delta.magnitude, 0.4f, maxRange);
            Vector2 dir = delta.magnitude > 0.02f ? delta.normalized : Vector2.right;
            Vector2 clampedAim = playerCenter + dir * dist;

            if (dashIndicator != null)
            {
                Color visorAccent = playerVisualFeedback != null ? playerVisualFeedback.ActiveAccentColor : new Color(0.15f, 0.90f, 1f, 1f);
                float dirAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                bool hasAny = ScanAimPathEntities(playerCenter, dir, maxRange, out _);
                BuildRangeAndKillTargets(playerCenter, (Vector2)transform.position, dir, dirAngle, dist);
                if (lockedOn && s_LockTargets.Count == 0)
                {
                    s_LockTargets.Add(new DashLockTarget { EntityId = 0, Position = targetEnemyPos, IsOnAimLine = true, WillDieOnCast = true });
                }
                dashIndicator.SetVisible(true);
                dashIndicator.UpdateAimTargets(playerCenter, clampedAim, maxRange, lockedOn || hasAny, s_LockTargets, visorAccent);
            }

            if (!wasPreview && startSlowMotion && TimeController.Instance != null)
            {
                TimeController.Instance.StartSlowMotion(slowMotionScale, maxAimDuration, null);
            }
        }

        /// <summary>
        /// 연출용 자동 돌진 베기 실행(입력 잠금 및 충전 횟수 무시).
        /// afterimageDurationScale > 1f 지정 시 잔상 및 이펙트 궤적이 지정 배율만큼 오래 남습니다.
        /// </summary>
        public void TriggerScriptedDashSlashTo(Vector2 targetCenter, float afterimageDurationScale = 1f)
        {
            EnsureReferences();
            Vector2 startPos = (Vector2)transform.position + Vector2.up * PlayerCenterOffsetY;
            Vector2 delta = targetCenter - startPos;
            float dist = Mathf.Max(0.8f, delta.magnitude);
            Vector2 aimDir = dist > 0.01f ? delta.normalized : Vector2.right;
            Vector2 targetPos = startPos + aimDir * dist;

            bool prevSelfBlock = IsInputBlocked;
            bool prevMoveBlock = playerMovement != null && playerMovement.IsInputBlocked;
            IsInputBlocked = false;
            if (playerMovement != null) playerMovement.IsInputBlocked = false;
            CurrentCharges = Mathf.Max(1, CurrentCharges + 1);
            pendingAfterimageDurationScale = Mathf.Max(1f, afterimageDurationScale);

            try
            {
                ExecuteDashSlash(startPos, targetPos, aimDir, dist);
            }
            finally
            {
                pendingAfterimageDurationScale = 1f;
                IsInputBlocked = prevSelfBlock;
                if (playerMovement != null) playerMovement.IsInputBlocked = prevMoveBlock;
            }
        }

        private void ExecuteDashSlash(Vector2 startPos, Vector2 targetPos, Vector2 aimDir, float dashDistance)
        {
            EnsureReferences();
            if (IsInputBlocked || (playerHealth != null && playerHealth.IsDead) || (playerMovement != null && playerMovement.IsInputBlocked))
            {
                CancelAiming();
                return;
            }
            LastExecuteFrame = Time.frameCount;
            CurrentCharges--;
            CancelAiming();
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.DashSlashExecute, 0.98f, 0.96f, 1.04f, 0.04f, respectSlowMoPitch: false);

            if (playerAttack != null)
            {
                playerAttack.CancelCurrentAttackState();
            }
            if (playerDodge != null && playerDodge.IsDodging)
            {
                playerDodge.CancelDodge();
            }
            if (knockbackReceiver != null)
            {
                knockbackReceiver.ClearKnockback();
            }

            Vector2 startFeet = transform.position;
            if (playerMovement != null)
            {
                if (Mathf.Abs(aimDir.x) > 0.05f)
                {
                    playerMovement.FacingDirection = Mathf.Sign(aimDir.x);
                }
                playerMovement.TriggerAttackAnimation(3);
                if (animator != null && animator.isActiveAndEnabled)
                {
                    animator.Update(0f);
                }
            }

            if (playerVisualFeedback != null)
            {
                float progress = chargeCooldown > 0f ? (ChargeTimer / chargeCooldown) : 0f;
                playerVisualFeedback.UpdateDashChargeVisual(CurrentCharges, progress);
                playerVisualFeedback.PlayAttackSlash(aimDir);
            }

            float aimAngle = Mathf.Atan2(aimDir.y, aimDir.x) * Mathf.Rad2Deg;
            Vector2 playerFeet = startPos - Vector2.up * PlayerCenterOffsetY;

            // 1. Check for solid wall or FrontShield collision along trajectory (과부하 상태에서는 정면 방패 무시 및 관통)
            bool isOverloaded = playerOverload != null && playerOverload.IsOverloaded;
            bool hitSolidWall = DetectSolidWall(startPos, playerFeet, aimAngle, aimDir, dashDistance, out RaycastHit2D closestSolidWall);
            RaycastHit2D closestShieldHit = default;
            FrontShield blockedShield = null;
            bool hitFrontShield = !isOverloaded && DetectFrontShield(startPos, aimAngle, aimDir, dashDistance, out closestShieldHit, out blockedShield);
            bool blockedByFrontShield = hitFrontShield && (!hitSolidWall || closestShieldHit.distance <= closestSolidWall.distance);

            // 2. Resolve trajectory and slice enemies prior to obstacle
            if (blockedByFrontShield)
            {
                float effectiveSliceDist = Mathf.Max(0f, closestShieldHit.distance - 0.12f);
                IDamageable ignoredShieldOwner = null;
                if (blockedShield != null)
                {
                    if (blockedShield.OwnerBoss != null) ignoredShieldOwner = blockedShield.OwnerBoss;
                    else if (blockedShield.OwnerShield != null) ignoredShieldOwner = blockedShield.OwnerShield;
                }
                int killCount = SliceEnemiesAlongPath(startPos, aimAngle, aimDir, effectiveSliceDist, out int hitCount, ignoredShieldOwner);
                if (killCount > 0)
                {
                    float shieldStopDist = Mathf.Max(0f, closestShieldHit.distance - 0.42f);
                    Vector2 shieldStopCenter = startPos + aimDir * shieldStopDist;
                    Vector2 impactPoint = closestShieldHit.point != Vector2.zero
                        ? closestShieldHit.point
                        : (blockedShield != null ? (Vector2)blockedShield.transform.position : shieldStopCenter);
                    SpawnMetalSpark(impactPoint);
                    if (blockedShield != null)
                    {
                        blockedShield.NotifyDashSlashBlocked(impactPoint);
                    }

                    HandleDashArrival(shieldStopCenter, aimDir, startFeet, killCount, hitCount);
                }
                else
                {
                    HandleFrontShieldCollision(startPos, aimDir, closestShieldHit, blockedShield);
                }
            }
            else if (hitSolidWall)
            {
                bool isFloorHit = closestSolidWall.normal.y > 0.7f;
                float sliceDist = isFloorHit
                    ? Mathf.Min(dashDistance, closestSolidWall.distance + 0.6f)
                    : closestSolidWall.distance;
                int killCount = SliceEnemiesAlongPath(startPos, aimAngle, aimDir, sliceDist, out int hitCount);
                if (killCount > 0 || isFloorHit)
                {
                    float stopDist = isFloorHit
                        ? closestSolidWall.distance
                        : Mathf.Max(0.1f, closestSolidWall.distance - 0.4f);
                    Vector2 stopCenter = startPos + aimDir * stopDist;
                    if (isFloorHit && closestSolidWall.collider != null)
                    {
                        // Do NOT use collider.bounds.max.y here: CompositeCollider2D's bounds spans the entire tilemap height!
                        float floorTopY = closestSolidWall.point.y;
                        float minCenterY = floorTopY + 0.02f + PlayerCenterOffsetY;
                        if (stopCenter.y < minCenterY) stopCenter.y = minCenterY;
                    }
                    HandleDashArrival(stopCenter, aimDir, startFeet, killCount, hitCount);
                }
                else
                {
                    HandleSolidWallCollision(startPos, aimDir, startFeet, closestSolidWall);
                }
            }
            else
            {
                int killCount = SliceEnemiesAlongPath(startPos, aimAngle, aimDir, dashDistance, out int hitCount);
                HandleDashArrival(targetPos, aimDir, startFeet, killCount, hitCount);
            }

            if (playerAttack != null)
            {
                playerAttack.PlayDashSlashVfx(aimDir, aimAngle, 1.28f);
            }
            SpawnDashPathAfterimages(startFeet, (Vector2)transform.position, aimDir);
        }

        private bool DetectFrontShield(Vector2 startPos, float aimAngle, Vector2 aimDir, float dashDistance, out RaycastHit2D closestShieldHit, out FrontShield blockedShield)
        {
            closestShieldHit = default;
            blockedShield = null;
            bool foundShield = false;

            int hitCount = Physics2D.BoxCast(
                startPos,
                new Vector2(0.5f, 1.0f),
                aimAngle,
                aimDir,
                ContactFilter2D.noFilter,
                ShieldHitBuffer,
                dashDistance);

            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = ShieldHitBuffer[i].collider;
                if (col == null || col.gameObject == gameObject) continue;

                FrontShield shield = col.GetComponent<FrontShield>();
                if (shield == null) continue;

                if (!shield.BlocksDashSlash(startPos, aimDir)) continue;

                if (!foundShield || ShieldHitBuffer[i].distance < closestShieldHit.distance)
                {
                    closestShieldHit = ShieldHitBuffer[i];
                    blockedShield = shield;
                    foundShield = true;
                }
            }

            return foundShield;
        }

        private bool DetectSolidWall(Vector2 startPos, Vector2 playerFeet, float aimAngle, Vector2 aimDir, float dashDistance, out RaycastHit2D closestSolidWall)
        {
            closestSolidWall = default;
            int hitCount = Physics2DQuery.BoxCast(startPos, new Vector2(0.35f, 0.35f), 0f, aimDir, s_GroundAimHits, dashDistance, GroundLayer);
            bool hitSolidWall = false;
            bool skippedOverlap = false;

            EvaluateSolidHits(s_GroundAimHits, hitCount, playerFeet, aimDir, 0.02f, ref hitSolidWall, ref closestSolidWall, ref skippedOverlap);

            // Physics2D returns only one closest hit per CompositeCollider2D: if the box started touching an edge (distance <= 0.02),
            // cast a center-line ray slightly ahead so distant floors/walls on the same CompositeCollider2D are never skipped.
            if (skippedOverlap && dashDistance > 0.05f)
            {
                const float nudge = 0.04f;
                int rayCount = Physics2D.RaycastNonAlloc(startPos + aimDir * nudge, aimDir, s_GroundRayHits, dashDistance - nudge, GroundLayer);
                bool unusedOverlap = false;
                EvaluateSolidHits(s_GroundRayHits, rayCount, playerFeet, aimDir, 0.005f, ref hitSolidWall, ref closestSolidWall, ref unusedOverlap, nudge);
            }

            return hitSolidWall;
        }

        private bool ScanAimPathEntities(Vector2 playerCenter, Vector2 aimDir, float maxScanDist, out float closestAimDist)
        {
            closestAimDist = float.MaxValue;
            bool hasAimTarget = false;

            ContactFilter2D enemyFilter = new ContactFilter2D();
            enemyFilter.SetLayerMask(EnemyLayer);
            enemyFilter.useLayerMask = true;
            enemyFilter.useTriggers = true;

            s_EnemyAimHitList.Clear();
            s_AimedEntityDistances.Clear();
            int aimCount = Physics2D.BoxCast(playerCenter, new Vector2(0.7f, 1.25f), 0f, aimDir, enemyFilter, s_EnemyAimHitList, maxScanDist);
            for (int i = 0; i < aimCount; i++)
            {
                Collider2D col = s_EnemyAimHitList[i].collider;
                if (col == null || col.gameObject == gameObject) continue;

                IDamageable dmg = col.GetComponentInParent<IDamageable>();
                if (dmg != null && !dmg.IsDead && StageSectorManager.IsPositionUnlocked(col.bounds.center))
                {
                    float d = s_EnemyAimHitList[i].distance;
                    if (!s_AimedEntityDistances.TryGetValue(dmg, out float prevD) || d < prevD)
                    {
                        s_AimedEntityDistances[dmg] = d;
                    }
                    if (!hasAimTarget || d < closestAimDist)
                    {
                        hasAimTarget = true;
                        closestAimDist = d;
                    }
                }
            }

            return hasAimTarget;
        }

        private void BuildRangeAndKillTargets(Vector2 playerCenter, Vector2 playerFeet, Vector2 aimDir, float aimAngle, float dashDistance)
        {
            bool isOverloaded = playerOverload != null && playerOverload.IsOverloaded;
            bool hitSolidWall = DetectSolidWall(playerCenter, playerFeet, aimAngle, aimDir, dashDistance, out RaycastHit2D closestSolidWall);
            RaycastHit2D closestShieldHit = default;
            FrontShield blockedShield = null;
            bool hitFrontShield = !isOverloaded && DetectFrontShield(playerCenter, aimAngle, aimDir, dashDistance, out closestShieldHit, out blockedShield);
            bool blockedByFrontShield = hitFrontShield && (!hitSolidWall || closestShieldHit.distance <= closestSolidWall.distance);

            float lethalSliceDist = dashDistance;
            IDamageable ignoredShieldOwner = null;
            if (blockedByFrontShield)
            {
                lethalSliceDist = Mathf.Max(0f, closestShieldHit.distance - 0.12f);
                if (blockedShield != null)
                {
                    if (blockedShield.OwnerBoss != null) ignoredShieldOwner = blockedShield.OwnerBoss;
                    else if (blockedShield.OwnerShield != null) ignoredShieldOwner = blockedShield.OwnerShield;
                }
            }
            else if (hitSolidWall)
            {
                lethalSliceDist = closestSolidWall.normal.y > 0.7f
                    ? Mathf.Min(dashDistance, closestSolidWall.distance + 0.6f)
                    : closestSolidWall.distance;
            }

            ContactFilter2D enemyFilter = new ContactFilter2D();
            enemyFilter.SetLayerMask(EnemyLayer);
            enemyFilter.useLayerMask = true;
            enemyFilter.useTriggers = true;

            s_RangeOverlapColliders.Clear();
            s_RangeLockEntities.Clear();
            s_LockTargets.Clear();

            int rangeCount = Physics2D.OverlapCircle(playerCenter, maxRange, enemyFilter, s_RangeOverlapColliders);
            for (int i = 0; i < rangeCount; i++)
            {
                Collider2D col = s_RangeOverlapColliders[i];
                if (col == null || col.gameObject == gameObject) continue;

                IDamageable dmg = col.GetComponentInParent<IDamageable>();
                if (dmg == null || dmg.IsDead) continue;

                Component dmgComp = dmg as Component;
                Vector2 pos = col.bounds.center;
                if (dmgComp != null && col.gameObject != dmgComp.gameObject && dmgComp.TryGetComponent<Collider2D>(out Collider2D rootCol))
                {
                    pos = rootCol.bounds.center;
                }

                if (!StageSectorManager.IsPositionUnlocked(pos)) continue;
                if (!s_RangeLockEntities.Add(dmg)) continue;

                bool isOnAimLine = s_AimedEntityDistances.TryGetValue(dmg, out float aimHitDist);
                bool willDieOnCast = isOnAimLine
                    && aimHitDist <= lethalSliceDist + 0.05f
                    && dmg != ignoredShieldOwner
                    && WillEntityDieFromDashSlash(dmg, playerCenter, aimDir, isOverloaded);

                int entityId = dmgComp != null ? dmgComp.gameObject.GetInstanceID() : col.gameObject.GetInstanceID();
                s_LockTargets.Add(new DashLockTarget
                {
                    EntityId = entityId,
                    Position = pos,
                    IsOnAimLine = isOnAimLine,
                    WillDieOnCast = willDieOnCast
                });
            }
        }

        private static bool WillEntityDieFromDashSlash(IDamageable dmg, Vector2 playerCenter, Vector2 aimDir, bool isOverloaded)
        {
            if (dmg == null || dmg.IsDead) return false;
            if (dmg is EnemyBase enemy) return enemy.WillDieFromDashSlash(playerCenter, aimDir, isOverloaded);
            if (dmg is CROW.Boss.BossSecurityRobot boss) return boss.WillDieFromDashSlash();
            return true;
        }

        private static void EvaluateSolidHits(
            RaycastHit2D[] hits,
            int hitCount,
            Vector2 playerFeet,
            Vector2 aimDir,
            float minDistance,
            ref bool hitSolidWall,
            ref RaycastHit2D closestSolidWall,
            ref bool skippedOverlap,
            float distanceOffset = 0f)
        {
            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = hits[i].collider;
                if (col == null || col.isTrigger) continue;

                // 1. 하강 이동이 가능한 일방향 관통 발판(PlatformEffector2D) 및 계단(StairPlatform)은 관통 허용
                if (col.usedByEffector || CROW.Environment.StairPlatform.IsStairCollider(col)) continue;

                // 2. 이미 겹쳐 있는 콜라이더(distance <= minDistance)는 시작 위치 자체의 오버랩이므로 충돌 제외
                if (hits[i].distance <= minDistance)
                {
                    skippedOverlap = true;
                    continue;
                }

                // 3. 지표면 법선(normal)이 대시 진행 방향(-aimDir)과 마주보는지 확인
                float opposition = Vector2.Dot(hits[i].normal, -aimDir);
                if (opposition <= 0.15f) continue;

                // 4. 지상에서 수평 대시 시 현재 서 있는 바닥 타일 이음새 오감지 방지 (실질적 하향 조준은 항상 바닥 감지)
                if (hits[i].normal.y > 0.7f && hits[i].point.y <= playerFeet.y + 0.12f && aimDir.y >= -0.05f)
                {
                    continue;
                }

                RaycastHit2D candidate = hits[i];
                if (distanceOffset > 0f)
                {
                    candidate.distance += distanceOffset;
                }

                if (!hitSolidWall || candidate.distance < closestSolidWall.distance)
                {
                    closestSolidWall = candidate;
                    hitSolidWall = true;
                }
            }
        }

        private int SliceEnemiesAlongPath(Vector2 startPos, float aimAngle, Vector2 aimDir, float effectiveSliceDist, out int hitCount, IDamageable ignoredDamageable = null)
        {
            Vector2 scanStart = startPos - aimDir * 0.2f;
            float scanDist = effectiveSliceDist + 0.2f;
            int rayHitCount = Physics2DQuery.BoxCast(scanStart, new Vector2(0.7f, 1.25f), 0f, aimDir, s_SliceEnemyHits, scanDist, EnemyLayer);
            int killCount = 0;
            hitCount = 0;
            s_DamagedEntities.Clear();
            if (ignoredDamageable != null)
            {
                s_DamagedEntities.Add(ignoredDamageable);
            }

            for (int i = 0; i < rayHitCount; i++)
            {
                Collider2D col = s_SliceEnemyHits[i].collider;
                if (col == null || col.gameObject == gameObject) continue;

                IDamageable damageable = col.GetComponentInParent<IDamageable>();
                if (damageable != null && !damageable.IsDead && StageSectorManager.IsPositionUnlocked(col.bounds.center) && s_DamagedEntities.Add(damageable))
                {
                    bool isOverloadHit = playerOverload != null && playerOverload.IsOverloaded;
                    HitInfo hit = new HitInfo
                    {
                        Attacker = OwnerType.Player,
                        AttackType = AttackType.Melee,
                        HitDirection = aimDir,
                        KnockbackForce = 6.0f,
                        HitPoint = col.bounds.center,
                        IgnoresGuard = isOverloadHit,
                        IsOverload = isOverloadHit
                    };
                    damageable.TakeDamage(hit);
                    hitCount++;

                    Color accent = playerVisualFeedback != null ? playerVisualFeedback.ActiveAccentColor : new Color(0.2f, 1f, 1f, 1f);
                    CombatImpactFeedback.PlayEnemyHitImpact(hit.HitPoint, aimDir, accent, damageable.IsDead);

                    // Only count as kill if the enemy is actually dead!
                    if (damageable.IsDead)
                    {
                        killCount++;
                    }
                }
            }

            return killCount;
        }

        private void HandleFrontShieldCollision(Vector2 startPos, Vector2 aimDir, RaycastHit2D closestShieldHit, FrontShield blockedShield)
        {
            float shieldStopDist = Mathf.Max(0f, closestShieldHit.distance - 0.42f);
            Vector2 shieldStopCenter = startPos + aimDir * shieldStopDist;
            Vector2 shieldStopFeet = shieldStopCenter - Vector2.up * PlayerCenterOffsetY;

            // 반동 방향 계산: 방패 전면 바깥쪽 방향으로 튕겨나감
            float recoilDirX = Mathf.Abs(aimDir.x) >= 0.1f ? -Mathf.Sign(aimDir.x) : 1f;
            if (Mathf.Abs(aimDir.x) < 0.1f && blockedShield != null)
            {
                if (blockedShield.OwnerShield != null) recoilDirX = blockedShield.OwnerShield.FacingDirection;
                else if (blockedShield.OwnerBoss != null) recoilDirX = blockedShield.OwnerBoss.FacingDirection;
            }
            Vector2 recoilDir = new Vector2(recoilDirX, 0.25f);

            // 1. 보스 정면 방패 충돌 시: 방패 방어 및 플레이어 튕겨남 + 후딜레이 감속 적용
            if (blockedShield != null && blockedShield.OwnerBoss != null && blockedShield.OwnerBoss.IsFrontShieldActive)
            {
                CROW.Boss.BossSecurityRobot boss = blockedShield.OwnerBoss;
                float frontDir = boss.FacingDirection;
                float minFrontX = boss.transform.position.x + frontDir * 1.15f;
                if (frontDir < 0f && shieldStopFeet.x > minFrontX)
                {
                    shieldStopFeet.x = minFrontX;
                }
                else if (frontDir > 0f && shieldStopFeet.x < minFrontX)
                {
                    shieldStopFeet.x = minFrontX;
                }

                transform.position = new Vector3(shieldStopFeet.x, shieldStopFeet.y, transform.position.z);
                if (TryGetComponent<Rigidbody2D>(out Rigidbody2D bossStopRb))
                {
                    bossStopRb.position = shieldStopFeet;
                }

                Vector2 bossImpactPoint = closestShieldHit.point != Vector2.zero
                    ? closestShieldHit.point
                    : (blockedShield != null ? (Vector2)blockedShield.transform.position : shieldStopCenter);

                SpawnMetalSpark(bossImpactPoint);
                blockedShield.NotifyDashSlashBlocked(bossImpactPoint);

                if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.08f, 0.02f);
                if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.26f, 0.16f);

                if (knockbackReceiver != null)
                {
                    knockbackReceiver.ApplyKnockback(recoilDir, shieldBounceRecoilForce, shieldBounceRecoilDuration);
                }

                StartPostDelay(stunFrontShieldDuration);
                return;
            }

            // 2. 일반 방패병(EnemyShield) 정면 방패 충돌 시: 방패 방어(파괴 불가) 및 플레이어 약간 튕겨남 + 후딜레이 감속
            if (blockedShield != null && blockedShield.OwnerShield != null)
            {
                EnemyShield owner = blockedShield.OwnerShield;
                float frontDir = owner.FacingDirection;
                float minFrontX = owner.transform.position.x + frontDir * 0.78f;
                if (frontDir < 0f && shieldStopFeet.x > minFrontX)
                {
                    shieldStopFeet.x = minFrontX;
                }
                else if (frontDir > 0f && shieldStopFeet.x < minFrontX)
                {
                    shieldStopFeet.x = minFrontX;
                }
            }

            transform.position = new Vector3(shieldStopFeet.x, shieldStopFeet.y, transform.position.z);
            if (TryGetComponent<Rigidbody2D>(out Rigidbody2D rb))
            {
                rb.position = shieldStopFeet;
            }

            Vector2 impactPoint = closestShieldHit.point != Vector2.zero
                ? closestShieldHit.point
                : (blockedShield != null ? (Vector2)blockedShield.transform.position : shieldStopCenter);

            SpawnMetalSpark(impactPoint);
            if (blockedShield != null)
            {
                blockedShield.NotifyDashSlashBlocked(impactPoint);
            }

            if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.08f, 0.02f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.26f, 0.16f);

            // 방패 반동 튕겨남
            if (knockbackReceiver != null)
            {
                knockbackReceiver.ApplyKnockback(recoilDir, shieldBounceRecoilForce, shieldBounceRecoilDuration);
            }

            // 후딜레이 적용 (이동 감속 + 공격/회피/대시 봉인)
            StartPostDelay(stunFrontShieldDuration);
        }

        private Vector2 ClampFeetAboveSolidGround(Vector2 desiredFeet, Vector2 startFeet, Vector2 aimDir)
        {
            float probeTopY = Mathf.Max(startFeet.y, desiredFeet.y) + 0.35f;
            float probeBottomY = desiredFeet.y - 0.12f;
            float probeDistance = probeTopY - probeBottomY;
            if (probeDistance <= 0.05f) return desiredFeet;

            float bestFloorY = float.NegativeInfinity;
            bool foundFloor = false;

            for (int xIdx = 0; xIdx < s_FloorProbeXOffsets.Length; xIdx++)
            {
                if (xIdx > 0 && foundFloor) break;

                Vector2 origin = new Vector2(desiredFeet.x + s_FloorProbeXOffsets[xIdx], probeTopY);
                int hitCount = Physics2D.RaycastNonAlloc(origin, Vector2.down, s_FloorProbeHits, probeDistance, GroundLayer);
                for (int i = 0; i < hitCount; i++)
                {
                    Collider2D col = s_FloorProbeHits[i].collider;
                    if (col == null || col.isTrigger) continue;
                    if (col.usedByEffector || CROW.Environment.StairPlatform.IsStairCollider(col)) continue;
                    if (s_FloorProbeHits[i].distance <= 0.002f) continue;
                    if (s_FloorProbeHits[i].normal.y <= 0.7f) continue;
                    if (aimDir.y > 0.05f && s_FloorProbeHits[i].point.y > startFeet.y + 0.20f) continue;

                    if (!foundFloor || s_FloorProbeHits[i].point.y > bestFloorY)
                    {
                        bestFloorY = s_FloorProbeHits[i].point.y;
                        foundFloor = true;
                    }
                }
            }

            if ( foundFloor)
            {
                float minFeetY = bestFloorY + 0.02f;
                if (desiredFeet.y < minFeetY)
                {
                    desiredFeet.y = minFeetY;
                }
            }

            if (StageSectorManager.Instance != null)
            {
                desiredFeet = StageSectorManager.Instance.ClampPlayerPositionToActiveSector(desiredFeet);
            }

            return desiredFeet;
        }

        private void HandleSolidWallCollision(Vector2 startPos, Vector2 aimDir, Vector2 startFeet, RaycastHit2D closestSolidWall)
        {
            float wallStopDist = Mathf.Max(0.1f, closestSolidWall.distance - 0.4f);
            Vector2 wallStopCenter = startPos + aimDir * wallStopDist;
            Vector2 wallStopFeet = ClampFeetAboveSolidGround(wallStopCenter - Vector2.up * PlayerCenterOffsetY, startFeet, aimDir);
            transform.position = new Vector3(wallStopFeet.x, wallStopFeet.y, transform.position.z);
            if (TryGetComponent<Rigidbody2D>(out Rigidbody2D rb))
            {
                rb.position = wallStopFeet;
                rb.linearVelocity = Vector2.zero;
            }
            Physics2D.SyncTransforms();

            // Metal sparks and camera shake
            SpawnMetalSpark(closestSolidWall.point);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.22f, 0.15f);

            // Apply recoil knockback
            if (knockbackReceiver != null)
            {
                knockbackReceiver.ApplyKnockback(-aimDir, 3.5f, 0.2f);
            }

            // 1.0s Post-Delay stun on solid wall collision
            StartPostDelay(stunSolidDuration);
        }

        private void HandleDashArrival(Vector2 targetPos, Vector2 aimDir, Vector2 startFeet, int killCount, int hitCount)
        {
            Vector2 targetFeet = ClampFeetAboveSolidGround(targetPos - Vector2.up * PlayerCenterOffsetY, startFeet, aimDir);

            transform.position = new Vector3(targetFeet.x, targetFeet.y, transform.position.z);
            if (TryGetComponent<Rigidbody2D>(out Rigidbody2D rb))
            {
                rb.position = targetFeet;
                rb.linearVelocity = Vector2.zero;
            }
            Physics2D.SyncTransforms();

            if (knockbackReceiver != null)
            {
                knockbackReceiver.ClearKnockback();
            }

            if (playerMovement != null)
            {
                if (Mathf.Abs(aimDir.x) > 0.05f)
                {
                    playerMovement.FacingDirection = Mathf.Sign(aimDir.x);
                }
                playerMovement.RefreshGrounded();
            }

            if (killCount > 0)
            {
                // Kill Success: 0s Post-Delay + crisp freeze then explosive 1.0x snap!
                float extraStop = Mathf.Min(0.045f, (killCount - 1) * 0.018f);
                float extraShake = Mathf.Min(0.22f, (killCount - 1) * 0.06f);
                if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.075f + extraStop, 0.01f, 0f);
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.Shake(0.72f + extraShake, 0.23f);
                    CameraFollow.Instance.DirectionalKick(aimDir, 0.45f, 0.18f, 2.2f);
                    CameraFollow.Instance.MicroZoomPunch(-0.26f, 0.21f);
                }
                EndPostDelay();
            }
            else
            {
                // Failed to Kill (Missed Air OR Guard Blocked/Survived): 1.0s Post-Delay!
                if (hitCount > 0 && TimeController.Instance != null) TimeController.Instance.DoHitStop(0.045f, 0.015f, 0f);
                if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(hitCount > 0 ? 0.40f : 0.18f, hitCount > 0 ? 0.15f : 0.10f);
                StartPostDelay(stunMissDuration);
            }
        }

        private void StartPostDelay(float duration)
        {
            IsPostDelay = true;
            PostDelayDuration = duration;
            PostDelayTimer = duration;

            EnsurePostDelayUI();
            if (postDelayBar != null)
            {
                postDelayBar.SetVisible(true);
                UpdatePostDelayUI();
            }
        }

        private void EndPostDelay()
        {
            IsPostDelay = false;
            PostDelayTimer = 0f;
            postDelayBar?.SetVisible(false);
        }

        private void UpdatePostDelayUI()
        {
            if (postDelayBar == null || postDelayBar.Root == null || !postDelayBar.Root.activeSelf) return;

            float ratio = PostDelayDuration > 0f ? Mathf.Clamp01(PostDelayTimer / PostDelayDuration) : 0f;
            postDelayBar.SetNormalizedValue(ratio);
        }

        private void SpawnMetalSpark(Vector2 pos)
        {
            CROW.Combat.Hitbox.SpawnSparkEffect(pos, new Color(1f, 0.9f, 0.3f, 1f), 0.55f, 0.14f, SparkKind.Hit);
        }

        private Material ResolveAfterimageMaterial()
        {
            if (afterimageMaterial != null) return afterimageMaterial;
            if (sharedAfterimageMaterial == null)
            {
                Shader sh = Shader.Find("Crow/2D/DashAfterimage");
                if (sh != null) sharedAfterimageMaterial = new Material(sh);
            }
            if (sharedAfterimageMaterial != null) return sharedAfterimageMaterial;
            return playerSpriteRenderer != null ? playerSpriteRenderer.sharedMaterial : null;
        }

        private void SpawnDashPathAfterimages(Vector2 startFeet, Vector2 endFeet, Vector2 aimDir)
        {
            if (!Application.isPlaying) return;

            float pathLength = Vector2.Distance(startFeet, endFeet);
            Vector2 normAim = aimDir.sqrMagnitude > 0.001f ? aimDir.normalized : Vector2.right;
            Vector2 dir = pathLength >= 0.10f ? (endFeet - startFeet) / pathLength : normAim;
            Vector2 perp = new Vector2(-normAim.y, normAim.x);
            Vector2 startCenter = startFeet + Vector2.up * PlayerCenterOffsetY;
            Vector2 endCenter = endFeet + Vector2.up * PlayerCenterOffsetY;
            Vector2 beamStart = pathLength >= 0.25f ? startCenter : endCenter - normAim * 0.45f;
            Vector2 strikeCenter = endCenter + normAim * 0.85f;

            Color accent = playerVisualFeedback != null ? playerVisualFeedback.ActiveAccentColor : new Color(0.15f, 0.90f, 1f, 1f);
            Color hotAccent = Color.Lerp(accent, Color.white, 0.60f);

            if (sharedTrailMaterial == null)
            {
                Shader sh = Shader.Find("Sprites/Default");
                if (sh == null) sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (sh != null) sharedTrailMaterial = new Material(sh);
            }

            DashPathFxBundle bundle = AcquireFxBundle();
            if (bundle.routine != null)
            {
                StopCoroutine(bundle.routine);
                bundle.routine = null;
            }
            bundle.isInUse = true;
            bundle.durationScale = pendingAfterimageDurationScale;
            bundle.holdRatioOverride = bundle.durationScale > 1.05f ? 0.45f : -1f;
            bundle.root.SetActive(true);

            int baseSort = playerSpriteRenderer != null ? playerSpriteRenderer.sortingOrder : 10;
            int sortLayerId = playerSpriteRenderer != null ? playerSpriteRenderer.sortingLayerID : 0;
            bool flipX = Mathf.Abs(normAim.x) > 0.05f ? normAim.x < 0f : (playerSpriteRenderer != null && playerSpriteRenderer.flipX);
            float ghostAngle = flipX
                ? Mathf.Atan2(-normAim.y, -normAim.x) * Mathf.Rad2Deg
                : Mathf.Atan2(normAim.y, normAim.x) * Mathf.Rad2Deg;
            Quaternion ghostRot = Quaternion.Euler(0f, 0f, ghostAngle);
            Vector3 chestOffset = ghostRot * new Vector3(0f, PlayerCenterOffsetY, 0f);

            // 1. Spaced Silhouette Afterimages (dense, high-contrast neon phantoms along aimDir)
            int activeGhostCount = 0;
            if (playerSpriteRenderer != null && playerSpriteRenderer.sprite != null)
            {
                int ghostLimit = Mathf.Clamp(maxAfterimageGhosts, 1, MaxPathGhosts);
                activeGhostCount = pathLength >= 0.25f
                    ? Mathf.Clamp(Mathf.RoundToInt(pathLength / Mathf.Max(0.25f, afterimageSpacing)) + 1, 3, ghostLimit)
                    : 1;
                Sprite ghostSprite = playerSpriteRenderer.sprite;
                Material ghostMat = ResolveAfterimageMaterial();
                bool usesCustomAfterimage = ghostMat != null && ghostMat.HasProperty(BodyColorProp);
                Vector3 baseScale = playerSpriteRenderer.transform.lossyScale;
                Color linAccent = accent.linear;

                for (int i = 0; i < activeGhostCount; i++)
                {
                    float t = activeGhostCount > 1 ? (float)i / (activeGhostCount - 1) : 1f;
                    float pathU = activeGhostCount > 1 ? Mathf.Lerp(0.00f, 0.88f, t) : 0.35f;
                    Vector2 beamPos = Vector2.Lerp(beamStart, endCenter, pathU);

                    GhostSlot ghost = bundle.ghosts[i];
                    ghost.obj.SetActive(true);
                    ghost.obj.transform.rotation = ghostRot;
                    ghost.obj.transform.localScale = baseScale;
                    ghost.obj.transform.position = new Vector3(
                        beamPos.x - chestOffset.x,
                        beamPos.y - chestOffset.y,
                        transform.position.z + 0.01f * (activeGhostCount - i)
                    );

                    SpriteRenderer sr = ghost.sr;
                    sr.enabled = true;
                    sr.sprite = ghostSprite;
                    sr.flipX = flipX;
                    sr.sharedMaterial = ghostMat;
                    sr.sortingLayerID = sortLayerId;
                    sr.sortingOrder = baseSort - (activeGhostCount - i);

                    float baseMinAlpha = bundle.durationScale > 1.05f ? Mathf.Max(afterimageMinAlpha, 0.45f) : afterimageMinAlpha;
                    float baseMaxAlpha = bundle.durationScale > 1.05f ? Mathf.Max(afterimageMaxAlpha, 0.86f) : afterimageMaxAlpha;
                    float initialAlpha = Mathf.Lerp(baseMinAlpha, baseMaxAlpha, Mathf.Pow(t, 0.90f));
                    sr.color = new Color(1f, 1f, 1f, initialAlpha);

                    Color bodyTint = Color.Lerp(accent * 0.78f, accent * 1.05f, t);
                    Color coreTint = Color.Lerp(accent, Color.white, 0.45f);
                    ghost.pb.Clear();
                    if (usesCustomAfterimage)
                    {
                        ghost.pb.SetColor(BodyColorProp, bodyTint.linear);
                        ghost.pb.SetColor(CoreColorProp, coreTint.linear);
                        ghost.pb.SetFloat(GlowBoostProp, Mathf.Lerp(0.85f, 1.10f, t));
                    }
                    else
                    {
                        Color linTint = bodyTint.linear;
                        ghost.pb.SetColor(AccentColorProp, linAccent);
                        ghost.pb.SetColor(FlashColorProp, new Color(linTint.r, linTint.g, linTint.b, Mathf.Lerp(0.75f, 0.92f, t)));
                    }
                    sr.SetPropertyBlock(ghost.pb);

                    ghost.baseScale = baseScale;
                    ghost.initialAlpha = initialAlpha;
                    ghost.fadeDuration = Mathf.Lerp(afterimageMinDuration, afterimageMaxDuration, t) * bundle.durationScale;
                }
            }
            for (int i = activeGhostCount; i < MaxPathGhosts; i++)
            {
                bundle.ghosts[i].obj.SetActive(false);
            }
            bundle.activeGhostCount = activeGhostCount;

            int ribbonBehindOrder = baseSort - activeGhostCount - 2;

            // 2. Main Issen Neon Beam (index 0, layered behind silhouettes so ghosts stay unobstructed)
            RibbonSlot mainBeam = bundle.ribbons[0];
            mainBeam.lr.sortingLayerID = sortLayerId;
            mainBeam.lr.sortingOrder = ribbonBehindOrder;
            mainBeam.lr.widthMultiplier = 1f;
            mainBeam.lr.enabled = true;
            FillPathGradient(mainBeam, accent, hotAccent, 0.04f, 0.32f, 0.78f, 0.85f, 0.18f);
            for (int i = 0; i < 6; i++)
            {
                float u = i / 5f;
                Vector2 pt = Vector2.Lerp(beamStart, strikeCenter, u);
                mainBeam.lr.SetPosition(i, new Vector3(pt.x, pt.y, 0.04f));
            }

            // 3. Inner Pure-White Razor Core (index 1, crisp blade line slicing over silhouettes)
            RibbonSlot coreBeam = bundle.ribbons[1];
            coreBeam.lr.sortingLayerID = sortLayerId;
            coreBeam.lr.sortingOrder = baseSort + 1;
            coreBeam.lr.widthMultiplier = 1f;
            coreBeam.lr.enabled = true;
            FillPathGradient(coreBeam, Color.white, Color.white, 0.01f, 0.24f, 0.95f, 1.00f, 0.18f);
            for (int i = 0; i < 6; i++)
            {
                float u = i / 5f;
                Vector2 pt = Vector2.Lerp(beamStart, strikeCenter, u);
                coreBeam.lr.SetPosition(i, new Vector3(pt.x, pt.y, -0.06f));
            }

            // 4. Dual Supersonic Wind-Shear Side Streaks (index 2, 3)
            for (int sIdx = 0; sIdx < 2; sIdx++)
            {
                float sideSign = sIdx == 0 ? -1f : 1f;
                float offset = sideSign * 0.27f;
                Vector2 sPt = Vector2.Lerp(beamStart, strikeCenter, sideSign > 0 ? 0.16f : 0.24f) + perp * offset;
                Vector2 ePt = strikeCenter + normAim * 0.32f + perp * (offset * 0.42f);

                RibbonSlot side = bundle.ribbons[2 + sIdx];
                side.lr.sortingLayerID = sortLayerId;
                side.lr.sortingOrder = ribbonBehindOrder;
                side.lr.widthMultiplier = 1f;
                side.lr.enabled = true;
                FillPathGradient(side, accent, Color.white, 0.03f, 0.32f, 0.88f, 0.88f, 0.14f);
                side.lr.SetPosition(0, new Vector3(sPt.x, sPt.y, 0.04f));
                side.lr.SetPosition(1, new Vector3((sPt.x + ePt.x) * 0.5f, (sPt.y + ePt.y) * 0.5f, 0.04f));
                side.lr.SetPosition(2, new Vector3(ePt.x, ePt.y, 0.04f));
            }

            // 5. Crisp Forward Arrival Cross-Slash Flare (index 4, 5)
            for (int cIdx = 0; cIdx < 2; cIdx++)
            {
                float angDeg = cIdx == 0 ? 32f : -32f;
                Vector2 rotDir = Quaternion.Euler(0f, 0f, angDeg) * normAim;

                RibbonSlot cross = bundle.ribbons[4 + cIdx];
                cross.lr.sortingLayerID = sortLayerId;
                cross.lr.sortingOrder = baseSort + 2;
                cross.lr.widthMultiplier = 1f;
                cross.lr.enabled = true;
                FillPathGradient(cross, hotAccent, Color.white, 0.15f, 0.95f, 1.0f, 0.95f, 0.15f);
                Vector2 c0 = strikeCenter - rotDir * 0.55f;
                Vector2 c1 = strikeCenter + rotDir * 0.55f;
                cross.lr.SetPosition(0, new Vector3(c0.x, c0.y, -0.07f));
                cross.lr.SetPosition(1, new Vector3(strikeCenter.x, strikeCenter.y, -0.07f));
                cross.lr.SetPosition(2, new Vector3(c1.x, c1.y, -0.07f));
            }

            // Arrival-weighted skill spark bursts ahead of CROW
            CROW.Combat.Hitbox.SpawnSparkEffect(Vector2.Lerp(beamStart, strikeCenter, 0.72f), accent, 0.44f, 0.14f, SparkKind.Skill);
            CROW.Combat.Hitbox.SpawnSparkEffect(strikeCenter, hotAccent, 0.60f, 0.18f, SparkKind.Skill);

            bundle.routine = StartCoroutine(AnimateDashPathRoutine(bundle));
        }

        private const int MaxPathGhosts = 12;
        private const int PathRibbonCount = 6;
        private float pendingAfterimageDurationScale = 1f;

        private DashPathFxBundle AcquireFxBundle()
        {
            for (int i = 0; i < fxPool.Count; i++)
            {
                if (fxPool[i] != null && fxPool[i].root != null && !fxPool[i].isInUse)
                {
                    return fxPool[i];
                }
            }

            GameObject root = new GameObject("DashSlash_PathAfterimageFX");
            var bundle = new DashPathFxBundle
            {
                root = root,
                ghosts = new GhostSlot[MaxPathGhosts],
                ribbons = new RibbonSlot[PathRibbonCount]
            };

            for (int i = 0; i < MaxPathGhosts; i++)
            {
                GameObject gObj = new GameObject($"Ghost_{i}");
                gObj.transform.SetParent(root.transform, false);
                bundle.ghosts[i] = new GhostSlot
                {
                    obj = gObj,
                    sr = gObj.AddComponent<SpriteRenderer>(),
                    pb = new MaterialPropertyBlock()
                };
            }

            AnimationCurve mainWidth = new AnimationCurve(
                new Keyframe(0.00f, 0.02f),
                new Keyframe(0.45f, 0.09f),
                new Keyframe(0.86f, 0.25f),
                new Keyframe(1.00f, 0.015f)
            );
            AnimationCurve coreWidth = new AnimationCurve(
                new Keyframe(0.00f, 0.005f),
                new Keyframe(0.55f, 0.035f),
                new Keyframe(0.88f, 0.085f),
                new Keyframe(1.00f, 0.008f)
            );
            AnimationCurve sideWidth = new AnimationCurve(
                new Keyframe(0.00f, 0.012f),
                new Keyframe(0.80f, 0.055f),
                new Keyframe(1.00f, 0.008f)
            );
            AnimationCurve crossWidth = new AnimationCurve(
                new Keyframe(0f, 0.008f),
                new Keyframe(0.5f, 0.075f),
                new Keyframe(1f, 0.008f)
            );

            bundle.ribbons[0] = CreatePooledRibbon(root, "MainIssenBeam", 6, mainWidth, 0.38f);
            bundle.ribbons[1] = CreatePooledRibbon(root, "CoreWhiteBeam", 6, coreWidth, 0.32f);
            bundle.ribbons[2] = CreatePooledRibbon(root, "SideStreak_Bot", 3, sideWidth, 0.28f);
            bundle.ribbons[3] = CreatePooledRibbon(root, "SideStreak_Top", 3, sideWidth, 0.28f);
            bundle.ribbons[4] = CreatePooledRibbon(root, "ArrivalCross_32", 3, crossWidth, 0.24f);
            bundle.ribbons[5] = CreatePooledRibbon(root, "ArrivalCross_-32", 3, crossWidth, 0.24f);

            root.SetActive(false);
            fxPool.Add(bundle);
            return bundle;
        }

        private RibbonSlot CreatePooledRibbon(
            GameObject parent, string name, int posCount,
            AnimationCurve widthCurve, float fadeDuration)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent.transform, false);
            var lr = obj.AddComponent<LineRenderer>();
            lr.material = sharedTrailMaterial;
            lr.useWorldSpace = true;
            lr.loop = false;
            lr.positionCount = posCount;
            lr.widthCurve = widthCurve;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;

            return new RibbonSlot
            {
                lr = lr,
                fadeDuration = fadeDuration,
                grad = new Gradient(),
                colorKeys = new GradientColorKey[4],
                alphaKeys = new GradientAlphaKey[5],
                baseAlphas = new float[5]
            };
        }

        private static void FillPathGradient(
            RibbonSlot slot, Color startCol, Color endCol,
            float a0, float aMid, float aPeak, float aNearEnd, float aEnd)
        {
            Color midCol = Color.Lerp(startCol, endCol, 0.45f);
            slot.colorKeys[0] = new GradientColorKey(startCol, 0.00f);
            slot.colorKeys[1] = new GradientColorKey(midCol, 0.55f);
            slot.colorKeys[2] = new GradientColorKey(endCol, 0.90f);
            slot.colorKeys[3] = new GradientColorKey(startCol, 1.00f);

            slot.baseAlphas[0] = a0;
            slot.baseAlphas[1] = aMid;
            slot.baseAlphas[2] = aPeak;
            slot.baseAlphas[3] = aNearEnd;
            slot.baseAlphas[4] = aEnd;

            slot.alphaKeys[0] = new GradientAlphaKey(a0, 0.00f);
            slot.alphaKeys[1] = new GradientAlphaKey(aMid, 0.48f);
            slot.alphaKeys[2] = new GradientAlphaKey(aPeak, 0.84f);
            slot.alphaKeys[3] = new GradientAlphaKey(aNearEnd, 0.94f);
            slot.alphaKeys[4] = new GradientAlphaKey(aEnd, 1.00f);

            slot.grad.SetKeys(slot.colorKeys, slot.alphaKeys);
            slot.lr.colorGradient = slot.grad;
        }

        private sealed class DashPathFxBundle
        {
            public GameObject root;
            public GhostSlot[] ghosts;
            public RibbonSlot[] ribbons;
            public int activeGhostCount;
            public bool isInUse;
            public float durationScale = 1f;
            public float holdRatioOverride = -1f;
            public Coroutine routine;
        }

        private sealed class GhostSlot
        {
            public GameObject obj;
            public SpriteRenderer sr;
            public MaterialPropertyBlock pb;
            public Vector3 baseScale;
            public float initialAlpha;
            public float fadeDuration;
        }

        private sealed class RibbonSlot
        {
            public LineRenderer lr;
            public float fadeDuration;
            public Gradient grad;
            public GradientColorKey[] colorKeys;
            public GradientAlphaKey[] alphaKeys;
            public float[] baseAlphas;
        }

        private System.Collections.IEnumerator AnimateDashPathRoutine(DashPathFxBundle bundle)
        {
            float dScale = Mathf.Max(1f, bundle.durationScale);
            float maxDur = Mathf.Max(0.52f, afterimageMaxDuration * dScale + 0.06f);
            float elapsed = 0f;
            float hold = Mathf.Clamp(bundle.holdRatioOverride >= 0f ? bundle.holdRatioOverride : afterimageHoldRatio, 0f, 0.6f);

            while (elapsed < maxDur)
            {
                if (bundle == null || !bundle.isInUse || bundle.root == null) yield break;
                float stepDt = Time.timeScale < 0.1f ? Time.unscaledDeltaTime * 0.18f : Time.unscaledDeltaTime;
                elapsed += stepDt;

                for (int i = 0; i < bundle.activeGhostCount; i++)
                {
                    GhostSlot g = bundle.ghosts[i];
                    if (g.sr == null) continue;
                    float norm = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, g.fadeDuration));
                    float alphaFactor;
                    if (norm < hold && hold > 0.001f)
                    {
                        alphaFactor = Mathf.Lerp(1f, 0.92f, norm / hold);
                    }
                    else
                    {
                        float fadeNorm = (norm - hold) / Mathf.Max(0.001f, 1f - hold);
                        alphaFactor = Mathf.Pow(1f - Mathf.Clamp01(fadeNorm), 1.35f);
                    }
                    float a = g.initialAlpha * alphaFactor;
                    g.sr.color = new Color(1f, 1f, 1f, a);
                    if (g.obj != null)
                    {
                        float expand = 1f + 0.025f * norm;
                        g.obj.transform.localScale = new Vector3(g.baseScale.x * expand, g.baseScale.y * expand, g.baseScale.z);
                    }
                    g.sr.enabled = a > 0.005f;
                }

                for (int i = 0; i < bundle.ribbons.Length; i++)
                {
                    RibbonSlot r = bundle.ribbons[i];
                    if (r.lr == null) continue;
                    float ribbonScale = dScale > 1.05f ? Mathf.Lerp(1f, dScale, 0.85f) : 1f;
                    float k = 1f - Mathf.Clamp01(elapsed / Mathf.Max(0.05f, r.fadeDuration * ribbonScale));
                    r.lr.widthMultiplier = Mathf.Lerp(0.15f, 1f, k);

                    for (int aIdx = 0; aIdx < r.alphaKeys.Length; aIdx++)
                    {
                        r.alphaKeys[aIdx].alpha = r.baseAlphas[aIdx] * k;
                    }
                    r.grad.SetKeys(r.colorKeys, r.alphaKeys);
                    r.lr.colorGradient = r.grad;
                    r.lr.enabled = k > 0.005f;
                }

                yield return null;
            }

            if (bundle != null)
            {
                bundle.isInUse = false;
                bundle.routine = null;
                if (bundle.root != null) bundle.root.SetActive(false);
            }
        }

        private void CleanupDashEffects()
        {
            for (int i = 0; i < fxPool.Count; i++)
            {
                DashPathFxBundle b = fxPool[i];
                if (b == null) continue;
                if (b.routine != null)
                {
                    StopCoroutine(b.routine);
                    b.routine = null;
                }
                b.isInUse = false;
                if (b.root != null) b.root.SetActive(false);
            }
        }

        private void DestroyDashFxPool()
        {
            for (int i = fxPool.Count - 1; i >= 0; i--)
            {
                DashPathFxBundle b = fxPool[i];
                if (b != null && b.root != null)
                {
                    if (Application.isPlaying) Destroy(b.root);
                    else DestroyImmediate(b.root);
                }
            }
            fxPool.Clear();
        }

        public void ResetSkillState()
        {
            EnsureReferences();
            IsInputBlocked = false;
            CleanupDashEffects();
            CurrentCharges = maxCharges;
            ChargeTimer = 0f;
            if (playerVisualFeedback != null)
            {
                playerVisualFeedback.UpdateDashChargeVisual(CurrentCharges, 0f);
            }
            CancelAiming();
            EndPostDelay();
        }

        private void OnDisable()
        {
            CancelAiming();
            EndPostDelay();
            CleanupDashEffects();
        }

        private void OnDestroy()
        {
            CancelAiming();
            CleanupDashEffects();
            DestroyDashFxPool();
            postDelayBar?.Destroy();
        }
    }
}
