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

            if (solidFloorCollider != null) solidFloorCollider.enabled = false;
            if (spriteRenderer != null && brokenSprite != null) spriteRenderer.sprite = brokenSprite;

            if (Application.isPlaying)
            {
                if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.15f, 0.12f);
                Hitbox.SpawnSparkEffect(transform.position, new Color(0.88f, 0.72f, 0.45f, 1f), 0.65f, 0.18f);
                EnemyBase.InvalidateSceneNavCaches();
            }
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
