using UnityEngine;
using CROW.CameraSystem;
using CROW.Player;

namespace CROW.Environment
{
    /// <summary>
    /// 2D 카메라 이동에 따라 원경·중경 배경 레이어를 시차(Parallax) 이동시키는 컴포넌트.
    /// </summary>
    [DefaultExecutionOrder(30)]
    public class ParallaxLayer : MonoBehaviour
    {
        [SerializeField] private Vector2 parallaxFactor = new Vector2(0.85f, 0.90f);
        [SerializeField] private bool lockYToCamera = false;
        [SerializeField] private float yOffsetFromCamera = 0f;
        [SerializeField] private bool ignoreJumpOscillation = false;
        [SerializeField] private float jumpApexIgnoreHeight = 4.5f;
        [SerializeField] private float verticalFollowSmoothTime = 0.22f;

        private Transform camTransform;
        private CameraFollow cameraFollow;
        private PlayerMovement playerMovement;
        private Vector3 startPos;
        private Vector3 camStartPos;
        private float startPlayerY;
        private float anchorPlayerY;
        private float smoothedCamY;
        private float camYVelocity;
        private Vector3 lastCamPos;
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
            cameraFollow = cam.GetComponent<CameraFollow>();
            playerMovement = FindFirstObjectByType<PlayerMovement>();

            startPos = transform.position;
            camStartPos = camTransform.position;
            lastCamPos = camStartPos;

            if (playerMovement != null)
            {
                startPlayerY = playerMovement.transform.position.y;
                anchorPlayerY = startPlayerY;
            }
            smoothedCamY = camStartPos.y;
            camYVelocity = 0f;
            initialized = true;
        }

        private void LateUpdate()
        {
            if (!initialized)
            {
                TryInit();
                if (!initialized) return;
            }

            Vector3 camPos = camTransform.position;
            float camDeltaX = camPos.x - camStartPos.x;

            float effectiveCamY = camPos.y;
            if (ignoreJumpOscillation)
            {
                if (playerMovement == null)
                {
                    playerMovement = FindFirstObjectByType<PlayerMovement>();
                    if (playerMovement != null)
                    {
                        startPlayerY = playerMovement.transform.position.y;
                        anchorPlayerY = startPlayerY;
                    }
                }

                // 체크포인트 리셋 등으로 카메라가 크게 순간이동하면 기준 Y도 즉시 동기화
                if ((camPos - lastCamPos).sqrMagnitude > 16f)
                {
                    if (playerMovement != null) anchorPlayerY = playerMovement.transform.position.y;
                    smoothedCamY = camPos.y;
                    camYVelocity = 0f;
                }

                if (playerMovement != null)
                {
                    float py = playerMovement.transform.position.y;
                    if (playerMovement.IsGrounded)
                    {
                        anchorPlayerY = py;
                    }
                    else
                    {
                        // 일반 점프 구간(0 ~ jumpApexIgnoreHeight)에서는 지면 기준 높이를 유지하고,
                        // 더 낮은 구덩이로 낙하하거나 점프 한계 이상으로 고지대에 오를 때만 추적
                        if (py < anchorPlayerY - 0.5f)
                        {
                            anchorPlayerY = py + 0.5f;
                        }
                        else if (py > anchorPlayerY + jumpApexIgnoreHeight)
                        {
                            anchorPlayerY = py - jumpApexIgnoreHeight;
                        }
                    }

                    float targetCamY = camStartPos.y + (anchorPlayerY - startPlayerY);
                    if (cameraFollow != null && cameraFollow.UseBounds && Camera.main != null && Camera.main.orthographic)
                    {
                        float halfH = Camera.main.orthographicSize;
                        float minY = cameraFollow.BoundsMin.y + halfH;
                        float maxY = cameraFollow.BoundsMax.y - halfH;
                        targetCamY = minY >= maxY ? (cameraFollow.BoundsMin.y + cameraFollow.BoundsMax.y) * 0.5f : Mathf.Clamp(targetCamY, minY, maxY);
                    }

                    smoothedCamY = Mathf.SmoothDamp(smoothedCamY, targetCamY, ref camYVelocity, verticalFollowSmoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
                    effectiveCamY = smoothedCamY;
                }
            }

            lastCamPos = camPos;

            float camDeltaY = effectiveCamY - camStartPos.y;
            float newX = startPos.x + camDeltaX * parallaxFactor.x;
            float newY = lockYToCamera
                ? effectiveCamY + yOffsetFromCamera
                : startPos.y + camDeltaY * parallaxFactor.y;

            transform.position = new Vector3(newX, newY, startPos.z);
        }
    }
}
