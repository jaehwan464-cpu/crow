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
    /// 05_Boss_Prototype 카타나 제로(Katana ZERO) 스타일 네오 누아르 펜트하우스 엔딩 컨트롤러.
    /// - 플레이어가 펜트하우스 집무실에 진입하면 시네마틱 레터박스(Letterbox)가 작동하며,
    ///   공장 주인이 무릎을 꿇고 카타나 제로 특유의 칠흑색·순백 테두리 말풍선(핵심 구걸 단어 적색/황색 격렬한 떨림)으로 목숨을 구걸합니다.
    /// - 대사 도중 언제든 베어버리는 즉시 참격선이 말풍선과 공장 주인을 동시에 가로지르며
    ///   말풍선 파편과 모든 한글 글자(Glyph)가 회전하며 산산조각 나 흩어지고, VHS 테이프 완료 화면으로 전환됩니다.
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

        private static readonly string[] BeggingLines =
        {
            "잠깐, 내 말을 들어보게…! 난 그저 상부의 명령을 따랐을 뿐이야!",
            "도, 돈인가?! 금고에 있는 걸 전부 주겠네! 원하는 만큼 다 가져가!",
            "제발… 목숨만은 살려주게! 칼을 거둬줘—!",
            "으아아악! 오지 마, 제발 살려줘…!!"
        };

        // Keywords highlighted in Katana ZERO Blood-Red (#FF1E3A) or Electric Yellow (#FFE036)
        private static readonly string[] CrimsonKeywords = { "명령", "제발", "목숨", "살려주게", "칼", "으아아악", "살려줘" };
        private static readonly string[] YellowKeywords = { "돈", "금고", "전부", "원하는" };

        private struct ShatteredGlyph
        {
            public string text;
            public Vector2 pos;
            public Vector2 vel;
            public float angle;
            public float angularVel;
            public float scale;
            public Color color;
            public float life;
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
        }

        private readonly List<ShatteredGlyph> shatteredGlyphs = new List<ShatteredGlyph>(64);
        private readonly List<ShatteredBubbleShard> shatteredShards = new List<ShatteredBubbleShard>(48);

        private Vector3 doorClosedLocalPos;
        private Vector3 ownerInitialWorldPos;
        private bool initialPosCached;

        private bool isConsoleActivated;
        private bool isDoorFullyOpen;
        private float doorOpenProgress;

        private bool isCowering;
        private bool isOwnerDead;
        private int currentLineIndex;
        private float lineTimer;
        private int visibleCharCount;
        private float letterboxRatio;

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

        public OwnerType Owner => OwnerType.Enemy;
        public bool IsDead => isOwnerDead;
        public bool IsConsoleActivated => isConsoleActivated;
        public bool IsDoorFullyOpen => isDoorFullyOpen;
        public bool IsOwnerExecuted => isOwnerDead;

        private static Texture2D s_SolidTex;

        private static Texture2D GetSolidTex()
        {
            if (s_SolidTex != null) return s_SolidTex;
            s_SolidTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            s_SolidTex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            s_SolidTex.Apply();
            return s_SolidTex;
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
            battleStartTime = Time.time;
        }

        private void OnDestroy()
        {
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

            isConsoleActivated = false;
            isDoorFullyOpen = false;
            doorOpenProgress = 0f;

            isCowering = false;
            isOwnerDead = false;
            currentLineIndex = 0;
            lineTimer = 0f;
            visibleCharCount = 0;
            letterboxRatio = 0f;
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
                CameraFollow.Instance.SetBounds(true, expandedBoundsMin, expandedBoundsMax, null, 0f);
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

        private void Update()
        {
            FindPlayerIfNeeded();

            var enc = BossRoomEncounterController.Instance;
            bool bossDefeated = enc != null && enc.EncounterCompleted;
            float udt = Mathf.Min(0.05f, Time.unscaledDeltaTime);

            // 1. East Blast Door Console [E] Interaction
            if (bossDefeated && !isConsoleActivated && IsPlayerNearConsole())
            {
                bool ePressed = (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                    || Input.GetKeyDown(KeyCode.E);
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

            // 3. Katana ZERO Letterbox Framing when inside Penthouse Office
            bool inPenthouse = isCowering || isOwnerDead || (playerTransform != null && playerTransform.position.x >= 157.2f);
            letterboxRatio = Mathf.MoveTowards(letterboxRatio, inPenthouse ? 1f : 0f, udt * 2.8f);

            // 4. Factory Owner Cower & Begging Behavior
            if (!isOwnerDead)
            {
                if (!isCowering && playerTransform != null && (playerTransform.position.x >= 158.0f || (isConsoleActivated && Vector2.Distance(playerTransform.position, transform.position) <= 10.8f)))
                {
                    isCowering = true;
                    currentLineIndex = 0;
                    lineTimer = 0f;
                    visibleCharCount = 0;
                    if (ownerRenderer != null && cowerBegSprite != null)
                    {
                        ownerRenderer.sprite = cowerBegSprite;
                    }
                }

                if (isCowering)
                {
                    float targetX = ownerInitialWorldPos.x + 1.15f;
                    float curX = Mathf.MoveTowards(transform.position.x, targetX, 1.8f * Time.deltaTime);
                    float trembleX = Mathf.Sin(Time.unscaledTime * 46f) * 0.028f;
                    transform.position = new Vector3(curX + trembleX, ownerInitialWorldPos.y, ownerInitialWorldPos.z);

                    string fullLine = BeggingLines[currentLineIndex];
                    lineTimer += Time.deltaTime;
                    visibleCharCount = Mathf.Clamp(Mathf.FloorToInt(lineTimer * 30f), 1, fullLine.Length);

                    if (lineTimer >= 3.4f)
                    {
                        lineTimer = 0f;
                        visibleCharCount = 1;
                        currentLineIndex = (currentLineIndex + 1) % BeggingLines.Length;
                    }
                }
                return;
            }

            // 5. Post-Execution Timers & Shattered Speech Bubble / Glyph Physics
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
                endingFadeAlpha = Mathf.MoveTowards(endingFadeAlpha, 0.95f, udt * 1.15f);
                if (endingFadeAlpha >= 0.45f)
                {
                    showEndingScreen = true;
                }
            }
        }

        private void UpdateShatteredBubbleAndGlyphs(float udt)
        {
            const float gravity = 820f;

            for (int i = shatteredShards.Count - 1; i >= 0; i--)
            {
                ShatteredBubbleShard s = shatteredShards[i];
                s.life -= udt;
                if (s.life <= 0f)
                {
                    shatteredShards.RemoveAt(i);
                    continue;
                }
                s.vel.y += gravity * 0.82f * udt;
                s.vel.x *= (1f - 1.1f * udt);
                s.pos += s.vel * udt;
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
                g.vel.y += gravity * udt;
                g.vel.x *= (1f - 0.80f * udt);
                g.pos += g.vel * udt;
                g.angle += g.angularVel * udt;
                shatteredGlyphs[i] = g;
            }
        }

        private Rect ComputeSpeechBubbleRect(out Vector2 tailTipScreen)
        {
            tailTipScreen = new Vector2(Screen.width * 0.58f, Screen.height * 0.54f);
            UnityEngine.Camera cam = UnityEngine.Camera.main;
            if (cam != null)
            {
                Vector3 headWorld = transform.position + new Vector3(-0.22f, 1.86f, 0f);
                Vector3 sp = cam.WorldToScreenPoint(headWorld);
                if (sp.z > 0f)
                {
                    tailTipScreen = new Vector2(sp.x, Screen.height - sp.y);
                }
            }

            float bw = 456f;
            float bh = 94f;
            float bx = Mathf.Clamp(tailTipScreen.x - bw * 0.44f, 24f, Screen.width - bw - 24f);
            float by = Mathf.Clamp(tailTipScreen.y - bh - 24f, 56f, Screen.height - bh - 56f);
            return new Rect(bx, by, bw, bh);
        }

        private static int GetCharKeywordType(string line, int charIdx)
        {
            // Returns 2 for Crimson panic keyword, 1 for Yellow bribe keyword, 0 for normal white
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

        private void SpawnShatteredSpeechBubble(float dirX)
        {
            shatteredGlyphs.Clear();
            shatteredShards.Clear();

            Rect br = ComputeSpeechBubbleRect(out _);
            lastBubbleCenterScreen = br.center;
            bubbleSlashDirX = dirX >= 0f ? 1f : -1f;
            bubbleSlashStreakTimer = 0.56f;

            string activeLine = BeggingLines[Mathf.Clamp(currentLineIndex, 0, BeggingLines.Length - 1)];
            int cutLen = isCowering ? Mathf.Clamp(visibleCharCount, 6, activeLine.Length) : Mathf.Min(14, activeLine.Length);
            string displayed = activeLine.Substring(0, cutLen) + "—컥!!";

            // 1. Shatter the pitch-black & stark-white/crimson Katana ZERO speech box into 32 sharp shards!
            int cols = 8;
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
                    float vx = bubbleSlashDirX * Random.Range(150f, 460f) + fromCenter.x * 2.4f;
                    float vy = slashSide * Random.Range(95f, 270f) - Random.Range(90f, 230f);
                    float angVel = (Random.value < 0.5f ? -1f : 1f) * Random.Range(260f, 720f);

                    Color shardCol = isBorderShard
                        ? ((c + r) % 2 == 0 ? new Color(1.0f, 0.12f, 0.26f, 0.98f) : new Color(0.96f, 0.98f, 1.0f, 0.96f))
                        : new Color(0.03f, 0.03f, 0.05f, 0.95f);

                    shatteredShards.Add(new ShatteredBubbleShard
                    {
                        pos = shardCenter,
                        size = new Vector2(cellW * Random.Range(0.65f, 1.02f), cellH * Random.Range(0.55f, 0.98f)),
                        vel = new Vector2(vx, vy),
                        angle = Random.Range(-14f, 14f),
                        angularVel = angVel,
                        color = shardCol,
                        life = Random.Range(1.35f, 2.10f)
                    });
                }
            }

            // 2. Shatter every single visible character (glyph) into an independent rotating physics particle!
            int maxCharsPerRow = 18;
            float charSpacingX = 21.5f;
            float rowSpacingY = 26f;
            float startX = br.x + 24f;
            float startY = br.y + 40f;

            for (int i = 0; i < displayed.Length; i++)
            {
                char ch = displayed[i];
                if (ch == ' ') continue;

                int row = i / maxCharsPerRow;
                int col = i % maxCharsPerRow;
                Vector2 charPos = new Vector2(startX + col * charSpacingX, startY + row * rowSpacingY);
                Vector2 rel = charPos - br.center;

                float slashSide = (rel.y - rel.x * 0.25f * (-bubbleSlashDirX)) >= 0f ? 1f : -1f;
                float vx = bubbleSlashDirX * Random.Range(170f, 540f) + rel.x * 3.0f + Random.Range(-65f, 65f);
                float vy = slashSide * Random.Range(120f, 310f) - Random.Range(130f, 290f);
                float angVel = (Random.value < 0.5f ? -1f : 1f) * Random.Range(320f, 820f);

                bool isCutEnd = i >= displayed.Length - 5;
                int kwType = i < activeLine.Length ? GetCharKeywordType(activeLine, i) : 2;
                Color glyphColor = (isCutEnd || kwType == 2)
                    ? new Color(1.0f, 0.14f, 0.26f, 1f)
                    : (kwType == 1
                        ? new Color(1.0f, 0.88f, 0.22f, 1f)
                        : new Color(0.98f, 0.98f, 1.0f, 1f));

                shatteredGlyphs.Add(new ShatteredGlyph
                {
                    text = ch.ToString(),
                    pos = charPos,
                    vel = new Vector2(vx, vy),
                    angle = Random.Range(-22f, 22f),
                    angularVel = angVel,
                    scale = isCutEnd ? 1.32f : Random.Range(1.0f, 1.24f),
                    color = glyphColor,
                    life = Random.Range(1.55f, 2.25f)
                });
            }
        }

        public void TriggerImmediateShatterPreview(int lineIdx = 2, int charCount = 21, float slashDirX = 1f)
        {
            isOwnerDead = false;
            showEndingScreen = false;
            endingFadeAlpha = 0f;
            letterboxRatio = 1f;
            isCowering = true;
            currentLineIndex = Mathf.Clamp(lineIdx, 0, BeggingLines.Length - 1);
            visibleCharCount = Mathf.Clamp(charCount, 4, BeggingLines[currentLineIndex].Length);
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
            for (int i = 0; i < 8; i++)
            {
                UpdateShatteredBubbleAndGlyphs(0.018f);
            }
        }

        public void TakeDamage(HitInfo hitInfo)
        {
            if (isOwnerDead) return;

            float dirX = Mathf.Abs(hitInfo.HitDirection.x) > 0.05f ? Mathf.Sign(hitInfo.HitDirection.x) : 1f;

            // 1. Explode the speech bubble & every character into rotating physics shards!
            SpawnShatteredSpeechBubble(dirX);

            isOwnerDead = true;
            clearDurationSeconds = Mathf.Max(1f, Time.time - battleStartTime);

            // 2. Switch to Dead Corpse Sprite & disable hurtbox collider
            if (ownerTriggerCollider != null)
            {
                ownerTriggerCollider.enabled = false;
            }
            if (ownerRenderer != null && deadSprite != null)
            {
                ownerRenderer.sprite = deadSprite;
            }

            transform.position = new Vector3(ownerInitialWorldPos.x + 1.35f + dirX * 0.45f, ownerInitialWorldPos.y, ownerInitialWorldPos.z);

            // 3. Trigger Katana ZERO HitStop + Camera Shake + 1-Frame Crimson/Black Silhouette Flash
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

            // 4. Arterial Blood Burst & Corpse Blood Pool on the Luxury Carpet
            int gLayer = LayerMask.NameToLayer("Ground");
            LayerMask surfaceMask = gLayer != -1 ? (1 << gLayer) : LayerMask.GetMask("Ground", "Default");
            Vector2 hitCenter = (Vector2)transform.position + new Vector2(0f, 0.75f);
            CombatBloodVfx.SpawnBloodBurst(hitCenter, new Vector2(dirX, 0.18f), surfaceMask, count: 60, ownerCorpse: transform);
            CombatBloodVfx.SpawnCorpseBloodPool(transform, dirX, ownerInitialWorldPos.y);
            Hitbox.SpawnSparkEffect(hitCenter, new Color(1.0f, 0.15f, 0.24f, 1f), 1.55f, 0.25f);
        }

        private void DrawKatanaZeroLetterbox()
        {
            if (letterboxRatio <= 0.01f) return;
            Texture2D tex = GetSolidTex();
            float barH = Mathf.Round(46f * letterboxRatio);

            GUI.color = new Color(0.01f, 0.01f, 0.02f, 0.96f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, barH), tex);
            GUI.DrawTexture(new Rect(0f, Screen.height - barH, Screen.width, barH), tex);

            // Neon magenta/cyan 1px horizon accent line on letterbox inner edge
            GUI.color = new Color(0.92f, 0.12f, 0.32f, 0.75f * letterboxRatio);
            GUI.DrawTexture(new Rect(0f, barH, Screen.width, 1.5f), tex);
            GUI.color = new Color(0.18f, 0.85f, 1.0f, 0.65f * letterboxRatio);
            GUI.DrawTexture(new Rect(0f, Screen.height - barH - 1.5f, Screen.width, 1.5f), tex);
            GUI.color = Color.white;
        }

        private void DrawKatanaZeroSpeechBubble(Rect br, Vector2 tailTip)
        {
            Texture2D tex = GetSolidTex();
            float t = Time.unscaledTime;

            // Whole-box micro-jitter when in extreme panic (Lines 2 & 3)
            bool highPanic = currentLineIndex >= 2;
            float boxJx = highPanic ? Mathf.Sin(t * 58f) * 1.6f : 0f;
            float boxJy = highPanic ? Mathf.Cos(t * 51f) * 1.2f : 0f;
            br.x += boxJx;
            br.y += boxJy;

            // 1. Stark pitch-black offset drop shadow
            GUI.color = new Color(0f, 0f, 0f, 0.88f);
            GUI.DrawTexture(new Rect(br.x + 6f, br.y + 6f, br.width, br.height), tex);

            // 2. Katana ZERO Crisp 2px Stark-White / Electric-Crimson Outer Pixel Border
            Color borderCol = highPanic
                ? Color.Lerp(new Color(0.96f, 0.96f, 1.0f, 1f), new Color(1.0f, 0.14f, 0.28f, 1f), 0.55f + 0.45f * Mathf.Sin(t * 24f))
                : new Color(0.96f, 0.97f, 1.0f, 0.98f);
            GUI.color = borderCol;
            GUI.DrawTexture(new Rect(br.x + 4f, br.y, br.width - 8f, br.height), tex);
            GUI.DrawTexture(new Rect(br.x, br.y + 4f, br.width, br.height - 8f), tex);

            // 3. Pitch-Black Obsidian Interior Fill (#040407)
            GUI.color = new Color(0.02f, 0.02f, 0.04f, 0.98f);
            GUI.DrawTexture(new Rect(br.x + 6f, br.y + 2f, br.width - 12f, br.height - 4f), tex);
            GUI.DrawTexture(new Rect(br.x + 2f, br.y + 6f, br.width - 4f, br.height - 12f), tex);

            // 4. Top-Left Katana ZERO Neon Speaker Header Tag
            Rect tagRect = new Rect(br.x + 10f, br.y + 5f, 224f, 18f);
            GUI.color = new Color(0.88f, 0.10f, 0.26f, 0.95f);
            GUI.DrawTexture(tagRect, tex);
            GUIStyle tagStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 11,
                fontStyle = FontStyle.Bold
            };
            tagStyle.normal.textColor = new Color(1f, 0.98f, 0.95f, 1f);
            GUI.color = Color.white;
            GUI.Label(new Rect(tagRect.x + 6f, tagRect.y - 1f, tagRect.width - 8f, tagRect.height + 2f), " EMPLOYER // 군수 공장주", tagStyle);

            // 5. Stepped Pixel Speech Tail pointing down to Factory Owner's head
            float tailBaseX = Mathf.Clamp(tailTip.x, br.x + 36f, br.xMax - 36f);
            for (int step = 0; step < 5; step++)
            {
                float w = 20f - step * 4f;
                float tx = tailBaseX - w * 0.5f + step * 1.6f;
                float ty = br.yMax + step * 3.5f;
                GUI.color = borderCol;
                GUI.DrawTexture(new Rect(tx - 2f, ty, w + 4f, 4f), tex);
                GUI.color = new Color(0.02f, 0.02f, 0.04f, 0.98f);
                GUI.DrawTexture(new Rect(tx, ty, w, 4f), tex);
            }

            // 6. Per-Character Animated Dialogue Rendering with Keyword Color & Violent Panic Shake!
            GUI.color = Color.white;
            string fullLine = BeggingLines[Mathf.Clamp(currentLineIndex, 0, BeggingLines.Length - 1)];
            int count = Mathf.Clamp(visibleCharCount, 1, fullLine.Length);

            int maxCharsPerRow = 18;
            float charSpacingX = 21.5f;
            float rowSpacingY = 26f;
            float startX = br.x + 22f;
            float startY = br.y + 34f;

            GUIStyle charStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 16,
                fontStyle = FontStyle.Bold
            };

            for (int i = 0; i < count; i++)
            {
                char ch = fullLine[i];
                if (ch == ' ') continue;

                int row = i / maxCharsPerRow;
                int col = i % maxCharsPerRow;
                int kwType = GetCharKeywordType(fullLine, i);

                // Katana ZERO keyword shake: Crimson keywords shake violently; Yellow bribe keywords pulse & jitter
                float tremorAmp = kwType == 2 ? 2.6f : (kwType == 1 ? 1.9f : (highPanic ? 1.4f : 0.85f));
                float freq = kwType > 0 ? 58f : 40f;
                float dx = Mathf.Sin(t * freq + i * 1.71f) * tremorAmp;
                float dy = Mathf.Cos(t * (freq * 0.91f) + i * 2.13f) * tremorAmp;

                Color c;
                if (kwType == 2)
                {
                    c = new Color(1.0f, 0.14f, 0.25f, 1f); // Katana ZERO Blood-Red
                }
                else if (kwType == 1)
                {
                    c = new Color(1.0f, 0.88f, 0.22f, 1f); // Katana ZERO Electric Yellow
                }
                else
                {
                    c = new Color(0.97f, 0.98f, 1.0f, 1f); // Stark White
                }

                float cx = startX + col * charSpacingX + dx;
                float cy = startY + row * rowSpacingY + dy;

                charStyle.fontSize = kwType == 2 ? 17 : 16;
                charStyle.normal.textColor = new Color(0f, 0f, 0f, 1f);
                GUI.Label(new Rect(cx - 11f, cy - 11f, 26f, 26f), ch.ToString(), charStyle);

                charStyle.normal.textColor = c;
                GUI.Label(new Rect(cx - 12f, cy - 12f, 26f, 26f), ch.ToString(), charStyle);
            }

            GUI.color = Color.white;
        }

        private void DrawShatteredSpeechBubbleAndGlyphs()
        {
            Texture2D tex = GetSolidTex();
            Matrix4x4 baseMatrix = GUI.matrix;

            // 1. Render tumbling speech bubble background & border shards
            for (int i = 0; i < shatteredShards.Count; i++)
            {
                ShatteredBubbleShard s = shatteredShards[i];
                float alpha = Mathf.Clamp01(s.life / 0.55f) * s.color.a;
                GUI.matrix = baseMatrix;
                GUIUtility.RotateAroundPivot(s.angle, s.pos);
                GUI.color = new Color(s.color.r, s.color.g, s.color.b, alpha);
                GUI.DrawTexture(new Rect(s.pos.x - s.size.x * 0.5f, s.pos.y - s.size.y * 0.5f, s.size.x, s.size.y), tex);
            }

            // 2. Render diagonal crimson/white katana slash streak slicing through the speech bubble!
            if (bubbleSlashStreakTimer > 0f)
            {
                float ratio = Mathf.Clamp01(bubbleSlashStreakTimer / 0.56f);
                GUI.matrix = baseMatrix;
                GUIUtility.RotateAroundPivot(-15f * bubbleSlashDirX, lastBubbleCenterScreen);
                float streakW = 620f;
                float streakH = Mathf.Max(2f, 14f * ratio);
                GUI.color = new Color(1.0f, 0.10f, 0.24f, ratio);
                GUI.DrawTexture(new Rect(lastBubbleCenterScreen.x - streakW * 0.5f, lastBubbleCenterScreen.y - streakH * 0.5f, streakW, streakH), tex);
                GUI.color = new Color(1.0f, 0.96f, 0.98f, ratio);
                GUI.DrawTexture(new Rect(lastBubbleCenterScreen.x - streakW * 0.46f, lastBubbleCenterScreen.y - streakH * 0.22f, streakW * 0.92f, streakH * 0.44f), tex);
            }

            // 3. Render every individual shattered character (Glyph) spinning and flying apart!
            GUIStyle glyphStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 18,
                fontStyle = FontStyle.Bold
            };

            for (int i = 0; i < shatteredGlyphs.Count; i++)
            {
                ShatteredGlyph g = shatteredGlyphs[i];
                float alpha = Mathf.Clamp01(g.life / 0.50f);
                GUI.matrix = baseMatrix;
                GUIUtility.RotateAroundPivot(g.angle, g.pos);

                glyphStyle.fontSize = Mathf.RoundToInt(17f * g.scale);

                glyphStyle.normal.textColor = new Color(0.01f, 0.01f, 0.02f, alpha);
                GUI.color = Color.white;
                GUI.Label(new Rect(g.pos.x - 16f, g.pos.y - 16f, 36f, 36f), g.text, glyphStyle);

                glyphStyle.normal.textColor = new Color(g.color.r, g.color.g, g.color.b, alpha);
                GUI.Label(new Rect(g.pos.x - 18f, g.pos.y - 18f, 36f, 36f), g.text, glyphStyle);
            }

            GUI.matrix = baseMatrix;
            GUI.color = Color.white;
        }

        private void DrawKatanaZeroVhsEndingScreen()
        {
            Texture2D tex = GetSolidTex();
            float panelAlpha = Mathf.Clamp01((endingFadeAlpha - 0.45f) / 0.45f);
            float t = Time.unscaledTime;

            // VHS horizontal scanlines across full screen
            GUI.color = new Color(0.08f, 0.12f, 0.18f, 0.16f * panelAlpha);
            for (float y = 0f; y < Screen.height; y += 6f)
            {
                GUI.DrawTexture(new Rect(0f, y, Screen.width, 2f), tex);
            }

            float pw = 720f;
            float ph = 336f;
            Rect card = new Rect((Screen.width - pw) * 0.5f, (Screen.height - ph) * 0.5f, pw, ph);

            // Pitch-black VHS Dossier Card with dual Neon Magenta & Cyan borders
            GUI.color = new Color(0.02f, 0.02f, 0.04f, 0.98f * panelAlpha);
            GUI.DrawTexture(card, tex);

            GUI.color = new Color(1.0f, 0.12f, 0.34f, panelAlpha);
            GUI.DrawTexture(new Rect(card.x, card.y, card.width, 4f), tex);
            GUI.color = new Color(0.18f, 0.88f, 1.0f, panelAlpha);
            GUI.DrawTexture(new Rect(card.x, card.yMax - 4f, card.width, 4f), tex);

            // Top-left VHS REC indicator
            bool blinkOn = Mathf.Sin(t * 6.5f) >= -0.2f;
            GUIStyle vhsHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 13,
                fontStyle = FontStyle.Bold
            };
            vhsHeaderStyle.normal.textColor = new Color(0.25f, 0.90f, 1.0f, panelAlpha);
            GUI.color = Color.white;
            GUI.Label(new Rect(card.x + 22f, card.y + 14f, 480f, 22f), $"{(blinkOn ? "● REC" : "  REC")}  //  CHRONOS TAPE 05 — TARGET: THE EMPLOYER", vhsHeaderStyle);

            GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 30,
                fontStyle = FontStyle.Bold
            };
            titleStyle.normal.textColor = new Color(1.0f, 0.16f, 0.34f, panelAlpha);

            GUIStyle subStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 17,
                fontStyle = FontStyle.Bold
            };
            subStyle.normal.textColor = new Color(0.95f, 0.97f, 1.0f, panelAlpha);

            GUIStyle infoStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 15,
                fontStyle = FontStyle.Bold
            };
            infoStyle.normal.textColor = new Color(0.25f, 0.92f, 1.0f, panelAlpha);

            GUIStyle quoteStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 15,
                fontStyle = FontStyle.Italic
            };
            quoteStyle.normal.textColor = new Color(0.75f, 0.78f, 0.86f, panelAlpha);

            GUIStyle promptStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 16,
                fontStyle = FontStyle.Bold
            };
            promptStyle.normal.textColor = new Color(1.0f, 0.88f, 0.26f, panelAlpha);

            GUI.Label(new Rect(card.x, card.y + 52f, card.width, 44f), "OPERATION: CROW — MISSION COMPLETE", titleStyle);
            GUI.Label(new Rect(card.x, card.y + 102f, card.width, 30f), "표적 처단 완료 : 군수 공장주 및 시제품 보안 로봇 괴멸", subStyle);

            int mins = Mathf.FloorToInt(clearDurationSeconds / 60f);
            float secs = clearDurationSeconds % 60f;
            string recordText = $"[ ❚❚ TAPE TIME : {mins:00}:{secs:00.0} ]     |     [ ◄◄ REWINDS (재도전) : {s_BossRetryCount}회 ]";
            GUI.Label(new Rect(card.x, card.y + 154f, card.width, 28f), recordText, infoStyle);
            GUI.Label(new Rect(card.x, card.y + 194f, card.width, 28f), "\"예정된 미래였다. 모든 의뢰가 종결되었다.\"", quoteStyle);

            GUI.Label(
                new Rect(card.x, card.y + 258f, card.width, 40f),
                "[R] ◄◄ REWIND TAPE (보스전 재도전)     |     [1] ⏮ STAGE 01 (처음부터 다시 시작)",
                promptStyle);
        }

        private void OnGUI()
        {
            // 0. Katana ZERO Cinematic Letterbox Bars when in Penthouse Office
            DrawKatanaZeroLetterbox();

            var enc = BossRoomEncounterController.Instance;
            bool bossDefeated = enc != null && enc.EncounterCompleted;

            // 1. East Blast Door Console [E] Prompt (During Blackout before door opens)
            if (bossDefeated && !isDoorFullyOpen && !isOwnerDead)
            {
                bool near = IsPlayerNearConsole();
                string prompt = isConsoleActivated
                    ? "⚙ 사령실 방폭문 개방 중..."
                    : (near
                        ? "▶ [E] 키를 눌러 동쪽 사령실 방폭문 개방 ◀"
                        : "우측 사령실 방폭문 제어 콘솔(녹색 비상등)로 이동해 [E] 키로 문을 여세요");

                float pw = 540f;
                float ph = 38f;
                Rect pr = new Rect((Screen.width - pw) * 0.5f, 118f, pw, ph);
                GUI.color = new Color(0.02f, 0.03f, 0.05f, 0.94f);
                GUI.DrawTexture(pr, GetSolidTex());
                GUIStyle pst = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 15,
                    fontStyle = FontStyle.Bold
                };
                pst.normal.textColor = near
                    ? new Color(0.25f, 1.0f, 0.65f, 1f)
                    : new Color(0.85f, 0.96f, 0.88f, 0.92f);
                GUI.color = Color.white;
                GUI.Label(pr, prompt, pst);
            }

            // 2A. Active Katana ZERO Begging Speech Bubble
            if (isCowering && !isOwnerDead)
            {
                Rect br = ComputeSpeechBubbleRect(out Vector2 tailTip);
                DrawKatanaZeroSpeechBubble(br, tailTip);
            }

            // 2B. Shattered Speech Bubble Shards & Flying/Spinning Characters on Slash!
            if (isOwnerDead && (shatteredGlyphs.Count > 0 || shatteredShards.Count > 0 || bubbleSlashStreakTimer > 0f))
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

            // 4. Ending Fade-to-Black & Katana ZERO VHS Tape Recording Complete Screen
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
