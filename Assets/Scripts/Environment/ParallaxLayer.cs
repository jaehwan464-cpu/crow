using UnityEngine;

namespace CROW.Environment
{
    /// <summary>
    /// 2D 카메라 이동에 따라 원경·중경 배경 레이어를 시차(Parallax) 이동시키는 컴포넌트.
    /// </summary>
    public class ParallaxLayer : MonoBehaviour
    {
        [SerializeField] private Vector2 parallaxFactor = new Vector2(0.85f, 0.90f);
        [SerializeField] private bool lockYToCamera = false;
        [SerializeField] private float yOffsetFromCamera = 0f;

        private Transform camTransform;
        private Vector3 startPos;
        private Vector3 camStartPos;
        private bool initialized;

        public void Configure(Vector2 factor, bool lockY = false, float yOffset = 0f)
        {
            parallaxFactor = factor;
            lockYToCamera = lockY;
            yOffsetFromCamera = yOffset;
        }

        private void Start()
        {
            TryInit();
        }

        private void TryInit()
        {
            if (initialized) return;
            var cam = Camera.main;
            if (cam == null) return;
            camTransform = cam.transform;
            startPos = transform.position;
            camStartPos = camTransform.position;
            initialized = true;
        }

        private void LateUpdate()
        {
            if (!initialized)
            {
                TryInit();
                if (!initialized) return;
            }

            Vector3 camDelta = camTransform.position - camStartPos;
            float newX = startPos.x + camDelta.x * parallaxFactor.x;
            float newY = lockYToCamera
                ? camTransform.position.y + yOffsetFromCamera
                : startPos.y + camDelta.y * parallaxFactor.y;

            transform.position = new Vector3(newX, newY, startPos.z);
        }
    }
}
