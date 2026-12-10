using System.Collections.Generic;
using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;
using CROW.Enemy;

namespace CROW.Environment
{
    public class SlumBreakableFloor : MonoBehaviour, IDamageable, ISlumSectorResettable
    {
        [SerializeField] private int ownerSectorIndex = 0;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Sprite intactSprite;
        [SerializeField] private Sprite brokenSprite;
        [SerializeField] private BoxCollider2D solidFloorCollider;

        private static readonly List<Collider2D> s_OverlapBuffer = new List<Collider2D>(16);
        private static readonly HashSet<EnemyBase> s_ImpactedScratch = new HashSet<EnemyBase>();

        private bool isBroken;

        public int OwnerSectorIndex => ownerSectorIndex;
        public OwnerType Owner => OwnerType.Enemy;
        public bool IsDead => isBroken;

        public void Configure(int sectorIdx, SpriteRenderer sr, Sprite intact, Sprite broken, BoxCollider2D floorCol)
        {
            ownerSectorIndex = sectorIdx;
            spriteRenderer = sr;
            intactSprite = intact;
            brokenSprite = broken;
            solidFloorCollider = floorCol;
        }

        private void Awake()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            if (solidFloorCollider == null) solidFloorCollider = GetComponent<BoxCollider2D>();
        }

        public void TakeDamage(HitInfo hitInfo)
        {
            if (isBroken) return;
            if (hitInfo.Attacker == OwnerType.Enemy)
            {
                return;
            }
            BreakFloor();
        }

        public void BreakFloor()
        {
            if (isBroken) return;
            isBroken = true;

            Bounds floorBounds = solidFloorCollider != null
                ? solidFloorCollider.bounds
                : new Bounds(transform.position, new Vector3(3.8f, 0.35f, 0f));

            if (solidFloorCollider != null) solidFloorCollider.enabled = false;
            if (spriteRenderer != null && brokenSprite != null) spriteRenderer.sprite = brokenSprite;

            if (Application.isPlaying)
            {
                CROW.Audio.SfxManager.PlayAtWorldPos(CROW.Audio.SfxId.WoodMetalBreak, transform.position, 24f, 0.95f, 0.94f, 1.05f, 0.05f, respectSlowMoPitch: true);
                if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.15f, 0.12f);
                Hitbox.SpawnSparkEffect(transform.position, new Color(0.88f, 0.72f, 0.45f, 1f), 0.65f, 0.18f);
                ApplyCollapseCombatImpact(floorBounds);
                EnemyBase.InvalidateSceneNavCaches();
            }
        }

        private void ApplyCollapseCombatImpact(Bounds floorBounds)
        {
            s_ImpactedScratch.Clear();

            void DamageInBox(Vector2 center, Vector2 size, Vector2 hitDir, float knockback)
            {
                s_OverlapBuffer.Clear();
                Physics2D.OverlapBox(center, size, 0f, ContactFilter2D.noFilter, s_OverlapBuffer);
                for (int i = 0; i < s_OverlapBuffer.Count; i++)
                {
                    Collider2D hitCol = s_OverlapBuffer[i];
                    if (hitCol == null) continue;
                    EnemyBase enemy = hitCol.GetComponentInParent<EnemyBase>();
                    if (enemy == null || enemy.IsDead || !enemy.gameObject.activeInHierarchy) continue;
                    if (!s_ImpactedScratch.Add(enemy)) continue;

                    enemy.TakeDamage(new HitInfo
                    {
                        Attacker = OwnerType.Player,
                        AttackType = AttackType.Melee,
                        HitDirection = hitDir,
                        KnockbackForce = knockback,
                        HitPoint = enemy.transform.position,
                        IgnoresGuard = true
                    });
                    var erb = enemy.CachedRigidbody != null ? enemy.CachedRigidbody : enemy.GetComponent<Rigidbody2D>();
                    if (erb != null && erb.simulated)
                    {
                        erb.linearVelocity = new Vector2(erb.linearVelocity.x * 0.5f, Mathf.Min(erb.linearVelocity.y, -4.5f));
                    }
                    Hitbox.SpawnSparkEffect(enemy.transform.position + Vector3.up * 0.55f, new Color(0.95f, 0.78f, 0.45f, 1f), 0.55f, 0.16f);
                }
            }

            // 바닥 위에서 서 있던 적: 낙하 타격
            DamageInBox(
                new Vector2(floorBounds.center.x, floorBounds.max.y + 0.65f),
                new Vector2(floorBounds.size.x + 0.35f, 1.40f),
                Vector2.down,
                4.5f);

            // 바닥 바로 아래 대기 중이던 적: 붕괴 파편 타격
            DamageInBox(
                new Vector2(floorBounds.center.x, floorBounds.min.y - 1.35f),
                new Vector2(floorBounds.size.x + 0.50f, 2.70f),
                Vector2.down,
                6.0f);
        }

        public void ResetForSectorRetry(bool hasEnteredLowerZone)
        {
            if (hasEnteredLowerZone) return;

            isBroken = false;
            if (solidFloorCollider != null) solidFloorCollider.enabled = true;
            if (spriteRenderer != null && intactSprite != null) spriteRenderer.sprite = intactSprite;
            EnemyBase.InvalidateSceneNavCaches();
        }
    }
}
