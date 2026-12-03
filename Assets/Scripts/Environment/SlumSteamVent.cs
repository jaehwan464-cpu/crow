using System.Collections.Generic;
using UnityEngine;
using CROW.Combat;
using CROW.Enemy;
using CROW.Player;

namespace CROW.Environment
{
    /// <summary>
    /// 파열된 대형 송수관 (고압 증기 분출):
    /// 주기적으로 하얀 폐열 증기 도트 루프 애니메이션(Steam_0..3)을 분출하며,
    /// 분출 중 공중에 뜬 플레이어를 상승 기류로 띄워 올리고, 범위 내 적을 위로 튕겨내며 경직시킵니다.
    /// </summary>
    public class SlumSteamVent : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Sprite[] steamFrames;
        [SerializeField] private float animFps = 9f;
        [SerializeField] private float activeDuration = 2.6f;
        [SerializeField] private float cooldownDuration = 1.4f;
        [SerializeField] private float phaseOffset = 0f;

        [Header("Combat & Updraft Interaction")]
        [SerializeField] private bool enableGameplayInteraction = true;
        [SerializeField] private float updraftMaxRiseSpeed = 12.2f;
        [SerializeField] private float updraftAcceleration = 46f;
        [SerializeField] private float enemyLaunchSpeed = 9.0f;
        [SerializeField] private float enemyKnockbackCooldown = 0.95f;

        private float cycleTimer;
        private float frameTimer;
        private int frameIndex;
        private bool playedSteamThisCycle;
        private Vector3 baseScale = Vector3.one;
        private float interactionScanTimer;
        private PlayerMovement cachedPlayer;
        private Rigidbody2D cachedPlayerRb;
        private BoxCollider2D cachedPlayerCollider;
        private static readonly Collider2D[] s_OverlapBuffer = new Collider2D[16];
        private readonly Dictionary<int, float> enemyCooldownMap = new Dictionary<int, float>(8);

        public void Configure(SpriteRenderer sr, Sprite[] frames, float offset = 0f)
        {
            spriteRenderer = sr;
            steamFrames = frames;
            phaseOffset = offset;
        }

        private void Awake()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            baseScale = transform.localScale;
            cycleTimer = phaseOffset;
        }

        private void Update()
        {
            if (spriteRenderer == null || steamFrames == null || steamFrames.Length == 0) return;

            float totalCycle = Mathf.Max(0.5f, activeDuration + cooldownDuration);
            cycleTimer = (cycleTimer + Time.deltaTime) % totalCycle;

            if (cycleTimer <= activeDuration)
            {
                if (!playedSteamThisCycle)
                {
                    playedSteamThisCycle = true;
                    if (Application.isPlaying && Time.timeSinceLevelLoad > 0.25f)
                    {
                        CROW.Audio.SfxManager.PlayAtWorldPos(CROW.Audio.SfxId.SteamVent, transform.position, 16f, 0.65f, 0.95f, 1.06f, 0.15f, respectSlowMoPitch: true);
                    }
                }
                spriteRenderer.enabled = true;
                frameTimer += Time.deltaTime * animFps;
                frameIndex = Mathf.FloorToInt(frameTimer) % steamFrames.Length;
                spriteRenderer.sprite = steamFrames[frameIndex];

                float t = cycleTimer / activeDuration;
                float env = t < 0.15f ? (t / 0.15f) : (t > 0.78f ? (1f - (t - 0.78f) / 0.22f) : 1f);
                env = Mathf.Clamp01(env);
                Color c = spriteRenderer.color;
                c.a = 0.88f * env;
                spriteRenderer.color = c;
                transform.localScale = new Vector3(baseScale.x * (0.92f + 0.12f * env), baseScale.y * (0.75f + 0.28f * env), baseScale.z);

                if (enableGameplayInteraction && Application.isPlaying && env >= 0.25f)
                {
                    ApplySteamGameplayInteraction(Time.deltaTime);
                }
            }
            else
            {
                playedSteamThisCycle = false;
                spriteRenderer.enabled = false;
            }
        }

        private void ApplySteamGameplayInteraction(float dt)
        {
            Vector3 ls = transform.lossyScale;
            float sx = Mathf.Max(0.5f, Mathf.Abs(ls.x));
            float sy = Mathf.Max(0.5f, Mathf.Abs(ls.y));
            Vector2 up = ((Vector2)transform.up).sqrMagnitude > 0.01f ? (Vector2)transform.up.normalized : Vector2.up;
            Vector2 jetCenter = (Vector2)transform.position + up * (1.35f * sy);
            Vector2 jetSize = new Vector2(1.25f * sx, 2.45f * sy);
            float angle = transform.eulerAngles.z;

            // 1. 플레이어: 점프/공중 상태일 때만 고압 상승 기류로 띄워 올려 교전 중 지붕/상층 돌파 보조
            if (cachedPlayer == null)
            {
                cachedPlayer = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
                if (cachedPlayer != null)
                {
                    cachedPlayerRb = cachedPlayer.GetComponent<Rigidbody2D>();
                    cachedPlayerCollider = cachedPlayer.GetComponent<BoxCollider2D>();
                }
            }

            if (cachedPlayer != null && cachedPlayer.gameObject.activeInHierarchy && cachedPlayerRb != null && !cachedPlayer.IsDashing)
            {
                Bounds pb = cachedPlayerCollider != null ? cachedPlayerCollider.bounds : new Bounds(cachedPlayer.transform.position + Vector3.up * 0.65f, new Vector3(0.5f, 1.3f, 0f));
                Vector2 pCenter = pb.center;
                if (Mathf.Abs(pCenter.x - jetCenter.x) <= jetSize.x * 0.55f &&
                    Mathf.Abs(pCenter.y - jetCenter.y) <= jetSize.y * 0.55f)
                {
                    if (!cachedPlayer.IsGrounded || cachedPlayerRb.linearVelocity.y > 0.5f)
                    {
                        float nextVy = Mathf.MoveTowards(cachedPlayerRb.linearVelocity.y, updraftMaxRiseSpeed, updraftAcceleration * dt);
                        if (nextVy > cachedPlayerRb.linearVelocity.y)
                        {
                            cachedPlayerRb.linearVelocity = new Vector2(cachedPlayerRb.linearVelocity.x, nextVy);
                        }
                    }
                }
            }

            // 2. 적: 주기적으로 고압 증기에 의해 위로 띄워지며 공격/조준 경직
            interactionScanTimer -= dt;
            if (interactionScanTimer > 0f) return;
            interactionScanTimer = 0.08f;

            ContactFilter2D filter = new ContactFilter2D();
            filter.useTriggers = true;
            filter.SetLayerMask(Physics2D.AllLayers);
            int count = Physics2D.OverlapBox(jetCenter, jetSize, angle, filter, s_OverlapBuffer);
            float now = Time.time;

            for (int i = 0; i < count; i++)
            {
                Collider2D col = s_OverlapBuffer[i];
                if (col == null) continue;
                EnemyBase enemy = col.GetComponentInParent<EnemyBase>();
                if (enemy == null || enemy.IsDead || !enemy.gameObject.activeInHierarchy) continue;

                int eid = enemy.GetInstanceID();
                if (enemyCooldownMap.TryGetValue(eid, out float nextAllowed) && now < nextAllowed) continue;
                enemyCooldownMap[eid] = now + enemyKnockbackCooldown;

                float pushSign = enemy.transform.position.x >= transform.position.x ? 1f : -1f;
                var kb = enemy.GetComponent<KnockbackReceiver>();
                if (kb != null)
                {
                    kb.ApplyKnockback(new Vector2(pushSign, 1.2f).normalized, 4.2f, 0.45f);
                }
                var erb = enemy.GetComponent<Rigidbody2D>();
                if (erb != null && erb.simulated)
                {
                    erb.linearVelocity = new Vector2(pushSign * 3.0f, enemyLaunchSpeed);
                }

                Hitbox.SpawnSparkEffect(enemy.transform.position + Vector3.up * 0.6f, new Color(0.95f, 0.95f, 1.0f, 0.95f), 0.55f, 0.16f);
            }
        }
    }
}
