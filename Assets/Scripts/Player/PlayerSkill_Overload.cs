using UnityEngine;
using UnityEngine.InputSystem;
using CROW.CameraSystem;
using CROW.Combat;

namespace CROW.Player
{
    [RequireComponent(typeof(PlayerMovement), typeof(PlayerHealth))]
    public class PlayerSkill_Overload : MonoBehaviour
    {
        private const float PlayerCenterOffsetY = 0.65f;

        [Header("Overload Settings")]
        [SerializeField] private float overloadDuration = 5.0f;
        [SerializeField] private int remainingHealthAfterOverload = 1;
        [SerializeField] private float basePostOverloadDelay = 8.5f;
        [SerializeField] private float delayReductionPerSacrificedHp = 2.5f;
        [SerializeField] private float triggerHitStopDuration = 0.06f;

        [Header("Overload Effect Settings")]
        [SerializeField] private float minGhostInterval = 0.065f;
        [SerializeField] private float maxGhostInterval = 0.115f;
        [SerializeField] private float ghostLifetime = 0.16f;
        [SerializeField] private float minSparkInterval = 0.15f;
        [SerializeField] private float maxSparkInterval = 0.28f;

        public bool IsOverloaded { get; private set; }
        public float RemainingTime { get; private set; }
        public float CooldownRemaining { get; private set; }
        public float LastPenaltyDuration { get; private set; }
        public float OverloadDuration => overloadDuration;
        public float NormalizedRemaining => overloadDuration > 0f ? Mathf.Clamp01(RemainingTime / overloadDuration) : 0f;

        private PlayerMovement playerMovement;
        private PlayerHealth playerHealth;
        private PlayerDodge playerDodge;
        private PlayerVisualFeedback playerVisualFeedback;
        private PlayerSkill_DashSlash dashSkill;
        private SpriteRenderer playerSpriteRenderer;
        private Rigidbody2D rb;
        private CROW_Controls controls;

        private float ghostTimer;
        private float sparkTimer;
        private float pendingPostOverloadDelay;
        private bool wasCoolingDown;

        public static bool IsOverloadActiveOn(Transform root)
        {
            if (root == null) return false;
            PlayerSkill_Overload skill = root.GetComponent<PlayerSkill_Overload>();
            return skill != null && skill.IsOverloaded;
        }

        private void Awake()
        {
            EnsureReferences();
            controls = new CROW_Controls();
        }

        private void OnEnable()
        {
            EnsureReferences();
            if (controls == null) controls = new CROW_Controls();
            controls.Enable();
            controls.Newactionmap.Overload.performed -= OnOverloadPerformed;
            controls.Newactionmap.Overload.performed += OnOverloadPerformed;

            if (!IsOverloaded && playerVisualFeedback != null)
            {
                bool isCooling = CooldownRemaining > 0f;
                float denom = Mathf.Max(0.05f, LastPenaltyDuration);
                float cdProgress = isCooling ? 1f - Mathf.Clamp01(CooldownRemaining / denom) : 1f;
                playerVisualFeedback.SetOverloadCooldownAndReady(isCooling, cdProgress, CanActivateOverload());
            }
        }

        private void OnDisable()
        {
            if (controls != null)
            {
                controls.Newactionmap.Overload.performed -= OnOverloadPerformed;
                controls.Disable();
            }

            if (IsOverloaded)
            {
                EndOverload();
            }
        }

        private void OnDestroy()
        {
            controls?.Dispose();
        }

        private void EnsureReferences()
        {
            if (playerMovement == null) playerMovement = GetComponent<PlayerMovement>();
            if (playerHealth == null) playerHealth = GetComponent<PlayerHealth>();
            if (playerDodge == null) playerDodge = GetComponent<PlayerDodge>();
            if (playerVisualFeedback == null) playerVisualFeedback = GetComponent<PlayerVisualFeedback>();
            if (dashSkill == null) dashSkill = GetComponent<PlayerSkill_DashSlash>();
            if (rb == null) rb = GetComponent<Rigidbody2D>();
            if (playerSpriteRenderer == null)
            {
                playerSpriteRenderer = (playerVisualFeedback != null && playerVisualFeedback.PlayerSpriteRenderer != null)
                    ? playerVisualFeedback.PlayerSpriteRenderer
                    : GetComponentInChildren<SpriteRenderer>();
            }
        }

        private Color GetCurrentVisorAccent()
        {
            return playerVisualFeedback != null
                ? playerVisualFeedback.ActiveAccentColor
                : new Color(0.15f, 0.90f, 1f, 1f);
        }

        private void OnOverloadPerformed(InputAction.CallbackContext context)
        {
            TryActivateOverload();
        }

        public bool CanActivateOverload()
        {
            EnsureReferences();
            if (IsOverloaded || CooldownRemaining > 0f) return false;
            if (playerHealth == null || playerHealth.IsDead) return false;
            if (playerMovement != null && (playerMovement.IsInputBlocked || playerMovement.IsStunned || !playerMovement.CanMove))
            {
                return false;
            }
            return true;
        }

        public bool TryActivateOverload()
        {
            if (!CanActivateOverload())
            {
                return false;
            }

            int hpBefore = playerHealth.CurrentHealth;
            int targetHp = Mathf.Clamp(remainingHealthAfterOverload, 1, playerHealth.MaxHealth);
            int sacrificedHp = Mathf.Max(0, hpBefore - targetHp);
            pendingPostOverloadDelay = Mathf.Max(0f, basePostOverloadDelay - (sacrificedHp * delayReductionPerSacrificedHp));
            LastPenaltyDuration = pendingPostOverloadDelay;

            IsOverloaded = true;
            RemainingTime = overloadDuration;
            ghostTimer = 0f;
            sparkTimer = 0f;
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.OverloadActivate, 0.96f, 0.97f, 1.03f, 0.1f, respectSlowMoPitch: false);

            // 체력 1칸만 남기고 과부하 돌입 (차감된 체력에 비례해 종료 후 회복 대기/재사용 쿨타임 결정)
            playerHealth.ConsumeHealthForOverload(remainingHealthAfterOverload, pendingPostOverloadDelay);

            if (TimeController.Instance != null)
            {
                TimeController.Instance.DoHitStop(triggerHitStopDuration, 0.08f);
            }
            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.Shake(0.24f, 0.14f);
            }

            Color accent = GetCurrentVisorAccent();
            Vector2 centerPos = (Vector2)transform.position + Vector2.up * PlayerCenterOffsetY;
            Hitbox.SpawnSparkEffect(centerPos, accent, 1.15f, 0.22f, SparkKind.Skill);
            Hitbox.SpawnSparkEffect(centerPos + new Vector2(0.12f, 0.15f), Color.Lerp(accent, Color.white, 0.55f), 0.78f, 0.18f, SparkKind.Skill);

            if (playerVisualFeedback != null)
            {
                playerVisualFeedback.TriggerColorFlash(Color.Lerp(accent, Color.white, 0.5f), 0.14f);
                playerVisualFeedback.SetOverloadVisualProgress(true, 1f, RemainingTime);
            }

            Debug.Log($"[PlayerSkill_Overload] 과부하 발동 ({overloadDuration:F1}초 / 소모 체력: {sacrificedHp} / 종료 후 회복대기·쿨타임: {pendingPostOverloadDelay:F1}초)");
            return true;
        }

        private void Update()
        {
            if (!IsOverloaded)
            {
                if (CooldownRemaining > 0f)
                {
                    wasCoolingDown = true;
                    CooldownRemaining = Mathf.Max(0f, CooldownRemaining - Time.deltaTime);
                    float denom = Mathf.Max(0.05f, LastPenaltyDuration);
                    float cdProgress = 1f - Mathf.Clamp01(CooldownRemaining / denom);

                    if (CooldownRemaining <= 0f)
                    {
                        OnOverloadCooldownComplete();
                    }
                    else if (playerVisualFeedback != null)
                    {
                        playerVisualFeedback.SetOverloadCooldownAndReady(true, cdProgress, false);
                    }
                }
                else
                {
                    if (wasCoolingDown)
                    {
                        OnOverloadCooldownComplete();
                    }
                    else if (playerVisualFeedback != null)
                    {
                        playerVisualFeedback.SetOverloadCooldownAndReady(false, 1f, CanActivateOverload());
                    }
                }
                return;
            }

            if (playerHealth == null || playerHealth.IsDead)
            {
                EndOverload();
                return;
            }

            float dt = Time.deltaTime;
            RemainingTime -= dt;

            if (RemainingTime <= 0f)
            {
                Color endAccent = GetCurrentVisorAccent();
                Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * PlayerCenterOffsetY, endAccent, 0.72f, 0.16f, SparkKind.Skill);
                EndOverload();
                return;
            }

            float ratio = NormalizedRemaining;
            Color accent = GetCurrentVisorAccent();

            if (playerVisualFeedback != null)
            {
                playerVisualFeedback.SetOverloadVisualProgress(true, ratio, RemainingTime);
            }

            // 1. Overdrive movement afterimage trail (pixel-matched sprites tinted with current visor color)
            bool isDodging = playerDodge != null && playerDodge.IsDodging;
            bool isDashFrame = dashSkill != null && dashSkill.LastExecuteFrame == Time.frameCount;
            if (!isDodging && !isDashFrame && rb != null && rb.linearVelocity.magnitude >= 2.0f && playerSpriteRenderer != null && playerSpriteRenderer.sprite != null)
            {
                ghostTimer += dt;
                float targetInterval = Mathf.Lerp(maxGhostInterval, minGhostInterval, ratio);
                if (ghostTimer >= targetInterval)
                {
                    ghostTimer -= targetInterval;
                    float ghostAlpha = Mathf.Lerp(0.16f, 0.36f, ratio);
                    Color silTint = Color.Lerp(accent, Color.white, 0.25f);
                    DodgeGhostFadeVfx.SpawnSprite(playerSpriteRenderer, accent, silTint, ghostAlpha, ghostLifetime);
                }
            }
            else
            {
                ghostTimer = 0f;
            }

            // 2. Subtle pixel sparks discharging around the suit
            sparkTimer += dt;
            float sparkWait = Mathf.Lerp(maxSparkInterval, minSparkInterval, ratio);
            if (sparkTimer >= sparkWait)
            {
                sparkTimer -= sparkWait;
                Vector2 sparkPos = (Vector2)transform.position + new Vector2(Random.Range(-0.34f, 0.34f), Random.Range(0.20f, 1.18f));
                Color sparkCol = Color.Lerp(accent, Color.white, Random.Range(0.15f, 0.55f));
                Hitbox.SpawnSparkEffect(sparkPos, sparkCol, Mathf.Lerp(0.28f, 0.46f, ratio), 0.14f, SparkKind.Skill);
            }
        }

        public void EndOverload()
        {
            if (!IsOverloaded && RemainingTime <= 0f) return;

            IsOverloaded = false;
            RemainingTime = 0f;
            CooldownRemaining = pendingPostOverloadDelay;
            wasCoolingDown = CooldownRemaining > 0f;
            ghostTimer = 0f;
            sparkTimer = 0f;

            if (playerVisualFeedback != null)
            {
                playerVisualFeedback.SetOverloadVisualProgress(false, 0f, 0f);
                if (wasCoolingDown)
                {
                    playerVisualFeedback.SetOverloadCooldownAndReady(true, 0f, false);
                }
                else
                {
                    playerVisualFeedback.SetOverloadCooldownAndReady(false, 1f, CanActivateOverload());
                }
            }

            Debug.Log($"[PlayerSkill_Overload] 과부하 지속시간 종료 (회복 대기·재사용 쿨타임 {CooldownRemaining:F1}초 시작).");
        }

        private void OnOverloadCooldownComplete()
        {
            wasCoolingDown = false;
            Color accent = GetCurrentVisorAccent();
            Vector2 centerPos = (Vector2)transform.position + Vector2.up * PlayerCenterOffsetY;

            // 쿨타임 완료 & 다시 과부하 사용 가능 순간 시각 효과 (도트 외곽 섬광 + 스파크 버스트)
            Hitbox.SpawnSparkEffect(centerPos, accent, 0.95f, 0.20f, SparkKind.Skill);
            Hitbox.SpawnSparkEffect(centerPos + new Vector2(0f, 0.12f), Color.Lerp(accent, Color.white, 0.65f), 0.62f, 0.16f, SparkKind.Skill);

            if (playerVisualFeedback != null)
            {
                playerVisualFeedback.SetOverloadCooldownAndReady(false, 1f, true);
                playerVisualFeedback.TriggerOverloadReadyBurst();
            }

            Debug.Log("[PlayerSkill_Overload] 과부하 쿨타임 완료 — 다시 사용 가능!");
        }

        public void ResetSkillState()
        {
            IsOverloaded = false;
            RemainingTime = 0f;
            CooldownRemaining = 0f;
            LastPenaltyDuration = 0f;
            pendingPostOverloadDelay = 0f;
            wasCoolingDown = false;
            ghostTimer = 0f;
            sparkTimer = 0f;

            if (playerVisualFeedback != null)
            {
                playerVisualFeedback.SetOverloadVisualProgress(false, 0f, 0f);
                playerVisualFeedback.SetOverloadCooldownAndReady(false, 1f, true);
            }
        }
    }
}
