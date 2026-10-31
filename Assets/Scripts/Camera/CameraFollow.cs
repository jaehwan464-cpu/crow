using UnityEngine;
using CROW.Player;

namespace CROW.CameraSystem
{
    public class CameraFollow : MonoBehaviour
    {
        [Header("Target Settings")]
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(0f, 1.0f, -10f);

        [Header("Follow Settings")]
        [SerializeField] private float smoothTime = 0.15f;

        private Vector3 currentVelocity;

        private void Awake()
        {
            FindTargetIfNeeded();
        }

        private void Start()
        {
            // 시작 시 카메라가 원점에서 서서히 이동하는 대신 플레이어 위치로 즉시 초기화
            if (target != null)
            {
                transform.position = target.position + offset;
            }
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                FindTargetIfNeeded();
                if (target == null) return;
            }

            Vector3 targetPosition = target.position + offset;
            transform.position = Vector3.SmoothDamp(transform.position, targetPosition, ref currentVelocity, smoothTime);
        }

        private void FindTargetIfNeeded()
        {
            if (target != null) return;

            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null)
            {
                target = playerObj.transform;
                return;
            }

            PlayerMovement movement = Object.FindFirstObjectByType<PlayerMovement>();
            if (movement != null)
            {
                target = movement.transform;
            }
        }
    }
}
