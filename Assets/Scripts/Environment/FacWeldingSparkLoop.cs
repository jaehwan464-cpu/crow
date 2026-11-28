using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;

namespace CROW.Environment
{
    /// <summary>
    /// 공장 하층부 다관절 용접 로봇 암 주기적 용접 스파크 및 근접 전투 합선(Short-Circuit) 반응.
    /// </summary>
    public class FacWeldingSparkLoop : MonoBehaviour
    {
        [SerializeField] private Vector2 localTipOffset = new Vector2(-1.05f, 1.58f);
        [SerializeField] private float interval = 1.6f;
        [SerializeField] private float phaseOffset = 0f;
        [SerializeField] private float shortCircuitDuration = 3.8f;

        private float timer;
        private float shortCircuitTimer;
        private SpriteRenderer sr;
        private CROW.Player.PlayerMovement playerMovement;

        public bool IsShortCircuited => shortCircuitTimer > 0f;

        public void Configure(Vector2 tipOffset, float cycleInterval = 1.6f, float phase = 0f)
        {
            localTipOffset = tipOffset;
            interval = cycleInterval;
            phaseOffset = phase;
        }

        private void Awake()
        {
            timer = phaseOffset;
            sr = GetComponent<SpriteRenderer>();
        }

        private void OnEnable()
        {
            CROW.Enemy.EnemyBase.OnEnemyDiedGlobal += HandleNearbyEnemyDied;
        }

        private void OnDisable()
        {
            CROW.Enemy.EnemyBase.OnEnemyDiedGlobal -= HandleNearbyEnemyDied;
        }

        private void HandleNearbyEnemyDied(CROW.Enemy.EnemyBase deadEnemy)
        {
            if (deadEnemy == null || IsShortCircuited) return;
            if (((Vector2)deadEnemy.transform.position - (Vector2)transform.position).sqrMagnitude <= 4.2f * 4.2f)
            {
                TriggerShortCircuit();
            }
        }

        public void TriggerShortCircuit()
        {
            if (shortCircuitTimer > 0f) return;
            shortCircuitTimer = shortCircuitDuration;
            Vector2 tipPos = GetTipWorldPos();
            if (Application.isPlaying)
            {
                Hitbox.SpawnSparkEffect(tipPos, new Color(0.35f, 0.95f, 1.0f, 1f), 0.92f, 0.24f, SparkKind.Hurt);
                Hitbox.SpawnSparkEffect((Vector2)transform.position + new Vector2(0f, 0.9f), new Color(1.0f, 0.78f, 0.25f, 1f), 0.65f, 0.18f, SparkKind.Hurt);
            }
            if (sr != null)
            {
                sr.color = new Color(0.58f, 0.62f, 0.68f, 1f);
            }
            float sign = transform.lossyScale.x >= 0f ? 1f : -1f;
            transform.localRotation = Quaternion.Euler(0f, 0f, 6.5f * sign);
        }

        private Vector2 GetTipWorldPos()
        {
            return (Vector2)transform.position + new Vector2(localTipOffset.x * transform.lossyScale.x, localTipOffset.y * transform.lossyScale.y);
        }

        private void Update()
        {
            if (playerMovement == null)
            {
                playerMovement = UnityEngine.Object.FindFirstObjectByType<CROW.Player.PlayerMovement>();
            }

            if (shortCircuitTimer > 0f)
            {
                shortCircuitTimer -= Time.deltaTime;
                if (shortCircuitTimer <= 0f)
                {
                    shortCircuitTimer = 0f;
                    if (sr != null) sr.color = Color.white;
                    transform.localRotation = Quaternion.identity;
                }
                return;
            }

            if (playerMovement != null && playerMovement.IsDashing)
            {
                if (((Vector2)playerMovement.transform.position - (Vector2)transform.position).sqrMagnitude <= 2.9f * 2.9f)
                {
                    TriggerShortCircuit();
                    return;
                }
            }

            timer += Time.deltaTime;
            if (timer >= interval)
            {
                timer -= interval;
                Hitbox.SpawnSparkEffect(GetTipWorldPos(), new Color(1.0f, 0.72f, 0.25f, 1f), 0.48f, 0.14f, SparkKind.Hurt);
            }
        }
    }
}
