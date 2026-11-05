using UnityEngine;

namespace CROW.Player
{
    public class DashSlashIndicator : MonoBehaviour
    {
        private LineRenderer rangeCircleRenderer;
        private LineRenderer aimLineRenderer;
        private LineRenderer targetReticleRenderer;

        private GameObject rangeCircleObj;
        private GameObject aimLineObj;
        private GameObject targetReticleObj;

        private Material lineMaterial;
        private readonly int circleSegments = 50;

        private readonly Color normalLineColor = new Color(0.15f, 0.9f, 1f, 0.85f);
        private readonly Color targetLineColor = new Color(1f, 0.25f, 0.25f, 0.95f);
        private readonly Color circleColor = new Color(0.15f, 0.9f, 1f, 0.3f);
        private readonly Color reticleColor = new Color(1f, 0.2f, 0.2f, 0.95f);

        private void Awake()
        {
            EnsureResources();
        }

        private void EnsureResources()
        {
            if (lineMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                lineMaterial = new Material(shader != null ? shader : Shader.Find("Hidden/Internal-Colored"));
            }

            if (rangeCircleObj == null)
            {
                rangeCircleObj = new GameObject("DashSlash_RangeCircle");
                rangeCircleObj.transform.SetParent(transform, false);
                rangeCircleRenderer = rangeCircleObj.AddComponent<LineRenderer>();
                ConfigureLineRenderer(rangeCircleRenderer, 0.035f, circleColor, true);
                rangeCircleRenderer.positionCount = circleSegments;
                rangeCircleObj.SetActive(false);
            }

            if (aimLineObj == null)
            {
                aimLineObj = new GameObject("DashSlash_AimLine");
                aimLineObj.transform.SetParent(transform, false);
                aimLineRenderer = aimLineObj.AddComponent<LineRenderer>();
                ConfigureLineRenderer(aimLineRenderer, 0.05f, normalLineColor, false);
                aimLineRenderer.positionCount = 2;
                aimLineObj.SetActive(false);
            }

            if (targetReticleObj == null)
            {
                targetReticleObj = new GameObject("DashSlash_TargetReticle");
                targetReticleObj.transform.SetParent(transform, false);
                targetReticleRenderer = targetReticleObj.AddComponent<LineRenderer>();
                ConfigureLineRenderer(targetReticleRenderer, 0.045f, reticleColor, true);
                targetReticleRenderer.positionCount = 4;
                targetReticleObj.SetActive(false);
            }
        }

        private void ConfigureLineRenderer(LineRenderer lr, float width, Color color, bool loop)
        {
            lr.material = lineMaterial;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = color;
            lr.endColor = color;
            lr.loop = loop;
            lr.useWorldSpace = true;
            lr.sortingOrder = 30;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
        }

        public void SetVisible(bool visible)
        {
            EnsureResources();
            if (rangeCircleObj != null) rangeCircleObj.SetActive(visible);
            if (aimLineObj != null) aimLineObj.SetActive(visible);
            if (!visible && targetReticleObj != null) targetReticleObj.SetActive(false);
        }

        public void UpdateAim(Vector2 playerCenter, Vector2 targetPos, float maxRange, bool hasTarget, Vector2 targetEnemyPos)
        {
            EnsureResources();

            // 1. Draw Range Circle around playerCenter
            if (rangeCircleObj != null && rangeCircleRenderer != null)
            {
                if (!rangeCircleObj.activeSelf) rangeCircleObj.SetActive(true);
                float angleStep = 360f / circleSegments;
                for (int i = 0; i < circleSegments; i++)
                {
                    float rad = Mathf.Deg2Rad * (i * angleStep);
                    Vector3 pt = new Vector3(playerCenter.x + Mathf.Cos(rad) * maxRange, playerCenter.y + Mathf.Sin(rad) * maxRange, -0.1f);
                    rangeCircleRenderer.SetPosition(i, pt);
                }
            }

            // 2. Draw Aim Line from player to targetPos
            if (aimLineObj != null && aimLineRenderer != null)
            {
                if (!aimLineObj.activeSelf) aimLineObj.SetActive(true);
                aimLineRenderer.SetPosition(0, new Vector3(playerCenter.x, playerCenter.y, -0.15f));
                aimLineRenderer.SetPosition(1, new Vector3(targetPos.x, targetPos.y, -0.15f));

                Color currentLineColor = hasTarget ? targetLineColor : normalLineColor;
                aimLineRenderer.startColor = currentLineColor;
                aimLineRenderer.endColor = currentLineColor;
            }

            // 3. Draw Target Reticle (Diamond around enemy)
            if (targetReticleObj != null && targetReticleRenderer != null)
            {
                if (hasTarget)
                {
                    if (!targetReticleObj.activeSelf) targetReticleObj.SetActive(true);
                    float size = 0.38f;
                    float spin = Time.unscaledTime * 140f;
                    Vector3 center = new Vector3(targetEnemyPos.x, targetEnemyPos.y, -0.2f);

                    for (int i = 0; i < 4; i++)
                    {
                        float rad = Mathf.Deg2Rad * (spin + i * 90f);
                        Vector3 offset = new Vector3(Mathf.Cos(rad) * size, Mathf.Sin(rad) * size, 0f);
                        targetReticleRenderer.SetPosition(i, center + offset);
                    }
                }
                else
                {
                    if (targetReticleObj.activeSelf) targetReticleObj.SetActive(false);
                }
            }
        }

        private void OnDestroy()
        {
            if (rangeCircleObj != null) Destroy(rangeCircleObj);
            if (aimLineObj != null) Destroy(aimLineObj);
            if (targetReticleObj != null) Destroy(targetReticleObj);
            if (lineMaterial != null) Destroy(lineMaterial);
        }
    }
}
