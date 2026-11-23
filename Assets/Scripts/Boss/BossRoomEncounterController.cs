using System.Collections;
using UnityEngine;
using CROW.CameraSystem;
using CROW.Environment;
using CROW.Player;

namespace CROW.Boss
{
    /// <summary>
    /// 보스룸 인카운터 총괄 컨트롤러.
    /// 플레이어 진입 시 입구 격벽을 강제 폐쇄(퇴로 차단)하고,
    /// 카메라를 보스룸 영역(101.5 ~ 137.5)으로 락인(Bounds Clamp)하며 보스 중심 프레이밍을 적용합니다.
    /// 보스 처치 시 입구/출구 문을 개방하고, 샌드박스 리셋 시 상태를 초기화합니다.
    /// </summary>
    public class BossRoomEncounterController : MonoBehaviour
    {
        private static BossRoomEncounterController instance;
        public static BossRoomEncounterController Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = Object.FindFirstObjectByType<BossRoomEncounterController>();
                }
                return instance;
            }
            private set => instance = value;
        }

        [Header("Door References")]
        [SerializeField] private LockdownDoor entranceDoor;
        [SerializeField] private GameObject exitDoor;

        [Header("Boss Reference")]
        [SerializeField] private BossSecurityRobot boss;

        [Header("Camera Arena Bounds")]
        [SerializeField] private Vector2 arenaBoundsMin = new Vector2(101.5f, 52.30f);
        [SerializeField] private Vector2 arenaBoundsMax = new Vector2(157.5f, 68.30f);
        [SerializeField] [Range(0f, 1f)] private float secondaryFocusWeight = 0.35f;

        [Header("State")]
        [SerializeField] private bool encounterStarted = false;
        [SerializeField] private bool encounterCompleted = false;

        public bool EncounterStarted => encounterStarted;
        public bool EncounterCompleted => encounterCompleted;

        private void Awake()
        {
            if (Instance == null || !Instance)
            {
                Instance = this;
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            encounterStarted = false;
            encounterCompleted = false;

            BindReferencesIfNeeded();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnEnable()
        {
            BossSecurityRobot.OnBossDiedGlobal += HandleBossDied;
        }

        private void OnDisable()
        {
            BossSecurityRobot.OnBossDiedGlobal -= HandleBossDied;
        }

        private void Start()
        {
            encounterStarted = false;
            encounterCompleted = false;
            BindReferencesIfNeeded();

            // 씬 시작 시 카메라는 무조건 플레이어 자유 추적으로 시작
            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.ClearBounds();
            }

            // 씬 시작 시 보스는 완전 휴면 상태로 대기
            if (boss != null)
            {
                boss.DeactivateBoss();
            }
        }

        public void BindReferencesIfNeeded()
        {
            if (entranceDoor == null)
            {
                entranceDoor = Object.FindFirstObjectByType<LockdownDoor>();
                if (entranceDoor == null)
                {
                    GameObject doorObj = GameObject.Find("Lockdown_ExitDoor");
                    if (doorObj != null) entranceDoor = doorObj.GetComponent<LockdownDoor>();
                }
            }

            if (exitDoor == null)
            {
                exitDoor = GameObject.Find("Door_BossExit");
            }

            if (boss == null)
            {
                boss = Object.FindFirstObjectByType<BossSecurityRobot>();
                if (boss == null)
                {
                    GameObject bossObj = GameObject.Find("Boss_SecurityRobot");
                    if (bossObj != null) boss = bossObj.GetComponent<BossSecurityRobot>();
                }
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            TryTriggerEncounter(other);
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            TryTriggerEncounter(other);
        }

        private void TryTriggerEncounter(Collider2D other)
        {
            if (encounterStarted || encounterCompleted || other == null) return;

            if (other.CompareTag("Player") || other.GetComponentInParent<PlayerMovement>() != null)
            {
                StartEncounter();
            }
        }

        [ContextMenu("Force Start Encounter")]
        public void StartEncounter()
        {
            if (encounterStarted) return;
            encounterStarted = true;
            encounterCompleted = false;

            BindReferencesIfNeeded();

            // 1. 서쪽 입구 격벽 강제 폐쇄 (퇴로 차단)
            if (entranceDoor != null)
            {
                entranceDoor.CloseDoor(false);
            }

            // 2. 카메라를 확장된 보스룸 영역(101.5 ~ 157.5, 52.3 ~ 68.3)으로 락인 & 보스와 플레이어 듀얼 프레이밍 적용
            if (arenaBoundsMax.x < 157.5f) arenaBoundsMax.x = 157.5f;
            if (arenaBoundsMax.y < 68.30f) arenaBoundsMax.y = 68.30f;
            if (CameraFollow.Instance != null)
            {
                Transform bossTransform = boss != null ? boss.transform : null;
                CameraFollow.Instance.SetBounds(true, arenaBoundsMin, arenaBoundsMax, bossTransform, secondaryFocusWeight);
                CameraFollow.Instance.Shake(0.3f, 0.2f);
            }

            // 3. 보스 활성화 (플레이어가 보스룸에 실제로 입장한 순간에만 기동)
            if (boss != null)
            {
                boss.ActivateBoss();
            }

            Debug.Log("<color=#FF3333>==================================================</color>");
            Debug.Log("<color=#FF3333>★ [보스전 인카운터] 구형 보안 로봇 조우! ★</color>");
            Debug.Log("<color=#FF3333>★ 서쪽 입구 격벽 봉쇄 완료 / 보스룸 카메라 락 활성화 ★</color>");
            Debug.Log("<color=#FF3333>==================================================</color>");
        }

        private void HandleBossDied()
        {
            encounterCompleted = true;

            // 1. 동쪽 탈출문 개방
            if (exitDoor != null)
            {
                exitDoor.SetActive(false);
            }

            // 2. 서쪽 입구 격벽 개방
            if (entranceDoor != null)
            {
                entranceDoor.UnlockDoor();
            }

            Debug.Log("<color=#00FF88>[BossRoomEncounter] ★ 보스 격퇴 완료! 모든 봉쇄 격벽이 개방되었습니다. ★</color>");
        }

        public void ResetEncounter()
        {
            encounterStarted = false;
            encounterCompleted = false;

            BindReferencesIfNeeded();

            // 1. 카메라 락 해제 (플레이어 자유 추적 복귀)
            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.ClearBounds();
            }

            // 2. 출구 문 원상 복구
            if (exitDoor != null)
            {
                exitDoor.SetActive(true);
            }

            // 3. 입구 격벽 상태 동기화
            if (entranceDoor != null)
            {
                // 메인 구역 적이 남아있으면 봉쇄, 없으면 개방 상태 유지
                if (entranceDoor.RemainingEnemies <= 0 && entranceDoor.InitialEnemyCount > 0)
                {
                    entranceDoor.UnlockDoor();
                }
                else
                {
                    entranceDoor.ResetDoor();
                }
            }

            // 4. 보스 상태 초기화 및 휴면 상태 복귀
            if (boss != null)
            {
                boss.ResetBoss();
            }

            Debug.Log("[BossRoomEncounter] 보스룸 인카운터 초기화 완료 (카메라 락 해제 및 보스 휴면).");
        }
    }
}
