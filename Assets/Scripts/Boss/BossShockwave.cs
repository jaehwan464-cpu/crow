using System.Collections.Generic;
using UnityEngine;
using CROW.Combat;
using CROW.Player;

namespace CROW.Boss
{
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public class BossShockwave : MonoBehaviour
    {
        private static readonly List<BossShockwave> s_ActiveShockwaves = new List<BossShockwave>(16);
        private static Material s_SharedShockwaveMaterial;

        [Header("Shockwave Settings")]
        public float speed = 14.5f;
        public float lifetime = 1.2f;
        public float knockbackForce = 2.0f;
        public int damage = 1;
        public SpriteRenderer shockwaveRenderer;
        public Sprite[] shockwaveFrames;
        public float animFps = 16f;

        private Rigidbody2D rb;
        private BoxCollider2D boxCollider;
        private float moveDirX = 1f;
        private float lifeTimer;
        private float animTimer;
        private int animFrameIndex;
        private bool hasHitPlayer;
        private int groundLayer = -1;
        private int playerLayer = -1;

        public static BossShockwave Spawn(BossShockwave prefab, Vector2 position, float directionX, float customSpeed = 6.0f, float customLifetime = 1.0f)
        {
            BossShockwave wave = null;
            if (prefab != null)
            {
                wave = Instantiate(prefab, position, Quaternion.identity);
            }
            else
            {
                GameObject go = new GameObject("Boss_Shockwave_Runtime");
                go.transform.position = position;
                Rigidbody2D r = go.AddComponent<Rigidbody2D>();
                r.bodyType = RigidbodyType2D.Kinematic;
                r.gravityScale = 0f;
                BoxCollider2D col = go.AddComponent<BoxCollider2D>();
                col.size = new Vector2(1.15f, 1.65f);
                col.offset = new Vector2(0f, 0.825f);
                col.isTrigger = true;
                wave = go.AddComponent<BossShockwave>();
            }

            wave.Initialize(directionX, customSpeed, customLifetime);
            return wave;
        }

        public static void DespawnAll()
        {
            for (int i = s_ActiveShockwaves.Count - 1; i >= 0; i--)
            {
                if (i >= s_ActiveShockwaves.Count) continue;
                BossShockwave wave = s_ActiveShockwaves[i];
                if (wave != null)
                {
                    wave.gameObject.SetActive(false);
                    Destroy(wave.gameObject);
                }
            }
            s_ActiveShockwaves.Clear();
        }

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            boxCollider = GetComponent<BoxCollider2D>();

            if (rb != null)
            {
                rb.bodyType = RigidbodyType2D.Dynamic;
                rb.gravityScale = 0f;
                rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
                rb.constraints = RigidbodyConstraints2D.FreezeRotation;
                rb.sleepMode = RigidbodySleepMode2D.NeverSleep;
            }

            if (boxCollider != null)
            {
                boxCollider.isTrigger = true;
            }

            groundLayer = LayerMask.NameToLayer("Ground");
            playerLayer = LayerMask.NameToLayer("Player");
            lifeTimer = lifetime;

            EnsureVisuals();
        }

        private void OnEnable()
        {
            if (!s_ActiveShockwaves.Contains(this))
            {
                s_ActiveShockwaves.Add(this);
            }
            lifeTimer = lifetime;
            hasHitPlayer = false;
        }

        private void OnDisable()
        {
            s_ActiveShockwaves.Remove(this);
        }

        private void OnDestroy()
        {
            s_ActiveShockwaves.Remove(this);
        }

        public void Initialize(float directionX, float customSpeed = 6.0f, float customLifetime = 1.0f)
        {
            EnsureVisuals();
            moveDirX = directionX >= 0f ? 1f : -1f;
            speed = customSpeed > 0f ? customSpeed : 6.0f;
            lifetime = customLifetime > 0f ? customLifetime : 1.0f;
            lifeTimer = lifetime;
            hasHitPlayer = false;

            Vector3 scale = transform.localScale;
            scale.x = Mathf.Abs(scale.x) * moveDirX;
            transform.localScale = scale;

            if (rb != null)
            {
                rb.linearVelocity = new Vector2(moveDirX * speed, 0f);
            }
        }

        private void FixedUpdate()
        {
            if (rb != null)
            {
                rb.linearVelocity = new Vector2(moveDirX * speed, 0f);
            }
            else
            {
                transform.position += new Vector3(moveDirX * speed * Time.fixedDeltaTime, 0f, 0f);
            }
        }

        private void Update()
        {
            lifeTimer -= Time.deltaTime;
            if (lifeTimer <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            if (shockwaveRenderer != null && shockwaveFrames != null && shockwaveFrames.Length > 0)
            {
                animTimer += Time.deltaTime;
                float frameDur = 1f / Mathf.Max(1f, animFps);
                if (animTimer >= frameDur)
                {
                    animTimer -= frameDur;
                    animFrameIndex = (animFrameIndex + 1) % shockwaveFrames.Length;
                    shockwaveRenderer.sprite = shockwaveFrames[animFrameIndex];
                }
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            TryProcessCollision(other);
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            TryProcessCollision(other);
        }

        private void TryProcessCollision(Collider2D other)
        {
            if (other == null) return;

            // 수직 벽면(Ground 레이어, 일방통행 발판 제외) 충돌 시 소멸
            if (!other.isTrigger && groundLayer != -1 && other.gameObject.layer == groundLayer && !other.usedByEffector)
            {
                Bounds b = other.bounds;
                // 바닥 타일(상단이 충격파 하단 부근)은 무시하고, 벽면(높이가 충격파 중심 이상)만 충돌 처리
                if (b.max.y > transform.position.y + 0.25f && b.size.y > 1.2f)
                {
                    Hitbox.SpawnSparkEffect((Vector2)transform.position + Vector2.up * 0.8f, new Color(0.3f, 0.85f, 1f, 1f), 0.95f, 0.16f);
                    Destroy(gameObject);
                    return;
                }
            }

            if (hasHitPlayer) return;

            // Player 레이어 또는 PlayerHealth/PlayerMovement 충돌 판정
            bool isPlayerObj = (playerLayer != -1 && other.gameObject.layer == playerLayer) || other.CompareTag("Player");
            PlayerHealth pHealth = other.GetComponentInParent<PlayerHealth>();
            if (!isPlayerObj && pHealth == null) return;

            if (pHealth == null && other.transform.root != null)
            {
                pHealth = other.transform.root.GetComponentInChildren<PlayerHealth>();
            }

            if (pHealth == null || pHealth.IsDead) return;

            PlayerDodge pDodge = pHealth.GetComponent<PlayerDodge>();
            if (pDodge != null && pDodge.IsDodging) return;

            if (pHealth.IsInvulnerable) return;

            hasHitPlayer = true;

            // PlayerHealth.TakeDamage(1) 호출 (hitDirection = 충격파 진행 방향으로 전달)
            pHealth.TakeDamage(damage, new Vector2(moveDirX, 0f));

            // 명세서 요구사항: 넉백 2.0f 정확히 부여 (사망 시 DeathRoutine 관성 유지)
            KnockbackReceiver kb = pHealth.GetComponent<KnockbackReceiver>();
            if (kb != null && !pHealth.IsDead)
            {
                kb.ApplyKnockback(new Vector2(moveDirX, 0.25f), knockbackForce, 0.2f);
            }

            Hitbox.SpawnSparkEffect((Vector2)pHealth.transform.position + Vector2.up * 0.5f, new Color(0.25f, 0.9f, 1f, 1f), 0.75f, 0.16f);
        }

        private void EnsureVisuals()
        {
            if (shockwaveRenderer == null)
            {
                shockwaveRenderer = GetComponentInChildren<SpriteRenderer>();
            }
            if (shockwaveRenderer != null && shockwaveFrames != null && shockwaveFrames.Length > 0)
            {
                shockwaveRenderer.enabled = true;
                shockwaveRenderer.color = Color.white;
                animFrameIndex = 0;
                animTimer = 0f;
                shockwaveRenderer.sprite = shockwaveFrames[0];
                return;
            }

            if (GetComponentInChildren<Renderer>() != null) return;

            GameObject waveVis = GameObject.CreatePrimitive(PrimitiveType.Quad);
            waveVis.name = "ShockwaveVisual";
            Collider col3D = waveVis.GetComponent<Collider>();
            if (col3D != null)
            {
                if (Application.isPlaying) Destroy(col3D);
                else DestroyImmediate(col3D);
            }

            waveVis.transform.SetParent(transform, false);
            waveVis.transform.localPosition = new Vector3(0f, 0.825f, -0.1f);
            waveVis.transform.localScale = new Vector3(1.15f, 1.65f, 1f);

            MeshRenderer mr = waveVis.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                if (s_SharedShockwaveMaterial == null)
                {
                    s_SharedShockwaveMaterial = new Material(sh != null ? sh : Shader.Find("Hidden/Internal-Colored"));
                    Color c = new Color(0.2f, 0.88f, 1f, 0.9f);
                    s_SharedShockwaveMaterial.color = c;
                    if (s_SharedShockwaveMaterial.HasProperty("_BaseColor")) s_SharedShockwaveMaterial.SetColor("_BaseColor", c);
                }
                mr.sharedMaterial = s_SharedShockwaveMaterial;
                mr.sortingOrder = 28;
            }
        }
    }
}
