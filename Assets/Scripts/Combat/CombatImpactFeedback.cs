using System.Collections.Generic;
using UnityEngine;
using CROW.CameraSystem;

namespace CROW.Combat
{
    /// <summary>
    /// 적 처치 타격감(방향성 참격선·충격 링·역경직·카메라 셰이크·처단 SFX)과
    /// 플레이어 피격감(붉은 화면 비네트·글리치·이명/충격 SFX·체력 위험 맥동)을 통합 관리하는 전투 피드백 허브.
    /// </summary>
    public class CombatImpactFeedback : MonoBehaviour
    {
        private static CombatImpactFeedback instance;
        public static CombatImpactFeedback Instance
        {
            get
            {
                if (instance == null && Application.isPlaying)
                {
                    instance = Object.FindFirstObjectByType<CombatImpactFeedback>();
                    if (instance == null)
                    {
                        var go = new GameObject("CombatImpactFeedback_Runtime");
                        DontDestroyOnLoad(go);
                        instance = go.AddComponent<CombatImpactFeedback>();
                    }
                }
                return instance;
            }
        }

        private static readonly List<SlashStreakVfx> s_StreakPool = new List<SlashStreakVfx>(16);
        private static readonly List<ShockRingVfx> s_RingPool = new List<ShockRingVfx>(16);
        private static Material s_UnlitMat;
        private static Texture2D s_SolidTex;
        private static Texture2D s_VignetteTex;

        private static AudioClip s_HitSliceClip;
        private static AudioClip s_KillCleaveClip;
        private static AudioClip s_PlayerHurtClip;
        private static AudioClip s_PlayerLethalClip;

        private AudioSource sfxSource;

        private int lastHitFrame = -1;
        private int lastKillFrame = -1;
        private int lastHurtFrame = -1;

        private float killFlashTimer;
        private float killFlashDuration = 0.065f;
        private Color killFlashColor = Color.white;

        private float hurtVignetteTimer;
        private float hurtVignetteDuration = 0.42f;
        private float hurtGlitchTimer;
        private bool criticalLowHealth;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            instance = null;
            s_StreakPool.Clear();
            s_RingPool.Clear();
            s_UnlitMat = null;
            s_SolidTex = null;
            s_VignetteTex = null;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            DontDestroyOnLoad(gameObject);
            EnsureAudio();
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        private void EnsureAudio()
        {
            if (sfxSource == null)
            {
                sfxSource = GetComponent<AudioSource>();
                if (sfxSource == null) sfxSource = gameObject.AddComponent<AudioSource>();
                sfxSource.playOnAwake = false;
                sfxSource.spatialBlend = 0f;
                sfxSource.volume = 0.62f;
                sfxSource.outputAudioMixerGroup = CROW.Audio.SfxManager.GetMixerGroup("SFX_Combat");
            }
            if (s_HitSliceClip == null) s_HitSliceClip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.HitSlice) ?? CreateCombatClip("HitSlice", 980f, 240f, 0.068f, 0.34f, 0.25f, 11);
            if (s_KillCleaveClip == null) s_KillCleaveClip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.KillCleave) ?? CreateCombatClip("KillCleave", 1420f, 46f, 0.19f, 0.56f, 0.46f, 37);
            if (s_PlayerHurtClip == null) s_PlayerHurtClip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.PlayerHurt) ?? CreateCombatClip("PlayerHurt", 210f, 48f, 0.20f, 0.60f, 0.50f, 73);
            if (s_PlayerLethalClip == null) s_PlayerLethalClip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.PlayerHurt) ?? CreateCombatClip("PlayerLethal", 140f, 32f, 0.32f, 0.68f, 0.55f, 99);
        }

        private static AudioClip CreateCombatClip(string name, float fStart, float fEnd, float duration, float gain, float noiseMix, int seed)
        {
            const int sr = 22050;
            int samples = Mathf.Max(128, Mathf.RoundToInt(sr * duration));
            float[] data = new float[samples];
            float phase = 0f;
            float subPhase = 0f;
            System.Random rng = new System.Random(seed);
            for (int i = 0; i < samples; i++)
            {
                float u = i / (float)(samples - 1);
                float freq = Mathf.Lerp(fStart, fEnd, Mathf.Pow(u, 0.55f));
                phase += (2f * Mathf.PI * freq) / sr;
                subPhase += (2f * Mathf.PI * (freq * 0.42f)) / sr;

                float env = Mathf.Pow(1f - u, 1.55f);
                float body = Mathf.Sign(Mathf.Sin(phase)) * 0.50f + Mathf.Sin(subPhase) * 0.50f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float mix = Mathf.Lerp(body, noise, noiseMix * (1f - u * 0.4f));
                data[i] = Mathf.Clamp(mix * env * gain, -0.95f, 0.95f);
            }
            AudioClip clip = AudioClip.Create(name, samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void PlaySfx(AudioClip clip, float pitchMin, float pitchMax, float volumeScale = 1f, Vector2? worldPos = null)
        {
            if (!Application.isPlaying || clip == null) return;
            if (CROW.Audio.SfxManager.Instance != null)
            {
                CROW.Audio.SfxManager.PlayClip(clip, volumeScale, pitchMin, pitchMax, worldPos, "SFX_Combat", respectSlowMoPitch: false);
                return;
            }
            EnsureAudio();
            sfxSource.pitch = Random.Range(pitchMin, pitchMax);
            sfxSource.PlayOneShot(clip, volumeScale * CROW.UI.GameSettingsManager.EffectiveSfxGain);
        }

        public static void PlayEnemyHitImpact(Vector2 hitPoint, Vector2 hitDir, Color accentColor, bool isKill)
        {
            if (!Application.isPlaying) return;
            var fb = Instance;
            if (fb == null) return;

            Vector2 dir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : Vector2.right;

            if (isKill)
            {
                fb.TriggerEnemyKillVfxAndPunch(hitPoint, dir, accentColor);
            }
            else
            {
                Hitbox.SpawnSparkEffect(hitPoint, Color.Lerp(accentColor, Color.white, 0.45f), 0.70f, 0.14f);
                SpawnSlashStreak(hitPoint, dir, Color.Lerp(accentColor, Color.white, 0.35f), 1.45f, 0.085f, 0.10f);

                if (fb.lastHitFrame != Time.frameCount)
                {
                    fb.lastHitFrame = Time.frameCount;
                    if (TimeController.Instance != null) TimeController.Instance.DoHitStop(0.048f, 0.015f, 0f);
                    if (CameraFollow.Instance != null)
                    {
                        CameraFollow.Instance.Shake(0.42f, 0.14f);
                        CameraFollow.Instance.DirectionalKick(dir, 0.28f, 0.13f, 1.2f);
                    }
                    fb.PlaySfx(s_HitSliceClip, 0.94f, 1.08f, 0.85f, hitPoint);
                }
            }
        }

        public static void PlayBossOverloadHitImpact(Vector2 hitPoint, Vector2 hitDir)
        {
            if (!Application.isPlaying) return;
            var fb = Instance;
            if (fb == null) return;

            Vector2 dir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : Vector2.right;
            Vector2 crossDir = new Vector2(-dir.y, dir.x);
            Color ovlMagenta = new Color(1.00f, 0.22f, 0.66f, 1f);
            Color ovlCyan = new Color(0.24f, 0.96f, 1.00f, 1f);

            Hitbox.SpawnSparkEffect(hitPoint, ovlMagenta, 1.28f, 0.20f, SparkKind.Skill);
            Hitbox.SpawnSparkEffect(hitPoint + dir * 0.14f, Color.Lerp(ovlCyan, Color.white, 0.45f), 0.95f, 0.16f);
            SpawnSlashStreak(hitPoint, dir, Color.white, 3.60f, 0.12f, 0.14f);
            SpawnSlashStreak(hitPoint, dir, ovlMagenta, 4.10f, 0.07f, 0.17f);
            SpawnSlashStreak(hitPoint, crossDir, ovlCyan, 2.35f, 0.06f, 0.13f);
            SpawnShockRing(hitPoint, Color.Lerp(ovlMagenta, ovlCyan, 0.35f), 1.85f, 0.20f);

            if (fb.lastHitFrame != Time.frameCount)
            {
                fb.lastHitFrame = Time.frameCount;
                fb.lastKillFrame = Time.frameCount;
                fb.killFlashColor = new Color(1.00f, 0.36f, 0.76f, 1f);
                fb.killFlashDuration = 0.055f;
                fb.killFlashTimer = fb.killFlashDuration;

                if (TimeController.Instance != null)
                {
                    TimeController.Instance.DoHitStop(0.088f, 0.01f, 0f);
                }
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.Shake(0.48f, 0.20f);
                    CameraFollow.Instance.DirectionalKick(dir, 0.40f, 0.15f, 1.8f);
                    CameraFollow.Instance.MicroZoomPunch(-0.19f, 0.18f);
                }
                fb.PlaySfx(s_KillCleaveClip, 0.96f, 1.06f, 1.0f, hitPoint);
            }
        }

        private void TriggerEnemyKillVfxAndPunch(Vector2 hitPoint, Vector2 dir, Color accentColor)
        {
            // Spawn crisp per-enemy visual bursts even during multi-kill Dash Slashes
            Color sparkCol = Color.Lerp(accentColor, Color.white, 0.30f);
            Hitbox.SpawnSparkEffect(hitPoint, sparkCol, 1.15f, 0.18f);
            SpawnSlashStreak(hitPoint, dir, Color.white, 2.55f, 0.125f, 0.12f);
            SpawnSlashStreak(hitPoint, dir, accentColor, 3.05f, 0.075f, 0.15f);
            // Iconic Katana ZERO long razor cut line slicing through the body
            SpawnSlashStreak(hitPoint, dir, new Color(0.95f, 0.99f, 1f, 0.96f), 4.95f, 0.045f, 0.14f);
            SpawnShockRing(hitPoint, Color.Lerp(accentColor, Color.white, 0.4f), 1.55f, 0.16f);

            // Gate global time/camera/sound once per frame
            if (lastKillFrame != Time.frameCount)
            {
                lastKillFrame = Time.frameCount;
                killFlashColor = Color.Lerp(accentColor, Color.white, 0.65f);
                killFlashDuration = 0.072f;
                killFlashTimer = killFlashDuration;

                if (TimeController.Instance != null)
                {
                    // Crisp HitStop freeze -> instant explosive 1.0x snap so corpse & blood fly fast
                    TimeController.Instance.DoHitStop(0.070f, 0.01f, 0f);
                }
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.Shake(0.65f, 0.21f);
                    CameraFollow.Instance.DirectionalKick(dir, 0.42f, 0.16f, 2.0f);
                    CameraFollow.Instance.MicroZoomPunch(-0.22f, 0.19f);
                }
                PlaySfx(s_KillCleaveClip, 0.92f, 1.06f, 1.0f, hitPoint);
            }
        }

        public static void PlayPlayerDamageFeedback(Vector2 hitOrigin, Vector2 hitDir, bool isLethal, int currentHp, int maxHp)
        {
            if (!Application.isPlaying) return;
            var fb = Instance;
            if (fb == null) return;

            Vector2 dir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : Vector2.left;
            Color electricCyan = new Color(0.22f, 0.94f, 1.0f, 1f);
            Color hotAmber = new Color(1.0f, 0.78f, 0.28f, 1f);
            Color crimson = new Color(1.0f, 0.14f, 0.24f, 1f);

            // Mechanical body impact: electric short-circuit sparks & metallic arcs instead of blood
            Hitbox.SpawnSparkEffect(hitOrigin, Color.Lerp(electricCyan, Color.white, 0.40f), isLethal ? 1.25f : 0.96f, 0.22f, SparkKind.Hurt);
            Hitbox.SpawnSparkEffect(hitOrigin + dir * 0.22f + Vector2.up * 0.14f, hotAmber, isLethal ? 0.85f : 0.65f, 0.18f, SparkKind.Hurt);
            Hitbox.SpawnSparkEffect(hitOrigin + dir * 0.10f - Vector2.up * 0.14f, electricCyan, isLethal ? 0.74f : 0.56f, 0.16f, SparkKind.Hurt);
            SpawnSlashStreak(hitOrigin, dir, electricCyan, isLethal ? 2.45f : 1.85f, 0.11f, 0.14f);
            SpawnSlashStreak(hitOrigin, new Vector2(dir.x, -dir.y), hotAmber, isLethal ? 1.95f : 1.45f, 0.07f, 0.12f);
            SpawnShockRing(hitOrigin, electricCyan, isLethal ? 1.85f : 1.38f, 0.20f);
            if (isLethal)
            {
                SpawnShockRing(hitOrigin, crimson, 2.35f, 0.24f);
            }

            fb.hurtVignetteDuration = isLethal ? 0.65f : 0.42f;
            fb.hurtVignetteTimer = fb.hurtVignetteDuration;
            fb.hurtGlitchTimer = isLethal ? 0.26f : 0.16f;
            fb.criticalLowHealth = !isLethal && currentHp > 0 && currentHp <= 1;

            if (fb.lastHurtFrame != Time.frameCount)
            {
                fb.lastHurtFrame = Time.frameCount;
                if (TimeController.Instance != null)
                {
                    TimeController.Instance.DoHitStop(isLethal ? 0.14f : 0.09f, 0.02f, isLethal ? 0.22f : 0.14f, 0.22f);
                }
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.Shake(isLethal ? 0.78f : 0.56f, isLethal ? 0.30f : 0.22f);
                    CameraFollow.Instance.DirectionalKick(dir, isLethal ? 0.48f : 0.34f, 0.18f, isLethal ? 2.4f : 1.6f);
                }
                fb.PlaySfx(isLethal ? s_PlayerLethalClip : s_PlayerHurtClip, isLethal ? 0.80f : 0.94f, isLethal ? 0.88f : 1.05f, isLethal ? 1.05f : 0.95f, hitOrigin);
            }
        }

        public static void UpdatePlayerCriticalHealth(int currentHp, bool isDead)
        {
            if (instance == null) return;
            instance.criticalLowHealth = !isDead && currentHp > 0 && currentHp <= 1;
            if (!isDead && currentHp >= 2)
            {
                instance.criticalLowHealth = false;
            }
        }

        public static void ResetScreenEffects()
        {
            if (instance == null) return;
            instance.killFlashTimer = 0f;
            instance.hurtVignetteTimer = 0f;
            instance.hurtGlitchTimer = 0f;
            instance.criticalLowHealth = false;
        }

        public static void SpawnSlashStreak(Vector2 position, Vector2 direction, Color color, float length = 2.1f, float thickness = 0.11f, float duration = 0.12f)
        {
            if (!Application.isPlaying) return;
            SlashStreakVfx vfx = null;
            for (int i = 0; i < s_StreakPool.Count; i++)
            {
                if (s_StreakPool[i] != null && !s_StreakPool[i].gameObject.activeSelf)
                {
                    vfx = s_StreakPool[i];
                    break;
                }
            }
            if (vfx == null)
            {
                var go = new GameObject("CombatSlashStreak_VFX");
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sharedMaterial = GetSharedUnlitMaterial();
                sr.sortingOrder = 28;
                vfx = go.AddComponent<SlashStreakVfx>();
                vfx.CachedRenderer = sr;
                s_StreakPool.Add(vfx);
            }

            Vector2 dir = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector2.right;
            float baseAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            float tiltedAngle = baseAngle + Random.Range(-16f, 16f);

            Sprite[] streakFrames = CrowSpriteVfxRegistry.Instance != null
                ? CrowSpriteVfxRegistry.Instance.cyborgSlashStreakFrames
                : null;

            vfx.transform.position = new Vector3(position.x, position.y, -0.25f);
            vfx.transform.rotation = Quaternion.Euler(0f, 0f, tiltedAngle);
            vfx.gameObject.SetActive(true);
            vfx.Init(streakFrames, color, length, thickness, duration);
        }

        public static void SpawnShockRing(Vector2 position, Color color, float maxScale = 1.4f, float duration = 0.18f)
        {
            if (!Application.isPlaying) return;
            ShockRingVfx vfx = null;
            for (int i = 0; i < s_RingPool.Count; i++)
            {
                if (s_RingPool[i] != null && !s_RingPool[i].gameObject.activeSelf)
                {
                    vfx = s_RingPool[i];
                    break;
                }
            }
            if (vfx == null)
            {
                var go = new GameObject("CombatShockRing_VFX");
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = GetSharedUnlitMaterial();
                lr.loop = true;
                lr.useWorldSpace = false;
                lr.positionCount = 24;
                lr.sortingOrder = 27;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                vfx = go.AddComponent<ShockRingVfx>();
                vfx.CachedLine = lr;
                s_RingPool.Add(vfx);
            }

            vfx.transform.position = new Vector3(position.x, position.y, -0.22f);
            vfx.gameObject.SetActive(true);
            vfx.Init(color, maxScale, duration);
        }

        private void Update()
        {
            float udt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            if (killFlashTimer > 0f) killFlashTimer = Mathf.Max(0f, killFlashTimer - udt);
            if (hurtVignetteTimer > 0f) hurtVignetteTimer = Mathf.Max(0f, hurtVignetteTimer - udt);
            if (hurtGlitchTimer > 0f) hurtGlitchTimer = Mathf.Max(0f, hurtGlitchTimer - udt);
        }

        private void OnGUI()
        {
            // 1. High-contrast impact flash on enemy kill (1-frame bright hit -> brief dark contrast drop)
            if (killFlashTimer > 0f)
            {
                float ratio = Mathf.Clamp01(killFlashTimer / Mathf.Max(0.01f, killFlashDuration));
                if (ratio > 0.62f)
                {
                    float pop = (ratio - 0.62f) / 0.38f;
                    GUI.color = new Color(killFlashColor.r, killFlashColor.g, killFlashColor.b, 0.30f * pop);
                    GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), GetSolidTex());
                }
                else
                {
                    float dimRatio = ratio / 0.62f;
                    GUI.color = new Color(0.02f, 0.02f, 0.04f, 0.24f * dimRatio);
                    GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), GetSolidTex());
                }
            }

            // 2. Crimson edge vignette + critical low-HP pulse on player damage
            float vigAlpha = 0f;
            if (hurtVignetteTimer > 0f)
            {
                float r = Mathf.Clamp01(hurtVignetteTimer / Mathf.Max(0.01f, hurtVignetteDuration));
                vigAlpha = Mathf.Max(vigAlpha, 0.78f * (r * r));

                if (r > 0.68f)
                {
                    float screenPop = (r - 0.68f) / 0.32f;
                    GUI.color = new Color(0.85f, 0.05f, 0.12f, 0.10f * screenPop);
                    GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), GetSolidTex());
                }
            }

            if (criticalLowHealth)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7.5f);
                vigAlpha = Mathf.Max(vigAlpha, 0.16f + 0.14f * pulse);
            }

            if (vigAlpha > 0.01f)
            {
                GUI.color = new Color(0.92f, 0.04f, 0.14f, vigAlpha);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), GetVignetteTex());
            }

            // 3. Sharp chromatic horizontal glitch bars right when player is struck
            if (hurtGlitchTimer > 0f)
            {
                float gr = Mathf.Clamp01(hurtGlitchTimer / 0.18f);
                Texture2D solid = GetSolidTex();
                for (int i = 0; i < 3; i++)
                {
                    float y = ((Time.unscaledTime * (260f + i * 110f) + i * 193f) % Mathf.Max(100f, Screen.height));
                    float h = 3f + (i % 2) * 3f;
                    GUI.color = i == 1
                        ? new Color(0.18f, 0.92f, 1.0f, 0.28f * gr)
                        : new Color(1.0f, 0.14f, 0.24f, 0.36f * gr);
                    GUI.DrawTexture(new Rect(0f, y, Screen.width, h), solid);
                }
            }

            GUI.color = Color.white;
        }

        private static Texture2D GetSolidTex()
        {
            if (s_SolidTex != null) return s_SolidTex;
            s_SolidTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            s_SolidTex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            s_SolidTex.Apply();
            return s_SolidTex;
        }

        private static Texture2D GetVignetteTex()
        {
            if (s_VignetteTex != null) return s_VignetteTex;
            const int S = 64;
            s_VignetteTex = new Texture2D(S, S, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            Color32[] px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            {
                float ny = (y / (float)(S - 1)) * 2f - 1f;
                for (int x = 0; x < S; x++)
                {
                    float nx = (x / (float)(S - 1)) * 2f - 1f;
                    float edgeDist = Mathf.Max(Mathf.Abs(nx), Mathf.Abs(ny));
                    float radial = Mathf.Sqrt(nx * nx + ny * ny) * 0.72f;
                    float falloff = Mathf.Clamp01((Mathf.Lerp(edgeDist, radial, 0.55f) - 0.52f) / 0.48f);
                    byte a = (byte)Mathf.RoundToInt(falloff * falloff * 255f);
                    px[y * S + x] = new Color32(255, 255, 255, a);
                }
            }
            s_VignetteTex.SetPixels32(px);
            s_VignetteTex.Apply();
            return s_VignetteTex;
        }

        private static Material GetSharedUnlitMaterial()
        {
            if (s_UnlitMat != null) return s_UnlitMat;
            Shader sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh != null) s_UnlitMat = new Material(sh);
            return s_UnlitMat;
        }
    }

    public class SlashStreakVfx : MonoBehaviour
    {
        public SpriteRenderer CachedRenderer { get; set; }
        private Sprite[] frames;
        private Color baseColor;
        private float length;
        private float thickness;
        private float duration;
        private float timer;

        public void Init(Sprite[] spriteFrames, Color col, float len, float thick, float dur)
        {
            frames = spriteFrames;
            baseColor = col;
            length = len;
            thickness = Mathf.Max(0.45f, thick * 6.5f);
            duration = Mathf.Max(0.03f, dur);
            timer = 0f;
            ApplyFrame(0f);
        }

        private void Update()
        {
            timer += Time.unscaledDeltaTime;
            float u = timer / duration;
            if (u >= 1f)
            {
                gameObject.SetActive(false);
                return;
            }
            ApplyFrame(u);
        }

        private void ApplyFrame(float u)
        {
            float stretch = Mathf.Lerp(0.85f, 1.35f, u);
            transform.localScale = new Vector3(length * stretch, thickness, 1f);
            if (CachedRenderer != null)
            {
                if (frames != null && frames.Length > 0)
                {
                    int idx = Mathf.Clamp(Mathf.FloorToInt(u * frames.Length), 0, frames.Length - 1);
                    CachedRenderer.sprite = frames[idx];
                }
                Color c = baseColor;
                c.a = Mathf.Clamp01(1f - u * u * 0.75f);
                CachedRenderer.color = c;
            }
        }
    }

    public class ShockRingVfx : MonoBehaviour
    {
        public LineRenderer CachedLine { get; set; }
        private Color baseColor;
        private float maxRadius;
        private float duration;
        private float timer;

        public void Init(Color col, float maxR, float dur)
        {
            baseColor = col;
            maxRadius = maxR * 0.5f;
            duration = Mathf.Max(0.04f, dur);
            timer = 0f;
            ApplyFrame(0f);
        }

        private void Update()
        {
            timer += Time.unscaledDeltaTime;
            float u = timer / duration;
            if (u >= 1f)
            {
                gameObject.SetActive(false);
                return;
            }
            ApplyFrame(u);
        }

        private void ApplyFrame(float u)
        {
            if (CachedLine == null) return;
            float r = Mathf.Lerp(0.15f, maxRadius, 1f - (1f - u) * (1f - u));
            float w = Mathf.Lerp(0.09f, 0.01f, u);
            CachedLine.startWidth = w;
            CachedLine.endWidth = w;
            Color c = baseColor;
            c.a = Mathf.Clamp01((1f - u) * 0.92f);
            CachedLine.startColor = c;
            CachedLine.endColor = c;

            int n = CachedLine.positionCount;
            float step = (Mathf.PI * 2f) / n;
            for (int i = 0; i < n; i++)
            {
                float a = i * step;
                CachedLine.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f));
            }
        }
    }
}
