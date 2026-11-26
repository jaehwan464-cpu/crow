using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;

namespace CROW.Environment
{
    /// <summary>
    /// 파열된 대형 송수관 (고압 증기 분출):
    /// 주기적으로 하얀 폐열 증기 도트 루프 애니메이션(Steam_0..3)을 분출합니다.
    /// </summary>
    public class SlumSteamVent : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Sprite[] steamFrames;
        [SerializeField] private float animFps = 9f;
        [SerializeField] private float activeDuration = 2.6f;
        [SerializeField] private float cooldownDuration = 1.4f;
        [SerializeField] private float phaseOffset = 0f;

        private float cycleTimer;
        private float frameTimer;
        private int frameIndex;
        private Vector3 baseScale = Vector3.one;

        public void Configure(SpriteRenderer sr, Sprite[] frames, float offset = 0f)
        {
            spriteRenderer = sr;
            steamFrames = frames;
            phaseOffset = offset;
        }

        private void Awake()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            baseScale = transform.localScale;
            cycleTimer = phaseOffset;
        }

        private void Update()
        {
            if (spriteRenderer == null || steamFrames == null || steamFrames.Length == 0) return;

            float totalCycle = Mathf.Max(0.5f, activeDuration + cooldownDuration);
            cycleTimer = (cycleTimer + Time.deltaTime) % totalCycle;

            if (cycleTimer <= activeDuration)
            {
                spriteRenderer.enabled = true;
                frameTimer += Time.deltaTime * animFps;
                frameIndex = Mathf.FloorToInt(frameTimer) % steamFrames.Length;
                spriteRenderer.sprite = steamFrames[frameIndex];

                float t = cycleTimer / activeDuration;
                float env = t < 0.15f ? (t / 0.15f) : (t > 0.78f ? (1f - (t - 0.78f) / 0.22f) : 1f);
                env = Mathf.Clamp01(env);
                Color c = spriteRenderer.color;
                c.a = 0.88f * env;
                spriteRenderer.color = c;
                transform.localScale = new Vector3(baseScale.x * (0.92f + 0.12f * env), baseScale.y * (0.75f + 0.28f * env), baseScale.z);
            }
            else
            {
                spriteRenderer.enabled = false;
            }
        }
    }
}
