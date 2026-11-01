using System;
using UnityEngine;
using CROW.Combat;
using CROW.Player;

namespace CROW.Enemy
{
    public enum EnemyState
    {
        Idle,
        Patrol,
        Chase,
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
        [SerializeField] protected Vector3 spawnPosition;
        protected LayerMask groundLayer;

        private EnemyState currentState = EnemyState.Idle;
        private float facingDirection = -1f;

        public OwnerType Owner => OwnerType.Enemy;
        public EnemyState CurrentState => currentState;
        public bool IsDead => currentState == EnemyState.Dead;
        public float FacingDirection => facingDirection;
        public Transform PlayerTransform => playerTransform;
        public float LinearVelocityX => rb != null ? rb.linearVelocity.x : 0f;

        protected virtual void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<BoxCollider2D>();
            knockbackReceiver = GetComponent<KnockbackReceiver>();

            if (spawnPosition == Vector3.zero || !Application.isPlaying)
            {
                spawnPosition = transform.position;
            }

            int gLayer = LayerMask.NameToLayer("Ground");
            groundLayer = gLayer != -1 ? (1 << gLayer) : (1 << LayerMask.NameToLayer("Default"));

            ConfigureBodyCollisionExclusions();
            IgnoreStairCollisions();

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
            IgnoreStairCollisions();
            FindPlayerIfNeeded();
            FaceTowardsPlayer();
            SetState(EnemyState.Idle, true);
        }

        protected virtual void OnValidate()
        {
            if (!Application.isPlaying && transform.position != Vector3.zero)
            {
                spawnPosition = transform.position;
            }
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

        protected void IgnoreStairCollisions()
        {
            BoxCollider2D col = bodyCollider != null ? bodyCollider : GetComponent<BoxCollider2D>();
            if (col == null) return;

            var stairs = UnityEngine.Object.FindObjectsByType<CROW.Environment.StairPlatform>(FindObjectsSortMode.None);
            for (int i = 0; i < stairs.Length; i++)
            {
                if (stairs[i] != null && stairs[i].StairCollider != null)
                {
                    Physics2D.IgnoreCollision(col, stairs[i].StairCollider, true);
                }
            }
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

        protected LayerMask GetGroundLayer()
        {
            if (groundLayer.value == 0)
            {
                int gLayer = LayerMask.NameToLayer("Ground");
                groundLayer = gLayer != -1 ? (1 << gLayer) : (1 << LayerMask.NameToLayer("Default"));
            }
            return groundLayer;
        }

        public bool HasGroundAhead(float dirX, float forwardOffset = 0.45f, float downCheckDist = 0.9f)
        {
            float halfWidth = bodyCollider != null ? bodyCollider.size.x * 0.5f : 0.35f;
            float checkDistX = Mathf.Max(forwardOffset, halfWidth + 0.1f);
            Vector2 origin = (Vector2)transform.position + new Vector2(Mathf.Sign(dirX) * checkDistX, 0.2f);
            RaycastHit2D hit = Physics2D.Raycast(origin, Vector2.down, downCheckDist, GetGroundLayer());
            return hit.collider != null;
        }

        public bool HasWallAhead(float dirX, float forwardDist = 0.5f)
        {
            float halfWidth = bodyCollider != null ? bodyCollider.size.x * 0.5f : 0.35f;
            float checkDistX = halfWidth + forwardDist;
            Vector2 origin = (Vector2)transform.position + new Vector2(0f, 0.6f);
            RaycastHit2D hit = Physics2D.Raycast(origin, new Vector2(Mathf.Sign(dirX), 0f), checkDistX, GetGroundLayer());
            return hit.collider != null;
        }

        public float GetHorizontalDistanceToPlayer()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return float.MaxValue;
            return Mathf.Abs(playerTransform.position.x - transform.position.x);
        }

        public float GetDirectionToPlayer()
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return FacingDirection;
            float dx = playerTransform.position.x - transform.position.x;
            return dx >= 0f ? 1f : -1f;
        }

        public bool CanSeePlayer(float frontRange, float backRange, float maxVerticalDelta = 2.2f)
        {
            FindPlayerIfNeeded();
            if (playerTransform == null) return false;

            float dx = playerTransform.position.x - transform.position.x;
            float dy = Mathf.Abs(playerTransform.position.y - transform.position.y);
            if (dy > maxVerticalDelta) return false;

            bool isFacingPlayer = (dx >= 0f && FacingDirection >= 0f) || (dx < 0f && FacingDirection < 0f);
            float dist = Mathf.Abs(dx);
            return isFacingPlayer ? (dist <= frontRange) : (dist <= backRange);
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

        public Vector3 GetSafeSpawnPosition()
        {
            return new Vector3(spawnPosition.x, Mathf.Max(spawnPosition.y, 0.04f), spawnPosition.z);
        }

        protected void ResetBasePhysicsAndPosition()
        {
            StopAllCoroutines();

            if (knockbackReceiver != null)
            {
                knockbackReceiver.ClearKnockback();
            }

            Vector3 safePos = GetSafeSpawnPosition();
            transform.position = safePos;
            if (rb != null)
            {
                rb.simulated = true;
                rb.position = safePos;
                rb.linearVelocity = Vector2.zero;
            }

            if (bodyCollider != null)
            {
                bodyCollider.enabled = true;
            }

            if (hurtboxObject != null)
            {
                hurtboxObject.SetActive(true);
            }

            IgnoreStairCollisions();
        }

        public abstract void ResetEnemy();

        public abstract void TakeDamage(HitInfo hitInfo);
    }
}
