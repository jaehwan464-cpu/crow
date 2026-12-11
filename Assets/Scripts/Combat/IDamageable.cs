using UnityEngine;

namespace CROW.Combat
{
    public enum OwnerType
    {
        Player,
        Enemy
    }

    public enum AttackType
    {
        Melee,
        Projectile
    }

    public struct HitInfo
    {
        public OwnerType Attacker;
        public AttackType AttackType;
        public Vector2 HitDirection;
        public float KnockbackForce;
        public Vector2 HitPoint;
        public bool IgnoresGuard;
        public bool IsOverload;
    }

    public interface IDamageable
    {
        OwnerType Owner { get; }
        bool IsDead { get; }
        void TakeDamage(HitInfo hitInfo);
    }
}
