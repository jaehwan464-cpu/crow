using System.Collections;
using UnityEngine;
using CROW.Combat;
using CROW.Player;

namespace CROW.Enemy
{
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(KnockbackReceiver))]
    public class DummyMeleeEnemy : MonoBehaviour, IDamageable
    {
        [Header("Attack Pattern Settings")]
        [SerializeField] private float attackInterval = 2.5f;
        [SerializeField] private float windupDuration = 0.4f;
        [SerializeField] private float slashDuration = 0.15f;
        [SerializeField] private Vector2 slashOffset = new Vector2(1.0f, 0.7f);

        [Header("Clash & Respawn Settings")]
        [SerializeField] private float clashGroggyDuration = 1.5f;
        [SerializeField] private float clashKnockbackForce = 14f;
        [SerializeField] private float respawnDelay = 2.0f;

        [Header("References")]
        [SerializeField] private GameObject meleeHitboxObject;
        [SerializeField] private GameObject hurtboxObject;
        [SerializeField] private MeshRenderer visualRenderer;

        [Header("Colors")]
        [SerializeField] private Color normalColor = new Color(0.8f, 0.18f, 0.22f, 1f);
        [SerializeField] private Color windupColor = new Color(1f, 0.9f, 0.1f, 1f);
        [SerializeField] private Color groggyBlinkDimColor = new Color(0.45f, 0.4f, 0.12f, 1f);

        private Rigidbody2D rb;
        private BoxCollider2D bodyCollider;
        private KnockbackReceiver knockbackReceiver;
        private Hitbox meleeHitbox;
        private Transform playerTransform;
        private MaterialPropertyBlock propBlock;

        private Vector3 spawnPosition;
        private Coroutine activeAttackRoutine;
        private float attackTimer;
        private float groggyTimer;
        private bool isAttacking;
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

            if (meleeHitboxObject == null)
            {
                Transform mh = transform.Find("MeleeHitbox");
                if (mh != null) meleeHitboxObject = mh.gameObject;
            }

            if (meleeHitboxObject != null)
            {
                meleeHitbox = meleeHitboxObject.GetComponent<Hitbox>();
                if (meleeHitbox != null)
                {
                    meleeHitbox.Configure(OwnerType.Enemy, AttackType.Melee, 9f, transform);
                }
                meleeHitboxObject.SetActive(false);
            }

            SetBodyColor(normalColor);
            attackTimer = attackInterval * 0.6f;
        }

        private void OnEnable()
        {
            if (meleeHitbox != null)
            {
                meleeHitbox.OnClash += HandleClash;
            }

            if (knockbackReceiver != null)
            {
                knockbackReceiver.OnWallSplat += HandleWallSplat;
            }
        }

        private void OnDisable()
        {
            if (meleeHitbox != null)
            {
                meleeHitbox.OnClash -= HandleClash;
            }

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

            // 그로기 상태 처리 (노란색 점멸)
            if (groggyTimer > 0f)
            {
                groggyTimer -= Time.deltaTime;
                bool blinkBright = Mathf.PingPong(Time.time * 14f, 1f) > 0.5f;
                SetBodyColor(blinkBright ? windupColor : groggyBlinkDimColor);

                if (groggyTimer <= 0f)
                {
                    groggyTimer = 0f;
                    SetBodyColor(normalColor);
                    attackTimer = 1.0f;
                }
                return;
            }

            if (isAttacking) return;

            attackTimer -= Time.deltaTime;
            if (attackTimer <= 0f)
            {
                attackTimer = attackInterval;
                activeAttackRoutine = StartCoroutine(AttackPatternRoutine());
            }
        }

        private void FixedUpdate()
        {
            if (isDead) return;

            // 넉백 상태가 아닐 때는 수평 미끄러짐 정지
            if (knockbackReceiver == null || !knockbackReceiver.IsKnockedBack)
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            }
        }

        private IEnumerator AttackPatternRoutine()
        {
            isAttacking = true;

            float facingDir = -1f;
            if (playerTransform != null)
            {
                facingDir = playerTransform.position.x >= transform.position.x ? 1f : -1f;
            }

            // 1. 노란색 예비동작 (0.4초)
            SetBodyColor(windupColor);
            float windupTimer = windupDuration;
            while (windupTimer > 0f)
            {
                if (groggyTimer > 0f || isDead)
                {
                    isAttacking = false;
                    yield break;
                }

                windupTimer -= Time.deltaTime;
                yield return null;
            }

            // 2. 붉은색 근접 베기 Hitbox 시전 (0.15초)
            SetBodyColor(normalColor);
            if (meleeHitboxObject != null)
            {
                UpdateHitboxTransform(facingDir);
                meleeHitboxObject.SetActive(true);
            }

            float activeTimer = slashDuration;
            while (activeTimer > 0f)
            {
                if (groggyTimer > 0f || isDead || (meleeHitbox != null && meleeHitbox.IsCancelled))
                {
                    break;
                }

                if (meleeHitboxObject != null && meleeHitboxObject.activeSelf)
                {
                    UpdateHitboxTransform(facingDir);
                }

                activeTimer -= Time.deltaTime;
                yield return null;
            }

            if (meleeHitboxObject != null)
            {
                meleeHitboxObject.SetActive(false);
            }

            isAttacking = false;
            activeAttackRoutine = null;
        }

        private void UpdateHitboxTransform(float facingDir)
        {
            if (meleeHitboxObject == null) return;
            meleeHitboxObject.transform.position = (Vector2)transform.position + new Vector2(facingDir * slashOffset.x, slashOffset.y);
            meleeHitboxObject.transform.rotation = Quaternion.Euler(0f, 0f, facingDir >= 0f ? 0f : 180f);
        }

        private void HandleClash(Hitbox opposingHitbox, Vector2 clashPoint)
        {
            if (isDead) return;

            if (activeAttackRoutine != null)
            {
                StopCoroutine(activeAttackRoutine);
                activeAttackRoutine = null;
            }

            isAttacking = false;
            if (meleeHitboxObject != null)
            {
                meleeHitboxObject.SetActive(false);
            }

            // 1.5초 큰 그로기 진입
            groggyTimer = clashGroggyDuration;

            // 플레이어 반대 방향으로 큰 넉백 (벽 충돌 시 Wall Splat 유도)
            float awayX = 1f;
            if (opposingHitbox != null && opposingHitbox.OwnerRoot != null)
            {
                awayX = transform.position.x >= opposingHitbox.OwnerRoot.position.x ? 1f : -1f;
            }

            if (knockbackReceiver != null)
            {
                knockbackReceiver.ApplyKnockback(new Vector2(awayX, 0.25f), clashKnockbackForce, 0.45f);
            }
        }

        private void HandleWallSplat(float bonusGroggy, Vector2 impactPoint)
        {
            if (isDead) return;

            groggyTimer += bonusGroggy;
            SetBodyColor(Color.white);
        }

        public void TakeDamage(HitInfo hitInfo)
        {
            if (isDead) return;

            // 1타 사망 (One-Hit Kill)
            isDead = true;
            groggyTimer = 0f;
            isAttacking = false;

            if (activeAttackRoutine != null)
            {
                StopCoroutine(activeAttackRoutine);
                activeAttackRoutine = null;
            }

            if (meleeHitboxObject != null) meleeHitboxObject.SetActive(false);
            if (hurtboxObject != null) hurtboxObject.SetActive(false);
            if (bodyCollider != null) bodyCollider.enabled = false;
            if (visualRenderer != null) visualRenderer.enabled = false;
            if (knockbackReceiver != null) knockbackReceiver.ClearKnockback();

            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
                rb.simulated = false;
            }

            Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * 0.7f, normalColor, 0.9f, 0.2f);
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
            attackTimer = 1.2f;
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
