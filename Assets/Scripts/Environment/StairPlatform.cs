using UnityEngine;

namespace CROW.Environment
{
    [RequireComponent(typeof(Collider2D))]
    public class StairPlatform : MonoBehaviour
    {
        private Collider2D stairCollider;

        public Collider2D StairCollider
        {
            get
            {
                if (stairCollider == null)
                {
                    stairCollider = GetComponent<Collider2D>();
                }
                return stairCollider;
            }
        }

        public float BottomY => StairCollider != null ? StairCollider.bounds.min.y : transform.position.y - 1f;
        public float TopY => StairCollider != null ? StairCollider.bounds.max.y : transform.position.y + 1f;

        /// <summary>
        /// 계단을 오르는 수평 방향 (+1: 우상향 '/' 계단, -1: 좌상향 '\' 계단)
        /// </summary>
        public float AscendDirectionX => transform.lossyScale.x < 0f ? 1f : -1f;

        public float BottomEntryX
        {
            get
            {
                Bounds b = StairCollider != null ? StairCollider.bounds : new Bounds(transform.position, new Vector3(3.46f, 2f, 1f));
                return transform.lossyScale.x < 0f ? b.min.x : b.max.x;
            }
        }

        public float GetSurfaceYAt(float worldX)
        {
            if (StairCollider == null) return transform.position.y;
            Bounds b = StairCollider.bounds;
            float t = Mathf.InverseLerp(b.min.x, b.max.x, worldX);
            return transform.lossyScale.x < 0f
                ? Mathf.Lerp(b.min.y, b.max.y, t)
                : Mathf.Lerp(b.max.y, b.min.y, t);
        }

        public bool IsNearBottomEntry(Vector2 playerFeetPos, float moveInputX)
        {
            float entryX = BottomEntryX;
            float ascendDir = AscendDirectionX;

            // 진입점 앞쪽 1.15m ~ 계단 안쪽 0.65m 범위 & 바닥 높이 근처
            float signedDeltaX = (playerFeetPos.x - entryX) * ascendDir;
            bool inHorizontalWindow = signedDeltaX >= -1.15f && signedDeltaX <= 0.65f;
            bool nearBottomHeight = Mathf.Abs(playerFeetPos.y - BottomY) <= 0.35f;
            bool notMovingAway = moveInputX * ascendDir >= -0.1f;

            return inHorizontalWindow && nearBottomHeight && notMovingAway;
        }

        private void Awake()
        {
            stairCollider = GetComponent<Collider2D>();
        }
    }
}
