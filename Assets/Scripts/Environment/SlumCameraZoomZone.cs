using UnityEngine;
using CROW.CameraSystem;

namespace CROW.Environment
{
    public class SlumCameraZoomZone : MonoBehaviour
    {
        [SerializeField] private Vector2 zoneMin;
        [SerializeField] private Vector2 zoneMax;
        [SerializeField] private float targetOrthoSize = 7.2f;

        private Transform playerTransform;
        private bool playerInside;

        public void Configure(Vector2 min, Vector2 max, float orthoSize = 7.2f)
        {
            zoneMin = min;
            zoneMax = max;
            targetOrthoSize = orthoSize;
        }

        private void Update()
        {
            if (playerTransform == null)
            {
                GameObject pl = GameObject.Find("Player_CROW");
                if (pl != null) playerTransform = pl.transform;
                if (playerTransform == null) return;
            }

            Vector3 p = playerTransform.position;
            bool inside = p.x >= zoneMin.x && p.x <= zoneMax.x && p.y >= zoneMin.y && p.y <= zoneMax.y;
            if (inside && !playerInside)
            {
                playerInside = true;
                if (CameraFollow.Instance != null) CameraFollow.Instance.PushZoomOverride(targetOrthoSize);
            }
            else if (!inside && playerInside)
            {
                playerInside = false;
                if (CameraFollow.Instance != null) CameraFollow.Instance.PopZoomOverride();
            }
        }

        private void OnDisable()
        {
            if (playerInside)
            {
                playerInside = false;
                if (CameraFollow.Instance != null) CameraFollow.Instance.PopZoomOverride();
            }
        }
    }
}
