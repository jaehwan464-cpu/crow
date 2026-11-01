using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using CROW.Combat;

namespace CROW.Player
{
    [RequireComponent(typeof(Rigidbody2D), typeof(PlayerMovement))]
    public class PlayerDodge : MonoBehaviour
    {
        [Header("Dodge Settings")]
        [SerializeField] private float dashSpeed = 18f;
        [SerializeField] private float dashDuration = 0.22f;
        [SerializeField] private float dashCooldown = 0.32f;
        [SerializeField] private float dodgeBufferTime = 0.15f;
        [SerializeField] private float iFrameDuration = 0.22f;

        [Header("Visual & Ghost Settings")]
        [SerializeField] private float dodgeAlpha = 0.4f;
        [SerializeField] private float ghostSpawnInterval = 0.045f;
        [SerializeField] private float ghostLifetime = 0.2f;
        [SerializeField] private Color ghostTintColor = new Color(0.65f, 0.95f, 1f, 0.45f);

        [Header("References")]
        [SerializeField] private GameObject hurtboxObject;
        [SerializeField] private MeshRenderer playerMeshRenderer;

        private Rigidbody2D rb;
        private PlayerMovement playerMovement;
        private PlayerAttack playerAttack;
        private PlayerVisualFeedback visualFeedback;
        private KnockbackReceiver knockbackReceiver;
        private MeshFilter playerMeshFilter;
        private CROW_Controls controls;
        private MaterialPropertyBlock propBlock;

        private Color originalColor = Color.white;
        private float defaultGravityScale = 3.5f;
        private float lastDodgeTime = -999f;
        private float dodgeBufferCounter;
        private bool isDodging;
        private Coroutine activeDodgeRoutine;

        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorProp = Shader.PropertyToID("_Color");

        public bool IsDodging => isDodging;
        public bool IsInputBlocked { get; set; }

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            playerMovement = GetComponent<PlayerMovement>();
            playerAttack = GetComponent<PlayerAttack>();
            visualFeedback = GetComponent<PlayerVisualFeedback>();
            knockbackReceiver = GetComponent<KnockbackReceiver>();
            controls = new CROW_Controls();
            controls.Newactionmap.Dash.AddBinding("<Mouse>/rightButton");
            propBlock = new MaterialPropertyBlock();

            if (rb != null)
            {
                defaultGravityScale = rb.gravityScale;
            }

            if (hurtboxObject == null)
            {
                Transform hb = transform.Find("Hurtbox");
                if (hb != null) hurtboxObject = hb.gameObject;
            }

            if (playerMeshRenderer == null)
            {
                if (visualFeedback != null && visualFeedback.BodyRenderer != null)
                {
                    playerMeshRenderer = visualFeedback.BodyRenderer;
                }
                else
                {
                    Transform body = transform.Find("VisualRoot/Body");
                    if (body == null) body = transform.Find("Cube");
                    if (body != null)
                    {
                        playerMeshRenderer = body.GetComponent<MeshRenderer>();
                    }
                }
            }

            if (playerMeshRenderer != null)
            {
                playerMeshFilter = playerMeshRenderer.GetComponent<MeshFilter>();
                if (playerMeshRenderer.sharedMaterial != null)
                {
                    if (playerMeshRenderer.sharedMaterial.HasProperty(BaseColorProp))
                    {
                        originalColor = playerMeshRenderer.sharedMaterial.GetColor(BaseColorProp);
                    }
                    else if (playerMeshRenderer.sharedMaterial.HasProperty(LegacyColorProp))
                    {
                        originalColor = playerMeshRenderer.sharedMaterial.GetColor(LegacyColorProp);
                    }
                }
            }
        }

        private void OnEnable()
        {
            controls.Enable();
            controls.Newactionmap.Dash.performed += OnDashPerformed;
        }

        private void OnDisable()
        {
            controls.Newactionmap.Dash.performed -= OnDashPerformed;
            controls.Disable();

            ForceRestoreState();
        }

        private void OnDestroy()
        {
            ForceRestoreState();
            controls.Dispose();
        }

        private void Update()
        {
            if (IsInputBlocked)
            {
                dodgeBufferCounter = 0f;
                return;
            }

            if (dodgeBufferCounter > 0f)
            {
                dodgeBufferCounter -= Time.unscaledDeltaTime;
                TryExecuteBufferedDodge();
            }

            // 방향키(A 또는 D)를 누르는 중에 S 키 입력 시 회피(구르기) 발동
            Vector2 moveInput = controls.Newactionmap.Newaction.ReadValue<Vector2>();
            bool isHoldingHorizontal = Mathf.Abs(moveInput.x) > 0.1f;
            bool sPressedThisFrame = Keyboard.current != null && Keyboard.current.sKey.wasPressedThisFrame;

            if (isHoldingHorizontal && sPressedThisFrame)
            {
                dodgeBufferCounter = dodgeBufferTime;
                TryExecuteBufferedDodge();
            }
        }

        private void OnDashPerformed(InputAction.CallbackContext context)
        {
            if (IsInputBlocked) return;
            dodgeBufferCounter = dodgeBufferTime;
            TryExecuteBufferedDodge();
        }

        private void TryExecuteBufferedDodge()
        {
            if (isDodging) return;
            if (Time.unscaledTime < lastDodgeTime + dashCooldown) return;

            // 공중 회피 차단: 오직 지상(IsGrounded)에서만 발동 (체공 중 누른 입력은 착지 시 버퍼로 발동)
            if (playerMovement != null)
            {
                playerMovement.RefreshGrounded();
                if (!playerMovement.IsGrounded || playerMovement.IsStaggered) return;
            }
            if (knockbackReceiver != null && knockbackReceiver.IsKnockedBack) return;

            // 공격 도중 회피 입력 시 공격 즉시 캔슬 후 회피 전환
            if (playerAttack != null && playerAttack.IsAttacking)
            {
                playerAttack.CancelAttackForDodge();
            }

            dodgeBufferCounter = 0f;
            activeDodgeRoutine = StartCoroutine(ExecuteDodgeRoutine());
        }

        private IEnumerator ExecuteDodgeRoutine()
        {
            isDodging = true;
            lastDodgeTime = Time.unscaledTime;

            // 1. 회피 방향 결정 (이동 입력 우선, 무입력 시 바라보는 정면 방향)
            Vector2 moveInput = controls.Newactionmap.Newaction.ReadValue<Vector2>();
            float dodgeDir;
            if (Mathf.Abs(moveInput.x) > 0.01f)
            {
                dodgeDir = Mathf.Sign(moveInput.x);
                if (playerMovement != null)
                {
                    playerMovement.FacingDirection = dodgeDir;
                }
            }
            else
            {
                dodgeDir = playerMovement != null ? playerMovement.FacingDirection : 1f;
            }

            // 2. 점프/이동/중력 간섭 차단
            if (playerMovement != null)
            {
                playerMovement.ClearJumpBuffer();
                playerMovement.IsDashing = true;
            }

            rb.gravityScale = 0f;
            rb.linearVelocity = new Vector2(dodgeDir * dashSpeed, 0f);

            // 3. 무적 프레임(Hurtbox 비활성화) 활성화 (몸체 관통은 상시 적용됨)
            if (hurtboxObject != null)
            {
                hurtboxObject.SetActive(false);
            }

            // 4. 반투명(Alpha 0.4) 처리 및 첫 잔상 생성
            SetPlayerAlpha(dodgeAlpha);
            SpawnGhostAfterimage();

            float elapsed = 0f;
            float ghostTimer = 0f;
            bool iFrameRestored = false;

            while (elapsed < dashDuration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                ghostTimer += dt;

                rb.linearVelocity = new Vector2(dodgeDir * dashSpeed, 0f);

                if (playerMovement != null)
                {
                    playerMovement.ClearJumpBuffer();
                }

                if (!iFrameRestored && elapsed >= iFrameDuration)
                {
                    iFrameRestored = true;
                    if (hurtboxObject != null)
                    {
                        hurtboxObject.SetActive(true);
                    }
                }

                if (ghostTimer >= ghostSpawnInterval)
                {
                    ghostTimer -= ghostSpawnInterval;
                    SpawnGhostAfterimage();
                }

                yield return null;
            }

            // 5. 회피 종료 및 물리/비주얼 완전 복원 (Zero-Slide 정지)
            if (hurtboxObject != null)
            {
                hurtboxObject.SetActive(true);
            }
            SetPlayerAlpha(1f);

            rb.gravityScale = defaultGravityScale;
            rb.linearVelocity = Vector2.zero;

            if (playerMovement != null)
            {
                playerMovement.ClearJumpBuffer();
                playerMovement.IsDashing = false;
            }

            isDodging = false;
            activeDodgeRoutine = null;
        }

        private void ForceRestoreState()
        {
            if (isDodging)
            {
                if (hurtboxObject != null) hurtboxObject.SetActive(true);
                SetPlayerAlpha(1f);
                if (rb != null) rb.gravityScale = defaultGravityScale;
                if (playerMovement != null) playerMovement.IsDashing = false;
                isDodging = false;
            }
        }

        public void ResetDodgeState()
        {
            if (activeDodgeRoutine != null)
            {
                StopCoroutine(activeDodgeRoutine);
                activeDodgeRoutine = null;
            }

            isDodging = false;
            IsInputBlocked = false;
            lastDodgeTime = -999f;
            dodgeBufferCounter = 0f;

            if (hurtboxObject != null)
            {
                hurtboxObject.SetActive(true);
            }

            SetPlayerAlpha(1f);

            if (rb != null)
            {
                rb.gravityScale = defaultGravityScale;
            }

            if (playerMovement != null)
            {
                playerMovement.IsDashing = false;
            }
        }

        private void SetPlayerAlpha(float alpha)
        {
            if (visualFeedback != null)
            {
                visualFeedback.SetAlpha(alpha);
                return;
            }

            if (playerMeshRenderer == null) return;

            Color c = new Color(originalColor.r, originalColor.g, originalColor.b, alpha);
            playerMeshRenderer.GetPropertyBlock(propBlock);
            propBlock.SetColor(BaseColorProp, c);
            propBlock.SetColor(LegacyColorProp, c);
            playerMeshRenderer.SetPropertyBlock(propBlock);
        }

        private void SpawnGhostAfterimage()
        {
            if (playerMeshRenderer == null || playerMeshFilter == null || playerMeshFilter.sharedMesh == null)
            {
                return;
            }

            GameObject ghost = new GameObject("PlayerDodge_Ghost");
            Transform srcTransform = playerMeshRenderer.transform;
            ghost.transform.SetPositionAndRotation(
                new Vector3(srcTransform.position.x, srcTransform.position.y, srcTransform.position.z + 0.05f),
                srcTransform.rotation
            );
            ghost.transform.localScale = srcTransform.lossyScale;

            MeshFilter mf = ghost.AddComponent<MeshFilter>();
            mf.sharedMesh = playerMeshFilter.sharedMesh;

            MeshRenderer mr = ghost.AddComponent<MeshRenderer>();
            mr.sharedMaterial = playerMeshRenderer.sharedMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            DodgeGhostFadeVfx fade = ghost.AddComponent<DodgeGhostFadeVfx>();
            fade.Initialize(mr, ghostTintColor, ghostLifetime);
        }
    }

    public class DodgeGhostFadeVfx : MonoBehaviour
    {
        private MeshRenderer targetRenderer;
        private MaterialPropertyBlock propBlock;
        private Color baseColor;
        private float duration = 0.2f;
        private float elapsed;

        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorProp = Shader.PropertyToID("_Color");

        public void Initialize(MeshRenderer renderer, Color startColor, float lifeTime)
        {
            targetRenderer = renderer;
            baseColor = startColor;
            duration = Mathf.Max(0.05f, lifeTime);
            propBlock = new MaterialPropertyBlock();
            ApplyAlpha(baseColor.a);
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            ApplyAlpha(Mathf.Lerp(baseColor.a, 0f, t));

            if (elapsed >= duration)
            {
                Destroy(gameObject);
            }
        }

        private void ApplyAlpha(float alpha)
        {
            if (targetRenderer == null) return;

            Color c = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);
            targetRenderer.GetPropertyBlock(propBlock);
            propBlock.SetColor(BaseColorProp, c);
            propBlock.SetColor(LegacyColorProp, c);
            targetRenderer.SetPropertyBlock(propBlock);
        }
    }
}
