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

        private PlayerMovement playerMovement;
        private PlayerAttack playerAttack;
        private PlayerDodge playerDodge;
        private PlayerVisualFeedback playerVisualFeedback;
        private KnockbackReceiver knockbackReceiver;
        private DashSlashIndicator dashIndicator;
        private Camera mainCamera;
        private static Material sharedSparkMaterial;
        private static Material sharedTrailMaterial;
        private Animator animator;
        private SpriteRenderer playerSpriteRenderer;
        private readonly List<GameObject> activeDashEffects = new List<GameObject>(8);
        private static readonly int AccentColorProp = Shader.PropertyToID("_AccentColor");
        private static readonly int FlashColorProp = Shader.PropertyToID("_FlashColor");
        private static readonly RaycastHit2D[] ShieldHitBuffer = new RaycastHit2D[16];
        private static int s_EnemyLayer = -1;
        private static int s_GroundLayer = -1;
        private static int EnemyLayer => s_EnemyLayer != -1 ? s_EnemyLayer : (s_EnemyLayer = LayerMask.GetMask("Enemy"));
        private static int GroundLayer => s_GroundLayer != -1 ? s_GroundLayer : (s_GroundLayer = LayerMask.GetMask("Ground"));
        private static readonly RaycastHit2D[] s_EnemyAimHits = new RaycastHit2D[16];
        private static readonly RaycastHit2D[] s_GroundAimHits = new RaycastHit2D[16];
        private static readonly RaycastHit2D[] s_SliceEnemyHits = new RaycastHit2D[32];
        private static readonly System.Collections.Generic.HashSet<IDamageable> s_DamagedEntities = new System.Collections.Generic.HashSet<IDamageable>();

        // Post-delay cooldown visual bar
        private GameObject postDelayBarRoot;
        private LineRenderer postDelayBarRenderer;
        private LineRenderer postDelayBgRenderer;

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
            if (playerAttack == null) playerAttack = GetComponent<PlayerAttack>();
            if (playerDodge == null) playerDodge = GetComponent<PlayerDodge>();
            if (playerVisualFeedback == null) playerVisualFeedback = GetComponent<PlayerVisualFeedback>();
            if (knockbackReceiver == null) knockbackReceiver = GetComponent<KnockbackReceiver>();
            if (animator == null) animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>();
            if (playerSpriteRenderer == null)
            {
                playerSpriteRenderer = (playerVisualFeedback != null && playerVisualFeedback.PlayerSpriteRenderer != null)
                    ? playerVisualFeedback.PlayerSpriteRenderer
                    : (GetComponent<SpriteRenderer>() ?? GetComponentInChildren<SpriteRenderer>());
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
            if (postDelayBarRoot == null)
            {
                postDelayBarRoot = new GameObject("DashSlash_PostDelayUI");
                postDelayBarRoot.transform.SetParent(transform, false);
                postDelayBarRoot.transform.localPosition = new Vector3(0f, -PlayerCenterOffsetY, -0.2f);

                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                Material mat = new Material(shader != null ? shader : Shader.Find("Hidden/Internal-Colored"));

                // Background track
                GameObject bgObj = new GameObject("Bg");
                bgObj.transform.SetParent(postDelayBarRoot.transform, false);
                postDelayBgRenderer = bgObj.AddComponent<LineRenderer>();
                ConfigureBarRenderer(postDelayBgRenderer, mat, 0.05f, new Color(0.12f, 0.12f, 0.18f, 0.7f));
                postDelayBgRenderer.positionCount = 2;
                postDelayBgRenderer.SetPosition(0, new Vector3(-0.4f, 0f, 0f));
                postDelayBgRenderer.SetPosition(1, new Vector3(0.4f, 0f, 0f));

                // Foreground progress bar
                GameObject fillObj = new GameObject("Fill");
                fillObj.transform.SetParent(postDelayBarRoot.transform, false);
                postDelayBarRenderer = fillObj.AddComponent<LineRenderer>();
                ConfigureBarRenderer(postDelayBarRenderer, mat, 0.05f, new Color(1f, 0.35f, 0.15f, 0.95f));
                postDelayBarRenderer.positionCount = 2;

                postDelayBarRoot.SetActive(false);
            }
        }

        private void ConfigureBarRenderer(LineRenderer lr, Material mat, float width, Color color)
        {
            lr.material = mat;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = color;
            lr.endColor = color;
            lr.loop = false;
            lr.useWorldSpace = false;
            lr.sortingOrder = 35;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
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
            if (playerMovement != null && (playerMovement.IsStunned || !playerMovement.CanMove))
            {
                if (IsAiming)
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

                // 2. Real-time trajectory scan for enemies along aim line up to solid obstacle
                int hitCount = Physics2D.BoxCastNonAlloc(playerCenter, new Vector2(0.7f, 1.25f), 0f, aimDir, s_EnemyAimHits, maxScanDist, EnemyLayer);
                bool hasTarget = false;
                Vector2 targetEnemyPos = Vector2.zero;
                float distToTarget = float.MaxValue;

                for (int i = 0; i < hitCount; i++)
                {
                    if (s_EnemyAimHits[i].collider != null && s_EnemyAimHits[i].collider.gameObject != gameObject)
                    {
                        IDamageable dmg = s_EnemyAimHits[i].collider.GetComponentInParent<IDamageable>();
                        if (dmg != null && !dmg.IsDead)
                        {
                            hasTarget = true;
                            targetEnemyPos = s_EnemyAimHits[i].collider.bounds.center;
                            distToTarget = s_EnemyAimHits[i].distance;
                            break;
                        }
                    }
                }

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

                Vector2 indicatorTargetPos = playerCenter + aimDir * (hitSolidObstacle ? Mathf.Min(dashDistance, closestSolidObstacle.distance) : dashDistance);
                Vector2 targetPos = playerCenter + aimDir * dashDistance;

                if (dashIndicator != null)
                {
                    dashIndicator.UpdateAim(playerCenter, indicatorTargetPos, maxRange, hasTarget, targetEnemyPos);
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
            if (playerAttack != null && playerAttack.IsAttacking)
            {
                playerAttack.CancelCurrentAttackState();
            }

            IsAiming = true;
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

        private void ExecuteDashSlash(Vector2 startPos, Vector2 targetPos, Vector2 aimDir, float dashDistance)
        {
            EnsureReferences();
            LastExecuteFrame = Time.frameCount;
            CurrentCharges--;
            CancelAiming();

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

            // 1. Check for solid wall or FrontShield collision along trajectory
            bool hitSolidWall = DetectSolidWall(startPos, playerFeet, aimAngle, aimDir, dashDistance, out RaycastHit2D closestSolidWall);
            bool hitFrontShield = DetectFrontShield(startPos, aimAngle, aimDir, dashDistance, out RaycastHit2D closestShieldHit, out FrontShield blockedShield);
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

                    HandleDashArrival(shieldStopCenter, aimDir, killCount, hitCount);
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
                        float floorTopY = Mathf.Max(closestSolidWall.point.y, closestSolidWall.collider.bounds.max.y);
                        float minCenterY = floorTopY + 0.02f + PlayerCenterOffsetY;
                        if (stopCenter.y < minCenterY) stopCenter.y = minCenterY;
                    }
                    HandleDashArrival(stopCenter, aimDir, killCount, hitCount);
                }
                else
                {
                    HandleSolidWallCollision(startPos, aimDir, closestSolidWall);
                }
            }
            else
            {
                int killCount = SliceEnemiesAlongPath(startPos, aimAngle, aimDir, dashDistance, out int hitCount);
                HandleDashArrival(targetPos, aimDir, killCount, hitCount);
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
            int hitCount = Physics2D.BoxCastNonAlloc(startPos, new Vector2(0.35f, 0.35f), 0f, aimDir, s_GroundAimHits, dashDistance, GroundLayer);
            bool hitSolidWall = false;

            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = s_GroundAimHits[i].collider;
                if (col == null || col.isTrigger) continue;

                // 1. 하강 이동이 가능한 일방향 관통 발판(PlatformEffector2D) 및 계단(StairPlatform)은 관통 허용
                if (col.usedByEffector || CROW.Environment.StairPlatform.IsStairCollider(col)) continue;

                // 2. 이미 겹쳐 있는 콜라이더(distance <= 0.02f)는 시작 위치 자체의 오버랩이므로 충돌 제외
                if (s_GroundAimHits[i].distance <= 0.02f) continue;

                // 3. 지표면 법선(normal)이 대시 진행 방향(-aimDir)과 마주보는지 확인
                float opposition = Vector2.Dot(s_GroundAimHits[i].normal, -aimDir);
                if (opposition <= 0.15f) continue;

                // 4. 지상에서 수평/완만한 대시 시 현재 서 있는 바닥 타일 이음새 오감지 방지:
                // 표면이 상향(normal.y > 0.7f)이고, 콜라이더 상단이 발 높이 이하(col.bounds.max.y <= playerFeet.y + 0.15f)이며,
                // 하향 각도가 급격하지 않은 경우(aimDir.y >= -0.45f)는 주행 바닥면이므로 장애물로 간주하지 않음
                if (s_GroundAimHits[i].normal.y > 0.7f && col.bounds.max.y <= playerFeet.y + 0.15f && aimDir.y >= -0.45f)
                {
                    continue;
                }

                if (!hitSolidWall || s_GroundAimHits[i].distance < closestSolidWall.distance)
                {
                    closestSolidWall = s_GroundAimHits[i];
                    hitSolidWall = true;
                }
            }

            return hitSolidWall;
        }

        private int SliceEnemiesAlongPath(Vector2 startPos, float aimAngle, Vector2 aimDir, float effectiveSliceDist, out int hitCount, IDamageable ignoredDamageable = null)
        {
            Vector2 scanStart = startPos - aimDir * 0.2f;
            float scanDist = effectiveSliceDist + 0.2f;
            int rayHitCount = Physics2D.BoxCastNonAlloc(scanStart, new Vector2(0.7f, 1.25f), 0f, aimDir, s_SliceEnemyHits, scanDist, EnemyLayer);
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
                if (damageable != null && !damageable.IsDead && s_DamagedEntities.Add(damageable))
                {
                    HitInfo hit = new HitInfo
                    {
                        Attacker = OwnerType.Player,
                        AttackType = AttackType.Melee,
                        HitDirection = aimDir,
                        KnockbackForce = 6.0f,
                        HitPoint = col.bounds.center
                    };
                    damageable.TakeDamage(hit);
                    hitCount++;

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

        private void HandleSolidWallCollision(Vector2 startPos, Vector2 aimDir, RaycastHit2D closestSolidWall)
        {
            float wallStopDist = Mathf.Max(0.1f, closestSolidWall.distance - 0.4f);
            Vector2 wallStopCenter = startPos + aimDir * wallStopDist;
            Vector2 wallStopFeet = wallStopCenter - Vector2.up * PlayerCenterOffsetY;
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

        private void HandleDashArrival(Vector2 targetPos, Vector2 aimDir, int killCount, int hitCount)
        {
            Vector2 targetFeet = targetPos - Vector2.up * PlayerCenterOffsetY;

            // 하향/수평 대시 도착 시 발 위치(targetFeet)가 일반 고체 바닥 콜라이더 내부로 파고들지 않도록 지면 높이 보정
            RaycastHit2D groundHit = Physics2D.Raycast(targetPos, Vector2.down, PlayerCenterOffsetY + 0.05f, GroundLayer);
            if (groundHit.collider != null && !groundHit.collider.isTrigger &&
                !groundHit.collider.usedByEffector && !CROW.Environment.StairPlatform.IsStairCollider(groundHit.collider) &&
                groundHit.normal.y > 0.7f)
            {
                float surfaceY = groundHit.point.y + 0.02f;
                if (targetFeet.y < surfaceY)
                {
                    targetFeet.y = surfaceY;
                }
            }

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
                // Kill Success: 0s Post-Delay! Immediate continuous action allowed!
                if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.06f);
                if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.2f, 0.12f);
                EndPostDelay();
            }
            else
            {
                // Failed to Kill (Missed Air OR Guard Blocked/Survived): 1.0s Post-Delay!
                if (hitCount > 0 && TimeController.Instance != null) TimeController.Instance.DoHitStop(0.04f);
                if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(hitCount > 0 ? 0.14f : 0.08f, 0.08f);
                StartPostDelay(stunMissDuration);
            }
        }

        private void StartPostDelay(float duration)
        {
            IsPostDelay = true;
            PostDelayDuration = duration;
            PostDelayTimer = duration;

            if (postDelayBarRoot != null)
            {
                postDelayBarRoot.SetActive(true);
                UpdatePostDelayUI();
            }
        }

        private void EndPostDelay()
        {
            IsPostDelay = false;
            PostDelayTimer = 0f;
            if (postDelayBarRoot != null)
            {
                postDelayBarRoot.SetActive(false);
            }
        }

        private void UpdatePostDelayUI()
        {
            if (postDelayBarRoot == null || !postDelayBarRoot.activeSelf) return;

            float ratio = PostDelayDuration > 0f ? Mathf.Clamp01(PostDelayTimer / PostDelayDuration) : 0f;
            if (postDelayBarRenderer != null)
            {
                float totalWidth = 0.8f;
                float currentWidth = totalWidth * ratio;
                float leftX = -0.4f;
                float rightX = leftX + currentWidth;

                postDelayBarRenderer.SetPosition(0, new Vector3(leftX, 0f, 0f));
                postDelayBarRenderer.SetPosition(1, new Vector3(rightX, 0f, 0f));
            }
        }

        private void SpawnMetalSpark(Vector2 pos)
        {
            CROW.Combat.Hitbox.SpawnSparkEffect(pos, new Color(1f, 0.9f, 0.3f, 1f), 0.5f, 0.12f);
        }

        private void SpawnDashPathAfterimages(Vector2 startFeet, Vector2 endFeet, Vector2 aimDir)
        {
            if (!Application.isPlaying) return;

            float pathLength = Vector2.Distance(startFeet, endFeet);
            if (pathLength < 0.25f) return;

            Vector2 dir = (endFeet - startFeet) / pathLength;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            Vector2 startCenter = startFeet + Vector2.up * PlayerCenterOffsetY;
            Vector2 endCenter = endFeet + Vector2.up * PlayerCenterOffsetY;
            Vector2 strikeCenter = endCenter + dir * 0.82f;

            Color accent = playerVisualFeedback != null ? playerVisualFeedback.ActiveAccentColor : new Color(0.15f, 0.90f, 1f, 1f);
            Color hotAccent = Color.Lerp(accent, Color.white, 0.60f);

            if (sharedTrailMaterial == null)
            {
                Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (sh != null) sharedTrailMaterial = new Material(sh);
            }

            GameObject fxRoot = new GameObject("DashSlash_PathAfterimageFX");
            activeDashEffects.Add(fxRoot);

            int baseSort = playerSpriteRenderer != null ? playerSpriteRenderer.sortingOrder : 10;
            bool flipX = Mathf.Abs(aimDir.x) > 0.05f ? aimDir.x < 0f : (playerSpriteRenderer != null && playerSpriteRenderer.flipX);

            // 1. Spaced Silhouette Afterimages (distinct readable phantoms: faint at start -> vivid near arrival)
            var ghostEntries = new List<GhostVisual>(6);
            if (playerSpriteRenderer != null && playerSpriteRenderer.sprite != null)
            {
                int ghostCount = Mathf.Clamp(Mathf.RoundToInt(pathLength / 1.05f), 3, 6);
                Sprite ghostSprite = playerSpriteRenderer.sprite;
                Material ghostMat = playerSpriteRenderer.sharedMaterial;
                Color linAccent = accent.linear;

                for (int i = 0; i < ghostCount; i++)
                {
                    float t = ghostCount > 1 ? (float)i / (ghostCount - 1) : 1f;
                    float pathU = Mathf.Lerp(0.02f, 0.84f, t);

                    GameObject gObj = new GameObject($"Ghost_{i}");
                    gObj.transform.SetParent(fxRoot.transform, false);
                    gObj.transform.position = new Vector3(
                        Mathf.Lerp(startFeet.x, endFeet.x, pathU),
                        Mathf.Lerp(startFeet.y, endFeet.y, pathU),
                        transform.position.z + 0.01f * (ghostCount - i)
                    );

                    var sr = gObj.AddComponent<SpriteRenderer>();
                    sr.sprite = ghostSprite;
                    sr.flipX = flipX;
                    sr.sharedMaterial = ghostMat;
                    sr.sortingLayerID = playerSpriteRenderer.sortingLayerID;
                    sr.sortingOrder = baseSort - (ghostCount - i);

                    float initialAlpha = Mathf.Lerp(0.10f, 0.78f, Mathf.Pow(t, 1.55f));
                    sr.color = new Color(1f, 1f, 1f, initialAlpha);

                    Color ghostTint = Color.Lerp(accent * 0.75f, Color.Lerp(accent, Color.white, 0.38f), t);
                    Color linTint = ghostTint.linear;
                    var pb = new MaterialPropertyBlock();
                    pb.SetColor(AccentColorProp, linAccent);
                    pb.SetColor(FlashColorProp, new Color(linTint.r, linTint.g, linTint.b, Mathf.Lerp(0.70f, 0.92f, t)));
                    sr.SetPropertyBlock(pb);

                    ghostEntries.Add(new GhostVisual
                    {
                        sr = sr,
                        initialAlpha = initialAlpha,
                        fadeDuration = Mathf.Lerp(0.24f, 0.46f, t)
                    });
                }
            }

            // 2. Main Issen Neon Beam (faint hairline origin -> bold white-hot blast extending cleanly to strikeCenter)
            var ribbonEntries = new List<RibbonVisual>(6);
            int beamPts = 6;
            AnimationCurve mainWidthCurve = new AnimationCurve(
                new Keyframe(0.00f, 0.02f),
                new Keyframe(0.45f, 0.09f),
                new Keyframe(0.86f, 0.25f),
                new Keyframe(1.00f, 0.015f)
            );
            LineRenderer mainBeam = CreatePathLineRenderer(
                fxRoot, "MainIssenBeam", beamPts, baseSort + 2, mainWidthCurve,
                MakePathGradient(accent, hotAccent, 0.04f, 0.36f, 0.92f, 0.98f, 0.22f)
            );
            for (int i = 0; i < beamPts; i++)
            {
                float u = i / (float)(beamPts - 1);
                Vector2 pt = Vector2.Lerp(startCenter, strikeCenter, u);
                mainBeam.SetPosition(i, new Vector3(pt.x, pt.y, -0.05f));
            }
            ribbonEntries.Add(new RibbonVisual { lr = mainBeam, baseScale = 1f, fadeDuration = 0.38f, startW = mainWidthCurve });

            // 3. Inner Pure-White Razor Core (barely there start -> blinding razor core near arrival)
            AnimationCurve coreWidthCurve = new AnimationCurve(
                new Keyframe(0.00f, 0.005f),
                new Keyframe(0.55f, 0.035f),
                new Keyframe(0.88f, 0.085f),
                new Keyframe(1.00f, 0.008f)
            );
            LineRenderer coreBeam = CreatePathLineRenderer(
                fxRoot, "CoreWhiteBeam", beamPts, baseSort + 3, coreWidthCurve,
                MakePathGradient(Color.white, Color.white, 0.01f, 0.24f, 0.95f, 1.00f, 0.18f)
            );
            for (int i = 0; i < beamPts; i++)
            {
                float u = i / (float)(beamPts - 1);
                Vector2 pt = Vector2.Lerp(startCenter, strikeCenter, u);
                coreBeam.SetPosition(i, new Vector3(pt.x, pt.y, -0.06f));
            }
            ribbonEntries.Add(new RibbonVisual { lr = coreBeam, baseScale = 1f, fadeDuration = 0.32f, startW = coreWidthCurve });

            // 4. Dual Supersonic Wind-Shear Side Streaks (start faint mid-path -> blaze past blade tip)
            foreach (float sideSign in new[] { -1f, 1f })
            {
                float offset = sideSign * 0.27f;
                Vector2 sPt = Vector2.Lerp(startCenter, strikeCenter, sideSign > 0 ? 0.16f : 0.24f) + perp * offset;
                Vector2 ePt = strikeCenter + dir * 0.32f + perp * (offset * 0.42f);

                AnimationCurve wSide = new AnimationCurve(
                    new Keyframe(0.00f, 0.012f),
                    new Keyframe(0.80f, 0.055f),
                    new Keyframe(1.00f, 0.008f)
                );
                LineRenderer sideLr = CreatePathLineRenderer(
                    fxRoot, sideSign > 0 ? "SideStreak_Top" : "SideStreak_Bot", 3, baseSort + 1, wSide,
                    MakePathGradient(accent, Color.white, 0.03f, 0.32f, 0.88f, 0.88f, 0.14f)
                );
                sideLr.SetPosition(0, new Vector3(sPt.x, sPt.y, -0.04f));
                sideLr.SetPosition(1, new Vector3((sPt.x + ePt.x) * 0.5f, (sPt.y + ePt.y) * 0.5f, -0.04f));
                sideLr.SetPosition(2, new Vector3(ePt.x, ePt.y, -0.04f));
                ribbonEntries.Add(new RibbonVisual { lr = sideLr, baseScale = 1f, fadeDuration = 0.28f, startW = wSide });
            }

            // 5. Crisp Forward Arrival Cross-Slash Flare (in front of CROW blade tip, never overlapping waist)
            foreach (float angDeg in new[] { 32f, -32f })
            {
                Vector2 rotDir = Quaternion.Euler(0f, 0f, angDeg) * dir;
                AnimationCurve wCross = new AnimationCurve(
                    new Keyframe(0f, 0.008f),
                    new Keyframe(0.5f, 0.075f),
                    new Keyframe(1f, 0.008f)
                );
                LineRenderer crossLr = CreatePathLineRenderer(
                    fxRoot, $"ArrivalCross_{angDeg}", 3, baseSort + 4, wCross,
                    MakePathGradient(hotAccent, Color.white, 0.15f, 0.95f, 1.0f, 0.95f, 0.15f)
                );
                Vector2 c0 = strikeCenter - rotDir * 0.55f;
                Vector2 c1 = strikeCenter + rotDir * 0.55f;
                crossLr.SetPosition(0, new Vector3(c0.x, c0.y, -0.07f));
                crossLr.SetPosition(1, new Vector3(strikeCenter.x, strikeCenter.y, -0.07f));
                crossLr.SetPosition(2, new Vector3(c1.x, c1.y, -0.07f));
                ribbonEntries.Add(new RibbonVisual { lr = crossLr, baseScale = 1f, fadeDuration = 0.24f, startW = wCross });
            }

            // Arrival-weighted spark bursts ahead of CROW
            CROW.Combat.Hitbox.SpawnSparkEffect(Vector2.Lerp(startCenter, strikeCenter, 0.72f), accent, 0.38f, 0.12f);
            CROW.Combat.Hitbox.SpawnSparkEffect(strikeCenter, hotAccent, 0.52f, 0.16f);

            StartCoroutine(AnimateDashPathRoutine(fxRoot, ghostEntries, ribbonEntries));
        }

        private LineRenderer CreatePathLineRenderer(
            GameObject parent, string name, int posCount, int sortOrder,
            AnimationCurve widthCurve, Gradient colorGradient)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent.transform, false);
            var lr = obj.AddComponent<LineRenderer>();
            lr.material = sharedTrailMaterial;
            lr.useWorldSpace = true;
            lr.loop = false;
            lr.positionCount = posCount;
            lr.widthCurve = widthCurve;
            lr.colorGradient = colorGradient;
            lr.sortingLayerID = playerSpriteRenderer != null ? playerSpriteRenderer.sortingLayerID : 0;
            lr.sortingOrder = sortOrder;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        private static Gradient MakePathGradient(
            Color startCol, Color endCol,
            float a0, float aMid, float aPeak, float aNearEnd, float aEnd)
        {
            Gradient g = new Gradient();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(startCol, 0.00f),
                    new GradientColorKey(Color.Lerp(startCol, endCol, 0.45f), 0.55f),
                    new GradientColorKey(endCol, 0.90f),
                    new GradientColorKey(startCol, 1.00f),
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(a0, 0.00f),
                    new GradientAlphaKey(aMid, 0.48f),
                    new GradientAlphaKey(aPeak, 0.84f),
                    new GradientAlphaKey(aNearEnd, 0.94f),
                    new GradientAlphaKey(aEnd, 1.00f),
                }
            );
            return g;
        }

        private struct GhostVisual
        {
            public SpriteRenderer sr;
            public float initialAlpha;
            public float fadeDuration;
        }

        private struct RibbonVisual
        {
            public LineRenderer lr;
            public float baseScale;
            public float fadeDuration;
            public AnimationCurve startW;
        }

        private System.Collections.IEnumerator AnimateDashPathRoutine(
            GameObject fxRoot,
            List<GhostVisual> ghosts,
            List<RibbonVisual> ribbons)
        {
            float maxDur = 0.47f;
            float elapsed = 0f;

            var initialGradients = new Gradient[ribbons.Count];
            for (int i = 0; i < ribbons.Count; i++)
            {
                initialGradients[i] = ribbons[i].lr.colorGradient;
            }

            while (elapsed < maxDur)
            {
                if (fxRoot == null) yield break;
                elapsed += Time.unscaledDeltaTime;

                for (int i = 0; i < ghosts.Count; i++)
                {
                    GhostVisual g = ghosts[i];
                    if (g.sr == null) continue;
                    float k = 1f - Mathf.Clamp01(elapsed / g.fadeDuration);
                    float a = g.initialAlpha * (k * k);
                    g.sr.color = new Color(1f, 1f, 1f, a);
                    g.sr.enabled = a > 0.005f;
                }

                for (int i = 0; i < ribbons.Count; i++)
                {
                    RibbonVisual r = ribbons[i];
                    if (r.lr == null) continue;
                    float k = 1f - Mathf.Clamp01(elapsed / r.fadeDuration);
                    r.lr.widthMultiplier = Mathf.Lerp(0.15f, 1f, k);

                    Gradient baseG = initialGradients[i];
                    GradientAlphaKey[] baseAK = baseG.alphaKeys;
                    GradientAlphaKey[] fadedAK = new GradientAlphaKey[baseAK.Length];
                    for (int aIdx = 0; aIdx < baseAK.Length; aIdx++)
                    {
                        fadedAK[aIdx] = new GradientAlphaKey(baseAK[aIdx].alpha * k, baseAK[aIdx].time);
                    }
                    Gradient fg = new Gradient();
                    fg.SetKeys(baseG.colorKeys, fadedAK);
                    r.lr.colorGradient = fg;
                    r.lr.enabled = k > 0.005f;
                }

                yield return null;
            }

            if (fxRoot != null)
            {
                activeDashEffects.Remove(fxRoot);
                Destroy(fxRoot);
            }
        }

        private void CleanupDashEffects()
        {
            for (int i = activeDashEffects.Count - 1; i >= 0; i--)
            {
                if (activeDashEffects[i] != null)
                {
                    if (Application.isPlaying) Destroy(activeDashEffects[i]);
                    else DestroyImmediate(activeDashEffects[i]);
                }
            }
            activeDashEffects.Clear();
        }

        public void ResetSkillState()
        {
            EnsureReferences();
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
        }

        private void OnDestroy()
        {
            CancelAiming();
            CleanupDashEffects();
            if (postDelayBarRoot != null)
            {
                if (Application.isPlaying) Destroy(postDelayBarRoot);
                else DestroyImmediate(postDelayBarRoot);
            }
        }
    }
}
