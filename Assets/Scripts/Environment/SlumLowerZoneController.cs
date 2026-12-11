using System.Collections.Generic;
using UnityEngine;
using CROW.Enemy;

namespace CROW.Environment
{
    public class SlumLowerZoneController : MonoBehaviour
    {
        [SerializeField] private int parentSectorIndex = 1;
        [SerializeField] private bool hasEnemies = true;
        [SerializeField] private Vector2 entryZoneMin;
        [SerializeField] private Vector2 entryZoneMax;
        [SerializeField] private Vector3 lowerCheckpointPosition;
        [SerializeField] private BoxCollider2D topExitBlockerCollider;
        [SerializeField] private float lockedCameraMaxY = 1.5f;
        [SerializeField] private bool lockCameraCeiling = false;

        private bool hasEnteredLowerZone;
        private bool isLowerCleared;
        private bool isCameraCeilingLocked;
        private Transform playerTransform;
        private readonly List<EnemyBase> lowerEnemies = new List<EnemyBase>();

        public int ParentSectorIndex => parentSectorIndex;
        public bool HasEnemies => hasEnemies;
        public bool HasEnteredLowerZone => hasEnteredLowerZone;
        public bool IsLowerCleared => isLowerCleared;
        public bool IsCameraCeilingLocked => lockCameraCeiling && isCameraCeilingLocked && hasEnemies && hasEnteredLowerZone && !isLowerCleared;
        public float LockedCameraMaxY => lockedCameraMaxY;
        public Vector3 LowerCheckpointPosition => lowerCheckpointPosition;
        public Vector2 EntryZoneMin => entryZoneMin;
        public Vector2 EntryZoneMax => entryZoneMax;

        public void Configure(
            int sectorIdx,
            bool withEnemies,
            Vector2 min,
            Vector2 max,
            Vector3 lowerCheckpoint,
            BoxCollider2D blockerCol,
            float camMaxY)
        {
            parentSectorIndex = sectorIdx;
            hasEnemies = withEnemies;
            entryZoneMin = min;
            entryZoneMax = max;
            lowerCheckpointPosition = lowerCheckpoint;
            topExitBlockerCollider = blockerCol;
            lockedCameraMaxY = camMaxY;
        }

        private void Start()
        {
            CacheLowerEnemies();
            if (topExitBlockerCollider != null)
            {
                topExitBlockerCollider.enabled = false;
            }
        }

        public void CacheLowerEnemies()
        {
            lowerEnemies.Clear();
            var markers = Object.FindObjectsByType<SlumOptionalEnemyMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < markers.Length; i++)
            {
                var m = markers[i];
                if (m != null && m.isLowerPitEnemy && m.parentSectorIndex == parentSectorIndex)
                {
                    var eb = m.GetComponent<EnemyBase>();
                    if (eb != null) lowerEnemies.Add(eb);
                }
            }
        }

        private void Update()
        {
            if (playerTransform == null)
            {
                GameObject pl = GameObject.Find("Player_CROW");
                if (pl != null) playerTransform = pl.transform;
                if (playerTransform == null) return;
            }

            Vector3 p = playerTransform.position;
            bool insideLower = p.x >= entryZoneMin.x && p.x <= entryZoneMax.x && p.y >= entryZoneMin.y && p.y <= entryZoneMax.y;

            if (insideLower && hasEnemies && !hasEnteredLowerZone)
            {
                ActivateLowerZoneFirstTime();
            }
            else if (insideLower && hasEnemies && hasEnteredLowerZone && !isLowerCleared && !isCameraCeilingLocked)
            {
                isCameraCeilingLocked = true;
                if (topExitBlockerCollider != null) topExitBlockerCollider.enabled = true;
                AlertAllLowerEnemies();
            }

            if (hasEnemies && hasEnteredLowerZone && !isLowerCleared)
            {
                bool allDead = true;
                float fallKillY = entryZoneMin.y - 3.5f;
                for (int i = 0; i < lowerEnemies.Count; i++)
                {
                    var e = lowerEnemies[i];
                    if (e != null && e.gameObject.activeInHierarchy && !e.IsDead)
                    {
                        if (e.transform.position.y <= fallKillY)
                        {
                            e.TakeDamage(new CROW.Combat.HitInfo
                            {
                                Attacker = CROW.Combat.OwnerType.Player,
                                AttackType = CROW.Combat.AttackType.Melee,
                                HitDirection = Vector2.down,
                                KnockbackForce = 0f,
                                HitPoint = e.transform.position,
                                IgnoresGuard = true
                            });
                            continue;
                        }
                        allDead = false;
                        break;
                    }
                }

                if (allDead)
                {
                    isLowerCleared = true;
                    isCameraCeilingLocked = false;
                    if (topExitBlockerCollider != null) topExitBlockerCollider.enabled = false;
                    if (StageSectorManager.Instance != null)
                    {
                        StageSectorManager.Instance.NotifyLowerZoneCleared(this);
                    }
                }
            }
        }

        private void ActivateLowerZoneFirstTime()
        {
            hasEnteredLowerZone = true;
            isLowerCleared = false;
            isCameraCeilingLocked = true;

            if (lowerEnemies.Count == 0) CacheLowerEnemies();
            for (int i = 0; i < lowerEnemies.Count; i++)
            {
                var e = lowerEnemies[i];
                if (e == null) continue;
                var marker = e.GetComponent<SlumOptionalEnemyMarker>();
                if (marker != null) marker.hasBecomeRequired = true;
                if (!e.gameObject.activeSelf) e.gameObject.SetActive(true);
            }

            AlertAllLowerEnemies();

            if (topExitBlockerCollider != null)
            {
                topExitBlockerCollider.enabled = true;
            }

            if (StageSectorManager.Instance != null)
            {
                StageSectorManager.Instance.NotifyLowerZoneActivated(this);
            }
        }

        private void AlertAllLowerEnemies()
        {
            for (int i = 0; i < lowerEnemies.Count; i++)
            {
                var e = lowerEnemies[i];
                if (e != null && e.gameObject.activeInHierarchy && !e.IsDead)
                {
                    e.ForceAlertPlayer(25f, persistent: true);
                }
            }
        }

        public bool HandleSectorRetryAndChooseLowerSpawn(out Vector3 overrideSpawnPos)
        {
            overrideSpawnPos = lowerCheckpointPosition;

            if (!hasEnemies || !hasEnteredLowerZone)
            {
                isLowerCleared = false;
                isCameraCeilingLocked = false;
                if (topExitBlockerCollider != null) topExitBlockerCollider.enabled = false;
                return false;
            }

            if (lowerEnemies.Count == 0) CacheLowerEnemies();
            for (int i = 0; i < lowerEnemies.Count; i++)
            {
                var e = lowerEnemies[i];
                if (e == null) continue;
                if (!e.gameObject.activeSelf) e.gameObject.SetActive(true);
                e.ResetEnemy();
                var marker = e.GetComponent<SlumOptionalEnemyMarker>();
                if (marker != null) marker.hasBecomeRequired = true;
            }

            if (!isLowerCleared)
            {
                isCameraCeilingLocked = true;
                if (topExitBlockerCollider != null) topExitBlockerCollider.enabled = true;
                AlertAllLowerEnemies();
                return true;
            }
            else
            {
                isLowerCleared = false;
                isCameraCeilingLocked = false;
                if (topExitBlockerCollider != null) topExitBlockerCollider.enabled = true;
                return false;
            }
        }
    }
}
