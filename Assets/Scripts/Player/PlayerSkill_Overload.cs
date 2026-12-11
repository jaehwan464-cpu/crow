using UnityEngine;
using UnityEngine.InputSystem;
using CROW.CameraSystem;
using CROW.Combat;
using CROW.Enemy;

namespace CROW.Player
{
    [RequireComponent(typeof(PlayerMovement), typeof(PlayerHealth))]
    public class PlayerSkill_Overload : MonoBehaviour
    {
        private const float PlayerCenterOffsetY = 0.65f;

        [Header("Overload Settings")]
        [SerializeField] private float overloadDuration = 5.0f;
        [SerializeField] private float baseAutoRecoveryDelay = 3.5f;
        [SerializeField] private float unpaidHpPenaltyPerPoint = 2.5f;
        [SerializeField] private float triggerHitStopDuration = 0.06f;

        [Header("Overload Gauge & Cooldown Settings")]
        [SerializeField] private float maxGauge = 100f;
        [SerializeField] private float gaugePerHit = 10f;
        [SerializeField] private float gaugePerParry = 12f;
        [SerializeField] private int maxConsecutiveUses = 2;
        [SerializeField] private float consecutiveStreakResetDelay = 14.0f;
        [SerializeField] private float overheatCooldownDuration = 16.0f;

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
        public float CurrentGauge { get; private set; }
        public int ConsecutiveUses { get; private set; }
        public int MaxConsecutiveUses => maxConsecutiveUses;
        public float MaxGauge => maxGauge;
        public float GaugeNormalized => maxGauge > 0f ? Mathf.Clamp01(CurrentGauge / maxGauge) : 0f;
        public bool IsFreeActivationReady => CurrentGauge >= maxGauge - 0.001f;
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
        private float streakResetTimer;
        private bool wasCoolingDown;
        private float checkpointGauge;

        private static bool hasPendingSceneCarryOver;
        private static float pendingCarryOverGauge;

        public static void PrepareSceneCarryOverForNextStage()
        {
            var skill = Object.FindFirstObjectByType<PlayerSkill_Overload>();
            pendingCarryOverGauge = skill != null ? Mathf.Clamp(skill.CurrentGauge, 0f, skill.maxGauge) : 0f;
            hasPendingSceneCarryOver = true;
        }

        public static void ClearSceneCarryOver()
        {
            hasPendingSceneCarryOver = false;
            pendingCarryOverGauge = 0f;
        }

        public void CaptureCheckpointGauge()
        {
            checkpointGauge = Mathf.Clamp(CurrentGauge, 0f, maxGauge);
        }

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

            if (hasPendingSceneCarryOver)
            {
                CurrentGauge = Mathf.Clamp(pendingCarryOverGauge, 0f, maxGauge);
                checkpointGauge = CurrentGauge;
                hasPendingSceneCarryOver = false;
                pendingCarryOverGauge = 0f;
            }
            else
            {
                CurrentGauge = 0f;
                checkpointGauge = 0f;
            }
        }

        private void OnEnable()
        {
            EnsureReferences();
            if (controls == null) controls = new CROW_Controls();
            controls.Enable();
            controls.Newactionmap.Overload.performed -= OnOverloadPerformed;
            controls.Newactionmap.Overload.performed += OnOverloadPerformed;

            Hitbox.OnPlayerHitEnemyGlobal -= HandlePlayerHitEnemyGlobal;
            Hitbox.OnPlayerHitEnemyGlobal += HandlePlayerHitEnemyGlobal;
            Hitbox.OnPlayerParryGlobal -= HandlePlayerParryGlobal;
            Hitbox.OnPlayerParryGlobal += HandlePlayerParryGlobal;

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
            Hitbox.OnPlayerHitEnemyGlobal -= HandlePlayerHitEnemyGlobal;
            Hitbox.OnPlayerParryGlobal -= HandlePlayerParryGlobal;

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

        private void HandlePlayerHitEnemyGlobal()
        {
            AddGauge(gaugePerHit);
        }

        private void HandlePlayerParryGlobal()
        {
            AddGauge(gaugePerParry);
        }

        public void AddGauge(float amount)
        {
            if (!isActiveAndEnabled || IsOverloaded || amount <= 0f) return;
            if (playerHealth != null && playerHealth.IsDead) return;
            CurrentGauge = Mathf.Clamp(CurrentGauge + amount, 0f, maxGauge);
        }

        public int GetPlannedHealthCost()
        {
            if (CurrentGauge >= maxGauge - 0.001f) return 0;
            return CurrentGauge >= maxGauge * 0.5f ? 1 : 2;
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
            if (ConsecutiveUses >= maxConsecutiveUses) return false;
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

            float gaugeAtActivation = CurrentGauge;
            bool isFree = gaugeAtActivation >= maxGauge - 0.001f;
            int hpBefore = playerHealth.CurrentHealth;
            int desiredHpCost = 0;
            int targetHp = hpBefore;
            int actualPaidHp = 0;
            int unpaidHp = 0;
            float postRecoveryDelay = -1f;

            if (!isFree)
            {
                float halfGauge = maxGauge * 0.5f;
                if (gaugeAtActivation >= halfGauge)
                {
                    desiredHpCost = 1;
                    targetHp = Mathf.Max(1, hpBefore - 1);
                    actualPaidHp = Mathf.Max(0, hpBefore - targetHp);
                    unpaidHp = Mathf.Max(0, desiredHpCost - actualPaidHp);

                    // 50% ~ 99.9%: 부족 비율에 따라 세밀하게 회복 지연 (기본 3.5s + 2.0~4.5s + 미지불 1당 2.5s)
                    float deficitRatio = Mathf.Clamp01((maxGauge - gaugeAtActivation) / Mathf.Max(1f, halfGauge));
                    postRecoveryDelay = baseAutoRecoveryDelay + Mathf.Lerp(2.0f, 4.5f, deficitRatio) + (unpaidHp * unpaidHpPenaltyPerPoint);
                }
                else
                {
                    desiredHpCost = 2;
                    targetHp = Mathf.Max(1, hpBefore - 2);
                    actualPaidHp = Mathf.Max(0, hpBefore - targetHp);
                    unpaidHp = Mathf.Max(0, desiredHpCost - actualPaidHp);

                    // 0% ~ 49.9%: 부족 비율에 따라 세밀하게 회복 지연 (기본 3.5s + 5.0~8.5s + 미지불 1당 2.5s)
                    float deficitRatio = Mathf.Clamp01((halfGauge - gaugeAtActivation) / Mathf.Max(1f, halfGauge));
                    postRecoveryDelay = baseAutoRecoveryDelay + Mathf.Lerp(5.0f, 8.5f, deficitRatio) + (unpaidHp * unpaidHpPenaltyPerPoint);
                }
            }

            CurrentGauge = 0f;
            ConsecutiveUses = Mathf.Min(maxConsecutiveUses, ConsecutiveUses + 1);
            streakResetTimer = 0f;

            IsOverloaded = true;
            RemainingTime = overloadDuration;
            ghostTimer = 0f;
            sparkTimer = 0f;
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.OverloadActivate, 0.96f, 0.97f, 1.03f, 0.1f, respectSlowMoPitch: false);

            // 완충(100%) 시 체력·회복 페널티 없음 / 미완충 시 부족분만큼 체력 소모 및 세분화된 회복 지연 부여 (최소 체력 1 유지 A안)
            playerHealth.ConsumeHealthForOverload(targetHp, postRecoveryDelay);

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

            Debug.Log($"[PlayerSkill_Overload] 과부하 발동 ({ConsecutiveUses}/{maxConsecutiveUses}연속 | 게이지: {gaugeAtActivation:F0}% | 소모체력: {actualPaidHp}/{desiredHpCost} | 회복대기: {(postRecoveryDelay >= 0f ? $"{postRecoveryDelay:F1}s" : "기본")})");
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
                    if (ConsecutiveUses > 0 && streakResetTimer > 0f)
                    {
                        streakResetTimer = Mathf.Max(0f, streakResetTimer - Time.deltaTime);
                        if (streakResetTimer <= 0f)
                        {
                            ConsecutiveUses = 0;
                        }
                    }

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
            ghostTimer = 0f;
            sparkTimer = 0f;

            if (ConsecutiveUses >= maxConsecutiveUses)
            {
                CooldownRemaining = overheatCooldownDuration;
                LastPenaltyDuration = overheatCooldownDuration;
                ConsecutiveUses = 0;
                streakResetTimer = 0f;
                wasCoolingDown = CooldownRemaining > 0f;
            }
            else
            {
                CooldownRemaining = 0f;
                LastPenaltyDuration = 0f;
                streakResetTimer = ConsecutiveUses > 0 ? consecutiveStreakResetDelay : 0f;
                wasCoolingDown = false;
            }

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

            Debug.Log(wasCoolingDown
                ? $"[PlayerSkill_Overload] 2연속 과부하 종료 — 과열 쿨다운 {CooldownRemaining:F1}초 진입!"
                : $"[PlayerSkill_Overload] 과부하 종료 (연속 {ConsecutiveUses}/{maxConsecutiveUses}회 — 1회 추가 강제 발동 가능).");
        }

        private void OnOverloadCooldownComplete()
        {
            wasCoolingDown = false;
            ConsecutiveUses = 0;
            streakResetTimer = 0f;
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

            Debug.Log("[PlayerSkill_Overload] 과열 쿨다운 완료 — 과부하 다시 사용 가능!");
        }

        public void ResetSkillState(bool resetGaugeToZero = false)
        {
            IsOverloaded = false;
            RemainingTime = 0f;
            CooldownRemaining = 0f;
            LastPenaltyDuration = 0f;
            if (resetGaugeToZero)
            {
                checkpointGauge = 0f;
                CurrentGauge = 0f;
            }
            else
            {
                CurrentGauge = Mathf.Clamp(checkpointGauge, 0f, maxGauge);
            }
            ConsecutiveUses = 0;
            streakResetTimer = 0f;
            wasCoolingDown = false;
            ghostTimer = 0f;
            sparkTimer = 0f;

            if (playerVisualFeedback != null)
            {
                playerVisualFeedback.SetOverloadVisualProgress(false, 0f, 0f);
                playerVisualFeedback.SetOverloadCooldownAndReady(false, 1f, CanActivateOverload());
            }
        }
    }
}
