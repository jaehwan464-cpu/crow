using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CROW.Player
{
    [RequireComponent(typeof(Rigidbody2D), typeof(PlayerMovement))]
    public class PlayerAttack : MonoBehaviour
    {
        [Header("Attack Settings")]
        [SerializeField] private float dashSpeed = 15f;
        [SerializeField] private float dashDuration = 0.12f;
        [SerializeField] private float attackCooldown = 0.35f;
        [SerializeField] private float slashDuration = 0.1f;
        [SerializeField] private float slashRadius = 1.2f;

        [Header("Visual Feedback Settings")]
        [SerializeField] private GameObject attackSlashEffect;
        [SerializeField] private TrailRenderer trailRenderer;
        [SerializeField] private MeshRenderer playerMeshRenderer;
        [SerializeField] private Color flashColor = new Color(0.7f, 1f, 1f, 1f);

        private Rigidbody2D rb;
        private PlayerMovement playerMovement;
        private CROW_Controls controls;
        private Camera mainCamera;
        private MaterialPropertyBlock propBlock;
        private Color originalColor = Color.white;
        private float lastAttackTime = -999f;
        private bool isAttacking;

        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            playerMovement = GetComponent<PlayerMovement>();
            controls = new CROW_Controls();
            mainCamera = Camera.main;

            if (playerMeshRenderer == null)
            {
                Transform cubeTransform = transform.Find("Cube");
                if (cubeTransform != null)
                {
                    playerMeshRenderer = cubeTransform.GetComponent<MeshRenderer>();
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

            if (attackSlashEffect != null)
            {
                attackSlashEffect.SetActive(false);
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
            controls.Enable();
            controls.Newactionmap.Attack.performed += OnAttackPerformed;
        }

        private void OnDisable()
        {
            controls.Newactionmap.Attack.performed -= OnAttackPerformed;
            controls.Disable();
        }

        private void OnDestroy()
        {
            controls.Dispose();
        }

        private void OnAttackPerformed(InputAction.CallbackContext context)
        {
            if (Time.time < lastAttackTime + attackCooldown || isAttacking)
            {
                return;
            }

            StartCoroutine(ExecuteAttackRoutine());
        }

        private IEnumerator ExecuteAttackRoutine()
        {
            isAttacking = true;
            lastAttackTime = Time.time;

            // 마우스 월드 좌표 및 조준 방향/각도 계산
            Vector2 mouseScreenPos = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
            Vector3 mouseWorldPos = mainCamera != null 
                ? mainCamera.ScreenToWorldPoint(new Vector3(mouseScreenPos.x, mouseScreenPos.y, -mainCamera.transform.position.z))
                : (Vector3)mouseScreenPos;

            Vector2 aimDirection = ((Vector2)mouseWorldPos - (Vector2)transform.position).normalized;
            if (aimDirection == Vector2.zero)
            {
                aimDirection = Vector2.right;
            }

            float angle = Mathf.Atan2(aimDirection.y, aimDirection.x) * Mathf.Rad2Deg;

            // 접지 상태 확인에 따른 분기 (지상: 돌진+슬래시, 공중: 제자리 베기)
            bool isGroundedAttack = playerMovement != null && playerMovement.IsGrounded;

            // AttackSlashEffect 활성화 및 회전/위치 설정
            if (attackSlashEffect != null)
            {
                attackSlashEffect.transform.position = (Vector2)transform.position + aimDirection * slashRadius;
                attackSlashEffect.transform.rotation = Quaternion.Euler(0f, 0f, angle);
                attackSlashEffect.SetActive(true);
            }

            // 플레이어 플래시
            SetPlayerColor(flashColor);

            if (isGroundedAttack)
            {
                // [지상 공격] 미니 돌진 및 TrailRenderer 활성화
                if (playerMovement != null)
                {
                    playerMovement.IsDashing = true;
                }

                float originalGravity = rb.gravityScale;
                rb.gravityScale = 0f;
                rb.linearVelocity = aimDirection * dashSpeed;

                if (trailRenderer != null)
                {
                    trailRenderer.emitting = true;
                }

                float slashTimer = slashDuration;
                float dashTimer = dashDuration;
                bool slashTurnedOff = false;

                while (dashTimer > 0f)
                {
                    dashTimer -= Time.deltaTime;
                    slashTimer -= Time.deltaTime;

                    rb.linearVelocity = aimDirection * dashSpeed;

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

                rb.gravityScale = originalGravity;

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
                    if (attackSlashEffect != null)
                    {
                        attackSlashEffect.transform.position = (Vector2)transform.position + aimDirection * slashRadius;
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
        }

        private void SetPlayerColor(Color color)
        {
            if (playerMeshRenderer == null) return;
            playerMeshRenderer.GetPropertyBlock(propBlock);
            propBlock.SetColor(BaseColorProp, color);
            playerMeshRenderer.SetPropertyBlock(propBlock);
        }
    }
}
