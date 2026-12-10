using UnityEngine;
using CROW.Player;

namespace CROW.CameraSystem
{
    [DefaultExecutionOrder(40)]
    public class CameraFollow : MonoBehaviour
    {
        private static CameraFollow instance;
        public static CameraFollow Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = Object.FindFirstObjectByType<CameraFollow>();
                }
                return instance;
            }
            private set => instance = value;
        }

        [Header("Target Settings")]
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(0f, 1.0f, -10f);

        [Header("Follow Settings")]
        [SerializeField] private float smoothTime = 0.15f;
        [SerializeField] private float defaultOrthoSize = 5.0f;
        [SerializeField] private float zoomSmoothSpeed = 4.5f;

        [Header("Arena Bounds & Framing")]
        [SerializeField] private UnityEngine.Camera targetCamera;
        [SerializeField] private bool useBounds = false;
        [SerializeField] private Vector2 boundsMin = new Vector2(101.5f, 52.30f);
        [SerializeField] private Vector2 boundsMax = new Vector2(157.5f, 68.30f);
        [SerializeField] private Transform secondaryTarget;
        [SerializeField] [Range(0f, 1f)] private float secondaryWeight = 0.35f;

        private Vector3 currentVelocity;
        private Vector3 smoothedPosition;
        private bool initializedPosition;
        private float shakeStartIntensity;
        private float currentIntensity;
        private float shakeDuration;
        private float shakeTimer;
        private float shakeAngleRad;
        private Vector2 kickVector;
        private float kickDuration;
        private float kickTimer;
        private float rollStartDeg;
        private float rollDuration;
        private float rollTimer;
        private float baseOrthoSize = 5.0f;
        private float zoomPunchDelta;
        private float zoomPunchDuration;
        private float zoomPunchTimer;
        private float targetOrthoSize = 5.0f;
        private int activeZoomZoneCount = 0;
        private bool introFocusActive;
        private Vector3 introFocusWorldPos;

        public bool UseBounds => useBounds;
        public Vector2 BoundsMin => boundsMin;
        public Vector2 BoundsMax => boundsMax;
        public Transform SecondaryTarget => secondaryTarget;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            if (targetCamera == null)
            {
                targetCamera = GetComponent<UnityEngine.Camera>();
                if (targetCamera == null) targetCamera = UnityEngine.Camera.main;
            }
            if (targetCamera != null && targetCamera.orthographic && targetCamera.orthographicSize > 0.1f)
            {
                defaultOrthoSize = targetCamera.orthographicSize;
                targetOrthoSize = defaultOrthoSize;
                baseOrthoSize = defaultOrthoSize;
            }

            FindTargetIfNeeded();
            useBounds = false;
            secondaryTarget = null;
            smoothedPosition = transform.position;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Start()
        {
            // 시작 시 카메라가 원점에서 서서히 이동하는 대신 플레이어 위치로 즉시 초기화
            SnapToTarget();
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                FindTargetIfNeeded();
                if (target == null) return;
            }

            if (targetCamera == null)
            {
                targetCamera = GetComponent<UnityEngine.Camera>();
                if (targetCamera == null) targetCamera = UnityEngine.Camera.main;
            }

            if (targetCamera != null && targetCamera.orthographic)
            {
                float desiredOrtho = activeZoomZoneCount > 0 ? targetOrthoSize : defaultOrthoSize;
                if (baseOrthoSize <= 0.1f) baseOrthoSize = defaultOrthoSize;
                if (!Mathf.Approximately(baseOrthoSize, desiredOrtho))
                {
                    baseOrthoSize = Mathf.MoveTowards(
                        baseOrthoSize,
                        desiredOrtho,
                        zoomSmoothSpeed * Time.unscaledDeltaTime);
                }

                float punchOffset = 0f;
                if (zoomPunchTimer > 0f)
                {
                    zoomPunchTimer = Mathf.Max(0f, zoomPunchTimer - Time.unscaledDeltaTime);
                    float u = zoomPunchDuration > 0.0001f ? 1f - Mathf.Clamp01(zoomPunchTimer / zoomPunchDuration) : 1f;
                    float ease = (1f - u) * (1f - u);
                    punchOffset = zoomPunchDelta * ease;
                }

                targetCamera.orthographicSize = Mathf.Max(2.2f, baseOrthoSize + punchOffset);
            }

            Vector3 focusPoint = introFocusActive ? introFocusWorldPos : target.position;
            if (!introFocusActive && secondaryTarget != null && secondaryTarget.gameObject.activeInHierarchy)
            {
                focusPoint = Vector3.Lerp(target.position, secondaryTarget.position, secondaryWeight);
            }

            Vector3 targetPosition = ClampTargetToBounds(focusPoint + (introFocusActive ? new Vector3(0f, 0f, offset.z) : offset));

            if (!initializedPosition)
            {
                smoothedPosition = targetPosition;
                initializedPosition = true;
            }

            smoothedPosition = Vector3.SmoothDamp(smoothedPosition, targetPosition, ref currentVelocity, introFocusActive ? 0.14f : smoothTime);

            if (useBounds && targetCamera != null)
            {
                if (!introFocusActive)
                {
                    float camHalfWidth = targetCamera.orthographicSize * targetCamera.aspect;
                    float minReach = target.position.x - (camHalfWidth - 0.55f);
                    float maxReach = target.position.x + (camHalfWidth - 0.55f);
                    smoothedPosition.x = Mathf.Clamp(smoothedPosition.x, minReach, maxReach);
                }
                smoothedPosition = ClampTargetToBounds(smoothedPosition);
            }

            Vector2 shakeOffset = Vector2.zero;
            if (shakeTimer > 0f)
            {
                shakeTimer -= Time.unscaledDeltaTime;
                if (shakeTimer > 0f)
                {
                    float remainingRatio = shakeDuration > 0.0001f ? Mathf.Clamp01(shakeTimer / shakeDuration) : 0f;
                    currentIntensity = shakeStartIntensity * Mathf.Pow(remainingRatio, 0.72f);
                    float rimRadius = Random.Range(0.86f, 1.0f);
                    shakeOffset = new Vector2(Mathf.Cos(shakeAngleRad), Mathf.Sin(shakeAngleRad)) * (rimRadius * currentIntensity);
                    shakeAngleRad += Random.Range(2.35f, 3.93f);
                }
                else
                {
                    shakeTimer = 0f;
                    currentIntensity = 0f;
                }
            }

            Vector2 kickOffset = Vector2.zero;
            if (kickTimer > 0f)
            {
                kickTimer = Mathf.Max(0f, kickTimer - Time.unscaledDeltaTime);
                float u = kickDuration > 0.0001f ? 1f - Mathf.Clamp01(kickTimer / kickDuration) : 1f;
                float kickEnv = (1f - u) * (1f - u);
                kickOffset = kickVector * kickEnv;
            }

            float rollZ = 0f;
            if (rollTimer > 0f)
            {
                rollTimer = Mathf.Max(0f, rollTimer - Time.unscaledDeltaTime);
                float u = rollDuration > 0.0001f ? 1f - Mathf.Clamp01(rollTimer / rollDuration) : 1f;
                float rollEnv = (1f - u) * (1f - u);
                rollZ = rollStartDeg * rollEnv;
            }

            transform.position = smoothedPosition + new Vector3(shakeOffset.x + kickOffset.x, shakeOffset.y + kickOffset.y, 0f);
            transform.rotation = Mathf.Abs(rollZ) > 0.01f ? Quaternion.Euler(0f, 0f, rollZ) : Quaternion.identity;
        }

        private Vector3 ClampTargetToBounds(Vector3 pos)
        {
            if (!useBounds || targetCamera == null) return pos;

            float camHalfHeight = targetCamera.orthographicSize;
            float camHalfWidth = camHalfHeight * targetCamera.aspect;

            float minX = boundsMin.x + camHalfWidth;
            float maxX = boundsMax.x - camHalfWidth;
            float minY = boundsMin.y + camHalfHeight;
            float maxY = boundsMax.y - camHalfHeight;

            pos.x = minX >= maxX ? (boundsMin.x + boundsMax.x) * 0.5f : Mathf.Clamp(pos.x, minX, maxX);
            pos.y = minY >= maxY ? (boundsMin.y + boundsMax.y) * 0.5f : Mathf.Clamp(pos.y, minY, maxY);
            return pos;
        }

        public void SetBounds(bool enabled, Vector2 min, Vector2 max, Transform secondary = null, float weight = 0.35f)
        {
            useBounds = enabled;
            boundsMin = min;
            boundsMax = max;
            secondaryTarget = secondary;
            secondaryWeight = Mathf.Clamp01(weight);
        }

        public void ClearBounds()
        {
            useBounds = false;
            secondaryTarget = null;
        }

        public void SetIntroCameraFocus(Vector3 worldPos)
        {
            introFocusActive = true;
            introFocusWorldPos = worldPos;
        }

        public void ClearIntroCameraFocus()
        {
            introFocusActive = false;
        }

        public void PushZoomOverride(float orthoSize)
        {
            activeZoomZoneCount++;
            targetOrthoSize = Mathf.Max(defaultOrthoSize, orthoSize);
        }

        public void PushDialogueZoom(float orthoSize)
        {
            activeZoomZoneCount++;
            targetOrthoSize = Mathf.Clamp(orthoSize, 2.5f, defaultOrthoSize);
        }

        public void PopZoomOverride()
        {
            activeZoomZoneCount = Mathf.Max(0, activeZoomZoneCount - 1);
            if (activeZoomZoneCount == 0)
            {
                targetOrthoSize = defaultOrthoSize;
            }
        }

        public void ResetZoomImmediate()
        {
            activeZoomZoneCount = 0;
            targetOrthoSize = defaultOrthoSize;
            baseOrthoSize = defaultOrthoSize;
            zoomPunchTimer = 0f;
            zoomPunchDelta = 0f;
            if (targetCamera != null && targetCamera.orthographic)
            {
                targetCamera.orthographicSize = defaultOrthoSize;
            }
        }

        public void Shake(float intensity, float duration)
        {
            intensity *= CROW.UI.GameSettingsManager.ScreenShakeScale;
            if (intensity <= 0f || duration <= 0f)
            {
                return;
            }

            // 이미 더 강한 화면 흔들림이 재생 중이면 기존 강도를 유지하고 시간만 보강
            if (shakeTimer > 0f && currentIntensity > intensity)
            {
                shakeTimer = Mathf.Max(shakeTimer, duration);
                shakeDuration = Mathf.Max(shakeDuration, shakeTimer);
                return;
            }

            shakeStartIntensity = intensity;
            currentIntensity = intensity;
            shakeDuration = duration;
            shakeTimer = duration;
            shakeAngleRad = kickTimer > 0f && kickVector.sqrMagnitude > 0.0001f
                ? Mathf.Atan2(kickVector.y, kickVector.x) + Random.Range(-0.45f, 0.45f)
                : Random.Range(0f, Mathf.PI * 2f);
        }

        public void DirectionalKick(Vector2 direction, float magnitude, float duration = 0.14f, float tiltDegrees = 0f)
        {
            float scale = CROW.UI.GameSettingsManager.ScreenShakeScale;
            magnitude *= scale;
            if (magnitude <= 0f || duration <= 0f || direction.sqrMagnitude < 0.0001f)
            {
                return;
            }

            Vector2 norm = direction.normalized;
            kickVector = norm * magnitude;
            kickDuration = duration;
            kickTimer = duration;

            if (shakeTimer > 0f)
            {
                shakeAngleRad = Mathf.Atan2(norm.y, norm.x) + Random.Range(-0.45f, 0.45f);
            }

            float scaledTilt = tiltDegrees * scale;
            if (Mathf.Abs(scaledTilt) > 0.01f)
            {
                float dirSign = Mathf.Abs(norm.x) > 0.08f ? -Mathf.Sign(norm.x) : (Random.value > 0.5f ? 1f : -1f);
                rollStartDeg = dirSign * Mathf.Abs(scaledTilt);
                rollDuration = duration;
                rollTimer = duration;
            }
        }

        public void MicroZoomPunch(float orthoDelta, float duration = 0.18f)
        {
            orthoDelta *= CROW.UI.GameSettingsManager.ScreenShakeScale;
            if (Mathf.Abs(orthoDelta) <= 0.001f || duration <= 0f)
            {
                return;
            }

            if (zoomPunchTimer > 0f && Mathf.Abs(zoomPunchDelta) > Mathf.Abs(orthoDelta))
            {
                zoomPunchTimer = Mathf.Max(zoomPunchTimer, duration);
                zoomPunchDuration = Mathf.Max(zoomPunchDuration, zoomPunchTimer);
                return;
            }

            zoomPunchDelta = orthoDelta;
            zoomPunchDuration = duration;
            zoomPunchTimer = duration;
        }

        public void SnapToTarget()
        {
            FindTargetIfNeeded();
            currentVelocity = Vector3.zero;
            shakeStartIntensity = 0f;
            currentIntensity = 0f;
            shakeDuration = 0f;
            shakeTimer = 0f;
            kickTimer = 0f;
            kickVector = Vector2.zero;
            rollTimer = 0f;
            rollStartDeg = 0f;
            zoomPunchTimer = 0f;
            zoomPunchDelta = 0f;
            transform.rotation = Quaternion.identity;

            if (target != null)
            {
                smoothedPosition = ClampTargetToBounds(target.position + offset);
                transform.position = smoothedPosition;
                initializedPosition = true;
            }
            else
            {
                smoothedPosition = transform.position;
            }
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
