using System.Collections;
using UnityEngine;
using CROW.Combat;
using CROW.Player;

namespace CROW.Enemy
{
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(KnockbackReceiver))]
    public class DummyBatonEnemy : MonoBehaviour, IDamageable
    {
        [Header("Baton Attack Settings")]
        [SerializeField] private float attackInterval = 2.8f;
        [SerializeField] private float windupDuration = 0.55f;
        [SerializeField] private float swingDuration = 0.18f;
        [SerializeField] private float batonKnockbackForce = 16f;
        [SerializeField] private Vector2 swingOffset = new Vector2(1.1f, 0.7f);

        [Header("Armor, Clash & Respawn Settings")]
        [SerializeField] private int maxGuardCount = 1;
        [SerializeField] private float guardPushbackForce = 6.5f;
        [SerializeField] private float clashGroggyDuration = 1.8f;
        [SerializeField] private float clashKnockbackForce = 18.5f;
        [SerializeField] private float respawnDelay = 2.0f;

        [Header("References")]
        [SerializeField] private GameObject meleeHitboxObject;
        [SerializeField] private GameObject hurtboxObject;
        [SerializeField] private MeshRenderer visualRenderer;

        [Header("Colors")]
        [SerializeField] private Color armoredColor = new Color(0.18f, 0.38f, 0.88f, 1f);
        [SerializeField] private Color guardBrokenColor = new Color(0.35f, 0.52f, 0.78f, 1f);
        [SerializeField] private Color windupColor = new Color(1f, 0.82f, 0.15f, 1f);
        [SerializeField] private Color groggyBlinkDimColor = new Color(0.35f, 0.35f, 0.15f, 1f);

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
        private int currentGuardCount;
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
            currentGuardCount = maxGuardCount;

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
                    meleeHitbox.Configure(OwnerType.Enemy, AttackType.Melee, batonKnockbackForce, transform);
                }
                meleeHitboxObject.SetActive(false);
            }

            SetBodyColor(GetBaseStateColor());
            attackTimer = attackInterval * 0.7f;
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

            if (groggyTimer > 0f)
            {
                groggyTimer -= Time.deltaTime;
                bool blinkBright = Mathf.PingPong(Time.time * 14f, 1f) > 0.5f;
                SetBodyColor(blinkBright ? windupColor : groggyBlinkDimColor);

                if (groggyTimer <= 0f)
                {
                    groggyTimer = 0f;
                    SetBodyColor(GetBaseStateColor());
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

            // 1. 묵직한 진압봉 예비동작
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

            // 2. 강화 넉백 진압봉 휘두르기
            SetBodyColor(GetBaseStateColor());
            if (meleeHitboxObject != null)
            {
                if (meleeHitbox != null)
                {
                    meleeHitbox.Configure(OwnerType.Enemy, AttackType.Melee, batonKnockbackForce, transform);
                }
                UpdateHitboxTransform(facingDir);
                meleeHitboxObject.SetActive(true);
            }

            float activeTimer = swingDuration;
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
            meleeHitboxObject.transform.position = (Vector2)transform.position + new Vector2(facingDir * swingOffset.x, swingOffset.y);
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

            currentGuardCount = 0;
            groggyTimer = clashGroggyDuration;

            float awayX = 1f;
            if (opposingHitbox != null && opposingHitbox.OwnerRoot != null)
            {
                awayX = transform.position.x >= opposingHitbox.OwnerRoot.position.x ? 1f : -1f;
            }

            if (knockbackReceiver != null)
            {
                knockbackReceiver.ApplyKnockback(new Vector2(awayX, 0.25f), clashKnockbackForce, 0.5f);
            }
        }

        private void HandleWallSplat(float bonusGroggy, Vector2 impactPoint)
        {
            if (isDead) return;

            currentGuardCount = 0;
            groggyTimer += bonusGroggy;
            SetBodyColor(Color.white);
        }

        public void TakeDamage(HitInfo hitInfo)
        {
            if (isDead) return;

            // 비그로기 상태에서 가드 횟수가 남아있으면 1회 가드 및 넉백 저항 발동
            if (groggyTimer <= 0f && currentGuardCount > 0)
            {
                currentGuardCount--;
                SetBodyColor(Color.white);
                Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * 0.75f, new Color(0.5f, 0.8f, 1f, 1f), 0.7f, 0.16f);

                if (knockbackReceiver != null)
                {
                    knockbackReceiver.ApplyKnockback(hitInfo.HitDirection, guardPushbackForce, 0.18f);
                }

                StartCoroutine(GuardRecoverColorRoutine());
                Debug.Log($"[Enemy] {gameObject.name} 진압봉 가드 발동! (가드 파괴됨)");
                return;
            }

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

            Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * 0.7f, armoredColor, 0.95f, 0.2f);
            Debug.Log($"[Enemy] {gameObject.name} 처치됨 ({hitInfo.AttackType}). {respawnDelay:F1}초 후 제자리 리스폰...");

            StartCoroutine(RespawnRoutine());
        }

        private IEnumerator GuardRecoverColorRoutine()
        {
            yield return new WaitForSeconds(0.12f);
            if (!isDead && groggyTimer <= 0f && !isAttacking)
            {
                SetBodyColor(GetBaseStateColor());
            }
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

            currentGuardCount = maxGuardCount;
            if (bodyCollider != null) bodyCollider.enabled = true;
            if (hurtboxObject != null) hurtboxObject.SetActive(true);
            if (visualRenderer != null) visualRenderer.enabled = true;

            SetBodyColor(GetBaseStateColor());
            isDead = false;
            attackTimer = 1.3f;
        }

        private Color GetBaseStateColor()
        {
            return currentGuardCount > 0 ? armoredColor : guardBrokenColor;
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
