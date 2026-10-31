using UnityEngine;

namespace CROW.Combat
{
    [RequireComponent(typeof(Collider2D))]
    public class Hurtbox : MonoBehaviour
    {
        [SerializeField] private OwnerType fallbackOwner = OwnerType.Enemy;

        private IDamageable damageable;
        private Collider2D hurtCollider;

        public IDamageable Damageable => damageable;
        public OwnerType Owner => damageable != null ? damageable.Owner : fallbackOwner;
        public bool IsDead => damageable != null && damageable.IsDead;

        private void Awake()
        {
            hurtCollider = GetComponent<Collider2D>();
            hurtCollider.isTrigger = true;
            damageable = GetComponentInParent<IDamageable>();
        }

        public bool TakeHit(HitInfo hitInfo)
        {
            if (damageable == null)
            {
                damageable = GetComponentInParent<IDamageable>();
            }

            if (damageable == null || damageable.IsDead)
            {
                return false;
            }

            damageable.TakeDamage(hitInfo);
            return true;
        }
    }
}
