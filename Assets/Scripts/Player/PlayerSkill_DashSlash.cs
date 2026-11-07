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

        [Header("Post-Delay Durations")]
        [SerializeField] private float stunSolidDuration = 1.0f;
        [SerializeField] private float stunMissDuration = 1.0f;
        [SerializeField] private float stunFrontShieldDuration = 1.5f;

        // State properties
        public int MaxCharges => maxCharges;
        public int CurrentCharges { get; private set; } = 3;
        public float ChargeTimer { get; private set; }
        public bool IsAiming { get; private set; }
        public bool IsPostDelay { get; private set; }
        public float PostDelayTimer { get; private set; }
        public float PostDelayDuration { get; private set; }

        private PlayerMovement playerMovement;
        private PlayerVisualFeedback playerVisualFeedback;
        private KnockbackReceiver knockbackReceiver;
        private DashSlashIndicator dashIndicator;
        private Camera mainCamera;
        private static Material sharedSparkMaterial;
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
            if (playerVisualFeedback == null) playerVisualFeedback = GetComponent<PlayerVisualFeedback>();
            if (knockbackReceiver == null) knockbackReceiver = GetComponent<KnockbackReceiver>();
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
                float maxScanDist = hitSolidObstacle ? closestSolidObstacle.distance : maxRange;

                // 2. Real-time trajectory scan for enemies along aim line up to solid obstacle
                int hitCount = Physics2D.BoxCastNonAlloc(playerCenter, new Vector2(0.6f, 1.2f), aimAngle, aimDir, s_EnemyAimHits, maxScanDist, EnemyLayer);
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
            CurrentCharges--;
            CancelAiming();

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
                SliceEnemiesAlongPath(startPos, aimAngle, aimDir, effectiveSliceDist, out int _, ignoredShieldOwner);
                HandleFrontShieldCollision(startPos, aimDir, closestShieldHit, blockedShield);
            }
            else if (hitSolidWall)
            {
                SliceEnemiesAlongPath(startPos, aimAngle, aimDir, closestSolidWall.distance, out int _);
                HandleSolidWallCollision(startPos, aimDir, closestSolidWall);
            }
            else
            {
                int killCount = SliceEnemiesAlongPath(startPos, aimAngle, aimDir, dashDistance, out int hitCount);
                HandleDashArrival(targetPos, killCount, hitCount);
            }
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
            int hitCount = Physics2D.BoxCastNonAlloc(startPos, new Vector2(0.4f, 0.9f), aimAngle, aimDir, s_GroundAimHits, dashDistance, GroundLayer);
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
                // 하향 각도가 급격하지 않은 경우(aimDir.y >= -0.25f)는 주행 바닥면이므로 장애물로 간주하지 않음
                if (s_GroundAimHits[i].normal.y > 0.7f && col.bounds.max.y <= playerFeet.y + 0.15f && aimDir.y >= -0.25f)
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
            int rayHitCount = Physics2D.BoxCastNonAlloc(startPos, new Vector2(0.6f, 1.2f), aimAngle, aimDir, s_SliceEnemyHits, effectiveSliceDist, EnemyLayer);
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

            // 1. 보스 정면 방패 충돌 시: 단단한 물체 판정 (방패 파괴 불가 + 플레이어 1.5초 스턴 적용)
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

                if (knockbackReceiver != null)
                {
                    knockbackReceiver.ApplyKnockback(-aimDir, 3.5f, 0.2f);
                }

                if (playerMovement != null)
                {
                    playerMovement.ApplyStun(stunFrontShieldDuration, false);
                }
                StartPostDelay(stunFrontShieldDuration);
                return;
            }

            // 2. 일반 방패병(EnemyShield) 정면 방패 충돌 시: 가드 파괴 및 플레이어 즉시 후속 행동 허용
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
                if (blockedShield.OwnerShield != null)
                {
                    // 방패병 가드 파괴 및 1.8초 그로기(무방비) 상태 부여
                    blockedShield.OwnerShield.BreakGuard(1.8f);
                }
            }

            if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.08f, 0.02f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.26f, 0.16f);

            // 가벼운 반동 넉백 (스턴 없음)
            if (knockbackReceiver != null)
            {
                knockbackReceiver.ApplyKnockback(-aimDir, 2.2f, 0.12f);
            }

            // 플레이어 역카운터 스턴 및 긴 후경직 완전 제거 -> 즉시 후속 평타/처형 가능
            EndPostDelay();
        }

        private void HandleSolidWallCollision(Vector2 startPos, Vector2 aimDir, RaycastHit2D closestSolidWall)
        {
            float wallStopDist = Mathf.Max(0.1f, closestSolidWall.distance - 0.4f);
            Vector2 wallStopCenter = startPos + aimDir * wallStopDist;
            Vector2 wallStopFeet = wallStopCenter - Vector2.up * PlayerCenterOffsetY;
            transform.position = new Vector3(wallStopFeet.x, wallStopFeet.y, transform.position.z);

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

        private void HandleDashArrival(Vector2 targetPos, int killCount, int hitCount)
        {
            Vector2 targetFeet = targetPos - Vector2.up * PlayerCenterOffsetY;
            transform.position = new Vector3(targetFeet.x, targetFeet.y, transform.position.z);

            if (killCount > 0)
            {
                // Kill Success: 0s Post-Delay! Immediate continuous action allowed!
                if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.06f);
                if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.2f, 0.12f);
                IsPostDelay = false;
                if (postDelayBarRoot != null) postDelayBarRoot.SetActive(false);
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

        public void ResetSkillState()
        {
            EnsureReferences();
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
            if (postDelayBarRoot != null)
            {
                if (Application.isPlaying) Destroy(postDelayBarRoot);
                else DestroyImmediate(postDelayBarRoot);
            }
        }
    }
}
