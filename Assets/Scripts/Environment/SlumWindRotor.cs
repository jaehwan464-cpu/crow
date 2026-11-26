using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;

namespace CROW.Environment
{
    /// <summary>
    /// 폐차 부품 수제 풍력 터빈 로터:
    /// 통일된 모래바람 방향에 맞춰 도트 스텝 회전 애니메이션을 수행합니다.
    /// </summary>
    public class SlumWindRotor : MonoBehaviour
    {
        [SerializeField] private float degreesPerSecond = -150f;
        [SerializeField] private float pixelStepDegrees = 6f;

        private float exactAngle;

        private void Update()
        {
            float gust = 1f + 0.22f * Mathf.Sin(Time.time * 1.7f + transform.position.x * 0.3f);
            exactAngle = (exactAngle + degreesPerSecond * gust * Time.deltaTime) % 360f;
            float snapped = Mathf.Round(exactAngle / pixelStepDegrees) * pixelStepDegrees;
            transform.localRotation = Quaternion.Euler(0f, 0f, snapped);
        }
    }
}
