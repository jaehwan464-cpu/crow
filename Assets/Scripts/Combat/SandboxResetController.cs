using UnityEngine;
using UnityEngine.InputSystem;
using CROW.Boss;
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
        [SerializeField] private BossSecurityRobot[] bosses;

        private PlayerAttack playerAttack;
        private PlayerDodge playerDodge;
        private PlayerHealth playerHealth;
        private PlayerVisualFeedback playerVisualFeedback;
        public static event System.Action OnAfterSandboxReset;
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
            BossShockwave.DespawnAll();
            CombatBloodVfx.DespawnAll();
        }

        private void OnEnable()
        {
            BindSceneReferences();

            // PlayerHealth는 자체 DeathRoutine(0.5초 연출 후 리셋)에서 ResetSandbox를 호출하므로 중복 즉시 리셋 방지
            if (playerHealth == null && playerAttack != null)
            {
                playerAttack.OnPlayerDied += HandlePlayerDied;
            }
        }

        private void OnDisable()
        {
            if (playerHealth == null && playerAttack != null)
            {
                playerAttack.OnPlayerDied -= HandlePlayerDied;
            }
        }

        private void Update()
        {
            if (CROW.UI.KatanaGameLoopUI.IsBlockingGameplayInput ||
                TutorialGateController.IsInCinematicCutscene ||
                BossRoomEncounterController.IsPreBossRadioCutscene ||
                (FactoryOwnerEndingController.Instance != null &&
                 (FactoryOwnerEndingController.Instance.IsDialogueActive ||
                  FactoryOwnerEndingController.Instance.IsOwnerExecuted)))
            {
                return;
            }

            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.rKey.wasPressedThisFrame)
            {
                ResetSandbox("R 키 입력");
            }
#if UNITY_EDITOR
            else if (keyboard.f8Key.wasPressedThisFrame)
            {
                JumpToBossFight();
            }
#endif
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

            // 씬 내의 모든 적 및 보스를 최신 상태로 탐색 및 갱신 (비활성화된 적/보스 포함)
            enemies = Object.FindObjectsByType<EnemyBase>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            bosses = Object.FindObjectsByType<BossSecurityRobot>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        }

        private void HandlePlayerDied()
        {
            ResetSandbox("플레이어 사망");
        }

        /// <summary>
        /// B 키 입력 시 일반 구역 적을 즉시 소탕(클리어) 처리하고, 플레이어를 보스룸으로 순간이동시켜 보스전을 바로 개시합니다.
        /// </summary>
        public void JumpToBossFight()
        {
            if (isResetting) return;
            isResetting = true;

            try
            {
                BindSceneReferences();

                if ((bosses == null || bosses.Length == 0) && StageSectorManager.Instance != null)
                {
                    StageSectorManager.Instance.LoadNextSceneByName("05_Boss_Prototype");
                    return;
                }

                // 1. HitStop 및 시간 배율 즉시 정상화
                if (TimeController.Instance != null)
                {
                    TimeController.Instance.ResetTimeScale();
                }
                else
                {
                    Time.timeScale = 1.0f;
                }

                // 2. 씬 내 잔여 투사체, 핏자국 및 임시 이펙트 완전 회수
                Projectile.DespawnAll();
                BossShockwave.DespawnAll();
                DodgeGhostFadeVfx.DespawnAll();
                TransientSparkVfx.DespawnAll();
                CombatBloodVfx.DespawnAll();

                // 3. 일반 구역 적 즉시 소탕 (비활성화)
                if (enemies != null)
                {
                    for (int i = 0; i < enemies.Length; i++)
                    {
                        if (enemies[i] != null && enemies[i].gameObject.activeSelf)
                        {
                            enemies[i].gameObject.SetActive(false);
                        }
                    }
                }

                // 4. 플레이어 상태 회복 및 보스룸 입구 안쪽(X: 106.5)으로 순간이동
                if (playerHealth != null) playerHealth.ResetHealth();
                if (playerDodge != null) playerDodge.ResetDodgeState();
                if (playerAttack != null) playerAttack.ResetPlayerAttackState();
                if (playerVisualFeedback != null) playerVisualFeedback.ResetVisualState();

                var dashSkill = playerMovement != null ? playerMovement.GetComponent<PlayerSkill_DashSlash>() : null;
                if (dashSkill != null) dashSkill.ResetSkillState();
                var overloadSkill = playerMovement != null ? playerMovement.GetComponent<PlayerSkill_Overload>() : null;
                if (overloadSkill != null) overloadSkill.ResetSkillState(resetGaugeToZero: true);

                if (playerMovement != null)
                {
                    playerMovement.transform.position = new Vector3(106.5f, 52.80f, 0.0f);
                    Rigidbody2D prb = playerMovement.GetComponent<Rigidbody2D>();
                    if (prb != null)
                    {
                        prb.linearVelocity = Vector2.zero;
                    }
                }

                // 5. 보스 상태 초기화 및 Phase 1 원복
                if (bosses != null)
                {
                    for (int i = 0; i < bosses.Length; i++)
                    {
                        if (bosses[i] != null)
                        {
                            if (!bosses[i].gameObject.activeSelf) bosses[i].gameObject.SetActive(true);
                            bosses[i].ResetBoss();
                        }
                    }
                }

                // 6. 보스룸 인카운터 리셋 및 강제 돌입
                var encounterCtrl = BossRoomEncounterController.Instance != null
                    ? BossRoomEncounterController.Instance
                    : Object.FindFirstObjectByType<BossRoomEncounterController>();

                if (encounterCtrl != null)
                {
                    encounterCtrl.ResetEncounter();
                    encounterCtrl.StartEncounter();
                }

                // 6.5. 리셋 과정에서 남아있을 수 있는 투사체/충격파 2차 회수
                Projectile.DespawnAll();
                BossShockwave.DespawnAll();

                // 7. 카메라 보스룸 플레이어 위치로 즉각 스냅
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.SnapToTarget();
                }

                Debug.Log("<color=#00FFCC>==================================================</color>");
                Debug.Log("<color=#00FFCC>[Sandbox] ★ B 키 입력 감지: 일반 구역 소탕 및 보스전 강제 돌입! ★</color>");
                Debug.Log("<color=#00FFCC>==================================================</color>");
            }
            finally
            {
                isResetting = false;
            }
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

                // 2. 씬 내 잔여 탄환, 핏자국 및 일시 이펙트 즉시 회수 (오브젝트 풀링 연동)
                Projectile.DespawnAll();
                BossShockwave.DespawnAll();
                DodgeGhostFadeVfx.DespawnAll();
                TransientSparkVfx.DespawnAll();
                CombatBloodVfx.DespawnAll();

                // 3. 플레이어 위치 및 액션 상태 초기화
                if (playerHealth != null) playerHealth.ResetHealth();
                if (playerDodge != null) playerDodge.ResetDodgeState();
                if (playerAttack != null) playerAttack.ResetPlayerAttackState();

                var sectorMgr = StageSectorManager.Instance;
                if (sectorMgr != null && !sectorMgr.IsStageAllCleared && sectorMgr.Sectors != null && sectorMgr.Sectors.Count > 0)
                {
                    if (playerVisualFeedback != null) playerVisualFeedback.ResetVisualState();
                    var dashSkillSector = playerMovement != null ? playerMovement.GetComponent<PlayerSkill_DashSlash>() : null;
                    if (dashSkillSector != null) dashSkillSector.ResetSkillState();
                    var overloadSkillSector = playerMovement != null ? playerMovement.GetComponent<PlayerSkill_Overload>() : null;
                    if (overloadSkillSector != null) overloadSkillSector.ResetSkillState();

                    sectorMgr.ResetActiveSectorOnly();
                    Projectile.DespawnAll();
                    BossShockwave.DespawnAll();
                    CombatBloodVfx.DespawnAll();

                    if (CameraFollow.Instance != null)
                    {
                        CameraFollow.Instance.SnapToTarget();
                    }

                    OnAfterSandboxReset?.Invoke();
                    Debug.Log($"[Sandbox] 구역 체크포인트 재시작 완료 ({reason} / Sector {sectorMgr.ActiveSectorIndex + 1})");
                    return;
                }

                if (playerMovement != null) playerMovement.ResetToSpawn();
                if (playerVisualFeedback != null) playerVisualFeedback.ResetVisualState();

                var dashSkill = playerMovement != null ? playerMovement.GetComponent<PlayerSkill_DashSlash>() : null;
                if (dashSkill != null) dashSkill.ResetSkillState();
                var overloadSkill = playerMovement != null ? playerMovement.GetComponent<PlayerSkill_Overload>() : null;
                if (overloadSkill != null) overloadSkill.ResetSkillState();

                // 4. 적 초기 위치, 상태(Idle), 체력/가드 초기화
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

                // 5. 보스 상태 초기화
                if (bosses != null)
                {
                    for (int i = 0; i < bosses.Length; i++)
                    {
                        BossSecurityRobot boss = bosses[i];
                        if (boss == null) continue;

                        if (!boss.gameObject.activeSelf)
                        {
                            boss.gameObject.SetActive(true);
                        }

                        boss.ResetBoss();
                    }
                }

                // 5.5 보스룸 인카운터 및 카메라 락 초기화
                if (BossRoomEncounterController.Instance != null)
                {
                    BossRoomEncounterController.Instance.ResetEncounter();
                }
                else
                {
                    Object.FindFirstObjectByType<BossRoomEncounterController>()?.ResetEncounter();
                }

                // 6. 봉쇄 격벽(탈출문 및 층별 격벽) 상태 일괄 초기화
                LockdownDoor.ResetAllDoors();

                // 6.5. 적/보스 리셋 완료 후 잔여 투사체/충격파/핏자국 2차 회수 보장
                Projectile.DespawnAll();
                BossShockwave.DespawnAll();
                CombatBloodVfx.DespawnAll();

                // 7. 카메라 시작 지점으로 즉시 스냅
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.SnapToTarget();
                }

                OnAfterSandboxReset?.Invoke();
                Debug.Log($"[Sandbox] 빠른 재시작 완료 ({reason})");
            }
            finally
            {
                isResetting = false;
            }
        }
    }
}
