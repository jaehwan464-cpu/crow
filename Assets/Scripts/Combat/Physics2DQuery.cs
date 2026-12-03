using UnityEngine;

namespace CROW.Combat
{
    /// <summary>
    /// Unity 6 Physics2D NonAlloc 대체용 ContactFilter2D 기반 비할당 물리 쿼리 헬퍼입니다.
    /// </summary>
    public static class Physics2DQuery
    {
        private static ContactFilter2D CreateLayerFilter(int layerMask)
        {
            ContactFilter2D filter = ContactFilter2D.noFilter;
            filter.SetLayerMask(layerMask);
            filter.useTriggers = Physics2D.queriesHitTriggers;
            return filter;
        }

        public static int BoxCast(Vector2 origin, Vector2 size, float angle, Vector2 direction, RaycastHit2D[] results, float distance, int layerMask)
        {
            return Physics2D.BoxCast(origin, size, angle, direction, CreateLayerFilter(layerMask), results, distance);
        }

        public static int CircleCast(Vector2 origin, float radius, Vector2 direction, RaycastHit2D[] results, float distance, int layerMask)
        {
            return Physics2D.CircleCast(origin, radius, direction, CreateLayerFilter(layerMask), results, distance);
        }

        public static int OverlapBox(Vector2 point, Vector2 size, float angle, Collider2D[] results, int layerMask)
        {
            return Physics2D.OverlapBox(point, size, angle, CreateLayerFilter(layerMask), results);
        }
    }
}
