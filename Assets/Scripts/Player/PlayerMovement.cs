using UnityEngine;
using UnityEngine.InputSystem;
using CROW.Combat;

namespace CROW.Player
{
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public class PlayerMovement : MonoBehaviour
    {
        [Header("Movement Settings")]
        [SerializeField] private float moveSpeed = 8f;

        [Header("Jump Settings")]
        [SerializeField] private float jumpForce = 14f;
        [SerializeField] private float jumpCutMultiplier = 0.5f;
        [SerializeField] private float coyoteTime = 0.15f;
        [SerializeField] private float jumpBufferTime = 0.15f;

        [Header("Ground Check Settings")]
        [SerializeField] private Transform groundCheckPoint;
        [SerializeField] private Vector2 groundCheckSize = new Vector2(0.42f, 0.1f);
        [SerializeField] private LayerMask groundLayer;

        private Rigidbody2D rb;
        private KnockbackReceiver knockbackReceiver;
        private CROW_Controls controls;
        private float horizontalInput;
        private float coyoteTimeCounter;
        private float jumpBufferCounter;
        private bool isGrounded;
        private bool isJumping;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            knockbackReceiver = GetComponent<KnockbackReceiver>();
            controls = new CROW_Controls();

            // 'W' 키를 Jump 액션의 보조 바인딩으로 추가
            controls.Newactionmap.Jump.AddBinding("<Keyboard>/w");

            // Ground 레이어가 설정되어 있지 않으면 Ground 레이어를 찾아 할당 (없을 경우 Default)
            int gLayer = LayerMask.NameToLayer("Ground");
            if (gLayer != -1)
            {
                groundLayer = 1 << gLayer;
            }
            else if (groundLayer.value == 0)
            {
                groundLayer = 1 << LayerMask.NameToLayer("Default");
            }

            if (groundCheckPoint == null)
            {
                Transform childCheck = transform.Find("GroundCheck");
                groundCheckPoint = childCheck != null ? childCheck : transform;
            }
        }

        private void OnValidate()
        {
            int gLayer = LayerMask.NameToLayer("Ground");
            if (gLayer != -1)
            {
                groundLayer = 1 << gLayer;
            }

            // 바닥 감지 박스가 벽에 걸치지 않도록 너비 제한 (0.4~0.45f)
            if (groundCheckSize.x > 0.45f)
            {
                groundCheckSize = new Vector2(0.42f, 0.1f);
            }
        }

        private void OnEnable()
        {
            controls.Enable();
            controls.Newactionmap.Jump.started += OnJumpStarted;
            controls.Newactionmap.Jump.canceled += OnJumpCanceled;
        }

        private void OnDisable()
        {
            controls.Newactionmap.Jump.started -= OnJumpStarted;
            controls.Newactionmap.Jump.canceled -= OnJumpCanceled;
            controls.Disable();
        }

        private void OnDestroy()
        {
            controls.Dispose();
        }

        private void Update()
        {
            // WASD 수평/수직 입력 감지
            Vector2 moveVector = controls.Newactionmap.Newaction.ReadValue<Vector2>();
            horizontalInput = moveVector.x;

            // 코요테 타임 타이머
            if (isGrounded)
            {
                coyoteTimeCounter = coyoteTime;
            }
            else
            {
                coyoteTimeCounter -= Time.deltaTime;
            }

            // 점프 버퍼 타이머
            if (jumpBufferCounter > 0f)
            {
                jumpBufferCounter -= Time.deltaTime;
            }
        }

        public bool IsGrounded => isGrounded;
        public bool IsDashing { get; set; }
        public bool IsStaggered { get; set; }

        private void FixedUpdate()
        {
            if (IsDashing) return;

            CheckGrounded();

            if (IsStaggered || (knockbackReceiver != null && knockbackReceiver.IsKnockedBack))
            {
                return;
            }

            HandleHorizontalMovement();
            HandleJump();
        }

        private void CheckGrounded()
        {
            Vector2 checkPosition = groundCheckPoint != null ? (Vector2)groundCheckPoint.position : (Vector2)transform.position;

            // OverlapBox로 충돌체를 검출하되, 플레이어 본인 및 자식 콜라이더는 판정에서 제외
            Collider2D hit = Physics2D.OverlapBox(checkPosition, groundCheckSize, 0f, groundLayer);
            isGrounded = hit != null && hit.gameObject != gameObject && !hit.transform.IsChildOf(transform);

            if (isGrounded && rb.linearVelocity.y <= 0.01f)
            {
                isJumping = false;
            }
        }

        private void HandleHorizontalMovement()
        {
            // Zero-Slide: 관성 없는 즉각 가감속
            rb.linearVelocity = new Vector2(horizontalInput * moveSpeed, rb.linearVelocity.y);
        }

        private void HandleJump()
        {
            // 공중 상태(코요테 타임 만료)에서는 추가 점프 불가
            if (jumpBufferCounter > 0f && coyoteTimeCounter > 0f)
            {
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, jumpForce);
                jumpBufferCounter = 0f;
                coyoteTimeCounter = 0f;
                isJumping = true;
            }
        }

        private void OnJumpStarted(InputAction.CallbackContext context)
        {
            jumpBufferCounter = jumpBufferTime;
        }

        private void OnJumpCanceled(InputAction.CallbackContext context)
        {
            // 가변 점프: 점프 키를 일찍 떼면 상승 속도 감쇠
            if (isJumping && rb.linearVelocity.y > 0f)
            {
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, rb.linearVelocity.y * jumpCutMultiplier);
                isJumping = false;
            }
        }

        private void OnDrawGizmos()
        {
            Transform point = groundCheckPoint != null ? groundCheckPoint : transform;
            Gizmos.color = isGrounded ? Color.green : Color.red;
            Gizmos.DrawWireCube(point.position, groundCheckSize);
        }
    }
}
