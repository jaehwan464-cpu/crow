using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CROW.CameraSystem;
using CROW.Combat;

namespace CROW.Player
{
    [RequireComponent(typeof(Rigidbody2D), typeof(PlayerMovement))]
    public class PlayerHealth : MonoBehaviour, IDamageable
    {
        [Header("Health Settings")]
        [SerializeField] private int maxHealth = 3;
        [SerializeField] private int currentHealth = 3;

        [Header("Auto-Recovery (SANABI Style)")]
        [SerializeField] private bool enableAutoRecovery = true;
        [SerializeField] private float autoRecoveryDelay = 3.5f;
        [SerializeField] private float autoRecoveryInterval = 1.0f;

        [Header("I-Frames & Feedback Settings")]
        [SerializeField] private float invulnerabilityDuration = 1.2f;
        [SerializeField] private float blinkInterval = 0.1f;
        [SerializeField] private float knockbackForce = 6.5f;
        [SerializeField] private float knockbackDuration = 0.2f;
        [SerializeField] private float deathRespawnDelay = 0.5f;
        [SerializeField] private Color hurtFlashColor = new Color(1f, 0.25f, 0.25f, 1f);

        public event Action<int, int> OnHealthChanged;
        public event Action OnPlayerDied;

        public OwnerType Owner => OwnerType.Player;
        public bool IsDead => isDead || currentHealth <= 0;
        public int MaxHealth => maxHealth;
        public int CurrentHealth => currentHealth;
        public bool IsInvulnerable => isInvulnerable;
        public float EffectiveRecoveryDelay => currentRecoveryDelay >= 0f ? currentRecoveryDelay : autoRecoveryDelay;
        public bool IsAutoRecovering => !isDead && currentHealth < maxHealth && timeSinceLastDamage >= EffectiveRecoveryDelay;
        public float TimeSinceLastDamage => timeSinceLastDamage;
        public float AutoRecoveryDelay => EffectiveRecoveryDelay;
        public float AutoRecoveryProgress => currentHealth < maxHealth
            ? (timeSinceLastDamage < EffectiveRecoveryDelay
                ? (EffectiveRecoveryDelay > 0.0001f ? Mathf.Clamp01(timeSinceLastDamage / EffectiveRecoveryDelay) : 1f)
                : Mathf.Clamp01(recoveryIntervalTimer / autoRecoveryInterval))
            : 0f;

        private Rigidbody2D rb;
        private PlayerMovement playerMovement;
        private PlayerAttack playerAttack;
        private PlayerDodge playerDodge;
        private PlayerVisualFeedback visualFeedback;
        private PlayerSkill_Overload overloadSkill;
        private PlayerSkill_DashSlash dashSkill;
        private KnockbackReceiver knockbackReceiver;

        private bool isInvulnerable;
        private bool isDead;
        private Coroutine invulnerabilityRoutine;
        private Coroutine deathRoutine;
        private List<Renderer> childRenderers = new List<Renderer>();

        private float timeSinceLastDamage;
        private float recoveryIntervalTimer;
        private float currentRecoveryDelay = -1f;
        private float lastLethalKnockbackDirX;
        private CROW.UI.PlayerHealthUI healthUI;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            playerMovement = GetComponent<PlayerMovement>();
            playerAttack = GetComponent<PlayerAttack>();
            playerDodge = GetComponent<PlayerDodge>();
            visualFeedback = GetComponent<PlayerVisualFeedback>();
            overloadSkill = GetComponent<PlayerSkill_Overload>();
            dashSkill = GetComponent<PlayerSkill_DashSlash>();
            knockbackReceiver = GetComponent<KnockbackReceiver>();

            currentHealth = Mathf.Max(1, maxHealth);
            CacheChildRenderers();
            SetRenderersVisible(true);
            EnsureHealthUI();
        }

        private void EnsureHealthUI()
        {
            if (healthUI == null)
            {
                healthUI = GetComponentInChildren<CROW.UI.PlayerHealthUI>();
                if (healthUI == null)
                {
                    GameObject uiObj = new GameObject("PlayerHealth_FeatherUI");
                    uiObj.transform.SetParent(transform, false);
                    uiObj.transform.localPosition = new Vector3(0f, 1.65f, -0.1f);
                    healthUI = uiObj.AddComponent<CROW.UI.PlayerHealthUI>();
                }
            }
        }

        private void Update()
        {
            UpdateAutoRecovery();
        }

        private void UpdateAutoRecovery()
        {
            if (isDead || currentHealth >= maxHealth || !enableAutoRecovery) return;

            if (overloadSkill != null && overloadSkill.IsOverloaded)
            {
                timeSinceLastDamage = 0f;
                recoveryIntervalTimer = 0f;
                return;
            }

            timeSinceLastDamage += Time.deltaTime;
            if (timeSinceLastDamage >= EffectiveRecoveryDelay)
            {
                recoveryIntervalTimer += Time.deltaTime;
                if (recoveryIntervalTimer >= autoRecoveryInterval)
                {
                    recoveryIntervalTimer = 0f;
                    Heal(1);
                }
            }
        }

        private void Start()
        {
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
        }

        public void TakeDamage(HitInfo hitInfo)
        {
            TakeDamage(1, hitInfo.HitDirection);
        }

        public void TakeDamage(int damage)
        {
            Vector2 defaultHitDir = playerMovement != null ? new Vector2(-playerMovement.FacingDirection, 0f) : Vector2.left;
            TakeDamage(damage, defaultHitDir);
        }

        public void TakeDamage(int damage, Vector2 hitDirection)
        {
            if (isDead) return;

            // 회피 중이거나 무적 상태일 때는 대미지 무시
            if (isInvulnerable || (playerDodge != null && playerDodge.IsDodging))
            {
                return;
            }

            currentHealth = Mathf.Max(0, currentHealth - damage);
            float remainingBeforeHit = Mathf.Max(0f, EffectiveRecoveryDelay - timeSinceLastDamage);
            currentRecoveryDelay = Mathf.Max(autoRecoveryDelay, remainingBeforeHit);
            timeSinceLastDamage = 0f;
            recoveryIntervalTimer = 0f;
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
            Debug.Log($"[PlayerHealth] 피격 발생 (-{damage}) -> 잔여 체력: {currentHealth}/{maxHealth}");

            // 진행 중이던 공격 취소
            if (playerAttack != null)
            {
                playerAttack.CancelCurrentAttackState();
            }

            // hitDirection은 공격(투사체/근접)의 진행 방향(공격자 -> 플레이어)이므로, 그 진행 방향(공격의 반대편)으로 넉백
            float knockDirX = Mathf.Abs(hitDirection.x) >= 0.01f
                ? Mathf.Sign(hitDirection.x)
                : (playerMovement != null ? -playerMovement.FacingDirection : -1f);

            bool isLethal = currentHealth <= 0;

            // 피격 화면 바이저 경고·글리치·충격음·전기 스파크·강화 역경직/셰이크 (전신 기계 컨셉: 유혈 없음)
            Vector2 hitOrigin = (Vector2)transform.position + Vector2.up * 0.72f;
            CombatImpactFeedback.PlayPlayerDamageFeedback(hitOrigin, new Vector2(knockDirX, 0.18f), isLethal, currentHealth, maxHealth);

            // 시각적 피격 플래시 + 리코일 스쿼시
            if (visualFeedback != null)
            {
                visualFeedback.TriggerHurtPunch(knockDirX, hurtFlashColor, 0.22f);
            }

            // 사망 또는 피격 무적 분기
            if (isLethal)
            {
                TriggerLethalDeath(knockDirX);
            }
            else
            {
                if (knockbackReceiver != null)
                {
                    Vector2 knockDir = new Vector2(knockDirX, 0.25f).normalized;
                    knockbackReceiver.ApplyKnockback(knockDir, knockbackForce, knockbackDuration);
                }
                if (invulnerabilityRoutine != null) StopCoroutine(invulnerabilityRoutine);
                invulnerabilityRoutine = StartCoroutine(InvulnerabilityRoutine());
            }
        }

        /// <summary>
        /// 낙사 구간(맵 하단 이탈) 진입 시 무적·회피·잔여 체력과 무관하게 즉시 사망 및 체크포인트 복구를 발동합니다.
        /// </summary>
        public void TriggerFallDeath()
        {
            if (isDead) return;

            currentHealth = 0;
            timeSinceLastDamage = 0f;
            recoveryIntervalTimer = 0f;
            CombatImpactFeedback.UpdatePlayerCriticalHealth(0, true);
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
            Debug.Log("[PlayerHealth] 낙사 발생 -> 즉시 사망 처리");

            if (playerAttack != null)
            {
                playerAttack.CancelCurrentAttackState();
            }

            float dirX = playerMovement != null ? -playerMovement.FacingDirection : -1f;
            Vector2 hitOrigin = (Vector2)transform.position + Vector2.up * 0.72f;
            CombatImpactFeedback.PlayPlayerDamageFeedback(hitOrigin, Vector2.down, true, 0, maxHealth);
            if (visualFeedback != null)
            {
                visualFeedback.TriggerHurtPunch(dirX, hurtFlashColor, 0.22f);
            }

            TriggerLethalDeath(dirX, suppressSlideVelocity: true);
        }

        private void TriggerLethalDeath(float knockDirX, bool suppressSlideVelocity = false)
        {
            if (invulnerabilityRoutine != null)
            {
                StopCoroutine(invulnerabilityRoutine);
                invulnerabilityRoutine = null;
            }
            SetRenderersVisible(true);

            isDead = true;
            lastLethalKnockbackDirX = knockDirX;
            if (overloadSkill != null) overloadSkill.EndOverload();
            if (dashSkill != null) dashSkill.CancelAiming();
            SetInputBlocked(true);
            if (knockbackReceiver != null) knockbackReceiver.ClearKnockback();
            if (deathRoutine != null) StopCoroutine(deathRoutine);
            deathRoutine = StartCoroutine(DeathRoutine(suppressSlideVelocity));
        }

        public void ConsumeHealthForOverload(int remainingHealth = 1, float postOverloadRecoveryDelay = -1f)
        {
            if (isDead) return;

            int prevHealth = currentHealth;
            int clampedHp = Mathf.Clamp(remainingHealth, 1, maxHealth);
            currentHealth = clampedHp;

            if (postOverloadRecoveryDelay >= 0f)
            {
                float effectiveExistingRemaining = Mathf.Max(0f, EffectiveRecoveryDelay - timeSinceLastDamage);
                currentRecoveryDelay = Mathf.Max(postOverloadRecoveryDelay, effectiveExistingRemaining);
                timeSinceLastDamage = 0f;
                recoveryIntervalTimer = 0f;
            }

            if (clampedHp != prevHealth)
            {
                OnHealthChanged?.Invoke(currentHealth, maxHealth);
                CombatImpactFeedback.UpdatePlayerCriticalHealth(currentHealth, isDead);
            }
        }

        public void Heal(int amount)
        {
            if (isDead) return;

            currentHealth = Mathf.Clamp(currentHealth + amount, 0, maxHealth);
            if (currentHealth >= maxHealth)
            {
                currentRecoveryDelay = -1f;
            }
            CombatImpactFeedback.UpdatePlayerCriticalHealth(currentHealth, isDead);
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
            Debug.Log($"[PlayerHealth] 체력 회복 (+{amount}) -> 현재 체력: {currentHealth}/{maxHealth}");
        }

        public void ResetHealth()
        {
            if (invulnerabilityRoutine != null)
            {
                StopCoroutine(invulnerabilityRoutine);
                invulnerabilityRoutine = null;
            }

            if (deathRoutine != null)
            {
                StopCoroutine(deathRoutine);
                deathRoutine = null;
            }

            isDead = false;
            isInvulnerable = false;
            currentHealth = maxHealth;
            timeSinceLastDamage = 0f;
            recoveryIntervalTimer = 0f;
            currentRecoveryDelay = -1f;

            SetRenderersVisible(true);
            if (knockbackReceiver != null) knockbackReceiver.ClearKnockback();
            if (rb != null) rb.linearVelocity = Vector2.zero;
            if (playerMovement != null)
            {
                playerMovement.ResetDeathAnimation();
            }
            if (visualFeedback != null)
            {
                visualFeedback.ResetVisualState();
            }
            if (overloadSkill != null)
            {
                overloadSkill.ResetSkillState();
            }

            SetInputBlocked(false);
            CombatImpactFeedback.ResetScreenEffects();
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
        }

        private IEnumerator InvulnerabilityRoutine()
        {
            isInvulnerable = true;
            float elapsed = 0f;
            bool isBlinkOff = false;

            while (elapsed < invulnerabilityDuration)
            {
                isBlinkOff = !isBlinkOff;
                SetRenderersVisible(!isBlinkOff);
                if (visualFeedback != null)
                {
                    visualFeedback.SetAlpha(isBlinkOff ? 0.25f : 1f);
                }

                yield return CROW.Combat.WaitCache.ForSeconds(blinkInterval);
                elapsed += blinkInterval;
            }

            SetRenderersVisible(true);
            if (knockbackReceiver != null) knockbackReceiver.ClearKnockback();
            if (rb != null) rb.linearVelocity = Vector2.zero;
            if (playerMovement != null)
            {
                playerMovement.ResetDeathAnimation();
            }
            if (visualFeedback != null)
            {
                visualFeedback.SetAlpha(1f);
            }

            isInvulnerable = false;
            invulnerabilityRoutine = null;
        }

        private IEnumerator DeathRoutine(bool suppressSlideVelocity = false)
        {
            isDead = true;
            isInvulnerable = true;

            // 1. 조작 즉시 차단
            SetInputBlocked(true);

            // 2. 공격 반대 방향(피격 밀려남 방향)으로 넘어지는 사망 모션 및 넉백 관성 부여
            float knockDir = Mathf.Abs(lastLethalKnockbackDirX) >= 0.01f
                ? Mathf.Sign(lastLethalKnockbackDirX)
                : (playerMovement != null ? -playerMovement.FacingDirection : -1f);

            if (playerMovement != null)
            {
                playerMovement.TriggerDeathAnimation(knockDir);
            }
            if (rb != null)
            {
                if (suppressSlideVelocity)
                {
                    rb.linearVelocity = new Vector2(rb.linearVelocity.x * 0.25f, Mathf.Max(rb.linearVelocity.y, -6.0f));
                }
                else
                {
                    float initialSlideSpeed = Mathf.Max(4.2f, knockbackForce * 0.72f);
                    rb.linearVelocity = new Vector2(knockDir * initialSlideSpeed, 1.6f);
                }
            }
            if (visualFeedback != null)
            {
                visualFeedback.SetAlpha(1f);
                visualFeedback.TriggerColorFlash(hurtFlashColor, 0.09f);
            }
            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.Shake(0.3f, 0.2f);
            }

            OnPlayerDied?.Invoke();

            // 3. 사망 모션(0.36s @ 14 FPS) + 정지 포즈 여유 대기 동안 수평 미끄러짐 감쇠
            float waitDuration = Mathf.Max(deathRespawnDelay, 0.55f);
            float elapsed = 0f;
            while (elapsed < waitDuration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                if (rb != null)
                {
                    float vx = Mathf.MoveTowards(rb.linearVelocity.x, 0f, 18f * dt);
                    rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
                }
                yield return null;
            }

            // 5. 사이버네틱 기체 셧다운 암전 → 시안 바이저 재기동 연출 후 스폰 지점으로 복구 (이전 트라이 핏자국 제거 보장)
            if (CROW.UI.KatanaGameLoopUI.Instance != null)
            {
                bool sequenceCompleted = false;
                CROW.UI.KatanaGameLoopUI.Instance.BeginDeathShutdownSequence(() =>
                {
                    ResetHealth();
                    CombatBloodVfx.DespawnAll();

                    if (SandboxResetController.Instance != null)
                    {
                        SandboxResetController.Instance.ResetSandbox("플레이어 사망");
                    }
                    else if (playerMovement != null)
                    {
                        playerMovement.ResetToSpawn();
                    }
                    sequenceCompleted = true;
                });

                while (!sequenceCompleted)
                {
                    yield return null;
                }
            }
            else
            {
                ResetHealth();
                CombatBloodVfx.DespawnAll();

                if (SandboxResetController.Instance != null)
                {
                    SandboxResetController.Instance.ResetSandbox("플레이어 사망");
                }
                else if (playerMovement != null)
                {
                    playerMovement.ResetToSpawn();
                }
            }

            deathRoutine = null;
        }

        private void SetInputBlocked(bool blocked)
        {
            if (playerMovement != null) playerMovement.IsInputBlocked = blocked;
            if (playerAttack != null) playerAttack.IsInputBlocked = blocked;
            if (playerDodge != null) playerDodge.IsInputBlocked = blocked;
            if (dashSkill != null)
            {
                dashSkill.IsInputBlocked = blocked;
                if (blocked) dashSkill.CancelAiming();
            }
        }

        private void CacheChildRenderers()
        {
            childRenderers.Clear();
            Transform vr = transform.Find("VisualRoot");
            if (vr != null)
            {
                vr.GetComponentsInChildren(true, childRenderers);
            }
            else
            {
                GetComponentsInChildren(true, childRenderers);
            }
        }

        private void SetRenderersVisible(bool visible)
        {
            if (childRenderers.Count == 0)
            {
                CacheChildRenderers();
            }

            for (int i = 0; i < childRenderers.Count; i++)
            {
                if (childRenderers[i] != null && childRenderers[i].name != "AttackSlashEffect")
                {
                    childRenderers[i].enabled = visible;
                }
            }
        }
    }
}
