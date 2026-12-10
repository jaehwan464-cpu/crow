using System.Collections.Generic;
using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;

namespace CROW.Environment
{
    /// <summary>
    /// 유압 차체 프레스기 (양날의 압사 함정 & 환경 킬):
    /// 경고등 점멸(선딜레이) 후 프레스 램이 하강하여 아래의 적을 즉사(환경 킬)시키고,
    /// 플레이어는 즉사 대신 타격 피해 + 외곽 넉백으로 밀어냅니다.
    /// </summary>
    public class FacHydraulicPressTrap : MonoBehaviour
    {
        [SerializeField] private Transform ramHead;
        [SerializeField] private SpriteRenderer warningBeacon;
        [SerializeField] private float idleDuration = 1.6f;
        [SerializeField] private float telegraphDuration = 1.05f;
        [SerializeField] private float slamDuration = 0.13f;
        [SerializeField] private float holdDuration = 0.42f;
        [SerializeField] private float retractDuration = 1.05f;
        [SerializeField] private float topLocalY = 1.90f;
        [SerializeField] private float bottomLocalY = 1.18f;
        [SerializeField] private float phaseOffset = 0f;

        private static readonly List<Collider2D> s_OverlapBuffer = new List<Collider2D>(16);

        private float cycleTimer;
        private bool slammedThisCycle;

        public bool IsSlammingOrHolding
        {
            get
            {
                float t = cycleTimer;
                return t >= (idleDuration + telegraphDuration) && t <= (idleDuration + telegraphDuration + slamDuration + holdDuration);
            }
        }

        public void Configure(Transform ram, SpriteRenderer beacon, float phase = 0f)
        {
            ramHead = ram;
            warningBeacon = beacon;
            phaseOffset = phase;
            cycleTimer = phaseOffset;
        }

        private void Awake()
        {
            cycleTimer = phaseOffset;
        }

        private void Update()
        {
            float total = idleDuration + telegraphDuration + slamDuration + holdDuration + retractDuration;
            float prev = cycleTimer;
            cycleTimer = (cycleTimer + Time.deltaTime) % total;
            if (cycleTimer < prev)
            {
                slammedThisCycle = false;
            }

            float t = cycleTimer;
            float ramY = topLocalY;

            if (t < idleDuration)
            {
                ramY = topLocalY;
                if (warningBeacon != null) warningBeacon.color = new Color(0.55f, 0.22f, 0.12f, 0.85f);
            }
            else if (t < idleDuration + telegraphDuration)
            {
                ramY = topLocalY + Mathf.Sin((t - idleDuration) * 38f) * 0.03f;
                bool flash = Mathf.FloorToInt((t - idleDuration) * 14f) % 2 == 0;
                if (warningBeacon != null)
                {
                    warningBeacon.color = flash
                        ? new Color(1.0f, 0.18f, 0.12f, 1.0f)
                        : new Color(1.0f, 0.72f, 0.18f, 0.95f);
                }
            }
            else if (t < idleDuration + telegraphDuration + slamDuration)
            {
                float p = Mathf.Clamp01((t - idleDuration - telegraphDuration) / Mathf.Max(0.02f, slamDuration));
                ramY = Mathf.Lerp(topLocalY, bottomLocalY, p * p);
                if (warningBeacon != null) warningBeacon.color = new Color(1.0f, 0.12f, 0.10f, 1.0f);
                if (p >= 0.85f && !slammedThisCycle)
                {
                    slammedThisCycle = true;
                    ExecutePressCrush();
                }
            }
            else if (t < idleDuration + telegraphDuration + slamDuration + holdDuration)
            {
                ramY = bottomLocalY;
                if (!slammedThisCycle)
                {
                    slammedThisCycle = true;
                    ExecutePressCrush();
                }
            }
            else
            {
                float p = Mathf.Clamp01((t - idleDuration - telegraphDuration - slamDuration - holdDuration) / Mathf.Max(0.1f, retractDuration));
                ramY = Mathf.Lerp(bottomLocalY, topLocalY, p);
                if (warningBeacon != null) warningBeacon.color = new Color(0.75f, 0.42f, 0.16f, 0.9f);
            }

            if (ramHead != null)
            {
                ramHead.localPosition = new Vector3(0f, ramY, 0f);
            }
        }

        public int ExecutePressCrush()
        {
            Vector2 crushCenter = (Vector2)transform.position + new Vector2(0f, 1.25f);
            Vector2 crushSize = new Vector2(2.35f, 1.50f);

            if (Application.isPlaying)
            {
                CROW.Audio.SfxManager.PlayAtWorldPos(CROW.Audio.SfxId.HydraulicSlam, transform.position, 18f, 0.92f, 0.93f, 1.04f, 0.08f, respectSlowMoPitch: true);
                Hitbox.SpawnSparkEffect((Vector2)transform.position + new Vector2(-0.65f, 0.78f), new Color(1.0f, 0.65f, 0.22f, 1f), 0.72f, 0.18f);
                Hitbox.SpawnSparkEffect((Vector2)transform.position + new Vector2(0.65f, 0.78f), new Color(1.0f, 0.65f, 0.22f, 1f), 0.72f, 0.18f);
                if (CameraFollow.Instance != null && Camera.main != null)
                {
                    if (((Vector2)Camera.main.transform.position - (Vector2)transform.position).sqrMagnitude <= 18f * 18f)
                    {
                        CameraFollow.Instance.Shake(0.15f, 0.14f);
                    }
                }
            }

            s_OverlapBuffer.Clear();
            Physics2D.OverlapBox(crushCenter, crushSize, 0f, ContactFilter2D.noFilter, s_OverlapBuffer);
            int crushedEnemies = 0;
            bool hitPlayer = false;

            for (int i = 0; i < s_OverlapBuffer.Count; i++)
            {
                Collider2D col = s_OverlapBuffer[i];
                if (col == null) continue;

                var enemy = col.GetComponentInParent<CROW.Enemy.EnemyBase>();
                if (enemy != null && !enemy.IsDead && enemy.gameObject.activeInHierarchy)
                {
                    HitInfo killHit = new HitInfo
                    {
                        Attacker = OwnerType.Player,
                        AttackType = AttackType.Melee,
                        HitDirection = Vector2.down,
                        KnockbackForce = 18f,
                        HitPoint = enemy.transform.position,
                        IgnoresGuard = true
                    };
                    for (int k = 0; k < 5 && !enemy.IsDead; k++)
                    {
                        enemy.TakeDamage(killHit);
                    }
                    crushedEnemies++;
                    continue;
                }

                if (!hitPlayer)
                {
                    var pHealth = col.GetComponentInParent<CROW.Player.PlayerHealth>();
                    if (pHealth != null && !pHealth.IsDead)
                    {
                        hitPlayer = true;
                        float pushDir = pHealth.transform.position.x >= transform.position.x ? 1f : -1f;
                        pHealth.TakeDamage(new HitInfo
                        {
                            Attacker = OwnerType.Enemy,
                            AttackType = AttackType.Melee,
                            HitDirection = new Vector2(pushDir, 0.35f),
                            KnockbackForce = 11f,
                            HitPoint = pHealth.transform.position,
                            IgnoresGuard = true
                        });
                    }
                }
            }
            return crushedEnemies;
        }
    }
}
