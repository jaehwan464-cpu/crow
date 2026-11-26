using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;
using CROW.Enemy;

namespace CROW.Environment
{
    public class SlumCrumblingBridge : MonoBehaviour, ISlumSectorResettable
    {
        [SerializeField] private int ownerSectorIndex = 0;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Sprite intactSprite;
        [SerializeField] private Sprite brokenSprite;
        [SerializeField] private BoxCollider2D bridgeCollider;
        [SerializeField] private float collapseDelay = 0.06f;

        private bool isTriggered;
        private bool isCollapsed;
        private float collapseTimer;
        private Vector3 initialLocalPos;
        private bool initialPosCached;
        private Transform playerTransform;
        private Rigidbody2D playerRb;

        public int OwnerSectorIndex => ownerSectorIndex;
        public bool IsCollapsed => isCollapsed;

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
            if (bridgeCollider != null) bridgeCollider.enabled = false;
            if (spriteRenderer != null && brokenSprite != null) spriteRenderer.sprite = brokenSprite;

            if (Application.isPlaying)
            {
                if (CameraFollow.Instance != null) CameraFollow.Instance.Shake(0.12f, 0.10f);
                Hitbox.SpawnSparkEffect(transform.position, new Color(0.78f, 0.56f, 0.36f, 1f), 0.55f, 0.16f);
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
