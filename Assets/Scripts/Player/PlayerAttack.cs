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
        private Coroutine staggerRoutine;
        private PlayerSkill_DashSlash dashSkill;
        private MeshRenderer slashMeshRenderer;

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
                    slashCol.offset = Vector2.zero;
                    slashCol.size = Vector2.one;
                }
                var mr = attackSlashEffect.GetComponent<MeshRenderer>();
                slashMeshRenderer = mr;
                if (mr != null)
                {
                    mr.enabled = true;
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
            if (IsInputBlocked) return;
            if (dashSkill == null) dashSkill = GetComponent<PlayerSkill_DashSlash>();
            if (dashSkill != null && dashSkill.enabled)
            {
                if (dashSkill.IsAiming || dashSkill.IsPostDelay || dashSkill.LastExecuteFrame == Time.frameCount) return;
                bool rightMousePressed = Mouse.current != null ? Mouse.current.rightButton.isPressed : Input.GetMouseButton(1);
                if (rightMousePressed && dashSkill.CurrentCharges > 0) return;
            }
            if (playerDodge != null && playerDodge.IsDodging) return;
            if (playerMovement != null && (playerMovement.IsStaggered || playerMovement.IsStunned || !playerMovement.CanMove)) return;
            if (knockbackReceiver != null && knockbackReceiver.IsKnockedBack) return;

            if (Time.time < lastAttackTime + attackCooldown || isAttacking)
            {
                return;
            }

            activeAttackRoutine = StartCoroutine(ExecuteAttackRoutine());
        }

        private IEnumerator ExecuteAttackRoutine()
        {
            isAttacking = true;
            lastAttackTime = Time.time;

            if (mainCamera == null)
            {
                mainCamera = Camera.main;
            }

            // 마우스 월드 좌표 및 조준 방향/각도 계산
            Vector2 mouseScreenPos = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
            Vector3 mouseWorldPos = mainCamera != null
                ? mainCamera.ScreenToWorldPoint(new Vector3(mouseScreenPos.x, mouseScreenPos.y, -mainCamera.transform.position.z))
                : (Vector3)mouseScreenPos;

            Vector2 aimOrigin = (Vector2)transform.position + Vector2.up * PlayerChestOffsetY;
            Vector2 aimDirection = ((Vector2)mouseWorldPos - aimOrigin).normalized;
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

            float angle = Mathf.Atan2(aimDirection.y, aimDirection.x) * Mathf.Rad2Deg;

            // AttackSlashEffect 활성화 및 회전/위치 설정 (공격 범위 박스 전방 표시)
            if (attackSlashEffect != null)
            {
                var mr = slashMeshRenderer != null ? slashMeshRenderer : (slashMeshRenderer = attackSlashEffect.GetComponent<MeshRenderer>());
                if (mr != null)
                {
                    mr.enabled = true;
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
                Vector2 dashVelocity = aimDirection * effectiveDashSpeed;

                rb.gravityScale = 0f;
                rb.linearVelocity = dashVelocity;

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

                    rb.linearVelocity = dashVelocity;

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
    }
}
