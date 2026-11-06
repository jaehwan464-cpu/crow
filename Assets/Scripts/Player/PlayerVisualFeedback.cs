using UnityEngine;

namespace CROW.Player
{
    [RequireComponent(typeof(PlayerMovement), typeof(Rigidbody2D))]
    public class PlayerVisualFeedback : MonoBehaviour
    {
        [Header("Part References")]
        [SerializeField] private Transform visualRoot;
        [SerializeField] private MeshRenderer bodyRenderer;
        [SerializeField] private MeshRenderer visorRenderer;
        [SerializeField] private Transform scarfTransform;
        [SerializeField] private MeshRenderer scarfRenderer;
        [SerializeField] private Transform katanaTransform;
        [SerializeField] private MeshRenderer katanaRenderer;

        [Header("Dash Charge 3 (Full - Cool Neon Cyan)")]
        [SerializeField] private Color bodyCharge3 = new Color(0.11f, 0.15f, 0.26f, 1f);
        [SerializeField] private Color visorCharge3 = new Color(0.15f, 0.90f, 1f, 1f);
        [SerializeField] private Color scarfCharge3 = new Color(0.05f, 0.90f, 1f, 1f);
        [SerializeField] private Color katanaCharge3 = new Color(0.88f, 0.95f, 1f, 1f);

        [Header("Dash Charge 2 (Neon Violet)")]
        [SerializeField] private Color bodyCharge2 = new Color(0.16f, 0.12f, 0.24f, 1f);
        [SerializeField] private Color visorCharge2 = new Color(0.88f, 0.23f, 1.0f, 1f);
        [SerializeField] private Color scarfCharge2 = new Color(0.71f, 0.17f, 1.0f, 1f);
        [SerializeField] private Color katanaCharge2 = new Color(0.92f, 0.85f, 1f, 1f);

        [Header("Dash Charge 1 (Neon Orange / Amber)")]
        [SerializeField] private Color bodyCharge1 = new Color(0.22f, 0.14f, 0.12f, 1f);
        [SerializeField] private Color visorCharge1 = new Color(1.0f, 0.43f, 0.1f, 1f);
        [SerializeField] private Color scarfCharge1 = new Color(1.0f, 0.33f, 0.0f, 1f);
        [SerializeField] private Color katanaCharge1 = new Color(1.0f, 0.9f, 0.82f, 1f);

        [Header("Dash Charge 0 (Critical Blood Red)")]
        [SerializeField] private Color bodyCharge0 = new Color(0.24f, 0.10f, 0.12f, 1f);
        [SerializeField] private Color visorCharge0 = new Color(1.0f, 0.10f, 0.21f, 1f);
        [SerializeField] private Color scarfCharge0 = new Color(1.0f, 0.05f, 0.15f, 1f);
        [SerializeField] private Color katanaCharge0 = new Color(1.0f, 0.82f, 0.85f, 1f);

        [Header("Procedural Motion Settings")]
        [SerializeField] private float runLeanAngle = 6.5f;
        [SerializeField] private float dodgeLeanAngle = 14f;
        [SerializeField] private float squashReturnSpeed = 13f;
        [SerializeField] private float attackSwingDuration = 0.13f;

        private PlayerMovement playerMovement;
        private PlayerDodge playerDodge;
        private Rigidbody2D rb;
        private MaterialPropertyBlock propBlock;

        private Vector3 katanaIdlePos;
        private Quaternion katanaIdleRot;
        private Vector3 katanaIdleScale;
        private Vector3 scarfIdlePos;
        private Quaternion scarfIdleRot;

        private Vector2 squashStretch = Vector2.one;
        private Vector2 lastLocalSlashDir = Vector2.right;
        private Color overrideFlashColor = Color.clear;
        private float overrideFlashTimer;
        private float attackSwingTimer;
        private float currentAlpha = 1f;
        private float currentLeanZ;
        private bool wasGrounded = true;

        private Color activeBodyColor = new Color(0.11f, 0.15f, 0.26f, 1f);
        private Color activeVisorColor = new Color(0.15f, 0.90f, 1f, 1f);
        private Color activeScarfColor = new Color(0.05f, 0.90f, 1f, 1f);
        private Color activeKatanaColor = new Color(0.88f, 0.95f, 1f, 1f);

        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorProp = Shader.PropertyToID("_Color");

        public MeshRenderer BodyRenderer => bodyRenderer;

        private void Awake()
        {
            playerMovement = GetComponent<PlayerMovement>();
            playerDodge = GetComponent<PlayerDodge>();
            rb = GetComponent<Rigidbody2D>();
            propBlock = new MaterialPropertyBlock();

            activeBodyColor = bodyCharge3;
            activeVisorColor = visorCharge3;
            activeScarfColor = scarfCharge3;
            activeKatanaColor = katanaCharge3;

            AutoBindReferences();
            CacheRestingPose();
            RefreshColors();
        }

        private void OnValidate()
        {
            AutoBindReferences();
        }

        private void AutoBindReferences()
        {
            if (visualRoot == null)
            {
                visualRoot = transform.Find("VisualRoot");
            }

            if (visualRoot != null)
            {
                if (bodyRenderer == null)
                {
                    Transform b = visualRoot.Find("Body");
                    if (b != null) bodyRenderer = b.GetComponent<MeshRenderer>();
                }

                if (visorRenderer == null)
                {
                    Transform v = visualRoot.Find("EyeVisor");
                    if (v != null) visorRenderer = v.GetComponent<MeshRenderer>();
                }

                if (scarfTransform == null)
                {
                    scarfTransform = visualRoot.Find("CrowScarf");
                }

                if (scarfTransform != null && scarfRenderer == null)
                {
                    scarfRenderer = scarfTransform.GetComponent<MeshRenderer>();
                }

                if (katanaTransform == null)
                {
                    katanaTransform = visualRoot.Find("Weapon_Katana");
                }

                if (katanaTransform != null && katanaRenderer == null)
                {
                    katanaRenderer = katanaTransform.GetComponent<MeshRenderer>();
                }
            }
        }

        private void CacheRestingPose()
        {
            if (katanaTransform != null)
            {
                katanaIdlePos = katanaTransform.localPosition;
                katanaIdleRot = katanaTransform.localRotation;
                katanaIdleScale = katanaTransform.localScale;
            }

            if (scarfTransform != null)
            {
                scarfIdlePos = scarfTransform.localPosition;
                scarfIdleRot = scarfTransform.localRotation;
            }
        }

        private void LateUpdate()
        {
            if (visualRoot == null || playerMovement == null) return;

            float dt = Time.deltaTime;
            float facing = playerMovement.FacingDirection >= 0f ? 1f : -1f;
            bool grounded = playerMovement.IsGrounded;
            Vector2 vel = rb != null ? rb.linearVelocity : Vector2.zero;

            // 1. 점프 이륙 Stretch & 착지 Squash 감지
            if (wasGrounded && !grounded && vel.y > 5f)
            {
                squashStretch = new Vector2(0.86f, 1.15f);
            }
            else if (!wasGrounded && grounded)
            {
                squashStretch = new Vector2(1.16f, 0.86f);
            }
            wasGrounded = grounded;

            squashStretch = Vector2.Lerp(squashStretch, Vector2.one, dt * squashReturnSpeed);

            // 2. 좌우 Flip + Squash & Stretch 결합
            visualRoot.localScale = new Vector3(facing * squashStretch.x, squashStretch.y, 1f);

            // 3. 이동 / 회피 / 경직 기울임 및 진동
            float targetLeanZ = 0f;
            if (playerMovement.IsStaggered)
            {
                targetLeanZ = Mathf.Sin(Time.time * 55f) * 5f;
            }
            else if (playerDodge != null && playerDodge.IsDodging)
            {
                targetLeanZ = -facing * dodgeLeanAngle;
            }
            else if (grounded && Mathf.Abs(vel.x) > 0.5f)
            {
                targetLeanZ = -Mathf.Sign(vel.x) * runLeanAngle;
            }

            currentLeanZ = Mathf.Lerp(currentLeanZ, targetLeanZ, dt * 18f);
            visualRoot.localRotation = Quaternion.Euler(0f, 0f, currentLeanZ);

            // 4. 머플러(CrowScarf) 속도 반응 펄럭임
            if (scarfTransform != null)
            {
                float speedFactor = Mathf.Clamp01(vel.magnitude / 10f);
                float wave = Mathf.Sin(Time.time * (8f + speedFactor * 14f)) * (4f + speedFactor * 8f);
                float airLift = Mathf.Clamp(-vel.y * 2.2f, -22f, 28f);
                scarfTransform.localPosition = scarfIdlePos;
                scarfTransform.localRotation = scarfIdleRot * Quaternion.Euler(0f, 0f, wave + airLift);
            }

            // 5. 카타나 발도/베기 트위닝
            if (attackSwingTimer > 0f)
            {
                attackSwingTimer -= dt;
                float t = 1f - Mathf.Clamp01(attackSwingTimer / Mathf.Max(0.04f, attackSwingDuration));
                float punch = t < 0.35f ? (t / 0.35f) : (1f - (t - 0.35f) / 0.65f);
                punch = Mathf.Clamp01(punch);

                if (katanaTransform != null)
                {
                    float localAngle = Mathf.Atan2(lastLocalSlashDir.y, lastLocalSlashDir.x) * Mathf.Rad2Deg;
                    Vector3 slashOffset = new Vector3(lastLocalSlashDir.x * 0.34f, lastLocalSlashDir.y * 0.28f + 0.08f, katanaIdlePos.z);
                    katanaTransform.localPosition = Vector3.Lerp(katanaIdlePos, slashOffset, punch);
                    katanaTransform.localRotation = Quaternion.Slerp(katanaIdleRot, Quaternion.Euler(0f, 0f, localAngle), punch);
                    katanaTransform.localScale = Vector3.Lerp(
                        katanaIdleScale,
                        new Vector3(katanaIdleScale.x * 1.38f, katanaIdleScale.y * 1.3f, 1f),
                        punch
                    );
                }

                if (attackSwingTimer <= 0f && katanaTransform != null)
                {
                    RestoreKatanaIdle();
                }
            }

            // 6. 플래시 타이머 갱신
            if (overrideFlashTimer > 0f)
            {
                overrideFlashTimer -= dt;
                if (overrideFlashTimer <= 0f)
                {
                    overrideFlashTimer = 0f;
                    overrideFlashColor = Color.clear;
                    RefreshColors();
                }
            }
        }

        public void PlayAttackSlash(Vector2 worldAimDir)
        {
            float facing = playerMovement != null && playerMovement.FacingDirection >= 0f ? 1f : -1f;
            lastLocalSlashDir = new Vector2(Mathf.Abs(worldAimDir.x) > 0.05f ? Mathf.Abs(worldAimDir.x) : 0.25f, worldAimDir.y).normalized;
            if (Mathf.Abs(worldAimDir.x) > 0.05f && Mathf.Sign(worldAimDir.x) != facing)
            {
                lastLocalSlashDir.x = Mathf.Abs(lastLocalSlashDir.x);
            }

            attackSwingTimer = attackSwingDuration;
            squashStretch = new Vector2(1.12f, 0.9f);
            TriggerColorFlash(new Color(0.65f, 1f, 1f, 1f), 0.09f);
        }

        public void TriggerColorFlash(Color flashColor, float duration)
        {
            overrideFlashColor = flashColor;
            overrideFlashTimer = Mathf.Max(overrideFlashTimer, duration);
            RefreshColors();
        }

        public void UpdateDashChargeVisual(int currentCharges, float rechargeProgress)
        {
            const int MaxPaletteCharges = 3;
            float effectiveCharge = currentCharges + (currentCharges < MaxPaletteCharges ? Mathf.Clamp01(rechargeProgress) : 0f);
            effectiveCharge = Mathf.Clamp(effectiveCharge, 0f, 3f);

            if (effectiveCharge >= 2f)
            {
                float t = effectiveCharge - 2f;
                activeBodyColor = Color.Lerp(bodyCharge2, bodyCharge3, t);
                activeVisorColor = Color.Lerp(visorCharge2, visorCharge3, t);
                activeScarfColor = Color.Lerp(scarfCharge2, scarfCharge3, t);
                activeKatanaColor = Color.Lerp(katanaCharge2, katanaCharge3, t);
            }
            else if (effectiveCharge >= 1f)
            {
                float t = effectiveCharge - 1f;
                activeBodyColor = Color.Lerp(bodyCharge1, bodyCharge2, t);
                activeVisorColor = Color.Lerp(visorCharge1, visorCharge2, t);
                activeScarfColor = Color.Lerp(scarfCharge1, scarfCharge2, t);
                activeKatanaColor = Color.Lerp(katanaCharge1, katanaCharge2, t);
            }
            else
            {
                float t = effectiveCharge;
                activeBodyColor = Color.Lerp(bodyCharge0, bodyCharge1, t);
                activeVisorColor = Color.Lerp(visorCharge0, visorCharge1, t);
                activeScarfColor = Color.Lerp(scarfCharge0, scarfCharge1, t);
                activeKatanaColor = Color.Lerp(katanaCharge0, katanaCharge1, t);
            }

            RefreshColors();
        }

        public void OnDashChargeRecharged()
        {
            TriggerColorFlash(new Color(0.35f, 0.95f, 1f, 1f), 0.12f);
        }

        public void SetAlpha(float alpha)
        {
            currentAlpha = Mathf.Clamp01(alpha);
            RefreshColors();
        }

        public void ResetVisualState()
        {
            overrideFlashTimer = 0f;
            overrideFlashColor = Color.clear;
            attackSwingTimer = 0f;
            currentAlpha = 1f;
            squashStretch = Vector2.one;
            currentLeanZ = 0f;
            wasGrounded = true;

            activeBodyColor = bodyCharge3;
            activeVisorColor = visorCharge3;
            activeScarfColor = scarfCharge3;
            activeKatanaColor = katanaCharge3;

            RestoreKatanaIdle();
            if (visualRoot != null)
            {
                float facing = playerMovement != null && playerMovement.FacingDirection >= 0f ? 1f : -1f;
                visualRoot.localScale = new Vector3(facing, 1f, 1f);
                visualRoot.localRotation = Quaternion.identity;
            }

            RefreshColors();
        }

        private void RestoreKatanaIdle()
        {
            if (katanaTransform == null) return;
            katanaTransform.localPosition = katanaIdlePos;
            katanaTransform.localRotation = katanaIdleRot;
            katanaTransform.localScale = katanaIdleScale;
        }

        private void RefreshColors()
        {
            bool flashing = overrideFlashTimer > 0f && overrideFlashColor.a > 0.01f;

            Color bCol = flashing ? Color.Lerp(activeBodyColor, overrideFlashColor, 0.75f) : activeBodyColor;
            Color vCol = flashing ? Color.white : activeVisorColor;
            Color sCol = flashing ? Color.white : activeScarfColor;
            Color kCol = flashing || attackSwingTimer > 0f ? Color.white : activeKatanaColor;

            bCol.a = currentAlpha;
            vCol.a = currentAlpha;
            sCol.a = currentAlpha;
            kCol.a = currentAlpha;

            ApplyRendererColor(bodyRenderer, bCol);
            ApplyRendererColor(visorRenderer, vCol);
            ApplyRendererColor(scarfRenderer, sCol);
            ApplyRendererColor(katanaRenderer, kCol);
        }

        private void ApplyRendererColor(MeshRenderer renderer, Color color)
        {
            if (renderer == null) return;
            if (propBlock == null) propBlock = new MaterialPropertyBlock();

            renderer.GetPropertyBlock(propBlock);
            propBlock.SetColor(BaseColorProp, color);
            propBlock.SetColor(LegacyColorProp, color);
            renderer.SetPropertyBlock(propBlock);
        }
    }
}
