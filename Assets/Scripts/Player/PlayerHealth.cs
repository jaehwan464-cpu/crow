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
        public bool IsAutoRecovering => !isDead && currentHealth < maxHealth && timeSinceLastDamage >= autoRecoveryDelay;
        public float TimeSinceLastDamage => timeSinceLastDamage;
        public float AutoRecoveryDelay => autoRecoveryDelay;
        public float AutoRecoveryProgress => currentHealth < maxHealth ? (timeSinceLastDamage < autoRecoveryDelay ? Mathf.Clamp01(timeSinceLastDamage / autoRecoveryDelay) : Mathf.Clamp01(recoveryIntervalTimer / autoRecoveryInterval)) : 0f;

        private Rigidbody2D rb;
        private PlayerMovement playerMovement;
        private PlayerAttack playerAttack;
        private PlayerDodge playerDodge;
        private PlayerVisualFeedback visualFeedback;
        private KnockbackReceiver knockbackReceiver;

        private bool isInvulnerable;
        private bool isDead;
        private Coroutine invulnerabilityRoutine;
        private Coroutine deathRoutine;
        private List<Renderer> childRenderers = new List<Renderer>();

        private float timeSinceLastDamage;
        private float recoveryIntervalTimer;
        private float lastLethalKnockbackDirX;
        private CROW.UI.PlayerHealthUI healthUI;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            playerMovement = GetComponent<PlayerMovement>();
            playerAttack = GetComponent<PlayerAttack>();
            playerDodge = GetComponent<PlayerDodge>();
            visualFeedback = GetComponent<PlayerVisualFeedback>();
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

            timeSinceLastDamage += Time.deltaTime;
            if (timeSinceLastDamage >= autoRecoveryDelay)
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
            Vector2 defaultHitDir = playerMovement != null ? new Vector2(playerMovement.FacingDirection, 0f) : Vector2.right;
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
            timeSinceLastDamage = 0f;
            recoveryIntervalTimer = 0f;
            OnHealthChanged?.Invoke(currentHealth, maxHealth);
            Debug.Log($"[PlayerHealth] 피격 발생 (-{damage}) -> 잔여 체력: {currentHealth}/{maxHealth}");

            // 진행 중이던 공격 취소
            if (playerAttack != null)
            {
                playerAttack.CancelCurrentAttackState();
            }

            // 역경직 및 카메라 흔들림 연출
            if (TimeController.Instance != null)
            {
                TimeController.Instance.DoHitStop(0.05f, 0.05f);
            }
            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.Shake(0.18f, 0.12f);
            }

            // 시각적 피격 플래시
            if (visualFeedback != null)
            {
                visualFeedback.TriggerColorFlash(hurtFlashColor, 0.18f);
            }

            // 넉백 적용: hitDirection 반대 방향으로 짧게 넉백
            float knockDirX = -Mathf.Sign(hitDirection.x);
            if (Mathf.Abs(hitDirection.x) < 0.01f)
            {
                knockDirX = playerMovement != null ? -playerMovement.FacingDirection : -1f;
            }
            if (knockbackReceiver != null)
            {
                Vector2 knockDir = new Vector2(knockDirX, 0.25f).normalized;
                knockbackReceiver.ApplyKnockback(knockDir, knockbackForce, knockbackDuration);
            }

            // 사망 또는 피격 무적 분기
            if (currentHealth <= 0)
            {
                if (invulnerabilityRoutine != null)
                {
                    StopCoroutine(invulnerabilityRoutine);
                    invulnerabilityRoutine = null;
                }
                SetRenderersVisible(true);

                isDead = true;
                lastLethalKnockbackDirX = knockDirX;
                SetInputBlocked(true);
                if (rb != null) rb.linearVelocity = Vector2.zero;
                if (deathRoutine != null) StopCoroutine(deathRoutine);
                deathRoutine = StartCoroutine(DeathRoutine());
            }
            else
            {
                if (invulnerabilityRoutine != null) StopCoroutine(invulnerabilityRoutine);
                invulnerabilityRoutine = StartCoroutine(InvulnerabilityRoutine());
            }
        }

        public void Heal(int amount)
        {
            if (isDead) return;

            currentHealth = Mathf.Clamp(currentHealth + amount, 0, maxHealth);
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

            SetRenderersVisible(true);
            if (playerMovement != null)
            {
                playerMovement.ResetDeathAnimation();
            }
            if (visualFeedback != null)
            {
                visualFeedback.ResetVisualState();
            }

            SetInputBlocked(false);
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
            if (playerMovement != null)
            {
                playerMovement.ResetDeathAnimation();
            }
            if (visualFeedback != null)
            {
                visualFeedback.ResetVisualState();
            }

            isInvulnerable = false;
            invulnerabilityRoutine = null;
        }

        private IEnumerator DeathRoutine()
        {
            isDead = true;
            isInvulnerable = true;

            // 1. 조작 즉시 차단
            SetInputBlocked(true);

            // 2. 물리 속도 정지
            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
            }

            // 3. 사망 애니메이션 및 짧은 타격 플래시 연출 (죽음 스프라이트/소등 바이저 시인성 보존)
            if (playerMovement != null)
            {
                playerMovement.TriggerDeathAnimation(lastLethalKnockbackDirX);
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

            // 4. 사망 모션(0.36s @ 14 FPS) + 정지 포즈 여유 대기 후 리셋
            float waitDuration = Mathf.Max(deathRespawnDelay, 0.55f);
            yield return CROW.Combat.WaitCache.ForSeconds(waitDuration);

            // 5. 스폰 지점으로 위치 리셋 및 체력 3 완전 복구
            ResetHealth();

            if (SandboxResetController.Instance != null)
            {
                SandboxResetController.Instance.ResetSandbox("플레이어 사망");
            }
            else if (playerMovement != null)
            {
                playerMovement.ResetToSpawn();
            }

            deathRoutine = null;
        }

        private void SetInputBlocked(bool blocked)
        {
            if (playerMovement != null) playerMovement.IsInputBlocked = blocked;
            if (playerAttack != null) playerAttack.IsInputBlocked = blocked;
            if (playerDodge != null) playerDodge.IsInputBlocked = blocked;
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
