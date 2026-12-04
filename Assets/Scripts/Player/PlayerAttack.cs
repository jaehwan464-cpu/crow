using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using CROW.Combat;
using CROW.Environment;

namespace CROW.Player
{
    [RequireComponent(typeof(Rigidbody2D), typeof(PlayerMovement))]
    public class PlayerAttack : MonoBehaviour
    {
        private const float PlayerChestOffsetY = 0.65f;

        [Header("Attack Settings")]
        [SerializeField] private float dashSpeed = 11f;
        [SerializeField] private float dashDuration = 0.1f;
        [SerializeField] private float upwardDashMultiplier = 0.35f;
        [SerializeField] private float attackCooldown = 0.35f;
        [SerializeField] private float slashDuration = 0.1f;
        [SerializeField] private float slashRadius = 0.85f;

        [Header("Clash & Hurt Settings")]
        [SerializeField] private float clashStaggerDuration = 0.2f;
        [SerializeField] private float clashRecoilForce = 7.5f;

        [Header("Visual Feedback Settings")]
        [SerializeField] private GameObject attackSlashEffect;
        [SerializeField] private TrailRenderer trailRenderer;
        [SerializeField] private MeshRenderer playerMeshRenderer;
        [SerializeField] private Color flashColor = new Color(0.7f, 1f, 1f, 1f);
        [SerializeField] private Color hurtFlashColor = new Color(1f, 0.25f, 0.25f, 1f);
        [SerializeField] private Color clashFlashColor = new Color(1f, 0.95f, 0.4f, 1f);

        [Header("Slash VFX Settings")]
        [SerializeField] private Sprite[] slashVfxFrames;
        [SerializeField] private Sprite[] thrustVfxFrames;
        [SerializeField] private Sprite[] horizSlashVfxFrames;
        [SerializeField] private float slashVfxFps = 28f;
        [SerializeField] private float slashVfxOffset = -0.15f;

        private Rigidbody2D rb;
        private PlayerMovement playerMovement;
        private PlayerDodge playerDodge;
        private PlayerHealth playerHealth;
        private PlayerVisualFeedback visualFeedback;
        private KnockbackReceiver knockbackReceiver;
        private Hitbox slashHitbox;
        private CROW_Controls controls;
        private Camera mainCamera;
        private MaterialPropertyBlock propBlock;
        private Color originalColor = Color.white;
        private float defaultGravityScale = 3.5f;
        private float lastAttackTime = -999f;
        private bool isAttacking;
        private Coroutine activeAttackRoutine;
        private Coroutine activeVfxRoutine;
        private Coroutine staggerRoutine;
        private PlayerSkill_DashSlash dashSkill;
        private PlayerSkill_Overload overloadSkill;
        private MeshRenderer slashMeshRenderer;
        private SpriteRenderer slashVfxRenderer;
        private SpriteRenderer echoSlashVfxRenderer;
        private bool slashComboFlip;
        private int lastHorizontalSlashVariant = -1;

        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorProp = Shader.PropertyToID("_Color");

        public event Action OnPlayerDied;

        public OwnerType Owner => OwnerType.Player;
        public bool IsDead => playerHealth != null && playerHealth.IsDead;
        public bool IsAttacking => isAttacking;
        public bool IsInputBlocked { get; set; }

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            playerMovement = GetComponent<PlayerMovement>();
            playerDodge = GetComponent<PlayerDodge>();
            playerHealth = GetComponent<PlayerHealth>();
            visualFeedback = GetComponent<PlayerVisualFeedback>();
            knockbackReceiver = GetComponent<KnockbackReceiver>();
            dashSkill = GetComponent<PlayerSkill_DashSlash>();
            overloadSkill = GetComponent<PlayerSkill_Overload>();
            controls = new CROW_Controls();
            mainCamera = Camera.main;

            if (rb != null)
            {
                defaultGravityScale = rb.gravityScale;
            }

            if (playerMeshRenderer == null)
            {
                if (visualFeedback != null && visualFeedback.BodyRenderer != null)
                {
                    playerMeshRenderer = visualFeedback.BodyRenderer;
                }
                else
                {
                    Transform cubeTransform = transform.Find("Cube");
                    if (cubeTransform != null)
                    {
                        playerMeshRenderer = cubeTransform.GetComponent<MeshRenderer>();
                    }
                }
            }

            if (trailRenderer == null)
            {
                trailRenderer = GetComponent<TrailRenderer>();
            }

            if (attackSlashEffect == null)
            {
                Transform slashTransform = transform.Find("AttackSlashEffect");
                if (slashTransform != null)
                {
                    attackSlashEffect = slashTransform.gameObject;
                }
            }

            if (attackSlashEffect != null)
            {
                slashHitbox = attackSlashEffect.GetComponent<Hitbox>();
                if (slashHitbox != null)
                {
                    slashHitbox.Configure(OwnerType.Player, AttackType.Melee, 12f, transform);
                }
                var slashCol = attackSlashEffect.GetComponent<BoxCollider2D>();
                if (slashCol != null)
                {
                    slashCol.enabled = true;
                    slashCol.offset = Vector2.zero;
                    slashCol.size = Vector2.one;
                }
                var mr = attackSlashEffect.GetComponent<MeshRenderer>();
                slashMeshRenderer = mr;
                if (mr != null)
                {
                    // Use baked CROW_Slash_1 sprite VFX instead of the legacy cyan Quad when a SpriteRenderer is present
                    bool hasSpriteBody = GetComponent<SpriteRenderer>() != null || GetComponentInChildren<SpriteRenderer>() != null;
                    mr.enabled = !hasSpriteBody;
                    mr.sortingOrder = 50;
                }
                attackSlashEffect.SetActive(false);
            }

            if (trailRenderer != null)
            {
                trailRenderer.time = 0.15f;
                trailRenderer.startWidth = 0.6f;
                trailRenderer.endWidth = 0.0f;
                trailRenderer.emitting = false;

                Gradient gradient = new Gradient();
                gradient.SetKeys(
                    new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0f, 0.85f, 1f), 1f) },
                    new GradientAlphaKey[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0f, 1f) }
                );
                trailRenderer.colorGradient = gradient;
            }

            propBlock = new MaterialPropertyBlock();
            if (playerMeshRenderer != null && playerMeshRenderer.sharedMaterial != null)
            {
                if (playerMeshRenderer.sharedMaterial.HasProperty(BaseColorProp))
                {
                    originalColor = playerMeshRenderer.sharedMaterial.GetColor(BaseColorProp);
                }
            }
        }

        private void OnEnable()
        {
            if (controls == null) controls = new CROW_Controls();
            controls.Enable();
            controls.Newactionmap.Attack.performed -= OnAttackPerformed;
            controls.Newactionmap.Attack.performed += OnAttackPerformed;

            if (slashHitbox != null)
            {
                slashHitbox.OnClash -= HandleClash;
                slashHitbox.OnClash += HandleClash;
            }
        }

        private void OnDisable()
        {
            if (activeAttackRoutine != null)
            {
                StopCoroutine(activeAttackRoutine);
                activeAttackRoutine = null;
            }
            isAttacking = false;
            if (attackSlashEffect != null)
            {
                attackSlashEffect.SetActive(false);
            }
            if (playerMovement != null)
            {
                playerMovement.IsDashing = false;
            }
            if (trailRenderer != null)
            {
                trailRenderer.emitting = false;
            }
            StopSlashVfx();

            controls.Newactionmap.Attack.performed -= OnAttackPerformed;
            controls.Disable();

            if (slashHitbox != null)
            {
                slashHitbox.OnClash -= HandleClash;
            }
        }

        private void OnDestroy()
        {
            controls.Dispose();
        }

        private void OnAttackPerformed(InputAction.CallbackContext context)
        {
            if (IsInputBlocked || IsDead) return;
            if (CROW.UI.KatanaGameLoopUI.IsBlockingGameplayInput ||
                CROW.UI.KatanaGameLoopUI.SuppressGameplayClickThisFrame)
            {
                return;
            }
            if (CROW.Boss.FactoryOwnerEndingController.Instance != null &&
                CROW.Boss.FactoryOwnerEndingController.Instance.IsPointerOverDialogueChoice())
            {
                return;
            }
            if (dashSkill == null) dashSkill = GetComponent<PlayerSkill_DashSlash>();
            if (dashSkill != null && dashSkill.enabled)
            {
                if (dashSkill.IsAiming || dashSkill.IsPostDelay || dashSkill.LastExecuteFrame == Time.frameCount) return;
                bool rightMousePressed = Mouse.current != null ? Mouse.current.rightButton.isPressed : Input.GetMouseButton(1);
                if (rightMousePressed && dashSkill.CurrentCharges > 0) return;
            }
            if (playerMovement == null) playerMovement = GetComponent<PlayerMovement>();
            if (playerDodge == null) playerDodge = GetComponent<PlayerDodge>();
            if (playerHealth == null) playerHealth = GetComponent<PlayerHealth>();
            if (knockbackReceiver == null) knockbackReceiver = GetComponent<KnockbackReceiver>();
            if (dashSkill == null) dashSkill = GetComponent<PlayerSkill_DashSlash>();
            if (playerMovement != null && (playerMovement.IsStaggered || playerMovement.IsStunned || !playerMovement.CanMove)) return;
            if (knockbackReceiver != null && knockbackReceiver.IsKnockedBack) return;

            if (Time.time < lastAttackTime + attackCooldown || isAttacking)
            {
                return;
            }

            if (playerDodge != null && playerDodge.IsDodging)
            {
                playerDodge.CancelDodge();
            }

            if (playerMovement != null && playerMovement.IsWallSliding)
            {
                playerMovement.DetachFromWall(0.25f);
            }

            activeAttackRoutine = StartCoroutine(ExecuteAttackRoutine());
        }

        /// <summary>
        /// 튜토리얼 탄환 패링 등 스크립트 연출 시 지정 방향으로 즉시 근접 베기를 실행합니다.
        /// </summary>
        public void ForceTutorialSlashToward(Vector2 worldDirection)
        {
            if (IsDead) return;
            if (activeAttackRoutine != null)
            {
                StopCoroutine(activeAttackRoutine);
                activeAttackRoutine = null;
            }
            isAttacking = false;
            Vector2 dir = worldDirection.sqrMagnitude > 0.0001f ? worldDirection.normalized : Vector2.right;
            activeAttackRoutine = StartCoroutine(ExecuteAttackRoutine(dir));
        }

        private IEnumerator ExecuteAttackRoutine(Vector2? forcedAimDir = null)
        {
            isAttacking = true;
            lastAttackTime = Time.time;

            if (mainCamera == null)
            {
                mainCamera = Camera.main;
            }

            Vector2 aimOrigin = (Vector2)transform.position + Vector2.up * PlayerChestOffsetY;
            Vector2 aimDirection;
            if (forcedAimDir.HasValue)
            {
                aimDirection = forcedAimDir.Value.normalized;
            }
            else
            {
                // 마우스 월드 좌표 및 조준 방향/각도 계산
                Vector2 mouseScreenPos = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
                Vector3 mouseWorldPos = mainCamera != null
                    ? mainCamera.ScreenToWorldPoint(new Vector3(mouseScreenPos.x, mouseScreenPos.y, -mainCamera.transform.position.z))
                    : (Vector3)mouseScreenPos;

                aimDirection = ((Vector2)mouseWorldPos - aimOrigin).normalized;
            }
            if (aimDirection == Vector2.zero)
            {
                aimDirection = Vector2.right;
            }

            // 접지 상태 확인에 따른 분기 (지상: 돌진+슬래시, 공중: 제자리 베기)
            bool isGroundedAttack = playerMovement != null && playerMovement.IsGrounded;

            // 지상 또는 발판 위에서는 바닥을 파고드는 하향 공격 차단 -> 수평 전방(좌/우)으로 강제 보정
            if (isGroundedAttack && aimDirection.y < 0f)
            {
                float horizontalSign = Mathf.Abs(aimDirection.x) > 0.05f
                    ? Mathf.Sign(aimDirection.x)
                    : (playerMovement != null ? playerMovement.FacingDirection : 1f);
                aimDirection = new Vector2(horizontalSign, 0f).normalized;
            }

            if (playerMovement != null && Mathf.Abs(aimDirection.x) > 0.05f)
            {
                playerMovement.FacingDirection = aimDirection.x;
            }

            // Select directional / randomized basic slash clip:
            // 0 = Slash_1 (Down cleave), 4 = Slash_2 (Upward rising), 5 = Slash_3 (Lunge thrust), 6 = Slash_4 (High cross slash)
            // 1 = Up (> +35 deg), 2 = Down (< -35 deg, airborne), 3 = DashSlash (reserved)
            int attackDir = 0;
            Sprite[] chosenVfxFrames = slashVfxFrames;
            bool forceFlipY = false;
            bool allowComboFlip = true;

            if (aimDirection.y > 0.5736f)
            {
                attackDir = 1;
            }
            else if (!isGroundedAttack && aimDirection.y < -0.5736f)
            {
                attackDir = 2;
            }
            else
            {
                int variant = PickRandomHorizontalSlashVariant();
                switch (variant)
                {
                    case 1: // CROW_Slash_2: rising upward slash + upward inverted crescent
                        attackDir = 4;
                        chosenVfxFrames = slashVfxFrames;
                        allowComboFlip = false;
                        forceFlipY = true;
                        break;
                    case 2: // CROW_Slash_3: forward lunge thrust + piercing lance VFX
                        attackDir = 5;
                        chosenVfxFrames = (thrustVfxFrames != null && thrustVfxFrames.Length > 0) ? thrustVfxFrames : slashVfxFrames;
                        allowComboFlip = false;
                        forceFlipY = false;
                        break;
                    case 3: // CROW_Slash_4: high-shoulder cross slash + twin horizontal sweep VFX
                        attackDir = 6;
                        chosenVfxFrames = (horizSlashVfxFrames != null && horizSlashVfxFrames.Length > 0) ? horizSlashVfxFrames : slashVfxFrames;
                        allowComboFlip = false;
                        forceFlipY = false;
                        break;
                    case 0:
                    default: // CROW_Slash_1: downward cleave + standard crescent
                        attackDir = 0;
                        chosenVfxFrames = slashVfxFrames;
                        allowComboFlip = false;
                        forceFlipY = false;
                        break;
                }
            }

            if (playerMovement != null)
            {
                playerMovement.TriggerAttackAnimation(attackDir);
            }

            float angle = Mathf.Atan2(aimDirection.y, aimDirection.x) * Mathf.Rad2Deg;

            // Start 360° rotated Katana ZERO pixel VFX matched to the selected basic slash motion
            StartSlashVfx(aimDirection, angle, chosenVfxFrames, allowComboFlip, forceFlipY);

            CROW.Audio.SfxId slashSfxId = (attackDir == 4 || attackDir == 6)
                ? CROW.Audio.SfxId.KatanaSlash2
                : CROW.Audio.SfxId.KatanaSlash1;
            CROW.Audio.SfxManager.Play(slashSfxId, 0.90f, 0.96f, 1.05f, 0.04f, respectSlowMoPitch: false);

            // AttackSlashEffect 활성화 및 회전/위치 설정 (공격 범위 히트박스 전방 배치)
            if (attackSlashEffect != null)
            {
                var mr = slashMeshRenderer != null ? slashMeshRenderer : (slashMeshRenderer = attackSlashEffect.GetComponent<MeshRenderer>());
                if (mr != null)
                {
                    bool hasSpriteBody = GetComponent<SpriteRenderer>() != null || GetComponentInChildren<SpriteRenderer>() != null;
                    mr.enabled = !hasSpriteBody;
                    mr.sortingOrder = 50;
                }

                attackSlashEffect.transform.position = aimOrigin + aimDirection * slashRadius;
                attackSlashEffect.transform.rotation = Quaternion.Euler(0f, 0f, angle);
                attackSlashEffect.transform.localScale = new Vector3(1.6f, 0.75f, 1f);
                attackSlashEffect.SetActive(true);
            }

            // 플레이어 플래시 및 카타나 베기 모션
            if (visualFeedback != null)
            {
                visualFeedback.PlayAttackSlash(aimDirection, isGroundedAttack);
            }
            else
            {
                SetPlayerColor(flashColor);
            }

            if (isGroundedAttack)
            {
                // [지상 공격] 미니 돌진 및 TrailRenderer 활성화 (상방 조준 시 돌진 거리 추가 감소)
                if (playerMovement != null)
                {
                    playerMovement.IsDashing = true;
                }

                float upwardRatio = Mathf.Clamp01(aimDirection.y);
                float effectiveDashSpeed = dashSpeed * Mathf.Lerp(1f, upwardDashMultiplier, upwardRatio);
                // 지상 공격 시 상단(보스 상체 등)을 조준하더라도 캐릭터가 허공으로 떠올라 접지(isGrounded)가 풀리지 않도록 수평 전진 유지
                Vector2 dashVelocity = new Vector2(aimDirection.x * effectiveDashSpeed, 0f);

                rb.gravityScale = defaultGravityScale;
                rb.linearVelocity = new Vector2(dashVelocity.x, Mathf.Min(rb.linearVelocity.y, 0f));

                if (trailRenderer != null)
                {
                    trailRenderer.emitting = true;
                }

                float slashTimer = slashDuration;
                float dashTimer = dashDuration;
                bool slashTurnedOff = false;
                StairPlatform attackStair = (playerMovement != null) ? playerMovement.ActiveStair : null;
                if (attackStair == null && playerMovement != null)
                {
                    float attackDirX = Mathf.Abs(aimDirection.x) > 0.05f ? Mathf.Sign(aimDirection.x) : 0f;
                    if (attackDirX != 0f)
                    {
                        attackStair = playerMovement.TryEngageStairForDash(attackDirX);
                    }
                }

                while (dashTimer > 0f)
                {
                    dashTimer -= Time.deltaTime;
                    slashTimer -= Time.deltaTime;

                    if (attackStair == null && playerMovement != null)
                    {
                        float attackDirX = Mathf.Abs(aimDirection.x) > 0.05f ? Mathf.Sign(aimDirection.x) : 0f;
                        if (attackDirX != 0f)
                        {
                            attackStair = playerMovement.TryEngageStairForDash(attackDirX);
                            if (attackStair != null)
                            {
                                float ascendDir = attackStair.AscendDirectionX;
                                float engagedDashSpeed = dashVelocity.magnitude;
                                dashVelocity = new Vector2(attackDirX * engagedDashSpeed, attackDirX * ascendDir * 0.57735f * engagedDashSpeed);
                                Vector2 currentPos = rb != null ? rb.position : (Vector2)transform.position;
                                if (currentPos.x >= attackStair.StairCollider.bounds.min.x - 0.05f &&
                                    currentPos.x <= attackStair.StairCollider.bounds.max.x + 0.05f)
                                {
                                    float surfaceY = attackStair.GetSurfaceYAt(currentPos.x);
                                    if (rb != null)
                                    {
                                        rb.position = new Vector2(currentPos.x, surfaceY);
                                        transform.position = rb.position;
                                    }
                                }
                            }
                        }
                    }

                    if (attackStair != null && attackStair.StairCollider != null)
                    {
                        Bounds sBounds = attackStair.StairCollider.bounds;
                        float ascendDir = attackStair.AscendDirectionX;
                        Vector2 currentPos = rb != null ? rb.position : (Vector2)transform.position;
                        float topEntryX = ascendDir > 0f ? sBounds.max.x : sBounds.min.x;
                        float bottomEntryX = ascendDir > 0f ? sBounds.min.x : sBounds.max.x;

                        bool reachedTop = (ascendDir > 0f ? currentPos.x >= topEntryX : currentPos.x <= topEntryX) || (currentPos.y >= attackStair.TopY);
                        bool reachedBottom = (ascendDir > 0f ? currentPos.x <= bottomEntryX : currentPos.x >= bottomEntryX) || (currentPos.y <= attackStair.BottomY);

                        if (dashVelocity.y > 0.05f && reachedTop)
                        {
                            dashVelocity = new Vector2(dashVelocity.x, 0f);
                            if (rb != null)
                            {
                                rb.position = new Vector2(currentPos.x, attackStair.TopY);
                                transform.position = rb.position;
                            }
                            if (playerMovement != null) playerMovement.DismountStair();
                            attackStair = null;
                        }
                        else if (dashVelocity.y < -0.05f && reachedBottom)
                        {
                            dashVelocity = new Vector2(dashVelocity.x, 0f);
                            if (rb != null)
                            {
                                rb.position = new Vector2(currentPos.x, attackStair.BottomY);
                                transform.position = rb.position;
                            }
                            if (playerMovement != null) playerMovement.DismountStair();
                            attackStair = null;
                        }
                    }

                    if (attackStair != null)
                    {
                        rb.gravityScale = 0f;
                        rb.linearVelocity = dashVelocity;
                    }
                    else
                    {
                        rb.gravityScale = defaultGravityScale;
                        rb.linearVelocity = new Vector2(dashVelocity.x, Mathf.Min(rb.linearVelocity.y, 0f));
                    }

                    if (!slashTurnedOff && attackSlashEffect != null && attackSlashEffect.activeSelf)
                    {
                        attackSlashEffect.transform.position = (Vector2)transform.position + Vector2.up * PlayerChestOffsetY + aimDirection * slashRadius;
                    }

                    if (!slashTurnedOff && slashTimer <= 0f)
                    {
                        slashTurnedOff = true;
                        if (attackSlashEffect != null)
                        {
                            attackSlashEffect.SetActive(false);
                        }
                        SetPlayerColor(originalColor);
                    }

                    yield return null;
                }

                if (!slashTurnedOff)
                {
                    if (attackSlashEffect != null)
                    {
                        attackSlashEffect.SetActive(false);
                    }
                    SetPlayerColor(originalColor);
                }

                if (trailRenderer != null)
                {
                    trailRenderer.emitting = false;
                }

                rb.gravityScale = defaultGravityScale;
                if (rb.linearVelocity.y > 0f)
                {
                    rb.linearVelocity = new Vector2(rb.linearVelocity.x, rb.linearVelocity.y * 0.2f);
                }

                if (playerMovement != null)
                {
                    playerMovement.IsDashing = false;
                    playerMovement.RefreshGrounded();
                }
            }
            else
            {
                // [공중 공격 - 제자리 베기] 돌진 물리 힘 배제, 기존 관성 유지 + 검기/히트박스만 0.1초 활성화
                float slashTimer = slashDuration;
                while (slashTimer > 0f)
                {
                    slashTimer -= Time.deltaTime;

                    // 플레이어 체공 이동에 맞춰 슬래시 이펙트 위치 추적
                    if (attackSlashEffect != null && attackSlashEffect.activeSelf)
                    {
                        attackSlashEffect.transform.position = (Vector2)transform.position + Vector2.up * PlayerChestOffsetY + aimDirection * slashRadius;
                    }

                    yield return null;
                }

                if (attackSlashEffect != null)
                {
                    attackSlashEffect.SetActive(false);
                }
                SetPlayerColor(originalColor);
            }

            isAttacking = false;
            activeAttackRoutine = null;
        }

        private void HandleClash(Hitbox opposingHitbox, Vector2 clashPoint)
        {
            CancelCurrentAttackState();

            float awayX = -1f;
            if (opposingHitbox != null && opposingHitbox.OwnerRoot != null)
            {
                awayX = transform.position.x >= opposingHitbox.OwnerRoot.position.x ? 1f : -1f;
            }

            if (knockbackReceiver != null)
            {
                knockbackReceiver.ApplyKnockback(new Vector2(awayX, 0.2f), clashRecoilForce, clashStaggerDuration);
            }

            if (staggerRoutine != null)
            {
                StopCoroutine(staggerRoutine);
            }
            staggerRoutine = StartCoroutine(PlayerFeedbackRoutine(clashFlashColor, clashStaggerDuration));
        }

        public void TakeDamage(HitInfo hitInfo)
        {
            CancelCurrentAttackState();

            if (playerHealth == null) playerHealth = GetComponent<PlayerHealth>();
            if (playerHealth != null)
            {
                playerHealth.TakeDamage(hitInfo);
                return;
            }

            Debug.Log($"[Player] 적 공격 피격 ({hitInfo.AttackType})");

            if (OnPlayerDied != null)
            {
                OnPlayerDied.Invoke();
                return;
            }

            if (knockbackReceiver != null)
            {
                knockbackReceiver.ApplyKnockback(hitInfo.HitDirection, hitInfo.KnockbackForce, 0.22f);
            }

            if (staggerRoutine != null)
            {
                StopCoroutine(staggerRoutine);
            }
            staggerRoutine = StartCoroutine(PlayerFeedbackRoutine(hurtFlashColor, 0.18f));
        }

        public void ResetPlayerAttackState()
        {
            CancelCurrentAttackState();
            IsInputBlocked = false;

            if (staggerRoutine != null)
            {
                StopCoroutine(staggerRoutine);
                staggerRoutine = null;
            }

            lastAttackTime = -999f;

            if (playerMovement != null)
            {
                playerMovement.IsStaggered = false;
            }

            if (trailRenderer != null)
            {
                trailRenderer.Clear();
            }

            SetPlayerColor(originalColor);
        }

        public void CancelAttackForDodge()
        {
            CancelCurrentAttackState();
            SetPlayerColor(originalColor);
        }

        public void CancelCurrentAttackState()
        {
            if (activeAttackRoutine != null)
            {
                StopCoroutine(activeAttackRoutine);
                activeAttackRoutine = null;
            }

            StopSlashVfx();

            isAttacking = false;
            if (attackSlashEffect != null)
            {
                attackSlashEffect.SetActive(false);
            }

            if (trailRenderer != null)
            {
                trailRenderer.emitting = false;
            }

            if (rb != null)
            {
                rb.gravityScale = defaultGravityScale;
            }

            if (playerMovement != null)
            {
                playerMovement.IsDashing = false;
                playerMovement.CancelAttackAnimation();
            }
        }

        private IEnumerator PlayerFeedbackRoutine(Color feedbackColor, float duration)
        {
            if (playerMovement != null)
            {
                playerMovement.IsStaggered = true;
            }

            SetPlayerColor(feedbackColor);
            yield return CROW.Combat.WaitCache.ForSeconds(duration);

            SetPlayerColor(originalColor);
            if (playerMovement != null)
            {
                playerMovement.IsStaggered = false;
            }

            staggerRoutine = null;
        }

        private void SetPlayerColor(Color color)
        {
            if (visualFeedback != null)
            {
                if (color != originalColor)
                {
                    visualFeedback.TriggerColorFlash(color, 0.16f);
                }
                return;
            }

            if (playerMeshRenderer == null) return;
            if (propBlock == null) propBlock = new MaterialPropertyBlock();
            playerMeshRenderer.GetPropertyBlock(propBlock);
            propBlock.SetColor(BaseColorProp, color);
            propBlock.SetColor(LegacyColorProp, color);
            playerMeshRenderer.SetPropertyBlock(propBlock);
        }

        private void EnsureSlashVfxRenderer()
        {
            if (slashVfxRenderer != null && echoSlashVfxRenderer != null) return;

            // Share player's CrowVisorAccent shader material so DashSlash charge colors also recolor cyan slash VFX.
            // Avoid C# ?? on UnityEngine.Object (fake-null wrappers bypass AddComponent/fallback checks in Editor).
            SpriteRenderer bodySr = visualFeedback != null ? visualFeedback.PlayerSpriteRenderer : null;
            if (bodySr == null) bodySr = GetComponent<SpriteRenderer>();
            if (bodySr == null) bodySr = GetComponentInChildren<SpriteRenderer>();

            if (slashVfxRenderer == null)
            {
                Transform existing = transform.Find("SlashVfx");
                GameObject vfxObj = existing != null ? existing.gameObject : new GameObject("SlashVfx");
                if (existing == null)
                {
                    vfxObj.transform.SetParent(transform, false);
                }

                vfxObj.transform.localScale = Vector3.one;
                slashVfxRenderer = vfxObj.GetComponent<SpriteRenderer>();
                if (slashVfxRenderer == null)
                {
                    slashVfxRenderer = vfxObj.AddComponent<SpriteRenderer>();
                }
                if (bodySr != null && bodySr != slashVfxRenderer && bodySr.sharedMaterial != null)
                {
                    slashVfxRenderer.sharedMaterial = bodySr.sharedMaterial;
                }
                slashVfxRenderer.sortingOrder = 15;
                visualFeedback?.RegisterSlashVfxRenderer(slashVfxRenderer);
                vfxObj.SetActive(false);
            }

            if (echoSlashVfxRenderer == null)
            {
                Transform existingEcho = transform.Find("PlayerSlashVfx_OverloadEcho");
                GameObject echoObj = existingEcho != null ? existingEcho.gameObject : new GameObject("PlayerSlashVfx_OverloadEcho");
                if (echoObj.transform.parent != transform) echoObj.transform.SetParent(transform, false);
                echoObj.transform.localScale = Vector3.one;
                echoSlashVfxRenderer = echoObj.GetComponent<SpriteRenderer>();
                if (echoSlashVfxRenderer == null)
                {
                    echoSlashVfxRenderer = echoObj.AddComponent<SpriteRenderer>();
                }
                if (bodySr != null && bodySr != echoSlashVfxRenderer && bodySr.sharedMaterial != null)
                {
                    echoSlashVfxRenderer.sharedMaterial = bodySr.sharedMaterial;
                }
                echoSlashVfxRenderer.sortingOrder = 16;
                visualFeedback?.RegisterEchoSlashVfxRenderer(echoSlashVfxRenderer);
                echoObj.SetActive(false);
            }
        }

        private int PickRandomHorizontalSlashVariant()
        {
            const int VariantCount = 4;
            if (lastHorizontalSlashVariant < 0 || lastHorizontalSlashVariant >= VariantCount)
            {
                lastHorizontalSlashVariant = UnityEngine.Random.Range(0, VariantCount);
                return lastHorizontalSlashVariant;
            }

            // Pick among the other 3 motions so consecutive clicks visibly vary
            int offset = UnityEngine.Random.Range(1, VariantCount);
            lastHorizontalSlashVariant = (lastHorizontalSlashVariant + offset) % VariantCount;
            return lastHorizontalSlashVariant;
        }

        private void StartSlashVfx(Vector2 aimDir, float angleDeg, Sprite[] frames = null, bool useComboFlip = true, bool invertFlipY = false)
        {
            bool overloaded = overloadSkill != null && overloadSkill.IsOverloaded;
            float ratio = overloaded ? overloadSkill.NormalizedRemaining : 0f;
            float slashScale = overloaded ? Mathf.Lerp(1.32f, 1.54f, ratio) : 1f;
            Sprite[] activeFrames = (frames != null && frames.Length > 0) ? frames : slashVfxFrames;
            StartSlashVfxInternal(aimDir, angleDeg, slashScale, activeFrames, useComboFlip, invertFlipY, spawnOverloadEcho: overloaded);

            if (overloaded)
            {
                Color accent = visualFeedback != null ? visualFeedback.ActiveAccentColor : new Color(0.15f, 0.90f, 1f, 1f);
                Color hotAccent = Color.Lerp(accent, Color.white, 0.42f);
                Vector2 chest = (Vector2)transform.position + Vector2.up * PlayerChestOffsetY;
                Hitbox.SpawnSparkEffect(chest + aimDir * (slashRadius * 0.95f), hotAccent, Mathf.Lerp(0.58f, 0.82f, ratio), 0.15f, SparkKind.Skill);
                Vector2 topDir = Quaternion.Euler(0f, 0f, 26f) * aimDir;
                Vector2 botDir = Quaternion.Euler(0f, 0f, -26f) * aimDir;
                Hitbox.SpawnSparkEffect(chest + topDir * (slashRadius * 0.85f), accent, 0.48f, 0.13f, SparkKind.Skill);
                Hitbox.SpawnSparkEffect(chest + botDir * (slashRadius * 0.85f), accent, 0.48f, 0.13f, SparkKind.Skill);
            }
        }

        public void PlayDashSlashVfx(Vector2 aimDir, float angleDeg, float scale = 1.28f)
        {
            bool overloaded = overloadSkill != null && overloadSkill.IsOverloaded;
            float effectiveScale = overloaded ? scale * Mathf.Lerp(1.20f, 1.38f, overloadSkill.NormalizedRemaining) : scale;
            StartSlashVfxInternal(aimDir, angleDeg, effectiveScale, slashVfxFrames, useComboFlip: false, invertFlipY: false, spawnOverloadEcho: overloaded);
        }

        private void StartSlashVfxInternal(Vector2 aimDir, float angleDeg, float scale, Sprite[] activeFrames, bool useComboFlip, bool invertFlipY, bool spawnOverloadEcho)
        {
            if (activeFrames == null || activeFrames.Length == 0) return;
            EnsureSlashVfxRenderer();
            if (slashVfxRenderer == null) return;

            visualFeedback?.RegisterSlashVfxRenderer(slashVfxRenderer);
            if (echoSlashVfxRenderer != null) visualFeedback?.RegisterEchoSlashVfxRenderer(echoSlashVfxRenderer);
            if (activeVfxRoutine != null)
            {
                StopCoroutine(activeVfxRoutine);
            }
            activeVfxRoutine = StartCoroutine(PlaySlashVfxRoutine(aimDir, angleDeg, scale, activeFrames, useComboFlip, invertFlipY, spawnOverloadEcho));
        }

        private void StopSlashVfx()
        {
            if (activeVfxRoutine != null)
            {
                StopCoroutine(activeVfxRoutine);
                activeVfxRoutine = null;
            }
            if (slashVfxRenderer != null)
            {
                slashVfxRenderer.gameObject.SetActive(false);
            }
            if (echoSlashVfxRenderer != null)
            {
                echoSlashVfxRenderer.gameObject.SetActive(false);
            }
        }

        private IEnumerator PlaySlashVfxRoutine(Vector2 aimDir, float angleDeg, float scale, Sprite[] activeFrames, bool useComboFlip, bool invertFlipY, bool spawnOverloadEcho)
        {
            GameObject vfxObj = slashVfxRenderer.gameObject;
            vfxObj.SetActive(true);
            vfxObj.transform.localScale = new Vector3(scale, scale, 1f);
            bool flipState;
            if (useComboFlip)
            {
                slashComboFlip = !slashComboFlip;
                flipState = (aimDir.x < 0f) ^ slashComboFlip;
            }
            else
            {
                flipState = (aimDir.x < 0f) ^ invertFlipY;
            }
            slashVfxRenderer.flipY = flipState;
            slashVfxRenderer.transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);

            bool hasEcho = spawnOverloadEcho && echoSlashVfxRenderer != null;
            float echoScale = scale * 1.15f;
            float echoDelay = 0.032f;
            float echoAngle = angleDeg + (slashComboFlip ? -8f : 8f);
            if (hasEcho)
            {
                echoSlashVfxRenderer.flipY = !flipState;
                echoSlashVfxRenderer.transform.rotation = Quaternion.Euler(0f, 0f, echoAngle);
                echoSlashVfxRenderer.transform.localScale = new Vector3(echoScale, echoScale, 1f);
                echoSlashVfxRenderer.color = new Color(1f, 1f, 1f, 0.78f);
                echoSlashVfxRenderer.gameObject.SetActive(false);
            }
            else if (echoSlashVfxRenderer != null)
            {
                echoSlashVfxRenderer.gameObject.SetActive(false);
            }

            float frameTime = 1f / Mathf.Max(1f, slashVfxFps);
            float elapsed = 0f;
            int totalFrames = activeFrames.Length;
            float totalDuration = totalFrames * frameTime;
            float totalRoutineTime = hasEcho ? totalDuration + echoDelay : totalDuration;

            while (elapsed < totalRoutineTime)
            {
                if (elapsed < totalDuration)
                {
                    if (!vfxObj.activeSelf) vfxObj.SetActive(true);
                    int frameIdx = Mathf.Clamp(Mathf.FloorToInt(elapsed / frameTime), 0, totalFrames - 1);
                    slashVfxRenderer.sprite = activeFrames[frameIdx];
                    slashVfxRenderer.transform.position = (Vector2)transform.position + Vector2.up * PlayerChestOffsetY + aimDir * (slashVfxOffset * scale);
                }
                else if (vfxObj.activeSelf)
                {
                    vfxObj.transform.localScale = Vector3.one;
                    vfxObj.SetActive(false);
                }

                if (hasEcho)
                {
                    float echoElapsed = elapsed - echoDelay;
                    if (echoElapsed >= 0f && echoElapsed < totalDuration)
                    {
                        if (!echoSlashVfxRenderer.gameObject.activeSelf) echoSlashVfxRenderer.gameObject.SetActive(true);
                        int echoIdx = Mathf.Clamp(Mathf.FloorToInt(echoElapsed / frameTime), 0, totalFrames - 1);
                        echoSlashVfxRenderer.sprite = activeFrames[echoIdx];
                        echoSlashVfxRenderer.transform.position = (Vector2)transform.position + Vector2.up * PlayerChestOffsetY + aimDir * (slashVfxOffset * echoScale);
                        float fade = 1f - (echoElapsed / totalDuration);
                        echoSlashVfxRenderer.color = new Color(1f, 1f, 1f, 0.80f * fade);
                    }
                    else if (echoSlashVfxRenderer.gameObject.activeSelf)
                    {
                        echoSlashVfxRenderer.gameObject.SetActive(false);
                    }
                }

                yield return null;
                elapsed += Time.deltaTime;
            }

            vfxObj.transform.localScale = Vector3.one;
            vfxObj.SetActive(false);
            if (echoSlashVfxRenderer != null)
            {
                echoSlashVfxRenderer.transform.localScale = Vector3.one;
                echoSlashVfxRenderer.gameObject.SetActive(false);
            }
            activeVfxRoutine = null;
        }
    }
}
