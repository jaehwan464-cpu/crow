using System.Collections.Generic;
using UnityEngine;
using CROW.Combat;
using CROW.Environment;
using CROW.UI;

namespace CROW.Audio
{
    public enum SfxId
    {
        None = 0,
        KatanaSlash1 = 1,
        KatanaSlash2 = 2,
        DodgeDash = 3,
        DashSlashCharge = 4,
        DashSlashExecute = 5,
        OverloadActivate = 6,
        HitSlice = 7,
        KillCleave = 8,
        CombatDeflect = 9,
        CombatClash = 10,
        PlayerHurt = 11,
        EnemyPistol = 12,
        EnemySmgShot = 13,
        EnemyLaserBeep = 14,
        ShieldBlock = 15,
        ShieldBreak = 16,
        EnemyMeleeSwing = 21,
        EnemyAlert = 22,
        EnemySmgReload = 23,
        BarrelExplode = 24,
        WoodMetalBreak = 25,
        GateLockdown = 26,
        HydraulicSlam = 27,
        SteamVent = 28,
        RadioComms = 29,
        UiClick = 30,
        DlgBlipNpc = 31,
        DlgBlipRadio = 32,
        DlgBlipEnemyRadio = 33,
        DlgBlipOwner = 34,
        DlgBlipPlayer = 35,
        DlgInterrupt = 36,
        DlgChoiceTick = 37,
        BossDropSlam = 38,
        BossBoosterDash = 39,
        BossHeavySlash = 40,
        BossLaserShot = 41,
        BossOverheatVent = 42,
        BossStumble = 43,
        BossShockwaveBeam = 44,
        BossDeathExplode = 45,
        CorePowerDown = 46,
        VisorReboot = 47,
        TimeFreeze = 48,
        UiDeskThud = 49,
        UiPaperFlip = 50,
        UiStampSlam = 51
    }

    /// <summary>
    /// 전역 전투/스킬 SFX 풀링 재생기. Resources/Audio/SFX 클립을 선로딩하고
    /// 보이스별 독립 피치·슬로모션(Chronos) 피치 연동·동일 프레임 중복 억제를 처리합니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SfxManager : MonoBehaviour
    {
        private const string ResourcesSfxRoot = "Audio/SFX/";
        private const int VoicePoolSize = 14;

        private sealed class Voice
        {
            public AudioSource source;
            public SfxId activeId;
            public float basePitch = 1f;
            public bool respectSlowMo = true;
        }

        private static SfxManager instance;
        public static SfxManager Instance
        {
            get
            {
                if (instance == null && Application.isPlaying)
                {
                    EnsureBootstrapped();
                }
                return instance;
            }
        }

        private readonly Dictionary<SfxId, AudioClip> clipMap = new Dictionary<SfxId, AudioClip>(64);
        private readonly Dictionary<SfxId, float> lastPlayTimeMap = new Dictionary<SfxId, float>(64);
        private readonly List<Voice> voices = new List<Voice>(VoicePoolSize);
        private int nextVoiceIndex;
        private float currentSlowMoPitch = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureBootstrapped()
        {
            if (instance != null) return;
            SfxManager existing = FindFirstObjectByType<SfxManager>();
            if (existing != null)
            {
                instance = existing;
                DontDestroyOnLoad(existing.gameObject);
                existing.InitializeIfNeeded();
                return;
            }

            GameObject go = new GameObject("[SfxManager]");
            instance = go.AddComponent<SfxManager>();
            DontDestroyOnLoad(go);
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
            InitializeIfNeeded();
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        private void InitializeIfNeeded()
        {
            if (voices.Count == 0)
            {
                for (int i = 0; i < VoicePoolSize; i++)
                {
                    GameObject child = new GameObject($"SfxVoice_{i}");
                    child.transform.SetParent(transform, false);
                    AudioSource src = child.AddComponent<AudioSource>();
                    src.playOnAwake = false;
                    src.loop = false;
                    src.spatialBlend = 0f;
                    src.dopplerLevel = 0f;
                    src.priority = 64;
                    src.ignoreListenerPause = false;
                    voices.Add(new Voice { source = src });
                }
            }

            if (clipMap.Count == 0)
            {
                PreloadClips();
            }
        }

        private void PreloadClips()
        {
            Register(SfxId.KatanaSlash1, "SFX_Katana_Slash_1");
            Register(SfxId.KatanaSlash2, "SFX_Katana_Slash_2");
            Register(SfxId.DodgeDash, "SFX_Dodge_Dash");
            Register(SfxId.DashSlashCharge, "SFX_DashSlash_Charge");
            Register(SfxId.DashSlashExecute, "SFX_DashSlash_Execute");
            Register(SfxId.OverloadActivate, "SFX_Overload_Activate");
            Register(SfxId.HitSlice, "SFX_Hit_Slice");
            Register(SfxId.KillCleave, "SFX_Kill_Cleave");
            Register(SfxId.CombatDeflect, "SFX_Combat_Deflect");
            Register(SfxId.CombatClash, "SFX_Combat_Clash");
            Register(SfxId.PlayerHurt, "SFX_Player_Hurt");
            Register(SfxId.EnemyPistol, "SFX_Enemy_Pistol");
            Register(SfxId.EnemySmgShot, "SFX_Enemy_SMG_Shot");
            Register(SfxId.EnemyLaserBeep, "SFX_Enemy_Laser_Beep");
            Register(SfxId.ShieldBlock, "SFX_Shield_Block");
            Register(SfxId.ShieldBreak, "SFX_Shield_Break");
            Register(SfxId.EnemyMeleeSwing, "SFX_Enemy_Melee_Swing");
            Register(SfxId.EnemyAlert, "SFX_Enemy_Alert");
            Register(SfxId.EnemySmgReload, "SFX_Enemy_SMG_Reload");
            Register(SfxId.BarrelExplode, "SFX_Barrel_Explode");
            Register(SfxId.WoodMetalBreak, "SFX_Wood_Metal_Break");
            Register(SfxId.GateLockdown, "SFX_Gate_Lockdown");
            Register(SfxId.HydraulicSlam, "SFX_Hydraulic_Slam");
            Register(SfxId.SteamVent, "SFX_Steam_Vent");
            Register(SfxId.RadioComms, "SFX_Radio_Comms");
            Register(SfxId.UiClick, "SFX_UI_Click");
            Register(SfxId.DlgBlipNpc, "SFX_Dlg_Blip_NPC");
            Register(SfxId.DlgBlipRadio, "SFX_Dlg_Blip_Radio");
            Register(SfxId.DlgBlipEnemyRadio, "SFX_Dlg_Blip_EnemyRadio");
            Register(SfxId.DlgBlipOwner, "SFX_Dlg_Blip_Owner");
            Register(SfxId.DlgBlipPlayer, "SFX_Dlg_Blip_Player");
            Register(SfxId.DlgInterrupt, "SFX_Dlg_Interrupt");
            Register(SfxId.DlgChoiceTick, "SFX_Dlg_Choice_Tick");
            Register(SfxId.BossDropSlam, "SFX_Boss_Drop_Slam");
            Register(SfxId.BossBoosterDash, "SFX_Boss_Booster_Dash");
            Register(SfxId.BossHeavySlash, "SFX_Boss_Heavy_Slash");
            Register(SfxId.BossLaserShot, "SFX_Boss_Laser_Shot");
            Register(SfxId.BossOverheatVent, "SFX_Boss_Overheat_Vent");
            Register(SfxId.BossStumble, "SFX_Boss_Stumble");
            Register(SfxId.BossShockwaveBeam, "SFX_Boss_Shockwave_Beam");
            Register(SfxId.BossDeathExplode, "SFX_Boss_Death_Explode");
            Register(SfxId.CorePowerDown, "SFX_Core_PowerDown");
            Register(SfxId.VisorReboot, "SFX_Visor_Reboot");
            Register(SfxId.TimeFreeze, "SFX_Time_Freeze");
            Register(SfxId.UiDeskThud, "SFX_UI_Desk_Thud");
            Register(SfxId.UiPaperFlip, "SFX_UI_Paper_Flip");
            Register(SfxId.UiStampSlam, "SFX_UI_Stamp_Slam");
        }

        private void Register(SfxId id, string resourceName)
        {
            AudioClip clip = Resources.Load<AudioClip>(ResourcesSfxRoot + resourceName);
            clipMap[id] = clip;
        }

        private void Update()
        {
            bool slowMo = (TimeController.Instance != null && TimeController.Instance.IsSlowMotionActive) ||
                          TutorialGateController.IsBulletFreezeWaiting;
            float targetSlowMo = slowMo ? 0.76f : 1.0f;
            currentSlowMoPitch = Mathf.Lerp(currentSlowMoPitch, targetSlowMo, Mathf.Clamp01(Time.unscaledDeltaTime * 16f));

            for (int i = 0; i < voices.Count; i++)
            {
                Voice v = voices[i];
                if (v.source == null || !v.source.isPlaying) continue;
                float scale = v.respectSlowMo ? currentSlowMoPitch : 1.0f;
                v.source.pitch = Mathf.Clamp(v.basePitch * scale, 0.45f, 1.85f);
            }
        }

        public static AudioClip GetClip(SfxId id)
        {
            if (id == SfxId.None) return null;
            SfxManager mgr = Instance;
            if (mgr == null) return null;
            mgr.InitializeIfNeeded();
            return mgr.clipMap.TryGetValue(id, out AudioClip clip) ? clip : null;
        }

        public static void Play(
            SfxId id,
            float volumeScale = 1f,
            float pitchMin = 0.96f,
            float pitchMax = 1.04f,
            float minInterval = 0.025f,
            bool respectSlowMoPitch = true)
        {
            if (!Application.isPlaying || id == SfxId.None) return;
            SfxManager mgr = Instance;
            if (mgr == null) return;
            mgr.PlayInternal(id, volumeScale, pitchMin, pitchMax, minInterval, respectSlowMoPitch, stopPreviousSameId: false);
        }

        public static void PlayAtWorldPos(
            SfxId id,
            Vector2 worldPos,
            float maxHearDistance = 20f,
            float volumeScale = 1f,
            float pitchMin = 0.95f,
            float pitchMax = 1.05f,
            float minInterval = 0.03f,
            bool respectSlowMoPitch = true)
        {
            if (!Application.isPlaying || id == SfxId.None) return;

            float atten = 1f;
            Camera cam = Camera.main;
            if (cam != null && maxHearDistance > 0.5f)
            {
                float dist = Vector2.Distance(cam.transform.position, worldPos);
                if (dist >= maxHearDistance) return;
                atten = Mathf.Clamp01(1f - Mathf.Pow(dist / maxHearDistance, 1.35f));
                if (atten <= 0.02f) return;
            }

            Play(id, volumeScale * atten, pitchMin, pitchMax, minInterval, respectSlowMoPitch);
        }

        public static void PlayExclusive(
            SfxId id,
            float volumeScale = 1f,
            float pitchMin = 0.98f,
            float pitchMax = 1.02f,
            float minInterval = 0.04f,
            bool respectSlowMoPitch = false)
        {
            if (!Application.isPlaying || id == SfxId.None) return;
            SfxManager mgr = Instance;
            if (mgr == null) return;
            mgr.PlayInternal(id, volumeScale, pitchMin, pitchMax, minInterval, respectSlowMoPitch, stopPreviousSameId: true);
        }

        public static void Stop(SfxId id)
        {
            if (!Application.isPlaying || id == SfxId.None || instance == null) return;
            instance.StopInternal(id);
        }

        private void PlayInternal(
            SfxId id,
            float volumeScale,
            float pitchMin,
            float pitchMax,
            float minInterval,
            bool respectSlowMoPitch,
            bool stopPreviousSameId)
        {
            InitializeIfNeeded();

            if (!clipMap.TryGetValue(id, out AudioClip clip) || clip == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (minInterval > 0f && lastPlayTimeMap.TryGetValue(id, out float prevTime) && (now - prevTime) < minInterval)
            {
                return;
            }
            lastPlayTimeMap[id] = now;

            if (stopPreviousSameId)
            {
                StopInternal(id);
            }

            Voice voice = AcquireVoice();
            if (voice == null || voice.source == null) return;

            float basePitch = Random.Range(Mathf.Min(pitchMin, pitchMax), Mathf.Max(pitchMin, pitchMax));
            bool slowMoNow = respectSlowMoPitch &&
                             ((TimeController.Instance != null && TimeController.Instance.IsSlowMotionActive) ||
                              TutorialGateController.IsBulletFreezeWaiting);
            float effectiveSlowMo = respectSlowMoPitch ? (slowMoNow ? Mathf.Min(currentSlowMoPitch, 0.80f) : 1.0f) : 1.0f;

            voice.activeId = id;
            voice.basePitch = basePitch;
            voice.respectSlowMo = respectSlowMoPitch;
            voice.source.Stop();
            voice.source.clip = clip;
            voice.source.pitch = Mathf.Clamp(basePitch * effectiveSlowMo, 0.45f, 1.85f);
            voice.source.volume = Mathf.Clamp01(volumeScale) * GameSettingsManager.EffectiveSfxGain;
            voice.source.Play();
        }

        private void StopInternal(SfxId id)
        {
            for (int i = 0; i < voices.Count; i++)
            {
                Voice v = voices[i];
                if (v.source != null && v.source.isPlaying && v.activeId == id)
                {
                    v.source.Stop();
                    v.source.clip = null;
                    v.activeId = SfxId.None;
                }
            }
        }

        private Voice AcquireVoice()
        {
            for (int i = 0; i < voices.Count; i++)
            {
                int idx = (nextVoiceIndex + i) % voices.Count;
                if (voices[idx].source != null && !voices[idx].source.isPlaying)
                {
                    nextVoiceIndex = (idx + 1) % voices.Count;
                    return voices[idx];
                }
            }

            Voice fallback = voices[nextVoiceIndex];
            nextVoiceIndex = (nextVoiceIndex + 1) % voices.Count;
            return fallback;
        }
    }
}
