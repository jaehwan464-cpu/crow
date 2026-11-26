using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;

namespace CROW.Environment
{
    /// <summary>
    /// 도르래 화물 승강기 (간이 철제 발판):
    /// 플레이어(CROW)가 발판 위에 올라서면 기계 신체의 무게감으로 살짝 아래로 출렁이며 내려앉았다가
    /// 이탈 시 원래 높이로 복원됩니다.
    /// </summary>
    public class SlumPulleyPlatform : MonoBehaviour
    {
        [SerializeField] private float deckLocalOffsetY = -0.35f;
        [SerializeField] private float deckHalfWidth = 2.0f;
        [SerializeField] private float restSinkDepth = 0.16f;
        [SerializeField] private float landingImpulseVelocity = -1.35f;
        [SerializeField] private float springStiffness = 38f;
        [SerializeField] private float springDamping = 7.2f;

        private Vector3 initialPos;
        private Transform playerTransform;
        private float currentOffsetY;
        private float velocityY;
        private bool wasPlayerOnDeck;

        public void Configure(float deckOffsetY, float halfWidth)
        {
            deckLocalOffsetY = deckOffsetY;
            deckHalfWidth = halfWidth;
        }

        private void Start()
        {
            initialPos = transform.position;
            GameObject pl = GameObject.Find("Player_CROW");
            if (pl != null) playerTransform = pl.transform;
        }

        private void LateUpdate()
        {
            if (playerTransform == null)
            {
                GameObject pl = GameObject.Find("Player_CROW");
                if (pl != null) playerTransform = pl.transform;
            }

            bool playerOnDeck = false;
            if (playerTransform != null)
            {
                Vector3 p = playerTransform.position;
                float deckWorldY = initialPos.y + currentOffsetY + deckLocalOffsetY;
                float dx = Mathf.Abs(p.x - initialPos.x);
                float dy = p.y - deckWorldY;
                if (dx <= deckHalfWidth && dy >= -0.18f && dy <= 0.32f)
                {
                    playerOnDeck = true;
                }
            }

            if (playerOnDeck && !wasPlayerOnDeck)
            {
                velocityY += landingImpulseVelocity;
            }
            wasPlayerOnDeck = playerOnDeck;

            float targetOffset = playerOnDeck ? -restSinkDepth : 0f;
            float dt = Mathf.Min(Time.deltaTime, 0.04f);
            float accel = (targetOffset - currentOffsetY) * springStiffness - velocityY * springDamping;
            velocityY += accel * dt;
            currentOffsetY = Mathf.Clamp(currentOffsetY + velocityY * dt, -0.34f, 0.12f);

            transform.position = new Vector3(initialPos.x, initialPos.y + currentOffsetY, initialPos.z);
        }
    }
}
