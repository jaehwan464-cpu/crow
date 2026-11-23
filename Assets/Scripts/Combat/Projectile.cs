using UnityEngine;



namespace CROW.Combat

{

    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D), typeof(Hitbox))]

    public class Projectile : MonoBehaviour

    {
        public enum BulletVisualStyle
        {
            Pistol = 0,
            SMG = 1,
            BossLaserBolt = 2,
            BossBerserkOverdrive = 3
        }

        [Header("Projectile Settings")]

        [SerializeField] private float speed = 9f;

        [SerializeField] private float maxLifetime = 5f;

        [SerializeField] private Color enemyColor = new Color(1f, 0.2f, 0.2f, 1f);

        [SerializeField] private Color deflectedColor = new Color(0f, 1f, 1f, 1f);



        [Header("Visual References")]

        [SerializeField] private MeshRenderer visualRenderer;

        [SerializeField] private TrailRenderer trailRenderer;

        [SerializeField] private SpriteRenderer spriteRenderer;

        [SerializeField] private float spriteAnimFps = 18f;

        [SerializeField] private Sprite[] pistolEnemyFrames;
        [SerializeField] private Sprite[] pistolDeflectedFrames;
        [SerializeField] private Sprite[] smgEnemyFrames;
        [SerializeField] private Sprite[] smgDeflectedFrames;
        [SerializeField] private Sprite[] laserEnemyFrames;
        [SerializeField] private Sprite[] laserDeflectedFrames;
        [SerializeField] private Sprite[] berserkEnemyFrames;
        [SerializeField] private Sprite[] berserkDeflectedFrames;

        private BulletVisualStyle currentVisualStyle = BulletVisualStyle.Pistol;
        private float animTimer;
        private int animFrameIndex;



        private Rigidbody2D rb;

        private Collider2D projCollider;

        private Hitbox hitbox;

        private MaterialPropertyBlock propBlock;

        private Vector2 direction = Vector2.left;

        private float lifetimeTimer;

        private int groundLayerIndex = -1;

        private bool deflectedWithOverload;



        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");

        private static readonly int LegacyColorProp = Shader.PropertyToID("_Color");

        private static readonly System.Collections.Generic.List<Projectile> s_ActiveProjectiles = new System.Collections.Generic.List<Projectile>(32);
        private static readonly System.Collections.Generic.List<Projectile> s_Pool = new System.Collections.Generic.List<Projectile>(32);

        public static Projectile Spawn(Projectile prefab, Vector2 position, Vector2 moveDir, OwnerType initialOwner, float customSpeed = -1f, Transform shooterRoot = null, BulletVisualStyle? styleOverride = null, float scaleMultiplier = 1f)
        {
            Projectile proj = null;
            for (int i = 0; i < s_Pool.Count; i++)
            {
                if (s_Pool[i] != null && !s_Pool[i].gameObject.activeSelf)
                {
                    proj = s_Pool[i];
                    break;
                }
            }

            if (proj == null)
            {
                proj = prefab != null ? Instantiate(prefab) : null;
                if (proj != null)
                {
                    s_Pool.Add(proj);
                }
            }

            if (proj != null)
            {
                proj.transform.position = position;
                proj.gameObject.SetActive(true);
                if (proj.trailRenderer != null) proj.trailRenderer.Clear();
                proj.Initialize(moveDir, initialOwner, customSpeed, shooterRoot, styleOverride, scaleMultiplier);
                if (!s_ActiveProjectiles.Contains(proj)) s_ActiveProjectiles.Add(proj);
            }

            return proj;
        }

        public static void DespawnAll()
        {
            for (int i = s_ActiveProjectiles.Count - 1; i >= 0; i--)
            {
                Projectile p = s_ActiveProjectiles[i];
                if (p == null)
                {
                    s_ActiveProjectiles.RemoveAt(i);
                    continue;
                }
                if (p.gameObject.activeSelf)
                {
                    p.Despawn();
                }
            }
            for (int i = s_Pool.Count - 1; i >= 0; i--)
            {
                Projectile p = s_Pool[i];
                if (p == null)
                {
                    s_Pool.RemoveAt(i);
                    continue;
                }
                if (p.gameObject.activeSelf)
                {
                    p.Despawn();
                }
            }
            // Fallback for any Projectile spawned outside pools
            Projectile[] sceneProjectiles = Object.FindObjectsByType<Projectile>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < sceneProjectiles.Length; i++)
            {
                if (sceneProjectiles[i] != null && sceneProjectiles[i].gameObject.activeSelf)
                {
                    sceneProjectiles[i].Despawn();
                }
            }
            s_ActiveProjectiles.Clear();
        }

        public void Despawn()
        {
            s_ActiveProjectiles.Remove(this);
            if (trailRenderer != null) trailRenderer.Clear();
            if (rb != null) rb.linearVelocity = Vector2.zero;
            gameObject.SetActive(false);
        }



        public OwnerType Owner => hitbox != null ? hitbox.Owner : OwnerType.Enemy;

        public Vector2 Direction => direction;

        public bool IgnoresGuard => deflectedWithOverload;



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

            if (spriteRenderer == null)
            {
                Transform childSpr = transform.Find("BulletSprite");
                if (childSpr != null) spriteRenderer = childSpr.GetComponent<SpriteRenderer>();
                if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }



            lifetimeTimer = maxLifetime;

            if (!s_Pool.Contains(this))
            {
                s_Pool.Add(this);
            }
        }

        private void OnEnable()
        {
            if (!s_Pool.Contains(this))
            {
                s_Pool.Add(this);
            }
            if (!s_ActiveProjectiles.Contains(this))
            {
                s_ActiveProjectiles.Add(this);
            }

            if (hitbox != null)
            {
                hitbox.OnHitConfirmed -= HandleHitConfirmed;
                hitbox.OnHitConfirmed += HandleHitConfirmed;
            }
        }

        private void OnDisable()
        {
            s_ActiveProjectiles.Remove(this);

            if (hitbox != null)
            {
                hitbox.OnHitConfirmed -= HandleHitConfirmed;
            }
        }

        private void OnDestroy()
        {
            s_ActiveProjectiles.Remove(this);
            s_Pool.Remove(this);
        }



        public void Initialize(Vector2 moveDir, OwnerType initialOwner, float customSpeed = -1f, Transform shooterRoot = null, BulletVisualStyle? styleOverride = null, float scaleMultiplier = 1f)

        {
            float clampedScale = Mathf.Max(0.1f, scaleMultiplier);
            transform.localScale = new Vector3(clampedScale, clampedScale, 1f);

            if (customSpeed > 0f)

            {

                speed = customSpeed;

            }



            direction = moveDir.sqrMagnitude > 0.0001f ? moveDir.normalized : Vector2.left;

            lifetimeTimer = maxLifetime;

            deflectedWithOverload = false;

            if (styleOverride.HasValue)
            {
                currentVisualStyle = styleOverride.Value;
            }
            else if (shooterRoot != null)
            {
                if (shooterRoot.GetComponent<CROW.Enemy.EnemySMG>() != null ||
                    shooterRoot.GetComponent<CROW.Boss.BossSecurityRobot>() != null)
                {
                    currentVisualStyle = BulletVisualStyle.SMG;
                }
                else
                {
                    currentVisualStyle = BulletVisualStyle.Pistol;
                }
            }
            else
            {
                currentVisualStyle = BulletVisualStyle.Pistol;
            }

            animTimer = 0f;
            animFrameIndex = 0;



            if (hitbox != null)

            {

                hitbox.Configure(initialOwner, AttackType.Projectile, hitbox.KnockbackForce, shooterRoot != null ? shooterRoot : transform);

                hitbox.ResetHitRegistry();

            }



            ApplyVelocityAndRotation();

            ApplyVisualColor(initialOwner == OwnerType.Enemy ? enemyColor : deflectedColor);
            RefreshBulletSpriteFrame();

        }



        public void Deflect()

        {

            Deflect(-direction, false);

        }



        public void Deflect(Vector2 newDir, bool ignoresGuard = false)

        {

            if (Owner == OwnerType.Player)

            {

                return;

            }



            deflectedWithOverload = ignoresGuard;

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
            RefreshBulletSpriteFrame();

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

                Despawn();
                return;

            }

            Sprite[] activeFrames = GetActiveSpriteFrames();
            if (spriteRenderer != null && activeFrames != null && activeFrames.Length > 0)
            {
                animTimer += Time.deltaTime;
                float frameDur = 1f / Mathf.Max(1f, spriteAnimFps);
                if (animTimer >= frameDur)
                {
                    animTimer -= frameDur;
                    animFrameIndex = (animFrameIndex + 1) % activeFrames.Length;
                    spriteRenderer.sprite = activeFrames[animFrameIndex];
                }
            }

        }

        private Sprite[] GetActiveSpriteFrames()
        {
            bool deflected = (Owner == OwnerType.Player);
            switch (currentVisualStyle)
            {
                case BulletVisualStyle.SMG:
                    return deflected ? smgDeflectedFrames : smgEnemyFrames;
                case BulletVisualStyle.BossLaserBolt:
                    return deflected ? laserDeflectedFrames : laserEnemyFrames;
                case BulletVisualStyle.BossBerserkOverdrive:
                    return deflected ? berserkDeflectedFrames : berserkEnemyFrames;
                case BulletVisualStyle.Pistol:
                default:
                    return deflected ? pistolDeflectedFrames : pistolEnemyFrames;
            }
        }

        private void RefreshBulletSpriteFrame()
        {
            Sprite[] activeFrames = GetActiveSpriteFrames();
            if (spriteRenderer != null && activeFrames != null && activeFrames.Length > 0)
            {
                if (visualRenderer != null) visualRenderer.enabled = false;
                spriteRenderer.enabled = true;
                spriteRenderer.color = Color.white;
                animFrameIndex = Mathf.Clamp(animFrameIndex, 0, activeFrames.Length - 1);
                spriteRenderer.sprite = activeFrames[animFrameIndex];
            }
        }



        private void OnTriggerEnter2D(Collider2D other)

        {

            if (other == null || other.isTrigger || other.usedByEffector) return;



            if (groundLayerIndex != -1 && other.gameObject.layer == groundLayerIndex)

            {

                float sparkScale = Mathf.Abs(transform.localScale.x);
                Hitbox.SpawnSparkEffect(transform.position, Owner == OwnerType.Player ? deflectedColor : enemyColor, 0.35f * sparkScale, 0.12f);

                Despawn();

            }

        }



        private void HandleHitConfirmed(Hurtbox targetHurtbox)

        {

            float sparkScale = Mathf.Abs(transform.localScale.x);
            Hitbox.SpawnSparkEffect(transform.position, Owner == OwnerType.Player ? deflectedColor : enemyColor, 0.5f * sparkScale, 0.14f);

            Despawn();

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
                bool hasCustomSprite = (spriteRenderer != null && GetActiveSpriteFrames() != null && GetActiveSpriteFrames().Length > 0);

                trailRenderer.time = hasCustomSprite ? 0.06f : 0.18f;

                trailRenderer.startWidth = hasCustomSprite ? 0.06f : 0.22f;

                trailRenderer.endWidth = 0.0f;

                trailRenderer.emitting = true;



                Gradient grad = new Gradient();

                grad.SetKeys(

                    new GradientColorKey[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },

                    new GradientAlphaKey[] { new GradientAlphaKey(hasCustomSprite ? 0.45f : 0.9f, 0f), new GradientAlphaKey(0f, 1f) }

                );

                trailRenderer.colorGradient = grad;

            }

        }

    }

}

