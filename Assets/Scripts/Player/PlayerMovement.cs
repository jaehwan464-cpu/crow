using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;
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
        [SerializeField] private float jumpForce = 16.2f;
        [SerializeField] private float jumpCutMultiplier = 1f;
        [SerializeField] private float coyoteTime = 0.15f;
        [SerializeField] private float jumpBufferTime = 0.15f;
        [SerializeField] private float dropThroughDuration = 0.3f;

        [Header("Ground Check Settings")]
        [SerializeField] private Transform groundCheckPoint;
        [SerializeField] private Vector2 groundCheckSize = new Vector2(0.56f, 0.12f);
        [SerializeField] private LayerMask groundLayer;

        [Header("Wall Slide & Wall Jump Settings")]
        [SerializeField] private float wallCheckDistance = 0.24f;
        [SerializeField] private float wallSlideMaxFallSpeed = 2.2f;
        [SerializeField] private Vector2 wallJumpVelocity = new Vector2(10.2f, 15.6f);
        [SerializeField] private float wallJumpControlLockDuration = 0.11f;
        [SerializeField] private float wallCoyoteTime = 0.18f;
        [SerializeField] private float wallSlideMinHangDuration = 0.09f;
        [SerializeField] private float wallAwayDetachDelay = 0.13f;

        [Header("Wall Jump Ghost Settings")]
        [SerializeField] private float wallJumpGhostDuration = 0.24f;
        [SerializeField] private float wallJumpGhostInterval = 0.045f;
        [SerializeField] private float wallJumpGhostLifetime = 0.2f;
        [SerializeField] private float wallJumpGhostAlpha = 0.45f;
        [SerializeField] private Color wallJumpGhostTintColor = new Color(0.65f, 0.95f, 1f, 0.45f);

        [Header("Stun & Wall Splat Settings")]
        [SerializeField] private float wallSplatStunBonus = 0.5f;

        [Header("Crouch Settings")]
        [SerializeField] private float crouchColliderHeight = 0.88f;
        [SerializeField] private float crouchHurtboxHeight = 0.92f;
        #endregion

        #region Internal Components & Cache
        private Rigidbody2D rb;
        private BoxCollider2D bodyCollider;
        private BoxCollider2D hurtboxCollider;
        private KnockbackReceiver knockbackReceiver;
        private PlayerSkill_DashSlash dashSkill;
        private PlayerAttack playerAttack;
        private PlayerDodge playerDodge;
        private PlayerVisualFeedback visualFeedback;
        private Animator animator;
        private SpriteRenderer spriteRenderer;
        private CROW_Controls controls;
        private StairPlatform[] sceneStairs;
        private bool colliderMetricsCached;
        private Vector2 standingBodySize;
        private Vector2 standingBodyOffset;
        private Vector2 standingHurtboxSize;
        private Vector2 standingHurtboxOffset;

        private readonly List<Collider2D> droppedPlatforms = new List<Collider2D>(8);
        private static readonly Collider2D[] OverlapResults = new Collider2D[16];
        private static readonly RaycastHit2D[] s_GroundNormalBuffer = new RaycastHit2D[16];
        private static readonly RaycastHit2D[] s_SnapBuffer = new RaycastHit2D[16];
        private static readonly RaycastHit2D[] s_WallHitBuffer = new RaycastHit2D[16];

        private Vector3 spawnPosition;
        private float defaultGravityScale = 3.5f;
        private float horizontalInput;
        private float verticalInput;
        private float facingDirection = 1f;

        private float coyoteTimeCounter;
        private float jumpBufferCounter;
        private float dropThroughTimer;
        private bool pendingDropThrough;
        private float pendingDropThroughTimer;
        private const float DropThroughGraceWindow = 0.055f;
        private float stairEngageGraceTimer;
        private int wallContactDir;
        private int lastWallDir;
        private bool isWallSliding;
        private bool isWallJumpingAirborne;
        private float wallCoyoteTimer;
        private float wallJumpLockTimer;
        private float wallReleaseLockTimer;
        private float wallClingSettleTimer;
        private float wallAwayHoldTimer;
        private float wallJumpGhostRemaining;
        private float wallJumpGhostTimer;

        private StairPlatform activeStair;
        private bool stairClimbEngaged => activeStair != null;
        private bool isGrounded;
        private bool isJumping;
        private bool isCrouching;

        private bool canMove = true;
        private bool canJump = true;
        private bool scriptedWalkActive;
        private float scriptedWalkInputX;
        private bool isDead;
        private bool isStunned;
        private float stunTimer;
        private float stunMaxDuration;
        private bool allowWallSplatStunBonus;
        private Coroutine activeStunRoutine;
        private OverheadBarVisual stunBar;
        #endregion

        #region Public API
        public bool IsGrounded => isGrounded;
        public bool IsCrouching => isCrouching;
        public bool IsWallSliding => isWallSliding;
        public bool IsClimbingStairs => activeStair != null;
        public StairPlatform ActiveStair => activeStair;
        public bool IsDashing { get; set; }
        public bool IsStaggered { get; set; }
        public bool IsInputBlocked { get; set; }
        public bool CanMove => canMove;

        /// <summary>
        /// 컷신/튜토리얼 연출용 스크립트 수평 이동 제어(플레이어 키 입력 대신 지정된 속도로 보행).
        /// </summary>
        public void SetScriptedHorizontalWalk(bool active, float inputX = 0f)
        {
            scriptedWalkActive = active;
            scriptedWalkInputX = active ? Mathf.Clamp(inputX, -1f, 1f) : 0f;
            if (active && Mathf.Abs(scriptedWalkInputX) > 0.01f)
            {
                facingDirection = scriptedWalkInputX >= 0f ? 1f : -1f;
            }
            if (!active)
            {
                horizontalInput = 0f;
            }
            UpdateAnimationSync();
        }
        public bool CanJump => canJump;
        public bool IsStunned => isStunned;
        public float RemainingStunTime => stunTimer;
        public float FacingDirection
        {
            get => facingDirection;
            set
            {
                if (!isDead)
                {
                    facingDirection = value >= 0f ? 1f : -1f;
                }
            }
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
                stunMaxDuration = Mathf.Max(stunMaxDuration, stunTimer);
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
                if (!CROW.Environment.StageSectorManager.IsPositionUnlocked(new Vector2(stair.transform.position.x, stair.TopY + 0.15f))) continue;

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

        public void CancelPendingDropThrough()
        {
            pendingDropThrough = false;
            pendingDropThroughTimer = 0f;
        }

        public void ClearCrouchForDodge() => SetCrouchState(false);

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
                if (!CROW.Environment.StageSectorManager.IsPositionUnlocked(new Vector2(stair.transform.position.x, stair.TopY + 0.15f))) continue;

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

        public void SetSpawnPosition(Vector3 newSpawnPos)
        {
            spawnPosition = newSpawnPos;
        }

        public void ResetToSpawn()
        {
            EnsureComponents();
            RestoreDroppedPlatforms();
            ClearStun();

            dropThroughTimer = 0f;
            pendingDropThrough = false;
            pendingDropThroughTimer = 0f;
            activeStair = null;
            stairEngageGraceTimer = 0f;
            coyoteTimeCounter = 0f;
            jumpBufferCounter = 0f;
            wallContactDir = 0;
            lastWallDir = 0;
            isWallSliding = false;
            isWallJumpingAirborne = false;
            wallCoyoteTimer = 0f;
            wallJumpLockTimer = 0f;
            wallReleaseLockTimer = 0f;
            wallClingSettleTimer = 0f;
            wallAwayHoldTimer = 0f;
            wallJumpGhostRemaining = 0f;
            wallJumpGhostTimer = 0f;
            isJumping = false;
            SetCrouchState(false);
            IsDashing = false;
            IsStaggered = false;
            IsInputBlocked = false;
            isDead = false;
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
            SetCrouchState(false);
            RestoreDroppedPlatforms();
            if (rb != null && !IsDashing)
            {
                rb.gravityScale = defaultGravityScale;
            }
        }

        private void OnDestroy()
        {
            controls?.Dispose();
            stunBar?.Destroy();
        }

        private void Update()
        {
            if (scriptedWalkActive)
            {
                horizontalInput = scriptedWalkInputX;
                verticalInput = 0f;
                coyoteTimeCounter = 0f;
                jumpBufferCounter = 0f;
                SetCrouchState(false);
                UpdateAnimationSync();
                return;
            }

            if (IsInputBlocked || !canMove)
            {
                horizontalInput = 0f;
                verticalInput = 0f;
                coyoteTimeCounter = 0f;
                jumpBufferCounter = 0f;
                SetCrouchState(false);
                UpdateAnimationSync();
                return;
            }

            ReadInput();
            UpdateTimers();
            UpdateWallJumpGhostTrail();

            // 단독 S키 입력 시 발판/계단 위면 하향 관통, 일반 지면이면 웅크리기(Crouch)
            // 방향키(A/D)와 함께 S를 누른 경우에는 회피(Dodge)에 우선권을 부여한다.
            // (동시 입력 시 S가 1~2프레임 먼저 들어와도 회피로 인식할 수 있도록 발판 하향 관통에 0.055초 동시 입력 유예를 둠)
            bool rawHorizontalHeld = Keyboard.current != null && (Keyboard.current.aKey.isPressed || Keyboard.current.dKey.isPressed);
            bool isHoldingHorizontal = rawHorizontalHeld || Mathf.Abs(horizontalInput) > 0.1f;
            bool isDodgingNow = playerDodge != null && playerDodge.IsDodging;
            bool droppedThisFrame = false;

            if (isHoldingHorizontal || isDodgingNow || IsDashing || IsStaggered || dropThroughTimer > 0f)
            {
                CancelPendingDropThrough();
            }
            else
            {
                bool sJustPressed = Keyboard.current != null && Keyboard.current.sKey.wasPressedThisFrame;
                bool sJustReleased = Keyboard.current != null && Keyboard.current.sKey.wasReleasedThisFrame;

                if (sJustPressed && verticalInput < -0.5f)
                {
                    if (IsStandingOnOneWayPlatform() || activeStair != null)
                    {
                        pendingDropThrough = true;
                        pendingDropThroughTimer = DropThroughGraceWindow;
                    }
                }
                else if (verticalInput < -0.5f && !pendingDropThrough)
                {
                    // S키를 길게 누르고 있는 중 발판/계단에 도달한 경우 유예 없이 즉시 하향 관통
                    droppedThisFrame = TryTriggerDropThrough();
                }

                if (pendingDropThrough)
                {
                    pendingDropThroughTimer -= Time.unscaledDeltaTime;
                    if (sJustReleased || pendingDropThroughTimer <= 0f)
                    {
                        CancelPendingDropThrough();
                        droppedThisFrame = TryTriggerDropThrough();
                    }
                }
            }

            UpdateCrouchState(droppedThisFrame);
            UpdateAnimationSync();
        }

        private void UpdateAnimationSync()
        {
            if (animator != null)
            {
                float speed = rb != null ? Mathf.Abs(rb.linearVelocity.x) : Mathf.Abs(horizontalInput * moveSpeed);
                if (!canMove || isStunned || isCrouching) speed = 0f;
                animator.SetFloat("Speed", speed);
                animator.SetBool("IsGrounded", isGrounded);
                animator.SetBool("MoveInput", !isCrouching && Mathf.Abs(horizontalInput) > 0.1f);
                animator.SetBool("IsWalking", false);
                animator.SetBool("IsWallSliding", isWallSliding);
                animator.SetBool("IsCrouching", isCrouching);
            }

            if (spriteRenderer != null)
            {
                if (isDead)
                {
                    spriteRenderer.flipX = facingDirection < 0f;
                    return;
                }

                bool isLockedFacingState = animator != null && (
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_Slide") ||
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_WallSlide") ||
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_WallJump") ||
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_Death") ||
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_DashSlash") ||
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_Slash_1") ||
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_Slash_2") ||
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_Slash_3") ||
                    animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_Slash_4") ||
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
                animator.ResetTrigger("Dodge");
                animator.ResetTrigger("CancelDodge");
                animator.SetBool("IsDodging", false);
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
            isDead = true;
            horizontalInput = 0f;
            verticalInput = 0f;
            isWallSliding = false;
            isCrouching = false;
            IsDashing = false;
            IsStaggered = false;

            if (Mathf.Abs(knockbackDirX) > 0.01f)
            {
                // CROW_Death falls backward (-X when flipX=false, +X when flipX=true), so face opposite knockback travel
                facingDirection = knockbackDirX > 0f ? -1f : 1f;
            }
            if (spriteRenderer != null)
            {
                spriteRenderer.flipX = facingDirection < 0f;
            }
            if (animator != null)
            {
                animator.ResetTrigger("Attack");
                animator.ResetTrigger("CancelAttack");
                animator.ResetTrigger("Dodge");
                animator.ResetTrigger("CancelDodge");
                animator.ResetTrigger("WallJump");
                animator.SetBool("IsDodging", false);
                animator.SetBool("IsWallSliding", false);
                animator.SetBool("IsCrouching", false);
                animator.SetBool("IsDead", true);
                animator.ResetTrigger("Die");
                animator.SetTrigger("Die");
                if (animator.isActiveAndEnabled)
                {
                    animator.Update(0f);
                }
            }
        }

        public void ResetDeathAnimation()
        {
            EnsureComponents();
            isDead = false;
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
            if (IsDashing)
            {
                isWallSliding = false;
                return;
            }

            bool wasGrounded = isGrounded;
            UpdateStairsAndPlatforms();
            CheckGrounded();

            // 지상에서 완만한 경사/계단을 내려갈 때 튀지 않도록 스냅
            if (wasGrounded && !isGrounded && !isJumping && dropThroughTimer <= 0f)
            {
                TrySnapToGround();
            }

            if (isDead)
            {
                isWallSliding = false;
                if (rb != null) rb.gravityScale = defaultGravityScale;
                return;
            }

            if (IsStaggered || (knockbackReceiver != null && knockbackReceiver.IsKnockedBack))
            {
                isWallSliding = false;
                rb.gravityScale = defaultGravityScale;
                if (!isStunned && canJump && jumpBufferCounter > 0f && (isGrounded || coyoteTimeCounter > 0f))
                {
                    if (knockbackReceiver != null) knockbackReceiver.ClearKnockback();
                    IsStaggered = false;
                    HandleJump();
                }
                return;
            }

            UpdateWallSlide();
            HandleMovement();
            HandleJump();

            if (isWallSliding && wallClingSettleTimer > 0f)
            {
                wallClingSettleTimer = Mathf.Max(0f, wallClingSettleTimer - Time.fixedDeltaTime);
            }
        }
        #endregion

        #region Input & Timers
        private void ReadInput()
        {
            Vector2 raw = controls.Newactionmap.Newaction.ReadValue<Vector2>();
            horizontalInput = Mathf.Abs(raw.x) > 0.1f ? Mathf.Sign(raw.x) : 0f;
            verticalInput = Mathf.Abs(raw.y) > 0.1f ? Mathf.Sign(raw.y) : 0f;

            // W키를 누른 상태에서 Space를 누르거나(또는 반대) 복합 바인딩 상태 머신에 의해 Jump.started가 누락되지 않도록 직접 보강
            if (!IsInputBlocked && canJump && !isStunned && !isDead && Keyboard.current != null)
            {
                if (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.wKey.wasPressedThisFrame)
                {
                    jumpBufferCounter = jumpBufferTime;
                }
            }

            if (wallJumpLockTimer <= 0f && !isWallSliding && Mathf.Abs(horizontalInput) > 0.01f)
            {
                facingDirection = Mathf.Sign(horizontalInput);
            }
        }

        private void UpdateTimers()
        {
            if (stairEngageGraceTimer > 0f) stairEngageGraceTimer -= Time.deltaTime;
            if (wallJumpLockTimer > 0f) wallJumpLockTimer = Mathf.Max(0f, wallJumpLockTimer - Time.deltaTime);
            if (wallReleaseLockTimer > 0f) wallReleaseLockTimer = Mathf.Max(0f, wallReleaseLockTimer - Time.deltaTime);
            if (wallCoyoteTimer > 0f) wallCoyoteTimer = Mathf.Max(0f, wallCoyoteTimer - Time.deltaTime);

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

            if (isGrounded)
            {
                coyoteTimeCounter = coyoteTime;
                wallCoyoteTimer = 0f;
                wallJumpLockTimer = 0f;
                wallClingSettleTimer = 0f;
                wallAwayHoldTimer = 0f;
                isWallJumpingAirborne = false;
            }
            else
            {
                coyoteTimeCounter -= Time.deltaTime;
            }

            if (jumpBufferCounter > 0f) jumpBufferCounter -= Time.deltaTime;
        }

        private void OnJumpStarted(InputAction.CallbackContext context)
        {
            if (IsInputBlocked || !canJump || isStunned || isDead) return;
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

                // 정지 또는 웅크리기 시 (Zero-Slide: 미끄러짐 완전 차단)
                if (isCrouching || Mathf.Abs(effectiveHorizontal) < 0.01f)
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

            rb.gravityScale = defaultGravityScale;

            if (isWallSliding)
            {
                rb.gravityScale = defaultGravityScale;
                float clampedY = Mathf.Max(rb.linearVelocity.y, -wallSlideMaxFallSpeed);
                rb.linearVelocity = new Vector2(0f, clampedY);
                return;
            }

            if (wallJumpLockTimer > 0f)
            {
                // 벽 점프 초기 반동 구간에는 수평 추진력을 보존
                return;
            }

            // 공중 이동 (벽 점프 직후에는 관성을 유지해 반대편 벽까지 자연스럽게 도달하고, 방향키 입력 시에만 부드럽게 조향)
            float targetAirVx = effectiveHorizontal * currentMoveSpeed;
            if (isWallJumpingAirborne)
            {
                float accel = Mathf.Abs(effectiveHorizontal) > 0.01f ? 68f : 10f;
                float smoothVx = Mathf.MoveTowards(rb.linearVelocity.x, targetAirVx, accel * Time.fixedDeltaTime);
                rb.linearVelocity = new Vector2(smoothVx, rb.linearVelocity.y);
            }
            else
            {
                rb.linearVelocity = new Vector2(targetAirVx, rb.linearVelocity.y);
            }
        }

        private void HandleJump()
        {
            if (!canJump || isStunned) return;

            // 공중에서 벽에 붙어있거나 막 떨어진 직후(wallCoyote) 점프 입력 시 코요테 타임보다 벽 점프 우선
            if (jumpBufferCounter > 0f && !isGrounded && (isWallSliding || wallCoyoteTimer > 0f) && lastWallDir != 0)
            {
                // 공중 선입력으로 벽에 닿자마자 발사되는 경우에만 최소 1~2프레임 대기 자세를 보여준 뒤 도약
                if (isWallSliding && wallClingSettleTimer > 0f)
                {
                    jumpBufferCounter = Mathf.Max(jumpBufferCounter, wallClingSettleTimer + 0.04f);
                    return;
                }

                int kickWallDir = isWallSliding ? wallContactDir : lastWallDir;
                if (kickWallDir != 0)
                {
                    ExecuteWallJump(kickWallDir);
                    return;
                }
            }

            if (jumpBufferCounter > 0f && coyoteTimeCounter > 0f)
            {
                if (isCrouching && !CanStandUp())
                {
                    return;
                }

                SetCrouchState(false);
                if (activeStair != null)
                {
                    activeStair = null;
                    stairEngageGraceTimer = 0f;
                    UpdateStairsAndPlatforms();
                }
                rb.gravityScale = defaultGravityScale;
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, jumpForce);
                jumpBufferCounter = 0f;
                coyoteTimeCounter = 0f;
                isJumping = true;
                return;
            }
        }

        private void ExecuteWallJump(int kickWallDir)
        {
            float jumpDir = -kickWallDir;
            isWallSliding = false;
            isWallJumpingAirborne = true;
            wallCoyoteTimer = 0f;
            coyoteTimeCounter = 0f;
            jumpBufferCounter = 0f;
            isJumping = true;
            facingDirection = jumpDir;
            wallJumpLockTimer = wallJumpControlLockDuration;
            wallClingSettleTimer = 0f;
            wallAwayHoldTimer = 0f;

            rb.gravityScale = defaultGravityScale;
            rb.linearVelocity = new Vector2(jumpDir * wallJumpVelocity.x, wallJumpVelocity.y);

            EnsureComponents();
            if (spriteRenderer != null)
            {
                spriteRenderer.flipX = facingDirection < 0f;
            }
            if (animator != null)
            {
                animator.SetBool("IsWallSliding", false);
                animator.SetBool("IsGrounded", false);
                animator.ResetTrigger("WallJump");
                animator.SetTrigger("WallJump");
                if (animator.isActiveAndEnabled)
                {
                    animator.Update(0f);
                }
            }

            // 회피(PlayerDodge)와 동일한 시안/액센트 잔상 트레일 시작
            wallJumpGhostRemaining = wallJumpGhostDuration;
            wallJumpGhostTimer = 0f;
            SpawnWallJumpGhost();
        }

        public void DetachFromWall(float relockDelay = 0.25f, bool preserveCoyote = false)
        {
            isWallSliding = false;
            isWallJumpingAirborne = false;
            wallClingSettleTimer = 0f;
            wallAwayHoldTimer = 0f;
            if (!preserveCoyote)
            {
                wallCoyoteTimer = 0f;
            }
            wallReleaseLockTimer = Mathf.Max(wallReleaseLockTimer, relockDelay);
            if (animator != null)
            {
                animator.SetBool("IsWallSliding", false);
            }
        }

        private void SyncWallSlidePoseImmediate()
        {
            EnsureComponents();
            if (spriteRenderer != null)
            {
                spriteRenderer.flipX = facingDirection < 0f;
            }
            if (animator != null)
            {
                animator.ResetTrigger("WallJump");
                animator.SetBool("IsGrounded", false);
                animator.SetBool("IsWallSliding", true);
                if (animator.isActiveAndEnabled)
                {
                    animator.Update(0f);
                    if (!animator.GetCurrentAnimatorStateInfo(0).IsName("CROW_WallSlide"))
                    {
                        animator.Play("CROW_WallSlide", 0, 0f);
                        animator.Update(0f);
                    }
                }
            }
        }

        private void UpdateWallSlide()
        {
            bool wasWallSliding = isWallSliding;
            wallContactDir = DetectWallContact();

            bool hitOppositeWallAfterJump = isWallJumpingAirborne && wallContactDir != 0 && wallContactDir != lastWallDir;
            if (hitOppositeWallAfterJump)
            {
                // 벽 점프로 반대편 벽에 도달하면 좁은 간격·상승 중이라도 즉시 락을 풀고 새 벽에 매달림
                wallJumpLockTimer = 0f;
                wallReleaseLockTimer = 0f;
            }

            if (isGrounded || IsDashing || stairClimbEngaged || isStunned || wallJumpLockTimer > 0f || wallReleaseLockTimer > 0f || wallContactDir == 0)
            {
                isWallSliding = false;
                wallClingSettleTimer = 0f;
                wallAwayHoldTimer = 0f;
                return;
            }

            bool pressingTowardWall = horizontalInput * wallContactDir > 0.1f;
            bool pressingAwayFromWall = horizontalInput * wallContactDir < -0.1f;
            bool pressingVerticalDetach = verticalInput < -0.5f;

            if (pressingVerticalDetach)
            {
                DetachFromWall(0.22f, preserveCoyote: false);
                return;
            }

            // 이미 벽을 등지고 실제로 멀어지며 이탈 중인 경우에만 재부착 방지 (선입력 방향 전환 시에는 벽에 정상 부착)
            bool movingAwayFromWall = rb != null && rb.linearVelocity.x * wallContactDir < -1.0f;
            if (!wasWallSliding && pressingAwayFromWall && movingAwayFromWall && !hitOppositeWallAfterJump)
            {
                isWallSliding = false;
                wallClingSettleTimer = 0f;
                wallAwayHoldTimer = 0f;
                return;
            }

            // 벽에 매달린 상태에서 반대 방향키 탭만으로 즉시 떨어지지 않도록 짧은 유예 후 이탈 (코요테 타임 보존)
            if (wasWallSliding && pressingAwayFromWall && wallClingSettleTimer <= 0f && jumpBufferCounter <= 0f)
            {
                wallAwayHoldTimer += Time.fixedDeltaTime;
                if (wallAwayHoldTimer >= wallAwayDetachDelay)
                {
                    DetachFromWall(0.16f, preserveCoyote: true);
                    return;
                }
            }
            else
            {
                wallAwayHoldTimer = 0f;
            }

            float maxGrabVy = pressingTowardWall ? 12.0f : 5.0f;
            bool canGrabWall = (rb != null && rb.linearVelocity.y <= maxGrabVy) || hitOppositeWallAfterJump || wasWallSliding;
            if (canGrabWall)
            {
                isWallSliding = true;
                isWallJumpingAirborne = false;
                lastWallDir = wallContactDir;
                wallCoyoteTimer = wallCoyoteTime;
                coyoteTimeCounter = 0f;
                facingDirection = wallContactDir;
                isJumping = false;

                if (!wasWallSliding)
                {
                    // 스페이스 연타 시에도 벽에 붙어 있는 CROW_WallSlide 자세가 최소 몇 프레임은 분명히 보이도록 보장
                    wallClingSettleTimer = wallSlideMinHangDuration;
                    if (rb != null)
                    {
                        float carryVy = rb.linearVelocity.y > 0f
                            ? Mathf.Min(rb.linearVelocity.y * 0.55f, 5.5f)
                            : Mathf.Max(rb.linearVelocity.y, -wallSlideMaxFallSpeed);
                        rb.linearVelocity = new Vector2(0f, carryVy);
                    }
                    SyncWallSlidePoseImmediate();
                }
            }
            else
            {
                isWallSliding = false;
                wallClingSettleTimer = 0f;
            }
        }

        private int DetectWallContact()
        {
            if (bodyCollider == null || groundLayer.value == 0) return 0;

            Bounds b = bodyCollider.bounds;
            Vector2 castSize = new Vector2(0.06f, Mathf.Max(0.4f, b.size.y * 0.85f));
            Vector2 origin = b.center;

            bool HasSolidWallOnSide(int dir)
            {
                int hitCount = Physics2DQuery.BoxCast(origin, castSize, 0f, Vector2.right * dir, s_WallHitBuffer, b.extents.x + wallCheckDistance, groundLayer);
                for (int i = 0; i < hitCount; i++)
                {
                    RaycastHit2D hit = s_WallHitBuffer[i];
                    Collider2D col = hit.collider;
                    if (col == null || col == bodyCollider || col.isTrigger || col.transform.IsChildOf(transform)) continue;
                    if (col.usedByEffector || StairPlatform.IsStairCollider(col)) continue;
                    if (Physics2D.GetIgnoreCollision(bodyCollider, col)) continue;
                    if (Mathf.Abs(hit.normal.x) < 0.8f) continue;
                    return true;
                }
                return false;
            }

            if (horizontalInput > 0.1f && HasSolidWallOnSide(1)) return 1;
            if (horizontalInput < -0.1f && HasSolidWallOnSide(-1)) return -1;
            if (HasSolidWallOnSide(1)) return 1;
            if (HasSolidWallOnSide(-1)) return -1;
            return 0;
        }

        private void UpdateWallJumpGhostTrail()
        {
            if (wallJumpGhostRemaining <= 0f) return;

            if (isGrounded || IsDashing || isStunned || isWallSliding)
            {
                wallJumpGhostRemaining = 0f;
                return;
            }

            float dt = Time.deltaTime;
            wallJumpGhostRemaining -= dt;
            wallJumpGhostTimer += dt;

            if (wallJumpGhostTimer >= wallJumpGhostInterval)
            {
                wallJumpGhostTimer -= wallJumpGhostInterval;
                SpawnWallJumpGhost();
            }
        }

        private void SpawnWallJumpGhost()
        {
            EnsureComponents();
            if (spriteRenderer == null || spriteRenderer.sprite == null) return;

            Color accentColor = visualFeedback != null ? visualFeedback.ActiveAccentColor : wallJumpGhostTintColor;
            Color silhouetteTint = Color.Lerp(accentColor, Color.white, 0.22f);
            DodgeGhostFadeVfx.SpawnSprite(
                spriteRenderer,
                accentColor,
                silhouetteTint,
                wallJumpGhostAlpha,
                wallJumpGhostLifetime
            );
        }

        private IEnumerator StunRoutine(float duration, bool enableWallSplatBonus)
        {
            isStunned = true;
            canMove = false;
            canJump = false;
            isWallSliding = false;
            wallJumpGhostRemaining = 0f;
            allowWallSplatStunBonus = enableWallSplatBonus;
            stunTimer = duration;
            stunMaxDuration = Mathf.Max(0.01f, duration);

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
                stunMaxDuration = Mathf.Max(stunMaxDuration, stunTimer);
                Debug.Log($"[PlayerMovement] 방패 밀치기 Wall Splat! 스턴 {wallSplatStunBonus:F1}초 추가 -> 잔여 스턴: {stunTimer:F2}초");
            }
        }

        private void EnsureStunVisual()
        {
            if (!Application.isPlaying || stunBar != null) return;
            stunBar = new OverheadBarVisual(transform, "PlayerStun_WhiteBar", new Vector3(0f, 1.95f, -0.25f), 0.82f, 0.075f, Color.white, 54);
        }

        private void SetStunVisualActive(bool active)
        {
            if (active)
            {
                EnsureStunVisual();
                if (stunBar != null)
                {
                    stunBar.SetVisible(true);
                    UpdateStunVisualAnimation();
                }
            }
            else if (stunBar != null)
            {
                stunBar.SetVisible(false);
            }
        }

        private void UpdateStunVisualAnimation()
        {
            if (stunBar == null) return;
            float ratio = stunMaxDuration > 0.001f ? Mathf.Clamp01(stunTimer / stunMaxDuration) : 0f;
            stunBar.SetNormalizedValue(ratio);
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
                        if (!CROW.Environment.StageSectorManager.IsPositionUnlocked(new Vector2(stair.transform.position.x, stair.TopY + 0.15f))) continue;

                        Bounds sBounds = stair.StairCollider.bounds;
                        float ascendDir = stair.AscendDirectionX;
                        bool inStairHorizontal = (feetPos.x >= sBounds.min.x - 0.8f && feetPos.x <= sBounds.max.x + 0.8f);

                        // 1. 하단 진입부에서 W키 입력 시 계단 탑승 활성화 (단, 점프 도약 직후 상승 중에는 제외)
                        if (!isJumping && jumpBufferCounter <= 0f && verticalInput > 0.35f && stair.IsNearBottomEntry(feetPos, horizontalInput))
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
                        bool fallingOntoStair = (!isGrounded || isJumping || feetPos.y > stair.BottomY + 0.15f) &&
                                                rb != null && rb.linearVelocity.y <= 0.1f &&
                                                inStairHorizontal &&
                                                feetPos.y >= surfaceY - 0.18f &&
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
                        bool descendingFromTop = activeStair != null &&
                            Mathf.Abs(plat.bounds.max.y - activeStair.TopY) <= 0.35f &&
                            (verticalInput < -0.35f || (horizontalInput * -activeStair.AscendDirectionX > 0.05f));
                        bool shouldIgnore = anyStairClimbing && (belowPlatformTop || descendingFromTop);
                        Physics2D.IgnoreCollision(bodyCollider, plat, shouldIgnore);
                    }
                }
            }
        }

        private void UpdateCrouchState(bool droppedThisFrame)
        {
            bool isDodging = playerDodge != null && playerDodge.IsDodging;
            bool isAttacking = playerAttack != null && playerAttack.IsAttacking;

            if (droppedThisFrame || dropThroughTimer > 0f || !isGrounded || isJumping ||
                IsDashing || IsStaggered || isStunned || isWallSliding || isDodging || isAttacking)
            {
                if (isCrouching)
                {
                    SetCrouchState(false);
                }
                return;
            }

            bool rawHorizontalHeld = Keyboard.current != null && (Keyboard.current.aKey.isPressed || Keyboard.current.dKey.isPressed);
            bool isHoldingHorizontal = rawHorizontalHeld || Mathf.Abs(horizontalInput) > 0.1f;
            bool wantsCrouch = verticalInput < -0.5f && !isHoldingHorizontal && !pendingDropThrough && !IsStandingOnOneWayPlatform() && !CanDescendStair(horizontalInput);
            if (wantsCrouch)
            {
                SetCrouchState(true);
            }
            else if (isCrouching && CanStandUp())
            {
                SetCrouchState(false);
            }
        }

        private void SetCrouchState(bool crouched)
        {
            if (isCrouching == crouched) return;
            isCrouching = crouched;

            EnsureComponents();
            if (!colliderMetricsCached) return;

            if (bodyCollider != null)
            {
                if (crouched)
                {
                    float targetH = Mathf.Clamp(crouchColliderHeight, 0.3f, standingBodySize.y);
                    float bottomY = standingBodyOffset.y - standingBodySize.y * 0.5f;
                    bodyCollider.size = new Vector2(standingBodySize.x, targetH);
                    bodyCollider.offset = new Vector2(standingBodyOffset.x, bottomY + targetH * 0.5f);
                }
                else
                {
                    bodyCollider.size = standingBodySize;
                    bodyCollider.offset = standingBodyOffset;
                }
            }

            if (hurtboxCollider != null)
            {
                if (crouched)
                {
                    float targetH = Mathf.Clamp(crouchHurtboxHeight, 0.3f, standingHurtboxSize.y);
                    float bottomY = standingHurtboxOffset.y - standingHurtboxSize.y * 0.5f;
                    hurtboxCollider.size = new Vector2(standingHurtboxSize.x, targetH);
                    hurtboxCollider.offset = new Vector2(standingHurtboxOffset.x, bottomY + targetH * 0.5f);
                }
                else
                {
                    hurtboxCollider.size = standingHurtboxSize;
                    hurtboxCollider.offset = standingHurtboxOffset;
                }
            }
        }

        private bool CanStandUp()
        {
            if (!colliderMetricsCached || bodyCollider == null) return true;
            float crouchTop = (bodyCollider.offset.y + bodyCollider.size.y * 0.5f);
            float standTop = (standingBodyOffset.y + standingBodySize.y * 0.5f);
            float clearanceH = standTop - crouchTop;
            if (clearanceH <= 0.02f) return true;

            Vector2 center = (Vector2)transform.position + new Vector2(standingBodyOffset.x, crouchTop + clearanceH * 0.5f);
            Vector2 size = new Vector2(Mathf.Max(0.2f, standingBodySize.x - 0.06f), Mathf.Max(0.04f, clearanceH - 0.04f));
            int count = Physics2D.OverlapBox(center, size, 0f, ContactFilter2D.noFilter, OverlapResults);
            for (int i = 0; i < count; i++)
            {
                Collider2D col = OverlapResults[i];
                if (col == null || col == bodyCollider || col.isTrigger || col.transform.IsChildOf(transform)) continue;
                if (((1 << col.gameObject.layer) & groundLayer.value) == 0) continue;
                if (col.usedByEffector) continue; // 일방통행 발판/계단은 위에서 머리를 막지 않음
                return false;
            }
            return true;
        }

        private bool TryTriggerDropThrough()
        {
            if (bodyCollider == null) return false;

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
                    IgnorePlatformTemporarily(col);
                    foundDropTarget = true;
                }
                else if (col.usedByEffector)
                {
                    IgnorePlatformTemporarily(col);
                    foundDropTarget = true;
                }
            }

            // 경사면 EdgeCollider2D와의 미세한 스냅 오차로 OverlapBox에 잡히지 않아도 탑승 중인 계단 위에서 단독 S 입력 시 확실히 하향 관통
            if (activeStair != null && activeStair.StairCollider != null)
            {
                IgnorePlatformTemporarily(activeStair.StairCollider);
                foundDropTarget = true;
            }

            if (!foundDropTarget) return false;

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
            SetCrouchState(false);
            coyoteTimeCounter = 0f;
            rb.gravityScale = defaultGravityScale;
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, Mathf.Min(rb.linearVelocity.y, -4f));
            return true;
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

            float feetBottomY = bodyCollider != null ? bodyCollider.bounds.min.y : transform.position.y;

            Tilemap tm = col.GetComponent<Tilemap>();
            if (tm != null)
            {
                float halfW = bodyCollider != null ? bodyCollider.size.x * 0.5f : 0.25f;
                float cellHeight = Mathf.Abs(tm.cellSize.y * tm.transform.lossyScale.y);
                float checkY = feetBottomY - 0.08f;

                for (int s = -1; s <= 1; s++)
                {
                    float sampleX = transform.position.x + s * halfW;
                    Vector3Int cell = tm.WorldToCell(new Vector3(sampleX, checkY, 0f));
                    if (tm.HasTile(cell))
                    {
                        float cellTopY = tm.CellToWorld(cell).y + cellHeight;
                        if (cellTopY <= feetBottomY + 0.06f)
                        {
                            return false;
                        }
                    }
                }
                return true;
            }

            return col.bounds.max.y > feetBottomY + 0.06f;
        }
        #endregion

        #region Ground & Slope Detection
        private void CheckGrounded()
        {
            float feetBottomY = bodyCollider != null ? bodyCollider.bounds.min.y : transform.position.y;
            Vector2 checkPosition = groundCheckPoint != null
                ? new Vector2(groundCheckPoint.position.x, Mathf.Max(groundCheckPoint.position.y, feetBottomY - 0.03f))
                : new Vector2(transform.position.x, feetBottomY - 0.03f);
            Vector2 checkSize = new Vector2(groundCheckSize.x, Mathf.Max(groundCheckSize.y, 0.14f));
            ContactFilter2D filter = new ContactFilter2D();
            filter.SetLayerMask(groundLayer);
            filter.useTriggers = false;

            int hitCount = Physics2D.OverlapBox(checkPosition, checkSize, 0f, filter, OverlapResults);
            bool foundGround = false;

            for (int i = 0; i < hitCount; i++)
            {
                Collider2D hit = OverlapResults[i];
                if (hit == null || hit.gameObject == gameObject || hit.transform.IsChildOf(transform)) continue;
                if (bodyCollider != null && Physics2D.GetIgnoreCollision(bodyCollider, hit)) continue;
                if (IsOneWayAboveFeet(hit)) continue;

                // 점프하여 아래에서 위로 One-Way 발판/계단을 뚫고 상승할 때만 일시 유예
                if (hit.usedByEffector && isJumping && rb.linearVelocity.y > 0.25f) continue;

                foundGround = true;
                break;
            }

            bool isRisingJump = isJumping && rb != null && rb.linearVelocity.y > 0.25f;
            if (!foundGround && activeStair != null && activeStair.StairCollider != null && dropThroughTimer <= 0f && !isRisingJump && rb != null)
            {
                if (bodyCollider != null && bodyCollider.IsTouching(activeStair.StairCollider))
                {
                    foundGround = true;
                }
                else if (rb.linearVelocity.y <= (isJumping ? 0.35f : 5.5f))
                {
                    Bounds sBounds = activeStair.StairCollider.bounds;
                    Vector2 feetPos = transform.position;
                    if (feetPos.x >= sBounds.min.x - 0.35f && feetPos.x <= sBounds.max.x + 0.35f)
                    {
                        float surfaceY = activeStair.GetSurfaceYAt(feetPos.x);
                        if (feetPos.y >= surfaceY - 0.18f && feetPos.y <= surfaceY + 0.35f)
                        {
                            foundGround = true;
                        }
                    }
                }
            }

            isGrounded = foundGround;
            if (isGrounded && (!isJumping || rb.linearVelocity.y <= 0.25f)) isJumping = false;
        }

        private Vector2 GetGroundNormal()
        {
            float castWidth = bodyCollider != null ? Mathf.Max(0.2f, bodyCollider.size.x - 0.04f) : 0.56f;
            Vector2 origin = (Vector2)transform.position + Vector2.up * 0.25f;
            int hitCount = Physics2DQuery.BoxCast(origin, new Vector2(castWidth, 0.08f), 0f, Vector2.down, s_GroundNormalBuffer, 0.42f, groundLayer);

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
            int hitCount = Physics2DQuery.BoxCast(origin, castSize, 0f, Vector2.down, s_SnapBuffer, 0.26f, groundLayer);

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
            if (playerAttack == null) playerAttack = GetComponent<PlayerAttack>();
            if (playerDodge == null) playerDodge = GetComponent<PlayerDodge>();
            if (visualFeedback == null) visualFeedback = GetComponent<PlayerVisualFeedback>();
            if (animator == null) animator = GetComponent<Animator>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            if (hurtboxCollider == null)
            {
                Transform hb = transform.Find("Hurtbox");
                if (hb != null) hurtboxCollider = hb.GetComponent<BoxCollider2D>();
            }
            if (groundCheckPoint == null)
            {
                Transform gc = transform.Find("GroundCheck");
                if (gc != null) groundCheckPoint = gc;
            }
            if (!colliderMetricsCached && bodyCollider != null)
            {
                standingBodySize = bodyCollider.size;
                standingBodyOffset = bodyCollider.offset;
                if (hurtboxCollider != null)
                {
                    standingHurtboxSize = hurtboxCollider.size;
                    standingHurtboxOffset = hurtboxCollider.offset;
                }
                colliderMetricsCached = true;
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
