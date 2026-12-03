using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using CROW.CameraSystem;
using CROW.Combat;
using CROW.Environment;
using CROW.Player;
using CROW.UI;

namespace CROW.Boss
{
    /// <summary>
    /// 05_Boss_Prototype 카타나 제로(Katana ZERO) 스타일 펜트하우스 대치·대화·처단·VHS 엔딩 컨트롤러.
    /// - 집무실 진입 시 카메라 줌인·프레이밍과 함께 공장주와의 실시간 분기 대화(선택지 + 말 끊기 인터럽트 + 붉은 타이머 게이지)가 진행됩니다.
    /// - 대화 도중 어느 순간에든 공격하여 처단할 수 있으며, 참격과 동시에 픽셀 말풍선과 한글 글자가 색수차 잔상을 남기며 산산조각 나 흩어집니다.
    /// - 처단 완료 후 미니멀한 카타나 제로 VHS 캠코더 정지 화면(MISSION COMPLETE)으로 전환됩니다.
    /// </summary>
    [RequireComponent(typeof(BoxCollider2D))]
    public class FactoryOwnerEndingController : MonoBehaviour, IDamageable
    {
        private static FactoryOwnerEndingController instance;
        public static FactoryOwnerEndingController Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = Object.FindFirstObjectByType<FactoryOwnerEndingController>();
                }
                return instance;
            }
            private set => instance = value;
        }

        [Header("East Blast Door & Console")]
        [SerializeField] private Transform consoleTransform;
        [SerializeField] private SpriteRenderer consoleRenderer;
        [SerializeField] private Sprite lockedConsoleSprite;
        [SerializeField] private Sprite unlockedConsoleSprite;
        [SerializeField] private Transform eastBlastDoorTransform;
        [SerializeField] private Collider2D eastBlastDoorCollider;
        [SerializeField] private float consoleInteractRadius = 3.2f;
        [SerializeField] private float doorSlideDistance = 4.6f;
        [SerializeField] private float doorOpenDuration = 0.85f;

        [Header("Factory Owner Visuals")]
        [SerializeField] private SpriteRenderer ownerRenderer;
        [SerializeField] private Sprite idleSprite;
        [SerializeField] private Sprite cowerBegSprite;
        [SerializeField] private Sprite deadSprite;

        [Header("Camera Bounds (Expanded to Neo-Noir Penthouse Office)")]
        [SerializeField] private Vector2 expandedBoundsMin = new Vector2(101.5f, 52.30f);
        [SerializeField] private Vector2 expandedBoundsMax = new Vector2(175.5f, 68.30f);

        private struct DialogueChoice
        {
            public string label;
            public string playerReply;
            public float playerReplyDuration;
            public bool isInterrupt;
            public int nextNodeIndex;
        }

        private struct DialogueNode
        {
            public string ownerLine;
            public float duration;
            public float interruptEndTime;
            public int timeoutNextNode;
            public string timeoutPlayerGlare;
            public bool isPostDialogueFreeMove;
            public bool hasInterruptChoice;
            public DialogueChoice interruptChoice;
            public DialogueChoice[] patienceChoices;
        }

        private static readonly DialogueNode[] DialogueGraph =
        {
            // 0: Intro confrontation
            new DialogueNode
            {
                ownerLine = "잠, 잠깐만! 칼부터 치워! 난 그저 위에서 시키는 대로—",
                duration = 5.4f,
                interruptEndTime = 2.15f,
                timeoutNextNode = 3,
                timeoutPlayerGlare = "…",
                isPostDialogueFreeMove = false,
                hasInterruptChoice = true,
                interruptChoice = new DialogueChoice
                {
                    label = "닥쳐. 누가 시켰나?",
                    playerReply = "닥쳐. 누가 시켰지?",
                    playerReplyDuration = 0.90f,
                    isInterrupt = true,
                    nextNodeIndex = 1
                },
                patienceChoices = new[]
                {
                    new DialogueChoice
                    {
                        label = "계속 지껄여 봐.",
                        playerReply = "그래서? 누가 시켰지?",
                        playerReplyDuration = 0.85f,
                        isInterrupt = false,
                        nextNodeIndex = 2
                    },
                    new DialogueChoice
                    {
                        label = "변명은 듣고 싶지 않다.",
                        playerReply = "변명은 필요 없다.",
                        playerReplyDuration = 0.82f,
                        isInterrupt = false,
                        nextNodeIndex = 2
                    }
                }
            },
            // 1: Interrupted interrogation branch
            new DialogueNode
            {
                ownerLine = "그, 그건 말 못 해! 가족들까지 위험해져… 대신 금고 자금을 전부—",
                duration = 5.2f,
                interruptEndTime = 2.15f,
                timeoutNextNode = 4,
                timeoutPlayerGlare = "…시간 낭비군.",
                isPostDialogueFreeMove = false,
                hasInterruptChoice = true,
                interruptChoice = new DialogueChoice
                {
                    label = "입 다물어. 이제 끝이다.",
                    playerReply = "상관없어. 끝이다.",
                    playerReplyDuration = 0.82f,
                    isInterrupt = true,
                    nextNodeIndex = 4
                },
                patienceChoices = new[]
                {
                    new DialogueChoice
                    {
                        label = "돈으로는 못 사.",
                        playerReply = "돈으로는 못 산다.",
                        playerReplyDuration = 0.80f,
                        isInterrupt = false,
                        nextNodeIndex = 4
                    },
                    new DialogueChoice
                    {
                        label = "네 거래는 끝났다.",
                        playerReply = "거래는 끝났다.",
                        playerReplyDuration = 0.78f,
                        isInterrupt = false,
                        nextNodeIndex = 4
                    }
                }
            },
            // 2: Bribe panic branch
            new DialogueNode
            {
                ownerLine = "도, 돈인가?! 금고에 있는 걸 전부 주겠네! 원하는 만큼 다 가져가!",
                duration = 5.2f,
                interruptEndTime = 2.10f,
                timeoutNextNode = 4,
                timeoutPlayerGlare = "…추하군.",
                isPostDialogueFreeMove = false,
                hasInterruptChoice = true,
                interruptChoice = new DialogueChoice
                {
                    label = "닥쳐. 필요 없어.",
                    playerReply = "목숨 값은 이미 치렀어.",
                    playerReplyDuration = 0.85f,
                    isInterrupt = true,
                    nextNodeIndex = 4
                },
                patienceChoices = new[]
                {
                    new DialogueChoice
                    {
                        label = "구걸은 그만해.",
                        playerReply = "구걸은 그만해.",
                        playerReplyDuration = 0.78f,
                        isInterrupt = false,
                        nextNodeIndex = 4
                    },
                    new DialogueChoice
                    {
                        label = "내가 원하는 건 목숨뿐이다.",
                        playerReply = "원하는 건 네 목숨이다.",
                        playerReplyDuration = 0.82f,
                        isInterrupt = false,
                        nextNodeIndex = 4
                    }
                }
            },
            // 3: Silent glare reaction branch
            new DialogueNode
            {
                ownerLine = "왜, 왜 아무 말도 안 하는 거야?! 그 눈빛… 진짜로 죽일 셈인가?!",
                duration = 5.0f,
                interruptEndTime = 2.05f,
                timeoutNextNode = 4,
                timeoutPlayerGlare = "…",
                isPostDialogueFreeMove = false,
                hasInterruptChoice = true,
                interruptChoice = new DialogueChoice
                {
                    label = "말이 너무 많군.",
                    playerReply = "이제 끝이다.",
                    playerReplyDuration = 0.78f,
                    isInterrupt = true,
                    nextNodeIndex = 4
                },
                patienceChoices = new[]
                {
                    new DialogueChoice
                    {
                        label = "이제 끝낼 시간이다.",
                        playerReply = "끝낼 시간이다.",
                        playerReplyDuration = 0.78f,
                        isInterrupt = false,
                        nextNodeIndex = 4
                    },
                    new DialogueChoice
                    {
                        label = "마지막 기도나 해.",
                        playerReply = "기도나 해.",
                        playerReplyDuration = 0.78f,
                        isInterrupt = false,
                        nextNodeIndex = 4
                    }
                }
            },
            // 4: Post-dialogue terminal state (conversation ended: owner keeps begging, player moves/slashes freely)
            new DialogueNode
            {
                ownerLine = "으아아악! 오지 마! 살려줘… 제발 칼을 거둬줘—!!",
                duration = 3.5f,
                interruptEndTime = 0f,
                timeoutNextNode = 4,
                timeoutPlayerGlare = string.Empty,
                isPostDialogueFreeMove = true,
                hasInterruptChoice = false,
                interruptChoice = default,
                patienceChoices = System.Array.Empty<DialogueChoice>()
            }
        };

        private static readonly string[] CrimsonKeywords = { "칼", "말 못 해", "위험", "죽일", "으아아악", "살려줘", "제발", "죽어", "쏘지 마" };
        private static readonly string[] YellowKeywords = { "돈", "금고", "자금", "전부", "원하는" };

        private enum EndingPhase
        {
            None = 0,
            Dialogue = 1,
            FinalDecision = 2,
            PickUpWalk = 3,
            PickUpKneel = 4,
            PickUpRaise = 5,
            FirstPersonPovAim = 6,
            FirstPersonPovShot = 7,
            HesitateEnemyGrab = 8,
            Executed = 9
        }

        private static readonly string[] FinalDecisionLabels =
        {
            "바닥에 있는 총을 집는다",
            "망설인다"
        };

        private struct ShatteredGlyph
        {
            public string text;
            public Vector2 pos;
            public Vector2 prevPos1;
            public Vector2 prevPos2;
            public Vector2 vel;
            public float angle;
            public float angularVel;
            public float scale;
            public float w;
            public float h;
            public int fontSize;
            public Color color;
            public float life;
            public float maxLife;
            public bool bounced;
        }

        private struct ShatteredBubbleShard
        {
            public Vector2 pos;
            public Vector2 size;
            public Vector2 vel;
            public float angle;
            public float angularVel;
            public Color color;
            public float life;
            public float maxLife;
        }

        private readonly List<ShatteredGlyph> shatteredGlyphs = new List<ShatteredGlyph>(96);
        private readonly List<ShatteredBubbleShard> shatteredShards = new List<ShatteredBubbleShard>(72);
        private readonly List<KatanaDialogueSession.LaidOutGlyph> layoutScratch = new List<KatanaDialogueSession.LaidOutGlyph>(96);
        private readonly List<KatanaDialogueSession.LaidOutGlyph> lastOwnerGlyphs = new List<KatanaDialogueSession.LaidOutGlyph>(96);
        private readonly List<KatanaDialogueSession.LaidOutGlyph> lastPlayerGlyphs = new List<KatanaDialogueSession.LaidOutGlyph>(48);
        private readonly Rect[] cachedChoiceRects = new Rect[3];
        private readonly DialogueChoice[] phaseChoiceScratch = new DialogueChoice[3];
        private readonly string[] choiceLabelScratch = new string[3];

        private Vector3 doorClosedLocalPos;
        private Vector3 ownerInitialWorldPos;
        private bool initialPosCached;

        private bool isConsoleActivated;
        private bool isDoorFullyOpen;
        private float doorOpenProgress;

        private bool isCowering;
        private bool isOwnerDead;
        private bool dialogueZoomApplied;
        private bool dialogueControlsBlocked;
        private bool hasTriggeredAutoDash;
        private bool hasLockedAutoAim;

        private EndingPhase endingPhase = EndingPhase.None;
        private float phaseTimer;
        private bool pickupWalkMovedRight = true;

        // Dropped pistol prop + overlay sprites + 1st-person POV state
        private GameObject droppedPistolObj;
        private SpriteRenderer droppedPistolRenderer;
        private Vector3 droppedPistolPos;
        private Vector2 droppedPistolVel;
        private float droppedPistolAngle;
        private float droppedPistolAngVel;
        private bool droppedPistolLanded;
        private int droppedPistolBounceCount;

        private SpriteRenderer playerSpriteRenderer;
        private GameObject crowOverlayObj;
        private SpriteRenderer crowOverlayRenderer;

        private LineRenderer enemyLaserLine;
        private bool enemyGrabbedPistol;
        private bool playedLaserBeep;
        private bool playedDashChargeSfx;
        private bool playedPickupSfx;
        private bool playedRaiseSfx;

        private float povRecoil;
        private float povShotTimer;
        private float povFadeInAlpha;
        private bool povShotExecutedDamage;

        private Sprite aimGunSprite;
        private Sprite crowPickGunSprite;
        private Sprite crowRaisePistolSprite;
        private Sprite droppedPistolSprite;
        private Texture2D povOwnerTex;
        private Texture2D povHandTex;

        private int currentNodeIndex;
        private float nodeTimer;
        private int visibleCharCount;
        private int prevBlipCharCount;
        private int selectedChoiceIndex;
        private int hoveredChoiceIndex = -1;
        private int activeChoiceCount;
        private bool enteredPatiencePhase;

        // Player reply / cut-off interrupt beat before transitioning to next NPC node
        private bool inPlayerReplyBeat;
        private float playerReplyTimer;
        private float playerReplyDuration;
        private string activePlayerLine = string.Empty;
        private string frozenCutOwnerLine = string.Empty;
        private int pendingNextNodeIndex = -1;
        private float interruptGlitchTimer;

        private Rect lastOwnerBubbleRect;
        private Rect lastPlayerBubbleRect;
        private int lastOwnerGlyphNode = -1;
        private int lastOwnerTextPx = 34;
        private float lastOwnerLineH = 48f;
        private int lastPlayerTextPx = 34;
        private float lastPlayerLineH = 48f;
        private Vector2 lastBubbleCenterScreen;
        private float bubbleSlashStreakTimer;
        private float bubbleSlashDirX = 1f;

        private GUIStyle cachedBubbleTextStyle;
        private int cachedBubbleFontSize = -1;
        private GUIStyle cachedCompactTextStyle;
        private int cachedCompactFontSize = -1;

        private float silhouetteFlashTimer;
        private float endingSequenceTimer;
        private float endingFadeAlpha;
        private bool showEndingScreen;

        private float battleStartTime;
        private float clearDurationSeconds;
        private static int s_BossRetryCount;

        private Transform playerTransform;
        private BoxCollider2D ownerTriggerCollider;
        private Hurtbox ownerHurtbox;
        private AudioSource uiAudioSource;

        public OwnerType Owner => OwnerType.Enemy;
        public bool IsDead => isOwnerDead;
        public bool IsConsoleActivated => isConsoleActivated;
        public bool IsDoorFullyOpen => isDoorFullyOpen;
        public bool IsOwnerExecuted => isOwnerDead;
        public bool IsDialogueActive => isCowering && !isOwnerDead;

        private int GetCurrentPhaseChoices(DialogueNode node, out bool isRedInterruptPhase)
        {
            if (node.isPostDialogueFreeMove)
            {
                isRedInterruptPhase = false;
                return 0;
            }

            if (node.hasInterruptChoice && nodeTimer < node.interruptEndTime)
            {
                isRedInterruptPhase = true;
                phaseChoiceScratch[0] = node.interruptChoice;
                return 1;
            }

            isRedInterruptPhase = false;
            if (node.patienceChoices == null || node.patienceChoices.Length == 0)
            {
                return 0;
            }

            int n = Mathf.Min(node.patienceChoices.Length, phaseChoiceScratch.Length);
            for (int i = 0; i < n; i++)
            {
                phaseChoiceScratch[i] = node.patienceChoices[i];
            }
            return n;
        }

        private static Texture2D s_SolidTex;
        private static AudioClip s_OwnerBlipClip;
        private static AudioClip s_PlayerBlipClip;
        private static AudioClip s_InterruptZapClip;
        private static AudioClip s_ChoiceTickClip;
        private static AudioClip s_ShatterExecClip;
        private static AudioClip s_GunDropClip;
        private static AudioClip s_GunPickupClip;
        private static AudioClip s_PistolShotClip;
        private static AudioClip s_EnemyLaserBeepClip;
        private static AudioClip s_DashChargeClip;

        private static Texture2D GetSolidTex()
        {
            if (s_SolidTex != null) return s_SolidTex;
            s_SolidTex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            s_SolidTex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            s_SolidTex.Apply();
            return s_SolidTex;
        }

        private static AudioClip CreateToneClip(string name, float freqStart, float freqEnd, float duration, float gain, bool addNoise)
        {
            const int sampleRate = 22050;
            int samples = Mathf.Max(64, Mathf.RoundToInt(sampleRate * duration));
            float[] data = new float[samples];
            float phase = 0f;
            System.Random rng = new System.Random(name.GetHashCode());
            for (int i = 0; i < samples; i++)
            {
                float u = i / (float)(samples - 1);
                float freq = Mathf.Lerp(freqStart, freqEnd, u);
                phase += (2f * Mathf.PI * freq) / sampleRate;
                float env = (1f - u) * (1f - u);
                float wave = Mathf.Sign(Mathf.Sin(phase)) * 0.55f + Mathf.Sin(phase) * 0.45f;
                if (addNoise)
                {
                    float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                    wave = Mathf.Lerp(wave, noise, 0.55f);
                }
                data[i] = wave * env * gain;
            }
            AudioClip clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void EnsureAudioClips()
        {
            if (uiAudioSource == null)
            {
                uiAudioSource = GetComponent<AudioSource>();
                if (uiAudioSource == null)
                {
                    uiAudioSource = gameObject.AddComponent<AudioSource>();
                }
                uiAudioSource.playOnAwake = false;
                uiAudioSource.spatialBlend = 0f;
                uiAudioSource.volume = 1f;
            }
            if (s_OwnerBlipClip == null) s_OwnerBlipClip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.DlgBlipOwner) ?? CreateToneClip("KZ_OwnerBlip", 365f, 320f, 0.032f, 0.22f, false);
            if (s_PlayerBlipClip == null) s_PlayerBlipClip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.DlgBlipPlayer) ?? CreateToneClip("KZ_PlayerBlip", 175f, 150f, 0.038f, 0.28f, false);
            if (s_InterruptZapClip == null) s_InterruptZapClip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.DlgInterrupt) ?? CreateToneClip("KZ_InterruptZap", 960f, 210f, 0.14f, 0.40f, true);
            if (s_ChoiceTickClip == null) s_ChoiceTickClip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.DlgChoiceTick) ?? CreateToneClip("KZ_ChoiceTick", 640f, 520f, 0.035f, 0.24f, false);
            if (s_ShatterExecClip == null) s_ShatterExecClip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.DlgInterrupt) ?? CreateToneClip("KZ_ShatterExec", 190f, 48f, 0.28f, 0.55f, true);
            if (s_GunDropClip == null) s_GunDropClip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.UiDeskThud) ?? CreateToneClip("KZ_GunDrop", 240f, 95f, 0.09f, 0.42f, true);
            if (s_GunPickupClip == null) s_GunPickupClip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.EnemySmgReload) ?? CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.UiClick) ?? CreateToneClip("KZ_GunPickup", 520f, 880f, 0.08f, 0.36f, false);
            if (s_PistolShotClip == null) s_PistolShotClip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.EnemyPistol) ?? CreateToneClip("KZ_PistolShot", 260f, 55f, 0.24f, 0.65f, true);
            if (s_EnemyLaserBeepClip == null) s_EnemyLaserBeepClip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.EnemyLaserBeep) ?? CreateToneClip("KZ_LaserBeep", 1420f, 1180f, 0.07f, 0.34f, false);
            if (s_DashChargeClip == null) s_DashChargeClip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.DashSlashCharge) ?? CreateToneClip("KZ_DashCharge", 440f, 960f, 0.16f, 0.36f, false);
        }

        private void EnsureEndingVisuals()
        {
            if (aimGunSprite == null) aimGunSprite = Resources.Load<Sprite>("Ending/FactoryOwner_AimGun");
            if (crowPickGunSprite == null) crowPickGunSprite = Resources.Load<Sprite>("Ending/Crow_PickGun");
            if (crowRaisePistolSprite == null) crowRaisePistolSprite = Resources.Load<Sprite>("Ending/Crow_RaisePistol");
            if (droppedPistolSprite == null) droppedPistolSprite = Resources.Load<Sprite>("Ending/Penthouse_DroppedPistol");
            if (povOwnerTex == null) povOwnerTex = Resources.Load<Texture2D>("Ending/Ending_POV_OwnerTerrified");
            if (povHandTex == null) povHandTex = Resources.Load<Texture2D>("Ending/Ending_POV_CrowPistolHand");
        }

        private void PlayUiSound(AudioClip clip, float pitch = 1f)
        {
            if (!Application.isPlaying || clip == null) return;
            EnsureAudioClips();
            uiAudioSource.pitch = pitch;
            float baseGain = (clip == s_InterruptZapClip || clip == s_ShatterExecClip || clip == s_PistolShotClip) ? 0.95f : 0.55f;
            uiAudioSource.PlayOneShot(clip, baseGain * CROW.UI.GameSettingsManager.EffectiveSfxGain);
        }

        public void Configure(
            Transform consoleTr,
            SpriteRenderer consoleSr,
            Sprite lockedConsoleSpr,
            Sprite unlockedConsoleSpr,
            Transform eastDoorTr,
            Collider2D eastDoorCol,
            SpriteRenderer ownerSr,
            Sprite ownerIdleSpr,
            Sprite ownerBegSpr,
            Sprite ownerDeadSpr)
        {
            consoleTransform = consoleTr;
            consoleRenderer = consoleSr;
            lockedConsoleSprite = lockedConsoleSpr;
            unlockedConsoleSprite = unlockedConsoleSpr;
            eastBlastDoorTransform = eastDoorTr;
            eastBlastDoorCollider = eastDoorCol;
            ownerRenderer = ownerSr;
            idleSprite = ownerIdleSpr;
            cowerBegSprite = ownerBegSpr;
            deadSprite = ownerDeadSpr;

            initialPosCached = false;
            CacheInitialPositions();
        }

        private void Awake()
        {
            Instance = this;
            CacheInitialPositions();
            EnsureHurtboxSetup();
            EnsureAudioClips();
            battleStartTime = Time.time;
        }

        private void OnDestroy()
        {
            RestorePlayerSpriteRenderer();
            SetDialogueControlsBlocked(false);
            if (dialogueZoomApplied && CameraFollow.Instance != null)
            {
                CameraFollow.Instance.PopZoomOverride();
                dialogueZoomApplied = false;
            }
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void CacheInitialPositions()
        {
            if (initialPosCached) return;
            if (eastBlastDoorTransform != null)
            {
                doorClosedLocalPos = eastBlastDoorTransform.localPosition;
            }
            ownerInitialWorldPos = transform.position;
            initialPosCached = true;
        }

        private void EnsureHurtboxSetup()
        {
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            if (enemyLayer != -1)
            {
                gameObject.layer = enemyLayer;
            }

            ownerTriggerCollider = GetComponent<BoxCollider2D>();
            if (ownerTriggerCollider != null)
            {
                ownerTriggerCollider.isTrigger = true;
                ownerTriggerCollider.size = new Vector2(1.15f, 1.85f);
                ownerTriggerCollider.offset = new Vector2(0f, 0.92f);
            }

            ownerHurtbox = GetComponent<Hurtbox>();
            if (ownerHurtbox == null)
            {
                ownerHurtbox = gameObject.AddComponent<Hurtbox>();
            }
        }

        public static void NotifyRetryIncrement()
        {
            s_BossRetryCount++;
        }

        public void ResetEndingState()
        {
            CacheInitialPositions();
            EnsureHurtboxSetup();

            RestorePlayerSpriteRenderer();
            DespawnDroppedPistol();
            HideEnemyAimLaser();
            SetDialogueControlsBlocked(false);
            if (dialogueZoomApplied && CameraFollow.Instance != null)
            {
                CameraFollow.Instance.PopZoomOverride();
                dialogueZoomApplied = false;
            }

            isConsoleActivated = false;
            isDoorFullyOpen = false;
            doorOpenProgress = 0f;

            isCowering = false;
            isOwnerDead = false;
            endingPhase = EndingPhase.None;
            phaseTimer = 0f;
            enemyGrabbedPistol = false;
            playedLaserBeep = false;
            playedDashChargeSfx = false;
            playedPickupSfx = false;
            playedRaiseSfx = false;
            povRecoil = 0f;
            povShotTimer = 0f;
            povFadeInAlpha = 0f;
            povShotExecutedDamage = false;
            currentNodeIndex = 0;
            nodeTimer = 0f;
            visibleCharCount = 0;
            prevBlipCharCount = 0;
            selectedChoiceIndex = 0;
            hoveredChoiceIndex = -1;
            activeChoiceCount = 0;
            enteredPatiencePhase = false;
            hasTriggeredAutoDash = false;
            hasLockedAutoAim = false;
            inPlayerReplyBeat = false;
            playerReplyTimer = 0f;
            activePlayerLine = string.Empty;
            frozenCutOwnerLine = string.Empty;
            pendingNextNodeIndex = -1;
            interruptGlitchTimer = 0f;
            lastOwnerGlyphNode = -1;
            lastOwnerGlyphs.Clear();
            lastPlayerGlyphs.Clear();

            shatteredGlyphs.Clear();
            shatteredShards.Clear();
            bubbleSlashStreakTimer = 0f;

            silhouetteFlashTimer = 0f;
            endingSequenceTimer = 0f;
            endingFadeAlpha = 0f;
            showEndingScreen = false;
            battleStartTime = Time.time;

            if (consoleRenderer != null && lockedConsoleSprite != null)
            {
                consoleRenderer.sprite = lockedConsoleSprite;
            }

            if (eastBlastDoorTransform != null)
            {
                eastBlastDoorTransform.gameObject.SetActive(true);
                eastBlastDoorTransform.localPosition = doorClosedLocalPos;
            }
            if (eastBlastDoorCollider != null)
            {
                eastBlastDoorCollider.enabled = true;
            }

            transform.position = ownerInitialWorldPos;
            if (ownerRenderer != null)
            {
                ownerRenderer.enabled = true;
                if (idleSprite != null) ownerRenderer.sprite = idleSprite;
                ownerRenderer.color = Color.white;
            }
            if (ownerTriggerCollider != null)
            {
                ownerTriggerCollider.enabled = true;
            }

            CombatBloodVfx.DespawnCorpsePool(transform);
        }

        public bool IsPlayerNearConsole()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return false;
            Vector2 consolePos = consoleTransform != null ? (Vector2)consoleTransform.position : new Vector2(155.2f, 52.8f);
            return Vector2.Distance(playerTransform.position, consolePos) <= consoleInteractRadius;
        }

        private static bool TryGetPointerGuiPos(out Vector2 guiPos)
        {
            if (Mouse.current == null)
            {
                guiPos = default;
                return false;
            }
            Vector2 mp = Mouse.current.position.ReadValue();
            guiPos = new Vector2(mp.x, Screen.height - mp.y);
            return true;
        }

        public bool IsPointerOverDialogueChoice()
        {
            if (!IsDialogueActive) return false;
            if (endingPhase == EndingPhase.FirstPersonPovAim || endingPhase == EndingPhase.FirstPersonPovShot)
            {
                return true;
            }
            if (inPlayerReplyBeat || activeChoiceCount <= 0) return false;
            if (!TryGetPointerGuiPos(out Vector2 guiPos)) return false;
            for (int i = 0; i < activeChoiceCount; i++)
            {
                if (cachedChoiceRects[i].Contains(guiPos))
                {
                    return true;
                }
            }
            return false;
        }

        public bool InteractOpenEastDoor()
        {
            if (isConsoleActivated) return true;

            var enc = BossRoomEncounterController.Instance;
            var boss = Object.FindFirstObjectByType<BossSecurityRobot>();
            bool bossDefeated = (enc != null && enc.EncounterCompleted) || (boss != null && boss.IsDead);
            if (!bossDefeated) return false;

            isConsoleActivated = true;
            if (consoleRenderer != null && unlockedConsoleSprite != null)
            {
                consoleRenderer.sprite = unlockedConsoleSprite;
            }

            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.SetBounds(true, expandedBoundsMin, expandedBoundsMax, transform, 0.35f);
                CameraFollow.Instance.PopZoomOverride();
                CameraFollow.Instance.Shake(0.20f, 0.30f);
            }

            if (Application.isPlaying)
            {
                Vector2 sparkPos = consoleTransform != null ? (Vector2)consoleTransform.position + new Vector2(0f, 1.1f) : new Vector2(155.2f, 53.9f);
                Hitbox.SpawnSparkEffect(sparkPos, new Color(0.25f, 1.0f, 0.65f, 1f), 0.75f, 0.20f);
            }

            Debug.Log("<color=#00FF88>[FactoryOwnerEnding] ★ 동쪽 사령실 방폭문 잠금 해제! 네오 누아르 펜트하우스가 개방되었습니다. ★</color>");
            return true;
        }

        public void ForceJumpToEndingConfrontation()
        {
            ResetEndingState();

            if (TimeController.Instance != null)
            {
                TimeController.Instance.ResetTimeScale();
            }
            else
            {
                Time.timeScale = 1f;
            }
            Projectile.DespawnAll();
            BossShockwave.DespawnAll();

            isConsoleActivated = true;
            isDoorFullyOpen = true;
            doorOpenProgress = 1f;
            if (consoleRenderer != null && unlockedConsoleSprite != null)
            {
                consoleRenderer.sprite = unlockedConsoleSprite;
            }
            if (eastBlastDoorTransform != null)
            {
                eastBlastDoorTransform.localPosition = doorClosedLocalPos + Vector3.up * doorSlideDistance;
            }
            if (eastBlastDoorCollider != null)
            {
                eastBlastDoorCollider.enabled = false;
            }

            FindPlayerIfNeeded();
            if (playerTransform != null)
            {
                var pm = playerTransform.GetComponent<PlayerMovement>();
                if (pm != null)
                {
                    pm.SetScriptedHorizontalWalk(false);
                    pm.FacingDirection = 1f;
                }
                playerTransform.position = new Vector3(ownerInitialWorldPos.x - 3.35f, ownerInitialWorldPos.y, playerTransform.position.z);
                var rb = playerTransform.GetComponent<Rigidbody2D>();
                if (rb != null)
                {
                    rb.linearVelocity = Vector2.zero;
                }
            }

            BeginDialogueConfrontation();

            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.SnapToTarget();
            }
            Debug.Log("<color=#00E5FF>[FactoryOwnerEnding] ★ [F7] 엔딩씬(집무실 대치) 즉시 워프 완료! ★</color>");
        }

        private void FindPlayerIfNeeded()
        {
            if (playerTransform != null) return;
            var pm = Object.FindFirstObjectByType<PlayerMovement>();
            if (pm != null) playerTransform = pm.transform;
        }

        private void SetDialogueControlsBlocked(bool blocked)
        {
            if (dialogueControlsBlocked == blocked) return;
            dialogueControlsBlocked = blocked;

            FindPlayerIfNeeded();
            if (playerTransform == null) return;

            var pm = playerTransform.GetComponent<PlayerMovement>();
            var pa = playerTransform.GetComponent<PlayerAttack>();
            var pd = playerTransform.GetComponent<PlayerDodge>();
            var pds = playerTransform.GetComponent<PlayerSkill_DashSlash>();

            if (pm != null) pm.IsInputBlocked = blocked;
            if (pa != null) pa.IsInputBlocked = blocked;
            if (pd != null) pd.IsInputBlocked = blocked;
            if (pds != null)
            {
                pds.IsInputBlocked = blocked;
                pds.CancelAiming();
            }

            if (blocked)
            {
                var rb = playerTransform.GetComponent<Rigidbody2D>();
                if (rb != null)
                {
                    rb.linearVelocity = new Vector2(0f, Mathf.Min(rb.linearVelocity.y, 0f));
                }
            }
        }

        private void BeginDialogueConfrontation()
        {
            EnsureAudioClips();
            EnsureEndingVisuals();

            isCowering = true;
            endingPhase = EndingPhase.Dialogue;
            phaseTimer = 0f;
            currentNodeIndex = 0;
            nodeTimer = 0f;
            visibleCharCount = 1;
            prevBlipCharCount = 0;
            selectedChoiceIndex = 0;
            hoveredChoiceIndex = -1;
            activeChoiceCount = 0;
            enteredPatiencePhase = false;
            hasTriggeredAutoDash = false;
            hasLockedAutoAim = false;
            inPlayerReplyBeat = false;
            frozenCutOwnerLine = string.Empty;
            enemyGrabbedPistol = false;
            playedLaserBeep = false;
            playedDashChargeSfx = false;
            playedPickupSfx = false;
            playedRaiseSfx = false;
            povRecoil = 0f;
            povShotTimer = 0f;
            povFadeInAlpha = 0f;
            povShotExecutedDamage = false;

            SetDialogueControlsBlocked(true);

            if (ownerRenderer != null && cowerBegSprite != null)
            {
                ownerRenderer.sprite = cowerBegSprite;
            }

            SpawnDroppedPistol();

            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.SetBounds(true, expandedBoundsMin, expandedBoundsMax, transform, 0.42f);
                if (!dialogueZoomApplied)
                {
                    CameraFollow.Instance.PushDialogueZoom(4.05f);
                    dialogueZoomApplied = true;
                }
            }
        }

        private void SpawnDroppedPistol()
        {
            EnsureEndingVisuals();
            if (droppedPistolSprite == null) return;

            if (droppedPistolObj == null)
            {
                droppedPistolObj = new GameObject("Penthouse_DroppedPistol");
                droppedPistolRenderer = droppedPistolObj.AddComponent<SpriteRenderer>();
            }
            droppedPistolObj.SetActive(true);
            droppedPistolRenderer.sprite = droppedPistolSprite;
            if (ownerRenderer != null)
            {
                droppedPistolRenderer.sortingLayerID = ownerRenderer.sortingLayerID;
                droppedPistolRenderer.sortingOrder = ownerRenderer.sortingOrder + 2;
            }

            droppedPistolPos = ownerInitialWorldPos + new Vector3(-0.38f, 1.05f, 0f);
            droppedPistolVel = new Vector2(-2.25f, 2.35f);
            droppedPistolAngle = 35f;
            droppedPistolAngVel = -540f;
            droppedPistolLanded = false;
            droppedPistolBounceCount = 0;
            droppedPistolObj.transform.position = droppedPistolPos;
            droppedPistolObj.transform.rotation = Quaternion.Euler(0f, 0f, droppedPistolAngle);
            droppedPistolObj.transform.localScale = Vector3.one * 0.92f;
        }

        private void DespawnDroppedPistol()
        {
            if (droppedPistolObj != null)
            {
                droppedPistolObj.SetActive(false);
            }
        }

        private void UpdateDroppedPistol(float dt)
        {
            if (droppedPistolObj == null || !droppedPistolObj.activeSelf) return;

            float floorY = ownerInitialWorldPos.y + 0.02f;
            if (!droppedPistolLanded)
            {
                droppedPistolVel.y -= 13.5f * dt;
                droppedPistolPos.x += droppedPistolVel.x * dt;
                droppedPistolPos.y += droppedPistolVel.y * dt;
                droppedPistolAngle += droppedPistolAngVel * dt;

                if (droppedPistolPos.y <= floorY)
                {
                    droppedPistolPos.y = floorY;
                    if (droppedPistolBounceCount == 0)
                    {
                        droppedPistolBounceCount = 1;
                        droppedPistolVel.y = 1.35f;
                        droppedPistolVel.x *= 0.42f;
                        droppedPistolAngVel *= 0.35f;
                        PlayUiSound(s_GunDropClip, 1.08f);
                    }
                    else
                    {
                        droppedPistolLanded = true;
                        droppedPistolVel = Vector2.zero;
                        droppedPistolAngle = 0f;
                    }
                }

                droppedPistolObj.transform.position = droppedPistolPos;
                droppedPistolObj.transform.rotation = Quaternion.Euler(0f, 0f, droppedPistolAngle);
            }
            else if (droppedPistolRenderer != null)
            {
                float glint = endingPhase == EndingPhase.FinalDecision
                    ? 0.92f + 0.22f * Mathf.Sin(Time.unscaledTime * 6.5f)
                    : 0.96f;
                droppedPistolRenderer.color = new Color(glint, glint, Mathf.Min(1.2f, glint + 0.08f), 1f);
            }
        }

        private void SetCrowOverlayPose(Sprite poseSprite, bool faceRight)
        {
            FindPlayerIfNeeded();
            if (playerTransform == null || poseSprite == null) return;

            if (playerSpriteRenderer == null)
            {
                playerSpriteRenderer = playerTransform.GetComponentInChildren<SpriteRenderer>();
            }
            if (playerSpriteRenderer != null)
            {
                playerSpriteRenderer.enabled = false;
            }

            if (crowOverlayObj == null)
            {
                crowOverlayObj = new GameObject("CrowEndingPoseOverlay");
                crowOverlayRenderer = crowOverlayObj.AddComponent<SpriteRenderer>();
            }
            crowOverlayObj.SetActive(true);
            crowOverlayRenderer.sprite = poseSprite;
            crowOverlayRenderer.flipX = !faceRight;
            if (playerSpriteRenderer != null)
            {
                crowOverlayRenderer.sortingLayerID = playerSpriteRenderer.sortingLayerID;
                crowOverlayRenderer.sortingOrder = playerSpriteRenderer.sortingOrder + 1;
                crowOverlayObj.transform.position = playerSpriteRenderer.transform.position;
                crowOverlayObj.transform.localScale = playerSpriteRenderer.transform.lossyScale;
            }
            else
            {
                crowOverlayObj.transform.position = playerTransform.position;
                crowOverlayObj.transform.localScale = Vector3.one;
            }
        }

        private void RestorePlayerSpriteRenderer()
        {
            if (playerSpriteRenderer != null)
            {
                playerSpriteRenderer.enabled = true;
            }
            if (crowOverlayObj != null)
            {
                crowOverlayObj.SetActive(false);
            }
        }

        private void UpdateEnemyAimLaser(Vector3 fromWorld, Vector3 toWorld, float intensity)
        {
            if (enemyLaserLine == null)
            {
                GameObject lo = new GameObject("OwnerAimLaser");
                enemyLaserLine = lo.AddComponent<LineRenderer>();
                enemyLaserLine.useWorldSpace = true;
                enemyLaserLine.positionCount = 2;
                enemyLaserLine.material = new Material(Shader.Find("Sprites/Default"));
                enemyLaserLine.sortingOrder = 60;
            }
            enemyLaserLine.gameObject.SetActive(true);
            float pulse = 0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 42f);
            float w = Mathf.Lerp(0.014f, 0.036f, intensity) * pulse;
            enemyLaserLine.startWidth = w;
            enemyLaserLine.endWidth = w * 0.65f;
            Color c = new Color(1.0f, 0.12f, 0.22f, Mathf.Clamp01(0.45f + 0.55f * intensity) * pulse);
            enemyLaserLine.startColor = c;
            enemyLaserLine.endColor = new Color(1.0f, 0.26f, 0.34f, c.a * 0.85f);
            enemyLaserLine.SetPosition(0, fromWorld);
            enemyLaserLine.SetPosition(1, toWorld);
        }

        private void HideEnemyAimLaser()
        {
            if (enemyLaserLine != null)
            {
                enemyLaserLine.gameObject.SetActive(false);
            }
        }

        private void BeginFinalDecision()
        {
            endingPhase = EndingPhase.FinalDecision;
            phaseTimer = 0f;
            currentNodeIndex = DialogueGraph.Length - 1;
            nodeTimer = 0f;
            visibleCharCount = 1;
            prevBlipCharCount = 0;
            selectedChoiceIndex = 0;
            hoveredChoiceIndex = -1;
            activeChoiceCount = 2;
            inPlayerReplyBeat = false;
            frozenCutOwnerLine = string.Empty;
            activePlayerLine = string.Empty;
            SetDialogueControlsBlocked(true);
        }

        private void StartGunExecutionRoute()
        {
            PlayUiSound(s_ChoiceTickClip, 1.05f);
            endingPhase = EndingPhase.PickUpWalk;
            phaseTimer = 0f;
            activeChoiceCount = 0;
            inPlayerReplyBeat = false;
            frozenCutOwnerLine = string.Empty;
            activePlayerLine = string.Empty;
            playedPickupSfx = false;
            playedRaiseSfx = false;
        }

        private void StartHesitateTrapRoute()
        {
            PlayUiSound(s_ChoiceTickClip, 0.82f);
            endingPhase = EndingPhase.HesitateEnemyGrab;
            phaseTimer = 0f;
            activeChoiceCount = 0;
            inPlayerReplyBeat = false;
            frozenCutOwnerLine = string.Empty;
            activePlayerLine = string.Empty;
            enemyGrabbedPistol = false;
            playedLaserBeep = false;
            playedDashChargeSfx = false;
            hasTriggeredAutoDash = false;
            hasLockedAutoAim = false;
        }

        private void SelectDialogueChoice(int choiceIdx)
        {
            DialogueNode node = DialogueGraph[Mathf.Clamp(currentNodeIndex, 0, DialogueGraph.Length - 1)];
            int phaseCount = GetCurrentPhaseChoices(node, out _);
            if (choiceIdx < 0 || choiceIdx >= phaseCount) return;

            DialogueChoice choice = phaseChoiceScratch[choiceIdx];
            bool cutMidSentence = visibleCharCount < node.ownerLine.Length;

            if (cutMidSentence && choice.isInterrupt)
            {
                int safeLen = Mathf.Clamp(visibleCharCount, 2, node.ownerLine.Length);
                frozenCutOwnerLine = node.ownerLine.Substring(0, safeLen).TrimEnd('—', '…', ' ') + "—";
                interruptGlitchTimer = 0.28f;
                SpawnInterruptCutSparks();
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.Shake(0.18f, 0.14f);
                }
                PlayUiSound(s_InterruptZapClip, 1f);
            }
            else
            {
                frozenCutOwnerLine = string.Empty;
                PlayUiSound(s_ChoiceTickClip, 1.05f);
            }

            inPlayerReplyBeat = true;
            playerReplyTimer = 0f;
            playerReplyDuration = Mathf.Max(0.65f, choice.playerReplyDuration);
            activePlayerLine = choice.playerReply;
            pendingNextNodeIndex = choice.nextNodeIndex;
            activeChoiceCount = 0;
        }

        private void AdvanceToNode(int nextIdx)
        {
            int clamped = Mathf.Clamp(nextIdx, 0, DialogueGraph.Length - 1);
            if (clamped >= DialogueGraph.Length - 1)
            {
                BeginFinalDecision();
                return;
            }

            currentNodeIndex = clamped;
            nodeTimer = 0f;
            visibleCharCount = 1;
            prevBlipCharCount = 0;
            selectedChoiceIndex = 0;
            hoveredChoiceIndex = -1;
            activeChoiceCount = 0;
            enteredPatiencePhase = false;
            hasTriggeredAutoDash = false;
            hasLockedAutoAim = false;
            inPlayerReplyBeat = false;
            frozenCutOwnerLine = string.Empty;
            activePlayerLine = string.Empty;

            SetDialogueControlsBlocked(true);
        }

        private void UpdateAutomatedDashAimUi(float aimElapsed)
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return;
            var dashSkill = playerTransform.GetComponent<PlayerSkill_DashSlash>();
            if (dashSkill == null) return;

            float dirX = transform.position.x >= playerTransform.position.x ? 1f : -1f;
            float sweepU = Mathf.Clamp01(aimElapsed / 0.36f);
            float smooth = 1f - (1f - sweepU) * (1f - sweepU);

            Vector2 enemyCenter = new Vector2(transform.position.x, transform.position.y + 0.85f);
            Vector2 startAimPt = new Vector2(playerTransform.position.x + dirX * 1.4f, playerTransform.position.y + 1.45f);
            Vector2 endAimPt = new Vector2(transform.position.x + dirX * 1.45f, playerTransform.position.y + 0.90f);
            Vector2 curAimPt = Vector2.Lerp(startAimPt, endAimPt, smooth);

            bool lockedOn = sweepU >= 0.50f;
            if (lockedOn && !hasLockedAutoAim)
            {
                hasLockedAutoAim = true;
                PlayUiSound(s_ChoiceTickClip, 1.38f);
            }

            dashSkill.UpdateScriptedAimPreview(enemyCenter, curAimPt, lockedOn, true);
        }

        private void ExecuteAutomatedDashSlashFinale()
        {
            hasTriggeredAutoDash = true;
            FindPlayerIfNeeded();

            float dirX = 1f;
            if (playerTransform != null)
            {
                dirX = transform.position.x >= playerTransform.position.x ? 1f : -1f;
                var dashSkill = playerTransform.GetComponent<PlayerSkill_DashSlash>();
                if (dashSkill != null)
                {
                    Vector2 targetCenter = new Vector2(transform.position.x + dirX * 1.45f, playerTransform.position.y + 0.90f);
                    dashSkill.TriggerScriptedDashSlashTo(targetCenter);
                }
            }

            if (!isOwnerDead)
            {
                TakeDamage(new HitInfo
                {
                    Attacker = OwnerType.Player,
                    AttackType = AttackType.Melee,
                    HitDirection = new Vector2(dirX, 0.12f),
                    KnockbackForce = 6f,
                    HitPoint = (Vector2)transform.position + new Vector2(0f, 0.75f)
                });
            }
        }

        private void SpawnInterruptCutSparks()
        {
            if (lastOwnerBubbleRect.width <= 1f) return;
            for (int i = 0; i < 10; i++)
            {
                Vector2 p = new Vector2(
                    lastOwnerBubbleRect.x + Random.Range(lastOwnerBubbleRect.width * 0.4f, lastOwnerBubbleRect.width * 0.95f),
                    lastOwnerBubbleRect.y + Random.Range(10f, lastOwnerBubbleRect.height - 10f));
                shatteredShards.Add(new ShatteredBubbleShard
                {
                    pos = p,
                    size = new Vector2(Random.Range(8f, 22f), Random.Range(3f, 6f)),
                    vel = new Vector2(Random.Range(140f, 380f), Random.Range(-140f, 120f)),
                    angle = Random.Range(-12f, 12f),
                    angularVel = Random.Range(-360f, 360f),
                    color = i % 2 == 0 ? new Color(1.0f, 0.16f, 0.26f, 0.95f) : new Color(0.22f, 0.94f, 1.0f, 0.95f),
                    life = 0.28f,
                    maxLife = 0.28f
                });
            }
        }

        private void HandleChoiceListInput(int count, System.Action<int> onConfirm)
        {
            activeChoiceCount = Mathf.Min(count, cachedChoiceRects.Length);
            if (activeChoiceCount <= 0) return;

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame)
                {
                    onConfirm(0);
                    return;
                }
                if (activeChoiceCount >= 2 && (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame))
                {
                    onConfirm(1);
                    return;
                }
                if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)
                {
                    selectedChoiceIndex = (selectedChoiceIndex + activeChoiceCount - 1) % activeChoiceCount;
                    PlayUiSound(s_ChoiceTickClip, 0.92f);
                }
                if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)
                {
                    selectedChoiceIndex = (selectedChoiceIndex + 1) % activeChoiceCount;
                    PlayUiSound(s_ChoiceTickClip, 0.92f);
                }
                if (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
                {
                    onConfirm(selectedChoiceIndex);
                    return;
                }
            }

            if (!TryGetPointerGuiPos(out Vector2 guiPos)) return;

            int newHover = -1;
            for (int i = 0; i < activeChoiceCount; i++)
            {
                if (cachedChoiceRects[i].Contains(guiPos))
                {
                    newHover = i;
                    break;
                }
            }
            if (newHover != -1 && newHover != hoveredChoiceIndex)
            {
                selectedChoiceIndex = newHover;
                PlayUiSound(s_ChoiceTickClip, 1.1f);
            }
            hoveredChoiceIndex = newHover;

            bool leftClicked = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            if (leftClicked && newHover != -1)
            {
                onConfirm(newHover);
            }
        }

        private void HandleDialogueInput(DialogueNode node)
        {
            if (inPlayerReplyBeat) return;
            int phaseCount = GetCurrentPhaseChoices(node, out _);
            if (phaseCount <= 0)
            {
                activeChoiceCount = 0;
                return;
            }
            HandleChoiceListInput(phaseCount, SelectDialogueChoice);
        }

        private void HandleFinalDecisionInput()
        {
            HandleChoiceListInput(FinalDecisionLabels.Length, idx =>
            {
                if (idx == 0) StartGunExecutionRoute();
                else StartHesitateTrapRoute();
            });
        }

        private void Update()
        {
            FindPlayerIfNeeded();

            var enc = BossRoomEncounterController.Instance;
            var boss = Object.FindFirstObjectByType<BossSecurityRobot>();
            bool bossDefeated = (enc != null && enc.EncounterCompleted) || (boss != null && boss.IsDead);
            float udt = Mathf.Min(0.05f, Time.unscaledDeltaTime);

            // Keep dropped pistol physics & pre-execution interrupt cut sparks ticking smoothly
            if (!isOwnerDead)
            {
                UpdateDroppedPistol(udt);
                UpdateShatteredBubbleAndGlyphs(udt);
            }
            if (interruptGlitchTimer > 0f)
            {
                interruptGlitchTimer -= udt;
            }

            // 1. East Blast Door Console [E] Interaction
            if (bossDefeated && !isConsoleActivated && IsPlayerNearConsole())
            {
                bool ePressed = Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
                if (ePressed)
                {
                    InteractOpenEastDoor();
                }
            }

            // 2. Slide Open East Blast Door
            if (isConsoleActivated && !isDoorFullyOpen)
            {
                doorOpenProgress = Mathf.MoveTowards(doorOpenProgress, 1f, Time.deltaTime / Mathf.Max(0.1f, doorOpenDuration));
                float smooth = doorOpenProgress * doorOpenProgress * (3f - 2f * doorOpenProgress);
                if (eastBlastDoorTransform != null)
                {
                    eastBlastDoorTransform.localPosition = doorClosedLocalPos + Vector3.up * (doorSlideDistance * smooth);
                }
                if (doorOpenProgress >= 0.55f && eastBlastDoorCollider != null && eastBlastDoorCollider.enabled)
                {
                    eastBlastDoorCollider.enabled = false;
                }
                if (doorOpenProgress >= 1f)
                {
                    isDoorFullyOpen = true;
                    if (eastBlastDoorCollider != null) eastBlastDoorCollider.enabled = false;
                }
            }

            // 3. Katana ZERO Interactive Dialogue & Branching Ending Flow
            if (!isOwnerDead)
            {
                if (!isCowering && bossDefeated && isConsoleActivated && playerTransform != null && playerTransform.position.x >= 161.8f)
                {
                    BeginDialogueConfrontation();
                }

                if (isCowering)
                {
                    if (endingPhase != EndingPhase.HesitateEnemyGrab)
                    {
                        float targetX = ownerInitialWorldPos.x + 1.15f;
                        float curX = Mathf.MoveTowards(transform.position.x, targetX, 1.8f * Time.deltaTime);
                        transform.position = new Vector3(curX, ownerInitialWorldPos.y, ownerInitialWorldPos.z);
                    }

                    switch (endingPhase)
                    {
                        case EndingPhase.Dialogue:
                            UpdateDialoguePhase(udt);
                            break;
                        case EndingPhase.FinalDecision:
                            UpdateFinalDecisionPhase(udt);
                            break;
                        case EndingPhase.PickUpWalk:
                            UpdatePickUpWalkPhase(udt);
                            break;
                        case EndingPhase.PickUpKneel:
                            UpdatePickUpKneelPhase(udt);
                            break;
                        case EndingPhase.PickUpRaise:
                            UpdatePickUpRaisePhase(udt);
                            break;
                        case EndingPhase.FirstPersonPovAim:
                            UpdateFirstPersonPovAimPhase(udt);
                            break;
                        case EndingPhase.FirstPersonPovShot:
                            UpdateFirstPersonPovShotPhase(udt);
                            break;
                        case EndingPhase.HesitateEnemyGrab:
                            UpdateHesitateEnemyGrabPhase(udt);
                            break;
                    }
                }
                return;
            }

            // 4. Post-Execution Shattered Speech Bubble / Glyph Physics & Ending Fade
            if (silhouetteFlashTimer > 0f)
            {
                silhouetteFlashTimer -= udt;
            }
            if (bubbleSlashStreakTimer > 0f)
            {
                bubbleSlashStreakTimer -= udt;
            }

            UpdateShatteredBubbleAndGlyphs(udt);

            endingSequenceTimer += udt;
            if (endingSequenceTimer >= 2.25f)
            {
                endingFadeAlpha = Mathf.MoveTowards(endingFadeAlpha, 0.96f, udt * 1.15f);
                if (endingFadeAlpha >= 0.45f)
                {
                    if (!showEndingScreen)
                    {
                        int deaths = CROW.UI.KatanaGameLoopUI.Instance != null ? CROW.UI.KatanaGameLoopUI.Instance.StageDeathCount : 0;
                        CROW.UI.GameProgressManager.RecordStageCleared("05_Boss_Prototype", clearDurationSeconds, deaths);
                    }
                    showEndingScreen = true;
                }
            }

            if (showEndingScreen && Keyboard.current != null &&
                !CROW.UI.KatanaGameLoopUI.IsBlockingGameplayInput)
            {
                var kb = Keyboard.current;
                if (kb.rKey.wasPressedThisFrame)
                {
                    NotifyRetryIncrement();
                    if (CROW.UI.KatanaGameLoopUI.Instance != null)
                    {
                        CROW.UI.KatanaGameLoopUI.Instance.TransitionToScene("05_Boss_Prototype");
                    }
                    else
                    {
                        UnityEngine.SceneManagement.SceneManager.LoadScene("05_Boss_Prototype");
                    }
                }
                else if (kb.tKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame ||
                         kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame ||
                         kb.spaceKey.wasPressedThisFrame)
                {
                    if (CROW.UI.KatanaGameLoopUI.Instance != null)
                    {
                        CROW.UI.KatanaGameLoopUI.Instance.TransitionToScene("00_Title");
                    }
                    else
                    {
                        UnityEngine.SceneManagement.SceneManager.LoadScene("00_Title");
                    }
                }
            }
        }

        private void UpdateShatteredBubbleAndGlyphs(float udt)
        {
            const float gravity = 880f;
            float floorY = Screen.height * 0.72f;

            for (int i = shatteredShards.Count - 1; i >= 0; i--)
            {
                ShatteredBubbleShard s = shatteredShards[i];
                s.life -= udt;
                if (s.life <= 0f)
                {
                    shatteredShards.RemoveAt(i);
                    continue;
                }
                s.vel.y += gravity * 0.85f * udt;
                s.vel.x *= (1f - 0.95f * udt);
                s.pos += s.vel * udt;
                if (s.pos.y > floorY && s.vel.y > 0f)
                {
                    s.pos.y = floorY;
                    s.vel.y = -s.vel.y * 0.34f;
                    s.vel.x *= 0.72f;
                    s.angularVel *= 0.55f;
                }
                s.angle += s.angularVel * udt;
                shatteredShards[i] = s;
            }

            for (int i = shatteredGlyphs.Count - 1; i >= 0; i--)
            {
                ShatteredGlyph g = shatteredGlyphs[i];
                g.life -= udt;
                if (g.life <= 0f)
                {
                    shatteredGlyphs.RemoveAt(i);
                    continue;
                }
                g.prevPos2 = g.prevPos1;
                g.prevPos1 = g.pos;
                g.vel.y += gravity * udt;
                g.vel.x *= (1f - 0.70f * udt);
                g.pos += g.vel * udt;
                if (!g.bounced && g.pos.y > floorY && g.vel.y > 0f)
                {
                    g.pos.y = floorY;
                    g.vel.y = -g.vel.y * 0.42f;
                    g.vel.x *= 0.78f;
                    g.bounced = true;
                }
                g.angle += g.angularVel * udt;
                shatteredGlyphs[i] = g;
            }
        }

        private void UpdateDialoguePhase(float udt)
        {
            DialogueNode node = DialogueGraph[Mathf.Clamp(currentNodeIndex, 0, DialogueGraph.Length - 1)];

            if (inPlayerReplyBeat)
            {
                playerReplyTimer += udt;
                if (playerReplyTimer >= playerReplyDuration)
                {
                    AdvanceToNode(pendingNextNodeIndex);
                }
                return;
            }

            nodeTimer += udt;
            visibleCharCount = ComputeRhythmicVisibleChars(node.ownerLine, nodeTimer);

            if (!enteredPatiencePhase && !node.isPostDialogueFreeMove && nodeTimer >= node.interruptEndTime)
            {
                enteredPatiencePhase = true;
                selectedChoiceIndex = 0;
                hoveredChoiceIndex = -1;
            }

            if (visibleCharCount > prevBlipCharCount && visibleCharCount < node.ownerLine.Length)
            {
                if (visibleCharCount % 2 == 1)
                {
                    PlayUiSound(s_OwnerBlipClip, Random.Range(0.92f, 1.08f));
                }
                prevBlipCharCount = visibleCharCount;
            }

            HandleDialogueInput(node);

            if (nodeTimer >= node.duration)
            {
                if (!string.IsNullOrEmpty(node.timeoutPlayerGlare))
                {
                    inPlayerReplyBeat = true;
                    playerReplyTimer = 0f;
                    playerReplyDuration = 0.72f;
                    activePlayerLine = node.timeoutPlayerGlare;
                    pendingNextNodeIndex = node.timeoutNextNode;
                    frozenCutOwnerLine = string.Empty;
                    PlayUiSound(s_PlayerBlipClip, 0.95f);
                }
                else
                {
                    AdvanceToNode(node.timeoutNextNode);
                }
            }
        }

        private void UpdateFinalDecisionPhase(float udt)
        {
            DialogueNode node = DialogueGraph[DialogueGraph.Length - 1];
            nodeTimer += udt;
            visibleCharCount = ComputeRhythmicVisibleChars(node.ownerLine, nodeTimer);
            if (visibleCharCount > prevBlipCharCount && visibleCharCount < node.ownerLine.Length)
            {
                if (visibleCharCount % 2 == 1)
                {
                    PlayUiSound(s_OwnerBlipClip, Random.Range(0.90f, 1.06f));
                }
                prevBlipCharCount = visibleCharCount;
            }
            HandleFinalDecisionInput();
        }

        private void UpdatePickUpWalkPhase(float udt)
        {
            phaseTimer += udt;
            FindPlayerIfNeeded();
            if (playerTransform == null)
            {
                endingPhase = EndingPhase.PickUpKneel;
                phaseTimer = 0f;
                return;
            }

            float gunX = droppedPistolObj != null ? droppedPistolPos.x : (ownerInitialWorldPos.x - 1.38f);
            float pickupX = gunX - 0.52f;
            float deltaX = pickupX - playerTransform.position.x;
            var pm = playerTransform.GetComponent<PlayerMovement>();

            if (phaseTimer <= 0.02f)
            {
                pickupWalkMovedRight = deltaX >= 0f;
            }

            bool arrived = Mathf.Abs(deltaX) <= 0.14f ||
                           (pickupWalkMovedRight && playerTransform.position.x >= pickupX) ||
                           (!pickupWalkMovedRight && playerTransform.position.x <= pickupX) ||
                           phaseTimer >= 0.85f;

            if (arrived)
            {
                if (pm != null) pm.SetScriptedHorizontalWalk(false);
                endingPhase = EndingPhase.PickUpKneel;
                phaseTimer = 0f;
                SetCrowOverlayPose(crowPickGunSprite, transform.position.x >= playerTransform.position.x);
                return;
            }

            if (pm != null)
            {
                pm.SetScriptedHorizontalWalk(true, Mathf.Sign(deltaX) * 0.65f);
            }
            else
            {
                Vector3 p = playerTransform.position;
                p.x = Mathf.MoveTowards(p.x, pickupX, 4.6f * Time.deltaTime);
                playerTransform.position = p;
            }
        }

        private void UpdatePickUpKneelPhase(float udt)
        {
            phaseTimer += udt;
            bool faceRight = playerTransform == null || transform.position.x >= playerTransform.position.x;
            SetCrowOverlayPose(crowPickGunSprite, faceRight);

            if (phaseTimer >= 0.16f && !playedPickupSfx)
            {
                playedPickupSfx = true;
                DespawnDroppedPistol();
                PlayUiSound(s_GunPickupClip, 1.05f);
            }

            if (phaseTimer >= 0.44f)
            {
                endingPhase = EndingPhase.PickUpRaise;
                phaseTimer = 0f;
                SetCrowOverlayPose(crowRaisePistolSprite, faceRight);
            }
        }

        private void UpdatePickUpRaisePhase(float udt)
        {
            phaseTimer += udt;
            bool faceRight = playerTransform == null || transform.position.x >= playerTransform.position.x;
            SetCrowOverlayPose(crowRaisePistolSprite, faceRight);

            if (!playedRaiseSfx && phaseTimer >= 0.06f)
            {
                playedRaiseSfx = true;
                PlayUiSound(s_ChoiceTickClip, 1.24f);
            }

            if (phaseTimer >= 0.44f)
            {
                povFadeInAlpha = Mathf.Clamp01((phaseTimer - 0.44f) / 0.14f);
            }

            if (phaseTimer >= 0.58f)
            {
                endingPhase = EndingPhase.FirstPersonPovAim;
                phaseTimer = 0f;
                povRecoil = 0f;
                povFadeInAlpha = 1f;
            }
        }

        private void UpdateFirstPersonPovAimPhase(float udt)
        {
            phaseTimer += udt;
            povFadeInAlpha = Mathf.MoveTowards(povFadeInAlpha, 0f, udt * 4.5f);

            if (phaseTimer < 0.14f) return;

            bool fireClicked = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            bool fireKey = Keyboard.current != null &&
                           (Keyboard.current.spaceKey.wasPressedThisFrame ||
                            Keyboard.current.enterKey.wasPressedThisFrame ||
                            Keyboard.current.numpadEnterKey.wasPressedThisFrame ||
                            Keyboard.current.eKey.wasPressedThisFrame);

            if (fireClicked || fireKey)
            {
                endingPhase = EndingPhase.FirstPersonPovShot;
                phaseTimer = 0f;
                povShotTimer = 0f;
                povRecoil = 1f;
                povShotExecutedDamage = false;

                PlayUiSound(s_PistolShotClip, 0.96f);
                AudioClip cleave = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.KillCleave);
                if (cleave != null) PlayUiSound(cleave, 0.80f);
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.Shake(0.32f, 0.25f);
                }
            }
        }

        private void UpdateFirstPersonPovShotPhase(float udt)
        {
            povShotTimer += udt;
            povRecoil = Mathf.MoveTowards(povRecoil, 0f, udt * 3.4f);

            if (povShotTimer >= 0.48f && !povShotExecutedDamage)
            {
                povShotExecutedDamage = true;
                RestorePlayerSpriteRenderer();
                ExecuteOwnerVisualsAndImpact(1f, spawnBubbleShatter: false, initialEndingSeqTimer: 1.35f);
            }
        }

        private void UpdateHesitateEnemyGrabPhase(float udt)
        {
            phaseTimer += udt;
            FindPlayerIfNeeded();

            float gunX = droppedPistolObj != null ? droppedPistolPos.x : (ownerInitialWorldPos.x - 1.38f);
            float grabX = gunX + 0.56f;

            if (!enemyGrabbedPistol)
            {
                float curX = Mathf.MoveTowards(transform.position.x, grabX, 9.2f * Time.deltaTime);
                transform.position = new Vector3(curX, ownerInitialWorldPos.y, ownerInitialWorldPos.z);

                if (Mathf.Abs(curX - grabX) <= 0.08f || phaseTimer >= 0.30f)
                {
                    enemyGrabbedPistol = true;
                    DespawnDroppedPistol();
                    PlayUiSound(s_GunPickupClip, 1.15f);
                    PlayUiSound(s_OwnerBlipClip, 1.35f);
                    if (ownerRenderer != null && aimGunSprite != null)
                    {
                        ownerRenderer.sprite = aimGunSprite;
                    }
                    nodeTimer = 0f;
                    visibleCharCount = 1;
                }
                return;
            }

            nodeTimer += udt;
            visibleCharCount = ComputeRhythmicVisibleChars("죽어!!", nodeTimer);

            if (playerTransform != null)
            {
                Vector3 muzzleWorld = transform.position + new Vector3(-0.74f, 0.94f, 0f);
                Vector3 playerTarget = playerTransform.position + new Vector3(0f, 1.02f, 0f);
                float aimIntensity = Mathf.Clamp01((phaseTimer - 0.30f) / 0.55f);
                UpdateEnemyAimLaser(muzzleWorld, playerTarget, aimIntensity);
            }

            if (phaseTimer >= 0.34f && !playedLaserBeep)
            {
                playedLaserBeep = true;
                PlayUiSound(s_EnemyLaserBeepClip, 1.15f);
            }

            if (phaseTimer >= 0.56f && !hasTriggeredAutoDash)
            {
                if (!playedDashChargeSfx)
                {
                    playedDashChargeSfx = true;
                    PlayUiSound(s_DashChargeClip, 1.12f);
                }
                UpdateAutomatedDashAimUi(phaseTimer - 0.56f);
            }

            if (phaseTimer >= 1.02f && !hasTriggeredAutoDash)
            {
                HideEnemyAimLaser();
                ExecuteAutomatedDashSlashFinale();
            }
        }

        private static int ComputeRhythmicVisibleChars(string line, float elapsed)
        {
            float t = 0f;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                float step = ch == '…' ? 0.18f : (ch == ',' || ch == '!' || ch == '?' || ch == '—' ? 0.11f : 0.026f);
                t += step;
                if (elapsed < t)
                {
                    return Mathf.Max(1, i);
                }
            }
            return line.Length;
        }

        private static GUIStyle CreateDialogueTextStyle(int fontSize = 20)
        {
            return new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = fontSize,
                fontStyle = FontStyle.Bold,
                wordWrap = false,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0)
            };
        }

        private static void FallbackComputeGlyphs(string line, int count, Rect textArea, float fs, float lineStep, List<KatanaDialogueSession.LaidOutGlyph> output)
        {
            output.Clear();
            float curX = textArea.x;
            float curY = textArea.y;
            for (int i = 0; i < count; i++)
            {
                char c = line[i];
                if (c == '\n')
                {
                    curX = textArea.x;
                    curY += lineStep;
                    continue;
                }
                float adv = (char.IsWhiteSpace(c) ? 11f : (c < 128 ? 19f : 31f)) * fs;
                if (curX + adv > textArea.xMax && curX > textArea.x)
                {
                    curX = textArea.x;
                    curY += lineStep;
                }
                if (!char.IsWhiteSpace(c))
                {
                    output.Add(new KatanaDialogueSession.LaidOutGlyph { ch = c.ToString(), x = curX, y = curY, w = adv, sourceIndex = i });
                }
                curX += adv;
            }
        }

        private static int GetCharKeywordType(string line, int charIdx)
        {
            for (int k = 0; k < CrimsonKeywords.Length; k++)
            {
                string kw = CrimsonKeywords[k];
                int idx = line.IndexOf(kw, System.StringComparison.Ordinal);
                while (idx != -1)
                {
                    if (charIdx >= idx && charIdx < idx + kw.Length) return 2;
                    idx = line.IndexOf(kw, idx + 1, System.StringComparison.Ordinal);
                }
            }
            for (int k = 0; k < YellowKeywords.Length; k++)
            {
                string kw = YellowKeywords[k];
                int idx = line.IndexOf(kw, System.StringComparison.Ordinal);
                while (idx != -1)
                {
                    if (charIdx >= idx && charIdx < idx + kw.Length) return 1;
                    idx = line.IndexOf(kw, idx + 1, System.StringComparison.Ordinal);
                }
            }
            return 0;
        }

        private void ShatterBubbleShardsForRect(Rect br, Color borderColor, bool hasRedBar)
        {
            int cols = 11;
            int rows = 4;
            float cellW = br.width / cols;
            float cellH = br.height / rows;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    Vector2 shardCenter = new Vector2(br.x + (c + 0.5f) * cellW, br.y + (r + 0.5f) * cellH);
                    Vector2 fromCenter = shardCenter - br.center;
                    bool isBorderShard = (r == 0 || r == rows - 1 || c == 0 || c == cols - 1);

                    float slashSide = (fromCenter.y - fromCenter.x * 0.24f * (-bubbleSlashDirX)) >= 0f ? 1f : -1f;
                    float vx = bubbleSlashDirX * Random.Range(150f, 480f) + fromCenter.x * 2.4f;
                    float vy = slashSide * Random.Range(100f, 290f) - Random.Range(90f, 240f);
                    float angVel = (Random.value < 0.5f ? -1f : 1f) * Random.Range(260f, 740f);

                    Color shardCol = (hasRedBar && r == rows - 1 && c < cols - 1)
                        ? new Color(1.0f, 0.16f, 0.26f, 0.96f)
                        : (isBorderShard ? borderColor : new Color(0.03f, 0.03f, 0.06f, 0.95f));

                    float life = Random.Range(1.25f, 1.95f);
                    shatteredShards.Add(new ShatteredBubbleShard
                    {
                        pos = shardCenter,
                        size = new Vector2(cellW * Random.Range(0.75f, 1.05f), cellH * Random.Range(0.45f, 0.88f)),
                        vel = new Vector2(vx, vy),
                        angle = Random.Range(-10f, 10f),
                        angularVel = angVel,
                        color = shardCol,
                        life = life,
                        maxLife = life
                    });
                }
            }
        }

        private void ShatterGlyphList(string sourceLine, Rect br, List<KatanaDialogueSession.LaidOutGlyph> glyphs, int maxLen, Color overrideNormalColor, int glyphFontSize, float lineH)
        {
            int limit = Mathf.Min(maxLen, glyphs.Count);
            for (int i = 0; i < limit; i++)
            {
                KatanaDialogueSession.LaidOutGlyph lg = glyphs[i];
                Vector2 charPos = new Vector2(lg.x + lg.w * 0.5f, lg.y + lineH * 0.5f);
                Vector2 rel = charPos - br.center;

                float slashSide = (rel.y - rel.x * 0.24f * (-bubbleSlashDirX)) >= 0f ? 1f : -1f;
                float vx = bubbleSlashDirX * Random.Range(180f, 560f) + rel.x * 2.7f + Random.Range(-65f, 65f);
                float vy = slashSide * Random.Range(120f, 320f) - Random.Range(130f, 290f);
                float angVel = (Random.value < 0.5f ? -1f : 1f) * Random.Range(320f, 820f);

                int kwType = GetCharKeywordType(sourceLine, lg.sourceIndex);
                Color glyphColor = kwType == 2
                    ? new Color(1.0f, 0.16f, 0.27f, 1f)
                    : (kwType == 1 ? new Color(1.0f, 0.88f, 0.26f, 1f) : overrideNormalColor);

                float life = Random.Range(1.50f, 2.25f);
                shatteredGlyphs.Add(new ShatteredGlyph
                {
                    text = lg.ch,
                    pos = charPos,
                    prevPos1 = charPos,
                    prevPos2 = charPos,
                    vel = new Vector2(vx, vy),
                    angle = Random.Range(-16f, 16f),
                    angularVel = angVel,
                    scale = kwType == 2 ? 1.18f : 1.0f,
                    w = lg.w,
                    h = lineH,
                    fontSize = glyphFontSize,
                    color = glyphColor,
                    life = life,
                    maxLife = life
                });
            }
        }

        private void SpawnShatteredSpeechBubble(float dirX)
        {
            shatteredGlyphs.Clear();
            shatteredShards.Clear();

            bubbleSlashDirX = dirX >= 0f ? 1f : -1f;
            bubbleSlashStreakTimer = 0.52f;

            float uiScale = Mathf.Clamp(Screen.height / 1080f, 0.72f, 1.35f);
            int fallbackTextPx = Mathf.Max(24, Mathf.RoundToInt(34f * uiScale));
            float fallbackFs = fallbackTextPx / 34f;
            float fallbackLineH = Mathf.Round(48f * fallbackFs);

            DialogueNode node = DialogueGraph[Mathf.Clamp(currentNodeIndex, 0, DialogueGraph.Length - 1)];
            bool isHesitateShout = endingPhase == EndingPhase.HesitateEnemyGrab && enemyGrabbedPistol;
            string activeLine = isHesitateShout
                ? "죽어!!"
                : (!string.IsNullOrEmpty(frozenCutOwnerLine) ? frozenCutOwnerLine : node.ownerLine);
            int expectedGlyphNode = isHesitateShout ? -2 : currentNodeIndex;
            int cutLen = isCowering ? Mathf.Clamp(visibleCharCount, 1, activeLine.Length) : Mathf.Min(16, activeLine.Length);

            Rect ownerBr;
            int ownerTextPx;
            float ownerLineH;
            if (lastOwnerGlyphNode == expectedGlyphNode && lastOwnerBubbleRect.width > 1f)
            {
                ownerBr = lastOwnerBubbleRect;
                ownerTextPx = lastOwnerTextPx;
                ownerLineH = lastOwnerLineH;
            }
            else
            {
                Vector2 tip = KatanaDialogueSession.WorldToGuiPos(transform.position + new Vector3(-0.08f, 1.85f, 0f));
                float bw = Mathf.Min(520f * fallbackFs, Screen.width - 48f * uiScale);
                float bh = Mathf.Round(fallbackLineH * 2f + 48f * fallbackFs);
                ownerBr = new Rect(
                    Mathf.Clamp(tip.x - bw * 0.5f, 20f * uiScale, Mathf.Max(20f * uiScale, Screen.width - bw - 20f * uiScale)),
                    Mathf.Clamp(tip.y - bh - 36f * fallbackFs, 56f * uiScale, Screen.height * 0.56f),
                    bw,
                    bh);
                ownerTextPx = fallbackTextPx;
                ownerLineH = fallbackLineH;
            }

            lastBubbleCenterScreen = ownerBr.center;

            // 1. Shatter Owner speech bubble + glyphs
            Color shardBorder = isHesitateShout
                ? new Color(1.00f, 0.22f, 0.30f, 0.98f)
                : new Color(0.92f, 0.94f, 0.97f, 0.96f);
            ShatterBubbleShardsForRect(ownerBr, shardBorder, false);

            layoutScratch.Clear();
            if (lastOwnerGlyphNode == expectedGlyphNode && lastOwnerGlyphs.Count > 0)
            {
                int copyCount = Mathf.Min(cutLen, lastOwnerGlyphs.Count);
                for (int i = 0; i < copyCount; i++) layoutScratch.Add(lastOwnerGlyphs[i]);
            }
            else
            {
                float padX = Mathf.Round(34f * fallbackFs);
                float padY = Mathf.Round(24f * fallbackFs);
                Rect fallbackTextArea = new Rect(ownerBr.x + padX, ownerBr.y + padY, Mathf.Max(120f, ownerBr.width - padX * 2f), ownerBr.height - padY * 2f);
                FallbackComputeGlyphs(activeLine, cutLen, fallbackTextArea, fallbackFs, ownerLineH, layoutScratch);
            }
            ShatterGlyphList(activeLine, ownerBr, layoutScratch, layoutScratch.Count, new Color(0.96f, 0.97f, 0.99f, 1f), ownerTextPx, ownerLineH);

            // 2. Also shatter Player bubble if cutting mid-reply
            if (inPlayerReplyBeat && !string.IsNullOrEmpty(activePlayerLine) && lastPlayerGlyphs.Count > 0)
            {
                ShatterBubbleShardsForRect(lastPlayerBubbleRect, new Color(0.70f, 0.95f, 1.00f, 0.96f), false);
                ShatterGlyphList(activePlayerLine, lastPlayerBubbleRect, lastPlayerGlyphs, lastPlayerGlyphs.Count, new Color(0.88f, 0.98f, 1.00f, 1f), lastPlayerTextPx, lastPlayerLineH);
            }

            // 3. Shatter visible choice pills downward!
            for (int c = 0; c < activeChoiceCount; c++)
            {
                Rect cr = cachedChoiceRects[c];
                if (cr.width <= 1f) continue;
                for (int s = 0; s < 4; s++)
                {
                    float life = Random.Range(0.95f, 1.45f);
                    shatteredShards.Add(new ShatteredBubbleShard
                    {
                        pos = new Vector2(cr.x + (s + 0.5f) * (cr.width * 0.25f), cr.center.y),
                        size = new Vector2(cr.width * 0.24f, cr.height * 0.68f),
                        vel = new Vector2(bubbleSlashDirX * Random.Range(90f, 280f) + Random.Range(-40f, 40f), Random.Range(50f, 180f)),
                        angle = Random.Range(-8f, 8f),
                        angularVel = Random.Range(-320f, 320f),
                        color = c == selectedChoiceIndex ? new Color(0.22f, 0.92f, 1.0f, 0.90f) : new Color(0.05f, 0.05f, 0.08f, 0.92f),
                        life = life,
                        maxLife = life
                    });
                }
            }
            activeChoiceCount = 0;
        }

        public void TriggerImmediateShatterPreview(int nodeIdx = 0, int charCount = 22, float slashDirX = 1f)
        {
            isOwnerDead = false;
            showEndingScreen = false;
            endingFadeAlpha = 0f;
            isCowering = true;
            inPlayerReplyBeat = false;
            frozenCutOwnerLine = string.Empty;
            currentNodeIndex = Mathf.Clamp(nodeIdx, 0, DialogueGraph.Length - 1);
            visibleCharCount = Mathf.Clamp(charCount, 4, DialogueGraph[currentNodeIndex].ownerLine.Length);
            TakeDamage(new HitInfo
            {
                Attacker = OwnerType.Player,
                AttackType = AttackType.Melee,
                HitDirection = new Vector2(slashDirX, 0.15f),
                KnockbackForce = 6f,
                HitPoint = (Vector2)transform.position + new Vector2(0f, 0.8f)
            });
            silhouetteFlashTimer = 0f;
            endingSequenceTimer = -10f;
            if (TimeController.Instance != null)
            {
                TimeController.Instance.ResetTimeScale();
            }
            for (int i = 0; i < 6; i++)
            {
                UpdateShatteredBubbleAndGlyphs(0.018f);
            }
        }

        public void TakeDamage(HitInfo hitInfo)
        {
            if (isOwnerDead) return;
            float dirX = Mathf.Abs(hitInfo.HitDirection.x) > 0.05f ? Mathf.Sign(hitInfo.HitDirection.x) : 1f;
            ExecuteOwnerVisualsAndImpact(dirX, spawnBubbleShatter: true, initialEndingSeqTimer: 0f);
        }

        private void ExecuteOwnerVisualsAndImpact(float dirX, bool spawnBubbleShatter, float initialEndingSeqTimer)
        {
            if (isOwnerDead) return;

            RestorePlayerSpriteRenderer();
            HideEnemyAimLaser();
            DespawnDroppedPistol();

            if (spawnBubbleShatter)
            {
                SpawnShatteredSpeechBubble(dirX);
                PlayUiSound(s_ShatterExecClip, 1f);
            }

            isOwnerDead = true;
            endingPhase = EndingPhase.Executed;
            activeChoiceCount = 0;
            clearDurationSeconds = Mathf.Max(1f, Time.time - battleStartTime);

            if (dialogueZoomApplied && CameraFollow.Instance != null)
            {
                CameraFollow.Instance.PopZoomOverride();
                dialogueZoomApplied = false;
            }

            if (ownerTriggerCollider != null)
            {
                ownerTriggerCollider.enabled = false;
            }
            if (ownerRenderer != null && deadSprite != null)
            {
                ownerRenderer.sprite = deadSprite;
            }

            transform.position = new Vector3(ownerInitialWorldPos.x + 1.35f + dirX * 0.45f, ownerInitialWorldPos.y, ownerInitialWorldPos.z);

            silhouetteFlashTimer = 0.18f;
            endingSequenceTimer = initialEndingSeqTimer;
            if (TimeController.Instance != null)
            {
                TimeController.Instance.DoHitStop(0.16f, 0.03f);
            }
            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.Shake(0.45f, 0.30f);
            }

            int gLayer = LayerMask.NameToLayer("Ground");
            LayerMask surfaceMask = gLayer != -1 ? (1 << gLayer) : LayerMask.GetMask("Ground", "Default");
            Vector2 hitCenter = (Vector2)transform.position + new Vector2(0f, 0.75f);
            CombatBloodVfx.SpawnBloodBurst(hitCenter, new Vector2(dirX, 0.18f), surfaceMask, count: 60, ownerCorpse: transform);
            CombatBloodVfx.SpawnCorpseBloodPool(transform, dirX, ownerInitialWorldPos.y);
            Hitbox.SpawnSparkEffect(hitCenter, new Color(1.0f, 0.15f, 0.24f, 1f), 1.55f, 0.25f);
        }

        private void DrawOwnerDialogueBubble(float s)
        {
            bool showBubble = endingPhase == EndingPhase.Dialogue ||
                              endingPhase == EndingPhase.FinalDecision ||
                              (endingPhase == EndingPhase.HesitateEnemyGrab && enemyGrabbedPistol);
            if (!showBubble) return;

            bool isHesitateShout = endingPhase == EndingPhase.HesitateEnemyGrab && enemyGrabbedPistol;
            DialogueNode node = DialogueGraph[Mathf.Clamp(currentNodeIndex, 0, DialogueGraph.Length - 1)];
            bool isFrozenCut = !isHesitateShout && !string.IsNullOrEmpty(frozenCutOwnerLine);
            string fullLine = isHesitateShout
                ? "죽어!!"
                : (isFrozenCut ? frozenCutOwnerLine : node.ownerLine);
            int count = isFrozenCut ? fullLine.Length : Mathf.Clamp(visibleCharCount, 1, fullLine.Length);

            int textPx = Mathf.Max(24, Mathf.RoundToInt((isHesitateShout ? 40f : 34f) * s));
            float fs = textPx / 34f;
            GUIStyle charStyle = KatanaDialogueSession.CreateOrGetBubbleTextStyle(textPx, ref cachedBubbleTextStyle, ref cachedBubbleFontSize);

            float minTopY = 56f * s;
            float maxBottomMargin = (endingPhase == EndingPhase.Dialogue || endingPhase == EndingPhase.FinalDecision) ? 230f * s : 36f * s;
            Rect br = KatanaDialogueSession.ComputeKatanaBubbleLayout(
                fullLine,
                transform.position + new Vector3(-0.08f, 1.85f, 0f),
                s,
                fs,
                760f,
                isHesitateShout ? 180f : 220f,
                0f,
                minTopY,
                maxBottomMargin,
                0.56f,
                charStyle,
                layoutScratch,
                out Vector2 tailTip,
                out float padX,
                out float padY,
                out float lineH,
                out float maxTextWidth);

            if (interruptGlitchTimer > 0f || isHesitateShout)
            {
                float amp = isHesitateShout ? 5f * s : interruptGlitchTimer * 22f * s;
                br.x += Mathf.Sin(Time.unscaledTime * 95f) * amp;
            }

            Color borderCol = (interruptGlitchTimer > 0f || isHesitateShout)
                ? new Color(1.00f, 0.22f, 0.30f, 0.98f)
                : (isFrozenCut ? new Color(0.58f, 0.60f, 0.66f, 0.88f) : new Color(0.92f, 0.94f, 0.97f, 0.96f));

            KatanaDialogueSession.DrawKatanaZeroPixelBubble(br, borderCol, tailTip, fs);

            Rect textArea = new Rect(br.x + padX, br.y + padY, maxTextWidth, br.height - padY * 2f);
            KatanaDialogueSession.LayoutDialogueGlyphs(fullLine, count, textArea, charStyle, fs, lineH, layoutScratch, out _, out _);

            lastOwnerGlyphs.Clear();
            lastOwnerGlyphs.AddRange(layoutScratch);
            lastOwnerGlyphNode = isHesitateShout ? -2 : currentNodeIndex;
            lastOwnerBubbleRect = br;
            lastOwnerTextPx = textPx;
            lastOwnerLineH = lineH;

            float t = Time.unscaledTime;
            Color baseNormalCol = isFrozenCut ? new Color(0.68f, 0.70f, 0.76f, 0.92f) : new Color(0.96f, 0.97f, 0.99f, 1f);

            for (int i = 0; i < layoutScratch.Count; i++)
            {
                KatanaDialogueSession.LaidOutGlyph lg = layoutScratch[i];
                int kwType = GetCharKeywordType(fullLine, lg.sourceIndex);

                float dx = 0f;
                float dy = 0f;
                if (kwType == 2)
                {
                    dx = Mathf.Sin(t * 56f + lg.sourceIndex * 1.9f) * 1.6f * fs;
                    dy = Mathf.Cos(t * 48f + lg.sourceIndex * 2.3f) * 1.6f * fs;
                }
                else if (kwType == 1)
                {
                    dy = Mathf.Sin(t * 9.5f + lg.sourceIndex * 0.72f) * 2.2f * fs;
                }

                // 1-frame pop impulse on newest glyph
                float popY = (!isFrozenCut && i == layoutScratch.Count - 1 && (t * 30f % 1f) < 0.45f) ? -2.0f * fs : 0f;

                Color fill = kwType == 2
                    ? new Color(1.00f, 0.20f, 0.28f, 1f)
                    : (kwType == 1 ? new Color(1.00f, 0.88f, 0.28f, 1f) : baseNormalCol);

                Rect gr = new Rect(lg.x + dx, lg.y + dy + popY, lg.w + 14f * fs, lineH);
                KatanaDialogueSession.DrawOutlinedArcadeGlyph(gr, lg.ch, charStyle, fill);
            }

            GUI.color = Color.white;
        }

        private void DrawPlayerReplyBubble(float s)
        {
            if (!inPlayerReplyBeat || string.IsNullOrEmpty(activePlayerLine) || playerTransform == null) return;

            int textPx = Mathf.Max(24, Mathf.RoundToInt(34f * s));
            float fs = textPx / 34f;
            GUIStyle style = KatanaDialogueSession.CreateOrGetBubbleTextStyle(textPx, ref cachedBubbleTextStyle, ref cachedBubbleFontSize);

            Rect br = KatanaDialogueSession.ComputeKatanaBubbleLayout(
                activePlayerLine,
                playerTransform.position + new Vector3(0.05f, 1.98f, 0f),
                s,
                fs,
                640f,
                200f,
                0f,
                56f * s,
                220f * s,
                0.58f,
                style,
                layoutScratch,
                out Vector2 tailTip,
                out float padX,
                out float padY,
                out float lineH,
                out float maxTextWidth);

            KatanaDialogueSession.DrawKatanaZeroPixelBubble(br, new Color(0.70f, 0.95f, 1.00f, 0.96f), tailTip, fs);

            int chars = Mathf.Clamp(Mathf.CeilToInt((playerReplyTimer / Mathf.Max(0.2f, playerReplyDuration)) * activePlayerLine.Length * 3.2f), 1, activePlayerLine.Length);
            Rect textArea = new Rect(br.x + padX, br.y + padY, maxTextWidth, br.height - padY * 2f);
            KatanaDialogueSession.LayoutDialogueGlyphs(activePlayerLine, chars, textArea, style, fs, lineH, layoutScratch, out _, out _);

            lastPlayerGlyphs.Clear();
            lastPlayerGlyphs.AddRange(layoutScratch);
            lastPlayerBubbleRect = br;
            lastPlayerTextPx = textPx;
            lastPlayerLineH = lineH;

            for (int i = 0; i < layoutScratch.Count; i++)
            {
                KatanaDialogueSession.LaidOutGlyph lg = layoutScratch[i];
                KatanaDialogueSession.DrawOutlinedArcadeGlyph(new Rect(lg.x, lg.y, lg.w + 14f * fs, lineH), lg.ch, style, new Color(0.88f, 0.98f, 1.00f, 1f));
            }

            GUI.color = Color.white;
        }

        private void DrawDialogueChoices(float s)
        {
            if (inPlayerReplyBeat) return;

            if (endingPhase == EndingPhase.FinalDecision)
            {
                activeChoiceCount = FinalDecisionLabels.Length;
                selectedChoiceIndex = Mathf.Clamp(selectedChoiceIndex, 0, activeChoiceCount - 1);
                for (int i = 0; i < activeChoiceCount; i++)
                {
                    choiceLabelScratch[i] = FinalDecisionLabels[i];
                }

                GUIStyle decChoiceStyle = KatanaDialogueSession.CreateOrGetBubbleTextStyle(Mathf.Max(22, Mathf.RoundToInt(28f * s)), ref cachedBubbleTextStyle, ref cachedBubbleFontSize);
                GUIStyle decFooterStyle = KatanaDialogueSession.CreateOrGetCompactStyle(Mathf.Max(14, Mathf.RoundToInt(17f * s)), ref cachedCompactTextStyle, ref cachedCompactFontSize);
                KatanaDialogueSession.DrawKatanaZeroChoiceBox(
                    activeChoiceCount,
                    selectedChoiceIndex,
                    isRedInterruptPhase: false,
                    phaseRemain: 1f,
                    s: s,
                    choiceStyle: decChoiceStyle,
                    footerStyle: decFooterStyle,
                    cachedChoiceRects: cachedChoiceRects,
                    choiceLabels: choiceLabelScratch,
                    showTimerBar: false);
                return;
            }

            if (endingPhase != EndingPhase.Dialogue)
            {
                activeChoiceCount = 0;
                return;
            }

            DialogueNode node = DialogueGraph[Mathf.Clamp(currentNodeIndex, 0, DialogueGraph.Length - 1)];
            int count = GetCurrentPhaseChoices(node, out bool isRedInterruptPhase);
            if (count <= 0)
            {
                activeChoiceCount = 0;
                return;
            }

            activeChoiceCount = Mathf.Min(count, cachedChoiceRects.Length);
            selectedChoiceIndex = Mathf.Clamp(selectedChoiceIndex, 0, activeChoiceCount - 1);
            for (int i = 0; i < activeChoiceCount; i++)
            {
                choiceLabelScratch[i] = phaseChoiceScratch[i].label;
            }

            float phaseRemain = isRedInterruptPhase
                ? 1f - Mathf.Clamp01(nodeTimer / Mathf.Max(0.1f, node.interruptEndTime))
                : 1f - Mathf.Clamp01((nodeTimer - node.interruptEndTime) / Mathf.Max(0.1f, node.duration - node.interruptEndTime));

            GUIStyle choiceStyle = KatanaDialogueSession.CreateOrGetBubbleTextStyle(Mathf.Max(22, Mathf.RoundToInt(28f * s)), ref cachedBubbleTextStyle, ref cachedBubbleFontSize);
            GUIStyle footerStyle = KatanaDialogueSession.CreateOrGetCompactStyle(Mathf.Max(14, Mathf.RoundToInt(17f * s)), ref cachedCompactTextStyle, ref cachedCompactFontSize);
            KatanaDialogueSession.DrawKatanaZeroChoiceBox(
                activeChoiceCount,
                selectedChoiceIndex,
                isRedInterruptPhase,
                phaseRemain,
                s,
                choiceStyle,
                footerStyle,
                cachedChoiceRects,
                choiceLabelScratch);
        }

        private void DrawFirstPersonPovOverlay(float s)
        {
            if (endingPhase != EndingPhase.FirstPersonPovAim && endingPhase != EndingPhase.FirstPersonPovShot)
            {
                return;
            }

            EnsureEndingVisuals();
            Texture2D solid = GetSolidTex();

            GUI.color = new Color(0.01f, 0.01f, 0.02f, 1f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), solid);

            // Fit crisp 16:9 POV frame centered on screen
            const float targetAspect = 16f / 9f;
            float sw = Screen.width;
            float sh = Screen.height;
            float frameW = sw;
            float frameH = sw / targetAspect;
            if (frameH > sh)
            {
                frameH = sh;
                frameW = sh * targetAspect;
            }
            Rect povRect = new Rect((sw - frameW) * 0.5f, (sh - frameH) * 0.5f, frameW, frameH);

            float t = Time.unscaledTime;
            float trembleX = endingPhase == EndingPhase.FirstPersonPovAim ? Mathf.Sin(t * 27f) * 1.4f * s : Random.Range(-7f, 7f) * povRecoil * s;
            float trembleY = endingPhase == EndingPhase.FirstPersonPovAim ? Mathf.Cos(t * 33f) * 1.1f * s : Random.Range(-6f, 6f) * povRecoil * s;

            if (povOwnerTex != null)
            {
                GUI.color = Color.white;
                Rect bgDraw = new Rect(povRect.x + trembleX, povRect.y + trembleY, povRect.width, povRect.height);
                GUI.DrawTexture(bgDraw, povOwnerTex, ScaleMode.StretchToFill);
            }

            // Locked-on forehead aim target point
            Vector2 foreheadPos = new Vector2(
                povRect.x + povRect.width * 0.50f + trembleX,
                povRect.y + povRect.height * 0.240f + trembleY);

            // Forehead crimson dot + subtle Katana ZERO lock brackets while aiming
            if (endingPhase == EndingPhase.FirstPersonPovAim)
            {
                float pulse = 0.72f + 0.28f * Mathf.Sin(t * 9f);
                float dotR = Mathf.Round(5f * s);
                GUI.color = new Color(1.0f, 0.16f, 0.26f, 0.92f * pulse);
                GUI.DrawTexture(new Rect(foreheadPos.x - dotR, foreheadPos.y - dotR, dotR * 2f, dotR * 2f), solid);
                GUI.color = new Color(1f, 0.92f, 0.94f, 0.95f * pulse);
                GUI.DrawTexture(new Rect(foreheadPos.x - dotR * 0.45f, foreheadPos.y - dotR * 0.45f, dotR * 0.9f, dotR * 0.9f), solid);

                float brk = Mathf.Round(18f * s);
                float arm = Mathf.Round(6f * s);
                float thick = Mathf.Max(2f, Mathf.Round(2f * s));
                GUI.color = new Color(1.0f, 0.22f, 0.32f, 0.65f * pulse);
                GUI.DrawTexture(new Rect(foreheadPos.x - brk, foreheadPos.y - brk, arm, thick), solid);
                GUI.DrawTexture(new Rect(foreheadPos.x - brk, foreheadPos.y - brk, thick, arm), solid);
                GUI.DrawTexture(new Rect(foreheadPos.x + brk - arm, foreheadPos.y - brk, arm, thick), solid);
                GUI.DrawTexture(new Rect(foreheadPos.x + brk - thick, foreheadPos.y - brk, thick, arm), solid);
                GUI.DrawTexture(new Rect(foreheadPos.x - brk, foreheadPos.y + brk - thick, arm, thick), solid);
                GUI.DrawTexture(new Rect(foreheadPos.x - brk, foreheadPos.y + brk - arm, thick, arm), solid);
                GUI.DrawTexture(new Rect(foreheadPos.x + brk - arm, foreheadPos.y + brk - thick, arm, thick), solid);
                GUI.DrawTexture(new Rect(foreheadPos.x + brk - thick, foreheadPos.y + brk - arm, thick, arm), solid);
            }

            // 1st-person CROW pistol hand foreground aligned toward forehead
            float handW = povRect.width * 0.54f;
            float handH = handW * (448f / 600f);
            float breathX = Mathf.Sin(t * 1.9f) * 3.5f * s;
            float breathY = Mathf.Cos(t * 2.5f) * 3.0f * s;
            Vector2 desiredMuzzle = new Vector2(
                foreheadPos.x + 28f * s + breathX + povRecoil * 44f * s,
                foreheadPos.y + 38f * s + breathY - povRecoil * 26f * s);

            // Barrel muzzle inside Ending_POV_CrowPistolHand sits near (0.24w, 0.17h)
            Rect handRect = new Rect(
                desiredMuzzle.x - handW * 0.24f,
                desiredMuzzle.y - handH * 0.17f,
                handW,
                handH);

            if (povHandTex != null)
            {
                Matrix4x4 baseMat = GUI.matrix;
                Vector2 wristPivot = new Vector2(handRect.xMax - handW * 0.12f, handRect.yMax - handH * 0.12f);
                GUIUtility.RotateAroundPivot(povRecoil * 15f, wristPivot);
                GUI.color = Color.white;
                GUI.DrawTexture(handRect, povHandTex, ScaleMode.StretchToFill);
                GUI.matrix = baseMat;
            }

            // Gunshot muzzle flash & crimson impact burst
            if (endingPhase == EndingPhase.FirstPersonPovShot)
            {
                if (povShotTimer < 0.09f)
                {
                    float fp = 1f - Mathf.Clamp01(povShotTimer / 0.09f);
                    float starW = 190f * s * (0.65f + fp * 0.55f);
                    float starH = 26f * s * fp;
                    GUI.color = new Color(1.0f, 0.90f, 0.45f, 0.95f * fp);
                    GUI.DrawTexture(new Rect(desiredMuzzle.x - starW * 0.5f, desiredMuzzle.y - starH * 0.5f, starW, starH), solid);
                    GUI.DrawTexture(new Rect(desiredMuzzle.x - starH * 0.5f, desiredMuzzle.y - starW * 0.5f, starH, starW), solid);
                    GUI.color = new Color(1f, 1f, 1f, fp);
                    float core = 44f * s * fp;
                    GUI.DrawTexture(new Rect(desiredMuzzle.x - core * 0.5f, desiredMuzzle.y - core * 0.5f, core, core), solid);
                }

                if (povShotTimer < 0.07f)
                {
                    float wp = 1f - Mathf.Clamp01(povShotTimer / 0.07f);
                    GUI.color = new Color(1f, 0.92f, 0.88f, 0.72f * wp);
                    GUI.DrawTexture(new Rect(0f, 0f, sw, sh), solid);
                }
                else
                {
                    float redCut = Mathf.Clamp01((povShotTimer - 0.07f) / 0.36f);
                    GUI.color = new Color(0.55f, 0.02f, 0.08f, 0.45f * (1f - redCut));
                    GUI.DrawTexture(new Rect(0f, 0f, sw, sh), solid);
                    float blackOut = Mathf.Clamp01((povShotTimer - 0.22f) / 0.26f);
                    GUI.color = new Color(0.01f, 0.01f, 0.02f, blackOut);
                    GUI.DrawTexture(new Rect(0f, 0f, sw, sh), solid);
                }
            }

            // Letterbox black bars & bottom fire prompt
            float barBot = sh - povRect.yMax;
            GUI.color = new Color(0.01f, 0.01f, 0.02f, 1f);
            if (povRect.y > 0f) GUI.DrawTexture(new Rect(0f, 0f, sw, povRect.y), solid);
            if (barBot > 0f) GUI.DrawTexture(new Rect(0f, povRect.yMax, sw, barBot), solid);

            if (endingPhase == EndingPhase.FirstPersonPovAim)
            {
                GUIStyle promptStyle = KatanaDialogueSession.CreateOrGetCompactStyle(Mathf.Max(16, Mathf.RoundToInt(20f * s)), ref cachedCompactTextStyle, ref cachedCompactFontSize);
                promptStyle.alignment = TextAnchor.MiddleCenter;
                float blink = 0.72f + 0.28f * Mathf.Sin(t * 7f);
                KatanaDialogueSession.DrawOutlinedArcadeGlyph(
                    new Rect(0f, povRect.yMax - 54f * s, sw, 34f * s),
                    "[ 좌클릭 ]  방아쇠를 당긴다",
                    promptStyle,
                    new Color(1.0f, 0.30f, 0.38f, blink));
            }

            GUI.color = Color.white;
        }

        private void DrawShatteredSpeechBubbleAndGlyphs(float s)
        {
            Texture2D tex = GetSolidTex();
            Matrix4x4 baseMatrix = GUI.matrix;

            // 1. Tumbling pixel dialogue shards & cut glitch sparks
            for (int i = 0; i < shatteredShards.Count; i++)
            {
                ShatteredBubbleShard sh = shatteredShards[i];
                float alpha = Mathf.Clamp01(sh.life / Mathf.Max(0.15f, sh.maxLife * 0.45f)) * sh.color.a;
                GUI.matrix = baseMatrix;
                GUIUtility.RotateAroundPivot(sh.angle, sh.pos);
                GUI.color = new Color(sh.color.r, sh.color.g, sh.color.b, alpha);
                GUI.DrawTexture(new Rect(sh.pos.x - sh.size.x * 0.5f, sh.pos.y - sh.size.y * 0.5f, sh.size.x, sh.size.y), tex);
            }

            // 2. Katana ZERO Dual Chromatic Diagonal Slash Streak across the dialogue box
            if (bubbleSlashStreakTimer > 0f)
            {
                float ratio = Mathf.Clamp01(bubbleSlashStreakTimer / 0.52f);
                GUI.matrix = baseMatrix;
                GUIUtility.RotateAroundPivot(-14f * bubbleSlashDirX, lastBubbleCenterScreen);
                float streakW = 620f * s;
                float streakH = Mathf.Max(2f, 11f * s * ratio);
                GUI.color = new Color(1.0f, 0.14f, 0.30f, ratio * 0.65f);
                GUI.DrawTexture(new Rect(lastBubbleCenterScreen.x - streakW * 0.5f - 4f, lastBubbleCenterScreen.y - streakH * 0.5f + 3f, streakW, streakH), tex);
                GUI.color = new Color(0.16f, 0.92f, 1.0f, ratio * 0.88f);
                GUI.DrawTexture(new Rect(lastBubbleCenterScreen.x - streakW * 0.5f, lastBubbleCenterScreen.y - streakH * 0.5f, streakW, streakH), tex);
                GUI.color = new Color(1.0f, 0.98f, 1.0f, ratio);
                GUI.DrawTexture(new Rect(lastBubbleCenterScreen.x - streakW * 0.48f, lastBubbleCenterScreen.y - streakH * 0.25f, streakW * 0.96f, streakH * 0.50f), tex);
            }

            // 3. Spinning Korean glyphs with cyan & crimson chromatic afterimages!
            int defaultPx = Mathf.Max(24, Mathf.RoundToInt(34f * s));
            for (int i = 0; i < shatteredGlyphs.Count; i++)
            {
                ShatteredGlyph g = shatteredGlyphs[i];
                float alpha = Mathf.Clamp01(g.life / 0.50f);
                int pxSize = Mathf.RoundToInt((g.fontSize > 0 ? g.fontSize : defaultPx) * g.scale);
                GUIStyle glyphStyle = KatanaDialogueSession.CreateOrGetBubbleTextStyle(pxSize, ref cachedBubbleTextStyle, ref cachedBubbleFontSize);
                glyphStyle.alignment = TextAnchor.MiddleCenter;

                float gw = (g.w > 1f ? g.w : 26f * s) + 14f * s;
                float gh = g.h > 1f ? g.h : 48f * s;

                // Cyan chromatic trail
                GUI.matrix = baseMatrix;
                GUIUtility.RotateAroundPivot(g.angle * 0.9f, g.prevPos2);
                glyphStyle.normal.textColor = new Color(0.18f, 0.92f, 1.0f, alpha * 0.42f);
                GUI.Label(new Rect(g.prevPos2.x - gw * 0.5f, g.prevPos2.y - gh * 0.5f, gw, gh), g.text, glyphStyle);

                // Crimson chromatic trail
                GUI.matrix = baseMatrix;
                GUIUtility.RotateAroundPivot(g.angle * 0.95f, g.prevPos1);
                glyphStyle.normal.textColor = new Color(1.0f, 0.16f, 0.32f, alpha * 0.52f);
                GUI.Label(new Rect(g.prevPos1.x - gw * 0.5f, g.prevPos1.y - gh * 0.5f, gw, gh), g.text, glyphStyle);

                // Crisp main glyph
                GUI.matrix = baseMatrix;
                GUIUtility.RotateAroundPivot(g.angle, g.pos);
                KatanaDialogueSession.DrawOutlinedArcadeGlyph(new Rect(g.pos.x - gw * 0.5f, g.pos.y - gh * 0.5f, gw, gh), g.text, glyphStyle, new Color(g.color.r, g.color.g, g.color.b, alpha));
            }

            GUI.matrix = baseMatrix;
            GUI.color = Color.white;
        }

        private void DrawKatanaZeroVhsEndingScreen()
        {
            Texture2D tex = GetSolidTex();
            float s = Mathf.Clamp(Screen.height / 1080f, 0.72f, 1.35f);
            float panelAlpha = Mathf.Clamp01((endingFadeAlpha - 0.45f) / 0.45f);
            float t = Time.unscaledTime;

            // 1. Authentic VHS scanlines + subtle chromatic tracking band
            GUI.color = new Color(0.08f, 0.10f, 0.15f, 0.15f * panelAlpha);
            float scanStep = Mathf.Max(3f, Mathf.Round(4f * s));
            for (float y = 0f; y < Screen.height; y += scanStep)
            {
                GUI.DrawTexture(new Rect(0f, y, Screen.width, 1.5f), tex);
            }
            float bandY = (t * 92f * s) % (Screen.height + 80f * s) - 40f * s;
            GUI.color = new Color(0.75f, 0.88f, 1.0f, 0.05f * panelAlpha);
            GUI.DrawTexture(new Rect(0f, bandY, Screen.width, 24f * s), tex);
            GUI.color = new Color(1.0f, 0.25f, 0.35f, 0.035f * panelAlpha);
            GUI.DrawTexture(new Rect(0f, bandY + 4f * s, Screen.width, 6f * s), tex);
            GUI.color = Color.white;

            // 2. Minimal VHS Camcorder OSD
            GUIStyle osdStyle = CreateDialogueTextStyle(Mathf.Max(14, Mathf.RoundToInt(18f * s)));
            int mins = Mathf.FloorToInt(clearDurationSeconds / 60f);
            float secs = clearDurationSeconds % 60f;
            osdStyle.normal.textColor = new Color(0.92f, 0.94f, 0.98f, 0.88f * panelAlpha);
            GUI.Label(new Rect(48f * s, 36f * s, 260f * s, 36f * s), "❚❚ PAUSE", osdStyle);

            osdStyle.alignment = TextAnchor.UpperRight;
            GUI.Label(new Rect(Screen.width - 360f * s, 36f * s, 312f * s, 36f * s), $"SP  00:{mins:00}:{Mathf.FloorToInt(secs):00}", osdStyle);

            // 3. Centerpiece Headline ONLY: MISSION COMPLETE (with subtle VHS chromatic glitch edge)
            GUIStyle titleStyle = CreateDialogueTextStyle(Mathf.Max(28, Mathf.RoundToInt(42f * s)));
            titleStyle.alignment = TextAnchor.MiddleCenter;

            float glitchPulse = Mathf.Sin(t * 24f) > 0.92f ? Random.Range(-3f, 3f) * s : 0f;
            float cy = Screen.height * 0.46f;
            Rect titleRect = new Rect(0f, cy - 30f * s, Screen.width, 60f * s);

            titleStyle.normal.textColor = new Color(0.18f, 0.92f, 1.0f, 0.45f * panelAlpha);
            GUI.Label(new Rect(titleRect.x - 2f * s + glitchPulse, titleRect.y, titleRect.width, titleRect.height), "MISSION COMPLETE", titleStyle);

            titleStyle.normal.textColor = new Color(1.0f, 0.16f, 0.28f, 0.45f * panelAlpha);
            GUI.Label(new Rect(titleRect.x + 2f * s - glitchPulse, titleRect.y, titleRect.width, titleRect.height), "MISSION COMPLETE", titleStyle);

            titleStyle.normal.textColor = new Color(0.97f, 0.98f, 1.0f, panelAlpha);
            GUI.Label(titleRect, "MISSION COMPLETE", titleStyle);

            // 4. Bottom VHS Transport Controls
            GUIStyle promptStyle = CreateDialogueTextStyle(Mathf.Max(12, Mathf.RoundToInt(15f * s)));
            promptStyle.alignment = TextAnchor.MiddleCenter;
            promptStyle.normal.textColor = new Color(0.92f, 0.78f, 0.38f, panelAlpha);
            GUI.Label(
                new Rect(0f, Screen.height - 92f * s, Screen.width, 32f * s),
                "[R] RETRY (보스전 재도전)    |    [ENTER / ESC / T] TITLE",
                promptStyle);

            GUI.color = Color.white;
        }

        private void OnGUI()
        {
            var enc = BossRoomEncounterController.Instance;
            var boss = Object.FindFirstObjectByType<BossSecurityRobot>();
            bool bossDefeated = (enc != null && enc.EncounterCompleted) || (boss != null && boss.IsDead);
            float s = Mathf.Clamp(Screen.height / 1080f, 0.72f, 1.35f);

            // 1. East Blast Door Console [E] Prompt (During Blackout before door opens)
            if (bossDefeated && !isDoorFullyOpen && !isOwnerDead)
            {
                bool near = IsPlayerNearConsole();
                string prompt = isConsoleActivated
                    ? "⚙ 사령실 방폭문 개방 중..."
                    : (near
                        ? "▶ [E] 키를 눌러 동쪽 사령실 방폭문 개방 ◀"
                        : "우측 사령실 방폭문 제어 콘솔(녹색 비상등)로 이동해 [E] 키로 문을 여세요");

                float pw = Mathf.Min(Screen.width - 32f * s, Mathf.Round(560f * s));
                float ph = Mathf.Round(38f * s);
                Rect pr = new Rect(Mathf.Round((Screen.width - pw) * 0.5f), Mathf.Round(108f * s), pw, ph);
                GUI.color = new Color(0.02f, 0.03f, 0.05f, 0.94f);
                GUI.DrawTexture(pr, GetSolidTex());
                GUIStyle pst = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = Mathf.Max(11, Mathf.RoundToInt(15f * s)),
                    fontStyle = FontStyle.Bold
                };
                pst.normal.textColor = near
                    ? new Color(0.25f, 1.0f, 0.65f, 1f)
                    : new Color(0.85f, 0.96f, 0.88f, 0.92f);
                GUI.color = Color.white;
                GUI.Label(pr, prompt, pst);
            }

            // 2A. Active Katana ZERO Dialogue + Player Reply + Choices / 1st-Person POV
            if (isCowering && !isOwnerDead)
            {
                if (endingPhase == EndingPhase.FirstPersonPovAim || endingPhase == EndingPhase.FirstPersonPovShot)
                {
                    DrawFirstPersonPovOverlay(s);
                }
                else
                {
                    DrawOwnerDialogueBubble(s);
                    DrawPlayerReplyBubble(s);
                    DrawDialogueChoices(s);

                    if (endingPhase == EndingPhase.PickUpRaise && povFadeInAlpha > 0.01f)
                    {
                        GUI.color = new Color(0.01f, 0.01f, 0.02f, povFadeInAlpha);
                        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), GetSolidTex());
                        GUI.color = Color.white;
                    }
                }
            }

            if (endingPhase == EndingPhase.FirstPersonPovAim && povFadeInAlpha > 0.01f)
            {
                GUI.color = new Color(0.01f, 0.01f, 0.02f, povFadeInAlpha);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), GetSolidTex());
                GUI.color = Color.white;
            }

            // 2B. Shattered Bubble Shards, Cut Interrupt Sparks & Flying Chromatic Glyphs
            if (shatteredGlyphs.Count > 0 || shatteredShards.Count > 0 || bubbleSlashStreakTimer > 0f)
            {
                DrawShatteredSpeechBubbleAndGlyphs(s);
            }

            // 3. Crimson & Black Silhouette Slash Flash Overlay (Instant Execution Impact)
            if (silhouetteFlashTimer > 0f)
            {
                float flashRatio = Mathf.Clamp01(silhouetteFlashTimer / 0.18f);
                GUI.color = flashRatio > 0.55f
                    ? new Color(0.86f, 0.04f, 0.16f, 0.88f)
                    : new Color(0.02f, 0.01f, 0.03f, 0.72f * flashRatio);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), GetSolidTex());

                GUI.color = new Color(1.0f, 0.96f, 0.98f, flashRatio);
                float slashY = Screen.height * 0.52f;
                GUI.DrawTexture(new Rect(0f, slashY - 4f, Screen.width, 8f), GetSolidTex());
                GUI.color = Color.white;
            }

            // 4. Ending Fade-to-Black & Minimal VHS MISSION COMPLETE Screen
            if (endingFadeAlpha > 0.01f)
            {
                GUI.color = new Color(0.01f, 0.01f, 0.02f, endingFadeAlpha);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), GetSolidTex());
                GUI.color = Color.white;
            }

            if (showEndingScreen)
            {
                DrawKatanaZeroVhsEndingScreen();
            }
        }
    }
}
