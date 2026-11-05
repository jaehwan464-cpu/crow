using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using CROW.CameraSystem;
using CROW.Combat;
using CROW.Enemy;
using CROW.Environment;

namespace CROW.Player
{
    [RequireComponent(typeof(PlayerMovement), typeof(Rigidbody2D))]
    public class PlayerSkill_DashSlash : MonoBehaviour
    {
        [Header("Charges & Cooldown")]
        [SerializeField] private int maxCharges = 3;
        [SerializeField] private float chargeCooldown = 3.0f;
        [SerializeField] private float maxRange = 6.0f;

        [Header("Aim & Slow-Motion Settings")]
        [SerializeField] private float slowMotionScale = 0.2f;
        [SerializeField] private float maxAimDuration = 1.5f;

        [Header("Post-Delay Durations")]
        [SerializeField] private float stunSolidDuration = 1.0f;
        [SerializeField] private float stunMissDuration = 0.5f;

        [Header("Visual & Ghost")]
        [SerializeField] private Color trailColor = new Color(0.15f, 0.95f, 1f, 0.7f);

        // State properties
        public int MaxCharges => maxCharges;
        public int CurrentCharges { get; private set; } = 3;
        public float ChargeTimer { get; private set; }
        public bool IsAiming { get; private set; }
        public bool IsPostDelay { get; private set; }
        public float PostDelayTimer { get; private set; }
        public float PostDelayDuration { get; private set; }

        private PlayerMovement playerMovement;
        private PlayerAttack playerAttack;
        private PlayerDodge playerDodge;
        private KnockbackReceiver knockbackReceiver;
        private DashSlashIndicator dashIndicator;
        private Rigidbody2D rb;
        private Camera mainCamera;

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
            if (knockbackReceiver == null) knockbackReceiver = GetComponent<KnockbackReceiver>();
            if (rb == null) rb = GetComponent<Rigidbody2D>();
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
                postDelayBarRoot.transform.localPosition = new Vector3(0f, -0.65f, -0.2f);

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
            EnsureReferences();

            // 1. Charge natural recharge loop
            if (CurrentCharges < maxCharges)
            {
                ChargeTimer += Time.unscaledDeltaTime;
                if (ChargeTimer >= chargeCooldown)
                {
                    ChargeTimer = 0f;
                    CurrentCharges++;
                }
            }
            else
            {
                ChargeTimer = 0f;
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

                Vector2 playerCenter = (Vector2)transform.position + Vector2.up * 0.65f;
                Vector2 aimVector = (Vector2)mouseWorld - playerCenter;
                float currentDistance = aimVector.magnitude;
                Vector2 aimDir = currentDistance > 0.05f ? aimVector.normalized : (playerMovement != null ? new Vector2(playerMovement.FacingDirection, 0f) : Vector2.right);

                // Range clamping: clamp to maxRange if cursor outside; else use cursor distance
                float dashDistance = Mathf.Clamp(currentDistance, 0.4f, maxRange);
                Vector2 targetPos = playerCenter + aimDir * dashDistance;

                // Real-time trajectory scan for enemies
                int enemyLayer = LayerMask.GetMask("Enemy");
                RaycastHit2D[] enemyHits = Physics2D.BoxCastAll(playerCenter, new Vector2(0.6f, 1.2f), 0f, aimDir, dashDistance, enemyLayer);
                bool hasTarget = false;
                Vector2 targetEnemyPos = Vector2.zero;

                for (int i = 0; i < enemyHits.Length; i++)
                {
                    if (enemyHits[i].collider != null && enemyHits[i].collider.gameObject != gameObject)
                    {
                        hasTarget = true;
                        targetEnemyPos = enemyHits[i].collider.bounds.center;
                        break;
                    }
                }

                if (dashIndicator != null)
                {
                    dashIndicator.UpdateAim(playerCenter, targetPos, maxRange, hasTarget, targetEnemyPos);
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

            // 1. Check for solid wall collision along trajectory
            int groundLayer = LayerMask.GetMask("Ground");
            RaycastHit2D[] groundHits = Physics2D.BoxCastAll(startPos, new Vector2(0.4f, 0.9f), 0f, aimDir, dashDistance, groundLayer);

            RaycastHit2D closestSolidWall = default;
            bool hitSolidWall = false;

            for (int i = 0; i < groundHits.Length; i++)
            {
                Collider2D col = groundHits[i].collider;
                if (col == null || col.isTrigger) continue;
                // Exclude one-way platforms and stairs
                if (col.usedByEffector || col.GetComponent<StairPlatform>() != null) continue;

                // Wall must oppose dash direction and have significant horizontal normal
                bool isWall = Mathf.Abs(groundHits[i].normal.x) > 0.4f && Vector2.Dot(groundHits[i].normal, -aimDir) > 0.2f;
                if (!isWall) continue;

                if (!hitSolidWall || groundHits[i].distance < closestSolidWall.distance)
                {
                    closestSolidWall = groundHits[i];
                    hitSolidWall = true;
                }
            }

            // A. Solid Wall Collision Outcome
            if (hitSolidWall)
            {
                float wallStopDist = Mathf.Max(0.1f, closestSolidWall.distance - 0.4f);
                Vector2 wallStopCenter = startPos + aimDir * wallStopDist;
                Vector2 wallStopFeet = wallStopCenter - Vector2.up * 0.65f;
                transform.position = new Vector3(wallStopFeet.x, wallStopFeet.y, transform.position.z);

                // Metal sparks and camera shake
                SpawnMetalSpark(closestSolidWall.point);
                if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.22f, 0.15f);

                // Apply recoil knockback
                if (knockbackReceiver != null)
                {
                    knockbackReceiver.ApplyKnockback(-aimDir, 3.5f, 0.2f);
                }

                // 1.0s Post-Delay
                StartPostDelay(stunSolidDuration);
                return;
            }

            // B. Enemy Slicing Outcome
            int enemyLayer = LayerMask.GetMask("Enemy");
            RaycastHit2D[] enemyHits = Physics2D.BoxCastAll(startPos, new Vector2(0.6f, 1.2f), 0f, aimDir, dashDistance, enemyLayer);
            int killCount = 0;

            for (int i = 0; i < enemyHits.Length; i++)
            {
                Collider2D col = enemyHits[i].collider;
                if (col == null || col.gameObject == gameObject) continue;

                IDamageable damageable = col.GetComponentInParent<IDamageable>();
                if (damageable != null && !damageable.IsDead)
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
                    killCount++;
                }
            }

            // Move player to target position
            Vector2 targetFeet = targetPos - Vector2.up * 0.65f;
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
                // Missed (Air): 0.5s Post-Delay
                if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.08f, 0.05f);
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
            GameObject spark = GameObject.CreatePrimitive(PrimitiveType.Quad);
            spark.name = "CombatSpark_VFX";
            Collider col3D = spark.GetComponent<Collider>();
            if (col3D != null)
            {
                if (Application.isPlaying) Destroy(col3D);
                else DestroyImmediate(col3D);
            }

            spark.transform.position = new Vector3(pos.x, pos.y, -0.2f);
            spark.transform.rotation = Quaternion.Euler(0f, 0f, 45f);
            spark.transform.localScale = new Vector3(0.35f, 0.08f, 1f);

            MeshRenderer mr = spark.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                Shader s = Shader.Find("Sprites/Default");
                if (s == null) s = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                Material mat = new Material(s != null ? s : Shader.Find("Hidden/Internal-Colored"));
                mat.color = new Color(1f, 0.9f, 0.3f, 1f);
                mr.material = mat;
            }

            if (Application.isPlaying) Destroy(spark, 0.12f);
            else DestroyImmediate(spark);
        }

        public void ResetSkillState()
        {
            EnsureReferences();
            CurrentCharges = maxCharges;
            ChargeTimer = 0f;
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
            if (postDelayBarRoot != null) Destroy(postDelayBarRoot);
        }
    }
}
