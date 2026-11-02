using UnityEngine;
using UnityEngine.InputSystem;

namespace CROW.UI
{
    [DefaultExecutionOrder(100)]
    public class CrosshairController : MonoBehaviour
    {
        [Header("Hardware Cursor Settings")]
        [SerializeField] private Texture2D cursorTexture;
        [SerializeField] private Vector2 hotspot = new Vector2(16f, 16f);
        [SerializeField] private bool hideWorldMesh = true;

        [Header("Tracking Settings (Optional World Tracking)")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private float worldZ = -0.5f;

        public Texture2D CursorTexture
        {
            get => cursorTexture;
            set
            {
                cursorTexture = value;
                ApplyCustomCursor();
            }
        }

        private void Start()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            if (hideWorldMesh)
            {
                // 하드웨어 커서와 이중으로 겹쳐 보이지 않도록 자식 메쉬 렌더러 숨김
                var meshRenderers = GetComponentsInChildren<MeshRenderer>();
                for (int i = 0; i < meshRenderers.Length; i++)
                {
                    meshRenderers[i].enabled = false;
                }
            }

            ApplyCustomCursor();
            SyncToMouseWorldPosition();
        }

        private void OnEnable()
        {
            if (Application.isPlaying)
            {
                ApplyCustomCursor();
            }
        }

        private void OnDisable()
        {
            if (Application.isPlaying)
            {
                ResetCursor();
            }
        }

        private void OnDestroy()
        {
            ResetCursor();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && Application.isPlaying && isActiveAndEnabled)
            {
                ApplyCustomCursor();
            }
        }

        private void Update()
        {
            SyncToMouseWorldPosition();
        }

        private void LateUpdate()
        {
            SyncToMouseWorldPosition();
        }

        public void ApplyCustomCursor()
        {
            if (cursorTexture != null)
            {
                Cursor.SetCursor(cursorTexture, hotspot, CursorMode.Auto);
            }
            Cursor.visible = true;
        }

        public void ResetCursor()
        {
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            Cursor.visible = true;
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
