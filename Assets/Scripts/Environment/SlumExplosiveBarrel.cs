using System.Collections.Generic;
using UnityEngine;
using CROW.CameraSystem;
using CROW.Combat;
using CROW.Enemy;

namespace CROW.Environment
{
    /// <summary>
    /// 폭발 연료 드럼통:
    /// 플레이어의 근접 베기, 일섬(DashSlash), 반사 탄환, 또는 적 탄환 피격 시 폭발해
    /// 반경 내 적에게 강한 피해·넉백을 주고 인접 바리케이드·파괴 바닥·다른 드럼통을 연쇄 폭발시킵니다.
    /// </summary>
    public class SlumExplosiveBarrel : MonoBehaviour, IDamageable, ISlumSectorResettable
    {
        [SerializeField] private int ownerSectorIndex = 0;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Collider2D hurtTrigger;
        [SerializeField] private Color intactTint = new Color(1.0f, 0.58f, 0.42f, 1.0f);
        [SerializeField] private float blastRadius = 3.6f;
        [SerializeField] private int enemyDamageHits = 2;
        [SerializeField] private int enemyBulletHitsToDetonate = 2;

        private readonly List<Collider2D> overlapBuffer = new List<Collider2D>(16);
        private readonly HashSet<EnemyBase> hitEnemiesBuffer = new HashSet<EnemyBase>();

        private bool isExploded;
        private int enemyBulletsTaken;
        private float warningFlashTimer;

        public int OwnerSectorIndex => ownerSectorIndex;
        public OwnerType Owner => OwnerType.Enemy;
        public bool IsDead => isExploded;

        public void Configure(int sectorIdx, SpriteRenderer sr, Collider2D col)
        {
            ownerSectorIndex = sectorIdx;
            spriteRenderer = sr;
            hurtTrigger = col;
            if (spriteRenderer != null) spriteRenderer.color = intactTint;
        }

        private void Awake()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            if (hurtTrigger == null) hurtTrigger = GetComponent<Collider2D>();
            if (spriteRenderer != null && !isExploded) spriteRenderer.color = intactTint;
        }

        private void Update()
        {
            if (isExploded || warningFlashTimer <= 0f) return;
            warningFlashTimer -= Time.deltaTime;
            if (spriteRenderer != null)
            {
                bool bright = Mathf.FloorToInt(warningFlashTimer * 18f) % 2 == 0;
                spriteRenderer.color = bright ? Color.white : new Color(1f, 0.25f, 0.15f, 1f);
                if (warningFlashTimer <= 0f) spriteRenderer.color = intactTint;
            }
        }

        public void TakeDamage(HitInfo hitInfo)
        {
            if (isExploded) return;
            if (hitInfo.Attacker == OwnerType.Player)
            {
                Detonate();
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (isExploded || other == null) return;
            Projectile proj = other.GetComponent<Projectile>();
            if (proj == null) proj = other.GetComponentInParent<Projectile>();
            if (proj == null || !proj.gameObject.activeInHierarchy) return;

            proj.gameObject.SetActive(false);

            if (proj.Owner == OwnerType.Player)
            {
                Detonate();
                return;
            }

            enemyBulletsTaken++;
            warningFlashTimer = 0.25f;
            if (Application.isPlaying)
            {
                Hitbox.SpawnSparkEffect(transform.position + Vector3.up * 0.6f, new Color(1f, 0.62f, 0.22f, 1f), 0.55f, 0.15f);
            }
            if (enemyBulletsTaken >= Mathf.Max(1, enemyBulletHitsToDetonate))
            {
                Detonate();
            }
        }

        public void Detonate()
        {
            if (isExploded) return;
            isExploded = true;
            warningFlashTimer = 0f;

            if (hurtTrigger != null) hurtTrigger.enabled = false;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = new Color(0.22f, 0.20f, 0.20f, 0.35f);
            }

            Vector2 center = (Vector2)transform.position + Vector2.up * 0.55f;
            if (Application.isPlaying)
            {
                CROW.Audio.SfxManager.PlayAtWorldPos(CROW.Audio.SfxId.BarrelExplode, center, 30f, 1.0f, 0.94f, 1.04f, 0.04f, respectSlowMoPitch: true);
                if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.22f, 0.18f);
                Hitbox.SpawnSparkEffect(center, new Color(1.0f, 0.45f, 0.12f, 1f), 1.35f, 0.24f);
                Hitbox.SpawnSparkEffect(center + new Vector2(-0.45f, 0.35f), new Color(1.0f, 0.85f, 0.30f, 1f), 0.95f, 0.20f);
                Hitbox.SpawnSparkEffect(center + new Vector2(0.45f, 0.35f), new Color(1.0f, 0.85f, 0.30f, 1f), 0.95f, 0.20f);
            }

            overlapBuffer.Clear();
            hitEnemiesBuffer.Clear();
            Physics2D.OverlapCircle(center, blastRadius, ContactFilter2D.noFilter, overlapBuffer);

            for (int i = 0; i < overlapBuffer.Count; i++)
            {
                Collider2D col = overlapBuffer[i];
                if (col == null) continue;

                EnemyBase enemy = col.GetComponentInParent<EnemyBase>();
                if (enemy != null && !enemy.IsDead && enemy.gameObject.activeInHierarchy && hitEnemiesBuffer.Add(enemy))
                {
                    Vector2 dir = ((Vector2)enemy.transform.position - center + new Vector2(0f, 0.45f)).normalized;
                    if (dir.sqrMagnitude < 0.01f) dir = new Vector2(1f, 0.5f).normalized;
                    HitInfo blastHit = new HitInfo
                    {
                        Attacker = OwnerType.Player,
                        AttackType = AttackType.Melee,
                        HitDirection = dir,
                        KnockbackForce = 12.0f,
                        HitPoint = enemy.transform.position,
                        IgnoresGuard = true
                    };
                    for (int h = 0; h < Mathf.Max(1, enemyDamageHits) && !enemy.IsDead; h++)
                    {
                        enemy.TakeDamage(blastHit);
                    }
                    continue;
                }

                var barricade = col.GetComponentInParent<SlumBreakableBarricade>();
                if (barricade != null && !barricade.IsDead)
                {
                    barricade.BreakBarricade(((Vector2)barricade.transform.position - center).normalized);
                    continue;
                }

                var brkFloor = col.GetComponentInParent<SlumBreakableFloor>();
                if (brkFloor != null && !brkFloor.IsDead)
                {
                    brkFloor.BreakFloor();
                    continue;
                }

                var crumble = col.GetComponentInParent<SlumCrumblingBridge>();
                if (crumble != null && !crumble.IsCollapsed)
                {
                    crumble.TakeDamage(new HitInfo { Attacker = OwnerType.Player, AttackType = AttackType.Melee, HitPoint = center });
                    continue;
                }

                var otherBarrel = col.GetComponentInParent<SlumExplosiveBarrel>();
                if (otherBarrel != null && otherBarrel != this && !otherBarrel.IsDead)
                {
                    otherBarrel.Detonate();
                }
            }
        }

        public void ResetForSectorRetry(bool hasEnteredLowerZone)
        {
            isExploded = false;
            enemyBulletsTaken = 0;
            warningFlashTimer = 0f;
            if (hurtTrigger != null) hurtTrigger.enabled = true;
            if (spriteRenderer != null)
            {
                spriteRenderer.enabled = true;
                spriteRenderer.color = intactTint;
            }
        }
    }
}
