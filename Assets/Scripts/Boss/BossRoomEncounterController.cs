using System.Collections;
using UnityEngine;
using CROW.CameraSystem;
using CROW.Environment;
using CROW.Player;
using CROW.UI;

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

        [Header("Pre-Boss Radio")]
        [SerializeField] private float preBossWalkStopX = 99.20f;

        [Header("State")]
        [SerializeField] private bool encounterStarted = false;
        [SerializeField] private bool encounterCompleted = false;
        [SerializeField] private bool playIntroOnRetry = false;
        private bool hasPlayedIntroOnce = false;

        private readonly KatanaDialogueSession preBossDialogue = new KatanaDialogueSession();
        private AudioSource radioAudioSource;
        private bool preBossRadioActive = false;
        private bool wasBlockingUiForRadio = false;
        private float letterboxRatio = 0f;

        public bool EncounterStarted => encounterStarted;
        public bool EncounterCompleted => encounterCompleted;
        public static bool IsPreBossRadioCutscene => Instance != null && Instance.preBossRadioActive;
        public KatanaDialogueSession PreBossDialogue => preBossDialogue;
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
            preBossRadioActive = false;
            letterboxRatio = 0f;

            radioAudioSource = GetComponent<AudioSource>();
            if (radioAudioSource == null)
            {
                radioAudioSource = gameObject.AddComponent<AudioSource>();
                radioAudioSource.playOnAwake = false;
                radioAudioSource.spatialBlend = 0f;
            }
            if (radioAudioSource.outputAudioMixerGroup == null)
            {
                radioAudioSource.outputAudioMixerGroup = CROW.Audio.SfxManager.GetMixerGroup("SFX_UI");
            }
            preBossDialogue.InitializeAudio(radioAudioSource);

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

            if (!hasPlayedIntroOnce)
            {
                BeginPreBossCorridorRadio();
            }
        }

        private void BeginPreBossCorridorRadio()
        {
            var pm = Object.FindFirstObjectByType<PlayerMovement>();
            Transform pTf = pm != null ? pm.transform : transform;

            if (pm != null)
            {
                pm.transform.position = corridorStartPos;
                var prb = pm.GetComponent<Rigidbody2D>();
                if (prb != null) prb.linearVelocity = Vector2.zero;
                pm.FacingDirection = 1f;
                pm.SetScriptedHorizontalWalk(true, 0.38f);
            }
            SetPlayerInputBlocked(true);

            preBossRadioActive = true;
            letterboxRatio = 1f;

            var nodes = new KatanaDialogueSession.NodeSpec[]
            {
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = pTf,
                    SpeakerOffset = new Vector3(0.05f, 2.08f, 0f),
                    SpeakerTag = "HQ // CONTROL",
                    IsRadioComms = true,
                    Line = "여기에 군용 병기의 시제품이 있다. 시제품을 파괴하고 이를 주도한 카르텔의 보스를 처단해라.",
                    InterruptEndTime = 1.85f,
                    Duration = 5.60f,
                    HasInterruptChoice = true,
                    InterruptChoice = new KatanaDialogueSession.ChoiceSpec
                    {
                        Label = "브리핑은 충분하다.",
                        PlayerReply = "브리핑은 충분하다. 끝내고 오지.",
                        ReplyDuration = 0.90f,
                        NextNodeIndex = 1,
                        IsInterrupt = true
                    },
                    PatienceChoices = new KatanaDialogueSession.ChoiceSpec[]
                    {
                        new KatanaDialogueSession.ChoiceSpec
                        {
                            Label = "시제품부터 파괴하고, 보스까지 전부 처단한다.",
                            PlayerReply = "목표 확인. 시제품도, 카르텔 보스도 전부 처단한다.",
                            ReplyDuration = 0.90f,
                            NextNodeIndex = -1,
                            IsInterrupt = false
                        }
                    },
                    TimeoutPlayerReply = "……확인.",
                    TimeoutReplyDuration = 0.65f,
                    TimeoutNextNodeIndex = -1,
                    BorderColor = new Color(0.18f, 0.92f, 1.00f, 0.98f)
                },
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = pTf,
                    SpeakerOffset = new Vector3(0.05f, 2.08f, 0f),
                    SpeakerTag = "HQ // CONTROL",
                    IsRadioComms = true,
                    Line = "…확인했다, 크로우. 목표의 제거를 허가한다.",
                    InterruptEndTime = 0f,
                    Duration = 1.90f,
                    HasInterruptChoice = false,
                    TimeoutNextNodeIndex = -1,
                    BorderColor = new Color(0.18f, 0.92f, 1.00f, 0.98f)
                }
            };

            preBossDialogue.StartDialogue(nodes, pTf, CompletePreBossCorridorRadio);
        }

        private void CompletePreBossCorridorRadio()
        {
            preBossRadioActive = false;
            var pm = Object.FindFirstObjectByType<PlayerMovement>();
            if (pm != null)
            {
                pm.SetScriptedHorizontalWalk(false);
                var prb = pm.GetComponent<Rigidbody2D>();
                if (prb != null) prb.linearVelocity = new Vector2(0f, prb.linearVelocity.y);
            }
            if (!encounterStarted)
            {
                SetPlayerInputBlocked(false);
            }
        }

        private void Update()
        {
            if (KatanaGameLoopUI.IsBlockingGameplayInput)
            {
                wasBlockingUiForRadio = true;
                return;
            }

            if (wasBlockingUiForRadio)
            {
                wasBlockingUiForRadio = false;
                if (preBossRadioActive && !encounterStarted)
                {
                    SetPlayerInputBlocked(true);
                }
            }

            float udt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            preBossDialogue.UpdateSession(udt);

            if (preBossRadioActive)
            {
                letterboxRatio = Mathf.MoveTowards(letterboxRatio, 1f, udt * 4f);
                var pm = Object.FindFirstObjectByType<PlayerMovement>();
                if (pm != null)
                {
                    if (pm.transform.position.x >= preBossWalkStopX)
                    {
                        pm.SetScriptedHorizontalWalk(false);
                        var prb = pm.GetComponent<Rigidbody2D>();
                        if (prb != null) prb.linearVelocity = new Vector2(0f, prb.linearVelocity.y);
                    }
                    else
                    {
                        pm.SetScriptedHorizontalWalk(true, 0.38f);
                    }
                }
            }
            else if (letterboxRatio > 0.001f)
            {
                letterboxRatio = Mathf.MoveTowards(letterboxRatio, 0f, udt * 4.5f);
            }
        }

        private void OnGUI()
        {
            if (KatanaGameLoopUI.IsPaused || KatanaGameLoopUI.IsDeathRewindActive || KatanaGameLoopUI.IsTransitioning)
            {
                return;
            }

            bool hasActiveRadio = preBossRadioActive || preBossDialogue.IsActive || letterboxRatio > 0.01f;
            if (!hasActiveRadio) return;

            GUI.depth = -20;
            float sw = Screen.width;
            float sh = Screen.height;
            float s = Mathf.Clamp(sh / 1080f, 0.72f, 1.35f);

            if (letterboxRatio > 0.01f)
            {
                float barH = Mathf.Round(56f * s * letterboxRatio);
                Color prev = GUI.color;
                GUI.color = new Color(0.015f, 0.02f, 0.035f, 0.96f);
                GUI.DrawTexture(new Rect(0f, 0f, sw, barH), CrowHudFontsAndArt.WhiteTex);
                GUI.DrawTexture(new Rect(0f, sh - barH, sw, barH), CrowHudFontsAndArt.WhiteTex);
                GUI.color = new Color(0.14f, 0.78f, 0.96f, 0.35f * letterboxRatio);
                GUI.DrawTexture(new Rect(0f, barH, sw, 1.5f), CrowHudFontsAndArt.WhiteTex);
                GUI.DrawTexture(new Rect(0f, sh - barH - 1.5f, sw, 1.5f), CrowHudFontsAndArt.WhiteTex);
                GUI.color = prev;
            }

            preBossDialogue.DrawGUI(s);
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
            bool isFirstArenaEntry = !hasPlayedIntroOnce;
            encounterStarted = true;
            encounterCompleted = false;
            hasPlayedIntroOnce = true;

            if (preBossRadioActive || preBossDialogue.IsActive)
            {
                preBossRadioActive = false;
                preBossDialogue.StopDialogue();
            }
            letterboxRatio = 0f;

            BindReferencesIfNeeded();

            // 이후 사망/재시작 시 복도를 걷지 않고 아레나 내부(106.5)에서 즉시 시작하도록 스폰 위치 갱신
            var pm = Object.FindFirstObjectByType<PlayerMovement>();
            if (pm != null)
            {
                pm.SetSpawnPosition(retryArenaStartPos);
                if (isFirstArenaEntry)
                {
                    var overload = pm.GetComponent<PlayerSkill_Overload>();
                    if (overload != null) overload.CaptureCheckpointGauge();
                }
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
            preBossRadioActive = false;
            preBossDialogue.StopDialogue();
            letterboxRatio = 0f;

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

        public void ForceCompleteForDebugWarp()
        {
            encounterStarted = true;
            encounterCompleted = true;
            preBossRadioActive = false;
            preBossDialogue.StopDialogue();
            letterboxRatio = 0f;
            SetPlayerInputBlocked(false);

            if (boss != null)
            {
                boss.StopAllCoroutines();
                boss.gameObject.SetActive(false);
            }
            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.ClearIntroCameraFocus();
                CameraFollow.Instance.ResetZoomImmediate();
            }
        }
    }
}
