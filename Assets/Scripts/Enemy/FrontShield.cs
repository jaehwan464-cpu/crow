using UnityEngine;

namespace CROW.Enemy
{
    [RequireComponent(typeof(Collider2D))]
    public class FrontShield : MonoBehaviour
    {
        [SerializeField] private EnemyShield ownerShield;

        private Collider2D shieldCollider;

        public EnemyShield OwnerShield => ownerShield;
        public Collider2D ShieldCollider => shieldCollider;
        public bool IsGuardActive => ownerShield != null && ownerShield.IsGuardActive;

        private void Awake()
        {
            BindReferences();
        }

        private void OnValidate()
        {
            BindReferences();
        }

        private void BindReferences()
        {
            if (shieldCollider == null)
            {
                shieldCollider = GetComponent<Collider2D>();
                if (shieldCollider != null)
                {
                    shieldCollider.isTrigger = true;
                }
            }

            if (ownerShield == null)
            {
                ownerShield = GetComponentInParent<EnemyShield>();
            }
        }

        /// <summary>
        /// 플레이어의 돌진 베기(DashSlash)가 정면 방패(전방 90도 아크)로 진입하는지 판정합니다.
        /// </summary>
        public bool BlocksDashSlash(Vector2 attackerOrigin, Vector2 dashDir)
        {
            if (!IsGuardActive) return false;

            Vector2 forward = new Vector2(ownerShield.FacingDirection, 0f);
            if (dashDir.sqrMagnitude > 0.0001f)
            {
                // 방패 정면을 마주보고 파고드는 방향인지 확인
                float headOnDot = Vector2.Dot(forward, -dashDir.normalized);
                if (headOnDot < 0.25f)
                {
                    return false;
                }
            }

            return ownerShield.IsAttackInFrontShieldArc(attackerOrigin, dashDir);
        }

        public void NotifyDashSlashBlocked(Vector2 impactPoint)
        {
            if (ownerShield != null)
            {
                ownerShield.NotifyDashSlashBlocked(impactPoint);
            }
        }
    }
}
