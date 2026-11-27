using System.Reflection;
using UnityEngine;
using CROW.Combat;
using CROW.Player;

namespace CROW.Boss
{
    /// <summary>
    /// 05_Boss_Prototype 군수 시제품 격납고(Hangar)의 페이즈별 실시간 환경 반응 및 보스 격파 후 블랙아웃(Blackout) 연출 컨트롤러.
    /// - 별도의 보스 체력바 UI 없이 격납고 조명, 경광등, 천장 미완성 기체 6기의 붉은 외눈 점등, 상부 관측실 방탄유리 균열 및 공장 주인 실루엣 반응만으로 전투 페이즈를 직관적으로 전달합니다.
    /// </summary>
    public class BossHangarAtmosphereController : MonoBehaviour
    {
        private static BossHangarAtmosphereController instance;
        public static BossHangarAtmosphereController Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = Object.FindFirstObjectByType<BossHangarAtmosphereController>();
                }
                return instance;
            }
            private set => instance = value;
        }

        [Header("Core References")]
        [SerializeField] private BossSecurityRobot boss;
        [SerializeField] private SpriteRenderer blackoutOverlayRenderer;
        [SerializeField] private SpriteRenderer[] hangarWorkLightRenderers;
        [SerializeField] private SpriteRenderer[] beaconRenderers;
        [SerializeField] private SpriteRenderer[] podVisorRenderers;
        [SerializeField] private Transform[] roboticArmTransforms;

        [Header("Central Release Dock")]
        [SerializeField] private Transform dockClampLeft;
        [SerializeField] private Transform dockClampRight;
        [SerializeField] private float dockClampOpenOffset = 1.35f;

        [Header("Upper Command Observation Booth")]
        [SerializeField] private SpriteRenderer observationWindowRenderer;
        [SerializeField] private Sprite intactWindowSprite;
        [SerializeField] private Sprite crackedWindowSprite;
        [SerializeField] private SpriteRenderer observationMonitorRenderer;
        [SerializeField] private SpriteRenderer ownerSilhouetteRenderer;

        [Header("East Exit Guidance (Blackout Spotlight)")]
        [SerializeField] private SpriteRenderer eastExitBeaconRenderer;
        [SerializeField] private SpriteRenderer eastConsoleSpotlightRenderer;

        private Vector3 clampLeftClosedLocalPos;
        private Vector3 clampRightClosedLocalPos;
        private Vector3 ownerSilhouetteInitialLocalPos;
        private float[] armInitialRotZ;
        private bool initialTransformsCached;

        private bool dockReleased;
        private float dockReleaseProgress;
        private bool windowCracked;
        private bool ownerFledFromBooth;
        private float ownerFleeProgress;
        private float ambientSparkTimer;
        private float wreckageSparkTimer;
        private int lastKnownPhase = 0;

        // Reflection cache for URP Light2D (optional, safe fallback)
        private Component globalLightComponent;
        private PropertyInfo lightIntensityProp;
        private PropertyInfo lightColorProp;
        private float defaultGlobalLightIntensity = 1.0f;
        private Color defaultGlobalLightColor = Color.white;

        private Transform playerTransform;

        public void Configure(
            BossSecurityRobot targetBoss,
            SpriteRenderer blackoutOverlay,
            SpriteRenderer[] workLights,
            SpriteRenderer[] beacons,
            SpriteRenderer[] podVisors,
            Transform[] roboticArms,
            Transform clampL,
            Transform clampR,
            SpriteRenderer obsWindow,
            Sprite intactWinSpr,
            Sprite crackedWinSpr,
            SpriteRenderer obsMonitor,
            SpriteRenderer ownerSilhouette,
            SpriteRenderer eastBeacon,
            SpriteRenderer eastSpotlight)
        {
            boss = targetBoss;
            blackoutOverlayRenderer = blackoutOverlay;
            hangarWorkLightRenderers = workLights;
            beaconRenderers = beacons;
            podVisorRenderers = podVisors;
            roboticArmTransforms = roboticArms;
            dockClampLeft = clampL;
            dockClampRight = clampR;
            observationWindowRenderer = obsWindow;
            intactWindowSprite = intactWinSpr;
            crackedWindowSprite = crackedWinSpr;
            observationMonitorRenderer = obsMonitor;
            ownerSilhouetteRenderer = ownerSilhouette;
            eastExitBeaconRenderer = eastBeacon;
            eastConsoleSpotlightRenderer = eastSpotlight;

            initialTransformsCached = false;
            CacheInitialTransforms();
        }

        private void Awake()
        {
            Instance = this;
            CacheInitialTransforms();
            BindGlobalLightIfPresent();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            RestoreGlobalLightImmediate();
        }

        private void OnEnable()
        {
            BossSecurityRobot.OnBossShieldBrokenGlobal += HandleBossShieldBroken;
            BossSecurityRobot.OnBossGroundSlamGlobal += HandleBossGroundSlam;
            BossSecurityRobot.OnBossDiedGlobal += HandleBossDied;
        }

        private void OnDisable()
        {
            BossSecurityRobot.OnBossShieldBrokenGlobal -= HandleBossShieldBroken;
            BossSecurityRobot.OnBossGroundSlamGlobal -= HandleBossGroundSlam;
            BossSecurityRobot.OnBossDiedGlobal -= HandleBossDied;
        }

        private void Start()
        {
            if (boss == null)
            {
                boss = Object.FindFirstObjectByType<BossSecurityRobot>();
            }
            CacheInitialTransforms();
            ResetAtmosphere();
        }

        private void CacheInitialTransforms()
        {
            if (initialTransformsCached) return;

            if (dockClampLeft != null) clampLeftClosedLocalPos = dockClampLeft.localPosition;
            if (dockClampRight != null) clampRightClosedLocalPos = dockClampRight.localPosition;
            if (ownerSilhouetteRenderer != null) ownerSilhouetteInitialLocalPos = ownerSilhouetteRenderer.transform.localPosition;

            if (roboticArmTransforms != null && roboticArmTransforms.Length > 0)
            {
                armInitialRotZ = new float[roboticArmTransforms.Length];
                for (int i = 0; i < roboticArmTransforms.Length; i++)
                {
                    if (roboticArmTransforms[i] != null)
                    {
                        armInitialRotZ[i] = roboticArmTransforms[i].localEulerAngles.z;
                    }
                }
            }

            initialTransformsCached = true;
        }

        private void BindGlobalLightIfPresent()
        {
            GameObject glObj = GameObject.Find("Global Light 2D");
            if (glObj == null) return;

            Component[] comps = glObj.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
            {
                Component c = comps[i];
                if (c != null && c.GetType().Name == "Light2D")
                {
                    globalLightComponent = c;
                    lightIntensityProp = c.GetType().GetProperty("intensity");
                    lightColorProp = c.GetType().GetProperty("color");
                    if (lightIntensityProp != null)
                    {
                        defaultGlobalLightIntensity = (float)lightIntensityProp.GetValue(c);
                    }
                    if (lightColorProp != null)
                    {
                        defaultGlobalLightColor = (Color)lightColorProp.GetValue(c);
                    }
                    break;
                }
            }
        }

        private void SetGlobalLight(float intensity, Color color)
        {
            if (globalLightComponent == null) return;
            if (lightIntensityProp != null)
            {
                lightIntensityProp.SetValue(globalLightComponent, intensity);
            }
            if (lightColorProp != null)
            {
                lightColorProp.SetValue(globalLightComponent, color);
            }
        }

        private void RestoreGlobalLightImmediate()
        {
            if (globalLightComponent == null) return;
            SetGlobalLight(defaultGlobalLightIntensity, defaultGlobalLightColor);
        }

        public void TriggerDockReleaseIntro()
        {
            CacheInitialTransforms();
            if (dockReleased) return;
            dockReleased = true;
            dockReleaseProgress = 0f;

            if (Application.isPlaying)
            {
                Vector2 dockCenter = boss != null ? (Vector2)boss.transform.position + new Vector2(0f, 1.8f) : new Vector2(132.0f, 54.6f);
                Hitbox.SpawnSparkEffect(dockCenter + new Vector2(-1.1f, 0.3f), new Color(0.25f, 0.92f, 1f, 1f), 1.25f, 0.28f);
                Hitbox.SpawnSparkEffect(dockCenter + new Vector2(1.1f, 0.3f), new Color(0.25f, 0.92f, 1f, 1f), 1.25f, 0.28f);
                Hitbox.SpawnSparkEffect(dockCenter + new Vector2(0f, -0.8f), new Color(0.85f, 0.92f, 0.98f, 0.9f), 1.45f, 0.32f);
            }
        }

        public void ResetAtmosphere()
        {
            CacheInitialTransforms();

            dockReleased = false;
            dockReleaseProgress = 0f;
            windowCracked = false;
            ownerFledFromBooth = false;
            ownerFleeProgress = 0f;
            ambientSparkTimer = 0.8f;
            wreckageSparkTimer = 0.25f;
            lastKnownPhase = 0;

            if (dockClampLeft != null) dockClampLeft.localPosition = clampLeftClosedLocalPos;
            if (dockClampRight != null) dockClampRight.localPosition = clampRightClosedLocalPos;

            if (observationWindowRenderer != null && intactWindowSprite != null)
            {
                observationWindowRenderer.sprite = intactWindowSprite;
                observationWindowRenderer.color = new Color(0.75f, 0.92f, 1.0f, 0.88f);
            }

            if (observationMonitorRenderer != null)
            {
                observationMonitorRenderer.color = new Color(0.22f, 0.88f, 1.0f, 0.92f);
            }

            if (ownerSilhouetteRenderer != null)
            {
                ownerSilhouetteRenderer.enabled = true;
                ownerSilhouetteRenderer.color = new Color(0.08f, 0.10f, 0.14f, 0.96f);
                ownerSilhouetteRenderer.transform.localPosition = ownerSilhouetteInitialLocalPos;
            }

            SetPodVisorsColor(new Color(1f, 0.1f, 0.15f, 0f));
            SetBeaconsColor(new Color(0.20f, 0.78f, 0.96f, 0.45f));
            SetWorkLightsColor(new Color(0.72f, 0.88f, 1.0f, 0.28f));

            if (blackoutOverlayRenderer != null)
            {
                blackoutOverlayRenderer.color = new Color(0.02f, 0.04f, 0.07f, 0.18f);
            }

            if (eastExitBeaconRenderer != null)
            {
                eastExitBeaconRenderer.color = new Color(1.0f, 0.20f, 0.18f, 0.90f);
            }
            if (eastConsoleSpotlightRenderer != null)
            {
                eastConsoleSpotlightRenderer.color = new Color(0.20f, 1.0f, 0.55f, 0f);
            }

            SetGlobalLight(0.95f, new Color(0.90f, 0.95f, 1.0f, 1f));
        }

        private void HandleBossShieldBroken()
        {
            CrackObservationWindowAndCascadeSparks();
        }

        private void HandleBossGroundSlam(Vector2 slamPos)
        {
            CrackObservationWindowAndCascadeSparks();
        }

        private void HandleBossDied()
        {
            // Immediate Blackout impact flash -> dark silence
            if (Application.isPlaying)
            {
                SpawnCeilingCascadeSparks(new Color(0.4f, 0.85f, 1.0f, 1f));
            }
        }

        private void CrackObservationWindowAndCascadeSparks()
        {
            if (!windowCracked)
            {
                windowCracked = true;
                if (observationWindowRenderer != null && crackedWindowSprite != null)
                {
                    observationWindowRenderer.sprite = crackedWindowSprite;
                    observationWindowRenderer.color = new Color(0.92f, 0.96f, 1.0f, 0.96f);
                }

                if (Application.isPlaying && observationWindowRenderer != null)
                {
                    Vector2 winPos = observationWindowRenderer.transform.position;
                    Hitbox.SpawnSparkEffect(winPos + new Vector2(-0.8f, -0.1f), new Color(0.75f, 0.95f, 1f, 1f), 1.15f, 0.26f);
                    Hitbox.SpawnSparkEffect(winPos + new Vector2(0.7f, 0.2f), new Color(1f, 0.65f, 0.2f, 1f), 1.05f, 0.24f);
                }
            }

            if (Application.isPlaying)
            {
                SpawnCeilingCascadeSparks(new Color(1f, 0.68f, 0.18f, 1f));
            }
        }

        private void SpawnCeilingCascadeSparks(Color sparkColor)
        {
            if (podVisorRenderers == null) return;
            for (int i = 0; i < podVisorRenderers.Length; i++)
            {
                if (podVisorRenderers[i] != null && (i % 2 == 0 || Random.value < 0.65f))
                {
                    Vector2 p = (Vector2)podVisorRenderers[i].transform.position + new Vector2(Random.Range(-0.4f, 0.4f), Random.Range(-0.3f, 0.5f));
                    Hitbox.SpawnSparkEffect(p, sparkColor, 0.82f, 0.20f);
                }
            }
        }

        private void Update()
        {
            if (boss == null)
            {
                boss = Object.FindFirstObjectByType<BossSecurityRobot>();
                if (boss == null) return;
            }

            float t = Time.time;
            float dt = Time.deltaTime;

            // 1. Animate Central Release Dock Clamps
            if (dockReleased && dockReleaseProgress < 1f)
            {
                dockReleaseProgress = Mathf.MoveTowards(dockReleaseProgress, 1f, dt / 0.42f);
                float smooth = dockReleaseProgress * dockReleaseProgress * (3f - 2f * dockReleaseProgress);
                if (dockClampLeft != null)
                {
                    dockClampLeft.localPosition = clampLeftClosedLocalPos + Vector3.left * (dockClampOpenOffset * smooth);
                }
                if (dockClampRight != null)
                {
                    dockClampRight.localPosition = clampRightClosedLocalPos + Vector3.right * (dockClampOpenOffset * smooth);
                }
            }
            else if (!dockReleased && boss.IsBossActive)
            {
                TriggerDockReleaseIntro();
            }

            // 2. Boss Dead -> BLACKOUT MODE
            if (boss.IsDead)
            {
                UpdateBlackoutState(t, dt);
                return;
            }

            // 3. Pre-Encounter Standby
            if (!boss.IsBossActive)
            {
                float standbyPulse = 0.35f + 0.12f * Mathf.Sin(t * 2.2f);
                SetBeaconsColor(new Color(0.18f, 0.72f, 0.95f, standbyPulse));
                SetPodVisorsColor(new Color(1f, 0.1f, 0.15f, 0f));
                return;
            }

            // 4. Determine Active Combat Phase (1 = HP 6~5, 2 = HP 4~2, 3 = HP 1 / Berserk / Down)
            int phase = boss.CurrentVisualPhase;
            if (boss.currentHP <= 1 || boss.IsBerserk || boss.IsDown)
            {
                phase = 3;
            }
            else if (boss.isShieldBroken || boss.currentHP <= 4)
            {
                phase = 2;
            }

            if (phase != lastKnownPhase)
            {
                OnPhaseChanged(lastKnownPhase, phase);
                lastKnownPhase = phase;
            }

            // Subtle robotic arm sway during active combat
            if (roboticArmTransforms != null && armInitialRotZ != null)
            {
                float swaySpeed = phase == 3 ? 4.8f : (phase == 2 ? 2.8f : 1.5f);
                float swayAmp = phase == 3 ? 8.5f : (phase == 2 ? 5.0f : 2.5f);
                for (int i = 0; i < roboticArmTransforms.Length && i < armInitialRotZ.Length; i++)
                {
                    if (roboticArmTransforms[i] != null)
                    {
                        float angle = armInitialRotZ[i] + Mathf.Sin(t * swaySpeed + i * 1.1f) * swayAmp;
                        roboticArmTransforms[i].localRotation = Quaternion.Euler(0f, 0f, angle);
                    }
                }
            }

            if (phase == 1)
            {
                // Phase 1: Cold Cyan/White Industrial Work Lights
                float pulse = 0.68f + 0.14f * Mathf.Sin(t * 3.0f);
                SetBeaconsColor(new Color(0.15f, 0.85f, 1.0f, pulse));
                SetWorkLightsColor(new Color(0.75f, 0.92f, 1.0f, 0.32f));
                SetPodVisorsColor(new Color(1f, 0.1f, 0.15f, 0f));

                if (blackoutOverlayRenderer != null)
                {
                    blackoutOverlayRenderer.color = Color.Lerp(blackoutOverlayRenderer.color, new Color(0.02f, 0.05f, 0.09f, 0.06f), dt * 4f);
                }
                if (observationMonitorRenderer != null)
                {
                    observationMonitorRenderer.color = new Color(0.20f, 0.88f, 1.0f, 0.88f + 0.08f * Mathf.Sin(t * 4f));
                }
                SetGlobalLight(1.0f, new Color(0.94f, 0.98f, 1.0f, 1f));

                // Periodic welding spark from overhead assembly arms
                ambientSparkTimer -= dt;
                if (ambientSparkTimer <= 0f)
                {
                    ambientSparkTimer = Random.Range(1.4f, 2.4f);
                    SpawnRandomArmSpark(new Color(0.35f, 0.92f, 1.0f, 1f));
                }
            }
            else if (phase == 2)
            {
                // Phase 2: Shield Broken -> Flashing Amber Warning Beacons & Overload Sparks
                float amberPulse = 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(t * 6.5f));
                SetBeaconsColor(new Color(1.0f, 0.58f, 0.08f, amberPulse));
                SetWorkLightsColor(new Color(1.0f, 0.72f, 0.32f, 0.26f));
                SetPodVisorsColor(new Color(1.0f, 0.38f, 0.08f, 0.18f * amberPulse));

                if (blackoutOverlayRenderer != null)
                {
                    blackoutOverlayRenderer.color = Color.Lerp(blackoutOverlayRenderer.color, new Color(0.14f, 0.07f, 0.02f, 0.12f), dt * 4f);
                }
                if (observationMonitorRenderer != null)
                {
                    observationMonitorRenderer.color = new Color(1.0f, 0.52f, 0.10f, 0.75f + 0.25f * Mathf.Sin(t * 10f));
                }
                if (ownerSilhouetteRenderer != null && !ownerFledFromBooth)
                {
                    // Nervous pacing / flinching in observation room
                    float jitterX = Mathf.Sin(t * 7f) * 0.08f;
                    ownerSilhouetteRenderer.transform.localPosition = ownerSilhouetteInitialLocalPos + new Vector3(jitterX, 0f, 0f);
                }
                SetGlobalLight(0.96f, new Color(1.0f, 0.94f, 0.86f, 1f));

                ambientSparkTimer -= dt;
                if (ambientSparkTimer <= 0f)
                {
                    ambientSparkTimer = Random.Range(0.75f, 1.35f);
                    SpawnRandomArmSpark(new Color(1.0f, 0.65f, 0.15f, 1f));
                }
            }
            else
            {
                // Phase 3 (HP 1 Berserk / Down): Full Crimson Red Alert + All 6 Unfinished Pod Eyes Ignite Red + Owner Flees Booth!
                float redAlert = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(t * 10.5f));
                SetBeaconsColor(new Color(1.0f, 0.10f, 0.14f, redAlert));
                SetWorkLightsColor(new Color(1.0f, 0.20f, 0.22f, 0.30f * redAlert));

                float podEyeGlow = 0.78f + 0.22f * Mathf.Sin(t * 14.0f);
                SetPodVisorsColor(new Color(1.0f, 0.08f, 0.14f, podEyeGlow));

                if (blackoutOverlayRenderer != null)
                {
                    blackoutOverlayRenderer.color = Color.Lerp(blackoutOverlayRenderer.color, new Color(0.22f, 0.02f, 0.04f, 0.18f), dt * 6f);
                }
                if (observationMonitorRenderer != null)
                {
                    observationMonitorRenderer.color = new Color(1.0f, 0.12f, 0.16f, redAlert);
                }

                // Factory Owner panics in the upper observation booth and flees east toward his command office
                if (ownerSilhouetteRenderer != null)
                {
                    ownerFledFromBooth = true;
                    ownerFleeProgress = Mathf.MoveTowards(ownerFleeProgress, 1f, dt / 1.15f);
                    ownerSilhouetteRenderer.transform.localPosition = ownerSilhouetteInitialLocalPos + new Vector3(ownerFleeProgress * 2.4f, Mathf.Abs(Mathf.Sin(t * 18f)) * 0.08f, 0f);
                    Color c = ownerSilhouetteRenderer.color;
                    c.a = Mathf.Lerp(0.96f, 0f, ownerFleeProgress);
                    ownerSilhouetteRenderer.color = c;
                }

                SetGlobalLight(0.92f, new Color(1.0f, 0.82f, 0.84f, 1f));

                ambientSparkTimer -= dt;
                if (ambientSparkTimer <= 0f)
                {
                    ambientSparkTimer = Random.Range(0.40f, 0.85f);
                    SpawnRandomArmSpark(new Color(1.0f, 0.22f, 0.16f, 1f));
                }
            }
        }

        private void OnPhaseChanged(int oldPhase, int newPhase)
        {
            if (newPhase == 2 && !windowCracked)
            {
                CrackObservationWindowAndCascadeSparks();
            }
            else if (newPhase == 3)
            {
                CrackObservationWindowAndCascadeSparks();
                if (Application.isPlaying)
                {
                    SpawnCeilingCascadeSparks(new Color(1.0f, 0.15f, 0.18f, 1f));
                }
            }
        }

        private void UpdateBlackoutState(float t, float dt)
        {
            // All overhead pod eyes, beacons, and work lights cut out completely
            SetPodVisorsColor(new Color(1f, 0.1f, 0.15f, 0f));
            SetBeaconsColor(new Color(0.08f, 0.08f, 0.10f, 0.15f));
            SetWorkLightsColor(new Color(0.1f, 0.1f, 0.12f, 0f));

            if (observationMonitorRenderer != null)
            {
                observationMonitorRenderer.color = new Color(0.08f, 0.10f, 0.12f, 0.25f);
            }
            if (ownerSilhouetteRenderer != null)
            {
                ownerSilhouetteRenderer.color = new Color(0.08f, 0.10f, 0.14f, 0f);
            }

            // Check if player has entered the East Luxury Command Office (X >= 157.8)
            if (playerTransform == null)
            {
                var pm = Object.FindFirstObjectByType<PlayerMovement>();
                if (pm != null) playerTransform = pm.transform;
            }
            bool playerInsideOffice = playerTransform != null && playerTransform.position.x >= 157.8f;

            // Keep the hangar plunged in atmospheric blackout while keeping the luxury office well-lit
            if (blackoutOverlayRenderer != null)
            {
                float targetAlpha = playerInsideOffice ? 0.42f : 0.64f;
                blackoutOverlayRenderer.color = Color.Lerp(
                    blackoutOverlayRenderer.color,
                    new Color(0.01f, 0.02f, 0.05f, targetAlpha),
                    dt * 3.5f);
            }

            if (playerInsideOffice)
            {
                SetGlobalLight(Mathf.Lerp(0.58f, 0.96f, Mathf.Clamp01((playerTransform.position.x - 157.5f) / 4.0f)), new Color(1.0f, 0.95f, 0.88f, 1f));
            }
            else
            {
                SetGlobalLight(0.55f, new Color(0.68f, 0.78f, 0.92f, 1f));
            }

            // Bright Emerald-Green Unlock Beacon & Spotlight guiding player to the East Blast Door Console (X = 155.2 ~ 157.5)
            float greenPulse = 0.72f + 0.28f * Mathf.Sin(t * 5.0f);
            if (eastExitBeaconRenderer != null)
            {
                eastExitBeaconRenderer.color = new Color(0.18f, 1.0f, 0.52f, greenPulse);
            }
            if (eastConsoleSpotlightRenderer != null)
            {
                eastConsoleSpotlightRenderer.color = new Color(0.22f, 1.0f, 0.58f, 0.38f * greenPulse);
            }

            // Periodic dying electrical sparks from the boss wreckage
            wreckageSparkTimer -= dt;
            if (wreckageSparkTimer <= 0f && boss != null)
            {
                wreckageSparkTimer = Random.Range(0.55f, 1.45f);
                Vector2 wreckPos = (Vector2)boss.transform.position + new Vector2(Random.Range(-0.9f, 0.9f), Random.Range(0.25f, 1.2f));
                Hitbox.SpawnSparkEffect(wreckPos, new Color(0.35f, 0.88f, 1.0f, 1f), 0.52f, 0.16f);
            }
        }

        private void SpawnRandomArmSpark(Color c)
        {
            if (roboticArmTransforms == null || roboticArmTransforms.Length == 0) return;
            Transform arm = roboticArmTransforms[Random.Range(0, roboticArmTransforms.Length)];
            if (arm != null)
            {
                Vector2 sparkPos = (Vector2)arm.position + new Vector2(Random.Range(-0.4f, 0.4f), -1.35f);
                Hitbox.SpawnSparkEffect(sparkPos, c, 0.65f, 0.16f);
            }
        }

        private void SetPodVisorsColor(Color c)
        {
            if (podVisorRenderers == null) return;
            for (int i = 0; i < podVisorRenderers.Length; i++)
            {
                if (podVisorRenderers[i] != null)
                {
                    podVisorRenderers[i].color = c;
                }
            }
        }

        private void SetBeaconsColor(Color c)
        {
            if (beaconRenderers == null) return;
            for (int i = 0; i < beaconRenderers.Length; i++)
            {
                if (beaconRenderers[i] != null)
                {
                    beaconRenderers[i].color = c;
                }
            }
        }

        private void SetWorkLightsColor(Color c)
        {
            if (hangarWorkLightRenderers == null) return;
            for (int i = 0; i < hangarWorkLightRenderers.Length; i++)
            {
                if (hangarWorkLightRenderers[i] != null)
                {
                    hangarWorkLightRenderers[i].color = c;
                }
            }
        }
    }
}
