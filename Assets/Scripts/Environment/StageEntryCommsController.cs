using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using CROW.Enemy;
using CROW.Player;
using CROW.UI;

namespace CROW.Environment
{
    /// <summary>
    /// 중간 스테이지(03_Factory_Lower / 04_Factory_Upper)의 논블로킹 HQ 무전 & 적 최초 발견 감청 대사를 제어합니다.
    /// - 스테이지 최초 진입 시 1회만 활성화되며(사망/재시작 시 생략, 타이틀 복귀 시 초기화) 플레이어 조작을 막지 않습니다.
    /// - 적 감청 대사는 실제로 플레이어를 최초로 발견한 적의 머리 위에서 재생되며, 피격/사망 또는 공격 행동 시 즉시 베어져 조각납니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StageEntryCommsController : MonoBehaviour
    {
        private const string TitleSceneName = "00_Title";
        private const string FactoryLowerScene = "03_Factory_Lower";
        private const string FactoryUpperScene = "04_Factory_Upper";

        private static StageEntryCommsController instance;
        private static string lastPlayedStageScene = string.Empty;

        private readonly KatanaDialogueSession dialogueSession = new KatanaDialogueSession();
        private AudioSource radioAudio;
        private Transform playerTransform;

        private string activeStageScene = string.Empty;
        private bool stageEligibleForComms;
        private bool pendingEntryBriefing;
        private float entryBriefingTimer;
        private bool enemyAlertTriggered;
        private EnemyBase queuedSpottingEnemy;
        private EnemyBase activeSpotEnemy;
        private float activeElapsed;

        public static bool IsAnyCommsActive => instance != null && instance.dialogueSession.IsActive;
        public KatanaDialogueSession ActiveDialogue => dialogueSession;
        public EnemyBase ActiveSpotEnemy => activeSpotEnemy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureBootstrapped()
        {
            if (instance != null) return;
            StageEntryCommsController existing = FindFirstObjectByType<StageEntryCommsController>();
            if (existing != null)
            {
                instance = existing;
                DontDestroyOnLoad(existing.gameObject);
                return;
            }

            GameObject go = new GameObject("[StageEntryCommsController]");
            instance = go.AddComponent<StageEntryCommsController>();
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            DontDestroyOnLoad(gameObject);

            radioAudio = gameObject.AddComponent<AudioSource>();
            radioAudio.playOnAwake = false;
            radioAudio.spatialBlend = 0f;
            radioAudio.outputAudioMixerGroup = CROW.Audio.SfxManager.GetMixerGroup("SFX_UI");
            dialogueSession.InitializeAudio(radioAudio);
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
            EnemyBase.OnEnemySpottedPlayerGlobal += HandleEnemySpottedPlayer;
            EnemyBase.OnEnemyDiedGlobal += HandleEnemyDied;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            EnemyBase.OnEnemySpottedPlayerGlobal -= HandleEnemySpottedPlayer;
            EnemyBase.OnEnemyDiedGlobal -= HandleEnemyDied;
        }

        private void Start()
        {
            EvaluateSceneEntry(SceneManager.GetActiveScene().name);
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EvaluateSceneEntry(scene.name);
        }

        private void EvaluateSceneEntry(string sceneName)
        {
            dialogueSession.StopDialogue();
            stageEligibleForComms = false;
            pendingEntryBriefing = false;
            entryBriefingTimer = 0f;
            enemyAlertTriggered = false;
            queuedSpottingEnemy = null;
            activeSpotEnemy = null;
            activeElapsed = 0f;
            playerTransform = null;
            activeStageScene = sceneName ?? string.Empty;

            if (activeStageScene == TitleSceneName)
            {
                lastPlayedStageScene = string.Empty;
                return;
            }

            if (activeStageScene != FactoryLowerScene && activeStageScene != FactoryUpperScene)
            {
                return;
            }

            // 동일 스테이지 재시작(RESTART SECTOR 등) 시 중복 재생 생략
            if (lastPlayedStageScene == activeStageScene)
            {
                return;
            }

            lastPlayedStageScene = activeStageScene;
            stageEligibleForComms = true;

            if (activeStageScene == FactoryLowerScene)
            {
                pendingEntryBriefing = true;
                entryBriefingTimer = 0.25f;
            }
        }

        private void HandleEnemySpottedPlayer(EnemyBase enemy)
        {
            if (!stageEligibleForComms || enemyAlertTriggered || enemy == null || enemy.IsDead || !enemy.gameObject.activeInHierarchy)
            {
                return;
            }

            if (KatanaGameLoopUI.IsBlockingGameplayInput)
            {
                return;
            }

            // 03_Factory_Lower 진입 직후 HQ 무전이 재생 중이면 끝난 뒤 최초 발견 적 대사를 이어서 출력
            if (pendingEntryBriefing || dialogueSession.IsActive)
            {
                if (queuedSpottingEnemy == null || queuedSpottingEnemy.IsDead)
                {
                    queuedSpottingEnemy = enemy;
                }
                return;
            }

            TryBeginSpotComms(enemy);
        }

        private void HandleEnemyDied(EnemyBase enemy)
        {
            if (enemy == null) return;

            if (queuedSpottingEnemy == enemy)
            {
                queuedSpottingEnemy = null;
            }

            if (dialogueSession.IsActive && !dialogueSession.IsPassiveCutPending &&
                dialogueSession.CurrentNodeIsEnemyRadio && activeSpotEnemy == enemy)
            {
                dialogueSession.TriggerPassiveInterrupt();
                activeSpotEnemy = null;
            }
        }

        private void Update()
        {
            if (KatanaGameLoopUI.IsBlockingGameplayInput)
            {
                return;
            }

            float udt = Mathf.Min(0.05f, Time.unscaledDeltaTime);

            if (pendingEntryBriefing)
            {
                entryBriefingTimer -= udt;
                if (entryBriefingTimer <= 0f)
                {
                    pendingEntryBriefing = false;
                    TryBeginEntryBriefing();
                }
                return;
            }

            if (!dialogueSession.IsActive)
            {
                dialogueSession.UpdateSession(udt);
                if (stageEligibleForComms && !enemyAlertTriggered && queuedSpottingEnemy != null)
                {
                    if (!queuedSpottingEnemy.IsDead && queuedSpottingEnemy.gameObject.activeInHierarchy)
                    {
                        TryBeginSpotComms(queuedSpottingEnemy);
                    }
                    else
                    {
                        queuedSpottingEnemy = null;
                    }
                }
                return;
            }

            activeElapsed += udt;
            dialogueSession.UpdateSession(udt);

            if (dialogueSession.IsActive && !dialogueSession.IsPassiveCutPending)
            {
                if (dialogueSession.CurrentNodeIsEnemyRadio &&
                    (activeSpotEnemy == null || activeSpotEnemy.IsDead || !activeSpotEnemy.gameObject.activeInHierarchy))
                {
                    dialogueSession.TriggerPassiveInterrupt();
                    activeSpotEnemy = null;
                }
                else if (activeElapsed >= 0.35f && WasAggressiveActionPressed())
                {
                    dialogueSession.TriggerPassiveInterrupt();
                }
            }
        }

        private static bool WasAggressiveActionPressed()
        {
            if (Mouse.current != null &&
                (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame))
            {
                return true;
            }
            if (Keyboard.current != null &&
                (Keyboard.current.leftShiftKey.wasPressedThisFrame || Keyboard.current.rightShiftKey.wasPressedThisFrame))
            {
                return true;
            }
            return false;
        }

        private bool EnsurePlayerTransform()
        {
            if (playerTransform != null) return true;
            PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
            if (pm == null) return false;
            playerTransform = pm.transform;
            return true;
        }

        private void TryBeginEntryBriefing()
        {
            if (activeStageScene != FactoryLowerScene || !EnsurePlayerTransform()) return;

            var nodes = new KatanaDialogueSession.NodeSpec[]
            {
                new KatanaDialogueSession.NodeSpec
                {
                    SpeakerTransform = playerTransform,
                    SpeakerOffset = new Vector3(0.05f, 2.08f, 0f),
                    SpeakerTag = "HQ // CONTROL",
                    IsRadioComms = true,
                    IsEnemyRadioComms = false,
                    Line = "민간 차량 공장으로 위장한 카르텔 군수 시설이다. 하층 조립 라인을 돌파해 상층으로 올라가라.",
                    InterruptEndTime = 0f,
                    Duration = 3.60f,
                    HasInterruptChoice = false,
                    TimeoutNextNodeIndex = -1
                }
            };

            activeElapsed = 0f;
            dialogueSession.StartDialogue(nodes, playerTransform, null, nonBlocking: true);
        }

        private void TryBeginSpotComms(EnemyBase enemy)
        {
            if (enemy == null || enemy.IsDead || !EnsurePlayerTransform()) return;

            KatanaDialogueSession.NodeSpec[] nodes = BuildEnemySpotNodes(activeStageScene, enemy.transform, playerTransform);
            if (nodes == null || nodes.Length == 0) return;

            enemyAlertTriggered = true;
            queuedSpottingEnemy = null;
            activeSpotEnemy = enemy;
            activeElapsed = 0f;
            dialogueSession.StartDialogue(nodes, playerTransform, null, nonBlocking: true);
        }

        private static KatanaDialogueSession.NodeSpec[] BuildEnemySpotNodes(string sceneName, Transform enemyTf, Transform pTf)
        {
            if (sceneName == FactoryLowerScene)
            {
                return new KatanaDialogueSession.NodeSpec[]
                {
                    new KatanaDialogueSession.NodeSpec
                    {
                        SpeakerTransform = enemyTf,
                        SpeakerOffset = new Vector3(0f, 2.08f, 0f),
                        SpeakerTag = "CARTEL SEC // 감청",
                        IsRadioComms = true,
                        IsEnemyRadioComms = true,
                        Line = "침입자 발견! 정문 신호 두절은 녀석 짓인가— 하층 조립 구역, 전원 전투 배치하라!",
                        InterruptEndTime = 0f,
                        Duration = 3.70f,
                        HasInterruptChoice = false,
                        TimeoutNextNodeIndex = -1
                    }
                };
            }

            if (sceneName == FactoryUpperScene)
            {
                return new KatanaDialogueSession.NodeSpec[]
                {
                    new KatanaDialogueSession.NodeSpec
                    {
                        SpeakerTransform = enemyTf,
                        SpeakerOffset = new Vector3(0f, 2.08f, 0f),
                        SpeakerTag = "CARTEL SEC // 감청",
                        IsRadioComms = true,
                        IsEnemyRadioComms = true,
                        Line = "침입자다! 상층 중장갑 병기 개조 라인 봉쇄! 녀석을 최상층 격납고 앞까지 들이지 마라!!",
                        InterruptEndTime = 0f,
                        Duration = 3.70f,
                        HasInterruptChoice = false,
                        TimeoutNextNodeIndex = 1
                    },
                    new KatanaDialogueSession.NodeSpec
                    {
                        SpeakerTransform = pTf,
                        SpeakerOffset = new Vector3(0.05f, 2.08f, 0f),
                        SpeakerTag = "HQ // CONTROL",
                        IsRadioComms = true,
                        IsEnemyRadioComms = false,
                        Line = "감청 확인… 이건 일반 차량이 아니군. 중장갑 병기 개조 라인이다. 최상층 격납고를 경계해라.",
                        InterruptEndTime = 0f,
                        Duration = 3.80f,
                        HasInterruptChoice = false,
                        TimeoutNextNodeIndex = -1
                    }
                };
            }

            return null;
        }

        private void OnGUI()
        {
            if (KatanaGameLoopUI.IsPaused || KatanaGameLoopUI.IsDeathRewindActive || KatanaGameLoopUI.IsTransitioning)
            {
                return;
            }

            GUI.depth = -20;
            float s = Mathf.Clamp(Screen.height / 1080f, 0.72f, 1.35f);
            dialogueSession.DrawGUI(s);
        }
    }
}
