using UnityEngine;
using UnityEngine.InputSystem;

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
        [SerializeField] private Vector2 groundCheckSize = new Vector2(0.5f, 0.1f);
        [SerializeField] private LayerMask groundLayer;

        private Rigidbody2D rb;
        private CROW_Controls controls;
        private float horizontalInput;
        private float coyoteTimeCounter;
        private float jumpBufferCounter;
        private bool isGrounded;
        private bool isJumping;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            controls = new CROW_Controls();

            // Ground 레이어가 없을 경우 Default 레이어를 기본값으로 폴백
            if (groundLayer.value == 0)
            {
                int gLayer = LayerMask.NameToLayer("Ground");
                groundLayer = gLayer != -1 ? (1 << gLayer) : (1 << LayerMask.NameToLayer("Default"));
            }

            if (groundCheckPoint == null)
            {
                Transform childCheck = transform.Find("GroundCheck");
                groundCheckPoint = childCheck != null ? childCheck : transform;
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
            // 입력 감지 (WASD 이동 벡터)
            Vector2 moveVector = controls.Newactionmap.Newaction.ReadValue<Vector2>();
            horizontalInput = moveVector.x;

            // 코요테 타임 카운트다운
            if (isGrounded)
            {
                coyoteTimeCounter = coyoteTime;
            }
            else
            {
                coyoteTimeCounter -= Time.deltaTime;
            }

            // 점프 버퍼 카운트다운
            if (jumpBufferCounter > 0f)
            {
                jumpBufferCounter -= Time.deltaTime;
            }
        }

        private void FixedUpdate()
        {
            CheckGrounded();
            HandleHorizontalMovement();
            HandleJump();
        }

        private void CheckGrounded()
        {
            Vector2 checkPosition = groundCheckPoint != null ? (Vector2)groundCheckPoint.position : (Vector2)transform.position;
            isGrounded = Physics2D.OverlapBox(checkPosition, groundCheckSize, 0f, groundLayer);

            if (isGrounded && rb.linearVelocity.y <= 0.01f)
            {
                isJumping = false;
            }
        }

        private void HandleHorizontalMovement()
        {
            // Zero-Slide: 즉각적인 정지 및 가속
            rb.linearVelocity = new Vector2(horizontalInput * moveSpeed, rb.linearVelocity.y);
        }

        private void HandleJump()
        {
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
            // 가변 점프: 상승 중 버튼에서 손을 떼면 수직 속도 감쇠
            if (isJumping && rb.linearVelocity.y > 0f)
            {
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, rb.linearVelocity.y * jumpCutMultiplier);
                isJumping = false;
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (groundCheckPoint != null)
            {
                Gizmos.color = isGrounded ? Color.green : Color.red;
                Gizmos.DrawWireCube(groundCheckPoint.position, groundCheckSize);
            }
        }
    }
}
