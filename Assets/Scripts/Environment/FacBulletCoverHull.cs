using UnityEngine;
using CROW.Combat;

namespace CROW.Environment
{
    /// <summary>
    /// 천장 갠트리 크레인 중장갑차(APC) / 전술차량 하부 차체 방탄 엄폐 콜라이더:
    /// - 플레이어는 통과하여 위쪽 OneWay_Platform 지붕으로 점프하거나 아래에 은폐할 수 있습니다 (isTrigger = true).
    /// - 적 탄환(Projectile, Owner == Enemy)이 닿으면 불꽃을 튀기며 탄환을 소멸시켜 방탄 엄폐물 역할을 수행합니다.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class FacBulletCoverHull : MonoBehaviour
    {
        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other == null) return;
            Projectile proj = other.GetComponent<Projectile>();
            if (proj == null) proj = other.GetComponentInParent<Projectile>();
            if (proj != null && proj.gameObject.activeInHierarchy && proj.Owner == OwnerType.Enemy)
            {
                Vector2 hitPos = other.ClosestPoint(transform.position);
                Hitbox.SpawnSparkEffect(hitPos, new Color(1.0f, 0.78f, 0.35f, 1.0f), 0.45f, 0.14f);
                proj.gameObject.SetActive(false);
            }
        }
    }
}
