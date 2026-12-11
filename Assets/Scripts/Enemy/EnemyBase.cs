using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using CROW.Combat;
using CROW.Player;

namespace CROW.Enemy
{
    public enum EnemyState
    {
        Idle,
        Patrol,
        Chase,
        Windup,
        Attack,
        Groggy,
        Dead
    }

    public enum EnemyOutfitVariant
    {
        DefaultSlum = 0,
        FactoryWorkwear = 1,
        MilitaryUniform = 2
    }

    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(KnockbackReceiver))]
    public abstract class EnemyBase : MonoBehaviour, IDamageable
    {
        [Header("Base References")]
        [SerializeField] protected GameObject hurtboxObject;

        public event Action<EnemyState> OnStateChanged;
        public event Action<float> OnFacingChanged;
        public event Action<bool> OnArmorStateChanged;

        public static event Action<Vector2, float> OnAlertBroadcast;
        public static event Action<EnemyBase> OnEnemySpottedPlayerGlobal;
        public static event Action<EnemyBase> OnEnemyDiedGlobal;

        public static void BroadcastAlert(Vector2 origin, float radius = 12.0f)
        {
            OnAlertBroadcast?.Invoke(origin, radius);
        }

        public void NotifyEnemyDied()
        {
            OnEnemyDiedGlobal?.Invoke(this);
        }

        protected static void NotifyValidPlayerHit(HitInfo hitInfo)
        {
            if (hitInfo.Attacker == OwnerType.Player)
            {
                Hitbox.NotifyPlayerHitEnemy();
            }
        }

        protected Rigidbody2D rb;
        protected BoxCollider2D bodyCollider;
        protected KnockbackReceiver knockbackReceiver;
        protected Transform playerTransform;
        protected PlayerMovement cachedPlayerMovement;
        [SerializeField] protected Vector3 spawnPosition;
        public Vector3 SpawnPosition => spawnPosition;
        protected LayerMask groundLayer;
        protected CROW.Environment.StairPlatform[] sceneStairs;
        protected bool isClimbingStairs;
        protected bool stairEntryFromTop;
        protected bool stairClimbingUp;
        protected CROW.Environment.StairPlatform activeStair;
        protected CROW.Environment.StairPlatform desiredStair;
        protected bool desiredStairAscend;
        protected float defaultGravityScale = 3.5f;

        protected static Collider2D[] s_AllSceneOneWays;
        private static readonly List<EnemyBase> s_ActiveEnemies = new List<EnemyBase>(96);
        private readonly List<Collider2D> droppedPlatforms = new List<Collider2D>(4);
        private float dropThroughTimer = 0f;
        private float dropThroughCooldownTimer = 0f;

        private static readonly RaycastHit2D[] s_GroundHitBuffer = new RaycastHit2D[16];
        private static readonly RaycastHit2D[] s_WallHitBuffer = new RaycastHit2D[16];
        private static readonly Collider2D[] s_PlatformBuffer = new Collider2D[16];

        // --- 2D NavMesh (Floor & Platform Graph) Data Structures ---
        private enum NavLinkType
        {
            AscendStair = 1,
            DescendStair = 2,
            JumpOneWay = 3,
            DropOneWay = 4,
            DropLedge = 5,
            UseStairDoor = 6,
            WalkFlat = 7
        }

        private struct NavSurfaceNode
        {
            public int id;
            public int floorIndex; // 1: 1F, 2: 2F, 3: 3F
            public float surfaceY;
            public float minX;
            public float maxX;
            public bool hasSolidSurface;
            public bool hasOneWaySurface;
        }

        private struct OneWaySpan
        {
            public float minX;
            public float maxX;
            public float topY;
            public int upperNodeId;
            public Collider2D primaryCollider;
        }

        private struct NavLink
        {
            public NavLinkType type;
            public int fromNode;
            public int toNode;
            public float entryMinX;
            public float entryMaxX;
            public float exitX;
            public float cost;
            public CROW.Environment.StairPlatform stair;
            public Collider2D platform;
            public CROW.Environment.EnemyStairDoor stairDoor;
        }

        private struct HazardZoneRect
        {
            public float minX;
            public float maxX;
            public float topY;
        }

        private static NavSurfaceNode[] s_NavNodes;
        private static NavLink[] s_NavLinks;
        private static HazardZoneRect[] s_HazardDropZones;
        private static bool s_NavMeshBuilt = false;
        private static float[] s_DijkstraDist = new float[128];
        private static float[] s_DijkstraPosX = new float[128];
        private static int[] s_DijkstraFirstLink = new int[128];
        private static bool[] s_DijkstraVisited = new bool[128];
        private static bool[] s_WalkConnectedVisited = new bool[128];
        private static int[] s_WalkConnectedQueue = new int[128];

        protected int lastEnemyNodeId = -1;
        protected int lastPlayerNodeId = -1;

        [Header("Jump Navigation Settings")]
        [SerializeField] protected float baseJumpForce = 14.5f;
        [SerializeField] protected float maxJumpHeight = 4.2f;
        [SerializeField] protected float jumpCooldown = 0.8f;
        protected bool isJumping = false;
        protected float jumpCooldownTimer = 0f;
        protected bool hasJumpTarget = false;
        protected bool hasDropLedgeTarget = false;
        protected Vector2 currentJumpTarget;
        protected float currentJumpHeightDelta;
        protected Collider2D currentTargetJumpPlatform;
        protected bool hasAirborneJumpDestinationX;
        protected float airborneJumpDestinationX;
        private static bool s_HasTowerDoors;

        [Header("Target Tracking Settings")]
        [SerializeField] protected float targetMemoryDuration = 3.5f;
        protected float targetMemoryTimer = 0f;
        protected Vector3 lastKnownPlayerPosition;
        protected float stairMountCooldownTimer = 0f;
        protected bool isUsingStairDoor = false;
        protected float stairDoorTransitTimer = 0f;
        protected float stairDoorCooldownTimer = 0f;
        protected bool stairDoorExitNotified = false;
        protected CROW.Environment.EnemyStairDoor desiredStairDoor;
        protected int desiredStairDoorStaleTicks = 0;
        protected CROW.Environment.EnemyStairDoor activeStairDoor;
        protected CROW.Environment.EnemyStairDoor activeStairDoorTarget;
        private GameObject visualRootObject;
        private Collider2D hurtboxCollider;
        private Collider2D frontShieldCollider;
        private bool hasSavedStairDoorTransitState = false;
        private bool savedRbSimulated = true;
        private bool savedBodyColliderEnabled = true;
        private bool savedHurtboxColliderEnabled = true;
        private bool savedFrontShieldColliderEnabled = true;

        [Header("Facing & Patrol Settings")]
        [SerializeField] protected float initialFacingDirection = -1f;

        [Header("Stage Variant & Factory Work Settings")]
        [SerializeField] protected EnemyOutfitVariant outfitVariant = EnemyOutfitVariant.DefaultSlum;
        [SerializeField] protected bool workUntilPlayerDetected = false;
        [SerializeField] protected bool alwaysAwareOfPlayer = false;
        protected bool hasAwakenedFromWork = false;
        private bool persistentPlayerAwareness = false;
        private bool unlimitedHuntRange = false;
        private float workSparkTimer = 0.25f;
        private CROW.Environment.SlumOptionalEnemyMarker cachedOptionalMarker;
        private bool optionalMarkerCached;

        public EnemyOutfitVariant OutfitVariant => outfitVariant;
        public bool WorkUntilPlayerDetected => workUntilPlayerDetected;
        public bool AlwaysAwareOfPlayer => alwaysAwareOfPlayer || persistentPlayerAwareness;
        public bool HasUnlimitedHuntRange => unlimitedHuntRange;
        public bool IsWorkingIdle => workUntilPlayerDetected && !hasAwakenedFromWork && !IsDead;
        public Rigidbody2D CachedRigidbody => rb;
        public KnockbackReceiver CachedKnockbackReceiver => knockbackReceiver;
        public CROW.Environment.SlumOptionalEnemyMarker CachedOptionalMarker
        {
            get
            {
                if (!optionalMarkerCached)
                {
                    optionalMarkerCached = true;
                    TryGetComponent(out cachedOptionalMarker);
                }
                return cachedOptionalMarker;
            }
        }

        public static void InvalidateSceneNavCaches()
        {
            s_NavMeshBuilt = false;
            s_NavNodes = null;
            s_NavLinks = null;
            s_HazardDropZones = null;
            s_AllSceneOneWays = null;
        }

        private static bool IsHazardCrumbleOrBreakableCollider(Collider2D col)
        {
            if (col == null) return false;
            return col.GetComponent<CROW.Environment.SlumCrumblingBridge>() != null
                || col.GetComponent<CROW.Environment.SlumBreakableFloor>() != null
                || col.GetComponentInParent<CROW.Environment.SlumCrumblingBridge>() != null
                || col.GetComponentInParent<CROW.Environment.SlumBreakableFloor>() != null;
        }

        private static bool IsPointAboveHazardPitZone(float x, float y)
        {
            if (s_HazardDropZones == null) return false;
            for (int i = 0; i < s_HazardDropZones.Length; i++)
            {
                var hz = s_HazardDropZones[i];
                if (x >= hz.minX && x <= hz.maxX && y >= hz.topY - 1.0f)
                {
                    return true;
                }
            }
            return false;
        }

        public void ConfigureStageRole(EnemyOutfitVariant variant, bool workingMode, float facingDir = -1f)
        {
            outfitVariant = variant;
            workUntilPlayerDetected = workingMode;
            hasAwakenedFromWork = false;
            initialFacingDirection = facingDir >= 0f ? 1f : -1f;
            SetFacing(initialFacingDirection);
            var vf = GetComponent<EnemyVisualFeedback>();
            if (vf != null)
            {
                vf.ApplyOutfitVariant(variant);
            }
        }

        protected void WakeFromWorkIfNeeded()
        {
            if (workUntilPlayerDetected && !hasAwakenedFromWork)
            {
                hasAwakenedFromWork = true;
                Hitbox.SpawnSparkEffect((Vector2)transform.position + new Vector2(0f, 1.55f), new Color(1f, 0.85f, 0.2f, 1f), 0.55f, 0.16f);
            }
        }

        protected bool TryTickWorkingIdle(out float velocityX)
        {
            if (!IsWorkingIdle)
            {
                velocityX = 0f;
                return false;
            }

            velocityX = 0f;
            SetFacing(initialFacingDirection);
            SetState(EnemyState.Idle);

            workSparkTimer -= Time.deltaTime;
            if (workSparkTimer <= 0f)
            {
                workSparkTimer = UnityEngine.Random.Range(0.45f, 1.05f);
                Vector2 sparkPos = (Vector2)transform.position + new Vector2(FacingDirection * 0.46f, UnityEngine.Random.Range(0.55f, 0.82f));
                Color weldCol = UnityEngine.Random.value > 0.35f
                    ? new Color(1f, 0.78f, 0.22f, 1f)
                    : new Color(0.45f, 0.88f, 1f, 1f);
                Hitbox.SpawnSparkEffect(sparkPos, weldCol, UnityEngine.Random.Range(0.24f, 0.38f), 0.09f);
            }

            return true;
        }

        private EnemyState currentState = EnemyState.Idle;
        private float facingDirection = -1f;
        private int cachedUnlockVersion = -1;
        private bool cachedFloorUnlocked = true;
        private float spawnSettleTimer = 0.6f;
        private float respawnAggroGraceTimer = 0f;
        private CROW.Environment.StairPlatform lastAppliedActiveStair;
        private bool stairsCollisionInitialized;
        private readonly List<Collider2D> stairOrJumpIgnoredPlatforms = new List<Collider2D>(8);

        public OwnerType Owner => OwnerType.Enemy;
        public EnemyState CurrentState => currentState;
        public virtual float GroggyNormalizedRemaining => 0f;
        public bool IsDead => currentState == EnemyState.Dead;
        public bool IsClimbingStairs => isClimbingStairs;
        public bool IsUsingStairDoor => isUsingStairDoor;
        public bool IsJumping => isJumping;
        public bool IsGrounded => CheckIsGrounded();
        public float FacingDirection => facingDirection;
        public Transform PlayerTransform => playerTransform;
        public float LinearVelocityX => rb != null ? rb.linearVelocity.x : 0f;
        public float LinearVelocityY => rb != null ? rb.linearVelocity.y : 0f;
        public bool IsDroppingThrough => dropThroughTimer > 0f;
        public bool HasActiveTarget => targetMemoryTimer > 0f;

        public bool IsFloorUnlockedCached()
        {
            int ver = CROW.Environment.LockdownDoor.FloorUnlockVersion;
            if (cachedUnlockVersion != ver)
            {
                cachedUnlockVersion = ver;
                cachedFloorUnlocked = CROW.Environment.LockdownDoor.IsFloorUnlocked(transform.position.y)
                                      && CROW.Environment.StageSectorManager.IsPositionUnlocked(transform.position);
            }
            return cachedFloorUnlocked;
        }

        public bool IsFloorSleeping
        {
            get
            {
                if (IsDead || isClimbingStairs || isUsingStairDoor || targetMemoryTimer > 0f) return false;
                if (spawnSettleTimer > 0f) return false;
                if (rb != null && rb.linearVelocity.sqrMagnitude > 0.04f) return false;
                return !IsFloorUnlockedCached();
            }
        }

        protected bool TickSleepOnLockedFloor()
        {
            if (spawnSettleTimer > 0f)
            {
                spawnSettleTimer -= Time.deltaTime;
            }
            return IsFloorSleeping;
        }

        public bool UpdateTargetMemory(bool seesPlayer)
        {
            if (!IsFloorUnlockedCached())
            {
                targetMemoryTimer = 0f;
                return false;
            }

            if (AlwaysAwareOfPlayer)
            {
                respawnAggroGraceTimer = 0f;
                FindPlayerIfNeeded();
                WakeFromWorkIfNeeded();
                targetMemoryTimer = Mathf.Max(targetMemoryTimer, targetMemoryDuration);
                if (playerTransform != null) lastKnownPlayerPosition = playerTransform.position;
                return true;
            }

            if (respawnAggroGraceTimer > 0f)
            {
                respawnAggroGraceTimer -= Time.deltaTime;
                if (respawnAggroGraceTimer > 0f)
                {
                    targetMemoryTimer = 0f;
                    return false;
                }
            }

            if (seesPlayer)
            {
                WakeFromWorkIfNeeded();
                targetMemoryTimer = targetMemoryDuration;
                if (playerTransform != null) lastKnownPlayerPosition = playerTransform.position;
                if (!IsDead && gameObject.activeInHierarchy)
                {
                    OnEnemySpottedPlayerGlobal?.Invoke(this);
                }
                return true;
            }

            if (targetMemoryTimer > 0f)
            {
                WakeFromWorkIfNeeded();
                targetMemoryTimer -= Time.deltaTime;
                return true;
            }

            return false;
        }

        protected void EnsureComponents()
        {
            if (rb == null)
            {
                rb = GetComponent<Rigidbody2D>();
                if (rb != null) defaultGravityScale = rb.gravityScale;
            }
            if (bodyCollider == null) bodyCollider = GetComponent<BoxCollider2D>();
            if (knockbackReceiver == null) knockbackReceiver = GetComponent<KnockbackReceiver>();
            if (visualRootObject == null)
            {
                Transform vr = transform.Find("VisualRoot");
                if (vr != null) visualRootObject = vr.gameObject;
            }
            if (hurtboxObject == null)
            {
                Transform hb = transform.Find("Hurtbox");
                if (hb != null) hurtboxObject = hb.gameObject;
            }
            if (hurtboxCollider == null && hurtboxObject != null)
            {
                hurtboxCollider = hurtboxObject.GetComponent<Collider2D>();
            }
            if (frontShieldCollider == null)
            {
                Transform fs = transform.Find("FrontShield");
                if (fs != null) frontShieldCollider = fs.GetComponent<Collider2D>();
            }
        }

        protected virtual void Awake()
        {
            EnsureComponents();
            foreach (var hb in GetComponentsInChildren<Hitbox>(true))
            {
                var mr = hb.GetComponent<MeshRenderer>();
                if (mr != null) mr.enabled = false;
            }
            facingDirection = initialFacingDirection;

            spawnPosition = transform.position;

            int gLayer = LayerMask.NameToLayer("Ground");
            groundLayer = gLayer != -1 ? (1 << gLayer) : (1 << LayerMask.NameToLayer("Default"));

            ConfigureBodyCollisionExclusions();
            CacheStairs();
            UpdateStairCollisions();

            if (hurtboxObject == null)
            {
                Transform hb = transform.Find("Hurtbox");
                if (hb != null)
                {
                    hurtboxObject = hb.gameObject;
                }
            }

            if (hurtboxObject != null)
            {
                hurtboxObject.SetActive(true);
                var hCol = hurtboxObject.GetComponent<Collider2D>();
                if (hCol != null) hCol.enabled = true;
            }

            OnAlertBroadcast += HandleAlertBroadcast;
            if (!s_ActiveEnemies.Contains(this))
            {
                s_ActiveEnemies.Add(this);
            }
        }

        protected virtual void OnDestroy()
        {
            OnAlertBroadcast -= HandleAlertBroadcast;
            s_ActiveEnemies.Remove(this);
        }

        protected virtual void OnDisable()
        {
            RestoreDroppedPlatforms();
        }

        protected virtual void HandleAlertBroadcast(Vector2 origin, float radius)
        {
            if (IsDead || !gameObject.activeInHierarchy || respawnAggroGraceTimer > 0f) return;
            if (!CROW.Environment.LockdownDoor.IsFloorUnlocked(transform.position.y)) return;
            if (!CROW.Environment.StageSectorManager.IsPositionUnlocked(transform.position)) return;

            var sectorMgr = CROW.Environment.StageSectorManager.Instance;
            if (sectorMgr != null && sectorMgr.Sectors != null && sectorMgr.Sectors.Count > 0)
            {
                if (sectorMgr.FindSectorIndexForEnemyPosition(transform.position) != sectorMgr.FindSectorIndexForEnemyPosition(origin))
                {
                    return;
                }
            }
            else
            {
                int enemySector = Mathf.FloorToInt((transform.position.y + 0.8f) / 9.60f) + 1;
                int originSector = Mathf.FloorToInt((origin.y + 0.8f) / 9.60f) + 1;
                if (enemySector != originSector) return;
            }

            float distSqr = ((Vector2)transform.position - origin).sqrMagnitude;
            if (distSqr <= radius * radius)
            {
                bool hadActiveTarget = HasActiveTarget;
                WakeFromWorkIfNeeded();
                targetMemoryTimer = Mathf.Max(targetMemoryTimer, 4.0f);
                if (playerTransform != null) lastKnownPlayerPosition = playerTransform.position;
                if (!hadActiveTarget && (currentState == EnemyState.Idle || currentState == EnemyState.Patrol))
                {
                    FaceTowardsPlayer();
                    SetState(EnemyState.Chase);
                }
            }
        }

        public void ForceAlertPlayer(float duration = 18.0f, bool persistent = false, bool unlimitedRange = false)
        {
            if (IsDead) return;
            respawnAggroGraceTimer = 0f;
            if (unlimitedRange)
            {
                unlimitedHuntRange = true;
                persistent = true;
            }
            if (persistent)
            {
                persistentPlayerAwareness = true;
            }
            FindPlayerIfNeeded();
            WakeFromWorkIfNeeded();
            targetMemoryTimer = Mathf.Max(targetMemoryTimer, Mathf.Max(duration, targetMemoryDuration));
            if (playerTransform != null) lastKnownPlayerPosition = playerTransform.position;
            if (currentState == EnemyState.Idle || currentState == EnemyState.Patrol)
            {
                FaceTowardsPlayer();
                SetState(EnemyState.Chase);
            }
        }

        protected virtual void Start()
        {
            if (hurtboxObject != null)
            {
                hurtboxObject.SetActive(true);
                var hCol = hurtboxObject.GetComponent<Collider2D>();
                if (hCol != null) hCol.enabled = true;
            }
            CacheStairs();
            UpdateStairCollisions();
            FindPlayerIfNeeded();
            SetFacing(initialFacingDirection);
            SetState(EnemyState.Idle, true);
        }

        protected virtual void OnValidate()
        {
            if (!Application.isPlaying && transform.position != Vector3.zero)
            {
                spawnPosition = transform.position;
            }
            ConfigureBodyCollisionExclusions();
        }

        protected void ConfigureBodyCollisionExclusions()
        {
            BoxCollider2D col = bodyCollider != null ? bodyCollider : GetComponent<BoxCollider2D>();
            if (col == null) return;

            int pLayer = LayerMask.NameToLayer("Player");
            int eLayer = LayerMask.NameToLayer("Enemy");
            int mask = 0;
            if (pLayer != -1) mask |= (1 << pLayer);
            if (eLayer != -1) mask |= (1 << eLayer);
            col.excludeLayers = mask;

            if (pLayer != -1 && eLayer != -1)
            {
                Physics2D.IgnoreLayerCollision(pLayer, eLayer, true);
                Physics2D.IgnoreLayerCollision(eLayer, eLayer, true);
                Physics2D.IgnoreLayerCollision(pLayer, pLayer, true);
            }
        }

        protected void CacheStairs()
        {
            var cached = CROW.Environment.StairPlatform.GetCachedStairs();
            if (cached != null && cached.Length > 0)
            {
                if (sceneStairs != cached)
                {
                    sceneStairs = cached;
                    stairsCollisionInitialized = false;
                }
                return;
            }

            if (sceneStairs == null || sceneStairs.Length == 0)
            {
                sceneStairs = UnityEngine.Object.FindObjectsByType<CROW.Environment.StairPlatform>(FindObjectsSortMode.None);
                stairsCollisionInitialized = false;
            }
        }

        public static void CacheOneWayPlatforms()
        {
            if (s_AllSceneOneWays == null || s_AllSceneOneWays.Length == 0)
            {
                var cols = UnityEngine.Object.FindObjectsByType<Collider2D>(FindObjectsSortMode.None);
                var list = new List<Collider2D>();
                for (int i = 0; i < cols.Length; i++)
                {
                    var c = cols[i];
                    if (c != null && c.usedByEffector && !c.isTrigger &&
                        !CROW.Environment.StairPlatform.IsStairCollider(c) &&
                        c.GetComponent<CROW.Environment.StairPlatform>() == null)
                    {
                        list.Add(c);
                    }
                }
                s_AllSceneOneWays = list.ToArray();
            }
        }

        public void BuildNavMeshIfNeeded()
        {
            if (s_NavMeshBuilt && s_NavNodes != null && s_NavNodes.Length > 0 && s_NavLinks != null)
            {
                return;
            }

            CacheStairs();
            CacheOneWayPlatforms();

            var lockdownCheck = UnityEngine.Object.FindFirstObjectByType<CROW.Environment.LockdownDoor>(FindObjectsInactive.Include);
            s_HasTowerDoors = lockdownCheck != null;

            var allCols = UnityEngine.Object.FindObjectsByType<Collider2D>(FindObjectsSortMode.None);
            int gMask = GetGroundLayer().value;

            var rawSurfaces = new List<(float minX, float maxX, float topY, bool isOneWay)>(64);
            var rawOneWays = new List<(float minX, float maxX, float topY, Collider2D col)>(32);

            for (int i = 0; i < allCols.Length; i++)
            {
                var c = allCols[i];
                if (c == null || !c.enabled || !c.gameObject.activeInHierarchy || c.isTrigger) continue;
                if (((1 << c.gameObject.layer) & gMask) == 0) continue;
                if (CROW.Environment.StairPlatform.IsStairCollider(c) || c.GetComponent<CROW.Environment.StairPlatform>() != null) continue;
                if (IsHazardCrumbleOrBreakableCollider(c)) continue;

                // LDtk/Unity Tilemap solid terrain: extract every exposed horizontal plateau segment rather than 1 overall Bounds
                var tm = c.GetComponent<Tilemap>();
                if (tm != null && !c.usedByEffector)
                {
                    tm.CompressBounds();
                    BoundsInt cb = tm.cellBounds;
                    Vector3 cellSz = tm.cellSize;
                    float scaleX = tm.transform.lossyScale.x;
                    float scaleY = tm.transform.lossyScale.y;
                    for (int cy = cb.yMin; cy < cb.yMax; cy++)
                    {
                        int spanStart = int.MinValue;
                        for (int cx = cb.xMin; cx <= cb.xMax; cx++)
                        {
                            bool topExposed = cx < cb.xMax &&
                                              tm.HasTile(new Vector3Int(cx, cy, 0)) &&
                                              !tm.HasTile(new Vector3Int(cx, cy + 1, 0));
                            if (topExposed && spanStart == int.MinValue)
                            {
                                spanStart = cx;
                            }
                            else if (!topExposed && spanStart != int.MinValue)
                            {
                                float sx = tm.CellToWorld(new Vector3Int(spanStart, cy, 0)).x;
                                float ex = tm.CellToWorld(new Vector3Int(cx, cy, 0)).x;
                                float ty = tm.CellToWorld(new Vector3Int(spanStart, cy + 1, 0)).y;
                                float minX = Mathf.Min(sx, ex);
                                float maxX = Mathf.Max(sx, ex);
                                if (maxX - minX >= 0.4f)
                                {
                                    rawSurfaces.Add((minX, maxX, ty, false));
                                }
                                spanStart = int.MinValue;
                            }
                        }
                    }
                    continue;
                }

                if (c is PolygonCollider2D polyCol)
                {
                    Bounds pb = polyCol.bounds;
                    if ((s_HasTowerDoors && pb.max.y >= 110.0f) || c.gameObject.name.Contains("Ceiling") || c.gameObject.name.StartsWith("Lockdown_")) continue;

                    float polyMinX = pb.min.x;
                    float polyMaxX = pb.max.x;
                    if (s_HasTowerDoors && polyMaxX <= 101.6f)
                    {
                        polyMinX = Mathf.Max(polyMinX, GetTowerWestMinX(pb.max.y));
                        polyMaxX = Mathf.Min(polyMaxX, 84.8f);
                    }
                    if (polyMaxX <= polyMinX + 0.4f) continue;

                    LayerMask gLayer = GetGroundLayer();
                    float spanW = polyMaxX - polyMinX;
                    int segCount = Mathf.Max(2, Mathf.CeilToInt(spanW / 1.5f));
                    float segStep = spanW / segCount;
                    for (int s = 0; s < segCount; s++)
                    {
                        float sMinX = polyMinX + s * segStep;
                        float sMaxX = (s == segCount - 1) ? polyMaxX : (sMinX + segStep);
                        float midX = 0.5f * (sMinX + sMaxX);
                        int hitCnt = Physics2D.RaycastNonAlloc(new Vector2(midX, pb.max.y + 0.35f), Vector2.down, s_GroundHitBuffer, pb.size.y + 0.7f, gLayer);
                        for (int h = 0; h < hitCnt; h++)
                        {
                            var hit = s_GroundHitBuffer[h];
                            if (hit.collider == polyCol && hit.normal.y > 0.45f)
                            {
                                rawSurfaces.Add((sMinX, sMaxX, hit.point.y, false));
                                break;
                            }
                        }
                    }
                    continue;
                }

                Bounds b = c.bounds;
                // 천장(Ceiling 오브젝트), 방폭문(Lockdown_) 및 수직 벽면(높이 > 2.0m & 폭 < 1.8m) 제외
                if ((s_HasTowerDoors && b.max.y >= 110.0f) || c.gameObject.name.Contains("Ceiling") || c.gameObject.name.StartsWith("Lockdown_")) continue;
                if (b.size.y > 2.0f && b.size.x < 1.8f) continue;

                // 타워 구역(X < 101.5m)에서는 방폭문/계단실 영역 진입을 막되, 1층(Y < 4.0m)은 시작 지점(Wall_Left)까지 추격 허용
                float nodeMinX = b.min.x;
                float nodeMaxX = b.max.x;
                if (s_HasTowerDoors && nodeMaxX <= 101.6f)
                {
                    nodeMinX = Mathf.Max(nodeMinX, GetTowerWestMinX(b.max.y));
                    nodeMaxX = Mathf.Min(nodeMaxX, 84.8f);
                    if (nodeMaxX <= nodeMinX + 0.4f) continue;
                }

                rawSurfaces.Add((nodeMinX, nodeMaxX, b.max.y, c.usedByEffector));
                // 섹터 간 계단 통로 덮개(SectorLanding)는 방폭문 뒤 계단실 직상방이므로 적 하강(DropOneWay) 대상에서 제외
                if (c.usedByEffector && !c.gameObject.name.Contains("SectorLanding"))
                {
                    rawOneWays.Add((nodeMinX, nodeMaxX, b.max.y, c));
                }
            }

            // 1. 수평 보행 표면(NavSurfaceNode) 정렬 및 병합
            rawSurfaces.Sort((a, b) =>
            {
                int cmpY = a.topY.CompareTo(b.topY);
                return cmpY != 0 ? cmpY : a.minX.CompareTo(b.minX);
            });

            var mergedNodes = new List<NavSurfaceNode>(64);
            for (int i = 0; i < rawSurfaces.Count; i++)
            {
                var cur = rawSurfaces[i];
                bool merged = false;
                for (int j = 0; j < mergedNodes.Count; j++)
                {
                    var node = mergedNodes[j];
                    if (Mathf.Abs(node.surfaceY - cur.topY) <= 0.35f &&
                        cur.minX <= node.maxX + 0.35f &&
                        cur.maxX >= node.minX - 0.35f)
                    {
                        node.minX = Mathf.Min(node.minX, cur.minX);
                        node.maxX = Mathf.Max(node.maxX, cur.maxX);
                        node.hasSolidSurface |= !cur.isOneWay;
                        node.hasOneWaySurface |= cur.isOneWay;
                        mergedNodes[j] = node;
                        merged = true;
                        break;
                    }
                }

                if (!merged)
                {
                    var navSsm = CROW.Environment.StageSectorManager.Instance;
                    int fIdx = (navSsm != null && navSsm.Sectors != null && navSsm.Sectors.Count > 0)
                        ? navSsm.FindSectorIndexForEnemyPosition(new Vector2((cur.minX + cur.maxX) * 0.5f, cur.topY + 0.1f))
                        : Mathf.Max(1, Mathf.FloorToInt((cur.topY + 0.8f) / 9.60f) + 1);
                    mergedNodes.Add(new NavSurfaceNode
                    {
                        id = mergedNodes.Count,
                        floorIndex = fIdx,
                        surfaceY = cur.topY,
                        minX = cur.minX,
                        maxX = cur.maxX,
                        hasSolidSurface = !cur.isOneWay,
                        hasOneWaySurface = cur.isOneWay
                    });
                }
            }

            s_NavNodes = mergedNodes.ToArray();

            // 2. 원웨이 발판 구간(OneWaySpan) 병합
            rawOneWays.Sort((a, b) =>
            {
                int cmpY = a.topY.CompareTo(b.topY);
                return cmpY != 0 ? cmpY : a.minX.CompareTo(b.minX);
            });

            var mergedOneWays = new List<OneWaySpan>(16);
            for (int i = 0; i < rawOneWays.Count; i++)
            {
                var cur = rawOneWays[i];
                bool merged = false;
                for (int j = 0; j < mergedOneWays.Count; j++)
                {
                    var ow = mergedOneWays[j];
                    if (Mathf.Abs(ow.topY - cur.topY) <= 0.25f &&
                        cur.minX <= ow.maxX + 0.25f &&
                        cur.maxX >= ow.minX - 0.25f)
                    {
                        ow.minX = Mathf.Min(ow.minX, cur.minX);
                        ow.maxX = Mathf.Max(ow.maxX, cur.maxX);
                        mergedOneWays[j] = ow;
                        merged = true;
                        break;
                    }
                }

                if (!merged)
                {
                    int uNode = FindSurfaceNodeContaining((cur.minX + cur.maxX) * 0.5f, cur.topY, 0.5f, 0.5f);
                    mergedOneWays.Add(new OneWaySpan
                    {
                        minX = cur.minX,
                        maxX = cur.maxX,
                        topY = cur.topY,
                        upperNodeId = uNode,
                        primaryCollider = cur.col
                    });
                }
            }

            // 3. 층간/구역간 이동 링크(NavLink) 생성
            var links = new List<NavLink>(128);

            // 3-A. 계단 상/하향 링크 (동일 방폭문 구역 내부 계단만 적 이동 허용, 구역 간 봉쇄 계단은 격리)
            if (sceneStairs != null)
            {
                for (int i = 0; i < sceneStairs.Length; i++)
                {
                    var s = sceneStairs[i];
                    if (s == null || s.StairCollider == null) continue;

                    Bounds sb = s.StairCollider.bounds;
                    float bottomX = s.BottomEntryX;
                    float topX = s.AscendDirectionX > 0f ? sb.max.x : sb.min.x;

                    int bNode = FindSurfaceNodeContaining(bottomX, s.BottomY, 1.0f, 0.8f);
                    int tNode = FindSurfaceNodeContaining(topX, s.TopY, 1.0f, 0.8f);

                    if (bNode >= 0 && tNode >= 0 && bNode != tNode && s_NavNodes[bNode].floorIndex == s_NavNodes[tNode].floorIndex)
                    {
                        float stairLen = Vector2.Distance(new Vector2(bottomX, s.BottomY), new Vector2(topX, s.TopY));
                        links.Add(new NavLink
                        {
                            type = NavLinkType.AscendStair,
                            fromNode = bNode,
                            toNode = tNode,
                            entryMinX = bottomX,
                            entryMaxX = bottomX,
                            exitX = topX,
                            cost = stairLen,
                            stair = s
                        });
                        links.Add(new NavLink
                        {
                            type = NavLinkType.DescendStair,
                            fromNode = tNode,
                            toNode = bNode,
                            entryMinX = topX,
                            entryMaxX = topX,
                            exitX = bottomX,
                            cost = stairLen,
                            stair = s
                        });
                    }
                }
            }

            // 3-B. 원웨이 발판 상향 점프 및 하향 드롭 링크
            for (int i = 0; i < mergedOneWays.Count; i++)
            {
                var ow = mergedOneWays[i];
                if (ow.upperNodeId < 0) continue;

                var upperNode = s_NavNodes[ow.upperNodeId];
                // 인접 솔리드 바닥 슬래브 모서리에 머리가 부딪히지 않도록 0.58m 안전 여유 확보
                float leftMargin = (ow.minX > upperNode.minX + 0.1f) ? 0.58f : 0.35f;
                float rightMargin = (ow.maxX < upperNode.maxX - 0.1f) ? 0.58f : 0.35f;
                float midX = (ow.minX + ow.maxX) * 0.5f;
                float safeMinX = Mathf.Min(ow.minX + leftMargin, midX);
                float safeMaxX = Mathf.Max(ow.maxX - rightMargin, midX);

                for (int n = 0; n < s_NavNodes.Length; n++)
                {
                    if (n == ow.upperNodeId) continue;
                    var lowerNode = s_NavNodes[n];
                    if (lowerNode.floorIndex != upperNode.floorIndex) continue;
                    float dy = ow.topY - lowerNode.surfaceY;
                    if (dy <= 0.35f) continue;

                    float overlapMin = Mathf.Max(safeMinX, lowerNode.minX + 0.35f);
                    float overlapMax = Mathf.Min(safeMaxX, lowerNode.maxX - 0.35f);

                    if (overlapMax >= overlapMin)
                    {
                        float testX = (overlapMin + overlapMax) * 0.5f;
                        // 중간에 다른 층 바닥이 가로막고 있는지 확인 (가장 바로 아래 있는 층만 직결)
                        if (FindHighestNodeBelow(testX, ow.topY - 0.3f) == n)
                        {
                            links.Add(new NavLink
                            {
                                type = NavLinkType.DropOneWay,
                                fromNode = ow.upperNodeId,
                                toNode = n,
                                entryMinX = overlapMin,
                                entryMaxX = overlapMax,
                                exitX = testX,
                                cost = dy * 1.35f + 0.9f,
                                platform = ow.primaryCollider
                            });

                            if (dy <= maxJumpHeight)
                            {
                                links.Add(new NavLink
                                {
                                    type = NavLinkType.JumpOneWay,
                                    fromNode = n,
                                    toNode = ow.upperNodeId,
                                    entryMinX = overlapMin,
                                    entryMaxX = overlapMax,
                                    exitX = testX,
                                    cost = dy * 1.75f + 1.6f,
                                    platform = ow.primaryCollider
                                });
                            }
                        }
                    }
                    else if (dy <= maxJumpHeight)
                    {
                        // 원웨이 발판 바로 아래가 계단 구멍일 때 인접 평지 모서리에서 대각선 점프/드롭 지원
                        if (Mathf.Abs(lowerNode.maxX - ow.minX) <= 0.65f)
                        {
                            float jumpFromX = lowerNode.maxX - 0.3f;
                            float landOnX = safeMinX;
                            links.Add(new NavLink
                            {
                                type = NavLinkType.JumpOneWay,
                                fromNode = n,
                                toNode = ow.upperNodeId,
                                entryMinX = jumpFromX,
                                entryMaxX = jumpFromX,
                                exitX = landOnX,
                                cost = dy * 1.25f + 1.0f,
                                platform = ow.primaryCollider
                            });
                            links.Add(new NavLink
                            {
                                type = NavLinkType.DropOneWay,
                                fromNode = ow.upperNodeId,
                                toNode = n,
                                entryMinX = safeMinX,
                                entryMaxX = safeMinX,
                                exitX = jumpFromX,
                                cost = dy * 0.9f + 1.0f,
                                platform = ow.primaryCollider
                            });
                        }
                        else if (Mathf.Abs(lowerNode.minX - ow.maxX) <= 0.65f)
                        {
                            float jumpFromX = lowerNode.minX + 0.3f;
                            float landOnX = safeMaxX;
                            links.Add(new NavLink
                            {
                                type = NavLinkType.JumpOneWay,
                                fromNode = n,
                                toNode = ow.upperNodeId,
                                entryMinX = jumpFromX,
                                entryMaxX = jumpFromX,
                                exitX = landOnX,
                                cost = dy * 1.25f + 1.0f,
                                platform = ow.primaryCollider
                            });
                            links.Add(new NavLink
                            {
                                type = NavLinkType.DropOneWay,
                                fromNode = ow.upperNodeId,
                                toNode = n,
                                entryMinX = safeMaxX,
                                entryMaxX = safeMaxX,
                                exitX = jumpFromX,
                                cost = dy * 0.9f + 1.0f,
                                platform = ow.primaryCollider
                            });
                        }
                    }
                }
            }

            // 3-C. 단차/절벽 낙하(DropLedge) 링크 (추락 위험/무너지는 발판 구역 및 복귀 불가 고낙차 제외)
            var hazardList = new List<HazardZoneRect>(16);
            var bridges = UnityEngine.Object.FindObjectsByType<CROW.Environment.SlumCrumblingBridge>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < bridges.Length; i++)
            {
                if (bridges[i] == null) continue;
                var bCol = bridges[i].GetComponent<Collider2D>();
                Bounds hb = bCol != null ? bCol.bounds : new Bounds(bridges[i].transform.position, new Vector3(4f, 0.5f, 0f));
                hazardList.Add(new HazardZoneRect { minX = hb.min.x - 10f, maxX = hb.max.x + 10f, topY = hb.max.y - 0.5f });
            }
            var breakables = UnityEngine.Object.FindObjectsByType<CROW.Environment.SlumBreakableFloor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < breakables.Length; i++)
            {
                if (breakables[i] == null) continue;
                var bCol = breakables[i].GetComponent<Collider2D>();
                Bounds hb = bCol != null ? bCol.bounds : new Bounds(breakables[i].transform.position, new Vector3(4f, 0.5f, 0f));
                hazardList.Add(new HazardZoneRect { minX = hb.min.x - 6f, maxX = hb.max.x + 6f, topY = hb.max.y - 0.5f });
            }
            var lowerZones = UnityEngine.Object.FindObjectsByType<CROW.Environment.SlumLowerZoneController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < lowerZones.Length; i++)
            {
                if (lowerZones[i] == null) continue;
                hazardList.Add(new HazardZoneRect
                {
                    minX = lowerZones[i].EntryZoneMin.x - 2f,
                    maxX = lowerZones[i].EntryZoneMax.x + 2f,
                    topY = lowerZones[i].EntryZoneMax.y + 0.5f
                });
            }
            s_HazardDropZones = hazardList.ToArray();

            for (int u = 0; u < s_NavNodes.Length; u++)
            {
                var upper = s_NavNodes[u];
                if (s_HasTowerDoors && upper.floorIndex <= 1) continue;

                // 좌측 끝단 낙하
                float leftDropX = upper.minX - 0.45f;
                int leftLower = FindHighestNodeBelow(leftDropX, upper.surfaceY - 0.3f);
                if (leftLower >= 0 && leftLower != u && s_NavNodes[leftLower].floorIndex == upper.floorIndex && !HasStairAtEdge(upper.minX, upper.surfaceY))
                {
                    float dy = upper.surfaceY - s_NavNodes[leftLower].surfaceY;
                    if (dy <= maxJumpHeight && !IsPointAboveHazardPitZone(leftDropX, upper.surfaceY))
                    {
                        links.Add(new NavLink
                        {
                            type = NavLinkType.DropLedge,
                            fromNode = u,
                            toNode = leftLower,
                            entryMinX = upper.minX + 0.2f,
                            entryMaxX = upper.minX + 0.2f,
                            exitX = leftDropX,
                            cost = dy * 0.9f + 0.5f
                        });
                    }
                }

                // 우측 끝단 낙하
                float rightDropX = upper.maxX + 0.45f;
                int rightLower = FindHighestNodeBelow(rightDropX, upper.surfaceY - 0.3f);
                if (rightLower >= 0 && rightLower != u && s_NavNodes[rightLower].floorIndex == upper.floorIndex && !HasStairAtEdge(upper.maxX, upper.surfaceY))
                {
                    float dy = upper.surfaceY - s_NavNodes[rightLower].surfaceY;
                    if (dy <= maxJumpHeight && !IsPointAboveHazardPitZone(rightDropX, upper.surfaceY))
                    {
                        links.Add(new NavLink
                        {
                            type = NavLinkType.DropLedge,
                            fromNode = u,
                            toNode = rightLower,
                            entryMinX = upper.maxX - 0.2f,
                            entryMaxX = upper.maxX - 0.2f,
                            exitX = rightDropX,
                            cost = dy * 0.9f + 0.5f
                        });
                    }
                }
            }

            // 3-D. 지형 단차 상향 점프(Step-Up) 링크 (계단식 고저차 지형 등반용)
            for (int u = 0; u < s_NavNodes.Length; u++)
            {
                var upper = s_NavNodes[u];
                for (int l = 0; l < s_NavNodes.Length; l++)
                {
                    if (u == l) continue;
                    var lower = s_NavNodes[l];
                    if (lower.floorIndex != upper.floorIndex) continue;

                    float dy = upper.surfaceY - lower.surfaceY;
                    if (dy < 0.35f || dy > maxJumpHeight) continue;

                    // lower 우측 끝단 -> upper 좌측 단차 위로 점프
                    if (lower.maxX <= upper.minX + 0.35f && upper.minX - lower.maxX <= 1.6f)
                    {
                        float jumpFromX = Mathf.Max(lower.minX + 0.3f, lower.maxX - 0.65f);
                        float landX = Mathf.Min(upper.maxX - 0.3f, upper.minX + 0.65f);
                        links.Add(new NavLink
                        {
                            type = NavLinkType.JumpOneWay,
                            fromNode = l,
                            toNode = u,
                            entryMinX = jumpFromX,
                            entryMaxX = jumpFromX,
                            exitX = landX,
                            cost = dy * 1.2f + 0.8f
                        });
                    }
                    // lower 좌측 끝단 -> upper 우측 단차 위로 점프
                    if (lower.minX >= upper.maxX - 0.35f && lower.minX - upper.maxX <= 1.6f)
                    {
                        float jumpFromX = Mathf.Min(lower.maxX - 0.3f, lower.minX + 0.65f);
                        float landX = Mathf.Max(upper.minX + 0.3f, upper.maxX - 0.65f);
                        links.Add(new NavLink
                        {
                            type = NavLinkType.JumpOneWay,
                            fromNode = l,
                            toNode = u,
                            entryMinX = jumpFromX,
                            entryMaxX = jumpFromX,
                            exitX = landX,
                            cost = dy * 1.2f + 0.8f
                        });
                    }
                }
            }

            // 3-E. 인접 언덕/평지 지형 노드 간 WalkFlat 연결 (연속된 언덕 경사 구간 횡단용)
            for (int i = 0; i < s_NavNodes.Length; i++)
            {
                var nodeA = s_NavNodes[i];
                for (int j = i + 1; j < s_NavNodes.Length; j++)
                {
                    var nodeB = s_NavNodes[j];
                    if (nodeA.floorIndex != nodeB.floorIndex) continue;

                    float dy = Mathf.Abs(nodeA.surfaceY - nodeB.surfaceY);
                    if (dy > 1.25f) continue;

                    // 고저차가 있는 원웨이 발판은 평지 보행으로 오인 연결하지 않고 점프/하강 링크(3-B)만 사용
                    if ((!nodeA.hasSolidSurface || !nodeB.hasSolidSurface) && dy > 0.35f) continue;

                    float overlapMin = Mathf.Max(nodeA.minX, nodeB.minX);
                    float overlapMax = Mathf.Min(nodeA.maxX, nodeB.maxX);
                    if (overlapMin < overlapMax - 0.15f && dy > 0.25f) continue;
                    float gapX = overlapMin <= overlapMax ? 0f : (overlapMin - overlapMax);
                    if (gapX > 1.65f) continue;

                    if (gapX > 0.65f)
                    {
                        float gapLeft = nodeA.maxX < nodeB.minX ? nodeA.maxX : nodeB.maxX;
                        float gapRight = nodeA.maxX < nodeB.minX ? nodeB.minX : nodeA.minX;
                        float gapMidX = 0.5f * (gapLeft + gapRight);
                        float maxY = Mathf.Max(nodeA.surfaceY, nodeB.surfaceY);
                        float minY = Mathf.Min(nodeA.surfaceY, nodeB.surfaceY);
                        int groundHits = Physics2D.RaycastNonAlloc(
                            new Vector2(gapMidX, maxY + 0.45f),
                            Vector2.down,
                            s_GroundHitBuffer,
                            (maxY - minY) + 1.0f,
                            GetGroundLayer());
                        bool hasContinuousGround = false;
                        for (int h = 0; h < groundHits; h++)
                        {
                            var gh = s_GroundHitBuffer[h];
                            if (gh.collider == null || gh.collider.isTrigger) continue;
                            if (CROW.Environment.StairPlatform.IsStairCollider(gh.collider)) continue;
                            if (gh.normal.y > 0.45f && gh.point.y >= minY - 0.35f)
                            {
                                hasContinuousGround = true;
                                break;
                            }
                        }
                        if (!hasContinuousGround) continue;
                    }

                    float entryAtoB = overlapMin <= overlapMax
                        ? 0.5f * (overlapMin + overlapMax)
                        : (nodeA.maxX < nodeB.minX ? nodeA.maxX - 0.1f : nodeA.minX + 0.1f);
                    float exitAtoB = overlapMin <= overlapMax
                        ? entryAtoB
                        : (nodeA.maxX < nodeB.minX ? nodeB.minX + 0.1f : nodeB.maxX - 0.1f);
                    float linkCost = dy * 0.5f + gapX + 0.1f;

                    links.Add(new NavLink
                    {
                        type = NavLinkType.WalkFlat,
                        fromNode = i,
                        toNode = j,
                        entryMinX = entryAtoB,
                        entryMaxX = entryAtoB,
                        exitX = exitAtoB,
                        cost = linkCost
                    });
                    links.Add(new NavLink
                    {
                        type = NavLinkType.WalkFlat,
                        fromNode = j,
                        toNode = i,
                        entryMinX = exitAtoB,
                        entryMaxX = exitAtoB,
                        exitX = entryAtoB,
                        cost = linkCost
                    });
                }
            }

            // 계단문(EnemyStairDoor) 쌍 -> 양방향 포탈 NavLink 등록 (동일 섹터 내부로만 연결)
            var stairDoors = CROW.Environment.EnemyStairDoor.GetCachedDoors();
            var navSectorMgr = CROW.Environment.StageSectorManager.Instance;
            if (stairDoors != null)
            {
                for (int i = 0; i < stairDoors.Length; i++)
                {
                    var door = stairDoors[i];
                    if (door == null || !door.gameObject.activeInHierarchy) continue;
                    var paired = door.PairedDoor;
                    if (paired == null || paired == door || !paired.gameObject.activeInHierarchy) continue;

                    if (navSectorMgr != null && navSectorMgr.Sectors != null && navSectorMgr.Sectors.Count > 0)
                    {
                        int doorSec = navSectorMgr.FindSectorIndexForEnemyPosition(new Vector2(door.EntryX, door.FloorY + 0.1f));
                        int pairedSec = navSectorMgr.FindSectorIndexForEnemyPosition(new Vector2(paired.EntryX, paired.FloorY + 0.1f));
                        if (doorSec != pairedSec) continue;
                    }

                    int fromNode = FindNavNodeIndexAt(s_NavNodes, door.EntryX, door.FloorY);
                    int toNode = FindNavNodeIndexAt(s_NavNodes, paired.EntryX, paired.FloorY);
                    if (fromNode < 0 || toNode < 0 || fromNode == toNode) continue;

                    links.Add(new NavLink
                    {
                        type = NavLinkType.UseStairDoor,
                        fromNode = fromNode,
                        toNode = toNode,
                        entryMinX = door.EntryX,
                        entryMaxX = door.EntryX,
                        exitX = paired.EntryX,
                        cost = Mathf.Clamp(door.TravelDuration * 1.5f + 0.45f, 0.9f, 1.6f),
                        stairDoor = door
                    });
                }
            }

            s_NavLinks = links.ToArray();
            s_NavMeshBuilt = true;
        }

        public static void InvalidateNavMesh()
        {
            s_NavMeshBuilt = false;
        }

        private static int FindNavNodeIndexAt(NavSurfaceNode[] nodes, float x, float y)
        {
            if (nodes == null) return -1;
            int bestIdx = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < nodes.Length; i++)
            {
                float dy = Mathf.Abs(nodes[i].surfaceY - y);
                if (dy > 0.75f) continue;

                float dx = 0f;
                if (x < nodes[i].minX) dx = nodes[i].minX - x;
                else if (x > nodes[i].maxX) dx = x - nodes[i].maxX;

                if (dx > 0.5f) continue;

                float score = dy + dx * 2.0f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        private bool HasStairAtEdge(float edgeX, float edgeY)
        {
            if (sceneStairs == null) return false;
            for (int i = 0; i < sceneStairs.Length; i++)
            {
                var s = sceneStairs[i];
                if (s == null || s.StairCollider == null) continue;
                Bounds sb = s.StairCollider.bounds;
                float topX = s.AscendDirectionX > 0f ? sb.max.x : sb.min.x;
                if (Mathf.Abs(topX - edgeX) <= 0.6f && Mathf.Abs(s.TopY - edgeY) <= 0.6f) return true;
                if (Mathf.Abs(s.BottomEntryX - edgeX) <= 0.6f && Mathf.Abs(s.BottomY - edgeY) <= 0.6f) return true;
            }
            return false;
        }

        private static int FindSurfaceNodeContaining(float x, float y, float tolX, float tolY)
        {
            if (s_NavNodes == null) return -1;
            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < s_NavNodes.Length; i++)
            {
                var n = s_NavNodes[i];
                if (Mathf.Abs(n.surfaceY - y) <= tolY && x >= n.minX - tolX && x <= n.maxX + tolX)
                {
                    float d = Mathf.Abs(n.surfaceY - y);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = i;
                    }
                }
            }
            return best;
        }

        private static int FindHighestNodeBelow(float x, float maxY)
        {
            if (s_NavNodes == null) return -1;
            int best = -1;
            float highestY = float.MinValue;
            for (int i = 0; i < s_NavNodes.Length; i++)
            {
                var n = s_NavNodes[i];
                if (n.surfaceY <= maxY && x >= n.minX - 0.35f && x <= n.maxX + 0.35f)
                {
                    if (n.surfaceY > highestY)
                    {
                        highestY = n.surfaceY;
                        best = i;
                    }
                }
            }
            return best;
        }

        /// <summary>
        /// 액터(플레이어 또는 적)의 발 좌표를 기준으로 현재 속한 층/구역 노드(NavSurfaceNode) 인덱스를 반환합니다.
        /// 제자리 점프 중일 때도 발 아래 가장 가까운 바닥 노드를 인식하여 허위 층 변경을 방지합니다.
        /// </summary>
        private int GetNodeForActor(Vector2 feetPos, ref int lastNodeId)
        {
            BuildNavMeshIfNeeded();
            if (s_NavNodes == null || s_NavNodes.Length == 0) return -1;

            // 1) 발 바로 아래(feetPos.y + 0.45m 이하)에 존재하는 가장 높은 보행 표면 탐색
            int bestBelow = FindHighestNodeBelow(feetPos.x, feetPos.y + 0.45f);
            if (bestBelow >= 0)
            {
                lastNodeId = bestBelow;
                return bestBelow;
            }

            // 2) 만약 계단 구멍 위 허공 등을 지나는 중이라면 이전 유효 노드 또는 가장 가까운 노드 반환
            if (lastNodeId >= 0 && lastNodeId < s_NavNodes.Length)
            {
                var prev = s_NavNodes[lastNodeId];
                if (Mathf.Abs(feetPos.y - prev.surfaceY) <= 3.2f &&
                    feetPos.x >= prev.minX - 2.5f && feetPos.x <= prev.maxX + 2.5f)
                {
                    return lastNodeId;
                }
            }

            int closest = 0;
            float bestScore = float.MaxValue;
            for (int i = 0; i < s_NavNodes.Length; i++)
            {
                var n = s_NavNodes[i];
                float dx = feetPos.x < n.minX ? (n.minX - feetPos.x) : (feetPos.x > n.maxX ? (feetPos.x - n.maxX) : 0f);
                float dy = Mathf.Abs(feetPos.y - n.surfaceY) * 2.5f;
                float score = dx + dy;
                if (score < bestScore)
                {
                    bestScore = score;
                    closest = i;
                }
            }
            lastNodeId = closest;
            return closest;
        }

        /// <summary>
        /// 플레이어가 현재 계단에 위치해 있는지 판별합니다.
        /// </summary>
        public bool TryGetPlayerStair(out CROW.Environment.StairPlatform playerStair)
        {
            playerStair = null;
            FindPlayerIfNeeded();
            if (playerTransform == null) return false;

            if (cachedPlayerMovement == null)
            {
                cachedPlayerMovement = playerTransform.GetComponent<PlayerMovement>();
            }

            if (cachedPlayerMovement != null && cachedPlayerMovement.IsClimbingStairs && cachedPlayerMovement.ActiveStair != null)
            {
                playerStair = cachedPlayerMovement.ActiveStair;
                return true;
            }

            // 계단 경사면 중간에 서 있는 경우도 계단 위치로 인식
            CacheStairs();
            if (sceneStairs != null)
            {
                Vector2 pPos = playerTransform.position;
                for (int i = 0; i < sceneStairs.Length; i++)
                {
                    var s = sceneStairs[i];
                    if (s == null || s.StairCollider == null) continue;
                    Bounds sb = s.StairCollider.bounds;
                    if (pPos.x >= sb.min.x + 0.3f && pPos.x <= sb.max.x - 0.3f &&
                        pPos.y > s.BottomY + 0.35f && pPos.y < s.TopY - 0.35f)
                    {
                        float surfY = s.GetSurfaceYAt(pPos.x);
                        if (Mathf.Abs(pPos.y - surfY) <= 0.35f)
                        {
                            playerStair = s;
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 플레이어와 적이 서로 다른 층/구역(또는 다른 계단 상태)에 있어 내비게이션 경로 이동이 필요한지 반환합니다.
        /// - 플레이어가 계단에 있으면: 적도 같은 계단에서 근접한 경우가 아니면 경로 추적 수행
        /// - 플레이어가 일반 층에 있으면: 층/구역 노드(NavSurfaceNode)가 다를 때 경로 추적 수행 (동일 층 제자리 점프 시에는 동일 층 유지)
        /// </summary>
        public bool IsOnDifferentNavigationZone()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return false;

            if (TryGetPlayerStair(out var playerStair))
            {
                if (isClimbingStairs && activeStair == playerStair)
                {
                    return Mathf.Abs(playerTransform.position.y - transform.position.y) > 1.1f;
                }
                return true;
            }

            if (isClimbingStairs || isUsingStairDoor || (isJumping && hasJumpTarget) || dropThroughTimer > 0f)
            {
                return true;
            }

            int enemyNode = GetNodeForActor(transform.position, ref lastEnemyNodeId);
            int playerNode = GetNodeForActor(playerTransform.position, ref lastPlayerNodeId);
            if (enemyNode < 0 || playerNode < 0)
            {
                return Mathf.Abs(playerTransform.position.y - transform.position.y) > 0.55f;
            }

            if (enemyNode == playerNode) return false;

            float actorDy = Mathf.Abs(playerTransform.position.y - transform.position.y);
            if (AreNodesWalkConnectedSameFloor(enemyNode, playerNode, actorDy))
            {
                return false;
            }

            return true;
        }

        private static bool AreNodesWalkConnectedSameFloor(int startNode, int targetNode, float actorVerticalDelta)
        {
            if (s_NavNodes == null || s_NavLinks == null) return false;
            int nCount = s_NavNodes.Length;
            if (startNode < 0 || startNode >= nCount || targetNode < 0 || targetNode >= nCount) return false;
            if (startNode == targetNode) return true;
            if (actorVerticalDelta > 1.05f) return false;
            if (s_NavNodes[startNode].floorIndex != s_NavNodes[targetNode].floorIndex) return false;
            if (Mathf.Abs(s_NavNodes[startNode].surfaceY - s_NavNodes[targetNode].surfaceY) > 1.05f) return false;

            if (s_WalkConnectedVisited.Length < nCount)
            {
                s_WalkConnectedVisited = new bool[nCount + 8];
                s_WalkConnectedQueue = new int[nCount + 8];
            }

            for (int i = 0; i < nCount; i++)
            {
                s_WalkConnectedVisited[i] = false;
            }

            int head = 0;
            int tail = 0;
            s_WalkConnectedVisited[startNode] = true;
            s_WalkConnectedQueue[tail++] = startNode;

            while (head < tail)
            {
                int u = s_WalkConnectedQueue[head++];
                for (int l = 0; l < s_NavLinks.Length; l++)
                {
                    var link = s_NavLinks[l];
                    if (link.type != NavLinkType.WalkFlat || link.fromNode != u) continue;
                    int v = link.toNode;
                    if (v < 0 || v >= nCount || s_WalkConnectedVisited[v]) continue;
                    if (Mathf.Abs(s_NavNodes[v].surfaceY - s_NavNodes[startNode].surfaceY) > 1.25f) continue;
                    if (v == targetNode) return true;
                    s_WalkConnectedVisited[v] = true;
                    s_WalkConnectedQueue[tail++] = v;
                }
            }

            return false;
        }

        /// <summary>
        /// 2D NavMesh 그래프 상에서 Dijkstra 최단 경로 탐색을 수행하여 현재 노드에서 취해야 할 첫 번째 링크 인덱스를 반환합니다.
        /// </summary>
        private int FindBestLinkOnNavMesh(int startNode, float startX, int targetNode, float targetX)
        {
            if (s_NavNodes == null || s_NavLinks == null) return -1;
            int nCount = s_NavNodes.Length;
            if (startNode < 0 || startNode >= nCount || targetNode < 0 || targetNode >= nCount) return -1;
            if (startNode == targetNode) return -1;

            if (s_DijkstraDist.Length < nCount)
            {
                s_DijkstraDist = new float[nCount + 8];
                s_DijkstraPosX = new float[nCount + 8];
                s_DijkstraFirstLink = new int[nCount + 8];
                s_DijkstraVisited = new bool[nCount + 8];
            }

            for (int i = 0; i < nCount; i++)
            {
                s_DijkstraDist[i] = float.MaxValue;
                s_DijkstraPosX[i] = 0f;
                s_DijkstraFirstLink[i] = -1;
                s_DijkstraVisited[i] = false;
            }

            s_DijkstraDist[startNode] = 0f;
            s_DijkstraPosX[startNode] = startX;

            for (int iter = 0; iter < nCount; iter++)
            {
                int u = -1;
                float bestD = float.MaxValue;
                for (int i = 0; i < nCount; i++)
                {
                    if (!s_DijkstraVisited[i] && s_DijkstraDist[i] < bestD)
                    {
                        bestD = s_DijkstraDist[i];
                        u = i;
                    }
                }

                if (u < 0 || u == targetNode) break;
                s_DijkstraVisited[u] = true;

                float curX = s_DijkstraPosX[u];
                for (int l = 0; l < s_NavLinks.Length; l++)
                {
                    var link = s_NavLinks[l];
                    if (link.fromNode != u) continue;

                    int v = link.toNode;
                    if (v < 0 || v >= nCount) continue;

                    float refX = (v == targetNode) ? targetX : (curX + targetX) * 0.5f;
                    float entryX = Mathf.Clamp(refX, link.entryMinX, link.entryMaxX);
                    float exitX = (link.entryMinX < link.entryMaxX) ? entryX : link.exitX;

                    float walkCost = Mathf.Abs(curX - entryX);
                    float doorCooldownPenalty = (u == startNode && link.type == NavLinkType.UseStairDoor && stairDoorCooldownTimer > 0f) ? 15.0f : 0f;
                    float newDist = s_DijkstraDist[u] + walkCost + link.cost + doorCooldownPenalty;
                    if (v == targetNode)
                    {
                        newDist += Mathf.Abs(targetX - exitX);
                    }

                    if (newDist < s_DijkstraDist[v])
                    {
                        s_DijkstraDist[v] = newDist;
                        s_DijkstraPosX[v] = exitX;
                        s_DijkstraFirstLink[v] = (u == startNode) ? l : s_DijkstraFirstLink[u];
                    }
                }
            }

            return s_DijkstraFirstLink[targetNode];
        }

        public Collider2D GetCurrentOneWayPlatform()
        {
            EnsureComponents();
            if (bodyCollider == null) return null;

            Vector2 scanCenter = (Vector2)transform.position + new Vector2(0f, 0.05f);
            Vector2 scanSize = new Vector2(bodyCollider.size.x + 0.1f, 0.5f);
            int count = Physics2DQuery.OverlapBox(scanCenter, scanSize, 0f, s_PlatformBuffer, GetGroundLayer());
            for (int i = 0; i < count; i++)
            {
                Collider2D col = s_PlatformBuffer[i];
                if (col == null || col == bodyCollider || col.isTrigger) continue;
                if (col.usedByEffector && !CROW.Environment.StairPlatform.IsStairCollider(col) && !col.gameObject.name.Contains("SectorLanding"))
                {
                    return col;
                }
            }
            return null;
        }

        public bool TryDropThroughPlatform()
        {
            EnsureComponents();
            if (bodyCollider == null) return false;
            if (dropThroughTimer > 0f) return true;

            Vector2 scanCenter = (Vector2)transform.position + new Vector2(0f, 0.05f);
            Vector2 directScanSize = new Vector2(bodyCollider.size.x + 0.2f, 0.5f);
            int count = Physics2DQuery.OverlapBox(scanCenter, directScanSize, 0f, s_PlatformBuffer, GetGroundLayer());

            bool foundDropTarget = false;
            for (int i = 0; i < count; i++)
            {
                Collider2D col = s_PlatformBuffer[i];
                if (col == null || col == bodyCollider || col.isTrigger || col.transform.IsChildOf(transform)) continue;
                if (col.usedByEffector && !CROW.Environment.StairPlatform.IsStairCollider(col) && !col.gameObject.name.Contains("SectorLanding"))
                {
                    IgnorePlatformTemporarily(col);
                    foundDropTarget = true;
                }
            }

            if (!foundDropTarget) return false;

            Vector2 adjacentScanSize = new Vector2(bodyCollider.size.x + 2.5f, 0.5f);
            int adjCount = Physics2DQuery.OverlapBox(scanCenter, adjacentScanSize, 0f, s_PlatformBuffer, GetGroundLayer());
            for (int i = 0; i < adjCount; i++)
            {
                Collider2D adjCol = s_PlatformBuffer[i];
                if (adjCol != null && adjCol != bodyCollider && !adjCol.isTrigger &&
                    adjCol.usedByEffector && !CROW.Environment.StairPlatform.IsStairCollider(adjCol) && !adjCol.gameObject.name.Contains("SectorLanding"))
                {
                    IgnorePlatformTemporarily(adjCol);
                }
            }

            dropThroughTimer = 0.55f;
            dropThroughCooldownTimer = 1.0f;

            if (rb != null)
            {
                rb.gravityScale = defaultGravityScale;
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, Mathf.Min(rb.linearVelocity.y, -4.0f));
            }

            return true;
        }

        private void IgnorePlatformTemporarily(Collider2D platformCol)
        {
            if (platformCol == null || bodyCollider == null) return;
            Physics2D.IgnoreCollision(bodyCollider, platformCol, true);
            if (!droppedPlatforms.Contains(platformCol))
            {
                droppedPlatforms.Add(platformCol);
            }
        }

        public void UpdateDropThroughTimer()
        {
            if (dropThroughCooldownTimer > 0f)
            {
                dropThroughCooldownTimer -= Time.deltaTime;
            }

            if (dropThroughTimer > 0f)
            {
                dropThroughTimer -= Time.deltaTime;

                if (droppedPlatforms.Count > 0)
                {
                    float feetY = transform.position.y;
                    bool allBelow = true;
                    for (int i = 0; i < droppedPlatforms.Count; i++)
                    {
                        if (droppedPlatforms[i] != null && feetY >= droppedPlatforms[i].bounds.min.y - 0.1f)
                        {
                            allBelow = false;
                            break;
                        }
                    }
                    if (allBelow && dropThroughTimer < 0.35f)
                    {
                        RestoreDroppedPlatforms();
                        return;
                    }
                }

                if (dropThroughTimer <= 0f)
                {
                    RestoreDroppedPlatforms();
                }
            }
        }

        public void RestoreDroppedPlatforms()
        {
            if (bodyCollider != null && droppedPlatforms.Count > 0)
            {
                for (int i = 0; i < droppedPlatforms.Count; i++)
                {
                    if (droppedPlatforms[i] != null)
                    {
                        Physics2D.IgnoreCollision(bodyCollider, droppedPlatforms[i], false);
                    }
                }
            }
            droppedPlatforms.Clear();
            dropThroughTimer = 0f;
        }

        private void RestoreStairOrJumpIgnoredPlatforms()
        {
            if (bodyCollider != null && stairOrJumpIgnoredPlatforms.Count > 0)
            {
                for (int i = 0; i < stairOrJumpIgnoredPlatforms.Count; i++)
                {
                    Collider2D plat = stairOrJumpIgnoredPlatforms[i];
                    if (plat != null && !droppedPlatforms.Contains(plat))
                    {
                        Physics2D.IgnoreCollision(bodyCollider, plat, false);
                    }
                }
            }
            stairOrJumpIgnoredPlatforms.Clear();
        }

        public bool CheckIsGrounded()
        {
            if (isClimbingStairs) return true;
            EnsureComponents();
            if (bodyCollider == null) return false;

            Vector2 boxCenter = new Vector2(bodyCollider.bounds.center.x, bodyCollider.bounds.min.y - 0.04f);
            Vector2 boxSize = new Vector2(bodyCollider.size.x * 0.85f, 0.16f);

            int count = Physics2DQuery.OverlapBox(boxCenter, boxSize, 0f, s_PlatformBuffer, GetGroundLayer());
            for (int i = 0; i < count; i++)
            {
                var col = s_PlatformBuffer[i];
                if (col == null || col == bodyCollider || col.isTrigger) continue;
                if (droppedPlatforms.Contains(col)) continue;
                if (Physics2D.GetIgnoreCollision(bodyCollider, col)) continue;

                // 원웨이 발판을 위로 뚫고 점프 상승 중일 때는 착지로 오인하지 않음
                if (col.usedByEffector && !CROW.Environment.StairPlatform.IsStairCollider(col))
                {
                    if (rb != null && rb.linearVelocity.y > 0.2f) continue;
                }

                return true;
            }
            return false;
        }

        public bool HasSolidCeilingAbove(float checkDist)
        {
            EnsureComponents();
            if (bodyCollider == null) return false;

            float halfW = bodyCollider.size.x * 0.44f;
            float topY = bodyCollider.bounds.max.y + 0.05f;
            float centerX = bodyCollider.bounds.center.x;
            float castDist = Mathf.Max(checkDist - bodyCollider.size.y, 0.5f);
            LayerMask mask = GetGroundLayer();

            for (int r = -1; r <= 1; r++)
            {
                Vector2 origin = new Vector2(centerX + r * halfW, topY);
                int hitCount = Physics2D.RaycastNonAlloc(origin, Vector2.up, s_WallHitBuffer, castDist, mask);
                for (int i = 0; i < hitCount; i++)
                {
                    var hit = s_WallHitBuffer[i];
                    if (hit.collider == null || hit.collider == bodyCollider || hit.collider.isTrigger) continue;
                    if (droppedPlatforms.Contains(hit.collider)) continue;
                    if (Physics2D.GetIgnoreCollision(bodyCollider, hit.collider)) continue;

                    // 원웨이 발판 및 계단은 관통 통과 가능하므로 솔리드 천장이 아님
                    if (hit.collider.usedByEffector) continue;
                    if (CROW.Environment.StairPlatform.IsStairCollider(hit.collider) ||
                        hit.collider.GetComponent<CROW.Environment.StairPlatform>() != null) continue;

                    return true;
                }
            }
            return false;
        }

        public bool TryJump(float targetHeightDelta, float targetHorizontalVelocity)
        {
            if (isClimbingStairs) return false;
            if (jumpCooldownTimer > 0f) return false;
            if (!CheckIsGrounded()) return false;

            EnsureComponents();
            if (rb == null) return false;

            // 도달 목표 높이에 안전 여유치 0.45m를 더해 상부 발판 상단면을 확실히 넘도록 체공 포물선 산출
            float neededHeight = Mathf.Clamp(targetHeightDelta + 0.45f, 1.2f, maxJumpHeight + 0.45f);
            float gravity = Mathf.Abs(Physics2D.gravity.y * defaultGravityScale);
            if (gravity <= 0.01f) gravity = 34.335f;

            float vy = Mathf.Sqrt(2f * gravity * neededHeight);
            vy = Mathf.Clamp(vy, 11.5f, 17.5f);

            isJumping = true;
            jumpCooldownTimer = jumpCooldown;

            rb.gravityScale = defaultGravityScale;
            rb.linearVelocity = new Vector2(targetHorizontalVelocity, vy);
            return true;
        }

        public void UpdateJumpState()
        {
            if (jumpCooldownTimer > 0f)
            {
                jumpCooldownTimer -= Time.deltaTime;
            }

            if (isJumping && rb != null && rb.linearVelocity.y <= 0.05f)
            {
                if (CheckIsGrounded())
                {
                    isJumping = false;
                    hasJumpTarget = false;
                    hasAirborneJumpDestinationX = false;
                    currentTargetJumpPlatform = null;
                }
            }
        }

        private void BeginStairDoorTransit(CROW.Environment.EnemyStairDoor entryDoor, CROW.Environment.EnemyStairDoor exitDoor)
        {
            if (entryDoor == null || exitDoor == null) return;
            EnsureComponents();

            isUsingStairDoor = true;
            desiredStairDoor = null;
            desiredStairDoorStaleTicks = 0;
            desiredStair = null;
            desiredStairAscend = false;
            hasJumpTarget = false;
            currentTargetJumpPlatform = null;

            activeStairDoor = entryDoor;
            activeStairDoorTarget = exitDoor;
            stairDoorTransitTimer = Mathf.Max(0.15f, entryDoor.TravelDuration);
            stairDoorExitNotified = false;

            hasSavedStairDoorTransitState = true;
            if (rb != null)
            {
                savedRbSimulated = rb.simulated;
                rb.linearVelocity = Vector2.zero;
                rb.angularVelocity = 0f;
                rb.simulated = false;
            }
            if (bodyCollider != null)
            {
                savedBodyColliderEnabled = bodyCollider.enabled;
                bodyCollider.enabled = false;
            }
            if (hurtboxCollider != null)
            {
                savedHurtboxColliderEnabled = hurtboxCollider.enabled;
                hurtboxCollider.enabled = false;
            }
            if (frontShieldCollider != null)
            {
                savedFrontShieldColliderEnabled = frontShieldCollider.enabled;
                frontShieldCollider.enabled = false;
            }
            if (visualRootObject != null)
            {
                visualRootObject.SetActive(false);
            }

            transform.position = new Vector3(entryDoor.EntryX, entryDoor.FloorY, transform.position.z);
            if (rb != null)
            {
                rb.position = new Vector2(entryDoor.EntryX, entryDoor.FloorY);
            }
            Physics2D.SyncTransforms();

            OnStairDoorTransitStarted();
            entryDoor.NotifyEnemyTransit();
        }

        protected virtual void OnStairDoorTransitStarted() { }

        protected void ClearNavigationIntent()
        {
            desiredStair = null;
            desiredStairDoor = null;
            desiredStairDoorStaleTicks = 0;
            hasJumpTarget = false;
            hasDropLedgeTarget = false;
            currentTargetJumpPlatform = null;
        }

        private void CompleteStairDoorTransit()
        {
            var exit = activeStairDoorTarget;
            if (exit != null)
            {
                if (!stairDoorExitNotified)
                {
                    stairDoorExitNotified = true;
                    exit.NotifyEnemyTransit();
                }

                // 출현 시 문 프레임에 끼이지 않도록 복도 안쪽 방향으로 0.40m 전진 배치
                float exitOffsetDir = 1f;
                if (exit.EntryX > 60.0f) exitOffsetDir = -1f; // 동측 문: 좌측(복도 안쪽)으로 출현
                else if (exit.EntryX < 30.0f) exitOffsetDir = 1f; // 서측 문: 우측(복도 안쪽)으로 출현
                else exitOffsetDir = (FacingDirection != 0f) ? FacingDirection : 1f; // 중앙 문: 현재 진행방향으로 출현

                float exitX = exit.EntryX + (exitOffsetDir * 0.85f);
                if (s_HasTowerDoors && exitX < 101.0f) exitX = Mathf.Clamp(exitX, GetTowerWestMinX(exit.FloorY) + 0.3f, 84.5f);
                transform.position = new Vector3(exitX, exit.FloorY, transform.position.z);
                if (rb != null)
                {
                    rb.position = new Vector2(exitX, exit.FloorY);
                }
                Physics2D.SyncTransforms();
            }

            RestoreStairDoorTransitState(forceEnable: false);
            lastEnemyNodeId = -1;
            stairDoorCooldownTimer = 0.65f;
            Physics2D.SyncTransforms();
        }

        private void RestoreStairDoorTransitState(bool forceEnable)
        {
            EnsureComponents();

            if (rb != null)
            {
                rb.simulated = forceEnable || !hasSavedStairDoorTransitState || savedRbSimulated;
                rb.linearVelocity = Vector2.zero;
                rb.angularVelocity = 0f;
            }
            if (bodyCollider != null)
            {
                bodyCollider.enabled = forceEnable || !hasSavedStairDoorTransitState || savedBodyColliderEnabled;
            }
            if (hurtboxCollider != null)
            {
                hurtboxCollider.enabled = forceEnable || !hasSavedStairDoorTransitState || savedHurtboxColliderEnabled;
            }
            if (frontShieldCollider != null)
            {
                frontShieldCollider.enabled = forceEnable || !hasSavedStairDoorTransitState || savedFrontShieldColliderEnabled;
            }
            if (visualRootObject != null)
            {
                visualRootObject.SetActive(true);
            }

            hasSavedStairDoorTransitState = false;
            isUsingStairDoor = false;
            activeStairDoor = null;
            activeStairDoorTarget = null;
            desiredStairDoor = null;
            desiredStairDoorStaleTicks = 0;
            stairDoorTransitTimer = 0f;
            stairDoorExitNotified = false;
        }

        private bool UpdateStairDoorTransit(float dt)
        {
            EnsureComponents();

            if (isUsingStairDoor)
            {
                if (IsDead || activeStairDoorTarget == null || !activeStairDoorTarget.gameObject.activeInHierarchy)
                {
                    RestoreStairDoorTransitState(forceEnable: false);
                    return false;
                }

                stairDoorTransitTimer -= dt;
                float warnLead = Mathf.Min(0.20f, activeStairDoorTarget.TravelDuration * 0.5f);
                if (!stairDoorExitNotified && stairDoorTransitTimer <= warnLead)
                {
                    stairDoorExitNotified = true;
                    activeStairDoorTarget.NotifyEnemyTransit();
                }

                if (stairDoorTransitTimer <= 0f)
                {
                    CompleteStairDoorTransit();
                }

                return true;
            }

            if (stairDoorCooldownTimer > 0f)
            {
                stairDoorCooldownTimer = Mathf.Max(0f, stairDoorCooldownTimer - dt);
            }

            if (desiredStairDoor != null)
            {
                if (desiredStairDoorStaleTicks > 0)
                {
                    desiredStairDoorStaleTicks--;
                }

                if (IsDead || desiredStairDoorStaleTicks <= 0 || isClimbingStairs || (isJumping && hasJumpTarget) || dropThroughTimer > 0f)
                {
                    desiredStairDoor = null;
                }
                else if (stairDoorCooldownTimer <= 0f &&
                         desiredStairDoor.PairedDoor != null &&
                         desiredStairDoor.gameObject.activeInHierarchy &&
                         desiredStairDoor.PairedDoor.gameObject.activeInHierarchy &&
                         (knockbackReceiver == null || !knockbackReceiver.IsKnockedBack))
                {
                    bool sameFloorAsPlayer = false;
                    FindPlayerIfNeeded();
                    if (playerTransform != null && !TryGetPlayerStair(out _))
                    {
                        int eNode = GetNodeForActor(transform.position, ref lastEnemyNodeId);
                        int pNode = GetNodeForActor(playerTransform.position, ref lastPlayerNodeId);
                        if (eNode >= 0 && eNode == pNode)
                        {
                            sameFloorAsPlayer = true;
                        }
                    }

                    if (sameFloorAsPlayer)
                    {
                        desiredStairDoor = null;
                    }
                    else if (Mathf.Abs(transform.position.x - desiredStairDoor.EntryX) <= 0.70f &&
                             Mathf.Abs(transform.position.y - desiredStairDoor.FloorY) <= 0.75f &&
                             CheckIsGrounded())
                    {
                        BeginStairDoorTransit(desiredStairDoor, desiredStairDoor.PairedDoor);
                        return true;
                    }
                }
            }

            return false;
        }

        public void UpdateStairCollisions()
        {
            if (UpdateStairDoorTransit(Time.fixedDeltaTime))
            {
                return;
            }
            UpdateDropThroughTimer();
            UpdateJumpState();
            EnsureComponents();

            // 전투 구역 경계 클램핑:
            // - 1층(Y < 4.0m): X=[-1.2, 84.8] (서쪽 시작 지점 Wall_Left 앞까지 추격 허용)
            // - 일반 윗층(2F~11F): X=[14.2, 84.8] (서쪽 계단실/방폭문 X=13.0, 동쪽 X=86.0 안쪽)
            // - 최상층(12F, Y > 50.0m): X=[14.2, 100.8] (보스룸 방폭문 X=101.5 앞까지 접근 허용하되 문 관통 방지)
            if (s_HasTowerDoors && !IsDead && transform.position.x < 101.2f)
            {
                float curX = transform.position.x;
                float minX = GetTowerWestMinX(transform.position.y);
                float maxX = (transform.position.y > 50.0f) ? 100.8f : 84.8f;
                if (curX < minX || curX > maxX)
                {
                    float clampedX = Mathf.Clamp(curX, minX, maxX);
                    transform.position = new Vector3(clampedX, transform.position.y, transform.position.z);
                    if (rb != null)
                    {
                        rb.position = new Vector2(clampedX, rb.position.y);
                        if ((curX < minX && rb.linearVelocity.x < 0f) || (curX > maxX && rb.linearVelocity.x > 0f))
                        {
                            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                        }
                    }
                }
            }

            BoxCollider2D col = bodyCollider;
            if (col == null) return;
            CacheStairs();
            if (sceneStairs == null || sceneStairs.Length == 0) return;

            Vector2 feetPos = transform.position;
            float halfWidth = col.size.x * 0.5f;

            if (stairMountCooldownTimer > 0f)
            {
                stairMountCooldownTimer -= Time.deltaTime;
            }

            FindPlayerIfNeeded();
            bool hasTarget = (currentState == EnemyState.Chase) || (targetMemoryTimer > 0f);

            if (activeStair == null)
            {
                if (stairMountCooldownTimer <= 0f && hasTarget && desiredStair != null && desiredStair.StairCollider != null)
                {
                    float ascendDir = desiredStair.AscendDirectionX;
                    Bounds sBounds = desiredStair.StairCollider.bounds;
                    float topEntryX = ascendDir > 0f ? sBounds.max.x : sBounds.min.x;
                    float bottomEntryX = desiredStair.BottomEntryX;

                    if (desiredStairAscend)
                    {
                        // 하단 입구(BottomEntryX ± 0.55m)에 정확히 도달했을 때 상향 탑승
                        if (Mathf.Abs(feetPos.x - bottomEntryX) <= 0.55f && Mathf.Abs(feetPos.y - desiredStair.BottomY) <= 0.65f)
                        {
                            isClimbingStairs = true;
                            activeStair = desiredStair;
                            stairEntryFromTop = false;
                            stairClimbingUp = true;

                            float surfaceY = desiredStair.GetSurfaceYAt(transform.position.x);
                            if (transform.position.y < surfaceY)
                            {
                                transform.position = new Vector3(transform.position.x, surfaceY, transform.position.z);
                                if (rb != null) rb.position = transform.position;
                            }
                        }
                    }
                    else
                    {
                        // 상단 입구(topEntryX ± 0.55m)에 정확히 도달했을 때 하향 탑승
                        if (Mathf.Abs(feetPos.x - topEntryX) <= 0.55f && Mathf.Abs(feetPos.y - desiredStair.TopY) <= 0.65f)
                        {
                            isClimbingStairs = true;
                            activeStair = desiredStair;
                            stairEntryFromTop = true;
                            stairClimbingUp = false;

                            float surfaceY = desiredStair.GetSurfaceYAt(transform.position.x);
                            if (transform.position.y < surfaceY)
                            {
                                transform.position = new Vector3(transform.position.x, surfaceY, transform.position.z);
                                if (rb != null) rb.position = transform.position;
                            }
                        }
                    }
                }
            }
            else
            {
                Bounds sBounds = activeStair.StairCollider.bounds;
                float ascendDir = activeStair.AscendDirectionX;
                float topEntryX = ascendDir > 0f ? sBounds.max.x : sBounds.min.x;
                float bottomEntryX = activeStair.BottomEntryX;

                float leadEdgeX = feetPos.x + ascendDir * halfWidth;
                float backEdgeX = feetPos.x - ascendDir * halfWidth;
                float vx = rb != null ? rb.linearVelocity.x : 0f;

                if (stairEntryFromTop && feetPos.y < activeStair.TopY - 0.4f)
                {
                    stairEntryFromTop = false;
                }

                // 1) 상단 착지 판정
                bool movingUp = vx * ascendDir >= 0.15f;
                bool reachedTop = !stairEntryFromTop && movingUp && (feetPos.y >= activeStair.TopY - 0.25f) && ((leadEdgeX - topEntryX) * ascendDir >= -0.1f);

                // 2) 하단 착지 판정
                bool movingDown = vx * ascendDir <= -0.15f;
                bool reachedBottom = movingDown && (feetPos.y <= activeStair.BottomY + 0.15f) && ((backEdgeX - bottomEntryX) * ascendDir <= 0.1f);

                bool horizontallyInStair = (feetPos.x >= sBounds.min.x - 0.6f && feetPos.x <= sBounds.max.x + 0.6f);

                if (reachedTop)
                {
                    float dismountX = topEntryX + ascendDir * (halfWidth + 0.15f);
                    transform.position = new Vector3(dismountX, activeStair.TopY + 0.04f, transform.position.z);
                    if (rb != null)
                    {
                        rb.position = transform.position;
                        rb.linearVelocity = new Vector2(rb.linearVelocity.x, 0f);
                        rb.gravityScale = defaultGravityScale;
                    }
                    isClimbingStairs = false;
                    stairEntryFromTop = false;
                    activeStair = null;
                    desiredStair = null;
                    stairMountCooldownTimer = 0.35f;
                }
                else if (reachedBottom)
                {
                    float dismountX = bottomEntryX - ascendDir * (halfWidth + 0.15f);
                    transform.position = new Vector3(dismountX, activeStair.BottomY + 0.04f, transform.position.z);
                    if (rb != null)
                    {
                        rb.position = transform.position;
                        rb.linearVelocity = new Vector2(rb.linearVelocity.x, 0f);
                        rb.gravityScale = defaultGravityScale;
                    }
                    isClimbingStairs = false;
                    stairEntryFromTop = false;
                    activeStair = null;
                    desiredStair = null;
                    stairMountCooldownTimer = 0.35f;
                }
                else if (!horizontallyInStair && !activeStair.IsNearBottomEntry(feetPos, ascendDir))
                {
                    if (rb != null)
                    {
                        rb.gravityScale = defaultGravityScale;
                        rb.linearVelocity = new Vector2(rb.linearVelocity.x, 0f);
                    }
                    isClimbingStairs = false;
                    stairEntryFromTop = false;
                    activeStair = null;
                    stairMountCooldownTimer = 0.3f;
                }
            }

            // 활성 계단 충돌 상태가 바뀔 때만 IgnoreCollision 갱신
            if (!stairsCollisionInitialized)
            {
                for (int i = 0; i < sceneStairs.Length; i++)
                {
                    var stair = sceneStairs[i];
                    if (stair == null || stair.StairCollider == null) continue;
                    Physics2D.IgnoreCollision(col, stair.StairCollider, stair != activeStair);
                }
                lastAppliedActiveStair = activeStair;
                stairsCollisionInitialized = true;
            }
            else if (activeStair != lastAppliedActiveStair)
            {
                if (lastAppliedActiveStair != null && lastAppliedActiveStair.StairCollider != null)
                {
                    Physics2D.IgnoreCollision(col, lastAppliedActiveStair.StairCollider, true);
                }
                if (activeStair != null && activeStair.StairCollider != null)
                {
                    Physics2D.IgnoreCollision(col, activeStair.StairCollider, false);
                }
                lastAppliedActiveStair = activeStair;
            }

            // 상단 착지 바닥 모서리 및 원웨이 점프 상승 중 관통 보장 (목록 추적으로 이탈 시 누락 없이 복원)
            bool needsPlatformOverride = isClimbingStairs || (isJumping && hasJumpTarget);
            if (needsPlatformOverride)
            {
                Vector2 scanSize = new Vector2(col.size.x + 3.0f, col.size.y + 4.5f);
                int platCount = Physics2DQuery.OverlapBox(transform.position, scanSize, 0f, s_PlatformBuffer, GetGroundLayer());
                for (int p = 0; p < platCount; p++)
                {
                    var plat = s_PlatformBuffer[p];
                    if (plat == null || plat == col || plat.isTrigger) continue;
                    if (droppedPlatforms.Contains(plat)) continue;
                    if (!CROW.Environment.StairPlatform.IsStairCollider(plat))
                    {
                        bool ignoreForStair = isClimbingStairs && (feetPos.y < plat.bounds.max.y - 0.05f || !stairClimbingUp);
                        bool ignoreForOneWayJump = isJumping && hasJumpTarget && plat.usedByEffector && (feetPos.y < plat.bounds.max.y - 0.02f);
                        bool shouldIgnore = ignoreForStair || ignoreForOneWayJump;
                        Physics2D.IgnoreCollision(col, plat, shouldIgnore);
                        if (shouldIgnore)
                        {
                            if (!stairOrJumpIgnoredPlatforms.Contains(plat)) stairOrJumpIgnoredPlatforms.Add(plat);
                        }
                        else
                        {
                            stairOrJumpIgnoredPlatforms.Remove(plat);
                        }
                    }
                }
            }
            else if (stairOrJumpIgnoredPlatforms.Count > 0)
            {
                RestoreStairOrJumpIgnoredPlatforms();
            }
        }

        public void ApplyMovementPhysics(float targetVx)
        {
            EnsureComponents();
            if (rb == null) return;
            if (knockbackReceiver != null && knockbackReceiver.IsKnockedBack) return;
            if (isUsingStairDoor)
            {
                if (rb.simulated) rb.linearVelocity = Vector2.zero;
                return;
            }

            if (isClimbingStairs && activeStair != null)
            {
                float ascendDir = activeStair.AscendDirectionX;
                float currentVx = targetVx;

                // 30도 경사면 탄젠트 비율: tan(30°) ≈ 0.577350269f
                float slopeRatio = ascendDir * 0.577350269f;
                float targetVy = currentVx * slopeRatio;

                float surfaceY = activeStair.GetSurfaceYAt(transform.position.x);
                float yError = surfaceY - transform.position.y;

                if (yError > 0.35f || yError < -0.45f)
                {
                    transform.position = new Vector3(transform.position.x, surfaceY, transform.position.z);
                    rb.position = transform.position;
                    yError = 0f;
                }

                rb.gravityScale = 0f;
                rb.linearVelocity = new Vector2(currentVx, targetVy + yError * 12.0f);
            }
            else
            {
                // 상향 점프 도약 및 낭떠러지 도약 체크
                CheckAndExecuteChaseJump(targetVx);

                float finalVx = targetVx + ComputeEnemySeparationVelocityX(targetVx);
                if (!isJumping && dropThroughTimer <= 0f && TryGetWalkableSlopeNormal(out Vector2 slopeNormal))
                {
                    rb.gravityScale = 0f;
                    if (Mathf.Abs(finalVx) < 0.05f)
                    {
                        rb.linearVelocity = Vector2.zero;
                    }
                    else
                    {
                        float vyOnSlope = finalVx * (-slopeNormal.x / slopeNormal.y);
                        rb.linearVelocity = new Vector2(finalVx, vyOnSlope);
                    }
                }
                else
                {
                    rb.gravityScale = defaultGravityScale;
                    rb.linearVelocity = new Vector2(finalVx, rb.linearVelocity.y);
                }
            }
        }

        private bool TryGetWalkableSlopeNormal(out Vector2 slopeNormal)
        {
            slopeNormal = Vector2.up;
            EnsureComponents();
            if (bodyCollider == null) return false;

            float castWidth = Mathf.Max(0.2f, bodyCollider.size.x * 0.7f);
            Vector2 origin = (Vector2)transform.position + new Vector2(0f, 0.18f);
            int hitCount = Physics2DQuery.BoxCast(origin, new Vector2(castWidth, 0.08f), 0f, Vector2.down, s_GroundHitBuffer, 0.42f, GetGroundLayer());
            float bestDot = -1f;
            bool found = false;
            for (int i = 0; i < hitCount; i++)
            {
                var hit = s_GroundHitBuffer[i];
                if (hit.collider == null || hit.collider.isTrigger || hit.collider == bodyCollider) continue;
                if (CROW.Environment.StairPlatform.IsStairCollider(hit.collider)) continue;
                if (Physics2D.GetIgnoreCollision(bodyCollider, hit.collider)) continue;
                if (hit.normal.y > 0.60f && hit.normal.y < 0.995f && hit.normal.y > bestDot)
                {
                    bestDot = hit.normal.y;
                    slopeNormal = hit.normal;
                    found = true;
                }
            }
            return found;
        }

        private float ComputeEnemySeparationVelocityX(float baseTargetVx)
        {
            if (IsDead || isUsingStairDoor || isClimbingStairs || isJumping || dropThroughTimer > 0f) return 0f;
            if (stairDoorCooldownTimer > 0f) return 0f;
            if (desiredStairDoor != null && Mathf.Abs(transform.position.x - desiredStairDoor.EntryX) <= 1.15f) return 0f;
            if (currentState == EnemyState.Windup || currentState == EnemyState.Attack || currentState == EnemyState.Groggy) return 0f;

            const float minSpacing = 0.78f;
            float myX = transform.position.x;
            float myY = transform.position.y;
            float pushSum = 0f;

            if (HasActiveTarget && GetHorizontalDistanceToPlayer() <= 1.35f)
            {
                return 0f;
            }

            for (int i = 0; i < s_ActiveEnemies.Count; i++)
            {
                EnemyBase other = s_ActiveEnemies[i];
                if (other == null || other == this || other.IsDead || other.isUsingStairDoor || !other.gameObject.activeInHierarchy) continue;

                if (Mathf.Abs(other.transform.position.y - myY) > 0.9f) continue;

                float dx = myX - other.transform.position.x;
                float absDx = Mathf.Abs(dx);
                if (absDx >= minSpacing) continue;

                float dirAway = absDx > 0.02f ? Mathf.Sign(dx) : (GetInstanceID() < other.GetInstanceID() ? -1f : 1f);
                float strength = (minSpacing - absDx) / minSpacing;
                pushSum += dirAway * strength * 1.5f;
            }

            if (Mathf.Approximately(pushSum, 0f)) return 0f;

            float pushDir = Mathf.Sign(pushSum);
            float projectedX = myX + pushDir * 0.45f;
            if (s_HasTowerDoors && myX < 101.0f && (projectedX < GetTowerWestMinX(myY) + 0.3f || projectedX > 84.5f)) return 0f;
            if (!HasGroundAhead(pushDir, 0.35f) || HasWallAhead(pushDir, 0.35f)) return 0f;

            return Mathf.Clamp(pushSum, -1.4f, 1.4f);
        }

        private bool TryMeasureClimbableStepAhead(float dirX, out float stepDy, out float landX)
        {
            stepDy = 0f;
            landX = transform.position.x;
            EnsureComponents();
            float dir = dirX >= 0f ? 1f : -1f;
            float halfW = bodyCollider != null ? bodyCollider.size.x * 0.5f : 0.3f;

            // 1. 앞쪽 지형 턱(단차 벽) 감지 (지면 0.35m 높이에서 전방 탐지)
            Vector2 wallOrigin = (Vector2)transform.position + new Vector2(0f, 0.35f);
            float probeDist = halfW + 0.75f;
            int wallHits = Physics2D.RaycastNonAlloc(wallOrigin, new Vector2(dir, 0f), s_WallHitBuffer, probeDist, GetGroundLayer());
            float hitX = 0f;
            bool foundWall = false;
            for (int i = 0; i < wallHits; i++)
            {
                var h = s_WallHitBuffer[i];
                if (h.collider == null || h.collider.isTrigger || h.collider == bodyCollider) continue;
                if (h.collider.usedByEffector || CROW.Environment.StairPlatform.IsStairCollider(h.collider)) continue;
                if (bodyCollider != null && Physics2D.GetIgnoreCollision(bodyCollider, h.collider)) continue;
                if (h.normal.y > 0.45f) continue; // 보행 가능한 언덕 경사면은 단차 벽으로 오인하지 않음
                hitX = h.point.x;
                foundWall = true;
                break;
            }
            if (!foundWall) return false;

            // 2. 벽 너머 턱 꼭대기 높이 측정
            float probeTopX = hitX + dir * 0.35f;
            float maxScanY = transform.position.y + maxJumpHeight + 0.2f;
            Vector2 topOrigin = new Vector2(probeTopX, maxScanY);
            int downHits = Physics2D.RaycastNonAlloc(topOrigin, Vector2.down, s_GroundHitBuffer, maxJumpHeight + 0.1f, GetGroundLayer());
            float bestTopY = float.MinValue;
            for (int i = 0; i < downHits; i++)
            {
                var h = s_GroundHitBuffer[i];
                if (h.collider == null || h.collider.isTrigger || h.collider == bodyCollider) continue;
                if (h.distance <= 0.01f) continue; // 천장/벽 내부 시작 제외
                if (h.point.y > bestTopY) bestTopY = h.point.y;
            }
            if (bestTopY <= transform.position.y + 0.25f) return false;

            float dy = bestTopY - transform.position.y;
            if (dy > maxJumpHeight) return false;

            stepDy = dy;
            landX = hitX + dir * 0.65f;
            return true;
        }

        private void CheckAndExecuteChaseJump(float targetVx)
        {
            if (isClimbingStairs) return;
            if (jumpCooldownTimer > 0f) return;
            if (!CheckIsGrounded()) return;

            // 1) NavMesh가 지정한 목표 상부 발판/지형 단차 점프 지점을 향한 도약
            if (hasJumpTarget)
            {
                float distX = Mathf.Abs(transform.position.x - currentJumpTarget.x);
                if (distX <= 0.45f)
                {
                    if (!HasSolidCeilingAbove(currentJumpHeightDelta))
                    {
                        float targetAimX = hasAirborneJumpDestinationX ? airborneJumpDestinationX : currentJumpTarget.x;
                        float dxToTarget = targetAimX - transform.position.x;
                        float jumpVx = Mathf.Abs(dxToTarget) > 0.1f ? Mathf.Sign(dxToTarget) * Mathf.Clamp(Mathf.Abs(dxToTarget) * 3.5f, 3.0f, 6.2f) : 0f;
                        if (hasAirborneJumpDestinationX)
                        {
                            currentJumpTarget = new Vector2(airborneJumpDestinationX, currentJumpTarget.y);
                        }
                        TryJump(currentJumpHeightDelta, jumpVx);
                        return;
                    }
                }
            }

            // 2) 추격 중 전방에 오를 수 있는 지형 단차(벽)나 틈새가 있을 때 반응형 점프
            if (currentState == EnemyState.Chase && !hasJumpTarget && desiredStair == null && Mathf.Abs(targetVx) > 0.2f)
            {
                // 이미 같은 높이에서 근접 사거리 내로 접근했다면 공격 전 불필요한 점프 억제
                if (playerTransform != null)
                {
                    float pDx = Mathf.Abs(playerTransform.position.x - transform.position.x);
                    float pDy = playerTransform.position.y - transform.position.y;
                    if (pDx <= 1.25f && pDy <= 0.55f && pDy >= -1.25f)
                    {
                        return;
                    }
                }

                float dir = Mathf.Sign(targetVx);

                if (dir != 0f)
                {
                    bool playerNotFarBelow = playerTransform == null || playerTransform.position.y >= transform.position.y - 0.5f;
                    if (playerNotFarBelow && TryMeasureClimbableStepAhead(dir, out float stepDy, out float landX))
                    {
                        if (!HasSolidCeilingAbove(stepDy))
                        {
                            hasJumpTarget = true;
                            hasAirborneJumpDestinationX = true;
                            airborneJumpDestinationX = landX;
                            currentJumpTarget = new Vector2(landX, transform.position.y + stepDy);
                            currentJumpHeightDelta = stepDy;
                            currentTargetJumpPlatform = null;
                            TryJump(stepDy, dir * Mathf.Max(Mathf.Abs(targetVx), 5.0f));
                            return;
                        }
                    }

                    if (Mathf.Abs(targetVx) > 0.2f && !HasGroundAhead(dir, 0.4f, 0.8f) && CanSafelyLeapAcrossGap(dir))
                    {
                        TryJump(1.2f, targetVx);
                    }
                }
            }
        }

        private bool CanSafelyLeapAcrossGap(float dirX)
        {
            float dir = dirX >= 0f ? 1f : -1f;
            Vector2 feet = transform.position;
            if (IsPointAboveHazardPitZone(feet.x, feet.y))
            {
                return false;
            }

            LayerMask gMask = GetGroundLayer();
            for (int probe = 0; probe < 2; probe++)
            {
                float distX = probe == 0 ? 1.35f : 2.05f;
                Vector2 origin = new Vector2(feet.x + dir * distX, feet.y + 1.10f);
                int hits = Physics2D.RaycastNonAlloc(origin, Vector2.down, s_GroundHitBuffer, 2.50f, gMask);
                for (int i = 0; i < hits; i++)
                {
                    var h = s_GroundHitBuffer[i];
                    if (h.collider == null || h.collider.isTrigger || h.collider == bodyCollider) continue;
                    if (IsHazardCrumbleOrBreakableCollider(h.collider)) continue;
                    if (h.normal.y > 0.45f)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public float GetChaseMoveDirectionX(float defaultDirToPlayer)
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return FacingDirection;

            BuildNavMeshIfNeeded();

            Vector2 playerPos = playerTransform.position;
            Vector2 enemyPos = transform.position;
            float dx = playerPos.x - enemyPos.x;
            float dy = playerPos.y - enemyPos.y;

            bool playerOnStair = TryGetPlayerStair(out var playerStair);

            // 0. 이미 계단문(포탈) 이동 중인 경우
            if (isUsingStairDoor)
            {
                return 0f;
            }

            // 1. 이미 계단 등판/하강 중인 경우
            if (activeStair != null && isClimbingStairs)
            {
                desiredStairDoor = null;
                hasJumpTarget = false;
                currentTargetJumpPlatform = null;
                float ascendDir = activeStair.AscendDirectionX;

                // 플레이어가 현재 적과 동일한 계단에 위치해 있으면: 플레이어의 위치(높이/X좌표)를 직접 추적
                if (playerOnStair && playerStair == activeStair)
                {
                    if (Mathf.Abs(dy) > 0.2f)
                    {
                        return dy > 0f ? ascendDir : -ascendDir;
                    }
                    return Mathf.Abs(dx) > 0.05f ? Mathf.Sign(dx) : defaultDirToPlayer;
                }

                // 그 외에는 진입 시 결정된 등판/하강 방향을 끝까지 완주하여 계단 중간 배회 원천 차단
                return stairClimbingUp ? ascendDir : -ascendDir;
            }

            // 2. 이미 원웨이 발판/단차 점프 체공 중인 경우: 착지 전까지 점프 목표 X좌표 유지 (천장/턱 모서리 충돌 방지)
            if (isJumping && hasJumpTarget)
            {
                desiredStairDoor = null;
                float steerX = hasAirborneJumpDestinationX ? airborneJumpDestinationX : currentJumpTarget.x;
                float jumpDx = steerX - enemyPos.x;
                return Mathf.Abs(jumpDx) > 0.12f ? Mathf.Sign(jumpDx) : 0f;
            }

            // 3. 이미 원웨이 발판을 하강 관통 중인 경우
            if (dropThroughTimer > 0f)
            {
                desiredStairDoor = null;
                return defaultDirToPlayer;
            }

            int enemyNode = GetNodeForActor(enemyPos, ref lastEnemyNodeId);

            // 4. 플레이어가 계단에 있는 경우: 동일 복층 구역(Sector) 계단일 때만 위치 기준으로 계단 진입점 추적
            var sectorMgr = CROW.Environment.StageSectorManager.Instance;
            bool sameNavigationSector = (sectorMgr != null && sectorMgr.Sectors != null && sectorMgr.Sectors.Count > 0)
                ? sectorMgr.FindSectorIndexForEnemyPosition(enemyPos) == sectorMgr.FindSectorIndexForEnemyPosition(playerPos)
                : (Mathf.FloorToInt((enemyPos.y + 0.8f) / 9.60f) + 1) == (Mathf.FloorToInt((playerPos.y + 0.8f) / 9.60f) + 1);
            if (playerOnStair && playerStair != null && playerStair.StairCollider != null && sameNavigationSector)
            {
                Bounds sb = playerStair.StairCollider.bounds;
                float bottomX = playerStair.BottomEntryX;
                float topX = playerStair.AscendDirectionX > 0f ? sb.max.x : sb.min.x;

                int bNode = FindSurfaceNodeContaining(bottomX, playerStair.BottomY, 1.0f, 0.8f);
                int tNode = FindSurfaceNodeContaining(topX, playerStair.TopY, 1.0f, 0.8f);

                if (enemyNode >= 0 && enemyNode == bNode)
                {
                    hasJumpTarget = false;
                    currentTargetJumpPlatform = null;
                    desiredStair = playerStair;
                    desiredStairAscend = true;
                    float dist = Mathf.Abs(enemyPos.x - bottomX);
                    return dist > 0.25f ? Mathf.Sign(bottomX - enemyPos.x) : playerStair.AscendDirectionX;
                }
                else if (enemyNode >= 0 && enemyNode == tNode)
                {
                    hasJumpTarget = false;
                    currentTargetJumpPlatform = null;
                    desiredStair = playerStair;
                    desiredStairAscend = false;
                    float dist = Mathf.Abs(enemyPos.x - topX);
                    return dist > 0.25f ? Mathf.Sign(topX - enemyPos.x) : -playerStair.AscendDirectionX;
                }
                else if (enemyNode >= 0)
                {
                    // 다른 층에 있는 계단이면 해당 계단의 가까운 입구 노드로 NavMesh 경로 탐색
                    int targetStairNode = (Mathf.Abs(enemyPos.y - playerStair.BottomY) <= Mathf.Abs(enemyPos.y - playerStair.TopY)) ? bNode : tNode;
                    float targetEntryX = (targetStairNode == bNode) ? bottomX : topX;
                    if (targetStairNode >= 0)
                    {
                        int linkToStair = FindBestLinkOnNavMesh(enemyNode, enemyPos.x, targetStairNode, targetEntryX);
                        if (linkToStair >= 0)
                        {
                            return ExecuteNavLink(s_NavLinks[linkToStair], enemyPos, targetEntryX, defaultDirToPlayer);
                        }
                    }
                }
            }

            // 5. 플레이어가 계단에 없는 경우: 층별/구역별(NavSurfaceNode) 구분 및 NavMesh 최단 경로 탐색
            int playerNode = GetNodeForActor(playerPos, ref lastPlayerNodeId);

            // 5-A. 동일 층 및 동일 연결 구역에 위치한 경우: 수평 직진 추격
            if (enemyNode < 0 || playerNode < 0 || enemyNode == playerNode)
            {
                desiredStair = null;
                desiredStairDoor = null;
                hasJumpTarget = false;
                hasDropLedgeTarget = false;
                currentTargetJumpPlatform = null;
                return Mathf.Abs(dx) > 0.05f ? Mathf.Sign(dx) : defaultDirToPlayer;
            }

            // 5-B. 서로 다른 층 또는 단절된 구역에 위치한 경우: 2D NavMesh 최단 경로 링크 실행
            int bestLinkIdx = FindBestLinkOnNavMesh(enemyNode, enemyPos.x, playerNode, playerPos.x);
            if (bestLinkIdx >= 0 && s_NavLinks != null && bestLinkIdx < s_NavLinks.Length)
            {
                return ExecuteNavLink(s_NavLinks[bestLinkIdx], enemyPos, playerPos.x, defaultDirToPlayer);
            }

            desiredStair = null;
            desiredStairDoor = null;
            hasJumpTarget = false;
            hasDropLedgeTarget = false;
            currentTargetJumpPlatform = null;
            return defaultDirToPlayer;
        }

        private float ExecuteNavLink(NavLink link, Vector2 enemyPos, float finalTargetX, float defaultDirToPlayer)
        {
            hasDropLedgeTarget = false;
            switch (link.type)
            {
                case NavLinkType.AscendStair:
                    desiredStairDoor = null;
                    hasJumpTarget = false;
                    currentTargetJumpPlatform = null;
                    desiredStair = link.stair;
                    desiredStairAscend = true;
                    if (link.stair != null)
                    {
                        float dist = Mathf.Abs(enemyPos.x - link.entryMinX);
                        return dist > 0.25f ? Mathf.Sign(link.entryMinX - enemyPos.x) : link.stair.AscendDirectionX;
                    }
                    break;

                case NavLinkType.DescendStair:
                    desiredStairDoor = null;
                    hasJumpTarget = false;
                    currentTargetJumpPlatform = null;
                    desiredStair = link.stair;
                    desiredStairAscend = false;
                    if (link.stair != null)
                    {
                        float dist = Mathf.Abs(enemyPos.x - link.entryMinX);
                        return dist > 0.25f ? Mathf.Sign(link.entryMinX - enemyPos.x) : -link.stair.AscendDirectionX;
                    }
                    break;

                case NavLinkType.JumpOneWay:
                    desiredStair = null;
                    desiredStairDoor = null;
                    float jumpPad = (link.entryMaxX - link.entryMinX >= 0.4f) ? 0.15f : 0f;
                    float jumpX = Mathf.Clamp(enemyPos.x, link.entryMinX + jumpPad, link.entryMaxX - jumpPad);
                    float targetY = (s_NavNodes != null && link.toNode >= 0 && link.toNode < s_NavNodes.Length)
                        ? s_NavNodes[link.toNode].surfaceY
                        : enemyPos.y + 3.5f;

                    hasJumpTarget = true;
                    currentJumpTarget = new Vector2(jumpX, targetY);
                    currentJumpHeightDelta = Mathf.Max(0.8f, targetY - enemyPos.y);
                    currentTargetJumpPlatform = link.platform;
                    hasAirborneJumpDestinationX = Mathf.Abs(link.exitX - jumpX) > 0.25f;
                    airborneJumpDestinationX = link.exitX;

                    float jumpDx = jumpX - enemyPos.x;
                    return Mathf.Abs(jumpDx) > 0.12f ? Mathf.Sign(jumpDx) : 0f;

                case NavLinkType.DropOneWay:
                    desiredStair = null;
                    desiredStairDoor = null;
                    hasJumpTarget = false;
                    currentTargetJumpPlatform = null;
                    float dropPad = (link.entryMaxX - link.entryMinX >= 0.4f) ? 0.15f : 0f;
                    float dropX = Mathf.Clamp(enemyPos.x, link.entryMinX + dropPad, link.entryMaxX - dropPad);
                    bool inDropWindow = (enemyPos.x >= link.entryMinX - 0.15f && enemyPos.x <= link.entryMaxX + 0.15f) ||
                                        Mathf.Abs(enemyPos.x - dropX) <= 0.35f;
                    if (inDropWindow)
                    {
                        if (dropThroughCooldownTimer <= 0f)
                        {
                            TryDropThroughPlatform();
                        }
                        return defaultDirToPlayer;
                    }
                    return Mathf.Sign(dropX - enemyPos.x);

                case NavLinkType.DropLedge:
                    desiredStair = null;
                    desiredStairDoor = null;
                    hasJumpTarget = false;
                    hasDropLedgeTarget = true;
                    currentTargetJumpPlatform = null;
                    return Mathf.Sign(link.exitX - enemyPos.x);

                case NavLinkType.UseStairDoor:
                    desiredStair = null;
                    hasJumpTarget = false;
                    currentTargetJumpPlatform = null;
                    desiredStairDoor = link.stairDoor;
                    desiredStairDoorStaleTicks = 10;
                    if (link.stairDoor != null)
                    {
                        float doorDx = link.entryMinX - enemyPos.x;
                        if (Mathf.Abs(doorDx) > 0.22f)
                        {
                            return Mathf.Sign(doorDx);
                        }
                        return 0f;
                    }
                    desiredStairDoor = null;
                    desiredStairDoorStaleTicks = 0;
                    break;

                case NavLinkType.WalkFlat:
                    desiredStair = null;
                    desiredStairDoor = null;
                    hasJumpTarget = false;
                    currentTargetJumpPlatform = null;
                    return Mathf.Abs(finalTargetX - enemyPos.x) > 0.05f ? Mathf.Sign(finalTargetX - enemyPos.x) : defaultDirToPlayer;
            }

            return defaultDirToPlayer;
        }

        /// <summary>
        /// 튜토리얼/컷신 연출용으로 적의 바라보는 방향과 애니메이션 상태를 외부에서 제어합니다.
        /// </summary>
        public void SetScriptedPose(float facingDir, EnemyState state)
        {
            SetFacing(facingDir);
            SetState(state, forceNotify: true);
        }

        protected void SetState(EnemyState newState, bool forceNotify = false)
        {
            if (!forceNotify && currentState == newState) return;
            EnemyState prevState = currentState;
            currentState = newState;
            if ((prevState == EnemyState.Idle || prevState == EnemyState.Patrol) &&
                (newState == EnemyState.Chase || newState == EnemyState.Windup) &&
                Time.timeSinceLevelLoad > 0.25f)
            {
                CROW.Audio.SfxManager.PlayAtWorldPos(CROW.Audio.SfxId.EnemyAlert, transform.position, 20f, 0.72f, 0.96f, 1.05f, 0.65f, respectSlowMoPitch: true);
            }
            OnStateChanged?.Invoke(currentState);
        }

        protected void SetFacing(float dirX)
        {
            if (Mathf.Approximately(dirX, 0f)) return;
            float normalized = dirX >= 0f ? 1f : -1f;
            if (Mathf.Approximately(facingDirection, normalized)) return;
            facingDirection = normalized;
            OnFacingChanged?.Invoke(facingDirection);
        }

        protected void FaceTowardsPlayer()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return;

            float dx = playerTransform.position.x - transform.position.x;
            if (Mathf.Abs(dx) > 0.05f)
            {
                SetFacing(dx);
            }
        }

        private static float GetTowerWestMinX(float surfaceY)
        {
            return surfaceY < 4.0f ? -1.2f : 14.2f;
        }

        protected LayerMask GetGroundLayer()
        {
            if (groundLayer.value == 0)
            {
                int gLayer = LayerMask.NameToLayer("Ground");
                groundLayer = gLayer != -1 ? (1 << gLayer) : (1 << LayerMask.NameToLayer("Default"));
            }
            return groundLayer;
        }

        protected LayerMask GetWallLayer()
        {
            // Ground (Layer 6) + Default (Layer 0: 방폭문 Lockdown Door 콜라이더 감지용)
            LayerMask gMask = GetGroundLayer();
            return gMask | (1 << 0);
        }

        public bool HasGroundAhead(float dirX, float forwardOffset = 0.45f, float downCheckDist = 0.9f)
        {
            EnsureComponents();

            // 계단 등판/하강 중이거나 발판 하강 중, 또는 점프 체공 중에는 항상 전진 보장
            if (isClimbingStairs || dropThroughTimer > 0f || isJumping) return true;

            float halfWidth = bodyCollider != null ? bodyCollider.size.x * 0.5f : 0.35f;
            float checkDistX = Mathf.Max(forwardOffset, halfWidth + 0.1f);
            Vector2 origin = (Vector2)transform.position + new Vector2(Mathf.Sign(dirX) * checkDistX, 0.50f);
            int hitCount = Physics2D.RaycastNonAlloc(origin, Vector2.down, s_GroundHitBuffer, downCheckDist + 0.30f, GetGroundLayer());
            for (int i = 0; i < hitCount; i++)
            {
                var hit = s_GroundHitBuffer[i];
                if (hit.collider == null || hit.collider.isTrigger) continue;
                if (bodyCollider != null && hit.collider == bodyCollider) continue;
                if (IsHazardCrumbleOrBreakableCollider(hit.collider)) continue;

                // 계단 경사면 콜라이더는 IgnoreCollision 여부와 무관하게 유효 발판으로 인정 (계단 상단 진입 시 낭떠러지 오인 방지)
                if (CROW.Environment.StairPlatform.IsStairCollider(hit.collider))
                {
                    return true;
                }

                // 원웨이 관통 발판도 유효 발판으로 인정
                if (hit.collider.usedByEffector)
                {
                    return true;
                }

                // 충돌 무시(IgnoreCollision) 중인 콜라이더(예: 탑승하지 않고 아래로 통과하는 계단 경사면)는
                // 허공 취급하고 그 아래의 실제 평지 바닥을 계속 탐색
                if (bodyCollider != null && Physics2D.GetIgnoreCollision(bodyCollider, hit.collider))
                {
                    continue;
                }

                // 실제로 딛고 설 수 있는 유효 바닥 검출 완료
                return true;
            }

            return false;
        }

        public bool HasWallAhead(float dirX, float forwardDist = 0.5f)
        {
            if (isClimbingStairs || isJumping) return false; // 계단 등판 또는 점프 중에는 정면 벽 체크 무시

            EnsureComponents();
            float halfWidth = bodyCollider != null ? bodyCollider.size.x * 0.5f : 0.35f;
            float checkDistX = halfWidth + forwardDist;
            Vector2 origin = (Vector2)transform.position + new Vector2(0f, 0.6f);
            int hitCount = Physics2D.RaycastNonAlloc(origin, new Vector2(Mathf.Sign(dirX), 0f), s_WallHitBuffer, checkDistX, GetWallLayer());
            for (int i = 0; i < hitCount; i++)
            {
                var hit = s_WallHitBuffer[i];
                if (hit.collider == null || hit.collider.isTrigger) continue;
                if (bodyCollider != null && hit.collider == bodyCollider) continue;
                if (bodyCollider != null && Physics2D.GetIgnoreCollision(bodyCollider, hit.collider)) continue;

                // 계단 경사면 콜라이더 및 One-Way 관통 발판, 보행 가능한 언덕 경사면은 벽으로 간주하지 않음
                if (CROW.Environment.StairPlatform.IsStairCollider(hit.collider)) continue;
                if (hit.collider.usedByEffector) continue;
                if (hit.normal.y > 0.45f) continue;

                return true;
            }

            return false;
        }

        public float GetHorizontalDistanceToPlayer()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return float.MaxValue;
            return Mathf.Abs(playerTransform.position.x - transform.position.x);
        }

        public float GetVerticalDistanceToPlayer()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return float.MaxValue;
            return Mathf.Abs(playerTransform.position.y - transform.position.y);
        }

        public float GetDirectionToPlayer()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return FacingDirection;
            float dx = playerTransform.position.x - transform.position.x;
            return dx >= 0f ? 1f : -1f;
        }

        public bool IsMidVerticalTraversal => isClimbingStairs || isUsingStairDoor || (isJumping && hasJumpTarget) || dropThroughTimer > 0f;
        public bool IsMidAirOrDoorTraversal => isUsingStairDoor || dropThroughTimer > 0f || (isJumping && hasJumpTarget && !CheckIsGrounded());

        public bool CanAdvanceHorizontallyInChase(float dirX)
        {
            if (HasWallAhead(dirX)) return false;
            if (IsMidVerticalTraversal || hasJumpTarget || hasDropLedgeTarget || desiredStair != null || desiredStairDoor != null)
            {
                return true;
            }
            return HasGroundAhead(dirX);
        }

        /// <summary>
        /// 현재 지형(평지, 계단, 소단차)에서 근접 공격/밀치기 사거리 안에 플레이어가 도달했는지 판정합니다.
        /// 내비게이션 노드가 다르더라도 고저차가 작고 중간에 고체 벽·바닥 장애물이 없으면 즉시 공격을 허용합니다.
        /// </summary>
        public bool CanAttackOnCurrentSurface(float horizontalDist, float attackRange, float maxVerticalDelta = 1.25f)
        {
            if (IsMidAirOrDoorTraversal) return false;
            if (horizontalDist > attackRange) return false;

            float verticalDelta = GetVerticalDistanceToPlayer();
            if (isClimbingStairs) return verticalDelta <= maxVerticalDelta;
            if (!IsOnDifferentNavigationZone()) return true;

            if (verticalDelta > maxVerticalDelta || playerTransform == null) return false;

            Vector2 enemyChest = (Vector2)transform.position + Vector2.up * 0.65f;
            Vector2 playerChest = (Vector2)playerTransform.position + Vector2.up * 0.65f;
            return HasClearLineOfFireTo(enemyChest, playerChest, 0.08f);
        }

        /// <summary>
        /// 원거리 병종(권총·SMG)의 사격 가능 거리·사선 확보 여부를 공통 판정합니다.
        /// 초근접 거리에서 총구 오프셋이 플레이어를 지나쳐 사선이 막히는 오판을 방지합니다.
        /// </summary>
        protected void EvaluateRangedEngagement(
            float dirToPlayer,
            float horizDist,
            float muzzleForwardOffset,
            float attackRange,
            out bool differentFloor,
            out bool hasClearShot,
            out bool inShootRange)
        {
            FindPlayerIfNeeded();
            differentFloor = IsOnDifferentNavigationZone();

            Vector2 targetCenter = playerTransform != null
                ? (Vector2)playerTransform.position + Vector2.up * 0.7f
                : (Vector2)transform.position + new Vector2(dirToPlayer * 5f, 0.7f);

            float aimOriginX = horizDist <= muzzleForwardOffset + 0.25f ? 0f : dirToPlayer * muzzleForwardOffset;
            Vector2 aimOrigin = (Vector2)transform.position + new Vector2(aimOriginX, 0.75f);

            hasClearShot = HasClearLineOfFireTo(aimOrigin, targetCenter, 0.08f);
            float dist2D = playerTransform != null ? Vector2.Distance(aimOrigin, targetCenter) : horizDist;
            inShootRange = differentFloor ? (dist2D <= attackRange + 1.8f) : (horizDist <= attackRange);
        }

        /// <summary>
        /// 총구(spawnPos)에서 목표(targetPos)까지 고체 벽/고체 층 바닥에 막히지 않는 사선이 확보되어 있는지 검사합니다.
        /// 계단 및 1-way 상·하강 발판(usedByEffector)은 탄환이 통과하므로 사선 장애물에서 제외합니다.
        /// </summary>
        public bool HasClearLineOfFireTo(Vector2 spawnPos, Vector2 targetPos, float clearanceRadius = 0.16f)
        {
            Vector2 dir = targetPos - spawnPos;
            float dist = dir.magnitude;
            if (dist < 0.2f) return true;

            Vector2 dirNorm = dir / dist;
            float startOffset = Mathf.Min(0.16f, dist * 0.25f);
            Vector2 castOrigin = spawnPos + dirNorm * startOffset;
            float castDist = Mathf.Max(0.05f, dist - startOffset);

            int hitCount = clearanceRadius > 0.01f
                ? Physics2DQuery.CircleCast(castOrigin, clearanceRadius, dirNorm, s_WallHitBuffer, castDist, GetGroundLayer())
                : Physics2D.RaycastNonAlloc(castOrigin, dirNorm, s_WallHitBuffer, castDist, GetGroundLayer());

            for (int i = 0; i < hitCount; i++)
            {
                var hit = s_WallHitBuffer[i];
                if (hit.collider == null || hit.collider.isTrigger || hit.collider.usedByEffector) continue;
                if (bodyCollider != null && hit.collider == bodyCollider) continue;
                if (CROW.Environment.StairPlatform.IsStairCollider(hit.collider)) continue;

                return false;
            }

            return true;
        }

        public bool CanSeePlayer(float frontRange, float backRange, float maxVerticalDelta = 5.5f)
        {
            if (!AlwaysAwareOfPlayer && respawnAggroGraceTimer > 0f) return false;
            FindPlayerIfNeeded();
            if (playerTransform == null) return false;
            if (!IsFloorUnlockedCached()) return false;
            if (unlimitedHuntRange) return true;

            if (!AlwaysAwareOfPlayer)
            {
                var sectorMgr = CROW.Environment.StageSectorManager.Instance;
                if (sectorMgr != null && sectorMgr.Sectors != null && sectorMgr.Sectors.Count > 0)
                {
                    if (sectorMgr.FindSectorIndexForEnemyPosition(transform.position) != sectorMgr.FindSectorIndexForEnemyPosition(playerTransform.position))
                    {
                        return false;
                    }
                }
                else
                {
                    if ((transform.position.x < 101.5f) != (playerTransform.position.x < 101.5f)) return false;

                    int enemySector = Mathf.FloorToInt((transform.position.y + 0.8f) / 9.60f) + 1;
                    int playerSector = Mathf.FloorToInt((playerTransform.position.y + 0.8f) / 9.60f) + 1;
                    if (enemySector != playerSector) return false;
                }
            }

            float dx = playerTransform.position.x - transform.position.x;
            float dy = Mathf.Abs(playerTransform.position.y - transform.position.y);

            // 경계(추격/타깃기억/계단) 상태일 때 시야 범위를 복층 구역 전체(상하 8.5m)로 대폭 확장
            float effectiveVerticalLimit = Mathf.Max(maxVerticalDelta, 5.5f);
            float effectiveFrontRange = frontRange;
            float effectiveBackRange = backRange;

            bool isAlert = AlwaysAwareOfPlayer || (currentState == EnemyState.Chase) || (targetMemoryTimer > 0f) || isClimbingStairs;
            if (isAlert)
            {
                effectiveVerticalLimit = Mathf.Max(effectiveVerticalLimit, AlwaysAwareOfPlayer ? 14.0f : 8.0f);
                effectiveFrontRange = Mathf.Max(effectiveFrontRange, AlwaysAwareOfPlayer ? 36.0f : 14.0f);
                effectiveBackRange = Mathf.Max(effectiveBackRange, AlwaysAwareOfPlayer ? 36.0f : 8.0f); // 어그로 상태에서는 뒤통수 시야도 확장
            }

            if (dy > effectiveVerticalLimit) return false;

            bool isFacingPlayer = (dx >= 0f && FacingDirection >= 0f) || (dx < 0f && FacingDirection < 0f);
            float dist = Mathf.Abs(dx);
            return isFacingPlayer ? (dist <= effectiveFrontRange) : (dist <= effectiveBackRange);
        }

        protected void SetRespawnAggroGrace(float duration)
        {
            respawnAggroGraceTimer = alwaysAwareOfPlayer ? 0f : Mathf.Max(0f, duration);
        }

        protected void NotifyArmorState(bool hasArmor)
        {
            OnArmorStateChanged?.Invoke(hasArmor);
        }

        protected void FindPlayerIfNeeded()
        {
            if (playerTransform != null) return;

            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null)
            {
                playerTransform = playerObj.transform;
                return;
            }

            PlayerMovement pm = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
            if (pm != null)
            {
                playerTransform = pm.transform;
            }
        }

        public Vector3 GetSafeSpawnPosition()
        {
            if (spawnPosition == Vector3.zero)
            {
                spawnPosition = transform.position;
            }
            return new Vector3(spawnPosition.x, Mathf.Max(spawnPosition.y, 0.04f), spawnPosition.z);
        }

        protected void ResetBasePhysicsAndPosition()
        {
            EnsureComponents();
            StopAllCoroutines();
            CombatBloodVfx.DespawnCorpsePool(transform);

            if (knockbackReceiver != null)
            {
                knockbackReceiver.ClearKnockback();
            }

            Vector3 safePos = GetSafeSpawnPosition();
            transform.position = safePos;
            if (rb != null)
            {
                rb.simulated = true;
                rb.position = safePos;
                rb.linearVelocity = Vector2.zero;
                rb.gravityScale = defaultGravityScale;
            }

            if (bodyCollider != null)
            {
                // 플레이어 본체와의 충돌 무시를 명시적으로 보장하여 리스폰 겹침 시 밀침/끼임 완전 방지
                FindPlayerIfNeeded();
                if (playerTransform != null)
                {
                    Collider2D pCol = playerTransform.GetComponent<Collider2D>();
                    if (pCol != null)
                    {
                        Physics2D.IgnoreCollision(bodyCollider, pCol, true);
                    }
                }
                bodyCollider.enabled = true;
            }

            Physics2D.SyncTransforms();

            if (hurtboxObject != null)
            {
                hurtboxObject.SetActive(true);
                var hCol = hurtboxObject.GetComponent<Collider2D>();
                if (hCol != null) hCol.enabled = true;
            }

            isClimbingStairs = false;
            stairEntryFromTop = false;
            stairClimbingUp = false;
            activeStair = null;
            desiredStair = null;
            desiredStairAscend = false;
            stairMountCooldownTimer = 0f;
            lastEnemyNodeId = -1;
            lastPlayerNodeId = -1;
            targetMemoryTimer = 0f;
            persistentPlayerAwareness = false;
            unlimitedHuntRange = false;
            lastKnownPlayerPosition = safePos;
            hasAwakenedFromWork = false;
            workSparkTimer = 0.25f;
            isJumping = false;
            jumpCooldownTimer = 0f;
            hasJumpTarget = false;
            hasDropLedgeTarget = false;
            hasAirborneJumpDestinationX = false;
            currentTargetJumpPlatform = null;
            RestoreDroppedPlatforms();
            RestoreStairOrJumpIgnoredPlatforms();
            dropThroughTimer = 0f;
            dropThroughCooldownTimer = 0f;
            RestoreStairDoorTransitState(forceEnable: true);
            stairDoorCooldownTimer = 0f;
            cachedUnlockVersion = -1;
            spawnSettleTimer = 0.6f;
            respawnAggroGraceTimer = 0f;
            lastAppliedActiveStair = null;
            stairsCollisionInitialized = false;
            UpdateStairCollisions();

            var vf = GetComponent<EnemyVisualFeedback>();
            if (vf != null)
            {
                vf.ResetVisualState();
            }
        }

        public float LastDeathImpactDirX { get; private set; } = -1f;

        /// <summary>
        /// 인간형 적 사망 공통 처리: 판정 콜라이더 비활성화 후 타격 방향을 바라보며 뒤로 날아가는 넉백 비행,
        /// 방향성 유혈 분출, 바닥 착지 시 혈웅덩이 생성을 수행합니다.
        /// </summary>
        protected void ExecuteDeathImpact(HitInfo hitInfo)
        {
            EnsureComponents();

            float footBottomOffset = bodyCollider != null
                ? Mathf.Max(0f, transform.position.y - bodyCollider.bounds.min.y)
                : 0f;
            float halfWidth = bodyCollider != null ? bodyCollider.size.x * 0.5f : 0.32f;

            if (hurtboxObject != null) hurtboxObject.SetActive(false);
            if (bodyCollider != null) bodyCollider.enabled = false;
            if (knockbackReceiver != null) knockbackReceiver.ClearKnockback();

            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
                rb.simulated = false;
            }

            float dirX = Mathf.Abs(hitInfo.HitDirection.x) > 0.05f
                ? Mathf.Sign(hitInfo.HitDirection.x)
                : -facingDirection;
            LastDeathImpactDirX = dirX;

            // 사망 애니메이션이 공격자 반대 방향(날아가는 방향)으로 자연스럽게 쓰러지도록 피격 방향을 마주봄
            SetFacing(-dirX);
            SetState(EnemyState.Dead);

            Vector2 burstOrigin = hitInfo.HitPoint != Vector2.zero
                ? hitInfo.HitPoint
                : (Vector2)transform.position + Vector2.up * 0.65f;

            CombatBloodVfx.SpawnBloodBurst(burstOrigin, new Vector2(dirX, 0.25f), GetWallLayer(), count: 34, ownerCorpse: transform);
            CombatImpactFeedback.PlayEnemyHitImpact(burstOrigin, hitInfo.HitDirection, new Color(1.0f, 0.20f, 0.28f, 1f), isKill: true);

            StartCoroutine(DeathFlightRoutine(dirX, hitInfo, footBottomOffset, halfWidth));
        }

        private IEnumerator DeathFlightRoutine(float dirX, HitInfo hitInfo, float footBottomOffset, float halfWidth)
        {
            float baseSpeed = hitInfo.AttackType == AttackType.Projectile ? 7.4f : 9.4f;
            float launchSpeed = Mathf.Max(baseSpeed, hitInfo.KnockbackForce * 1.45f);
            float vx = dirX * launchSpeed;
            float vy = 2.85f;
            const float Gravity = 24f;
            const float GroundSlideDecel = 23f;

            Vector3 pos = transform.position;
            LayerMask wallMask = GetWallLayer();
            LayerMask floorMask = GetGroundLayer();
            bool poolSpawned = false;
            bool wallSplattered = false;
            float nextTrailBloodTime = 0.07f;
            int trailBurstsLeft = 3;
            float elapsed = 0f;

            while (IsDead && elapsed < 1.5f)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.033f);
                if (dt <= 0.0001f)
                {
                    yield return null;
                    continue;
                }
                elapsed += dt;

                vy -= Gravity * dt;
                float dx = vx * dt;

                // 수평 벽면 충돌 검사 (문/벽 통과 방지 + 벽 혈흔)
                if (Mathf.Abs(dx) > 0.0001f)
                {
                    float stepDirX = Mathf.Sign(dx);
                    Vector2 wallOrigin = new Vector2(pos.x, pos.y + 0.55f);
                    float castDist = halfWidth + Mathf.Abs(dx) + 0.06f;
                    int wCount = Physics2D.RaycastNonAlloc(wallOrigin, new Vector2(stepDirX, 0f), s_WallHitBuffer, castDist, wallMask);

                    bool blocked = false;
                    float nearestWallDist = float.MaxValue;
                    RaycastHit2D wallHit = default;
                    for (int i = 0; i < wCount; i++)
                    {
                        var h = s_WallHitBuffer[i];
                        if (h.collider == null || h.collider.isTrigger) continue;
                        if (h.collider.usedByEffector || CROW.Environment.StairPlatform.IsStairCollider(h.collider)) continue;
                        if (h.distance < nearestWallDist)
                        {
                            nearestWallDist = h.distance;
                            wallHit = h;
                            blocked = true;
                        }
                    }

                    if (blocked)
                    {
                        pos.x = wallHit.point.x - stepDirX * halfWidth;
                        vx = -vx * 0.16f;
                        if (!wallSplattered)
                        {
                            wallSplattered = true;
                            CombatBloodVfx.SpawnBloodBurst(wallHit.point, new Vector2(-stepDirX * 0.45f, 0.2f), wallMask, count: 14, ownerCorpse: transform);
                        }
                    }
                    else
                    {
                        pos.x += dx;
                    }
                }

                float prevFootY = pos.y - footBottomOffset;
                float dy = vy * dt;
                pos.y += dy;
                float nextFootY = pos.y - footBottomOffset;

                bool grounded = false;
                if (vy <= 0f)
                {
                    float sweepTopY = Mathf.Max(prevFootY, nextFootY) + 0.28f;
                    float sweepLen = Mathf.Max(0.45f, sweepTopY - nextFootY + 0.25f);
                    if (TryFindDeathFloorY(pos.x, prevFootY, sweepTopY, sweepLen, floorMask, out float floorY) && nextFootY <= floorY + 0.04f)
                    {
                        pos.y = floorY + footBottomOffset;
                        grounded = true;

                        if (!poolSpawned && elapsed >= 0.12f)
                        {
                            poolSpawned = true;
                            CombatBloodVfx.SpawnCorpseBloodPool(transform, dirX, floorY);
                        }

                        if (vy < -3.8f)
                        {
                            vy = -vy * 0.14f;
                        }
                        else
                        {
                            vy = 0f;
                        }

                        vx = Mathf.MoveTowards(vx, 0f, GroundSlideDecel * dt);
                    }
                }

                transform.position = pos;
                if (rb != null) rb.position = pos;

                if (trailBurstsLeft > 0 && elapsed >= nextTrailBloodTime && Mathf.Abs(vx) > 2.0f)
                {
                    trailBurstsLeft--;
                    nextTrailBloodTime += 0.09f;
                    CombatBloodVfx.SpawnFlightTrailDrops(new Vector2(pos.x, pos.y + 0.45f), dirX, wallMask, count: 5, ownerCorpse: transform);
                }

                if (grounded && Mathf.Abs(vx) <= 0.05f && elapsed >= 0.32f)
                {
                    if (!poolSpawned)
                    {
                        poolSpawned = true;
                        CombatBloodVfx.SpawnCorpseBloodPool(transform, dirX, pos.y - footBottomOffset);
                    }
                    break;
                }

                yield return null;
            }

            if (!poolSpawned && IsDead)
            {
                float curFootY = transform.position.y - footBottomOffset;
                float finalFloorY = TryFindDeathFloorY(transform.position.x, curFootY, curFootY + 0.35f, 1.5f, floorMask, out float fy)
                    ? fy
                    : curFootY;
                CombatBloodVfx.SpawnCorpseBloodPool(transform, dirX, finalFloorY);
            }
        }

        private static bool TryFindDeathFloorY(float posX, float prevFootY, float sweepTopY, float sweepLen, LayerMask floorMask, out float floorY)
        {
            floorY = float.MinValue;
            Vector2 rayStart = new Vector2(posX, sweepTopY);
            int hitCount = Physics2D.RaycastNonAlloc(rayStart, Vector2.down, s_GroundHitBuffer, sweepLen, floorMask);
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                var hit = s_GroundHitBuffer[i];
                if (hit.collider == null || hit.collider.isTrigger) continue;
                if (hit.point.y > prevFootY + 0.24f) continue;

                if (!found || hit.point.y > floorY)
                {
                    floorY = hit.point.y;
                    found = true;
                }
            }
            return found;
        }

        public virtual bool WillDieFromDashSlash(Vector2 attackerOrigin, Vector2 dashDir, bool ignoresGuard)
        {
            return !IsDead;
        }

        public abstract void ResetEnemy();

        public abstract void TakeDamage(HitInfo hitInfo);
    }
}
