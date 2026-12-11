using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;

namespace CROW.Environment
{
    /// <summary>
    /// 공장 하층부 차체 조립 컨베이어 벨트:
    /// 벨트 상판 위의 플레이어 및 적에게 일정 방향 속도를 가감하고, 순방향 돌진베기 거리를 증폭합니다.
    /// </summary>
    [DefaultExecutionOrder(15)]
    public class FacConveyorBelt : MonoBehaviour
    {
        [SerializeField] private float beltSpeed = 2.4f;
        [SerializeField] private float halfWidth = 3.8f;
        [SerializeField] private float deckOffsetY = 1.16f;
        [SerializeField] private bool enableBeltCarry = false;

        private CROW.Player.PlayerMovement playerMovement;
        private Rigidbody2D playerRb;
        private float sparkTimer;

        public float BeltSpeed => enableBeltCarry ? beltSpeed : 0f;

        public void Configure(float speed, float halfW = 3.8f, float deckY = 1.16f)
        {
            beltSpeed = speed;
            halfWidth = halfW;
            deckOffsetY = deckY;
        }

        private void FixedUpdate()
        {
            if (!enableBeltCarry || Mathf.Abs(beltSpeed) < 0.01f) return;

            if (playerMovement == null)
            {
                playerMovement = UnityEngine.Object.FindFirstObjectByType<CROW.Player.PlayerMovement>();
                if (playerMovement != null) playerRb = playerMovement.GetComponent<Rigidbody2D>();
            }

            float dt = Time.fixedDeltaTime;
            Vector2 center = transform.position;
            float deckY = center.y + deckOffsetY;

            // 1. Player on conveyor deck or car shells
            if (playerMovement != null && playerMovement.gameObject.activeInHierarchy)
            {
                Vector3 p = playerMovement.transform.position;
                if (Mathf.Abs(p.x - center.x) <= halfWidth && p.y >= deckY - 0.30f && p.y <= deckY + 1.35f)
                {
                    float mult = 1.0f;
                    if (playerMovement.IsDashing && playerRb != null && playerRb.linearVelocity.x * beltSpeed > 0.1f)
                    {
                        mult = 1.45f;
                    }
                    float dx = beltSpeed * mult * dt;
                    p.x += dx;
                    playerMovement.transform.position = p;
                    if (playerRb != null)
                    {
                        playerRb.position = new Vector2(p.x, p.y);
                    }
                }
            }

            // 2. Enemies on conveyor deck
            var ssm = StageSectorManager.Instance;
            if (ssm != null && ssm.Sectors != null)
            {
                int secIdx = Mathf.Clamp(ssm.ActiveSectorIndex, 0, ssm.Sectors.Count - 1);
                if (secIdx >= 0 && secIdx < ssm.Sectors.Count)
                {
                    var list = ssm.Sectors[secIdx].sectorEnemies;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var e = list[i];
                        if (e == null || e.IsDead || !e.gameObject.activeInHierarchy || e.IsUsingStairDoor) continue;
                        Vector3 ep = e.transform.position;
                        if (Mathf.Abs(ep.x - center.x) <= halfWidth && ep.y >= deckY - 0.30f && ep.y <= deckY + 1.35f)
                        {
                            float dx = beltSpeed * 0.85f * dt;
                            ep.x += dx;
                            e.transform.position = ep;
                            var erb = e.GetComponent<Rigidbody2D>();
                            if (erb != null) erb.position = new Vector2(ep.x, ep.y);
                        }
                    }
                }
            }

            sparkTimer += dt;
            if (sparkTimer >= 1.8f)
            {
                sparkTimer = 0f;
                float rx = center.x + UnityEngine.Random.Range(-halfWidth * 0.7f, halfWidth * 0.7f);
                Hitbox.SpawnSparkEffect(new Vector2(rx, deckY - 0.08f), new Color(0.95f, 0.72f, 0.32f, 0.85f), 0.28f, 0.10f);
            }
        }
    }
}
