using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;

namespace CROW.Environment
{
    /// <summary>
    /// 도르래 화물 승강기 / 협곡 왕복 크레인 발판:
    /// - 플레이어가 발판 위에 올라서면 무게감으로 살짝 출렁이며 내려앉았다가 이탈 시 복원됩니다.
    /// - enableShuttleMotion 활성화 시 지정된 변위(shuttleTravelOffset) 구간을 왕복 이동하며 탑승 플레이어를 함께 운반합니다.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public class SlumPulleyPlatform : MonoBehaviour
    {
        [SerializeField] private float deckLocalOffsetY = -0.35f;
        [SerializeField] private float deckHalfWidth = 2.0f;
        [SerializeField] private float restSinkDepth = 0.16f;
        [SerializeField] private float landingImpulseVelocity = -1.35f;
        [SerializeField] private float springStiffness = 38f;
        [SerializeField] private float springDamping = 7.2f;

        [Header("Canyon Shuttle Motion")]
        [SerializeField] private bool enableShuttleMotion = false;
        [SerializeField] private Vector2 shuttleTravelOffset = new Vector2(6.5f, 0f);
        [SerializeField] private float shuttleCycleDuration = 4.2f;
        [SerializeField] private float shuttlePhaseOffset = 0f;

        private Vector3 initialPos;
        private Transform playerTransform;
        private Rigidbody2D playerRb;
        private BoxCollider2D playerCollider;
        private Collider2D[] platformColliders;
        private float currentOffsetY;
        private float velocityY;
        private bool wasPlayerOnDeck;
        private float shuttleTimer;

        public void Configure(float deckOffsetY, float halfWidth)
        {
            deckLocalOffsetY = deckOffsetY;
            deckHalfWidth = halfWidth;
        }

        public void ConfigureShuttle(Vector2 travelOffset, float cycleDuration, float phaseOffset = 0f)
        {
            enableShuttleMotion = true;
            shuttleTravelOffset = travelOffset;
            shuttleCycleDuration = Mathf.Max(1.0f, cycleDuration);
            shuttlePhaseOffset = phaseOffset;
        }

        private void Awake()
        {
            CachePlatformColliders();
        }

        private void Start()
        {
            initialPos = transform.position;
            CachePlatformColliders();
            BindPlayerIfNeeded();
        }

        private void CachePlatformColliders()
        {
            var allCols = GetComponentsInChildren<Collider2D>(true);
            var list = new System.Collections.Generic.List<Collider2D>(allCols.Length);
            for (int i = 0; i < allCols.Length; i++)
            {
                if (allCols[i] != null && !allCols[i].isTrigger)
                {
                    list.Add(allCols[i]);
                }
            }
            platformColliders = list.ToArray();
        }

        private void BindPlayerIfNeeded()
        {
            if (playerTransform != null) return;
            GameObject pl = GameObject.Find("Player_CROW");
            if (pl != null)
            {
                playerTransform = pl.transform;
                playerRb = pl.GetComponent<Rigidbody2D>();
                playerCollider = pl.GetComponent<BoxCollider2D>();
            }
        }

        private bool CheckPlayerOnDeck(Vector3 platformPos)
        {
            if (playerTransform == null) return false;
            if (playerRb != null && playerRb.linearVelocity.y > 0.35f) return false;

            if (platformColliders != null && platformColliders.Length > 0 && playerCollider != null)
            {
                Bounds pb = playerCollider.bounds;
                float feetY = pb.min.y;
                float pMinX = pb.min.x + 0.04f;
                float pMaxX = pb.max.x - 0.04f;

                for (int i = 0; i < platformColliders.Length; i++)
                {
                    Collider2D col = platformColliders[i];
                    if (col == null || !col.enabled || col.isTrigger) continue;
                    if (Physics2D.GetIgnoreCollision(playerCollider, col)) continue;

                    Bounds cb = col.bounds;
                    if (pMaxX < cb.min.x || pMinX > cb.max.x) continue;

                    float dy = feetY - cb.max.y;
                    if (dy >= -0.18f && dy <= 0.16f)
                    {
                        return true;
                    }
                }
            }

            Vector3 p = playerTransform.position;
            float deckWorldY = platformPos.y + deckLocalOffsetY;
            float dx = Mathf.Abs(p.x - platformPos.x);
            float fallbackDy = p.y - deckWorldY;
            return dx <= deckHalfWidth && fallbackDy >= -0.24f && fallbackDy <= 0.36f;
        }

        private void FixedUpdate()
        {
            BindPlayerIfNeeded();

            float dt = Time.fixedDeltaTime;
            Vector3 prevPos = transform.position;
            bool playerOnDeck = CheckPlayerOnDeck(prevPos);

            Vector2 shuttleDelta = Vector2.zero;
            if (enableShuttleMotion && shuttleCycleDuration > 0.1f)
            {
                shuttleTimer += dt;
                float phase = ((shuttleTimer / shuttleCycleDuration) + shuttlePhaseOffset) * Mathf.PI * 2f;
                float u = 0.5f - 0.5f * Mathf.Cos(phase);
                shuttleDelta = shuttleTravelOffset * u;
            }

            Vector3 basePos = initialPos + new Vector3(shuttleDelta.x, shuttleDelta.y, 0f);

            if (playerOnDeck && !wasPlayerOnDeck)
            {
                velocityY += landingImpulseVelocity;
            }
            wasPlayerOnDeck = playerOnDeck;

            float targetOffset = playerOnDeck ? -restSinkDepth : 0f;
            float accel = (targetOffset - currentOffsetY) * springStiffness - velocityY * springDamping;
            velocityY += accel * dt;
            currentOffsetY = Mathf.Clamp(currentOffsetY + velocityY * dt, -0.34f, 0.12f);

            Vector3 nextPos = new Vector3(basePos.x, basePos.y + currentOffsetY, basePos.z);
            Vector3 moveDelta = nextPos - prevPos;
            transform.position = nextPos;

            if (playerOnDeck && playerTransform != null && moveDelta.sqrMagnitude > 1e-9f)
            {
                if (playerRb != null)
                {
                    Vector2 nextPlayerPos = playerRb.position + new Vector2(moveDelta.x, moveDelta.y);
                    playerRb.position = nextPlayerPos;
                    playerTransform.position = new Vector3(nextPlayerPos.x, nextPlayerPos.y, playerTransform.position.z);
                }
                else
                {
                    playerTransform.position += new Vector3(moveDelta.x, moveDelta.y, 0f);
                }
            }

            Physics2D.SyncTransforms();
        }
    }
}
