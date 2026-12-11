using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CROW.CameraSystem;
using CROW.Combat;
using CROW.Enemy;
using CROW.Environment;
using CROW.Player;

namespace CROW.Boss
{
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public class BossSecurityRobot : MonoBehaviour, IDamageable
    {
        public enum Stance
        {
            MeleeBaton,
            RangedSMG
        }

        public static event System.Action OnBossDiedGlobal;
        public static event System.Action OnBossShieldBrokenGlobal;
        public static event System.Action<Vector2> OnBossGroundSlamGlobal;

        [Header("Health & Hit-Count Settings")]
        public int maxHP = 8;
        public int currentHP = 8;
        [SerializeField] private float hitInvulnerabilityDuration = 1.35f; // 피격 무적 시간 (1.35초, 연속 다단히트 방지)
        private bool isInvulnerable = false; // 피격 무적 (빨간색 점멸)
        public bool isShieldBroken = false;  // 체력 4 이하 시 true

        [Header("Stance Settings")]
        public Stance currentStance = Stance.MeleeBaton;
        [SerializeField] private float stanceSwitchInterval = 2.6f;
        [SerializeField] private int maxPatternsPerStance = 2; // 한 태세당 패턴 1~2회 수행 시 주기적 순환
        private int patternsExecutedInCurrentStance = 0;

        [Header("Arena & Movement Settings")]
        [SerializeField] private float moveSpeed = 9.2f;
        [SerializeField] private float phase2SpeedMultiplier = 1.42f;
        [SerializeField] private float aggroRange = 55.0f;
        [SerializeField] private float shieldArcHalfAngleDeg = 45f; // 정면 90도(±45도) 커버
        [SerializeField] private float arenaMinX = 103.0f;
        [SerializeField] private float arenaMaxX = 156.0f;
        [SerializeField] private float arenaCenterX = 129.5f;

        [Header("Vertical Pursuit Settings")]
        [SerializeField] private float verticalLeapMinHeight = 1.4f;
        [SerializeField] private float verticalPursuitCooldown = 0.65f;
        private const float MeleeVerticalMinOffset = -1.15f;
        private const float MeleeVerticalMaxOffset = 2.35f;
        private float verticalPursuitTimer = 0f;
        private float verticalDisparityTimer = 0f;
        private readonly HashSet<Collider2D> temporaryIgnoredPlatforms = new HashSet<Collider2D>();

        [Header("Encounter Activation State")]
        [SerializeField] private bool isBossActive = false;
        public bool IsBossActive => isBossActive;

        [Header("Prototype Drop Intro")]
        [SerializeField] private bool enableSuspendedIntro = true;
        private const float SuspendedDropHeight = 5.05f;
        private const float CeilingCableAnchorY = 62.55f;

        private bool isSuspendedDormant = false;
        private bool isIntroSequence = false;
        private float dormantSparkTimer = 0.8f;
        private LineRenderer[] suspensionCables;
        private Material suspensionCableMat;
        private static readonly float[] CableShoulderOffsetX = { -0.86f, 0.86f };
        public bool IsIntroPlaying => isIntroSequence;

        [Header("Child & Visual References")]
        public FrontShield frontShield;
        public Collider2D frontShieldCollider;
        public GameObject frontShieldVisual;
        public GameObject batonVisual;
        public GameObject smgVisual;
        public Transform firePoint;
        public LineRenderer laserSight;
        public SpriteRenderer bodyRenderer;
        public GameObject meleeHitboxObject;
        public SpriteRenderer visorEyeRenderer;
        public Animator bossAnimator;
        public Sprite[] thrownBatonFrames;
        public float visualBaseScale = 3.10f;

        [Header("Phase Visual Settings")]
        private static readonly Color ColorBodyPhase1 = Color.white;
        private static readonly Color ColorBodyPhase2 = new Color(0.95f, 0.97f, 1.0f, 1f);
        private static readonly Color ColorBodyPhase3 = new Color(1.0f, 0.78f, 0.72f, 1f);

        private static readonly Color ColorVisorPhase1 = new Color(0.0f, 0.90f, 1.0f, 1f);  // Cyan/Blue Eye
        private static readonly Color ColorVisorPhase2 = new Color(1.0f, 0.58f, 0.0f, 1f);  // Warning Amber
        private static readonly Color ColorVisorPhase3 = new Color(1.0f, 0.08f, 0.14f, 1f); // Alert Crimson
        private static readonly Color ColorVisorOffline = new Color(0.12f, 0.12f, 0.12f, 1f); // Offline Black

        private float phase2SparkTimer = 0f;
        private float phase2GlitchTimer = 0f;
        private float phase3ExhaustTimer = 0f;
        private int currentVisualPhase = 1;
        private string currentAnimName = "";
        private float currentMoveVx = 0f;

        [Header("Prefab & Scene References")]
        public Projectile bulletPrefab;
        public BossShockwave shockwavePrefab;
        public GameObject doorBossExit;
        [SerializeField] private float bossProjectileScale = 2.0f;

        // Runtime States
        private Rigidbody2D rb;
        private Collider2D bodyCollider;
        private Hurtbox hurtbox;
        private Hitbox meleeHitbox;
        private Transform playerTransform;
        private PlayerMovement playerMovement;
        private PlayerHealth playerHealth;
        private PlayerDodge playerDodge;
        private KnockbackReceiver playerKnockback;

        private Vector3 spawnPosition;
        private float facingDirection = -1f;
        private float stanceTimer;
        private float closeRangeTimer;
        private float attackCooldownTimer;
        private int meleePatternToggle;
        private static readonly RaycastHit2D[] s_BossHitBuffer = new RaycastHit2D[16];
        private static readonly Collider2D[] s_BossColliderBuffer = new Collider2D[16];

        private static ContactFilter2D CreateLayerFilter(int mask)
        {
            var filter = new ContactFilter2D();
            filter.SetLayerMask(mask);
            filter.useTriggers = true;
            return filter;
        }

        private bool isActing;
        private bool isGroggy;
        private bool isBerserk;
        private bool isDown;
        private bool isDead;

        private Coroutine activeActionRoutine;
        private Coroutine invulnerabilityRoutine;
        private readonly List<SpriteRenderer> allSpriteRenderers = new List<SpriteRenderer>(8);
        private readonly List<Color> initialSpriteColors = new List<Color>(8);
        private readonly List<GameObject> spawnedRuntimeEffects = new List<GameObject>(16);

        private int groundLayerMask;

        // Properties
        public OwnerType Owner => OwnerType.Enemy;
        public bool IsDead => isDead;
        public bool IsInvulnerable => isInvulnerable;
        public bool IsGroggy => isGroggy;
        public bool IsBerserk => isBerserk;
        public bool IsDown => isDown;
        public bool IsActing => isActing;
        public float FacingDirection => facingDirection;
        public bool WillDieFromDashSlash() => !isDead && isDown;

        /// <summary>
        /// 정면 방패 가드가 현재 활성화되어 있는지 여부 (HP 6~5 근접 태세일 때만 true)
        /// </summary>
        public bool IsFrontShieldActive => !isDead && !isShieldBroken && !isGroggy && !isDown && !isBerserk && currentStance == Stance.MeleeBaton;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<Collider2D>();
            spawnPosition = transform.position;

            // 스폰 위치를 기준으로 보스방 범위 자동 보정 (확장 보스방 X: 101.5 ~ 157.5, 그 외 테스트 좌표에도 호환)
            if (spawnPosition.x < 95f)
            {
                arenaCenterX = spawnPosition.x;
                arenaMinX = spawnPosition.x - 11.5f;
                arenaMaxX = spawnPosition.x + 11.5f;
            }
            else
            {
                if (arenaMaxX < 156.0f) arenaMaxX = 156.0f;
                if (arenaCenterX < 129.5f) arenaCenterX = 129.5f;
                if (aggroRange < 55.0f) aggroRange = 55.0f;
            }

            if (rb != null)
            {
                rb.mass = 3.0f;
                rb.gravityScale = 3.5f;
                rb.constraints = RigidbodyConstraints2D.FreezeRotation;
                rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
                rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            }

            int gLayer = LayerMask.NameToLayer("Ground");
            groundLayerMask = gLayer != -1 ? (1 << gLayer) : LayerMask.GetMask("Ground", "Default");

            BindChildReferences();
            CacheRenderers();
            EnsurePlayerCollisionIgnored();

            // 인스펙터 직렬화 구버전 수치가 남아 있더라도 상향된 체력/속도/무적 시간 보장
            if (maxHP < 8) maxHP = 8;
            if (moveSpeed < 9.2f) moveSpeed = 9.2f;
            if (phase2SpeedMultiplier < 1.42f) phase2SpeedMultiplier = 1.42f;
            if (stanceSwitchInterval > 2.6f) stanceSwitchInterval = 2.6f;
            if (verticalPursuitCooldown > 0.65f) verticalPursuitCooldown = 0.65f;
            if (hitInvulnerabilityDuration < 1.35f) hitInvulnerabilityDuration = 1.35f;

            currentHP = maxHP;
            isShieldBroken = false;
            isInvulnerable = false;
            isBossActive = false; // 보스방 진입 전까지 완전 휴면(정지) 상태
            stanceTimer = 1.0f; // 보스방 진입 시 초반 빠른 태세 적응을 위해 1초 후 첫 태세 점검

            ApplyStanceState(currentStance, true);
            ApplyPhaseVisuals(true);
            SetLaserSightActive(false);
        }

        private void Start()
        {
            FindPlayerIfNeeded();
            EnsurePlayerCollisionIgnored();
            ApplyStanceState(currentStance, true);
        }

        private void OnEnable()
        {
            if (meleeHitbox != null)
            {
                meleeHitbox.OnClash -= HandleMeleeClash;
                meleeHitbox.OnClash += HandleMeleeClash;
            }
        }

        private void OnDisable()
        {
            if (meleeHitbox != null)
            {
                meleeHitbox.OnClash -= HandleMeleeClash;
            }
        }

        private void OnDestroy()
        {
            DestroySuspensionCables();
        }

        private void BindChildReferences()
        {
            Transform bodyVis = transform.Find("BodyVisual");
            if (bodyVis != null)
            {
                SpriteRenderer childBodySr = bodyVis.GetComponent<SpriteRenderer>();
                if (childBodySr != null) bodyRenderer = childBodySr;
                if (bossAnimator == null) bossAnimator = bodyVis.GetComponent<Animator>();

                // Disable legacy root SpriteRenderer if BodyVisual child is present
                SpriteRenderer rootSr = GetComponent<SpriteRenderer>();
                if (rootSr != null && rootSr != bodyRenderer) rootSr.enabled = false;
            }
            if (bodyRenderer == null)
            {
                bodyRenderer = GetComponent<SpriteRenderer>();
            }
            if (bossAnimator == null)
            {
                bossAnimator = GetComponentInChildren<Animator>(true);
            }

            if (frontShield == null)
            {
                Transform fs = transform.Find("FrontShield");
                if (fs != null) frontShield = fs.GetComponent<FrontShield>();
                if (frontShield == null) frontShield = GetComponentInChildren<FrontShield>(true);
            }

            if (frontShield != null)
            {
                if (frontShieldVisual == null) frontShieldVisual = frontShield.gameObject;
                if (frontShieldCollider == null) frontShieldCollider = frontShield.GetComponent<Collider2D>();
            }
            else
            {
                Transform fs = transform.Find("FrontShield");
                if (fs != null)
                {
                    if (frontShieldVisual == null) frontShieldVisual = fs.gameObject;
                    if (frontShieldCollider == null) frontShieldCollider = fs.GetComponent<Collider2D>();
                }
            }

            if (frontShieldVisual != null)
            {
                SpriteRenderer fsSr = frontShieldVisual.GetComponent<SpriteRenderer>();
                if (fsSr != null) fsSr.enabled = false;
            }

            if (batonVisual == null)
            {
                Transform bv = transform.Find("BatonVisual");
                if (bv != null) batonVisual = bv.gameObject;
            }
            if (batonVisual != null)
            {
                SpriteRenderer bvSr = batonVisual.GetComponent<SpriteRenderer>();
                if (bvSr != null) bvSr.enabled = false;
            }

            if (smgVisual == null)
            {
                Transform sv = transform.Find("SMGVisual");
                if (sv != null) smgVisual = sv.gameObject;
            }
            if (smgVisual != null)
            {
                SpriteRenderer svSr = smgVisual.GetComponent<SpriteRenderer>();
                if (svSr != null) svSr.enabled = false;
            }

            if (firePoint == null)
            {
                Transform fp = transform.Find("FirePoint");
                if (fp != null) firePoint = fp;
            }

            if (laserSight == null)
            {
                Transform ls = transform.Find("LaserSight");
                if (ls != null) laserSight = ls.GetComponent<LineRenderer>();
                if (laserSight == null) laserSight = GetComponentInChildren<LineRenderer>(true);
            }

            if (meleeHitboxObject == null)
            {
                Transform mh = transform.Find("MeleeHitbox");
                if (mh != null) meleeHitboxObject = mh.gameObject;
            }

            if (meleeHitboxObject != null)
            {
                meleeHitbox = meleeHitboxObject.GetComponent<Hitbox>();
                if (meleeHitbox != null)
                {
                    meleeHitbox.Configure(OwnerType.Enemy, AttackType.Melee, 6.5f, transform);
                }
                meleeHitboxObject.SetActive(false);
            }

            hurtbox = GetComponentInChildren<Hurtbox>(true);
            if (hurtbox == null)
            {
                GameObject hbObj = new GameObject("BossHurtbox");
                hbObj.layer = gameObject.layer;
                hbObj.transform.SetParent(transform, false);
                hbObj.transform.localPosition = new Vector3(0f, 2.05f, 0f);
                BoxCollider2D hbCol = hbObj.AddComponent<BoxCollider2D>();
                hbCol.size = new Vector2(2.4f, 4.1f);
                hbCol.isTrigger = true;
                hurtbox = hbObj.AddComponent<Hurtbox>();
            }

            if (bodyVis != null)
            {
                Transform childVe = bodyVis.Find("VisorEye");
                if (childVe != null)
                {
                    SpriteRenderer childVeSr = childVe.GetComponent<SpriteRenderer>();
                    if (childVeSr != null) visorEyeRenderer = childVeSr;
                }
                Transform legacyRootVe = transform.Find("VisorEye");
                if (legacyRootVe != null && legacyRootVe != childVe)
                {
                    legacyRootVe.gameObject.SetActive(false);
                }
            }
            if (visorEyeRenderer == null)
            {
                Transform ve = transform.Find("VisorEye");
                if (ve != null) visorEyeRenderer = ve.GetComponent<SpriteRenderer>();
            }

            if (doorBossExit == null)
            {
                GameObject exitObj = GameObject.Find("Door_BossExit");
                if (exitObj != null) doorBossExit = exitObj;
            }
        }

        private void CacheRenderers()
        {
            allSpriteRenderers.Clear();
            initialSpriteColors.Clear();
            if (bodyRenderer != null)
            {
                allSpriteRenderers.Add(bodyRenderer);
                initialSpriteColors.Add(bodyRenderer.color);
            }
            if (visorEyeRenderer != null && visorEyeRenderer != bodyRenderer)
            {
                allSpriteRenderers.Add(visorEyeRenderer);
                initialSpriteColors.Add(visorEyeRenderer.color);
            }
        }

        /// <summary>
        /// 남은 체력에 따른 보스 외형 단계 (Phase 1: HP 8~5, Phase 2: HP 4~2, Phase 3: HP 1)
        /// </summary>
        public int CurrentVisualPhase
        {
            get
            {
                if (currentHP >= 5) return 1;
                if (currentHP >= 2) return 2;
                return 3;
            }
        }

        public void ApplyPhaseVisuals(bool force = false)
        {
            int phase = CurrentVisualPhase;
            if (!force && phase == currentVisualPhase && Application.isPlaying)
            {
                return;
            }

            currentVisualPhase = phase;

            Color targetBodyColor;
            Color targetVisorColor;

            switch (phase)
            {
                case 1:
                    targetBodyColor = ColorBodyPhase1;
                    targetVisorColor = ColorVisorPhase1;
                    break;
                case 2:
                    targetBodyColor = ColorBodyPhase2;
                    targetVisorColor = ColorVisorPhase2;
                    break;
                case 3:
                default:
                    targetBodyColor = ColorBodyPhase3;
                    targetVisorColor = ColorVisorPhase3;
                    break;
            }

            if (bodyRenderer != null)
            {
                bodyRenderer.color = targetBodyColor;
            }

            if (visorEyeRenderer != null)
            {
                visorEyeRenderer.color = (isDown || isSuspendedDormant) ? ColorVisorOffline : targetVisorColor;
            }

            UpdateCachedBaseColors();
        }

        private void UpdateCachedBaseColors()
        {
            for (int i = 0; i < allSpriteRenderers.Count && i < initialSpriteColors.Count; i++)
            {
                if (allSpriteRenderers[i] != null)
                {
                    initialSpriteColors[i] = allSpriteRenderers[i].color;
                }
            }
        }

        private void UpdatePhaseVisualEffects()
        {
            if (isDead || isSuspendedDormant || isIntroSequence) return;

            // Phase 3 Down 상태: 바이저 소등(완전 암전) 및 흰색 냉각 증기
            if (isDown)
            {
                if (visorEyeRenderer != null)
                {
                    visorEyeRenderer.color = ColorVisorOffline;
                }
                return;
            }

            // Phase 3 최후의 발악(Berserk): 과열 붉은 맥동 + 크림슨 레드 고속 점멸 + 배기구 연기/스파크
            if (isBerserk || currentVisualPhase == 3)
            {
                if (bodyRenderer != null && !isInvulnerable)
                {
                    float pulse = (Mathf.Sin(Time.time * 8f) + 1f) * 0.5f;
                    bodyRenderer.color = Color.Lerp(ColorBodyPhase3, new Color(1.0f, 0.58f, 0.48f, 1f), pulse);
                }

                if (visorEyeRenderer != null && !isInvulnerable)
                {
                    bool strobeOn = (Mathf.Sin(Time.time * 18f) > 0f);
                    visorEyeRenderer.color = strobeOn ? ColorVisorPhase3 : new Color(0.35f, 0.05f, 0.05f, 1f);
                }

                phase3ExhaustTimer += Time.deltaTime;
                if (phase3ExhaustTimer >= 0.22f)
                {
                    phase3ExhaustTimer = 0f;
                    Vector2 ventPos = GetCenterPosition() + new Vector2(-facingDirection * 0.35f, 0.95f);
                    Hitbox.SpawnSparkEffect(ventPos, new Color(1f, 0.45f, 0.15f, 1f), 0.5f, 0.1f);
                }
                return;
            }

            // Phase 2 (HP 4~2): 간헐적 관절/어깨 전기 스파크 + 바이저 미세 글리치 점멸
            if (currentVisualPhase == 2)
            {
                phase2SparkTimer += Time.deltaTime;
                if (phase2SparkTimer >= 0.85f)
                {
                    phase2SparkTimer = 0f;
                    // 방패가 파괴된 어깨/소켓 부위에서 전기 스파크 튐
                    Vector2 brokenSocketPos = GetCenterPosition() + new Vector2(facingDirection * 0.65f, 0.35f);
                    Hitbox.SpawnSparkEffect(brokenSocketPos, new Color(0.3f, 0.8f, 1f, 1f), 0.65f, 0.12f);
                }

                phase2GlitchTimer += Time.deltaTime;
                if (phase2GlitchTimer >= 0.14f)
                {
                    phase2GlitchTimer = 0f;
                    if (visorEyeRenderer != null && !isInvulnerable)
                    {
                        // 간헐적 순간 지지직(미세 명도 변화) 글리치
                        if (Random.value < 0.18f)
                        {
                            visorEyeRenderer.color = new Color(1.0f, 0.42f, 0.0f, 0.6f);
                        }
                        else
                        {
                            visorEyeRenderer.color = ColorVisorPhase2;
                        }
                    }
                }
                return;
            }

            // Phase 1 (HP 6~5): 안정적인 정상 작동 상태
            if (currentVisualPhase == 1)
            {
                if (visorEyeRenderer != null && !isInvulnerable)
                {
                    visorEyeRenderer.color = ColorVisorPhase1;
                }
                if (bodyRenderer != null && !isInvulnerable)
                {
                    bodyRenderer.color = ColorBodyPhase1;
                }
            }
        }

        private void EnsurePlayerCollisionIgnored()
        {
            FindPlayerIfNeeded();
            if (bodyCollider == null) return;

            if (playerTransform != null)
            {
                Collider2D playerCol = playerTransform.GetComponent<Collider2D>();
                if (playerCol != null)
                {
                    Physics2D.IgnoreCollision(bodyCollider, playerCol, true);
                }
            }

            // 보스 본체는 계단 경사면(StairPlatform) 및 공중 벽점프 기둥(BossRoom_WallPillar)에 걸리지 않도록 물리 충돌 무시
            StairPlatform[] stairs = StairPlatform.GetCachedStairs();
            if (stairs != null)
            {
                for (int i = 0; i < stairs.Length; i++)
                {
                    if (stairs[i] != null && stairs[i].StairCollider != null)
                    {
                        Physics2D.IgnoreCollision(bodyCollider, stairs[i].StairCollider, true);
                    }
                }
            }

            GameObject bossGroup = GameObject.Find("BossRoom_Group");
            if (bossGroup != null)
            {
                Collider2D[] cols = bossGroup.GetComponentsInChildren<Collider2D>(true);
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null && cols[i].gameObject.name.StartsWith("BossRoom_WallPillar"))
                    {
                        Physics2D.IgnoreCollision(bodyCollider, cols[i], true);
                    }
                }
            }
        }

        private void FindPlayerIfNeeded()
        {
            if (playerTransform != null) return;

            PlayerMovement pm = Object.FindFirstObjectByType<PlayerMovement>();
            if (pm != null)
            {
                playerTransform = pm.transform;
                playerMovement = pm;
                playerHealth = pm.GetComponent<PlayerHealth>();
                playerDodge = pm.GetComponent<PlayerDodge>();
                playerKnockback = pm.GetComponent<KnockbackReceiver>();
            }
        }

        private void Update()
        {
            if (isDead) return;

            UpdatePhaseVisualEffects();

            // 시제품 매달림 휴면(Suspended Dormant) 연출 유지 (미세 흔들림, 암전 바이저, 간헐 스파크)
            if (isSuspendedDormant)
            {
                UpdateSuspendedDormantVisuals();
                return;
            }

            if (isIntroSequence)
            {
                return;
            }

            // 플레이어가 보스룸에 진입하기 전(인카운터 비활성)에는 AI 동작 및 타이머 정지 (완전 휴면)
            if (!isBossActive)
            {
                MoveHorizontal(0f);
                UpdateLocomotionAnimation();
                return;
            }

            FindPlayerIfNeeded();
            if (playerTransform == null || (playerHealth != null && playerHealth.IsDead))
            {
                MoveHorizontal(0f);
                UpdateLocomotionAnimation();
                return;
            }

            // 다운 상태, 발악 상태, 그로기 상태일 때는 일반 AI 루프 정지
            if (isDown || isBerserk || isGroggy)
            {
                return;
            }

            float horizontalDist = Mathf.Abs(playerTransform.position.x - transform.position.x);

            // 보스룸 진입 전(어그로 범위 밖)에는 대기
            if (horizontalDist > aggroRange)
            {
                MoveHorizontal(0f);
                UpdateLocomotionAnimation();
                return;
            }

            // 태세 타이머는 공격 여부와 무관하게 실시간 차감
            stanceTimer -= Time.deltaTime;

            if (attackCooldownTimer > 0f)
            {
                attackCooldownTimer -= Time.deltaTime;
            }

            // 1. 공격/경직 중이 아닐 때 플레이어 방향 주시 및 능동적 태세 순환
            if (!isActing)
            {
                FacePlayer();

                // 주기적 태세 순환: 거리에 구애받지 않고 타이머 만료(3.0s) OR 현재 태세 패턴 1~2회 수행 시 무조건 반대 태세로 순환
                bool shouldCycleStance = (stanceTimer <= 0f) || (patternsExecutedInCurrentStance >= maxPatternsPerStance);

                if (shouldCycleStance)
                {
                    Stance nextStance = (currentStance == Stance.MeleeBaton) ? Stance.RangedSMG : Stance.MeleeBaton;
                    SwitchStance(nextStance);
                    return;
                }
            }

            // 2. 고저차 추격 (플레이어가 고지대/저지대로 이동 시 도약 또는 급강하)
            if (!isActing)
            {
                if (verticalPursuitTimer > 0f)
                {
                    verticalPursuitTimer -= Time.deltaTime;
                }

                float verticalDist = playerTransform.position.y - transform.position.y;
                bool outOfMeleeHeight = currentStance == Stance.MeleeBaton && !IsPlayerAtMeleeVerticalReach(verticalDist);
                bool elevatedAboveFloor = transform.position.y > spawnPosition.y + 0.8f || IsStandingOnOneWayPlatform();

                if (Mathf.Abs(verticalDist) > verticalLeapMinHeight || (outOfMeleeHeight && (verticalDist > 0f || elevatedAboveFloor)))
                {
                    verticalDisparityTimer += Time.deltaTime;
                    float requiredDelay = outOfMeleeHeight ? (verticalDist < 0f ? 0.02f : 0.05f) : 0.08f;
                    if (verticalDisparityTimer >= requiredDelay && verticalPursuitTimer <= 0f)
                    {
                        verticalDisparityTimer = 0f;
                        verticalPursuitTimer = verticalPursuitCooldown;

                        if (verticalDist > 0f)
                        {
                            // 플레이어가 상층 발판에 있음 -> 부스터 슈퍼 도약(Vertical Leap Up)
                            StartAction(VerticalLeapUpRoutine());
                            patternsExecutedInCurrentStance = Mathf.Max(0, patternsExecutedInCurrentStance - 1);
                            return;
                        }
                        else if (elevatedAboveFloor)
                        {
                            // 보스가 발판 위에 있고 플레이어가 아래층에 있음 -> 하향 낙하/급강하(Downward Slam)
                            StartAction(DownwardSlamRoutine());
                            patternsExecutedInCurrentStance = Mathf.Max(0, patternsExecutedInCurrentStance - 1);
                            return;
                        }
                    }
                }
                else
                {
                    verticalDisparityTimer = 0f;
                }

                if (currentStance == Stance.MeleeBaton)
                {
                    UpdateMeleeStanceAI(horizontalDist, verticalDist);
                }
                else
                {
                    UpdateRangedStanceAI(horizontalDist);
                }

                if (!isActing)
                {
                    UpdateLocomotionAnimation();
                }
            }
        }

        /// <summary>
        /// 플레이어가 보스룸 트리거에 진입하여 인카운터가 시작될 때 호출되어 보스를 즉시 깨웁니다 (재도전 등 스킵용).
        /// </summary>
        public void ActivateBoss()
        {
            if (isBossActive) return;

            if (isSuspendedDormant || isIntroSequence)
            {
                if (activeActionRoutine != null)
                {
                    StopCoroutine(activeActionRoutine);
                    activeActionRoutine = null;
                }
                isSuspendedDormant = false;
                isIntroSequence = false;
                SetSuspensionCablesActive(false);
                SetBerserkPlatformsIgnored(false);
            RestoreTemporaryIgnoredPlatforms();
                transform.position = spawnPosition;
                if (rb != null)
                {
                    rb.bodyType = RigidbodyType2D.Dynamic;
                    rb.gravityScale = DefaultBossGravityScale;
                    rb.position = spawnPosition;
                    rb.linearVelocity = Vector2.zero;
                }
                if (bodyCollider != null) bodyCollider.enabled = true;
                if (hurtbox != null) hurtbox.gameObject.SetActive(true);
            }

            isActing = false;
            isBossActive = true;
            stanceTimer = 1.0f;
            patternsExecutedInCurrentStance = 0;
            attackCooldownTimer = 0.25f;
            verticalPursuitTimer = 0.5f;
            verticalDisparityTimer = 0f;
            SetFacing(-1f);
            ApplyStanceState(currentStance, true);
            ApplyPhaseVisuals(true);
            UpdateLocomotionAnimation();
            Debug.Log("<color=#FF3333>[BossSecurityRobot] ★ 보스룸 진입 감지 -> 보스 AI 활성화(전투 개시)! ★</color>");
        }

        /// <summary>
        /// 초회 조우 시 천장 케이블에 매달려 휴면 중이던 시제품이 기동·낙하·착지하며 전투를 시작합니다.
        /// </summary>
        public void StartSuspendedDropIntro(System.Action onLandingImpact = null, System.Action onIntroComplete = null)
        {
            if (!Application.isPlaying) return;

            if (!enableSuspendedIntro)
            {
                ActivateBoss();
                onLandingImpact?.Invoke();
                onIntroComplete?.Invoke();
                return;
            }

            if (isBossActive || isIntroSequence) return;

            if (!isSuspendedDormant)
            {
                EnterSuspendedStandby();
            }

            if (activeActionRoutine != null)
            {
                StopCoroutine(activeActionRoutine);
            }
            activeActionRoutine = StartCoroutine(PlaySuspendedDropIntroRoutine(onLandingImpact, onIntroComplete));
        }

        /// <summary>
        /// 보스를 천장 케이블에 매달린 무동력 휴면(Standby) 상태로 전환합니다.
        /// </summary>
        public void EnterSuspendedStandby()
        {
            if (!Application.isPlaying) return;

            if (spawnPosition == Vector3.zero)
            {
                spawnPosition = transform.position.x > 50f ? transform.position : new Vector3(132f, 52.80f, 0f);
            }

            if (activeActionRoutine != null)
            {
                StopCoroutine(activeActionRoutine);
                activeActionRoutine = null;
            }

            isBossActive = false;
            isSuspendedDormant = true;
            isIntroSequence = false;
            isActing = false;
            dormantSparkTimer = 0.7f;
            SetFacing(-1f);

            Vector3 hangPos = spawnPosition + Vector3.up * SuspendedDropHeight;
            transform.position = hangPos;
            transform.rotation = Quaternion.identity;

            if (rb != null)
            {
                rb.bodyType = RigidbodyType2D.Kinematic;
                rb.gravityScale = 0f;
                rb.linearVelocity = Vector2.zero;
                rb.position = hangPos;
            }

            if (bodyCollider != null) bodyCollider.enabled = false;
            if (hurtbox != null) hurtbox.gameObject.SetActive(false);
            if (frontShieldCollider != null) frontShieldCollider.enabled = false;

            ApplyStanceState(Stance.MeleeBaton, true);
            if (frontShieldCollider != null) frontShieldCollider.enabled = false;

            // 무동력 시제품 암전 연출: 바이저 완전 소등 + 외장 톤 다운
            if (bodyRenderer != null)
            {
                bodyRenderer.color = new Color(0.72f, 0.76f, 0.82f, 1f);
            }
            if (visorEyeRenderer != null)
            {
                visorEyeRenderer.color = ColorVisorOffline;
            }

            PlayBossAnim("Boss_Melee_Idle", true);
            EnsureSuspensionCables();
            SetSuspensionCablesActive(true);
            UpdateSuspensionCablePositions(hangPos, 0f);
        }

        /// <summary>
        /// 샌드박스 리셋 시 보스 AI를 다시 휴면(비활성) 상태로 되돌립니다.
        /// </summary>
        public void DeactivateBoss()
        {
            isBossActive = false;
            MoveHorizontal(0f);
            CleanupActionStates();

            if (enableSuspendedIntro && Application.isPlaying)
            {
                EnterSuspendedStandby();
            }
        }

        private void UpdateSuspendedDormantVisuals()
        {
            float swayX = Mathf.Sin(Time.time * 1.35f) * 0.035f;
            float swayY = Mathf.Sin(Time.time * 2.7f) * 0.02f;
            Vector3 hangPos = spawnPosition + new Vector3(swayX, SuspendedDropHeight + swayY, 0f);
            transform.position = hangPos;
            if (rb != null) rb.position = hangPos;

            if (visorEyeRenderer != null)
            {
                visorEyeRenderer.color = ColorVisorOffline;
            }

            UpdateSuspensionCablePositions(hangPos, 0f);

            dormantSparkTimer -= Time.deltaTime;
            if (dormantSparkTimer <= 0f)
            {
                dormantSparkTimer = Random.Range(1.3f, 2.5f);
                float side = Random.value < 0.5f ? CableShoulderOffsetX[0] : CableShoulderOffsetX[1];
                Vector2 sparkPos = (Vector2)hangPos + new Vector2(side, 3.35f);
                Hitbox.SpawnSparkEffect(sparkPos, new Color(0.28f, 0.85f, 1f, 0.9f), 0.55f, 0.14f);
            }
        }

        private IEnumerator PlaySuspendedDropIntroRoutine(System.Action onLandingImpact, System.Action onIntroComplete)
        {
            isSuspendedDormant = false;
            isIntroSequence = true;
            isActing = true;
            isBossActive = false;

            Vector3 baseHangPos = spawnPosition + Vector3.up * SuspendedDropHeight;
            EnsureSuspensionCables();
            SetSuspensionCablesActive(true);

            // 1단계 (1.15초): 카메라 패닝 도착 후 전원 공급, 케이블 셔클 스파크 & 외눈 바이저 점등 플리커
            float powerUpDuration = 1.15f;
            float elapsed = 0f;
            bool spark1Done = false;
            bool spark2Done = false;
            bool ignitedFull = false;

            while (elapsed < powerUpDuration)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / powerUpDuration);

                // 구속 해제 직전 미세한 기체 진동
                float jitterAmp = Mathf.Lerp(0.015f, 0.055f, u);
                float jitterX = Mathf.Sin(elapsed * 55f) * jitterAmp;
                float jitterY = Mathf.Cos(elapsed * 42f) * (jitterAmp * 0.5f);
                Vector3 curPos = baseHangPos + new Vector3(jitterX, jitterY, 0f);
                transform.position = curPos;
                if (rb != null) rb.position = curPos;
                UpdateSuspensionCablePositions(curPos, 0f);

                if (bodyRenderer != null)
                {
                    bodyRenderer.color = Color.Lerp(new Color(0.72f, 0.76f, 0.82f, 1f), ColorBodyPhase1, u);
                }

                if (!spark1Done && elapsed >= 0.35f)
                {
                    spark1Done = true;
                    Hitbox.SpawnSparkEffect((Vector2)curPos + new Vector2(CableShoulderOffsetX[0], 3.3f), new Color(0.3f, 0.92f, 1f, 1f), 0.9f, 0.18f);
                    Hitbox.SpawnSparkEffect((Vector2)curPos + new Vector2(CableShoulderOffsetX[1], 3.3f), new Color(0.3f, 0.92f, 1f, 1f), 0.9f, 0.18f);
                }

                if (!spark2Done && elapsed >= 0.74f)
                {
                    spark2Done = true;
                    Hitbox.SpawnSparkEffect((Vector2)curPos + new Vector2(CableShoulderOffsetX[0], 3.3f), new Color(1f, 0.75f, 0.25f, 1f), 1.05f, 0.20f);
                    Hitbox.SpawnSparkEffect((Vector2)curPos + new Vector2(CableShoulderOffsetX[1], 3.3f), new Color(1f, 0.75f, 0.25f, 1f), 1.05f, 0.20f);
                    if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.14f, 0.24f);
                }

                // 바이저 점등 리듬: 0.45~0.55s 점등1 -> 꺼짐 -> 0.70~0.80s 점등2 -> 0.92s 이후 완전 점등
                if (visorEyeRenderer != null)
                {
                    bool eyeOn = (elapsed >= 0.45f && elapsed <= 0.55f)
                        || (elapsed >= 0.70f && elapsed <= 0.80f)
                        || (elapsed >= 0.92f);
                    visorEyeRenderer.color = eyeOn ? ColorVisorPhase1 : ColorVisorOffline;
                }

                if (!ignitedFull && elapsed >= 0.92f)
                {
                    ignitedFull = true;
                    Hitbox.SpawnSparkEffect(GetCenterPosition() + new Vector2(facingDirection * 0.3f, 0.8f), ColorVisorPhase1, 0.95f, 0.16f);
                }

                yield return null;
            }

            // 2단계: 상단 케이블 절단 스파크 & 발판을 뚫고 내려오는 중량감 있는 자유 낙하
            Vector2 detachLeft = (Vector2)transform.position + new Vector2(CableShoulderOffsetX[0], 3.35f);
            Vector2 detachRight = (Vector2)transform.position + new Vector2(CableShoulderOffsetX[1], 3.35f);
            Hitbox.SpawnSparkEffect(detachLeft, new Color(0.55f, 0.95f, 1f, 1f), 1.25f, 0.22f);
            Hitbox.SpawnSparkEffect(detachRight, new Color(0.55f, 0.95f, 1f, 1f), 1.25f, 0.22f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.18f, 0.14f);

            if (rb != null)
            {
                rb.bodyType = RigidbodyType2D.Dynamic;
                rb.gravityScale = DefaultBossGravityScale;
                rb.linearVelocity = new Vector2(0f, -3.5f);
            }

            if (bodyCollider != null) bodyCollider.enabled = true;
            SetBerserkPlatformsIgnored(true);
            EnsurePlayerCollisionIgnored();
            PlayBossAnim(GetFallAnimName(), true);

            float fallElapsed = 0f;
            float maxFallTime = 1.4f;
            while (transform.position.y > spawnPosition.y + 0.04f && fallElapsed < maxFallTime)
            {
                fallElapsed += Time.deltaTime;
                if (rb != null)
                {
                    rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                }
                Vector3 cur = transform.position;
                cur.x = spawnPosition.x;
                transform.position = cur;

                // 절단된 상단 케이블이 천장으로 빠르게 말려 올라가며 사라짐
                float retractU = Mathf.Clamp01(fallElapsed / 0.24f);
                if (retractU < 1f)
                {
                    UpdateSuspensionCablePositions(baseHangPos, retractU);
                }
                else
                {
                    SetSuspensionCablesActive(false);
                }

                yield return null;
            }

            SetSuspensionCablesActive(false);

            // 3단계: 바닥 강타 착지 (육중한 카메라 셰이크 + 금속 파편 + 스팀 분출)
            transform.position = spawnPosition;
            transform.rotation = Quaternion.identity;
            if (rb != null)
            {
                rb.position = spawnPosition;
                rb.linearVelocity = Vector2.zero;
            }
            SetBerserkPlatformsIgnored(false);
            RestoreTemporaryIgnoredPlatforms();

            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.42f, 0.26f);

            Vector2 footLeft = (Vector2)spawnPosition + new Vector2(-0.75f, 0.15f);
            Vector2 footRight = (Vector2)spawnPosition + new Vector2(0.75f, 0.15f);
            Hitbox.SpawnSparkEffect(footLeft, new Color(0.28f, 0.90f, 1f, 1f), 1.45f, 0.24f);
            Hitbox.SpawnSparkEffect(footRight, new Color(1f, 0.72f, 0.22f, 1f), 1.45f, 0.24f);
            SpawnSteamSmokePuff((Vector2)spawnPosition + new Vector2(-0.4f, 0.35f));
            SpawnSteamSmokePuff((Vector2)spawnPosition + new Vector2(0.4f, 0.35f));

            for (int i = 0; i < 6; i++)
            {
                Color c = (i % 2 == 0) ? new Color(0.32f, 0.85f, 1f, 1f) : new Color(0.35f, 0.38f, 0.44f, 1f);
                Vector2 vel = new Vector2(Random.Range(-5.2f, 5.2f), Random.Range(2.4f, 6.2f));
                SpawnPhysicsShard((Vector2)spawnPosition + Vector2.up * 0.25f, c, vel, Random.Range(0.14f, 0.26f), 0.75f);
            }

            PlayBossAnim("Boss_GroundSlamShockwave", true);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossDropSlam, 1.0f, 0.94f, 1.02f, 0.08f, respectSlowMoPitch: false);
            onLandingImpact?.Invoke();
            yield return WaitCache.ForSeconds(0.28f);

            // 4단계: 플레이어를 향해 정면 방패·진압봉 전개 후 전투 개시
            SetFacing(-1f);
            ApplyStanceState(Stance.MeleeBaton, false);
            PlayBossAnim("Boss_Melee_Idle", true);
            ApplyPhaseVisuals(true);

            yield return WaitCache.ForSeconds(0.42f);

            if (hurtbox != null) hurtbox.gameObject.SetActive(true);
            if (frontShieldCollider != null) frontShieldCollider.enabled = true;

            isIntroSequence = false;
            isActing = false;
            isBossActive = true;
            stanceTimer = 1.4f;
            patternsExecutedInCurrentStance = 0;
            attackCooldownTimer = 0.10f;
            verticalPursuitTimer = 0.20f;
            verticalDisparityTimer = 0f;
            activeActionRoutine = null;

            onIntroComplete?.Invoke();
            Debug.Log("<color=#33CCFF>[BossSecurityRobot] ★ 시제품 보스 낙하 기동 인트로 완료 -> 전투 개시! ★</color>");
        }

        private void EnsureSuspensionCables()
        {
            if (suspensionCables != null) return;

            if (suspensionCableMat == null)
            {
                Shader sh = Shader.Find("Sprites/Default");
                if (sh == null) sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                suspensionCableMat = new Material(sh != null ? sh : Shader.Find("Hidden/Internal-Colored"));
            }

            suspensionCables = new LineRenderer[2];
            for (int i = 0; i < 2; i++)
            {
                GameObject cableObj = new GameObject($"Boss_SuspensionCable_{i}");
                LineRenderer lr = cableObj.AddComponent<LineRenderer>();
                lr.material = suspensionCableMat;
                lr.positionCount = 2;
                lr.startWidth = 0.095f;
                lr.endWidth = 0.095f;
                lr.startColor = new Color(0.18f, 0.22f, 0.28f, 0.96f);
                lr.endColor = new Color(0.36f, 0.44f, 0.54f, 0.98f);
                lr.useWorldSpace = true;
                lr.sortingOrder = 14;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                suspensionCables[i] = lr;
            }
        }

        private void UpdateSuspensionCablePositions(Vector3 bossWorldPos, float retractProgress)
        {
            if (suspensionCables == null) return;

            float topY = CeilingCableAnchorY;
            float attachY = bossWorldPos.y + 3.25f;
            float currentBottomY = Mathf.Lerp(attachY, topY - 0.15f, Mathf.Clamp01(retractProgress));

            for (int i = 0; i < suspensionCables.Length && i < CableShoulderOffsetX.Length; i++)
            {
                LineRenderer lr = suspensionCables[i];
                if (lr == null) continue;
                float topX = spawnPosition.x + CableShoulderOffsetX[i];
                float botX = Mathf.Lerp(bossWorldPos.x + CableShoulderOffsetX[i], topX, Mathf.Clamp01(retractProgress));
                lr.SetPosition(0, new Vector3(topX, topY, -0.04f));
                lr.SetPosition(1, new Vector3(botX, currentBottomY, -0.04f));
            }
        }

        private void SetSuspensionCablesActive(bool active)
        {
            if (suspensionCables == null) return;
            for (int i = 0; i < suspensionCables.Length; i++)
            {
                if (suspensionCables[i] != null)
                {
                    suspensionCables[i].gameObject.SetActive(active);
                }
            }
        }

        private void DestroySuspensionCables()
        {
            if (suspensionCables != null)
            {
                for (int i = 0; i < suspensionCables.Length; i++)
                {
                    if (suspensionCables[i] != null)
                    {
                        Destroy(suspensionCables[i].gameObject);
                    }
                }
                suspensionCables = null;
            }
            if (suspensionCableMat != null)
            {
                Destroy(suspensionCableMat);
                suspensionCableMat = null;
            }
        }

        public void SwitchStance(Stance newStance)
        {
            currentStance = newStance;
            patternsExecutedInCurrentStance = 0;
            stanceTimer = stanceSwitchInterval;
            closeRangeTimer = 0f;
            attackCooldownTimer = isShieldBroken ? 0.04f : 0.06f;

            ApplyStanceState(currentStance, false);

            string switchAnim = (newStance == Stance.RangedSMG)
                ? (isShieldBroken ? "Boss_Switch_NoShield_ToRanged" : "Boss_Switch_ToRanged")
                : (isShieldBroken ? "Boss_Switch_NoShield_ToMelee" : "Boss_Switch_ToMelee");
            PlayBossAnim(switchAnim, true);

            // 진압봉 -> 기관단총 전환 시: 등 뒤 부스터로 2.8m 신속 백스텝하여 사격 거리 확보
            if (newStance == Stance.RangedSMG && !isActing)
            {
                StartAction(TacticalRepositionRoutine());
                patternsExecutedInCurrentStance = 0; // 백스텝은 전환 기동이므로 공격 패턴 횟수에서 제외
            }
            else if (!isActing)
            {
                StartAction(StanceSwitchVisualPauseRoutine(0.10f));
                patternsExecutedInCurrentStance = 0;
            }

            Debug.Log($"<color=#33CCFF>[BossSecurityRobot] ★ 실시간 태세 전환 -> {currentStance} (HP: {currentHP}/{maxHP}, 방패파괴: {isShieldBroken}) ★</color>");
        }

        private IEnumerator StanceSwitchVisualPauseRoutine(float duration)
        {
            isActing = true;
            MoveHorizontal(0f);
            yield return WaitCache.ForSeconds(duration);
            isActing = false;
            activeActionRoutine = null;
        }

        /// <summary>
        /// 근접 -> 원거리 전환 시 등 뒤 부스터를 분사하여 2.8m 신속 백대시 (사격 사거리 확보)
        /// </summary>
        private IEnumerator TacticalRepositionRoutine()
        {
            isActing = true;
            FacePlayer();
            float retreatDir = -facingDirection;

            // 부스터 스파크 연출
            Vector2 boosterPos = GetCenterPosition() + new Vector2(-facingDirection * 0.55f, 0.1f);
            Hitbox.SpawnSparkEffect(boosterPos, new Color(0.2f, 0.85f, 1f, 1f), 0.85f, 0.16f);

            // 신속 후퇴 이동 (2.8m 이동)
            float duration = 0.15f;
            float speed = isShieldBroken ? 19.5f : 18.0f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                if (IsWallAhead(retreatDir, 0.85f))
                {
                    break;
                }

                MoveHorizontal(retreatDir * speed);
                elapsed += Time.deltaTime;
                yield return null;
            }

            MoveHorizontal(0f);
            yield return WaitCache.ForSeconds(0.04f);

            isActing = false;
            activeActionRoutine = null;
        }

        /// <summary>
        /// 플레이어가 고지대 발판에 위치할 때 발밑 부스터를 점화하여 목표 발판으로 초고속 슈퍼 도약
        /// </summary>
        private IEnumerator VerticalLeapUpRoutine()
        {
            isActing = true;
            MoveHorizontal(0f);
            FacePlayer();
            PlayBossAnim(GetJumpAnimName(), true);

            // 도약 전조 (0.09초 웅크리기 + 발밑 부스터 스파크 분출)
            Vector2 feetPos = (Vector2)transform.position + Vector2.up * 0.1f;
            Hitbox.SpawnSparkEffect(feetPos, new Color(0.2f, 0.85f, 1f, 1f), 1.2f, 0.22f);
            yield return WaitCache.ForSeconds(0.09f);

            ApplyPhaseVisuals(true);

            // 탄도학적 도약 속도 계산 (플레이어 Y 좌표 + 0.65m 여유고까지 도약)
            float g = Mathf.Abs(Physics2D.gravity.y * (rb != null ? rb.gravityScale : 3.5f));
            float targetY = playerTransform != null ? playerTransform.position.y + 0.65f : transform.position.y + 3.0f;
            float deltaY = Mathf.Max(0.6f, targetY - transform.position.y);
            float vy = Mathf.Sqrt(2f * g * deltaY);
            float timeToPeak = vy / g;

            float targetX = playerTransform != null ? playerTransform.position.x : transform.position.x;
            targetX = ClampJumpTargetX(targetX);
            float deltaX = targetX - transform.position.x;
            float vx = Mathf.Clamp(deltaX / Mathf.Max(0.18f, timeToPeak * 0.9f), -18.5f, 18.5f);

            if (rb != null)
            {
                rb.linearVelocity = new Vector2(vx, vy);
            }

            // 상승 초기 대기
            yield return WaitCache.ForSeconds(0.14f);

            // 착지 감지 대기
            float leapTimeout = 2.0f;
            while (leapTimeout > 0f)
            {
                leapTimeout -= Time.deltaTime;
                ClampAirborneWallVelocity();
                if (rb != null && rb.linearVelocity.y <= 0.15f && IsGrounded())
                {
                    break;
                }
                yield return null;
            }

            // 착지 충격 연출
            MoveHorizontal(0f);
            Vector2 landPos = (Vector2)transform.position;
            Hitbox.SpawnSparkEffect(landPos + Vector2.up * 0.2f, new Color(0.8f, 0.85f, 1f, 1f), 1.1f, 0.2f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.25f, 0.16f);

            yield return WaitCache.ForSeconds(0.07f);

            isActing = false;
            activeActionRoutine = null;
        }

        /// <summary>
        /// 보스가 발판 위에 있고 플레이어가 아래층에 머물 때 발판을 관통하여 아래로 급강하 강타
        /// </summary>
        private IEnumerator DownwardSlamRoutine()
        {
            isActing = true;
            MoveHorizontal(0f);
            FacePlayer();
            PlayBossAnim(GetFallAnimName(), true);

            // 하강 전조 (0.08초)
            Vector2 feetPos = (Vector2)transform.position + Vector2.up * 0.1f;
            Hitbox.SpawnSparkEffect(feetPos, new Color(1f, 0.45f, 0.2f, 1f), 1.0f, 0.16f);
            yield return WaitCache.ForSeconds(0.08f);

            DropThroughCurrentPlatform(0.5f, playerTransform != null ? playerTransform.position.y + 0.35f : float.NegativeInfinity);

            float targetX = playerTransform != null ? playerTransform.position.x : transform.position.x;
            targetX = ClampJumpTargetX(targetX);
            float deltaX = targetX - transform.position.x;
            float vx = Mathf.Clamp(deltaX * 2.2f, -14.0f, 14.0f);

            if (rb != null)
            {
                rb.linearVelocity = new Vector2(vx, -24.0f);
            }

            yield return WaitCache.ForSeconds(0.11f);

            float slamTimeout = 2.0f;
            while (slamTimeout > 0f)
            {
                slamTimeout -= Time.deltaTime;
                ClampAirborneWallVelocity();
                if (playerTransform != null && rb != null && rb.linearVelocity.y < -1.0f &&
                    playerTransform.position.y < transform.position.y + MeleeVerticalMinOffset)
                {
                    DropThroughCurrentPlatform(0.35f, playerTransform.position.y + 0.35f);
                }
                if (rb != null && rb.linearVelocity.y >= -0.5f && IsGrounded())
                {
                    break;
                }
                yield return null;
            }

            MoveHorizontal(0f);
            Vector2 landPos = (Vector2)transform.position;
            Hitbox.SpawnSparkEffect(landPos + Vector2.up * 0.2f, new Color(1f, 0.5f, 0.2f, 1f), 1.3f, 0.25f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.35f, 0.2f);

            yield return WaitCache.ForSeconds(0.08f);

            isActing = false;
            activeActionRoutine = null;
        }

        private float GetFootCheckWidth()
        {
            return bodyCollider != null ? Mathf.Max(0.9f, bodyCollider.bounds.size.x - 0.12f) : 2.18f;
        }

        private float ClampJumpTargetX(float targetX)
        {
            return Mathf.Clamp(targetX, arenaMinX + 0.85f, arenaMaxX - 0.85f);
        }

        private void ClampAirborneWallVelocity()
        {
            if (rb == null) return;
            float minSafeX = arenaMinX + 0.15f;
            float maxSafeX = arenaMaxX - 0.15f;
            if ((rb.position.x <= minSafeX && rb.linearVelocity.x < 0f) ||
                (rb.position.x >= maxSafeX && rb.linearVelocity.x > 0f))
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            }
        }

        private void EnsureGroundLayerMask()
        {
            if (groundLayerMask == 0)
            {
                int gLayer = LayerMask.NameToLayer("Ground");
                groundLayerMask = gLayer != -1 ? (1 << gLayer) : LayerMask.GetMask("Ground", "Default");
            }
        }

        public bool IsGrounded()
        {
            EnsureGroundLayerMask();
            Vector2 origin = (Vector2)transform.position + Vector2.up * 0.15f;
            int hitCount = Physics2D.BoxCast(origin, new Vector2(GetFootCheckWidth(), 0.1f), 0f, Vector2.down, CreateLayerFilter(groundLayerMask), s_BossHitBuffer, 0.35f);
            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = s_BossHitBuffer[i].collider;
                if (col == null || col.isTrigger || col == bodyCollider || col == frontShieldCollider) continue;
                if (StairPlatform.IsStairCollider(col) || col.gameObject.name.StartsWith("BossRoom_WallPillar")) continue;
                if (s_BossHitBuffer[i].normal.y > 0.5f) return true;
            }
            return false;
        }

        private static bool IsPlayerAtMeleeVerticalReach(float verticalDist)
        {
            return verticalDist >= MeleeVerticalMinOffset && verticalDist <= MeleeVerticalMaxOffset;
        }

        private bool IsStandingOnOneWayPlatform()
        {
            EnsureGroundLayerMask();
            Vector2 origin = (Vector2)transform.position + Vector2.up * 0.2f;
            int hitCount = Physics2D.BoxCast(origin, new Vector2(GetFootCheckWidth(), 0.12f), 0f, Vector2.down, CreateLayerFilter(groundLayerMask), s_BossHitBuffer, 0.75f);
            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = s_BossHitBuffer[i].collider;
                if (col != null && col.usedByEffector)
                {
                    return true;
                }
            }
            return false;
        }

        private void DropThroughCurrentPlatform(float duration = 0.45f, float minPlatformTopY = float.NegativeInfinity)
        {
            EnsureGroundLayerMask();
            Vector2 origin = (Vector2)transform.position + Vector2.up * 0.2f;
            int hitCount = Physics2D.BoxCast(origin, new Vector2(GetFootCheckWidth(), 0.12f), 0f, Vector2.down, CreateLayerFilter(groundLayerMask), s_BossHitBuffer, 0.85f);
            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = s_BossHitBuffer[i].collider;
                if (col != null && col.usedByEffector && col.bounds.max.y >= minPlatformTopY && !temporaryIgnoredPlatforms.Contains(col))
                {
                    StartCoroutine(TemporaryIgnorePlatformRoutine(col, duration));
                }
            }
        }

        private void RestoreTemporaryIgnoredPlatforms()
        {
            if (temporaryIgnoredPlatforms.Count == 0) return;
            foreach (Collider2D col in temporaryIgnoredPlatforms)
            {
                if (bodyCollider != null && col != null)
                {
                    Physics2D.IgnoreCollision(bodyCollider, col, false);
                }
            }
            temporaryIgnoredPlatforms.Clear();
        }

        private IEnumerator TemporaryIgnorePlatformRoutine(Collider2D platformCol, float duration)
        {
            if (bodyCollider != null && platformCol != null)
            {
                temporaryIgnoredPlatforms.Add(platformCol);
                Physics2D.IgnoreCollision(bodyCollider, platformCol, true);
                yield return WaitCache.ForSeconds(duration);
                if (bodyCollider != null && platformCol != null)
                {
                    Physics2D.IgnoreCollision(bodyCollider, platformCol, false);
                }
                temporaryIgnoredPlatforms.Remove(platformCol);
            }
        }

        private void ApplyStanceState(Stance stance, bool immediate)
        {
            if (batonVisual != null)
            {
                batonVisual.SetActive(stance == Stance.MeleeBaton && !isDead);
                batonVisual.transform.localRotation = Quaternion.identity;
                SpriteRenderer bvSr = batonVisual.GetComponent<SpriteRenderer>();
                if (bvSr != null) bvSr.enabled = false;
            }

            if (smgVisual != null)
            {
                smgVisual.SetActive(stance == Stance.RangedSMG && !isDead);
                smgVisual.transform.localRotation = Quaternion.identity;
                SpriteRenderer svSr = smgVisual.GetComponent<SpriteRenderer>();
                if (svSr != null) svSr.enabled = false;
            }

            bool shieldActive = (stance == Stance.MeleeBaton) && !isShieldBroken && !isGroggy && !isDown && !isBerserk && !isDead;
            if (frontShieldVisual != null)
            {
                frontShieldVisual.SetActive(shieldActive);
                SpriteRenderer fsSr = frontShieldVisual.GetComponent<SpriteRenderer>();
                if (fsSr != null) fsSr.enabled = false;
            }
            if (frontShieldCollider != null)
            {
                frontShieldCollider.enabled = shieldActive;
            }

            UpdateChildDirectionalOffsets();

            if (!immediate)
            {
                Hitbox.SpawnSparkEffect(GetCenterPosition(), stance == Stance.MeleeBaton ? new Color(0.3f, 0.8f, 1f, 1f) : new Color(1f, 0.45f, 0.2f, 1f), 0.65f, 0.14f);
            }
        }

        private void PlayBossAnim(string animName, bool forceRestart = false)
        {
            if (string.IsNullOrEmpty(animName)) return;
            if (!forceRestart && currentAnimName == animName) return;
            currentAnimName = animName;
            if (bossAnimator != null && bossAnimator.runtimeAnimatorController != null && bossAnimator.gameObject.activeInHierarchy)
            {
                bossAnimator.Play(animName, 0, 0f);
            }
        }

        private void UpdateLocomotionAnimation()
        {
            if (isDead || isDown || isBerserk || isGroggy || isActing) return;
            bool moving = Mathf.Abs(currentMoveVx) > 0.15f;
            if (currentStance == Stance.MeleeBaton)
            {
                if (moving) PlayBossAnim(isShieldBroken ? "Boss_Melee_NoShield_Walk" : "Boss_Melee_Walk");
                else PlayBossAnim(isShieldBroken ? "Boss_Melee_NoShield_Idle" : "Boss_Melee_Idle");
            }
            else
            {
                if (moving) PlayBossAnim(isShieldBroken ? "Boss_Ranged_NoShield_Walk" : "Boss_Ranged_Walk");
                else PlayBossAnim(isShieldBroken ? "Boss_Ranged_NoShield_Idle" : "Boss_Ranged_Idle");
            }
        }

        private string GetJumpAnimName()
        {
            if (currentStance == Stance.MeleeBaton) return isShieldBroken ? "Boss_Melee_NoShield_Jump" : "Boss_Melee_Jump";
            return isShieldBroken ? "Boss_Ranged_NoShield_Jump" : "Boss_Ranged_Jump";
        }

        private string GetFallAnimName()
        {
            if (currentStance == Stance.MeleeBaton) return isShieldBroken ? "Boss_Melee_NoShield_Fall" : "Boss_Melee_Fall";
            return isShieldBroken ? "Boss_Ranged_NoShield_Fall" : "Boss_Ranged_Fall";
        }

        private void FacePlayer()
        {
            if (playerTransform == null) return;
            float dx = playerTransform.position.x - transform.position.x;
            if (Mathf.Abs(dx) > 0.05f)
            {
                SetFacing(dx >= 0f ? 1f : -1f);
            }
        }

        public void SetFacing(float dir)
        {
            facingDirection = dir >= 0f ? 1f : -1f;
            UpdateChildDirectionalOffsets();
        }

        private void UpdateChildDirectionalOffsets()
        {
            float sign = facingDirection >= 0f ? 1f : -1f;

            if (bodyRenderer != null && bodyRenderer.transform != transform)
            {
                bodyRenderer.transform.localScale = new Vector3(sign * visualBaseScale, visualBaseScale, 1f);
            }
            else if (bodyRenderer != null)
            {
                bodyRenderer.flipX = (sign < 0f);
            }

            if (visorEyeRenderer != null)
            {
                if (bodyRenderer != null && visorEyeRenderer.transform.parent == bodyRenderer.transform)
                {
                    visorEyeRenderer.transform.localPosition = new Vector3(0f, 0f, -0.01f);
                    visorEyeRenderer.transform.localScale = Vector3.one;
                }
                else
                {
                    visorEyeRenderer.transform.localPosition = new Vector3(sign * 0.32f, 1.70f, -0.05f);
                }
            }

            if (frontShieldVisual != null)
            {
                frontShieldVisual.transform.localPosition = new Vector3(sign * 1.38f, 1.95f, -0.05f);
            }

            if (batonVisual != null)
            {
                batonVisual.transform.localPosition = new Vector3(sign * 1.25f, 2.10f, -0.06f);
            }

            if (smgVisual != null)
            {
                smgVisual.transform.localPosition = new Vector3(sign * 1.35f, 2.15f, -0.06f);
            }

            if (firePoint != null)
            {
                firePoint.localPosition = new Vector3(sign * 1.95f, 2.42f, 0f);
            }

            if (meleeHitboxObject != null)
            {
                meleeHitboxObject.transform.localPosition = new Vector3(sign * 1.90f, 1.75f, 0f);
            }
        }

        private float GetEffectiveMoveSpeed()
        {
            return isShieldBroken ? moveSpeed * phase2SpeedMultiplier : moveSpeed;
        }

        // =====================================================================
        // 근접 태세 (MeleeBaton) AI 및 세부 패턴
        // =====================================================================
        private void UpdateMeleeStanceAI(float horizontalDist, float verticalDist)
        {
            // 상하 고저차 범위 밖(플레이어가 위/아래층에 있음)이면 허공에 근접 패턴을 시전하지 않고 수평 위치만 정렬하며 도약/하강을 대기
            if (!IsPlayerAtMeleeVerticalReach(verticalDist))
            {
                closeRangeTimer = 0f;
                if (horizontalDist > 0.8f)
                {
                    float baseSpeed = GetEffectiveMoveSpeed();
                    float currentSpeed = horizontalDist > 5.0f ? baseSpeed * 1.25f : baseSpeed;
                    MoveHorizontal(facingDirection * currentSpeed);
                }
                else
                {
                    MoveHorizontal(0f);
                }
                return;
            }

            // [HP 6~5: 방패 장착 상태]
            if (!isShieldBroken)
            {
                // 패턴 2 조건: 플레이어가 2.3m 이내에 0.12초 이상 머물 시 근접 방패 밀치기 즉각 발동
                if (horizontalDist <= 2.3f)
                {
                    closeRangeTimer += Time.deltaTime;
                    if (closeRangeTimer >= 0.12f)
                    {
                        closeRangeTimer = 0f;
                        StartAction(Pattern_ShieldPushRoutine());
                        return;
                    }
                }
                else
                {
                    closeRangeTimer = Mathf.Max(0f, closeRangeTimer - Time.deltaTime);
                }

                // 근접 공격 유효 사거리(5.8m 이내) 진입 시 패턴 시전
                if (attackCooldownTimer <= 0f && horizontalDist <= 5.8f)
                {
                    // 초근접(3.5m 이내)에서는 진압봉 휘두르기(패턴 3)와 방패 돌진 & 내려치기(패턴 1) 교차 사용
                    if (horizontalDist <= 3.5f && (meleePatternToggle % 2 == 1))
                    {
                        meleePatternToggle++;
                        StartAction(Pattern_BatonSwingRoutine());
                    }
                    else
                    {
                        meleePatternToggle++;
                        StartAction(Pattern_ShieldChargeAndSlamRoutine());
                    }
                    return;
                }
            }
            // [HP 4~2: 방패 파괴 상태]
            else
            {
                // 공격 유효 사거리(6.0m 이내) 진입 시 패턴 시전
                if (attackCooldownTimer <= 0f && horizontalDist <= 6.0f)
                {
                    if (horizontalDist <= 4.2f && (meleePatternToggle % 2 == 0))
                    {
                        meleePatternToggle++;
                        StartAction(Pattern_DoubleHorizontalSlashRoutine());
                    }
                    else
                    {
                        meleePatternToggle++;
                        StartAction(Pattern_GroundSlamShockwaveRoutine());
                    }
                    return;
                }
            }

            // 기본 추적 이동: 거리가 멀면 적극적으로 플레이어를 향해 다가가며, 5.0m 이상 원거리 시 전력 질주 (2페이즈는 가속)
            if (horizontalDist > 2.2f)
            {
                float baseSpeed = GetEffectiveMoveSpeed();
                float currentSpeed = horizontalDist > 5.0f ? baseSpeed * 1.35f : baseSpeed;
                MoveHorizontal(facingDirection * currentSpeed);
            }
            else
            {
                MoveHorizontal(0f);
            }
        }

        /// <summary>
        /// [HP 6~5 근접 패턴 1] 방패 돌진 & 내려치기: 전방 5.2m 고속 직선 돌진 후 바닥 강타 (전방 피격 판정, 후딜 0.24초)
        /// </summary>
        private IEnumerator Pattern_ShieldChargeAndSlamRoutine()
        {
            isActing = true;
            MoveHorizontal(0f);
            FacePlayer();
            float chargeDir = facingDirection;
            PlayBossAnim(isShieldBroken ? "Boss_ShoulderTackleCharge" : "Boss_ShieldChargeAndSlam", true);

            // 전조 (0.16초)
            FlashBossColor(new Color(0.35f, 0.75f, 1f, 1f));
            yield return WaitCache.ForSeconds(0.16f);
            RestoreBossColors();

            // 전방 5.2m 고속 직선 돌진
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossBoosterDash, 0.96f, 0.95f, 1.05f, 0.08f, respectSlowMoPitch: true);
            float targetDistance = 5.2f;
            float chargeSpeed = 20.0f;
            float traveled = 0f;

            while (traveled < targetDistance)
            {
                if (IsWallAhead(chargeDir, 1.45f))
                {
                    break;
                }

                float step = chargeSpeed * Time.deltaTime;
                MoveHorizontal(chargeDir * chargeSpeed);
                traveled += step;
                yield return null;
            }

            MoveHorizontal(0f);

            // 바닥 강타 (2배 체격에 맞춘 전방 피격 판정 + 바닥 커버 유지)
            if (batonVisual != null)
            {
                batonVisual.transform.localRotation = Quaternion.Euler(0f, 0f, -chargeDir * 65f);
            }

            Vector2 slamCenter = (Vector2)transform.position + new Vector2(chargeDir * 1.65f, 1.25f);
            Hitbox.SpawnSparkEffect((Vector2)transform.position + new Vector2(chargeDir * 1.9f, 0.25f), new Color(1f, 0.75f, 0.2f, 1f), 1.35f, 0.2f);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossDropSlam, 0.94f, 0.98f, 1.06f, 0.08f, respectSlowMoPitch: true);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.26f, 0.16f);

            CheckAndDamagePlayerInBox(slamCenter, new Vector2(2.2f, 2.5f), chargeDir, 1, 5.5f, 0f, false);

            // 후딜 0.24초
            yield return WaitCache.ForSeconds(0.24f);

            if (batonVisual != null) batonVisual.transform.localRotation = Quaternion.identity;
            attackCooldownTimer = 0.15f;
            isActing = false;
            activeActionRoutine = null;
        }

        /// <summary>
        /// [HP 6~5 근접 패턴 2] 근접 방패 밀치기: 2.3m 이내 0.12초 체류 시 전조 0.14초 후 밀침 -> HP 1 감소, 넉백 4m, 0.8초 스턴 (벽 충돌 시 Wall Splat +0.5초)
        /// </summary>
        private IEnumerator Pattern_ShieldPushRoutine()
        {
            isActing = true;
            MoveHorizontal(0f);
            FacePlayer();
            float pushDir = facingDirection;
            PlayBossAnim(isShieldBroken ? "Boss_ShoulderTacklePush" : "Boss_ShieldPush", true);

            // 전조 0.14초
            FlashBossColor(new Color(1f, 0.88f, 0.2f, 1f));
            yield return WaitCache.ForSeconds(0.14f);
            RestoreBossColors();

            // 방패 강하게 밀침 연출
            if (frontShieldVisual != null)
            {
                frontShieldVisual.transform.localPosition = new Vector3(pushDir * 1.75f, 1.95f, -0.05f);
            }

            Vector2 bashCenter = (Vector2)transform.position + new Vector2(pushDir * 1.75f, 1.55f);
            Hitbox.SpawnSparkEffect(bashCenter, new Color(0.3f, 0.85f, 1f, 1f), 1.4f, 0.2f);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossShockwaveBeam, 0.94f, 0.94f, 1.04f, 0.08f, respectSlowMoPitch: true);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.3f, 0.16f);

            // 플레이어 피격 판정: HP 1 감소, 넉백 4m (force ~10.0f), 0.8초 스턴 + 벽 충돌 시 Wall Splat 0.5초 추가
            CheckAndDamagePlayerInBox(bashCenter, new Vector2(2.8f, 3.0f), pushDir, 1, 10.0f, 0.8f, true);

            yield return WaitCache.ForSeconds(0.10f);
            UpdateChildDirectionalOffsets();

            yield return WaitCache.ForSeconds(0.12f);
            attackCooldownTimer = 0.15f;
            isActing = false;
            activeActionRoutine = null;
        }

        /// <summary>
        /// [HP 6~5 근접 패턴 3] 진압봉 휘두르기: 전방 스텝과 함께 휘둘러 플레이어 공격과 맞물릴 시 Clash 발동 및 플레이어 역경직 0.6초 부여
        /// </summary>
        private IEnumerator Pattern_BatonSwingRoutine()
        {
            isActing = true;
            MoveHorizontal(0f);
            FacePlayer();
            float swingDir = facingDirection;
            PlayBossAnim("Boss_BatonSwing", true);

            // 선딜레이 (0.13초)
            if (batonVisual != null)
            {
                batonVisual.transform.localRotation = Quaternion.Euler(0f, 0f, swingDir * 45f);
            }
            yield return WaitCache.ForSeconds(0.13f);

            // 휘두르기 판정 (전진 스텝 + MeleeHitbox 활성화 -> 플레이어 평타와 충돌 시 Hitbox.ExecuteClash -> HandleMeleeClash 호출)
            if (batonVisual != null)
            {
                batonVisual.transform.localRotation = Quaternion.Euler(0f, 0f, -swingDir * 70f);
            }
            if (!IsWallAhead(swingDir, 1.35f))
            {
                MoveHorizontal(swingDir * 8.5f);
            }

            if (meleeHitboxObject != null)
            {
                if (meleeHitbox != null)
                {
                    meleeHitbox.Configure(OwnerType.Enemy, AttackType.Melee, 6.5f, transform);
                    meleeHitbox.ResetHitRegistry();
                }
                UpdateChildDirectionalOffsets();
                meleeHitboxObject.SetActive(true);
                CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossHeavySlash, 0.95f, 0.92f, 1.02f, 0.05f, respectSlowMoPitch: true);
            }

            yield return WaitCache.ForSeconds(0.16f);
            MoveHorizontal(0f);

            if (meleeHitboxObject != null)
            {
                meleeHitboxObject.SetActive(false);
            }
            if (batonVisual != null)
            {
                batonVisual.transform.localRotation = Quaternion.identity;
            }

            yield return WaitCache.ForSeconds(0.16f);
            attackCooldownTimer = 0.14f;
            isActing = false;
            activeActionRoutine = null;
        }

        private void HandleMeleeClash(Hitbox peerHitbox, Vector2 clashPoint)
        {
            // 진압봉 휘두르기 중 플레이어 공격과 맞물릴 시 Clash 발동 -> 플레이어에게 역경직 0.6초 부여
            FindPlayerIfNeeded();
            if (playerMovement != null)
            {
                playerMovement.ApplyStun(0.6f, false);
            }
            if (playerKnockback != null)
            {
                playerKnockback.ApplyKnockback(new Vector2(facingDirection, 0.2f), 5.5f, 0.2f);
            }
            Debug.Log("[BossSecurityRobot] 진압봉 휘두르기 CLASH 발동! 플레이어 역경직 0.6초 부여.");
        }

        /// <summary>
        /// [HP 4~2 근접 패턴 1] 양손 2연속 횡베기: 1타 좌->우 고속 전진 횡베기 -> 0.07초 후 2타 전진 올려베기 -> 후딜 0.18초
        /// </summary>
        private IEnumerator Pattern_DoubleHorizontalSlashRoutine()
        {
            isActing = true;
            MoveHorizontal(0f);
            FacePlayer();
            float slashDir = facingDirection;
            PlayBossAnim("Boss_DoubleHorizontalSlash", true);

            // 선딜 (0.11초)
            if (batonVisual != null) batonVisual.transform.localRotation = Quaternion.Euler(0f, 0f, slashDir * 55f);
            yield return WaitCache.ForSeconds(0.11f);

            // 1타: 좌->우 횡베기 (고속 전진 스텝)
            if (batonVisual != null) batonVisual.transform.localRotation = Quaternion.Euler(0f, 0f, -slashDir * 75f);
            MoveHorizontal(slashDir * 12.5f);
            Vector2 hit1Center = (Vector2)transform.position + new Vector2(slashDir * 1.65f, 1.5f);
            Hitbox.SpawnSparkEffect(hit1Center + new Vector2(slashDir * 0.6f, 0.2f), new Color(1f, 0.4f, 0.2f, 1f), 1.0f, 0.14f);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossHeavySlash, 0.95f, 0.95f, 1.04f, 0.04f, respectSlowMoPitch: true);
            CheckAndDamagePlayerInBox(hit1Center, new Vector2(2.6f, 2.6f), slashDir, 1, 5.5f, 0f, false);

            // 0.07초 대기
            yield return WaitCache.ForSeconds(0.07f);
            MoveHorizontal(0f);

            // 2타: 올려베기 (전진 추격)
            FacePlayer();
            slashDir = facingDirection;
            if (batonVisual != null) batonVisual.transform.localRotation = Quaternion.Euler(0f, 0f, slashDir * 85f);
            MoveHorizontal(slashDir * 11.0f);
            Vector2 hit2Center = (Vector2)transform.position + new Vector2(slashDir * 1.85f, 1.75f);
            Hitbox.SpawnSparkEffect(hit2Center + new Vector2(slashDir * 0.7f, 0.4f), new Color(1f, 0.65f, 0.2f, 1f), 1.15f, 0.16f);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossHeavySlash, 0.98f, 1.02f, 1.10f, 0.04f, respectSlowMoPitch: true);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.22f, 0.14f);
            CheckAndDamagePlayerInBox(hit2Center, new Vector2(3.0f, 3.0f), slashDir, 1, 6.5f, 0f, false);
            yield return WaitCache.ForSeconds(0.10f);
            MoveHorizontal(0f);

            // 후딜 0.18초
            yield return WaitCache.ForSeconds(0.18f);

            if (batonVisual != null) batonVisual.transform.localRotation = Quaternion.identity;
            attackCooldownTimer = 0.12f;
            isActing = false;
            activeActionRoutine = null;
        }

        /// <summary>
        /// [HP 4~2 근접 패턴 2] 지면 강타 충격파: 빠른 도약 후 바닥 찍기 -> 좌우 바닥을 타고 진행하는 초고속 충격파 발사
        /// </summary>
        private IEnumerator Pattern_GroundSlamShockwaveRoutine()
        {
            isActing = true;
            MoveHorizontal(0f);
            FacePlayer();
            PlayBossAnim("Boss_GroundSlamShockwave", true);

            // 제자리 점프
            if (rb != null)
            {
                rb.linearVelocity = new Vector2(0f, 12.0f);
            }
            yield return WaitCache.ForSeconds(0.15f);

            // 바닥 강하게 찍기
            if (rb != null)
            {
                rb.linearVelocity = new Vector2(0f, -28.0f);
            }
            yield return WaitCache.ForSeconds(0.10f);
            MoveHorizontal(0f);

            Vector2 slamFloorPos = new Vector2(transform.position.x, transform.position.y);
            Hitbox.SpawnSparkEffect(slamFloorPos + Vector2.up * 0.35f, new Color(0.25f, 0.9f, 1f, 1f), 1.8f, 0.24f);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossDropSlam, 1.0f, 0.90f, 0.98f, 0.08f, respectSlowMoPitch: true);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossShockwaveBeam, 0.90f, 0.96f, 1.04f, 0.08f, respectSlowMoPitch: true);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.32f, 0.18f);

            // 좌/우 양방향 지면 충격파 투사체 생성 (속도 14.5f, 수명 1.2초)
            SpawnShockwave(slamFloorPos + new Vector2(-1.35f, 0f), -1f);
            SpawnShockwave(slamFloorPos + new Vector2(1.35f, 0f), 1f);
            OnBossGroundSlamGlobal?.Invoke(slamFloorPos);

            yield return WaitCache.ForSeconds(0.22f);
            attackCooldownTimer = 0.14f;
            isActing = false;
            activeActionRoutine = null;
        }

        private void SpawnShockwave(Vector2 pos, float dirX)
        {
            BossShockwave.Spawn(shockwavePrefab, pos, dirX, 14.5f, 1.2f);
        }

        // =====================================================================
        // 원거리 태세 (RangedSMG) AI 및 세부 패턴
        // =====================================================================
        private void UpdateRangedStanceAI(float horizontalDist)
        {
            // [HP 6~5: 안정 사격 및 거리 유지]
            if (!isShieldBroken)
            {
                // 거리 유지 기동: 플레이어가 3.4m 이내로 접근 시 등 뒤 부스터로 4m 백점프하며 공중 3발 부채꼴 살포
                if (horizontalDist <= 3.4f)
                {
                    StartAction(Pattern_BackjumpSpreadShotRoutine());
                    return;
                }

                // 사격 유효 거리(약 18.0m) 이내 진입 시 3점사 조준 사격 실행
                if (attackCooldownTimer <= 0f && horizontalDist <= 18.0f)
                {
                    StartAction(Pattern_ThreeBurstLaserShotRoutine());
                    return;
                }
            }
            // [HP 4~2: 총열 과열 폭주 & 냉각 딜타임]
            else
            {
                // 거리 유지 실패: 플레이어가 2.9m 이내 근접 시 백점프 시도하나 부스터 스파크와 함께 제자리 기우뚱 비틀거림
                if (horizontalDist <= 2.9f)
                {
                    StartAction(Pattern_FailedBackjumpStumbleRoutine());
                    return;
                }

                // 6연발 과열 난사 & 강제 냉각
                if (attackCooldownTimer <= 0f && horizontalDist <= 18.5f)
                {
                    StartAction(Pattern_OverheatSixBurstAndCoolRoutine());
                    return;
                }
            }

            // 원거리 사정거리 유지 이동:
            // 플레이어가 6.8m보다 멀리 있으면 빠르게 다가가고, 4.0m 미만 근접 시(1페이즈) 거리 조절 보폭으로 움직임
            float baseSpeed = GetEffectiveMoveSpeed();
            if (horizontalDist > 6.8f)
            {
                MoveHorizontal(facingDirection * (baseSpeed * 1.20f));
            }
            else if (!isShieldBroken && horizontalDist < 4.0f && !IsWallAhead(-facingDirection, 1.0f))
            {
                MoveHorizontal(-facingDirection * (baseSpeed * 0.72f));
            }
            else
            {
                MoveHorizontal(0f);
            }
        }

        /// <summary>
        /// [HP 6~5 원거리 거리 유지 기동] 3.4m 이내 접근 시 등 뒤 부스터로 4m 고속 백점프하며 공중에서 탄환 3발 부채꼴 살포
        /// </summary>
        private IEnumerator Pattern_BackjumpSpreadShotRoutine()
        {
            isActing = true;
            FacePlayer();
            float retreatDir = -facingDirection;
            PlayBossAnim("Boss_BackjumpSpreadShot", true);

            // 등 뒤 부스터 점화 이펙트
            Vector2 boosterPos = GetCenterPosition() + new Vector2(-facingDirection * 0.55f, 0.1f);
            Hitbox.SpawnSparkEffect(boosterPos, new Color(0.2f, 0.85f, 1f, 1f), 0.85f, 0.18f);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossBoosterDash, 0.90f, 1.00f, 1.10f, 0.08f, respectSlowMoPitch: true);

            // 4m 고속 백점프 (약 0.20초 체공)
            float jumpDuration = 0.20f;
            float backSpeed = 4.0f / jumpDuration;
            if (rb != null)
            {
                rb.linearVelocity = new Vector2(retreatDir * backSpeed, 7.6f);
            }

            yield return WaitCache.ForSeconds(0.09f);

            // 공중에서 플레이어 방향으로 탄환 3발 부채꼴 살포 (-14도, 0도, +14도)
            FacePlayer();
            Vector2 fireOrigin = GetFireOrigin();
            Vector2 toPlayer = GetAimDirectionToPlayer(fireOrigin);
            float baseAngle = Mathf.Atan2(toPlayer.y, toPlayer.x) * Mathf.Rad2Deg;

            float[] spreadAngles = { -14f, 0f, 14f };
            for (int i = 0; i < spreadAngles.Length; i++)
            {
                float rad = (baseAngle + spreadAngles[i]) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)).normalized;
                FireBullet(fireOrigin, dir, 16.5f);
            }

            yield return WaitCache.ForSeconds(0.12f);
            MoveHorizontal(0f);

            yield return WaitCache.ForSeconds(0.08f);
            attackCooldownTimer = 0.16f;
            isActing = false;
            activeActionRoutine = null;
        }

        /// <summary>
        /// [HP 6~5 원거리 패턴 1] 3점사 조준 사격: 붉은색 LineRenderer 조준 레이저 0.18초 표시 후 0.055초 간격 3발 고속 직선 발사
        /// </summary>
        private IEnumerator Pattern_ThreeBurstLaserShotRoutine()
        {
            isActing = true;
            MoveHorizontal(0f);
            FacePlayer();
            PlayBossAnim("Boss_ThreeBurstLaserShot", true);

            // 0.18초간 붉은색 조준 레이저 표시
            SetLaserSightActive(true);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.EnemyLaserBeep, 0.92f, 0.96f, 1.04f, 0.08f, respectSlowMoPitch: true);
            float aimTimer = 0.18f;
            Vector2 lockedAimDir = new Vector2(facingDirection, 0f);

            while (aimTimer > 0f)
            {
                FacePlayer();
                Vector2 origin = GetFireOrigin();
                lockedAimDir = GetAimDirectionToPlayer(origin);
                UpdateLaserSightPositions(origin, origin + lockedAimDir * 22f);
                aimTimer -= Time.deltaTime;
                yield return null;
            }

            SetLaserSightActive(false);

            // 0.055초 간격으로 좌(상단)/우(하단)/좌(상단) 양손 SMG 교차 3발 고속 발사 (플레이어 평타로 반사 가능)
            float[] barrelOffsetsY = { 0.20f, -0.16f, 0.20f };
            for (int i = 0; i < 3; i++)
            {
                Vector2 origin = GetFireOrigin() + new Vector2(0f, barrelOffsetsY[i]);
                FireBullet(origin, lockedAimDir, 17.5f, Projectile.BulletVisualStyle.BossLaserBolt);
                yield return WaitCache.ForSeconds(0.055f);
            }

            yield return WaitCache.ForSeconds(0.16f);
            attackCooldownTimer = 0.18f;
            isActing = false;
            activeActionRoutine = null;
        }

        /// <summary>
        /// [HP 4~2 원거리 거리 유지 실패] 2.9m 이내 근접 시 백점프 시도하나 부스터 스파크와 함께 제자리에서 기우뚱 비틀거리며 패닉 오발 사격
        /// </summary>
        private IEnumerator Pattern_FailedBackjumpStumbleRoutine()
        {
            isActing = true;
            MoveHorizontal(0f);
            FacePlayer();
            PlayBossAnim("Boss_FailedBackjumpStumble", true);

            // 부스터 오작동 스파크
            Vector2 boosterPos = GetCenterPosition() + new Vector2(-facingDirection * 0.55f, 0.1f);
            Hitbox.SpawnSparkEffect(boosterPos, new Color(1f, 0.65f, 0.15f, 1f), 0.9f, 0.2f);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossStumble, 0.95f, 0.94f, 1.04f, 0.1f, respectSlowMoPitch: true);

            // 제자리에서 0.32초간 기우뚱 비틀거리며 양손 SMG 패닉 오발 사격 3발 발사!
            float stumbleDuration = 0.32f;
            float elapsed = 0f;
            int panicShotsFired = 0;
            float[] panicShotTimes = { 0.06f, 0.15f, 0.24f };
            float[] panicAnglesDeg = { 12f, -15f, 18f };

            while (elapsed < stumbleDuration)
            {
                MoveHorizontal(0f);
                if (panicShotsFired < panicShotTimes.Length && elapsed >= panicShotTimes[panicShotsFired])
                {
                    float barrelDy = (panicShotsFired % 2 == 0) ? 0.18f : -0.16f;
                    Vector2 origin = GetFireOrigin() + new Vector2(0f, barrelDy);
                    Vector2 baseDir = GetAimDirectionToPlayer(origin);
                    float baseAng = Mathf.Atan2(baseDir.y, baseDir.x) * Mathf.Rad2Deg;
                    float rad = (baseAng + panicAnglesDeg[panicShotsFired]) * Mathf.Deg2Rad;
                    Vector2 panicDir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)).normalized;
                    FireBullet(origin, panicDir, 15.5f, Projectile.BulletVisualStyle.SMG);
                    panicShotsFired++;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }

            transform.rotation = Quaternion.identity;
            attackCooldownTimer = 0.12f;
            isActing = false;
            activeActionRoutine = null;
        }

        /// <summary>
        /// [HP 4~2 원거리 패턴 1] 6연발 과열 난사 & 강제 냉각: 양손 총열 동시 6연속 고속 발사 -> 증기/연기와 함께 0.55초 냉각
        /// </summary>
        private IEnumerator Pattern_OverheatSixBurstAndCoolRoutine()
        {
            isActing = true;
            MoveHorizontal(0f);
            FacePlayer();
            PlayBossAnim("Boss_OverheatSixBurstAndCool", true);

            // 총열 붉은 점멸 (0.15초)
            for (int i = 0; i < 3; i++)
            {
                yield return WaitCache.ForSeconds(0.05f);
            }

            FacePlayer();
            Vector2 baseAimDir = GetAimDirectionToPlayer(GetFireOrigin());

            // 0.04초 간격 초고속 6연발: 매 연사마다 양쪽(상/하단) 총열에서 동시에 사격!
            for (int i = 0; i < 6; i++)
            {
                Vector2 baseOrigin = GetFireOrigin();
                float baseDeg = Mathf.Atan2(baseAimDir.y, baseAimDir.x) * Mathf.Rad2Deg;

                // 상단(왼팔) & 하단(오른팔) 총구 동시 발사
                float upperRad = (baseDeg + Random.Range(-2.5f, 3.5f)) * Mathf.Deg2Rad;
                float lowerRad = (baseDeg + Random.Range(-3.5f, 2.5f)) * Mathf.Deg2Rad;
                Vector2 upperDir = new Vector2(Mathf.Cos(upperRad), Mathf.Sin(upperRad)).normalized;
                Vector2 lowerDir = new Vector2(Mathf.Cos(lowerRad), Mathf.Sin(lowerRad)).normalized;

                FireBullet(baseOrigin + new Vector2(0f, 0.28f), upperDir, 18.5f, Projectile.BulletVisualStyle.BossLaserBolt);
                FireBullet(baseOrigin + new Vector2(0f, -0.24f), lowerDir, 18.5f, Projectile.BulletVisualStyle.BossLaserBolt);
                yield return WaitCache.ForSeconds(0.04f);
            }

            // 발사 직후 증기/연기 파티클과 함께 제자리에 0.55초간 정지 (냉각 딜타임 단축)
            MoveHorizontal(0f);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossOverheatVent, 0.94f, 0.95f, 1.04f, 0.15f, respectSlowMoPitch: true);

            float coolDuration = 0.55f;
            float coolElapsed = 0f;
            float nextSteamTime = 0f;

            Debug.Log("[BossSecurityRobot] 총열 과열! 0.55초간 강제 냉각 딜타임 진입.");
            while (coolElapsed < coolDuration)
            {
                MoveHorizontal(0f);
                if (coolElapsed >= nextSteamTime)
                {
                    nextSteamTime += 0.18f;
                    SpawnSteamSmokePuff(GetFireOrigin() + Vector2.up * 0.15f);
                }
                coolElapsed += Time.deltaTime;
                yield return null;
            }

            attackCooldownTimer = 0.14f;
            isActing = false;
            activeActionRoutine = null;
        }

        // =====================================================================
        // 피격 판정 (TakeHit / TakeDamage), 방패 파괴(HP 4), 최후의 발악(HP 1)
        // =====================================================================
        public void TakeDamage(HitInfo hitInfo)
        {
            TakeHit(hitInfo);
        }

        public void TakeHit()
        {
            HitInfo defaultHit = new HitInfo
            {
                Attacker = OwnerType.Player,
                AttackType = AttackType.Melee,
                HitDirection = new Vector2(-facingDirection, 0f),
                KnockbackForce = 5f,
                HitPoint = GetCenterPosition()
            };
            TakeHit(defaultHit);
        }

        public void TakeHit(HitInfo hitInfo)
        {
            if (isDead) return;

            // 1. 최종 처형 (3초 Down 상태에서 플레이어의 평타/돌진베기/반사탄 1회 적중 시)
            if (isDown)
            {
                ExecuteFinalDeath(hitInfo);
                return;
            }

            // 무적 상태이거나 최후의 발악 진행 중에는 피격 무시
            if (isInvulnerable || isBerserk)
            {
                return;
            }

            FindPlayerIfNeeded();

            // 2. [HP 6~5 근접 태세] 정면 방패 가드 판정 (과부하 상태 공격이면 방패는 유지한 채 가드를 뚫고 대미지 적용)
            if (IsFrontShieldActive && !hitInfo.IgnoresGuard)
            {
                if (hitInfo.AttackType == AttackType.Melee)
                {
                    Vector2 attackOrigin = hitInfo.HitPoint;
                    if (playerTransform != null)
                    {
                        attackOrigin = (Vector2)playerTransform.position + Vector2.up * 0.65f;
                    }

                    if (IsAttackInFrontShieldArc(attackOrigin, hitInfo.HitDirection))
                    {
                        HandleFrontShieldMeleeBlocked();
                        return;
                    }
                }
                else if (hitInfo.AttackType == AttackType.Projectile && hitInfo.Attacker == OwnerType.Player)
                {
                    // 플레이어가 튕겨낸(반사) 탄환: 기관총 태세에서 반사한 탄이 도달하기 전에 근접 태세(방패)로 전환했다면 방패가 막아냄
                    if (IsProjectileBlockedByFrontShield(hitInfo))
                    {
                        HandleFrontShieldProjectileBlocked(hitInfo);
                        return;
                    }
                }
            }

            // 3. 유효 타격 적용: 일반 공격 1 감소, 과부하 상태 공격 2 감소
            int hpLoss = hitInfo.IsOverload ? 2 : 1;
            currentHP = Mathf.Max(1, currentHP - hpLoss);
            if (hitInfo.Attacker == OwnerType.Player) Hitbox.NotifyPlayerHitEnemy();
            ApplyPhaseVisuals();
            Vector2 impactPos = hitInfo.HitPoint != Vector2.zero ? hitInfo.HitPoint : GetCenterPosition();
            if (hitInfo.IsOverload)
            {
                CombatImpactFeedback.PlayBossOverloadHitImpact(impactPos, hitInfo.HitDirection);
            }
            else
            {
                Hitbox.SpawnSparkEffect(impactPos, new Color(1f, 0.25f, 0.25f, 1f), 0.85f, 0.16f);
                if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.05f, 0.03f);
                if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.18f, 0.1f);
            }

            Debug.Log($"[BossSecurityRobot] 유효 타격 적중! (-{hpLoss}{(hitInfo.IsOverload ? " OVERLOAD" : "")}) 잔여 체력(Hit-Count): {currentHP}/{maxHP}");

            // 4. 체력 1 도달 순간: 모든 코루틴 중단 후 현재 태세에 맞춰 BerserkRoutine() 강제 진입
            if (currentHP <= 1)
            {
                currentHP = 1;
                if (!isShieldBroken)
                {
                    isShieldBroken = true;
                    OnBossShieldBrokenGlobal?.Invoke();
                }
                StopAllCoroutines();
                CleanupActionStates();
                StartCoroutine(BerserkRoutine());
                return;
            }

            // 5. 체력 4 도달 순간: BreakShield() 호출 -> 방패 비활성화 + 파란 금속 파편 분출 + 0.65초 쇼크 경직(Groggy)
            if (currentHP <= 4 && !isShieldBroken)
            {
                BreakShield();
            }

            // 6. 피격 무적 (기본 1.35초, 빨간색 점멸 - 한 번의 후딜에 연속 다단히트 방지)
            float invulnDuration = Mathf.Max(1.35f, hitInvulnerabilityDuration);
            if (invulnerabilityRoutine != null)
            {
                StopCoroutine(invulnerabilityRoutine);
            }
            invulnerabilityRoutine = StartCoroutine(InvulnerabilityRoutine(invulnDuration));
        }

        private void HandleFrontShieldMeleeBlocked()
        {
            Vector2 shieldPos = frontShieldVisual != null ? (Vector2)frontShieldVisual.transform.position : GetCenterPosition() + new Vector2(facingDirection * 0.75f, 0f);
            Hitbox.SpawnSparkEffect(shieldPos, new Color(1f, 0.92f, 0.2f, 1f), 0.85f, 0.16f);

            if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.07f, 0.02f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.22f, 0.12f);

            if (playerTransform != null)
            {
                PlayerAttack pAtk = playerTransform.GetComponent<PlayerAttack>();
                if (pAtk != null) pAtk.CancelCurrentAttackState();

                if (playerKnockback != null)
                {
                    playerKnockback.ApplyKnockback(new Vector2(facingDirection, 0.18f), 4.5f, 0.16f);
                }
            }

            Debug.Log("[BossSecurityRobot] 정면 방패 가드(Clash) 성공! 평타 무효화.");
        }

        /// <summary>
        /// 반사탄이 정면 방패 아크(전방 ±45도)로 진입했는지 판정합니다.
        /// 탄환의 진행 방향 역방향(발사 측)과 실제 접촉 지점 중 하나라도 방패 아크 안이면 방어로 인정합니다.
        /// </summary>
        private bool IsProjectileBlockedByFrontShield(HitInfo hitInfo)
        {
            if (!IsFrontShieldActive) return false;

            Vector2 center = GetCenterPosition();
            Vector2 dir = hitInfo.HitDirection;
            if (dir.sqrMagnitude > 0.0001f)
            {
                Vector2 fromSource = center - dir.normalized;
                if (IsAttackInFrontShieldArc(fromSource, dir)) return true;
            }

            if (hitInfo.HitPoint != Vector2.zero && IsAttackInFrontShieldArc(hitInfo.HitPoint, dir))
            {
                return true;
            }

            return false;
        }

        private void HandleFrontShieldProjectileBlocked(HitInfo hitInfo)
        {
            Vector2 shieldPos = frontShieldVisual != null
                ? (Vector2)frontShieldVisual.transform.position
                : GetCenterPosition() + new Vector2(facingDirection * 0.75f, 0f);
            Vector2 sparkPos = hitInfo.HitPoint != Vector2.zero ? Vector2.Lerp(hitInfo.HitPoint, shieldPos, 0.5f) : shieldPos;

            Hitbox.SpawnSparkEffect(sparkPos, new Color(1f, 0.92f, 0.2f, 1f), 0.75f, 0.15f);
            Hitbox.SpawnSparkEffect(sparkPos, new Color(0.3f, 0.85f, 1f, 1f), 0.5f, 0.12f);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.ShieldBlock, 0.90f, 0.96f, 1.08f, 0.04f, respectSlowMoPitch: false);

            if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.04f, 0.02f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.16f, 0.10f);

            Debug.Log("[BossSecurityRobot] 정면 방패 가드 성공! 플레이어가 반사한 탄환 무효화.");
        }

        /// <summary>
        /// 정면 돌진 베기(Dash-Slash)가 보스의 방패에 막혔을 때 호출: 단단한 물체 판정 (플레이어 1.5초 스턴 적용)
        /// </summary>
        public void NotifyDashSlashBlockedByBossShield(Vector2 impactPoint)
        {
            Hitbox.SpawnSparkEffect(impactPoint, new Color(0.3f, 0.85f, 1f, 1f), 1.0f, 0.2f);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.ShieldBlock, 0.98f, 0.90f, 0.98f, 0.04f, respectSlowMoPitch: false);
            if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.08f, 0.02f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.28f, 0.16f);

            Debug.Log("[BossSecurityRobot] 정면 돌진 베기 방패 충돌! 방패 방어 -> 플레이어 반동 튕겨남 및 감속 후딜레이 적용.");
        }

        /// <summary>
        /// 체력 4 도달 시 방패 파괴 연출 및 1.0초 쇼크 경직(Groggy)
        /// </summary>
        public void BreakShield()
        {
            if (isShieldBroken) return;
            isShieldBroken = true;

            if (frontShieldCollider != null) frontShieldCollider.enabled = false;
            if (frontShieldVisual != null) frontShieldVisual.SetActive(false);

            // 진행 중이던 공격 중단
            if (activeActionRoutine != null)
            {
                StopCoroutine(activeActionRoutine);
                activeActionRoutine = null;
            }
            CleanupActionStates();
            ApplyPhaseVisuals(true);

            // 파란 금속 파편 분출 (2D 물리 파편)
            SpawnBlueShieldDebris();
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.ShieldBreak, 1.0f, 0.92f, 1.0f, 0.05f, respectSlowMoPitch: false);
            OnBossShieldBrokenGlobal?.Invoke();

            if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.1f, 0.02f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.32f, 0.2f);

            Debug.Log("<color=#33CCFF>[BossSecurityRobot] ★ HP 4 도달: 방패 파괴(BreakShield)! 파란 금속 파편 분출 및 0.65초 쇼크 경직 ★</color>");

            activeActionRoutine = StartCoroutine(ShieldBreakGroggyRoutine(0.65f));
        }

        private IEnumerator ShieldBreakGroggyRoutine(float duration)
        {
            isGroggy = true;
            isActing = false;
            MoveHorizontal(0f);
            PlayBossAnim("Boss_ShieldBreakGroggy", true);

            float elapsed = 0f;
            while (elapsed < duration)
            {
                MoveHorizontal(0f);
                elapsed += Time.deltaTime;
                yield return null;
            }

            isGroggy = false;
            activeActionRoutine = null;
        }

        private IEnumerator InvulnerabilityRoutine(float duration)
        {
            isInvulnerable = true;
            float elapsed = 0f;
            float blinkInterval = 0.08f;
            bool redOn = false;

            while (elapsed < duration)
            {
                redOn = !redOn;
                if (redOn)
                {
                    FlashBossColor(new Color(1f, 0.2f, 0.2f, 1f));
                }
                else
                {
                    RestoreBossColors();
                }

                yield return WaitCache.ForSeconds(blinkInterval);
                elapsed += blinkInterval;
            }

            RestoreBossColors();
            isInvulnerable = false;
            invulnerabilityRoutine = null;
        }

        // =====================================================================
        // 최후의 발악 패턴 (HP 1 도달 시 BerserkRoutine) 및 3초 Down / 최종 처형
        // =====================================================================
        private const float DefaultBossGravityScale = 3.5f;
        private readonly List<Collider2D> berserkIgnoredPlatforms = new List<Collider2D>();
        private GameObject activeThrownBaton;

        private IEnumerator BerserkRoutine()
        {
            isBerserk = true;
            isInvulnerable = true;
            isGroggy = false;
            isDown = false;
            isActing = true;
            MoveHorizontal(0f);
            SetLaserSightActive(false);

            // 방패 비활성화 보장
            if (frontShieldCollider != null) frontShieldCollider.enabled = false;
            if (frontShieldVisual != null) frontShieldVisual.SetActive(false);
            ApplyPhaseVisuals(true);

            Debug.Log($"<color=#FF3333>[BossSecurityRobot] ★★★ HP 1 도달: 최후의 발악(BerserkRoutine - {currentStance}) 돌입! (보스 무적 & 경보 발령) ★★★</color>");

            // 경보 점멸 연출 (0.30초)
            for (int i = 0; i < 3; i++)
            {
                FlashBossColor(new Color(1f, 0.15f, 0.15f, 1f));
                Hitbox.SpawnSparkEffect(GetCenterPosition() + Vector2.up * 0.9f, new Color(1f, 0.2f, 0.1f, 1f), 0.75f, 0.12f);
                yield return WaitCache.ForSeconds(0.05f);
                RestoreBossColors();
                yield return WaitCache.ForSeconds(0.05f);
            }

            if (currentStance == Stance.MeleeBaton)
            {
                yield return StartCoroutine(Berserk_MeleeBatonRoutine());
            }
            else
            {
                yield return StartCoroutine(Berserk_RangedSMGRoutine());
            }

            // 공통 4) 3초간 완전 무방비 다운(Down) 상태 전환 (처형 대기)
            isBerserk = false;
            isDown = true;
            isInvulnerable = false;
            isActing = false;
            SetLaserSightActive(false);
            SetBerserkPlatformsIgnored(false);
            RestoreTemporaryIgnoredPlatforms();
            if (rb != null) rb.gravityScale = DefaultBossGravityScale;
            MoveHorizontal(0f);
            transform.rotation = Quaternion.identity;
            PlayBossAnim(currentStance == Stance.RangedSMG ? "Boss_Ranged_Down" : "Boss_Down", true);

            if (visorEyeRenderer != null)
            {
                visorEyeRenderer.color = ColorVisorOffline;
            }
            UpdateCachedBaseColors();

            Debug.Log("<color=#FFCC00>[BossSecurityRobot] ★ 발악 종료 -> 3.0초 무방비 다운(Down) 상태 진입! (1타 적중 시 최종 처형) ★</color>");

            float downTimer = 0f;
            float smokeTimer = 0f;
            while (isDown && !isDead)
            {
                MoveHorizontal(0f);
                downTimer += Time.deltaTime;
                smokeTimer += Time.deltaTime;

                if (smokeTimer >= 0.3f)
                {
                    smokeTimer = 0f;
                    SpawnSteamSmokePuff(GetCenterPosition() + Vector2.up * 0.3f);
                }

                // 만약 3초 동안 플레이어가 처형하지 않으면 기립 후 다시 발악 대기 (안전 처리)
                if (downTimer >= 3.0f)
                {
                    Debug.Log("[BossSecurityRobot] 다운 시간 3초 경과! 보스가 재기동합니다.");
                    transform.rotation = Quaternion.identity;
                    if (batonVisual != null)
                    {
                        batonVisual.SetActive(currentStance == Stance.MeleeBaton);
                        batonVisual.transform.localRotation = Quaternion.identity;
                    }
                    if (smgVisual != null)
                    {
                        smgVisual.SetActive(currentStance == Stance.RangedSMG);
                        smgVisual.transform.localRotation = Quaternion.identity;
                    }
                    isDown = false;
                    isBerserk = false;
                    currentHP = 1;
                    attackCooldownTimer = 0.5f;
                    activeActionRoutine = null;
                    ApplyPhaseVisuals(true);
                    yield break;
                }

                yield return null;
            }
        }

        private IEnumerator Berserk_MeleeBatonRoutine()
        {
            float floorY = spawnPosition.y;
            float maxBodyY = spawnPosition.y + 9.6f;
            float rushSpeed = 26.0f;

            // 1) 플레이어 위치를 향한 3회 초고속 돌진 (대각선 상단 돌진 포함, 돌진 간 텀 단축)
            for (int chargeIdx = 0; chargeIdx < 3; chargeIdx++)
            {
                PlayBossAnim("Boss_Berserk_MeleeRush", true);
                if (rb != null)
                {
                    rb.gravityScale = 0f;
                    rb.linearVelocity = Vector2.zero;
                }

                // 돌진 간 조준 텀 & 전조 (1타: 0.14초, 2~3타: 0.18초)
                float pauseDuration = chargeIdx == 0 ? 0.14f : 0.18f;
                float telegraphHalf = pauseDuration * 0.65f;
                float pauseElapsed = 0f;
                bool flashed = false;

                while (pauseElapsed < pauseDuration)
                {
                    pauseElapsed += Time.deltaTime;
                    if (pauseElapsed <= telegraphHalf)
                    {
                        FacePlayer();
                    }
                    else if (!flashed)
                    {
                        flashed = true;
                        FlashBossColor(new Color(1f, 0.45f, 0.15f, 1f));
                        Hitbox.SpawnSparkEffect(GetCenterPosition() + new Vector2(facingDirection * 0.45f, 0.2f), new Color(1f, 0.5f, 0.15f, 1f), 0.75f, 0.12f);
                    }

                    if (batonVisual != null)
                    {
                        batonVisual.transform.localRotation = Quaternion.Euler(0f, 0f, facingDirection * 55f);
                    }
                    yield return null;
                }

                RestoreBossColors();
                FindPlayerIfNeeded();

                Vector2 targetPos = GetPlayerCenterPosition();
                targetPos.x = Mathf.Clamp(targetPos.x, arenaMinX + 0.4f, arenaMaxX - 0.4f);
                targetPos.y = Mathf.Clamp(targetPos.y, floorY + 1.1f, maxBodyY + 1.1f);

                Vector2 startCenter = GetCenterPosition();
                Vector2 toTarget = targetPos - startCenter;
                float distToTarget = toTarget.magnitude;
                Vector2 rushDir = distToTarget > 0.05f ? toTarget / distToTarget : new Vector2(facingDirection, 0f);
                float rushDirSignX = Mathf.Abs(rushDir.x) > 0.05f ? Mathf.Sign(rushDir.x) : facingDirection;
                SetFacing(rushDirSignX);

                // 하향 대각 돌진 시 공중 1-way 플랫폼에 걸리지 않도록 일시 통과
                SetBerserkPlatformsIgnored(rushDir.y < -0.08f);

                float rushDistance = Mathf.Clamp(distToTarget + 2.5f, 5.5f, 16.5f);
                float rushDuration = rushDistance / rushSpeed;
                float t = 0f;
                bool hitWall = false;
                bool hitPlayerThisRush = false;

                Hitbox.SpawnSparkEffect(startCenter - rushDir * 0.45f, new Color(1f, 0.6f, 0.15f, 1f), 0.9f, 0.16f);
                if (batonVisual != null)
                {
                    float localAngle = Mathf.Atan2(rushDir.y, Mathf.Abs(rushDir.x)) * Mathf.Rad2Deg;
                    batonVisual.transform.localRotation = Quaternion.Euler(0f, 0f, -facingDirection * (80f - localAngle));
                }

                while (t < rushDuration)
                {
                    t += Time.deltaTime;
                    Vector2 vel = rushDir * rushSpeed;

                    if ((transform.position.x <= arenaMinX + 0.05f && rushDir.x < 0f) ||
                        (transform.position.x >= arenaMaxX - 0.05f && rushDir.x > 0f) ||
                        (Mathf.Abs(rushDir.x) > 0.2f && IsWallAhead(rushDirSignX, 1.35f)))
                    {
                        hitWall = true;
                        break;
                    }

                    if (transform.position.y >= maxBodyY && vel.y > 0f) vel.y = 0f;
                    if (transform.position.y <= floorY + 0.02f && vel.y < 0f) vel.y = 0f;

                    if (rb != null)
                    {
                        rb.linearVelocity = vel;
                    }

                    Vector3 clampedPos = transform.position;
                    clampedPos.x = Mathf.Clamp(clampedPos.x, arenaMinX, arenaMaxX);
                    clampedPos.y = Mathf.Clamp(clampedPos.y, floorY, maxBodyY);
                    transform.position = clampedPos;

                    if (!hitPlayerThisRush)
                    {
                        hitPlayerThisRush = CheckAndDamagePlayerInBox(
                            GetCenterPosition() + rushDir * 0.95f,
                            new Vector2(2.6f, 3.8f),
                            rushDirSignX,
                            1,
                            7.5f,
                            0f,
                            false);
                    }

                    yield return null;
                }

                SetBerserkPlatformsIgnored(false);
            RestoreTemporaryIgnoredPlatforms();
                if (rb != null) rb.linearVelocity = Vector2.zero;
                if (batonVisual != null) batonVisual.transform.localRotation = Quaternion.identity;

                Hitbox.SpawnSparkEffect(GetCenterPosition() + rushDir * 0.65f, new Color(1f, 0.6f, 0.2f, 1f), 0.95f, 0.18f);
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.Shake(hitWall ? 0.36f : 0.24f, 0.18f);
                }

                yield return WaitCache.ForSeconds(0.06f);
            }

            // 돌진 콤보 종료 후 중력 복원 및 착지 대기
            if (rb != null) rb.gravityScale = DefaultBossGravityScale;
            float landTimer = 0f;
            while (!IsGrounded() && landTimer < 0.65f)
            {
                landTimer += Time.deltaTime;
                yield return null;
            }
            MoveHorizontal(0f);
            yield return WaitCache.ForSeconds(0.10f);

            // 2) 수평으로 고속 전진 돌진하며 진압봉 3회 휘두르기 (위로 피하는 플레이어는 따라가지 않음)
            float swingLungeSpeed = 15.5f;
            float swingLungeDuration = 0.14f;
            for (int swing = 0; swing < 3; swing++)
            {
                FacePlayer();
                float swingDir = facingDirection;
                MoveHorizontal(0f);
                PlayBossAnim("Boss_Berserk_MeleeSwing", true);

                if (batonVisual != null)
                {
                    batonVisual.transform.localRotation = Quaternion.Euler(0f, 0f, swingDir * 60f);
                }
                Hitbox.SpawnSparkEffect(GetCenterPosition() + new Vector2(-swingDir * 0.3f, 0.35f), new Color(1f, 0.55f, 0.15f, 1f), 0.55f, 0.1f);
                yield return WaitCache.ForSeconds(0.09f);

                if (batonVisual != null)
                {
                    batonVisual.transform.localRotation = Quaternion.Euler(0f, 0f, -swingDir * 85f);
                }
                Hitbox.SpawnSparkEffect(GetCenterPosition() + new Vector2(swingDir * 1.0f, 0.15f), new Color(1f, 0.45f, 0.2f, 1f), 0.85f, 0.16f);

                float swingTimer = 0f;
                bool swingHit = false;
                while (swingTimer < swingLungeDuration)
                {
                    swingTimer += Time.deltaTime;
                    float vx = IsWallAhead(swingDir, 1.35f) ? 0f : swingDir * swingLungeSpeed;
                    MoveHorizontal(vx);

                    if (!swingHit)
                    {
                        swingHit = CheckAndDamagePlayerInBox(
                            (Vector2)transform.position + new Vector2(swingDir * 1.95f, 1.65f),
                            new Vector2(3.6f, 3.2f),
                            swingDir,
                            1,
                            6.8f,
                            0f,
                            false);
                    }
                    yield return null;
                }

                MoveHorizontal(0f);
                yield return WaitCache.ForSeconds(0.06f);
            }

            if (batonVisual != null) batonVisual.transform.localRotation = Quaternion.identity;

            // 3) 마무리: 위로 움직인 플레이어까지 정확히 조준해 진압봉 초고속 투척
            PlayBossAnim("Boss_Berserk_MeleeThrow", true);
            float aimTrackDuration = 0.18f;
            float aimLockDuration = 0.05f;
            float aimElapsed = 0f;
            Vector2 lockedThrowOrigin = GetCenterPosition() + new Vector2(facingDirection * 0.65f, 0.25f);
            Vector2 lockedThrowTarget = GetPlayerCenterPosition();

            SetLaserSightActive(true);
            while (aimElapsed < aimTrackDuration + aimLockDuration)
            {
                aimElapsed += Time.deltaTime;
                MoveHorizontal(0f);

                if (aimElapsed <= aimTrackDuration)
                {
                    FacePlayer();
                    lockedThrowOrigin = GetCenterPosition() + new Vector2(facingDirection * 0.65f, 0.25f);
                    lockedThrowTarget = GetPlayerCenterPosition();
                }

                if (batonVisual != null)
                {
                    batonVisual.transform.localRotation = Quaternion.Euler(0f, 0f, facingDirection * 115f);
                }
                UpdateLaserSightPositions(lockedThrowOrigin, lockedThrowTarget);
                yield return null;
            }

            SetLaserSightActive(false);
            Hitbox.SpawnSparkEffect(lockedThrowOrigin, new Color(1f, 0.35f, 0.1f, 1f), 0.9f, 0.16f);

            Vector2 throwDir = lockedThrowTarget - lockedThrowOrigin;
            throwDir = throwDir.sqrMagnitude > 0.001f ? throwDir.normalized : new Vector2(facingDirection, 0f);
            yield return StartCoroutine(SpawnAndFlyThrownBatonRoutine(lockedThrowOrigin, throwDir, 28.0f));

            // 무기를 던진 후 바닥에 털썩 쓰러지며 다운 상태 돌입
            transform.rotation = Quaternion.identity;
            Hitbox.SpawnSparkEffect(transform.position, new Color(0.8f, 0.8f, 0.8f, 1f), 0.9f, 0.2f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.26f, 0.16f);
        }

        private IEnumerator Berserk_RangedSMGRoutine()
        {
            if (smgVisual != null) smgVisual.SetActive(true);
            PlayBossAnim("Boss_Berserk_RangedBarrage", true);

            float barrageDuration = 3.2f;
            float fireInterval = 0.10f;
            float fireCooldown = 0.04f;
            float bulletSpeed = 19.0f;
            float elapsed = 0f;
            float strafeDir = facingDirection >= 0f ? -1f : 1f;
            float strafeFlipTimer = 0.70f;
            float blockedTimer = 0f;
            float verticalActionCooldown = 0f;

            SetLaserSightActive(true);

            while (elapsed < barrageDuration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                fireCooldown -= dt;
                strafeFlipTimer -= dt;
                verticalActionCooldown -= dt;

                FindPlayerIfNeeded();
                FacePlayer();

                Vector2 fireOrigin = GetFireOrigin();
                Vector2 playerCenter = GetPlayerCenterPosition();
                bool hasLOS = HasClearShotToPlayer(fireOrigin, playerCenter, out RaycastHit2D blockingHit);
                UpdateLaserSightPositions(fireOrigin, playerCenter);

                if (strafeFlipTimer <= 0f || IsWallAhead(strafeDir, 1.3f))
                {
                    strafeDir = -strafeDir;
                    strafeFlipTimer = 0.70f;
                }

                float desiredDirX = ComputeRangedRepositionDirX(hasLOS, blockingHit, playerCenter, strafeDir);
                float dy = playerCenter.y - GetCenterPosition().y;

                if (!hasLOS)
                {
                    blockedTimer += dt;
                    if (IsGrounded() && verticalActionCooldown <= 0f && (blockedTimer >= 0.14f || Mathf.Abs(dy) > 2.0f))
                    {
                        if (dy > 1.4f && playerTransform != null)
                        {
                            LaunchQuickBallisticJump(playerCenter.x, playerTransform.position.y + 0.55f);
                            verticalActionCooldown = 0.60f;
                            blockedTimer = 0f;
                        }
                        else if (dy < -1.4f && transform.position.y > spawnPosition.y + 0.6f)
                        {
                            DropThroughCurrentPlatform(0.45f);
                            verticalActionCooldown = 0.45f;
                            blockedTimer = 0f;
                        }
                    }
                }
                else
                {
                    blockedTimer = 0f;
                    if (dy > 2.4f && IsGrounded() && verticalActionCooldown <= 0f && playerTransform != null)
                    {
                        LaunchQuickBallisticJump(playerCenter.x, playerTransform.position.y + 0.55f);
                        verticalActionCooldown = 0.80f;
                    }
                }

                float moveSpeed = GetEffectiveMoveSpeed() * 1.28f;
                if (IsGrounded())
                {
                    MoveHorizontal(desiredDirX * moveSpeed);
                }
                else if (rb != null)
                {
                    float airVx = Mathf.Lerp(rb.linearVelocity.x, desiredDirX * moveSpeed * 0.85f, dt * 5f);
                    MoveHorizontal(airVx);
                }

                if (fireCooldown <= 0f)
                {
                    if (hasLOS)
                    {
                        Vector2 aimDir = GetAimDirectionToPlayer(fireOrigin);
                        float spreadDeg = Random.Range(-3.0f, 3.0f);
                        Vector2 firedDir = Quaternion.Euler(0f, 0f, spreadDeg) * aimDir;
                        FireBullet(fireOrigin + new Vector2(0f, 0.28f), firedDir.normalized, bulletSpeed, Projectile.BulletVisualStyle.BossBerserkOverdrive);
                        FireBullet(fireOrigin + new Vector2(0f, -0.24f), firedDir.normalized, bulletSpeed, Projectile.BulletVisualStyle.BossBerserkOverdrive);
                        fireCooldown = fireInterval;
                    }
                    else
                    {
                        fireCooldown = 0.04f;
                    }
                }

                yield return null;
            }

            SetLaserSightActive(false);
            MoveHorizontal(0f);

            // 정면 쪽 어깨 관절 폭발 스파크와 함께 양팔이 실제로 떨어져 나가는 애니메이션 재생!
            PlayBossAnim("Boss_Berserk_RangedArmBlowout", true);
            Hitbox.SpawnSparkEffect(GetCenterPosition() + new Vector2(-facingDirection * 0.25f, 0.45f), new Color(1f, 0.65f, 0.1f, 1f), 1.15f, 0.24f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.32f, 0.18f);

            yield return WaitCache.ForSeconds(0.55f);
        }

        private Vector2 GetPlayerCenterPosition()
        {
            FindPlayerIfNeeded();
            if (playerTransform != null)
            {
                return (Vector2)playerTransform.position + Vector2.up * 0.65f;
            }
            return GetCenterPosition() + new Vector2(facingDirection * 4f, 0f);
        }

        private bool HasClearShotToPlayer(Vector2 origin, Vector2 target, out RaycastHit2D blockingHit)
        {
            Vector2 delta = target - origin;
            float dist = delta.magnitude;
            if (dist > 0.0001f)
            {
                int hitCount = Physics2D.Raycast(origin, delta / dist, CreateLayerFilter(groundLayerMask), s_BossHitBuffer, dist);
                for (int i = 0; i < hitCount; i++)
                {
                    Collider2D col = s_BossHitBuffer[i].collider;
                    if (col == null || col.isTrigger || col.usedByEffector) continue;
                    if (col == bodyCollider || col == frontShieldCollider) continue;

                    blockingHit = s_BossHitBuffer[i];
                    return false;
                }
            }

            blockingHit = default;
            return true;
        }

        private float ComputeRangedRepositionDirX(bool hasLOS, RaycastHit2D blockingHit, Vector2 playerCenter, float strafeDir)
        {
            float dx = playerCenter.x - transform.position.x;
            float toPlayerSign = Mathf.Abs(dx) > 0.1f ? Mathf.Sign(dx) : facingDirection;

            if (!hasLOS)
            {
                return IsWallAhead(toPlayerSign, 1.4f) ? -toPlayerSign : toPlayerSign;
            }

            float absDx = Mathf.Abs(dx);
            if (absDx < 3.2f)
            {
                return IsWallAhead(-toPlayerSign, 1.4f) ? toPlayerSign : -toPlayerSign;
            }
            if (absDx > 8.5f)
            {
                return IsWallAhead(toPlayerSign, 1.4f) ? -toPlayerSign : toPlayerSign;
            }
            return strafeDir;
        }

        private void LaunchQuickBallisticJump(float targetX, float targetFootY)
        {
            if (rb == null) return;
            rb.gravityScale = DefaultBossGravityScale;
            float g = Mathf.Abs(Physics2D.gravity.y * rb.gravityScale);
            float deltaY = Mathf.Clamp(targetFootY - transform.position.y, 1.2f, 9.5f);
            float vy = Mathf.Sqrt(2f * g * deltaY);
            float timeToPeak = Mathf.Max(0.2f, vy / g);
            float clampedTargetX = ClampJumpTargetX(targetX);
            float vx = Mathf.Clamp((clampedTargetX - transform.position.x) / (timeToPeak * 0.95f), -15.0f, 15.0f);
            rb.linearVelocity = new Vector2(vx, vy);
            Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * 0.15f, new Color(0.25f, 0.85f, 1f, 1f), 0.9f, 0.18f);
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossBoosterDash, 0.88f, 1.02f, 1.12f, 0.12f, respectSlowMoPitch: true);
        }

        private void SetBerserkPlatformsIgnored(bool ignore)
        {
            if (bodyCollider == null) return;

            if (ignore)
            {
                if (groundLayerMask == 0)
                {
                    int gLayer = LayerMask.NameToLayer("Ground");
                    groundLayerMask = gLayer != -1 ? (1 << gLayer) : LayerMask.GetMask("Ground", "Default");
                }

                Vector2 areaMin = new Vector2(arenaMinX - 2f, spawnPosition.y + 0.25f);
                Vector2 areaMax = new Vector2(arenaMaxX + 2f, spawnPosition.y + 15.5f);
                int colCount = Physics2D.OverlapBox(
                    (areaMin + areaMax) * 0.5f,
                    new Vector2(areaMax.x - areaMin.x, areaMax.y - areaMin.y),
                    0f,
                    CreateLayerFilter(groundLayerMask),
                    s_BossColliderBuffer);

                for (int i = 0; i < colCount; i++)
                {
                    Collider2D col = s_BossColliderBuffer[i];
                    if (col == null || !col.usedByEffector) continue;
                    Physics2D.IgnoreCollision(bodyCollider, col, true);
                    if (!berserkIgnoredPlatforms.Contains(col))
                    {
                        berserkIgnoredPlatforms.Add(col);
                    }
                }
            }
            else
            {
                for (int i = 0; i < berserkIgnoredPlatforms.Count; i++)
                {
                    Collider2D col = berserkIgnoredPlatforms[i];
                    if (col != null)
                    {
                        Physics2D.IgnoreCollision(bodyCollider, col, false);
                    }
                }
                berserkIgnoredPlatforms.Clear();
            }
        }

        private IEnumerator SpawnAndFlyThrownBatonRoutine(Vector2 origin, Vector2 dir, float speed)
        {
            GameObject thrownObj;
            if (batonVisual != null)
            {
                thrownObj = Instantiate(batonVisual, origin, Quaternion.identity);
                thrownObj.name = "BossThrownBaton";
                thrownObj.SetActive(true);
                batonVisual.SetActive(false);
            }
            else
            {
                thrownObj = new GameObject("BossThrownBaton");
                thrownObj.transform.position = origin;
            }

            SpriteRenderer thrownSr = thrownObj.GetComponent<SpriteRenderer>();
            if (thrownSr == null) thrownSr = thrownObj.AddComponent<SpriteRenderer>();
            thrownSr.enabled = true;
            thrownSr.color = Color.white;
            thrownSr.sortingOrder = 26;
            if (bodyRenderer != null && bodyRenderer.sharedMaterial != null)
            {
                thrownSr.sharedMaterial = bodyRenderer.sharedMaterial;
            }
            if (thrownBatonFrames != null && thrownBatonFrames.Length > 0)
            {
                thrownSr.sprite = thrownBatonFrames[0];
                thrownObj.transform.localScale = new Vector3(visualBaseScale, visualBaseScale, 1f);
            }

            activeThrownBaton = thrownObj;
            spawnedRuntimeEffects.Add(thrownObj);

            float spinSign = Mathf.Abs(dir.x) > 0.05f ? -Mathf.Sign(dir.x) : -facingDirection;
            float maxFlightTime = 1.25f;
            float elapsed = 0f;
            float sparkTimer = 0f;
            float frameTimer = 0f;
            int frameIdx = 0;
            bool collided = false;
            float arenaCeilingY = spawnPosition.y + 14.8f;

            while (elapsed < maxFlightTime && thrownObj != null)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                sparkTimer += dt;
                frameTimer += dt;

                if (thrownSr != null && thrownBatonFrames != null && thrownBatonFrames.Length > 0 && frameTimer >= 0.0625f)
                {
                    frameTimer -= 0.0625f;
                    frameIdx = (frameIdx + 1) % thrownBatonFrames.Length;
                    thrownSr.sprite = thrownBatonFrames[frameIdx];
                }

                Vector2 pos = (Vector2)thrownObj.transform.position + dir * (speed * dt);
                thrownObj.transform.position = new Vector3(pos.x, pos.y, -0.06f);
                thrownObj.transform.Rotate(0f, 0f, spinSign * 1080f * dt);

                if (sparkTimer >= 0.06f)
                {
                    sparkTimer = 0f;
                    Hitbox.SpawnSparkEffect(pos, new Color(1f, 0.55f, 0.15f, 1f), 0.38f, 0.08f);
                }

                float attackDirX = Mathf.Abs(dir.x) > 0.05f ? Mathf.Sign(dir.x) : facingDirection;
                if (CheckAndDamagePlayerInBox(pos, new Vector2(1.75f, 1.75f), attackDirX, 1, 9.0f, 0f, false))
                {
                    Hitbox.SpawnSparkEffect(pos, new Color(1f, 0.3f, 0.1f, 1f), 1.35f, 0.2f);
                    if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.28f, 0.15f);
                    collided = true;
                    break;
                }

                bool outOfBounds = pos.x < arenaMinX - 0.5f || pos.x > arenaMaxX + 0.5f ||
                                   pos.y < spawnPosition.y - 0.1f || pos.y > arenaCeilingY;
                if (!outOfBounds)
                {
                    int groundHitCount = Physics2D.OverlapCircle(pos, 0.38f, CreateLayerFilter(groundLayerMask), s_BossColliderBuffer);
                    for (int i = 0; i < groundHitCount; i++)
                    {
                        Collider2D col = s_BossColliderBuffer[i];
                        if (col == null || col.isTrigger || col.usedByEffector) continue;
                        if (col == bodyCollider || col == frontShieldCollider) continue;
                        outOfBounds = true;
                        break;
                    }
                }

                if (outOfBounds)
                {
                    Hitbox.SpawnSparkEffect(pos, new Color(1f, 0.6f, 0.2f, 1f), 0.85f, 0.16f);
                    if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.2f, 0.12f);
                    collided = true;
                    break;
                }

                yield return null;
            }

            if (thrownObj != null)
            {
                if (!collided)
                {
                    Hitbox.SpawnSparkEffect(thrownObj.transform.position, new Color(1f, 0.5f, 0.2f, 1f), 0.6f, 0.12f);
                }
                Destroy(thrownObj);
            }
            if (activeThrownBaton == thrownObj)
            {
                activeThrownBaton = null;
            }
        }

        /// <summary>
        /// 다운(Down) 상태에서 플레이어 공격 1회 적중 시 최종 처형 및 우측 탈출문(Door_BossExit) 개방
        /// </summary>
        private void ExecuteFinalDeath(HitInfo hitInfo)
        {
            if (isDead) return;
            isDead = true;
            isDown = false;
            isBerserk = false;
            isGroggy = false;
            currentHP = 0;
            if (hitInfo.Attacker == OwnerType.Player) Hitbox.NotifyPlayerHitEnemy();

            StopAllCoroutines();
            CleanupActionStates();

            // 1. TimeController.Instance.DoHitStop(0.15f) 슬로우 모션
            if (TimeController.Instance != null)
            {
                TimeController.Instance.DoHitStop(0.15f);
            }
            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.Shake(0.45f, 0.3f);
            }

            // 2. 보스 폭발 파편 분출 및 파괴 연출
            SpawnBossExplosionDebris();
            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossDeathExplode, 1.0f, 0.95f, 1.02f, 0.15f, respectSlowMoPitch: false);

            // 3. 보스룸 우측 탈출문(Door_BossExit) 개방 (FactoryOwnerEndingController가 있으면 [E] 콘솔로 수동 개방)
            if (FactoryOwnerEndingController.Instance == null)
            {
                if (doorBossExit == null)
                {
                    doorBossExit = GameObject.Find("Door_BossExit");
                }
                if (doorBossExit != null)
                {
                    doorBossExit.SetActive(false);
                    Debug.Log("<color=#00FF88>[BossSecurityRobot] ★ 보스 최종 처형 완료! 우측 탈출문(Door_BossExit)이 개방되었습니다! ★</color>");
                }
            }

            // 글로벌 보스 처치 이벤트 발송 (인카운터/블랙아웃/문 개방 연동)
            OnBossDiedGlobal?.Invoke();

            // 보스 본체 충돌 비활성화 및 대폭발 산산조각 애니메이션(Boss_Dead / Boss_Ranged_Dead) 재생 유지!
            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
                rb.simulated = false;
            }
            if (bodyCollider != null) bodyCollider.enabled = false;
            if (hurtbox != null) hurtbox.gameObject.SetActive(false);

            if (bodyRenderer != null)
            {
                bodyRenderer.enabled = true;
                bodyRenderer.color = Color.white;
            }
            if (visorEyeRenderer != null)
            {
                visorEyeRenderer.enabled = true;
                visorEyeRenderer.color = ColorVisorOffline;
            }
            PlayBossAnim(currentStance == Stance.RangedSMG ? "Boss_Ranged_Dead" : "Boss_Dead", true);
        }

        // =====================================================================
        // 보조 유틸리티, 물리/파편 연출 및 샌드박스 리셋
        // =====================================================================
        private void StartAction(IEnumerator routine)
        {
            if (activeActionRoutine != null)
            {
                StopCoroutine(activeActionRoutine);
            }
            patternsExecutedInCurrentStance++;
            activeActionRoutine = StartCoroutine(routine);
        }

        private void CleanupActionStates()
        {
            isActing = false;
            isGroggy = false;
            isInvulnerable = false;
            transform.rotation = Quaternion.identity;
            if (rb != null) rb.gravityScale = DefaultBossGravityScale;
            SetBerserkPlatformsIgnored(false);
            RestoreTemporaryIgnoredPlatforms();
            if (activeThrownBaton != null)
            {
                Destroy(activeThrownBaton);
                activeThrownBaton = null;
            }
            MoveHorizontal(0f);
            SetLaserSightActive(false);
            if (meleeHitboxObject != null) meleeHitboxObject.SetActive(false);
            if (batonVisual != null)
            {
                if (!isDead) batonVisual.SetActive(currentStance == Stance.MeleeBaton);
                batonVisual.transform.localRotation = Quaternion.identity;
            }
            if (smgVisual != null)
            {
                if (!isDead) smgVisual.SetActive(currentStance == Stance.RangedSMG);
                smgVisual.transform.localRotation = Quaternion.identity;
            }
            UpdateChildDirectionalOffsets();
            RestoreBossColors();
        }

        private void MoveHorizontal(float vx)
        {
            currentMoveVx = vx;
            if (rb == null || !rb.simulated) return;

            float nextX = transform.position.x + vx * Time.fixedDeltaTime;
            if ((vx < 0f && nextX < arenaMinX) || (vx > 0f && nextX > arenaMaxX))
            {
                vx = 0f;
                currentMoveVx = 0f;
            }

            rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
        }

        private bool IsWallAhead(float dirX, float checkDist)
        {
            Vector2 origin = GetCenterPosition();
            int hitCount = Physics2D.Raycast(origin, new Vector2(dirX, 0f), CreateLayerFilter(groundLayerMask), s_BossHitBuffer, checkDist);
            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = s_BossHitBuffer[i].collider;
                if (col == null || col.isTrigger || col.usedByEffector) continue;
                if (col == bodyCollider || col == frontShieldCollider) continue;
                if (StairPlatform.IsStairCollider(col) || col.gameObject.name.StartsWith("BossRoom_WallPillar")) continue;
                return true;
            }
            float targetX = transform.position.x + dirX * checkDist;
            return targetX <= arenaMinX || targetX >= arenaMaxX;
        }

        public Vector2 GetCenterPosition()
        {
            return (Vector2)transform.position + Vector2.up * 2.05f;
        }

        private Vector2 GetFireOrigin()
        {
            if (firePoint != null) return firePoint.position;
            return GetCenterPosition() + new Vector2(facingDirection * 1.85f, 0.35f);
        }

        private Vector2 GetAimDirectionToPlayer(Vector2 origin)
        {
            if (playerTransform == null) return new Vector2(facingDirection, 0f);
            Vector2 playerCenter = (Vector2)playerTransform.position + Vector2.up * 0.65f;
            Vector2 delta = playerCenter - origin;
            return delta.sqrMagnitude > 0.001f ? delta.normalized : new Vector2(facingDirection, 0f);
        }

        public bool IsAttackInFrontShieldArc(Vector2 attackerOriginOrHitPoint, Vector2 hitDirection)
        {
            if (!IsFrontShieldActive) return false;

            Vector2 center = GetCenterPosition();
            Vector2 forward = new Vector2(facingDirection, 0f);
            Vector2 toSource = attackerOriginOrHitPoint - center;
            if (toSource.sqrMagnitude < 0.001f)
            {
                toSource = -hitDirection;
            }
            if (toSource.sqrMagnitude < 0.0001f) return false;

            float cosThreshold = Mathf.Cos(shieldArcHalfAngleDeg * Mathf.Deg2Rad);
            return Vector2.Dot(forward, toSource.normalized) >= cosThreshold;
        }

        private bool CheckAndDamagePlayerInBox(Vector2 boxCenter, Vector2 boxSize, float attackDirX, int dmg, float knockbackForce, float stunDuration, bool enableWallSplat)
        {
            FindPlayerIfNeeded();
            if (playerTransform == null || playerHealth == null || playerHealth.IsDead) return false;
            if (playerDodge != null && playerDodge.IsDodging) return false;

            Vector2 playerCenter = (Vector2)playerTransform.position + Vector2.up * 0.65f;
            if (Mathf.Abs(playerCenter.x - boxCenter.x) <= (boxSize.x * 0.5f + 0.35f) &&
                Mathf.Abs(playerCenter.y - boxCenter.y) <= (boxSize.y * 0.5f + 0.55f))
            {
                if (stunDuration > 0f && playerMovement != null)
                {
                    playerMovement.ApplyStun(stunDuration, enableWallSplat);
                }

                playerHealth.TakeDamage(dmg, new Vector2(attackDirX, 0f));

                if (knockbackForce > 0f && playerKnockback != null && !playerHealth.IsDead)
                {
                    playerKnockback.ApplyKnockback(new Vector2(attackDirX, 0.25f), knockbackForce, 0.28f);
                }
                return true;
            }
            return false;
        }

        private void FireBullet(Vector2 origin, Vector2 dir, float speed, Projectile.BulletVisualStyle style = Projectile.BulletVisualStyle.SMG)
        {
            if (bulletPrefab != null)
            {
                Projectile.Spawn(bulletPrefab, origin, dir, OwnerType.Enemy, speed, transform, style, bossProjectileScale);
            }
            Hitbox.SpawnSparkEffect(origin, new Color(1f, 0.5f, 0.2f, 1f), 0.4f * bossProjectileScale, 0.1f);
            if (style == Projectile.BulletVisualStyle.BossLaserBolt)
            {
                CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.BossLaserShot, 0.90f, 0.94f, 1.06f, 0.03f, respectSlowMoPitch: true);
            }
            else
            {
                CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.EnemySmgShot, 0.86f, 0.92f, 1.08f, 0.03f, respectSlowMoPitch: true);
            }
        }

        private void SetLaserSightActive(bool active)
        {
            if (laserSight != null)
            {
                laserSight.enabled = active;
            }
        }

        private void UpdateLaserSightPositions(Vector2 start, Vector2 end)
        {
            if (laserSight == null) return;

            RaycastHit2D wallHit = Physics2D.Raycast(start, (end - start).normalized, Vector2.Distance(start, end), groundLayerMask);
            if (wallHit.collider != null && !wallHit.collider.isTrigger && !wallHit.collider.usedByEffector)
            {
                end = wallHit.point;
            }

            laserSight.positionCount = 2;
            laserSight.SetPosition(0, new Vector3(start.x, start.y, -0.1f));
            laserSight.SetPosition(1, new Vector3(end.x, end.y, -0.1f));
        }

        private void FlashBossColor(Color c)
        {
            for (int i = 0; i < allSpriteRenderers.Count; i++)
            {
                if (allSpriteRenderers[i] != null)
                {
                    allSpriteRenderers[i].color = c;
                }
            }
        }

        private void RestoreBossColors()
        {
            for (int i = 0; i < allSpriteRenderers.Count && i < initialSpriteColors.Count; i++)
            {
                if (allSpriteRenderers[i] != null)
                {
                    allSpriteRenderers[i].color = initialSpriteColors[i];
                }
            }
        }

        private void SpawnBlueShieldDebris()
        {
            Vector2 origin = frontShieldVisual != null ? (Vector2)frontShieldVisual.transform.position : GetCenterPosition() + new Vector2(facingDirection * 0.7f, 0f);
            Hitbox.SpawnSparkEffect(origin, new Color(0.2f, 0.75f, 1f, 1f), 1.35f, 0.25f);

            for (int i = 0; i < 8; i++)
            {
                SpawnPhysicsShard(origin, new Color(0.18f, 0.68f, 1f, 1f), new Vector2(Random.Range(-5.5f, 5.5f), Random.Range(3.0f, 8.5f)), Random.Range(0.16f, 0.32f), 1.2f);
            }
        }

        private void SpawnBossExplosionDebris()
        {
            Vector2 center = GetCenterPosition();
            Hitbox.SpawnSparkEffect(center, new Color(1f, 0.45f, 0.1f, 1f), 1.8f, 0.35f);
            Hitbox.SpawnSparkEffect(center + new Vector2(-0.5f, 0.4f), new Color(1f, 0.85f, 0.2f, 1f), 1.4f, 0.3f);
            Hitbox.SpawnSparkEffect(center + new Vector2(0.5f, -0.3f), new Color(0.2f, 0.85f, 1f, 1f), 1.4f, 0.3f);

            for (int i = 0; i < 14; i++)
            {
                Color shardColor = (i % 3 == 0) ? new Color(1f, 0.5f, 0.15f, 1f) : new Color(0.25f, 0.27f, 0.32f, 1f);
                SpawnPhysicsShard(center, shardColor, new Vector2(Random.Range(-7.5f, 7.5f), Random.Range(3.5f, 10.5f)), Random.Range(0.22f, 0.45f), 1.8f);
            }
        }

        private void SpawnSteamSmokePuff(Vector2 pos)
        {
            Hitbox.SpawnSparkEffect(pos + new Vector2(Random.Range(-0.25f, 0.25f), Random.Range(0f, 0.3f)), new Color(0.85f, 0.9f, 0.95f, 0.85f), 0.55f, 0.24f);
        }

        private static Sprite s_CachedShardSprite;

        private static Sprite GetShardSprite()
        {
            if (s_CachedShardSprite != null) return s_CachedShardSprite;
            Texture2D tex = new Texture2D(8, 8, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            Color32[] px = new Color32[64];
            for (int i = 0; i < 64; i++) px[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(px);
            tex.Apply();
            s_CachedShardSprite = Sprite.Create(tex, new Rect(0, 0, 8, 8), new Vector2(0.5f, 0.5f), 16f);
            return s_CachedShardSprite;
        }

        private void SpawnPhysicsShard(Vector2 pos, Color color, Vector2 velocity, float scale, float life)
        {
            if (!Application.isPlaying) return;

            // 순수 2D GameObject로 생성하여 3D MeshCollider 충돌 원천 방지
            GameObject shard = new GameObject("BossDebrisShard");
            shard.transform.position = new Vector3(pos.x, pos.y, -0.15f);
            shard.transform.localScale = new Vector3(scale, scale * 0.65f, 1f);

            SpriteRenderer sr = shard.AddComponent<SpriteRenderer>();
            sr.sprite = GetShardSprite();
            sr.color = color;
            sr.sortingOrder = 32;

            Rigidbody2D shardRb = shard.AddComponent<Rigidbody2D>();
            shardRb.gravityScale = 2.8f;
            shardRb.linearVelocity = velocity;
            shardRb.angularVelocity = Random.Range(-540f, 540f);

            spawnedRuntimeEffects.Add(shard);
            Destroy(shard, life);
        }

        public void ResetBoss()
        {
            StopAllCoroutines();
            RestoreTemporaryIgnoredPlatforms();
            activeActionRoutine = null;
            invulnerabilityRoutine = null;
            isSuspendedDormant = false;
            isIntroSequence = false;
            SetSuspensionCablesActive(false);

            for (int i = spawnedRuntimeEffects.Count - 1; i >= 0; i--)
            {
                if (spawnedRuntimeEffects[i] != null)
                {
                    Destroy(spawnedRuntimeEffects[i]);
                }
            }
            spawnedRuntimeEffects.Clear();
            BossShockwave.DespawnAll();

            isDead = false;
            isDown = false;
            isBerserk = false;
            isGroggy = false;
            isActing = false;
            isInvulnerable = false;
            isShieldBroken = false;
            isBossActive = false; // 리셋 시 보스 AI 휴면 상태로 복귀

            currentHP = maxHP;
            currentVisualPhase = 1;
            phase2SparkTimer = 0f;
            phase2GlitchTimer = 0f;
            phase3ExhaustTimer = 0f;
            currentStance = Stance.MeleeBaton;
            stanceTimer = 1.0f;
            patternsExecutedInCurrentStance = 0;
            closeRangeTimer = 0f;
            attackCooldownTimer = 0.5f;
            facingDirection = -1f;

            if (spawnPosition == Vector3.zero)
            {
                spawnPosition = transform.position.x > 50f ? transform.position : new Vector3(123f, 52.80f, 0f);
            }

            transform.position = spawnPosition;
            transform.rotation = Quaternion.identity;
            if (batonVisual != null) batonVisual.transform.localRotation = Quaternion.identity;
            if (smgVisual != null) smgVisual.transform.localRotation = Quaternion.identity;

            if (rb != null)
            {
                rb.bodyType = RigidbodyType2D.Dynamic;
                rb.gravityScale = DefaultBossGravityScale;
                rb.simulated = true;
                rb.position = spawnPosition;
                rb.linearVelocity = Vector2.zero;
            }

            if (bodyCollider != null) bodyCollider.enabled = true;
            if (hurtbox != null) hurtbox.gameObject.SetActive(true);

            for (int i = 0; i < allSpriteRenderers.Count; i++)
            {
                if (allSpriteRenderers[i] != null) allSpriteRenderers[i].enabled = true;
            }
            if (visorEyeRenderer != null) visorEyeRenderer.enabled = true;

            CleanupActionStates();
            currentAnimName = "";
            ApplyStanceState(Stance.MeleeBaton, true);
            ApplyPhaseVisuals(true);
            UpdateLocomotionAnimation();

            if (doorBossExit != null)
            {
                doorBossExit.SetActive(true);
            }
        }
    }
}
