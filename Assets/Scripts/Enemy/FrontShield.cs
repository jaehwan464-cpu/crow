using UnityEngine;
using CROW.Boss;
using CROW.Player;

namespace CROW.Enemy
{
    [RequireComponent(typeof(Collider2D))]
    public class FrontShield : MonoBehaviour
    {
        [SerializeField] private EnemyShield ownerShield;
        [SerializeField] private BossSecurityRobot ownerBoss;

        private Collider2D shieldCollider;

        public EnemyShield OwnerShield => ownerShield;
        public BossSecurityRobot OwnerBoss => ownerBoss;
        public Collider2D ShieldCollider => shieldCollider;
        public bool IsBossShield => ownerBoss != null;
        public bool IsGuardActive => (ownerShield != null && ownerShield.IsGuardActive) || (ownerBoss != null && ownerBoss.IsFrontShieldActive);

        private void Awake()
        {
            BindReferences();
            if (shieldCollider != null)
            {
                shieldCollider.enabled = true;
            }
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

            if (ownerBoss == null)
            {
                ownerBoss = GetComponentInParent<BossSecurityRobot>();
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            TryCatchDodgingPlayer(other);
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            TryCatchDodgingPlayer(other);
        }

        private void TryCatchDodgingPlayer(Collider2D other)
        {
            if (ownerShield == null || !ownerShield.IsGuardActive || other == null) return;

            PlayerMovement pm = other.GetComponentInParent<PlayerMovement>();
            if (pm == null) return;

            PlayerDodge pd = pm.GetComponent<PlayerDodge>();
            if (pd == null || !pd.IsDodging) return;

            // 플레이어가 방패병 정면(방패 방향)에서 파고들고 있는지 확인
            Vector2 playerCenter = (Vector2)pm.transform.position + Vector2.up * 0.65f;
            Vector2 dodgeDir = new Vector2(pm.FacingDirection, 0f);
            if (ownerShield.IsAttackInFrontShieldArc(playerCenter, dodgeDir))
            {
                ownerShield.CatchDodgingPlayer(pm);
            }
        }

        /// <summary>
        /// 플레이어의 돌진 베기(DashSlash)가 정면 방패(전방 90도 아크)로 진입하는지 판정합니다.
        /// </summary>
        public bool BlocksDashSlash(Vector2 attackerOrigin, Vector2 dashDir)
        {
            if (!IsGuardActive) return false;

            if (ownerBoss != null && ownerBoss.IsFrontShieldActive)
            {
                Vector2 bossForward = new Vector2(ownerBoss.FacingDirection, 0f);
                if (dashDir.sqrMagnitude > 0.0001f)
                {
                    float headOnDot = Vector2.Dot(bossForward, -dashDir.normalized);
                    if (headOnDot < 0.25f)
                    {
                        return false;
                    }
                }
                return ownerBoss.IsAttackInFrontShieldArc(attackerOrigin, dashDir);
            }

            if (ownerShield == null) return false;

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
            if (ownerBoss != null && ownerBoss.IsFrontShieldActive)
            {
                ownerBoss.NotifyDashSlashBlockedByBossShield(impactPoint);
                return;
            }

            if (ownerShield != null)
            {
                ownerShield.NotifyDashSlashBlocked(impactPoint);
            }
        }
    }
}
