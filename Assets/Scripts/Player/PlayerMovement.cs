using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using CROW.Combat;
using CROW.Environment;

namespace CROW.Player
{
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public class PlayerMovement : MonoBehaviour
    {
        #region Serialized Settings
        [Header("Movement Settings")]
        [SerializeField] private float moveSpeed = 8f;

        [Header("Jump & Drop-Through Settings")]
        [SerializeField] private float jumpForce = 14f;
        [SerializeField] private float jumpCutMultiplier = 1f;
        [SerializeField] private float coyoteTime = 0.15f;
        [SerializeField] private float jumpBufferTime = 0.15f;
        [SerializeField] private float dropThroughDuration = 0.3f;

        [Header("Ground Check Settings")]
        [SerializeField] private Transform groundCheckPoint;
        [SerializeField] private Vector2 groundCheckSize = new Vector2(0.56f, 0.12f);
        [SerializeField] private LayerMask groundLayer;

        [Header("Stun & Wall Splat Settings")]
        [SerializeField] private float wallSplatStunBonus = 0.5f;
        #endregion

        #region Internal Components & Cache
        private Rigidbody2D rb;
        private BoxCollider2D bodyCollider;
        private KnockbackReceiver knockbackReceiver;
        private PlayerSkill_DashSlash dashSkill;
        private Animator animator;
        private SpriteRenderer spriteRenderer;
        private CROW_Controls controls;
        private StairPlatform[] sceneStairs;

        private readonly List<Collider2D> droppedPlatforms = new List<Collider2D>(8);
        private static readonly Collider2D[] OverlapResults = new Collider2D[16];
        private static readonly RaycastHit2D[] s_GroundNormalBuffer = new RaycastHit2D[16];
        private static readonly RaycastHit2D[] s_SnapBuffer = new RaycastHit2D[16];

        private Vector3 spawnPosition;
        private float defaultGravityScale = 3.5f;
        private float horizontalInput;
        private float verticalInput;
        private float facingDirection = 1f;

        private float coyoteTimeCounter;
        private float jumpBufferCounter;
        private float dropThroughTimer;
        private float stairEngageGraceTimer;

        private StairPlatform activeStair;
        private bool stairClimbEngaged => activeStair != null;
        private bool isGrounded;
        private bool isJumping;

        private bool canMove = true;
        private bool canJump = true;
        private bool isStunned;
        private float stunTimer;
        private bool allowWallSplatStunBonus;
        private Coroutine activeStunRoutine;
        private GameObject stunVisualRoot;
        private Transform[] stunStarPivots;
        private static Material sharedStunStarMaterial;
        #endregion

        #region Public API
        public bool IsGrounded => isGrounded;
        public bool IsClimbingStairs => activeStair != null;
        public StairPlatform ActiveStair => activeStair;
        public bool IsDashing { get; set; }
        public bool IsStaggered { get; set; }
        public bool IsInputBlocked { get; set; }
        public bool CanMove => canMove;
        public bool CanJump => canJump;
        public bool IsStunned => isStunned;
        public float RemainingStunTime => stunTimer;
        public float FacingDirection
        {
            get => facingDirection;
            set => facingDirection = value >= 0f ? 1f : -1f;
        }

        public void ApplyStun(float duration)
        {
            ApplyStun(duration, true);
        }

        public void ApplyStun(float duration, bool enableWallSplatBonus)
        {
            if (duration <= 0f || !isActiveAndEnabled) return;

            GetComponent<PlayerAttack>()?.CancelCurrentAttackState();
            GetComponent<PlayerSkill_DashSlash>()?.CancelAiming();

            if (isStunned && activeStunRoutine != null)
            {
                stunTimer = Mathf.Max(stunTimer, duration);
                allowWallSplatStunBonus = enableWallSplatBonus;
                SetStunVisualActive(true);
                return;
            }

            if (activeStunRoutine != null)
            {
                StopCoroutine(activeStunRoutine);
            }
            activeStunRoutine = StartCoroutine(StunRoutine(duration, enableWallSplatBonus));
        }

        public void ClearStun()
        {
            if (activeStunRoutine != null)
            {
                StopCoroutine(activeStunRoutine);
                activeStunRoutine = null;
            }

            stunTimer = 0f;
            isStunned = false;
            canMove = true;
            canJump = true;
            allowWallSplatStunBonus = false;
            SetStunVisualActive(false);
        }

        /// <summary>
        /// 플레이어가 계단 상단 진입부 부근에 위치하여 하강 진입을 시도하는 조건인지 확인합니다.
        /// </summary>
        public bool CanDescendStair(float horizontalDir)
        {
            if (activeStair != null) return true;
            if (sceneStairs == null || sceneStairs.Length == 0)
            {
                sceneStairs = StairPlatform.GetCachedStairs();
            }
            if (sceneStairs == null) return false;

            Vector2 feetPos = transform.position;
            for (int i = 0; i < sceneStairs.Length; i++)
            {
                StairPlatform stair = sceneStairs[i];
                if (stair == null || stair.StairCollider == null) continue;

                Bounds sBounds = stair.StairCollider.bounds;
                float ascendDir = stair.AscendDirectionX;
                float topEntryX = ascendDir > 0f ? sBounds.max.x : sBounds.min.x;
                bool nearTopEntry = Mathf.Abs(feetPos.x - topEntryX) <= 1.0f && Mathf.Abs(feetPos.y - stair.TopY) <= 0.45f;
                bool movingDownStair = horizontalDir * -ascendDir > 0.1f;
                if (nearTopEntry && movingDownStair)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 플레이어가 현재 하향 관통 가능한 일방통행 발판(One-Way Platform) 위에 서 있는지 확인합니다.
        /// </summary>
        public bool IsStandingOnOneWayPlatform()
        {
            if (bodyCollider == null) return false;
            Vector2 scanCenter = (Vector2)transform.position + new Vector2(0f, 0.02f);
            Vector2 directScanSize = new Vector2(bodyCollider.size.x + 0.06f, 0.4f);
            int count = Physics2D.OverlapBox(scanCenter, directScanSize, 0f, ContactFilter2D.noFilter, OverlapResults);
            for (int i = 0; i < count; i++)
            {
                Collider2D col = OverlapResults[i];
                if (col == null || col == bodyCollider || col.isTrigger || col.transform.IsChildOf(transform)) continue;
                if (((1 << col.gameObject.layer) & groundLayer.value) == 0) continue;
                if (col.usedByEffector && !StairPlatform.IsStairCollider(col))
                {
                    return true;
                }
            }
            return false;
        }

        public void ClearJumpBuffer() => jumpBufferCounter = 0f;

        public void DismountStair()
        {
            activeStair = null;
            stairEngageGraceTimer = 0f;
            UpdateStairsAndPlatforms();
        }

        /// <summary>
        /// 회피/공격 돌진 시 진입 가능한 계단을 탐색하고 탑승을 활성화합니다.
        /// </summary>
        public StairPlatform TryEngageStairForDash(float dashDir)
        {
            if (activeStair != null) return activeStair;
            if (sceneStairs == null || sceneStairs.Length == 0)
            {
                sceneStairs = StairPlatform.GetCachedStairs();
            }
            if (sceneStairs == null) return null;

            Vector2 feetPos = rb != null ? rb.position : (Vector2)transform.position;
            for (int i = 0; i < sceneStairs.Length; i++)
            {
                StairPlatform stair = sceneStairs[i];
                if (stair == null || stair.StairCollider == null) continue;

                Bounds sBounds = stair.StairCollider.bounds;
                float ascendDir = stair.AscendDirectionX;
                float topEntryX = ascendDir > 0f ? sBounds.max.x : sBounds.min.x;
                float bottomEntryX = ascendDir > 0f ? sBounds.min.x : sBounds.max.x;

                // 1. 상단 입구 부근 및 상단에서 계단 경사면 진입 (하강 방향 돌진/회피)
                bool nearTopY = Mathf.Abs(feetPos.y - stair.TopY) <= 0.6f;
                bool enteredTopSlope = ascendDir > 0f
                    ? (feetPos.x <= topEntryX + 0.5f && feetPos.x >= sBounds.min.x - 0.2f)
                    : (feetPos.x >= topEntryX - 0.5f && feetPos.x <= sBounds.max.x + 0.2f);
                bool movingDown = dashDir * -ascendDir > 0.1f;
                if (nearTopY && enteredTopSlope && movingDown)
                {
                    activeStair = stair;
                    stairEngageGraceTimer = 0.5f;
                    UpdateStairsAndPlatforms();
                    return stair;
                }

                // 2. 하단 입구 부근에서는 오직 W키(상향 입력)를 누른 상태에서만 계단 등판 탑승
                // (평지에서 회피를 눌렀을 때는 앞에 계단이 있더라도 바로 계단으로 올라가지 않고 평지로 직진)
                bool movingUp = dashDir * ascendDir > 0.1f;
                if (verticalInput > 0.35f && movingUp && stair.IsNearBottomEntry(feetPos, dashDir))
                {
                    activeStair = stair;
                    stairEngageGraceTimer = 0.5f;
                    UpdateStairsAndPlatforms();
                    return stair;
                }
            }

            return null;
        }

        public void RefreshGrounded()
        {
            UpdateStairsAndPlatforms();
            CheckGrounded();
        }

        public void ResetToSpawn()
        {
            EnsureComponents();
            RestoreDroppedPlatforms();
            ClearStun();

            dropThroughTimer = 0f;
            activeStair = null;
            stairEngageGraceTimer = 0f;
            coyoteTimeCounter = 0f;
            jumpBufferCounter = 0f;
            isJumping = false;
            IsDashing = false;
            IsStaggered = false;
            IsInputBlocked = false;
            facingDirection = 1f;

            if (knockbackReceiver != null) knockbackReceiver.ClearKnockback();

            transform.position = spawnPosition;
            if (rb != null)
            {
                rb.simulated = true;
                rb.position = spawnPosition;
                rb.linearVelocity = Vector2.zero;
                rb.gravityScale = defaultGravityScale;
            }

            UpdateStairsAndPlatforms();
            CheckGrounded();
        }
        #endregion

        #region Unity Lifecycle
        private void Awake()
        {
            EnsureComponents();
            controls = new CROW_Controls();
            spawnPosition = transform.position;

            if (rb != null)
            {
                if (rb.gravityScale <= 0.01f) rb.gravityScale = 3.5f;
                defaultGravityScale = rb.gravityScale;
            }

            InitGroundLayer();
            SyncGroundCheckWidth();
            ConfigureCollisionExclusions();
        }

        private void Start()
        {
            CacheSceneStairs();
            UpdateStairsAndPlatforms();
            CheckGrounded();
            UpdateAnimationSync();
        }

        private void OnValidate()
        {
            InitGroundLayer();
            SyncGroundCheckWidth();
            ConfigureCollisionExclusions();
        }

        private void OnEnable()
        {
            EnsureComponents();
            if (controls == null) controls = new CROW_Controls();
            controls.Enable();
            controls.Newactionmap.Jump.started += OnJumpStarted;
            controls.Newactionmap.Jump.canceled += OnJumpCanceled;

            if (knockbackReceiver != null)
            {
                knockbackReceiver.OnWallSplat -= HandleWallSplat;
                knockbackReceiver.OnWallSplat += HandleWallSplat;
            }
        }

        private void OnDisable()
        {
            if (controls != null)
            {
                controls.Newactionmap.Jump.started -= OnJumpStarted;
                controls.Newactionmap.Jump.canceled -= OnJumpCanceled;
                controls.Disable();
            }

            if (knockbackReceiver != null)
            {
                knockbackReceiver.OnWallSplat -= HandleWallSplat;
            }

            ClearStun();
            RestoreDroppedPlatforms();
            if (rb != null && !IsDashing)
            {
                rb.gravityScale = defaultGravityScale;
            }
        }

        private void OnDestroy()
        {
            controls?.Dispose();
            if (stunVisualRoot != null)
            {
                if (Application.isPlaying) Destroy(stunVisualRoot);
                else DestroyImmediate(stunVisualRoot);
            }
        }

        private void Update()
        {
            if (IsInputBlocked || !canMove)
            {
                horizontalInput = 0f;
                verticalInput = 0f;
                coyoteTimeCounter = 0f;
                jumpBufferCounter = 0f;
                UpdateAnimationSync();
                return;
            }

            ReadInput();
            UpdateTimers();
            UpdateAnimationSync();

            // S키 입력 시 하향 관통 (계단/발판 낙하)
            if (!IsDashing && !IsStaggered && verticalInput < -0.5f && dropThroughTimer <= 0f)
            {
                TryTriggerDropThrough();
            }
        }

        private void UpdateAnimationSync()
        {
            if (animator != null)
            {
                float speed = rb != null ? Mathf.Abs(rb.linearVelocity.x) : Mathf.Abs(horizontalInput * moveSpeed);
                if (!canMove || isStunned) speed = 0f;
                animator.SetFloat("Speed", speed);
                animator.SetBool("IsGrounded", isGrounded);
                animator.SetBool("MoveInput", Mathf.Abs(horizontalInput) > 0.1f);
            }

            if (spriteRenderer != null)
            {
                bool isLockedFacingState = animator != null && (
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_Slide") ||
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_Death") ||
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_DashSlash") ||
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_Slash_1") ||
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_Slash_Up") ||
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_Slash_Down"));

                if (isLockedFacingState)
                {
                    spriteRenderer.flipX = facingDirection < 0f;
                }
                else if (horizontalInput < -0.01f)
                {
                    spriteRenderer.flipX = true;
                }
                else if (horizontalInput > 0.01f)
                {
                    spriteRenderer.flipX = false;
                }
                else
                {
                    spriteRenderer.flipX = facingDirection < 0f;
                }
            }
        }

        public void TriggerAttackAnimation(int attackDir = 0)
        {
            EnsureComponents();
            if (spriteRenderer != null)
            {
                spriteRenderer.flipX = facingDirection < 0f;
            }
            if (animator != null)
            {
                animator.SetInteger("AttackDir", attackDir);
                animator.ResetTrigger("CancelAttack");
                animator.SetTrigger("Attack");
            }
        }

        public void CancelAttackAnimation()
        {
            EnsureComponents();
            if (animator != null)
            {
                animator.ResetTrigger("Attack");
                animator.SetTrigger("CancelAttack");
            }
        }

        public void TriggerDeathAnimation(float knockbackDirX = 0f)
        {
            EnsureComponents();
            if (Mathf.Abs(knockbackDirX) > 0.01f)
            {
                // CROW_Death falls backward (-X when facing right), so face opposite knockback travel
                facingDirection = knockbackDirX > 0f ? -1f : 1f;
            }
            if (spriteRenderer != null)
            {
                spriteRenderer.flipX = facingDirection < 0f;
            }
            if (animator != null)
            {
                animator.ResetTrigger("Attack");
                animator.SetTrigger("CancelAttack");
                animator.SetBool("IsDead", true);
                animator.ResetTrigger("Die");
                animator.SetTrigger("Die");
            }
        }

        public void ResetDeathAnimation()
        {
            EnsureComponents();
            if (animator != null)
            {
                animator.ResetTrigger("Die");
                animator.SetBool("IsDead", false);
            }
        }

        public void TriggerDodgeAnimation(float dodgeDir)
        {
            EnsureComponents();
            if (Mathf.Abs(dodgeDir) > 0.01f)
            {
                facingDirection = dodgeDir >= 0f ? 1f : -1f;
            }
            if (spriteRenderer != null)
            {
                spriteRenderer.flipX = facingDirection < 0f;
            }
            if (animator != null)
            {
                animator.ResetTrigger("CancelDodge");
                animator.SetBool("IsDodging", true);
                animator.ResetTrigger("Dodge");
                animator.SetTrigger("Dodge");
                if (animator.isActiveAndEnabled)
                {
                    animator.Update(0f);
                }
            }
        }

        public void EndDodgeAnimation()
        {
            EnsureComponents();
            if (animator != null)
            {
                animator.SetBool("IsDodging", false);
            }
        }

        public void CancelDodgeAnimation()
        {
            EnsureComponents();
            if (animator != null)
            {
                animator.ResetTrigger("Dodge");
                animator.SetBool("IsDodging", false);
                animator.SetTrigger("CancelDodge");
            }
        }

        private void FixedUpdate()
        {
            if (IsDashing) return;

            bool wasGrounded = isGrounded;
            UpdateStairsAndPlatforms();
            CheckGrounded();

            // 지상에서 완만한 경사/계단을 내려갈 때 튀지 않도록 스냅
            if (wasGrounded && !isGrounded && !isJumping && dropThroughTimer <= 0f)
            {
                TrySnapToGround();
            }

            if (IsStaggered || (knockbackReceiver != null && knockbackReceiver.IsKnockedBack))
            {
                rb.gravityScale = defaultGravityScale;
                return;
            }

            HandleMovement();
            HandleJump();
        }
        #endregion

        #region Input & Timers
        private void ReadInput()
        {
            Vector2 raw = controls.Newactionmap.Newaction.ReadValue<Vector2>();
            horizontalInput = Mathf.Abs(raw.x) > 0.1f ? Mathf.Sign(raw.x) : 0f;
            verticalInput = Mathf.Abs(raw.y) > 0.1f ? Mathf.Sign(raw.y) : 0f;

            if (Mathf.Abs(horizontalInput) > 0.01f)
            {
                facingDirection = Mathf.Sign(horizontalInput);
            }
        }

        private void UpdateTimers()
        {
            if (stairEngageGraceTimer > 0f) stairEngageGraceTimer -= Time.deltaTime;

            if (dropThroughTimer > 0f)
            {
                dropThroughTimer -= Time.deltaTime;
                if (dropThroughTimer <= 0f)
                {
                    dropThroughTimer = 0f;
                    RestoreDroppedPlatforms();
                    UpdateStairsAndPlatforms();
                }
            }

            if (isGrounded) coyoteTimeCounter = coyoteTime;
            else coyoteTimeCounter -= Time.deltaTime;

            if (jumpBufferCounter > 0f) jumpBufferCounter -= Time.deltaTime;
        }

        private void OnJumpStarted(InputAction.CallbackContext context)
        {
            if (IsDashing || IsInputBlocked || !canJump || isStunned) return;
            jumpBufferCounter = jumpBufferTime;
        }

        private void OnJumpCanceled(InputAction.CallbackContext context)
        {
            if (jumpCutMultiplier < 0.99f && isJumping && rb != null && rb.linearVelocity.y > 0f)
            {
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, rb.linearVelocity.y * jumpCutMultiplier);
                isJumping = false;
            }
        }
        #endregion

        #region Movement & Jump Solvers
        private void HandleMovement()
        {
            float effectiveHorizontal = canMove ? horizontalInput : 0f;
            float currentMoveSpeed = moveSpeed;

            if (isGrounded && !isJumping && dropThroughTimer <= 0f)
            {
                Vector2 slopeNormal = GetGroundNormal();
                bool onSlope = slopeNormal.y < 0.995f && slopeNormal.y > 0.7f;

                // 정지 시 (Zero-Slide: 미끄러짐 완전 차단)
                if (Mathf.Abs(effectiveHorizontal) < 0.01f)
                {
                    rb.gravityScale = onSlope ? 0f : defaultGravityScale;
                    rb.linearVelocity = onSlope ? Vector2.zero : new Vector2(0f, Mathf.Min(rb.linearVelocity.y, 0f));
                    return;
                }

                rb.gravityScale = defaultGravityScale;
                Vector2 tangent = new Vector2(slopeNormal.y, -slopeNormal.x).normalized;
                rb.linearVelocity = tangent * (effectiveHorizontal * currentMoveSpeed);
                return;
            }

            // 공중 이동
            rb.gravityScale = defaultGravityScale;
            rb.linearVelocity = new Vector2(effectiveHorizontal * currentMoveSpeed, rb.linearVelocity.y);
        }

        private void HandleJump()
        {
            if (!canJump || isStunned) return;

            if (jumpBufferCounter > 0f && coyoteTimeCounter > 0f)
            {
                rb.gravityScale = defaultGravityScale;
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, jumpForce);
                jumpBufferCounter = 0f;
                coyoteTimeCounter = 0f;
                isJumping = true;
            }
        }

        private IEnumerator StunRoutine(float duration, bool enableWallSplatBonus)
        {
            isStunned = true;
            canMove = false;
            canJump = false;
            allowWallSplatStunBonus = enableWallSplatBonus;
            stunTimer = duration;

            horizontalInput = 0f;
            verticalInput = 0f;
            jumpBufferCounter = 0f;

            SetStunVisualActive(true);

            while (stunTimer > 0f)
            {
                stunTimer -= Time.deltaTime;
                UpdateStunVisualAnimation();
                yield return null;
            }

            stunTimer = 0f;
            isStunned = false;
            canMove = true;
            canJump = true;
            allowWallSplatStunBonus = false;
            SetStunVisualActive(false);
            activeStunRoutine = null;
        }

        private void HandleWallSplat(float bonusGroggy, Vector2 impactPoint)
        {
            if (isStunned && allowWallSplatStunBonus)
            {
                allowWallSplatStunBonus = false;
                stunTimer += wallSplatStunBonus;
                Debug.Log($"[PlayerMovement] 방패 밀치기 Wall Splat! 스턴 {wallSplatStunBonus:F1}초 추가 -> 잔여 스턴: {stunTimer:F2}초");
            }
        }

        private void EnsureStunVisual()
        {
            if (!Application.isPlaying || stunVisualRoot != null) return;

            stunVisualRoot = new GameObject("PlayerStun_StarsVisual");
            stunVisualRoot.hideFlags = HideFlags.DontSave;
            stunVisualRoot.transform.SetParent(transform, false);
            stunVisualRoot.transform.localPosition = new Vector3(0f, 1.96f, -0.25f);

            if (sharedStunStarMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                sharedStunStarMaterial = new Material(shader != null ? shader : Shader.Find("Hidden/Internal-Colored"));
                Color starYellow = new Color(1f, 0.9f, 0.15f, 1f);
                sharedStunStarMaterial.color = starYellow;
                if (sharedStunStarMaterial.HasProperty("_BaseColor"))
                {
                    sharedStunStarMaterial.SetColor("_BaseColor", starYellow);
                }
            }

            const int starCount = 3;
            stunStarPivots = new Transform[starCount];
            for (int i = 0; i < starCount; i++)
            {
                GameObject starPivot = new GameObject($"StunStar_{i}");
                starPivot.hideFlags = HideFlags.DontSave;
                starPivot.transform.SetParent(stunVisualRoot.transform, false);

                // 십자형 + 마름모형 4각 별 조립 (스프라이트 에셋 의존성 없음)
                CreateStarQuad(starPivot.transform, "BladeA", new Vector3(0.18f, 0.045f, 1f), 0f);
                CreateStarQuad(starPivot.transform, "BladeB", new Vector3(0.045f, 0.18f, 1f), 0f);
                CreateStarQuad(starPivot.transform, "Core", new Vector3(0.09f, 0.09f, 1f), 45f);

                stunStarPivots[i] = starPivot.transform;
            }

            stunVisualRoot.SetActive(false);
        }

        private static void CreateStarQuad(Transform parent, string partName, Vector3 scale, float zAngle)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = partName;
            quad.hideFlags = HideFlags.DontSave;
            Collider col3D = quad.GetComponent<Collider>();
            if (col3D != null) Destroy(col3D);

            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = Vector3.zero;
            quad.transform.localRotation = Quaternion.Euler(0f, 0f, zAngle);
            quad.transform.localScale = scale;

            MeshRenderer mr = quad.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = sharedStunStarMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.sortingOrder = 45;
            }
        }

        private void SetStunVisualActive(bool active)
        {
            if (active)
            {
                EnsureStunVisual();
                if (stunVisualRoot != null)
                {
                    stunVisualRoot.SetActive(true);
                    UpdateStunVisualAnimation();
                }
            }
            else if (stunVisualRoot != null)
            {
                stunVisualRoot.SetActive(false);
            }
        }

        private void UpdateStunVisualAnimation()
        {
            if (stunVisualRoot == null || stunStarPivots == null) return;

            float baseAngle = Time.time * 6.5f;
            const float orbitRadiusX = 0.36f;
            const float orbitRadiusY = 0.09f;

            for (int i = 0; i < stunStarPivots.Length; i++)
            {
                Transform star = stunStarPivots[i];
                if (star == null) continue;

                float angle = baseAngle + (i * Mathf.PI * 2f / stunStarPivots.Length);
                float x = Mathf.Cos(angle) * orbitRadiusX;
                float y = Mathf.Sin(angle) * orbitRadiusY;
                float depthScale = Mathf.Lerp(0.75f, 1.15f, (Mathf.Sin(angle) + 1f) * 0.5f);

                star.localPosition = new Vector3(x, y, 0f);
                star.localRotation = Quaternion.Euler(0f, 0f, Time.time * 280f + i * 60f);
                star.localScale = Vector3.one * depthScale;
            }
        }
        #endregion

        #region Stairs & One-Way Platform Controller
        private void UpdateStairsAndPlatforms()
        {
            EnsureComponents();
            if (bodyCollider == null) return;
            CacheSceneStairs();

            Vector2 feetPos = transform.position;
            bool anyStairClimbing = false;

            if (dropThroughTimer > 0f)
            {
                activeStair = null;
                stairEngageGraceTimer = 0f;
                if (sceneStairs != null)
                {
                    for (int i = 0; i < sceneStairs.Length; i++)
                    {
                        if (sceneStairs[i] != null && sceneStairs[i].StairCollider != null)
                        {
                            Physics2D.IgnoreCollision(bodyCollider, sceneStairs[i].StairCollider, true);
                        }
                    }
                }
            }
            else if (sceneStairs != null)
            {
                // 탑승 중인 계단이 없을 때는 진입 가능한 계단을 탐색
                if (activeStair == null)
                {
                    for (int i = 0; i < sceneStairs.Length; i++)
                    {
                        StairPlatform stair = sceneStairs[i];
                        if (stair == null || stair.StairCollider == null) continue;

                        Bounds sBounds = stair.StairCollider.bounds;
                        float ascendDir = stair.AscendDirectionX;
                        bool inStairHorizontal = (feetPos.x >= sBounds.min.x - 0.8f && feetPos.x <= sBounds.max.x + 0.8f);

                        // 1. 하단 진입부에서 W키 입력 시 계단 탑승 활성화
                        if (verticalInput > 0.35f && stair.IsNearBottomEntry(feetPos, horizontalInput))
                        {
                            activeStair = stair;
                            stairEngageGraceTimer = 0.5f;
                            break;
                        }

                        // 2. 상단 진입부에서 S키 + 계단 하강 이동 시 계단 탑승 활성화
                        float topEntryX = ascendDir > 0f ? sBounds.max.x : sBounds.min.x;
                        bool nearTopEntry = Mathf.Abs(feetPos.x - topEntryX) <= 1.0f && Mathf.Abs(feetPos.y - stair.TopY) <= 0.45f;
                        bool movingDownStair = horizontalInput * -ascendDir > 0.1f;
                        if (verticalInput < -0.35f && nearTopEntry && movingDownStair)
                        {
                            activeStair = stair;
                            stairEngageGraceTimer = 0.5f;
                            break;
                        }

                        // 3. 점프/체공 중 계단 경사면 위로 하강 착지 시 계단 탑승 활성화 (Jump Landing)
                        float surfaceY = stair.GetSurfaceYAt(feetPos.x);
                        bool fallingOntoStair = (!isGrounded || isJumping || feetPos.y > stair.BottomY + 0.2f) &&
                                                rb != null && rb.linearVelocity.y <= 0.1f &&
                                                inStairHorizontal &&
                                                feetPos.y >= surfaceY - 0.12f &&
                                                feetPos.y <= surfaceY + 0.45f;
                        if (fallingOntoStair)
                        {
                            activeStair = stair;
                            stairEngageGraceTimer = 0.35f;
                            break;
                        }
                    }
                }
                else
                {
                    // 현재 탑승 중인 계단 탈출/착지 조건 검사
                    Bounds aBounds = activeStair.StairCollider.bounds;
                    float ascendDir = activeStair.AscendDirectionX;
                    bool inStairHorizontal = (feetPos.x >= aBounds.min.x - 0.8f && feetPos.x <= aBounds.max.x + 0.8f);

                    // 계단 정상 도착 시 탑승 해제 (상단 착지)
                    if (feetPos.y >= activeStair.TopY - 0.05f && horizontalInput * ascendDir > 0.1f)
                    {
                        activeStair = null;
                    }
                    // 계단 가로 영역을 완전히 벗어난 경우 (유예 타이머 만료 후)
                    else if (!inStairHorizontal && stairEngageGraceTimer <= 0f)
                    {
                        activeStair = null;
                    }
                    // 바닥으로 완전히 내려와 W키도 없고 유예 타이머도 만료된 경우
                    else if (feetPos.y <= activeStair.BottomY + 0.04f && verticalInput <= 0.35f && stairEngageGraceTimer <= 0f)
                    {
                        activeStair = null;
                    }
                }

                // 현재 탑승 중인 계단만 충돌을 켜고, 나머지 계단은 모두 충돌 무시(통과)
                for (int i = 0; i < sceneStairs.Length; i++)
                {
                    StairPlatform stair = sceneStairs[i];
                    if (stair == null || stair.StairCollider == null) continue;
                    bool shouldCollide = (activeStair != null && stair == activeStair);
                    Physics2D.IgnoreCollision(bodyCollider, stair.StairCollider, !shouldCollide);
                }

                anyStairClimbing = (activeStair != null);
            }

            // 계단을 등판하는 중에는 머리 위의 2층 관통 발판 하부 모서리에 걸리지 않도록 상향 관통 보장
            if (dropThroughTimer <= 0f)
            {
                Vector2 scanCenter = (Vector2)transform.position + new Vector2(0f, 0.5f);
                Vector2 scanSize = new Vector2(bodyCollider.size.x + 3.0f, bodyCollider.size.y + 2.5f);
                int platHitCount = Physics2D.OverlapBox(scanCenter, scanSize, 0f, ContactFilter2D.noFilter, OverlapResults);
                for (int p = 0; p < platHitCount; p++)
                {
                    Collider2D plat = OverlapResults[p];
                    if (plat == null || plat == bodyCollider || plat.isTrigger) continue;
                    if (((1 << plat.gameObject.layer) & groundLayer.value) == 0) continue;

                    if (plat.usedByEffector && plat.GetComponent<StairPlatform>() == null)
                    {
                        bool belowPlatformTop = feetPos.y < plat.bounds.max.y - 0.05f;
                        bool shouldIgnore = anyStairClimbing && belowPlatformTop;
                        Physics2D.IgnoreCollision(bodyCollider, plat, shouldIgnore);
                    }
                }
            }
        }

        private void TryTriggerDropThrough()
        {
            if (bodyCollider == null) return;

            Vector2 scanCenter = (Vector2)transform.position + new Vector2(0f, 0.02f);
            Vector2 directScanSize = new Vector2(bodyCollider.size.x + 0.06f, 0.4f);
            int count = Physics2D.OverlapBox(scanCenter, directScanSize, 0f, ContactFilter2D.noFilter, OverlapResults);

            bool foundDropTarget = false;
            for (int i = 0; i < count; i++)
            {
                Collider2D col = OverlapResults[i];
                if (col == null || col == bodyCollider || col.isTrigger || col.transform.IsChildOf(transform)) continue;
                if (((1 << col.gameObject.layer) & groundLayer.value) == 0) continue;

                StairPlatform stair = col.GetComponent<StairPlatform>();
                if (stair != null)
                {
                    // 계단 상단에서 계단을 걸어 내려가려는 의도(CanDescendStair)일 때는 계단 관통 낙하 방지
                    if (CanDescendStair(horizontalInput)) continue;

                    if (!Physics2D.GetIgnoreCollision(bodyCollider, col)) foundDropTarget = true;
                }
                else if (col.usedByEffector)
                {
                    IgnorePlatformTemporarily(col);
                    foundDropTarget = true;
                }
            }

            if (!foundDropTarget) return;

            // 인접 발판도 함께 무시
            Vector2 adjacentScanSize = new Vector2(bodyCollider.size.x + 2.5f, 0.4f);
            int adjCount = Physics2D.OverlapBox(scanCenter, adjacentScanSize, 0f, ContactFilter2D.noFilter, OverlapResults);
            for (int i = 0; i < adjCount; i++)
            {
                Collider2D adjCol = OverlapResults[i];
                if (adjCol != null && adjCol != bodyCollider && !adjCol.isTrigger &&
                    ((1 << adjCol.gameObject.layer) & groundLayer.value) != 0 &&
                    adjCol.usedByEffector && adjCol.GetComponent<StairPlatform>() == null)
                {
                    IgnorePlatformTemporarily(adjCol);
                }
            }

            activeStair = null;
            dropThroughTimer = dropThroughDuration;
            UpdateStairsAndPlatforms();

            isGrounded = false;
            isJumping = false;
            coyoteTimeCounter = 0f;
            rb.gravityScale = defaultGravityScale;
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, Mathf.Min(rb.linearVelocity.y, -4f));
        }

        private void IgnorePlatformTemporarily(Collider2D platformCol)
        {
            if (platformCol == null || bodyCollider == null) return;
            Physics2D.IgnoreCollision(bodyCollider, platformCol, true);
            if (!droppedPlatforms.Contains(platformCol)) droppedPlatforms.Add(platformCol);
        }

        private void RestoreDroppedPlatforms()
        {
            if (bodyCollider != null)
            {
                for (int i = 0; i < droppedPlatforms.Count; i++)
                {
                    if (droppedPlatforms[i] != null) Physics2D.IgnoreCollision(bodyCollider, droppedPlatforms[i], false);
                }
            }
            droppedPlatforms.Clear();
        }

        private bool IsOneWayAboveFeet(Collider2D col)
        {
            if (col == null || !col.usedByEffector) return false;
            if (StairPlatform.IsStairCollider(col)) return false;
            return col.bounds.max.y > transform.position.y + 0.05f;
        }
        #endregion

        #region Ground & Slope Detection
        private void CheckGrounded()
        {
            Vector2 checkPosition = groundCheckPoint != null ? (Vector2)groundCheckPoint.position : (Vector2)transform.position;
            ContactFilter2D filter = new ContactFilter2D();
            filter.SetLayerMask(groundLayer);
            filter.useTriggers = false;

            int hitCount = Physics2D.OverlapBox(checkPosition, groundCheckSize, 0f, filter, OverlapResults);
            bool foundGround = false;

            for (int i = 0; i < hitCount; i++)
            {
                Collider2D hit = OverlapResults[i];
                if (hit == null || hit.gameObject == gameObject || hit.transform.IsChildOf(transform)) continue;
                if (bodyCollider != null && Physics2D.GetIgnoreCollision(bodyCollider, hit)) continue;
                if (IsOneWayAboveFeet(hit)) continue;

                // 점프하여 아래에서 위로 One-Way 발판을 뚫고 통과할 때만 일시 유예
                bool isStair = StairPlatform.IsStairCollider(hit);
                if (hit.usedByEffector && !isStair && isJumping && rb.linearVelocity.y > 0.25f) continue;

                foundGround = true;
                break;
            }

            isGrounded = foundGround;
            if (isGrounded && rb.linearVelocity.y <= 0.05f) isJumping = false;
        }

        private Vector2 GetGroundNormal()
        {
            float castWidth = bodyCollider != null ? Mathf.Max(0.2f, bodyCollider.size.x - 0.04f) : 0.56f;
            Vector2 origin = (Vector2)transform.position + Vector2.up * 0.25f;
            int hitCount = Physics2D.BoxCastNonAlloc(origin, new Vector2(castWidth, 0.08f), 0f, Vector2.down, s_GroundNormalBuffer, 0.42f, groundLayer);

            float bestDistance = float.MaxValue;
            Vector2 bestNormal = Vector2.up;

            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = s_GroundNormalBuffer[i].collider;
                if (col == null || col == bodyCollider || col.isTrigger || col.transform.IsChildOf(transform)) continue;
                if (bodyCollider != null && Physics2D.GetIgnoreCollision(bodyCollider, col)) continue;
                if (IsOneWayAboveFeet(col)) continue;
                if (s_GroundNormalBuffer[i].normal.y <= 0.7f) continue;

                // 활성 계단 탑승 중에는 해당 계단 경사면 법선을 최우선 적용하여 등판 속도 보장
                if (activeStair != null && col == activeStair.StairCollider)
                {
                    bestNormal = s_GroundNormalBuffer[i].normal;
                    break;
                }

                if (s_GroundNormalBuffer[i].distance < bestDistance - 0.01f ||
                    (Mathf.Abs(s_GroundNormalBuffer[i].distance - bestDistance) <= 0.01f && s_GroundNormalBuffer[i].normal.y > bestNormal.y))
                {
                    bestDistance = s_GroundNormalBuffer[i].distance;
                    bestNormal = s_GroundNormalBuffer[i].normal;
                }
            }

            return bestNormal;
        }

        private void TrySnapToGround()
        {
            if (bodyCollider == null || rb == null) return;

            float castWidth = Mathf.Max(0.2f, bodyCollider.size.x - 0.04f);
            Vector2 castSize = new Vector2(castWidth, 0.08f);
            Vector2 origin = rb.position + new Vector2(0f, 0.1f);
            int hitCount = Physics2D.BoxCastNonAlloc(origin, castSize, 0f, Vector2.down, s_SnapBuffer, 0.26f, groundLayer);

            float bestDistance = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = s_SnapBuffer[i].collider;
                if (col == null || col == bodyCollider || col.isTrigger || col.transform.IsChildOf(transform)) continue;
                if (Physics2D.GetIgnoreCollision(bodyCollider, col)) continue;
                if (IsOneWayAboveFeet(col)) continue;
                if (s_SnapBuffer[i].normal.y <= 0.7f) continue;

                if (s_SnapBuffer[i].distance < bestDistance)
                {
                    bestDistance = s_SnapBuffer[i].distance;
                    found = true;
                }
            }

            if (found)
            {
                float snapDeltaY = bestDistance - 0.06f;
                if (snapDeltaY > 0.001f && snapDeltaY <= 0.2f)
                {
                    rb.position = new Vector2(rb.position.x, rb.position.y - snapDeltaY);
                    isGrounded = true;
                }
            }
        }
        #endregion

        #region Helpers & Physics Setup
        private void EnsureComponents()
        {
            if (rb == null) rb = GetComponent<Rigidbody2D>();
            if (bodyCollider == null) bodyCollider = GetComponent<BoxCollider2D>();
            if (knockbackReceiver == null) knockbackReceiver = GetComponent<KnockbackReceiver>();
            if (dashSkill == null) dashSkill = GetComponent<PlayerSkill_DashSlash>();
            if (animator == null) animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>();
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>() ?? GetComponentInChildren<SpriteRenderer>();
            if (groundCheckPoint == null)
            {
                Transform gc = transform.Find("GroundCheck");
                if (gc != null) groundCheckPoint = gc;
            }
        }

        private void CacheSceneStairs()
        {
            if (sceneStairs == null || sceneStairs.Length == 0)
            {
                sceneStairs = StairPlatform.GetCachedStairs();
            }
        }

        private void InitGroundLayer()
        {
            int gLayer = LayerMask.NameToLayer("Ground");
            if (gLayer != -1) groundLayer = 1 << gLayer;
            else if (groundLayer.value == 0) groundLayer = 1 << LayerMask.NameToLayer("Default");
        }

        private void ConfigureCollisionExclusions()
        {
            BoxCollider2D col = bodyCollider != null ? bodyCollider : GetComponent<BoxCollider2D>();
            if (col == null) return;

            int pLayer = LayerMask.NameToLayer("Player");
            int eLayer = LayerMask.NameToLayer("Enemy");
            int mask = 0;
            if (pLayer != -1) mask |= (1 << pLayer);
            if (eLayer != -1) mask |= (1 << eLayer);
            col.excludeLayers = mask;

            if (pLayer != -1 && eLayer != -1)
            {
                Physics2D.IgnoreLayerCollision(pLayer, eLayer, true);
                Physics2D.IgnoreLayerCollision(eLayer, eLayer, true);
                Physics2D.IgnoreLayerCollision(pLayer, pLayer, true);
            }
        }

        private void SyncGroundCheckWidth()
        {
            BoxCollider2D col = bodyCollider != null ? bodyCollider : GetComponent<BoxCollider2D>();
            if (col != null)
            {
                float totalWidth = col.size.x + 2f * col.edgeRadius;
                float targetWidth = Mathf.Max(0.2f, totalWidth - 0.04f);
                groundCheckSize = new Vector2(targetWidth, Mathf.Max(0.12f, groundCheckSize.y));
            }
        }

        private void OnDrawGizmos()
        {
            Transform point = groundCheckPoint != null ? groundCheckPoint : transform;
            Gizmos.color = isGrounded ? Color.green : Color.red;
            Gizmos.DrawWireCube(point.position, groundCheckSize);
        }
        #endregion
    }
}
