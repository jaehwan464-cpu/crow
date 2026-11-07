using UnityEngine;
using UnityEngine.InputSystem;
using CROW.CameraSystem;
using CROW.Enemy;
using CROW.Environment;
using CROW.Player;

namespace CROW.Combat
{
    public class SandboxResetController : MonoBehaviour
    {
        private static SandboxResetController instance;
        public static SandboxResetController Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = Object.FindFirstObjectByType<SandboxResetController>();
                }
                return instance;
            }
            private set => instance = value;
        }

        [Header("Scene References (Auto-Bound if Empty)")]
        [SerializeField] private PlayerMovement playerMovement;
        [SerializeField] private EnemyBase[] enemies;

        private PlayerAttack playerAttack;
        private PlayerDodge playerDodge;
        private PlayerHealth playerHealth;
        private PlayerVisualFeedback playerVisualFeedback;
        private InputAction restartAction;
        private bool isResetting;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            // 씬 로드 시 잔여 탄환 원천 제거
            CleanupStrayProjectiles();

            restartAction = new InputAction("SandboxFastRestart", InputActionType.Button, "<Keyboard>/r");
            BindSceneReferences();
        }

        private void CleanupStrayProjectiles()
        {
            Projectile[] activeProjectiles = Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None);
            for (int i = 0; i < activeProjectiles.Length; i++)
            {
                if (activeProjectiles[i] != null)
                {
                    Destroy(activeProjectiles[i].gameObject);
                }
            }
        }

        private void OnEnable()
        {
            BindSceneReferences();

            if (restartAction != null)
            {
                restartAction.performed += OnRestartPerformed;
                restartAction.Enable();
            }

            // PlayerHealth는 자체 DeathRoutine(0.5초 연출 후 리셋)에서 ResetSandbox를 호출하므로 중복 즉시 리셋 방지
            if (playerHealth == null && playerAttack != null)
            {
                playerAttack.OnPlayerDied += HandlePlayerDied;
            }
        }

        private void OnDisable()
        {
            if (restartAction != null)
            {
                restartAction.performed -= OnRestartPerformed;
                restartAction.Disable();
            }

            if (playerHealth == null && playerAttack != null)
            {
                playerAttack.OnPlayerDied -= HandlePlayerDied;
            }
        }

        private void OnDestroy()
        {
            if (restartAction != null)
            {
                restartAction.Dispose();
            }
        }

        private void BindSceneReferences()
        {
            if (playerMovement == null)
            {
                playerMovement = Object.FindFirstObjectByType<PlayerMovement>();
            }

            if (playerMovement != null)
            {
                if (playerHealth == null) playerHealth = playerMovement.GetComponent<PlayerHealth>();
                if (playerAttack == null) playerAttack = playerMovement.GetComponent<PlayerAttack>();
                if (playerDodge == null) playerDodge = playerMovement.GetComponent<PlayerDodge>();
                if (playerVisualFeedback == null) playerVisualFeedback = playerMovement.GetComponent<PlayerVisualFeedback>();
            }

            // 씬 내의 모든 적을 항상 최신 상태로 탐색 및 갱신
            enemies = Object.FindObjectsByType<EnemyBase>(FindObjectsSortMode.None);
        }

        private void OnRestartPerformed(InputAction.CallbackContext context)
        {
            ResetSandbox("R 키 입력");
        }

        private void HandlePlayerDied()
        {
            ResetSandbox("플레이어 사망");
        }

        public void ResetSandbox(string reason = "수동 리셋")
        {
            if (isResetting) return;
            isResetting = true;

            try
            {
                BindSceneReferences();

                // 1. HitStop 해제 및 시간 배율 즉시 정상화
                if (TimeController.Instance != null)
                {
                    TimeController.Instance.ResetTimeScale();
                }
                else
                {
                    Time.timeScale = 1.0f;
                }

                // 2. 씬 내 잔여 탄환 및 일시 이펙트 제거
                Projectile[] activeProjectiles = Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None);
                for (int i = 0; i < activeProjectiles.Length; i++)
                {
                    if (activeProjectiles[i] != null)
                    {
                        Destroy(activeProjectiles[i].gameObject);
                    }
                }

                DodgeGhostFadeVfx[] activeGhosts = Object.FindObjectsByType<DodgeGhostFadeVfx>(FindObjectsSortMode.None);
                for (int i = 0; i < activeGhosts.Length; i++)
                {
                    if (activeGhosts[i] != null)
                    {
                        Destroy(activeGhosts[i].gameObject);
                    }
                }

                TransientSparkVfx[] activeSparks = Object.FindObjectsByType<TransientSparkVfx>(FindObjectsSortMode.None);
                for (int i = 0; i < activeSparks.Length; i++)
                {
                    if (activeSparks[i] != null)
                    {
                        Destroy(activeSparks[i].gameObject);
                    }
                }

                // 3. 플레이어 위치 및 액션 상태 초기화
                if (playerHealth != null) playerHealth.ResetHealth();
                if (playerDodge != null) playerDodge.ResetDodgeState();
                if (playerAttack != null) playerAttack.ResetPlayerAttackState();
                if (playerMovement != null) playerMovement.ResetToSpawn();
                if (playerVisualFeedback != null) playerVisualFeedback.ResetVisualState();

                var dashSkill = playerMovement != null ? playerMovement.GetComponent<PlayerSkill_DashSlash>() : null;
                if (dashSkill != null) dashSkill.ResetSkillState();

                // 4. 적 3종 초기 위치, 상태(Idle), 체력/가드 초기화
                if (enemies != null)
                {
                    for (int i = 0; i < enemies.Length; i++)
                    {
                        EnemyBase enemy = enemies[i];
                        if (enemy == null) continue;

                        if (!enemy.gameObject.activeSelf)
                        {
                            enemy.gameObject.SetActive(true);
                        }

                        enemy.ResetEnemy();
                    }
                }

                // 5. 봉쇄 격벽(탈출문) 상태 초기화
                if (LockdownDoor.Instance != null)
                {
                    LockdownDoor.Instance.ResetDoor();
                }
                else
                {
                    Object.FindFirstObjectByType<LockdownDoor>()?.ResetDoor();
                }

                // 6. 카메라 시작 지점으로 즉시 스냅
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.SnapToTarget();
                }

                Debug.Log($"[Sandbox] 빠른 재시작 완료 ({reason})");
            }
            finally
            {
                isResetting = false;
            }
        }
    }
}
