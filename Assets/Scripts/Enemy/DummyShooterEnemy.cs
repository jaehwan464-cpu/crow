using System.Collections;
using UnityEngine;
using CROW.Combat;
using CROW.Player;

namespace CROW.Enemy
{
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(KnockbackReceiver))]
    public class DummyShooterEnemy : MonoBehaviour, IDamageable
    {
        [Header("Shooter Settings")]
        [SerializeField] private float fireInterval = 3.0f;
        [SerializeField] private float projectileSpeed = 9.0f;
        [SerializeField] private float respawnDelay = 2.0f;
        [SerializeField] private Projectile projectilePrefab;
        [SerializeField] private Transform muzzleTransform;

        [Header("References")]
        [SerializeField] private GameObject hurtboxObject;
        [SerializeField] private MeshRenderer visualRenderer;

        [Header("Colors")]
        [SerializeField] private Color normalColor = new Color(0.9f, 0.38f, 0.12f, 1f);
        [SerializeField] private Color fireFlashColor = new Color(1f, 0.85f, 0.35f, 1f);

        private Rigidbody2D rb;
        private BoxCollider2D bodyCollider;
        private KnockbackReceiver knockbackReceiver;
        private Transform playerTransform;
        private MaterialPropertyBlock propBlock;

        private Vector3 spawnPosition;
        private float fireTimer;
        private float stunTimer;
        private bool isDead;

        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorProp = Shader.PropertyToID("_Color");

        public OwnerType Owner => OwnerType.Enemy;
        public bool IsDead => isDead;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<BoxCollider2D>();
            knockbackReceiver = GetComponent<KnockbackReceiver>();
            propBlock = new MaterialPropertyBlock();
            spawnPosition = transform.position;

            if (visualRenderer == null)
            {
                Transform vis = transform.Find("Visual");
                if (vis != null) visualRenderer = vis.GetComponent<MeshRenderer>();
            }

            if (hurtboxObject == null)
            {
                Transform hb = transform.Find("Hurtbox");
                if (hb != null) hurtboxObject = hb.gameObject;
            }

            if (muzzleTransform == null)
            {
                muzzleTransform = transform.Find("Muzzle");
            }

            SetBodyColor(normalColor);
            fireTimer = 1.5f;
        }

        private void OnEnable()
        {
            if (knockbackReceiver != null)
            {
                knockbackReceiver.OnWallSplat += HandleWallSplat;
            }
        }

        private void OnDisable()
        {
            if (knockbackReceiver != null)
            {
                knockbackReceiver.OnWallSplat -= HandleWallSplat;
            }
        }

        private void Start()
        {
            FindPlayerIfNeeded();
        }

        private void Update()
        {
            if (isDead) return;

            FindPlayerIfNeeded();

            if (stunTimer > 0f)
            {
                stunTimer -= Time.deltaTime;
                if (stunTimer <= 0f)
                {
                    SetBodyColor(normalColor);
                }
                return;
            }

            fireTimer -= Time.deltaTime;
            if (fireTimer <= 0f)
            {
                fireTimer = fireInterval;
                FireProjectileAtPlayer();
            }
        }

        private void FixedUpdate()
        {
            if (isDead) return;

            if (knockbackReceiver == null || !knockbackReceiver.IsKnockedBack)
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            }
        }

        private void FireProjectileAtPlayer()
        {
            Vector2 targetPos = playerTransform != null
                ? (Vector2)playerTransform.position + Vector2.up * 0.7f
                : (Vector2)transform.position + new Vector2(-5f, 0.7f);

            float facingDir = targetPos.x >= transform.position.x ? 1f : -1f;
            if (muzzleTransform != null)
            {
                muzzleTransform.localPosition = new Vector3(facingDir * 0.55f, 0.75f, 0f);
            }

            Vector2 spawnPos = muzzleTransform != null
                ? (Vector2)muzzleTransform.position
                : (Vector2)transform.position + new Vector2(facingDir * 0.55f, 0.75f);

            Vector2 aimDir = (targetPos - spawnPos).normalized;
            if (aimDir.sqrMagnitude < 0.001f)
            {
                aimDir = new Vector2(facingDir, 0f);
            }

            Projectile instance = SpawnProjectileInstance(spawnPos);
            if (instance != null)
            {
                instance.Initialize(aimDir, OwnerType.Enemy, projectileSpeed, transform);
            }

            StartCoroutine(FireFlashRoutine());
        }

        private Projectile SpawnProjectileInstance(Vector2 spawnPos)
        {
            if (projectilePrefab != null)
            {
                Projectile spawned = Instantiate(projectilePrefab, spawnPos, Quaternion.identity);
                spawned.gameObject.SetActive(true);
                return spawned;
            }

            // 프리팹 미할당 시 런타임 폴백 탄환 생성
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "EnemyProjectile_Runtime";
            Collider col3D = go.GetComponent<Collider>();
            if (col3D != null) Destroy(col3D);

            go.transform.position = spawnPos;
            go.transform.localScale = new Vector3(0.45f, 0.22f, 1f);

            CircleCollider2D cc = go.AddComponent<CircleCollider2D>();
            cc.radius = 0.25f;
            cc.isTrigger = true;

            Rigidbody2D projRb = go.AddComponent<Rigidbody2D>();
            projRb.gravityScale = 0f;

            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh != null)
            {
                Material mat = new Material(sh);
                go.GetComponent<MeshRenderer>().sharedMaterial = mat;
                tr.sharedMaterial = mat;
            }

            Hitbox hb = go.AddComponent<Hitbox>();
            hb.Configure(OwnerType.Enemy, AttackType.Projectile, 7f, transform);

            return go.AddComponent<Projectile>();
        }

        private IEnumerator FireFlashRoutine()
        {
            SetBodyColor(fireFlashColor);
            yield return new WaitForSeconds(0.12f);
            if (!isDead && stunTimer <= 0f)
            {
                SetBodyColor(normalColor);
            }
        }

        private void HandleWallSplat(float bonusGroggy, Vector2 impactPoint)
        {
            if (isDead) return;
            stunTimer += bonusGroggy;
            SetBodyColor(Color.white);
        }

        public void TakeDamage(HitInfo hitInfo)
        {
            if (isDead) return;

            isDead = true;
            stunTimer = 0f;

            if (hurtboxObject != null) hurtboxObject.SetActive(false);
            if (bodyCollider != null) bodyCollider.enabled = false;
            if (visualRenderer != null) visualRenderer.enabled = false;
            if (knockbackReceiver != null) knockbackReceiver.ClearKnockback();

            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
                rb.simulated = false;
            }

            Color sparkColor = hitInfo.AttackType == AttackType.Projectile
                ? new Color(0f, 1f, 1f, 1f)
                : normalColor;

            Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * 0.7f, sparkColor, 0.95f, 0.2f);
            Debug.Log($"[Enemy] {gameObject.name} 처치됨 ({hitInfo.AttackType}). {respawnDelay:F1}초 후 제자리 리스폰...");

            StartCoroutine(RespawnRoutine());
        }

        private IEnumerator RespawnRoutine()
        {
            yield return new WaitForSeconds(respawnDelay);

            transform.position = spawnPosition;
            if (rb != null)
            {
                rb.simulated = true;
                rb.linearVelocity = Vector2.zero;
            }

            if (bodyCollider != null) bodyCollider.enabled = true;
            if (hurtboxObject != null) hurtboxObject.SetActive(true);
            if (visualRenderer != null) visualRenderer.enabled = true;

            SetBodyColor(normalColor);
            isDead = false;
            fireTimer = 1.5f;
        }

        private void FindPlayerIfNeeded()
        {
            if (playerTransform != null) return;

            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null)
            {
                playerTransform = playerObj.transform;
                return;
            }

            PlayerMovement pm = Object.FindFirstObjectByType<PlayerMovement>();
            if (pm != null)
            {
                playerTransform = pm.transform;
            }
        }

        private void SetBodyColor(Color color)
        {
            if (visualRenderer == null) return;
            visualRenderer.GetPropertyBlock(propBlock);
            propBlock.SetColor(BaseColorProp, color);
            propBlock.SetColor(LegacyColorProp, color);
            visualRenderer.SetPropertyBlock(propBlock);
        }
    }
}
