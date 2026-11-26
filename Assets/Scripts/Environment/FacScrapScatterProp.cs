using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;

namespace CROW.Environment
{
    /// <summary>
    /// 바닥 폐문짝·타이어 소품 (칼질/돌진베기 스침 시 고철 도트 파편 비산):
    /// 시야를 가리지 않는 저상 소품으로 타격 시 파편이 튀며 타격감을 증폭합니다.
    /// </summary>
    public class FacScrapScatterProp : MonoBehaviour
    {
        private float cooldownTimer;
        private CROW.Player.PlayerMovement playerMovement;
        private static Texture2D s_ScrapTex;
        private static Sprite s_ScrapSprite;

        private void Update()
        {
            if (cooldownTimer > 0f)
            {
                cooldownTimer -= Time.deltaTime;
                return;
            }

            if (playerMovement == null)
            {
                playerMovement = UnityEngine.Object.FindFirstObjectByType<CROW.Player.PlayerMovement>();
            }
            if (playerMovement != null && playerMovement.IsDashing)
            {
                Vector2 d = (Vector2)playerMovement.transform.position - (Vector2)transform.position;
                if (Mathf.Abs(d.x) <= 1.55f && Mathf.Abs(d.y) <= 1.25f)
                {
                    ScatterScrap(d.x >= 0f ? Vector2.right : Vector2.left);
                }
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (cooldownTimer > 0f || other == null) return;
            var hb = other.GetComponent<Hitbox>();
            if (hb == null) hb = other.GetComponentInParent<Hitbox>();
            if (hb != null)
            {
                float dirX = transform.position.x >= hb.transform.position.x ? 1f : -1f;
                ScatterScrap(new Vector2(dirX, 0.25f));
            }
        }

        public void ScatterScrap(Vector2 hitDir)
        {
            if (cooldownTimer > 0f) return;
            cooldownTimer = 0.85f;

            if (!Application.isPlaying) return;

            EnsureScrapSprite();
            Vector3 origin = transform.position + new Vector3(0f, 0.45f, 0f);
            Hitbox.SpawnSparkEffect(origin, new Color(0.95f, 0.72f, 0.35f, 1f), 0.52f, 0.14f);

            Color[] palette =
            {
                new Color(0.56f, 0.35f, 0.22f, 1f),
                new Color(0.36f, 0.40f, 0.46f, 1f),
                new Color(0.22f, 0.24f, 0.28f, 1f),
                new Color(0.82f, 0.64f, 0.28f, 1f)
            };

            float baseDirX = Mathf.Abs(hitDir.x) > 0.05f ? Mathf.Sign(hitDir.x) : 1f;
            for (int i = 0; i < 8; i++)
            {
                GameObject shard = new GameObject("FacScrapShard");
                shard.transform.position = origin + new Vector3(UnityEngine.Random.Range(-0.55f, 0.55f), UnityEngine.Random.Range(-0.15f, 0.35f), 0f);
                shard.transform.localScale = new Vector3(UnityEngine.Random.Range(1.0f, 2.2f), UnityEngine.Random.Range(0.7f, 1.5f), 1f);
                var sr = shard.AddComponent<SpriteRenderer>();
                sr.sprite = s_ScrapSprite;
                sr.color = palette[i % palette.Length];
                sr.sortingOrder = 14;

                var particle = shard.AddComponent<SlumDebrisParticle>();
                Vector2 vel = new Vector2(
                    baseDirX * UnityEngine.Random.Range(2.2f, 6.8f) + UnityEngine.Random.Range(-1.4f, 1.4f),
                    UnityEngine.Random.Range(2.8f, 6.4f));
                particle.Initialize(vel, UnityEngine.Random.Range(-520f, 520f), UnityEngine.Random.Range(0.35f, 0.60f));
            }
        }

        private static void EnsureScrapSprite()
        {
            if (s_ScrapSprite != null) return;
            s_ScrapTex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            Color32 w = new Color32(255, 255, 255, 255);
            s_ScrapTex.SetPixels32(new[] { w, w, w, w });
            s_ScrapTex.Apply();
            s_ScrapSprite = Sprite.Create(s_ScrapTex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 16f);
        }
    }
}
