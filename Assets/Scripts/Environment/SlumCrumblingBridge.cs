using System.Collections.Generic;
using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;
using CROW.Enemy;

namespace CROW.Environment
{
    public class SlumCrumblingBridge : MonoBehaviour, IDamageable, ISlumSectorResettable
    {
        [SerializeField] private int ownerSectorIndex = 0;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Sprite intactSprite;
        [SerializeField] private Sprite brokenSprite;
        [SerializeField] private BoxCollider2D bridgeCollider;
        [SerializeField] private float collapseDelay = 0.06f;

        private static readonly List<Collider2D> s_OverlapBuffer = new List<Collider2D>(16);

        private bool isTriggered;
        private bool isCollapsed;
        private float collapseTimer;
        private Vector3 initialLocalPos;
        private bool initialPosCached;
        private Transform playerTransform;
        private Rigidbody2D playerRb;

        public int OwnerSectorIndex => ownerSectorIndex;
        public bool IsCollapsed => isCollapsed;
        public OwnerType Owner => OwnerType.Enemy;
        public bool IsDead => isCollapsed;

        public void Configure(int sectorIdx, SpriteRenderer sr, Sprite intact, Sprite broken, BoxCollider2D col, float delay = 0.06f)
        {
            ownerSectorIndex = sectorIdx;
            spriteRenderer = sr;
            intactSprite = intact;
            brokenSprite = broken;
            bridgeCollider = col;
            collapseDelay = delay;
        }

        private void Awake()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            if (bridgeCollider == null) bridgeCollider = GetComponent<BoxCollider2D>();
            if (!initialPosCached)
            {
                initialLocalPos = transform.localPosition;
                initialPosCached = true;
            }
        }

        private void Update()
        {
            if (isCollapsed) return;

            if (!isTriggered)
            {
                if (playerTransform == null)
                {
                    GameObject pl = GameObject.Find("Player_CROW");
                    if (pl != null)
                    {
                        playerTransform = pl.transform;
                        playerRb = pl.GetComponent<Rigidbody2D>();
                    }
                }

                if (playerTransform != null && bridgeCollider != null && bridgeCollider.enabled)
                {
                    Bounds b = bridgeCollider.bounds;
                    Vector3 p = playerTransform.position;
                    bool onTopX = p.x >= b.min.x - 0.18f && p.x <= b.max.x + 0.18f;
                    bool onTopY = p.y >= b.max.y - 0.22f && p.y <= b.max.y + 0.30f;
                    bool notRisingFast = playerRb == null || playerRb.linearVelocity.y <= 1.2f;
                    if (onTopX && onTopY && notRisingFast)
                    {
                        TriggerCollapse();
                    }
                    else
                    {
                        // 넉백되어 날아온 적이 다리 위에 닿으면 즉시 붕괴
                        s_OverlapBuffer.Clear();
                        Physics2D.OverlapBox(
                            new Vector2(b.center.x, b.max.y + 0.45f),
                            new Vector2(b.size.x + 0.25f, 1.0f),
                            0f,
                            ContactFilter2D.noFilter,
                            s_OverlapBuffer);
                        for (int i = 0; i < s_OverlapBuffer.Count; i++)
                        {
                            var hitCol = s_OverlapBuffer[i];
                            var kb = hitCol != null ? hitCol.GetComponentInParent<KnockbackReceiver>() : null;
                            if (kb != null && kb.IsKnockedBack)
                            {
                                TriggerCollapse();
                                break;
                            }
                        }
                    }
                }
            }
            else
            {
                collapseTimer -= Time.deltaTime;
                if (initialPosCached)
                {
                    transform.localPosition = initialLocalPos + new Vector3(Random.Range(-0.05f, 0.05f), Random.Range(-0.03f, 0.03f), 0f);
                }
                if (collapseTimer <= 0f)
                {
                    CompleteCollapse();
                }
            }
        }

        public void TakeDamage(HitInfo hitInfo)
        {
            if (isCollapsed || hitInfo.Attacker == OwnerType.Enemy) return;
            TriggerCollapse();
            collapseTimer = 0f;
            CompleteCollapse();
        }

        public void TriggerCollapse()
        {
            if (isCollapsed || isTriggered) return;
            isTriggered = true;
            collapseTimer = collapseDelay;
        }

        private void CompleteCollapse()
        {
            isCollapsed = true;
            isTriggered = false;
            if (initialPosCached) transform.localPosition = initialLocalPos;
            Bounds b = bridgeCollider != null
                ? bridgeCollider.bounds
                : new Bounds(transform.position, new Vector3(3.8f, 0.3f, 0f));

            if (bridgeCollider != null) bridgeCollider.enabled = false;
            if (spriteRenderer != null && brokenSprite != null) spriteRenderer.sprite = brokenSprite;

            if (Application.isPlaying)
            {
                CROW.Audio.SfxManager.PlayAtWorldPos(CROW.Audio.SfxId.WoodMetalBreak, transform.position, 24f, 0.92f, 0.92f, 1.04f, 0.05f, respectSlowMoPitch: true);
                if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.12f, 0.10f);
                Hitbox.SpawnSparkEffect(transform.position, new Color(0.78f, 0.56f, 0.36f, 1f), 0.55f, 0.16f);

                // 다리 위에 서 있던 적도 함께 아래로 낙하·경직
                s_OverlapBuffer.Clear();
                Physics2D.OverlapBox(
                    new Vector2(b.center.x, b.max.y + 0.65f),
                    new Vector2(b.size.x + 0.4f, 1.4f),
                    0f,
                    ContactFilter2D.noFilter,
                    s_OverlapBuffer);
                for (int i = 0; i < s_OverlapBuffer.Count; i++)
                {
                    var hitCol = s_OverlapBuffer[i];
                    var enemy = hitCol != null ? hitCol.GetComponentInParent<EnemyBase>() : null;
                    if (enemy == null || enemy.IsDead || !enemy.gameObject.activeInHierarchy) continue;
                    var kb = enemy.CachedKnockbackReceiver != null ? enemy.CachedKnockbackReceiver : enemy.GetComponent<KnockbackReceiver>();
                    if (kb != null)
                    {
                        float dir = enemy.transform.position.x >= b.center.x ? 1f : -1f;
                        kb.ApplyKnockback(new Vector2(dir * 0.4f, -1f).normalized, 2.5f, 0.55f);
                    }
                    var erb = enemy.CachedRigidbody != null ? enemy.CachedRigidbody : enemy.GetComponent<Rigidbody2D>();
                    if (erb != null && erb.simulated)
                    {
                        erb.linearVelocity = new Vector2(erb.linearVelocity.x * 0.5f, Mathf.Min(erb.linearVelocity.y, -4.5f));
                    }
                }

                EnemyBase.InvalidateSceneNavCaches();
            }
        }

        public void ResetForSectorRetry(bool hasEnteredLowerZone)
        {
            if (hasEnteredLowerZone) return;

            isTriggered = false;
            isCollapsed = false;
            collapseTimer = 0f;
            if (initialPosCached) transform.localPosition = initialLocalPos;
            if (bridgeCollider != null) bridgeCollider.enabled = true;
            if (spriteRenderer != null && intactSprite != null) spriteRenderer.sprite = intactSprite;
            EnemyBase.InvalidateSceneNavCaches();
        }
    }
}
