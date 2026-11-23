using UnityEngine;

namespace CROW.Environment
{
    /// <summary>
    /// 두 월드 좌표 사이에 처진 전선·케이블·체인 곡선(포물선)을 도트 라인으로 렌더링합니다.
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public class PowerWireRenderer : MonoBehaviour
    {
        private static Material s_WireMat;

        public void BuildWire(Vector3 startWorld, Vector3 endWorld, float sag = 0.65f, float width = 0.045f, Color? color = null, int sortingOrder = -4)
        {
            var lr = GetComponent<LineRenderer>();
            if (lr == null) return;

            if (s_WireMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                if (sh != null) s_WireMat = new Material(sh);
            }
            if (s_WireMat != null) lr.sharedMaterial = s_WireMat;

            Color c = color ?? new Color(0.14f, 0.12f, 0.11f, 0.92f);
            lr.useWorldSpace = true;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = c;
            lr.endColor = c;
            lr.sortingOrder = sortingOrder;

            const int segs = 12;
            lr.positionCount = segs + 1;
            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                Vector3 p = Vector3.Lerp(startWorld, endWorld, t);
                p.y -= 4f * sag * t * (1f - t);
                lr.SetPosition(i, p);
            }
        }
    }
}
