using System.Collections;
using UnityEngine;
using CROW.Combat;

namespace CROW.Enemy
{
    public class DummyShooterEnemy : EnemyBase
    {
        [Header("Shooter Settings")]
        [SerializeField] private float fireInterval = 3.0f;
        [SerializeField] private float windupDuration = 0.45f;
        [SerializeField] private float projectileSpeed = 9.0f;
        [SerializeField] private float respawnDelay = 2.0f;
        [SerializeField] private Projectile projectilePrefab;
        [SerializeField] private Transform muzzleTransform;

        private Coroutine activeFireRoutine;
        private float fireTimer;
        private float stunTimer;
        private bool isFiringSequence;

        protected override void Awake()
        {
            base.Awake();

            if (muzzleTransform == null)
            {
                muzzleTransform = transform.Find("Muzzle");
            }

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

        private void Update()
        {
            if (IsDead) return;

            if (stunTimer > 0f)
            {
                stunTimer -= Time.deltaTime;
                if (stunTimer <= 0f)
                {
                    stunTimer = 0f;
                    FaceTowardsPlayer();
                    SetState(EnemyState.Idle);
                }
                return;
            }

            if (isFiringSequence) return;

            FaceTowardsPlayer();

            fireTimer -= Time.deltaTime;
            if (fireTimer <= 0f)
            {
                fireTimer = fireInterval;
                activeFireRoutine = StartCoroutine(FireSequenceRoutine());
            }
        }

        private void FixedUpdate()
        {
            if (IsDead) return;

            if (knockbackReceiver == null || !knockbackReceiver.IsKnockedBack)
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            }
        }

        private IEnumerator FireSequenceRoutine()
        {
            isFiringSequence = true;
            FaceTowardsPlayer();

            // 1. 사격 전조 (레이저 & 바이저 점멸)
            SetState(EnemyState.Windup);
            float timer = windupDuration;
            while (timer > 0f)
            {
                if (IsDead || stunTimer > 0f)
                {
                    isFiringSequence = false;
                    yield break;
                }

                FaceTowardsPlayer();
                timer -= Time.deltaTime;
                yield return null;
            }

            // 2. 발사 및 총기 반동 (Attack)
            SetState(EnemyState.Attack);
            FireProjectileAtPlayer();

            float recovery = 0.16f;
            while (recovery > 0f)
            {
                if (IsDead || stunTimer > 0f)
                {
                    isFiringSequence = false;
                    yield break;
                }

                recovery -= Time.deltaTime;
                yield return null;
            }

            isFiringSequence = false;
            activeFireRoutine = null;

            if (!IsDead && stunTimer <= 0f)
            {
                SetState(EnemyState.Idle);
            }
        }

        private void FireProjectileAtPlayer()
        {
            FindPlayerIfNeeded();

            Vector2 targetPos = playerTransform != null
                ? (Vector2)playerTransform.position + Vector2.up * 0.7f
                : (Vector2)transform.position + new Vector2(-5f, 0.7f);

            float facingDir = targetPos.x >= transform.position.x ? 1f : -1f;
            SetFacing(facingDir);

            if (muzzleTransform != null)
            {
                muzzleTransform.localPosition = new Vector3(facingDir * 0.52f, 0.75f, 0f);
            }

            Vector2 spawnPos = muzzleTransform != null
                ? (Vector2)muzzleTransform.position
                : (Vector2)transform.position + new Vector2(facingDir * 0.52f, 0.75f);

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
        }

        private Projectile SpawnProjectileInstance(Vector2 spawnPos)
        {
            if (projectilePrefab != null)
            {
                Projectile spawned = Instantiate(projectilePrefab, spawnPos, Quaternion.identity);
                spawned.gameObject.SetActive(true);
                return spawned;
            }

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

        private void HandleWallSplat(float bonusGroggy, Vector2 impactPoint)
        {
            if (IsDead) return;

            if (activeFireRoutine != null)
            {
                StopCoroutine(activeFireRoutine);
                activeFireRoutine = null;
            }
            isFiringSequence = false;

            stunTimer += bonusGroggy;
            SetState(EnemyState.Groggy);
        }

        public override void TakeDamage(HitInfo hitInfo)
        {
            if (IsDead) return;

            stunTimer = 0f;
            isFiringSequence = false;

            if (activeFireRoutine != null)
            {
                StopCoroutine(activeFireRoutine);
                activeFireRoutine = null;
            }

            if (hurtboxObject != null) hurtboxObject.SetActive(false);
            if (bodyCollider != null) bodyCollider.enabled = false;
            if (knockbackReceiver != null) knockbackReceiver.ClearKnockback();

            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
                rb.simulated = false;
            }

            SetState(EnemyState.Dead);

            Color sparkColor = hitInfo.AttackType == AttackType.Projectile
                ? new Color(0f, 1f, 1f, 1f)
                : new Color(0.68f, 0.28f, 0.95f, 1f);

            Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * 0.68f, sparkColor, 0.95f, 0.2f);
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

            FaceTowardsPlayer();
            SetState(EnemyState.Idle, true);
            fireTimer = 1.5f;
        }
    }
}
