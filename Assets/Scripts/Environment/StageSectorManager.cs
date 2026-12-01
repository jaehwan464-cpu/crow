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

        private int activeSectorIndex = 0;
        private bool stageAllCleared = false;
        private bool bossDefeated = false;
        private bool isTransitioningScene = false;
        private static bool pendingJumpToWallShaftOnLoad = false;
        private int lastWallShaftPairIndex = -1;
        private float stageBannerTimer = 3.2f;
        private float sectorClearBannerTimer = 0f;
        private string activeBannerText = "";

        private PlayerMovement playerMovement;
        private Rigidbody2D playerRb;
        private float activeCameraLockMinX;
        private float activeCameraLockMaxX;
        private float activeCameraLockMinY;
        private float activeCameraLockMaxY;
        private readonly Dictionary<EnemyBase, int> enemySectorIndexMap = new Dictionary<EnemyBase, int>(96);
        private static readonly Color LockedColor = new Color(1.0f, 0.22f, 0.20f, 0.95f);
        private static readonly Color UnlockedColor = new Color(0.20f, 1.0f, 0.48f, 0.95f);

        public int ActiveSectorIndex => activeSectorIndex;
        public bool IsStageAllCleared => stageAllCleared;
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
                e.ForceAlertPlayer(30f, persistent: true);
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

        private void SetSectorBarrierLocked(StageSectorDefinition s, bool locked)
        {
            if (s.barrierCollider != null)
            {
                s.barrierCollider.enabled = locked;
            }

            if (s.barrierVisualTransform != null && s.initialPosCached)
            {
                Vector3 offset = s.slideVertical
                    ? new Vector3(0f, locked ? 0f : s.openSlideOffset, 0f)
                    : new Vector3(locked ? 0f : s.openSlideOffset, 0f, 0f);
                s.barrierVisualTransform.localPosition = s.initialBarrierLocalPos + offset;
            }

            if (s.barrierStatusRenderers != null)
            {
                Color c = locked ? LockedColor : UnlockedColor;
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
                        // Keep cleared sector enemies dead/inactive and barrier open
                        SetSectorBarrierLocked(s, false);
                        continue;
                    }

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
        }

        public void NotifyLowerZoneActivated(SlumLowerZoneController ctrl)
        {
            if (ctrl == null) return;
            if (playerMovement != null)
            {
                playerMovement.SetSpawnPosition(ctrl.LowerCheckpointPosition);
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

            if (!stageAllCleared && activeSectorIndex >= 0 && activeSectorIndex < sectors.Count)
            {
                var cur = sectors[activeSectorIndex];
                bool boundsDirty = false;

                if (lockCameraToActiveSector)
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
                    if (activeCameraLockMinY < targetMinY && playerMovement.transform.position.y >= targetMinY + 1.0f)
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
                    if (e == null || e.IsDead || !e.gameObject.activeInHierarchy || e.IsUsingStairDoor) continue;

                    Vector3 pos = e.transform.position;
                    Rigidbody2D erb = e.GetComponent<Rigidbody2D>();
                    bool modified = false;

                    if (enforceVertical && pos.y < minY)
                    {
                        Vector3 safe = e.SpawnPosition;
                        if (safe == Vector3.zero && pos != Vector3.zero) safe = s.checkpointSpawnPosition;
                        float safeX = Mathf.Clamp(safe.x, minX, maxX);
                        float safeY = Mathf.Clamp(safe.y, eMin.y + 0.05f, maxY);
                        pos = new Vector3(safeX, safeY, pos.z);
                        modified = true;
                        var kb = e.GetComponent<KnockbackReceiver>();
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

        private void Update()
        {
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

            bool dialogueBlocksDigits = FactoryOwnerEndingController.Instance != null &&
                                        FactoryOwnerEndingController.Instance.IsDialogueActive;
            if (Keyboard.current != null && !isTransitioningScene && !dialogueBlocksDigits)
            {
                var kb = Keyboard.current;
                if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame || kb.f1Key.wasPressedThisFrame)
                {
                    LoadNextSceneByName("01_Slum_Early");
                    return;
                }
                if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame || kb.f2Key.wasPressedThisFrame)
                {
                    LoadNextSceneByName("02_Slum_Late");
                    return;
                }
                if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame || kb.f3Key.wasPressedThisFrame)
                {
                    LoadNextSceneByName("03_Factory_Lower");
                    return;
                }
                if (kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame || kb.f4Key.wasPressedThisFrame)
                {
                    LoadNextSceneByName("04_Factory_Upper");
                    return;
                }
                if (kb.digit5Key.wasPressedThisFrame || kb.numpad5Key.wasPressedThisFrame || kb.f5Key.wasPressedThisFrame)
                {
                    LoadNextSceneByName("05_Boss_Prototype");
                    return;
                }
                if (kb.jKey.wasPressedThisFrame)
                {
                    JumpToWallJumpTestZone();
                    return;
                }
            }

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
            SceneManager.LoadScene(targetScene);
        }

        private void OnGUI()
        {
            GUIStyle boxStyle = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 16,
                fontStyle = FontStyle.Bold
            };
            boxStyle.normal.textColor = new Color(0.95f, 0.96f, 0.98f, 1f);

            // Top-left minimal HUD: Current Stage & Sector / Remaining Enemies
            int aliveInSector = 0;
            string currentSectorLabel = isBossStage ? "BOSS HANGAR" : "";
            if (!isBossStage && sectors != null && activeSectorIndex >= 0 && activeSectorIndex < sectors.Count)
            {
                var s = sectors[activeSectorIndex];
                currentSectorLabel = s.sectorName;
                for (int i = 0; i < s.sectorEnemies.Count; i++)
                {
                    EnemyBase e = s.sectorEnemies[i];
                    if (e == null) continue;
                    var opt = e.GetComponent<SlumOptionalEnemyMarker>();
                    if (opt != null && !opt.IsCurrentlyRequired) continue;
                    bool isWaitingInAmbush = !s.ambushTriggered && s.ambushEnemies != null && s.ambushEnemies.Contains(e);
                    if (isWaitingInAmbush || (e.gameObject.activeInHierarchy && !e.IsDead))
                    {
                        aliveInSector++;
                    }
                }
            }

            bool ownerExecuted = FactoryOwnerEndingController.Instance != null && FactoryOwnerEndingController.Instance.IsOwnerExecuted;
            string hudText = isBossStage
                ? $"{stageDisplayTitle}  |  {(ownerExecuted ? "MISSION COMPLETE" : (bossDefeated ? "BLACKOUT — TARGET OFFICE" : "PROTOTYPE ACTIVE"))}  |  [1~5] 이동  [J] 벽점프"
                : $"{stageDisplayTitle}  |  {currentSectorLabel}  |  {(stageAllCleared ? "출구 개방됨 (EXIT OPEN)" : $"남은 적: {aliveInSector}")}  |  [1~5] 씬 이동  [J] 벽점프";

            GUI.color = new Color(0.06f, 0.08f, 0.12f, 0.78f);
            GUI.Box(new Rect(16f, 14f, 675f, 32f), "");
            GUI.color = stageAllCleared ? new Color(0.35f, 1f, 0.58f, 1f) : new Color(0.92f, 0.95f, 1f, 1f);
            GUIStyle hudStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 14,
                fontStyle = FontStyle.Bold
            };
            hudStyle.normal.textColor = GUI.color;
            GUI.Label(new Rect(28f, 14f, 655f, 32f), hudText, hudStyle);
            GUI.color = Color.white;

            if (sectorClearBannerTimer > 0f && !string.IsNullOrEmpty(activeBannerText))
            {
                float w = 640f;
                float h = bossDefeated ? 64f : 42f;
                Rect r = new Rect((Screen.width - w) * 0.5f, 64f, w, h);
                GUI.color = new Color(0.05f, 0.08f, 0.12f, 0.86f);
                GUI.Box(r, "");
                GUI.color = new Color(0.35f, 1f, 0.62f, 1f);
                boxStyle.normal.textColor = GUI.color;
                GUI.Label(r, activeBannerText, boxStyle);
                GUI.color = Color.white;
            }
            else if (stageBannerTimer > 0f)
            {
                float alpha = Mathf.Clamp01(stageBannerTimer);
                float w = 480f;
                float h = 40f;
                Rect r = new Rect((Screen.width - w) * 0.5f, 64f, w, h);
                GUI.color = new Color(0.06f, 0.08f, 0.12f, 0.80f * alpha);
                GUI.Box(r, "");
                GUI.color = new Color(0.95f, 0.92f, 0.78f, alpha);
                boxStyle.normal.textColor = GUI.color;
                GUI.Label(r, stageDisplayTitle, boxStyle);
                GUI.color = Color.white;
            }
        }
    }
}
