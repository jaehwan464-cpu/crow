using UnityEngine;

namespace CROW.Combat
{
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D), typeof(Hitbox))]
    public class Projectile : MonoBehaviour
    {
        [Header("Projectile Settings")]
        [SerializeField] private float speed = 9f;
        [SerializeField] private float maxLifetime = 5f;
        [SerializeField] private Color enemyColor = new Color(1f, 0.2f, 0.2f, 1f);
        [SerializeField] private Color deflectedColor = new Color(0f, 1f, 1f, 1f);

        [Header("Visual References")]
        [SerializeField] private MeshRenderer visualRenderer;
        [SerializeField] private TrailRenderer trailRenderer;

        private Rigidbody2D rb;
        private Collider2D projCollider;
        private Hitbox hitbox;
        private MaterialPropertyBlock propBlock;
        private Vector2 direction = Vector2.left;
        private float lifetimeTimer;
        private int groundLayerIndex = -1;

        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorProp = Shader.PropertyToID("_Color");

        public OwnerType Owner => hitbox != null ? hitbox.Owner : OwnerType.Enemy;
        public Vector2 Direction => direction;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            projCollider = GetComponent<Collider2D>();
            hitbox = GetComponent<Hitbox>();
            propBlock = new MaterialPropertyBlock();

            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = 0f;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;

            projCollider.isTrigger = true;
            groundLayerIndex = LayerMask.NameToLayer("Ground");

            if (visualRenderer == null)
            {
                visualRenderer = GetComponentInChildren<MeshRenderer>();
            }

            if (trailRenderer == null)
            {
                trailRenderer = GetComponent<TrailRenderer>();
            }

            lifetimeTimer = maxLifetime;
        }

        private void OnEnable()
        {
            if (hitbox != null)
            {
                hitbox.OnHitConfirmed += HandleHitConfirmed;
            }
        }

        private void OnDisable()
        {
            if (hitbox != null)
            {
                hitbox.OnHitConfirmed -= HandleHitConfirmed;
            }
        }

        public void Initialize(Vector2 moveDir, OwnerType initialOwner, float customSpeed = -1f, Transform shooterRoot = null)
        {
            if (customSpeed > 0f)
            {
                speed = customSpeed;
            }

            direction = moveDir.sqrMagnitude > 0.0001f ? moveDir.normalized : Vector2.left;
            lifetimeTimer = maxLifetime;

            if (hitbox != null)
            {
                hitbox.Configure(initialOwner, AttackType.Projectile, hitbox.KnockbackForce, shooterRoot != null ? shooterRoot : transform);
                hitbox.ResetHitRegistry();
            }

            ApplyVelocityAndRotation();
            ApplyVisualColor(initialOwner == OwnerType.Enemy ? enemyColor : deflectedColor);
        }

        public void Deflect()
        {
            Deflect(-direction);
        }

        public void Deflect(Vector2 newDir)
        {
            if (Owner == OwnerType.Player)
            {
                return;
            }

            direction = newDir.sqrMagnitude > 0.0001f ? newDir.normalized : -direction;
            lifetimeTimer = maxLifetime;

            if (hitbox != null)
            {
                hitbox.SetOwner(OwnerType.Player, transform);
                hitbox.ResetHitRegistry();
            }

            if (trailRenderer != null)
            {
                trailRenderer.Clear();
            }

            ApplyVelocityAndRotation();
            ApplyVisualColor(deflectedColor);
        }

        private void FixedUpdate()
        {
            rb.linearVelocity = direction * speed;
        }

        private void Update()
        {
            lifetimeTimer -= Time.deltaTime;
            if (lifetimeTimer <= 0f)
            {
                Destroy(gameObject);
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other == null || other.isTrigger) return;

            if (groundLayerIndex != -1 && other.gameObject.layer == groundLayerIndex)
            {
                Hitbox.SpawnSparkEffect(transform.position, Owner == OwnerType.Player ? deflectedColor : enemyColor, 0.35f, 0.12f);
                Destroy(gameObject);
            }
        }

        private void HandleHitConfirmed(Hurtbox targetHurtbox)
        {
            Hitbox.SpawnSparkEffect(transform.position, Owner == OwnerType.Player ? deflectedColor : enemyColor, 0.5f, 0.14f);
            Destroy(gameObject);
        }

        private void ApplyVelocityAndRotation()
        {
            if (rb != null)
            {
                rb.linearVelocity = direction * speed;
            }

            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }

        private void ApplyVisualColor(Color color)
        {
            if (visualRenderer != null)
            {
                if (propBlock == null) propBlock = new MaterialPropertyBlock();
                visualRenderer.GetPropertyBlock(propBlock);
                propBlock.SetColor(BaseColorProp, color);
                propBlock.SetColor(LegacyColorProp, color);
                visualRenderer.SetPropertyBlock(propBlock);
            }

            if (trailRenderer != null)
            {
                trailRenderer.time = 0.18f;
                trailRenderer.startWidth = 0.22f;
                trailRenderer.endWidth = 0.0f;
                trailRenderer.emitting = true;

                Gradient grad = new Gradient();
                grad.SetKeys(
                    new GradientColorKey[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                    new GradientAlphaKey[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) }
                );
                trailRenderer.colorGradient = grad;
            }
        }
    }
}
