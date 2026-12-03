using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using CROW.CameraSystem;
using CROW.Combat;
using CROW.Environment;
using CROW.Player;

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

        private static readonly string[] CrimsonKeywords = { "칼", "말 못 해", "위험", "죽일", "으아아악", "살려줘", "제발" };
        private static readonly string[] YellowKeywords = { "돈", "금고", "자금", "전부", "원하는" };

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

        private struct LaidOutGlyph
        {
            public string ch;
            public float x;
            public float y;
            public float w;
            public int sourceIndex;
        }

        private readonly List<ShatteredGlyph> shatteredGlyphs = new List<ShatteredGlyph>(96);
        private readonly List<ShatteredBubbleShard> shatteredShards = new List<ShatteredBubbleShard>(72);
        private readonly List<LaidOutGlyph> layoutScratch = new List<LaidOutGlyph>(96);
        private readonly List<LaidOutGlyph> lastOwnerGlyphs = new List<LaidOutGlyph>(96);
        private readonly List<LaidOutGlyph> lastPlayerGlyphs = new List<LaidOutGlyph>(48);
        private readonly Rect[] cachedChoiceRects = new Rect[3];
        private readonly DialogueChoice[] phaseChoiceScratch = new DialogueChoice[3];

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
        private Vector2 lastBubbleCenterScreen;
        private float bubbleSlashStreakTimer;
        private float bubbleSlashDirX = 1f;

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
        private static Texture2D s_ScanlineTex;
        private static AudioClip s_OwnerBlipClip;
        private static AudioClip s_PlayerBlipClip;
        private static AudioClip s_InterruptZapClip;
        private static AudioClip s_ChoiceTickClip;
        private static AudioClip s_ShatterExecClip;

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

        private static Texture2D GetScanlineTex()
        {
            if (s_ScanlineTex != null) return s_ScanlineTex;
            const int W = 4;
            const int H = 4;
            s_ScanlineTex = new Texture2D(W, H, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };
            Color32 darkA = new Color32(8, 9, 15, 245);
            Color32 darkB = new Color32(13, 14, 22, 245);
            Color32[] px = new Color32[W * H];
            for (int y = 0; y < H; y++)
            {
                Color32 c = (y % 2 == 0) ? darkA : darkB;
                for (int x = 0; x < W; x++)
                {
                    px[y * W + x] = c;
                }
            }
            s_ScanlineTex.SetPixels32(px);
            s_ScanlineTex.Apply();
            return s_ScanlineTex;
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
                uiAudioSource.volume = 0.55f;
            }
            if (s_OwnerBlipClip == null) s_OwnerBlipClip = CreateToneClip("KZ_OwnerBlip", 365f, 320f, 0.032f, 0.22f, false);
            if (s_PlayerBlipClip == null) s_PlayerBlipClip = CreateToneClip("KZ_PlayerBlip", 175f, 150f, 0.038f, 0.28f, false);
            if (s_InterruptZapClip == null) s_InterruptZapClip = CreateToneClip("KZ_InterruptZap", 960f, 210f, 0.14f, 0.40f, true);
            if (s_ChoiceTickClip == null) s_ChoiceTickClip = CreateToneClip("KZ_ChoiceTick", 640f, 520f, 0.035f, 0.24f, false);
            if (s_ShatterExecClip == null) s_ShatterExecClip = CreateToneClip("KZ_ShatterExec", 190f, 48f, 0.28f, 0.55f, true);
        }

        private void PlayUiSound(AudioClip clip, float pitch = 1f)
        {
            if (!Application.isPlaying || clip == null) return;
            EnsureAudioClips();
            uiAudioSource.pitch = pitch;
            uiAudioSource.PlayOneShot(clip);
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

        public bool IsPointerOverDialogueChoice()
        {
            if (!IsDialogueActive || inPlayerReplyBeat || activeChoiceCount <= 0) return false;
            Vector2 mp = Mouse.current != null
                ? Mouse.current.position.ReadValue()
                : (Vector2)Input.mousePosition;
            Vector2 guiPos = new Vector2(mp.x, Screen.height - mp.y);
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
            isCowering = true;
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

            SetDialogueControlsBlocked(true);

            if (ownerRenderer != null && cowerBegSprite != null)
            {
                ownerRenderer.sprite = cowerBegSprite;
            }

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
            currentNodeIndex = Mathf.Clamp(nextIdx, 0, DialogueGraph.Length - 1);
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

        private void UpdateAutomatedDashAimUi()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return;
            var dashSkill = playerTransform.GetComponent<PlayerSkill_DashSlash>();
            if (dashSkill == null) return;

            float dirX = transform.position.x >= playerTransform.position.x ? 1f : -1f;
            float sweepU = Mathf.Clamp01((nodeTimer - 0.60f) / 0.50f);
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

        private void HandleDialogueInput(DialogueNode node)
        {
            if (inPlayerReplyBeat) return;
            int phaseCount = GetCurrentPhaseChoices(node, out _);
            if (phaseCount <= 0)
            {
                activeChoiceCount = 0;
                return;
            }

            activeChoiceCount = Mathf.Min(phaseCount, cachedChoiceRects.Length);

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame)
                {
                    SelectDialogueChoice(0);
                    return;
                }
                if (activeChoiceCount >= 2 && (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame))
                {
                    SelectDialogueChoice(1);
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
                    SelectDialogueChoice(selectedChoiceIndex);
                    return;
                }
            }

            Vector2 mp = Mouse.current != null
                ? Mouse.current.position.ReadValue()
                : (Vector2)Input.mousePosition;
            Vector2 guiPos = new Vector2(mp.x, Screen.height - mp.y);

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

            bool leftClicked = Mouse.current != null
                ? Mouse.current.leftButton.wasPressedThisFrame
                : Input.GetMouseButtonDown(0);
            if (leftClicked && newHover != -1)
            {
                SelectDialogueChoice(newHover);
            }
        }

        private void Update()
        {
            FindPlayerIfNeeded();

            var enc = BossRoomEncounterController.Instance;
            var boss = Object.FindFirstObjectByType<BossSecurityRobot>();
            bool bossDefeated = (enc != null && enc.EncounterCompleted) || (boss != null && boss.IsDead);
            float udt = Mathf.Min(0.05f, Time.unscaledDeltaTime);

            // Keep pre-execution interrupt cut sparks ticking smoothly even before execution
            if (!isOwnerDead)
            {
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

            // 3. Katana ZERO Interactive Dialogue Flow
            if (!isOwnerDead)
            {
                if (!isCowering && bossDefeated && isConsoleActivated && playerTransform != null && playerTransform.position.x >= 161.8f)
                {
                    BeginDialogueConfrontation();
                }

                if (isCowering)
                {
                    float targetX = ownerInitialWorldPos.x + 1.15f;
                    float curX = Mathf.MoveTowards(transform.position.x, targetX, 1.8f * Time.deltaTime);
                    transform.position = new Vector3(curX, ownerInitialWorldPos.y, ownerInitialWorldPos.z);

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

                    if (node.isPostDialogueFreeMove && !hasTriggeredAutoDash)
                    {
                        if (nodeTimer >= 1.65f)
                        {
                            ExecuteAutomatedDashSlashFinale();
                            return;
                        }
                        if (nodeTimer >= 0.60f)
                        {
                            UpdateAutomatedDashAimUi();
                        }
                    }

                    HandleDialogueInput(node);

                    if (nodeTimer >= node.duration)
                    {
                        if (node.isPostDialogueFreeMove)
                        {
                            nodeTimer = 0f;
                            visibleCharCount = 1;
                            prevBlipCharCount = 0;
                        }
                        else if (!string.IsNullOrEmpty(node.timeoutPlayerGlare))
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

        private Rect ComputeWorldAnchoredBubbleRect(Vector3 worldAnchor, float maxW, out Vector2 tailTipScreen)
        {
            tailTipScreen = new Vector2(Screen.width * 0.72f, Screen.height * 0.56f);
            UnityEngine.Camera cam = UnityEngine.Camera.main;
            if (cam != null)
            {
                Vector3 sp = cam.WorldToScreenPoint(worldAnchor);
                if (sp.z > 0f)
                {
                    tailTipScreen = new Vector2(sp.x, Screen.height - sp.y);
                }
            }

            float bw = Mathf.Min(maxW, Screen.width - 48f);
            float bh = 96f;
            float bx = Mathf.Clamp(tailTipScreen.x - bw * 0.56f, 24f, Screen.width - bw - 24f);
            float by = Mathf.Clamp(tailTipScreen.y - bh - 34f, 62f, Screen.height * 0.46f);
            return new Rect(bx, by, bw, bh);
        }

        private static Rect ComputeDialogueTextArea(Rect br)
        {
            return new Rect(br.x + 18f, br.y + 14f, br.width - 36f, br.height - 26f);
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

        private static void LayoutDialogueGlyphs(string line, int maxVisibleCount, Rect textArea, GUIStyle charStyle, List<LaidOutGlyph> output)
        {
            output.Clear();
            int count = Mathf.Clamp(maxVisibleCount, 0, line.Length);
            if (count <= 0) return;

            const float lineHeight = 28f;
            float cursorX = textArea.x;
            float cursorY = textArea.y;
            float maxX = textArea.xMax;
            GUIContent measure = new GUIContent();

            var breakBefore = new HashSet<int>();
            float simX = textArea.x;
            int idx = 0;
            while (idx < line.Length)
            {
                if (line[idx] == ' ')
                {
                    measure.text = " ";
                    simX += charStyle.CalcSize(measure).x;
                    idx++;
                    continue;
                }

                int wordStart = idx;
                float wordWidth = 0f;
                while (idx < line.Length && line[idx] != ' ')
                {
                    measure.text = line[idx].ToString();
                    wordWidth += charStyle.CalcSize(measure).x;
                    idx++;
                }

                if (simX > textArea.x + 2f && simX + wordWidth > maxX)
                {
                    breakBefore.Add(wordStart);
                    simX = textArea.x;
                }
                simX += wordWidth;
            }

            for (int i = 0; i < count; i++)
            {
                if (breakBefore.Contains(i))
                {
                    cursorX = textArea.x;
                    cursorY += lineHeight;
                }

                char ch = line[i];
                string chStr = ch.ToString();
                measure.text = chStr;
                float cw = ch == ' ' ? 5.5f : Mathf.Max(4f, charStyle.CalcSize(measure).x - 0.5f);

                if (ch != ' ')
                {
                    output.Add(new LaidOutGlyph
                    {
                        ch = chStr,
                        x = cursorX,
                        y = cursorY,
                        w = cw,
                        sourceIndex = i
                    });
                }

                cursorX += cw;
            }
        }

        private static void FallbackComputeGlyphs(string line, int count, Rect textArea, List<LaidOutGlyph> output)
        {
            output.Clear();
            float curX = textArea.x;
            float curY = textArea.y;
            const float lineStep = 28f;
            for (int i = 0; i < count; i++)
            {
                char c = line[i];
                if (c == '\n')
                {
                    curX = textArea.x;
                    curY += lineStep;
                    continue;
                }
                float adv = char.IsWhiteSpace(c) ? 6.5f : (c < 128 ? 11.5f : 19.0f);
                if (curX + adv > textArea.xMax && curX > textArea.x)
                {
                    curX = textArea.x;
                    curY += lineStep;
                }
                if (!char.IsWhiteSpace(c))
                {
                    output.Add(new LaidOutGlyph { ch = c.ToString(), x = curX, y = curY, w = adv, sourceIndex = i });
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

        private void ShatterGlyphList(string sourceLine, Rect br, List<LaidOutGlyph> glyphs, int maxLen, Color overrideNormalColor)
        {
            int limit = Mathf.Min(maxLen, glyphs.Count);
            for (int i = 0; i < limit; i++)
            {
                LaidOutGlyph lg = glyphs[i];
                Vector2 charPos = new Vector2(lg.x + lg.w * 0.5f, lg.y + 12f);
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

            DialogueNode node = DialogueGraph[Mathf.Clamp(currentNodeIndex, 0, DialogueGraph.Length - 1)];
            string activeLine = !string.IsNullOrEmpty(frozenCutOwnerLine) ? frozenCutOwnerLine : node.ownerLine;
            int cutLen = isCowering ? Mathf.Clamp(visibleCharCount, 4, activeLine.Length) : Mathf.Min(16, activeLine.Length);

            Rect ownerBr = (lastOwnerGlyphNode == currentNodeIndex && lastOwnerBubbleRect.width > 1f)
                ? lastOwnerBubbleRect
                : ComputeWorldAnchoredBubbleRect(transform.position + new Vector3(-0.08f, 1.85f, 0f), 460f, out _);

            lastBubbleCenterScreen = ownerBr.center;

            // 1. Shatter Owner speech bubble + glyphs
            ShatterBubbleShardsForRect(ownerBr, new Color(0.92f, 0.94f, 0.98f, 0.96f), !node.isPostDialogueFreeMove);

            layoutScratch.Clear();
            if (lastOwnerGlyphNode == currentNodeIndex && lastOwnerGlyphs.Count > 0)
            {
                int copyCount = Mathf.Min(cutLen, lastOwnerGlyphs.Count);
                for (int i = 0; i < copyCount; i++) layoutScratch.Add(lastOwnerGlyphs[i]);
            }
            else
            {
                FallbackComputeGlyphs(activeLine, cutLen, ComputeDialogueTextArea(ownerBr), layoutScratch);
            }
            ShatterGlyphList(activeLine, ownerBr, layoutScratch, layoutScratch.Count, new Color(0.95f, 0.96f, 0.99f, 1f));

            // 2. Also shatter Player bubble if cutting mid-reply
            if (inPlayerReplyBeat && !string.IsNullOrEmpty(activePlayerLine) && lastPlayerGlyphs.Count > 0)
            {
                ShatterBubbleShardsForRect(lastPlayerBubbleRect, new Color(0.22f, 0.92f, 1.0f, 0.96f), false);
                ShatterGlyphList(activePlayerLine, lastPlayerBubbleRect, lastPlayerGlyphs, lastPlayerGlyphs.Count, new Color(0.45f, 0.94f, 1.0f, 1f));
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

            SpawnShatteredSpeechBubble(dirX);
            PlayUiSound(s_ShatterExecClip, 1f);

            isOwnerDead = true;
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
            endingSequenceTimer = 0f;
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

        private static void DrawOutlinedArcadeGlyph(Rect r, string ch, GUIStyle style, Color fillCol)
        {
            style.normal.textColor = new Color(0.01f, 0.01f, 0.02f, 0.98f);
            GUI.Label(new Rect(r.x - 1.5f, r.y, r.width, r.height), ch, style);
            GUI.Label(new Rect(r.x + 1.5f, r.y, r.width, r.height), ch, style);
            GUI.Label(new Rect(r.x, r.y - 1.5f, r.width, r.height), ch, style);
            GUI.Label(new Rect(r.x, r.y + 1.5f, r.width, r.height), ch, style);

            style.normal.textColor = fillCol;
            GUI.Label(r, ch, style);
        }

        private static void DrawChamferedPixelBubble(Rect br, Color borderCol, Vector2 tailTip)
        {
            const float P = 3f;
            Texture2D solid = GetSolidTex();
            Texture2D scan = GetScanlineTex();

            // 1. Chamfered pixel drop shadow
            GUI.color = new Color(0f, 0f, 0f, 0.76f);
            GUI.DrawTexture(new Rect(br.x + P * 2f, br.y + P, br.width - P * 2f, br.height + P), solid);

            // 2. Crisp chamfered pixel border (corners cut by 1 pixel step P)
            GUI.color = borderCol;
            GUI.DrawTexture(new Rect(br.x + P, br.y, br.width - P * 2f, br.height), solid);
            GUI.DrawTexture(new Rect(br.x, br.y + P, br.width, br.height - P * 2f), solid);

            // 3. Dark scanline-textured interior fill
            GUI.color = Color.white;
            Rect inner = new Rect(br.x + P, br.y + P, br.width - P * 2f, br.height - P * 2f);
            GUI.DrawTextureWithTexCoords(inner, scan, new Rect(0f, 0f, inner.width / 8f, inner.height / 8f));

            // 4. Stepped pixel speech pointer tail
            float notchX = Mathf.Clamp(tailTip.x, br.x + 28f, br.xMax - 28f);
            for (int step = 0; step < 4; step++)
            {
                float w = (4 - step) * P * 1.4f;
                float nx = Mathf.Lerp(notchX, tailTip.x, step * 0.16f) - w * 0.5f;
                float ny = br.yMax - P + step * P;
                GUI.color = borderCol;
                GUI.DrawTexture(new Rect(nx - P, ny, w + P * 2f, P), solid);
                GUI.color = new Color(0.04f, 0.04f, 0.07f, 0.97f);
                GUI.DrawTexture(new Rect(nx, ny - 1f, w, P + 1f), solid);
            }

            GUI.color = Color.white;
        }

        private void DrawOwnerDialogueBubble()
        {
            DialogueNode node = DialogueGraph[Mathf.Clamp(currentNodeIndex, 0, DialogueGraph.Length - 1)];
            bool isFrozenCut = !string.IsNullOrEmpty(frozenCutOwnerLine);
            string fullLine = isFrozenCut ? frozenCutOwnerLine : node.ownerLine;
            int count = isFrozenCut ? fullLine.Length : Mathf.Clamp(visibleCharCount, 1, fullLine.Length);

            Rect baseRect = ComputeWorldAnchoredBubbleRect(transform.position + new Vector3(-0.08f, 1.85f, 0f), 460f, out Vector2 tailTip);
            GUIStyle charStyle = CreateDialogueTextStyle(20);

            LayoutDialogueGlyphs(fullLine, fullLine.Length, ComputeDialogueTextArea(baseRect), charStyle, layoutScratch);
            bool twoLines = false;
            float baseY = ComputeDialogueTextArea(baseRect).y;
            for (int i = 0; i < layoutScratch.Count; i++)
            {
                if (layoutScratch[i].y > baseY + 10f)
                {
                    twoLines = true;
                    break;
                }
            }

            float targetH = twoLines ? 94f : 66f;
            Rect br = new Rect(baseRect.x, Mathf.Max(58f, baseRect.yMax - targetH), baseRect.width, targetH);

            if (interruptGlitchTimer > 0f)
            {
                float g = Mathf.Sin(Time.unscaledTime * 95f) * (interruptGlitchTimer * 18f);
                br.x += g;
            }

            Color borderCol = interruptGlitchTimer > 0f
                ? new Color(1.0f, 0.24f, 0.34f, 0.98f)
                : (isFrozenCut ? new Color(0.55f, 0.58f, 0.66f, 0.85f) : new Color(0.92f, 0.94f, 0.98f, 0.98f));

            DrawChamferedPixelBubble(br, borderCol, tailTip);

            Rect textArea = ComputeDialogueTextArea(br);
            LayoutDialogueGlyphs(fullLine, count, textArea, charStyle, layoutScratch);

            lastOwnerGlyphs.Clear();
            lastOwnerGlyphs.AddRange(layoutScratch);
            lastOwnerGlyphNode = currentNodeIndex;
            lastOwnerBubbleRect = br;

            float t = Time.unscaledTime;
            Color baseNormalCol = isFrozenCut ? new Color(0.68f, 0.70f, 0.78f, 0.90f) : new Color(0.96f, 0.97f, 1.0f, 1f);

            for (int i = 0; i < layoutScratch.Count; i++)
            {
                LaidOutGlyph lg = layoutScratch[i];
                int kwType = GetCharKeywordType(fullLine, lg.sourceIndex);

                float dx = 0f;
                float dy = 0f;
                if (kwType == 2)
                {
                    dx = Mathf.Sin(t * 56f + lg.sourceIndex * 1.9f) * 1.65f;
                    dy = Mathf.Cos(t * 48f + lg.sourceIndex * 2.3f) * 1.65f;
                }
                else if (kwType == 1)
                {
                    dy = Mathf.Sin(t * 9.5f + lg.sourceIndex * 0.72f) * 2.3f;
                }

                // 1-frame pop impulse on newest glyph
                float popY = (!isFrozenCut && i == layoutScratch.Count - 1 && (t * 30f % 1f) < 0.45f) ? -2.0f : 0f;

                Color fill = kwType == 2
                    ? new Color(1.0f, 0.18f, 0.28f, 1f)
                    : (kwType == 1 ? new Color(1.0f, 0.88f, 0.24f, 1f) : baseNormalCol);

                Rect gr = new Rect(lg.x + dx, lg.y + dy + popY, lg.w + 8f, 28f);
                DrawOutlinedArcadeGlyph(gr, lg.ch, charStyle, fill);
            }

            // Segmented Katana ZERO timer bar along bottom inner border (Red = interrupt phase, White = patience phase, None = post-dialogue free move)
            if (!isFrozenCut && !node.isPostDialogueFreeMove)
            {
                Texture2D solid = GetSolidTex();
                bool isRedPhase = node.hasInterruptChoice && nodeTimer < node.interruptEndTime;
                float phaseRemain = isRedPhase
                    ? 1f - Mathf.Clamp01(nodeTimer / Mathf.Max(0.1f, node.interruptEndTime))
                    : 1f - Mathf.Clamp01((nodeTimer - node.interruptEndTime) / Mathf.Max(0.1f, node.duration - node.interruptEndTime));

                float barX = br.x + 6f;
                float barY = br.yMax - 8f;
                float totalW = br.width - 12f;

                GUI.color = isRedPhase
                    ? new Color(0.16f, 0.03f, 0.05f, 0.95f)
                    : new Color(0.10f, 0.11f, 0.14f, 0.95f);
                GUI.DrawTexture(new Rect(barX, barY, totalW, 4f), solid);

                int segCount = 36;
                float segStep = totalW / segCount;
                int activeSegs = Mathf.CeilToInt(phaseRemain * segCount);
                for (int s = 0; s < activeSegs; s++)
                {
                    bool isHead = (s == activeSegs - 1);
                    if (isRedPhase)
                    {
                        GUI.color = isHead ? new Color(1.0f, 0.78f, 0.80f, 1f) : new Color(1.0f, 0.14f, 0.24f, 0.98f);
                    }
                    else
                    {
                        GUI.color = isHead ? Color.white : new Color(0.86f, 0.89f, 0.95f, 0.96f);
                    }
                    GUI.DrawTexture(new Rect(barX + s * segStep, barY, Mathf.Max(2f, segStep - 2f), 4f), solid);
                }
            }

            GUI.color = Color.white;
        }

        private void DrawPlayerReplyBubble()
        {
            if (!inPlayerReplyBeat || string.IsNullOrEmpty(activePlayerLine) || playerTransform == null) return;

            Rect baseRect = ComputeWorldAnchoredBubbleRect(playerTransform.position + new Vector3(0.05f, 2.0f, 0f), 320f, out Vector2 tailTip);
            Rect br = new Rect(baseRect.x, Mathf.Max(58f, baseRect.yMax - 64f), baseRect.width, 64f);

            DrawChamferedPixelBubble(br, new Color(0.20f, 0.92f, 1.0f, 0.98f), tailTip);

            GUIStyle style = CreateDialogueTextStyle(20);
            int chars = Mathf.Clamp(Mathf.CeilToInt((playerReplyTimer / Mathf.Max(0.2f, playerReplyDuration)) * activePlayerLine.Length * 3.2f), 1, activePlayerLine.Length);
            LayoutDialogueGlyphs(activePlayerLine, chars, ComputeDialogueTextArea(br), style, layoutScratch);

            lastPlayerGlyphs.Clear();
            lastPlayerGlyphs.AddRange(layoutScratch);
            lastPlayerBubbleRect = br;

            for (int i = 0; i < layoutScratch.Count; i++)
            {
                LaidOutGlyph lg = layoutScratch[i];
                DrawOutlinedArcadeGlyph(new Rect(lg.x, lg.y, lg.w + 8f, 28f), lg.ch, style, new Color(0.75f, 0.98f, 1.0f, 1f));
            }

            GUI.color = Color.white;
        }

        private void DrawDialogueChoices()
        {
            if (inPlayerReplyBeat) return;
            DialogueNode node = DialogueGraph[Mathf.Clamp(currentNodeIndex, 0, DialogueGraph.Length - 1)];
            int count = GetCurrentPhaseChoices(node, out bool isRedInterruptPhase);
            if (count <= 0)
            {
                activeChoiceCount = 0;
                return;
            }

            activeChoiceCount = Mathf.Min(count, cachedChoiceRects.Length);
            selectedChoiceIndex = Mathf.Clamp(selectedChoiceIndex, 0, activeChoiceCount - 1);

            Texture2D solid = GetSolidTex();
            Texture2D scan = GetScanlineTex();
            float t = Time.unscaledTime;

            float choiceW = Mathf.Min(350f, (Screen.width - 96f) / Mathf.Max(1, activeChoiceCount));
            float choiceH = 38f;
            float gap = 18f;
            float totalRowW = activeChoiceCount * choiceW + (activeChoiceCount - 1) * gap;
            float startX = (Screen.width - totalRowW) * 0.5f;
            float rowY = Screen.height - 76f;

            for (int i = 0; i < activeChoiceCount; i++)
            {
                DialogueChoice ch = phaseChoiceScratch[i];
                bool selected = (i == selectedChoiceIndex);
                float liftY = selected ? -4f : 0f;
                Rect cr = new Rect(startX + i * (choiceW + gap), rowY + liftY, choiceW, choiceH);
                cachedChoiceRects[i] = cr;

                Color border = isRedInterruptPhase
                    ? (selected ? new Color(1.0f, 0.20f, 0.30f, 1f) : new Color(0.85f, 0.16f, 0.24f, 0.92f))
                    : (selected ? new Color(0.94f, 0.96f, 1.0f, 1f) : new Color(0.45f, 0.48f, 0.56f, 0.90f));

                // Pixel chamfered choice box
                GUI.color = new Color(0f, 0f, 0f, 0.72f);
                GUI.DrawTexture(new Rect(cr.x + 3f, cr.y + 3f, cr.width, cr.height), solid);

                GUI.color = border;
                GUI.DrawTexture(new Rect(cr.x + 2f, cr.y, cr.width - 4f, cr.height), solid);
                GUI.DrawTexture(new Rect(cr.x, cr.y + 2f, cr.width, cr.height - 4f), solid);

                GUI.color = selected ? new Color(1.1f, 1.1f, 1.2f, 1f) : Color.white;
                Rect inner = new Rect(cr.x + 2f, cr.y + 2f, cr.width - 4f, cr.height - 4f);
                GUI.DrawTextureWithTexCoords(inner, scan, new Rect(0f, 0f, inner.width / 8f, inner.height / 8f));

                GUIStyle badgeStyle = CreateDialogueTextStyle(14);
                badgeStyle.alignment = TextAnchor.MiddleCenter;
                badgeStyle.normal.textColor = isRedInterruptPhase
                    ? new Color(1.0f, 0.24f, 0.34f, 1f)
                    : (selected ? Color.white : new Color(0.75f, 0.78f, 0.85f, 0.9f));

                string prefix = selected ? $"▶ [{i + 1}]" : $"  [{i + 1}]";
                GUI.Label(new Rect(cr.x + 8f, cr.y, 46f, cr.height), prefix, badgeStyle);

                GUIStyle labelStyle = CreateDialogueTextStyle(16);
                labelStyle.alignment = TextAnchor.MiddleLeft;
                Color textCol = isRedInterruptPhase
                    ? new Color(1.0f, 0.36f, 0.42f, 1f)
                    : (selected ? Color.white : new Color(0.84f, 0.86f, 0.92f, 0.92f));
                DrawOutlinedArcadeGlyph(new Rect(cr.x + 56f, cr.y + 1f, cr.width - 122f, cr.height - 2f), ch.label, labelStyle, textCol);

                if (isRedInterruptPhase && Mathf.Sin(t * 16f) > -0.25f)
                {
                    GUIStyle tagSt = CreateDialogueTextStyle(11);
                    tagSt.alignment = TextAnchor.MiddleRight;
                    tagSt.normal.textColor = new Color(1.0f, 0.25f, 0.35f, 0.98f);
                    GUI.Label(new Rect(cr.xMax - 68f, cr.y, 58f, cr.height), "말 끊기!", tagSt);
                }
            }

            GUIStyle footerStyle = CreateDialogueTextStyle(12);
            footerStyle.alignment = TextAnchor.MiddleCenter;
            footerStyle.normal.textColor = new Color(0.72f, 0.75f, 0.84f, 0.78f);
            string footerText = isRedInterruptPhase
                ? "[1 / 클릭 / E] 말 끊기"
                : "[1·2 / 클릭] 선택   |   [↑↓ + E/Space]";
            GUI.Label(new Rect(0f, rowY + choiceH + 4f, Screen.width, 20f), footerText, footerStyle);

            GUI.color = Color.white;
        }

        private void DrawShatteredSpeechBubbleAndGlyphs()
        {
            Texture2D tex = GetSolidTex();
            Matrix4x4 baseMatrix = GUI.matrix;

            // 1. Tumbling pixel dialogue shards & cut glitch sparks
            for (int i = 0; i < shatteredShards.Count; i++)
            {
                ShatteredBubbleShard s = shatteredShards[i];
                float alpha = Mathf.Clamp01(s.life / Mathf.Max(0.15f, s.maxLife * 0.45f)) * s.color.a;
                GUI.matrix = baseMatrix;
                GUIUtility.RotateAroundPivot(s.angle, s.pos);
                GUI.color = new Color(s.color.r, s.color.g, s.color.b, alpha);
                GUI.DrawTexture(new Rect(s.pos.x - s.size.x * 0.5f, s.pos.y - s.size.y * 0.5f, s.size.x, s.size.y), tex);
            }

            // 2. Katana ZERO Dual Chromatic Diagonal Slash Streak across the dialogue box
            if (bubbleSlashStreakTimer > 0f)
            {
                float ratio = Mathf.Clamp01(bubbleSlashStreakTimer / 0.52f);
                GUI.matrix = baseMatrix;
                GUIUtility.RotateAroundPivot(-14f * bubbleSlashDirX, lastBubbleCenterScreen);
                float streakW = 620f;
                float streakH = Mathf.Max(2f, 11f * ratio);
                GUI.color = new Color(1.0f, 0.14f, 0.30f, ratio * 0.65f);
                GUI.DrawTexture(new Rect(lastBubbleCenterScreen.x - streakW * 0.5f - 4f, lastBubbleCenterScreen.y - streakH * 0.5f + 3f, streakW, streakH), tex);
                GUI.color = new Color(0.16f, 0.92f, 1.0f, ratio * 0.88f);
                GUI.DrawTexture(new Rect(lastBubbleCenterScreen.x - streakW * 0.5f, lastBubbleCenterScreen.y - streakH * 0.5f, streakW, streakH), tex);
                GUI.color = new Color(1.0f, 0.98f, 1.0f, ratio);
                GUI.DrawTexture(new Rect(lastBubbleCenterScreen.x - streakW * 0.48f, lastBubbleCenterScreen.y - streakH * 0.25f, streakW * 0.96f, streakH * 0.50f), tex);
            }

            // 3. Spinning Korean glyphs with cyan & crimson chromatic afterimages!
            GUIStyle glyphStyle = CreateDialogueTextStyle(20);
            glyphStyle.alignment = TextAnchor.MiddleCenter;

            for (int i = 0; i < shatteredGlyphs.Count; i++)
            {
                ShatteredGlyph g = shatteredGlyphs[i];
                float alpha = Mathf.Clamp01(g.life / 0.50f);
                glyphStyle.fontSize = Mathf.RoundToInt(20f * g.scale);

                // Cyan chromatic trail
                GUI.matrix = baseMatrix;
                GUIUtility.RotateAroundPivot(g.angle * 0.9f, g.prevPos2);
                glyphStyle.normal.textColor = new Color(0.18f, 0.92f, 1.0f, alpha * 0.42f);
                GUI.Label(new Rect(g.prevPos2.x - 16f, g.prevPos2.y - 16f, 32f, 32f), g.text, glyphStyle);

                // Crimson chromatic trail
                GUI.matrix = baseMatrix;
                GUIUtility.RotateAroundPivot(g.angle * 0.95f, g.prevPos1);
                glyphStyle.normal.textColor = new Color(1.0f, 0.16f, 0.32f, alpha * 0.52f);
                GUI.Label(new Rect(g.prevPos1.x - 16f, g.prevPos1.y - 16f, 32f, 32f), g.text, glyphStyle);

                // Crisp main glyph
                GUI.matrix = baseMatrix;
                GUIUtility.RotateAroundPivot(g.angle, g.pos);
                DrawOutlinedArcadeGlyph(new Rect(g.pos.x - 16f, g.pos.y - 16f, 32f, 32f), g.text, glyphStyle, new Color(g.color.r, g.color.g, g.color.b, alpha));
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

            // 1. East Blast Door Console [E] Prompt (During Blackout before door opens)
            if (bossDefeated && !isDoorFullyOpen && !isOwnerDead)
            {
                bool near = IsPlayerNearConsole();
                string prompt = isConsoleActivated
                    ? "⚙ 사령실 방폭문 개방 중..."
                    : (near
                        ? "▶ [E] 키를 눌러 동쪽 사령실 방폭문 개방 ◀"
                        : "우측 사령실 방폭문 제어 콘솔(녹색 비상등)로 이동해 [E] 키로 문을 여세요");

                float s = Mathf.Clamp(Screen.height / 1080f, 0.72f, 1.35f);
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

            // 2A. Active Katana ZERO Dialogue + Player Reply + Choices
            if (isCowering && !isOwnerDead)
            {
                DrawOwnerDialogueBubble();
                DrawPlayerReplyBubble();
                DrawDialogueChoices();
            }

            // 2B. Shattered Bubble Shards, Cut Interrupt Sparks & Flying Chromatic Glyphs
            if (shatteredGlyphs.Count > 0 || shatteredShards.Count > 0 || bubbleSlashStreakTimer > 0f)
            {
                DrawShatteredSpeechBubbleAndGlyphs();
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
