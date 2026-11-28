using UnityEngine;

namespace CROW.Player
{
    [RequireComponent(typeof(PlayerMovement), typeof(Rigidbody2D))]
    public class PlayerVisualFeedback : MonoBehaviour
    {
        [Header("Part References")]
        [SerializeField] private SpriteRenderer playerSpriteRenderer;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private MeshRenderer bodyRenderer;
        [SerializeField] private MeshRenderer visorRenderer;
        [SerializeField] private Transform scarfTransform;
        [SerializeField] private MeshRenderer scarfRenderer;
        [SerializeField] private Transform katanaTransform;
        [SerializeField] private MeshRenderer katanaRenderer;
        [SerializeField] private TrailRenderer bladeTrailRenderer;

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
        [SerializeField] private float slashLeanAngle = 28f;
        [SerializeField] private float squashReturnSpeed = 13f;
        [SerializeField] private float attackSwingDuration = 0.22f;

        private PlayerMovement playerMovement;
        private PlayerDodge playerDodge;
        private Rigidbody2D rb;
        private MaterialPropertyBlock propBlock;
        private SpriteRenderer slashVfxSpriteRenderer;
        private SpriteRenderer echoSlashVfxSpriteRenderer;

        private Vector3 katanaIdlePos = new Vector3(0.06f, -0.08f, -0.08f);
        private Quaternion katanaIdleRot = Quaternion.Euler(0f, 0f, -20f);
        private Vector3 katanaIdleScale = new Vector3(0.62f, 0.08f, 1f);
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

        // 공격 모션 전용 변수 (콤보 연계 및 호 궤적 트윈)
        private int attackComboIndex;
        private bool isAirSlash;
        private float localAimAngle;
        private float swingSign = 1f;
        private Vector3 slashFinishPos;
        private Quaternion slashFinishRot;
        private Vector3 slashFinishScale;

        private Color activeBodyColor = new Color(0.11f, 0.15f, 0.26f, 1f);
        private Color activeVisorColor = new Color(0.15f, 0.90f, 1f, 1f);
        private Color activeScarfColor = new Color(0.05f, 0.90f, 1f, 1f);
        private Color activeKatanaColor = new Color(0.88f, 0.95f, 1f, 1f);
        private bool isOverloadVisualActive;
        private float overloadNormalizedRemaining;
        private float overloadRemainingTime;
        private bool isOverloadCooling;
        private float overloadCooldownProgress = 1f;
        private bool isOverloadReady = true;
        private float overloadReadyFlashTimer;
        private Color overloadAccentColor = new Color(0.15f, 0.90f, 1.0f, 1f);

        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorProp = Shader.PropertyToID("_Color");
        private static readonly int AccentColorProp = Shader.PropertyToID("_AccentColor");
        private static readonly int FlashColorProp = Shader.PropertyToID("_FlashColor");
        private static readonly int OverloadGlowProp = Shader.PropertyToID("_OverloadGlow");
        private static readonly int ReadyRimProp = Shader.PropertyToID("_ReadyRim");
        private static readonly int CooldownDimProp = Shader.PropertyToID("_CooldownDim");

        public MeshRenderer BodyRenderer => bodyRenderer;
        public SpriteRenderer PlayerSpriteRenderer => playerSpriteRenderer;
        public Color ActiveAccentColor => activeVisorColor;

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
            if (playerSpriteRenderer == null)
            {
                playerSpriteRenderer = GetComponent<SpriteRenderer>();
                if (playerSpriteRenderer == null) playerSpriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }

            if (slashVfxSpriteRenderer == null)
            {
                Transform vfxTr = transform.Find("SlashVfx");
                if (vfxTr != null) slashVfxSpriteRenderer = vfxTr.GetComponent<SpriteRenderer>();
            }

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

                if (katanaTransform != null)
                {
                    if (katanaRenderer == null)
                    {
                        katanaRenderer = katanaTransform.GetComponent<MeshRenderer>();
                    }

                    if (bladeTrailRenderer == null)
                    {
                        bladeTrailRenderer = katanaTransform.GetComponentInChildren<TrailRenderer>(true);
                    }
                }
            }
        }

        private void CacheRestingPose()
        {
            if (katanaTransform != null)
            {
                // 스케일이 0으로 유실되었을 경우 건강한 기본 카타나 프리셋 강제 복원
                if (katanaTransform.localScale.sqrMagnitude < 0.01f)
                {
                    katanaTransform.localPosition = new Vector3(0.06f, -0.08f, -0.08f);
                    katanaTransform.localRotation = Quaternion.Euler(0f, 0f, -20f);
                    katanaTransform.localScale = new Vector3(0.62f, 0.08f, 1f);
                }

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

            // 1. 점프 이륙 Stretch & 착지 Squash 감지 (공격 중에는 자체 공격 스쿼시 우선)
            if (attackSwingTimer <= 0f)
            {
                if (wasGrounded && !grounded && vel.y > 5f)
                {
                    squashStretch = new Vector2(0.86f, 1.15f);
                }
                else if (!wasGrounded && grounded)
                {
                    squashStretch = new Vector2(1.16f, 0.86f);
                }
                squashStretch = Vector2.Lerp(squashStretch, Vector2.one, dt * squashReturnSpeed);
            }
            wasGrounded = grounded;

            // 2. 좌우 Flip + Squash & Stretch 결합
            visualRoot.localScale = new Vector3(facing * squashStretch.x, squashStretch.y, 1f);

            // 3. 이동 / 회피 / 경직 / 공격 기울기(Lean) 및 공중 회전 제어
            float targetLeanZ = 0f;
            float airSpinAngle = 0f;

            if (playerMovement.IsStaggered)
            {
                targetLeanZ = Mathf.Sin(Time.time * 55f) * 5f;
            }
            else if (playerDodge != null && playerDodge.IsDodging)
            {
                targetLeanZ = -facing * dodgeLeanAngle;
            }
            else if (attackSwingTimer > 0f)
            {
                // [역동적 절차적 베기 모션]
                float p = 1f - Mathf.Clamp01(attackSwingTimer / Mathf.Max(0.04f, attackSwingDuration));

                if (p < 0.18f)
                {
                    // Phase 1: 발도 준비 (Anticipation) - 몸통을 뒤로 젖히며 힘을 축적
                    float t = p / 0.18f;
                    targetLeanZ = +facing * (10f * t);
                    squashStretch = Vector2.Lerp(Vector2.one, new Vector2(0.92f, 1.10f), t);
                }
                else if (p < 0.58f)
                {
                    // Phase 2: 초고속 참격 (Slash Arc) - 몸통을 깊숙이 앞으로 숙이며 강하게 비틀림
                    float t = (p - 0.18f) / 0.40f;
                    targetLeanZ = -facing * slashLeanAngle;
                    squashStretch = new Vector2(1.28f, 0.80f);

                    if (isAirSlash)
                    {
                        // 공중 베기 시 360도 공중 회전 베기 (Somersault Spin)
                        airSpinAngle = -facing * (360f * t);
                    }
                }
                else
                {
                    // Phase 3: 참격 후속 자세 및 부드러운 수납 (Recovery & Sheathe)
                    float t = (p - 0.58f) / 0.42f;
                    targetLeanZ = -facing * Mathf.Lerp(slashLeanAngle, 0f, t);
                    squashStretch = Vector2.Lerp(squashStretch, Vector2.one, dt * 14f);

                    if (isAirSlash)
                    {
                        airSpinAngle = -facing * 360f;
                    }
                }
            }
            else if (grounded && Mathf.Abs(vel.x) > 0.5f)
            {
                targetLeanZ = -Mathf.Sign(vel.x) * runLeanAngle;
            }

            currentLeanZ = Mathf.Lerp(currentLeanZ, targetLeanZ, dt * 24f);
            visualRoot.localRotation = Quaternion.Euler(0f, 0f, currentLeanZ + airSpinAngle);

            // 4. 머플러(CrowScarf) 바람 및 참격 가속 반응 휘날림
            if (scarfTransform != null)
            {
                float speedFactor = Mathf.Clamp01(vel.magnitude / 10f);
                float wave = Mathf.Sin(Time.time * (8f + speedFactor * 14f)) * (4f + speedFactor * 8f);
                float airLift = Mathf.Clamp(-vel.y * 2.2f, -22f, 28f);

                if (attackSwingTimer > 0f)
                {
                    // 참격 시 검풍에 의해 스카프가 격렬하게 뒤로 흩날림
                    float slashWhip = -facing * 35f;
                    scarfTransform.localPosition = scarfIdlePos;
                    scarfTransform.localRotation = scarfIdleRot * Quaternion.Euler(0f, 0f, wave + airLift + slashWhip);
                }
                else
                {
                    scarfTransform.localPosition = scarfIdlePos;
                    scarfTransform.localRotation = scarfIdleRot * Quaternion.Euler(0f, 0f, wave + airLift);
                }
            }

            // 5. 카타나 발도 / 180도 부채꼴 호(Arc) 궤적 참격 / 납도 트위닝
            if (attackSwingTimer > 0f)
            {
                attackSwingTimer -= dt;
                float p = 1f - Mathf.Clamp01(attackSwingTimer / Mathf.Max(0.04f, attackSwingDuration));

                if (katanaTransform != null)
                {
                    if (p < 0.18f)
                    {
                        // [Phase 1: 발도 준비 (~0.04초)] 허리 뒤춤으로 칼을 당기며 축적
                        float t = p / 0.18f;
                        Vector3 chamberPos = katanaIdlePos + new Vector3(-0.14f, swingSign * 0.12f, 0f);
                        Quaternion chamberRot = katanaIdleRot * Quaternion.Euler(0f, 0f, swingSign * 35f);

                        katanaTransform.localPosition = Vector3.Lerp(katanaIdlePos, chamberPos, t);
                        katanaTransform.localRotation = Quaternion.Slerp(katanaIdleRot, chamberRot, t);
                        katanaTransform.localScale = katanaIdleScale;

                        if (bladeTrailRenderer != null) bladeTrailRenderer.emitting = false;
                    }
                    else if (p < 0.58f)
                    {
                        // [Phase 2: 150도 초고속 호(Arc) 참격 (~0.09초)]
                        float t = (p - 0.18f) / 0.40f;
                        // 폭발적인 릴리즈 커브 (Cubic Ease Out)
                        float tEase = 1f - Mathf.Pow(1f - t, 3f);

                        float startOffset = swingSign * 75f;
                        float endOffset = -swingSign * 70f;
                        float currentArcAngle = localAimAngle + Mathf.Lerp(startOffset, endOffset, tEase);

                        // 반경 팽창 (호의 중심에서 최대 0.72m까지 뻗어나감)
                        float radius = Mathf.Lerp(0.32f, 0.72f, Mathf.Sin(t * Mathf.PI));
                        float radRad = currentArcAngle * Mathf.Deg2Rad;
                        Vector3 arcPos = new Vector3(Mathf.Cos(radRad) * radius, Mathf.Sin(radRad) * radius + 0.05f, katanaIdlePos.z);

                        // 칼날이 원호의 접선(Tangent) 방향을 베며 회전
                        float bladeTangentAngle = currentArcAngle + (swingSign > 0f ? -90f : 90f);
                        Quaternion arcRot = Quaternion.Euler(0f, 0f, bladeTangentAngle);

                        // 애니메이션 검기 스미어(Smear) 스케일 팽창
                        Vector3 arcScale = Vector3.Lerp(
                            katanaIdleScale,
                            new Vector3(katanaIdleScale.x * 1.55f, katanaIdleScale.y * 1.45f, 1f),
                            Mathf.Sin(t * Mathf.PI)
                        );

                        katanaTransform.localPosition = arcPos;
                        katanaTransform.localRotation = arcRot;
                        katanaTransform.localScale = arcScale;

                        // 피니시 포즈 캐시
                        slashFinishPos = arcPos;
                        slashFinishRot = arcRot;
                        slashFinishScale = arcScale;

                        if (bladeTrailRenderer != null) bladeTrailRenderer.emitting = true;
                    }
                    else
                    {
                        // [Phase 3: 피니시 자세 홀드 & 부드러운 납도 (~0.09초)]
                        float t = (p - 0.58f) / 0.42f;

                        if (bladeTrailRenderer != null) bladeTrailRenderer.emitting = false;

                        if (t < 0.25f)
                        {
                            // 0.02초간 카타나를 베고 난 피니시 자세 고정 (타격감 홀드)
                            katanaTransform.localPosition = slashFinishPos;
                            katanaTransform.localRotation = slashFinishRot;
                            katanaTransform.localScale = slashFinishScale;
                        }
                        else
                        {
                            // 이후 허리 뒤춤으로 스무스하게 수납
                            float tSheathe = (t - 0.25f) / 0.75f;
                            tSheathe = tSheathe * tSheathe * (3f - 2f * tSheathe); // SmoothStep

                            katanaTransform.localPosition = Vector3.Lerp(slashFinishPos, katanaIdlePos, tSheathe);
                            katanaTransform.localRotation = Quaternion.Slerp(slashFinishRot, katanaIdleRot, tSheathe);
                            katanaTransform.localScale = Vector3.Lerp(slashFinishScale, katanaIdleScale, tSheathe);
                        }
                    }
                }

                if (attackSwingTimer <= 0f)
                {
                    RestoreKatanaIdle();
                    isAirSlash = false;
                    if (bladeTrailRenderer != null) bladeTrailRenderer.emitting = false;
                }
            }

            // 6. 플래시 타이머 갱신
            if (overloadReadyFlashTimer > 0f)
            {
                overloadReadyFlashTimer = Mathf.Max(0f, overloadReadyFlashTimer - dt);
            }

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

        public void PlayAttackSlash(Vector2 worldAimDir, bool isGrounded = true)
        {
            float facing = playerMovement != null && playerMovement.FacingDirection >= 0f ? 1f : -1f;

            // 캐릭터 기준 전방(+X) 로컬 조준 각도 계산
            float localDirX = Mathf.Abs(worldAimDir.x) > 0.05f ? Mathf.Abs(worldAimDir.x) : 0.25f;
            float localDirY = worldAimDir.y;
            lastLocalSlashDir = new Vector2(localDirX, localDirY).normalized;
            localAimAngle = Mathf.Atan2(localDirY, localDirX) * Mathf.Rad2Deg;
            localAimAngle = Mathf.Clamp(localAimAngle, -60f, 60f);

            isAirSlash = !isGrounded;

            // 콤보 인덱스에 따라 1타(내려베기: +1)와 2타(올려베기: -1) 교차
            swingSign = (attackComboIndex % 2 == 0) ? 1f : -1f;
            attackComboIndex++;

            attackSwingTimer = attackSwingDuration;
            // Preserve the active DashSlash charge color on sprite/VFX instead of washing out with cyan flash
            if (playerSpriteRenderer == null)
            {
                TriggerColorFlash(Color.Lerp(activeVisorColor, Color.white, 0.45f), 0.08f);
            }
            else
            {
                RefreshColors();
            }

            if (bladeTrailRenderer != null)
            {
                bladeTrailRenderer.Clear();
                bladeTrailRenderer.emitting = true;
            }
        }

        public void RegisterSlashVfxRenderer(SpriteRenderer vfxRenderer)
        {
            slashVfxSpriteRenderer = vfxRenderer;
            RefreshColors();
        }

        public void RegisterEchoSlashVfxRenderer(SpriteRenderer echoVfxRenderer)
        {
            echoSlashVfxSpriteRenderer = echoVfxRenderer;
            RefreshColors();
        }

        public void TriggerColorFlash(Color flashColor, float duration)
        {
            overrideFlashColor = flashColor;
            overrideFlashTimer = Mathf.Max(overrideFlashTimer, duration);
            RefreshColors();
        }

        public void TriggerHurtPunch(float knockDirX, Color flashColor, float duration)
        {
            TriggerColorFlash(flashColor, duration);
            squashStretch = new Vector2(0.75f, 1.26f);
            currentLeanZ = -Mathf.Sign(Mathf.Abs(knockDirX) > 0.01f ? knockDirX : 1f) * 16f;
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

        public void SetOverloadVisualActive(bool active, Color accentColor)
        {
            isOverloadVisualActive = active;
            overloadNormalizedRemaining = active ? 1f : 0f;
            overloadRemainingTime = active ? 5f : 0f;
            if (active && accentColor.a > 0.01f)
            {
                overloadAccentColor = accentColor;
            }
            RefreshColors();
        }

        public void SetOverloadVisualProgress(bool active, float normalizedRemaining, float remainingTime)
        {
            isOverloadVisualActive = active;
            overloadNormalizedRemaining = active ? Mathf.Clamp01(normalizedRemaining) : 0f;
            overloadRemainingTime = active ? Mathf.Max(0f, remainingTime) : 0f;
            if (active)
            {
                isOverloadCooling = false;
                isOverloadReady = false;
                overloadReadyFlashTimer = 0f;
            }
            RefreshColors();
        }

        public void SetOverloadCooldownAndReady(bool cooling, float cooldownProgress, bool ready)
        {
            isOverloadCooling = cooling;
            overloadCooldownProgress = Mathf.Clamp01(cooldownProgress);
            isOverloadReady = !cooling && ready;
            RefreshColors();
        }

        public void TriggerOverloadReadyBurst()
        {
            isOverloadCooling = false;
            isOverloadReady = true;
            overloadReadyFlashTimer = 0.36f;
            Color readyFlash = Color.Lerp(activeVisorColor, Color.white, 0.55f);
            TriggerColorFlash(readyFlash, 0.16f);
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
            isAirSlash = false;
            attackComboIndex = 0;
            isOverloadVisualActive = false;
            overloadNormalizedRemaining = 0f;
            overloadRemainingTime = 0f;
            isOverloadCooling = false;
            overloadCooldownProgress = 1f;
            isOverloadReady = true;
            overloadReadyFlashTimer = 0f;
            isOverloadVisualActive = false;

            if (bladeTrailRenderer != null)
            {
                bladeTrailRenderer.Clear();
                bladeTrailRenderer.emitting = false;
            }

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

            Color baseB = activeBodyColor;
            Color baseV = activeVisorColor;
            Color baseS = activeScarfColor;
            Color baseK = activeKatanaColor;

            // 과부하 중에도 돌진 스택 색상(시안/보라/주황/빨강)을 유지하고 주변 기계적 오오라로만 상태를 표시
            Color bCol = flashing ? Color.Lerp(baseB, overrideFlashColor, 0.75f) : baseB;
            Color vCol = flashing ? Color.white : baseV;
            Color sCol = flashing ? Color.white : baseS;
            Color kCol = flashing || attackSwingTimer > 0f ? Color.white : baseK;

            bCol.a = currentAlpha;
            vCol.a = currentAlpha;
            sCol.a = currentAlpha;
            kCol.a = currentAlpha;

            ApplyRendererColor(bodyRenderer, bCol);
            ApplyRendererColor(visorRenderer, vCol);
            ApplyRendererColor(scarfRenderer, sCol);
            ApplyRendererColor(katanaRenderer, kCol);

            ApplySpriteAccentColor(vCol, flashing ? overrideFlashColor : Color.clear);
        }

        private float GetEffectiveOverloadGlow()
        {
            if (!isOverloadVisualActive) return 0f;

            float baseGlow = Mathf.Lerp(0.32f, 1.0f, overloadNormalizedRemaining);
            // Final ~1.2s warning blink (diegetic expiration cue)
            if (overloadRemainingTime <= 1.2f && Application.isPlaying)
            {
                float blink = Mathf.Sin(Time.unscaledTime * 36f) >= -0.1f ? 1f : 0.18f;
                return baseGlow * blink;
            }
            return baseGlow;
        }

        private float GetEffectiveReadyRim()
        {
            if (isOverloadVisualActive || isOverloadCooling || !isOverloadReady) return 0f;

            float breath = Application.isPlaying ? (Mathf.Sin(Time.time * 3.2f) + 1f) * 0.5f : 0.5f;
            float baseRim = Mathf.Lerp(0.14f, 0.28f, breath);
            if (overloadReadyFlashTimer > 0f)
            {
                float burst = Mathf.Clamp01(overloadReadyFlashTimer / 0.36f);
                return Mathf.Max(baseRim, Mathf.Lerp(baseRim, 0.96f, burst));
            }
            return baseRim;
        }

        private float GetEffectiveCooldownDim()
        {
            if (isOverloadVisualActive || !isOverloadCooling) return 0f;

            // Dim visor/blade strongly right after Overload ends, then pulse upward as cooldown nears completion
            float baseDim = Mathf.Lerp(0.82f, 0.20f, overloadCooldownProgress);
            float pulseSpeed = Mathf.Lerp(5.5f, 12.0f, overloadCooldownProgress);
            float pulse = Application.isPlaying ? (Mathf.Sin(Time.time * pulseSpeed) + 1f) * 0.5f : 0.5f;
            return Mathf.Clamp01(baseDim * Mathf.Lerp(0.70f, 1.0f, 1f - pulse * 0.55f));
        }

        private void ApplySpriteAccentColor(Color accentColor, Color flashColor)
        {
            if (propBlock == null) propBlock = new MaterialPropertyBlock();

            // Convert sRGB palette colors to Linear for MaterialPropertyBlock in Linear color space
            Color linearAccent = new Color(accentColor.r, accentColor.g, accentColor.b, 1f).linear;
            Color linearFlash = Color.clear;
            if (flashColor.a > 0.01f)
            {
                Color linRgb = flashColor.linear;
                linearFlash = new Color(linRgb.r, linRgb.g, linRgb.b, 0.70f);
            }

            float overloadGlow = GetEffectiveOverloadGlow();
            float readyRim = GetEffectiveReadyRim();
            float cooldownDim = GetEffectiveCooldownDim();
            ApplyAccentToSpriteRenderer(playerSpriteRenderer, linearAccent, linearFlash, overloadGlow, readyRim, cooldownDim);
            ApplyAccentToSpriteRenderer(slashVfxSpriteRenderer, linearAccent, linearFlash, overloadGlow * 0.90f, 0f, 0f);
            if (echoSlashVfxSpriteRenderer != null)
            {
                Color echoFlash = new Color(linearAccent.r, linearAccent.g, linearAccent.b, 0.35f * Mathf.Clamp01(overloadGlow));
                ApplyAccentToSpriteRenderer(echoSlashVfxSpriteRenderer, linearAccent, echoFlash, overloadGlow, 0f, 0f, preserveAlpha: true);
            }
        }

        private void ApplyAccentToSpriteRenderer(SpriteRenderer target, Color linearAccent, Color linearFlash, float overloadGlow, float readyRim, float cooldownDim, bool preserveAlpha = false)
        {
            if (target == null) return;

            if (!preserveAlpha)
            {
                Color c = target.color;
                if (!Mathf.Approximately(c.a, currentAlpha))
                {
                    target.color = new Color(1f, 1f, 1f, currentAlpha);
                }
            }

            target.GetPropertyBlock(propBlock);
            propBlock.SetColor(AccentColorProp, linearAccent);
            propBlock.SetColor(FlashColorProp, linearFlash);
            propBlock.SetFloat(OverloadGlowProp, overloadGlow);
            propBlock.SetFloat(ReadyRimProp, readyRim);
            propBlock.SetFloat(CooldownDimProp, cooldownDim);
            target.SetPropertyBlock(propBlock);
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
