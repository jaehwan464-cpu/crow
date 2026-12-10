using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using CROW.Boss;
using CROW.Enemy;
using CROW.Environment;
using CROW.Player;

namespace CROW.UI
{
    /// <summary>
    /// Katana Zero / SANABI 스타일의 상단 고정 16비트 사이버네틱 HUD:
    /// - 화면 최상단(y=0)에 밀착된 다크 메탈릭 바이저 레일 + 3개의 스컬프팅 픽셀 베벨 모듈
    /// - 좌측: 실제 깃털 스프라이트(HP) + 대시 일섬(RMB) 에너지 셀 + 오버로드(Q) 코어 게이지
    /// - 중앙: 스테이지/섹터 헤더 + 크림슨 타겟 리티클 피프 / 출구 개방 알림
    /// - 우측: 고정폭 GalmuriMono 디지털 크로노미터 + [ESC] 메카니컬 키캡 배지
    /// - Galmuri11 / Galmuri9 / GalmuriMono11 픽셀 폰트 기반 선명한 한글/영문 렌더
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class KatanaInGameHud : MonoBehaviour
    {
        private static KatanaInGameHud instance;

        private const string TitleSceneName = "00_Title";

        private PlayerHealth cachedHealth;
        private PlayerSkill_DashSlash cachedDashSlash;
        private PlayerSkill_Overload cachedOverload;
        private float stageElapsedTimer;

        private GUIStyle microTagStyle;
        private GUIStyle keycapStyle;
        private GUIStyle sectorHeaderStyle;
        private GUIStyle statusValueStyle;
        private GUIStyle timerMonoStyle;
        private GUIStyle bannerStyle;
        private int cachedScaleKey = -1;
        private readonly List<EnemyBase> offscreenEnemyScratch = new List<EnemyBase>(4);
        private int cachedTimerTenths = -1;
        private string cachedTimerText = "00:00.0";
        private int cachedTargetAlive = -1;
        private string cachedTargetText = "TARGET 00";
        private string cachedHeaderStageTitle = string.Empty;
        private string cachedHeaderSectorLabel = string.Empty;
        private string cachedHeaderLine = string.Empty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureBootstrapped()
        {
            if (instance != null) return;
            var existing = FindFirstObjectByType<KatanaInGameHud>();
            if (existing != null)
            {
                instance = existing;
                DontDestroyOnLoad(existing.gameObject);
                return;
            }

            GameObject go = new GameObject("[KatanaInGameHud]");
            instance = go.AddComponent<KatanaInGameHud>();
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
            WarmupResources();
        }

        private static void WarmupResources()
        {
            _ = CrowHudFontsAndArt.GetDisplayFont();
            _ = CrowHudFontsAndArt.GetCompactFont();
            _ = CrowHudFontsAndArt.GetMonoFont();
            _ = CrowHudFontsAndArt.FeatherFullTex;
            _ = CrowHudFontsAndArt.FeatherEmptyTex;
            _ = CrowHudFontsAndArt.SlashIconTex;
            _ = CrowHudFontsAndArt.OverloadIconTex;
            _ = CrowHudFontsAndArt.DiamondFullTex;
            _ = CrowHudFontsAndArt.ClockIconTex;
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            cachedHealth = null;
            cachedDashSlash = null;
            cachedOverload = null;
            stageElapsedTimer = 0f;
        }

        private void Update()
        {
            if (SceneManager.GetActiveScene().name == TitleSceneName) return;
            if (!KatanaGameLoopUI.IsBlockingGameplayInput)
            {
                stageElapsedTimer += Time.unscaledDeltaTime;
            }
        }

        private void EnsurePlayerRefs()
        {
            if (cachedHealth == null)
            {
                cachedHealth = FindFirstObjectByType<PlayerHealth>();
            }
            if (cachedHealth != null)
            {
                if (cachedDashSlash == null) cachedDashSlash = cachedHealth.GetComponent<PlayerSkill_DashSlash>();
                if (cachedOverload == null) cachedOverload = cachedHealth.GetComponent<PlayerSkill_Overload>();
            }
        }

        private bool ShouldHideHud()
        {
            if (SceneManager.GetActiveScene().name == TitleSceneName) return true;
            if (TutorialGateController.IsInCinematicCutscene) return true;
            if (BossRoomEncounterController.IsPreBossRadioCutscene) return true;
            if (KatanaGameLoopUI.IsPaused || KatanaGameLoopUI.IsDeathRewindActive || KatanaGameLoopUI.IsTransitioning) return true;

            var ending = FactoryOwnerEndingController.Instance;
            if (ending != null && (ending.IsDialogueActive || ending.IsOwnerExecuted)) return true;

            return false;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (ShouldHideHud()) return;

            GUI.depth = -10;
            EnsurePlayerRefs();

            float sw = Screen.width;
            float sh = Screen.height;
            float s = Mathf.Clamp(sh / 1080f, 0.72f, 1.35f);
            EnsureStyles(s);

            DrawTopHeaderRail(sw, s);
            DrawLeftCombatWing(14f * s, s);
            DrawCenterThreatBridge(sw, s);
            DrawRightChronoWing(sw, 14f * s, s);
            DrawTransientBanners(sw, s);
            DrawOffscreenEnemyEdgeMarkers(sw, sh, s);
        }

        /// <summary>
        /// 화면 최상단(y=0)에 연속적으로 뻗는 16비트 사이버네틱 다크 스틸 레일.
        /// </summary>
        private static void DrawTopHeaderRail(float sw, float s)
        {
            float railH = Mathf.Round(34f * s);
            Color prev = GUI.color;
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;

            // Main dark gunmetal header band
            GUI.color = new Color(0.025f, 0.032f, 0.055f, 0.90f);
            GUI.DrawTexture(new Rect(0f, 0f, sw, railH), tex);

            // Subtle upper steel highlight line + horizontal micro scanline
            GUI.color = new Color(0.24f, 0.34f, 0.48f, 0.22f);
            GUI.DrawTexture(new Rect(0f, 0f, sw, 2f), tex);
            GUI.color = new Color(0.08f, 0.14f, 0.22f, 0.35f);
            GUI.DrawTexture(new Rect(0f, Mathf.Round(railH * 0.5f), sw, 1f), tex);

            // Crisp metallic bottom rim & soft drop shadow below rail
            GUI.color = new Color(0.14f, 0.22f, 0.34f, 0.85f);
            GUI.DrawTexture(new Rect(0f, railH - 2f, sw, 2f), tex);
            GUI.color = new Color(0f, 0f, 0f, 0.45f);
            GUI.DrawTexture(new Rect(0f, railH, sw, Mathf.Round(4f * s)), tex);

            GUI.color = prev;
        }

        private void DrawLeftCombatWing(float x, float s)
        {
            int maxHp = cachedHealth != null ? cachedHealth.MaxHealth : 3;
            int curHp = cachedHealth != null ? cachedHealth.CurrentHealth : 3;
            int maxDash = cachedDashSlash != null ? cachedDashSlash.MaxCharges : 3;
            int curDash = cachedDashSlash != null ? cachedDashSlash.CurrentCharges : 3;
            bool overloaded = cachedOverload != null && cachedOverload.IsOverloaded;
            float ovlNorm = cachedOverload != null ? cachedOverload.NormalizedRemaining : 0f;
            float ovlCd = cachedOverload != null ? cachedOverload.CooldownRemaining : 0f;

            float panelW = Mathf.Round(436f * s);
            float panelH = Mathf.Round(48f * s);
            bool criticalHp = curHp <= 1;
            Color wingAccent = criticalHp
                ? new Color(1.00f, 0.18f, 0.32f, 0.96f)
                : (overloaded ? new Color(1.00f, 0.24f, 0.62f, 0.96f) : new Color(0.12f, 0.90f, 1.00f, 0.95f));

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(x, 0f, panelW, panelH),
                Mathf.Round(10f * s),
                new Color(0.035f, 0.048f, 0.082f, 0.96f),
                new Color(0.22f, 0.32f, 0.46f, 0.85f),
                wingAccent,
                flushTopEdge: true);

            Color prev = GUI.color;
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;
            float cx = Mathf.Round(x + 16f * s);

            // 1. Real Pixel Feather VITALS inside recessed sockets
            float slotW = Mathf.Round(24f * s);
            float slotH = Mathf.Round(32f * s);
            float slotY = Mathf.Round(7f * s);
            float featherPulse = criticalHp ? (0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 8f)) : 1f;

            for (int i = 0; i < maxHp; i++)
            {
                bool intact = i < curHp;
                float fx = cx + i * (slotW + Mathf.Round(4f * s));
                Rect socket = new Rect(fx, slotY, slotW, slotH);

                // Dark recessed socket backing
                GUI.color = intact ? new Color(0.05f, 0.10f, 0.16f, 0.95f) : new Color(0.03f, 0.04f, 0.07f, 0.85f);
                GUI.DrawTexture(socket, tex);
                GUI.color = intact
                    ? (criticalHp ? new Color(1.00f, 0.22f, 0.35f, 0.72f * featherPulse) : new Color(0.15f, 0.84f, 1.00f, 0.48f))
                    : new Color(0.18f, 0.24f, 0.34f, 0.45f);
                DrawRectBorder(socket, 1f);

                // Feather sprite
                Texture2D fTex = intact ? CrowHudFontsAndArt.FeatherFullTex : CrowHudFontsAndArt.FeatherEmptyTex;
                GUI.color = intact
                    ? (criticalHp ? new Color(1.00f, 0.42f, 0.50f, featherPulse) : new Color(0.88f, 0.99f, 1.00f, 1f))
                    : new Color(0.35f, 0.42f, 0.52f, 0.42f);
                GUI.DrawTexture(new Rect(fx + 2f * s, slotY + 2f * s, slotW - 4f * s, slotH - 4f * s), fTex, ScaleMode.ScaleToFit);
            }
            GUI.color = prev;
            cx += maxHp * (slotW + Mathf.Round(4f * s)) + Mathf.Round(10f * s);

            DrawMetallicSeparator(cx, panelH, s);
            cx += Mathf.Round(12f * s);

            // 2. Dash-Slash [RMB] Katana Plasma Cells
            float iconSz = Mathf.Round(16f * s);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(cx, Mathf.Round(7f * s), iconSz, iconSz), CrowHudFontsAndArt.SlashIconTex, ScaleMode.ScaleToFit);
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(cx + iconSz + 4f * s, Mathf.Round(6f * s), 44f * s, 16f * s),
                "RMB", microTagStyle, new Color(0.60f, 0.84f, 0.98f, 0.95f));

            float cellW = Mathf.Round(15f * s);
            float cellH = Mathf.Round(20f * s);
            float cellY = Mathf.Round(23f * s);
            for (int i = 0; i < maxDash; i++)
            {
                bool charged = i < curDash;
                Texture2D cTex = charged ? CrowHudFontsAndArt.ChevronFullTex : CrowHudFontsAndArt.ChevronEmptyTex;
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(cx + i * (cellW + Mathf.Round(3f * s)), cellY, cellW, cellH), cTex, ScaleMode.ScaleToFit);
            }
            GUI.color = prev;
            cx += Mathf.Max(maxDash * (cellW + Mathf.Round(3f * s)), 64f * s) + Mathf.Round(12f * s);

            DrawMetallicSeparator(cx, panelH, s);
            cx += Mathf.Round(12f * s);

            // 3. Overload [Q] Core Module
            GUI.color = overloaded ? new Color(1.00f, 0.42f, 0.78f, 1f) : Color.white;
            GUI.DrawTexture(new Rect(cx, Mathf.Round(7f * s), Mathf.Round(14f * s), Mathf.Round(16f * s)),
                CrowHudFontsAndArt.OverloadIconTex, ScaleMode.ScaleToFit);
            GUI.color = prev;

            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(cx + 18f * s, Mathf.Round(6f * s), 108f * s, 16f * s),
                "[Q] OVERLOAD", microTagStyle,
                overloaded ? new Color(1.00f, 0.56f, 0.80f, 1f) : new Color(0.72f, 0.86f, 0.96f, 0.98f));

            float barW = Mathf.Round(116f * s);
            float barH = Mathf.Round(15f * s);
            Rect gaugeRect = new Rect(cx, Mathf.Round(24f * s), barW, barH);

            GUI.color = new Color(0.04f, 0.06f, 0.10f, 0.96f);
            GUI.DrawTexture(gaugeRect, tex);

            if (overloaded)
            {
                GUI.color = new Color(1.00f, 0.22f, 0.58f, 0.96f);
                GUI.DrawTexture(new Rect(gaugeRect.x + 2f, gaugeRect.y + 2f, Mathf.Max(0f, (barW - 4f) * ovlNorm), barH - 4f), tex);
                GUI.color = new Color(1.00f, 0.35f, 0.68f, 0.9f);
                DrawRectBorder(gaugeRect, 1f);
                CrowHudFontsAndArt.DrawShadowedText(gaugeRect, "ACTIVE", microTagStyle, Color.white);
            }
            else if (ovlCd > 0.05f)
            {
                float maxEstimatedCd = 6f;
                float fill = Mathf.Clamp01(1f - ovlCd / maxEstimatedCd);
                GUI.color = new Color(0.72f, 0.40f, 0.10f, 0.82f);
                GUI.DrawTexture(new Rect(gaugeRect.x + 2f, gaugeRect.y + 2f, (barW - 4f) * fill, barH - 4f), tex);
                GUI.color = new Color(0.92f, 0.60f, 0.22f, 0.85f);
                DrawRectBorder(gaugeRect, 1f);
                CrowHudFontsAndArt.DrawShadowedText(gaugeRect, $"{ovlCd:0.0}s", microTagStyle, new Color(1f, 0.92f, 0.76f, 1f));
            }
            else
            {
                // Sleek dark-emerald segmented cells with center badge so READY pops cleanly
                int segs = 5;
                float segGap = 2f;
                float segW = Mathf.Floor((barW - 6f - segGap * (segs - 1)) / segs);
                for (int i = 0; i < segs; i++)
                {
                    float sx = gaugeRect.x + 3f + i * (segW + segGap);
                    GUI.color = new Color(0.06f, 0.34f, 0.24f, 0.95f);
                    GUI.DrawTexture(new Rect(sx, gaugeRect.y + 2f, segW, barH - 4f), tex);
                    GUI.color = new Color(0.18f, 0.96f, 0.68f, 0.55f);
                    GUI.DrawTexture(new Rect(sx, gaugeRect.y + 2f, segW, 2f), tex);
                }
                GUI.color = new Color(0.20f, 0.96f, 0.68f, 0.85f);
                DrawRectBorder(gaugeRect, 1f);
                CrowHudFontsAndArt.DrawShadowedText(gaugeRect, "READY", microTagStyle, new Color(0.84f, 1.00f, 0.92f, 1f));
            }

            GUI.color = prev;
        }

        private void DrawCenterThreatBridge(float sw, float s)
        {
            var mgr = StageSectorManager.Instance;
            if (mgr == null) return;

            bool isBoss = mgr.IsBossStage;
            bool stageCleared = mgr.IsStageAllCleared;
            bool bossDefeated = mgr.IsBossDefeated;
            int totalInSector = 0;
            int aliveInSector = 0;
            string sectorLabel = isBoss ? "BOSS HANGAR" : $"SECTOR {mgr.ActiveSectorIndex + 1:00}";

            if (!isBoss && mgr.Sectors != null && mgr.ActiveSectorIndex >= 0 && mgr.ActiveSectorIndex < mgr.Sectors.Count)
            {
                var sec = mgr.Sectors[mgr.ActiveSectorIndex];
                if (!string.IsNullOrEmpty(sec.sectorName))
                {
                    sectorLabel = sec.sectorName.ToUpperInvariant();
                }
                for (int i = 0; i < sec.sectorEnemies.Count; i++)
                {
                    EnemyBase e = sec.sectorEnemies[i];
                    if (e == null) continue;
                    var opt = e.CachedOptionalMarker;
                    if (opt != null && !opt.IsCurrentlyRequired) continue;
                    totalInSector++;
                    bool isWaitingInAmbush = !sec.ambushTriggered && sec.ambushEnemies != null && sec.ambushEnemies.Contains(e);
                    if (isWaitingInAmbush || (e.gameObject.activeInHierarchy && !e.IsDead))
                    {
                        aliveInSector++;
                    }
                }
            }

            float panelW = Mathf.Round(456f * s);
            float panelH = Mathf.Round(50f * s);
            float panelX = Mathf.Round((sw - panelW) * 0.5f);

            Color bridgeAccent = (stageCleared || bossDefeated)
                ? new Color(0.24f, 1.00f, 0.62f, 0.96f)
                : new Color(0.98f, 0.22f, 0.42f, 0.96f);

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(panelX, 0f, panelW, panelH),
                Mathf.Round(12f * s),
                new Color(0.035f, 0.045f, 0.078f, 0.96f),
                new Color(0.24f, 0.34f, 0.48f, 0.85f),
                bridgeAccent,
                flushTopEdge: true);

            // Top crisp header line (cached to avoid per-frame string allocations)
            if (isBoss)
            {
                if (cachedHeaderStageTitle != mgr.StageDisplayTitle || cachedHeaderSectorLabel != null)
                {
                    cachedHeaderStageTitle = mgr.StageDisplayTitle;
                    cachedHeaderSectorLabel = null;
                    cachedHeaderLine = cachedHeaderStageTitle ?? string.Empty;
                }
            }
            else if (cachedHeaderStageTitle != mgr.StageDisplayTitle || cachedHeaderSectorLabel != sectorLabel)
            {
                cachedHeaderStageTitle = mgr.StageDisplayTitle;
                cachedHeaderSectorLabel = sectorLabel;
                cachedHeaderLine = $"{cachedHeaderStageTitle}   //   {cachedHeaderSectorLabel}";
            }
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(panelX + 18f * s, Mathf.Round(4f * s), panelW - 36f * s, Mathf.Round(18f * s)),
                cachedHeaderLine, sectorHeaderStyle, new Color(0.86f, 0.94f, 1.00f, 0.98f));

            Color prev = GUI.color;
            if (isBoss)
            {
                string bossStatus = bossDefeated ? "▶  POWER OUTAGE — 본부 오피스 진입" : "THREAT // MK-IV SECURITY MECH";
                Color bColor = bossDefeated ? new Color(0.28f, 1.0f, 0.62f, 1f) : new Color(1.0f, 0.38f, 0.48f, 1f);
                CrowHudFontsAndArt.DrawShadowedText(
                    new Rect(panelX + 18f * s, Mathf.Round(23f * s), panelW - 36f * s, Mathf.Round(22f * s)),
                    bossStatus, statusValueStyle, bColor);
                return;
            }

            if (stageCleared)
            {
                float pulse = 0.76f + 0.24f * Mathf.Sin(Time.unscaledTime * 5.2f);
                CrowHudFontsAndArt.DrawShadowedText(
                    new Rect(panelX + 18f * s, Mathf.Round(23f * s), panelW - 36f * s, Mathf.Round(22f * s)),
                    "▶▶  EXIT OPEN   //   다음 구역으로 이동",
                    statusValueStyle, new Color(0.28f, 1.0f, 0.62f, pulse));
                return;
            }

            // Target reticle diamond pips centered
            int displayCount = Mathf.Clamp(totalInSector, aliveInSector, 10);
            float pipSz = Mathf.Round(14f * s);
            float pipGap = Mathf.Round(4f * s);
            float pipsW = displayCount * (pipSz + pipGap);
            float labelW = Mathf.Round(102f * s);
            float totalRowW = labelW + pipsW;
            float startX = Mathf.Round(panelX + (panelW - totalRowW) * 0.5f);

            if (cachedTargetAlive != aliveInSector)
            {
                cachedTargetAlive = aliveInSector;
                cachedTargetText = $"TARGET {aliveInSector:00}";
            }
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(startX, Mathf.Round(24f * s), labelW, Mathf.Round(20f * s)),
                cachedTargetText, statusValueStyle, new Color(1.00f, 0.44f, 0.56f, 1f));

            float pipBaseX = startX + labelW + Mathf.Round(4f * s);
            float pipY = Mathf.Round(27f * s);
            int aliveShown = Mathf.Min(aliveInSector, displayCount);
            for (int i = 0; i < displayCount; i++)
            {
                bool isAlive = i < aliveShown;
                Texture2D pTex = isAlive ? CrowHudFontsAndArt.DiamondFullTex : CrowHudFontsAndArt.DiamondEmptyTex;
                GUI.color = isAlive ? Color.white : new Color(0.55f, 0.65f, 0.78f, 0.60f);
                GUI.DrawTexture(new Rect(pipBaseX + i * (pipSz + pipGap), pipY, pipSz, pipSz), pTex, ScaleMode.ScaleToFit);
            }
            GUI.color = prev;
        }

        private void DrawRightChronoWing(float sw, float marginX, float s)
        {
            float panelW = Mathf.Round(218f * s);
            float panelH = Mathf.Round(46f * s);
            float panelX = Mathf.Round(sw - marginX - panelW);

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(panelX, 0f, panelW, panelH),
                Mathf.Round(10f * s),
                new Color(0.035f, 0.048f, 0.082f, 0.96f),
                new Color(0.22f, 0.32f, 0.46f, 0.85f),
                new Color(0.12f, 0.90f, 1.00f, 0.94f),
                flushTopEdge: true);

            Color prev = GUI.color;
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;

            // Clock icon + digital chronometer
            float iconSz = Mathf.Round(16f * s);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(panelX + 16f * s, Mathf.Round(13f * s), iconSz, iconSz),
                CrowHudFontsAndArt.ClockIconTex, ScaleMode.ScaleToFit);

            int tenths = Mathf.FloorToInt(stageElapsedTimer * 10f);
            if (tenths != cachedTimerTenths)
            {
                cachedTimerTenths = tenths;
                int totalSec = tenths / 10;
                int mins = totalSec / 60;
                int secs = totalSec % 60;
                int frac = tenths % 10;
                cachedTimerText = $"{mins:00}:{secs:00}.{frac}";
            }
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(panelX + 38f * s, Mathf.Round(8f * s), 108f * s, Mathf.Round(28f * s)),
                cachedTimerText, timerMonoStyle, new Color(0.95f, 0.98f, 1.00f, 1f));

            // Tactile 3D-beveled ESC keycap chip
            Rect escRect = new Rect(panelX + panelW - 64f * s, Mathf.Round(10f * s), Mathf.Round(48f * s), Mathf.Round(22f * s));
            GUI.color = new Color(0.09f, 0.14f, 0.22f, 0.96f);
            GUI.DrawTexture(escRect, tex);
            GUI.color = new Color(0.28f, 0.56f, 0.78f, 0.85f);
            DrawRectBorder(escRect, 1f);
            GUI.color = new Color(0.36f, 0.90f, 1.00f, 0.32f);
            GUI.DrawTexture(new Rect(escRect.x + 1f, escRect.y + 1f, escRect.width - 2f, 2f), tex);
            GUI.color = prev;

            CrowHudFontsAndArt.DrawShadowedText(
                escRect, "ESC", keycapStyle, new Color(0.68f, 0.94f, 1.00f, 1f));
        }

        private void DrawTransientBanners(float sw, float s)
        {
            var mgr = StageSectorManager.Instance;
            if (mgr == null) return;

            bool showClear = mgr.SectorClearBannerTimer > 0f && !string.IsNullOrEmpty(mgr.ActiveBannerText);
            bool showStage = !showClear && mgr.StageBannerTimer > 0f;
            if (!showClear && !showStage) return;

            float alpha = showClear ? Mathf.Clamp01(mgr.SectorClearBannerTimer * 2f) : Mathf.Clamp01(mgr.StageBannerTimer);
            string txt = showClear ? mgr.ActiveBannerText : mgr.StageDisplayTitle;
            Color accent = showClear ? new Color(0.26f, 1.0f, 0.60f, alpha) : new Color(0.16f, 0.94f, 1.0f, alpha);

            float w = Mathf.Round(showClear ? 640f * s : 520f * s);
            float h = Mathf.Round(46f * s);
            float bx = Mathf.Round((sw - w) * 0.5f);
            float by = Mathf.Round(66f * s);

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(bx, by, w, h),
                Mathf.Round(9f * s),
                new Color(0.025f, 0.035f, 0.065f, 0.92f * alpha),
                new Color(accent.r, accent.g, accent.b, 0.55f * alpha),
                accent,
                flushTopEdge: false);

            Rect tr = new Rect(bx, by, w, h);
            bannerStyle.normal.textColor = new Color(0.14f, 0.94f, 1f, 0.48f * alpha);
            GUI.Label(new Rect(tr.x - 2f, tr.y, tr.width, tr.height), txt, bannerStyle);
            bannerStyle.normal.textColor = new Color(1.0f, 0.16f, 0.34f, 0.48f * alpha);
            GUI.Label(new Rect(tr.x + 2f, tr.y, tr.width, tr.height), txt, bannerStyle);
            bannerStyle.normal.textColor = new Color(0.98f, 0.99f, 1f, alpha);
            GUI.Label(tr, txt, bannerStyle);
        }

        private void DrawOffscreenEnemyEdgeMarkers(float sw, float sh, float s)
        {
            var mgr = StageSectorManager.Instance;
            if (mgr == null) return;

            mgr.FillRemainingTrackableEnemies(offscreenEnemyScratch, out bool huntActive, out float idleSeconds);
            if (offscreenEnemyScratch.Count == 0 || (!huntActive && idleSeconds < 1.5f)) return;

            Camera cam = Camera.main;
            if (cam == null) return;

            float pulse = 0.68f + 0.32f * Mathf.Sin(Time.unscaledTime * 5.5f);
            float boxW = Mathf.Round(116f * s);
            float boxH = Mathf.Round(26f * s);
            float edgeMarginX = Mathf.Round(16f * s);
            float minY = Mathf.Round(68f * s);
            float maxY = Mathf.Round(sh - 24f * s - boxH);

            Vector2 refOrigin = cachedHealth != null
                ? (Vector2)cachedHealth.transform.position
                : (Vector2)cam.transform.position;

            int leftSlot = 0;
            int rightSlot = 0;
            Color prev = GUI.color;

            for (int i = 0; i < offscreenEnemyScratch.Count; i++)
            {
                EnemyBase e = offscreenEnemyScratch[i];
                if (e == null || e.IsDead || !e.gameObject.activeInHierarchy) continue;

                Vector3 worldPos = e.transform.position + new Vector3(0f, 0.9f, 0f);
                Vector3 vp = cam.WorldToViewportPoint(worldPos);
                if (vp.z > 0f && vp.x >= 0.03f && vp.x <= 0.97f && vp.y >= 0.03f && vp.y <= 0.97f)
                {
                    continue;
                }

                bool offLeft = vp.x < 0.03f;
                bool offRight = vp.x > 0.97f;
                bool offTop = vp.y > 0.97f;
                bool offBottom = vp.y < 0.03f;

                float gx = Mathf.Clamp(vp.x * sw - boxW * 0.5f, edgeMarginX, sw - edgeMarginX - boxW);
                float gy = Mathf.Clamp((1f - vp.y) * sh - boxH * 0.5f, minY, maxY);

                if (offLeft && !offRight)
                {
                    gy = Mathf.Clamp(gy + leftSlot * (boxH + 6f * s), minY, maxY);
                    leftSlot++;
                }
                else if (offRight && !offLeft)
                {
                    gy = Mathf.Clamp(gy + rightSlot * (boxH + 6f * s), minY, maxY);
                    rightSlot++;
                }

                float distMeters = Vector2.Distance(refOrigin, (Vector2)e.transform.position);
                string label;
                if (offLeft) label = $"◀ 잔여적 {distMeters:0}m";
                else if (offRight) label = $"잔여적 {distMeters:0}m ▶";
                else if (offTop) label = $"▲ 잔여적 {distMeters:0}m";
                else label = $"▼ 잔여적 {distMeters:0}m";

                Rect r = new Rect(Mathf.Round(gx), Mathf.Round(gy), boxW, boxH);
                Color accent = new Color(1.00f, 0.24f, 0.34f, pulse);
                CrowHudFontsAndArt.DrawTacticalBevelPlate(
                    r,
                    Mathf.Round(6f * s),
                    new Color(0.06f, 0.02f, 0.035f, 0.90f),
                    new Color(1.00f, 0.24f, 0.34f, 0.65f * pulse),
                    accent,
                    flushTopEdge: false);

                CrowHudFontsAndArt.DrawShadowedText(r, label, sectorHeaderStyle, new Color(1.00f, 0.86f, 0.88f, 0.96f));
            }

            GUI.color = prev;
        }

        private static void DrawMetallicSeparator(float x, float panelH, float s)
        {
            Color prev = GUI.color;
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;
            float rx = Mathf.Round(x);
            GUI.color = new Color(0.02f, 0.03f, 0.05f, 0.9f);
            GUI.DrawTexture(new Rect(rx, Mathf.Round(8f * s), 1f, panelH - Mathf.Round(18f * s)), tex);
            GUI.color = new Color(0.28f, 0.42f, 0.58f, 0.55f);
            GUI.DrawTexture(new Rect(rx + 1f, Mathf.Round(8f * s), 1f, panelH - Mathf.Round(18f * s)), tex);
            GUI.color = prev;
        }

        private static void DrawRectBorder(Rect r, float t)
        {
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), tex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), tex);
            GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), tex);
            GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), tex);
        }

        private void EnsureStyles(float s)
        {
            int key = Mathf.RoundToInt(s * 100f);
            if (microTagStyle != null && cachedScaleKey == key) return;
            cachedScaleKey = key;

            Font boldPixel = CrowHudFontsAndArt.GetDisplayFont();
            Font compactPixel = CrowHudFontsAndArt.GetCompactFont();
            Font monoPixel = CrowHudFontsAndArt.GetMonoFont();

            microTagStyle = new GUIStyle(GUI.skin.label)
            {
                font = compactPixel,
                fontSize = Mathf.Max(9, Mathf.RoundToInt(10f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };

            keycapStyle = new GUIStyle(GUI.skin.label)
            {
                font = boldPixel,
                fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };

            sectorHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                font = compactPixel,
                fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };

            statusValueStyle = new GUIStyle(GUI.skin.label)
            {
                font = boldPixel,
                fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };

            timerMonoStyle = new GUIStyle(GUI.skin.label)
            {
                font = monoPixel,
                fontSize = Mathf.Max(14, Mathf.RoundToInt(17f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft
            };

            bannerStyle = new GUIStyle(GUI.skin.label)
            {
                font = boldPixel,
                fontSize = Mathf.Max(14, Mathf.RoundToInt(18f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };
        }
    }
}
