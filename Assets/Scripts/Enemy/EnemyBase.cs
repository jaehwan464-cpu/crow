using System;
using UnityEngine;
using CROW.Combat;
using CROW.Player;

namespace CROW.Enemy
{
    public enum EnemyState
    {
        Idle,
        Windup,
        Attack,
        Groggy,
        Dead
    }

    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(KnockbackReceiver))]
    public abstract class EnemyBase : MonoBehaviour, IDamageable
    {
        [Header("Base References")]
        [SerializeField] protected GameObject hurtboxObject;

        public event Action<EnemyState> OnStateChanged;
        public event Action<float> OnFacingChanged;
        public event Action<bool> OnArmorStateChanged;

        protected Rigidbody2D rb;
        protected BoxCollider2D bodyCollider;
        protected KnockbackReceiver knockbackReceiver;
        protected Transform playerTransform;
        protected Vector3 spawnPosition;

        private EnemyState currentState = EnemyState.Idle;
        private float facingDirection = -1f;

        public OwnerType Owner => OwnerType.Enemy;
        public EnemyState CurrentState => currentState;
        public bool IsDead => currentState == EnemyState.Dead;
        public float FacingDirection => facingDirection;
        public Transform PlayerTransform => playerTransform;

        protected virtual void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<BoxCollider2D>();
            knockbackReceiver = GetComponent<KnockbackReceiver>();
            spawnPosition = transform.position;

            ConfigureBodyCollisionExclusions();

            if (hurtboxObject == null)
            {
                Transform hb = transform.Find("Hurtbox");
                if (hb != null)
                {
                    hurtboxObject = hb.gameObject;
                }
            }
        }

        protected virtual void Start()
        {
            FindPlayerIfNeeded();
            FaceTowardsPlayer();
            SetState(EnemyState.Idle, true);
        }

        protected virtual void OnValidate()
        {
            ConfigureBodyCollisionExclusions();
        }

        protected void ConfigureBodyCollisionExclusions()
        {
            BoxCollider2D col = bodyCollider != null ? bodyCollider : GetComponent<BoxCollider2D>();
            if (col == null) return;

            int pLayer = LayerMask.NameToLayer("Player");
            int eLayer = LayerMask.NameToLayer("Enemy");
            int mask = 0;
            if (pLayer != -1) mask |= (1 << pLayer);
            if (eLayer != -1) mask |= (1 << eLayer);
            col.excludeLayers = mask;
        }

        protected void SetState(EnemyState newState, bool forceNotify = false)
        {
            if (!forceNotify && currentState == newState) return;
            currentState = newState;
            OnStateChanged?.Invoke(currentState);
        }

        protected void SetFacing(float dirX)
        {
            float normalized = dirX >= 0f ? 1f : -1f;
            if (Mathf.Approximately(facingDirection, normalized)) return;
            facingDirection = normalized;
            OnFacingChanged?.Invoke(facingDirection);
        }

        protected void FaceTowardsPlayer()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return;

            float dx = playerTransform.position.x - transform.position.x;
            if (Mathf.Abs(dx) > 0.05f)
            {
                SetFacing(dx);
            }
        }

        protected void NotifyArmorState(bool hasArmor)
        {
            OnArmorStateChanged?.Invoke(hasArmor);
        }

        protected void FindPlayerIfNeeded()
        {
            if (playerTransform != null) return;

            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null)
            {
                playerTransform = playerObj.transform;
                return;
            }

            PlayerMovement pm = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
            if (pm != null)
            {
                playerTransform = pm.transform;
            }
        }

        public abstract void TakeDamage(HitInfo hitInfo);
    }
}
