using System;
using UnityEngine;

namespace CROW.Combat
{
    [RequireComponent(typeof(Rigidbody2D))]
    public class KnockbackReceiver : MonoBehaviour
    {
        [Header("Wall Splat Settings")]
        [SerializeField] private float wallSplatBonusGroggy = 0.25f;
        [SerializeField] private float wallNormalThreshold = 0.7f;
        [SerializeField] private LayerMask groundLayer;

        public event Action<float, Vector2> OnWallSplat;

        private Rigidbody2D rb;
        private bool isKnockedBack;
        private bool hasWallSplatted;
        private float knockbackTimer;
        private readonly ContactPoint2D[] contactBuffer = new ContactPoint2D[8];

        public bool IsKnockedBack => isKnockedBack;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();

            int gLayer = LayerMask.NameToLayer("Ground");
            if (gLayer != -1)
            {
                groundLayer = 1 << gLayer;
            }
            else if (groundLayer.value == 0)
            {
                groundLayer = 1 << LayerMask.NameToLayer("Default");
            }
        }

        private void OnValidate()
        {
            int gLayer = LayerMask.NameToLayer("Ground");
            if (gLayer != -1)
            {
                groundLayer = 1 << gLayer;
            }
        }

        public void ApplyKnockback(Vector2 direction, float force, float duration = 0.35f)
        {
            if (rb == null || !rb.simulated) return;

            isKnockedBack = true;
            hasWallSplatted = false;
            knockbackTimer = Mathf.Max(0.08f, duration);

            float dirX = Mathf.Abs(direction.x) > 0.01f ? Mathf.Sign(direction.x) : 1f;
            float liftY = Mathf.Max(direction.y * force * 0.25f, 2.2f);
            rb.linearVelocity = new Vector2(dirX * force, liftY);
        }

        public void ClearKnockback()
        {
            isKnockedBack = false;
            hasWallSplatted = false;
            knockbackTimer = 0f;
        }

        private void Update()
        {
            if (!isKnockedBack) return;

            knockbackTimer -= Time.deltaTime;
            if (knockbackTimer <= 0f)
            {
                isKnockedBack = false;
                hasWallSplatted = false;
            }
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            TryCheckWallSplat(collision);
        }

        private void OnCollisionStay2D(Collision2D collision)
        {
            TryCheckWallSplat(collision);
        }

        private void TryCheckWallSplat(Collision2D collision)
        {
            if (!isKnockedBack || hasWallSplatted || collision == null) return;

            if (((1 << collision.gameObject.layer) & groundLayer.value) == 0)
            {
                return;
            }

            int contactCount = collision.GetContacts(contactBuffer);
            for (int i = 0; i < contactCount; i++)
            {
                ContactPoint2D contact = contactBuffer[i];
                // 수직 벽면(|normal.x| >= 0.7f) 충돌 확인 (바닥 및 완만한 경사면 제외)
                if (Mathf.Abs(contact.normal.x) >= wallNormalThreshold)
                {
                    hasWallSplatted = true;
                    knockbackTimer = Mathf.Max(knockbackTimer, 0.25f);

                    if (rb != null)
                    {
                        rb.linearVelocity = new Vector2(contact.normal.x * 2.5f, 2.2f);
                    }

                    // 벽 충격 이펙트 생성 (주황/백색 스파크 버스트)
                    Hitbox.SpawnSparkEffect(contact.point, new Color(1f, 0.55f, 0.1f, 1f), 0.95f, 0.22f);
                    Debug.Log($"[Combat] WALL SPLAT! {gameObject.name} 벽 격돌 발생 (+{wallSplatBonusGroggy:F1}초 추가 그로기)");

                    OnWallSplat?.Invoke(wallSplatBonusGroggy, contact.point);
                    break;
                }
            }
        }
    }
}
