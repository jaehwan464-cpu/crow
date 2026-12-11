using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using CROW.Boss;
using CROW.CameraSystem;
using CROW.Combat;
using CROW.Enemy;
using CROW.Player;

namespace CROW.Environment
{
    [Serializable]
    public class StageSectorDefinition
    {
        public string sectorName = "Sector";
        public Vector3 checkpointSpawnPosition;
        public Vector2 boundsMin;
        public Vector2 boundsMax;
        public bool useCustomEnemyBounds = false;
        public Vector2 enemyBoundsMin;
        public Vector2 enemyBoundsMax;
        public BoxCollider2D barrierCollider;
        public Transform barrierVisualTransform;
        public SpriteRenderer[] barrierStatusRenderers;
        public bool slideVertical = true;
        public float openSlideOffset = 2.8f;

        [NonSerialized] public readonly List<EnemyBase> sectorEnemies = new List<EnemyBase>();
        [NonSerialized] public readonly List<EnemyBase> ambushEnemies = new List<EnemyBase>();
        [NonSerialized] public readonly List<Collider2D> floorHatchColliders = new List<Collider2D>(4);
        [NonSerialized] public float floorHatchTopY;
        [NonSerialized] public bool isFloorHatchSealed;
        [NonSerialized] public bool ambushTriggered;
        [NonSerialized] public bool isCleared;
        [NonSerialized] public Vector3 initialBarrierLocalPos;
        [NonSerialized] public bool initialPosCached;
    }

    /// <summary>
    /// 다중 씬(슬럼 초반/후반, 공장 하층/상층, 보스전) 구역(Sector) 체크포인트 및 씬 전환 컨트롤러.
    /// - 각 구역의 적을 모두 처치해야 다음 구역 경계(또는 스테이지 출구)가 개방됩니다.
    /// - 사망 또는 R 재시작 시 현재 진행 중인 구역의 체크포인트에서 시작하며, 이미 클리어한 이전 구역의 적은 부활하지 않습니다.
    /// </summary>
    [DefaultExecutionOrder(20)]
    public class StageSectorManager : MonoBehaviour
    {
        private static StageSectorManager instance;
        public static StageSectorManager Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = UnityEngine.Object.FindFirstObjectByType<StageSectorManager>();
                }
                return instance;
            }
            private set => instance = value;
        }

        [Header("Stage Info & Progression")]
        [SerializeField] private string stageDisplayTitle = "STAGE 1 - SLUM OUTSKIRTS";
        [SerializeField] private string nextSceneName = "";
        [SerializeField] private bool isBossStage = false;
        [SerializeField] private bool useCameraStageBounds = true;
        [SerializeField] private bool lockCameraToActiveSector = false;
        [SerializeField] private bool lockCameraVerticallyToActiveSector = false;
        [SerializeField] private float playerCameraEdgeMargin = 0.45f;
        [SerializeField] private Vector2 stageCameraBoundsMin = new Vector2(-10f, -4f);
        [SerializeField] private Vector2 stageCameraBoundsMax = new Vector2(120f, 24f);

        [Header("Exit Zone (Unlocked when all sectors cleared)")]
        [SerializeField] private Vector2 exitZoneCenter = new Vector2(105f, 1.5f);
        [SerializeField] private Vector2 exitZoneSize = new Vector2(3.5f, 5.0f);
        [SerializeField] private SpriteRenderer[] exitStatusRenderers;

        [Header("Sectors (Sequential Checkpoints)")]
        [SerializeField] private List<StageSectorDefinition> sectors = new List<StageSectorDefinition>();

        [Header("Out-Of-Bounds Fall Death")]
        [SerializeField] private bool enableFallDeath = false;
        [SerializeField] private float fallDeathY = -8.0f;

        [Header("Last-Standing Straggler Auto-Hunt")]
        [SerializeField] private bool enableLastStandingAutoHunt = true;
        [SerializeField] private int autoHuntRemainingThreshold = 2;
        [SerializeField] private float autoHuntIdleDelay = 4.0f;
        [SerializeField] private float autoHuntNoKillBypassDelay = 7.0f;

        private int activeSectorIndex = 0;
        private bool stageAllCleared = false;
        private bool bossDefeated = false;
        private bool isTransitioningScene = false;
        private static bool pendingJumpToWallShaftOnLoad = false;
        private int lastWallShaftPairIndex = -1;
        private float stageBannerTimer = 3.2f;
        private float sectorClearBannerTimer = 0f;
        private string activeBannerText = "";

        private int trackedHuntSectorIndex = -1;
        private float sectorCombatIdleTimer = 0f;
        private bool anyEnemyDiedInTrackedSector = false;
        private bool sectorHuntBannerShown = false;
        private bool cachedTutorialGateChecked = false;
        private bool isTutorialGateScene = false;
        private readonly List<EnemyBase> trackableStragglersScratch = new List<EnemyBase>(8);

        private PlayerMovement playerMovement;
        private PlayerHealth playerHealth;
        private Rigidbody2D playerRb;
        private BoxCollider2D playerBodyCollider;
        private float activeCameraLockMinX;
        private float activeCameraLockMaxX;
        private float activeCameraLockMinY;
        private float activeCameraLockMaxY;
        private readonly Dictionary<EnemyBase, int> enemySectorIndexMap = new Dictionary<EnemyBase, int>(96);
        private static readonly Color LockedColor = new Color(1.0f, 0.22f, 0.20f, 0.95f);
        private static readonly Color UnlockedColor = new Color(0.20f, 1.0f, 0.48f, 0.95f);

        public int ActiveSectorIndex => activeSectorIndex;
        public bool IsStageAllCleared => stageAllCleared;
        public string StageDisplayTitle => stageDisplayTitle;
        public bool IsBossStage => isBossStage;
        public bool IsBossDefeated => bossDefeated;
        public string ActiveBannerText => activeBannerText;
        public float SectorClearBannerTimer => sectorClearBannerTimer;
        public float StageBannerTimer => stageBannerTimer;
        public IReadOnlyList<StageSectorDefinition> Sectors => sectors;

        public static bool IsPositionUnlocked(Vector2 worldPos)
        {
            if (instance == null || !instance.isActiveAndEnabled || instance.sectors == null || instance.sectors.Count == 0)
            {
                return true;
            }

            int idx = instance.FindSectorIndexForPosition(worldPos);
            if (idx < 0) return true;
            return idx <= instance.activeSectorIndex;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            if (!enableFallDeath && gameObject.scene.name == "02_Slum_Late")
            {
                enableFallDeath = true;
                fallDeathY = -14.5f;
            }
            else if (gameObject.scene.name == "02_Slum_Late" && fallDeathY > -14.5f)
            {
                fallDeathY = -14.5f;
            }
            EnemyBase.InvalidateSceneNavCaches();
        }

        private void OnEnable()
        {
            EnemyBase.OnEnemyDiedGlobal += HandleEnemyDied;
            BossSecurityRobot.OnBossDiedGlobal += HandleBossDied;
        }

        private void OnDisable()
        {
            EnemyBase.OnEnemyDiedGlobal -= HandleEnemyDied;
            BossSecurityRobot.OnBossDiedGlobal -= HandleBossDied;
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        private void Start()
        {
            InitializeSectorsAndEnemies();
        }

        public void ConfigureStage(
            string title,
            string nextScene,
            bool bossStage,
            Vector2 camMin,
            Vector2 camMax,
            Vector2 exitCenter,
            Vector2 exitSize,
            List<StageSectorDefinition> sectorDefs,
            SpriteRenderer[] exitRenderers = null)
        {
            stageDisplayTitle = title;
            nextSceneName = nextScene;
            isBossStage = bossStage;
            useCameraStageBounds = !bossStage;
            stageCameraBoundsMin = camMin;
            stageCameraBoundsMax = camMax;
            exitZoneCenter = exitCenter;
            exitZoneSize = exitSize;
            sectors = sectorDefs ?? new List<StageSectorDefinition>();
            exitStatusRenderers = exitRenderers;
        }

        public void InitializeSectorsAndEnemies()
        {
            if (playerMovement == null)
            {
                playerMovement = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
            }
            if (playerMovement != null)
            {
                playerBodyCollider = playerMovement.GetComponent<BoxCollider2D>();
            }

            BoxCollider2D[] allGroundColliders = lockCameraVerticallyToActiveSector
                ? UnityEngine.Object.FindObjectsByType<BoxCollider2D>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                : null;
            int groundLayerMask = LayerMask.NameToLayer("Ground");

            for (int i = 0; i < sectors.Count; i++)
            {
                var s = sectors[i];
                s.sectorEnemies.Clear();
                s.ambushEnemies.Clear();
                s.ambushTriggered = false;
                s.isCleared = false;
                if (s.barrierVisualTransform != null && !s.initialPosCached)
                {
                    s.initialBarrierLocalPos = s.barrierVisualTransform.localPosition;
                    s.initialPosCached = true;
                }
                CacheFloorHatchColliders(s, i, allGroundColliders, groundLayerMask);
                SetSectorFloorHatchSealed(s, false);
            }

            EnemyBase[] allEnemies = UnityEngine.Object.FindObjectsByType<EnemyBase>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            enemySectorIndexMap.Clear();
            for (int i = 0; i < allEnemies.Length; i++)
            {
                EnemyBase e = allEnemies[i];
                if (e == null) continue;
                var opt = e.GetComponent<SlumOptionalEnemyMarker>();
                if (opt != null) opt.hasBecomeRequired = false;
                var amb = e.GetComponent<SlumAmbushMember>();
                int sectorIdx = (opt != null && opt.parentSectorIndex >= 0 && opt.parentSectorIndex < sectors.Count)
                    ? opt.parentSectorIndex
                    : ((amb != null && amb.sectorIndex >= 0 && amb.sectorIndex < sectors.Count)
                        ? amb.sectorIndex
                        : FindSectorIndexForEnemyPosition(e.transform.position));
                if (sectorIdx >= 0 && sectorIdx < sectors.Count)
                {
                    var sec = sectors[sectorIdx];
                    sec.sectorEnemies.Add(e);
                    enemySectorIndexMap[e] = sectorIdx;
                    if (amb != null || e.name.Contains("_Ambush"))
                    {
                        sec.ambushEnemies.Add(e);
                        e.gameObject.SetActive(false);
                    }
                }
            }

            activeSectorIndex = 0;
            stageAllCleared = false;
            bossDefeated = false;

            if (sectors.Count > 0 && playerMovement != null)
            {
                playerMovement.SetSpawnPosition(sectors[0].checkpointSpawnPosition);
                playerRb = playerMovement.GetComponent<Rigidbody2D>();
            }

            RefreshSectorLocksAndAdvanceIfEmpty();
            RecalculateSectorCameraLockBounds(resetMinToActiveSector: true);
            if (useCameraStageBounds && !isBossStage && CameraFollow.Instance != null)
            {
                CameraFollow.Instance.SnapToTarget();
            }
            LockdownDoor.BumpUnlockVersion();

            if (pendingJumpToWallShaftOnLoad)
            {
                pendingJumpToWallShaftOnLoad = false;
                TryWarpToWallJumpSection();
            }
        }

        public int FindSectorIndexForEnemyPosition(Vector2 pos)
        {
            if (sectors == null || sectors.Count == 0) return -1;

            for (int i = 0; i < sectors.Count; i++)
            {
                var s = sectors[i];
                Vector2 bMin = s.useCustomEnemyBounds ? s.enemyBoundsMin : s.boundsMin;
                Vector2 bMax = s.useCustomEnemyBounds ? s.enemyBoundsMax : s.boundsMax;
                if (pos.x >= bMin.x && pos.x <= bMax.x &&
                    pos.y >= bMin.y && pos.y <= bMax.y)
                {
                    return i;
                }
            }

            return FindSectorIndexForPosition(pos);
        }

        public int FindSectorIndexForPosition(Vector2 pos)
        {
            if (sectors == null || sectors.Count == 0) return -1;

            for (int i = 0; i < sectors.Count; i++)
            {
                var s = sectors[i];
                if (pos.x >= s.boundsMin.x && pos.x <= s.boundsMax.x &&
                    pos.y >= s.boundsMin.y && pos.y <= s.boundsMax.y)
                {
                    return i;
                }
            }

            // Fallback: closest sector center
            int bestIdx = 0;
            float bestDist = float.MaxValue;
            for (int i = 0; i < sectors.Count; i++)
            {
                Vector2 center = (sectors[i].boundsMin + sectors[i].boundsMax) * 0.5f;
                float d = (pos - center).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        private void HandleEnemyDied(EnemyBase deadEnemy)
        {
            anyEnemyDiedInTrackedSector = true;
            sectorCombatIdleTimer = 0f;
            CheckAndTriggerActiveSectorAmbush();
            RefreshSectorLocksAndAdvanceIfEmpty();
        }

        private void CheckAndTriggerActiveSectorAmbush()
        {
            if (isBossStage || sectors == null || activeSectorIndex < 0 || activeSectorIndex >= sectors.Count) return;

            var s = sectors[activeSectorIndex];
            if (s.isCleared || s.ambushTriggered || s.ambushEnemies == null || s.ambushEnemies.Count == 0) return;

            int totalInitial = 0;
            int aliveInitial = 0;
            for (int i = 0; i < s.sectorEnemies.Count; i++)
            {
                EnemyBase e = s.sectorEnemies[i];
                if (e == null || s.ambushEnemies.Contains(e)) continue;
                var opt = e.GetComponent<SlumOptionalEnemyMarker>();
                if (opt != null && !opt.IsCurrentlyRequired) continue;
                totalInitial++;
                if (e.gameObject.activeInHierarchy && !e.IsDead)
                {
                    aliveInitial++;
                }
            }

            if (playerMovement == null)
            {
                playerMovement = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
            }

            float midX = Mathf.Lerp(s.boundsMin.x, s.boundsMax.x, 0.50f);
            bool passedMidpoint = playerMovement != null && playerMovement.transform.position.x >= midX;
            bool halfInitialDefeated = totalInitial == 0 || aliveInitial <= (totalInitial / 2);

            if (passedMidpoint || halfInitialDefeated)
            {
                TriggerSectorAmbush(s);
            }
        }

        private void TriggerSectorAmbush(StageSectorDefinition s)
        {
            if (s == null || s.ambushTriggered) return;
            s.ambushTriggered = true;

            int spawned = 0;
            for (int i = 0; i < s.ambushEnemies.Count; i++)
            {
                EnemyBase e = s.ambushEnemies[i];
                if (e == null) continue;
                e.gameObject.SetActive(true);
                e.ResetEnemy();
                e.ForceAlertPlayer(30f, persistent: true, unlimitedRange: true);
                spawned++;
                if (Application.isPlaying)
                {
                    Hitbox.SpawnSparkEffect((Vector2)e.transform.position + new Vector2(0f, 0.7f), new Color(0.88f, 0.74f, 0.50f, 1f), 0.58f, 0.16f);
                }
            }

            if (spawned > 0)
            {
                activeBannerText = $"⚠ [{s.sectorName}] 매복 적 {spawned}명 출현!";
                sectorClearBannerTimer = 2.2f;
            }
        }

        private bool ShouldRunLastStandingTracking()
        {
            if (isBossStage || stageAllCleared || sectors == null || activeSectorIndex < 0 || activeSectorIndex >= sectors.Count)
            {
                return false;
            }

            if (!cachedTutorialGateChecked)
            {
                cachedTutorialGateChecked = true;
                isTutorialGateScene = SceneManager.GetActiveScene().name == "00_Tutorial_Gate" ||
                                      UnityEngine.Object.FindFirstObjectByType<TutorialGateController>() != null;
            }

            if (isTutorialGateScene) return false;
            if (TutorialGateController.IsInCinematicCutscene) return false;
            if (StageEntryCommsController.IsAnyCommsActive) return false;

            var s = sectors[activeSectorIndex];
            return s != null && !s.isCleared;
        }

        private void ResetAutoHuntTracking()
        {
            trackedHuntSectorIndex = activeSectorIndex;
            sectorCombatIdleTimer = 0f;
            anyEnemyDiedInTrackedSector = false;
            sectorHuntBannerShown = false;
        }

        private static void CollectActiveRequiredEnemiesInSector(StageSectorDefinition s, List<EnemyBase> results)
        {
            results.Clear();
            if (s == null || s.sectorEnemies == null) return;

            for (int i = 0; i < s.sectorEnemies.Count; i++)
            {
                EnemyBase e = s.sectorEnemies[i];
                if (e == null || e.IsDead || !e.gameObject.activeInHierarchy) continue;
                var opt = e.CachedOptionalMarker;
                if (opt != null && !opt.IsCurrentlyRequired) continue;
                results.Add(e);
            }
        }

        private void UpdateLastStandingAutoHunt(float dt)
        {
            if (!enableLastStandingAutoHunt || !ShouldRunLastStandingTracking())
            {
                return;
            }

            if (trackedHuntSectorIndex != activeSectorIndex)
            {
                ResetAutoHuntTracking();
            }

            var s = sectors[activeSectorIndex];
            CollectActiveRequiredEnemiesInSector(s, trackableStragglersScratch);
            int remaining = trackableStragglersScratch.Count;
            if (remaining <= 0 || remaining > Mathf.Max(1, autoHuntRemainingThreshold))
            {
                sectorCombatIdleTimer = 0f;
                return;
            }

            if (playerMovement == null)
            {
                playerMovement = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
            }

            sectorCombatIdleTimer += Mathf.Max(0f, dt);

            float requiredDelay = autoHuntIdleDelay;
            if (!anyEnemyDiedInTrackedSector)
            {
                bool playerReachedRightEdge = playerMovement != null &&
                                              playerMovement.transform.position.x >= Mathf.Lerp(s.boundsMin.x, s.boundsMax.x, 0.72f);
                requiredDelay = playerReachedRightEdge ? Mathf.Min(autoHuntIdleDelay, 3.5f) : autoHuntNoKillBypassDelay;
            }

            if (sectorCombatIdleTimer < requiredDelay)
            {
                return;
            }

            bool triggeredAny = false;
            for (int i = 0; i < remaining; i++)
            {
                EnemyBase e = trackableStragglersScratch[i];
                if (e != null && !e.HasUnlimitedHuntRange)
                {
                    e.ForceAlertPlayer(30f, persistent: true, unlimitedRange: true);
                    triggeredAny = true;
                }
            }

            if (triggeredAny && !sectorHuntBannerShown)
            {
                sectorHuntBannerShown = true;
                if (sectorClearBannerTimer <= 0.1f)
                {
                    activeBannerText = $"잔여 적 {remaining}명 위치 포착 — 자동 추적 시작";
                    sectorClearBannerTimer = 2.4f;
                }
            }
        }

        /// <summary>
        /// 현재 활성 구역에 소수(autoHuntRemainingThreshold 이하)의 필수 적이 남아 있을 때 HUD 엣지 마커용 대상 목록을 채웁니다.
        /// </summary>
        public void FillRemainingTrackableEnemies(List<EnemyBase> dest, out bool isAutoHuntActive, out float idleSeconds)
        {
            dest.Clear();
            isAutoHuntActive = false;
            idleSeconds = sectorCombatIdleTimer;

            if (!ShouldRunLastStandingTracking()) return;
            if (trackedHuntSectorIndex != activeSectorIndex) return;

            var s = sectors[activeSectorIndex];
            CollectActiveRequiredEnemiesInSector(s, trackableStragglersScratch);
            int remaining = trackableStragglersScratch.Count;
            if (remaining <= 0 || remaining > Mathf.Max(1, autoHuntRemainingThreshold)) return;

            for (int i = 0; i < remaining; i++)
            {
                EnemyBase e = trackableStragglersScratch[i];
                if (e == null) continue;
                dest.Add(e);
                if (e.HasUnlimitedHuntRange) isAutoHuntActive = true;
            }
        }

        private void HandleBossDied()
        {
            bossDefeated = true;
            stageAllCleared = true;
            UpdateExitStatusVisuals(true);
            if (FactoryOwnerEndingController.Instance != null)
            {
                activeBannerText = "★ 시제품 보안 로봇 격파! 우측 사령실 방폭문 콘솔(녹색 비상등)에서 [E] 키로 문을 여세요 ★";
                sectorClearBannerTimer = 5.5f;
            }
            else
            {
                activeBannerText = "★ 시제품 보안 로봇 파괴 완료! (MISSION COMPLETE) ★\n[R] 보스전 재도전   |   [1] 1스테이지(슬럼가 초반)부터 다시 시작";
                sectorClearBannerTimer = 999f;
            }
        }

        private void RefreshSectorLocksAndAdvanceIfEmpty()
        {
            if (isBossStage)
            {
                return;
            }

            if (sectors == null || sectors.Count == 0)
            {
                stageAllCleared = true;
                UpdateExitStatusVisuals(true);
                return;
            }

            bool anySectorUnlockedThisCall = false;

            for (int i = 0; i < sectors.Count; i++)
            {
                var s = sectors[i];
                if (!s.isCleared && !s.ambushTriggered && i == activeSectorIndex && s.ambushEnemies != null && s.ambushEnemies.Count > 0)
                {
                    // Never allow a sector to clear before its 1/3 ambush wave has spawned
                    bool anyInitialAlive = false;
                    for (int j = 0; j < s.sectorEnemies.Count; j++)
                    {
                        EnemyBase e = s.sectorEnemies[j];
                        if (e == null || s.ambushEnemies.Contains(e)) continue;
                        var opt = e.GetComponent<SlumOptionalEnemyMarker>();
                        if (opt != null && !opt.IsCurrentlyRequired) continue;
                        if (e.gameObject.activeInHierarchy && !e.IsDead)
                        {
                            anyInitialAlive = true;
                            break;
                        }
                    }
                    if (!anyInitialAlive)
                    {
                        TriggerSectorAmbush(s);
                    }
                }

                bool allDead = true;
                for (int j = 0; j < s.sectorEnemies.Count; j++)
                {
                    EnemyBase e = s.sectorEnemies[j];
                    if (e == null) continue;
                    var opt = e.GetComponent<SlumOptionalEnemyMarker>();
                    if (opt != null && !opt.IsCurrentlyRequired) continue;
                    bool isWaitingInAmbush = !s.ambushTriggered && s.ambushEnemies != null && s.ambushEnemies.Contains(e);
                    if (isWaitingInAmbush || (e.gameObject.activeInHierarchy && !e.IsDead))
                    {
                        allDead = false;
                        break;
                    }
                }

                if (allDead && !s.isCleared && i <= activeSectorIndex)
                {
                    s.isCleared = true;
                    anySectorUnlockedThisCall = true;
                    SetSectorBarrierLocked(s, false);

                    if (i + 1 < sectors.Count)
                    {
                        activeSectorIndex = i + 1;
                        if (playerMovement != null)
                        {
                            playerMovement.SetSpawnPosition(sectors[activeSectorIndex].checkpointSpawnPosition);
                            var overload = playerMovement.GetComponent<PlayerSkill_Overload>();
                            if (overload != null) overload.CaptureCheckpointGauge();
                        }
                        activeBannerText = $"[{s.sectorName}] 클리어! → 다음 구역 개방 & 체크포인트 갱신";
                        sectorClearBannerTimer = 2.6f;
                    }
                    else
                    {
                        stageAllCleared = true;
                        UpdateExitStatusVisuals(true);
                        bool hasGatePanel = SlumFactoryGateController.Instance != null;
                        activeBannerText = string.IsNullOrEmpty(nextSceneName)
                            ? "모든 구역 클리어!"
                            : (nextSceneName == "02_Slum_Late"
                                ? "★ 모든 구역 클리어! 오른쪽 다음 구역으로 이동하세요 ★"
                                : (hasGatePanel
                                    ? "★ 스테이지 적 전멸! 공장 입구 제어 패널에서 [E] 키로 정문을 여세요 ★"
                                    : "★ 스테이지 적 전멸! 공장 입구로 이동하세요 ★"));
                        sectorClearBannerTimer = 4.0f;
                    }
                }
                else
                {
                    SetSectorBarrierLocked(s, !s.isCleared);
                }
            }

            if (!stageAllCleared)
            {
                UpdateExitStatusVisuals(false);
            }

            if (anySectorUnlockedThisCall)
            {
                RecalculateSectorCameraLockBounds(resetMinToActiveSector: false);
                LockdownDoor.BumpUnlockVersion();
            }
        }

        private BoxCollider2D EnsurePlayerBodyCollider()
        {
            if (playerBodyCollider == null && playerMovement != null)
            {
                playerBodyCollider = playerMovement.GetComponent<BoxCollider2D>();
            }
            return playerBodyCollider;
        }

        private void CacheFloorHatchColliders(StageSectorDefinition s, int sectorIndex, BoxCollider2D[] allColliders, int groundLayer)
        {
            if (s == null) return;
            s.floorHatchColliders.Clear();
            s.floorHatchTopY = s.boundsMax.y;
            s.isFloorHatchSealed = false;

            if (!lockCameraVerticallyToActiveSector || allColliders == null || sectorIndex >= sectors.Count - 1 || s.barrierCollider == null)
            {
                return;
            }
            if (sectors[sectorIndex + 1].boundsMin.y < s.boundsMax.y - 0.25f)
            {
                return;
            }

            Vector2 barCenter = (Vector2)s.barrierCollider.transform.TransformPoint(s.barrierCollider.offset);
            Vector2 barSize = Vector2.Scale(s.barrierCollider.size, (Vector2)s.barrierCollider.transform.lossyScale);
            float halfW = Mathf.Abs(barSize.x) * 0.5f + 0.35f;
            float gateMinX = barCenter.x - halfW;
            float gateMaxX = barCenter.x + halfW;
            float boundaryY = s.boundsMax.y;

            for (int i = 0; i < allColliders.Length; i++)
            {
                BoxCollider2D col = allColliders[i];
                if (col == null || col == s.barrierCollider || col.isTrigger) continue;
                if (groundLayer >= 0 && col.gameObject.layer != groundLayer) continue;
                if (!col.usedByEffector || col.GetComponent<StairPlatform>() != null) continue;

                Vector2 cCenter = (Vector2)col.transform.TransformPoint(col.offset);
                Vector2 cSize = Vector2.Scale(col.size, (Vector2)col.transform.lossyScale);
                float cHalfW = Mathf.Abs(cSize.x) * 0.5f;
                float cHalfH = Mathf.Abs(cSize.y) * 0.5f;
                float colMinX = cCenter.x - cHalfW;
                float colMaxX = cCenter.x + cHalfW;
                float colMaxY = cCenter.y + cHalfH;

                if (colMaxX >= gateMinX && colMinX <= gateMaxX && Mathf.Abs(colMaxY - boundaryY) <= 0.45f)
                {
                    s.floorHatchColliders.Add(col);
                    if (colMaxY > s.floorHatchTopY)
                    {
                        s.floorHatchTopY = colMaxY;
                    }
                }
            }
        }

        private void SetSectorFloorHatchSealed(StageSectorDefinition s, bool sealedState)
        {
            if (s == null) return;
            s.isFloorHatchSealed = sealedState;
            BoxCollider2D playerCol = EnsurePlayerBodyCollider();

            for (int i = 0; i < s.floorHatchColliders.Count; i++)
            {
                Collider2D col = s.floorHatchColliders[i];
                if (col == null) continue;
                col.usedByEffector = !sealedState;
                PlatformEffector2D eff = col.GetComponent<PlatformEffector2D>();
                if (eff != null)
                {
                    eff.enabled = !sealedState;
                }
                if (sealedState && playerCol != null)
                {
                    Physics2D.IgnoreCollision(playerCol, col, false);
                }
            }

            if (sealedState && s.isCleared)
            {
                // Keep the tall gate collider disabled above floorTop so the player's feet don't snag,
                // while visually shutting the hatch slab & beacons.
                if (s.barrierCollider != null)
                {
                    s.barrierCollider.enabled = false;
                }
                if (s.barrierVisualTransform != null && s.initialPosCached)
                {
                    s.barrierVisualTransform.localPosition = s.initialBarrierLocalPos;
                }
                if (s.barrierStatusRenderers != null)
                {
                    for (int i = 0; i < s.barrierStatusRenderers.Length; i++)
                    {
                        if (s.barrierStatusRenderers[i] != null)
                        {
                            s.barrierStatusRenderers[i].color = LockedColor;
                        }
                    }
                }
            }
        }

        private void UpdateVerticalFloorHatchSeals()
        {
            if (!lockCameraVerticallyToActiveSector || sectors == null || sectors.Count == 0 || playerMovement == null)
            {
                return;
            }

            BoxCollider2D playerCol = EnsurePlayerBodyCollider();
            float playerFeetY;
            if (playerCol != null)
            {
                Vector2 pCenter = (Vector2)playerCol.transform.TransformPoint(playerCol.offset);
                Vector2 pSize = Vector2.Scale(playerCol.size, (Vector2)playerCol.transform.lossyScale);
                playerFeetY = pCenter.y - Mathf.Abs(pSize.y) * 0.5f;
            }
            else
            {
                playerFeetY = playerMovement.transform.position.y;
            }

            for (int i = 0; i < activeSectorIndex && i < sectors.Count; i++)
            {
                var sec = sectors[i];
                if (sec == null || !sec.isCleared || sec.isFloorHatchSealed) continue;

                float hatchTop = sec.floorHatchTopY > 0f ? sec.floorHatchTopY : sec.boundsMax.y;
                bool climbedOntoUpperFloor =
                    playerFeetY >= hatchTop + 0.04f ||
                    (playerMovement.IsGrounded && playerFeetY >= hatchTop - 0.03f);

                if (climbedOntoUpperFloor)
                {
                    SetSectorFloorHatchSealed(sec, true);
                }
            }
        }

        private void SetSectorBarrierLocked(StageSectorDefinition s, bool locked)
        {
            if (s.barrierCollider != null)
            {
                s.barrierCollider.enabled = locked;
            }

            bool visualClosed = locked || s.isFloorHatchSealed;
            if (s.barrierVisualTransform != null && s.initialPosCached)
            {
                Vector3 offset = s.slideVertical
                    ? new Vector3(0f, visualClosed ? 0f : s.openSlideOffset, 0f)
                    : new Vector3(visualClosed ? 0f : s.openSlideOffset, 0f, 0f);
                s.barrierVisualTransform.localPosition = s.initialBarrierLocalPos + offset;
            }

            if (s.barrierStatusRenderers != null)
            {
                Color c = visualClosed ? LockedColor : UnlockedColor;
                for (int i = 0; i < s.barrierStatusRenderers.Length; i++)
                {
                    if (s.barrierStatusRenderers[i] != null)
                    {
                        s.barrierStatusRenderers[i].color = c;
                    }
                }
            }
        }

        private void UpdateExitStatusVisuals(bool unlocked)
        {
            if (exitStatusRenderers == null) return;
            Color c = unlocked ? UnlockedColor : LockedColor;
            for (int i = 0; i < exitStatusRenderers.Length; i++)
            {
                if (exitStatusRenderers[i] != null)
                {
                    exitStatusRenderers[i].color = c;
                }
            }
        }

        /// <summary>
        /// 현재 활성 구역(ActiveSectorIndex) 기준으로 플레이어와 현재/이후 구역 적들만 리셋합니다.
        /// 이미 클리어한 이전 구역(i < activeSectorIndex)은 클리어 상태와 열려 있는 경계를 유지합니다.
        /// </summary>
        public void ResetActiveSectorOnly()
        {
            CombatBloodVfx.DespawnAll();

            if (playerMovement == null)
            {
                playerMovement = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
            }

            if (sectors != null && sectors.Count > 0)
            {
                int clampedIdx = Mathf.Clamp(activeSectorIndex, 0, sectors.Count - 1);

                SlumLowerZoneController activeLowerCtrl = null;
                var lowerCtrls = UnityEngine.Object.FindObjectsByType<SlumLowerZoneController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int k = 0; k < lowerCtrls.Length; k++)
                {
                    if (lowerCtrls[k] != null && lowerCtrls[k].ParentSectorIndex == clampedIdx)
                    {
                        activeLowerCtrl = lowerCtrls[k];
                        break;
                    }
                }

                Vector3 lowerSpawnPos = Vector3.zero;
                bool spawnInLower = activeLowerCtrl != null && activeLowerCtrl.HandleSectorRetryAndChooseLowerSpawn(out lowerSpawnPos);
                bool hasEnteredLower = activeLowerCtrl != null && activeLowerCtrl.HasEnteredLowerZone;

                var allMbs = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int k = 0; k < allMbs.Length; k++)
                {
                    if (allMbs[k] is ISlumSectorResettable resettable && resettable.OwnerSectorIndex >= clampedIdx)
                    {
                        bool enteredThisSectorLower = (resettable.OwnerSectorIndex == clampedIdx) && hasEnteredLower;
                        resettable.ResetForSectorRetry(enteredThisSectorLower);
                    }
                }

                if (playerMovement != null)
                {
                    Vector3 targetSpawn = spawnInLower ? lowerSpawnPos : sectors[clampedIdx].checkpointSpawnPosition;
                    playerMovement.SetSpawnPosition(targetSpawn);
                    playerMovement.ResetToSpawn();
                }

                // If player had already cleared all sectors and died somehow, reset the last sector
                if (stageAllCleared && !isBossStage)
                {
                    stageAllCleared = false;
                    sectors[clampedIdx].isCleared = false;
                }

                for (int i = 0; i < sectors.Count; i++)
                {
                    var s = sectors[i];
                    if (i < clampedIdx && s.isCleared)
                    {
                        // Keep cleared sector enemies dead/inactive and keep climbed floor hatches sealed
                        SetSectorBarrierLocked(s, false);
                        if (lockCameraVerticallyToActiveSector)
                        {
                            SetSectorFloorHatchSealed(s, true);
                        }
                        continue;
                    }

                    SetSectorFloorHatchSealed(s, false);
                    s.isCleared = false;
                    s.ambushTriggered = false;
                    for (int j = 0; j < s.sectorEnemies.Count; j++)
                    {
                        EnemyBase e = s.sectorEnemies[j];
                        if (e == null) continue;
                        var opt = e.GetComponent<SlumOptionalEnemyMarker>();
                        if (opt != null && opt.isLowerPitEnemy && i == clampedIdx && activeLowerCtrl != null)
                        {
                            // Handled by activeLowerCtrl.HandleSectorRetryAndChooseLowerSpawn
                            continue;
                        }
                        if (!e.gameObject.activeSelf) e.gameObject.SetActive(true);
                        e.ResetEnemy();
                        if (s.ambushEnemies != null && s.ambushEnemies.Contains(e))
                        {
                            e.gameObject.SetActive(false);
                        }
                    }
                    SetSectorBarrierLocked(s, s.sectorEnemies.Count > 0);
                }

                if (SlumFactoryGateController.Instance != null)
                {
                    SlumFactoryGateController.Instance.ResetGateState();
                }

                UpdateExitStatusVisuals(stageAllCleared);
            }
            else if (playerMovement != null)
            {
                playerMovement.ResetToSpawn();
            }

            if (isBossStage)
            {
                bossDefeated = false;
                stageAllCleared = false;
                sectorClearBannerTimer = 0f;

                var enc = BossRoomEncounterController.Instance != null
                    ? BossRoomEncounterController.Instance
                    : UnityEngine.Object.FindFirstObjectByType<BossRoomEncounterController>();
                if (enc != null)
                {
                    enc.ResetEncounter();
                }
                else
                {
                    var boss = UnityEngine.Object.FindFirstObjectByType<BossSecurityRobot>();
                    if (boss != null) boss.ResetBoss();
                }
            }

            if (useCameraStageBounds && !isBossStage && CameraFollow.Instance != null)
            {
                CameraFollow.Instance.ResetZoomImmediate();
                RecalculateSectorCameraLockBounds(resetMinToActiveSector: true);
                CameraFollow.Instance.SnapToTarget();
            }

            LockdownDoor.BumpUnlockVersion();
            ResetAutoHuntTracking();
        }

        public void NotifyLowerZoneActivated(SlumLowerZoneController ctrl)
        {
            if (ctrl == null) return;
            if (playerMovement != null)
            {
                playerMovement.SetSpawnPosition(ctrl.LowerCheckpointPosition);
                var overload = playerMovement.GetComponent<PlayerSkill_Overload>();
                if (overload != null) overload.CaptureCheckpointGauge();
            }
            activeBannerText = "⚠ [하부 구역 진입 - 제 11구역 활성화] 하부 적을 모두 처치해야 상부 복귀 통로가 열립니다!";
            sectorClearBannerTimer = 3.2f;
            RecalculateSectorCameraLockBounds(resetMinToActiveSector: false);
            RefreshSectorLocksAndAdvanceIfEmpty();
        }

        public void NotifyLowerZoneCleared(SlumLowerZoneController ctrl)
        {
            if (ctrl == null) return;
            if (playerMovement != null && activeSectorIndex >= 0 && activeSectorIndex < sectors.Count)
            {
                playerMovement.SetSpawnPosition(sectors[activeSectorIndex].checkpointSpawnPosition);
                var overload = playerMovement.GetComponent<PlayerSkill_Overload>();
                if (overload != null) overload.CaptureCheckpointGauge();
            }
            activeBannerText = "★ [하부 구역 클리어] 상부 벽점프 복귀 통로 개방! ★";
            sectorClearBannerTimer = 2.8f;
            RecalculateSectorCameraLockBounds(resetMinToActiveSector: false);
            RefreshSectorLocksAndAdvanceIfEmpty();
        }

        private float GetEffectiveStageCameraMaxY()
        {
            float maxY = stageCameraBoundsMax.y;
            var lowerCtrls = UnityEngine.Object.FindObjectsByType<SlumLowerZoneController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < lowerCtrls.Length; i++)
            {
                if (lowerCtrls[i] != null && lowerCtrls[i].IsCameraCeilingLocked)
                {
                    maxY = Mathf.Min(maxY, lowerCtrls[i].LockedCameraMaxY);
                }
            }
            return maxY;
        }

        private void RecalculateSectorCameraLockBounds(bool resetMinToActiveSector)
        {
            if (!useCameraStageBounds || isBossStage || CameraFollow.Instance == null)
            {
                return;
            }

            float effectiveMaxY = GetEffectiveStageCameraMaxY();

            if ((!lockCameraToActiveSector && !lockCameraVerticallyToActiveSector) || sectors == null || sectors.Count == 0)
            {
                activeCameraLockMinX = stageCameraBoundsMin.x;
                activeCameraLockMaxX = stageCameraBoundsMax.x;
                activeCameraLockMinY = stageCameraBoundsMin.y;
                activeCameraLockMaxY = effectiveMaxY;
                CameraFollow.Instance.SetBounds(true, stageCameraBoundsMin, new Vector2(stageCameraBoundsMax.x, effectiveMaxY));
                return;
            }

            int clampedIdx = Mathf.Clamp(activeSectorIndex, 0, sectors.Count - 1);
            var cur = sectors[clampedIdx];

            if (lockCameraToActiveSector)
            {
                if (resetMinToActiveSector)
                {
                    activeCameraLockMinX = Mathf.Max(stageCameraBoundsMin.x, cur.boundsMin.x);
                }
                activeCameraLockMaxX = stageAllCleared
                    ? stageCameraBoundsMax.x
                    : Mathf.Min(stageCameraBoundsMax.x, cur.boundsMax.x);
            }
            else
            {
                activeCameraLockMinX = stageCameraBoundsMin.x;
                activeCameraLockMaxX = stageCameraBoundsMax.x;
            }

            if (lockCameraVerticallyToActiveSector)
            {
                if (resetMinToActiveSector)
                {
                    activeCameraLockMinY = Mathf.Max(stageCameraBoundsMin.y, cur.boundsMin.y - 1.2f);
                }
                activeCameraLockMaxY = stageAllCleared
                    ? effectiveMaxY
                    : Mathf.Min(effectiveMaxY, cur.boundsMax.y + 1.6f);
            }
            else
            {
                activeCameraLockMinY = stageCameraBoundsMin.y;
                activeCameraLockMaxY = effectiveMaxY;
            }

            CameraFollow.Instance.SetBounds(
                true,
                new Vector2(activeCameraLockMinX, activeCameraLockMinY),
                new Vector2(activeCameraLockMaxX, activeCameraLockMaxY));
        }

        public Vector2 ClampPlayerPositionToActiveSector(Vector2 desiredPos)
        {
            if (FactoryLockdownRoomController.ActiveLockedRoom != null && FactoryLockdownRoomController.ActiveLockedRoom.IsRoomSealed)
            {
                desiredPos = FactoryLockdownRoomController.ActiveLockedRoom.ClampPositionInsideSealedRoom(desiredPos);
            }

            if (lockCameraVerticallyToActiveSector && sectors != null && activeSectorIndex > 0 && activeSectorIndex < sectors.Count)
            {
                var prevSec = sectors[activeSectorIndex - 1];
                if (prevSec != null && prevSec.isFloorHatchSealed)
                {
                    float sealedFloorY = prevSec.floorHatchTopY > 0f ? prevSec.floorHatchTopY : prevSec.boundsMax.y;
                    desiredPos.y = Mathf.Max(desiredPos.y, sealedFloorY);
                }
            }

            if (isBossStage || stageAllCleared || !useCameraStageBounds || sectors == null || sectors.Count == 0)
            {
                return desiredPos;
            }

            int clampedIdx = Mathf.Clamp(activeSectorIndex, 0, sectors.Count - 1);
            var cur = sectors[clampedIdx];

            if (lockCameraToActiveSector)
            {
                float minAllowedX = activeCameraLockMinX + playerCameraEdgeMargin;
                float sectorMaxX = Mathf.Min(stageCameraBoundsMax.x, cur.boundsMax.x);
                float maxAllowedX = Mathf.Min(activeCameraLockMaxX, sectorMaxX) - playerCameraEdgeMargin;
                if (minAllowedX <= maxAllowedX)
                {
                    desiredPos.x = Mathf.Clamp(desiredPos.x, minAllowedX, maxAllowedX);
                }
            }

            if (lockCameraVerticallyToActiveSector)
            {
                float maxAllowedY = activeCameraLockMaxY - 0.65f;
                if (!cur.isCleared)
                {
                    maxAllowedY = Mathf.Min(maxAllowedY, cur.boundsMax.y - 0.90f);
                }
                if (desiredPos.y > maxAllowedY)
                {
                    desiredPos.y = maxAllowedY;
                }
            }

            return desiredPos;
        }

        private void UpdateSectorCameraLockAndClampPlayer(bool isFixedStep = false)
        {
            if ((!lockCameraToActiveSector && !lockCameraVerticallyToActiveSector) || !useCameraStageBounds || isBossStage || sectors == null || sectors.Count == 0)
            {
                return;
            }

            if (playerMovement == null)
            {
                playerMovement = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
                if (playerMovement == null) return;
                playerRb = playerMovement.GetComponent<Rigidbody2D>();
            }
            if (playerRb == null) playerRb = playerMovement.GetComponent<Rigidbody2D>();

            UpdateVerticalFloorHatchSeals();

            if (activeSectorIndex >= 0 && activeSectorIndex < sectors.Count)
            {
                var cur = sectors[activeSectorIndex];
                bool boundsDirty = false;
                bool hasReachedSealedPrevFloor = activeSectorIndex > 0 && sectors[activeSectorIndex - 1] != null && sectors[activeSectorIndex - 1].isFloorHatchSealed;

                if (lockCameraToActiveSector && !stageAllCleared)
                {
                    float targetMinX = Mathf.Max(stageCameraBoundsMin.x, cur.boundsMin.x);
                    if (activeCameraLockMinX < targetMinX && playerMovement.transform.position.x >= targetMinX + 1.5f)
                    {
                        UnityEngine.Camera mainCam = UnityEngine.Camera.main;
                        if (mainCam != null && mainCam.orthographic)
                        {
                            float halfW = mainCam.orthographicSize * mainCam.aspect;
                            float camLeft = mainCam.transform.position.x - halfW;
                            activeCameraLockMinX = Mathf.Max(activeCameraLockMinX, Mathf.Min(targetMinX, camLeft));
                        }
                        activeCameraLockMinX = Mathf.MoveTowards(activeCameraLockMinX, targetMinX, 32f * Time.deltaTime);
                        boundsDirty = true;
                    }
                }

                if (lockCameraVerticallyToActiveSector)
                {
                    float targetMinY = Mathf.Max(stageCameraBoundsMin.y, cur.boundsMin.y);
                    if (activeCameraLockMinY < targetMinY && (hasReachedSealedPrevFloor || playerMovement.transform.position.y >= targetMinY + 1.0f))
                    {
                        UnityEngine.Camera mainCam = UnityEngine.Camera.main;
                        if (mainCam != null && mainCam.orthographic)
                        {
                            float camBottom = mainCam.transform.position.y - mainCam.orthographicSize;
                            activeCameraLockMinY = Mathf.Max(activeCameraLockMinY, Mathf.Min(targetMinY, camBottom));
                        }
                        activeCameraLockMinY = Mathf.MoveTowards(activeCameraLockMinY, targetMinY, 24f * Time.deltaTime);
                        boundsDirty = true;
                    }
                }

                if (boundsDirty && CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.SetBounds(
                        true,
                        new Vector2(activeCameraLockMinX, activeCameraLockMinY),
                        new Vector2(activeCameraLockMaxX, activeCameraLockMaxY));
                }
            }

            Vector3 pos = (isFixedStep && playerRb != null)
                ? new Vector3(playerRb.position.x, playerRb.position.y, playerMovement.transform.position.z)
                : playerMovement.transform.position;
            Vector2 vel = playerRb != null ? playerRb.linearVelocity : Vector2.zero;
            float dt = isFixedStep ? Time.fixedDeltaTime : 0f;
            bool clamped = false;

            if (lockCameraToActiveSector)
            {
                float minAllowedX = activeCameraLockMinX + playerCameraEdgeMargin;
                float maxAllowedX = activeCameraLockMaxX - playerCameraEdgeMargin;
                if (!stageAllCleared && activeSectorIndex >= 0 && activeSectorIndex < sectors.Count)
                {
                    var cur = sectors[activeSectorIndex];
                    float sectorMinX = Mathf.Max(stageCameraBoundsMin.x, cur.boundsMin.x);
                    if (pos.x >= sectorMinX + 1.5f)
                    {
                        minAllowedX = Mathf.Max(minAllowedX, sectorMinX + playerCameraEdgeMargin);
                    }
                    maxAllowedX = Mathf.Min(maxAllowedX, Mathf.Min(stageCameraBoundsMax.x, cur.boundsMax.x) - playerCameraEdgeMargin);
                }
                if (minAllowedX <= maxAllowedX)
                {
                    float predictedX = pos.x + vel.x * dt;
                    if (pos.x < minAllowedX || pos.x > maxAllowedX || predictedX < minAllowedX || predictedX > maxAllowedX)
                    {
                        float clampedX = Mathf.Clamp(pos.x, minAllowedX, maxAllowedX);
                        if (!Mathf.Approximately(clampedX, pos.x))
                        {
                            pos.x = clampedX;
                            clamped = true;
                        }
                        if (playerRb != null)
                        {
                            if ((predictedX <= minAllowedX + 0.001f && vel.x < 0f) ||
                                (predictedX >= maxAllowedX - 0.001f && vel.x > 0f))
                            {
                                vel.x = 0f;
                                playerRb.linearVelocity = vel;
                            }
                        }
                    }
                }
            }

            if (lockCameraVerticallyToActiveSector && activeSectorIndex > 0 && activeSectorIndex < sectors.Count)
            {
                var prevSec = sectors[activeSectorIndex - 1];
                if (prevSec != null && prevSec.isFloorHatchSealed)
                {
                    float floorTop = prevSec.floorHatchTopY > 0f ? prevSec.floorHatchTopY : prevSec.boundsMax.y;
                    float minAllowedY = floorTop - 0.12f;
                    float predictedY = pos.y + vel.y * dt;
                    if (pos.y < minAllowedY || predictedY < minAllowedY)
                    {
                        if (pos.y < minAllowedY)
                        {
                            pos.y = floorTop + 0.02f;
                            clamped = true;
                        }
                        if (playerRb != null && vel.y < 0f)
                        {
                            vel.y = 0f;
                            playerRb.linearVelocity = vel;
                        }
                    }
                }
            }

            if (lockCameraVerticallyToActiveSector && !stageAllCleared)
            {
                float maxAllowedY = activeCameraLockMaxY - 0.65f;
                if (activeSectorIndex >= 0 && activeSectorIndex < sectors.Count && !sectors[activeSectorIndex].isCleared)
                {
                    maxAllowedY = Mathf.Min(maxAllowedY, sectors[activeSectorIndex].boundsMax.y - 0.90f);
                }
                float predictedY = pos.y + vel.y * dt;
                if (pos.y > maxAllowedY || predictedY > maxAllowedY)
                {
                    if (pos.y > maxAllowedY)
                    {
                        pos.y = maxAllowedY;
                        clamped = true;
                    }
                    if (playerRb != null && vel.y > 0f)
                    {
                        vel.y = 0f;
                        playerRb.linearVelocity = vel;
                    }
                }
            }

            if (clamped)
            {
                playerMovement.transform.position = pos;
                if (playerRb != null)
                {
                    playerRb.position = new Vector2(pos.x, pos.y);
                }
            }
        }

        private void ClampSectorEnemiesToBounds()
        {
            if (isBossStage || stageAllCleared || sectors == null || sectors.Count == 0)
            {
                return;
            }

            float horizontalInset = Mathf.Max(0.85f, playerCameraEdgeMargin + 0.40f);
            int startIdx = Mathf.Clamp(activeSectorIndex, 0, sectors.Count - 1);

            for (int i = startIdx; i < sectors.Count; i++)
            {
                var s = sectors[i];
                if (s == null || s.isCleared || s.sectorEnemies == null || s.sectorEnemies.Count == 0) continue;

                Vector2 eMin = s.useCustomEnemyBounds ? s.enemyBoundsMin : s.boundsMin;
                Vector2 eMax = s.useCustomEnemyBounds ? s.enemyBoundsMax : s.boundsMax;

                float minX = Mathf.Max(stageCameraBoundsMin.x, eMin.x) + horizontalInset;
                float maxX = Mathf.Min(stageCameraBoundsMax.x, eMax.x) - horizontalInset;
                if (i == activeSectorIndex && lockCameraToActiveSector)
                {
                    minX = Mathf.Max(minX, activeCameraLockMinX + horizontalInset);
                    maxX = Mathf.Min(maxX, activeCameraLockMaxX - horizontalInset);
                }

                if (minX > maxX) continue;

                bool enforceVertical = lockCameraVerticallyToActiveSector || s.useCustomEnemyBounds;
                float minY = eMin.y - 0.45f;
                float maxY = eMax.y - 0.55f;

                for (int j = 0; j < s.sectorEnemies.Count; j++)
                {
                    EnemyBase e = s.sectorEnemies[j];
                    if (e == null || e.IsDead || !e.gameObject.activeInHierarchy || e.IsUsingStairDoor || e.IsFloorSleeping) continue;

                    Vector3 pos = e.transform.position;
                    Rigidbody2D erb = e.CachedRigidbody;
                    bool modified = false;

                    if (enforceVertical && pos.y < minY)
                    {
                        Vector3 safe = e.SpawnPosition;
                        if (safe == Vector3.zero && pos != Vector3.zero) safe = s.checkpointSpawnPosition;
                        float safeX = Mathf.Clamp(safe.x, minX, maxX);
                        float safeY = Mathf.Clamp(safe.y, eMin.y + 0.05f, maxY);
                        pos = new Vector3(safeX, safeY, pos.z);
                        modified = true;
                        var kb = e.CachedKnockbackReceiver;
                        if (kb != null) kb.ClearKnockback();
                        if (erb != null) erb.linearVelocity = Vector2.zero;
                    }
                    else
                    {
                        if (pos.x < minX || pos.x > maxX)
                        {
                            float cx = Mathf.Clamp(pos.x, minX, maxX);
                            if (erb != null)
                            {
                                Vector2 vel = erb.linearVelocity;
                                if ((pos.x < minX && vel.x < 0f) || (pos.x > maxX && vel.x > 0f))
                                {
                                    erb.linearVelocity = new Vector2(0f, vel.y);
                                }
                            }
                            pos.x = cx;
                            modified = true;
                        }

                        if (enforceVertical && minY <= maxY && pos.y > maxY)
                        {
                            if (erb != null && erb.linearVelocity.y > 0f)
                            {
                                erb.linearVelocity = new Vector2(erb.linearVelocity.x, 0f);
                            }
                            pos.y = maxY;
                            modified = true;
                        }
                    }

                    if (modified)
                    {
                        e.transform.position = pos;
                        if (erb != null) erb.position = new Vector2(pos.x, pos.y);
                    }
                }
            }
        }

        private void FixedUpdate()
        {
            UpdateSectorCameraLockAndClampPlayer(isFixedStep: true);
            ClampSectorEnemiesToBounds();
        }

        private void LateUpdate()
        {
            UpdateSectorCameraLockAndClampPlayer(isFixedStep: false);
            ClampSectorEnemiesToBounds();
        }

        private void CheckPlayerFallOutDeath()
        {
            if (!enableFallDeath || isTransitioningScene) return;

            if (playerMovement == null)
            {
                playerMovement = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
            }
            if (playerMovement == null) return;

            if (playerHealth == null)
            {
                playerHealth = playerMovement.GetComponent<PlayerHealth>();
            }
            if (playerHealth == null || playerHealth.IsDead) return;

            if (playerMovement.transform.position.y <= fallDeathY)
            {
                playerHealth.TriggerFallDeath();
            }
        }

        private void Update()
        {
            if (CROW.UI.KatanaGameLoopUI.IsBlockingGameplayInput)
            {
                return;
            }
            if (stageBannerTimer > 0f)
            {
                stageBannerTimer -= Time.unscaledDeltaTime;
            }
            if (sectorClearBannerTimer > 0f)
            {
                if (FactoryOwnerEndingController.Instance != null && FactoryOwnerEndingController.Instance.IsConsoleActivated)
                {
                    sectorClearBannerTimer = 0f;
                }
                else if (!bossDefeated || FactoryOwnerEndingController.Instance != null)
                {
                    sectorClearBannerTimer -= Time.unscaledDeltaTime;
                }
            }

            CheckAndTriggerActiveSectorAmbush();
            UpdateLastStandingAutoHunt(Time.deltaTime);
            CheckPlayerFallOutDeath();

#if UNITY_EDITOR
            bool uiBlocksHotkeys = CROW.UI.KatanaGameLoopUI.IsBlockingGameplayInput ||
                                 CROW.Environment.TutorialGateController.IsInCinematicCutscene ||
                                 CROW.Boss.BossRoomEncounterController.IsPreBossRadioCutscene ||
                                 (FactoryOwnerEndingController.Instance != null &&
                                  (FactoryOwnerEndingController.Instance.IsDialogueActive ||
                                   FactoryOwnerEndingController.Instance.IsOwnerExecuted));
            if (Keyboard.current != null && !isTransitioningScene && !uiBlocksHotkeys)
            {
                var kb = Keyboard.current;
                if (kb.f1Key.wasPressedThisFrame)
                {
                    LoadNextSceneByName("01_Slum_Early");
                    return;
                }
                if (kb.f2Key.wasPressedThisFrame)
                {
                    LoadNextSceneByName("02_Slum_Late");
                    return;
                }
                if (kb.f3Key.wasPressedThisFrame)
                {
                    LoadNextSceneByName("03_Factory_Lower");
                    return;
                }
                if (kb.f4Key.wasPressedThisFrame)
                {
                    LoadNextSceneByName("04_Factory_Upper");
                    return;
                }
                if (kb.f5Key.wasPressedThisFrame)
                {
                    LoadNextSceneByName("05_Boss_Prototype");
                    return;
                }
                if (kb.f6Key.wasPressedThisFrame)
                {
                    JumpToWallJumpTestZone();
                    return;
                }
            }
#endif

            if (isBossStage || !stageAllCleared || isTransitioningScene || string.IsNullOrEmpty(nextSceneName))
            {
                return;
            }

            if (SlumFactoryGateController.Instance != null && !SlumFactoryGateController.Instance.IsGateFullyOpen)
            {
                return;
            }

            if (playerMovement == null)
            {
                playerMovement = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
                if (playerMovement == null) return;
            }

            Vector2 pPos = playerMovement.transform.position;
            Vector2 half = exitZoneSize * 0.5f;
            if (Mathf.Abs(pPos.x - exitZoneCenter.x) <= half.x &&
                Mathf.Abs(pPos.y - exitZoneCenter.y) <= half.y)
            {
                LoadNextSceneByName(nextSceneName);
            }
        }

        public void JumpToWallJumpTestZone()
        {
            if (isTransitioningScene) return;

            if (!TryWarpToWallJumpSection())
            {
                LoadNextSceneByName("01_Slum_Early");
                pendingJumpToWallShaftOnLoad = true;
            }
        }

        private bool TryWarpToWallJumpSection()
        {
            var candidates = new (string leftName, string rightName, string label)[]
            {
                ("S8_Tutorial_ShaftWall_L", "S8_Tutorial_ShaftWall_R", "튜토리얼 연속 벽점프 구간"),
                ("S4_Lower11th_ShaftWall_L", "S4_Lower11th_ShaftWall_R", "하층 연속 벽점프 구간"),
                ("S7_CanyonRecovery_ShaftWall_L", "S7_CanyonRecovery_ShaftWall_R", "협곡 복귀 연속 벽점프 구간")
            };

            var found = new List<(Collider2D colL, Collider2D colR, string label)>();
            for (int i = 0; i < candidates.Length; i++)
            {
                GameObject goL = GameObject.Find(candidates[i].leftName);
                GameObject goR = GameObject.Find(candidates[i].rightName);
                if (goL == null || goR == null) continue;
                Collider2D cL = goL.GetComponent<Collider2D>();
                Collider2D cR = goR.GetComponent<Collider2D>();
                if (cL != null && cR != null)
                {
                    found.Add((cL, cR, candidates[i].label));
                }
            }

            if (found.Count == 0) return false;

            lastWallShaftPairIndex = (lastWallShaftPairIndex + 1) % found.Count;
            var picked = found[lastWallShaftPairIndex];

            float centerX = (picked.colL.bounds.max.x + picked.colR.bounds.min.x) * 0.5f;
            float scanTopY = Mathf.Max(picked.colL.bounds.min.y, picked.colR.bounds.min.y) + 0.5f;
            float groundY = Mathf.Min(picked.colL.bounds.min.y, picked.colR.bounds.min.y);

            RaycastHit2D[] hits = Physics2D.RaycastAll(new Vector2(centerX, scanTopY), Vector2.down, 25f);
            float bestY = float.MinValue;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D c = hits[i].collider;
                if (c == null || c.isTrigger || c.usedByEffector || c == picked.colL || c == picked.colR) continue;
                if (hits[i].normal.y > 0.5f && hits[i].point.y > bestY)
                {
                    bestY = hits[i].point.y;
                }
            }
            if (bestY > float.MinValue)
            {
                groundY = bestY;
            }

            Vector3 spawnPos = new Vector3(centerX, groundY + 0.05f, 0f);

            if (playerMovement == null)
            {
                playerMovement = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
            }

            if (sectors != null && sectors.Count > 0)
            {
                int targetIdx = FindSectorIndexForPosition(spawnPos);
                if (targetIdx >= 0 && targetIdx < sectors.Count)
                {
                    stageAllCleared = false;
                    activeSectorIndex = targetIdx;
                    for (int i = 0; i < sectors.Count; i++)
                    {
                        var sec = sectors[i];
                        if (i < targetIdx)
                        {
                            sec.isCleared = true;
                            SetSectorBarrierLocked(sec, false);
                        }
                        else
                        {
                            sec.isCleared = false;
                            SetSectorBarrierLocked(sec, true);
                        }
                    }

                    RecalculateSectorCameraLockBounds(resetMinToActiveSector: true);
                    LockdownDoor.BumpUnlockVersion();
                }
            }

            if (playerMovement != null)
            {
                playerMovement.SetSpawnPosition(spawnPos);
                playerMovement.ResetToSpawn();
                Physics2D.SyncTransforms();
            }

            if (CameraFollow.Instance != null)
            {
                CameraFollow.Instance.ResetZoomImmediate();
                CameraFollow.Instance.SnapToTarget();
            }

            activeBannerText = $"★ {picked.label} 워프 [J] ★";
            sectorClearBannerTimer = 2.0f;
            Debug.Log($"[StageSectorManager] 벽점프 테스트 구간으로 이동: {picked.label} @ {spawnPos} (Sector {activeSectorIndex + 1})");
            return true;
        }

        public void LoadNextSceneByName(string targetScene)
        {
            if (isTransitioningScene || string.IsNullOrEmpty(targetScene)) return;
            isTransitioningScene = true;
            Time.timeScale = 1.0f;
            Projectile.DespawnAll();
            BossShockwave.DespawnAll();
            CombatBloodVfx.DespawnAll();
            EnemyBase.InvalidateSceneNavCaches();
            Debug.Log($"[StageSectorManager] 다음 스테이지 씬으로 이동: {targetScene}");
            if (CROW.UI.KatanaGameLoopUI.Instance != null)
            {
                CROW.UI.KatanaGameLoopUI.Instance.TransitionToScene(targetScene);
            }
            else
            {
                if (CROW.UI.GameProgressManager.IsCampaignAdvanceTransition(SceneManager.GetActiveScene().name, targetScene))
                {
                    PlayerSkill_Overload.PrepareSceneCarryOverForNextStage();
                }
                else
                {
                    PlayerSkill_Overload.ClearSceneCarryOver();
                }
                SceneManager.LoadScene(targetScene);
            }
        }
    }
}
