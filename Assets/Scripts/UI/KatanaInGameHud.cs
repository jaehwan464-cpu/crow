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
    /// - 좌측: 실제 깃털 스프라이트(HP) + 대시 일섬(RMB) 에너지 셀 + 오버로드(SHIFT) 코어 게이지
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
        private BossSecurityRobot cachedBoss;
        private float stageElapsedTimer;
        private int cachedBossHp = -1;
        private int cachedBossMaxHp = -1;
        private string cachedBossHpText = "8/8";

        private GUIStyle microTagStyle;
        private GUIStyle overloadTitleStyle;
        private GUIStyle overloadBadgeStyle;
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
        private int cachedOverloadCdTenths = -1;
        private string cachedOverloadCdText = "OVERHEAT 0.0s";
        private int cachedOverloadActiveTenths = -1;
        private string cachedOverloadActiveText = "ACTIVE 5.0s";
        private int cachedOverloadPct = -1;
        private string cachedOverloadPctText = "0%";
        private int cachedOverloadDisplayCost = -1;
        private int cachedOverloadCurHp = -1;
        private string cachedOverloadCostBadge = "-2 HP · DELAY++";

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
            _ = CrowHudFontsAndArt.SoftGlowTex;
            _ = CrowHudFontsAndArt.ScanlineTex;
            _ = CrowHudFontsAndArt.HazardStripeTex;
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
            cachedBoss = null;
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
            float s = Mathf.Clamp(sh / 1080f, 0.78f, 1.35f);
            EnsureStyles(s);

            DrawOverloadVisorOverlay(sw, sh, s);
            DrawTopHeaderRail(sw, s);
            DrawLeftCombatWing(12f * s, s);
            DrawCenterThreatBridge(sw, s);
            DrawRightChronoWing(sw, 12f * s, s);
            DrawTransientBanners(sw, s);
            DrawOffscreenEnemyEdgeMarkers(sw, sh, s);
        }

        private void DrawOverloadVisorOverlay(float sw, float sh, float s)
        {
            if (cachedOverload == null || !cachedOverload.IsOverloaded) return;

            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 11f);
            float arm = Mathf.Round(34f * s);
            float thick = Mathf.Max(2f, Mathf.Round(2.5f * s));
            float m = Mathf.Round(12f * s);
            Color prev = GUI.color;
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;

            Color mag = new Color(1.00f, 0.24f, 0.64f, 0.72f * pulse);
            Color cyan = new Color(0.18f, 0.96f, 1.00f, 0.55f * pulse);

            // Bottom-left & bottom-right visor brackets + subtle outer glow
            CrowHudFontsAndArt.DrawSoftGlow(new Rect(m, sh - m - arm * 0.4f, arm * 0.5f, arm * 0.4f), new Color(mag.r, mag.g, mag.b, 0.22f * pulse), 10f * s);
            CrowHudFontsAndArt.DrawSoftGlow(new Rect(sw - m - arm * 0.5f, sh - m - arm * 0.4f, arm * 0.5f, arm * 0.4f), new Color(cyan.r, cyan.g, cyan.b, 0.22f * pulse), 10f * s);

            GUI.color = mag;
            GUI.DrawTexture(new Rect(m, sh - m - thick, arm, thick), tex);
            GUI.DrawTexture(new Rect(m, sh - m - arm, thick, arm), tex);
            GUI.color = cyan;
            GUI.DrawTexture(new Rect(m + 4f * s, sh - m - 6f * s, arm * 0.45f, 1f), tex);

            GUI.color = cyan;
            GUI.DrawTexture(new Rect(sw - m - arm, sh - m - thick, arm, thick), tex);
            GUI.DrawTexture(new Rect(sw - m - thick, sh - m - arm, thick, arm), tex);
            GUI.color = mag;
            GUI.DrawTexture(new Rect(sw - m - 4f * s - arm * 0.45f, sh - m - 6f * s, arm * 0.45f, 1f), tex);

            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(m + arm + 6f * s, sh - m - 16f * s, 140f * s, 14f * s),
                "OVERDRIVE // SYNC", microTagStyle, new Color(1.00f, 0.62f, 0.88f, 0.82f * pulse));

            GUI.color = prev;
        }

        /// <summary>
        /// 화면 최상단(y=0)에 연속적으로 뻗는 16비트 사이버네틱 다크 스틸 레일.
        /// </summary>
        private void DrawTopHeaderRail(float sw, float s)
        {
            float railH = Mathf.Round(38f * s);
            Color prev = GUI.color;
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;
            bool overloaded = cachedOverload != null && cachedOverload.IsOverloaded;

            // Main dark gunmetal header band + subtle scanline texture
            GUI.color = new Color(0.022f, 0.030f, 0.054f, 0.92f);
            GUI.DrawTexture(new Rect(0f, 0f, sw, railH), tex);
            GUI.color = new Color(0.45f, 0.80f, 1f, 0.06f);
            GUI.DrawTextureWithTexCoords(new Rect(0f, 0f, sw, railH), CrowHudFontsAndArt.ScanlineTex, new Rect(0f, 0f, sw / 4f, railH / 4f));

            // Telemetry ruler tick graduations across top rail
            float tickStep = Mathf.Round(36f * s);
            GUI.color = new Color(0.32f, 0.56f, 0.78f, 0.24f);
            for (float tx = tickStep; tx < sw - tickStep; tx += tickStep)
            {
                float th = (Mathf.RoundToInt(tx / tickStep) % 3 == 0) ? 5f : 2.5f;
                GUI.DrawTexture(new Rect(tx, railH - th - 2f, 1f, th), tex);
            }

            // Upper steel highlight + mid hairline + glowing neon rail rim + traveling pulse
            GUI.color = new Color(0.28f, 0.42f, 0.62f, 0.28f);
            GUI.DrawTexture(new Rect(0f, 0f, sw, 2f), tex);
            GUI.color = new Color(0.10f, 0.20f, 0.34f, 0.45f);
            GUI.DrawTexture(new Rect(0f, Mathf.Round(railH * 0.5f), sw, 1f), tex);

            Color rimCol = overloaded ? new Color(1.00f, 0.26f, 0.66f, 0.88f) : new Color(0.16f, 0.66f, 0.92f, 0.78f);
            GUI.color = rimCol;
            GUI.DrawTexture(new Rect(0f, railH - 2f, sw, 2f), tex);
            CrowHudFontsAndArt.DrawAnimatedSweep(new Rect(0f, railH - 2f, sw, 2f),
                overloaded ? new Color(1f, 0.72f, 0.92f, 0.85f) : new Color(0.55f, 0.98f, 1f, 0.75f), 0.32f, 0.14f);

            GUI.color = new Color(0f, 0f, 0f, 0.50f);
            GUI.DrawTexture(new Rect(0f, railH, sw, Mathf.Round(5f * s)), tex);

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
            float ovlGaugePct = cachedOverload != null ? cachedOverload.CurrentGauge : 0f;
            float ovlGaugeNorm = cachedOverload != null ? cachedOverload.GaugeNormalized : 0f;
            float ovlRemTime = cachedOverload != null ? cachedOverload.RemainingTime : 0f;
            int ovlUses = cachedOverload != null ? cachedOverload.ConsecutiveUses : 0;

            float panelW = Mathf.Round(576f * s);
            float panelH = Mathf.Round(78f * s);
            bool criticalHp = curHp <= 1;
            Color wingAccent = overloaded
                ? new Color(1.00f, 0.24f, 0.62f, 0.98f)
                : (ovlCd > 0.05f
                    ? new Color(1.00f, 0.44f, 0.20f, 0.96f)
                    : (criticalHp ? new Color(1.00f, 0.18f, 0.32f, 0.96f) : new Color(0.12f, 0.90f, 1.00f, 0.96f)));

            CrowHudFontsAndArt.DrawSoftGlow(
                new Rect(x + 8f * s, 0f, panelW - 16f * s, panelH + 4f * s),
                new Color(wingAccent.r, wingAccent.g, wingAccent.b, overloaded ? 0.24f : 0.14f),
                6f * s);

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(x, 0f, panelW, panelH),
                Mathf.Round(12f * s),
                new Color(0.026f, 0.038f, 0.072f, 0.96f),
                new Color(0.28f, 0.42f, 0.62f, 0.92f),
                wingAccent,
                flushTopEdge: true);

            Color prev = GUI.color;
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;
            float cx = Mathf.Round(x + 16f * s);

            // 1. Real Pixel Feather VITALS inside backlit recessed sockets
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(cx, Mathf.Round(8f * s), Mathf.Round(102f * s), Mathf.Round(16f * s)),
                "VITALS", microTagStyle,
                criticalHp ? new Color(1.00f, 0.44f, 0.52f, 1f) : new Color(0.68f, 0.90f, 1.00f, 0.98f));

            float slotW = Mathf.Round(30f * s);
            float slotH = Mathf.Round(40f * s);
            float slotY = Mathf.Round(27f * s);
            float featherPulse = criticalHp ? (0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 8f)) : 1f;

            for (int i = 0; i < maxHp; i++)
            {
                bool intact = i < curHp;
                float fx = cx + i * (slotW + Mathf.Round(5f * s));
                Rect socket = new Rect(fx, slotY, slotW, slotH);

                if (intact)
                {
                    Color fGlow = criticalHp
                        ? new Color(1.00f, 0.20f, 0.36f, 0.38f * featherPulse)
                        : new Color(0.14f, 0.88f, 1.00f, 0.26f);
                    CrowHudFontsAndArt.DrawSoftGlow(socket, fGlow, 3f * s);
                }

                GUI.color = intact ? new Color(0.05f, 0.12f, 0.20f, 0.96f) : new Color(0.03f, 0.04f, 0.07f, 0.85f);
                GUI.DrawTexture(socket, tex);
                GUI.color = intact
                    ? (criticalHp ? new Color(1.00f, 0.28f, 0.42f, 0.88f * featherPulse) : new Color(0.24f, 0.92f, 1.00f, 0.72f))
                    : new Color(0.18f, 0.24f, 0.34f, 0.45f);
                DrawRectBorder(socket, 1f);

                if (intact)
                {
                    GUI.color = criticalHp
                        ? new Color(1.00f, 0.48f, 0.58f, 0.75f * featherPulse)
                        : new Color(0.55f, 0.98f, 1.00f, 0.55f);
                    GUI.DrawTexture(new Rect(socket.x + 2f, socket.y + 1f, socket.width - 4f, 2f), tex);
                    GUI.DrawTexture(new Rect(socket.x + 4f, socket.yMax - 3f, socket.width - 8f, 2f), tex);
                }

                Texture2D fTex = intact ? CrowHudFontsAndArt.FeatherFullTex : CrowHudFontsAndArt.FeatherEmptyTex;
                GUI.color = intact
                    ? (criticalHp ? new Color(1.00f, 0.46f, 0.54f, featherPulse) : new Color(0.94f, 1.00f, 1.00f, 1f))
                    : new Color(0.35f, 0.42f, 0.52f, 0.40f);
                GUI.DrawTexture(new Rect(fx + 3f * s, slotY + 3f * s, slotW - 6f * s, slotH - 6f * s), fTex, ScaleMode.ScaleToFit);
            }
            GUI.color = prev;
            cx += maxHp * (slotW + Mathf.Round(5f * s)) + Mathf.Round(11f * s);

            DrawMetallicSeparator(cx, panelH, s);
            cx += Mathf.Round(13f * s);

            // 2. Dash-Slash [RMB] Katana Plasma Cells
            float iconSz = Mathf.Round(18f * s);
            if (curDash > 0)
            {
                CrowHudFontsAndArt.DrawSoftGlow(new Rect(cx, Mathf.Round(7f * s), iconSz, iconSz), new Color(0.20f, 0.92f, 1f, 0.34f), 3f * s);
            }
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(cx, Mathf.Round(7f * s), iconSz, iconSz), CrowHudFontsAndArt.SlashIconTex, ScaleMode.ScaleToFit);
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(cx + iconSz + 5f * s, Mathf.Round(8f * s), Mathf.Round(68f * s), Mathf.Round(16f * s)),
                "RMB DASH", microTagStyle, new Color(0.68f, 0.92f, 1.00f, 0.98f));

            float cellW = Mathf.Round(22f * s);
            float cellH = Mathf.Round(30f * s);
            float cellY = Mathf.Round(31f * s);
            float dashShimmer = 0.80f + 0.20f * Mathf.Sin(Time.unscaledTime * 5.2f);
            for (int i = 0; i < maxDash; i++)
            {
                bool charged = i < curDash;
                float cellX = cx + i * (cellW + Mathf.Round(5f * s));
                Rect cellBg = new Rect(cellX - 1f, cellY - 1f, cellW + 2f, cellH + 2f);
                if (charged)
                {
                    bool topActive = i == curDash - 1;
                    CrowHudFontsAndArt.DrawSoftGlow(cellBg, new Color(0.18f, 0.90f, 1.00f, topActive ? 0.34f * dashShimmer : 0.20f), 3f * s);
                }
                GUI.color = charged ? new Color(0.05f, 0.16f, 0.26f, 0.92f) : new Color(0.03f, 0.04f, 0.07f, 0.72f);
                GUI.DrawTexture(cellBg, tex);
                GUI.color = charged ? new Color(0.24f, 0.92f, 1.00f, 0.68f) : new Color(0.18f, 0.24f, 0.34f, 0.38f);
                DrawRectBorder(cellBg, 1f);
                if (charged)
                {
                    GUI.color = new Color(0.62f, 0.98f, 1.00f, 0.55f);
                    GUI.DrawTexture(new Rect(cellBg.x + 2f, cellBg.y + 1f, cellBg.width - 4f, 1.5f), tex);
                }

                Texture2D cTex = charged ? CrowHudFontsAndArt.ChevronFullTex : CrowHudFontsAndArt.ChevronEmptyTex;
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(cellX + 1f, cellY + 1f, cellW - 2f, cellH - 2f), cTex, ScaleMode.ScaleToFit);
            }
            GUI.color = prev;
            cx += Mathf.Max(maxDash * (cellW + Mathf.Round(5f * s)), 84f * s) + Mathf.Round(12f * s);

            DrawMetallicSeparator(cx, panelH, s);
            cx += Mathf.Round(14f * s);

            // 3. Overload [SHIFT] Core Module (Hero High-Craft Neon Gauge)
            float modW = Mathf.Round(x + panelW - cx - 16f * s);
            float ovlIconSz = Mathf.Round(20f * s);
            Color ovlIconGlow = overloaded
                ? new Color(1.00f, 0.28f, 0.70f, 0.45f)
                : (ovlCd > 0.05f ? new Color(1.00f, 0.42f, 0.16f, 0.35f) : new Color(0.24f, 0.94f, 1.00f, 0.38f));
            CrowHudFontsAndArt.DrawSoftGlow(new Rect(cx, Mathf.Round(7f * s), ovlIconSz, ovlIconSz), ovlIconGlow, 3f * s);
            GUI.color = overloaded
                ? new Color(1.00f, 0.48f, 0.82f, 1f)
                : (ovlCd > 0.05f ? new Color(1.00f, 0.54f, 0.26f, 1f) : new Color(0.82f, 0.99f, 1.00f, 1f));
            GUI.DrawTexture(new Rect(cx, Mathf.Round(7f * s), ovlIconSz, ovlIconSz),
                CrowHudFontsAndArt.OverloadIconTex, ScaleMode.ScaleToFit);
            GUI.color = prev;

            // Illuminated [SHIFT] mini-keycap + OVERLOAD title
            float keyW = Mathf.Round(50f * s);
            float keyH = Mathf.Round(17f * s);
            Rect shiftKeyRect = new Rect(cx + ovlIconSz + 4f * s, Mathf.Round(7f * s), keyW, keyH);
            Color keyRim = overloaded
                ? new Color(1.00f, 0.36f, 0.74f, 0.95f)
                : (ovlCd > 0.05f ? new Color(1.00f, 0.46f, 0.22f, 0.85f) : new Color(0.24f, 0.88f, 1.00f, 0.88f));
            GUI.color = new Color(0.06f, 0.11f, 0.18f, 0.96f);
            GUI.DrawTexture(shiftKeyRect, tex);
            GUI.color = keyRim;
            DrawRectBorder(shiftKeyRect, 1f);
            GUI.color = new Color(keyRim.r, keyRim.g, keyRim.b, 0.42f);
            GUI.DrawTexture(new Rect(shiftKeyRect.x + 1f, shiftKeyRect.y + 1f, shiftKeyRect.width - 2f, 1.5f), tex);
            GUI.color = prev;
            CrowHudFontsAndArt.DrawShadowedText(shiftKeyRect, "SHIFT", microTagStyle, new Color(0.92f, 0.99f, 1.00f, 1f));

            Color ovlTitleCol = overloaded
                ? new Color(1.00f, 0.62f, 0.88f, 1f)
                : (ovlCd > 0.05f
                    ? new Color(1.00f, 0.66f, 0.40f, 1f)
                    : (ovlUses == 1 ? new Color(1.00f, 0.86f, 0.42f, 1f) : new Color(0.88f, 0.97f, 1.00f, 1f)));

            float titleX = shiftKeyRect.xMax + 5f * s;
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(titleX, Mathf.Round(7f * s), Mathf.Round(96f * s), Mathf.Round(18f * s)),
                "OVERLOAD", overloadTitleStyle, ovlTitleCol);

            // Top-right crisp status / HP-cost pill badge
            float badgeW = Mathf.Round(110f * s);
            float badgeH = Mathf.Round(18f * s);
            Rect badgeRect = new Rect(cx + modW - badgeW, Mathf.Round(7f * s), badgeW, badgeH);
            bool freeReady = ovlGaugePct >= 99.9f;
            int plannedCost = cachedOverload != null ? cachedOverload.GetPlannedHealthCost() : 2;

            string badgeText;
            Color badgeBg;
            Color badgeBorder;
            Color badgeTextCol;

            if (overloaded)
            {
                int actTenths = Mathf.Max(0, Mathf.CeilToInt(ovlRemTime * 10f));
                if (actTenths != cachedOverloadActiveTenths)
                {
                    cachedOverloadActiveTenths = actTenths;
                    cachedOverloadActiveText = $"ACTIVE {actTenths / 10f:0.0}s";
                }
                badgeText = cachedOverloadActiveText;
                badgeBg = new Color(0.38f, 0.06f, 0.22f, 0.96f);
                badgeBorder = new Color(1.00f, 0.34f, 0.72f, 0.98f);
                badgeTextCol = new Color(1.00f, 0.88f, 0.96f, 1f);
            }
            else if (ovlCd > 0.05f)
            {
                int cdTenths = Mathf.Max(0, Mathf.CeilToInt(ovlCd * 10f));
                if (cdTenths != cachedOverloadCdTenths)
                {
                    cachedOverloadCdTenths = cdTenths;
                    cachedOverloadCdText = $"COOL {cdTenths / 10f:0.0}s";
                }
                badgeText = cachedOverloadCdText;
                badgeBg = new Color(0.36f, 0.08f, 0.05f, 0.96f);
                badgeBorder = new Color(1.00f, 0.44f, 0.20f, 0.98f);
                badgeTextCol = new Color(1.00f, 0.88f, 0.76f, 1f);
            }
            else if (freeReady)
            {
                badgeText = "FREE // 0 HP";
                badgeBg = new Color(0.04f, 0.30f, 0.19f, 0.96f);
                badgeBorder = new Color(0.28f, 1.00f, 0.70f, 0.98f);
                badgeTextCol = new Color(0.88f, 1.00f, 0.94f, 1f);
            }
            else
            {
                if (plannedCost != cachedOverloadDisplayCost || curHp != cachedOverloadCurHp)
                {
                    cachedOverloadDisplayCost = plannedCost;
                    cachedOverloadCurHp = curHp;
                    int actualLoss = Mathf.Min(plannedCost, Mathf.Max(0, curHp - 1));
                    cachedOverloadCostBadge = actualLoss > 0
                        ? (plannedCost <= 1 ? $"-{actualLoss}HP · DELAY" : $"-{actualLoss}HP · DELAY+")
                        : (plannedCost <= 1 ? "DELAY+" : "DELAY++");
                }
                badgeText = cachedOverloadCostBadge;
                if (plannedCost <= 1)
                {
                    badgeBg = new Color(0.06f, 0.20f, 0.32f, 0.96f);
                    badgeBorder = new Color(0.28f, 0.88f, 1.00f, 0.92f);
                    badgeTextCol = new Color(0.86f, 0.98f, 1.00f, 1f);
                }
                else
                {
                    badgeBg = new Color(0.30f, 0.12f, 0.05f, 0.96f);
                    badgeBorder = new Color(1.00f, 0.58f, 0.24f, 0.94f);
                    badgeTextCol = new Color(1.00f, 0.90f, 0.74f, 1f);
                }
            }

            CrowHudFontsAndArt.DrawSoftGlow(badgeRect, new Color(badgeBorder.r, badgeBorder.g, badgeBorder.b, 0.24f), 3f * s);
            GUI.color = badgeBg;
            GUI.DrawTexture(badgeRect, tex);
            GUI.color = badgeBorder;
            DrawRectBorder(badgeRect, 1f);
            GUI.color = new Color(badgeBorder.r, badgeBorder.g, badgeBorder.b, 0.45f);
            GUI.DrawTexture(new Rect(badgeRect.x + 2f, badgeRect.y + 1f, badgeRect.width - 4f, 1.5f), tex);
            GUI.color = prev;
            CrowHudFontsAndArt.DrawShadowedText(badgeRect, badgeText, overloadBadgeStyle, badgeTextCol);

            // Middle Hero Gauge Bar (chunky 22px tall with 10 discrete 10% energy cells, neon bloom & sweep)
            float barW = modW;
            float barH = Mathf.Round(22f * s);
            Rect gaugeRect = new Rect(cx, Mathf.Round(30f * s), barW, barH);

            Color gaugeGlowCol = overloaded
                ? new Color(1.00f, 0.22f, 0.64f, 0.40f)
                : (ovlCd > 0.05f
                    ? new Color(1.00f, 0.38f, 0.16f, 0.28f)
                    : (freeReady
                        ? new Color(0.20f, 1.00f, 0.68f, 0.36f)
                        : (plannedCost <= 1 ? new Color(0.16f, 0.86f, 1.00f, 0.22f) : new Color(0.96f, 0.52f, 0.18f, 0.20f))));
            CrowHudFontsAndArt.DrawSoftGlow(gaugeRect, gaugeGlowCol, 4f * s);

            GUI.color = new Color(0.022f, 0.035f, 0.065f, 0.98f);
            GUI.DrawTexture(gaugeRect, tex);

            if (overloaded)
            {
                float pulse = 0.84f + 0.16f * Mathf.Sin(Time.unscaledTime * 14f);
                float fillW = Mathf.Max(0f, (barW - 6f) * ovlNorm);
                Rect fillRect = new Rect(gaugeRect.x + 3f, gaugeRect.y + 3f, fillW, barH - 6f);
                GUI.color = new Color(0.92f, 0.14f, 0.54f, 0.96f * pulse);
                GUI.DrawTexture(fillRect, tex);
                if (fillW > 4f)
                {
                    GUI.color = new Color(1.00f, 0.66f, 0.88f, 0.42f * pulse);
                    GUI.DrawTextureWithTexCoords(fillRect, CrowHudFontsAndArt.HazardStripeTex,
                        new Rect(-Time.unscaledTime * 1.8f, 0f, Mathf.Max(1f, fillW / 16f), 1f));
                    CrowHudFontsAndArt.DrawAnimatedSweep(fillRect, new Color(1f, 0.78f, 0.94f, 0.55f), 1.6f, 0.22f);
                }
                GUI.color = new Color(1.00f, 0.66f, 0.90f, 0.92f);
                GUI.DrawTexture(new Rect(gaugeRect.x + 3f, gaugeRect.y + 3f, fillW, 3f), tex);
                GUI.color = new Color(1.00f, 0.36f, 0.72f, 0.98f);
                DrawRectBorder(gaugeRect, 1.5f);
                CrowHudFontsAndArt.DrawShadowedText(gaugeRect, "OVERDRIVE", overloadBadgeStyle, Color.white);
            }
            else if (ovlCd > 0.05f)
            {
                float maxCd = (cachedOverload != null && cachedOverload.LastPenaltyDuration > 0.1f)
                    ? cachedOverload.LastPenaltyDuration
                    : 16f;
                float fill = Mathf.Clamp01(1f - ovlCd / maxCd);
                float fillW = Mathf.Max(0f, (barW - 6f) * fill);
                Rect fillRect = new Rect(gaugeRect.x + 3f, gaugeRect.y + 3f, fillW, barH - 6f);
                GUI.color = new Color(0.76f, 0.20f, 0.08f, 0.94f);
                GUI.DrawTexture(fillRect, tex);
                if (fillW > 4f)
                {
                    GUI.color = new Color(1.00f, 0.54f, 0.24f, 0.34f);
                    GUI.DrawTextureWithTexCoords(fillRect, CrowHudFontsAndArt.HazardStripeTex,
                        new Rect(Time.unscaledTime * 0.65f, 0f, Mathf.Max(1f, fillW / 16f), 1f));
                }
                GUI.color = new Color(1.00f, 0.62f, 0.28f, 0.78f);
                GUI.DrawTexture(new Rect(gaugeRect.x + 3f, gaugeRect.y + 3f, fillW, 2.5f), tex);
                GUI.color = new Color(1.00f, 0.42f, 0.18f, 0.96f);
                DrawRectBorder(gaugeRect, 1.5f);
                CrowHudFontsAndArt.DrawShadowedText(gaugeRect, "OVERHEAT", overloadBadgeStyle, new Color(1f, 0.92f, 0.82f, 1f));
            }
            else
            {
                int segs = 10;
                float segGap = Mathf.Max(1.5f, Mathf.Round(2f * s));
                float segW = (barW - 6f - segGap * (segs - 1)) / segs;
                float segStep = 1f / segs;
                float maxShimmer = freeReady ? (0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 6f)) : 1f;

                Color fillCore = freeReady
                    ? new Color(0.08f, 0.54f, 0.38f, 0.96f * maxShimmer)
                    : (plannedCost <= 1 ? new Color(0.08f, 0.42f, 0.60f, 0.96f) : new Color(0.50f, 0.24f, 0.08f, 0.96f));
                Color fillHighlight = freeReady
                    ? new Color(0.34f, 1.00f, 0.78f, 0.94f * maxShimmer)
                    : (plannedCost <= 1 ? new Color(0.32f, 0.96f, 1.00f, 0.90f) : new Color(1.00f, 0.68f, 0.28f, 0.88f));
                Color borderCol = freeReady
                    ? new Color(0.30f, 1.00f, 0.76f, 0.98f)
                    : (plannedCost <= 1 ? new Color(0.28f, 0.92f, 1.00f, 0.90f) : new Color(0.98f, 0.60f, 0.26f, 0.90f));

                for (int i = 0; i < segs; i++)
                {
                    float sx = gaugeRect.x + 3f + i * (segW + segGap);
                    GUI.color = new Color(0.055f, 0.085f, 0.135f, 0.94f);
                    GUI.DrawTexture(new Rect(sx, gaugeRect.y + 3f, segW, barH - 6f), tex);

                    float segFill = Mathf.Clamp01((ovlGaugeNorm - i * segStep) / segStep);
                    if (segFill > 0.01f)
                    {
                        float fw = Mathf.Max(1.5f, segW * segFill);
                        Rect sr = new Rect(sx, gaugeRect.y + 3f, fw, barH - 6f);
                        GUI.color = fillCore;
                        GUI.DrawTexture(sr, tex);
                        GUI.color = fillHighlight;
                        GUI.DrawTexture(new Rect(sx, gaugeRect.y + 3f, fw, 3f), tex);
                        GUI.color = new Color(fillHighlight.r, fillHighlight.g, fillHighlight.b, 0.35f);
                        GUI.DrawTexture(new Rect(sx, gaugeRect.y + barH - 5f, fw, 2f), tex);
                    }
                }

                // Traveling energy glint across filled gauge portion
                if (ovlGaugeNorm > 0.04f)
                {
                    Rect filledSpan = new Rect(gaugeRect.x + 3f, gaugeRect.y + 3f, (barW - 6f) * ovlGaugeNorm, barH - 6f);
                    if (freeReady)
                    {
                        GUI.color = new Color(0.55f, 1.00f, 0.86f, 0.26f * maxShimmer);
                        GUI.DrawTextureWithTexCoords(filledSpan, CrowHudFontsAndArt.HazardStripeTex,
                            new Rect(-Time.unscaledTime * 1.1f, 0f, Mathf.Max(1f, filledSpan.width / 16f), 1f));
                    }
                    CrowHudFontsAndArt.DrawAnimatedSweep(filledSpan,
                        freeReady ? new Color(0.75f, 1f, 0.92f, 0.45f) : new Color(0.72f, 0.98f, 1f, 0.30f),
                        freeReady ? 0.95f : 0.65f, 0.18f);
                }

                // 50% threshold notch marker (-2 HP vs -1 HP boundary)
                float midX = Mathf.Round(gaugeRect.x + barW * 0.5f);
                GUI.color = new Color(0.92f, 0.98f, 1.00f, 0.82f);
                GUI.DrawTexture(new Rect(midX - 0.5f, gaugeRect.y - 1f, 2f, 4f), tex);
                GUI.DrawTexture(new Rect(midX - 0.5f, gaugeRect.yMax - 3f, 2f, 4f), tex);

                GUI.color = borderCol;
                DrawRectBorder(gaugeRect, freeReady ? 1.5f : 1f);

                // Centered crisp dark pill backing for the percentage readout so segments never clash with text
                string centerLabel;
                if (freeReady)
                {
                    centerLabel = "100% READY";
                }
                else
                {
                    int pct = Mathf.Clamp(Mathf.FloorToInt(ovlGaugePct + 0.01f), 0, 99);
                    if (pct != cachedOverloadPct)
                    {
                        cachedOverloadPct = pct;
                        cachedOverloadPctText = $"{pct}%";
                    }
                    centerLabel = cachedOverloadPctText;
                }

                float pillW = freeReady ? Mathf.Round(98f * s) : Mathf.Round(48f * s);
                Rect pillRect = new Rect(Mathf.Round(gaugeRect.center.x - pillW * 0.5f), gaugeRect.y + 3f, pillW, barH - 6f);
                GUI.color = new Color(0.02f, 0.03f, 0.055f, 0.84f);
                GUI.DrawTexture(pillRect, tex);
                GUI.color = new Color(borderCol.r, borderCol.g, borderCol.b, 0.45f);
                DrawRectBorder(pillRect, 1f);
                GUI.color = prev;

                Color textCol = freeReady
                    ? new Color(0.88f, 1.00f, 0.94f, 1f)
                    : (plannedCost <= 1 ? new Color(0.92f, 0.99f, 1.00f, 1f) : new Color(1.00f, 0.92f, 0.78f, 1f));
                CrowHudFontsAndArt.DrawShadowedText(gaugeRect, centerLabel, overloadBadgeStyle, textCol);
            }

            // Bottom Capacitor Sub-row: 2 Glowing Consecutive Use Pips + concise indicator
            float subY = Mathf.Round(57f * s);
            float pipW = Mathf.Round(24f * s);
            float pipH = Mathf.Round(8f * s);
            int maxUses = cachedOverload != null ? cachedOverload.MaxConsecutiveUses : 2;
            int remainingUses = (ovlCd > 0.05f) ? 0 : Mathf.Max(0, maxUses - ovlUses);

            for (int i = 0; i < maxUses; i++)
            {
                bool avail = i < remainingUses;
                Rect pr = new Rect(cx + i * (pipW + Mathf.Round(4f * s)), subY, pipW, pipH);
                Color pipCol = avail
                    ? (ovlUses == 1 ? new Color(1.00f, 0.76f, 0.26f, 0.98f) : new Color(0.26f, 0.96f, 1.00f, 0.98f))
                    : new Color(0.14f, 0.18f, 0.26f, 0.85f);
                if (avail)
                {
                    CrowHudFontsAndArt.DrawSoftGlow(pr, new Color(pipCol.r, pipCol.g, pipCol.b, 0.34f), 2.5f * s);
                }
                GUI.color = pipCol;
                GUI.DrawTexture(pr, tex);
                if (avail)
                {
                    GUI.color = new Color(1f, 1f, 1f, 0.65f);
                    GUI.DrawTexture(new Rect(pr.x + 1f, pr.y + 1f, pr.width - 2f, 2f), tex);
                }
                GUI.color = avail ? Color.white * 0.55f : new Color(0.28f, 0.34f, 0.44f, 0.65f);
                DrawRectBorder(pr, 1f);
            }
            GUI.color = prev;

            string capNote = (ovlCd > 0.05f)
                ? "OVERHEATED — COOLING"
                : (ovlUses == 1 ? "LAST CHARGE BEFORE OVERHEAT" : "2x CHARGE READY");
            Color capCol = (ovlCd > 0.05f)
                ? new Color(1.00f, 0.52f, 0.30f, 0.96f)
                : (ovlUses == 1 ? new Color(1.00f, 0.82f, 0.34f, 0.98f) : new Color(0.64f, 0.84f, 0.96f, 0.92f));
            float noteX = cx + maxUses * (pipW + Mathf.Round(4f * s)) + Mathf.Round(8f * s);
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(noteX, subY - 3f * s, cx + modW - noteX, Mathf.Round(14f * s)),
                capNote, overloadBadgeStyle, capCol);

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
            if (isBoss && cachedBoss == null)
            {
                cachedBoss = FindFirstObjectByType<BossSecurityRobot>();
            }

            float panelW = Mathf.Round(428f * s);
            float panelH = Mathf.Round(52f * s);
            float panelX = Mathf.Round((sw - panelW) * 0.5f);

            Color bridgeAccent = (stageCleared || bossDefeated)
                ? new Color(0.24f, 1.00f, 0.62f, 0.98f)
                : new Color(1.00f, 0.24f, 0.44f, 0.98f);

            CrowHudFontsAndArt.DrawSoftGlow(
                new Rect(panelX + 16f * s, 0f, panelW - 32f * s, panelH + 4f * s),
                new Color(bridgeAccent.r, bridgeAccent.g, bridgeAccent.b, 0.16f),
                6f * s);

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(panelX, 0f, panelW, panelH),
                Mathf.Round(12f * s),
                new Color(0.032f, 0.042f, 0.078f, 0.96f),
                new Color(0.28f, 0.38f, 0.54f, 0.90f),
                bridgeAccent,
                flushTopEdge: true);

            Color prev = GUI.color;
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;

            // Flanking header neon bracket pips
            GUI.color = new Color(bridgeAccent.r, bridgeAccent.g, bridgeAccent.b, 0.72f);
            GUI.DrawTexture(new Rect(panelX + 14f * s, Mathf.Round(11f * s), Mathf.Round(10f * s), 2f), tex);
            GUI.DrawTexture(new Rect(panelX + panelW - 24f * s, Mathf.Round(11f * s), Mathf.Round(10f * s), 2f), tex);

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
                new Rect(panelX + 26f * s, Mathf.Round(4f * s), panelW - 52f * s, Mathf.Round(18f * s)),
                cachedHeaderLine, sectorHeaderStyle, new Color(0.88f, 0.96f, 1.00f, 0.98f));

            if (isBoss)
            {
                if (bossDefeated)
                {
                    float pulse = 0.78f + 0.22f * Mathf.Sin(Time.unscaledTime * 5.2f);
                    CrowHudFontsAndArt.DrawShadowedText(
                        new Rect(panelX + 18f * s, Mathf.Round(24f * s), panelW - 36f * s, Mathf.Round(22f * s)),
                        "▶  POWER OUTAGE — 본부 오피스 진입", statusValueStyle, new Color(0.28f, 1.0f, 0.62f, pulse));
                }
                else if (cachedBoss != null)
                {
                    int bMax = Mathf.Max(1, cachedBoss.maxHP);
                    int bCur = Mathf.Clamp(cachedBoss.currentHP, 0, bMax);
                    bool shieldIntact = !cachedBoss.isShieldBroken;
                    bool bLow = bCur <= 1;
                    float bossPulse = bLow ? (0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 11f)) : 1f;

                    float rowY = Mathf.Round(26f * s);
                    float labelX = panelX + 20f * s;
                    float labelW = Mathf.Round(86f * s);
                    CrowHudFontsAndArt.DrawShadowedText(
                        new Rect(labelX, rowY - 1f * s, labelW, Mathf.Round(18f * s)),
                        bLow ? "CRITICAL" : "BOSS MECH",
                        microTagStyle,
                        bLow ? new Color(1.00f, 0.32f, 0.42f, bossPulse) : new Color(1.00f, 0.56f, 0.66f, 0.98f));

                    float barX = labelX + labelW + 4f * s;
                    float valW = Mathf.Round(38f * s);
                    float barW = panelW - 40f * s - labelW - valW - 8f * s;
                    float barH = Mathf.Round(14f * s);
                    Rect bRect = new Rect(barX, rowY + 1f * s, barW, barH);

                    GUI.color = new Color(0.04f, 0.02f, 0.03f, 0.95f);
                    GUI.DrawTexture(bRect, tex);

                    float segGap = Mathf.Max(1.5f, Mathf.Round(2f * s));
                    float segW = (barW - 4f - segGap * (bMax - 1)) / bMax;
                    Color bFill = bLow
                        ? new Color(1.00f, 0.16f, 0.28f, 0.96f * bossPulse)
                        : (shieldIntact ? new Color(0.88f, 0.18f, 0.36f, 0.95f) : new Color(1.00f, 0.48f, 0.18f, 0.95f));
                    Color bTop = bLow
                        ? new Color(1.00f, 0.72f, 0.78f, bossPulse)
                        : (shieldIntact ? new Color(1.00f, 0.54f, 0.66f, 0.95f) : new Color(1.00f, 0.82f, 0.44f, 0.95f));

                    for (int i = 0; i < bMax; i++)
                    {
                        float sx = bRect.x + 2f + i * (segW + segGap);
                        bool filled = i < bCur;
                        GUI.color = filled ? bFill : new Color(0.14f, 0.08f, 0.10f, 0.75f);
                        GUI.DrawTexture(new Rect(sx, bRect.y + 2f, segW, barH - 4f), tex);
                        if (filled)
                        {
                            GUI.color = bTop;
                            GUI.DrawTexture(new Rect(sx, bRect.y + 2f, segW, 2f), tex);
                        }
                    }

                    GUI.color = shieldIntact ? new Color(0.28f, 0.86f, 1.00f, 0.85f) : new Color(1.00f, 0.36f, 0.46f, 0.92f);
                    DrawRectBorder(bRect, 1f);

                    if (bCur != cachedBossHp || bMax != cachedBossMaxHp)
                    {
                        cachedBossHp = bCur;
                        cachedBossMaxHp = bMax;
                        cachedBossHpText = $"{bCur}/{bMax}";
                    }
                    CrowHudFontsAndArt.DrawShadowedText(
                        new Rect(bRect.xMax + 4f * s, rowY - 1f * s, valW, Mathf.Round(18f * s)),
                        cachedBossHpText, overloadBadgeStyle, new Color(1.00f, 0.86f, 0.90f, 1f));
                }
                else
                {
                    CrowHudFontsAndArt.DrawShadowedText(
                        new Rect(panelX + 18f * s, Mathf.Round(24f * s), panelW - 36f * s, Mathf.Round(22f * s)),
                        "THREAT // MK-IV SECURITY MECH", statusValueStyle, new Color(1.0f, 0.38f, 0.48f, 1f));
                }
                GUI.color = prev;
                return;
            }

            if (stageCleared)
            {
                float pulse = 0.76f + 0.24f * Mathf.Sin(Time.unscaledTime * 5.2f);
                Rect exitSpan = new Rect(panelX + 26f * s, Mathf.Round(25f * s), panelW - 52f * s, Mathf.Round(18f * s));
                GUI.color = new Color(0.18f, 0.95f, 0.54f, 0.16f * pulse);
                GUI.DrawTextureWithTexCoords(exitSpan, CrowHudFontsAndArt.HazardStripeTex,
                    new Rect(-Time.unscaledTime * 0.9f, 0f, Mathf.Max(1f, exitSpan.width / 16f), 1f));
                CrowHudFontsAndArt.DrawShadowedText(
                    new Rect(panelX + 18f * s, Mathf.Round(23f * s), panelW - 36f * s, Mathf.Round(22f * s)),
                    "▶▶  EXIT OPEN   //   다음 구역으로 이동",
                    statusValueStyle, new Color(0.32f, 1.0f, 0.66f, pulse));
                GUI.color = prev;
                return;
            }

            // Target reticle diamond pips centered + subtle glow behind live targets
            int displayCount = Mathf.Clamp(totalInSector, aliveInSector, 10);
            float pipSz = Mathf.Round(14f * s);
            float pipGap = Mathf.Round(4f * s);
            float pipsW = displayCount * (pipSz + pipGap);
            float labelW2 = Mathf.Round(102f * s);
            float totalRowW = labelW2 + pipsW;
            float startX = Mathf.Round(panelX + (panelW - totalRowW) * 0.5f);

            if (cachedTargetAlive != aliveInSector)
            {
                cachedTargetAlive = aliveInSector;
                cachedTargetText = $"TARGET {aliveInSector:00}";
            }
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(startX, Mathf.Round(24f * s), labelW2, Mathf.Round(20f * s)),
                cachedTargetText, statusValueStyle, new Color(1.00f, 0.46f, 0.58f, 1f));

            float pipBaseX = startX + labelW2 + Mathf.Round(4f * s);
            float pipY = Mathf.Round(27f * s);
            int aliveShown = Mathf.Min(aliveInSector, displayCount);
            for (int i = 0; i < displayCount; i++)
            {
                bool isAlive = i < aliveShown;
                Rect pr = new Rect(pipBaseX + i * (pipSz + pipGap), pipY, pipSz, pipSz);
                if (isAlive)
                {
                    CrowHudFontsAndArt.DrawSoftGlow(pr, new Color(1.00f, 0.22f, 0.40f, 0.32f), 2.5f * s);
                }
                Texture2D pTex = isAlive ? CrowHudFontsAndArt.DiamondFullTex : CrowHudFontsAndArt.DiamondEmptyTex;
                GUI.color = isAlive ? Color.white : new Color(0.55f, 0.65f, 0.78f, 0.60f);
                GUI.DrawTexture(pr, pTex, ScaleMode.ScaleToFit);
            }
            GUI.color = prev;
        }

        private void DrawRightChronoWing(float sw, float marginX, float s)
        {
            float panelW = Mathf.Round(224f * s);
            float panelH = Mathf.Round(48f * s);
            float panelX = Mathf.Round(sw - marginX - panelW);

            CrowHudFontsAndArt.DrawSoftGlow(
                new Rect(panelX + 10f * s, 0f, panelW - 20f * s, panelH + 4f * s),
                new Color(0.12f, 0.90f, 1.00f, 0.14f),
                6f * s);

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(panelX, 0f, panelW, panelH),
                Mathf.Round(10f * s),
                new Color(0.032f, 0.045f, 0.082f, 0.96f),
                new Color(0.26f, 0.38f, 0.56f, 0.90f),
                new Color(0.16f, 0.92f, 1.00f, 0.96f),
                flushTopEdge: true);

            Color prev = GUI.color;
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;

            // Clock icon with cyan halo + live telemetry dot + digital chronometer
            float iconSz = Mathf.Round(16f * s);
            Rect clockRect = new Rect(panelX + 16f * s, Mathf.Round(14f * s), iconSz, iconSz);
            CrowHudFontsAndArt.DrawSoftGlow(clockRect, new Color(0.20f, 0.92f, 1.00f, 0.30f), 3f * s);
            GUI.color = Color.white;
            GUI.DrawTexture(clockRect, CrowHudFontsAndArt.ClockIconTex, ScaleMode.ScaleToFit);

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
                new Rect(panelX + 38f * s, Mathf.Round(8f * s), 112f * s, Mathf.Round(28f * s)),
                cachedTimerText, timerMonoStyle, new Color(0.96f, 0.99f, 1.00f, 1f));

            // Tactile 3D-beveled ESC keycap chip with cyan glow
            Rect escRect = new Rect(panelX + panelW - 64f * s, Mathf.Round(11f * s), Mathf.Round(48f * s), Mathf.Round(22f * s));
            CrowHudFontsAndArt.DrawSoftGlow(escRect, new Color(0.18f, 0.86f, 1.00f, 0.22f), 2.5f * s);
            GUI.color = new Color(0.08f, 0.14f, 0.24f, 0.96f);
            GUI.DrawTexture(escRect, tex);
            GUI.color = new Color(0.30f, 0.68f, 0.90f, 0.92f);
            DrawRectBorder(escRect, 1f);
            GUI.color = new Color(0.45f, 0.95f, 1.00f, 0.45f);
            GUI.DrawTexture(new Rect(escRect.x + 1f, escRect.y + 1f, escRect.width - 2f, 2f), tex);
            GUI.color = prev;

            CrowHudFontsAndArt.DrawShadowedText(
                escRect, "ESC", keycapStyle, new Color(0.76f, 0.96f, 1.00f, 1f));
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
            Color accent = showClear ? new Color(0.28f, 1.0f, 0.62f, alpha) : new Color(0.18f, 0.96f, 1.0f, alpha);

            float w = Mathf.Round(showClear ? 640f * s : 520f * s);
            float h = Mathf.Round(46f * s);
            float bx = Mathf.Round((sw - w) * 0.5f);
            float by = Mathf.Round(84f * s);
            Rect bannerRect = new Rect(bx, by, w, h);

            CrowHudFontsAndArt.DrawSoftGlow(bannerRect, new Color(accent.r, accent.g, accent.b, 0.24f * alpha), 8f * s);
            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                bannerRect,
                Mathf.Round(9f * s),
                new Color(0.025f, 0.035f, 0.068f, 0.94f * alpha),
                new Color(accent.r, accent.g, accent.b, 0.65f * alpha),
                accent,
                flushTopEdge: false);

            Color prev = GUI.color;
            GUI.color = new Color(accent.r, accent.g, accent.b, 0.24f * alpha);
            GUI.DrawTextureWithTexCoords(
                new Rect(bx + 12f * s, by + 6f * s, 28f * s, h - 12f * s),
                CrowHudFontsAndArt.HazardStripeTex,
                new Rect(-Time.unscaledTime * 1.4f, 0f, 2f, 2f));
            GUI.DrawTextureWithTexCoords(
                new Rect(bx + w - 40f * s, by + 6f * s, 28f * s, h - 12f * s),
                CrowHudFontsAndArt.HazardStripeTex,
                new Rect(Time.unscaledTime * 1.4f, 0f, 2f, 2f));
            CrowHudFontsAndArt.DrawAnimatedSweep(new Rect(bx + 10f * s, by + 2f, w - 20f * s, h - 4f),
                new Color(accent.r, accent.g, accent.b, 0.22f * alpha), 0.85f, 0.16f);
            GUI.color = prev;

            Rect tr = new Rect(bx, by, w, h);
            bannerStyle.normal.textColor = new Color(0.14f, 0.94f, 1f, 0.52f * alpha);
            GUI.Label(new Rect(tr.x - 2f, tr.y, tr.width, tr.height), txt, bannerStyle);
            bannerStyle.normal.textColor = new Color(1.0f, 0.16f, 0.34f, 0.52f * alpha);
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
                fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };

            overloadTitleStyle = new GUIStyle(GUI.skin.label)
            {
                font = boldPixel,
                fontSize = Mathf.Max(11, Mathf.RoundToInt(12f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft
            };

            overloadBadgeStyle = new GUIStyle(GUI.skin.label)
            {
                font = boldPixel,
                fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * s)),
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
