using UnityEngine;

namespace CROW.Environment
{
    [RequireComponent(typeof(Collider2D))]
    public class StairPlatform : MonoBehaviour
    {
        private static readonly System.Collections.Generic.List<StairPlatform> s_AllStairs = new System.Collections.Generic.List<StairPlatform>(8);
        private static readonly System.Collections.Generic.HashSet<Collider2D> s_StairColliders = new System.Collections.Generic.HashSet<Collider2D>();
        private static StairPlatform[] s_CachedStairsArray = System.Array.Empty<StairPlatform>();
        private static bool s_ArrayDirty = true;

        public static System.Collections.Generic.IReadOnlyList<StairPlatform> AllStairs => s_AllStairs;

        public static StairPlatform[] GetCachedStairs()
        {
            if (s_ArrayDirty || s_CachedStairsArray.Length != s_AllStairs.Count)
            {
                s_CachedStairsArray = s_AllStairs.ToArray();
                s_ArrayDirty = false;
            }
            return s_CachedStairsArray;
        }

        public static bool IsStairCollider(Collider2D col)
        {
            if (col == null) return false;
            return s_StairColliders.Contains(col);
        }

        public static StairPlatform GetStairFromCollider(Collider2D col)
        {
            if (col == null || !s_StairColliders.Contains(col)) return null;
            for (int i = 0; i < s_AllStairs.Count; i++)
            {
                if (s_AllStairs[i] != null && s_AllStairs[i].StairCollider == col)
                {
                    return s_AllStairs[i];
                }
            }
            return null;
        }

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

            // 진입점 앞쪽 1.5m ~ 계단 안쪽 1.5m 범위 & 바닥 높이 근처
            float signedDeltaX = (playerFeetPos.x - entryX) * ascendDir;
            bool inHorizontalWindow = signedDeltaX >= -1.5f && signedDeltaX <= 1.5f;
            bool nearBottomHeight = Mathf.Abs(playerFeetPos.y - BottomY) <= 0.6f;
            bool notMovingAway = moveInputX * ascendDir >= -0.1f;

            return inHorizontalWindow && nearBottomHeight && notMovingAway;
        }

        private void Awake()
        {
            stairCollider = GetComponent<Collider2D>();
        }

        private void OnEnable()
        {
            if (stairCollider == null) stairCollider = GetComponent<Collider2D>();
            if (!s_AllStairs.Contains(this))
            {
                s_AllStairs.Add(this);
                s_ArrayDirty = true;
            }
            if (stairCollider != null) s_StairColliders.Add(stairCollider);
        }

        private void OnDisable()
        {
            if (s_AllStairs.Remove(this))
            {
                s_ArrayDirty = true;
            }
            if (stairCollider != null) s_StairColliders.Remove(stairCollider);
        }

        private void OnDestroy()
        {
            if (s_AllStairs.Remove(this))
            {
                s_ArrayDirty = true;
            }
            if (stairCollider != null) s_StairColliders.Remove(stairCollider);
        }
    }
}
