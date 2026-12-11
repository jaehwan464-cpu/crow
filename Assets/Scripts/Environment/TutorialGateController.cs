using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using CROW.Combat;
using CROW.Enemy;
using CROW.Player;
using CROW.UI;

namespace CROW.Environment
{
    /// <summary>
    /// 프롤로그 튜토리얼 씬(00_Tutorial_Gate) 전용 연출 및 진행 컨트롤러:
    /// 1) 슬럼 외곽 보행 + 상부(HQ // CONTROL) 카타나 제로식 무전 말풍선 & 인터랙티브 응답
    /// 2) 검문소 앞 단검·진압봉·권총 적 3인 각각의 머리 위 카타나 제로 말풍선·말 끊기·선택지 대화
    /// 3) 권총적 사격 -> 코앞 탄환 타임스톱 -> [LMB] 좌클릭 유도 -> 카타나 반사(Deflect) 즉사
    /// 4) 잔여 2인(단검·진압봉) 실전 전투 + 미니 조작 힌트 -> 슬럼 입구 개방 -> 01_Slum_Early 진입
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TutorialGateController : MonoBehaviour
    {
        public enum TutorialPhase
        {
            IntroWalkAndRadio = 0,
            CheckpointDialogue = 1,
            PistolWindupAndShot = 2,
            BulletFreezeAwaitClick = 3,
            BulletReturning = 4,
            CombatKnifeAndBaton = 5,
            ExitUnlocked = 6,
            TransitioningOut = 7
        }

        public static TutorialGateController Instance { get; private set; }
        public static bool IsBulletFreezeWaiting =>
            Instance != null && Instance.phase == TutorialPhase.BulletFreezeAwaitClick;

        public static bool IsInCinematicCutscene =>
            Instance != null &&
            (Instance.phase == TutorialPhase.IntroWalkAndRadio ||
             Instance.phase == TutorialPhase.CheckpointDialogue ||
             Instance.phase == TutorialPhase.PistolWindupAndShot ||
             Instance.phase == TutorialPhase.BulletFreezeAwaitClick);

        [Header("Scene Actor References")]
        [SerializeField] private PlayerMovement playerMovement;
        [SerializeField] private PlayerAttack playerAttack;
        [SerializeField] private PlayerDodge playerDodge;
        [SerializeField] private PlayerSkill_DashSlash dashSkill;
        [SerializeField] private PlayerSkill_Overload overloadSkill;
        [SerializeField] private DummyMeleeEnemy knifeEnemy;
        [SerializeField] private DummyBatonEnemy batonEnemy;
        [SerializeField] private DummyShooterEnemy pistolEnemy;

        [Header("Navigation & Exit Gate")]
        [SerializeField] private float introSpawnX = -40.0f;
        [SerializeField] private float walkStopX = 14.0f;
        [SerializeField] private float exitTriggerX = 29.8f;
        [SerializeField] private string nextStageSceneName = "01_Slum_Early";
        [SerializeField] private Transform exitBarrierPanel;
        [SerializeField] private SpriteRenderer exitBarrierNeonStrip;

        [Header("Parry Freeze Tuning")]
        [SerializeField] private float tutorialBulletSpeed = 20.0f;
        [SerializeField] private float freezeDistanceX = 1.55f;

        private readonly KatanaDialogueSession dialogueSession = new KatanaDialogueSession();

        private TutorialPhase phase = TutorialPhase.IntroWalkAndRadio;
        private float phaseTimer;
        private float letterboxRatio = 1f;
        private float combatHintsAlpha;
        private bool radioCompleted;
        private bool playerArrivedAtCheckpoint;

        private Projectile trackedBullet;
        private Vector3 barrierClosedLocalPos;
        private bool barrierOpened;
        private bool wasBlockingUi;
        private int resumeClickGuardFrames;

        private AudioSource sfxAudio;
        private AudioClip clipFreezeBass;
        private AudioClip clipParryClang;
        private AudioClip clipGateUnlock;

        private GUIStyle subPromptStyle;
        private GUIStyle parryTitleStyle;
        private GUIStyle parrySubStyle;
        private GUIStyle hintKeyStyle;
        private GUIStyle hintDescStyle;
        private int cachedScaleKey = -1;

        public TutorialPhase CurrentPhase => phase;
        public KatanaDialogueSession ActiveDialogue => dialogueSession;

        private void Awake()
        {
            Instance = this;
            BindMissingReferences();
            InitProceduralSfx();
            dialogueSession.InitializeAudio(sfxAudio);
            if (exitBarrierPanel != null)
            {
                barrierClosedLocalPos = exitBarrierPanel.localPosition;
            }
        }

        private void OnEnable()
        {
            SandboxResetController.OnAfterSandboxReset += HandleAfterSandboxReset;
        }

        private void OnDisable()
        {
            SandboxResetController.OnAfterSandboxReset -= HandleAfterSandboxReset;
            SetMeleeGuardsVulnerable(true);
            if (phase == TutorialPhase.BulletFreezeAwaitClick && Time.timeScale < 0.5f)
            {
                Time.timeScale = 1f;
            }
        }

        private void Start()
        {
            BeginIntroWalkPhase();
        }

        private void BindMissingReferences()
        {
            if (playerMovement == null) playerMovement = FindFirstObjectByType<PlayerMovement>();
            if (playerMovement != null)
            {
                if (playerAttack == null) playerAttack = playerMovement.GetComponent<PlayerAttack>();
                if (playerDodge == null) playerDodge = playerMovement.GetComponent<PlayerDodge>();
                if (dashSkill == null) dashSkill = playerMovement.GetComponent<PlayerSkill_DashSlash>();
                if (overloadSkill == null) overloadSkill = playerMovement.GetComponent<PlayerSkill_Overload>();
            }
            if (knifeEnemy == null) knifeEnemy = FindFirstObjectByType<DummyMeleeEnemy>();
            if (batonEnemy == null) batonEnemy = FindFirstObjectByType<DummyBatonEnemy>();
            if (pistolEnemy == null) pistolEnemy = FindFirstObjectByType<DummyShooterEnemy>();
        }

        private void BeginIntroWalkPhase()
        {
            Time.timeScale = KatanaGameLoopUI.IsBlockingGameplayInput ? 0f : 1f;
            phase = TutorialPhase.IntroWalkAndRadio;
            phaseTimer = 0f;
            letterboxRatio = 1f;
            combatHintsAlpha = 0f;
            radioCompleted = false;
            playerArrivedAtCheckpoint = false;
            ResetExitBarrierState();

            Projectile.DespawnAll();
            SetAllEnemyAiEnabled(false);
            SetMeleeGuardsVulnerable(false);
            FaceAllEnemiesLeft();

            if (playerMovement != null)
            {
                playerMovement.transform.position = new Vector3(introSpawnX, 0.06f, 0f);
                var rb = playerMovement.GetComponent<Rigidbody2D>();
                if (rb != null) rb.linearVelocity = Vector2.zero;
                playerMovement.FacingDirection = 1f;
                playerMovement.IsInputBlocked = true;
                playerMovement.SetScriptedHorizontalWalk(true, 0.48f);
            }
            if (CROW.CameraSystem.CameraFollow.Instance != null)
            {
                CROW.CameraSystem.CameraFollow.Instance.SnapToTarget();
            }
            SetCombatControlsEnabled(false);

            Transform pTf = playerMovement != null ? playerMovement.transform : transform;
            var radioNodes = new KatanaDialogueSession.NodeSpec[]
            {
                // Node 0: 무전 수신 확인
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = pTf,
                    SpeakerOffset = new Vector3(0.05f, 2.08f, 0f),
                    SpeakerTag = "HQ // CONTROL",
                    IsRadioComms = true,
                    Line = "크로우, 수신 감도 양호. 슬럼 외곽 작전 구역 진입 확인.",
                    InterruptEndTime = 0f,
                    Duration = 2.50f,
                    HasInterruptChoice = false,
                    TimeoutNextNodeIndex = 1,
                    BorderColor = new Color(0.18f, 0.92f, 1.00f, 0.98f)
                },
                // Node 1: 임무 개요
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = pTf,
                    SpeakerOffset = new Vector3(0.05f, 2.08f, 0f),
                    SpeakerTag = "HQ // CONTROL",
                    IsRadioComms = true,
                    Line = "이번 표적은 정부의 눈을 피해 비밀리에 군용 병기를 양산 중인 카르텔의 수장이다.",
                    InterruptEndTime = 0f,
                    Duration = 3.00f,
                    HasInterruptChoice = false,
                    TimeoutNextNodeIndex = 2,
                    BorderColor = new Color(0.18f, 0.92f, 1.00f, 0.98f)
                },
                // Node 2: 첫 선택 분기 (말 끊기 / 인내 / 질문 / 침묵)
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = pTf,
                    SpeakerOffset = new Vector3(0.05f, 2.08f, 0f),
                    SpeakerTag = "HQ // CONTROL",
                    IsRadioComms = true,
                    Line = "전방 검문소 병력을 즉시 제압하고 슬럼 내부로 침투하라. 주의할 점은—",
                    InterruptEndTime = 1.65f,
                    Duration = 4.20f,
                    HasInterruptChoice = true,
                    InterruptChoice = new KatanaDialogueSession.ChoiceSpec
                    {
                        Label = "알았다. 브리핑은 거기까지.",
                        PlayerReply = "알았다. 브리핑은 거기까지.",
                        ReplyDuration = 0.85f,
                        NextNodeIndex = 3,
                        IsInterrupt = true
                    },
                    PatienceChoices = new KatanaDialogueSession.ChoiceSpec[]
                    {
                        new KatanaDialogueSession.ChoiceSpec
                        {
                            Label = "방해물부터 치우지.",
                            PlayerReply = "검문소 병력부터 치우지.",
                            ReplyDuration = 0.85f,
                            NextNodeIndex = 4,
                            IsInterrupt = false
                        },
                        new KatanaDialogueSession.ChoiceSpec
                        {
                            Label = "적 구성은 어떻게 되지?",
                            PlayerReply = "전방 검문소의 적 구성은?",
                            ReplyDuration = 0.85f,
                            NextNodeIndex = 5,
                            IsInterrupt = false
                        }
                    },
                    TimeoutPlayerReply = "",
                    TimeoutReplyDuration = 0f,
                    TimeoutNextNodeIndex = 6,
                    BorderColor = new Color(0.18f, 0.92f, 1.00f, 0.98f)
                },
                // Node 3 (Interrupt 분기): HQ가 말을 끊긴 것에 반응
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = pTf,
                    SpeakerOffset = new Vector3(0.05f, 2.08f, 0f),
                    SpeakerTag = "HQ // CONTROL",
                    IsRadioComms = true,
                    Line = "…여전히 성미가 급하군, 크로우. 후방 권총 사수를 조심하라.",
                    InterruptEndTime = 0f,
                    Duration = 2.40f,
                    HasInterruptChoice = false,
                    TimeoutNextNodeIndex = -1,
                    BorderColor = new Color(0.18f, 0.92f, 1.00f, 0.98f)
                },
                // Node 4 (Patience 0 분기): 교전 안내
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = pTf,
                    SpeakerOffset = new Vector3(0.05f, 2.08f, 0f),
                    SpeakerTag = "HQ // CONTROL",
                    IsRadioComms = true,
                    Line = "좋아. 날아오는 탄환은 검으로 쳐낼 수 있으니 당황하지 마라.",
                    InterruptEndTime = 0f,
                    Duration = 2.40f,
                    HasInterruptChoice = false,
                    TimeoutNextNodeIndex = -1,
                    BorderColor = new Color(0.18f, 0.92f, 1.00f, 0.98f)
                },
                // Node 5 (Patience 1 분기): 적 병력 정보 브리핑
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = pTf,
                    SpeakerOffset = new Vector3(0.05f, 2.08f, 0f),
                    SpeakerTag = "HQ // CONTROL",
                    IsRadioComms = true,
                    Line = "단검병과 진압병, 그리고 뒤쪽의 권총 사수 한 명이다. 사수부터 처치해.",
                    InterruptEndTime = 0f,
                    Duration = 2.50f,
                    HasInterruptChoice = false,
                    TimeoutNextNodeIndex = -1,
                    BorderColor = new Color(0.18f, 0.92f, 1.00f, 0.98f)
                },
                // Node 6 (Timeout 무응답 분기): 응답 없음
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = pTf,
                    SpeakerOffset = new Vector3(0.05f, 2.08f, 0f),
                    SpeakerTag = "HQ // CONTROL",
                    IsRadioComms = true,
                    Line = "응답이 없군… 무전 상태는 정상이다. 교전 허가 떨어졌으니 돌파하라.",
                    InterruptEndTime = 0f,
                    Duration = 2.40f,
                    HasInterruptChoice = false,
                    TimeoutNextNodeIndex = -1,
                    BorderColor = new Color(0.18f, 0.92f, 1.00f, 0.98f)
                }
            };

            dialogueSession.StartDialogue(radioNodes, pTf, () =>
            {
                radioCompleted = true;
            });
        }

        private void HandleAfterSandboxReset()
        {
            if (phase >= TutorialPhase.CombatKnifeAndBaton)
            {
                EnterCombatCheckpointOnRetry();
            }
            else
            {
                BeginIntroWalkPhase();
            }
        }

        private void EnterCombatCheckpointOnRetry()
        {
            Time.timeScale = 1f;
            trackedBullet = null;
            dialogueSession.StopDialogue();
            phase = TutorialPhase.CombatKnifeAndBaton;
            letterboxRatio = 0f;
            combatHintsAlpha = 1f;
            ResetExitBarrierState();

            if (playerMovement != null)
            {
                playerMovement.SetScriptedHorizontalWalk(false);
                playerMovement.transform.position = new Vector3(walkStopX, 0.06f, 0f);
                var rb = playerMovement.GetComponent<Rigidbody2D>();
                if (rb != null) rb.linearVelocity = Vector2.zero;
                playerMovement.FacingDirection = 1f;
                playerMovement.IsInputBlocked = false;
            }

            if (pistolEnemy != null && pistolEnemy.gameObject.activeSelf)
            {
                pistolEnemy.gameObject.SetActive(false);
            }

            if (knifeEnemy != null) knifeEnemy.enabled = true;
            if (batonEnemy != null) batonEnemy.enabled = true;
            SetMeleeGuardsVulnerable(true);
            SetCombatControlsEnabled(true);
        }

        private void Update()
        {
            if (KatanaGameLoopUI.IsBlockingGameplayInput)
            {
                wasBlockingUi = true;
                return;
            }

            if (wasBlockingUi)
            {
                wasBlockingUi = false;
                resumeClickGuardFrames = 2;
                if (IsInCinematicCutscene)
                {
                    if (playerMovement != null) playerMovement.IsInputBlocked = true;
                    SetCombatControlsEnabled(false);
                    if (phase == TutorialPhase.BulletFreezeAwaitClick)
                    {
                        Time.timeScale = 0f;
                    }
                }
            }

            if (resumeClickGuardFrames > 0)
            {
                resumeClickGuardFrames--;
            }

            float udt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            phaseTimer += udt;

            dialogueSession.UpdateSession(udt);

            switch (phase)
            {
                case TutorialPhase.IntroWalkAndRadio:
                    UpdateIntroWalkAndRadio(udt);
                    break;
                case TutorialPhase.CheckpointDialogue:
                    UpdateCheckpointDialogue();
                    break;
                case TutorialPhase.PistolWindupAndShot:
                    UpdatePistolWindupAndShot(udt);
                    break;
                case TutorialPhase.BulletFreezeAwaitClick:
                    UpdateBulletFreezeAwaitClick();
                    break;
                case TutorialPhase.BulletReturning:
                    UpdateBulletReturning(udt);
                    break;
                case TutorialPhase.CombatKnifeAndBaton:
                    UpdateCombatKnifeAndBaton(udt);
                    break;
                case TutorialPhase.ExitUnlocked:
                    UpdateExitUnlocked(udt);
                    break;
            }
        }

        private void UpdateIntroWalkAndRadio(float dt)
        {
            letterboxRatio = Mathf.MoveTowards(letterboxRatio, 1f, dt * 4f);

            if (!playerArrivedAtCheckpoint && playerMovement != null)
            {
                if (playerMovement.transform.position.x >= walkStopX)
                {
                    playerArrivedAtCheckpoint = true;
                    playerMovement.SetScriptedHorizontalWalk(false);
                    var rb = playerMovement.GetComponent<Rigidbody2D>();
                    if (rb != null) rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                }
                else
                {
                    // 무전이 이미 끝났으면 빠르게 검문소까지 접근하고, 무전 중에는 여유 있게 이동
                    float runMul = (radioCompleted && !dialogueSession.IsActive) ? 0.85f : 0.48f;
                    playerMovement.SetScriptedHorizontalWalk(true, runMul);
                }
            }

            if (playerArrivedAtCheckpoint && radioCompleted && !dialogueSession.IsActive)
            {
                BeginCheckpointDialogue();
            }
        }

        private void BeginCheckpointDialogue()
        {
            Projectile.DespawnAll();
            phase = TutorialPhase.CheckpointDialogue;
            phaseTimer = 0f;
            letterboxRatio = 1f;

            if (playerMovement != null)
            {
                playerMovement.SetScriptedHorizontalWalk(false);
                playerMovement.FacingDirection = 1f;
            }
            FaceAllEnemiesLeft();

            Transform pTf = playerMovement != null ? playerMovement.transform : transform;
            Transform knifeTf = knifeEnemy != null ? knifeEnemy.transform : pTf;
            Transform batonTf = batonEnemy != null ? batonEnemy.transform : knifeTf;
            Transform pistolTf = pistolEnemy != null ? pistolEnemy.transform : batonTf;

            var checkpointNodes = new KatanaDialogueSession.NodeSpec[]
            {
                // Node 0: 단검 검문병 첫 제지 (4갈래 분기 -> 1 / 2 / 3 / 4)
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = knifeTf,
                    SpeakerOffset = new Vector3(0f, 1.92f, 0f),
                    SpeakerTag = "카르텔 검문병",
                    IsRadioComms = false,
                    Line = "거기 멈춰! 허가증 없는 외부인은 이 검문소에서 한 발짝도 못지나간다!",
                    InterruptEndTime = 1.75f,
                    Duration = 5.40f,
                    HasInterruptChoice = true,
                    InterruptChoice = new KatanaDialogueSession.ChoiceSpec
                    {
                        Label = "비켜. 두 번 말 안 한다.",
                        PlayerReply = "비켜. 두 번 말 안 한다.",
                        ReplyDuration = 0.85f,
                        NextNodeIndex = 1,
                        IsInterrupt = true
                    },
                    PatienceChoices = new KatanaDialogueSession.ChoiceSpec[]
                    {
                        new KatanaDialogueSession.ChoiceSpec
                        {
                            Label = "명단에서 지워주지.",
                            PlayerReply = "허가증 대신 명단에서 지워주지.",
                            ReplyDuration = 0.90f,
                            NextNodeIndex = 2,
                            IsInterrupt = false
                        },
                        new KatanaDialogueSession.ChoiceSpec
                        {
                            Label = "…(검에 손을 얹는다)",
                            PlayerReply = "……지나가겠다.",
                            ReplyDuration = 0.80f,
                            NextNodeIndex = 3,
                            IsInterrupt = false
                        }
                    },
                    TimeoutPlayerReply = "…….",
                    TimeoutReplyDuration = 0.65f,
                    TimeoutNextNodeIndex = 4,
                    BorderColor = new Color(0.95f, 0.86f, 0.62f, 0.98f)
                },

                // Node 1 (Node 0 Interrupt 분기): 말을 끊긴 단검병의 당황과 분노
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = knifeTf,
                    SpeakerOffset = new Vector3(0f, 1.92f, 0f),
                    SpeakerTag = "카르텔 검문병",
                    IsRadioComms = false,
                    Line = "뭐, 뭐야 이 자식?! 감히 내 말을 끊어?! 제정신이 아니군!",
                    InterruptEndTime = 1.65f,
                    Duration = 4.80f,
                    HasInterruptChoice = true,
                    InterruptChoice = new KatanaDialogueSession.ChoiceSpec
                    {
                        Label = "시끄럽군. 마지막 경고다.",
                        PlayerReply = "시끄럽군. 마지막 경고다.",
                        ReplyDuration = 0.85f,
                        NextNodeIndex = 5,
                        IsInterrupt = true
                    },
                    PatienceChoices = new KatanaDialogueSession.ChoiceSpec[]
                    {
                        new KatanaDialogueSession.ChoiceSpec
                        {
                            Label = "총부터 내려놓는 게 좋을 거다.",
                            PlayerReply = "총부터 내려놓는 게 좋을 거다.",
                            ReplyDuration = 0.90f,
                            NextNodeIndex = 6,
                            IsInterrupt = false
                        },
                        new KatanaDialogueSession.ChoiceSpec
                        {
                            Label = "방해된다. 비켜라.",
                            PlayerReply = "방해된다.",
                            ReplyDuration = 0.75f,
                            NextNodeIndex = 5,
                            IsInterrupt = false
                        }
                    },
                    TimeoutPlayerReply = "…할 말은 끝났나?",
                    TimeoutReplyDuration = 0.70f,
                    TimeoutNextNodeIndex = 7,
                    BorderColor = new Color(0.95f, 0.72f, 0.36f, 0.98f)
                },

                // Node 2 (Node 0 Patience 0 분기): 진압병이 푸른 바이저를 보고 정체를 눈치챔
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = batonTf,
                    SpeakerOffset = new Vector3(0f, 1.92f, 0f),
                    SpeakerTag = "카르텔 진압병",
                    IsRadioComms = false,
                    Line = "잠깐… 검은 정장에 푸른 바이저? 설마 상부에서 쫓는 암살자잖아!!",
                    InterruptEndTime = 1.75f,
                    Duration = 5.20f,
                    HasInterruptChoice = true,
                    InterruptChoice = new KatanaDialogueSession.ChoiceSpec
                    {
                        Label = "눈썰미가 좋군. 마지막 판단이지만.",
                        PlayerReply = "눈썰미가 좋군. 마지막 판단이지만.",
                        ReplyDuration = 0.90f,
                        NextNodeIndex = 8,
                        IsInterrupt = true
                    },
                    PatienceChoices = new KatanaDialogueSession.ChoiceSpec[]
                    {
                        new KatanaDialogueSession.ChoiceSpec
                        {
                            Label = "전원 처리한다.",
                            PlayerReply = "맞아. 그리고 네놈들 차례다.",
                            ReplyDuration = 0.85f,
                            NextNodeIndex = 8,
                            IsInterrupt = false
                        },
                        new KatanaDialogueSession.ChoiceSpec
                        {
                            Label = "지금 비키면 살려주지.",
                            PlayerReply = "지금 비키면 목숨만은 살려주지.",
                            ReplyDuration = 0.90f,
                            NextNodeIndex = 6,
                            IsInterrupt = false
                        }
                    },
                    TimeoutPlayerReply = "…알았으면 비켜라.",
                    TimeoutReplyDuration = 0.70f,
                    TimeoutNextNodeIndex = 8,
                    BorderColor = new Color(0.95f, 0.72f, 0.36f, 0.98f)
                },

                // Node 3 (Node 0 Patience 1 분기): 검에 손을 얹은 것을 보고 진압병이 경고
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = batonTf,
                    SpeakerOffset = new Vector3(0f, 1.92f, 0f),
                    SpeakerTag = "카르텔 진압병",
                    IsRadioComms = false,
                    Line = "어이, 그 칼자루에서 손 떼! 한 발만 더 오면 진압봉으로 부숴버린다!",
                    InterruptEndTime = 1.65f,
                    Duration = 5.00f,
                    HasInterruptChoice = true,
                    InterruptChoice = new KatanaDialogueSession.ChoiceSpec
                    {
                        Label = "할 수 있다면 해봐.",
                        PlayerReply = "할 수 있다면 해보지 그래.",
                        ReplyDuration = 0.85f,
                        NextNodeIndex = 5,
                        IsInterrupt = true
                    },
                    PatienceChoices = new KatanaDialogueSession.ChoiceSpec[]
                    {
                        new KatanaDialogueSession.ChoiceSpec
                        {
                            Label = "쇠파이프로 날 막을 셈인가?",
                            PlayerReply = "그 진압봉으로 날 막을 수 있을 것 같나?",
                            ReplyDuration = 0.90f,
                            NextNodeIndex = 6,
                            IsInterrupt = false
                        },
                        new KatanaDialogueSession.ChoiceSpec
                        {
                            Label = "…(검신을 살짝 뽑는다)",
                            PlayerReply = "…….",
                            ReplyDuration = 0.75f,
                            NextNodeIndex = 7,
                            IsInterrupt = false
                        }
                    },
                    TimeoutPlayerReply = "…후회할 텐데.",
                    TimeoutReplyDuration = 0.70f,
                    TimeoutNextNodeIndex = 7,
                    BorderColor = new Color(0.95f, 0.72f, 0.36f, 0.98f)
                },

                // Node 4 (Node 0 Timeout 분기): 아무 대꾸 없는 CROW에게 언짢아하는 진압병
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = batonTf,
                    SpeakerOffset = new Vector3(0f, 1.92f, 0f),
                    SpeakerTag = "카르텔 진압병",
                    IsRadioComms = false,
                    Line = "뭐야, 벙어리인가? 사람 말 무시하는 꼴이 영 기분 나쁜 녀석인데…",
                    InterruptEndTime = 1.70f,
                    Duration = 5.00f,
                    HasInterruptChoice = true,
                    InterruptChoice = new KatanaDialogueSession.ChoiceSpec
                    {
                        Label = "대답은 칼로 대신하지.",
                        PlayerReply = "대답은 칼로 대신하지.",
                        ReplyDuration = 0.85f,
                        NextNodeIndex = 5,
                        IsInterrupt = true
                    },
                    PatienceChoices = new KatanaDialogueSession.ChoiceSpec[]
                    {
                        new KatanaDialogueSession.ChoiceSpec
                        {
                            Label = "네놈들과 말 섞을 시간 없다.",
                            PlayerReply = "네놈들과 말 섞을 시간 없다.",
                            ReplyDuration = 0.85f,
                            NextNodeIndex = 6,
                            IsInterrupt = false
                        },
                        new KatanaDialogueSession.ChoiceSpec
                        {
                            Label = "…….",
                            PlayerReply = "…….",
                            ReplyDuration = 0.70f,
                            NextNodeIndex = 7,
                            IsInterrupt = false
                        }
                    },
                    TimeoutPlayerReply = "",
                    TimeoutReplyDuration = 0f,
                    TimeoutNextNodeIndex = 7,
                    BorderColor = new Color(0.95f, 0.72f, 0.36f, 0.98f)
                },

                // Node 5 (최종 발포 분기 A: 말을 끊고 도발했을 때)
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = pistolTf,
                    SpeakerOffset = new Vector3(0f, 1.92f, 0f),
                    SpeakerTag = "카르텔 사수",
                    IsRadioComms = false,
                    Line = "이 미친놈이 끝까지 빈정거리네! 잔말 말고 당장 쏴 버려!!",
                    InterruptEndTime = 0f,
                    Duration = 2.00f,
                    HasInterruptChoice = false,
                    TimeoutNextNodeIndex = -1,
                    BorderColor = new Color(1.00f, 0.24f, 0.34f, 0.98f)
                },

                // Node 6 (최종 발포 분기 B: 협박/명령에 사수가 발끈할 때)
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = pistolTf,
                    SpeakerOffset = new Vector3(0f, 1.92f, 0f),
                    SpeakerTag = "카르텔 사수",
                    IsRadioComms = false,
                    Line = "겁대가리를 상실했나… 누가 누구한테 명령이야! 쏴 죽여!!",
                    InterruptEndTime = 0f,
                    Duration = 2.00f,
                    HasInterruptChoice = false,
                    TimeoutNextNodeIndex = -1,
                    BorderColor = new Color(1.00f, 0.24f, 0.34f, 0.98f)
                },

                // Node 7 (최종 발포 분기 C: 냉정한 침묵/무언의 살기에 겁먹었을 때)
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = pistolTf,
                    SpeakerOffset = new Vector3(0f, 1.92f, 0f),
                    SpeakerTag = "카르텔 사수",
                    IsRadioComms = false,
                    Line = "저 자식 눈빛이 심상치 않아! 가까이 오기 전에 먼저 쏴!!",
                    InterruptEndTime = 0f,
                    Duration = 2.00f,
                    HasInterruptChoice = false,
                    TimeoutNextNodeIndex = -1,
                    BorderColor = new Color(1.00f, 0.24f, 0.34f, 0.98f)
                },

                // Node 8 (최종 발포 분기 D: 암살자 정체가 드러났을 때)
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = pistolTf,
                    SpeakerOffset = new Vector3(0f, 1.92f, 0f),
                    SpeakerTag = "카르텔 사수",
                    IsRadioComms = false,
                    Line = "젠장, 말로 안 통하는 괴물이다! 생각할 틈 주지 말고 당장 쏴 버려!!",
                    InterruptEndTime = 0f,
                    Duration = 2.00f,
                    HasInterruptChoice = false,
                    TimeoutNextNodeIndex = -1,
                    BorderColor = new Color(1.00f, 0.24f, 0.34f, 0.98f)
                }
            };

            dialogueSession.StartDialogue(checkpointNodes, pTf, BeginPistolShotPhase);
        }

        private void UpdateCheckpointDialogue()
        {
            // 대화 세션 완료 시 BeginPistolShotPhase 콜백이 자동 호출됨
        }

        private void BeginPistolShotPhase()
        {
            dialogueSession.StopDialogue();
            phase = TutorialPhase.PistolWindupAndShot;
            phaseTimer = 0f;
            trackedBullet = null;

            if (pistolEnemy != null)
            {
                pistolEnemy.SetScriptedPose(-1f, EnemyState.Windup);
            }
        }

        private void UpdatePistolWindupAndShot(float dt)
        {
            letterboxRatio = Mathf.MoveTowards(letterboxRatio, 0.55f, dt * 3f);

            if (trackedBullet == null)
            {
                if (phaseTimer >= 0.34f)
                {
                    if (pistolEnemy != null)
                    {
                        trackedBullet = pistolEnemy.FireScriptedTutorialShot(tutorialBulletSpeed);
                    }

                    if (trackedBullet == null)
                    {
                        BeginCombatKnifeAndBaton();
                    }
                }
                return;
            }

            if (!trackedBullet.gameObject.activeInHierarchy)
            {
                BeginCombatKnifeAndBaton();
                return;
            }

            float playerX = playerMovement != null ? playerMovement.transform.position.x : walkStopX;
            if (trackedBullet.transform.position.x <= playerX + freezeDistanceX)
            {
                BeginBulletFreezePhase();
            }
        }

        private void BeginBulletFreezePhase()
        {
            phase = TutorialPhase.BulletFreezeAwaitClick;
            phaseTimer = 0f;
            Time.timeScale = 0f;
            PlaySfx(clipFreezeBass, 0.85f);
        }

        private void UpdateBulletFreezeAwaitClick()
        {
            if (trackedBullet == null || !trackedBullet.gameObject.activeInHierarchy)
            {
                Time.timeScale = 1f;
                BeginCombatKnifeAndBaton();
                return;
            }

            if (resumeClickGuardFrames > 0 || KatanaGameLoopUI.SuppressGameplayClickThisFrame) return;

            bool clicked = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            if (!clicked) return;

            ExecuteTutorialBulletDeflect();
        }

        private void ExecuteTutorialBulletDeflect()
        {
            Time.timeScale = 1f;
            phase = TutorialPhase.BulletReturning;
            phaseTimer = 0f;
            SetMeleeGuardsVulnerable(false);

            Vector2 chestPos = playerMovement != null
                ? (Vector2)playerMovement.transform.position + Vector2.up * 0.65f
                : new Vector2(walkStopX, 0.65f);
            Vector2 bulletPos = trackedBullet != null ? (Vector2)trackedBullet.transform.position : chestPos + Vector2.right;
            Vector2 slashDir = (bulletPos - chestPos).normalized;
            if (slashDir.sqrMagnitude < 0.001f) slashDir = Vector2.right;

            if (playerAttack != null)
            {
                playerAttack.IsInputBlocked = false;
                playerAttack.ForceTutorialSlashToward(slashDir);
            }

            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.CombatDeflect, 0.96f, 0.97f, 1.04f, 0.03f, respectSlowMoPitch: false);

            if (trackedBullet != null)
            {
                Vector2 pistolTarget = pistolEnemy != null
                    ? (Vector2)pistolEnemy.transform.position + Vector2.up * 0.72f
                    : bulletPos + Vector2.right * 8f;
                Vector2 returnDir = (pistolTarget - bulletPos).normalized;
                if (returnDir.sqrMagnitude < 0.001f) returnDir = Vector2.right;
                trackedBullet.Deflect(returnDir, ignoresGuard: true);
            }

            if (TimeController.Instance != null)
            {
                TimeController.Instance.DoHitStop(0.065f);
            }
        }

        private void UpdateBulletReturning(float dt)
        {
            letterboxRatio = Mathf.MoveTowards(letterboxRatio, 0f, dt * 4.5f);

            bool pistolDead = pistolEnemy == null || pistolEnemy.IsDead || !pistolEnemy.gameObject.activeInHierarchy;
            if (pistolDead)
            {
                if (phaseTimer >= 0.25f)
                {
                    BeginCombatKnifeAndBaton();
                }
                return;
            }

            if (phaseTimer >= 0.80f && pistolEnemy != null && !pistolEnemy.IsDead)
            {
                pistolEnemy.TakeDamage(new HitInfo
                {
                    Attacker = OwnerType.Player,
                    AttackType = AttackType.Projectile,
                    HitDirection = Vector2.right,
                    KnockbackForce = 8f,
                    HitPoint = pistolEnemy.transform.position + Vector3.up * 0.72f,
                    IgnoresGuard = true
                });
                BeginCombatKnifeAndBaton();
            }
        }

        private void BeginCombatKnifeAndBaton()
        {
            Time.timeScale = 1f;
            phase = TutorialPhase.CombatKnifeAndBaton;
            phaseTimer = 0f;
            letterboxRatio = 0f;

            if (playerMovement != null)
            {
                playerMovement.SetScriptedHorizontalWalk(false);
                playerMovement.IsInputBlocked = false;
            }
            SetMeleeGuardsVulnerable(true);
            SetCombatControlsEnabled(true);

            StartCoroutine(ActivateRemainingGuardsAfterStartle());
        }

        private IEnumerator ActivateRemainingGuardsAfterStartle()
        {
            yield return new WaitForSeconds(0.45f);
            if (phase != TutorialPhase.CombatKnifeAndBaton) yield break;
            if (knifeEnemy != null && !knifeEnemy.IsDead) knifeEnemy.enabled = true;
            if (batonEnemy != null && !batonEnemy.IsDead) batonEnemy.enabled = true;
        }

        private void UpdateCombatKnifeAndBaton(float dt)
        {
            combatHintsAlpha = Mathf.MoveTowards(combatHintsAlpha, 1f, dt * 3.5f);

            bool knifeDone = knifeEnemy == null || knifeEnemy.IsDead || !knifeEnemy.gameObject.activeInHierarchy;
            bool batonDone = batonEnemy == null || batonEnemy.IsDead || !batonEnemy.gameObject.activeInHierarchy;
            if (knifeDone && batonDone)
            {
                UnlockExitGate();
            }
        }

        private void ResetExitBarrierState()
        {
            barrierOpened = false;
            if (exitBarrierPanel != null)
            {
                exitBarrierPanel.localPosition = barrierClosedLocalPos;
                exitBarrierPanel.localRotation = Quaternion.identity;
                var sr = exitBarrierPanel.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    Color c = sr.color;
                    c.a = 1f;
                    sr.color = c;
                }
                var col = exitBarrierPanel.GetComponent<Collider2D>();
                if (col != null) col.enabled = true;
            }
            if (exitBarrierNeonStrip != null)
            {
                exitBarrierNeonStrip.color = new Color(1.0f, 0.22f, 0.30f, 0.96f);
            }
        }

        private void UnlockExitGate()
        {
            phase = TutorialPhase.ExitUnlocked;
            phaseTimer = 0f;
            barrierOpened = true;
            PlaySfx(clipGateUnlock, 0.85f);

            if (exitBarrierPanel != null)
            {
                var col = exitBarrierPanel.GetComponent<Collider2D>();
                if (col != null) col.enabled = false;
            }
            if (exitBarrierNeonStrip != null)
            {
                exitBarrierNeonStrip.color = new Color(0.24f, 1.0f, 0.62f, 1f);
            }
        }

        private void UpdateExitUnlocked(float dt)
        {
            combatHintsAlpha = Mathf.MoveTowards(combatHintsAlpha, 0f, dt * 2.5f);

            if (barrierOpened && exitBarrierPanel != null)
            {
                Vector3 openTarget = barrierClosedLocalPos + new Vector3(0.45f, -0.55f, 0f);
                exitBarrierPanel.localPosition = Vector3.MoveTowards(exitBarrierPanel.localPosition, openTarget, dt * 3.2f);
                exitBarrierPanel.localRotation = Quaternion.RotateTowards(exitBarrierPanel.localRotation, Quaternion.Euler(0f, 0f, -18f), dt * 95f);

                var sr = exitBarrierPanel.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    Color c = sr.color;
                    c.a = Mathf.MoveTowards(c.a, 0f, dt * 2.8f);
                    sr.color = c;
                }
                if (exitBarrierNeonStrip != null)
                {
                    Color nc = exitBarrierNeonStrip.color;
                    nc.a = Mathf.MoveTowards(nc.a, 0f, dt * 2.8f);
                    exitBarrierNeonStrip.color = nc;
                }
            }

            if (playerMovement != null && playerMovement.transform.position.x >= exitTriggerX)
            {
                phase = TutorialPhase.TransitioningOut;
                playerMovement.IsInputBlocked = true;
                if (KatanaGameLoopUI.Instance != null)
                {
                    KatanaGameLoopUI.Instance.TransitionToScene(nextStageSceneName);
                }
                else
                {
                    CROW.Player.PlayerSkill_Overload.PrepareSceneCarryOverForNextStage();
                    UnityEngine.SceneManagement.SceneManager.LoadScene(nextStageSceneName);
                }
            }
        }

        private void SetAllEnemyAiEnabled(bool state)
        {
            if (knifeEnemy != null) knifeEnemy.enabled = state;
            if (batonEnemy != null) batonEnemy.enabled = state;
            if (pistolEnemy != null) pistolEnemy.enabled = state;
        }

        private void SetMeleeGuardsVulnerable(bool vulnerable)
        {
            SetEnemyHurtboxEnabled(knifeEnemy, vulnerable);
            SetEnemyHurtboxEnabled(batonEnemy, vulnerable);
        }

        private static void SetEnemyHurtboxEnabled(EnemyBase enemy, bool enabled)
        {
            if (enemy == null) return;
            Hurtbox[] hurtboxes = enemy.GetComponentsInChildren<Hurtbox>(true);
            for (int i = 0; i < hurtboxes.Length; i++)
            {
                if (hurtboxes[i] == null) continue;
                Collider2D col = hurtboxes[i].GetComponent<Collider2D>();
                if (col != null) col.enabled = enabled;
            }
        }

        private void FaceAllEnemiesLeft()
        {
            if (knifeEnemy != null) knifeEnemy.SetScriptedPose(-1f, EnemyState.Idle);
            if (batonEnemy != null) batonEnemy.SetScriptedPose(-1f, EnemyState.Idle);
            if (pistolEnemy != null) pistolEnemy.SetScriptedPose(-1f, EnemyState.Idle);
        }

        private void SetCombatControlsEnabled(bool unlocked)
        {
            if (playerAttack != null) playerAttack.IsInputBlocked = !unlocked;
            if (playerDodge != null)
            {
                playerDodge.IsInputBlocked = !unlocked;
                playerDodge.enabled = unlocked;
            }
            if (dashSkill != null)
            {
                dashSkill.IsInputBlocked = !unlocked;
                dashSkill.enabled = unlocked;
            }
            if (overloadSkill != null) overloadSkill.enabled = unlocked;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (KatanaGameLoopUI.IsPaused || KatanaGameLoopUI.IsDeathRewindActive || KatanaGameLoopUI.IsTransitioning)
            {
                return;
            }

            GUI.depth = -20;
            float sw = Screen.width;
            float sh = Screen.height;
            float s = Mathf.Clamp(sh / 1080f, 0.72f, 1.35f);
            EnsureStyles(s);

            DrawLetterbox(sw, sh, s);

            // Katana ZERO 인터랙티브 말풍선 & 선택지 시스템 렌더링
            dialogueSession.DrawGUI(s);

            if (phase == TutorialPhase.PistolWindupAndShot)
            {
                DrawPistolLaserWarning();
            }
            else if (phase == TutorialPhase.BulletFreezeAwaitClick)
            {
                DrawBulletFreezePrompt(sw, sh, s);
            }

            if (combatHintsAlpha > 0.02f)
            {
                DrawCombatMiniHints(sh, s);
            }

            if (phase == TutorialPhase.ExitUnlocked)
            {
                DrawExitGuideBanner(sw, sh, s);
            }
        }

        private void DrawLetterbox(float sw, float sh, float s)
        {
            if (letterboxRatio <= 0.01f) return;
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

        private void DrawPistolLaserWarning()
        {
            if (pistolEnemy == null || playerMovement == null || Camera.main == null) return;
            if (trackedBullet != null) return;

            Vector3 muzzleWorld = pistolEnemy.transform.position + new Vector3(-0.52f, 0.75f, 0f);
            Vector3 chestWorld = playerMovement.transform.position + new Vector3(0f, 0.65f, 0f);
            Vector3 sA = Camera.main.WorldToScreenPoint(muzzleWorld);
            Vector3 sB = Camera.main.WorldToScreenPoint(chestWorld);
            if (sA.z < 0f || sB.z < 0f) return;

            float x1 = sA.x;
            float y1 = Screen.height - sA.y;
            float x2 = sB.x;
            float y2 = Screen.height - sB.y;
            float minX = Mathf.Min(x1, x2);
            float width = Mathf.Abs(x2 - x1);
            float avgY = (y1 + y2) * 0.5f;

            float blink = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 36f);
            Color prev = GUI.color;
            GUI.color = new Color(1.0f, 0.16f, 0.28f, 0.85f * blink);
            GUI.DrawTexture(new Rect(minX, avgY - 1f, width, 2f), CrowHudFontsAndArt.WhiteTex);
            GUI.color = prev;
        }

        private void DrawBulletFreezePrompt(float sw, float sh, float s)
        {
            Color prev = GUI.color;

            GUI.color = new Color(0.02f, 0.08f, 0.14f, 0.34f);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), CrowHudFontsAndArt.WhiteTex);
            GUI.color = prev;

            Vector2 focusScreen = new Vector2(sw * 0.46f, sh * 0.52f);
            if (trackedBullet != null && Camera.main != null)
            {
                Vector3 wp = Camera.main.WorldToScreenPoint(trackedBullet.transform.position);
                focusScreen = new Vector2(wp.x, sh - wp.y);
            }

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 11f);
            float ringSz = Mathf.Round((44f + 8f * pulse) * s);
            Rect ringRect = new Rect(focusScreen.x - ringSz * 0.5f, focusScreen.y - ringSz * 0.5f, ringSz, ringSz);
            GUI.color = new Color(0.18f, 0.96f, 1.00f, 0.95f);
            DrawCornerBrackets(ringRect, 10f * s, 2.5f);

            float cardW = Mathf.Round(292f * s);
            float cardH = Mathf.Round(76f * s);
            float cardX = Mathf.Clamp(Mathf.Round(focusScreen.x - cardW * 0.35f), 20f * s, sw - cardW - 20f * s);
            float cardY = Mathf.Max(68f * s, Mathf.Round(focusScreen.y - cardH - 38f * s));

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(cardX, cardY, cardW, cardH),
                Mathf.Round(9f * s),
                new Color(0.025f, 0.045f, 0.085f, 0.97f),
                new Color(0.35f, 0.90f, 1.00f, 0.95f),
                new Color(0.16f, 0.95f, 1.00f, 1f),
                flushTopEdge: false);

            bool showPressed = Mathf.FloorToInt(Time.unscaledTime * 4f) % 2 == 1;
            Texture2D mouseTex = showPressed ? CrowHudFontsAndArt.MouseLmbPressedTex : CrowHudFontsAndArt.MouseLmbIdleTex;
            float mW = Mathf.Round(34f * s);
            float mH = Mathf.Round(44f * s);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(cardX + 18f * s, cardY + (cardH - mH) * 0.5f, mW, mH), mouseTex, ScaleMode.ScaleToFit);
            GUI.color = prev;

            float txtX = cardX + 64f * s;
            float txtW = cardW - 76f * s;
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(txtX, cardY + 12f * s, txtW, 28f * s),
                "탄환 반사!", parryTitleStyle, new Color(0.24f, 0.98f, 1.00f, 1f));

            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(txtX, cardY + 41f * s, txtW, 24f * s),
                "[ 마우스 좌클릭 LMB ]", parrySubStyle, new Color(0.95f, 0.98f, 1.00f, 1f));
        }

        private void DrawCombatMiniHints(float sh, float s)
        {
            float w = Mathf.Round(476f * s);
            float h = Mathf.Round(132f * s);
            float x = Mathf.Round(18f * s);
            float y = Mathf.Round(sh - h - 18f * s);

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(x, y, w, h),
                Mathf.Round(9f * s),
                new Color(0.025f, 0.038f, 0.068f, 0.90f * combatHintsAlpha),
                new Color(0.22f, 0.44f, 0.62f, 0.72f * combatHintsAlpha),
                new Color(0.14f, 0.90f, 1.00f, 0.85f * combatHintsAlpha),
                flushTopEdge: false);

            DrawHintRow(x + 14f * s, y + 10f * s, "[ A / D ]  이동   ·   [ W / SPACE ]  점프", "기본 기동", combatHintsAlpha, s);
            DrawHintRow(x + 14f * s, y + 36f * s, "[ 좌클릭 ]  베기   ·   [ S + A/D ]  회피", "공격 · 회피", combatHintsAlpha, s);
            DrawHintRow(x + 14f * s, y + 62f * s, "[ 우클릭 ]  일섬   ·   [ SHIFT ]  오버로드", "일섬 · 과부하", combatHintsAlpha, s);

            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(x + 14f * s, y + 92f * s, w - 28f * s, 26f * s),
                "TIP  진압봉 적은 1회 방어!  연속 공격 · 일섬·과부하로 격파",
                hintDescStyle, new Color(1.00f, 0.78f, 0.34f, combatHintsAlpha));
        }

        private void DrawHintRow(float x, float y, string keyText, string desc, float alpha, float s)
        {
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(x, y, 312f * s, 24f * s),
                keyText, hintKeyStyle, new Color(0.32f, 0.95f, 1.00f, alpha));
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(x + 318f * s, y, 130f * s, 24f * s),
                desc, hintDescStyle, new Color(0.84f, 0.90f, 0.96f, alpha));
        }

        private void DrawExitGuideBanner(float sw, float sh, float s)
        {
            float pulse = 0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 5.2f);
            float w = Mathf.Round(520f * s);
            float h = Mathf.Round(46f * s);
            float x = Mathf.Round((sw - w) * 0.5f);
            float y = Mathf.Round(sh - 86f * s);

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(x, y, w, h),
                Mathf.Round(9f * s),
                new Color(0.025f, 0.045f, 0.055f, 0.92f),
                new Color(0.24f, 0.98f, 0.62f, 0.75f * pulse),
                new Color(0.24f, 1.00f, 0.64f, pulse),
                flushTopEdge: false);

            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(x, y, w, h),
                "▶▶  검문소 제압 완료  //  우측 슬럼 입구로 진입",
                parryTitleStyle, new Color(0.36f, 1.00f, 0.68f, pulse));
        }

        private static void DrawCornerBrackets(Rect r, float len, float t)
        {
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;
            GUI.DrawTexture(new Rect(r.x, r.y, len, t), tex);
            GUI.DrawTexture(new Rect(r.x, r.y, t, len), tex);
            GUI.DrawTexture(new Rect(r.xMax - len, r.y, len, t), tex);
            GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, len), tex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - t, len, t), tex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - len, t, len), tex);
            GUI.DrawTexture(new Rect(r.xMax - len, r.yMax - t, len, t), tex);
            GUI.DrawTexture(new Rect(r.xMax - t, r.yMax - len, t, len), tex);
        }

        private void EnsureStyles(float s)
        {
            int key = Mathf.RoundToInt(s * 100f);
            if (parryTitleStyle != null && cachedScaleKey == key) return;
            cachedScaleKey = key;

            Font boldPixel = CrowHudFontsAndArt.GetDisplayFont();
            Font compactPixel = CrowHudFontsAndArt.GetCompactFont();

            subPromptStyle = new GUIStyle(GUI.skin.label)
            {
                font = compactPixel,
                fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft
            };

            parryTitleStyle = new GUIStyle(GUI.skin.label)
            {
                font = boldPixel,
                fontSize = Mathf.Max(15, Mathf.RoundToInt(19f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };

            parrySubStyle = new GUIStyle(GUI.skin.label)
            {
                font = compactPixel,
                fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };

            hintKeyStyle = new GUIStyle(GUI.skin.label)
            {
                font = boldPixel,
                fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * s)),
                fontStyle = FontStyle.Normal,
                wordWrap = false,
                alignment = TextAnchor.MiddleLeft
            };

            hintDescStyle = new GUIStyle(GUI.skin.label)
            {
                font = compactPixel,
                fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * s)),
                fontStyle = FontStyle.Normal,
                wordWrap = false,
                alignment = TextAnchor.MiddleLeft
            };
        }

        private void InitProceduralSfx()
        {
            sfxAudio = gameObject.AddComponent<AudioSource>();
            sfxAudio.playOnAwake = false;
            sfxAudio.spatialBlend = 0f;
            sfxAudio.ignoreListenerPause = true;
            sfxAudio.outputAudioMixerGroup = CROW.Audio.SfxManager.GetMixerGroup("SFX_Combat");

            clipFreezeBass = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.TimeFreeze) ?? BuildSweepClip(340f, 65f, 0.28f, 0.55f);
            clipParryClang = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.CombatDeflect) ?? BuildMetallicClangClip();
            clipGateUnlock = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.VisorReboot) ?? BuildSweepClip(420f, 960f, 0.22f, 0.45f);
        }

        private void PlaySfx(AudioClip clip, float volume)
        {
            if (sfxAudio == null || clip == null) return;
            sfxAudio.PlayOneShot(clip, volume * GameSettingsManager.SfxVolume);
        }

        private static AudioClip BuildSweepClip(float fStart, float fEnd, float duration, float amp)
        {
            const int sr = 22050;
            int samples = Mathf.Max(128, Mathf.RoundToInt(sr * duration));
            float[] data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float freq = Mathf.Lerp(fStart, fEnd, t * t);
                phase += (2f * Mathf.PI * freq) / sr;
                float env = Mathf.Sin(t * Mathf.PI);
                data[i] = Mathf.Sin(phase) * amp * env;
            }
            AudioClip clip = AudioClip.Create("TutSweep", samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildMetallicClangClip()
        {
            const int sr = 22050;
            const float dur = 0.24f;
            int samples = Mathf.RoundToInt(sr * dur);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float time = t * dur;
                float env = Mathf.Exp(-time * 16f);
                float tone = Mathf.Sin(2f * Mathf.PI * 1950f * time) * 0.45f +
                             Mathf.Sin(2f * Mathf.PI * 3120f * time) * 0.35f +
                             Mathf.Sin(2f * Mathf.PI * 680f * time) * 0.20f;
                data[i] = tone * env * 0.7f;
            }
            AudioClip clip = AudioClip.Create("TutClang", samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
