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
        [Header("Movement Settings")]
        [SerializeField] private float moveSpeed = 8f;

        [Header("Jump & Drop-Through Settings")]
        [SerializeField] private float jumpForce = 14f;
        [SerializeField] private float jumpCutMultiplier = 0.5f;
        [SerializeField] private float coyoteTime = 0.15f;
        [SerializeField] private float jumpBufferTime = 0.15f;
        [SerializeField] private float dropThroughDuration = 0.3f;

        [Header("Ground Check Settings")]
        [SerializeField] private Transform groundCheckPoint;
        [SerializeField] private Vector2 groundCheckSize = new Vector2(0.56f, 0.12f);
        [SerializeField] private LayerMask groundLayer;

        private Rigidbody2D rb;
        private BoxCollider2D bodyCollider;
        private KnockbackReceiver knockbackReceiver;
        private CROW_Controls controls;

        private StairPlatform[] sceneStairs;
        private readonly List<Collider2D> droppedPlatforms = new List<Collider2D>(8);
        private static readonly Collider2D[] OverlapResults = new Collider2D[12];

        private Vector3 spawnPosition;
        private float defaultGravityScale = 3.5f;
        private float horizontalInput;
        private float verticalInput;
        private float facingDirection = 1f;
        private float coyoteTimeCounter;
        private float jumpBufferCounter;
        private float dropThroughTimer;
        private float stairEngageGraceTimer;
        private bool stairClimbEngaged;
        private bool isGrounded;
        private bool isJumping;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<BoxCollider2D>();
            knockbackReceiver = GetComponent<KnockbackReceiver>();
            controls = new CROW_Controls();
            spawnPosition = transform.position;

            if (rb != null)
            {
                defaultGravityScale = rb.gravityScale;
            }

            // 'W' 키를 Jump 액션의 보조 바인딩으로 추가
            controls.Newactionmap.Jump.AddBinding("<Keyboard>/w");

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

            SyncGroundCheckWidth();
            ConfigureBodyCollisionExclusions();
        }

        private void Start()
        {
            sceneStairs = Object.FindObjectsByType<StairPlatform>(FindObjectsSortMode.None);
            UpdateStairCollisions();
        }

        private void OnValidate()
        {
            int gLayer = LayerMask.NameToLayer("Ground");
            if (gLayer != -1)
            {
                groundLayer = 1 << gLayer;
            }

            SyncGroundCheckWidth();
            ConfigureBodyCollisionExclusions();
        }

        private void ConfigureBodyCollisionExclusions()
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
                float targetWidth = Mathf.Max(0.2f, col.size.x - 0.04f);
                groundCheckSize = new Vector2(targetWidth, Mathf.Max(0.12f, groundCheckSize.y));
            }
        }

        private void OnEnable()
        {
            EnsureComponents();
            if (controls == null) controls = new CROW_Controls();
            controls.Enable();
            controls.Newactionmap.Jump.started += OnJumpStarted;
            controls.Newactionmap.Jump.canceled += OnJumpCanceled;
        }

        private void OnDisable()
        {
            controls.Newactionmap.Jump.started -= OnJumpStarted;
            controls.Newactionmap.Jump.canceled -= OnJumpCanceled;
            controls.Disable();

            RestoreDroppedPlatforms();
            if (rb != null && !IsDashing)
            {
                rb.gravityScale = defaultGravityScale;
            }
        }

        private void OnDestroy()
        {
            controls.Dispose();
        }

        private void Update()
        {
            if (IsInputBlocked)
            {
                horizontalInput = 0f;
                verticalInput = 0f;
                coyoteTimeCounter = 0f;
                jumpBufferCounter = 0f;
                return;
            }

            Vector2 moveVector = controls.Newactionmap.Newaction.ReadValue<Vector2>();
            // 2DVector 대각선 입력(W+D, S+D 등) 시 수평 속도가 0.707배로 감속되지 않도록 디지털 정규화
            horizontalInput = Mathf.Abs(moveVector.x) > 0.1f ? Mathf.Sign(moveVector.x) : 0f;
            verticalInput = Mathf.Abs(moveVector.y) > 0.1f ? Mathf.Sign(moveVector.y) : 0f;

            if (Mathf.Abs(horizontalInput) > 0.01f)
            {
                facingDirection = Mathf.Sign(horizontalInput);
            }

            if (stairEngageGraceTimer > 0f)
            {
                stairEngageGraceTimer -= Time.deltaTime;
            }

            // 하향 관통(S키) 타이머 갱신
            if (dropThroughTimer > 0f)
            {
                dropThroughTimer -= Time.deltaTime;
                if (dropThroughTimer <= 0f)
                {
                    dropThroughTimer = 0f;
                    RestoreDroppedPlatforms();
                    UpdateStairCollisions();
                }
            }

            // 계단 / 계단 위 2층 발판 / 관통 발판 위에서 S키 입력 시 아래로 하향 통과
            if (!IsDashing && !IsStaggered && verticalInput < -0.5f && dropThroughTimer <= 0f)
            {
                TryTriggerDropThrough();
            }

            if (isGrounded)
            {
                coyoteTimeCounter = coyoteTime;
            }
            else
            {
                coyoteTimeCounter -= Time.deltaTime;
            }

            if (jumpBufferCounter > 0f)
            {
                jumpBufferCounter -= Time.deltaTime;
            }
        }

        public bool IsGrounded => isGrounded;
        public bool IsDashing { get; set; }
        public bool IsStaggered { get; set; }
        public bool IsInputBlocked { get; set; }
        public float FacingDirection
        {
            get => facingDirection;
            set => facingDirection = value >= 0f ? 1f : -1f;
        }

        public void ClearJumpBuffer()
        {
            jumpBufferCounter = 0f;
        }

        public void RefreshGrounded()
        {
            UpdateStairCollisions();
            CheckGrounded();
        }

        public void ResetToSpawn()
        {
            if (bodyCollider == null) bodyCollider = GetComponent<BoxCollider2D>();
            if (rb == null) rb = GetComponent<Rigidbody2D>();
            if (knockbackReceiver == null) knockbackReceiver = GetComponent<KnockbackReceiver>();

            RestoreDroppedPlatforms();
            dropThroughTimer = 0f;
            stairClimbEngaged = false;
            stairEngageGraceTimer = 0f;
            coyoteTimeCounter = 0f;
            jumpBufferCounter = 0f;
            isJumping = false;
            IsDashing = false;
            IsStaggered = false;
            IsInputBlocked = false;
            facingDirection = 1f;

            if (knockbackReceiver != null)
            {
                knockbackReceiver.ClearKnockback();
            }

            transform.position = spawnPosition;
            if (rb != null)
            {
                rb.simulated = true;
                rb.position = spawnPosition;
                rb.linearVelocity = Vector2.zero;
                rb.gravityScale = defaultGravityScale;
            }

            UpdateStairCollisions();
            CheckGrounded();
        }

        private void FixedUpdate()
        {
            if (IsDashing) return;

            bool wasGrounded = isGrounded;
            UpdateStairCollisions();
            CheckGrounded();

            if (wasGrounded && !isGrounded && !isJumping && dropThroughTimer <= 0f)
            {
                TrySnapToGround();
            }

            if (IsStaggered || (knockbackReceiver != null && knockbackReceiver.IsKnockedBack))
            {
                rb.gravityScale = defaultGravityScale;
                return;
            }

            HandleHorizontalMovement();
            HandleJump();
        }

        private void EnsureComponents()
        {
            if (rb == null) rb = GetComponent<Rigidbody2D>();
            if (bodyCollider == null) bodyCollider = GetComponent<BoxCollider2D>();
            if (knockbackReceiver == null) knockbackReceiver = GetComponent<KnockbackReceiver>();
            if (groundCheckPoint == null)
            {
                Transform gc = transform.Find("GroundCheck");
                if (gc != null) groundCheckPoint = gc;
            }
        }

        private void UpdateStairCollisions()
        {
            EnsureComponents();
            if (bodyCollider == null) return;
            if (sceneStairs == null || sceneStairs.Length == 0)
            {
                sceneStairs = Object.FindObjectsByType<StairPlatform>(FindObjectsSortMode.None);
            }

            Vector2 feetPos = transform.position;
            float halfWidth = bodyCollider.size.x * 0.5f;

            bool anyStairClimbing = false;

            for (int i = 0; i < sceneStairs.Length; i++)
            {
                StairPlatform stair = sceneStairs[i];
                if (stair == null || stair.StairCollider == null) continue;

                if (dropThroughTimer > 0f)
                {
                    stairClimbEngaged = false;
                    stairEngageGraceTimer = 0f;
                    Physics2D.IgnoreCollision(bodyCollider, stair.StairCollider, true);
                    continue;
                }

                Bounds sBounds = stair.StairCollider.bounds;
                float ascendDir = stair.AscendDirectionX;
                bool inStairHorizontal = (feetPos.x >= sBounds.min.x - 0.2f && feetPos.x <= sBounds.max.x + 0.2f);

                // 1층 진입부에서 W키를 누르고 있으면 계단 탑승 활성화
                if (verticalInput > 0.35f && stair.IsNearBottomEntry(feetPos, horizontalInput))
                {
                    stairClimbEngaged = true;
                    stairEngageGraceTimer = 0.35f;
                }

                // 박스 콜라이더 중 계단 경사면과 실제로 맞닿는 모서리 X 좌표 기준 표면 높이 계산
                float leadingFootX = feetPos.x + ascendDir * halfWidth;
                float surfaceY = stair.GetSurfaceYAt(leadingFootX);
                bool aboveStairBase = feetPos.y > stair.BottomY + 0.04f;
                bool nearOrAboveSlope = aboveStairBase && feetPos.y >= surfaceY - 0.22f;

                // 이미 계단 경사면 위에 올라타 있는 경우 탑승 유지 (W키를 떼고 D키만 눌러도 자연스럽게 등판)
                if (inStairHorizontal && nearOrAboveSlope)
                {
                    stairClimbEngaged = true;
                }

                // 1층 바닥으로 완전히 내려왔고 W키/유예 타이머가 없다면 계단 탑승 해제 (1층 통과 모드)
                if (!aboveStairBase && verticalInput <= 0.35f && stairEngageGraceTimer <= 0f)
                {
                    stairClimbEngaged = false;
                }

                // 계단 정상에 완전히 도달하여 2층 바닥에 올라선 경우 탑승 해제 (2층 착지)
                if (feetPos.y >= stair.TopY - 0.05f)
                {
                    stairClimbEngaged = false;
                }

                bool shouldCollideWithStair = stairClimbEngaged || (inStairHorizontal && nearOrAboveSlope);
                Physics2D.IgnoreCollision(bodyCollider, stair.StairCollider, !shouldCollideWithStair);

                if (shouldCollideWithStair)
                {
                    anyStairClimbing = true;
                }
            }

            // 2층 관통 발판(PlatformEffector2D)과의 동적 관통 충돌 제어
            // 계단을 등판하는 중에는 플레이어의 발이 발판 상단면에 도달하기 전까지 충돌 무시 (상향 관통)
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
                    // 이미 무시 중인 1층 계단 아래를 지나가는 중이면 하향 낙하 발동 대상에서 제외
                    if (!Physics2D.GetIgnoreCollision(bodyCollider, col))
                    {
                        foundDropTarget = true;
                    }
                }
                else if (col.usedByEffector)
                {
                    IgnorePlatformTemporarily(col);
                    foundDropTarget = true;
                }
            }

            if (!foundDropTarget) return;

            // 이어 붙여진 인접 2층 관통 발판 경계에서 대각선 하강 시 걸리지 않도록 주변 발판도 함께 일시 무시
            Vector2 adjacentScanSize = new Vector2(bodyCollider.size.x + 2.5f, 0.4f);
            int adjCount = Physics2D.OverlapBox(scanCenter, adjacentScanSize, 0f, ContactFilter2D.noFilter, OverlapResults);
            for (int i = 0; i < adjCount; i++)
            {
                Collider2D adjCol = OverlapResults[i];
                if (adjCol == null || adjCol == bodyCollider || adjCol.isTrigger) continue;
                if (((1 << adjCol.gameObject.layer) & groundLayer.value) == 0) continue;
                if (adjCol.usedByEffector && adjCol.GetComponent<StairPlatform>() == null)
                {
                    IgnorePlatformTemporarily(adjCol);
                }
            }

            stairClimbEngaged = false;
            dropThroughTimer = dropThroughDuration;
            UpdateStairCollisions();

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
            if (!droppedPlatforms.Contains(platformCol))
            {
                droppedPlatforms.Add(platformCol);
            }
        }

        private void RestoreDroppedPlatforms()
        {
            if (bodyCollider != null)
            {
                for (int i = 0; i < droppedPlatforms.Count; i++)
                {
                    if (droppedPlatforms[i] != null)
                    {
                        Physics2D.IgnoreCollision(bodyCollider, droppedPlatforms[i], false);
                    }
                }
            }
            droppedPlatforms.Clear();
        }

        private bool IsOneWayAboveFeet(Collider2D col)
        {
            if (col == null || !col.usedByEffector) return false;
            if (col.GetComponent<StairPlatform>() != null) return false;
            return col.bounds.max.y > transform.position.y + 0.05f;
        }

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

                // 아래에서 위로 점프하여 One-Way 발판을 뚫고 올라가는 중일 때만 접지 유예
                bool isStair = hit.GetComponent<StairPlatform>() != null;
                if (hit.usedByEffector && !isStair && isJumping && rb.linearVelocity.y > 0.25f) continue;

                foundGround = true;
                break;
            }

            isGrounded = foundGround;

            if (isGrounded && rb.linearVelocity.y <= 0.05f)
            {
                isJumping = false;
            }
        }

        private void TrySnapToGround()
        {
            if (bodyCollider == null || rb == null) return;

            float castWidth = Mathf.Max(0.2f, bodyCollider.size.x - 0.04f);
            Vector2 castSize = new Vector2(castWidth, 0.08f);
            Vector2 origin = rb.position + new Vector2(0f, 0.1f);
            RaycastHit2D[] hits = Physics2D.BoxCastAll(origin, castSize, 0f, Vector2.down, 0.26f, groundLayer);

            float bestDistance = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D col = hits[i].collider;
                if (col == null || col == bodyCollider || col.isTrigger || col.transform.IsChildOf(transform)) continue;
                if (Physics2D.GetIgnoreCollision(bodyCollider, col)) continue;
                if (IsOneWayAboveFeet(col)) continue;
                if (hits[i].normal.y <= 0.7f) continue;

                if (hits[i].distance < bestDistance)
                {
                    bestDistance = hits[i].distance;
                    found = true;
                }
            }

            if (found)
            {
                // origin 중심(+0.1)에서 박스 하단(-0.04)이 +0.06 위치이므로, bestDistance - 0.06 만큼 아래가 실제 지면
                float snapDeltaY = bestDistance - 0.06f;
                if (snapDeltaY > 0.001f && snapDeltaY <= 0.2f)
                {
                    rb.position = new Vector2(rb.position.x, rb.position.y - snapDeltaY);
                    isGrounded = true;
                }
            }
        }

        private void HandleHorizontalMovement()
        {
            if (isGrounded && !isJumping && dropThroughTimer <= 0f)
            {
                Vector2 slopeNormal = GetGroundNormal();
                bool onSlope = slopeNormal.y < 0.995f && slopeNormal.y > 0.7f;

                if (Mathf.Abs(horizontalInput) < 0.01f)
                {
                    // 계단 위 정지 시 미끄러짐 완전 차단 (Zero-Slide)
                    rb.gravityScale = onSlope ? 0f : defaultGravityScale;
                    rb.linearVelocity = onSlope ? Vector2.zero : new Vector2(0f, Mathf.Min(rb.linearVelocity.y, 0f));
                    return;
                }

                rb.gravityScale = defaultGravityScale;
                Vector2 tangent = new Vector2(slopeNormal.y, -slopeNormal.x).normalized;
                rb.linearVelocity = tangent * (horizontalInput * moveSpeed);
                return;
            }

            rb.gravityScale = defaultGravityScale;
            rb.linearVelocity = new Vector2(horizontalInput * moveSpeed, rb.linearVelocity.y);
        }

        private Vector2 GetGroundNormal()
        {
            float castWidth = bodyCollider != null ? Mathf.Max(0.2f, bodyCollider.size.x - 0.04f) : 0.56f;
            Vector2 origin = (Vector2)transform.position + Vector2.up * 0.25f;
            RaycastHit2D[] hits = Physics2D.BoxCastAll(origin, new Vector2(castWidth, 0.08f), 0f, Vector2.down, 0.42f, groundLayer);

            float bestDistance = float.MaxValue;
            Vector2 bestNormal = Vector2.up;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D col = hits[i].collider;
                if (col == null || col == bodyCollider || col.isTrigger || col.transform.IsChildOf(transform)) continue;
                if (bodyCollider != null && Physics2D.GetIgnoreCollision(bodyCollider, col)) continue;
                if (IsOneWayAboveFeet(col)) continue;
                if (hits[i].normal.y <= 0.7f) continue;

                // 가장 먼저 닿는(가장 높은) 지지면의 법선을 선택하되, 동일 거리 접합부에서는 평지 법선 우선
                if (hits[i].distance < bestDistance - 0.01f ||
                    (Mathf.Abs(hits[i].distance - bestDistance) <= 0.01f && hits[i].normal.y > bestNormal.y))
                {
                    bestDistance = hits[i].distance;
                    bestNormal = hits[i].normal;
                }
            }

            return bestNormal;
        }

        private void HandleJump()
        {
            if (jumpBufferCounter > 0f && coyoteTimeCounter > 0f)
            {
                rb.gravityScale = defaultGravityScale;
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, jumpForce);
                jumpBufferCounter = 0f;
                coyoteTimeCounter = 0f;
                isJumping = true;
            }
        }

        private bool IsEnteringStairWithW()
        {
            if (sceneStairs == null) return false;
            Vector2 feetPos = transform.position;
            Vector2 rawMove = controls.Newactionmap.Newaction.ReadValue<Vector2>();
            float moveX = Mathf.Abs(rawMove.x) > 0.1f ? Mathf.Sign(rawMove.x) : 0f;

            for (int i = 0; i < sceneStairs.Length; i++)
            {
                StairPlatform stair = sceneStairs[i];
                if (stair != null && stair.IsNearBottomEntry(feetPos, moveX))
                {
                    return true;
                }
            }

            return false;
        }

        private void OnJumpStarted(InputAction.CallbackContext context)
        {
            if (IsDashing || IsInputBlocked) return;

            // 계단 1층 진입부에서 W키 입력 시 점프 대신 계단 탑승으로 전환 (Space키는 언제든 점프 가능)
            if (context.control != null && context.control.name == "w" && IsEnteringStairWithW())
            {
                stairClimbEngaged = true;
                stairEngageGraceTimer = 0.25f;
                return;
            }

            jumpBufferCounter = jumpBufferTime;
        }

        private void OnJumpCanceled(InputAction.CallbackContext context)
        {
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
