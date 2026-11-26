using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;

namespace CROW.Environment
{
    /// <summary>
    /// 지면 낮게 흐르는 모래 입자:
    /// 발목~무릎 높이로 바닥을 스쳐 지나가는 1x1px 모래바람 파티클을 생성합니다.
    /// </summary>
    public class SlumDesertWindVfx : MonoBehaviour
    {
        private static Texture2D s_SandDotTex;

        private void Start()
        {
            BuildParticleSystem();
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                transform.position = new Vector3(cam.transform.position.x, Mathf.Max(0f, cam.transform.position.y - 2.2f), 0f);
            }
        }

        private void BuildParticleSystem()
        {
            if (s_SandDotTex == null)
            {
                s_SandDotTex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
                s_SandDotTex.SetPixel(0, 0, Color.white);
                s_SandDotTex.Apply();
            }

            ParticleSystem ps = GetComponent<ParticleSystem>();
            if (ps == null) ps = gameObject.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.065f);
            main.maxParticles = 140;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.86f, 0.76f, 0.58f, 0.38f),
                new Color(0.94f, 0.86f, 0.70f, 0.62f));

            var emission = ps.emission;
            emission.rateOverTime = 48f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(26f, 2.4f, 0.1f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(5.5f, 9.2f);
            vel.y = new ParticleSystem.MinMaxCurve(0.15f, 0.65f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var psr = GetComponent<ParticleSystemRenderer>();
            psr.sortingOrder = 14;
            Shader sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh != null)
            {
                Material mat = new Material(sh);
                mat.mainTexture = s_SandDotTex;
                psr.material = mat;
            }
            ps.Play();
        }
    }
}
