using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;

namespace CROW.Environment
{
    /// <summary>
    /// 부식된 함석 바리케이드 & 판자벽 (Breakable):
    /// 돌진베기 또는 근접 베기로 타격 시 녹슨 파편과 모래먼지가 흩어지며 잔해 스프라이트로 전환됩니다.
    /// 파괴 전에는 적 투사체(Projectile)를 막아 엄폐물 역할을 합니다.
    /// </summary>
    public class SlumBreakableBarricade : MonoBehaviour, IDamageable
    {
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Sprite intactSprite;
        [SerializeField] private Sprite debrisSprite;
        [SerializeField] private Collider2D hurtTrigger;
        [SerializeField] private int bulletHitsToBreak = 3;

        private bool isBroken;
        private int bulletHitsTaken;
        private static Texture2D s_PixelTex;
        private static Sprite s_PixelSprite;

        public OwnerType Owner => OwnerType.Enemy;
        public bool IsDead => isBroken;

        public void Configure(SpriteRenderer sr, Sprite intact, Sprite debris, Collider2D trigger)
        {
            spriteRenderer = sr;
            intactSprite = intact;
            debrisSprite = debris;
            hurtTrigger = trigger;
        }

        private void Awake()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            if (hurtTrigger == null) hurtTrigger = GetComponent<Collider2D>();
        }

        public void TakeDamage(HitInfo hitInfo)
        {
            if (isBroken) return;
            BreakBarricade(hitInfo.HitDirection.sqrMagnitude > 0.01f ? hitInfo.HitDirection.normalized : Vector2.right);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (isBroken || other == null) return;
            Projectile proj = other.GetComponent<Projectile>();
            if (proj == null) proj = other.GetComponentInParent<Projectile>();
            if (proj != null && proj.gameObject.activeInHierarchy)
            {
                bulletHitsTaken++;
                Hitbox.SpawnSparkEffect(other.ClosestPoint(transform.position), new Color(0.85f, 0.72f, 0.52f, 1f), 0.42f, 0.12f);
                proj.gameObject.SetActive(false);
                if (bulletHitsTaken >= bulletHitsToBreak)
                {
                    BreakBarricade(Vector2.right);
                }
            }
        }

        public void BreakBarricade(Vector2 hitDir)
        {
            if (isBroken) return;
            isBroken = true;

            if (spriteRenderer != null && debrisSprite != null)
            {
                spriteRenderer.sprite = debrisSprite;
            }
            if (hurtTrigger != null)
            {
                hurtTrigger.enabled = false;
            }

            if (Application.isPlaying)
            {
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.Shake(0.14f, 0.10f);
                }
                SpawnDebrisBurst(transform.position + new Vector3(0f, 0.9f, 0f), hitDir);
            }
        }

        private static void EnsurePixelSprite()
        {
            if (s_PixelSprite != null) return;
            s_PixelTex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            Color32 w = new Color32(255, 255, 255, 255);
            s_PixelTex.SetPixels32(new[] { w, w, w, w });
            s_PixelTex.Apply();
            s_PixelSprite = Sprite.Create(s_PixelTex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 16f);
        }

        private static void SpawnDebrisBurst(Vector3 center, Vector2 hitDir)
        {
            EnsurePixelSprite();
            GameObject burstObj = new GameObject("BarricadeDebrisBurst");
            burstObj.transform.position = center;
            ParticleSystem ps = burstObj.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 6.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
            main.gravityModifier = 1.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 32;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.48f, 0.31f, 0.20f, 1f),
                new Color(0.78f, 0.66f, 0.48f, 0.9f));

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.6f, 1.2f, 0.1f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(hitDir.x * 1.5f - 1.0f, hitDir.x * 3.5f + 1.0f);
            vel.y = new ParticleSystem.MinMaxCurve(0.8f, 2.8f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var psr = burstObj.GetComponent<ParticleSystemRenderer>();
            psr.sortingOrder = 15;
            Shader sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh != null)
            {
                Material mat = new Material(sh);
                mat.mainTexture = s_PixelTex;
                psr.material = mat;
            }
            Object.Destroy(burstObj, 1.2f);
        }
    }

    /// <summary>
    /// 도르래 화물 승강기 (간이 철제 발판):
    /// 플레이어(CROW)가 발판 위에 올라서면 기계 신체의 무게감으로 살짝 아래로 출렁이며 내려앉았다가
    /// 이탈 시 원래 높이로 복원됩니다.
    /// </summary>
    public class SlumPulleyPlatform : MonoBehaviour
    {
        [SerializeField] private float deckLocalOffsetY = -0.35f;
        [SerializeField] private float deckHalfWidth = 2.0f;
        [SerializeField] private float restSinkDepth = 0.16f;
        [SerializeField] private float landingImpulseVelocity = -1.35f;
        [SerializeField] private float springStiffness = 38f;
        [SerializeField] private float springDamping = 7.2f;

        private Vector3 initialPos;
        private Transform playerTransform;
        private float currentOffsetY;
        private float velocityY;
        private bool wasPlayerOnDeck;

        public void Configure(float deckOffsetY, float halfWidth)
        {
            deckLocalOffsetY = deckOffsetY;
            deckHalfWidth = halfWidth;
        }

        private void Start()
        {
            initialPos = transform.position;
            GameObject pl = GameObject.Find("Player_CROW");
            if (pl != null) playerTransform = pl.transform;
        }

        private void LateUpdate()
        {
            if (playerTransform == null)
            {
                GameObject pl = GameObject.Find("Player_CROW");
                if (pl != null) playerTransform = pl.transform;
            }

            bool playerOnDeck = false;
            if (playerTransform != null)
            {
                Vector3 p = playerTransform.position;
                float deckWorldY = initialPos.y + currentOffsetY + deckLocalOffsetY;
                float dx = Mathf.Abs(p.x - initialPos.x);
                float dy = p.y - deckWorldY;
                if (dx <= deckHalfWidth && dy >= -0.18f && dy <= 0.32f)
                {
                    playerOnDeck = true;
                }
            }

            if (playerOnDeck && !wasPlayerOnDeck)
            {
                velocityY += landingImpulseVelocity;
            }
            wasPlayerOnDeck = playerOnDeck;

            float targetOffset = playerOnDeck ? -restSinkDepth : 0f;
            float dt = Mathf.Min(Time.deltaTime, 0.04f);
            float accel = (targetOffset - currentOffsetY) * springStiffness - velocityY * springDamping;
            velocityY += accel * dt;
            currentOffsetY = Mathf.Clamp(currentOffsetY + velocityY * dt, -0.34f, 0.12f);

            transform.position = new Vector3(initialPos.x, initialPos.y + currentOffsetY, initialPos.z);
        }
    }

    /// <summary>
    /// 파열된 대형 송수관 (고압 증기 분출):
    /// 주기적으로 하얀 폐열 증기 도트 루프 애니메이션(Steam_0..3)을 분출합니다.
    /// </summary>
    public class SlumSteamVent : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Sprite[] steamFrames;
        [SerializeField] private float animFps = 9f;
        [SerializeField] private float activeDuration = 2.6f;
        [SerializeField] private float cooldownDuration = 1.4f;
        [SerializeField] private float phaseOffset = 0f;

        private float cycleTimer;
        private float frameTimer;
        private int frameIndex;
        private Vector3 baseScale = Vector3.one;

        public void Configure(SpriteRenderer sr, Sprite[] frames, float offset = 0f)
        {
            spriteRenderer = sr;
            steamFrames = frames;
            phaseOffset = offset;
        }

        private void Awake()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            baseScale = transform.localScale;
            cycleTimer = phaseOffset;
        }

        private void Update()
        {
            if (spriteRenderer == null || steamFrames == null || steamFrames.Length == 0) return;

            float totalCycle = Mathf.Max(0.5f, activeDuration + cooldownDuration);
            cycleTimer = (cycleTimer + Time.deltaTime) % totalCycle;

            if (cycleTimer <= activeDuration)
            {
                spriteRenderer.enabled = true;
                frameTimer += Time.deltaTime * animFps;
                frameIndex = Mathf.FloorToInt(frameTimer) % steamFrames.Length;
                spriteRenderer.sprite = steamFrames[frameIndex];

                float t = cycleTimer / activeDuration;
                float env = t < 0.15f ? (t / 0.15f) : (t > 0.78f ? (1f - (t - 0.78f) / 0.22f) : 1f);
                env = Mathf.Clamp01(env);
                Color c = spriteRenderer.color;
                c.a = 0.88f * env;
                spriteRenderer.color = c;
                transform.localScale = new Vector3(baseScale.x * (0.92f + 0.12f * env), baseScale.y * (0.75f + 0.28f * env), baseScale.z);
            }
            else
            {
                spriteRenderer.enabled = false;
            }
        }
    }

    /// <summary>
    /// 폐차 부품 수제 풍력 터빈 로터:
    /// 통일된 모래바람 방향에 맞춰 도트 스텝 회전 애니메이션을 수행합니다.
    /// </summary>
    public class SlumWindRotor : MonoBehaviour
    {
        [SerializeField] private float degreesPerSecond = -150f;
        [SerializeField] private float pixelStepDegrees = 6f;

        private float exactAngle;

        private void Update()
        {
            float gust = 1f + 0.22f * Mathf.Sin(Time.time * 1.7f + transform.position.x * 0.3f);
            exactAngle = (exactAngle + degreesPerSecond * gust * Time.deltaTime) % 360f;
            float snapped = Mathf.Round(exactAngle / pixelStepDegrees) * pixelStepDegrees;
            transform.localRotation = Quaternion.Euler(0f, 0f, snapped);
        }
    }

    /// <summary>
    /// 지면 낮게 흐르는 모래 입자:
    /// 발목~무릎 높이로 바닥을 스쳐 지나가는 1x1px 모래바람 파티클을 생성합니다.
    /// </summary>
    public class SlumDesertWindVfx : MonoBehaviour
    {
        private static Texture2D s_SandDotTex;

        private void Start()
        {
            BuildParticleSystem();
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                transform.position = new Vector3(cam.transform.position.x, Mathf.Max(0f, cam.transform.position.y - 2.2f), 0f);
            }
        }

        private void BuildParticleSystem()
        {
            if (s_SandDotTex == null)
            {
                s_SandDotTex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
                s_SandDotTex.SetPixel(0, 0, Color.white);
                s_SandDotTex.Apply();
            }

            ParticleSystem ps = GetComponent<ParticleSystem>();
            if (ps == null) ps = gameObject.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.065f);
            main.maxParticles = 140;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.86f, 0.76f, 0.58f, 0.38f),
                new Color(0.94f, 0.86f, 0.70f, 0.62f));

            var emission = ps.emission;
            emission.rateOverTime = 48f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(26f, 2.4f, 0.1f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(5.5f, 9.2f);
            vel.y = new ParticleSystem.MinMaxCurve(0.15f, 0.65f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var psr = GetComponent<ParticleSystemRenderer>();
            psr.sortingOrder = 14;
            Shader sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh != null)
            {
                Material mat = new Material(sh);
                mat.mainTexture = s_SandDotTex;
                psr.material = mat;
            }
            ps.Play();
        }
    }

    /// <summary>
    /// 각 구역(Sector)의 1/3 매복 웨이브 적을 식별하는 마커 컴포넌트.
    /// 구역 진입 시 비활성 대기하다가 선배치(2/3) 적의 절반 이상 처치 또는 구역 중앙 돌파 시 출현합니다.
    /// </summary>
    public class SlumAmbushMember : MonoBehaviour
    {
        public int sectorIndex;
    }

    /// <summary>
    /// 02_Slum_Late 마지막 공장 입구 제어 패널 & 개폐식 대형 장갑 정문 컨트롤러.
    /// 모든 구역 적 처치 후 패널 근처에서 E키를 누르면 정문이 위로 열리며 출구가 활성화됩니다.
    /// </summary>
    public class SlumFactoryGateController : MonoBehaviour
    {
        public static SlumFactoryGateController Instance { get; private set; }

        [SerializeField] private SpriteRenderer panelRenderer;
        [SerializeField] private Sprite lockedPanelSprite;
        [SerializeField] private Sprite unlockedPanelSprite;
        [SerializeField] private Transform gateDoorTransform;
        [SerializeField] private Collider2D gateBlockingCollider;
        [SerializeField] private float interactRadius = 2.8f;
        [SerializeField] private float doorSlideDistance = 4.85f;
        [SerializeField] private float doorOpenDuration = 1.05f;

        private Vector3 doorClosedLocalPos;
        private bool closedPosCached;
        private float openProgress;
        private Transform playerTransform;

        public bool IsPanelActivated { get; private set; }
        public bool IsGateFullyOpen { get; private set; }

        public void Configure(
            SpriteRenderer panelSr,
            Sprite lockedSpr,
            Sprite unlockedSpr,
            Transform doorTr,
            Collider2D blockCol)
        {
            panelRenderer = panelSr;
            lockedPanelSprite = lockedSpr;
            unlockedPanelSprite = unlockedSpr;
            gateDoorTransform = doorTr;
            gateBlockingCollider = blockCol;
            if (gateDoorTransform != null)
            {
                doorClosedLocalPos = gateDoorTransform.localPosition;
                closedPosCached = true;
            }
        }

        private void Awake()
        {
            Instance = this;
            if (gateDoorTransform != null && !closedPosCached)
            {
                doorClosedLocalPos = gateDoorTransform.localPosition;
                closedPosCached = true;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void ResetGateState()
        {
            IsPanelActivated = false;
            IsGateFullyOpen = false;
            openProgress = 0f;
            if (panelRenderer != null && lockedPanelSprite != null)
            {
                panelRenderer.sprite = lockedPanelSprite;
            }
            if (gateDoorTransform != null && closedPosCached)
            {
                gateDoorTransform.localPosition = doorClosedLocalPos;
            }
            if (gateBlockingCollider != null)
            {
                gateBlockingCollider.enabled = true;
            }
        }

        public bool IsPlayerInRange()
        {
            if (playerTransform == null)
            {
                GameObject pl = GameObject.Find("Player_CROW");
                if (pl != null) playerTransform = pl.transform;
            }
            if (playerTransform == null) return false;
            return Vector2.Distance(playerTransform.position, transform.position) <= interactRadius;
        }

        public bool InteractOpenGate()
        {
            if (IsPanelActivated) return true;
            if (StageSectorManager.Instance != null && !StageSectorManager.Instance.IsStageAllCleared)
            {
                return false;
            }

            IsPanelActivated = true;
            if (panelRenderer != null && unlockedPanelSprite != null)
            {
                panelRenderer.sprite = unlockedPanelSprite;
            }
            if (Application.isPlaying)
            {
                Hitbox.SpawnSparkEffect((Vector2)transform.position + new Vector2(0f, 1.1f), new Color(0.3f, 1f, 0.78f, 1f), 0.55f, 0.16f);
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.Shake(0.18f, 0.35f);
                }
            }
            return true;
        }

        private void Update()
        {
            bool stageCleared = StageSectorManager.Instance == null || StageSectorManager.Instance.IsStageAllCleared;
            if (stageCleared && !IsPanelActivated && IsPlayerInRange())
            {
                bool ePressed = (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.eKey.wasPressedThisFrame)
                    || Input.GetKeyDown(KeyCode.E);
                if (ePressed)
                {
                    InteractOpenGate();
                }
            }

            if (IsPanelActivated && !IsGateFullyOpen)
            {
                openProgress = Mathf.MoveTowards(openProgress, 1f, Time.deltaTime / Mathf.Max(0.1f, doorOpenDuration));
                float smooth = openProgress * openProgress * (3f - 2f * openProgress);
                if (gateDoorTransform != null && closedPosCached)
                {
                    gateDoorTransform.localPosition = doorClosedLocalPos + Vector3.up * (doorSlideDistance * smooth);
                }
                if (openProgress >= 0.65f && gateBlockingCollider != null && gateBlockingCollider.enabled)
                {
                    gateBlockingCollider.enabled = false;
                }
                if (openProgress >= 1f)
                {
                    IsGateFullyOpen = true;
                    if (gateBlockingCollider != null) gateBlockingCollider.enabled = false;
                }
            }
        }

        private void OnGUI()
        {
            if (StageSectorManager.Instance == null || !StageSectorManager.Instance.IsStageAllCleared) return;
            if (IsGateFullyOpen) return;

            string msg = IsPanelActivated
                ? "⚙ 공장 장갑 정문 개방 중..."
                : (IsPlayerInRange()
                    ? "▶ [E] 키를 눌러 공장 정문 제어 패널 작동 ◀"
                    : "공장 입구 제어 패널로 이동해 [E] 키로 정문을 여세요");

            float w = 440f;
            float h = 36f;
            Rect r = new Rect((Screen.width - w) * 0.5f, 114f, w, h);
            GUI.color = new Color(0.05f, 0.09f, 0.12f, 0.88f);
            GUI.Box(r, "");
            GUIStyle st = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 15,
                fontStyle = FontStyle.Bold
            };
            st.normal.textColor = IsPlayerInRange()
                ? new Color(0.35f, 1f, 0.72f, 1f)
                : new Color(0.95f, 0.86f, 0.52f, 1f);
            GUI.color = Color.white;
            GUI.Label(r, msg, st);
        }
    }
}
