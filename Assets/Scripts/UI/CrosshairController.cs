using UnityEngine;
using UnityEngine.InputSystem;

namespace CROW.UI
{
    [DefaultExecutionOrder(100)]
    public class CrosshairController : MonoBehaviour
    {
        [Header("Tracking Settings")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private float worldZ = -0.5f;

        private void Start()
        {
            Cursor.visible = false;
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            SyncToMouseWorldPosition();
        }

        private void OnEnable()
        {
            if (Application.isPlaying)
            {
                Cursor.visible = false;
            }
        }

        private void OnDisable()
        {
            if (Application.isPlaying)
            {
                Cursor.visible = true;
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && Application.isPlaying && isActiveAndEnabled)
            {
                Cursor.visible = false;
            }
        }

        private void Update()
        {
            SyncToMouseWorldPosition();
        }

        private void LateUpdate()
        {
            // CameraFollow의 LateUpdate 이후 최종 카메라 좌표 기준으로 한 번 더 보정하여 프레임 지연 제거
            SyncToMouseWorldPosition();
        }

        private void SyncToMouseWorldPosition()
        {
            if (Mouse.current == null)
            {
                return;
            }

            if (targetCamera == null)
            {
                targetCamera = Camera.main;
                if (targetCamera == null)
                {
                    return;
                }
            }

            Vector2 mouseScreenPos = Mouse.current.position.ReadValue();
            float depthFromCamera = worldZ - targetCamera.transform.position.z;
            Vector3 worldPos = targetCamera.ScreenToWorldPoint(new Vector3(mouseScreenPos.x, mouseScreenPos.y, depthFromCamera));
            worldPos.z = worldZ;
            transform.position = worldPos;
        }
    }
}
