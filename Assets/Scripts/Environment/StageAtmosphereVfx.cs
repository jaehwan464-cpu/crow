using UnityEngine;

namespace CROW.Environment
{
    public enum StageAtmosphereTheme
    {
        DesertSlumSunny = 0,
        AutomotiveFactory = 1,
        MilitaryUpper = 2,
        BossHangar = 3
    }

    /// <summary>
    /// 스테이지 테마별 야외 모래먼지/햇빛, 공장 스팀·용접 스파크, 군사시설 경광등 펄스 등 대기 연출을 생성·관리합니다.
    /// </summary>
    public class StageAtmosphereVfx : MonoBehaviour
    {
        [SerializeField] private StageAtmosphereTheme theme = StageAtmosphereTheme.DesertSlumSunny;
        [SerializeField] private SpriteRenderer[] pulsingBeacons;
        [SerializeField] private Vector2 particleFollowOffset = new Vector2(0f, 1.5f);

        private Transform camTransform;
        private ParticleSystem ambientParticles;
        private static Material s_ParticleMat;

        public void Configure(StageAtmosphereTheme stageTheme, SpriteRenderer[] beacons = null)
        {
            theme = stageTheme;
            pulsingBeacons = beacons;
        }

        private void Start()
        {
            camTransform = Camera.main != null ? Camera.main.transform : null;
            CreateAmbientParticleSystem();
        }

        private void CreateAmbientParticleSystem()
        {
            var go = new GameObject("AmbientAtmosphereParticles");
            go.transform.SetParent(transform, false);
            ambientParticles = go.AddComponent<ParticleSystem>();

            var main = ambientParticles.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = theme == StageAtmosphereTheme.DesertSlumSunny ? 90 : 70;

            var emission = ambientParticles.emission;
            var shape = ambientParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;

            var vel = ambientParticles.velocityOverLifetime;
            vel.enabled = true;
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            if (theme == StageAtmosphereTheme.DesertSlumSunny)
            {
                main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 3.8f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.95f, 0.84f, 0.60f, 0.45f),
                    new Color(0.88f, 0.72f, 0.48f, 0.28f));
                emission.rateOverTime = 24f;
                shape.scale = new Vector3(24f, 10f, 1f);
                vel.x = new ParticleSystem.MinMaxCurve(-3.5f, -1.5f);
                vel.y = new ParticleSystem.MinMaxCurve(-0.3f, 0.4f);
            }
            else if (theme == StageAtmosphereTheme.AutomotiveFactory)
            {
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.4f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.4f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.11f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1.0f, 0.76f, 0.30f, 0.50f),
                    new Color(0.75f, 0.80f, 0.86f, 0.25f));
                emission.rateOverTime = 18f;
                shape.scale = new Vector3(24f, 12f, 1f);
                vel.x = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
                vel.y = new ParticleSystem.MinMaxCurve(0.6f, 1.5f);
            }
            else
            {
                main.startLifetime = new ParticleSystem.MinMaxCurve(2.0f, 3.6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.55f, 0.78f, 0.95f, 0.32f),
                    new Color(1.0f, 0.32f, 0.28f, 0.35f));
                emission.rateOverTime = 16f;
                shape.scale = new Vector3(26f, 12f, 1f);
                vel.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
                vel.y = new ParticleSystem.MinMaxCurve(0.25f, 0.8f);
            }

            var renderer = ambientParticles.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                if (s_ParticleMat == null)
                {
                    Shader sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                    if (sh == null) sh = Shader.Find("Sprites/Default");
                    if (sh != null) s_ParticleMat = new Material(sh);
                }
                if (s_ParticleMat != null) renderer.sharedMaterial = s_ParticleMat;
                renderer.sortingOrder = 28;
            }
        }

        private void LateUpdate()
        {
            if (camTransform == null && Camera.main != null)
            {
                camTransform = Camera.main.transform;
            }
            if (ambientParticles != null && camTransform != null)
            {
                ambientParticles.transform.position = new Vector3(
                    camTransform.position.x + particleFollowOffset.x,
                    camTransform.position.y + particleFollowOffset.y,
                    0f);
            }

            if (pulsingBeacons != null && pulsingBeacons.Length > 0)
            {
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * 4.5f);
                for (int i = 0; i < pulsingBeacons.Length; i++)
                {
                    var sr = pulsingBeacons[i];
                    if (sr == null) continue;
                    Color baseCol = sr.color;
                    sr.color = new Color(baseCol.r, baseCol.g, baseCol.b, pulse);
                }
            }
        }
    }
}
