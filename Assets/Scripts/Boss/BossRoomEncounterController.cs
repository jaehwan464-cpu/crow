using System.Collections;
using UnityEngine;
using CROW.CameraSystem;
using CROW.Environment;
using CROW.Player;

namespace CROW.Boss
{
    /// <summary>
    /// 보스룸 인카운터 총괄 컨트롤러.
    /// - 최초 진입 시: 서쪽 진입 복도(X=94.0)에서 걸어 들어와 트리거(X>=107.0) 통과 시 서쪽 방폭문 폐쇄 + 카메라 아레나 락인 & 줌아웃(6.2) + 중앙 도크 클램프 해제 및 보스 기동.
    /// - 사망 또는 [R] 재도전 시: 복도 이동을 생략하고 아레나 내부(X=106.5)에서 즉시 보스전을 재개합니다.
    /// - 보스 격파 시: 격납고 블랙아웃(Blackout) 전환 및 우측 사령실 방폭문 [E] 콘솔 활성화.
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

        [Header("Spawn & Retry Positions")]
        [SerializeField] private Vector3 corridorStartPos = new Vector3(94.00f, 52.86f, 0f);
        [SerializeField] private Vector3 retryArenaStartPos = new Vector3(106.50f, 52.86f, 0f);

        [Header("Camera Arena Bounds & Zoom")]
        [SerializeField] private Vector2 arenaBoundsMin = new Vector2(101.5f, 52.30f);
        [SerializeField] private Vector2 arenaBoundsMax = new Vector2(157.5f, 68.30f);
        [SerializeField] private float arenaZoomOrthoSize = 6.2f;
        [SerializeField] [Range(0f, 1f)] private float secondaryFocusWeight = 0.35f;

        [Header("State")]
        [SerializeField] private bool encounterStarted = false;
        [SerializeField] private bool encounterCompleted = false;
        [SerializeField] private bool playIntroOnRetry = false;
        private bool hasPlayedIntroOnce = false;

        public bool EncounterStarted => encounterStarted;
        public bool EncounterCompleted => encounterCompleted;
        public Vector3 CorridorStartPos => corridorStartPos;
        public Vector3 RetryArenaStartPos => retryArenaStartPos;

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
            hasPlayedIntroOnce = false;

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

            // 최초 진입 시 서쪽 방폭문은 열려 있어 플레이어가 서쪽 복도(X=94)에서 걸어 들어올 수 있음
            if (entranceDoor != null)
            {
                entranceDoor.UnlockDoor();
            }

            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.ResetZoomImmediate();
                CameraFollow.Instance.ClearBounds();
            }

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
            StartEncounterInternal(playDropIntro: true);
        }

        private void StartEncounterInternal(bool playDropIntro)
        {
            if (encounterStarted) return;
            encounterStarted = true;
            encounterCompleted = false;
            hasPlayedIntroOnce = true;

            BindReferencesIfNeeded();

            // 이후 사망/재시작 시 복도를 걷지 않고 아레나 내부(106.5)에서 즉시 시작하도록 스폰 위치 갱신
            var pm = Object.FindFirstObjectByType<PlayerMovement>();
            if (pm != null)
            {
                pm.SetSpawnPosition(retryArenaStartPos);
            }
            if (StageSectorManager.Instance != null && StageSectorManager.Instance.Sectors != null && StageSectorManager.Instance.Sectors.Count > 0)
            {
                StageSectorManager.Instance.Sectors[0].checkpointSpawnPosition = retryArenaStartPos;
            }

            // 1. 서쪽 입구 격벽 강제 폐쇄 (퇴로 차단)
            if (entranceDoor != null)
            {
                entranceDoor.CloseDoor(false);
            }

            // 2. 카메라 보스룸 아레나 영역(101.5 ~ 157.5, 52.3 ~ 68.3) 락인 & 전술 줌아웃(6.2) 적용
            if (arenaBoundsMax.x < 157.5f) arenaBoundsMax.x = 157.5f;
            if (arenaBoundsMax.y < 68.30f) arenaBoundsMax.y = 68.30f;
            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.ResetZoomImmediate();
                CameraFollow.Instance.PushZoomOverride(arenaZoomOrthoSize);
                Transform bossTransform = boss != null ? boss.transform : null;
                CameraFollow.Instance.SetBounds(true, arenaBoundsMin, arenaBoundsMax, bossTransform, secondaryFocusWeight);
                CameraFollow.Instance.Shake(0.3f, 0.2f);
            }

            // 3. 중앙 구속 도크 클램프 해제 연출 및 보스 기동(초회 시 매달림->낙하 인트로, 재도전 시 즉시 기동)
            if (BossHangarAtmosphereController.Instance != null)
            {
                BossHangarAtmosphereController.Instance.TriggerDockReleaseIntro();
            }

            if (boss != null)
            {
                if (playDropIntro)
                {
                    SetPlayerInputBlocked(true);
                    if (CameraFollow.Instance != null)
                    {
                        Vector3 bossFocus = new Vector3(boss.transform.position.x - 1.5f, 57.5f, 0f);
                        CameraFollow.Instance.SetIntroCameraFocus(bossFocus);
                    }

                    boss.StartSuspendedDropIntro(
                        onLandingImpact: () =>
                        {
                            if (CameraFollow.Instance != null)
                            {
                                CameraFollow.Instance.ClearIntroCameraFocus();
                            }
                        },
                        onIntroComplete: () =>
                        {
                            SetPlayerInputBlocked(false);
                        });
                }
                else
                {
                    if (CameraFollow.Instance != null)
                    {
                        CameraFollow.Instance.ClearIntroCameraFocus();
                    }
                    SetPlayerInputBlocked(false);
                    boss.ActivateBoss();
                }
            }

            Debug.Log("<color=#FF3333>==================================================</color>");
            Debug.Log("<color=#FF3333>★ [보스전 인카운터] 구형 시제품 보안 로봇 기동! ★</color>");
            Debug.Log("<color=#FF3333>★ 서쪽 방폭문 봉쇄 완료 / 격납고 전술 줌아웃(6.2) 활성화 ★</color>");
            Debug.Log("<color=#FF3333>==================================================</color>");
        }

        private static void SetPlayerInputBlocked(bool blocked)
        {
            var pm = Object.FindFirstObjectByType<PlayerMovement>();
            if (pm == null) return;

            pm.IsInputBlocked = blocked;
            if (blocked)
            {
                var prb = pm.GetComponent<Rigidbody2D>();
                if (prb != null) prb.linearVelocity = new Vector2(0f, Mathf.Min(prb.linearVelocity.y, 0f));
            }

            var pa = pm.GetComponent<PlayerAttack>();
            if (pa != null) pa.IsInputBlocked = blocked;

            var pd = pm.GetComponent<PlayerDodge>();
            if (pd != null) pd.IsInputBlocked = blocked;

            var pds = pm.GetComponent<PlayerSkill_DashSlash>();
            if (pds != null)
            {
                pds.IsInputBlocked = blocked;
                if (blocked) pds.CancelAiming();
            }
        }

        private void HandleBossDied()
        {
            encounterCompleted = true;

            // FactoryOwnerEndingController가 없을 때만 기존처럼 즉시 문을 비활성화하고,
            // 있을 때는 플레이어가 우측 콘솔에서 [E] 키를 눌러 사령실 방폭문을 직접 개방함
            if (FactoryOwnerEndingController.Instance == null)
            {
                if (exitDoor != null)
                {
                    exitDoor.SetActive(false);
                }
            }

            // 보스 사망 후 카메라 듀얼 포커스 해제 (플레이어가 우측 방폭문 콘솔로 자연스럽게 이동하도록 지원)
            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.SetBounds(true, arenaBoundsMin, arenaBoundsMax, null, 0f);
            }

            Debug.Log("<color=#00FF88>[BossRoomEncounter] ★ 보스 격파 완료 (격납고 블랙아웃)! 우측 사령실 방폭문 콘솔([E])이 활성화되었습니다. ★</color>");
        }

        public void ResetEncounter()
        {
            encounterStarted = false;
            encounterCompleted = false;

            BindReferencesIfNeeded();

            SetPlayerInputBlocked(false);

            // 1. 카메라 줌 및 바운드 초기화
            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.ClearIntroCameraFocus();
                CameraFollow.Instance.ResetZoomImmediate();
                CameraFollow.Instance.ClearBounds();
            }

            // 2. 격납고 분위기 및 공장 주인 엔딩 시퀀스 원상 복구
            if (BossHangarAtmosphereController.Instance != null)
            {
                BossHangarAtmosphereController.Instance.ResetAtmosphere();
            }
            if (FactoryOwnerEndingController.Instance != null)
            {
                FactoryOwnerEndingController.NotifyRetryIncrement();
                FactoryOwnerEndingController.Instance.ResetEndingState();
            }
            else if (exitDoor != null)
            {
                exitDoor.SetActive(true);
            }

            // 3. 보스 상태 초기화
            if (boss != null)
            {
                boss.ResetBoss();
            }

            // 4. 이미 한 번이라도 보스전에 진입한 뒤 사망/[R] 재시작한 경우:
            //    서쪽 복도 이동 없이 아레나 내부(106.5)에서 즉시 인카운터 재개!
            if (hasPlayedIntroOnce && Application.isPlaying)
            {
                var pm = Object.FindFirstObjectByType<PlayerMovement>();
                if (pm != null)
                {
                    pm.SetSpawnPosition(retryArenaStartPos);
                    pm.transform.position = retryArenaStartPos;
                    Rigidbody2D prb = pm.GetComponent<Rigidbody2D>();
                    if (prb != null) prb.linearVelocity = Vector2.zero;
                }
                StartEncounterInternal(playDropIntro: playIntroOnRetry);
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.SnapToTarget();
                }
                Debug.Log("[BossRoomEncounter] 보스전 즉시 재도전 완료 (복도 이동 생략 & 아레나 내부 즉시 기동).");
                return;
            }

            if (entranceDoor != null)
            {
                entranceDoor.UnlockDoor();
            }

            Debug.Log("[BossRoomEncounter] 보스룸 인카운터 초기화 완료.");
        }
    }
}
