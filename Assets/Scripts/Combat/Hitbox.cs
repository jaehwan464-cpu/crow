using System;
using System.Collections.Generic;
using UnityEngine;
using CROW.CameraSystem;

namespace CROW.Combat
{
    [RequireComponent(typeof(Collider2D), typeof(Rigidbody2D))]
    public class Hitbox : MonoBehaviour
    {
        [Header("Hitbox Settings")]
        [SerializeField] private OwnerType ownerType = OwnerType.Player;
        [SerializeField] private AttackType attackType = AttackType.Melee;
        [SerializeField] private float knockbackForce = 10f;
        [SerializeField] private Transform ownerRoot;

        public event Action<Hitbox, Vector2> OnClash;
        public event Action<Hurtbox> OnHitConfirmed;

        private Collider2D hitCollider;
        private Rigidbody2D rb;
        private Projectile attachedProjectile;
        private CROW.Player.PlayerSkill_Overload cachedOwnerOverload;
        private CROW.Player.PlayerVisualFeedback cachedOwnerVisualFeedback;
        private bool isCancelled;

        private readonly HashSet<IDamageable> hitTargets = new HashSet<IDamageable>();
        private static readonly List<Collider2D> OverlapBuffer = new List<Collider2D>(12);
        private static Material sharedSparkMaterial;
        private static Mesh sharedQuadMesh;

        private static Mesh GetOrCreateQuadMesh()
        {
            if (sharedQuadMesh != null) return sharedQuadMesh;

            Mesh mesh = new Mesh { name = "HitboxSparkQuad" };
            mesh.vertices = new Vector3[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f)
            };
            mesh.uv = new Vector2[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f)
            };
            mesh.triangles = new int[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            sharedQuadMesh = mesh;
            return sharedQuadMesh;
        }

        public OwnerType Owner => ownerType;
        public AttackType Type => attackType;
        public float KnockbackForce => knockbackForce;
        public bool IsCancelled => isCancelled;
        public Transform OwnerRoot => ownerRoot != null ? ownerRoot : (transform.parent != null ? transform.parent : transform);

        public bool IsOwnerOverloaded()
        {
            if (ownerType != OwnerType.Player) return false;
            if (cachedOwnerOverload == null && OwnerRoot != null)
            {
                cachedOwnerOverload = OwnerRoot.GetComponent<CROW.Player.PlayerSkill_Overload>();
            }
            return cachedOwnerOverload != null && cachedOwnerOverload.IsOverloaded;
        }

        private Color GetOwnerAccentColor(Color fallback)
        {
            if (cachedOwnerVisualFeedback == null && OwnerRoot != null)
            {
                cachedOwnerVisualFeedback = OwnerRoot.GetComponent<CROW.Player.PlayerVisualFeedback>();
            }
            return cachedOwnerVisualFeedback != null ? cachedOwnerVisualFeedback.ActiveAccentColor : fallback;
        }

        public bool ShouldBreakNormalEnemySwing(Hitbox otherHitbox)
        {
            if (otherHitbox == null || ownerType != OwnerType.Player || attackType != AttackType.Melee) return false;
            if (!IsOwnerOverloaded()) return false;
            Transform enemyRoot = otherHitbox.OwnerRoot;
            return enemyRoot == null || enemyRoot.GetComponent<CROW.Boss.BossSecurityRobot>() == null;
        }

        private void Awake()
        {
            hitCollider = GetComponent<Collider2D>();
            hitCollider.isTrigger = true;

            rb = GetComponent<Rigidbody2D>();
            attachedProjectile = GetComponent<Projectile>();

            if (ownerRoot == null)
            {
                ownerRoot = transform.parent != null ? transform.parent : transform;
            }

            // 자식 근접 Hitbox도 독립적으로 OnTriggerEnter2D를 수신하도록 센서 Rigidbody2D 구성
            if (attackType == AttackType.Melee && attachedProjectile == null && rb != null)
            {
                rb.bodyType = RigidbodyType2D.Dynamic;
                rb.gravityScale = 0f;
                rb.constraints = RigidbodyConstraints2D.FreezeRotation;
                rb.sleepMode = RigidbodySleepMode2D.NeverSleep;
                rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            }
        }

        private void OnEnable()
        {
            isCancelled = false;
            hitTargets.Clear();

            if (attackType == AttackType.Melee && attachedProjectile == null && rb != null)
            {
                rb.linearVelocity = Vector2.zero;
            }

            // 활성화 직후 이미 겹쳐 있는 충돌체에 대해서도 우선순위 판정 수행
            ScanCurrentOverlaps();
        }

        private void FixedUpdate()
        {
            if (isCancelled) return;

            if (attackType == AttackType.Melee && attachedProjectile == null && rb != null)
            {
                rb.linearVelocity = Vector2.zero;
            }

            ScanCurrentOverlaps();
        }

        public void SetOwner(OwnerType newOwner, Transform newOwnerRoot = null)
        {
            ownerType = newOwner;
            if (newOwnerRoot != null)
            {
                ownerRoot = newOwnerRoot;
            }
        }

        public void Configure(OwnerType owner, AttackType type, float knockback, Transform root = null)
        {
            ownerType = owner;
            attackType = type;
            knockbackForce = knockback;
            if (root != null)
            {
                ownerRoot = root;
            }
        }

        public void ResetHitRegistry()
        {
            isCancelled = false;
            hitTargets.Clear();
        }

        public void CancelAttack()
        {
            isCancelled = true;
            if (attackType == AttackType.Melee)
            {
                gameObject.SetActive(false);
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!isActiveAndEnabled || isCancelled || other == null) return;

            // 1. 근접 vs 근접 상쇄(Clash) 또는 근접 vs 투사체 반사(Deflect) 우선 처리
            if (TryHandleHitboxOrProjectileInteraction(other))
            {
                return;
            }

            // 2. 일반 Hurtbox 타격 전 동일 프레임 상쇄 가능 여부 최우선 재확인
            if (attackType == AttackType.Melee && TryResolveOverlappingClashFirst())
            {
                return;
            }

            // 3. 상대방 Hurtbox 데미지 적용
            TryHandleHurtboxInteraction(other);
        }

        private void ScanCurrentOverlaps()
        {
            if (hitCollider == null || !hitCollider.enabled || isCancelled) return;

            OverlapBuffer.Clear();
            hitCollider.Overlap(ContactFilter2D.noFilter, OverlapBuffer);
            if (OverlapBuffer.Count == 0) return;

            // 1순위: Clash 및 Deflect 먼저 스캔
            for (int i = 0; i < OverlapBuffer.Count; i++)
            {
                Collider2D col = OverlapBuffer[i];
                if (col == null || col == hitCollider) continue;

                if (TryHandleHitboxOrProjectileInteraction(col))
                {
                    if (isCancelled) return;
                }
            }

            if (isCancelled) return;

            // 2순위: Hurtbox 타격 스캔
            for (int i = 0; i < OverlapBuffer.Count; i++)
            {
                Collider2D col = OverlapBuffer[i];
                if (col == null || col == hitCollider) continue;

                TryHandleHurtboxInteraction(col);
                if (isCancelled || !isActiveAndEnabled) return;
            }
        }

        private bool TryResolveOverlappingClashFirst()
        {
            if (hitCollider == null) return false;

            OverlapBuffer.Clear();
            hitCollider.Overlap(ContactFilter2D.noFilter, OverlapBuffer);
            for (int i = 0; i < OverlapBuffer.Count; i++)
            {
                Collider2D col = OverlapBuffer[i];
                if (col == null || col == hitCollider) continue;

                Hitbox otherHitbox = col.GetComponent<Hitbox>();
                if (otherHitbox != null &&
                    otherHitbox != this &&
                    otherHitbox.isActiveAndEnabled &&
                    !otherHitbox.isCancelled &&
                    otherHitbox.Owner != ownerType &&
                    otherHitbox.Type == AttackType.Melee)
                {
                    if (ShouldBreakNormalEnemySwing(otherHitbox))
                    {
                        otherHitbox.CancelAttack();
                        SpawnSparkEffect(col.ClosestPoint(transform.position), new Color(1f, 0.25f, 0.2f, 1f), 0.7f);
                        continue;
                    }
                    if (otherHitbox.ShouldBreakNormalEnemySwing(this))
                    {
                        CancelAttack();
                        return true;
                    }
                    ExecuteClash(otherHitbox);
                    return true;
                }
            }

            return false;
        }

        private bool TryHandleHitboxOrProjectileInteraction(Collider2D other)
        {
            // A) Player Melee가 Enemy Projectile을 타격 -> Deflect()
            if (ownerType == OwnerType.Player && attackType == AttackType.Melee)
            {
                Projectile proj = other.GetComponent<Projectile>();
                if (proj == null)
                {
                    proj = other.GetComponentInParent<Projectile>();
                }

                if (proj != null && proj.Owner == OwnerType.Enemy)
                {
                    Vector2 reflectedDir = -proj.Direction;
                    if (reflectedDir.sqrMagnitude < 0.001f)
                    {
                        reflectedDir = ((Vector2)proj.transform.position - (Vector2)OwnerRoot.position).normalized;
                    }

                    bool overloaded = IsOwnerOverloaded();
                    proj.Deflect(reflectedDir, overloaded);
                    Color sparkColor = overloaded
                        ? Color.Lerp(GetOwnerAccentColor(new Color(0.2f, 1f, 1f, 1f)), Color.white, 0.3f)
                        : new Color(0.2f, 1f, 1f, 1f);
                    SpawnSparkEffect(proj.transform.position, sparkColor, overloaded ? 0.72f : 0.55f);

                    if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.05f, 0.05f);
                    if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.18f, 0.1f);

                    Debug.Log("[Combat] DEFLECT! 적 탄환을 반사했습니다.");
                    return true;
                }
            }

            // B) Melee Hitbox끼리 충돌 -> 양측 공격 즉시 캔슬 및 Clash 호출
            Hitbox otherHitbox = other.GetComponent<Hitbox>();
            if (otherHitbox != null &&
                otherHitbox != this &&
                otherHitbox.isActiveAndEnabled &&
                !otherHitbox.isCancelled &&
                otherHitbox.Owner != ownerType &&
                attackType == AttackType.Melee &&
                otherHitbox.Type == AttackType.Melee)
            {
                if (ShouldBreakNormalEnemySwing(otherHitbox))
                {
                    otherHitbox.CancelAttack();
                    SpawnSparkEffect(other.ClosestPoint(transform.position), new Color(1f, 0.25f, 0.2f, 1f), 0.7f);
                    return false;
                }
                if (otherHitbox.ShouldBreakNormalEnemySwing(this))
                {
                    CancelAttack();
                    return true;
                }
                ExecuteClash(otherHitbox);
                return true;
            }

            return false;
        }

        private void ExecuteClash(Hitbox otherHitbox)
        {
            Vector2 clashPoint = ((Vector2)transform.position + (Vector2)otherHitbox.transform.position) * 0.5f;

            // 양측 공격 즉시 캔슬 (중복 판정 차단)
            CancelAttack();
            otherHitbox.CancelAttack();

            SpawnSparkEffect(clashPoint, new Color(1f, 0.92f, 0.2f, 1f), 0.75f);

            if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.08f, 0.02f);
            if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.3f, 0.14f);

            Debug.Log("[Combat] CLASH! 근접 공격 상쇄 발생 (상호 넉백 + 적 큰 그로기 / 플레이어 소경직)");

            OnClash?.Invoke(otherHitbox, clashPoint);
            otherHitbox.NotifyClashFromPeer(this, clashPoint);
        }

        private void NotifyClashFromPeer(Hitbox peer, Vector2 clashPoint)
        {
            OnClash?.Invoke(peer, clashPoint);
        }

        private void TryHandleHurtboxInteraction(Collider2D other)
        {
            Hurtbox hurtbox = other.GetComponent<Hurtbox>();
            if (hurtbox == null || hurtbox.Owner == ownerType || hurtbox.IsDead)
            {
                return;
            }

            if (hurtbox.Damageable != null && hitTargets.Contains(hurtbox.Damageable))
            {
                return;
            }

            Vector2 hitDir;
            if (attachedProjectile != null && attachedProjectile.Direction.sqrMagnitude > 0.001f)
            {
                hitDir = attachedProjectile.Direction.normalized;
            }
            else
            {
                Vector2 delta = (Vector2)hurtbox.transform.position - (Vector2)OwnerRoot.position;
                if (Mathf.Abs(delta.x) < 0.08f)
                {
                    float boxOffsetX = transform.position.x - OwnerRoot.position.x;
                    delta.x = Mathf.Abs(boxOffsetX) >= 0.01f ? Mathf.Sign(boxOffsetX) : 1f;
                }
                hitDir = new Vector2(Mathf.Sign(delta.x), 0.2f).normalized;
            }

            HitInfo info = new HitInfo
            {
                Attacker = ownerType,
                AttackType = attackType,
                HitDirection = hitDir,
                KnockbackForce = knockbackForce,
                HitPoint = other.ClosestPoint(transform.position),
                IgnoresGuard = IsOwnerOverloaded() || (attachedProjectile != null && attachedProjectile.IgnoresGuard)
            };

            if (hurtbox.Damageable != null)
            {
                hitTargets.Add(hurtbox.Damageable);
            }

            if (hurtbox.TakeHit(info))
            {
                if (ownerType == OwnerType.Player && hurtbox.Owner == OwnerType.Enemy)
                {
                    if (IsOwnerOverloaded())
                    {
                        Color accent = GetOwnerAccentColor(new Color(0.2f, 1f, 1f, 1f));
                        SpawnSparkEffect(info.HitPoint, Color.Lerp(accent, Color.white, 0.3f), 0.72f, 0.14f);
                    }
                    if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.04f, 0.05f);
                    if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.12f, 0.08f);
                }

                OnHitConfirmed?.Invoke(hurtbox);
            }
        }

        private static readonly System.Collections.Generic.List<TransientSparkVfx> s_SparkPool = new System.Collections.Generic.List<TransientSparkVfx>(16);

        public static void SpawnSparkEffect(Vector2 position, Color color, float maxScale = 0.6f, float duration = 0.16f)
        {
            if (!Application.isPlaying) return;

            TransientSparkVfx sparkVfx = null;
            for (int i = 0; i < s_SparkPool.Count; i++)
            {
                if (s_SparkPool[i] != null && !s_SparkPool[i].gameObject.activeSelf)
                {
                    sparkVfx = s_SparkPool[i];
                    break;
                }
            }

            if (sparkVfx == null)
            {
                GameObject spark = new GameObject("CombatSpark_VFX");
                MeshFilter mf = spark.AddComponent<MeshFilter>();
                mf.sharedMesh = GetOrCreateQuadMesh();

                MeshRenderer mr = spark.AddComponent<MeshRenderer>();
                if (sharedSparkMaterial == null)
                {
                    Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
                    if (sh == null) sh = Shader.Find("Sprites/Default");
                    if (sh != null) sharedSparkMaterial = new Material(sh);
                }
                if (sharedSparkMaterial != null) mr.sharedMaterial = sharedSparkMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

                sparkVfx = spark.AddComponent<TransientSparkVfx>();
                sparkVfx.CachedRenderer = mr;
                s_SparkPool.Add(sparkVfx);
            }

            sparkVfx.transform.position = new Vector3(position.x, position.y, -0.2f);
            sparkVfx.transform.rotation = Quaternion.Euler(0f, 0f, 45f);
            sparkVfx.transform.localScale = Vector3.one * (maxScale * 0.4f);

            MeshRenderer sparkMr = sparkVfx.CachedRenderer;
            if (sparkMr != null)
            {
                MaterialPropertyBlock block = sparkVfx.PropertyBlock;
                block.SetColor("_BaseColor", color);
                block.SetColor("_Color", color);
                sparkMr.SetPropertyBlock(block);
            }

            sparkVfx.gameObject.SetActive(true);
            sparkVfx.Init(maxScale, duration);
        }
    }

    public class TransientSparkVfx : MonoBehaviour
    {
        private static readonly System.Collections.Generic.List<TransientSparkVfx> s_AllSparks = new System.Collections.Generic.List<TransientSparkVfx>(16);

        public static void DespawnAll()
        {
            for (int i = 0; i < s_AllSparks.Count; i++)
            {
                if (s_AllSparks[i] != null && s_AllSparks[i].gameObject.activeSelf)
                {
                    s_AllSparks[i].gameObject.SetActive(false);
                }
            }
        }

        private float targetScale = 0.6f;
        private float duration = 0.16f;
        private float elapsed;
        private MaterialPropertyBlock propBlock;
        public MeshRenderer CachedRenderer { get; set; }
        public MaterialPropertyBlock PropertyBlock => propBlock ?? (propBlock = new MaterialPropertyBlock());

        private void Awake()
        {
            if (!s_AllSparks.Contains(this)) s_AllSparks.Add(this);
        }

        private void OnDestroy()
        {
            s_AllSparks.Remove(this);
        }

        public void Init(float scale, float life)
        {
            targetScale = scale;
            duration = Mathf.Max(0.05f, life);
            elapsed = 0f;
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float curScale = Mathf.Lerp(targetScale * 0.35f, targetScale, t) * (1f - t * 0.5f);
            transform.localScale = new Vector3(curScale, curScale, 1f);
            transform.Rotate(0f, 0f, 360f * Time.deltaTime);

            if (elapsed >= duration)
            {
                gameObject.SetActive(false);
            }
        }
    }
}
