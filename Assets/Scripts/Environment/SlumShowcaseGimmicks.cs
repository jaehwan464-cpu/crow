using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;

namespace CROW.Environment
{
    /// <summary>
    /// 부식된 함석 바리케이드 & 판자벽 (Breakable):
    /// 돌진베기 또는 근접 베기로 타격 시 녹슨 파편과 모래먼지가 흩어지며 잔해 스프라이트로 전환됩니다.
    /// 파괴 전에는 적 투사체(Projectile)를 막아 엄폐물 역할을 합니다.
    /// </summary>
    public class SlumBreakableBarricade : MonoBehaviour, IDamageable
    {
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Sprite intactSprite;
        [SerializeField] private Sprite debrisSprite;
        [SerializeField] private Collider2D hurtTrigger;
        [SerializeField] private int bulletHitsToBreak = 3;

        private bool isBroken;
        private int bulletHitsTaken;
        private static Texture2D s_PixelTex;
        private static Sprite s_PixelSprite;

        public OwnerType Owner => OwnerType.Enemy;
        public bool IsDead => isBroken;

        public void Configure(SpriteRenderer sr, Sprite intact, Sprite debris, Collider2D trigger)
        {
            spriteRenderer = sr;
            intactSprite = intact;
            debrisSprite = debris;
            hurtTrigger = trigger;
        }

        private void Awake()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            if (hurtTrigger == null) hurtTrigger = GetComponent<Collider2D>();
        }

        public void TakeDamage(HitInfo hitInfo)
        {
            if (isBroken) return;
            BreakBarricade(hitInfo.HitDirection.sqrMagnitude > 0.01f ? hitInfo.HitDirection.normalized : Vector2.right);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (isBroken || other == null) return;
            Projectile proj = other.GetComponent<Projectile>();
            if (proj == null) proj = other.GetComponentInParent<Projectile>();
            if (proj != null && proj.gameObject.activeInHierarchy)
            {
                bulletHitsTaken++;
                Hitbox.SpawnSparkEffect(other.ClosestPoint(transform.position), new Color(0.85f, 0.72f, 0.52f, 1f), 0.42f, 0.12f);
                proj.gameObject.SetActive(false);
                if (bulletHitsTaken >= bulletHitsToBreak)
                {
                    BreakBarricade(Vector2.right);
                }
            }
        }

        public void BreakBarricade(Vector2 hitDir)
        {
            if (isBroken) return;
            isBroken = true;

            if (spriteRenderer != null && debrisSprite != null)
            {
                spriteRenderer.sprite = debrisSprite;
            }
            if (hurtTrigger != null)
            {
                hurtTrigger.enabled = false;
            }

            if (Application.isPlaying)
            {
                CROW.Audio.SfxManager.PlayAtWorldPos(CROW.Audio.SfxId.WoodMetalBreak, transform.position, 24f, 0.94f, 0.95f, 1.06f, 0.05f, respectSlowMoPitch: true);
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.Shake(0.14f, 0.10f);
                }
                SpawnDebrisBurst(transform.position + new Vector3(0f, 0.9f, 0f), hitDir);
            }
        }

        private static void EnsurePixelSprite()
        {
            if (s_PixelSprite != null) return;
            s_PixelTex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            Color32 w = new Color32(255, 255, 255, 255);
            s_PixelTex.SetPixels32(new[] { w, w, w, w });
            s_PixelTex.Apply();
            s_PixelSprite = Sprite.Create(s_PixelTex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 16f);
        }

        private static void SpawnDebrisBurst(Vector3 center, Vector2 hitDir)
        {
            EnsurePixelSprite();
            GameObject burstObj = new GameObject("BarricadeDebrisBurst");
            burstObj.transform.position = center;
            ParticleSystem ps = burstObj.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 6.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
            main.gravityModifier = 1.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 32;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.48f, 0.31f, 0.20f, 1f),
                new Color(0.78f, 0.66f, 0.48f, 0.9f));

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.6f, 1.2f, 0.1f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(hitDir.x * 1.5f - 1.0f, hitDir.x * 3.5f + 1.0f);
            vel.y = new ParticleSystem.MinMaxCurve(0.8f, 2.8f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var psr = burstObj.GetComponent<ParticleSystemRenderer>();
            psr.sortingOrder = 15;
            Shader sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh != null)
            {
                Material mat = new Material(sh);
                mat.mainTexture = s_PixelTex;
                psr.material = mat;
            }
            Object.Destroy(burstObj, 1.2f);
        }
    }
}
